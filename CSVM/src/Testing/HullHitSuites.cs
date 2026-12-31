using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Suites asserting what a round shows and sounds like on a zeppelin's hull (<see cref="HullHits"/>).</summary>
internal static class HullHitSuites
{
    [Suite("zeppelin-hit-marks",
        "real rounds at zeppelins as a session wires them: on Chicago, whose canvas a gun pierces, a gun round tears a gas bag and "
        + "rips, and holes an engine and a hangar with a clank; the mark hangs under the part it struck, flies with the hull and goes "
        + "with a dead gas bag's canvas; a burst on one spot widens one mark, and a part and the hull keep their caps; on the heavily "
        + "armored Pandora a gun round at a gas bag leaves no mark and only knocks, a cannonball tears it, and a gun round holes a "
        + "turret and a cannon, a rocket that locks on an engine and bursts beside it holes it too, and a rocket the bag refuses does not knock; an empty pool, a part with no pool, a hull of the round's own side, a prize that has struck its colours "
        + "and a turret of the hull itself only knock too; a choker that carries no damage and a body off the hull ask for nothing; "
        + "a guest sees its own hit while its pool waits for the host; and a story mission's zeppelins watch no hit")]
    internal static void HullHitMarksSuite(TestContext ctx)
    {
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var gun = weapons.Get("wep_00")!;
        var choker = weapons.Get("wep_12")!;
        var ball = weapons.Get(ZeppelinRuntime.BroadsideWeaponId)!;
        var rocket = weapons.Get("wep_06")!;
        ctx.Check(gun.IsGun && !ball.IsGun, $"{gun.Id} is a gun and {ball.Id} is not");
        ZeppelinSuites.FlyFlag(ctx, "--zeppelin-lab=chicago", session => PiercedCanvas(ctx, session, gun, choker), audible: true);
        ZeppelinSuites.FlyFlag(ctx, "--zeppelin-lab=C1/M04:piratezep", session => ArmoredCanvas(ctx, session, gun, ball, rocket));
        StoryMission(ctx);
    }

    // The Pandora's own mission, flown with the in-memory profile a co-op guest has, so nothing reaches the disk.
    private static void StoryMission(TestContext ctx)
    {
        var mission = CampaignSequence.Load(ctx.Zrdr).First(m => m.ChapterFolder.Equals("C1", System.StringComparison.OrdinalIgnoreCase)
            && m.MissionFolder.Equals("M04", System.StringComparison.OrdinalIgnoreCase));
        var spec = SessionSpec.FromCampaign(SessionSpec.Parse(new[] { "--mute", "--no-pads" }), string.Empty, mission.Seq,
            new[] { StockAirframes.Node(CoopGuestPick.StarterAirframe) }, 1, new LoadoutChoice?[] { null });
        ZeppelinSuites.Fly(ctx, spec, "the story mission C1/M04", session => ctx.Check(
            session.Campaign != null && session.ZeppelinHulls is { } hulls && session.Projectiles is { WorldDamageGate: not null, StrikeSink: null }
                && hulls.FindChild("hull_hits", recursive: false, owned: false) == null,
            $"a story mission's zeppelins take damage and watch no hit (director {session.Campaign != null}, hulls {session.ZeppelinHulls?.LiveCount}, sink {session.Projectiles?.StrikeSink != null})"));
    }

