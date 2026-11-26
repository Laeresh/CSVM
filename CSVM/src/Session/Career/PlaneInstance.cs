using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;

namespace CSVM.Session.Career;

/// <summary>The parts of a plane a hit can mark damaged: the four gun slots and the engine.</summary>
[Flags]
public enum PlaneParts
{
    None = 0,
    Gun1 = 1,
    Gun2 = 2,
    Gun3 = 4,
    Gun4 = 8,
    Engine = 16,
}

/// <summary>The four armour zones, in the saved-plane record's order.</summary>
public enum ArmourZone
{
    Nose,
    Tail,
    LeftWing,
    RightWing,
}

/// <summary>What a repair costs: dollars and machine-shop days.</summary>
public readonly record struct RepairQuote(int Cost, int Days)
{
    public bool IsNothing => Cost == 0 && Days == 0;
}

/// <summary>One job of a repair, with the yard's price and the mechanic's work hours. It is a damaged
/// gun or engine (<see cref="Part"/>), or with Part None the lost armour of <see cref="Zone"/>.</summary>
public readonly record struct RepairFix(PlaneParts Part, ArmourZone Zone, int Cost, int Hours);

/// <summary>A plane in the mechanic's queue, by build name, and the hours already put into its
/// current fix. Its <see cref="Refit"/> hours are a refit's, done after the repair's fixes. Without
/// <see cref="Repair"/> the plane is queued for that refit alone and its damage waits.</summary>
public readonly record struct ShopJob(string Plane, int Worked, int Refit = 0, bool Repair = true);

/// <summary>
/// One plane the gang owns: its hangar build, the armour each zone has lost and the parts marked
/// damaged. Damage persists between sorties until repaired; there is no airframe wear. The build
/// is a <see cref="CustomPlaneDef"/> unchanged, so the hangar and the economy read it as they read
/// any custom plane. Zone damage counts the record's armour units, five per hangar press. The two
/// wings stay independent, although the hangar's ARMOR tab sets them together.
/// </summary>
public sealed class PlaneInstance
{
    private readonly int[] _zoneDamage = new int[4];

    public PlaneInstance(CustomPlaneDef build)
    {
        Build = build ?? throw new ArgumentNullException(nameof(build));
    }

    public CustomPlaneDef Build { get; }

    public PlaneParts DamagedParts { get; set; }

    /// <summary>Sorties this plane has flown, kept as flavour.</summary>
    public int Sorties { get; set; }

    /// <summary>Kills scored in this plane, kept as flavour.</summary>
    public int Kills { get; set; }

    /// <summary>Whether the plane flies its airframe's shipped skins under no scheme, as a career enemy
    /// does: a salvaged plane until it is painted (decision 20). The build keeps stock paint underneath
    /// for the Paint tab; a paint pick or the gang paint clears this.</summary>
    public bool ShippedSkins { get; set; }

    /// <summary>The rocket id the player chose per pylon cell (0 to 3 the left wing), null for none. It
    /// stays on the plane across sorties and seat changes. A sortie loads it only as a full rack the
    /// hold covers; an uncovered pylon flies empty and keeps the choice.</summary>
    public string?[] Rockets { get; } = new string?[CustomPlaneDef.MaxHardpointsPerWing * 2];

    /// <summary>Whether any zone or part needs the machine shop.</summary>
    public bool NeedsRepair => DamagedParts != PlaneParts.None || TotalZoneDamage > 0;

    /// <summary>Whether the plane stands in the mechanic's queue (<see cref="CareerState.Shop"/>). It
    /// cannot fly until its last fix is done or it leaves the queue.</summary>
    public bool InShop { get; internal set; }

    /// <summary>Days the port yard still holds the plane for a repair or refit; it cannot fly until
    /// they have passed.</summary>
    public int YardDays { get; internal set; }

    /// <summary>Whether the plane can fly a sortie: out of the shop and the yard, an engine that works
    /// and no armoured zone emptied. A damaged gun, or no gun, does not ground it.</summary>
    public bool CanFly =>
        !InShop
        && YardDays == 0
        && Build.Engine != CustomPlaneDef.EngineNone
        && !DamagedParts.HasFlag(PlaneParts.Engine)
        && Enum.GetValues<ArmourZone>().All(z => ZoneCapacity(z) == 0 || ZoneArmour(z) > 0);

    /// <summary>The catalogue value of the plane without its engine and guns: the airframe, its
    /// hardpoints and the armour units it still holds.</summary>
    public int BareValue =>
        HangarEconomy.Airframes[Build.Airframe].Cost
        + ((Build.LeftHardpoints + Build.RightHardpoints) * HangarEconomy.HardpointCost)
        + (Enum.GetValues<ArmourZone>().Sum(ZoneArmour) * HangarEconomy.ArmourUnitCost);

    /// <summary>Armour units lost across all four zones.</summary>
    public int TotalZoneDamage => _zoneDamage[0] + _zoneDamage[1] + _zoneDamage[2] + _zoneDamage[3];

    /// <summary>The part flag of gun slot 0 to 3.</summary>
    public static PlaneParts GunPart(int slot) => (PlaneParts)(1 << slot);

