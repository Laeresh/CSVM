using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// The <c>--stage=generated:desert,&lt;seed&gt;</c> prototype: C2's decoded world with its ground
/// swapped, before anything is built, for pre-built desert tiles the <see cref="TileSolver"/> fits
/// together from the seed. The chunks are ordinary
/// gamez meshes in <c>world1</c>'s partition grid, painted with C2's own terrain materials. The
/// sky, weather, colliders, clutter stamps and Rich vegetation build over them unchanged.
/// A <c>desert-coast</c> stage adds a sea along -z in C2's sea material, which the Enhanced ocean replaces.
/// </summary>
public static class GeneratedWorld
{
    /// <summary>The chapter whose world, textures and sky the desert borrows.</summary>
    public const string Chapter = "C2";

    /// <summary>The one biome the prototype knows.</summary>
    public const string Biome = "desert";

    /// <summary>Chunks along one side; each is one partition cell.</summary>
    public const int ChunksPerSide = 16;

    /// <summary>A chunk's side, metres: the original worlds' 1024 m partition cell.</summary>
    public const float ChunkMetres = 1024f;

    /// <summary>Metres between mesh vertices. Finer than the original's 256 m polygons, so a
    /// mesa side can stand steep.</summary>
    public const float MeshMetres = 64f;

    /// <summary>Where a flight starts when nothing placed it: over the middle, above the mesas.</summary>
    public const float SpawnAltitude = 600f;

    /// <summary>The stage spec's biome for a coastal world: the desert with the sea along its -z edge.</summary>
    public const string CoastBiome = "desert-coast";

    /// <summary>The open-sea tile a coastal world's -z border strip holds, which the map edge repeats.</summary>
    public const string OpenSea = "SS-SS-SS-SS";

    /// <summary>Cells in from the open-sea strip where a coastal world's coast may fall. Landward of
    /// them no tile has a sea corner, so the sea never pits the basin.</summary>
    public const int CoastCells = 6;

    /// <summary>C2's <c>world1</c> area is -12288..0 on both axes; the desert is centred on it.</summary>
    public static readonly Vector2 Centre = new(-6144f, -6144f);

    internal const float MetresPerRepeat = 256f;
    internal const float CliffMetresPerRepeat = 190f;
    internal const float ShadeFloor = 0.25f;
    internal const string ScrubEdgeTexture = "desert_scrub_edge";
    internal const string RockEdgeTexture = "desert_rock_edge";
    internal const string PavedTexture = "desert_paved";
    internal const string BeachTexture = "desert_beach";
    internal const string BeachEdgeTexture = "desert_beach_edge";
    internal const string TextureFolder = "res://data/generated_ground";

    /// <summary>TUNE. A sand or scrub quad whose lowest corner stands below this, metres, is beach: pale, bare ground.</summary>
    internal const float BeachTop = 20f;

    /// <summary>TUNE. How far the surf ring reaches seaward of the waterline, metres. Twice C2's beach surf fade (21 m), since a
    /// sloped beach takes none of the swash C2's flat painted beach does.</summary>
    internal const float SurfRingMetres = 40f;

    /// <summary>TUNE. No stone stands below this height, metres, so none stands in the water or at its edge.</summary>
    internal const float DryAbove = 0.5f;

    // A fixed afternoon sun for the baked corner shade, which the original bakes per tile.
    internal static readonly Vector3 SunDir = new Vector3(-0.5f, 0.75f, 0.45f).Normalized();

    // TUNE. Corners between the sea noise's knots, and the noise's stretch about 0.5 before its threshold.
    private const int SeaKnotCorners = 3;
    private const double SeaNoiseGain = 2.0;

    private const string SandBareTexture = "desert_sand_bare";
    private const string ScrubBareTexture = "desert_scrub_bare";

    // World-scale variation, metres per noise cell: brightness, warm-cool hue, and the patches where
    // ground goes bare. Below BareBelow the density noise strips a quad of clutter and plants.
    private const float ToneMetres = 1400f;
    private const float HueMetres = 900f;
    private const float DensityMetres = 500f;
    private const float BareBelow = 0.45f;

    // TUNE. Where the density factor reaches its densest (2); neutral (1) lies halfway from BareBelow.
    private const float DenseAbove = 0.65f;

    // TUNE. The Rich added stamps a hectare at neutral density: C2's sand set on sand, the same bushes on scrub.
    private const float SandStamps = 6f, ScrubStamps = 14f;
    private const string ScrubSet = "desert_scrub";

    // TUNE. Plants lining a plateau channel's bed (ClutterBuilder.Along), a hectare where its weight is a half. They are
    // C2's sand bushes, and its trees nearer the middle only.
    private const float BedBushes = 40f, BedTrees = 60f;
    private const string BedBushSet = "desert_bed", BedTreeSet = "desert_bed_trees";

    // Texels along the density mask's side, 32 m each over the 16 km grid; the noise's finest octave is 125 m.
    private const int MaskSide = 512;
    private const float SwellMetres = 2500f;
    private const float SwellDepth = 25f;
    private const float ToneDepth = 0.22f;
    private const float HueDepth = 0.12f;

    // Below this tile height the world swell fades out, so the sea stays at y = 0. The lowest land a
    // world without sea has is 99 m, so its swell is untouched.
    private const float SwellAboveSea = 60f;

    // TUNE against C2's hills (plan B19). Crests follow the middle contour of a warped two-octave noise of HillMetres a
    // step, up to HillDepth high. The region noise passing HillRegionAbove makes about a third of a map hill country.
    private const float HillMetres = 1100f, HillDepth = 130f, HillWarp = 110f, HillRidgeWidth = 2.6f;
    private const float HillRegionMetres = 3500f, HillRegionAbove = 0.51f, HillRegionSoft = 0.04f;

    // Hills lie at full height on tile ground up to HillBasin, the basin and its relief. Toward the sea they fade out
    // from HillSeaHigh to HillSeaLow, so beaches keep their heights.
    private const float HillBasin = 135f, HillSeaLow = BeachTop, HillSeaHigh = 100f, HillMargin = 30f;

    // A pinned tile holds the hills flat as it holds the swell, but they fade out this far past its box. Inside a
    // one-cell box the fade is 150 m, a slope of 1 under a full hill.
    private const float HillHoldBeyond = 600f;

    // TUNE. Hills thin out where this share of the ground within HillClearMetres stands over the basin, so a butte or a
    // plateau keeps its cliff. Thinning over half the distance keeps the fade near C2's slopes.
    private const float HillClearMetres = 600f, HillClearShare = 0.4f;

    // TUNE. Plateau channels as deep and wide as the basin's arroyos (desert_tiles.py ARROYO_*). Beds run along ChannelKeep of the
    // edges between cells of a jittered lattice ChannelMetres a step, so they branch, join and end. A warp bends them.
    private const float ChannelDepth = 10f, ChannelHalfWidth = 45f, ChannelMeander = 200f, ChannelBend = 1400f;
    private const float ChannelMetres = 1600f, ChannelKeep = 0.6f;

