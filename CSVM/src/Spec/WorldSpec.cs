using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using Godot;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> that says which world and mission a session loads, and
/// what populates it. It holds the chapter, mission and scenario, the Instant Action and campaign
/// picks, and the stage and node. It also holds the stores a probe redirects, and the zeppelins,
/// generators, turrets and craters a run turns on. Filled by <see cref="SessionSpec.Parse"/> through <see cref="Take"/>
/// and the resolve steps, then read-only. ⚠ Do not add a setter outside this type; a derived spec
/// shares this record by reference. A changed copy goes through a <c>With</c> method.
/// </summary>
public sealed record WorldSpec
{
    // The hull --zeppelin-lab stands when it names none.
    private const string LabZeppelin = "imperial";

    // The sim frame a bare `--crash` (no `=frame`) fires at, early enough that
    // the default `--frames=` screenshot lands mid-break-up rather than pre-impact.
    private const int DefaultCrashFrame = 5;

    // An empty node of C1, so a class hull's stage builds a world runtime for its pools and effects and nothing to see.
    private static readonly ZepStageSpec EmptyGraft = new("C1", "IA1", "pt11");

    internal WorldSpec()
    {
    }

    /// <summary>The original game's zeppelins, each as <c>&lt;chapter&gt;/&lt;mission&gt;:&lt;record&gt;</c> at the first mission that
    /// places it. The duel and the zeppelin lab take one wherever they take a class.</summary>
    public static IReadOnlyList<string> OriginalZeppelins { get; } = new[]
    {
        "C1/M04:piratezep", "C1/MP3:multiplayer1zep", "C1/MP3:multiplayer2zep", "C1B/M03:vostokzep", "C1C/M01:workersvoyagezep",
        "C1C/M01:blackswanzep", "C2B/M04:geminizep", "C3/M01:cargozep1", "C2/M05:cargozep2", "C4/M05:cargozep3", "C4/M05:blackhatzep",
        "C5/M03:beowulfzep", "C5/M04:dantezep",
    };

