using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The set pieces as a kit of the fixed piece files <c>setpieces.py</c>, <c>harbour.py</c>, <c>fort.py</c>, <c>ruins.py</c>
/// and <c>derelicts.py</c> bake. A harbour, a fort and a ruin are fixed layouts. A viaduct, a tunnel and a dam span a given
/// length and ground, so their pieces are laid whole and the leftover is earthwork. Each piece is placed by its origin (<see cref="GeneratedWorld.PlacedObject.Origin"/>).
/// The numbers here are the generator's; keep them in step.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/SetPieceKit.cs.
/// </summary>
public static class SetPieceKit
{
    /// <summary>A viaduct bay, pier line to pier line: a 40 m clear arch on a 5 m pier.</summary>
    public const float Pitch = 45f;

    /// <summary>Metres from the formation down to the arches' springing.</summary>
    public const float Spring = 23f;

    /// <summary>How far an abutment reaches back from its pier line, wing walls included.</summary>
    public const float AbutmentBack = 26f;

    /// <summary>Metres from the formation down to an abutment's foot.</summary>
    public const float AbutmentDepth = 40f;

    /// <summary>The most an arch's feet may stand buried before its bay is left to the bank.</summary>
    public const float MaxBury = 8f;

    /// <summary>One tunnel lining segment, and the lining a portal carries behind its face.</summary>
    public const float Segment = 24f, PortalDepth = 16f;

    /// <summary>One dam block or spillway bay along the crest.</summary>
    public const float Module = 15f;

    /// <summary>A road trestle's bay, its deck over its origin and what a ramp bay falls along it.</summary>
    public const float TrestleBay = 18f, TrestleDeck = 5.6f, TrestleDrop = 1.5f;

    /// <summary>The spillway bays a dam lays over its deepest ground, where the river runs.</summary>
    public const int SpillwayBays = 4;

    /// <summary>The niche lamps along a lining: the first this far in from the piece's start, then one every pitch, sides
    /// alternating from +Z. The glass hangs at this height, this far out from the wall.</summary>
    public const float LampFirst = 6f, LampPitch = 12f, LampHeight = 4.0f, LampOff = 0.75f;

    /// <summary>The middle of a harbour's level apron, metres from its block's low corner.</summary>
    public static readonly Vector2 ApronMiddle = new(1024f, 1216f);

    /// <summary>The ground a fort takes, along its front and back from it, in whole ground quads. All of it is gravel.</summary>
    public static readonly Vector2 FortSize = new(256f, 192f);

    /// <summary>The ruins by the name a biome's profile gives (<c>set_pieces.ruin</c>). Each has the ground it takes, in whole ground
    /// quads and left as it grows, and its pieces on it.</summary>
    public static readonly IReadOnlyDictionary<string, (Vector2 Size, Func<List<Piece>> Lay)> Ruins = new Dictionary<string, (Vector2 Size, Func<List<Piece>> Lay)>(StringComparer.Ordinal)
    {
        ["mission"] = (new Vector2(128f, 128f), Mission),
        ["temple"] = (new Vector2(128f, 192f), Temple),
        ["grain_town"] = (new Vector2(192f, 128f), GrainTown),
        ["ironworks"] = (new Vector2(192f, 128f), Ironworks),
    };

    // The dam's downstream face: plumb this far out for CrestDrop, then battered Slope across per metre down.
    private const float CrestZ = 7f, CrestDrop = 4f, Slope = 0.75f;

    // The powerhouse's middle from the spillway's end: half its 48 m and 3 m clear of the basin's wall.
    private const float PowerhouseAside = 27f;

    // Where the viaduct's and tunnel's works stand, metres from the abutment or portal, and across the line.
    private const float BoxBack = 30f, BoxAcross = 13f, TowerBack = 64f, TowerAcross = -15f;

    // The harbour's quay along its block (tile_core.py's HARBOUR_APRON and HARBOUR_DECK): its ends, its line at the apron
    // and the deck over the sea. A bay's length and depth and the cranes' middle from the face are harbour.py's
    // QUAY_BAY, QUAY_DEEP, and CRANE_FRONT with half of GAUGE. Then the finger pier's middle along the quay and its half width.
    private const float QuayFrom = 512f, QuayTo = 1536f, QuayLine = 1024f, QuayDeck = 5f, QuayBay = 32f, QuayDeep = 64f, CraneMiddle = 8f;
    private const float PierAt = 1090f, PierHalf = 18f;
    private const int PierBays = 7;

    // The yard behind the quay: its two streets' middles, half a street with its kerbs (harbour.py's STREET_HALF) and a
    // siding's rail head over the gravel. The streets lie two bays apart, kerb to kerb.
    private const float StreetHalf = 5.5f, FrontStreet = QuayLine + 14f, BackStreet = FrontStreet + (2f * StreetHalf) + (2f * QuayBay), RailTop = 0.62f;

