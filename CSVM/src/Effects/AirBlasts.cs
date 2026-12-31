using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>The enhanced presentation's planes blown up in the air: sprite fire inside baked smoke, and the smoke their
/// wreck and its pieces trail. One per session, built under <see cref="GraphicsMode.Enhanced"/> only, by
/// <c>WorldEffectsFactory</c>. An <see cref="AirDeath"/> per plane decides what comes here.
/// The smoke is a flipbook <c>data/air_blast/bake.py</c> simulates, lit from six sides by the zone's sun and sky.
/// ⚠ Every size, life and speed below is TUNE, judged at the controls (#495).</summary>
public sealed partial class AirBlasts : Node3D
{
    // How many blasts of each size burn at once before the oldest is taken for the next. One death calls one of the
    // first size and three of the second.
    private const int BigFires = 4, SmallFires = 14, TinyFires = 6;

    // Trails that burn at once before one more set of sprites is built in flight.
    private const int WarmTrails = 4;

    // A blast after the first is a piece going up, this large against the plane. A rocket's is as large. The last is the
    // small fireball's, a shell's or a dud's on a wall.
    private const float SmallBlast = 0.6f, TinyBlast = 0.3f;

    private const int CloudPuffs = 4;

    // Metres a fire sorts ahead of where it stands, about the radius of the smoke of a blast.
    private const float FireNearer = 20f;

    // The splashes and the pressure waves that stand at once. A sonic burst takes SonicWaves of them.
    private const int Splashes = 4, Waves = 12, SonicWaves = 3;

    // The last radius of a rocket's and of a torpedo's pressure wave, and the seconds each takes there.
    private const float RocketReach = 46f, RocketSeconds = 1f, TorpedoReach = 65f, TorpedoSeconds = 1.3f;

    // An armour-piercing rocket's and a sonic burst's. The waves of a sonic one follow each other, each a little smaller.
    // They stand round the point its light comes from, above the ring they stand in for.
    private const float PiercingReach = 18f, PiercingSeconds = 0.6f, PiercingLift = 2f;
    private const float SonicReach = 44f, SonicStep = 5f, SonicSeconds = 1.1f, SonicApart = 0.22f, SonicLift = 30f;

    // The data's ring of an armour-piercing rocket, whose definition also switches the burst's smoke and light off.
    private const string PiercingRing = "ap_cracks";

    // Each ring's own colour, and how strongly the wave shines in it.
    private static readonly Color PiercingGlow = new(0.85f, 1f, 0.35f, 0.6f), SonicGlow = new(0.35f, 0.95f, 1f, 0.6f);

    // Each take's box in metres, as bake.py's TAKES have it.
    private static readonly float[] TakeWidths = { 38f, 46f, 40f };

    private readonly List<Smoke> _smokes = new();
    private readonly Stack<Puffer[]> _trailFires = new();

    // The puffers standing in for the data's, by definition and name: what to build, null for none, and the sets built.
    private readonly Dictionary<(string Def, string Name), (IReadOnlyList<PufferState>? Ours, List<Puffer[]> Free)> _redrawn = new();
    private readonly Dictionary<Puffer, List<Puffer[]>> _lent = new();
    private readonly RandomNumberGenerator _rng = new() { Seed = Rng.SeedFor(Rng.AirBlast) };

    // Not the session's: a switch to Original would leave our sprites in that one.
    private readonly TextureArchive _textures = new(TextureSet.Empty);
    private EffectAmbience _ambience = null!;
    private Action<Vector3> _light = null!;
    private Func<Vector3, float> _surface = null!;
    private Puffer[][] _bigFires = null!, _smallFires = null!, _tinyFires = null!;
    private WaterSplash[] _splashes = null!;
    private BlastWave[] _waves = null!;
    private (MeshInstance3D Ring, uint Layers)[] _hidden = Array.Empty<(MeshInstance3D, uint)>();
    private int _bigs, _smalls, _tinies, _splashed, _waved, _take;

