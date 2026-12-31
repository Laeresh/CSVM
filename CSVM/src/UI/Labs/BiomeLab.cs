using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Display;
using CSVM.Flight.Camera;
using CSVM.Mech3.Generated;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Labs;

/// <summary>
/// The biome lab (Shift+F6), built in <c>--freecam</c> over a generated world alone. A panel down the right edge holds a
/// slider per number of the biome profile (<see cref="BiomeProfile.Numbers"/>), beside the value its file holds. Apply
/// puts the edited profile in place of the read one and restarts the session on it. So the ground, its stones, plants,
/// sea and map are laid again, and the camera and the open panel carry across. Save writes the profile the world was
/// laid with into the source tree's file and is refused in an exported build.
/// </summary>
public sealed partial class BiomeLab : Node
{
    // The one number the tile tool reads too: its cliffs follow an edit only once the tiles are regenerated.
    private const string TileToolKey = "rock_slope";

    private static readonly Color Amber = new(1f, 0.93f, 0.35f);
    private static readonly Color Dim = new(0.62f, 0.62f, 0.68f);

    // What an apply hands the session its restart builds: the camera pose and whether the panel showed. Taken once.
    private static Carried? _carried;

    private readonly BiomeProfile _file;
    private readonly Action _restart;
    private readonly string? _savePath;
    private readonly SpectatorCamera? _spectator;
    private readonly List<(string Key, HSlider Slider, Label Value)> _rows = new();

    private BiomeProfile _live;
    private BiomeProfile _edit;
    private CanvasLayer? _layer;
    private Label? _status;
    private bool _open;
    private bool _syncing;
    private string _note = "";

    /// <summary>A lab over <paramref name="live"/>, the profile the world was laid with; <paramref name="file"/> is what its
    /// file holds. <paramref name="restart"/> rebuilds the session; a null <paramref name="savePath"/> refuses Save.</summary>
    public BiomeLab(BiomeProfile live, BiomeProfile file, Action restart, string? savePath, SpectatorCamera? spectator)
    {
        _live = _edit = live;
        _file = file;
        _restart = restart;
        _savePath = savePath;
        _spectator = spectator;
        Name = "biome_lab";
    }

    /// <summary>The <c>--debug-biome</c> tokens, run in order on the first frame of a launch, never on an apply's restart.</summary>
    public string? Script { get; init; }

    /// <summary>Whether the panel is showing. Nothing is built until it first opens.</summary>
    public bool IsOpen => _open;

    /// <summary>The profile the panel holds, applied or not.</summary>
    public BiomeProfile Edited => _edit;

