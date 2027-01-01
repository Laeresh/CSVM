using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Weapons;
using CSVM.Utils;

namespace CSVM.Flight.Hangar;

/// <summary>One paint slot's colour as the 0-255 sRGB triple the saved record stores. Not a Godot
/// <c>Color</c> so the model stays engine-free; <c>PaintScheme.FromBytes</c> is the conversion
/// when a build reaches the painter.</summary>
public readonly record struct PaintColour(byte R, byte G, byte B);

/// <summary>One gun slot's pick: the calibre dropdown row (0-4, thirty through seventy cal) or
/// empty, plus the twin bit that doubles the mount. Null calibre is the record's id 5, the
/// explicit empty slot.</summary>
public readonly record struct GunChoice(int? Calibre, bool Twin)
{
    /// <summary>Whether the slot mounts nothing (the record's gun id 5).</summary>
    public bool IsEmpty => Calibre is null;
}

/// <summary>
/// A custom-built plane as CSVM models it: exactly the decoded 204-byte record's chosen fields
/// (docs/formats/paint.md "Saved custom planes"), minus everything the original derives at commit
/// (+0x98 empties, +0xa8 display cells, the +0x28/+0x3c totals), which are recomputed, never
/// stored. Engine-free by design: screens edit it, the economy prices it, and
/// <see cref="CustomPlaneStore"/> persists it as CSVM's own JSON; the 204-byte format itself is
/// import-only.
/// </summary>
public sealed class CustomPlaneDef
{
    /// <summary>The longest name a plane may carry: the original's saved-plane index is 33-byte
    /// records (docs/formats/paint.md), so 32 characters plus the terminator.</summary>
    public const int MaxNameLength = 32;

    /// <summary>Engine ids run 0-6; 6 is the explicit no-engine pick the purchase gate rejects.</summary>
    public const int EngineNone = 6;

    /// <summary>Armour is bought by the press, 0-12 per zone, one press being
    /// <see cref="HangarEconomy.ArmourUnitsPerStep"/> units. ⚠ The zone fields below count
    /// presses, so the record's own 0-60 unit count is five times any of them and the field is
    /// priced through <see cref="HangarEconomy.ArmourStepCost"/>, never the per-unit one.</summary>
    public const int MaxArmourUnits = 12;

    /// <summary>Every airframe has exactly four gun slots; slot titles vary, the count does not.</summary>
    public const int GunSlots = 4;

    /// <summary>Gun calibre dropdown rows 0-4.</summary>
    public const int MaxCalibre = 4;

    /// <summary>Hardpoints are counted per wing, 0-4.</summary>
    public const int MaxHardpointsPerWing = 4;

    /// <summary>Paint pattern indices run 0-13.</summary>
    public const int MaxPaintPattern = 13;

    /// <summary>The stock paint pattern, Fortune Hunters, which every airframe may wear: every
    /// airframe's stock template at <c>0x00619f58</c> carries pattern 4 with decals 40/8/7
    /// (docs/org/hangar.md). A fresh hangar build and a career's new plane load its defaults.</summary>
    public const int StockPattern = 4;

    /// <summary>The longest paint job id kept, the most characters a folder name can have.</summary>
    public const int MaxPaintJobLength = 255;

    /// <summary>Swatch-table rows run 0-26 (record +0x44..+0x4c).</summary>
    public const int MaxSwatch = 26;

    /// <summary>The decal set is the gapless 00-49 texture series (record +0x5c..+0x64).</summary>
    public const int MaxDecal = 49;

    /// <summary>A decal slot keeping the aircraft's shipped placeholder texture. Not a value the
    /// original can store. A record with no pattern loaded has no authored decal, and this says
    /// so rather than claiming decal 0.</summary>
    public const int KeepDecal = -1;

    /// <summary>An ammunition slot nobody has picked for. Not a value the campaign record has: its
    /// own field starts at 0, which IS an ammunition (slug), so a stored plane needs a value
    /// meaning "left alone" or every hangar-built plane written before the field existed would
    /// start claiming slug on all four mounts.</summary>
    public const int NoAmmoPick = -1;

    /// <summary>A pylon nobody has picked for, the same 0 the campaign record uses (its ordnance
    /// values are one-based for exactly this reason).</summary>
    public const int NoOrdnancePick = 0;

    /// <summary>The last stock airframe id, 10: <see cref="Airframe"/> is a stock id, the stat
    /// table's row. A mod airframe has no int id here.</summary>
    public static readonly int MaxAirframe = StockAirframes.Nodes.Count - 1;

    // The longest shipped ramp is ten, so this is the ceiling a shade clamps to when no swatch
    // table loaded and the row's own length is unknown.
    private const int MaxShadeWithoutTable = 9;

