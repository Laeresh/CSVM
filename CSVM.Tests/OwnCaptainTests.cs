using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The captain the player makes. Every interview prints a whole article, the save keeps the captain and cuts what is too
/// long, and nothing the seed rolls moves for it.</summary>
public class OwnCaptainTests
{
    private const ulong Seed = 0xCA7;

    private static readonly CaptainQuestion[] Asked = Enum.GetValues<CaptainQuestion>();

    private static string StoryPath => Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_captain.json");

    private static OwnCaptain Edna => new("Edna", "Bandit", "Iverson", CaptainPronoun.She)
    {
        Answers = new Dictionary<CaptainQuestion, string>
        {
            [CaptainQuestion.From] = "harbour", [CaptainQuestion.Before] = "freight", [CaptainQuestion.Left] = "crash",
            [CaptainQuestion.Seen] = "joke", [CaptainQuestion.Words] = "taller",
        },
    };

    [Fact]
    public void AnArticle_ReadsWhole()
    {
        var article = CaptainStory.Shipped.Print(Edna, "Night Herons", CareerOptions.Default);

        Assert.Equal(("The Island Lantern", "Bandit leaves the ground at last"), (article.Paper, article.Headline));
        Assert.Equal(
            "Edna 'Bandit' Iverson has taken command of a gang called Night Herons and is looking for work. The zeppelin was bought on a moneylender's loan, and "
            + "the first payment is due soon. Iverson comes from a harbour town, where the family mended fishing nets. She hauled freight at night, and nobody at "
            + "the airfield asked what was in the crates. That ended with a crash that she blamed on the weather and the weather office blamed on her. Her first "
            + "landing here took three attempts and part of a fence. Before leaving, Iverson had one thing to add: \"Write that I am taller.\"",
            article.Text);
    }

    [Fact]
    public void EveryInterview_PrintsWithoutAnEmptySlot_AtAPagesLength()
    {
        var story = CaptainStory.Shipped;
        var keys = Asked.Select(q => story.Answers(q).Select(a => a.Key).ToList()).ToList();
        Assert.All(keys, k => Assert.Equal(5, k.Distinct().Count()));
        Assert.All(Asked, q => Assert.NotEmpty(story.Ask(q)));
        var regions = Enum.GetValues<CareerRegion>();
        var positions = Enum.GetValues<StartingPosition>();
        for (int i = 0; i < 3125 * 3; i++)
        {
            int pick = i / 3;
            var captain = new OwnCaptain("Edna", i % 2 == 0 ? "Bandit" : null, "Iverson", (CaptainPronoun)(i % 3))
            {
                Answers = Asked.ToDictionary(q => q, q => keys[(int)q][pick / (int)Math.Pow(5, (int)q) % 5]),
            };
            var article = story.Print(captain, "Night Herons", new CareerOptions(regions[pick % regions.Length], positions[(pick / 7) % positions.Length]));
            int words = article.Text.Split(' ').Length;
            Assert.True(
                words is >= 80 and <= 130 && article.Paper.Length > 0 && article.Headline.Length > 0
                && !(article.Paper + article.Headline + article.Text).AsSpan().ContainsAny('{', '}') && !article.Text.Contains("  ", StringComparison.Ordinal),
                $"{words} words: {article}");
        }
    }

    [Fact]
    public void TheFirstFourQuestions_GiveTwoStatsEach_AndTheNamesFitTheirCaps()
    {
        var story = CaptainStory.Shipped;
        foreach (var question in Asked)
        {
            Assert.All(story.Answers(question), a =>
            {
                Assert.Equal(question == CaptainQuestion.Words ? 0 : 2, a.Stats?.Distinct().Count() ?? 0);
                Assert.Equal(question == CaptainQuestion.Words, a.Say == null);
                Assert.Equal(question == CaptainQuestion.Seen, a.Headline != null);
                Assert.Equal(a.Key, OwnCaptain.KeyOf(a.Key));
                Assert.True(question != CaptainQuestion.Words || a.Print.Length <= OwnCaptain.MaxWords);
            });
        }

        // No stat is the answer to everything: each gets 6 or 7 of the 40 points.
        Assert.All(Asked.SelectMany(story.Answers).SelectMany(a => a.Stats ?? Array.Empty<PilotSkill>()).GroupBy(s => s), g => Assert.InRange(g.Count(), 6, 7));
        Assert.Equal(ModPeople.MaxName, new OwnCaptain(new string('a', 99), new string('b', 99), new string('c', 99), CaptainPronoun.He).Name.Length);
    }

