using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>The flight's opposition outside the mission directors' own rosters, built in steps of
/// the session build. It covers the <c>--ai</c> squadrons and the mission's zeppelins. It also
/// covers the enemy generators with their wave aeroplanes, and the world AA emplacements. Each step reads the
/// <see cref="BuildState"/> and returns the runtime it built for the session to step in its own
/// order. The session calls the mode directors' phases between the steps.
/// Module entry: docs/architecture/Launch.md on src/Launch/OppositionStage.cs.</summary>
internal sealed class OppositionStage
{
    // How far ahead of P1 a --zeppelin= hull starts, metres: the whole hull in view at the start.
    internal const float FlaggedZeppelinAheadM = 1200f;

    // The same for the zeppelin lab's, near enough that the haze leaves its paint clear.
    internal const float LabZeppelinAheadM = 600f;

    // The faction a --zeppelin= hull wears without an owner: a pirate gang, the side a hull is shot at for.
    internal const string FlaggedZeppelinOwner = "black-hat";

    // How many aeroplanes one generator's wave is built ahead for, and how many one airframe and
    // livery holds however many generators order it. A wave arrives a second or more apart, and a
    // quiet frame refills one. A few deep covers a burst without lengthening the load screen.
    private const int WaveAirframeDepth = 4;
    private const int WaveAirframeCap = 8;

    // The empty stage's squadron ring, metres. Two opposed sides therefore start 2000 m apart,
    // AiModeMachine's decoded attack range, so an --ai= sortie engages without a dead approach.
    private const float SquadronRingRadiusM = 1000f;

    // How far a duel hull's loop steps aside to turn back, metres: about a hull's turning circle. TUNE.
    private const float DuelTurnM = 800f;

    // How many of a --zeppelin= hull's planes fly at once from each hangar bay.
    private const int FlaggedBayMaxActive = 2;

    private readonly Inputs _in;
    // Originals the lab or a duel moved off their mission seat. Their mission's motions would fly them home.
    private readonly HashSet<Node3D> _restaged = new();
    private AiGeneratorRuntime? _generators;
    private Node3D? _flaggedHull;

    // A --zeppelin= hull's hangar bays, its reserve, and the owner's planes they launch in turn.
    private IReadOnlyList<EnemyGeneratorDef> _flaggedBays = Array.Empty<EnemyGeneratorDef>();
    private int _flaggedReserve;
    private IReadOnlyList<string> _flaggedPlanes = Array.Empty<string>();

    /// <summary>The steps over one flight's roster and world.</summary>
    public OppositionStage(Inputs inputs) => _in = inputs;

    /// <summary>Orders the aeroplanes this mission's generators will launch, off the roster blocks
    /// they launch from. The load screen builds them instead of the launch frame. Depth is the
    /// generator's own authored wave size: that is how many arrive before the cycle rests, and a
    /// quiet frame refills one. Public so the wave-launch hitch suite orders exactly as a launch
    /// does rather than modelling it.</summary>
    public static void OrderWaveAirframes(FlightRoster roster,
        IReadOnlyList<EnemyGeneratorDef> defs, IReadOnlyDictionary<string, RosterSpawnPlan> templates)
    {
        int ordered = 0;
        var pilot = AiPilot.HoldingCourse(Vector3.Zero, Vector3.Forward);
        foreach (var def in defs)
        {
            if (CampaignRosterPlan.ResolveGeneratorLaunch(templates, def.VehicleParams, out var plan)
                != GeneratorLaunch.Template || plan == null)
            {
                continue;
            }

            int depth = Math.Clamp(def.WaveSize, 1, WaveAirframeDepth);
            if (roster.OrderWaveAirframes(
                CampaignRosterPlan.SpawnFor(plan, Vector3.Zero, Vector3.Forward, pilot),
                depth, WaveAirframeCap))
            {
                ordered += depth;
            }
        }

        if (ordered > 0)
        {
            Log.Info("world", $"egen: {roster.OwedAirframes} wave aeroplane(s) ordered from {ordered} block slot(s); the load screen builds them so a launch binds one instead of building it");
        }
    }

