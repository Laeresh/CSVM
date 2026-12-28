using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Hangar;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// REFIT's blueprint on the logbook's table, on the Hangar tab while its spread shows a plane's refit. The blue paper
/// lies where the sortie chart lies (<see cref="CareerSortiePage.Sheet"/>) over the dimmed strategic chart. On it stands
/// the plane's fixed top view in white lines (<see cref="HangarBlueprint"/>), drawn with linear filtering. Its pins mark
/// the engines, each gun slot's two muzzles (faded while the slot is empty), each wing's pylons and the armour. The slot
/// the work order has in hand lights its pins. A parts list beside the plane gives the engine and each gun slot in short
/// words, one line each (<see cref="CareerHangarContent.ShortEngineWords"/>), by their pins' marks.
/// </summary>
internal static class CareerRefitBlueprint
{
    /// <summary>The work order's slots in its order: the engine, the four gun slots, the armour, each wing's hardpoints
    /// and the paint.</summary>
    internal const int EngineSlot = 0;
    internal const int ArmourSlot = 5;
    internal const int LeftSlot = 6;
    internal const int RightSlot = 7;
    internal const int PaintSlot = 8;
    internal const int Slots = 9;

    // An empty gun slot's pins.
    private const float FadedPin = 0.45f;

    // The blueprint slot's frame round its body (slots.json).
    private const float Margin = 16f;
    private const float FrameWidth = 616f;
    private const float FrameHeight = 466f;

    // A pin as drawn and its head, a label's pitch, the gap between a pin and its label, and a label's room.
    private const float PinSize = 26f;
    private const float PinHead = 14.3f;
    private const float LabelPitch = 12f;
    private const float LabelGap = 4f;
    private const float LabelWidth = 150f;

    // The parts list's rows: a row's pitch.
    private const float ListPitch = 26f;

    // The veil over the strategic chart, the sortie frame's.
    private const float Veil = 0.36f;

    // The two title boxes and the weight bar in the slot's frame (slots.json).
    private static readonly (float X, float Y, float Width, float Height)[] Titles = { (39.3f, 376f, 175f, 50f), (401f, 376f, 175f, 50f) };
    private static readonly (float X, float Y, float Width, float Height) WeightBar = (417.7f, 415.2f, 141.7f, 5f);

    // A crowded pin's steps aside, each a head and a little more, tried in turn; dx points away from the centreline.
    private static readonly (int X, int Y)[] Aside =
        { (0, 0), (1, 0), (0, -1), (0, 1), (1, -1), (1, 1), (2, 0), (-1, 0), (2, -1), (2, 1), (0, -2), (0, 2), (3, 0) };

    private static readonly BoardTint Chalk = new(230, 238, 245);
    private static readonly BoardTint PinInk = new(36, 80, 122);
    private static readonly BoardTint FadedInk = new(70, 104, 138);

    /// <summary>The plane's picture on the paper, left of the parts list and clear of the title boxes at its foot. It has
    /// <see cref="HangarBlueprint"/>'s shape at half its pixels.</summary>
    internal static (float X, float Y, float Width, float Height) Drawing { get; } =
        (CareerSortiePage.Sheet.X + 14f, CareerSortiePage.Sheet.Y + 16f, HangarBlueprint.Width / 2f, HangarBlueprint.Height / 2f);

    /// <summary>The parts list's column, right of the drawing on the paper.</summary>
    internal static (float X, float Y, float Width) Parts { get; } =
        (Drawing.X + Drawing.Width + 8f, Drawing.Y + 4f, CareerSortiePage.Sheet.X + CareerSortiePage.Sheet.Width - (Drawing.X + Drawing.Width + 8f) - 8f);

    /// <summary>The plane's pose on the blueprint: its build on its airframe, or its mod's.</summary>
    public static HangarPreviewPose Pose(PlaneInstance plane) =>
        HangarPreviewPose.Of((plane ?? throw new ArgumentNullException(nameof(plane))).Build, plane.Build.Airframe, plane.Build.ModAirframe);

    /// <summary>A part's spot on the board: <paramref name="pixel"/> of <paramref name="view"/>'s picture in the drawing.</summary>
    public static (float X, float Y) OnBoard(BlueprintView view, (float X, float Y) pixel) =>
        (Drawing.X + (pixel.X * Drawing.Width / view.Width), Drawing.Y + (pixel.Y * Drawing.Height / view.Height));

