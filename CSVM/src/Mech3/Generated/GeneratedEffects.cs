using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Our own explosion, fire, smoke and dust effects, which a generated model names in place of a chapter's
/// (<see cref="GeneratedModels.ModelEffects"/>). Each is a definition built in code over puffers that draw our own
/// sprites, so the world-effects runtime pools it as a chapter's. It runs its own length (<see cref="SecondsOf"/>).
/// The anchor roots go into a world's gamez through <see cref="Stage"/>, the definitions into the program that
/// runtime binds through <see cref="Extend"/>. A world with no anchor root binds nothing of ours.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedEffects.cs.
/// </summary>
public static class GeneratedEffects
{
    /// <summary>A death's fireball in four sizes: a flash, a hot core, the lumps that grow out of it and a shower
    /// of embers. The oil one rolls upward.</summary>
    public const string SmallBlast = "genfx_small_blast", HouseBlast = "genfx_house_blast", LargeBlast = "genfx_large_blast",
        OilBlast = "genfx_oil_blast";

    /// <summary>The fire on a wreck, strong at first and dying down. Oil burns tall and long, timber long and low
    /// under a rain of sparks.</summary>
    public const string SmallFire = "genfx_small_fire", HouseFire = "genfx_house_fire", LargeFire = "genfx_large_fire",
        OilFire = "genfx_oil_fire", TimberFire = "genfx_timber_fire";

    /// <summary>The smoke over a burning wreck: a first ball, a leaning column and the thin smoke after the fire.
    /// Oil smoke is black, timber smoke pale.</summary>
    public const string SmallSmoke = "genfx_small_smoke", HouseSmoke = "genfx_house_smoke", LargeSmoke = "genfx_large_smoke",
        OilSmoke = "genfx_oil_smoke", TimberSmoke = "genfx_timber_smoke";

    /// <summary>A gas bag of a zeppelin going up: a fireball that rolls upward, tall flames along its section, and the
    /// black smoke the hull trails.</summary>
    public const string GasBlast = "genfx_gas_blast", HullFire = "genfx_hull_fire", HullSmoke = "genfx_hull_smoke";

    /// <summary>A zeppelin's wreck where it came down: its long fire and its black column. A wreck in the water has pale
    /// steam in the fire's place. The dust or the spray is what its length throws up as it strikes.</summary>
    public const string WreckFire = "genfx_wreck_fire", WreckSmoke = "genfx_wreck_smoke", WreckSteam = "genfx_wreck_steam",
        WreckDust = "genfx_wreck_dust", WreckSpray = "genfx_wreck_spray";

    /// <summary>The dust a debris piece raises where it lands, and the ring of it a falling tower throws.</summary>
    public const string DebrisDust = "genfx_debris_dust", CollapseDust = "genfx_collapse_dust";

    /// <summary>One stretch of a standing smoke, a stack's and a smouldering heap's.
    /// <see cref="GeneratedModels"/> calls it again every <see cref="StandingEvery"/> seconds.</summary>
    public const string StackSmoke = "genfx_stack_smoke", HeapSmoke = "genfx_heap_smoke";

    /// <summary>Seconds a standing smoke emits per call. Its puffs live no longer, so two calls overlap.</summary>
    public const float StandingEvery = 8f;

    /// <summary>A running locomotive's stack: short dark puffs thrown up hard and left behind in the air as the engine
    /// moves on. Its caller rides it on the engine and calls it again every <see cref="TrainSmokeEvery"/> seconds while
    /// the engine runs, so it ends within that of a stop.</summary>
    public const string TrainSmoke = "genfx_train_smoke";

    /// <summary>TUNE. Seconds a locomotive's smoke emits per call.</summary>
    public const float TrainSmokeEvery = 1f;

    /// <summary>How many looks the baked smoke's renderer can give a particle: every take, mirroring and roll.</summary>
    internal const int BakedLooks = 96;

    /// <summary>The foam a splash leaves on the water, seen from above.</summary>
    internal const string Foam = Tex + "fx_foam";

    /// <summary>One name per look of the baked smoke.</summary>
    internal static readonly string[] Baked = Enumerable.Repeat("baked_smoke", BakedLooks).ToArray();

    /// <summary>The fireball flipbook's sprites, and the share of a particle's life each comes up at. Sprites born together
    /// then cool together, as one body.</summary>
    internal static readonly string[] Burst = Frames("fx_burst", 6);

    /// <inheritdoc cref="Burst"/>
    internal static readonly float[] BurstTimes = { 0f, 0.1f, 0.22f, 0.4f, 0.58f, 0.76f };

    // The gamez name a sprite file's stem draws under, the prefix GeneratedModels gives every texture of ours.
    private const string Tex = "pm_";

    // TUNE. The share of the world's wind a column drifts with. A chapter's gusts reach 10 m/s, which would lay a
    // column rising at 5 m/s on its side.
    private const float ColumnWind = 0.3f;

