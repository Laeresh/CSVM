using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The textures of the open plane, one of them picked. Surface copies of a texture are not listed here.</summary>
internal sealed partial class PaintSkinList : PanelContainer
{
    private static readonly int[] Scales = { 1, 2, 4, 8 };

    private readonly ItemList _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AllowSearch = false };
    private readonly OptionButton _scale = new() { TooltipText = Lines.Text("paint.size") };
    private List<string> _skins = new();
    private PaintDocument? _document;

    public PaintSkinList()
    {
        // The picked texture's size sits on the heading's line, so the editor still fits 1280x720.
        var heading = new HBoxContainer();
        heading.AddChild(new Label { Text = Lines.Text("paint.textures"), SizeFlagsHorizontal = SizeFlags.ExpandFill });
        foreach (int times in Scales)
        {
            _scale.AddItem(string.Create(CultureInfo.InvariantCulture, $"{times}x"));
        }

        foreach (string box in new[] { "normal", "hover", "pressed", "focus", "hover_pressed" })
        {
            _scale.AddThemeStyleboxOverride(box, new StyleBoxEmpty());
        }

        heading.AddChild(_scale);
        var column = new VBoxContainer();
        column.AddChild(heading);
        column.AddChild(_list);
        AddChild(column);
        _list.ItemSelected += i =>
        {
            ShowScale();
            Picked?.Invoke(_skins[(int)i]);
        };
        _scale.ItemSelected += i =>
        {
            if (Skin is { } skin)
            {
                Rescaled?.Invoke(skin, Scales[i]);
            }
        };
    }

    /// <summary>Raised when the player picks another texture.</summary>
    public event Action<string>? Picked;

    /// <summary>Raised when the player picks another size for the picked texture, in painted texels per texel of the game's.</summary>
    public event Action<string, int>? Rescaled;

    /// <summary>Gets the picked texture, or null with no plane open.</summary>
    public string? Skin => _list.GetSelectedItems() is [var at, ..] ? _skins[at] : null;

    /// <summary>Gets the picker of the picked texture's size.</summary>
    internal OptionButton Size => _scale;

    /// <summary>Lists <paramref name="document"/>'s textures. The one picked before stays picked where the plane has it.</summary>
    public void Show(PaintDocument document)
    {
        string? before = Skin;
        _document = document;
        _skins = document.Targets.Where(t => t.Surface == null).Select(t => t.Skin).Order(StringComparer.OrdinalIgnoreCase).ToList();
        _list.Clear();
        foreach (string skin in _skins)
        {
            _list.AddItem(skin);
        }

        if (_skins.Count > 0)
        {
            Pick(_skins[Math.Max(0, before == null ? 0 : _skins.IndexOf(before))]);
        }
    }

    /// <summary>Picks a texture without raising <see cref="Picked"/>, as a click on the 3D plane needs.</summary>
    public void Pick(string skin)
    {
        int at = _skins.FindIndex(s => string.Equals(s, skin, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            _list.Select(at);
            _list.EnsureCurrentIsVisible();
            ShowScale();
        }
    }

    private void ShowScale()
    {
        if (_document != null && Skin is { } skin)
        {
            _scale.Select(Array.IndexOf(Scales, _document.ScaleOf(skin)));
        }
    }
}
