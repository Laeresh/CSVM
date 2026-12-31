using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Anim;

/// <summary>One runtime's `LIGHT_STATE`/`LIGHT_ANIMATION` events: the live point-light table, the
/// signed-delta tween and the per-frame submission to <see cref="WorldLights"/>. `AnimRuntime`
/// keeps the `LIGHT_STATE`/`LIGHT_ANIMATION` case labels and applies `_opsApplied`/the unhandled
/// count itself, since both handlers here report whether they applied through their return value
/// rather than reaching for those two callbacks directly.</summary>
internal sealed class LightChannel
{
    // The light every `*_gunhit` def that authors one names, lit on a 20% roll per round that strikes
    // (docs/formats/weapon-effects.md, "PLAYER_RANGE 1000").
    private const string GunHitLight = "gunhit_lt";

    // Keyed by (light name, anchor). The anchor identifies the *instance* of the definition,
    // and a definition's `lights` array is its own symbol table, so two refineries each get
    // their own orange_light. It cannot be keyed by host node the way puffers are: the flicker
    // events are partial updates carrying only {name, range}, with no AT_NODE to resolve from.
    private readonly Dictionary<(string Name, Node3D? Anchor), AnimLight> _lights = new();

    private readonly Func<WorldLights?> _worldLights;

    private readonly Func<string, AnimDefinition, Node3D?, Node3D?> _resolve;

    // The viewer positions lights budget against, with the single-camera fallback already folded
    // in: null or empty from LightViewerPositions means "no viewer seam wired", not "no viewers".
    private readonly Func<IReadOnlyList<Vector3>> _viewers;

    private readonly Func<bool> _debugMotions;

    // True when another runtime owns the set's frame (see WorldLights.AddSource).
    private readonly Func<bool> _contributesOnly;

    // Whether a def's lights are replaced by the enhanced burst light (see AnimLight.Replaced).
    private readonly Func<AnimDefinition, bool> _replaced;

    private Action<WorldLights>? _submit;

    public LightChannel(Func<WorldLights?> lights, Func<string, AnimDefinition, Node3D?, Node3D?> resolve,
        Func<IReadOnlyList<Vector3>> viewers, Func<bool> debugMotions, Func<bool> contributesOnly,
        Func<AnimDefinition, bool> replaced)
    {
        _worldLights = lights;
        _resolve = resolve;
        _viewers = viewers;
        _debugMotions = debugMotions;
        _contributesOnly = contributesOnly;
        _replaced = replaced;
    }

    /// <summary>How many point lights this channel has declared, for the bootstrap census.
    /// </summary>
    internal int Count => _lights.Count;

    internal int ActiveCount => _lights.Values.Count(l => l.Active);

    internal IEnumerable<string> Names => _lights.Keys.Select(k => k.Name).Distinct();

    // The seconds from the event that switches a light on to the one in the same sequence that
    // switches it off: an explosion's light. Zero for a light that loops or is left on, such as a
    // fire's or a beacon's.
    internal static float FlashLength(AnimDefinition def, AnimEvent on, string name)
    {
        if (def.SequenceOf(on) is not { } sequence)
            return 0f;
        float clock = 0f, runTime = 0f;
        for (int i = sequence.Events.IndexOf(on) + 1; i < sequence.Events.Count; i++)
        {
            // ⚠ Never add the ramp before an event that counts from the sequence's or the animation's start:
            // it does not wait for that ramp. Both starts are the light's own event in every authored flash.
            var ev = sequence.Events[i];
            clock = ev.StartOffset is null or "Event" ? clock + runTime + ev.StartTime : Mathf.Max(clock, ev.StartTime);
            if (ev.Kind == "Loop")
                return 0f;
            if (ev.Kind == "LightState" && ev.Data.Str("name") == name && ev.Data.Has("active_state") && !ev.Data.Bool("active_state"))
                return clock;
            runTime = ev.Data.Num("run_time") ?? 0f;
        }
        return 0f;
    }

    /// <summary>Every declared light's current state, for suites that pin an authored ramp.</summary>
    internal List<(string Name, bool Active, float RangeMin, float RangeMax, Color Color)> Snapshot() =>
        _lights.Select(kv => (kv.Key.Name, kv.Value.Active, kv.Value.RangeMin, kv.Value.RangeMax, kv.Value.Color))
            .ToList();

