using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.Net;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>The row of seat chips over a campaign board in the Original presentation's own space, drawn once a second seat has
/// joined. It shows no device and no pick status: the picks are the flight field's, and the local lobby's list names
/// devices.</summary>
internal static class CampaignSeatStrip
{
    // A remote guest's chip spans two pitches, since its tag carries the network mark.
    private const int RemoteChipPitches = 2;

    // A Ready chip's word is longer than the network mark and would wrap in two pitches.
    private const int ReadyChipPitches = 3;

    // The focused chip's lit cell over the strip's ground: which seat's flight check is the one on
    // show.
    private const byte Lit = 0xFF;
    private const float LitAlpha = 0.22f;

    // The strip's ground: dark under every chip, since the four identity colours are light. The
    // Instant Action paper needs a more opaque plate than a painted panel does to hold them.
    private const float GroundAlpha = 0.45f;
    private const float GroundOnPaper = 0.72f;

    // A Ready chip's cell, a green wash over the dark ground so the mark reads before its word.
    private const byte ReadyRed = 0x30;
    private const byte ReadyGreen = 0xB0;
    private const byte ReadyBlue = 0x40;
    private const float ReadyAlpha = 0.45f;

    /// <summary>The strip for <paramref name="seats"/> players at this machine, or null below two chips, so a solo campaign
    /// shows the authored screen alone. A co-op <paramref name="guest"/>'s strip is the host's field. The chip of seat
    /// <paramref name="focus"/> is lit, −1 for none.
    /// ⚠ Pass <paramref name="onPaper"/> on the Instant Action screen. Its background is light, and a chip's colour reads
    /// only over a dark ground.</summary>
    public static BoardPanel? Panel(NetPlayFeature? net, bool guest, int seats, int focus, bool onPaper)
    {
        var chips = Chips(net, guest, seats);
        if (chips.Count < 2)
        {
            return null;
        }

        // A co-op guest's checks count its own players, and its chips the host's whole field.
        int current = focus;
        if (current >= 0 && guest && net is { IsCoopGuest: true, CoopFlow: { } flow })
        {
            current += flow.Slot;
        }

        int pitches = 0;
        foreach (var chip in chips)
        {
            pitches += chip.Pitches;
        }

        float width = pitches * SeatStrip.Pitch;
        float left = BoardFit.AuthoredWidth - SeatStrip.Inset - width;
        float top = SeatStrip.Inset - SeatStrip.Pad;
        var fills = new List<BoardFill>(2)
        {
            new BoardFill(left - SeatStrip.Pad, top, width + (2f * SeatStrip.Pad), SeatStrip.Ground,
                0, 0, 0, onPaper ? GroundOnPaper : GroundAlpha),
        };

        var lines = new List<BoardLine>(chips.Count);
        float x = left;
        for (int i = 0; i < chips.Count; i++)
        {
            var chip = chips[i];
            float chipWidth = chip.Pitches * SeatStrip.Pitch;
            if (chip.Ready)
            {
                fills.Add(new BoardFill(x, top, chipWidth, SeatStrip.Ground, ReadyRed, ReadyGreen,
                    ReadyBlue, ReadyAlpha));
            }
            else if (chip.Local && chip.Seat == current)
            {
                fills.Add(new BoardFill(x, top, chipWidth, SeatStrip.Ground,
                    Lit, Lit, Lit, LitAlpha));
            }

            lines.Add(new BoardLine(chip.Text, x, SeatStrip.Inset, chipWidth,
                SeatStrip.Font, SeatStrip.Ink(chip.Seat), -1, false, BoardJustify.Center));
            x += chipWidth;
        }

        return new BoardPanel(fills, Array.Empty<BoardPicture>(), lines);
    }

    /// <summary>A seat's name on its chip: its callsign, else its player tag.</summary>
    public static string SeatName(int seat, string callsign) =>
        callsign.Trim() is { Length: > 0 } name ? name : NetSeats.PlayerTag(seat);

    /// <summary>The callsign a co-op host's seat goes by. Every other seat has none.</summary>
    public static string Callsign(NetPlayFeature? net, int seat) =>
        net is { IsCoopHost: true } open ? open.CoopSeatName(seat) : "";

    // The campaign strip's chips, player 1 first. A human at another machine takes a chip but no
    // pane, and its chip says so. In co-op a guest's chip says Ready instead once it is, as the
    // original lobby's list marks a player. A co-op guest's own strip is the host's field.
    private static List<SeatChip> Chips(NetPlayFeature? net, bool guest, int seats)
    {
        var chips = new List<SeatChip>(NetSeats.MaxPlayers);
        if (guest && net is { IsCoopGuest: true, CoopFlow: { } flow } joined)
        {
            for (int slot = 0; slot < Math.Min((int)flow.Humans, NetSeats.MaxPlayers); slot++)
            {
                int local = slot - flow.Slot;
                bool own = local >= 0 && local < joined.CoopSeats;
                bool ready = own ? joined.CoopReadyAt(local) : flow.IsReady(slot);
                chips.Add(Chip(slot, own, ready, joined.CoopSeatName(slot)));
            }

            return chips;
        }

        // A co-op host's own first seat goes by its callsign, as a lobby host's row does. A player
        // its cap sits out has no chip.
        int flown = net is { IsCoopHost: true } coopHost ? Math.Min(seats, coopHost.CoopSeats) : seats;
        for (int i = 0; i < flown; i++)
        {
            chips.Add(Chip(i, true, false, Callsign(net, i)));
        }

        if (net is { IsCoopHost: true } host)
        {
            foreach (var coop in host.CoopGuests)
            {
                if (chips.Count < NetSeats.MaxPlayers)
                {
                    chips.Add(Chip(chips.Count, false, coop.Ready, coop.Name));
                }
            }
        }

        return chips;
    }

    // A player with a callsign is chipped by it, the chip widened a pitch for every three
    // characters past the player tag's two.
    private static SeatChip Chip(int seat, bool own, bool ready, string callsign = "")
    {
        string mark = ready ? SeatStrip.ReadyMark : own ? "" : SeatStrip.RemoteMark;
        int pitches = ready ? ReadyChipPitches : mark.Length > 0 ? RemoteChipPitches : 1;
        string name = SeatName(seat, callsign);
        if (callsign.Trim().Length > 0)
        {
            pitches += (Math.Max(0, name.Length - 2) + 2) / 3;
        }

        return new SeatChip(name + mark, seat, pitches, own, ready);
    }

    // One chip: its words, its colour and how many pitches it spans. It also
    // says whether it is a seat at this machine, and whether it is Ready.
    private readonly record struct SeatChip(string Text, int Seat, int Pitches, bool Local, bool Ready);
}
