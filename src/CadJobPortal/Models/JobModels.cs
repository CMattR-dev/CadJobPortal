namespace CadJobPortal.Models;

public static class JobStatus
{
    public const string Pending = "Pending";     // Waiting for the approver
    public const string Approved = "Approved";   // Approved, waiting for the desktop hub to run it
    public const string Rejected = "Rejected";
    public const string Completed = "Completed"; // CAD run succeeded
    public const string Failed = "Failed";       // CAD run failed
}

public record JobModel
{
    public string JobId { get; init; } = string.Empty;
    public string Filename { get; init; } = string.Empty;
    public byte[] FileBytes { get; init; } = Array.Empty<byte>();

    /// <summary>Original upload size; kept after the file bytes are released for finished jobs.</summary>
    public long FileSizeBytes { get; init; }
    public string Status { get; init; } = JobStatus.Pending;
    public Dictionary<string, string> Parameters { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string TargetEngine { get; init; } = "Inventor";
    public DateTime SubmittedUtc { get; init; } = DateTime.UtcNow;

    /// <summary>Who approved or rejected it, e.g. "Jane Doe (Approver)".</summary>
    public string? DecidedBy { get; init; }
    public DateTime? DecidedUtc { get; init; }
    public string? DecisionNote { get; init; }
}

/// <summary>Job info safe to send to clients (no file bytes).</summary>
public record JobSummary(
    string JobId,
    string Filename,
    string Status,
    string TargetEngine,
    long SizeBytes,
    DateTime SubmittedUtc,
    string? DecidedBy,
    DateTime? DecidedUtc,
    string? DecisionNote)
{
    public static JobSummary From(JobModel j) => new(
        j.JobId, j.Filename, j.Status, j.TargetEngine, Math.Max(j.FileSizeBytes, j.FileBytes.LongLength),
        j.SubmittedUtc, j.DecidedBy, j.DecidedUtc, j.DecisionNote);
}