    public override void _Ready()
    {
        bool open = Script?.Split(',').Contains("open") == true;
        bool restarted = _carried != null;
        if (_carried is { } carried)
        {
            _carried = null;
            if (_spectator != null && carried.Pose is { } pose)
            {
                _spectator.Pose = pose;
            }

            open = carried.Open;
        }

        SetProcess(Script is { Length: > 0 } && !restarted);
        if (open)
        {
            Toggle();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F6, ShiftPressed: true })
        {
            Toggle();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        // Out of the build, which a restart from inside it would pull from under the Launcher.
        SetProcess(false);
        foreach (string token in Script?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>())
        {
            if (token == "apply")
            {
                Apply();
            }
            else if (token == "save")
            {
                Save();
            }
            else if (token.Split(':') is [var key, var value])
            {
                Set(key, double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture));
            }
        }
    }

    /// <summary>Shows or hides the panel, building it on the first open.</summary>
    public void Toggle()
    {
        if (_layer == null)
        {
            BuildUi();
        }

        _open = !_open;
        _layer!.Visible = _open;
        if (_open)
        {
            SyncRows();
        }

        Log.Info("ui", $"biome lab {(_open ? "open" : "closed")} {_live.Biome}");
    }

    /// <summary>Sets one number by its key in the edit, which the world draws only after <see cref="Apply"/>. A value the
    /// profile refuses, such as a count of towns with no kit named, leaves the edit as it was and says why.</summary>
    public void Set(string key, double value)
    {
        try
        {
            _edit = _edit.With(key, value);
            _note = "";
        }
        catch (JsonException e)
        {
            _note = e.Message;
        }

        SyncRows();
    }

    /// <summary>Puts the edit in place of the read profile and restarts the session on it. False, and nothing rebuilt,
    /// when the edit is the profile the world was laid with.</summary>
    public bool Apply()
    {
        var changes = BiomeProfile.Changes(_live, _edit);
        if (changes.Count == 0)
        {
            _note = "nothing to apply: the world is laid with these values";
            SyncRows();
            Log.Info("ui", $"biome lab: nothing to apply to {_live.Biome}");
            return false;
        }

        BiomeProfile.Replace(_edit);
        _live = _edit;
        _carried = new Carried(_spectator?.Pose, _open);
        Log.Info("ui", $"biome lab: applied {_live.Biome} ({string.Join(", ", changes)}), restarting the session on it");
        _restart();
        return true;
    }

    /// <summary>Writes the profile the world was laid with into the source tree's file, its other bytes kept. Returns the
    /// path written, or null where Save is refused, the file there is not a profile of this biome, or the write failed.</summary>
    public string? Save()
    {
        if (_savePath == null)
        {
            _note = "Save is refused: an exported build carries its profiles inside the pck";
            Log.Warn("ui", $"biome lab: save of {_live.Biome} refused, an exported build carries its profiles inside the pck");
            SyncRows();
            return null;
        }

        try
        {
            string text = File.ReadAllText(_savePath);
            var changes = BiomeProfile.Changes(BiomeProfile.Parse(text), _live);
            File.WriteAllText(_savePath, BiomeProfile.Write(text, _live), new UTF8Encoding(false));
            _note = $"saved {changes.Count} change(s) to {_savePath}";
            Log.Info("ui", $"biome lab: saved {_live.Biome} ({(changes.Count > 0 ? string.Join(", ", changes) : "no change")}) to {_savePath}");
            return _savePath;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            _note = $"save failed: {e.Message}";
            Log.Error("ui", $"biome lab: could not write {_savePath}", e);
            return null;
        }
        finally
        {
            SyncRows();
        }
    }

    private static Label Small(string text, Color? colour = null)
    {
        var label = new Label { Text = text, Modulate = colour ?? new Color(1, 1, 1, 0.75f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", 11);
        return label;
    }

    private static string Format(double value) => value.ToString("G6", CultureInfo.InvariantCulture);

    private void BuildUi()
    {
        _layer = new CanvasLayer { Layer = HudLayers.Lab, Visible = false };
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        // Down the right edge, clear of the freecam readout above; the node lab owns the left.
        var panel = new PanelContainer { SelfModulate = new Color(1, 1, 1, 0.88f) };
        panel.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        panel.OffsetLeft = -392;
        panel.OffsetRight = -8;
        panel.OffsetTop = 40;
        panel.OffsetBottom = -16;

        var margin = new MarginContainer();
        foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
        {
            margin.AddThemeConstantOverride(side, 8);
        }

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        box.AddChild(new Label { Text = $"BIOME LAB  {_live.Biome}", Modulate = Amber });

        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 2);
        string group = "";
        foreach (var (key, whole) in BiomeProfile.Numbers)
        {
            string head = key.Contains('.') ? key[..key.IndexOf('.')] : "profile";
            if (head != group)
            {
                group = head;
                rows.AddChild(new Label { Text = group.ToUpperInvariant(), Modulate = Amber });
            }

            AddRow(rows, key, whole);
        }

        scroll.AddChild(rows);
        box.AddChild(scroll);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 4);
        buttons.AddChild(Btn("Apply (restarts the session)", () => Apply()));
        var save = Btn($"Save {_live.Biome}", () => Save());
        save.Disabled = _savePath == null;
        buttons.AddChild(save);
        box.AddChild(buttons);
        if (_savePath == null)
        {
            box.AddChild(Small("Save is refused in an exported build: its profiles live inside the pck.", Dim));
        }

        _status = Small("");
        box.AddChild(_status);
        box.AddChild(Small("RMB looks, the sliders take the left button · Save writes the applied values · Shift+F6 hides this panel", Dim));

        margin.AddChild(box);
        panel.AddChild(margin);
        root.AddChild(panel);
        _layer.AddChild(root);
        AddChild(_layer);
    }

    // A slider from one step to twice the applied value, the step a power of ten near a hundredth of that.
    // It never reaches 0, which a noise scale divides by.
    private void AddRow(VBoxContainer rows, string key, bool whole)
    {
        var head = new HBoxContainer();
        var name = Small(key);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.AutowrapMode = TextServer.AutowrapMode.Off;
        head.AddChild(name);
        var value = Small("");
        value.AutowrapMode = TextServer.AutowrapMode.Off;
        head.AddChild(value);
        rows.AddChild(head);

        double max = Math.Max(2 * _live.Number(key), whole ? 2 : 1);
        double step = whole ? 1 : Math.Pow(10, Math.Floor(Math.Log10(max / 100)));
        int digits = Math.Max(0, -(int)Math.Floor(Math.Log10(step)));

        // No keyboard focus, so the arrow keys and WASD keep flying the camera after a click.
        var slider = new HSlider
        {
            MinValue = step,
            MaxValue = max,
            Step = step,
            Value = _live.Number(key),
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        slider.ValueChanged += v =>
        {
            if (!_syncing)
            {
                Set(key, Math.Round(v, digits));
            }
        };
        rows.AddChild(slider);
        if (key == TileToolKey)
        {
            rows.AddChild(Small($"The tile tool's cliffs read it too: they follow only once {_live.Biome}_tiles.py regenerates {_live.Biome}.json.", Dim));
        }

        _rows.Add((key, slider, value));
    }

    // The sliders, readouts and status from the edit.
    private void SyncRows()
    {
        _syncing = true;
        foreach (var (key, slider, value) in _rows)
        {
            double edit = _edit.Number(key);
            slider.Value = edit;
            value.Text = $"{Format(edit)}   (file {Format(_file.Number(key))})";
        }

        _syncing = false;
        if (_status != null)
        {
            int pending = BiomeProfile.Changes(_live, _edit).Count;
            int unsaved = BiomeProfile.Changes(_file, _live).Count;
            _status.Text = (pending > 0 ? $"{pending} change(s) to apply" : "the world is laid with these values")
                + (unsaved > 0 ? $" · {unsaved} applied change(s) the file lacks" : " · the file holds the applied values")
                + (_note.Length > 0 ? $"\n{_note}" : "");
        }
    }

    private Button Btn(string text, Action pressed)
    {
        // FocusMode None keeps a clicked button from swallowing the camera's keys afterwards.
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += () =>
        {
            GetViewport().GuiReleaseFocus();
            pressed();
        };
        return b;
    }

    private sealed record Carried((Vector3 Eye, float Yaw, float Pitch)? Pose, bool Open);
}
