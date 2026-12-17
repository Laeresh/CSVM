using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Lumber camps and pirate hideouts with a dirt landing strip (PLAN-appalachia-biome F16).
/// The <see cref="GeneratedWorld.Grid"/> lays them before the farms, on a seeded stream of their own. Each stands on ground
/// levelled to a plane. Its dirt is drawn as farm plots in the farms' yard and lane grounds. Counts and sizes come from
/// <see cref="BiomeProfile.CampTune"/>.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/GeneratedCamps.cs.
/// </summary>
public static class GeneratedCamps
{
    /// <summary>The kinds a <see cref="Camp"/> is.</summary>
    public const string Lumber = "lumber_camp", Hideout = "hideout";

    /// <summary>The search both kinds may use: the base pads' walk over the map for dry, level ground of their own.</summary>
    public const string OpenGround = "open_ground";

    // TUNE. The least a street's edge keeps off a house, which GeneratedCoalTowns keeps clear between two rows.
    internal const float StreetKeep = 2f;

    // The hideout's plane shelter, before which a strip's parking point lies.
    private const string Shelter = "plane_shelter";

    private const float Q = GeneratedWorld.MeshMetres;

    // A quad's diagonal. Every mesh triangle touching a point has its corners within it, so ground levelled that far past
    // a strip is flat between the vertices.
    private const float MeshReach = 1.4143f * Q;

    // TUNE. Metres a levelled zone eases back to the natural ground over, and a yard is levelled past its parts.
    private const float Ease = 64f, YardGrow = 24f;

    // Metres between the samples a zone's ground is tested at.
    private const float Step = 16f;

    // TUNE. Metres a levelled zone keeps off a line's carve or the rail's earthwork, and off a place's buildings.
    private const float LineKeep = 16f, TownKeep = 80f;

    // TUNE. Metres past a coal town's buildings its road starts.
    private const float TownRoad = 20f;

    // TUNE. Metres the farms keep off a camp's ground and a road off a place's buildings, and between a strip's edge and the hideout's nearest building.
    private const float KeepMargin = 12f, StripGap = 25f;

    // Metres past a hideout's buildings its grove reaches: ForestCover's 110 m and its fray.
    private const float GroveKeep = 150f;

    // TUNE. Metres a valley's quiet end lies inside the map's inner square, so its lanes reach it.
    private const float EdgeKeep = 1500f;

    // TUNE. Metres past a cut-over's edge a lumber camp may stand, on spots SpotStep apart.
    private const float FootWalk = 1200f, SpotStep = 48f;

    // TUNE. The widest stream, metres, a camp's track fords.
    private const float FordWidth = 12f;

    // TUNE. Metres from the rail's middle a road by the rail runs: twice a road's width past the bed's shoulder. A road
    // turning onto a level crossing rounds clear of the bed. Then the most a crossing's ground may stand off the formation.
    private const float RailSide = 24f, LevelHold = 1f;

    // TUNE. How many nodes by the rail a start's road may run to, nearest first. The longest leg to one, and from one on
    // to a lane, metres.
    private const int StartLegs = 4;
    private const float StartLeg = 400f, LaneLeg = 240f;

    // A hideout site's score added on a valley with a coal town, a lumber camp or the rail, so a quiet valley comes first.
    private const float BusyValley = 10000f;

    // The hash layers of the open ground walks' orders, and metres either side of a site its slope is read at.
    private const int CampLayer = 350, HideoutLayer = 351;
    private const float SlopeReach = 128f;

    /// <summary>Where lumber camps may look for ground, by the name <c>camps.camp_search</c> gives it. Each has what a profile
    /// needs for its worlds to hold any, as a test and in words.</summary>
    internal static IReadOnlyDictionary<string, (Func<BiomeProfile, bool> Held, string Needs)> CampSearches { get; } =
        new Dictionary<string, (Func<BiomeProfile, bool>, string)>(StringComparer.Ordinal)
        {
            // ForestCover plans its cut-overs by a siding or a creek alone.
            ["cut_overs"] = (p => p.Forest.SeedShare > 0 && p.Forest.CutsMax > 0 && (GeneratedFarms.Lines["rivers"].Held(p) || GeneratedFarms.Lines["rails"].Held(p)),
                "a closed forest with cut-overs, and a river or a rail they lie by"),
            [OpenGround] = (_ => true, string.Empty),
        };

    /// <inheritdoc cref="CampSearches"/>
    internal static IReadOnlyDictionary<string, (Func<BiomeProfile, bool> Held, string Needs)> HideoutSearches { get; } =
        new Dictionary<string, (Func<BiomeProfile, bool>, string)>(StringComparer.Ordinal)
        {
            ["valley_floors"] = (GeneratedFarms.Lines["valley_floors"].Held, GeneratedFarms.Lines["valley_floors"].Needs),
            [OpenGround] = (_ => true, string.Empty),
        };

    /// <summary>Lays the lumber camps, then the hideouts, on the ground <paramref name="g"/>'s profile has each look for, levelling
    /// it. Appends their models to <paramref name="objects"/>. Draws on its own seeded stream.</summary>
    internal static List<Camp> Lay(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects)
    {
        var t = g.Profile.Camps;
        var rng = new Random(unchecked((g.Seed * 7919) + 71));
        var camps = new List<Camp>();
        int lumber = rng.Next(t.CampsMin, Math.Max(t.CampsMin, t.CampsMax) + 1);
        // The largest cut-overs first: each holds one camp, and a camp that will not fit leaves its turn to the next.
        var cuts = t.CampSearch == OpenGround ? Enumerable.Repeat((ForestCover.CutOver?)null, lumber)
            : (g.CutOvers ?? Array.Empty<ForestCover.CutOver>()).OrderByDescending(c => c.Radii.X * c.Radii.Y).Select(c => (ForestCover.CutOver?)c).ToList();
        foreach (var cut in cuts)
        {
            if (camps.Count >= lumber)
                break;
            if (LayCamp(g, cut, GeneratedKits.Pick(GeneratedKits.LumberCamps, t.CampKits, rng), camps) is { } camp)
                camps.Add(camp);
        }
        int hideouts = rng.Next(t.HideoutsMin, Math.Max(t.HideoutsMin, t.HideoutsMax) + 1), laid = 0;
        foreach (var (at, along) in t.HideoutSearch == OpenGround ? OpenSites(g, camps) : HideoutSites(g, rng, camps))
        {
            if (laid >= hideouts)
                break;
            if (!camps.Any(c => c.Strip != null && c.Origin.DistanceTo(at) < t.HideoutSpacing)
                && LayHideout(g, at, along, GeneratedKits.Pick(GeneratedKits.Hideouts, t.HideoutKits, rng), camps) is { } camp)
            {
                camps.Add(camp);
                laid++;
            }
        }
        foreach (var camp in camps)
            objects.AddRange(camp.Models);
        return camps;
    }

