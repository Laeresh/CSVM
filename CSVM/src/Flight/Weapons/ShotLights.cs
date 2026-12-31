using System;
using System.Collections.Generic;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>The light a shot throws, for the <see cref="ProjectilePool"/> that owns it. The muzzle flash is pooled omnis,
/// or one frame of the per-vertex point term. Under Enhanced each round in flight carries a light too. Decode:
/// docs/formats/weapon-effects.md, "Muzzle flashes".</summary>
internal sealed class ShotLights
{
    /// <summary>The far range of a gun round's Enhanced light in flight, m. A TUNE.</summary>
    public const float TracerGlowFar = 14f;

    /// <summary>How far, m, a gun round flies ahead of its shooter before its Enhanced light switches on.
    /// ⚠ Keep it past <see cref="TracerGlowFar"/> times the clouds' <c>point_reach</c> (42 m). Nearer,
    /// the round lights the cloud round the shooter, which then flickers at the gun's rate.</summary>
    public const float TracerGlowStart = 45f;

    // The muzzle light flash (muzzle_burst's `testfp`) as pooled OmniLight3Ds: the first-person
    // pair in enhanced mode, and every flash with no point term bound. The data deactivates them on
    // the next event tick, so a flash lives ~2 frames here.
    private const int MaxMuzzleLights = 8;
    private const float MuzzleLightLife = 0.03f;   // s
    private const float MuzzleLightEnergy = 2.5f;  // TUNE: no def carries energy; Godot's omni needs one

    // ---- the Enhanced in-flight lights (AddRound, #368), one TUNE block ----

    // Near and far ranges in metres, the scalar on the colour, and the rank in the set. Each rank
    // sits under an authored lamp's 1, so a burst of fire never takes a beacon's slot.
    private const float TracerGlowNear = 2f;
    private const float TracerGlowScalar = 0.6f;
    private const float TracerGlowRank = 0.3f;
    private const float RocketGlowNear = 4f;
    private const float RocketGlowFar = 30f;
    private const float RocketGlowScalar = 1.2f;
    private const float RocketGlowRank = 0.5f;

    // An ordnance round at or under this speed has no motor to light: the rear flash, released at 1 m/s.
    private const float RocketGlowMinSpeed = 1f;

    // muzzle_burst's 1stperson_lts pair, bigmuzzle_lt then muzzle_lt, verbatim: the AT_NODE offset
    // on the effects root, the near/far range and the colour. Neither authors ambient or diffuse, so
    // each adds its colour at weight 1 (docs/org/vertexLighting.md, "Point lights").
    private static readonly (Vector3 At, float Near, float Far, Color Color)[] FirstPersonLights =
    {
        (new Vector3(11f, -1f, -5f), 13.5f, 21.25f, new Color(0.88f, 0.78f, 0.36f)),
        (new Vector3(-11f, -1f, -5f), 12.9f, 18.25f, new Color(0.93f, 0.78f, 0.36f)),
    };

    // muzzle_burst's 3rdperson_lts variants, verbatim, at the effects root itself. ⚠ Do not roll the far
    // range inside the pair. A LIGHT_STATE RANGE is a falloff, and a roll cuts the reach by up to a third.
    private static readonly (float Near, float Far, Color Color)[] ThirdPersonLights =
    {
        (1.0f, 2.0f, new Color(0.88f, 0.78f, 0.36f)),
        (1.25f, 3.25f, new Color(0.93f, 0.78f, 0.36f)),
        (2.0f, 3.75f, new Color(0.93f, 0.78f, 0.36f)),
    };

    // Enhanced only (#368): each gun round's light in flight, index-parallel to the tracer textures. Each
    // is the bright core of that ammo's streak texture, measured in C1, so light and streak match.
    private static readonly Color[] TracerGlow =
    {
        new(1f, 1f, 0.57f), new(0.84f, 0.54f, 0.9f), new(1f, 0.49f, 0.49f), new(1f, 1f, 0.92f),
    };