    /// <summary>The strategic chart on the table under the blueprint, as under the sortie chart, its zeppelin bobbing on
    /// <paramref name="motion"/>.</summary>
    public static void ComposeTable(CareerFeature career, BoardLayers table, LogbookMotion? motion = null)
    {
        ArgumentNullException.ThrowIfNull(career);
        if (career.Current is { } state)
        {
            CareerChartPage.Sheets.Compose(table, state.Voyage.Moored, null, motion);
        }
    }

    /// <summary>Plane <paramref name="index"/>'s blueprint over the veil: the paper and the title boxes. Then come its top
    /// view, pins and parts list once <see cref="HangarBlueprint.For"/> has them, else its condition report. The pins and
    /// parts row of work order slot <paramref name="selected"/> are lit. Under <paramref name="unroll"/> the paper is part
    /// way out behind the sortie sheet's roll, and what lies on it waits.</summary>
    public static void Compose(CareerState state, int index, BoardLayers layers, int? selected = null, float unroll = 1f)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(layers);
        var sheet = CareerSortiePage.Sheet;
        float left = sheet.X - Margin, top = sheet.Y - Margin, fade = unroll < 1f ? 0f : 1f;
        var plane = state.Planes[index];
        layers.Fills.Add(new BoardFill(0f, RailHeight, BoardFit.WideWidth, BoardFit.AuthoredHeight - RailHeight, 26, 15, 8, Veil));
        if (LogbookMotion.Unrolled(Picture("blueprint", left, top, FrameWidth, FrameHeight), left + (FrameWidth * unroll)) is { } paper)
        {
            layers.Pictures.Add(paper);
        }

        if (unroll < 1f)
        {
            layers.Pictures.Add(Picture("sortie_roll", left + (CareerSortiePage.RollAt * unroll), CareerSortiePage.RollTop, 47f, 469f));
        }

        // A page's fills draw under its pictures, so the marks on the paper lie on a page of their own, the pins on another.
        var marks = new BoardLayers { AuthoredWidth = BoardFit.WideWidth, Fade = fade };
        var heads = new BoardLayers { AuthoredWidth = BoardFit.WideWidth, Fade = fade };
        var bill = HangarEconomy.Price(plane.Build);
        var titles = new[]
        {
            new[] { Lines.Text("career_refit.refit_sheet"), plane.Build.Name, state.Name },
            new[] { Lines.Text("career_refit.weight"), Lines.Format("career_refit.weight_of", bill.Total.Weight, bill.Capacity) },
        };
        for (int t = 0; t < Titles.Length; t++)
        {
            var box = Titles[t];
            for (int n = 0; n < titles[t].Length; n++)
            {
                marks.Lines.Add(new BoardLine(titles[t][n], left + box.X, top + box.Y + 5f + (n * LabelPitch), box.Width, DetailSize, BoardInk.Row,
                    Justify: BoardJustify.Center, Bold: n == 0, Colour: Chalk));
            }
        }