    // TUNE. Plateau top is tile ground from TopLow to TopHigh. Channels run where the ground within ChannelClearMetres is top,
    // fading in from ChannelClearFrom of it. So they keep off cliff rims, sinks and the upper mesas.
    private const float TopLow = 240f, TopHigh = 310f, ChannelClearMetres = 320f, ChannelClearFrom = 0.75f;


    // The tool's rock rule (desert_tiles.py CLIFF_SLOPE): a 64 m quad whose corners spread more than this a metre.
    private const float RockSlope = 0.7f;

    // C2's own surf ring repeats its texture every 12 m along the shore.
    private const float SurfAlongMetres = 12f;

    // The surf ring's parts a quad side, 16 m each, finer than the 64 m quad so the ring follows a cove.
    private const int SurfCuts = 4;

    // How far under the land the ring keeps its parts: two of the ocean mask's 8 m texels.
    private const float SurfUnderLandMetres = 16f;

    // Clutter stamps at integer UV points under a strict edge test. Offset from the vertex grid,
    // or every stamp would fall on an edge.
    private static readonly Vector2 UvOffset = new(0.37f, 0.61f);

    private static readonly (int Dx, int Dz)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    // C2's tree kinds, which its clutter templates stand on the desert's sand and scrub.
    private static readonly string[] BedTreeModels = { "spruce.flt", "palmtree1.flt", "palmtree2.flt", "palmtree3.flt" };

    // C2's ground textures, each answered by the desert's own (data/generated_ground), then the
    // desert's edge overlays, paving and beach, which C2 has no texture for. The bare grounds, the paving
    // and the beach carry names no clutter template or Rich pick keys on, so nothing grows there.
    private static readonly (string Name, string Generated)[] GroundTextures =
    {
        ("terpat04", "desert_sand"), ("terpat01", "desert_scrub"), ("cliff01", "desert_rock"),
        (ScrubEdgeTexture, ScrubEdgeTexture), (RockEdgeTexture, RockEdgeTexture),
        (SandBareTexture, "desert_sand"), (ScrubBareTexture, "desert_scrub"), (PavedTexture, PavedTexture),
        (BeachTexture, BeachTexture), (BeachEdgeTexture, BeachEdgeTexture),
    };

    // The tile file's ground codes. Paved is an airfield's runway, taxiway and apron. Beach is no file code:
    // the grid marks it on sand and scrub below BeachTop.
    internal enum Ground
    {
        Sand,
        Scrub,
        Rock,
        Water,
        Paved,
        Beach,
    }

    /// <summary>The cells of the outer strip the map edge repeats, where no multi-cell tile stands.</summary>
    public static int BorderCells => MapEdgeExtender.DefaultBlockCells(Chapter);

    /// <summary>Reads a <c>desert,&lt;seed&gt;</c> or <c>desert-coast,&lt;seed&gt;</c> stage spec (the
    /// part after <c>generated:</c>). Null when the biome is neither or the seed is not an integer.</summary>
    public static (int Seed, bool Coast)? Parse(string spec)
    {
        var parts = spec.Split(',', 2);
        string biome = parts[0].Trim();
        bool coast = string.Equals(biome, CoastBiome, StringComparison.OrdinalIgnoreCase);
        if (!coast && !string.Equals(biome, Biome, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        if (parts.Length == 1)
        {
            return (1, coast);
        }
        return int.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out int seed) ? (seed, coast) : null;
    }

    /// <summary>Puts the desert's own ground textures into <paramref name="archive"/>. The 1024 px
    /// set goes in while an HD pack is loaded, else the original-resolution one. A ground's
    /// <c>_normal</c> map goes in beside it. Returns how many loaded; a missing file leaves C2's texture.
    /// Then the textures <paramref name="grid"/> borrows from other chapters come in from each chapter's archive, read
    /// through <paramref name="chapters"/> and let go.</summary>
    public static int AddTextures(TextureArchive archive, Grid? grid = null, Func<string, TextureSet>? chapters = null)
    {
        foreach (var borrowed in (grid?.Borrowed ?? Array.Empty<Borrowing>()).GroupBy(b => b.Chapter))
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
        foreach (var (name, generated) in GroundTextures)
        {
            string folder = $"{TextureFolder}/{(hd ? "hd/" : "")}";
            if (ReadPng($"{folder}{generated}.png.bin") is not { } image)
            {
                Log.Warn("world", $"generated world: no readable {folder}{generated}.png.bin, {name} keeps the chapter's texture");
                continue;
            }
            // The edge overlays ship none and keep the plain arm.
            var normal = ReadPng($"{folder}{generated}_normal.png.bin");
            archive.AddGenerated(name, generated, image, normal);
            added++;
            normals += normal != null ? 1 : 0;
        }
        Log.Info("world", $"generated world: {added} of {GroundTextures.Length} ground textures, {normals} with normal maps, from {TextureFolder} ({(hd ? "1024 px, an HD pack is loaded" : "original resolution")})");
        return added;
    }

    /// <summary>Swaps <paramref name="gamez"/>'s ground for the desert <paramref name="tiles"/>
    /// solve into for <paramref name="seed"/> around <paramref name="pins"/>, in place, with a sea
    /// along -z when <paramref name="coast"/>. A tile object or paint naming another chapter reads that chapter's world
    /// through <paramref name="chapters"/>, once, and lets it go. A <paramref name="saved"/> grid is laid as <see cref="Solve"/> rules.
    /// ⚠ Only on a private decode: the chapter's shared one is read-only.</summary>
    public static GameZ? Apply(GameZ? gamez, int seed, SeamTiles? tiles, IReadOnlyList<TileSolver.Pin>? pins = null, bool coast = false,
        Func<string, GameZ?>? chapters = null, SavedGrid? saved = null)
    {
        if (gamez?.FindByName("world1") is not { Kind: "World", HasArea: true } world
            || world.PartitionCellNodes is not { } oldCells)
        {
            Log.Error("world", $"generated world: {Chapter} has no world1 partition grid to replace, building it unchanged");
            return gamez;
        }
        if (!Fits(tiles))
        {
            Log.Error("world", $"generated world: no tile set of {ChunkMetres:0} m cells in {MeshMetres:0} m quads, building {Chapter} unchanged");
            return gamez;
        }

        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int sand = MostUsedMaterial(gamez, "terpat04"), scrub = MostUsedMaterial(gamez, "terpat01"), rock = MostUsedMaterial(gamez, "cliff01");
        if (sand < 0 || scrub < 0 || rock < 0)
        {
            Log.Error("world", $"generated world: {Chapter} lacks a ground material (terpat04={sand} terpat01={scrub} cliff01={rock}), building it unchanged");
            return gamez;
        }
        // The chapter's sea: the texture the Enhanced ocean takes for the sea-level sheet it replaces.
        int water = MostUsedMaterial(gamez, SceneBuilder.IsOceanBaseTexture);
        if (water < 0 && coast)
        {
            Log.Error("world", $"generated world: {Chapter} has no sea material, the sea draws as sand");
        }
        var (waterMetres, waterTint) = WaterLook(gamez, water);
        var terrain = Solve(tiles, seed, pins, coast, saved)!;
        var donors = new Donors(gamez, chapters);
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
        // The chapter's surf ring along the shore, at the tint its own ring draws; none where it has none.
        int surf = MostUsedMaterial(gamez, SceneBuilder.IsSurfTexture);
        var palette = new Palette(sand, scrub, rock, AddMaterial(gamez, ScrubEdgeTexture, scrub), AddMaterial(gamez, RockEdgeTexture, rock),
            AddMaterial(gamez, SandBareTexture, sand), AddMaterial(gamez, ScrubBareTexture, scrub), AddMaterial(gamez, PavedTexture, sand),
            water < 0 ? sand : water, waterMetres, waterTint, paints)
        {
            Beach = AddMaterial(gamez, BeachTexture, sand),
            BeachEdge = AddMaterial(gamez, BeachEdgeTexture, sand),
            Surf = surf,
            SurfTint = WaterLook(gamez, surf).Tint,
        };

        float half = ChunksPerSide * ChunkMetres * 0.5f;
        int repeat = MapEdgeExtender.DefaultBlockCells(Chapter);
        terrain.StoneMeshes = GeneratedStones.AddMeshes(gamez, rock);
        gamez.Generated = terrain;
        long generated = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var area in terrain.Pinned)
        {
            Log.Info("world", $"generated world: a pinned tile covers x {area.Position.X:0}..{area.End.X:0} z {area.Position.Y:0}..{area.End.Y:0}");
        }

        float left = Centre.X - half;
        float highZ = Centre.Y + half;
        int shipped = gamez.Nodes.Count;
        var cells = new List<List<int>>(ChunksPerSide * ChunksPerSide);
        for (int row = 0; row < ChunksPerSide; row++)
        {
            for (int col = 0; col < ChunksPerSide; col++)
            {
                var mesh = BuildChunk(terrain, col, row, palette);
                gamez.Meshes.Add(mesh);
                var node = new GameZNode
                {
                    Kind = "Object3d",
                    Name = $"gen_{col:00}_{row:00}",
                    MeshIndex = gamez.Meshes.Count - 1,
                    Index = gamez.Nodes.Count,
                };
                gamez.Nodes.Add(node);
                cells.Add(new List<int> { node.Index });
            }
        }
        int objects = AddObjects(gamez, terrain, cells, left, highZ, donors);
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
        world.AreaRight = Centre.X + half;
        world.AreaTop = Centre.Y - half;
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
        if (coast)
        {
            Log.Info("world", $"generated world: sea along -z, {terrain.WaterQuads} water quads in {(water >= 0 ? gamez.Materials[water].TextureName : "sand")} material {water} at {waterMetres:0.#} m a repeat, tint {waterTint.R:0.00},{waterTint.G:0.00},{waterTint.B:0.00}; {terrain.BeachQuads} beach quads; surf ring {(surf >= 0 ? $"in {gamez.Materials[surf].TextureName} material {surf}, {SurfRingMetres:0} m" : "none, the chapter draws none")}");
        }
        Log.Info("world", $"generated world: {(coast ? CoastBiome : Biome)} seed={seed} over {Chapter}, {ChunksPerSide}x{ChunksPerSide} tiles of {ChunkMetres:0} m at {MeshMetres:0} m from {tiles.Tiles.Count} kinds, edge repeat {repeat}, markers kept={kept} partition entries dropped={dropped} objects={objects} of {terrain.Objects.Count}, solve ms={heightsMs:0} meshes ms={meshesMs:0}");
        return gamez;
    }