    /// <summary>Gets the puffs of smoke alive now.</summary>
    public int PuffCount => _smokes.Sum(s => s.Count);

    /// <summary>Gets how many blasts it has drawn.</summary>
    public int BlastCount => _bigs + _smalls + _tinies;

    /// <summary>Splashes thrown up so far.</summary>
    public int SplashCount => _splashed;

    /// <summary>Pressure waves sent out so far.</summary>
    public int WaveCount => _waved;

    /// <summary>Builds the session's blasts under <paramref name="worldRoot"/> with their first draw behind the load screen.
    /// <paramref name="light"/> lights what stands round a blast. The <paramref name="stage"/> holds the data's own effect
    /// models, whose armour-piercing ring draws nothing while these stand.</summary>
    public static AirBlasts Attach(Node3D worldRoot, EffectAmbience ambience, Action<Vector3> light, Func<Vector3, float> surface, Node? stage = null)
    {
        var blasts = new AirBlasts { Name = "air_blasts", _ambience = ambience, _light = light, _surface = surface };
        GeneratedModels.AddTextures(blasts._textures, GeneratedEffects.Stems.Concat(GeneratedEffects.SplashStems));
        blasts._hidden = stage == null ? blasts._hidden : stage.FindChildren(PiercingRing + "*", string.Empty, true, false)
            .SelectMany(ring => ring.FindChildren("*", nameof(MeshInstance3D), true, false).Prepend(ring)).OfType<MeshInstance3D>()
            .Distinct().Select(ring => (ring, ring.Layers)).ToArray();
        worldRoot.AddChild(blasts);
        blasts._bigFires = blasts.Pool(BigFires, 1f);
        blasts._smallFires = blasts.Pool(SmallFires, SmallBlast);
        blasts._tinyFires = blasts.Pool(TinyFires, TinyBlast);
        blasts._splashes = Enumerable.Range(0, Splashes).Select(_ => new WaterSplash(blasts.Fires(GeneratedEffects.Splash(), sustained: false), blasts._textures.Find(GeneratedEffects.Foam))).ToArray();
        foreach (var splash in blasts._splashes)
            blasts.AddChild(splash);
        blasts._waves = Enumerable.Range(0, Waves).Select(_ => new BlastWave()).ToArray();
        foreach (var wave in blasts._waves)
            blasts.AddChild(wave);
        for (int i = 0; i < WarmTrails; i++)
            blasts._trailFires.Push(blasts.Fires(GeneratedEffects.AirTrail(), sustained: true));
        // One puff of no size, so the shader compiles now and not at the first kill.
        blasts.SmokeOf(blasts).Add(new Puff { Take = 1, Life = 0.5f });
        return blasts;
    }

    public override void _EnterTree()
    {
        if (_ambience != EffectAmbience.Still)
            _ambience.SetRedraw(this);
        foreach (var (ring, _) in _hidden)
            ring.Layers = 0;
    }

    public override void _ExitTree()
    {
        if (_ambience.Redraw == this)
            _ambience.SetRedraw(null);
        foreach (var (ring, layers) in _hidden)
        {
            if (IsInstanceValid(ring))
                ring.Layers = layers;
        }

        _textures.Dispose();
    }

    public override void _Process(double delta)
    {
        using var _ = ProcessSiteCost.Enter(ProcessSite.Puffers);
        float dt = GameClock.Current?.FrameDt ?? (float)delta;
        foreach (var smoke in _smokes)
            smoke.Step(dt, _ambience);
        foreach (var splash in _splashes)
            splash.Step(dt);
        foreach (var wave in _waves)
            wave.Step(dt);
    }

