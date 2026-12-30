using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>What the export dialog asks: the plane or all of them, the kind of files, the pattern a pack repaints and the
/// folder. Under a pack it names the surfaces whose own paint the pack leaves out. It writes nothing.</summary>
internal sealed partial class PaintExportForm : VBoxContainer
{
    private readonly PaintJob _job;
    private readonly IReadOnlyList<string> _nodes;
    private readonly Func<string, string> _planeName;
    private readonly Func<int, string> _patternName;
    private readonly Func<string, IReadOnlyList<int>> _patterns;
    private readonly OptionButton _plane = new();
    private readonly OptionButton _kind = new();
    private readonly OptionButton _pattern = new();
    private readonly Button _choose = new() { Text = Lines.Text("paint.choose"), TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
    private readonly ItemList _leftOut = new() { FocusMode = FocusModeEnum.All };
    private readonly Control[] _packOnly;
    private readonly Control[] _leftOutRow;

    /// <param name="nodes">The job's planes to offer, by model node.</param>
    /// <param name="plane">The one it opens on.</param>
    /// <param name="pattern">The pattern it opens on, where the plane has it.</param>
    /// <param name="patterns">The patterns a plane can wear, as the hangar offers them.</param>
    /// <param name="look">The editor's theme, <see cref="PaintLook.ThemeFor"/>.</param>
    public PaintExportForm(PaintJob job, IReadOnlyList<string> nodes, string plane, int pattern, Func<string, string> planeName,
        Func<int, string> patternName, Func<string, IReadOnlyList<int>> patterns, Theme look)
    {
        (_job, _nodes, _planeName, _patternName, _patterns) = (job, nodes, planeName, patternName, patterns);
        var grid = new GridContainer { Columns = 2 };
        AddChild(grid);
        AddChild(new Label { Text = Lines.Text("paint.original_art") });
        foreach (string node in nodes)
        {
            _plane.AddItem(planeName(node));
        }

        if (nodes.Count > 1)
        {
            _plane.AddItem(Lines.Text("paint.all_planes"));
        }

        _plane.Selected = Math.Max(0, nodes.ToList().FindIndex(n => string.Equals(n, plane, StringComparison.OrdinalIgnoreCase)));
        foreach (var kind in Enum.GetValues<PaintExportKind>())
        {
            _kind.AddItem(Lines.Text(kind switch { PaintExportKind.Pack => "paint.export_pack", PaintExportKind.Skins => "paint.export_skins", _ => "paint.export_layers" }), (int)kind);
        }

        _choose.CustomMinimumSize = new Vector2(320f * look.DefaultBaseScale, 0f);
        _leftOut.CustomMinimumSize = new Vector2(0f, 90f * look.DefaultBaseScale);
        Row("paint.plane", _plane);
        Row("paint.format", _kind);
        _packOnly = Row("paint.pattern", _pattern);
        _leftOutRow = Row("paint.left_out", _leftOut);
        Row("paint.folder", _choose);
        _plane.ItemSelected += _ => Refresh(_pattern.GetSelectedId());
        _kind.ItemSelected += _ => Refresh(_pattern.GetSelectedId());
        _choose.Pressed += Browse;
        FocusMode = FocusModeEnum.All;
        FocusEntered += () => _plane.GrabFocus();
        Refresh(pattern);

        Control[] Row(string label, Control control)
        {
            control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var name = new Label { Text = Lines.Text(label) };
            grid.AddChild(name);
            grid.AddChild(control);
            return new[] { name, control };
        }
    }

    /// <summary>Raised when the form may need another size or got its folder.</summary>
    public event Action? Changed;

    /// <summary>Gets the chosen folder, or null before there is one.</summary>
    public string? Folder { get; private set; }

    public PaintExportKind Kind => (PaintExportKind)_kind.GetSelectedId();

    /// <summary>Gets the pattern a pack repaints.</summary>
    public int Pattern => _pattern.GetSelectedId();

    /// <summary>Gets the picked planes, by model node.</summary>
    public IReadOnlyList<string> Planes => _plane.Selected < _nodes.Count ? new[] { _nodes[_plane.Selected] } : _nodes;

    /// <summary>Gets the lines that name what a pack leaves out.</summary>
    internal IReadOnlyList<string> LeftOut { get; private set; } = Array.Empty<string>();

    /// <summary>The system's own folder window, or the engine's where the system has none.</summary>
    public static FileDialog Picker(string? from) => new()
    {
        FileMode = FileDialog.FileModeEnum.OpenDir,
        Access = FileDialog.AccessEnum.Filesystem,
        UseNativeDialog = true,
        Title = Lines.Text("paint.folder"),
        CurrentDir = from ?? OS.GetSystemDir(OS.SystemDir.Documents),
    };

    /// <summary>Takes <paramref name="folder"/> as the place to write to.</summary>
    public void Take(string folder)
    {
        (Folder, _choose.Text, _choose.TooltipText) = (folder, folder, folder);
        Changed?.Invoke();
    }

    /// <summary>Picks the planes and the kind as the player would, null being all planes.</summary>
    internal void Pick(string? plane, PaintExportKind kind)
    {
        _plane.Selected = plane == null ? _nodes.Count : _nodes.ToList().IndexOf(plane);
        _kind.Selected = _kind.GetItemIndex((int)kind);
        Refresh(_pattern.GetSelectedId());
    }

    private void Refresh(int pick)
    {
        // A pattern one of the planes lacks is not offered for it in the hangar, so its files would never show.
        _pattern.Clear();
        foreach (int pattern in Planes.Select(_patterns).Aggregate((a, b) => a.Intersect(b).ToList()))
        {
            _pattern.AddItem(_patternName(pattern), pattern);
        }

        _pattern.Selected = Math.Max(0, _pattern.GetItemIndex(pick));
        LeftOut = Kind != PaintExportKind.Pack ? Array.Empty<string>()
            : Planes.SelectMany(p => PaintExport.LeftOut(_job, p).Select(t => $"{_planeName(p)}: {PaintSurfacePicker.NameOf(t.Surface!)} ({t.Skin})")).ToList();
        _leftOut.Clear();
        foreach (string line in LeftOut)
        {
            _leftOut.AddItem(line, selectable: false);
        }

        Array.ForEach(_packOnly, c => c.Visible = Kind == PaintExportKind.Pack);
        Array.ForEach(_leftOutRow, c => c.Visible = LeftOut.Count > 0);
        Changed?.Invoke();
    }

    private void Browse()
    {
        var picker = Picker(Folder);
        picker.DirSelected += dir => Take(Path.GetFullPath(dir));
        picker.VisibilityChanged += () =>
        {
            if (!picker.Visible)
            {
                picker.QueueFree();
            }
        };
        AddChild(picker);
        picker.PopupCenteredRatio(0.6f);
    }
}
