using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Net;
using CSVM.Session.Career;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;
using Ends = CSVM.Testing.NetCombatSuites.Ends;

namespace CSVM.Testing;

/// <summary>A career sortie flown together, a host and one guest in one process over a lossy loopback. Each end runs the
/// door the menus hold and the session the launcher builds from it. The host's field, the seat replacement and the
/// sortie it tells are the launcher's own helpers. A claim here is about the path a player's launch takes. Nothing
/// here opens a career store, on either end.</summary>
internal static class NetCoopCareerSuites
{
    // The pinned C3 patrol near the mooring (CareerSuites' patrol seed): a fresh gang's captain and one wingman.
    private const ulong PatrolSeed = 14136;

    // The pinned C3 strike that keeps its three targets and two of its four flak (CareerSuites' strike seed).
    private const ulong StrikeSeed = 70;
    private const string Hawaii = "C3";
    private const ulong HostSeed = 0xC0DE0C25UL;

    // Steps each end is given for a reliable word to land, on a link with 30 ms of latency.
    private const int SettleSteps = 30;

    // The longest a guest's door is stepped for its host's opener to arrive.
    private const int OpenerSteps = 600;

    // A burst of the guest's guns, a second long, for the rounds its report spends.
    private const int BurstSteps = 60;

    // Two report periods, the link's delay well inside.
    private const int ReportSteps = 90;

    // The armour the guest's plane loses on its nose, spent on its own machine as a hit there spends it.
    private const float NoseArmourLost = 10f;

    // The spare aboard: a stock airframe no starter flies, so the relaunch's swap shows.
    private const int SpareAirframe = 0;

    // The trapeze's whole hang and drop with room to spare, in fixed steps.
    private const int DropSteps = 60 * 20;

    [Suite("net-coop-career",
        "the --career-seed=14136 C3 patrol flown as a co-op career by a host and one guest over a lossy loopback: the "
        + "guest's door hears the host's sortie and builds the same mission, AI spawn order and zeppelin from it with no "
        + "career of its own; the guest flies the AI wingman's seat in that plane with its carried wear, and neither end "
        + "spawns that wingman; its damage and spent rounds reach the host as report words, its crash rolls no injury and "
        + "offers the zeppelin's spare, its pick is an ask the host grants, and both ends fly its seat in the spare; its "
        + "kill claim downs an enemy the host credits to the spare, a second crash offers no second relaunch, the captain "
        + "then finds the spare gone, and the host's ending reaches the guest, whose two rows in the host's result carry "
        + "the damage, the rounds and the kill with no pilot")]
    internal static void ACoopCareerPatrol(TestContext ctx) =>
        FlyPair(ctx, PatrolSeed, 2412, spare: true, (seated, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            SameSortie(ctx, host, guest, hostEnd, guestEnd);
            GuestSeat(ctx, seated, host, guest, hostEnd, guestEnd);
            GuestFights(ctx, seated, host, guest, hostEnd, guestEnd, ends, doors);
        });

    [Suite("net-coop-career-strike",
        "the --career-seed=70 C3 strike built as a co-op career by a host and one guest over a lossy loopback: the guest "
        + "generates the host's mission, AI spawn order and hulls from the host's sortie alone, and places every ground "
        + "target and its flak at the host's spot, each with its own damage pool")]
    internal static void BCoopCareerStrikePlacement(TestContext ctx) =>
        FlyPair(ctx, StrikeSeed, 2413, spare: false, (_, host, guest, hostEnd, guestEnd, _, _) =>
        {
            SameSortie(ctx, host, guest, hostEnd, guestEnd);
            string Placed(CareerDirector career) =>
                string.Join(", ", career.Site.Targets.Select(t => FormattableString.Invariant($"{t.Prefab} at {t.Copy.GlobalPosition:F1}")));
            ctx.Check(host.Site.Targets.Count > 0 && Placed(host) == Placed(guest) && guest.Site.Targets.All(t => t.Pool != null),
                $"the guest places every target where the host does ({host.Site.Targets.Count} target(s): host [{Placed(host)}] | guest [{Placed(guest)}])");
        });