    private static void PiercedCanvas(TestContext ctx, GameSession session, WeaponDef gun, WeaponDef choker)
    {
        if (Range.On(ctx, session, "chicago") is not { } range)
            return;
        var world = session.WorldRuntime!;
        var zeps = session.ZeppelinHulls!;
        DestructibleRegistry.Instance bag = range.Part("envelope1"), engine = range.Part("leng3"), hangar = range.Part("hangar0");

        foreach (string sound in new[] { "hull_rip1", "hull_rip2", "hull_rip3", HullHitSounds.Clank, HullHitSounds.Knock })
            ctx.Check(world.Sounds?.HasStream(sound) == true, $"{sound} can be heard");

        range.Marks(gun, bag, HullHitSounds.Rip, "a gun round at a gas bag it pierces");
        range.Marks(gun, engine, HullHitSounds.Clank, "a gun round at an engine");
        range.Marks(gun, hangar, HullHitSounds.Clank, "a gun round at a hangar");
        range.Leaves(choker, range.Part("envelope2"), "a choker, which carries no damage,", sound: null);

        var torn = range.Hits.Marks.Marked.First(m => bag.DamageNode.IsAncestorOf(m.Part)).Part;
        var before = torn.GlobalPosition;
        range.Hull.GlobalPosition += new Vector3(0f, 25f, 40f);
        ctx.Check(torn.GlobalPosition.IsEqualApprox(before + new Vector3(0f, 25f, 40f)), $"the tear flies with the hull, from {before} to {torn.GlobalPosition}");
        range.Hull.GlobalPosition -= new Vector3(0f, 25f, 40f);

        range.Fire(gun, bag, 4);
        ctx.Same(1, range.CountOn(bag), $"a burst on one spot of the bag is one mark");
        for (int i = 0; i < 100; i++)
            range.Hits.Marks.Strike(torn, before + new Vector3(0f, 0f, i * 3f), Vector3.Up, canvas: true, shell: false);
        ctx.Same(HullMarks.MarksPerPart, range.CountOn(bag), $"a part's marks stop at the cap");

        // A judged round lands on its lead point inside the part and names no surface.
        var pod = range.Part("reng3");
        range.Fire(gun, pod, 0);
        int asked = range.Asked;
        range.Hits.Strike(pod.DamageNode, gun, true, pod.Centre, Vector3.Up, range.LastAlong * 800f, ProjectilePool.NoShooter);
        ctx.Check(range.CountOn(pod) == 1 && range.Asked == asked + 1, $"a judged round marks the surface its path met ({range.CountOn(pod)} mark(s), {range.Asked - asked} sound(s))");

        zeps.OwnTeamRefused = true;
        zeps.SetTeam("chicago", 1);
        range.Leaves(gun, range.Part("leng4"), "a gun round at a hull of its own side", team: 1);
        range.Marks(gun, range.Part("leng4"), HullHitSounds.Clank, "the other side's round at the same engine", team: 2);
        zeps.OwnTeamRefused = false;

        zeps.NamesHullRounds = true;
        range.Leaves(gun, range.Part("leng5"), "a turret's round at its own hull", shooter: ZeppelinVersus.TurretShooter(0));
        zeps.NamesHullRounds = false;

        zeps.Surrender("chicago", 5f);
        range.Leaves(gun, range.Part("envelope2"), "a gun round at a prize that has struck its colours");
        zeps.Unshield("chicago");
        range.Marks(gun, range.Part("envelope2"), HullHitSounds.Rip, "a gun round at the prize once it is boarded");

        world.DamageReplicated = true;
        var far = range.Part("envelope0");
        float held = far.Health;
        range.Marks(gun, far, HullHitSounds.Rip, "a guest's own gun round", spends: false);
        ctx.Check(far.Health == held, $"and the guest's pool waits for the host ({far.Health:0.#} of {held:0.#} hp)");
        world.DamageReplicated = false;

        world.DamageAt(engine.DamageNode, engine.MaxHealth * 2f, 0);
        (int dead, asked) = (range.CountOn(engine), range.Asked);
        range.Hits.Strike(engine.DamageNode, gun, true, engine.Centre, Vector3.Up, range.LastAlong * 800f, 0);
        ctx.Check(engine.Health <= 0f && range.CountOn(engine) == dead && range.Asked == asked + 1 && range.Hits.Sounds.Asked.Last == HullHitSounds.Knock,
            $"a gun round at a dead engine leaves no mark and only knocks ({dead} to {range.CountOn(engine)} mark(s), {range.Asked - asked} sound(s))");

        // Straight at the sink, and spaced by hand: neither body has a pool to aim at.
        int marks = range.Hits.Marks.Marked.Sum(m => m.Count);
        for (int i = 0; i < 12; i++)
            GameClock.Current!.BeginFrame(GameClock.FixedDt);
        range.Hits.Strike(range.Hull.GetParent(), gun, true, Vector3.Zero, Vector3.Up, Vector3.Forward, 0);
        ctx.Same(asked + 1, range.Asked, $"a round at a body off the hull asks for no sound");
        range.Hits.Strike(range.Hull, gun, true, range.Hull.GlobalPosition, Vector3.Up, Vector3.Forward, 0);
        ctx.Check(world.Destructibles.Resolve(range.Hull) == null && range.Asked == asked + 2 && range.Hits.Sounds.Asked.Last == HullHitSounds.Knock
            && range.Hits.Marks.Marked.Sum(m => m.Count) == marks, $"a round at the hull where it has no pool leaves no mark and only knocks ({range.Asked - asked - 1} sound(s))");

        ctx.Check(range.Hits.Marks.Marked.Any(m => m.Part == torn && m.Shown), $"the torn canvas shows its marks while the bag lives");
        world.DamageAt(bag.DamageNode, bag.MaxHealth * 2f, 0);
        for (int i = 0; i < 60 * 30 && torn.IsVisibleInTree(); i++)
            world.Advance(GameClock.FixedDt);
        ctx.Check(!range.Hits.Marks.Marked.Any(m => m.Part == torn && m.Shown), $"the marks go with the dead bag's canvas");

        // More parts than any hull has.
        for (int i = 0; i <= HullMarks.MaxParts; i++)
        {
            var spare = new Node3D();
            range.Hull.AddChild(spare);
            range.Hits.Marks.Strike(spare, range.Hull.GlobalPosition, Vector3.Up, canvas: false, shell: false);
        }

        int parts = range.Hits.Marks.Marked.Count();
        ctx.Same(HullMarks.MaxParts, parts, $"the parts that carry marks stop at the cap");
    }