    public string Chapter { get; private set; } = "C1";
    /// <summary>Resolved. A chapter world was asked for, by <c>--chapter</c>/<c>--chapter=</c>,
    /// or by <c>--node=</c>, whose subtree comes out of the chapter's gamez.</summary>
    public bool ChapterGiven { get; private set; }
    public string Mission { get; private set; } = "IA1";
    /// <summary>Resolved. Which instant-action scenario's spawn list to use. <c>--stunt</c>
    /// forces "stunt_flying" and <c>--vs</c> forces "dogfight_ace", unless the tester pinned
    /// another one for a specific spawn.</summary>
    public string Scenario { get; private set; } = "zeppelin_run";
    public bool ScenarioExplicit { get; private set; }
    /// <summary><c>--ia=&lt;path&gt;</c>: fly a mission described by a hand-authored
    /// <c>InstantActionDef</c> JSON file (<c>Mech3.InstantAction.LoadFromJson</c>) instead of the
    /// chapter's own shipped <c>ia.zrd.json</c>. Null when the flag was absent. The value is only
    /// the path; loading it is the runtime's job, which keeps this
    /// type free of file I/O.</summary>
    public string? IaPath { get; private set; }
    /// <summary><c>--campaign=&lt;profile&gt;:&lt;seq&gt;</c>: a campaign session, a selected
    /// <see cref="Session.Campaign.CampaignProfileStore"/> profile plus a <c>cm_sequence.zrd</c> mission
    /// index, carried here as plain values. Null when the flag was absent; loading the profile and
    /// building the mission are the runtime's job, the contract <see cref="IaPath"/> keeps. No new
    /// <see cref="SessionMode"/>: a content arg with no other mode vote resolves to
    /// <see cref="SessionMode.Fly"/>, the same way <c>--stunt</c>/<c>--vs</c> ride it.</summary>
    public string? CampaignProfile { get; private set; }
    /// <summary>The <c>:&lt;seq&gt;</c> half of <c>--campaign=</c>. Null when it was omitted or
    /// unparseable, in which case a warning is recorded and only the profile name is kept.</summary>
    public int? CampaignMissionSeq { get; private set; }
    /// <summary><c>--career-seed=&lt;n&gt;</c>: fly a generated career sortie with no career save,
    /// the first offer of a contract board seeded with n. Null when the flag was absent. Rolling the
    /// board is the career director's job, the contract <see cref="IaPath"/> keeps.</summary>
    public ulong? CareerSeed { get; private set; }
    /// <summary><c>--career-wingman-skill=&lt;0-9&gt;</c>: a <see cref="CareerSeed"/> sortie's wingmen fly with
    /// all four skills at this rating, to compare a poor pilot with a top one. Null keeps the fresh
    /// gang's rolled skills.</summary>
    public int? CareerWingmanSkill { get; private set; }
    /// <summary><c>--career-captain-skill=&lt;0-9&gt;</c>: a <see cref="CareerSeed"/> sortie's captain has all six stats at this
    /// rating, and every person feels their pilot's. Null flies the plane as it is.</summary>
    public int? CareerCaptainSkill { get; private set; }
    /// <summary><c>--career-job=&lt;job&gt;</c>: a <see cref="CareerSeed"/> sortie flies this job, a job type's name in kebab case, in place
    /// of its first offer's, as given. Null when the flag was absent.</summary>
    public string? CareerJob { get; private set; }
    /// <summary><c>--career-piece=&lt;dam|harbour|fort|ruin&gt;</c>: the <see cref="CareerJob"/> is about that set piece of the launch's
    /// generated world. Null when the flag was absent or named none.</summary>
    public SetPieceKind? CareerPiece { get; private set; }
    /// <summary><c>--career-contract-seed=&lt;n&gt;</c>: the <see cref="CareerSeed"/> launch flies a contract built straight from
    /// its job, the launch's world and seed n at <see cref="Session.Career.CareerSorties.DirectThreat"/>, with no board behind it. False for <c>--career-seed=</c>.</summary>
    public bool CareerDirect { get; private set; }
    /// <summary><c>--career-own-zep=&lt;class&gt;</c>: the class a <see cref="CareerSeed"/> sortie's gang hull flies. Null for the mooring's own.</summary>
    public string? CareerOwnZep { get; private set; }
    /// <summary><c>--career-enemy-zep=&lt;class&gt;[,&lt;fitting&gt;]</c>: the class a <see cref="CareerSeed"/> sortie's client or enemy hull
    /// flies in place of the contract's pick, the enemy hull else the client. The fitting is the cargo hull's crane or deck. Null for the pick and the seed's fittings.</summary>
    public string? CareerEnemyZep { get; private set; }
    /// <summary>The fitting half of <see cref="CareerEnemyZep"/>: <c>side</c>, <c>trapeze</c>, <c>stern</c> or <c>deck</c>.</summary>
    public string? CareerEnemyFitting { get; private set; }
    /// <summary><c>--career-wingmen=&lt;n&gt;</c>: a <see cref="CareerSeed"/> sortie's wingmen, a fresh gang's on stock loads. Null for one.</summary>
    public int? CareerWingmen { get; private set; }
    /// <summary>Set only by <see cref="SessionSpec.FromCareer"/> and <see cref="WithCareerSortie"/>: the
    /// sortie a career's flight check launches. Null on every command-line launch, which names a seed instead.</summary>
    public CareerSortieSpec? CareerSortie { get; private set; }
    /// <summary>Whether this launch flies a career sortie, from the flag or from the menu.</summary>
    public bool Career => CareerSeed != null || CareerSortie != null;
    /// <summary>Set only by <see cref="SessionSpec.FromLegends"/>: the career seats a Legends act's story mission flies
    /// (phase 6 B11). Seat 0 is the captain's, seat 1 the gang wingman in <c>wingman_1</c>. The mission runs
    /// as a campaign one with no profile behind it, so <see cref="Career"/> stays false and no contract is generated.</summary>
    public CareerSortieSpec? Legends { get; private set; }
    /// <summary>Set only by <see cref="SessionSpec.WithCareerRace"/>: a career air race's Stunt Race, carrying whether its
    /// career allows second chances. Null on every other launch. Its bests are never saved (<see cref="SessionSpec.ScoresThrowaway"/>).</summary>
    public bool? CareerRace { get; private set; }
    /// <summary>Set only by <see cref="SessionSpec.WithCareerRace"/>: the sky a career air race's contract rolled, as
    /// <see cref="CareerSortieSpec.Sky"/> names a sortie's. Null on every other launch.</summary>
    public string? RaceSky { get; private set; }
    /// <summary>Set only by <see cref="SessionSpec.WithCareerRace"/>: the weather kind a career air race's contract rolled, as
    /// <see cref="CareerSortieSpec.Weather"/> names a sortie's. Null on every other launch.</summary>
    public string? RaceWeather { get; private set; }
    /// <summary>Set only by <see cref="SessionSpec.WithCareerRace"/>: the wing a career air race seats, whose pilots' ratings its
    /// people feel. Null on every other launch.</summary>
    public CareerSortieSpec? RaceWing { get; private set; }

