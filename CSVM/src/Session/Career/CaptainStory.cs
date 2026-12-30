using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>One answer of the interview. The save keeps <paramref name="Key"/>, the button reads <paramref name="Say"/> and the
/// article prints <paramref name="Print"/>. Only an answer to <see cref="CaptainQuestion.Seen"/> has a <paramref name="Headline"/>. Each of
/// <paramref name="Stats"/> gains a point.</summary>
public sealed record CaptainAnswer(string Key, string? Say, string Print, string? Headline, IReadOnlyList<PilotSkill>? Stats);

/// <summary>A printed article: the newspaper's name, the headline and the sentences. <paramref name="Sentences"/> holds the opening, then
/// one entry a <see cref="CaptainQuestion"/>, empty while it is unanswered.</summary>
public sealed record CaptainArticle(string Paper, string Headline, IReadOnlyList<string> Sentences)
{
    /// <summary>The article as one text.</summary>
    public string Text => string.Join(' ', Sentences.Where(s => s.Length > 0));
}

/// <summary>
/// The interview with a new captain and the newspaper article it makes, from the committed <c>CSVM/data/career_captain.json</c>,
/// written for the remake. ⚠ The original's own newspaper is the Aloha Daily: never use its name or its art here.
/// </summary>
public sealed partial class CaptainStory
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_captain.json";

    /// <summary>What each of the captain's stats starts at, the points the player places over the answers', and the most a stat starts
    /// at with both.</summary>
    public const int FirstRating = 1, OwnPoints = 4, MostFirst = 6;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };

    private static CaptainStory? _shipped;

    private readonly Doc _doc;

    private CaptainStory(Doc doc) => _doc = doc;

    /// <summary>The committed texts, read on first use. The test assembly binds them from the repository's file, since
    /// <c>res://</c> needs the engine.</summary>
    public static CaptainStory Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    public static CaptainStory Parse(string json) => new(JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc());

    /// <summary>The committed file. A missing or unreadable one gives no questions, and an empty article.</summary>
    public static CaptainStory Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Warn("core", $"career: cannot read the captain's interview at {path} ({e.Message}), the article stays empty");
            return new CaptainStory(new Doc());
        }
    }

    /// <summary>The captain <paramref name="name"/> a career rolled, as the page first shows them: nothing answered, in a photo that goes
    /// with the name (<see cref="StandIn"/>).</summary>
    public static OwnCaptain Named(string name, CrewFiles files, IReadOnlySet<string> inUse)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(files);
        return StandIn(OwnCaptain.Of(name, PronounOf(name.Split(' ')[0], files)), files, inUse);
    }

    /// <summary><paramref name="captain"/> in the first shipped photo that goes with the pronoun and that <paramref name="inUse"/> lacks.</summary>
    public static OwnCaptain StandIn(OwnCaptain captain, CrewFiles files, IReadOnlySet<string> inUse)
    {
        ArgumentNullException.ThrowIfNull(captain);
        ArgumentNullException.ThrowIfNull(files);
        return captain with { Photo = files.PilotPhotos(captain.Pronoun == CaptainPronoun.She).FirstOrDefault(p => !inUse.Contains(p)) };
    }

    /// <summary>Where <paramref name="dice"/> places the captain's <see cref="OwnPoints"/> over <paramref name="stats"/>, the answers' own.</summary>
    public static int[] Place(CareerDice dice, IReadOnlyList<int> stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var placed = new int[stats.Count];
        for (int i = 0; i < OwnPoints; i++)
        {
            // Draws 17 on: Roll's end at 16.
            var open = Enumerable.Range(0, placed.Length).Where(s => stats[s] + placed[s] < MostFirst).ToList();
            placed[open[dice.Range(17 + i, 0, open.Count - 1)]]++;
        }

        return placed;
    }

    /// <summary>What the reporter asks for <paramref name="question"/>.</summary>
    public string Ask(CaptainQuestion question) => _doc.Questions.GetValueOrDefault(question)?.Ask ?? string.Empty;

    public IReadOnlyList<CaptainAnswer> Answers(CaptainQuestion question) => _doc.Questions.GetValueOrDefault(question)?.Answers ?? new List<CaptainAnswer>();

    /// <summary>The answer <paramref name="captain"/> gave to <paramref name="question"/>, or null for none or one the file lacks.</summary>
    public CaptainAnswer? Given(OwnCaptain captain, CaptainQuestion question)
    {
        ArgumentNullException.ThrowIfNull(captain);
        return captain.Answers.TryGetValue(question, out string? key) ? Answers(question).FirstOrDefault(a => a.Key == key) : null;
    }

    /// <summary>The stats <paramref name="captain"/>'s answers give, in <see cref="PilotSkill"/> order: <see cref="FirstRating"/> in each and
    /// each answer's points.</summary>
    public int[] Stats(OwnCaptain captain)
    {
        var stats = new int[CrewMember.StatCount];
        Array.Fill(stats, FirstRating);
        foreach (var skill in Enum.GetValues<CaptainQuestion>().SelectMany(q => Given(captain, q)?.Stats ?? []))
        {
            stats[(int)skill]++;
        }

        return stats;
    }

    /// <summary>The article about <paramref name="captain"/>. A question without an answer leaves its sentence empty, so the page can
    /// show the article growing.</summary>
    public CaptainArticle Print(OwnCaptain captain, string gang, CareerOptions options)
    {
        ArgumentNullException.ThrowIfNull(captain);
        ArgumentNullException.ThrowIfNull(options);
        string words = captain.Words ?? Given(captain, CaptainQuestion.Words)?.Print ?? string.Empty;
        string last = captain.Last.Length > 0 ? captain.Last : captain.First;
        var (they, them, their) = captain.Pronoun switch
        {
            CaptainPronoun.He => ("he", "him", "his"),
            CaptainPronoun.She => ("she", "her", "her"),
            _ => ("they", "them", "their"),
        };
        var sentences = new[] { CaptainQuestion.From, CaptainQuestion.Before, CaptainQuestion.Left, CaptainQuestion.Seen }
            .Select(q => Given(captain, q)?.Print)
            .Prepend($"{_doc.Opening} {_doc.Positions.GetValueOrDefault(options.Position)}".Trim())
            .Append(words.Length > 0 ? _doc.Closing : null);
        return new CaptainArticle(_doc.Papers.GetValueOrDefault(options.Region) ?? string.Empty,
            Fill(Given(captain, CaptainQuestion.Seen)?.Headline ?? string.Empty), sentences.Select(s => Fill(s ?? string.Empty)).ToList());

        // One pass over the committed text. ⚠ Never fill a filled text again: the names, the gang and the words are the player's
        // own and may hold a brace.
        string Fill(string text) => Slot().Replace(text, m => m.Groups[1].Value switch
        {
            "name" => captain.Name,
            "first" => captain.First.Length > 0 ? captain.First : last,
            "last" => last,
            "tag" => captain.Call.Length > 0 ? captain.Call : last,
            "gang" => gang,
            "words" => words,
            "they" => they,
            "them" => them,
            "their" => their,
            "They" => Capital(they),
            "Their" => Capital(their),
            _ => m.Value,
        });
    }

    /// <summary>A whole captain from <paramref name="dice"/>: a crew name, the pronoun and a photo that go with the first name, and an
    /// answer to every question. The photo is one that <paramref name="inUse"/> lacks while there is one.</summary>
    public OwnCaptain Roll(CareerDice dice, CrewFiles files, IReadOnlySet<string> inUse)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(inUse);

        // Draws 0, 1 and 8 are the name's.
        var (first, call, last) = CrewMember.RollName(dice, Array.Empty<string>());
        var pronoun = PronounOf(first, files);
        bool woman = pronoun == CaptainPronoun.She || (pronoun == CaptainPronoun.They && dice.Unit(10) < 0.5);
        var photos = files.PilotPhotos(woman);
        var free = photos.Where(p => !inUse.Contains(p)).DefaultIfEmpty(photos.FirstOrDefault()).ToList();
        return new OwnCaptain(first, call, last, pronoun)
        {
            Photo = free[dice.Range(11, 0, free.Count - 1)],
            Answers = Enum.GetValues<CaptainQuestion>().Where(q => Answers(q).Count > 0)
                .ToDictionary(q => q, q => Answers(q)[dice.Range(12 + (int)q, 0, Answers(q).Count - 1)].Key),
        };
    }

    private static CaptainPronoun PronounOf(string first, CrewFiles files) =>
        files.IsWoman(first) switch { true => CaptainPronoun.She, false => CaptainPronoun.He, null => CaptainPronoun.They };

    private static string Capital(string word) => char.ToUpperInvariant(word[0]) + word[1..];

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Slot();

    private sealed class Doc
    {
        public Dictionary<CareerRegion, string> Papers { get; set; } = new();

        public string Opening { get; set; } = string.Empty;

        public Dictionary<StartingPosition, string> Positions { get; set; } = new();

        public string Closing { get; set; } = string.Empty;

        public Dictionary<CaptainQuestion, Interview> Questions { get; set; } = new();
    }

    private sealed class Interview
    {
        public string Ask { get; set; } = string.Empty;

        public List<CaptainAnswer> Answers { get; set; } = new();
    }
}
