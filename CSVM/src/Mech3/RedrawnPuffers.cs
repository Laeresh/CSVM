using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3;

/// <summary>The enhanced presentation's puffers in place of an authored one, for the planes' and the weapons' effects
/// (#495). Fire becomes our flame sprites, smoke becomes the baked smoke (<c>Effects.BakedSmoke</c>), and a sprite series
/// that burns out into smoke becomes both. Where a puffer emits, how it moves and what colour it ages through stay the
/// data's, so a rocket's trail still tells its type. The buildings' effects are not in the table (#614).
/// ⚠ Every factor is TUNE, judged at the controls.</summary>
internal static class RedrawnPuffers
{
    /// <summary>The definitions whose puffers are redrawn, or the puffer's own name for the two built in code.</summary>
    internal static readonly HashSet<string> Redrawn = new(StringComparer.OrdinalIgnoreCase)
    {
        // Rockets, the torpedo, the flak gun's shell, the cannon ball and the glide bomb in flight.
        "he_rocket", "ap_rocket", "flash", "sonic", "beeper", "incendiary", "flak", "scatter", "aaflak", "cannonball", "torpedo_trail", "glidebomb_trail",

        // What their blasts throw.
        "call_hetrails_up", "call_trails_up", "call_spurt1", "ap_ground_effect", "call_flak_trails", "call_scatter_trails", "call_car_trails",
        "torpedo_ground_effect", "sonic_puff1", "sonic_puff4", "sonic_puff5", "sonic_puff6", "sonic_puff7", "sonic_puff8", "sonic_puff9", "sonic_puff10",
        "sonic_puff11",

        // Guns.
        "muzzleburst_effects", "3040slug_gunhit", "5060slug_gunhit", "70slug_gunhit", "3040mag_gunhit", "5060mag_gunhit", "70mag_gunhit",

        // A damaged plane, a wreck and its crash.
        "short_firetrail", "loop_short_firetrail", "small_fireball_follow", "short_fire_follow", "short_fireball_follow", "fuel_trail", "dense_firetrail",
        "large_firetrail", "sputter_firetrail", "avenger_trail", "firebrand_trail", "kestrel_trail", "warhawk_trail", "pfsmoketrail", "call_crash_trails",
        "call_pd_trails", "large_10sec_fire", "large_steam_spray", "touchdown_default", "touchdown_dirt",

        // Engines and the smoke screen.
        "exhaust", "nitro_boost", "engine_start_smoke", "startprops", "generate_smokescreen", "drop_smokescreen_canister",
    };

    /// <summary>One name per look the baked smoke's renderer can give a particle.</summary>
    internal static readonly string[] Baked = Enumerable.Repeat("baked_smoke", Effects.BakedSmokeRenderer.Looks).ToArray();

    // Puffers of those definitions that are neither fire nor smoke: sparks, and the glow ahead of a cannon ball.
    private static readonly HashSet<string> Kept = new(StringComparer.OrdinalIgnoreCase) { "whitehotpuffer", "forwardpuffer" };

    // Burning fuel's smoke where the data has fire sprites that go dark: lit by the flame at birth, then soot, then thin.
    private static readonly (float Frac, Color Color)[] Sooty =
    {
        (0f, Rgba(255, 164, 90, 0.5f)), (0.06f, Rgba(76, 72, 69, 0.8f)), (0.45f, Rgba(76, 72, 69, 0.65f)), (1f, Rgba(76, 72, 69, 0f)),
    };

    // The flak's and the choker's smoke, which is black in the data and tells the two from the other rockets.
    private static readonly (float Frac, Color Color)[] Black =
    {
        (0f, Rgba(40, 38, 37, 0.9f)), (0.45f, Rgba(40, 38, 37, 0.75f)), (1f, Rgba(40, 38, 37, 0f)),
    };

    // The dust a wheel or a wing scrapes up. The data's starts grey and ends brown, and a grey one takes the sky's blue.
    private static readonly (float Frac, Color Color)[] Earth =
    {
        (0f, Rgba(122, 104, 82, 0.7f)), (0.4f, Rgba(122, 100, 74, 0.45f)), (1f, Rgba(122, 92, 60, 0f)),
    };

    // The smoke sprites' own grey, where the data gives them no colour.
    private static readonly (float Frac, Color Color)[] Grey =
    {
        (0f, Rgba(185, 183, 180, 0.6f)), (0.4f, Rgba(185, 183, 180, 0.4f)), (1f, Rgba(185, 183, 180, 0f)),
    };

    /// <summary>Ours in place of <paramref name="state"/>, null where the data's own puffer stays.</summary>
    public static IReadOnlyList<PufferState>? For(PufferState state)
    {
        if (!Redrawn.Contains(state.Def.Length > 0 ? state.Def : state.Name) || Kept.Contains(state.Name))
            return null;
        string first = state.TextureSequence.Count > 0 ? state.TextureSequence[0].Texture : state.Textures.FirstOrDefault() ?? "";
        bool burns = first.StartsWith("fire", StringComparison.OrdinalIgnoreCase) || first.StartsWith("magnesium", StringComparison.OrdinalIgnoreCase);
        // The steam over a wreck at sea stands in front of its splash, and is pure white in the data.
        if (state.Def.Equals("large_steam_spray", StringComparison.OrdinalIgnoreCase))
            return new[] { Smoke(state, Scaled(Thinning(state.Colors), 0.5f, 0.8f)) };
        if (state.Def.Equals("call_flak_trails", StringComparison.OrdinalIgnoreCase) || state.Def.Equals("call_scatter_trails", StringComparison.OrdinalIgnoreCase))
            return new[] { Smoke(state, Black) };
        if (state.Def.StartsWith("touchdown_", StringComparison.OrdinalIgnoreCase))
            return new[] { Smoke(state, Earth) };
        if (!burns)
            return new[] { Smoke(state, state.Colors.Count > 0 ? Thinning(state.Colors) : first.StartsWith("thick", StringComparison.OrdinalIgnoreCase) ? Sooty : Grey) };
        // A small flame burns out clean. A large one leaves soot.
        return state.SizeMax * state.GrowthFactor < 1.2f ? new[] { Fire(state) } : new[] { Smoke(state, Sooty), Fire(state) };
    }

