using System.IO;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The committed nation polygons put each proposed port in the atlas's nation for it, and
/// open sea in none.</summary>
public class CareerNationsTests
{
    private static CareerNations Shipped => CareerNations.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_nations.json"));

    [Theory]
    [Trait("Tier", "Quick")]
    [InlineData(48.37, -124.62, "Pacifica")] // Neah Bay, C1
    [InlineData(34.14, -118.26, "Nation of Hollywood")] // Hollywood, C2
    [InlineData(35.0, -117.0, "Nation of Hollywood")] // the Mojave, CM14-15
    [InlineData(37.84, -107.91, "Colorado Free State")] // Sky Haven, C4
    [InlineData(40.77, -74.01, "Empire State")] // Manhattan, C5
    [InlineData(21.3, -157.86, "Kingdom of Hawaii")] // Honolulu
    public void NationAt_PutsEachPortInItsNation(double lat, double lon, string nation)
    {
        Assert.Equal(nation, Shipped.NationAt(lat, lon));
    }

    [Theory]
    [Trait("Tier", "Quick")]
    [InlineData(35.0, -140.0)] // the open Pacific
    [InlineData(35.0, -50.0)] // the open Atlantic
    [InlineData(12.95, -160.43)] // Kapuai, south of the Kingdom of Hawaii's southern border at 13 N
    public void NationAt_IsNoneAtSea(double lat, double lon)
    {
        Assert.Null(Shipped.NationAt(lat, lon));
    }

    [Fact]
    [Trait("Tier", "Quick")]
    public void Load_OfAMissingFile_ReadsEverywhereAsSea()
    {
        Assert.Null(CareerNations.Load(Path.Combine(TestData.TempDir(), "none.json")).NationAt(40.77, -74.01));
    }
}
