using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;

namespace CSVM.Session.Career;

/// <summary>What one salvage item is.</summary>
public enum SalvageKind
{
    Gun,
    Engine,
    Rockets,
    Airframe,
    Rounds,
}

/// <summary>What one gang plane went through in a sortie. It carries the armour lost per zone,
/// the parts hit, a crash, its kills, and the rounds and rockets fired.</summary>
public sealed class PlaneReport
{
    /// <summary>The plane's index in <see cref="CareerState.Planes"/>, or a loan's negative <see cref="SortieOrder.LoanPlane"/>.</summary>
    public required int Plane { get; init; }

    /// <summary>The crew id of the plane's flier, from its seat; null where the seat named none.</summary>
    public int? Pilot { get; init; }

    /// <summary>The network seat of the co-op guest who flew it (B13), null for a gang flier; its kills are that guest's result.</summary>
    public int? Guest { get; init; }

    /// <summary>Armour units lost this sortie, per zone in <see cref="ArmourZone"/> order.</summary>
    public int[] ZoneDamage { get; init; } = new int[4];

    public PlaneParts PartsHit { get; init; }

    public bool Crashed { get; init; }

    /// <summary>Whether the pilot bailed out of the crash: the down's own fact, the one the death
    /// cry read. False for a plane that came home.</summary>
    public bool Bailed { get; init; }

    public int Kills { get; init; }

    /// <summary>Whether this wingman still flew when the captain's down ended the sortie (decision
    /// 21). It withdraws, taking no more damage and rolling no injury.</summary>
    public bool Withdrawn { get; init; }

    /// <summary>The injury roll made at the crash (zeppelin-travel decision 15), which <c>CareerState.CompleteSortie</c>
    /// applies; null where the session rolled none, and the career rolls it then.</summary>
    public InjuryOutcome? Injury { get; init; }

    /// <summary>The factor on the odds of the roll the career then makes (<see cref="Flight.Airframe.PilotBonus.Injury"/>).</summary>
    public float InjuryShare { get; init; } = 1f;

    public Dictionary<AmmoLine, int> RoundsFired { get; init; } = new();

    public Dictionary<string, int> RocketsFired { get; init; } = new();
}

