using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Xunit;

namespace CSVM.Tests;

/// <summary>The sounds the repository ships (CSVM/data/sounds), read from the repo. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class ShippedSoundTests
{
    // A shipped sound keeps its record, so its bytes must still be the ones the record's hash names.
    [Fact]
    public void TheCrashMatchesTheHashItsCreditsRecord()
    {
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "sounds");
        var hash = Regex.Match(File.ReadAllText(Path.Combine(folder, "credits.txt")), @"SHA-256:\s*([0-9a-f]{64})");
        Assert.True(hash.Success, "credits.txt records no SHA-256");
        Assert.Equal(hash.Groups[1].Value, System.Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder, "zeppelin_crash.mp3.bin")))));
    }
}