    /// <summary>The aeroplane the cabin settled for the wingman when a human holds its saved plane.
    /// Null when the wingman flies that saved plane. Only a campaign launch from the menu sets it;
    /// no flag names it.</summary>
    public Net.CoopWingmanMessage? CampaignWingman { get; private set; }
    /// <summary><c>--profiles=&lt;dir&gt;</c>: the campaign profile store this process reads and
    /// writes in place of <c>user://Profiles/</c>, so a probe never touches a player's own
    /// profiles. Null when the flag was absent. Kept as the raw value; resolving it is
    /// <see cref="Session.Campaign.CampaignProfileStore.ForSession"/>'s job.</summary>
    public string? ProfilesDir { get; private set; }
    /// <summary><c>--scores=&lt;path&gt;</c>: the stunt best-time file this process reads and writes
    /// in place of <c>user://stunt_scores.json</c>. Null when the flag was absent. Kept as the raw
    /// value; resolving it is <see cref="Flight.Modes.ScoreStore.ForSession(string, bool)"/>'s job.</summary>
    public string? ScoresPath { get; private set; }
    /// <summary><c>--no-crash-loss</c>: losing the aircraft leaves the campaign mission running,
    /// so a session being debugged can fly on past a crash. The game default is the original's
    /// rule, which ends the mission lost (<c>docs/formats/objectives.md</c>, "Win and loss").
    /// Read by <c>GameSession</c> alone; nothing else here derives from it.</summary>
    public bool NoCrashLoss { get; private set; }
    /// <summary>Set only by <see cref="SessionSpec.FromMenu"/>: the launchscreen wizard's own built
    /// <c>InstantActionDef</c>, null on every CLI launch since <c>--ia=</c> carries a path
    /// instead. Only ever carried onto the record here, never loaded or built, the same
    /// purity contract <see cref="IaPath"/> (a path, not a load) already keeps.</summary>
    public InstantActionDef? IaDef { get; private set; }
    /// <summary>Set only by <see cref="SessionSpec.FromMenu"/>: the wingmen's fit from the wizard's
    /// loadout screen, null for the stock fit and on every CLI launch. Kept beside
    /// <see cref="IaDef"/> rather than on it because a fit is a flight type the Mech3 def must
    /// not name.</summary>
    public LoadoutChoice? IaWingmanLoadout { get; private set; }
    /// <summary>The <c>--stage=</c> value as given, unvalidated, only "empty" names a stage.
    /// Whether it survived is <see cref="EmptyStage"/>.</summary>
    public string? Stage { get; private set; }
    /// <summary>Resolved. <c>--stage=empty</c> survived: no gamez at all, a generated grid
    /// over a collidable ground plane.</summary>
    public bool EmptyStage { get; private set; }
    /// <summary>Resolved. <c>--stage=generated:&lt;biome&gt;,&lt;seed&gt;</c> survived: the biome's borrowed chapter's world
    /// with its ground generated from this seed (<see cref="Mech3.Generated.GeneratedWorld"/>). Null otherwise.</summary>
    public int? GeneratedSeed { get; private set; }
    /// <summary>Resolved. The generated world has a sea along -z: <c>--stage=generated:&lt;biome&gt;-coast,&lt;seed&gt;</c>.</summary>
    public bool GeneratedCoast { get; private set; }
    /// <summary>Resolved. The generated world's biome, a profile's name (<see cref="Mech3.Generated.BiomeProfile"/>), set with
    /// <see cref="GeneratedSeed"/>.</summary>
    public string? GeneratedBiome { get; private set; }
    /// <summary><c>--sky=&lt;state&gt;</c>: the generated biome's weather state asked for by hand, as given. Null when the
    /// flag was absent.</summary>
    public string? SkyAsked { get; private set; }
    /// <summary>The name of the generated biome's own weather state this launch flies (<see cref="SkyState"/>).</summary>
    public string? Sky => SkyState?.Name;
    /// <summary>The time of day of the state this launch flies, null where <see cref="Sky"/> is.</summary>
    public Mech3.Generated.BiomeProfile.SkyTime? SkyTime => SkyState?.Time;
    /// <summary>The generated biome's own weather state this launch flies. It is the one <see cref="SkyAsked"/> names,
    /// else the one a career sortie's or air race's contract rolled (<see cref="CareerSortieSpec.Sky"/>, <see cref="RaceSky"/>), else
    /// the profile's default day. Null over a chapter and over a biome naming none, which draw the chapter's weather and dome.</summary>
    public Mech3.Generated.BiomeProfile.SkyState? SkyState =>
        GeneratedBiome is { } biome && Mech3.Generated.BiomeProfile.Named(biome)?.Sky is { States.Count: > 0 } sky
            ? sky.States.FirstOrDefault(s => s.Name.Equals(SkyAsked, StringComparison.OrdinalIgnoreCase))
                ?? sky.States.FirstOrDefault(s => s.Name.Equals(CareerSortie?.Sky ?? RaceSky, StringComparison.OrdinalIgnoreCase))
                ?? sky.Default(Mech3.Generated.BiomeProfile.SkyTime.Day)
            : null;
    /// <summary><c>--weather=&lt;kind&gt;</c>: the weather kind asked for by hand, as given. Null when the flag was absent.</summary>
    public string? WeatherAsked { get; private set; }
    /// <summary>The weather kinds this world offers. A generated biome offers its profile's, a chapter its fixed set. The
    /// campaign, the empty stage and a biome with no sky of its own offer none.</summary>
    public IReadOnlyList<Mech3.Generated.BiomeProfile.WeatherKind> WeatherKinds =>
        EmptyStage || CampaignProfile != null || Legends != null ? Array.Empty<Mech3.Generated.BiomeProfile.WeatherKind>()
        : GeneratedBiome != null ? (SkyState != null ? Mech3.Generated.BiomeProfile.Named(GeneratedBiome)!.Sky.Kinds : Array.Empty<Mech3.Generated.BiomeProfile.WeatherKind>())
        : Mech3.Generated.BiomeProfile.ChapterKinds;
    /// <summary>The weather kind laid over the sky: the one <see cref="WeatherAsked"/> names where the world
    /// offers it, else the contract's (<see cref="CareerSortieSpec.Weather"/>, <see cref="RaceWeather"/>), else the default.
    /// That is light cloud on a biome's own sky and as authored elsewhere.</summary>
    public Mech3.Generated.BiomeProfile.WeatherKind Weather =>
        Mech3.Generated.BiomeProfile.KindNamed(WeatherAsked) is { } asked && WeatherKinds.Contains(asked) ? asked
        : Mech3.Generated.BiomeProfile.KindNamed(CareerSortie?.Weather ?? RaceWeather) is { } rolled && WeatherKinds.Contains(rolled) ? rolled
        : SkyState != null ? Mech3.Generated.BiomeProfile.WeatherKind.Light : Mech3.Generated.BiomeProfile.WeatherKind.Authored;
    /// <summary>The key the sky's tunes are filed under in the lighting and cloud shadow tables. It is a generated
    /// biome's name in its own files (<see cref="SkyFile"/>), else the chapter in the shared ones.</summary>
    public string SkyChapter => GeneratedBiome?.ToUpperInvariant() ?? Chapter;
    /// <summary>The mission key beside <see cref="SkyChapter"/>: the state's name over a biome's own weather.</summary>
    public string SkyMission => Sky?.ToUpperInvariant() ?? Mission;
    public string? NodeName { get; private set; }
    public string? DestroyName { get; private set; }
    /// <summary><c>--crash[=frame]</c>: the fixed sim frame (<see cref="Utils.GameClock.Frame"/>)
    /// at which every player's <see cref="Flight.Rigs.FlightController.DebugForceCrash"/> fires. It is the
    /// only headless trigger for the per-player crash rig (no live collision analog exists).
    /// Null when the flag was absent.</summary>
    public int? CrashFrame { get; private set; }

