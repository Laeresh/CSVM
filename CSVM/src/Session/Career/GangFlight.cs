using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Ai;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A career sortie's gang in the air, which <see cref="CareerDirector"/> composes as <c>director.GangFlight</c>. It holds
/// the captain's and the wingmen's planes with their damage, stock and kills, and it carries the captain's orders and
/// the traitor. The director calls its steps in its <c>Step</c>'s order and keeps the relaunch's glue.
/// </summary>
internal sealed class GangFlight
{
    /// <summary>A guest report word's key for the parts hit; keys 0 to 3 are each zone's armour lost, in ArmourZone order.</summary>
    internal const int PartsKey = 4;

    /// <summary>A guest report word's key for the crash, its value 1 once downed.</summary>
    internal const int CrashedKey = 5;

    /// <summary>The first gun group's key for the rounds it fired, the groups following in the loadout's order.</summary>
    internal const int GunKey = 16;

    /// <summary>The first pylon's key for the rockets it fired, the pylons following in the loadout's order.</summary>
    internal const int PylonKey = 64;

    // The damage ledger's zone names, in ArmourZone order.
    private static readonly string[] ZoneNames = { "nose", "tail", "leftwing", "rightwing" };

    private readonly CareerDirector _director;
    private readonly WorldSpec _worldSpec;
    private readonly ProbeSpec _probes;
    private readonly Func<float> _elapsed;
    private readonly Action<string, HudMessages.Side> _post;
    private readonly Func<IReadOnlyList<PlayerRig>> _rigs;
    private readonly List<GangPlane> _gang = new();

    // The AI wingmen in the order FlightOrders indexes them, and their standing orders.
    private readonly List<GangPlane> _wingmen = new();
    private readonly FlightOrders _orders = new(CareerTunes.Default);

    // B18: whether the captain has a kill with guns, and one with rockets, for the weapon-kill bonus.
    private bool _gunKill;
    private bool _rocketKill;

    // The plane the captain flies now.
    private GangPlane? _captainPlane;

    // The wingman turning traitor once its warning is posted, and whether it has turned.
    private GangPlane? _traitor;
    private bool _turned;

    /// <summary>The gang of <paramref name="director"/>'s sortie. It reads the director's mission, job flags, ending,
    /// relaunch, site and opposition. The constructor gives the sortie's clock, the HUD post and the session's rigs.</summary>
    internal GangFlight(CareerDirector director, WorldSpec worldSpec, ProbeSpec probes, Func<float> elapsed, Action<string, HudMessages.Side> post, Func<IReadOnlyList<PlayerRig>> rigs)
    {
        _director = director;
        _worldSpec = worldSpec;
        _probes = probes;
        _elapsed = elapsed;
        _post = post;
        _rigs = rigs;
    }

    /// <summary>Every seated gang plane with its aircraft, the captain first. Read by the suites.</summary>
    internal IReadOnlyList<(CareerSeatSpec Seat, FlightController Aircraft)> Gang =>
        _gang.Select(g => (g.Seat, g.Aircraft)).ToList();

    /// <summary>The AI wingmen's standing orders, indexed in <see cref="Gang"/>'s order after the
    /// captain. Read by the suites.</summary>
    internal FlightOrders Orders => _orders;

    /// <summary>The wingman turning traitor once its warning is posted, null before it or with none. Read by the suites.</summary>
    internal FlightController? Turncoat => _traitor?.Aircraft;

    /// <summary>The gang's aircraft still flown, a settled wreck's left out: the relaunch's swap frees it.</summary>
    internal IEnumerable<FlightController> Flying => _gang.Where(g => !g.IsSettled).Select(g => g.Aircraft);

    /// <summary>The AI wingmen's aircraft in their order.</summary>
    internal List<FlightController> Wingmen => _wingmen.Select(w => w.Aircraft).ToList();

    /// <summary>Whether the captain has a kill with guns, for the weapon-kill bonus (B18).</summary>
    internal bool GunKill => _gunKill;

    /// <summary>Whether the captain has a kill with rockets, for the weapon-kill bonus (B18).</summary>
    internal bool RocketKill => _rocketKill;

    /// <summary>The injury the captain's plane rolled at its crash, null before one or with no captain.</summary>
    internal InjuryOutcome? CaptainInjury => _captainPlane?.Injury;

    /// <summary>The turned traitor's crew id, null when none turned.</summary>
    internal int? TurnedPilot => _turned ? _traitor!.Seat.Pilot?.Id : null;

    private IReadOnlyList<PlayerRig> Rigs => _rigs();

    private IReadOnlyList<CareerSeatSpec> Seats => _worldSpec.CareerSortie?.Seats ?? Array.Empty<CareerSeatSpec>();

