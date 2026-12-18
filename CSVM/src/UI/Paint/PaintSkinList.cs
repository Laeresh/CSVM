using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The textures of the open plane, one of them picked. Surface copies of a texture are not listed here.</summary>
internal sealed partial class PaintSkinList : PanelContainer
{
    private readonly ItemList _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AllowSearch = false };
    private List<string> _skins = new();

    public PaintSkinList()
    {
        var column = new VBoxContainer();
        column.AddChild(new Label { Text = Lines.Text("paint.textures") });
        column.AddChild(_list);
        AddChild(column);
        _list.ItemSelected += i => Picked?.Invoke(_skins[(int)i]);
    }

    /// <summary>Raised when the player picks another texture.</summary>
    public event Action<string>? Picked;

    /// <summary>Gets the picked texture, or null with no plane open.</summary>
    public string? Skin => _list.GetSelectedItems() is [var at, ..] ? _skins[at] : null;

    /// <summary>Lists <paramref name="document"/>'s textures. The one picked before stays picked where the plane has it.</summary>
    public void Show(PaintDocument document)
    {
        string? before = Skin;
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
        }
    }
}
