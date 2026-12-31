using CSVM.Display;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>
/// Where a HUD layout puts each instrument on a pane, engine-free and stateless. Every rectangle is in
/// pane pixels, from the reading box, the pane size and the HUD scale (<see cref="HudMetrics"/>). A
/// null layout is the original's own formulas, so <see cref="Shift"/> is exactly zero for it. A layout
/// measures in reference pixels from the reading box, or the pane's edges for Sides and a custom one.
/// It keeps every element inside the pane. The preset is <see cref="Sides"/>; the editor's first draft
/// with nothing saved is <see cref="ToPane"/> of null. docs/architecture/Flight.md says what to read next.
/// </summary>
public static class HudLayoutPlacement
{
    /// <summary>The Sides preset's border from the pane's edge, in reference pixels.</summary>
    public const float SidesMargin = 24f;

    private static readonly HudLayout SidesNew = SidesWith(HeadingTape.RefTopMargin);
    private static readonly HudLayout SidesOriginal = SidesWith(CompassTape.RefTopMargin);

    /// <summary>The ready-made Sides preset: the original's heights, with both dial columns moved out
    /// to the pane's real edges. On a wide screen that is past the reading box. The plate keeps its place
    /// beside the speedometer and the tape stays centred at the top, at the height of the one
    /// <see cref="InstrumentsSetting"/> draws. ⚠ One object per word: the panes compare it by reference.</summary>
    public static HudLayout Sides => InstrumentsSetting.OwnDrawn ? SidesNew : SidesOriginal;

    /// <summary>The placement a layout kind names. Original is null, drawn by the original's own
    /// formulas. Custom is the saved placement, or null until one is saved. A fixed layout cannot stand
    /// in for the original, whose columns outdent on a pane narrower than 16:9.</summary>
    public static HudLayout? Resolve(HudLayoutKind kind, HudLayout? custom) => kind switch
    {
        HudLayoutKind.Sides => Sides,
        HudLayoutKind.Custom => custom,
        _ => null,
    };

    /// <summary>The HUD scale of a pane <paramref name="paneSize"/> inside a window
    /// <paramref name="windowSize"/>, <see cref="HudMetrics.Scale"/>'s rule over plain values.</summary>
    public static float PaneScale(Vector2 paneSize, Vector2 windowSize)
    {
        float windowH = windowSize.Y >= 1f ? windowSize.Y : paneSize.Y;
        float factor = windowSize.Y < 1f || paneSize.Y < 1f ? 1f : Mathf.Sqrt(Mathf.Clamp(paneSize.Y / windowSize.Y, 0.01f, 1f));
        return windowH / HudMetrics.ReferenceHeight * factor;
    }

