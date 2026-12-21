using System.Collections.Generic;
using CSVM.Flight.Hangar;
using CSVM.Mech3;

namespace CSVM.UI.Menu.Original;

/// <summary>One chapter row of the Original Free Flight screen: the shared roster's code. The screen
/// names it with <see cref="MenuChapters.Name"/>.</summary>
public readonly record struct OriginalChapter(string Code);

/// <summary>One airframe row: the display name and the planes.zbd node the launch builds.</summary>
public readonly record struct OriginalAirframe(string Name, string Node);

/// <summary>
/// The two rosters the Original Free Flight screen lists. The chapters are the shared
/// <see cref="MenuChapters"/> roster. The airframes are the eleven stock names in the string
/// table's own order. The Instant Action decode resolves them to nodes, so the name-to-node map
/// has one home. The saved custom planes are appended by
/// <see cref="OriginalPresentation.Roster"/> through the shared player setup's roster rule.
/// </summary>
public static class OriginalRosters
{
    private static readonly string[] AirframeNames =
    {
        "Autogyro", "Hellhound", "Balmoral", "Bloodhawk", "Brigand", "Devastator",
        "Firebrand", "Fury", "Kestrel", "Peacemaker", "Warhawk",
    };

    /// <summary>Every Free Flight chapter, in the shared roster's order.</summary>
    public static IReadOnlyList<OriginalChapter> Chapters { get; } = BuildChapters();

    /// <summary>The eleven stock airframes with their nodes.</summary>
    public static IReadOnlyList<OriginalAirframe> Airframes { get; } = BuildAirframes();

    /// <summary>The roster every picker reads: the eleven stock airframes, then the
    /// saved customs, each flying its airframe's stock node.</summary>
    public static IReadOnlyList<MenuAircraft> Roster(IReadOnlyList<CSVM.Flight.Hangar.CustomPlaneDef> customs)
    {
        var stock = new List<(string Name, string Node)>(Airframes.Count);
        foreach (var airframe in Airframes)
        {
            stock.Add((airframe.Name, airframe.Node));
        }

        return PlayerSetupFeature.BuildRoster(stock, customs, StockAirframes.Node);
    }

    /// <summary>The row of the saved custom plane named <paramref name="name"/>, or -1. A stock row
    /// of the same name is not it.</summary>
    public static int IndexOfBuild(IReadOnlyList<MenuAircraft> roster, string name)
    {
        System.ArgumentNullException.ThrowIfNull(roster);
        for (int i = 0; i < roster.Count; i++)
        {
            if (roster[i].IsCustom && roster[i].Name == name)
            {
                return i;
            }
        }

        return -1;
    }

    private static IReadOnlyList<OriginalChapter> BuildChapters()
    {
        var rows = new List<OriginalChapter>();
        foreach (var chapter in MenuChapters.All)
        {
            rows.Add(new OriginalChapter(chapter.Code));
        }

        return rows;
    }

    private static IReadOnlyList<OriginalAirframe> BuildAirframes()
    {
        var rows = new List<OriginalAirframe>();
        foreach (string name in AirframeNames)
        {
            if (InstantAction.PlaneNodeFor(name) is { } node)
            {
                rows.Add(new OriginalAirframe(name, node));
            }
        }

        return rows;
    }
}