    // TUNE. A sprite fades out from this view depth to that one, so no quad fills the screen of a plane flying
    // through. The original culls its explosions inside 70 m instead (docs/formats/effects.md, NEAR_FADE).
    private static readonly (float From, float To) Near = (40f, 12f);

    // TUNE. Where smoke fades out with distance. A column reads from 1.5 km and is gone by 3.2 km.
    private static readonly (float From, float To) SmokeFar = (2600f, 3200f);

    // A spawn cube squashed to a slab as wide as a house and a quarter as tall, so a fire lies on its wreck.
    private static readonly Vector3 Flat = new(1f, 0.25f, 0.7f);

    // TUNE. The steady push on a column, metres per second squared. With its friction the smoke settles to a rise
    // and a sideways drift. The column then leans further the higher it stands, in still air too.
    private static readonly Vector3 Lean = new(1.1f, 2f, 0.45f);

    private static readonly string[] Flame = Frames("fx_flame", 4), Smoke = Frames("fx_smoke", 3),
        Ember = { Tex + "fx_ember" }, Jet = Frames("fx_jet", 5), Drops = Frames("fx_drops", 2);

    // An ember's cooling, and a spark's off the fire.
    private static readonly (float Frac, Color Color)[] Cooling =
    {
        (0f, Rgba(255, 240, 170, 1f)), (0.3f, Rgba(255, 170, 60, 1f)), (0.75f, Rgba(230, 80, 20, 0.9f)), (1f, Rgba(120, 30, 10, 0f)),
    };

    // A smoke puff's life: lit by the fire under it, then dark, then thinning to grey.
    private static readonly (float Frac, Color Color)[] Sooty =
    {
        (0f, Rgba(235, 125, 50, 0.25f)), (0.05f, Rgba(205, 105, 45, 0.7f)), (0.13f, Rgba(95, 58, 42, 0.82f)), (0.24f, Rgba(52, 48, 46, 0.85f)),
        (0.55f, Rgba(62, 62, 64, 0.66f)), (0.8f, Rgba(96, 96, 100, 0.32f)), (1f, Rgba(120, 120, 125, 0f)),
    };

    // Burning oil's smoke, black until it thins.
    private static readonly (float Frac, Color Color)[] Black =
    {
        (0f, Rgba(215, 100, 35, 0.3f)), (0.04f, Rgba(120, 60, 30, 0.8f)), (0.1f, Rgba(30, 27, 26, 0.92f)), (0.6f, Rgba(26, 26, 27, 0.85f)),
        (0.85f, Rgba(48, 48, 50, 0.4f)), (1f, Rgba(70, 70, 73, 0f)),
    };

    // Wood smoke.
    private static readonly (float Frac, Color Color)[] Pale =
    {
        (0f, Rgba(150, 140, 128, 0f)), (0.1f, Rgba(150, 142, 132, 0.55f)), (0.6f, Rgba(172, 170, 168, 0.3f)), (1f, Rgba(190, 190, 192, 0f)),
    };

    private static readonly (float Frac, Color Color)[] Dusty =
    {
        (0f, Rgba(150, 135, 112, 0.55f)), (0.4f, Rgba(140, 128, 110, 0.4f)), (1f, Rgba(135, 125, 110, 0f)),
    };