    /// <summary>Joins each lumber camp and coal town to the farms' lanes by a road planned as theirs are. A camp's track meeting
    /// a lane ends there in a junction, the rest a second spur. One meeting none runs to the nearest lane, else by the rail.
    /// A town's road does too, from its main street, else from past the town with the main street joined or alone. None crosses a
    /// field or water no ford crosses, and the rail only at a level crossing; a hideout keeps its quiet ground. Returns the camps, the farms given way to the new roads and each town's road as a block with no field.</summary>
    internal static (List<Camp> Camps, List<GeneratedFarms.Farm> Farms, List<GeneratedFarms.Farm> Towns) Link(GeneratedWorld.Grid g, List<Camp> camps,
        IReadOnlyList<GeneratedFarms.Farm> farms)
    {
        var rt = g.Profile.Roads;
        float w = 0.5f * rt.Width, reach = g.Profile.Camps.TrackReach;
        var lanes = GeneratedFarms.Roads(farms, w);
        var ctx = new Planning(g, camps, null);
        var made = new List<GeneratedFarms.Plot>();
        List<GeneratedFarms.Plot> Drawn(List<GeneratedRoads.Road> roads, params Vector2[] free)
        {
            bool Free(Vector2 p) => free.Any(f => p.DistanceTo(f) < 0.01f);
            var plots = roads.Select(r => Free(r.Line[0]) || Free(r.Line[^1]) ? r.Rounded(Free(r.Line[0]), Free(r.Line[^1])) : r)
                .SelectMany(r => r.Pieces(w)).Select(GeneratedFarms.Plot.Of).ToList();
            made.AddRange(plots);
            return plots;
        }
        var linked = new List<Camp>();
        var joined = new List<GeneratedRoads.Road>();
        foreach (var camp in camps)
        {
            if (camp.Strip == null && camp.Plots.Count > 1 && camp.Plots[1].Road is { } track && Ways(ctx with { Self = camp }, track.A, track.B, lanes, reach) is { } roads)
            {
                linked.Add(camp with { Plots = camp.Plots.Take(1).Concat(Drawn(roads, track.B)).ToList() });
                joined.AddRange(roads);
            }
            else
            {
                linked.Add(camp);
            }
        }
        // A town's road may join a camp's, now part of the network.
        lanes.AddRange(joined);
        var towns = new List<GeneratedFarms.Farm>();
        foreach (var town in g.CoalTowns.Where(town => town.Footprints.Count > 0))
        {
            float u0 = town.Footprints.Min(f => f.Position.X), u1 = town.Footprints.Max(f => f.End.X), v1 = town.Footprints.Max(f => f.End.Y);
            var starts = new[] { u0, 0.5f * (u0 + u1), u1 }.Select(u => town.Origin + (town.Along * u) + (town.Up * (v1 + TownRoad)))
                .Concat(new[] { u0 - TownRoad, u1 + TownRoad }.Select(u => town.Origin + (town.Along * u) + (town.Up * (0.5f * v1)))).ToList();

            // A road from a street's start runs on into the town as its main street, the street's stations before the way out.
            // A street a house blocks is shortened from its inner end, down to two stations, unless it must run whole.
            (Way, List<GeneratedRoads.Road>)? Into(Way? way, Vector2[]? street, bool whole = false)
            {
                if (way == null)
                    return null;
                if (street == null)
                    return way.Plan(ctx) is { } plain ? (way, plain) : null;
                for (int k = 0; street.Length - k >= (whole ? street.Length : 3); k++)
                {
                    var inner = street.Skip(k).SkipLast(1).ToArray();
                    var all = way with { Points = inner.Concat(way.Points).ToArray(), Headings = way.Headings == null ? null : inner.Select(_ => (Vector2?)null).Concat(way.Headings).ToArray(), Home = town };
                    if (all.Plan(ctx) is { } roads)
                        return (all, roads);
                }
                return null;
            }
            (Way, List<GeneratedRoads.Road>)? Out(Vector2[]? street, List<Vector2> from)
            {
                var best = from.SelectMany(s => Near(s, lanes, reach).Select(n => (From: s, n.At, n.Lane))).OrderBy(c => c.From.DistanceTo(c.At))
                    .FirstOrDefault(c => Free(ctx, c.From, c.At, w, rt.JunctionRadius));
                return Into(best.Lane != null ? new Way(new[] { best.From, best.At }, best.Lane) : null, street) ?? Into(ByRail(ctx, from, lanes, reach), street);
            }

            // The main street out from either end, then a street before the first row. Else a road from the town's edge, the
            // main street laid alone beside it.
            var streets = Streets(town, w, rt.TurnRadius, false).ToList();
            var fronts = Streets(town, w, rt.TurnRadius, true).ToList();
            var found = streets.Select(st => Out(st, new() { st[^1] })).FirstOrDefault(x => x != null)
                ?? fronts.Select(st => Out(st, new() { st[^1] })).FirstOrDefault(x => x != null);
            var plots = new List<GeneratedFarms.Plot>();
            if (found is var (way, roads))
            {
                plots.AddRange(Drawn(roads, way.Points[0]));
            }
            else if (Out(null, starts) is var (edge, out_))
            {
                if (streets.SelectMany(st => Around(st, edge.Points[0])).Select(st => Into(edge, st, whole: true)).FirstOrDefault(x => x != null) is var (round, through))
                {
                    plots.AddRange(Drawn(through, round.Points[0]));
                }
                else
                {
                    plots.AddRange(Drawn(out_, edge.Points[0]));
                    Alone();
                }
            }
            else
            {
                Alone();
            }
            void Alone()
            {
                if (streets.Count > 0 && new Way(streets[0].SkipLast(1).ToArray(), null) { Home = town } is var alone && alone.Plan(ctx) is { } lone)
                    plots.AddRange(Drawn(lone, alone.Points[0], alone.Points[^1]));
            }

            // The main street on to a road from the town's edge. It runs on past its last station, then up over the town's
            // top and along to the road's start.
            IEnumerable<Vector2[]> Around(Vector2[] street, Vector2 start)
            {
                Vector2 Frame(Vector2 p) => new((p - town.Origin).Dot(town.Along), (p - town.Origin).Dot(town.Up));
                Vector2 World(float u, float v) => town.Origin + (town.Along * u) + (town.Up * v);
                var (last, s) = (Frame(street[^2]), Frame(start));
                float sign = MathF.Sign(Frame(street[^1]).X - last.X), top = v1 + TownRoad;
                foreach (float d in new[] { 0f, 15f, 30f, 45f })
                {
                    var over = new[] { World(last.X + (sign * d), last.Y), World(last.X + (sign * d), top), World(s.X, top) };
                    yield return street.SkipLast(1).Concat(over.Skip(d > 0f ? 0 : 1).Where(p => p.DistanceTo(start) > 1f)).Append(start).ToArray();
                }
            }
            if (plots.Count > 0)
                towns.Add(new GeneratedFarms.Farm(town.Origin, town.Along, town.Up, 0f, 0f, 0f, plots, null, town.Up, Array.Empty<GeneratedWorld.PlacedObject>()));
        }
        return (linked, GeneratedFarms.GiveWay(farms, made, rt), towns);
    }

    // A town's streets in world points, each running out either way to the road's start. The main street runs between its
    // first two rows and straight on past its last station by TownRoad and a turn. A front street runs before the first row.
    // Its stations stand at each house of the row, midway between its fronts and the backs below. They keep at most the road
    // and twice StreetKeep before the fronts. It runs in from its start to the first station too narrow for the road and
    // StreetKeep either side.
    private static IEnumerable<Vector2[]> Streets(GeneratedCoalTowns.Town town, float half, float turn, bool front)
    {
        Vector2 World(float u, float v) => town.Origin + (town.Along * u) + (town.Up * v);
        if (!front)
        {
            var main = town.Street;
            if (main.Count >= 2)
            {
                // As far on as the road keeps StreetKeep off every building, the mine's at one end.
                float On(Vector2 end, float sign) => new[] { TownRoad + turn, TownRoad + (0.5f * turn), TownRoad }.FirstOrDefault(d => Enumerable.Range(0, 9)
                    .All(k => town.Distance(World(end.X + (sign * d * k / 8f), end.Y)) >= half + StreetKeep), TownRoad);
                yield return main.Select(s => World(s.X, s.Y)).Append(World(main[^1].X + On(main[^1], 1f), main[^1].Y)).ToArray();
                yield return main.Reverse().Select(s => World(s.X, s.Y)).Append(World(main[0].X - On(main[0], -1f), main[0].Y)).ToArray();
            }
            yield break;
        }
        if (town.Rows.Count == 0 || town.Rows[0].Count == 0)
            yield break;
        float from = town.Footprints.Min(f => f.Position.X) - TownRoad, to = town.Footprints.Max(f => f.End.X) + TownRoad;
        var (low, high) = (town.Footprints.Where(f => !town.Rows.Any(row => row.Contains(f))).ToList(), town.Rows[0]);
        var us = new List<float>();
        foreach (float u in high.Select(f => f.GetCenter().X).Order())
        {
            if (us.Count == 0 || u - us[^1] >= 1f)
                us.Add(u);
        }
        var stations = us.Select((u, i) =>
        {
            float a = i == 0 ? u : us[i - 1], b = i == us.Count - 1 ? u : us[i + 1];
            float hi = high.Where(f => f.End.X > a && f.Position.X < b).Min(f => f.Position.Y);
            float lo = low.Where(f => f.End.X > a && f.Position.X < b).Select(f => f.End.Y).Append(hi - (2f * (half + (2f * StreetKeep)))).Max();
            return (At: new Vector2(u, 0.5f * (lo + hi)), Wide: hi - lo >= 2f * (half + StreetKeep));
        }).ToList();
        foreach (bool up in new[] { true, false })
        {
            var run = (up ? Enumerable.Reverse(stations) : stations).TakeWhile(s => s.Wide).Reverse().Select(s => s.At).ToList();
            if (run.Count >= 2)
                yield return run.Select(s => World(s.X, s.Y)).Append(World(up ? to : from, run[^1].Y)).ToArray();
        }
    }

