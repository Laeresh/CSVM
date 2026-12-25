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

    /// <summary>A guest machine's switch for its leave to act, ahead of its place among <see cref="GuestMachines"/>.</summary>
    public const string GuestsKey = "LB_GUESTS_ACT_";

    /// <summary>The switch that lets the guests have the pictures the gang flies.</summary>
    public const string DecalsKey = "LB_COOP_DECALS";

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

    /// <summary>The switch of guest machine <paramref name="guest"/>, its place among <see cref="GuestMachines"/>.</summary>
    public static string GuestKey(int guest) => GuestsKey + guest.ToString(CultureInfo.InvariantCulture);

    /// <summary>A co-op host's seated guest machines, each machine's first seat, in seating order; none off a host's door.</summary>
    public static IReadOnlyList<CoopGuest> GuestMachines(NetPlayFeature? door) => door is { IsCoopHost: true }
        ? door.CoopGuests.Where(g => g.Local == 0).ToList()
        : Array.Empty<CoopGuest>();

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

    /// <summary>On a host's sheet the switch for custom decals, then one per guest machine; HOST CO-OP or CLOSE NETWORK and CHART stand under the board.</summary>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var door = _net();
        var guests = GuestMachines(door);
        void Switch(string key, string label, int at) => rows.Add(new OriginalRow(key, label, OriginalRowKind.TextButton, CareerClipboard<CoopSheet>.WritingX,
            CareerClipboard<CoopSheet>.Sheet.Y + SwitchTop + (at * SwitchPitch), CareerClipboard<CoopSheet>.WritingWidth, SwitchHeight, true, 0, null));
        if (door is { IsCoopHost: true })
        {
            Switch(DecalsKey, Utils.Lines.Text(door.HostFlow.AllowDecals ? "career.decals_on" : "career.decals_off"), 0);
        }

        for (int i = 0; i < guests.Count; i++)
        {
            string who = string.IsNullOrWhiteSpace(guests[i].Name) ? Utils.Lines.Text("career.guest_caps") : guests[i].Name.Trim().ToUpperInvariant();
            string label = Utils.Lines.Format(door!.HostFlow.GuestActs(guests[i].Peer) ? "career.acts_on" : "career.acts_off", who);
            Switch(GuestKey(i), label, i + 1);
        }

        // A door the games list opened stays its own, greyed here as the cabin greys its HOST CO-OP.
        rows.Add(CareerClipboard<CoopSheet>.Plaque(NetworkKey, door is { IsCoopHost: true } ? CoopDoorText.CloseNetworkButton : CoopDoorText.HostCoopButton, 0, 2,
            door is { IsCoopHost: true } || door?.Stage is NetDoorStage.Shut or NetDoorStage.Failed));
        rows.Add(CareerClipboard<CoopSheet>.Plaque(ChartKey, Utils.Lines.Text("career.chart"), 1, 2, true));
    }

    /// <summary>A guest's switch turns its leave on or off, and the decals' whether the guests are sent any.</summary>
    public void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var door = _net();
        if (row.Key == DecalsKey && door is { IsCoopHost: true })
        {
            door.HostFlow.AllowDecals = !door.HostFlow.AllowDecals;
        }
        else if (OriginalWidgets.Indexed(row.Key, GuestsKey) is { } guest && guest < GuestMachines(door).Count)
        {
            int peer = GuestMachines(door)[guest].Peer;
            door!.HostFlow.SetGuestActs(peer, !door.HostFlow.GuestActs(peer));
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
