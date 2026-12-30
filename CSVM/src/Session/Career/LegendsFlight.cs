using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Net;
using CSVM.Spec;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's planes in a Legends act's story mission (phase 6 B11), kept by <c>GameSession</c> beside the campaign
/// director. Each seat's stored armour loss goes onto its aircraft and its loads are counted. The mission's own script
/// decides the ending. The sortie result (<see cref="End"/>) carries each plane's damage, crash, kills and stock fired,
/// and any airframe swap. In co-op (B14) a guest's spare is a seat of its own, flown on the guest's machine. Its report
/// words reach the host, which folds them as a contract's guest row (<see cref="GangFlight.GuestReport"/>).
/// </summary>
internal sealed class LegendsFlight
{
    // How often a co-op guest sends its plane's changed report words, as a contract's guest does. TUNE.
    private const int ReportSteps = 30;

    // The damage ledger's zone names, in ArmourZone order.
    private static readonly string[] Zones = { "nose", "tail", "leftwing", "rightwing" };

    private readonly IReadOnlyList<CareerSeatSpec> _seats;
    private readonly Seated?[] _planes;
    private readonly Dictionary<int, float>[] _words;

    // The network seat this guest machine flies, null on the host or a flight with no wire.
    private readonly int? _guestSeat;
    private Dictionary<int, float> _sent = new();
    private int _reportStep;
    private int? _swap;

    internal LegendsFlight(CareerSortieSpec seats, int? guestSeat = null)
    {
        _seats = seats.Seats ?? Array.Empty<CareerSeatSpec>();
        _planes = new Seated?[_seats.Count];
        _words = _seats.Select(_ => new Dictionary<int, float>()).ToArray();
        _guestSeat = guestSeat;
    }

    /// <summary>The ending <see cref="End"/> raised, null before it. Read by the suites.</summary>
    internal SortieEnding? Ended { get; private set; }

    /// <summary>The aircraft seated so far, seat 0 the captain's. Read by the suites.</summary>
    internal IReadOnlyList<FlightController?> Aircraft => Array.ConvertAll(_planes, p => p?.Aircraft);

    /// <summary>A co-op guest's way to its host, null off the wire.</summary>
    internal Action<WorldEventMessage>? SendWord { get; set; }

    /// <summary>Seats each aircraft once it exists: the captain's, the <c>wingman_1</c> block's, each guest's copy by
    /// network seat (<paramref name="seatAircraft"/>). Then reads every report while its aircraft lives. A guest machine
    /// seats its own plane alone and sends its words. A swap's rebuilt captain is not seated again.</summary>
    internal void Step(FlightController? captain, FlightController? wingman, Func<int, FlightController?>? seatAircraft = null)
    {
        for (int i = 0; i < _planes.Length; i++)
        {
            var aircraft = _guestSeat is { } own ? (_seats[i].Guest == own ? captain : null)
                : _seats[i].Guest is { } guest ? seatAircraft?.Invoke(guest)
                : i == 0 ? captain : i == 1 ? wingman : null;
            if (_planes[i] == null && aircraft != null && GodotObject.IsInstanceValid(aircraft))
            {
                _planes[i] = new Seated(_seats[i], aircraft);
                if (_guestSeat != null)
                {
                    aircraft.Downed += (_, _) => SendReports(force: true);
                }
            }

            _planes[i]?.Refresh();
        }

        SendReports(force: false);
    }

