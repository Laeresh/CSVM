using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>What the player chose to start a job or a plane with.</summary>
/// <param name="Pattern">The hangar's 0 to 13 index. A blank start has Fortune's, whose shading it keeps.</param>
internal readonly record struct PaintStart(string Name, int Scale, string Plane, int Pattern, bool Blank);

/// <summary>The paint editor's dialogs, one at a time over the window. Enter answers with the first button and Escape
/// cancels. Godot embeds them in the game's window, so none is a window of the desktop.</summary>
internal sealed class PaintDialogs(Control over, Func<int, string> patternName, Func<string, string> planeName)
{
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

    /// <summary>Asks what to start with: for a new job when <paramref name="name"/> is given, else for one more of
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
            done(new PaintStart(
                field?.Text.Trim() ?? string.Empty, size == null ? 0 : Sizes[size.Selected], planes[craft.Selected], blank ? CustomPlaneDef.StockPattern : at, blank));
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

        // The patterns the plane has, as the hangar offers them, then the blank start.
        void ListPatterns(int pick)
        {
            start.Clear();
            int airframe = StockAirframes.IdOf(planes[craft.Selected]) ?? 0;
            foreach (int p in UI.Menu.HangarFeature.WearablePatterns(airframe))
            {
                start.AddItem(patternName(p), p);
            }

            start.AddItem(Lines.Text("paint.blank"), HangarPaintTables.PatternCount);
            int at = start.GetItemIndex(pick);
            start.Selected = at >= 0 ? at : Math.Max(0, start.GetItemIndex(CustomPlaneDef.StockPattern));
        }
    }

    /// <summary>Asks which of <paramref name="factions"/> wears a job, opening on <paramref name="pick"/>, with
    /// <paramref name="note"/> under the list where there is one. Answers its place in the list.</summary>
    public void Faction(string title, IReadOnlyList<string> factions, int pick, string? note, Action<int> done)
    {
        var list = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (string faction in factions)
        {
            list.AddItem(faction);
        }

        list.Selected = factions.Count == 0 ? -1 : Math.Clamp(pick, 0, factions.Count - 1);
        var dialog = Made(title, () => done(list.Selected));
        dialog.GetOkButton().Disabled = factions.Count == 0;
        var column = new VBoxContainer();
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = Lines.Text("paint.faction") });
        row.AddChild(list);
        column.AddChild(row);
        if (note != null)
        {
            column.AddChild(new Label { Text = note });
        }

        dialog.AddChild(column);
        Pop(dialog, list);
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
