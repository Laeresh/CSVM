using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// A hand's personnel file, which the save keeps whole. The photo is a stem, null while its group has none. The numbers
/// are places in <see cref="CrewFiles"/>' lists, and <paramref name="Trait"/> is the trait the last note follows.
/// </summary>
public sealed record PersonnelFile(string? Photo, int Town, int Outfit, int From, int Before, PilotTraits Trait, int Like);

/// <summary>
/// What the career's personnel files are drawn from: the committed <c>CSVM/data/career_crew_files.json</c>, written for the
/// remake. A file is flavour alone: no rule reads one. Its dice are keyed by the career's seed and the hand's name. No
/// other draw moves for it, and an ace taken twice prefers the same photo.
/// </summary>
public sealed class CrewFiles
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_crew_files.json";

    /// <summary>The dice stream of a hand's file, ahead of the hand's name.</summary>
    public const string Stream = "crew-file:";

    private const string PhotoFolder = "res://data/crew_photos/";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static CrewFiles? _shipped;

    private readonly Doc _doc;

    private CrewFiles(Doc doc) => _doc = doc;

    /// <summary>No lists: a file has neither photo nor notes.</summary>
    public static CrewFiles None { get; } = new(new Doc());

    /// <summary>The committed lists, read on first use. The test assembly binds them from the repository's file, since
    /// <c>res://</c> needs the engine.</summary>
    public static CrewFiles Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    public static CrewFiles Parse(string json) => new(JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc());

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static CrewFiles Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no personnel file lists at {path}, files stay empty");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Warn("core", $"career: cannot read the personnel file lists at {path} ({e.Message}), files stay empty");
            return None;
        }
    }

    /// <summary>The file of <paramref name="hand"/>: the one they have, else one drawn. A file without a listed photo gets one
    /// of its group's that is not <paramref name="inUse"/>, any of them once all are.</summary>
    public PersonnelFile For(ulong careerSeed, CrewMember hand, IReadOnlySet<string> inUse)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(inUse);
        var dice = CareerDice.For(careerSeed, Stream + hand.Name);
        var file = hand.File ?? Draw(dice, hand);
        return PhotoPath(file) != null ? file : file with { Photo = DrawPhoto(dice, hand, inUse) };
    }

    /// <summary>The notes of <paramref name="file"/> for a hand of <paramref name="role"/>, their slots filled, in order. A place
    /// the lists lack is left out.</summary>
    public IReadOnlyList<string> Notes(PersonnelFile file, CrewRole role)
    {
        ArgumentNullException.ThrowIfNull(file);
        string town = At(_doc.Towns, file.Town) ?? string.Empty, outfit = At(_doc.Outfits, file.Outfit) ?? string.Empty;
        return new[] { At(_doc.From, file.From), At(Of(_doc.Before, role), file.Before), At(Of(_doc.Like, file.Trait), file.Like) }
            .OfType<string>()
            .Select(n => n.Replace("{town}", town, StringComparison.Ordinal).Replace("{outfit}", outfit, StringComparison.Ordinal))
            .ToList();
    }

    /// <summary>The art of <paramref name="file"/>'s photo, or null without one.
    /// ⚠ Never build the path from a stem the lists lack: a save, a co-op host's among them, can hold any text.</summary>
    public string? PhotoPath(PersonnelFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.Photo is { } stem && _doc.Photos.Values.Any(g => g.Contains(stem)) ? PhotoFolder + stem + ".jpg.bin" : null;
    }

    private static int Place<T>(CareerDice dice, int index, List<T> list) => list.Count == 0 ? 0 : dice.Range(index, 0, list.Count - 1);

    private static string? At(List<string> list, int place) => place >= 0 && place < list.Count ? list[place] : null;

    private static List<string> Of<T>(Dictionary<string, List<string>> lists, T key)
        where T : struct, Enum => lists.GetValueOrDefault(key.ToString()) ?? new List<string>();

    // Fixed draw indices, so no draw moves another: 0 and 1 are the photo's.
    private PersonnelFile Draw(CareerDice dice, CrewMember hand)
    {
        var traits = Enum.GetValues<PilotTraits>().Where(t => t != PilotTraits.None && hand.Traits.HasFlag(t) && Of(_doc.Like, t).Count > 0).ToList();
        var trait = traits.Count == 0 ? PilotTraits.None : traits[Place(dice, 6, traits)];
        return new PersonnelFile(null, Place(dice, 2, _doc.Towns), Place(dice, 3, _doc.Outfits), Place(dice, 4, _doc.From),
            Place(dice, 5, Of(_doc.Before, hand.Role)), trait, Place(dice, 7, Of(_doc.Like, trait)));
    }

    // The group follows the role and the first name's mark; a name marked neither, or an ace's with no first name, takes either.
    private string? DrawPhoto(CareerDice dice, CrewMember hand, IReadOnlySet<string> inUse)
    {
        string given = hand.Name.Split(' ')[0];
        bool woman = _doc.Women.Contains(given) || (!_doc.Men.Contains(given) && dice.Unit(1) < 0.5);
        var group = _doc.Photos.GetValueOrDefault((hand.IsPilot ? "pilot" : "ground") + (woman ? "_woman" : "_man")) ?? new List<string>();
        int start = Place(dice, 0, group);
        return Enumerable.Range(0, group.Count).Select(i => group[(start + i) % group.Count]).FirstOrDefault(p => !inUse.Contains(p)) ?? At(group, start);
    }

    private sealed class Doc
    {
        public List<string> Men { get; set; } = new();

        public List<string> Women { get; set; } = new();

        public List<string> Towns { get; set; } = new();

        public List<string> Outfits { get; set; } = new();

        public List<string> From { get; set; } = new();

        public Dictionary<string, List<string>> Before { get; set; } = new();

        public Dictionary<string, List<string>> Like { get; set; } = new();

        public Dictionary<string, List<string>> Photos { get; set; } = new();
    }
}