    // A fort's wall bay (fort.py's BAY), and how many run along its front and down each side. The gate is the front's
    // middle one.
    private const float FortBay = 16f;
    private const int FortFront = 13, FortSide = 10;

    // The most ramp bays at a trestle's end, 12 m of fall.
    private const int RampMost = 8;

    private static readonly int[] PierHeights = { 4, 8, 12, 16, 20, 24, 28, 32 };
    private static readonly int[] BlockHeights = { 10, 20, 30, 40, 50 };
    private static readonly int[] SpillwayHeights = { 30, 40, 50 };

    /// <summary>The ends of the harbour's back street in its block's frame, alike in a mirrored port.</summary>
    public static (Vector2 Low, Vector2 High) BackStreetEnds => (new Vector2(528f, BackStreet), new Vector2(1520f, BackStreet));

    /// <summary>The models a strike on a set piece destroys and a ground defence keeps standing. A ruin has none, so no such job
    /// names one.</summary>
    public static IReadOnlyList<string> WorksOf(SetPieceKind kind) => kind switch
    {
        SetPieceKind.Dam => new[] { "hydro_powerhouse", "transformer_yard", "pylon" },
        SetPieceKind.Harbour => new[] { "freighter", "oil_tank" },
        SetPieceKind.Fort => new[] { "fort_magazine", "fort_barracks" },
        _ => Array.Empty<string>(),
    };

    /// <summary>The tunnel bores: half the clear width, the wall's height and the crown's rise, metres. The large
    /// one passes the Balmoral (27.2 m span) with 6.4 m a side; the small one the fighters up to the Kestrel.</summary>
    public static (float HalfWidth, float Wall, float Rise) Bore(bool small) => small ? (12f, 6f, 9f) : (20f, 8f, 14f);

    /// <summary>Whether a model is a line work, a tunnel, viaduct or dam piece or a pylon, rather than a building. A work's hull
    /// spans a hill or a valley, so vegetation keeps no clearance from it.</summary>
    public static bool IsWork(string model) =>
        model.StartsWith("tunnel", StringComparison.Ordinal) || model.StartsWith("viaduct", StringComparison.Ordinal)
        || model.StartsWith("dam_", StringComparison.Ordinal) || model == "pylon";

    /// <summary>A bore piece's length along its +X: a portal's own lining, a mouth piece's two segments, a lining's one;
    /// 0 for any other model.</summary>
    public static float LengthOf(string model) =>
        model.StartsWith("tunnel_portal", StringComparison.Ordinal) ? PortalDepth
        : model.StartsWith("tunnel_lining_mouth", StringComparison.Ordinal) ? 2f * Segment
        : model.StartsWith("tunnel_lining", StringComparison.Ordinal) ? Segment : 0f;

    /// <summary>The lamps' glass points in a lining or mouth piece's frame, its file's <c>lamp0</c>, <c>lamp1</c> ... nodes,
    /// in order; none for another model.</summary>
    public static IReadOnlyList<Vector3> LampsOf(string model)
    {
        var lamps = new List<Vector3>();
        if (!model.StartsWith("tunnel_lining", StringComparison.Ordinal))
            return lamps;
        float wall = Bore(model.EndsWith("_small", StringComparison.Ordinal)).HalfWidth - LampOff;
        float length = model.Contains("_mouth", StringComparison.Ordinal) ? 2f * Segment : Segment;
        for (int j = 0; LampFirst + (j * LampPitch) < length; j++)
            lamps.Add(new Vector3(LampFirst + (j * LampPitch), LampHeight, j % 2 == 0 ? wall : -wall));
        return lamps;
    }

    /// <summary>Every lamp of <paramref name="pieces"/> in the span's terms: metres along, across and up from the datum.
    /// Linings stand only at heading 0 or 180, the only turns read here.</summary>
    public static IEnumerable<(float Along, float Across, float Y)> Lamps(IEnumerable<Piece> pieces) =>
        from p in pieces
        let d = p.Heading == 180f ? -1f : 1f
        from l in LampsOf(p.Model)
        select (p.Along + (d * l.X), p.Across + (d * l.Z), p.Y + l.Y);

