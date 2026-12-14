namespace CadJobPortal.Engines;

/// <summary>
/// Stand-in for a real CAD engine. It reads the job file, waits to simulate a CAD run,
/// and writes a small report next to the file. A file name containing "fail" simulates a failed run.
/// </summary>
public sealed class SimulatedCadEngine : IAutomationEngine
{
    private readonly ILogger _logger;
    private readonly TimeSpan _runTime;

    public SimulatedCadEngine(string id, string displayName, IEnumerable<string> extensions,
        string defaultFormat, ILogger logger, TimeSpan runTime)
    {
        Id = id;
        DisplayName = displayName;
        Extensions = extensions.ToArray();
        DefaultFormat = defaultFormat;
        _logger = logger;
        _runTime = runTime;
    }

    public string Id { get; }
    public string DisplayName { get; }
    public IReadOnlyCollection<string> Extensions { get; }
    public string DefaultFormat { get; }

    /// <summary>The same engines and file types as the real product, simulated.</summary>
    public static IReadOnlyList<IAutomationEngine> CreateDefaults(ILogger logger, TimeSpan runTime) =>
    [
        new SimulatedCadEngine("inventor", "Inventor", [".ipt", ".iam", ".idw", ".csv", ".txt", ".xlsx", ".stl"], "CSV", logger, runTime),
        new SimulatedCadEngine("autocad", "AutoCAD", [".dwg", ".dxf"], "DWG", logger, runTime),
        new SimulatedCadEngine("fusion", "Fusion", [".f3d", ".f3z", ".json"], "JSON", logger, runTime),
    ];

    public bool ExecuteAutomation(string format, string dataPath, Dictionary<string, string>? customParameters = null)
    {
        if (!File.Exists(dataPath))
        {
            _logger.LogError("[{Engine}] File not found: {Path}", DisplayName, dataPath);
            return false;
        }

        string fileName = Path.GetFileName(dataPath);
        string ext = Path.GetExtension(dataPath);

        // CSV/TXT parameter files: one part per data row (first row is the header)
        int rows = ext.Equals(".csv", StringComparison.OrdinalIgnoreCase) || ext.Equals(".txt", StringComparison.OrdinalIgnoreCase)
            ? File.ReadLines(dataPath).Skip(1).Count(line => !string.IsNullOrWhiteSpace(line))
            : 0;

        if (_runTime > TimeSpan.Zero)
            Thread.Sleep(_runTime);

        bool success = !fileName.Contains("fail", StringComparison.OrdinalIgnoreCase);

        string report = Path.Combine(Path.GetDirectoryName(dataPath)!, Path.GetFileNameWithoutExtension(dataPath) + ".result.txt");
        File.WriteAllText(report,
            $"Engine: {DisplayName} (simulated){Environment.NewLine}" +
            $"Format: {format}{Environment.NewLine}" +
            $"Input: {fileName}{Environment.NewLine}" +
            $"Parameter rows: {rows}{Environment.NewLine}" +
            $"Result: {(success ? "OK" : "FAILED (simulated)")}{Environment.NewLine}");

        _logger.LogInformation("[{Engine}] Simulated run of {File}: {Rows} row(s), {Result}",
            DisplayName, fileName, rows, success ? "OK" : "FAILED");
        return success;
    }
}