    /// <summary>The <c>--ai</c> squadrons. Without a net: ahead of P1 on its own spawn heading,
    /// fanned right and left, holding that course. With one: on the net's first node, patrolling
    /// the graph. ⚠ The empty stage anchors each side to the grid origin instead, so a count sweep
    /// repeats one geometry.</summary>
    public void BuildSquadrons(BuildState state, IReadOnlyList<PlayerRig> rigs)
    {
        var spec = _in.Spec;
        var roster = _in.Roster;
        if (spec.Aircraft.AiPlanes is not { Count: > 0 } aiPlanes || rigs.Count == 0
            || rigs[0].Controller is not { } lead)
        {
            return;
        }

        var basis = lead.GlobalTransform.Basis;
        var fwd = -basis.Z;
        var right = basis.X;
        var anchors = spec.World.EmptyStage ? SquadronAnchors(aiPlanes) : null;
        List<AiNet>? nets = null;
        bool netsTried = false;
        int fanIndex = 0;
        int spawnedTotal = 0;
        for (int i = 0; i < aiPlanes.Count; i++)
        {
            var entry = aiPlanes[i];
            string planeName = entry.Plane;
            string? aiDef = entry.Def;
            int? accentId = entry.Accent;
            AiNet? net = null;
            if (entry.Net != null)
            {
                // The stage's built-in ring answers first, since --stage=empty has no chapter
                // index to name and its name is reserved against every shipped one. A chapter
                // net is still named the way it always was, on any stage.
                net = EmptyStage.ResolveNet(entry.Net);
                if (net == null && !netsTried)
                {
                    netsTried = true;
                    try
                    {
                        nets = AiNets.Load(_in.ChapterZrdr);
                    }
                    catch (Exception e)
                    {
                        Log.Warn("flight", $"--ai: cannot read {spec.World.Chapter}'s patrol nets: {e.Message}");
                    }
                }
                net ??= nets != null ? AiNets.Resolve(nets, entry.Net) : null;
                if (net == null)
                    Log.Warn("flight", $"--ai: net '{entry.Net}' is neither the built-in '{EmptyStage.PatrolNetName}' ring nor a net in {spec.World.Chapter}'s neindex; '{planeName}' spawns without a patrol");
            }
            for (int k = 0; k < entry.Count; k++)
            {
                // Per squadron on the ring, per session otherwise, so a command line of
                // one-plane entries keeps exactly the spread it had before n= existed.
                int fi = anchors != null ? k : fanIndex;
                fanIndex++;
                float lateral = 60f * ((fi + 1) / 2) * (fi % 2 == 0 ? 1f : -1f);
                if (net != null)
                {
                    // Spawned on the net itself, so a scripted run sees it patrolling within
                    // seconds. ⚠ Take node positions off the follower, not the record, or an
                    // anchored net puts the plane where the ring is not.
                    var follower = new AiNetFollower(net, Rng.NewSystemRandom(Rng.Ai),
                        trailerTarget: _in.NetTrailers.For(net));
                    var pos = follower.NodePosition(0) + right * lateral;
                    var look = net.Nodes.Count > 1 ? follower.NodePosition(1) : pos + fwd;
                    var pilot = AiPilot.HoldingCourse(pos, look);
                    pilot.Patrol = follower;
                    var spawnedOnNet = roster.SpawnAi(new AiSpawn(
                        planeName, pos, look, pilot, Team: entry.Team, AiDef: aiDef));
                    // The net's own volumes over the gates the assembler took from the airframe
                    // def, the same write a campaign net assignment makes. Without it a CLI
                    // plane flies the machine's decoded defaults whatever net it is given.
                    CampaignRosterPlan.ApplyVolumes(pilot.Machine, net.Volumes, _in.MinAiActiveDist());
                    _in.RegisterVoice(spawnedOnNet, accentId ?? StatsForSpawn(planeName, aiDef)?.AiAccentId);
                    ApplyAiHullPreset(spawnedOnNet);
                }
                else if (anchors != null)
                {
                    var (anchor, facing) = anchors[i];
                    var pos = anchor + facing.Cross(Vector3.Up).Normalized() * lateral;
                    var look = pos + facing;
                    var spawnedOnRing = roster.SpawnAi(new AiSpawn(planeName, pos, look,
                        AiPilot.HoldingCourse(pos, look), Team: entry.Team, AiDef: aiDef));
                    _in.RegisterVoice(spawnedOnRing, accentId ?? StatsForSpawn(planeName, aiDef)?.AiAccentId);
                    ApplyAiHullPreset(spawnedOnRing);
                }
                else
                {
                    var pos = lead.WorldPosition + fwd * 250f + right * lateral;
                    var spawnedAhead = roster.SpawnAi(new AiSpawn(planeName, pos, pos + fwd,
                        AiPilot.HoldingCourse(pos, pos + fwd), Team: entry.Team, AiDef: aiDef));
                    _in.RegisterVoice(spawnedAhead, accentId ?? StatsForSpawn(planeName, aiDef)?.AiAccentId);
                    ApplyAiHullPreset(spawnedAhead);
                }
                spawnedTotal++;
            }
        }
        state.What += $" + {spawnedTotal} AI";
    }

