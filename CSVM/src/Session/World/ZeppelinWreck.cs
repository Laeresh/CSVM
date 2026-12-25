using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// A killed hull of our own (<see cref="ZeppelinDef.Burns"/>) from its kill to its rest. The end that lost its gas bags drops
/// first. Some seconds on, the hull's back breaks at a joint between two sections, and its halves part. The wreck strikes the
/// ground, lies down along it half by half, and burns there. It sheds the model's loose pieces on the way.
/// <see cref="ZeppelinRuntime"/> steps it and spreads the fire from gas bag to gas bag. Every number comes from the hull and
/// the clock, so each peer sees the same fall.
/// </summary>
internal sealed class ZeppelinWreck
{
    // TUNE. The fall's gain a second and its top speed (m/s2, m/s).
    private const float FallAccel = 1.2f, FallSpeed = 22f;

    // TUNE. The steepest attitude, reached where every lost gas bag lies at one end, and how fast the hull tips (rad/s2, rad/s).
    private const float TipRad = 0.5f, TipAccel = 0.012f, TipRate = 0.09f;

    // TUNE. When the back breaks, how far its halves droop in the air, and the bend that stays in the wreck (rad).
    private const float BreakSeconds = 7f, DroopRad = 0.24f, KinkRad = 0.09f, DroopAccel = 0.03f;

    // TUNE. A grounded wreck's skid (m/s2), how fast its halves fall over (rad/s2, rad/s) and how fast its cars crush (m/s).
    private const float SkidBrake = 6f, SettleAccel = 0.04f, SettleRate = 0.16f, CrushSpeed = 4f;

    // TUNE. How deep a wreck lies, in shares of its envelope's depth: burnt girders give way on land, and the sea takes more.
    private const float LandDepth = 0.8f, SeaDepth = 0.4f;

    // A hull that meets no ground is switched off after this long: at once where the build gives none, else as it leaves the map.
    private const float LostSeconds = 45f, MissedSeconds = 180f;

    // How long a burnt section's own fire stays strong. ZeppelinRigger.Cool counts no further than its glow.
    private const float RekindleSeconds = 12f;

    // TUNE. What does not burn away is charred this dark by this long after the kill.
    private const float CharShade = 0.8f, CharSeconds = 14f;

    // A wreck on broken ground stops settling after this long.
    private const float SettleSeconds = 40f;

    // Where along each half its keel meets the ground: the ends taper.
    private const float EndShare = 0.8f;

    // How far either side of its keel a grounded wreck's heel is probed.
    private const float HeelReach = 22f;

    // One loose piece is shed this often. It falls no faster than PieceFall and is aloft PieceSeconds at most.
    private const float ShedSeconds = 1f, PieceFall = 30f, PieceSeconds = 40f;

    // The places along the keel that blow up and burn as the hull strikes, and the seconds between two of them.
    private const int Strikes = 5;
    private const float StrikeEvery = 0.35f;

    private readonly Node3D _host;
    private readonly ZeppelinMotion _motion;
    private readonly AnimRuntime? _runtime;
    private readonly List<(Node3D Section, float From, float To)> _sections;
    private readonly float _bow, _stern, _keel, _belly, _beam, _tip;
    private readonly float? _joint;
    private readonly List<(Node3D Part, Transform3D Still)> _aft = new();
    private readonly List<(float At, string Effect, float Along, bool Rides)> _due = new();
    private readonly List<(Node3D Piece, Vector3 Velocity, Vector3 Axis, float Life)> _pieces = new();
    private readonly Queue<Node3D> _loose;
    private readonly List<MeshInstance3D> _charred;
    private object? _fallSound;
    private float _seconds, _sinceShed, _turn, _fold, _foldTurn, _kink, _roll, _depth, _down;
    private bool _broken, _sea;
    private int _shed;

