using System.Collections.Generic;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>The strategic map's five regions, easiest first (decision 8).</summary>
public enum CareerRegion
{
    Hawaii,
    Northwest,
    Hollywood,
    Colorado,
    Manhattan,
}

/// <summary>
/// One port the zeppelin can moor at, one per world of the install (decision 4). Its contracts fly
/// <see cref="World"/>, a chapter folder. Its <see cref="Nation"/> is the map nation it lies in, the
/// <see cref="Factions"/> id that owns it and is the law there (the polygons' own, docs/architecture/Session.md).
/// A <see cref="Lawless"/> port answers to no one: no law's fee, never closed, never refused.
/// </summary>
public sealed record Port(string Id, string Name, string World, CareerRegion Region, double Lat, double Lon, bool Shipyard, string Nation, bool Lawless = false);

/// <summary>
/// The eight ports, a static table. Positions are the design's Legends places where a world's
/// missions sit; the rest are the plan's proposals (<c>docs/PLAN-career-zeppelin-travel.md</c>, A1).
/// </summary>
public static class CareerPorts
{
    /// <summary>The world a new career, and a version 2 save, is moored on: Hawaii's.</summary>
    public const string StartWorld = "C3";

    /// <summary>Every port in table order, the start port first. A save keys each by <see cref="Port.Id"/>,
    /// so an id never changes.</summary>
    public static IReadOnlyList<Port> All { get; } = new[]
    {
        new Port("kapuai", "Kapuai Islands", StartWorld, CareerRegion.Hawaii, 12.95, -160.43, false, "Kingdom of Hawaii"),
        new Port("neah-bay", "Neah Bay", "C1", CareerRegion.Northwest, 48.37, -124.62, false, "Pacifica"),
        new Port("la-push", "La Push", "C1B", CareerRegion.Northwest, 47.91, -124.64, false, "Pacifica"),
        new Port("astoria", "Astoria", "C1C", CareerRegion.Northwest, 46.19, -123.83, false, "Pacifica"),
        new Port("hollywood", "Hollywood", "C2", CareerRegion.Hollywood, 34.14, -118.26, true, "Nation of Hollywood"),
        new Port("catalina", "Catalina", "C2B", CareerRegion.Hollywood, 33.34, -118.33, false, "Nation of Hollywood"),
        new Port("sky-haven", "Sky Haven", "C4", CareerRegion.Colorado, 37.84, -107.91, true, "Colorado Free State", Lawless: true),
        new Port("manhattan", "Manhattan", "C5", CareerRegion.Manhattan, 40.77, -74.01, true, "Empire State"),
    };

    /// <summary>The port a new career starts moored at.</summary>
    public static Port Start => All[0];

    /// <summary>The port with <paramref name="id"/>, or null.</summary>
    public static Port? Of(string id) => All.FirstOrDefault(p => p.Id == id);
}

/// <summary>
/// What a career remembers of one port: its shelf, recruit pool and board, kept whether or not the
/// gang is moored there (decision 5). Each rolls on the port's own <see cref="Seed"/>.
/// </summary>
public sealed class PortState
{
    internal PortState(Port port, ulong careerSeed)
    {
        Port = port;

        // The start port keeps the career's own seed, so a version 2 save and phase 2's rolls stand.
        Seed = port == CareerPorts.Start ? careerSeed : CareerDice.For(careerSeed, "port-" + port.Id).Next(0);
        Board = new ContractBoard(port);
    }

    public Port Port { get; }

    public PortShelf Shelf { get; } = new();

    /// <summary>This week's candidates for hire at this port.</summary>
    public RecruitPool Recruits { get; } = new();

    public ContractBoard Board { get; }

    /// <summary>The seed this port's shelf, pool and board draw on.</summary>
    internal ulong Seed { get; }
}
