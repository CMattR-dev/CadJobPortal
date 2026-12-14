using System.Threading.RateLimiting;
using CadJobPortal.Data;
using CadJobPortal.Engines;
using CadJobPortal.Security;
using CadJobPortal.Services;
using CadJobPortal.Workers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Settings are read when services are first resolved (not here), so tests can override them.
builder.Services.AddSingleton(sp => AppPaths.FromConfiguration(
    sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IWebHostEnvironment>()));

builder.Services.AddControllers();
builder.Services.AddSingleton<ServerJobManager>();
builder.Services.AddSingleton<AuditService>();
builder.Services.AddSingleton<DesktopSession>();
builder.Services.AddSingleton<ApproverService>();

// CAD engines. The real Inventor / AutoCAD / Fusion engines live in a private repo;
// these simulated ones implement the same IAutomationEngine interface.
builder.Services.AddSingleton(sp => new ModuleService(SimulatedCadEngine.CreateDefaults(
    sp.GetRequiredService<ILogger<SimulatedCadEngine>>(),
    TimeSpan.FromMilliseconds(sp.GetRequiredService<IConfiguration>().GetValue("Engines:SimulatedRunMs", 1500)))));
builder.Services.AddSingleton<MultiCadDispatcher>();
builder.Services.AddHostedService<JobRunnerWorker>();

// Local SQLite database (approvers, users)
builder.Services.AddDbContext<EnterpriseDbContext>((sp, options) =>
    options.UseSqlite($"Data Source={sp.GetRequiredService<AppPaths>().DatabaseFile}"));

// Per-client request limits, so one machine on the network can't flood the portal
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimits.Uploads, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(RateLimits.Approver, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

// Create or upgrade the local database layout
using (var scope = app.Services.CreateScope())
{
    DatabaseMigrator.Migrate(scope.ServiceProvider.GetRequiredService<EnterpriseDbContext>());
}

var desktop = app.Services.GetRequiredService<DesktopSession>();
app.Logger.LogInformation("Admin key for this run (send as {Header}, from this machine only): {Key}",
    DesktopSession.HeaderName, desktop.Key);

// Demo mode: assign a fresh approver on every start and print their link
if (app.Configuration.GetValue("Demo:SeedApprover", false))
{
    var (_, link) = await app.Services.GetRequiredService<ApproverService>()
        .AssignAsync("Demo Approver", "demo@example.com", isBackup: false);
    app.Logger.LogWarning("Demo approver link: {Link}", link);
}

// Basic browser hardening for the portal and approval pages
app.Use(async (context, next) =>
{
    var h = context.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();

app.Run();

/// <summary>Exposed so the integration tests can host the app with WebApplicationFactory.</summary>
public partial class Program { }
