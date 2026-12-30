using System;

namespace CSVM.Mech3.Files;

/// <summary>How the original engine spins one model toward the camera, by the gamez model's OWN
/// classification. A light-source glow turns fully. An upright tree card or a flame on a
/// horizontal pipe turns about one fixed axis.</summary>
public enum BillboardKind { None, Spherical, CylindricalY, CylindricalX }

/// <summary>What a node or a texture of a chapter's world is by its name, flags and model: skipped, passed through, a sky
/// surface, a sprite.</summary>
public static class WorldParts
{
    /// <summary>The one billboard rule, read straight from the gamez model: is this a flat card the
    /// engine turns toward the camera? Every caller goes through this. Null when the extraction
    /// carries no <c>ModelType</c> (a legacy tree): each caller then applies a fallback of its own,
    /// since they encode different intents.
    /// ⚠ Gate on <c>ModelType=="Facade"</c>, never on <c>FacadeMode</c> alone. A Default-typed
    /// model can carry a stale <c>FacadeMode</c>, and every 3D city block in C2/C5 does.</summary>
    public static BillboardKind? ClassifyBillboard(GameZMesh mesh)
    {
        if (mesh.ModelType == null)
            return null; // legacy extraction, caller falls back
        if (mesh.ModelType != "Facade")
            return BillboardKind.None;
        return mesh.FacadeMode switch
        {
            "SphericalY" => BillboardKind.Spherical,
            "CylindricalY" => BillboardKind.CylindricalY,
            "CylindricalX" => BillboardKind.CylindricalX,
            _ => BillboardKind.None,
        };
    }

    /// <summary>The sky, the guide paths and the fog volumes, which no walk over the placed world enters.</summary>
    internal static bool SkipWorldNode(GameZNode n) =>
        n.Name.Equals("horizon", StringComparison.OrdinalIgnoreCase)
        || n.Name.Equals("dzpaths", StringComparison.OrdinalIgnoreCase)
        || FogVolumeSpec.IsFogVolumeNode(n);

    // Rendered but not solid, subtree-inherited: sky/cloud surfaces, billboards, and any node the
    // gamez flags `intersect_surface` false. That flag is the original's own collision-participation
    // record (docs/formats/gamez.md); honouring it is what lets a plane fly through debris and the
    // C3 spiderweb. Terrain, water, buildings, zeppelins and trains stay solid.
    // The vegetation lab's ground ray skips the same nodes, so it stops where a collider would.
    internal static bool NoCollisionNode(GameZ gamez, GameZNode n) =>
        !n.IntersectSurface || MeshUsesTexture(gamez, n, IsNonSolidSkyTexture) || IsBillboardNode(gamez, n);

    // A cloud- or sky-textured surface, classified by texture because node names are unreliable
    // here (cloud layers turn up under generic names like 'g27517'). Shared by three callers: the
    // collision exemption below, the cloud alpha-blend passed to SceneBuilder, and
    // MapEdgeExtender's ground-tile classifier.
    internal static bool IsCloudOrSkyTexture(string tex) =>
        tex.StartsWith("cloud", StringComparison.OrdinalIgnoreCase)
        || tex.StartsWith("sky", StringComparison.OrdinalIgnoreCase);

    // Light-source flare, fire and flame sprites: single flat quads the original renders
    // camera-billboarded, never solid and never dimmed. World-fixed they show edge-on or skewed.
    // The three substrings were surveyed install-wide, so widening one risks catching real
    // scenery; classified by texture like the clouds, since the names are inconsistent.
    internal static bool IsFlareTexture(string tex) =>
        tex.Contains("flare", StringComparison.OrdinalIgnoreCase)
        || tex.Contains("fire", StringComparison.OrdinalIgnoreCase)
        || tex.Contains("flame", StringComparison.OrdinalIgnoreCase);

    // ⚠ Keep `skywal*` out of the collision exemption; it is a building wall texture, not sky.
    // MeshUsesTexture matches if any polygon carries it, so one such face makes a whole structure
    // phantom and the player flies through it. Narrowed here rather than in IsCloudOrSkyTexture
    // because that predicate also drives the alpha-blend and the ground-tile filter, where the
    // `sky*` prefix is right. C4's Sky1.tif deck still matches and stays exempt.
    internal static bool IsNonSolidSkyTexture(string tex) =>
        IsCloudOrSkyTexture(tex)
        && !tex.StartsWith("skywal", StringComparison.OrdinalIgnoreCase);

    // True if any of the node's own-mesh polygons is skinned with a texture matching the predicate.
    internal static bool MeshUsesTexture(GameZ gamez, GameZNode n, Func<string, bool> match)
    {
        if (n.MeshIndex < 0 || n.MeshIndex >= gamez.Meshes.Count)
            return false;
        foreach (var poly in gamez.Meshes[n.MeshIndex].Polygons)
        {
            if (poly.MaterialIndex < 0 || poly.MaterialIndex >= gamez.Materials.Count)
                continue;
            var tex = gamez.Materials[poly.MaterialIndex].TextureName;
            if (tex != null && match(tex))
                return true;
        }
        return false;
    }

    // A billboard is a flat card the engine turns toward the camera, so its collider would be a
    // phantom wall wherever the card faces. Asked of the gamez model itself rather
    // than a poly-count and texture-name heuristic, which leaves tree cards and multi-poly facades
    // solid. The classifier is per MESH and this predicate per NODE, hence the MeshIndex hop.
    private static bool IsBillboardNode(GameZ gamez, GameZNode n)
    {
        if (n.MeshIndex < 0 || n.MeshIndex >= gamez.Meshes.Count)
            return false;
        var mesh = gamez.Meshes[n.MeshIndex];
        return ClassifyBillboard(mesh) is { } kind
            ? kind != BillboardKind.None
            // Legacy v0.6.1 extraction: no ModelType, so fall back to the flare-sprite rule
            // rather than guessing.
            : mesh.Polygons.Count == 1 && MeshUsesTexture(gamez, n, IsFlareTexture);
    }
}
