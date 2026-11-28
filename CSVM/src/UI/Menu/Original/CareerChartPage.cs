using System;
using System.Collections.Generic;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Chart tab: the strategic map on the table below the rail, with the log closed. The
/// sheet, the nations, a city per port and the gang's zeppelin draw as the 4:3 map page draws them,
/// through <see cref="CareerMapPage.ChartSheets"/>'s wide window.
/// </summary>
internal sealed class CareerChartPage : CareerLogbookPage
{
    /// <summary>The Chart of <paramref name="router"/>'s.</summary>
    public CareerChartPage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerBridge, spread: false)
    {
    }

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is { } state)
        {
            CareerMapPage.ChartSheets.Compose(layers, Career.Nations, state.Voyage.Moored, null);
        }
    }
}