    // ---- What populates the world -------------------------------------------------------------

    /// <summary><c>--zep=&lt;chapter&gt;/&lt;mission&gt;:&lt;record&gt;[:team=&lt;id&gt;][:pos=x/y/z]</c>: one
    /// zeppelin record's hull grafted onto <c>--stage=empty</c> and wired through
    /// <c>ZeppelinRuntime</c> the way a mission's own is (docs/cli.md). Null when the flag was
    /// absent. ⚠ Takes <see cref="Chapter"/> and <see cref="Mission"/> with it: the record's
    /// gamez, textures, nets and <c>zeppelins.zrd.json</c> are all read off those. So the graft
    /// needs no second chapter/mission pair threaded through the build.</summary>
    public ZepStageSpec? Zep { get; private set; }

    /// <summary><c>--craters</c>: arm the rocket carve for this run, so every rocket warhead's
    /// ground burst digs a bowl. Off by default and saved nowhere. No screen offers the carve, so
    /// this flag and the options file's own <c>rocketCraters</c> key are its two doors. This one
    /// survives <c>--det</c>, which reads no saved option, so a probe can photograph a bowl
    /// without any pinned golden ever seeing one.</summary>
    public bool Craters { get; private set; }

    /// <summary><c>--generators[=plane]</c>: run the mission's egen enemy generators.
    /// Each surviving generator spawns AI aircraft on its decoded wave/period cycle through the
    /// same runtime spawn seam <c>--ai=</c> uses. The optional value picks the airframe of a
    /// generator that authors no <c>vehicle.params</c>. A label that names no block builds
    /// nothing, the decoded rule, never this airframe.</summary>
    public bool Generators { get; private set; }
    /// <summary>Which plane <c>--generators</c> spawns; the default is the default flight plane.</summary>
    public string GeneratorsPlane { get; private set; } = "player_bhawk";
    /// <summary><c>--zeppelins</c>: place and fly the mission's zeppelins. Each
    /// <c>zeppelins.zrd.json</c> record whose world node and net resolve is set to its authored
    /// position/yaw/pitch. It is moved along its net under the record's speed/accel/pitch/rate
    /// limits (a kinematic node follow, no flight model).</summary>
    public bool Zeppelins { get; private set; }
    /// <summary><c>--zeppelin=&lt;class&gt;[,&lt;owner&gt;]</c>: one hull of a zeppelin class ahead of the player in free
    /// flight (docs/cli.md). Null when the flag was absent.</summary>
    public string? ZeppelinClass { get; private set; }
    /// <summary>The faction id <c>--zeppelin=</c> paints its hull in; null for the default.</summary>
    public string? ZeppelinOwner { get; private set; }
    /// <summary>How worn the zeppelin lab's hull is, 0 factory new to 3 run down; null for its owner's own.</summary>
    public int? ZeppelinWear { get; private set; }

    /// <summary>The paint job the zeppelin lab's hull wears, by name; null for the owner's own.</summary>
    public string? ZeppelinPaint { get; private set; }
    /// <summary>The share of a plane gun's rate a zeppelin's gun turret fires at, 0 for its own (<see cref="Utils.ZeppelinGunsSetting"/>).</summary>
    public float ZeppelinGunShare { get; private set; } = Utils.ZeppelinGunsSetting.ShareOf(null);

    /// <summary><c>--zeppelin-lab[=&lt;class&gt;[,&lt;owner&gt;[,&lt;wear&gt;]]]</c>: <see cref="ZeppelinClass"/>'s hull stands still on the empty stage
    /// under the zeppelin lab (Shift+F7, docs/cli.md).</summary>
    public bool ZeppelinLab { get; private set; }

    /// <summary><c>--zeppelin-duel=&lt;a&gt;,&lt;b&gt;[,&lt;range m&gt;[,&lt;cap s&gt;]]</c>: two hulls pass broadside on the empty stage until one
    /// dies or the cap runs out (docs/cli.md). Null when the flag was absent.</summary>
    public ZeppelinDuelSpec? ZeppelinDuel { get; private set; }

    /// <summary><c>--traffic</c>, or the menu's Free Flight: free flight carries neutral zeppelin traffic, and a career sortie
    /// carries it under <c>--det</c> too (docs/cli.md).</summary>
    public bool Traffic { get; private set; }
    /// <summary><c>--wake-turrets</c>: wake every dormant world AA emplacement at build. The
    /// emplacements themselves always build with a chapter flight; 22 of the 26
    /// standalone <c>ai.zrd</c> entries ship <c>ACTIVATED 0</c>. The real wake mechanism is
    /// the mission script's <c>WAKEUP_TURRETS</c>. This flag is
    /// the documented, logged stand-in, never a silent default.</summary>
    public bool WakeTurrets { get; private set; }
    /// <summary><c>--wake-generators</c>: grant every generator a campaign mission's script gates
    /// behind <c>WAKEUP_GENERATOR</c> the whole of that script's credit at session build. So a
    /// headless run launches without playing the mission up to the objective. A logged stand-in
    /// for the objective's own grant, never a silent default; inert outside a campaign mission,
    /// whose generators run uncredited anyway.</summary>
    public bool WakeGenerators { get; private set; }

