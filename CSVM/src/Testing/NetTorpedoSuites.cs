using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Net;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Who decides that a torpedo is shot down, between a host and two guests in one process. They fly
/// the chapter's <c>MP3</c> map over a late and lossy link. Every torpedo leaves by the pylon launch's own
/// two calls, from a place that gives it a clear run at the enemy hull. Both hulls' guns sleep, and the
/// suite fires a turret's rounds itself, on the machine a reading needs them on.</summary>
internal static class NetTorpedoSuites
{
    private const ulong HostSeed = 0x70BEED0UL;

    private const int HostSeat = 0;
    private const int ShooterSeat = 1;
    private const int OtherSeat = 2;

    private const string EnemyHull = "multiplayer1zep";
    private const string AiField = "--ai=player_pfighter:n=2";

    // The link: 60 ms and a quarter of every unreliable payload lost.
    private const double Latency = 0.06;
    private const double Jitter = 0.02;
    private const double Loss = 0.25;

    // Longer than a reliable message takes to the host, and to the host and on to a guest, in sim steps.
    private const int HopSteps = 6;
    private const int CrossSteps = 12;

    // Longer than any of these torpedoes flies.
    private const int FlightSteps = 150;

    // The physics space is brought in step every few steps (docs/verification.md INSTR-13).
    private const int SyncEvery = 5;

    // The run at the bags' flank. Nothing can strike a torpedo for its first 300 m. A launcher faster than any
    // aeroplane covers them with half a second to go, which saves the suite time.
    private const float RunSeconds = 1.6f;
    private const float LauncherSpeed = 300f;

    // How far behind its torpedo a turret's round leaves, along its line: one step's sweep carries it through.
    private const float RoundBehindM = 8f;

    // The run at an aeroplane, longer than a launch takes to reach the host. The host shoots the torpedo down
    // this near, a step or two before it strikes and sooner than its word can arrive.
    private const float PlaneRunM = 30f;
    private const float LateDownM = 3.5f;

    // A torpedo's share of damage on an aeroplane near its burst, small enough to leave it flying.
    private const float SplashShare = 0.1f;

    // More than a torpedo has left to fly once it can be struck.
    private const int LastLegSteps = 45;

    private const float ParkX = -2000f;
    private const float ParkZ = -6000f;
    private const float ParkHeight = 1500f;
    private const float ParkSpacing = 600f;

