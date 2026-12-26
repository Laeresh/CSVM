using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The committed prose pool and the stories drawn from it. Every job a faction offers, every event kind with
/// a story of its own, every faction and every port has its cells. So does every base defence kind. Every slot is one the game fills.
/// A contract's story is the same on every read, with no slot left unfilled. A story about a ship names it once.</summary>
public class CareerProseTests
{
    private static readonly string PoolPath = Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_prose.json");

    // The slots CareerProse fills, by the part of the pool that may use them.
    private static readonly string[] StorySlots = { "employer", "target", "target_epithet", "place", "port", "fee", "ship" };
    private static readonly string[] TailSlots = { "direction", "ace", "target", "place" };
    private static readonly string[] EventSlots = { "port", "place", "crew", "rival", "ship" };
    private static readonly string[] DefenceSlots = { "raiders", "port", "place", "crew", "ship" };

    // The jobs and events whose contract flies a named hull.
    private static readonly JobType[] ShipJobs = { JobType.ClientDefence, JobType.Escort, JobType.ZeppelinAssault, JobType.CargoRaid };
    private static readonly EventSortieKind[] ShipEvents = { EventSortieKind.MerchantDefence, EventSortieKind.MerchantRaid, EventSortieKind.Hunters };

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

        // A broker goes by its own name.
        foreach (var faction in Factions.Shipped.All.Where(f => f.Kind != FactionKind.Broker))
        {
            Cell("factions", faction.Id, "names");
            Cell("factions", faction.Id, "epithets");
        }

        // Every pair, since a broker's contract hires any faction for any job the board offers.
        foreach (var job in Enum.GetValues<JobType>().Where(j => j is not (JobType.Defence or JobType.Exhibition)))
        {
            // An air race is only ever a nation's, the world's owner.
            foreach (var kind in Factions.Shipped.All.Select(f => f.Kind).Distinct().Where(k => k != FactionKind.Broker).Where(k => job != JobType.AirRace || k == FactionKind.Nation))
            {
                AssertSlots(Cell("jobs", job.ToString(), kind.ToString(), "story"), StorySlots);
                AssertShip(Cell("jobs", job.ToString(), kind.ToString(), "story"), ShipJobs.Contains(job));
                AssertSlots(Cell("jobs", job.ToString(), kind.ToString(), "tail"), TailSlots);
            }
        }

        // A broker hires only for the steps of a chain.
        foreach (var job in ContractBoard.BrokerJobs)
        {
            AssertSlots(Cell("jobs", job.ToString(), "Broker", "story"), StorySlots);
            AssertSlots(Cell("jobs", job.ToString(), "Broker", "tail"), TailSlots);
        }

        foreach (var kind in Enum.GetValues<EventSortieKind>().Where(k => k != EventSortieKind.CameraPlane))
        {
            AssertSlots(Cell("events", kind.ToString(), "story"), EventSlots);
            AssertShip(Cell("events", kind.ToString(), "story"), ShipEvents.Contains(kind));
        }

        // Every base defence a career can launch, so none falls back to the generated lines.
        foreach (var kind in Enum.GetValues<DefenceKind>())
        {
            AssertSlots(Cell("defences", kind.ToString(), "story"), DefenceSlots);

            // The fighters fly the crossing without the ship, so some of its stories speak of no ship.
            var texts = Cell("defences", kind.ToString(), "story");
            AssertShip(kind == DefenceKind.Crossing ? texts.Where(t => Regex.IsMatch(t, "zeppelin|airship|ship\\}", RegexOptions.IgnoreCase)).ToArray() : texts, true);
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

    // #468/#508: a base defence and each ambush brief with the crew chief's story alone, naming who raids, the port and where.
    [Theory]
    [InlineData(DefenceKind.Ambush, "kapuai")]
    [InlineData(DefenceKind.Crossing, "hollywood")]
    [InlineData(DefenceKind.Overland, "sky-haven")]
    [InlineData(DefenceKind.Collectors, "manhattan")]
    [InlineData(DefenceKind.Hunt, "manhattan")]
    public void ABaseDefence_OrAnAmbush_BriefsWithItsStory_NamingTheRaidersAndWhere(DefenceKind kind, string portId)
    {
        var career = new CareerFeature(() => new CareerStore(Path.Combine(TestData.TempDir(), "Careers")), newSeed: () => 7);
        Assert.True(career.Start("Prose Gang"));
        var state = career.Current!;
        Assert.True(state.Zeppelin.Rename("St. mary Night Heron"));
        var port = CareerPorts.Of(portId)!;
        (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (port, kind);
        var defence = state.Jobs.TakeDefence()!;
        var mission = new MissionSpec
        {
            Job = JobType.Defence, Threat = defence.Threat, Seed = defence.Seed, Centre = new Vector3(0f, 0f, -3000f), PlayerStart = Vector3.Zero,
            PlayerHeadingDeg = 0f, WingmanSeats = 0, Enemies = Array.Empty<EnemyFlight>(), Targets = Array.Empty<TargetPlacement>(),
            Objectives = new[] { new MissionObjective(ObjectiveKind.DestroyWave, true) }, ReserveTrigger = ReserveTrigger.HalfFirstWaveDown,
            ReserveDelaySeconds = 0, Budget = 0, Spent = 0, OnTheWay = kind is DefenceKind.Crossing or DefenceKind.Overland ? kind : null,
        };

        string story = Assert.Single(new CSVM.UI.Campaign.CareerSortieDraft(career, mission, null, _ => 0).Briefing);
        string? party = CareerSorties.DefenceFaction(kind, port, state.Notoriety.HeatRegion, defence.Seed);
        string[] raiders = party == null ? new[] { "raiders under no flag" } : Pool("factions", party, "names");
        Assert.Contains(raiders, r => story.Contains(r, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(port.Name, story, StringComparison.Ordinal);
        string[] places = kind switch
        {
            DefenceKind.Ambush => Pool("ports", portId, "areas"),
            DefenceKind.Overland => new[] { "over " + CareerPorts.PlaceOf(defence.Generated) },
            _ => new[] { string.Empty },
        };
        Assert.Contains(places, p => story.Contains(p, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("threat", story, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain('{', story);

        // The gang's own ship by the name its player gave it, letter for letter.
        Assert.True(kind == DefenceKind.Crossing || Regex.Count(story, "[Tt]he St\\. mary Night Heron") == 1, story);

        // The slip's head and THE JOB's: one met on the way is an ambush.
        Assert.Equal(kind is DefenceKind.Crossing or DefenceKind.Overland ? "AMBUSH" : "BASE DEFENCE",
            CareerContractsContent.JobHead(state, defence, career.Weather).Title);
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

    // A story about a ship names it once, by its article. The word that stands in for a missing name ("zeppelin") never follows itself.
    private static void AssertShip(string[] texts, bool named)
    {
        Assert.All(texts, text =>
        {
            Assert.True(Regex.Count(text, @"\{ship\}") == (named ? 1 : 0), text);
            Assert.True(!named || Regex.IsMatch(text, @"\b[Tt]he \{ship\}"), text);
            Assert.False(Regex.IsMatch(text, @"\b(zeppelin|airship|ship),? the \{ship\}|\{ship\},? (zeppelin|airship)"), text);
        });
    }

    // The pool's strings at a path.
    private static string[] Pool(params string[] path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(PoolPath));
        var node = doc.RootElement;
        foreach (string step in path)
        {
            node = node.GetProperty(step);
        }

        return node.EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    private static CareerState Gang()
    {
        var plane = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1 };
        return CareerState.New("Prose Gang", 0xB0A2D, new[] { plane }, new CareerTunes());
    }
}
