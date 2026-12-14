using System.Collections.Concurrent;
using CadJobPortal.Models;

namespace CadJobPortal.Services;

/// <summary>
/// In-memory job queue. Memory stays bounded: waiting work is capped, uploaded file bytes
/// are released as soon as a job is finished (rejected, completed or failed), and only the
/// most recent finished jobs are kept for history.
/// </summary>
public class ServerJobManager
{
    public const int MaxWaitingJobs = 100;                       // Pending + approved-not-yet-run
    public const long MaxWaitingBytes = 2L * 1024 * 1024 * 1024; // 2 GB of uploaded files held at once
    private const int FinishedJobsToKeep = 200;

    private static readonly string[] FinishedStatuses = { JobStatus.Rejected, JobStatus.Completed, JobStatus.Failed };

    private readonly ConcurrentDictionary<string, JobModel> _jobs = new();
    private readonly object _lock = new();

    /// <summary>Adds a job, or returns false (with a reason) if the queue is full.</summary>
    public bool TryAddJob(JobModel job, out string? reason)
    {
        lock (_lock)
        {
            var waiting = _jobs.Values.Where(j => !FinishedStatuses.Contains(j.Status)).ToList();
            if (waiting.Count >= MaxWaitingJobs)
            {
                reason = $"The queue is full ({MaxWaitingJobs} jobs waiting). Try again after some are processed.";
                return false;
            }
            if (waiting.Sum(j => j.FileBytes.LongLength) + job.FileBytes.LongLength > MaxWaitingBytes)
            {
                reason = "The queue is holding too much data right now. Try again after some jobs are processed.";
                return false;
            }

            _jobs[job.JobId] = job with { FileSizeBytes = job.FileBytes.LongLength };
            reason = null;
            return true;
        }
    }

    public JobModel? GetJob(string jobId) => _jobs.TryGetValue(jobId, out var job) ? job : null;

    public IReadOnlyList<JobSummary> GetJobs(params string[] statuses) => _jobs.Values
        .Where(j => statuses.Length == 0 || statuses.Contains(j.Status, StringComparer.OrdinalIgnoreCase))
        .OrderBy(j => j.SubmittedUtc)
        .Select(JobSummary.From)
        .ToList();

    /// <summary>
    /// Approves or rejects a pending job. Returns false if the job doesn't exist or
    /// was already decided (so two approvers can't both act on the same job).
    /// </summary>
    public bool Decide(string jobId, bool approve, string decidedBy, string? note)
    {
        lock (_lock)
        {
            if (!_jobs.TryGetValue(jobId, out var job) || job.Status != JobStatus.Pending)
                return false;

            _jobs[jobId] = ReleaseIfFinished(job with
            {
                Status = approve ? JobStatus.Approved : JobStatus.Rejected,
                DecidedBy = decidedBy,
                DecidedUtc = DateTime.UtcNow,
                DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
            });
            PruneFinished();
            return true;
        }
    }

    /// <summary>Records the result of the CAD run for an approved job.</summary>
    public bool MarkRun(string jobId, bool success)
    {
        lock (_lock)
        {
            if (!_jobs.TryGetValue(jobId, out var job) || job.Status != JobStatus.Approved)
                return false;

            _jobs[jobId] = ReleaseIfFinished(job with { Status = success ? JobStatus.Completed : JobStatus.Failed });
            PruneFinished();
            return true;
        }
    }

    public void ClearQueue()
    {
        lock (_lock) _jobs.Clear();
    }

    // A finished job no longer needs its uploaded file in memory
    private static JobModel ReleaseIfFinished(JobModel job) =>
        FinishedStatuses.Contains(job.Status) ? job with { FileBytes = Array.Empty<byte>() } : job;

    private void PruneFinished()
    {
        var old = _jobs.Values
            .Where(j => FinishedStatuses.Contains(j.Status))
            .OrderByDescending(j => j.DecidedUtc ?? j.SubmittedUtc)
            .Skip(FinishedJobsToKeep)
            .Select(j => j.JobId)
            .ToList();
        foreach (var id in old) _jobs.TryRemove(id, out _);
    }
}