    // Every effect: its name, its pool's copies and its puffers with the seconds each is on. The copies are what
    // play at once before the oldest is taken for the next (docs/formats/destructibles.md, "Generated models").
    private static readonly Effect[] Effects =
    {
        Blast(SmallBlast, 12, 0.5f, 4, 10, 0f),
        Blast(HouseBlast, 12, 1f, 7, 26, 0f),
        Blast(LargeBlast, 10, 1.8f, 9, 40, 1f),
        Blast(OilBlast, 4, 1.3f, 8, 18, 5f),
        Fire(SmallFire, 12, 0.55f, 6f, 5f, 3f),
        Fire(HouseFire, 16, 1f, 13f, 8f, 9f),
        Fire(LargeFire, 10, 1.8f, 24f, 14f, 14f),
        Fire(OilFire, 4, 1.1f, 60f, 25f, 13f, tall: 1.9f),
        Fire(TimberFire, 8, 0.9f, 30f, 35f, 7f, sparks: 0.06f),
        Column(SmallSmoke, 12, 0.55f, 10f, 4f, Sooty),
        Column(HouseSmoke, 16, 1f, 19f, 6f, Sooty),
        Column(LargeSmoke, 10, 1.7f, 36f, 12f, Sooty),
        Column(OilSmoke, 4, 1.25f, 85f, 12f, Black),
        Column(TimberSmoke, 8, 0.8f, 62f, 30f, Pale, ball: false),
        Blast(GasBlast, 16, 3.2f, 9, 40, 9f),
        Fire(HullFire, 20, 3f, 24f, 24f, 30f, tall: 1.5f, sparks: 0.1f, along: true),
        Column(HullSmoke, 12, 3.4f, 45f, 12f, Black, wide: 2.2f),
        Fire(WreckFire, 10, 3f, 70f, 60f, 26f, tall: 1.2f, along: true),
        Column(WreckSmoke, 6, 4.2f, 160f, 40f, Black, ball: false, wide: 2.2f),
        Column(WreckSteam, 10, 3f, 40f, 30f, Pale, ball: false, wide: 2.2f),
        Thrown(WreckDust, 8, 26, new Vector3(20f, 9f, 20f), 0f, new[] { (0f, Rgba(150, 135, 112, 0.6f)), (0.3f, Rgba(142, 130, 112, 0.42f)), (1f, Rgba(135, 125, 110, 0f)) }),
        Thrown(WreckSpray, 8, 26, new Vector3(13f, 34f, 13f), -11f, new[] { (0f, Rgba(235, 240, 243, 0.85f)), (0.5f, Rgba(225, 232, 236, 0.5f)), (1f, Rgba(215, 225, 230, 0f)) }),
        new(DebrisDust, 24, new[]
        {
            (0f, 0.05f, new Puff("dust", Smoke)
            {
                Number = 4, Size = (0.7f, 1.2f), Life = (0.9f, 1.5f), Growth = 2.6f, Friction = 3f, Spread = 0.6f,
                VelMin = new Vector3(-3.5f, 0.3f, -3.5f), VelMax = new Vector3(3.5f, 2.2f, 3.5f), Far = (600f, 800f), Ramp = Dusty,
            }),
        }),
        new(CollapseDust, 6, new[]
        {
            (0f, 0.05f, new Puff("ring", Smoke)
            {
                Number = 12, Size = (2.5f, 4.5f), Life = (2.5f, 4.5f), Growth = 2.6f, Friction = 2.2f, Spread = 7f, Shape = Flat,
                Offset = new Vector3(0f, 1.5f, 0f), VelMin = new Vector3(-14f, 0.5f, -14f), VelMax = new Vector3(14f, 5f, 14f),
                Far = (1200f, 1500f), Fades = true,
                Ramp = new[] { (0f, Rgba(150, 135, 112, 0.4f)), (0.3f, Rgba(142, 130, 112, 0.3f)), (1f, Rgba(135, 125, 110, 0f)) },
            }),
        }),
        new(StackSmoke, 12, new[]
        {
            (0f, StandingEvery, new Puff("plume", Smoke)
            {
                Every = 0.4f, Size = (3f, 4f), Life = (6.5f, StandingEvery), Growth = 4f, Friction = 0.45f, Spread = 1.5f,
                Up = new Vector3(0f, 8f, 0f), VelMin = new Vector3(-0.6f, -1f, -0.6f), VelMax = new Vector3(0.6f, 1f, 0.6f),
                Push = Lean * 0.8f, WindShare = ColumnWind, Fades = true, Far = SmokeFar, Soft = true,
                Ramp = new[]
                {
                    (0f, Rgba(60, 56, 52, 0f)), (0.06f, Rgba(58, 54, 50, 0.8f)), (0.5f, Rgba(84, 82, 80, 0.55f)), (1f, Rgba(130, 130, 132, 0f)),
                },
            }),
        }),
        new(HeapSmoke, 12, new[]
        {
            // A stack's plume, thinner and paler: a smouldering tip shows from the town's far end and never as a fire's column.
            (0f, StandingEvery, new Puff("plume", Smoke)
            {
                Every = 0.35f, Size = (3f, 4.5f), Life = (7f, StandingEvery), Growth = 4.5f, Friction = 0.45f, Spread = 3f,
                Up = new Vector3(0f, 8f, 0f), VelMin = new Vector3(-0.6f, -1f, -0.6f), VelMax = new Vector3(0.6f, 1f, 0.6f),
                Push = Lean * 1.6f, WindShare = ColumnWind, Fades = true, Far = SmokeFar, Soft = true,
                Ramp = new[]
                {
                    (0f, Rgba(150, 146, 140, 0f)), (0.02f, Rgba(150, 146, 140, 0.55f)), (0.5f, Rgba(172, 171, 170, 0.38f)), (1f, Rgba(195, 195, 197, 0f)),
                },
            }),
        }),
        // Ten copies: a call's puffs outlive it by their life, so about seven calls overlap on one engine.
        new(TrainSmoke, 10, new[]
        {
            (0f, TrainSmokeEvery, new Puff("stack", Smoke)
            {
                Every = 0.12f, Size = (1.2f, 1.8f), Life = (3.5f, 5f), Growth = 5f, Friction = 0.7f, Spread = 0.25f,
                Up = new Vector3(0f, 7f, 0f), VelMin = new Vector3(-0.8f, -1f, -0.8f), VelMax = new Vector3(0.8f, 1.5f, 0.8f),
                Push = Lean * 0.5f, WindShare = ColumnWind, Fades = true, Far = SmokeFar, Soft = true,
                Ramp = new[]
                {
                    (0f, Rgba(48, 46, 44, 0f)), (0.04f, Rgba(44, 42, 41, 0.85f)), (0.4f, Rgba(76, 75, 74, 0.55f)), (1f, Rgba(128, 128, 131, 0f)),
                },
            }),
        }),
    };

