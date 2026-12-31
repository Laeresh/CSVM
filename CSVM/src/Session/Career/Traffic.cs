using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Session.World;
using Godot;

namespace CSVM.Session.Career;

/// <summary>One neutral zeppelin of a world's traffic: its class, the faction whose colours it wears and the hull the
/// session builds. It flies on <see cref="Flight.Weapons.AimAssist.NeutralTeam"/> until a player's fire turns it.</summary>
public sealed record TrafficHull(ZeppelinClass Class, Faction Owner, CareerHull Hull);

/// <summary>
/// The extra zeppelins a career sortie's world and a free-flight world carry on routes nothing else flies. The seed picks
/// the routes, the classes and their colours. Pure in its inputs, so one seed gives one traffic.
/// </summary>
public static class Traffic
{
    /// <summary>The dice stream of the picks. Its own stream, so no other draw moves.</summary>
    public const string Stream = "zeppelin-traffic";

    /// <summary>The most traffic hulls a world carries.</summary>
    public const int MaxHulls = 2;

    /// <summary>A traffic hull's node starts with this, then its index and its class, so it never shares a slot's node.</summary>
    public const string NodePrefix = "traffic";

    // TUNE: one hull in this many wears another nation's or a corporation's colours.
    private const int MinorityOneIn = 4;

    // TUNE: one hull in this many is a warship rather than a civil hull.
    private const int WarshipOneIn = 4;

    private static readonly string[] CivilRoles = { "Cargo", "Passenger", "Luxury Passenger" };

    /// <summary>One or two picks over <paramref name="routes"/> offered routes, none where there are none. With a
    /// <paramref name="home"/> nation (a career port's) most hulls wear it, on its classes where it has any. Without one a
    /// hull wears its class's nation where that is a faction. Either way a seeded minority wears another nation or a corporation.</summary>
    public static IReadOnlyList<Pick> Choose(ulong seed, int routes, string? home, IEnumerable<ZeppelinClass> classes, IEnumerable<Faction> factions)
    {
        var all = classes.OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        var others = factions.Where(f => f.Kind is FactionKind.Nation or FactionKind.Corporation).Select(f => f.Id).Order(StringComparer.Ordinal).ToList();
        if (routes <= 0 || all.Count == 0 || others.Count == 0)
            return Array.Empty<Pick>();

        var dice = CareerDice.For(seed, Stream);
        int draw = 0;
        int count = dice.Range(draw++, 1, Math.Min(MaxHulls, routes));
        var free = Enumerable.Range(0, routes).ToList();
        var civil = all.Where(c => CivilRoles.Contains(c.Role)).ToList();
        var warships = all.Except(civil).ToList();
        var picks = new List<Pick>();
        for (int i = 0; i < count; i++)
        {
            int route = free[dice.Range(draw++, 0, free.Count - 1)];
            free.Remove(route);
            bool warship = dice.Range(draw++, 1, WarshipOneIn) == 1;
            var pool = (warship && warships.Count > 0) || civil.Count == 0 ? warships : civil;
            bool minority = dice.Range(draw++, 1, MinorityOneIn) == 1;
            string Other(string? not) => others.Where(o => o != not).ElementAt(dice.Range(draw++, 0, others.Count(o => o != not) - 1));
            ZeppelinClass Of(List<ZeppelinClass> from) => from[dice.Range(draw++, 0, from.Count - 1)];
            if (home != null)
            {
                string owner = minority ? Other(home) : home;
                var own = pool.Where(c => c.Nation == owner).ToList();
                picks.Add(new Pick(route, Of(own.Count > 0 ? own : pool).Name, owner));
            }
            else
            {
                var cls = Of(pool);
                picks.Add(new Pick(route, cls.Name, minority || !others.Contains(cls.Nation) ? Other(cls.Nation) : cls.Nation));
            }
        }

        return picks;
    }

    /// <summary>The record a traffic hull flies: <paramref name="cls"/> on <paramref name="borrowed"/>'s route, awake, its
    /// broadside aimed at the player once a player's fire engages it.</summary>
    public static ZeppelinDef Record(ZeppelinClass cls, ZeppelinDef borrowed, int index) =>
        ZeppelinRigger.Record(cls, borrowed) with { Node = $"{NodePrefix}{index}_{cls.Name}", Deactivated = false, Targets = new[] { "player" } };

    /// <summary>Builds <paramref name="hull"/>'s model under <paramref name="parent"/> in its owner's colours, the player's repaint where there is
    /// one. Null where its model does not build.</summary>
    public static Node3D? Build(TrafficHull hull, Node3D parent, AnimRuntime world, TextureArchive? decals, ulong seed)
    {
        var owner = hull.Owner with { Paint = Factions.Shipped.PaintOf(hull.Owner.Id) };
        return hull.Class.Name == CargoHull.Node ? CargoHull.Build(parent, world, owner, decals, seed, hull.Hull.Def.Node)
            : CargoHull.Build(hull.Class, parent, world, owner, logo: CargoHull.LogoOf(owner, decals), node: hull.Hull.Def.Node);
    }

    /// <summary>One pick: the index of the route it flies among the offered ones, its class's name and its owner's faction id.</summary>
    public readonly record struct Pick(int Route, string Class, string Owner);
}
