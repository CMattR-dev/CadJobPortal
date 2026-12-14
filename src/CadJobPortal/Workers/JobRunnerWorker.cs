using CadJobPortal.Engines;
using CadJobPortal.Models;
using CadJobPortal.Services;

namespace CadJobPortal.Workers;

/// <summary>
/// Picks up approved jobs and runs them through the dispatcher. In the full product the
/// desktop hub does this on the engineering PC; here a background service stands in for it.
/// Set "JobRunner:Enabled" to false to leave approved jobs for an external runner.
/// </summary>
public sealed class JobRunnerWorker : BackgroundService
{
    private readonly ServerJobManager _jobs;
    private readonly MultiCadDispatcher _dispatcher;
    private readonly AuditService _audit;
    private readonly AppPaths _paths;
    private readonly IConfiguration _config;
    private readonly ILogger<JobRunnerWorker> _logger;

    public JobRunnerWorker(ServerJobManager jobs, MultiCadDispatcher dispatcher, AuditService audit,
        AppPaths paths, IConfiguration config, ILogger<JobRunnerWorker> logger)
    {
        _jobs = jobs;
        _dispatcher = dispatcher;
        _audit = audit;
        _paths = paths;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_config.GetValue("JobRunner:Enabled", true))
        {
            _logger.LogInformation("Job runner disabled; approved jobs wait for an external runner.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                foreach (var job in _jobs.GetJobs(JobStatus.Approved))
                    await RunJobAsync(job.JobId, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down
        }
    }

    /// <summary>Runs one approved job. Returns false if the job wasn't waiting to run.</summary>
    internal async Task<bool> RunJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        var job = _jobs.GetJob(jobId);
        if (job == null || job.Status != JobStatus.Approved) return false;

        bool success;
        try
        {
            string folder = Path.Combine(_paths.JobsFolder, jobId);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, job.Filename);
            await File.WriteAllBytesAsync(path, job.FileBytes, cancellationToken);

            // Engines are synchronous (CAD APIs usually are), so keep them off the timer loop's thread
            success = await Task.Run(() => _dispatcher.DispatchJob(path), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Job {JobId} failed before the engine finished.", jobId);
            success = false;
        }

        if (!_jobs.MarkRun(jobId, success)) return false;

        await _audit.LogTransactionAsync(new AuditJobRecord
        {
            JobId = jobId,
            Filename = job.Filename,
            User = "Job runner",
            Status = success ? "CAD run completed" : "CAD run failed"
        });
        return true;
    }
}
