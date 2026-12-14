using System.Security.Cryptography;
using System.Text;
using CadJobPortal.Data;
using Microsoft.EntityFrameworkCore;

namespace CadJobPortal.Services;

/// <summary>
/// Manages the designated approver (and an optional backup). Each gets a personal approval
/// link instead of a password. Only a SHA-256 hash of the link's token is stored, and assigning
/// someone new to a slot, or revoking them, makes the old link stop working immediately.
/// </summary>
public class ApproverService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AuditService _audit;
    private readonly IConfiguration _config;

    public ApproverService(IServiceScopeFactory scopeFactory, AuditService audit, IConfiguration config)
    {
        _scopeFactory = scopeFactory;
        _audit = audit;
        _config = config;
    }

    public List<Approver> GetActive()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EnterpriseDbContext>();
        return db.Approvers.AsNoTracking()
            .Where(a => a.RevokedUtc == null)
            .OrderBy(a => a.IsBackup)
            .ToList();
    }

    /// <summary>
    /// Assigns a person to the primary or backup slot, replacing whoever held it.
    /// Returns their approval link. The link is only available now; it can't be shown again later.
    /// </summary>
    public async Task<(Approver Approver, string Link)> AssignAsync(string name, string contact, bool isBackup)
    {
        string token = NewToken();

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EnterpriseDbContext>();

        foreach (var old in db.Approvers.Where(a => a.RevokedUtc == null && a.IsBackup == isBackup))
            old.RevokedUtc = DateTime.UtcNow;

        var approver = new Approver
        {
            Name = name.Trim(),
            Contact = contact.Trim(),
            IsBackup = isBackup,
            TokenHash = Hash(token)
        };
        db.Approvers.Add(approver);
        await db.SaveChangesAsync();

        await _audit.LogTransactionAsync(new AuditJobRecord
        {
            JobId = "-",
            Filename = "-",
            User = "Admin",
            Status = $"{approver.RoleLabel} assigned: {approver.Name}"
        });

        return (approver, BuildLink(token));
    }

    /// <summary>Revokes an active approver. Returns false if there was no such active approver.</summary>
    public async Task<bool> RevokeAsync(int approverId)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EnterpriseDbContext>();

        var approver = await db.Approvers.FirstOrDefaultAsync(a => a.Id == approverId && a.RevokedUtc == null);
        if (approver == null) return false;

        approver.RevokedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await _audit.LogTransactionAsync(new AuditJobRecord
        {
            JobId = "-",
            Filename = "-",
            User = "Admin",
            Status = $"{approver.RoleLabel} access revoked: {approver.Name}"
        });
        return true;
    }

    /// <summary>Finds the active approver that owns this link token, or null.</summary>
    public Approver? FindByToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) return null;

        string hash = Hash(token);
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EnterpriseDbContext>();
        return db.Approvers.AsNoTracking().FirstOrDefault(a => a.TokenHash == hash && a.RevokedUtc == null);
    }

    /// <summary>The address approvers use to reach the portal.</summary>
    public string PublicBaseUrl
    {
        get
        {
            if (_config["Server:PublicBaseUrl"] is { Length: > 0 } url) return url.TrimEnd('/');
            string? first = _config["Urls"]?.Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return (first ?? "http://localhost:8000").TrimEnd('/');
        }
    }

    // The token goes after '#', so browsers never send it to the server in the URL or log it
    private string BuildLink(string token) => $"{PublicBaseUrl}/approve.html#t={token}";

    private static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
