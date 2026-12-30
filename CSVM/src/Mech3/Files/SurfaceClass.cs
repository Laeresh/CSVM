using System;
using CSVM.Mech3.Scene;

namespace CSVM.Mech3.Files;

/// <summary>The surface class a texture's name gives: what the collision buckets (<see cref="MeshColliders"/>), the tile
/// grid's census and the open sea are sorted by.</summary>
internal static class SurfaceClass
{
    /// <summary><c>"water"</c>, <c>"buildings"</c>, or null for the untagged default. It says what a geometry is, not how
    /// big, so a rejected tile candidate shows whether the continuation owed it a copy.</summary>
    public static string? Of(string? texture)
    {
        if (string.IsNullOrEmpty(texture))
            return null;
        var t = texture.ToLowerInvariant();
        // 'bldgshadow'/'bld_shadow' are baked ground shadow decals, not building geometry.
        if (t.Contains("shadow"))
            return Starts(t, "water") || t.Contains("splash") ? "water" : null;
        if (Starts(t, "water") || Starts(t, "wtr") || Starts(t, "srf")
            || t.Contains("wakefront") || t.Contains("watersquirt"))
            return "water";
        // 'empire'/'chrysler' are the C2/C5 film-set skyscraper walls (empire1, chrysler1/2,
        // the only 3 matching textures install-wide, measured before widening the classifier).
        if (t.Contains("build") || Starts(t, "hangar") || Starts(t, "bld")
            || t.Contains("cblock") || t.Contains("warehouse") || t.Contains("roof")
            || t.Contains("filmblock") || Starts(t, "empire") || Starts(t, "chrysler"))
            return "buildings";
        return null;

        // Ordinal: the culture compare goes through ICU, which cost the world and clutter builds ~0.1 s each.
        static bool Starts(string t, string prefix) => t.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>Whether a water texture is the open-sea base sheet the Enhanced wave ocean
    /// (<c>Effects.Ocean</c>) replaces. A coastline blend, surf ring or wake drawn over it is not.
    /// ⚠ Match C1's <c>water1</c> exactly: its <c>water1_trans1/2</c> coast tiles are opaque land.</summary>
    public static bool IsOceanBaseTexture(string texName)
    {
        if (texName.StartsWith("wtr", StringComparison.OrdinalIgnoreCase))
            return true;
        int dot = texName.IndexOf('.');
        var stem = dot < 0 ? texName.AsSpan() : texName.AsSpan(0, dot);
        return stem.Equals("water1", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a water texture is the authored surf ring along a coast (C1B's
    /// <c>srf0001</c>..<c>srf0016</c> cycle, C2's <c>srf0001</c>). Its U runs from the land edge
    /// to its seaward edge.</summary>
    public static bool IsSurfTexture(string texName) =>
        texName.StartsWith("srf", StringComparison.OrdinalIgnoreCase);
}
