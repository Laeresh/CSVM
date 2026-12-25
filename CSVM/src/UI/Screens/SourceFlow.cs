using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Extraction;
using CSVM.Utils;

namespace CSVM.UI.Screens;

/// <summary>Which of its views the game-file screen shows.</summary>
public enum SourceView
{
    /// <summary>No usable game files: the folder or image field, Use these files and Quit.</summary>
    Asking,

    /// <summary>A pick works: play from it in place, or copy it into the data root first.</summary>
    Found,

    /// <summary>The copy's target folder exists: replace it, or go back.</summary>
    Replace,

    /// <summary>The copy into the data root is running: count, bar and the file being copied.</summary>
    Copying,

    /// <summary>The copy failed; its reason, with retry and a way on without it.</summary>
    CopyFailed,

    /// <summary>The photosensitivity warning, with the Reduce Flashing choice on it.</summary>
    FlashWarning,

    /// <summary>The data root holds an old <c>extracted</c> folder: keep it or delete it.</summary>
    Upgrade,

    /// <summary>The delete asks once more before it starts.</summary>
    ConfirmDelete,

    /// <summary>The old <c>extracted</c> folder is being deleted.</summary>
    Deleting,

    /// <summary>Nothing more to ask; the launcher takes over.</summary>
    Done,
}

/// <summary>One button of a view, in the order the screen lays them out; the first is focused.</summary>
public sealed record SourceChoice(string Label, Action Press);

/// <summary>
/// The game-file screen's state, engine-free so a unit drives it from pick to copy to the
/// photosensitivity warning and the upgrade question. The copy and the delete run on a worker; their
/// progress and outcome cross to the main thread only through <see cref="Tick"/>. Every answer the
/// screen remembers goes to the options store it was given, and to none when it was given none (a
/// scripted run). Rules: <c>docs/architecture/UI.md</c>.
/// </summary>
public sealed class SourceFlow
{
    /// <summary>The folder under a data root that the retired extraction wrote.</summary>
    public const string ExtractedFolder = "extracted";

    private readonly OptionsStore? _store;
    private readonly bool _ask;
    private readonly bool _warn;
    private readonly Action<Action> _start;
    private readonly object _gate = new();

    // Written by the worker under _gate, read by Tick.
    private GameFileCopyProgress? _progress;
    private Outcome? _outcome;

    private CancellationTokenSource? _cancel;
    private bool _upgradeAnswered;

    /// <summary>Builds the flow over <paramref name="dataRoot"/>. With <paramref name="located"/>
    /// it starts at the first question owed; without, at the field, which starts as
    /// <paramref name="preFill"/>. <paramref name="ask"/> false asks neither question (a scripted or
    /// deterministic run). Answers and a working pick are saved to <paramref name="store"/>, when
    /// there is one. The workers run through <paramref name="start"/>, a background thread by default.
    /// <paramref name="warn"/> owes the photosensitivity warning, once.</summary>
    public SourceFlow(string dataRoot, IGameFileSource? located, string preFill, OptionsStore? store, bool ask, Action<Action>? start = null, bool warn = false)
    {
        DataRoot = dataRoot;
        InstallPath = preFill;
        Source = located;
        _store = store;
        _ask = ask;
        // A picked copy's language binds only after the hand-back, so the launcher's next flow warns in it.
        _warn = warn && located != null;
        _start = start ?? StartThread;
        if (located != null)
        {
            Advance();
        }
    }

    /// <summary>Gets the data root the copy writes under and the old extraction sits in.</summary>
    public string DataRoot { get; }

    /// <summary>Gets why the located game files were refused, which the asking view names; null
    /// when none were found at all.</summary>
    public string? Refused { get; init; }

    /// <summary>Gets or sets the folder or image the field holds, which Use reads.</summary>
    public string InstallPath { get; set; }

    /// <summary>Gets the view to show.</summary>
    public SourceView View { get; private set; } = SourceView.Asking;