        float load = bill.Capacity > 0 ? Math.Clamp(bill.Total.Weight / (float)bill.Capacity, 0f, 1f) : 0f;
        marks.Fills.Add(new BoardFill(left + WeightBar.X, top + WeightBar.Y, WeightBar.Width * load, WeightBar.Height, Chalk.R, Chalk.G, Chalk.B));
        if (HangarBlueprint.For(Pose(plane)) is not { } shot)
        {
            marks.Lines.Add(new BoardLine(string.Join("\n", CareerHangarContent.FitLines(plane)), Drawing.X + 20f, Drawing.Y + 20f, Drawing.Width,
                DetailSize, BoardInk.Row, Leading: LabelPitch + 3f, Colour: Chalk));
        }
        else
        {
            // Halved onto the board, so it is sampled smoothly, as a turned card is.
            var drawing = new BoardLayers { AuthoredWidth = BoardFit.WideWidth, Linear = true, Fade = fade };
            if (shot.Picture is { } picture)
            {
                drawing.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Held, "blueprint:" + Pose(plane).Node, 1, picture),
                    Drawing.X, Drawing.Y, Width: Drawing.Width, Height: Drawing.Height));
            }

            layers.AddPage(drawing, 0f);
            ComposePins(marks, heads, plane, shot, selected);
        }

        layers.AddPage(marks, 0f);
        layers.AddPage(heads, 0f);
    }

    // The pins, each clear of those placed before it on a leader from its part; the selected slot's lit, an empty gun
    // slot's faded. Then the parts list, and each label beside its part.
    private static void ComposePins(BoardLayers marks, BoardLayers heads, PlaneInstance plane, Blueprint shot, int? selected)
    {
        var build = plane.Build;
        var pins = shot.Pins(build.LeftHardpoints, build.RightHardpoints);
        (float X, float Y) At((float X, float Y) pixel) => OnBoard(shot.View, pixel);
        float middle = At((shot.View.Width / 2f, 0f)).X;
        var placed = new List<(float X, float Y)>();
        var list = new List<(int Slot, string Mark, string Words, bool Faded)>();
        var labels = new List<(string Text, (float X, float Y) At, BoardJustify Justify)>();

        void Pin((float X, float Y) at, string mark, int slot, bool faded = false)
        {
            float step = PinHead + 2f, side = at.X >= middle ? 1f : -1f;
            var spot = at;
            foreach (var (dx, dy) in Aside)
            {
                var tried = (at.X + (side * dx * step), at.Y + (dy * step));
                if (!placed.Any(p => Math.Abs(p.X - tried.Item1) < step && Math.Abs(p.Y - tried.Item2) < step))
                {
                    spot = tried;
                    break;
                }
            }

            placed.Add(spot);
            if (spot != at)
            {
                Line(marks, at, spot);
            }

            ComposePin(heads, spot, mark, slot == selected, faded);
        }

        void Group(IReadOnlyList<(float X, float Y)> points, string mark, int slot, string words, bool faded)
        {
            foreach (var point in points)
            {
                Pin(At(point), mark, slot, faded);
            }

            if (points.Count > 0)
            {
                list.Add((slot, mark, words, faded));
            }
        }

        // The armour's pin at the middle of the bounds, its zones' labels round them.
        var nose = At(pins.Nose);
        var tail = At(pins.Tail);
        var port = At(pins.LeftArmour);
        var starboard = At(pins.RightArmour);
        Pin(((port.X + starboard.X) / 2f, (nose.Y + tail.Y) / 2f), "A", ArmourSlot);
        Group(pins.Engines, "E", EngineSlot, CareerHangarContent.ShortEngineWords(plane), faded: false);
        for (int slot = 0; slot < pins.Guns.Count; slot++)
        {
            Group(pins.Guns[slot], (slot + 1).ToString(CultureInfo.InvariantCulture), slot + 1, CareerHangarContent.ShortGunWords(plane, slot), build.Guns[slot].IsEmpty);
        }

        foreach (var (wing, slot) in new[] { (pins.LeftWing, LeftSlot), (pins.RightWing, RightSlot) })
        {
            if (wing.Count == 0)
            {
                continue;
            }

            foreach (var (pixel, fitted) in wing)
            {
                var spot = At(pixel);
                marks.Fills.Add(new BoardFill(spot.X - 3f, spot.Y - 3f, 6f, 6f, Chalk.R, Chalk.G, Chalk.B, Border: !fitted));
            }

            Pin((wing.Average(p => At(p.At).X), wing.Max(p => At(p.At).Y) + PinHead), "H", slot);
        }

        // The nose's words above it. Under the tail stand each wing's armour beside the tail's, from its own wingtip, and
        // each wing's hardpoints under its armour.
        float foot = tail.Y + 2f;
        labels.Add((Lines.Format("career_refit.nose", CareerHangarContent.ZoneWords(plane, ArmourZone.Nose)), (nose.X, nose.Y - LabelPitch - 2f), BoardJustify.Center));
        labels.Add((Lines.Format("career_refit.tail", CareerHangarContent.ZoneWords(plane, ArmourZone.Tail)), (tail.X, foot), BoardJustify.Center));
        labels.Add((Lines.Format("career_refit.left_wing", CareerHangarContent.ZoneWords(plane, ArmourZone.LeftWing)), (port.X, foot), BoardJustify.Left));
        labels.Add((Lines.Format("career_refit.right_wing", CareerHangarContent.ZoneWords(plane, ArmourZone.RightWing)), (starboard.X, foot), BoardJustify.Right));
        labels.Add((Lines.Format("career_refit.left_hardpoints_count", build.LeftHardpoints), (port.X, foot + LabelPitch), BoardJustify.Left));
        labels.Add((Lines.Format("career_refit.right_hardpoints_count", build.RightHardpoints), (starboard.X, foot + LabelPitch), BoardJustify.Right));
        ComposeList(heads, list, selected);
        ComposeLabels(heads, labels);
    }

    // The parts list: a row a part, its pin's mark on a small pin and its words beside on one line, the selected row lit.
    private static void ComposeList(BoardLayers heads, List<(int Slot, string Mark, string Words, bool Faded)> list, int? selected)
    {
        float y = Parts.Y;
        Write(heads, Lines.Text("career.parts"), Parts.X, y, Parts.Width, DetailSize, bold: true, Chalk);
        y += LabelPitch + 8f;
        foreach (var (slot, mark, words, faded) in list)
        {
            if (slot == selected)
            {
                heads.Fills.Add(new BoardFill(Parts.X - 3f, y - 7f, Parts.Width + 6f, ListPitch - 2f, Chalk.R, Chalk.G, Chalk.B, 0.2f));
            }

            ComposePin(heads, (Parts.X + (PinSize / 2f), y - 6f + (PinSize / 2f)), mark, slot == selected, faded);
            Write(heads, words, Parts.X + PinSize + 2f, y, Parts.Width - PinSize - 2f, DetailSize, bold: false, Chalk);
            y += ListPitch;
        }
    }

    // A pin's head on its spot with its mark, the digit's middle on the head's: frame 1 while lit, faded for an empty slot.
    private static void ComposePin(BoardLayers layers, (float X, float Y) spot, string mark, bool lit, bool faded)
    {
        float type = ChromeType.Size(ChromeSize.Readout), opacity = faded ? FadedPin : 1f;
        layers.Pictures.Add(Picture("slot_pin", spot.X - (PinSize / 2f), spot.Y - (PinSize / 2f), 40f, 40f, frame: lit ? 1 : 0, drawnWidth: PinSize, drawnHeight: PinSize)
            with
        { Opacity = opacity });
        layers.Lines.Add(new BoardLine(mark, spot.X - (PinSize / 2f), spot.Y - type + (type * BoardLine.CapsMiddle), PinSize, type, BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: faded ? FadedInk : PinInk));
    }
    // Each label at its spot, moved down a pitch at a time while it would cover one placed before it, and held on the paper.
    private static void ComposeLabels(BoardLayers layers, List<(string Text, (float X, float Y) At, BoardJustify Justify)> labels)
    {
        var placed = new List<(float X0, float Y0, float X1, float Y1)>();
        foreach (var (text, at, justify) in labels)
        {
            float shift = justify switch { BoardJustify.Center => LabelWidth / 2f, BoardJustify.Right => LabelWidth, _ => 0f };
            float x = Math.Clamp(at.X - shift, Drawing.X - 10f, Drawing.X + Drawing.Width + 10f - LabelWidth);
            float y = Math.Clamp(at.Y, Drawing.Y - LabelPitch, Drawing.Y + Drawing.Height + LabelPitch);
            float inked = Math.Min(LabelWidth, text.Length * DetailSize * 0.55f);
            float x0 = x + ((LabelWidth - inked) * shift / LabelWidth);
            for (int step = 0; step < 6 && placed.Any(p => x0 < p.X1 && x0 + inked > p.X0 && y < p.Y1 && y + LabelPitch > p.Y0); step++)
            {
                y += LabelPitch;
            }

            placed.Add((x0, y, x0 + inked, y + LabelPitch));
            layers.Lines.Add(new BoardLine(text, x, y, LabelWidth, DetailSize, BoardInk.Row, Justify: justify, Colour: Chalk));
        }
    }

    private static void Line(BoardLayers layers, (float X, float Y) from, (float X, float Y) to) =>
        layers.Strokes.Add(new BoardStroke(from.X, from.Y, to.X, to.Y, Chalk.R, Chalk.G, Chalk.B) { Width = 1f, Smooth = true });
}
