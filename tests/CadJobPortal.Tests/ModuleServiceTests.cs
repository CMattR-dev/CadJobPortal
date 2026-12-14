using CadJobPortal.Engines;
using Microsoft.Extensions.Logging.Abstractions;

namespace CadJobPortal.Tests;

public class ModuleServiceTests
{
    private static ModuleService Defaults() =>
        new(SimulatedCadEngine.CreateDefaults(NullLogger.Instance, TimeSpan.Zero));

    [Theory]
    [InlineData(".dwg", "autocad")]
    [InlineData(".DXF", "autocad")]
    [InlineData(".ipt", "inventor")]
    [InlineData(".csv", "inventor")]
    [InlineData(".f3d", "fusion")]
    [InlineData(".json", "fusion")]
    public void Routes_by_extension(string extension, string expectedEngine)
    {
        Assert.Equal(expectedEngine, Defaults().FindByExtension(extension)!.Id);
    }

    [Fact]
    public void Unknown_extension_is_rejected_for_uploads()
    {
        Assert.Null(Defaults().FindByExtension(".exe"));
    }

    [Fact]
    public void Unknown_file_type_falls_back_to_the_default_engine_when_dispatching()
    {
        Assert.Equal(ModuleService.DefaultEngineId, Defaults().GetEngineForFile(@"C:\jobs\notes.xyz")!.Id);
    }

    [Fact]
    public void Earlier_engine_wins_when_two_claim_the_same_extension()
    {
        var first = new SimulatedCadEngine("first", "First", [".abc"], "X", NullLogger.Instance, TimeSpan.Zero);
        var second = new SimulatedCadEngine("second", "Second", [".abc"], "X", NullLogger.Instance, TimeSpan.Zero);

        Assert.Equal("first", new ModuleService([first, second]).FindByExtension(".abc")!.Id);
    }
}
