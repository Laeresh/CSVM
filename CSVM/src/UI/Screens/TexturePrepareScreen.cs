using System;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Screens;

/// <summary>
/// The prepare step's screen: <see cref="TextureWarmup"/> fills the texture cache off the game's thread while a bar
/// counts the chapters. Skip, Esc or B stops it; the pictures left encode during flights instead. Either way the
/// stamp is written, so startup does not offer it again for the same packs. Drawn in <see cref="SourceScreen"/>'s look.
/// </summary>
public sealed partial class TexturePrepareScreen : CanvasLayer
{
    private readonly CancellationTokenSource _cancel = new();
    private GameData _data = null!;
    private Action _done = null!;
    private Task<(int Filled, int Skipped, TimeSpan Took)>? _run;
    private ProgressBar _bar = null!;
    private Label _line = null!;
    private Button _skip = null!;
    private bool _finished;

    // The chapter, its place and the count, as the worker last reported them.
    private volatile string _chapter = string.Empty;
    private volatile int _at;
    private volatile int _count = 1;

    /// <summary>A screen that prepares <paramref name="data"/>'s textures, then calls <paramref name="done"/> once.</summary>
    public static TexturePrepareScreen Build(GameData data, Action done) =>
        new() { _data = data, _done = done, Layer = 100 };

    public override void _Ready()
    {
        var backdrop = new ColorRect { Color = new Color(0.04f, 0.05f, 0.07f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);
        var margin = new MarginContainer { Theme = SourceScreen.ScreenTheme() };
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
        {
            margin.AddThemeConstantOverride(side, SourceScreen.EdgeMarginPx);
        }

        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 18);
        box.AddChild(SourceScreen.Line(Lines.Text("source.prepare_title"), SourceScreen.TitleFontSize, SourceScreen.TitleColour));
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, CustomMinimumSize = new Vector2(0, 28), ShowPercentage = false };
        box.AddChild(_bar);
        _line = SourceScreen.Line(string.Empty, SourceScreen.BodyFontSize - 2, SourceScreen.DimColour);
        box.AddChild(_line);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _skip = SourceScreen.MakeButton(Lines.Text("source.prepare_skip"), Skip);
        row.AddChild(_skip);
        box.AddChild(row);
        margin.AddChild(box);
        AddChild(margin);
        _skip.GrabFocus();

        var cancel = _cancel.Token;
        _run = Task.Run(() => TextureWarmup.Run(_data, (chapter, at, count) =>
        {
            _chapter = chapter;
            _count = count;
            _at = at;
        }, cancel));
    }

    public override void _Process(double delta)
    {
        if (_finished || _run == null)
        {
            return;
        }

        _bar.MaxValue = _count;
        _bar.Value = _at;
        _line.Text = _cancel.IsCancellationRequested ? Lines.Text("source.prepare_stopping")
            : _chapter.Length > 0 ? Lines.Format("source.prepare_chapter", _chapter, _at + 1, _count) : string.Empty;
        if (!_run.IsCompleted)
        {
            return;
        }

        _finished = true;
        if (_run.IsFaulted)
        {
            Log.Error("world", $"texture prepare failed: {_run.Exception?.GetBaseException().Message}");
        }
        else
        {
            var (filled, skipped, took) = _run.Result;
            Log.Info("world", $"texture prepare: {filled} encoded, {skipped} cached or left, {took.TotalSeconds:0.0} s{(_cancel.IsCancellationRequested ? ", skipped" : string.Empty)}");
            TextureWarmup.MarkDone();
        }

        _done();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            Skip();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _ExitTree() => _cancel.Cancel();

    private void Skip()
    {
        _cancel.Cancel();
        _skip.Disabled = true;
    }
}
