using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The column at the window's left: undo and redo, one button a tool, and the picked tool's options, which are
/// <see cref="PaintPen"/>'s values.</summary>
internal sealed partial class PaintToolBar : PanelContainer
{
    private readonly PaintPen _pen;
    private readonly GridContainer _buttons = new() { Columns = 2 };
    private readonly ButtonGroup _group = new();
    private readonly List<(PaintTool Tool, Button Button)> _tools = new();
    private readonly List<(PaintOptions Option, Control Row, Action Show)> _options = new();
    private readonly VBoxContainer _column = new();
    private PaintOptions? _item;

    public PaintToolBar(PaintPen pen)
    {
        _pen = pen;
        AddChild(_column);
        var steps = new HBoxContainer();
        Undo = Wide(PaintLook.Press(Lines.Text("paint.undo"), () => UndoPressed?.Invoke()));
        Redo = Wide(PaintLook.Press(Lines.Text("paint.redo"), () => RedoPressed?.Invoke()));
        (Undo.TooltipText, Redo.TooltipText) = ("Ctrl+Z", "Ctrl+Y");
        steps.AddChild(Undo);
        steps.AddChild(Redo);
        _column.AddChild(steps);
        _column.AddChild(_buttons);
        Slide(PaintOptions.Size, Lines.Text("paint.size"), 1, PaintPen.MostSize, () => _pen.Size, v => _pen.Size = v, curved: true);
        Slide(PaintOptions.Width, Lines.Text("paint.size"), 1, PaintPen.MostWidth, () => _pen.Width, v => _pen.Width = v, curved: true, unit: " cm");
        Slide(PaintOptions.Hardness, Lines.Text("paint.hardness"), 0, 100, () => _pen.Hardness, v => _pen.Hardness = v);
        Slide(PaintOptions.Strength, Lines.Text("paint.strength"), 1, 100, () => _pen.Strength, v => _pen.Strength = v);
        Slide(PaintOptions.Tolerance, Lines.Text("paint.tolerance"), 0, 255, () => _pen.Tolerance, v => _pen.Tolerance = v);
        Slide(PaintOptions.Spacing, Lines.Text("paint.spacing"), 1, PaintPen.MostWidth, () => _pen.Spacing, v => _pen.Spacing = v, curved: true, unit: " cm");
        Check(PaintOptions.Filled, Lines.Text("paint.filled"), () => _pen.Filled, v => _pen.Filled = v);
        Check(PaintOptions.Straight, Lines.Text("paint.straight"), () => _pen.Straight, v => _pen.Straight = v);
        _pen.Changed += ShowOptions;
    }

    public event Action? UndoPressed;

    public event Action? RedoPressed;

    /// <summary>Raised when a tool is picked.</summary>
    public event Action? Picked;

    public Button Undo { get; }

    public Button Redo { get; }

    public IEnumerable<PaintTool> Tools => _tools.Select(t => t.Tool);

    /// <summary>Gets the picked tool, the first one added until another is.</summary>
    public PaintTool? Tool { get; private set; }

    /// <summary>Sets the options of the picked item, which show in place of the tool's. Null without one.</summary>
    public PaintOptions? Item
    {
        set
        {
            _item = value;
            ShowOptions();
        }
    }

    /// <summary>Adds a tool's button after the ones before, or where <paramref name="at"/> says.</summary>
    public Button Add(PaintTool tool, Container? at = null)
    {
        var button = Wide(PaintLook.Press(tool.Name, () => Pick(tool)));
        (button.ToggleMode, button.ButtonGroup, button.TooltipText) = (true, _group, OS.GetKeycodeString(tool.Key));
        (at ?? _buttons).AddChild(button);
        _tools.Add((tool, button));
        if (Tool == null)
        {
            Pick(tool);
        }

        return button;
    }

    /// <summary>Picks a tool, unless its button is disabled.</summary>
    public void Pick(PaintTool tool)
    {
        if (_tools.Find(t => t.Tool == tool).Button is { Disabled: true })
        {
            return;
        }

        // The eraser takes the layer of the picked ink, so after a detail brush it would find nothing of its marks. A picked item
        // would take the ink for its own.
        if (tool.Erases && _item == null && Tool is PaintDetailTool last && last.Brush(_pen).Layer is var layer && layer != _pen.Layer)
        {
            _pen.Ink = layer == PaintLayer.Paint ? PaintInk.Paint : PaintInk.Light;
        }

        Tool = tool;
        foreach (var (other, button) in _tools)
        {
            button.SetPressedNoSignal(other == tool);
        }

        if (tool is PaintDetailTool { Kind: var kind })
        {
            _pen.Detail = kind;
        }

        ShowOptions();
        Picked?.Invoke();
    }

    private static Button Wide(Button button)
    {
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return button;
    }

    private void Slide(PaintOptions option, string label, int low, int high, Func<int> get, Action<int> set, bool curved = false, string unit = "")
    {
        var row = new VBoxContainer();
        var head = new HBoxContainer();
        var figure = new Label();
        var slider = new HSlider { MinValue = low, MaxValue = high, Step = 1, ExpEdit = curved };
        head.AddChild(new Label { Text = label, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        head.AddChild(figure);
        row.AddChild(head);
        row.AddChild(slider);
        _column.AddChild(row);
        slider.ValueChanged += value => set((int)value);
        _options.Add((option, row, () =>
        {
            figure.Text = get().ToString(CultureInfo.InvariantCulture) + unit;
            slider.SetValueNoSignal(get());
        }
        ));
    }

    private void Check(PaintOptions option, string label, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox { Text = label };
        box.Toggled += on => set(on);
        _column.AddChild(box);
        _options.Add((option, box, () => box.SetPressedNoSignal(get())));
    }

    private void ShowOptions()
    {
        var used = _item ?? Tool?.Options(_pen) ?? PaintOptions.None;
        foreach (var (option, row, show) in _options)
        {
            row.Visible = used.HasFlag(option);
            show();
        }
    }
}
