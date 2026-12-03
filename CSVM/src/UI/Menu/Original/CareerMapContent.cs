using System;
using System.Collections.Generic;
using System.Globalization;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's strategic map shows, pure over the career's state: a port's tag, the status lines in
/// the Atlantic and whether TRAVEL can go. The Chart, <see cref="CareerChartPage"/>, draws them.
/// </summary>
internal static class CareerMapContent
{
    /// <summary>Whether TRAVEL can go to the picked port: a pick whose trip has no refusal.</summary>
    public static bool CanTravel(CareerState state, int? pick)
    {
        ArgumentNullException.ThrowIfNull(state);
        return pick is { } at && state.Voyage.TripQuote(CareerPorts.All[at].Id).Refusal == null;
    }

    /// <summary>A port's tag lines. The trip's refusal is left out while the raiders' line stands for it.</summary>
    public static List<string> PortTag(CareerState state, Port port)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(port);
        var quote = state.Voyage.TripQuote(port.Id);
        var lines = new List<string> { port.Name, "Region: " + Words(port.Region) };
        if (quote.Days > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} day(s), fuel {1}", quote.Days, Money(quote.Fuel)));
        }

        lines.Add(string.Format(CultureInfo.InvariantCulture, "Threat floor {0}, shipyard {1}",
            state.Tunes.ThreatFloorOf(port.Region), port.Shipyard ? "yes" : "no"));

        // The map's mark of the Legends act: a port in the running or warned act's region names it (C22).
        if ((CareerBridgeContent.Act(state) ?? CareerBridgeContent.Warned(state)) is { } act && act.Act.Region == port.Region)
        {
            lines.Add(act.Outcome == ActOutcome.Running ? CareerBridgeContent.ActLine(act) : CareerBridgeContent.WarnedLine(act));
        }
        if (quote.Refusal != null && state.Jobs.PendingDefence == null)
        {
            lines.Add(quote.Refusal);
        }

        return lines;
    }

    /// <summary>The status lines above TRAVEL, the first drawn bold: the mooring, then the last trip's days and fuel. The
    /// raiders' line follows while a base defence is pending.</summary>
    public static List<string> StatusLines(CareerState state, Trip? trip)
    {
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<string> { "Moored at " + state.Voyage.Moored.Name };
        if (trip is { } made)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} day(s) passed on the way", made.Days));
            lines.Add("Fuel paid " + Money(made.Fuel));
        }

        if (state.Jobs.PendingDefence != null)
        {
            lines.Add("Raiders are closing in!");
        }

        return lines;
    }
}
