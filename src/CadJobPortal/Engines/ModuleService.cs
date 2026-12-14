namespace CadJobPortal.Engines;

/// <summary>
/// Knows which engines exist and which engine handles a file.
/// This is the one place routing lives: the upload controller and the dispatcher both ask here.
/// </summary>
public sealed class ModuleService
{
    /// <summary>Engine used by <see cref="GetEngineForFile"/> for file types no engine claims.</summary>
    public const string DefaultEngineId = "inventor";

    private readonly Dictionary<string, IAutomationEngine> _byExtension = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IAutomationEngine> _byId = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="engines">Engines in priority order: when two claim the same extension, the earlier one wins.</param>
    public ModuleService(IEnumerable<IAutomationEngine> engines)
    {
        Engines = engines.ToList();
        foreach (var engine in Engines)
        {
            _byId.TryAdd(engine.Id, engine);
            foreach (var ext in engine.Extensions)
                _byExtension.TryAdd(ext, engine);
        }
    }

    public IReadOnlyList<IAutomationEngine> Engines { get; }

    public IReadOnlyCollection<string> SupportedExtensions => _byExtension.Keys;

    public IAutomationEngine? GetEngine(string engineId) => _byId.GetValueOrDefault(engineId);

    /// <summary>The engine that claims this extension (".dwg"), or null. No fallback.</summary>
    public IAutomationEngine? FindByExtension(string extension) => _byExtension.GetValueOrDefault(extension);

    /// <summary>The engine for this file, falling back to the default engine for unknown types.</summary>
    public IAutomationEngine? GetEngineForFile(string filePath) =>
        FindByExtension(Path.GetExtension(filePath)) ?? GetEngine(DefaultEngineId);
}
