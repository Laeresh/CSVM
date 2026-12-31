using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>What the player chose to start a job or more of its planes with.</summary>
/// <param name="Planes">The plane, or with All Planes every one offered that has the pattern.</param>
/// <param name="Pattern">The hangar's 0 to 13 index. A blank start has Fortune's, whose shading it keeps.</param>
internal readonly record struct PaintStart(string Name, int Scale, IReadOnlyList<string> Planes, int Pattern, bool Blank);

/// <summary>One place a faction's paint can be assigned in.</summary>
/// <param name="Wears">Whether the faction at that place in the list wears the job there.</param>
/// <param name="Note">What assigning would replace, or null.</param>
/// <param name="Clear">Ends the assignment, or null where this window cannot.</param>
internal sealed record PaintAssignTo(string Name, Func<int, bool> Wears, Func<int, string?> Note, Action<int> Assign, Action<int>? Clear);

/// <summary>The paint editor's dialogs, one at a time over the window. Enter answers with the first button and Escape
/// cancels. Godot embeds them in the game's window, so none is a window of the desktop.</summary>
internal sealed class PaintDialogs(Control over, Func<int, string> patternName, Func<string, string> planeName)
{
    // The decals in a row of their grid: none and the fifty stock ones make four rows.
    private const int Across = 13;

    private static readonly int[] Sizes = { 1, 2, 4 };

    /// <summary>Gets the dialog showing, or null.</summary>
    public AcceptDialog? Showing { get; private set; }

    /// <summary>Asks <paramref name="question"/> with Cancel as the answer that does nothing, and a second way out where
    /// <paramref name="other"/> names one.</summary>
    public void Ask(string question, string yes, Action onYes, string? other = null, Action? onOther = null)
    {
        var dialog = Made(yes, onYes);
        dialog.DialogText = question;
        if (other != null)
        {
            dialog.AddButton(other).Pressed += () =>
            {
                Close(dialog);
                onOther?.Invoke();
            };
        }

        Pop(dialog, other == null ? dialog.GetCancelButton() : dialog.GetOkButton());
    }

    /// <summary>Asks for a job's name, <paramref name="name"/> written in.</summary>
    public void Name(string title, string name, Action<string> done)
    {
        LineEdit field = null!;
        var dialog = Made(title, () => done(field.Text.Trim()));
        field = NameField(dialog, name);
        dialog.AddChild(field);
        Pop(dialog, field);
    }

    /// <summary>Asks what to start with: for a new job when <paramref name="name"/> is given, else for more of
    /// <paramref name="planes"/>. The plane and the pattern open on <paramref name="plane"/> and <paramref name="pattern"/>.</summary>
    public void Start(string title, string? name, IReadOnlyList<string> planes, string? plane, int pattern, Action<PaintStart> done)
    {
        var grid = new GridContainer { Columns = 2 };
        LineEdit? field = null;
        OptionButton? size = null;
        var craft = new OptionButton();
        var start = new OptionButton();
        var dialog = Made(title, () =>
        {
            int at = start.GetSelectedId();
            bool blank = at == HangarPaintTables.PatternCount;
            int worn = blank ? CustomPlaneDef.StockPattern : at;
            done(new PaintStart(
                field?.Text.Trim() ?? string.Empty, size == null ? 0 : Sizes[size.Selected], Picked().Where(p => Wears(p, worn)).ToList(), worn, blank));
        });
        if (name != null)
        {
            field = NameField(dialog, name);
            Row(Lines.Text("paint.name"), field);
            size = new OptionButton();
            foreach (int times in Sizes)
            {
                size.AddItem(string.Create(CultureInfo.InvariantCulture, $"{times}x"));
            }

            size.Selected = Sizes.Length - 1;
            Row(Lines.Text("paint.size"), size);
        }

        foreach (string node in planes)
        {
            craft.AddItem(planeName(node));
        }

        if (planes.Count > 1)
        {
            craft.AddItem(Lines.Text("paint.all_planes"));
        }

        craft.Selected = Math.Max(0, plane == null ? 0 : planes.ToList().IndexOf(plane));
        Row(Lines.Text("paint.plane"), craft);
        Row(Lines.Text("paint.pattern"), start);
        ListPatterns(pattern);
        craft.ItemSelected += _ => ListPatterns(start.GetSelectedId());
        dialog.AddChild(grid);
        Pop(dialog, field ?? (Control)craft);

        void Row(string label, Control control)
        {
            control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            grid.AddChild(new Label { Text = label });
            grid.AddChild(control);
        }

        IEnumerable<string> Picked() => craft.Selected < planes.Count ? new[] { planes[craft.Selected] } : planes;

        static bool Wears(string node, int pattern) => HangarPaintTables.Default.Available(pattern, ModPlanes.Current.AirframeOf(node) ?? 0);

        // The patterns the plane has, as the hangar offers them, then the blank start. For all planes, those any of them has.
        void ListPatterns(int pick)
        {
            start.Clear();
            foreach (int p in Enumerable.Range(0, HangarPaintTables.PatternCount).Where(p => Picked().Any(n => Wears(n, p))))
            {
                start.AddItem(patternName(p), p);
            }

            start.AddItem(Lines.Text("paint.blank"), HangarPaintTables.PatternCount);
            int at = start.GetItemIndex(pick);
            start.Selected = at >= 0 ? at : Math.Max(0, start.GetItemIndex(CustomPlaneDef.StockPattern));
        }
    }

