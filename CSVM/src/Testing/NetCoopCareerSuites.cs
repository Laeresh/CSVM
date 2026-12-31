using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Net;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;
using Ends = CSVM.Testing.NetCombatSuites.Ends;

namespace CSVM.Testing;

/// <summary>A career sortie flown together, a host and one guest in one process over a lossy loopback. Each end runs the
/// door the menus hold and the session the launcher builds from it. The host's field, the seat replacement and the
/// sortie it tells are the launcher's own helpers. A claim here is about the path a player's launch takes. Only the guest
/// requests suite opens a career store, a scratch one on each end.</summary>
internal static class NetCoopCareerSuites
{
    // The pinned C3 patrol near the mooring (CareerSuites' patrol seed): a fresh gang's captain and one wingman.
    private const ulong PatrolSeed = 14136;

    // The pinned C3 strike that keeps its three targets and two of its four flak (CareerSuites' strike seed).
    private const ulong StrikeSeed = 70;
    // A strike whose first wave flies apart: on some seeds two of its planes meet on the ring, which the touching check would report.
    private const ulong PieceSeed = 3;

    // The pinned C3 duel (CareerSuites' duel seed).
    private const ulong DuelSeed = 129;

    // The pinned C3 patrol against the British (CareerSuites' rival nation seed).
    private const ulong RivalNationSeed = 360;
    private const string Hawaii = "C3";
    private const ulong HostSeed = 0xC0DE0C25UL;

    // Steps each end is given for a reliable word to land, on a link with 30 ms of latency.
    private const int SettleSteps = 30;

    // The longest a guest's door is stepped for its host's opener to arrive.
    private const int OpenerSteps = 600;

    // The guest's callsign in the requests suite, which the host's leave is kept under.
    private const string GuestName = "Sheila";

    // A burst of the guest's guns, a second long, for the rounds its report spends.
    private const int BurstSteps = 60;

    // Two report periods, the link's delay well inside.
    private const int ReportSteps = 90;

    // The armour the guest's plane loses on its nose, spent on its own machine as a hit there spends it.
    private const float NoseArmourLost = 10f;

    // The spare aboard: a stock airframe no starter flies, so the relaunch's swap shows.
    private const int SpareAirframe = 0;

    // The stock decal a host with no leave to give pictures puts on its hull.
    private const int StockLogo = 12;

    // The trapeze's whole hang and drop with room to spare, in fixed steps.
    private const int DropSteps = 60 * 20;

    // A Legends guest's spare: a Bloodhawk, which no gang seat flies, so the guest's airframe shows.
    private const int SpareBloodhawk = 3;

    // The longest a story mission's ending takes past its win, the leaving hold included: 60 s of fixed steps.
    private const int EndSteps = 60 * 60;

    // Rounds of SettleSteps a job is driven for before its goal must be met: 30 s, a raid's docking film inside.
    private const int GoalRounds = 60;

    // The start's first seconds, in which no plane may touch another (G62).
    private const int SpawnSteps = 120;

    // How far a plane may stand off its slot at the release: two steps of flight at the start's speed.
    private const float SlotSlackM = 5f;

    // G64: the hookup film to the fade's end and the crane's docking with room to spare, in fixed steps.
    private const int HookupSteps = 60 * 60;
    private const int DockingSteps = 60 * 25;

    // How far a plane in flight moves at the least over ReportSteps, and the slowest the guest's own plane flies on at.
    private const float MovedM = 10f;
    private const float FlyingSpeed = 20f;

    // C3's client defence whose client is Chicago, and the assault whose target is Kyritz (HullChoice).
    private const ulong ClientDefenceSeed = 2963;
    private const ulong ClassAssaultSeed = 32;

    // C3's client defence near the mooring whose client is Imperial, a class with turrets.
    private const ulong ArmedClientSeed = 1086;

    // The longest a plane is held over a hull's top turret, past a turret's longest bored window, and how far over it.
    private const int TurretSteps = 60 * 15;
    private const float OverTurretM = 150f;

    // How far a guest's hull part may stand off its host's at the end of one motion: the pose's rounding, not a lag.
    private const float PartSlackM = 0.05f;

    // How far off its bay a waiting wingman may stand: it rides with the hull.
    private const float InBayM = 1f;

    // How far the drop test puts a guest's waiting copy off its bay, far past what InBayM allows.
    private const float PutOffM = 40f;

    // The longest the second wingman waits in the bay, for the captain to hang, leave and fly clear: 20 s of fixed steps.
    private const int BaySteps = 60 * 20;

    // How far a guest's copy of a wingman may stand off the host's plane, a few samples behind it at its speed.
    private const float CopySlackM = 40f;

    // How far a near sortie's guest may stand off its slot by the captain a few steps on: the captain falls as it flies level.
    private const float JoinSlackM = 40f;

    // How far from the sortie's start a near sortie's guest must join: its wait there is not where it flies from.
    private const float NearFromStartM = 1000f;

    [Suite("net-coop-career",
        "the --career-seed=14136 C3 patrol flown as a co-op career by a host and one guest over a lossy loopback: the "
        + "guest's door hears the host's sortie and builds the same mission, AI spawn order and zeppelin from it with no "
        + "career of its own; the guest flies the AI wingman's seat in that plane with its carried wear, and neither end "
        + "spawns that wingman; its damage and spent rounds reach the host as report words, its crash rolls no injury and "
        + "offers the zeppelin's spare; each end's pause charts its own plane and the other's, and follows both as they fly on; its pick is an ask the host grants, and both ends fly its seat in the spare; its "
        + "kill claim downs an enemy the host credits to the spare, a second crash offers no second relaunch and hands the "
        + "guest's pane a spectator following the captain, whose move keys fly it free and whose target key locks it back "
        + "on, sending nothing more than as long idle and changing neither sortie (#480; photographed for the user), the captain "
        + "then finds the spare gone, and the host's ending reaches the guest, whose two rows in the host's result carry "
        + "the damage, the rounds and the kill with no pilot")]
    internal static void ACoopCareerPatrol(TestContext ctx) =>
        FlyPair(ctx, PatrolSeed, 2412, spare: true, (seated, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            SameSortie(ctx, host, guest, hostEnd, guestEnd);
            GuestSeat(ctx, seated, host, guest, hostEnd, guestEnd);
            PausedOnTheChart(ctx, hostEnd, guestEnd, ends, doors);
            ZonesFollowed(ctx, host, guest, ends, doors);
            GuestFights(ctx, seated, host, guest, hostEnd, guestEnd, ends, doors);
        });

    /// <summary>Builds career-rival-nation's sortie on a host and a guest for <see cref="PaintAssignSuites"/>, which changes what the
    /// machine has installed between the two.</summary>
    internal static void FlyRivalNation(TestContext ctx, Action beforeGuest, Action<CareerDirector, CareerDirector> leg) =>
        FlyPair(
            ctx,
            RivalNationSeed,
            2420,
            spare: false,
            (_, host, guest, hostEnd, guestEnd, _, _) =>
            {
                SameSortie(ctx, host, guest, hostEnd, guestEnd);
                leg(host, guest);
            },
            beforeGuest: beforeGuest);

    [Suite("net-coop-career-strike",
        "the --career-seed=70 C3 strike built as a co-op career by a host and one guest over a lossy loopback: the guest "
        + "generates the host's mission, AI spawn order and hulls from the host's sortie alone, and places every ground "
        + "target and its flak at the host's spot, each with its own damage pool. The host's switch gives the guest the wingman's "
        + "stats on both ends, and no AI any. The captain's down with no relaunch then ends "
        + "nothing while the guest flies, and the guest's down after it ends the sortie on both ends")]
    internal static void BCoopCareerStrikePlacement(TestContext ctx) =>
        FlyPair(ctx, StrikeSeed, 2413, spare: false, (seated, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            SameSortie(ctx, host, guest, hostEnd, guestEnd);
            var felt = CareerSorties.BonusOf(seated.Seats![1].Pilot!.Skills, CareerTunes.Default);
            var own = guestEnd.Session.Rigs[0].Controller!;
            var copy = hostEnd.Session.SeatRigs.ElementAt(1).Controller!;
            var everyAi = Enumerable.Range(0, hostEnd.Session.Wire.World!.Admitted).Select(i => hostEnd.Session.Wire.World.AiAt(i)).OfType<FlightController>();
            ctx.Check(felt != PilotBonus.None && own.Bonus == felt && copy.Bonus == felt && own.Stats!.PitchTorque == copy.Stats!.PitchTorque,
                $"with the host's switch on the guest flies with the wingman's stats on both ends ({own.Bonus} | {copy.Bonus})");
            ctx.Check(ReferenceEquals(hostEnd.Session.Rigs[0].Controller!.Bonus, PilotBonus.None) && everyAi.All(a => ReferenceEquals(a.Bonus, PilotBonus.None)),
                $"a captain with no points and every AI fly the plane as it is");
            string Placed(CareerDirector career) =>
                string.Join(", ", career.Site.Targets.Select(t => FormattableString.Invariant($"{t.Prefab} at {t.Copy.GlobalPosition:F1}")));
            ctx.Check(host.Site.Targets.Count > 0 && Placed(host) == Placed(guest) && guest.Site.Targets.All(t => t.Pool != null),
                $"the guest places every target where the host does ({host.Site.Targets.Count} target(s): host [{Placed(host)}] | guest [{Placed(guest)}])");

            hostEnd.Session.Rigs[0].Controller!.DebugForceCrash();
            Fly(ReportSteps, ends, doors);
            ctx.Check(host.Ending == null && guest.Ending == null && host.Relaunch.Offered == null,
                $"the captain's down with no relaunch ends nothing while the guest flies ({host.Ending}, {guest.Ending})");
            guestEnd.Session.Rigs[0].Controller!.DebugForceCrash();
            Fly(ReportSteps, ends, doors);
            ctx.Check(host.Ending is { CaptainDown: true, PrimaryMet: false } && guest.Ending is { PrimaryMet: false },
                $"the guest's down, every human down, ends the strike on both ends ({host.Ending}, {guest.Ending})");
        }, dress: s => s with { PilotStats = true });

    [Suite("net-coop-career-piece",
        "a strike on the fort of the plains world 11 built as a co-op career by a host and one guest over a lossy loopback: the guest "
        + "builds the host's world and takes the same buildings and guns of the fort as the site, on the same team, awake on both")]
    internal static void BCoopCareerPiece(TestContext ctx) =>
        FlyPair(ctx, PieceSeed, 2418, spare: false, (_, host, guest, hostEnd, guestEnd, _, _) =>
        {
            SameSortie(ctx, host, guest, hostEnd, guestEnd);
            string Placed(CareerDirector career) => string.Join(", ", career.Site.Targets.Select(t => FormattableString.Invariant(
                $"{t.Prefab} {t.Copy.Name} at {t.Copy.GlobalPosition:F1} team {t.Pool?.Team} guns {t.Guns.Count(g => g.Activated)}/{t.Guns.Count} of {string.Join("/", t.Guns.Select(g => g.Team).Distinct())}")));
            ctx.Check(host.Mission.Place == "fort" && host.Site.Targets.Count(t => t.Guns.Count > 0) == 8 && Placed(host) == Placed(guest),
                $"the guest takes the host's {host.Site.Targets.Count} buildings and guns of the fort (host [{Placed(host)}] | guest [{Placed(guest)}])");
        }, contract: CareerSorties.DirectContract(JobType.Strike, PieceSeed, BiomeProfile.Named("plains")!.Chapter) with { Generated = new GeneratedStage("plains", 11, false, Piece: SetPieceKind.Fort) });

    [Suite("net-coop-career-duel",
        "the --career-seed=129 C3 duel flown as a co-op career by a host and one guest over a lossy loopback, twice. The guest "
        + "flies the wingman's seat, no AI wingman flies, and both ends spawn the contract's ace and the guest's own, each head-on "
        + "DuelDistance ahead of its human, every plane guns only. The captain's down ends nothing while the guest flies. The "
        + "contract's ace down meets no objective while the guest's ace flies; that ace down meets it, and the guest's fly-out "
        + "wins on both ends. In the second sortie the guest's down after the captain's loses it on both ends, with no relaunch")]
    internal static void GCoopCareerDuel(TestContext ctx)
    {
        FlyPair(ctx, DuelSeed, 2418, spare: false, (seated, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            if (DuelSpawns(ctx, host, guest, hostEnd, guestEnd) is not var (hostAce, guestAce))
            {
                return;
            }

            var captain = hostEnd.Session.Rigs[0].Controller!;
            var own = guestEnd.Session.Rigs[0].Controller!;
            captain.DebugForceCrash();
            Fly(SettleSteps, ends, doors);
            ctx.Check(captain.Crashed && host.Ending == null && guest.Ending == null && own.InPlay,
                $"the captain's down ends nothing while the guest flies ({host.Ending}, {guest.Ending})");

            hostAce.DebugForceCrash();
            Fly(SettleSteps, ends, doors);
            ctx.Check(host.WayOut == null && host.Ending == null && guestAce.InPlay,
                $"the contract's ace down meets no objective while the guest's ace flies (way out {host.WayOut})");

            guestAce.DebugForceCrash();
            Fly(SettleSteps, ends, doors);
            if (host.WayOut is not { } way || host.MapArea is not { } area)
            {
                ctx.Check(false, $"the guest's ace down meets the objective and opens the way out ({host.WayOut}, map {host.MapArea})");
                return;
            }

            float along = host.ExitEdge is MapEdge.West or MapEdge.East ? way.Z : way.X;
            var past = CareerDirector.OnEdge(area, host.ExitEdge, along, way.Y, CareerDirector.ExitInsetM - 100f);
            own.WarpTo(past, Mathf.RadToDeg(Mathf.Atan2(-own.NoseDirection.X, -own.NoseDirection.Z)), own.WorldVelocity.Length());
            Fly(ReportSteps, ends, doors);
            ctx.Check(host.Ending is { PrimaryMet: true, CaptainDown: true } && guest.Ending is { PrimaryMet: true },
                $"every ace down, the guest's fly-out past the {host.ExitEdge} edge wins the duel on both ends ({host.Ending}, {guest.Ending})");
        });

        FlyPair(ctx, DuelSeed, 2419, spare: false, (seated, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            var captain = hostEnd.Session.Rigs[0].Controller!;
            var own = guestEnd.Session.Rigs[0].Controller!;
            captain.DebugForceCrash();
            Fly(SettleSteps, ends, doors);
            ctx.Check(host.Ending == null && guest.Ending == null, $"the captain's down ends nothing while the guest flies ({host.Ending})");
            own.DebugForceCrash();
            Fly(ReportSteps, ends, doors);
            ctx.Check(guest.Relaunch.Offered == null && host.Ending is { PrimaryMet: false, CaptainDown: true } && guest.Ending is { PrimaryMet: false },
                $"the guest's down, every human down, loses the duel on both ends with no relaunch offered ({host.Ending}, {guest.Ending})");
        });
    }