    /// <summary>The viaduct over a span <paramref name="length"/> metres long. The samples in <paramref name="ground"/>
    /// are the ground's depth under the formation at even steps along the span, the river's bed where it is wet.
    /// The water lies <paramref name="water"/> under the formation. Whole bays are centred on the span. A bay
    /// whose arch feet would be buried more than <see cref="MaxBury"/> is dropped at either end. The two abutments come
    /// first, at the deck's two pier lines.</summary>
    public static List<Piece> Viaduct(float length, IReadOnlyList<float> ground, float water)
    {
        int bays = Math.Max(1, (int)((length - (2f * AbutmentBack)) / Pitch));
        float first = 0.5f * (length - (bays * Pitch));
        int from = 0, to = bays;
        while (to - from > 1 && Depth(ground, length, first + (from * Pitch)) - Spring < -MaxBury)
            from++;
        while (to - from > 1 && Depth(ground, length, first + (to * Pitch)) - Spring < -MaxBury)
            to--;

        var pieces = new List<Piece>
        {
            new("viaduct_abutment", first + (from * Pitch), 0f, 0f, 0f),
            new("viaduct_abutment", first + (to * Pitch), 0f, 0f, 180f),
        };
        for (int j = from; j < to; j++)
            pieces.Add(new Piece("viaduct_bay", first + ((j + 0.5f) * Pitch), 0f, 0f, 0f));
        for (int k = from + 1; k < to; k++)
        {
            float at = first + (k * Pitch), depth = Depth(ground, length, at), need = depth - Spring;
            if (need > 0f)
                pieces.Add(Pier(at, need));
            // The starling's walls run 6 m under the water and 2.4 m over it.
            if (depth > water + 0.5f)
                pieces.Add(new Piece("viaduct_starling", at, 0f, -water - 6f, 0f));
        }
        float start = first + (from * Pitch);
        pieces.Add(new Piece("signal_box", start - BoxBack, BoxAcross, float.NaN, 0f));
        pieces.Add(new Piece("water_tower", start - TowerBack, TowerAcross, float.NaN, 0f));
        return pieces;
    }

    /// <summary>The shortest pier reaching <paramref name="need"/> metres under the springing at <paramref name="along"/>
    /// metres along a viaduct's span, the tallest where none does.</summary>
    public static Piece Pier(float along, float need)
    {
        int h = Fit(PierHeights, need);
        return new Piece($"viaduct_pier_{h}", along, 0f, -Spring - h, 0f);
    }

    /// <summary>The road trestle of whole bays, level at least between <paramref name="from"/> and <paramref name="to"/> metres along
    /// its road. Ramp bays lead down from both ends until the deck runs into the ground. The ground lies <paramref name="depth"/>
    /// metres under the level deck at a place along the road. The datum is that deck.</summary>
    public static List<Piece> Trestle(float from, float to, Func<float, float> depth)
    {
        int bays = Math.Max(1, (int)MathF.Ceiling((to - from) / TrestleBay));
        float first = 0.5f * (from + to - (bays * TrestleBay));
        var pieces = Enumerable.Range(0, bays).Select(k => new Piece("trestle_bay", first + ((k + 0.5f) * TrestleBay), 0f, -TrestleDeck, 0f)).ToList();
        foreach (var (end, down) in new[] { (first, -1), (first + (bays * TrestleBay), 1) })
        {
            for (int k = 0; k < RampMost && depth(end + (down * k * TrestleBay)) > k * TrestleDrop; k++)
                pieces.Add(new Piece("trestle_ramp", end + (down * (k + 0.5f) * TrestleBay), 0f, -TrestleDeck - (k * TrestleDrop), down > 0 ? 0f : 180f));
        }
        return pieces;
    }

    /// <summary>The tunnel over a straight span <paramref name="length"/> metres long: a portal at each end facing out
    /// and whole lining segments between. A two-segment mouth piece stands behind each portal where they fit. The
    /// leftover under a segment is split into the approach cuttings. The tool house, tie stack and fan house stand by
    /// the first portal, the fan house across the line from them, 30 m in.</summary>
    public static List<Piece> Tunnel(float length, bool small = false)
    {
        string bore = small ? "_small" : string.Empty;
        int segments = Math.Max(0, (int)((length - (2f * PortalDepth)) / Segment));
        float first = 0.5f * (length - (2f * PortalDepth) - (segments * Segment));
        float last = length - first;
        var pieces = new List<Piece>
        {
            new("tunnel_portal" + bore, first, 0f, 0f, 0f),
            new("tunnel_portal" + bore, last, 0f, 0f, 180f),
        };
        // A mouth piece of two segments behind each portal while they fit, carrying the daylight's fall; deep linings between.
        int mouths = Math.Min(2, segments / 2);
        if (mouths > 0)
            pieces.Add(new Piece("tunnel_lining_mouth" + bore, first + PortalDepth, 0f, 0f, 0f));
        if (mouths > 1)
            pieces.Add(new Piece("tunnel_lining_mouth" + bore, last - PortalDepth, 0f, 0f, 180f));
        for (int j = 2 * Math.Min(mouths, 1); j < segments - (2 * Math.Max(mouths - 1, 0)); j++)
            pieces.Add(new Piece("tunnel_lining" + bore, first + PortalDepth + (j * Segment), 0f, 0f, 0f));
        float aside = (small ? 30f : 50f) + 8f;
        pieces.Add(new Piece("tool_house", first - 40f, aside, float.NaN, 0f));
        pieces.Add(new Piece("tie_stack", first - 58f, aside, float.NaN, 0f));
        pieces.Add(new Piece("vent_house", first + PortalDepth + 30f, -aside, float.NaN, 0f));
        return pieces;
    }

