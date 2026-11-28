using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's gang roster, the door from the main menu. The saved gangs stand down the left page, a
/// press opening one, and the new gang's name box with START on the right. Its words and the name rule
/// are those of <see cref="CareerRosterContent"/>.
/// </summary>
internal sealed class CareerRosterPage : CareerScrapbookPage
{
    public const string GangRowPrefix = "CR_GANG_";
    public const string NameKey = "CR_E_NAME";
    public const string StartKey = "CR_START";
    public const string RosterBackKey = "CR_BACK";

    private const int ListedGangs = 8;
    private const float BoxWidth = 220f;
    private const float BoxHeight = 22f;

    /// <summary>The roster of <paramref name="router"/>'s.</summary>
    public CareerRosterPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerRoster;

    /// <summary>The new gang's name as typed so far.</summary>
    public string Draft { get; set; } = string.Empty;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var gangs = Career.Careers.Take(ListedGangs).ToList();
        for (int i = 0; i < gangs.Count; i++)
        {
            rows.Add(ListRow(GangRowPrefix, i, CareerRosterContent.GangLabel(Career, gangs[i]), LeftX, BodyTop + (i * LinePitch)));
        }

        rows.Add(new OriginalRow(NameKey, Draft, OriginalRowKind.TextField, RightX, BodyTop + LinePitch,
            BoxWidth, BoxHeight, true, 0, null));
        rows.Add(Chrome.Plaque(StartKey, "START", 0, Career.NameRefusal(Draft) == null));
        rows.Add(Chrome.Corner(RosterBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, GangRowPrefix) is { } gang)
        {
            if (gang < Career.Careers.Count && Career.Open(Career.Careers[gang]))
            {
                // A pool left unpicked at a quit waits for its picks.
                Router.OpenBridgeOrSalvage();
            }

            return;
        }

        switch (row.Key)
        {
            case StartKey:
                if (Career.Start(Draft))
                {
                    Draft = string.Empty;
                    Router.OpenBridge();
                }

                break;
            case RosterBackKey:
                Back();
                break;
        }
    }

    /// <inheritdoc/>
    public override void Back()
    {
        Career.Close();
        Host.Open(OriginalScreen.TopLevel);
    }

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        Line(layers, "THE GANGS", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        if (Career.Careers.Count == 0)
        {
            Line(layers, "No gang flies yet.", LeftX, BodyTop, BodyFont, BoardInk.Detail);
        }

        Line(layers, "A NEW GANG", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "Name the gang:", RightX, BodyTop, SmallFont, BoardInk.Detail);
        if (CareerRosterContent.Refusal(Career, Draft) is { } refusal)
        {
            Line(layers, refusal, RightX, BodyTop + (LinePitch * 2.5f), SmallFont, BoardInk.Detail);
        }
    }

    /// <summary>Typed characters and Backspace into the name box; false when the frame typed nothing.</summary>
    public bool Type(MenuCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (commands.Typed.Length == 0 && !commands.Erase)
        {
            return false;
        }

        Draft = CareerRosterContent.Typed(Draft, commands.Typed, commands.Erase);
        return true;
    }
}
