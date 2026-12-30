using CSVM.Effects;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// Shows and sounds what a round costs a zeppelin. A gas bag's canvas gets a tear and a rip, any
/// other part with a pool a hole and a clank. A round that costs the hull nothing leaves no mark and a
/// dull knock, one with a blast neither. A remake-only rule, which asks the damage code and nothing else:
/// <see cref="ProjectilePool.StrikeSink"/> says whether the gate let the round through, and
/// <see cref="ZeppelinRuntime.PoolStruck"/> names the pool it spends. Each machine judges the rounds
/// it draws itself, so a guest sees its own hits at once and no message carries them.
/// </summary>
public sealed partial class HullHits : Node
{
    // TUNE: a judged round lands on its lead point inside the part. Its surface is sought this far back along its path,
    // more than a gas bag's width, and this far on.
    private const float JudgedBack = 60f;
    private const float JudgedOn = 15f;

    private readonly ZeppelinRuntime _hulls;
    private readonly IWorldQuery _world;

    /// <summary>The hits of <paramref name="hulls"/>, standing in <paramref name="world"/> and heard through
    /// <paramref name="sounds"/> where the session has any.</summary>
    public HullHits(ZeppelinRuntime hulls, IWorldQuery world, WorldSounds? sounds)
    {
        Name = "hull_hits";
        _hulls = hulls;
        _world = world;
        AddChild(Marks = new HullMarks());
        AddChild(Sounds = new HullHitSounds(sounds));
    }

    /// <summary>The marks the hulls carry.</summary>
    internal HullMarks Marks { get; }

    /// <summary>The voices the hits play on.</summary>
    internal HullHitSounds Sounds { get; }

    /// <summary>A round that carries damage met <paramref name="struck"/>, and the gate let it through where
    /// <paramref name="passes"/> says so (<see cref="ProjectilePool.StrikeSink"/>). Answers whether it cost a hull part something.</summary>
    public bool Strike(Node struck, WeaponDef weapon, bool passes, Vector3 at, Vector3 normal, Vector3 velocity, int shooter)
    {
        double now = GameClock.Current?.Time ?? 0.0;
        if (!passes || _hulls.PoolStruck(struck, shooter) is not { } pool)
        {
            // A blast spends its splash after the direct hit, on parts with no armor of their own, so no knock calls it wasted.
            if (!ProjectilePool.HasBlastDamage(weapon) && _hulls.IsHullPart(struck))
                Sounds.Play(HullHitSounds.Knock, at, now);
            return false;
        }

        bool canvas = _hulls.IsGasbag(pool);
        Sounds.Play(canvas ? HullHitSounds.Rip : HullHitSounds.Clank, at, now);
        if ((struck is CollisionObject3D || Surface(pool, velocity, ref struck, ref at, ref normal)) && struck.GetParent() is Node3D part)
            Marks.Strike(part, at, normal, canvas, shell: !weapon.IsGun);
        return true;
    }

    // Where a judged round's path met the pool it landed on. False where another part or nothing stands there: the hit is then only heard.
    private bool Surface(DestructibleRegistry.Instance pool, Vector3 velocity, ref Node struck, ref Vector3 at, ref Vector3 normal)
    {
        if (velocity.LengthSquared() < 1e-3f)
            return false;
        var along = velocity.Normalized();
        if (!_world.Ray(at - (along * JudgedBack), at + (along * JudgedOn), CollisionLayers.World, null, out var hit)
            || hit.Collider is not { } body || _hulls.PoolStruck(body, ProjectilePool.NoShooter) != pool)
            return false;
        (struck, at, normal) = (body, hit.Position, hit.Normal);
        return true;
    }
}