    /// <summary>The mission's zeppelin instances, placed at their authored pose and flown along
    /// their nets as kinematic world nodes. Their damage, broadside cannons and target sub-parts
    /// are wired. A career's hulls (<see cref="CareerDirector.Hulls"/>) are built alone instead, each on
    /// its own team, held at its seat or flying its record's net. Null when the launch asks for none.
    /// ⚠ Build them before the generators, so a zeppelin generator's min_altitude gate reads the
    /// flown host's live Y from the first step.</summary>
    public ZeppelinRuntime? BuildZeppelins(BuildState state, bool iaZeppelinRun,
        ProjectilePool? projectiles, WeaponDefs weaponDefs, IReadOnlyList<CareerHull>? career = null)
    {
        var spec = _in.Spec;
        var held = career ?? Array.Empty<CareerHull>();
        if (!(held.Count > 0 || spec.World.Zeppelins || iaZeppelinRun || spec.World.Zep != null || spec.Match.MissionType == DogfightMissionType.ZeppelinVsZeppelin))
        {
            return null;
        }

        List<ZeppelinDef> zepDefs;
        try
        {
            zepDefs = held.Count > 0 ? held.Select(h => h.Def).ToList() : Zeppelins.Load(state.MissionZrdr);
        }
        catch (IOException e)
        {
            Log.Info("world", $"zep: no zeppelins file for {spec.World.Chapter}/{spec.World.Mission}: {e.Message}");
            zepDefs = new List<ZeppelinDef>();
        }
        IReadOnlyList<AiNet> zepNets;
        int? zepTeamOverride = null;
        Vector3? zepSeat = null;
        Func<ZeppelinDef, Vector3?>? seatOf = null;
        Func<ZeppelinDef, int?>? teamOf = null;
        if (held.Count > 0)
        {
            // A seated hull holds there: its own net would fly it off. Each such net's one node is an
            // armed stop point (id 1), since an untagged node does not halt it. These come first, so
            // they win the name lookup over the chapter nets an unseated hull flies.
            var seated = held.Where(h => h.Seat != null).ToList();
            var nets = seated.Select((h, id) => new AiNet { Id = id, Name = h.Def.Net, Nodes = new[] { new AiNetNode(h.Seat!.Value, new[] { 1f, 1f }) }, Edges = System.Array.Empty<(int A, int B)>(), Volumes = AiVolumeSet.None });
            // A generated world's flown hull brings its own route (A20), ahead of the chapter's nets over old ground.
            var routes = held.Where(h => h.Seat == null && h.Route != null).Select(h => h.Route!);
            zepNets = (seated.Count < held.Count ? nets.Concat(routes).Concat(AiNets.Load(_in.ChapterZrdr)) : nets).ToArray();
            seatOf = def => held.First(h => h.Def == def).Seat;
            teamOf = def => held.First(h => h.Def == def).Team;
        }
        else if (spec.World.Zep is { } graft)
        {
            (zepDefs, zepNets, zepSeat) = GraftedZeppelin(zepDefs, graft);
            zepTeamOverride = graft.Team;
        }
        else
        {
            zepNets = AiNets.Load(_in.ChapterZrdr);
        }
        var world = _in.World;
        var zeppelins = new ZeppelinRuntime(zepDefs,
            name => world?.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null,
            zepNets, _in.NetTrailers.For,
            // The bootstrap has already run the start anims. A hull an SI script owns from its
            // first frame must not be placed at the record seat on top of it.
            host => world is { } w && (_restaged.Contains(host) ? w.Motions.DiscardTransformOn(host) < 0 : w.Motions.DrivesTransform(host)),
            zepTeamOverride, zepSeat, seatOf, teamOf);
        _in.WorldRoot.AddChild(zeppelins);
        // F18: the multi-zone damage half, per-part pools over the world registry, the
        // survivor-count kill, and the DAMAGES_ZEPPELIN gate on the shared pool.
        if (world is { } zepRuntime)
        {
            zeppelins.WireDamage(zepRuntime);
            if (projectiles != null)
            {
                projectiles.WorldDamageGate = zeppelins.GateWeaponDamage;
                if (projectiles.ShooterDamageSink is { } spend)
                    projectiles.ShooterDamageSink = (body, damage, shooter) => !zeppelins.IsOwnTurretRound(body, shooter) && spend(body, damage, shooter);

                // What a hit looks and sounds like. A story mission keeps the original's hits. The zeppelins own it, so it goes with them.
                if (_in.Campaign == null)
                {
                    var hits = new HullHits(zeppelins, new GodotWorldQuery(_in.WorldRoot), zepRuntime.Sounds);
                    zeppelins.AddChild(hits);
                    projectiles.StrikeSink = hits.Strike;
                }
            }
        }

        // zeppelin-travel decision 26, living-sky B11: a side's own rounds never hurt a hull on its team; every hostile team's still do.
        zeppelins.OwnTeamRefused = held.Count > 0;
        zeppelins.BroadsideSparesAircraft = held.Count > 0;

        // A killed hull of our own crashes on the world it flies over.
        if (held.Count > 0)
            KeelClearance.Ground(zeppelins);

        // Only traffic flies neutral. A player's fire turns that one hull to the enemy team.
        foreach (var traffic in held.Where(h => h.Team == AimAssist.NeutralTeam))
            zeppelins.TurnOnFire(traffic.Def.Node, Session.InstantAction.InstantActionRuntime.EnemyTeam);
        // F19: the broadside cannons, real wep_28 rounds through the shared pool, the
        // authored deploy/retract anims, targets from the record. After WireDamage so
        // F18's cannon pools exist (a destroyed cannon thins the volley).
        if (projectiles != null)
        {
            zeppelins.WireCannons(projectiles, weaponDefs);

            // No script engages a --zeppelin= hull's broadside, so it is engaged from the start.
            if (_flaggedHull != null && !spec.World.ZeppelinLab)
                zeppelins.SetCannonsEngaged(held[0].Def.Node, true, "--zeppelin=");
        }
        // B14: the zeppelin sub-parts are the one thing that makes a structure selectable. The
        // zeppelins are built AFTER the rigs, so the feed is bound here, not in the assembler. Every pane shares the one runtime; each fills its own list from it.
        _in.Roster.SetTargetSubParts(into => zeppelins.CollectTargetParts(into));
        Log.Info("world", $"zep: {zeppelins.LiveCount} of {zepDefs.Count} zeppelin(s) placed for {spec.World.Chapter}/{spec.World.Mission}");
        state.What += $" + {zeppelins.LiveCount} zeppelin(s)";
        return zeppelins;
    }

