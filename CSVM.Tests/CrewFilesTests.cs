using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The personnel files. The committed lists fit the page and mark every first name. A photo follows the name and
/// the role. A hand keeps one file from the offer through the save, the brig and the crew.</summary>
public class CrewFilesTests
{
    private const ulong Seed = 51234;

    // The logbook's glyph estimate is 0.48 of the size; the notes get a little less room than that.
    private const float Glyph = 0.5f;

    // The committed lists with two photos a group, so a group is soon used up.
    private static readonly CrewFiles Pictured = WithPhotos(
        "{\"pilot_man\":[\"pm0\",\"pm1\"],\"pilot_woman\":[\"pw0\",\"pw1\"],\"ground_man\":[\"gm0\",\"gm1\"],\"ground_woman\":[\"gw0\",\"gw1\"]}");

    private static string ListsPath => Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_crew_files.json");

    [Fact]
    public void TheLists_MarkEveryFirstName_AndNameEveryRoleAndTrait()
    {
        using var lists = JsonDocument.Parse(File.ReadAllText(ListsPath));
        var root = lists.RootElement;
        Assert.Equal(CrewMember.GivenNames.Order(), Texts(root, "men").Concat(Texts(root, "women")).Concat(Texts(root, "either")).Order());
        Assert.Equal(Enum.GetNames<CrewRole>().Where(r => r != nameof(CrewRole.Captain)).Order(), root.GetProperty("before").EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(Enum.GetNames<PilotTraits>().Order(), root.GetProperty("like").EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public void EveryNote_FitsTheBiography_WithTheLongestTownAndOutfit()
    {
        using var lists = JsonDocument.Parse(File.ReadAllText(ListsPath));
        var root = lists.RootElement;
        string town = Texts(root, "towns").MaxBy(t => t.Length)!, outfit = Texts(root, "outfits").MaxBy(t => t.Length)!;
        Assert.All(Texts(root, "towns").Concat(Texts(root, "outfits")), t => Assert.False(t.EndsWith('.'), t + " may end a note, which has its own full stop"));
        var likes = root.GetProperty("like").EnumerateObject().SelectMany(p => p.Value.EnumerateArray()).Select(e => e.GetString()!).ToList();
        var befores = root.GetProperty("before").EnumerateObject().SelectMany(p => p.Value.EnumerateArray()).Select(e => e.GetString()!).ToList();
        Assert.All(Texts(root, "from").Concat(befores), n => Assert.DoesNotContain(" a {", n, StringComparison.Ordinal));
        foreach (string from in Texts(root, "from"))
        {
            foreach (string before in befores)
            {
                foreach (string like in likes)
                {
                    string text = $"{from} {before} {like}".Replace("{town}", town, StringComparison.Ordinal).Replace("{outfit}", outfit, StringComparison.Ordinal);
                    Assert.DoesNotContain('{', text);
                    int rows = CareerLogbookChrome.WordRows(text, CareerCrewSpread.BioWidth, CareerLogbookChrome.DetailSize, Glyph);
                    Assert.True(rows <= CareerCrewSpread.BioLines, $"{rows} lines: {text}");
                }
            }
        }
    }

    [Fact]
    public void AFile_IsPureInTheSeedAndTheName_AndItsPhotoFollowsThem()
    {
        var none = new HashSet<string>();
        var ida = new CrewMember("Ida 'Rook' Quill", CrewRole.Pilot) { Traits = PilotTraits.Loyal | PilotTraits.Careful };
        var file = Pictured.For(Seed, ida, none);
        Assert.Equal(file, Pictured.For(Seed, ida, none));
        Assert.StartsWith("pw", file.Photo, StringComparison.Ordinal);
        Assert.Contains(file.Trait, new[] { PilotTraits.Loyal, PilotTraits.Careful });
        Assert.Equal(3, Pictured.Notes(file, CrewRole.Pilot).Count);
        Assert.StartsWith("gm", Pictured.For(Seed, new CrewMember("Walt Pike", CrewRole.Mechanic), none).Photo, StringComparison.Ordinal);

        // A name with no mark, as a captive's, takes either group, and both over many names.
        var unmarked = Enumerable.Range(0, 40).Select(n => Pictured.For(Seed, new CrewMember($"'Nickname' Surname{n}", CrewRole.Pilot), none).Photo![..2]).ToHashSet();
        Assert.Equal(new HashSet<string> { "pm", "pw" }, unmarked);
    }

    [Fact]
    public void APhoto_RepeatsOnlyOnceItsGroupIsUsedUp_AndAnUnlistedOneIsNeverAPath()
    {
        var ida = new CrewMember("Ida 'Rook' Quill", CrewRole.Pilot);
        string first = Pictured.For(Seed, ida, new HashSet<string>()).Photo!;
        string second = Pictured.For(Seed, ida, new HashSet<string> { first }).Photo!;
        Assert.NotEqual(first, second);
        Assert.Equal(first, Pictured.For(Seed, ida, new HashSet<string> { first, second }).Photo);

        // A save can hold any text for a photo, which the lists replace.
        var bent = Pictured.For(Seed, ida, new HashSet<string>()) with { Photo = "../../secret" };
        Assert.Null(Pictured.PhotoPath(bent));
        ida.File = bent;
        Assert.Equal(bent with { Photo = first }, Pictured.For(Seed, ida, new HashSet<string>()));

        // Without photos a file has its notes, and takes a photo once there are some.
        ida.File = WithPhotos("{}").For(Seed, ida, new HashSet<string>());
        Assert.Equal(ida.File with { Photo = first }, Pictured.For(Seed, ida, new HashSet<string>()));
    }

    [Fact]
    public void ANote_RepeatsOnlyOnceItsListIsUsedUp()
    {
        using var lists = JsonDocument.Parse(File.ReadAllText(ListsPath));
        int trades = lists.RootElement.GetProperty("before").GetProperty(nameof(CrewRole.Mechanic)).GetArrayLength();
        var inUse = new HashSet<string>();
        var files = Enumerable.Range(0, trades + 1).Select(n =>
        {
            var file = CrewFiles.Shipped.For(Seed, new CrewMember($"Walt Pike{n}", CrewRole.Mechanic), inUse);
            inUse.UnionWith(CrewFiles.Shipped.Taken(file, CrewRole.Mechanic));
            return file;
        }).ToList();
        Assert.Equal((trades + 1, trades, trades + 1), (files.DistinctBy(f => f.From).Count(), files.DistinctBy(f => f.Before).Count(), files.DistinctBy(f => f.Like).Count()));
    }

    [Fact]
    public void APhotoThatShowsATrade_GoesToThatJobAlone()
    {
        var files = WithPhotos("{\"ground_man\":[\"plain0\",\"plain1\"],\"ground_man_Surgeon\":[\"coat\"]}");
        string Photo(string name, CrewRole role, params string[] inUse) => files.For(Seed, new CrewMember(name, role), inUse.ToHashSet()).Photo!;
        Assert.Equal("coat", Photo("Walt Pike", CrewRole.Surgeon));
        Assert.StartsWith("plain", Photo("Walt Pike", CrewRole.Surgeon, "coat"), StringComparison.Ordinal);
        Assert.Equal("coat", Photo("Walt Pike", CrewRole.Surgeon, "coat", "plain0", "plain1"));
        Assert.All(Enumerable.Range(0, 40), n => Assert.StartsWith("plain", Photo($"Walt Pike{n}", CrewRole.Gunner, "plain0", "plain1"), StringComparison.Ordinal));
    }

    [Fact]
    public void EveryListedPhoto_IsInTheRepository_AndEveryGroupHasItsShare()
    {
        using var lists = JsonDocument.Parse(File.ReadAllText(ListsPath));
        var groups = lists.RootElement.GetProperty("photos").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(e => e.GetString()!).ToList());
        var listed = groups.Values.SelectMany(g => g).ToList();
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "crew_photos");
        Assert.Equal(listed.Order(StringComparer.Ordinal), Directory.GetFiles(folder, "*.jpg.bin").Select(f => Path.GetFileName(f)[..^".jpg.bin".Length]).Order(StringComparer.Ordinal));
        Assert.All(groups, g => Assert.All(g.Value, stem => Assert.StartsWith(stem[..stem.LastIndexOf('_')], g.Key, StringComparison.Ordinal)));
        Assert.Equal(new[] { 24, 24, 24, 24 }, listed.GroupBy(stem => stem[..stem.LastIndexOf('_')]).Select(g => g.Count()));

        // A trade group nobody asks for would leave its photos unseen.
        var asked = Enum.GetNames<CrewRole>().SelectMany(r => new[] { "ground_man_" + r, "ground_woman_" + r }).Concat(new[] { "pilot_man", "pilot_woman", "ground_man", "ground_woman" });
        Assert.Subset(asked.ToHashSet(), groups.Keys.ToHashSet());
    }

    [Fact]
    public void AHand_KeepsTheirFile_ThroughHireSaveAndTheBrig()
    {
        var state = Gang();
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        state.Spoils.Imprison(Captive.Roll(Seed, 3, 0, 0, 2, state.Tunes));
        state.FileHands(Pictured);

        // All but the captain are filed, no two with one photo: seven hands at most over eight photos, two a group.
        Assert.Null(state.Hands.Captain.File);
        var shown = state.Hands.Crew.Skip(1).Concat(state.Voyage.Recruits.Candidates).Select(m => m.File).Append(state.Spoils.Captives[0].File).ToList();
        Assert.All(shown, f => Assert.NotNull(f?.Photo));
        Assert.All(shown.GroupBy(f => f!.Photo![..2]).Where(g => g.Count() <= 2), g => Assert.Equal(g.Count(), g.Select(f => f!.Photo).Distinct().Count()));

        // Filing again changes nothing, and neither do a hire, a save and the captive's enlisting.
        var recruit = state.Voyage.Recruits.Candidates[1];
        var (hired, left, held) = (recruit.File, state.Voyage.Recruits.Candidates[0].File, state.Spoils.Captives[0].File);
        state.FileHands(Pictured);
        Assert.NotNull(state.Hands.Hire(recruit));
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        loaded.FileHands(Pictured);
        Assert.Equal((hired, left, held), (loaded.Hands.Crew[^1].File, loaded.Voyage.Recruits.Candidates[0].File, loaded.Spoils.Captives[0].File));
        Assert.Equal(held, loaded.Spoils.RecruitCaptive(0)!.File);
    }

    [Fact]
    public void AnOlderSave_IsFiledWhenItsCareerOpens()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var state = Gang();
        Assert.DoesNotContain("\"file\"", CareerStore.Serialize(state), StringComparison.Ordinal);
        store.Save(state);

        var career = new CSVM.UI.Menu.CareerFeature(() => store);
        Assert.True(career.Open(state.Name));

        var filed = career.Current!.Hands.Crew.Skip(1).Concat(career.Current.Voyage.Recruits.Candidates).Select(m => m.File).ToList();
        Assert.DoesNotContain(null, filed);
        career.Save();
        Assert.True(career.Open(state.Name));
        Assert.Equal(filed, career.Current!.Hands.Crew.Skip(1).Concat(career.Current.Voyage.Recruits.Candidates).Select(m => m.File));
    }

    /// <summary>Binds <see cref="CrewFiles.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() => CrewFiles.Shipped = CrewFiles.Load(ListsPath);

    private static CrewFiles WithPhotos(string photos)
    {
        var lists = JsonNode.Parse(File.ReadAllText(ListsPath))!;
        lists["photos"] = JsonNode.Parse(photos);
        return CrewFiles.Parse(lists.ToJsonString());
    }

    private static IEnumerable<string> Texts(JsonElement root, string key) => root.GetProperty(key).EnumerateArray().Select(e => e.GetString()!);

    private static CareerState Gang() => CareerState.New(
        "File Gang", Seed, Enumerable.Range(0, 2).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern }));
}