    /// <summary>The dam across a crest <paramref name="crest"/> metres long, its road at the datum, the lake toward
    /// -across. The samples in <paramref name="ground"/> are the valley's depth under the crest at even steps along it. An abutment
    /// closes each end. <see cref="SpillwayBays"/> spillway bays stand over the deepest run with the intake tower
    /// beside them. Every other module is a block reaching its ground. The powerhouse stands at the
    /// toe beside the spillway's basin, the transformer yard below it, and two pylons carry its line away downstream.</summary>
    public static List<Piece> Dam(float crest, IReadOnlyList<float> ground)
    {
        int modules = Math.Max(3, (int)(crest / Module));
        float first = 0.5f * (crest - (modules * Module));
        var depth = Enumerable.Range(0, modules).Select(i => new[] { 0f, 0.5f, 1f }
            .Max(t => Depth(ground, crest, first + ((i + t) * Module)))).ToArray();
        int bays = Math.Min(SpillwayBays, modules - 2);
        // The deepest run of bays, the one nearest the middle among equals.
        int spill = Enumerable.Range(1, modules - 1 - bays).MaxBy(i => (depth.Skip(i).Take(bays).Sum(), -Math.Abs((2 * i) + bays - modules)));
        var pieces = new List<Piece>
        {
            new("dam_abutment", first + (0.5f * Module), 0f, 0f, 0f),
            new("dam_abutment", first + ((modules - 0.5f) * Module), 0f, 0f, 180f),
        };
        for (int i = 1; i < modules - 1; i++)
        {
            float at = first + ((i + 0.5f) * Module);
            bool spillway = i >= spill && i < spill + bays;
            pieces.Add(spillway
                ? new Piece($"dam_spillway_{Fit(SpillwayHeights, depth[i])}", at, 0f, 0f, 0f)
                : new Piece($"dam_block_{Fit(BlockHeights, depth[i])}", at, 0f, 0f, 0f));
        }
        int intake = spill > 1 ? spill - 1 : spill + bays;
        pieces.Add(new Piece("dam_intake", first + ((intake + 0.5f) * Module), 0f, 0f, 0f));
        // The powerhouse stands at the toe beside the stilling basin on the intake's side, its penstocks out of the face.
        int side = intake < spill ? -1 : 1;
        float middle = first + ((side < 0 ? spill : spill + bays) * Module) + (side * PowerhouseAside);
        float toe = Toe(Depth(ground, crest, middle));
        pieces.Add(new Piece("hydro_powerhouse", middle, toe + 4f, float.NaN, 0f));
        // The yard stands on the valley floor between the tailrace and the outflow, since a hillside would bury it.
        pieces.Add(new Piece("transformer_yard", middle - (side * 23f), toe + 87f, float.NaN, 0f));
        pieces.Add(new Piece("pylon", middle + (side * 52f), toe + 110f, float.NaN, 90f));
        pieces.Add(new Piece("pylon", middle + (side * 52f), toe + 290f, float.NaN, 90f));
        return pieces;
    }

