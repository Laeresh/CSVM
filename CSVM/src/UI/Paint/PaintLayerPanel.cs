using System;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The right column: the job's three default colours, each a picker. The layer views and the colour a brush paints with
/// go below them through <see cref="Add"/>.</summary>
internal sealed partial class PaintLayerPanel : PanelContainer
{
    private readonly VBoxContainer _column = new();
    private readonly ColorPickerButton[] _colours = new ColorPickerButton[3];

    public PaintLayerPanel()
    {
        AddChild(_column);
        _column.AddChild(new Label { Text = Lines.Text("paint.colors") });
        var row = new HBoxContainer();
        _column.AddChild(row);
        for (int i = 0; i < _colours.Length; i++)
        {
            int slot = i;
            var button = _colours[i] = new ColorPickerButton { EditAlpha = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            // On the close and not while dragging: each change paints every texture of the plane again.
            button.PopupClosed += () => ColourPicked?.Invoke(slot, new[] { (byte)button.Color.R8, (byte)button.Color.G8, (byte)button.Color.B8 });
            row.AddChild(button);
        }
    }

    /// <summary>Raised with the slot, 0 to 2, and its red, green and blue when a picker closes.</summary>
    public event Action<int, byte[]>? ColourPicked;

    public void Show(byte[][] colours)
    {
        for (int i = 0; i < _colours.Length; i++)
        {
            _colours[i].Color = Color.Color8(colours[i][0], colours[i][1], colours[i][2]);
        }
    }

    /// <summary>Adds a section below the ones before.</summary>
    public void Add(Control section) => _column.AddChild(section);

    public void Fit(float scale)
    {
        foreach (var button in _colours)
        {
            button.CustomMinimumSize = new Vector2(0f, 30f * scale);
        }
    }
}