    // TUNE (#368): a rocket motor's light in flight, a deep red-orange.
    private static readonly Color RocketGlow = new(1f, 0.35f, 0.15f);

    // The pool as a node, which the omnis hang under, and its random stream.
    private readonly Node3D _pool;
    private readonly RandomNumberGenerator _rng;

    // Pooled muzzle-light flashes: real OmniLight3Ds, reused round-robin.
    private readonly List<LightFlash> _lights = new();

    // The shot lights waiting for, or inside, their one drawn frame of the world set's point term
    // (SubmitPointFlashes). Empty unless Bind was called.
    private readonly List<PointFlash> _pointFlashes = new();

    // The Enhanced third-person shot lights, the same way, for the aircraft's own set.
    private readonly List<PointFlash> _aircraftFlashes = new();

    // The aircraft set's stand-in viewers when the pool has none.
    private readonly List<Vector3> _flashViewers = new();

    private WorldLights? _pointLights;         // the session's point set, null until Bind
    private WorldLights? _aircraftLights;      // the Enhanced aircraft's set, made by Bind
    private int _muzzleLightLogs;

    public ShotLights(Node3D pool, RandomNumberGenerator rng)
    {
        _pool = pool;
        _rng = rng;
    }

    /// <summary><see cref="ProjectilePool.FirstPersonView"/>.</summary>
    public Func<bool>? FirstPersonView { get; set; }

    /// <summary>The aircraft's own set, committed each drawn frame; null until <see cref="Bind"/>.</summary>
    public WorldLights? AircraftLights => _aircraftLights;

    /// <summary>Submits the Enhanced light of one round in flight, <paramref name="ahead"/> metres out from its shooter.
    /// The original lights no round.</summary>
    public static void AddRound(WorldLights lights, WeaponDef weapon, int tracer, Vector3 at, float ahead)
    {
        if (weapon.IsRocket)
        {
            // Fades in over the light's own reach, so a slow flak rocket does not flood the gun it leaves.
            if (ahead > 0f)
                lights.Add(at, RocketGlow, RocketGlowNear, RocketGlowFar, RocketGlowScalar * Math.Min(ahead / RocketGlowFar, 1f), RocketGlowRank);
        }
        else if (ahead >= TracerGlowStart)
        {
            lights.Add(at, TracerGlow[tracer], TracerGlowNear, TracerGlowFar, TracerGlowScalar, TracerGlowRank);
        }
    }

    /// <summary>Whether a round carries a light at all: no bomb does, and no ordnance without a motor.</summary>
    public static bool Glows(WeaponDef weapon) =>
        !weapon.IsBomb && !(weapon.IsRocket && weapon.Velocity is <= RocketGlowMinSpeed);

    /// <summary>Routes the shot lights into the per-vertex point term rather than an
    /// <see cref="OmniLight3D"/>. In original mode both muzzle_burst branches join
    /// <paramref name="lights"/>, the session's set. In Enhanced mode the third-person flash joins
    /// the aircraft's own <see cref="WorldLights.ForAircraft"/> set, which only they read.</summary>
    public void Bind(WorldLights lights)
    {
        _pointLights = lights;
        _aircraftLights ??= WorldLights.ForAircraft();
        lights.AddSource(SubmitWorldFlashes);
    }

    /// <summary>The muzzle flashes lit this frame, as world position, range, colour and energy.
    /// A second world drawing the cockpit interior (<see cref="CockpitOverlay"/>) has no view of
    /// these nodes and mirrors them from this list instead. The position is resolved off the firing
    /// muzzle at the moment of the call, never read back off the pooled light. The caller is a
    /// pilot's own frame callback, which runs before this pool places them.</summary>
    public IEnumerable<(Vector3 Position, float Range, Color Color, float Energy)> Active()
    {
        foreach (var l in _lights)
        {
            if (l.InUse && l.Light.Visible)
            {
                var at = MuzzleFrame(l, out var world) ? world : l.Light.GlobalPosition;
                yield return (at, l.Light.OmniRange, l.Light.LightColor, l.Light.LightEnergy);
            }
        }
    }

