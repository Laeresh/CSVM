using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Display;
using CSVM.Flight.Airframe;
using CSVM.Mech3.Generated;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Labs;

/// <summary>
/// The forest distance lab (Ctrl+F9), over a generated world's forest in flight or <c>--freecam</c>. A panel on the
/// right holds a slider per draw band of the 3D Scenery word drawn now. Beside them stand the frame and GPU time and
/// each tier's trees and triangles. An edit redraws the forest within a moment through the 3D Scenery option's
/// rebuild, with no session restart. Save writes the edited numbers into the biome's profile file and is refused in an
/// exported build. Open, the panel takes the mouse from the flight (<see cref="MouseCapture.Panel"/>).
/// </summary>
public sealed partial class ForestLab : Node
{
    /// <summary>The scripted twin's tokens, run in order: <c>open</c>, <c>close</c>, <c>save</c>, <c>wait</c> and
    /// a profile key and value. The token <c>mouse</c> puts the flown seat's capture on a stand-in mode the log reads back.</summary>
    public const string EnvVar = "CSVM_DEBUG_FOREST_LAB";

    // The edit waits this long after the last slider move, so a drag rebuilds the forest once rather than every step.
    private const double Settle = 0.3;

    private static readonly Color Amber = new(1f, 0.93f, 0.35f);

    private readonly GeneratedForest _forest;
    private readonly string? _savePath;
    private readonly Func<SeatMouse?> _seat;
    private readonly List<(string Key, HSlider Slider, Label Value)> _rows = new();
    private readonly Queue<string> _script;

    private BiomeProfile _edit;
    private CanvasLayer? _layer;
    private VBoxContainer? _list;
    private Label? _cost;
    private Label? _status;
    private string _builtFor = string.Empty;
    private bool _open, _syncing;
    private double _pendingFor = -1, _costTimer;
    private int _scriptWait;

    /// <summary>A lab over <paramref name="forest"/>. A null <paramref name="savePath"/> refuses Save; <paramref name="seat"/>
    /// is the flown seat's mouse, for the scripted read-back.</summary>
    public ForestLab(GeneratedForest forest, string? savePath, Func<SeatMouse?> seat, string? script)
    {
        _forest = forest;
        _edit = forest.Profile;
        _savePath = savePath;
        _seat = seat;
        _script = new Queue<string>((script ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        Name = "forest_lab";
    }

    /// <summary>The profile keys the sliders edit for <paramref name="word"/>: its entry of each per-word list. The
    /// stand-ins' saturation, the thinning share and the thinned stand-ins' widening serve every word.</summary>
    public static IReadOnlyList<string> KeysFor(string word)
    {
        int k = Math.Max(0, VegetationModelsSetting.Words.ToList().IndexOf(word));
        return new[]
        {
            $"forest.hero_metres.{k}", $"forest.hero_fade.{k}", $"forest.hero_dither.{k}", $"forest.mid_metres.{k}", $"forest.mid_fade.{k}",
            $"forest.mid_dither.{k}", "forest.card_saturation", $"forest.stand_metres.{k}",
            $"forest.thin_metres.{k}", "forest.thin_keep", "forest.thin_widen", $"forest.surface_metres.{k}", $"forest.surface_far_metres.{k}", $"forest.sheet_metres.{k}",
        };
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F9, CtrlPressed: true })
        {
            Toggle();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _ExitTree() => MouseCapture.Panel(this, false);

    public override void _Process(double delta)
    {
        RunScript();
        if (_pendingFor >= 0 && (_pendingFor += delta) >= Settle)
        {
            _pendingFor = -1;
            Log.Info("ui", $"forest lab: retuned {_forest.Word}: {Diff(_forest.Profile)}");
            _forest.Retune(_edit.Forest);
        }
        if (_open && (_costTimer += delta) >= 0.5)
        {
            _costTimer = 0;
            UpdateCost();
        }
    }

    /// <summary>Shows or hides the panel, building it on the first open.</summary>
    public void Toggle()
    {
        _layer ??= BuildUi();
        _open = !_open;
        _layer.Visible = _open;
        MouseCapture.Panel(this, _open);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), _open);
        if (_open)
            SyncRows();
        Log.Info("ui", $"forest lab {(_open ? "open" : "closed")} {_forest.Word}");
    }

