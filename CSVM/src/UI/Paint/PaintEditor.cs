using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The paint editor's window: the job list (<see cref="PaintJobList"/>) or the open job's <see cref="PaintWorkbench"/>,
/// a header that saves and leaves, and the <see cref="PaintMessageBar"/>. It decides what is open and asks before work
/// is lost. The files are <see cref="PaintJobStore"/>'s and the open job is a <see cref="PaintSession"/>.
/// It stands over the hangar (<see cref="PaintVisit"/>) or in the menu's place for <c>--paint-editor</c>. Each change on
/// disk opens <see cref="PaintJobs.Current"/> again. Painting tools belong to the workbench's parts, never in here.
/// </summary>
public sealed partial class PaintEditor : Control
{
    // What follows --paint-editor= to pose a dialog for a capture. No job id holds a colon.
    private const string NewAid = ":new";
    private const string LeaveAid = ":leave:";
    private const string ExportAid = ":export:";

    private readonly string? _aid;
    private readonly Action _leave;
    private readonly PaintVisit? _visit;
    private readonly PaintJobStore _store;
    private readonly PaintRecovery _recovery;
    private readonly UiStrings _strings;
    private readonly PaintDialogs _dialogs;
    private readonly PaintJobList _jobs = new();
    private readonly PaintWorkbench _bench;
    private readonly PaintMessageBar _messages = new();
    private readonly Label _name = new() { TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly OptionButton _plane = new();
    private readonly MarginContainer _margin = new();
    private readonly List<Control> _openOnly = new();
    private readonly Button _save;
    private readonly Button _add;
    private readonly Button _export;
    private readonly Button _close;
    private readonly CancellationTokenSource _gone = new();
    private Task<string>? _exporting;
    private PaintSession? _session;
    private string? _last;
    private float _scale;

    /// <param name="folder">The paint folder, <see cref="PaintJobs.Folder"/>.</param>
    /// <param name="recovery">The folder of user data the recovery copies lie in.</param>
    /// <param name="visit">The hangar's plane, or null for a start of its own.</param>
    /// <param name="open">The job to open, or null for the list.</param>
    /// <param name="leave">Called once the player is done, to free the editor.</param>
    /// <param name="options">The player's settings, or null for the defaults, which a deterministic run takes.</param>
    public PaintEditor(GameData data, string dataRoot, string folder, string recovery, PaintVisit? visit, string? open, Action leave, OptionsStore? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        Name = "paint_editor";
        (_visit, _aid, _leave) = (visit, open ?? visit?.Job, leave);
        _store = new PaintJobStore(folder);
        _recovery = new PaintRecovery(recovery);
        _strings = UiStrings.TryLoad(dataRoot) ?? UiStrings.Empty;
        _dialogs = new PaintDialogs(this, p => HangarFeature.PatternLabel(_strings, p), PlaneName);
        _bench = new PaintWorkbench(data, dataRoot, _messages, options);
        _save = PaintLook.Press(Lines.Text("paint.save"), () => Save());
        _add = PaintLook.Press(Lines.Text("paint.add_plane"), AddPlane);
        _export = PaintLook.Press(Lines.Text("paint.export"), Export);
        _close = PaintLook.Press(Lines.Text("paint.close"), Leave);
        Build();
    }

    /// <summary>The recovery copies' folder under user data.</summary>
    public static string RecoveryFolder => Path.Combine(UserData.Root, "PaintRecovery");

    /// <summary>Gets the open job, or null on the list.</summary>
    public PaintSession? Session => _session;

    /// <summary>Gets the dialog showing, or null.</summary>
    internal AcceptDialog? Dialog => _dialogs.Showing;

    internal PaintJobList Jobs => _jobs;

    internal PaintWorkbench Bench => _bench;

    internal PaintMessageBar Messages => _messages;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Resized += Fit;
        Fit();
        ShowList(null);
        OfferRecovery(_recovery.Ids);
    }

    public override void _Process(double delta) => Step(delta);