    /// <summary><c>--zeppelin=</c>'s hull for <see cref="BuildZeppelins"/>, built in its owner's colours on the enemy team.
    /// It flies the route of the flown mission's first zeppelin record whose net resolves. It starts
    /// 1200 m ahead of P1 at P1's height, broadside on. Null, with one log line, where
    /// it cannot fly; the session flies on without it. The zeppelin lab's hull stands half as far, neutral, with no planes to launch.</summary>
    public IReadOnlyList<CareerHull>? FlaggedZeppelin(BuildState state, IReadOnlyList<PlayerRig> rigs, TextureArchive? decals, bool ownZeppelins)
    {
        var spec = _in.Spec;
        var lab = spec.World.ZeppelinLab ? LabZeppelin(spec.World) : null;
        if ((lab?.Class ?? spec.World.ZeppelinClass) is not { } name)
            return null;
        string model = $"{GeneratedModels.Folder}/{name}.glb.bin";
        string ownerId = lab?.Owner ?? spec.World.ZeppelinOwner ?? FlaggedZeppelinOwner;
        var owner = ownerId == CargoHull.Gang.Id ? CargoHull.Gang : Factions.Shipped.Of(ownerId);
        var classes = ZeppelinCatalogue.Shipped.Classes;
        List<ZeppelinDef> records;
        List<AiNet> nets;
        try
        {
            records = Zeppelins.Load(state.MissionZrdr);
            nets = AiNets.Load(_in.ChapterZrdr);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            (records, nets) = (new List<ZeppelinDef>(), new List<AiNet>());
        }

        var borrowed = records.FirstOrDefault(d => AiNets.ByName(nets, d.Net) != null);

        // The lab stands an original as its own mission record, its hull already grafted into the world.
        if (lab != null && WorldSpec.OriginalZeppelin(name) is { } original)
        {
            var lead0 = rigs.Count > 0 ? rigs[0].Controller : null;
            if (lead0 == null || records.FirstOrDefault(r => r.Node.Equals(original.Record, StringComparison.OrdinalIgnoreCase)) is not { } own
                || _in.World?.FindNodes(own.Node) is not [var host, ..])
            {
                Log.Warn("world", $"--zeppelin-lab={name}: no such record in {spec.World.Chapter}/{spec.World.Mission}, no hull is built");
                return null;
            }

            var front = new Vector3(-lead0.GlobalBasis.Z.X, 0f, -lead0.GlobalBasis.Z.Z).Normalized();
            var side = front.Cross(Vector3.Up);
            var stood = own with
            {
                Position = lead0.WorldPosition + (front * LabZeppelinAheadM),
                YawDeg = Mathf.RadToDeg(Mathf.Atan2(-side.X, -side.Z)),
                PitchDeg = 0f,
                Deactivated = false,
                Targets = new[] { "player" },
            };
            _flaggedHull = host;
            _restaged.Add(host);
            Log.Info("world", $"--zeppelin-lab={name}: the original at ({stood.Position.X:0},{stood.Position.Y:0},{stood.Position.Z:0}), neutral");
            return new[] { new CareerHull(stood, AimAssist.NeutralTeam, stood.Position) };
        }

        string? refused = ownZeppelins || _in.Campaign != null || spec.World.Zeppelins || (spec.World.Zep != null && lab == null) ? "this session places zeppelins of its own"
            : !classes.TryGetValue(name, out var cls) ? $"'{name}' is no zeppelin class (known: {string.Join(", ", classes.Keys.Order(StringComparer.Ordinal))})"
            : !Godot.FileAccess.FileExists(model) ? $"{name} has no model, {model} does not exist"
            : owner == null ? $"'{ownerId}' is no faction id"
            : borrowed == null ? $"{spec.World.Chapter}/{spec.World.Mission} has no zeppelin record on a net to borrow a route from"
            : rigs.Count == 0 || rigs[0].Controller == null ? "there is no player to put it ahead of"
            : null;
        if (refused != null)
        {
            Log.Warn("world", $"--zeppelin={name}: {refused}, no hull is built");
            return null;
        }

        var lead = rigs[0].Controller!;
        var ahead = new Vector3(-lead.GlobalBasis.Z.X, 0f, -lead.GlobalBasis.Z.Z).Normalized();
        var bow = ahead.Cross(Vector3.Up);
        var def = ZeppelinRigger.Record(classes[name], borrowed!) with
        {
            Position = lead.WorldPosition + (ahead * (lab == null ? FlaggedZeppelinAheadM : LabZeppelinAheadM)),
            YawDeg = Mathf.RadToDeg(Mathf.Atan2(-bow.X, -bow.Z)),
            PitchDeg = 0f,
            Deactivated = false,

            // A borrowed record may author no targets (IA1's does not), and its broadside then never fires.
            Targets = new[] { "player" },
        };
        // The cargo zeppelin builds with its own remainder, on the fittings the lab picked, else seed 0's.
        _flaggedHull = _in.World is not { } world ? null
            : name == CargoHull.Node ? CargoHull.Build(world.WorldRoot ?? _in.WorldRoot, world, owner, decals, CargoHull.SeedOf(lab?.Fitting), paint: lab?.Paint, wear: lab?.Wear, lands: lab?.Fitting == Boarding.DeckPart)
            : CargoHull.Build(classes[name], world.WorldRoot ?? _in.WorldRoot, world, owner, logo: CargoHull.LogoOf(owner, decals), wires: lab?.Wires == true, paint: lab?.Paint, wear: lab?.Wear);
        if (_flaggedHull == null)
            return null;
        if (lab != null)
        {
            Log.Info("world", $"--zeppelin-lab={name}: in {owner!.Id}'s colours at ({def.Position.X:0},{def.Position.Y:0},{def.Position.Z:0}), neutral");
            return new[] { new CareerHull(def, AimAssist.NeutralTeam, def.Position) };
        }

        _flaggedBays = ZeppelinRigger.Bays(classes[name], def, FlaggedBayMaxActive);
        _flaggedReserve = classes[name].Reserve;
        _flaggedPlanes = Factions.Shipped.AirframesOf(owner!.Id).Select(StockAirframes.Node).ToArray();
        Log.Info("world", $"--zeppelin={name}: in {owner.Id}'s colours at ({def.Position.X:0},{def.Position.Y:0},{def.Position.Z:0}) on {borrowed!.Node}'s net '{def.Net}', enemy team");
        return new[] { new CareerHull(def, Session.InstantAction.InstantActionRuntime.EnemyTeam, null) };
    }

    /// <summary><c>--zeppelin-duel=</c>'s two hulls for <see cref="BuildZeppelins"/>, the first on the player's team, the second on the
    /// enemy's, each the other's broadside target. They fly level at P1's height on opposite parallel courses,
    /// the range apart, each starting the range (at least a turn's width) short of abeam. Each runs as far past, turns back and passes again. Null where the launch asks for no duel or a hull cannot be built.</summary>
    public IReadOnlyList<CareerHull>? DuelHulls(BuildState state, IReadOnlyList<PlayerRig> rigs, TextureArchive? decals)
    {
        if (_in.Spec.World.ZeppelinDuel is not { } duel || _in.World is not { } world || rigs.Count == 0 || rigs[0].Controller is not { } lead)
            return null;
        List<ZeppelinDef> records;
        try
        {
            records = Zeppelins.Load(state.MissionZrdr);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            records = new List<ZeppelinDef>();
        }

        var names = new[] { duel.A, duel.B };
        var nodes = names.Select((n, i) => WorldSpec.OriginalZeppelin(n)?.Record ?? $"duel{i}_{n}").ToArray();
        var classes = ZeppelinCatalogue.Shipped.Classes;
        var borrowed = records.FirstOrDefault();
        var owner = Factions.Shipped.Of(FlaggedZeppelinOwner);
        var ahead = new Vector3(-lead.GlobalBasis.Z.X, 0f, -lead.GlobalBasis.Z.Z).Normalized();
        var course = ahead.Cross(Vector3.Up);
        var middle = lead.WorldPosition + (ahead * FlaggedZeppelinAheadM);
        var hulls = new List<CareerHull>();
        for (int i = 0; i < 2; i++)
        {
            var original = WorldSpec.OriginalZeppelin(names[i]);
            var own = original != null ? records.FirstOrDefault(r => r.Node.Equals(original.Value.Record, StringComparison.OrdinalIgnoreCase)) : null;
            string? refused = nodes[0] == nodes[1] ? "an original cannot meet itself, only one hull of a record is built"
                : original != null && (own == null || world.FindNodes(own.Node).Count == 0) ? $"{names[i]} is not in {_in.Spec.World.Chapter}/{_in.Spec.World.Mission}; two originals must share a mission"
                : original == null && !classes.ContainsKey(names[i]) ? $"'{names[i]}' is neither a zeppelin class nor an original"
                : borrowed == null ? "the grafted mission has no zeppelin record to borrow from"
                : null;
            if (refused != null)
            {
                Log.Warn("world", $"--zeppelin-duel: {refused}, no duel");
                return null;
            }

            // The first flies along the course, the second back along it on the far line. Each runs at least a turn's width past abeam.
            float run = Mathf.Max(duel.RangeM, DuelTurnM);
            var dir = i == 0 ? course : -course;
            var start = middle + (ahead * (i * duel.RangeM)) - (dir * run);
            var def = (own ?? ZeppelinRigger.Record(classes[names[i]], borrowed!)) with
            {
                Node = nodes[i],
                Net = $"duel{i}",
                Position = start,
                YawDeg = Mathf.RadToDeg(Mathf.Atan2(-dir.X, -dir.Z)),
                PitchDeg = 0f,
                Deactivated = false,
                Targets = new[] { nodes[1 - i] },
            };
            if (own != null)
                _restaged.Add(world.FindNodes(own.Node)[0]);
            if (original == null && (names[i] == CargoHull.Node
                    ? CargoHull.Build(world.WorldRoot ?? _in.WorldRoot, world, owner, decals, node: nodes[i])
                    : CargoHull.Build(classes[names[i]], world.WorldRoot ?? _in.WorldRoot, world, owner, logo: CargoHull.LogoOf(owner, decals), node: nodes[i])) == null)
                return null;
            var route = new AiNet
            {
                Id = 1000 + i,
                Name = def.Net,
                // A loop run past abeam, both turning back to the same side, so every pass is the range apart.
                Nodes = new[] { start, start + (dir * 2f * run), start + (dir * 2f * run) - (ahead * DuelTurnM), start - (ahead * DuelTurnM) }
                    .Select(at => new AiNetNode(at, Array.Empty<float>())).ToArray(),
                Edges = new[] { (0, 1), (1, 2), (2, 3), (3, 0) },
                Volumes = AiVolumeSet.None,
            };
            hulls.Add(new CareerHull(def, i == 0 ? AimAssist.PlayerTeam : Session.InstantAction.InstantActionRuntime.EnemyTeam, null, route));
        }

        Log.Info("world", $"--zeppelin-duel: {nodes[0]} against {nodes[1]}, {duel.RangeM:0} m apart on opposite courses, cap {duel.CapS:0} s");
        return hulls;
    }