    // The flame sprites over the first part of the data's particle, whose series ends in smoke.
    private static PufferState Fire(PufferState state)
    {
        var fire = state.Copy();
        fire.Name = state.Name + "_fire";
        fire.Def = "";
        fire.Textures = Array.Empty<string>();
        fire.TextureSequence = GeneratedEffects.Burst.Zip(GeneratedEffects.BurstTimes, (t, at) => (at, t)).ToArray();
        fire.Colors = Array.Empty<(float, Color)>();
        // Behind something that flies the flame is a short tongue, and stands longer where its source does.
        bool trails = state.DistanceInterval > 0f;
        fire.LifetimeMin = MathF.Min(state.LifetimeMin, trails ? 0.1f : 0.25f);
        fire.LifetimeMax = MathF.Min(state.LifetimeMax, trails ? 0.38f : 0.7f);
        fire.GrowthFactor = 1f + ((state.GrowthFactor - 1f) * MathF.Min(1f, fire.LifetimeMax / state.LifetimeMax * 2f));
        // Close enough to be one flame and not a string of balls.
        fire.DistanceInterval = MathF.Min(state.DistanceInterval, 0.35f * (state.SizeMin + state.SizeMax));
        return fire;
    }

    private static PufferState Smoke(PufferState state, IReadOnlyList<(float Frac, Color Color)> ramp)
    {
        var smoke = state.Copy();
        smoke.Name = state.Name + "_smoke";
        smoke.Def = "";
        smoke.Textures = Baked;
        smoke.TextureSequence = Array.Empty<(float, string)>();
        smoke.BakedFrom = 0.75f;
        // A rocket's trail is one of dots two metres apart, which only shrink. Ours joins to a line.
        // ⚠ Never thicker: it starts beside the pilot who fired it, and hides what they aim at.
        bool dotted = state.GrowthFactor < 2f && state.DistanceInterval > state.SizeMin + state.SizeMax;
        // A gun's hit is one puff, too small and faint for the bake to show.
        bool single = state.TimeInterval >= 1f && state.DistanceInterval <= 0f && state.Number <= 1;
        // The smoke screen, whose puffs grow eighty fold: a wall to hide behind, so it stays dense to its end.
        bool wall = state.GrowthFactor > 10f;
        // The bake keeps a margin round its puff.
        float wider = dotted ? MathF.Max(1.25f, 1.8f / (state.SizeMin + state.SizeMax)) : single ? 2.5f : 1.25f;
        smoke.Colors = dotted ? Scaled(ramp, 0.5f) : single ? Scaled(ramp, 2.8f) : wall ? Held(state.Colors) : ramp;
        smoke.SizeMin = state.SizeMin * wider;
        smoke.SizeMax = state.SizeMax * wider;
        // The data's thin trails shrink away. Smoke spreads.
        smoke.GrowthFactor = dotted ? 2.4f : MathF.Max(state.GrowthFactor, 2.6f);
        if (state.DistanceInterval > 0f)
        {
            // Close enough that the puffs join at birth, and no closer than a wide one needs. A damaged plane trails
            // hundreds of them, whose flames hide the gaps.
            float born = smoke.SizeMin + smoke.SizeMax;
            smoke.Number = 1;
            smoke.DistanceInterval = wall ? state.DistanceInterval : born * MathF.Max(dotted ? 0.55f : state.Def == "pfsmoketrail" ? 0.75f : 0.47f, smoke.GrowthFactor / 12f);
        }
        return smoke;
    }

    private static (float Frac, Color Color)[] Scaled(IReadOnlyList<(float Frac, Color Color)> ramp, float alpha, float shade = 1f) =>
        ramp.Select(r => (r.Frac, new Color(r.Color.R * shade, r.Color.G * shade, r.Color.B * shade, r.Color.A * alpha))).ToArray();

    // The data's ramp at full strength until shortly before the end.
    private static (float Frac, Color Color)[] Held(IReadOnlyList<(float Frac, Color Color)> ramp) =>
        ramp.Where(r => r.Frac < 0.85f).Select(r => (r.Frac, new Color(r.Color, 1f))).Append((0.85f, new Color(ramp[^1].Color, 1f))).Append((1f, new Color(ramp[^1].Color, 0f))).ToArray();

    // The data's ramp, thinned out toward the end: its puffs shrink away or vanish at full strength.
    private static (float Frac, Color Color)[] Thinning(IReadOnlyList<(float Frac, Color Color)> ramp)
    {
        var last = ramp[^1];
        var kept = ramp.Where(r => r.Frac < 1f).Select(r => (r.Frac, new Color(r.Color, r.Color.A * 0.8f * (1f - (r.Frac * 0.4f))))).ToList();
        kept.Add((1f, new Color(last.Color, 0f)));
        return kept.ToArray();
    }

    private static Color Rgba(int r, int g, int b, float a) => new(r / 255f, g / 255f, b / 255f, a);
}