    /// <summary>Gets the game files the session reads: the located ones, a working pick, or its copy.</summary>
    public IGameFileSource? Source { get; private set; }

    /// <summary>Gets whether <see cref="Source"/> came from this screen, so the launcher rebinds.</summary>
    public bool Picked { get; private set; }

    /// <summary>Gets whether this flow showed the warning, whose choice the launcher then resolves.</summary>
    public bool Warned { get; private set; }

    /// <summary>Gets the line under the field or the buttons, null when there is nothing to say.
    /// It names why a pick is refused, why a delete failed, or a cancelled copy.</summary>
    public string? Notice { get; private set; }

    /// <summary>Gets the failed copy's reason, empty otherwise.</summary>
    public string Failure { get; private set; } = string.Empty;

    /// <summary>Gets the copy's fraction, 0 to 1.</summary>
    public double Fraction { get; private set; }

    /// <summary>Gets the running worker's progress line.</summary>
    public string ProgressLine { get; private set; } = string.Empty;

    /// <summary>Gets the files a finished copy found missing in the source, which the launcher logs.</summary>
    public IReadOnlyList<string> Missing { get; private set; } = Array.Empty<string>();

    /// <summary>Gets whether a cancel was asked for and the copy has not stopped yet.</summary>
    public bool Cancelling => View == SourceView.Copying && _cancel is { IsCancellationRequested: true };

    /// <summary>Gets the old extraction's folder under <see cref="DataRoot"/>.</summary>
    public string Extracted => Path.Combine(DataRoot, ExtractedFolder);

    /// <summary>Gets the folder the copy lands in.</summary>
    public string CopyTarget => GameFileCopy.Target(DataRoot);

    /// <summary>Gets the title of the view shown.</summary>
    public string Title => View switch
    {
        SourceView.Asking when Refused != null => Lines.Text("source.unreadable_title"),
        SourceView.Asking => Lines.Text("source.asking_title"),
        SourceView.Found => Lines.Text("source.found_title"),
        SourceView.Replace => Lines.Text("source.replace_title"),
        SourceView.Copying => Lines.Text("source.copying_title"),
        SourceView.CopyFailed => Lines.Text("source.failed_title"),
        SourceView.FlashWarning => Lines.Text("source.flash_title"),
        SourceView.Upgrade => Lines.Text("source.upgrade_title"),
        SourceView.ConfirmDelete => Lines.Text("source.delete_title"),
        SourceView.Deleting => Lines.Text("source.deleting_title"),
        _ => string.Empty,
    };

    /// <summary>Gets the body of the view shown.</summary>
    public string Body => View switch
    {
        SourceView.Asking when Refused != null =>
            Lines.Format("source.unreadable_body", Refused),
        SourceView.Asking =>
            Lines.Text("source.asking_body"),
        SourceView.Found when CopyOffered =>
            Lines.Format("source.found_copy_body", Source!.Location, CopyTarget),
        SourceView.Found => Lines.Format("source.found_body", Source!.Location),
        SourceView.Replace =>
            Lines.Format("source.replace_body", CopyTarget),
        SourceView.Copying => Lines.Format("source.copying_body", Source!.Location, CopyTarget),
        SourceView.CopyFailed => Lines.Format("source.failed_body", Failure),
        SourceView.FlashWarning => Lines.Format("source.flash_body", Lines.Text("options.reduce_flashing")),
        SourceView.Upgrade =>
            Lines.Format("source.upgrade_body", Extracted),
        SourceView.ConfirmDelete =>
            Lines.Format("source.delete_body", Extracted),
        SourceView.Deleting => Lines.Format("source.deleting_body", Extracted),
        _ => string.Empty,
    };

