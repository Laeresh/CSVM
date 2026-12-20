using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>A hidden bonus objective a contract may carry. Which jobs each suits is the tunes'
/// <see cref="CareerTunes.BonusJobs"/>. A save never names one: they are rolled from the seed.</summary>
public enum BonusKind
{
    NoTransportLost,
    UnderTime,
    CaptureInsteadOfDestroy,
    WeaponKill,

    /// <summary>The captain's gun hit rate above <see cref="CareerTunes.DuelHitRate"/>, a duel's in place
    /// of <see cref="WeaponKill"/> (full-board decision 15).</summary>
    HitRate,
}

/// <summary>What a <see cref="BonusKind.WeaponKill"/> bonus asks a kill with.</summary>
public enum BonusWeapon
{
    Guns,
    Rockets,
}

/// <summary>What a sortie's ending tells the bonuses: the primary met, the sim seconds flown, a
/// friendly hull lost or hurt, a prize boarded. Then the captain's kills by weapon and cannon rounds
/// fired and hit.</summary>
public readonly record struct BonusFacts(bool Won, float Elapsed, bool TransportLost = false, bool Captured = false,
    bool GunKill = false, bool RocketKill = false, int GunShots = 0, int GunHits = 0);

/// <summary>One bonus objective and its pay. <see cref="Seconds"/> is the limit of an
/// <see cref="BonusKind.UnderTime"/> bonus and <see cref="Weapon"/> the weapon of a
/// <see cref="BonusKind.WeaponKill"/>; each is unused by the other kinds.</summary>
public readonly record struct BonusObjective(BonusKind Kind, int Pay, int Seconds = 0, BonusWeapon Weapon = BonusWeapon.Guns)
{
    /// <summary>Whether a sortie ending on <paramref name="facts"/> met this bonus. Every kind needs
    /// the primary met, so a lost contract pays none.</summary>
    public bool Met(BonusFacts facts, CareerTunes tunes) => facts.Won && Kind switch
    {
        BonusKind.NoTransportLost => !facts.TransportLost,
        BonusKind.UnderTime => facts.Elapsed <= Seconds,
        BonusKind.CaptureInsteadOfDestroy => facts.Captured,
        BonusKind.WeaponKill => Weapon == BonusWeapon.Guns ? facts.GunKill : facts.RocketKill,
        BonusKind.HitRate => facts.GunShots > 0 && facts.GunHits > tunes.DuelHitRate * facts.GunShots,
        _ => false,
    };
}

/// <summary>A weather a world's missions ship beside its Instant Action one. A sortie would fly
/// the <c>weather.json</c> of <see cref="Mission"/>; the label is derived from how it differs.</summary>
public readonly record struct WeatherVariant(string Mission, string Label);