    // A kit's box in its own frame (x from, x to, z from, z to), its front along +z: every part's reach round its offset.
    private static Rect2 BoxOf((string Model, Vector2 Offset)[] kit) => kit.Select(p => new Rect2(p.Offset, Vector2.Zero).Grow(Reach(p.Model)))
        .Aggregate((a, b) => a.Merge(b));

    private static float Reach(string model) => GeneratedModels.FootingOf(model)!.CampReach;

    // Whether a point lies within `keep` of a town, the rail or a lumber camp.
    private static bool Busy(GeneratedWorld.Grid g, List<Camp> lumber, Vector2 p, float keep) => g.Taken.Places.Any(k => k.IsTown && k.Distance(p) < keep)
        || lumber.Any(c => c.Origin.DistanceTo(p) < keep) || (g.Lines?.Rail?.Within(p.X, p.Y, keep) ?? false);

    // The way the ground falls at a point, zero where it lies level.
    private static Vector2 Fall(GeneratedWorld.Grid g, Vector2 p) => new Vector2(g.HeightAt(p.X - SlopeReach, p.Y) - g.HeightAt(p.X + SlopeReach, p.Y),
        g.HeightAt(p.X, p.Y - SlopeReach) - g.HeightAt(p.X, p.Y + SlopeReach)).Normalized();

    // The points of the map a hideout's strip may centre on, in a seeded order, far from the towns, the rail and the lumber
    // camps. The strip runs along the contour, as a valley's floor does, so the buildings stand uphill, else across or aslant.
    private static IEnumerable<(Vector2 At, Vector2 Along)> OpenSites(GeneratedWorld.Grid g, List<Camp> lumber) =>
        g.SeededSites(0f, HideoutLayer).Where(p => !Busy(g, lumber, p, g.Profile.Camps.HideoutKeep)).SelectMany(p =>
        {
            var along = Fall(g, p) is var f && f != Vector2.Zero ? f.Orthogonal() : Vector2.Right;
            return new[] { 0f, 0.5f, 0.25f, -0.25f }.Select(turn => (p, along.Rotated(turn * MathF.PI)));
        });

    // The floor points a hideout's strip may centre on and the floor's way there, nearest a valley's quiet end first. A quiet
    // end lies well inside the map, where the valley stops below a ridge's nose. Each point is far from the towns, the rail
    // and the lumber camps. A valley that holds none of them comes before one that does.
    private static IEnumerable<(Vector2 At, Vector2 Along)> HideoutSites(GeneratedWorld.Grid g, Random rng, List<Camp> lumber)
    {
        var t = g.Profile.Camps;
        float inner = g.HalfExtent - g.BorderMetres - EdgeKeep;
        bool Inside(Vector3 p) => MathF.Abs(p.X - g.Centre.X) < inner && MathF.Abs(p.Z - g.Centre.Y) < inner;
        var sites = new List<(Vector2, Vector2, float)>();
        foreach (var valley in g.ValleyLines)
        {
            var floor = valley.Floor;
            var ends = new[] { 0, floor.Count - 1 }.Where(e => Inside(floor[e])).ToArray();
            float busy = Enumerable.Range(0, floor.Count / 4).Any(i => Busy(g, lumber, new Vector2(floor[4 * i].X, floor[4 * i].Z), 0.5f * t.HideoutKeep)) ? BusyValley : 0f;
            // Every other floor point: a strip moved 128 m along still overlaps the last try by most of its length.
            for (int k = 4; k + 4 < floor.Count; k += 2)
            {
                var p = new Vector2(floor[k].X, floor[k].Z);
                if (!Inside(floor[k]) || Busy(g, lumber, p, t.HideoutKeep))
                    continue;
                float quiet = ends.Length > 0 ? ends.Min(e => Math.Abs(k - e)) * Q : 8000f;
                sites.Add((p, new Vector2(floor[k + 3].X - floor[k - 3].X, floor[k + 3].Z - floor[k - 3].Z).Normalized(), busy + quiet + (600f * (float)rng.NextDouble())));
            }
        }
        return sites.OrderBy(s => s.Item3).Select(s => (s.Item1, s.Item2));
    }

    // A hideout at a site: the strip along the way given there, or off it to either side. Its buildings stand beside it where
    // the ground rises. Null where none fits; the heights are then as they were.
    private static Camp? LayHideout(GeneratedWorld.Grid g, Vector2 site, Vector2 along, (string Model, Vector2 Offset)[] kit, List<Camp> camps)
    {
        var t = g.Profile.Camps;
        bool open = t.HideoutSearch == OpenGround;
        var normal = new Vector2(-along.Y, along.X);
        float half = 0.5f * t.StripLength, w = 0.5f * t.StripWidth;
        foreach (float off in new[] { 0f, 100f, -100f, 200f, -200f })
        {
            var c = site + (normal * off);
            // The strip's middle and ends refuse most tries, before its whole ground is read.
            if (open && new[] { 0f, -half, half }.Select(u => c + (along * u)).Any(p => !Clear(g, p, camps) || !g.OpenAt(p.X, p.Y, TownKeep)))
                continue;
            float up = g.HeightAt(c.X + (normal.X * 250f), c.Y + (normal.Y * 250f)) >= g.HeightAt(c.X - (normal.X * 250f), c.Y - (normal.Y * 250f)) ? 1f : -1f;
            var b = normal * up;

            // The strip's grade: the ground's own along it, by least squares, held to the profile's.
            float su = 0f, sh = 0f, suu = 0f, suh = 0f;
            int n = 0;
            for (float u = -half; u <= half; u += Step)
            {
                foreach (float v in new[] { -w, 0f, w })
                {
                    var p = c + (along * u) + (b * v);
                    float h = g.HeightAt(p.X, p.Y);
                    (su, sh, suu, suh, n) = (su + u, sh + h, suu + (u * u), suh + (u * h), n + 1);
                }
            }
            float grade = Math.Clamp(((n * suh) - (su * sh)) / ((n * suu) - (su * su)), -t.StripGrade, t.StripGrade);

            // The buildings face the strip from beside it, their front edge StripGap off its edge.
            var box = BoxOf(kit);
            var front = -b;
            var origin = c + (b * (w + StripGap + box.End.Y));
            var zone = new Zone(c, along, b, new[]
            {
                (new Rect2(-half, -w, 2f * half, 2f * w), MeshReach),
                (Local(c, along, b, origin, front, box), YardGrow),
            }, (sh / n) - (grade * su / n), grade);
            // A take-off climbs to 30 m about 240 m past the end, so the forest and the farms keep off the departure's run.
            float clear = Math.Max(t.StripOverrun, t.DepartureMetres);
            // No farm or track within hideout_remote of the strip or the grove round the buildings, so the place reads as hidden.
            var grove = Local(c, along, b, origin, front, box).Grow(GroveKeep);
            float far = t.HideoutRemote;
            var quiet = Rect(c, along, b, Math.Min(-half - Math.Max(far, clear), grove.Position.X - far), Math.Max(half + Math.Max(far, clear), grove.End.X + far),
                Math.Min(-w - far, grove.Position.Y - far), Math.Max(w + far, grove.End.Y + far), GeneratedFarms.Crop.Lane);
            // The site point keeps hideout_keep from the towns and lumber camps; the buildings, off the strip, must too. A place
            // that is no town keeps out of the quiet ground, as a farm does.
            if (camps.SelectMany(k => k.Plots.Skip(1)).Any(track => Crosses(track, quiet)) || g.Taken.Places.Any(k => k.IsTown ? k.Distance(origin) < t.HideoutKeep
                    : GeneratedFarms.Overlap(quiet, Rect(Vector2.Zero, Vector2.Right, Vector2.Down, k.Bounds.Position.X, k.Bounds.End.X, k.Bounds.Position.Y, k.Bounds.End.Y, GeneratedFarms.Crop.Lane)))
                || camps.Any(k => (k.Strip == null && k.Origin.DistanceTo(origin) < t.HideoutKeep) || GeneratedFarms.Overlap(quiet, k.Plots[0]))
                || (open && g.Objects.Any(o => quiet.Holds(o.Position.X, o.Position.Z))))
                continue;
            if (!Fits(g, zone, t.StripCut, camps, open) || !Fits(g, new Zone(c, along, b, new[] { (new Rect2(-half - t.StripOverrun, -w, 2f * (half + t.StripOverrun), 2f * w), 0f) }, 0f, 0f), float.MaxValue, camps, open))
                continue;
            var heights = g.SaveHeights();
            Level(g, zone);
            if (!Approaches(g, zone, half, w, clear))
            {
                g.RestoreHeights(heights);
                continue;
            }
            // Planes stand in front of the shelter, on the levelled ground between it and the strip.
            var shelter = kit.First(p => p.Model == Shelter).Offset;
            var park = origin + (Side(front) * shelter.X) + (front * (shelter.Y + Reach(Shelter)));
            var strip = new Strip(Point(g, c - (along * half)), Point(g, c + (along * half)), t.StripWidth, Point(g, park));
            var plots = new List<GeneratedFarms.Plot> { Rect(c, along, b, -half, half, -w, w, GeneratedFarms.Crop.Dirt) };
            var keeps = new List<GeneratedFarms.Plot> { Rect(c, along, b, -half - clear, half + clear, -w - KeepMargin, w + KeepMargin, GeneratedFarms.Crop.Lane) };
            return new Camp(Hideout, origin, front, Models(g, kit, origin, front), plots, keeps, strip, t.HideoutClear, clear) { Quiet = quiet };
        }
        return null;
    }