    /// <summary>Starts the fall of <paramref name="host"/>, which <paramref name="motion"/> flew. <paramref name="dead"/> holds
    /// the sections shot dead and the seconds since. <paramref name="last"/> is the one whose death killed it.</summary>
    public ZeppelinWreck(Node3D host, ZeppelinMotion motion, AnimRuntime? runtime, IReadOnlyDictionary<Node3D, float> dead, Node3D? last)
    {
        (_host, _motion, _runtime) = (host, motion, runtime);
        _sections = ZeppelinRigger.Sections(host);
        var solid = Parts().Where(p => p.Visible && !Straddles(p) && !p.Name.ToString().StartsWith("fins", StringComparison.Ordinal))
            .Concat(host.GetChildren().OfType<Node3D>().Where(p => p.Name == ZeppelinRigger.FixedPart)).Select(p => ZeppelinRigger.Box(p, host)).ToList();
        var canvas = _sections.Select(s => ZeppelinRigger.Box(s.Section, host)).ToList();
        _keel = _depth = -solid.Min(b => b.Position.Y);
        _belly = canvas.Count > 0 ? -canvas.Min(b => b.Position.Y) : _keel;
        _beam = canvas.Count > 0 ? canvas.Max(b => b.End.X) : _keel;
        _bow = canvas.Count > 0 ? canvas.Min(b => b.Position.Z) : solid.Min(b => b.Position.Z);
        _stern = canvas.Count > 0 ? canvas.Max(b => b.End.Z) : solid.Max(b => b.End.Z);

        // Which end is the heavier, from -1 at the bow to 1 at the stern, by where the lost gas bags lie.
        float half = Mathf.Max(1f, (_stern - _bow) / 2f);
        float heavy = _sections.Where(s => dead.ContainsKey(s.Section)).Select(s => (s.From + s.To) / 2f / half).DefaultIfEmpty(0f).Average();
        _tip = TipRad * MathF.Tanh(2.5f * heavy);

        // The back breaks near the middle, on the side of the last section to burn.
        float fire = _sections.Where(s => s.Section == last).Select(s => (s.From + s.To) / 2f).FirstOrDefault();
        if (_sections.Count > 1)
            _joint = _sections.Skip(1).Select(s => s.From).MinBy(z => Mathf.Abs(z) + (0.4f * Mathf.Abs(z - fire)));
        _loose = new Queue<Node3D>(host.GetChildren().OfType<Node3D>().Where(n => AnimRuntime.NameOf(n).StartsWith("debris", StringComparison.Ordinal)));

        _charred = Parts().Where(p => !p.Name.ToString().StartsWith("envelope", StringComparison.Ordinal))
            .SelectMany(p => p.FindChildren("*", nameof(MeshInstance3D), true, false).Append(p)).OfType<MeshInstance3D>().ToList();

        // A section whose fire has died down catches again, so the whole hull falls in flames.
        foreach (var (section, from, to) in _sections.Where(s => dead.GetValueOrDefault(s.Section) > RekindleSeconds))
        {
            _due.Add((0f, GeneratedEffects.HullFire, (from + to) / 2f, true));
            _due.Add((0f, GeneratedEffects.HullSmoke, (from + to) / 2f, true));
        }

        if (runtime?.Sounds is { } sounds && sounds.Create(ZeppelinRuntime.FallSound, loop: true) is { } fall)
        {
            sounds.Attach(fall, host);
            sounds.SetActive(fall, true);
            _fallSound = fall;
        }
    }

    /// <summary>The wreck lies still.</summary>
    public bool Rested { get; private set; }

    // The aft half's turn about the joint, on the keel, which holds while the back opens.
    private Transform3D Bend
    {
        get
        {
            if (!_broken || _joint is not { } joint)
                return Transform3D.Identity;
            var turn = new Basis(Vector3.Up, _kink) * new Basis(Vector3.Right, _fold);
            var pin = new Vector3(0f, -_belly, joint);
            return new Transform3D(turn, pin - (turn * pin));
        }
    }

