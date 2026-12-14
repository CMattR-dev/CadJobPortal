using System.Text;
using System.Text.Json;

namespace CadJobPortal.Services;

public class AuditJobRecord
{
    public string JobId { get; set; } = string.Empty;
    public string Filename { get; set; } = string.Empty;
    public string User { get; set; } = Environment.UserName;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "PendingApproval";
    public string? Note { get; set; }
}

/// <summary>
/// Append-only audit trail (one JSON line per event, one file per month), plus an optional
/// Teams/Slack webhook alert for each event.
/// </summary>
public class AuditService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly AppPaths _paths;
    private readonly string? _webhookUrl;

    public AuditService(IConfiguration config, AppPaths paths)
    {
        _paths = paths;

        // Only accept an https webhook, so alerts (file names, approver names) aren't sent in the clear
        string? url = config["Notifications:WebhookUrl"];
        _webhookUrl = Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? url : null;
    }

    public async Task LogTransactionAsync(AuditJobRecord record)
    {
        string jsonLine = JsonSerializer.Serialize(record) + Environment.NewLine;
        await _writeLock.WaitAsync();
        try { await File.AppendAllTextAsync(_paths.AuditFileFor(record.Timestamp), jsonLine); }
        finally { _writeLock.Release(); }

        // Send the alert in the background so a slow webhook never delays the request
        if (_webhookUrl != null)
            _ = SendWebhookAsync(record);
    }

    private async Task SendWebhookAsync(AuditJobRecord record)
    {
        try
        {
            var payload = new
            {
                text = $"CAD Job Portal: job {record.JobId} ({record.Filename}) by {record.User}: {record.Status}"
            };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            await Http.PostAsync(_webhookUrl, content);
        }
        catch
        {
            // Alerts are best-effort; a failed webhook must never break job handling
        }
    }
}
