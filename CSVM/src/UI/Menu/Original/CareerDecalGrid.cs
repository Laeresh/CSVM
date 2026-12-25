using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.UI.Boards;
using CSVM.UI.Hangar;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// A decal picker's tiles on a career page, ten a row: the hangar picker's list (<see cref="DecalFolder.Count"/>), the
/// player's own pictures after the stock decals. Its rows end on the foot it is given and rise with the list to the
/// given top. A longer list scrolls. A press's item is the hangar's too (<see cref="DecalFolder.At"/>), so a
/// page only says what to do with it.
/// </summary>
internal sealed class CareerDecalGrid
{
    // The decal sheet the original hangar's paint tab tiles its picker from, a frame a decal. It is the shipped
    // LAYOUT.CSV's PT_P_DECALS art; the test fixture's layout spells it PH_Decals.tga.
    internal const string DecalArt = "PX_P_Decals.tga";

    private const int Columns = 10;

    private readonly CareerLogbookChrome.Scroll _rows;
    private readonly string _keys;
    private readonly float _x;
    private readonly int _count;
    private readonly float _cell;

    /// <summary>A grid <paramref name="width"/> wide at <paramref name="x"/>, its tiles' rows keyed <paramref name="keys"/> ahead of the item.
    /// It starts at <paramref name="from"/> where it fits above <paramref name="foot"/>, else as high as <paramref name="top"/>.
    /// Without <paramref name="own"/> it lists the stock decals alone.</summary>
    public CareerDecalGrid(CareerLogbookChrome chrome, string keys, float x, float width, float top, float from, float foot, bool own = true)
    {
        (_keys, _x, _cell) = (keys, x, width / Columns);
        _count = own ? DecalFolder.Current.Count : HangarPaintTables.DecalCount;
        _rows = new CareerLogbookChrome.Scroll(chrome, keys + "LIST", x, width, Math.Max(top, Math.Min(from, foot - (Lines * _cell))), foot);
    }

    // The rows of tiles the whole list takes.
    private int Lines => (_count + Columns - 1) / Columns;

    // The items showing. The list's run is measured a hair short, or a grid ending on its foot rounds down to a row fewer.
    private IEnumerable<int> Shown => _rows.Shown(Lines, Pitch).SelectMany(line => Enumerable.Range(line * Columns, Math.Min(Columns, _count - (line * Columns))));

    private float Pitch => _cell - 0.01f;

    /// <summary>Puts item <paramref name="item"/> of a decal picker's list on a decal slot of <paramref name="plane"/>, for the hangar's
    /// picker as for the refit's.</summary>
    public static bool Pick(CustomPlaneDef plane, int slot, int item) => DecalFolder.Current.At(item) is { } own
        ? HangarFeature.SetCustomDecal(plane, slot, own.Pixels) : HangarFeature.SetDecal(plane, slot, item);

    /// <summary>The picture of stock decal <paramref name="decal"/> or of <paramref name="own"/> over it, drawn
    /// <paramref name="side"/> square.</summary>
    public static BoardPicture Tile(int decal, byte[]? own, float x, float y, float side) => own != null
        ? new BoardPicture(new BoardArt(BoardArtLibrary.Held, "own decal", 1, DecalFolder.Current.ShownOf(own)), x, y, Width: side, Height: side)
        : new BoardPicture(new BoardArt(BoardArtLibrary.Ui, DecalArt, HangarPaintTables.DecalCount), x, y, decal, Width: side, Height: side);

    /// <summary>The tiles showing as rows.</summary>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        foreach (int item in Shown)
        {
            var (x, y) = At(item);
            rows.Add(new OriginalRow(_keys + item.ToString(CultureInfo.InvariantCulture), string.Empty, OriginalRowKind.ListRow, x, y, _cell, _cell, true, 0, null));
        }
    }

    /// <summary>The grid for the shell's wheel, walk and thumb drag, a row of tiles at a time.</summary>
    public OriginalList List() => _rows.List(Lines, Pitch);

    /// <summary>Scrolls item <paramref name="item"/> into view.</summary>
    public void Reveal(int item) => _rows.Reveal(item / Columns, Lines, Pitch);

    /// <summary>The tiles on their paper, <paramref name="current"/>'s framed, -1 for none.</summary>
    public void Compose(BoardLayers layers, int current)
    {
        ArgumentNullException.ThrowIfNull(layers);
        var shown = Shown.ToList();
        var (_, top) = At(shown[0]);
        float height = At(shown[^1]).Y + _cell - top;
        layers.Fills.Add(new BoardFill(_x, top, _cell * Columns, height, 255, 252, 240));
        layers.Fills.Add(new BoardFill(_x, top, _cell * Columns, height, Ink.R, Ink.G, Ink.B, Border: true));
        _rows.ComposeBar(layers, Lines, Pitch);
        foreach (int item in shown)
        {
            var (x, y) = At(item);
            layers.Pictures.Add(Tile(item, DecalFolder.Current.At(item)?.Pixels, x + 1f, y + 1f, _cell - 2f));
            if (item == current)
            {
                layers.Fills.Add(new BoardFill(x, y, _cell, _cell, Ink.R, Ink.G, Ink.B, Border: true));
            }
        }
    }

    private (float X, float Y) At(int item) => (_x + (item % Columns * _cell), _rows.Y(item / Columns, _cell));
}