    /// <summary>Where the original draws <paramref name="element"/>, by the formula its control draws
    /// with. The columns stand on <see cref="GaugeCluster.ColumnAnchors"/> and the plate on
    /// <see cref="ThrottlePlate.Placement"/>. The tape, whichever of the two
    /// <see cref="InstrumentsSetting"/> draws, is centred at the pane's top,
    /// and the remake-only horizon gauge at its bottom.</summary>
    public static Rect2 OriginalRect(HudElement element, Rect2 box, Vector2 paneSize, float scale)
    {
        float top = GaugeCluster.FromBottom(GaugeCluster.ColumnTopY, scale, box.End.Y);
        float height = (GaugeCluster.ColumnBottomY - GaugeCluster.ColumnTopY) * scale;
        switch (element)
        {
            case HudElement.LeftDials:
                {
                    float left = GaugeCluster.ColumnAnchors(box, scale).Left;
                    return new Rect2(left + (GaugeCluster.LeftColumnMargin * scale), top,
                        GaugeCluster.LeftColumnWidth * scale, height);
                }

            case HudElement.RightDials:
                {
                    float right = GaugeCluster.ColumnAnchors(box, scale).Right;
                    return new Rect2(right - ((GaugeCluster.RightColumnMargin + GaugeCluster.RightColumnWidth) * scale), top,
                        GaugeCluster.RightColumnWidth * scale, height);
                }

            case HudElement.ThrottlePlate:
                {
                    var (origin, unit) = ThrottlePlate.Placement(box, scale);
                    return new Rect2(origin, new Vector2(ThrottlePlate.SvgWidth, ThrottlePlate.SvgHeight) * unit);
                }

            case HudElement.HorizonGauge:
                {
                    var size = new Vector2(2f, 2f) * HorizonGauge.RefRadius * scale;
                    return new Rect2((paneSize.X - size.X) / 2f, paneSize.Y + (HudLayout.GaugePlace.Dy * scale) - size.Y, size);
                }

            default:
                {
                    bool own = InstrumentsSetting.OwnDrawn;
                    var size = scale * (own ? new Vector2(HeadingTape.RefWidth, HeadingTape.RefHeight)
                        : new Vector2(CompassTape.RefBarWidth, CompassTape.RefBarHeight));
                    float margin = own ? HeadingTape.RefTopMargin : CompassTape.RefTopMargin;
                    return new Rect2(new Vector2((paneSize.X - size.X) / 2f, margin * scale), size);
                }
        }
    }

    /// <summary>Where <paramref name="layout"/> puts <paramref name="element"/>, the original's own
    /// rectangle for a null layout. A layout keeps the element's size and stands it inside the pane.
    /// A placement saved on a large screen therefore still shows whole on a split pane.</summary>
    public static Rect2 Place(HudElement element, HudLayout? layout, Rect2 box, Vector2 paneSize, float scale)
    {
        var original = OriginalRect(element, box, paneSize, scale);
        if (layout == null)
        {
            return original;
        }

        var p = layout[element];
        var frame = FrameOf(layout, box, paneSize);
        var fraction = new Vector2(HudPlacement.Fraction(p.X), HudPlacement.Fraction(p.Y));
        var anchor = frame.Position + (frame.Size * fraction) + (new Vector2(p.Dx, p.Dy) * scale);
        return Inside(new Rect2(anchor - (original.Size * fraction), original.Size), paneSize);
    }

    /// <summary>What <paramref name="layout"/> measures from: the pane's own rectangle for a
    /// pane-relative layout, the reading box for any other.</summary>
    public static Rect2 FrameOf(HudLayout layout, Rect2 box, Vector2 paneSize) =>
        layout.PaneRelative ? new Rect2(Vector2.Zero, paneSize) : box;

    /// <summary><paramref name="layout"/> re-measured from the pane's own edges, every element left
    /// where it stands on this pane to the reference pixel. A null layout is the original's own
    /// placement on this pane. The editor's drafts are all pane-relative.</summary>
    public static HudLayout ToPane(HudLayout? layout, Rect2 box, Vector2 paneSize, float scale)
    {
        if (layout is { PaneRelative: true })
        {
            return layout;
        }

        var pane = new Rect2(Vector2.Zero, paneSize);
        var placements = new HudPlacement[HudLayout.Elements.Count];
        foreach (var element in HudLayout.Elements)
        {
            placements[(int)element] = PlacementFor(Place(element, layout, box, paneSize, scale), pane, scale);
        }

        return new HudLayout(placements, paneRelative: true);
    }

    /// <summary>How far <paramref name="layout"/> moves <paramref name="element"/> from the original's
    /// place. Exactly zero for a null layout, so a control adding it draws the original's pixels.</summary>
    public static Vector2 Shift(HudElement element, HudLayout? layout, Rect2 box, Vector2 paneSize, float scale) =>
        layout == null
            ? Vector2.Zero
            : Place(element, layout, box, paneSize, scale).Position - OriginalRect(element, box, paneSize, scale).Position;