    // The points of the map a lumber camp may stand on, a track's reach from the other camps, in a seeded order. Those in that
    // reach of the rail come first, facing it, and must have a track to it. The rest face downhill, as below a cut-over.
    private static IEnumerable<(Vector2 At, Vector2 Front, bool Tracked)> OpenSpots(GeneratedWorld.Grid g, List<Camp> camps)
    {
        float reach = g.Profile.Camps.TrackReach;
        return g.SeededSites(0f, CampLayer).Where(p => camps.All(c => c.Origin.DistanceTo(p) >= reach))
            .Select(p => (At: p, Rail: g.Lines?.Rail?.Nearest(p.X, p.Y, reach)?.Point.At)).OrderBy(s => s.Rail == null).Select(s =>
            {
                var front = s.Rail is { } rail ? (rail - s.At).Normalized() : Fall(g, s.At);
                return (s.At, front != Vector2.Zero ? front : Vector2.Down, s.Rail != null);
            });
    }

    // Every spot of a lattice round a cut-over lower than its middle, nearest its edge first, facing away from it. Each must
    // have a track, to a valley floor or the rail.
    private static IEnumerable<(Vector2 At, Vector2 Front, bool Tracked)> SpotsBelow(GeneratedWorld.Grid g, ForestCover.CutOver cut)
    {
        var t = g.Profile.Camps;
        var c = cut.Centre;
        float top = g.HeightAt(c.X, c.Y), reach = Math.Max(cut.Radii.X, cut.Radii.Y) + FootWalk;
        // The cut's own middle stays forest-cleared ground.
        // A spot with no valley floor or rail in a track's reach is passed over before its ground is read.
        var floors = g.ValleyLines.SelectMany(v => v.Floor).Select(f => new Vector2(f.X, f.Z)).Where(f => f.DistanceTo(c) < reach + t.TrackReach).ToList();
        var spots = new List<(Vector2 At, float Order)>();
        for (float z = -reach; z <= reach; z += SpotStep)
        {
            for (float x = -reach; x <= reach; x += SpotStep)
            {
                var o = c + new Vector2(x, z);
                float d = o.DistanceTo(c);
                if (d > reach || d < 0.5f * Math.Min(cut.Radii.X, cut.Radii.Y) || g.HeightAt(o.X, o.Y) >= top
                    || (!floors.Any(f => f.DistanceTo(o) < t.TrackReach) && !(g.Lines?.Rail?.Within(o.X, o.Y, t.TrackReach) ?? false)))
                    continue;
                spots.Add((o, d));
            }
        }
        return spots.OrderBy(s => s.Order).Select(s => (s.At, (s.At - c).Normalized(), true));
    }

    // A lumber camp on the first spot below a cut-over, or on open ground where there is none. Its yard levels within the
    // profile's cut and grade, and its track, where it must have one, gets through. Its log side faces the cut.
    private static Camp? LayCamp(GeneratedWorld.Grid g, ForestCover.CutOver? cut, (string Model, Vector2 Offset)[] kit, List<Camp> camps)
    {
        var t = g.Profile.Camps;
        var box = BoxOf(kit);
        foreach (var (o, down, tracked) in cut is { } below ? SpotsBelow(g, below) : OpenSpots(g, camps))
        {
            var x = Side(down);
            // The yard's plane: the ground's own fall down it, by least squares, held to the profile's grade.
            float su = 0f, sh = 0f, suu = 0f, suh = 0f;
            int n = 0;
            for (float bz = box.Position.Y; bz <= box.End.Y; bz += Step)
            {
                for (float bx = box.Position.X; bx <= box.End.X; bx += Step)
                {
                    var p = o + (x * bx) + (down * bz);
                    float h = g.HeightAt(p.X, p.Y);
                    (su, sh, suu, suh, n) = (su + bz, sh + h, suu + (bz * bz), suh + (bz * h), n + 1);
                }
            }
            float grade = Math.Clamp(((n * suh) - (su * sh)) / ((n * suu) - (su * su)), -t.CampGrade, t.CampGrade);
            // The zone's frame runs out of the camp's front, so its plane tilts along that way.
            var zone = new Zone(o, down, x, new[] { (new Rect2(box.Position.Y, box.Position.X, box.Size.Y, box.Size.X), YardGrow) }, (sh / n) - (grade * su / n), grade);
            if (!Fits(g, zone, t.CampCut, camps, cut == null))
                continue;
            var plots = new List<GeneratedFarms.Plot> { Rect(o, x, down, box.Position.X, box.End.X, box.Position.Y, box.End.Y, GeneratedFarms.Crop.Dirt) };
            var keeps = new List<GeneratedFarms.Plot> { Rect(o, x, down, box.Position.X - KeepMargin, box.End.X + KeepMargin, box.Position.Y - KeepMargin, box.End.Y + KeepMargin, GeneratedFarms.Crop.Lane) };
            // A spot no track reaches is passed over. The track reads no heights, so the ground levels once it is found.
            // A camp also stands off a place's whole ground, not only its buildings, so it never reads as part of a town.
            var bare = new Camp(Lumber, o, down, Models(g, kit, o, down), plots, keeps, null, t.CampClear, 0f);
            if (g.Taken.Places.Any(k => k.Bounds.Intersects(bare.Bounds)))
                continue;
            var track = Track(g, bare, box.End.Y, camps);
            if (track == null && tracked)
                continue;
            Level(g, zone);
            return new Camp(Lumber, o, down, Models(g, kit, o, down), track != null ? plots.Append(track).ToList() : plots, keeps, null, t.CampClear, 0f) { Cut = cut };
        }
        return null;
    }

