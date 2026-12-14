using CadJobPortal.Engines;
using CadJobPortal.Models;
using CadJobPortal.Security;
using CadJobPortal.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CadJobPortal.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AutomationController : ControllerBase
{
    private const long MaxUploadBytes = 200 * 1024 * 1024; // 200 MB

    private readonly ServerJobManager _jobManager;
    private readonly AuditService _auditService;
    private readonly ModuleService _modules;

    public AutomationController(ServerJobManager jobManager, AuditService auditService, ModuleService modules)
    {
        _jobManager = jobManager;
        _auditService = auditService;
        _modules = modules;
    }

    // POST: api/automation/run-automation  (web portal submits a job)
    [HttpPost("run-automation")]
    [EnableRateLimiting(RateLimits.Uploads)]
    [RequestSizeLimit(MaxUploadBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
    public async Task<IActionResult> RunAutomation(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { error = "No file uploaded." });

        string filename = FileNames.Sanitize(file.FileName);
        string extension = Path.GetExtension(filename);
        var engine = _modules.FindByExtension(extension);
        if (engine == null)
            return BadRequest(new { error = $"Unsupported file type '{extension}'. Allowed: {string.Join(", ", _modules.SupportedExtensions)}" });

        using var memoryStream = new MemoryStream();
        await file.CopyToAsync(memoryStream);

        string jobId;
        do { jobId = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(); } while (_jobManager.GetJob(jobId) != null);

        var job = new JobModel
        {
            JobId = jobId,
            Filename = filename,
            FileBytes = memoryStream.ToArray(),
            Status = JobStatus.Pending,
            TargetEngine = engine.DisplayName
        };
        if (!_jobManager.TryAddJob(job, out var reason))
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = reason });

        // Also pings Teams/Slack if a webhook is configured, so the approver knows to check their page
        await _auditService.LogTransactionAsync(new AuditJobRecord
        {
            JobId = jobId,
            Filename = filename,
            User = "Web portal",
            Status = $"Submitted - waiting for approval ({engine.DisplayName})"
        });

        return Accepted(new { message = "Job successfully queued for approval.", job_id = jobId });
    }

    // ----- Admin only (this machine + admin key) -----

    // GET: api/automation/manager/jobs
    [HttpGet("manager/jobs")]
    [DesktopOnly]
    public IActionResult GetJobs() => Ok(new { jobs = _jobManager.GetJobs() });

    // POST: api/automation/manager/approve/{jobId}
    [HttpPost("manager/approve/{jobId}")]
    [DesktopOnly]
    public Task<IActionResult> ApproveJob(string jobId) => DecideAsync(jobId, approve: true);

    // POST: api/automation/manager/reject/{jobId}
    [HttpPost("manager/reject/{jobId}")]
    [DesktopOnly]
    public Task<IActionResult> RejectJob(string jobId) => DecideAsync(jobId, approve: false);

    // POST: api/automation/manager/run-result/{jobId}?success=true  (an external runner reports the CAD run outcome)
    [HttpPost("manager/run-result/{jobId}")]
    [DesktopOnly]
    public async Task<IActionResult> ReportRunResult(string jobId, [FromQuery] bool success)
    {
        var job = _jobManager.GetJob(jobId);
        if (job == null || !_jobManager.MarkRun(jobId, success))
            return Conflict(new { error = $"Job {jobId} is not waiting to run." });

        await _auditService.LogTransactionAsync(new AuditJobRecord
        {
            JobId = jobId,
            Filename = job.Filename,
            User = "Admin",
            Status = success ? "CAD run completed" : "CAD run failed"
        });
        return Ok();
    }

    // GET: api/automation/manager/file/{jobId}
    [HttpGet("manager/file/{jobId}")]
    [DesktopOnly]
    public IActionResult DownloadJobFile(string jobId)
    {
        var job = _jobManager.GetJob(jobId);
        if (job == null)
            return NotFound(new { error = $"Job {jobId} file asset not found." });
        if (job.FileBytes.Length == 0)
            return StatusCode(410, new { error = "This job is finished and its file is no longer kept." });

        return File(job.FileBytes, "application/octet-stream", job.Filename);
    }

    // POST: api/automation/manager/clear-queue
    [HttpPost("manager/clear-queue")]
    [DesktopOnly]
    public async Task<IActionResult> ClearQueue()
    {
        _jobManager.ClearQueue();
        await _auditService.LogTransactionAsync(new AuditJobRecord
        {
            JobId = "-",
            Filename = "-",
            User = "Admin",
            Status = "Queue cleared"
        });
        return Ok(new { message = "Queue cleared successfully." });
    }

    private async Task<IActionResult> DecideAsync(string jobId, bool approve)
    {
        var job = _jobManager.GetJob(jobId);
        const string by = "Admin";

        if (job == null || !_jobManager.Decide(jobId, approve, by, null))
            return Conflict(new { error = $"Job {jobId} is not pending (it may already have been decided)." });

        await _auditService.LogTransactionAsync(new AuditJobRecord
        {
            JobId = jobId,
            Filename = job.Filename,
            User = by,
            Status = approve ? "Approved" : "Rejected"
        });
        return Ok(new { message = $"Job {jobId} {(approve ? "approved" : "rejected")}." });
    }
}
