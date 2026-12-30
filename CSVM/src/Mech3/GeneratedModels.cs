using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Our own models from <c>data/generated_models</c> as destructible gamez objects, whichever biome places them.
/// <see cref="Builder"/> appends each placed model's nodes at world build. A root holds a healthy group and an
/// inactive destroyed group, each solid through its hulls. After the bootstrap, <see cref="Wire"/> registers a
/// definition built in code on each root. This node throws the wreck's debris and passes blast damage to
/// neighbours on the fixed step.
/// Node contract: docs/tooling.md "Farm-town models"; definition: docs/formats/destructibles.md.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/GeneratedModels.cs.
/// </summary>
public sealed partial class GeneratedModels : Node
{
    /// <summary>The node names the definition swaps; each carries the role word the death swap matches.</summary>
    public const string HealthyName = "pm_healthy", DestroyedName = "pm_destroyed";

    /// <summary>TUNE. Past this camera distance a model draws its far mesh, nearer its near one. The city models' near
    /// meshes hand over to their boxes between 400 and 600 m (VegetationModels.NearM, FarM); this switches in the middle.</summary>
    public const float LodMetres = 500f;

    /// <summary>Metres two coupled cars' boxes overlap. A rolling-stock box ends at its coupler's tip, and the knuckles meet 0.08 m
    /// short of it.</summary>
    public const float CouplerOverlap = 0.16f;

    /// <summary>The concrete elevator's painted names: <c>elevator_concrete</c> is the first, <c>elevator_concrete_2</c>
    /// on the others, each its own file with the same shape and wreck.</summary>
    public const int ElevatorNames = 4;

    /// <summary>The company house's paints: <c>company_house</c> is the first, <c>company_house_2</c> and on the others,
    /// each its own file sharing the first's wreck.</summary>
    public const int HouseNames = 3;

    /// <summary>The machine-gun nest's gun site, a Remake-only name that no original entry or animation matches.</summary>
    internal const string NestSite = "mg_nest_gun";

    /// <summary>TUNE. Metres from the camera within which a standing smoke is kept up, where its puffs have faded out.</summary>
    internal const float StandingRange = 3200f;

    /// <summary>The zeppelin part kit (zeppelin.py --kit): each piece a node <c>part__piece</c>, each mark <c>part__mark</c>.</summary>
    internal const string PartsKit = "zeppelin_parts";

    // The empty node a death's burst is called at. It is never hidden, as a chapter wreck's dbase is shown.
    private const string SiteName = "pm_site";

    // A placed model's name ending in this is the derelict variant, standing from its own file.
    private const string DerelictSuffix = "_derelict";

    // A placed model's name ending in this stands the same model with the chapter effects its own set replaced.
    // The debug models row stands the two side by side with it.
    private const string BorrowedSuffix = "_borrowed";


    // The far meshes' node names, the standing model's and the wreck's.
    private const string FarName = "pm_far", WreckFarName = "pm_wreck_far";

    // A set piece's self-lit mesh, drawn at every distance.
    private const string UnlitName = "pm_unlit";

    // A lit house's windows, self-lit over the near model. Past LodMetres a pane falls under a pixel, so a glow point
    // stands for each. Both hang under the healthy group, so a death takes them down.
    private const string LitName = "pm_lit", LitFarName = "pm_lit_far";

    // TUNE. A far glow point's colour over its light and its lift off the glass in metres. It fades out over the
    // last FarGlowFade metres before FarGlowGone.
    private const float FarGlowGain = 0.3f, FarGlowLift = 0.3f, FarGlowGone = 5000f, FarGlowFade = 2000f;

    // A lit street lamp's glass and glow point, drawn at every distance under the healthy group, so a death puts it out.
    private const string LampName = "pm_lamp";

    // A runway edge light's node (Builder.Glow).
    private const string GlowName = "pm_glow";

    // TUNE. A lamp's glow colour over its light's, and its glass prism's sides.
    private const float LampGlowGain = 0.6f;
    private const int LampSides = 6;

    // The window set that lights every window (Spec.Manned).
    private const int EveryWindow = -1;

    // The window sets a lit house draws one of, each lighting its own share of the windows.
    private const int WindowSets = 4;

    // TUNE. The share of the houses with windows that light them at dusk and night, and of a lit house's windows.
    private const float LitHouseShare = 0.6f, LitWindowShare = 0.6f;

    // TUNE. A lit window's colour over its light. Night exposure pushes a full light past the tonemap's
    // shoulder, where every light reads white.
    private const float WindowGain = 1.0f;

    // A gun's rig nodes: ai.zrd's MSG_TUR_AAA PARTS (traverse ring, gun, firepoint) and its default HEALTHY_NODE. The
    // last holds the rig, so the gunner dies as the standing model hides.
    private const string RigYaw = "turret", RigPitch = "gun", RigMuzzle = "firepoint", RigHealthy = "healthy";

    // TUNE. Seconds between a death and the blast it passes on, so a chain reads as a chain.
    private const float BlastDelay = 0.3f;

    // Remake-only rule: set by the look. Seconds from a death to its first pop, between pops, and the spread each is drawn over.
    private const float PopAt = 0.45f, PopEvery = 0.6f, PopSpread = 0.3f;

    // The original's explosion sound groups a death plays.
    private const string AirBoom = "air_mixed_exp_sg", GroundBoom = "ground_mixed_exp_sg", PlaneBoom = "plane_destroy_sg";

    // TUNE. A model at least this long burns at two places along it, and at three from the second length.
    private const float TwoSites = 24f, ThreeSites = 60f;

    private static readonly Dictionary<string, Dictionary<string, List<Part>>?> Files = new(StringComparer.Ordinal);

    // A model's lit windows by file, read once (WindowsOf); null where the model lights none.
    private static readonly Dictionary<string, Vector3[][][]?> WindowFiles = new(StringComparer.Ordinal);

    // C5's yellow and orange window lights. Its pale and blue ones read white on a house at night.
    private static readonly (Vector3 Rgb, float Share)[] Lights = CityModels.WindowLights.Where(l => l.Rgb.Z < l.Rgb.X * 0.5f).ToArray();

    // A model file's meshless nodes (its marks) and where each stands, filled by Read.
    private static readonly Dictionary<string, Dictionary<string, Vector3>> Marks = new(StringComparer.Ordinal);

    // A model's placed turrets' clear elevations in degrees by mount node, filled by Read from its mounts file.
    private static readonly Dictionary<string, Dictionary<string, float>> Clears = new(StringComparer.Ordinal);

    // A model file's animations, each track on the plain name of the file node it moves. Rests holds each moved node's
    // rest transform, its hinge. Filled by Read for a file that carries animations; ModelAnimations plays them.
    private static readonly Dictionary<string, (AnimationLibrary Library, Dictionary<string, Transform3D> Rests)> Animated = new(StringComparer.Ordinal);

    // The original's standard stage pair and the mineshack's death burst and sound (docs/formats/destructibles.md).
    private static readonly ModelEffects Building = new("sputter_black_smoke_obj", "sputter_fire_smoke_obj",
        new[] { "large_fireball", "great_balls_of_fire", "large_black_smokeball" }, Sounds: new[] { (0.6f, AirBoom) });

    // A crate's burst and the sound of its box_gen_destroy.
    private static readonly ModelEffects Prop = Building with { Death = new[] { "small_fireball", "large_black_smokeball" }, Sounds = new[] { (0f, GroundBoom) } };

    // The baked models' deaths by class, in effects of our own (GeneratedEffects). The damage stages stay the
    // original's. A house, a store or a barn burns as House, a mine's or a mill's building as Works. Each class
    // keeps the sounds of the chapter set it replaced unless a closer chapter object gives its own.
    private static readonly ModelEffects House = Ours(Building, GeneratedEffects.DebrisDust,
        GeneratedEffects.HouseBlast, GeneratedEffects.HouseFire, GeneratedEffects.HouseSmoke) with
    { Sounds = new[] { (0f, GroundBoom), (0f, AirBoom), (3.5f, AirBoom) } };

    private static readonly ModelEffects Works = Ours(Building, GeneratedEffects.DebrisDust,
        GeneratedEffects.LargeBlast, GeneratedEffects.LargeFire, GeneratedEffects.LargeSmoke);

    // A car of a train, a shed and every small prop.
    private static readonly ModelEffects Small = Ours(Prop, GeneratedEffects.DebrisDust,
        GeneratedEffects.SmallBlast, GeneratedEffects.SmallFire, GeneratedEffects.SmallSmoke);

    // A locomotive: its boiler bursts as a house does, and little of it burns. It sounds as C4's train engine.
    private static readonly ModelEffects Engine = Ours(Building, GeneratedEffects.DebrisDust,
        GeneratedEffects.HouseBlast, GeneratedEffects.SmallFire, GeneratedEffects.HouseSmoke) with
    { Sounds = new[] { (0f, AirBoom), (0.5f, AirBoom), (1f, AirBoom) } };

    // A zeppelin's gas bag, each burst at one place along its section (PartDefinition).
    private static readonly ModelEffects Gas = Ours(Building, GeneratedEffects.DebrisDust,
        GeneratedEffects.GasBlast, GeneratedEffects.HullFire, GeneratedEffects.HullSmoke);

    // Fuel and the still: an oil fire under black smoke, and drums going off after the first blast. It sounds as
    // C1's refuel tanks.
    private static readonly ModelEffects Fuel = Ours(Building, GeneratedEffects.DebrisDust,
        GeneratedEffects.OilBlast, GeneratedEffects.OilFire, GeneratedEffects.OilSmoke) with
    { Pops = 3, Sounds = new[] { (0f, PlaneBoom), (0f, AirBoom), (3.5f, AirBoom) } };

    // Ammunition: a small blast, then rounds cooking off.
    private static readonly ModelEffects Ammo = Small with { Pops = 3 };

    // The flak pit's gunner rig (sortie.py's BATTERY_RIG): the traverse pivot, the trunnions and the muzzle.
    private static readonly Rig BatteryRig = new(new Vector3(0f, 0.9f, 0f), new Vector3(0f, 1.75f, 0f), new Vector3(0f, 1.75f, -4.05f), "aagun");

    // A fort tower's (fort.py's TOWER_RIG): the nest's gun 8.4 m up on its roof.
    private static readonly Rig TowerRig = new(new Vector3(0f, 9.35f, 0f), new Vector3(0f, 9.6f, 0f), new Vector3(0f, 9.6f, -1.45f), NestSite);

    // The train's gun cars' rigs (sortie.py's FLAK_CAR_RIG and QUAD_CAR_RIG). The four-barrel car's site binds the original's
    // train gunner (ai.zrd MSG_TUR_TRAIN: NODES tcargun**, its slug gun held between 20 and 80 degrees of elevation).
    private static readonly Rig FlakCarRig = new(new Vector3(0f, 2.65f, 0f), new Vector3(0f, 3.925f, 0f), new Vector3(0f, 3.925f, -6.075f), "aagun");
    private static readonly Rig QuadCarRig = new(new Vector3(1.2f, 3.15f, 0f), new Vector3(1.2f, 3.9f, 0f), new Vector3(1.2f, 3.9f, -2.5f), "tcargun");

    // The machine-gun nest's rig (sortie.py's NEST_RIG). No ai.zrd entry names its site: TurretDefs.AddNest gives it a plane's .30.
    private static readonly Rig NestRig = new(new Vector3(0f, 0.95f, 0f), new Vector3(0f, 1.2f, 0f), new Vector3(0f, 1.2f, -1.45f), NestSite);

    // Stacked timber and fences catch without a fireball and smoulder long.
    private static readonly ModelEffects Timber = Ours(Prop, GeneratedEffects.DebrisDust, GeneratedEffects.TimberFire, GeneratedEffects.TimberSmoke);

    // A mast or a tower tips over whole (StartTopple), throws dust where it lands and burns little. It sounds as C1's radio tower.
    private static readonly ModelEffects Mast = Ours(Prop, GeneratedEffects.DebrisDust, GeneratedEffects.SmallFire) with { Topple = true, Sounds = new[] { (0.6f, AirBoom) } };

    // A ruin's bare masonry falls in dust. Nothing in it burns, so it smokes in place of the fire stage too.
    private static readonly ModelEffects Stone = Ours(Building with { Fire = Building.Smoke }, GeneratedEffects.DebrisDust,
        GeneratedEffects.CollapseDust) with
    { Sounds = new[] { (0f, GroundBoom) } };

    // A tall ruin, a chimney or a water tower, tips over whole and falls in the same dust.
    private static readonly ModelEffects TallRuin = Stone with { Topple = true, Sounds = Mast.Sounds };

    // A set piece's landmark: no hit points, so it is never registered and always stands (decision 12).
    private static readonly Spec Landmark = new(0f, 0f, 0f, Building);

    // TUNE. An obstruction light's red, and the green of a pier's end. A purer one shifts its hue past the tonemap's shoulder.
    private static readonly Color ObstructionRed = new(1f, 0.06f, 0.03f), HarbourGreen = new(0.05f, 1f, 0.35f);