    /// <summary>The placement that puts <paramref name="element"/> at <paramref name="rect"/>'s corner,
    /// the editor's drop, measured from <paramref name="frame"/>. Each axis anchors to the third of the
    /// frame the element's centre is in. A column dropped by the right edge then keeps its margin from
    /// that edge on a wider pane. Offsets are whole reference pixels.</summary>
    public static HudPlacement PlacementFor(Rect2 rect, Rect2 frame, float scale)
    {
        var x = AnchorOf(rect.GetCenter().X - frame.Position.X, frame.Size.X);
        var y = AnchorOf(rect.GetCenter().Y - frame.Position.Y, frame.Size.Y);
        var fraction = new Vector2(HudPlacement.Fraction(x), HudPlacement.Fraction(y));
        var offset = (rect.Position + (rect.Size * fraction) - (frame.Position + (frame.Size * fraction))) / Mathf.Max(scale, 1e-3f);
        return new HudPlacement(x, y, Offset(offset.X), Offset(offset.Y));
    }

    /// <summary><paramref name="layout"/> with <paramref name="element"/> standing at <paramref name="rect"/>,
    /// kept inside the pane and read back through <see cref="PlacementFor"/>. The editor's drag and
    /// every nudge, key or pad, go through it, so a move made on one pane shape holds on another.</summary>
    public static HudLayout MoveTo(HudLayout layout, HudElement element, Rect2 rect, Rect2 box, Vector2 paneSize, float scale) =>
        layout.With(element, PlacementFor(Inside(rect, paneSize), FrameOf(layout, box, paneSize), scale));

    /// <summary><paramref name="layout"/> with <paramref name="element"/> moved by
    /// <paramref name="referencePixels"/> from where it stands, through <see cref="MoveTo"/>.</summary>
    public static HudLayout Nudge(HudLayout layout, HudElement element, Vector2 referencePixels, Rect2 box, Vector2 paneSize, float scale)
    {
        var rect = Place(element, layout, box, paneSize, scale);
        return MoveTo(layout, element, new Rect2(rect.Position + (referencePixels * scale), rect.Size), box, paneSize, scale);
    }

    /// <summary><paramref name="rect"/> moved the least distance that puts it inside a pane of
    /// <paramref name="paneSize"/>, its top-left corner kept on a pane too small to hold it.</summary>
    public static Rect2 Inside(Rect2 rect, Vector2 paneSize)
    {
        float x = Mathf.Clamp(rect.Position.X, 0f, Mathf.Max(0f, paneSize.X - rect.Size.X));
        float y = Mathf.Clamp(rect.Position.Y, 0f, Mathf.Max(0f, paneSize.Y - rect.Size.Y));
        return new Rect2(new Vector2(x, y), rect.Size);
    }

    private static HudLayout SidesWith(float tapeTop) => new(
        new[]
        {
            new HudPlacement(HudAnchor.Start, HudAnchor.End, SidesMargin, GaugeCluster.ColumnBottomY - HudMetrics.ReferenceHeight),
            new HudPlacement(HudAnchor.End, HudAnchor.End, -SidesMargin, GaugeCluster.ColumnBottomY - HudMetrics.ReferenceHeight),
            new HudPlacement(HudAnchor.Centre, HudAnchor.Start, 0f, tapeTop),
            new HudPlacement(HudAnchor.End, HudAnchor.End,
                -(SidesMargin + GaugeCluster.RightColumnWidth + ThrottlePlate.GapRef),
                GaugeCluster.SpdCenterY + GaugeCluster.SpdRadius - HudMetrics.ReferenceHeight),
            HudLayout.GaugePlace,
        },
        paneRelative: true);

    private static HudAnchor AnchorOf(float along, float span) =>
        along < span / 3f ? HudAnchor.Start : along > span * 2f / 3f ? HudAnchor.End : HudAnchor.Centre;

    private static float Offset(float value) =>
        Mathf.Clamp(Mathf.Round(value), -HudLayout.MaxOffset, HudLayout.MaxOffset);
}