    /// <summary>Sets one number by its profile key; the forest draws it once the edit settles.</summary>
    public void Set(string key, double value)
    {
        _edit = _edit.With(key, value);
        _pendingFor = 0;
        SyncRows();
    }

    /// <summary>Puts every number back to the profile the forest was built from, the value each row shows in brackets.</summary>
    public void Reset()
    {
        _edit = _forest.Profile;
        _pendingFor = 0;
        SyncRows();
        Note("reset");
    }

    /// <summary>Writes the edited numbers into the profile file, its other bytes kept. Null where Save is refused or failed.</summary>
    public string? Save()
    {
        if (_savePath == null)
        {
            Note("save refused: exported build");
            Log.Warn("ui", $"forest lab: save of {_edit.Biome} refused in an exported build");
            return null;
        }
        try
        {
            string text = File.ReadAllText(_savePath);
            string changes = Diff(BiomeProfile.Parse(text));
            File.WriteAllText(_savePath, BiomeProfile.Write(text, _edit), new UTF8Encoding(false));
            BiomeProfile.Replace(_edit);
            Note("saved");
            Log.Info("ui", $"forest lab: saved {_edit.Biome} ({changes}) to {_savePath}");
            return _savePath;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Note($"save failed: {e.Message}");
            Log.Error("ui", $"forest lab: could not write {_savePath}", e);
            return null;
        }
    }

    private static string Format(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static Label Small(string text)
    {
        var label = new Label { Text = text, Modulate = new Color(1, 1, 1, 0.85f) };
        label.AddThemeFontSizeOverride("font_size", 12);
        return label;
    }

    // The slider numbers of the word drawn now that the edit moved from another profile's. BiomeProfile.Changes skips lists.
    private string Diff(BiomeProfile from) => string.Join(", ", KeysFor(_forest.Word).Where(k => _edit.Number(k) != from.Number(k))
        .Select(k => $"{k} {Format(from.Number(k))} -> {Format(_edit.Number(k))}"));

    // One token a frame; a band edit waits for its rebuild and the cells round the eye before the next token reads them.
    private void RunScript()
    {
        if (_script.Count == 0 || --_scriptWait > 0)
            return;
        string token = _script.Dequeue();
        var tally = _forest.Tally(GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero);
        Log.Info("ui", $"forest lab script: {token}; bands {_forest.Bands}; drawn {string.Join(" ", tally.Drawn)} tris {string.Join(" ", tally.Tris)}");
        if (token is "open" or "close")
        {
            if ((token == "open") != _open)
                Toggle();
        }
        else if (token == "save")
            Save();
        else if (token == "reset")
            Reset();
        else if (token == "mouse" && _seat() is { } seat)
        {
            // A scripted launch may not take the real mouse, so the seat writes a stand-in mode the log reads back.
            seat.Allowed = true;
            seat.ModeForTest = Input.MouseModeEnum.Visible;
        }
        else if (token == "wait")
            _scriptWait = 120;
        else if (token.Split(':') is [var key, var value])
        {
            Set(key, double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture));
            _scriptWait = 90;
        }
        if (_seat() is { ModeForTest: { } mode })
            Log.Info("ui", $"forest lab script: mouse mode {mode}, panel open {MouseCapture.PanelOpen}");
        _scriptWait = Math.Max(_scriptWait, 3);
    }