/// <summary>
/// Each world's day or night and its weather variants, measured from the install by the
/// <c>career-weather</c> suite. It is committed in <c>CSVM/data/career_weather.json</c>, folder
/// names and derived labels only. The board reads it before any world is built. A world the file does
/// not list flies by day with no variant. How the labels are derived: the suite's comments.
/// </summary>
public sealed class CareerWeather
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_weather.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    private readonly Dictionary<string, World> _worlds;

    private CareerWeather(Dictionary<string, World> worlds)
    {
        _worlds = worlds;
    }

    /// <summary>Nothing measured: every world by day, none with a variant.</summary>
    public static CareerWeather None { get; } = new(new Dictionary<string, World>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The file's text: per world, its night flag and variants in campaign order.</summary>
    public static string Write(IReadOnlyDictionary<string, (bool Night, IReadOnlyList<WeatherVariant> Variants)> worlds)
    {
        var doc = new SortedDictionary<string, World>(StringComparer.Ordinal);
        foreach (var (chapter, (night, variants)) in worlds)
        {
            doc[chapter] = new World { Night = night, Weather = variants.Select(v => new Variant { Mission = v.Mission, Label = v.Label }).ToList() };
        }

        return JsonSerializer.Serialize(doc, Json).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    public static CareerWeather Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<Dictionary<string, World>>(json, Json) ?? new();
        return new CareerWeather(new Dictionary<string, World>(doc, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static CareerWeather Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no weather table at {path}, contracts roll no weather");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Warn("core", $"career: cannot read the weather table at {path} ({e.Message}), contracts roll no weather");
            return None;
        }
    }

    /// <summary>Whether <paramref name="chapter"/> is a night world, as its own weather has it.</summary>
    public bool Night(string chapter) => _worlds.TryGetValue(chapter, out var w) && w.Night;

    /// <summary>The weathers a contract on <paramref name="chapter"/> can roll, none for a one-weather world.</summary>
    public IReadOnlyList<WeatherVariant> Variants(string chapter) =>
        _worlds.TryGetValue(chapter, out var w) && w.Weather != null
            ? w.Weather.Select(v => new WeatherVariant(v.Mission ?? string.Empty, v.Label ?? string.Empty)).Where(v => v.Mission.Length > 0).ToList()
            : Array.Empty<WeatherVariant>();

    private sealed class World
    {
        public bool Night { get; set; }

        public List<Variant>? Weather { get; set; }
    }

    private sealed class Variant
    {
        public string? Mission { get; set; }

        public string? Label { get; set; }
    }
}

/// <summary>
/// What a contract carries beside its job: its weather (null for the world's own), its world's night, a
/// hidden ambush or double-cross, hidden bonuses. A generated world carries the biome's sky (<see cref="Sky"/>), the weather kind
/// over it (<see cref="Overlay"/>) and whether a flag flies another (<see cref="OverlayOverridden"/>).
/// Pure in the seed and world on a dice stream of its own, so every page and the session compute the same value unsaved.
/// The board always shows the weather, night and time. Of the hidden items it shows the count
/// <see cref="Jobs.Reveals"/> grants, the ambush or double-cross first, then the bonuses in roll order.
/// Revealing reads the roll and never changes it.
/// </summary>
public sealed record ContractModifiers(WeatherVariant? Weather, bool Night, bool Ambush, IReadOnlyList<BonusObjective> Bonuses, bool DoubleCross = false,
    Mech3.BiomeProfile.SkyState? Sky = null, bool Unpaid = false, Mech3.BiomeProfile.WeatherKind? Overlay = null, bool OverlayOverridden = false)
{
    /// <summary>The dice stream every modifier draws from. ⚠ Never the generator's <c>"mission"</c>
    /// stream: a draw there shifts every later draw of the sortie.</summary>
    public const string Stream = "modifiers";

    /// <summary>The dice stream the double-cross is rolled on (key 0) and its flight bought on (key 1),
    /// so no other roll moves (B13).</summary>
    public const string CrossStream = "cross";

    // Fixed draw indices, so a tune that changes one roll never moves another.
    private const int WeatherChanceDraw = 0;
    private const int WeatherPickDraw = 1;
    private const int AmbushDraw = 2;
    private const int FirstBonusDraw = 3;
    private const int DrawsPerBonus = 3;

    // Past every bonus slot a tune could add. The sky draws apart from the time, so a second sky in a time moves no time.
    private const int TimeDraw = 1000;
    private const int SkyDraw = 1001;
    private const int OverlayDraw = 1002;

    /// <summary>The hidden items: the ambush or double-cross, then each bonus.</summary>
    public int Hidden => (Ambush || DoubleCross ? 1 : 0) + Bonuses.Count;

    /// <summary>The time of the sky flown, null over a chapter or a biome with no sky of its own.</summary>
    public Mech3.BiomeProfile.SkyTime? Time => Sky?.Time;

    /// <summary>Whether the contract rolled a night, which pays and threatens as a weather does. A chapter's own night does not, nor an
    /// <see cref="Unpaid"/> one. A scenario's author set the fee with the night, and an air race pays its purse alone.</summary>
    public bool RolledNight => !Unpaid && Time == Mech3.BiomeProfile.SkyTime.Night;

    /// <summary>The sky of the biome <paramref name="contract"/> flies over. The seed rolls the time on <see cref="CareerTunes.TimeChances"/>,
    /// then one of that time's skies on a draw of its own. A biome with no sky of the rolled time flies its default day, one with
    /// none at all null. Null over a chapter.</summary>
    public static Mech3.BiomeProfile.SkyState? SkyOf(Contract contract, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(tunes);
        return contract.Generated is { } stage && Mech3.BiomeProfile.Named(stage.Biome)?.Sky is { States.Count: > 0 } sky
            ? SkyOf(contract.Seed, sky, tunes)
            : null;
    }

    /// <summary><see cref="SkyOf(Contract, CareerTunes)"/> on contract seed <paramref name="seed"/> over <paramref name="sky"/>,
    /// which lists at least one state.</summary>
    public static Mech3.BiomeProfile.SkyState? SkyOf(ulong seed, Mech3.BiomeProfile.SkyTune sky, CareerTunes tunes)
    {
        var dice = CareerDice.For(seed, Stream);
        double u = dice.Unit(TimeDraw);
        var time = Mech3.BiomeProfile.SkyTime.Day;
        foreach (var (each, chance) in tunes.TimeChances)
        {
            time = each;
            if ((u -= chance) < 0)
            {
                break;
            }
        }

        var states = sky.States.Where(s => s.Time == time).ToList();
        return states.Count > 0 ? states[dice.Range(SkyDraw, 0, states.Count - 1)] : sky.Default(Mech3.BiomeProfile.SkyTime.Day);
    }

    /// <summary>The weather kind <paramref name="contract"/> lays over its biome's sky, rolled on the profile's weights
    /// (<see cref="Mech3.BiomeProfile.SkyTune.Weather"/>). Null where <see cref="SkyOf(Contract, CareerTunes)"/> is.</summary>
    public static Mech3.BiomeProfile.WeatherKind? OverlayOf(Contract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return contract.Generated is { } stage && Mech3.BiomeProfile.Named(stage.Biome)?.Sky is { States.Count: > 0 } sky
            ? OverlayOf(contract.Seed, sky)
            : null;
    }

    /// <summary><see cref="OverlayOf(Contract)"/> on contract seed <paramref name="seed"/> over <paramref name="sky"/>. A list
    /// weighing nothing flies light cloud.</summary>
    public static Mech3.BiomeProfile.WeatherKind OverlayOf(ulong seed, Mech3.BiomeProfile.SkyTune sky)
    {
        int total = sky.Weather.Values.Sum();
        int at = total > 0 ? CareerDice.For(seed, Stream).Range(OverlayDraw, 0, total - 1) : 0;
        foreach (var (name, weight) in sky.Weather)
        {
            if ((at -= weight) < 0)
            {
                return Mech3.BiomeProfile.KindNamed(name)!.Value;
            }
        }

        return Mech3.BiomeProfile.WeatherKind.Light;
    }

    /// <summary>The weather kind a co-op guest's <paramref name="sortie"/> flies, by name, derived from the seed and the world
    /// it is sent, as the host's <see cref="Roll"/> rolls it. Only a sortie or race with a rolled sky rolls one. A board scenario
    /// flies its file's (<see cref="CareerSorties.ScenarioWeather"/>).</summary>
    public static string? OverlayOf(Spec.CareerSortieSpec sortie) =>
        CareerSorties.ScenarioWeather(sortie.Scenario, sortie.ScenarioHash) is { } authored ? Mech3.BiomeProfile.NameOf(authored)
        : sortie.Sky != null && sortie.Preset == null && sortie.Scenario == null && sortie.ScenarioText == null
            && sortie.Generated is { } stage && Mech3.BiomeProfile.Named(stage.Biome)?.Sky is { States.Count: > 0 } sky
            ? Mech3.BiomeProfile.NameOf(OverlayOf(sortie.Seed, sky))
            : null;

    /// <summary>The modifiers of <paramref name="contract"/> on its world's weather table.</summary>
    public static ContractModifiers Roll(Contract contract, CareerWeather weather, CareerTunes tunes)
    {
        // A unique contract flies its preset as set up, with no weather, night, ambush or bonus. A scenario flies its author's time.
        if (contract.Unique)
        {
            return new ContractModifiers(null, false, false, Array.Empty<BonusObjective>(), Sky: UniqueContracts.ScenarioOf(contract)?.Sky, Unpaid: true);
        }

        // A fight within the gang carries nothing beside it. An air race carries only its time, which pays nothing.
        if (contract.Event is EventSortieKind.PilotDuel or EventSortieKind.Mutiny || contract.Job == JobType.AirRace)
        {
            bool race = contract.Job == JobType.AirRace;
            return new ContractModifiers(null, weather.Night(contract.Chapter), false, Array.Empty<BonusObjective>(), Sky: race ? SkyOf(contract, tunes) : null, Unpaid: race,
                Overlay: race ? OverlayOf(contract) : null);
        }

        var dice = CareerDice.For(contract.Seed, Stream);
        // A generated world flies its biome's sky, never its borrowed chapter's weather.
        var variants = contract.Generated == null ? weather.Variants(contract.Chapter) : Array.Empty<WeatherVariant>();
        WeatherVariant? rolled = variants.Count > 0 && dice.Unit(WeatherChanceDraw) < tunes.WeatherChance
            ? variants[dice.Range(WeatherPickDraw, 0, variants.Count - 1)]
            : null;
        // B13: a betraying employer lays no ambush beside it, so a sortie carries one or the other.
        bool cross = contract.DoubleCross && AmbushSuits(contract.Job);
        bool ambush = !cross && AmbushSuits(contract.Job) && dice.Unit(AmbushDraw) < tunes.ContractAmbushChance;

        var bonuses = new List<BonusObjective>();
        for (int slot = 0; slot < tunes.MaxBonuses; slot++)
        {
            int at = FirstBonusDraw + (slot * DrawsPerBonus);
            var open = Enum.GetValues<BonusKind>().Where(k => tunes.BonusSuits(k, contract.Job) && bonuses.All(b => b.Kind != k)).ToArray();
            if (open.Length == 0 || dice.Unit(at) >= tunes.BonusChance)
            {
                continue;
            }

            var kind = open[dice.Range(at + 1, 0, open.Length - 1)];
            int pay = (int)Math.Round(contract.Fee * tunes.BonusPayShare, MidpointRounding.AwayFromZero);
            var weapon = (BonusWeapon)dice.Range(at + 2, 0, Enum.GetValues<BonusWeapon>().Length - 1);
            bonuses.Add(new BonusObjective(kind, pay, kind == BonusKind.UnderTime ? tunes.BonusTimeSeconds : 0, weapon));
        }

        return new ContractModifiers(rolled, weather.Night(contract.Chapter), ambush, bonuses, cross, SkyOf(contract, tunes), Overlay: OverlayOf(contract));
    }

    /// <summary>Whether the board's <paramref name="offer"/> hides a double-cross (living-sky B13 and decision 9), from its employer's
    /// standing <paramref name="tier"/> as the board rolls it. More likely on broker work and with a disliked or hated
    /// employer. Only on a job an ambush suits: the defences and the escort guard the employer's own hull or site.</summary>
    public static bool Crosses(Contract offer, int tier, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentNullException.ThrowIfNull(tunes);
        double chance = tunes.DoubleCrossChance + (offer.Employer is EmployerKind.Broker or EmployerKind.Pirate ? tunes.DoubleCrossBrokerChance : 0.0) + tunes.DoubleCrossTierChances[tier];
        return offer.EmployerFaction != null && AmbushSuits(offer.Job) && CareerDice.For(offer.Seed, CrossStream).Unit(0) < chance;
    }

    /// <summary>Whether <paramref name="job"/> can carry an ambush (B17). A duel is an honour challenge,
    /// and a base, client, ground or train defence and an escort are already raids whose second wave surprises.</summary>
    public static bool AmbushSuits(JobType job) => job is not (JobType.Duel or JobType.Defence or JobType.ClientDefence or JobType.Escort or JobType.GroundDefence or JobType.TrainDefence);

    /// <summary>Whether the board shows the ambush when it may reveal <paramref name="shown"/> items.</summary>
    public bool AmbushShown(int shown) => Ambush && shown > 0;

    /// <summary>Whether the board shows the double-cross when it may reveal <paramref name="shown"/> items.</summary>
    public bool DoubleCrossShown(int shown) => DoubleCross && shown > 0;

    /// <summary>The bonuses the board shows when it may reveal <paramref name="shown"/> items.</summary>
    public IReadOnlyList<BonusObjective> BonusesShown(int shown) =>
        Bonuses.Take(Math.Max(0, shown - (Ambush || DoubleCross ? 1 : 0))).ToList();

    /// <summary>The share of the base fee the rolled kind adds, by its tune. A cloud cover, an <see cref="Unpaid"/> contract
    /// and a kind a flag overrode add none.</summary>
    public double OverlayShare(CareerTunes tunes) => Unpaid || OverlayOverridden ? 0.0 : Overlay switch
    {
        Mech3.BiomeProfile.WeatherKind.Rain => tunes.RainFeeShare,
        Mech3.BiomeProfile.WeatherKind.Storm => tunes.StormFeeShare,
        Mech3.BiomeProfile.WeatherKind.Sandstorm => tunes.SandstormFeeShare,
        _ => 0.0,
    };

    /// <summary>The fee with the shares added: the chapter weather's or rolled night's <see cref="CareerTunes.WeatherFeeShare"/>
    /// and the rolled kind's <see cref="OverlayShare"/>. What the board shows and a won sortie pays.</summary>
    public int Fee(int baseFee, CareerTunes tunes) =>
        baseFee + (int)Math.Round(baseFee * ((Weather == null && !RolledNight ? 0.0 : tunes.WeatherFeeShare) + OverlayShare(tunes)), MidpointRounding.AwayFromZero);

    /// <summary>The threat shown with <paramref name="shown"/> items revealed, capped at the top fee
    /// band. The weather's or rolled night's shift counts always, the ambush's only once shown.
    /// <see cref="CareerTunes.RevealAll"/> gives the threat the sortie flies.</summary>
    public int Threat(int baseThreat, int shown, CareerTunes tunes) => Math.Clamp(
        baseThreat + (Weather == null && !RolledNight ? 0 : tunes.WeatherThreatShift) + (AmbushShown(shown) ? tunes.AmbushThreatShift : 0),
        1,
        tunes.FeeBands.Count);
}
