using System.Collections.Generic;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>The game's sound under the pause menu: when the pause halts the clock, every player
/// under the session but the mission radio's holds its place. The score on the process's music
/// channel holds too. The radio plays on, as the original's does. A network pause is an overlay
/// over a world that runs on, so its sound runs on too. The menu's own sounds play on
/// <see cref="MenuAudioService"/>, outside the session, and are never touched.
/// Module entry: docs/architecture/Launch.md on src/Launch/SessionSoundPause.cs.</summary>
internal sealed partial class SessionSoundPause : Node
{
    private readonly Node _session;
    private readonly PauseState _state;
    private readonly MusicPlayer? _music;
    // Only the players this pause stopped, so a player a cutscene or a cinema paused stays paused.
    private readonly List<Node> _held = new();
    private bool _holding;
    private bool _musicHeld;

    /// <summary>Follows <paramref name="state"/> over every player under <paramref name="session"/>,
    /// and over <paramref name="music"/> (null for a silent install).</summary>
    public SessionSoundPause(Node session, PauseState state, MusicPlayer? music)
    {
        Name = "sound_pause";
        _session = session;
        _state = state;
        _music = music;
        state.Changed += Follow;
    }

    public override void _ExitTree()
    {
        _state.Changed -= Follow;
        // ⚠ Do not leave the process's score paused: it outlives the session. The session's own
        // players are leaving the tree with it, so they are not resumed.
        ReleaseMusic();
        _held.Clear();
        _holding = false;
    }

    // A hold takes only a sounding player; a release takes back only a paused one.
    private static bool SetPaused(Node node, bool paused)
    {
        switch (node)
        {
            case AudioStreamPlayer p when paused ? p.Playing : p.StreamPaused:
                p.StreamPaused = paused;
                return true;
            case AudioStreamPlayer3D p when paused ? p.Playing : p.StreamPaused:
                p.StreamPaused = paused;
                return true;
            default:
                return false;
        }
    }

    private void Follow()
    {
        bool hold = _state.Paused && !_state.Overlay;
        if (hold == _holding)
            return;
        _holding = hold;
        if (hold)
            Hold();
        else
            Release();
    }

    private void Hold()
    {
        // Two queries: AudioStreamPlayer3D is not an AudioStreamPlayer to Godot's class match.
        foreach (string type in new[] { nameof(AudioStreamPlayer), nameof(AudioStreamPlayer3D) })
        {
            foreach (var node in _session.FindChildren("*", type, recursive: true, owned: false))
            {
                // ⚠ Never hold the mission radio. Its queue runs on the held clock, so a held voice
                // would fall silent while its line's time ran out (docs/formats/sounds.md).
                if (node.GetParent() is not MissionRadio && SetPaused(node, true))
                    _held.Add(node);
            }
        }

        if (_music is { Paused: false })
        {
            _music.Paused = true;
            _musicHeld = true;
        }

        Log.Info("sound", $"pause: {_held.Count} game sound(s) held, music {(_musicHeld ? "held" : "left")}");
    }

    private void Release()
    {
        int resumed = 0;
        foreach (var node in _held)
        {
            if (IsInstanceValid(node) && SetPaused(node, false))
                resumed++;
        }

        _held.Clear();
        ReleaseMusic();
        Log.Info("sound", $"pause: {resumed} game sound(s) resumed");
    }

    private void ReleaseMusic()
    {
        if (_musicHeld && _music != null && IsInstanceValid(_music))
            _music.Paused = false;
        _musicHeld = false;
    }
}
