namespace CadJobPortal.Services;

/// <summary>
/// Where the portal keeps its data: the SQLite database, monthly audit files and job workspaces.
/// Set "Storage:DataRoot" to move it (relative paths are resolved from the content root).
/// </summary>
public sealed class AppPaths
{
    public AppPaths(string dataRoot)
    {
        DataRoot = Ensure(Path.GetFullPath(dataRoot));
    }

    public string DataRoot { get; }

    public string DatabaseFile => Path.Combine(DataRoot, "portal.db");

    /// <summary>One audit file per month, so no single file grows forever.</summary>
    public string AuditFileFor(DateTime utc) =>
        Path.Combine(Ensure(Path.Combine(DataRoot, "audit")), $"audit_{utc:yyyy-MM}.jsonl");

    /// <summary>Approved jobs are written here before an engine runs them.</summary>
    public string JobsFolder => Ensure(Path.Combine(DataRoot, "jobs"));

    public static AppPaths FromConfiguration(IConfiguration config, IWebHostEnvironment env)
    {
        string root = config["Storage:DataRoot"] is { Length: > 0 } configured ? configured : "App_Data";
        return new AppPaths(Path.IsPathRooted(root) ? root : Path.Combine(env.ContentRootPath, root));
    }

    private static string Ensure(string dir)
    {
        Directory.CreateDirectory(dir);
        return dir;
    }
}

/// <summary>Names of the request-rate policies registered in Program.cs.</summary>
public static class RateLimits
{
    public const string Uploads = "uploads";
    public const string Approver = "approver";
}