    private static void ArmoredCanvas(TestContext ctx, GameSession session, WeaponDef gun, WeaponDef ball, WeaponDef rocket)
    {
        if (Range.On(ctx, session, "piratezep") is not { } range)
            return;
        var bag = range.Part("gasbag3");
        range.Leaves(gun, bag, "a gun round at a heavily armored gas bag");
        range.Leaves(rocket, bag, "a high-explosive rocket the same bag refuses, whose blast may cost its neighbours,", sound: null);
        range.Marks(ball, bag, HullHitSounds.Rip, "a cannonball at the same bag");
        range.Marks(gun, range.Part("rtur1"), HullHitSounds.Clank, "a gun round at a turret");
        range.Marks(gun, range.Part("doublecannon4"), HullHitSounds.Clank, "a gun round at a cannon");
        range.Marks(rocket, range.Part("doublecannon5"), HullHitSounds.Clank, "the same rocket at another cannon");
        range.Marks(rocket, range.Part("leng11"), HullHitSounds.Clank, "the same rocket locked on an engine, which bursts beside it,", locked: true);
    }

    // A shooting range round one hull: rounds of the session's own pool, fired from where nothing stands between.
    private sealed class Range
    {
        private readonly TestContext _ctx;
        private readonly GameSession _session;
        private readonly ProjectilePool _pool;

        private Range(TestContext ctx, GameSession session, Node3D hull, HullHits hits)
        {
            (_ctx, _session, Hull, _pool, Hits) = (ctx, session, hull, session.Projectiles!, hits);

            // The suite runs in one frame, so the bodies' placed poses are handed to the server here.
            foreach (var body in hull.FindChildren("*", nameof(StaticBody3D), true, false).OfType<StaticBody3D>())
                PhysicsServer3D.BodySetState(body.GetRid(), PhysicsServer3D.BodyState.Transform, body.GlobalTransform);
        }

        public Node3D Hull { get; }

        public HullHits Hits { get; }

        public int Asked => Hits.Sounds.Asked.Count;


        // The way the last round flew.
        public Vector3 LastAlong { get; private set; }

        public static Range? On(TestContext ctx, GameSession session, string node)
        {
            var hull = session.WorldRuntime!.FindNodes(node).FirstOrDefault();
            var hits = session.ZeppelinHulls?.FindChild("hull_hits", recursive: false, owned: false) as HullHits;
            ctx.Check(hull != null && hits != null, $"{node} stands ({hull != null}) with its hits watched ({hits != null})");
            return hull != null && hits != null ? new Range(ctx, session, hull, hits) : null;
        }

        public DestructibleRegistry.Instance Part(string name) =>
            _session.WorldRuntime!.Destructibles.All.First(p => Hull.IsAncestorOf(p.DamageNode) && BuiltNode.NameOf(p.Anchor) == name);