    /// <summary>The harbour in its block's frame: along from the block's low corner, across from the open sea to the land, heights from
    /// the quay's deck. The quay covers the slope before the yard, and the finger pier runs out from it with a shed on it. One
    /// steamer lies at the quay under the cranes, and one or two (<paramref name="ships"/> less that one) at the pier. A
    /// <paramref name="mirrored"/> port has its pier left of the middle. Only places are mirrored, as every piece's front keeps its side.</summary>
    public static List<Piece> Harbour(int ships, bool mirrored)
    {
        const float face = QuayLine - QuayDeep, water = -QuayDeck, crane = face + CraneMiddle, sidings = QuayLine - 46f;
        var pieces = Row("quay_bay", QuayFrom, QuayTo, QuayLine);
        pieces.AddRange(Enumerable.Range(0, PierBays).Select(k => new Piece("pier_bay", PierAt, face - ((k + 0.5f) * QuayBay), 0f, 270f)));
        float end = face - (PierBays * QuayBay);
        pieces.Add(new Piece("pier_head", PierAt, end - 8f, 0f, 270f));

        // A steamer's middle lies this far off a face: half her beam, the fenders and a metre of water.
        const float off = 9f, berth = 740f;
        var berths = new[]
        {
            new Piece("freighter", berth, face - off, water, 0f),
            new Piece("freighter", PierAt + PierHalf + off, end + 84f, water, 270f),
            new Piece("freighter", PierAt - PierHalf - off, end + 118f, water, 90f),
        };
        pieces.AddRange(berths.Take(ships));
        // Two cranes work the quay's steamer at a hold either end of her, clear of her masts. The others stand idle.
        foreach (float along in new[] { berth - 16f, berth + 19f, 960f, 1330f })
            pieces.Add(new Piece("harbour_crane", along, crane, 0f, 0f));

        // The transit sheds: a row on the quay behind its sidings, a second across the front street, one on the pier.
        foreach (float along in new[] { 600f, 684f, 768f, 852f, 1240f, 1324f })
            pieces.Add(new Piece("transit_shed", along, QuayLine - 18f, 0f, 0f));
        foreach (float along in new[] { 600f, 684f, 768f, 1324f })
            pieces.Add(new Piece("transit_shed", along, QuayLine + 42f, float.NaN, 0f));
        pieces.Add(new Piece("transit_shed", PierAt, face - 116f, 0f, 270f));

        // The front and back streets, joined by two short ones that part the yard's sidings.
        pieces.AddRange(Row("yard_street", 528f, 1520f, FrontStreet).Concat(Row("yard_street", 528f, 1520f, BackStreet)));
        foreach (float along in new[] { 904f, 1200f })
        {
            for (int k = 0; k < 2; k++)
                pieces.Add(new Piece("yard_street", along, FrontStreet + StreetHalf + ((k + 0.5f) * QuayBay), 0f, 90f));
        }
        foreach (float line in new[] { QuayLine + 67f, QuayLine + 74f })
        {
            foreach (var (from, to) in new[] { (560f, 880f), (928f, 1184f), (1216f, 1504f) })
            {
                pieces.AddRange(Row("yard_track", from, to, line));
                pieces.Add(new Piece("buffer_stop", from + 2f, line, 0.3f, 0f));
                pieces.Add(new Piece("buffer_stop", to - 2f, line, 0.3f, 0f));
            }
        }

        // The wagons on the quay's flush sidings and on the yard's, whose rails stand higher.
        foreach (var (model, first, count, line, rail) in new[]
        {
            ("boxcar", 640f, 6, sidings, 0f), ("boxcar", 900f, 3, sidings, 0f), ("boxcar", 1200f, 4, sidings + 5.5f, 0f),
            ("hopper_loaded", 600f, 7, QuayLine + 67f, RailTop), ("boxcar", 760f, 5, QuayLine + 74f, RailTop), ("hopper_empty", 960f, 6, QuayLine + 74f, RailTop),
            ("locomotive", 1246f, 1, QuayLine + 67f, RailTop), ("boxcar", 1266f, 5, QuayLine + 67f, RailTop), ("caboose", 1332f, 1, QuayLine + 67f, RailTop),
            ("hopper_loaded", 1390f, 5, QuayLine + 74f, RailTop),
        })
        {
            pieces.AddRange(Enumerable.Range(0, count).Select(k => new Piece(model, first + (k * (model == "boxcar" ? 14.4f : 12.6f)), line, rail, 0f)));
        }

        // The tank farm at the back, a bund's breadth and a road between each two, and its drums.
        foreach (float along in new[] { 1336f, 1382f, 1428f })
        {
            foreach (float across in new[] { 152f, 198f })
                pieces.Add(new Piece("oil_tank", along, QuayLine + across, float.NaN, 0f));
        }
        foreach (float along in new[] { 1296f, 1302f, 1308f })
            pieces.Add(new Piece("dump_drums", along, QuayLine + 104f, float.NaN, 0f));

        // Along the back street, fronts to it: the seamen's quarters, the port's power and water, and its offices.
        foreach (var (model, along, across) in new[]
        {
            ("bunkhouse", 836f, 107f), ("bunkhouse", 862f, 107f), ("cookhouse", 888f, 107f), ("powerhouse", 976f, 124f), ("water_tower", 1024f, 112f),
            ("company_store", 1104f, 112f), ("store_a", 1134f, 106f), ("store_b", 1146f, 108f), ("store_c", 1158f, 109f), ("tie_stack", 1230f, 106f), ("tie_stack", 1252f, 106f),
        })
        {
            pieces.Add(new Piece(model, along, QuayLine + across, float.NaN, 180f));
        }

        // The timber yard, and the open storage between the sheds.
        for (int k = 0; k < 16; k++)
            pieces.Add(new Piece("lumber_stacks", 604f + (k % 8 * 20f), QuayLine + 108f + (k / 8 * 22f), float.NaN, k % 3 == 1 ? 90f : 0f));
        foreach (float along in new[] { 616f, 650f, 690f })
            pieces.Add(new Piece("log_deck", along, QuayLine + 160f, float.NaN, 0f));
        for (int k = 0; k < 14; k++)
            pieces.Add(new Piece(k % 4 == 1 ? "dump_tarp" : k % 4 == 3 ? "lumber_stacks" : "crate_stack", 940f + (k % 7 * 36f), QuayLine + 32f + (k / 7 * 18f), float.NaN, k % 3 == 0 ? 90f : 0f));
        foreach (var (along, across) in new[] { (642f, -18f), (726f, -14f), (726f, -22f), (810f, -18f), (960f, -20f), (970f, -26f), (1180f, -20f), (1282f, -18f) })
            pieces.Add(new Piece("crate_stack", along, QuayLine + across, 0f, 0f));
        foreach (float out_ in new[] { 40f, 66f, 170f, 192f })
            pieces.Add(new Piece("crate_stack", PierAt + (out_ > 100f ? 8f : -8f), face - out_, 0f, 90f));

        for (float along = 570f; along < QuayTo; along += 60f)
        {
            if (MathF.Abs(along - PierAt) > PierHalf)
                pieces.Add(new Piece("street_lamp", along, QuayLine - 34f, 0f, 0f));
        }
        for (float along = 560f; along < QuayTo; along += 64f)
        {
            pieces.Add(new Piece("street_lamp", along, FrontStreet + StreetHalf + 1f, 0f, 0f));
            pieces.Add(new Piece("street_lamp", along + 24f, BackStreet + StreetHalf + 1f, 0f, 0f));
        }
        for (float at = 24f; at < PierBays * QuayBay; at += 50f)
            pieces.Add(new Piece("street_lamp", PierAt + PierHalf - 2f, face - at, 0f, 0f));
        return mirrored ? pieces.ConvertAll(p => p with { Along = (2f * ApronMiddle.X) - p.Along }) : pieces;

        static List<Piece> Row(string model, float from, float to, float across) =>
            Enumerable.Range(0, (int)((to - from) / QuayBay)).Select(k => new Piece(model, from + ((k + 0.5f) * QuayBay), across, 0f, 0f)).ToList();
    }

