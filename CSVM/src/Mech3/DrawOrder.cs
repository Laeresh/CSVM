using System.Collections.Generic;
using Godot;

namespace CSVM.Mech3;

/// <summary>The render priorities of the world's materials. A blended one draws past the volumetric slab while one stands,
/// whoever built it.</summary>
public static class DrawOrder
{
    /// <summary>The render priority of a blended world surface lying on the ground: a terrain
    /// transition strip, a road, a shadow decal. The ground layer draws ahead of every other
    /// transparent draw, so a clutter card standing on it composites over it.
    /// ⚠ Not the depth sort. A card kind is one chapter-wide MultiMesh sorted on the forest's
    /// centre, and a strip sorted nearer paints over the card's soft edge.</summary>
    public const int GroundLayerRenderPriority = CutoutRenderPriority - 1;

    /// <summary>The render priority of a scissored world surface. Enhanced's alpha-to-coverage puts a
    /// cutout in the transparent pass, where it writes depth and still sorts with the blends. Drawn
    /// ahead of them, it rejects a blend behind it and takes one in front over it. That is the
    /// order it had in the opaque pass.
    /// ⚠ Not the depth sort. The puff field is one MultiMesh sorted on its centre, so a zeppelin's
    /// windows sorted nearer painted over every cloud in front of them (#317).</summary>
    public const int CutoutRenderPriority = -1;

    /// <summary>The render priority of an opaque painted ramp, which Enhanced blends out over the waves. Below
    /// the ground layer, so it draws before every strip and decal laid over it, as it did opaque.</summary>
    public const int CoastRampRenderPriority = GroundLayerRenderPriority - 1;

    // Every builder's blended materials by instance id, so OverSlabPriority reaches a plane or an effect
    // built by another builder. An id whose material is gone is dropped on the next change.
    private static readonly HashSet<ulong> Blended = new();

    private static int _overSlabPriority;

    /// <summary>Gets or sets the render priority a blended surface otherwise at 0 draws at. It is 0, or past
    /// the volumetric slab while one draws (<c>Session.World.VolumetricClouds</c>). The slab reads opaque depth
    /// alone, so drawn later it paints its cloud over a blended surface in front of it. A cutout writes
    /// its depth ahead of the slab and stays.</summary>
    internal static int OverSlabPriority
    {
        get => _overSlabPriority;
        set
        {
            int was = _overSlabPriority;
            _overSlabPriority = value;
            lock (Blended)
            {
                Blended.RemoveWhere(id => GodotObject.InstanceFromId(id) is not Material);
                foreach (ulong id in Blended)
                    FollowSlab((Material)GodotObject.InstanceFromId(id)!, was);
            }
        }
    }

    /// <summary>Has <paramref name="mat"/> follow every later change of <see cref="OverSlabPriority"/>.</summary>
    internal static void NoteBlended(Material mat)
    {
        lock (Blended)
            Blended.Add(mat.GetInstanceId());
    }

    /// <summary>Moves a blended material from priority <paramref name="was"/> to the slab's, and veils it only while it draws
    /// there. The ground layer, a cutout and the stereo interior hold another priority and keep it.</summary>
    internal static void FollowSlab(Material mat, int was)
    {
        if (mat is not ShaderMaterial shaded)
            return;
        if (mat.RenderPriority == was)
            mat.RenderPriority = _overSlabPriority;
        shaded.SetShaderParameter("over_slab", _overSlabPriority != 0 && mat.RenderPriority == _overSlabPriority);
    }

    /// <summary>Has <paramref name="copy"/>, a duplicate of <paramref name="source"/> holding its priority,
    /// follow the slab as its source does. A fading effect wears such a copy.</summary>
    internal static void FollowSlabAs(Material source, Material copy)
    {
        lock (Blended)
        {
            if (Blended.Contains(source.GetInstanceId()))
                Blended.Add(copy.GetInstanceId());
        }
    }
}
