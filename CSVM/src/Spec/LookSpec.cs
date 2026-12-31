using System;
using System.Collections.Generic;
using System.Globalization;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> about how the world is rendered, not which world. It
/// holds the sky zone, fog, flare and clutter switches, the enhanced passes left out and the shadow
/// bakes. It also holds the map-edge fold, the graphics mode, MSAA, mips and texture drop-ins. Filled by
/// <see cref="SessionSpec.Parse"/> through <see cref="Take"/>, then read-only.
/// ⚠ Do not add a setter outside this type; a derived spec shares this record by reference.
/// </summary>
public sealed record LookSpec
{
    internal LookSpec()
    {
    }

    // ---- The world as drawn ---------------------------------------------------------------------

    public string SkyZone { get; private set; } = "zone2";
    public bool SkyZoneExplicit { get; private set; }
    public bool NoFog { get; private set; }

    /// <summary>Draw the cockpit interior in a world of its own with the camera and the panel at
    /// the origin (<see cref="Flight.Hud.CockpitOverlay"/>). The alternative is chapter-scale world
    /// coordinates under the plane, where its dial faces jitter. On by default;
    /// <c>--no-cockpit-pass</c> draws the interior in the main world for comparison.</summary>
    public bool CockpitPass { get; private set; } = true;

    /// <summary><c>--no-clutter</c>: skip the chapter's ground-clutter build entirely
    /// (<see cref="Mech3.Scene.ClutterBuilder"/>, the scattered tree/bush cards and the C2/C5 3D
    /// city-block decorations). The painted ground they stand on is then visible. Does not touch the
    /// ambient cloud field (<c>Effects.FogVolumeClutter</c>). That is a different population that
    /// happens to share the word.</summary>
    public bool NoClutter { get; private set; }

    /// <summary><c>--canopy-clumps=on|off</c>: force the impostor clumps (<see cref="Mech3.Vegetation.CanopyClumps"/>) on or
    /// off on any chapter with a canopy mask; null keeps <see cref="Mech3.Vegetation.CanopyClumps.DefaultOn"/>. Rich only
    /// either way. See <c>docs/cli.md</c>.</summary>
    public bool? CanopyClumps { get; private set; }

    /// <summary>Resolved. The enhanced passes this run leaves out, one bit per
    /// <c>--no-</c> door. Empty in the faithful presentation, which builds none of them anyway.
    /// See <c>docs/cli.md</c>.</summary>
    public EnhancedPasses SkippedPasses { get; private set; }

    /// <summary><c>--dump-ocean-mask=&lt;path&gt;</c>: where the wave ocean writes its baked shore
    /// mask as a PNG when it builds; empty for none. See <c>docs/cli.md</c>.</summary>
    public string OceanMaskPath { get; private set; } = "";

    /// <summary><c>--coast-spray=&lt;word&gt;</c>: how the wave ocean's cliff spray draws
    /// (<see cref="Effects.CoastSpray.Parse"/>); empty for the default. See <c>docs/cli.md</c>.</summary>
    public string CoastSpray { get; private set; } = "";

    /// <summary><c>--terrain-shadows=on|off</c>: whether Enhanced bakes the terrain's sun shadow
    /// (<see cref="Effects.TerrainShadow"/>), the A/B lever; on unless said otherwise. See <c>docs/cli.md</c>.</summary>
    public bool TerrainShadows { get; private set; } = true;

    /// <summary><c>--vegetation-shadows=on|off</c>: whether the near vegetation models cast the sun's
    /// shadow (<see cref="Mech3.Vegetation.VegetationModels.CastShadows"/>), a prototype; off unless said. See <c>docs/cli.md</c>.</summary>
    public bool VegetationShadows { get; private set; }

    /// <summary><c>--dump-terrain-shadow=&lt;path&gt;</c>: where the terrain shadow bake writes its
    /// texels as a PNG; empty for none. See <c>docs/cli.md</c>.</summary>
    public string TerrainShadowPath { get; private set; } = "";

    /// <summary><c>--terrain-shadow-cell=&lt;metres&gt;</c>: the terrain shadow bake's texel edge, 2 to
    /// 64 m, 4 unless said otherwise. See <c>docs/cli.md</c>.</summary>
    public float TerrainShadowCell { get; private set; } = 4f;

