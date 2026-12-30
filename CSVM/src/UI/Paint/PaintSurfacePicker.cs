using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// What paint lands on: one surface, or the skin all surfaces of a texture share. The switch and the list are one setting, so the
/// list's first entry turns the switch on and a surface turns it off. A press on the plane picks the surface under it. The flat
/// view shows and paints what is picked, so paint never goes where the player does not see it.
/// </summary>
internal sealed partial class PaintSurfacePicker : VBoxContainer
{
    private readonly OptionButton _list = new() { FitToLongestItem = false, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
    private string[] _surfaces = Array.Empty<string>();
    private string? _surface;

    public PaintSurfacePicker()
    {
        Switch = new CheckBox { Text = Lines.Text("paint.linked") };
        Reset = new Button { Text = Lines.Text("paint.reset_surface") };
        AddChild(new Label { Text = Lines.Text("paint.area") });
        AddChild(_list);
        AddChild(Switch);
        AddChild(Reset);
        Outside = new Button { Text = Lines.Text("paint.outside") };
        AddChild(Outside);
        Switch.Toggled += _ => Mark();
        _list.ItemSelected += i =>
        {
            _surface = i > 0 ? _surfaces[i - 1] : _surface;
            Switch.ButtonPressed = i == 0;
            Mark();
        };
        Show(Array.Empty<string>());
    }

    /// <summary>Gets the switch that makes every tool paint the shared skin.</summary>
    public CheckBox Switch { get; }

    /// <summary>Gets the button that drops the surface's own copy.</summary>
    public Button Reset { get; }

    /// <summary>Gets the button that hands the layers to another paint program.</summary>
    public Button Outside { get; }

    /// <summary>Gets a value indicating whether paint lands in every place that shares its texels.</summary>
    public bool Linked => Switch.ButtonPressed;

    /// <summary>Gets the surface the next stroke paints, or null for the shared skin.</summary>
    public string? Surface => Linked ? null : _surface;

    /// <summary>Gets a value indicating whether the mouse is on the list or on a button, so the plane shows which surface they mean.</summary>
    public bool Hovered => _list.IsHovered() || _list.GetPopup().Visible || Reset.IsHovered() || Outside.IsHovered();

    /// <summary>Gets the surface to point out on the plane: the open list's entry under the mouse, else the picked one.</summary>
    public string? Meant => _list.GetPopup() is { Visible: true } open && open.GetFocusedItem() is > 0 and var i ? _surfaces[i - 1] : Surface;

    internal OptionButton List => _list;

    /// <summary>A surface's name for the player, as <c>left-wing-top</c> is the top of the left wing. Two surfaces of a skin never
    /// share one.</summary>
    public static string NameOf(string surface)
    {
        string[] halves = (SkinSurfaces.WholeOf(surface) ?? surface).Split('-');
        string number = int.TryParse(halves[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? $" {n}" : string.Empty;

        // The pieces of one surface count in letters, next to the numbers that tell surfaces alike apart.
        if (SkinSurfaces.WholeOf(surface) is { } whole)
        {
            number += $" {(char)('A' - 1 + int.Parse(surface[(whole.Length + 1)..], CultureInfo.InvariantCulture))}";
        }

        int at = halves.Length > 1 && halves[0] is "left" or "right" ? 1 : 0;
        string name = PartOf(halves[at]);
        name = at == 0 ? name : halves[0] == "left" ? Lines.Format("paint.on_left", name) : Lines.Format("paint.on_right", name);
        return (at + 1 < halves.Length && FacingOf(halves[at + 1]) is { } facing ? Lines.Format("paint.facing", name, facing) : name) + number;
    }

    /// <summary>Lists the surfaces of another texture. The one picked stays where the texture has it.</summary>
    public void Show(IEnumerable<string> surfaces)
    {
        _surfaces = surfaces.OrderBy(NameOf, StringComparer.CurrentCulture).ToArray();
        _list.Clear();
        _list.AddItem(Lines.Text("paint.all_places"));
        foreach (string surface in _surfaces)
        {
            _list.AddItem(NameOf(surface));
        }

        _list.Disabled = _surfaces.Length == 0;
        Pick(_surface);
    }

    /// <summary>Takes a surface, or the first for one the texture lacks. The switch stays as it is.</summary>
    public void Pick(string? surface)
    {
        _surface = _surfaces.Contains(surface) ? surface : _surfaces.FirstOrDefault();
        Mark();
    }

    private static string PartOf(string part) => part switch
    {
        "wing" => Lines.Text("paint.part_wing"),
        "tail" => Lines.Text("paint.part_tail"),
        "nose" => Lines.Text("paint.part_nose"),
        "body" => Lines.Text("paint.part_body"),
        "fin" => Lines.Text("paint.part_fin"),
        "pod" => Lines.Text("paint.part_pod"),
        "aileron" => Lines.Text("paint.part_aileron"),
        "elevator" => Lines.Text("paint.part_elevator"),
        "rudder" => Lines.Text("paint.part_rudder"),
        "spinner" => Lines.Text("paint.part_spinner"),
        "turret" => Lines.Text("paint.part_turret"),
        "trim" => Lines.Text("paint.part_trim"),
        _ => part,
    };

    private static string? FacingOf(string facing) => facing switch
    {
        "top" => Lines.Text("paint.facing_top"),
        "bottom" => Lines.Text("paint.facing_bottom"),
        "front" => Lines.Text("paint.facing_front"),
        "rear" => Lines.Text("paint.facing_rear"),
        "inner" => Lines.Text("paint.facing_inner"),
        "outer" => Lines.Text("paint.facing_outer"),
        "left" => Lines.Text("paint.facing_left"),
        "right" => Lines.Text("paint.facing_right"),
        _ => null,
    };

    private void Mark()
    {
        _list.Selected = Linked || _surface == null ? 0 : Array.IndexOf(_surfaces, _surface) + 1;
        _list.TooltipText = _list.Text;
    }
}