    // A straight dirt track over open ground from a lumber camp's front edge, `edge` metres from its middle. It ends at the
    // rail or a valley floor, where the farms' lane runs. It is laid before the farms, whose fields keep off it. No water,
    // bed, rock, pad, place, other camp or hideout's quiet ground lies on its way.
    private static GeneratedFarms.Plot? Track(GeneratedWorld.Grid g, Camp camp, float edge, List<Camp> camps)
    {
        var t = g.Profile.Camps;
        float half = 0.5f * g.Profile.Roads.Width;
        var start = camp.Origin + (camp.Front * (edge - half));
        var ends = new List<Vector2>();
        foreach (var floor in g.ValleyLines.Select(v => v.Floor))
        {
            for (int k = 1; k + 1 < floor.Count; k++)
            {
                var p = new Vector2(floor[k].X, floor[k].Z);
                if (p.DistanceTo(start) > t.TrackReach + 100f)
                    continue;
                // On the floor line and either side of it, since a river often runs on the line itself.
                var n = new Vector2(floor[k - 1].Z - floor[k + 1].Z, floor[k + 1].X - floor[k - 1].X).Normalized();
                foreach (float v in new[] { 0f, 32f, -32f, 64f, -64f })
                    ends.Add(p + (n * v));
            }
        }
        if (g.Lines?.Rail is { } rail && rail.Nearest(start.X, start.Y, t.TrackReach) is { } near && near.Distance > 1f)
            ends.Add(near.Point.At + ((start - near.Point.At).Normalized() * (rail.HalfWidth + GeneratedRail.Shoulder + 3f)));
        var nearest = ends.Where(e => e.DistanceTo(start) is > 8f && e.DistanceTo(start) <= t.TrackReach).OrderBy(e => e.DistanceTo(start)).Take(80).ToList();

        foreach (var end in nearest)
        {
            // A coarse pass on the middle line first: most ways fail on it, and only a passing one pays for the full width.
            if (Open(g, camp, start, end, camps, 16f, 0f) && Open(g, camp, start, end, camps, 4f, half))
                return GeneratedFarms.Segment(start, end, half);
        }
        return null;
    }

    // Whether a track runs over open ground from a to b, read every `step` metres on its middle and `half` either side.
    private static bool Open(GeneratedWorld.Grid g, Camp camp, Vector2 a, Vector2 b, List<Camp> camps, float step, float half)
    {
        float length = a.DistanceTo(b);
        var across = (b - a).Orthogonal() / length * half;
        for (float d = 0f; d <= length; d += step)
        {
            foreach (var p in half > 0f ? new[] { a.Lerp(b, d / length), a.Lerp(b, d / length) + across, a.Lerp(b, d / length) - across } : new[] { a.Lerp(b, d / length) })
            {
                if (camp.Plots[0].Holds(p.X, p.Y))
                    continue;
                if (((g.WaterAt(p.X, p.Y) || (g.Lines?.OnBed(p.X, p.Y) ?? false)) && !Ford(g, p)) || g.RockAt(p.X, p.Y) || (g.Face?.RockAt(p.X, p.Y) ?? false) || g.PadAt(p.X, p.Y)
                    || camps.Any(c => c != camp && (c.Reach.HasPoint(p) || (c.Quiet?.Holds(p.X, p.Y) ?? false)))
                    || g.Taken.Near(p, KeepMargin) || g.Taken.Survey.Holds(p, 0f))
                    return false;
            }
        }
        return true;
    }

    // A camp track's roads from s by way of e. Where the way meets a lane, a junction there and the rest a second spur on to e.
    // Else the way runs on from e to the nearest lane point it is open to. Null where neither holds.
    private static List<GeneratedRoads.Road>? Ways(Planning ctx, Vector2 s, Vector2 e, List<GeneratedRoads.Road> lanes, float reach)
    {
        var rt = ctx.G.Profile.Roads;
        float w = 0.5f * rt.Width;
        (float T, Vector2 At, GeneratedRoads.Road Lane)? hit = null;
        // The way is read a road's width past e, so a lane ending just short of the track still meets it.
        var on = e + ((e - s).Normalized() * rt.Width);
        foreach (var lane in lanes)
        {
            for (int i = 0; i + 1 < lane.Line.Length; i++)
            {
                var (p, r, q) = (s, on - s, lane.Line[i]);
                var d = lane.Line[i + 1] - q;
                float den = r.Cross(d);
                if (MathF.Abs(den) < 1e-6f)
                    continue;
                float t = (q - p).Cross(d) / den, u = (q - p).Cross(r) / den;
                if (t is >= 0f and <= 1f && u is >= 0f and <= 1f && (hit == null || t < hit.Value.T))
                    hit = (t, p + (r * t), lane);
            }
        }
        // The stretch read past e must be open ground before the way takes the hit there.
        if (hit is { } x && x.At.DistanceTo(s) - e.DistanceTo(s) >= 1f && !Free(ctx, e, x.At, w, 0f))
            hit = null;
        var net = new GeneratedRoads.Network();
        if (hit is { } h)
        {
            net.Link(net.Add(s), net.Add(h.At));
            if (h.At.DistanceTo(e) > (2f * w) + rt.JunctionRadius)
                net.Link(net.Add(h.At), net.Add(e));
            return GeneratedRoads.Plan(net, rt, new[] { h.Lane });
        }
        foreach (var (at, lane) in Near(e, lanes, reach))
        {
            if (!Free(ctx, e, at, w, rt.JunctionRadius))
                continue;
            int a = net.Add(s), b = net.Add(e);
            net.Link(a, b);
            net.Link(b, net.Add(at));
            return GeneratedRoads.Plan(net, rt, new[] { lane });
        }
        return ByRail(ctx, new[] { e }, lanes, reach) is { } way
            ? (way with { Points = way.Points.Prepend(s).ToArray(), Headings = way.Headings?.Prepend(null).ToArray() }).Plan(ctx) : null;
    }