    /// <summary>Free flight's neutral traffic for <see cref="BuildZeppelins"/>, built on the flown mission's zeppelin routes by
    /// <paramref name="seed"/> (<see cref="Traffic"/>). Null where the launch asks for none, places zeppelins of its own or
    /// flies on a network.</summary>
    // shortcut: a networked free flight carries no traffic, since a hull's turn to hostile is not sent to a guest. Send it to carry traffic there.
    public IReadOnlyList<CareerHull>? TrafficHulls(BuildState state, TextureArchive? decals, ulong seed, bool ownZeppelins)
    {
        var spec = _in.Spec;
        if (!spec.World.Traffic || ownZeppelins || _in.Campaign != null || spec.World.Zeppelins || spec.World.Zep != null || spec.World.ZeppelinClass != null
            || spec.Kind.Versus || spec.Kind.Stunt || spec.Match.NetHostPort != null || spec.Match.NetJoin != null || _in.World is not { } world)
            return null;
        List<ZeppelinDef> records;
        List<AiNet> nets;
        try
        {
            records = Zeppelins.Load(state.MissionZrdr);
            nets = AiNets.Load(_in.ChapterZrdr);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return null;
        }

        var routes = records.Where(d => AiNets.ByName(nets, d.Net) != null).DistinctBy(d => d.Net).ToList();
        var classes = ZeppelinCatalogue.Shipped.Classes;
        var hulls = new List<CareerHull>();
        foreach (var pick in Traffic.Choose(seed, routes.Count, null, classes.Values, Factions.Shipped.All))
        {
            var cls = classes[pick.Class];
            var traffic = new TrafficHull(cls, Factions.Shipped.Of(pick.Owner)!, new CareerHull(Traffic.Record(cls, routes[pick.Route], hulls.Count), AimAssist.NeutralTeam, null));
            if (Traffic.Build(traffic, world.WorldRoot ?? _in.WorldRoot, world, decals, seed) == null)
                continue;
            hulls.Add(traffic.Hull);
            Log.Info("world", $"traffic: {traffic.Hull.Def.Node} in {traffic.Owner.Id}'s colours on {routes[pick.Route].Node}'s net '{traffic.Hull.Def.Net}', neutral");
        }

        return hulls.Count > 0 ? hulls : null;
    }

