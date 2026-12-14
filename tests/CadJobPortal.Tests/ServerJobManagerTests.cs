using CadJobPortal.Models;
using CadJobPortal.Services;

namespace CadJobPortal.Tests;

public class ServerJobManagerTests
{
    private static JobModel NewJob(string id, int bytes = 10) => new()
    {
        JobId = id,
        Filename = $"{id}.csv",
        FileBytes = new byte[bytes]
    };

    [Fact]
    public void Added_job_is_pending_and_listed()
    {
        var jobs = new ServerJobManager();

        Assert.True(jobs.TryAddJob(NewJob("A"), out var reason));
        Assert.Null(reason);

        var summary = Assert.Single(jobs.GetJobs());
        Assert.Equal(JobStatus.Pending, summary.Status);
        Assert.Equal(10, summary.SizeBytes);
    }

    [Fact]
    public void A_job_can_only_be_decided_once()
    {
        var jobs = new ServerJobManager();
        jobs.TryAddJob(NewJob("A"), out _);

        Assert.True(jobs.Decide("A", approve: true, "First", null));
        Assert.False(jobs.Decide("A", approve: false, "Second", null));
        Assert.Equal("First", jobs.GetJob("A")!.DecidedBy);
    }

    [Fact]
    public void Rejected_job_releases_its_file_but_keeps_its_size()
    {
        var jobs = new ServerJobManager();
        jobs.TryAddJob(NewJob("A", bytes: 500), out _);

        jobs.Decide("A", approve: false, "Approver", "  wrong revision  ");

        var job = jobs.GetJob("A")!;
        Assert.Equal(JobStatus.Rejected, job.Status);
        Assert.Empty(job.FileBytes);
        Assert.Equal(500, jobs.GetJobs().Single().SizeBytes);
        Assert.Equal("wrong revision", job.DecisionNote);
    }

    [Fact]
    public void Only_approved_jobs_can_be_marked_as_run()
    {
        var jobs = new ServerJobManager();
        jobs.TryAddJob(NewJob("A"), out _);

        Assert.False(jobs.MarkRun("A", success: true)); // still pending

        jobs.Decide("A", approve: true, "Approver", null);
        Assert.True(jobs.MarkRun("A", success: true));
        Assert.Equal(JobStatus.Completed, jobs.GetJob("A")!.Status);
        Assert.False(jobs.MarkRun("A", success: true)); // already finished
    }

    [Fact]
    public void Queue_refuses_new_jobs_when_full()
    {
        var jobs = new ServerJobManager();
        for (int i = 0; i < ServerJobManager.MaxWaitingJobs; i++)
            Assert.True(jobs.TryAddJob(NewJob($"J{i}"), out _));

        Assert.False(jobs.TryAddJob(NewJob("ONE-TOO-MANY"), out var reason));
        Assert.Contains("full", reason);
    }

    [Fact]
    public void Finished_jobs_do_not_count_toward_the_queue_limit()
    {
        var jobs = new ServerJobManager();
        for (int i = 0; i < ServerJobManager.MaxWaitingJobs; i++)
            jobs.TryAddJob(NewJob($"J{i}"), out _);

        jobs.Decide("J0", approve: false, "Approver", null);

        Assert.True(jobs.TryAddJob(NewJob("NEXT"), out _));
    }
}