    // The shortest road from one of the starts to a lane by the rail, or null. It runs on nodes RailSide either side of the
    // rail's middle, one each pole spacing along it, between the poles. Each leg between nodes is open (Free). It crosses
    // the rail square where Flat allows, off a siding, a bridge, a viaduct or a tunnel. Its last leg meets a lane as Near.
    private static Way? ByRail(Planning ctx, IReadOnlyList<Vector2> starts, List<GeneratedRoads.Road> lanes, float reach)
    {
        var g = ctx.G;
        if (g.Lines?.Rail is not { } rail)
            return null;
        var rt = g.Profile.Roads;
        float w = 0.5f * rt.Width;
        // Each run of nodes along the rail within reach of a start: their places on either side, and where the rail may be crossed.
        var at = new List<(Vector2 Left, Vector2 Right, bool Cross, int Run)>();
        int run = 0;
        for (float along = 0f; along < rail.Line.Points[^1].Along; along += GeneratedTrack.PoleSpacing)
        {
            var on = GeneratedLines.At(rail.Line, along);
            // No node beside a viaduct or tunnel, whose ground the legs, with no slope test, would climb over.
            if (!starts.Any(s => s.DistanceTo(on.At) < reach) || rail.Unbuilt(along))
            {
                run += at.Count > 0 && at[^1].Run == run ? 1 : 0;
                continue;
            }
            var n = new Vector2(-on.Direction.Y, on.Direction.X) * RailSide;
            bool cross = Enumerable.Range(-6, 13).All(d => !rail.Unbuilt(along + (d * RailSide / 6f)))
                && !rail.Sidings.Any(k => along > k.From - RailSide && along < k.To + RailSide)
                && !rail.Bridges.Any(k => along > k.From - RailSide && along < k.To + RailSide) && Flat(ctx, on.At + n, on.At - n, w, on.Water);
            at.Add((on.At + n, on.At - n, cross, run));
        }
        // Node 2k is the left of at[k], 2k + 1 the right; the starts follow, then the goal.
        int count = (2 * at.Count) + starts.Count, goal = count;
        Vector2 Place(int i) => i < 2 * at.Count ? (i % 2 == 0 ? at[i / 2].Left : at[i / 2].Right) : starts[i - (2 * at.Count)];
        var cost = Enumerable.Repeat(float.MaxValue, count + 1).ToArray();
        var prev = Enumerable.Repeat(-1, count + 1).ToArray();
        var ends = new (Vector2 At, GeneratedRoads.Road Lane)?[count];
        var queue = new PriorityQueue<int, float>();
        for (int i = 2 * at.Count; i < count; i++)
        {
            cost[i] = 0f;
            queue.Enqueue(i, 0f);
        }
        void Relax(int from, int to, float metres)
        {
            if (cost[from] + metres < cost[to])
            {
                (cost[to], prev[to]) = (cost[from] + metres, from);
                queue.Enqueue(to, cost[to]);
            }
        }
        while (queue.TryDequeue(out int i, out float c))
        {
            if (c > cost[i])
                continue;
            if (i == goal)
                break;
            var p = Place(i);
            if (i >= 2 * at.Count)
            {
                foreach (int j in Enumerable.Range(0, 2 * at.Count).Where(j => p.DistanceTo(Place(j)) < StartLeg && (p - Place(j)).Dot(Place(j) - Place(j ^ 1)) > 0f).OrderBy(j => p.DistanceTo(Place(j)))
                    .Take(3 * StartLegs).Where(j => Free(ctx, p, Place(j), w, 0f)).Take(StartLegs))
                    Relax(i, j, p.DistanceTo(Place(j)));
                continue;
            }
            int k = i / 2;
            if (at[k].Cross)
                Relax(i, i ^ 1, 2f * RailSide);
            foreach (int j in new[] { i - 2, i + 2 }.Where(j => j >= 0 && j < 2 * at.Count && at[j / 2].Run == at[k].Run))
            {
                if (Free(ctx, p, Place(j), w, 0f))
                    Relax(i, j, GeneratedTrack.PoleSpacing);
            }
            // A leg shorter than a turn plus a mouth leaves the road no room to turn and meet the lane in a T.
            if (Near(p, lanes, LaneLeg).FirstOrDefault(e => e.At.DistanceTo(p) >= rt.TurnRadius + rt.JunctionRadius
                && Free(ctx, p, e.At, w, rt.JunctionRadius)) is { Lane: not null } end)
            {
                ends[i] = end;
                Relax(i, goal, p.DistanceTo(end.At));
            }
        }
        if (prev[goal] < 0)
            return null;
        var path = new List<int>();
        for (int i = prev[goal]; i >= 0; i = prev[i])
            path.Insert(0, i);
        // A crossing's two nodes hold the way over the rail, so the road runs square over it.
        var heading = new Vector2?[path.Count + 1];
        for (int m = 0; m + 1 < path.Count; m++)
        {
            if (path[m] < 2 * at.Count && path[m + 1] == (path[m] ^ 1))
                heading[m] = heading[m + 1] = Place(path[m + 1]) - Place(path[m]);
        }
        return new Way(path.Select(Place).Append(ends[prev[goal]]!.Value.At).ToArray(), ends[prev[goal]]!.Value.Lane) { Headings = heading };
    }

    // Whether a crossing from a to b is open. It lies on the formation's level within LevelHold and on open ground (Open),
    // off water and every line's bed, a ford's too.
    private static bool Flat(Planning ctx, Vector2 a, Vector2 b, float half, float formation)
    {
        var g = ctx.G;
        return Walk(a, b, 4f, 0f, (_, _) => half, p => !(MathF.Abs(g.HeightAt(p.X, p.Y) - formation) > LevelHold || g.WaterAt(p.X, p.Y) || g.Lines!.OnLineBed(p.X, p.Y) || !Open(ctx, p)));
    }

    // Whether each point read from a to b passes `open`. It reads every `step` metres to `slack` past b, on the middle
    // line and half(d, t) either side. Here d is the metres along, t the share of the way, at most 1.
    private static bool Walk(Vector2 a, Vector2 b, float step, float slack, Func<float, float, float> half, Func<Vector2, bool> open)
    {
        float len = a.DistanceTo(b);
        var n = (b - a).Orthogonal() / len;
        for (float d = 0f; d <= len + slack; d += step)
        {
            float t = MathF.Min(d / len, 1f);
            var (c, side) = (a.Lerp(b, t), n * half(d, t));
            if (!open(c) || !open(c + side) || !open(c - side))
                return false;
        }
        return true;
    }

    // The lane points nearest a place within reach, one per stretch of 24 m, none within 10 m of a lane's end, nearest first.
    // Each is met at 45 degrees or more, so no road runs on beside the lane it joins.
    private static List<(Vector2 At, GeneratedRoads.Road Lane)> Near(Vector2 from, List<GeneratedRoads.Road> lanes, float reach)
    {
        var all = new List<(Vector2 At, GeneratedRoads.Road Lane)>();
        foreach (var lane in lanes)
        {
            for (int i = 0; i + 1 < lane.Line.Length; i++)
            {
                var (a, b) = (lane.Line[i], lane.Line[i + 1]);
                var p = a + ((b - a) * Math.Clamp((from - a).Dot(b - a) / Math.Max((b - a).LengthSquared(), 1e-6f), 0f, 1f));
                if (p.DistanceTo(from) <= reach && p.DistanceTo(lane.Line[0]) > 10f && p.DistanceTo(lane.Line[^1]) > 10f
                    && MathF.Abs((p - from).Normalized().Dot((b - a).Normalized())) < 0.7f)
                    all.Add((p, lane));
            }
        }
        var near = new List<(Vector2 At, GeneratedRoads.Road Lane)>();
        foreach (var c in all.OrderBy(c => c.At.DistanceTo(from)))
        {
            if (near.Count >= 40)
                break;
            if (near.TrueForAll(n => n.At.DistanceTo(c.At) >= 24f))
                near.Add(c);
        }
        return near;
    }

    // Whether a road's way from a to b is open ground (Open) off the rail's bed and shoulder. It is read on the middle and
    // edges, its mouth at b as wide as its flare.
    private static bool Free(Planning ctx, Vector2 a, Vector2 b, float half, float flare)
    {
        float len = a.DistanceTo(b);
        var (g, self) = (ctx.G, ctx.Self);
        return len >= 1f && Walk(a, b, 4f, 0f, (d, _) => len - d < half + flare ? half + flare : half,
            p => (self != null && self.Plots[0].Holds(p.X, p.Y)) || !((g.Lines?.Rail is { } rail && OnRail(rail, p)) || !Open(ctx, p)));
    }

    // Whether a point is open ground for a road, the rail aside. It lies in the map's inner square, off rock, pads, plots
    // other than lanes, the other camps' ground and the places taken. A home town keeps only StreetKeep. Water and a line's bed are
    // open only at a ford. A camp's own yard is open.
    private static bool Open(Planning ctx, Vector2 p, GeneratedCoalTowns.Town? home = null)
    {
        var (g, camps, self) = ctx;
        if (self != null && self.Plots[0].Holds(p.X, p.Y))
            return true;
        float inner = g.HalfExtent - g.BorderMetres - Q;
        var (qx, qz) = GeneratedMap.QuadOf(g, p.X, p.Y);
        return !(MathF.Abs(p.X - g.Centre.X) > inner || MathF.Abs(p.Y - g.Centre.Y) > inner
            || ((g.WaterAt(p.X, p.Y) || (g.Lines?.OnLineBed(p.X, p.Y) ?? false)) && !Ford(g, p))
            || g.RockAt(p.X, p.Y) || (g.Face?.RockAt(p.X, p.Y) ?? false) || g.PadAt(p.X, p.Y)
            || camps.Any(k => k != self && (k.Reach.HasPoint(p) || (k.Quiet?.Holds(p.X, p.Y) ?? false)))
            || g.Taken.Near(p, KeepMargin, home) || (home != null && home.Bounds.HasPoint(p) && home.Distance(p) < StreetKeep)
            || g.Taken.Survey.Holds(p, 0f) || (g.PlotsOn(qx, qz)?.Any(o => o.Crop != GeneratedFarms.Crop.Lane && o.Holds(p.X, p.Y)) ?? false));
    }

    // Whether a point lies on the rail's bed or within its shoulder of the middle.
    private static bool OnRail(GeneratedRail rail, Vector2 p) => rail.OnBed(p.X, p.Y) || rail.Within(p.X, p.Y, rail.HalfWidth + GeneratedRail.Shoulder);

