using System.Collections.Generic;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>The cloud deck's SUNLIGHT dimming, per rig. Each rig's deck copy wears its dimmed meshes below the cloud
/// band and their undimmed twins above it. Rule: <c>docs/org/weather.md</c>, "The cloud deck's two
/// regimes".</summary>
internal sealed class CloudDeckDimming
{
    // One rig's deck tiles and which variant they currently carry, keyed by the deck node's instance id. Per rig,
    // because each rig flies its own copy of the deck (AssignCloudDecks) through its own altitude regime.
    private readonly Dictionary<ulong, Deck> _decks = new();

    // The deck tiles' undimmed meshes by dimmed-mesh RID (WorldBuilder.CloudDeckUndimmedMeshes).
    private IReadOnlyDictionary<Rid, ArrayMesh> _undimmed = new Dictionary<Rid, ArrayMesh>();
    private bool _logged;

    /// <summary>Takes the deck tiles' undimmed twins, and resolves every deck copy again.</summary>
    public void SetUndimmed(IReadOnlyDictionary<Rid, ArrayMesh> undimmed)
    {
        _undimmed = undimmed;
        _decks.Clear();
        _logged = false;
    }

    // Puts one rig's deck copy into its regime's lit variant: the dimmed mesh each tile was built with, or its
    // undimmed twin. A per-instance mesh assignment, never a shared-material change, so two splitscreen panes on
    // opposite sides of the band can hold different variants at once. The two meshes differ only in which shader the
    // surface picked (`SceneBuilder.BuildMesh`'s `lit`). So the swap moves no pixel but the brightness it exists to
    // change. Written only on a change.
    public void SetDimmed(Node3D deck, bool dimmed)
    {
        ulong id = deck.GetInstanceId();
        if (!_decks.TryGetValue(id, out var lighting))
        {
            _decks[id] = lighting = CollectTiles(deck);
        }
        if (lighting.Dimmed == dimmed)
        {
            return;
        }
        lighting.Dimmed = dimmed;
        foreach (var tile in lighting.Tiles)
        {
            tile.Instance.Mesh = dimmed ? tile.Dimmed : tile.Undimmed;
        }
    }

    // Resolves one deck copy's tiles to swap, once: every MeshInstance3D under it whose mesh has a recorded undimmed
    // twin. Deferred to the first Tick, because the splitscreen copies are made after the world is built. A copy's
    // instances are its own nodes, and they share the resources, which is what makes the RID lookup find them.
    private Deck CollectTiles(Node3D deck)
    {
        // As built: WorldBuilder gives every deck tile `forceLit: true`, the below-band variant, so
        // a deck that never ticks keeps the dimmed underside.
        var lighting = new Deck { Dimmed = true };
        int instances = 0;
        Collect(deck);
        if (!_logged)
        {
            _logged = true;
            // Said out loud once per session: "0 of 144" is what a broken lookup looks like. Unsaid, it reads the
            // same as a deck that is simply never above the band.
            Log.Info("world", $"deck lighting: {lighting.Tiles.Count} of {instances} deck tile(s) carry an undimmed twin, the sheet keeps SUNLIGHT below the cloud band, drops it above");
        }
        if (lighting.Tiles.Count != instances)
        {
            Log.Warn("world", $"deck lighting: {instances - lighting.Tiles.Count} deck tile(s) have no undimmed twin and will stay dimmed above the cloud band");
        }
        return lighting;

        void Collect(Node node)
        {
            // The rim extension under this node is not a deck tile and carries no undimmed twin. Skip it by its meta
            // tag, so the "N of M" census above counts tiles only.
            if (node is MeshInstance3D mi && !mi.HasMeta(WorldBuilder.DeckExtensionMeta))
            {
                instances++;
                if (mi.Mesh is { } mesh && _undimmed.TryGetValue(mesh.GetRid(), out var undimmed))
                {
                    lighting.Tiles.Add((mi, mesh, undimmed));
                }
            }
            foreach (var child in node.GetChildren())
            {
                Collect(child);
            }
        }
    }

    // ONE rig's deck copy, resolved for the lit-variant swap: its tiles with both meshes each, and which variant they
    // are carrying now. Per deck copy, not per session, see SetDimmed.
    private sealed class Deck
    {
        public List<(MeshInstance3D Instance, Mesh Dimmed, Mesh Undimmed)> Tiles { get; } = new();

        public bool? Dimmed { get; set; }
    }
}