    /// <summary>The mission's egen enemy generators, spawning through the roster and loaded here
    /// because the drop rules need the built world. An Instant Action zeppelin run asks for them
    /// itself: its generator is the only way an enemy reaches the air. A <c>--zeppelin=</c> hull's
    /// hangar bays join them, credited with its reserve. Null when none run.
    /// </summary>
    public AiGeneratorRuntime? BuildGenerators(BuildState state, bool iaZeppelinRun,
        ZeppelinRuntime? zeppelins)
    {
        var spec = _in.Spec;
        if (!(spec.World.Generators || iaZeppelinRun || _flaggedBays.Count > 0))
        {
            return null;
        }

        var roster = _in.Roster;
        var campaign = _in.Campaign;
        List<EnemyGeneratorDef> egenDefs;
        try
        {
            egenDefs = spec.World.Generators || iaZeppelinRun ? EnemyGenerators.Load(state.MissionZrdr) : new List<EnemyGeneratorDef>();
        }
        catch (IOException e)
        {
            Log.Info("world", $"egen: no generator file for {spec.World.Chapter}/{spec.World.Mission}: {e.Message}");
            egenDefs = new List<EnemyGeneratorDef>();
        }
        egenDefs.AddRange(_flaggedBays);
        var chapterNets = AiNets.Load(_in.ChapterZrdr);
        // The parameter blocks a generator's vehicle.params names are mission data, not campaign
        // state. A launch resolves its block on any run that turns the generators on. Otherwise
        // the aircraft flies a CLI airframe with none of the block's authored fields.
        var generatorTemplates = CampaignRosterPlan.GeneratorTemplates(
            state.MissionZrdr, VehicleDefs.Load(state.Zrdr), chapterNets);
        float generatorActiveDist = _in.MinAiActiveDist();
        var generatorSurface = _in.EnsureSurfaceVehicles();

        // The template's own fields, applied as the campaign roster applies them. Then its
        // accent, so a generated pilot is heard as the block the mission authored.
        LaunchedVehicle SpawnFromGenerator(EnemyGeneratorDef def, Vector3 pos, Vector3 look,
            AiPilot pilot)
        {
            // The decoded launch name: one counter across the mission's generators. A second
            // launch off the same template is then a distinct node rather than a rename.
            int ordinal = _generators?.LaunchOrdinal ?? 0;

            // A --zeppelin= hull's bay launches its owner's planes in turn, hostile to the player.
            if (_flaggedBays.Contains(def))
            {
                if (_generators is { RefusesOwnAircraft: true })
                    return LaunchedVehicle.Refusal;
                string plane = _flaggedPlanes.Count > 0 ? _flaggedPlanes[ordinal % _flaggedPlanes.Count] : spec.World.GeneratorsPlane;
                return roster.SpawnAi(new AiSpawn(plane, pos, look, pilot, Team: Session.InstantAction.InstantActionRuntime.EnemyTeam,
                    ShippedSkins: true, NodeName: EnemyGenerators.LaunchName(plane, ordinal)));
            }

            switch (CampaignRosterPlan.ResolveGeneratorLaunch(
                generatorTemplates, def.VehicleParams, out var plan))
            {
                case GeneratorLaunch.Empty:
                    // The decoded empty launch: a label naming no block builds nothing, and
                    // the runtime counts the launch anyway. Never an airframe in its place.
                    Log.Info("world", $"egen: '{def.Node}' params '{def.VehicleParams}' names no roster block: the launch builds nothing");
                    return default;
                case GeneratorLaunch.Surface:
                    // A hull off a ship generator: never an airframe in its place. With no
                    // surface runtime on this stage the launch is the counted empty one.
                    var hull = plan!;
                    if (generatorSurface == null)
                    {
                        Log.Info("world", $"egen: '{def.Node}' params '{def.VehicleParams}' names the hull '{hull.Def}', which this stage cannot build: the launch builds nothing");
                        return default;
                    }
                    string hullName = EnemyGenerators.LaunchName(EnemyGenerators.LaunchBase(hull.Name), ordinal);
                    var hullLaunch = new LaunchedVehicle(null, generatorSurface.Spawn(hull, pos, look - pos, hullName));
                    campaign?.RegisterGeneratorLaunch(hullName, hullLaunch, hull);
                    return hullLaunch;
                case GeneratorLaunch.Airframe when _generators is { RefusesOwnAircraft: true }:
                    return LaunchedVehicle.Refusal;
                case GeneratorLaunch.Airframe:
                    // ⚠ shippedSkins: a generated aircraft is the mission's enemy, so it
                    // keeps its own textures rather than the player militia's default.
                    return roster.SpawnAi(new AiSpawn(
                        spec.World.GeneratorsPlane, pos, look, pilot, ShippedSkins: true,
                        NodeName: EnemyGenerators.LaunchName(spec.World.GeneratorsPlane, ordinal)));
            }
            // A guest builds a generator aircraft only when the host's launch arrives, at the
            // admission ordinal the host gave it.
            if (_generators is { RefusesOwnAircraft: true })
                return LaunchedVehicle.Refusal;
            var template = plan!;
            string launchName = EnemyGenerators.LaunchName(EnemyGenerators.LaunchBase(template.Name), ordinal);
            var launched = roster.SpawnAi(CampaignRosterPlan.SpawnFor(template, pos, look, pilot, launchName));
            CampaignRosterPlan.ApplyPlan(pilot, template, generatorActiveDist);
            _in.RegisterVoice(launched, template.AccentId);
            // The mission script counts and commands the launch by this name. The campaign
            // roster must hold it, or a DEDG over its group reads the group as empty.
            campaign?.RegisterGeneratorLaunch(launchName, launched, template);
            return launched;
        }

        var wr = _in.World;
        var generators = _generators = new AiGeneratorRuntime(egenDefs,
            wr == null ? null
                : (name, scope) => wr.FindNodes(name, scope) is { Count: > 0 } hits ? hits[0] : null,
            chapterNets, spec.World.GeneratorsPlane, SpawnFromGenerator,
            wr == null ? null : (name, host, backward) => ModelAnimations.Play(wr, host, name, backward),
            wr == null ? null : (name, host) => ModelAnimations.Stop(wr, host, name),
            _in.NetTrailers.For);
        _in.WorldRoot.AddChild(generators);
        // Cutscene callback 800 credits through the runtime's host chain. Bound after the
        // ladder switch's last bind, which its chaining requires.
        if (wr != null)
        {
            generators.BindCallbackHost(wr);
        }
        // --wake-generators: the script's whole WAKEUP_GENERATOR credit granted at build.
        if (spec.World.WakeGenerators)
        {
            campaign?.WakeGenerators(generators);
        }

        if (_flaggedBays.Count > 0)
        {
            int bays = generators.GrantWaveCapacity(_flaggedBays[0].Node, _flaggedReserve);
            Log.Info("world", $"egen: --zeppelin={_flaggedBays[0].Node}: {bays} hangar bay(s) share a reserve of {_flaggedReserve}, launching [{string.Join(", ", _flaggedPlanes)}]");
        }

        // A dead zeppelin permanently disables its generator (the decoded rule; F18
        // supplies the death the B6 stub waited on).
        if (zeppelins != null)
        {
            zeppelins.ZeppelinKilled += node => generators.NotifyHostDied(node);
        }
        // A fixed installation (the submarine) has no destroyed flag of its own. Its death is its
        // healthy node going inactive, which DamageAt raises the same way.
        if (wr != null)
        {
            wr.DestructibleKilled += node => generators.NotifyHostDied(node);
        }
        Log.Info("world", $"egen: {generators.LiveCount} of {egenDefs.Count} generator(s) live for {spec.World.Chapter}/{spec.World.Mission}, spawning '{spec.World.GeneratorsPlane}'");
        state.What += $" + {generators.LiveCount} generator(s)";
        OrderWaveAirframes(roster, egenDefs, generatorTemplates);
        return generators;
    }