    /// <summary><c>--debug-clutterflag</c>: recolour the built world by each polygon's decoded
    /// <c>no_clutter</c> flag (raw polygon bit <c>0x800</c>, <see cref="Mech3.Files.GameZPolygon.NoClutter"/>)
    ///, flagged red, clear green, clutter blue. A build-time recolour, so there is no runtime
    /// toggle. See <c>docs/cli.md</c>.</summary>
    public bool DebugClutterFlag { get; private set; }

    /// <summary><c>--hide-alpha=blend-surfaces,scissor-surfaces,blend-cards,scissor-cards</c>: build
    /// the world without the named transparency classes. A frame where two of them paint in the
    /// wrong order then names the pair by elimination. A build-time drop, like
    /// <see cref="DebugClutterFlag"/>, so there is no runtime toggle. Empty in every ordinary run.
    /// See <c>docs/cli.md</c>.</summary>
    public SceneBuilder.TransparencyClass HiddenAlpha { get; private set; }

    /// <summary><c>--clutter-templates=a,b,c</c>: build these clutter templates instead of the
    /// chapter's own <c>AddClutterTemplates</c> list, so one district at a time can be A/B'd
    /// against the original. Names are matched case-insensitively against the gamez's template
    /// roots. The per-polygon <c>no_clutter</c> gate still applies, this replaces the template
    /// SET, not the placement rule. Null → the chapter's own list;
    /// <see cref="NoClutter"/> wins if both are given. See <c>docs/cli.md</c>.</summary>
    public IReadOnlyList<string>? ClutterTemplates { get; private set; }

    /// <summary><c>--no-zone-cull</c>: switch off the gamez <c>zone_id</c> visibility gate
    /// (<see cref="Mech3.Scene.ZoneGate"/>), every zone draws at every camera state. The one switch that
    /// isolates a regression anywhere in the world's content at the controls. The gate hides a lot
    /// on purpose (in C1 the whole ground world above the deck, the deck and
    /// the cloud populations below it). So "did the gate eat it?" has to be answerable in one
    /// flag. Not a fidelity switch, the default IS the original's behaviour.</summary>
    public bool NoZoneCull { get; private set; }

    /// <summary><c>--no-flare</c>: suppress the sun's lens flare. Not a fidelity switch,
    /// a verification one. The flare's full-screen wash reaches α ≈ 0.66 and survives terrain
    /// occlusion. So in C2/C3 any capture with the sun near screen centre is contaminated for every
    /// *other* comparison (terrain colour, fog gradient, deck brightness, clutter density). Same
    /// role <c>--no-fog</c> plays for the fog wall.</summary>
    public bool NoFlare { get; private set; }

    /// <summary><c>--screen-flare</c>: draw a flat Enhanced flight's lens flare with the screen rig
    /// (<c>Session.World.LensFlareRig</c>) instead of the world rig. It is the A/B door for flare work.
    /// Original draws the screen rig anyway, and a stereo session always draws the world rig.</summary>
    public bool ScreenFlare { get; private set; }

    /// <summary><c>--mips=authored|generated</c>: whether a texture's levels 1 and 2 come from the
    /// archive's hand-authored <c>_1</c>/<c>_2</c> siblings (the default). The other choice box-filters
    /// them from the base like every level below them. See <see cref="Mech3.Files.TextureArchive.MipSource"/>.</summary>
    public TextureArchive.MipSource Mips { get; private set; } = TextureArchive.MipSource.Authored;
    public int AnimLod { get; private set; } = AnimDefs.HighLod;

    // ---- Map-edge continuation: the fold past the map boundary ---------------------------------

    /// <summary><c>--map-edge-block=N</c>: how many border cells deep the repeated block is.
    /// Null = not given, which resolves to <c>WorldPartitionGrid.DefaultBlockCells</c> for the
    /// chapter (2 on C1/C2/C4, 1 elsewhere). It stays nullable, not defaulted here, so "the
    /// user asked for 2" stays apart from "this chapter is 2". A plain int would erase that. <c>MapEdgeExtender</c> clamps it to the chapter's grid, so an
    /// out-of-range value is not an error.</summary>
    public int? MapEdgeBlock { get; private set; }

