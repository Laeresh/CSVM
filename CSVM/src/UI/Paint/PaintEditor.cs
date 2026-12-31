using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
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
    private const string AssignAid = ":assign:";
    private const string DecalAid = ":decal:";
    private const string ZeppelinAid = ":zeppelin:";
    private const string AllAid = ":all:";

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
    private readonly Button _all;
    private readonly Button _add;
    private readonly Button _zeppelin;
    private readonly Button _export;
    private readonly Button _close;
    private readonly CancellationTokenSource _gone = new();
    private readonly GameData _data;
    private readonly string _dataRoot;

    // The source checkout whose own data takes jobs too, or null in an installed game.
    private readonly ShippedPaint? _shipped;
    private Task<string>? _exporting;
    private (Task<string> Work, string Faction)? _assigning;
    private PaintPagePictures? _pictures;
    private PaintSession? _session;
    private string? _last;
    private float _scale;

    // The stock decals' pictures, read with the first job, and what the zeppelin was last shown as.
    private Texture2D?[]? _decals;
    private (string? Faction, string Class) _hull = (null, CargoHull.Node);

    /// <param name="folder">The paint folder, <see cref="PaintJobs.Folder"/>.</param>
    /// <param name="recovery">The folder of user data the recovery copies lie in.</param>
    /// <param name="visit">The hangar's plane, or null for a start of its own.</param>
    /// <param name="open">The job to open, or null for the list.</param>
    /// <param name="leave">Called once the player is done, to free the editor.</param>
    /// <param name="options">The player's settings, or null for the defaults, which a deterministic run takes.</param>
    public PaintEditor(GameData data, string dataRoot, string folder, string recovery, PaintVisit? visit, string? open, Action leave, OptionsStore? options = null, ShippedPaint? shipped = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        Name = "paint_editor";
        (_data, _dataRoot, _shipped) = (data, dataRoot, shipped);
        (_visit, _aid, _leave) = (visit, open ?? visit?.Job, leave);
        _store = new PaintJobStore(folder);
        _recovery = new PaintRecovery(recovery);
        _strings = UiStrings.TryLoad(dataRoot) ?? UiStrings.Empty;
        _dialogs = new PaintDialogs(this, p => HangarPaint.PatternLabel(_strings, p), PlaneName);
        _bench = new PaintWorkbench(data, dataRoot, _messages, options);
        _save = PaintLook.Press(Lines.Text("paint.save"), () => Save());
        _all = new Button { Text = Lines.Text("paint.all_planes"), ToggleMode = true };
        _all.Toggled += ShowAll;
        _add = PaintLook.Press(Lines.Text("paint.add_plane"), AddPlane);
        _zeppelin = PaintLook.Press(Lines.Text("paint.zeppelin"), ShowZeppelin);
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
        PaintOutside.Sweep(_bench.Outside.Root, DateTime.UtcNow);
        OfferRecovery(_recovery.Ids);
    }

    public override void _Process(double delta) => Step(delta);

    // A quit or a presentation that ends takes the editor down without asking, so the copy is written now.
    // A running export stops after the file it is at and deletes its folder, before the process ends under it.
    public override void _ExitTree()
    {
        if (_session is { } session)
        {
            _bench.Outside.Collect(session, all: true);
            session.KeepCopy();
        }

        _bench.Outside.Close();
        if (_exporting is { } running)
        {
            _gone.Cancel();
            Task.WaitAny(running);
            Log.Info("ui", $"paint editor: closed during an export ({running.Status})");
        }

        // So the job is not shipped without the faction that wears it.
        if (_assigning is { } assigning)
        {
            Task.WaitAny(assigning.Work);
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
            if (_all.ButtonPressed)
            {
                _all.ButtonPressed = false;
            }
            else
            {
                Leave();
            }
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

        StepAssign();
        if (_session is not { } session)
        {
            return;
        }

        // A save out of another paint program paints the open plane meanwhile.
        if (_all.ButtonPressed && _bench.Overview.Stale)
        {
            ShowAll(true);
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
        if (_session is { } open && _bench.Outside.Collect(open, all: false))
        {
            _bench.Repaint();
        }

        if (_session is not { } session || !Try(session.Save, "paint.not_saved"))
        {
            return false;
        }

        _last = session.Id;
        Reread();
        return true;
    }

    /// <summary>Closes the window, asking first where work is unsaved. It stays open until a running export or assignment is done.</summary>
    public void Leave()
    {
        if (_exporting != null || _assigning != null || _pictures != null)
        {
            return;
        }

        LetGo(() =>
        {
            _leave();
            _visit?.Done(PaintJobs.Current.Covering(_last, _visit.Plane));
        });
    }

    // The page says itself where a picture is missing, so a failure here takes nothing from the assignment.
    private static void TryDraw(Action step)
    {
        try
        {
            step();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("ui", $"paint editor: no pictures for the faction page: {e.Message}");
        }
    }

    // Factions are given and taken on the list, so the saved job knows them better than an older copy of its paint.
    private static PaintJob WithFactionsOf(PaintJob? saved, PaintJob copy)
    {
        copy.Factions = saved?.Factions ?? copy.Factions;
        return copy;
    }

    private static void Reread() => PaintJobs.Current = PaintJobs.Current.Reopen();

    private string PlaneName(string node) => StockAirframes.IdOf(node) is { } id ? _strings.Text(3020 + id, node) : ModPlanes.Current.Find(node)?.Name ?? node;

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
        header.AddChild(_all);
        header.AddChild(_add);
        header.AddChild(_zeppelin);
        header.AddChild(_export);
        header.AddChild(_save);
        header.AddChild(_close);
        _openOnly.AddRange(new Control[] { jobs, _plane, _all, _add, _zeppelin, _export, _save, _bench });
        foreach (var page in new Control[] { _jobs, _bench })
        {
            page.SizeFlagsVertical = SizeFlags.ExpandFill;
            column.AddChild(page);
        }

        column.AddChild(_messages);
        _plane.ItemSelected += i => OpenPlane(_plane.GetItemMetadata((int)i).AsString());
        _bench.Skins.Rescaled += Rescale;
        _bench.Layers.ColourPicked += (slot, rgb) =>
        {
            _session?.SetColour(slot, rgb);
            _bench.Repaint();
        };
        _bench.Layers.DecalPressed += PickDecal;
        _bench.Overview.Picked += OpenPlane;
        _jobs.NewPressed += New;
        _jobs.OpenPressed += id => Open(id);
        _jobs.DuplicatePressed += Duplicate;
        _jobs.RenamePressed += Rename;
        _jobs.RemovePressed += Remove;
        _jobs.AssignPressed += Assign;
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
        _bench.Outside.Close();
        _session = null;
        _openOnly.ForEach(c => c.Visible = false);
        _jobs.Visible = true;
        _name.Text = Lines.Text("paint.jobs");
        _jobs.Show(PaintJobs.Current, pick, PlaneName, Factions.NameOf);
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
                if (!Try(() => kept = _recovery.Load(id), "paint.not_opened") || !Enter(id, WithFactionsOf(job, kept!), unsaved: true))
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
        else if (_aid?.StartsWith(AssignAid, StringComparison.Ordinal) == true)
        {
            ShowList(_aid[AssignAid.Length..]);
            if (_jobs.Picked is { } picked)
            {
                Assign(picked);
            }
        }
        else if (_aid?.StartsWith(DecalAid, StringComparison.Ordinal) == true)
        {
            if (Open(_aid[DecalAid.Length..]))
            {
                PickDecal(0);
            }
        }
        else if (_aid?.StartsWith(AllAid, StringComparison.Ordinal) == true)
        {
            _all.ButtonPressed = Open(_aid[AllAid.Length..]);
        }
        else if (_aid?.StartsWith(ZeppelinAid, StringComparison.Ordinal) == true)
        {
            if (Open(_aid[ZeppelinAid.Length..]))
            {
                ShowZeppelin();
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
        string? plane = _visit != null && job.Planes.ContainsKey(_visit.Plane) ? _visit.Plane : job.Planes.Keys.FirstOrDefault(p => ModPlanes.Current.AirframeOf(p) != null);
        if (plane != null && !Try(() => session.Open(plane), "paint.not_opened"))
        {
            return false;
        }

        (_session, _last) = (session, id);
        _all.ButtonPressed = false;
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
        foreach (string node in ModPlanes.Current.Nodes.Where(session.Job.Planes.ContainsKey))
        {
            _plane.AddItem(PlaneName(node));
            _plane.SetItemMetadata(_plane.ItemCount - 1, node);
            if (string.Equals(node, session.Plane, StringComparison.OrdinalIgnoreCase))
            {
                _plane.Selected = _plane.ItemCount - 1;
            }
        }

        _add.Disabled = Uncovered().Count == 0;
        _all.Disabled = _plane.ItemCount == 0;
        _export.Disabled = _exporting != null || _plane.ItemCount == 0;
        _save.Disabled = !session.Unsaved;
        _bench.Show(session);
        ShowDecals();
        ShowAll(_all.ButtonPressed);
        if (session.Aside.Count > 0 && !_messages.Visible)
        {
            _messages.Tell(Lines.Format("paint.other_model", string.Join(", ", session.Aside.Order())));
        }

        if (IsInsideTree())
        {
            _plane.GrabFocus();
        }
    }

    private void ShowDecals()
    {
        var textures = _bench.Plane.Stage?.Textures;
        _decals ??= Enumerable.Range(0, HangarPaintTables.DecalCount)
            .Select(i => textures?.FindByDecalIndex(i) is { } name && textures.FindImage(name, authored: true) is { } picture ? (Texture2D)TextureUpload.Create(picture) : null).ToArray();
        _bench.Layers.ShowDecals(Enumerable.Range(0, HangarPaintTables.Slots).Select(slot => _session!.Job.Decals?[slot] is { } decal and >= 0 ? _decals[decal] : null));
    }

    private void PickDecal(int slot)
    {
        _bench.Settle();
        string title = Lines.Text(slot switch { 0 => "paint.part_nose", 1 => "paint.part_tail", _ => "paint.part_wing" });
        _dialogs.Decal(title, _decals!.Select((picture, i) => (HangarPaintTables.Default.DecalName(i), picture)).ToList(), _session!.Job.Decals?[slot] ?? -1, decal =>
        {
            _session!.SetDecal(slot, decal);
            _bench.Repaint();
            ShowDecals();
            ShowAll(_all.ButtonPressed);
        });
    }

    // Every plane of the job from above, in place of the open one.
    private void ShowAll(bool on)
    {
        if (on)
        {
            _bench.Settle();
            _bench.Overview.Show(_session!.Snapshot(), Enumerable.Range(0, _plane.ItemCount).Select(i => (_plane.GetItemMetadata(i).AsString(), _plane.GetItemText(i))).ToList());
        }

        _bench.ShowAll(on);
    }

    private void ShowZeppelin() => _dialogs.Show(Lines.Text("paint.zeppelin"), new PaintHullForm(
        _session!.Job, _bench.Plane.Stage?.Textures, _hull.Faction, _hull.Class, (faction, cls) => _hull = (faction, cls), _scale));

    private List<string> Uncovered() => ModPlanes.Current.Nodes.Where(n => _session?.Job.Planes.ContainsKey(n) == false).ToList();

    private void OpenPlane(string node)
    {
        _bench.Settle();
        _all.ButtonPressed = false;
        Try(() => _session!.Open(node), "paint.not_opened");
        ShowSession();
    }

    private void Rescale(string skin, int scale)
    {
        _bench.Settle();
        bool done = Try(() => _session!.Rescale(skin, scale), "paint.not_opened");
        ShowSession();
        if (done && _session!.Document is { } document)
        {
            // The redrawn items are the rescale's own result: an undo must not bring back the enlarged pieces.
            _bench.ItemHand.Redraw(skin);
            document.Forget();
            if (document.FinishedTexels > ReceivedPaint.MaxTexels)
            {
                _messages.Tell(Lines.Format("paint.not_shared", ReceivedPaint.MaxTexels >> 20));
            }
        }
    }

    private void AddPlane()
    {
        _bench.Settle();
        var free = Uncovered();
        if (free.Count > 0)
        {
            _dialogs.Start(Lines.Text("paint.add_plane"), null, free, _visit?.Plane, _visit?.Pattern ?? CustomPlaneDef.StockPattern, start =>
            {
                if (Try(() => _session!.AddPlanes(start.Planes, FolderOf(start.Pattern), start.Blank), "paint.not_opened"))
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
        var form = new PaintExportForm(job, ModPlanes.Current.Nodes.Where(job.Planes.ContainsKey).ToList(), open, worn, PlaneName,
            p => HangarPaint.PatternLabel(_strings, p), n => HangarPaint.WearablePatterns(ModPlanes.Current.AirframeOf(n) ?? 0), Theme);
        _dialogs.Export(form, () =>
        {
            var planes = form.Planes.Select(n => _bench.Plane.Skins(n) is var skins ? new PaintExportPlane(n, PlaneName(n), skins.Select(s => s.Skin).ToList(), skins) : null!).ToList();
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
            long bytes = new DirectoryInfo(made).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
            _messages.Tell(Lines.Format("paint.exported", made, bytes / 1048576.0));
        }
    }

    private void New() => _dialogs.Start(
        Lines.Text("paint.create"), string.Empty, ModPlanes.Current.Nodes, _visit?.Plane ?? StockAirframes.Node(HangarFeature.DefaultAirframe),
        _visit?.Pattern ?? CustomPlaneDef.StockPattern, start =>
        {
            // The hangar's own picks where the job starts from what the plane wears, else the pattern's defaults.
            var look = _visit;
            if (look == null || !start.Planes.Contains(look.Plane) || look.Pattern != start.Pattern)
            {
                var plain = new CustomPlaneDef { Airframe = ModPlanes.Current.AirframeOf(start.Planes[0]) ?? 0 };
                plain.LoadPatternDefaults(start.Pattern);
                look = PaintVisit.Of(plain, _ => { });
            }

            var job = new PaintJob { Name = start.Name, Scale = start.Scale, Colors = look.Colours, Decals = look.Decals };
            foreach (string plane in start.Planes)
            {
                job.Planes[plane] = new PaintJobPlane { Base = FolderOf(start.Pattern), Blank = start.Blank };
            }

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

    // The player's own jobs take a faction anywhere. A source checkout can put the job into the game's data instead.
    private void Assign(string id)
    {
        var factions = Factions.Shipped.All;
        if (_shipped != null && !Try(() => factions = Factions.Load(_shipped.FactionsFile).All, "paint.not_assigned"))
        {
            return;
        }

        var jobs = PaintJobs.Current;
        var places = new List<PaintAssignTo>
        {
            new(
                Lines.Text("paint.my_mods"),
                at => jobs.Jobs[id].Factions.ContainsKey(factions[at].Id),
                at => jobs.Repaints.GetValueOrDefault(factions[at].Id) is { } other && other != id ? Lines.Format("paint.replaces_job", jobs.Jobs[other].Name) : null,
                at => Change(() => After(() => _store.Repaint(id, factions[at].Id))),
                at => Change(() => After(() => _store.Unpaint(id, factions[at].Id)))),
        };
        if (_shipped != null)
        {
            string ships = _shipped.IdFor(id);
            string? note = _shipped.Ships(id) == null ? null : Lines.Text("paint.replaces");
            places.Add(new(
                Lines.Text("paint.game_data"),
                at => string.Equals(factions[at].Paint?.Pattern, ships, StringComparison.OrdinalIgnoreCase),
                _ => note,
                at => Ship(id, factions[at]),
                null));
        }

        _dialogs.Faction(Lines.Text("paint.assign"), factions.Select(f => f.Name).ToList(), places);

        string After(Action change)
        {
            change();
            return id;
        }
    }

    private void Ship(string id, Faction faction)
    {
        PaintJob? job = null;
        if (Try(() => job = _store.Load(id), "paint.not_assigned"))
        {
            var (jobs, shipped) = (PaintJobs.Current, _shipped!);
            Hold(true);
            _assigning = (Task.Run(() => shipped.Assign(id, job!, faction.Id, jobs.Pattern)), faction.Name);
        }
    }

    // Once the files are written, the running game takes them, and the faction page's pictures are drawn one plane a frame.
    private void StepAssign()
    {
        if (_assigning is { Work.IsCompleted: true } done)
        {
            _assigning = null;
            string id = string.Empty;
            if (Try(() => id = done.Work.GetAwaiter().GetResult(), "paint.not_assigned"))
            {
                PaintJobs.Shipped = PaintJobs.Shipped.Reopen();
                Factions.Shipped = Factions.Load(_shipped!.FactionsFile);
                _messages.Tell(Lines.Format("paint.assigned", done.Faction));
                TryDraw(() => AddChild(_pictures = new PaintPagePictures(_data, _dataRoot, id, Path.Combine(_shipped.Pictures, id))));
            }

            Hold(_pictures != null);
        }
        else if (_pictures is { } pictures)
        {
            bool more = false;
            TryDraw(() => more = !pictures.Step());
            if (!more)
            {
                _pictures = null;
                pictures.QueueFree();
                Hold(false);
            }
        }
    }

    private void Hold(bool held)
    {
        _close.Disabled = held;
        _jobs.Hold(held);
    }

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
        if (_session is { } open)
        {
            if (_bench.Outside.Collect(open, all: true))
            {
                ShowSession();
            }

            if (_bench.Outside.Left is { } left)
            {
                _dialogs.Ask(
                    Lines.Format("paint.outside_left", left.Left),
                    Lines.Text("paint.open"), () => _bench.Outside.Show(left),
                    Lines.Text("paint.discard"), () =>
                    {
                        _bench.Outside.Forget();
                        LetGo(then);
                    });
                return;
            }
        }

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