    /// <summary>One step of the fall. <paramref name="ground"/> is the height under a world point, null in a build that gives none,
    /// and <paramref name="water"/> whether that is water.</summary>
    public void Step(float dt, Func<Vector3, float>? ground, Func<Vector3, bool>? water)
    {
        if (_seconds < CharSeconds)
        {
            foreach (var mesh in _charred.Where(GodotObject.IsInstanceValid))
                mesh.SetInstanceShaderParameter(SceneBuilder.TintParam, new Color(0.03f, 0.027f, 0.025f, CharShade * _seconds / CharSeconds));
        }

        _seconds += dt;
        Burst();
        StepPieces(dt, ground);
        if (Rested)
            return;
        if (!_broken && _joint is { } joint && (_seconds >= BreakSeconds || _down > 0f))
            Break(joint);

        float yaw = _motion.YawRad, pitch = _motion.PitchRad, speed = _motion.Speed;
        var ahead = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
        var at = _motion.Position;
        if (_down == 0f)
        {
            speed *= MathF.Max(0f, 1f - (0.2f * dt));
            _turn = MathF.Min(TipRate, _turn + (TipAccel * dt));
            pitch = Mathf.MoveToward(pitch, _tip, _turn * dt);
            if (_broken)
                Fold(DroopRad, KinkRad, DroopAccel, dt);
            at += ((ahead * speed) + (Vector3.Down * MathF.Min(FallSpeed, FallAccel * _seconds))) * dt;
            if (ground != null)
            {
                var (rise, touch) = Clear(at, yaw, pitch, ground);
                if (rise >= 0f)
                {
                    at.Y += rise;
                    Strike(at, touch, water);
                }
            }

            if (_down == 0f && _seconds >= (ground == null ? LostSeconds : MissedSeconds))
            {
                AnimRuntime.SetSubtreeActive(_host, false);
                Hush();
                Rested = true;
            }
        }
        else
        {
            // Its first end down, the wreck skids to a stop, and each half falls over until it lies along the ground.
            _down += dt;
            _turn = MathF.Min(SettleRate, _turn + (SettleAccel * dt));
            speed = Mathf.MoveToward(speed, 0f, SkidBrake * dt);
            at += ahead * speed * dt;
            float middle = _joint ?? 0f, bow = ground!(at - (ahead * _bow * EndShare)), waist = ground(at - (ahead * middle)), stern = ground(at - (ahead * _stern * EndShare));
            float fore = MathF.Atan2(bow - waist, middle - (_bow * EndShare)), aft = MathF.Atan2(waist - stern, (_stern * EndShare) - middle);
            if (!_broken)
                fore = aft = MathF.Atan2(bow - stern, (_stern - _bow) * EndShare);
            pitch = Mathf.MoveToward(pitch, fore, _turn * dt);
            if (_broken)
                Fold(aft - fore, KinkRad, SettleAccel, dt);
            var beam = new Vector3(ahead.Z, 0f, -ahead.X) * HeelReach;
            float heel = MathF.Atan2(ground(at + beam) - ground(at - beam), 2f * HeelReach);
            _roll = Mathf.MoveToward(_roll, heel, SettleRate * 0.4f * dt);
            float lies = _belly * (_sea ? SeaDepth : LandDepth);
            _depth = Mathf.MoveToward(_depth, lies, CrushSpeed * dt);
            float fallen = at.Y - (FallSpeed * dt);
            at.Y += Clear(at, yaw, pitch, ground).Rise;
            at.Y = MathF.Max(at.Y, fallen);
            bool still = speed == 0f && _depth == lies && at.Y > fallen && Mathf.IsEqualApprox(pitch, fore) && Mathf.IsEqualApprox(_roll, heel) && (!_broken || Mathf.IsEqualApprox(_fold, aft - fore));
            if (still || _down > SettleSeconds)
            {
                Rested = true;
                Log.Info("flight", $"zep: '{AnimRuntime.NameOf(_host)}' lies at ({at.X:0},{at.Y:0},{at.Z:0}), pitch {Mathf.RadToDeg(pitch):0.0}, its back {(_broken ? Log.Format($"broken at {_joint:0} m, bent {Mathf.RadToDeg(_fold):0.0}") : "whole")}, after {_seconds:0.0} s");
            }
        }

        _motion.Follow(at, yaw, pitch, speed);
        _host.GlobalTransform = Pose(at, yaw, pitch);
        RenderPoses.Record(_host);
        foreach (var (part, rest) in _aft.Where(a => GodotObject.IsInstanceValid(a.Part)))
        {
            part.Transform = Bend * rest;
            RenderPoses.Record(part);
        }
    }

    // Whether a part runs the whole length of the hull, so the break cuts it in two.
    private static bool Straddles(Node3D part) => part.Name.ToString() is ZeppelinRigger.FixedPart or "mid" or "mid_deck" or "far";

    private IEnumerable<Node3D> Parts() => _host.GetChildren().OfType<Node3D>()
        .Where(p => p.Name.ToString() is var name && name != ZeppelinRigger.WiresPart && !name.StartsWith("debris", StringComparison.Ordinal))
        .Where(p => p is MeshInstance3D { Mesh: not null } || p.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Any(m => m.Mesh != null));

    private Transform3D Pose(Vector3 at, float yaw, float pitch) => new(Basis.FromEuler(new Vector3(pitch, yaw, 0f)) * new Basis(Vector3.Back, _roll), at);

    // How far the keel stands under the ground at its worst place, below nought while it is clear, and where along the hull that is.
    private (float Rise, float Along) Clear(Vector3 at, float yaw, float pitch, Func<Vector3, float> ground)
    {
        var pose = Pose(at, yaw, pitch);
        var ahead = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
        return new[] { _bow * EndShare, _joint ?? 0f, _stern * EndShare }
            .Select(z => (Rise: ground(at - (ahead * z)) - (pose * (z > (_joint ?? 0f) ? Bend : Transform3D.Identity) * new Vector3(0f, -_depth, z)).Y, Along: z)).MaxBy(c => c.Rise);
    }

