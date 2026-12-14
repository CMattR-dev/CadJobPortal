using CadJobPortal.Data;
using CadJobPortal.Engines;
using CadJobPortal.Services;
using CadJobPortal.Workers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CadJobPortal.Tests;

/// <summary>
/// Real services wired to an in-memory SQLite database and a temp data folder,
/// without starting the web server.
/// </summary>
public sealed class TestServices : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ServiceProvider _provider;

    public TestServices()
    {
        DataRoot = Path.Combine(Path.GetTempPath(), "cadjobportal-unit-" + Guid.NewGuid().ToString("N"));
        _connection.Open(); // the in-memory database lives as long as this connection stays open

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Server:PublicBaseUrl"] = "https://portal.test" })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton(new AppPaths(DataRoot));
        services.AddDbContext<EnterpriseDbContext>(o => o.UseSqlite(_connection));
        services.AddSingleton<AuditService>();
        services.AddSingleton<ApproverService>();
        services.AddSingleton<ServerJobManager>();
        services.AddSingleton(new ModuleService(SimulatedCadEngine.CreateDefaults(NullLogger.Instance, TimeSpan.Zero)));
        services.AddSingleton<MultiCadDispatcher>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<JobRunnerWorker>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        DatabaseMigrator.Migrate(scope.ServiceProvider.GetRequiredService<EnterpriseDbContext>());
    }

    public string DataRoot { get; }

    public T Get<T>() where T : notnull => _provider.GetRequiredService<T>();

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
        try { Directory.Delete(DataRoot, recursive: true); } catch { /* temp folder, best effort */ }
    }
}