    // Applies one LIGHT_STATE. ⚠ Treat it as a PARTIAL update: apply every field only when present
    // and never default an absent one. A flicker is a stream of {name, range} events a few
    // hundredths of a second apart that must leave position, colour and active state untouched.
    internal void HandleLightState(AnimEvent ev, AnimDefinition def, Node3D? anchor)
    {
        if (ev.Data.Str("name") is not { } name)
            return;
        var key = (name, anchor);
        if (!_lights.TryGetValue(key, out var light))
            _lights[key] = light = new AnimLight { Host = anchor, Replaced = _replaced(def), GunHit = name == GunHitLight };

        // AT_NODE arrives as translate:{AtNode:{name, pos}}, node plus a local offset, the same
        // shape (and the same frame) as a puffer's AT_NODE.
        if (ev.Data.Obj("translate")?.Obj("AtNode") is { } at)
        {
            // ⚠ Resolve the host once per light, never per event. A flicker re-issues its full
            // LIGHT_STATE every loop iteration, and the full-world scan behind an unmemoized
            // Resolve cost tens of milliseconds a frame.
            if (at.Str("name") is { } hostName)
            {
                if (light.Host == null || !string.Equals(hostName, light.HostName, StringComparison.Ordinal))
                {
                    if (_resolve(hostName, def, anchor) is { } host)
                        light.Host = host;
                    light.HostName = hostName;
                }
            }
            light.Offset = at.Vec3("pos");
        }
        if (ev.Data.Obj("range") is { } range)
        {
            light.RangeMin = range.Num("min") ?? light.RangeMin;
            light.RangeMax = range.Num("max") ?? light.RangeMax;
        }
        if (ev.Data.Obj("color") is { } color)
            light.Color = new Color(color.Num("r") ?? 0f, color.Num("g") ?? 0f, color.Num("b") ?? 0f);
        light.Ambient = ev.Data.Num("ambient") ?? light.Ambient;
        light.Diffuse = ev.Data.Num("diffuse") ?? light.Diffuse;
        if (ev.Data.Has("active_state"))
        {
            bool wasActive = light.Active;
            light.Active = ev.Data.Bool("active_state");
            if (light.Active && !wasActive)
            {
                light.FlashLength = ReduceFlashingSetting.Active ? FlashLength(def, ev, name) : 0f;
                light.FlashAge = light.WidestMin = light.WidestMax = 0f;
                light.FlashLit = false;
            }
            light.TweenLeft = 0f; // switching a light re-arms it; a half-run pulse must not carry over
        }
    }

    // Applies one LIGHT_ANIMATION: signed deltas to a light's range and colour, ramped over
    // run_time. ⚠ They are deltas, never targets; a pulse authors a negative range on its way back,
    // which is not a value a light can hold. Under `instant` the delta lands whole, matching how
    // timed motions collapse to their end pose there.
    // Returns whether NAME named a light already declared by LIGHT_STATE; false is the router's
    // cue to count the event as unhandled, matching the original's inline Count() call.
    internal bool HandleLightAnimation(AnimEvent ev, Node3D? anchor, bool instant)
    {
        if (ev.Data.Str("name") is not { } name
            || !_lights.TryGetValue((name, anchor), out var light))
        {
            return false;
        }
        var range = ev.Data.Obj("range");
        var color = ev.Data.Obj("color");
        float dMin = range?.Num("min") ?? 0f, dMax = range?.Num("max") ?? 0f;
        // Alpha 0: a delta carries no alpha, and Color's default 1 would accumulate into it.
        var dColor = new Color(color?.Num("r") ?? 0f, color?.Num("g") ?? 0f, color?.Num("b") ?? 0f, 0f);
        float runTime = ev.Data.Num("run_time") ?? 0f;

        if (instant || runTime <= 0f)
        {
            light.RangeMin += dMin;
            light.RangeMax += dMax;
            light.Color += dColor;
            light.TweenLeft = 0f;
        }
        else
        {
            light.MinRate = dMin / runTime;
            light.MaxRate = dMax / runTime;
            light.ColorRate = dColor / runTime;
            light.TweenLeft = runTime;
        }
        return true;
    }