    private void Fold(float fold, float kink, float accel, float dt)
    {
        _foldTurn = MathF.Min(SettleRate, _foldTurn + (accel * dt));
        _fold = Mathf.MoveToward(_fold, fold, _foldTurn * dt);
        _kink = Mathf.MoveToward(_kink, kink, _foldTurn * 0.4f * dt);
    }

    // The back breaks: what runs the hull's whole length is cut at the joint, and everything astern of it turns about it.
    private void Break(float joint)
    {
        _broken = true;
        foreach (var part in Parts().ToList())
        {
            if (!Straddles(part))
            {
                if (ZeppelinRigger.Box(part, _host).GetCenter().Z > joint)
                    _aft.Add((part, part.Transform));
                continue;
            }

            foreach (var mesh in part.FindChildren("*", nameof(MeshInstance3D), true, false).Append(part).OfType<MeshInstance3D>().Where(m => m.Mesh != null && m.IsVisibleInTree()).ToList())
            {
                if (Cut(mesh, joint) is { } half)
                    _aft.Add((half, half.Transform));
            }

            // Its hulls would stay in the air where the aft half was.
            foreach (var shape in part.FindChildren("*", nameof(CollisionShape3D), true, false).OfType<CollisionShape3D>())
                shape.Disabled = true;
        }

        if (_host.FindChild(ZeppelinRigger.WiresPart, recursive: false, owned: false) is Node3D wires)
            AnimRuntime.SetSubtreeActive(wires, false);
        Play(GeneratedEffects.GasBlast, joint, true);
        _runtime?.Sounds?.PlayOneShot(ZeppelinRigger.MetalBends[Random.Shared.Next(ZeppelinRigger.MetalBends.Length)], _host.GlobalTransform * new Vector3(0f, 0f, joint), Random.Shared, host: _host);
        Log.Info("flight", $"zep: '{AnimRuntime.NameOf(_host)}' breaks its back {joint:0} m along, {_aft.Count} part(s) astern of it");
    }

    // Leaves mesh its triangles ahead of the joint and returns the rest as a mesh of its own under the hull. Null where it has none.
    private MeshInstance3D? Cut(MeshInstance3D mesh, float joint)
    {
        var within = _host.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
        ArrayMesh fore = new(), aft = new();
        for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
        {
            var arrays = mesh.Mesh.SurfaceGetArrays(surface);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (index.Length == 0)
                index = Enumerable.Range(0, points.Length).ToArray();
            var sides = index.Chunk(3).ToLookup(t => (within * ((points[t[0]] + points[t[1]] + points[t[2]]) / 3f)).Z > joint);
            foreach (var (half, astern) in new[] { (fore, false), (aft, true) })
            {
                if (!sides.Contains(astern))
                    continue;
                arrays[(int)Mesh.ArrayType.Index] = sides[astern].SelectMany(t => t).ToArray();
                half.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: mesh.Mesh is ArrayMesh whole ? whole.SurfaceGetFormat(surface) : 0);
                half.SurfaceSetMaterial(half.GetSurfaceCount() - 1, mesh.GetActiveMaterial(surface));
            }
        }

