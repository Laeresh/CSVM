using System;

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
}