    // Hit points, blast, effects and footprint per model, the one place each is stated. Hit points follow the comparable
    // chapter destructible's HEALTH (docs/formats/destructibles.md, "Generated models"). A hideout keeps a rounded-up reach
    // about its tents and crates, and no other placer of them does. Those four state it beside their box (camp).
    private static readonly Dictionary<string, Spec> Specs = new(StringComparer.Ordinal)
    {
        ["crate"] = new(5f, 15f, 6f, Prop, Foot: Centred(0.6f, 0.6f, camp: 1f)),
        ["crate_stack"] = new(10f, 20f, 12f, Prop, Foot: Centred(2.5f, 1.15f, camp: 3f)),
        // The career's flak battery has a chapter AA gun's 30 hit points. Its rig repeats farm_town.py's FLAK_* pivots.
        ["flak_battery"] = new(30f, 0f, 0f, Prop, Gun: new Rig(new Vector3(0f, 1.3f, 0f), new Vector3(0f, 2.2f, 0f), new Vector3(0f, 2.2f, -4f))),
        ["tent_wall"] = new(15f, 0f, 0f, Prop, Foot: Centred(2.2f, 2.5f, camp: 3f)),
        ["tent_bell"] = new(15f, 0f, 0f, Prop, Foot: Centred(2.6f, 2.6f, camp: 3f)),
        ["windmill"] = new(12f, 0f, 0f, Building, Foot: Centred(1.6f, 2.6f)),
        ["grain_bin"] = new(20f, 15f, 10f, Building, Foot: Centred(2.9f, 2.9f)),
        ["house"] = new(60f, 0f, 0f, Building, Foot: Centred(4.9f, 3.9f)),
        ["town_house_a"] = new(60f, 0f, 0f, Building, Foot: Centred(4.3f, 5.3f)),
        ["town_house_b"] = new(60f, 0f, 0f, Building, Foot: Centred(4.4f, 4.7f)),
        ["store_a"] = new(60f, 0f, 0f, Building, Foot: Centred(3.7f, 7.15f)),
        ["store_b"] = new(60f, 0f, 0f, Building, Foot: Centred(3.7f, 8.45f)),
        ["store_c"] = new(60f, 0f, 0f, Building, Foot: Centred(4.2f, 8.95f)),
        ["barn"] = new(60f, 0f, 0f, Building, Foot: Centred(6.0f, 12.4f)),
        ["big_barn"] = new(60f, 0f, 0f, Building, Foot: Centred(20f, 24.65f)),
        ["elevator_timber"] = new(60f, 0f, 0f, Building, Foot: Centred(8f, 6f)),
        ["elevator_concrete"] = new(120f, 0f, 0f, Building, Foot: Centred(10.5f, 3.5f)),
        ["company_house"] = new(60f, 0f, 0f, House, Foot: new(-4.05f, 4.05f, -4.34f, 5.34f)),
        ["company_store"] = new(60f, 0f, 0f, House, Foot: new(-7.13f, 9.9f, -9.13f, 12.36f)),
        ["church"] = new(60f, 0f, 0f, House, Foot: new(-4.6f, 4.6f, -7.9f, 11.24f)),
        ["depot"] = new(60f, 0f, 0f, House, Foot: new(-10.6f, 16f, -4.9f, 6.7f)),
        ["water_tower"] = new(60f, 0f, 0f, Mast, Foot: new(-3.9f, 6.11f, -3.9f, 3.9f)),
        ["tipple"] = new(120f, 0f, 0f, Works, Foot: new(-24.5f, 64.49f, -77.06f, 9.6f)),
        ["headframe"] = new(100f, 0f, 0f, Works, Foot: new(-7.4f, 7.4f, -34.4f, 11.3f)),
        ["powerhouse"] = new(80f, 0f, 0f, Works, new Vector3(14.5f, 42f, 0f), Foot: new(-15f, 18.08f, -7.4f, 8.28f)),
        ["hopper_loaded"] = new(40f, 0f, 0f, Small, Foot: new(-6.2f, 6.2f, -1.67f, 1.67f)),
        ["hopper_empty"] = new(40f, 0f, 0f, Small, Foot: new(-6.2f, 6.2f, -1.67f, 1.67f)),
        ["boxcar"] = new(40f, 0f, 0f, Small),
        ["caboose"] = new(40f, 0f, 0f, Small),
        ["locomotive"] = new(200f, 20f, 15f, Engine, Foot: new(-12.05f, 11.15f, -1.6f, 1.6f)),
        // The set pieces' works, all TUNE; the landmarks they serve stand.
        ["hydro_powerhouse"] = new(150f, 0f, 0f, Works),
        ["transformer_yard"] = new(60f, 25f, 15f, Works),
        ["pylon"] = new(40f, 0f, 0f, Mast),
        ["signal_box"] = new(40f, 0f, 0f, House),
        ["tool_house"] = new(20f, 0f, 0f, Small),
        ["vent_house"] = new(60f, 0f, 0f, House, new Vector3(-3.2f, 16f, -5.4f), Foot: new(-5.35f, 7.6f, -6.7f, 3.85f)),
        ["tie_stack"] = new(15f, 0f, 0f, Timber),
        // The town road's trestle, bay by bay, with a car's hit points.
        ["trestle_bay"] = new(40f, 0f, 0f, Timber),
        ["trestle_ramp"] = new(40f, 0f, 0f, Timber),
        // The farms, lumber camps and hideouts (farms.py), all TUNE.
        ["farmhouse"] = new(60f, 0f, 0f, House, Foot: Round(9f)),
        ["bank_barn"] = new(80f, 0f, 0f, House, Foot: Round(16f)),
        ["springhouse"] = new(20f, 0f, 0f, Small, Foot: Round(4f)),
        ["corn_crib"] = new(15f, 0f, 0f, Small, Foot: Round(5f)),
        ["silo"] = new(30f, 0f, 0f, Mast, Foot: Round(4f)),
        ["chicken_house"] = new(15f, 0f, 0f, Small, Foot: Round(5f)),
        ["wagon_shed"] = new(20f, 0f, 0f, Small, Foot: Round(7f)),
        ["pump_trough"] = new(5f, 0f, 0f, Small, Foot: Round(2f)),
        ["fence_split"] = new(5f, 0f, 0f, Timber, Foot: Round(12f)),
        ["fence_wire"] = new(5f, 0f, 0f, Timber, Foot: Round(12f)),
        ["sawmill"] = new(60f, 0f, 0f, Works, new Vector3(19.6f, 15.7f, -0.4f), Foot: Round(22f)),
        ["log_deck"] = new(15f, 0f, 0f, Timber, Foot: Round(10f)),
        ["lumber_stacks"] = new(15f, 0f, 0f, Timber, Foot: Round(9f)),
        ["bunkhouse"] = new(40f, 0f, 0f, House, Foot: Round(11f)),
        ["cookhouse"] = new(40f, 0f, 0f, House, Foot: Round(9f)),
        ["camp_stable"] = new(20f, 0f, 0f, House, Foot: Round(9f)),
        ["log_loader"] = new(20f, 0f, 0f, Small, Foot: Round(7f)),
        ["log_car"] = new(20f, 0f, 0f, Small, Foot: Round(8f)),
        ["tipple_ruin"] = new(60f, 0f, 0f, Works, Foot: Round(20f)),
        ["mine_portal"] = new(30f, 0f, 0f, Small, Foot: new(-10.4f, 10.4f, -14f, 10f)),
        ["still"] = new(15f, 12f, 10f, Fuel, Foot: Round(5f)),
        ["plane_shelter"] = new(40f, 0f, 0f, House, Foot: Round(21f)),
        ["fuel_dump"] = new(20f, 25f, 20f, Fuel, Foot: Round(6f)),
        ["lookout"] = new(15f, 0f, 0f, Mast, Foot: Round(4f)),
        ["radio_mast"] = new(20f, 0f, 0f, Mast, Foot: Round(6f)),
        // A biome's sortie models (sortie.py, BiomeProfile.Sortie). The battery has the chapter AA gun's 30 hit points.
        // Each dump part keeps the numbers of the tent or crate it stands in for.
        ["flak_pit"] = new(30f, 0f, 0f, Ammo, Gun: BatteryRig),
        // The light gun has C5's maagun01's 30 hit points (destroy_aagun01's health).
        ["mg_nest"] = new(30f, 0f, 0f, Ammo, Gun: NestRig),
        ["dump_stack"] = new(10f, 20f, 12f, Ammo, Foot: Centred(2.5f, 1.65f)),
        ["dump_tarp"] = new(15f, 0f, 0f, Small, Foot: Centred(2.95f, 2.6f)),
        ["dump_drums"] = new(15f, 0f, 0f, Fuel, Foot: Centred(2.1f, 2.2f)),
        // The train's gun cars (sortie.py) take a car's hit points; their ready rounds cook off.
        ["flak_car"] = new(40f, 0f, 0f, Ammo, Gun: FlakCarRig),
        ["quad_car"] = new(40f, 0f, 0f, Ammo, Gun: QuadCarRig),
        ["viaduct_bay"] = Landmark,
        ["viaduct_pier_4"] = Landmark,
        ["viaduct_pier_8"] = Landmark,
        ["viaduct_pier_12"] = Landmark,
        ["viaduct_pier_16"] = Landmark,
        ["viaduct_pier_20"] = Landmark,
        ["viaduct_pier_24"] = Landmark,
        ["viaduct_pier_28"] = Landmark,
        ["viaduct_pier_32"] = Landmark,
        ["viaduct_starling"] = Landmark,
        ["viaduct_abutment"] = Landmark,
        ["tunnel_portal"] = Landmark,
        ["tunnel_portal_small"] = Landmark,
        ["tunnel_lining"] = Landmark,
        ["tunnel_lining_small"] = Landmark,
        ["tunnel_lining_mouth"] = Landmark,
        ["tunnel_lining_mouth_small"] = Landmark,
        ["dam_block_10"] = Landmark,
        ["dam_block_20"] = Landmark,
        ["dam_block_30"] = Landmark,
        ["dam_block_40"] = Landmark,
        ["dam_block_50"] = Landmark,
        ["dam_spillway_30"] = Landmark,
        ["dam_spillway_40"] = Landmark,
        ["dam_spillway_50"] = Landmark,
        ["dam_abutment"] = Landmark,
        ["dam_intake"] = Landmark,
        ["quay_bay"] = Landmark,
        ["pier_bay"] = Landmark,
        // Its lantern's glass is harbour.py's, 9 m over the deck: a harbour light, green to starboard of the way in.
        ["pier_head"] = Landmark with { Lamp = new(new Vector3(5f, 9.03f, 0f), 0.36f, 0.4f, HarbourGreen) },
        ["yard_street"] = Landmark,
        ["yard_track"] = Landmark,
        ["buffer_stop"] = Landmark,
        // The harbour's works (harbour.py), all TUNE. The tank has C4's helium dock tanks' 60 hit points. The steamer has
        // twice the 75 of C1B's freighter, whose hold alone they are.
        ["transit_shed"] = new(80f, 0f, 0f, House, Foot: new(-32.6f, 32.6f, -14.8f, 14.8f)),
        ["harbour_crane"] = new(60f, 0f, 0f, Small, Foot: Centred(5.6f, 6f)),
        ["oil_tank"] = new(60f, 35f, 40f, Fuel, Foot: Centred(19f, 18f)),
        ["freighter"] = new(150f, 0f, 0f, Works, Foot: Centred(51f, 7.2f)),
        // The fort (fort.py), all TUNE. The magazine goes up as twice a fuel dump.
        ["fort_wall"] = new(60f, 0f, 0f, House, Foot: new(-8f, 8f, -0.45f, 1.55f)),
        ["fort_gate"] = new(80f, 0f, 0f, House, Foot: new(-8f, 8f, -3f, 2f)),
        ["fort_tower"] = new(80f, 0f, 0f, House, Gun: TowerRig, Foot: Centred(4.6f, 4.6f)),
        ["fort_barracks"] = new(60f, 0f, 0f, House, Foot: new(-16f, 16f, -4.5f, 6.9f)),
        ["fort_magazine"] = new(100f, 50f, 40f, Ammo, Foot: new(-10f, 10f, -9f, 13.9f)),
        // The ruins (ruins.py), all TUNE. The pyramid is a hill of rubble no gun takes down.
        ["mission_church"] = new(150f, 0f, 0f, Stone, Foot: new(-14.2f, 12.5f, -32.4f, 20f)),
        ["mission_arcade"] = new(60f, 0f, 0f, Stone, Foot: new(-8f, 8f, -5.6f, 4f)),
        ["mission_cells"] = new(40f, 0f, 0f, Stone, Foot: new(-8f, 8f, -5.6f, 4f)),
        ["mission_wall"] = new(20f, 0f, 0f, Stone, Foot: new(-8f, 8f, -0.5f, 0.5f)),
        ["mission_well"] = new(20f, 0f, 0f, Stone, Foot: Centred(3.4f, 3.4f)),
        ["mission_cross"] = new(10f, 0f, 0f, Stone, Foot: Centred(1.7f, 1.7f)),
        ["temple_pyramid"] = Landmark with { Foot = new(-30f, 48f, -48f, 37.4f) },
        ["temple_causeway"] = Landmark,
        ["temple_gate"] = new(100f, 0f, 0f, Stone, Foot: new(-15.6f, 15.6f, -3.7f, 3.7f)),
        ["temple_idol"] = new(30f, 0f, 0f, Stone, Foot: Centred(2.3f, 2.1f)),
        ["temple_shrine"] = new(60f, 0f, 0f, Stone, Foot: new(-7f, 7f, -7f, 9.2f)),
        ["temple_wall"] = new(30f, 0f, 0f, Stone, Foot: new(-8f, 8f, -0.9f, 0.9f)),
        // The burnt-out grain town and the abandoned ironworks (derelicts.py), all TUNE.
        ["burnt_elevator"] = new(150f, 0f, 0f, Stone, Foot: new(-17f, 10.7f, -5f, 8f)),
        ["burnt_crib"] = new(40f, 0f, 0f, Stone, Foot: Centred(6.4f, 5.4f)),
        ["burnt_store"] = new(60f, 0f, 0f, Stone, Foot: new(-8f, 8f, -8.1f, 8.3f)),
        ["burnt_bank"] = new(80f, 0f, 0f, Stone, Foot: new(-6.7f, 6.7f, -6.7f, 8.9f)),
        ["burnt_house"] = new(20f, 0f, 0f, Stone, Foot: new(-5.3f, 8f, -4.5f, 5.3f)),
        ["burnt_church"] = new(30f, 0f, 0f, Stone, Foot: new(-4.9f, 4.9f, -10.3f, 10.7f)),
        ["burnt_tank"] = new(20f, 0f, 0f, TallRuin, Foot: Centred(4.1f, 4.1f)),
        ["burnt_street"] = Landmark,
        ["iron_furnace"] = new(150f, 0f, 0f, Stone, Foot: new(-22f, 13.7f, -6f, 8f)),
        ["iron_stack"] = new(120f, 0f, 0f, Stone, Foot: Centred(5.8f, 5.8f)),
        ["iron_chimney"] = new(60f, 0f, 0f, TallRuin, Foot: Centred(2.8f, 2.8f)),
        ["iron_hall"] = new(120f, 0f, 0f, Stone, Foot: Centred(20.2f, 7.9f)),
        ["iron_ovens"] = new(60f, 0f, 0f, Stone, Foot: new(-8f, 8f, -8f, 6.4f)),
        ["iron_stoves"] = new(80f, 0f, 0f, Stone, Foot: new(-11.2f, 12.4f, -3.3f, 7.2f)),
        ["iron_engine"] = new(60f, 0f, 0f, Stone, Foot: Centred(6.7f, 5.2f)),
        ["iron_slag"] = Landmark with { Foot = new(-26f, 26f, -15f, 15f) },
        // The towns' street lamps (setpieces.py), a pump trough's hit points; each tips over whole. Lamp is the lantern's
        // glass, just over the generator's lantern (STREET_LAMP_H less 0.6 to 0.15) or bulb (POLE_LAMP_H less 0.95 to 0.85).
        ["street_lamp"] = new(5f, 0f, 0f, Mast, Foot: Centred(0.3f, 0.3f), Lamp: new(new Vector3(0f, 4.22f, 0f), 0.3f, 0.2f)),
        ["pole_lamp"] = new(5f, 0f, 0f, Mast, Foot: new(-0.35f, 0.35f, -0.35f, 1.65f), Lamp: new(new Vector3(0f, 6.05f, 1.3f), 0.17f, 0.12f)),
        // The generated airfield's control tower (airfield.py) has the hit points C1 gives its airport buildings (s_build,
        // m_build). It is manned every night. Its lamp is the obstruction light, at the generator's LIGHT_Y.
        ["control_tower"] = new(60f, 0f, 0f, House, Lamp: new(new Vector3(0f, 20.2f, -0.9f), 0.17f, 0.16f, ObstructionRed), Manned: true),
    };