    [Fact]
    public void ThePlayersOwnTexts_AreNeverFilledAgain()
    {
        var captain = new OwnCaptain("{last}", null, "{gang}", CaptainPronoun.They) { Answers = Edna.Answers, Words = "{name}" };

        string text = CaptainStory.Shipped.Print(captain, "{they}", CareerOptions.Default).Text;

        Assert.StartsWith("{last} {gang} has taken command of a gang called {they} and", text, StringComparison.Ordinal);
        Assert.EndsWith("Before leaving, {gang} had one thing to add: \"{name}\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInterviewHalfDone_LeavesItsSentencesOut()
    {
        var captain = new OwnCaptain("Lou", null, null, CaptainPronoun.They)
        {
            Answers = new Dictionary<CaptainQuestion, string> { [CaptainQuestion.From] = "farm", [CaptainQuestion.Before] = "no such answer" },
        };

        var article = CaptainStory.Shipped.Print(captain, "Herons", CareerOptions.Default);

        Assert.EndsWith("Lou grew up on a wheat farm and drove a tractor before they could read.", article.Text, StringComparison.Ordinal);
        Assert.Empty(article.Headline);
    }

    [Theory]
    [InlineData("Edna 'Bandit' Iverson", "Edna", "Bandit", "Iverson")]
    [InlineData("Ida Quill", "Ida", "", "Quill")]
    [InlineData("Rook", "Rook", "", "")]
    [InlineData("Pat 'Doc' O'Hara", "Pat", "Doc", "O'Hara")]
    public void ARolledName_ComesApart_AndTogetherAgain(string name, string first, string call, string last)
    {
        var captain = OwnCaptain.Of(name, CaptainPronoun.They);
        Assert.Equal((first, call, last, name), (captain.First, captain.Call, captain.Last, captain.Name));
        Assert.Throws<ArgumentException>(() => new OwnCaptain(" ", "Doc", "\n", CaptainPronoun.They));
    }

    [Fact]
    public void ASave_KeepsTheCaptain_AndASnapshotLeavesTheOwnPictureOut()
    {
        var state = Gang();
        Assert.DoesNotContain("\"captain\":", CareerStore.Serialize(state), StringComparison.Ordinal);
        var greys = Enumerable.Range(0, OwnCaptain.PictureWidth * OwnCaptain.PictureHeight).Select(i => (byte)(i * 31)).ToArray();
        state.MakeCaptain(Edna with { Words = "We fly on Monday.", Photo = "pilot_woman_03", Picture = OwnCaptain.Pack(greys) });

        string text = CareerStore.Serialize(state);
        var read = CareerStore.Deserialize(text)!;

        Assert.Equal(text, CareerStore.Serialize(read));
        Assert.Equal("Edna 'Bandit' Iverson", read.Hands.Captain.Name);
        var captain = read.OwnCaptain!;
        Assert.Equal((CaptainPronoun.She, "We fly on Monday.", "pilot_woman_03"), (captain.Pronoun, captain.Words, captain.Photo));
        Assert.Equal(Edna.Answers.OrderBy(a => a.Key), captain.Answers.OrderBy(a => a.Key));
        Assert.Equal(greys, OwnCaptain.Unpack(captain.Picture));
        Assert.Null(CareerStore.Deserialize(CareerStore.Serialize(state, _ => null))!.OwnCaptain!.Picture);
    }

    [Fact]
    public void AForeignSave_IsCutToSize_AndItsBadPictureIsLeftOut()
    {
        var state = Gang();
        state.MakeCaptain(Edna);
        var save = JsonNode.Parse(CareerStore.Serialize(state))!;
        var captain = save["captain"]!;
        (captain["first"], captain["words"]) = (new string('x', 5000), "a\n" + new string('y', 5000));
        captain["answers"]!["From"] = new string('z', 5000);
        captain["picture"] = "mine";
        foreach (string? picture in new[] { null, "no base64 !", Convert.ToBase64String(new byte[100]) })
        {
            save["pictures"] = new JsonObject { ["mine"] = picture };
            var read = CareerStore.Deserialize(save.ToJsonString())!.OwnCaptain!;
            Assert.Null(read.Picture);
            Assert.Equal((OwnCaptain.MaxFirst, OwnCaptain.MaxWords), (read.First.Length, read.Words!.Length));
            Assert.True(read.Answers[CaptainQuestion.From].Length <= 20);
        }

        // A captain without a name, or with a pronoun there is none of, is a broken save.
        (captain["first"], captain["last"]) = (string.Empty, string.Empty);
        Assert.Null(CareerStore.Deserialize(save.ToJsonString()));
    }

    [Fact]
    public void MakingACaptain_MovesNobodyElse_AndTakesThePhoto()
    {
        CareerState rolled = Gang(), made = Gang();
        made.MakeCaptain(Edna);
        string Others(CareerState s) => string.Join('|', s.Hands.Crew.Skip(1).Concat(s.Voyage.Recruits.Candidates).Select(m => m.Name + m.Wage));
        Assert.Equal(Others(rolled), Others(made));

        rolled.FileHands();
        string taken = rolled.Hands.Crew.First(m => m.IsPilot).File!.Photo!;
        made.MakeCaptain(Edna with { Photo = taken });
        made.FileHands();

        Assert.DoesNotContain(made.Hands.Crew.Skip(1), m => m.File!.Photo == taken);
        Assert.Null(made.Hands.Captain.File);

        // A captain changed later takes a recruit's face, and the recruit another.
        var ashore = made.Voyage.Recruits.Candidates.First(m => m.IsPilot);
        string theirs = ashore.File!.Photo!;
        made.MakeCaptain(Edna with { Photo = theirs });
        made.FileHands();
        Assert.NotEqual(theirs, ashore.File!.Photo);
        Assert.NotNull(ashore.File.Photo);
    }

    [Fact]
    public void ARolledCaptain_IsWhole_AndItsPhotoGoesWithTheName()
    {
        var files = CrewFiles.Shipped;
        var used = files.PilotPhotos(true).Skip(1).Concat(files.PilotPhotos(false).Skip(1)).ToHashSet();
        var captains = Enumerable.Range(0, 300).Select(i => CaptainStory.Shipped.Roll(CareerDice.For(Seed, "test", i), files, used)).ToList();

        Assert.All(captains, c =>
        {
            Assert.Equal(Asked, c.Answers.Keys.Order());
            Assert.All(Asked, q => Assert.NotNull(CaptainStory.Shipped.Given(c, q)));
            Assert.DoesNotContain(c.Photo!, used);
            Assert.True(files.IsWoman(c.First) is not { } woman || files.PilotPhotos(woman).Contains(c.Photo));
            Assert.Equal(files.IsWoman(c.First) switch { true => CaptainPronoun.She, false => CaptainPronoun.He, null => CaptainPronoun.They }, c.Pronoun);
        });
        Assert.All(Asked, q => Assert.Equal(5, captains.Select(c => c.Answers[q]).Distinct().Count()));
    }

    [Fact]
    public void TheFolder_ListsPicturesAlone_ByName()
    {
        string folder = TestData.TempDir();
        byte[] png = { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10 };
        File.WriteAllBytes(Path.Combine(folder, "b.PNG"), png);
        File.WriteAllBytes(Path.Combine(folder, "a.jpg"), new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 });
        File.WriteAllText(Path.Combine(folder, "note.png"), "no picture");
        File.WriteAllBytes(Path.Combine(folder, "c.gif"), png);

        Assert.Equal(new[] { "a.jpg", "b.PNG" }, CaptainPictures.In(folder).Select(Path.GetFileName));
        Assert.Empty(CaptainPictures.In(Path.Combine(folder, "none")));
        Assert.Empty(CaptainPictures.In(null));
    }

    [Fact]
    public void EveryInterview_GivesEightPoints_AndTheFourPlacedFitUnderTheCap()
    {
        var story = CaptainStory.Shipped;
        var keys = Asked.Select(q => story.Answers(q).Select(a => a.Key).ToList()).ToList();
        for (int i = 0; i < 625; i++)
        {
            var stats = story.Stats(Edna with { Answers = Asked.Take(4).ToDictionary(q => q, q => keys[(int)q][i / (int)Math.Pow(5, (int)q) % 5]) });
            Assert.Equal((CrewMember.StatCount + 8, 1), (stats.Sum(), Math.Min(1, stats.Min())));
            var placed = CaptainStory.Place(CareerDice.For(Seed, "own-captain", i), stats);
            Assert.Equal(CaptainStory.OwnPoints, placed.Sum());
            Assert.True(stats.Zip(placed, (a, b) => a + b).Max() <= CaptainStory.MostFirst);
        }

        // The parting words give none.
        Assert.Equal(CrewMember.StatCount, story.Stats(Edna with { Answers = new Dictionary<CaptainQuestion, string> { [CaptainQuestion.Words] = "taller" } }).Sum());
    }

    [Fact]
    public void ARunningCareersCaptain_SettlesOnce_AndIsPaidForTheSortiesFlown()
    {
        var state = Gang();
        var fliers = new Dictionary<int, int> { [0] = state.Hands.Captain.Id };
        var sortie = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Kills = 1 } } };
        state.Hands.AwardExperience(sortie, fliers);
        state.Hands.AwardExperience(sortie, fliers);

        // Until then 1 in each and nothing banked, also after a change of name alone.
        state.MakeCaptain(Edna);
        state = Reloaded(state);
        Assert.Equal((false, 0, "1 1 1 1 1 1"), (state.Hands.Captain.Settled, state.Hands.Captain.Experience, Ratings(state)));

        // Two sorties and two kills are 40: the first level's 30, and 10 banked toward the next.
        state.MakeCaptain(Edna, new[] { 2, 3, 6, 3, 3, 1 });
        Assert.Equal((1, 10, 2, "2 3 6 3 3 1"), (state.Hands.Captain.Level, state.Hands.Captain.Experience, state.Hands.Captain.StatPoints, Ratings(state)));
        state.MakeCaptain(Edna, new[] { 6, 6, 3, 1, 1, 1 });
        state = Reloaded(state);
        state.MakeCaptain(Edna, new[] { 6, 6, 3, 1, 1, 1 });
        Assert.Equal((1, 10, 2, "2 3 6 3 3 1"), (state.Hands.Captain.Level, state.Hands.Captain.Experience, state.Hands.Captain.StatPoints, Ratings(state)));

        // From here a sortie pays the captain, and a point raises no wage.
        state.Hands.AwardExperience(sortie, new Dictionary<int, int> { [0] = state.Hands.Captain.Id });
        Assert.Equal(30, state.Hands.Captain.Experience);
        Assert.True(state.Hands.RaiseSkill(state.Hands.Captain.Id, PilotSkill.SixthSense));
        Assert.Equal((0, 1, "2 3 6 3 3 2"), (state.Hands.Captain.Wage, state.Hands.Captain.StatPoints, Ratings(state)));

        static CareerState Reloaded(CareerState state) => CareerStore.Deserialize(CareerStore.Serialize(state))!;
        static string Ratings(CareerState state) => string.Join(' ', Enum.GetValues<PilotSkill>().Select(s => state.Hands.Captain[s]));
    }

    /// <summary>Binds <see cref="CaptainStory.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() => CaptainStory.Shipped = CaptainStory.Load(StoryPath);

    private static CareerState Gang() =>
        CareerState.New("Night Herons", Seed, Enumerable.Range(0, 3).Select(i => CareerState.Starter(0, i, null)), people: ModPeople.None);
}
