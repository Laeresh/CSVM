using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Audio;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>The flown weather kind's sound: a rain loop, a wind loop and a thunder clap after each flash.
/// All play non-positional on the Effects bus, at the levels of <see cref="WeatherSound"/>.
/// A kind that sounds none of them builds nothing (<see cref="Create"/>).
/// shortcut: one set of players per machine, heard at the first player's eye.
/// Upgrade with a mix per pane.</summary>
internal sealed partial class WeatherAudio : Node
{
    /// <summary>The shipped loops and claps (data/sounds/credits.txt).</summary>
    public const string RainFile = "res://data/sounds/weather_rain.mp3.bin";

    /// <inheritdoc cref="RainFile"/>
    public const string WindFile = "res://data/sounds/weather_wind.mp3.bin";

    /// <summary>Seconds of quiet the shipped clap holds before its strike, skipped so the strike lands on the clap's time.</summary>
    public const float ThunderLeadS = 1.1f;

    /// <inheritdoc cref="RainFile"/>
    public static readonly string[] ThunderFiles =
    {
        "res://data/sounds/weather_thunder.mp3.bin",
    };

    private readonly WeatherRig _rig;
    private readonly WeatherState _weather;
    private readonly float _rain, _wind;
    private readonly AudioStreamPlayer? _rainLoop, _windLoop;
    private readonly AudioStreamPlayer[] _claps;
    private readonly List<(float At, int Clap, float Level)> _due = new();

    private WeatherAudio(WeatherRig rig, WeatherState weather, float rain, float wind)
    {
        Name = "weather_audio";
        (_rig, _weather, _rain, _wind) = (rig, weather, rain, wind);
        _rainLoop = rain > 0f ? Player(RainFile, loop: true) : null;
        _windLoop = wind > 0f ? Player(WindFile, loop: true) : null;
        _claps = rig.Lightning != null ? ThunderFiles.Select(f => Player(f, loop: false)).OfType<AudioStreamPlayer>().ToArray() : [];
        if (_claps.Length > 0)
            rig.Flashed += Schedule;
    }

    /// <summary>The players this weather built, for a suite to count.</summary>
    public IEnumerable<AudioStreamPlayer> Players => new[] { _rainLoop, _windLoop }.OfType<AudioStreamPlayer>().Concat(_claps);

    /// <summary>The claps waiting for their time, as <see cref="WeatherSound.ClapAt"/> set it.</summary>
    public IReadOnlyList<(float At, int Clap, float Level)> Due => _due;

    /// <summary>The level each loop was last given, 0 for one not built.</summary>
    public (float Rain, float Wind) Levels { get; private set; }

    /// <summary>The sound of <paramref name="rig"/>'s weather, or null when its kind names no rain, wind or lightning
    /// that sounds.</summary>
    public static WeatherAudio? Create(WeatherRig rig)
    {
        if (rig.Mission is not { } weather)
            return null;
        float rain = weather.Precip is { Kind: WeatherState.PrecipKind.Rain } ? WeatherSound.RainLevel(weather.Overlaid.Rain) : 0f;
        float wind = WeatherSound.WindLevel(weather.Overlaid.Wind);
        return rain > 0f || wind > 0f || rig.Lightning != null ? new WeatherAudio(rig, weather, rain, wind) : null;
    }

    /// <summary>Sets the loops for an eye at <paramref name="eyeY"/> and plays each clap whose time has come.
    /// The time is the lightning's clock, which steps with the sim, so a paused sortie claps nothing.</summary>
    public void Tick(float eyeY)
    {
        Levels = (WeatherSound.RainAt(_rain, _weather.PrecipBand, eyeY), WeatherSound.WindAt(_wind, _weather.DustLayer, eyeY));
        FlightAudio.UpdateLoop(_rainLoop, Levels.Rain, 1f);
        FlightAudio.UpdateLoop(_windLoop, Levels.Wind, 1f);
        float now = _rig.Lightning?.Time ?? 0f;
        for (int i = _due.Count - 1; i >= 0; i--)
        {
            if (_due[i].At > now)
                continue;
            FlightAudio.PlayOneShot(_claps[_due[i].Clap], _due[i].Level, ThunderLeadS);
            Log.Debug("sound", $"weather sound: thunder clap {_due[i].Clap + 1} at {now:0.00} s, level {_due[i].Level:0.00}");
            _due.RemoveAt(i);
        }
    }

    public override void _ExitTree() => _rig.Flashed -= Schedule;

    // One clap a strike: its flashes stand close together, so their claps would only pile up.
    private void Schedule(Lightning.Flash flash)
    {
        if (!flash.Follows)
            _due.Add((WeatherSound.ClapAt(flash), WeatherSound.ClapPick(flash, _claps.Length), WeatherSound.ClapLevel(flash)));
    }

    private AudioStreamPlayer? Player(string path, bool loop)
    {
        if (WorldSounds.Shipped(path, loop) is not { } stream)
        {
            Log.Warn("sound", $"weather sound: {path} is missing, that sound stays silent");
            return null;
        }
        // Four voices, so a clap still ringing is not cut off by the next ones on the same file.
        var player = new AudioStreamPlayer { Stream = stream, VolumeDb = -60f, Bus = AudioBuses.Effects, MaxPolyphony = 4 };
        AddChild(player);
        return player;
    }
}