    /// <summary>Whether a flag here asks for content, the world's share of
    /// <see cref="SessionSpec.HasContentArg"/>. Every term only ever turns on during a parse.</summary>
    internal bool HasContentArg =>
        ChapterGiven || Stage != null || NodeName != null || Zep != null || CampaignProfile != null || CareerSeed != null;

    /// <summary>The six ratings a person in network seat <paramref name="seat"/> feels on this launch
    /// (<see cref="CareerSortieSpec.FeltRatings"/>): a career sortie's, a Legends act's or an air race's. Null on any other.</summary>
    public IReadOnlyList<int>? FeltRatings(int seat) => (CareerSortie ?? Legends ?? RaceWing)?.FeltRatings(seat);

    /// <summary>This world with its zeppelin guns firing at <paramref name="share"/> of a plane gun's rate.</summary>
    public WorldSpec WithZeppelinGunShare(float share) => this with { ZeppelinGunShare = share };

    /// <summary><paramref name="name"/> as an original zeppelin's graft, null where it is a class's name.</summary>
    public static ZepStageSpec? OriginalZeppelin(string? name) =>
        name?.Split(':') is [var where, var record] && where.Split('/') is [var chapter, var mission] ? new ZepStageSpec(chapter, mission, record) : null;

    /// <summary>This world with the zeppelin lab standing <paramref name="hull"/>, a class or an original, whose graft it takes.</summary>
    public WorldSpec WithLabHull(string? hull) =>
        !ZeppelinLab || hull == null ? this
        : (OriginalZeppelin(hull) ?? EmptyGraft) is var graft ? this with { ZeppelinClass = hull, Zep = graft, Chapter = graft.Chapter, Mission = graft.Mission } : this;

    /// <summary>A copy carrying a launchscreen pick, for <see cref="SessionSpec.FromMenu"/>. A
    /// spelled-out <c>--scenario=</c> keeps its scenario over <paramref name="scenario"/>. A <paramref name="freeFlight"/> launch carries traffic.</summary>
    internal WorldSpec WithMenu(string chapter, string mission, string? iaPath, string scenario,
        InstantActionDef? iaDef, LoadoutChoice? iaWingmanLoadout, bool freeFlight = false) =>
        this with
        {
            Traffic = Traffic || freeFlight,
            Chapter = chapter,
            Mission = mission,
            IaPath = iaPath,
            Scenario = ScenarioExplicit ? Scenario : scenario,
            IaDef = iaDef,
            IaWingmanLoadout = iaWingmanLoadout,
            // A command line's --career-seed never rides a menu launch: placement stays career-only.
            CareerSeed = null,
            CareerSortie = null,
            Legends = null,
        };

    /// <summary>A generated biome's own sky file (<see cref="Mech3.Generated.BiomeProfile.SkyFile"/>). Null over a chapter,
    /// whose tunes are the shared tables'.</summary>
    internal string? SkyFile(string file) => GeneratedBiome is { } biome ? Mech3.Generated.BiomeProfile.SkyFile(biome, file) : null;

    /// <summary>A copy on a campaign profile's story position, for
    /// <see cref="SessionSpec.FromCampaign"/>. The wizard's Instant Action picks are dropped.</summary>
    internal WorldSpec WithCampaign(string profile, int seq, Net.CoopWingmanMessage? wingman) =>
        this with
        {
            CampaignProfile = profile,
            CampaignMissionSeq = seq,
            CampaignWingman = wingman,
            IaDef = null,
            IaWingmanLoadout = null,
            ChapterGiven = true,
            CareerSeed = null,
            CareerSortie = null,
            Legends = null,
        };

    /// <summary>A copy flying story position <paramref name="seq"/> in a career's <paramref name="seats"/>, for
    /// <see cref="SessionSpec.FromLegends"/>: a campaign launch with an empty profile, which no store stands behind.</summary>
    internal WorldSpec WithLegends(int seq, CareerSortieSpec seats) => WithCampaign("", seq, null) with { Legends = seats };

    /// <summary>A copy flying a career flight check's <paramref name="sortie"/>, for
    /// <see cref="SessionSpec.FromCareer"/>. No Instant Action or campaign pick rides along. The stage is the sortie's
    /// generated world, none for a contract over its chapter, as <c>--stage=generated:</c> would set it.</summary>
    internal WorldSpec WithCareer(CareerSortieSpec sortie) =>
        this with
        {
            CareerSeed = null,
            CareerSortie = sortie,
            IaPath = null,
            IaDef = null,
            IaWingmanLoadout = null,
            CampaignProfile = null,
            CampaignMissionSeq = null,
            CampaignWingman = null,
            Legends = null,
            GeneratedSeed = sortie.Generated?.Seed,
            GeneratedCoast = sortie.Generated?.Coast ?? false,
            GeneratedBiome = sortie.Generated?.Biome,
        };