    [Suite("net-coop-career-race",
        "a career air race flown as a co-op career by a host and one guest over a lossy loopback, the guest taking the AI "
        + "wingman's seat: the host's roster seats the guest as racer 1, ahead of the rivals' bots, and the guest builds the host's "
        + "Stunt Race over the same course from the host's sortie alone. The guest's finished run, reported over the network race, "
        + "beats the captain's on the host's board, and the host settles the stake on it through the launcher's own seams: first "
        + "place pays four times the stake")]
    internal static void DCoopCareerRace(TestContext ctx)
    {
        var store = new CareerStore(System.IO.Path.Combine(ctx.ScratchDir, "net-coop-career-race"));
        var career = Enumerable.Range(1, 500).Select(s =>
        {
            var f = new CareerFeature(() => store, newSeed: () => (ulong)s);
            return f.Start("Racing Gang " + s) ? f : null;
        }).First(f => f?.Current?.Voyage.Board.Offers.Any(o => o.Job == JobType.AirRace) == true)!;
        var state = career.Current!;
        var tunes = state.Tunes;
        var offer = state.Voyage.Board.Offers.First(o => o.Job == JobType.AirRace);
        ctx.RequireData(ctx.ChapterGamez(offer.Chapter!), $"{offer.Chapter}'s world");
        career.Accept(offer.Id);
        int stake = state.Jobs.MaxStake;
        if (!state.Jobs.PlaceStake(stake))
        {
            ctx.Check(false, $"the gang stakes ${stake} on the race");
            return;
        }

        var flown = state.Jobs.ActiveContract!;
        var stock = StockLoadouts.Load();
        var mesh = LoopbackTransport.Mesh(2, new LoopbackConditions(0.03, 0.01, 0.25), new Random(2414));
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

            // The host's launch, the launcher's way: the co-op field, the guest in the wingman's seat, the race's bots after it.
            var pilot = state.Hands.Crew.First(c => c.IsPilot);
            var sortie = CareerSorties.SortieOf(flown, 1) with
            {
                Seats = new[] { CareerSorties.SeatOf(state.Planes[0], 0, null), CareerSorties.SeatOf(state.Planes[1], 1, null) with { Pilot = SortieOrder.PilotOf(pilot, tunes) } },
            };
            string captainNode = StockAirframes.Node(state.Planes[0].Build.Airframe);
            var launch = host.BuildLaunch()!;
            var (field, _) = SeatFields.CoopLaunchField(host, launch.Transport, new[] { captainNode }, new LoadoutChoice?[] { null }, stock);
            var (people, seated) = SeatFields.CareerGuestField(field, sortie, null);
            var cli = SessionSpec.Parse(NetStuntRaceSuites.RaceArgs(ctx));
            var hostSpec = CareerSorties.RaceSpec(cli, flown, captainNode, null, null, tunes, seated.Seats).WithCareerRace(true);
            var roster = SeatFields.WithBots(people, SeatFields.ResolveBots(hostSpec.Match, people, ctx.Data.Messages), launch.Transport.LocalPeer);
            ctx.Check(roster.Length == 2 + tunes.AirRaceRivals && !roster[1].FlownHere && !roster[1].IsBot && roster.Skip(2).All(s => s.IsBot)
                      && seated.Seats![1].Guest == 1 && hostSpec.Match.VsBots.Count == tunes.AirRaceRivals,
                $"the host seats the guest in the wingman's place as seat 1 and the {tunes.AirRaceRivals} rivals after it, no bot for that wingman (roster {string.Join(", ", roster.Select(s => s.Callsign + (s.IsBot ? " bot" : "")))})");
            host.TellCoopCareer(CareerCoop.Write(new CareerCoopWord(hostSpec.World.Chapter, null, seated)));
            hostEnd = Ends.Open(ctx, hostSpec, launch.Transport, isHost: true, HostSeed, roster, null,
                seat => SeatFields.CareerSeatFor(seated, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(seated, seat)?.Build);
            for (int i = 0; i < OpenerSteps && !guest.CoopLaunchDue; i++)
            {
                hostEnd.Session._PhysicsProcess(GameClock.FixedDt);
                host.Step(GameClock.FixedDt);
                guest.Step(GameClock.FixedDt);
            }

            var exit = guest.CareerGuestExit();
            var guestSpec = exit == null ? null : CareerCoop.GuestSpec(SessionSpec.Parse(NetStuntRaceSuites.RaceArgs(ctx)), exit.Word, exit.Seat);
            ctx.Check(exit is { Seat: 1 } && guestSpec is { Kind.Stunt: true, World.CareerRace: true } && guestSpec.Kind.Course == hostSpec.Kind.Course,
                $"the guest's door hears the host's race and builds its Stunt Race over the host's course in seat {exit?.Seat} ({guestSpec?.Kind.Course} | {hostSpec.Kind.Course})");
            if (exit == null || guestSpec == null)
            {
                return;
            }

            var word = exit.Word.Sortie;
            guestEnd = Ends.Open(ctx, guestSpec, exit.Net.Transport, isHost: false, HostSeed + 1, null, null,
                seat => SeatFields.CareerSeatFor(word, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(word, seat)?.Build);
            if (!hostEnd.Built || !guestEnd.Built || hostEnd.Session.RaceDirector?.Race is not { } hostRace || guestEnd.Session.Wire.Race is not { } guestLink)
            {
                ctx.Check(false, $"both race sessions build, the guest's on the network race (host {hostEnd.Built}, guest {guestEnd.Built})");
                return;
            }

            var ends = new[] { hostEnd, guestEnd };
            var doors = new[] { host, guest };
            for (int i = 0; i < OpenerSteps && (hostRace.Phase != Flight.Modes.StuntRacePhase.Open || guestEnd.Session.RaceDirector!.Race.Phase != Flight.Modes.StuntRacePhase.Open); i++)
            {
                FlyOnce(ends, doors);
            }

            // Runs are posted rather than flown: the guest's as its own machine reports it, the captain's on the host.
            guestLink.Report(1, NetRaceRun.Started);
            guestLink.Report(1, NetRaceRun.Finished, runTime: 1f);
            hostRace.RunStarted(0);
            hostRace.RunFinished(0, 2f);
            for (int i = 0; i < ReportSteps && hostRace.Of(1) is not { Finished: true }; i++)
            {
                FlyOnce(ends, doors);
            }

            hostRace.Advance(hostRace.TimeLeft + 1f);
            hostRace.Advance(float.MaxValue / 4f);
            var ending = Launcher.CareerRaceEnding(hostEnd.Session, quit: false, tunes, CareerSorties.RaceWingmen(seated.Seats));
            var (settled, outcome) = ending is { } ended ? Launcher.ApplyCareerEnding(career, flown, ended) : (null, null);
            int wager = career.Current!.Ledger.Entries.Where(e => e.Category == LedgerCategory.Wager).Sum(e => e.Cash);
            ctx.Check(hostRace.Of(1) is { Finished: true, BestTime: 1f } && hostRace.PlaceOf(1) == 1 && hostEnd.Session.Wire.Race is { ReportsTaken: >= 2, ReportsRefused: 0 }
                      && settled is { Result.RacePlace: 1, PrimaryMet: true } && outcome?.Fee == 4 * stake && wager == 3 * stake,
                $"the guest's run reaches the host as racer 1's first, and the host settles the stake on it: four times ${stake} (guest's best {hostRace.Of(1)?.BestTime}, place {settled?.Result.RacePlace}, purse {outcome?.Fee}, wager {wager})");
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

    [Suite("net-coop-career-acts",
        "a career host and one guest over a lossy loopback, the guest following the host's saved career: with the host's "
        + "switch off the guest's BUY sends nothing and the host's cash holds; with it on the guest's BUY crosses as a "
        + "request, the host applies it through its own career's buy, its cash drops, and its next save reaches the guest, "
        + "whose copy then shows the drop; a refit visit's armour and name cross as one request at BOOK THE WORK and land on "
        + "the host's plane and back on the guest")]
    internal static void FCoopCareerRequests(TestContext ctx)
    {
        var mesh = LoopbackTransport.Mesh(2, new LoopbackConditions(0.03, 0.01, 0.25), new Random(2417));
        var hostDoor = Door(mesh[0]);
        var guestDoor = Door(mesh[1]);
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "net-coop-career-acts");
        var host = new CareerFeature(() => new CareerStore(System.IO.Path.Combine(dir, "host")), newSeed: () => 7);
        var guest = new CareerFeature(() => new CareerStore(System.IO.Path.Combine(dir, "guest")));
        guestDoor.Identity.PlayerName = GuestName;
        try
        {
            hostDoor.OpenCoopHost(NetPlayFeature.CoopHumans - 1);
            hostDoor.Offer(SessionAdvertMessage.NoMission, "Host", 1);
            guestDoor.OpenJoin();
            ctx.Check(host.Start("Acting Gang"), $"the host starts a career");
            var (calibre, shelf) = host.Current!.Voyage.Shelf.Guns.First();
            int cash = host.Current.Ledger.Cash;

            // One frame of each end as the logbook steps it. The host applies what its guests asked and tells its save. The
            // guest follows that save and relays only while the host's flow gives leave.
            void Frames(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    hostDoor.ShowCoop(NetCoopScreen.Cabin, SessionAdvertMessage.NoMission, 0, 0);
                    host.ApplyGuests(hostDoor.TakeCareerRequests());
                    hostDoor.TellCareer(CareerCoop.Pack(host.Snapshot()!), CoopCareerKind.Saved);
                    if (guestDoor.CoopCareerSaved is { } saved && CareerCoop.Unpack(saved) is { } text)
                    {
                        guest.Follow(text);
                    }

                    guest.Relay = guestDoor.CoopGuestActionsAllowed ? guestDoor.TellCareerRequest : null;
                    hostDoor.Step(GameClock.FixedDt);
                    guestDoor.Step(GameClock.FixedDt);
                }
            }

            Frames(SettleSteps);
            bool refused = !guest.BuyGuns(calibre, 1);
            Frames(SettleSteps);
            ctx.Check(guestDoor.IsCoopGuest && guest.Following && refused && host.Current.Ledger.Cash == cash && guest.Current!.Ledger.Cash == cash,
                $"without the host's leave the guest's buy is refused and the host's cash holds ({refused}, {host.Current.Ledger.Cash} of {cash})");

            hostDoor.HostFlow.SetGuestActs(hostDoor.CoopGuests[0].Peer, true);
            Frames(SettleSteps);
            bool sent = guestDoor.CoopGuestActionsAllowed && guest.BuyGuns(calibre, 1);
            Frames(SettleSteps);
            int paid = cash - host.Current.Ledger.Cash;
            ctx.Check(sent && paid > 0 && host.Current.Voyage.Shelf.GunsOf(calibre) == shelf - 1 && host.Current.Hold.GunsOf(new GunStock(calibre)) == 1,
                $"with leave the guest's buy changes the host's career: {paid} paid, the shelf's .{calibre} guns {shelf} to {host.Current.Voyage.Shelf.GunsOf(calibre)}");
            ctx.Check(guest.Current!.Ledger.Cash == host.Current.Ledger.Cash && guest.Current.Hold.GunsOf(new GunStock(calibre)) == 1,
                $"and the host's save reaches the guest, whose copy shows it ({guest.Current.Ledger.Cash}, host {host.Current.Ledger.Cash})");

            // A refit visit fits the guest's copy alone and crosses as one request at BOOK THE WORK.
            int nose = host.Current.Planes[0].ZoneCapacity(ArmourZone.Nose);
            string entry = guest.OpenRefit()!;
            bool fitted = guest.FitArmour(0, ArmourZone.Nose, (nose / HangarEconomy.ArmourUnitsPerStep) + 1) && guest.RenamePlane(0, "Acted");
            bool booked = guest.CommitRefit(0, entry);
            Frames(SettleSteps);
            var plane = host.Current.Planes[0];
            ctx.Check(fitted && booked && plane.ZoneCapacity(ArmourZone.Nose) > nose && plane.Build.Name == "Acted" && guest.Current!.Planes[0].Build.Name == "Acted",
                $"with leave the guest's refit is booked on the host's plane and reaches the guest ({fitted}, {booked}, nose {nose} to {plane.ZoneCapacity(ArmourZone.Nose)}, {plane.Build.Name})");
        }
        finally
        {
            guestDoor.Discard();
            hostDoor.Discard();
        }
    }

    [Suite("net-coop-career-hulls",
        "C3's escort (seed 9), client defence (seed 2963) and cargo raid (seed 47), each flown as a co-op career by a host and "
        + "one guest over a lossy loopback: host and guest fly the same hull from the contract seed, Chicago on the first two and M01's "
        + "cargozep1 (HullChoice), each on cargozep1's record; the cargozep1 stands posed by M01's resets on the host and on "
        + "the guest, no destroyed-state part drawing beside its healthy twin; its record, deactivated, is woken on both, and a hit "
        + "on the guest's woken hull spends nothing there, the host deciding its damage; on the patrol near the mooring (seed "
        + "14136) the gang's Pandora stands with its broadside stowed on both ends, and engaged on the host alone with its captain held "
        + "off its starboard side, the guest's copy deploys the starboard cannons its host deploys, keeps port stowed and fires nothing; "
        + "Chicago's cargo bay doors, opened and shut by the host's hooks, open and shut on the guest; the turrets of the raided cargozep1, "
        + "of Imperial on a client defence (seed 1086) and of the Pandora in a base defence are awake on both ends on their hull's team, at one "
        + "rate of fire and scatter, and fire on both at a plane of the other side held over them, the Pandora's gas bags at the gas cells' hp "
        + "and sealing rate on both; a turret's rounds on the guest's copies cost nothing, a raider struck on both ends losing what one struck on the host "
        + "alone does; and Imperial brought down keeps the same turrets awake on both")]
    internal static void ECoopCareerHulls(TestContext ctx)
    {
        foreach (ulong seed in new ulong[] { 9, ClientDefenceSeed, 47 })
        {
            FlyPair(ctx, seed, 2416, spare: false, (_, host, guest, hostEnd, guestEnd, ends, doors) =>
            {
                CareerSuites.BorrowedHullsWhole(ctx, hostEnd.Session, host, "the host");
                CareerSuites.BorrowedHullsWhole(ctx, guestEnd.Session, guest, "the guest");
                ctx.Check((host.ClientHull ?? host.EnemyHull)?.Node is { } chosen && chosen == (guest.ClientHull ?? guest.EnemyHull)?.Node,
                    $"seed {seed}: host and guest fly the same hull from the contract seed ({(host.ClientHull ?? host.EnemyHull)?.Node}, {(guest.ClientHull ?? guest.EnemyHull)?.Node})");
                foreach (var (career, machine) in new[] { (host, "the host"), (guest, "the guest") })
                {
                    string? node = (career.ClientHull ?? career.EnemyHull)?.Node;
                    var zeppelins = career.Site.Zeppelins;
                    ctx.Check(node != null && zeppelins?.IsDeactivated(node) == true && !zeppelins.IsDormant(node),
                        $"{machine}: the {career.Contract.Job}'s {node}, deactivated in its record, is awake");
                }

                // The guest's world refuses to spend a hit on its own copy's pools; only the host's word lowers them.
                var world = guestEnd.Session.WorldRuntime;
                string? hullNode = (guest.ClientHull ?? guest.EnemyHull)?.Node;
                var pool = hullNode == null || world?.FindNodes(hullNode).FirstOrDefault() is not { } hull ? null
                    : Under(hull).Select(n => world.Destructibles.Resolve(n)).FirstOrDefault(p => p is { Dormant: false, Health: > 0f });
                float health = pool?.Health ?? 0f;
                bool struck = pool != null && world!.DamageAt(pool.Anchor, health + 1f);
                ctx.Check(struck && world!.DamageReplicated && pool!.Health == health,
                    $"the guest: a hit on {hullNode}'s woken pool {pool?.Anchor.Name} lands but spends nothing there ({health} to {pool?.Health})");
                if (seed == ClientDefenceSeed)
                    DoorsFollowed(ctx, host, hostEnd, guestEnd, ends, doors);
                if (host.EnemyHull is { } prize)
                    TurretsFollowed(ctx, "the raid's", prize.Node, InstantActionRuntime.EnemyTeam, guestEnd.Session.Rigs[0].Controller!, hostEnd, guestEnd, ends, doors);
            });
        }

        FlyPair(ctx, PatrolSeed, 2417, spare: false, (_, host, guest, hostEnd, guestEnd, ends, doors) => BroadsideFollowed(ctx, host, hostEnd, guestEnd, ends, doors));
        FlyPair(ctx, ArmedClientSeed, 2419, spare: false, (_, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            var raiders = host.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
            TurretsFollowed(ctx, "the client's", host.ClientHull!.Node, AimAssist.PlayerTeam, raiders[0], hostEnd, guestEnd, ends, doors);
            RoundsCountOnce(ctx, host, guest, hostEnd, guestEnd, ends, doors);
            DeadHullFollowed(ctx, host.ClientHull!.Node, hostEnd, guestEnd, ends, doors);
        });

        // A gunner of skill 6, the gun deck at level 2 and the gas cells at level 3, as career-defence flies.
        var defence = new CareerDefenceSpec(6, 1.35, 1.75, 10.0);
        FlyPair(ctx, PatrolSeed, 2420, spare: false, (_, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            var raiders = host.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
            var gang = host.GangHull!;
            TurretsFollowed(ctx, "the gang's", gang.Node, AimAssist.PlayerTeam, raiders[0], hostEnd, guestEnd, ends, doors);
            float hp = gang.Gasbags.FirstOrDefault().Hp * (float)defence.GasCellsHullFactor;
            foreach (var (end, machine) in new[] { (hostEnd, "the host"), (guestEnd, "the guest") })
            {
                var bags = PartsOf(end.Session, gang.Node).Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
                float seal = end.Session.ZeppelinHulls!.SealRateOf(gang.Node);
                ctx.Check(bags.Count > 0 && bags.All(b => Mathf.IsEqualApprox(b.MaxHealth, hp)) && Mathf.IsEqualApprox(seal, (float)defence.GasCellsSealRate),
                    $"{machine}: the gang's {bags.Count} gas bags carry the gas cells' {hp:0} hp ({string.Join(", ", bags.Select(b => Log.Format($"{b.MaxHealth:0}")))}) and seal at {seal:0.#} of {defence.GasCellsSealRate:0.#} hp/s");
            }
        }, defence: defence);
    }

    [Suite("net-coop-career-classes",
        "C3's zeppelin assault (seed 32) flown as a co-op career by a host and one guest over a lossy loopback: host and guest fly "
        + "Kyritz, the class the seed picks (HullChoice), with its animations in one order; its turrets are awake on its team on both ends and "
        + "fire on both at the guest's own plane, and sleep on both once it strikes, its parts offered as targets on the guest again once told it is boarded; the battery the host deploys at the "
        + "captain held off its flank stands deployed on the guest and the other stowed, the guest firing nothing; struck, the trapeze "
        + "the host swings out on the strike, the captain far off, swings out on the guest over its swing's time to within a small distance of "
        + "the host's hook point; and no hangar bay launches or spends anything on either end, its doors shut on both")]
    internal static void ECoopCareerClasses(TestContext ctx) =>
        FlyPair(ctx, ClassAssaultSeed, 2418, spare: false, (_, host, guest, hostEnd, guestEnd, ends, doors) => ClassFollowed(ctx, host, guest, hostEnd, guestEnd, ends, doors));

    [Suite("net-coop-career-decals",
        "the C3 patrol (--career-seed=14136) flown as a co-op career by a host and one guest over a lossy loopback, a decal picture of the host's "
        + "own on the captain's plane, on the guest's and on the gang's hull: where the host allows custom decals the guest paints all three")]
    internal static void ECoopCareerDecals(TestContext ctx) => FlyDecals(ctx, allowed: true, hidden: false);

    [Suite("net-coop-career-decals-stock",
        "net-coop-career-decals' flight where the host does not allow custom decals, its hull in a stock one, then where the guest hides "
        + "others': the guest paints no picture, its hull in the host's stock decal, then in the livery's logo, and the host paints its own")]
    internal static void ECoopCareerDecalsStock(TestContext ctx)
    {
        FlyDecals(ctx, allowed: false, hidden: false);
        FlyDecals(ctx, allowed: true, hidden: true);
    }

    [Suite("net-coop-legends",
        "a Legends act's CM01 flown in co-op by a host and one guest over a lossy loopback (phase 6 B14), with no career store "
        + "on either end: the guest's door hears the host's mission and seats, loads and pauses on the host's mission sheets, and flies the host's pick among the gang's spares, "
        + "a Bloodhawk with its stored nose wear and a rack off the hold on its first pylon, while the host chases a copy of it; both ends fly the mission's wingman block "
        + "in the gang's second plane; the guest's damage and spent rounds reach the host as report words, the host's docking "
        + "win ends the mission with a row for the spare with no pilot, the guest raises no ending of its own, and the result "
        + "lands the spare's new damage in the career's hangar")]
    internal static void CCoopLegends(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, CampaignSequence.FileName);
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        var stock = StockLoadouts.Load();
        var builds = new[] { (10, "Legend One"), (10, "Legend Two"), (SpareBloodhawk, "Legend Spare") }.Select(p =>
        {
            var build = new CustomPlaneDef { Name = p.Item2, Airframe = p.Item1, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
            build.Guns[0] = new GunChoice(2, false);
            build.LeftHardpoints = 1;
            return build;
        }).ToArray();
        // In memory alone: nothing here opens a store, so no user://Careers file is written.
        var gang = CareerState.New("Legends Coop Suite", 7, builds, CareerTunes.Quiet with { Heat = CareerTunes.Quiet.Heat with { LegendsOn = true } });
        gang.AdvanceDays(21);
        gang.Planes[2].Damage(ArmourZone.Nose, 2);
        int pilot = gang.Hands.Crew.First(c => c.IsPilot && c.IsFit && c != gang.Hands.Captain).Id;
        var seats = CareerSorties.LegendsOf(gang, 0, 1, pilot, out string? refusal);
        var spares = seats is { } legends ? CareerSorties.GuestSpares(gang, legends, new[] { 2 }, null, out refusal) : null;
        if (gang.Legends.Running?.NextMission is not { } seq || seats == null || spares == null)
        {
            ctx.Check(false, $"the act runs and seats the captain, a wingman and the guest's spare ({refusal})");
            return;
        }

        // The fit the order's seat gives, whose cells alone name its racks.
        var picked = new LoadoutChoice();
        picked.SetWingCell(0, "wep_06");
        spares[0] = spares[0] with { Fit = picked };

        var mesh = LoopbackTransport.Mesh(2, new LoopbackConditions(0.03, 0.01, 0.25), new Random(2414));
        var host = Door(mesh[0]);
        var guest = Door(mesh[1]);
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

            // The host's launch, the launcher's way: the co-op field, the guest in its spare, the mission and seats told.
            var launch = host.BuildLaunch()!;
            var cli = SessionSpec.Parse(new[] { "--mute", "--no-pads" });
            var captain = seats.Value.Seats![0];
            var (field, _) = SeatFields.CoopLaunchField(host, launch.Transport, new[] { StockAirframes.Node(captain.Build.Airframe) },
                new[] { captain.Fit }, stock);
            var (roster, seated) = SeatFields.CareerGuestField(field, seats.Value, null, spares);
            var hostSpec = SessionSpec.FromLegends(cli, seq, seated, new[] { StockAirframes.Node(captain.Build.Airframe) },
                new[] { captain.Fit }, new CustomPlaneDef?[] { captain.Build });
            host.TellCoopCareer(CareerCoop.Write(CareerCoop.Of(hostSpec.World)!));
            hostEnd = Ends.Open(ctx, hostSpec, launch.Transport, isHost: true, HostSeed, roster, null,
                seat => SeatFields.CareerSeatFor(seated, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(seated, seat)?.Build);
            for (int i = 0; i < OpenerSteps && !guest.CoopLaunchDue; i++)
            {
                hostEnd.Session._PhysicsProcess(GameClock.FixedDt);
                host.Step(GameClock.FixedDt);
                guest.Step(GameClock.FixedDt);
            }

            var exit = guest.CareerGuestExit();
            var guestSpec = exit == null ? null : CareerCoop.GuestSpec(cli, exit.Word, exit.Seat);
            ctx.Check(exit is { Seat: 1, Word.Legends: var told } && told == seq && guestSpec?.World.Legends != null && guestSpec.World.CareerSortie == null,
                $"the guest's door hears the host's Legends mission {exit?.Word.Legends} and its seats, the guest's in seat {exit?.Seat}");
            if (exit == null || guestSpec == null)
            {
                return;
            }

            var word = exit.Word.Sortie;
            guestEnd = Ends.Open(ctx, guestSpec, exit.Net.Transport, isHost: false, HostSeed + 1, null, null,
                seat => SeatFields.CareerSeatFor(word, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(word, seat)?.Build);
            if (!hostEnd.Built || !guestEnd.Built || hostEnd.Session.Legends is not { } hostLegends || guestEnd.Session.Legends is not { } guestLegends)
            {
                ctx.Check(false, $"both Legends sessions build (host {hostEnd.Built}, guest {guestEnd!.Built})");
                return;
            }

            var ends = new[] { hostEnd, guestEnd };
            var doors = new[] { host, guest };
            foreach (var end in ends)
            {
                if (end.Session.Cutscene?.Skip() == true)
                {
                    end.Session._Process(GameClock.FixedDt);
                }
            }

            // The guest's act loads on the host's chart sheet, the launcher's campaign word. Each end pauses on the act
            // mission's campaign sheet, the only Original sheet a Legends session builds.
            ctx.Check(guestSpec.World.CampaignProfile != null && guestSpec.World.CampaignMissionSeq == hostSpec.World.CampaignMissionSeq
                    && guestEnd.Session.Boards is { SheetCarriesObjectives: true } && hostEnd.Session.Boards is { SheetCarriesObjectives: true },
                $"the guest's loading and pause screens are the host's mission {hostSpec.World.CampaignMissionSeq} sheets (guest {guestSpec.World.CampaignMissionSeq}, sheet {guestEnd.Session.Boards?.SheetCarriesObjectives} | {hostEnd.Session.Boards?.SheetCarriesObjectives})");
            Fly(SettleSteps, ends, doors);
            LegendsGuest(ctx, gang, seated, hostEnd, guestEnd, hostLegends, guestLegends, ends, doors);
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

    [Suite("net-coop-career-films",
        "G64, the --career-seed=14136 C3 patrol and the --career-seed=47 C3 raid flown as co-op careers by a host and one guest "
        + "over a lossy loopback: the captain's trapeze launch, the hookup home and the crane's docking each play on both "
        + "machines, the guest's starting and ending with the host's and its own plane out of flight under it; the guest's "
        + "skip of the launch ends it on both; neither target list offers the prize's parts while the crane holds the plane, and both offer them once it lets go; after each film every plane on the guest flies on from where the film left it, "
        + "none frozen, the guest's own at its speed; of the patrol's two AI wingmen the second waits in the cargo bay unseen on "
        + "both machines and drops on the guest as it does on the host")]
    internal static void ECoopCareerFilms(TestContext ctx)
    {
        FlyPair(ctx, PatrolSeed, 2416, spare: false, (_, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            var hc = hostEnd.Session.Cutscene!;
            var gc = guestEnd.Session.Cutscene!;
            var own = guestEnd.Session.Rigs[0].Controller!;
            for (int i = 0; i < OpenerSteps && (hostEnd.Session.StartHeld || guestEnd.Session.StartHeld); i++)
            {
                FlyOnce(ends, doors);
            }

            // The launch at the release, which the guest skips.
            ctx.Check(Plays(hc, Mooring.LaunchFilm) && Plays(gc, Mooring.LaunchFilm) && gc.EpisodeOrdinal == hc.EpisodeOrdinal && own is { Held: true, Inert: true }
                      && hostEnd.Session.SeatRigs[1].Controller is { Inert: true },
                $"at the release both machines play the captain's launch as one episode (host '{hc.Anim}' #{hc.EpisodeOrdinal}, guest '{gc.Anim}' #{gc.EpisodeOrdinal}), the guest's own plane out of flight (held {own.Held}) and the host's copy of it out of play (G62)");
            WaitsInTheBay(ctx, host, guest);
            bool asked = gc.Skip();
            var launch = Watch(Mooring.LaunchFilm, SettleSteps * 2, hostEnd, guestEnd, ends, doors);
            ctx.Check(asked && launch.HostOff is >= 0 and <= SettleSteps && launch.GuestOff >= launch.HostOff && launch.GuestOff <= launch.HostOff + SettleSteps,
                $"the guest's skip asks the host, which ends the launch on both (host's end {launch.HostOff}, guest's {launch.GuestOff} step(s) after the ask)");
            FliesOn(ctx, "the launch", guestEnd, guest, ends, doors);
            DropsOnTheGuest(ctx, host, guest, ends, doors);

            // The hookup home once the goal is met, started by the host's landing trigger.
            own.Held = true;
            var captain = hostEnd.Session.Rigs[0].Controller!;
            for (int round = 0; round < GoalRounds && !host.HookOpen; round++)
            {
                foreach (var aircraft in host.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert))
                {
                    aircraft.DebugForceCrash(captain.PlayerIndex);
                }

                Fly(SettleSteps, ends, doors);
            }

            var landings = hostEnd.Session.Landings!;
            var auto = landings.Approaches.FirstOrDefault(a => a.Auto);
            if (!host.HookOpen || auto == null || hostEnd.Session.WorldRuntime?.FindNodes(auto.Node).FirstOrDefault() is not { } sphere)
            {
                ctx.Check(false, $"the host meets its goal and its hookup's auto-land row binds (hook open {host.HookOpen}, row {auto?.Anim})");
                return;
            }

            for (int i = 0; i < OpenerSteps && !hc.Playing; i++)
            {
                var nose = -sphere.GlobalTransform.Basis.Z;
                captain.WarpTo(sphere.GlobalTransform * auto.Apex, Mathf.RadToDeg(Mathf.Atan2(-nose.X, -nose.Z)), 15f);
                captain.AutoLand = landings.OffersAutoLandTo(0);
                FlyOnce(ends, doors);
            }

            string row = hc.Anim ?? "none";
            var hookup = Watch(row, HookupSteps, hostEnd, guestEnd, ends, doors, () => host.FlownOut && guest.FlownOut);
            // The host's film keeps its shot through the fade, so the guest's must hold it until the same leaving.
            ctx.Check(hookup.GuestOn is >= 0 and <= SettleSteps && hookup.Apart <= SettleSteps && host.FlownOut && guest.FlownOut,
                $"the guest plays the host's hookup '{row}' from {hookup.GuestOn} step(s) on to the leaving {hookup.Steps} step(s) in, both machines in it together but for {hookup.Apart} step(s) (flown out: host {host.FlownOut}, guest {guest.FlownOut})");
        }, keepFilm: true, wingmen: 3);

        FlyPair(ctx, 47, 2417, spare: false, (_, host, guest, hostEnd, guestEnd, ends, doors) =>
        {
            var hc = hostEnd.Session.Cutscene!;
            var gc = guestEnd.Session.Cutscene!;
            var captain = hostEnd.Session.Rigs[0].Controller!;
            var own = guestEnd.Session.Rigs[0].Controller!;
            captain.Held = true;
            for (int i = 0; i < GoalRounds * SettleSteps && !host.Site.OnTheDock; i++)
            {
                foreach (var aircraft in host.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert))
                {
                    aircraft.DebugForceCrash(captain.PlayerIndex);
                }

                if (host.EnemyHull is { } prize)
                {
                    if (host.Site.Surrendered && host.Site.ApproachFrame is { } frame)
                    {
                        // A crane swings out once the hull strikes; the captain holds astern of its approach until it stands out.
                        bool ready = host.Site.Hooks is not { } hooks || hooks.Ready(host.Site.Hook!);
                        var nose = -frame.Basis.Z;
                        captain.Held = false;
                        captain.WarpTo(frame * new Vector3(0f, -8f, ready ? 20f : 150f), Mathf.RadToDeg(Mathf.Atan2(-nose.X, -nose.Z)), 60f);
                    }
                    else
                    {
                        KillEngines(hostEnd.Session, prize.Node, captain);
                    }
                }

                FlyOnce(ends, doors);

                // The engine's own frames step a hull's animations in play; here the crane's swing is stepped by hand.
                if (host.Site.Hook?.Point is { } point)
                    ModelAnimations.Of(point)?.Step(GameClock.FixedDt);
            }

            // The most parts each end offers while its own crane holds the plane, -1 where none held one.
            int hostUnder = -1, guestUnder = -1;
            var docking = Watch(Site.DockingFilm, DockingSteps, hostEnd, guestEnd, ends, doors, () =>
            {
                hostUnder = host.Site.OnTheDock ? Math.Max(hostUnder, Offered(hostEnd)) : hostUnder;
                guestUnder = guest.Site.OnTheDock ? Math.Max(guestUnder, Offered(guestEnd)) : guestUnder;
                return false;
            });
            ctx.Check(host.Site.Capture != null && docking.GuestOn is >= 0 and <= SettleSteps && docking.HostOff > SettleSteps
                      && docking.GuestOff >= docking.HostOff && docking.GuestOff <= docking.HostOff + SettleSteps && docking.Apart <= SettleSteps && docking.OwnFlew == 0,
                $"the captain's boarding plays the crane's docking on both machines, the guest's from {docking.GuestOn} step(s) on and ending at {docking.GuestOff} with the host's at {docking.HostOff}, the guest's own plane out of flight under it (flown {docking.OwnFlew} step(s), parted {docking.Apart})");
            ctx.Check(hostUnder == 0 && guestUnder == 0 && Offered(guestEnd) > 0 && Offered(guestEnd) == Offered(hostEnd),
                $"no target list offers a part of the prize while the crane holds the plane, and both offer them once it lets go (host {hostUnder} then {Offered(hostEnd)}, guest {guestUnder} then {Offered(guestEnd)})");
            FliesOn(ctx, "the docking", guestEnd, guest, ends, doors);
        });
    }

    // Whether a cutscene host plays the named episode.
    private static bool Plays(CutsceneController cutscene, string anim) => cutscene.Playing && cutscene.Anim == anim;

    // G64: both ends stepped through one film the host plays, until both have left it or `done` holds. It answers the
    // steps the guest's episode began and each end's ended on (-1 for never). It also counts the steps one machine played
    // it alone, and those the guest's own plane flew under it.
    private static (int GuestOn, int HostOff, int GuestOff, int Apart, int OwnFlew, int Steps) Watch(string anim, int budget, Ends hostEnd,
        Ends guestEnd, Ends[] ends, NetPlayFeature[] doors, Func<bool>? done = null)
    {
        int guestOn = -1, hostOff = -1, guestOff = -1, apart = 0, flew = 0, i = 0;
        var host = hostEnd.Session.Cutscene!;
        var guest = guestEnd.Session.Cutscene!;
        var own = guestEnd.Session.Rigs[0].Controller;
        for (; i < budget && (hostOff < 0 || guestOff < 0) && done?.Invoke() != true; i++)
        {
            bool h = Plays(host, anim);
            bool g = Plays(guest, anim);
            guestOn = guestOn < 0 && g ? i : guestOn;
            hostOff = hostOff < 0 && !h ? i : hostOff;
            guestOff = guestOn >= 0 && guestOff < 0 && !g ? i : guestOff;
            apart += h != g ? 1 : 0;
            flew += g && own is { Held: false } ? 1 : 0;
            if (guestOn < 0 && hostOff >= 0)
            {
                // The guest never played it.
                break;
            }

            FlyOnce(ends, doors);
            foreach (var end in ends)
            {
                // The frame's half of a film, which a definition's own run and its end need.
                end.Session.WorldRuntime?.Advance(GameClock.FixedDt);
                end.Session.Cutscene?.Tick();
            }
        }

        return (guestOn, hostOff, guestOff, apart, flew, i);
    }

    // At the release the first AI wingman is out of the bay on both machines. The second waits in it, out of play and not drawn.
    private static void WaitsInTheBay(TestContext ctx, CareerDirector host, CareerDirector guest)
    {
        static bool Waits(CareerDirector career) =>
            career.GangFlight.Wingmen is { Count: 2 } wingmen && wingmen[0].InPlay && wingmen[1] is { Inert: true } second && second.PlaneModel?.IsVisibleInTree() == false
            && career.Mooring.CargoBay is { } bay && second.WorldPosition.DistanceTo(bay.GlobalPosition) < InBayM;
        ctx.Check(Waits(host) && Waits(guest),
            $"at the release the second of {guest.GangFlight.Wingmen.Count} AI wingmen waits in the cargo bay unseen on the host ({Waits(host)}) and the guest ({Waits(guest)})");
    }

    // The host's word then drops the second wingman out of the guest's bay, and the guest's copy flies where the host's does.
    // This mooring stands still, so the copy is first put off its bay by what a drifting hull would leave behind.
    private static void DropsOnTheGuest(TestContext ctx, CareerDirector host, CareerDirector guest, Ends[] ends, NetPlayFeature[] doors)
    {
        var own = host.GangFlight.Wingmen[1];
        var copy = guest.GangFlight.Wingmen[1];
        int hostAt = own.InPlay ? 0 : -1;
        int guestAt = copy.InPlay ? 0 : -1;
        float strayed = guestAt < 0 ? 0f : float.MaxValue;
        copy.WarpTo(copy.WorldPosition + (Vector3.Up * PutOffM), 0f, 0f);
        for (int i = 1; i < BaySteps && (hostAt < 0 || guestAt < 0); i++)
        {
            FlyOnce(ends, doors);
            strayed = copy.InPlay ? strayed : Math.Max(strayed, copy.WorldPosition.DistanceTo(guest.Mooring.CargoBay!.GlobalPosition));
            hostAt = hostAt < 0 && own.InPlay ? i : hostAt;
            guestAt = guestAt < 0 && copy.InPlay ? i : guestAt;
        }

        Fly(ReportSteps, ends, doors);
        float off = copy.WorldPosition.DistanceTo(own.WorldPosition);
        ctx.Check(hostAt >= 0 && guestAt >= hostAt && guestAt <= hostAt + SettleSteps && own.InPlay && copy.InPlay && strayed < InBayM && off < CopySlackM,
            $"the second wingman drops on the host at step {hostAt} and on the guest at step {guestAt}, whose copy waited within {strayed:0.0} m of its bay and then flies {off:0} m from the host's");
    }

    // G64: after a film every plane in play on the guest flies on from where the film left it. None is frozen, and the
    // guest's own flies at speed.
    private static void FliesOn(TestContext ctx, string film, Ends guestEnd, CareerDirector guest, Ends[] ends, NetPlayFeature[] doors)
    {
        var planes = guestEnd.Session.SeatRigs.Select(r => r.Controller).Concat(guest.Opposition.Enemies.Select(e => e.Aircraft))
            .OfType<FlightController>().Where(p => p.InPlay).ToList();
        var from = planes.Select(p => p.WorldPosition).ToList();
        Fly(ReportSteps, ends, doors);
        var still = planes.Where((p, i) => p.WorldPosition.DistanceTo(from[i]) < MovedM).Select(p => p.Name.ToString()).ToList();
        float speed = guestEnd.Session.Rigs[0].Controller!.WorldVelocity.Length();
        ctx.Check(planes.Count > 1 && still.Count == 0 && speed > FlyingSpeed,
            $"after {film} every plane in play on the guest flies on ({planes.Count - still.Count} of {planes.Count}, still: {string.Join(", ", still)}), its own at {speed:0} m/s");
    }

    // A co-op patrol with a picture on two planes and the hull. The guest paints them only where the host allows it and it hides none.
    // A refused host's hull wears a stock decal, which needs no leave.
    private static void FlyDecals(TestContext ctx, bool allowed, bool hidden)
    {
        byte[] picture = NetCustomPlaneSuites.OwnPicture(64), logo = NetCustomPlaneSuites.OwnPicture(144);
        CareerSortieSpec Dress(CareerSortieSpec sortie)
        {
            sortie.Seats![0].Build.CustomDecals[0] = picture;
            sortie.Seats[1].Build.CustomDecals[2] = picture;
            return sortie with { ZeppelinClass = "altsoba", ZeppelinPicture = allowed ? logo : null, ZeppelinDecal = allowed ? null : StockLogo };
        }

        var context = new SettingContext(Det: true, Enhanced: false, Panes: 1);
        string how = !allowed ? "refused" : hidden ? "hidden" : "allowed";
        OthersDecalsSetting.Lookup.ResolveFrom(hidden ? OthersDecalsSetting.Hide : null, null, context);
        try
        {
            FlyPair(ctx, PatrolSeed, 2421, spare: false, (_, host, guest, hostEnd, guestEnd, _, _) =>
            {
                int[] Planes(Ends end) => end.Session.SeatRigs.Take(2).Select(r => CareerSuites.OwnTextures(r.Controller?.PlaneModel, picture).Count).ToArray();
                int Hull(Ends end, CareerDirector career) => CareerSuites.LogoShown(end.Session, career) is { Panels: > 0 } shown
                    ? shown.Pictures.Count(p => CareerSuites.Near(p, allowed ? CareerSuites.PictureOf(logo) : CareerSuites.StockPicture(end.Session, StockLogo))) : -1;
                ctx.Check(Planes(hostEnd) is [1, 1] && Hull(hostEnd, host) == 1,
                    $"{how}: the host paints its own pictures on both seats' planes and its pick on the hull ({string.Join("/", Planes(hostEnd))}, hull {Hull(hostEnd, host)})");
                int want = allowed && !hidden ? 1 : 0;
                ctx.Check(Planes(guestEnd) is [var captain, var own] && captain == want && own == want && Hull(guestEnd, guest) == (hidden ? 0 : 1),
                    $"{how}: the guest paints {(want == 1 ? "the same pictures" : "no picture")} and {(hidden ? "not " : string.Empty)}the host's logo ({string.Join("/", Planes(guestEnd))}, hull {Hull(guestEnd, guest)})");
            }, keepFilm: true, dress: Dress, share: allowed);
        }
        finally
        {
            OthersDecalsSetting.Lookup.ResolveFrom(null, null, context);
        }
    }

    // A host and one guest on a co-op career sortie of the pinned seed, or of the contract given. Both sessions are built and handed to a leg
    // after the host's launch film. A spare plane rides past the flown seats when asked.
    private static void FlyPair(TestContext ctx, ulong seed, int meshSeed, bool spare,
        Action<CareerSortieSpec, CareerDirector, CareerDirector, Ends, Ends, Ends[], NetPlayFeature[]> leg, bool keepFilm = false, Action? beforeGuest = null,
        int wingmen = 1, CareerDefenceSpec? defence = null, Func<CareerSortieSpec, CareerSortieSpec>? dress = null, bool share = false, Contract? contract = null)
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
                SessionSpec.Parse(new[] { $"--career-seed={seed}", $"--career-wingmen={wingmen}", "--mute", "--no-pads" }), () => stock));
            if (defence != null || contract != null)
            {
                // A base defence or a contract of the suite's own is no seed's first offer, so it flies as a menu's sortie does.
                var crew = fresh.World.CareerSortie!.Value;
                var defending = contract != null ? CareerSorties.SortieOf(contract, wingmen) with { Seats = crew.Seats } : crew with { Job = (int)JobType.Defence, Defence = defence };
                var lead = defending.Seats![0];
                fresh = SessionSpec.FromCareer(SessionSpec.Parse(new[] { "--mute", "--no-pads" }), contract?.Chapter ?? Hawaii, defending,
                    new[] { StockAirframes.Node(lead.Build.Airframe) }, new[] { lead.Fit }, new CustomPlaneDef?[] { lead.Build });
            }