    /// <summary>The shot lights the world set's point term holds now: world position, near and far
    /// range and colour. Diagnostics for the suite; the shaders read the packed set.</summary>
    public IEnumerable<(Vector3 Position, float Near, float Far, Color Color)> PendingWorld() =>
        Pending(_pointFlashes);

    /// <summary>The same for the Enhanced aircraft's own set.</summary>
    public IEnumerable<(Vector3 Position, float Near, float Far, Color Color)> PendingAircraft() =>
        Pending(_aircraftFlashes);

    /// <summary>The dynamic muzzle-light flash, the <c>muzzle_burst</c> def's <c>testfp</c> branch. A first-person view
    /// takes the two big <c>1stperson_lts</c> lights, otherwise one of the three small <c>3rdperson_lts</c> variants.
    /// The first sits at <paramref name="root"/>, the displaced effects root in the muzzle's frame, the second at <paramref name="local"/>.
    /// ⚠ Do not send the third-person flash to an omni when a point set is bound. Its N.L leaves a plane whose guns sit
    /// behind edge-on surfaces unlit (docs/formats/weapon-effects.md).</summary>
    public void Flash(Transform3D muzzle, Node3D? anchor, Vector3 root, Vector3 local)
    {
        // A pre-tree volley (the weapon lab engages while still building) has no world transform to
        // place a light in. Skip the flash rather than set GlobalPosition out of tree.
        if (!_pool.IsInsideTree() || ReduceFlashingSetting.Active)
            return;
        if (FirstPersonView?.Invoke() == true)
        {
            // In original mode the pair is the point term, which is what lights the unshaded
            // cockpit interior; an omni reaches nothing there (docs/formats/weapon-effects.md).
            bool pointTerm = _pointLights != null && !GraphicsMode.Enhanced;
            foreach (var (at, near, far, tint) in FirstPersonLights)
            {
                if (pointTerm)
                    QueuePointFlash(_pointFlashes, muzzle, anchor, root + at, near, far, tint);
                else
                    EmitLight(muzzle, anchor, root + at, near, far, tint);
            }
            return;
        }
        // The def's 3rdperson_lts variants: RANDOM_WEIGHT 0.333 / 0.333 / else, each its own pair.
        float roll = _rng.Randf();
        var pick = roll < 0.333f ? ThirdPersonLights[0]
            : roll < 0.667f ? ThirdPersonLights[1] : ThirdPersonLights[2];
        // The original adds it to every lit vertex in reach with no N.L, which an omni cannot do.
        if (_pointLights == null)
            EmitLight(muzzle, anchor, local, pick.Near, pick.Far, pick.Color);
        else
            QueuePointFlash(GraphicsMode.Enhanced ? _aircraftFlashes : _pointFlashes, muzzle, anchor,
                local, pick.Near, pick.Far, pick.Color);
    }

    /// <summary>Re-places every anchored muzzle light on the DRAWN pose of the node that fired it, as the pool does each
    /// frame for the flash quads. A light left where it was lit hangs in world space, and at 100 m/s the aeroplane is
    /// metres past it before it goes out.</summary>
    public void PlaceAnchored()
    {
        foreach (var l in _lights)
        {
            if (!l.InUse || !MuzzleFrame(l, out var want))
                continue;
            l.Frames++;
            l.Light.GlobalPosition = want;
        }
    }