    /// <summary><c>--map-edge-mode=mirror</c> turns this off. True by default: repetition is
    /// what the original does, A/B'd at the controls. Alternating reflection is kept only as
    /// something to look at.</summary>
    public bool MapEdgeRepeat { get; private set; } = true;

    // ---- Graphics mode, MSAA and texture drop-in (applied to statics by the caller) ------------

    public IReadOnlyList<string> TexOverrides { get; private set; } = Array.Empty<string>();

    /// <summary><c>--graphics=original|enhanced</c>. Null when not given, which lets the
    /// <c>graphics.mode</c> config key supply the value instead. An explicit flag always beats
    /// the config file, including under <c>--det</c>. A golden or a deterministic capture can
    /// still ask for the enhanced path on purpose. An unrecognised word is null with a warning
    /// (kept, not treated as given), the same rule <c>--collision=</c> uses for a bad value.</summary>
    public string? GraphicsMode { get; private set; }

    /// <summary><c>--msaa=off|2x|4x|8x</c>, the root viewport's 3D MSAA in place of the project's 4x.
    /// Null when not given, and for an unknown word with a note. Beats the VR profile.</summary>
    public string? Msaa { get; private set; }

    // ---- Everything else ------------------------------------------------------------------------

    /// <summary><c>--cloud-jitter=</c>: a remake-only extra X/Z offset, in metres, on every
    /// lattice-scattered <c>fvol</c> cloud card (<see cref="Effects.FogVolumeClutter"/>). It is
    /// <see cref="Effects.FogVolumeClutter.ShippedJitter"/>, the offset that breaks the decoded
    /// lattice's rows, when absent; 0 is the decoded field untouched. A value that is not a
    /// non-negative number is ignored with a warning.</summary>
    public float CloudJitter { get; private set; } = Effects.FogVolumeClutter.ShippedJitter;

