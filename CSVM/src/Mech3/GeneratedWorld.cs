using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// The <c>--stage=generated:&lt;biome&gt;,&lt;seed&gt;</c> prototype: the borrowed chapter's decoded world with its ground
/// swapped, before the build, for the biome's tiles the <see cref="TileSolver"/> fits together from the seed. The chunks are ordinary
/// gamez meshes in <c>world1</c>'s partition grid, painted with the chapter's own terrain materials. The
/// sky, weather, colliders, clutter stamps and Rich vegetation build over them unchanged.
/// A <c>&lt;biome&gt;-coast</c> stage adds a sea along -z in the chapter's sea material, which the Enhanced ocean replaces.
/// </summary>
public static class GeneratedWorld
{
    /// <summary>Chunks along one side; each is one partition cell.</summary>
    public const int ChunksPerSide = 16;

    /// <summary>A chunk's side, metres: the original worlds' 1024 m partition cell.</summary>
    public const float ChunkMetres = 1024f;

    /// <summary>Metres between mesh vertices. Finer than the original's 256 m polygons, so a
    /// mesa side can stand steep.</summary>
    public const float MeshMetres = 64f;

    /// <summary>The metres of open ground kept round an airfield's paving, where no vegetation grows
    /// (<see cref="Grid.AirfieldClearing"/>).</summary>
    public const float AirfieldClearM = 200f;

    /// <summary>The open-sea tile a coastal world's -z border strip holds, which the map edge repeats.</summary>
    public const string OpenSea = "SS-SS-SS-SS";

    /// <summary>The stage spec's suffix asking for a biome's <see cref="BiomeProfile.Coast"/> layout.</summary>
    public const string CoastSuffix = "-coast";

    /// <summary>The unbuilt node that holds the chapter's own objects a generated world does not place (<see cref="DropChapterObjects"/>).</summary>
    public const string UnbuiltNode = "generated_unbuilt";

    /// <summary>The <see cref="Landmark.Kind"/> of an active volcano, whose position is its vent.</summary>
    public const string VolcanoKind = "volcano";

    /// <summary>The <see cref="Landmark.Kind"/> of a dormant volcanic cone.</summary>
    public const string ConeKind = "cone";

    /// <summary>The tile set's flat base, the 2 x 2 cell set piece a world lays after its fill as each large base pad.</summary>
    public const string PadTile = "base-flat";

    /// <summary>The middle of a 12 km chapter's <c>world1</c> area, -12288..0 on both axes (C1, C2, C4). A grid lays at its
    /// chapter's own middle, <see cref="Grid.Centre"/>; this is the one a reader without a grid assumes.</summary>
    public static readonly Vector2 Centre = new(-6144f, -6144f);

    internal const float MetresPerRepeat = 256f;

    // The dirt track picture's metres across, centred on the line, and along per repeat (track() in plains_ground.py draws it
    // to these). A track draws only over the pieces within half its width of the line, so its texels are not spread over a quad.
    internal const float TrackMetresAcross = 10f, TrackMetresPerRepeat = 64f;

    // The worn junction picture's metres each way, centred on the crossing (junction() in plains_ground.py).
    internal const float JunctionMetres = 24f;

    // The town road's pictures (gravel_road() and gravel_junction() in plains_ground.py): metres across, and each way.
    internal const float TownRoadMetresAcross = 16f, TownJunctionMetres = 32f;

    // Metres from its line each paint reaches: a track's, the town road's past its ditches, and a town street's, which has none.
    internal const float TrackHalf = 3.5f, TownRoadHalf = 7f, TownStreetHalf = 4.4f;

    // The stems the town road's street and junction pictures add to its own.
    internal const string StreetSuffix = "_street", JunctionSuffix = "_junction";

    // Metres a cut piece's corner may lie past its cut line by float rounding and still count as on it.
    internal const float CutSlack = 0.01f;

    // How far a gravel yard's edge overlay reaches onto the ground beside. Its strip is a quarter as tall as wide, laid 64 m
    // along the edge, so 16 m keeps its patches round.
    internal const float YardEdgeMetres = 16f;

    // How far past a spoil heap's foot its waste and the waste's edge overlay reach: the waste a cell past the foot, then the edge.
    internal const float HeapRingMetres = GeneratedCoalTowns.HeapCutMetres + YardEdgeMetres;

    // The gravel outline's cells: the mesh is cut along them, so the field read over each cell's two triangles is exact.
    internal const float YardCell = 16f;

    // How far the gravel outline's box reads round a point: half a quad, so it reads the quads next door alone.
    internal const float YardReach = 32f;

    // The grid a street lamp's ground is cut to, and how far from the lamp: past WorldLights.LampRangeMax, on the grid.
    internal const float LampCell = 8f;
    internal const float LampCutReach = 24f;

    // TUNE. Metres a coal town's waste outline draws in from a yard's, so it lies close round its works.
    internal const float WasteShrink = 8f;

    // How far from the gravel a lot's run-in field reads: past the margin's widest reach, so the cap makes no step.
    internal const float RunReach = 104f;

    // A lot's prairie margin round its gravel before the noise warps it.
    internal const float RunMargin = 32f;
    internal const float CliffMetresPerRepeat = 190f;

    // A face's ledges repeat their rock every 48 m on the upright plane, which holds its grain from about 60 m.
    internal const float LedgeMetresPerRepeat = 48f;

    /// <summary>An edge overlay's picture is this many times as wide as its fade is tall. A fade of f metres keeps the
    /// picture's patches round with a repeat this times f metres along its edge.</summary>
    internal const float EdgeStripWidths = 4f;

    /// <summary>Metres a bench's scrub thins over, under its top.</summary>
    internal const float BenchFade = 1.5f;
    internal const float ShadeFloor = 0.25f;
    internal const string TextureFolder = "res://data/generated_ground";

    /// <summary>TUNE. No stone stands below this height, metres, so none stands in the water or at its edge.</summary>
    internal const float DryAbove = 0.5f;

    /// <summary>The lattice corners across x and z of the land an archipelago's largest island holds whole, either way round.
    /// That is the desert's 3 x 2-cell airfield, the strike base (<c>GeneratedSites.BaseTile</c>).</summary>
    internal static readonly (int X, int Z) StrikeCorners = (4, 3);

    // A fixed afternoon sun for the baked corner shade, which the original bakes per tile.
    internal static readonly Vector3 SunDir = new Vector3(-0.5f, 0.75f, 0.45f).Normalized();

    // Texels along the density mask's side, 32 m each over the 16 km grid; the noise's finest octave is 125 m.
    private const int MaskSide = 512;

    // The surf ring's parts a quad side, 16 m each, finer than the 64 m quad so the ring follows a cove.
    private const int SurfCuts = 4;

    // How far under the land the ring keeps its parts: two of the ocean mask's 8 m texels.
    private const float SurfUnderLandMetres = 16f;

    // A lake rim's gravel runs out into the meadow over this many metres.
    private const float LakeFade = 16f;

    // Clutter stamps at integer UV points under a strict edge test. Offset from the vertex grid,
    // or every stamp would fall on an edge.
    private static readonly Vector2 UvOffset = new(0.37f, 0.61f);

    private static readonly (int Dx, int Dz)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    // shortcut: one entry, held until the next solve (a grid's memory stays alive past its session). Upgrade to a
    // session-scoped handoff if that memory matters.
    private static readonly object SolvedLock = new();
    private static (SeamTiles Tiles, string Key, Lazy<Grid> Grid)? _solved;

    /// <summary>A flat base pad's size (PLAN-generated-biomes C15). Small holds a few buildings on about 100 m, medium a
    /// settlement on 300 m, large a small city on 1 km.</summary>
    public enum PadSize
    {
        Small,
        Medium,
        Large,
    }

    // The tile file's ground codes, each a role the code treats; the profile names what each draws and grows.
    // Paved is an airfield's runway, taxiway and apron. Beach is no file code: the grid marks it on sand and
    // scrub below the profile's beach top.
    internal enum Ground
    {
        Sand,
        Scrub,
        Rock,
        Water,
        Paved,
        Beach,
    }

    // The town road along a tracked quad side: none, the road between its ditches, or a town's street.
    internal enum TownWay : byte
    {
        None,
        Road,
        Street,
    }

    // A survey grid field's kind (BiomeProfile.FieldTune), drawn over sand in the profile's field ground of its name.
    internal enum Field : byte
    {
        None,
        WheatRipe,
        WheatYoung,
        Fallow,
        Stubble,
        Corn,
        Hay,
    }

    /// <summary>The ground picture's UV offset, so the rail's skirts draw the same picture in the same place.</summary>
    internal static Vector2 GroundUvOffset => UvOffset;

    /// <summary>The folder the ground's pictures are read from: the 1,024 px set while an HD pack is loaded.</summary>
    internal static string GroundFolder => $"{TextureFolder}/{(Extraction.HdTextures.Current.Count > 0 ? "hd/" : "")}";

    /// <summary>The cells of the outer strip the map edge repeats over <paramref name="profile"/>'s borrowed chapter, where no
    /// multi-cell tile stands.</summary>
    public static int BorderCells(BiomeProfile profile) => MapEdgeExtender.DefaultBlockCells(profile.Chapter);

    /// <summary>The middle of <paramref name="profile"/>'s borrowed chapter's <c>world1</c> area, where its grid lays. C3's area
    /// is 16 km, -16384..0 on both axes; every other chapter's is <see cref="Centre"/>'s.</summary>
    public static Vector2 CentreOf(BiomeProfile profile) =>
        string.Equals(profile?.Chapter, "C3", StringComparison.OrdinalIgnoreCase) ? new Vector2(-8192f, -8192f) : Centre;

    /// <summary>Reads a course folder named for a generated world, <c>&lt;biome&gt;[-coast]-&lt;seed&gt;</c> (a comma would need quoting
    /// on every command line), any case. Null for a chapter's folder and anything else <see cref="Parse"/> refuses.</summary>
    public static GeneratedStage? ParseCourseFolder(string folder)
    {
        int dash = folder.LastIndexOf('-');
        return dash > 0 && int.TryParse(folder[(dash + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)
            ? Parse($"{folder[..dash]},{folder[(dash + 1)..]}")
            : null;
    }

    /// <summary>Reads a <c>&lt;biome&gt;[-coast][,&lt;seed&gt;]</c> stage spec (the part after <c>generated:</c>), seed 1 when
    /// omitted, its biome found through <paramref name="named"/> (<see cref="BiomeProfile.Named"/>). Null for a biome with no
    /// profile, a coast its profile does not offer, or a seed that is not an integer.</summary>
    public static GeneratedStage? Parse(string spec, Func<string, BiomeProfile?>? named = null)
    {

        var parts = spec.Split(',', 2);
        string biome = parts[0].Trim();
        bool coast = biome.EndsWith(CoastSuffix, StringComparison.OrdinalIgnoreCase);
        if ((named ?? BiomeProfile.Named)(coast ? biome[..^CoastSuffix.Length] : biome) is not { } profile
            || (coast && !profile.Sea.Layouts.Contains(BiomeProfile.Coast)))
        {
            return null;
        }
        if (parts.Length == 1)
        {
            return new GeneratedStage(profile.Biome, 1, coast);
        }
        return int.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out int seed) ? new GeneratedStage(profile.Biome, seed, coast) : null;
    }

    /// <summary>Puts <paramref name="grid"/>'s biome's own ground textures into <paramref name="archive"/>. The 1024 px
    /// set goes in while an HD pack is loaded, else the original-resolution one. A ground's
    /// <c>_normal</c> map goes in beside it. Returns how many loaded; a missing file leaves the chapter's texture.
    /// Then the textures <paramref name="grid"/> borrows from other chapters come in from each chapter's archive, read
    /// through <paramref name="chapters"/> and let go.</summary>
    public static int AddTextures(TextureArchive archive, Grid grid, Func<string, TextureSet>? chapters = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        foreach (var borrowed in grid.Borrowed.GroupBy(b => b.Chapter))
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
            var set = chapters?.Invoke(borrowed.Key) ?? TextureSet.Empty;
            // Last, so a paint's texture takes its name over from one an object copy only filled in.
            int took = archive.AddBorrowed(set, borrowed.Where(b => !b.TakesOver).Select(b => b.Texture))
                + archive.AddBorrowed(set, borrowed.Where(b => b.TakesOver).Select(b => b.Texture), takeOver: true);
            Log.Info("world", $"generated world: took {took} of {borrowed.Count()} textures from {borrowed.Key}'s archive {set.Archive} ({set.Count} read in {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms allocating {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1048576.0:0} MB), the others this world's own archive answers");
        }

        bool hd = Extraction.HdTextures.Current.Count > 0;
        int added = 0, normals = 0;
        var grounds = GroundTextures(grid.Profile);
        foreach (var (name, generated) in grounds)
        {
            string folder = GroundFolder;
            if (ReadPacked($"{folder}{generated}.png.bin") is { } packed)
            {
                var packedNormal = ReadPacked($"{folder}{generated}_normal.png.bin");
                archive.AddPacked(name, generated, packed, packedNormal, grid.Profile.Grounds.Detail);
                added++;
                normals += packedNormal != null ? 1 : 0;
                continue;
            }
            if (ReadPng($"{folder}{generated}.png.bin") is not { } image)
            {
                Log.Warn("world", $"generated world: no readable {folder}{generated}.png.bin, {name} keeps the chapter's texture");
                continue;
            }
            // The edge overlays ship none and keep the plain arm.
            var normal = ReadPng($"{folder}{generated}_normal.png.bin");
            // A field's rows fade in its own drawn far levels, where a recipe draws them (ground_textures.py fade_rows).
            Image?[] Levels(string stem) => new[] { ReadPng($"{folder}{stem}_1.png.bin"), ReadPng($"{folder}{stem}_2.png.bin") };
            archive.AddGenerated(name, generated, image, normal, Levels(generated), Levels($"{generated}_normal"), grid.Profile.Grounds.Detail);
            added++;
            normals += normal != null ? 1 : 0;
        }
        Log.Info("world", $"generated world: {added} of {grounds.Length} ground textures, {normals} with normal maps, from {TextureFolder} ({(hd ? "1024 px, an HD pack is loaded" : "original resolution")})");
        // The cover reads where a yard's or the waste's edge overlay shows (Grid.Bare), from the original-resolution picture either set matches.
        (float[], int, int)? Alpha(string? stem)
        {
            if (stem == null || ReadPng($"{TextureFolder}/{stem}.png.bin") is not { } edge)
                return null;
            edge.Convert(Image.Format.Rgba8);
            byte[] rgba = edge.GetData();
            return (Enumerable.Range(0, rgba.Length / 4).Select(k => rgba[(4 * k) + 3] / 255f).ToArray(), edge.GetWidth(), edge.GetHeight());
        }
        grid.YardEdge = Alpha(grid.Profile.Grounds.Yard?.Edge);
        grid.WasteEdge = Alpha(grid.Profile.Waste?.Edge);
        if (grid.ModelStems.Count > 0)
            Log.Info("world", $"generated world: {GeneratedModels.AddTextures(archive, grid.ModelStems)} of {grid.ModelStems.Count} model textures from {GeneratedModels.Folder}");
        return added;
    }

    /// <summary>Swaps <paramref name="gamez"/>'s ground for the biome <paramref name="tiles"/> are laid with, as they solve for <paramref name="seed"/>
    /// around <paramref name="pins"/>, in place, with a sea along -z when <paramref name="coast"/>. A tile object or paint naming another chapter reads
    /// that chapter's world through <paramref name="chapters"/>, once, and lets it go. A <paramref name="saved"/> grid is laid as <see cref="Solve"/> rules,
    /// and a <paramref name="solved"/> one of these arguments as given. The <paramref name="debugModels"/> stand in a row at the first pad,
    /// for <c>--debug-models</c>. Only <paramref name="placed"/> chapter objects are built (<see cref="DropChapterObjects"/>).
    /// <paramref name="lit"/> lights the houses' windows, the street and camp lamps and the runway edge lights. ⚠ Only on a private decode: the chapter's shared one is read-only.</summary>
    public static GameZ? Apply(GameZ? gamez, int seed, SeamTiles? tiles, IReadOnlyList<TileSolver.Pin>? pins = null, bool coast = false,
        Func<string, GameZ?>? chapters = null, SavedGrid? saved = null, IReadOnlyList<string>? debugModels = null,
        IEnumerable<string>? placed = null, Grid? solved = null, bool lit = false)
    {
        if (gamez?.FindByName("world1") is not { Kind: "World", HasArea: true } world
            || world.PartitionCellNodes is not { } oldCells)
        {
            Log.Error("world", $"generated world: {tiles?.Profile?.Chapter ?? "the chapter"} has no world1 partition grid to replace, building it unchanged");
            return gamez;
        }
        if (!Fits(tiles))
        {
            Log.Error("world", $"generated world: no tile set of {ChunkMetres:0} m cells in {MeshMetres:0} m quads with a biome profile, building the chapter unchanged");
            return gamez;
        }

        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        var profile = tiles.Profile!;
        var g = profile.Grounds;
        int sand = MostUsedMaterial(gamez, g.Sand.Replaces!), scrub = MostUsedMaterial(gamez, g.Scrub.Replaces!), rock = MostUsedMaterial(gamez, g.Rock.Replaces!);
        if (sand < 0 || scrub < 0 || rock < 0)
        {
            Log.Error("world", $"generated world: {profile.Chapter} lacks a ground material ({g.Sand.Replaces}={sand} {g.Scrub.Replaces}={scrub} {g.Rock.Replaces}={rock}), building it unchanged");
            return gamez;
        }
        // The chapter's sea: the texture the Enhanced ocean takes for the sea-level sheet it replaces.
        int water = MostUsedMaterial(gamez, SceneBuilder.IsOceanBaseTexture);
        string layout = LayoutOf(profile, coast);
        if (water < 0 && layout != BiomeProfile.Landlocked)
        {
            Log.Error("world", $"generated world: {profile.Chapter} has no sea material, the sea draws as sand");
        }
        var (waterMetres, waterTint) = WaterLook(gamez, water);
        var terrain = solved ?? Solve(tiles, seed, pins, coast, saved)!;
        var donors = new Donors(gamez, chapters, profile.Chapter);
        // A material per paint texture the placed tiles lay, from a chapter this install holds.
        var paints = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var paint in terrain.Placements.Select(p => p.Tile).Distinct().SelectMany(k => tiles.Tiles[k].Paints))
        {
            if (!paints.ContainsKey(paint.Texture) && donors.Of(paint.Chapter) != null)
            {
                paints[paint.Texture] = AddMaterial(gamez, paint.Texture, sand);
                donors.Borrow(paint.Chapter, paint.Texture);
            }
        }
        // The surf ring along the shore, at the tint the chapter draws it with. It is the profile's surf texture, else the
        // chapter's srf ring (C2's srf0001), else none. C3 draws its foam with shore1, a painted coast strip.
        int surf = profile.Surf.Texture.Length > 0 ? MostUsedMaterial(gamez, profile.Surf.Texture) : MostUsedMaterial(gamez, SceneBuilder.IsSurfTexture);
        // A lagoon's shallows draw the chapter's painted shallows (C3's shore2); the reef's surf is the ring's.
        int shallows = profile.Reefs.Metres > 0f && profile.Reefs.ShallowsTexture.Length > 0 ? MostUsedMaterial(gamez, profile.Reefs.ShallowsTexture) : -1;
        var palette = new Palette(sand, scrub, rock, AddMaterial(gamez, g.Scrub.Edge!, scrub), AddMaterial(gamez, g.Rock.Edge!, rock),
            AddMaterial(gamez, g.Sand.Bare!, sand), AddMaterial(gamez, g.Scrub.Bare!, scrub), AddMaterial(gamez, g.Paved.Texture, sand),
            water < 0 ? sand : water, waterMetres, waterTint, paints)
        {
            Beach = AddMaterial(gamez, g.Beach.Texture, sand),
            BeachEdge = AddMaterial(gamez, g.Beach.Edge!, sand),
            Surf = surf,
            SurfTint = WaterLook(gamez, surf).Tint,
            Crater = profile.Volcanoes.CraterTexture.Length > 0 ? MostUsedMaterial(gamez, profile.Volcanoes.CraterTexture) : -1,
            Shallows = shallows,
            ShallowsTint = WaterLook(gamez, shallows).Tint,
        };
        if (terrain.Lines != null && profile.Lines.BedTexture.Length > 0)
        {
            palette = palette with { Bed = AddMaterial(gamez, profile.Lines.BedTexture, sand), Bank = AddMaterial(gamez, profile.Lines.BankTexture, sand) };
        }
        if (profile.RockFace.CutMetres > 0f && profile.RockFace.TalusTexture.Length > 0)
        {
            palette = palette with { Talus = AddMaterial(gamez, profile.RockFace.TalusTexture, rock) };
        }
        if (terrain.Farms.Count > 0)
        {
            // The field grounds by GeneratedFarms.Crop, -1 for one a profile with camps alone leaves out. A pasture, a lane and a hedge draw the meadow's picture under
            // materials of their own, so no natural edge strips. A hedge's tone greens it. The verge is meadow round a yard.
            int Laid(string? texture) => string.IsNullOrEmpty(texture) ? -1 : AddMaterial(gamez, texture, sand);
            var (yard, yardEdge) = profile.FarmYard;
            palette = palette with
            {
                Plots = new[] { AddMaterial(gamez, g.Sand.Replaces!, sand), Laid(g.WheatRipe?.Texture), Laid(g.WheatYoung?.Texture),
                    Laid(g.Fallow?.Texture), Laid(g.Stubble?.Texture), Laid(g.Corn?.Texture), Laid(g.Hay?.Texture), AddMaterial(gamez, g.Sand.Replaces!, sand), AddMaterial(gamez, g.Sand.Replaces!, sand),
                    Laid(yard), terrain.Camps.Count > 0 ? AddMaterial(gamez, profile.Camps.DirtTexture, sand) : -1 },
                PlotVerge = AddMaterial(gamez, g.Sand.Replaces!, sand),
                PlotFringe = AddMaterial(gamez, profile.Farms.FringeTexture, sand),
                PlotYardEdge = Laid(yardEdge),
                PlotTrack = AddMaterial(gamez, profile.TrackPicture, sand),
            };
        }
        if (terrain.Fielded)
        {
            palette = palette with
            {
                Fields = new[] { -1, AddMaterial(gamez, g.WheatRipe!.Texture, sand), AddMaterial(gamez, g.WheatYoung!.Texture, sand),
                    AddMaterial(gamez, g.Fallow!.Texture, sand), AddMaterial(gamez, g.Stubble!.Texture, sand),
                    profile.Fields.CornShare > 0 ? AddMaterial(gamez, g.Corn!.Texture, sand) : -1, profile.Fields.HayShare > 0 ? AddMaterial(gamez, g.Hay!.Texture, sand) : -1 },
                Scoured = AddMaterial(gamez, g.Scoured!.Texture, sand),
                TrackJunction = AddMaterial(gamez, profile.Fields.TrackJunction, sand),
            };
            if (terrain.TownRoad.Count > 0)
            {
                string road = profile.Fields.TownRoad;
                palette = palette with
                {
                    TownRoad = AddMaterial(gamez, road, sand),
                    TownStreet = AddMaterial(gamez, road + StreetSuffix, sand),
                    TownJunction = AddMaterial(gamez, road + JunctionSuffix, sand),
                };
            }
        }
        if (terrain.Fielded || terrain.Roads.Count > 0)
        {
            palette = palette with { TrackEdge = AddMaterial(gamez, profile.TrackPicture, sand) };
        }
        if (terrain.Gravelled && g.Yard is { } gravel)
        {
            palette = palette with { Yard = AddMaterial(gamez, gravel.Texture, sand), YardEdge = gravel.Edge != null ? AddMaterial(gamez, gravel.Edge, sand) : -1 };
        }
        if (terrain.CoalTowns.Count > 0 && profile.Waste is { } waste)
        {
            palette = palette with
            {
                Waste = AddMaterial(gamez, waste.Texture, sand),
                WasteEdge = waste.Edge != null ? AddMaterial(gamez, waste.Edge, sand) : -1,
            };
        }

        float half = ChunksPerSide * ChunkMetres * 0.5f;
        int repeat = BorderCells(profile);
        terrain.StoneMeshes = GeneratedStones.AddMeshes(gamez, rock);
        if (profile.GroundEdges.EdgeMetres.Any(m => m > 0f))
        {
            terrain.EdgeMaterials = new[] { palette.RockEdge, palette.ScrubEdge, palette.BeachEdge, palette.Talus, palette.Bank, palette.PlotFringe }
                .Where(m => m >= 0).ToHashSet();
        }
        gamez.Generated = terrain;
        long generated = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var area in terrain.Pinned)
        {
            Log.Info("world", $"generated world: a pinned tile covers x {area.Position.X:0}..{area.End.X:0} z {area.Position.Y:0}..{area.End.Y:0}");
        }
        foreach (var (kind, box) in terrain.SetPieces.Select(p => (p.Kind, p.Box)))
        {
            Log.Info("world", $"generated world: a {kind} covers x {box.Position.X:0}..{box.End.X:0} z {box.Position.Y:0}..{box.End.Y:0}");
        }

        float left = terrain.Centre.X - half;
        float highZ = terrain.Centre.Y + half;
        int shipped = gamez.Nodes.Count;
        var cells = new List<List<int>>(ChunksPerSide * ChunksPerSide);
        var palms = new List<ClutterBuilder.TemplateTriangle>();
        // Each chunk reads the solved grid alone, so the chunks build in parallel and join in row order as before.
        bool farTwins = profile.GroundEdges.FarMetres.Any(m => m > 0f);
        int firstNode = gamez.Nodes.Count, chunks = ChunksPerSide * ChunksPerSide;
        var built = new (GameZMesh Near, GameZMesh? Far, List<ClutterBuilder.TemplateTriangle> Palms)[chunks];
        var lamps = GeneratedSettlements.Lamps(terrain);
        var lampSpots = lamps.Select(l => new Vector2(l.Position.X, l.Position.Z)).ToArray();
        System.Threading.Tasks.Parallel.For(0, chunks, k =>
        {
            int col = k % ChunksPerSide, row = k / ChunksPerSide;
            var own = new List<ClutterBuilder.TemplateTriangle>();
            var near = BuildChunk(terrain, col, row, palette, own, firstNode + k, lamps: lampSpots);
            var far = farTwins ? BuildChunk(terrain, col, row, palette, new List<ClutterBuilder.TemplateTriangle>(), firstNode + k, far: true) : null;
            built[k] = (near, far, own);
        });
        for (int k = 0; k < chunks; k++)
        {
            var (near, far, own) = built[k];
            palms.AddRange(own);
            gamez.Meshes.Add(near);
            var node = new GameZNode
            {
                Kind = "Object3d",
                Name = $"gen_{k % ChunksPerSide:00}_{k / ChunksPerSide:00}",
                MeshIndex = gamez.Meshes.Count - 1,
                Index = gamez.Nodes.Count,
            };
            if (far != null)
            {
                gamez.Meshes.Add(far);
                node.FarMeshIndex = gamez.Meshes.Count - 1;
            }
            gamez.Nodes.Add(node);
            cells.Add(new List<int> { node.Index });
        }
        terrain.TemplateGround = palms;
        // The chapter's volcano def binds on its root node, which left with the chapter's ground. An empty node of its name
        // lets it run; the runtime moves its puffers to the vent (AnimRuntime.PufferMove).
        if (terrain.Volcano is { } volcano && profile.Volcanoes.Anim.Length > 0)
        {
            var root = new GameZNode { Kind = "Object3d", Name = profile.Volcanoes.Anim, Index = gamez.Nodes.Count };
            gamez.Nodes.Add(root);
            int col = Math.Clamp((int)MathF.Floor((volcano.Position.X - left) / ChunkMetres), 0, ChunksPerSide - 1);
            int row = Math.Clamp((int)MathF.Floor((highZ - volcano.Position.Z) / ChunkMetres), 0, ChunksPerSide - 1);
            cells[(row * ChunksPerSide) + col].Add(root.Index);
        }
        var at = terrain.Pads.Count > 0 ? new Vector2(terrain.Pads[0].Position.X, terrain.Pads[0].Position.Z) : terrain.Centre;
        var debugRow = debugModels is { Count: > 0 } names
            ? GeneratedModels.Row(names, at, 4f, terrain.HeightAt) : new List<PlacedObject>();
        // The street lamps come last, so no other object's index moves.
        int objects = AddObjects(gamez, terrain, cells, left, highZ, donors, debugRow.Concat(lamps), lit,
            lit ? GeneratedSettlements.RunwayLights(terrain) : Array.Empty<Vector3>());
        terrain.Borrowed = donors.Textures;
        // Bound by its index, C2's program hid and moved chunks through its aircraft-archive pointers.
        for (int k = shipped; k < gamez.Nodes.Count; k++)
        {
            gamez.Nodes[k].Appended = true;
        }

        // Markers (spawn points, AI paths, danger zones, rearm nodes) carry no geometry and keep
        // their place. Every tile, building and vehicle in the partition is dropped.
        int kept = 0, dropped = 0;
        var keptSeen = new HashSet<int>();
        for (int k = 0; k < oldCells.Count; k++)
        {
            float x = world.PartitionOriginX + (((k % world.PartitionCols) + 0.5f) * world.PartitionCellX);
            float z = world.PartitionOriginZ - (((k / world.PartitionCols) + 0.5f) * world.PartitionCellZ);
            int col = Math.Clamp((int)MathF.Floor((x - left) / ChunkMetres), 0, ChunksPerSide - 1);
            int row = Math.Clamp((int)MathF.Floor((highZ - z) / ChunkMetres), 0, ChunksPerSide - 1);
            foreach (int idx in oldCells[k])
            {
                if (HasGeometry(gamez, idx))
                {
                    dropped += keptSeen.Contains(idx) ? 0 : 1;
                    continue;
                }
                cells[(row * ChunksPerSide) + col].Add(idx);
                kept += keptSeen.Add(idx) ? 1 : 0;
            }
        }

        int unbuilt = DropChapterObjects(gamez, world, placed);
        var flat = new List<int>();
        var seen = new HashSet<int>();
        foreach (var cell in cells)
        {
            foreach (int idx in cell)
            {
                if (seen.Add(idx))
                {
                    flat.Add(idx);
                }
            }
        }

        world.AreaLeft = left;
        world.AreaRight = terrain.Centre.X + half;
        world.AreaTop = terrain.Centre.Y - half;
        world.AreaBottom = highZ;
        world.PartitionCols = ChunksPerSide;
        world.PartitionRows = ChunksPerSide;
        world.PartitionOriginX = left;
        world.PartitionOriginZ = highZ;
        world.PartitionCellX = ChunkMetres;
        world.PartitionCellZ = ChunkMetres;
        world.PartitionCellNodes = cells;
        world.PartitionNodes = flat;

        var end = System.Diagnostics.Stopwatch.GetTimestamp();
        double heightsMs = System.Diagnostics.Stopwatch.GetElapsedTime(start, generated).TotalMilliseconds;
        double meshesMs = System.Diagnostics.Stopwatch.GetElapsedTime(generated, end).TotalMilliseconds;
        if (layout != BiomeProfile.Landlocked)
        {
            Log.Info("world", $"generated world: {(coast ? "sea along -z" : layout)}, {terrain.WaterQuads} water quads in {(water >= 0 ? gamez.Materials[water].TextureName : "sand")} material {water} at {waterMetres:0.#} m a repeat, tint {waterTint.R:0.00},{waterTint.G:0.00},{waterTint.B:0.00}; {terrain.BeachQuads} beach quads; surf ring {(surf >= 0 ? $"in {gamez.Materials[surf].TextureName} material {surf}, {profile.Surf.RingMetres:0} m" : "none, the chapter draws none")}{(shallows >= 0 ? $"; lagoon shallows in {gamez.Materials[shallows].TextureName} material {shallows}" : "")}");
        }
        Log.Info("world", $"generated world: {profile.Biome}{(coast ? CoastSuffix : "")} seed={seed} over {profile.Chapter}, {ChunksPerSide}x{ChunksPerSide} tiles of {ChunkMetres:0} m at {MeshMetres:0} m from {tiles.Tiles.Count} kinds, edge repeat {repeat}, markers kept={kept} partition entries dropped={dropped} chapter objects unbuilt={unbuilt} objects={objects} of {terrain.Objects.Count}, solve ms={heightsMs:0} meshes ms={meshesMs:0}");
        return gamez;
    }

    /// <summary>The ground <see cref="Apply"/> lays for <paramref name="seed"/> and
    /// <paramref name="pins"/>, as heights and grounds with no mesh, so a career sortie picks its
    /// sites before the build. The solve is deterministic, so both reads see one world.
    /// A <paramref name="saved"/> grid is laid as it names its tiles, solving nothing (PLAN-generated-worlds decision 21). One naming a tile the set
    /// no longer has is solved again from the seed. Null when <paramref name="tiles"/> does not fit the grid or has no profile.</summary>
    public static Grid? Solve(SeamTiles? tiles, int seed, IReadOnlyList<TileSolver.Pin>? pins = null, bool coast = false, SavedGrid? saved = null)
    {
        if (!Fits(tiles))
        {
            return null;
        }
        // The career's site catalogue, the briefing and the world build each ask for one sortie's grid; it is solved once.
        // The set is SeamTiles.Load's one instance, so a set parsed with another profile never matches.
        string key = $"{seed}|{coast}|{string.Join(";", pins ?? Array.Empty<TileSolver.Pin>())}"
            + $"|{(saved == null ? "" : string.Join(",", saved.Cells) + "/" + string.Join(",", saved.Pins))}";
        // A caller arriving while the briefing's solve still runs waits for it rather than solving the same grid alongside.
        Lazy<Grid> solve;
        lock (SolvedLock)
        {
            // The briefing's solve is kept on its contract, so the launch asks with that grid saved: laying it again gives the same world.
            if (_solved is { } last && ReferenceEquals(last.Tiles, tiles)
                && (last.Key == key || (saved != null && last.Grid.IsValueCreated && last.Grid.Value.Seed == seed && saved.Equals(last.Grid.Value.Saved))))
            {
                Log.Info("world", $"generated world: seed {seed} grid {(last.Grid.IsValueCreated ? "reused from" : "waited on")} the last solve");
                solve = last.Grid;
            }
            else
            {
                solve = new Lazy<Grid>(() => SolveFresh(tiles, seed, pins, coast, saved), System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
                _solved = (tiles, key, solve);
            }
        }
        return solve.Value;
    }

    /// <summary>The chapter's vegetation <paramref name="entry"/> for <paramref name="profile"/>'s biome: its sand set at the
    /// profile's sand rate, and the same bushes picked onto scrub at its scrub rate. The entry is returned as it is when its sand has no pick.
    /// The profile's grounds that name a cover add their picks first (<see cref="CoverPicks"/>), so they beat the chapter's.</summary>
    public static VegetationEntry Vegetation(BiomeProfile profile, VegetationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(entry);
        var picks = CoverPicks(profile);
        if (picks.Count > 0)
        {
            entry = new VegetationEntry
            {
                Seed = entry.Seed,
                Mask = entry.Mask,
                Kinds = entry.Kinds,
                Sets = entry.Sets,
                Brush = entry.Brush,
                Picks = entry.Picks,
                Buildings = entry.Buildings,
                Clearance = entry.Clearance,
                Cover = picks.Concat(entry.Cover).ToList(),
            };
        }
        var plants = profile.Plants;
        if (entry.SetFor(profile.Grounds.Sand.Replaces + ".tif") is not { } sand)
            return entry;
        var sets = entry.Sets.Where(s => s != sand).Append(sand with { Density = plants.SandPerHa })
            .Append(sand with { Name = plants.ScrubSet, Density = plants.ScrubPerHa }).ToList();
        return new VegetationEntry
        {
            Seed = entry.Seed,
            Mask = entry.Mask,
            Kinds = entry.Kinds,
            Sets = sets,
            Cover = entry.Cover,
            Brush = entry.Brush,
            Picks = entry.Picks.Append(new TexturePick(profile.Grounds.Scrub.Replaces + ".tif", plants.ScrubSet)).ToList(),
        };
    }

    /// <summary>The ground cover <paramref name="profile"/>'s grounds name, each on the texture its quads carry (the chapter
    /// texture it answers, else its own). Cards only: shells over a whole generated map would be slow to build.</summary>
    public static IReadOnlyList<CoverPick> CoverPicks(BiomeProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var g = profile.Grounds;
        return new[] { g.Sand, g.Scrub, g.Rock, g.Paved, g.Beach, g.WheatRipe, g.WheatYoung, g.Fallow, g.Stubble, g.Scoured, g.Yard, g.Corn, g.Hay }
            .Where(l => l?.Cover != null)
            .Select(l => new CoverPick((l!.Replaces ?? l.Texture) + ".tif", Enum.Parse<GroundCover.Cover>(l.Cover!, ignoreCase: true),
                MinSaturation: l.CoverMinSaturation ?? 0f, CardsOnly: true, Height: l.CoverHeight ?? 1f, Keep: l.CoverKeep ?? 1f, RowM: l.CoverRows ?? 0f,
                TopTint: l.CoverTopTint is { } top ? new Color(top[0], top[1], top[2]) : null, TopFrom: l.CoverTopFrom ?? 1f, ArtSpanM: l.CoverArtSpan ?? 0f))
            .ToList();
    }

    /// <summary>The plants lining <paramref name="grid"/>'s plateau channels (<see cref="ClutterBuilder.Along"/>): the chapter's
    /// bushes thickening toward a bed's middle, and the bed trees <paramref name="entry"/> lists in the middle alone.
    /// Empty when the entry's sand has no set.</summary>
    public static IReadOnlyList<(VegetationSet Set, Func<float, float, float> Weight)> BedPlants(Grid grid, VegetationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(entry);
        var tune = grid.Profile.Plants;
        var plants = new List<(VegetationSet, Func<float, float, float>)>();
        if (entry.SetFor(grid.Profile.Grounds.Sand.Replaces + ".tif") is not { } sand)
            return plants;
        plants.Add((sand with { Name = tune.BedBushSet, Density = tune.BedBushesPerHa }, grid.Bed));
        var trees = tune.BedTreeModels.Where(m => entry.Find(m) != null).ToList();
        if (trees.Count > 0)
            plants.Add((new VegetationSet(tune.BedTreeSet, trees, tune.BedTreesPerHa), (x, z) => Mathf.SmoothStep(0.5f, 1f, grid.Bed(x, z))));
        return plants;
    }

    /// <summary>The density noise as a vegetation mask over <paramref name="grid"/>'s area, each byte
    /// <see cref="DensityFactor"/> times neutral. The Rich stamps thin toward the bare patches and double in the densest.</summary>
    public static VegetationMask DensityMask(Grid grid)
    {
        float x0 = grid.Centre.X - grid.HalfExtent, z0 = grid.Centre.Y - grid.HalfExtent, texel = 2f * grid.HalfExtent / MaskSide;
        var bytes = new byte[MaskSide * MaskSide];
        bool reefs = grid.Profile.Reefs.Metres > 0f, beach = grid.Profile.BeachBlend > 0f;
        // No plant stands within a texel of a camp, a strip's departure runs or a coal town. Under a forest the plants thin by
        // its cover. A biome that grows no plant of its own has nothing to clear.
        var plants = grid.Profile.Plants;
        bool grows = plants.SandPerHa > 0 || plants.ScrubPerHa > 0 || plants.BedBushesPerHa > 0 || plants.BedTreesPerHa > 0;
        var camps = grows ? grid.Camps : Array.Empty<GeneratedCamps.Camp>();
        var towns = grows ? grid.CoalTowns : Array.Empty<GeneratedCoalTowns.Town>();
        var forest = grows ? ForestCover.Of(grid)?.Raster(texel, out _) : null;
        for (int j = 0; j < MaskSide; j++)
        {
            for (int i = 0; i < MaskSide; i++)
            {
                float x = x0 + ((i + 0.5f) * texel), z = z0 + ((j + 0.5f) * texel);
                // A reef biome keeps plants off its sea, where the brush stood palms on the surf strips, and off its lagoon islets.
                // A blended beach keeps them off its sand, as C3's beaches are bare below the forest's edge. A base pad and a yard's gravel are clearings.
                float h = grid.HeightAt(x, z);
                bool none = (reefs && (h <= 0f || grid.LagoonIsletAt(x, z))) || (beach && h < grid.Profile.BeachTop) || grid.PadAt(x, z) || grid.YardField(x, z) > -YardEdgeMetres
                    || (grid.Lines?.OnBed(x, z) ?? false)
                    || camps.Any(c => c.Reach.HasPoint(new Vector2(x, z)) && (c.Keeps.Any(k => k.Depth(x, z) > -texel) || c.Distance(new Vector2(x, z)) < texel))
                    || towns.Any(c => c.Bounds.HasPoint(new Vector2(x, z)) && c.Distance(new Vector2(x, z)) < texel);
                float open = forest == null ? 1f : 1f - (forest[2 * ((j * MaskSide) + i)] / 255f);
                bytes[(j * MaskSide) + i] = none ? (byte)0 : (byte)Math.Min(255, (int)MathF.Round(grid.Density(x, z) * open * VegetationMask.NeutralByte));
            }
        }
        // Nor within a texel of a farm's field, lane or yard.
        foreach (var plot in grows ? grid.Farms.SelectMany(f => f.Plots) : Array.Empty<GeneratedFarms.Plot>())
        {
            var box = plot.Bounds.Grow(texel);
            for (int j = Math.Max(0, (int)((box.Position.Y - z0) / texel)); j < Math.Min(MaskSide, (box.End.Y - z0) / texel); j++)
            {
                for (int i = Math.Max(0, (int)((box.Position.X - x0) / texel)); i < Math.Min(MaskSide, (box.End.X - x0) / texel); i++)
                {
                    if (plot.Depth(x0 + ((i + 0.5f) * texel), z0 + ((j + 0.5f) * texel)) > -texel)
                        bytes[(j * MaskSide) + i] = 0;
                }
            }
        }

        return VegetationMask.FromBytes(bytes, x0, z0, x0 + (2f * grid.HalfExtent), z0 + (2f * grid.HalfExtent));
    }

    /// <summary>The sea layout a stage lays over <paramref name="profile"/>: <see cref="BiomeProfile.Coast"/> for a
    /// <c>-coast</c> stage, else the profile's first.</summary>
    public static string LayoutOf(BiomeProfile profile, bool coast) => coast ? BiomeProfile.Coast : profile.Sea.Layouts[0];

    /// <summary>A field's kind for its draw <paramref name="u"/> by <paramref name="f"/>'s shares: wheat (young by
    /// <paramref name="young"/>, drawn only then), fallow, corn, hay, else stubble. The survey grid and the farm strips both pick so.</summary>
    internal static Field FieldKind(BiomeProfile.FieldTune f, double u, Func<double> young) =>
        u < f.WheatShare ? (young() < f.YoungShare ? Field.WheatYoung : Field.WheatRipe)
        : u < f.WheatShare + f.FallowShare ? Field.Fallow
        : u < f.WheatShare + f.FallowShare + f.CornShare ? Field.Corn
        : u < f.WheatShare + f.FallowShare + f.CornShare + f.HayShare ? Field.Hay : Field.Stubble;

    /// <summary>Which placements each cell takes, by their sea corners, in the layout <see cref="LayoutOf"/> names. A
    /// landlocked world has no sea corner, so it keeps the grid it had before the set held coasts. A coast lays
    /// <see cref="SeaCorners"/>, an archipelago <see cref="IslandCorners"/>. The sea corners are laid here, not drawn by
    /// the solve, so every sea joins the open sea.</summary>
    internal static Func<int, TileSolver.Placement, bool> SeaAllowed(SeamTiles tiles, int seed, bool coast)
    {
        const int n = ChunksPerSide;
        // Each turned one-cell tile's sea corners, bit k for the corner side k starts at: +x-z, +x+z, -x+z, -x-z.
        var corners = new int[tiles.Tiles.Count * 4];
        for (int t = 0; t < tiles.Tiles.Count; t++)
        {
            for (int r = 0; r < 4 && tiles.Tiles[t].Cells.Count == 1; r++)
            {
                for (int k = 0; k < 4; k++)
                {
                    corners[(t * 4) + r] |= tiles.EdgeOf(t, r, k)![0] == 'S' ? 1 << k : 0;
                }
            }
        }
        string layout = tiles.Profile is { } profile ? LayoutOf(profile, coast) : BiomeProfile.Landlocked;
        if (layout != BiomeProfile.Landlocked && !corners.Contains(15))
        {
            Log.Error("world", $"generated world: the tile set has no {OpenSea} tile, building without sea");
            layout = BiomeProfile.Landlocked;
        }
        var sea = layout switch
        {
            BiomeProfile.Coast => SeaCorners(seed, tiles.Profile!),
            BiomeProfile.Archipelago => IslandCorners(seed, tiles.Profile!),
            _ => null,
        };
        bool Sea(int i, int row) => sea != null && sea[i, row];
        var want = new int[n * n];
        for (int c = 0; c < want.Length; c++)
        {
            int col = c % n, row = c / n;
            want[c] = (Sea(col + 1, row) ? 1 : 0) | (Sea(col + 1, row + 1) ? 2 : 0) | (Sea(col, row + 1) ? 4 : 0) | (Sea(col, row) ? 8 : 0);
        }
        // A block with a shore of its own answers for the corners its outer edges end at, not for those inside it.
        var shore = tiles.Tiles.Select(t => t.Cells.Count > 1 && t.Edges.Any(e => e.Contains('S', StringComparison.Ordinal))).ToArray();
        return (cell, p) => shore[p.Tile]
            ? Enumerable.Range(0, 4).All(k => tiles.EdgeOf(p.Tile, p.Rotation, k, p.Dx, p.Dz) is not { } e
                || (e[0] == 'S' == ((want[cell] >> k & 1) != 0) && e[1] == 'S' == ((want[cell] >> ((k + 1) % 4) & 1) != 0)))
            : corners[(p.Tile * 4) + p.Rotation] == want[cell];
    }

    /// <summary>The lattice corners [x, z] a coastal world's sea covers: the open-sea strip, and coast cell corners where
    /// smooth noise passes a threshold rising inland. So bays reach in and headlands out. <see cref="TidySea"/> settles them.</summary>
    internal static bool[,] SeaCorners(int seed, BiomeProfile profile)
    {
        const int n = ChunksPerSide;
        var layout = profile.Sea;
        int border = BorderCells(profile), inland = border + layout.CoastCells, knot = layout.KnotCorners;
        var rng = new Random(unchecked((seed * 7919) + 17));
        var knots = new double[(n / knot) + 2, (layout.CoastCells / knot) + 2];
        for (int b = 0; b < knots.GetLength(1); b++)
        {
            for (int a = 0; a < knots.GetLength(0); a++)
                knots[a, b] = rng.NextDouble();
        }
        var sea = new bool[n + 1, n + 1];
        for (int r = 0; r <= n; r++)
        {
            for (int i = 0; i <= n; i++)
            {
                double f = r > border && r < inland ? 0.5 + (layout.NoiseGain * (Knotted(knots, i / (double)knot, (r - border) / (double)knot) - 0.5)) : 0.0;
                sea[i, r] = r <= border || f > (r - border) / (double)layout.CoastCells;
            }
        }
        // A corner with fewer than four of its eight neighbours alike turns, so a block's corners are cut and bays round.
        var was = (bool[,])sea.Clone();
        for (int r = border + 1; r < inland; r++)
        {
            for (int i = 1; i < n; i++)
            {
                int same = 0;
                for (int dr = -1; dr <= 1; dr++)
                {
                    for (int di = -1; di <= 1; di++)
                        same += (di != 0 || dr != 0) && was[i + di, r + dr] == was[i, r] ? 1 : 0;
                }
                sea[i, r] = same >= 4 ? was[i, r] : !was[i, r];
            }
        }
        TidySea(sea, border, inland);
        return sea;
    }

    /// <summary>Settles the <paramref name="sea"/> corners between rows <paramref name="border"/> and <paramref name="inland"/>.
    /// The end columns fold as the map edge repeats. No corner stands one corner wide across x or z, nor two opposite
    /// corners alone in a cell: each draws a 1 km notch. Every sea joins row 0, every land the last row.</summary>
    internal static void TidySea(bool[,] sea, int border, int inland)
    {
        int n = sea.GetLength(0) - 1, fold = border;
        for (int pass = 0; pass < 64; pass++)
        {
            bool changed = false;
            void Set(int i, int r, bool s)
            {
                changed |= sea[i, r] != s;
                sea[i, r] = s;
            }
            for (int r = 0; r <= n; r++)
            {
                Set(0, r, sea[fold, r]);
                Set(n, r, sea[n - fold, r]);
            }
            for (int r = border + 1; r < inland; r++)
            {
                for (int i = 1; i < n; i++)
                {
                    bool s = sea[i, r];
                    if ((sea[i - 1, r] != s && sea[i + 1, r] != s) || (sea[i, r - 1] != s && sea[i, r + 1] != s))
                        Set(i, r, !s);
                }
            }
            // Opposite corners alone: the seaward land corner goes under.
            for (int r = border + 1; r < inland; r++)
            {
                for (int i = 0; i < n; i++)
                {
                    if (sea[i, r] == sea[i + 1, r + 1] && sea[i + 1, r] == sea[i, r + 1] && sea[i, r] != sea[i + 1, r])
                        Set(sea[i, r] ? i + 1 : i, r, true);
                }
            }
            var wet = Joined(sea, true, 0);
            var dry = Joined(sea, false, n);
            for (int r = 0; r <= n; r++)
            {
                for (int i = 0; i <= n; i++)
                {
                    if (sea[i, r] ? !wet[i, r] : !dry[i, r])
                        Set(i, r, !sea[i, r]);
                }
            }
            if (!changed)
                return;
        }
        Log.Warn("world", $"generated world: the sea corners did not settle");
    }

    /// <summary>The lattice corners [x, z] an archipelago's sea covers: all within the border and its margin of the map's edge,
    /// and round the islands. Each island is a bump at a seeded centre, as wide as its share of the land, plus the sea noise.
    /// The land is the highest corners, as many as stand <see cref="BiomeProfile.SeaTune.LandShare"/> after
    /// <see cref="TidyIslands"/>. The first and largest holds <see cref="StrikeCorners"/> of land, room for a strike's airfield.</summary>
    internal static bool[,] IslandCorners(int seed, BiomeProfile profile) => IslandCorners(seed, profile, out _);

    /// <summary>The cells (low column and row, columns and rows) of the all-land block <see cref="IslandCorners"/> holds on
    /// <paramref name="seed"/>'s largest island, where a strike pins its airfield.</summary>
    internal static (int Col, int Row, int Cols, int Rows) StrikeBlock(int seed, BiomeProfile profile)
    {
        IslandCorners(seed, profile, out var block);
        return block;
    }

    /// <summary><see cref="IslandCorners(int, BiomeProfile)"/>, with its <see cref="StrikeBlock"/> as <paramref name="strike"/>.</summary>
    internal static bool[,] IslandCorners(int seed, BiomeProfile profile, out (int Col, int Row, int Cols, int Rows) strike)
    {
        const int n = ChunksPerSide;
        var t = profile.Sea;
        int lo = BorderCells(profile) + t.MarginCells + 1, hi = n - lo, knot = t.KnotCorners;
        var rng = new Random(unchecked((seed * 7919) + 29));
        var knots = new double[(n / knot) + 2, (n / knot) + 2];
        for (int b = 0; b < knots.GetLength(1); b++)
        {
            for (int a = 0; a < knots.GetLength(0); a++)
                knots[a, b] = rng.NextDouble();
        }
        var rank = new double[n + 1, n + 1];
        for (int r = 0; r <= n; r++)
        {
            for (int i = 0; i <= n; i++)
                rank[i, r] = t.NoiseGain * (Knotted(knots, i / (double)knot, r / (double)knot) - 0.5);
        }
        int count = rng.Next(t.IslandsMin, t.IslandsMax + 1), target = (int)Math.Round(t.LandShare * (n + 1) * (n + 1));
        double shares = Enumerable.Range(0, count).Sum(j => Math.Pow(t.SizeSpread, j));
        var centres = new List<(double I, double R, double Radius)>();
        for (int j = 0; j < count; j++)
        {
            double radius = Math.Sqrt(target * Math.Pow(t.SizeSpread, j) / shares / Math.PI) + 0.5;
            for (int tries = 0; tries < 100; tries++)
            {
                double ci = lo + (rng.NextDouble() * (hi - lo)), cr = lo + (rng.NextDouble() * (hi - lo));
                // Bumps this far apart leave a sea of two corners between their islands, which the tidy keeps.
                if (centres.Any(c => Math.Sqrt(((c.I - ci) * (c.I - ci)) + ((c.R - cr) * (c.R - cr))) <= c.Radius + radius + 1.5))
                    continue;
                centres.Add((ci, cr, radius));
                for (int r = 0; r <= n; r++)
                {
                    for (int i = 0; i <= n; i++)
                        rank[i, r] += Math.Max(0.0, 1.0 - (Math.Sqrt(((i - ci) * (i - ci)) + ((r - cr) * (r - cr))) / radius));
                }
                break;
            }
        }
        var (wi, wr) = rng.NextDouble() < 0.5 ? StrikeCorners : (StrikeCorners.Z, StrikeCorners.X);
        int bi = Math.Clamp((int)Math.Round(centres[0].I - (wi / 2.0) + 0.5), lo, hi - wi + 1);
        int br = Math.Clamp((int)Math.Round(centres[0].R - (wr / 2.0) + 0.5), lo, hi - wr + 1);
        strike = (bi, br, wi - 1, wr - 1);
        for (int r = br; r < br + wr; r++)
        {
            for (int i = bi; i < bi + wi; i++)
                rank[i, r] = double.PositiveInfinity;
        }
        var order = new List<double>();
        for (int r = lo; r <= hi; r++)
        {
            for (int i = lo; i <= hi; i++)
                order.Add(rank[i, r]);
        }
        order.Sort((a, b) => b.CompareTo(a));
        var sea = new bool[n + 1, n + 1];
        for (int want = Math.Min(target, order.Count); want <= order.Count; want++)
        {
            for (int r = 0; r <= n; r++)
            {
                for (int i = 0; i <= n; i++)
                    sea[i, r] = i < lo || i > hi || r < lo || r > hi || rank[i, r] < order[want - 1];
            }
            TidyIslands(sea, rank, lo, hi);
            if (sea.Cast<bool>().Count(s => !s) >= target)
                break;
        }
        return sea;
    }

    /// <summary>Settles an archipelago's <paramref name="sea"/> corners between <paramref name="lo"/> and <paramref name="hi"/> on
    /// both axes, sinking land and never raising it but in a lake. No corner stands one corner wide, nor two opposite corners
    /// alone in a cell. Where sea is one corner wide, the land beside it of lower <paramref name="rank"/> sinks, so islands
    /// never join. Sea not joined to the border becomes land.</summary>
    internal static void TidyIslands(bool[,] sea, double[,] rank, int lo, int hi)
    {
        for (int pass = 0; pass < 64; pass++)
        {
            bool changed = false;
            void Sink(int i, int r)
            {
                changed |= !sea[i, r];
                sea[i, r] = true;
            }
            void SinkLower(int ai, int ar, int bi, int br)
            {
                if (rank[ai, ar] < rank[bi, br])
                    Sink(ai, ar);
                else
                    Sink(bi, br);
            }
            for (int r = lo; r <= hi; r++)
            {
                for (int i = lo; i <= hi; i++)
                {
                    if (!sea[i, r] && ((sea[i - 1, r] && sea[i + 1, r]) || (sea[i, r - 1] && sea[i, r + 1])))
                        Sink(i, r);
                    else if (sea[i, r] && !sea[i - 1, r] && !sea[i + 1, r])
                        SinkLower(i - 1, r, i + 1, r);
                    else if (sea[i, r] && !sea[i, r - 1] && !sea[i, r + 1])
                        SinkLower(i, r - 1, i, r + 1);
                }
            }
            for (int r = lo - 1; r <= hi; r++)
            {
                for (int i = lo - 1; i <= hi; i++)
                {
                    if (sea[i, r] == sea[i + 1, r + 1] && sea[i + 1, r] == sea[i, r + 1] && sea[i, r] != sea[i + 1, r])
                    {
                        if (sea[i, r])
                            SinkLower(i + 1, r, i, r + 1);
                        else
                            SinkLower(i, r, i + 1, r + 1);
                    }
                }
            }
            var wet = Joined(sea, true, 0);
            for (int r = lo; r <= hi; r++)
            {
                for (int i = lo; i <= hi; i++)
                {
                    changed |= sea[i, r] && !wet[i, r];
                    sea[i, r] &= wet[i, r];
                }
            }
            if (!changed)
                return;
        }
        Log.Warn("world", $"generated world: the island corners did not settle");
    }

    /// <summary>The density noise's factor on the vegetation and open-ground stones. It is 0 at and below
    /// <paramref name="d"/>'s <see cref="BiomeProfile.DensityTune.BareBelow"/>, where quads go bare, 1 (neutral) halfway to its
    /// <see cref="BiomeProfile.DensityTune.DenseAbove"/>, and 2 beyond.</summary>
    internal static float DensityFactor(BiomeProfile.DensityTune d, float noise) =>
        2f * Math.Clamp((noise - d.BareBelow) / (d.DenseAbove - d.BareBelow), 0f, 1f);

    /// <summary>An offset from the grid's middle along one axis, folded for world-scale noise. In the
    /// outer <paramref name="block"/> metres it mirrors about the block's middle, so both sides of the
    /// block read alike and the continuation's repeats of it meet.</summary>
    internal static float FoldBorder(float offset, float half, float block)
    {
        float middle = half - (block * 0.5f);
        float a = MathF.Abs(offset);
        return a <= half - block ? offset : MathF.CopySign(middle - MathF.Abs(a - middle), offset);
    }

    /// <summary>A ground vertex's baked colour: the sun's shade on its normal, then the world's tone. Vertex colours top out
    /// at 1, so the tone only darkens. The hue only warms, since a cooler shift reads as a blue cast. The track's banks take it too.</summary>
    internal static Color Shade(Grid t, Vector3 v, Vector3 normal)
    {
        float shade = Math.Clamp(normal.Dot(SunDir) / SunDir.Y, 0f, 1f);
        float g = ShadeFloor + ((1f - ShadeFloor) * shade);
        var (tone, hue) = ToneAt(t, v.X, v.Z);
        g *= tone;
        return new Color(g, g * (1f - (0.4f * hue)), g * (1f - hue));
    }

    /// <summary>The ground's normal at a vertex from the heights one quad either way of it along x (<paramref name="west"/>,
    /// <paramref name="east"/>) and z (<paramref name="south"/>, <paramref name="north"/>). The chunks' vertices and the track's
    /// banks both read it, so a bank takes the shade of the ground it stands on.</summary>
    internal static Vector3 GroundNormal(float west, float east, float south, float north) =>
        new Vector3((west - east) / (2f * MeshMetres), 1f, (south - north) / (2f * MeshMetres)).Normalized();

    /// <summary>The world-scale tone at a point: the factor a vertex colour darkens by, and its warm hue shift. The hue
    /// keeps red, takes 0.4 of itself off green and all of itself off blue. The chunks and the map both read it.</summary>
    internal static (float Tone, float Hue) ToneAt(Grid t, float x, float z)
    {
        var tone = t.Profile.Tone;
        return (1f - (tone.Depth * Math.Clamp((0.62f - t.Noise(x, z, tone.Metres, 0)) / 0.24f, 0f, 1f)),
            tone.HueDepth * Math.Clamp((t.Noise(x, z, tone.HueMetres, 1) - 0.45f) / 0.15f, 0f, 1f));
    }

    /// <summary>The transform that stands a model whose own frame spans <paramref name="box"/> at <paramref name="o"/>.
    /// The footprint's middle sits on the object's point, turned by its heading. Its lowest point rests on the lowest
    /// <paramref name="ground"/> under the footprint's corners and middle, so no corner floats.</summary>
    internal static Transform3D Stand(Aabb box, PlacedObject o, Func<float, float, float> ground)
    {
        var basis = new Basis(Vector3.Up, -Mathf.DegToRad(o.Heading));
        var pivot = new Vector3(box.GetCenter().X, box.Position.Y, box.GetCenter().Z);
        float low = ground(o.Position.X, o.Position.Z);
        foreach (var (cx, cz) in new[] { (box.Position.X, box.Position.Z), (box.End.X, box.Position.Z), (box.Position.X, box.End.Z), (box.End.X, box.End.Z) })
        {
            var corner = o.Position + (basis * new Vector3(cx - pivot.X, 0f, cz - pivot.Z));
            low = Math.Min(low, ground(corner.X, corner.Z));
        }

        return new Transform3D(basis, new Vector3(o.Position.X, low, o.Position.Z) - (basis * pivot));
    }

    /// <summary>A PNG read from <paramref name="path"/>, or null where none is readable. A release ships some pictures
    /// block-compressed in place of their PNG (<see cref="TexturePack"/>); one of those reads back decompressed, without mips.</summary>
    internal static Image? ReadPng(string path) => DecodePicture(ReadPicture(path));

    /// <summary>The file bytes of the picture <paramref name="path"/> names: the PNG, else its packed copy, else null.</summary>
    internal static byte[]? ReadPicture(string path) =>
        FileAccess.FileExists(path) ? FileAccess.GetFileAsBytes(path)
        : FileAccess.FileExists(TexturePack.PackedPath(path)) ? FileAccess.GetFileAsBytes(TexturePack.PackedPath(path)) : null;

    /// <summary>The picture in <paramref name="bytes"/>, a PNG or a packed copy, uncompressed and without mips.</summary>
    internal static Image? DecodePicture(byte[]? bytes)
    {
        if (bytes == null)
            return null;
        if (BlockCompression.Unpack(bytes) is { } packed)
        {
            packed.Decompress();
            packed.ClearMipmaps();
            return packed;
        }
        var image = new Image();
        return image.LoadPngFromBuffer(bytes) == Error.Ok ? image : null;
    }

    /// <summary>The packed copy of the picture <paramref name="path"/> names, compressed with its mips, or null where the PNG ships.</summary>
    internal static Image? ReadPacked(string path) =>
        FileAccess.FileExists(TexturePack.PackedPath(path)) ? BlockCompression.Unpack(FileAccess.GetFileAsBytes(TexturePack.PackedPath(path))) : null;

    /// <summary>The chapter's own objects off its partition: <paramref name="world"/>'s children with geometry the build does not skip.</summary>
    internal static List<int> ChapterObjects(GameZ gamez, GameZNode world) =>
        world.Children.Where(c => HasGeometry(gamez, c) && !WorldBuilder.SkipWorldNode(gamez.Nodes[c])).ToList();

    /// <summary>Moves every subtree with geometry that <paramref name="placed"/> does not name (any case) from
    /// <paramref name="world"/>'s children to an inactive <see cref="UnbuiltNode"/>, and returns how many. Those are the chapter's
    /// own zeppelins, ships, trucks and flag bases, which stand on its ground and not this one. The sky and routes stay.</summary>
    internal static int DropChapterObjects(GameZ gamez, GameZNode world, IEnumerable<string>? placed)
    {
        var keep = new HashSet<string>(placed ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var dropped = ChapterObjects(gamez, world).Where(c => !keep.Contains(gamez.Nodes[c].Name)).ToList();
        if (dropped.Count == 0)
        {
            return 0;
        }
        world.Children.RemoveAll(dropped.Contains);
        // Still a child of something, so none reads as a library root an animation calls up by name (GameZ.IsLibraryRoot).
        var holder = new GameZNode { Kind = "Object3d", Name = UnbuiltNode, Active = false, Index = gamez.Nodes.Count, Appended = true };
        holder.Children.AddRange(dropped);
        gamez.Nodes.Add(holder);
        gamez.TablesGrew();
        return dropped.Count;
    }

    private static Grid SolveFresh(SeamTiles tiles, int seed, IReadOnlyList<TileSolver.Pin>? pins, bool coast, SavedGrid? saved)
    {
        var kept = saved?.In(tiles, ChunksPerSide);
        if (saved != null && kept == null)
        {
            Log.Warn("world", $"generated world: the saved grid names a tile or cell this set no longer has, solving seed {seed} again");
        }
        int border = BorderCells(tiles.Profile!);
        if (kept == null)
        {
            // The large pads go down after the fill on a draw of their own, so a world laying none keeps its grid.
            var allow = SeaAllowed(tiles, seed, coast);
            var pads = tiles.Profile!.Pads;
            int large = new Random(unchecked((seed * 7919) + 43)).Next(pads.LargeMin, Math.Max(pads.LargeMin, pads.LargeMax) + 1);
            kept = TileSolver.Lay(tiles, TileSolver.Solve(tiles, ChunksPerSide, seed, border, pins, allow), ChunksPerSide, border,
                tiles.Tiles.Select(t => t.Name).ToList().IndexOf(PadTile), large, seed, allow);
            kept = GeneratedSetPieces.Lay(tiles, kept, ChunksPerSide, border, seed, coast, allow, solved => Grid.RidgesOf(tiles, solved, seed, border));
        }
        return new Grid(tiles, kept, seed, border);
    }

    // The borrowed chapter's ground textures, each answered by the biome's own (data/generated_ground). Then the biome's
    // edge overlays, paving and beach, which the chapter has no texture for. The bare grounds, the paving and the beach
    // carry names no clutter template or Rich pick keys on, so nothing grows there.
    private static (string Name, string Generated)[] GroundTextures(BiomeProfile profile)
    {
        var g = profile.Grounds;
        return new[]
        {
            (g.Sand.Replaces!, g.Sand.Texture), (g.Scrub.Replaces!, g.Scrub.Texture), (g.Rock.Replaces!, g.Rock.Texture),
            (g.Scrub.Edge!, g.Scrub.Edge!), (g.Rock.Edge!, g.Rock.Edge!),
            (g.Sand.Bare!, g.Sand.Texture), (g.Scrub.Bare!, g.Scrub.Texture), (g.Paved.Texture, g.Paved.Texture),
            (g.Beach.Texture, g.Beach.Texture), (g.Beach.Edge!, g.Beach.Edge!),
        }.Concat(new[] { g.WheatRipe?.Texture, g.WheatYoung?.Texture, g.Fallow?.Texture, g.Stubble?.Texture, g.Scoured?.Texture, g.Corn?.Texture, g.Hay?.Texture, g.Yard?.Texture,
            g.Yard?.Edge, g.Waste?.Texture, g.Waste?.Edge, profile.Fields.TrackEdge, profile.Fields.TrackJunction, profile.Fields.TownRoad,
            profile.Fields.TownRoad.Length > 0 ? profile.Fields.TownRoad + StreetSuffix : "", profile.Fields.TownRoad.Length > 0 ? profile.Fields.TownRoad + JunctionSuffix : "", profile.Lines.BedTexture, profile.Lines.BankTexture, profile.RockFace.TalusTexture,
            profile.Farms.FringeTexture, profile.Farms.YardTexture, profile.Farms.YardTexture.Length > 0 ? profile.Farms.YardTexture + "_edge" : "", profile.Roads.Texture,
            profile.Camps.DirtTexture }.Where(n => !string.IsNullOrEmpty(n)).Select(n => (n!, n!))).ToArray();
    }

    // The corners of one kind joined through 4-neighbours to that kind in row `from`.
    private static bool[,] Joined(bool[,] sea, bool kind, int from)
    {
        int n = sea.GetLength(0);
        var o = new bool[n, n];
        var todo = new Stack<(int I, int R)>(Enumerable.Range(0, n).Select(i => (i, from)));
        while (todo.Count > 0)
        {
            var (i, r) = todo.Pop();
            if (i < 0 || r < 0 || i >= n || r >= n || o[i, r] || sea[i, r] != kind)
                continue;
            o[i, r] = true;
            todo.Push((i + 1, r));
            todo.Push((i - 1, r));
            todo.Push((i, r + 1));
            todo.Push((i, r - 1));
        }
        return o;
    }

    // Noise at knot coordinates, linear between knots, so no plateau holds at a knot.
    private static double Knotted(double[,] knots, double x, double z)
    {
        int a = (int)x, b = (int)z;
        double u = x - a, v = z - b;
        double lo = knots[a, b] + ((knots[a + 1, b] - knots[a, b]) * u), hi = knots[a, b + 1] + ((knots[a + 1, b + 1] - knots[a, b + 1]) * u);
        return lo + ((hi - lo) * v);
    }

    private static bool Fits([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] SeamTiles? tiles) =>
        tiles is { Profile: not null } && tiles.CellMetres == ChunkMetres && tiles.Quads * MeshMetres == ChunkMetres && (tiles.Samples - 1) % tiles.Quads == 0;

    // A far chunk keeps the ground's kinds, fields and outlines but cuts no ledges or fine pieces and lays no edge strip.
    private static GameZMesh BuildChunk(Grid t, int col, int row, Palette palette, List<ClutterBuilder.TemplateTriangle> palms, int owner, bool far = false,
        Vector2[]? lamps = null)
    {
        var strip = t.Profile.BeachPalms;
        string palmTexture = strip.Texture + ".tif";
        int quads = (int)(ChunkMetres / MeshMetres);
        int stride = (int)(MeshMetres / t.Spacing);
        int side = quads + 1;
        // Grid index of the chunk's low-x, low-z corner. Row 0 is the high z edge.
        int i0 = col * quads * stride;
        int j0 = (ChunksPerSide - 1 - row) * quads * stride;
        float half = t.HalfExtent;
        var density = t.Profile.Density;
        bool blend = t.Profile.BeachBlend > 0f, edges = t.Profile.GroundEdges.Metres > 0f;
        // The rock texture's u along the turned heading.
        var turn = t.RockTurn == 0f ? Vector2.Right : Vector2.FromAngle(Mathf.DegToRad(t.RockTurn));
        // A rock face's ledges: each riser's and each bench's tier, which their shade, mapping and scrub edge read.
        var face = t.Face;
        var risers = new Dictionary<int[], int>();
        var benches = new Dictionary<int[], int>();
        // Each land vertex's fade values, rock, scrub and beach, as Ramped keeps them.
        var ramps = new Dictionary<int, float[]>();

        var mesh = new GameZMesh();
        // Each lattice vertex's twin at y = 0, made when a sea quad first needs it.
        var sea = new Dictionary<int, int>();
        for (int b = 0; b < side; b++)
        {
            for (int a = 0; a < side; a++)
            {
                int i = i0 + (a * stride);
                int j = j0 + (b * stride);
                mesh.Vertices.Add(new Vector3(t.Centre.X + (i * t.Spacing) - half, t.At(i, j), t.Centre.Y + (j * t.Spacing) - half));
                mesh.Normals.Add(GroundNormal(t.At(i - stride, j), t.At(i + stride, j), t.At(i, j - stride), t.At(i, j + stride)));
            }
        }

        for (int b = 0; b < quads; b++)
        {
            for (int a = 0; a < quads; a++)
            {
                // Corners (x0,z0), (x0,z1), (x1,z1), (x1,z0): the winding C2's own ground faces up by.
                int[] corners = { (b * side) + a, ((b + 1) * side) + a, ((b + 1) * side) + a + 1, (b * side) + a + 1 };
                int qx = (i0 / stride) + a, qz = (j0 / stride) + b;
                var ground = t.GroundAt(qx, qz);
                var middle = (mesh.Vertices[corners[0]] + mesh.Vertices[corners[2]]) * 0.5f;
                // A town lot's quads off the gravel stay the prairie round them, so only the gravel's outline shows.
                bool bare = t.Noise(middle.X, middle.Z, density.Metres, 2) < density.BareBelow || t.GravelAt(qx, qz);
                var vent = palette.Crater >= 0 && ground == Ground.Rock ? t.CraterVent(middle.X, middle.Z) : null;
                int material = ground switch
                {
                    Ground.Rock => vent != null ? palette.Crater : palette.Rock,
                    Ground.Paved => palette.Paved,
                    Ground.Beach => palette.Beach,
                    Ground.Scrub => bare ? palette.ScrubBare : palette.Scrub,
                    _ => bare ? palette.SandBare : palette.Sand,
                };
                // With a blended beach, a sea quad's land above y = 0 draws as beach, so the waterline follows the height.
                if (ground == Ground.Water && blend && corners.Any(c => mesh.Vertices[c].Y > 0f))
                {
                    (ground, material) = (Ground.Beach, palette.Beach);
                }
                else if (ground == Ground.Water)
                {
                    mesh.Polygons.Add(WaterQuad(mesh, corners, t, palette, sea));
                    AddSurf(mesh, corners, t, palette);
                    AddReef(mesh, corners, t, palette);
                    continue;
                }
                // A paint whose texture this world lacks leaves the paving's own, world-mapped.
                var paints = ground == Ground.Paved ? t.PaintsAt(middle.X, middle.Z).FindAll(p => palette.Paints.ContainsKey(p.Paint.Texture)) : null;
                var (under, painted) = paints?.Find(p => !p.Paint.Overlay) ?? default;
                material = under != null ? palette.Paints[under.Texture] : material;
                // A survey field draws whole over its sand, its rows turned by a u/v swap the ground normal's frame follows.
                var field = t.FieldAt(qx, qz);
                bool turned = t.TurnedAt(qx, qz);
                material = field != Field.None ? palette.Fields![(int)field] : material;
                // A settlement's gravel draws whole inside its yard; where its noisy outline crosses a quad, the quad is cut along it.
                // A coal town's works do the same in its waste.
                var (yard, yardEdge) = t.WasteAt(qx, qz) ? (palette.Waste, palette.WasteEdge) : (palette.Yard, palette.YardEdge);
                bool outline = yard >= 0 && t.Outline(qx, qz) != null;
                bool gravel = yard >= 0 && t.GravelAt(qx, qz) && !outline;
                material = gravel ? yard : material;
                // Ground mirrors per column and row of repeats (MirrorsRepeat), about the repeat's low edge.
                int cellQuads = (int)(MetresPerRepeat / MeshMetres);
                int cellX = qx / cellQuads, cellZ = qz / cellQuads;
                bool flipU0 = MirrorsRepeat(t.Seed, cellX, 0), flipV0 = MirrorsRepeat(t.Seed, cellZ, 1);
                float edgeU = ((t.Centre.X - half + (cellX * MetresPerRepeat)) / MetresPerRepeat) + UvOffset.X;
                float edgeV = ((t.Centre.Y - half + (cellZ * MetresPerRepeat)) / MetresPerRepeat) + UvOffset.Y;
                var origin = mesh.Vertices[corners[0]];
                var fall = face != null && face.RockWithin(qx, qz, 2) ? face.Fall(qx, qz) : Vector2.Zero;
                // One map per quad, from its corners' smoothed normals, so the pieces a quad is cut into never seam. A portal's quad
                // is the exception: its pieces map each on its own plane, and seam where their headings part.
                var steepFall = SteepFall(mesh, corners);
                bool shore = corners.Any(c => mesh.Vertices[c].Y < 0f);
                var pieces = (shore ? AboveSea(mesh, corners) : new[] { corners }).Select(p => (Piece: p, Material: material, Ground: ground));
                if (field != Field.None && corners.Any(c => t.Scour(mesh.Vertices[c].X, mesh.Vertices[c].Z) >= 0f))
                {
                    // A drought field is cut along the scour contour: scoured earth inside, the field's own ground round it.
                    pieces = Triangles(corners).SelectMany(p => new[]
                    {
                        (Piece: Split(mesh, p, v => t.Scour(v.X, v.Z)), Material: palette.Scoured, Ground: ground),
                        (Piece: Split(mesh, p, v => -t.Scour(v.X, v.Z)), Material: material, Ground: ground),
                    }).Where(p => p.Piece.Length >= 3);
                }
                if (blend && ground == Ground.Beach)
                {
                    // Cut along the beach top: sand below, the tile's own ground above, so the beach's edge follows the height.
                    (int Material, Ground Ground) above = t.TileGroundAt(qx, qz) == Ground.Scrub ? (bare ? palette.ScrubBare : palette.Scrub, Ground.Scrub) : (bare ? palette.SandBare : palette.Sand, Ground.Sand);
                    pieces = (shore ? AboveSea(mesh, corners) : Triangles(corners)).SelectMany(p => new[]
                    {
                        (Piece: Cut(mesh, p, t.Profile.BeachTop, true), Material: material, Ground: Ground.Beach),
                        (Piece: Cut(mesh, p, t.Profile.BeachTop, false), above.Material, above.Ground),
                    }).Where(p => p.Piece.Length >= 3);
                }
                var heaps = t.HeapsOn(qx, qz);
                bool portalCut = heaps == null && t.PortalAt(qx, qz);
                if (edges && vent == null && field == Field.None && !gravel && heaps == null && ground is Ground.Sand or Ground.Scrub or Ground.Rock or Ground.Beach)
                {
                    // Rock, scrub and sand meet along their edge fields, not the quads; the beach below its top stays, but for a blended beach's rock.
                    if (!(blend && ground == Ground.Beach))
                    {
                        // Near a face the quad is cut finer, so the frayed outline and the talus have vertices to follow.
                        var parts = shore ? AboveSea(mesh, corners) : !far && face != null && face.Cuts(qx, qz) ? Finer(mesh, corners, face.Tune.CutMetres) : Triangles(corners);
                        pieces = parts.Select(p => (Piece: p, Material: material, Ground: ground));
                    }
                    pieces = pieces.SelectMany(p => p.Ground != Ground.Beach ? Natural(mesh, t, p.Piece, bare, palette)
                        : blend ? RockOnBeach(mesh, t, p.Piece, p.Material, palette) : new[] { p }).Where(p => p.Piece.Length >= 3);
                    if (face != null && !far)
                    {
                        pieces = pieces.SelectMany(p => p.Ground == Ground.Rock ? Ledges(mesh, face, p.Piece, palette, risers, benches) : new[] { p }).ToList();
                    }
                }
                // A spoil heap's quad is cut finer with its corners on the heap. The drawn ground and its collider come to a
                // point or crest.
                if (heaps != null)
                {
                    pieces = Finer(mesh, corners, GeneratedCoalTowns.HeapCutMetres, t).Select(p => (Piece: p, Material: material, Ground: ground)).ToList();
                }
                else if (portalCut)
                {
                    // A portal's cutting walls draw as rock where they stand steep, as a cut through a ridge shows its rock.
                    pieces = Finer(mesh, corners, GeneratedCoalTowns.HeapCutMetres, t).SelectMany(p => Stepped(mesh, t, p)).Select(p => Steep(mesh, p)
                        ? (Piece: p, Material: palette.Rock, Ground: Ground.Rock) : (Piece: p, Material: material, Ground: ground)).ToList();
                }
                // Coal waste draws to a cell past a heap's foot. The ground is cut there and where the edge overlay ends, as a
                // yard's outline is, so no piece holds the overlay clamped. A piece the ring reaches is cut to the heap's cells
                // first, on which the distance reads near linear. The ring's quads reach past the heap's.
                var rings = palette.Waste >= 0 ? t.RingsOn(qx, qz) : null;
                float Ring(Vector3 v) => rings!.Max(h => h.Ring(new Vector2(v.X, v.Z)));
                if (rings != null)
                {
                    const float Cell = GeneratedCoalTowns.HeapCutMetres;
                    int cells = (int)(MeshMetres / Cell);
                    var low = mesh.Vertices[corners[0]];
                    var lines = (heaps != null ? Enumerable.Empty<Func<Vector3, float>>()
                        : Enumerable.Range(1, cells - 1).SelectMany(k => new Func<Vector3, float>[] { v => v.X - low.X - (k * Cell), v => v.Z - low.Z - (k * Cell) })
                            .Concat(Enumerable.Range(1 - cells, (2 * cells) - 1).Select(k => (Func<Vector3, float>)(v => v.X - v.Z - (low.X - low.Z) - (k * Cell)))))
                        .Append(Ring).Append(v => Ring(v) + YardEdgeMetres);
                    // No point of a piece lies farther from its middle than its farthest corner, and the ring's field changes no faster than distance.
                    bool Reaches(int[] p) => Middle(mesh, p) is var m && Ring(m) + p.Max(c => mesh.Vertices[c].DistanceTo(m)) > -YardEdgeMetres;
                    pieces = CutAlong(mesh, pieces, corners, lines, Reaches).Select(p => (p.Piece, Ring(Middle(mesh, p.Piece)) > 0f ? palette.Waste : p.Material, p.Ground)).ToList();
                }
                // A street lamp's ground is cut to a fine grid about it. The faithful point light is read at vertices alone, so
                // a lamp lights a pool only where corners stand inside its reach. Cut before the outline and the lot's field are
                // told apart, so each piece takes its own ground.
                foreach (var lamp in lamps?.Where(l => l.X > origin.X - LampCutReach && l.X < origin.X + MeshMetres + LampCutReach
                    && l.Y > origin.Z - LampCutReach && l.Y < origin.Z + MeshMetres + LampCutReach) ?? Enumerable.Empty<Vector2>())
                {
                    bool Lit(int[] q) => q.Max(c => mesh.Vertices[c].X) > lamp.X - LampCutReach && q.Min(c => mesh.Vertices[c].X) < lamp.X + LampCutReach
                        && q.Max(c => mesh.Vertices[c].Z) > lamp.Y - LampCutReach && q.Min(c => mesh.Vertices[c].Z) < lamp.Y + LampCutReach;
                    int span = (int)(LampCutReach / LampCell);
                    var lines = Enumerable.Range(-span, (2 * span) + 1).SelectMany(k => new Func<Vector3, float>[] { v => v.X - lamp.X - (k * LampCell), v => v.Z - lamp.Y - (k * LampCell) });
                    pieces = CutAlong(mesh, pieces, corners, lines, Lit);
                }
                // A lot's cleared field runs back in, rows and scour as the field's, up to the settlement's noisy margin.
                bool runIn = palette.Fields != null && t.RunIn(qx, qz) != null;
                var lotField = runIn ? t.LotFieldAt(qx, qz) : Field.None;
                if (outline || runIn)
                {
                    // Cut along the cells, on whose triangles the outline and clearing fields are exact. Then cut at the
                    // outline and the overlay's reach (gravel inside), and at the clearing and the quad's scour.
                    var low = mesh.Vertices[corners[0]];
                    var lines = Enumerable.Range(1, 3).SelectMany(k => new Func<Vector3, float>[] { v => v.X - low.X - (k * YardCell), v => v.Z - low.Z - (k * YardCell) })
                        .Concat(Enumerable.Range(-3, 7).Select(k => (Func<Vector3, float>)(v => v.X - v.Z - (low.X - low.Z) - (k * YardCell))));
                    lines = outline ? lines.Append(v => t.YardField(v.X, v.Z, qx, qz)).Append(v => t.YardField(v.X, v.Z, qx, qz) + YardEdgeMetres) : lines;
                    lines = runIn ? lines.Append(v => t.RunInField(v.X, v.Z, qx, qz)).Append(v => t.YardField(v.X, v.Z, qx, qz) + YardEdgeMetres) : lines;
                    lines = runIn && t.Drought ? lines.Append(v => t.QuadScour(v.X, v.Z, qx, qz)) : lines;
                    pieces = CutAlong(mesh, pieces, corners, lines).Select(p => Middle(mesh, p.Piece) is var m && t.YardField(m.X, m.Z, qx, qz) > 0f ? (p.Piece, yard, p.Ground)
                        : runIn && t.RunsIn(m.X, m.Z, qx, qz) ? (p.Piece, t.Drought && t.QuadScour(m.X, m.Z, qx, qz) >= 0f ? palette.Scoured : palette.Fields![(int)lotField], ground)
                        : (p.Piece, p.Material, p.Ground)).ToList();
                }
                // A farm's plots cut the quad's soft ground along their straight sides, the plot's ground inside. A field cuts
                // a rim inside each side open to the meadow, a yard its verge outside, and a lane its centreline. Each rim
                // or verge piece fades by its nearest side's distance alone, so its ramp stays linear into a corner.
                var plots = palette.Plots != null ? t.PlotsOn(qx, qz) : null;
                float fringe = t.Profile.Farms.Fringe;
                if (plots != null)
                {
                    var work = pieces.SelectMany(p => (p.Piece.SequenceEqual(corners) ? Triangles(corners) : new[] { p.Piece }).Select(q => (Piece: q, p.Material, p.Ground))).ToList();
                    foreach (var plot in plots)
                    {
                        float grow = fringe > 0f && plot.Crop == GeneratedFarms.Crop.Yard ? fringe : 0f;
                        var next = new List<(int[] Piece, int Material, Ground Ground)>();
                        foreach (var p in work)
                        {
                            if (p.Ground is not (Ground.Sand or Ground.Scrub) || (Plotted(p.Material) && p.Material != palette.PlotVerge))
                            {
                                next.Add(p);
                                continue;
                            }
                            // Outside the grown outline as it was, a yard's verge meadow, then the plot's own ground and a field's rims.
                            var rest = Outline(p.Piece, plot, grow, next, p.Material, p.Ground, null);
                            int verge = p.Material == palette.Sand || p.Material == palette.SandBare || p.Material == palette.PlotVerge ? palette.PlotVerge : p.Material;
                            rest = grow > 0f ? Outline(rest, plot, 0f, next, verge, p.Ground, null) : rest;
                            int own = palette.Plots![(int)plot.Crop];
                            rest = ((plot.Field && plot.Open != null) || plot.Crop == GeneratedFarms.Crop.Dirt) && fringe > 0f ? Outline(rest, plot, -fringe, next, own, Ground.Sand, plot.Open) : rest;
                            if (plot.Crop == GeneratedFarms.Crop.Lane && rest.Length >= 3)
                            {
                                next.Add((Clip(mesh, rest, v => plot.Centre(new Vector2(v.X, v.Z))), own, Ground.Sand));
                                rest = Clip(mesh, rest, v => -plot.Centre(new Vector2(v.X, v.Z)));
                            }
                            if (rest.Length >= 3)
                                next.Add((rest, own, Ground.Sand));
                        }
                        work = next.Where(p => p.Piece.Length >= 3).ToList();
                    }
                    pieces = work;
                }

                // Clips `piece` to the plot's outline moved `grow` metres out, adding what falls outside to `into` as given. Only the
                // sides `only` marks cut, where it is given.
                int[] Outline(int[] piece, GeneratedFarms.Plot plot, float grow, List<(int[] Piece, int Material, Ground Ground)> into, int material, Ground ground, bool[]? only)
                {
                    // A piece wholly past one side lies outside the outline: cutting it at the other sides would only split it.
                    for (int k = 0; k < plot.Corners.Length; k++)
                    {
                        int e = k;
                        if ((only == null || only[k]) && piece.All(c => plot.Inside(e, mesh.Vertices[c].X, mesh.Vertices[c].Z) + grow <= 0f))
                        {
                            into.Add((piece, material, ground));
                            return Array.Empty<int>();
                        }
                    }
                    for (int k = 0; k < plot.Corners.Length && piece.Length >= 3; k++)
                    {
                        int e = k;
                        if (only != null && !only[k])
                            continue;
                        var outside = Clip(mesh, piece, v => -(plot.Inside(e, v.X, v.Z) + grow));
                        if (outside.Length >= 3)
                            into.Add((outside, material, ground));
                        piece = Clip(mesh, piece, v => plot.Inside(e, v.X, v.Z) + grow);
                    }
                    return piece;
                }
                bool Plotted(int m) => palette.Plots != null && Array.IndexOf(palette.Plots, m) >= 0;
                // A run-in piece maps as its field does, with no natural edges over it. A coal town's waste takes none either: the
                // scrub's and rock's strips would streak it pale. A Plains yard's pale gravel keeps them.
                bool RanIn(int m) => runIn && (m == palette.Scoured || palette.Fields!.Contains(m));
                bool Edged(int m, Ground g) => edges && vent == null && field == Field.None && !RanIn(m) && !Plotted(m) && m != palette.Waste
                    && g is Ground.Sand or Ground.Scrub or Ground.Beach;
                float? lakeTop = palette.Bed >= 0 ? t.Lines?.ShoreTop(mesh.Vertices[corners[0]].X + (MeshMetres / 2f), mesh.Vertices[corners[0]].Z + (MeshMetres / 2f)) : null;
                // The rock's, the scrub's, the beach's and a lake rim's fade, each where it applies to the piece, 0 where not.
                float[] Fades(int m, Ground g) => far ? new float[4] : new[]
                {
                    Edged(m, g) && fall == Vector2.Zero ? t.Profile.GroundEdges.Fade : 0f,
                    Edged(m, g) && g == Ground.Sand ? t.Profile.GroundEdges.Fade : 0f,
                    blend && g is Ground.Sand or Ground.Scrub ? t.Profile.BeachBlend : 0f,
                    lakeTop != null && Soft(m) ? LakeFade : 0f,
                };
                bool Soft(int m) => m == palette.Sand || m == palette.SandBare || m == palette.Scrub || m == palette.ScrubBare;
                if (lakeTop is { } rim)
                {
                    // A lake lies in the river's gravel, bare to its rim. A whole quad is cut as the two triangles it draws.
                    pieces = pieces.SelectMany(p => (p.Piece.SequenceEqual(corners) ? Triangles(corners) : new[] { p.Piece }).Select(q => (Piece: q, p.Material, p.Ground)))
                        .SelectMany(p => !Soft(p.Material) || p.Piece.All(c => mesh.Vertices[c].Y > rim) ? new[] { p }
                        : new[] { (Piece: Cut(mesh, p.Piece, rim, true), Material: palette.Bed, Ground: Ground.Beach), (Piece: Cut(mesh, p.Piece, rim, false), p.Material, p.Ground) })
                        .Where(p => p.Piece.Length >= 3).ToList();
                }
                if (blend)
                {
                    // Land under the beach top is beach, as on a beach quad, where the beach's fade would lie opaque as one row's stripes.
                    float top = t.Profile.BeachTop;
                    pieces = pieces.SelectMany(p => !Soft(p.Material) || p.Piece.All(c => mesh.Vertices[c].Y > top) ? new[] { p }
                        : p.Piece.All(c => mesh.Vertices[c].Y <= top) ? new[] { (p.Piece, Material: palette.Beach, Ground: Ground.Beach) }
                        : new[] { (Piece: Cut(mesh, p.Piece, top, true), Material: palette.Beach, Ground: Ground.Beach), (Piece: Cut(mesh, p.Piece, top, false), p.Material, p.Ground) })
                        .Where(p => p.Piece.Length >= 3).ToList();
                }
                // A road over the rail cuts its ribbon out of the ground, which each piece keeps under the road's picture (AddSurvey).
                foreach (var road in t.RoadsOn(qx, qz))
                {
                    var next = new List<(int[] Piece, int Material, Ground Ground)>();
                    foreach (var p in pieces.SelectMany(p => (p.Piece.SequenceEqual(corners) ? Triangles(corners) : new[] { p.Piece }).Select(q => (Piece: q, p.Material, p.Ground))))
                    {
                        next.Add((Outline(p.Piece, road, 0f, next, p.Material, p.Ground, null), p.Material, p.Ground));
                    }
                    pieces = next.Where(p => p.Piece.Length >= 3).ToList();
                }
                if (t.Fielded && Sides.Where(s => t.TrackAt(qx, qz, s.Dx, s.Dz)).ToArray() is { Length: > 0 } tracked)
                {
                    // Cut where each tracked side's picture ends, and where a junction's picture ends beside its two sides. The cut
                    // keeps a map of its own, since a corner's metres from a side are this quad's.
                    var cuts = tracked.Select(s => (Side: s, Reach: (t.TownRoadAt(qx, qz, s.Dx, s.Dz) != TownWay.None ? TownRoadMetresAcross : TrackMetresAcross) / 2f))
                        .Concat(Junctions(t, qx, qz).SelectMany(j => new (int Dx, int Dz)[] { (j.Sx ? 1 : -1, 0), (0, j.Sz ? 1 : -1) }
                            .Select(s => (Side: s, Reach: (t.TownCorner(qx, qz, j.Sx, j.Sz) ? TownJunctionMetres : JunctionMetres) / 2f))))
                        .Distinct().ToArray();
                    // The road's picture ends at the foot of a trestle.
                    var trestles = tracked.Select(s => t.TrestleAt(qx, qz, s.Dx, s.Dz)).OfType<GeneratedTrestles.Trestle>().ToArray();
                    var from = new Dictionary<int, float[]>();
                    pieces = pieces.SelectMany(p => Ramped(mesh, p.Piece, cuts.Select(k => k.Reach).Concat(trestles.Select(b => b.Half)).ToArray(), from,
                        c => cuts.Select(k => -FromSide(mesh.Vertices[c], origin, k.Side.Dx, k.Side.Dz))
                            .Concat(trestles.Select(b => -b.OffMiddle(new Vector2(mesh.Vertices[c].X, mesh.Vertices[c].Z)))).ToArray())
                        .Select(q => (Piece: q, p.Material, p.Ground))).ToList();
                }
                pieces = pieces.SelectMany(p => Ramped(mesh, p.Piece, Fades(p.Material, p.Ground), ramps, c => new[]
                {
                    FieldMetres(t, mesh.Vertices[c], true), FieldMetres(t, mesh.Vertices[c], false),
                    (t.Profile.BeachTop - mesh.Vertices[c].Y) / Steepness(mesh.Normals[c]),
                    ((lakeTop ?? 0f) - mesh.Vertices[c].Y) / Steepness(mesh.Normals[c]),
                }).Select(q => (Piece: q, p.Material, p.Ground))).ToList();
                // No ground is drawn inside a built bore, so neither it nor its collider blocks the bore.
                if (t.BoreAt(qx, qz) && t.Lines?.Rail is { } bored)
                {
                    pieces = pieces.Where(p => !p.Piece.Any(c => bored.InBore(mesh.Vertices[c]))).ToList();
                }
                foreach (var (piece, pieceMaterial, pieceGround) in pieces)
                {
                    bool ranIn = RanIn(pieceMaterial);
                    bool pieceTurned = ranIn ? t.LotTurnedAt(qx, qz) : turned;
                    // A piece of rock in a fielded quad maps as rock does.
                    bool rocky = pieceGround == Ground.Rock;
                    bool ledge = risers.ContainsKey(piece) || benches.ContainsKey(piece);
                    float pieceRepeat = rocky ? CliffMetresPerRepeat : MetresPerRepeat;
                    // A plot's picture runs its rows along the strip, unmirrored, and its tone darkens it.
                    var plot = Plotted(pieceMaterial) && Middle(mesh, piece) is var pm ? plots!.FirstOrDefault(p => p.Holds(pm.X, pm.Z)) : null;
                    // A steep quad maps on its heading's tilted plane; mapped top-down it streaks down the slope. Turned rock keeps its
                    // beds, and a face's reach its own maps. A portal's cut walls stand steep in gentle quads, so each piece there,
                    // rock and a face's reach too, maps on its own plane.
                    var pieceFall = portalCut ? SteepFall(mesh, piece) : steepFall;
                    bool mapped = !ledge && plot == null && vent == null && painted == null;
                    bool portalSteep = portalCut && pieceFall != Vector2.Zero && mapped;
                    bool quadSteep = !portalCut && pieceFall != Vector2.Zero && mapped && fall == Vector2.Zero && !(rocky && turn != Vector2.Right);
                    bool steep = portalSteep || quadSteep;
                    bool pieceFlipU = !rocky && !steep && plot == null && flipU0, pieceFlipV = !rocky && !steep && plot == null && flipV0;
                    var poly = new GameZPolygon
                    {
                        MaterialIndex = pieceMaterial,
                        UvCoords = new List<Vector2>(piece.Length),
                        VertexColors = new List<Color>(piece.Length),
                        NormalIndices = new List<int>(piece),
                    };
                    foreach (int c in piece)
                    {
                        var v = mesh.Vertices[c];
                        poly.VertexIndices.Add(c);
                        // Ground maps top-down to 45 degrees and on its heading's tilted plane past it, one map per quad. Seams
                        // fall only where the heading or the threshold changes, as the desert's ledges have them, not at every edge.
                        // A turned rock lays its beds along the strike; an unturned one keeps the plain map's bytes.
                        var (rx, rz) = rocky && turn != Vector2.Right ? ((v.X * turn.X) + (v.Z * turn.Y), (v.Z * turn.X) - (v.X * turn.Y)) : (v.X, v.Z);
                        // A road's runs along its length, so its curves and joints show no seam.
                        (rx, rz) = plot is { Road: not null } ? plot.Lane(new Vector2(v.X, v.Z))
                            : plot is { Rows: var r } ? ((v.X * r.X) + (v.Z * r.Y), (v.Z * r.X) - (v.X * r.Y)) : (rx, rz);
                        // A face's ledges map on the plane tilted to face down the flank (RockFace.Map), one per heading.
                        var tilted = ledge ? RockFace.Map(v, fall) : steep ? RockFace.Map(v, pieceFall) : Vector2.Zero;
                        (rx, rz, pieceRepeat) = ledge ? (tilted.X, tilted.Y, LedgeMetresPerRepeat) : steep ? (tilted.X, tilted.Y, pieceRepeat) : (rx, rz, pieceRepeat);
                        float su = (rx / pieceRepeat) + UvOffset.X, sv = (rz / pieceRepeat) + UvOffset.Y;
                        var plain = new Vector2(pieceFlipU ? (2f * edgeU) - su : su, pieceFlipV ? (2f * edgeV) - sv : sv);
                        // A crater mirrors its texture four ways round the vent, (1, 1) there and (0, 0) at the lip's
                        // corners, as C3's volcano1 lays crateredge.
                        poly.UvCoords.Add(vent is { } at ? new Vector2(1f - (MathF.Abs(v.X - at.X) / t.CraterLip), 1f - (MathF.Abs(v.Z - at.Y) / t.CraterLip))
                            : painted?.Invoke(v.X, v.Z) ?? (pieceTurned ? new Vector2(plain.Y, plain.X) : plain));
                        var shade = Shade(t, v, mesh.Normals[c]);
                        shade = plot != null ? new Color(shade.R * plot.Tone.R, shade.G * plot.Tone.G, shade.B * plot.Tone.B) : shade;
                        // A ledge darkens from its lip down to its foot, so the bench above it reads as a step.
                        if (risers.TryGetValue(piece, out int riser))
                        {
                            float along = face!.Along(v.X, v.Z), foot = face.Bottom(riser, along), lip = face.Bottom(riser + 1, along);
                            float lit = 1f - (face.Tune.LipShade * (1f - Math.Clamp((v.Y - foot) / Math.Max(lip - foot, 0.1f), 0f, 1f)));
                            shade = new Color(shade.R * lit, shade.G * lit, shade.B * lit);
                        }
                        poly.VertexColors.Add(shade);
                    }
                    if (!far)
                    {
                        // A plot's ground is worked, so the strip a scrub quad lays over its neighbours' sand is not for it.
                        if (!Plotted(pieceMaterial))
                        {
                            AddEdges(poly, mesh, origin, t, qx, qz, pieceGround, palette);
                        }
                        if (palette.Plots != null)
                        {
                            AddPlotEdges(poly, mesh, plot, pieceMaterial == palette.PlotVerge ? plots : null, palette, fringe);
                        }
                        if (strip.Texture.Length > 0 && pieceGround == Ground.Beach && ground == Ground.Beach)
                        {
                            // C3's palm stand on the sand below its grass: the template stamps the beach's last metres below its top.
                            float top = t.Profile.BeachTop;
                            // Only where a clump noise passes, so palms stand in groups along some stretches, as C3's do.
                            var kept = Keep(Keep(Keep(piece.Select(c => new Corner(mesh.Vertices[c], mesh.Normals[c], 0f)).ToList(), c => top - c.P.Y),
                                c => strip.Metres - ((top - c.P.Y) / Steepness(c.N))), c => t.Noise(c.P.X, c.P.Z, strip.ClumpMetres, 23) - strip.ClumpAbove);
                            Vector2 Uv(Vector3 p) => new(p.X / strip.RepeatMetres, p.Z / strip.RepeatMetres);
                            for (int k = 1; k + 1 < kept.Count; k++)
                            {
                                palms.Add(new ClutterBuilder.TemplateTriangle(palmTexture, kept[0].P, kept[k].P, kept[k + 1].P, Uv(kept[0].P), Uv(kept[k].P), Uv(kept[k + 1].P), owner));
                            }
                        }
                        if (blend && pieceGround is Ground.Sand or Ground.Scrub)
                        {
                            // The beach's edge overlay, opaque on the cut and gone the profile's blend across the slope from it. Read as a
                            // height, a steep shore packed the overlay's patches into a few metres, which drew as a comb.
                            AddFade(poly, mesh, palette.BeachEdge, c => ramps[c][2], t.Profile.BeachBlend);
                        }
                        if (lakeTop != null && Soft(pieceMaterial))
                        {
                            AddFade(poly, mesh, palette.Bank, c => ramps[c][3], LakeFade);
                        }
                        if (benches.TryGetValue(piece, out int bench) && palette.ScrubEdge >= 0)
                        {
                            // Scrub on a bench, thinning to bare rock a metre under the bench's top, so its upper edge is ragged.
                            AddFade(poly, mesh, palette.ScrubEdge, c => face!.BenchTop(bench, face.Along(mesh.Vertices[c].X, mesh.Vertices[c].Z)) - mesh.Vertices[c].Y - 1f, BenchFade, c => RockFace.Map(mesh.Vertices[c], fall).X / (EdgeStripWidths * BenchFade));
                        }
                        if (Edged(pieceMaterial, pieceGround))
                        {
                            float fade = t.Profile.GroundEdges.Fade;
                            // Talus under the rock's fade: thick at a face's foot, gone its reach down the slope.
                            if (palette.Talus >= 0 && face!.RockWithin(qx, qz, 2))
                            {
                                AddScree(poly, mesh, palette.Talus, c => face.Talus(mesh.Vertices[c].X, mesh.Vertices[c].Z), face.Tune.TalusMetres, fall);
                            }
                            // Within a face's reach the cut outline and the talus draw the border. The edge strip smeared there.
                            if (fall == Vector2.Zero)
                            {
                                AddFade(poly, mesh, palette.RockEdge, c => ramps[c][0], fade);
                            }
                            if (pieceGround == Ground.Sand)
                            {
                                AddFade(poly, mesh, palette.ScrubEdge, c => ramps[c][1], fade);
                            }
                        }
                        if (outline && yardEdge >= 0 && pieceMaterial != yard && piece.Max(c => t.YardField(mesh.Vertices[c].X, mesh.Vertices[c].Z, qx, qz)) > CutSlack - YardEdgeMetres)
                        {
                            // Over the natural edges and under the tracks, which run along a yard's side; a piece past its reach takes none.
                            AddFade(poly, mesh, yardEdge, c => t.YardField(mesh.Vertices[c].X, mesh.Vertices[c].Z, qx, qz), YardEdgeMetres);
                        }
                        if (rings != null && palette.WasteEdge >= 0 && pieceMaterial != palette.Waste)
                        {
                            // The waste's frayed edge round a heap, opaque on the waste's cut. Its u runs along whichever world
                            // diagonal lies nearer the foot here, so no stretch of the ring reads one texel.
                            var (crestA, crestB) = (rings[0].A, rings[0].B);
                            var m2 = new Vector2(middle.X, middle.Z);
                            float onCrest = crestA == crestB ? 0f : Math.Clamp((m2 - crestA).Dot(crestB - crestA) / (crestB - crestA).LengthSquared(), 0f, 1f);
                            var round = m2 - crestA.Lerp(crestB, onCrest);
                            float sign = MathF.Abs(round.X + round.Y) > MathF.Abs(round.X - round.Y) ? -1f : 1f;
                            AddFade(poly, mesh, palette.WasteEdge, c => Ring(mesh.Vertices[c]), YardEdgeMetres, c => (mesh.Vertices[c].X + (sign * mesh.Vertices[c].Z)) / MeshMetres);
                        }
                    }
                    AddSurvey(poly, mesh, origin, t, qx, qz, palette);
                    AddRoads(poly, mesh, t, qx, qz, palette);
                    foreach (var (paint, uv) in paints?.Where(p => p.Paint.Overlay && painted != null) ?? Enumerable.Empty<(SeamTiles.TilePaint, Func<float, float, Vector2>)>())
                    {
                        (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass
                        {
                            MaterialIndex = palette.Paints[paint.Texture],
                            UvCoords = piece.Select(c => uv(mesh.Vertices[c].X, mesh.Vertices[c].Z)).ToList(),
                        });
                    }
                    mesh.Polygons.Add(poly);
                }
                if (palette.Bed >= 0)
                {
                    // A track's ruts cross the bed too, the water over them. The town road's gravel is washed out there past its trestle.
                    var fords = Sides.Where(s => t.TrackAt(qx, qz, s.Dx, s.Dz)).ToArray();
                    t.Lines!.AddBed(mesh, corners.Select(c => mesh.Vertices[c]).ToArray(), corners.Select(c => mesh.Normals[c]).ToArray(), (v, n) => Shade(t, v, n),
                        palette.Bed, palette.Bank, Array.ConvertAll(fords, s => (Func<Vector3, float>)(v => FromSide(v, origin, s.Dx, s.Dz) - (TrackMetresAcross / 2f))),
                        poly =>
                        {
                            foreach (var (dx, dz) in fords.Where(s => !Carried(poly, mesh, t.TrestleAt(qx, qz, s.Dx, s.Dz))))
                                AddTrack(poly, mesh, origin, palette.TrackEdge, TrackMetresAcross, dx, dz);
                        });
                }
                // A shore quad dips under the sea, which covers it, so the water's edge follows the slope.
                if (shore)
                {
                    mesh.Polygons.Add(WaterQuad(mesh, corners, t, palette, sea));
                    AddSurf(mesh, corners, t, palette);
                    AddReef(mesh, corners, t, palette);
                }
            }
        }

        return mesh;
    }


    // A quad's two triangles, split low corner to high as HeightAt reads it.
    private static int[][] Triangles(int[] corners) =>
        new[] { new[] { corners[0], corners[1], corners[2] }, new[] { corners[0], corners[2], corners[3] } };

    // The part of a convex piece at or below (or above) `level`, its corners new vertices, empty where none is.
    private static int[] Cut(GameZMesh mesh, int[] piece, float level, bool below)
    {
        var kept = Keep(piece.Select(c => new Corner(mesh.Vertices[c], mesh.Normals[c], 0f)).ToList(), c => below ? level - c.P.Y : c.P.Y - level);
        if (kept.Count < 3)
        {
            return Array.Empty<int>();
        }
        var cut = new int[kept.Count];
        for (int k = 0; k < kept.Count; k++)
        {
            // A cut corner lands on the level up to rounding, which must not cross it.
            mesh.Vertices.Add(kept[k].P with { Y = below ? Math.Min(kept[k].P.Y, level) : Math.Max(kept[k].P.Y, level) });
            mesh.Normals.Add(kept[k].N);
            cut[k] = mesh.Vertices.Count - 1;
        }
        return cut;
    }

    // An edge overlay over a piece beside another ground: opaque where `field` (of a vertex) reaches 0, gone at -`fade`.
    // U runs along whichever world diagonal lies nearer the edge here, at a mesh quad a repeat. One fixed diagonal read
    // one texel column along an edge parallel to the other, which drew streaks. A 64 m repeat keeps the patches round.
    private static void AddFade(GameZPolygon poly, GameZMesh mesh, int material, Func<int, float> field, float fade, Func<int, float>? along = null)
    {
        var values = fade > 0f ? poly.VertexIndices.Select(field).ToList() : null;
        if (values == null || values.Max() <= -fade)
        {
            return;
        }
        float sign = along == null ? AcrossSign(mesh, poly.VertexIndices, values) : 1f;
        var uv = poly.VertexIndices.Select((c, k) => new Vector2(along?.Invoke(c) ?? ((mesh.Vertices[c].X + (sign * mesh.Vertices[c].Z)) / MeshMetres), Math.Clamp(1f + (values[k] / fade), 0f, 1f))).ToList();
        (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = material, UvCoords = uv });
    }

    // The z sign of the diagonal a fade's u runs along, the one across the values' climb. It reads the piece's largest fan
    // triangle, since a cut repeats a corner lying on its line and a smaller triangle can be degenerate.
    private static float AcrossSign(GameZMesh mesh, IReadOnlyList<int> piece, IReadOnlyList<float> values)
    {
        Vector3 a = mesh.Vertices[piece[0]];
        float sign = 1f, best = 1e-3f;
        for (int k = 1; k + 1 < piece.Count; k++)
        {
            Vector3 b = mesh.Vertices[piece[k]], c = mesh.Vertices[piece[k + 1]];
            float ax = b.X - a.X, az = b.Z - a.Z, bx = c.X - a.X, bz = c.Z - a.Z, det = (ax * bz) - (az * bx);
            if (MathF.Abs(det) < best)
            {
                continue;
            }
            best = MathF.Abs(det);
            float du = values[k] - values[0], dv = values[k + 1] - values[0];
            float gx = ((du * bz) - (dv * az)) / det, gz = ((dv * ax) - (du * bx)) / det;
            sign = MathF.Abs(gx + gz) > MathF.Abs(gx - gz) ? -1f : 1f;
        }
        return sign;
    }

    // A piece cut where each of its fades begins and ends, so each part's ramp is linear and none is clamped at a corner.
    // A clamped corner held one row of the edge picture over a whole triangle, which drew as blades on flat ground. A cut
    // corner's values are its edge's ends' interpolated, as the renderer would; `values` reads a corner not yet in `at`.
    private static IEnumerable<int[]> Ramped(GameZMesh mesh, int[] piece, float[] fades, Dictionary<int, float[]> at, Func<int, float[]> values)
    {
        if (fades.All(f => f <= 0f))
        {
            return new[] { piece };
        }
        foreach (int c in piece)
        {
            at.TryAdd(c, values(c));
        }
        IEnumerable<int[]> parts = new[] { piece };
        for (int k = 0; k < fades.Length; k++)
        {
            foreach (float level in fades[k] > 0f ? new[] { -fades[k], 0f } : Array.Empty<float>())
            {
                int key = k;
                parts = parts.SelectMany(p => Ramp(mesh, p, at, key, level)).ToList();
            }
        }
        return parts;
    }

    // A piece cut in two where value `k` crosses `level`. The corners on the line are shared and hold the level exactly, so
    // the far half fades to nothing. A polygon is fanned first: its corners' values need not lie on one plane.
    private static IEnumerable<int[]> Ramp(GameZMesh mesh, int[] piece, Dictionary<int, float[]> at, int k, float level)
    {
        var d = piece.Select(c => at[c][k] - level).ToArray();
        if (d.Min() >= 0f || d.Max() <= 0f)
        {
            return new[] { piece };
        }
        if (piece.Length > 3)
        {
            return Enumerable.Range(1, piece.Length - 2).SelectMany(f => Ramp(mesh, new[] { piece[0], piece[f], piece[f + 1] }, at, k, level)).ToList();
        }
        var (high, low) = (new List<int>(), new List<int>());
        for (int e = 0; e < piece.Length; e++)
        {
            int p = piece[e], q = piece[(e + 1) % piece.Length];
            float dp = d[e], dq = d[(e + 1) % piece.Length];
            if (dp >= 0f)
            {
                high.Add(p);
            }
            if (dp <= 0f)
            {
                low.Add(p);
            }
            if ((dp > 0f && dq < 0f) || (dp < 0f && dq > 0f))
            {
                float s = dp / (dp - dq);
                mesh.Vertices.Add(mesh.Vertices[p].Lerp(mesh.Vertices[q], s));
                mesh.Normals.Add(mesh.Normals[p].Lerp(mesh.Normals[q], s).Normalized());
                int cut = mesh.Vertices.Count - 1;
                at[cut] = at[p].Zip(at[q], (a, b) => Mathf.Lerp(a, b, s)).ToArray();
                at[cut][k] = level;
                high.Add(cut);
                low.Add(cut);
            }
        }
        return new[] { high.ToArray(), low.ToArray() }.Where(h => h.Length >= 3);
    }

    // A face's fringe as a tiling picture on the face's tilted map at the rock's repeat, so nothing stretches. Its
    // fade rides as vertex alpha over the picture's soft alpha, blended. A corner is whole to three quarters of the reach.
    // A mesh quad (64 m) is wider than the reach, so the fade runs across the next triangle (appalachia_scree.py).
    private static void AddScree(GameZPolygon poly, GameZMesh mesh, int material, Func<int, float> field, float fade, Vector2 fall)
    {
        var alphas = poly.VertexIndices.Select(c => Math.Clamp(4f * (1f + (field(c) / fade)), 0f, 1f)).ToList();
        if (alphas.Max() <= 0f)
        {
            return;
        }
        var uv = poly.VertexIndices.Select(c => (RockFace.Map(mesh.Vertices[c], fall) / LedgeMetresPerRepeat) + UvOffset).ToList();
        (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = material, UvCoords = uv, Alphas = alphas });
    }

    // An edge field as metres off its contour. A fade in field units packed or stretched the overlay's patches with the
    // field's slope, which drew as a comb. It reads a triangle's diagonal past the fade, so Ramped
    // cuts where the fade ends. Held at the fade, a far corner spread a sliver of the ramp over the whole triangle.
    private static float FieldMetres(Grid t, Vector3 v, bool rock) =>
        t.EdgeMetres(v.X, v.Z, rock, t.Profile.GroundEdges.Fade + (1.5f * MeshMetres));

    // The world axis a quad or piece steeper than 45 degrees faces down, from its corners' plane; zero on gentler ground. Past
    // 45 degrees the top-down map stretches over root 2 times without bound, the tilted plane (RockFace.Map) about 2.
    private static Vector2 SteepFall(GameZMesh mesh, int[] corners)
    {
        // About the first corner, as products of world coordinates lose the quad's metres in float rounding.
        Vector3 Edge(int k) => mesh.Vertices[corners[k]] - mesh.Vertices[corners[0]];
        var n = Vector3.Zero;
        for (int k = 1; k + 1 < corners.Length; k++)
        {
            n += Edge(k).Cross(Edge(k + 1));
        }
        n = n.Y < 0f ? -n : n;
        return n.Y >= MathF.Sqrt((n.X * n.X) + (n.Z * n.Z)) ? Vector2.Zero
            : MathF.Abs(n.X) >= MathF.Abs(n.Z) ? new Vector2(MathF.Sign(n.X), 0f) : new Vector2(0f, MathF.Sign(n.Z));
    }

    // A blended beach's piece inside the rock's field is rock there, where the rock's strip would lie opaque: one row of its
    // picture, as stripes. A piece wholly on one side is kept whole.
    private static (int[] Piece, int Material, Ground Ground)[] RockOnBeach(GameZMesh mesh, Grid t, int[] piece, int material, Palette palette)
    {
        float Rock(Vector3 v) => t.RockField(v.X, v.Z);
        var inside = piece.Select(c => Rock(mesh.Vertices[c]) >= 0f).ToList();
        return inside.All(i => !i) ? new[] { (piece, material, Ground.Beach) }
            : inside.All(i => i) ? new[] { (piece, palette.Rock, Ground.Rock) }
            : new[] { (Split(mesh, piece, Rock), palette.Rock, Ground.Rock), (Split(mesh, piece, v => -Rock(v)), material, Ground.Beach) };
    }

    // The ground's rise per metre across it at a normal, held above a fiftieth so flat ground does not divide by 0.
    private static float Steepness(Vector3 normal) =>
        Math.Max(MathF.Sqrt(Math.Max(1f - (normal.Y * normal.Y), 0f)) / Math.Max(normal.Y, 0.05f), 0.02f);

    // A natural ground's piece cut three ways along the grid's edge fields. Rock takes its field's 0 and above, then scrub
    // or sand. Empty pieces are dropped by the caller.
    private static (int[] Piece, int Material, Ground Ground)[] Natural(GameZMesh mesh, Grid t, int[] piece, bool bare, Palette palette)
    {
        float Rock(Vector3 v) => t.RockField(v.X, v.Z);
        float Scrub(Vector3 v) => t.EdgeField(v.X, v.Z, false);
        var soft = Split(mesh, piece, v => -Rock(v));
        return new[]
        {
            (Split(mesh, piece, Rock), palette.Rock, Ground.Rock),
            (Split(mesh, soft, Scrub), bare ? palette.ScrubBare : palette.Scrub, Ground.Scrub),
            (Split(mesh, soft, v => -Scrub(v)), bare ? palette.SandBare : palette.Sand, Ground.Sand),
        };
    }

    // A quad's two triangles cut into triangles `metres` a side, each inside one of them, so the ground keeps its shape.
    // A lattice corner stands on the quad's triangle under it, its normal mixed from the corners' as its height is. On a
    // spoil heap's quad it stands on the heap instead, as the grid's height reads it, its normal across its neighbours.
    private static int[][] Finer(GameZMesh mesh, int[] corners, float metres, Grid? heap = null)
    {
        int n = Math.Max(1, (int)MathF.Round(MeshMetres / metres)), side = n + 1;
        Vector3 P(int k) => mesh.Vertices[corners[k]];
        Vector3 N(int k) => mesh.Normals[corners[k]];
        var at = new int[side * side];
        for (int b = 0; b <= n; b++)
        {
            for (int a = 0; a <= n; a++)
            {
                float fu = (float)a / n, fv = (float)b / n;
                // Corners 0, 1, 2, 3 are (x0, z0), (x0, z1), (x1, z1), (x1, z0), split along 0 to 2 as Triangles splits.
                var (p, nn) = fv >= fu
                    ? (P(0) + (fu * (P(2) - P(1))) + (fv * (P(1) - P(0))), N(0) + (fu * (N(2) - N(1))) + (fv * (N(1) - N(0))))
                    : (P(0) + (fu * (P(3) - P(0))) + (fv * (P(2) - P(3))), N(0) + (fu * (N(3) - N(0))) + (fv * (N(2) - N(3))));
                if (heap != null)
                {
                    float H(float dx, float dz) => heap.HeightAt(p.X + dx, p.Z + dz);
                    p.Y = H(0f, 0f);
                    nn = new Vector3((H(-metres, 0f) - H(metres, 0f)) / (2f * metres), 1f, (H(0f, -metres) - H(0f, metres)) / (2f * metres));
                }
                mesh.Vertices.Add(p);
                mesh.Normals.Add(nn.Normalized());
                at[(b * side) + a] = mesh.Vertices.Count - 1;
            }
        }
        var parts = new int[2 * n * n][];
        for (int b = 0; b < n; b++)
        {
            for (int a = 0; a < n; a++)
            {
                int c0 = at[(b * side) + a], c1 = at[((b + 1) * side) + a], c2 = at[((b + 1) * side) + a + 1], c3 = at[(b * side) + a + 1];
                parts[2 * ((b * n) + a)] = new[] { c0, c1, c2 };
                parts[(2 * ((b * n) + a)) + 1] = new[] { c0, c2, c3 };
            }
        }
        return parts;
    }

    // A face's rock piece cut into ledges. It is cut into spans along the strike first, where every tier's bottom and bench
    // top are planes (RockFace.Bottom), so each cut is straight. Then each tier that reaches the span is cut out, and a
    // narrow bench below its bench top draws rock under a scrub edge. Risers tilt steeper, so the light finds the steps.
    private static (int[] Piece, int Material, Ground Ground)[] Ledges(GameZMesh mesh, RockFace face, int[] piece, Palette palette,
        Dictionary<int[], int> risers, Dictionary<int[], int> benches)
    {
        var f = face.Tune;
        var cut = new List<(int[] Piece, int Material, Ground Ground)>();
        float Along(Vector3 v) => face.Along(v.X, v.Z);
        float first = piece.Min(c => Along(mesh.Vertices[c])), last = piece.Max(c => Along(mesh.Vertices[c]));
        for (int i = (int)MathF.Floor(first / face.Span); i * face.Span < last; i++)
        {
            float a = i * face.Span, b = a + face.Span;
            var span = Clip(mesh, Clip(mesh, piece, v => Along(v) - a), v => b - Along(v));
            if (span.Length < 3)
            {
                continue;
            }
            float low = span.Min(c => mesh.Vertices[c].Y), high = span.Max(c => mesh.Vertices[c].Y);
            for (int n = face.TierBelow(low); n <= face.TierAbove(high); n++)
            {
                int k = n;
                var tier = Clip(mesh, Clip(mesh, span, v => v.Y - face.Bottom(k, Along(v))), v => face.Bottom(k + 1, Along(v)) - v.Y);
                if (tier.Length < 3)
                {
                    continue;
                }
                var rise = Tilt(mesh, Clip(mesh, tier, v => v.Y - face.BenchTop(k, Along(v))), 1f - f.LipTilt);
                var shelf = Clip(mesh, tier, v => face.BenchTop(k, Along(v)) - v.Y);
                if (rise.Length >= 3)
                {
                    risers[rise] = k;
                    cut.Add((rise, palette.Rock, Ground.Rock));
                }
                if (shelf.Length >= 3)
                {
                    benches[shelf] = k;
                    cut.Add((shelf, palette.Rock, Ground.Rock));
                }
            }
        }
        return cut.ToArray();
    }

    // The part of a convex piece where `value` is 0 or above: the piece itself where it all is, none where none is.
    private static int[] Clip(GameZMesh mesh, int[] piece, Func<Vector3, float> value)
    {
        if (piece.Length < 3)
        {
            return piece;
        }
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (int c in piece)
        {
            float v = value(mesh.Vertices[c]);
            (lo, hi) = (Math.Min(lo, v), Math.Max(hi, v));
        }
        return hi <= 0f ? Array.Empty<int>() : lo >= 0f ? piece : Split(mesh, piece, value);
    }

    // A portal quad's piece cut where each face's ground steps up behind the headwall (GeneratedRail.StepBehind), each side's new
    // corners on its own side's ground. An upright skirt facing the cutting closes the step, except across the bore.
    private static IEnumerable<int[]> Stepped(GameZMesh mesh, Grid t, int[] piece)
    {
        var parts = new List<int[]> { piece };
        foreach (var (at, inward, _, _) in t.Lines!.Rail!.Faces)
        {
            float S(Vector3 v) => (new Vector2(v.X, v.Z) - at).Dot(inward) - GeneratedRail.StepBehind;
            float C(Vector3 v) => (new Vector2(v.X, v.Z) - at).Cross(inward);
            var next = new List<int[]>();
            foreach (var p in parts)
            {
                var values = p.Select(c => S(mesh.Vertices[c])).ToList();
                // Past 80 m to the side the hill has long met the plain ground, so no step stands there.
                if (values.Min() >= 0f || values.Max() <= 0f || p.All(c => MathF.Abs(C(mesh.Vertices[c])) > 80f))
                {
                    next.Add(p);
                    continue;
                }
                var back = Split(mesh, p, S);
                var front = Split(mesh, p, v => -S(v));
                List<Vector3> OnStep(int[] part, float side)
                {
                    var on = new List<Vector3>();
                    foreach (int c in part.Where(c => MathF.Abs(S(mesh.Vertices[c])) < 1e-3f))
                    {
                        var v = mesh.Vertices[c];
                        v.Y = t.PortalHeightAt(v.X + (side * inward.X), v.Z + (side * inward.Y));
                        mesh.Vertices[c] = v;
                        on.Add(v);
                    }
                    return on;
                }
                var (lo, hi) = (OnStep(front, -0.01f), OnStep(back, 0.01f));
                next.AddRange(new[] { back, front }.Where(q => q.Length >= 3));
                if (lo.Count == 2 && hi.Count == 2 && Skirt(lo, hi) is { } skirt)
                {
                    next.Add(skirt);
                }
            }
            parts = next;

            // The step's upright between the front's edge `lo` and the back's `hi`, the bore's width left open.
            int[]? Skirt(List<Vector3> lo, List<Vector3> hi)
            {
                // Pair each low corner with the high one over it.
                if ((new Vector2(lo[0].X, lo[0].Z) - new Vector2(hi[0].X, hi[0].Z)).LengthSquared() > 1e-4f)
                {
                    (hi[0], hi[1]) = (hi[1], hi[0]);
                }
                float c0 = C(lo[0]), c1 = C(lo[1]), open = GeneratedRail.BoreHalf;
                if ((MathF.Abs(c0) < open && MathF.Abs(c1) < open) || MathF.Sign(c0) != MathF.Sign(c1) || MathF.Max(hi[0].Y - lo[0].Y, hi[1].Y - lo[1].Y) < 0.01f)
                {
                    return null;
                }
                // Clip the end inside the bore's width back to its side.
                for (int k = 0; k < 2; k++)
                {
                    float ck = k == 0 ? c0 : c1, co = k == 0 ? c1 : c0;
                    if (MathF.Abs(ck) < open)
                    {
                        float f = (MathF.Abs(co) - open) / (MathF.Abs(co) - MathF.Abs(ck));
                        lo[k] = lo[1 - k] + (f * (lo[k] - lo[1 - k]));
                        hi[k] = hi[1 - k] + (f * (hi[k] - hi[1 - k]));
                    }
                }
                var facing = new Vector3(-inward.X, 0f, -inward.Y);
                var ring = new List<Vector3> { lo[0], lo[1] };
                ring.AddRange(new[] { hi[1], hi[0] }.Where((h, k) => h.Y - lo[1 - k].Y > 0.01f));
                if ((lo[1] - lo[0]).Cross(Vector3.Up).Dot(facing) < 0f)
                {
                    ring.Reverse();
                }
                var own = new int[ring.Count];
                for (int k = 0; k < ring.Count; k++)
                {
                    mesh.Vertices.Add(ring[k]);
                    mesh.Normals.Add(facing);
                    own[k] = mesh.Vertices.Count - 1;
                }
                return own.Length >= 3 ? own : null;
            }
        }
        return parts;
    }

    // A copy of a piece on vertices of its own, normals steepened: their up part scaled by `up`, then made unit. Its own
    // vertices, since a piece shares the grid's and the lattice's with its neighbours, which would tilt again per piece.
    private static int[] Tilt(GameZMesh mesh, int[] piece, float up)
    {
        var own = new int[piece.Length];
        for (int k = 0; k < piece.Length; k++)
        {
            var n = mesh.Normals[piece[k]];
            mesh.Vertices.Add(mesh.Vertices[piece[k]]);
            mesh.Normals.Add(new Vector3(n.X, n.Y * up, n.Z).Normalized());
            own[k] = mesh.Vertices.Count - 1;
        }
        return own;
    }

    // A convex piece cut in two where `value` changes sign; a piece wholly on one side comes back as it is, no vertices added.
    private static IEnumerable<int[]> CutBy(GameZMesh mesh, int[] piece, Func<Vector3, float> value)
    {
        var values = piece.Select(c => value(mesh.Vertices[c])).ToList();
        return values.Min() >= 0f || values.Max() <= 0f ? new[] { piece }
            : new[] { Split(mesh, piece, value), Split(mesh, piece, v => -value(v)) }.Where(p => p.Length >= 3);
    }

    // Pieces cut along each line in turn, a quad still whole split into its triangles first. A piece `reaches` turns
    // away stays whole.
    private static List<(int[] Piece, int Material, Ground Ground)> CutAlong(GameZMesh mesh, IEnumerable<(int[] Piece, int Material, Ground Ground)> pieces, int[] corners,
        IEnumerable<Func<Vector3, float>> lines, Func<int[], bool>? reaches = null)
    {
        var cut = pieces.SelectMany(p => (p.Piece.SequenceEqual(corners) ? Triangles(corners) : new[] { p.Piece }).Select(q => (Piece: q, p.Material, p.Ground))).ToList();
        foreach (var line in lines)
        {
            cut = cut.SelectMany(p => (reaches == null || reaches(p.Piece) ? CutBy(mesh, p.Piece, line) : new[] { p.Piece }).Select(q => (Piece: q, p.Material, p.Ground))).ToList();
        }
        return cut;
    }

    // Whether a piece's face tilts more than about 40 degrees from level.
    private static bool Steep(GameZMesh mesh, int[] piece)
    {
        var (a, b, c) = (mesh.Vertices[piece[0]], mesh.Vertices[piece[1]], mesh.Vertices[piece[2]]);
        return MathF.Abs((b - a).Cross(c - a).Normalized().Y) < 0.75f;
    }

    // A piece's middle, the mean of its corners.
    private static Vector3 Middle(GameZMesh mesh, int[] piece) => piece.Aggregate(Vector3.Zero, (s, c) => s + mesh.Vertices[c]) / piece.Length;

    // The part of a convex piece where `value` is 0 or above, its corners new vertices, empty where none is.
    private static int[] Split(GameZMesh mesh, int[] piece, Func<Vector3, float> value)
    {
        var kept = Keep(piece.Select(c => new Corner(mesh.Vertices[c], mesh.Normals[c], 0f)).ToList(), c => value(c.P));
        if (kept.Count < 3)
        {
            return Array.Empty<int>();
        }
        var cut = new int[kept.Count];
        for (int k = 0; k < kept.Count; k++)
        {
            mesh.Vertices.Add(kept[k].P);
            mesh.Normals.Add(kept[k].N);
            cut[k] = mesh.Vertices.Count - 1;
        }
        return cut;
    }

    // The reef's surf and its lagoon's shallows over a sea quad, flat at y = 0 as the surf ring lies (PLAN-generated-biomes B11).
    // Each of SurfCuts x SurfCuts parts is cut to the sea, then to the surf's band each side of the reef line or the lagoon.
    private static void AddReef(GameZMesh mesh, int[] corners, Grid t, Palette palette)
    {
        var r = t.Profile.Reefs;
        if (r.Metres <= 0f || (palette.Surf < 0 && palette.Shallows < 0))
        {
            return;
        }
        var low = mesh.Vertices[corners[0]];
        float fine = MeshMetres / SurfCuts;
        var d = new float[SurfCuts + 1, SurfCuts + 1];
        float most = float.MinValue;
        for (int b = 0; b <= SurfCuts; b++)
        {
            for (int a = 0; a <= SurfCuts; a++)
            {
                d[a, b] = t.ReefDistance(low.X + (a * fine), low.Z + (b * fine));
                most = Math.Max(most, d[a, b]);
            }
        }
        if (most < -r.SurfMetres)
        {
            return;
        }
        for (int b = 0; b < SurfCuts; b++)
        {
            for (int a = 0; a < SurfCuts; a++)
            {
                // The ground's height rides in Y while cutting, so the parts keep to the sea.
                var part = new List<Corner>(4);
                foreach (var (da, db) in new[] { (0, 0), (0, 1), (1, 1), (1, 0) })
                {
                    float x = low.X + ((a + da) * fine), z = low.Z + ((b + db) * fine);
                    part.Add(new Corner(new Vector3(x, t.HeightAt(x, z), z), Vector3.Up, d[a + da, b + db]));
                }
                var wet = Keep(part, c => -c.P.Y);
                if (wet.Count < 3)
                {
                    continue;
                }
                if (palette.Shallows >= 0)
                {
                    AddFlat(mesh, Keep(wet, c => c.D), palette.Shallows, 1, palette.ShallowsTint, c => new Vector2(ShallowsU(r, c.D), (c.P.X + c.P.Z) / r.ShallowsMetres));
                }
                if (palette.Surf >= 0 && r.SurfMetres > 0f)
                {
                    // Mirrored across the reef line, the foam at its middle and open water each side.
                    foreach (float side in new[] { 1f, -1f })
                    {
                        var band = Keep(Keep(wet, c => side * c.D), c => r.SurfMetres - (side * c.D));
                        AddFlat(mesh, band, palette.Surf, 2, palette.SurfTint, c => new Vector2(r.SurfU * (1f - (MathF.Abs(c.D) / r.SurfMetres)), (c.P.X + c.P.Z) / t.Profile.Surf.AlongMetres));
                    }
                }
            }
        }
    }

    // A lagoon's shallows U: fading in from the reef line's water edge, then rippling across the texture's opaque middle.
    private static float ShallowsU(BiomeProfile.ReefTune r, float reach)
    {
        if (reach < r.FadeMetres)
        {
            return 0.05f + (0.3f * reach / r.FadeMetres);
        }
        float s = ((reach - r.FadeMetres) / r.ShallowsMetres) + 1f;
        return 0.5f + (0.15f * ((2f * MathF.Abs((s % 2f) - 1f)) - 1f));
    }

    // A flat polygon at y = 0 over a cut part, drawn at a priority over the sea.
    private static void AddFlat(GameZMesh mesh, List<Corner> kept, int material, int priority, Color tint, Func<Corner, Vector2> uv)
    {
        if (kept.Count < 3)
        {
            return;
        }
        var poly = new GameZPolygon
        {
            MaterialIndex = material,
            Priority = priority,
            UvCoords = new List<Vector2>(kept.Count),
            VertexColors = new List<Color>(kept.Count),
            NormalIndices = new List<int>(kept.Count),
        };
        foreach (var c in kept)
        {
            mesh.Vertices.Add(c.P with { Y = 0f });
            mesh.Normals.Add(Vector3.Up);
            poly.VertexIndices.Add(mesh.Vertices.Count - 1);
            poly.NormalIndices.Add(mesh.Vertices.Count - 1);
            poly.UvCoords.Add(uv(c));
            poly.VertexColors.Add(tint);
        }
        mesh.Polygons.Add(poly);
    }

    // The quad's land above the sea: each of its two triangles (split low corner to high, as HeightAt reads it) cut
    // at y = 0. Land left under the water read as shore to the ocean mask, which held the waves off it.
    private static IEnumerable<int[]> AboveSea(GameZMesh mesh, int[] corners)
    {
        foreach (var tri in new[] { new[] { corners[0], corners[1], corners[2] }, new[] { corners[0], corners[2], corners[3] } })
        {
            var kept = Keep(tri.Select(c => new Corner(mesh.Vertices[c], mesh.Normals[c], 0f)).ToList(), c => c.P.Y);
            if (kept.Count < 3)
            {
                continue;
            }
            var piece = new int[kept.Count];
            for (int k = 0; k < kept.Count; k++)
            {
                // A cut corner lands on y = 0 up to rounding, which must not dip it under the sea.
                mesh.Vertices.Add(kept[k].P with { Y = Math.Max(kept[k].P.Y, 0f) });
                mesh.Normals.Add(kept[k].N);
                piece[k] = mesh.Vertices.Count - 1;
            }
            yield return piece;
        }
    }

    // The surf ring over a sea quad within the profile's ring metres of the waterline, at sea level as C2 lays its srf ring.
    // U runs from the profile's shore U at the waterline to its sea U at the ring's seaward edge (srf0001's 0 to 1). Each of
    // SurfCuts x SurfCuts parts reads it off its own corners. Under the land U runs on past the shore U, so the coverage stays full against it. The Enhanced
    // ocean breaks its surf over that coverage.
    private static void AddSurf(GameZMesh mesh, int[] corners, Grid t, Palette palette)
    {
        if (palette.Surf < 0)
        {
            return;
        }
        // Read per 64 m corner, the ring ran straight across a cove's mouth: the distance there peaks inside the quad.
        var surf = t.Profile.Surf;
        var low = mesh.Vertices[corners[0]];
        float fine = MeshMetres / SurfCuts;
        // With no waterline in reach, each corner read below would be float.MaxValue under the sea; one scan skips the four.
        float far = low.X + (SurfCuts * fine), farZ = low.Z + (SurfCuts * fine);
        if (t.NoWaterlineNear(low.X, low.Z, far, farZ) && t.HeightAt(low.X, low.Z) < 0f && t.HeightAt(far, low.Z) < 0f
            && t.HeightAt(low.X, farZ) < 0f && t.HeightAt(far, farZ) < 0f)
        {
            return;
        }
        var d = new float[SurfCuts + 1, SurfCuts + 1];
        foreach (var (a, b) in new[] { (0, 0), (SurfCuts, 0), (0, SurfCuts), (SurfCuts, SurfCuts) })
        {
            d[a, b] = t.ShoreDistance(low.X + (a * fine), low.Z + (b * fine));
        }
        // Every point of the quad lies within half its diagonal of a corner, so none comes near the waterline.
        if (Math.Min(Math.Min(d[0, 0], d[SurfCuts, 0]), Math.Min(d[0, SurfCuts], d[SurfCuts, SurfCuts])) > surf.RingMetres + (MeshMetres * 0.7072f))
        {
            return;
        }
        for (int b = 0; b <= SurfCuts; b++)
        {
            for (int a = 0; a <= SurfCuts; a++)
            {
                d[a, b] = t.ShoreDistance(low.X + (a * fine), low.Z + (b * fine));
            }
        }
        for (int b = 0; b < SurfCuts; b++)
        {
            for (int a = 0; a < SurfCuts; a++)
            {
                var ring = new List<Corner>(4);
                foreach (var (da, db) in new[] { (0, 0), (0, 1), (1, 1), (1, 0) })
                {
                    ring.Add(new Corner(new Vector3(low.X + ((a + da) * fine), 0f, low.Z + ((b + db) * fine)), Vector3.Up, d[a + da, b + db]));
                }
                var kept = Keep(ring, c => surf.RingMetres - c.D);
                // A part deep under the land draws nothing: the ocean's filter reads the coverage a texel or two inland.
                if (kept.Count < 3 || ring.All(c => c.D < -SurfUnderLandMetres))
                {
                    continue;
                }
                var poly = new GameZPolygon
                {
                    MaterialIndex = palette.Surf,
                    Priority = 1,
                    UvCoords = new List<Vector2>(kept.Count),
                    VertexColors = new List<Color>(kept.Count),
                    NormalIndices = new List<int>(kept.Count),
                };
                foreach (var c in kept)
                {
                    mesh.Vertices.Add(c.P);
                    mesh.Normals.Add(Vector3.Up);
                    poly.VertexIndices.Add(mesh.Vertices.Count - 1);
                    poly.NormalIndices.Add(mesh.Vertices.Count - 1);
                    // Less (0 - shore U), not plus shore U: adding a zero turns a -0 U at the waterline into +0.
                    poly.UvCoords.Add(new Vector2((c.D / surf.RingMetres * (surf.SeaU - surf.ShoreU)) - (0f - surf.ShoreU), (c.P.X + c.P.Z) / surf.AlongMetres));
                    poly.VertexColors.Add(palette.SurfTint);
                }
                mesh.Polygons.Add(poly);
            }
        }
    }

    // The part of a convex polygon where value is 0 or above, a corner cut along each edge crossing 0.
    private static List<Corner> Keep(List<Corner> poly, Func<Corner, float> value)
    {
        var kept = new List<Corner>(poly.Count + 1);
        for (int k = 0; k < poly.Count; k++)
        {
            var (p, q) = (poly[k], poly[(k + 1) % poly.Count]);
            float vp = value(p), vq = value(q);
            if (vp >= 0f)
            {
                kept.Add(p);
            }
            if ((vp >= 0f) != (vq >= 0f))
            {
                float s = vp / (vp - vq);
                kept.Add(new Corner(p.P.Lerp(q.P, s), p.N.Lerp(q.N, s).Normalized(), Mathf.Lerp(p.D, q.D, s)));
            }
        }
        return kept;
    }

    // A sea quad as C2's own sea sheet draws: flat at y = 0 over the floor, at C2's repeat and tint,
    // unshaded. The Enhanced ocean takes it for the sea-level sheet it replaces.
    private static GameZPolygon WaterQuad(GameZMesh mesh, int[] corners, Grid t, Palette palette, Dictionary<int, int> sea)
    {
        var poly = new GameZPolygon
        {
            MaterialIndex = palette.Water,
            UvCoords = new List<Vector2>(4),
            VertexColors = new List<Color>(4),
            NormalIndices = new List<int>(4),
        };
        foreach (int c in corners)
        {
            if (!sea.TryGetValue(c, out int s))
            {
                var v = mesh.Vertices[c];
                mesh.Vertices.Add(new Vector3(v.X, 0f, v.Z));
                mesh.Normals.Add(Vector3.Up);
                sea[c] = s = mesh.Vertices.Count - 1;
            }
            var at = mesh.Vertices[s];
            poly.VertexIndices.Add(s);
            poly.NormalIndices.Add(s);
            poly.UvCoords.Add(new Vector2(at.X, at.Z) / palette.WaterMetres);
            // Lighter over the shallows, as C3 colours its sea sheet; the Enhanced ocean reads the tint from it.
            poly.VertexColors.Add(t.Profile.Shallows.FarMetres > 0f ? palette.WaterTint.Lerp(Colors.White, t.Shallowness(at.X, at.Z)) : palette.WaterTint);
        }
        return poly;
    }

    // One overlay pass per side whose neighbour's ground edges into this quad: scrub over sand, beach over
    // either, rock over all three. Every edge texture is opaque at v = 1, the shared side; origin is the quad's low corner.
    private static void AddEdges(GameZPolygon poly, GameZMesh mesh, Vector3 origin, Grid t,
        int qx, int qz, Ground ground, Palette palette)
    {
        int last = (ChunksPerSide * (int)(ChunkMetres / MeshMetres)) - 1;
        foreach (var (dx, dz) in Sides)
        {
            int nx = qx + dx, nz = qz + dz;
            if (nx < 0 || nz < 0 || nx > last || nz > last)
            {
                continue;
            }
            var next = t.GroundAt(nx, nz);
            // A crater's crateredge fades to forest itself, so no rock edge rings it.
            bool crater = palette.Crater >= 0 && t.CraterAt(origin.X + ((dx + 0.5f) * MeshMetres), origin.Z + ((dz + 0.5f) * MeshMetres));
            // A fielded ground fades into rock and scrub by its edge fields instead (BuildChunk's AddFade).
            bool fielded = t.Profile.GroundEdges.Metres > 0f && ground is Ground.Sand or Ground.Scrub or Ground.Rock or Ground.Beach;
            int edge = next == Ground.Rock && ground != Ground.Rock && !crater && !fielded ? palette.RockEdge
                : next == Ground.Scrub && ground == Ground.Sand && !fielded ? palette.ScrubEdge
                : next == Ground.Beach && ground is Ground.Sand or Ground.Scrub && t.Profile.BeachBlend <= 0f ? palette.BeachEdge
                : -1;
            if (edge < 0)
            {
                continue;
            }
            AddStrip(poly, mesh, origin, edge, dx, dz);
        }
    }

    // An edge strip toward side (dx, dz) of the quad whose low corner is `origin`. Its v runs 0 to 1 across the quad to that
    // side, its u along it at the ground's repeat.
    private static void AddStrip(GameZPolygon poly, GameZMesh mesh, Vector3 origin, int material, int dx, int dz)
    {
        var uv = new List<Vector2>(poly.VertexIndices.Count);
        foreach (int c in poly.VertexIndices)
        {
            var v = mesh.Vertices[c];
            float fx = (v.X - origin.X) / MeshMetres, fz = (v.Z - origin.Z) / MeshMetres;
            float toward = dx > 0 ? fx : dx < 0 ? 1f - fx : dz > 0 ? fz : 1f - fz;
            uv.Add(new Vector2((dx != 0 ? v.Z : v.X) / MetresPerRepeat, toward));
        }
        (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = material, UvCoords = uv });
    }

    // Whether a drawn piece lies under a trestle's deck, which carries the road there.
    private static bool Carried(GameZPolygon poly, GameZMesh mesh, GeneratedTrestles.Trestle? trestle) =>
        trestle != null && poly.VertexIndices.Average(c => trestle.OffMiddle(new Vector2(mesh.Vertices[c].X, mesh.Vertices[c].Z))) < trestle.Half;

    // Metres from the quad's side toward (dx, dz), the quad whose low corner is `origin`.
    private static float FromSide(Vector3 v, Vector3 origin, int dx, int dz) =>
        dx > 0 ? origin.X + MeshMetres - v.X : dx < 0 ? v.X - origin.X : dz > 0 ? origin.Z + MeshMetres - v.Z : v.Z - origin.Z;

    // A track or junction picture's v (or u) at signed metres across its line, its middle at 0.5, `span` metres wide.
    private static float TrackV(float across, float span) => Math.Clamp(0.5f + (across / span), 0f, 1f);

    // The corners of a quad where two tracked sides meet, each a worn junction, by the far side it lies on in x and z.
    private static IEnumerable<(bool Sx, bool Sz)> Junctions(Grid t, int qx, int qz) =>
        new[] { (false, false), (true, false), (false, true), (true, true) }.Where(j => t.TrackAt(qx, qz, j.Item1 ? 1 : -1, 0) && t.TrackAt(qx, qz, 0, j.Item2 ? 1 : -1));

    // A track or the town road along side (dx, dz), its picture's middle on the side's line. Its v rises with x or z, so the quads
    // either side continue one picture across the line rather than mirror it. A piece past its half width (the quad is cut there) takes none.
    private static void AddTrack(GameZPolygon poly, GameZMesh mesh, Vector3 origin, int material, float span, int dx, int dz)
    {
        var from = poly.VertexIndices.Select(c => FromSide(mesh.Vertices[c], origin, dx, dz)).ToList();
        if (from.Min() >= (span / 2f) - CutSlack)
        {
            return;
        }
        float sign = dx + dz > 0 ? -1f : 1f;
        var uv = poly.VertexIndices.Select((c, k) => new Vector2((dx != 0 ? mesh.Vertices[c].Z : mesh.Vertices[c].X) / TrackMetresPerRepeat, TrackV(sign * from[k], span))).ToList();
        (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = material, UvCoords = uv });
    }

    // A lane's track picture, along it and across its centreline, `span` metres wide.
    private static void AddLane(GameZPolygon poly, GameZMesh mesh, GeneratedFarms.Plot lane, int material, float span = TrackMetresAcross)
    {
        var uv = poly.VertexIndices.Select(c => lane.Lane(new Vector2(mesh.Vertices[c].X, mesh.Vertices[c].Z)))
            .Select(m => new Vector2(m.Along / TrackMetresPerRepeat, TrackV(m.Across, span))).ToList();
        (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = material, UvCoords = uv });
    }

    // A farm plot's overlays. A lane takes the dirt track's picture across its centreline as a survey track does (AddTrack). A
    // field's rim takes the meadow's soft edge on its sides open to the meadow. A verge piece takes its nearest yard's
    // edge. Each fades by the one side nearest the piece's middle, so its ramp is linear across the piece.
    private static void AddPlotEdges(GameZPolygon poly, GameZMesh mesh, GeneratedFarms.Plot? plot, GeneratedFarms.Plot[]? verge, Palette palette, float fringe)
    {
        Vector2 At(int c) => new(mesh.Vertices[c].X, mesh.Vertices[c].Z);
        var middle = poly.VertexIndices.Aggregate(Vector2.Zero, (s, c) => s + At(c)) / poly.VertexIndices.Count;
        // The side of `p` whose line lies nearest a point, among the sides `open` marks where it is given.
        int Nearest(GeneratedFarms.Plot p, bool[]? open) =>
            Enumerable.Range(0, p.Corners.Length).Where(k => open == null || open[k]).MinBy(k => MathF.Abs(p.Inside(k, middle.X, middle.Y)));
        if (plot is { Crop: GeneratedFarms.Crop.Lane } lane)
        {
            AddLane(poly, mesh, lane, palette.PlotTrack);
        }
        // Within the fringe of an open side, not of any side: a piece by a tracked side would take a far side's fringe opaque.
        else if (plot is { Field: true, Open: { } open } field && fringe > 0f && open.Contains(true) && Nearest(field, open) is var o
            && field.Inside(o, middle.X, middle.Y) < fringe)
        {
            AddFade(poly, mesh, palette.PlotFringe, c => -field.Inside(o, At(c).X, At(c).Y), fringe);
        }
        else if (plot is { Crop: GeneratedFarms.Crop.Dirt } dirt && fringe > 0f && dirt.Depth(middle.X, middle.Y) < fringe)
        {
            // A camp's dirt wears into the meadow on every side, as a field's rim does on its open ones.
            int k = Nearest(dirt, null);
            AddFade(poly, mesh, palette.PlotFringe, c => -dirt.Inside(k, At(c).X, At(c).Y), fringe);
        }
        else if (verge != null && verge.Where(p => p.Crop == GeneratedFarms.Crop.Yard).MaxBy(p => p.Depth(middle.X, middle.Y)) is { } yard)
        {
            int k = Nearest(yard, null);
            AddFade(poly, mesh, palette.PlotYardEdge, c => yard.Inside(k, At(c).X, At(c).Y), fringe);
        }
    }

    // The survey grid's overlays on a quad: drift sand along a drought field's edges near its scour, then each side's track.
    // Next comes the town road, over the tracks it meets. A worn junction follows at each corner where two tracked sides meet,
    // the town road's own where it runs through. A T needs no rule of its own.
    private static void AddSurvey(GameZPolygon poly, GameZMesh mesh, Vector3 origin, Grid t, int qx, int qz, Palette palette)
    {
        if (!t.Fielded)
        {
            return;
        }
        var field = t.FieldAt(qx, qz);
        float drift = t.Profile.Fields.DriftBand;
        foreach (var (dx, dz) in Sides)
        {
            // A fence line: the next quad lies in another field, or in none.
            bool fence = field != Field.None && (t.ShownFieldAt(qx + dx, qz + dz) == Field.None || t.SurveyLineAt(qx, qz, dx, dz));
            if (fence && t.Scour(origin.X + (0.5f * MeshMetres), origin.Z + (0.5f * MeshMetres)) >= -drift)
            {
                AddStrip(poly, mesh, origin, palette.BeachEdge, dx, dz);
            }
        }
        foreach (var (way, material, span) in new[] { (TownWay.None, palette.TrackEdge, TrackMetresAcross), (TownWay.Road, palette.TownRoad, TownRoadMetresAcross), (TownWay.Street, palette.TownStreet, TownRoadMetresAcross) })
        {
            foreach (var (dx, dz) in Sides.Where(s => t.TrackAt(qx, qz, s.Dx, s.Dz) && t.TownRoadAt(qx, qz, s.Dx, s.Dz) == way
                && !Carried(poly, mesh, t.TrestleAt(qx, qz, s.Dx, s.Dz))))
            {
                AddTrack(poly, mesh, origin, material, span, dx, dz);
            }
        }
        // The junction's picture is centred on the corner, in world x and z, so the quads round it continue it unmirrored. Only
        // the pieces within its half width of both sides (the quad is cut there) take it.
        foreach (var (sx, sz) in Junctions(t, qx, qz))
        {
            var corner = new Vector2(origin.X + (sx ? MeshMetres : 0f), origin.Z + (sz ? MeshMetres : 0f));
            var (picture, span) = t.TownCorner(qx, qz, sx, sz) ? (palette.TownJunction, TownJunctionMetres) : (palette.TrackJunction, JunctionMetres);
            if (poly.VertexIndices.Any(c => MathF.Max(MathF.Abs(mesh.Vertices[c].X - corner.X), MathF.Abs(mesh.Vertices[c].Z - corner.Y)) > (span / 2f) + CutSlack))
            {
                continue;
            }
            var uv = poly.VertexIndices.Select(c => new Vector2(
                TrackV(mesh.Vertices[c].X - corner.X, span), TrackV(mesh.Vertices[c].Z - corner.Y, span))).ToList();
            (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = picture, UvCoords = uv });
        }
    }

    // The roads on a quad, over the survey's tracks: those that carry a track over the rail, and a harbour's way inland.
    private static void AddRoads(GameZPolygon poly, GameZMesh mesh, Grid t, int qx, int qz, Palette palette)
    {
        var middle = poly.VertexIndices.Aggregate(Vector3.Zero, (s, c) => s + mesh.Vertices[c]) / poly.VertexIndices.Count;
        foreach (var road in t.RoadsOn(qx, qz).Where(r => r.Holds(middle.X, middle.Z)))
        {
            // Its half width tells whose picture it takes.
            var (material, span) = road.Road!.Half switch
            {
                TownRoadHalf => (palette.TownRoad, TownRoadMetresAcross),
                TownStreetHalf => (palette.TownStreet, TownRoadMetresAcross),
                _ => (palette.TrackEdge, TrackMetresAcross),
            };
            AddLane(poly, mesh, road, material, span);
        }
    }

    /// <summary>Whether column (axis 0) or row (axis 1) <paramref name="index"/> of the 256 m ground
    /// repeats is mirrored, to break up the grid seen from height. A tile mirrored about its edge
    /// meets its neighbours seamlessly only while its whole column or row flips with it. So the
    /// flip is never per cell, and a rotated tile would not meet at all.</summary>
    private static bool MirrorsRepeat(int seed, int index, int axis)
    {
        unchecked
        {
            uint h = ((uint)seed * 0x9E3779B1u) ^ ((uint)index * 0x85EBCA6Bu) ^ ((uint)axis * 0xC2B2AE35u);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            return (h & 1u) != 0;
        }
    }

    // Each node object copied from its chapter's node of its name into the partition cell under it. A copy
    // drops the source's own transform, so a node authored in world coordinates stands where the tile says. A model
    // object stands one of our generated models, built as its own nodes (GeneratedModels).
    private static int AddObjects(GameZ gamez, Grid grid, List<List<int>> cells, float left, float highZ, Donors donors,
        IEnumerable<PlacedObject> extra, bool lit, IEnumerable<Vector3> glows)
    {
        var skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var models = new GeneratedModels.Builder(gamez) { Lit = lit };
        var stood = new HashSet<int>();
        int placed = 0, index = 0;
        foreach (var o in grid.Objects.Concat(extra))
        {
            int at = index++;
            if (o.Kind == SeamTiles.TileObject.ModelKind)
            {
                if (models.Add(o, at, grid.HeightAt) is { } root)
                {
                    Cell(root, o);
                    Log.Info("world", $"generated world: model '{o.Name}' at ({o.Position.X:0},{o.Position.Z:0}) heading {o.Heading:0}");
                }
                else if (skipped.Add($"model {o.Name}"))
                {
                    Log.Warn("world", $"generated world: no generated model '{o.Name}', so its objects are not placed");
                }
                continue;
            }

            // FindByName meets the chapter's own node first, since every copy is appended after it.
            var from = donors.Of(o.Chapter);
            if (o.Kind != SeamTiles.TileObject.NodeKind || from?.FindByName(o.Name) is not { } source || Bounds(from, source) is not { } box)
            {
                if (skipped.Add($"{o.Chapter} {o.Kind} {o.Name}"))
                {
                    Log.Warn("world", $"generated world: no {o.Chapter ?? grid.Profile.Chapter} {o.Kind} '{o.Name}' with geometry, so its tile objects are not placed");
                }
                continue;
            }

            int copy = donors.Copy(o.Chapter, source);
            gamez.Nodes[copy].Local = Stand(box, o, grid.HeightAt);
            Cell(copy, o);
            var foot = gamez.Nodes[copy].Local!.Value * box.Position;
            Log.Info("world", $"generated world: tile object {o.Chapter ?? grid.Profile.Chapter} '{o.Name}' at ({o.Position.X:0},{foot.Y:0.0},{o.Position.Z:0}) heading {o.Heading:0}, {box.Size.X:0} x {box.Size.Z:0} x {box.Size.Y:0} m");
        }

        // A runway's edge lights are glow points alone, built only lit; nothing stands there by day.
        int lights = 0;
        foreach (var p in glows)
        {
            if (models.Glow(p) is { } glow)
            {
                cells[CellOf(p)].Add(glow);
                if (lights++ == 0)
                    Log.Info("world", $"generated world: runway edge lights from ({p.X:0},{p.Y:0.0},{p.Z:0})");
            }
        }

        // #470: a career sortie stands the biome's own models after the build, so the build stages the effects they call.
        if (grid.Profile.Sortie.Battery != null || grid.Profile.Sortie.Dump.Count > 0)
        {
            GeneratedEffects.Stage(gamez);
            models.Stems.UnionWith(GeneratedEffects.Stems);
        }
        grid.Models = models.Placed;
        grid.ModelStems = models.Stems;
        grid.ObjectNodes = stood;
        gamez.TablesGrew();
        donors.Report();
        return placed;

        void Cell(int node, PlacedObject o)
        {
            cells[CellOf(o.Position)].Add(node);
            if (!SetPieceKit.IsWork(o.Name))
                stood.Add(node);
            placed++;
        }

        int CellOf(Vector3 p) =>
            (Math.Clamp((int)MathF.Floor((highZ - p.Z) / ChunkMetres), 0, ChunksPerSide - 1) * ChunksPerSide)
            + Math.Clamp((int)MathF.Floor((p.X - left) / ChunkMetres), 0, ChunksPerSide - 1);
    }

    // The subtree's vertices in the node's own frame, its own transform left out. Null where it has no geometry.
    private static Aabb? Bounds(GameZ gamez, GameZNode node)
    {
        Aabb? box = null;
        void Walk(GameZNode n, Transform3D xf)
        {
            if (n.MeshIndex >= 0 && n.MeshIndex < gamez.Meshes.Count)
            {
                foreach (var v in gamez.Meshes[n.MeshIndex].Vertices)
                {
                    box = box is { } b ? b.Expand(xf * v) : new Aabb(xf * v, Vector3.Zero);
                }
            }
            foreach (var child in gamez.ChildrenOf(n))
            {
                Walk(child, xf * (child.Local ?? Transform3D.Identity));
            }
        }

        Walk(node, Transform3D.Identity);
        return box;
    }

    private static bool HasGeometry(GameZ gamez, int idx)
    {
        if (idx < 0 || idx >= gamez.Nodes.Count)
        {
            return false;
        }
        var stack = new Stack<int>();
        stack.Push(idx);
        while (stack.Count > 0)
        {
            var n = gamez.Nodes[stack.Pop()];
            if (n.MeshIndex >= 0 && n.MeshIndex < gamez.Meshes.Count && gamez.Meshes[n.MeshIndex].Polygons.Count > 0)
            {
                return true;
            }
            foreach (int c in n.Children)
            {
                stack.Push(c);
            }
        }
        return false;
    }

    // The material the chapter's own polygons paint a texture with most. The chunks then take its
    // surface type (soil) and the clutter templates keyed by that texture.
    private static int MostUsedMaterial(GameZ gamez, string texture) =>
        MostUsedMaterial(gamez, name => name.StartsWith(texture + ".", StringComparison.OrdinalIgnoreCase));

    private static int MostUsedMaterial(GameZ gamez, Func<string, bool> texture)
    {
        var counts = new Dictionary<int, int>();
        foreach (var mesh in gamez.Meshes)
        {
            foreach (var p in mesh.Polygons)
            {
                Count(p.MaterialIndex);
                foreach (var pass in p.OverlayPasses ?? new List<GameZPolygonPass>())
                {
                    Count(pass.MaterialIndex);
                }
            }
        }
        void Count(int m)
        {
            if (m >= 0 && m < gamez.Materials.Count && gamez.Materials[m].TextureName is { } name && texture(name))
            {
                counts[m] = counts.GetValueOrDefault(m) + 1;
            }
        }

        int best = -1, most = 0;
        foreach (var (m, c) in counts)
        {
            if (c > most)
            {
                best = m;
                most = c;
            }
        }
        return best;
    }

    // How the chapter's own polygons draw a material: the median metres per texture repeat along their
    // first edge, and their mean vertex colour. Plain ground's repeat and white when none does.
    private static (float Metres, Color Tint) WaterLook(GameZ gamez, int material)
    {
        var metres = new List<float>();
        float r = 0f, g = 0f, b = 0f;
        int colours = 0;
        foreach (var mesh in gamez.Meshes)
        {
            foreach (var p in mesh.Polygons)
            {
                if (material < 0 || p.MaterialIndex != material || p.VertexIndices.Count < 2 || p.UvCoords is not { Count: >= 2 } uv)
                {
                    continue;
                }
                var (a, c) = (mesh.Vertices[p.VertexIndices[0]], mesh.Vertices[p.VertexIndices[1]]);
                float du = (uv[1] - uv[0]).Length();
                if (du > 1e-4f)
                {
                    metres.Add(new Vector2(c.X - a.X, c.Z - a.Z).Length() / du);
                }
                foreach (var col in p.VertexColors ?? new List<Color>())
                {
                    (r, g, b, colours) = (r + col.R, g + col.G, b + col.B, colours + 1);
                }
            }
        }
        metres.Sort();
        return (metres.Count > 0 ? metres[metres.Count / 2] : MetresPerRepeat, colours > 0 ? new Color(r / colours, g / colours, b / colours) : Colors.White);
    }

    // A material for one of the biome's own edge textures, on the surface type of `like`.
    private static int AddMaterial(GameZ gamez, string texture, int like)
    {
        gamez.Materials.Add(new GameZMaterial { TextureName = texture + ".tif", SoilId = gamez.Materials[like].SoilId });
        return gamez.Materials.Count - 1;
    }

    /// <summary>A texture the world borrows from another chapter's archive, by its lower-case base name. A paint's
    /// <see cref="TakesOver"/> its name from the build's own archive; an object copy's fills only a name it lacks.</summary>
    public readonly record struct Borrowing(string Chapter, string Texture, bool TakesOver);

    /// <summary>A tile object where the solve laid it: <see cref="SeamTiles.TileObject"/>'s kind, name, heading
    /// and radius, at <see cref="Position"/> on the ground under its middle. A set piece's <see cref="Origin"/> stands
    /// its model's own origin exactly at the position, for pieces that meet at set heights (<see cref="SetPieceKit"/>).
    /// Such a piece may pitch its +X up by <see cref="Pitch"/> degrees and stretch along it by <see cref="Stretch"/>.</summary>
    public readonly record struct PlacedObject(string Kind, string Name, Vector3 Position, float Heading, float Radius, string? Chapter = null,
        bool Origin = false, float Pitch = 0f, float Stretch = 1f)
    {
        /// <summary>The set piece's transform by its origin: turned to its heading, pitched, then stretched along its +X.</summary>
        public Transform3D OriginTransform => new(new Basis(Vector3.Up, -Mathf.DegToRad(Heading)) * new Basis(Vector3.Back, Mathf.DegToRad(Pitch))
            * Basis.FromScale(new Vector3(Stretch, 1f, 1f)), Position);
    }

    /// <summary>A landmark the grid lays for a mission to name: a <see cref="VolcanoKind"/> at its vent or a dormant
    /// <see cref="ConeKind"/> at its top, on the ground. The <see cref="Radius"/> is its foot's. A dormant cone's top or
    /// caldera floor is level out to <see cref="PadRadius"/> at the position's height, room for a base; 0 has none.</summary>
    public readonly record struct Landmark(string Kind, Vector3 Position, float Radius, float PadRadius);

    /// <summary>A flat base pad a world laid: its size, its middle on the level ground, and the radius that ground is level to.</summary>
    public readonly record struct Pad(PadSize Size, Vector3 Position, float Radius);

    /// <summary>A flat-topped butte a Plains world laid. It holds the middle, the height over the ground, the
    /// radius to the rim, and the reach of the flanks, which pads keep off.</summary>
    public readonly record struct ButteSite(float X, float Z, float Height, float Radius, float Foot);

    // The materials the biome paints with: the chapter's three ground materials, whose textures AddTextures
    // replaces, and the biome's own overlays, bare grounds and paving. Water is the chapter's sea as drawn.
    // Paints holds a material per paint texture the world can draw.
    private readonly record struct Palette(int Sand, int Scrub, int Rock, int ScrubEdge, int RockEdge, int SandBare, int ScrubBare,
        int Paved, int Water, float WaterMetres, Color WaterTint, IReadOnlyDictionary<string, int> Paints)
    {
        public int Beach { get; init; }

        public int BeachEdge { get; init; }

        /// <summary>The chapter's surf ring material, -1 where it has none.</summary>
        public int Surf { get; init; }

        public Color SurfTint { get; init; }

        /// <summary>The chapter material a crater draws in, -1 where the profile names none.</summary>
        public int Crater { get; init; }

        /// <summary>The chapter material a lagoon's shallows draw in, -1 where the profile lays no reef.</summary>
        public int Shallows { get; init; }

        public Color ShallowsTint { get; init; }

        /// <summary>The survey grid's materials, each field's by its <see cref="Field"/>; null on a world with no grid.</summary>
        public int[]? Fields { get; init; }

        public int Scoured { get; init; }

        /// <summary>A settlement yard's ground, -1 where the profile names none.</summary>
        public int Yard { get; init; } = -1;

        /// <summary>The yard's edge overlay, which spills its gravel raggedly onto the ground beside; -1 where none.</summary>
        public int YardEdge { get; init; } = -1;

        /// <summary>A coal town's waste and its edge overlay, -1 where no town stands.</summary>
        public int Waste { get; init; } = -1;

        public int WasteEdge { get; init; } = -1;

        public int TrackEdge { get; init; }

        public int TrackJunction { get; init; }

        /// <summary>The town road's pictures, on a world where it runs.</summary>
        public int TownRoad { get; init; }

        public int TownStreet { get; init; }

        public int TownJunction { get; init; }

        /// <summary>A line's bed and its fade onto the bank (<see cref="GeneratedLines.AddBed"/>), -1 on a world with no lines.</summary>
        public int Bed { get; init; } = -1;

        public int Bank { get; init; } = -1;

        /// <summary>The talus fading out below a rock face (<see cref="RockFace"/>), -1 where the profile lays none.</summary>
        public int Talus { get; init; } = -1;

        /// <summary>A farm plot's material by its <see cref="GeneratedFarms.Crop"/>, -1 for a lane; null on a world with no farms.</summary>
        public int[]? Plots { get; init; }

        /// <summary>The meadow round a field, cut so a fringe frays over it. Then the fringe over a field's rim, a yard's
        /// edge and a lane's track strip.</summary>
        public int PlotVerge { get; init; } = -1;

        public int PlotFringe { get; init; } = -1;

        public int PlotYardEdge { get; init; } = -1;

        public int PlotTrack { get; init; } = -1;
    }

    // A polygon corner being cut: its position, normal and shore distance (the surf ring's U).
    private readonly record struct Corner(Vector3 P, Vector3 N, float D);

    /// <summary>The solved tiles laid into one world grid of heights and quad grounds, index 0 at
    /// the low x, low z corner. Neighbouring tiles write the same heights along a shared edge.</summary>
    public sealed class Grid
    {
        // Metres a valley farm keeps off the survey's fields, its tracks and any road.
        private const float SurveyKeep = 1f;

        private readonly float[] _h;
        private readonly float[] _wash = Array.Empty<float>();
        private readonly byte[] _ground;

        // Each quad's ground as its tile wrote it, before the beach, rock and crater rules.
        private readonly byte[] _tileGround = Array.Empty<byte>();
        private readonly int _quads;
        private readonly int _fold;
        private readonly SeamTiles _tiles;
        private readonly BiomeProfile _profile;

        // The volcanic cones the grid laid (B10), empty where the profile lays none.
        private readonly List<Cone> _cones = new();

        // The mean height round each sample within the jungle's valley metres, the sea as 0 (B12); null where the profile lays none.
        private readonly float[]? _valley;

        // The pinned boxes and the large pads' boxes, which the hills, highlands, swell and channels hold off.
        private readonly List<Rect2> _held;

        // Each quad's gravel outline field (Outline), made on first read; the mesh and the cover read it from several threads.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, float[]?> _outlines = new();

        // Each lot quad's run-in field (RunIn), made on first read like the outlines.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, float[]?> _runIns = new();

        // The breaks' draw; null on a seed with none.
        private readonly Draw? _breaks;

        // Each sample's metres the breaks cut and a butte raised, which the breaks-earth rule reads; null where neither lies.
        private readonly float[]? _carve;

        // The parallel ridges on a seed that lays them, null elsewhere.
        private readonly ParallelRidges? _ridged;

        // The rivers and creeks on a seed that lays them, null elsewhere.
        private readonly GeneratedLines? _lines;

        private List<(Vector2 A, Vector2 B)>?[]? _waterline;

        // Each sample's reach inside the reef line, metres (B11), made on the first ReefDistance.
        private float[]? _reef;

        // The rock and scrub edge fields at each mesh vertex, made on the first EdgeField.
        private float[][]? _edges;

        // The rock faces' look, made on the first Face.
        private RockFace? _face;

        // The land share within the shallows' far metres at each sample, made on the first Shallowness.
        private float[]? _shallow;

        // Each mesh vertex on an islet inside a reef line, made on the first LagoonIsletAt.
        private bool[]? _islets;

        // A summed-area table of the channel samples above 0, (Samples + 1) a side, made on the first BedReaches.
        private int[]? _bedSum;

        // Each quad's Field, 0x80 set where its rows turn; each quad side's track (TrackSide); null on a seed with no grid.
        private byte[]? _fields;
        private bool[]? _tracks;

        // The town road's way along each side _tracks holds, null where none runs.
        private TownWay[]? _town;

        // The field each lot quad cleared, which runs back in up to the settlement's margin.
        private byte[]? _lotFields;

        // Each quad a settlement's yard clears to bare prairie; null where none is laid.
        private bool[]? _yards;
        private Dictionary<int, GeneratedCoalTowns.Heap[]>? _heaps;
        private Dictionary<int, GeneratedCoalTowns.Heap[]>? _rings;

        // The quads a built portal reshapes, drawn by the finer cut, and the quads over a built bore; null where none is.
        private HashSet<int>? _portalQuads, _boreQuads;
        private Dictionary<int, GeneratedFarms.Plot[]>? _plots;

        // The pieces of Roads by the mesh quads they reach.
        private Dictionary<int, GeneratedFarms.Plot[]>? _roads;
        private bool[]? _gravel;

        // The gravelled quads that are a coal town's waste.
        private HashSet<int>? _waste;

        // The scour noise at and above which a drought seed's fields are scoured; NaN on a seed with no drought.
        private float _scourCut = float.NaN;

        internal Grid(SeamTiles tiles, TileSolver.Solution solved, int seed, int repeat)
            : this(tiles, solved, (seed, repeat))
        {
            int per = tiles.Samples - 1;
            var placed = solved.Cells;
            for (int cell = 0; cell < placed.Length; cell++)
            {
                // A multi-cell tile's cell reads its own part of the tile's box.
                var (tile, rot, dx, dz) = placed[cell];
                int col = cell % ChunksPerSide, row = cell / ChunksPerSide;
                for (int j = 0; j <= per; j++)
                {
                    for (int i = 0; i <= per; i++)
                    {
                        _h[(((row * per) + j) * Samples) + (col * per) + i] = tiles.HeightOf(tile, rot, (dx * per) + i, (dz * per) + j);
                    }
                }
                for (int b = 0; b < tiles.Quads; b++)
                {
                    for (int a = 0; a < tiles.Quads; a++)
                    {
                        byte g = tiles.GroundOf(tile, rot, (dx * tiles.Quads) + a, (dz * tiles.Quads) + b);
                        _ground[(((row * tiles.Quads) + b) * _quads) + (col * tiles.Quads) + a] = g;
                        WaterQuads += g == (byte)Ground.Water ? 1 : 0;
                    }
                }
            }
            var pads = new List<Pad>(Pads);
            var dams = SetPieces.Where(s => s.Kind == SetPieceKind.Dam).ToList();

            // A world-scale swell and hill country over the tiles, functions of position and the tile height, so every
            // seam still meets. The swell is too gentle to change any quad's ground. Both fade out toward sea level.
            // The coastal plain's rise rides with the swell and is held on pins with it: none where half the ground near is sea.
            var swell = _profile.Swell;
            float[]? inland = swell.InlandRise > 0f ? BoxShare(h => h < 0f ? 0f : 1f, swell.InlandMetres) : null;
            // 0 at a straight shore, 1 where no sea lies within the inland metres; the hills grow in with it, so a coast is plain.
            float Inward(int i, int j) => inland == null ? 1f : Mathf.SmoothStep(0.5f, 1f, inland[(Math.Clamp(j, 0, Samples - 1) * Samples) + Math.Clamp(i, 0, Samples - 1)]);
            float Rise(int i, int j) => inland == null ? 0f : swell.InlandRise * Inward(i, j);
            int Sample(float metres, float centre) => (int)MathF.Round((metres - centre + HalfExtent) / Spacing);
            // A harbour's quay is built to stand at its tile's height over the sea, so its block takes no swell and no hill's level.
            var harbours = SetPieces.Where(s => s.Kind == SetPieceKind.Harbour).ToList();
            bool Quayed(Rect2 box) => harbours.Exists(h => h.Box == box);
            var held = _held.ConvertAll(a => Quayed(a) ? 0f : Swell(a.GetCenter().X, a.GetCenter().Y) + Rise(Sample(a.GetCenter().X, Centre.X), Sample(a.GetCenter().Y, Centre.Y))).ToArray();
            // Hills thin out where the ground within their clear metres stands over the basin (ramped over 40 m), so buttes and
            // cliffs keep their feet.
            var hills = _profile.Hills;
            float basin = hills.Basin, clearShare = hills.ClearShare, holdBeyond = hills.HoldBeyond, seaLow = _profile.BeachTop;
            float aboveSea = _profile.Swell.AboveSea, channelDepth = _profile.Channels.Depth, cliffTile = _profile.Ridges.CliffTile;
            var rise = BoxShare(h => Math.Clamp((h - basin) / 40f, 0f, 1f), hills.ClearMetres);
            int Folded(int i) => (int)MathF.Round((FoldBorder((i * Spacing) - HalfExtent, HalfExtent, BorderMetres) + HalfExtent) / Spacing);
            _wash = Channels();
            var cones = _cones = Cones(holdBeyond);
            float Hills(int i, int j, float x, float z) => Hill(x, z) * (1f - Mathf.SmoothStep(0f, clearShare, rise[(Folded(j) * Samples) + Folded(i)]));

            // Each pin's level for the hills and highlands: HoldMean times their mean over the land in the band past the hold's fade.
            // So a pad among high ground meets it, not in a pit. The desert's 0 holds them flat.
            var level = new float[held.Length];
            for (int k = 0; k < level.Length && hills.HoldMean > 0f; k++)
            {
                if (Quayed(_held[k]))
                    continue;
                double sum = 0.0;
                int count = 0;
                float band = 2f * holdBeyond;
                int i0 = Math.Max(0, Sample(_held[k].Position.X - band, Centre.X)), i1 = Math.Min(Samples - 1, Sample(_held[k].End.X + band, Centre.X));
                int j0 = Math.Max(0, Sample(_held[k].Position.Y - band, Centre.Y)), j1 = Math.Min(Samples - 1, Sample(_held[k].End.Y + band, Centre.Y));
                for (int j = j0; j <= j1; j++)
                {
                    for (int i = i0; i <= i1; i++)
                    {
                        float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing), tile = _h[(j * Samples) + i];
                        if (tile > 0f && Hold(k, x, z, holdBeyond) <= 0f && Hold(k, x, z, band) > 0f)
                        {
                            float hill = Hills(i, j, x, z);
                            sum += (hill * HillWeight(tile, hill, hills, seaLow) * Inward(i, j)) + (Highland(x, z) * Mathf.SmoothStep(0f, cliffTile, tile));
                            count++;
                        }
                    }
                }

                level[k] = count > 0 ? hills.HoldMean * (float)(sum / count) : 0f;
            }

            // The breaks' draw crosses the map through a point near its middle, on some seeds; a butte stands on some others'.
            var breaks = _profile.Breaks;
            bool butte = Hash(Seed, 0, 336) < _profile.Buttes.SeedShare, mesas = Hash(Seed, 0, 340) < _profile.Mesas.SeedShare;
            if (Hash(Seed, 0, 330) < breaks.SeedShare)
            {
                _breaks = PlanBreaks(holdBeyond);
            }
            // The lines plan over the ridge field and cut their gaps before the heights solve; they draw on layers 800 and up.
            _lines = GeneratedLines.Plan(this, _ridged, _profile.Lines, RidgeHolds(Blocks.Count));
            _carve = _breaks != null || butte || mesas || _ridged != null ? new float[Samples * Samples] : null;

            // Each sample reads its own tile height and pure noise alone, so the rows run in parallel.
            System.Threading.Tasks.Parallel.For(0, Samples, j =>
            {
                for (int i = 0; i < Samples; i++)
                {
                    float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing);
                    float tile = _h[(j * Samples) + i];
                    float hill = Hills(i, j, x, z);
                    float high = tile > 0f ? Highland(x, z) : 0f;
                    for (int k = 0; k < held.Length && (hill > 0f || high > 0f); k++)
                    {
                        hill *= 1f - Hold(k, x, z, holdBeyond);
                        high *= 1f - Hold(k, x, z, holdBeyond);
                    }
                    _h[(j * Samples) + i] += (PinnedSwell(x, z, held, Rise(i, j)) * Mathf.SmoothStep(0f, aboveSea, tile)) + (hill * HillWeight(tile, hill, hills, seaLow) * Inward(i, j)) - (channelDepth * _wash[(j * Samples) + i]);
                    if (high > 0f)
                    {
                        // Grown in over the first metres of tile above the sea, not with the inland share: a highland's coast is a cliff.
                        _h[(j * Samples) + i] += high * Mathf.SmoothStep(0f, cliffTile, tile);
                    }
                    if (_breaks is { } draw)
                    {
                        float share = BreaksAt(x, z);
                        for (int k = 0; k < held.Length && share > 0f; k++)
                        {
                            share *= 1f - Hold(k, x, z, holdBeyond);
                        }
                        float cut = share * (_h[(j * Samples) + i] - draw.Floor(FromBreaks(draw, x, z).Dot(draw.Along)));
                        _h[(j * Samples) + i] -= cut;
                        _carve![(j * Samples) + i] = cut;
                        _wash[(j * Samples) + i] *= 1f - share;
                    }
                    if (_ridged != null)
                    {
                        // Held off its own holds (RidgeHolds) and faded toward the sea as the swell is. The relief alone counts
                        // as carved, so the rock rule finds the flanks and the floor stays settleable.
                        var (relief, fall) = _ridged.At(x, z);
                        fall = _lines?.Fall(x, z, fall, Swell(x, z)) ?? fall;
                        float keep = Mathf.SmoothStep(0f, aboveSea, tile) * _ridged.Keep(x, z);
                        _h[(j * Samples) + i] += (relief + fall) * keep;
                        _carve![(j * Samples) + i] += relief * keep;
                    }
                    for (int k = 0; k < level.Length; k++)
                    {
                        if (level[k] != 0f)
                        {
                            _h[(j * Samples) + i] += level[k] * Hold(k, x, z, holdBeyond) * Mathf.SmoothStep(0f, aboveSea, tile);
                        }
                    }
                    foreach (var cone in cones)
                    {
                        // A cone stands over the ground beneath it, which shows through only where it rises higher.
                        _h[(j * Samples) + i] = Math.Max(_h[(j * Samples) + i], ConeTop(cone, x, z));
                    }
                }
            });
            Butte = butte ? LayButte(holdBeyond) : null;
            Mesas = mesas ? LayMesas(holdBeyond) : Array.Empty<ButteSite>();
            // The lines after the landforms, so an open rail routes round a butte or a mesa. The pads come after them (decision 36).
            _lines?.Carve(_h, _carve!);
            FieldPads(pads, holdBeyond);
            if (Hash(Seed, 0, 360) < _profile.Fields.SeedShare)
            {
                Survey(Hash(Seed, 0, 361) * _profile.Fields.SectionMetres, out var linesX);
                Survey(Hash(Seed, 0, 362) * _profile.Fields.SectionMetres, out var linesZ);
                SurveyX = linesX.ConvertAll(l => (l.Edge, l.Level));
                SurveyZ = linesZ.ConvertAll(l => (l.Edge, l.Level));
                Pads = pads;
                Descents = GeneratedDescents.Lay(this);
            }
            Highest = _h.Max();

            _valley = _profile.Jungle.ValleyMetres > 0f ? BoxShare(h => Math.Max(h, 0f), _profile.Jungle.ValleyMetres) : null;

            // Sand and scrub near the sea are beach (none in a world without sea, 99 m up at least). Steep sand and scrub in
            // hill country are rock, as the tool would draw them. Under a highland only a quad below the cliff's top is
            // rock, so its slopes keep their jungle as C3's do. Cones take ConeGround's rule; sand on a valley floor is scrub, off a pad.
            int stride = (int)(MeshMetres / Spacing);
            float rockSlope = _profile.RockSlope;
            _tileGround = (byte[])_ground.Clone();
            for (int qz = 0; qz < _quads; qz++)
            {
                for (int qx = 0; qx < _quads; qx++)
                {
                    ref byte g = ref _ground[(qz * _quads) + qx];
                    float h00 = At(qx * stride, qz * stride), h10 = At((qx + 1) * stride, qz * stride);
                    float h01 = At(qx * stride, (qz + 1) * stride), h11 = At((qx + 1) * stride, (qz + 1) * stride);
                    float low = Math.Min(Math.Min(h00, h10), Math.Min(h01, h11)), high = Math.Max(Math.Max(h00, h10), Math.Max(h01, h11));
                    float mx = Centre.X - HalfExtent + ((qx + 0.5f) * MeshMetres), mz = Centre.Y - HalfExtent + ((qz + 0.5f) * MeshMetres);
                    int cone = ConeGround(mx, mz);
                    // The breaks' walls and a butte's flanks take the rock role too (the Plains' breaks earth).
                    bool carved = _carve != null && Math.Max(Math.Max(_carve[(qz * stride * Samples) + (qx * stride)], _carve[(qz * stride * Samples) + ((qx + 1) * stride)]),
                        Math.Max(_carve[((qz + 1) * stride * Samples) + (qx * stride)], _carve[((qz + 1) * stride * Samples) + ((qx + 1) * stride)])) > 1f;
                    if (g is (byte)Ground.Sand or (byte)Ground.Scrub && cone == 2)
                    {
                        g = (byte)Ground.Rock;
                    }
                    else if (g is (byte)Ground.Sand or (byte)Ground.Scrub && cone == 0 && high - low > rockSlope * MeshMetres && (Highland(mx, mz) > 0f ? low < seaLow + cliffTile : Hill(mx, mz) > 0f || (carved && (_ridged == null || _ridged.Rock(mx, mz) || (_lines?.Rock(mx, mz) ?? false)))))
                    {
                        g = (byte)Ground.Rock;
                        SteepQuads++;
                    }
                    else if (g is (byte)Ground.Sand or (byte)Ground.Scrub && low < seaLow)
                    {
                        g = (byte)Ground.Beach;
                        BeachQuads++;
                    }
                    else if (g == (byte)Ground.Sand && Jungle(mx, mz) >= 0f && !pads.Exists(p => new Vector2(p.Position.X - mx, p.Position.Z - mz).Length() < 1.15f * p.Radius))
                    {
                        g = (byte)Ground.Scrub;
                    }
                }
            }

            // Each placed tile's objects once, from its turned box's low corner (a cell of a multi-cell tile counts its own part).
            var objects = new List<PlacedObject>();
            var paths = new List<Vector2[]>();
            var boxes = new HashSet<(int Col, int Row)>();
            for (int cell = 0; cell < placed.Length; cell++)
            {
                var (tile, rot, dx, dz) = placed[cell];
                int col = (cell % ChunksPerSide) - dx, row = (cell / ChunksPerSide) - dz;
                if (!boxes.Add((col, row)))
                {
                    continue;
                }
                var low = new Vector2(Centre.X - HalfExtent + (col * tiles.CellMetres), Centre.Y - HalfExtent + (row * tiles.CellMetres));
                paths.AddRange(tiles.PathsOf(tile, rot).Select(line => line.Select(p => low + new Vector2(p.X, p.Z)).ToArray()));
                foreach (var o in tiles.ObjectsOf(tile, rot))
                {
                    float x = Centre.X - HalfExtent + (col * tiles.CellMetres) + o.X, z = Centre.Y - HalfExtent + (row * tiles.CellMetres) + o.Z;
                    objects.Add(new PlacedObject(o.Kind, o.Name, new Vector3(x, HeightAt(x, z), z), o.Heading, o.Radius, o.Chapter));
                }
            }
            objects.AddRange(dams.SelectMany(LayDam));
            objects.AddRange(harbours.SelectMany(LayHarbour));
            Objects = objects;
            TileObjects = objects.Count;
            Paths = paths;
            Landmarks = cones.ConvertAll(c => new Landmark(c.Active ? VolcanoKind : ConeKind, new Vector3(c.X, HeightAt(c.X, c.Z), c.Z), Foot(c), c.Pad));
            Pads = pads.ConvertAll(p => p with { Position = p.Position with { Y = HeightAt(p.Position.X, p.Position.Z) } });
            if (_ridged != null)
            {
                (RidgeLines, ValleyLines) = _ridged.Lines(this);
            }
            // Before everything people built, which then keeps off their boxes as off a designed block's.
            var port = new Lazy<GeneratedPortRoad?>(() => GeneratedPortRoad.From(this));
            if (GeneratedSetPieces.Stand(this, SetPieceKind.Fort, SetPieceKit.FortSize, _profile.SetPieces.FortShare, 237, port) is { } fort)
            {
                Enter(fort);
                Gravel(fort, new[] { new Rect2(Vector2.Zero, SetPieceKit.FortSize) });
                float ground = HeightAt(fort.Box.GetCenter().X, fort.Box.GetCenter().Y);
                objects.AddRange(SetPieceKit.Fort().ConvertAll(p => Placed(fort, p, ground)));
            }
            if (SetPieceKit.Ruins.TryGetValue(_profile.SetPieces.Ruin, out var kit)
                && GeneratedSetPieces.Stand(this, SetPieceKind.Ruin, kit.Size, _profile.SetPieces.RuinShare, 249, port) is { } ruin)
            {
                Enter(ruin, bare: false);
                float ground = HeightAt(ruin.Box.GetCenter().X, ruin.Box.GetCenter().Y);
                objects.AddRange(kit.Lay().ConvertAll(p => Placed(ruin, p, ground)));
            }
            bool camped = _profile.Camps.CampsMax + _profile.Camps.HideoutsMax > 0;
            if (Hash(Seed, 0, 360) < _profile.Fields.SeedShare)
            {
                LayFields();
                Settlements = GeneratedSettlements.Lay(this, objects);
                Taken.Places.AddRange(Settlements.Cast<TakenGround.IPlace>());
            }
            if (_lines?.Rail is { } carried)
            {
                objects.AddRange(carried.ViaductModels(HeightAt));
                // From here the portals' cuttings and hills stand in the ground (HeightAt), drawn by their quads' finer cut.
                MarkPortals(carried);
                objects.AddRange(carried.TunnelModels(HeightAt));
            }
            if (Fielded)
            {
                // After the settlements, which so stand where they would with no road, and the portals, whose cuttings no road climbs.
                Roads = GeneratedCrossings.Lay(this);
                if (_profile.Fields.TownRoad.Length > 0)
                {
                    Roads = LayTownRoad(Roads);
                }
                Streets = GeneratedTownRoads.Streets(this);
                Roads = Roads.Concat(Streets).ToList();
                Trestles = GeneratedTrestles.Lay(this);
                objects.AddRange(Trestles.SelectMany(b => b.Models()));
                _roads = GeneratedFarms.Index(this, Roads.SelectMany(r => GeneratedCrossings.Ribbon(r, r.Half.Max())).Select(GeneratedFarms.Plot.Of));
                if (camped || _profile.Farms.FarmsMax > 0 || _profile.CoalTowns.TownsMax > 0 || ForestCover.Lays(this))
                {
                    EnterSurvey();
                }
            }
            // On the ground the fort and the ruin levelled, and off the towns and the survey where a biome has both.
            if (GeneratedPortRoad.Lay(this) is { } portRoad)
            {
                Roads = Roads.Append(portRoad).ToList();
                _roads = GeneratedFarms.Index(this, Roads.SelectMany(r => GeneratedCrossings.Ribbon(r, r.Half.Max())).Select(GeneratedFarms.Plot.Of));
                EnterRoads(new[] { portRoad });
            }
            if (_profile.CoalTowns.TownsMax > 0 && _lines?.Rail is { } rail)
            {
                CoalTowns = GeneratedCoalTowns.Lay(this, rail, objects);
                Taken.Places.AddRange(CoalTowns);
                // From here the heaps stand in the ground (HeightAt), drawn by their quads' finer cut.
                foreach (var heap in CoalTowns.SelectMany(t => t.Heaps))
                {
                    foreach (var (qx, qz) in heap.Quads(this))
                    {
                        AddHeap(ref _heaps, (qz * _quads) + qx, heap);
                    }
                    foreach (var (qx, qz) in heap.Quads(this, HeapRingMetres))
                    {
                        AddHeap(ref _rings, (qz * _quads) + qx, heap);
                    }
                }
            }
            // The camps level their ground before the farms take it, the cut-overs planned first on the ground they read.
            var camps = new List<GeneratedCamps.Camp>();
            if (camped)
            {
                CutOvers = ForestCover.PlanCutOvers(this);
                camps = GeneratedCamps.Lay(this, objects);
                Taken.Kept.AddRange(camps.SelectMany(c => c.Quiet is { } q ? c.Keeps.Append(q) : c.Keeps));
                Taken.Crossed.AddRange(camps.SelectMany(c => c.Plots.Where(p => p.Crop == GeneratedFarms.Crop.Lane)));
            }
            // The farms after the towns, the rail and the camps, whose ground they keep off; their plots cut the quads they reach.
            if (_profile.Farms.FarmsMax > 0)
            {
                Farms = GeneratedFarms.Lay(this, objects);
                _plots = GeneratedFarms.Index(this, Farms);
                // The camps' tracks and the coal towns' roads join the lanes, the fields giving way to them.
                if (Farms.Count > 0)
                {
                    (camps, var given, var towns) = GeneratedCamps.Link(this, camps, Farms);
                    Farms = towns.Concat(given).ToList();
                    _plots = GeneratedFarms.Index(this, Farms);
                }
            }
            // The camps' ground joins the farms'.
            if (camps.Count > 0)
            {
                Camps = camps;
                Farms = Camps.Select(c => c.Ground).Concat(Farms).ToList();
                _plots = GeneratedFarms.Index(this, Farms);
            }
            // The plots as drawn. The lanes among them hold the camps' tracks, drawn anew since those entered.
            Taken.Crossed.Clear();
            foreach (var plot in Farms.SelectMany(f => f.Plots))
            {
                (plot.Crop == GeneratedFarms.Crop.Lane ? Taken.Crossed : Taken.Kept).Add(plot);
            }
        }

        // What the ridges stand on, before any height: the frame, the boxes every field holds off, and the ridges themselves.
        private Grid(SeamTiles tiles, TileSolver.Solution solved, (int Seed, int Repeat) of)
        {
            var (seed, repeat) = of;
            _tiles = tiles;
            _profile = tiles.Profile!;
            Centre = CentreOf(_profile);
            int per = tiles.Samples - 1;
            Seed = seed;
            Spacing = tiles.CellMetres / per;
            Samples = (ChunksPerSide * per) + 1;
            HalfExtent = ChunksPerSide * tiles.CellMetres * 0.5f;
            _quads = ChunksPerSide * tiles.Quads;
            _fold = repeat * per;
            _h = new float[Samples * Samples];
            _ground = new byte[_quads * _quads];
            var placed = solved.Cells;
            Placements = placed;
            Solved = solved;
            var pinned = new List<Rect2>();
            foreach (var pin in solved.Pins)
            {
                var (w, d) = tiles.SizeOf(pin.Tile, pin.Rotation);
                pinned.Add(new Rect2(Centre.X - HalfExtent + (pin.Col * tiles.CellMetres), Centre.Y - HalfExtent + (pin.Row * tiles.CellMetres),
                    w * tiles.CellMetres, d * tiles.CellMetres));
            }
            Pinned = pinned;
            SetPieces = GeneratedSetPieces.Read(tiles, placed, ChunksPerSide, new Vector2(Centre.X - HalfExtent, Centre.Y - HalfExtent));
            var dams = SetPieces.Where(s => s.Kind == SetPieceKind.Dam).ToList();
            var blocks = pinned.Concat(SetPieces.Select(s => s.Box)).ToList();
            Blocks = blocks;

            // Each large pad TileSolver.Lay laid, by its box's low cell. The fields hold off it as off a pin.
            int padTile = tiles.Tiles.Select(t => t.Name).ToList().IndexOf(PadTile);
            var pads = new List<Pad>();
            _held = new List<Rect2>(blocks);
            for (int cell = 0; cell < placed.Length; cell++)
            {
                var (tile, rot, dx, dz) = placed[cell];
                if (tile != padTile || dx != 0 || dz != 0)
                {
                    continue;
                }
                var (w, d) = tiles.SizeOf(tile, rot);
                var box = new Rect2(Centre.X - HalfExtent + (cell % ChunksPerSide * tiles.CellMetres), Centre.Y - HalfExtent + (cell / ChunksPerSide * tiles.CellMetres),
                    w * tiles.CellMetres, d * tiles.CellMetres);
                if (!pinned.Contains(box))
                {
                    _held.Add(box);
                    pads.Add(new Pad(PadSize.Large, new Vector3(box.GetCenter().X, 0f, box.GetCenter().Y), _profile.Pads.LargeMetres));
                }
            }
            Pads = pads;

            // The parallel ridges draw on their own layers (700 and up, noise channels 70 to 75), so no other field moves.
            _ridged = Hash(Seed, 0, 700) < _profile.ParallelRidges.SeedShare ? new ParallelRidges(this, _profile.ParallelRidges,
                RidgeHolds(blocks.Count).Where(b => !dams.Exists(d => d.Box == b)).ToList(), dams.ConvertAll(d => GeneratedSetPieces.DamCore(d, _profile.SetPieces))) : null;
        }

        /// <summary>The lumber camps and pirate hideouts, with their models, plots and landing strips; empty where the profile lays none.</summary>
        public IReadOnlyList<GeneratedCamps.Camp> Camps { get; } = Array.Empty<GeneratedCamps.Camp>();

        /// <summary>The forest's cut-overs as planned before the camps levelled their ground; null where none were planned here.</summary>
        public IReadOnlyList<ForestCover.CutOver>? CutOvers { get; }

        /// <summary>The valley farms with their fields, lanes and farmsteads; empty where the profile lays none.</summary>
        public IReadOnlyList<GeneratedFarms.Farm> Farms { get; } = Array.Empty<GeneratedFarms.Farm>();

        /// <summary>The farmsteads, towns, pirate bases and fly-through barns the grid laid; empty on a seed with no grid.</summary>
        public IReadOnlyList<GeneratedSettlements.Settlement> Settlements { get; } = Array.Empty<GeneratedSettlements.Settlement>();

        /// <summary>The coal towns at the rail's sidings, with their models and spoil heaps; empty where the profile lays none.</summary>
        public IReadOnlyList<GeneratedCoalTowns.Town> CoalTowns { get; } = Array.Empty<GeneratedCoalTowns.Town>();

        /// <summary>The survey grid's quarter-quarter lines across x, then z, each as its quad edge index and level. Level 0 is a
        /// quarter-quarter line, 1 a half-mile line, 2 a section line. Empty on a seed that lays no grid.</summary>
        public IReadOnlyList<(int Edge, int Level)> SurveyX { get; private set; } = Array.Empty<(int, int)>();

        /// <inheritdoc cref="SurveyX"/>
        public IReadOnlyList<(int Edge, int Level)> SurveyZ { get; private set; } = Array.Empty<(int, int)>();

        /// <summary>The tracks that are the town road (<see cref="GeneratedTownRoads"/>), each a quad side by its low corner and
        /// whether it runs along z. Empty where none runs.</summary>
        public IReadOnlyCollection<(int Ex, int Ez, bool AlongZ)> TownRoad { get; private set; } = Array.Empty<(int, int, bool)>();

        /// <summary>The towns' own streets among <see cref="Roads"/> (<see cref="GeneratedTownRoads.Streets"/>).</summary>
        public IReadOnlyList<GeneratedRoads.Road> Streets { get; } = Array.Empty<GeneratedRoads.Road>();

        /// <summary>The roads that carry the survey's tracks over the rail (<see cref="GeneratedCrossings"/>), and the towns'
        /// streets. Each draws in the picture of its half width: a track's, or the town road's or street's.</summary>
        public IReadOnlyList<GeneratedRoads.Road> Roads { get; } = Array.Empty<GeneratedRoads.Road>();

        /// <summary>Whether any quad is gravelled, a farmyard's, a harbour's or a coal town's.</summary>
        public bool Gravelled => _gravel != null;

        /// <summary>Whether the seed lays the survey grid.</summary>
        public bool Fielded => _fields != null;

        /// <summary>Whether the seed is a drought seed, whose fields carry scoured patches and drifted edges.</summary>
        public bool Drought => !float.IsNaN(_scourCut);

        /// <summary>The placed tiles' AI path pieces as world (x, z) polylines, port to hub. Meeting tiles' ports coincide.</summary>
        public IReadOnlyList<Vector2[]> Paths { get; } = Array.Empty<Vector2[]>();

        /// <summary>The objects the placed tiles stand on the ground, at their world positions and headings.</summary>
        public IReadOnlyList<PlacedObject> Objects { get; } = Array.Empty<PlacedObject>();

        /// <summary>The generated models <see cref="Apply"/> built, for <see cref="GeneratedModels.Wire"/>; empty on a
        /// grid laid with no mesh.</summary>
        public IReadOnlyList<GeneratedModels.Placed> Models { get; internal set; } = Array.Empty<GeneratedModels.Placed>();

        /// <summary>The texture stems those models draw, which <see cref="AddTextures"/> loads.</summary>
        public IReadOnlyCollection<string> ModelStems { get; internal set; } = Array.Empty<string>();

        /// <summary>The gamez node index of each building <see cref="Apply"/> stood, a tile object's copy or a generated
        /// model's root, which <see cref="HangarFootprints"/> keeps vegetation clear of. A line work (<see cref="SetPieceKit.IsWork"/>)
        /// is none. Empty on a grid laid with no mesh.</summary>
        public IReadOnlyCollection<int> ObjectNodes { get; internal set; } = Array.Empty<int>();

        /// <summary>The yard edge overlay's alpha, row by row from its far edge to the yard, as the world loaded it.
        /// Before the textures load it is null, and <see cref="Bare"/> keeps the cover off the yard quads alone.</summary>
        public (float[] Alpha, int Width, int Height)? YardEdge { get; internal set; }

        /// <summary><see cref="YardEdge"/> for a coal town's waste.</summary>
        public (float[] Alpha, int Width, int Height)? WasteEdge { get; internal set; }

        public int Seed { get; }

        /// <summary>The biome profile the grid was laid with, its tile set's.</summary>
        public BiomeProfile Profile => _profile;

        /// <summary>The solved tile and turn of each cell, row by row from the low x, low z corner.</summary>
        public IReadOnlyList<TileSolver.Placement> Placements { get; }

        /// <summary>The solve laid, with its pins where the solve finally put them.</summary>
        public TileSolver.Solution Solved { get; }

        /// <summary>The grid as a save keeps it, its tiles by name (PLAN-generated-worlds decision 21).</summary>
        public SavedGrid Saved => SavedGrid.Of(_tiles, Solved);

        public float Spacing { get; }

        public int Samples { get; }

        public float HalfExtent { get; }

        /// <summary>The world (x, z) the grid's middle lays at, its chapter's (<see cref="CentreOf"/>).</summary>
        public Vector2 Centre { get; }

        /// <summary>The highest ground anywhere on the grid, metres.</summary>
        public float Highest { get; } = float.MinValue;

        /// <summary>The width of the outer strip the map edge repeats, metres.</summary>
        public float BorderMetres => _fold * Spacing;

        /// <summary>The world area (x, z) each pinned tile's box covers, where the solve laid it.</summary>
        public IReadOnlyList<Rect2> Pinned { get; }

        /// <summary>The set pieces this world holds, at most one of each kind.</summary>
        public IReadOnlyList<SetPiece> SetPieces { get; private set; }

        /// <summary>The quads along one side of the grid.</summary>
        public int Quads => _quads;

        /// <summary>The stone shapes <see cref="Apply"/> added to the gamez, empty on a grid laid with no mesh.</summary>
        public IReadOnlyList<int> StoneMeshes { get; internal set; } = Array.Empty<int>();

        /// <summary>The edge overlays' materials SceneBuilder draws on an instance of their own, which stops at the 3D Scenery
        /// word's <see cref="BiomeProfile.GroundEdgeTune.EdgeMetres"/>. Null when no word stops them.</summary>
        public IReadOnlySet<int>? EdgeMaterials { get; internal set; }

        /// <summary>The beach palm strip (<see cref="BiomeProfile.BeachPalmTune"/>) the clutter's templates stamp though nothing
        /// draws it, laid by <see cref="Apply"/>. It is empty on a grid laid with no mesh or a profile with no strip.</summary>
        public IReadOnlyList<ClutterBuilder.TemplateTriangle> TemplateGround { get; internal set; } = Array.Empty<ClutterBuilder.TemplateTriangle>();

        /// <summary>The other chapters' textures the world's copies and paints draw with, which <see cref="AddTextures"/>
        /// borrows from each chapter's archive. Empty on a grid laid with no mesh.</summary>
        public IReadOnlyCollection<Borrowing> Borrowed { get; internal set; } = Array.Empty<Borrowing>();

        /// <summary>The mesh quads of sea on the grid.</summary>
        public int WaterQuads { get; }

        /// <summary>The mesh quads of beach on the grid (<see cref="BiomeProfile.BeachTop"/>).</summary>
        public int BeachQuads { get; }

        /// <summary>The tiles' sand and scrub quads the hills tip past <see cref="BiomeProfile.RockSlope"/>, drawn as rock.</summary>
        public int SteepQuads { get; }

        /// <summary>The volcanic cones as landmarks a mission can name, the active volcano first on a seed that has one
        /// (PLAN-generated-biomes B10). Empty where the profile lays no cone.</summary>
        public IReadOnlyList<Landmark> Landmarks { get; } = Array.Empty<Landmark>();

        /// <summary>The flat base pads the world laid (PLAN-generated-biomes C15), the large ones first, then medium and small.
        /// A cone's pad is its landmark's, not listed here.</summary>
        public IReadOnlyList<Pad> Pads { get; }

        /// <summary>The butte the grid laid, null on a seed with none.</summary>
        public ButteSite? Butte { get; }

        /// <summary>The caprock mesas the grid laid, empty on a seed with none.</summary>
        public IReadOnlyList<ButteSite> Mesas { get; } = Array.Empty<ButteSite>();

        /// <summary>The parallel ridges' field on a seed that lays them (its strike and steep side), null elsewhere.</summary>
        public ParallelRidges? ParallelRidges => _ridged;

        /// <summary>The world's rivers and creeks, carved into the ground and drawn as bed ribbons; null on a seed with none.</summary>
        public GeneratedLines? Lines => _lines;

        /// <summary>Each parallel ridge's crest line and saddles as the solved ground carries them, for the line layers and
        /// placers to read. Empty on a seed with no ridges.</summary>
        public IReadOnlyList<ParallelRidges.RidgeLine> RidgeLines { get; } = Array.Empty<ParallelRidges.RidgeLine>();

        /// <summary>Each valley's floor line between parallel ridges, downhill, with its fall. Empty on a seed with no ridges.</summary>
        public IReadOnlyList<ParallelRidges.ValleyLine> ValleyLines { get; } = Array.Empty<ParallelRidges.ValleyLine>();

        /// <summary>The gaps cut through the parallel ridges, where a held box sat on one. Empty on a seed with no ridges.</summary>
        public IReadOnlyList<ParallelRidges.Gap> RidgeGaps => _ridged?.Gaps ?? Array.Empty<ParallelRidges.Gap>();

        /// <summary>The breaks' depth on this seed, metres, 0 on a seed with none.</summary>
        public float BreaksDepth => _breaks?.Depth ?? 0f;

        /// <summary>The active volcano, its position the vent its puffers emit at; null on a seed without one.</summary>
        public Landmark? Volcano => Landmarks.Count > 0 && Landmarks[0].Kind == VolcanoKind ? Landmarks[0] : null;

        /// <summary>Every box a feature keeps off: the pinned tiles', then the set pieces'.</summary>
        internal IReadOnlyList<Rect2> Blocks { get; private set; }

        /// <summary>The section tracks' ways down through the breaks (<see cref="GeneratedDescents"/>). Empty where none are open.</summary>
        internal IReadOnlyList<GeneratedDescents.Descent> Descents { get; } = Array.Empty<GeneratedDescents.Descent>();

        /// <summary>The town road's trestles over the river (<see cref="GeneratedTrestles"/>). Empty where it crosses none.</summary>
        internal IReadOnlyList<GeneratedTrestles.Trestle> Trestles { get; } = Array.Empty<GeneratedTrestles.Trestle>();

        /// <summary>How many of <see cref="Objects"/>, the first, the tiles themselves stand. The rest belong to the features laid after.</summary>
        internal int TileObjects { get; }

        /// <summary>The farmsteads either layout laid, the survey grid's first, which the fences and trees stand at.</summary>
        internal IEnumerable<GeneratedFarms.Farmstead> Farmsteads => Settlements
            .Where(s => s.Kind is GeneratedSettlements.Farm or GeneratedSettlements.Derelict or GeneratedSettlements.Base)
            .Select(s => GeneratedFarms.Farmstead.Of(this, s)).Concat(Farms.Where(f => f.Yard != null).Select(f => GeneratedFarms.Farmstead.Of(this, f)));

        /// <summary>The ground the features laid so far took, which every later placer asks before it takes its own.</summary>
        internal TakenGround Taken { get; } = new();

        /// <summary>Half the side of a crater's lip square round its vent, the crater's radius in whole mesh quads. C3's
        /// <c>crateredge</c> spans 128 m round its 112 m crater.</summary>
        internal float CraterLip => MathF.Ceiling(_profile.Volcanoes.CraterMetres / MeshMetres) * MeshMetres;

        /// <summary>Degrees the rock's texture turns from world x: the profile's turn plus the strike's heading.</summary>
        internal float RockTurn => _profile.RockTurn + (_ridged?.Heading ?? 0f);

        /// <summary>The rock faces' frayed outline, ledges and talus, null where the profile's <c>rock_face</c> group is off.</summary>
        internal RockFace? Face => _profile.RockFace.CutMetres > 0f ? _face ??= new RockFace(this, _profile.RockFace) : null;

        /// <summary>The ground height under a world point on the chunk mesh's triangles, not the finer samples the mesh
        /// skips. Each <see cref="MeshMetres"/> quad splits from its low corner to its high one.</summary>
        public float HeightAt(float x, float z)
        {
            float u = (x - Centre.X + HalfExtent) / MeshMetres, v = (z - Centre.Y + HalfExtent) / MeshMetres;
            int a = (int)MathF.Floor(u), b = (int)MathF.Floor(v);
            float fu = u - a, fv = v - b;
            var heaps = HeapsOn(a, b);
            var portal = PortalAt(a, b) ? _lines!.Rail : null;
            if (heaps == null && portal == null)
            {
                return Plain(a, b, fu, fv);
            }
            return CutHeight(x, z, a, b, fu, fv, heaps, portal);
        }

        /// <summary>Whether the mesh quad under a world point is rock ground.</summary>
        public bool RockAt(float x, float z) => GroundUnder(x, z) == Ground.Rock;

        /// <summary>The paved quads (an airfield's runway, taxiway and apron) as one rectangle per run along a row of quads, in
        /// world XZ, counter-clockwise.</summary>
        public IEnumerable<Vector2[]> PavedOutlines()
        {
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            for (int qz = 0; qz < _quads; qz++)
            {
                for (int qx = 0; qx < _quads; qx++)
                {
                    if (GroundAt(qx, qz) != Ground.Paved)
                        continue;
                    int end = qx;
                    while (end + 1 < _quads && GroundAt(end + 1, qz) == Ground.Paved)
                        end++;
                    float a = x0 + (qx * MeshMetres), b = x0 + ((end + 1) * MeshMetres), z = z0 + (qz * MeshMetres);
                    yield return HangarFootprints.Hull(new[] { new Vector2(a, z), new Vector2(b, z), new Vector2(b, z + MeshMetres), new Vector2(a, z + MeshMetres) });
                    qx = end;
                }
            }
        }

        /// <summary>The open ground round the airfield that no vegetation grows on: each of <see cref="PavedOutlines"/> grown
        /// by <see cref="AirfieldClearM"/>, in world XZ, counter-clockwise. Empty where nothing is paved.</summary>
        public IEnumerable<Vector2[]> AirfieldClearing() =>
            PavedOutlines().Select(o => HangarFootprints.Grow(o, AirfieldClearM));

        /// <summary>Whether a paved quad (an airfield's runway, taxiway or apron) meets the circle of
        /// <paramref name="radius"/> round a world point.</summary>
        public bool PavedNear(float x, float z, float radius)
        {
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            for (int qz = (int)MathF.Floor((z - radius - z0) / MeshMetres); qz <= (int)MathF.Floor((z + radius - z0) / MeshMetres); qz++)
            {
                for (int qx = (int)MathF.Floor((x - radius - x0) / MeshMetres); qx <= (int)MathF.Floor((x + radius - x0) / MeshMetres); qx++)
                {
                    float nx = Math.Clamp(x, x0 + (qx * MeshMetres), x0 + ((qx + 1) * MeshMetres));
                    float nz = Math.Clamp(z, z0 + (qz * MeshMetres), z0 + ((qz + 1) * MeshMetres));
                    if (GroundAt(qx, qz) == Ground.Paved && new Vector2(nx - x, nz - z).Length() <= radius)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The paints the tile under a world point lays over it, in the tile's order. Each comes with the
        /// texture coordinate of any world (x, z) on it, read in the tile's unturned frame.</summary>
        public List<(SeamTiles.TilePaint Paint, Func<float, float, Vector2> Uv)> PaintsAt(float x, float z)
        {
            var found = new List<(SeamTiles.TilePaint, Func<float, float, Vector2>)>();
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            int col = (int)MathF.Floor((x - x0) / _tiles.CellMetres), row = (int)MathF.Floor((z - z0) / _tiles.CellMetres);
            if (col < 0 || row < 0 || col >= ChunksPerSide || row >= ChunksPerSide)
            {
                return found;
            }
            var (tile, rot, dx, dz) = Placements[(row * ChunksPerSide) + col];
            float lowX = x0 + ((col - dx) * _tiles.CellMetres), lowZ = z0 + ((row - dz) * _tiles.CellMetres);
            var (lx, lz) = _tiles.Unturn(tile, rot, x - lowX, z - lowZ);
            foreach (var paint in _tiles.Tiles[tile].Paints.Where(p => p.Covers(lx, lz)))
            {
                found.Add((paint, (px, pz) =>
                {
                    var (ux, uz) = _tiles.Unturn(tile, rot, px - lowX, pz - lowZ);
                    return paint.Uv(ux, uz);
                }
                ));
            }
            return found;
        }

        /// <summary>Whether a world point is under the sea: a sea quad, or a shore quad's ground below y = 0.</summary>
        public bool WaterAt(float x, float z) => GroundUnder(x, z) == Ground.Water || HeightAt(x, z) < 0f;

        /// <summary>The ridges of the world <paramref name="solved"/> gives, uncut by its river, without building the rest of it.</summary>
        internal static ParallelRidges? RidgesOf(SeamTiles tiles, TileSolver.Solution solved, int seed, int repeat) => new Grid(tiles, solved, (seed, repeat))._ridged;

        /// <summary>Whether a world point lies on a base pad's level ground, out to its ragged rim's middle (C15).</summary>
        internal bool PadAt(float x, float z) => Pads.Any(p => new Vector2(p.Position.X - x, p.Position.Z - z).Length() < 1.15f * p.Radius);

        /// <summary>World points <paramref name="step"/> samples (256 m) apart in an order seeded by <paramref name="layer"/>, each
        /// <paramref name="clear"/> metres or more inside the border strip. The pads look for ground there, as does a camp
        /// with no valley or cut-over.</summary>
        internal IEnumerable<Vector2> SeededSites(float clear, int layer, int step = 8)
        {
            int margin = _fold + (int)MathF.Ceiling(clear / Spacing);
            var sites = new List<(float Rank, Vector2 At)>();
            for (int j = margin; j < Samples - margin; j += step)
            {
                for (int i = margin; i < Samples - margin; i += step)
                {
                    sites.Add((Hash(i, j, layer), new Vector2(Centre.X - HalfExtent + (i * Spacing), Centre.Y - HalfExtent + (j * Spacing))));
                }
            }
            return sites.OrderBy(s => s.Rank).Select(s => s.At);
        }

        /// <summary>Whether a feature with no line or cut-over to stand by may level a world point. It is dry ground as a pad's, off the
        /// landforms, and <paramref name="keep"/> metres off every pin, large pad's outpost and model standing there.</summary>
        internal bool OpenAt(float x, float z, float keep) => !_held.Exists(b => b.Grow(keep).HasPoint(new Vector2(x, z))) && UnbuiltAt(x, z, keep);

        /// <summary>Whether a world point is dry ground as a pad's, off the landforms and <paramref name="keep"/> metres off every
        /// model standing there. A pin's or a large pad's open ground counts.</summary>
        internal bool UnbuiltAt(float x, float z, float keep) => DryAt(x, z, HeightAt(x, z)) && !NearLandform(x, z, 0f) && StandsClear(x, z, keep);

        /// <summary>Whether a world point lies <paramref name="keep"/> metres or more off every model standing there.</summary>
        internal bool StandsClear(float x, float z, float keep) => !Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < o.Radius + keep);

        /// <summary>A world point's signed distance to the drawn waterline, metres: below 0 on land, above under the sea. Exact
        /// within two quads of the waterline, <see cref="float.MaxValue"/> (signed) past them.</summary>
        internal float ShoreDistance(float x, float z)
        {
            _waterline ??= Waterline();
            var at = new Vector2(x, z);
            int a = (int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), b = (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres);
            float best = float.MaxValue;
            for (int qz = Math.Max(0, b - 2); qz <= Math.Min(_quads - 1, b + 2); qz++)
            {
                for (int qx = Math.Max(0, a - 2); qx <= Math.Min(_quads - 1, a + 2); qx++)
                {
                    foreach (var (s, e) in _waterline[(qz * _quads) + qx] ?? Enumerable.Empty<(Vector2, Vector2)>())
                    {
                        // The nearest point on the piece, by hand: Geometry2D needs the engine.
                        var along = e - s;
                        float f = along.LengthSquared() > 0f ? Math.Clamp((at - s).Dot(along) / along.LengthSquared(), 0f, 1f) : 0f;
                        best = Math.Min(best, at.DistanceTo(s + (along * f)));
                    }
                }
            }
            return HeightAt(x, z) >= 0f ? -best : best;
        }

        /// <summary>Whether no waterline piece lies in any quad <see cref="ShoreDistance"/> reads for a point between (x0, z0)
        /// and (x1, z1). Every such read is then <see cref="float.MaxValue"/>, signed by its side.</summary>
        internal bool NoWaterlineNear(float x0, float z0, float x1, float z1)
        {
            _waterline ??= Waterline();
            int Quad(float metres, float centre) => (int)MathF.Floor((metres - centre + HalfExtent) / MeshMetres);
            int a0 = Quad(x0, Centre.X), a1 = Quad(x1, Centre.X), b0 = Quad(z0, Centre.Y), b1 = Quad(z1, Centre.Y);
            for (int qz = Math.Max(0, b0 - 2); qz <= Math.Min(_quads - 1, b1 + 2); qz++)
            {
                for (int qx = Math.Max(0, a0 - 2); qx <= Math.Min(_quads - 1, a1 + 2); qx++)
                {
                    if (_waterline[(qz * _quads) + qx] is { Count: > 0 })
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        // Past the grid's edge stand the continuation's copies of the border tiles. A normal on the
        // edge reads its neighbour there, and further out the grid clamps.
        internal float At(int i, int j)
        {
            i = Math.Clamp(i < 0 ? i + _fold : i >= Samples ? i - _fold : i, 0, Samples - 1);
            j = Math.Clamp(j < 0 ? j + _fold : j >= Samples ? j - _fold : j, 0, Samples - 1);
            return _h[(j * Samples) + i];
        }

        internal Ground GroundAt(int qx, int qz) => (Ground)_ground[(Math.Clamp(qz, 0, _quads - 1) * _quads) + Math.Clamp(qx, 0, _quads - 1)];

        /// <summary>A quad's ground as its tile wrote it, before the beach, rock and crater rules (<see cref="GroundAt"/>).</summary>
        internal Ground TileGroundAt(int qx, int qz) => (Ground)_tileGround[(Math.Clamp(qz, 0, _quads - 1) * _quads) + Math.Clamp(qx, 0, _quads - 1)];

        /// <summary>How far a world point lies inside the reef line, metres: above 0 on the lagoon's side, below it seaward.
        /// It is <see cref="float.MinValue"/> with no reef.</summary>
        internal float ReefDistance(float x, float z)
        {
            if (_profile.Reefs.Metres <= 0f)
            {
                return float.MinValue;
            }
            _reef ??= Reefs();
            return Bilinear(_reef, x, z);
        }

        /// <summary>Where the jungle valleys draw scrub at a world point, in units of the profile's soft metres. It is 0 and
        /// above where the land stands <see cref="BiomeProfile.JungleTune.ValleyBelow"/> under the mean round it, and
        /// <see cref="float.MinValue"/> where the profile lays none.</summary>
        internal float Jungle(float x, float z) => _valley == null ? float.MinValue
            : (Bilinear(_valley, x, z) - HeightAt(x, z) - _profile.Jungle.ValleyBelow) / _profile.Jungle.ValleySoft;

        /// <summary>Whether a world point is a lagoon's water: under the sea and inside a reef line.</summary>
        internal bool LagoonAt(float x, float z) => HeightAt(x, z) <= 0f && ReefDistance(x, z) > 0f;

        /// <summary>Where rock (<paramref name="rock"/>) or else scrub draws at a world point: 0 and above on that ground.
        /// It is linear over each mesh triangle, split as <see cref="HeightAt"/> splits it.</summary>
        internal float EdgeField(float x, float z, bool rock) => Lattice(rock ? 0 : 1, x, z);

        /// <summary>Metres from a world point to its <see cref="EdgeField"/>'s 0 contour, negative outside, at most
        /// <paramref name="reach"/>. The noise's clamp holds plateaus just under 0. Read over its slope, the field put a
        /// plateau's rim inside an edge's fade with no edge in reach, which drew blades.</summary>
        internal float EdgeMetres(float x, float z, bool rock, float reach)
        {
            _edges ??= Edges();
            var f = _edges[rock ? 0 : 1];
            int n = _quads + 1;
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent, best = reach;
            var p = new Vector2(x, z);
            int a0 = Math.Max(0, (int)MathF.Floor((x - reach - x0) / MeshMetres)), a1 = Math.Min(_quads - 1, (int)MathF.Floor((x + reach - x0) / MeshMetres));
            int b0 = Math.Max(0, (int)MathF.Floor((z - reach - z0) / MeshMetres)), b1 = Math.Min(_quads - 1, (int)MathF.Floor((z + reach - z0) / MeshMetres));
            for (int b = b0; b <= b1; b++)
            {
                for (int a = a0; a <= a1; a++)
                {
                    // A cell the contour misses, or wholly farther than the nearest crossing yet, cannot be nearer.
                    bool up = f[(b * n) + a] >= 0f;
                    float ox = MathF.Max(0f, MathF.Max(x0 + (a * MeshMetres) - x, x - x0 - ((a + 1) * MeshMetres)));
                    float oz = MathF.Max(0f, MathF.Max(z0 + (b * MeshMetres) - z, z - z0 - ((b + 1) * MeshMetres)));
                    if ((up == f[(b * n) + a + 1] >= 0f && up == f[((b + 1) * n) + a] >= 0f && up == f[((b + 1) * n) + a + 1] >= 0f)
                        || (ox * ox) + (oz * oz) >= best * best)
                    {
                        continue;
                    }
                    // The two triangles Lattice splits the cell into, (0,0) (0,1) (1,1) and (0,0) (1,0) (1,1).
                    foreach (var (da, db) in new[] { (0, 1), (1, 0) })
                    {
                        var corners = new[] { (a, b), (a + da, b + db), (a + 1, b + 1) };
                        var cut = new List<Vector2>(2);
                        for (int e = 0; e < 3; e++)
                        {
                            var (i, j) = (corners[e], corners[(e + 1) % 3]);
                            float vi = f[(i.Item2 * n) + i.Item1], vj = f[(j.Item2 * n) + j.Item1];
                            if ((vi >= 0f) != (vj >= 0f))
                            {
                                var pi = new Vector2(x0 + (i.Item1 * MeshMetres), z0 + (i.Item2 * MeshMetres));
                                var pj = new Vector2(x0 + (j.Item1 * MeshMetres), z0 + (j.Item2 * MeshMetres));
                                cut.Add(pi.Lerp(pj, vi / (vi - vj)));
                            }
                        }
                        if (cut.Count == 2)
                        {
                            var run = cut[1] - cut[0];
                            float s = run.LengthSquared() > 0f ? Math.Clamp((p - cut[0]).Dot(run) / run.LengthSquared(), 0f, 1f) : 0f;
                            best = Math.Min(best, (cut[0] + (run * s)).DistanceTo(p));
                        }
                    }
                }
            }
            return Lattice(rock ? 0 : 1, x, z) >= 0f ? best : -best;
        }

        /// <summary>The share of rock quads round the mesh vertices at a world point, 0 to 1, read as <see cref="EdgeField"/> is.</summary>
        internal float RockShare(float x, float z) => Lattice(2, x, z);

        /// <summary>The field rock draws on, 0 and above: the face's frayed outline where there is one, else the edge field.</summary>
        internal float RockField(float x, float z) => Face?.Outer(x, z) ?? EdgeField(x, z, true);

        /// <summary>How shallow the sea is at a world point, 0 to 1: near the coast by the profile's
        /// <see cref="BiomeProfile.ShallowsTune"/> and inside a reef line. Its tint lightens toward white with it.</summary>
        internal float Shallowness(float x, float z)
        {
            var s = _profile.Shallows;
            if (s.FarMetres <= 0f)
            {
                return 0f;
            }
            _shallow ??= BoxShare(h => h > 0f ? 1f : 0f, s.FarMetres);
            float u = Math.Clamp((x - Centre.X + HalfExtent) / Spacing, 0f, Samples - 1.001f), v = Math.Clamp((z - Centre.Y + HalfExtent) / Spacing, 0f, Samples - 1.001f);
            int a = (int)u, b = (int)v, k = (b * Samples) + a;
            float fu = u - a, fv = v - b;
            float lo = _shallow[k] + ((_shallow[k + 1] - _shallow[k]) * fu), hi = _shallow[k + Samples] + ((_shallow[k + Samples + 1] - _shallow[k + Samples]) * fu);
            // A straight coast's land share within the far metres reads (far - d) / 2 far, so this is d off it.
            float off = s.FarMetres * (1f - (2f * (lo + ((hi - lo) * fv))));
            float lagoon = _profile.Reefs.Metres > 0f ? Mathf.SmoothStep(-_profile.Reefs.FadeMetres, 0f, ReefDistance(x, z)) : 0f;
            return Math.Max(1f - Mathf.SmoothStep(s.NearMetres, s.FarMetres, off), lagoon);
        }

        /// <summary>Whether a world point stands on an islet inside a reef line: land of a few quads with lagoon water about it.
        /// No plant stands there.</summary>
        internal bool LagoonIsletAt(float x, float z)
        {
            if (_profile.Reefs.Metres <= 0f)
            {
                return false;
            }
            _islets ??= Islets();
            int n = _quads + 1;
            int a = Math.Clamp((int)MathF.Round((x - Centre.X + HalfExtent) / MeshMetres), 0, _quads), b = Math.Clamp((int)MathF.Round((z - Centre.Y + HalfExtent) / MeshMetres), 0, _quads);
            return _islets[(b * n) + a];
        }

        /// <summary>The density noise's factor at a world point (<see cref="DensityFactor"/>).</summary>
        internal float Density(float x, float z) => DensityFactor(_profile.Density, Noise(x, z, _profile.Density.Metres, 2));

        /// <summary>Smooth world-scale noise, about 0.5 give or take 0.15, one lattice point per
        /// <paramref name="metres"/>. Inside the border block the position mirrors about the
        /// block's middle, so the block's two sides read alike and its repeats meet.</summary>
        internal float Noise(float x, float z, float metres, int channel) =>
            Fbm(FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing), metres, channel);

        /// <summary>Value noise of <paramref name="octaves"/> octaves at unfolded metres, about 0.5 give or take 0.15, on
        /// layers channel * 8 and up.</summary>
        internal float Fbm(float x, float z, float metres, int channel, int octaves = 3)
        {
            float sum = 0f, weight = 0.5f, total = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise(x / metres, z / metres, (channel * 8) + o) * weight;
                total += weight;
                metres *= 0.5f;
                weight *= 0.5f;
            }
            return sum / total;
        }

        /// <summary>0..1 from a lattice point, the seed and the layer: integer mixing, the same on every machine.</summary>
        internal float Hash(int x, int z, int layer)
        {
            unchecked
            {
                uint h = ((uint)Seed * 0x9E3779B1u) ^ ((uint)x * 0x85EBCA6Bu);
                h = ((h << 13) | (h >> 19)) ^ ((uint)z * 0xC2B2AE35u);
                h = ((h << 17) | (h >> 15)) ^ ((uint)layer * 0x27D4EB2Fu);
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        /// <summary>The hill country's height over the tile ground at a world point, before the pinned hold and
        /// <see cref="HillWeight"/>. 0 outside the hill regions.</summary>
        internal float Hill(float x, float z)
        {
            var h = _profile.Hills;
            return Crests(x, z, h.Metres, h.Depth, h.Warp, h.RidgeWidth, (h.RegionMetres, h.RegionAbove, h.RegionSoft), 7, out _);
        }

        /// <summary>The highlands' lift and ridges over the tile ground at a world point, before they grow in from the sea and
        /// the pinned hold. It is 0 outside the highland regions and where the profile lays none.</summary>
        internal float Highland(float x, float z)
        {
            var r = _profile.Ridges;
            if (r.Lift <= 0f && r.Depth <= 0f)
            {
                return 0f;
            }
            // Channels 16 to 19: 11 and 12 are the plateau channels', and Channel's site hashes take layers 120 and 121.
            float ridge = Crests(x, z, r.Metres, r.Depth, r.Warp, r.RidgeWidth, (r.RegionMetres, r.RegionAbove, r.RegionSoft), 16, out float region);
            return (r.Lift * region) + ridge;
        }

        /// <summary>Whether a world point lies on a cone's crater or its lip, the rock that draws in the profile's
        /// <see cref="BiomeProfile.VolcanoTune.CraterTexture"/>.</summary>
        internal bool CraterAt(float x, float z) => CraterVent(x, z) != null;

        /// <summary>The vent of the crater whose lip square holds a world point, null off every crater.</summary>
        internal Vector2? CraterVent(float x, float z)
        {
            float lip = CraterLip;
            foreach (var c in _cones)
            {
                if (c.Crater && MathF.Abs(x - c.X) < lip && MathF.Abs(z - c.Z) < lip)
                {
                    return new Vector2(c.X, c.Z);
                }
            }
            return null;
        }

        /// <summary>A plateau channel's weight at a world point as the grid laid it, bilinear between the samples. It is 1 on
        /// a bed's middle and 0 past its edge, off plateau tops, on pinned tiles and off the grid.</summary>
        internal float Bed(float x, float z)
        {
            float u = (x - Centre.X + HalfExtent) / Spacing, v = (z - Centre.Y + HalfExtent) / Spacing;
            if (u < 0f || v < 0f || u > Samples - 1 || v > Samples - 1)
            {
                return 0f;
            }
            int i = Math.Min((int)u, Samples - 2), j = Math.Min((int)v, Samples - 2);
            float fu = u - i, fv = v - j;
            float low = Mathf.Lerp(_wash[(j * Samples) + i], _wash[(j * Samples) + i + 1], fu);
            float high = Mathf.Lerp(_wash[((j + 1) * Samples) + i], _wash[((j + 1) * Samples) + i + 1], fu);
            return Mathf.Lerp(low, high, fv);
        }

        /// <summary>Whether <see cref="Bed"/> can be above 0 anywhere in the ground box (x0, z0, x1, z1): a channel sample
        /// it reads there is. Each <see cref="BedPlants"/> weight is 0 where the bed is 0, so a false answer skips the box.</summary>
        internal bool BedReaches(float x0, float z0, float x1, float z1)
        {
            _bedSum ??= BedSum();
            // As Bed indexes its cell, widened a sample each way past any rounding of the points read.
            int Index(float metres, float centre, int widen) =>
                Math.Clamp((int)MathF.Floor((metres - centre + HalfExtent) / Spacing) + widen, 0, Samples - 1);
            int i0 = Index(x0, Centre.X, -1), i1 = Index(x1, Centre.X, 2), j0 = Index(z0, Centre.Y, -1), j1 = Index(z1, Centre.Y, 2);
            int n = Samples + 1;
            return _bedSum[((j1 + 1) * n) + i1 + 1] - _bedSum[(j0 * n) + i1 + 1] - _bedSum[((j1 + 1) * n) + i0] + _bedSum[(j0 * n) + i0] > 0;
        }

        /// <summary>The plateau channels' weight at a world point, before the plateau gate and the pinned hold. It is 1 on a
        /// bed and falls to 0 the profile's <see cref="BiomeProfile.ChannelTune.HalfWidth"/> off it, as an arroyo's does. Laid everywhere, as the hills are.</summary>
        internal float Channel(float x, float z)
        {
            // Warped after the fold, so the border block's two sides still read alike.
            float fx = FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), fz = FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing);
            var c = _profile.Channels;
            Vector2 Warp(float wx, float wz) => new Vector2(
                wx + (c.Meander * (Fbm(wx, wz, c.Bend, 11) - 0.5f) / 0.15f),
                wz + (c.Meander * (Fbm(wx, wz, c.Bend, 12) - 0.5f) / 0.15f)) / c.Metres;
            var p = Warp(fx, fz);

            // One site jittered in each lattice cell. The beds are the kept edges between neighbouring sites' cells.
            int cx = (int)MathF.Floor(p.X), cz = (int)MathF.Floor(p.Y), near = 0;
            Span<Vector2> sites = stackalloc Vector2[9];
            for (int k = 0; k < 9; k++)
            {
                int i = cx + (k % 3) - 1, j = cz + (k / 3) - 1;
                sites[k] = new Vector2(i + Hash(i, j, 120), j + Hash(i, j, 121));
                near = (sites[k] - p).LengthSquared() < (sites[near] - p).LengthSquared() ? k : near;
            }

            // The nearest kept edge: the bisector between the nearest site and another, kept by a hash of the pair either side reads.
            float edge = float.MaxValue;
            var normal = Vector2.Zero;
            for (int k = 0; k < 9; k++)
            {
                int di = (k % 3) - (near % 3), dj = (k / 3) - (near / 3), flip = di < 0 || (di == 0 && dj < 0) ? -1 : 1;
                if (k == near || Hash((2 * cx) + (near % 3) + (k % 3), (2 * cz) + (near / 3) + (k / 3), 200 + (flip * ((di * 5) + dj))) >= c.Keep)
                {
                    continue;
                }
                var across = sites[k] - sites[near];
                float d = ((p - sites[k]).LengthSquared() - (p - sites[near]).LengthSquared()) / (2f * across.Length());
                (edge, normal) = d < edge ? (d, across.Normalized()) : (edge, normal);
            }

            // Most ground lies far from any bed, which the warp's stretch cannot bring within reach, so it skips reading the stretch.
            if (edge * c.Metres > 4f * c.HalfWidth)
            {
                return 0f;
            }

            // Metres along the ground: the warped distance over the warp's stretch across the edge, so the warp keeps the width.
            var (alongX, alongZ) = (Warp(fx + 8f, fz) - p, Warp(fx, fz + 8f) - p);
            float stretch = new Vector2(normal.Dot(alongX), normal.Dot(alongZ)).Length() * c.Metres / 8f;
            return 1f - Mathf.SmoothStep(0f, c.HalfWidth, edge * c.Metres / Math.Max(stretch, 1e-6f));
        }

        /// <summary>The share of the way from the ground down to the breaks' floor cut at a world point, before the pinned hold.
        /// It is 1 on the floor and falls over the walls and along the side gullies to the band's edge. A seed with no breaks reads 0.</summary>
        internal float BreaksAt(float x, float z)
        {
            if (_breaks is not { } b)
            {
                return 0f;
            }
            var t = _profile.Breaks;
            var (s, d) = BreaksPlace(b, x, z);
            float off = MathF.Abs(d);
            if (off >= t.BandMetres)
            {
                return 0f;
            }
            float main = 1f - Mathf.SmoothStep(t.FloorMetres, t.FloorMetres + t.WallMetres, off);
            float taper = 1f - Mathf.SmoothStep(t.FloorMetres + (0.5f * t.WallMetres), t.BandMetres, off);
            // Gullies along the middle contour of a noise stretched three times across the draw, so they run down into it.
            float u = s + (t.GullyWarp * (Fbm(s, d, t.GullyMetres, 51) - 0.5f) / 0.15f);
            float n = (Fbm(u, d / 3f, t.GullyMetres, 52, octaves: 2) - 0.5f) / 0.15f;
            float gully = 0.5f + (0.5f * MathF.Cos(MathF.PI * Math.Min(MathF.Sqrt((n * n) + 0.02f) / t.GullyWidth, 1f)));
            return Math.Max(main, taper * gully);
        }

        /// <summary>Metres a world point lies off the breaks' middle, signed by its side. 0 on a seed with no breaks.</summary>
        internal float BreaksOff(Vector2 p) => _breaks is { } b ? BreaksPlace(b, p.X, p.Y).Off : 0f;

        /// <summary>The breaks' middle from one border block's mirror to the other's, downstream, a point about every
        /// <paramref name="step"/> metres with its floor's height. Empty on a seed with no breaks.</summary>
        internal List<(Vector2 At, float Floor)> BreaksMiddle(float step)
        {
            if (_breaks is not { } b)
            {
                return new List<(Vector2 At, float Floor)>();
            }
            var (from, to) = BreaksSpan(b, HalfExtent - (0.5f * BorderMetres), step);
            var line = Enumerable.Range(0, (int)MathF.Round((to - from) / step) + 1).Select(k => from + (k * step)).Select(s => (Centre + BreaksPoint(b, s), b.Floor(s))).ToList();
            if (b.Fall < 0f)
            {
                line.Reverse();
            }
            return line;
        }

        /// <summary>The field a quad draws, <see cref="Field.None"/> off the grid's fields.</summary>
        internal Field FieldAt(int qx, int qz) =>
            _fields == null || qx < 0 || qz < 0 || qx >= _quads || qz >= _quads ? Field.None : (Field)(_fields[(qz * _quads) + qx] & 0x7F);

        /// <summary>Whether a field quad's rows are turned 90 degrees: its u and v swap. Neighbouring fields alternate.</summary>
        internal bool TurnedAt(int qx, int qz) => FieldAt(qx, qz) != Field.None && (_fields![(qz * _quads) + qx] & 0x80) != 0;

        /// <summary>Where a drought seed's fields are scoured at a world point: 0 and above there, <see cref="float.MinValue"/>
        /// on a seed with no drought.</summary>
        internal float Scour(float x, float z) => Drought ? Noise(x, z, _profile.Fields.ScourMetres, 27) - _scourCut : float.MinValue;

        /// <summary>Whether a dirt track runs along the side of quad (<paramref name="qx"/>, <paramref name="qz"/>) toward its
        /// neighbour (<paramref name="dx"/>, <paramref name="dz"/>), one of the four <see cref="Sides"/>.</summary>
        internal bool TrackAt(int qx, int qz, int dx, int dz) => TrackSide(qx, qz, dx, dz) is int k && _tracks![k];

        /// <summary>The town road along a tracked quad side, as <see cref="TrackAt"/> names it.</summary>
        /// <summary>The trestle that carries the road along a quad's side toward (dx, dz), or part of it; null where none does.</summary>
        internal GeneratedTrestles.Trestle? TrestleAt(int qx, int qz, int dx, int dz) => Trestles.Count == 0 ? null : Trestles.FirstOrDefault(b => b.Carries(
            new Vector2(Centre.X - HalfExtent, Centre.Y - HalfExtent) + (new Vector2(qx + (0.5f * (dx + 1)), qz + (0.5f * (dz + 1))) * MeshMetres)));

        internal TownWay TownRoadAt(int qx, int qz, int dx, int dz) => _town != null && TrackSide(qx, qz, dx, dz) is int k ? _town[k] : TownWay.None;

        /// <summary>Metres either side of its line a tracked quad side's paint reaches.</summary>
        internal float TrackHalfAt(int qx, int qz, int dx, int dz) =>
            TownRoadAt(qx, qz, dx, dz) switch { TownWay.Road => TownRoadHalf, TownWay.Street => TownStreetHalf, _ => TrackHalf };

        /// <summary>The outlines no wild growth stands on. A survey track gives a quad side each, to its paint's edges. A road
        /// gives a straight each, with the metres the profile keeps clear beside it.</summary>
        internal IEnumerable<Vector2[]> Ways()
        {
            var low = new Vector2(Centre.X - HalfExtent, Centre.Y - HalfExtent);
            for (int k = 0; _tracks != null && k < _tracks.Length; k++)
            {
                if (_tracks[k])
                {
                    var (qx, qz, alongZ) = (k / 2 % _quads, k / 2 / _quads, k % 2 == 0);
                    var a = low + (new Vector2(qx + (alongZ ? 1 : 0), qz + (alongZ ? 0 : 1)) * MeshMetres);
                    yield return GeneratedFarms.Segment(a, a + ((alongZ ? Vector2.Down : Vector2.Right) * MeshMetres), TrackHalfAt(qx, qz, alongZ ? 1 : 0, alongZ ? 0 : 1)).Corners;
                }
            }
            foreach (var road in Roads)
            {
                for (int i = 0; i + 1 < road.Line.Length; i++)
                {
                    yield return GeneratedFarms.Segment(road.Line[i], road.Line[i + 1], road.Half[i] + _profile.Roads.Keep).Corners;
                }
            }
        }

        /// <summary>Whether the town road runs along any of the four quad sides that meet at a quad's corner.</summary>
        internal bool TownCorner(int qx, int qz, bool highX, bool highZ)
        {
            var (x, z) = (qx + (highX ? 1 : 0), qz + (highZ ? 1 : 0));
            return new[] { TownRoadAt(x - 1, z, 1, 0), TownRoadAt(x - 1, z - 1, 1, 0), TownRoadAt(x, z - 1, 0, 1), TownRoadAt(x - 1, z - 1, 0, 1) }.Any(w => w != TownWay.None);
        }

        /// <summary>Whether a quad's side toward (<paramref name="dx"/>, <paramref name="dz"/>) lies on a survey line.</summary>
        internal bool SurveyLineAt(int qx, int qz, int dx, int dz)
        {
            int edge = dx != 0 ? qx + Math.Max(dx, 0) : qz + Math.Max(dz, 0);
            return (dx != 0 ? SurveyX : SurveyZ).Any(l => l.Edge == edge);
        }

        /// <summary>Lays a dirt track along a quad side, as <see cref="TrackAt"/> reads it; farm lanes come in this way.</summary>
        internal void LayTrack(int qx, int qz, int dx, int dz)
        {
            if (TrackSide(qx, qz, dx, dz) is int k)
            {
                _tracks![k] = true;
                _outlines.Clear();
                _runIns.Clear();
            }
        }

        /// <summary>The spoil heaps whose foot reaches into mesh quad (qx, qz), null on a quad no heap reaches.</summary>
        internal GeneratedCoalTowns.Heap[]? HeapsOn(int qx, int qz) => HeapsIn(_heaps, (qz * _quads) + qx);

        /// <summary>The spoil heaps whose waste and its frayed edge (<see cref="HeapRingMetres"/>) reach into mesh quad (qx, qz),
        /// null on a quad none reaches.</summary>
        internal GeneratedCoalTowns.Heap[]? RingsOn(int qx, int qz) => HeapsIn(_rings, (qz * _quads) + qx);

        /// <summary>Whether a built portal reshapes mesh quad (qx, qz), which then draws by the finer cut.</summary>
        internal bool PortalAt(int qx, int qz) => _portalQuads != null && _portalQuads.Contains((qz * _quads) + qx);

        /// <summary>The ground a built portal reshapes at a world point itself, not on its cut's cells: a cut piece's new corner.</summary>
        internal float PortalHeightAt(float x, float z)
        {
            float u = (x - Centre.X + HalfExtent) / MeshMetres, v = (z - Centre.Y + HalfExtent) / MeshMetres;
            int a = (int)MathF.Floor(u), b = (int)MathF.Floor(v);
            return _lines!.Rail!.PortalGround(x, z, Plain(a, b, u - a, v - b));
        }

        /// <summary>Whether mesh quad (qx, qz) lies over a built bore, so its pieces inside the bore are not drawn.</summary>
        internal bool BoreAt(int qx, int qz) => _boreQuads != null && _boreQuads.Contains((qz * _quads) + qx);

        /// <summary>The farms' fields and lanes whose bounds reach into mesh quad (qx, qz), null on a quad none reaches.</summary>
        internal GeneratedFarms.Plot[]? PlotsOn(int qx, int qz) => _plots != null && _plots.TryGetValue((qz * _quads) + qx, out var on) ? on : null;

        /// <summary>The pieces of <see cref="Roads"/> whose bounds reach into mesh quad (qx, qz).</summary>
        internal GeneratedFarms.Plot[] RoadsOn(int qx, int qz) => _roads != null && _roads.TryGetValue((qz * _quads) + qx, out var on) ? on : Array.Empty<GeneratedFarms.Plot>();

        /// <summary>The field or lane a world point lies in, or null.</summary>
        internal GeneratedFarms.Plot? PlotAt(float x, float z) =>
            PlotsOn((int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres))?.FirstOrDefault(p => p.Holds(x, z));

        /// <summary>Whether a quad is a settlement's yard, bare prairie where no field, plant or stone stands.</summary>
        internal bool YardAt(int qx, int qz) => _yards != null && qx >= 0 && qz >= 0 && qx < _quads && qz < _quads && _yards[(qz * _quads) + qx];

        /// <summary>Whether the quad under a world point is a settlement's yard.</summary>
        internal bool YardUnder(float x, float z) => _yards != null
            && YardAt((int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres));

        /// <summary>The ground no cover grows on, three corners each lifted <paramref name="lift"/> over the mesh. That is each
        /// tracked side's and road's strip and each junction's rounded inside corner. It is also the yards' gravel to its
        /// outline and its overlay's half opaque reach. A paint is opaque out to <see cref="TrackHalfAt"/>, so a strip stops
        /// <paramref name="reach"/> short of that and the overlays' own reach meets the paint.</summary>
        internal Vector3[] Bare(float reach, float lift)
        {
            var corners = new List<Vector3>();
            if (_tracks == null && _yards == null)
            {
                return corners.ToArray();
            }
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            Vector3 At(float x, float z) => new(x, HeightAt(x, z) + lift, z);
            void Quad(float xa, float za, float xb, float zb)
            {
                Vector3 a = At(xa, za), b = At(xb, za), c = At(xb, zb), d = At(xa, zb);
                corners.AddRange(new[] { a, b, c, a, c, d });
            }
            for (int qz = 0; qz < _quads; qz++)
            {
                for (int qx = 0; qx < _quads; qx++)
                {
                    float lx = x0 + (qx * MeshMetres), lz = z0 + (qz * MeshMetres), hx = lx + MeshMetres, hz = lz + MeshMetres;
                    if (GravelAt(qx, qz) && Outline(qx, qz) == null)
                    {
                        Quad(lx, lz, hx, hz);
                    }
                    else if (Outline(qx, qz) != null)
                    {
                        // The gravel's outline beside a yard, in runs of 2 m cells along x each stopping `reach` short, as a track's strip does.
                        const float Cell = 2f;
                        int cells = (int)(MeshMetres / Cell);
                        for (int j = 0; j < cells; j++)
                        {
                            float cz = lz + ((j + 0.5f) * Cell);
                            for (int i = 0, from = -1; i <= cells; i++)
                            {
                                bool on = i < cells && Spilled(lx + ((i + 0.5f) * Cell), cz);
                                if (on && from < 0)
                                {
                                    from = i;
                                }
                                else if (!on && from >= 0)
                                {
                                    Quad(lx + (from * Cell) + reach, lz + (j * Cell) + reach, lx + (i * Cell) - reach, lz + ((j + 1) * Cell) - reach);
                                    from = -1;
                                }
                            }
                        }
                    }
                    foreach (var (dx, dz) in Sides)
                    {
                        if (!TrackAt(qx, qz, dx, dz))
                        {
                            continue;
                        }
                        float ex = dx > 0 ? hx : dx < 0 ? lx : 0f, ez = dz > 0 ? hz : dz < 0 ? lz : 0f, w = TrackHalfAt(qx, qz, dx, dz) - reach;
                        if (dx != 0)
                        {
                            Quad(Math.Min(ex, ex - (dx * w)), lz, Math.Max(ex, ex - (dx * w)), hz);
                        }
                        else
                        {
                            Quad(lx, Math.Min(ez, ez - (dz * w)), hx, Math.Max(ez, ez - (dz * w)));
                        }
                    }
                    // The junction overlay's inside corner rounds on a 5 m arc about (7.8, 7.8) m from the corner, as plains_ground.py
                    // draws it. The town road's rounds on a 7 m arc about (11.4, 11.4).
                    foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                    {
                        if (!TrackAt(qx, qz, sx, 0) || !TrackAt(qx, qz, 0, sz))
                        {
                            continue;
                        }
                        float cx = sx > 0 ? hx : lx, cz = sz > 0 ? hz : lz;
                        var (about, round) = TownCorner(qx, qz, sx > 0, sz > 0) ? (11.4f, 7f) : (7.8f, 5f);
                        const int Steps = 6;
                        for (int k = 0; k < Steps; k++)
                        {
                            Vector3 Arc(int i)
                            {
                                float a = MathF.PI * (1f + (0.5f * i / Steps)), r = round + reach;
                                return At(cx - (sx * (about + (r * MathF.Cos(a)))), cz - (sz * (about + (r * MathF.Sin(a)))));
                            }
                            corners.AddRange(new[] { At(cx, cz), Arc(k), Arc(k + 1) });
                        }
                    }
                }
            }
            foreach (var piece in Roads.SelectMany(r => GeneratedCrossings.Ribbon(r, r.Half.Max())))
            {
                // In lengths short enough to lie on the ground.
                int steps = (int)MathF.Ceiling(piece.A.DistanceTo(piece.B) / 8f);
                float narrow = (piece.Half - reach) / piece.Half;
                for (int k = 0; k < steps; k++)
                {
                    float s = (float)k / steps, e = (k + 1f) / steps;
                    Vector2 a = piece.A.Lerp(piece.B, s), b = piece.A.Lerp(piece.B, e), sa = piece.SideA.Lerp(piece.SideB, s) * narrow, sb = piece.SideA.Lerp(piece.SideB, e) * narrow;
                    Vector3 p = At(a.X - sa.X, a.Y - sa.Y), q = At(b.X - sb.X, b.Y - sb.Y), r = At(b.X + sb.X, b.Y + sb.Y), t = At(a.X + sa.X, a.Y + sa.Y);
                    corners.AddRange(new[] { p, q, r, p, r, t });
                }
            }
            return corners.ToArray();
        }

        /// <summary>Whether a yard quad draws the profile's yard ground rather than bare prairie.</summary>
        internal bool GravelAt(int qx, int qz) => YardAt(qx, qz) && _gravel![(qz * _quads) + qx];

        /// <summary>Whether the gravel on quad (qx, qz), its own or what spills in from beside it, is a coal town's waste. A town's
        /// works lay none within two quads of a yard's gravel, so no quad has both.</summary>
        internal bool WasteAt(int qx, int qz) => _waste != null
            && Enumerable.Range(0, 9).Any(k => GravelAt(qx + (k % 3) - 1, qz + (k / 3) - 1) && _waste.Contains(((qz + (k / 3) - 1) * _quads) + qx + (k % 3) - 1));

        /// <summary>The gravel outline's field in metres: above 0 the yard's gravel, below it the ground's own. It is read
        /// over the outline cells' triangles (low corner to high), so a piece cut along them reads it exactly.</summary>
        internal float YardField(float x, float z) =>
            YardField(x, z, (int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres));

        /// <summary>The outline field as quad (qx, qz) reads it, for a point on or in it. Its neighbour may read a shared
        /// side differently (across a track, or whole gravel), so a quad's mesh reads its own.</summary>
        internal float YardField(float x, float z, int qx, int qz)
        {
            const int N = (int)(MeshMetres / YardCell);
            if (Outline(qx, qz) is not { } f)
            {
                return GravelAt(qx, qz) ? YardReach : -YardReach;
            }
            return CellRead(f, N, YardCell, x, z, qx, qz);
        }

        // A field held on a quad's corners every `cell` metres (n cells a side), read over each cell's two triangles.
        internal float CellRead(float[] f, int n, float cell, float x, float z, int qx, int qz)
        {
            float fx = (x - Centre.X + HalfExtent - (qx * MeshMetres)) / cell, fz = (z - Centre.Y + HalfExtent - (qz * MeshMetres)) / cell;
            int i = Math.Clamp((int)MathF.Floor(fx), 0, n - 1), j = Math.Clamp((int)MathF.Floor(fz), 0, n - 1);
            float a = fx - i, b = fz - j;
            float C(int di, int dj) => f[((j + dj) * (n + 1)) + i + di];
            float f0 = C(0, 0), f1 = C(0, 1), f2 = C(1, 1), f3 = C(1, 0);
            return b >= a ? f0 + (b * (f1 - f0)) + (a * (f2 - f1)) : f0 + (a * (f3 - f0)) + (b * (f2 - f3));
        }

        /// <summary>The field a lot quad cleared, which runs back in up to the settlement's margin; None elsewhere.</summary>
        internal Field LotFieldAt(int qx, int qz) =>
            _lotFields == null || qx < 0 || qz < 0 || qx >= _quads || qz >= _quads || GravelAt(qx, qz) ? Field.None : (Field)(_lotFields[(qz * _quads) + qx] & 0x7F);

        /// <summary>Whether a lot quad's run-in field has its rows turned, as <see cref="TurnedAt"/> reads a field's.</summary>
        internal bool LotTurnedAt(int qx, int qz) => LotFieldAt(qx, qz) != Field.None && (_lotFields![(qz * _quads) + qx] & 0x80) != 0;

        /// <summary>The field drawn on quad (qx, qz): its own, or a lot quad's run-in field where one reaches.</summary>
        internal Field ShownFieldAt(int qx, int qz) => FieldAt(qx, qz) != Field.None ? FieldAt(qx, qz) : RunIn(qx, qz) != null ? LotFieldAt(qx, qz) : Field.None;

        /// <summary>A lot's run-in field in metres as quad (qx, qz) reads it: above 0 the field comes back, below it the
        /// settlement's prairie margin. A quad with no run-in reads -<see cref="RunReach"/>.</summary>
        internal float RunInField(float x, float z, int qx, int qz) =>
            RunIn(qx, qz) is { } f ? CellRead(f, (int)(MeshMetres / YardCell), YardCell, x, z, qx, qz) : -RunReach;

        /// <summary>Whether a point of quad (qx, qz) draws its lot's run-in field: past the margin and the gravel's overlay.</summary>
        internal bool RunsIn(float x, float z, int qx, int qz) => RunInField(x, z, qx, qz) > 0f && YardField(x, z, qx, qz) <= -YardEdgeMetres;

        /// <summary>The run-in field on a lot quad's cell corners, as <see cref="Outline"/> holds the gravel's. Null off the
        /// lot quads that cleared a field, and where the margin covers the whole quad.</summary>
        internal float[]? RunIn(int qx, int qz)
        {
            if (LotFieldAt(qx, qz) == Field.None)
            {
                return null;
            }
            return _runIns.GetOrAdd((qz * _quads) + qx, _ =>
            {
                const int N = (int)(MeshMetres / YardCell);
                float x0 = Centre.X - HalfExtent + (qx * MeshMetres), z0 = Centre.Y - HalfExtent + (qz * MeshMetres);
                var f = Enumerable.Range(0, (N + 1) * (N + 1)).Select(k => RunInAt(x0 + (k % (N + 1) * YardCell), z0 + (k / (N + 1) * YardCell), qx, qz)).ToArray();
                return f.Max() > 0f ? f : null;
            });
        }

        // The run-in at a point of lot quad (qx, qz): the distance from the gravel quads less RunMargin, wobbled up to 24 m.
        // The wobble is single-octave noise, gentler than the distance, so the run-in only grows away from the gravel: no islands.
        // Within 8 m of a field beside the lot the field always runs on, so it never ends on the lot's side.
        // Gravel and fields across a track are hard: there the track makes the cut.
        internal float RunInAt(float x, float z, int qx, int qz)
        {
            const float Low = 18f, High = 6f;
            float Wobble(float metres, int channel) =>
                (2f * Fbm(FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing), metres, channel, 1)) - 1f;
            float gravel = RunReach, field = RunReach;
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int ox = qx + dx, oz = qz + dz;
                    bool isGravel = GravelAt(ox, oz), isField = Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && FieldAt(ox, oz) != Field.None && !YardAt(ox, oz);
                    if ((!isGravel && !isField) || Across(qx, qz, dx, dz))
                    {
                        continue;
                    }
                    float lx = Centre.X - HalfExtent + (ox * MeshMetres), lz = Centre.Y - HalfExtent + (oz * MeshMetres);
                    float Distance(float px, float pz) => MathF.Sqrt(MathF.Pow(Math.Max(0f, Math.Max(lx - px, px - lx - MeshMetres)), 2f) + MathF.Pow(Math.Max(0f, Math.Max(lz - pz, pz - lz - MeshMetres)), 2f));
                    gravel = isGravel ? Math.Min(gravel, Distance(x, z)) : gravel;
                    field = isField ? Math.Min(field, Distance(x, z)) : field;
                }
            }
            return Math.Max(gravel - RunMargin + (Low * Wobble(160f, 43)) + (High * Wobble(56f, 44)), 8f - field);
        }

        // Whether a track runs between quad (qx, qz) and the one (dx, dz) from it, on either's row or column.
        internal bool Across(int qx, int qz, int dx, int dz)
        {
            int sx = Math.Sign(dx), sz = Math.Sign(dz);
            for (int i = 0; i != dx; i += sx)
            {
                if (TrackAt(qx + i, qz, sx, 0) || TrackAt(qx + i, qz + dz, sx, 0))
                {
                    return true;
                }
            }
            for (int j = 0; j != dz; j += sz)
            {
                if (TrackAt(qx, qz + j, 0, sz) || TrackAt(qx + dx, qz + j, 0, sz))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The drought scour as quad (qx, qz)'s mesh reads it: its corners' values over the quad's two triangles.
        /// A lot's scour so meets the field's beside it on their shared side.</summary>
        internal float QuadScour(float x, float z, int qx, int qz)
        {
            float x0 = Centre.X - HalfExtent + (qx * MeshMetres), z0 = Centre.Y - HalfExtent + (qz * MeshMetres);
            var f = new[] { Scour(x0, z0), Scour(x0 + MeshMetres, z0), Scour(x0, z0 + MeshMetres), Scour(x0 + MeshMetres, z0 + MeshMetres) };
            return CellRead(f, 1, MeshMetres, x, z, qx, qz);
        }

        /// <summary>The field drawn at a point, a lot's run-in included, or None.</summary>
        internal Field FieldUnder(float x, float z)
        {
            int qx = (int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), qz = (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres);
            return FieldAt(qx, qz) != Field.None ? FieldAt(qx, qz) : RunsIn(x, z, qx, qz) ? LotFieldAt(qx, qz) : Field.None;
        }

        /// <summary>What either layout laid at a world point: a plot's crop, lane, yard or dirt, else the survey grid's field or
        /// yard gravel. Null where the tile's own ground draws. A survey track is a side of its quad (<see cref="TrackAt"/>).</summary>
        internal GeneratedFarms.Crop? LaidAt(float x, float z) =>
            PlotAt(x, z) is { } plot ? plot.Crop
                : FieldUnder(x, z) is var field && field != Field.None ? (GeneratedFarms.Crop)field // a field crop shares Field's numbering
                : YardField(x, z) > 0f ? GeneratedFarms.Crop.Yard : null;

        /// <summary>Whether a point draws the drought's scoured earth: a field, a lot's run-in one included, where the scour reaches.</summary>
        internal bool ScouredAt(float x, float z)
        {
            int qx = (int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), qz = (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres);
            return FieldAt(qx, qz) != Field.None ? Scour(x, z) >= 0f : RunsIn(x, z, qx, qz) && QuadScour(x, z, qx, qz) >= 0f;
        }

        /// <summary>The outline field on a quad's cell corners, row by row, where the gravel's outline or its overlay
        /// crosses the quad. Null on a field, a whole gravel quad and ground no gravel reaches.</summary>
        internal float[]? Outline(int qx, int qz)
        {
            if (qx < 0 || qz < 0 || qx >= _quads || qz >= _quads || _gravel == null)
            {
                return null;
            }
            return _outlines.GetOrAdd((qz * _quads) + qx, _ =>
            {
                const int N = (int)(MeshMetres / YardCell);
                if (FieldAt(qx, qz) != Field.None || !Enumerable.Range(0, 9).Any(k => GravelAt(qx + (k % 3) - 1, qz + (k / 3) - 1)))
                {
                    return null;
                }
                float x0 = Centre.X - HalfExtent + (qx * MeshMetres), z0 = Centre.Y - HalfExtent + (qz * MeshMetres);
                var f = Enumerable.Range(0, (N + 1) * (N + 1)).Select(k => OutlineAt(x0 + (k % (N + 1) * YardCell), z0 + (k / (N + 1) * YardCell), qx, qz)).ToArray();
                return f.Max() > -YardEdgeMetres && !(GravelAt(qx, qz) && f.Min() >= 0f) ? f : null;
            });
        }

        // The outline field at a point of quad (qx, qz): the gravel's share of the soft ground within YardReach, as metres
        // in or out. Two noises wobble it. Fields, and ground across a track, are hard: the gravel stops square at them.
        // The wobble stays under YardReach less the overlay's fade, so the outline never leaves the quads next to gravel.
        internal float OutlineAt(float x, float z, int qx, int qz)
        {
            float gravel = 0f, soft = 0f;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ox = qx + dx, oz = qz + dz;
                    float lx = Centre.X - HalfExtent + (ox * MeshMetres), lz = Centre.Y - HalfExtent + (oz * MeshMetres);
                    float w = Math.Max(0f, Math.Min(x + YardReach, lx + MeshMetres) - Math.Max(x - YardReach, lx))
                        * Math.Max(0f, Math.Min(z + YardReach, lz + MeshMetres) - Math.Max(z - YardReach, lz));
                    bool inside = ox >= 0 && oz >= 0 && ox < _quads && oz < _quads;
                    if (w <= 0f || !inside || FieldAt(ox, oz) != Field.None || (dx != 0 && TrackAt(qx, qz, dx, 0)) || (dz != 0 && TrackAt(qx, qz, 0, dz)))
                    {
                        continue;
                    }
                    soft += w;
                    gravel += GravelAt(ox, oz) ? w : 0f;
                }
            }
            float Wobble(float metres, int channel) => Math.Clamp((Noise(x, z, metres, channel) - 0.5f) / 0.15f, -1f, 1f);
            return ((2f * (soft > 0f ? gravel / soft : 0f)) - 1f) * YardReach + (12f * Wobble(56f, 41)) + (3f * Wobble(14f, 42)) - (WasteAt(qx, qz) ? WasteShrink : 0f);
        }

        // Whether the gravel shows at a point: its own ground, or its edge overlay half opaque or more (GeneratedWorld.AddFade).
        internal bool Spilled(float x, float z)
        {
            float f = YardField(x, z);
            if (f >= 0f)
            {
                return true;
            }
            var (qx, qz) = ((int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres));
            if (f <= -YardEdgeMetres || (WasteAt(qx, qz) ? WasteEdge : YardEdge) is not { } edge)
            {
                return false;
            }
            float u = (x + z) / MeshMetres, v = 1f + (f / YardEdgeMetres);
            int px = (int)((u - MathF.Floor(u)) * edge.Width) % edge.Width, py = Math.Clamp((int)MathF.Round(v * (edge.Height - 1)), 0, edge.Height - 1);
            return edge.Alpha[(py * edge.Width) + px] >= 0.5f;
        }

        /// <summary>Sets every height sample inside <paramref name="box"/> to <paramref name="shape"/> of its world (x, z) and
        /// height. A coal town's spoil heap or tipple pad comes in so, and a descent through the breaks. Only the placer calls it,
        /// before anything reads the heights. Ground moved with <paramref name="carved"/> counts as cut, which draws its slopes as rock.</summary>
        internal void Reshape(Rect2 box, Func<float, float, float, float> shape, bool carved = false)
        {
            int i0 = Math.Max(0, (int)MathF.Ceiling((box.Position.X - Centre.X + HalfExtent) / Spacing)), i1 = Math.Min(Samples - 1, (int)MathF.Floor((box.End.X - Centre.X + HalfExtent) / Spacing));
            int j0 = Math.Max(0, (int)MathF.Ceiling((box.Position.Y - Centre.Y + HalfExtent) / Spacing)), j1 = Math.Min(Samples - 1, (int)MathF.Floor((box.End.Y - Centre.Y + HalfExtent) / Spacing));
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    int k = (j * Samples) + i;
                    float h = shape(Centre.X - HalfExtent + (i * Spacing), Centre.Y - HalfExtent + (j * Spacing), _h[k]);
                    if (carved)
                    {
                        _carve![k] += MathF.Abs(h - _h[k]);
                    }
                    _h[k] = h;
                }
            }
        }

        /// <summary>A copy of the height samples, which <see cref="RestoreHeights"/> puts back: a coal town that does not fit
        /// leaves the ground as it found it.</summary>
        internal float[] SaveHeights() => (float[])_h.Clone();

        /// <summary>Puts back the height samples <see cref="SaveHeights"/> copied.</summary>
        internal void RestoreHeights(float[] saved) => Array.Copy(saved, _h, _h.Length);

        /// <summary>Clears a quad's field to a settlement's bare yard, gravelled unless <paramref name="gravel"/> is false. The
        /// gravel of a <paramref name="waste"/> quad is a coal town's.</summary>
        internal void Yard(int qx, int qz, bool gravel = true, bool waste = false)
        {
            if (waste)
            {
                (_waste ??= new HashSet<int>()).Add((qz * _quads) + qx);
            }
            _yards ??= new bool[_quads * _quads];
            _gravel ??= new bool[_quads * _quads];
            if (_fields != null && _fields[(qz * _quads) + qx] != 0)
            {
                _lotFields ??= new byte[_quads * _quads];
                _lotFields[(qz * _quads) + qx] = _fields[(qz * _quads) + qx];
            }
            _yards[(qz * _quads) + qx] = true;
            _gravel[(qz * _quads) + qx] = gravel;
            _outlines.Clear();
            _runIns.Clear();
            if (_fields != null)
            {
                _fields[(qz * _quads) + qx] = 0;
            }
        }

        /// <summary>Whether a quad may take a field, a track or a settlement: tile sand, uncarved, off pads, paving and the held boxes.</summary>
        internal bool SettleClear(int qx, int qz)
        {
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            int stride = (int)(MeshMetres / Spacing);
            float mx = x0 + ((qx + 0.5f) * MeshMetres), mz = z0 + ((qz + 0.5f) * MeshMetres);
            // A pad is a clearing and a pin or set piece keeps its ground, so neither takes a field or a track.
            bool carved = false, pad = false;
            foreach (var (a, b) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
            {
                carved |= _carve != null && _carve[((qz + b) * stride * Samples) + ((qx + a) * stride)] > 1f;
                pad |= PadAt(x0 + ((qx + a) * MeshMetres), z0 + ((qz + b) * MeshMetres));
            }
            return GroundAt(qx, qz) == Ground.Sand && !carved && !pad && !RailNear(qx, qz) && !PavedNear(mx, mz, MeshMetres)
                && !Enumerable.Range(0, _held.Count).Any(k => Hold(k, mx, mz, MeshMetres) > 0f);
        }

        /// <summary>Whether a held box, a pin's or a large pad's, comes within <paramref name="metres"/> of a world point.</summary>
        internal bool HeldNear(Vector2 p, float metres) => _held.Exists(b => b.Grow(metres).HasPoint(p));

        /// <summary>Whether an open rail's earthwork reaches a quad, its corners included. It is often under a metre deep, so the
        /// carve misses it.</summary>
        internal bool RailNear(int qx, int qz) => _profile.Lines.RailRoute == BiomeProfile.LineTune.OpenRoute
            && (_lines?.Rail?.Near(Centre.X - HalfExtent + ((qx + 0.5f) * MeshMetres), Centre.Y - HalfExtent + ((qz + 0.5f) * MeshMetres), 0.71f * MeshMetres) ?? false);

        /// <summary>A quad's slope, its corners' rise over its width.</summary>
        internal float QuadSlope(int qx, int qz)
        {
            int stride = (int)(MeshMetres / Spacing);
            float h00 = At(qx * stride, qz * stride), h10 = At((qx + 1) * stride, qz * stride);
            float h01 = At(qx * stride, (qz + 1) * stride), h11 = At((qx + 1) * stride, (qz + 1) * stride);
            return new Vector2(h10 + h11 - h00 - h01, h01 + h11 - h00 - h10).Length() / (2f * MeshMetres);
        }

        // Files a heap under mesh quad `quad`, the map made on the first.
        private static void AddHeap(ref Dictionary<int, GeneratedCoalTowns.Heap[]>? map, int quad, GeneratedCoalTowns.Heap heap)
        {
            map ??= new Dictionary<int, GeneratedCoalTowns.Heap[]>();
            map[quad] = map.TryGetValue(quad, out var on) ? on.Append(heap).ToArray() : new[] { heap };
        }

        private static GeneratedCoalTowns.Heap[]? HeapsIn(Dictionary<int, GeneratedCoalTowns.Heap[]>? map, int quad) => map != null && map.TryGetValue(quad, out var on) ? on : null;

        /// <summary>The share of <paramref name="hill"/> laid on tile ground at <paramref name="tile"/> metres: none at
        /// the sea, all of it on the basin. Above the basin a hill banks against a rise and buries its foot. The share
        /// falls by one over the hill's own height and a margin, so the drawn ground still climbs with the tile. A mesa
        /// top keeps its shape unless the hill outgrows the rise. <paramref name="seaLow"/> is the tile height it reaches none at.</summary>
        private static float HillWeight(float tile, float hill, BiomeProfile.HillTune h, float seaLow) =>
            Mathf.SmoothStep(seaLow, h.SeaHigh, tile) * Math.Clamp(1f - ((tile - h.Basin) / (hill + h.Margin)), 0f, 1f);

        private static float Smooth(float t) => t * t * (3f - (2f * t));

        // A square's height from its corners (x0, z0), (x0, z1), (x1, z1), (x1, z0), split from the low corner to the high one.
        private static float Split(float h00, float h01, float h11, float h10, float fu, float fv) => fv >= fu
            ? h00 + (fu * (h11 - h01)) + (fv * (h01 - h00))
            : h00 + (fu * (h10 - h00)) + (fv * (h11 - h10));

        // Marks the quads each built portal reshapes, sampled on the finer cut's cells, and the quads over each built bore.
        private void MarkPortals(GeneratedRail rail)
        {
            const float Cell = GeneratedCoalTowns.HeapCutMetres;
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            foreach (var (at, _, _, _) in rail.Faces)
            {
                int qa = (int)MathF.Floor((at.X - x0) / MeshMetres), qb = (int)MathF.Floor((at.Y - z0) / MeshMetres);
                for (int b = Math.Max(0, qb - 8); b <= Math.Min(_quads - 1, qb + 8); b++)
                {
                    for (int a = Math.Max(0, qa - 8); a <= Math.Min(_quads - 1, qa + 8); a++)
                    {
                        bool changed = false;
                        for (int j = 0; j <= MeshMetres / Cell && !changed; j++)
                        {
                            for (int i = 0; i <= MeshMetres / Cell && !changed; i++)
                            {
                                float plain = Plain(a, b, i * Cell / MeshMetres, j * Cell / MeshMetres);
                                changed = MathF.Abs(rail.PortalGround(x0 + (a * MeshMetres) + (i * Cell), z0 + (b * MeshMetres) + (j * Cell), plain) - plain) > 0.01f;
                            }
                        }
                        if (changed)
                        {
                            (_portalQuads ??= new HashSet<int>()).Add((b * _quads) + a);
                        }
                    }
                }
            }
            foreach (var s in rail.Tunnels.Where(s => s.Pieces != null))
            {
                for (float along = s.From; along <= s.To; along += 16f)
                {
                    var q = GeneratedLines.At(rail.Line, along).At;
                    for (int b = (int)MathF.Floor((q.Y - z0 - 48f) / MeshMetres); b <= (int)MathF.Floor((q.Y - z0 + 48f) / MeshMetres); b++)
                    {
                        for (int a = (int)MathF.Floor((q.X - x0 - 48f) / MeshMetres); a <= (int)MathF.Floor((q.X - x0 + 48f) / MeshMetres); a++)
                        {
                            (_boreQuads ??= new HashSet<int>()).Add((b * _quads) + a);
                        }
                    }
                }
            }
        }

        // HeightAt on a heap's or a portal's quad. ⚠ Keep it apart: its lambdas capture the point, so inside HeightAt
        // every call would allocate.
        private float CutHeight(float x, float z, int a, int b, float fu, float fv, GeneratedCoalTowns.Heap[]? heaps, GeneratedRail? portal)
        {
            // A heap's or a portal's quad reads its cut's cells, split as the quad is. Each corner is the plain ground, lifted
            // by a heap or reshaped by a portal.
            const int N = (int)(MeshMetres / GeneratedCoalTowns.HeapCutMetres);
            float su = fu * N, sv = fv * N;
            int ia = Math.Min((int)su, N - 1), ib = Math.Min((int)sv, N - 1);
            float x0 = Centre.X - HalfExtent + (a * MeshMetres), z0 = Centre.Y - HalfExtent + (b * MeshMetres);
            const float Cut = GeneratedCoalTowns.HeapCutMetres;
            if (portal != null && portal.Steps(x0 + (ia * Cut), z0 + (ib * Cut), Cut))
            {
                // A cell across a portal's step is drawn cut at it (Stepped), each side on its own ground, so read that ground.
                return portal.PortalGround(x, z, Plain(a, b, fu, fv)) + (heaps?.Sum(h => h.LiftAt(new Vector2(x, z))) ?? 0f);
            }
            float L(int i, int j)
            {
                var p = new Vector2(x0 + (i * GeneratedCoalTowns.HeapCutMetres), z0 + (j * GeneratedCoalTowns.HeapCutMetres));
                float plain = Plain(a, b, (float)i / N, (float)j / N);
                return (portal?.PortalGround(p.X, p.Y, plain) ?? plain) + (heaps?.Sum(h => h.LiftAt(p)) ?? 0f);
            }
            return Split(L(ia, ib), L(ia, ib + 1), L(ia + 1, ib + 1), L(ia + 1, ib), su - ia, sv - ib);
        }

        // The plain ground on quad (a, b)'s two triangles at a share (fu, fv) across it.
        private float Plain(int a, int b, float fu, float fv)
        {
            int stride = (int)(MeshMetres / Spacing);
            return Split(At(a * stride, b * stride), At(a * stride, (b + 1) * stride), At((a + 1) * stride, (b + 1) * stride), At((a + 1) * stride, b * stride), fu, fv);
        }

        // A quad side's index in _tracks, by the quad on its low side: its high-x side, else its high-z side. Null off the grid.
        private int? TrackSide(int qx, int qz, int dx, int dz)
        {
            (qx, qz) = (qx + Math.Min(dx, 0), qz + Math.Min(dz, 0));
            return _tracks == null || qx < 0 || qz < 0 || qx >= _quads - 1 + Math.Abs(dz) || qz >= _quads - 1 + Math.Abs(dx) ? null
                : (((qz * _quads) + qx) * 2) + (dx != 0 ? 0 : 1);
        }

        // The survey grid: lines from a seeded origin snapped to quad edges, and a field kind per quarter-quarter on its clear
        // ground. Then the drought's scour level, and the tracks along the section lines and some half-mile ones.
        private void LayFields()
        {
            var f = _profile.Fields;
            int n = _quads, border = (int)MathF.Round(BorderMetres / MeshMetres), half = Math.Max(f.Split / 2, 1);
            var cellX = Survey(Hash(Seed, 0, 361) * f.SectionMetres, out var linesX);
            var cellZ = Survey(Hash(Seed, 0, 362) * f.SectionMetres, out var linesZ);
            _fields = new byte[n * n];
            _tracks = new bool[n * n * 2];
            var slope = new float[n * n];
            var clear = new bool[n * n];
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            for (int qz = border; qz < n - border; qz++)
            {
                for (int qx = border; qx < n - border; qx++)
                {
                    slope[(qz * n) + qx] = QuadSlope(qx, qz);
                    clear[(qz * n) + qx] = SettleClear(qx, qz);
                }
            }

            // Tracks on both quads' clear ground beside a section line, or a half-mile line's section where its hash passes.
            foreach (var (lines, alongX) in new[] { (linesX, true), (linesZ, false) })
            {
                foreach (var (edge, level, k) in lines)
                {
                    for (int q = border; q < n - border && level > 0 && edge > border && edge < n - border; q++)
                    {
                        int a = alongX ? (q * n) + edge - 1 : ((edge - 1) * n) + q, b = alongX ? a + 1 : a + n;
                        int section = (alongX ? cellZ[q] : cellX[q]) / f.Split;
                        if (clear[a] && clear[b] && Math.Max(slope[a], slope[b]) <= f.TrackSlope && (level == 2 || Hash(k, section, alongX ? 363 : 364) < f.HalfTrackShare))
                        {
                            LayTrack(alongX ? edge - 1 : q, alongX ? q : edge - 1, alongX ? 1 : 0, alongX ? 0 : 1);
                        }
                    }
                }
            }

            // A descent's track runs over the ground it graded, whatever that is.
            foreach (var way in Descents)
            {
                for (int q = way.From; q < way.From + way.Level.Length - 1; q++)
                {
                    LayTrack(way.AlongZ ? way.Edge - 1 : q, way.AlongZ ? q : way.Edge - 1, way.AlongZ ? 1 : 0, way.AlongZ ? 0 : 1);
                }
            }
            GeneratedDescents.Meet(this);

            // A field is laid whole or not at all, so its edges stay on the survey lines. Every quad must be clear and off the
            // rock and scrub edge fields' reach. Its keep share must be gentle and off a draw's side.
            var tally = new Dictionary<(int, int), (int Hard, int Soft, int All)>();
            for (int qz = 0; qz < n; qz++)
            {
                for (int qx = 0; qx < n; qx++)
                {
                    float mx = x0 + ((qx + 0.5f) * MeshMetres), mz = z0 + ((qz + 0.5f) * MeshMetres);
                    bool hard = !clear[(qz * n) + qx] || !new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.All(c => EdgeField(x0 + ((qx + c.Item1) * MeshMetres), z0 + ((qz + c.Item2) * MeshMetres), true) < 0f
                        && EdgeField(x0 + ((qx + c.Item1) * MeshMetres), z0 + ((qz + c.Item2) * MeshMetres), false) < 0f);
                    bool soft = slope[(qz * n) + qx] > f.MaxSlope || Bed(mx, mz) > f.BedAbove;
                    var cell = (cellX[qx], cellZ[qz]);
                    var (h, s, all) = tally.GetValueOrDefault(cell);
                    tally[cell] = (h + (hard ? 1 : 0), s + (soft ? 1 : 0), all + 1);
                }
            }
            var scour = new List<float>();
            for (int qz = border; qz < n - border; qz++)
            {
                for (int qx = border; qx < n - border; qx++)
                {
                    int cx = cellX[qx], cz = cellZ[qz];
                    var (h, s, all) = tally[(cx, cz)];
                    if (h > 0 || s > (1f - f.KeepShare) * all || Hash(cx / half, cz / half, 365) < f.PastureShare)
                    {
                        continue;
                    }
                    // A farm (a quarter section) grows one crop; its odd share of fields draw their own.
                    double u = Hash(cx, cz, 370) < f.OddShare ? Hash(cx, cz, 366) : Hash(cx / half, cz / half, 371);
                    var kind = FieldKind(f, u, () => Hash(cx, cz, 367));
                    _fields[(qz * n) + qx] = (byte)((byte)kind | (((cx + cz) & 1) != 0 ? 0x80 : 0));
                    scour.Add(Noise(x0 + ((qx + 0.5f) * MeshMetres), z0 + ((qz + 0.5f) * MeshMetres), f.ScourMetres, 27));
                }
            }

            // A drought seed scours its share of the field quads with the most scour noise.
            if (Hash(Seed, 0, 368) < f.DroughtShare && scour.Count > 0)
            {
                scour.Sort();
                float share = Mathf.Lerp(f.ScouredMin, f.ScouredMax, Hash(Seed, 0, 369));
                _scourCut = scour[Math.Clamp((int)((1f - share) * scour.Count), 0, scour.Count - 1)];
            }
        }

        // Marks the tracks that are the town road, a town's own lot a street, and widens the roads that carry it over the rail.
        private IReadOnlyList<GeneratedRoads.Road> LayTownRoad(IReadOnlyList<GeneratedRoads.Road> roads)
        {
            var (sides, over) = GeneratedTownRoads.Lay(this);
            TownRoad = sides;
            _town = new TownWay[_tracks!.Length];
            var low = new Vector2(Centre.X - HalfExtent, Centre.Y - HalfExtent);
            var lots = Settlements.Where(s => s.IsTown).Select(s => s.Area).ToList();
            foreach (var (ex, ez, alongZ) in sides)
            {
                var middle = low + (new Vector2(ex + (alongZ ? 0f : 0.5f), ez + (alongZ ? 0.5f : 0f)) * MeshMetres);
                int k = (alongZ ? TrackSide(ex - 1, ez, 1, 0) : TrackSide(ex, ez - 1, 0, 1))!.Value;
                _town[k] = lots.Exists(l => l.HasPoint(middle)) ? TownWay.Street : TownWay.Road;
            }
            return roads.Select((r, i) => over.Contains(i) ? r with { Half = r.Half.Select(_ => TownRoadHalf).ToArray() } : r).ToList();
        }

        // Roads enter the taken ground, their outline holding the clearance a valley farm keeps off them.
        private void EnterRoads(IEnumerable<GeneratedRoads.Road> roads)
        {
            foreach (var (a, b, half) in roads.SelectMany(r => r.Line.Zip(r.Line.Skip(1), (p, q) => (p, q, r.Half.Max()))))
            {
                // Run on past both ends, or a bend's outer side would lie between two boxes.
                var on = (b - a).Normalized() * SurveyKeep;
                Taken.Survey.Add(GeneratedFarms.Segment(a - on, b + on, half + SurveyKeep));
            }
        }

        // The fields, a row's run of quads each, the tracks and the roads enter the taken ground. Their outline holds the
        // clearance a valley farm keeps off another field.
        private void EnterSurvey()
        {
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            EnterRoads(Roads);
            void Enter(Rect2 b, GeneratedFarms.Crop crop) => Taken.Survey.Add(GeneratedFarms.Plot.Of(
                new[] { b.Position, new Vector2(b.End.X, b.Position.Y), b.End, new Vector2(b.Position.X, b.End.Y) }, crop, Colors.White, Vector2.Right));
            for (int qz = 0; qz < _quads; qz++)
            {
                for (int qx = 0; qx < _quads; qx++)
                {
                    float x = x0 + (qx * MeshMetres), z = z0 + (qz * MeshMetres);
                    if (TrackAt(qx, qz, 1, 0))
                    {
                        Enter(new Rect2(x + MeshMetres, z, 0f, MeshMetres).Grow(TrackHalfAt(qx, qz, 1, 0) + SurveyKeep), GeneratedFarms.Crop.Lane);
                    }
                    if (TrackAt(qx, qz, 0, 1))
                    {
                        Enter(new Rect2(x, z + MeshMetres, MeshMetres, 0f).Grow(TrackHalfAt(qx, qz, 0, 1) + SurveyKeep), GeneratedFarms.Crop.Lane);
                    }
                    var field = FieldAt(qx, qz);
                    if (field == Field.None || FieldAt(qx - 1, qz) == field)
                    {
                        continue;
                    }
                    int end = qx + 1;
                    while (FieldAt(end, qz) == field)
                    {
                        end++;
                    }
                    Enter(new Rect2(x, z, (end - qx) * MeshMetres, MeshMetres).Grow(SurveyKeep), (GeneratedFarms.Crop)field);
                }
            }
        }

        // Each quarter-quarter line across one axis, snapped to the nearest quad edge, with its level and count k (0 a section
        // line). Line 0 lies a section short of `origin` metres past the grid's low edge. Returns each quad's field count.
        private int[] Survey(float origin, out List<(int Edge, int Level, int K)> lines)
        {
            var f = _profile.Fields;
            float metres = f.SectionMetres / f.Split;
            var cell = new int[_quads];
            lines = new List<(int, int, int)>();
            for (int k = 0; ; k++)
            {
                int edge = (int)MathF.Round((origin - f.SectionMetres + (k * metres)) / MeshMetres);
                if (edge > _quads)
                {
                    return cell;
                }
                lines.Add((edge, k % f.Split == 0 ? 2 : 2 * k % f.Split == 0 ? 1 : 0, k));
                for (int q = Math.Max(edge, 0); q < _quads; q++)
                {
                    cell[q] = k;
                }
            }
        }

        // Crests along the middle contour of a warped noise, up to depth high, where a region noise passes its threshold. The
        // noise reads channels channel to channel + 3, and region is the region's weight there.
        private float Crests(float x, float z, float metres, float depth, float warp, float width,
            (float Metres, float Above, float Soft) regions, int channel, out float region)
        {
            // Warped after the fold, so the border block's two sides still read alike.
            float fx = FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), fz = FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing);
            region = Mathf.SmoothStep(regions.Above - regions.Soft, regions.Above + regions.Soft, Fbm(fx, fz, regions.Metres, channel));
            if (region <= 0f)
            {
                return 0f;
            }
            float wx = fx + (warp * (Fbm(fx, fz, metres, channel + 1) - 0.5f) / 0.15f);
            float wz = fz + (warp * (Fbm(fx, fz, metres, channel + 2) - 0.5f) / 0.15f);
            // A third octave and a wider warp both put C2's steep tail (slope p90 0.31) past 0.45.
            float d = (Fbm(wx, wz, metres, channel + 3, octaves: 2) - 0.5f) / 0.15f;
            // A round crest where the noise crosses its middle, a cosine down to flat valley floors past the ridge's width.
            float t = Math.Min(MathF.Sqrt((d * d) + 0.02f) / width, 1f);
            return depth * region * (0.5f + (0.5f * MathF.Cos(MathF.PI * t)));
        }

        // The reach inside the reef line at every sample: the land share within the reef's metres past its share, as metres
        // off a straight shore. Off the reef region and on the highlands it falls below 0, so the reef runs ashore there.
        private float[] Reefs()
        {
            var r = _profile.Reefs;
            var ridges = _profile.Ridges;
            var reach = new float[Samples * Samples];
            // Only some seeds lay reefs, so worlds differ.
            if (Hash(Seed, 0, 303) >= r.SeedShare)
            {
                Array.Fill(reach, -1e9f);
                return reach;
            }
            var share = BoxShare(h => h > 0f ? 1f : 0f, r.Metres);
            System.Threading.Tasks.Parallel.For(0, Samples, j =>
            {
                for (int i = 0; i < Samples; i++)
                {
                    float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing);
                    float reef = Mathf.SmoothStep(r.RegionAbove - r.RegionSoft, r.RegionAbove + r.RegionSoft, Noise(x, z, r.RegionMetres, 20));
                    // Gone before the highlands' region begins (Crests' channel 16): their coasts are cliffs, which take no reef.
                    float edge = ridges.RegionAbove - ridges.RegionSoft;
                    float high = ridges.Lift <= 0f && ridges.Depth <= 0f ? 0f : Mathf.SmoothStep(edge - r.RegionSoft, edge, Noise(x, z, ridges.RegionMetres, 16));
                    reach[(j * Samples) + i] = 2f * r.Metres * (share[(j * Samples) + i] - r.Share - 1f + (reef * (1f - high)));
                    // A harbour's roads stay open: the reef line bends in to the shore each side of its block.
                    foreach (var harbour in SetPieces.Where(s => s.Kind == SetPieceKind.Harbour))
                    {
                        var past = (new Vector2(x, z) - harbour.Box.GetCenter()).Abs() - (0.5f * harbour.Box.Size);
                        reach[(j * Samples) + i] -= 4f * r.Metres * Mathf.SmoothStep(r.Metres, 0f, past.Max(Vector2.Zero).Length());
                    }
                }
            });
            return reach;
        }

        // One of Edges' fields at a world point, linear over each mesh triangle.
        private float Lattice(int which, float x, float z)
        {
            _edges ??= Edges();
            var f = _edges[which];
            int n = _quads + 1;
            float u = Math.Clamp((x - Centre.X + HalfExtent) / MeshMetres, 0f, _quads - 0.0001f), v = Math.Clamp((z - Centre.Y + HalfExtent) / MeshMetres, 0f, _quads - 0.0001f);
            int a = (int)u, b = (int)v, k = (b * n) + a;
            float fu = u - a, fv = v - b;
            return fv >= fu
                ? f[k] + (fu * (f[k + n + 1] - f[k + n])) + (fv * (f[k + n] - f[k]))
                : f[k] + (fu * (f[k + 1] - f[k])) + (fv * (f[k + n + 1] - f[k + 1]));
        }

        // Per mesh vertex, the share of its quads that are rock (crater rock left out) or tile scrub, less a half, plus a
        // noise. A border then follows a warped contour, not the quads. With edges off there is no noise length to read, and a
        // survey field still asks where rock and scrub lie.
        private float[][] Edges()
        {
            var e = _profile.GroundEdges;
            int n = _quads + 1;
            var rock = new float[n * n];
            var scrub = new float[n * n];
            var share = new float[n * n];
            float Warp(float x, float z, int channel) => e.Metres > 0f ? Math.Clamp(e.Noise * (Noise(x, z, e.Metres, channel) - 0.5f) / 0.15f, -0.45f, 0.45f) : 0f;
            System.Threading.Tasks.Parallel.For(0, n, b =>
            {
                for (int a = 0; a < n; a++)
                {
                    int r = 0, s = 0, c = 0;
                    for (int qz = Math.Max(0, b - 1); qz <= Math.Min(_quads - 1, b); qz++)
                    {
                        for (int qx = Math.Max(0, a - 1); qx <= Math.Min(_quads - 1, a); qx++)
                        {
                            float mx = Centre.X - HalfExtent + ((qx + 0.5f) * MeshMetres), mz = Centre.Y - HalfExtent + ((qz + 0.5f) * MeshMetres);
                            c++;
                            r += GroundAt(qx, qz) == Ground.Rock && !CraterAt(mx, mz) ? 1 : 0;
                            s += TileGroundAt(qx, qz) == Ground.Scrub ? 1 : 0;
                        }
                    }
                    float x = Centre.X - HalfExtent + (a * MeshMetres), z = Centre.Y - HalfExtent + (b * MeshMetres);
                    share[(b * n) + a] = (float)r / c;
                    // Held under a half, so the noise never raises a ground where none of its quads is, nor drops one inside.
                    rock[(b * n) + a] = ((float)r / c) - 0.5f + Warp(x, z, 21);
                    // A jungle valley's border follows its own field, past the tile's; a pad keeps none. The ground a set piece
                    // was levelled on is cleared of both, its rim too, or the scrub's strip would streak its gravel.
                    scrub[(b * n) + a] = SetPieces.Any(p => p.Tile == null && p.Box.Grow(1f).HasPoint(new Vector2(x, z))) ? -0.5f : Math.Max(((float)s / c) - 0.5f + Warp(x, z, 22),
                        PadAt(x, z) ? -0.5f : Math.Min(Jungle(x, z), 0.5f));
                }
            });
            return new[] { rock, scrub, share };
        }

        // Land pieces of a few mesh vertices (joined through 4-neighbours) with a vertex inside a reef line: the lagoon's islets.
        private bool[] Islets()
        {
            const int Most = 32;
            int n = _quads + 1, stride = (int)(MeshMetres / Spacing);
            var seen = new bool[n * n];
            var islets = new bool[n * n];
            bool Land(int a, int b) => At(a * stride, b * stride) > 0f;
            for (int k = 0; k < n * n; k++)
            {
                if (seen[k] || !Land(k % n, k / n))
                {
                    continue;
                }
                var piece = new List<int>();
                var todo = new Stack<int>();
                todo.Push(k);
                seen[k] = true;
                while (todo.Count > 0)
                {
                    int at = todo.Pop();
                    piece.Add(at);
                    foreach (var (da, db) in Sides)
                    {
                        int a = (at % n) + da, b = (at / n) + db;
                        if (a >= 0 && b >= 0 && a < n && b < n && !seen[(b * n) + a] && Land(a, b))
                        {
                            seen[(b * n) + a] = true;
                            todo.Push((b * n) + a);
                        }
                    }
                }
                if (piece.Count <= Most && piece.Exists(at => ReefDistance(Centre.X - HalfExtent + (at % n * MeshMetres), Centre.Y - HalfExtent + (at / n * MeshMetres)) > 0f))
                {
                    piece.ForEach(at => islets[at] = true);
                }
            }
            return islets;
        }

        // The profile's volcanic cones: samples 256 m apart, tried in a seeded order. A site's foot must be all land and no
        // highland, clear of every pin by the hills' hold. It keeps the spacing from earlier cones. On some seeds the first
        // is the active volcano.
        private List<Cone> Cones(float holdBeyond)
        {
            var v = _profile.Volcanoes;
            var cones = new List<Cone>();
            if (v.Cones <= 0)
            {
                return cones;
            }
            float pad = Math.Min(v.PadMetres, 0.9f * v.CraterMetres);
            float foot = Math.Max(Foot(new Cone(0f, 0f, false, true, pad)), Foot(new Cone(0f, 0f, false, false, pad)));
            var land = BoxShare(h => h > 0f ? 1f : 0f, foot);
            var sites = new List<(float Rank, int I, int J)>();
            for (int j = _fold; j < Samples - _fold; j += 8)
            {
                for (int i = _fold; i < Samples - _fold; i += 8)
                {
                    if (land[(j * Samples) + i] > 0.999f)
                    {
                        sites.Add((Hash(i, j, 300), i, j));
                    }
                }
            }
            foreach (var (_, i, j) in sites.OrderBy(s => s.Rank))
            {
                float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing);
                // The middle, then 32 points round half the foot and 32 round the foot.
                float Ring(int k) => k == 0 ? 0f : k <= 32 ? 0.5f * foot : foot;
                bool clear = cones.All(c => new Vector2(c.X - x, c.Z - z).Length() >= v.Spacing)
                    && Enumerable.Range(0, 65).All(k => Highland(x + (Ring(k) * MathF.Cos(k * MathF.PI / 16f)), z + (Ring(k) * MathF.Sin(k * MathF.PI / 16f))) <= 0f)
                    && Enumerable.Range(0, _held.Count).All(k => Hold(k, x, z, foot + (k < Blocks.Count ? holdBeyond : 0f)) <= 0f);
                if (clear)
                {
                    bool active = cones.Count == 0 && Hash(Seed, 0, 301) < v.ActiveShare;
                    cones.Add(new Cone(x, z, active, active || Hash(i, j, 302) < v.CalderaShare, active ? 0f : pad));
                }
                if (cones.Count == v.Cones)
                {
                    break;
                }
            }
            return cones;
        }

        // The small and medium pads (C15) at SeededSites, medium first, a seeded count of each. A site's
        // ground out to its fade stands over the beach, off rock, paving and beds, rising no more than the profile's relief.
        // It keeps off held boxes, cones and other pads. Its ground is levelled at its middle's mean, its scrub turned to sand.
        private void FieldPads(List<Pad> pads, float holdBeyond)
        {
            var t = _profile.Pads;
            foreach (var (size, metres, min, max) in new[] { (PadSize.Medium, t.MediumMetres, t.MediumMin, t.MediumMax), (PadSize.Small, t.SmallMetres, t.SmallMin, t.SmallMax) })
            {
                int count = Math.Min(max, min + (int)(Hash(Seed, (int)size, 310) * (max - min + 1)));
                float outer = (1.3f * metres) + t.FadeMetres;
                int laid = 0;
                foreach (var (x, z) in SeededSites(outer, 311 + (int)size))
                {
                    if (laid >= count)
                    {
                        break;
                    }
                    if (pads.Exists(p => new Vector2(p.Position.X - x, p.Position.Z - z).Length() < t.Spacing)
                        || Enumerable.Range(0, _held.Count).Any(k => Hold(k, x, z, outer + holdBeyond) > 0f)
                        || NearLandform(x, z, outer)
                        || (_lines?.Near(x, z, outer) ?? false)
                        || PadLevel(x, z, metres, outer, t.Relief) is not { } level)
                    {
                        continue;
                    }
                    Level(x, z, metres, outer, level);
                    pads.Add(new Pad(size, new Vector3(x, level, z), metres));
                    laid++;
                }
            }
        }

        // Whether ground at height h stands 5 m over the beach, off channel beds, rock, water and paving.
        private bool DryAt(float x, float z, float h) =>
            h >= _profile.BeachTop + 5f && Bilinear(_wash, x, z) <= 0f && GroundUnder(x, z) is not (Ground.Rock or Ground.Water or Ground.Paved);

        // Whether a world point lies within `metres` of a cone's, the butte's or a mesa's foot.
        private bool NearLandform(float x, float z, float metres) => _cones.Exists(c => new Vector2(c.X - x, c.Z - z).Length() < Foot(c) + metres)
            || (Butte is { } b && new Vector2(b.X - x, b.Z - z).Length() < b.Foot + metres)
            || Mesas.Any(m => new Vector2(m.X - x, m.Z - z).Length() < m.Foot + metres);

        // The mean height within a pad's radius at (x, z), or null where its ground out to `outer` fails FieldPads' rules.
        private float? PadLevel(float x, float z, float metres, float outer, float relief)
        {
            float low = float.MaxValue, high = float.MinValue, sum = 0f, edgeLow = float.MaxValue, edgeHigh = float.MinValue;
            int inside = 0;
            foreach (float r in new[] { 0f, 0.5f * metres, metres, 1.3f * metres, outer })
            {
                for (int k = 0; k < (r > 0f ? 16 : 1); k++)
                {
                    float px = x + (r * MathF.Cos(k * MathF.PI / 8f)), pz = z + (r * MathF.Sin(k * MathF.PI / 8f)), h = Bilinear(_h, px, pz);
                    if (!DryAt(px, pz, h))
                    {
                        return null;
                    }
                    // The levelled ground keeps within the relief, the fade's ring within twice it of the level: the ease makes up the rest.
                    (low, high) = r < outer ? (Math.Min(low, h), Math.Max(high, h)) : (low, high);
                    (edgeLow, edgeHigh) = r < outer ? (edgeLow, edgeHigh) : (Math.Min(edgeLow, h), Math.Max(edgeHigh, h));
                    (sum, inside) = r <= metres ? (sum + h, inside + 1) : (sum, inside);
                }
            }
            float level = sum / inside;
            return high - low <= relief && level - edgeLow <= 2f * relief && edgeHigh - level <= 2f * relief ? level : null;
        }

        // Levels the samples round (x, z) at `level` inside a ragged rim 1 to 1.3 times `metres` out, easing back to `outer`.
        // The tile's scrub inside the rim turns to sand, so the pad reads as a clearing whose edge the ground's edge field blends.
        private void Level(float x, float z, float metres, float outer, float level)
        {
            int i0 = Math.Max(0, (int)MathF.Floor((x - outer - Centre.X + HalfExtent) / Spacing)), i1 = Math.Min(Samples - 1, (int)MathF.Ceiling((x + outer - Centre.X + HalfExtent) / Spacing));
            int j0 = Math.Max(0, (int)MathF.Floor((z - outer - Centre.Y + HalfExtent) / Spacing)), j1 = Math.Min(Samples - 1, (int)MathF.Ceiling((z + outer - Centre.Y + HalfExtent) / Spacing));
            float fade = _profile.Pads.FadeMetres;
            float Rim(float px, float pz) => metres * (1f + (0.3f * Math.Clamp((Noise(px, pz, 2f * metres, 24) - 0.35f) / 0.3f, 0f, 1f)));
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    float px = Centre.X - HalfExtent + (i * Spacing), pz = Centre.Y - HalfExtent + (j * Spacing), rim = Rim(px, pz);
                    float w = Mathf.SmoothStep(rim + fade, rim, new Vector2(px - x, pz - z).Length());
                    _h[(j * Samples) + i] = Mathf.Lerp(_h[(j * Samples) + i], level, w);
                }
            }
            // Only quads within the rim's widest reach can turn, so the rim's noise is not drawn over the whole map.
            float reach = (1.3f * metres) + MeshMetres;
            int qx0 = Math.Max(0, (int)MathF.Floor((x - reach - Centre.X + HalfExtent) / MeshMetres)), qx1 = Math.Min(_quads - 1, (int)MathF.Ceiling((x + reach - Centre.X + HalfExtent) / MeshMetres));
            int qz0 = Math.Max(0, (int)MathF.Floor((z - reach - Centre.Y + HalfExtent) / MeshMetres)), qz1 = Math.Min(_quads - 1, (int)MathF.Ceiling((z + reach - Centre.Y + HalfExtent) / MeshMetres));
            for (int qz = qz0; qz <= qz1; qz++)
            {
                for (int qx = qx0; qx <= qx1; qx++)
                {
                    float mx = Centre.X - HalfExtent + ((qx + 0.5f) * MeshMetres), mz = Centre.Y - HalfExtent + ((qz + 0.5f) * MeshMetres);
                    if (new Vector2(mx - x, mz - z).Length() < Rim(mx, mz) && _ground[(qz * _quads) + qx] == (byte)Ground.Scrub)
                    {
                        _ground[(qz * _quads) + qx] = (byte)Ground.Sand;
                    }
                }
            }
        }

        // A cone's height at a world point, below the sea past its foot. Its flanks fall at the profile's slope from its
        // crater's rim, the crater falling straight to the vent as C3's volcano1 does. A cone with no crater rounds its top
        // over the crater's width into the flanks' slope, so a 64 m mesh draws no sharp tip. A pad is level out to its radius.
        private float ConeTop(Cone c, float x, float z)
        {
            var v = _profile.Volcanoes;
            float r = new Vector2(x - c.X, z - c.Z).Length(), w = v.CraterMetres, p = c.Pad;
            float top = c.Crater
                ? (r < p ? v.Summit - v.CraterDepth : r < w ? v.Summit - (v.CraterDepth * (1f - ((r - p) / (w - p)))) : v.Summit - (v.Slope * (r - w)))
                : r < p ? v.Summit : r < p + w ? v.Summit - (v.Slope * (r - p) * (r - p) / (2f * w)) : v.Summit - (v.Slope * (r - p - (0.5f * w)));
            // Unclamped: a floor of 0 lifted every sea sample on the map to y = 0, so no shore was cut at the waterline.
            return top;
        }

        // Where a cone's flanks reach the sea: past its rim, or half the crater's width past a rounded top's pad.
        private float Foot(Cone c) => (_profile.Volcanoes.Summit / _profile.Volcanoes.Slope) + (c.Crater ? _profile.Volcanoes.CraterMetres : c.Pad + (0.5f * _profile.Volcanoes.CraterMetres));

        // Two on a crater's lip square (CraterLip), as C3's crateredge spans 128 m each way round its vent. One on a cone's
        // flanks, which keep their ground as C3's forest does. Zero off every cone.
        private int ConeGround(float x, float z)
        {
            if (CraterAt(x, z))
            {
                return 2;
            }
            return _cones.Exists(c => new Vector2(x - c.X, z - c.Z).Length() < Foot(c)) ? 1 : 0;
        }

        // The metres along the breaks' straight line a world point lies, and off its bent one. The second is the offset over the
        // stretch the bend's lean gives, so a bend keeps the draw's width.
        private (float Along, float Off) BreaksPlace(Draw b, float x, float z)
        {
            var p = FromBreaks(b, x, z);
            float s = p.Dot(b.Along), lean = (BreaksBend(s + 16f) - BreaksBend(s - 16f)) / 32f;
            return (s, (p.Dot(b.Along.Orthogonal()) - BreaksBend(s)) / MathF.Sqrt(1f + (lean * lean)));
        }

        // Metres the breaks' middle bends off its straight line, `s` metres along it.
        private float BreaksBend(float s) => _profile.Breaks.Meander * (Fbm(s, 0f, _profile.Breaks.Bend, 50) - 0.5f) / 0.15f;

        // The breaks' middle `s` metres along, from the grid's centre.
        private Vector2 BreaksPoint(Draw b, float s) => b.At + (b.Along * s) + (b.Along.Orthogonal() * BreaksBend(s));

        // A world point from the draw's own, read after the fold, so the border block's two sides read alike.
        private Vector2 FromBreaks(Draw b, float x, float z) =>
            new Vector2(FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing)) - b.At;

        // The metres along the draw either way at which its middle leaves the square `half` metres about the grid's centre.
        private (float From, float To) BreaksSpan(Draw b, float half, float step)
        {
            float End(float dir)
            {
                float s = 0f;
                while (BreaksPoint(b, s + (dir * step)) is var p && MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) <= half)
                {
                    s += dir * step;
                }
                return s;
            }
            return (End(-1f), End(1f));
        }

        // The breaks' draw: a line through a point near the map's middle. A hold would fill its floor in, so it is the first of the
        // seed's draws to clear every held box's fade, else the clearest. The floor falls at the profile's grade the way the ground
        // falls. It lies the draw's depth under the ground on average, and nowhere less than LeastCut of that.
        private Draw PlanBreaks(float holdBeyond)
        {
            const int Tries = 256;
            const float Step = 64f, LeastCut = 0.6f;
            var t = _profile.Breaks;
            float depth = Hash(Seed, 0, 334) < t.DeepShare ? t.DeepDepth : Mathf.Lerp(t.DepthMin, t.DepthMax, Hash(Seed, 0, 335));
            float clear = t.FloorMetres + t.WallMetres + holdBeyond, most = -1f;
            Draw best = default;
            for (int k = 0; k < Tries && most < clear; k++)
            {
                float angle = MathF.PI * Hash(Seed, k, 331);
                var at = new Vector2(Hash(Seed, k, 332) - 0.5f, Hash(Seed, k, 333) - 0.5f) * (0.5f * HalfExtent);
                var tried = new Draw(at, new Vector2(MathF.Cos(angle), MathF.Sin(angle)), depth, 0f, 0f, 0f, 0f);
                var (from, to) = BreaksSpan(tried, HalfExtent - BorderMetres, Step);
                float least = float.MaxValue;
                for (float s = from; s <= to; s += Step)
                {
                    var p = Centre + BreaksPoint(tried, s);
                    foreach (var box in _held)
                    {
                        var off = (p - box.GetCenter()).Abs() - (0.5f * box.Size);
                        least = Math.Min(least, new Vector2(Math.Max(off.X, 0f), Math.Max(off.Y, 0f)).Length());
                    }
                }
                if (least > most)
                {
                    (most, best) = (least, tried with { From = from, To = to });
                }
            }

            // The ground along the middle: the tiles' heights and the swell, as the height loop lays them.
            var ground = new List<(float S, float Y)>();
            var (first, last) = BreaksSpan(best, HalfExtent - (0.5f * BorderMetres), Step);
            for (float s = first; s <= last; s += Step)
            {
                var p = Centre + BreaksPoint(best, s);
                ground.Add((s, Bilinear(_h, p.X, p.Y) + Swell(p.X, p.Y)));
            }
            float middle = ground.Average(g => g.S), mean = ground.Average(g => g.Y);
            float fall = ground.Sum(g => (g.S - middle) * (g.Y - mean)) > 0f ? -t.FloorFall : t.FloorFall;
            best = best with { Fall = fall, Level = mean + (fall * middle) - depth };
            return best with { Level = best.Level - Math.Max((LeastCut * depth) - ground.Min(g => g.Y - best.Floor(g.S)), 0f) };
        }

        // The butte: sites 256 m apart in a seeded order, the first whose foot keeps off the held boxes and the breaks. Its top
        // stands its height over the mean ground under it, ragged at the rim, rounding into straight flanks that blend into the ground.
        private ButteSite? LayButte(float holdBeyond)
        {
            var t = _profile.Buttes;
            float height = Mathf.Lerp(t.HeightMin, t.HeightMax, Hash(Seed, 0, 337)), radius = Mathf.Lerp(t.RadiusMin, t.RadiusMax, Hash(Seed, 0, 338));
            // Where the flanks pass 60 m under the ground the top stands on, deeper than the swell reaches over a butte's width.
            float foot = (radius * (1f + t.Rag)) + t.Shoulder + ((height + 60f) / t.Slope);
            int margin = _fold + (int)MathF.Ceiling(foot / Spacing);
            var sites = new List<(float Rank, int I, int J)>();
            for (int j = margin; j < Samples - margin; j += 8)
            {
                for (int i = margin; i < Samples - margin; i += 8)
                {
                    sites.Add((Hash(i, j, 339), i, j));
                }
            }
            foreach (var (_, si, sj) in sites.OrderBy(s => s.Rank))
            {
                float x = Centre.X - HalfExtent + (si * Spacing), z = Centre.Y - HalfExtent + (sj * Spacing);
                if (Enumerable.Range(0, _held.Count).Any(k => Hold(k, x, z, foot + holdBeyond) > 0f)
                    || Enumerable.Range(0, 33).Any(k => BreaksAt(x + (k == 0 ? 0f : foot * MathF.Cos(k * MathF.PI / 16f)), z + (k == 0 ? 0f : foot * MathF.Sin(k * MathF.PI / 16f))) > 0f))
                {
                    continue;
                }
                float sum = 0f;
                for (int k = 0; k < 17; k++)
                {
                    float r = k == 0 ? 0f : radius;
                    sum += Bilinear(_h, x + (r * MathF.Cos(k * MathF.PI / 8f)), z + (r * MathF.Sin(k * MathF.PI / 8f)));
                }
                float w = t.Shoulder, slope = t.Slope;
                Raise(x, z, radius, (sum / 17f) + height, foot, t.Rag, radius, 53, t.Blend, e => e < w ? slope * e * e / (2f * w) : slope * (e - (0.5f * w)));
                return new ButteSite(x, z, height, radius, foot);
            }
            return null;
        }

        // The caprock mesas: a seeded count on some seeds, at sites 256 m apart in a seeded order. Sites near the breaks come
        // first. Each cap keeps off the breaks, its foot off the held boxes, the butte and the others.
        private List<ButteSite> LayMesas(float holdBeyond)
        {
            var t = _profile.Mesas;
            var laid = new List<ButteSite>();
            int count = Math.Min(t.CountMax, t.CountMin + (int)(Hash(Seed, 0, 341) * (t.CountMax - t.CountMin + 1)));
            for (int n = 0; n < count; n++)
            {
                float height = Mathf.Lerp(t.HeightMin, t.HeightMax, Hash(Seed, n, 342)), radius = Mathf.Lerp(t.RadiusMin, t.RadiusMax, Hash(Seed, n, 343));
                float cliff = t.CliffShare * height;
                float rim = radius * (1f + t.Rag);
                // Where the talus passes 60 m under the ground the cap stands on.
                float foot = rim + t.Cap + (cliff / t.CliffSlope) + ((height - cliff + 60f) / t.TalusSlope);
                int margin = _fold + (int)MathF.Ceiling(foot / Spacing);
                float Ring(int k, float r, bool z) => k == 0 ? 0f : r * (z ? MathF.Sin(k * MathF.PI / 8f) : MathF.Cos(k * MathF.PI / 8f));
                var sites = new List<(int Near, float Rank, float X, float Z)>();
                for (int j = margin; j < Samples - margin; j += 8)
                {
                    for (int i = margin; i < Samples - margin; i += 8)
                    {
                        float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing);
                        float reach = rim + t.NearMetres;
                        bool near = _breaks != null && Enumerable.Range(1, 16).Any(k => BreaksAt(x + Ring(k, reach, false), z + Ring(k, reach, true)) > 0f);
                        sites.Add((near ? 0 : 1, Hash(i, j, 344 + n), x, z));
                    }
                }
                foreach (var (_, _, x, z) in sites.OrderBy(s => s.Near).ThenBy(s => s.Rank))
                {
                    // The talus stops halfway down the breaks' walls, where it would else dam the floor.
                    if (Enumerable.Range(0, 17).Any(k => BreaksAt(x + Ring(k, rim, false), z + Ring(k, rim, true)) > 0f || BreaksAt(x + Ring(k, foot, false), z + Ring(k, foot, true)) > 0.5f)
                        || Enumerable.Range(0, _held.Count).Any(k => Hold(k, x, z, foot + holdBeyond) > 0f)
                        || (Butte is { } b && new Vector2(b.X - x, b.Z - z).Length() < b.Foot + rim)
                        || laid.Exists(m => new Vector2(m.X - x, m.Z - z).Length() < m.Foot + rim))
                    {
                        continue;
                    }
                    float sum = 0f;
                    for (int k = 0; k < 17; k++)
                    {
                        sum += Bilinear(_h, x + Ring(k, radius, false), z + Ring(k, radius, true));
                    }
                    float cap = t.Cap, cs = t.CliffSlope, drop = cliff, talus = t.TalusSlope;
                    // A thin rounded cap edge, the cliff band at its slope down to its share of the height, then the talus skirt.
                    Raise(x, z, radius, (sum / 17f) + height, foot, t.Rag, 2f * radius, 54, t.Blend, e => e < cap ? cs * e * e / (2f * cap)
                        : cs * (e - (0.5f * cap)) < drop ? cs * (e - (0.5f * cap)) : drop + (talus * (e - (0.5f * cap) - (drop / cs))));
                    laid.Add(new ButteSite(x, z, height, radius, foot));
                    break;
                }
            }
            return laid;
        }

        // Raises a landform at (x, z) to `level` inside its ragged rim, falling by `fall` of the metres past the rim. The rim
        // noise is read round the circle so it closes on itself. A smooth maximum over `blend` meets the ground without a crease.
        private void Raise(float x, float z, float radius, float level, float foot, float rag, float ragMetres, int channel, float blend, Func<float, float> fall)
        {
            int i0 = Math.Max(0, (int)MathF.Floor((x - foot - Centre.X + HalfExtent) / Spacing)), i1 = Math.Min(Samples - 1, (int)MathF.Ceiling((x + foot - Centre.X + HalfExtent) / Spacing));
            int j0 = Math.Max(0, (int)MathF.Floor((z - foot - Centre.Y + HalfExtent) / Spacing)), j1 = Math.Min(Samples - 1, (int)MathF.Ceiling((z + foot - Centre.Y + HalfExtent) / Spacing));
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    float px = Centre.X - HalfExtent + (i * Spacing), pz = Centre.Y - HalfExtent + (j * Spacing);
                    float r = new Vector2(px - x, pz - z).Length();
                    var dir = r > 1f ? new Vector2(px - x, pz - z) / r : Vector2.Right;
                    float rim = radius * (1f + (rag * Math.Clamp((Noise(x + (dir.X * radius), z + (dir.Y * radius), ragMetres, channel) - 0.5f) / 0.15f, -1f, 1f)));
                    float e = r - rim;
                    float top = e < 0f ? level : level - fall(e);
                    float ground = _h[(j * Samples) + i];
                    float mix = Math.Clamp(0.5f + (0.5f * (top - ground) / blend), 0f, 1f);
                    float raised = Mathf.Lerp(ground, top, mix) + (blend * mix * (1f - mix));
                    _h[(j * Samples) + i] = raised;
                    _carve![(j * Samples) + i] += raised - ground;
                }
            }
        }

        // The waterline's pieces in each quad: where its two triangles (split as HeightAt reads them) cross y = 0.
        private List<(Vector2 A, Vector2 B)>?[] Waterline()
        {
            int stride = (int)(MeshMetres / Spacing);
            float x0 = Centre.X - HalfExtent, z0 = Centre.Y - HalfExtent;
            Vector3 P(int a, int b) => new(x0 + (a * MeshMetres), At(a * stride, b * stride), z0 + (b * MeshMetres));
            var pieces = new List<(Vector2 A, Vector2 B)>?[_quads * _quads];
            for (int qz = 0; qz < _quads; qz++)
            {
                for (int qx = 0; qx < _quads; qx++)
                {
                    var (c0, c1, c2, c3) = (P(qx, qz), P(qx, qz + 1), P(qx + 1, qz + 1), P(qx + 1, qz));
                    foreach (var tri in new[] { new[] { c0, c1, c2 }, new[] { c0, c2, c3 } })
                    {
                        var cut = new List<Vector2>(2);
                        for (int k = 0; k < 3; k++)
                        {
                            var (p, q) = (tri[k], tri[(k + 1) % 3]);
                            if ((p.Y < 0f) != (q.Y < 0f))
                            {
                                var at = p.Lerp(q, p.Y / (p.Y - q.Y));
                                cut.Add(new Vector2(at.X, at.Z));
                            }
                        }
                        if (cut.Count == 2)
                        {
                            (pieces[(qz * _quads) + qx] ??= new()).Add((cut[0], cut[1]));
                        }
                    }
                }
            }
            return pieces;
        }

        private Ground GroundUnder(float x, float z) =>
            GroundAt((int)MathF.Floor((x - Centre.X + HalfExtent) / MeshMetres), (int)MathF.Floor((z - Centre.Y + HalfExtent) / MeshMetres));

        private float ValueNoise(float x, float z, int layer)
        {
            int xi = (int)MathF.Floor(x), zi = (int)MathF.Floor(z);
            float u = Smooth(x - xi), v = Smooth(z - zi);
            float a = Hash(xi, zi, layer) + ((Hash(xi + 1, zi, layer) - Hash(xi, zi, layer)) * u);
            float b = Hash(xi, zi + 1, layer) + ((Hash(xi + 1, zi + 1, layer) - Hash(xi, zi + 1, layer)) * u);
            return a + ((b - a) * v);
        }


        private float Swell(float x, float z) => _profile.Swell.Depth * Math.Clamp((Noise(x, z, _profile.Swell.Metres, 3) - 0.5f) / 0.15f, -1.5f, 1.5f);

        // The swell and the inland rise, held at each pinned tile's centre value (held) within 0.7 of its half-size on both axes.
        // So a pad, and a runway along a long box, stay level. It fades back by the box's edges.
        private float PinnedSwell(float x, float z, float[] held, float rise)
        {
            float swell = Swell(x, z) + rise;
            for (int k = 0; k < held.Length; k++)
            {
                swell = Mathf.Lerp(swell, held[k], Hold(k, x, z));
            }
            return swell;
        }

        // Each sample's channel weight on plateau tops (TopLow to TopHigh) clear of other ground within ClearMetres, held
        // off pinned tiles as the hills are. Read at the mesh's vertices first, then between them only beside a bed.
        private float[] Channels()
        {
            var wash = new float[Samples * Samples];
            var c = _profile.Channels;
            float topLow = c.TopLow, topHigh = c.TopHigh, clearFrom = c.ClearFrom, holdBeyond = _profile.Hills.HoldBeyond;
            var top = BoxShare(h => h >= topLow && h <= topHigh ? 1f : 0f, c.ClearMetres);

            // A border sample pairs with its twin mirrored about the border block's middle, as the noise folds. It lays a bed
            // only where both stand on plateau top, so the block's two sides match and no bed leaves the top.
            int Twin(int i) => i <= _fold ? _fold - i : i >= Samples - 1 - _fold ? (2 * (Samples - 1)) - _fold - i : i;
            float Bed(int i, int j)
            {
                float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing);
                float share = Math.Min(Math.Min(top[(j * Samples) + i], top[(j * Samples) + Twin(i)]),
                    Math.Min(top[(Twin(j) * Samples) + i], top[(Twin(j) * Samples) + Twin(i)]));
                float bed = Mathf.SmoothStep(clearFrom, 1f, share);
                bed = bed > 0f ? bed * Channel(x, z) : 0f;
                for (int k = 0; k < _held.Count && bed > 0f; k++)
                {
                    bed *= 1f - Hold(k, x, z, holdBeyond);
                }
                return bed;
            }

            // Each sample is pure, so the rows run in parallel. The second pass writes no vertex sample, and reads only those.
            int stride = (int)(MeshMetres / Spacing);
            System.Threading.Tasks.Parallel.For(0, ((Samples - 1) / stride) + 1, r =>
            {
                int j = r * stride;
                for (int i = 0; i < Samples; i += stride)
                {
                    wash[(j * Samples) + i] = Bed(i, j);
                }
            });

            // A bed crossing a quad passes within half a quad of one of its corners, inside its half-width, so that corner reads it.
            System.Threading.Tasks.Parallel.For(0, Samples, j =>
            {
                for (int i = 0; i < Samples; i++)
                {
                    int i0 = i - (i % stride), j0 = j - (j % stride), i1 = Math.Min(i0 + stride, Samples - 1), j1 = Math.Min(j0 + stride, Samples - 1);
                    if ((i % stride != 0 || j % stride != 0)
                        && wash[(j0 * Samples) + i0] + wash[(j0 * Samples) + i1] + wash[(j1 * Samples) + i0] + wash[(j1 * Samples) + i1] > 0f)
                    {
                        wash[(j * Samples) + i] = Bed(i, j);
                    }
                }
            });
            return wash;
        }

        // How many channel samples above 0 lie below and left of each corner, for BedReaches.
        private int[] BedSum()
        {
            int n = Samples + 1;
            var sum = new int[n * n];
            for (int j = 0; j < Samples; j++)
            {
                int row = 0;
                for (int i = 0; i < Samples; i++)
                {
                    row += _wash[(j * Samples) + i] > 0f ? 1 : 0;
                    sum[((j + 1) * n) + i + 1] = sum[(j * n) + i + 1] + row;
                }
            }
            return sum;
        }

        // A per-sample field at a world point, bilinear between samples.
        private float Bilinear(float[] f, float x, float z)
        {
            float u = Math.Clamp((x - Centre.X + HalfExtent) / Spacing, 0f, Samples - 1.001f), v = Math.Clamp((z - Centre.Y + HalfExtent) / Spacing, 0f, Samples - 1.001f);
            int a = (int)u, b = (int)v, k = (b * Samples) + a;
            float fu = u - a, fv = v - b;
            float lo = f[k] + ((f[k + 1] - f[k]) * fu), hi = f[k + Samples] + ((f[k + Samples + 1] - f[k + Samples]) * fu);
            return lo + ((hi - lo) * fv);
        }

        // The mean of `share` over the tile ground within `metres` of each sample, a square along both axes.
        private float[] BoxShare(Func<float, float> share, float metres)
        {
            int r = (int)(metres / Spacing), n = Samples;
            var high = new float[n * n];
            for (int k = 0; k < high.Length; k++)
            {
                high[k] = share(_h[k]);
            }

            // A running box sum along x, then along z; past the grid's edge it reads the repeat as At does.
            float Wrap(float[] a, int i, int j, bool alongX)
            {
                int c = Math.Clamp(i < 0 ? i + _fold : i >= n ? i - _fold : i, 0, n - 1);
                return alongX ? a[(j * n) + c] : a[(c * n) + j];
            }
            foreach (bool alongX in new[] { true, false })
            {
                var sum = new float[n * n];
                for (int j = 0; j < n; j++)
                {
                    float run = 0f;
                    for (int i = -r; i <= r; i++)
                    {
                        run += Wrap(high, i, j, alongX);
                    }
                    for (int i = 0; i < n; i++)
                    {
                        sum[alongX ? (j * n) + i : (i * n) + j] = run / ((2 * r) + 1);
                        run += Wrap(high, i + r + 1, j, alongX) - Wrap(high, i - r, j, alongX);
                    }
                }
                high = sum;
            }
            return high;
        }

        // Floods the dam's lake and gives its models: the wall's blocks at the crest's height, the works on the ground.
        private List<PlacedObject> LayDam(SetPiece dam)
        {
            var t = _profile.SetPieces;
            float half = 0.5f * t.DamLength;
            var middle = dam.At(t.DamLineX, t.DamLineZ);
            float floor = HeightAt(middle.X, middle.Y), crest = floor + t.DamCrest;
            var depth = Enumerable.Range(0, (int)(t.DamLength / 5f) + 1).Select(i => dam.At(t.DamLineX - half + (i * 5f), t.DamLineZ)).Select(p => crest - HeightAt(p.X, p.Y)).ToArray();
            _lines?.Flood(new GeneratedLines.LinePoint(middle, floor, 20f, dam.At(t.DamLineX, t.DamLineZ + 1f) - middle, 0f, 120f, false), floor + t.DamLevel, ownValley: true);
            return SetPieceKit.Dam(t.DamLength, depth).ConvertAll(p => Placed(dam, p with { Along = t.DamLineX - half + p.Along, Across = t.DamLineZ + p.Across }, crest));
        }

        // Gravels the harbour's yard and gives its models. The quay, the pier and what stands on them lie at the deck's height, the
        // rest on the yard.
        private List<PlacedObject> LayHarbour(SetPiece harbour)
        {
            bool mirrored = Hash(Seed, 0, 232) < 0.5f;
            Gravel(harbour, SetPieceKit.HarbourYard(mirrored));
            var apron = harbour.At(SetPieceKit.ApronMiddle.X, SetPieceKit.ApronMiddle.Y);
            float deck = HeightAt(apron.X, apron.Y);
            return SetPieceKit.Harbour(2 + (int)(2f * Hash(Seed, 0, 231)), mirrored).ConvertAll(p => Placed(harbour, p, deck));
        }

        // Lays gravel on the quads of boxes in a set piece's frame.
        private void Gravel(SetPiece piece, IEnumerable<Rect2> boxes)
        {
            foreach (var box in boxes)
            {
                for (var p = box.Position; p.Y < box.End.Y; p = p.X + MeshMetres < box.End.X ? new Vector2(p.X + MeshMetres, p.Y) : new Vector2(box.Position.X, p.Y + MeshMetres))
                {
                    var quad = (piece.At(p.X + (0.5f * MeshMetres), p.Y + (0.5f * MeshMetres)) - Centre + new Vector2(HalfExtent, HalfExtent)) / MeshMetres;
                    Yard((int)quad.X, (int)quad.Y);
                }
            }
        }

        // Takes a piece standing on the world's own ground among the blocks. A bare one's scrub turns to sand as a pad's does.
        private void Enter(SetPiece piece, bool bare = true)
        {
            // Half a quad smaller: a held box keeps a track a whole quad off, and one may run along the piece's ground.
            _held.Insert(Blocks.Count, piece.Box.Grow(-0.5f * MeshMetres));
            Blocks = Blocks.Append(piece.Box).ToList();
            SetPieces = SetPieces.Append(piece).ToList();
            if (!bare)
            {
                return;
            }
            _edges = null;
            var low = (piece.Box.Position - Centre + new Vector2(HalfExtent, HalfExtent)) / MeshMetres;
            for (int k = 0, wide = (int)(piece.Box.Size.X / MeshMetres); k < wide * (int)(piece.Box.Size.Y / MeshMetres); k++)
            {
                ref byte g = ref _ground[(((int)low.Y + (k / wide)) * _quads) + (int)low.X + (k % wide)];
                g = g == (byte)Ground.Scrub ? (byte)Ground.Sand : g;
            }
        }

        // A kit's piece in the world, its along and across metres from the block's low corner: over the datum, or on the ground.
        private PlacedObject Placed(SetPiece block, SetPieceKit.Piece p, float datum)
        {
            var at = block.At(p.Along, p.Across);
            bool ground = float.IsNaN(p.Y);
            return new PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(at.X, ground ? HeightAt(at.X, at.Y) : datum + p.Y, at.Y), block.Heading(p.Heading), 8f, Origin: !ground);
        }

        // The boxes the parallel ridges hold off: each pin's and set piece's box, and the square a large pad offers round its
        // middle. A pad's whole tile is two cells, wider than a ridge gap should be.
        private List<Rect2> RidgeHolds(int blocks)
        {
            float r = _profile.Pads.LargeMetres;
            return _held.Select((box, k) => k < blocks ? box : new Rect2(box.GetCenter() - new Vector2(r, r), new Vector2(2f * r, 2f * r))).ToList();
        }

        // 1 within 0.7 of held box k's half-size on both axes, 0 past its box widened by `beyond` metres.
        private float Hold(int k, float x, float z, float beyond = 0f)
        {
            var (middle, half) = (_held[k].GetCenter(), 0.5f * _held[k].Size);
            return Mathf.SmoothStep(half.X + beyond, 0.7f * half.X, MathF.Abs(x - middle.X)) * Mathf.SmoothStep(half.Y + beyond, 0.7f * half.Y, MathF.Abs(z - middle.Y));
        }

        // The breaks' draw: a point on its line in folded metres, its direction, and its mean depth. Its floor lies at Level abreast
        // of the point and falls Fall metres a metre along. Before From and past To, in the border block, it is level to meet its image.
        private readonly record struct Draw(Vector2 At, Vector2 Along, float Depth, float Level, float Fall, float From, float To)
        {
            public float Floor(float s) => Level - (Fall * Math.Clamp(s, From, To));
        }

        // A volcanic cone: its middle, whether it is the active volcano, whether it has a crater, and its level pad's radius.
        private readonly record struct Cone(float X, float Z, bool Active, bool Crater, float Pad);
    }

    // The worlds of the chapters tile objects and paints borrow from, each read on first use and let go with this.
    // The borrowed chapter's world is the build's own.
    private sealed class Donors
    {
        private readonly GameZ _gamez;
        private readonly Func<string, GameZ?>? _read;
        private readonly string _own;
        private readonly Dictionary<string, (GameZ? World, Dictionary<int, int> Meshes, Dictionary<int, int> Materials, double Ms, double Mb)> _chapters =
            new(StringComparer.OrdinalIgnoreCase);

        public Donors(GameZ gamez, Func<string, GameZ?>? read, string own) => (_gamez, _read, _own) = (gamez, read, own);

        /// <summary>The other chapters' textures the copies and paints draw with, which the build's archive borrows.</summary>
        public HashSet<Borrowing> Textures { get; } = new();

        /// <summary>The world of <paramref name="chapter"/>, the borrowed chapter where null; null where the install lacks it.</summary>
        public GameZ? Of(string? chapter)
        {
            if (chapter == null || chapter.Equals(_own, StringComparison.OrdinalIgnoreCase))
            {
                return _gamez;
            }
            if (!_chapters.TryGetValue(chapter, out var entry))
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
                var world = _read?.Invoke(chapter);
                _chapters[chapter] = entry = (world, new(), new(), System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                    (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1048576.0);
            }
            return entry.World;
        }

        /// <summary>Lists a paint's texture, which takes its name over from the build's own archive.</summary>
        public void Borrow(string? chapter, string texture)
        {
            if (Of(chapter) != _gamez)
            {
                Textures.Add(new Borrowing(chapter!.ToUpperInvariant(), texture.ToLowerInvariant(), true));
            }
        }

        /// <summary>Copies <paramref name="source"/>, a node of <paramref name="chapter"/>'s world, into the build's.</summary>
        public int Copy(string? chapter, GameZNode source)
        {
            if (Of(chapter) == _gamez)
            {
                return _gamez.CopySubtree(source);
            }
            var entry = _chapters[chapter!];
            int copy = _gamez.CopySubtreeFrom(entry.World!, source, entry.Meshes, entry.Materials);
            foreach (var m in entry.Materials.Values.Select(m => _gamez.Materials[m]))
            {
                Textures.UnionWith(m.CycleTextures.Append(m.TextureName ?? "").Where(n => n.Length > 0)
                    .Select(n => new Borrowing(chapter!.ToUpperInvariant(), System.IO.Path.GetFileNameWithoutExtension(n).ToLowerInvariant(), false)));
            }
            return copy;
        }

        public void Report()
        {
            foreach (var (chapter, e) in _chapters)
            {
                if (e.World == null)
                {
                    Log.Warn("world", $"generated world: this install has no {chapter} world, so its objects are left out and its paints draw the plain paving");
                    continue;
                }
                Log.Info("world", $"generated world: read {chapter}'s world in {e.Ms:0} ms allocating {e.Mb:0} MB, took {e.Meshes.Count} meshes, {e.Materials.Count} materials, {Textures.Count(b => b.Chapter.Equals(chapter, StringComparison.OrdinalIgnoreCase))} textures");
            }
        }

    }
}

/// <summary>
/// The generated world a career contract flies (PLAN-generated-worlds decision 2). Its tiles solve from the seed, with a sea along -z on a
/// coast. The grid is that first solve, saved once, so every later read lays the same world. The piece is the set piece the
/// contract is about, null for a job that names none.
/// </summary>
public sealed record GeneratedStage(string Biome, int Seed, bool Coast, SavedGrid? Grid = null, SetPieceKind? Piece = null);
