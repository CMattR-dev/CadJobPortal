using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace CadJobPortal.Tests;

/// <summary>Hosts the whole app in memory, with its own temp data folder.</summary>
public sealed class PortalFactory : WebApplicationFactory<Program>
{
    public string DataRoot { get; } =
        Path.Combine(Path.GetTempPath(), "cadjobportal-api-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:DataRoot"] = DataRoot,
            ["Server:PublicBaseUrl"] = "http://localhost",
            ["JobRunner:Enabled"] = "false",   // tests drive job state themselves
            ["Engines:SimulatedRunMs"] = "0",
            ["Demo:SeedApprover"] = "false",
        }));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools(); // release the database file so the folder can be deleted
        try { Directory.Delete(DataRoot, recursive: true); } catch { /* temp folder, best effort */ }
    }
}
