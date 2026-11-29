using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's bridge, its hub. The gang's lines and planes stand on the left page. The skip row and a
/// pending event sortie's row head the right, above the plaques to every other page, WAIT A DAY and SCUTTLE.
/// A pending event stands over it as the shell's message box. Its words are those of <see cref="CareerBridgeContent"/>.
/// </summary>
internal sealed class CareerBridgePage : CareerScrapbookPage
{
    public const string ContractsKey = "CB_CONTRACTS";
    public const string HangarKey = "CB_HANGAR";
    public const string LedgerKey = "CB_LEDGER";
    public const string PortKey = "CB_PORT";
    public const string WaitKey = "CB_WAIT";
    public const string SkipKey = "CB_SKIP";

    /// <summary>The bridge's row that flies the pending event sortie, under the skip row.</summary>
    public const string EventSortieKey = "CB_EVENT_SORTIE";
    public const string ScuttleKey = "CB_SCUTTLE";
    public const string BridgeBackKey = "CB_BACK";
    public const string CrewKey = "CB_CREW";
    public const string MapKey = "CB_MAP";

    // An event's message box buttons for its three choices; two take the outer pair.
    private static readonly (string Key, string Layout)[] EventSlots =
    {
        (OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey),
        (OriginalShell.DialogOkKey, CampaignBoards.DialogCenterKey),
        (OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey),
    };

    /// <summary>The bridge of <paramref name="router"/>'s.</summary>
    public CareerBridgePage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerBridge;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        // The skip to the next event heads the right page, above the plaques and WAIT A DAY.
        rows.Add(new OriginalRow(SkipKey, CareerBridgeContent.SkipLabel(state),
            OriginalRowKind.ListRow, RightX, BodyTop, RowWidth, RowHeight, !state.Finished, 0, null));
        if (CareerBridgeContent.EventSortie(state) is { } sortie)
        {
            rows.Add(new OriginalRow(EventSortieKey, sortie.Label, OriginalRowKind.ListRow,
                RightX, BodyTop + LinePitch, RowWidth, RowHeight, sortie.Live, 0, null));
        }

        rows.Add(Chrome.Plaque(MapKey, "MAP", -2));
        rows.Add(Chrome.Plaque(ContractsKey, "CONTRACTS", -1));
        rows.Add(Chrome.Plaque(HangarKey, "HANGAR", 0));
        rows.Add(Chrome.Plaque(CrewKey, "CREW", 1));
        rows.Add(Chrome.Plaque(PortKey, "PORT", 2));
        rows.Add(Chrome.Plaque(LedgerKey, "LEDGER", 3));
        rows.Add(Chrome.Plaque(WaitKey, "WAIT A DAY", 4, CareerBridgeContent.CanWait(state)));
        rows.Add(Chrome.Plaque(ScuttleKey, "SCUTTLE", 5));
        rows.Add(Chrome.Corner(BridgeBackKey, "MAIN MENU", right: true));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        switch (row.Key)
        {
            case ContractsKey:
                Host.Open(OriginalScreen.CareerContracts);
                break;
            case HangarKey:
                Host.Open(OriginalScreen.CareerHangar);
                break;
            case CrewKey:
                Router.OpenCrew();
                break;
            case LedgerKey:
                Host.Open(OriginalScreen.CareerLedger);
                break;
            case MapKey:
                Router.OpenMap();
                break;
            case PortKey:
                Router.OpenPort();
                break;
            case WaitKey:
                Career.Wait();
                AskEvent();
                break;
            case SkipKey when Career.TakeDefence():
                // A gang that cannot fly it lands on CONTRACTS, where ABANDON concedes the defence.
                FlyOrContracts();
                break;
            case SkipKey:
                Career.SkipToNextEvent();
                AskEvent();
                break;
            case EventSortieKey when Career.TakeEventSortie():
                // As the base defence: a gang that cannot fly it lands on CONTRACTS, where ABANDON declines it.
                FlyOrContracts();
                break;
            case ScuttleKey when Career.Current is { } state:
                AskScuttle(state.Name);
                break;
            case BridgeBackKey:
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
        if (Career.Current is not { } state)
        {
            return;
        }

        Line(layers, state.Name.ToUpperInvariant(), LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var lines = CareerBridgeContent.Lines(state);
        for (int i = 0; i < lines.Count; i++)
        {
            Line(layers, lines[i], LeftX, BodyTop + (i * LinePitch), BodyFont, BoardInk.Row);
        }

        // The career's end: the collectors' win with the hull down (CareerState.Finished).
        if (state.Finished)
        {
            Line(layers, "The collectors took the zeppelin.", LeftX, BodyTop + ((lines.Count + 1) * LinePitch), BodyFont, BoardInk.Alarm, bold: true);
            Line(layers, "The career is over; its pages stay to be read.", LeftX, BodyTop + ((lines.Count + 2) * LinePitch), SmallFont, BoardInk.Alarm);
        }

        Line(layers, "THE BRIDGE", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
    }

    /// <summary>Raises a pending event as the message box, one button a choice, unless a box already stands.
    /// The answer saves through CareerFeature.AnswerEvent. Back takes the last choice, as the box's Escape does.</summary>
    public void AskEvent()
    {
        if (Host.DialogOpen || Career.Current is not { } state || CareerBridgeContent.EventBox(state, EventSlots.Length) is not { } box)
        {
            return;
        }

        var slots = box.Choices == EventSlots.Length ? EventSlots : new[] { EventSlots[0], EventSlots[^1] };
        var answers = Enumerable.Range(0, box.Choices).Select(i => new OriginalDialogAnswer(slots[i].Key, slots[i].Layout,
            (i + 1).ToString(CultureInfo.InvariantCulture), () => Career.AnswerEvent(i))).ToArray();
        Host.RaiseDialog(box.Message, DialogIcon.Query, answers);
    }

    /// <summary>SCUTTLE asks first: the gang <paramref name="name"/> and its save are gone for good. The logbook's
    /// roster asks the same of a gang it has not opened.</summary>
    internal void AskScuttle(string name)
    {
        Host.RaiseDialog(
            "Scuttle " + name + "? The gang and its save are gone for good.",
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, "Scuttle", () =>
            {
                Career.Delete(name);
                Host.Open(OriginalScreen.CareerRoster);
            }),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, "Keep", null));
    }

    // The taken base defence's or event sortie's boards, else CONTRACTS when the gang cannot fly it.
    private void FlyOrContracts()
    {
        if (Career.Current!.Jobs.CanFlyContract)
        {
            Router.OpenSortie(CareerSortieDraft.Open(Career, Host.Data));
        }
        else
        {
            Host.Open(OriginalScreen.CareerContracts);
        }
    }
}
