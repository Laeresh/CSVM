using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Flight.Hangar;
using CSVM.Spec;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>Where a modded person may turn up in a career; a file names them in lower case.</summary>
[Flags]
public enum PersonPlaces
{
    None = 0,

    /// <summary>On offer at a port.</summary>
    Recruit = 1,

    /// <summary>Flying for a rival gang, a pilot alone.</summary>
    Ace = 2,

    /// <summary>Taken with a prize.</summary>
    Captive = 4,
}

/// <summary>
/// One person of a player's <c>Mods/People</c>, as the file gives them. <paramref name="Id"/> is the pack and the name.
/// Whatever the file leaves out is null or missing, and the hand whose place they take fills it (<see cref="As"/>).
/// </summary>
public sealed record ModPerson(string Id, string Name, CrewRole Job)
{
    /// <summary>The ratings given, 0 to <see cref="CrewMember.MaxSkill"/>, by stat name without case.</summary>
    public IReadOnlyDictionary<string, int> Stats { get; init; } = new Dictionary<string, int>();

    public PilotTraits? Traits { get; init; }

    public string? Bio { get; init; }

    /// <summary>The picture's path as its folder lists it, never built from the file's text.</summary>
    public string? Picture { get; init; }

    /// <summary>Whether the picture keeps its own colours in place of the photos' brown.</summary>
    public bool KeepColours { get; init; }

    public PersonPlaces Places { get; init; }

    /// <summary>The faction id of the only rival an ace flies for, or null for any.</summary>
    public string? Gang { get; init; }

    /// <summary>This person in the place of <paramref name="rolled"/>, a pilot for a pilot or ground crew for ground crew. The
    /// rolled hand's stats and traits stand where the file gives none, and <paramref name="dice"/> draws the hidden stats left out.</summary>
    internal CrewMember As(CrewMember rolled, CareerDice dice, CareerTunes tunes)
    {
        bool pilot = Job == CrewRole.Pilot;
        var ratings = Enum.GetValues<PilotSkill>().Select(s => Stats.GetValueOrDefault(s.ToString(), rolled[s])).ToArray();
        int skill = pilot ? 0 : Stats.GetValueOrDefault(nameof(CrewMember.Skill), rolled.Skill);
        var traits = pilot ? Traits ?? rolled.Traits : PilotTraits.None;
        double wage = tunes.Crew.WageFor(Job, pilot ? ratings.Average() : skill) * (traits.HasFlag(PilotTraits.Greedy) ? tunes.Crew.GreedyWageFactor : 1);
        var member = new CrewMember(Name, Job)
        {
            Skill = skill,
            Traits = traits,
            Wage = (int)Math.Round(wage, MidpointRounding.AwayFromZero),
            Morale = rolled.Morale,
            MoraleCause = rolled.MoraleCause,
            Person = Id,
            Bio = Bio,
        };
        if (pilot)
        {
            // Draws 0 and 1 are the casting's own.
            int Hidden(string stat, int draw) => Stats.GetValueOrDefault(stat, dice.Range(draw, tunes.Crew.HiddenStat.Min, tunes.Crew.HiddenStat.Max));
            member.SetSkills(ratings);
            member.Hidden = new HiddenStats(Hidden(nameof(HiddenStats.DareDevil), 2), Hidden(nameof(HiddenStats.StunRecovery), 3), Hidden(nameof(HiddenStats.Talker), 4));
        }

        return member;
    }
}

/// <summary>
/// The people a player added, read from the JSON files in <c>&lt;dataRoot&gt;/Mods/People</c> and in its subfolders, one a
/// pack. A file holds a person or a list of them. A person without a name or a known job is left out (<see cref="Skipped"/>). Any other
/// mistake is put right (<see cref="Mended"/>). Both are logged with the file and the reason. Format: docs/mods/people.md.
/// </summary>
public sealed class ModPeople
{
    /// <summary>The longest name kept, in letters. A save's names are cut to it too, since a co-op host's can hold any text.</summary>
    public const int MaxName = 40;

    /// <summary>The longest biography kept, in letters, cut in a save as the names are. The page shows less.</summary>
    public const int MaxBio = 1000;

    // The largest JSON and picture read, in bytes.
    private const int MaxFileBytes = 1024 * 1024;
    private const int MaxPictureBytes = 32 * 1024 * 1024;

    private static readonly string[] PictureTypes = { ".png", ".jpg", ".jpeg" };

    private static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private static readonly HashSet<string> PilotStats = Enum.GetNames<PilotSkill>()
        .Concat(new[] { nameof(HiddenStats.DareDevil), nameof(HiddenStats.StunRecovery), nameof(HiddenStats.Talker) }).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> GroundStats = new(StringComparer.OrdinalIgnoreCase) { nameof(CrewMember.Skill) };

    private readonly List<ModPerson> _people = new();
    private readonly List<SkippedMod> _skipped = new();
    private readonly List<SkippedMod> _mended = new();

    private ModPeople()
    {
    }