    // A host and one guest on a co-op career sortie of the pinned seed. Both sessions are built and handed to a leg
    // after the host's launch film. A spare plane rides past the flown seats when asked.
    private static void FlyPair(TestContext ctx, ulong seed, int meshSeed, bool spare,
        Action<CareerSortieSpec, CareerDirector, CareerDirector, Ends, Ends, Ends[], NetPlayFeature[]> leg)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        var stock = StockLoadouts.Load();
        var mesh = LoopbackTransport.Mesh(2, new LoopbackConditions(0.03, 0.01, 0.25), new Random(meshSeed));
        var host = Door(mesh[0]);
        var guest = Door(mesh[1]);
        guest.Identity.PlayerName = "Lucy";
        var ambient = NetCombatSuites.Ambient.Save();
        Ends? hostEnd = null;
        Ends? guestEnd = null;
        try
        {
            host.OpenCoopHost(NetPlayFeature.CoopHumans - 1);
            host.Offer(SessionAdvertMessage.NoMission, "Host", 1);
            guest.OpenJoin();
            Pump(SettleSteps, host, guest);
            host.ShowCoop(NetCoopScreen.FlightCheck, SessionAdvertMessage.NoMission, 0, 1 << CoopGuestPick.StarterAirframe);
            Pump(SettleSteps, host, guest);
            guest.Pick.Set(CoopGuestPick.StarterAirframe, true);
            Pump(SettleSteps, host, guest);
            if (!guest.IsCoopGuest || !host.CoopAllReady)
            {
                ctx.Check(false, $"the guest joins the host's co-op door and is Ready ({guest.Stage}, ready {host.CoopAllReady})");
                return;
            }

            // The host's launch, the launcher's way: the co-op field, the guest in the wingman's seat, the sortie told.
            var launch = host.BuildLaunch()!;
            var fresh = CareerSorties.ResolveSpec(CareerSorties.SeatFreshGang(
                SessionSpec.Parse(new[] { $"--career-seed={seed}", "--mute", "--no-pads" }), () => stock));
            var gang = fresh.World.CareerSortie!.Value;
            var spareBuild = CareerState.Starter(SpareAirframe, gang.Seats!.Count, stock.ForModel(StockAirframes.Node(SpareAirframe)));
            spareBuild.Name = "Spare Plane";
            var sortie = !spare ? gang : gang with
            {
                Seats = gang.Seats.Append(CareerSorties.SeatOf(new PlaneInstance(spareBuild), gang.Seats.Count, null) with { Pilot = gang.Seats[0].Pilot }).ToList(),
            };
            var captain = sortie.Seats![0];
            var (field, _) = SeatFields.CoopLaunchField(host, launch.Transport, new[] { StockAirframes.Node(captain.Build.Airframe) },
                new[] { captain.Fit }, stock);
            var (roster, seated) = SeatFields.CareerGuestField(field, sortie, null);
            var hostSpec = fresh.WithCareerSortie(seated);
            host.TellCoopCareer(CareerCoop.Write(CareerCoop.Of(hostSpec)!));
            hostEnd = Ends.Open(ctx, hostSpec, launch.Transport, isHost: true, HostSeed, roster, null,
                seat => SeatFields.CareerSeatFor(seated, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(seated, seat)?.Build);

            for (int i = 0; i < OpenerSteps && !guest.CoopLaunchDue; i++)
            {
                hostEnd.Session._PhysicsProcess(GameClock.FixedDt);
                host.Step(GameClock.FixedDt);
                guest.Step(GameClock.FixedDt);
            }

            var exit = guest.CareerGuestExit();
            var guestSpec = exit == null ? null : CareerCoop.GuestSpec(SessionSpec.Parse(new[] { "--mute", "--no-pads" }), exit.Word, exit.Seat);
            ctx.Check(exit is { Seat: 1 } && guestSpec != null && sortie.Seats[1].Pilot != null && seated.Seats![1] is { Guest: 1, Pilot: null },
                $"the guest's door hears the host's opener and sortie, which seats it in the wingman's seat with the wingman at home (seat {exit?.Seat})");
            if (exit == null || guestSpec == null)
            {
                return;
            }

            var word = exit.Word.Sortie;
            guestEnd = Ends.Open(ctx, guestSpec, exit.Net.Transport, isHost: false, HostSeed + 1, null, null,
                seat => SeatFields.CareerSeatFor(word, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(word, seat)?.Build);
            if (!hostEnd.Built || !guestEnd.Built || hostEnd.Session.Career is not { } hostCareer || guestEnd.Session.Career is not { } guestCareer)
            {
                ctx.Check(false, $"both career sessions build (host {hostEnd.Built}, guest {guestEnd!.Built})");
                return;
            }

            var ends = new[] { hostEnd, guestEnd };
            var doors = new[] { host, guest };
            if (hostEnd.Session.Cutscene?.Skip() == true)
            {
                hostEnd.Session._Process(GameClock.FixedDt);
            }

            Fly(SettleSteps, ends, doors);
            leg(seated, hostCareer, guestCareer, hostEnd, guestEnd, ends, doors);
        }
        finally
        {
            guestEnd?.Close();
            hostEnd?.Close();
            ambient.Restore();
            guest.Discard();
            host.Discard();
        }
    }

    // The measurement: the guest builds the host's mission, spawns the same AI in the same order and stands the same hulls.
    private static void SameSortie(TestContext ctx, CareerDirector host, CareerDirector guest, Ends hostEnd, Ends guestEnd)
    {
        string mine = Fingerprint(host.Mission);
        string theirs = Fingerprint(guest.Mission);
        ctx.Check(mine == theirs && host.Mission.Enemies.Count > 0,
            $"the guest generates the host's mission from the sortie alone ({host.Mission.Enemies.Count} enemies; host {mine} | guest {theirs})");
        var hostWorld = hostEnd.Session.Wire.World;
        var guestWorld = guestEnd.Session.Wire.World;
        var hostAi = Enumerable.Range(0, hostWorld?.Admitted ?? 0).Select(i => hostWorld!.AiAt(i)?.Stats?.NodeName).ToList();
        var guestAi = Enumerable.Range(0, guestWorld?.Admitted ?? 0).Select(i => guestWorld!.AiAt(i)?.Stats?.NodeName).ToList();
        ctx.Check(hostAi.Count > 0 && hostAi.SequenceEqual(guestAi) && guest.Replicated && !host.Replicated,
            $"both ends admit the same AI at the same ordinals, the guest's following ({hostAi.Count} host, {guestAi.Count} guest: {string.Join(",", hostAi)})");
        ctx.Check(host.Hulls.Select(h => h.Def.Node).SequenceEqual(guest.Hulls.Select(h => h.Def.Node)) && host.Mission.Zeppelin != null,
            $"both ends stand the same hulls, the gang's at the mooring ({string.Join(",", host.Hulls.Select(h => h.Def.Node))})");
    }

    // The guest flies the AI wingman's seat in that plane, carried wear on, and no end spawns the wingman it replaced.
    private static void GuestSeat(TestContext ctx, CareerSortieSpec seated, CareerDirector host, CareerDirector guest, Ends hostEnd, Ends guestEnd)
    {
        var seat = seated.Seats![1];
        var own = guestEnd.Session.Rigs[0].Controller;
        var copy = hostEnd.Session.SeatRigs.ElementAtOrDefault(1)?.Controller;
        string node = StockAirframes.Node(seat.Build.Airframe);
        ctx.Check(host.Mission.WingmanSeats == 1 && host.GangFlight.Wingmen.Count == 0 && guest.GangFlight.Wingmen.Count == 0,
            $"the mission flies one wingman's seat and neither end spawns its AI ({host.GangFlight.Wingmen.Count} host, {guest.GangFlight.Wingmen.Count} guest)");
        ctx.Check(own != null && copy != null && own.Stats?.NodeName == node && copy.Stats?.NodeName == node && copy.RemoteOwned,
            $"the guest flies the wingman's {node} and the host chases a copy of it ({own?.Stats?.NodeName}, {copy?.Stats?.NodeName})");
        ctx.Check(host.GangFlight.Gang.Count == 2 && ReferenceEquals(host.GangFlight.Gang[1].Aircraft, copy) && host.GangFlight.Gang[1].Seat.Plane == seat.Plane
                  && guest.GangFlight.Gang.Count == 1 && ReferenceEquals(guest.GangFlight.Gang[0].Aircraft, own),
            $"the host's gang holds the captain and the guest's copy of plane {seat.Plane}, the guest's its own plane alone");
        var worn = own?.Damage is { } ledger
            ? new[] { "nose", "tail", "leftwing", "rightwing" }.Select(z => (int)MathF.Round(ledger.Parts[z].Def.MaxArmor - ledger.Parts[z].Armor)).ToArray()
            : Array.Empty<int>();
        ctx.Check(worn.Length == 4 && worn.SequenceEqual(seat.ZoneDamage) && worn.Sum() > 0,
            $"the guest's plane carries the wingman plane's wear ([{string.Join(",", worn)}] of [{string.Join(",", seat.ZoneDamage)}])");
    }

    // The guest's kill, damage, spent rounds and crash, then the host's ending, folded into the host's result.
    private static void GuestFights(TestContext ctx, CareerSortieSpec seated, CareerDirector host, CareerDirector guest, Ends hostEnd, Ends guestEnd,
        Ends[] ends, NetPlayFeature[] doors)
    {
        var own = guestEnd.Session.Rigs[0].Controller!;
        var copy = hostEnd.Session.SeatRigs[1].Controller!;
        var captain = hostEnd.Session.Rigs[0].Controller!;
        var targets = host.Opposition.Enemies;
        int target = targets.ToList().FindIndex(e => e.Aircraft.InPlay);
        if (target < 0 || guest.Opposition.Enemies.Count != targets.Count)
        {
            ctx.Check(false, $"an enemy flies on the host with its copy on the guest ({targets.Count} host, {guest.Opposition.Enemies.Count} guest)");
            return;
        }

        // Only the target flies: the rest stand out of play and the humans hold, so no stray round decides the sortie.
        captain.Held = true;
        own.Held = true;
        for (int i = 0; i < targets.Count; i++)
        {
            targets[i].Aircraft.Inert = i != target;
        }

        var enemy = targets[target].Aircraft;
        own.Damage?.Apply("nose", 0f, NoseArmourLost);
        own.Weapons.AutoFire = true;
        Fly(BurstSteps, ends, doors);
        own.Weapons.AutoFire = false;

        // The first plane's crash: its words go at once, nothing ends, and the zeppelin's spare is offered.
        own.Held = false;
        own.DebugForceCrash();
        Fly(ReportSteps, ends, doors);
        var told = guest.GangFlight.ReportWords();
        ctx.Check(copy.Crashed && guest.Relaunch.Offered != null && guest.Ending == null && host.Ending == null,
            $"the guest's crash plays its wreck on the host and ends nothing, the spare offered on the guest (copy crashed {copy.Crashed}, offered {guest.Relaunch.Offered != null})");

        // The relaunch: the guest's pick is an ask, the host's grant rebuilds the seat on both ends.
        Press(own, ends, doors);
        Press(own, ends, doors);
        Fly(ReportSteps, ends, doors);
        var spare = seated.Seats![^1];
        string node = StockAirframes.Node(spare.Build.Airframe);
        var relaunched = guestEnd.Session.Rigs[0].Controller;
        var rebuilt = hostEnd.Session.SeatRigs[1].Controller;

        // The relaunched plane rides the zeppelin's trapeze out of flight until the drop.
        int hung = 0;
        for (; hung < DropSteps && relaunched is { Held: true }; hung++)
        {
            FlyOnce(ends, doors);
        }
        ctx.Check(guest.Relaunch.Used && !host.Relaunch.IsFree(0) && relaunched?.Stats?.NodeName == node && rebuilt?.Stats?.NodeName == node
                  && rebuilt.RemoteOwned && host.GangFlight.Gang.Count == 3 && ReferenceEquals(host.GangFlight.Gang[2].Aircraft, rebuilt)
                  && relaunched is { Held: false, InPlay: true },
            $"the host grants the spare and both ends fly the guest's seat in its {node}, dropped off the trapeze after {hung} step(s) ({relaunched?.Stats?.NodeName}, {rebuilt?.Stats?.NodeName}, {host.GangFlight.Gang.Count} gang planes)");
        if (relaunched == null || rebuilt == null)
        {
            return;
        }

        // The kill in the spare, the routed path a guest's rounds take: the guest decides the hit, the host spends it.
        var key = new UI.Overlays.DebugKillTarget(() => relaunched, () => guestEnd.Session.Wire.World?.World);
        try
        {
            key.KillSource(guest.Opposition.Enemies[target].Aircraft, "career enemy", relaunched.PlayerIndex);
            Fly(ReportSteps, ends, doors);
        }
        finally
        {
            key.Free();
        }

        var flying = Report(host, 2);
        ctx.Check(enemy.Crashed && guest.Opposition.Enemies[target].Aircraft.Crashed && flying is { Kills: 1 },
            $"the guest's claim downs the enemy on the host, credited to the guest's spare, and on the guest off the host's word ({flying?.Kills} kill(s))");

        // The spare's crash: the one relaunch is spent. Then the captain finds the spare gone and the sortie ends.
        relaunched.DebugForceCrash();
        Fly(ReportSteps, ends, doors);
        ctx.Check(rebuilt.Crashed && guest.Relaunch.Offered == null && host.Ending == null,
            $"the spare's crash offers no second relaunch and ends nothing (copy crashed {rebuilt.Crashed})");
        captain.Held = false;
        captain.DebugForceCrash();
        Fly(SettleSteps, ends, doors);
        var result = host.Ending?.Result;
        var first = result?.Planes.FirstOrDefault(p => p.Plane == seated.Seats[1].Plane);
        var second = result?.Planes.FirstOrDefault(p => p.Plane == spare.Plane);
        int[] zones = Enumerable.Range(0, 4).Select(z => (int)told.GetValueOrDefault(z)).ToArray();
        int rounds = Enumerable.Range(0, 4).Sum(i => (int)told.GetValueOrDefault(GangFlight.GunKey + i));
        ctx.Check(host.Ending is { CaptainDown: true } && guest.Ending is { CaptainDown: true } && host.Relaunch.Offered == null,
            $"the captain's down, its spare flown by the guest, ends the host's sortie, and the ending reaches the guest ({host.Ending}, {guest.Ending})");
        ctx.Check(first is { Pilot: null, Injury: null, Crashed: true, Kills: 0 } && first.ZoneDamage.SequenceEqual(zones) && zones.Sum() > 0,
            $"the host's result carries the guest's first plane with no pilot and no injury, crashed, with the guest's damage ([{string.Join(",", first?.ZoneDamage ?? Array.Empty<int>())}] of [{string.Join(",", zones)}])");
        ctx.Check(first != null && rounds > 0 && first.RoundsFired.Values.Sum() == rounds,
            $"and its spent rounds, {first?.RoundsFired.Values.Sum()} of the {rounds} the guest's own machine counted");
        ctx.Check(second is { Pilot: null, Injury: null, Crashed: true, Kills: 1 } && result!.Planes.Count == 3
                  && result.Planes[0] is { Plane: 0, Crashed: true } && result.Planes[0].Pilot == seated.Seats[0].Pilot?.Id,
            $"and the guest's spare with its kill and no injury, beside the captain's own row ({result?.Planes.Count} row(s))");
        ctx.Note($"guest fold: zones [{string.Join(",", zones)}], rounds {rounds}, spare kills {second?.Kills}");
    }

    // One fresh press of the respawn control on a crashed guest's own seat, read by its edges.
    private static void Press(FlightController seat, Ends[] ends, NetPlayFeature[] doors)
    {
        seat.HoldActionForTest(Bindings.InputAction.Respawn, false);
        FlyOnce(ends, doors);
        seat.HoldActionForTest(Bindings.InputAction.Respawn, true);
        FlyOnce(ends, doors);
        seat.HoldActionForTest(Bindings.InputAction.Respawn, false);
    }

    // A gang plane's report as it stands, by its place in the gang.
    private static PlaneReport? Report(CareerDirector career, int place) =>
        career.GangFlight.Reports(captainDown: false).ElementAtOrDefault(place);

    private static string Fingerprint(MissionSpec m) =>
        FormattableString.Invariant($"{m.Job} start {m.PlayerStart:F1} heading {m.PlayerHeadingDeg:F1} seats {m.WingmanSeats} zeppelin {m.Zeppelin?.Node} ")
        + string.Join(";", m.Enemies.Select(e => FormattableString.Invariant($"{e.Airframe}/{e.Wave}/{e.Position:F1}")))
        + " | " + string.Join(";", m.ThirdParties.Select(e => FormattableString.Invariant($"{e.Airframe}/{e.Team}")))
        + " | " + string.Join(";", m.Targets.Select(t => FormattableString.Invariant($"{t.Prefab}@{t.X:F1},{t.Z:F1}")))
        + " | " + string.Join(";", CareerBriefing.Lines(m));

    private static NetPlayFeature Door(LoopbackTransport wire) => new((_, _, _) => wire, (_, _) => wire);

    // Each door steps its own wire while no flight carries it.
    private static void Pump(int steps, params NetPlayFeature[] doors)
    {
        for (int i = 0; i < steps; i++)
        {
            foreach (var door in doors)
            {
                door.Step(GameClock.FixedDt);
            }
        }
    }

    private static void Fly(int steps, Ends[] ends, NetPlayFeature[] doors)
    {
        for (int i = 0; i < steps; i++)
        {
            FlyOnce(ends, doors);
        }
    }

    // A flight's step on every end, the way the launcher runs one: the session's fixed step, then the door.
    private static void FlyOnce(Ends[] ends, NetPlayFeature[] doors)
    {
        for (int e = 0; e < ends.Length; e++)
        {
            ends[e].Session._PhysicsProcess(GameClock.FixedDt);
            doors[e].Step(GameClock.FixedDt);
        }
    }
}