    // A quit or a presentation that ends takes the editor down without asking, so the copy is written now.
    // A running export stops after the file it is at and deletes its folder, before the process ends under it.
    public override void _ExitTree()
    {
        _session?.KeepCopy();
        if (_exporting is { } running)
        {
            _gone.Cancel();
            Task.WaitAny(running);
            Log.Info("ui", $"paint editor: closed during an export ({running.Status})");
        }

        _gone.Dispose();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_dialogs.Showing != null || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            Leave();
        }
        else if (key.Keycode == Key.S && key.IsCommandOrControlPressed() && _session != null)
        {
            GetViewport().SetInputAsHandled();
            Save();
        }
    }

    /// <summary>One frame: the end of an export, and the open job's two views and recovery copy.</summary>
    public void Step(double delta)
    {
        if (_exporting is { IsCompleted: true })
        {
            EndExport();
        }

        if (_session is not { } session)
        {
            return;
        }

        _bench.Step((float)delta);
        _save.Disabled = !session.Unsaved;
        if (session.Step(delta) is { } failed)
        {
            _messages.Refuse(Lines.Format("paint.no_recovery", failed));
        }
    }

    /// <summary>Saves the open job. False where that failed, with the reason in the message bar and nothing lost.</summary>
    public bool Save()
    {
        _bench.Settle();
        if (_session is not { } session || !Try(session.Save, "paint.not_saved"))
        {
            return false;
        }

        _last = session.Id;
        Reread();
        return true;
    }

    /// <summary>Closes the window, asking first where work is unsaved. It stays open until a running export is done.</summary>
    public void Leave()
    {
        if (_exporting != null)
        {
            return;
        }

        LetGo(() =>
        {
            _leave();
            _visit?.Done(PaintJobs.Current.Covering(_last, _visit.Plane));
        });
    }

    private static void Reread() => PaintJobs.Current = PaintJobs.Current.Reopen();

    private string PlaneName(string node) => StockAirframes.IdOf(node) is { } id ? _strings.Text(3020 + id, node) : node;

    private void Build()
    {
        AddChild(new ColorRect { Color = PaintLook.Desk, MouseFilter = MouseFilterEnum.Stop }.Filled());
        AddChild(_margin.Filled());
        var column = new VBoxContainer();
        _margin.AddChild(column);
        var header = new HBoxContainer();
        column.AddChild(header);
        var jobs = PaintLook.Press(Lines.Text("paint.jobs"), () => LetGo(() => ShowList(_last)));
        header.AddChild(jobs);
        header.AddChild(_name);
        header.AddChild(_plane);
        header.AddChild(_add);
        header.AddChild(_export);
        header.AddChild(_save);
        header.AddChild(_close);
        _openOnly.AddRange(new Control[] { jobs, _plane, _add, _export, _save, _bench });
        foreach (var page in new Control[] { _jobs, _bench })
        {
            page.SizeFlagsVertical = SizeFlags.ExpandFill;
            column.AddChild(page);
        }

        column.AddChild(_messages);
        _plane.ItemSelected += i => OpenPlane(_plane.GetItemMetadata((int)i).AsString());
        _bench.Layers.ColourPicked += (slot, rgb) =>
        {
            _session?.SetColour(slot, rgb);
            _bench.Repaint();
        };
        _jobs.NewPressed += New;
        _jobs.OpenPressed += id => Open(id);
        _jobs.DuplicatePressed += Duplicate;
        _jobs.RenamePressed += Rename;
        _jobs.RemovePressed += Remove;
    }

    private void Fit()
    {
        float scale = PaintLook.ScaleFor(Size);
        if (scale == _scale)
        {
            return;
        }

        _scale = scale;
        Theme = PaintLook.ThemeFor(scale);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" })
        {
            _margin.AddThemeConstantOverride(side, Mathf.RoundToInt(8f * scale));
        }

        _bench.Fit(scale);
    }

    private void ShowList(string? pick)
    {
        _session = null;
        _openOnly.ForEach(c => c.Visible = false);
        _jobs.Visible = true;
        _name.Text = Lines.Text("paint.jobs");
        _jobs.Show(PaintJobs.Current, pick, PlaneName);
    }

    // Each copy a run left is answered before anything else opens.
    private void OfferRecovery(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            Begin();
            return;
        }

        AskRecovery(ids[0], () => OfferRecovery(ids.Skip(1).ToList()));
    }

    // Cancel answers nothing: the copy stays, and the job asks again before it opens.
    private void AskRecovery(string id, Action discarded)
    {
        string name = PaintJobs.Current.Jobs.TryGetValue(id, out var job) ? job.Name : id;
        _dialogs.Ask(
            Lines.Format("paint.recover_question", name),
            Lines.Text("paint.restore"), () =>
            {
                PaintJob? kept = null;
                if (!Try(() => kept = _recovery.Load(id), "paint.not_opened") || !Enter(id, kept!, unsaved: true))
                {
                    ShowList(null);
                }
            },
            Lines.Text("paint.discard"), () =>
            {
                _recovery.Drop(id);
                discarded();
            });
    }

    // What the window opens on: the hangar's job, a new one from its pattern, the command line's job, or the list.
    private void Begin()
    {
        if (_aid?.StartsWith(LeaveAid, StringComparison.Ordinal) == true)
        {
            if (Open(_aid[LeaveAid.Length..]))
            {
                _session!.SetColour(0, new byte[] { 40, 90, 60 });
                _bench.Show(_session);
                Leave();
            }
        }
        else if (_aid?.StartsWith(ExportAid, StringComparison.Ordinal) == true)
        {
            if (Open(_aid[ExportAid.Length..]) && !_export.Disabled)
            {
                Export();
            }
        }
        else if (_aid == NewAid || (_aid == null && _visit != null))
        {
            New();
        }
        else if (!string.IsNullOrEmpty(_aid))
        {
            Open(_aid);
        }
    }

    private bool Open(string id)
    {
        // Work on the job would write over a copy nobody has answered yet.
        if (_recovery.Ids.Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            AskRecovery(id, () => Enter(id));
            return false;
        }

        return Enter(id);
    }

    private bool Enter(string id)
    {
        PaintJob? job = null;
        return Try(() => job = _store.Load(id), "paint.not_opened") && Enter(id, job!, unsaved: false);
    }

    private bool Enter(string id, PaintJob job, bool unsaved)
    {
        var session = new PaintSession(_store, _recovery, id, job, PaintJobs.Current.Pattern, _bench.Plane.Skins, unsaved);
        string? plane = _visit != null && job.Planes.ContainsKey(_visit.Plane) ? _visit.Plane : job.Planes.Keys.FirstOrDefault(p => StockAirframes.IdOf(p) != null);
        if (plane != null && !Try(() => session.Open(plane), "paint.not_opened"))
        {
            return false;
        }

        (_session, _last) = (session, id);
        _jobs.Visible = false;
        _openOnly.ForEach(c => c.Visible = true);
        ShowSession();
        if (plane == null)
        {
            AddPlane();
        }

        return true;
    }

    private void ShowSession()
    {
        var session = _session!;
        _name.Text = session.Job.Name;
        _plane.Clear();
        foreach (string node in StockAirframes.Nodes.Where(session.Job.Planes.ContainsKey))
        {
            _plane.AddItem(PlaneName(node));
            _plane.SetItemMetadata(_plane.ItemCount - 1, node);
            if (string.Equals(node, session.Plane, StringComparison.OrdinalIgnoreCase))
            {
                _plane.Selected = _plane.ItemCount - 1;
            }
        }

        _add.Disabled = Uncovered().Count == 0;
        _export.Disabled = _exporting != null || _plane.ItemCount == 0;
        _save.Disabled = !session.Unsaved;
        _bench.Show(session);
        if (IsInsideTree())
        {
            _plane.GrabFocus();
        }
    }

    private List<string> Uncovered() => StockAirframes.Nodes.Where(n => _session?.Job.Planes.ContainsKey(n) == false).ToList();

    private void OpenPlane(string node)
    {
        _bench.Settle();
        Try(() => _session!.Open(node), "paint.not_opened");
        ShowSession();
    }

    private void AddPlane()
    {
        _bench.Settle();
        var free = Uncovered();
        if (free.Count > 0)
        {
            _dialogs.Start(Lines.Text("paint.add_plane"), null, free, _visit?.Plane, _visit?.Pattern ?? CustomPlaneDef.StockPattern, start =>
            {
                if (Try(() => _session!.AddPlane(start.Plane, FolderOf(start.Pattern), start.Blank), "paint.not_opened"))
                {
                    ShowSession();
                }
            });
        }
    }

    // The files are written on another thread from a copy of the job, so painting goes on meanwhile.
    private void Export()
    {
        _bench.Settle();
        var job = _session!.Snapshot();
        var jobs = PaintJobs.Current;
        string open = _session.Plane!;
        int worn = Enumerable.Range(0, HangarPaintTables.PatternCount).FirstOrDefault(p => FolderOf(p) == job.Planes[open].Base, CustomPlaneDef.StockPattern);
        var form = new PaintExportForm(job, StockAirframes.Nodes.Where(job.Planes.ContainsKey).ToList(), open, worn, PlaneName,
            p => HangarFeature.PatternLabel(_strings, p), n => HangarFeature.WearablePatterns(StockAirframes.IdOf(n) ?? 0), Theme);
        _dialogs.Export(form, () =>
        {
            var planes = form.Planes.Select(n => new PaintExportPlane(n, PlaneName(n), _bench.Plane.Skins(n).Select(s => s.Skin).ToList())).ToList();
            var (folder, kind, pattern) = (form.Folder!, form.Kind, FolderOf(form.Pattern));
            _export.Disabled = _close.Disabled = true;
            var stop = _gone.Token;
            _messages.Tell(Lines.Text("paint.exporting"));
            _exporting = Task.Run(() => PaintExport.Write(folder, job, kind, planes, pattern, jobs.Pattern, stop));
        });
    }

    private void EndExport()
    {
        var done = _exporting!;
        _exporting = null;
        _close.Disabled = false;
        _export.Disabled = _plane.ItemCount == 0;
        string made = string.Empty;
        if (Try(() => made = done.GetAwaiter().GetResult(), "paint.not_exported"))
        {
            _messages.Tell(Lines.Format("paint.exported", made));
        }
    }

    private void New() => _dialogs.Start(
        Lines.Text("paint.create"), string.Empty, StockAirframes.Nodes, _visit?.Plane ?? StockAirframes.Node(HangarFeature.DefaultAirframe),
        _visit?.Pattern ?? CustomPlaneDef.StockPattern, start =>
        {
            // The hangar's own picks where the job starts from what the plane wears, else the pattern's defaults.
            var look = _visit;
            if (look == null || look.Plane != start.Plane || look.Pattern != start.Pattern)
            {
                var plain = new CustomPlaneDef { Airframe = StockAirframes.IdOf(start.Plane) ?? 0 };
                plain.LoadPatternDefaults(start.Pattern);
                look = PaintVisit.Of(plain, _ => { });
            }

            var job = new PaintJob { Name = start.Name, Scale = start.Scale, Colors = look.Colours, Decals = look.Decals };
            job.Planes[start.Plane] = new PaintJobPlane { Base = FolderOf(start.Pattern), Blank = start.Blank };
            string? id = null;
            if (Try(() => id = _store.Add(job), "paint.not_saved"))
            {
                Reread();
                Open(id!);
            }
        });

    private void Duplicate(string id)
    {
        string name = PaintJobs.Current.Jobs[id].Name, copy = name;
        for (int n = 2; PaintJobs.Current.Jobs.Values.Any(j => string.Equals(j.Name, copy, StringComparison.OrdinalIgnoreCase)); n++)
        {
            string number = n.ToString(CultureInfo.InvariantCulture);
            copy = $"{name[..Math.Min(name.Length, 60 - number.Length)].TrimEnd()} {number}";
        }

        Change(() => _store.Duplicate(id, copy));
    }

    private void Rename(string id) => _dialogs.Name(Lines.Text("paint.rename"), PaintJobs.Current.Jobs[id].Name, name => Change(() =>
    {
        _store.Rename(id, name);
        return id;
    }));

    private void Remove(string id) => _dialogs.Ask(
        Lines.Format("paint.remove_question", PaintJobs.Current.Jobs[id].Name), Lines.Text("paint.remove"), () => Change(() =>
        {
            _store.Remove(id);
            return null;
        }));

    // A change of the list's files, with the job it answers picked after it.
    private void Change(Func<string?> change)
    {
        string? pick = null;
        Try(() => pick = change(), "paint.not_changed");
        Reread();
        ShowList(pick);
    }

    // Goes on once no work is unsaved: at once, after a save, or after the player gives it up.
    private void LetGo(Action then)
    {
        _bench.Settle();

        if (_session is not { Unsaved: true } session)
        {
            then();
            return;
        }

        _dialogs.Ask(
            Lines.Format("paint.save_question", session.Job.Name),
            Lines.Text("paint.save"), () =>
            {
                if (Save())
                {
                    then();
                }
            },
            Lines.Text("paint.discard"), () =>
            {
                session.Discard();
                then();
            });
    }

    private string FolderOf(int pattern) => new PaintScheme { Pattern = CustomPlaneBuild.PatternName(pattern) }.FolderName;

    // Runs a step that reads or writes files. Its refusal goes to the message bar under the line `refusal`.
    private bool Try(Action step, string refusal)
    {
        try
        {
            step();
            _messages.Clear();
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("ui", $"paint editor: {refusal}: {e.Message}");
            _messages.Refuse(Lines.Format(refusal, e.Message));
            return false;
        }
    }
}