    /// <summary>Commits the aircraft set for the positions <paramref name="players"/> answers. It has no world runtime to
    /// commit it, so the pool does, once <see cref="PlaceAnchored"/> has run. Committed in either mode, so a switch to
    /// original zeroes its count.</summary>
    public void CommitAircraft(Func<IReadOnlyList<Vector3>>? players)
    {
        if (_aircraftLights == null)
            return;
        _aircraftLights.Begin();
        SubmitPointFlashes(_aircraftFlashes, _aircraftLights);
        var viewers = players?.Invoke();
        if (viewers is not { Count: > 0 })
        {
            // With no viewer seam (a suite's pool) each flash is its own viewer, so none fades.
            _flashViewers.Clear();
            foreach (var f in Pending(_aircraftFlashes))
                _flashViewers.Add(f.Position);
            viewers = _flashViewers;
        }
        _aircraftLights.Commit(viewers);
    }

    /// <summary>One sim step of the lit omnis, which go out after their life.</summary>
    public void Age(float dt)
    {
        foreach (var l in _lights)
        {
            if (!l.InUse)
                continue;
            l.Age += dt;
            if (l.Age >= MuzzleLightLife)
            {
                l.InUse = false;
                l.Light.Visible = false;
                // ⚠ Never difference the light against the muzzle here. This runs on the simulation
                // step and the light was placed on the drawn pose (docs/verification.md). Two
                // breadcrumbs per session give the metres the expiring light rode with the muzzle.
                if (_muzzleLightLogs < 2 && l.Frames > 0 && (GameClock.Current?.Time ?? 0.0) >= 2.0
                    && MuzzleFrame(l, out var at))
                {
                    _muzzleLightLogs++;
                    Log.Info("weapons", $"muzzle light: {l.Frames} drawn frame(s), rode the muzzle over {l.LitAt.DistanceTo(at):0.00} m of flight");
                }
                l.Anchor = null;
            }
        }
    }

    /// <summary>Puts every light out and drops the ones waiting for their frame.</summary>
    public void Clear()
    {
        foreach (var l in _lights)
        {
            l.InUse = false;
            l.Light.Visible = false;
            l.Anchor = null;
        }
        _pointFlashes.Clear();
        _aircraftFlashes.Clear();
    }

    /// <summary>Zeroes the aircraft set's count, so the next world draws none of this one's flashes.</summary>
    public void Close() => _aircraftLights?.Dispose();

    /// <summary>Where <paramref name="local"/> in <paramref name="anchor"/>'s frame lies now. False when the anchor is gone or
    /// out of the tree.</summary>
    internal static bool AnchorPoint(Node3D? anchor, Vector3 local, out Vector3 world)
    {
        world = Vector3.Zero;
        if (anchor is null || !GodotObject.IsInstanceValid(anchor) || !anchor.IsInsideTree())
            return false;
        var xf = anchor.GlobalTransform;
        world = xf.Origin + (xf.Basis.Orthonormalized() * local);
        return true;
    }

    // Where a flash's anchor puts it right now. False when it carries no anchor, or when the node
    // that fired it has been freed or unparented mid-flash. The light then stays where it last
    // stood for its remaining frames, rather than snapping to the world origin.
    private static bool MuzzleFrame(LightFlash flash, out Vector3 world) =>
        AnchorPoint(flash.Anchor, flash.Local, out world);

    // Lights one pooled OmniLight3D at the given offset in the muzzle frame for MuzzleLightLife.
    // It takes the near/far pair the way every world lamp does (WorldLights.OmniRange). An anchor
    // keeps it in place while the flash lives. A volley past MaxMuzzleLights drops the flash.
    private void EmitLight(Transform3D muzzle, Node3D? anchor, Vector3 local, float near, float far, Color color)
    {
        LightFlash? slot = null;
        foreach (var l in _lights)
        {
            if (!l.InUse)
            {
                slot = l;
                break;
            }
        }
        if (slot == null)
        {
            if (_lights.Count >= MaxMuzzleLights)
                return;
            slot = new LightFlash
            {
                Light = new OmniLight3D
                {
                    ShadowEnabled = false,
                    LightEnergy = MuzzleLightEnergy,
                    OmniAttenuation = WorldLights.OmniAttenuation,
                    Visible = false,
                },
            };
            _pool.AddChild(slot.Light);
            _lights.Add(slot);
        }
        slot.Light.OmniRange = WorldLights.OmniRange(near, far);
        slot.Light.LightColor = color;
        slot.Light.GlobalPosition = muzzle.Origin + (muzzle.Basis.Orthonormalized() * local);
        slot.Light.Visible = true;
        slot.Age = 0f;
        slot.InUse = true;
        slot.Anchor = anchor;
        slot.Local = local;
        slot.LitAt = slot.Light.GlobalPosition;
        slot.Frames = 0;
    }

