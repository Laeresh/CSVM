using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Net;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// A career host's co-op page, reached by the Chart's CO-OP plaque: the logbook's table and one clipboard. It lists the
/// players and holds one switch per seated guest machine for its leave to act (<see cref="CoopHostFlow.GuestActs"/>).
/// Under the board it opens or closes the network. CHART, or Back, goes back to the Chart.
/// </summary>
internal sealed class CareerCoopPage
{
    /// <summary>HOST CO-OP or CLOSE NETWORK under the board, the career's co-op door.</summary>
    public const string NetworkKey = "LB_HOST_COOP";

    /// <summary>The plaque back to the Chart.</summary>
    public const string ChartKey = "LB_COOP_CHART";

    /// <summary>A guest machine's switch for its leave to act, ahead of its place among <see cref="GuestNames"/>.</summary>
    public const string GuestsKey = "LB_GUESTS_ACT_";

    // The player list's line pitch, the switches' top under the longest list, and their pitch and height.
    private const float LinePitch = 24f;
    private const float SwitchTop = 44f + (4f * LinePitch) + 18f;
    private const float SwitchPitch = 34f;
    private const float SwitchHeight = 26f;

    private readonly IOriginalScreenHost _host;
    private readonly CareerLogbookChrome _chrome;
    private readonly Func<NetPlayFeature?> _net;
    private readonly CareerClipboard<CoopSheet> _clip;

    /// <summary>The host's co-op page over <paramref name="net"/>'s door, drawn with <paramref name="chrome"/>.</summary>
    public CareerCoopPage(IOriginalScreenHost host, CareerLogbookChrome chrome, Func<NetPlayFeature?> net)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        _net = net ?? throw new ArgumentNullException(nameof(net));
        _clip = new("LB_COOP_LIST", chrome);
    }

    // The clipboard shows its top sheet alone.
    private enum CoopSheet
    {
        Session,
    }

    /// <summary>The switch of guest machine <paramref name="guest"/>, its place among <see cref="GuestNames"/>.</summary>
    public static string GuestKey(int guest) => GuestsKey + guest.ToString(CultureInfo.InvariantCulture);

    /// <summary>A co-op host's seated guest machines by callsign, each machine's first seat, in seating order; none off a host's door.</summary>
    public static IReadOnlyList<string> GuestNames(NetPlayFeature? door) => door is { IsCoopHost: true }
        ? door.CoopGuests.Where(g => g.Local == 0).Select(g => g.Name).ToList()
        : Array.Empty<string>();

    /// <summary>The player list of <paramref name="door"/>: the host, then every seat it gave a guest, by player number.</summary>
    public static List<string> Lines(NetPlayFeature door)
    {
        ArgumentNullException.ThrowIfNull(door);
        var lines = new List<string>();
        if (!door.IsCoopHost)
        {
            return lines;
        }

        lines.Add(Utils.Lines.Format("career.player_1", door.Identity.PlayerName));
        foreach (var guest in door.CoopGuests)
        {
            lines.Add(Utils.Lines.Format("career.player_seat", guest.Slot + 1, string.IsNullOrWhiteSpace(guest.Name) ? Utils.Lines.Text("career.guest") : guest.Name.Trim()));
        }

        return lines;
    }

    /// <summary>One switch per guest machine on the sheet, then HOST CO-OP or CLOSE NETWORK and CHART under the board.
    /// A guest with no callsign has nothing its leave could be kept under, so its switch greys.</summary>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var door = _net();
        var names = GuestNames(door);
        for (int i = 0; i < names.Count; i++)
        {
            bool named = !string.IsNullOrWhiteSpace(names[i]);
            string who = named ? names[i].Trim().ToUpperInvariant() : Utils.Lines.Text("career.guest_caps");
            string label = door!.HostFlow.GuestActs(names[i]) ? Utils.Lines.Format("career.acts_on", who) : Utils.Lines.Format("career.acts_off", who);
            rows.Add(new OriginalRow(GuestKey(i), label, OriginalRowKind.TextButton, CareerClipboard<CoopSheet>.WritingX,
                CareerClipboard<CoopSheet>.Sheet.Y + SwitchTop + (i * SwitchPitch), CareerClipboard<CoopSheet>.WritingWidth, SwitchHeight, named, 0, null));
        }

        // A door the games list opened stays its own, greyed here as the cabin greys its HOST CO-OP.
        rows.Add(CareerClipboard<CoopSheet>.Plaque(NetworkKey, door is { IsCoopHost: true } ? CoopDoorText.CloseNetworkButton : CoopDoorText.HostCoopButton, 0, 2,
            door is { IsCoopHost: true } || door?.Stage is NetDoorStage.Shut or NetDoorStage.Failed));
        rows.Add(CareerClipboard<CoopSheet>.Plaque(ChartKey, Utils.Lines.Text("career.chart"), 1, 2, true));
    }

    /// <summary>A guest's switch turns its leave on or off.</summary>
    public void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var door = _net();
        if (OriginalWidgets.Indexed(row.Key, GuestsKey) is { } guest && GuestNames(door).ElementAtOrDefault(guest) is { } name)
        {
            door!.HostFlow.SetGuestActs(name, !door.HostFlow.GuestActs(name));
        }
    }

    /// <summary>The table, the clipboard with the player list and the switches, the plaques and the host band.</summary>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        CareerLogbookChrome.ComposeTable(null, layers);
        var writing = _clip.Compose(layers);
        var door = _net();
        var lines = door == null ? new List<string>() : Lines(door);
        CareerClipboard<CoopSheet>.Heading(writing, Utils.Lines.Text("career.co_op"), lines.Count > 0
            ? Utils.Lines.Format("career.of_players", lines.Count, NetPlayFeature.CoopHumans) : string.Empty);
        float y = CareerClipboard<CoopSheet>.Sheet.Y + 44f;
        foreach (string line in lines)
        {
            Write(writing, line, CareerClipboard<CoopSheet>.WritingX, y, CareerClipboard<CoopSheet>.WritingWidth, RowSize, bold: false);
            y += LinePitch;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            _chrome.ComposePlaque(rows[i], i == focus && !_host.DialogOpen, writing);
        }

        _clip.Lay(layers, writing);
        if (door is { IsCoopHost: true })
        {
            OriginalCampaignScreen.ComposeBand(CoopDoorText.HostBand(door), layers, BoardFit.AuthoredHeight - 8f);
        }
    }
}
