using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The committed prose pool and the stories drawn from it. Every job a faction offers, every event kind with
/// a story of its own, every faction and every port has its cells. Every slot is one the game fills.
/// A contract's story is the same on every read, with no slot left unfilled.</summary>
public class CareerProseTests
{
    private static readonly string PoolPath = Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_prose.json");

    // The slots CareerProse fills, by the part of the pool that may use them.
    private static readonly string[] StorySlots = { "employer", "target", "target_epithet", "place", "port", "fee" };
    private static readonly string[] TailSlots = { "direction", "ace", "target", "place" };
    private static readonly string[] EventSlots = { "port", "place", "crew", "rival" };

    [Fact]
    public void EveryBoardJob_EventKind_Faction_AndPort_HasItsCells_WithKnownSlotsOnly()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(PoolPath));
        var root = doc.RootElement;
        string[] Cell(params string[] path)
        {
            var node = root;
            foreach (string step in path)
            {
                Assert.True(node.TryGetProperty(step, out node), $"the pool lacks {string.Join(".", path)}");
            }

            var texts = node.EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.NotEmpty(texts);
            return texts;
        }

        foreach (var faction in Factions.Shipped.All)
        {
            Cell("factions", faction.Id, "names");
            Cell("factions", faction.Id, "epithets");
        }

        // Every pair, since a broker's contract hires any faction for any job the board offers.
        foreach (var job in Enum.GetValues<JobType>().Where(j => j != JobType.Defence))
        {
            foreach (var kind in Factions.Shipped.All.Select(f => f.Kind).Distinct())
            {
                AssertSlots(Cell("jobs", job.ToString(), kind.ToString(), "story"), StorySlots);
                AssertSlots(Cell("jobs", job.ToString(), kind.ToString(), "tail"), TailSlots);
            }
        }

        foreach (var kind in Enum.GetValues<EventSortieKind>().Where(k => k != EventSortieKind.CameraPlane))
        {
            AssertSlots(Cell("events", kind.ToString(), "story"), EventSlots);
        }

        Assert.All(CareerPorts.All, p => Cell("ports", p.Id, "areas"));
    }

    [Fact]
    public void ABoardOffersStory_IsTheSameOnEveryRead_WithEverySlotFilled()
    {
        var state = Gang();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var offer = ContractBoard.FirstOffer(seed);
            string? story = CareerProse.Shipped.Story(state, offer, offer.Fee);
            Assert.False(string.IsNullOrEmpty(story), $"offer of seed {seed}, {offer.Job} for {offer.EmployerFaction}, has no story");
            Assert.Equal(story, CareerProse.Shipped.Story(state, offer, offer.Fee));
            Assert.DoesNotContain('{', story);
            Assert.True(char.IsUpper(story![0]), story);

            string? tail = CareerProse.Shipped.Tail(offer, new Vector3(0f, 0f, -1000f), "Kid Malone");
            Assert.False(string.IsNullOrEmpty(tail), $"offer of seed {seed} has no briefing words");
            Assert.DoesNotContain('{', tail);
        }
    }

    [Fact]
    public void TheBriefingWords_NameTheCompassPointOfTheArea()
    {
        var offer = ContractBoard.FirstOffer(7);
        Assert.Contains("east", CareerProse.Shipped.Tail(offer, new Vector3(1000f, 0f, 0f), "Kid Malone"), StringComparison.Ordinal);
        Assert.Contains("south", CareerProse.Shipped.Tail(offer, new Vector3(0f, 0f, 1000f), "Kid Malone"), StringComparison.Ordinal);
    }

    [Fact]
    public void ABaseDefence_HasNoStory()
    {
        var defence = new Contract(1, JobType.Defence, EmployerKind.Nation, 2, 0, 0, 1, 5UL);
        Assert.Null(CareerProse.Shipped.Story(Gang(), defence, 0));
    }

    /// <summary>Binds <see cref="CareerProse.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() => CareerProse.Shipped = CareerProse.Load(PoolPath);

    private static void AssertSlots(string[] texts, string[] known)
    {
        foreach (string text in texts)
        {
            foreach (Match m in Regex.Matches(text, @"\{(\w+)\}"))
            {
                Assert.True(known.Contains(m.Groups[1].Value), $"unknown slot {m.Value} in: {text}");
            }
        }
    }

    private static CareerState Gang()
    {
        var plane = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1 };
        return CareerState.New("Prose Gang", 0xB0A2D, new[] { plane }, new CareerTunes());
    }
}
