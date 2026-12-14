using System.Text;
using CadJobPortal.Models;
using CadJobPortal.Services;
using CadJobPortal.Workers;

namespace CadJobPortal.Tests;

public class JobRunnerWorkerTests : IDisposable
{
    private readonly TestServices _services = new();

    public void Dispose() => _services.Dispose();

    private ServerJobManager AddApprovedJob(string id, string filename)
    {
        var jobs = _services.Get<ServerJobManager>();
        jobs.TryAddJob(new JobModel
        {
            JobId = id,
            Filename = filename,
            FileBytes = Encoding.UTF8.GetBytes("PartNumber,Length,Width\nP-100,10,4\nP-101,12,4\n")
        }, out _);
        jobs.Decide(id, approve: true, "Approver", null);
        return jobs;
    }

    [Fact]
    public async Task Approved_job_runs_and_completes()
    {
        var jobs = AddApprovedJob("JOB1", "plates.csv");

        Assert.True(await _services.Get<JobRunnerWorker>().RunJobAsync("JOB1"));

        Assert.Equal(JobStatus.Completed, jobs.GetJob("JOB1")!.Status);
        string report = File.ReadAllText(Path.Combine(_services.DataRoot, "jobs", "JOB1", "plates.result.txt"));
        Assert.Contains("Parameter rows: 2", report);
    }

    [Fact]
    public async Task Engine_failure_marks_the_job_failed()
    {
        var jobs = AddApprovedJob("JOB2", "fail_me.csv");

        Assert.True(await _services.Get<JobRunnerWorker>().RunJobAsync("JOB2"));

        Assert.Equal(JobStatus.Failed, jobs.GetJob("JOB2")!.Status);
    }

    [Fact]
    public async Task Pending_jobs_are_not_run()
    {
        var jobs = _services.Get<ServerJobManager>();
        jobs.TryAddJob(new JobModel { JobId = "JOB3", Filename = "a.csv", FileBytes = [1] }, out _);

        Assert.False(await _services.Get<JobRunnerWorker>().RunJobAsync("JOB3"));
        Assert.Equal(JobStatus.Pending, jobs.GetJob("JOB3")!.Status);
    }

    [Fact]
    public async Task Every_run_is_written_to_the_audit_trail()
    {
        AddApprovedJob("JOB4", "plates.csv");

        await _services.Get<JobRunnerWorker>().RunJobAsync("JOB4");

        string audit = File.ReadAllText(_services.Get<AppPaths>().AuditFileFor(DateTime.UtcNow));
        Assert.Contains("JOB4", audit);
        Assert.Contains("CAD run completed", audit);
    }
}