        public int CountOn(DestructibleRegistry.Instance pool) => Hits.Marks.Marked.Where(m => pool.DamageNode.IsAncestorOf(m.Part)).Sum(m => m.Count);

        // One round costs the part something, marks it and asks for that sound.
        public void Marks(WeaponDef weapon, DestructibleRegistry.Instance at, string sound, string what, int team = 0, bool spends = true, bool locked = false)
        {
            var (marks, asked, health) = (CountOn(at), Asked, at.Health);
            bool flew = Fire(weapon, at, 1, team, locked: locked);
            _ctx.Check(flew && (at.Health < health) == spends && CountOn(at) == marks + 1 && Asked == asked + 1 && Hits.Sounds.Asked.Last == sound,
                $"{what} leaves a mark and asks for {sound} (flew {flew}, {health:0.#} to {at.Health:0.#} hp, {marks} to {CountOn(at)} mark(s), {Asked - asked} sound(s), last {Hits.Sounds.Asked.Last})");
        }

        // One round reaches the part, costs it nothing, marks nothing and asks for the knock alone, or for none.
        public void Leaves(WeaponDef weapon, DestructibleRegistry.Instance at, string what, int team = 0, int shooter = 0, string? sound = HullHitSounds.Knock)
        {
            var (marks, asked, health) = (CountOn(at), Asked, at.Health);
            bool flew = Fire(weapon, at, 1, team, shooter);
            _ctx.Check(flew && at.Health == health && CountOn(at) == marks && (sound == null ? Asked == asked : Asked == asked + 1 && Hits.Sounds.Asked.Last == sound),
                $"{what} leaves no mark and asks for {sound ?? "no sound"} (flew {flew}, {health:0.#} to {at.Health:0.#} hp, {marks} to {CountOn(at)} mark(s), {Asked - asked} sound(s), last {Hits.Sounds.Asked.Last})");
        }

        // Fires at a part from the first bearing it stands clear on, and steps the rounds home. A locked round holds the part and
        // flies 8 m past it, where it meets nothing and its burst has the part in sight. False with none clear.
        public bool Fire(WeaponDef weapon, DestructibleRegistry.Instance at, int rounds, int team = 0, int shooter = 0, bool locked = false)
        {
            var aim = at.Centre;
            for (int turn = 0; turn < 96; turn++)
            {
                float yaw = turn % 24 * Mathf.Tau / 24f, pitch = new[] { 0.05f, -0.6f, 0.7f, -1.3f }[turn / 24];
                var away = new Vector3(Mathf.Cos(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Sin(yaw) * Mathf.Cos(pitch));
                var from = aim + (away * 200f);
                if (PoolOf(from, aim - (away * 5f)) != at)
                    continue;
                var beside = locked ? away.Cross(Vector3.Up).Normalized() * 8f : Vector3.Zero;
                if (locked && (First(from + beside, aim + beside) != null || PoolOf(aim + beside + (away * 12f), aim) != at))
                    continue;
                LastAlong = -away;
                for (int i = 0; i < rounds; i++)
                    _pool.Spawn(weapon, new Transform3D(Basis.LookingAt(-away, Mathf.Abs(away.Y) > 0.9f ? Vector3.Right : Vector3.Up), from + beside), Vector3.Zero, shooter, team: team, target: locked ? at : null);

                // The sounds are spaced in sim time, which no frame runs here.
                for (int i = 0; i < 240; i++)
                {
                    GameClock.Current!.BeginFrame(GameClock.FixedDt);
                    _pool.SimStep(GameClock.FixedDt);
                }

                return true;
            }

            return false;
        }

        private DestructibleRegistry.Instance? PoolOf(Vector3 from, Vector3 to) =>
            First(from, to) is { } body ? _session.WorldRuntime!.Destructibles.Resolve(body) : null;

        // The first body on a line, or null.
        private Node? First(Vector3 from, Vector3 to)
        {
            using var ray = PhysicsRayQueryParameters3D.Create(from, to);
            using var hit = Hull.GetWorld3D().DirectSpaceState.IntersectRay(ray);
            return hit.Count == 0 ? null : hit["collider"].Obj as Node;
        }
    }
}
