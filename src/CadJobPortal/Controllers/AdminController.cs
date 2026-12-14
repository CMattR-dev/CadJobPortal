using CadJobPortal.Security;
using CadJobPortal.Services;
using Microsoft.AspNetCore.Mvc;

namespace CadJobPortal.Controllers;

/// <summary>
/// Approver management. In the full product this is done from the desktop hub;
/// here it's exposed as admin-only endpoints (this machine + admin key).
/// </summary>
[ApiController]
[Route("api/admin")]
[DesktopOnly]
public class AdminController : ControllerBase
{
    private readonly ApproverService _approvers;

    public AdminController(ApproverService approvers) => _approvers = approvers;

    public record AssignRequest(string Name, string Contact, bool IsBackup);

    // GET: api/admin/approvers
    [HttpGet("approvers")]
    public IActionResult List() => Ok(_approvers.GetActive().Select(a => new
    {
        a.Id, a.Name, a.Contact, role = a.RoleLabel, a.CreatedUtc
    }));

    // POST: api/admin/approvers   { "name": "...", "contact": "...", "isBackup": false }
    [HttpPost("approvers")]
    public async Task<IActionResult> Assign([FromBody] AssignRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { error = "Name is required." });

        var (approver, link) = await _approvers.AssignAsync(request.Name, request.Contact ?? "", request.IsBackup);
        return Ok(new { approver.Id, approver.Name, role = approver.RoleLabel, link });
    }

    // DELETE: api/admin/approvers/{id}
    [HttpDelete("approvers/{id:int}")]
    public async Task<IActionResult> Revoke(int id) =>
        await _approvers.RevokeAsync(id) ? NoContent() : NotFound(new { error = $"No active approver with id {id}." });
}