    private CanvasLayer BuildUi()
    {
        var layer = new CanvasLayer { Layer = HudLayers.Lab, Visible = false };
        var panel = new PanelContainer { SelfModulate = new Color(1, 1, 1, 0.88f) };
        panel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        panel.OffsetLeft = -392;
        panel.OffsetRight = -8;
        panel.OffsetTop = 40;
        var margin = new MarginContainer();
        foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            margin.AddThemeConstantOverride(side, 8);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        box.AddChild(new Label { Text = $"FOREST LAB  {_edit.Biome}", Modulate = Amber });
        _cost = Small(string.Empty);
        box.AddChild(_cost);
        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 2);
        box.AddChild(_list);
        var save = new Button { Text = $"Save {_edit.Biome}", FocusMode = Control.FocusModeEnum.None, Disabled = _savePath == null };
        save.Pressed += () => Save();
        box.AddChild(save);
        var reset = new Button { Text = "Reset", FocusMode = Control.FocusModeEnum.None };
        reset.Pressed += Reset;
        box.AddChild(reset);
        _status = Small(_savePath == null ? "Save refused: exported build" : string.Empty);
        box.AddChild(_status);
        margin.AddChild(box);
        panel.AddChild(margin);
        layer.AddChild(panel);
        AddChild(layer);
        return layer;
    }

    // The rows for the word drawn now, rebuilt when the 3D Scenery option moved to another word.
    private void BuildRows()
    {
        _builtFor = _forest.Word;
        foreach (var child in _list!.GetChildren())
            child.QueueFree();
        _rows.Clear();
        _list.AddChild(new Label { Text = _builtFor.ToUpperInvariant(), Modulate = Amber });
        foreach (string key in KeysFor(_builtFor))
        {
            bool saturation = key.EndsWith("saturation", StringComparison.Ordinal), widen = key.EndsWith("widen", StringComparison.Ordinal);
            bool share = saturation || !key.Contains("metres", StringComparison.Ordinal);
            var head = new HBoxContainer();
            var name = Small(key["forest.".Length..]);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            head.AddChild(name);
            var value = Small(string.Empty);
            head.AddChild(value);
            _list.AddChild(head);
            // No keyboard focus, so the flight keys keep flying after a click.
            var slider = new HSlider
            {
                MinValue = saturation || widen ? 0 : share ? 0.05 : 0,
                MaxValue = saturation ? 2 : share ? 1 : Math.Max(500, Math.Ceiling(2 * _edit.Number(key) / 100) * 100),
                Step = share ? 0.01 : 5,
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            slider.ValueChanged += v =>
            {
                if (!_syncing)
                    Set(key, v);
            };
            _list.AddChild(slider);
            _rows.Add((key, slider, value));
        }
    }

    private void SyncRows()
    {
        if (_list == null)
            return;
        if (_builtFor != _forest.Word)
            BuildRows();
        _syncing = true;
        foreach (var (key, slider, value) in _rows)
        {
            double v = _edit.Number(key), file = _forest.Profile.Number(key);
            slider.Value = v;
            value.Text = v == file ? Format(v) : $"{Format(v)}  ({Format(file)})";
        }
        _syncing = false;
    }

    private void UpdateCost()
    {
        if (_builtFor != _forest.Word)
            SyncRows();
        var eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        var (drawn, tris) = _forest.Tally(eye);
        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
        string[] tiers = { "hero", "mid", "far", "sparse" };
        _cost!.Text = string.Create(CultureInfo.InvariantCulture, $"frame {1000.0 / Math.Max(Engine.GetFramesPerSecond(), 1):0.0} ms  gpu {gpu:0.0} ms\n")
            + string.Join("\n", tiers.Select((t, i) => string.Create(CultureInfo.InvariantCulture, $"{t,-7}{drawn[i],8} trees{tris[i] / 1000.0,9:0}k tris")))
            + string.Create(CultureInfo.InvariantCulture, $"\nsurface{tris.Skip(4).Sum() / 1000.0,23:0}k tris");
    }

    private void Note(string text)
    {
        if (_status != null)
            _status.Text = text;
    }
}