    /// <summary>The ground <see cref="Apply"/> lays for <paramref name="seed"/> and
    /// <paramref name="pins"/>, as heights and grounds with no mesh, so a career sortie picks its
    /// sites before the build. The solve is deterministic, so both reads see one world.
    /// A <paramref name="saved"/> grid is laid as it names its tiles, solving nothing (decision 21). One naming a tile the set
    /// no longer has is solved again from the seed. Null when <paramref name="tiles"/> does not fit the grid.</summary>
    public static Grid? Solve(SeamTiles? tiles, int seed, IReadOnlyList<TileSolver.Pin>? pins = null, bool coast = false, SavedGrid? saved = null)
    {
        if (!Fits(tiles))
        {
            return null;
        }
        var kept = saved?.In(tiles, ChunksPerSide);
        if (saved != null && kept == null)
        {
            Log.Warn("world", $"generated world: the saved grid names a tile or cell this set no longer has, solving seed {seed} again");
        }
        return new Grid(tiles, kept ?? TileSolver.Solve(tiles, ChunksPerSide, seed, BorderCells, pins, SeaAllowed(tiles, seed, coast)), seed, BorderCells);
    }

    /// <summary>The chapter's vegetation <paramref name="entry"/> for the desert: its sand set at <see cref="SandStamps"/>
    /// a hectare, and the same bushes picked onto scrub at <see cref="ScrubStamps"/>. The entry is returned as it is
    /// when its sand has no pick.</summary>
    public static VegetationEntry Vegetation(VegetationEntry entry)
    {
        if (entry.SetFor("terpat04.tif") is not { } sand)
            return entry;
        var sets = entry.Sets.Where(s => s != sand).Append(sand with { Density = SandStamps })
            .Append(sand with { Name = ScrubSet, Density = ScrubStamps }).ToList();
        return new VegetationEntry
        {
            Seed = entry.Seed,
            Mask = entry.Mask,
            Kinds = entry.Kinds,
            Sets = sets,
            Cover = entry.Cover,
            Brush = entry.Brush,
            Picks = entry.Picks.Append(new TexturePick("terpat01.tif", ScrubSet)).ToList(),
        };
    }

    /// <summary>The plants lining <paramref name="grid"/>'s plateau channels (<see cref="ClutterBuilder.Along"/>): C2's sand
    /// bushes thickening toward a bed's middle, and the trees <paramref name="entry"/> lists in the middle alone. Empty
    /// when the entry's sand has no set.</summary>
    public static IReadOnlyList<(VegetationSet Set, Func<float, float, float> Weight)> BedPlants(Grid grid, VegetationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(entry);
        var plants = new List<(VegetationSet, Func<float, float, float>)>();
        if (entry.SetFor("terpat04.tif") is not { } sand)
            return plants;
        plants.Add((sand with { Name = BedBushSet, Density = BedBushes }, grid.Bed));
        var trees = BedTreeModels.Where(m => entry.Find(m) != null).ToList();
        if (trees.Count > 0)
            plants.Add((new VegetationSet(BedTreeSet, trees, BedTrees), (x, z) => Mathf.SmoothStep(0.5f, 1f, grid.Bed(x, z))));
        return plants;
    }

