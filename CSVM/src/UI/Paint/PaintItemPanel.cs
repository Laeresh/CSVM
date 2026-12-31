using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The placed items under the tools: buttons for a new image and a new text, and the list with the topmost item first.
/// The picked one gets its order, a copy, flattening and deleting, and a text its words and font. It changes nothing
/// itself.</summary>
internal sealed partial class PaintItemPanel : PanelContainer
{
    private const int Thumb = 48;

    private readonly ItemList _list = new() { TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, FocusMode = FocusModeEnum.All };
    private readonly VBoxContainer _edits = new();
    private readonly VBoxContainer _words = new();
    private readonly LineEdit _text = new() { MaxLength = PaintPlacing.MostText };
    private readonly OptionButton _font = new() { FitToLongestItem = false, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
    private IReadOnlyList<PaintItem> _items = Array.Empty<PaintItem>();
    private PaintItem? _picked;

    public PaintItemPanel()
    {
        var column = new VBoxContainer();
        AddChild(column);
        Image = Wide(PaintLook.Press(Lines.Text("paint.image"), Browse));
        Text = Wide(PaintLook.Press(Lines.Text("paint.text"), () => TextPressed?.Invoke()));
        Up = PaintLook.Press("▲", () => Moved?.Invoke(1));
        Down = PaintLook.Press("▼", () => Moved?.Invoke(-1));
        Up.TooltipText = Lines.Text("paint.forward");
        Down.TooltipText = Lines.Text("paint.back");
        FlipAcross = PaintLook.Press("⇄", () => FlipPressed?.Invoke(false));
        FlipDown = PaintLook.Press("⇅", () => FlipPressed?.Invoke(true));
        FlipAcross.TooltipText = Lines.Text("paint.flip_across");
        FlipDown.TooltipText = Lines.Text("paint.flip_down");
        Copy = PaintLook.Press(Lines.Text("paint.duplicate"), () => DuplicatePressed?.Invoke());
        Flatten = PaintLook.Press(Lines.Text("paint.flatten"), () => FlattenPressed?.Invoke());
        AllParts = new CheckBox { Text = Lines.Text("paint.all_parts") };
        AllParts.Toggled += on => PartsToggled?.Invoke(on);
        Delete = Wide(PaintLook.Press(Lines.Text("paint.delete"), () => DeletePressed?.Invoke()));
        column.AddChild(Row(Image, Text));
        column.AddChild(_list);
        column.AddChild(_edits);
        _words.AddChild(_text);
        _words.AddChild(_font);
        foreach (var control in new Control[] { _words, AllParts, Row(Up, Down, FlipAcross, FlipDown, Delete), Copy, Flatten })
        {
            _edits.AddChild(control);
        }

        foreach (string font in PaintArt.Fonts)
        {
            _font.AddItem(font);
        }

        _list.ItemSelected += i => Picked?.Invoke(_items[_items.Count - 1 - (int)i]);
        _text.TextChanged += _ => Typed?.Invoke(_text.Text, Font());
        _text.TextSubmitted += _ => _text.ReleaseFocus();
        _font.ItemSelected += _ => Typed?.Invoke(_text.Text, Font());
        (_list.Visible, _edits.Visible) = (false, false);
    }

    /// <summary>Raised with the path of the picture file the player chose.</summary>
    public event Action<string>? ImagePicked;

    public event Action? TextPressed;

    public event Action<PaintItem>? Picked;

    /// <summary>Raised with the words and the font's name as the player changes them.</summary>
    public event Action<string, string>? Typed;

    /// <summary>Raised with 1 to bring the picked item over the next one and -1 to put it under the one before.</summary>
    public event Action<int>? Moved;

    /// <summary>Raised as the player lets the picked item cover every part of the plane it meets, or one alone.</summary>
    public event Action<bool>? PartsToggled;

    /// <summary>Raised to mirror the picked item, top for bottom or else left for right.</summary>
    public event Action<bool>? FlipPressed;

    public event Action? DuplicatePressed;

    public event Action? FlattenPressed;

    public event Action? DeletePressed;

    public Button Image { get; }

    public Button Text { get; }

    public Button Up { get; }

    public Button Down { get; }

    public Button FlipAcross { get; }

    public Button FlipDown { get; }

    public Button Copy { get; }

    public Button Flatten { get; }

    public Button Delete { get; }

    /// <summary>Gets the switch for an image or a text that lies on the plane, not on one texture.</summary>
    public CheckBox AllParts { get; }

    internal ItemList List => _list;

    internal LineEdit Words => _text;

    internal OptionButton Face => _font;

    /// <summary>Shows the items and the picked one. Cheap where nothing changed.</summary>
    public void Show(IReadOnlyList<PaintItem> items, PaintItem? picked, PaintPlacing? placing)
    {
        if (items != _items)
        {
            _items = items;
            _list.Clear();
            foreach (var (item, name) in Named(items).Reverse())
            {
                _list.AddItem(name, item is { Kind: "image", Image: { } image } ? PaintArt.Thumb(image, Thumb) : null);
            }

            _list.Visible = items.Count > 0;
            _picked = null;
        }

        int at = picked == null ? -1 : items.ToList().IndexOf(picked);
        _edits.Visible = at >= 0;
        (Up.Disabled, Down.Disabled) = (at == items.Count - 1, at == 0);
        _words.Visible = placing?.Kind == PaintItemKind.Text;
        FlipAcross.Visible = FlipDown.Visible = placing != null;
        AllParts.Visible = placing is { View: not null, Kind: PaintItemKind.Image or PaintItemKind.Text };
        if (picked == _picked)
        {
            return;
        }

        _picked = picked;
        AllParts.SetPressedNoSignal(placing?.OnePart == false);
        _list.DeselectAll();
        if (at >= 0)
        {
            _list.Select(items.Count - 1 - at);
            _list.EnsureCurrentIsVisible();
        }

        if (placing is { Kind: PaintItemKind.Text } text)
        {
            if (!_text.HasFocus())
            {
                _text.Text = text.Text;
            }

            _font.Selected = PaintArt.Fonts.ToList().IndexOf(text.Font);
        }
    }

    /// <summary>Puts the keyboard on the words, all of them marked, so that typing replaces them.</summary>
    public void FocusText()
    {
        _edits.Visible = _words.Visible = true;
        _text.Text = Lines.Text("paint.text");
        _text.GrabFocus();
        _text.SelectAll();
    }

    public void Fit(float scale)
    {
        _list.CustomMinimumSize = new Vector2(0f, 72f * scale);
        _list.FixedIconSize = new Vector2I(1, 1) * Mathf.RoundToInt(20f * scale);
    }

    private static Button Wide(Button button)
    {
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return button;
    }

    private static HBoxContainer Row(params Control[] controls)
    {
        var row = new HBoxContainer();
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    // Each item with its name, bottom first. Items of one name count up.
    private static IEnumerable<(PaintItem Item, string Name)> Named(IReadOnlyList<PaintItem> items)
    {
        var seen = new Dictionary<string, int>();
        foreach (var item in items)
        {
            string name = item.Kind switch
            {
                "image" => Lines.Text("paint.image"),
                "text" => PaintPlacing.Read(item)?.Text ?? Lines.Text("paint.text"),
                "line" => Lines.Text("paint.line"),
                "rectangle" => Lines.Text("paint.rectangle"),
                "ellipse" => Lines.Text("paint.ellipse"),
                _ => Lines.Text("paint.item"),
            };
            int count = seen[name] = seen.GetValueOrDefault(name) + 1;
            yield return (item, count == 1 ? name : FormattableString.Invariant($"{name} {count}"));
        }
    }

    private string Font() => _font.Selected >= 0 ? PaintArt.Fonts[_font.Selected] : PaintArt.Fonts[0];

    private void Browse()
    {
        var dialog = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, Filters = new[] { "*.png,*.jpg,*.jpeg" }, UseNativeDialog = true };
        dialog.FileSelected += path => ImagePicked?.Invoke(path);
        dialog.VisibilityChanged += () =>
        {
            if (!dialog.Visible)
            {
                dialog.QueueFree();
            }
        };
        AddChild(dialog);
        dialog.PopupCenteredRatio(0.6f);
    }
}
