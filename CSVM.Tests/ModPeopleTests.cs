using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The player's own people. Every mistake in a file is skipped or put right with a reason. A person turns up once
/// a career, as a recruit, an ace or a captive, and stays when the pack is gone. None of the career's own draws moves.</summary>
public class ModPeopleTests
{
    private const ulong Seed = 0xB7;

    private static readonly byte[] Png = { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10 };

    // Every place is one of the player's people while one fits.
    private static readonly CareerTunes Always = new() { Crew = new() { ModPersonChance = 1 }, Market = new() { FittedPlaneChance = 0 }, StartingWear = 0 };

    private static readonly CareerTunes Never = Always with { Crew = Always.Crew with { ModPersonChance = 0 } };

    [Fact]
    public void AFile_GivesAPersonWhole_AndAPackIsItsFolder()
    {
        var people = Load(("aces/jack.json", """
            {
              "_note": "a note is no key", // nor is a comment
              "name": " Jack\n 'Hawk'  Harker ", "job": "pilot",
              "stats": { "deadeye": 6, "Talker": 2 }, "traits": ["Careful", "loyal"],
              "bio": "Flew the mail.", "image": "JACK.png", "keepColours": true, "appears": ["ace", "captive"], "gang": "black-hat",
            }
            """), ("aces/jack.png", null), ("crew.json", """[{ "name": "Mae Ott", "job": "Mechanic", "stats": { "Skill": 9 } }, { "name": "Al Roe", "job": "Gunner" }]"""));

        Assert.Empty(people.Skipped);
        Assert.Empty(people.Mended);
        Assert.Equal(new[] { "aces/Jack 'Hawk' Harker", "Al Roe", "Mae Ott" }, people.People.Select(p => p.Id));
        var jack = people.Find("ACES/jack 'hawk' harker")!;
        Assert.Equal((CrewRole.Pilot, 6, 2, PilotTraits.Careful | PilotTraits.Loyal), (jack.Job, jack.Stats["DeadEye"], jack.Stats["Talker"], jack.Traits));
        Assert.Equal(("Flew the mail.", "jack.png", true), (jack.Bio, Path.GetFileName(jack.Picture), jack.KeepColours));
        Assert.Equal((PersonPlaces.Ace | PersonPlaces.Captive, "black-hat"), (jack.Places, jack.Gang));

        // Without the key a person may turn up anywhere the job allows.
        var mae = people.Find("Mae Ott")!;
        Assert.Equal((PersonPlaces.Recruit | PersonPlaces.Captive, null, null, null), (mae.Places, mae.Traits, mae.Bio, mae.Picture));
        Assert.Empty(ModPeople.Open(Path.Combine(TestData.TempDir(), "none")).People);
    }