    /// <summary>A co-op guest's report as the host folds it into the gang's, on its seat's plane. The pilot the guest took
    /// over earns the experience, and <see cref="PlaneReport.Guest"/> spares them the crash's injury. The armour, parts, crash and stock are the guest's own <paramref name="words"/>, each gun
    /// group and pylon named by its weapon in the plane's loadout order. The kills are the host's count.</summary>
    internal static PlaneReport GuestReport(CareerSeatSpec seat, IReadOnlyDictionary<int, float> words, int kills, bool downed,
        IReadOnlyList<string> guns, IReadOnlyList<string> pylons)
    {
        int Word(int key) => words.TryGetValue(key, out float value) ? (int)MathF.Round(value) : 0;
        var rounds = new Dictionary<AmmoLine, int>();
        for (int i = 0; i < guns.Count; i++)
        {
            if (Word(GunKey + i) is > 0 and var fired && AmmoLine.OfWeapon(guns[i]) is { } line)
            {
                rounds[line] = rounds.GetValueOrDefault(line) + fired;
            }
        }

        var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < pylons.Count; i++)
        {
            if (Word(PylonKey + i) is > 0 and var fired)
            {
                rockets[pylons[i]] = rockets.GetValueOrDefault(pylons[i]) + fired;
            }
        }

