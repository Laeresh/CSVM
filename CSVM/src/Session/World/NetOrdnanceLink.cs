using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Net;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// Ordnance over the wire: every launch that is no gun round, and who decides that a torpedo is shot
/// down. The shooter's machine names each torpedo and sends its launch. The host alone spends a
/// torpedo's health, since it flies the zeppelins whose turrets shoot at them. A guest claims its own gun
/// hits, because the host's copy is ahead of the torpedo that guest aimed at. When one falls, every guest
/// is told and no later claim of its counts. The rules are in <c>docs/org/multiplayer-messages.md</c>.
/// </summary>
internal sealed class NetOrdnanceLink
{
    // A launcher's speed past this is no aeroplane's, m/s. It keeps a forged launch inside the world.
    private const float MaxLauncherSpeed = 1000f;

    private readonly NetSession _net;
    private readonly NetWorldSeats _seats;
    private readonly ProjectilePool _pool;
    private readonly Func<RoundName, FlightController?> _shooter;
    // The last shot each shooter was given, by its name without one.
    private readonly Dictionary<RoundName, byte> _shots = new();
    // The torpedoes the host has shot down, until their names are used again.
    private readonly HashSet<RoundName> _down = new();

    /// <summary>Wires one session's end. <paramref name="shooter"/> finds the aeroplane a round is
    /// named after.</summary>
    internal NetOrdnanceLink(NetSession net, NetWorldSeats seats, ProjectilePool pool, Func<RoundName, FlightController?> shooter)
    {
        _net = net;
        _seats = seats;
        _pool = pool;
        _shooter = shooter;
        pool.FlyoutHitRouter = Routes;
        net.On<OrdnanceFireMessage>((_, fire) => TakeFire(fire));
        if (!net.IsHost)
        {
            net.On<RoundDownMessage>((_, down) => _pool.ShootDown(down.Round));
            return;
        }

        // An AI has no seat, so a guest that names one is refused with the forged seats.
        net.RequireSeatOwner<OrdnanceFireMessage>(fire => fire.Round.Ai ? NetMessage.NoSeat : fire.Round.Shooter);
        net.RelayToOthers<OrdnanceFireMessage>();
        net.RequireSeatOwner<RoundHitMessage>(hit => hit.ShooterSeat);
        net.On<RoundHitMessage>((_, hit) => TakeHit(hit));
        pool.FlyoutDown += SendDown;
    }

    /// <summary>The count of the torpedo whose strike is being resolved here, 0 for any other round. A claim
    /// on an aircraft carries it.</summary>
    internal byte StrikingShot => _pool.Striking?.Round.Shot ?? 0;
    /// <summary>Tells the field what <paramref name="rig"/>, flown here, has just launched. Run straight
    /// after the launch, whose round it names.</summary>
    internal void Send(bool ai, int shooter, FlightController rig, WeaponDef weapon, Vector3 origin, Vector3 direction)
    {
        int index = _seats.WeaponIndex(weapon);
        if (index is < 0 or > byte.MaxValue || shooter is < 0 or > ushort.MaxValue)
        {
            return;
        }

        var (velocity, launched) = _pool.LastLaunch;
        var round = new RoundName(ai, (ushort)shooter, 0);
        // A smoke screen spawns no round, so the pool's last one can be an earlier launch.
        if (launched is { HealthMax: > 0f } && ReferenceEquals(launched.Weapon, weapon))
        {
            byte last = _shots.GetValueOrDefault(round);
            byte shot = last == byte.MaxValue ? (byte)1 : (byte)(last + 1);
            _shots[round] = shot;
            round = round with { Shot = shot };
            _down.Remove(round);
            launched.Round = round;
        }

        _net.Broadcast(
            new OrdnanceFireMessage(round, (byte)index, origin, direction, velocity, ProjectilePool.TargetToSend(weapon, rig)),
            NetChannels.Events);
    }


    /// <summary>Whether a claim on an aircraft by round <paramref name="shot"/> of <paramref name="seat"/>'s
    /// counts. A torpedo the host has shot down costs nobody anything. One whose claim counts has burst for
    /// its shooter, so it cannot be shot down here afterwards.</summary>
    internal bool Counts(byte seat, byte shot)
    {
        var name = new RoundName(false, seat, shot);
        if (_down.Contains(name))
        {
            return false;
        }

        if (_pool.FlyoutNamed(name) is not { } flying)
        {
            return true;
        }

        // Shot down in this very step, and still to be taken out of the pool.
        if (flying.Destroyed)
        {
            return false;
        }

        flying.Settled = true;
        return true;
    }

    // A launch on another machine, spawned here onto that aeroplane's copy.
    private void TakeFire(in OrdnanceFireMessage fire)
    {
        if (_shooter(fire.Round) is not { RemoteOwned: true } rig || !GodotObject.IsInstanceValid(rig)
            || _seats.WeaponAt(fire.Weapon) is not { IsGun: false } weapon
            || fire.Velocity.Length() > MaxLauncherSpeed)
        {
            return;
        }

        // A smoke launch lays the screen behind this copy and spawns nothing, as at the launch.
        if (weapon.SmokeScreenTime is { } screenTime)
        {
            rig.Weapons.SmokeScreens?.Lay(rig, screenTime);
            return;
        }

        // ⚠ Keep the target on the copy. The host's copy decides a world pool, so a guest's rocket has
        // to burst there where it bursts for the guest.
        _pool.Spawn(weapon, new Transform3D(rig.Attitude, fire.Origin), fire.Velocity, rig.PlayerIndex,
            null, fire.Direction, rig.Team, fire.Target);
        _down.Remove(fire.Round);
        if (_pool.LastLaunch.Shootable is { } torpedo)
        {
            torpedo.Round = fire.Round;
        }
    }

    // True where another machine decides a strike on a torpedo. A guest decides its own seats' alone,
    // and only to claim them: its copy goes when the host says so.
    private bool Routes(ProjectilePool.Flyout struck, WeaponDef weapon, int shooter)
    {
        int seat = _seats.SeatOfShooter(shooter);
        bool flownHere = seat >= 0 && _seats.IsLocal(seat);
        if (_net.IsHost)
        {
            return seat >= 0 && !flownHere;
        }

        if (flownHere && struck.Round.Shot != 0 && _seats.WeaponIndex(weapon) is >= 0 and <= byte.MaxValue and var index)
        {
            _net.Send(_net.HostPeer, new RoundHitMessage(struck.Round, (byte)seat, (byte)index), NetChannels.Events);
        }

        return true;
    }

    // A guest's hit, spent on the host's copy. One that has burst or fallen here is no longer found.
    private void TakeHit(in RoundHitMessage hit)
    {
        if (_seats.WeaponAt(hit.Weapon) is { } weapon)
        {
            _pool.FlyoutNamed(hit.Round)?.Spend(weapon.ArmorDamage ?? 0f, weapon.HealthDamage ?? 0f);
        }
    }

    private void SendDown(ProjectilePool.Flyout fallen)
    {
        if (fallen.Round.Shot != 0)
        {
            _down.Add(fallen.Round);
            _net.Broadcast(new RoundDownMessage(fallen.Round), NetChannels.Events);
        }
    }
}