            var gang = fresh.World.CareerSortie!.Value;
            gang = dress?.Invoke(gang) ?? gang;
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
            host.HostFlow.AllowDecals = share;
            var pictures = new Dictionary<string, byte[]>();
            string told = CareerCoop.Write(CareerCoop.Of(hostSpec.World)!, host.HostFlow.DecalText(pictures));
            ctx.Check(dress == null || pictures.Count == (share ? 2 : 0), $"the launch word of {told.Length} characters sends {pictures.Count} picture(s) ahead");
            host.TellCoopCareer(told, pictures);
            hostEnd = Ends.Open(ctx, hostSpec, launch.Transport, isHost: true, HostSeed, roster, null,
                seat => SeatFields.CareerSeatFor(seated, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(seated, seat)?.Build);
            for (int i = 0; i < OpenerSteps && !guest.CoopLaunchDue; i++)
            {
                hostEnd.Session._PhysicsProcess(GameClock.FixedDt);
                host.Step(GameClock.FixedDt);
                guest.Step(GameClock.FixedDt);
            }

            var exit = guest.CareerGuestExit();

            // A seed launch counts its wingmen off each machine's own flag, where a menu's sortie carries the count.
            var guestSpec = exit == null ? null : CareerCoop.GuestSpec(SessionSpec.Parse(new[] { $"--career-wingmen={wingmen}", "--mute", "--no-pads" }), exit.Word, exit.Seat);
            ctx.Check(exit is { Seat: 1 } && guestSpec != null && sortie.Seats[1].Pilot != null && seated.Seats![1] is { Guest: 1 } && seated.Seats[1].Pilot == sortie.Seats[1].Pilot,
                $"the guest's door hears the host's opener and sortie, which seats it in the wingman's seat, taking the wingman over (seat {exit?.Seat})");
            if (exit == null || guestSpec == null)
            {
                return;
            }

            var word = exit.Word.Sortie;
            beforeGuest?.Invoke();
            guestEnd = Ends.Open(ctx, guestSpec, exit.Net.Transport, isHost: false, HostSeed + 1, null, null,
                seat => SeatFields.CareerSeatFor(word, seat)?.Fit, null, seat => SeatFields.CareerSeatFor(word, seat)?.Build);
            if (!hostEnd.Built || !guestEnd.Built || hostEnd.Session.Career is not { } hostCareer || guestEnd.Session.Career is not { } guestCareer)
            {
                ctx.Check(false, $"both career sessions build (host {hostEnd.Built}, guest {guestEnd!.Built})");
                return;
            }

            var ends = new[] { hostEnd, guestEnd };
            var doors = new[] { host, guest };
            if (keepFilm)
            {
                leg(seated, hostCareer, guestCareer, hostEnd, guestEnd, ends, doors);
                return;
            }

            if (hostEnd.Session.Cutscene?.Skip() == true)
            {
                hostEnd.Session._Process(GameClock.FixedDt);
            }

            SpawnClear(ctx, seated, hostCareer, hostEnd, guestEnd, ends, doors);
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

    // G62: on a far sortie the guest's plane and its host's copy stand in the guest's slot off the start at each release.
    // On a near one both wait out of play through the trapeze launch. They then join in the slot off each machine's captain.
    // Either way they stand clear of the captain and nothing touches.
    private static void SpawnClear(TestContext ctx, CareerSortieSpec seated, CareerDirector host, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        int wing = seated.Seats!.ToList().FindIndex(s => s.Guest == 1);
        var slot = InstantActionRuntime.WingmanSlotFor(wing - 1);
        bool near = host.Mooring.Trapeze != null;
        var start = host.Start.Position;
        // Both fly level towards the start at the launch speed, so the slot keeps its offset off the drop.
        Vector3 SlotOff(FlightController lead) => lead.WorldPosition + host.GuestSlot(wing) - host.Mooring.Trapeze!.GlobalPosition;

        var offStart = slot.Off(start, host.Start.Forward);
        var captain = hostEnd.Session.Rigs[0].Controller!;
        var own = guestEnd.Session.Rigs[0].Controller!;
        var copy = hostEnd.Session.SeatRigs[1].Controller!;
        var guestCareer = guestEnd.Session.Career!;
        float slack = near ? JoinSlackM : SlotSlackM;
        bool? ownHeld = null;
        bool? copyHeld = null;

        // Near: whether each plane stayed out of play, or in its director's wait, while that machine's captain hung.
        bool ownOut = true;
        bool copyOut = true;

        // Steps each plane has flown in play, read two on from a join. Moves, not released steps: a skip's handoff holds the world.
        // ⚠ A join reads the pose alone: this harness steps no scene tree, so a moved airframe body does not reach the physics space.
        int ownLive = 0;
        int copyLive = 0;
        var ownWas = own.WorldPosition;
        var copyWas = copy.WorldPosition;
        (Vector3 At, float Miss)? ownAt = null;
        (Vector3 At, float Miss)? copyAt = null;
        float apart = 0f;
        var touches = new List<string>();
        using (Log.PushConsoleSink(line =>
        {
            if (line.Contains("graze", StringComparison.Ordinal) || line.Contains("CRASH", StringComparison.Ordinal))
            {
                touches.Add(line);
            }
        }))
        {
            for (int i = 0; i < OpenerSteps + DropSteps && (copyAt == null || ownAt == null); i++)
            {
                FlyOnce(ends, doors);
                copyOut &= !host.Mooring.Hanging || copy.Inert || host.Waits(copy);
                ownOut &= !guestCareer.Mooring.Hanging || own.Inert || guestCareer.Waits(own);
                if (!hostEnd.Session.StartHeld)
                {
                    copyHeld ??= copy.Inert;
                    copyLive = copy.Inert || copy.Held || host.Waits(copy) ? 0 : copyLive + (copy.WorldPosition != copyWas ? 1 : 0);
                    copyWas = copy.WorldPosition;
                    if (copyAt == null && copyLive > (near ? 2 : 0))
                    {
                        var to = near ? SlotOff(captain) : offStart;
                        var stood = near ? copy.WorldPosition : Farther(copy, to);
                        copyAt = (stood, stood.DistanceTo(to));
                        apart = stood.DistanceTo(captain.WorldPosition);
                    }
                }

                if (!guestEnd.Session.StartHeld)
                {
                    ownHeld ??= own.Inert;
                    ownLive = own.Inert || own.Held || guestCareer.Waits(own) ? 0 : ownLive + (own.WorldPosition != ownWas ? 1 : 0);
                    ownWas = own.WorldPosition;
                    if (ownAt == null && ownLive > (near ? 2 : 0))
                    {
                        // Off the captain itself, which the guest's copy of it trails by the wire's delay.
                        var to = near ? SlotOff(captain) : offStart;
                        var stood = near ? own.WorldPosition : Farther(own, to);
                        ownAt = (stood, stood.DistanceTo(to));
                    }
                }
            }

            Fly(SpawnSteps, ends, doors);
        }

        static string Show((Vector3 At, float Miss)? v) => v is { } p ? Log.Format($"({p.At.X:0},{p.At.Y:0},{p.At.Z:0}) {p.Miss:0} m off") : "held";
        float fromStart = Math.Min(ownAt?.At.DistanceTo(start) ?? 0f, copyAt?.At.DistanceTo(start) ?? 0f);
        string where = near
            ? Log.Format($"wait out of play while the captain hangs on the trapeze (guest {ownOut}, host's copy {copyOut}), then join within {slack:0} m of wingman seat {wing}'s slot off the captain, at least {fromStart:0} m off the start,")
            : Log.Format($"stand in wingman seat {wing}'s slot {Log.Format($"({offStart.X:0},{offStart.Y:0},{offStart.Z:0})")} at the release,");
        ctx.Check((near ? ownOut && copyOut : ownHeld == false && copyHeld == false) && ownAt?.Miss < slack && copyAt?.Miss < slack && apart >= slot.MetresOut - slack
                  && (!near || fromStart > NearFromStartM),
            $"{host.Contract.Job}: the guest's plane and the host's copy, {(near ? "poses" : "poses and airframe bodies")}, {where} {apart:0} m off the captain (guest {Show(ownAt)}, host's copy {Show(copyAt)})");
        ctx.Check(touches.Count == 0 && !captain.Crashed && !own.Crashed && !copy.Crashed,
            $"{host.Contract.Job}: nothing touches in the first {SpawnSteps / 60} s ({string.Join(" | ", touches)})");
    }

    // Of a plane's pose and its airframe body's place in the physics space, the one farther from the slot.
    private static Vector3 Farther(FlightController plane, Vector3 slot)
    {
        var body = plane.Body is { } airframe
            ? PhysicsServer3D.BodyGetState(airframe.GetRid(), PhysicsServer3D.BodyState.Transform).AsTransform3D().Origin
            : plane.WorldPosition;
        return body.DistanceTo(slot) > plane.WorldPosition.DistanceTo(slot) ? body : plane.WorldPosition;
    }

    // The host's broadside engaged on its captain held in its starboard arc, where it runs out and holds its fire. The guest's machine stays
    // disengaged, so every gun it shows out is one its host's deploy word moved.
    private static void BroadsideFollowed(TestContext ctx, CareerDirector host, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        if (host.GangHull is not { } def || hostEnd.Session.ZeppelinHulls is not { } hostHulls || guestEnd.Session.ZeppelinHulls is not { } guestHulls
            || hostHulls.BroadsideOf(def.Node) is not { } broadside || hostHulls.MotionFor(def.Node) is not { } motion
            || hostEnd.Session.WorldRuntime is not { } hostWorld || guestEnd.Session.WorldRuntime is not { } guestWorld
            || hostWorld.FindNodes(def.Node).FirstOrDefault() is not { } hostHull || guestWorld.FindNodes(def.Node).FirstOrDefault() is not { } guestHull)
        {
            ctx.Check(false, $"both ends build the gang's Pandora with its broadside");
            return;
        }

        int cannons = def.LeftCannons.Count + def.RightCannons.Count;
        var before = CareerSuites.Broadside(guestWorld, guestHull, def);
        ctx.Check(before.Count == cannons && before.All(g => g.Stowed) && CareerSuites.Broadside(hostWorld, hostHull, def).All(g => g.Stowed),
            $"the patrol's Pandora stands stowed on both ends: the guest's {before.Count(g => g.Stowed)} of {cannons} cannons in");

        hostHulls.SetCannonsEngaged(def.Node, true, "the suite");
        var target = hostEnd.Session.Rigs[0].Controller!;
        var side = ZeppelinBroadside.SideNormal(motion.YawRad, motion.PitchRad, BroadsideSide.Right, broadside.RightSign);
        for (int i = 0; i < 60 * 15 && !broadside.Cannons.Any(c => c.State == ZeppelinCannonState.Ready); i++)
        {
            target.WarpTo(hostHull.GlobalPosition + (side * 350f), Mathf.RadToDeg(motion.YawRad), 40f);
            FlyOnce(ends, doors);
        }

        // The word lands a link's delay after the host's deploy. The flight step advances no world animation, so the
        // guest's world is stepped past the deploy's 4 s here, as its frame would.
        Fly(SettleSteps, ends, doors);
        for (int i = 0; i < 60 * 5; i++)
        {
            guestWorld.Advance(GameClock.FixedDt);
        }

        var starboard = def.RightCannons.Select(c => c.Node).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var guns = CareerSuites.Broadside(guestWorld, guestHull, def);
        ctx.Check(hostHulls.BroadsideShotsOf(def.Node) == 0 && guns.Where(g => starboard.Contains(g.Node)).All(g => g.Out) && guns.Where(g => !starboard.Contains(g.Node)).All(g => g.Stowed)
                && guestHulls.BroadsideOf(def.Node)?.CannonsEngaged == false && guestHulls.BroadsideShotsOf(def.Node) == 0,
            $"the host's broadside runs out, fires {hostHulls.BroadsideShotsOf(def.Node)} round(s) at a plane, and the guest's copy shows its starboard guns out ({string.Join(", ", guns.Where(g => starboard.Contains(g.Node)).Select(g => $"{g.Node} {(g.Out ? "out" : "in")} hatch {g.HatchDeg:0} deg"))}), port stowed ({guns.Count(g => !starboard.Contains(g.Node) && g.Stowed)}), firing {guestHulls.BroadsideShotsOf(def.Node)} of its own");
    }

    // A hull's turrets on both ends, awake on its side at one rate of fire and scatter. The bait, held over the top one by
    // the machine that flies it, draws their fire on both.
    private static void TurretsFollowed(TestContext ctx, string whose, string node, int team, FlightController bait, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        var own = Turrets(hostEnd.Session, node);
        var copy = Turrets(guestEnd.Session, node);
        string Show(List<TurretController> guns) =>
            $"{guns.Count(t => t.Activated && t.Team == team)} of {guns.Count} awake on team {team}, refire {string.Join("/", guns.Select(t => Log.Format($"{t.RefireWindow.Max:0.##}")).Distinct())} s, scatter {string.Join("/", guns.Select(t => Log.Format($"{t.ScatterDeg:0.##}")).Distinct())} deg";
        ctx.Check(own.Count > 0 && own.Count == copy.Count && own.Concat(copy).All(t => t.Activated && t.Team == team)
                && own.Zip(copy).All(p => p.First.RefireWindow == p.Second.RefireWindow && p.First.ScatterDeg == p.Second.ScatterDeg),
            $"{whose} {node}'s turrets stand alike on both ends (host {Show(own)} | guest {Show(copy)})");
        if (own.Count == 0)
        {
            return;
        }

        int hostFrom = own.Sum(t => t.ShotsFired);
        int guestFrom = copy.Sum(t => t.ShotsFired);
        var top = own.MaxBy(t => t.WorldPosition.Y)!;
        int steps = 0;
        for (; steps < TurretSteps && (own.Sum(t => t.ShotsFired) == hostFrom || copy.Sum(t => t.ShotsFired) == guestFrom); steps++)
        {
            bait.WarpTo(top.WorldPosition + (Vector3.Up * OverTurretM), 0f, 40f);
            FlyOnce(ends, doors);
        }

        ctx.Check(own.Sum(t => t.ShotsFired) > hostFrom && copy.Sum(t => t.ShotsFired) > guestFrom,
            $"{bait.Name} held {OverTurretM:0} m over the top one draws their fire on both ends (host {own.Sum(t => t.ShotsFired) - hostFrom} round(s), guest {copy.Sum(t => t.ShotsFired) - guestFrom}, {steps} step(s))");
    }

    // Volleys of a hull turret's round, struck by the claim, on two raiders of one airframe, the captain and the guest. One on
    // the guest's machine costs nothing anywhere. A raider struck on both ends then loses what one struck on the host alone does.
    private static void RoundsCountOnce(TestContext ctx, CareerDirector host, CareerDirector guest, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        var round = Turrets(hostEnd.Session, host.ClientHull!.Node)[0].Weapon;
        var enemies = host.Opposition.Enemies.Select((e, i) => (e.Aircraft, Copy: guest.Opposition.Enemies[i].Aircraft)).ToList();
        var pair = enemies.Skip(1).GroupBy(e => e.Aircraft.Stats?.NodeName).First(g => g.Count() > 1).Take(2).ToList();
        var captain = hostEnd.Session.Rigs[0].Controller!;
        var own = guestEnd.Session.Rigs[0].Controller!;
        var planes = new[] { pair[0].Aircraft, pair[1].Aircraft, captain, own, pair[0].Copy };

        // Nothing else fires: every other raider stands out of play, and these four hold far over the hull.
        foreach (var other in enemies.Select(e => e.Aircraft).Where(a => !planes.Contains(a)))
        {
            other.Inert = true;
        }

        for (int i = 0; i < 4; i++)
        {
            planes[i].Inert = false;
            planes[i].Held = true;
            planes[i].PlaceHeld(captain.WorldPosition + new Vector3(500f * i, 3000f, 0f), captain.WorldPosition + new Vector3(500f * i, 3000f, -100f));
        }

        Fly(SettleSteps, ends, doors);

        // Four seconds of it, since a human's warning shots absorb the first two.
        float[] Volley(params FlightController[] struck)
        {
            var before = planes.Select(NetZeppelinVersusSuites.Integrity).ToArray();
            for (int i = 0; i < 24; i++)
            {
                foreach (var plane in struck)
                {
                    plane.Body!.TakeProjectileHit(round, plane.WorldPosition, 0, ProjectilePool.NoShooter);
                }

                Fly(10, ends, doors);
            }

            Fly(SettleSteps, ends, doors);
            return planes.Select((p, i) => before[i] - NetZeppelinVersusSuites.Integrity(p)).ToArray();
        }

        static string Show(float[] lost) => string.Join(", ", lost.Select(l => Log.Format($"{l:0.##}")));
        var copies = Volley(pair[0].Copy, guestEnd.Session.SeatRigs[0].Controller!, own);
        ctx.Check(copies.All(l => l == 0f),
            $"24 {round.Id} rounds of the client's turret on the guest's copy of a raider and of the captain and on its own plane cost nothing (two raiders, captain, guest, the first raider's copy: {Show(copies)})");
        var both = Volley(pair[0].Aircraft, pair[0].Copy, pair[1].Aircraft, captain, hostEnd.Session.SeatRigs[1].Controller!, own);
        var (raiderOnBoth, raiderOnHost, captainLost, guestLost, raiderCopy) = (both[0], both[1], both[2], both[3], both[4]);
        ctx.Check(raiderOnBoth > 0f && Mathf.IsEqualApprox(raiderOnBoth, raiderOnHost, 0.01f) && Mathf.IsEqualApprox(raiderOnBoth, raiderCopy, 0.01f)
                  && captainLost > 0f && guestLost > 0f && guestLost < captainLost * 1.5f,
            $"the host's rounds count once: a raider struck on both ends loses what one struck on the host alone does, and the guest no more than half again what the captain does (two raiders, captain, guest, the first raider's copy: {Show(both)})");
    }

    // The host's hull brought down on its gas bags, which takes the turrets of each burnt section with it. The guest's copy
    // keeps the same ones awake.
    private static void DeadHullFollowed(TestContext ctx, string node, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        foreach (var bag in PartsOf(hostEnd.Session, node).Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            hostEnd.Session.WorldRuntime?.DamageAt(bag.Anchor, bag.MaxHealth * 10f);
        }

        Fly(60 * 5, ends, doors);
        static string Awake(GameSession session, string node) => string.Concat(Turrets(session, node).Select(t => t.Alive && t.Activated ? "1" : "0"));
        var (own, copy) = (Awake(hostEnd.Session, node), Awake(guestEnd.Session, node));
        ctx.Check(hostEnd.Session.ZeppelinHulls?.IsDead(node) == true && guestEnd.Session.ZeppelinHulls?.IsDead(node) == true && own == copy && own.Contains('0'),
            $"{node} brought down on the host is down on the guest, the same turrets left awake on it (host {own}, guest {copy})");
    }

    // The parts of the enemy's hulls one machine's target list holds.
    private static int Offered(Ends end)
    {
        var parts = new List<AimCandidate>();
        end.Session.ZeppelinHulls?.CollectTargetParts(parts);
        return parts.Count(p => p.Team == InstantActionRuntime.EnemyTeam);
    }

    private static List<TurretController> Turrets(GameSession session, string node) =>
        PartsOf(session, node).Where(p => p.Kind == HullPartKind.Turret).Select(p => p.Source).OfType<TurretController>().ToList();

    private static List<HullPart> PartsOf(GameSession session, string node)
    {
        var parts = new List<HullPart>();
        if (session.ZeppelinHulls is { } hulls)
        {
            hulls.CollectHullParts(Enumerable.Range(0, hulls.LiveCount).FirstOrDefault(i => hulls.NodeAt(i) == node, -1), parts);
        }

        return parts;
    }

    // Both ends stepped, each hull's own animations by hand as the engine's frames step them in play.
    private static void FlyHulls(int steps, Ends[] ends, NetPlayFeature[] doors, params ModelAnimations[] hulls)
    {
        for (int i = 0; i < steps; i++)
        {
            FlyOnce(ends, doors);
            foreach (var hull in hulls)
                hull.Step(GameClock.FixedDt);
        }
    }

    // The host's hooks on its client, Chicago, open its cargo bay doors and shut them; the host's word moves the guest's copy.
    private static void DoorsFollowed(TestContext ctx, CareerDirector host, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        string? node = host.ClientHull?.Node;
        if (node == null || hostEnd.Session.ZeppelinHulls is not { } hulls || hostEnd.Session.WorldRuntime is not { } world
            || world.FindNodes(node).FirstOrDefault() is not { } hostHull || guestEnd.Session.WorldRuntime?.FindNodes(node).FirstOrDefault() is not { } guestHull
            || ModelAnimations.Of(hostHull) is not { } own || ModelAnimations.Of(guestHull) is not { } copy || ZeppelinHooks.Of(hostHull, world, hulls) is not { } hooks
            || own.LengthOf(ZeppelinHooks.Doors) is not { } length)
        {
            ctx.Check(false, $"the client {node} is built on both ends with its cargo bay doors");
            return;
        }

        int steps = (int)(length / GameClock.FixedDt) + SettleSteps;
        bool shut = copy.Off(ZeppelinHooks.Doors, backward: true) < PartSlackM;
        hooks.Hang(true);
        FlyHulls(steps, ends, doors, own, copy);
        float open = copy.Off(ZeppelinHooks.Doors);
        hooks.Hang(false);
        FlyHulls(steps, ends, doors, own, copy);
        float closed = copy.Off(ZeppelinHooks.Doors, backward: true);
        ctx.Check(shut && open < PartSlackM && closed < PartSlackM && own.Off(ZeppelinHooks.Doors, backward: true) < PartSlackM,
            $"{node}'s cargo bay doors, opened and shut by the host, open on the guest ({open:0.000} off open) and shut again ({closed:0.000} off shut), shut before ({shut})");
    }

    // A zeppelin class as an assault's target on both ends, in one animation order. The host's battery deploy and trapeze
    // swing show on the guest over their own time, and no hangar bay launches on either end.
    private static void ClassFollowed(TestContext ctx, CareerDirector host, CareerDirector guest, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        if (host.EnemyHull is not { } def || guest.EnemyHull?.Node != def.Node || !ZeppelinCatalogue.Shipped.Classes.TryGetValue(def.Node, out var cls)
            || hostEnd.Session.ZeppelinHulls is not { } hulls || guestEnd.Session.ZeppelinHulls is not { } guestHulls
            || hulls.BroadsideOf(def.Node) is not { } broadside || hulls.MotionFor(def.Node) is not { } motion
            || hostEnd.Session.WorldRuntime?.FindNodes(def.Node).FirstOrDefault() is not { } hostHull
            || guestEnd.Session.WorldRuntime?.FindNodes(def.Node).FirstOrDefault() is not { } guestHull
            || ModelAnimations.Of(hostHull) is not { } own || ModelAnimations.Of(guestHull) is not { } copy)
        {
            ctx.Check(false, $"host and guest fly one zeppelin class as the assault's target, with its broadside and animations (host {host.EnemyHull?.Node}, guest {guest.EnemyHull?.Node})");
            return;
        }

        ctx.Check(own.Names.SequenceEqual(copy.Names) && own.Names.Any(),
            $"host and guest fly the class {def.Node} with its animations in one order ([{string.Join(", ", own.Names)}] | [{string.Join(", ", copy.Names)}])");
        var captain = hostEnd.Session.Rigs[0].Controller!;
        foreach (var escort in host.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert))
            escort.DebugForceCrash(captain.PlayerIndex);

        var pilot = guestEnd.Session.Rigs[0].Controller!;
        TurretsFollowed(ctx, "the prize", def.Node, InstantActionRuntime.EnemyTeam, pilot, hostEnd, guestEnd, ends, doors);

        // The battery: the captain held off the hull's starboard flank inside its range until the host deploys a flank.
        float range = (def.CannonFireRange ?? 0f) * 0.5f;
        for (int i = 0; i < 60 * 15 && broadside.Cannons.All(c => c.State == ZeppelinCannonState.Stowed); i++)
        {
            var side = ZeppelinBroadside.SideNormal(motion.YawRad, motion.PitchRad, BroadsideSide.Right, broadside.RightSign);
            captain.WarpTo(hostHull.GlobalPosition + (side * range), Mathf.RadToDeg(motion.YawRad), 40f);
            FlyHulls(1, ends, doors, own, copy);
        }

        var deployed = broadside.Cannons.Where(c => c.State != ZeppelinCannonState.Stowed).Select(c => c.Record.DeployAnim).ToHashSet();
        var stowed = broadside.Cannons.Select(c => c.Record.DeployAnim).Where(a => !deployed.Contains(a)).ToHashSet();
        captain.WarpTo(hostHull.GlobalPosition + new Vector3(0f, 0f, 3000f), 0f, 40f);
        captain.Held = true;
        FlyHulls((int)((own.LengthOf(deployed.FirstOrDefault() ?? string.Empty) ?? 0f) / GameClock.FixedDt) + SettleSteps, ends, doors, own, copy);
        ctx.Check(deployed.Count > 0 && deployed.All(a => copy.Off(a) < PartSlackM && own.Off(a) < PartSlackM) && stowed.All(a => copy.Off(a, backward: true) < PartSlackM)
                && guestHulls.BroadsideShotsOf(def.Node) == 0,
            $"the battery the host deploys stands deployed on the guest ([{string.Join(", ", deployed.Select(a => Log.Format($"{a} {copy.Off(a):0.000} off")))}]), the other stowed ([{string.Join(", ", stowed)}]), the guest firing nothing");

        // The trapeze: the hull struck with the captain held 3000 m off, so the strike alone swings it out and it boards nothing.
        // Stepped one at a time, so the crane still stands stowed on the step the hull strikes.
        KillEngines(hostEnd.Session, def.Node, captain);
        for (int i = 0; i < GoalRounds * SettleSteps && !host.Site.Surrendered; i++)
            FlyHulls(1, ends, doors, own, copy);
        if (!host.Site.Surrendered || host.Site.Hooks is not { } hooks || host.Site.Hook is not { Animation: { } crane } hook
            || guest.Site.Hook?.Point is not { } guestPoint || copy.LengthOf(crane) is not { } swing)
        {
            ctx.Check(false, $"{def.Node} strikes its colours on the host and shows a crane on both ends ({host.Site.Surrendered}, {host.Site.Hook?.Kind}, guest {guest.Site.Hook?.Kind})");
            return;
        }

        var rest = guestHull.ToLocal(guestPoint.GlobalPosition);
        bool wasStowed = copy.Off(crane) < PartSlackM;
        var path = new List<float>();
        for (int i = 0; i < 60 * 10 && (!hooks.Ready(hook) || !copy.Finished(crane) || path.Count < (swing / GameClock.FixedDt) + SettleSteps); i++)
        {
            FlyHulls(1, ends, doors, own, copy);
            path.Add(guestHull.ToLocal(guestPoint.GlobalPosition).DistanceTo(rest));
        }

        float moving = path.Zip(path.Skip(1)).Count(p => p.Second > p.First + 0.001f) * GameClock.FixedDt;
        float apart = guestHull.ToLocal(guestPoint.GlobalPosition).DistanceTo(hostHull.ToLocal(hook.Point.GlobalPosition));
        ctx.Check(wasStowed && hooks.Ready(hook) && host.Site.Capture == null && path.Max() > 5f && moving >= swing * 0.8f && apart < PartSlackM,
            $"the {hook.Kind} crane the host swings out on the strike, the captain 3000 m off, swings out on the guest from stowed ({wasStowed}) over {moving:0.0} s of its {swing:0.0} s swing, its hook point moving {path.Max():0.0} m to {apart:0.000} m off the host's, nothing boarded ({host.Site.Capture != null})");

        // Struck, the prize's turrets hold their fire on both ends at the plane they fired at. Neither machine offers its parts
        // as targets until it is boarded.
        var guns = Turrets(hostEnd.Session, def.Node).Concat(Turrets(guestEnd.Session, def.Node)).ToList();
        var top = guns.Where(t => t.Alive).MaxBy(t => t.WorldPosition.Y)!;
        int fired = guns.Sum(t => t.ShotsFired);
        for (int i = 0; i < 60 * 5; i++)
        {
            pilot.WarpTo(top.WorldPosition + (Vector3.Up * OverTurretM), 0f, 40f);
            FlyOnce(ends, doors);
        }

        var (hostOffered, guestOffered) = (Offered(hostEnd), Offered(guestEnd));
        guest.Site.Follow(struck: true, boarded: true, guest.Site.Reached);
        ctx.Check(fired > 0 && guns.All(t => !t.Activated) && guns.Sum(t => t.ShotsFired) == fired && hostOffered == 0 && guestOffered == 0 && Offered(guestEnd) > 0,
            $"struck, {def.Node}'s turrets sleep on both ends ({guns.Count(t => t.Activated)} of {guns.Count} awake) and fire {guns.Sum(t => t.ShotsFired) - fired} round(s) at the guest over them; it offers {hostOffered} part(s) on the host and {guestOffered} on the guest, {Offered(guestEnd)} once told it is boarded");

        // The bays: a career job runs no generator at the hull, so neither end launches or spends any of its reserve.
        var bays = own.Names.Where(n => n.StartsWith("open_hangar", StringComparison.Ordinal)).ToList();
        ctx.Check(cls.Hangars > 0 && bays.Count == cls.Hangars && hostEnd.Session.Generators?.ReserveOf(def.Node) == null && guestEnd.Session.Generators?.ReserveOf(def.Node) == null
                && (guestEnd.Session.Generators?.RefusedLaunches ?? 0) == 0 && bays.All(b => own.Off(b, backward: true) < PartSlackM && copy.Off(b, backward: true) < PartSlackM),
            $"{def.Node}'s {cls.Hangars} hangar bay(s) [{string.Join(", ", bays)}] launch nothing on either end: no generator or reserve at the hull (host {hostEnd.Session.Generators?.ReserveOf(def.Node) != null}, guest {guestEnd.Session.Generators?.ReserveOf(def.Node) != null}), the doors shut on both");
    }

    // A co-op duel's start on both ends: the guest flies the wingman's seat and no AI wingman does. The contract's ace and the
    // guest's own stand head-on DuelDistance ahead of their humans, and every plane flies guns only. Null when they do not spawn.
    private static (FlightController HostAce, FlightController GuestAce)? DuelSpawns(TestContext ctx, CareerDirector host, CareerDirector guest, Ends hostEnd, Ends guestEnd)
    {
        ctx.Check(Fingerprint(host.Mission) == Fingerprint(guest.Mission) && host.Mission.Zeppelin == null,
            $"the guest generates the host's duel from the sortie alone ({Fingerprint(host.Mission)})");
        ctx.Check(host.Contract.Job == JobType.Duel && host.Mission.WingmanSeats == 1 && host.GangFlight.Wingmen.Count == 0 && guest.GangFlight.Wingmen.Count == 0,
            $"the duel seats the guest in its one wingman's seat and neither end spawns an AI wingman ({host.Mission.WingmanSeats} seat(s))");
        var aces = host.Opposition.Enemies.Where(e => e.Flight.Ace).ToList();
        var contractAce = aces.FirstOrDefault(e => e.Flight.GuestAce < 0);
        var guestAce = aces.FirstOrDefault(e => e.Flight.GuestAce == 0);
        int guestSide = guest.Opposition.Enemies.Count(e => e.Flight.Ace);
        if (aces.Count != 2 || host.Opposition.Enemies.Count != 2 || guestSide != 2 || contractAce.Aircraft == null || guestAce.Aircraft == null)
        {
            ctx.Check(false, $"both ends spawn one ace per human ({aces.Count} on the host of {host.Opposition.Enemies.Count} enemies, {guestSide} on the guest)");
            return null;
        }

        var start = host.Start;
        var slot = InstantActionRuntime.WingmanSlotFor(0);
        var slotAt = slot.Off(start.Position, start.Forward);
        float captainTo = start.Position.DistanceTo(contractAce.Flight.Position);
        float guestTo = slotAt.DistanceTo(guestAce.Flight.Position);
        bool headOn = new Flight.Modes.SpawnPoint(guestAce.Flight.Position, guestAce.Flight.HeadingDeg).Forward.Dot((slotAt - guestAce.Flight.Position).Normalized()) > 0.999f;
        float distance = CareerTunes.Default.Contracts.DuelDistance;
        ctx.Check(Mathf.Abs(captainTo - distance) < 1f && Mathf.Abs(guestTo - distance) < 1f && headOn
                && host.Mission.GuestAces.Count == 1 && host.Mission.GuestAces[0].Name != host.Mission.Ace?.Name,
            $"the contract's ace {host.Mission.Ace?.Name} starts {captainTo:0} m ahead of the captain, the guest's {host.Mission.GuestAces.FirstOrDefault()?.Name} {guestTo:0} m ahead of its slot, head-on");
        var planes = new[] { contractAce.Aircraft, guestAce.Aircraft, guestEnd.Session.Rigs[0].Controller, hostEnd.Session.Rigs[0].Controller };
        ctx.Check(planes.All(p => p?.Weapons.Loadout is { } load && load.Guns.Count > 0 && load.Hardpoints.All(h => h.Ammo == 0)),
            $"both aces, the guest and the captain fly guns only ({string.Join(", ", planes.Select(p => p?.Weapons.Loadout?.Hardpoints.Sum(h => h.Ammo)))} rockets)");
        return (contractAce.Aircraft, guestAce.Aircraft);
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

    // An exhibition's danger zones flown reach the guest by the host's word, whichever they are. The patrol borrows a show for it.
    private static void ZonesFollowed(TestContext ctx, CareerDirector host, CareerDirector guest, Ends[] ends, NetPlayFeature[] doors)
    {
        ExhibitionShow Show() => new(StuntMission.Load(ctx.ChapterGamez(Hawaii)!, ctx.MissionZrdr(Hawaii, CareerDirector.HostMission), ctx.Data.Messages)!);
        (host.Site.Show, guest.Site.Show) = (Show(), Show());
        host.Site.FollowShow(0b1010);
        Fly(SettleSteps, ends, doors);
        ctx.Check(guest.Site.Show!.Flown == 0b1010 && guest.Ending == null, $"the guest holds the host's zones flown, the second and the fourth ({guest.Site.Show.Flown:x})");
        (host.Site.Show, guest.Site.Show) = (null, null);
    }

    // Each end's pause charts its own plane and the other human's, and follows both, as neither pause stops the world.
    private static void PausedOnTheChart(TestContext ctx, Ends hostEnd, Ends guestEnd, Ends[] ends, NetPlayFeature[] doors)
    {
        foreach (var (who, end, own) in new[] { ("the host's pause", hostEnd, 0), ("the guest's pause", guestEnd, 1) })
        {
            var mine = end.Session.SeatRigs[own].Controller!;
            var other = end.Session.SeatRigs[1 - own].Controller!;
            end.Session.Pause!.TryToggle(0);
            CareerSuites.CheckChart(ctx, end.Session, who, mine, other);
            // This harness steps no scene tree, so the host's own node stands while its sim flies; the other plane's node moves on both ends.
            var from = other.GlobalPosition;
            Fly(30, ends, doors);
            end.Session.Boards!.PauseSheetBoard!._Process(1.0);
            ctx.Check(other.GlobalPosition.DistanceTo(from) > 5f, $"{who} leaves its world running ({other.GlobalPosition.DistanceTo(from):0} m flown)");
            CareerSuites.CheckChart(ctx, end.Session, who + ", half a second on,", mine, other);
            end.Session.Pause.ForceResume();
        }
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
        FreeCamera(ctx, host, guest, hostEnd, guestEnd, relaunched, rebuilt, ends, doors);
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
        int? pilot = seated.Seats[1].Pilot?.Id;
        ctx.Check(first is { Injury: null, Crashed: true, Kills: 0 } && pilot != null && first.Pilot == pilot && first.ZoneDamage.SequenceEqual(zones) && zones.Sum() > 0,
            $"the host's result carries the guest's first plane for the pilot it took over, no injury, crashed, with the guest's damage ([{string.Join(",", first?.ZoneDamage ?? Array.Empty<int>())}] of [{string.Join(",", zones)}])");
        ctx.Check(first != null && rounds > 0 && first.RoundsFired.Values.Sum() == rounds,
            $"and its spent rounds, {first?.RoundsFired.Values.Sum()} of the {rounds} the guest's own machine counted");
        ctx.Check(second is { Injury: null, Crashed: true, Kills: 1, Guest: 1 } && second.Pilot == pilot && first is { Guest: 1 } && result!.Planes.Count == 3
                  && result.Planes[0] is { Plane: 0, Crashed: true } && result.Planes[0].Pilot == seated.Seats[0].Pilot?.Id,
            $"and the guest's spare with its kill and no injury, both rows naming the guest (C23), beside the captain's own row ({result?.Planes.Count} row(s))");
        ctx.Note($"guest fold: zones [{string.Join(",", zones)}], rounds {rounds}, spare kills {second?.Kills}");
    }

    // #480: the guest down with its relaunch spent watches the captain. The move keys fly a free camera off it, and
    // the target key locks back on. Its machine sends what it sends idle as long, and neither sortie moves.
    private static void FreeCamera(TestContext ctx, CareerDirector host, CareerDirector guest, Ends hostEnd, Ends guestEnd,
        FlightController wreck, FlightController copy, Ends[] ends, NetPlayFeature[] doors)
    {
        var watchers = guestEnd.Session.SpectatorCameras;
        var watcher = watchers.FirstOrDefault();
        var captainCopy = guestEnd.Session.SeatRigs[0].Controller;
        ctx.Check(watchers.Count == 1 && wreck.Spectating && watcher?.Follow != null && ReferenceEquals(watcher.Follow, captainCopy)
                  && hostEnd.Session.SpectatorCameras.Count == 0 && !copy.Spectating,
            $"the guest's last down hands its pane to a spectator following its copy of the captain, and nothing on the host ({watchers.Count} on the guest, {hostEnd.Session.SpectatorCameras.Count} on the host, following {watcher?.Follow?.Name} from {watcher?.Camera.GlobalPosition.DistanceTo(captainCopy?.GlobalPosition ?? Vector3.Zero):0} m)");
        if (watcher == null || guestEnd.Session.Wire.Link is not { } link)
        {
            return;
        }

        // The spare's launch film handed the captain back flying; held again, it stays up for the camera to come back to.
        hostEnd.Session.Rigs[0].Controller!.Held = true;
        var keys = new HeldKeys();
        watcher.KeysForTest = keys;
        Shoot(ctx, guestEnd, "following");
        string Sortie() => $"host ending {host.Ending}, guest ending {guest.Ending}, "
            + $"host's row {(Report(host, 2) is { } r ? $"{r.Kills} kill(s), crashed {r.Crashed}, [{string.Join(",", r.ZoneDamage)}]" : "none")}, "
            + $"guest's words {string.Join(",", guest.GangFlight.ReportWords().Select(w => $"{w.Key}={w.Value}"))}, "
            + $"enemies up {host.Opposition.Enemies.Count(e => e.Aircraft.InPlay)}/{guest.Opposition.Enemies.Count(e => e.Aircraft.InPlay)}, "
            + $"wreck {wreck.Crashed}/{wreck.ControlHold}, host's copy {copy.Crashed}, captain {hostEnd.Session.Rigs[0].Controller?.Crashed}/{captainCopy?.Crashed}"; int Watch(int steps)
        {
            int sent = link.Sent;
            for (int i = 0; i < steps; i++)
            {
                FlyOnce(ends, doors);
                watcher._Process(GameClock.FixedDt);
            }

            return link.Sent - sent;
        }

        // The control: two idle seconds of watching, then two with the back and up keys held, which keeps the captain in view.
        int idle = Watch(BurstSteps * 2);
        string before = Sortie();
        var from = watcher.Camera.GlobalPosition;
        keys.Down.Add((int)Key.S);
        keys.Down.Add((int)Key.E);
        int moving = Watch(BurstSteps * 2);
        keys.Down.Clear();
        float moved = watcher.Camera.GlobalPosition.DistanceTo(from);
        ctx.Check(watcher.Follow == null && moved > MovedM * 20f,
            $"the move keys free the camera, which flies {moved:0} m off the captain in two seconds (following {watcher.Follow?.Name ?? "nothing"})");
        Shoot(ctx, guestEnd, "free");
        string after = Sortie();
        ctx.Check(before == after && moving == idle,
            $"the free camera changes nothing in the sortie on either machine and sends nothing: {moving} payload(s) sent moving, {idle} idle ({before} | {after})");

        watcher.PressLockForTest();
        Watch(SettleSteps);
        var eye = watcher.Camera.GlobalTransform;
        float off = watcher.Follow is { } locked ? Mathf.RadToDeg((-eye.Basis.Z).AngleTo(locked.GlobalPosition - eye.Origin)) : 180f;
        ctx.Check(watcher.Follow is FlightController { Crashed: false } && off < 1f,
            $"the target key locks the camera back onto a plane still up, {watcher.Follow?.Name}, held centred ({off:0.0} deg off, crashed {(watcher.Follow as FlightController)?.Crashed})");
        Shoot(ctx, guestEnd, "relocked");
        ctx.Note($"guest's free camera: flew {moved:0} m, sent {moving} payload(s) moving and {idle} idle, relocked on {watcher.Follow?.Name}");
    }

    // The guest's own pane, drawn once into a PNG for the user. Headless draws nothing, and writes nothing.
    private static void Shoot(TestContext ctx, Ends end, string name)
    {
        CareerSuites.Settle(end.Pane);
        end.Pane.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        RenderingServer.ForceDraw();
        RenderingServer.ForceDraw();
        var image = end.Pane.GetTexture()?.GetImage();
        end.Pane.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        if (image == null || image.IsEmpty())
        {
            return;
        }

        string png = System.IO.Path.Combine(ctx.ScratchDir, "net-coop-career", $"guest-{name}.png");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(png)!);
        image.SavePng(png);
        ctx.Note($"the downed guest's camera, {name}: {png}");
    }

    // The objective markers on a plane's target cycles, by site and place.
    private static List<(string Node, Vector3 At)> Marks(FlightController plane)
    {
        var feed = new List<AimCandidate>();
        plane.Targeting.Objectives?.Invoke(feed);
        return feed.Select(c => c.Source).OfType<ObjectiveSite>().Select(s => (s.Node, s.Position))
            .OrderBy(m => m.Node, StringComparer.Ordinal).ThenBy(m => m.Position.X).ToList();
    }

    // Every pooled engine of the host's prize dead, which strikes its colours once its escort is down.
    private static void KillEngines(GameSession session, string node, FlightController captain)
    {
        foreach (var engine in PartsOf(session, node).Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            session.WorldRuntime?.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }
    }

    // The guest flies its spare with the spare's wear beside the gang's wingman. Its damage and rounds reach the host's
    // ending, which the career lands in its hangar.
    private static void LegendsGuest(TestContext ctx, CareerState gang, CareerSortieSpec seated, Ends hostEnd, Ends guestEnd,
        LegendsFlight hostLegends, LegendsFlight guestLegends, Ends[] ends, NetPlayFeature[] doors)
    {
        var spare = seated.Seats![2];
        string node = StockAirframes.Node(spare.Build.Airframe);
        var own = guestEnd.Session.Rigs[0].Controller;
        var copy = hostEnd.Session.SeatRigs.ElementAtOrDefault(1)?.Controller;
        var captain = hostEnd.Session.Rigs[0].Controller;
        ctx.Check(spare is { Guest: 1, Pilot: null } && own?.Stats?.NodeName == node && copy?.Stats?.NodeName == node && copy.RemoteOwned
                  && ReferenceEquals(hostLegends.Aircraft[2], copy) && ReferenceEquals(guestLegends.Aircraft[2], own) && guestLegends.Aircraft[0] == null,
            $"the guest flies the gang's spare {node} and the host's Legends seats a copy of it ({own?.Stats?.NodeName}, {copy?.Stats?.NodeName})");
        if (own?.Damage?.Parts.GetValueOrDefault("nose") is not { } nose || copy == null || captain == null)
        {
            return;
        }

        ctx.Check(own.Weapons.Loadout?.Hardpoints.Sum(h => h.Ammo) > 0,
            $"the guest's spare carries its picked rack ({own.Weapons.Loadout?.Hardpoints.Sum(h => h.Ammo)} rocket(s))");
        int worn = (int)MathF.Round(nose.Def.MaxArmor - nose.Armor);
        ctx.Check(worn == spare.ZoneDamage[(int)ArmourZone.Nose] && worn > 0,
            $"the guest's spare carries its stored nose wear ({worn} of {spare.ZoneDamage[(int)ArmourZone.Nose]})");
        var hostCampaign = hostEnd.Session.Campaign!;
        var guestCampaign = guestEnd.Session.Campaign!;
        ctx.Check(hostCampaign.WingmanSeat is { Plane: 1 } && guestCampaign.WingmanSeat is { Plane: 1 } && hostCampaign.WingmanNode == guestCampaign.WingmanNode
                  && hostLegends.Aircraft[1] is { } wingman && ReferenceEquals(wingman, hostCampaign.Roster.GetValueOrDefault(CampaignDirector.WingmanName)),
            $"both ends fly the mission's wingman block in the gang's second plane ({hostCampaign.WingmanNode}, {guestCampaign.WingmanNode})");

        // The guest's hit and burst, held still so the mission's own fire decides nothing.
        captain.Held = true;
        own.Held = true;
        float before = nose.Armor;
        int loaded = own.Weapons.Loadout?.Guns.Sum(g => g.Ammo) ?? 0;
        own.Damage.Apply("nose", 0f, NoseArmourLost);
        own.Weapons.AutoFire = true;
        Fly(BurstSteps, ends, doors);
        own.Weapons.AutoFire = false;
        Fly(ReportSteps, ends, doors);
        int lost = (int)MathF.Round(before - nose.Armor);
        int fired = loaded - (own.Weapons.Loadout?.Guns.Sum(g => g.Ammo) ?? 0);

        int planeNose = gang.Planes[2].ZoneDamage(ArmourZone.Nose);
        ctx.Check(hostCampaign.Graph!.NotifyDockingComplete(), $"the host's docking win lands");
        for (int i = 0; i < EndSteps && hostLegends.Ended == null; i++)
        {
            FlyOnce(ends, doors);
        }

        var result = hostLegends.Ended?.Result;
        var row = result?.Planes.FirstOrDefault(p => p.Plane == spare.Plane);
        ctx.Check(result is { PrimaryMet: true } && result.Planes.Select(p => p.Plane).SequenceEqual(new[] { 0, 1, 2 }) && guestLegends.Ended == null,
            $"the host's docking win ends the mission met with rows for planes {string.Join(", ", result?.Planes.Select(p => p.Plane) ?? Array.Empty<int>())}, the guest raising none");
        ctx.Check(row is { Pilot: null, Injury: null, Crashed: false, Kills: 0 } && lost > 0 && row.ZoneDamage[(int)ArmourZone.Nose] == lost
                  && row.ZoneDamage.Where((_, z) => z != (int)ArmourZone.Nose).All(z => z == 0),
            $"the spare's row carries the guest's damage with no pilot ([{string.Join(",", row?.ZoneDamage ?? Array.Empty<int>())}], nose {lost} lost on the guest)");
        ctx.Check(fired > 0 && row!.RoundsFired.Values.Sum() == fired,
            $"and its spent rounds, {row?.RoundsFired.Values.Sum()} of the {fired} the guest's own machine fired");
        var applied = result == null ? null : gang.CompleteLegendsMission(result.PrimaryMet, result.Objectives, result);
        ctx.Check(applied is { Fee: > 0 } && gang.Planes[2].ZoneDamage(ArmourZone.Nose) > planeNose,
            $"the career pays the fee and the spare's nose wear grows in the hangar ({planeNose} to {gang.Planes[2].ZoneDamage(ArmourZone.Nose)})");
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

    private static IEnumerable<Node> Under(Node root) =>
        new[] { root }.Concat(root.GetChildren().SelectMany(Under));

    // The keys a suite holds down on one camera's keyboard half, and nothing else.
    private sealed class HeldKeys : Bindings.IDeviceState
    {
        public HashSet<int> Down { get; } = new();

        public bool IsKeyDown(Bindings.DeviceId device, int keyCode) => device == Bindings.DeviceId.Keyboard && Down.Contains(keyCode);

        public bool IsButtonDown(Bindings.DeviceId device, int button) => false;

        public bool IsMouseButtonDown(Bindings.DeviceId device, int button) => false;

        public float AxisValue(Bindings.DeviceId device, int axis) => 0f;

        public Bindings.HatDirection HatState(Bindings.DeviceId device, int hat) => Bindings.HatDirection.None;
    }
}
