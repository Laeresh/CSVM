using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.Net;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// A co-op guest's page while its host flies a career (phase 6 C23, decision 13): the logbook's table and one clipboard.
/// It names the session and, once the host has flown a sortie, this guest's result: the kills and the fee. Everything
/// comes off the door's latest flow (<see cref="NetPlayFeature.FollowsCareer"/>). FLIGHT LOG opens the host's career
/// read-only on its tabs, whose Chart closes back here (G68). LEAVE, or Back, asks before the guest leaves the session.
/// </summary>
internal sealed class CareerGuestPage
{
    /// <summary>The plaque that leaves the session.</summary>
    public const string LeaveKey = "LB_GUEST_LEAVE";

    /// <summary>The plaque that opens the host's career on the Chart, live once its first save has arrived (G68).</summary>
    public const string LogKey = "LB_GUEST_LOG";

    // The result's line pitch under the heading, and the gap above the result's block.
    private const float LinePitch = 24f;
    private const float ResultGap = 18f;

    private readonly IOriginalScreenHost _host;
    private readonly CareerLogbookChrome _chrome;
    private readonly Func<NetPlayFeature?> _net;
    private readonly CareerClipboard<GuestSheet> _clip;

    /// <summary>The guest page over <paramref name="net"/>'s door, drawn with <paramref name="chrome"/>.</summary>
    public CareerGuestPage(IOriginalScreenHost host, CareerLogbookChrome chrome, Func<NetPlayFeature?> net)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        _net = net ?? throw new ArgumentNullException(nameof(net));
        _clip = new("LB_GUEST_LIST", chrome);
    }

    // The clipboard shows its top sheet alone.
    private enum GuestSheet
    {
        Session,
    }

    /// <summary>The result a guest's flow carries, or null before its host has flown a sortie. It holds whether the
    /// primary was met, this guest's kills and the fee (<see cref="CoopHostFlow.ShowCareerResult"/>).</summary>
    public static (bool Met, int Kills, int Fee)? Result(CoopFlowMessage flow) =>
        flow.Screen == NetCoopScreen.Debrief ? (flow.Won, flow.Objectives, flow.Cash) : null;

    /// <summary>The lines the sheet writes for <paramref name="door"/>: the host's game, the state, then the result.</summary>
    public static List<string> Lines(NetPlayFeature door)
    {
        ArgumentNullException.ThrowIfNull(door);
        var lines = new List<string>();
        if (door.CoopFlow is not { } flow)
        {
            return lines;
        }

        lines.Add(Utils.Lines.Format("career.host", door.Advert is { } advert ? CoopDoorText.GameName(advert) : string.Empty));
        lines.Add(Utils.Lines.Format("career.players", flow.Humans));
        lines.Add(flow.Screen == NetCoopScreen.InMission ? Utils.Lines.Text("career.status_in_flight") : Utils.Lines.Text("career.status_waiting"));
        return lines;
    }

    /// <summary>The result's lines, empty before a sortie.</summary>
    public static List<string> ResultLines(CoopFlowMessage flow)
    {
        var lines = new List<string>();
        if (Result(flow) is { } result)
        {
            lines.Add(result.Met ? Utils.Lines.Text("career.mission_completed") : Utils.Lines.Text("career.mission_failed"));
            lines.Add(Utils.Lines.Format("career.kills", result.Kills));
            lines.Add(Utils.Lines.Format("career.fee", CareerWords.Money(result.Fee)));
        }

        return lines;
    }

    /// <summary>A career host's flow to player 2 of three, after a met sortie with four kills when <paramref name="result"/>.
    /// The pose's and the tests' guest door hears it (<see cref="NetDoorAid.CoopGuest"/>).</summary>
    public static CoopFlowMessage SampleFlow(bool result) =>
        new(result ? NetCoopScreen.Debrief : NetCoopScreen.Cabin, SessionAdvertMessage.NoMission, 0, 1, 0, 3, 0, result, 0, result ? 4 : 0, result ? 12_000 : 0);

    /// <summary>FLIGHT LOG, live while <paramref name="log"/>, and LEAVE under the board.</summary>
    public void BuildRows(List<OriginalRow> rows, bool log)
    {
        ArgumentNullException.ThrowIfNull(rows);
        rows.Add(CareerClipboard<GuestSheet>.Plaque(LogKey, Utils.Lines.Text("career.flight_log"), 0, 2, log));
        rows.Add(CareerClipboard<GuestSheet>.Plaque(LeaveKey, Utils.Lines.Text("career.leave"), 1, 2, true));
    }

    /// <summary>LEAVE asks first (<see cref="Back"/>).</summary>
    public void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Key == LeaveKey)
        {
            Back();
        }
    }

    /// <summary>Asks before leaving the session; Yes shuts the door, and the shell then follows it to the games list. A
    /// page with no joined door goes to the top level.</summary>
    public bool Back()
    {
        if (_net() is not { IsCoopGuest: true } net)
        {
            _host.Open(OriginalScreen.TopLevel);
            return true;
        }

        _host.RaiseDialog(CoopDoorText.LeaveQuestion, DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, Utils.Lines.Text("career.yes"), net.Close),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, Utils.Lines.Text("career.no"), null));
        return true;
    }

    /// <summary>The table, the clipboard with the session's lines and the result, and LEAVE.</summary>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        CareerLogbookChrome.ComposeTable(null, layers);
        var writing = _clip.Compose(layers);
        var net = _net();
        var flow = net?.CoopFlow;
        CareerClipboard<GuestSheet>.Heading(writing, Utils.Lines.Text("career.co_op"), flow is { } f ? Utils.Lines.Format("career.player_name", f.Slot + 1) : string.Empty);
        float x = CareerClipboard<GuestSheet>.WritingX, width = CareerClipboard<GuestSheet>.WritingWidth;
        float y = CareerClipboard<GuestSheet>.Sheet.Y + 44f;
        foreach (string line in net == null ? new List<string>() : Lines(net))
        {
            Write(writing, line, x, y, width, RowSize, bold: false);
            y += LinePitch;
        }

        var result = flow is { } shown ? ResultLines(shown) : new List<string>();
        if (result.Count > 0)
        {
            y += ResultGap;
            Write(writing, Utils.Lines.Text("career.last_sortie"), x, y, width, RowSize, bold: true);
            foreach (string line in result)
            {
                y += LinePitch;
                Write(writing, line, x, y, width, RowSize, bold: false);
            }
        }

        for (int i = 0; i < rows.Count; i++)
        {
            _chrome.ComposePlaque(rows[i], i == focus && !_host.DialogOpen, writing);
        }

        _clip.Lay(layers, writing);
    }
}
