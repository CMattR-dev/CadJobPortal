using CadJobPortal.Services;

namespace CadJobPortal.Tests;

public class FileNamesTests
{
    [Theory]
    [InlineData("parts.csv", "parts.csv")]
    [InlineData("../../etc/passwd.csv", "passwd.csv")]
    [InlineData(@"..\..\Windows\evil.csv", "evil.csv")]
    [InlineData("C:\\temp\\bracket.ipt", "bracket.ipt")]
    [InlineData("we<ird>|name?.dxf", "weirdname.dxf")]
    [InlineData("trailing.csv...", "trailing.csv")]
    [InlineData("", "upload")]
    [InlineData(null, "upload")]
    [InlineData("...", "upload")]
    public void Sanitize_makes_names_safe(string? input, string expected)
    {
        Assert.Equal(expected, FileNames.Sanitize(input));
    }

    [Fact]
    public void Sanitize_shortens_long_names_and_keeps_the_extension()
    {
        string result = FileNames.Sanitize(new string('a', 300) + ".csv");

        Assert.Equal(FileNames.MaxLength, result.Length);
        Assert.EndsWith(".csv", result);
    }

    [Fact]
    public void Sanitize_removes_control_characters()
    {
        Assert.Equal("ab.csv", FileNames.Sanitize("a\u0000b\n.csv"));
    }
}