    /// <summary>The harbour's gravel yard in its block's frame, in whole ground quads. It runs from under the quay's deck to past the
    /// back street, with the timber yard and the tank farm behind.</summary>
    public static Rect2[] HarbourYard(bool mirrored) =>
        new[] { new Rect2(512f, 960f, 1024f, 192f), new Rect2(576f, 1152f, 896f, 64f), new Rect2(576f, 1216f, 192f, 64f), new Rect2(1280f, 1216f, 192f, 64f) }
            .Select(r => mirrored ? new Rect2((2f * ApronMiddle.X) - r.End.X, r.Position.Y, r.Size) : r).ToArray();

    /// <summary>The fort in its ground's frame, along from the low corner and across toward its gate. A wall with a gun tower at
    /// each corner stands round a parade ground. Barracks lie on two sides of that. The magazine is in the far corner from
    /// them, banked and apart, and two flak pits stand between it and the gate.</summary>
    public static List<Piece> Fort()
    {
        var middle = 0.5f * FortSize;
        const float x = 0.5f * FortFront * FortBay, z = 0.5f * FortSide * FortBay;
        var pieces = new List<Piece>();
        void Put(string model, float along, float across, float heading = 0f) => pieces.Add(new Piece(model, middle.X + along, middle.Y + across, 0f, heading));
        for (int k = 0; k < FortFront; k++)
        {
            float along = ((k + 0.5f) * FortBay) - x;
            Put(k == FortFront / 2 ? "fort_gate" : "fort_wall", along, z);
            Put("fort_wall", along, -z, 180f);
        }
        for (int k = 0; k < FortSide; k++)
        {
            float across = ((k + 0.5f) * FortBay) - z;
            Put("fort_wall", x, across, 270f);
            Put("fort_wall", -x, across, 90f);
        }

        // Each tower's door opens into the fort.
        foreach (float side in new[] { -x, x })
        {
            Put("fort_tower", side, z);
            Put("fort_tower", side, -z, 180f);
        }
        foreach (var (model, along, across, heading) in new[]
        {
            // The quarters face each other across a lane; the headquarters stands at the parade ground's head, facing the gate.
            ("fort_barracks", -84f, -28f, 270f), ("fort_barracks", -84f, 12f, 270f), ("fort_barracks", -56f, -28f, 90f), ("fort_barracks", -56f, 12f, 90f),
            ("fort_barracks", -8f, -58f, 0f), ("water_tower", -70f, -64f, 0f), ("cookhouse", -78f, 54f, 270f), ("radio_mast", 24f, -60f, 0f),
            ("fort_magazine", 76f, -54f, 0f), ("dump_stack", 54f, -34f, 0f), ("dump_stack", 54f, -28f, 0f), ("dump_tarp", 62f, -31f, 90f),
            ("flak_pit", 38f, -6f, 0f), ("flak_pit", 78f, 0f, 0f), ("mg_nest", -20f, 87f, 0f), ("mg_nest", 20f, 87f, 0f),
            // The carts by the wall, the fuel beside them, and a company under canvas.
            ("wagon_shed", 88f, 22f, 90f), ("wagon_shed", 88f, 40f, 90f), ("fuel_dump", 84f, 62f, 0f),
            ("tent_wall", 28f, 46f, 0f), ("tent_wall", 37f, 46f, 0f), ("tent_wall", 46f, 46f, 0f), ("tent_wall", 55f, 46f, 0f), ("tent_wall", 28f, 58f, 0f),
            ("tent_wall", 37f, 58f, 0f), ("tent_wall", 46f, 58f, 0f), ("tent_wall", 55f, 58f, 0f), ("tent_bell", 66f, 46f, 0f), ("tent_bell", 66f, 58f, 0f),
            ("crate_stack", -40f, 62f, 0f), ("crate_stack", -48f, 62f, 90f), ("lumber_stacks", -56f, 48f, 0f), ("dump_drums", 74f, 66f, 0f),
            ("pole_lamp", -12f, 66f, 0f), ("pole_lamp", 12f, 66f, 0f), ("pole_lamp", -70f, -8f, 270f), ("pole_lamp", 8f, -44f, 0f), ("pole_lamp", 60f, 32f, 180f),
        })
        {
            Put(model, along, across, heading);
        }
        return pieces;
    }