    /// <summary>Gets the view's buttons, the default first.</summary>
    public IReadOnlyList<SourceChoice> Choices => View switch
    {
        SourceView.Asking => new[] { new SourceChoice(Lines.Text("source.use"), () => Use()) },
        SourceView.Found when CopyOffered => new[] { new SourceChoice(Lines.Text("source.play"), Advance), new SourceChoice(Lines.Text("source.copy"), Copy), new SourceChoice(Lines.Text("source.other"), Reset) },
        SourceView.Found => new[] { new SourceChoice(Lines.Text("source.play"), Advance), new SourceChoice(Lines.Text("source.other"), Reset) },
        SourceView.Replace => new[] { new SourceChoice(Lines.Text("source.back"), Back), new SourceChoice(Lines.Text("source.replace"), () => StartCopy(replace: true)) },
        SourceView.Copying => new[] { new SourceChoice(Lines.Text("source.cancel"), Cancel) },
        SourceView.CopyFailed => new[] { new SourceChoice(Lines.Text("source.retry"), Copy), new SourceChoice(Lines.Text("source.play_uncopied"), Advance) },
        SourceView.FlashWarning => new[] { new SourceChoice(Lines.Text("source.continue"), Advance), new SourceChoice(Lines.Format("source.flash_choice", Lines.Text("options.reduce_flashing"), ReduceFlashingSetting.Lookup.Label(ReduceFlashing)), ToggleReduceFlashing) },
        SourceView.Upgrade => new[] { new SourceChoice(Lines.Text("source.keep"), KeepExtracted), new SourceChoice(Lines.Text("source.delete_ask"), () => Show(SourceView.ConfirmDelete)) },
        SourceView.ConfirmDelete => new[] { new SourceChoice(Lines.Text("source.back"), () => Show(SourceView.Upgrade)), new SourceChoice(Lines.Text("source.delete"), StartDelete) },
        _ => Array.Empty<SourceChoice>(),
    };

    /// <summary>Gets the Reduce Flashing word the warning shows, which its button turns over and saves.</summary>
    public string ReduceFlashing { get; private set; } = ReduceFlashingSetting.Word;

    /// <summary>Gets whether that button was pressed, so <see cref="ReduceFlashing"/> is the player's own word.</summary>
    public bool FlashingPicked { get; private set; }

