using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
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
    internal const string ShaderCode = """
        shader_type spatial;
        render_mode blend_premul_alpha, unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        FACADE_INCLUDE

        uniform sampler2D tex_a : filter_linear_mipmap, repeat_disable;
        uniform sampler2D tex_b : filter_linear_mipmap, repeat_disable;
        uniform sampler2D tex_motion : filter_linear, repeat_disable;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        // Per puff: age in bake seconds, width in metres, roll, and its take from 1, negative where mirrored.
        varying flat vec4 v_puff;
        // Its fire, its alpha and how near the eye is to it.
        varying flat vec3 v_gain;
        varying flat vec3 v_sun;
        VEIL_DECL

        const vec2 GRID = vec2(8.0, 8.0);
        const float TAKES = 3.0;
        const float LAST = 63.0;
        // bake.py's: the seconds baked, the exponent frames are spaced by, and what a full motion texel means.
        const float LIFE = 3.6;
        const float EARLY = 1.6;
        const float REACH = 0.0135;
        const vec3 SOOT = vec3(0.073, 0.064, 0.059);
        const float SUN_GAIN = 2.2;
        const float SKY_GAIN = 1.25;

        // The zone's authored light at half its colour, at the level its ground is lit with. The level is tuned per
        // zone and the authored one is not: the night city's is a day's. The tuned colours are for grass and rock.
        vec3 lit(vec3 authored, float level) {
            return mix(vec3(1.0), authored / max(dot(authored, vec3(0.2126, 0.7152, 0.0722)), 1e-3), 0.5) * level;
        }

        void vertex() {
            v_puff = INSTANCE_CUSTOM;
            float width = v_puff.y;
            vec3 centre = MODEL_MATRIX[3].xyz;
            // Upright in the world, never in the camera, so the smoke does not roll with a banking view.
            mat3 face = csky_facade_spherical(centre, CAMERA_POSITION_WORLD);
            vec3 right = face[0] * cos(v_puff.z) + face[1] * sin(v_puff.z);
            vec3 up = cross(face[2], right);
            v_sun = vec3(dot(csky_sun_dir, right) * sign(v_puff.w), dot(csky_sun_dir, up), dot(csky_sun_dir, face[2]));
            v_gain = vec3(COLOR.rg, smoothstep(width * 0.3, width, length(CAMERA_POSITION_WORLD - centre)));
            // The cloud band's gate, puff by puff: a trail can fall through the band (ZoneGate.PointLayers).
            uint layers = COLOR.b < 0.5 ? 1u : COLOR.b < 1.5 ? BELOW_BAND : ABOVE_BAND;
            VERTEX = (CAMERA_VISIBLE_LAYERS & layers) == 0u ? vec3(0.0) : (right * VERTEX.x + up * VERTEX.y) * width;
            VEIL_SET
        }

        vec2 tile(float frame, vec2 q) {
            q = clamp(q, vec2(0.004), vec2(0.996));
            return (vec2(mod(frame, GRID.x), floor(frame / GRID.x) + (abs(v_puff.w) - 1.0) * GRID.y) + q) / vec2(GRID.x, GRID.y * TAKES);
        }

        void fragment() {
            float age = v_puff.x;
            float at = pow(clamp(age / LIFE, 0.0, 1.0), 1.0 / EARLY) * LAST;
            float i0 = floor(at);
            float i1 = min(i0 + 1.0, LAST);
            float k = at - i0;
            vec2 q = vec2(v_puff.w > 0.0 ? UV.x : 1.0 - UV.x, UV.y);
            vec2 dx = dFdx(q) / vec2(GRID.x, GRID.y * TAKES);
            vec2 dy = dFdy(q) / vec2(GRID.x, GRID.y * TAKES);
            // Each frame is pulled along its own motion toward the moment between the two.
            vec2 m0 = (texture(tex_motion, tile(i0, q)).rg - vec2(0.50196)) * 2.0 * REACH;
            vec2 m1 = (texture(tex_motion, tile(i1, q)).rg - vec2(0.50196)) * 2.0 * REACH;
            vec2 u0 = tile(i0, q - m0 * k);
            vec2 u1 = tile(i1, q + m1 * (1.0 - k));
            vec4 a = mix(textureGrad(tex_a, u0, dx, dy), textureGrad(tex_a, u1, dx, dy), k);
            vec4 b = mix(textureGrad(tex_b, u0, dx, dy), textureGrad(tex_b, u1, dx, dy), k);

            vec3 w = v_sun * v_sun;
            float sun = w.x * (v_sun.x > 0.0 ? a.r : b.r) + w.y * (v_sun.y > 0.0 ? a.g : b.g) + w.z * (v_sun.z > 0.0 ? b.b : a.b);
            float sky = a.g * 0.45 + (a.r + b.r + b.b) * 0.15 + b.g * 0.1;
            vec3 smoke = SOOT * (lit(csky_sun_diffuse_rgb, csky_vegetation_sun.y) * sun * SUN_GAIN + lit(csky_sun_ambient_rgb, csky_vegetation_sun.x) * sky * SKY_GAIN);
            // The gas still hot inside glows through its creases: the blurred heat fills them.
            float glow = v_gain.r;
            float wide = textureLod(tex_b, mix(u0, u1, step(0.5, k)), 4.0).a;
            float young = 1.0 - smoothstep(0.3, 0.62, age);
            float burning = 1.0 - smoothstep(0.6, 1.4, age);
            float heat = mix(b.a * b.a, wide * wide, mix(0.4 + 0.25 * burning, 0.85, young));
            // What is not burning yet does not show while the flame is all there is.
            a.a *= mix(1.0, smoothstep(0.02, 0.22, heat), young * glow);
            vec3 fire = glow * vec3(pow(heat, 1.05) * 3.9, pow(heat, 1.75) * 2.3, pow(heat, 3.0) * 0.6) * smoothstep(0.0, 0.5, a.a) * (1.0 + 0.5 * young + 0.7 * burning);
            smoke *= (0.2 + 0.8 * a.a * a.a) * (1.0 - 0.85 * glow * smoothstep(0.02, 0.35, heat));
            smoke += SOOT * glow * vec3(1.0, 0.30, 0.06) * sqrt(heat) * 0.35;

            vec4 scene = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_texture, SCREEN_UV).r, 1.0);
            float soft = clamp((VERTEX.z - scene.z / scene.w) / (v_puff.y * 0.1) + 0.35, 0.0, 1.0);
            vec2 rim = smoothstep(vec2(0.0), vec2(0.08), UV) * smoothstep(vec2(0.0), vec2(0.08), vec2(1.0) - UV);
            float fade = v_gain.g * v_gain.b * rim.x * rim.y * soft * v_veil * (1.0 - smoothstep(0.8, 1.0, age / LIFE));
            float fog = csky_fog_amount((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD);
            smoke = mix(smoke, csky_fog_color_at(CAMERA_POSITION_WORLD), fog);
            ALBEDO = (smoke * a.a + fire * (1.0 - fog)) * fade;
            ALPHA = a.a * fade;
        }
        """;

    private const string Folder = "res://data/air_blast";

    // The seconds baked, as in the shader.
    private const float BakeSeconds = 3.6f;

    // How many blasts of each size burn at once before the oldest is taken for the next. One death calls one of the
    // first size and three of the second.
    private const int BigFires = 4, SmallFires = 9;

    // Trails that burn at once before one more set of sprites is built in flight.
    private const int WarmTrails = 4;

    // A blast after the first is a piece going up, this large against the plane.
    private const float SmallBlast = 0.6f;

    // Each take's box in metres, as bake.py's TAKES have it.
    private static readonly float[] TakeWidths = { 38f, 46f, 40f };

    // Read once per process: the pictures are the same for every session.
    private static (Texture2D A, Texture2D B, Texture2D Motion)? _pictures;
    private static Shader? _shader;

    private readonly List<Smoke> _smokes = new();
    private readonly Stack<Puffer[]> _trailFires = new();
    private readonly RandomNumberGenerator _rng = new() { Seed = Rng.SeedFor(Rng.AirBlast) };

    // Not the session's: a switch to Original would leave our sprites in that one.
    private readonly TextureArchive _textures = new(TextureSet.Empty);
    private EffectAmbience _ambience = null!;
    private Action<Vector3> _light = null!;
    private Puffer[][] _bigFires = null!, _smallFires = null!;
    private int _bigs, _smalls, _take;

    /// <summary>Gets the puffs of smoke alive now.</summary>
    public int PuffCount => _smokes.Sum(s => s.Count);

    /// <summary>Gets how many blasts it has drawn.</summary>
    public int BlastCount => _bigs + _smalls;

    /// <summary>Builds the session's blasts under <paramref name="worldRoot"/> with their first draw behind the load screen.
    /// <paramref name="light"/> lights what stands round a blast.</summary>
    public static AirBlasts Attach(Node3D worldRoot, EffectAmbience ambience, Action<Vector3> light)
    {
        _pictures ??= ReadPictures();
        var blasts = new AirBlasts { Name = "air_blasts", _ambience = ambience, _light = light };
        GeneratedModels.AddTextures(blasts._textures, GeneratedEffects.Stems);
        worldRoot.AddChild(blasts);
        blasts._bigFires = blasts.Pool(BigFires, 1f);
        blasts._smallFires = blasts.Pool(SmallFires, SmallBlast);
        for (int i = 0; i < WarmTrails; i++)
            blasts._trailFires.Push(blasts.Fires(GeneratedEffects.AirTrail(), sustained: true));
        // One puff of no size, so the shader compiles now and not at the first kill.
        blasts.SmokeOf(blasts).Add(new Puff { Take = 1, Life = 0.5f });
        return blasts;
    }

    public override void _ExitTree() => _textures.Dispose();

    public override void _Process(double delta)
    {
        using var _ = ProcessSiteCost.Enter(ProcessSite.Puffers);
        float dt = GameClock.Current?.FrameDt ?? (float)delta;
        foreach (var smoke in _smokes)
            smoke.Step(dt, _ambience);
    }

    /// <summary>The smoke shader's text. One text serves the flat view and a headset, since its pose never reads the camera's basis.</summary>
    internal static string Code() => ShaderCode
        .Replace("FACADE_INCLUDE", StereoFacing.Include, StringComparison.Ordinal)
        .Replace("VEIL_DECL", MultiMeshEmitterRenderer.VeilDecl, StringComparison.Ordinal)
        .Replace("VEIL_SET", MultiMeshEmitterRenderer.VeilSet, StringComparison.Ordinal)
        .Replace("BELOW_BAND", $"{ZoneGate.PointLayers(1)}u", StringComparison.Ordinal)
        .Replace("ABOVE_BAND", $"{ZoneGate.PointLayers(2)}u", StringComparison.Ordinal);

    /// <summary>One blast at <paramref name="at"/> of a plane flying at <paramref name="velocity"/>. The
    /// <paramref name="first"/> of a death is the plane's own, each later one a piece's.</summary>
    internal void Blast(AirDeath death, Vector3 at, Vector3 velocity, bool first)
    {
        var fires = first ? _bigFires[_bigs++ % BigFires] : _smallFires[_smalls++ % SmallFires];
        // The flash is the first of them, and a large white one is what Reduce Flashing is for.
        for (int i = ReduceFlashingSetting.Active ? 1 : 0; i < fires.Length; i++)
            fires[i].Burst(at);
        _light(at);
        float scale = first ? 1f : SmallBlast;
        int take = _take++ % TakeWidths.Length;
        float wide = TakeWidths[take] * scale * 1.2f;
        // The bake drifts to the right of its picture, so it is mirrored where the plane flew to the left.
        bool left = _ambience.HasCamera && velocity.Dot(_ambience.Viewers[0].Forward.Cross(Vector3.Up)) < 0f;
        SmokeOf(death).Add(new Puff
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

    /// <summary>One puff of a trail at <paramref name="at"/>, thrown off something moving at <paramref name="speed"/>. The
    /// <paramref name="wreck"/>'s is large, a piece's goes by the <paramref name="size"/> of the original's sprite.</summary>
    internal void Trail(AirDeath death, Vector3 at, Vector3 speed, bool wreck, float size)
    {
        var stray = new Vector3(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f));
        float s = _rng.RandfRange(0.7f, 1.35f);
        int take = _rng.RandiRange(1, TakeWidths.Length);
        SmokeOf(death).Add(new Puff
        {
            Pos = at + (stray * (wreck ? 0.6f : 0.25f)),
            Vel = (speed * (wreck ? 0.22f : 0.12f)) + (stray * (wreck ? 3f : 1.5f)) + (Vector3.Up * 1.5f),
            Drag = 2.2f,
            First = (wreck ? 6f : 1.6f * size) * s,
            Last = (wreck ? 10f : 3.8f * size) * s,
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
    internal float NextStep(bool wreck) => (wreck ? 1.5f : 1.1f) * _rng.RandfRange(0.6f, 1.4f);

    /// <summary>A burning trail's sprites, to hand back through <see cref="Return"/>.</summary>
    internal Puffer[] TakeTrailFires() => _trailFires.TryPop(out var fires) ? fires : Fires(GeneratedEffects.AirTrail(), sustained: true);

    /// <summary>Ends a trail's sprites. The ones alive burn out where they are, whoever takes the set next.</summary>
    internal void Return(Puffer[] fires)
    {
        foreach (var fire in fires)
            fire.Stop();
        _trailFires.Push(fires);
    }

    private static (Texture2D A, Texture2D B, Texture2D Motion) ReadPictures()
    {
        static Image Read(string name, bool mips)
        {
            var image = new Image();
            if (image.LoadWebpFromBuffer(FileAccess.GetFileAsBytes($"{Folder}/{name}.webp.bin")) != Error.Ok)
                throw new InvalidOperationException($"no readable {Folder}/{name}.webp.bin");
            if (mips)
                image.GenerateMipmaps();
            return image;
        }

        var a = Task.Run(() => Read("smoke_a", mips: true));
        var b = Task.Run(() => Read("smoke_b", mips: true));
        return (TextureUpload.CreateColor(a.Result), TextureUpload.CreateColor(b.Result), TextureUpload.Create(Read("smoke_mv", mips: false)));
    }

    private Puffer[][] Pool(int count, float scale) =>
        Enumerable.Range(0, count).Select(_ => Fires(GeneratedEffects.AirBlast(scale), sustained: false)).ToArray();

    private Puffer[] Fires(IEnumerable<PufferState> states, bool sustained)
    {
        var fires = states.Select(s => Puffer.Create(s, _textures, 0.05f, sustained, ambience: _ambience, stream: Rng.AirBlast)!).ToArray();
        foreach (var fire in fires)
            AddChild(fire);
        return fires;
    }

    // The smoke of one death, which is one draw list, so its puffs are sorted against each other. One that has cleared
    // serves the next death.
    private Smoke SmokeOf(object owner)
    {
        Smoke? free = null;
        foreach (var smoke in _smokes)
        {
            if (smoke.Death == owner)
                return smoke;
            if (smoke.Count == 0)
                free = smoke;
        }
        if (free == null)
        {
            AddChild(free = new Smoke());
            _smokes.Add(free);
        }
        free.Death = owner;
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
    }

    private sealed partial class Smoke : MultiMeshInstance3D
    {
        // A death's trails hold about 500 puffs at the break-up. Past this a new puff is dropped.
        private const int Most = 1024;

        // Floats per instance in the engine's buffer: a 3x4 transform, the colour, then the custom data.
        private const int Stride = 20;

        private readonly Puff[] _puffs = new Puff[Most];
        private readonly float[] _keys = new float[Most];
        private readonly int[] _order = new int[Most];
        private readonly float[] _buffer = new float[Most * Stride];
        private readonly ShaderMaterial _material;

        public Smoke()
        {
            _material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code() } };
            var (a, b, motion) = _pictures!.Value;
            _material.SetShaderParameter("tex_a", a);
            _material.SetShaderParameter("tex_b", b);
            _material.SetShaderParameter("tex_motion", motion);
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                UseColors = true,
                Mesh = new QuadMesh(),
                InstanceCount = Most,
                VisibleInstanceCount = 0,
            };
            // Never culled: a trail is hundreds of metres long, and puffs off the screen cost next to nothing.
            CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f);
            Layers = ZoneGate.PointLayers(-1) | ZoneGate.PointLayers(1) | ZoneGate.PointLayers(2);
            MaterialOverride = _material;
            CastShadow = ShadowCastingSetting.Off;
            // It sorts from its node, which Step stands on the farthest puff. A little further yet, and the fire that burns
            // in the smoke draws over it.
            SortingUseAabbCenter = false;
            SortingOffset = -20f;
            TopLevel = true;
        }

        public object? Death { get; set; }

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
            if (_material.RenderPriority != MultiMeshEmitterRenderer.DrawPriority)
                _material.RenderPriority = MultiMeshEmitterRenderer.DrawPriority;
            Multimesh.VisibleInstanceCount = Count;
            if (Count == 0)
                return;
            Array.Sort(_keys, _order, 0, Count);
            var origin = _puffs[_order[0]].Pos;
            GlobalTransform = new Transform3D(Basis.Identity, origin);
            for (int i = 0; i < Count; i++)
                Write(i * Stride, in _puffs[_order[i]], origin, ambience.BandMidpoint);
            Multimesh.Buffer = _buffer;
        }

        private void Write(int at, in Puff p, Vector3 origin, float? midpoint)
        {
            float t = p.Age / p.Life;
            var b = _buffer;
            b[at] = b[at + 5] = b[at + 10] = 1f;
            b[at + 3] = p.Pos.X - origin.X;
            b[at + 7] = p.Pos.Y - origin.Y;
            b[at + 11] = p.Pos.Z - origin.Z;
            b[at + 12] = p.Fire;
            b[at + 13] = p.Alpha * Mathf.SmoothStep(p.FadeFrom, p.FadeTo, p.Age);
            b[at + 14] = Mathf.Max(0, ZoneGate.PointZone(p.Pos.Y, midpoint));
            b[at + 16] = p.From + ((BakeSeconds - p.From) * t) + (p.Lead * (1f - Mathf.Exp(-p.Age / 0.05f)));
            b[at + 17] = Mathf.Lerp(p.First, p.Last, 1f - ((1f - t) * (1f - t)));
            b[at + 18] = p.Roll;
            b[at + 19] = p.Take;
        }
    }
}