    /// <summary>World AA emplacements: the standalone ai.zrd family, placed against this chapter's
    /// built world unconditionally, like the original's own placement pass. Shipped ACTIVATED
    /// decides which are awake; <c>--wake-turrets</c> stands in for the mission script's
    /// WAKEUP_TURRETS. Null without a world or a turret table.</summary>
    public TurretEmplacementRuntime? PlaceEmplacements(BuildState state, TurretDefs? turretDefs,
        WeaponDefs weaponDefs, ProjectilePool projectiles, ZeppelinRuntime? zeppelins,
        IReadOnlyList<(Node3D Node, bool Objective, string Name)> zeppelinTurretSwitch)
    {
        var spec = _in.Spec;
        if (state.WorldRuntime is not { } placedRt || turretDefs == null)
        {
            return null;
        }

        // A world gun's voice hangs under the world's own sound node, never inside the subtree
        // it fires from. The animation runtime's node memoization holds only while nothing adds
        // to a world subtree at runtime. Null home leaves every gun silent, as --mute does.
        var gunVoices = placedRt.Sounds is { } soundHome
            ? new GunVoiceHome(soundHome, state.Sounds, state.SoundDefs, _in.PlayerPositions)
            : null;
        var turrets = new TurretEmplacementRuntime(turretDefs, weaponDefs,
            (pattern, scope) => placedRt.FindNodes(pattern, scope), projectiles,
            gunVoices);
        // ⚠ Into the tree AFTER the zeppelin runtime. The physics tick follows tree order, which
        // lets a slung mount read its ride's moved pose on a realtime clock.
        _in.WorldRoot.AddChild(turrets);
        // A generated world's own guns are nobody's until a job takes them, so a fort no job names is no target.
        // ⚠ Before the hulls' fan, which gives an airship's guns its team.
        if (spec.World.GeneratedBiome != null)
            Log.Info("flight", $"turrets: {turrets.SetTeamUnder(_in.WorldRoot, AimAssist.NeutralTeam)} emplacement(s) of the generated world stand neutral");
        // The rest of the zeppelin record's team fan: its guns, which do not exist until here.
        zeppelins?.FanTeamsOntoTurrets(turrets);
        PaceZeppelinGuns(zeppelins, spec, state.Zrdr);
        // A --zeppelin= hull is there to be fought, so its guns are awake as a career's woken hull's are.
        if (_flaggedHull != null)
            turrets.SetActivatedUnder(_flaggedHull, true);
        int awakeByData = turrets.AwakeCount;
        // The Instant Action zeppelin turret arm. ⚠ Run it BEFORE --wake-turrets, which stands
        // in for a mission script and therefore wins, the same order the original has.
        foreach (var (zepNode, objective, zepName) in zeppelinTurretSwitch)
        {
            int touched = turrets.SetActivatedUnder(zepNode, objective);
            if (touched > 0)
            {
                string arm = objective ? "ACTIVATED with the objective" : "stowed with the hull";
                Log.Info("flight", $"ia: zeppelin '{zepName}' turrets: {touched} emplacement(s) {arm}");
            }
        }
        int woken = spec.World.WakeTurrets ? turrets.WakeAll() : 0;
        string wokenTail = woken > 0 ? $", {woken} woken by --wake-turrets" : string.Empty;
        // ⚠ Alive as well as awake: a census of the wake state alone reads identically
        // whether the guns can fire or not.
        Log.Info("flight", $"turrets: {turrets.Count} world emplacement(s) placed for {spec.World.Chapter} ({awakeByData} awake by data, {turrets.Count - awakeByData} dormant{wokenTail}); {turrets.AwakeCount} awake and {turrets.AliveCount} alive now");
        if (turrets.Count > 0)
        {
            state.What += $" + {turrets.Count} emplacement(s)";
        }
        return turrets;
    }

    /// <summary>The hull the zeppelin lab stands: what its Respawn asked for, else <c>--zeppelin-lab=</c>'s.</summary>
    internal static UI.Labs.ZeppelinLab.Choice LabZeppelin(WorldSpec world) =>
        UI.Labs.ZeppelinLab.Asked ?? new UI.Labs.ZeppelinLab.Choice(world.ZeppelinClass!, world.ZeppelinOwner ?? FlaggedZeppelinOwner, world.ZeppelinPaint, GunRate: world.ZeppelinGunShare, Wear: world.ZeppelinWear);

    // Every zeppelin's gun turrets at the saved share of a plane gun's rate. Every plane's catalogue gives a calibre the same
    // refire, so the human's plane serves, and co-op peers agree.
    private static void PaceZeppelinGuns(ZeppelinRuntime? zeppelins, SessionSpec spec, ZrdrSet zrdr)
    {
        float share = spec.World.ZeppelinGunShare;
        if (zeppelins == null || zeppelins.LiveCount == 0 || share <= 0f)
            return;
        var parts = new List<HullPart>();
        for (int i = 0; i < zeppelins.LiveCount; i++)
            zeppelins.CollectHullParts(i, parts);
        var refire = PlaneStats.Load(zrdr, AircraftSpec.DefaultPlane).GunRefireSeconds;
        int paced = TurretController.PaceAsPlaneGuns(parts.Select(p => p.Source).OfType<TurretController>().Distinct(), share, refire);
        Log.Info("flight", $"turrets: {paced} zeppelin gun turret(s) at {share:0.##} of a plane gun's rate");
    }