    private readonly AnimRuntime _runtime;
    private readonly int _seed;
    private readonly List<Live> _live = new();
    private readonly Dictionary<DestructibleRegistry.Instance, Live> _byPool = new();
    private readonly List<(float Due, Live Source)> _blasts = new();
    private readonly List<Throw> _throws = new();
    private readonly List<Fall> _falls = new();
    private readonly List<Topple> _topples = new();
    private readonly List<(float Due, string Effect, Vector3 At)> _later = new();
    private readonly List<Standing> _standing = new();
    private readonly List<(Live Live, Vector3 Glass)> _lamps = new();
    private readonly Dictionary<string, Queue<float>> _landed = new(StringComparer.Ordinal);
    private float _clock;
    private float _standingDue;

    private GeneratedModels(AnimRuntime runtime, int seed)
    {
        Name = "generated_models";
        _runtime = runtime;
        _seed = seed;
    }

    /// <summary>Where the model files and their textures are read from. The test assembly binds a folder off
    /// <c>res://</c>, which reads no model, since the glTF loader needs the engine.</summary>
    public static string Folder { get; internal set; } = "res://data/generated_models/models";

    /// <summary>Every model a world can place, intact and derelict, in a stable order.</summary>
    public static IReadOnlyList<string> Names { get; } = Specs.Keys
        .Concat(new[] { "barn", "grain_bin", "house", "windmill" }.Select(n => n + DerelictSuffix))
        .Concat(Enumerable.Range(2, ElevatorNames - 1).Select(k => $"elevator_concrete_{k}"))
        .Concat(Enumerable.Range(2, HouseNames - 1).Select(k => $"company_house_{k}"))
        .Append("farmhouse_2").ToArray();

    /// <summary>Every sound a model's death plays, which a session prewarms: a model is wired after the world build.</summary>
    public static IReadOnlyList<string> SoundNames { get; } = Names.SelectMany(SoundsOf).Select(s => s.Name).Distinct().ToArray();

    /// <summary>Each model wired here, in registration order.</summary>
    public IReadOnlyList<Live> Models => _live;

    /// <summary>The effects a model calls: the two damage stages and the death burst, in call order.</summary>
    public static ModelEffects EffectsOf(string model)
    {
        var fx = Specs[BaseOf(model)].Effects;
        return model.EndsWith(BorrowedSuffix, StringComparison.Ordinal) ? fx.Borrowed ?? fx : fx;
    }

    /// <summary>The original sound ids a model's death plays and when, in seconds: its class's
    /// (<see cref="ModelEffects.Sounds"/>), and a crate's for each pop. A pop's place and time are drawn per model,
    /// so its sound plays at the model's site at the middle of the draw.</summary>
    public static IReadOnlyList<(float At, string Name)> SoundsOf(string model)
    {
        var fx = EffectsOf(model);
        return (fx.Sounds ?? Array.Empty<(float, string)>())
            // A pop draws a crate's small blast, so it plays the crate's sound (box_gen_destroy's).
            .Concat(Enumerable.Range(0, fx.Pops).Select(p => (PopAt + (PopEvery * p) + (PopSpread / 2f), GroundBoom))).ToList();
    }

    /// <summary>The hit points a model is registered with.</summary>
    public static float HealthOf(string model) => Specs[BaseOf(model)].Health;

    /// <summary>The footprint stated for <paramref name="model"/>, which every placer lays it by. Null for one no
    /// kit lays. <see cref="Footprint"/> measures the file instead, which needs the engine, so no placer reads that.</summary>
    public static Footing? FootingOf(string model) => Specs.TryGetValue(BaseOf(model), out var spec) ? spec.Foot : null;

    /// <summary>Whether <paramref name="model"/> is a set piece's landmark, which has no hit points and is never
    /// registered as a destructible.</summary>
    public static bool Stands(string model) => Specs[BaseOf(model)].Health <= 0f;

    /// <summary>The point in <paramref name="model"/>'s frame a standing smoke effect rises from (the powerhouse stack's
    /// mouth, its file's <c>smoke0</c> node), or null.</summary>
    public static Vector3? SmokeOf(string model) => Specs[BaseOf(model)].Smoke;

    /// <summary>The intact model a placed name stands for: <c>barn_derelict</c> is a <c>barn</c>, and a numbered
    /// variant such as <c>elevator_concrete_2</c> is its <c>elevator_concrete</c>.</summary>
    public static string BaseOf(string model)
    {
        string m = FileOf(model);
        m = m.EndsWith(DerelictSuffix, StringComparison.Ordinal) ? m[..^DerelictSuffix.Length] : m;
        int cut = m.LastIndexOf('_');
        return cut > 0 && int.TryParse(m.AsSpan(cut + 1), out _) && Specs.ContainsKey(m[..cut]) ? m[..cut] : m;
    }