        return new PlaneReport
        {
            Plane = seat.Plane,
            Pilot = seat.Pilot?.Id,
            Guest = seat.Guest,
            ZoneDamage = Enumerable.Range(0, ZoneNames.Length).Select(Word).ToArray(),
            PartsHit = (PlaneParts)Word(PartsKey),
            Crashed = downed || Word(CrashedKey) > 0,
            Kills = kills,
            RoundsFired = rounds,
            RocketsFired = rockets,
        };
    }

    /// <summary>Whether Attack my target may hand the captain's selection <paramref name="current"/> to the wingmen: an
    /// Enemy-cycle target hostile to <paramref name="ownTeam"/>. That cycle is the Enemy/Objective one. A ground defence's
    /// own dumps and a defended hull stand on it on the gang's team; no order sets the wingmen on them.</summary>
    internal static bool Orderable(in TargetRef current, int ownTeam) =>
        current.Class == TargetClass.Enemy && AimAssist.Hostile(ownTeam, current.Team);

    /// <summary>Which zone a muzzle sits in, off its distance from the centreline; negative x is port.</summary>
    internal static string ZoneOfMuzzle(float x) =>
        x < -CareerTunes.Default.Sortie.FuselageHalfWidth ? "leftwing" : x > CareerTunes.Default.Sortie.FuselageHalfWidth ? "rightwing" : "nose";

    /// <summary>career-loop decision 44: a part's chance to break on a hit that reaches its zone's structure. It is the
    /// share of that structure lost, certain at none left.</summary>
    internal static float BreakChance(float hp, float maxHp) => maxHp > 0f ? Math.Clamp(1f - (hp / maxHp), 0f, 1f) : 1f;

    /// <summary>One part's roll on <paramref name="dice"/> at <paramref name="chance"/>: one draw per part, every time.</summary>
    internal static bool Breaks(Random dice, float chance) => dice.NextDouble() < chance;

    /// <summary>Seats the captain in <paramref name="captain"/> on <paramref name="seat"/>, the gang's first plane.</summary>
    internal void SeatCaptain(CareerSeatSpec seat, FlightController captain)
    {
        _captainPlane = new GangPlane(seat, captain);
        _gang.Add(_captainPlane);
    }

    /// <summary>Puts each gang plane's carried damage on and counts its loads (<c>Prepare</c>).</summary>
    internal void PrepareAll()
    {
        foreach (var plane in _gang)
        {
            Prepare(plane);
        }
    }

    /// <summary>career-loop decision 14 for each gang plane: a zone whose structure a hit reached this step damages what it holds.</summary>
    internal void StepParts()
    {
        foreach (var plane in _gang)
        {
            BreakHitParts(plane);
        }
    }

    /// <summary>Each order come due, then every wingman's standing order. The director steps the clock first.</summary>
    internal void StepOrders()
    {
        var due = _orders.Due(_elapsed());
        for (int i = 0; i < due.Count; i++)
        {
            Obey(due[i]);
        }

        for (int i = 0; i < _wingmen.Count; i++)
        {
            Stand(i);
        }
    }

    /// <summary>Every gang plane's report; a captain's down withdraws every wingman still flying (zeppelin-travel decision 21).</summary>
    internal List<PlaneReport> Reports(bool captainDown) => _gang.Select(g => g.Report(withdrawn: captainDown && _wingmen.Contains(g))).ToList();

    /// <summary>Seats a co-op guest's copy on the host as a gang plane of <paramref name="seat"/>. It reports the guest's
    /// words (<see cref="TakeReport"/>) and takes no orders.</summary>
    internal void SeatGuest(CareerSeatSpec seat, FlightController copy) => _gang.Add(new GangPlane(seat, copy));

    /// <summary>One report word of the guest at network seat <paramref name="guest"/>, onto the plane it flies now.</summary>
    internal void TakeReport(int guest, int key, float value)
    {
        if (_gang.FindLast(g => g.Seat.Guest == guest && !g.IsSettled) is { } plane)
        {
            plane.Words[key] = value;
        }
    }

    /// <summary>The guest at network seat <paramref name="guest"/> into its relaunch <paramref name="copy"/> on the host.
    /// The first plane's report is frozen and the spare is a gang plane of its own.</summary>
    internal void ReseatGuest(int guest, CareerSeatSpec seat, FlightController copy)
    {
        _gang.FindLast(g => g.Seat.Guest == guest && !g.IsSettled)?.Settle();
        var plane = new GangPlane(seat, copy);
        _gang.Add(plane);
        Prepare(plane);
    }

    /// <summary>This guest machine's own plane as report words, every key <see cref="GuestReport"/> reads but the kills.</summary>
    internal Dictionary<int, float> ReportWords()
    {
        var words = new Dictionary<int, float>();
        if (_captainPlane is not { } own)
        {
            return words;
        }

        var report = own.Report();
        for (int z = 0; z < report.ZoneDamage.Length; z++)
        {
            words[z] = report.ZoneDamage[z];
        }

        words[PartsKey] = (int)report.PartsHit;
        words[CrashedKey] = report.Crashed ? 1 : 0;
        var loadout = own.IsSettled ? null : own.Aircraft.Weapons.Loadout;
        for (int i = 0; i < (loadout?.Guns.Count ?? 0); i++)
        {
            var gun = loadout!.Guns[i];
            words[GunKey + i] = own.GunsLoaded.TryGetValue(gun, out int loaded) ? Math.Max(0, loaded - gun.Ammo) : 0;
        }

        for (int j = 0; j < (loadout?.Hardpoints.Count ?? 0); j++)
        {
            var pylon = loadout!.Hardpoints[j];
            words[PylonKey + j] = own.PylonsLoaded.TryGetValue(pylon, out int loaded) ? Math.Max(0, loaded - pylon.Ammo) : 0;
        }

        return words;
    }

    /// <summary>Freezes the captain's report before the relaunch's swap frees its aircraft.</summary>
    internal void SettleCaptain() => _captainPlane!.Settle();

    /// <summary>The captain into <paramref name="plane"/> on <paramref name="seat"/>: the AI re-pointed off the wreck,
    /// and a gang plane of its own beside the first. The director hangs it and calls <see cref="PrepareCaptain"/>.</summary>
    internal void Reseat(CareerSeatSpec seat, FlightController plane)
    {
        Repoint(_captainPlane!.Aircraft, plane);
        _captainPlane = new GangPlane(seat, plane);
        _gang.Add(_captainPlane);
    }

    /// <summary>The relaunched captain's carried damage and loads, as <see cref="PrepareAll"/> gives the first.</summary>
    internal void PrepareCaptain() => Prepare(_captainPlane!);

    /// <summary>The damage lab's repair of the captain's parts, its ledger already full. Each broken muzzle and the engine
    /// work again, and a silenced gun gets its unfired rounds back.</summary>
    internal void RepairCaptain()
    {
        if (_captainPlane is not { } plane)
        {
            return;
        }

        foreach (var (zone, gun, muzzle) in plane.BrokenMuzzles)
        {
            plane.MuzzlesIn(zone).Add((gun, muzzle));
            gun.Muzzles = plane.AllMuzzles[gun];
        }

        foreach (var (gun, rounds) in plane.Silenced)
        {
            plane.GunsLoaded[gun] += rounds;
            gun.Ammo += rounds;
        }

        plane.BrokenMuzzles.Clear();
        plane.Silenced.Clear();
        plane.HpSeen.Clear();
        plane.Broken = PlaneParts.None;
        plane.Aircraft.ThrustScale = 1f;
    }

    /// <summary>The orders reach the wingmen from <paramref name="captain"/>, whichever plane the captain flies.</summary>
    internal void WireOrders(FlightController captain)
    {
        if (_wingmen.Count > 0)
        {
            captain.Seat.FlightOrdered = order => Order(order, TargetOf(captain));
            if (_probes.DebugOrderPad && captain.PilotHud.AttachOrderPad() is { } pad)
            {
                pad.Pad.Pinned = true;
            }
        }
    }

    /// <summary>The captain orders the flight: each AI wingman obeys after its Talker delay. Attack
    /// my target names <paramref name="target"/>. The captain's HUD shows the order on its d-pad
    /// (<see cref="OrderPad"/>). Nothing happens once the sortie has ended.</summary>
    internal void Order(FlightOrder order, object? target)
    {
        if (_director.Ending != null)
        {
            return;
        }

        int obeying = _orders.Give(order, _elapsed(), target);
        Log.Info("core", $"career: the captain orders {order} at {_elapsed():0.0} s{(order == FlightOrder.AttackMyTarget ? $" on {TargetPool.TargetLabel(target)}" : "")}, {obeying} of {_orders.Count} wingmen to obey");
    }

    /// <summary>The captain shot an enemy down with <paramref name="weapon"/>, null for neither guns nor
    /// rockets. The enemy's down handler calls it; the unit tests call it with no aircraft.</summary>
    internal void CaptainKill(BonusWeapon? weapon)
    {
        _gunKill |= weapon == BonusWeapon.Guns;
        _rocketKill |= weapon == BonusWeapon.Rockets;
    }

    /// <summary>Spawns the AI wingmen on their seats in the captain's formation, each with its standing order; answers how many.</summary>
    internal int BuildWingmen(InstantActionDirector.ActorBuildInputs inputs)
    {
        // The captain leads, on a guest its copy: the guest's own plane stands in its slot.
        if (_director.Mission.WingmanSeats == 0 || (_director.SeatAircraft?.Invoke(0) ?? Rigs.FirstOrDefault()?.Controller) is not { } lead)
        {
            return 0;
        }

        var fwd = -lead.GlobalTransform.Basis.Z;
        int spawned = 0;
        for (int i = 0; i < _director.Mission.WingmanSeats && i + 1 < Seats.Count; i++)
        {
            // ponytail: a mod plane's build flies its stock parent's node here.
            var seat = Seats[i + 1];

            // A guest flies this seat on every machine, so neither spawns its AI and the ordinals stay one list.
            if (seat.Guest != null)
            {
                continue;
            }
            var slot = InstantActionRuntime.WingmanSlotFor(i);
            var pos = slot.Off(lead.WorldPosition, fwd);
            var pilot = AiPilot.HoldingCourse(pos, pos + fwd);
            var paint = seat.ShippedSkins ? null : CustomPlaneBuild.PaintOn(seat.Build, StockAirframes.Node(seat.Build.Airframe));
            // The pilot's vector outranks the flat rating, and the player's team takes no difficulty
            // shift. ⚠ Still pass the flat rating: a seat with no pilot flies it, and is unarmed without.
            AiSkillVector? skills = seat.Pilot is { } flier ? CareerSorties.SkillsOf(flier, CareerTunes.Default) : null;
            var wingman = inputs.Spawn(new AiSpawn(StockAirframes.Node(seat.Build.Airframe), pos, pos + fwd, pilot, paint,
                AimAssist.PlayerTeam, ShippedSkins: seat.ShippedSkins, Fit: seat.Fit ?? new LoadoutChoice(), AttackRating: 5,
                Nitro: CustomPlaneBuild.HasNitrous(seat.Build), RosterSkills: skills, PilotName: seat.Pilot?.Name ?? slot.TitleKey, Build: seat.Build));
            if (wingman == null)
            {
                continue;
            }

            var plane = new GangPlane(seat, wingman);
            _gang.Add(plane);
            _wingmen.Add(plane);
            _orders.Add(skills?.Talker ?? 0, ((PilotTraits)(seat.Pilot?.Traits ?? 0)).HasFlag(PilotTraits.Hothead));

            // The campaign's netless wingman: the formation escort on the captain, which the
            // standing order (Stand) frees to fight.
            pilot.Escort = new AiEscort { Leader = lead };

            // Instant Action's wingmen and every career enemy fly these. On the airframe's 1200 m return
            // range a freed wingman broke off a live chase.
            InstantActionRuntime.ApplyActorVolumes(pilot.Machine, _director.Sight);
            if (pilot.Gunner != null)
            {
                pilot.Gunner.PrimaryTargetName = "player";
            }

            // Constitution is the bail roll's rating, so Nerve decides whether this pilot bails.
            inputs.RegisterVoice(wingman, slot.AccentId);
            spawned++;
        }

        return spawned;
    }

    /// <summary>A down's kill for the gang plane of pilot index <paramref name="killer"/>, the captain's weapon kept for the bonus.
    /// True when one scored.</summary>
    internal bool Score(FlightController ai, int? killer)
    {
        // A settled wreck's aircraft is freed by the relaunch's swap.
        var scorer = _gang.Find(g => !g.IsSettled && g.Aircraft.PlayerIndex == killer && !(_turned && g == _traitor));
        if (scorer == null)
        {
            return false;
        }

        scorer.Kills++;
        if (scorer == _captainPlane)
        {
            CaptainKill(ai.KillingWeapon switch
            {
                { IsRocket: true } => BonusWeapon.Rockets,
                { IsGun: true } => BonusWeapon.Guns,
                _ => null,
            });
        }

        return true;
    }

    /// <summary>Refills <paramref name="into"/>, a list the caller keeps, with <see cref="Flying"/>, so a step allocates none.</summary>
    internal List<FlightController> CollectFlying(List<FlightController> into)
    {
        into.Clear();
        foreach (var plane in _gang)
        {
            if (!plane.IsSettled)
            {
                into.Add(plane.Aircraft);
            }
        }

        return into;
    }

    /// <summary>Whether a gang plane in play, the captain's relaunched ones included, is within <paramref name="metres"/> of <paramref name="at"/>.</summary>
    internal bool AnyWithin(Vector3 at, float metres)
    {
        foreach (var plane in _gang)
        {
            if (plane.Aircraft.InPlay && plane.Aircraft.WorldPosition.DistanceTo(at) <= metres)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The spec's traitor wingman, still flying at the warning's second, is named on the radio. After the gap it
    /// leaves the escort and the orders for the enemy team, after the captain. Its down meets no objective.</summary>
    internal void StepTraitor()
    {
        var tunes = CareerTunes.Default;
        if (_traitor == null && _worldSpec.CareerSortie?.Traitor is { } id && _elapsed() >= tunes.Sortie.TraitorWarnSeconds)
        {
            _traitor = StillFlying(id);
            if (_traitor != null)
            {
                _post(Lines.Text("career_flight.radio_wingman_on_a"), HudMessages.Side.Enemy);
                Log.Info("core", $"career: wingman {_traitor.Aircraft.Name} (crew {id}) is heard on a private frequency after {_elapsed():0.0} s");
            }
        }

        if (_traitor == null || _turned || _elapsed() < tunes.Sortie.TraitorWarnSeconds + tunes.Sortie.TraitorTurnGapSeconds)
        {
            return;
        }

        if (_traitor.Crashed)
        {
            // Downed between the warning and the turn: an ordinary wingman's crash.
            _traitor = null;
            return;
        }

        _turned = true;
        int wingman = _wingmen.IndexOf(_traitor);
        _wingmen.RemoveAt(wingman);
        _orders.Remove(wingman);
        var ai = _traitor.Aircraft;
        ai.Team = InstantActionRuntime.EnemyTeam;
        if (ai.Pilot is { } pilot)
        {
            pilot.Escort = null;
            _director.Opposition.AddRing(ai, _director.Mission.Centre with { Y = ai.WorldPosition.Y });
            InstantActionRuntime.ApplyActorVolumes(pilot.Machine, _director.Sight);
            if (pilot.Gunner != null && Rigs.Count > 0 && Rigs[0].Controller is { } captain)
            {
                pilot.Gunner.PrimaryTargetName = "player";
                pilot.Gunner.OrderTarget(captain);
            }
        }

        _post(Lines.Text("career_flight.your_wingman_has_turned"), HudMessages.Side.Enemy);
        Log.Info("core", $"career: wingman {ai.Name} turns traitor after {_elapsed():0.0} s, on team {ai.Team} after the captain");
    }

    // The rounds left stay unfired, so they return to the hold.
    private static void Silence(GangPlane plane, GunGroup gun)
    {
        plane.Silenced[gun] = plane.Silenced.GetValueOrDefault(gun) + gun.Ammo;
        plane.GunsLoaded[gun] -= gun.Ammo;
        gun.Ammo = 0;
    }

    // FlightRoster.RunSwap's re-pointing for the career's AI, all of it the director's: the wingmen's
    // escort and every gunner holding the wreck turn to the relaunched plane.
    private void Repoint(FlightController from, FlightController to)
    {
        foreach (var escorting in _wingmen.Select(w => w.Aircraft).Concat(_director.Opposition.ThirdParties.Select(t => t.Aircraft)))
        {
            if (escorting.Pilot?.Escort is { } escort && ReferenceEquals(escort.Leader, from))
            {
                escort.Leader = to;
            }
        }

        foreach (var ai in _wingmen.Select(w => w.Aircraft).Concat(_director.Opposition.Enemies.Select(e => e.Aircraft)).Concat(_director.Opposition.ThirdParties.Select(t => t.Aircraft)))
        {
            if (ai.Pilot?.Gunner is { } gunner && ReferenceEquals(gunner.Target, from))
            {
                gunner.Target = to;
            }
        }
    }

    // Carried damage onto the aircraft, then the loads counted: a gun damaged before the sortie
    // fires nothing and returns its whole load to the hold.
    private void Prepare(GangPlane plane)
    {
        var aircraft = plane.Aircraft;
        aircraft.Downed += (_, _) =>
        {
            if (_director.Ending != null)
            {
                return;
            }

            plane.Crashed = true;
            plane.Bailed = aircraft.BailedOut;
            // A turned traitor's fate is the career's (killed or jailed), never an injury. A guest is no crew, so never one either.
            // ⚠ A wingman's Constitution already decides whether they bail, so it eases the captain's roll alone.
            bool isCaptain = !_wingmen.Contains(plane);
            plane.Injury = (_turned && plane == _traitor) || plane.Seat.Guest != null ? null
                : _director.Relaunch.InjuryAtDown(plane.Seat, plane.Report().ZoneDamage, plane.Bailed, isCaptain, isCaptain ? aircraft.Bonus.Injury : 1f);
        };

        // ⚠ Do not damage, count or break a guest's copy: the guest's own machine does, and its words report it.
        if (aircraft.RemoteOwned)
        {
            return;
        }
        if (aircraft.Damage is { } damage)
        {
            for (int z = 0; z < ZoneNames.Length; z++)
            {
                int carried = z < plane.Seat.ZoneDamage.Count ? plane.Seat.ZoneDamage[z] : 0;
                if (carried > 0)
                {
                    // Armour only: a spend with no health damage stops in the armour pool.
                    damage.Apply(ZoneNames[z], 0f, carried);
                }

                if (damage.Parts.TryGetValue(ZoneNames[z], out var zone))
                {
                    plane.ArmourAtStart[ZoneNames[z]] = zone.Armor;
                }
            }

            foreach (var zone in damage.Zones.Where(p => p.Def.Engine))
            {
                plane.Holds(zone.Def.Name, PlaneParts.Engine);
            }
        }

        if (aircraft.Weapons.Loadout is { } loadout)
        {
            var toPlane = aircraft.PlaneModel?.GlobalTransform.AffineInverse() ?? Transform3D.Identity;
            foreach (var gun in loadout.Guns)
            {
                plane.GunsLoaded[gun] = gun.Ammo;
                plane.AllMuzzles[gun] = gun.Muzzles;
                if (!gun.IsTurret && gun.Slot is >= 1 and <= CustomPlaneDef.GunSlots)
                {
                    foreach (var muzzle in gun.Muzzles)
                    {
                        string zone = ZoneOfMuzzle((toPlane * muzzle.GlobalPosition).X);
                        plane.Holds(zone, PlaneInstance.GunPart(gun.Slot - 1));
                        plane.MuzzlesIn(zone).Add((gun, muzzle));
                    }
                }
            }

            foreach (var pylon in loadout.Hardpoints)
            {
                // A duel is guns only: the racks stay hung, emptied before the load is counted, so the hold keeps the rockets.
                if (_director.Duel)
                {
                    pylon.Ammo = 0;
                }

                plane.PylonsLoaded[pylon] = pylon.Ammo;
            }
        }

        Break(plane, plane.Carried);
        // Each group's load and the zones whose hits can break its muzzles, so a gun that drops out of the selector is traceable.
        var guns = (aircraft.Weapons.Loadout?.Guns ?? Array.Empty<GunGroup>()).Where(g => !g.IsTurret).Select(g =>
            $"slot {g.Slot} {g.Weapon.Id} x{g.Ammo} in {string.Join("/", plane.ZoneMuzzles.Where(z => z.Value.Any(m => m.Gun == g)).Select(z => z.Key))}"
            + (g.Slot is >= 1 and <= CustomPlaneDef.GunSlots && plane.Broken.HasFlag(PlaneInstance.GunPart(g.Slot - 1)) ? " damaged" : string.Empty));
        Log.Info("core", $"career: plane {plane.Seat.Plane} ({aircraft.Name}) guns {string.Join(", ", guns)}");
    }

    // career-loop decision 44 for a hit taken now: each part of a zone whose structure fell since the last step rolls.
    private void BreakHitParts(GangPlane plane)
    {
        if (plane.Crashed || plane.Aircraft.RemoteOwned || plane.Aircraft.Damage is not { } damage)
        {
            return;
        }

        // Keyed on the sortie's master and the plane, so a pinned sortie rolls the same breaks.
        plane.Dice ??= new Random(Rng.IntSeedFor(Rng.PartDamage) ^ plane.Seat.Plane);
        foreach (var (zone, parts) in plane.ZoneParts)
        {
            if (!damage.Parts.TryGetValue(zone, out var state) || state.Hp >= plane.HpSeen.GetValueOrDefault(zone, state.Def.MaxHp))
            {
                continue;
            }

            plane.HpSeen[zone] = state.Hp;
            float chance = BreakChance(state.Hp, state.Def.MaxHp);
            // career-loop decision 43: a broken muzzle drops out alone, so a pair fires on from its other side. A gun's
            // last muzzle stays bound, since the reticle reads their midpoint. A muzzle breaks once: it leaves the zone.
            var muzzles = plane.MuzzlesIn(zone);
            foreach (var (gun, muzzle) in muzzles.ToList())
            {
                if (!Breaks(plane.Dice, chance))
                {
                    continue;
                }

                muzzles.Remove((gun, muzzle));
                plane.BrokenMuzzles.Add((zone, gun, muzzle));
                if (gun.MuzzleCount > 1)
                {
                    gun.Muzzles = gun.Muzzles.Where(m => m != muzzle).ToArray();
                }
                else
                {
                    Silence(plane, gun);
                }

                Break(plane, PlaneInstance.GunPart(gun.Slot - 1), chance, wholeGuns: false);
            }

            if (parts.HasFlag(PlaneParts.Engine) && !plane.Broken.HasFlag(PlaneParts.Engine) && Breaks(plane.Dice, chance))
            {
                Break(plane, PlaneParts.Engine, chance);
            }
        }
    }

    // career-loop decision 14: a damaged gun cannot fire and a damaged engine loses thrust, in a career sortie only.
    // A carried damaged gun is silent whole; a hit mid-sortie silences its muzzles one by one.
    private void Break(GangPlane plane, PlaneParts parts, float? chance = null, bool wholeGuns = true)
    {
        var fresh = parts & ~plane.Broken;
        if (fresh == PlaneParts.None)
        {
            return;
        }

        plane.Broken |= fresh;
        foreach (var gun in plane.Aircraft.Weapons.Loadout?.Guns ?? Array.Empty<GunGroup>())
        {
            if (wholeGuns && !gun.IsTurret && gun.Slot is >= 1 and <= CustomPlaneDef.GunSlots && fresh.HasFlag(PlaneInstance.GunPart(gun.Slot - 1)))
            {
                Silence(plane, gun);
            }
        }

        if (fresh.HasFlag(PlaneParts.Engine))
        {
            plane.Aircraft.ThrustScale = CareerTunes.Default.Sortie.DamagedEngineThrust;
        }

        Log.Info("core", $"career: plane {plane.Seat.Plane} ({plane.Aircraft.Name}) {fresh} damaged{(plane.Carried.HasFlag(fresh) ? " before the sortie" : "")}{(chance is { } p ? $" (p {p:0.00})" : "")}");
    }

    // The captain's enemy selection as a gunner can hold it: a supply dump's site is its damage pool.
    private object? TargetOf(FlightController captain)
    {
        if (captain.Targeting.Selection?.Current is not { } current || !Orderable(current, captain.Team))
        {
            return null;
        }

        return current.Source is ObjectiveSite site
            ? _director.Site.Targets.FirstOrDefault(t => string.Equals(Site.KeyOf(t), site.Node, StringComparison.OrdinalIgnoreCase))?.Pool
            : current.Source;
    }

    // Attack my target writes the captain's target straight onto the gunner, which holds it while it
    // lives (GunnerAcquisition). The other orders take effect in Stand.
    private void Obey(ObeyedOrder obeyed)
    {
        var plane = _wingmen[obeyed.Wingman];
        if (obeyed.Order == FlightOrder.AttackMyTarget && plane.Aircraft.Pilot?.Gunner is { } gunner
            && TargetPool.TryTargetGeometry(obeyed.Target, out _, out _, out _, out bool live) && live)
        {
            // Ordered, not ranked: a stale rank snapshot of the same object would let the hold re-rank it away.
            gunner.OrderTarget(obeyed.Target!);
        }

        Log.Info("core", $"career: wingman {plane.Aircraft.Name} obeys {obeyed.Order} at {_elapsed():0.0} s");
    }

    // One wingman's standing order on its aircraft, every step. Engage at will and Attack my target
    // free the escort to chase. Cover hands the gunner the nearest attacker of the gang's side and
    // frees the escort only onto one, inside the Talker leash. Use rockets shortens the rocket wait.
    private void Stand(int wingman)
    {
        var plane = _wingmen[wingman];
        if (plane.Crashed || plane.Aircraft.Pilot is not { } pilot)
        {
            return;
        }

        var tunes = CareerTunes.Default;
        bool cover = _orders.Order(wingman) == FlightOrder.CoverMe;
        if (cover && pilot.Gunner is { } gunner && !Attacks(gunner.Target) && NearestAttacker(plane.Aircraft.WorldPosition) is { } attacker)
        {
            gunner.OrderTarget(attacker);
        }

        if (pilot.Escort is { } escort)
        {
            escort.FreeToEngage = !cover || Attacks(pilot.Gunner?.Target);
            escort.LeashM = cover ? tunes.Sortie.CoverLeash(_orders.Talker(wingman)) : null;
        }

        if (pilot.Rocketeer is { } rockets)
        {
            rockets.RefireScale = _orders.Rockets(wingman) ? tunes.Sortie.RocketOrderRefireShare : 1f;
        }
    }

    // An attacker is a hostile aircraft whose gunner holds a gang plane, or a hull, pool or gun. A hostile gunner
    // holds only what is hostile to it, so that thing is the client's, the site's or the mooring's. Captain-only
    // attackers kept Cover wingmen on station through a client defence.
    // ponytail: a third party on enemy flak counts too.
    private bool Attacks(object? target) =>
        target is FlightController { InPlay: true } enemy && enemy.Team != AimAssist.PlayerTeam
        && enemy.Pilot?.Gunner?.Target is { } held && (held is not FlightController plane || plane.Team == AimAssist.PlayerTeam);

    // Each cover wingman without an attacker asks this every step, so it walks the lists by index. The first of two as near wins.
    private FlightController? NearestAttacker(Vector3 from)
    {
        FlightController? nearest = null;
        float least = 0f;
        var enemies = _director.Opposition.Enemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            Nearer(enemies[i].Aircraft);
        }

        var third = _director.Opposition.ThirdParties;
        for (int i = 0; i < third.Count; i++)
        {
            Nearer(third[i].Aircraft);
        }

        if (_turned)
        {
            Nearer(_traitor!.Aircraft);
        }

        return nearest;

        void Nearer(FlightController plane)
        {
            if (Attacks(plane) && plane.WorldPosition.DistanceSquaredTo(from) is var off && (nearest == null || off < least))
            {
                (nearest, least) = (plane, off);
            }
        }
    }

    // The wingman of crew id while it still flies.
    private GangPlane? StillFlying(int id) => _wingmen.Find(w => w.Seat.Pilot?.Id == id && !w.Crashed && w.Aircraft.InPlay);

    // One seated gang plane in the air, and what it has taken, spent and scored since Begin.
    private sealed class GangPlane
    {
        private PlaneReport? _settled;

        public GangPlane(CareerSeatSpec seat, FlightController aircraft)
        {
            Seat = seat;
            Aircraft = aircraft;
            Carried = (PlaneParts)seat.DamagedParts;
        }

        public CareerSeatSpec Seat { get; }

        public FlightController Aircraft { get; }

        // The parts damaged before the sortie, and every part damaged so far.
        public PlaneParts Carried { get; }

        public PlaneParts Broken { get; set; }

        public bool Crashed { get; set; }

        public bool Bailed { get; set; }

        public int Kills { get; set; }

        // The injury rolled at its crash, null before one.
        public InjuryOutcome? Injury { get; set; }

        // Whether Settle froze the report, which no longer reads the aircraft.
        public bool IsSettled => _settled != null;

        // Each zone's armour once the carried damage is on, and the parts each zone holds.
        public Dictionary<string, float> ArmourAtStart { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, PlaneParts> ZoneParts { get; } = new(StringComparer.OrdinalIgnoreCase);

        // Each zone's structure at the last roll, its part rolls' dice, and the unbroken gun muzzles each zone holds.
        public Dictionary<string, float> HpSeen { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Random? Dice { get; set; }

        public Dictionary<string, List<(GunGroup Gun, Node3D Muzzle)>> ZoneMuzzles { get; } = new(StringComparer.OrdinalIgnoreCase);

        // What RepairCaptain puts back: each gun's whole muzzles, the muzzles broken and the rounds silenced guns held.
        public Dictionary<GunGroup, IReadOnlyList<Node3D>> AllMuzzles { get; } = new();

        public List<(string Zone, GunGroup Gun, Node3D Muzzle)> BrokenMuzzles { get; } = new();

        public Dictionary<GunGroup, int> Silenced { get; } = new();

        // Each gun's and pylon's load at the start, less what a damaged gun never fired.
        public Dictionary<GunGroup, int> GunsLoaded { get; } = new();

        public Dictionary<Hardpoint, int> PylonsLoaded { get; } = new();

        // A guest's copy on the host: the guest's latest report words, by key.
        public Dictionary<int, float> Words { get; } = new();

        public void Holds(string zone, PlaneParts part) =>
            ZoneParts[zone] = ZoneParts.GetValueOrDefault(zone) | part;

        public List<(GunGroup Gun, Node3D Muzzle)> MuzzlesIn(string zone)
        {
            if (!ZoneMuzzles.TryGetValue(zone, out var list))
            {
                ZoneMuzzles[zone] = list = new();
            }

            return list;
        }

        // The report as it stands now, kept from here on: the relaunch frees the aircraft it reads.
        public void Settle() => _settled = Report();

        public PlaneReport Report(bool withdrawn = false)
        {
            if (_settled != null)
            {
                return _settled;
            }

            if (Aircraft.RemoteOwned)
            {
                var loadout = Aircraft.Weapons.Loadout;
                return GuestReport(Seat, Words, Kills, Crashed,
                    loadout?.Guns.Select(g => g.Weapon.Id).ToList() ?? new List<string>(),
                    loadout?.Hardpoints.Select(h => h.Weapon.Id).ToList() ?? new List<string>());
            }

            var zones = new int[ZoneNames.Length];
            for (int z = 0; z < zones.Length; z++)
            {
                if (Aircraft.Damage?.Parts.TryGetValue(ZoneNames[z], out var zone) == true && ArmourAtStart.TryGetValue(ZoneNames[z], out float start))
                {
                    zones[z] = Math.Max(0, (int)MathF.Round(start - zone.Armor));
                }
            }

            var rounds = new Dictionary<AmmoLine, int>();
            foreach (var (gun, loaded) in GunsLoaded)
            {
                if (loaded - gun.Ammo > 0 && AmmoLine.OfWeapon(gun.Weapon.Id) is { } line)
                {
                    rounds[line] = rounds.GetValueOrDefault(line) + loaded - gun.Ammo;
                }
            }

            var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (pylon, loaded) in PylonsLoaded)
            {
                if (loaded - pylon.Ammo > 0)
                {
                    rockets[pylon.Weapon.Id] = rockets.GetValueOrDefault(pylon.Weapon.Id) + loaded - pylon.Ammo;
                }
            }

            return new PlaneReport
            {
                Plane = Seat.Plane,
                Pilot = Seat.Pilot?.Id,
                ZoneDamage = zones,
                PartsHit = Broken & ~Carried,
                Crashed = Crashed,
                Bailed = Bailed,
                Withdrawn = withdrawn && !Crashed,
                Injury = Injury,
                Kills = Kills,
                RoundsFired = rounds,
                RocketsFired = rockets,
            };
        }
    }
}
