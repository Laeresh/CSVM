using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>The vegetation over a built world, one step of the session build kept for the session.
/// It holds the clutter, the canopy clumps and the ground cover, and drives the map edge's copies
/// of them. Every live setting and the graphics switch take the one order in <see cref="Follow"/>.
/// Module entry: docs/architecture/Launch.md on src/Launch/VegetationStage.cs.</summary>
internal sealed class VegetationStage
{
    private readonly SessionSpec _spec;
    private readonly Node3D _plane;
    private readonly TextureArchive? _textures;
    private readonly MapEdgeExtender? _edgeExtender;

    // Set when a world node holding canopy or cover ground is switched (FollowGroundSwitch).
    private bool _groundSwitched;

    /// <summary>The stage over one world's <paramref name="clutter"/>, drawn under
    /// <paramref name="plane"/> from <paramref name="textures"/>. The session built
    /// <paramref name="edgeExtender"/> and keeps it; the stage only follows it, as it does the city's <paramref name="dressing"/>
    /// and a generated world's <paramref name="stones"/> and <paramref name="trees"/>.</summary>
    public VegetationStage(SessionSpec spec, Node3D plane, TextureArchive? textures, ClutterBuilder? clutter,
        MapEdgeExtender? edgeExtender, CityDressing? dressing = null, GeneratedStones? stones = null, GeneratedTrees? trees = null)
    {
        _spec = spec;
        _plane = plane;
        _textures = textures;
        Clutter = clutter;
        _edgeExtender = edgeExtender;
        Dressing = dressing;
        Stones = stones;
        Trees = trees;
        Dressing?.Follow();
        Trees?.Follow();
        FollowStones();
        FollowCanopyClumps();
    }

    /// <summary>The city's block dressing, null where none stands.</summary>
    public CityDressing? Dressing { get; }

    /// <summary>A generated world's stones, null on a chapter's own world.</summary>
    public GeneratedStones? Stones { get; }

    /// <summary>A generated world's trees, null where none stand.</summary>
    public GeneratedTrees? Trees { get; }

    /// <summary>The world's clutter, null where it has none.</summary>
    public ClutterBuilder? Clutter { get; }

    /// <summary>The canopy clumps standing, with their tiles and rate, null while none stand. Rich on
    /// and the chapter or --canopy-clumps draws them.</summary>
    public Mech3.CanopyClumps.Field? CanopyClumpField { get; private set; }

    /// <summary>The canopy clumps' node over the map, null while none stand.</summary>
    public Node3D? CanopyClumps => CanopyClumpField?.Root;

    /// <summary>The ground cover shells, standing while Rich is on and the Ground Cover word is shells.</summary>
    public Node3D? GroundCover { get; private set; }

    /// <summary>The ground cover cards, standing while Rich is on and the Ground Cover word is cards.</summary>
    public Mech3.GroundCover.Field? GroundCoverCards { get; private set; }

    /// <summary>The far shells past the cards over a biome profile's crops, standing with the cards.</summary>
    public GroundCoverShells.Far? GroundCoverFar { get; private set; }

    /// <summary>Cuts the clutter cells again and draws the map edge's copies and the clumps after
    /// it. The live View Distance, Vegetation Quality, 3D Scenery and Ground Cover words and the
    /// graphics switch all land here. The cells' size and range come from the fade scale the
    /// launcher just wrote.</summary>
    public void Follow()
    {
        Clutter?.Recut();
        CityGround.Follow();
        Dressing?.Follow();
        Trees?.Follow();
        _edgeExtender?.FollowClutterFade();
        FollowStones();
        FollowCanopyClumps();
    }

    /// <summary>Bakes the clutter's Rich variant again from <paramref name="entry"/>, the vegetation
    /// lab's live edit, and draws it with the map edge's copies (<see cref="ClutterBuilder.ApplyVegetation"/>).</summary>
    public void Apply(VegetationEntry entry)
    {
        Clutter?.ApplyVegetation(entry);
        _edgeExtender?.FollowVegetation();
        FollowCanopyClumps(rebake: true);
    }

    /// <summary>Bakes the clutter's Rich variant again under <paramref name="mask"/>, the vegetation lab's
    /// brush stroke, as <see cref="Apply(VegetationEntry)"/> does for an entry.</summary>
    public void Apply(VegetationMask mask)
    {
        Clutter?.ApplyVegetationMask(mask);
        _edgeExtender?.FollowVegetation();
        FollowCanopyClumps(rebake: true);
    }

    /// <summary>Builds the canopy clumps and the ground cover again once a world node holding their ground was
    /// switched since the last build. Called each frame; one rebuild serves every switch a frame makes.</summary>
    public void FollowGroundSwitch()
    {
        if (!_groundSwitched)
            return;
        _groundSwitched = false;
        Clutter?.ForgetCanopy();
        FollowCanopyClumps(rebake: true);
    }

    /// <summary>The ground cover cards' window follows the panes' cameras.</summary>
    public void Update(List<Vector3> focusPoints)
    {
        GroundCoverCards?.Update(focusPoints);
        GroundCoverFar?.Update(focusPoints);
    }

    private static void Drop(Node node)
    {
        node.GetParent()?.RemoveChild(node);
        node.QueueFree();
    }