    /// <summary>Asks for one of <paramref name="decals"/> or none, which is -1, opening on <paramref name="picked"/>.</summary>
    public void Decal(string title, IReadOnlyList<(string Name, Texture2D? Picture)> decals, int picked, Action<int> done)
    {
        int side = Mathf.RoundToInt(48f * over.Theme.DefaultBaseScale);
        var list = new ItemList { MaxColumns = Across, SameColumnWidth = true, FixedColumnWidth = side + (side / 6), IconMode = ItemList.IconModeEnum.Top, FixedIconSize = new Vector2I(side, side), AutoHeight = true };

        // Four pixels lie between two columns at every scale, and the frame takes the rest.
        list.CustomMinimumSize = new Vector2((Across * (list.FixedColumnWidth + 4)) + (side / 2), 0f);
        list.AddItem(Lines.Text("paint.none"));
        foreach (var (name, picture) in decals)
        {
            list.SetItemTooltip(list.AddIconItem(picture), name);
        }

        list.Select(Math.Clamp(picked + 1, 0, decals.Count));
        var dialog = Made(Lines.Text("paint.choose"), () => done(list.GetSelectedItems()[0] - 1));
        dialog.Title = title;
        dialog.AddChild(list);
        list.ItemActivated += _ => dialog.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        Pop(dialog, list);
    }

    /// <summary>Shows <paramref name="content"/> with nothing to answer.</summary>
    public void Show(string title, Control content)
    {
        var dialog = Made(Lines.Text("paint.close"), () => { });
        dialog.Title = title;
        dialog.GetCancelButton().Hide();
        dialog.AddChild(content);
        Pop(dialog, content);
    }

    /// <summary>Asks which of <paramref name="factions"/> wears a job, and in which of <paramref name="places"/> where there are
    /// several. It opens on the first faction that wears the job already, and Clear is live on those.</summary>
    public void Faction(string title, IReadOnlyList<string> factions, IReadOnlyList<PaintAssignTo> places)
    {
        var to = places[0];
        var list = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var note = new Label();
        foreach (string faction in factions)
        {
            list.AddItem(faction);
        }

        var dialog = Made(title, () => to.Assign(list.Selected));
        dialog.GetOkButton().Disabled = factions.Count == 0;
        var clear = dialog.AddButton(Lines.Text("paint.clear"));
        clear.Pressed += () =>
        {
            Close(dialog);
            to.Clear!(list.Selected);
        };
        var grid = new GridContainer { Columns = 2 };
        if (places.Count > 1)
        {
            var place = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            foreach (var each in places)
            {
                place.AddItem(each.Name);
            }

            place.ItemSelected += at =>
            {
                to = places[(int)at];
                Open();
            };
            grid.AddChild(new Label { Text = Lines.Text("paint.save_in") });
            grid.AddChild(place);
        }

        grid.AddChild(new Label { Text = Lines.Text("paint.faction") });
        grid.AddChild(list);
        var column = new VBoxContainer();
        column.AddChild(grid);
        column.AddChild(note);
        dialog.AddChild(column);
        list.ItemSelected += _ => Tell();
        Open();
        Pop(dialog, list);

        void Open()
        {
            list.Selected = factions.Count == 0 ? -1 : Enumerable.Range(0, factions.Count).FirstOrDefault(to.Wears, 0);
            Tell();
        }

        void Tell()
        {
            note.Text = list.Selected < 0 ? string.Empty : to.Note(list.Selected) ?? string.Empty;
            clear.Disabled = to.Clear == null || list.Selected < 0 || !to.Wears(list.Selected);
        }
    }

    /// <summary>Asks what to export and where.</summary>
    public void Export(PaintExportForm form, Action done)
    {
        var dialog = Made(Lines.Text("paint.export"), done);
        dialog.AddChild(form);
        void Fit()
        {
            dialog.GetOkButton().Disabled = form.Folder == null;
            dialog.ResetSize();
            dialog.MoveToCenter();
        }

        form.Changed += Fit;
        Pop(dialog, form);
        Fit();
    }

    // The name a job file takes: 1 to 64 characters that are not all blank.
    private static LineEdit NameField(ConfirmationDialog dialog, string name)
    {
        var field = new LineEdit { Text = name, MaxLength = 64, SelectAllOnFocus = true };
        field.CustomMinimumSize = new Vector2(dialog.GetOkButton().GetThemeDefaultFontSize() * 16f, 0f);
        field.TextChanged += text => dialog.GetOkButton().Disabled = text.Trim().Length == 0;
        dialog.GetOkButton().Disabled = name.Trim().Length == 0;
        dialog.RegisterTextEnter(field);
        return field;
    }

    private ConfirmationDialog Made(string yes, Action onYes)
    {
        Showing?.QueueFree();
        var dialog = new ConfirmationDialog { Title = yes, OkButtonText = yes, CancelButtonText = Lines.Text("paint.cancel") };
        dialog.Confirmed += () =>
        {
            Close(dialog);
            onYes();
        };
        dialog.Canceled += () => Close(dialog);
        over.AddChild(dialog);
        Showing = dialog;
        return dialog;
    }

    private void Pop(AcceptDialog dialog, Control focus)
    {
        dialog.ResetSize();
        dialog.PopupCentered();
        focus.GrabFocus();
    }

    private void Close(AcceptDialog dialog)
    {
        dialog.Hide();
        dialog.QueueFree();
        if (Showing == dialog)
        {
            Showing = null;
        }
    }
}