    /// <summary>Every effect of ours, in bind order.</summary>
    public static IReadOnlyList<string> Names { get; } = Effects.Select(e => e.Name).ToArray();

    /// <summary>The sprite files' stems, each <c>.png.bin</c> in <see cref="Folder"/>.</summary>
    public static IReadOnlyList<string> Stems { get; } = Burst.Concat(Flame).Concat(Smoke).Concat(Ember).Select(t => t[Tex.Length..]).ToArray();

    /// <summary>Where the sprites are read from, bound as <see cref="GeneratedModels.Folder"/> is.</summary>
    public static string Folder { get; internal set; } = "res://data/generated_models/effects";

    /// <summary>The stems of what a plane or a torpedo throws up from the water (<c>Effects.AirBlasts</c>), which no world effect draws.</summary>
    internal static IReadOnlyList<string> SplashStems { get; } = Jet.Concat(Drops).Append(Foam).Select(t => t[Tex.Length..]).ToArray();

    /// <summary>Whether <paramref name="name"/> is an effect of ours.</summary>
    public static bool Owns(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The copies of <paramref name="name"/> a session keeps, so this many play at once.</summary>
    public static int SlotsOf(string name) => Find(name).Slots;

    /// <summary>Seconds from <paramref name="name"/>'s call to its last puff going out. The world-effects runtime
    /// ends the instance then, where a chapter effect ends at that runtime's own bound.</summary>
    public static float SecondsOf(string name) => Find(name).Puffs.Max(p => p.Off + p.Puff.Life.Max) + 0.5f;

    /// <summary>Whether <paramref name="stem"/> is one of our sprites', read from <see cref="Folder"/>.</summary>
    public static bool IsStem(string stem) => stem.StartsWith("fx_", StringComparison.Ordinal);

    /// <summary>Whether a puffer frame is one of our flame sprites, which Enhanced lifts and lights by as it does
    /// the original's fire flipbook.</summary>
    public static bool IsFire(string frame) =>
        frame.StartsWith(Tex + "fx_burst", StringComparison.OrdinalIgnoreCase) || frame.StartsWith(Tex + "fx_flame", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a puffer frame is one of our smoke sprites, which Enhanced grades by the sun.</summary>
    public static bool IsSmoke(string frame) => frame.StartsWith(Tex + "fx_smoke", StringComparison.OrdinalIgnoreCase);

    /// <summary>Appends each effect's anchor root to <paramref name="gamez"/>, once. A root is an empty parentless
    /// node of the effect's name, the template the world-effects runtime stages and moves onto a death.</summary>
    public static void Stage(GameZ gamez)
    {
        foreach (string name in Names.Where(n => gamez.FindByName(n) == null))
            gamez.Nodes.Add(new GameZNode { Kind = "Object3d", Name = name, Index = gamez.Nodes.Count, Local = Transform3D.Identity });
    }

    /// <summary><paramref name="program"/> with our definitions added where <paramref name="gamez"/> holds their
    /// anchor roots, else the program itself. A world that placed no model of ours binds as it did.</summary>
    public static AnimProgram Extend(AnimProgram program, GameZ gamez) =>
        gamez.FindByName(Names[0]) == null ? program : program.Plus(Definitions());

    /// <summary>Each effect's definition: its root shown, then each puffer switched on and off at its second.</summary>
    internal static IReadOnlyList<AnimDefinition> Definitions() => Effects.Select(Define).ToArray();

    /// <summary>The sprites of a plane blown up in the air, <paramref name="s"/> times a whole plane's, each emitted once.
    /// The flash comes first, then embers that fall and fire that goes to every side. Its smoke is baked (<c>Effects.AirBlasts</c>).</summary>
    internal static IEnumerable<PufferState> AirBlast(float s) => new[]
    {
        new Puff("flash", Burst[..1])
        {
            Size = (7f * s, 8f * s), Life = (0.1f, 0.13f), Growth = 1.6f, Fades = true,
            Ramp = new[] { (0f, Rgba(255, 252, 235, 0.95f)), (0.5f, Rgba(255, 228, 160, 0.6f)), (1f, Rgba(255, 180, 80, 0f)) },
        },
        new Puff("embers", Ember)
        {
            Number = 46, Size = (0.13f, 0.32f), Life = (1.2f, 3f), Growth = 0.5f, Friction = 0.7f, Spread = 2f * s,
            VelMin = new Vector3(-42f, -30f, -42f) * s, VelMax = new Vector3(42f, 44f, 42f) * s, Push = new Vector3(0f, -9.8f, 0f),
            Ramp = Cooling, Far = (700f, 900f),
        },
        new Puff("lumps", Burst)
        {
            Times = BurstTimes, Number = 13, Size = (2.8f * s, 4.6f * s), Life = (0.75f, 1.2f), Growth = 2.5f, Friction = 6f, Spread = 3f * s,
            Wind = new Vector3(0f, 2f, 0f), VelMin = new Vector3(-44f, -34f, -44f) * s, VelMax = new Vector3(44f, 40f, 44f) * s, Fades = true,
            Far = (2000f, 2400f),
        },
        new Puff("core", Burst)
        {
            Times = BurstTimes, Number = 2, Size = (5f * s, 6f * s), Life = (0.9f, 1.05f), Growth = 1.9f, Friction = 3f, Spread = 1f * s,
            VelMin = new Vector3(-3f, -2f, -3f) * s, VelMax = new Vector3(3f, 4f, 3f) * s, Fades = true, Far = (2000f, 2400f),
        },
    }.Select(p => PufferState.FromAnimEvent(new AnimData(p.On("air_blast"))));

    /// <summary>The sprites of a shot-down plane's burning trail, its flame and its sparks, laid by the metre flown.</summary>
    internal static IEnumerable<PufferState> AirTrail() => new[]
    {
        new Puff("trail_fire", Burst)
        {
            Times = BurstTimes, Metres = true, Every = 0.9f, Size = (0.9f, 2.1f), Life = (0.18f, 0.55f), Growth = 1.9f, Friction = 1.5f, Spread = 1f,
            Wind = new Vector3(0f, 1.5f, 0f), VelMin = new Vector3(-3f, -2f, -3f), VelMax = new Vector3(3f, 3.5f, 3f), Fades = true, Far = (1600f, 2000f),
        },
        new Puff("trail_sparks", Ember)
        {
            Metres = true, Every = 3f, Size = (0.07f, 0.16f), Life = (0.5f, 1.3f), Growth = 0.5f, Friction = 0.6f, Spread = 0.8f,
            VelMin = new Vector3(-6f, -4f, -6f), VelMax = new Vector3(6f, 6f, 6f), Push = new Vector3(0f, -9.8f, 0f), Ramp = Cooling, Far = (500f, 700f),
        },
    }.Select(p => PufferState.FromAnimEvent(new AnimData(p.On("air_trail"))));

    /// <summary>What a plane or a torpedo throws up from the water. Tongues climb and fall back inside a crown thrown wide,
    /// with drops above both, and mist stays.</summary>
    internal static IEnumerable<PufferState> Splash()
    {
        var white = new[] { (0f, Rgba(255, 255, 255, 0.9f)), (0.45f, Rgba(255, 255, 255, 0.75f)), (1f, Rgba(255, 255, 255, 0f)) };
        var fall = new Vector3(0f, -13f, 0f);
        foreach (var puff in new[]
        {
            new Puff("tongues", Jet)
            {
                Number = 18, Size = (3f, 7.5f), Life = (1.5f, 2.4f), Growth = 1.8f, Spread = 5f, Shape = Flat, Offset = new Vector3(0f, 2f, 0f),
                VelMin = new Vector3(-5.5f, 13f, -5.5f), VelMax = new Vector3(5.5f, 26f, 5.5f), Push = fall, Ramp = white, Far = (2200f, 2600f), Soft = true,
            },
            new Puff("crown", Jet)
            {
                Number = 26, Size = (2.2f, 4.5f), Life = (0.9f, 1.6f), Growth = 1.9f, Spread = 5f, Shape = Flat, Offset = new Vector3(0f, 1f, 0f),
                VelMin = new Vector3(-17f, 7f, -17f), VelMax = new Vector3(17f, 14f, 17f), Push = fall, Ramp = white, Far = (1600f, 2000f), Soft = true,
            },
            new Puff("drops", Drops)
            {
                Number = 20, Size = (2f, 4f), Life = (1.6f, 3f), Growth = 1.9f, Spread = 5f, Offset = new Vector3(0f, 4f, 0f),
                VelMin = new Vector3(-15f, 12f, -15f), VelMax = new Vector3(15f, 30f, 15f), Push = fall, Ramp = white, Far = (700f, 900f),
            },
        })
        {
            var state = PufferState.FromAnimEvent(new AnimData(puff.On("splash")));
            state.WorldLit = true;
            yield return state;
        }

        var mist = PufferState.FromAnimEvent(new AnimData(new Puff("mist", Baked)
        {
            Number = 9,
            Size = (6f, 9f),
            Life = (3.5f, 5.5f),
            Growth = 2.4f,
            Friction = 1.2f,
            Spread = 9f,
            Shape = Flat,
            Offset = new Vector3(0f, 5f, 0f),
            VelMin = new Vector3(-6f, 2f, -6f),
            VelMax = new Vector3(6f, 12f, 6f),
            WindShare = ColumnWind,
            Far = (2200f, 2600f),
            Ramp = new[] { (0f, Rgba(208, 213, 216, 0f)), (0.12f, Rgba(208, 213, 216, 0.4f)), (0.5f, Rgba(208, 213, 216, 0.25f)), (1f, Rgba(208, 213, 216, 0f)) },
        }.On("splash")));
        mist.BakedFrom = 0.9f;
        yield return mist;
    }

    private static Effect Find(string name) => Effects.First(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    // A fireball s times a house's, called at the ground. The core and the lumps are born together and cool
    // together, so they read as one explosion with lumps. Burning fuel rolls upward at rise m/s.
    private static Effect Blast(string name, int slots, float s, int lumps, int embers, float rise)
    {
        var centre = new Vector3(0f, 3.5f * s, 0f);
        return new(name, slots, new[]
        {
            (0f, 0.05f, new Puff("flash", Burst[..1])
            {
                Size = (9f * s, 10f * s), Life = (0.12f, 0.16f), Growth = 1.5f, Offset = centre, Fades = true,
                Ramp = new[] { (0f, Rgba(255, 250, 225, 0.95f)), (0.5f, Rgba(255, 225, 150, 0.7f)), (1f, Rgba(255, 180, 80, 0f)) },
            }),
            (0f, 0.05f, new Puff("core", Burst)
            {
                Times = BurstTimes, Number = 2, Size = (6.5f * s, 7.5f * s), Life = (1.05f, 1.2f), Growth = 2f, Friction = 3f, Spread = 1.5f * s,
                Offset = centre, Wind = new Vector3(0f, 2f + rise, 0f), VelMin = new Vector3(-2f, 0f, -2f) * s, VelMax = new Vector3(2f, 4f, 2f) * s,
                Fades = true, Far = (2000f, 2400f),
            }),
            (0f, 0.1f, new Puff("lumps", Burst)
            {
                Times = BurstTimes, Number = lumps, Every = 0.06f, Size = (3.4f * s, 5f * s), Life = (0.95f, 1.25f), Growth = 2.3f, Friction = 5f,
                Spread = 5f * s, Offset = centre, Wind = new Vector3(0f, 3f + rise, 0f), VelMin = new Vector3(-18f, -2f, -18f) * s,
                VelMax = new Vector3(18f * s, (24f * s) + (rise * 3f), 18f * s), Fades = true, Far = (2000f, 2400f),
            }),
            (0f, 0.05f, new Puff("embers", Ember)
            {
                Number = embers, Size = (0.14f, 0.34f), Life = (1.8f, 3.4f), Growth = 0.6f, Friction = 0.5f, Spread = 3f * s, Offset = centre,
                VelMin = new Vector3(-20f * s, 6f, -20f * s), VelMax = new Vector3(20f, 30f, 20f) * s, Push = new Vector3(0f, -14f, 0f),
                Ramp = Cooling, Far = (500f, 700f), Bounce = 0.45f,
            }),
        });
    }

    // A fire s times a house's lying on the wreck, strong for that long and then low for that long.
    // Its light on the ground is sized as for sprites of light metres. Its tongues stretch by tall. One along a zeppelin rolls
    // up in fireballs all through its section, since a tongue shows its flat foot where nothing stands under it.
    private static Effect Fire(string name, int slots, float s, float strong, float low, float light, float tall = 1f, float sparks = 0.2f, bool along = false)
    {
        var bed = new Vector3(0f, 2.2f * s, 0f);
        var shape = along ? new Vector3(1.4f, 0.7f, 1.4f) : Flat;
        return new(name, slots, new[]
        {
            (0.15f, strong, new Puff("flames", along ? Burst : Flame)
            {
                Times = along ? BurstTimes : new[] { 0f, 0.25f, 0.5f, 0.75f }, Number = along ? 3 : 2, Every = 0.08f, Size = (1.4f * s * tall, 2.6f * s * tall), Life = (0.7f, 1.2f),
                Growth = 1.5f, Friction = 0.8f, Spread = 6f * s, Shape = shape, Offset = bed, Up = new Vector3(0f, 3.5f * tall, 0f),
                VelMin = new Vector3(-0.8f, -1f, -0.8f), VelMax = new Vector3(0.8f, 1.5f, 0.8f), Push = new Vector3(0f, 2.5f, 0f), Fades = true,
                Far = (1600f, 2000f), Light = light,
            }),
            (strong, strong + low, new Puff("flames_low", along ? Burst : Flame)
            {
                Times = along ? BurstTimes : new[] { 0f, 0.25f, 0.5f, 0.75f }, Every = 0.12f, Size = (1f * s, 1.6f * s), Life = (0.6f, 0.9f), Growth = 1.4f, Friction = 0.8f,
                Spread = 4f * s, Shape = shape, Offset = bed * 0.8f, Up = new Vector3(0f, 3f, 0f), VelMin = new Vector3(-0.6f, -1f, -0.6f),
                VelMax = new Vector3(0.6f, 1f, 0.6f), Push = new Vector3(0f, 2f, 0f), Fades = true, Far = (1600f, 2000f), Light = light * 0.7f,
            }),
            (0.3f, strong + low, new Puff("sparks", Ember)
            {
                Every = sparks, Size = (0.08f, 0.2f), Life = (2f, 3.5f), Growth = 0.6f, Friction = 0.4f, Spread = 5f * s, Shape = Flat, Offset = bed,
                Up = new Vector3(0f, 6f, 0f), VelMin = new Vector3(-2.5f, -3f, -2.5f), VelMax = new Vector3(2.5f, 3f, 2.5f),
                Push = new Vector3(0.6f, 0.5f, 0.2f), Ramp = Cooling, Far = (500f, 700f),
            }),
        });
    }

    // The smoke of a fire s times a house's: a first ball, a column until that second, then thin smoke for the tail.
    // The puffs overlap by half, so the column reads as one body from the air. A wide one rises off a longer bed.
    private static Effect Column(string name, int slots, float s, float until, float tail, (float Frac, Color Color)[] ramp, bool ball = true, float wide = 1f)
    {
        var puffs = new List<(float On, float Off, Puff Puff)>
        {
            (0.6f, until, new Puff("column", Smoke)
            {
                Every = 0.3f, Size = (3f * s, 4.2f * s), Life = (9f, 12f), Growth = 4f, Friction = 0.45f, Spread = 5f * s * wide, Shape = Flat,
                Offset = new Vector3(0f, 3f * s, 0f), Up = new Vector3(0f, 7.5f, 0f), VelMin = new Vector3(-0.7f, -1.2f, -0.7f),
                VelMax = new Vector3(0.7f, 1.2f, 0.7f), Push = Lean, WindShare = ColumnWind, Fades = true, Far = SmokeFar, Soft = true, Ramp = ramp,
            }),
            (until - 2f, until + tail, new Puff("smoulder", Smoke)
            {
                Every = 0.5f, Size = (2.2f * s, 3f * s), Life = (6f, 8f), Growth = 3.2f, Friction = 0.45f, Spread = 3f * s * wide, Shape = Flat,
                Offset = new Vector3(0f, 2f * s, 0f), Up = new Vector3(0f, 5f, 0f), Push = Lean * 0.8f, WindShare = ColumnWind, Fades = true,
                Far = SmokeFar, Soft = true, Ramp = Pale,
            }),
        };
        if (ball)
        {
            // Born as the fireball cools, round its outside: the soot of the whole cloud, not of each sprite.
            puffs.Add((0.3f, 0.35f, new Puff("ball", Smoke)
            {
                Number = 12,
                Size = (4f * s, 6f * s),
                Life = (4f, 5.5f),
                Growth = 2.3f,
                Friction = 3f,
                Spread = 9f * s,
                Shape = new Vector3(1f, 0.6f, 1f),
                Offset = new Vector3(0f, 4.5f * s, 0f),
                Wind = new Vector3(0f, 2.5f, 0f),
                VelMin = new Vector3(-9f * s, 1f, -9f * s),
                VelMax = new Vector3(9f, 14f, 9f) * s,
                Fades = true,
                Far = SmokeFar,
                Soft = true,
                Ramp = new[]
                {
                    (0f, Rgba(235, 130, 55, 0f)), (0.1f, Rgba(150, 84, 46, 0.6f)), (0.28f, Rgba(46, 43, 42, 0.85f)), (0.7f, Rgba(68, 68, 70, 0.5f)),
                    (1f, Rgba(92, 92, 94, 0f)),
                },
            }));
        }
        return new(name, slots, puffs.ToArray());
    }

    // What a zeppelin's length throws up where it strikes: puffs hurled out at up to reach m/s, pulled down by fall m/s2.
    private static Effect Thrown(string name, int slots, int puffs, Vector3 reach, float fall, (float Frac, Color Color)[] ramp) => new(name, slots, new[]
    {
        (0f, 0.3f, new Puff("thrown", Smoke)
        {
            Number = puffs / 3, Every = 0.1f, Size = (8f, 14f), Life = (4f, 7f), Growth = 2.8f, Friction = 1f, Spread = 26f, Shape = Flat,
            Offset = new Vector3(0f, 4f, 0f), VelMin = new Vector3(-reach.X, reach.Y * 0.25f, -reach.Z), VelMax = reach, Push = new Vector3(0f, fall, 0f),
            Far = SmokeFar, Fades = true, Soft = true, Ramp = ramp,
        }),
    });

    private static string[] Frames(string stem, int count) => Enumerable.Range(1, count).Select(k => $"{Tex}{stem}{k}").ToArray();

    private static Color Rgba(int r, int g, int b, float a) => new(r / 255f, g / 255f, b / 255f, a);

    private static Dictionary<string, object?> Vec(Vector3 v) => new() { ["x"] = v.X, ["y"] = v.Y, ["z"] = v.Z };

    private static Dictionary<string, object?> Range(float min, float max) => new() { ["min"] = min, ["max"] = max };

    // One event at its second of the sequence, in the compiled form (docs/formats/anim-definitions.md).
    private static Dictionary<string, object?> At(float time, string kind, Dictionary<string, object?> payload) => new()
    {
        ["start"] = time > 0f ? new Dictionary<string, object?> { ["offset"] = "Sequence", ["time"] = time } : null,
        ["data"] = new Dictionary<string, object?> { [kind] = payload },
    };

    // A definition anchored on the root of its own name, as a chapter's burst is on its template root.
    private static AnimDefinition Define(Effect effect)
    {
        string name = effect.Name;
        var timed = new List<(float At, Dictionary<string, object?> Event)>
        {
            (0f, At(0f, "ObjectActiveState", new() { ["node"] = name, ["state"] = true })),
        };
        foreach (var (on, off, puff) in effect.Puffs)
        {
            timed.Add((on, At(on, "PufferState", puff.On(name))));
            timed.Add((off, At(off, "PufferState", new() { ["name"] = puff.Name, ["active_state"] = 0 })));
        }
        var def = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["anim_name"] = name,
            ["anim_root_name"] = name,
            ["activation"] = "OnCall",
            ["reset_state"] = new Dictionary<string, object?>
            {
                ["events"] = new List<object?> { At(0f, "ObjectActiveState", new() { ["node"] = name, ["state"] = false }) },
            },
            ["sequences"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["name"] = "burn",
                    ["seq_state"] = "Initial",
                    // A stable sort: two events of one second keep the order they were written in.
                    ["events"] = timed.OrderBy(t => t.At).Select(t => (object?)t.Event).ToList(),
                },
            },
        };
        return AnimDefinition.Parse(new AnimData(def), "generated:" + name);
    }

    // One effect: its name, its pool's copies and each puffer with the seconds it is switched on and off at.
    private sealed record Effect(string Name, int Slots, (float On, float Off, Puff Puff)[] Puffs);

    // One puffer's PUFFER_STATE. Times makes the frames a flipbook over each particle's life, else each takes one frame.
    private sealed record Puff(string Name, string[] Frames)
    {
        public float[]? Times { get; init; }

        public int Number { get; init; } = 1;

        public float Every { get; init; } = 1f;

        // Whether Every counts metres flown, not seconds.
        public bool Metres { get; init; }

        public (float Min, float Max) Size { get; init; }

        public (float Min, float Max) Life { get; init; }

        public float Growth { get; init; } = 1f;

        public float Friction { get; init; }

        public float Spread { get; init; }

        public Vector3 Shape { get; init; } = Vector3.One;

        public Vector3 Offset { get; init; }

        public Vector3 Up { get; init; }

        public Vector3 Wind { get; init; }

        public Vector3 VelMin { get; init; }

        public Vector3 VelMax { get; init; }

        public Vector3 Push { get; init; }

        public float WindShare { get; init; } = 1f;

        public bool Fades { get; init; }

        public (float From, float To) Far { get; init; } = (1400f, 1600f);

        public (float Frac, Color Color)[]? Ramp { get; init; }

        // Three of the keys no original state authors (PufferState.Bounce, FireLightSize, SoftParticles).
        public float Bounce { get; init; }

        public float Light { get; init; }

        public bool Soft { get; init; }

        public Dictionary<string, object?> On(string root) => new()
        {
            ["name"] = Name,
            ["active_state"] = 1,
            ["at_node"] = root,
            ["local_velocity"] = Vec(Up),
            ["world_velocity"] = Vec(Wind),
            ["min_random_velocity"] = Vec(VelMin),
            ["max_random_velocity"] = Vec(VelMax),
            ["world_acceleration"] = Vec(Push),
            ["size_range"] = Range(Size.Min, Size.Max),
            ["lifetime_range"] = Range(Life.Min, Life.Max),
            ["translate"] = Vec(Offset),
            ["deviation_distance"] = Spread,
            ["deviation_shape"] = Vec(Shape),
            ["bounce"] = Bounce > 0f ? Bounce : null,
            ["fire_light_size"] = Light > 0f ? Light : null,
            ["soft_particles"] = Soft ? 1f : null,
            ["unk_range"] = Fades ? Range(Near.To, Near.To) : null,
            ["near_soft"] = Fades ? Near.From - Near.To : null,
            ["fade_range"] = Range(Far.From, Far.To),
            ["friction"] = Friction,
            ["wind_factor"] = WindShare,
            ["number"] = Number,
            ["textures"] = Frames.Select((f, i) => (object?)new Dictionary<string, object?> { ["name"] = f, ["run_time"] = Times?[i] }).ToList(),
            ["colors"] = Ramp?.Select(c => (object?)new Dictionary<string, object?>
            {
                ["unk00"] = c.Frac,
                ["color"] = new Dictionary<string, object?> { ["r"] = c.Color.R * 255f, ["g"] = c.Color.G * 255f, ["b"] = c.Color.B * 255f },
                ["unk16"] = c.Color.A,
            }).ToList(),
            ["growth_factors"] = new List<object?> { Range(0f, 1f), Range(1f, Growth) },
            ["interval_garbage"] = new Dictionary<string, object?> { ["interval_type"] = Metres ? "Distance" : "Time", ["interval_value"] = Every },
        };
    }
}
