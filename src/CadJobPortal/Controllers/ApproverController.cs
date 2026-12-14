using CadJobPortal.Data;
using CadJobPortal.Models;
using CadJobPortal.Security;
using CadJobPortal.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CadJobPortal.Controllers;

/// <summary>
/// Endpoints behind the approver's personal link (wwwroot/approve.html).
/// No password: the link's token, sent in the X-Approver-Token header, identifies the approver.
/// </summary>
[ApiController]
[Route("api/approver")]
[ApproverOnly]
[EnableRateLimiting(RateLimits.Approver)]
public class ApproverController : ControllerBase
{
    private readonly ServerJobManager _jobManager;
    private readonly AuditService _audit;

    public ApproverController(ServerJobManager jobManager, AuditService audit)
    {
        _jobManager = jobManager;
        _audit = audit;
    }

    private Approver CurrentApprover => (Approver)HttpContext.Items[ApproverOnlyAttribute.ItemKey]!;

    public record DecisionRequest(string? Note);

    // GET: api/approver/me
    [HttpGet("me")]
    public IActionResult Me() => Ok(new { name = CurrentApprover.Name, role = CurrentApprover.RoleLabel });

    // GET: api/approver/jobs  (pending jobs, plus recent decisions for context)
    [HttpGet("jobs")]
    public IActionResult Jobs()
    {
        var all = _jobManager.GetJobs();
        return Ok(new
        {
            pending = all.Where(j => j.Status == JobStatus.Pending),
            recent = all.Where(j => j.Status != JobStatus.Pending)
                        .OrderByDescending(j => j.DecidedUtc).Take(15)
        });
    }

    // GET: api/approver/jobs/{jobId}/file  (download or 3D preview)
    [HttpGet("jobs/{jobId}/file")]
    public IActionResult File(string jobId)
    {
        var job = _jobManager.GetJob(jobId);
        if (job == null) return NotFound(new { error = $"Job {jobId} not found." });
        if (job.FileBytes.Length == 0) return StatusCode(410, new { error = "This job is finished and its file is no longer kept." });
        return File(job.FileBytes, "application/octet-stream", job.Filename);
    }

    // POST: api/approver/jobs/{jobId}/approve
    [HttpPost("jobs/{jobId}/approve")]
    public Task<IActionResult> Approve(string jobId, [FromBody] DecisionRequest? body) => DecideAsync(jobId, true, body?.Note);

    // POST: api/approver/jobs/{jobId}/reject
    [HttpPost("jobs/{jobId}/reject")]
    public Task<IActionResult> Reject(string jobId, [FromBody] DecisionRequest? body) => DecideAsync(jobId, false, body?.Note);

    private async Task<IActionResult> DecideAsync(string jobId, bool approve, string? note)
    {
        if (note?.Length > 1000) note = note[..1000];

        var job = _jobManager.GetJob(jobId);
        string by = $"{CurrentApprover.Name} ({CurrentApprover.RoleLabel})";

        if (job == null || !_jobManager.Decide(jobId, approve, by, note))
            return Conflict(new { error = "This job is no longer pending. Someone may have already decided it." });

        await _audit.LogTransactionAsync(new AuditJobRecord
        {
            JobId = jobId,
            Filename = job.Filename,
            User = by,
            Status = approve ? "Approved" : "Rejected",
            Note = note
        });

        return Ok(new { message = approve ? "Approved. It will run shortly." : "Rejected." });
    }
}