        if (aft.GetSurfaceCount() == 0)
            return null;
        var piece = new MeshInstance3D
        {
            Name = mesh.Name + "_aft",
            Mesh = aft,
            CustomAabb = mesh.CustomAabb,
            VisibilityRangeBegin = mesh.VisibilityRangeBegin,
            VisibilityRangeEnd = mesh.VisibilityRangeEnd,
            Layers = mesh.Layers,
        };
        _host.AddChild(piece);
        piece.Transform = within;
        for (int surface = 0; surface < mesh.GetSurfaceOverrideMaterialCount(); surface++)
            mesh.SetSurfaceOverrideMaterial(surface, null);
        mesh.Mesh = fore;
        _charred.Add(piece);
        return piece;
    }

    // The keel meets the ground: a chain of explosions runs from there along the hull, over dust and lasting fires, or spray and steam.
    private void Strike(Vector3 at, float touch, Func<Vector3, bool>? water)
    {
        (_down, _turn, _foldTurn) = (float.Epsilon, 0f, 0f);
        _sea = water?.Invoke(at) == true;
        Hush();
        if (_runtime?.Sounds is { } sounds && (_sea || sounds.AddShipped(ZeppelinRuntime.CrashSound, ZeppelinRuntime.CrashFile, ZeppelinRuntime.FallSound)))
            sounds.PlayOneShot(_sea ? ZeppelinRuntime.SplashSound : ZeppelinRuntime.CrashSound, at, Random.Shared, host: _host);
        var places = Enumerable.Range(0, Strikes).Select(i => Mathf.Lerp(_bow, _stern, (i + 0.5f) / Strikes)).OrderBy(z => Mathf.Abs(z - touch)).ToList();
        for (int i = 0; i < Strikes; i++)
        {
            float when = _seconds + (i * StrikeEvery);
            _due.Add((when, _sea ? GeneratedEffects.WreckSpray : GeneratedEffects.WreckDust, places[i], false));
            if (!_sea || i == 0)
                _due.Add((when, GeneratedEffects.GasBlast, places[i], false));
            _due.Add((when + 0.4f, _sea ? GeneratedEffects.WreckSteam : GeneratedEffects.WreckFire, places[i], true));
            if (i % 2 == 0 && !(_sea && i > 0))
                _due.Add((when + 0.8f, GeneratedEffects.WreckSmoke, places[i], true));
        }
    }

    private void Hush()
    {
        if (_fallSound != null)
            _runtime?.Sounds?.SetActive(_fallSound, false);
        _fallSound = null;
    }

    private void Burst()
    {
        foreach (var (_, effect, along, rides) in _due.Where(d => d.At <= _seconds).ToList())
            Play(effect, along, rides);
        _due.RemoveAll(d => d.At <= _seconds);
    }

    // Plays an effect of ours on the hull that far along it, at the keel once it is down. One that rides moves with its section.
    private void Play(string effect, float along, bool rides)
    {
        var half = along > (_joint ?? float.MaxValue) ? Bend : Transform3D.Identity;
        var at = _host.GlobalTransform * (half * new Vector3(0f, _down > 0f ? -_belly * 0.6f : _belly * 0.4f, along));
        var site = _sections.Count > 0 ? _sections.MinBy(s => Mathf.Abs(((s.From + s.To) / 2f) - along)).Section : _host;
        _runtime?.ExternalEffect?.Invoke(effect, at, rides ? site : null, rides);
    }

    // The hull sheds its model's loose pieces one after another. Each tumbles down, burning, and lies where it meets the ground.
    private void StepPieces(float dt, Func<Vector3, float>? ground)
    {
        _sinceShed += dt;
        if (_loose.Count > 0 && _sinceShed >= ShedSeconds && !Rested && _host.GetParent() is { } world)
        {
            _sinceShed = 0f;
            var piece = _loose.Dequeue();
            int n = _shed++;
            float side = n % 2 == 0 ? 1f : -1f;

            // Spread along the hull and to either flank by the piece's turn, so a rerun sheds alike.
            var from = _host.GlobalTransform * new Vector3(side * _beam * 0.8f, 10f, Mathf.Lerp(_bow, _stern, (n * 0.37f) % 1f));
            _host.RemoveChild(piece);
            world.AddChild(piece);
            piece.GlobalTransform = new Transform3D(_host.GlobalBasis, from);
            AnimRuntime.SetSubtreeActive(piece, true);
            _runtime?.ExternalEffect?.Invoke(GeneratedEffects.SmallFire, from, piece, true);
            var thrown = (_host.GlobalBasis.X.Normalized() * side * 8f) + (Vector3.Up * 4f);
            _pieces.Add((piece, thrown, new Vector3(0.7f, 0.3f, 0.5f * ((n % 3) - 1)).Normalized(), 0f));
        }

        for (int i = _pieces.Count - 1; i >= 0; i--)
        {
            var (piece, velocity, axis, life) = _pieces[i];
            velocity.Y = MathF.Max(velocity.Y - (9.8f * dt), -PieceFall);
            var at = piece.GlobalPosition + (velocity * dt);
            float? floor = ground?.Invoke(at);
            bool lies = floor is { } y && at.Y <= y + 1f;
            piece.GlobalTransform = new Transform3D(piece.GlobalBasis.Rotated(axis, lies ? 0f : 0.8f * dt), lies ? at with { Y = floor!.Value + 1f } : at);
            RenderPoses.Record(piece);
            if (lies)
            {
                _pieces.RemoveAt(i);
            }
            else if (life > PieceSeconds)
            {
                // No ground met (a build with no ground probe): the piece is taken away.
                _pieces.RemoveAt(i);
                piece.QueueFree();
            }
            else
            {
                _pieces[i] = (piece, velocity, axis, life + dt);
            }
        }
    }
}