    /// <summary>The density noise as a vegetation mask over <paramref name="grid"/>'s area, each byte
    /// <see cref="DensityFactor"/> times neutral. The Rich stamps thin toward the bare patches and double in the densest.</summary>
    public static VegetationMask DensityMask(Grid grid)
    {
        float x0 = Centre.X - grid.HalfExtent, z0 = Centre.Y - grid.HalfExtent, texel = 2f * grid.HalfExtent / MaskSide;
        var bytes = new byte[MaskSide * MaskSide];
        for (int j = 0; j < MaskSide; j++)
        {
            for (int i = 0; i < MaskSide; i++)
                bytes[(j * MaskSide) + i] = (byte)Math.Min(255, (int)MathF.Round(grid.Density(x0 + ((i + 0.5f) * texel), z0 + ((j + 0.5f) * texel)) * VegetationMask.NeutralByte));
        }

        return VegetationMask.FromBytes(bytes, x0, z0, x0 + (2f * grid.HalfExtent), z0 + (2f * grid.HalfExtent));
    }

    /// <summary>Which placements each cell takes, by their sea corners. Without <paramref name="coast"/> no corner
    /// is sea, so a world keeps the grid it had before the set held coasts. With it the -z border strip is open
    /// sea, which the map edge repeats, and each lattice column's sea reaches <see cref="SeaDepths"/> corners on.
    /// The sea corners are laid here, not drawn by the solve, so every sea joins the open sea.</summary>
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
        if (coast && !corners.Contains(15))
        {
            Log.Error("world", $"generated world: the tile set has no {OpenSea} tile, building without sea");
            coast = false;
        }
        var sea = coast ? SeaCorners(seed) : null;
        bool Sea(int i, int row) => sea != null && sea[i, row];
        var want = new int[n * n];
        for (int c = 0; c < want.Length; c++)
        {
            int col = c % n, row = c / n;
            want[c] = (Sea(col + 1, row) ? 1 : 0) | (Sea(col + 1, row + 1) ? 2 : 0) | (Sea(col, row + 1) ? 4 : 0) | (Sea(col, row) ? 8 : 0);
        }
        return (cell, p) => corners[(p.Tile * 4) + p.Rotation] == want[cell];
    }

    /// <summary>The lattice corners [x, z] a coastal world's sea covers: the open-sea strip, and coast cell corners where
    /// smooth noise passes a threshold rising inland. So bays reach in and headlands out. <see cref="TidySea"/> settles them.</summary>
    internal static bool[,] SeaCorners(int seed)
    {
        const int n = ChunksPerSide;
        int border = BorderCells, inland = border + CoastCells;
        var rng = new Random(unchecked((seed * 7919) + 17));
        var knots = new double[(n / SeaKnotCorners) + 2, (CoastCells / SeaKnotCorners) + 2];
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
                double f = r > border && r < inland ? 0.5 + (SeaNoiseGain * (Knotted(knots, i / (double)SeaKnotCorners, (r - border) / (double)SeaKnotCorners) - 0.5)) : 0.0;
                sea[i, r] = r <= border || f > (r - border) / (double)CoastCells;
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

    /// <summary>The density noise's factor on the vegetation and open-ground stones. It is 0 at and below
    /// <see cref="BareBelow"/>, where quads go bare, 1 (neutral) halfway to <see cref="DenseAbove"/>, and 2 beyond.</summary>
    internal static float DensityFactor(float noise) => 2f * Math.Clamp((noise - BareBelow) / (DenseAbove - BareBelow), 0f, 1f);

    /// <summary>An offset from the grid's middle along one axis, folded for world-scale noise. In the
    /// outer <paramref name="block"/> metres it mirrors about the block's middle, so both sides of the
    /// block read alike and the continuation's repeats of it meet.</summary>
    internal static float FoldBorder(float offset, float half, float block)
    {
        float middle = half - (block * 0.5f);
        float a = MathF.Abs(offset);
        return a <= half - block ? offset : MathF.CopySign(middle - MathF.Abs(a - middle), offset);
    }

    /// <summary>The world-scale tone at a point: the factor a vertex colour darkens by, and its warm hue shift. The hue
    /// keeps red, takes 0.4 of itself off green and all of itself off blue. The chunks and the map both read it.</summary>
    internal static (float Tone, float Hue) ToneAt(Grid t, float x, float z) =>
        (1f - (ToneDepth * Math.Clamp((0.62f - t.Noise(x, z, ToneMetres, 0)) / 0.24f, 0f, 1f)),
            HueDepth * Math.Clamp((t.Noise(x, z, HueMetres, 1) - 0.45f) / 0.15f, 0f, 1f));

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

    private static Image? ReadPng(string path)
    {
        var image = new Image();
        return FileAccess.FileExists(path) && image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(path)) == Error.Ok ? image : null;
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
        tiles != null && tiles.CellMetres == ChunkMetres && tiles.Quads * MeshMetres == ChunkMetres && (tiles.Samples - 1) % tiles.Quads == 0;

    private static GameZMesh BuildChunk(Grid t, int col, int row, Palette palette)
    {
        int quads = (int)(ChunkMetres / MeshMetres);
        int stride = (int)(MeshMetres / t.Spacing);
        int side = quads + 1;
        // Grid index of the chunk's low-x, low-z corner. Row 0 is the high z edge.
        int i0 = col * quads * stride;
        int j0 = (ChunksPerSide - 1 - row) * quads * stride;
        float half = t.HalfExtent;

        var mesh = new GameZMesh();
        // Each lattice vertex's twin at y = 0, made when a sea quad first needs it.
        var sea = new Dictionary<int, int>();
        for (int b = 0; b < side; b++)
        {
            for (int a = 0; a < side; a++)
            {
                int i = i0 + (a * stride);
                int j = j0 + (b * stride);
                mesh.Vertices.Add(new Vector3(Centre.X + (i * t.Spacing) - half, t.At(i, j), Centre.Y + (j * t.Spacing) - half));
                float dx = (t.At(i + stride, j) - t.At(i - stride, j)) / (2f * MeshMetres);
                float dz = (t.At(i, j + stride) - t.At(i, j - stride)) / (2f * MeshMetres);
                mesh.Normals.Add(new Vector3(-dx, 1f, -dz).Normalized());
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
                bool bare = t.Noise(middle.X, middle.Z, DensityMetres, 2) < BareBelow;
                int material = ground switch
                {
                    Ground.Rock => palette.Rock,
                    Ground.Paved => palette.Paved,
                    Ground.Beach => palette.Beach,
                    Ground.Scrub => bare ? palette.ScrubBare : palette.Scrub,
                    _ => bare ? palette.SandBare : palette.Sand,
                };
                bool rock = ground == Ground.Rock;
                if (ground == Ground.Water)
                {
                    mesh.Polygons.Add(WaterQuad(mesh, corners, palette, sea));
                    AddSurf(mesh, corners, t, palette);
                    continue;
                }
                // A paint whose texture this world lacks leaves the paving's own, world-mapped.
                var paints = ground == Ground.Paved ? t.PaintsAt(middle.X, middle.Z).FindAll(p => palette.Paints.ContainsKey(p.Paint.Texture)) : null;
                var (under, painted) = paints?.Find(p => !p.Paint.Overlay) ?? default;
                material = under != null ? palette.Paints[under.Texture] : material;
                // Rock is mapped top-down like the ground, never per face: a per-quad axis breaks the
                // texture at every edge and the face reads as shards. Steep faces stretch instead.
                float repeat = rock ? CliffMetresPerRepeat : MetresPerRepeat;
                // Ground mirrors per column and row of repeats (MirrorsRepeat), about the repeat's low edge.
                int cellQuads = (int)(MetresPerRepeat / MeshMetres);
                int cellX = qx / cellQuads, cellZ = qz / cellQuads;
                bool flipU = !rock && MirrorsRepeat(t.Seed, cellX, 0), flipV = !rock && MirrorsRepeat(t.Seed, cellZ, 1);
                float edgeU = ((Centre.X - half + (cellX * MetresPerRepeat)) / MetresPerRepeat) + UvOffset.X;
                float edgeV = ((Centre.Y - half + (cellZ * MetresPerRepeat)) / MetresPerRepeat) + UvOffset.Y;
                var origin = mesh.Vertices[corners[0]];
                bool shore = corners.Any(c => mesh.Vertices[c].Y < 0f);
                foreach (var piece in shore ? AboveSea(mesh, corners) : new[] { corners })
                {
                    var poly = new GameZPolygon
                    {
                        MaterialIndex = material,
                        UvCoords = new List<Vector2>(piece.Length),
                        VertexColors = new List<Color>(piece.Length),
                        NormalIndices = new List<int>(piece),
                    };
                    foreach (int c in piece)
                    {
                        var v = mesh.Vertices[c];
                        poly.VertexIndices.Add(c);
                        float su = (v.X / repeat) + UvOffset.X, sv = (v.Z / repeat) + UvOffset.Y;
                        poly.UvCoords.Add(painted?.Invoke(v.X, v.Z) ?? new Vector2(flipU ? (2f * edgeU) - su : su, flipV ? (2f * edgeV) - sv : sv));
                        float shade = Math.Clamp(mesh.Normals[c].Dot(SunDir) / SunDir.Y, 0f, 1f);
                        float g = ShadeFloor + ((1f - ShadeFloor) * shade);
                        // Vertex colours top out at 1, so the tone only darkens. The hue only warms, since
                        // a cooler shift reads as a blue cast.
                        var (tone, hue) = ToneAt(t, v.X, v.Z);
                        g *= tone;
                        poly.VertexColors.Add(new Color(g, g * (1f - (0.4f * hue)), g * (1f - hue)));
                    }
                    AddEdges(poly, mesh, origin, t, qx, qz, ground, palette);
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
                // A shore quad dips under the sea, which covers it, so the water's edge follows the slope.
                if (shore)
                {
                    mesh.Polygons.Add(WaterQuad(mesh, corners, palette, sea));
                    AddSurf(mesh, corners, t, palette);
                }
            }
        }

        return mesh;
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

    // The surf ring over a sea quad within SurfRingMetres of the waterline, at sea level as C2 lays its srf ring.
    // U runs from 0 at the waterline to 1 at the ring's seaward edge. Each of SurfCuts x SurfCuts parts reads it off
    // its own corners. Under the land U falls below 0, so the coverage stays full against it. The Enhanced
    // ocean breaks its surf over that coverage.
    private static void AddSurf(GameZMesh mesh, int[] corners, Grid t, Palette palette)
    {
        if (palette.Surf < 0)
        {
            return;
        }
        // Read per 64 m corner, the ring ran straight across a cove's mouth: the distance there peaks inside the quad.
        var low = mesh.Vertices[corners[0]];
        float fine = MeshMetres / SurfCuts;
        var d = new float[SurfCuts + 1, SurfCuts + 1];
        foreach (var (a, b) in new[] { (0, 0), (SurfCuts, 0), (0, SurfCuts), (SurfCuts, SurfCuts) })
        {
            d[a, b] = t.ShoreDistance(low.X + (a * fine), low.Z + (b * fine));
        }
        // Every point of the quad lies within half its diagonal of a corner, so none comes near the waterline.
        if (Math.Min(Math.Min(d[0, 0], d[SurfCuts, 0]), Math.Min(d[0, SurfCuts], d[SurfCuts, SurfCuts])) > SurfRingMetres + (MeshMetres * 0.7072f))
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
                var kept = Keep(ring, c => SurfRingMetres - c.D);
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
                    poly.UvCoords.Add(new Vector2(c.D / SurfRingMetres, (c.P.X + c.P.Z) / SurfAlongMetres));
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
    private static GameZPolygon WaterQuad(GameZMesh mesh, int[] corners, Palette palette, Dictionary<int, int> sea)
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
            poly.VertexColors.Add(palette.WaterTint);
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
            int edge = next == Ground.Rock && ground != Ground.Rock ? palette.RockEdge
                : next == Ground.Scrub && ground == Ground.Sand ? palette.ScrubEdge
                : next == Ground.Beach && ground is Ground.Sand or Ground.Scrub ? palette.BeachEdge
                : -1;
            if (edge < 0)
            {
                continue;
            }
            var uv = new List<Vector2>(poly.VertexIndices.Count);
            foreach (int c in poly.VertexIndices)
            {
                var v = mesh.Vertices[c];
                float fx = (v.X - origin.X) / MeshMetres, fz = (v.Z - origin.Z) / MeshMetres;
                float toward = dx > 0 ? fx : dx < 0 ? 1f - fx : dz > 0 ? fz : 1f - fz;
                uv.Add(new Vector2((dx != 0 ? v.Z : v.X) / MetresPerRepeat, toward));
            }
            (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = edge, UvCoords = uv });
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
    // drops the source's own transform, so a node authored in world coordinates stands where the tile says.
    private static int AddObjects(GameZ gamez, Grid grid, List<List<int>> cells, float left, float highZ, Donors donors)
    {
        var skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int placed = 0;
        foreach (var o in grid.Objects)
        {
            // FindByName meets the chapter's own node first, since every copy is appended after it.
            var from = donors.Of(o.Chapter);
            if (o.Kind != SeamTiles.TileObject.NodeKind || from?.FindByName(o.Name) is not { } source || Bounds(from, source) is not { } box)
            {
                if (skipped.Add($"{o.Chapter} {o.Kind} {o.Name}"))
                {
                    Log.Warn("world", $"generated world: no {o.Chapter ?? Chapter} {o.Kind} '{o.Name}' with geometry, so its tile objects are not placed");
                }
                continue;
            }

            int copy = donors.Copy(o.Chapter, source);
            gamez.Nodes[copy].Local = Stand(box, o, grid.HeightAt);
            int col = Math.Clamp((int)MathF.Floor((o.Position.X - left) / ChunkMetres), 0, ChunksPerSide - 1);
            int row = Math.Clamp((int)MathF.Floor((highZ - o.Position.Z) / ChunkMetres), 0, ChunksPerSide - 1);
            cells[(row * ChunksPerSide) + col].Add(copy);
            placed++;
            var foot = gamez.Nodes[copy].Local!.Value * box.Position;
            Log.Info("world", $"generated world: tile object {o.Chapter ?? Chapter} '{o.Name}' at ({o.Position.X:0},{foot.Y:0.0},{o.Position.Z:0}) heading {o.Heading:0}, {box.Size.X:0} x {box.Size.Z:0} x {box.Size.Y:0} m");
        }

        gamez.TablesGrew();
        donors.Report();
        return placed;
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

    // A material for one of the desert's own edge textures, on the surface type of `like`.
    private static int AddMaterial(GameZ gamez, string texture, int like)
    {
        gamez.Materials.Add(new GameZMaterial { TextureName = texture + ".tif", SoilId = gamez.Materials[like].SoilId });
        return gamez.Materials.Count - 1;
    }

    /// <summary>A texture the world borrows from another chapter's archive, by its lower-case base name. A paint's
    /// <see cref="TakesOver"/> its name from the build's own archive; an object copy's fills only a name it lacks.</summary>
    public readonly record struct Borrowing(string Chapter, string Texture, bool TakesOver);

    /// <summary>A tile object where the solve laid it: <see cref="SeamTiles.TileObject"/>'s kind, name, heading
    /// and radius, at <see cref="Position"/> on the ground under its middle.</summary>
    public readonly record struct PlacedObject(string Kind, string Name, Vector3 Position, float Heading, float Radius, string? Chapter = null);

    // The materials the desert paints with: C2's three ground materials, whose textures AddTextures
    // replaces, and the desert's own overlays, bare grounds and paving. Water is C2's sea as drawn.
    // Paints holds a material per paint texture the world can draw.
    private readonly record struct Palette(int Sand, int Scrub, int Rock, int ScrubEdge, int RockEdge, int SandBare, int ScrubBare,
        int Paved, int Water, float WaterMetres, Color WaterTint, IReadOnlyDictionary<string, int> Paints)
    {
        public int Beach { get; init; }

        public int BeachEdge { get; init; }

        /// <summary>The chapter's surf ring material, -1 where it has none.</summary>
        public int Surf { get; init; }

        public Color SurfTint { get; init; }
    }

    // A polygon corner being cut: its position, normal and shore distance (the surf ring's U).
    private readonly record struct Corner(Vector3 P, Vector3 N, float D);

    /// <summary>The solved tiles laid into one world grid of heights and quad grounds, index 0 at
    /// the low x, low z corner. Neighbouring tiles write the same heights along a shared edge.</summary>
    public sealed class Grid
    {
        private readonly float[] _h;
        private readonly float[] _wash;
        private readonly byte[] _ground;
        private readonly int _quads;
        private readonly int _fold;
        private readonly SeamTiles _tiles;
        private List<(Vector2 A, Vector2 B)>?[]? _waterline;

        // A summed-area table of the channel samples above 0, (Samples + 1) a side, made on the first BedReaches.
        private int[]? _bedSum;

        internal Grid(SeamTiles tiles, TileSolver.Solution solved, int seed, int repeat)
        {
            _tiles = tiles;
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
            var pinned = new List<Rect2>();
            foreach (var pin in solved.Pins)
            {
                var (w, d) = tiles.SizeOf(pin.Tile, pin.Rotation);
                pinned.Add(new Rect2(Centre.X - HalfExtent + (pin.Col * tiles.CellMetres), Centre.Y - HalfExtent + (pin.Row * tiles.CellMetres),
                    w * tiles.CellMetres, d * tiles.CellMetres));
            }
            Pinned = pinned;

            // A world-scale swell and hill country over the tiles, functions of position and the tile height, so every
            // seam still meets. The swell is too gentle to change any quad's ground. Both fade out toward sea level.
            var held = pinned.ConvertAll(a => Swell(a.GetCenter().X, a.GetCenter().Y)).ToArray();
            // Hills thin out where the ground within HillClearMetres stands over the basin (ramped over 40 m), so buttes and
            // cliffs keep their feet.
            var rise = BoxShare(h => Math.Clamp((h - HillBasin) / 40f, 0f, 1f), HillClearMetres);
            int Folded(int i) => (int)MathF.Round((FoldBorder((i * Spacing) - HalfExtent, HalfExtent, BorderMetres) + HalfExtent) / Spacing);
            _wash = Channels();
            // Each sample reads its own tile height and pure noise alone, so the rows run in parallel.
            var rowHighest = new float[Samples];
            System.Threading.Tasks.Parallel.For(0, Samples, j =>
            {
                float highest = float.MinValue;
                for (int i = 0; i < Samples; i++)
                {
                    float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing);
                    float tile = _h[(j * Samples) + i];
                    float hill = Hill(x, z) * (1f - Mathf.SmoothStep(0f, HillClearShare, rise[(Folded(j) * Samples) + Folded(i)]));
                    for (int k = 0; k < held.Length && hill > 0f; k++)
                    {
                        hill *= 1f - Hold(k, x, z, HillHoldBeyond);
                    }
                    _h[(j * Samples) + i] += (PinnedSwell(x, z, held) * Mathf.SmoothStep(0f, SwellAboveSea, tile)) + (hill * HillWeight(tile, hill)) - (ChannelDepth * _wash[(j * Samples) + i]);
                    highest = Math.Max(highest, _h[(j * Samples) + i]);
                }
                rowHighest[j] = highest;
            });
            foreach (float highest in rowHighest)
            {
                Highest = Math.Max(Highest, highest);
            }

            // Sand and scrub reaching down toward the sea are beach, read off the drawn heights. A world without sea
            // has no land this low (99 m at least), so it has none. Sand and scrub in hill country past the tool's rock
            // rule are rock, as the tool would have drawn them; elsewhere the tile's ground stands.
            int stride = (int)(MeshMetres / Spacing);
            for (int qz = 0; qz < _quads; qz++)
            {
                for (int qx = 0; qx < _quads; qx++)
                {
                    ref byte g = ref _ground[(qz * _quads) + qx];
                    float h00 = At(qx * stride, qz * stride), h10 = At((qx + 1) * stride, qz * stride);
                    float h01 = At(qx * stride, (qz + 1) * stride), h11 = At((qx + 1) * stride, (qz + 1) * stride);
                    float low = Math.Min(Math.Min(h00, h10), Math.Min(h01, h11)), high = Math.Max(Math.Max(h00, h10), Math.Max(h01, h11));
                    float mx = Centre.X - HalfExtent + ((qx + 0.5f) * MeshMetres), mz = Centre.Y - HalfExtent + ((qz + 0.5f) * MeshMetres);
                    if (g is (byte)Ground.Sand or (byte)Ground.Scrub && high - low > RockSlope * MeshMetres && Hill(mx, mz) > 0f)
                    {
                        g = (byte)Ground.Rock;
                        SteepQuads++;
                    }
                    else if (g is (byte)Ground.Sand or (byte)Ground.Scrub && low < BeachTop)
                    {
                        g = (byte)Ground.Beach;
                        BeachQuads++;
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
            Objects = objects;
            Paths = paths;
        }

        /// <summary>The placed tiles' AI path pieces as world (x, z) polylines, port to hub. Meeting tiles' ports coincide.</summary>
        public IReadOnlyList<Vector2[]> Paths { get; }

        /// <summary>The objects the placed tiles stand on the ground, at their world positions and headings.</summary>
        public IReadOnlyList<PlacedObject> Objects { get; }

        public int Seed { get; }

        /// <summary>The solved tile and turn of each cell, row by row from the low x, low z corner.</summary>
        public IReadOnlyList<TileSolver.Placement> Placements { get; }

        /// <summary>The solve laid, with its pins where the solve finally put them.</summary>
        public TileSolver.Solution Solved { get; }

        /// <summary>The grid as a save keeps it, its tiles by name (decision 21).</summary>
        public SavedGrid Saved => SavedGrid.Of(_tiles, Solved);

        public float Spacing { get; }

        public int Samples { get; }

        public float HalfExtent { get; }

        /// <summary>The highest ground anywhere on the grid, metres.</summary>
        public float Highest { get; } = float.MinValue;

        /// <summary>The width of the outer strip the map edge repeats, metres.</summary>
        public float BorderMetres => _fold * Spacing;

        /// <summary>The world area (x, z) each pinned tile's box covers, where the solve laid it.</summary>
        public IReadOnlyList<Rect2> Pinned { get; }

        /// <summary>The quads along one side of the grid.</summary>
        public int Quads => _quads;

        /// <summary>The stone shapes <see cref="Apply"/> added to the gamez, empty on a grid laid with no mesh.</summary>
        public IReadOnlyList<int> StoneMeshes { get; internal set; } = Array.Empty<int>();

        /// <summary>The other chapters' textures the world's copies and paints draw with, which <see cref="AddTextures"/>
        /// borrows from each chapter's archive. Empty on a grid laid with no mesh.</summary>
        public IReadOnlyCollection<Borrowing> Borrowed { get; internal set; } = Array.Empty<Borrowing>();

        /// <summary>The mesh quads of sea on the grid.</summary>
        public int WaterQuads { get; }

        /// <summary>The mesh quads of beach on the grid (<see cref="BeachTop"/>).</summary>
        public int BeachQuads { get; }

        /// <summary>The tiles' sand and scrub quads the hills tip past <see cref="RockSlope"/>, drawn as rock.</summary>
        public int SteepQuads { get; }


        /// <summary>The ground height under a world point on the chunk mesh's triangles, not the finer samples the mesh
        /// skips. Each <see cref="MeshMetres"/> quad splits from its low corner to its high one.</summary>
        public float HeightAt(float x, float z)
        {
            int stride = (int)(MeshMetres / Spacing);
            float u = (x - Centre.X + HalfExtent) / MeshMetres, v = (z - Centre.Y + HalfExtent) / MeshMetres;
            int a = (int)MathF.Floor(u), b = (int)MathF.Floor(v);
            float fu = u - a, fv = v - b;
            float h00 = At(a * stride, b * stride), h11 = At((a + 1) * stride, (b + 1) * stride);
            return fv >= fu
                ? h00 + (fu * (h11 - At(a * stride, (b + 1) * stride))) + (fv * (At(a * stride, (b + 1) * stride) - h00))
                : h00 + (fu * (At((a + 1) * stride, b * stride) - h00)) + (fv * (h11 - At((a + 1) * stride, b * stride)));
        }

        /// <summary>Whether the mesh quad under a world point is rock ground.</summary>
        public bool RockAt(float x, float z) => GroundUnder(x, z) == Ground.Rock;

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

        // Past the grid's edge stand the continuation's copies of the border tiles. A normal on the
        // edge reads its neighbour there, and further out the grid clamps.
        internal float At(int i, int j)
        {
            i = Math.Clamp(i < 0 ? i + _fold : i >= Samples ? i - _fold : i, 0, Samples - 1);
            j = Math.Clamp(j < 0 ? j + _fold : j >= Samples ? j - _fold : j, 0, Samples - 1);
            return _h[(j * Samples) + i];
        }

        internal Ground GroundAt(int qx, int qz) => (Ground)_ground[(Math.Clamp(qz, 0, _quads - 1) * _quads) + Math.Clamp(qx, 0, _quads - 1)];

        /// <summary>The density noise's factor at a world point (<see cref="DensityFactor"/>).</summary>
        internal float Density(float x, float z) => DensityFactor(Noise(x, z, DensityMetres, 2));

        /// <summary>Smooth world-scale noise, about 0.5 give or take 0.15, one lattice point per
        /// <paramref name="metres"/>. Inside the border block the position mirrors about the
        /// block's middle, so the block's two sides read alike and its repeats meet.</summary>
        internal float Noise(float x, float z, float metres, int channel) =>
            Fbm(FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing), metres, channel);

        /// <summary>The hill country's height over the tile ground at a world point, before the pinned hold and
        /// <see cref="HillWeight"/>. 0 outside the hill regions.</summary>
        internal float Hill(float x, float z)
        {
            // Warped after the fold, so the border block's two sides still read alike.
            float fx = FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), fz = FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing);
            float region = Mathf.SmoothStep(HillRegionAbove - HillRegionSoft, HillRegionAbove + HillRegionSoft, Fbm(fx, fz, HillRegionMetres, 7));
            if (region <= 0f)
            {
                return 0f;
            }
            float wx = fx + (HillWarp * (Fbm(fx, fz, HillMetres, 8) - 0.5f) / 0.15f);
            float wz = fz + (HillWarp * (Fbm(fx, fz, HillMetres, 9) - 0.5f) / 0.15f);
            // A third octave and a wider warp both put C2's steep tail (slope p90 0.31) past 0.45.
            float d = (Fbm(wx, wz, HillMetres, 10, octaves: 2) - 0.5f) / 0.15f;
            // A round crest where the noise crosses its middle, a cosine down to flat valley floors past the ridge's width.
            float t = Math.Min(MathF.Sqrt((d * d) + 0.02f) / HillRidgeWidth, 1f);
            return HillDepth * region * (0.5f + (0.5f * MathF.Cos(MathF.PI * t)));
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
        /// bed and falls to 0 <see cref="ChannelHalfWidth"/> off it, as an arroyo's does. Laid everywhere, as the hills are.</summary>
        internal float Channel(float x, float z)
        {
            // Warped after the fold, so the border block's two sides still read alike.
            float fx = FoldBorder(x - Centre.X, HalfExtent, _fold * Spacing), fz = FoldBorder(z - Centre.Y, HalfExtent, _fold * Spacing);
            Vector2 Warp(float wx, float wz) => new Vector2(
                wx + (ChannelMeander * (Fbm(wx, wz, ChannelBend, 11) - 0.5f) / 0.15f),
                wz + (ChannelMeander * (Fbm(wx, wz, ChannelBend, 12) - 0.5f) / 0.15f)) / ChannelMetres;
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
                if (k == near || Hash((2 * cx) + (near % 3) + (k % 3), (2 * cz) + (near / 3) + (k / 3), 200 + (flip * ((di * 5) + dj))) >= ChannelKeep)
                {
                    continue;
                }
                var across = sites[k] - sites[near];
                float d = ((p - sites[k]).LengthSquared() - (p - sites[near]).LengthSquared()) / (2f * across.Length());
                (edge, normal) = d < edge ? (d, across.Normalized()) : (edge, normal);
            }

            // Most ground lies far from any bed, which the warp's stretch cannot bring within reach, so it skips reading the stretch.
            if (edge * ChannelMetres > 4f * ChannelHalfWidth)
            {
                return 0f;
            }

            // Metres along the ground: the warped distance over the warp's stretch across the edge, so the warp keeps the width.
            var (alongX, alongZ) = (Warp(fx + 8f, fz) - p, Warp(fx, fz + 8f) - p);
            float stretch = new Vector2(normal.Dot(alongX), normal.Dot(alongZ)).Length() * ChannelMetres / 8f;
            return 1f - Mathf.SmoothStep(0f, ChannelHalfWidth, edge * ChannelMetres / Math.Max(stretch, 1e-6f));
        }

        /// <summary>The share of <paramref name="hill"/> laid on tile ground at <paramref name="tile"/> metres: none at
        /// the sea, all of it on the basin. Above the basin a hill banks against a rise and buries its foot. The share
        /// falls by one over the hill's own height and a margin, so the drawn ground still climbs with the tile. A mesa
        /// top keeps its shape unless the hill outgrows the rise.</summary>
        private static float HillWeight(float tile, float hill) =>
            Mathf.SmoothStep(HillSeaLow, HillSeaHigh, tile) * Math.Clamp(1f - ((tile - HillBasin) / (hill + HillMargin)), 0f, 1f);

        private static float Smooth(float t) => t * t * (3f - (2f * t));

        private float Fbm(float x, float z, float metres, int channel, int octaves = 3)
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

        // 0..1 from a lattice point, the seed and the layer: integer mixing, the same on every machine.
        private float Hash(int x, int z, int layer)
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

        private float Swell(float x, float z) => SwellDepth * Math.Clamp((Noise(x, z, SwellMetres, 3) - 0.5f) / 0.15f, -1.5f, 1.5f);

        // The swell, held at each pinned tile's centre value (held) within 0.7 of its half-size on both axes.
        // So a pad, and a runway along a long box, stay level. It fades back by the box's edges.
        private float PinnedSwell(float x, float z, float[] held)
        {
            float swell = Swell(x, z);
            for (int k = 0; k < held.Length; k++)
            {
                swell = Mathf.Lerp(swell, held[k], Hold(k, x, z));
            }
            return swell;
        }

        // Each sample's channel weight on plateau tops (TopLow to TopHigh) clear of other ground within ChannelClearMetres, held
        // off pinned tiles as the hills are. Read at the mesh's vertices first, then between them only beside a bed.
        private float[] Channels()
        {
            var wash = new float[Samples * Samples];
            var top = BoxShare(h => h is >= TopLow and <= TopHigh ? 1f : 0f, ChannelClearMetres);

            // A border sample pairs with its twin mirrored about the border block's middle, as the noise folds. It lays a bed
            // only where both stand on plateau top, so the block's two sides match and no bed leaves the top.
            int Twin(int i) => i <= _fold ? _fold - i : i >= Samples - 1 - _fold ? (2 * (Samples - 1)) - _fold - i : i;
            float Bed(int i, int j)
            {
                float x = Centre.X - HalfExtent + (i * Spacing), z = Centre.Y - HalfExtent + (j * Spacing);
                float share = Math.Min(Math.Min(top[(j * Samples) + i], top[(j * Samples) + Twin(i)]),
                    Math.Min(top[(Twin(j) * Samples) + i], top[(Twin(j) * Samples) + Twin(i)]));
                float bed = Mathf.SmoothStep(ChannelClearFrom, 1f, share);
                bed = bed > 0f ? bed * Channel(x, z) : 0f;
                for (int k = 0; k < Pinned.Count && bed > 0f; k++)
                {
                    bed *= 1f - Hold(k, x, z, HillHoldBeyond);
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

        // 1 within 0.7 of pinned tile k's half-size on both axes, 0 past its box widened by `beyond` metres.
        private float Hold(int k, float x, float z, float beyond = 0f)
        {
            var (middle, half) = (Pinned[k].GetCenter(), 0.5f * Pinned[k].Size);
            return Mathf.SmoothStep(half.X + beyond, 0.7f * half.X, MathF.Abs(x - middle.X)) * Mathf.SmoothStep(half.Y + beyond, 0.7f * half.Y, MathF.Abs(z - middle.Y));
        }
    }

    // The worlds of the chapters tile objects and paints borrow from, each read on first use and let go with this.
    // The borrowed chapter's world is the build's own.
    private sealed class Donors
    {
        private readonly GameZ _gamez;
        private readonly Func<string, GameZ?>? _read;
        private readonly Dictionary<string, (GameZ? World, Dictionary<int, int> Meshes, Dictionary<int, int> Materials, double Ms, double Mb)> _chapters =
            new(StringComparer.OrdinalIgnoreCase);

        public Donors(GameZ gamez, Func<string, GameZ?>? read) => (_gamez, _read) = (gamez, read);

        /// <summary>The other chapters' textures the copies and paints draw with, which the build's archive borrows.</summary>
        public HashSet<Borrowing> Textures { get; } = new();

        /// <summary>The world of <paramref name="chapter"/>, the borrowed chapter where null; null where the install lacks it.</summary>
        public GameZ? Of(string? chapter)
        {
            if (chapter == null || chapter.Equals(Chapter, StringComparison.OrdinalIgnoreCase))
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
/// The generated world a career contract flies (decision 2). Its tiles solve from the seed, with a sea along -z on a
/// coast. The grid is that first solve, saved once, so every later read lays the same world.
/// </summary>
public sealed record GeneratedStage(string Biome, int Seed, bool Coast, SavedGrid? Grid = null);
