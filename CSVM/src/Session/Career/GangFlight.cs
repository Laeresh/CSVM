using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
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
    // The damage ledger's zone names, in ArmourZone order.
    private static readonly string[] ZoneNames = { "nose", "tail", "leftwing", "rightwing" };

    private readonly CareerDirector _director;
    private readonly SessionSpec _session;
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
    internal GangFlight(CareerDirector director, SessionSpec session, Func<float> elapsed, Action<string, HudMessages.Side> post, Func<IReadOnlyList<PlayerRig>> rigs)
    {
        _director = director;
        _session = session;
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

    /// <summary>Every gang plane's aircraft, the captain's relaunched planes included.</summary>
    internal IEnumerable<FlightController> Aircraft => _gang.Select(g => g.Aircraft);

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

    private IReadOnlyList<CareerSeatSpec> Seats => _session.World.CareerSortie?.Seats ?? Array.Empty<CareerSeatSpec>();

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
        foreach (var obeyed in _orders.Due(_elapsed()))
        {
            Obey(obeyed);
        }

        for (int i = 0; i < _wingmen.Count; i++)
        {
            Stand(i);
        }
    }

    /// <summary>Every gang plane's report; a captain's down withdraws every wingman still flying (zeppelin-travel decision 21).</summary>
    internal List<PlaneReport> Reports(bool captainDown) => _gang.Select(g => g.Report(withdrawn: captainDown && _wingmen.Contains(g))).ToList();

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

    /// <summary>The orders reach the wingmen from <paramref name="captain"/>, whichever plane the captain flies.</summary>
    internal void WireOrders(FlightController captain)
    {
        if (_wingmen.Count > 0)
        {
            captain.Seat.FlightOrdered = order => Order(order, TargetOf(captain));
            if (_session.Probes.DebugOrderPad && captain.PilotHud.AttachOrderPad() is { } pad)
            {
                pad.Pad.Pinned = true;
            }
        }
    }

    /// <summary>The captain orders the flight: each AI wingman obeys after its Teamwork delay. Attack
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
        if (_director.Mission.WingmanSeats == 0 || Rigs.Count == 0 || Rigs[0].Controller is not { } lead)
        {
            return 0;
        }

        var fwd = -lead.GlobalTransform.Basis.Z;
        int spawned = 0;
        for (int i = 0; i < _director.Mission.WingmanSeats && i + 1 < Seats.Count; i++)
        {
            // ponytail: a mod plane's build flies its stock parent's node here.
            var seat = Seats[i + 1];
            var slot = InstantActionRuntime.WingmanSlotFor(i);
            var pos = lead.WorldPosition + (fwd.Rotated(Vector3.Up, Mathf.DegToRad(slot.OffsetDeg)) * slot.MetresOut);
            var pilot = AiPilot.HoldingCourse(pos, pos + fwd);
            var paint = seat.ShippedSkins ? null : CustomPlaneBuild.PaintFor(seat.Build, CustomPlaneBuild.PatternName(seat.Build.PaintPattern));
            // The pilot's vector outranks the airframe's stats and the flat rating, and the player's
            // team takes no difficulty shift. ⚠ Still pass a rating: the gunner and mode machine are
            // built only when one resolves.
            AiSkillVector? skills = seat.Pilot is { } flier ? CareerSorties.SkillsOf(flier, CareerTunes.Default) : null;
            var wingman = inputs.Spawn(new AiSpawn(StockAirframes.Node(seat.Build.Airframe), pos, pos + fwd, pilot, paint,
                AimAssist.PlayerTeam, ShippedSkins: seat.ShippedSkins, Fit: seat.Fit ?? new LoadoutChoice(), AttackRating: 5,
                Nitro: CustomPlaneBuild.HasNitrous(seat.Build), RosterSkills: skills, PilotName: slot.TitleKey, Build: seat.Build));
            if (wingman == null)
            {
                continue;
            }

            var plane = new GangPlane(seat, wingman);
            _gang.Add(plane);
            _wingmen.Add(plane);
            _orders.Add(seat.Pilot?.Skills[(int)PilotSkill.Teamwork] ?? 0, ((PilotTraits)(seat.Pilot?.Traits ?? 0)).HasFlag(PilotTraits.Hothead));

            // The campaign's netless wingman: the formation escort on the captain, which the
            // standing order (Stand) frees to fight.
            pilot.Escort = new AiEscort { Leader = lead };
            if (pilot.Gunner != null)
            {
                pilot.Gunner.PrimaryTargetName = "player";
            }

            // Constitution is the bail roll's rating, so Nerve decides whether this pilot bails.
            inputs.RegisterVoice(wingman, slot.AccentId, skills?.Talker, skills?.Constitution);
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

    /// <summary>The spec's traitor wingman, still flying at the warning's second, is named on the radio. After the gap it
    /// leaves the escort and the orders for the enemy team, after the captain. Its down meets no objective.</summary>
    internal void StepTraitor()
    {
        var tunes = CareerTunes.Default;
        if (_traitor == null && _session.World.CareerSortie?.Traitor is { } id && _elapsed() >= tunes.TraitorWarnSeconds)
        {
            _traitor = _wingmen.Find(w => w.Seat.Pilot?.Id == id && !w.Crashed && w.Aircraft.InPlay);
            if (_traitor != null)
            {
                _post("RADIO: WINGMAN ON A PRIVATE CHANNEL", HudMessages.Side.Enemy);
                Log.Info("core", $"career: wingman {_traitor.Aircraft.Name} (crew {id}) is heard on a private frequency after {_elapsed():0.0} s");
            }
        }

        if (_traitor == null || _turned || _elapsed() < tunes.TraitorWarnSeconds + tunes.TraitorTurnGapSeconds)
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
            InstantActionRuntime.ApplyActorVolumes(pilot.Machine);
            if (pilot.Gunner != null && Rigs.Count > 0 && Rigs[0].Controller is { } captain)
            {
                pilot.Gunner.PrimaryTargetName = "player";
                pilot.Gunner.OrderTarget(captain);
            }
        }

        _post("YOUR WINGMAN HAS TURNED TRAITOR", HudMessages.Side.Enemy);
        Log.Info("core", $"career: wingman {ai.Name} turns traitor after {_elapsed():0.0} s, on team {ai.Team} after the captain");
    }

    // Which zone a muzzle sits in, off its distance from the centreline; negative x is port.
    private static string ZoneOfMuzzle(float x) =>
        x < -CareerTunes.Default.FuselageHalfWidth ? "leftwing" : x > CareerTunes.Default.FuselageHalfWidth ? "rightwing" : "nose";

    // The rounds left stay unfired, so they return to the hold.
    private static void Silence(GangPlane plane, GunGroup gun)
    {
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
            // A turned traitor's fate is the career's (killed or jailed), never an injury.
            plane.Injury = _turned && plane == _traitor ? null : _director.Relaunch.InjuryAtDown(plane.Seat, plane.Report().ZoneDamage, plane.Bailed, captain: !_wingmen.Contains(plane));
        };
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
    }

    // career-loop decision 14 for a hit taken now: a zone whose structure a hit reached damages what it holds.
    private void BreakHitParts(GangPlane plane)
    {
        if (plane.Crashed || plane.Aircraft.Damage is not { } damage)
        {
            return;
        }

        foreach (var (zone, parts) in plane.ZoneParts)
        {
            if (damage.Parts.TryGetValue(zone, out var state) && state.Hp < state.Def.MaxHp && plane.Breached.Add(zone))
            {
                // career-loop decision 43: a breach silences only this zone's muzzles, so a pair fires on from its
                // other side. A gun's last muzzle stays bound, since the reticle reads their midpoint.
                foreach (var (gun, muzzle) in plane.MuzzlesIn(zone))
                {
                    if (gun.MuzzleCount > 1)
                    {
                        gun.Muzzles = gun.Muzzles.Where(m => m != muzzle).ToArray();
                    }
                    else
                    {
                        Silence(plane, gun);
                    }
                }

                Break(plane, parts, wholeGuns: false);
            }
        }
    }

    // career-loop decision 14: a damaged gun cannot fire and a damaged engine loses thrust, in a career sortie only.
    // A carried damaged gun is silent whole; a breach mid-sortie silences its muzzles first.
    private void Break(GangPlane plane, PlaneParts parts, bool wholeGuns = true)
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
            plane.Aircraft.ThrustScale = CareerTunes.Default.DamagedEngineThrust;
        }

        Log.Info("core", $"career: plane {plane.Seat.Plane} ({plane.Aircraft.Name}) {fresh} damaged{(plane.Carried.HasFlag(fresh) ? " before the sortie" : "")}");
    }

    // The captain's enemy selection as a gunner can hold it: a supply dump's site is its damage pool.
    private object? TargetOf(FlightController captain)
    {
        if (captain.Targeting.Selection?.Current is not { Class: TargetClass.Enemy } current)
        {
            return null;
        }

        return current.Source is ObjectiveSite site
            ? _director.Site.Targets.FirstOrDefault(t => string.Equals(t.Copy.GetParent()?.Name.ToString(), site.Node, StringComparison.OrdinalIgnoreCase))?.Pool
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
    // free the escort to chase. Cover me hands the gunner the nearest attacker of the captain and frees
    // the escort only onto one, inside the Teamwork leash. Use rockets shortens the rocket wait.
    private void Stand(int wingman)
    {
        var plane = _wingmen[wingman];
        if (plane.Crashed || plane.Aircraft.Pilot is not { } pilot)
        {
            return;
        }

        var tunes = CareerTunes.Default;
        bool cover = _orders.Order(wingman) == FlightOrder.CoverMe;
        if (cover && pilot.Gunner is { } gunner && !AttacksCaptain(gunner.Target) && NearestAttacker(plane.Aircraft.WorldPosition) is { } attacker)
        {
            gunner.Target = attacker;
        }

        if (pilot.Escort is { } escort)
        {
            escort.FreeToEngage = !cover || AttacksCaptain(pilot.Gunner?.Target);
            escort.LeashM = cover ? tunes.CoverLeash(_orders.Teamwork(wingman)) : null;
        }

        if (pilot.Rocketeer is { } rockets)
        {
            rockets.RefireScale = _orders.Rockets(wingman) ? tunes.RocketOrderRefireShare : 1f;
        }
    }

    // ponytail: an attacker is an enemy aircraft whose gunner holds the captain; flak aiming at the captain is not one.
    private bool AttacksCaptain(object? target) =>
        target is FlightController { InPlay: true } enemy && Rigs.Count > 0
        && ReferenceEquals(enemy.Pilot?.Gunner?.Target, Rigs[0].Controller);

    private FlightController? NearestAttacker(Vector3 from) =>
        _director.Opposition.Enemies.Concat(_director.Opposition.ThirdParties).Select(e => e.Aircraft).Concat(_turned ? new[] { _traitor!.Aircraft } : Array.Empty<FlightController>()).Where(AttacksCaptain)
            .OrderBy(a => a.WorldPosition.DistanceSquaredTo(from)).FirstOrDefault();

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

        // The zones breached so far, and the gun muzzles each zone holds.
        public HashSet<string> Breached { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, List<(GunGroup Gun, Node3D Muzzle)>> ZoneMuzzles { get; } = new(StringComparer.OrdinalIgnoreCase);

        // Each gun's and pylon's load at the start, less what a damaged gun never fired.
        public Dictionary<GunGroup, int> GunsLoaded { get; } = new();

        public Dictionary<Hardpoint, int> PylonsLoaded { get; } = new();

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