    /// <summary>The plane's name. Also its identity in the store: the original saves
    /// <c>Planes\%s</c> and overwrites by name, and our store keeps that contract.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Airframe id, 0-10 (record +0x2c). A plane built on a mod airframe holds the mod's
    /// parent here, which every int-indexed reader (the stat table, campaign, wire) flies.</summary>
    public int Airframe { get; set; }

    /// <summary>The mod airframe's id (a <see cref="ModPlane.Id"/>), or null for a stock plane. Kept
    /// as stored whether or not the mod is installed; see <see cref="ModIn"/>.</summary>
    public string? ModAirframe { get; set; }

    /// <summary>Engine id, 0-6 with 6 = none (defaults to none, as an unstarted build has no
    /// engine to fly on).</summary>
    public int Engine { get; set; } = EngineNone;

    /// <summary>Nose armour presses, 0-12 (record +0x74, holding the units, so x5).</summary>
    public int ArmourNose { get; set; }

    /// <summary>Tail armour presses, 0-12 (record +0x78).</summary>
    public int ArmourTail { get; set; }

    /// <summary>Left wing armour presses, 0-12 (record +0x7c).</summary>
    public int ArmourLeftWing { get; set; }

    /// <summary>Right wing armour presses, 0-12 (record +0x80).</summary>
    public int ArmourRightWing { get; set; }

    /// <summary>The four gun slots (record +0x84 twin bits, +0x88-0x94 ids). Fixed length
    /// <see cref="GunSlots"/>; entries default to empty.</summary>
    public GunChoice[] Guns { get; } = new GunChoice[GunSlots];

    /// <summary>Left wing hardpoint count, 0-4 (record +0x34).</summary>
    public int LeftHardpoints { get; set; }

    /// <summary>Right wing hardpoint count, 0-4 (record +0x38).</summary>
    public int RightHardpoints { get; set; }

    /// <summary>Paint pattern index, 0-13 (record +0x40; 13 remaps to 11 for the icon, a display
    /// rule that stays out of the model).</summary>
    public int PaintPattern { get; set; }

    /// <summary>The id of the paint job worn over <see cref="PaintPattern"/>, or null. The pattern beside it
    /// is <see cref="StockPattern"/>, which the plane wears where the job is missing. ⚠ Text from
    /// a file or another machine: only <see cref="Mech3.Paint.PaintJobs"/> looks it up, and no path comes from it.</summary>
    public string? PaintJob { get; set; }

    /// <summary>The paint job of a plane read off the wire, by content hash (<see cref="Mech3.Paint.ReceivedPaint"/>),
    /// or null. Worn in place of <see cref="PaintJob"/> and never saved.</summary>
    public string? PaintHash { get; set; }

    /// <summary>The three paint slots' swatch rows, 0-26 (record +0x44..+0x4c). Slot 0 is the
    /// identity/body colour, 1 the dark trim, 2 the light trim.</summary>
    public int[] PaintColours { get; } = new int[HangarPaintTables.Slots];

    /// <summary>The three paint slots' shade variants within their colour's ramp (record
    /// +0x50..+0x58). A colour pick resets its slot's shade; see <see cref="SetPaintColour"/>.</summary>
    public int[] PaintShades { get; } = new int[HangarPaintTables.Slots];

    /// <summary>Nose decal, 0-49 or <see cref="KeepDecal"/> (record +0x5c).</summary>
    public int NoseDecal { get; set; } = KeepDecal;

    /// <summary>Tail decal, 0-49 or <see cref="KeepDecal"/> (record +0x60).</summary>
    public int TailDecal { get; set; } = KeepDecal;

    /// <summary>Wing decal, 0-49 or <see cref="KeepDecal"/> (record +0x64).</summary>
    public int WingDecal { get; set; } = KeepDecal;

    /// <summary>Remake-only: each decal slot's own picture, nose, tail and wing, as
    /// <see cref="Mech3.Paint.DecalPixels"/> pixels, or null. A picture is worn over its slot's index.</summary>
    public byte[]?[] CustomDecals { get; } = new byte[]?[HangarPaintTables.Slots];

    /// <summary>Per-gun-slot ammunition pick, in <c>Session.Campaign.OwnedPlane.Ammo</c>'s own encoding, or
    /// <see cref="NoAmmoPick"/> for a slot the campaign never fitted. Optional in the stored file:
    /// the campaign's EXPORT is what writes it, so a plane built in the hangar carries none and
    /// flies its base fit.</summary>
    public int[] Ammo { get; } = NothingPicked();

    /// <summary>Per-pylon ordnance pick, eight cells, in <c>Session.Campaign.OwnedPlane.Ordnance</c>'s own
    /// one-based encoding with <see cref="NoOrdnancePick"/> for a cell the campaign never fitted.
    /// Optional in the stored file, exactly as <see cref="Ammo"/> is.</summary>
    public int[] Ordnance { get; } = new int[LoadoutChoice.MaxPylon];