    /// <summary><c>--city-ground=</c>: the folder the city's block floor images and their <c>index.json</c> are read
    /// from instead of the chapter's shipped <c>ground</c> folder. Null when absent.</summary>
    public string? CityGround { get; private set; }

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg.StartsWith("--anim-lod=")) { AnimLod = int.Parse(arg["--anim-lod=".Length..]); }
        else if (arg == "--debug-clutterflag") { DebugClutterFlag = true; }
        else if (arg.StartsWith("--hide-alpha="))
        {
            foreach (var want in arg["--hide-alpha=".Length..]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var one = want.ToLowerInvariant() switch
                {
                    "blend-surfaces" => SceneBuilder.TransparencyClass.BlendSurface,
                    "scissor-surfaces" => SceneBuilder.TransparencyClass.ScissorSurface,
                    "blend-cards" => SceneBuilder.TransparencyClass.BlendCard,
                    "scissor-cards" => SceneBuilder.TransparencyClass.ScissorCard,
                    _ => SceneBuilder.TransparencyClass.None,
                };
                if (one == SceneBuilder.TransparencyClass.None)
                {
                    notes.Add(new SessionSpec.Note("world", $"--hide-alpha='{want}' is not a class it takes "
                        + "(blend-surfaces, scissor-surfaces, blend-cards, scissor-cards), ignoring it"));
                }
                HiddenAlpha |= one;
            }
        }
        else if (arg.StartsWith("--clutter-templates="))
        {
            var names = arg["--clutter-templates=".Length..]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (names.Length == 0)
            {
                notes.Add(new SessionSpec.Note("world", "--clutter-templates= names no templates, keeping the chapter's own list"));
            }
            else
            {
                ClutterTemplates = names;
            }
        }
        else if (arg.StartsWith("--map-edge-block="))
        {
            string want = arg["--map-edge-block=".Length..];
            if (int.TryParse(want, out int block) && block >= 1)
            {
                MapEdgeBlock = block;
            }
            else
            {
                notes.Add(new SessionSpec.Note("world", $"--map-edge-block='{want}' is not a cell count >= 1, keeping the chapter's measured default"));
            }
        }
        else if (arg.StartsWith("--map-edge-mode="))
        {
            string want = arg["--map-edge-mode=".Length..];
            MapEdgeRepeat = want != "mirror";
            if (MapEdgeRepeat && want != "repeat")
            {
                notes.Add(new SessionSpec.Note("world", $"--map-edge-mode='{want}' is not a mode it takes (mirror|repeat), keeping 'repeat', the behaviour the original was A/B'd against"));
            }
        }
        else if (arg.StartsWith("--sky-zone=")) { SkyZone = arg["--sky-zone=".Length..]; SkyZoneExplicit = true; }
        else if (arg == "--no-fog") { NoFog = true; }
        else if (arg == "--no-cockpit-pass") { CockpitPass = false; }
        else if (arg == "--no-clutter") { NoClutter = true; }
        else if (arg is "--canopy-clumps=on" or "--canopy-clumps=off") { CanopyClumps = arg.EndsWith("on", StringComparison.Ordinal); }
        else if (arg == "--no-zone-cull") { NoZoneCull = true; }
        else if (arg == "--no-flare") { NoFlare = true; }
        else if (arg == "--screen-flare") { ScreenFlare = true; }
        else if (arg == "--no-ssao") { SkippedPasses |= EnhancedPasses.Ssao; }
        else if (arg == "--no-ssr") { SkippedPasses |= EnhancedPasses.Ssr; }
        else if (arg == "--no-glow") { SkippedPasses |= EnhancedPasses.Glow; }
        else if (arg == "--no-soft-shadows") { SkippedPasses |= EnhancedPasses.SoftShadows; }
        else if (arg == "--no-ocean") { SkippedPasses |= EnhancedPasses.Ocean; }
        else if (arg.StartsWith("--dump-ocean-mask=")) { OceanMaskPath = arg["--dump-ocean-mask=".Length..]; }
        else if (arg.StartsWith("--coast-spray=")) { CoastSpray = arg["--coast-spray=".Length..]; }
        else if (arg is "--terrain-shadows=on" or "--terrain-shadows=off") { TerrainShadows = arg.EndsWith("on", StringComparison.Ordinal); }
        else if (arg is "--vegetation-shadows=on" or "--vegetation-shadows=off") { VegetationShadows = arg.EndsWith("on", StringComparison.Ordinal); }
        else if (arg.StartsWith("--dump-terrain-shadow=")) { TerrainShadowPath = arg["--dump-terrain-shadow=".Length..]; }
        else if (arg.StartsWith("--terrain-shadow-cell=")) { TerrainShadowCell = float.TryParse(arg["--terrain-shadow-cell=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out float cell) ? Math.Clamp(cell, 2f, 64f) : TerrainShadowCell; }
        else if (arg.StartsWith("--mips="))
        {
            // An unreadable value keeps the current policy rather than quietly falling back to one
            // of them. A run whose mip source is not what was asked for is a run whose pixel evidence means nothing.
            string want = arg["--mips=".Length..];
            if (Enum.TryParse<TextureArchive.MipSource>(want, ignoreCase: true, out var source))
            {
                Mips = source;
            }
            else
            {
                notes.Add(new SessionSpec.Note("world", $"--mips='{want}' is neither 'authored' nor 'generated', "
                    + $"keeping {Mips.ToString().ToLowerInvariant()}"));
            }
        }
        else if (arg.StartsWith("--graphics="))
        {
            string want = arg["--graphics=".Length..];
            if (Utils.GraphicsMode.TryParse(want, out _))
            {
                GraphicsMode = want;
            }
            else
            {
                notes.Add(new SessionSpec.Note("world", $"--graphics={want} is not original/enhanced, keeping the config key's value"));
            }
        }
        else if (arg.StartsWith("--tex-override=")) { TexOverrides = [.. TexOverrides, arg["--tex-override=".Length..]]; }
        else if (arg.StartsWith("--city-ground=")) { CityGround = arg["--city-ground=".Length..]; }
        else if (arg.StartsWith("--cloud-jitter="))
        {
            string want = arg["--cloud-jitter=".Length..];
            if (float.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out float metres)
                && float.IsFinite(metres) && metres >= 0f)
            {
                CloudJitter = metres;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--cloud-jitter={want} is not a non-negative number of metres, leaving the shipped offset in place"));
            }
        }
        else if (SessionSpec.TryWordFlag(arg, Utils.VrQuality.MsaaLookup, notes, out string? msaaWord))
        {
            Msaa = msaaWord ?? Msaa;
        }
        else
        {
            return false;
        }

        return true;
    }
}