    /// <summary>The desert's adobe mission in its ground's frame. The church fronts a forecourt with a cross. Three ranges close
    /// a court with the well beside it, and a low wall keeps a burial ground and a garden.</summary>
    public static List<Piece> Mission() => Around(new Vector2(128f, 128f), new[]
    {
        ("mission_church", -35f, 24f, 0f), ("mission_cross", -35f, 55f, 0f), ("mission_well", 8f, 11f, 0f),
        ("mission_arcade", -13.5f, 36f, 0f), ("mission_arcade", 2.5f, 36f, 0f), ("mission_arcade", 18.5f, 36f, 0f), ("mission_cells", 34.5f, 36f, 0f),
        ("mission_cells", 46.5f, 32f, 90f), ("mission_arcade", 46.5f, 16f, 90f), ("mission_cells", 46.5f, 0f, 90f),
        ("mission_cells", -3.9f, -12f, 0f), ("mission_arcade", 12.1f, -12f, 0f), ("mission_cells", 28.1f, -12f, 0f), ("mission_cells", 44.1f, -12f, 0f),
        ("mission_wall", -58f, 36f, 90f), ("mission_wall", -58f, 20f, 90f), ("mission_wall", -58f, -12f, 90f), ("mission_wall", -50f, -20f, 180f), ("mission_wall", -34f, -20f, 180f),
        ("mission_wall", -26f, -28f, 90f), ("mission_wall", -26f, -44f, 90f), ("mission_wall", -18f, -52f, 180f), ("mission_wall", -2f, -52f, 180f),
        ("mission_wall", 30f, -52f, 180f), ("mission_wall", 46f, -52f, 180f), ("mission_wall", 54f, -44f, 270f),
    });

    /// <summary>The islands' stone temple in its ground's frame. A paved way runs from the gate past idols and two shrines to the
    /// pyramid's stair, inside a wall the jungle has breached.</summary>
    public static List<Piece> Temple() => Around(new Vector2(128f, 192f), new[]
    {
        ("temple_pyramid", 0f, -44f, 0f), ("temple_gate", 0f, 62f, 0f),
        ("temple_causeway", 0f, 1f, 0f), ("temple_causeway", 0f, 17f, 180f), ("temple_causeway", 0f, 33f, 0f), ("temple_causeway", 0f, 49f, 180f), ("temple_causeway", 0f, 78f, 0f),
        ("temple_idol", -9f, 6f, 270f), ("temple_idol", 9f, 6f, 90f), ("temple_idol", -9f, 44f, 270f), ("temple_idol", 9f, 44f, 90f),
        ("temple_shrine", -35f, 24f, 270f), ("temple_shrine", 35f, 24f, 90f),
        ("temple_wall", -23.6f, 62f, 0f), ("temple_wall", -39.6f, 62f, 0f), ("temple_wall", 23.6f, 62f, 0f), ("temple_wall", 39.6f, 62f, 0f),
        ("temple_wall", -48.5f, 53f, 270f), ("temple_wall", -48.5f, 21f, 270f), ("temple_wall", -48.5f, 5f, 270f), ("temple_wall", -48.5f, -27f, 270f),
        ("temple_wall", 48.5f, 53f, 90f), ("temple_wall", 48.5f, 37f, 90f), ("temple_wall", 48.5f, 5f, 90f),
    });

    /// <summary>The Plains' burnt-out grain town in its ground's frame. The bank and the stores face each other over the main
    /// street and houses stand behind them. The street ends at two elevators on a dead siding.</summary>
    public static List<Piece> GrainTown() => Around(new Vector2(192f, 128f), new[]
    {
        ("burnt_street", -48f, 0f, 0f), ("burnt_street", -32f, 0f, 180f), ("burnt_street", -16f, 0f, 0f), ("burnt_street", 0f, 0f, 180f),
        ("burnt_street", 16f, 0f, 0f), ("burnt_street", 32f, 0f, 180f), ("burnt_street", 48f, 0f, 0f),
        ("burnt_bank", -54f, -17.5f, 0f), ("burnt_store", -36f, -16.4f, 0f), ("burnt_store", -20f, -16.4f, 0f), ("burnt_store", 16f, -16.4f, 0f),
        ("burnt_store", -44f, 16.4f, 180f), ("burnt_store", -12f, 16.4f, 180f), ("burnt_store", 4f, 16.4f, 180f), ("burnt_church", 32f, 24f, 180f),
        ("burnt_house", -74f, -30f, 0f), ("burnt_house", -36f, -48f, 0f), ("burnt_house", 0f, -46f, 0f), ("burnt_house", -68f, 28f, 180f),
        ("burnt_house", -32f, 46f, 180f), ("burnt_house", 6f, 48f, 180f), ("burnt_tank", 38f, -34f, 180f),
        ("burnt_elevator", 70f, -26f, 90f), ("burnt_crib", 70f, 24f, 90f), ("yard_track", 82f, -32f, 90f), ("yard_track", 82f, 0f, 90f), ("yard_track", 82f, 32f, 90f),
        ("buffer_stop", 82f, -46f, 90f), ("buffer_stop", 82f, 46f, 90f),
        ("grain_bin_derelict", 54f, 44f, 0f), ("windmill_derelict", -84f, 50f, 0f),
    });