    // Advances light tweens and, as the set's owner, submits every active light and commits the
    // frame. Per frame, because hosts move (a muzzle flash rides its turret). A contributor only
    // tweens here and registers Submit, which the owner's Commit calls. At dt 0, a paused
    // frame's call, no tween, fire flicker or burst age moves. The owner then re-fades and
    // re-ranks every submission against the cameras where they stand now.
    internal void Tick(float dt)
    {
        if (_worldLights() is not { } lights)
            return;
        foreach (var light in _lights.Values)
        {
            if (light.TweenLeft > 0f)
            {
                float step = Mathf.Min(dt, light.TweenLeft);
                light.RangeMin += light.MinRate * step;
                light.RangeMax += light.MaxRate * step;
                light.Color += light.ColorRate * step;
                light.TweenLeft -= step;
            }
            if (light.Active)
            {
                light.FlashAge += dt;
                light.WidestMin = Mathf.Max(light.WidestMin, light.RangeMin);
                light.WidestMax = Mathf.Max(light.WidestMax, light.RangeMax);
            }
        }
        if (_contributesOnly())
        {
            lights.AddSource(_submit ??= Submit);
            return;
        }
        // The step goes in so the enhanced burst lights age on this tick's sim clock. A wall clock
        // of their own would drift from it.
        lights.Begin(dt);
        Submit(lights);
        lights.Commit(_viewers());
        if (_debugMotions())
            lights.LogOnce();
    }

    /// <summary>The crash rig's respawn: forgets every declared light, matching
    /// <see cref="SoundChannel.Reset"/>'s disposition for sound emitters.</summary>
    internal void Reset() => _lights.Clear();

    /// <summary>A definition's end switches its light off (FUN_004eba60), keeping the entry for a
    /// later LIGHT_STATE to switch on again.</summary>
    internal void SwitchOff(string name, Node3D? anchor)
    {
        if (_lights.TryGetValue((name, anchor), out var light))
        {
            light.Active = false;
            light.TweenLeft = 0f;
        }
    }

    /// <summary>The light half of `TearDownResourcesOf`: the lights the stopped definition's own
    /// table names at this anchor are forgotten.
    /// ⚠ Never every light at the anchor. Definitions share one, and FUN_004eba60 walks only the
    /// stopped definition's table, as <see cref="SoundChannel.DiscardFor"/> does for sounds.</summary>
    internal void DiscardFor(IReadOnlyCollection<string> names, Node3D? anchor)
    {
        foreach (var key in _lights.Keys.Where(k => k.Anchor == anchor && names.Contains(k.Name)).ToList())
            _lights.Remove(key);
    }

    /// <summary>A pool checkout: every light a reused copy declared is forgotten, whichever
    /// definition declared it, since the original clones a fresh light per call.</summary>
    internal void DiscardFor(Node3D? anchor) => DiscardAllExcept(anchor, Array.Empty<string>());

    /// <summary>Forgets every light at the anchor but the names in <paramref name="keep"/>, which
    /// a definition still playing there owns.</summary>
    internal void DiscardAllExcept(Node3D? anchor, IEnumerable<string> keep)
    {
        foreach (var key in _lights.Keys.Where(k => k.Anchor == anchor && !keep.Contains(k.Name)).ToList())
            _lights.Remove(key);
    }

    // Every active light at its host's current world pose. Reduce Flashing keeps a gun hit's dark and
    // swells a flash over its own length.
    private void Submit(WorldLights lights)
    {
        bool reduced = ReduceFlashingSetting.Active;
        foreach (var light in _lights.Values)
        {
            // A ramp can take the authored range below zero and back, which would cut a swell on its way.
            bool soft = reduced && light.FlashLength > 0f;
            float rangeMin = soft ? light.WidestMin : light.RangeMin, rangeMax = soft ? light.WidestMax : light.RangeMax;
            if (!light.Active || light.Replaced || rangeMax <= 0f || (light.GunHit && reduced))
                continue;
            float swell = soft ? ReduceFlashingSetting.Swell(light.FlashAge, light.FlashLength) : 1f;
            if (swell <= 0f)
                continue;
            // ⚠ A light inside a deactivated subtree is off. A building's destroyed variant must
            // not keep lighting the ground through its healthy twin, and a retired burst copy
            // must not keep lighting its last site.
            if (light.Host is not { } host || !GodotObject.IsInstanceValid(host))
                continue;
            // A swell that has begun runs out all the same: an AP burst hides its cracks near the top of it.
            if (!host.IsVisibleInTree() && !(soft && light.FlashLit))
                continue;
            light.FlashLit = true;
            lights.Add(host.GlobalTransform * light.Offset, light.Color, rangeMin, rangeMax, (light.Ambient + light.Diffuse) * swell);
        }
    }
}