    /// <summary>A copy that is a career air race (<see cref="CareerRace"/>) under the contract's <paramref name="sky"/> (<see cref="RaceSky"/>)
    /// and <paramref name="weather"/> (<see cref="RaceWeather"/>).</summary>
    internal WorldSpec WithCareerRace(bool secondChances, string? sky, string? weather, CareerSortieSpec? wing) =>
        this with { CareerRace = secondChances, RaceSky = sky, RaceWeather = weather, RaceWing = wing };

    /// <summary>A copy flying <paramref name="sortie"/>, which <c>--career-seed=</c> fills with a
    /// fresh gang's seats; the seed stays, so the contract is still its board's first offer. On a seed
    /// launch, <see cref="CareerWingmanSkill"/> sets every stat, hidden ones too, of each pilot past the captain's to its rating.
    /// The captain's six come from <see cref="CareerCaptainSkill"/>, which also has people feel their pilots' ratings.</summary>
    internal WorldSpec WithCareerSortie(CareerSortieSpec sortie)
    {
        if (CareerSeed != null && sortie.Seats is { } seats)
        {
            sortie = sortie with { Seats = seats.Select(Rated).ToList(), PilotStats = sortie.PilotStats || CareerCaptainSkill != null };
        }

        return this with { CareerSortie = sortie };

        CareerSeatSpec Rated(CareerSeatSpec s, int i) => (i == 0 ? CareerCaptainSkill : CareerWingmanSkill) is { } skill && s.Pilot is { } p
            ? s with { Pilot = p with { Skills = Enumerable.Repeat(skill, p.Skills.Count).ToArray(), Hidden = i == 0 ? p.Hidden : new HiddenStats(skill, skill, skill) } }
            : s;
    }

    /// <summary>A copy keeping a co-op host's <c>--career-seed=</c>, so a guest resolves the seed's contract and ace as
    /// its host does.</summary>
    internal WorldSpec WithCareerSeed(ulong? seed) => this with { CareerSeed = seed };

    /// <summary>A copy pointed at <paramref name="chapter"/> and <paramref name="mission"/>, a chapter
    /// world asked for.</summary>
    internal WorldSpec WithMission(string chapter, string mission) =>
        this with { Chapter = chapter, Mission = mission, ChapterGiven = true };

    /// <summary>A copy pointed at a course's world: the generated world its chapter folder names
    /// (<see cref="Mech3.Generated.GeneratedWorld.ParseCourseFolder"/>), else that chapter, on IA1 either way.</summary>
    internal WorldSpec WithCourseWorld(string chapter) =>
        Mech3.Generated.GeneratedWorld.ParseCourseFolder(chapter) is { } world
            ? this with
            {
                Stage = $"generated:{world.Biome}{(world.Coast ? Mech3.Generated.GeneratedWorld.CoastSuffix : "")},{world.Seed}",
                GeneratedSeed = world.Seed,
                GeneratedCoast = world.Coast,
                GeneratedBiome = world.Biome,
                Chapter = Mech3.Generated.BiomeProfile.Named(world.Biome)!.Chapter,
                Mission = "IA1",
                ChapterGiven = true,
            }
            : WithMission(chapter, "IA1");

    /// <summary>A copy with <see cref="Zeppelins"/>/<see cref="Generators"/> ORed on, so an explicit
    /// CLI flag survives.</summary>
    internal WorldSpec WithCampaignZeppelins(bool hasZeppelins, bool hasGenerators) =>
        this with { Zeppelins = Zeppelins || hasZeppelins, Generators = Generators || hasGenerators };