    // The canopy clumps follow Rich: built while it is on and dropped when it is not. The map edge's copies
    // and the cards' handover go with them. A lab edit builds them again from the re-baked canopy mask.
    private void FollowCanopyClumps(bool rebake = false)
    {
        FollowGroundCover(rebake);
        // A script switching an island on or off rebuilds both on the next frame, from the ground then standing.
        if (Clutter?.Vegetation is { } picks)
            Clutter.FollowGround(t => CanopyMask.IsCanopy(picks, t) || picks.CoverFor(t) != null, () => _groundSwitched = true);
        bool wanted = (_spec.Look.CanopyClumps ?? Mech3.CanopyClumps.DefaultOn(_spec.World.Chapter)) && VegetationQualitySetting.RichOn;
        if (CanopyClumpField != null && (!wanted || rebake))
        {
            Drop(CanopyClumpField.Root);
            CanopyClumpField = null;
            _edgeExtender?.SetClumps(null);
            Mech3.CanopyClumps.Handover(Clutter?.ExportedKinds, false);
        }
        // The crown models over painted canopy follow the 3D Scenery word on standing clumps, with no rebuild.
        CanopyClumpField?.FollowModels();
        if (CanopyClumpField is { HandsOver: true })
            Mech3.CanopyClumps.Handover(Clutter?.ExportedKinds, true);
        if (!wanted || CanopyClumpField != null || _textures == null
            || Clutter?.ExportedKinds is not { } kinds || Clutter.Vegetation is not { } entry || Clutter.Canopy() is not { } mask)
            return;
        string chapter = _spec.World.Chapter?.ToUpperInvariant() ?? "";
        CanopyClumpField = Mech3.CanopyClumps.Build(mask, kinds, entry, _textures, card => Mech3.CanopyClumps.TileFor(chapter, card), chapter, Clutter.Hangars);
        if (CanopyClumpField == null)
            return;
        _plane.AddChild(CanopyClumpField.Root);
        _edgeExtender?.SetClumps(CanopyClumpField);
    }

    // The ground cover follows Rich and the Ground Cover word as the clumps do, and a lab edit builds it again under
    // its mask. The word draws the cards or the shells over the entry's cover picks, never both.
    private void FollowGroundCover(bool rebake)
    {
        string word = VegetationQualitySetting.RichOn ? GroundCoverSetting.Word : GroundCoverSetting.Off;
        bool cards = word == GroundCoverSetting.Cards, shells = word == GroundCoverSetting.Shells;
        if (GroundCoverCards != null && (!cards || rebake))
        {
            Drop(GroundCoverCards.Root);
            GroundCoverCards = null;
        }
        if (GroundCover != null && (!shells || rebake))
        {
            Drop(GroundCover);
            GroundCover = null;
        }
        if (GroundCoverFar != null && (!cards || rebake))
        {
            Drop(GroundCoverFar.Root);
            GroundCoverFar = null;
        }
        if (_textures == null || Clutter?.Vegetation is not { } entry)
            return;
        entry = DebugCrops(entry, out bool farShells);
        if (cards && GroundCoverCards == null)
        {
            GroundCoverCards = Mech3.GroundCover.Build(Clutter.Gamez, _textures, Clutter.Mask, entry, _spec.World.Chapter ?? "", Clutter.SwitchedOff(), Clutter.Hangars);
            if (GroundCoverCards != null)
                _plane.AddChild(GroundCoverCards.Root);
        }
        if (cards && farShells && GroundCoverFar == null)
        {
            GroundCoverFar = GroundCoverShells.BuildFar(Clutter.Gamez, _textures, entry, Clutter.SwitchedOff());
            if (GroundCoverFar != null)
                _plane.AddChild(GroundCoverFar.Root);
        }
        if (shells && GroundCover == null)
        {
            GroundCover = GroundCoverShells.Build(Clutter.Gamez, Clutter.Mask, _textures, entry, switchedOff: Clutter.SwitchedOff(), hangars: Clutter.Hangars);
            if (GroundCover != null)
                _plane.AddChild(GroundCover);
        }
    }

    // The stones show while Rich is on, and the map edge's cells copy them only then.
    private void FollowStones()
    {
        if (Stones == null)
            return;
        Stones.Follow();
        _edgeExtender?.SetStones(Stones.Root.Visible ? Stones : null);
    }

    // --debug-crops: the profile's wheat picks drawn as the crop rows' cards (rows) or as their own (crossed), and
    // noshells leaves the far shells out.
    private VegetationEntry DebugCrops(VegetationEntry entry, out bool farShells)
    {
        string[] words = (_spec.Labs.DebugCrops ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        farShells = !words.Contains("noshells");
        if (!words.Contains("rows"))
            return entry;
        return new VegetationEntry
        {
            Seed = entry.Seed,
            Mask = entry.Mask,
            Kinds = entry.Kinds,
            Sets = entry.Sets,
            Picks = entry.Picks,
            Brush = entry.Brush,
            Buildings = entry.Buildings,
            Clearance = entry.Clearance,
            Cover = entry.Cover.Select(c => c.Grows == Mech3.GroundCover.Cover.Wheat ? c with { Grows = Mech3.GroundCover.Cover.Crop } : c).ToList(),
        };
    }
}