    /// <summary>One blast at <paramref name="at"/> of a plane flying at <paramref name="velocity"/>. The
    /// <paramref name="first"/> of a death is the plane's own, each later one a piece's. One that
    /// <paramref name="lights"/> casts its light on what stands around it.</summary>
    internal void Blast(AirDeath death, Vector3 at, Vector3 velocity, bool first, bool lights)
    {
        if (lights)
            _light(at);
        Burst(death, at, velocity, first ? 1f : SmallBlast);
    }

    /// <summary>A weapon's call of <paramref name="name"/> at <paramref name="at"/>, false for one that is not ours. The
    /// caller lights it. ⚠ Buildings call the same two fireballs and the same ball of smoke, so ask for a weapon alone.</summary>
    internal bool Weapon(string name, Vector3 at, bool onWater = false)
    {
        if (name.Equals("large_fireball", StringComparison.OrdinalIgnoreCase))
            Burst(this, at, Vector3.Zero, SmallBlast);
        else if (name.Equals("small_fireball", StringComparison.OrdinalIgnoreCase))
            Burst(this, at, Vector3.Zero, TinyBlast);
        else if (name.Equals("large_black_smokeball", StringComparison.OrdinalIgnoreCase))
            Cloud(this, at);
        else if (name.Equals("huge_splash", StringComparison.OrdinalIgnoreCase))
            Splash(at);
        else if (name.Equals("call_he_ring1", StringComparison.OrdinalIgnoreCase))
            _waves[_waved++ % Waves].Start(at, RocketReach, RocketSeconds, onWater);
        else if (name.Equals("call_car_ring", StringComparison.OrdinalIgnoreCase))
            _waves[_waved++ % Waves].Start(at, TorpedoReach, TorpedoSeconds, onWater);
        else if (name.Equals("ring_down1", StringComparison.OrdinalIgnoreCase))
            Sonic(at + (Vector3.Up * SonicLift));
        else if (name.Equals("call_cracks", StringComparison.OrdinalIgnoreCase))
        {
            _waves[_waved++ % Waves].Start(at + (Vector3.Up * PiercingLift), PiercingReach, PiercingSeconds, false, PiercingGlow);
            // ⚠ The data's call runs too. It is what ends this burst's smoke and light, and its ring is hidden.
            return false;
        }

        // The rocket's ring on the ground, where the same wave runs along it, and the sonic burst's four rings that rise.
        else if (!name.Equals("call_he_ring", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("ring_up", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    /// <summary>The water something large throws up where it goes in near <paramref name="at"/>.</summary>
    internal void Splash(Vector3 at)
    {
        at.Y = _surface(at);
        _splashes[_splashed++ % Splashes].Start(at, _rng.RandfRange(-3.14f, 3.14f));
    }

    /// <summary>Ours to run in place of <paramref name="state"/>, to hand back through <see cref="Return"/>, or null where the
    /// data's own puffer stays (<see cref="RedrawnPuffers"/>).</summary>
    internal Puffer[]? Lend(PufferState state)
    {
        if (!_redrawn.TryGetValue((state.Def, state.Name), out var set))
            _redrawn[(state.Def, state.Name)] = set = (RedrawnPuffers.For(state), new());
        if (set.Ours == null)
            return null;
        // One that still burns out would draw a line from where it ran last.
        int at = set.Free.FindIndex(f => f.All(p => p.LiveCount == 0));
        if (at < 0)
        {
            var made = Fires(set.Ours, sustained: true);
            _lent[made[0]] = set.Free;
            return made;
        }
        var fires = set.Free[at];
        set.Free.RemoveAt(at);
        return fires;
    }

    /// <summary>One puff of a trail at <paramref name="at"/>, thrown off something moving at <paramref name="speed"/>. The
    /// <paramref name="size"/> is a wreck's against a whole plane, or for a piece (0) <paramref name="sprite"/> gives the original's.</summary>
    internal void Trail(AirDeath death, Vector3 at, Vector3 speed, float size, float sprite)
    {
        bool wreck = size > 0f;
        var stray = new Vector3(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f));
        float s = _rng.RandfRange(0.7f, 1.35f);
        int take = _rng.RandiRange(1, TakeWidths.Length);
        SmokeOf(death).Add(new Puff
        {
            Pos = at + (stray * (wreck ? 0.6f * size : 0.25f)),
            Vel = (speed * (wreck ? 0.22f : 0.12f)) + (stray * (wreck ? 3f : 1.5f)) + (Vector3.Up * 1.5f),
            Drag = 2.2f,
            First = (wreck ? 6f * size : 1.6f * sprite) * s,
            Last = (wreck ? 10f * size : 3.8f * sprite) * s,
            Life = (wreck ? 2.9f : 2.2f) * _rng.RandfRange(0.75f, 1.2f),
            From = wreck ? 0.8f : 0.75f,
            Roll = _rng.RandfRange(-3.14f, 3.14f),
            Take = _rng.Randf() < 0.5f ? take : -take,
            Fire = 0.35f,
            Alpha = wreck ? 0.7f : 0.8f,
            FadeTo = 0.2f,
        });
    }

    /// <summary>Metres to a trail's next puff. They are uneven, so the puffs never line up into a string of beads.</summary>
    internal float NextStep(float size) => (size > 0f ? 1.5f * MathF.Sqrt(size) : 1.1f) * _rng.RandfRange(0.6f, 1.4f);

    /// <summary>A burning trail's sprites, to hand back through <see cref="Return"/>.</summary>
    internal Puffer[] TakeTrailFires() => _trailFires.TryPop(out var fires) ? fires : Fires(GeneratedEffects.AirTrail(), sustained: true);

    /// <summary>Ends a trail's sprites. The ones alive burn out where they are, whoever takes the set next.</summary>
    internal void Return(Puffer[] fires)
    {
        foreach (var fire in fires)
            fire.Stop();
        if (_lent.TryGetValue(fires[0], out var free))
            free.Add(fires);
        else
            _trailFires.Push(fires);
    }

    private void Sonic(Vector3 at)
    {
        for (int i = 0; i < SonicWaves; i++)
            _waves[_waved++ % Waves].Start(at, SonicReach - (i * SonicStep), SonicSeconds, false, SonicGlow, i * SonicApart);
    }

    // One fireball and its smoke, scale times a plane's.
    private void Burst(object owner, Vector3 at, Vector3 velocity, float scale)
    {
        var fires = scale == 1f ? _bigFires[_bigs++ % BigFires] : scale == SmallBlast ? _smallFires[_smalls++ % SmallFires] : _tinyFires[_tinies++ % TinyFires];
        // The flash is the first of them, and a large white one is what Reduce Flashing is for.
        for (int i = ReduceFlashingSetting.Active ? 1 : 0; i < fires.Length; i++)
            fires[i].Burst(at);
        int take = _take++ % TakeWidths.Length;
        float wide = TakeWidths[take] * scale * 1.2f;
        // The bake drifts to the right of its picture, so it is mirrored where the plane flew to the left.
        bool left = _ambience.HasCamera && velocity.Dot(_ambience.Viewers[0].Forward.Cross(Vector3.Up)) < 0f;
        SmokeOf(owner).Add(new Puff
        {
            // The charge stands low and to the rear in the bake's box.
            Pos = at + (Vector3.Up * wide * 0.06f) + (new Vector3(velocity.X, 0f, velocity.Z).Normalized() * wide * 0.1f),
            First = wide,
            Last = wide,
            Life = 4.4f * Mathf.Sqrt(scale),
            Lead = 0.2f,
            Roll = _rng.RandfRange(-0.2f, 0.2f),
            Take = left ? -(take + 1) : take + 1,
            Fire = 0.3f,
            Alpha = 1f,
            Drag = 1.5f,
            FadeFrom = 0.22f,
            FadeTo = 0.6f,
        });
    }

    // A flak shell's ball of smoke, with little fire in it: a few puffs side by side, or it is too thin to be black.
    private void Cloud(object owner, Vector3 at)
    {
        var smoke = SmokeOf(owner);
        for (int i = 0; i < CloudPuffs; i++)
        {
            int take = _rng.RandiRange(1, TakeWidths.Length);
            float wide = _rng.RandfRange(24f, 32f);
            float turn = (i + _rng.Randf()) * Mathf.Tau / CloudPuffs;
            smoke.Add(new Puff
            {
                Pos = at + (new Vector3(Mathf.Cos(turn), _rng.RandfRange(-0.2f, 0.9f), Mathf.Sin(turn)) * 4.5f),
                Vel = new Vector3(Mathf.Cos(turn) * 2f, 1.5f, Mathf.Sin(turn) * 2f),
                Drag = 0.8f,
                First = wide * 0.6f,
                Last = wide * 1.3f,
                Life = _rng.RandfRange(6f, 8f),
                From = 0.15f,
                Lead = 0.3f,
                Roll = _rng.RandfRange(-3.14f, 3.14f),
                Take = _rng.Randf() < 0.5f ? take : -take,
                Fire = 0.25f,
                Alpha = 1f,
                Black = 0.7f,
                FadeTo = 0.08f,
            });
        }
    }

    private Puffer[][] Pool(int count, float scale) =>
        Enumerable.Range(0, count).Select(_ => Fires(GeneratedEffects.AirBlast(scale), sustained: false)).ToArray();

    private Puffer[] Fires(IEnumerable<PufferState> states, bool sustained)
    {
        var fires = states.Select(s => Puffer.Create(s, _textures, 0.05f, sustained, ambience: _ambience, stream: Rng.AirBlast)!).ToArray();
        foreach (var fire in fires)
        {
            AddChild(fire);
            // The fire draws over the smoke it burns in. ⚠ Never sort the smoke further back instead: the plants on the
            // ground under it would draw over it.
            if (fire.State.BakedFrom == null)
            {
                foreach (var draw in fire.GetChildren().OfType<GeometryInstance3D>())
                    draw.SortingOffset = FireNearer;
            }
        }
        return fires;
    }

    // The smoke of one death, which is one draw list, so its puffs are sorted against each other. One that has cleared
    // serves the next death.
    private Smoke SmokeOf(object owner)
    {
        Smoke? free = null;
        foreach (var smoke in _smokes)
        {
            if (smoke.Owner == owner)
                return smoke;
            if (smoke.Count == 0)
                free = smoke;
        }
        if (free == null)
        {
            var draw = new BakedSmoke(Smoke.Most);
            AddChild(draw);
            _smokes.Add(free = new Smoke(draw));
        }
        free.Owner = owner;
        return free;
    }

    // One billboard playing the bake. Its width goes from First to Last, From is the bake second it starts at. Lead is a
    // head start gained in the first few frames, since the bake opens slower than a blast looks.
    private struct Puff
    {
        public Vector3 Pos, Vel;
        public float Age, Life, First, Last, Lead, From, Roll, Fire, Alpha, Drag, FadeFrom, FadeTo;

        // From 1, negative where mirrored.
        public int Take;

        // How dark against soot, 0 for soot itself.
        public float Black;
    }

    // The puffs of one draw list, moved here and drawn there.
    private sealed class Smoke(BakedSmoke draw)
    {
        // A death's trails hold about 500 puffs at the break-up. Past this a new puff is dropped.
        public const int Most = 1024;

        private readonly Puff[] _puffs = new Puff[Most];
        private readonly float[] _keys = new float[Most];
        private readonly int[] _order = new int[Most];

        public object? Owner { get; set; }

        public int Count { get; private set; }

        public void Add(in Puff puff)
        {
            if (Count < Most)
                _puffs[Count++] = puff;
        }

        public void Step(float dt, EffectAmbience ambience)
        {
            if (Count == 0)
                return;
            // Pane 0 gives every pane its order, as it does for the sprites (Puffer.Advance).
            var eye = ambience.HasCamera ? ambience.Viewers[0].Position : Vector3.Zero;
            for (int i = 0; i < Count; i++)
            {
                ref var p = ref _puffs[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    _puffs[i--] = _puffs[--Count];
                    continue;
                }
                p.Vel = ((p.Vel - ambience.Wind) * Mathf.Exp(-p.Drag * dt)) + ambience.Wind;
                p.Pos += p.Vel * dt;
                _keys[i] = -p.Pos.DistanceSquaredTo(eye);
                _order[i] = i;
            }
            Array.Sort(_keys, _order, 0, Count);
            var origin = Count > 0 ? _puffs[_order[0]].Pos : Vector3.Zero;
            for (int i = 0; i < Count; i++)
            {
                ref var p = ref _puffs[_order[i]];
                float t = p.Age / p.Life;
                draw.Put(i, p.Pos - origin, p.From + ((BakedSmoke.Seconds - p.From) * t) + (p.Lead * (1f - Mathf.Exp(-p.Age / 0.05f))),
                    Mathf.Lerp(p.First, p.Last, 1f - ((1f - t) * (1f - t))), p.Roll, p.Take, p.Fire,
                    p.Alpha * Mathf.SmoothStep(p.FadeFrom, p.FadeTo, p.Age), ZoneGate.PointZone(p.Pos.Y, ambience.BandMidpoint), BakedSmoke.Soot * (1f - p.Black));
            }
            draw.Show(Count, origin);
        }
    }
}

/// <summary>One plane's way into <see cref="AirBlasts"/>: the emitter factory of its crash rig and the taker of that rig's
/// fireball calls. The wreck's fire trail and the pieces' smoke are ours too, until the next respawn. They start with the
/// first event of its <paramref name="destroy"/> definition, or the first fireball of a crash. With no <see cref="AirBlasts"/> standing,
/// which is the faithful presentation, everything stays the original's, so a live graphics switch needs nothing here.
/// The own plane's definition calls no fireball in the air, so ours comes with its break-up, once its pilot is out.
/// ⚠ The names alone do not say it: a damaged plane still flying burns from a puffer named as the wreck's.</summary>
internal sealed class AirDeath(IEmitterFactory real, string? destroy, bool breaksUp, Func<AirBlasts?> blasts, WorldSounds? sounds = null) : IEmitterFactory
{
    /// <summary>The original's splash of a plane.</summary>
    internal const string Splash = "plane_big_splash";

    // The original's definitions: the fireball, the ball of smoke and what the own plane throws at its break-up. Then the
    // fire a wreck and its pieces wear, the one the own plane wears until it breaks up, and the autogyro's.
    private const string Fireball = "large_fireball", SmokeBall = "large_black_smokeball", BreakUp = "call_pd_trails", WreckTrail = "large_firetrail",
        BurningTrail = "dense_firetrail", SputteringTrail = "sputter_firetrail", PieceTrails = "call_trailburst";

    // The own plane's four burning pieces, against the one hull another plane's wreck stays.
    private const float PieceSize = 0.55f;

    // A crash on the ground calls four fireballs on one spot within a second. Nearer than this to the last lit one, a
    // blast casts no light of its own, or their sum bleaches the hillside.
    private const float LightSpacing = 30f;

    private bool _dead, _blown;
    private Vector3 _lit;

    public IEmitter? Create(PufferState state, out string? miss)
    {
        var made = real.Create(state, out miss);
        if (made == null)
            return null;
        if (Same(state.Def, PieceTrails))
            return new Trail(this, made, 0f, state.SizeMax);
        if (Same(state.Def, WreckTrail))
            return new Trail(this, made, breaksUp ? PieceSize : 1f, 0f);
        // Its smoke comes with its fire, so its smoke puffer lays nothing.
        if (Same(state.Def, BurningTrail) || Same(state.Def, SputteringTrail))
            return new Trail(this, made, state.Name.StartsWith("fire", StringComparison.OrdinalIgnoreCase) ? 0.8f : 0f, 0f);
        return made;
    }

    /// <summary>Takes a call of <paramref name="name"/> the rig's <paramref name="caller"/> makes at <paramref name="at"/>.
    /// False leaves the call to the rig's own data.</summary>
    public bool Take(string? caller, string name, Vector3 at, Vector3 velocity)
    {
        bool fireball = Same(name, Fireball), breakUp = Same(name, BreakUp);
        _dead |= fireball || Same(caller, destroy);
        if (!(fireball || breakUp || Same(name, SmokeBall) || Same(name, Splash)) || Blasts() is not { } ours)
            return false;
        if (Same(name, Splash))
        {
            ours.Splash(at);
            // The definition not started carries its sound too. The own plane's audio plays that one itself, and hands no sounds in.
            sounds?.PlayOneShot("snd_exp_water_a", at, Random.Shared);
            return true;
        }
        if (!fireball && !breakUp)
            return ours.Weapon(name, at);
        bool lights = !_blown || at.DistanceTo(_lit) > LightSpacing;
        if (lights)
            _lit = at;
        ours.Blast(this, at, velocity, !_blown, lights);
        _blown = true;
        // The pieces it throws are the data's to fly.
        return fireball;
    }

    private static bool Same(string? a, string? b) => a != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private AirBlasts? Blasts() => blasts();

    // One trail: the original's emitter, or ours along the same path for as long as the data runs it. A wreck's is of that
    // size against a whole plane, 0 for a piece's, which goes by the size of the original's sprite. With neither it is bare.
    private sealed class Trail(AirDeath death, IEmitter real, float wreck, float size) : IEmitter
    {
        // Further than this in one step is a pooled piece moved to its next place, not a flight.
        private const float Jump = 50f;

        private AirBlasts? _on;
        private Puffer[]? _fires;
        private Vector3? _from;
        private float _owed;

        public int LiveCount => real.LiveCount;

        public bool IsValid => real.IsValid;

        public void SustainAt(Vector3 worldPos, Basis worldBasis, float dt)
        {
            var ours = death._dead ? death.Blasts() : null;
            if (_on != ours)
                End();
            if (ours == null)
            {
                real.SustainAt(worldPos, worldBasis, dt);
                return;
            }
            if (_on == null)
            {
                real.SustainEnd();
                _on = ours;
                _fires = wreck > 0f ? ours.TakeTrailFires() : null;
            }
            foreach (var fire in _fires ?? Array.Empty<Puffer>())
                fire.Emit(worldPos, worldBasis, dt);
            var from = _from ?? worldPos;
            _from = worldPos;
            float moved = from.DistanceTo(worldPos);
            if (moved > Jump || moved <= 0f || dt <= 0f || (wreck <= 0f && size <= 0f))
                return;
            var speed = (worldPos - from) / dt;
            for (_owed -= moved; _owed < 0f; _owed += ours.NextStep(wreck))
                ours.Trail(death, worldPos + ((from - worldPos) * Mathf.Min(-_owed / moved, 1f)), speed, wreck, size);
        }

        public void SustainEnd()
        {
            real.SustainEnd();
            End();
        }

        // A respawn, the only caller: the plane lives again.
        public void Clear()
        {
            SustainEnd();
            real.Clear();
            (death._dead, death._blown) = (false, false);
        }

        public void Destroy()
        {
            End();
            real.Destroy();
        }

        private void End()
        {
            if (_fires != null && GodotObject.IsInstanceValid(_on))
                _on!.Return(_fires);
            (_on, _fires, _from) = (null, null, null);
        }
    }
}