    // Holds one shot light for a point term. Drops it when the list is already full, which is more
    // than the shader can draw in one frame anyway.
    private void QueuePointFlash(List<PointFlash> flashes, Transform3D muzzle, Node3D? anchor, Vector3 local,
        float near, float far, Color color)
    {
        if (flashes.Count >= WorldLights.MaxActive)
            return;
        flashes.Add(new PointFlash
        {
            Anchor = anchor,
            Local = local,
            At = muzzle.Origin + (muzzle.Basis.Orthonormalized() * local),
            Near = near,
            Far = far,
            Color = color,
        });
    }

    // The world set's per-commit call (Bind registers it as a source).
    private void SubmitWorldFlashes(WorldLights lights) => SubmitPointFlashes(_pointFlashes, lights);

    // A point set's per-commit call. Each light is submitted through the one rendered frame of its
    // first commit, then dropped. The def's INACTIVE on the next event tick leaves it lit for one
    // drawn frame. It rides its firing node the way the omni flashes do. The frame is the sim
    // clock's step count where a session runs one, so a paused frame's re-commit keeps it lit.
    private void SubmitPointFlashes(List<PointFlash> flashes, WorldLights lights)
    {
        ulong frame = GameClock.Current is { } clock ? (ulong)clock.Frame : Engine.GetProcessFrames();
        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            var f = flashes[i];
            if (f.Frame is { } lit && lit != frame)
            {
                flashes.RemoveAt(i);
                continue;
            }
            f.Frame = frame;
            lights.Add(AnchorPoint(f.Anchor, f.Local, out var at) ? at : f.At, f.Color, f.Near, f.Far);
        }
    }

    private IEnumerable<(Vector3 Position, float Near, float Far, Color Color)> Pending(List<PointFlash> flashes)
    {
        foreach (var f in flashes)
            yield return (AnchorPoint(f.Anchor, f.Local, out var at) ? at : f.At, f.Near, f.Far, f.Color);
    }

    // One pooled muzzle-light flash: a real OmniLight3D shown for a couple of frames per shot.
    private sealed class LightFlash
    {
        public OmniLight3D Light = null!;
        public float Age;
        public bool InUse;
        public Node3D? Anchor;  // the node that fired: Local resolves against it every drawn frame,
                                // so the flash rides the aeroplane. Null leaves the light in world
                                // space, which is right only for a muzzle with no node behind it
        public Vector3 Local;   // the light's placement in the anchor's own frame
        public Vector3 LitAt;   // where the muzzle stood when it was lit, for the placement breadcrumb
        public int Frames;      // drawn frames this flash has lived, for the placement breadcrumb
    }

    // One first-person muzzle light held for the point term (SubmitPointFlashes).
    private sealed class PointFlash
    {
        public Node3D? Anchor;  // the node that fired, resolved at each commit like LightFlash's
        public Vector3 Local;   // the light's placement in the anchor's own frame
        public Vector3 At;      // where it was lit, used when the anchor is gone
        public float Near, Far; // the authored range pair, weight 1 inside Near and 0 past Far
        public Color Color;
        public ulong? Frame;    // the frame of its first commit (SubmitPointFlashes); null until then
    }
}