    /// <summary>Appalachia's abandoned ironworks in its ground's frame. The furnace stands over its foundry, its stoves and
    /// blowing engine beside it and the coke ovens behind. The first stone stack and the slag heap lie apart.</summary>
    public static List<Piece> Ironworks() => Around(new Vector2(192f, 128f), new[]
    {
        ("iron_furnace", 2f, -16f, 0f), ("iron_stoves", 34f, -18f, 0f), ("iron_engine", 62f, -18f, 0f), ("iron_hall", -2f, 14f, 0f),
        ("iron_ovens", -4f, -50f, 0f), ("iron_ovens", 12f, -50f, 0f), ("iron_ovens", 28f, -50f, 0f), ("iron_ovens", 44f, -50f, 0f),
        ("iron_chimney", 40f, 8f, 0f), ("iron_chimney", 80f, -34f, 90f), ("iron_stack", -46f, -34f, 0f), ("iron_slag", -62f, 34f, 0f),
        ("yard_track", -4f, 34f, 0f), ("yard_track", 28f, 34f, 0f), ("yard_track", 60f, 34f, 0f),
        ("buffer_stop", -18f, 34f, 0f), ("buffer_stop", 74f, 34f, 0f),
    });

    /// <summary>Metres downstream of the dam's upstream face its toe stands, <paramref name="depth"/> under the crest.</summary>
    public static float Toe(float depth) => CrestZ + (Slope * Math.Max(depth - CrestDrop, 0f));

    /// <summary>A named debug assembly for <c>--debug-models</c> over the ground <paramref name="groundAt"/> gives along
    /// its run, or null for another name. It gives the pieces, the datum's height (the formation or the crest) and the
    /// run's length. The name <c>viaduct</c> (or <c>viaduct30</c>) stands B6's 400 m at the rail's 30 m over the ground at
    /// its middle. The names <c>viaduct20</c> and <c>viaduct40</c> stand those heights. The dam's crest stands 40 m over its middle.</summary>
    public static (List<Piece> Pieces, float Datum, float Length)? Assembly(string name, Func<float, float> groundAt)
    {
        float? viaduct = name switch { "viaduct" or "viaduct30" => 30f, "viaduct20" => 20f, "viaduct40" => 40f, _ => null };
        if (viaduct is { } h)
        {
            float datum = groundAt(200f) + h;
            var depth = Enumerable.Range(0, 41).Select(i => datum - groundAt(i * 10f)).ToArray();
            return (Viaduct(400f, depth, h - 1f), datum, 400f);
        }
        if (name is "tunnel" or "tunnel_small")
        {
            const float length = (2f * PortalDepth) + (14f * Segment);
            return (Tunnel(length, name == "tunnel_small"), groundAt(0f), length);
        }
        if (name == "dam")
        {
            float datum = groundAt(150f) + 40f;
            var depth = Enumerable.Range(0, 31).Select(i => datum - groundAt(i * 10f)).ToArray();
            return (Dam(300f, depth), datum, 300f);
        }
        return null;
    }

    // The ground's depth at s metres along a span of the given length, between the evenly spaced samples.
    private static float Depth(IReadOnlyList<float> samples, float length, float s)
    {
        if (samples.Count == 1)
            return samples[0];
        float f = Math.Clamp(s / length, 0f, 1f) * (samples.Count - 1);
        int i = Math.Min((int)f, samples.Count - 2);
        return samples[i] + ((samples[i + 1] - samples[i]) * (f - i));
    }

    // Pieces laid about the middle of their ground, all on its one level.
    private static List<Piece> Around(Vector2 size, (string Model, float Along, float Across, float Heading)[] pieces) =>
        pieces.Select(p => new Piece(p.Model, (0.5f * size.X) + p.Along, (0.5f * size.Y) + p.Across, 0f, p.Heading)).ToList();

    // The shortest piece reaching the need, else the tallest there is.
    private static int Fit(int[] heights, float need) => heights.FirstOrDefault(h => h >= need, heights[^1]);

    /// <summary>One piece of a set piece: its file and its origin's metres along the span and across it, +Z in its
    /// frame. The origin stands Y metres from the datum, or on the ground where Y is NaN. The heading is degrees
    /// from the span's run, 180 to face back.</summary>
    public readonly record struct Piece(string Model, float Along, float Across, float Y, float Heading);
}