    // Whether a track's middle line runs through a box, read every 8 m.
    private static bool Crosses(GeneratedFarms.Plot track, GeneratedFarms.Plot box)
    {
        var (a, b) = ((track.Corners[0] + track.Corners[3]) / 2f, (track.Corners[1] + track.Corners[2]) / 2f);
        for (float d = 0f; d <= a.DistanceTo(b); d += 8f)
        {
            var p = a.Lerp(b, d / a.DistanceTo(b));
            if (box.Holds(p.X, p.Y))
                return true;
        }
        return false;
    }

    // Whether a track may ford a line's water at a point: a narrow stream's, not a lake or the rail's bed.
    private static bool Ford(GeneratedWorld.Grid g, Vector2 p) => g.Lines is { } lines && lines.LakeAt(p.X, p.Y) == null && !(lines.Rail?.OnBed(p.X, p.Y) ?? false)
        && lines.NearestBank(p.X, p.Y) is { } n && n.Distance <= FordWidth && n.Point.Width <= FordWidth;

    // Whether a strip's approach is open at both ends. No ground stands over a line rising at the approach slope from the
    // strip's end. It is read on the middle and both edges, through the overrun and beyond. Open ground is read closer,
    // since a lone butte's wall rises metres between two samples.
    private static bool Approaches(GeneratedWorld.Grid g, Zone zone, float half, float w, float overrun)
    {
        var t = g.Profile.Camps;
        float step = t.HideoutSearch == OpenGround ? 4f : Step;
        foreach (float e in new[] { -1f, 1f })
        {
            float top = zone.Plane(e * half);
            for (float s = 0f; s <= overrun + t.ApproachMetres; s += step)
            {
                foreach (float v in new[] { -w, 0f, w })
                {
                    var p = zone.O + (zone.A * (e * (half + s))) + (zone.B * v);
                    if (g.HeightAt(p.X, p.Y) > top + (s * t.ApproachSlope) + 0.05f)
                        return false;
                }
            }
        }
        return true;
    }

    // Whether a zone's ground may be levelled: each sample it moves clear, and each flat one within `cut` of the plane.
    // With `open` each is also ground Grid.OpenAt gives.
    private static bool Fits(GeneratedWorld.Grid g, Zone zone, float cut, List<Camp> camps, bool open)
    {
        var w = zone.World(Ease);
        var (flat, eased) = (new List<Vector2>(), new List<Vector2>());
        for (float z = w.Position.Y; z <= w.End.Y; z += Step)
        {
            for (float x = w.Position.X; x <= w.End.X; x += Step)
            {
                var p = new Vector2(x, z);
                float d = zone.Past(p);
                if (d >= Ease)
                    continue;
                if (d <= 0f && MathF.Abs(g.HeightAt(x, z) - zone.Plane(zone.U(p))) > cut)
                    return false;
                // The eased band only blends toward the plane, so a 32 m lattice with LineKeep's margin clears it.
                if (d <= 0f)
                    flat.Add(p);
                else if (((int)MathF.Round((x - w.Position.X) / Step) & 1) == 0 && ((int)MathF.Round((z - w.Position.Y) / Step) & 1) == 0)
                    eased.Add(p);
            }
        }

        // The cut test is cheap and refuses most tries, so the clearance runs only on a zone that passes it. The flat part
        // goes first, where a river refuses it soonest. A survey track is narrower than Step, so the boxes are asked whole.
        return flat.TrueForAll(Free) && eased.TrueForAll(Free) && !zone.Boxes.Select(k => k.Box.Grow(k.Grow))
            .Any(b => g.Taken.Survey.Overlaps(Rect(zone.O, zone.A, zone.B, b.Position.X, b.End.X, b.Position.Y, b.End.Y, GeneratedFarms.Crop.Dirt)));

        bool Free(Vector2 p) => Clear(g, p, camps) && (!open || g.OpenAt(p.X, p.Y, TownKeep));
    }

    // Each height sample in the zone set to its plane, eased back to the ground over Ease metres past the flat part.
    private static void Level(GeneratedWorld.Grid g, Zone zone) => g.Reshape(zone.World(Ease), (x, z, h) =>
    {
        var p = new Vector2(x, z);
        float d = zone.Past(p);
        return d >= Ease ? h : h + ((zone.Plane(zone.U(p)) - h) * (1f - Mathf.SmoothStep(0f, Ease, d)));
    });

    // Whether a world point may be levelled: in the map's inner square, off water, rock, pads and pins. It also keeps off a
    // line's carve, the rail's earthwork, the places taken and the camps laid so far. Rock is the quads' role, which stays.
    private static bool Clear(GeneratedWorld.Grid g, Vector2 p, List<Camp> camps)
    {
        float inner = g.HalfExtent - g.BorderMetres - Q;
        if (MathF.Abs(p.X - g.Centre.X) > inner || MathF.Abs(p.Y - g.Centre.Y) > inner || g.WaterAt(p.X, p.Y) || g.RockAt(p.X, p.Y)
            || (g.Face?.RockAt(p.X, p.Y) ?? false) || g.Pads.Any(pad => new Vector2(pad.Position.X - p.X, pad.Position.Z - p.Y).Length() < (1.15f * pad.Radius) + 40f)
            || g.Pinned.Any(b => b.Grow(60f).HasPoint(p)))
            return false;
        if (g.Taken.Near(p, TownKeep) || g.Taken.Survey.Holds(p, 0f) || camps.Any(c => c.Reach.HasPoint(p)))
            return false;

        // Ground raised under an earlier strip's approach would stand in its glide path.
        float approach = g.Profile.Camps.ApproachMetres;
        if (camps.Any(c => c.Strip is { } s && s.Outside(p, c.Overrun + approach) < Ease))
            return false;
        // Near with no margin reads the lines' index; with one it scans every line, a thousand times slower.
        return g.Lines is not { } lines || !(lines.Near(p.X, p.Y, 0f) || lines.BedOrWithin(p.X, p.Y, LineKeep) || (lines.Rail?.Near(p.X, p.Y, LineKeep) ?? false));
    }

