namespace CadJobPortal.Engines;

/// <summary>Sends a job file to the engine that handles its file type.</summary>
public class MultiCadDispatcher
{
    private readonly ModuleService _modules;
    private readonly ILogger<MultiCadDispatcher> _logger;

    public MultiCadDispatcher(ModuleService modules, ILogger<MultiCadDispatcher> logger)
    {
        _modules = modules;
        _logger = logger;
    }

    public bool DispatchJob(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            _logger.LogError("Invalid or non-existent file path: {Path}", filePath);
            return false;
        }

        var engine = _modules.GetEngineForFile(filePath);
        if (engine == null)
        {
            _logger.LogError("No engine handles '{Extension}' files.", Path.GetExtension(filePath));
            return false;
        }

        try
        {
            _logger.LogInformation("Routing {File} to the {Engine} engine.", Path.GetFileName(filePath), engine.DisplayName);
            return engine.ExecuteAutomation(engine.DefaultFormat, filePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Engine {Engine} threw while running {File}.", engine.DisplayName, Path.GetFileName(filePath));
            return false;
        }
    }
}