    // A copy onto the folder it reads from would replace its own source; a dev tree's install is it.
    private bool CopyOffered => Source != null
        && !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Source.Location)), CopyTarget, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="dataRoot"/> holds an old <c>extracted</c> folder with
    /// anything in it, which the upgrade question offers to delete.</summary>
    public static bool HasExtracted(string dataRoot)
    {
        string dir = Path.Combine(dataRoot, ExtractedFolder);
        return Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any();
    }

    /// <summary>The game files <paramref name="picked"/> names, or null with the reason in
    /// <paramref name="refusal"/>. A folder or drive answers <see cref="InstallLocator.Check"/>'s
    /// message, an image its reader's.</summary>
    public static IGameFileSource? Validate(string picked, out string? refusal)
    {
        string path = picked.Trim().Trim('"').Trim();
        refusal = null;
        if (path.Length > 0 && File.Exists(path))
        {
            if (GameFileSource.Open(path) is { } image)
            {
                return image;
            }

            refusal = ImageRefusal(path);
            return null;
        }

        var check = InstallLocator.Check(path);
        if (!check.IsInstall)
        {
            refusal = check.Message;
            return null;
        }

        if (GameFileSource.Open(check.Folder) is { } source)
        {
            return source;
        }

        refusal = Lines.Format("source.disc_incomplete", check.Folder, Path.DirectorySeparatorChar);
        return null;
    }

    /// <summary>Deletes <paramref name="folder"/> and everything in it without following a link:
    /// a junction or symbolic link, the folder itself included, is unlinked and its target left
    /// alone. A read-only file is deleted as well.</summary>
    public static void DeleteWithoutFollowingLinks(string folder)
    {
        var dir = new DirectoryInfo(folder);
        if (IsLink(dir))
        {
            dir.Delete();
            return;
        }

        foreach (var entry in dir.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo sub)
            {
                DeleteWithoutFollowingLinks(sub.FullName);
            }
            else
            {
                entry.Attributes = FileAttributes.Normal;
                entry.Delete();
            }
        }

        dir.Delete();
    }

    /// <summary>A path chosen in the picker. It goes into the field whatever it is; when it is not
    /// game files, <see cref="Notice"/> carries the reason. Returns whether it is.</summary>
    public bool Pick(string path)
    {
        if (View != SourceView.Asking)
        {
            return false;
        }

        InstallPath = path;
        return Accept() != null;
    }

    /// <summary>The Use press: takes <see cref="InstallPath"/> when it is game files, remembers it
    /// and moves to <see cref="SourceView.Found"/>, else shows why not. Returns whether it worked.</summary>
    public bool Use()
    {
        if (View != SourceView.Asking)
        {
            return false;
        }

        if (Accept() is not { } source)
        {
            return false;
        }

        Source = source;
        Picked = true;
        Save(options => options.InstallPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(InstallPath.Trim().Trim('"').Trim())));
        View = SourceView.Found;
        return true;
    }

    /// <summary>Asks a running copy to stop. <see cref="Tick"/> then returns to <see cref="SourceView.Found"/>.</summary>
    public void Cancel()
    {
        if (View == SourceView.Copying)
        {
            _cancel?.Cancel();
        }
    }

    /// <summary>Main thread, once a frame: takes the worker's latest progress and, when it has
    /// ended, its outcome.</summary>
    public void Tick()
    {
        GameFileCopyProgress? progress;
        Outcome? outcome;
        lock (_gate)
        {
            progress = _progress;
            outcome = _outcome;
            _outcome = null;
        }

        if (View == SourceView.Copying && progress != null)
        {
            Fraction = progress.Total == 0 ? 0 : Math.Clamp((double)progress.Done / progress.Total, 0, 1);
            ProgressLine = Lines.Format("source.progress", progress.Done, progress.Total, progress.Bytes / (1024 * 1024), progress.File);
        }

        if (outcome == null)
        {
            return;
        }

        _cancel?.Dispose();
        _cancel = null;
        if (View == SourceView.Copying)
        {
            FinishCopy(outcome);
        }
        else if (View == SourceView.Deleting)
        {
            FinishDelete(outcome);
        }
    }

    // Not the thread pool: a copy blocks a thread for seconds to minutes, the delete as long.
    private static void StartThread(Action work) =>
        new Thread(() => work()) { IsBackground = true, Name = "game-files" }.Start();

    private static bool IsLink(FileSystemInfo entry) =>
        entry.LinkTarget != null || (entry.Attributes & FileAttributes.ReparsePoint) != 0;

    // Why a file that is not game files was refused: its reader's reason, or that it reads but is
    // not this game's disc.
    private static string ImageRefusal(string path)
    {
        try
        {
            if (path.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
            {
                IsoImage.Read(path);
            }
            else if (RawCdImage.Descriptor(path) != null)
            {
                RawCdImage.Read(path);
            }
            else
            {
                return Lines.Format("source.not_image", path);
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return Lines.Format("source.image_unreadable", path, e.Message);
        }

        return Lines.Format("source.other_disc", path, Path.DirectorySeparatorChar);
    }

    // The field's game files, or null with the reason shown and logged.
    private IGameFileSource? Accept()
    {
        var source = Validate(InstallPath, out string? refusal);
        Notice = refusal;
        if (refusal != null)
        {
            Log.Warn("core", $"game files refused: {refusal}");
        }

        return source;
    }

    private OptionsDef Saved() => _store?.Load() ?? new OptionsDef();

    private void Save(Action<OptionsDef> change)
    {
        if (_store == null)
        {
            return;
        }

        var options = _store.Load();
        change(options);

        // The first screen of a launch saves here: a throw would leave the player without a menu.
        try
        {
            _store.Save(options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("core", $"options: an answer of the start-up screen was not saved ({e.Message})");
        }
    }

    private void Show(SourceView view)
    {
        Notice = null;
        View = view;
    }

    private void Reset()
    {
        Source = null;
        Picked = false;
        Show(SourceView.Asking);
    }

    private void Back() => Show(SourceView.Found);

    // The next question owed, else done. Each is asked once: the saved answer, or this flow's own
    // when there is no store to save it in.
    private void Advance()
    {
        Notice = null;
        var saved = Saved();
        if (_warn && !Warned && saved.FlashWarningShown != true)
        {
            Warned = true;
            ReduceFlashing = ReduceFlashingSetting.Lookup.Standing(saved.Words, GraphicsMode.Enhanced);
            Save(options => options.FlashWarningShown = true);
            View = SourceView.FlashWarning;
        }
        else if (_ask && !_upgradeAnswered && saved.ExtractedPromptAnswered != true && HasExtracted(DataRoot))
        {
            View = SourceView.Upgrade;
        }
        else
        {
            View = SourceView.Done;
        }
    }

    // Saved as the Game Options row's apply saves it, at once.
    private void ToggleReduceFlashing()
    {
        ReduceFlashing = ReduceFlashing == ReduceFlashingSetting.On ? ReduceFlashingSetting.Off : ReduceFlashingSetting.On;
        FlashingPicked = true;
        Save(options => options.Words[ReduceFlashingSetting.Lookup] = ReduceFlashing);
    }

    private void KeepExtracted()
    {
        _upgradeAnswered = true;
        Save(options => options.ExtractedPromptAnswered = true);
        Advance();
    }

    private void Copy()
    {
        if (Directory.Exists(CopyTarget))
        {
            Show(SourceView.Replace);
            return;
        }

        StartCopy(replace: false);
    }

    private void StartCopy(bool replace)
    {
        var source = Source!;
        string dataRoot = DataRoot;
        Fraction = 0;
        ProgressLine = string.Empty;
        Failure = string.Empty;
        Begin(SourceView.Copying, cancel => GameFileCopy.Run(source, dataRoot, replace, Report, cancel));
    }

    private void StartDelete()
    {
        string extracted = Extracted;
        ProgressLine = string.Empty;
        Begin(SourceView.Deleting, _ =>
        {
            DeleteWithoutFollowingLinks(extracted);
            return null;
        });
    }

    private void Begin(SourceView view, Func<CancellationToken, object?> work)
    {
        lock (_gate)
        {
            _progress = null;
            _outcome = null;
        }

        var cancel = new CancellationTokenSource();
        _cancel = cancel;
        Show(view);
        _start(() => Work(work, cancel.Token));
    }

    private void FinishCopy(Outcome outcome)
    {
        if (outcome.Cancelled)
        {
            Show(SourceView.Found);
            Notice = Lines.Text("source.copy_cancelled");
            return;
        }

        if (outcome.Error is { } error)
        {
            Failure = error.Message;
            Show(SourceView.CopyFailed);
            return;
        }

        var result = (GameFileCopyResult)outcome.Result!;
        Missing = result.Missing;
        Fraction = 1;
        Source = GameFileSource.Open(result.Folder) ?? Source;
        Picked = true;
        Advance();
    }

    // A delete that stops part way leaves the question open, so the next start asks again.
    private void FinishDelete(Outcome outcome)
    {
        if (outcome.Error is { } error)
        {
            Show(SourceView.Upgrade);
            Notice = Lines.Format("source.delete_failed", error.Message);
            return;
        }

        _upgradeAnswered = true;
        Save(options => options.ExtractedPromptAnswered = true);
        Advance();
    }

    private void Work(Func<CancellationToken, object?> work, CancellationToken cancel)
    {
        Outcome outcome;
        try
        {
            outcome = new Outcome(work(cancel), false, null);
        }
        catch (OperationCanceledException)
        {
            outcome = new Outcome(null, true, null);
        }
        catch (Exception e)
        {
            outcome = new Outcome(null, false, e);
        }

        lock (_gate)
        {
            _outcome = outcome;
        }
    }

    private void Report(GameFileCopyProgress progress)
    {
        lock (_gate)
        {
            _progress = progress;
        }
    }

    private sealed record Outcome(object? Result, bool Cancelled, Exception? Error);
}
