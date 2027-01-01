using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The right column: the job's three default colours, each a picker, with the button that paints its zone under
/// it, and its three decals. Then the free paint's colour, light and dark, which surface takes the paint, and what the flat view shows.</summary>
internal sealed partial class PaintLayerPanel : PanelContainer
{
    private readonly PaintPen _pen;
    private readonly VBoxContainer _column = new();

    // What only the flat view needs.
    private readonly VBoxContainer _flat = new();
    private readonly ColorPickerButton[] _colours = new ColorPickerButton[3];
    private readonly Button[] _decals = new Button[3];

    // What only painting needs.
    private readonly List<Control> _painting = new();
    private readonly ColorPickerButton _free = Picker();
    private readonly Dictionary<PaintInk, Button> _inks = new();
    private readonly Dictionary<PaintViewKind, Button> _views = new();
    private readonly ButtonGroup _inkGroup = new();
    private readonly ButtonGroup _viewGroup = new();

    public PaintLayerPanel(PaintPen pen)
    {
        _pen = pen;
        AddChild(_column);
        _column.AddChild(new Label { Text = Lines.Text("paint.colors") });
        var pickers = Row();
        var zones = Row();
        for (int i = 0; i < _colours.Length; i++)
        {
            int slot = i;
            var button = _colours[i] = Picker();
            // On the close and not while dragging: each change paints every texture of the plane again.
            button.PopupClosed += () =>
            {
                ColourPicked?.Invoke(slot, new[] { (byte)button.Color.R8, (byte)button.Color.G8, (byte)button.Color.B8 });
                InkPicked?.Invoke();
            };
            button.ColorChanged += c => ColourMoved?.Invoke(slot, new[] { (byte)c.R8, (byte)c.G8, (byte)c.B8 });
            pickers.AddChild(button);
            Ink(zones, PaintInk.Zone1 + i, (i + 1).ToString(CultureInfo.InvariantCulture));
        }

        var paint = Row();
        Ink(paint, PaintInk.Paint, Lines.Text("paint.free_paint"));
        paint.AddChild(_free);
        _free.SizeFlagsHorizontal = SizeFlags.Fill;
        _free.ColorChanged += colour =>
        {
            _pen.Colour = ((byte)colour.R8, (byte)colour.G8, (byte)colour.B8);
            _pen.Ink = PaintInk.Paint;
        };
        _free.PopupClosed += () => InkPicked?.Invoke();
        var surface = Row();
        Ink(surface, PaintInk.Light, Lines.Text("paint.light"));
        Ink(surface, PaintInk.Dark, Lines.Text("paint.dark"));

        var decals = Row();
        foreach (var (name, slot) in new[] { "paint.part_nose", "paint.part_tail", "paint.part_wing" }.Select((n, i) => (n, i)))
        {
            var place = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            decals.AddChild(place);
            place.AddChild(new Label { Text = Lines.Text(name), HorizontalAlignment = HorizontalAlignment.Center });
            var button = _decals[slot] = PaintLook.Press(string.Empty, () => DecalPressed?.Invoke(slot));
            (button.ExpandIcon, button.IconAlignment, button.ClipText) = (true, HorizontalAlignment.Center, true);
            place.AddChild(button);
        }

        _column.AddChild(Surface);
        Texture = new CheckBox { Text = Lines.Text("paint.flat_view") };
        _column.AddChild(Texture);
        _column.AddChild(_flat);
        _painting.AddRange(new Control[] { zones, paint, surface, Surface, Texture });
        _flat.AddChild(new Label { Text = Lines.Text("paint.view") });
        View(PaintViewKind.Finished, Lines.Text("paint.finished"));
        View(PaintViewKind.Zones, Lines.Text("paint.zones"));
        View(PaintViewKind.Paint, Lines.Text("paint.free_paint"));
        View(PaintViewKind.Surface, Lines.Text("paint.surface"));
        Outline = new CheckBox { Text = Lines.Text("paint.outline"), ButtonPressed = true };
        _flat.AddChild(Outline);
        Fitting = new Button { Text = Lines.Text("paint.fit"), TooltipText = "Ctrl+0" };
        _flat.AddChild(Fitting);
        _flat.Visible = false;
        Texture.Toggled += on => _flat.Visible = on;
        _pen.Changed += ShowPen;
        ShowPen();
        Look(PaintViewKind.Finished);
    }

    /// <summary>Raised with the slot, 0 to 2, and its red, green and blue when a picker closes.</summary>
    public event Action<int, byte[]>? ColourPicked;

    /// <summary>Raised with the same while the player still drags in the open picker.</summary>
    public event Action<int, byte[]>? ColourMoved;

    /// <summary>Raised when an ink's button was pressed or a colour picker closed.</summary>
    public event Action? InkPicked;

    public event Action<PaintViewKind>? ViewPicked;

    /// <summary>Raised with the slot, nose, tail or wing, whose decal is to be picked.</summary>
    public event Action<int>? DecalPressed;

