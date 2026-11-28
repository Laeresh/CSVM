using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Spec;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// The names a rolled ace takes, a nickname and a surname, read from the committed
/// <c>CSVM/data/career_ace_names.json</c>. The names are the remake's own: none comes from the
/// original game's files or its named characters.
/// </summary>
public sealed class AceNames
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_ace_names.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static AceNames? _shipped;

    public AceNames(IReadOnlyList<string> nicknames, IReadOnlyList<string> surnames)
    {
        Nicknames = nicknames;
        Surnames = surnames;
    }

    /// <summary>No names: every ace is called <see cref="RolledAce.Unnamed"/>.</summary>
    public static AceNames None { get; } = new(Array.Empty<string>(), Array.Empty<string>());

    /// <summary>The committed names, read on first use; the rivals' roster names its aces from them. The test
    /// assembly binds it from the repository's file, since <c>res://</c> needs the engine.</summary>
    public static AceNames Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    public IReadOnlyList<string> Nicknames { get; }

    public IReadOnlyList<string> Surnames { get; }

    public static AceNames Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc();
        return new AceNames(doc.Nicknames ?? new List<string>(), doc.Surnames ?? new List<string>());
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static AceNames Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no ace names at {path}, aces go unnamed");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Warn("core", $"career: cannot read the ace names at {path} ({e.Message}), aces go unnamed");
            return None;
        }
    }

    private sealed class Doc
    {
        public List<string>? Nicknames { get; set; }

        public List<string>? Surnames { get; set; }
    }
}

/// <summary>
/// A bounty's or a duel's ace, pure in the contract's seed on a dice stream of its own. Every page
/// and the session compute the same ace, so nothing is saved. It flies one of
/// the eleven stock airframes the generator's enemies fly in every world, drawn in proportion to its
/// value. It wears the paint of a militia of the Instant Action table that flies that airframe. Its
/// four pilot skills (<see cref="PilotSkill"/> order) are each in <see cref="CareerTunes.AceSkill"/>.
/// <see cref="Value"/> is what it costs the opposition budget.
/// </summary>
public sealed record RolledAce(string Name, int Airframe, string Militia, IReadOnlyList<int> Skills, PilotTraits Traits, int Value)
{
    /// <summary>The dice stream every ace draw takes. ⚠ Never the generator's <c>"mission"</c>
    /// stream: a draw there shifts every later draw of the sortie.</summary>
    public const string Stream = "ace";

    /// <summary>The name of an ace rolled with no names loaded.</summary>
    public const string Unnamed = "Ace";

    /// <summary>The stream a roster ace's airframe is drawn on (<see cref="Mint"/>), keyed by its seed.</summary>
    public const string MintStream = "ace-mint";

    // Fixed draw indices, so a tune that changes one roll never moves another.
    private const int NicknameDraw = 0;
    private const int SurnameDraw = 1;
    private const int AirframeDraw = 2;
    private const int MilitiaDraw = 3;
    private const int FirstSkillDraw = 4;
    private const int TraitDraw = 8;

    /// <summary>The stock node the ace's airframe spawns as.</summary>
    public string Node => StockAirframes.Node(Airframe);

    /// <summary>The ace as the plain pilot values a seat carries; it is on no crew, so its id is -1.</summary>
    public CareerPilotSpec Pilot => new(-1, Skills, (int)Traits);

    /// <summary>The militias whose paint an ace flying <paramref name="airframe"/> may wear: those of
    /// the Instant Action table that fly it, the player's own excluded.</summary>
    public static IReadOnlyList<string> MilitiasFlying(int airframe)
    {
        string plane = Mech3.InstantAction.Airframes[airframe].Name;
        return Mech3.InstantAction.Militias
            .Where(m => m.Name != Mech3.InstantAction.PlayerMilitia && m.Aircraft.Contains(plane))
            .Select(m => m.Name)
            .ToList();
    }

    /// <summary>The ace of <paramref name="contract"/>, from its seed alone.</summary>
    public static RolledAce Roll(Contract contract, AceNames names, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        var dice = CareerDice.For(contract.Seed, Stream);
        string name = names.Nicknames.Count == 0 || names.Surnames.Count == 0
            ? Unnamed
            : $"'{names.Nicknames[dice.Range(NicknameDraw, 0, names.Nicknames.Count - 1)]}' {names.Surnames[dice.Range(SurnameDraw, 0, names.Surnames.Count - 1)]}";

        int total = Enumerable.Range(0, HangarEconomy.Airframes.Length).Sum(MissionGenerator.PlaneValue);
        int airframe = WeightedByValue(dice.Range(AirframeDraw, 0, total - 1));
        var militias = MilitiasFlying(airframe);
        string militia = militias[dice.Range(MilitiaDraw, 0, militias.Count - 1)];
        var skills = Enumerable.Range(0, 4).Select(i => dice.Range(FirstSkillDraw + i, tunes.AceSkill.Min, tunes.AceSkill.Max)).ToArray();
        var traits = dice.Unit(TraitDraw) < tunes.AceTraitChance ? tunes.AceTrait : PilotTraits.None;
        int value = (int)Math.Round(MissionGenerator.PlaneValue(airframe) * tunes.SkillFactors[^1]);
        return new RolledAce(name, airframe, militia, skills, traits, value);
    }

    /// <summary>A rival's roster ace rolled from its own <paramref name="seed"/>: <see cref="Roll"/>'s name, skills and
    /// trait, flying one of <paramref name="airframes"/> (drawn on <see cref="MintStream"/>) in <paramref name="livery"/>.
    /// With no airframes it keeps the rolled airframe and militia.</summary>
    public static RolledAce Mint(ulong seed, IReadOnlyList<int> airframes, string? livery, AceNames names, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(airframes);
        var ace = Roll(new Contract(0, JobType.Bounty, EmployerKind.Broker, 1, 0, 0, 0, seed), names, tunes);
        if (airframes.Count == 0)
        {
            return ace;
        }

        int airframe = airframes[CareerDice.For(seed, MintStream).Range(0, 0, airframes.Count - 1)];
        return ace with { Airframe = airframe, Militia = livery ?? ace.Militia, Value = (int)Math.Round(MissionGenerator.PlaneValue(airframe) * tunes.SkillFactors[^1]) };
    }

    /// <summary>The ace's nine original stats, through the wingmen's <see cref="CareerDirector.SkillsOf"/> table.</summary>
    public AiSkillVector Stats(CareerTunes tunes) => CareerDirector.SkillsOf(Pilot, tunes);

    private static int WeightedByValue(int pick)
    {
        for (int id = 0; id < HangarEconomy.Airframes.Length; id++)
        {
            pick -= MissionGenerator.PlaneValue(id);
            if (pick < 0)
            {
                return id;
            }
        }

        return HangarEconomy.Airframes.Length - 1;
    }
}