    [Suite("net-torpedo-shot-down",
        "a host and two guests on the chapter's MP3 map with two AI aircraft, over a 60 ms loopback that loses a "
        + "quarter of the unreliable traffic and all of it as a torpedo is launched. For a guest's torpedo and for a "
        + "host-flown AI's alike: a turret's rounds striking a guest's copy cost it nothing, and it goes on to hurt the "
        + "gas bag by the same amount on every machine; the same rounds on the host's copy take it off every machine, "
        + "and the bag loses nothing. A guest's torpedo that bursts on the bag on its own screen before the host's word "
        + "that it fell arrives has that burst taken back. A guest's gun hits on a torpedo count once, a message later, and the "
        + "host's copies of those rounds count nothing. A strike on another player's or an AI's aeroplane is still the "
        + "shooter's machine's to decide, and costs nothing when the host had shot the torpedo down first. Once it has counted, the torpedo is not shot down. A guest's "
        + "word on an AI's launch is refused, unknown names do nothing, and a torpedo whose guest has left still lands")]
    internal static void TheHostDecides(TestContext ctx)
    {
        var spec = Spec(ctx);
        // The host shares the shooter's side, so the match goes on when the shooter leaves.
        var roster = NetCombatSuites.Roster(3, spec)
            .Select((seat, i) => seat with { TeamId = i == OtherSeat ? 2 : 1, PlaneNode = "player_pfighter" }).ToArray();
        var ambient = NetCombatSuites.Ambient.Save();
        var ends = new List<NetCombatSuites.Ends>();
        var mesh = LoopbackTransport.Mesh(3, new LoopbackConditions(Latency, Jitter, Loss), new Random(20));
        mesh[1].Disconnect(2);
        try
        {
            for (int i = 0; i < 3; i++)
            {
                ends.Add(NetCombatSuites.Ends.Open(ctx, spec, mesh[i], isHost: i == 0, HostSeed + (ulong)i, i == 0 ? roster : null));
            }

            ctx.Check(ends.All(e => e.Built), $"three sessions build in one process ({string.Join(", ", ends.Select(e => e.Built))})");
            if (!ends.All(e => e.Built))
            {
                return;
            }

            var peers = ends.Select(e => e.Session).ToArray();
            NetStartSuites.UntilStarted(peers);
            var torpedo = WeaponDefs.Load(ctx.Zrdr).All.FirstOrDefault(w => w.Torpedo && w.FlyoutHealth is > 0);
            ctx.Check(torpedo != null && peers.All(p => p.Wire.World!.Admitted == 2),
                $"the catalogue holds a torpedo with health and every machine flies both AI ({string.Join(",", peers.Select(p => p.Wire.World!.Admitted))})");
            if (torpedo == null || peers.Any(p => p.Wire.World!.Admitted != 2))
            {
                return;
            }

            var bench = new Bench(ctx, peers, mesh, torpedo);
            bench.Quiet();
            foreach (bool ai in new[] { false, true })
            {
                bench.Lands(ai);
                bench.ShotDown(ai);
            }

            bench.TakenBack();
            bench.GuestGuns();
            bench.CountedFirst();
            bench.Strikes();
            bench.Hostile();
            bench.ShooterGone();
        }
        finally
        {
            foreach (var end in Enumerable.Reverse(ends))
            {
                end.Close();
            }

            ambient.Restore();
        }
    }

