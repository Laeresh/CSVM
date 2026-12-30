using System;

namespace CSVM.Mech3.Paint;

/// <summary>A skin of the plane being painted, or with <paramref name="Surface"/> that surface's own copy of it.</summary>
public readonly record struct PaintTarget(string Skin, string? Surface = null);

/// <summary>A rectangle of texels on a skin's painted grid, rows top-down.</summary>
public readonly record struct PaintArea(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Has(int x, int y) => x >= X && y >= Y && x < Right && y < Bottom;

    /// <summary>The part both hold, empty when they do not meet.</summary>
    public PaintArea And(PaintArea other)
    {
        int x = Math.Max(X, other.X), y = Math.Max(Y, other.Y);
        int width = Math.Min(Right, other.Right) - x, height = Math.Min(Bottom, other.Bottom) - y;
        return width > 0 && height > 0 ? new PaintArea(x, y, width, height) : new PaintArea(x, y, 0, 0);
    }

    /// <summary>The smallest area that holds both. An empty one adds nothing.</summary>
    public PaintArea With(PaintArea other)
    {
        if (IsEmpty || other.IsEmpty)
        {
            return IsEmpty ? other : this;
        }

        int x = Math.Min(X, other.X), y = Math.Min(Y, other.Y);
        return new PaintArea(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }
}

/// <summary>The finished texels of <paramref name="Target"/> inside <paramref name="Area"/> are new. A copy that
/// has just come or gone reports all of itself.</summary>
public readonly record struct PaintChange(PaintTarget Target, PaintArea Area);

/// <summary>What lies under the cursor. <paramref name="Finished"/> is the colour on the plane,
/// <paramref name="Paint"/> the artwork and free paint with its alpha.</summary>
public readonly record struct PaintPick(
    (byte R, byte G, byte B) Finished,
    (byte First, byte Second, byte Third) Zones,
    (byte R, byte G, byte B, byte A) Paint,
    (byte R, byte G, byte B) Shading)
{
    /// <summary>The strongest colour zone, 0 to 2, or -1 where none is.</summary>
    public int Zone
    {
        get
        {
            int most = Math.Max(Zones.First, Math.Max(Zones.Second, Zones.Third));
            return most == 0 ? -1 : most == Zones.First ? 0 : most == Zones.Second ? 1 : 2;
        }
    }
}

/// <summary>An amount from 0 to 255 for each texel of <see cref="Area"/>, 0 everywhere outside it. It is what a
/// selection, a UV island and an area projected from the view all come as.</summary>
public sealed class PaintMask
{
    public PaintMask(PaintArea area, byte[] amounts)
    {
        Area = amounts.Length == area.Width * area.Height ? area : throw new ArgumentException($"{amounts.Length} amounts for {area}");
        Amounts = amounts;
    }

    public PaintArea Area { get; }

    /// <summary>Row by row from the top.</summary>
    public byte[] Amounts { get; }

    /// <summary>Red, green and blue of each texel, where a picture with colours of its own was drawn. Else null.</summary>
    public byte[]? Colours { get; init; }

    /// <summary>The amounts from <paramref name="x"/> to the area's right edge. The texel has to lie in the area.</summary>
    public ReadOnlySpan<byte> Row(int x, int y) => Amounts.AsSpan(((y - Area.Y) * Area.Width) + x - Area.X, Area.Right - x);
}

/// <summary>What a stroke puts down: one value in one layer, or with <see cref="Erases"/> the layer taken away
/// again. <see cref="PaintLayer.Erase"/> is no layer to paint on. Erasing <see cref="PaintLayer.Paint"/> fills it.</summary>
public sealed record PaintBrush(PaintLayer Layer, byte R = 0, byte G = 0, byte B = 0)
{
    public bool Erases { get; init; }

    /// <summary>The most one stroke covers a texel, 0 to 1, however often it passes.</summary>
    public double Strength { get; init; } = 1;

    /// <summary>The diameter in painted texels. A fill or a mask ignores it, and <see cref="Hardness"/> too.</summary>
    public double Size { get; init; } = 12;

    /// <summary>The share of the radius at full strength, 0 to 1. The edge is never sharper than one texel.</summary>
    public double Hardness { get; init; } = 0.8;

    /// <summary>The brush for colour zone 0, 1 or 2. Its value holds 0 for the other two, so they give way.</summary>
    public static PaintBrush Zone(int zone)
    {
        var amounts = new byte[3];
        amounts[zone] = 255;
        return new PaintBrush(PaintLayer.Zones, amounts[0], amounts[1], amounts[2]);
    }
}
