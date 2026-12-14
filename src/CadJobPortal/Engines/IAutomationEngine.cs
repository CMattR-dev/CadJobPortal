namespace CadJobPortal.Engines;

/// <summary>
/// One CAD integration (Inventor, AutoCAD, Fusion...). Every engine implements this,
/// so the app routes jobs the same way for all of them.
/// </summary>
public interface IAutomationEngine
{
    /// <summary>Lowercase id, e.g. "inventor".</summary>
    string Id { get; }

    /// <summary>Name shown to users, e.g. "Inventor".</summary>
    string DisplayName { get; }

    /// <summary>File extensions this engine accepts, with the dot, e.g. ".ipt".</summary>
    IReadOnlyCollection<string> Extensions { get; }

    /// <summary>Format passed to ExecuteAutomation when a job is routed by file type, e.g. "CSV".</summary>
    string DefaultFormat { get; }

    bool ExecuteAutomation(string format, string dataPath, Dictionary<string, string>? customParameters = null);
}
