using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The page of paint jobs: each with the factions that wear it and the planes it covers. Those that did not load
/// follow and cannot be picked. Its buttons act on the picked one. It raises what was pressed and changes no file.</summary>
internal sealed partial class PaintJobList : PanelContainer
{
    private readonly ItemList _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly HBoxContainer _buttons = new();
    private readonly List<Button> _forPicked = new();
    private List<string> _ids = new();
    private bool _held;

    public PaintJobList()
    {
        var column = new VBoxContainer();
        column.AddChild(_list);
        column.AddChild(_buttons);
        AddChild(column);
        New = Button(Lines.Text("paint.new"), () => NewPressed?.Invoke(), false);
        Button(Lines.Text("paint.open"), () => Act(OpenPressed), true);
        Button(Lines.Text("paint.duplicate"), () => Act(DuplicatePressed), true);
        Button(Lines.Text("paint.rename"), () => Act(RenamePressed), true);
        Button(Lines.Text("paint.remove"), () => Act(RemovePressed), true);
        Assign = Button(Lines.Text("paint.assign"), () => Act(AssignPressed), true);
        _list.ItemActivated += _ => Act(OpenPressed);
        _list.ItemSelected += _ => Enable();
    }

    public event Action? NewPressed;

    public event Action<string>? OpenPressed;

    public event Action<string>? DuplicatePressed;

    public event Action<string>? RenamePressed;

    public event Action<string>? RemovePressed;

    public event Action<string>? AssignPressed;

    /// <summary>Gets the button that gives a job to a faction.</summary>
    public Button Assign { get; }

    /// <summary>Gets the button that makes a job, which takes the focus while the list is empty.</summary>
    public Button New { get; }

    /// <summary>Gets what the list shows, a text a job.</summary>
    public IEnumerable<string> Rows => Enumerable.Range(0, _list.ItemCount).Select(i => _list.GetItemText(i));

    /// <summary>Gets the picked job's id, or null.</summary>
    public string? Picked => _list.GetSelectedItems() is [var at, ..] ? _ids[at] : null;

    /// <summary>Lists <paramref name="jobs"/> with <paramref name="pick"/> picked, or the first.</summary>
    public void Show(PaintJobs jobs, string? pick, Func<string, string> planeName, Func<string, string> factionName)
    {
        _ids = jobs.Jobs.OrderBy(j => j.Value.Name, StringComparer.CurrentCultureIgnoreCase).Select(j => j.Key).ToList();
        _list.Clear();
        foreach (string id in _ids)
        {
            var job = jobs.Jobs[id];
            var worn = job.Factions.Keys.Where(f => jobs.Repaints.GetValueOrDefault(f) == id).Select(factionName).ToList();

            // The factions first: a job of many planes runs out of the list's width.
            string text = worn.Count == 0 ? job.Name : $"{job.Name}  [{string.Join(", ", worn)}]";
            _list.AddItem(job.Planes.Count == 0 ? text : $"{text}  ({string.Join(", ", job.Planes.Keys.Select(planeName))})");
        }

        foreach (var skipped in jobs.Skipped)
        {
            _list.SetItemDisabled(_list.AddItem(skipped.Shown, selectable: false), true);
        }

        if (_ids.Count > 0)
        {
            _list.Select(Math.Max(0, pick == null ? 0 : _ids.IndexOf(pick)));
            _list.EnsureCurrentIsVisible();
        }

        Enable();
        if (IsVisibleInTree())
        {
            (_ids.Count > 0 ? (Control)_list : New).GrabFocus();
        }
    }

    /// <summary>Holds every button and the list while the editor is at work on a job.</summary>
    public void Hold(bool held)
    {
        _held = New.Disabled = held;
        Enable();
    }

    private Button Button(string text, Action press, bool forPicked)
    {
        var button = PaintLook.Press(text, press);
        _buttons.AddChild(button);
        if (forPicked)
        {
            _forPicked.Add(button);
        }

        return button;
    }

    private void Enable() => _forPicked.ForEach(b => b.Disabled = _held || Picked == null);

    private void Act(Action<string>? press)
    {
        if (!_held && Picked is { } id)
        {
            press?.Invoke(id);
        }
    }
}