/// <summary>One enemy down in a sortie, as the spawned plane carried it at the down. Guns are per
/// slot in the hangar's calibre row and twin bit, rockets the unfired count per <c>wep_*</c> id.
/// The ground under the down point decides <c>OverLand</c>. <c>Faction</c> is the faction it flew for, null for the contract's target. <c>Third</c> marks a team 3 rival's plane (B11), <c>Hunter</c> a bounty hunter's, and
/// <c>Ace</c> a roster ace's roster id (B12), whose fate <c>Bailed</c> decides. <c>At</c> is where it fell in world X and Z,
/// which the debrief's chart pencils (C36); null where nothing recorded it.</summary>
public sealed record EnemyDown(int Airframe, IReadOnlyList<GunChoice> Guns, int Engine,
    IReadOnlyDictionary<string, int> Rockets, bool OverLand, bool Bailed, bool ByGang, bool Third = false, int? Ace = null, (float X, float Z)? At = null, bool Hunter = false, string? Faction = null)
{
    /// <summary>The hangar calibre row (0 for .30 through 4 for .70) a gun weapon id fires. It reads
    /// the three gun tiers of <c>docs/formats/weapons.md</c>: base, player matrix and AI-detuned.
    /// Null for any other id, a turret gun or ordnance.</summary>
    public static int? CalibreOf(string weaponId)
    {
        if (!weaponId.StartsWith("wep_", StringComparison.Ordinal)
            || !int.TryParse(weaponId.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
        {
            return null;
        }

        return n switch
        {
            <= 3 => n,
            >= 30 and <= 73 when n % 10 <= 3 => (n / 10) - 3,
            >= 130 and <= 170 when n % 10 == 0 => (n / 10) - 13,
            _ => null,
        };
    }
}

/// <summary>
/// What a sortie hands back to the career when it ends, as plain data the session fills in.
/// <see cref="PrimaryMet"/> decides whether the contract pays. Each secondary met adds a bonus.
/// A sortie the captain's loss or a quit ends reports only what was met before it ended, and its
/// damage and fired stock. A relaunched captain's second plane has a report of its own beside the
/// first's. <c>CareerDirector</c> fills it.
/// </summary>
public sealed class SortieResult
{
    public required bool PrimaryMet { get; init; }

    public int SecondariesMet { get; init; }

    /// <summary>The share of a tip's haul taken by an unmet primary: a strike's targets destroyed over all of them, 0 to 1. The captain's loss forfeits it.</summary>
    public double LootShare { get; init; }

    public List<PlaneReport> Planes { get; init; } = new();

    /// <summary>Every enemy down before the sortie ended, in the order they fell.</summary>
    public List<EnemyDown> EnemyDowns { get; init; } = new();

    /// <summary>How many bounty hunters flew: the in-sortie party's planes that arrived, or every raider of the trip
    /// event's hunters (<see cref="EventSortieKind.Hunters"/>). Each down of one is marked <see cref="EnemyDown.Hunter"/>.</summary>
    public int HuntersFlown { get; init; }

    /// <summary>The roster id of each rival's ace that flew and was still up at the end (B12), which escapes.</summary>
    public List<int> AcesAlive { get; init; } = new();

    /// <summary>The captain's cannon rounds fired and the ones that hit, the debrief's Gun Hit Ratio.</summary>
    public int GunShots { get; init; }

    public int GunHits { get; init; }

    /// <summary>The contract's bonus objectives met, by kind (phase 4 B18). A contract never rolls one
    /// kind twice, so the career pays each from its own roll of the contract.</summary>
    public List<BonusKind> BonusesMet { get; init; } = new();

    /// <summary>B12: the alerts a smuggling run raised over its ceiling, each cutting its fee (<see cref="ContractTunes.SmugglePay"/>).</summary>
    public int Alerts { get; init; }

    /// <summary>The sortie's waypoints, and how many of them the gang reached. An exhibition is paid by their share
    /// (<see cref="CareerTunes.ExhibitionPay"/>).</summary>
    public int Zones { get; init; }

    public int ZonesFlown { get; init; }

    /// <summary>Whether the sortie flew the contract's rolled weather, which adds its share to the fee.</summary>
    public bool WeatherFlown { get; init; }

    /// <summary>Whether the sortie flew the night its contract rolled, which adds the weather's share.</summary>
    public bool NightFlown { get; init; }

    /// <summary>Whether the sortie flew the weather kind its contract rolled, which adds the kind's share
    /// (<see cref="ContractModifiers.OverlayShare"/>).</summary>
    public bool OverlayFlown { get; init; }

    /// <summary>Whether every plane flown is ferried home for a fee: a near sortie that ended other
    /// than on the zeppelin's hook. The one field set at the sortie's end rather than when the result
    /// is fixed, since the hookup comes after MISSION COMPLETED.</summary>
    public bool Ferried { get; set; }

    /// <summary>The crates taken, by goods, whether collected or carried by a captured prize.</summary>
    public Dictionary<GoodsKind, int> Crates { get; init; } = new();

    /// <summary>Every prize captured, in the order boarded.</summary>
    public List<CapturedPrize> Prizes { get; init; } = new();

    /// <summary>The gang zeppelin's gas bags lost on a base defence: its healthy entries down at the
    /// ending. Any at all wreck the gas cells, a win's too (zeppelin-travel decision 22).</summary>
    public int GasbagsLost { get; init; }

    /// <summary>Whether the defended hull or site fell, which ends the sortie. The collectors winning so finish the career (living-sky decision 4).</summary>
    public bool HullLost { get; init; }

    /// <summary>The crew id of the wingman who turned traitor in flight, null for none. Its plane's report is the one
    /// <see cref="PlaneReport.Pilot"/> names: crashed, it came home a wreck; still up, it flew off.</summary>
    public int? Turned { get; init; }

    /// <summary>The gang planes flown against the gang (B16): a pilot duel's opponent or a mutiny's deserters.</summary>
    public List<RebelReport> Rebels { get; init; } = new();

    /// <summary>Whether the studio's camera plane (B16) still flew at a met primary, which pays its bonus.</summary>
    public bool CameraFilmed { get; init; }

    /// <summary>C23: each third party that joined the sortie (B11), by kind and faction, for the debrief to name.</summary>
    public List<(ThirdParty Kind, string? Faction)> ThirdParties { get; init; } = new();

    /// <summary>C36: where the contract's ambush came in, its flights' mean spawn point in world X and Z, for the debrief's
    /// chart. Null when none was released. Settable so a pose can place one.</summary>
    public (float X, float Z)? Ambush { get; set; }

    /// <summary>A Legends mission's completed-objective mask, as <see cref="Campaign.CampaignProgression"/> reads it (B11).</summary>
    public int Objectives { get; init; }

    /// <summary>The <c>CALLBACK</c> code (965 to 967) of the airframe a Legends mission swapped the captain into, null for none.
    /// The captain's gang plane reports what it took up to the swap.</summary>
    public int? Swap { get; init; }

    /// <summary>An air race's finishing place for the captain, 1 for first, 0 for no finish, a crash or a quit.</summary>
    public int RacePlace { get; init; }
}

/// <summary>One gang plane flown against the gang (B16): its flier's crew id and its plane's index in <see cref="CareerState.Planes"/>.
/// Then whether it went down and whether its flier bailed out; one still up at the end got away.</summary>
public sealed record RebelReport(int Pilot, int Plane, bool Downed, bool Bailed);

/// <summary>One captured prize: a transport or a zeppelin by its world node, and the pilots taken
/// prisoner aboard it, then the ship's name. Its crates are in <see cref="SortieResult.Crates"/>.</summary>
public sealed record CapturedPrize(PrizeKind Kind, string Node, int Captives = 0, string? Name = null);

/// <summary>What the career did with a sortie result, for the debrief to show. It holds the fee
/// and bonus paid, the stock drawn from the hold and the wrecks. Each crashed flier's injury roll
/// is there too, one per flier, the ferry fee charged and the capture's crates and planes. A base
/// defence adds the raiders' plunder and whether its gas cells were wrecked.</summary>
public sealed record SortieOutcome(int Fee, int Bonus, int RoundsUsed, int RocketsUsed, IReadOnlyList<int> Wrecked,
    IReadOnlyList<CrewInjury> Injuries, int Ferry = 0, PrizeOutcome? Prizes = null, int Plunder = 0, bool CellsWrecked = false)
{
    public int Paid => Fee + Bonus + BonusPay + Bounties;

    /// <summary>What the letter of marque's patron paid for enemies brought down (<see cref="Marque.Earned"/>).</summary>
    public int Bounties { get; init; }

    /// <summary>What the patron's prize court kept of the haul; <see cref="Fee"/> is what is left.</summary>
    public int Court { get; init; }

    /// <summary>The patron whose agreement the sortie ended, null for none.</summary>
    public string? LetterEnded { get; init; }

    /// <summary>Whether the gang's agreement was militia service, not a letter of marque.</summary>
    public bool Served { get; init; }

    /// <summary>The term's service sorties flown with this one and those owed, null when it did not count.</summary>
    public (int Flown, int Owed)? ServiceFlown { get; init; }

    /// <summary>The treasure a tip brought home, null for none.</summary>
    public Treasure? Treasure { get; init; }

    /// <summary>The day the target a failed tip warned stands down again, null when none was warned.</summary>
    public int? WarnedUntil { get; init; }

    /// <summary>The next step of the broker's chain, now on the board; null for none.</summary>
    public Contract? Next { get; init; }

    /// <summary>The captives the brig took and those released past its capacity.</summary>
    public CaptiveOutcome? Captives { get; init; }

    /// <summary>Every bonus objective the contract rolled, met or not, revealed on the board or hidden (B18).</summary>
    public IReadOnlyList<BonusOutcome> Bonuses { get; init; } = Array.Empty<BonusOutcome>();

    /// <summary>What the met bonus objectives paid.</summary>
    public int BonusPay => Bonuses.Where(b => b.Met).Sum(b => b.Objective.Pay);

    /// <summary>What became of each rival's ace flown, by roster id (B12, <see cref="CareerState.SettleAce"/>).</summary>
    public IReadOnlyDictionary<int, AceFate> Aces { get; init; } = new Dictionary<int, AceFate>();

    /// <summary>What became of the wingman who turned traitor in flight, null for none (<see cref="SortieResult.Turned"/>).</summary>
    public TraitorOutcome? Traitor { get; init; }

    /// <summary>What became of each deserter of a mutiny fight (B16): killed or jailed when downed, escaped when still up.</summary>
    public IReadOnlyList<TraitorOutcome> Deserters { get; init; } = Array.Empty<TraitorOutcome>();

    /// <summary>The crew ids of the wingmen down behind the lines after this sortie, each with a rescue on the board.</summary>
    public IReadOnlyList<int> Downed { get; init; } = Array.Empty<int>();

    /// <summary>The crew ids of the wingmen who bailed out behind the lines with no rescue offered, gone from the crew.</summary>
    public IReadOnlyList<int> Lost { get; init; } = Array.Empty<int>();

    /// <summary>What the studio paid for its camera plane kept flying (B16), 0 for none.</summary>
    public int StudioPay { get; init; }

    /// <summary>The cash an air race took as its stake; its purse is <see cref="Fee"/>.</summary>
    public int Stake { get; init; }

    /// <summary>C23: each faction's standing moved by the sortie, by faction id, the double-cross's loss included.</summary>
    public IReadOnlyDictionary<string, int> Standing { get; init; } = new Dictionary<string, int>();

    /// <summary>C23: the heat and the fame the sortie moved, as kept within their scales.</summary>
    public int Heat { get; init; }

    public int Fame { get; init; }
}

/// <summary>A traitor wingman's fate at the debrief: killed, or captured into the brig on a bail-out. Escaped is
/// flown off with the plane to join <see cref="Rival"/>, or bailed out with the brig full. The member has left the crew.</summary>
public sealed record TraitorOutcome(CrewMember Member, AceFate Fate, string? Rival = null);

/// <summary>One bonus objective at the debrief: what it asked and paid, whether it was met, and
/// whether the board had revealed it. A hidden one is named here first.</summary>
public sealed record BonusOutcome(BonusObjective Objective, bool Met, bool Revealed);

/// <summary>One crashed flier's injury roll: the member, the outcome, the days out from the crash
/// and the skill point lost, if any. A killed pilot's member stays readable after leaving the crew.</summary>
public sealed record CrewInjury(CrewMember Member, InjuryOutcome Outcome, int Days, PilotSkill? SkillLost);

/// <summary>One item of the salvage pool (wingmen-market decision 18): a wreck's gun mount, engine, rockets of one id,
/// package of rounds or whole airframe. Rounds are <see cref="Ammo"/> in <see cref="Gun"/>'s calibre.
/// <c>Airframe</c> is the wreck's, which sizes an engine. A salvaged part is whole: a ruined one never joins the pool.</summary>
public sealed record SalvageItem(SalvageKind Kind, int Airframe, GunChoice Gun = default, int Engine = 0, string Rocket = "", int Rockets = 0, AmmoKind Ammo = AmmoKind.Slug)
{
    /// <summary>A rounds item's stock line.</summary>
    public AmmoLine Line => new(Gun.Calibre ?? 0, Ammo);

    /// <summary>How many the item holds: a gun's barrels (a twin is two), a stack's rockets, else one (a package of rounds is one).</summary>
    public int Count => Kind switch
    {
        SalvageKind.Gun => Gun.Twin ? 2 : 1,
        SalvageKind.Rockets => Rockets,
        _ => 1,
    };

    /// <summary>The catalogue price of one of <see cref="Count"/>: a barrel, an engine, a rocket, a package of rounds or the
    /// bare airframe. The port's market and sale use these prices.</summary>
    public int UnitPrice(CareerTunes tunes) => Kind switch
    {
        SalvageKind.Gun => new GunStock(Gun.Calibre ?? 0).CataloguePrice,
        SalvageKind.Engine => EngineStock.Of(Airframe, Engine).CataloguePrice,
        SalvageKind.Rockets => tunes.Market.RocketPrice(Rocket),
        SalvageKind.Rounds => PortShelf.PackagePrice(Line, tunes),
        _ => HangarEconomy.Airframes[Airframe].Cost,
    };

    /// <summary>The salvage points the whole item takes: its catalogue price by <see cref="MarketTunes.SalvagePointValue"/>,
    /// rounded up.</summary>
    public int Points(CareerTunes tunes) =>
        (int)Math.Ceiling(Count * UnitPrice(tunes) / (double)Math.Max(1, tunes.Market.SalvagePointValue));
}