    /// <summary>The build the captain's seat launches: <see cref="Build"/> itself, or for
    /// <see cref="ShippedSkins"/> a copy in the first pattern its airframe cannot wear, decals kept.
    /// The player's painter paints nothing for such a pattern, which leaves the shipped skins.</summary>
    public CustomPlaneDef FlownBuild()
    {
        if (!ShippedSkins)
        {
            return Build;
        }

        var copy = CustomPlaneStore.Deserialize(CustomPlaneStore.Serialize(Build))!;
        copy.PaintPattern = Enumerable.Range(0, CustomPlaneDef.MaxPaintPattern + 1)
            .FirstOrDefault(p => !HangarPaintTables.Default.Available(p, copy.Airframe));
        copy.NoseDecal = copy.TailDecal = copy.WingDecal = CustomPlaneDef.KeepDecal;
        return copy;
    }

    /// <summary>The armour units a zone holds when whole: the build's presses times five.</summary>
    public int ZoneCapacity(ArmourZone zone) => HangarEconomy.ArmourUnitsPerStep * zone switch
    {
        ArmourZone.Nose => Build.ArmourNose,
        ArmourZone.Tail => Build.ArmourTail,
        ArmourZone.LeftWing => Build.ArmourLeftWing,
        _ => Build.ArmourRightWing,
    };

    /// <summary>Armour units the zone has lost.</summary>
    public int ZoneDamage(ArmourZone zone) => _zoneDamage[(int)zone];

    /// <summary>Armour units the zone still holds.</summary>
    public int ZoneArmour(ArmourZone zone) => ZoneCapacity(zone) - ZoneDamage(zone);

    /// <summary>Sets the units a zone has lost, clamped to what the zone holds.</summary>
    public void SetZoneDamage(ArmourZone zone, int units) =>
        _zoneDamage[(int)zone] = Math.Clamp(units, 0, ZoneCapacity(zone));

    /// <summary>Adds to the units a zone has lost, as a sortie's result does.</summary>
    public void Damage(ArmourZone zone, int units) => SetZoneDamage(zone, ZoneDamage(zone) + Math.Max(0, units));

    /// <summary>The yard's price and days of a full repair: every zone restored and every part mended.</summary>
    public RepairQuote QuoteRepair(CareerTunes tunes)
    {
        var fixes = Fixes(tunes);
        int units = TotalZoneDamage;
        int days = units == 0 ? 0 : (units + tunes.RepairUnitsPerDay - 1) / tunes.RepairUnitsPerDay;
        days += fixes.Count(f => f.Part != PlaneParts.None) * tunes.PartRepairDays;
        return new RepairQuote(fixes.Sum(f => f.Cost), days);
    }

    /// <summary>Every fix a full repair takes, in the mechanic's working order: the engine, each
    /// damaged zone, then each damaged gun.</summary>
    public IReadOnlyList<RepairFix> Fixes(CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var fixes = new List<RepairFix>();
        if (DamagedParts.HasFlag(PlaneParts.Engine))
        {
            fixes.Add(new(PlaneParts.Engine, default, PartRepair(HangarEconomy.EngineLine(Build.Airframe, Build.Engine).Cost, tunes), tunes.EngineFixHours));
        }

        foreach (var zone in Enum.GetValues<ArmourZone>().Where(z => ZoneDamage(z) > 0))
        {
            int units = ZoneDamage(zone);
            fixes.Add(new(PlaneParts.None, zone, units * tunes.RepairCostPerUnit, (units + tunes.ArmourUnitsPerHour - 1) / tunes.ArmourUnitsPerHour));
        }

        var stats = HangarEconomy.Airframes[Build.Airframe];
        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            if (DamagedParts.HasFlag(GunPart(slot)))
            {
                fixes.Add(new(GunPart(slot), default, PartRepair(HangarEconomy.GunLine(stats, Build.Guns[slot], slot).Cost, tunes), tunes.GunFixHours));
            }
        }

        return fixes;
    }

    /// <summary>Makes <paramref name="fix"/> good: its zone restored or its part mended.</summary>
    public void Mend(RepairFix fix)
    {
        if (fix.Part == PlaneParts.None)
        {
            SetZoneDamage(fix.Zone, 0);
        }
        else
        {
            DamagedParts &= ~fix.Part;
        }
    }

    /// <summary>Makes this plane a wreck: every zone emptied, the fitted engine and every mounted
    /// gun damaged. It stays in the hangar, to be repaired at full cost.</summary>
    public void Wreck()
    {
        foreach (var zone in Enum.GetValues<ArmourZone>())
        {
            SetZoneDamage(zone, ZoneCapacity(zone));
        }

        if (Build.Engine != CustomPlaneDef.EngineNone)
        {
            DamagedParts |= PlaneParts.Engine;
        }

        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            if (!Build.Guns[slot].IsEmpty)
            {
                DamagedParts |= GunPart(slot);
            }
        }
    }

    /// <summary>Clears every zone's damage and every damaged part.</summary>
    public void Repair()
    {
        Array.Clear(_zoneDamage);
        DamagedParts = PlaneParts.None;
    }

    private static int PartRepair(int price, CareerTunes tunes) =>
        (int)Math.Round(price * tunes.PartRepairShare, MidpointRounding.AwayFromZero);
}