    /// <summary>Gets the choice between one surface and all places that share its texels.</summary>
    public PaintSurfacePicker Surface { get; } = new();

    /// <summary>Gets the switch that shows the flat view, and hides it with all that serves it alone.</summary>
    public CheckBox Texture { get; }

    /// <summary>Gets the switch of the flat view's UV outline.</summary>
    public CheckBox Outline { get; }

    /// <summary>Gets the button that fits the texture into the flat view.</summary>
    public Button Fitting { get; }

    internal IReadOnlyList<ColorPickerButton> ColourButtons => _colours;

    internal ColorPickerButton FreeColour => _free;

    internal IReadOnlyList<Button> DecalButtons => _decals;

    public void Show(byte[][] colours)
    {
        for (int i = 0; i < _colours.Length; i++)
        {
            _colours[i].Color = Color.Color8(colours[i][0], colours[i][1], colours[i][2]);
        }
    }

    /// <summary>Shows the decals of the nose, the tail and the wing, null for none.</summary>
    public void ShowDecals(IEnumerable<Texture2D?> pictures)
    {
        foreach (var (picture, button) in pictures.Zip(_decals))
        {
            (button.Icon, button.Text) = (picture, picture == null ? Lines.Text("paint.none") : string.Empty);
        }
    }

    /// <summary>Leaves the colours and the decals alone, for the view of all planes, or brings the rest back.</summary>
    public void ShowAll(bool on)
    {
        _painting.ForEach(c => c.Visible = !on);
        _flat.Visible = !on && Texture.ButtonPressed;
    }

    /// <summary>Marks <paramref name="kind"/> as the view shown, without raising <see cref="ViewPicked"/>.</summary>
    public void Look(PaintViewKind kind) => Mark(_views, kind);

    public void Fit(float scale)
    {
        foreach (var button in _colours)
        {
            button.CustomMinimumSize = new Vector2(0f, 30f * scale);
        }

        foreach (var button in _decals)
        {
            button.CustomMinimumSize = new Vector2(0f, 36f * scale);
        }

        _free.CustomMinimumSize = new Vector2(30f * scale, 0f);
    }

    /// <summary>The picker's field for a hex colour, its only line of text outside its number boxes and file dialog.</summary>
    internal static LineEdit? HexField(Node under) => under.GetChildren(includeInternal: true)
        .Where(n => n is not (SpinBox or Window)).Select(n => n as LineEdit ?? HexField(n)).FirstOrDefault(f => f != null);

    private static ColorPickerButton Picker()
    {
        var button = new ColorPickerButton { EditAlpha = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        button.PickerCreated += () => RefuseHalfHex(button);
        return button;
    }

    // The engine reads a hex text of 1, 2, 5 or 7 digits as some other colour. Here it leaves the colour as it was. The
    // engine's own handlers run first, so the colour is put back after them.
    private static void RefuseHalfHex(ColorPickerButton button)
    {
        if (HexField(button.GetPicker()) is not { } field)
        {
            return;
        }

        // The text comes with the signals, since the engine's handlers have put the colour's own into the field by then.
        (string typed, var held) = ("", button.Color);
        void Judge(string text)
        {
            string digits = text.Trim().TrimStart('#');
            if (button.Color != held && digits.All(char.IsAsciiHexDigit) && !Color.HtmlIsValid(digits))
            {
                button.Color = held;
                button.EmitSignal(ColorPickerButton.SignalName.ColorChanged, held);
            }

            (typed, held) = ("", button.Color);
        }

        field.FocusEntered += () => held = button.Color;
        field.TextChanged += text => (typed, held) = (text, button.Color);
        field.TextSubmitted += Judge;
        field.FocusExited += () => Judge(typed);
    }

    private static Button Toggle(string text, ButtonGroup group, Action press)
    {
        var button = PaintLook.Press(text, press);
        (button.ToggleMode, button.ButtonGroup, button.SizeFlagsHorizontal) = (true, group, SizeFlags.ExpandFill);
        return button;
    }

    // Set by code, a button does not let go of the others of its group.
    private static void Mark<T>(Dictionary<T, Button> buttons, T picked)
        where T : struct
    {
        foreach (var (key, button) in buttons)
        {
            button.SetPressedNoSignal(key.Equals(picked));
        }
    }

    private HBoxContainer Row()
    {
        var row = new HBoxContainer();
        _column.AddChild(row);
        return row;
    }

    private void Ink(HBoxContainer row, PaintInk ink, string text) => row.AddChild(_inks[ink] = Toggle(text, _inkGroup, () =>
    {
        _pen.Ink = ink;
        InkPicked?.Invoke();
    }));

    private void View(PaintViewKind kind, string text) => _flat.AddChild(_views[kind] = Toggle(text, _viewGroup, () => ViewPicked?.Invoke(kind)));

    private void ShowPen()
    {
        Mark(_inks, _pen.Ink);
        var colour = Color.Color8(_pen.Colour.R, _pen.Colour.G, _pen.Colour.B);
        if (_free.Color != colour)
        {
            _free.Color = colour;
        }
    }
}