    [Theory]
    [InlineData("{ \"name\": \"Jack\", ", "")]
    [InlineData("[3]", "braces")]
    [InlineData("""{ "job": "Pilot" }""", "no name")]
    [InlineData("""{ "name": "  ", "job": "Pilot" }""", "no name")]
    [InlineData("""{ "name": "Jack", "job": "Barber" }""", "job Barber")]
    [InlineData("""{ "name": "Jack" }""", "job (none)")]
    [InlineData("""{ "name": "Jack", "job": "Captain" }""", "job Captain")]
    [InlineData("""{ "name": "Jack", "job": "1" }""", "job 1")]
    public void APersonWithoutANameOrAJob_IsSkipped_WithTheFileAndTheReason(string json, string reason)
    {
        var people = Load(("pack/bad.json", json), ("pack/good.json", """{ "name": "Mae Ott", "job": "Mechanic" }"""));

        Assert.Equal("pack/Mae Ott", Assert.Single(people.People).Id);
        var skipped = Assert.Single(people.Skipped);
        Assert.Equal("bad.json", Path.GetFileName(skipped.Source));
        Assert.Contains(reason, skipped.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ANameTakenInItsPack_IsSkipped_AndAnotherPackMayHaveIt()
    {
        const string Json = """{ "name": "Jack", "job": "Pilot" }""";
        var people = Load(("a/1.json", Json), ("a/2.json", Json.Replace("Jack", "JACK", StringComparison.Ordinal)), ("b/1.json", Json));
        Assert.Equal(new[] { "a/Jack", "b/Jack" }, people.People.Select(p => p.Id));
        Assert.Equal("2.json", Path.GetFileName(Assert.Single(people.Skipped).Source));
    }

    [Theory]
    [InlineData("\"stats\": { \"DeadEye\": 14 }", "DeadEye 14 becomes 9")]
    [InlineData("\"stats\": { \"DeadEye\": -2 }", "DeadEye -2 becomes 0")]
    [InlineData("\"stats\": { \"DeadEye\": 5.5 }", "DeadEye 5.5 becomes 6")]
    [InlineData("\"stats\": { \"DeadEye\": \"six\" }", "DeadEye is no number")]
    [InlineData("\"stats\": { \"Luck\": 6 }", "no stat Luck")]
    [InlineData("\"stats\": { \"Skill\": 6 }", "no stat Skill")]
    [InlineData("\"traits\": [\"Lazy\"]", "trait Lazy")]
    [InlineData("\"appears\": [\"bar\"]", "appears bar")]
    [InlineData("\"gang\": \"mine\"", "gang mine")]
    [InlineData("\"image\": \"gone.png\"", "image gone.png")]
    [InlineData("\"image\": \"../secret.png\"", "image ../secret.png")]
    [InlineData("\"image\": \"text.png\"", "image text.png is no picture")]
    public void AnyOtherMistake_IsPutRight_WithTheReason(string line, string reason)
    {
        var people = Load(("secret.png", null), ("pack/text.png", "no picture"), ("pack/jack.json", "{ \"name\": \"Jack\", \"job\": \"Pilot\", " + line + " }"));

        Assert.Empty(people.Skipped);
        var jack = Assert.Single(people.People);
        Assert.Contains(reason, Assert.Single(people.Mended).Reason, StringComparison.Ordinal);
        Assert.Equal((null, null, PersonPlaces.Recruit | PersonPlaces.Ace | PersonPlaces.Captive), (jack.Picture, jack.Gang, jack.Places));
        Assert.All(jack.Stats.Values, v => Assert.InRange(v, 0, CrewMember.MaxSkill));
    }

    [Fact]
    public void OnlyAPilot_IsAnAceOrHasTraits_AndLongTextsAreCut()
    {
        var people = Load(("p.json", $$"""{ "name": "{{new string('a', 90)}}", "job": "Surgeon", "traits": ["Loyal"], "appears": ["ace"], "bio": "{{new string('b', 5000)}}" }"""));
        var person = Assert.Single(people.People);
        Assert.Equal((ModPeople.MaxName, ModPeople.MaxBio), (person.Name.Length, person.Bio!.Length));
        Assert.Equal((null, PersonPlaces.Recruit | PersonPlaces.Captive), (person.Traits, person.Places));
        Assert.Equal(3, people.Mended.Count);
    }

    [Fact]
    public void ACareerWithoutPeople_AndOneTheyNeverReach_SaveTheSame()
    {
        string plain = CareerStore.Serialize(Gang(ModPeople.None, Always));
        Assert.Equal(plain, CareerStore.Serialize(Gang(Crowd(), Never)));
        Assert.DoesNotContain("\"person\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\"people\"", plain, StringComparison.Ordinal);

        // Where they turn up, every other hand is the one the career rolled.
        var (rolled, cast) = (Gang(ModPeople.None, Always), Gang(Load(("p.json", """{ "name": "Mae Ott", "job": "Mechanic", "appears": ["recruit"] }""")), Always));
        var pairs = Offers(rolled).Zip(Offers(cast)).ToList();
        Assert.Equal("Mae Ott", Assert.Single(pairs, p => p.First.Name != p.Second.Name).Second.Name);
        Assert.Equal(rolled.Rivals.Aces.Select(a => a.Name), cast.Rivals.Aces.Select(a => a.Name));
    }

    [Fact]
    public void ARecruit_HasTheFilesStats_AndTheRolledHandsForTheRest()
    {
        var people = Load(("p.json", """{ "name": "Jack", "job": "Pilot", "stats": { "DeadEye": 9, "Talker": 0 }, "traits": ["Greedy"], "bio": "Flew the mail.", "appears": ["recruit"] }"""));
        var state = Gang(people, Always);
        var (rolled, jack) = Offers(Gang(ModPeople.None, Always)).Zip(Offers(state)).Single(p => p.Second.Person != null);

        Assert.Equal(("Jack", "Jack", "Flew the mail.", PilotTraits.Greedy), (jack.Name, jack.Person, jack.Bio, jack.Traits));
        Assert.All(Enum.GetValues<PilotSkill>(), s => Assert.Equal(s == PilotSkill.DeadEye ? 9 : rolled[s], jack[s]));
        Assert.Equal(0, jack.Hidden!.Value.Talker);
        double mean = Enum.GetValues<PilotSkill>().Average(s => jack[s]);
        Assert.Equal((int)Math.Round(Always.Crew.WageFor(CrewRole.Pilot, mean) * Always.Crew.GreedyWageFactor, MidpointRounding.AwayFromZero), jack.Wage);

        // Hired, the hidden stat given stands.
        Assert.Equal(0, state.Hands.Enlist(jack).Hidden!.Value.Talker);
    }

    [Fact]
    public void APerson_TurnsUpOnce_AndNeverAgainOnceTheyLeft()
    {
        var state = Gang(Load(("p.json", """{ "name": "Mae Ott", "job": "Mechanic", "appears": ["recruit"] }""")), Always);
        Assert.Empty(state.People.Met);
        Assert.Single(Offers(state), r => r.Person != null);

        // Never hired, they come back on offer with the next week's recruits.
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        var mae = Assert.Single(Offers(state), r => r.Person != null);

        state.Hands.Enlist(mae);
        Assert.Equal("Mae Ott", Assert.Single(state.People.Met));
        Assert.True(state.Hands.Dismiss(mae.Id));
        state = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        state.People.Installed = Load(("p.json", """{ "name": "Mae Ott", "job": "Mechanic", "appears": ["recruit"] }"""));
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.DoesNotContain(Offers(state), r => r.Person != null);
    }

    [Fact]
    public void AnAce_FliesForTheGangNamed_AndIsThePersonWhenTheyDefect()
    {
        string gang = Gang(ModPeople.None, Always).Rivals.Aces.Last(a => !a.Law).Gang;
        var people = Load(("p.json", $$"""{ "name": "Jack", "job": "Pilot", "stats": { "DeadEye": 9 }, "bio": "Flew the mail.", "appears": ["ace"], "gang": "{{gang}}" }"""));
        var state = Gang(people, Always);
        var rolled = Gang(ModPeople.None, Always).Rivals;
        var ace = Assert.Single(state.Rivals.Aces, a => a.Person != null);
        var was = rolled.Ace(ace.Id)!;

        Assert.Equal(("Jack", gang, was.Airframe, was.Militia, was.Traits), (ace.Name, ace.Gang, ace.Airframe, ace.Militia, ace.Traits));
        Assert.DoesNotContain(Offers(state), r => r.Person != null);
        Assert.Contains("Jack", state.People.Met);

        // The store keeps the ace, and the recruited captive is the person whole.
        state = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        state.SettleAce(ace.Id, downed: true, bailed: true, threat: 1);
        state = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        var jack = state.Spoils.RecruitCaptive(0)!;
        Assert.Equal(("Jack", "Jack", "Flew the mail.", 9), (jack.Name, jack.Person, jack.Bio, jack[PilotSkill.DeadEye]));
        Assert.True(jack.Traits.HasFlag(PilotTraits.RivalAce));
        Assert.Equal(ace.Hidden, jack.Hidden);
    }

    [Fact]
    public void ACaptive_IsAPersonOfTheirKind_ThroughTheStoreAndIntoTheCrew()
    {
        var people = Load(("p.json", """[{ "name": "Jack", "job": "Pilot", "appears": ["captive"] }, { "name": "Mae Ott", "job": "Surgeon", "stats": { "Skill": 8 }, "bio": "Sews.", "appears": ["captive"] }]"""));
        var state = Gang(people, Always);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var taken = state.CompleteSortie(new SortieResult { PrimaryMet = false, Prizes = new List<CapturedPrize> { new(PrizeKind.Transport, "cargozep1", 3) } }).Captives!;

        Assert.Equal(new[] { "Jack", "Mae Ott" }, taken.Held.Select(c => c.Name(AceNames.Shipped)));
        Assert.All(taken.Released, c => Assert.Null(c.Hand));
        string saved = CareerStore.Serialize(state);
        state = CareerStore.Deserialize(saved)!;
        Assert.Equal(saved, CareerStore.Serialize(state));

        var mae = state.Spoils.RecruitCaptive(1)!;
        Assert.Equal((CrewRole.Surgeon, 8, "Sews.", state.Tunes.CaptiveRecruitMorale), (mae.Role, mae.Skill, mae.Bio, mae.Morale));
        Assert.Contains(mae, state.Hands.Crew);
    }

    [Fact]
    public void ACareer_KeepsItsPeople_WhenThePackIsGone()
    {
        var state = Gang(Crowd(), Always);
        var hired = state.Voyage.Recruits.Candidates.First(r => r.Person != null);
        Assert.NotNull(state.Hands.Hire(hired));
        state.FileHands();
        string saved = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(saved)!;
        loaded.People.Installed = ModPeople.None;
        loaded.FileHands();

        Assert.Equal(saved, CareerStore.Serialize(loaded));
        Assert.Equal(Offers(state).Select(r => (r.Name, r.Bio, r.Wage, r.File)), Offers(loaded).Select(r => (r.Name, r.Bio, r.Wage, r.File)));
        var member = loaded.Hands.Crew.Single(c => c.Person == hired.Person);
        Assert.Equal((hired.Name, hired.Bio, hired.Wage), (member.Name, member.Bio, member.Wage));

        // Without the picture the shipped photo stands in.
        Assert.NotNull(CrewFiles.Shipped.PhotoPath(member.File!));
    }

    [Fact]
    public void ASave_MayHoldAnyText_WhichIsCutOnReading()
    {
        var state = Gang(ModPeople.None, Always);
        var doc = JsonNode.Parse(CareerStore.Serialize(state))!;
        var hand = doc["crew"]!["members"]!.AsArray()[1]!;
        (hand["name"], hand["bio"], hand["person"]) = (new string('x', 9000), new string('y', 9000), "../../secret");
        var member = CareerStore.Deserialize(doc.ToJsonString())!.Hands.Crew[1];
        Assert.Equal((ModPeople.MaxName, ModPeople.MaxBio), (member.Name.Length, member.Bio!.Length));
        Assert.Null(Crowd().Find(member.Person));
    }

    [Fact]
    public void ABiography_IsWrittenSmaller_ThenCutAtAWord()
    {
        (string Text, float Size) Shown(string bio) => CareerCrewSpread.Biography(new CrewMember("Jack", CrewRole.Pilot) { Bio = bio });
        string Words(int letters) => string.Join(' ', Enumerable.Repeat("flying", (letters / 7) + 1))[..letters];

        Assert.Equal((Words(150), CareerLogbookChrome.DetailSize), Shown(Words(150)));
        var (whole, size) = Shown(Words(230));
        Assert.Equal(Words(230), whole);
        Assert.InRange(size, 10f, CareerLogbookChrome.DetailSize - 0.5f);

        var (cut, least) = Shown(Words(900));
        Assert.EndsWith("flying...", cut, StringComparison.Ordinal);
        Assert.InRange(cut.Length, 200, 320);
        Assert.True(CareerLogbookChrome.WordRows(cut, CareerCrewSpread.BioWidth, least, 0.5f) <= CareerCrewSpread.BioRows(least));

        // A text without spaces ends too.
        Assert.EndsWith("...", Shown(new string('空', 900)).Text, StringComparison.Ordinal);
        Assert.EndsWith("...", Shown(new string('w', 900)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePersonFlag_OpensTheCareersCrewPage_OverAScratchCareer()
    {
        var spec = SessionSpec.Parse(new[] { "--person=pack/Jack 'Hawk' Harker" });
        Assert.True(spec.Kind.ForceMenu);
        Assert.Equal(CareerPoseAid.Person + "pack/Jack 'Hawk' Harker", spec.Kind.MenuStartScreen);
        Assert.True(CareerPoseAid.IsAid(spec.Kind.MenuStartScreen));
    }

    private static IEnumerable<CrewMember> Offers(CareerState state) => state.Voyage.Ports.SelectMany(p => p.Recruits.Candidates);

    private static ModPeople Crowd() => Load(("p.json", new JsonArray(Enumerable.Range(0, 60).Select(n => (JsonNode)new JsonObject
    {
        ["name"] = "Person " + n,
        ["job"] = (n % 2 == 0 ? CrewRole.Pilot : CrewRole.Gunner).ToString(),
        ["bio"] = "Number " + n,
    }).ToArray()).ToJsonString()));

    private static CareerState Gang(ModPeople people, CareerTunes tunes) => CareerState.New("People Gang", Seed, Enumerable.Range(0, 2).Select(i =>
        new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern }), tunes, people: people);

    // The people of a scratch folder; a file without text is a picture.
    private static ModPeople Load(params (string Path, string? Text)[] files)
    {
        string root = TestData.TempDir();
        foreach (var (path, text) in files)
        {
            string file = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, text == null ? Png : System.Text.Encoding.UTF8.GetBytes(text));
        }

        return ModPeople.Open(root);
    }
}
