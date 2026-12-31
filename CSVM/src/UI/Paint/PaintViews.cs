using System;
using CSVM.Mech3.Paint;

namespace CSVM.UI.Paint;

/// <summary>What the flat view shows of a texture.</summary>
internal enum PaintViewKind
{
    /// <summary>The colours on the plane.</summary>
    Finished,

    /// <summary>The three zones in the job's colours, without light and artwork.</summary>
    Zones,

    /// <summary>The artwork and free paint over a checkered ground.</summary>
    Paint,

    /// <summary>The shading map alone.</summary>
    Surface,
}

/// <summary>The four views of a finished skin. Each is itself a bitmap that shares the skin's texels, so
/// <see cref="PlanePainter"/> tints all of them by its one formula. Engine-free.</summary>
internal sealed class PaintViews
{
    // The checkered ground: the side of a field in texels, and its two greys.
    private const int Field = 16;
    private const byte Dark = 66;
    private const byte Light = 92;

    private (int Width, int Height) _size;
    private byte[] _none = Array.Empty<byte>();
    private byte[] _white = Array.Empty<byte>();
    private byte[] _checkered = Array.Empty<byte>();

    /// <summary>Whether paint on <paramref name="layer"/> shows in a view.</summary>
    public static bool Shows(PaintViewKind kind, PaintLayer layer) => kind switch
    {
        PaintViewKind.Zones => layer == PaintLayer.Zones,
        PaintViewKind.Paint => layer == PaintLayer.Paint,
        PaintViewKind.Surface => layer == PaintLayer.Shading,
        _ => true,
    };

    /// <summary>The view of <paramref name="bm"/> as it is now. Ask again after each change.</summary>
    public PaintBitmap Of(PaintBitmap bm, PaintViewKind kind)
    {
        if (kind == PaintViewKind.Finished)
        {
            return bm;
        }

        Ground(bm);
        bool zones = kind == PaintViewKind.Zones, paint = kind == PaintViewKind.Paint;
        return new PaintBitmap
        {
            Width = bm.Width,
            Height = bm.Height,
            Shading = zones ? _white : paint ? _checkered : bm.Shading,
            Slot1 = zones ? bm.Slot1 : _none,
            Slot2 = zones ? bm.Slot2 : _none,
            Slot3 = zones ? bm.Slot3 : _none,
            Overlay = paint ? bm.Overlay : null,
            HasOverlay = paint && bm.HasOverlay,
        };
    }

    private void Ground(PaintBitmap bm)
    {
        if (_size == (bm.Width, bm.Height))
        {
            return;
        }

        _size = (bm.Width, bm.Height);
        _none = new byte[bm.Width * bm.Height];
        _white = new byte[_none.Length * 3];
        _checkered = new byte[_none.Length * 3];
        Array.Fill(_white, (byte)255);
        for (int at = 0; at < _none.Length; at++)
        {
            bool light = (((at % bm.Width / Field) + (at / bm.Width / Field)) & 1) == 0;
            Array.Fill(_checkered, light ? Light : Dark, at * 3, 3);
        }
    }
}