    /// <summary>Whether the campaign has exported a loadout into this record at all. What decides
    /// whether the stored file carries the block, so a hangar-built plane's file is what it was
    /// before this field existed.</summary>
    public bool HasLoadout
    {
        get
        {
            foreach (int pick in Ammo)
            {
                if (pick != NoAmmoPick)
                {
                    return true;
                }
            }

            foreach (int cell in Ordnance)
            {
                if (cell != NoOrdnancePick)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Whether the campaign built or granted this aircraft and nobody has pressed EXPORT on
    /// it yet, which is what keeps it out of the Instant Action and Free Flight pickers. ⚠ False is
    /// the meaning of an absent field and must stay so: a file written before this existed, and every
    /// plane built at a wallet-free door, reads as exported.</summary>
    public bool AwaitingExport { get; set; }

    /// <summary>Paint slot 1, the identity/body colour, resolved from its index pair. Derived, as
    /// the original's own record +0x68 is: <c>FUN_00406840</c> recomputes that RGBA cache from the
    /// colour and shade indices before every save, so the pair is what a plane's paint IS.</summary>
    public PaintColour Colour1 => PaintColourAt(0);

    /// <summary>Paint slot 2, the dark trim, resolved from its index pair.</summary>
    public PaintColour Colour2 => PaintColourAt(1);

    /// <summary>Paint slot 3, the light trim, resolved from its index pair.</summary>
    public PaintColour Colour3 => PaintColourAt(2);

    /// <summary>A slot's resolved RGB, through the swatch table (<c>FUN_004067c0</c>).</summary>
    public PaintColour PaintColourAt(int slot) =>
        slot >= 0 && slot < PaintColours.Length
            ? HangarPaintTables.Default.Resolve(PaintColours[slot], PaintShades[slot])
            : default;

    /// <summary>The mod this plane is built on, out of <paramref name="mods"/>, or null for a stock
    /// plane. A mod that is not installed is null too, so the plane builds as its stored parent
    /// (<see cref="Airframe"/>). The first such read per id logs a warning.</summary>
    public ModPlane? ModIn(ModPlanes mods) =>
        ModAirframe is { } id ? mods.FindOrWarn(id, $"custom plane {Name}", Airframe) : null;

    /// <summary>The planes.zbd node this plane flies as: its mod's id when <paramref name="mods"/>
    /// holds it, else its stock airframe's node.</summary>
    public string FlownNode(ModPlanes mods) => ModIn(mods)?.Id ?? StockAirframes.Node(Airframe);

    /// <summary>Picks a slot's colour, resetting its shade to that swatch row's own default. The
    /// reset is the original's (callback 2237 at <c>0x0040d402</c>) and is why picking a colour in
    /// the paint UI lands on the artist's chosen brightness rather than keeping the old one.</summary>
    public void SetPaintColour(int slot, int colour)
    {
        if (slot < 0 || slot >= PaintColours.Length)
        {
            return;
        }

        PaintColours[slot] = Math.Clamp(colour, 0, MaxSwatch);
        PaintShades[slot] = HangarPaintTables.Default.DefaultShadeFor(PaintColours[slot]);
    }

    /// <summary>Loads a pattern's six colour/shade defaults over this plane's own (the original's
    /// callback 2238 SET at <c>0x0040d4ba</c>). It also loads the pattern's three decals, which
    /// the original leaves alone. A paint job worn comes off.</summary>
    public void LoadPatternDefaults(int pattern)
    {
        PaintJob = null;
        PaintPattern = Math.Clamp(pattern, 0, MaxPaintPattern);
        if (HangarPaintTables.Default.PatternEntry(PaintPattern) is not { } entry)
        {
            return;
        }

        for (int slot = 0; slot < PaintColours.Length; slot++)
        {
            if (slot < entry.Colours.Count && slot < entry.Shades.Count)
            {
                PaintColours[slot] = entry.Colours[slot];
                PaintShades[slot] = entry.Shades[slot];
            }
        }

        if (entry.Decals.Count == 3)
        {
            NoseDecal = entry.Decals[0];
            TailDecal = entry.Decals[1];
            WingDecal = entry.Decals[2];
        }

        Clamp();
    }

    /// <summary>Puts paint job <paramref name="id"/> on: its default colours as the nearest swatches, and its
    /// suggested decals where it has any.</summary>
    public void WearJob(string id, Mech3.Paint.PaintJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        (PaintJob, PaintPattern) = (id, StockPattern);
        for (int slot = 0; slot < PaintColours.Length; slot++)
        {
            byte[] rgb = job.Colors[slot];
            (PaintColours[slot], PaintShades[slot]) = HangarPaintTables.Default.Nearest(new PaintColour(rgb[0], rgb[1], rgb[2]));
        }

        if (job.Decals is { } decals)
        {
            // A slot the job leaves empty keeps the plane's pick: without one it would show the model's placeholder.
            int Pick(int slot, int own) => decals[slot] >= 0 ? decals[slot] : own;
            (NoseDecal, TailDecal, WingDecal) = (Pick(0, NoseDecal), Pick(1, TailDecal), Pick(2, WingDecal));
        }

        Clamp();
    }

    /// <summary>Copies a campaign record's ammunition and ordnance picks over this plane's, and
    /// touches nothing else. ⚠ That restraint is the contract: EXPORT sets the loadout of a plane
    /// the hangar may already have built, and rewriting its paint, armour or engine from a campaign
    /// record that holds none of the three would throw the build away.</summary>
    public void SetLoadout(IReadOnlyList<int> ammo, IReadOnlyList<int> ordnance)
    {
        for (int slot = 0; ammo != null && slot < Ammo.Length && slot < ammo.Count; slot++)
        {
            Ammo[slot] = ammo[slot];
        }

        for (int cell = 0; ordnance != null && cell < Ordnance.Length && cell < ordnance.Count; cell++)
        {
            Ordnance[cell] = ordnance[cell];
        }
    }

    /// <summary>Forces every field into its decoded range, in place, and returns this. The store
    /// runs it on both load and save, so an out-of-range value from a hand-edited file (or a
    /// screen bug) can never leave the model claiming an airframe or calibre that does not
    /// exist. <see cref="Ammo"/> and <see cref="Ordnance"/> are the exception: their vocabulary is
    /// <c>Session.Campaign.CampaignLoadout</c>'s, the one decoder of both, which reads anything outside it
    /// as the stock fit, so they are round-tripped as stored rather than pinned here.</summary>
    public CustomPlaneDef Clamp()
    {
        Airframe = Math.Clamp(Airframe, 0, MaxAirframe);
        Engine = Math.Clamp(Engine, 0, EngineNone);
        ArmourNose = Math.Clamp(ArmourNose, 0, MaxArmourUnits);
        ArmourTail = Math.Clamp(ArmourTail, 0, MaxArmourUnits);
        ArmourLeftWing = Math.Clamp(ArmourLeftWing, 0, MaxArmourUnits);
        ArmourRightWing = Math.Clamp(ArmourRightWing, 0, MaxArmourUnits);
        for (int i = 0; i < Guns.Length; i++)
        {
            if (Guns[i].Calibre is { } c)
            {
                Guns[i] = Guns[i] with { Calibre = Math.Clamp(c, 0, MaxCalibre) };
            }
        }

        LeftHardpoints = Math.Clamp(LeftHardpoints, 0, MaxHardpointsPerWing);
        RightHardpoints = Math.Clamp(RightHardpoints, 0, MaxHardpointsPerWing);
        PaintPattern = Math.Clamp(PaintPattern, 0, MaxPaintPattern);
        if (PaintJob is { Length: 0 or > MaxPaintJobLength } || PaintJob?.Any(char.IsControl) == true)
        {
            PaintJob = null;
        }

        for (int slot = 0; slot < PaintColours.Length; slot++)
        {
            PaintColours[slot] = Math.Clamp(PaintColours[slot], 0, MaxSwatch);

            // Ramps are eight to ten long, so the ceiling is the row's own, not a shared one.
            int shades = HangarPaintTables.Default.ShadeCount(PaintColours[slot]);
            PaintShades[slot] = Math.Clamp(PaintShades[slot], 0, shades > 0 ? shades - 1 : MaxShadeWithoutTable);
        }

        NoseDecal = ClampDecal(NoseDecal);
        TailDecal = ClampDecal(TailDecal);
        WingDecal = ClampDecal(WingDecal);
        for (int slot = 0; slot < CustomDecals.Length; slot++)
        {
            CustomDecals[slot] = CustomDecals[slot] is { Length: Mech3.Paint.DecalPixels.Bytes } pixels ? pixels : null;
        }

        return this;
    }

    // Four slots nobody has picked for, which is what a plane the campaign never exported carries.
    private static int[] NothingPicked()
    {
        var slots = new int[GunSlots];
        Array.Fill(slots, NoAmmoPick);
        return slots;
    }

    // Anything outside the shipped set becomes the keep-the-placeholder sentinel rather than a
    // decal nobody chose: an out-of-range index names no texture at all.
    private static int ClampDecal(int decal) => decal >= 0 && decal <= MaxDecal ? decal : KeepDecal;
}