    private static SessionSpec Spec(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr(ctx.Chapter, SessionSpec.ZvzMission);
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.ChapterGamez(ctx.Chapter), $"{ctx.Chapter} gamez");
        ctx.RequireData(missionZrdr, $"{ctx.Chapter}/{SessionSpec.ZvzMission} zrdr");
        return SessionSpec.Parse(new[]
        {
            "--vs", $"--chapter={ctx.Chapter}", $"--mission={SessionSpec.ZvzMission}", "--players=1", "--mute",
            "--no-pads", "--zvz", "--vs-kills=1000", AiField,
        });
    }

    private sealed class Bench
    {
        private readonly TestContext _ctx;
        private readonly GameSession[] _peers;
        private readonly IReadOnlyList<LoopbackTransport> _mesh;
        private readonly WeaponDef _torpedo;
        private readonly WeaponDef _slug;
        private readonly WeaponDef _light;
        private int _steps;

        internal Bench(TestContext ctx, GameSession[] peers, IReadOnlyList<LoopbackTransport> mesh, WeaponDef torpedo)
        {
            _ctx = ctx;
            _peers = peers;
            _mesh = mesh;
            _torpedo = torpedo;
            _slug = Guns(peers[0])[0].Weapon;
            // A plane's gun, which needs more than two hits.
            _light = WeaponDefs.Load(ctx.Zrdr).All.Where(w => w.IsGun && w.Caliber > 0 && w.HealthDamage is > 0 && w.HealthDamage * 2f < torpedo.FlyoutHealth)
                .MaxBy(w => w.Velocity)!;
        }

        private GameSession Host => _peers[0];

        // Every gun on both hulls asleep on every machine, and every aeroplane held far from them.
        internal void Quiet()
        {
            foreach (var peer in _peers)
            {
                Guns(peer).ForEach(gun => gun.SetActivated(false));
                peer.ZeppelinHulls!.SetCannonsEngaged("multiplayer1zep", false, "the suite");
                peer.ZeppelinHulls.SetCannonsEngaged("multiplayer2zep", false, "the suite");
            }

            for (int seat = 0; seat < 3; seat++)
            {
                Hold(_peers[seat].SeatRigs[seat].Controller!, seat);
            }

            for (int ai = 0; ai < 2; ai++)
            {
                Hold(Host.Wire.World!.AiAt(ai)!, 3 + ai);
            }

            Step(CrossSteps);
        }

        // A turret's rounds cost the torpedo nothing on a machine that does not decide.
        internal void Lands(bool ai)
        {
            string who = ai ? "an AI's" : "a guest's";
            float before = GasHealth(Host);
            var launched = LaunchAtBag(ai);
            Step(CrossSteps);
            var copies = _peers.Select(Torpedo).ToArray();
            _ctx.Check(copies.All(c => c != null), $"{who} torpedo reaches every machine though the link lost all it may at the launch ({Flags(copies.Select(c => c != null))})");
            FlyPastReveal();
            for (int guest = 1; guest < 3; guest++)
            {
                FireAt(_peers[guest], ZeppelinVersus.TurretShooter(0), _slug);
            }

            Step(2);
            _ctx.Check(copies.Skip(1).All(c => c is { Live: true } && c.Health == c.HealthMax),
                $"turret rounds enough to kill it, striking each guest's copy of {who} torpedo, spend nothing ({string.Join(" | ", copies.Skip(1).Select(c => $"{c?.Health:0.#}/{c?.HealthMax:0.#} live {c?.Live}"))})");
            UntilGone(launched);
            Step(CrossSteps);
            var after = _peers.Select(GasHealth).ToArray();
            _ctx.Check(after[0] < before && after.All(h => Mathf.Abs(h - after[0]) < 0.5f),
                $"and its hit on {EnemyHull}'s gas bags costs them the same on every machine ({before:0.#} -> {string.Join(" | ", after.Select(h => $"{h:0.#}"))})");
            Settle();
        }

        // The host's copies of them take the torpedo away from everybody.
        internal void ShotDown(bool ai)
        {
            string who = ai ? "an AI's" : "a guest's";
            var before = _peers.Select(GasHealth).ToArray();
            LaunchAtBag(ai);
            FlyPastReveal();
            var copies = _peers.Select(Torpedo).ToArray();
            FireAt(Host, ZeppelinVersus.TurretShooter(0), _slug);
            Step(2);
            _ctx.Check(copies.All(c => c != null) && !copies[0]!.Live && copies[1]!.Live && copies[2]!.Live,
                $"turret rounds on the host shoot {who} torpedo down there, the guests' copies flying on until they are told ({Flags(copies.Select(c => c?.Live == true))})");
            Step(CrossSteps);
            _ctx.Check(copies.All(c => c is { Live: false, Destroyed: true }),
                $"and a message later it is shot down on every machine ({string.Join(" | ", copies.Select(c => $"live {c?.Live} destroyed {c?.Destroyed}"))})");
            Step(LastLegSteps);
            _ctx.Check(_peers.Select(GasHealth).SequenceEqual(before),
                $"and it costs {EnemyHull}'s bags nothing anywhere ({string.Join(" | ", before.Select(h => $"{h:0.#}"))} -> {string.Join(" | ", _peers.Select(p => $"{GasHealth(p):0.#}"))})");
        }

        // The guest's copy reaches the bag while the word is on its way.
        internal void TakenBack()
        {
            var shooter = _peers[ShooterSeat];
            var pool = shooter.Projectiles!;
            var before = _peers.Select(GasHealth).ToArray();
            var launched = LaunchAtBag(ai: false);
            FlyPastReveal();
            var onHost = Torpedo(Host)!;
            var (sink, stop) = (pool.EffectSink, pool.EffectStop);
            var played = new List<string>();
            var stopped = new List<string>();
            pool.EffectSink = (name, at, orient, ring, ttl) =>
            {
                played.Add(name);
                sink?.Invoke(name, at, orient, ring, ttl);
            };
            pool.EffectStop = name =>
            {
                stopped.Add(name);
                stop?.Invoke(name);
            };
            try
            {
                UntilGone(launched);
                bool hostFlying = onHost.Live;
                string burst = played.LastOrDefault() ?? "none";
                onHost.Spend(float.PositiveInfinity, float.PositiveInfinity);
                played.Clear();
                Step(CrossSteps);
                _ctx.Check(hostFlying && !launched.Destroyed && burst != "none" && burst != _torpedo.DestroyAnimation && stopped.SequenceEqual(new[] { burst })
                           && played.Contains(_torpedo.DestroyAnimation!),
                    $"a guest's torpedo bursts on its own screen with {burst} while the host's copy still flies ({hostFlying}); the host shoots that down, and the guest stops the burst ({string.Join(",", stopped)}) for {_torpedo.DestroyAnimation} ({string.Join(",", played)})");
            }
            finally
            {
                (pool.EffectSink, pool.EffectStop) = (sink, stop);
            }

            _ctx.Check(_peers.Select(GasHealth).SequenceEqual(before),
                $"and the hit that did not count costs the bags nothing anywhere ({string.Join(" | ", before.Select(h => $"{h:0.#}"))} -> {string.Join(" | ", _peers.Select(p => $"{GasHealth(p):0.#}"))})");
            Settle();
        }

        // A guest's own guns on an AI's torpedo.
        internal void GuestGuns()
        {
            LaunchAtBag(ai: true);
            FlyPastReveal();
            var copies = _peers.Select(Torpedo).ToArray();
            int guest = _peers[ShooterSeat].SeatRigs[ShooterSeat].Controller!.PlayerIndex;
            FireAt(Host, guest, _light);
            Step(2);
            _ctx.Check(copies[0] is { Live: true } held && held.Health == held.HealthMax,
                $"the host's copies of a guest's gun rounds cost a torpedo nothing ({copies[0]?.Health:0.#}/{copies[0]?.HealthMax:0.#})");
            FireAt(_peers[ShooterSeat], guest, _light, 1);
            Step(HopSteps + 1);
            _ctx.Check(copies[0] is { Live: true } dented && dented.Health == dented.HealthMax - _light.HealthDamage,
                $"one round striking it on the guest's screen counts once, on the host ({copies[0]?.Health:0.#}/{copies[0]?.HealthMax:0.#} by {_light.HealthDamage:0.#})");
            FireAt(_peers[ShooterSeat], guest, _light);
            Step(1);
            bool standing = copies.All(c => c is { Live: true });
            Step(CrossSteps + 1);
            _ctx.Check(standing && copies.All(c => c is { Live: false, Destroyed: true }),
                $"and the rest take it off every machine, a message later ({standing}, {Flags(copies.Select(c => c?.Live == true))})");
            Settle();
        }

        // A claimed splash while the host's copy still flies, then a turret's rounds on that copy.
        internal void CountedFirst()
        {
            var link = _peers[ShooterSeat].Wire.Link!;
            foreach (bool ai in new[] { false, true })
            {
                var owner = ai ? Host.Wire.World!.AiAt(0)! : _peers[OtherSeat].SeatRigs[OtherSeat].Controller!;
                float before = NetZeppelinVersusSuites.Integrity(owner);
                byte shot = LaunchAtBag(ai: false).Round.Shot;
                FlyPastReveal();
                var copies = _peers.Select(Torpedo).ToArray();
                if (ai)
                {
                    link.Send(link.HostPeer, new AiHitMessage(0, ShooterSeat, Index(_torpedo), SplashShare, -1, Vector3.Zero, shot), NetChannels.Events);
                }
                else
                {
                    link.SendToSeat(OtherSeat, new HitMessage(OtherSeat, ShooterSeat, Index(_torpedo), SplashShare, -1, Vector3.Zero, Shot: shot), NetChannels.Events);
                }

                Step(HopSteps + 1);
                bool flying = copies[0] is { Live: true };
                FireAt(Host, ZeppelinVersus.TurretShooter(0), _slug);
                Step(CrossSteps);
                float cost = before - NetZeppelinVersusSuites.Integrity(owner);
                _ctx.Check(flying && cost > 0f && copies.All(c => c is { Destroyed: false }),
                    $"a guest's torpedo that has cost {(ai ? "an AI" : "another guest")} {cost:0.#} is not shot down afterwards on any machine, though turret rounds strike the host's copy ({flying}, {string.Join(" | ", copies.Select(c => $"destroyed {c?.Destroyed}"))})");
                Settle();
            }
        }

        // The shooter's machine still decides a strike on an aeroplane, whoever flies it, unless the host was first.
        internal void Strikes()
        {
            foreach (bool ai in new[] { false, true })
            {
                string whose = ai ? "an AI" : "another guest";
                float refused = StrikeAt(ai, lateDown: true, out bool struck);
                _ctx.Check(struck && refused == 0f, $"a guest's torpedo striking {whose} on its own screen ({struck}) costs that aeroplane nothing when the host had just shot the torpedo down ({refused:0.#})");
                float counted = StrikeAt(ai, lateDown: false, out struck);
                _ctx.Check(struck && counted > 0f, $"and one the host had not shot down costs it {counted:0.#} where it is flown");
            }
        }

        // What no honest guest sends, and names nobody knows.
        internal void Hostile()
        {
            var guest = _peers[ShooterSeat].Wire.Link!;
            int forged = Host.Wire.Link!.Forged;
            int rounds = Rounds(Host);
            var name = new RoundName(true, 0, 1);
            guest.Broadcast(new OrdnanceFireMessage(name, Index(_torpedo), Vector3.Zero, Vector3.Forward, Vector3.Zero), NetChannels.Events);
            guest.Broadcast(new OrdnanceFireMessage(new RoundName(false, ShooterSeat, 1), Index(_torpedo), Vector3.Zero, Vector3.Forward, new Vector3(1e20f, 0f, 0f)), NetChannels.Events);
            guest.Broadcast(new OrdnanceFireMessage(new RoundName(false, ShooterSeat, 1), byte.MaxValue, Vector3.Zero, Vector3.Forward, Vector3.Zero), NetChannels.Events);
            guest.Broadcast(new RoundHitMessage(name, HostSeat, Index(_slug)), NetChannels.Events);
            guest.Broadcast(new RoundHitMessage(name, ShooterSeat, byte.MaxValue), NetChannels.Events);
            guest.Broadcast(new RoundHitMessage(name with { Shooter = 999 }, ShooterSeat, Index(_slug)), NetChannels.Events);
            guest.Broadcast(new RoundDownMessage(name), NetChannels.Events);
            Host.Wire.Link!.Broadcast(new RoundDownMessage(new RoundName(false, 200, 200)), NetChannels.Events);
            Host.Wire.Link!.Broadcast(new RoundDownMessage(default), NetChannels.Events);
            Step(CrossSteps);
            _ctx.Check(Host.Wire.Link!.Forged == forged + 2 && Rounds(Host) == rounds,
                $"a guest that launches for an AI or claims for another seat is refused as forged ({Host.Wire.Link!.Forged - forged}), and no bad launch, claim or down word puts a round up ({rounds} -> {Rounds(Host)})");
        }

        // The guest's link goes with its torpedo in the air. The host's copy is the one that counts.
        internal void ShooterGone()
        {
            float before = GasHealth(Host);
            LaunchAtBag(ai: false);
            Step(CrossSteps);
            var copies = new[] { Torpedo(Host), Torpedo(_peers[OtherSeat]) };
            _mesh[0].Disconnect(ShooterSeat);
            UntilGone(copies[0]);
            Step(CrossSteps);
            _ctx.Check(copies.All(c => c is { Live: false }) && GasHealth(Host) < before && Mathf.Abs(GasHealth(Host) - GasHealth(_peers[OtherSeat])) < 0.5f,
                $"a torpedo whose guest left still lands, and costs the bags the same on the host and the guest that stays ({before:0.#} -> {GasHealth(Host):0.#} | {GasHealth(_peers[OtherSeat]):0.#})");
        }

        private static List<TurretController> Guns(GameSession peer)
        {
            var parts = new List<HullPart>();
            peer.ZeppelinHulls!.CollectHullParts(0, parts);
            peer.ZeppelinHulls.CollectHullParts(1, parts);
            return parts.Select(p => p.Source).OfType<TurretController>().ToList();
        }

        private static List<(DestructibleRegistry.Instance Pool, Vector3 At)> Bags(GameSession peer)
        {
            var parts = new List<HullPart>();
            peer.ZeppelinHulls!.CollectHullParts(0, parts);
            return parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => ((DestructibleRegistry.Instance)p.Source, p.Position)).ToList();
        }

        private static Vector3 BagAt(GameSession peer, string name) => Bags(peer).First(b => BuiltNode.NameOf(b.Pool.Anchor) == name).At;

        // Every bag of the hull together: a torpedo that bursts between two hurts both.
        private static float GasHealth(GameSession peer) => Bags(peer).Sum(b => b.Pool.Health);

        private static ProjectilePool.Flyout? Torpedo(GameSession peer)
        {
            var flying = new List<ProjectilePool.Flyout>();
            peer.Projectiles!.CollectFlyouts(flying);
            return flying.LastOrDefault();
        }

        private static int Rounds(GameSession peer)
        {
            var live = new List<int>();
            peer.Projectiles!.CollectLiveShooters(live);
            return live.Count;
        }

        private static string Flags(IEnumerable<bool> each) => string.Join(",", each);

        private static void Hold(FlightController pilot, int place)
        {
            var at = new Vector3(ParkX - (ParkSpacing * place), ParkHeight, ParkZ);
            pilot.Held = true;
            pilot.PlaceHeld(at, at + (Vector3.Right * 100f));
        }

        private byte Index(WeaponDef weapon) => (byte)WeaponDefs.Load(_ctx.Zrdr).All.ToList().FindIndex(w => w.Id == weapon.Id);

        private void Step(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                if (_steps++ % SyncEvery == 0)
                {
                    _ctx.SyncPhysics();
                }

                foreach (var peer in _peers)
                {
                    peer._PhysicsProcess(GameClock.FixedDt);
                }
            }
        }

        // The pylon launch's own two calls, with every unreliable payload of that moment lost.
        private ProjectilePool.Flyout Launch(int machine, FlightController rig, Vector3 from, Vector3 at, float launcherSpeed)
        {
            foreach (var peer in _peers.Select((_, i) => i).Where(i => i != machine && (i == 0 || machine == 0)))
            {
                _mesh[machine].SetConditions(peer, new LoopbackConditions(Latency, Jitter, 1.0));
            }

            var pool = _peers[machine].Projectiles!;
            var line = (at - from).Normalized();
            pool.Spawn(_torpedo, new Transform3D(Basis.LookingAt(line, Vector3.Up), from), line * launcherSpeed, rig.PlayerIndex, null, line, rig.Team);
            rig.ReportWeaponFired(_torpedo, from, line);
            var launched = Torpedo(_peers[machine])!;
            Step(1);
            foreach (var peer in _peers.Select((_, i) => i).Where(i => i != machine && (i == 0 || machine == 0)))
            {
                _mesh[machine].SetConditions(peer, new LoopbackConditions(Latency, Jitter, Loss));
            }

            return launched;
        }

        // From a bag's flank on the shooter's own screen, led by the hull's way over the run.
        private ProjectilePool.Flyout LaunchAtBag(bool ai)
        {
            int machine = ai ? HostSeat : ShooterSeat;
            var rig = ai ? Host.Wire.World!.AiAt(0)! : _peers[ShooterSeat].SeatRigs[ShooterSeat].Controller!;
            const int measured = 10;
            // The soundest bag: one that bursts leaves a hole that a later machine's copy flies through.
            string aimed = BuiltNode.NameOf(Bags(Host).MaxBy(b => b.Pool.Health).Pool.Anchor);
            var was = BagAt(_peers[machine], aimed);
            Step(measured);
            var bag = BagAt(_peers[machine], aimed);
            var way = (bag - was) / (measured * GameClock.FixedDt);
            // The launcher's velocity dies away evenly over LOCK_ON seconds.
            float run = ((_torpedo.Velocity ?? 0f) * RunSeconds)
                        + (LauncherSpeed * (RunSeconds - (RunSeconds * RunSeconds / (2f * (_torpedo.LockOn ?? 1f)))));
            var at = bag + (way * RunSeconds);
            var flank = way.Cross(Vector3.Up).Normalized();
            return Launch(machine, rig, at + (flank * run), at, LauncherSpeed);
        }

        // Until every machine's copy is past the run on which nothing can strike it.
        private void FlyPastReveal()
        {
            var gates = new List<(float Travelled, bool Unhittable)>();
            for (int step = 0; step < FlightSteps; step++)
            {
                gates.Clear();
                foreach (var peer in _peers)
                {
                    peer.Projectiles!.CollectFlyoutIntersect(gates);
                }

                if (gates.Count >= _peers.Length && gates.All(g => !g.Unhittable))
                {
                    return;
                }

                Step(1);
            }

            _ctx.Check(false, $"every machine's copy flies past its RANGE_MINIMUM ({gates.Count} copies)");
        }

        private void UntilGone(ProjectilePool.Flyout? torpedo)
        {
            for (int step = 0; step < FlightSteps && torpedo is { Live: true }; step++)
            {
                Step(1);
            }
        }

        private void Settle()
        {
            foreach (var peer in _peers)
            {
                UntilGone(Torpedo(peer));
            }

            Step(CrossSteps);
        }

        // Rounds of one machine alone, up the torpedo's own line from behind it.
        private void FireAt(GameSession peer, int shooter, WeaponDef weapon, int? count = null)
        {
            int rounds = count ?? Mathf.CeilToInt((_torpedo.FlyoutHealth ?? 0f) / (weapon.HealthDamage ?? 1f));
            var target = Torpedo(peer)!;
            var line = target.Velocity.Normalized();
            var muzzle = new Transform3D(Basis.LookingAt(line, Vector3.Up), target.Position - (line * RoundBehindM));
            for (int i = 0; i < rounds; i++)
            {
                peer.Projectiles!.Spawn(weapon, muzzle, Vector3.Zero, shooter, null, line, AimAssist.NeutralTeam);
            }
        }

        // A guest's torpedo down a short run onto a held aeroplane, and what that cost where it is flown. Struck is
        // false where the word that it was shot down came first.
        private float StrikeAt(bool ai, bool lateDown, out bool struck)
        {
            var owner = ai ? Host.Wire.World!.AiAt(0)! : _peers[OtherSeat].SeatRigs[OtherSeat].Controller!;
            var copy = ai ? _peers[ShooterSeat].Wire.World!.AiAt(0)! : _peers[ShooterSeat].SeatRigs[OtherSeat].Controller!;
            float before = NetZeppelinVersusSuites.Integrity(owner);
            var at = copy.WorldPosition;
            var launched = Launch(ShooterSeat, _peers[ShooterSeat].SeatRigs[ShooterSeat].Controller!, at + (Vector3.Back * PlaneRunM), at, 0f);
            for (int step = 0; step < FlightSteps && launched.Live; step++)
            {
                if (lateDown && launched.Position.DistanceTo(at) < LateDownM && Torpedo(Host) is { } onHost)
                {
                    onHost.Spend(float.PositiveInfinity, float.PositiveInfinity);
                }

                Step(1);
            }

            struck = !launched.Destroyed;
            Step(2 * CrossSteps);
            return before - NetZeppelinVersusSuites.Integrity(owner);
        }
    }
}