    /// <summary>One report word of a guest's spare on the host (<see cref="NetWorldEvent.CareerReport"/>).</summary>
    internal void TakeWord(WorldEventMessage word)
    {
        if (_guestSeat == null && (NetWorldEvent)word.Code == NetWorldEvent.CareerReport
            && _seats.ToList().FindIndex(s => s.Guest == word.Subject) is >= 0 and var seat)
        {
            _words[seat][word.Argument] = word.Value;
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
    /// campaign's own tally (<paramref name="captainKills"/>); a wingman's and a guest's are not counted. A guest
    /// machine sends its last words and raises none, since the result is its host's.</summary>
    internal SortieEnding? End(bool met, int objectives, int captainKills, int shots, int hits, float elapsed, bool quit)
    {
        if (_guestSeat != null)
        {
            SendReports(force: true);
            return null;
        }

        if (Ended != null)
        {
            return null;
        }

        var reports = new List<PlaneReport>();
        for (int i = 0; i < _planes.Length; i++)
        {
            if (_planes[i] is { } plane)
            {
                reports.Add(plane.Remote ? GangFlight.GuestReport(_seats[i], _words[i], 0, plane.Crashed, plane.Guns, plane.Pylons)
                    : plane.Report(i == 0 ? captainKills : 0));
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

    // A guest machine's own plane's words that changed, every ReportSteps or at once when forced (its down, the end).
    private void SendReports(bool force)
    {
        if (_guestSeat is not { } own || SendWord == null || (!force && ++_reportStep < ReportSteps)
            || Array.Find(_planes, p => p != null) is not { } plane)
        {
            return;
        }

        _reportStep = 0;
        plane.Refresh();
        var words = plane.Words();
        foreach (var (key, value) in words)
        {
            if (!_sent.TryGetValue(key, out float sent) || sent != value)
            {
                SendWord(new WorldEventMessage((ushort)NetWorldEvent.CareerReport, (ushort)own, key, value));
            }
        }

        _sent = words;
    }

    // One gang plane in the air: its seat, its aircraft, and what it has taken, fired and suffered since it was seated. A
    // guest's copy on the host is remote: its owner's words report it, so nothing is put on or read off it but its crash.
    private sealed class Seated
    {
        private readonly CareerSeatSpec _seat;
        private readonly Dictionary<string, float> _armourAtStart = new(StringComparer.OrdinalIgnoreCase);
        private readonly (GunGroup Gun, int Loaded)[] _guns;
        private readonly (Hardpoint Pylon, int Loaded)[] _pylons;
        private readonly int[] _gunsFired;
        private readonly int[] _pylonsFired;
        private readonly int[] _zones = new int[Zones.Length];
        private readonly float _injuryShare;
        private bool _frozen;
        private bool _bailed;

        public Seated(CareerSeatSpec seat, FlightController aircraft)
        {
            _seat = seat;
            _injuryShare = aircraft.Bonus.Injury;
            Aircraft = aircraft;
            Remote = aircraft.RemoteOwned;
            aircraft.Downed += (_, _) =>
            {
                if (!_frozen)
                {
                    Crashed = true;
                    _bailed = aircraft.BailedOut;
                }
            };

            _guns = (aircraft.Weapons.Loadout?.Guns ?? Array.Empty<GunGroup>()).Select(g => (g, g.Ammo)).ToArray();
            _pylons = (aircraft.Weapons.Loadout?.Hardpoints ?? Array.Empty<Hardpoint>()).Select(h => (h, h.Ammo)).ToArray();
            _gunsFired = new int[_guns.Length];
            _pylonsFired = new int[_pylons.Length];
            Guns = _guns.Select(g => g.Gun.Weapon.Id).ToList();
            Pylons = _pylons.Select(p => p.Pylon.Weapon.Id).ToList();
            if (Remote || aircraft.Damage is not { } damage)
            {
                return;
            }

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

        public FlightController Aircraft { get; }

        public bool Remote { get; }

        public bool Crashed { get; private set; }

        // Each gun group's and pylon's weapon, in the loadout's order the report words key them by.
        public List<string> Guns { get; }

        public List<string> Pylons { get; }

        // The report read now, kept for the ending: the swap or the mission's own removal may free the aircraft first.
        public void Refresh()
        {
            if (Remote || _frozen || !GodotObject.IsInstanceValid(Aircraft))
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

            for (int g = 0; g < _guns.Length; g++)
            {
                _gunsFired[g] = Math.Max(0, _guns[g].Loaded - _guns[g].Gun.Ammo);
            }

            for (int p = 0; p < _pylons.Length; p++)
            {
                _pylonsFired[p] = Math.Max(0, _pylons[p].Loaded - _pylons[p].Pylon.Ammo);
            }
        }

        public void Freeze()
        {
            Refresh();
            _frozen = true;
        }

        // The words a guest sends: each zone's armour lost, the crash, and the stock each gun group and pylon fired.
        public Dictionary<int, float> Words()
        {
            var words = new Dictionary<int, float>();
            for (int z = 0; z < _zones.Length; z++)
            {
                words[z] = _zones[z];
            }

            words[GangFlight.CrashedKey] = Crashed ? 1 : 0;
            for (int g = 0; g < _gunsFired.Length; g++)
            {
                words[GangFlight.GunKey + g] = _gunsFired[g];
            }

            for (int p = 0; p < _pylonsFired.Length; p++)
            {
                words[GangFlight.PylonKey + p] = _pylonsFired[p];
            }

            return words;
        }

        public PlaneReport Report(int kills)
        {
            var rounds = new Dictionary<AmmoLine, int>();
            for (int g = 0; g < _guns.Length; g++)
            {
                if (_gunsFired[g] > 0 && AmmoLine.OfWeapon(Guns[g]) is { } line)
                {
                    rounds[line] = rounds.GetValueOrDefault(line) + _gunsFired[g];
                }
            }

            var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int p = 0; p < _pylons.Length; p++)
            {
                if (_pylonsFired[p] > 0)
                {
                    rockets[Pylons[p]] = rockets.GetValueOrDefault(Pylons[p]) + _pylonsFired[p];
                }
            }

            return new PlaneReport
            {
                Plane = _seat.Plane,
                Pilot = _seat.Pilot?.Id,
                ZoneDamage = (int[])_zones.Clone(),
                Crashed = Crashed,
                Bailed = _bailed,
                InjuryShare = _injuryShare,
                Kills = kills,
                RoundsFired = rounds,
                RocketsFired = rockets,
            };
        }
    }
}
