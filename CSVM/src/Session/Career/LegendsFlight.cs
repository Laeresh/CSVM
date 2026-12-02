using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Spec;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's planes in a Legends act's story mission (phase 6 B11), kept by <c>GameSession</c> beside the campaign
/// director. Each seat's stored armour loss goes onto its aircraft and its loads are counted. The mission's own script
/// decides the ending. The sortie result (<see cref="End"/>) carries each plane's damage, crash, kills and stock fired,
/// and any airframe swap.
/// </summary>
internal sealed class LegendsFlight
{
    // The damage ledger's zone names, in ArmourZone order.
    private static readonly string[] Zones = { "nose", "tail", "leftwing", "rightwing" };

    private readonly IReadOnlyList<CareerSeatSpec> _seats;
    private readonly Seated?[] _planes;
    private int? _swap;

    internal LegendsFlight(CareerSortieSpec seats)
    {
        _seats = seats.Seats ?? Array.Empty<CareerSeatSpec>();
        _planes = new Seated?[_seats.Count];
    }

    /// <summary>The ending <see cref="End"/> raised, null before it. Read by the suites.</summary>
    internal SortieEnding? Ended { get; private set; }

    /// <summary>The aircraft seated so far, seat 0 the captain's. Read by the suites.</summary>
    internal IReadOnlyList<FlightController?> Aircraft => Array.ConvertAll(_planes, p => p?.Aircraft);

    /// <summary>Seats each aircraft once it exists, the captain's and the <c>wingman_1</c> block's, then reads every report
    /// while its aircraft lives. A swap's rebuilt captain is not seated again.</summary>
    internal void Step(FlightController? captain, FlightController? wingman)
    {
        for (int i = 0; i < _planes.Length; i++)
        {
            var aircraft = i == 0 ? captain : i == 1 ? wingman : null;
            if (_planes[i] == null && aircraft != null && GodotObject.IsInstanceValid(aircraft))
            {
                _planes[i] = new Seated(_seats[i], aircraft);
            }

            _planes[i]?.Refresh();
        }
    }

    /// <summary>The story puts the captain into another airframe (<c>CALLBACK</c> <paramref name="code"/>): the gang
    /// plane's report stops at what it took before. Raised before the swap frees the aircraft.</summary>
    internal void Swapped(int code)
    {
        _swap ??= code;
        if (_planes.Length > 0)
        {
            _planes[0]?.Freeze();
        }
    }

    /// <summary>The mission's end as a career sortie ending, once; null after the first. The captain's kills are the
    /// campaign's own tally (<paramref name="captainKills"/>); a wingman's are not counted.</summary>
    internal SortieEnding? End(bool met, int objectives, int captainKills, int shots, int hits, float elapsed, bool quit)
    {
        if (Ended != null)
        {
            return null;
        }

        var reports = new List<PlaneReport>();
        for (int i = 0; i < _planes.Length; i++)
        {
            if (_planes[i] is { } plane)
            {
                reports.Add(plane.Report(i == 0 ? captainKills : 0));
            }
        }

        var result = new SortieResult
        {
            PrimaryMet = met,
            Planes = reports,
            GunShots = shots,
            GunHits = hits,
            Objectives = objectives,
            Swap = _swap,
        };
        bool captainDown = _swap == null && reports.Count > 0 && reports[0].Crashed;
        Ended = new SortieEnding(met, Array.Empty<MissionObjective>(), captainDown, quit, elapsed, result);
        return Ended;
    }

    // One gang plane in the air: its seat, its aircraft, and what it has taken, fired and suffered since it was seated.
    private sealed class Seated
    {
        private readonly CareerSeatSpec _seat;
        private readonly Dictionary<string, float> _armourAtStart = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<GunGroup, int> _guns = new();
        private readonly Dictionary<Hardpoint, int> _pylons = new();
        private readonly int[] _zones = new int[Zones.Length];
        private Dictionary<AmmoLine, int> _rounds = new();
        private Dictionary<string, int> _rockets = new(StringComparer.Ordinal);
        private bool _frozen;
        private bool _crashed;
        private bool _bailed;

        public Seated(CareerSeatSpec seat, FlightController aircraft)
        {
            _seat = seat;
            Aircraft = aircraft;
            aircraft.Downed += (_, _) =>
            {
                if (!_frozen)
                {
                    _crashed = true;
                    _bailed = aircraft.BailedOut;
                }
            };

            if (aircraft.Damage is { } damage)
            {
                for (int z = 0; z < Zones.Length; z++)
                {
                    int carried = z < seat.ZoneDamage.Count ? seat.ZoneDamage[z] : 0;
                    if (carried > 0)
                    {
                        // Armour only: a spend with no health damage stops in the armour pool.
                        damage.Apply(Zones[z], 0f, carried);
                    }

                    if (damage.Parts.TryGetValue(Zones[z], out var zone))
                    {
                        _armourAtStart[Zones[z]] = zone.Armor;
                    }
                }
            }

            foreach (var gun in aircraft.Weapons.Loadout?.Guns ?? Array.Empty<GunGroup>())
            {
                _guns[gun] = gun.Ammo;
            }

            foreach (var pylon in aircraft.Weapons.Loadout?.Hardpoints ?? Array.Empty<Hardpoint>())
            {
                _pylons[pylon] = pylon.Ammo;
            }
        }

        public FlightController Aircraft { get; }

        // The report read now, kept for the ending: the swap or the mission's own removal may free the aircraft first.
        public void Refresh()
        {
            if (_frozen || !GodotObject.IsInstanceValid(Aircraft))
            {
                return;
            }

            for (int z = 0; z < Zones.Length; z++)
            {
                if (Aircraft.Damage?.Parts.TryGetValue(Zones[z], out var zone) == true && _armourAtStart.TryGetValue(Zones[z], out float start))
                {
                    _zones[z] = Math.Max(0, (int)MathF.Round(start - zone.Armor));
                }
            }

            _rounds = new();
            foreach (var (gun, loaded) in _guns)
            {
                if (loaded - gun.Ammo > 0 && AmmoLine.OfWeapon(gun.Weapon.Id) is { } line)
                {
                    _rounds[line] = _rounds.GetValueOrDefault(line) + loaded - gun.Ammo;
                }
            }

            _rockets = new(StringComparer.Ordinal);
            foreach (var (pylon, loaded) in _pylons)
            {
                if (loaded - pylon.Ammo > 0)
                {
                    _rockets[pylon.Weapon.Id] = _rockets.GetValueOrDefault(pylon.Weapon.Id) + loaded - pylon.Ammo;
                }
            }
        }

        public void Freeze()
        {
            Refresh();
            _frozen = true;
        }

        public PlaneReport Report(int kills) => new()
        {
            Plane = _seat.Plane,
            Pilot = _seat.Pilot?.Id,
            ZoneDamage = (int[])_zones.Clone(),
            Crashed = _crashed,
            Bailed = _bailed,
            Kills = kills,
            RoundsFired = _rounds,
            RocketsFired = _rockets,
        };
    }
}