/// <summary>One plane's way into <see cref="AirBlasts"/>: the emitter factory of its crash rig and the taker of that rig's
/// fireball calls. The destroy definition calls one in the instant of the kill. From there to the next respawn
/// the wreck's fire trail and the pieces' smoke are ours too. With no <see cref="AirBlasts"/> standing, which is
/// the faithful presentation, everything stays the original's, so a live graphics switch needs nothing here.
/// ⚠ The names alone do not say it: a damaged plane still flying burns from a puffer named as the wreck's.</summary>
internal sealed class AirDeath(IEmitterFactory real, Func<AirBlasts?> blasts) : IEmitterFactory
{
    // The original's names, off its destroy definitions: the fireball, the burning wreck's puffer, the pieces' puffers.
    private const string Fireball = "large_fireball", WreckPuffer = "lgpuffer", PiecePuffer = "squeezpuffer";

    private bool _dead;

    public IEmitter? Create(PufferState state, out string? miss)
    {
        var made = real.Create(state, out miss);
        bool wreck = state.Name.Equals(WreckPuffer, StringComparison.OrdinalIgnoreCase);
        return made != null && (wreck || state.Name.StartsWith(PiecePuffer, StringComparison.OrdinalIgnoreCase))
            ? new Trail(this, made, wreck, state.SizeMax) : made;
    }

    /// <summary>Takes a fireball the rig calls at <paramref name="at"/>. False leaves the call to the rig's own data.</summary>
    public bool Take(string name, Vector3 at, Vector3 velocity)
    {
        if (!name.Equals(Fireball, StringComparison.OrdinalIgnoreCase))
            return false;
        bool first = !_dead;
        _dead = true;
        if (Blasts() is not { } ours)
            return false;
        ours.Blast(this, at, velocity, first);
        return true;
    }

    private AirBlasts? Blasts() => blasts();

    // One trail: the original's emitter, or ours along the same path for as long as the data runs it.
    private sealed class Trail(AirDeath death, IEmitter real, bool wreck, float size) : IEmitter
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
                _fires = wreck ? ours.TakeTrailFires() : null;
            }
            foreach (var fire in _fires ?? Array.Empty<Puffer>())
                fire.Emit(worldPos, worldBasis, dt);
            var from = _from ?? worldPos;
            _from = worldPos;
            float moved = from.DistanceTo(worldPos);
            if (moved > Jump || moved <= 0f || dt <= 0f)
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
            death._dead = false;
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