    /// <summary>Nobody added.</summary>
    public static ModPeople None { get; } = new();

    /// <summary>The run's people, none until the launcher opens the folder. No <c>--det</c> or test run reads the player's.</summary>
    public static ModPeople Current { get; set; } = None;

    /// <summary>The people that loaded, in id order.</summary>
    public IReadOnlyList<ModPerson> People => _people;

    /// <summary>The people and files left out, each with its reason.</summary>
    public IReadOnlyList<SkippedMod> Skipped => _skipped;

    /// <summary>The mistakes put right in people that loaded, each with what was done.</summary>
    public IReadOnlyList<SkippedMod> Mended => _mended;

    /// <summary>The people's folder under the data root, or under the mods folder <paramref name="mods"/> (<c>--mods=</c>).</summary>
    public static string FolderIn(string dataRoot, string mods = ModFolders.Root) => Path.Combine(dataRoot, mods, "People");

    /// <summary>The people of <paramref name="folder"/>, none where it does not exist.</summary>
    public static ModPeople Open(string folder)
    {
        var people = new ModPeople();
        if (!Directory.Exists(folder))
        {
            return people;
        }

        foreach (string pack in Directory.EnumerateDirectories(folder).Order(StringComparer.OrdinalIgnoreCase).Prepend(folder))
        {
            people.ReadPack(pack == folder ? string.Empty : Path.GetFileName(pack) + "/", pack);
        }

        people._people.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id));
        Log.Info("core", $"people: {people._people.Count} loaded, {people._skipped.Count} skipped from {folder}");
        return people;
    }

    /// <summary>Whether <paramref name="head"/>, a file's first bytes, opens a PNG (true) or a JPEG (false); null for neither.</summary>
    public static bool? IsPng(ReadOnlySpan<byte> head) =>
        head.StartsWith(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }) ? true : head.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) ? false : null;

    /// <summary><paramref name="text"/> on one line, its runs of spaces and control characters one space each, and no longer
    /// than <paramref name="max"/>.</summary>
    public static string Plain(string? text, int max)
    {
        string line = string.Join(' ', new string((text ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= max ? line : line[..max].TrimEnd();
    }

    /// <summary>The person whose id is <paramref name="id"/>, matched without case, or null.</summary>
    public ModPerson? Find(string? id) => _people.Find(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether <paramref name="path"/> ends as a PNG or JPG does.</summary>
    internal static bool NamesPicture(string path) => PictureTypes.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>What keeps the file at <paramref name="path"/> from being a picture to read, as the end of a sentence about it; null for nothing.</summary>
    internal static string? PictureFault(string path)
    {
        try
        {
            using var picture = File.OpenRead(path);
            byte[] head = new byte[4];
            return picture.Length <= MaxPictureBytes && IsPng(head.AsSpan(0, picture.ReadAtLeast(head, head.Length, throwOnEndOfStream: false))) != null
                ? null : "is no picture or larger than 32 MB";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"cannot be read ({e.Message})";
        }
    }

    private static string? Text(JsonElement person, string key) => Get(person, key) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static JsonElement? Get(JsonElement person, string key)
    {
        foreach (var property in person.EnumerateObject())
        {
            if (string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    // An enum's value by its name without case. Enum.TryParse would take a number too.
    private static T? Named<T>(string? word)
        where T : struct, Enum => Enum.GetValues<T>().Cast<T?>().FirstOrDefault(v => string.Equals(v.ToString(), word, StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, int> ReadStats(JsonElement json, CrewRole job, Action<string> mend)
    {
        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (Get(json, "stats") is not { ValueKind: JsonValueKind.Object } given)
        {
            return stats;
        }

        var known = job == CrewRole.Pilot ? PilotStats : GroundStats;
        foreach (var stat in given.EnumerateObject())
        {
            if (!known.Contains(stat.Name))
            {
                mend($"{job} has no stat {stat.Name}, only {string.Join(", ", known)}");
            }
            else if (stat.Value.ValueKind != JsonValueKind.Number || !stat.Value.TryGetDouble(out double value))
            {
                mend($"{stat.Name} is no number, so it is rolled");
            }
            else
            {
                int rating = (int)Math.Round(Math.Clamp(value, 0, CrewMember.MaxSkill), MidpointRounding.AwayFromZero);
                stats[stat.Name] = rating;
                if (rating != value)
                {
                    mend($"{stat.Name} {stat.Value.GetRawText()} becomes {rating}, a whole number from 0 to {CrewMember.MaxSkill}");
                }
            }
        }

        return stats;
    }

    private static PilotTraits? ReadTraits(JsonElement json, CrewRole job, Action<string> mend)
    {
        if (Get(json, "traits") is not { ValueKind: JsonValueKind.Array } given)
        {
            return null;
        }

        if (job != CrewRole.Pilot)
        {
            mend("only a pilot has traits");
            return null;
        }

        var traits = PilotTraits.None;
        foreach (string word in given.EnumerateArray().Select(t => t.ToString()))
        {
            if (Named<PilotTraits>(word) is { } trait)
            {
                traits |= trait;
            }
            else
            {
                mend($"trait {word} is none of {string.Join(", ", Enum.GetNames<PilotTraits>().Skip(1))}");
            }
        }

        return traits;
    }

    // Every place the job allows where the file names none that does.
    private static PersonPlaces ReadPlaces(JsonElement json, CrewRole job, Action<string> mend)
    {
        var allowed = PersonPlaces.Recruit | PersonPlaces.Captive | (job == CrewRole.Pilot ? PersonPlaces.Ace : PersonPlaces.None);
        var places = PersonPlaces.None;
        foreach (string word in Get(json, "appears") is { ValueKind: JsonValueKind.Array } given ? given.EnumerateArray().Select(p => p.ToString()) : Array.Empty<string>())
        {
            if (Named<PersonPlaces>(word) is { } place && allowed.HasFlag(place))
            {
                places |= place;
            }
            else
            {
                mend(Named<PersonPlaces>(word) == PersonPlaces.Ace ? "only a pilot can be an ace" : $"appears {word} is none of recruit, ace, captive");
            }
        }

        return places == PersonPlaces.None ? allowed : places;
    }

    private static string? ReadGang(JsonElement json, Action<string> mend)
    {
        if (Text(json, "gang") is not { } given)
        {
            return null;
        }

        var rivals = Factions.Shipped.All.Where(f => f.Kind is FactionKind.PirateGang or FactionKind.SecurityCompany or FactionKind.Nation).Select(f => f.Id).ToList();
        string? gang = rivals.Find(g => string.Equals(g, given, StringComparison.OrdinalIgnoreCase));
        if (gang == null)
        {
            mend($"gang {given} is none of {string.Join(", ", rivals)}, so any gang may have them");
        }

        return gang;
    }

    // The file of the JSON's own folder that the text names, so no text reaches outside it.
    private static string? ReadPicture(JsonElement json, string folder, Action<string> mend)
    {
        if (Text(json, "image") is not { } name)
        {
            return null;
        }

        const string Instead = "so a shipped photo stands in";
        string? path = Directory.EnumerateFiles(folder)
            .FirstOrDefault(f => NamesPicture(f) && string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
        if (path == null)
        {
            mend($"image {name} is no PNG or JPG beside this file, {Instead}");
            return null;
        }

        if (PictureFault(path) is { } wrong)
        {
            mend($"image {name} {wrong}, {Instead}");
            return null;
        }

        return path;
    }

    private void ReadPack(string pack, string folder)
    {
        foreach (string file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (new FileInfo(file).Length > MaxFileBytes)
                {
                    throw new InvalidDataException("the file is larger than 1 MB");
                }

                using var doc = JsonDocument.Parse(File.ReadAllText(file), Lenient);
                var root = doc.RootElement;
                foreach (var person in root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : new[] { root })
                {
                    ReadPerson(pack, folder, file, person);
                }
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                Skip(pack + Path.GetFileNameWithoutExtension(file), file, e.Message);
            }
        }
    }

    private void ReadPerson(string pack, string folder, string file, JsonElement json)
    {
        string fallback = pack + Path.GetFileNameWithoutExtension(file);
        if (json.ValueKind != JsonValueKind.Object)
        {
            Skip(fallback, file, "a person is an object in braces");
            return;
        }

        string given = Plain(Text(json, "name"), int.MaxValue), name = Plain(given, MaxName);
        if (name.Length == 0)
        {
            Skip(fallback, file, "a person has no name");
            return;
        }

        string id = pack + name;
        if (Named<CrewRole>(Text(json, "job")) is not { } job || job == CrewRole.Captain)
        {
            Skip(id, file, $"job {Text(json, "job") ?? "(none)"} is none of {string.Join(", ", Enum.GetNames<CrewRole>().Skip(1))}");
            return;
        }

        if (Find(id) != null)
        {
            Skip(id, file, "an earlier person of this pack has the name");
            return;
        }

        void Mend(string what)
        {
            _mended.Add(new SkippedMod(id, file, what));
            Log.Warn("core", $"person {id}: {what} ({file})");
        }

        if (given.Length > MaxName)
        {
            Mend($"the name is cut to {MaxName} letters");
        }

        _people.Add(new ModPerson(id, name, job)
        {
            Stats = ReadStats(json, job, Mend),
            Traits = ReadTraits(json, job, Mend),
            Bio = Plain(Text(json, "bio"), MaxBio) is { Length: > 0 } bio ? bio : null,
            Picture = ReadPicture(json, folder, Mend),
            KeepColours = Get(json, "keepColours") is { ValueKind: JsonValueKind.True },
            Places = ReadPlaces(json, job, Mend),
            Gang = ReadGang(json, Mend),
        });
    }

    private void Skip(string id, string file, string reason)
    {
        _skipped.Add(new SkippedMod(id, file, reason));
        Log.Warn("core", $"person {id} skipped: {reason} ({file})");
    }
}