    // A kit's models at their offsets in the frame at origin facing front, each on the levelled ground.
    private static List<GeneratedWorld.PlacedObject> Models(GeneratedWorld.Grid g, (string Model, Vector2 Offset)[] kit, Vector2 origin, Vector2 front)
    {
        var x = Side(front);
        float heading = Mathf.RadToDeg(MathF.Atan2(-front.X, front.Y));
        return kit.Select(p =>
        {
            var at = origin + (x * p.Offset.X) + (front * p.Offset.Y);
            return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(at.X, g.HeightAt(at.X, at.Y), at.Y), heading, Reach(p.Model));
        }).ToList();
    }

    // A frame's +x for a front along +z, as a farmstead's.
    private static Vector2 Side(Vector2 front) => new(front.Y, -front.X);

    // A world point on the ground.
    private static Vector3 Point(GeneratedWorld.Grid g, Vector2 p) => new(p.X, g.HeightAt(p.X, p.Y), p.Y);

    // A rectangle's plot in a frame (u along a, v along b from o), its rows along a.
    private static GeneratedFarms.Plot Rect(Vector2 o, Vector2 a, Vector2 b, float u0, float u1, float v0, float v1, GeneratedFarms.Crop crop) =>
        GeneratedFarms.Plot.Of(new[] { o + (a * u0) + (b * v0), o + (a * u1) + (b * v0), o + (a * u1) + (b * v1), o + (a * u0) + (b * v1) }, crop, Colors.White, a);

    // A group's box, in the frame at origin facing front, as a box in the frame (o, a, b), whose axes it shares.
    private static Rect2 Local(Vector2 o, Vector2 a, Vector2 b, Vector2 origin, Vector2 front, Rect2 box)
    {
        var x = Side(front);
        var corners = new[] { box.Position, box.End, new Vector2(box.Position.X, box.End.Y), new Vector2(box.End.X, box.Position.Y) }
            .Select(q => origin + (x * q.X) + (front * q.Y) - o).Select(q => new Vector2(q.Dot(a), q.Dot(b))).ToList();
        return corners.Skip(1).Aggregate(new Rect2(corners[0], Vector2.Zero), (r, q) => r.Expand(q));
    }

    // Metres a frame point lies outside a box, negative inside.
    private static float Outside(Rect2 r, float u, float v)
    {
        float du = Math.Max(r.Position.X - u, u - r.End.X), dv = Math.Max(r.Position.Y - v, v - r.End.Y);
        return du <= 0f && dv <= 0f ? Math.Max(du, dv) : MathF.Sqrt((Math.Max(du, 0f) * Math.Max(du, 0f)) + (Math.Max(dv, 0f) * Math.Max(dv, 0f)));
    }

    /// <summary>A landing strip: its two ends on the levelled ground, <see cref="A"/> to <see cref="B"/>, and its width. Its ground
    /// is a plane, level across and at most the profile's grade along. Planes stand at <see cref="Parking"/> before a take-off,
    /// in front of the shelter.</summary>
    public readonly record struct Strip(Vector3 A, Vector3 B, float Width, Vector3 Parking)
    {
        /// <summary>Metres from end to end.</summary>
        public float Length => new Vector2(B.X - A.X, B.Z - A.Z).Length();

        /// <summary>The way from <see cref="A"/> to <see cref="B"/>, degrees from world x toward z.</summary>
        public float Heading => Mathf.RadToDeg(MathF.Atan2(B.Z - A.Z, B.X - A.X));

        /// <summary>The unit (x, z) from <see cref="A"/> to <see cref="B"/>.</summary>
        public Vector2 Along => new Vector2(B.X - A.X, B.Z - A.Z).Normalized();

        /// <summary>The middle, on the ground.</summary>
        public Vector3 Middle => (A + B) * 0.5f;

        /// <summary>The strip's plane at a world point: its ends' heights along it, level across.</summary>
        public float PlaneAt(Vector2 p) => Mathf.Lerp(A.Y, B.Y, (p - new Vector2(A.X, A.Z)).Dot(Along) / Length);

        /// <summary>Metres a world point lies outside the strip lengthened by <paramref name="overrun"/> at each end, negative inside.</summary>
        public float Outside(Vector2 p, float overrun)
        {
            var q = p - new Vector2(Middle.X, Middle.Z);
            return Math.Max(MathF.Abs(q.Dot(Along)) - (0.5f * Length) - overrun, MathF.Abs(q.Cross(Along)) - (0.5f * Width));
        }
    }

    // A levelled zone: boxes in a frame (u along A, v along B from O), each flat Grow metres past it. The plane is H0 + Grade u.
    private readonly record struct Zone(Vector2 O, Vector2 A, Vector2 B, (Rect2 Box, float Grow)[] Boxes, float H0, float Grade)
    {
        public float Plane(float u) => H0 + (Grade * u);

        public float U(Vector2 p) => (p - O).Dot(A);

        // Metres past the flat part, 0 or less inside it.
        public float Past(Vector2 p)
        {
            float u = (p - O).Dot(A), v = (p - O).Dot(B), d = float.MaxValue;
            foreach (var (box, grow) in Boxes)
                d = Math.Min(d, Outside(box, u, v) - grow);
            return d;
        }

        // The world box holding the flat part and `reach` metres past it.
        public Rect2 World(float reach)
        {
            var o = O;
            var (a, b) = (A, B);
            var corners = Boxes.SelectMany(k =>
            {
                var r = k.Box.Grow(k.Grow + reach);
                return new[] { r.Position, r.End, new Vector2(r.Position.X, r.End.Y), new Vector2(r.End.X, r.Position.Y) };
            }).Select(q => o + (a * q.X) + (b * q.Y)).ToList();
            return corners.Skip(1).Aggregate(new Rect2(corners[0], Vector2.Zero), (r, q) => r.Expand(q));
        }
    }

    /// <summary>One camp: its kind, its group's middle and the way it faces, and its models. Then the plots that draw its dirt
    /// (yard, strip, track) and those the farms keep off. A hideout has its <see cref="Strip"/>, with <see cref="Overrun"/>
    /// metres cleared past each end; the forest keeps <see cref="Clear"/> metres off every building.</summary>
    public sealed record Camp(string Kind, Vector2 Origin, Vector2 Front, IReadOnlyList<GeneratedWorld.PlacedObject> Models, IReadOnlyList<GeneratedFarms.Plot> Plots,
        IReadOnlyList<GeneratedFarms.Plot> Keeps, Strip? Strip, float Clear, float Overrun)
    {
        /// <summary>The cut-over a lumber camp stands below, null on open ground.</summary>
        public ForestCover.CutOver? Cut { get; init; }

        /// <summary>A hideout's quiet ground: the box no farm or track enters, the floor in it left to scattered trees.</summary>
        public GeneratedFarms.Plot? Quiet { get; init; }

        /// <summary>The world box holding every building's reach.</summary>
        public Rect2 Bounds { get; } = Models.Select(m => new Rect2(m.Position.X, m.Position.Z, 0f, 0f).Grow(m.Radius)).Aggregate((a, b) => a.Merge(b));

        /// <summary>The world box holding the buildings, the strip and its overruns, grown by the forest's clearing and its fray.</summary>
        public Rect2 Reach { get; } = Keeps.Aggregate(Models.Select(m => new Rect2(m.Position.X, m.Position.Z, 0f, 0f).Grow(m.Radius)).Aggregate((a, b) => a.Merge(b)),
            (r, k) => r.Merge(k.Bounds)).Grow(Clear + 40f);

        /// <summary>The camp's plots as a farm block with no field, so the ground mesh cuts them and the forest keeps off them.</summary>
        internal GeneratedFarms.Farm Ground => new(Origin, Side(Front), Front, 0f, 0f, 0f, Plots, null, Front, Array.Empty<GeneratedWorld.PlacedObject>());

        /// <summary>Metres from a world point to the nearest building's reach, 0 inside one.</summary>
        public float Distance(Vector2 p) => Models.Min(m => Math.Max(0f, new Vector2(m.Position.X - p.X, m.Position.Z - p.Y).Length() - m.Radius));
    }

    // What a road is planned against: the grid, the camps laid, and the camp whose own yard is open, if any.
    private sealed record Planning(GeneratedWorld.Grid G, List<Camp> Camps, Camp? Self);

    // A road's way from its start to the point on the lane it joins, and that lane.
    private sealed record Way(Vector2[] Points, GeneratedRoads.Road? Lane)
    {
        // The heading pinned at each point, null where none is.
        public Vector2?[]? Headings { get; init; }

        // The town whose street the way runs in, open to it up to StreetKeep off its buildings.
        public GeneratedCoalTowns.Town? Home { get; init; }

        // The roads planned along the way, a spur onto the lane at its end. The drawn road's middle and edges are read every
        // 4 m. Null where one leaves open ground (Open) off the rail, or meets the rail's bed or shoulder other than square.
        public List<GeneratedRoads.Road>? Plan(Planning ctx)
        {
            var net = new GeneratedRoads.Network();
            int a = net.Add(Points[0], Headings?[0]);
            for (int i = 1; i < Points.Length; i++)
            {
                int b = net.Add(Points[i], Headings?[i]);
                net.Link(a, b);
                a = b;
            }
            var roads = GeneratedRoads.Plan(net, ctx.G.Profile.Roads, Lane == null ? null : new[] { Lane });
            foreach (var r in roads)
            {
                for (int i = 0; i + 1 < r.Line.Length; i++)
                {
                    var (p, q) = (r.Line[i], r.Line[i + 1]);
                    float len = p.DistanceTo(q);
                    if (len < 0.01f)
                        continue;
                    var dir = (q - p) / len;
                    if (!Walk(p, q, MathF.Min(4f, len), 0.01f, (_, t) => Mathf.Lerp(r.Half[i], r.Half[i + 1], t),
                        at => ctx.G.Lines?.Rail is { } rail && OnRail(rail, at) ? Square(rail, at, dir) : Open(ctx, at, Home)))
                        return null;
                }
            }
            return roads;
        }

        private static bool Square(GeneratedRail rail, Vector2 at, Vector2 dir) => rail.Nearest(at.X, at.Y, 30f) is { } n && MathF.Abs(dir.Dot(n.Point.Direction)) < 0.1f;
    }
}