    // One placement slot per side on a ring about the grid origin, each squadron facing the centre.
    // Two sides therefore start 2 * SquadronRingRadiusM apart, which is AiModeMachine's decoded
    // engagement gate, so they are in contact from the first frames. A teamless entry is its own
    // side: a spawn naming no team= takes its own banded id (AimAssist.TeamOfPilot) regardless.
    // ⚠ Slot order is first appearance on the command line, not team id, so adding an entry does
    // not renumber the sides already there.
    private static List<(Vector3 Anchor, Vector3 Facing)> SquadronAnchors(IReadOnlyList<AiPlaneEntry> entries)
    {
        var slotOf = new Dictionary<int, int>();
        var keys = new int[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            keys[i] = entries[i].Team ?? int.MinValue + i;
            if (!slotOf.ContainsKey(keys[i]))
                slotOf[keys[i]] = slotOf.Count;
        }
        var anchors = new List<(Vector3, Vector3)>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            float angle = Mathf.Tau * slotOf[keys[i]] / slotOf.Count;
            var anchor = new Vector3(Mathf.Sin(angle) * SquadronRingRadiusM,
                EmptyStage.SpawnAltitude, -Mathf.Cos(angle) * SquadronRingRadiusM);
            if (entries[i].Pos is { } over)
                anchor = over;
            var toCentre = new Vector3(-anchor.X, 0f, -anchor.Z);
            anchors.Add((anchor, toCentre.LengthSquared() > 0.001f
                ? toCentre.Normalized() : Vector3.Forward));
        }
        return anchors;
    }

    // --zep=: the named record alone, on a one-node net at the stage seat unless net= names the
    // stage's built-in ring (EmptyStage.PatrolNet). The net is synthetic: a chapter net would fly
    // the hull to its own authored coordinates, thousands of metres from the squadron ring.
    // ⚠ It must have a net at all. A def whose net does not resolve is placed but held OUT of the
    // live list. Its zones then never wire, and nothing on it can be shot. The seat defaults to the grid origin at the record's own altitude, inside that ring.
    private static (List<ZeppelinDef> Defs, IReadOnlyList<AiNet> Nets, Vector3? Seat) GraftedZeppelin(
        IReadOnlyList<ZeppelinDef> all, ZepStageSpec graft)
    {
        var only = new List<ZeppelinDef>();
        foreach (var def in all)
        {
            if (def.Node.Equals(graft.Record, StringComparison.OrdinalIgnoreCase))
                only.Add(def);
        }
        if (only.Count == 0)
        {
            Log.Info("world", $"zep: '{graft.Record}' has no record in {graft.Chapter}/{graft.Mission}'s zeppelins.zrd.json, the hull is built but nothing is wired to it");
            return (only, System.Array.Empty<AiNet>(), null);
        }
        var seat = graft.Pos ?? new Vector3(0f, only[0].Position.Y, 0f);
        // net= puts the hull on the stage's built-in ring rather than the one-node net above. A
        // grafted airship then patrols the same graph an --ai= plane can be named onto. It is rebadged
        // with the record's own net name, since the runtime resolves a def's route BY that name.
        var ring = graft.Net != null ? EmptyStage.ResolveNet(graft.Net) : null;
        if (graft.Net != null && ring == null)
        {
            Log.Info("world", $"zep: net '{graft.Net}' is not the built-in '{EmptyStage.PatrolNetName}' ring; '{graft.Record}' station-keeps at its seat instead");
        }
        var nets = new List<AiNet>
        {
            new AiNet
            {
                Id = ring?.Id ?? 0,
                Name = only[0].Net,
                Nodes = ring is { } onRing
                    ? onRing.Nodes
                    : new[] { new AiNetNode(seat, System.Array.Empty<float>()) },
                Edges = ring?.Edges ?? System.Array.Empty<(int A, int B)>(),
                Volumes = ring?.Volumes ?? AiVolumeSet.None,
            },
        };
        Log.Info("world", $"zep: graft '{graft.Record}' from {graft.Chapter}/{graft.Mission} seated at ({seat.X:0},{seat.Y:0},{seat.Z:0}), {(ring != null ? $"flying the '{EmptyStage.PatrolNetName}' ring, " : "")}{(graft.Team is { } t ? $"team {t}" : "team as the record authors it")}");
        return (only, nets, seat);
    }

    // --ai-damage=: spends this AI plane's hull down to the ordered fraction at build, so a scripted
    // shot catches its injure_anims stages already up. Armour first and health second, in two exact
    // spends, the take-hit flow's order. An AI airframe resolves no zones, so both land in the
    // whole pair the ladder reads. ⚠ Never drives the pool to zero, a
    // preset that kills would leave a wreck where the point is a flying, burning aircraft.
    private void ApplyAiHullPreset(FlightController? controller)
    {
        if (_in.Spec.Aircraft.AiHullDamage is not { } fraction || controller?.Damage is not { } damage)
            return;
        if (damage.WholeArmor > 0f)
            damage.Apply("hull", 0f, damage.WholeArmor);
        float spend = damage.WholeHealth - (Mathf.Max(fraction, 0.01f) * damage.WholeHealthMax);
        if (spend > 0f)
            damage.Apply("hull", spend, 0f);
        controller.Presentation.Visuals?.OnHullDamage(damage.SummaryHealthFraction);
        Log.Info("flight", $"ai damage preset: {controller.Name} hull at {damage.SummaryHealthFraction * 100f:0}% ({damage.WholeHealth:0.0}/{damage.WholeHealthMax:0})");
    }

    // The AI flavour of one airframe as the roster would load it, read for the def's pilot facts
    // at spawn. The roster reads the same cached object. Null when the def cannot resolve.
    private PlaneStats? StatsForSpawn(string planeName, string? aiDef)
    {
        try
        {
            return _in.AiStatsFor(planeName, aiDef);
        }
        catch (Exception e)
        {
            Log.Warn("flight", $"ai: cannot resolve '{aiDef ?? planeName}': {e.Message}");
            return null;
        }
    }

    /// <summary>What the opposition is built over: the roster the aircraft spawn through, the
    /// world it is placed against, and the session's voice and skills readers.</summary>
    internal sealed class Inputs
    {
        public SessionSpec Spec = null!;
        public Node3D WorldRoot = null!;
        public FlightRoster Roster = null!;
        public NetTrailerTargets NetTrailers = null!;
        public ZrdrSet ChapterZrdr = ZrdrSet.None;
        public AnimRuntime? World;
        public CampaignDirector? Campaign;
        // player.json's activation floor, read at each use as the session reads it.
        public Func<float> MinAiActiveDist = null!;
        // The roster's own AI stats reader, the same cache the roster builds from.
        public Func<string, string?, PlaneStats> AiStatsFor = null!;
        public Action<FlightController?, int?> RegisterVoice = null!;
        // The session's surface-vehicle runtime, built on first need.
        public Func<SurfaceVehicleRuntime?> EnsureSurfaceVehicles = null!;
        public Func<IReadOnlyList<Vector3>> PlayerPositions = null!;
    }
}