    /// <summary>A row of <paramref name="names"/> standing side by side from <paramref name="at"/> along +x, each
    /// clear of the last by its footprint plus <paramref name="gap"/> metres, on <paramref name="ground"/>. A group's
    /// name stands its parts at their offsets (<see cref="GeneratedKits.Groups"/>). A set piece's name stands its assembly from
    /// <see cref="SetPieceKit.Assembly"/>, run along +x. <c>model@dx:dz</c> stands off the row, at the last entry's
    /// point plus (dx, dz).</summary>
    public static List<GeneratedWorld.PlacedObject> Row(IEnumerable<string> names, Vector2 at, float gap,
        Func<float, float, float> ground)
    {
        var row = new List<GeneratedWorld.PlacedObject>();
        float x = at.X;
        var last = at;
        foreach (string entry in names)
        {
            string name = entry.Split('@')[0];
            if (entry.Contains('@', StringComparison.Ordinal))
            {
                var d = entry[(name.Length + 1)..].Split(':');
                if (d.Length == 2 && float.TryParse(d[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float dx)
                    && float.TryParse(d[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float dz) && Specs.ContainsKey(BaseOf(name)))
                    row.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, name, new Vector3(last.X + dx, ground(last.X + dx, last.Y + dz), last.Y + dz), 0f, 8f));
                continue;
            }
            float start = x;
            if (SetPieceKit.Assembly(name, s => ground(start + s, at.Y)) is { } set)
            {
                foreach (var p in set.Pieces.Where(p => Specs.ContainsKey(BaseOf(p.Model))))
                {
                    float px = x + p.Along, pz = at.Y + p.Across;
                    row.Add(float.IsNaN(p.Y)
                        ? new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(px, ground(px, pz), pz), p.Heading, 8f)
                        : new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(px, set.Datum + p.Y, pz), p.Heading, 8f, Origin: true));
                }
                last = new Vector2(x, at.Y);
                x += set.Length + gap;
                continue;
            }
            var parts = (GeneratedKits.Groups.TryGetValue(name, out var group) ? group : new[] { (Model: name, Offset: Vector2.Zero) })
                .Where(p => Specs.ContainsKey(BaseOf(p.Model)) && Footprint(p.Model) is not null)
                .Select(p => (p.Model, p.Offset, Box: Footprint(p.Model)!.Value)).ToList();
            if (parts.Count == 0)
                continue;
            x -= parts.Min(p => p.Offset.X + p.Box.Position.X);
            last = new Vector2(x, at.Y);
            foreach (var (model, offset, box) in parts)
            {
                float px = x + offset.X, pz = at.Y + offset.Y;
                float reach = Math.Max(Math.Max(-box.Position.X, box.End.X), Math.Max(-box.Position.Z, box.End.Z));
                row.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(px, ground(px, pz), pz), 0f, reach));
            }
            x += parts.Max(p => p.Offset.X + p.Box.End.X) + gap;
        }
        return row;
    }
    /// <summary>Registers a destructible on each placed root under <paramref name="root"/> and hides its hull meshes.
    /// Adds the node that steps them, or returns null when none is placed. Debris throws are drawn from
    /// <paramref name="seed"/> and each model's index, never the clock.</summary>
    public static GeneratedModels? Wire(AnimRuntime runtime, Node3D root, IReadOnlyList<Placed> placed, int seed)
    {
        // The name query also claims the root, which keeps the whole model out of the world merge.
        var anchored = placed.Select(p => (p, runtime.FindNodes(p.Root, root).FirstOrDefault())).ToList();
        foreach (var (p, _) in anchored.Where(a => a.Item2 == null))
            Log.Warn("world", $"generated model '{p.Root}' was not built, it stays scenery");
        return Wire(runtime, root, anchored.Where(a => a.Item2 != null).Select(a => (a.p, a.Item2!)).ToList(), seed, placed.Count);
    }

    /// <summary>Registers a destructible on each given root, built and indexed under <paramref name="root"/> after the
    /// bootstrap, as <see cref="Wire(AnimRuntime, Node3D, IReadOnlyList{Placed}, int)"/> does. One call's models pass
    /// their blasts among themselves only.</summary>
    public static GeneratedModels? Wire(AnimRuntime runtime, Node3D root, IReadOnlyList<(Placed Placed, Node3D Anchor)> placed, int seed) =>
        Wire(runtime, root, placed, seed, placed.Count);

    /// <summary>The template a placed model is copied from: the first root of <paramref name="model"/> a generated
    /// world built, or null where none stands.</summary>
    public static GameZNode? TemplateOf(GameZ gamez, string model) =>
        gamez.Generated?.Models.FirstOrDefault(p => p.Model == model) is { } p ? gamez.FindByName(p.Root) : null;

    /// <summary>The local transform standing <paramref name="model"/>'s footprint centre at <paramref name="at"/>
    /// facing <paramref name="heading"/> degrees, as a world build stands it on level ground.</summary>
    public static Transform3D StandAt(string model, Vector3 at, float heading) =>
        GeneratedWorld.Stand(Footprint(model) ?? new Aabb(), new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, at, heading, 0f), (_, _) => at.Y);

    /// <summary>Puts every texture <paramref name="stems"/> names into <paramref name="archive"/> under its gamez
    /// name; a missing file warns and draws the archive's fallback. A baked atlas is a JPEG and takes its
    /// <c>_n</c> normal map, which only the Enhanced world-lit arm draws. A tiling material is a PNG and has none.
    /// <paramref name="repaint"/> may answer another picture for a stem's.</summary>
    public static int AddTextures(TextureArchive archive, IEnumerable<string> stems, Func<string, Image, Image>? repaint = null)
    {
        int added = 0;
        foreach (string stem in stems)
        {
            bool baked = FileAccess.FileExists($"{Folder}/{stem}.jpg.bin");
            string path = baked ? $"{Folder}/{stem}.jpg.bin"
                : $"{(GeneratedEffects.IsStem(stem) ? GeneratedEffects.Folder : Folder)}/{stem}.png.bin";
            if ((baked ? ReadJpg(path) : GeneratedWorld.ReadPng(path)) is not { } image)
            {
                Log.Warn("world", $"generated models: no readable {path}");
                continue;
            }
            archive.AddGenerated(TextureOf(stem), TextureOf(stem), repaint?.Invoke(stem, image) ?? image, baked ? ReadJpg($"{Folder}/{stem}_n.jpg.bin") : null);
            added++;
        }
        return added;
    }

    /// <summary>Stands a smoke of our own at a world point for the session: <see cref="GeneratedEffects.StackSmoke"/>
    /// or <see cref="GeneratedEffects.HeapSmoke"/>. It is kept up while the camera is near (StepStanding).
    /// A model's stack needs no call, its <see cref="SmokeOf"/> point smokes while it stands.</summary>
    public void Stand(string effect, Vector3 at) => _standing.Add(new Standing(effect, null, at, null));

    /// <summary>A <see cref="WorldLights"/> source: each standing street lamp built lit (<see cref="Builder.Lit"/>) lights
    /// the ground about it. A dead one submits nothing.</summary>
    public void SubmitLamps(WorldLights lights)
    {
        foreach (var (live, glass) in _lamps)
        {
            if (!live.Died && live.Anchor.IsInsideTree())
                lights.AddLamp(live.Anchor.GlobalTransform * glass);
        }
    }

    /// <summary>Advances the debris throws and passes on every blast due by now. The fixed step calls it.</summary>
    public void Step(float dt)
    {
        _clock += dt;
        for (int i = 0; i < _later.Count; i++)
        {
            if (_later[i].Due > _clock)
                continue;
            var (_, effect, at) = _later[i];
            _later.RemoveAt(i--);
            _runtime.ExternalEffect?.Invoke(effect, at, null, false);
        }

        StepStanding();

        for (int i = _topples.Count - 1; i >= 0; i--)
        {
            var f = _topples[i];
            float t = _clock - f.Start;
            if (IsInstanceValid(f.Falling) && t < f.Seconds)
            {
                f.Falling.Transform = new Transform3D(new Basis(f.Axis, Tip(t, f.Seconds)), Vector3.Zero);
                continue;
            }

            // It lies: the wreck's own drawing takes over under the dust.
            _topples.RemoveAt(i);
            foreach (var (mesh, home, pose) in f.Borrowed.Where(b => IsInstanceValid(b.Mesh) && IsInstanceValid(b.Home)))
            {
                mesh.GetParent()?.RemoveChild(mesh);
                home.AddChild(mesh);
                mesh.Transform = pose;
            }
            if (IsInstanceValid(f.Falling))
                f.Falling.QueueFree();
            foreach (var mesh in f.Hidden.Where(m => IsInstanceValid(m)))
                mesh.Visible = true;
            if (IsInstanceValid(f.Frame) && f.Frame.IsInsideTree())
                _runtime.ExternalEffect?.Invoke(GeneratedEffects.CollapseDust, f.Frame.GlobalTransform * f.Lands, null, false);
        }

        for (int i = _throws.Count - 1; i >= 0; i--)
        {
            var t = _throws[i];
            float s = Math.Clamp((_clock - t.Start) / t.Seconds, 0f, 1f);
            if (!IsInstanceValid(t.Node))
            {
                _throws.RemoveAt(i);
                continue;
            }
            var at = t.From.Lerp(t.Rest.Origin, s) + (Vector3.Up * t.Apex * 4f * s * (1f - s));
            t.Node.Transform = new Transform3D(t.Rest.Basis * new Basis(t.Axis, t.Turn * (1f - s)), at);
            if (s >= 1f)
                _throws.RemoveAt(i);
        }

        for (int i = _falls.Count - 1; i >= 0; i--)
        {
            var f = _falls[i];
            float t = _clock - f.Start;
            if (!IsInstanceValid(f.Node))
            {
                _falls.RemoveAt(i);
                continue;
            }
            f.Node.Transform = f.Arc.At(t);
            if (!f.Landed && t >= f.Arc.Flight)
            {
                f.Landed = true;
                if (f.Node.GetParent() is Node3D frame && frame.IsInsideTree() && Free(f.Dust))
                    _runtime.ExternalEffect?.Invoke(f.Dust, frame.GlobalTransform * f.Arc.At(f.Arc.Flight).Origin, null, false);
            }
            if (t < f.Arc.Seconds)
                continue;
            _falls.RemoveAt(i);
            if (!_falls.Any(o => ReferenceEquals(o.Owner, f.Owner)))
            {
                // The pieces' summed place is the line a second run of the seed must print again.
                var sum = f.Owner.Debris.Aggregate(Vector3.Zero, (a, d) => a + d.Node.GlobalPosition);
                Log.Info("world", $"generated models: {f.Owner.Placed.Root}'s {f.Owner.Debris.Count} debris piece(s) at rest at {_clock:0.000} s, places sum {sum.X:0.000} {sum.Y:0.000} {sum.Z:0.000}");
            }
        }

        // A blast can kill a neighbour, whose own blast joins the list, so it is walked by index.
        for (int i = 0; i < _blasts.Count; i++)
        {
            if (_blasts[i].Due > _clock)
                continue;
            var source = _blasts[i].Source;
            _blasts.RemoveAt(i--);
            Blast(source);
        }
    }

    /// <summary>Steps with the world runtime off the session clock: per frame on a fixed or held clock.</summary>
    public override void _Process(double delta)
    {
        if (GameClock.Current is not { } clock || clock.AuthoredAnimationHeld
            || (clock.Mode == GameClock.RunMode.Realtime && !clock.Halted && !clock.SimHeld))
            return;
        for (int i = 0; i < clock.Steps; i++)
            Step(clock.Dt);
    }

    /// <summary>Steps with the world runtime on a realtime session's physics tick.</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (GameClock.Current is { Mode: GameClock.RunMode.Realtime } clock && clock.PhysicsDt(delta) is > 0f and var dt)
            Step(dt);
    }

    /// <summary>Removes this node's sink from the runtime it registered on.</summary>
    public override void _ExitTree() => _runtime.DestructibleDamaged -= OnDamaged;

    /// <summary>The angle a toppling model has tipped through <paramref name="t"/> seconds into a fall of
    /// <paramref name="seconds"/>. It gains speed as it leans, and lies flat at the end.</summary>
    internal static float Tip(float t, float seconds) => Mathf.Pi * 0.5f * MathF.Pow(Math.Clamp(t / seconds, 0f, 1f), 2.4f);

    /// <summary>A model's gun rig, or null for a model with no gun.</summary>
    internal static Rig? RigOf(string model) => Specs[BaseOf(model)].Gun;

    /// <summary>The standing model's box in its own frame, from its near mesh and its moving parts, or null where its file is missing.</summary>
    internal static Aabb? Footprint(string model)
    {
        if (Read(model) is not { } file || !file.ContainsKey("near0"))
            return null;
        return Box(file.Where(kv => kv.Key == "near0" || IsMoving(kv.Key)).SelectMany(kv => kv.Value));
    }

    /// <summary>A destructible part's definition, with the original's stage smoke and fire unless <paramref name="smokes"/> is
    /// off. Its death hides <paramref name="off"/>, shows <paramref name="on"/> and bursts at each of <paramref name="at"/>, all
    /// children of the pool's node. Over <paramref name="fade"/> seconds the hidden nodes burn away as a gas bag. Each of
    /// <paramref name="sounds"/> plays one of its ids at its time, and <paramref name="loop"/> sounds to the definition's end. The
    /// first burst repeats after <paramref name="again"/> seconds, and <paramref name="sag"/> moves the first node shown last.</summary>
    internal static AnimDefinition PartDefinition(string name, float health, IReadOnlyList<Vector3> at, IReadOnlyList<string> off, IReadOnlyList<string> on, float fade = 0f, string? origin = null,
        IReadOnlyList<(float At, string[] OneOf)>? sounds = null, string? loop = null, bool smokes = true,
        float again = 0f, (Transform3D From, Transform3D To, float Seconds)? sag = null)
    {
        Dictionary<string, object?> At(Vector3 p) => new() { ["x"] = p.X, ["y"] = p.Y, ["z"] = p.Z };
        var mid = At(at[0]);
        var bursts = at.SelectMany((p, n) => (fade > 0f ? Gas.Death.Take(Gas.Death.Count - n) : Small.Death).Select(b => (Effect: b, At: p))).ToList();
        // An effect lands at its node's drawn middle plus the offset, and a looping one burns at the node itself.
        // A meshless origin node standing on the first point makes both exact.
        string anchor = origin ?? off[0];
        var damage = new List<object?>
        {
            Event("If", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = 0f } }),
            Event("Elseif", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = health * 0.3f } }),
            smokes ? Call(Prop.Fire, anchor, mid) : null,
            Event("Elseif", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = health * 0.6f } }),
            smokes ? Call(Prop.Smoke, anchor, mid) : null,
            Event("Else", new()),
            Event("Endif", new()),
        };
        damage.RemoveAll(e => e == null);
        string site = origin ?? (on.Count > 0 ? on[0] : off[0]);
        var death = Sounds(sounds, site, mid, late: false).ToList();
        if (loop != null)
            death.Add(Event("SoundNode", new() { ["name"] = loop, ["active_state"] = true, ["translate"] = new Dictionary<string, object?> { ["AtNode"] = new Dictionary<string, object?> { ["name"] = site, ["pos"] = mid } } }));
        death.AddRange(on.Select(n => (object?)Active(n, true)));
        death.AddRange(off.Select(n => (object?)(fade > 0f ? Fade(n, fade) : Active(n, false))));

        // A fade holds the events after it for its whole run. A burning part's bursts are therefore timed from
        // the sequence's start, and play across the fade.
        for (int i = 0; i < bursts.Count; i++)
        {
            var burst = Call(bursts[i].Effect, site, At(bursts[i].At), i == 0 ? 0f : 0.1f);
            if (fade > 0f)
                burst["start"] = new Dictionary<string, object?> { ["offset"] = "Sequence", ["time"] = fade * i / bursts.Count };
            death.Add(burst);
        }

        if (fade == 0f)
            death.Add(Call(Prop.Smoke, site, mid, 0.2f));
        else
            death.AddRange(off.Select(n => (object?)Active(n, false)));
        if (again > 0f)
        {
            var second = Call(bursts[0].Effect, site, mid);
            second["start"] = new Dictionary<string, object?> { ["offset"] = "Sequence", ["time"] = again };
            death.Add(second);
        }

        death.AddRange(Sounds(sounds, site, mid, late: true));
        if (sag is { } s)
        {
            Dictionary<string, object?> Run(Vector3 from, Vector3 to) => new() { ["from"] = At(from), ["to"] = At(to) };
            death.Add(Event("ObjectMotionFromTo", new()
            {
                ["name"] = on[0],
                ["run_time"] = s.Seconds,
                ["translate"] = Run(s.From.Origin, s.To.Origin),
                ["rotate"] = Run(s.From.Basis.GetEuler(EulerOrder.Yxz), s.To.Basis.GetEuler(EulerOrder.Yxz)),
            }));
        }

        var def = new Dictionary<string, object?>
        {
            ["name"] = "pm_" + name,
            ["anim_name"] = "pm_" + name,
            ["activation"] = "WeaponHit",
            ["health"] = health,
            ["local_nodes_only"] = true,
            ["reset_state"] = new Dictionary<string, object?>
            {
                ["events"] = off.Select(n => (object?)Active(n, true)).Concat(on.Select(n => (object?)Active(n, false)))
                    .Concat(fade > 0f ? off.Select(n => (object?)Event("ObjectOpacityState", new() { ["node"] = n, ["state"] = false })) : Array.Empty<object?>()).ToList(),
            },
            ["sequences"] = new List<object?>
            {
                new Dictionary<string, object?> { ["name"] = "DAMAGE_SEQUENCE", ["seq_state"] = "Initial", ["events"] = damage },
            },
            ["unknown_seq"] = new Dictionary<string, object?> { ["name"] = "destroy_" + name, ["seq_state"] = "Initial", ["events"] = death },
        };
        return AnimDefinition.Parse(new AnimData(def), "generated:" + name);
    }

    // Hides the hull meshes of a model built outside Wire (AddNamed's), as Wire does for its own.
    internal static void HideHullsOf(Node3D root) => HideHulls(root);

    // A baked picture of the models' folder that no material names, such as a livery mask.
    internal static Image? Picture(string stem) => ReadJpg($"{Folder}/{stem}.jpg.bin");

    /// <summary>The gamez texture name of a model texture stem, prefixed so no chapter texture answers it.</summary>
    internal static string TextureOf(string stem) => "pm_" + stem;

    // A picture of the caller's own as a model texture stem's, for a material the folder holds no file for.
    internal static void AddPicture(TextureArchive archive, string stem, Image image) => archive.AddGenerated(TextureOf(stem), TextureOf(stem), image);

    /// <summary>The file nodes of <paramref name="model"/> that move on a running train, in file order. A car has its trucks
    /// (<c>truck0</c>). The locomotive adds its drivers (<c>axle0</c>) and each side's rods and crosshead (<c>rods0</c>, <c>main0</c>,
    /// <c>head0</c>). Each stands in the built model as a node of its name at its parts' middle, drawn about it.</summary>
    internal static IEnumerable<string> MovingOf(string model) => Read(model)?.Keys.Where(IsMoving) ?? Enumerable.Empty<string>();

    /// <summary>The animations <paramref name="model"/>'s file carries, each track on the plain name of the file node it
    /// moves. Null where it carries none.</summary>
    internal static AnimationLibrary? AnimationLibraryOf(string model) =>
        Read(model) != null && Animated.TryGetValue(FileOf(model), out var animated) ? animated.Library : null;

    /// <summary>The lowest elevation in degrees the part on <paramref name="node"/> swings its guns clear of its own base.
    /// Null where the model places no part there.</summary>
    internal static float? ClearOf(string model, string node) =>
        Read(model) != null && Clears.TryGetValue(FileOf(model), out var clears) && clears.TryGetValue(node, out float clear) ? clear : null;

    /// <summary>Drops every file read, so the next build reads the models as they stand on disk now.</summary>
    internal static void Forget()
    {
        Files.Clear();
        Marks.Clear();
        Clears.Clear();
        Animated.Clear();
        WindowFiles.Clear();
    }

    /// <summary>The windows <paramref name="model"/> lights at dusk and night, each a list of pane quads in its own frame.
    /// Null for a model that lights none: all but the houses and town buildings, and every derelict one. Read once from
    /// the generator's <c>&lt;model&gt;.panes.json</c>.</summary>
    internal static Vector3[][][]? WindowsOf(string model)
    {
        model = FileOf(model);
        if (!WindowFiles.TryGetValue(model, out var windows))
        {
            string path = $"{Folder}/{model}.panes.json";
            WindowFiles[model] = windows = FileAccess.FileExists(path) ? ParseWindows(FileAccess.GetFileAsString(path)) : null;
        }
        return windows;
    }

    /// <summary>A panes file's windows: <c>{"windows": [[[x0, y0, z0, ... x3, y3, z3], ...], ...]}</c>, each quad wound outward.</summary>
    internal static Vector3[][][] ParseWindows(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("windows").EnumerateArray().Select(w => w.EnumerateArray().Select(q =>
        {
            float[] f = q.EnumerateArray().Select(e => e.GetSingle()).ToArray();
            return Enumerable.Range(0, 4).Select(i => new Vector3(f[3 * i], f[(3 * i) + 1], f[(3 * i) + 2])).ToArray();
        }).ToArray()).ToArray();
    }

    /// <summary>The window set and the light a house standing at <paramref name="at"/> draws at dusk and night, or null
    /// where it stays dark. Drawn from its position as a C5 building's seed (<see cref="CityModels.Seed"/>), so a world
    /// lights the same houses every time.</summary>
    internal static (int Set, int Light)? WindowLight(Vector3 at)
    {
        uint seed = (uint)CityModels.Seed(at);
        if ((seed & 0xFFu) / 256f >= LitHouseShare)
            return null;
        float pick = ((seed >> 8) & 0xFFu) / 256f * Lights.Sum(l => l.Share);
        int light = 0;
        float below = Lights[0].Share;
        while (light < Lights.Length - 1 && pick >= below)
            below += Lights[++light].Share;
        return ((int)(seed >> 16) % WindowSets, light);
    }

    /// <summary>Whether a node groups a model's wreck. A marker's or an aim point's box leaves it out: a toppled wreck lies
    /// well clear of the standing model.</summary>
    internal static bool IsWreck(Node node) => node.Name.ToString() == DestroyedName;

    /// <summary>Whether window <paramref name="window"/> of <paramref name="count"/> is lit in window set
    /// <paramref name="set"/>. A set lights its share by a draw per window, and always its own first one. A manned model's
    /// lights all.</summary>
    internal static bool WindowLit(int set, int window, int count) =>
        set == EveryWindow || window == set % count || Unit(set, window, 0) < LitWindowShare;

    private static bool IsMoving(string node) => node.TrimEnd("0123456789".ToCharArray()) is "truck" or "axle" or "rods" or "main" or "head"
        && char.IsDigit(node[^1]);

    private static Aabb? Box(IEnumerable<Part> parts)
    {
        Aabb? box = null;
        foreach (var p in parts.SelectMany(part => part.Points))
            box = box is { } b ? b.Expand(p) : new Aabb(p, Vector3.Zero);
        return box;
    }

    private static GeneratedModels? Wire(AnimRuntime runtime, Node3D root, IReadOnlyList<(Placed Placed, Node3D Anchor)> anchored, int seed, int asked)
    {
        if (anchored.Count == 0)
            return null;
        var models = new GeneratedModels(runtime, seed);
        var defs = new Dictionary<string, AnimDefinition>(StringComparer.Ordinal);
        foreach (var (p, anchor) in anchored)
        {
            HideHulls(anchor);
            Lod(anchor);
            var spec = Specs[BaseOf(p.Model)];
            if (spec.Health <= 0f)
                continue;
            if (!defs.TryGetValue(p.Model, out var def))
                defs[p.Model] = def = DefinitionFor(p.Model, spec, EffectsOf(p.Model), Footprint(p.Model)?.Size.Y ?? 4f);
            var pool = runtime.Destructibles.Register(def, anchor, spec.Health);
            var debris = new List<(Node3D Node, Transform3D Pose)>();
            if (anchor.FindChild(DestroyedName, recursive: false, owned: false) is Node3D destroyed)
            {
                foreach (var child in destroyed.GetChildren())
                {
                    if (child is Node3D piece && piece.Name.ToString().StartsWith("pm_debris", StringComparison.Ordinal))
                        debris.Add((piece, piece.Transform));
                }
            }

            var live = new Live(p, pool, spec, debris, anchor);
            models._live.Add(live);
            models._byPool[pool] = live;

            // A stack smokes while its model stands.
            if (spec.Smoke is { } mouth)
                models._standing.Add(new Standing(GeneratedEffects.StackSmoke, anchor, mouth, live));

            // A street lamp built lit lights the ground while it stands.
            if (spec.Lamp is { Signal: null } glass && anchor.FindChild(HealthyName, recursive: false, owned: false)?.FindChild(LampName, recursive: false, owned: false) != null)
                models._lamps.Add((live, glass.At));
        }

        runtime.DestructibleDamaged += models.OnDamaged;
        root.AddChild(models);
        Log.Info("world", $"generated models: {models._live.Count} of {asked} destructible, {defs.Count} definition(s) built in code");
        return models;
    }

    // A JPEG file as an image, or null where it is missing or unreadable.
    private static Image? ReadJpg(string path)
    {
        if (!FileAccess.FileExists(path))
            return null;
        var image = new Image();
        return image.LoadJpgFromBuffer(FileAccess.GetFileAsBytes(path)) == Error.Ok ? image : null;
    }

    // The model whose file a placed name is read from: the name without its borrowed-effects suffix.
    private static string FileOf(string model) =>
        model.EndsWith(BorrowedSuffix, StringComparison.Ordinal) ? model[..^BorrowedSuffix.Length] : model;

    // A model file's mesh nodes by name, read once. Each part is one surface with its material and triangles.
    // Triangles are wound outward the gamez way: (b - a) x (c - a) points along the vertex normals.
    private static Dictionary<string, List<Part>>? Read(string model)
    {
        model = FileOf(model);
        if (Files.TryGetValue(model, out var cached))
            return cached;
        string path = $"{Folder}/{model}.glb.bin";
        Dictionary<string, List<Part>>? parts = null;
        if (!Folder.StartsWith("res://", StringComparison.Ordinal))
            return Files[model] = null;
        var state = new GltfState();
        var document = new GltfDocument();
        if (FileAccess.FileExists(path) && document.AppendFromBuffer(FileAccess.GetFileAsBytes(path), string.Empty, state) == Error.Ok)
        {
            parts = new Dictionary<string, List<Part>>(StringComparer.Ordinal);
            var meshes = state.GetMeshes();
            var marks = Marks[model] = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            foreach (var node in state.GetNodes())
            {
                if (node.Mesh < 0)
                    marks[node.OriginalName] = node.Position;
                if (node.Mesh < 0 || node.Mesh >= meshes.Count || meshes[node.Mesh].Mesh is not { } importer)
                    continue;
                var list = new List<Part>();
                for (int s = 0; s < importer.GetSurfaceCount(); s++)
                    list.Add(PartOf(importer.GetSurfaceArrays(s), importer.GetSurfaceMaterial(s)?.ResourceName ?? string.Empty));
                parts[node.OriginalName] = list;
            }
            if (state.GetAnimations().Count > 0)
                Animated[model] = AnimationsOf(model, document, state);
            Mount(model, parts, marks);
        }
        else
        {
            Log.Warn("world", $"generated models: {path} is missing or not a glTF binary");
        }
        Files[model] = parts;
        return parts;
    }

    // Places the part kit's parts on a model's mounts (<model>_mounts.json.bin), each at every place its mount lists. A piece
    // joins the node of its name, so a nacelle and its struts draw as one. A model with no mounts file is as baked.
    private static void Mount(string model, Dictionary<string, List<Part>> parts, Dictionary<string, Vector3> marks)
    {
        string path = $"{Folder}/{model}_mounts.json.bin";
        if (!FileAccess.FileExists(path))
            return;
        if (Read(PartsKit) is not { } kit)
        {
            Log.Warn("world", $"generated models: {model} places parts, and the part kit is missing");
            return;
        }

        var clears = Clears[model] = new Dictionary<string, float>(StringComparer.Ordinal);
        using var file = System.Text.Json.JsonDocument.Parse(FileAccess.GetFileAsString(path));
        foreach (var mount in file.RootElement.EnumerateArray())
        {
            string part = mount.GetProperty("part").GetString()!;
            var places = mount.GetProperty("places").EnumerateArray().Select(Place).ToArray();
            if (mount.GetProperty("clear").ValueKind == System.Text.Json.JsonValueKind.Number)
                clears[mount.GetProperty("node").GetString()!] = mount.GetProperty("clear").GetSingle();
            foreach (var name in mount.GetProperty("names").EnumerateObject())
            {
                string piece = $"{part}__{name.Name}", node = name.Value.GetString()!;
                if (kit.TryGetValue(piece, out var surfaces))
                {
                    if (!parts.TryGetValue(node, out var list))
                        parts[node] = list = new List<Part>();
                    foreach (var place in places)
                    {
                        // A strut is stretched to its length, so its normals take the inverse transpose.
                        var turn = place.Basis.Inverse().Transposed();
                        list.AddRange(surfaces.Select(s => s with { Points = s.Points.Select(v => place * v).ToArray(), Normals = s.Normals.Select(n => (turn * n).Normalized()).ToArray() }));
                    }
                }
                else if (Marks[PartsKit].TryGetValue(piece, out var mark))
                {
                    marks[node] = places[0] * mark;
                }
            }
        }
    }

    // A mount's place: its foot, then its frame's three rows.
    private static Transform3D Place(System.Text.Json.JsonElement place)
    {
        float[] v = place.EnumerateArray().Select(e => e.GetSingle()).ToArray();
        return new(new Basis(new Vector3(v[3], v[6], v[9]), new Vector3(v[4], v[7], v[10]), new Vector3(v[5], v[8], v[11])), new Vector3(v[0], v[1], v[2]));
    }

    // Godot's own glTF import builds the animations, generating the file's scene once and freeing it. Each track is put
    // on the name of the file node it moves, which is that node's name in the built hull too.
    private static (AnimationLibrary, Dictionary<string, Transform3D>) AnimationsOf(string model, GltfDocument document, GltfState state)
    {
        var library = new AnimationLibrary();
        var rests = new Dictionary<string, Transform3D>(StringComparer.Ordinal);
        var scene = document.GenerateScene(state);
        try
        {
            var byPath = state.GetNodes().ToDictionary(n => n.GetSceneNodePath(state, false).ToString(), StringComparer.Ordinal);
            foreach (var player in scene.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>())
            {
                foreach (string name in player.GetAnimationList())
                {
                    var animation = player.GetAnimation(name);
                    for (int t = animation.GetTrackCount() - 1; t >= 0; t--)
                    {
                        var path = animation.TrackGetPath(t);
                        if (!byPath.TryGetValue(path.GetConcatenatedNames(), out var node))
                        {
                            Log.Warn("world", $"generated models: {model}'s animation '{name}' moves '{path}', which is no node of the file; the track is dropped");
                            animation.RemoveTrack(t);
                            continue;
                        }
                        string property = path.GetConcatenatedSubNames();
                        animation.TrackSetPath(t, property.Length > 0 ? $"{node.OriginalName}:{property}" : node.OriginalName);
                        rests[node.OriginalName] = node.Xform;
                    }
                    library.AddAnimation(name, animation);
                }
            }
        }
        finally
        {
            scene.Free();
        }
        Log.Info("world", $"generated models: {model} carries {library.GetAnimationList().Count} animation(s), moving [{string.Join(",", rests.Keys)}]");
        return (library, rests);
    }

    private static Part PartOf(Godot.Collections.Array arrays, string material)
    {
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uvs = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil
            ? new Vector2[points.Length] : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var index = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
            ? Enumerable.Range(0, points.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        for (int i = 0; i + 2 < index.Length; i += 3)
        {
            var (a, b, c) = (points[index[i]], points[index[i + 1]], points[index[i + 2]]);
            var n = normals.Length == points.Length ? normals[index[i]] + normals[index[i + 1]] + normals[index[i + 2]] : Vector3.Zero;
            if ((b - a).Cross(c - a).Dot(n) < 0f)
                (index[i + 1], index[i + 2]) = (index[i + 2], index[i + 1]);
        }
        string stem = material.Split('.')[0];
        return new Part(stem, material.EndsWith(".cutout", StringComparison.Ordinal), points,
            normals.Length == points.Length ? normals : new Vector3[points.Length], uvs, index);
    }

    // Each hull node draws its mesh while the world builds it, for its colliders; the mesh itself is hidden. Its
    // colliders follow the hull node's own visibility, not the mesh's (WorldCollision).
    private static void HideHulls(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && node.Name.ToString().Contains("collision", StringComparison.Ordinal))
            {
                mesh.Visible = false;
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            HideHulls(child);
        }
    }

    // Each near mesh hides past LodMetres and each far one nearer, by Godot's visibility range on the drawn meshes.
    // The lit panes give way to their glow points there too. They and the lamp glass, drawn at every distance, cast no shadow.
    private static void Lod(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh)
            {
                string name = node.Name.ToString();
                if (name is FarName or WreckFarName or LitFarName)
                    mesh.VisibilityRangeBegin = LodMetres;
                else if (name is LitName or LampName)
                {
                    mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    mesh.VisibilityRangeEnd = name == LitName ? LodMetres : 0f;
                }
                else if (name is "pm_near" or "pm_wreck" or RigYaw or RigPitch || name.StartsWith("pm_debris", StringComparison.Ordinal))
                    mesh.VisibilityRangeEnd = LodMetres;
            }
            Lod(child);
        }
    }

    // The code-built definition. The reset state and the death swap name the two role groups. The damage stages call
    // the stage pair at 0.6 and 0.3 of the hit points, lowest first. The death calls its burst 0.1 s apart.
    private static AnimDefinition DefinitionFor(string model, Spec spec, ModelEffects fx, float height)
    {
        var mid = new Dictionary<string, object?> { ["x"] = 0f, ["y"] = height * 0.4f, ["z"] = 0f };
        // A set of our own plays no stage on the hit that kills: the chapter's fire puff would hang over our blast.
        var damage = new List<object?>
        {
            Event("If", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = fx.Borrowed == null ? spec.Health * 0.3f : 0f } }),
        };
        if (fx.Borrowed != null)
            damage.Add(Event("Elseif", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = spec.Health * 0.3f } }));
        damage.AddRange(new object?[]
        {
            Call(fx.Fire, HealthyName, mid),
            Event("Elseif", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = spec.Health * 0.6f } }),
            Call(fx.Smoke, HealthyName, mid),
            Event("Else", new()),
            Event("Endif", new()),
        });
        var death = new List<object?> { Active(HealthyName, false), Active(DestroyedName, true) };

        // The sounds play once a model, not once a burst site, so a street dying at once sounds as many chapter buildings would.
        var sounds = SoundsOf(model).Select(s => (s.At, new[] { s.Name })).ToList();
        death.AddRange(Sounds(sounds, SiteName, mid, late: false));

        // An effect of our own is called when the model dies, at each place it burns (OnDamaged).
        var calls = fx.Death.Where(n => !GeneratedEffects.Owns(n)).ToArray();
        for (int i = 0; i < calls.Length; i++)
            death.Add(Call(calls[i], SiteName, mid, i == 0 ? 0f : 0.1f));
        death.AddRange(Sounds(sounds, SiteName, mid, late: true));
        var def = new Dictionary<string, object?>
        {
            ["name"] = "pm_" + model,
            ["anim_name"] = "pm_" + model,
            ["activation"] = "WeaponHit",
            ["health"] = spec.Health,
            ["local_nodes_only"] = true,
            ["reset_state"] = new Dictionary<string, object?> { ["events"] = new List<object?> { Active(HealthyName, true), Active(DestroyedName, false) } },
            // The extraction's layout: the damage record first in `sequences`, the array's last in `unknown_seq`.
            ["sequences"] = new List<object?>
            {
                new Dictionary<string, object?> { ["name"] = "DAMAGE_SEQUENCE", ["seq_state"] = "Initial", ["events"] = damage },
            },
            ["unknown_seq"] = new Dictionary<string, object?> { ["name"] = "destroy_" + model, ["seq_state"] = "Initial", ["events"] = death },
        };
        return AnimDefinition.Parse(new AnimData(def), "generated:" + model);
    }

    // A node's subtree fading out over the seconds (OBJECT_OPACITY_FROM_TO), which also drops its colliders at the end.
    private static Dictionary<string, object?> Fade(string node, float seconds) =>
        Event("ObjectOpacityFromTo", new()
        {
            ["node"] = node,
            ["opacity_from"] = new Dictionary<string, object?> { ["opacity"] = 1f },
            ["opacity_to"] = new Dictionary<string, object?> { ["opacity"] = 0f },
            ["run_time"] = seconds,
        });

    private static Dictionary<string, object?> Active(string node, bool state) =>
        Event("ObjectActiveState", new() { ["node"] = node, ["state"] = state });

    private static Dictionary<string, object?> Call(string name, string node, Dictionary<string, object?> at, float after = 0f) =>
        Event("CallAnimation", new()
        {
            ["name"] = name,
            ["parameters"] = new Dictionary<string, object?> { ["AtNode"] = new Dictionary<string, object?> { ["node"] = node, ["position"] = at } },
        }, after);

    // A death's SOUND events at the node. Those due at the death go before the bursts' waits. The late ones go last, in
    // time order and timed from the sequence's start, so neither delays the rest.
    private static IEnumerable<object?> Sounds(IEnumerable<(float At, string[] OneOf)>? sounds, string node, Dictionary<string, object?> at, bool late) =>
        (sounds ?? Enumerable.Empty<(float At, string[] OneOf)>()).Where(s => (s.At > 0f) == late).OrderBy(s => s.At)
            .SelectMany(s => OneOf(s.OneOf, node, at, late ? s.At : 0f));

    // A one-shot SOUND of one of the names at the node, `time` s into the sequence. Several go through the
    // original's own ladder of equal RANDOM_WEIGHTs (zep_engine_boom's and the gas bags' "sound" sequences).
    private static IEnumerable<object?> OneOf(IReadOnlyList<string> names, string node, Dictionary<string, object?> at, float time)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (names.Count > 1)
            {
                yield return i == 0 ? Event("If", new() { ["condition"] = new Dictionary<string, object?> { ["RandomWeight"] = 1f / names.Count } })
                    : i < names.Count - 1 ? Event("Elseif", new() { ["condition"] = new Dictionary<string, object?> { ["RandomWeight"] = 1f / names.Count } })
                    : Event("Else", new());
            }

            var sound = Event("Sound", new() { ["name"] = names[i], ["at_node"] = new Dictionary<string, object?> { ["name"] = node, ["pos"] = at } });
            if (time > 0f)
                sound["start"] = new Dictionary<string, object?> { ["offset"] = "Sequence", ["time"] = time };
            yield return sound;
        }

        if (names.Count > 1)
            yield return Event("Endif", new());
    }

    private static Dictionary<string, object?> Event(string kind, Dictionary<string, object?> payload, float after = 0f) => new()
    {
        ["start"] = after > 0f ? new Dictionary<string, object?> { ["offset"] = "Event", ["time"] = after } : null,
        ["data"] = new Dictionary<string, object?> { [kind] = payload },
    };

    // A footprint about the middle, by its half sizes, and one known only by its reach.
    private static Footing Centred(float x, float z, float? camp = null) => new(-x, x, -z, z, camp);

    private static Footing Round(float reach) => Centred(reach, reach);

    // A uniform draw in [0, 1) from the world seed, the model's index and a draw number, so a throw never reads the clock.
    private static float Unit(int seed, int index, int draw)
    {
        uint h = ((uint)seed * 0x9E3779B1u) ^ ((uint)index * 0x85EBCA77u) ^ ((uint)draw * 0xC2B2AE3Du);
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return (h >> 8) / 16777216f;
    }

    // A set of our own over the chapter set it replaces: the death's effects and the one a debris piece lands in.
    private static ModelEffects Ours(ModelEffects borrowed, string landing, params string[] death) =>
        new(borrowed.Smoke, borrowed.Fire, death, landing, borrowed, Sounds: borrowed.Sounds);

    // Whether a copy of a landing effect is free. A piece landing past its pool goes without, since taking a
    // copy would end another piece's dust in mid air.
    private bool Free(string effect)
    {
        if (!GeneratedEffects.Owns(effect))
            return true;
        if (!_landed.TryGetValue(effect, out var recent))
            _landed[effect] = recent = new Queue<float>();
        while (recent.Count > 0 && _clock - recent.Peek() > GeneratedEffects.SecondsOf(effect))
            recent.Dequeue();
        if (recent.Count >= GeneratedEffects.SlotsOf(effect))
            return false;
        recent.Enqueue(_clock);
        return true;
    }

    // Keeps the standing smokes near the camera up: each is called again as its last call stops emitting. Two calls
    // of one smoke overlap, so half an effect's pool can stand at once, the nearest first.
    private void StepStanding()
    {
        if (_standing.Count == 0 || _clock < _standingDue)
            return;
        _standingDue = _clock + 0.5f;
        _standing.RemoveAll(s => s.Owner is { Died: true });
        var eye = GetViewport()?.GetCamera3D()?.GlobalPosition;
        foreach (var group in _standing.GroupBy(s => s.Effect))
        {
            var near = group.Select(s => (Smoke: s, At: s.Place)).Where(p => p.At != null)
                .Select(p => (p.Smoke, At: p.At!.Value, Far: eye is { } e ? e.DistanceTo(p.At!.Value) : 0f))
                .Where(p => p.Far < StandingRange).OrderBy(p => p.Far).Take(GeneratedEffects.SlotsOf(group.Key) / 2);
            foreach (var (smoke, at, _) in near)
            {
                if (smoke.Due > _clock)
                    continue;
                smoke.Due = _clock + GeneratedEffects.StandingEvery;
                _runtime.ExternalEffect?.Invoke(smoke.Effect, at, null, false);
            }
        }
    }

    private void OnDamaged(DestructibleRegistry.Instance pool)
    {
        if (pool.Status != DestructibleRegistry.State.Destroyed || !_byPool.TryGetValue(pool, out var live) || live.Died)
            return;
        live.Died = true;
        var box = Footprint(live.Placed.Model) ?? new Aabb(new Vector3(-4f, 0f, -4f), new Vector3(8f, 4f, 8f));
        float height = box.Size.Y;
        var from = new Vector3(0f, height * 0.6f, 0f);
        var fx = EffectsOf(live.Placed.Model);
        string? dust = fx.Landing;
        Log.Info("world", $"generated models: {live.Placed.Root} died at {_clock:0.000} s, {live.Debris.Count} debris piece(s) thrown");

        if (live.Anchor.IsInsideTree())
        {
            // A long model burns at two or three places along it, each lit a quarter second after the last.
            bool alongX = box.Size.X >= box.Size.Z;
            float length = alongX ? box.Size.X : box.Size.Z;
            int sites = length >= ThreeSites ? 3 : length >= TwoSites ? 2 : 1;
            var middle = new Vector3(box.GetCenter().X, 0f, box.GetCenter().Z);
            for (int s = 0; s < sites; s++)
            {
                float along = (s - ((sites - 1) * 0.5f)) * length / sites;
                var at = live.Anchor.GlobalTransform * (middle + (alongX ? new Vector3(along, 0f, 0f) : new Vector3(0f, 0f, along)));
                foreach (string name in fx.Death.Where(GeneratedEffects.Owns))
                    _later.Add((_clock + (s * 0.25f), name, at));
            }

            // Drums going off: small blasts about the wreck in the two seconds after the first.
            for (int p = 0; p < fx.Pops; p++)
            {
                float U(int k) => Unit(_seed, live.Placed.Index, 900 + (p * 4) + k);
                var at = middle + new Vector3((U(0) - 0.5f) * box.Size.X, 0f, (U(1) - 0.5f) * box.Size.Z);
                _later.Add((_clock + PopAt + (PopEvery * p) + (PopSpread * U(2)), GeneratedEffects.SmallBlast, live.Anchor.GlobalTransform * at));
            }
        }

        for (int i = 0; i < live.Debris.Count; i++)
        {
            var (node, rest) = live.Debris[i];
            if (dust != null)
            {
                // A piece's weight is its longest side, read off the mesh it draws.
                float size = node.GetChildren().OfType<MeshInstance3D>().Select(m => m.GetAabb().GetLongestAxisSize()).DefaultIfEmpty(2f).Max();
                var arc = Arc.Draw(_seed, live.Placed.Index, i, rest, height, size);
                _falls.Add(new Fall(node, arc, _clock, dust, live));
                node.Transform = arc.At(0f);
                continue;
            }
            int draw = i * 8;
            var axis = new Vector3(Unit(_seed, live.Placed.Index, draw) - 0.5f, Unit(_seed, live.Placed.Index, draw + 1) - 0.5f,
                Unit(_seed, live.Placed.Index, draw + 2) - 0.5f);
            _throws.Add(new Throw(node, rest, from, _clock, 1.2f + (1.2f * Unit(_seed, live.Placed.Index, draw + 3)),
                (height * 0.5f) + 4f + (6f * Unit(_seed, live.Placed.Index, draw + 4)),
                axis.LengthSquared() > 1e-6f ? axis.Normalized() : Vector3.Up, Mathf.Tau * (1f + (2f * Unit(_seed, live.Placed.Index, draw + 5)))));
            node.Transform = new Transform3D(rest.Basis, from);
        }
        if (fx.Topple)
            StartTopple(live, height);
        if (live.Spec.BlastRadius > 0f && live.Spec.BlastDamage > 0f)
            _blasts.Add((_clock + BlastDelay, live));
    }

    // Tips the standing model's drawn meshes over from its foot, toward where its wreck lies. The wreck's meshes
    // stay hidden until it is down. Only a picture: the hulls swapped at the death. The meshes go home at the
    // landing. ponytail: not solid while it falls, and the stump pops back under the dust.
    private void StartTopple(Live live, float height)
    {
        var anchor = live.Anchor;
        if (!anchor.IsInsideTree() || anchor.FindChild(HealthyName, recursive: false, owned: false) is not Node3D healthy
            || anchor.FindChild(DestroyedName, recursive: false, owned: false) is not Node3D destroyed)
        {
            return;
        }

        // A lamp's glow stays with the hidden healthy group: a dead lamp is out before it falls.
        static IEnumerable<MeshInstance3D> Drawn(Node3D group) => group.GetChildren().OfType<Node3D>()
            .Where(n => !n.Name.ToString().StartsWith("pm_debris", StringComparison.Ordinal) && n.Name.ToString() != LampName)
            .SelectMany(n => n.GetChildren().OfType<MeshInstance3D>()).Where(m => m.Visible);

        var inverse = anchor.GlobalTransform.AffineInverse();
        var falling = new Node3D { Name = "pm_falling" };
        var borrowed = Drawn(healthy).Select(m => (Mesh: m, Home: m.GetParent(), Pose: m.Transform)).ToList();
        foreach (var (mesh, home, _) in borrowed)
        {
            // A holder each, so no mesh is renamed beside another of its name.
            var holder = new Node3D { Transform = inverse * mesh.GlobalTransform };
            home.RemoveChild(mesh);
            mesh.Transform = Transform3D.Identity;
            holder.AddChild(mesh);
            falling.AddChild(holder);
        }

        var hidden = Drawn(destroyed).ToList();
        var lies = hidden.Aggregate(Vector3.Zero, (a, m) => a + ((inverse * m.GlobalTransform) * m.GetAabb().GetCenter())) / Math.Max(hidden.Count, 1);
        var flat = new Vector3(lies.X, 0f, lies.Z);
        float bearing = Unit(_seed, live.Placed.Index, 800) * Mathf.Tau;
        var away = flat.LengthSquared() > 1f ? flat.Normalized() : new Vector3(MathF.Cos(bearing), 0f, MathF.Sin(bearing));
        foreach (var mesh in hidden)
            mesh.Visible = false;
        anchor.AddChild(falling);
        _topples.Add(new Topple(falling, borrowed, hidden, anchor, _clock, Math.Clamp(0.9f + (0.42f * MathF.Sqrt(height)), 1.2f, 3.6f),
            Vector3.Up.Cross(away).Normalized(), away * (height * 0.5f)));
    }

    // Full damage inside half the radius, falling to none at its edge, on every other standing model.
    private void Blast(Live source)
    {
        var at = source.Pool.Centre;
        foreach (var other in _live)
        {
            if (ReferenceEquals(other, source) || other.Pool.Status == DestructibleRegistry.State.Destroyed)
                continue;
            float d = other.Pool.Centre.DistanceTo(at), r = source.Spec.BlastRadius;
            if (d >= r)
                continue;
            float share = d <= r / 2f ? 1f : (r - d) / (r / 2f);
            _runtime.DamageAt(other.Pool.DamageNode, source.Spec.BlastDamage * share, source.Pool.LastShooter);
        }
    }

    /// <summary>One debris piece's fall from inside the dying model to the pose the wreck lays it in. It flies
    /// under gravity, bounces once and rests. A function of the seed and the piece alone, so two runs throw alike.</summary>
    internal readonly record struct Arc(Transform3D Rest, Vector3 From, float Lift, float Flight, float Hop, Vector3 Axis, float Turn)
    {
        /// <summary>Metres per second squared.</summary>
        public const float Gravity = 9.8f;

        // The share of the way a piece has covered when it first lands, and of its spin it still carries there.
        private const float Reach = 0.88f, Carry = 0.15f;

        /// <summary>Seconds from the throw to rest.</summary>
        public float Seconds => Flight + Hop;

        /// <summary>The arc of piece <paramref name="piece"/> of the model at <paramref name="index"/>. It starts
        /// inside a body <paramref name="height"/> metres tall, on the side it will lie. A piece
        /// <paramref name="size"/> metres long rises less and turns less the longer it is.</summary>
        public static Arc Draw(int seed, int index, int piece, Transform3D rest, float height, float size)
        {
            float U(int k) => Unit(seed, index, (piece * 8) + k);
            float weight = Math.Clamp(size / 4.5f, 0.25f, 1f);
            var from = new Vector3((rest.Origin.X * 0.3f) + ((U(0) - 0.5f) * 2f), height * (0.3f + (0.4f * U(1))), (rest.Origin.Z * 0.3f) + ((U(2) - 0.5f) * 2f));
            float lift = MathF.Sqrt(2f * Gravity * (2.5f + (5.5f * U(3))) * (1.25f - (0.5f * weight)));
            float impact = MathF.Sqrt((lift * lift) + (2f * Gravity * Math.Max(from.Y - rest.Origin.Y, 0f)));
            var axis = new Vector3(U(4) - 0.5f, U(5) - 0.5f, U(6) - 0.5f);
            return new Arc(rest, from, lift, (lift + impact) / Gravity, 2f * Math.Min(0.28f * impact, 4f) / Gravity,
                axis.LengthSquared() > 1e-6f ? axis.Normalized() : Vector3.Up, Mathf.Tau * (0.6f + (1.6f * U(7))) * (1.3f - (0.8f * weight)));
        }

        /// <summary>The piece's pose <paramref name="t"/> seconds after the throw, its rest pose from
        /// <see cref="Seconds"/> on.</summary>
        public Transform3D At(float t)
        {
            if (t >= Seconds)
                return Rest;
            t = Math.Max(t, 0f);
            float along, y, turn;
            if (t < Flight)
            {
                float s = t / Flight;
                (along, y, turn) = (Reach * s, From.Y + (Lift * t) - (0.5f * Gravity * t * t), Turn * (1f - ((1f - Carry) * s)));
            }
            else
            {
                // The bounce leaves the ground at the speed that lands it again after Hop seconds.
                float h = t - Flight, left = 1f - (h / Hop);
                (along, y, turn) = (1f - ((1f - Reach) * left * left), Rest.Origin.Y + (0.5f * Gravity * h * (Hop - h)), Turn * Carry * left * left);
            }
            var flat = From.Lerp(Rest.Origin, along);
            return new Transform3D(Rest.Basis * new Basis(Axis, turn), new Vector3(flat.X, y, flat.Z));
        }
    }

    /// <summary>A model's effect names, the one place each is written. Smoke plays at 0.6 of its hit points, fire
    /// at 0.3, and the death burst at zero. With <paramref name="Landing"/> the debris falls under gravity
    /// (<see cref="Arc"/>) and each piece calls that effect where it lands. The chapter set a set of our own
    /// replaced is <paramref name="Borrowed"/>. With <paramref name="Topple"/> the model tips over whole from its
    /// foot before its wreck shows. <paramref name="Pops"/> small blasts follow the death about the wreck. The death
    /// plays each of <paramref name="Sounds"/>, an original sound id that many seconds in, once for the model.</summary>
    public sealed record ModelEffects(string Smoke, string Fire, IReadOnlyList<string> Death, string? Landing = null, ModelEffects? Borrowed = null,
        bool Topple = false, int Pops = 0, IReadOnlyList<(float At, string Name)>? Sounds = null);

    /// <summary>One model a world placed: its name, the root node it was built as and its index among the world's
    /// objects, which seeds its throws.</summary>
    public sealed record Placed(string Model, string Root, int Index);

    /// <summary>One wired model: what was placed, its pool and its debris pieces at rest.</summary>
    public sealed class Live
    {
        internal Live(Placed placed, DestructibleRegistry.Instance pool, Spec spec, List<(Node3D Node, Transform3D Pose)> debris, Node3D anchor) =>
            (Placed, Pool, Spec, Debris, Anchor) = (placed, pool, spec, debris, anchor);

        public Placed Placed { get; }

        public DestructibleRegistry.Instance Pool { get; }

        /// <summary>Each debris piece and the pose it comes to rest in.</summary>
        public IReadOnlyList<(Node3D Node, Transform3D Pose)> Debris { get; }

        internal Spec Spec { get; }

        // The model's root node, whose frame its effects are placed in.
        internal Node3D Anchor { get; }

        internal bool Died { get; set; }
    }

    /// <summary>Appends placed models to one gamez. Materials and meshes are shared between placements.</summary>
    public sealed class Builder
    {
        private readonly GameZ _gamez;
        private readonly Dictionary<string, int> _materials = new(StringComparer.Ordinal);
        private readonly Dictionary<(string File, string Node, bool Twins), (int Mesh, Vector3 Centre)> _meshes = new();

        // A window light's material by its index in Lights.
        private readonly Dictionary<int, int> _lights = new();

        public Builder(GameZ gamez) => _gamez = gamez;

        /// <summary>Every model placed so far.</summary>
        public List<Placed> Placed { get; } = new();

        /// <summary>The texture stems the placed models draw, for <see cref="AddTextures"/>.</summary>
        public SortedSet<string> Stems { get; } = new(StringComparer.Ordinal);

        /// <summary>Whether a house lights its windows (<see cref="WindowsOf"/>, <see cref="WindowLight"/>) and a street lamp its
        /// glass: the flown sky is dusk or night. Off, no node, mesh or material is added for them.</summary>
        public bool Lit { get; init; }

        /// <summary>Appends <paramref name="o"/>'s model as a root node standing on <paramref name="ground"/> and
        /// returns its index, or null for a model with no file. <paramref name="index"/> names and seeds it.</summary>
        public int? Add(GeneratedWorld.PlacedObject o, int index, Func<float, float, float> ground)
        {
            string intact = BaseOf(o.Name);
            bool derelict = o.Name.EndsWith(DerelictSuffix, StringComparison.Ordinal);
            if (!Specs.ContainsKey(intact) || Read(o.Name) is not { } stand || Read(intact) is not { } wreck
                || Footprint(o.Name) is not { } box)
                return null;
            // A sited gun's hull hangs under its gun's node, as a chapter gun's does: the gunner's rounds and sight pass through it.
            int? near = Node("pm_near", o.Name, stand, "near0", false, false), hull = Node("pm_collision", o.Name, stand, "collision", false, true);
            var rig = Specs[intact].Gun;
            var standing = new List<int?>
            {
                near,
                rig?.Site != null ? null : hull,
                Node(FarName, o.Name, stand, "far", false, false),
                Node(UnlitName, o.Name, stand, "unlit", false, false),
                rig == null ? null : rig.Site != null ? GunSite(o.Name, stand, rig, hull) : Gun(o.Name, stand, rig),
            };
            standing.AddRange(stand.Keys.Where(IsMoving).Select(k => (int?)MovingPart(o.Name, stand, k)));
            if (Lit && WindowsOf(o.Name) is { } windows && (Specs[intact].Manned ? (EveryWindow, 0) : WindowLight(o.Position)) is { } lit)
                standing.AddRange(new int?[] { Panes(o.Name, windows, lit.Set, lit.Light, false), Panes(o.Name, windows, lit.Set, lit.Light, true) });
            if (Lit && Specs[intact].Lamp is { } glass)
                standing.Add(Lamp(intact, glass));
            int healthy = Group(HealthyName, true, standing.ToArray());
            var destroyedChildren = new List<int?>
            {
                Node("pm_wreck", intact, wreck, "wreck_near0", derelict, false),
                Node("pm_wreck_collision", intact, wreck, "wreck_collision", derelict, true),
            };
            for (int i = 0; wreck.ContainsKey($"debris{i}"); i++)
                destroyedChildren.Add(Node($"pm_debris{i}", intact, wreck, $"debris{i}", derelict, false, recentre: true));
            destroyedChildren.Add(Node(WreckFarName, intact, wreck, "wreck_far", derelict, false));
            int destroyed = Group(DestroyedName, false, destroyedChildren.ToArray());
            int site = Group(SiteName, true);
            string name = $"pm_{o.Name}_{index}";
            var local = o.Origin ? o.OriginTransform : GeneratedWorld.Stand(box, o, ground);
            var root = new GameZNode { Kind = "Object3d", Name = name, Index = _gamez.Nodes.Count, Appended = true, Local = local };
            root.Children.AddRange(new[] { healthy, destroyed, site });
            _gamez.Nodes.Add(root);
            Placed.Add(new Placed(o.Name, name, index));
            var fx = EffectsOf(o.Name);
            if (fx.Death.Append(fx.Smoke).Append(fx.Fire).Append(fx.Landing ?? string.Empty).Any(GeneratedEffects.Owns))
            {
                GeneratedEffects.Stage(_gamez);
                Stems.UnionWith(GeneratedEffects.Stems);
            }
            return root.Index;
        }

        /// <summary>Appends <paramref name="model"/> as a root named <paramref name="name"/>, its children the file's
        /// nodes under their own names, so a record can name them. A part with a hull is a group of its mesh, named <c>skin</c>, and the hull:
        /// <c>col_&lt;part&gt;</c>, a <c>col_&lt;part&gt;0..n</c> run, or <paramref name="hullOf"/>'s. The other
        /// <c>collision</c> hulls stand on the root, and each mark is an empty node. A part <paramref name="shown"/>
        /// refuses is built switched off; one it answers null for is not built. A node <paramref name="parentOf"/>
        /// names a parent for hangs under that part, whose own mesh then draws on a child named <c>body</c>.</summary>
        public int? AddNamed(string model, string name, Func<string, bool?> shown, Func<string, string?> hullOf, Func<string, string?> parentOf)
        {
            if (Read(model) is not { } parts)
                return null;
            var children = new List<int?>();
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            var parents = parts.Keys.Concat(Marks[FileOf(model)].Keys).Select(parentOf).OfType<string>().ToHashSet(StringComparer.Ordinal);

            // Each node's Local holds its place in the model's frame. One hung under a part is re-expressed in that part's
            // frame, so a moving part carries its children and marks with it.
            var frames = new Dictionary<int, Transform3D>();
            void Place(string node, int index)
            {
                frames[index] = _gamez.Nodes[index].Local ?? Transform3D.Identity;
                if (parentOf(node) is { } parent && byName.TryGetValue(parent, out int under))
                {
                    _gamez.Nodes[index].Local = frames[under].AffineInverse() * frames[index];
                    _gamez.Nodes[under].Children.Add(index);
                }
                else
                {
                    children.Add(index);
                }
            }

            foreach (string part in parts.Keys.Where(k => !k.StartsWith("col", StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal))
            {
                if (shown(part) is not { } on)
                    continue;
                var solids = new[] { "col_" + part, hullOf(part) }.OfType<string>().Where(taken.Add)
                    .Select(hull => Node("pm_collision_" + hull, model, parts, hull, false, true)).Where(solid => solid != null).ToArray();
                string named = parents.Contains(part) ? "body" : part;
                if (Node(solids.Length > 0 ? "skin" : named, model, parts, part, false, false) is not { } drawn)
                    continue;

                // A drawn mesh is not solid, and neither is anything under it, so its hulls stand beside it in a group.
                // Each hull's name is its own: Godot renames a second sibling of one name, and HideHulls reads the name.
                if (solids.Length > 0)
                    drawn = Group(named, true, solids.Prepend(drawn).ToArray());
                int top = parents.Contains(part) ? Group(part, true, drawn) : drawn;
                _gamez.Nodes[top].Active = on;

                // A part an animation moves stands on its hinge, and the file holds its mesh drawn about that hinge.
                if (Animated.TryGetValue(FileOf(model), out var animated) && animated.Rests.TryGetValue(part, out var rest))
                    _gamez.Nodes[top].Local = rest;
                byName[part] = top;
            }
            // A parent is placed before its own nodes (leng1 before leng1_prop), so its model frame is known by then.
            foreach (var (part, index) in byName.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                Place(part, index);
            foreach (string hull in parts.Keys.Where(k => k.StartsWith("collision", StringComparison.Ordinal) && !taken.Contains(k)))
                children.Add(Node("pm_collision_" + hull, model, parts, hull, false, true));
            foreach (var (mark, at) in Marks[FileOf(model)])
            {
                int node = Group(mark, true);
                _gamez.Nodes[node].Local = new Transform3D(Basis.Identity, at);
                Place(mark, node);
            }
            return Group(name, true, children.ToArray());
        }

        /// <summary>Appends a runway edge light at a world point as a root node and returns its index. It is a lamp's glow
        /// point, with no glass and no light on the ground. Null unless <see cref="Lit"/>. One mesh, shared by every glow.</summary>
        public int? Glow(Vector3 at)
        {
            if (!Lit)
                return null;
            var key = (string.Empty, GlowName, false);
            if (!_meshes.TryGetValue(key, out var built))
            {
                var mesh = new GameZMesh { Lighting = false };
                mesh.Lights.Add(LampGlow(Vector3.Zero, WorldLights.LampColor));
                _gamez.Meshes.Add(mesh);
                _meshes[key] = built = (_gamez.Meshes.Count - 1, Vector3.Zero);
            }
            var node = new GameZNode { Kind = "Object3d", Name = GlowName, MeshIndex = built.Mesh, Index = _gamez.Nodes.Count, Appended = true, Local = new Transform3D(Basis.Identity, at) };
            _gamez.Nodes.Add(node);
            return node.Index;
        }

        // A lamp's glow point, which a lit street lamp and a runway edge light share.
        private static GameZLight LampGlow(Vector3 at, Color light) =>
            new() { Position = at, Color = light * LampGlowGain, FadeFar = FarGlowGone, FadeSlope = 1f / FarGlowFade };

        // ⚠ Every node here is Appended. A kit's own gamez counts from 0, world1's compiled index, so an unmarked part
        // takes the chapter's pointers once its copy is indexed.
        private int Group(string name, bool active, params int?[] children)
        {
            var node = new GameZNode { Kind = "Object3d", Name = name, Active = active, Index = _gamez.Nodes.Count, Appended = true, Local = Transform3D.Identity };
            node.Children.AddRange(children.Where(c => c != null).Select(c => c!.Value));
            _gamez.Nodes.Add(node);
            return node.Index;
        }

        // A gun's site its gunner binds by the rig's site name (ai.zrd MSG_TUR_AAA's aagun**, MSG_TUR_TRAIN's tcargun**; PARTS turret, gun, firepoint).
        // The traverse draws turret0 at its pivot, the gun draws gun0 at the trunnions. It hangs under the healthy group, so the death swap takes the gunner down with it.
        private int GunSite(string file, Dictionary<string, List<Part>> parts, Rig rig, int? hull)
        {
            int At(int node, Vector3 at)
            {
                _gamez.Nodes[node].Local = new Transform3D(Basis.Identity, at);
                return node;
            }

            // The mesh is drawn about its pivot and stands at its moving node's origin, which already sits on the pivot.
            int? Drawn(string prefix, Vector3 pivot) => Node("pm_near", file, parts, prefix, false, false, at: pivot) is { } n ? At(n, Vector3.Zero) : null;
            int muzzle = At(Group("firepoint", true), rig.Muzzle - rig.Pitch);
            int gun = At(Group("gun", true, Drawn("gun", rig.Pitch), muzzle), rig.Pitch - rig.Yaw);
            int turret = At(Group("turret", true, Drawn("turret", rig.Yaw), gun), rig.Yaw);
            return Group(rig.Site!, true, hull, turret);
        }

        // A moving part's node standing at its parts' middle, the mesh drawn about it, which Train poses.
        private int MovingPart(string file, Dictionary<string, List<Part>> parts, string node)
        {
            var pivot = Box(parts[node])!.Value.GetCenter();
            var drawn = Node("pm_near", file, parts, node, false, false, at: pivot);
            if (drawn is { } d)
                _gamez.Nodes[d].Local = Transform3D.Identity;
            int group = Group(node, true, drawn);
            _gamez.Nodes[group].Local = new Transform3D(Basis.Identity, pivot);
            return group;
        }

        // A lit house's window node: the windows set lights, self-lit in the light's colour, as panes or, far, as a
        // glow point each. Each set, light and kind is one mesh shared by every house of the model drawing it.
        private int Panes(string file, Vector3[][][] windows, int set, int light, bool far)
        {
            string name = far ? LitFarName : LitName;
            var key = (file, $"{name}{set}_{light}", false);
            if (!_meshes.TryGetValue(key, out var built))
            {
                if (!_lights.TryGetValue(light, out int material))
                {
                    var c = Lights[light].Rgb * WindowGain;
                    _gamez.Materials.Add(new GameZMaterial { Color = new Color(c.X, c.Y, c.Z) });
                    _lights[light] = material = _gamez.Materials.Count - 1;
                }
                var mesh = new GameZMesh { Lighting = false };
                var lit = windows.Where((_, w) => WindowLit(set, w, windows.Length)).ToList();
                if (far)
                {
                    // Squared, a deeper hue: the points add onto pale walls, which wash the light's own colour out.
                    var c = Lights[light].Rgb * Lights[light].Rgb * FarGlowGain;
                    mesh.Lights.AddRange(lit.Select(w => new GameZLight
                    {
                        Position = w.SelectMany(q => q).Aggregate(Vector3.Zero, (s, p) => s + p) / (w.Length * 4)
                            + ((w[0][1] - w[0][0]).Cross(w[0][2] - w[0][0]).Normalized() * FarGlowLift),
                        Color = new Color(c.X, c.Y, c.Z),
                        FadeFar = FarGlowGone,
                        FadeSlope = 1f / FarGlowFade,
                    }));
                }
                foreach (var quad in far ? Enumerable.Empty<Vector3[]>() : lit.SelectMany(w => w))
                {
                    int first = mesh.Vertices.Count;
                    var normal = (quad[1] - quad[0]).Cross(quad[2] - quad[0]).Normalized();
                    mesh.Vertices.AddRange(quad);
                    mesh.Normals.AddRange(Enumerable.Repeat(normal, 4));
                    foreach (int[] tri in new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 3 } })
                    {
                        var poly = new GameZPolygon { MaterialIndex = material, UvCoords = new List<Vector2> { default, default, default } };
                        poly.VertexIndices.AddRange(tri.Select(k => first + k));
                        poly.NormalIndices = poly.VertexIndices.ToList();
                        mesh.Polygons.Add(poly);
                    }
                }
                _gamez.Meshes.Add(mesh);
                _meshes[key] = built = (_gamez.Meshes.Count - 1, Vector3.Zero);
            }
            var node = new GameZNode { Kind = "Object3d", Name = name, MeshIndex = built.Mesh, Index = _gamez.Nodes.Count, Appended = true, Local = Transform3D.Identity };
            _gamez.Nodes.Add(node);
            return node.Index;
        }

        // A lit street lamp's glass: a self-lit prism over the lantern, sides and underside. A glow point at its middle
        // stands for it in the distance. One mesh per model, shared by every lamp of it.
        private int Lamp(string file, LampGlass glass)
        {
            var key = (file, LampName, false);
            if (!_meshes.TryGetValue(key, out var built))
            {
                var (at, r, h, signal) = glass;
                var light = signal ?? WorldLights.LampColor;
                _gamez.Materials.Add(new GameZMaterial { Color = light });
                int material = _gamez.Materials.Count - 1;
                var mesh = new GameZMesh { Lighting = false };
                var ring = Enumerable.Range(0, LampSides).Select(k => at + new Vector3(r * MathF.Cos(k * MathF.Tau / LampSides), 0f, r * MathF.Sin(k * MathF.Tau / LampSides))).ToList();
                var up = new Vector3(0f, h, 0f);
                var faces = Enumerable.Range(0, LampSides).Select(k => new[] { ring[(k + 1) % LampSides] - up, ring[k] - up, ring[k] + up, ring[(k + 1) % LampSides] + up })
                    .Append(ring.Select(p => p - up).ToArray());
                foreach (var face in faces)
                {
                    int first = mesh.Vertices.Count;
                    var normal = (face[1] - face[0]).Cross(face[2] - face[0]).Normalized();
                    mesh.Vertices.AddRange(face);
                    mesh.Normals.AddRange(Enumerable.Repeat(normal, face.Length));
                    for (int k = 1; k < face.Length - 1; k++)
                    {
                        var poly = new GameZPolygon { MaterialIndex = material, UvCoords = new List<Vector2> { default, default, default } };
                        poly.VertexIndices.AddRange(new[] { first, first + k, first + k + 1 });
                        poly.NormalIndices = poly.VertexIndices.ToList();
                        mesh.Polygons.Add(poly);
                    }
                }
                mesh.Lights.Add(LampGlow(at, light));
                _gamez.Meshes.Add(mesh);
                _meshes[key] = built = (_gamez.Meshes.Count - 1, Vector3.Zero);
            }
            var node = new GameZNode { Kind = "Object3d", Name = LampName, MeshIndex = built.Mesh, Index = _gamez.Nodes.Count, Appended = true, Local = Transform3D.Identity };
            _gamez.Nodes.Add(node);
            return node.Index;
        }

        // A siteless gun's node holding its traverse ring on its pivot, the gun on its trunnion and the muzzle, each
        // posed by the turret gunner. Null where the file has no ring or gun.
        private int? Gun(string file, Dictionary<string, List<Part>> parts, Rig rig)
        {
            if (Node(RigYaw, file, parts, RigYaw, false, false, at: rig.Yaw) is not { } yaw
                || Node(RigPitch, file, parts, RigPitch, false, false, at: rig.Pitch) is not { } pitch)
                return null;
            int muzzle = Group(RigMuzzle, true);
            _gamez.Nodes[muzzle].Local = new Transform3D(Basis.Identity, rig.Muzzle - rig.Pitch);
            _gamez.Nodes[pitch].Local = new Transform3D(Basis.Identity, rig.Pitch - rig.Yaw);
            _gamez.Nodes[pitch].Children.Add(muzzle);
            _gamez.Nodes[yaw].Children.Add(pitch);
            return Group(RigHealthy, true, yaw);
        }

        // One node drawing the parts of every file node whose name is prefix and a number: a hull node merges its hulls.
        // A numbered prefix is one part, so turret1 never draws turret10.
        // A recentred node stands at its parts' middle, so a thrown piece turns about itself; one given `at` stands there.
        private int? Node(string name, string file, Dictionary<string, List<Part>> parts, string prefix, bool twins,
            bool solid, bool recentre = false, Vector3? at = null)
        {
            var key = (file, prefix, twins);
            if (!_meshes.TryGetValue(key, out var built))
            {
                var picked = parts.Where(kv => kv.Key == prefix || (!char.IsDigit(prefix[^1]) && kv.Key.StartsWith(prefix, StringComparison.Ordinal)
                    && kv.Key.Length > prefix.Length && char.IsDigit(kv.Key[prefix.Length])))
                    .SelectMany(kv => kv.Value).ToList();
                if (picked.Count == 0)
                    return null;
                var centre = at ?? (recentre ? picked.SelectMany(p => p.Points).Aggregate(Vector3.Zero, (s, p) => s + p) / picked.Sum(p => p.Points.Length) : Vector3.Zero);
                var mesh = MeshOf(picked, twins, centre);
                // A tunnel's bore is out of the sun: it draws self-lit at its baked shade (setpieces.py).
                mesh.Lighting = prefix != "unlit";
                _gamez.Meshes.Add(mesh);
                _meshes[key] = built = (_gamez.Meshes.Count - 1, centre);
            }
            var node = new GameZNode
            {
                Kind = "Object3d",
                Name = name,
                MeshIndex = built.Mesh,
                IntersectSurface = solid,
                Index = _gamez.Nodes.Count,
                Appended = true,
                Local = new Transform3D(Basis.Identity, built.Centre),
            };
            _gamez.Nodes.Add(node);
            return node.Index;
        }

        // A wreck of the derelict variant keeps its parent's paint: each material with a `_derelict` twin takes it,
        // `char` never does (docs/tooling.md "Farm-town models"). A hull takes the first drawn material, for its surface.
        private GameZMesh MeshOf(List<Part> parts, bool twins, Vector3 centre)
        {
            var mesh = new GameZMesh();
            string? fallback = null;
            foreach (var part in parts)
            {
                string stem = part.Material;
                if (stem == "collision")
                    stem = fallback ??= "wood";
                else if (twins && stem != "char" && FileAccess.FileExists($"{Folder}/{stem}{DerelictSuffix}.png.bin"))
                    stem += DerelictSuffix;
                int material = MaterialOf(stem);
                int first = mesh.Vertices.Count;
                foreach (var p in part.Points)
                    mesh.Vertices.Add(p - centre);
                mesh.Normals.AddRange(part.Normals);
                for (int i = 0; i + 2 < part.Triangles.Length; i += 3)
                {
                    var poly = new GameZPolygon { MaterialIndex = material, ShowBackface = part.Cutout, UvCoords = new List<Vector2>(3), NormalIndices = new List<int>(3) };
                    for (int k = 0; k < 3; k++)
                    {
                        int v = part.Triangles[i + k];
                        poly.VertexIndices.Add(first + v);
                        poly.NormalIndices.Add(first + v);
                        poly.UvCoords.Add(part.Uvs[v]);
                    }
                    mesh.Polygons.Add(poly);
                }
            }
            return mesh;
        }

        private int MaterialOf(string stem)
        {
            if (_materials.TryGetValue(stem, out int index))
                return index;
            _gamez.Materials.Add(new GameZMaterial { TextureName = TextureOf(stem) + ".tif" });
            Stems.Add(stem);
            return _materials[stem] = _gamez.Materials.Count - 1;
        }
    }

    /// <summary>The ground a model takes about the point it is placed by, metres (x from, x to, z from, z to), front along +z.
    /// That point is its file's origin in a coal town, its box's middle elsewhere. A model only camps and valley farms lay
    /// states the square about a reach rounded by hand. Where a camp or hideout keeps another reach than the box's, that is
    /// <paramref name="Camp"/>.</summary>
    public sealed record Footing(float X0, float X1, float Z0, float Z1, float? Camp = null)
    {
        /// <summary>The furthest the box goes along x and along z.</summary>
        public Vector2 Half => new(MathF.Max(-X0, X1), MathF.Max(-Z0, Z1));

        /// <summary>The furthest the box goes along either.</summary>
        public float Reach => MathF.Max(Half.X, Half.Y);

        /// <summary>The reach a camp or hideout keeps about it.</summary>
        public float CampReach => Camp ?? Reach;
    }

    /// <summary>A model's hit points, its death's blast radius and damage, its effects, its smoke point
    /// (<see cref="SmokeOf"/>), its gun's rig and its footprint. A street lamp has its glass, lit at dusk and night. A manned
    /// model lights every window then, wherever it stands.</summary>
    internal sealed record Spec(float Health, float BlastRadius, float BlastDamage, ModelEffects Effects, Vector3? Smoke = null,
        Rig? Gun = null, Footing? Foot = null, LampGlass? Lamp = null, bool Manned = false);

    /// <summary>A street lamp's glass in the model's frame: its middle, and the radius and half height of the self-lit
    /// prism drawn over it. One with a <paramref name="Signal"/> colour is an obstruction light, which lights no ground.</summary>
    internal sealed record LampGlass(Vector3 At, float Radius, float Half, Color? Signal = null);

    /// <summary>A gun's pivots in the model's frame: the traverse ring's, the trunnion's and the muzzle's. The file's
    /// <c>turret</c> and <c>gun</c> meshes hang on the first two, barrel along -Z. Its gunner's
    /// entry, an ai.zrd row or <c>TurretDefs.AddNest</c>'s, binds the name <paramref name="Site"/>. A gun its placer
    /// binds by the model's root (<c>FlakBattery</c>) has none.</summary>
    internal sealed record Rig(Vector3 Yaw, Vector3 Pitch, Vector3 Muzzle, string? Site = null);

    // One surface of a file node: its material stem, whether it is cut out, and its triangles.
    private sealed record Part(string Material, bool Cutout, Vector3[] Points, Vector3[] Normals, Vector2[] Uvs, int[] Triangles);

    private sealed record Throw(Node3D Node, Transform3D Rest, Vector3 From, float Start, float Seconds, float Apex, Vector3 Axis, float Turn);

    // One piece on its arc: when it was thrown, the effect it calls where it lands, and the model it came off.
    private sealed class Fall
    {
        public Fall(Node3D node, Arc arc, float start, string dust, Live owner) =>
            (Node, Arc, Start, Dust, Owner) = (node, arc, start, dust, owner);

        public Node3D Node { get; }

        public Arc Arc { get; }

        public float Start { get; }

        public string Dust { get; }

        public Live Owner { get; }

        public bool Landed { get; set; }
    }

    // One model tipping over. The node that falls holds the standing meshes, listed with their homes.
    // The wreck's meshes are hidden until it lies, and the dust rises at Lands.
    private sealed record Topple(Node3D Falling, List<(MeshInstance3D Mesh, Node Home, Transform3D Pose)> Borrowed, List<MeshInstance3D> Hidden,
        Node3D Frame, float Start, float Seconds, Vector3 Axis, Vector3 Lands);

    // One standing smoke: its effect, the node and the point in that node's frame it rises from, and the model
    // whose death ends it. With no node the point is the world's.
    private sealed class Standing
    {
        public Standing(string effect, Node3D? frame, Vector3 at, Live? owner) => (Effect, Frame, At, Owner) = (effect, frame, at, owner);

        public string Effect { get; }

        public Node3D? Frame { get; }

        public Vector3 At { get; }

        public Live? Owner { get; }

        public float Due { get; set; }

        // The world point now, or null while the node is out of the tree.
        public Vector3? Place => Frame == null ? At : IsInstanceValid(Frame) && Frame.IsInsideTree() ? Frame.GlobalTransform * At : null;
    }
}
