using System;
using CSVM.Mech3.Paint;

namespace CSVM.UI.Paint;

/// <summary>What the brush puts down: a colour zone, the free colour, or light or dark on the surface.</summary>
internal enum PaintInk
{
    Zone1,
    Zone2,
    Zone3,
    Paint,
    Light,
    Dark,
}

/// <summary>What the tools paint with. The tool bar and the layer panel set it. Engine-free.</summary>
internal sealed class PaintPen
{
    public const int MostSize = 512;
    public const int MostWidth = 100;

    // TUNE: centimetres for each PaintDetailKind. The original's rivets and lines are one texel wide, 2 cm on the Devastator.
    private readonly int[] _widths = { 3, 2, 25, 30 };

    private PaintInk _ink;
    private (byte R, byte G, byte B) _colour = (200, 30, 30);
    private int _size = 24;
    private int _hardness = 80;
    private int _strength = 100;
    private int _tolerance = 24;
    private bool _filled = true;
    private PaintDetailKind _detail;
    private int _spacing = 10;
    private bool _straight = true;

    /// <summary>Raised when any value is set.</summary>
    public event Action? Changed;

    public PaintInk Ink
    {
        get => _ink;
        set => Set(ref _ink, value);
    }

    /// <summary>Gets or sets the free paint's colour.</summary>
    public (byte R, byte G, byte B) Colour
    {
        get => _colour;
        set => Set(ref _colour, value);
    }

    /// <summary>Gets or sets the brush's diameter in painted texels, which is also the width of a line.</summary>
    public int Size
    {
        get => _size;
        set => Set(ref _size, Math.Clamp(value, 1, MostSize));
    }

    /// <summary>Gets or sets the hardness in percent.</summary>
    public int Hardness
    {
        get => _hardness;
        set => Set(ref _hardness, Math.Clamp(value, 0, 100));
    }

    /// <summary>Gets or sets the strength in percent.</summary>
    public int Strength
    {
        get => _strength;
        set => Set(ref _strength, Math.Clamp(value, 1, 100));
    }

    /// <summary>Gets or sets how far a channel may differ from the texel a fill starts on.</summary>
    public int Tolerance
    {
        get => _tolerance;
        set => Set(ref _tolerance, Math.Clamp(value, 0, 255));
    }

    /// <summary>Gets or sets a value indicating whether a rectangle or an ellipse is filled, or its outline alone.</summary>
    public bool Filled
    {
        get => _filled;
        set => Set(ref _filled, value);
    }

    /// <summary>Gets or sets the detail brush <see cref="Width"/> belongs to.</summary>
    public PaintDetailKind Detail
    {
        get => _detail;
        set => Set(ref _detail, value);
    }

    /// <summary>Gets or sets a detail brush's width in centimetres on the plane, the same at every size of the job. Each keeps
    /// its own.</summary>
    public int Width
    {
        get => _widths[(int)_detail];
        set => Set(ref _widths[(int)_detail], Math.Clamp(value, 1, MostWidth));
    }

    /// <summary>Gets or sets the centimetres from one rivet to the next.</summary>
    public int Spacing
    {
        get => _spacing;
        set => Set(ref _spacing, Math.Clamp(value, 1, MostWidth));
    }

    /// <summary>Gets or sets a value indicating whether rivets and panel lines run straight from the press to the release.</summary>
    public bool Straight
    {
        get => _straight;
        set => Set(ref _straight, value);
    }

    public PaintLayer Layer => Ink switch
    {
        PaintInk.Paint => PaintLayer.Paint,
        PaintInk.Light or PaintInk.Dark => PaintLayer.Shading,
        _ => PaintLayer.Zones,
    };

    public PaintBrush Brush(bool erases = false)
    {
        byte grey = Ink == PaintInk.Light ? (byte)255 : (byte)0;
        var brush = Layer switch
        {
            PaintLayer.Paint => new PaintBrush(PaintLayer.Paint, Colour.R, Colour.G, Colour.B),
            PaintLayer.Shading => new PaintBrush(PaintLayer.Shading, grey, grey, grey),
            _ => PaintBrush.Zone(Ink - PaintInk.Zone1),
        };
        return brush with { Erases = erases, Size = Size, Hardness = Hardness / 100.0, Strength = Strength / 100.0 };
    }

    /// <summary>The colour the ink shows on the plane under the job's three <paramref name="colours"/>.</summary>
    public (byte R, byte G, byte B) Shown(byte[][] colours) => Ink switch
    {
        PaintInk.Paint => Colour,
        PaintInk.Light => (255, 255, 255),
        PaintInk.Dark => (0, 0, 0),
        _ => (colours[Ink - PaintInk.Zone1][0], colours[Ink - PaintInk.Zone1][1], colours[Ink - PaintInk.Zone1][2]),
    };

    /// <summary>That colour as strong as the brush, for what a release would paint.</summary>
    public Godot.Color Wet(byte[][] colours)
    {
        var (r, g, b) = Shown(colours);
        return new Godot.Color(Godot.Color.Color8(r, g, b), Strength / 100f);
    }

    /// <summary>Takes what the colour picker found: the zone while the brush paints zones, else the colour as free paint.</summary>
    public void Take(PaintPick pick)
    {
        if (Layer != PaintLayer.Zones)
        {
            Colour = pick.Finished;
            Ink = PaintInk.Paint;
        }
        else if (pick.Zone >= 0)
        {
            Ink = PaintInk.Zone1 + pick.Zone;
        }
    }

    /// <summary>An item of <paramref name="kind"/> as these values draw it, with no place yet.</summary>
    public PaintPlacing Placing(PaintItemKind kind) => On(new PaintPlacing(kind));

    /// <summary>The item with the values the player set here, as far as its kind has them.</summary>
    public PaintPlacing On(PaintPlacing item)
    {
        var brush = Brush();
        item = item with { Layer = Layer, Strength = Strength };
        item = item.OwnColours ? item : item with { Ink = (brush.R, brush.G, brush.B) };
        return item.Kind switch
        {
            PaintItemKind.Image or PaintItemKind.Text => item,
            PaintItemKind.Line => item with { Width = Size, Hardness = Hardness },
            _ => item with { Width = Size, Filled = Filled },
        };
    }

    /// <summary>Takes the values of an item, for the player to change.</summary>
    public void Take(PaintPlacing item)
    {
        _strength = item.Strength;
        _ink = item.Layer switch
        {
            PaintLayer.Paint => PaintInk.Paint,
            PaintLayer.Shading => item.Ink.R > 127 ? PaintInk.Light : PaintInk.Dark,
            _ => item.Ink.R > 127 ? PaintInk.Zone1 : item.Ink.G > 127 ? PaintInk.Zone2 : PaintInk.Zone3,
        };
        _colour = item.Layer == PaintLayer.Paint && !item.OwnColours ? item.Ink : _colour;
        if (item.Kind is not (PaintItemKind.Image or PaintItemKind.Text))
        {
            (_size, _filled) = (Math.Clamp(item.Width, 1, MostSize), item.Filled);
            _hardness = item.Kind == PaintItemKind.Line ? item.Hardness : _hardness;
        }

        Changed?.Invoke();
    }

    private void Set<T>(ref T held, T value)
    {
        held = value;
        Changed?.Invoke();
    }
}