    /// <summary><c>--node=</c>'s chapter. The arbitration that forces the viewer for it sets this,
    /// since the subtree comes out of the chapter's gamez.</summary>
    internal void TakeNodeChapter() => ChapterGiven = true;

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg == "--chapter") { ChapterGiven = true; }
        else if (arg.StartsWith("--chapter=")) { Chapter = arg["--chapter=".Length..]; ChapterGiven = true; }
        else if (arg.StartsWith("--stage=")) { Stage = arg["--stage=".Length..]; }
        else if (arg.StartsWith("--sky=")) { SkyAsked = arg["--sky=".Length..]; }
        else if (arg.StartsWith("--weather=")) { WeatherAsked = arg["--weather=".Length..]; }
        else if (arg.StartsWith("--node=")) { NodeName = arg["--node=".Length..]; }
        else if (arg == "--no-crash-loss") { NoCrashLoss = true; }
        else if (arg.StartsWith("--destroy=")) { DestroyName = arg["--destroy=".Length..]; }
        else if (arg == "--crash") { CrashFrame = DefaultCrashFrame; }
        else if (arg.StartsWith("--crash=")) { CrashFrame = int.Parse(arg["--crash=".Length..]); }
        else if (arg == "--craters") { Craters = true; }
        else if (arg == "--generators") { Generators = true; }
        else if (arg.StartsWith("--generators=")) { Generators = true; GeneratorsPlane = arg["--generators=".Length..]; }
        else if (arg == "--zeppelins") { Zeppelins = true; }
        else if (arg.StartsWith("--zep=")) { TakeZep(arg["--zep=".Length..], notes); }
        else if (arg.StartsWith("--zeppelin="))
        {
            var parts = arg["--zeppelin=".Length..].Split(',', 2);
            (ZeppelinClass, ZeppelinOwner) = (parts[0], parts.Length > 1 ? parts[1] : null);
        }
        else if (arg == "--zeppelin-lab" || arg.StartsWith("--zeppelin-lab="))
        {
            var parts = arg.Length > "--zeppelin-lab=".Length ? arg["--zeppelin-lab=".Length..].Split(',', 4) : new[] { LabZeppelin };
            (ZeppelinLab, ZeppelinClass, ZeppelinOwner, Stage) = (true, parts[0], parts.Length > 1 ? parts[1] : null, "empty");
            ZeppelinWear = parts.Length > 2 && int.TryParse(parts[2], out int wear) ? Math.Clamp(wear, 0, 3) : null;
            ZeppelinPaint = parts.Length > 3 ? parts[3] : null;
            Zep = OriginalZeppelin(parts[0]) ?? EmptyGraft;
        }
        else if (arg.StartsWith("--zeppelin-duel="))
        {
            var parts = arg["--zeppelin-duel=".Length..].Split(',');
            var range = parts.Length > 2 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ? r : ZeppelinDuelSpec.DefaultRangeM;
            var cap = parts.Length > 3 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float c) ? c : ZeppelinDuelSpec.DefaultCapS;
            ZeppelinDuel = new ZeppelinDuelSpec(parts[0], parts.Length > 1 ? parts[1] : parts[0], range, cap);
            Stage = "empty";

            // The originals' graft: the first's, the second built beside it from the same mission.
            Zep = OriginalZeppelin(ZeppelinDuel.Value.A) ?? OriginalZeppelin(ZeppelinDuel.Value.B) ?? EmptyGraft;
        }
        else if (arg == "--traffic") { Traffic = true; }
        else if (arg == "--wake-turrets") { WakeTurrets = true; }
        else if (arg == "--wake-generators") { WakeGenerators = true; }
        else if (arg.StartsWith("--mission=")) { Mission = arg["--mission=".Length..]; }
        else if (arg.StartsWith("--scenario=")) { Scenario = arg["--scenario=".Length..]; ScenarioExplicit = true; }
        else if (arg.StartsWith("--ia=")) { IaPath = arg["--ia=".Length..]; }
        else if (arg.StartsWith("--career-seed=") || arg.StartsWith("--career-contract-seed="))
        {
            string flag = arg[..arg.IndexOf('=')];
            string val = arg[(flag.Length + 1)..];
            if (ulong.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong careerSeed))
            {
                (CareerSeed, CareerDirect) = (careerSeed, flag == "--career-contract-seed");
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"{flag}={val} is not a whole number, ignoring it"));
            }
        }
        else if (arg.StartsWith("--career-job=")) { CareerJob = arg["--career-job=".Length..]; }
        else if (arg.StartsWith("--career-piece="))
        {
            string val = arg["--career-piece=".Length..];
            if (!int.TryParse(val, out _) && Enum.TryParse(val, ignoreCase: true, out SetPieceKind piece))
            {
                CareerPiece = piece;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--career-piece={val} is no set piece (dam, harbour, fort or ruin), ignoring it"));
            }
        }
        else if (arg.StartsWith("--career-own-zep=")) { CareerOwnZep = arg["--career-own-zep=".Length..]; }
        else if (arg.StartsWith("--career-enemy-zep="))
        {
            var parts = arg["--career-enemy-zep=".Length..].Split(',', 2, StringSplitOptions.TrimEntries);
            (CareerEnemyZep, CareerEnemyFitting) = (parts[0], parts.Length > 1 ? parts[1] : null);
        }
        else if (arg.StartsWith("--career-wingmen="))
        {
            string val = arg["--career-wingmen=".Length..];
            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int wingmen) && wingmen >= 0)
            {
                CareerWingmen = wingmen;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--career-wingmen={val} is not a count of wingmen, ignoring it"));
            }
        }
        else if (arg.StartsWith("--career-captain-skill="))
        {
            string val = arg["--career-captain-skill=".Length..];
            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int skill) && skill is >= 0 and <= 9)
            {
                CareerCaptainSkill = skill;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--career-captain-skill={val} is not a rating from 0 to 9, ignoring it"));
            }
        }
        else if (arg.StartsWith("--career-wingman-skill="))
        {
            string val = arg["--career-wingman-skill=".Length..];
            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int skill) && skill is >= 0 and <= 9)
            {
                CareerWingmanSkill = skill;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--career-wingman-skill={val} is not a rating from 0 to 9, ignoring it"));
            }
        }
        else if (arg.StartsWith("--campaign="))
        {
            string val = arg["--campaign=".Length..];
            int lastColon = val.LastIndexOf(':');
            if (lastColon > 0
                && int.TryParse(val[(lastColon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int seq))
            {
                CampaignProfile = val[..lastColon];
                CampaignMissionSeq = seq;
            }
            else
            {
                CampaignProfile = val;
                notes.Add(new SessionSpec.Note("core", $"--campaign={val} has no ':<seq>' mission index, profile only, no mission chosen"));
            }
        }
        else if (arg.StartsWith("--profiles=")) { ProfilesDir = arg["--profiles=".Length..]; }
        else if (arg.StartsWith("--scores=")) { ScoresPath = arg["--scores=".Length..]; }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>The scenario a <c>--stunt</c> or <c>--vs</c> vote asks for, settled before the
    /// arbitration can clear either. <paramref name="stunt"/> and <paramref name="vs"/> are the
    /// votes, <c>--vs</c> having beaten <c>--stunt</c>.</summary>
    internal void ResolveScenario(bool stunt, bool vs)
    {
        // --stunt is free flight over the mission's danger zones: the flight path plus the
        // stunt_flying spawn list. That holds unless the tester pinned another scenario for a specific spawn.
        if (stunt && !ScenarioExplicit)
        {
            Scenario = "stunt_flying";
        }
        // --vs is free-for-all splitscreen deathmatch: the flight path plus the dogfight_ace
        // spawn list, unless the tester pinned another scenario for a specific spawn.
        if (vs && !ScenarioExplicit)
        {
            Scenario = "dogfight_ace";
        }
    }

    /// <summary>The stage and its grafted zeppelin settled against the arbitrated
    /// <paramref name="mode"/>.</summary>
    internal void ResolveStage(List<SessionSpec.Note> notes, SessionMode mode)
    {
        // --stage= replaces the chapter world outright, so it is a flight/spectator affair. There
        // is no gamez to inspect, which is what the static viewer and the anim lab exist for.
        if (Stage != null)
        {
            const string generated = "generated:";
            if (Stage.StartsWith(generated, StringComparison.OrdinalIgnoreCase))
            {
                var world = Mech3.Generated.GeneratedWorld.Parse(Stage[generated.Length..]);
                GeneratedSeed = world?.Seed;
                GeneratedCoast = world?.Coast ?? false;
                GeneratedBiome = world?.Biome;
                if (world == null)
                {
                    notes.Add(new SessionSpec.Note("", $"--stage='{Stage}' is not generated:<biome>[-coast][,<seed>] over a known biome ({string.Join(", ", Mech3.Generated.BiomeProfile.Known)}) offering that sea; ignoring"));
                }
                else
                {
                    Chapter = Mech3.Generated.BiomeProfile.Named(world.Biome)!.Chapter;
                    ChapterGiven = true;
                }
            }
            else if (!string.Equals(Stage, "empty", StringComparison.OrdinalIgnoreCase))
            {
                notes.Add(new SessionSpec.Note("", $"--stage='{Stage}' is not a known stage (only 'empty' or 'generated:<biome>,<seed>'); ignoring"));
            }
            else if (mode == SessionMode.Viewer || mode == SessionMode.AnimLab || NodeName != null)
            {
                notes.Add(new SessionSpec.Note("", "--stage=empty has no gamez to inspect; ignoring it in --viewer/--anim-lab/--node="));
            }
            else
            {
                EmptyStage = true;
            }
        }
        if (SkyAsked != null && !string.Equals(Sky, SkyAsked, StringComparison.OrdinalIgnoreCase))
        {
            var states = GeneratedBiome is { } biome ? Mech3.Generated.BiomeProfile.Named(biome)?.Sky.States : null;
            notes.Add(new SessionSpec.Note("", $"--sky={SkyAsked} names no weather state of {(states is { Count: > 0 } ? $"{GeneratedBiome} ({string.Join(", ", states.Select(s => s.Name))})" : "this world, which has none of its own")}; ignoring"));
        }
        if (WeatherAsked != null && Mech3.Generated.BiomeProfile.KindNamed(WeatherAsked) != Weather)
        {
            var kinds = WeatherKinds;
            notes.Add(new SessionSpec.Note("", $"--weather={WeatherAsked} names no weather kind of {(kinds.Count > 0 ? $"{GeneratedBiome ?? Chapter} ({string.Join(", ", kinds.Select(Mech3.Generated.BiomeProfile.NameOf))})" : "this world, which takes none")}; flying {Mech3.Generated.BiomeProfile.NameOf(Weather)}"));
        }
        // --zep= reads its record's gamez, textures, nets and zeppelins.zrd off the chapter and
        // mission it names. So it takes both rather than threading a second pair through the build.
        // ⚠ Empty stage only: a chapter world already places that hull through --zeppelins.
        if (Zep is { } zep)
        {
            if (!EmptyStage)
            {
                notes.Add(new SessionSpec.Note("", "--zep= grafts onto --stage=empty; a chapter world places its own with --zeppelins. Ignoring it"));
                Zep = null;
            }
            else
            {
                Chapter = zep.Chapter;
                Mission = zep.Mission;
                ChapterGiven = true;
            }
        }
    }

    // --zep='s <chapter>/<mission>:<record>[:team=][:pos=][:net=]. A malformed value keeps the
    // earlier one and says so.
    private void TakeZep(string value, List<SessionSpec.Note> notes)
    {
        var zepSegments = value.Split(':');
        var zepWhere = zepSegments[0].Split('/');
        if (zepWhere.Length != 2 || zepWhere[0].Length == 0 || zepWhere[1].Length == 0
            || zepSegments.Length < 2 || zepSegments[1].Length == 0)
        {
            notes.Add(new SessionSpec.Note("", $"--zep='{value}' is not <chapter>/<mission>:<record>; ignoring it"));
            return;
        }

        int? zepTeam = null;
        Vector3? zepPos = null;
        string? zepNet = null;
        for (int si = 2; si < zepSegments.Length; si++)
        {
            if (zepSegments[si].StartsWith("team="))
                zepTeam = int.Parse(zepSegments[si]["team=".Length..]);
            else if (zepSegments[si].StartsWith("pos="))
                zepPos = SessionSpec.ParseVec3Slashed(zepSegments[si]["pos=".Length..]);
            else if (zepSegments[si].StartsWith("net="))
                zepNet = zepSegments[si]["net=".Length..];
        }
        Zep = new ZepStageSpec(zepWhere[0], zepWhere[1], zepSegments[1], zepTeam, zepPos, zepNet);
    }
}
