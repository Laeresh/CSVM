using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// The mission radio queue: the non-positional voice channel a mission's objective callouts and
/// every combat voice line play on, beside <see cref="MusicPlayer"/>'s streaming channel and <see cref="WorldSounds"/>'s pooled
/// 3D emitters. A cue names a radio definition or a VO dialogue chain; a chain plays its lines in
/// order as one call, and a call that arrives while another is speaking queues behind it rather
/// than cutting in. The start delay and the per-line wait tolerance are the original's, decoded in
/// docs/formats/objectives.md and docs/formats/sounds.md.
/// </summary>
public sealed partial class MissionRadio : Node
{
    /// <summary>Seconds between a cue being raised and its first line speaking. Both objective
    /// sound directives hand the play call this same delay.</summary>
    public const float CueDelaySeconds = 1f;

    /// <summary>Seconds a call may wait for a busy channel when its definition authors no QUEUE
    /// value, the sound library's own default before the key is read.</summary>
    public const float DefaultToleranceSeconds = 5f;

    /// <summary>Added to an authored QUEUE value to get the real tolerance. The library reads the
    /// key and then adds this.</summary>
    public const float ToleranceBias = 0.3f;

    /// <summary>Seconds of silence after every line, and after every call dropped as stale, before
    /// the next may start. A chain's lines are spaced too: the library queues each as its own item
    /// (docs/formats/sounds.md).</summary>
    public const float QueueGapSeconds = 0.3f;

    /// <summary>The speaker id of a call no pilot owns (every objective callout), which
    /// <see cref="IsSpeaking"/> answers false for.</summary>
    public const int NoSpeaker = -1;

    private readonly IReadOnlyDictionary<string, SoundDef> _defs;
    private readonly IReadOnlyDictionary<string, SoundGroup> _groups;
    private readonly Func<string, AudioStream?> _stream;
    private readonly List<RadioCall> _queue = new();
    private readonly AudioStreamPlayer _player = new() { Bus = AudioBuses.Voice };

    private RadioCall? _onAir;
    private float _lineLeft;
    private float _gapLeft;

    public MissionRadio(IReadOnlyDictionary<string, SoundDef> defs,
        IReadOnlyDictionary<string, SoundGroup> groups,
        Func<string, AudioStream?> stream)
    {
        _defs = defs;
        _groups = groups;
        _stream = stream;
    }

    /// <summary>How many lines actually started playing. The counter an in-engine suite asserts on,
    /// the <see cref="WorldSounds.OneShotsStarted"/> precedent: it moves only when a stream
    /// resolved and the player was started.</summary>
    public int LinesStarted { get; private set; }

    /// <summary>How many queued calls were dropped without being heard because they waited past
    /// their definitions' QUEUE tolerance.</summary>
    public int Dropped { get; private set; }

    /// <summary>How long ago the cues queued now were raised, set only while a guest catches up on
    /// a late director event. Such a call speaks from where the host's is, and skips what the
    /// host already said.</summary>
    public float LateBy { get; set; }

    /// <summary>Lines a late call skipped because the host had already finished saying them.</summary>
    public int SkippedLate { get; private set; }

    /// <summary>The definition name on air, or null when the channel is silent.</summary>
    public string? OnAir => _lineLeft > 0f && _onAir != null ? _onAir.Current : null;

    /// <summary>The WAV the line on air plays, which the subtitle table is keyed by, or null when
    /// the channel is silent. ⚠ Do not drop the player test. The sim clock stops under a cutscene
    /// while the voice plays on, and the caption must end with the voice.</summary>
    public string? OnAirWav =>
        _player.Playing && OnAir is { } name && _defs.TryGetValue(name, out var def) ? def.WavName : null;

    /// <summary>Seconds the voice on air has played, by the player's own position, which times a
    /// long clip's subtitle.</summary>
    public double OnAirSeconds => _player.GetPlaybackPosition();

    /// <summary>The name of the pilot whose line is on air, which a subtitle names a bark by, or
    /// null for a line no pilot owns.</summary>
    public string? OnAirSpeaker => OnAirWav != null ? _onAir?.SpeakerName : null;

    /// <summary>How many calls are waiting for the channel.</summary>
    public int Pending => _queue.Count;

    /// <summary>Whether the channel is at rest: nothing is on air, waiting, left in a chain, or in a
    /// gap.</summary>
    public bool Idle => _lineLeft <= 0f && _gapLeft <= 0f && _queue.Count == 0
        && (_onAir == null || _onAir.Next >= _onAir.Lines.Count);

    /// <summary>Queues one cue and returns how many lines it will speak, or 0 when the name is not
    /// a radio cue at all. A cue naming a positional or music definition returns 0 so the caller
    /// can route it to the channel that does own it.</summary>
    public int Cue(string name, Random rng)
    {
        if (Resolve(name, rng) is not { Count: > 0 } lines)
        {
            return 0;
        }

        Enqueue(name, lines, CueDelaySeconds, NoSpeaker);
        return lines.Count;
    }

    /// <summary>Queues one combat voice line on this channel with no start delay. Returns the
    /// definition it will speak, or null when the name is no radio line or its WAV never decoded.
    /// The original queues a bark where the objective cues go, without their delay
    /// (docs/formats/sounds.md). The id is the pilot <see cref="IsSpeaking"/> answers for, and the
    /// name is what the subtitle calls that pilot.</summary>
    public string? Speak(string name, Random rng, int speakerId = NoSpeaker, string? speakerName = null)
    {
        if (Resolve(name, rng) is not { Count: > 0 } lines || _stream(lines[0]) == null)
        {
            return null;
        }

        Enqueue(name, lines, 0f, speakerId, speakerName);
        return lines[0];
    }

    /// <summary>Whether this pilot's own line holds the channel: queued, or on air with its length
    /// not yet elapsed. The combat-voice gate's "must not already be talking" reads this, so a
    /// speaker cannot queue a second line over its own first and have the tolerance drop it.</summary>
    public bool IsSpeaking(int speakerId)
    {
        if (speakerId == NoSpeaker)
        {
            return false;
        }

        if (_lineLeft > 0f && _onAir != null && _onAir.Speaker == speakerId)
        {
            return true;
        }

        foreach (var call in _queue)
        {
            if (call.Speaker == speakerId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Drops queued calls the named sounds belong to, if they have not started speaking:
    /// the STOP_QUEUED_SOUNDS directive, which cancels chatter a completion has made moot. Returns
    /// how many calls were removed.</summary>
    public int Cancel(IReadOnlyList<string> names)
    {
        int removed = 0;
        for (int i = _queue.Count - 1; i >= 0; i--)
        {
            foreach (var name in names)
            {
                if (_queue[i].Names(name))
                {
                    _queue.RemoveAt(i);
                    removed++;
                    break;
                }
            }
        }

        return removed;
    }

    /// <summary>Advances the channel: the speaking line's clock, each waiting call's start delay,
    /// and the wait tolerance that drops a call the channel kept waiting. Call once per frame from
    /// the mission layer.</summary>
    public void Tick(float dt)
    {
        Age(dt, _lineLeft > 0f || _gapLeft > 0f);
        if (_lineLeft > 0f)
        {
            _lineLeft -= dt;
            if (_lineLeft <= 0f)
            {
                _gapLeft = QueueGapSeconds;
            }

            return;
        }

        if (_gapLeft > 0f)
        {
            _gapLeft -= dt;
            if (_gapLeft > 0f)
            {
                return;
            }
        }

        // A chain is one call: its remaining lines follow after the same gap as separate calls.
        if (_onAir != null && StartNextLine(_onAir))
        {
            return;
        }

        _onAir = null;
        if (_queue.Count == 0 || _queue[0].Delay > 0f)
        {
            return;
        }

        var call = _queue[0];
        _queue.RemoveAt(0);
        if (call.Waited >= call.Tolerance)
        {
            // The library drops a stale item only on reaching it, and charges it the gap.
            Dropped++;
            _gapLeft = QueueGapSeconds;
            Log.Debug("sound", $"radio dropped cue={call.Cue} waited={call.Waited:0.#}s");
            return;
        }

        if (StartNextLine(call))
        {
            _onAir = call;
        }
    }

    /// <summary>Cuts the channel silent and forgets everything waiting, for a mission teardown.
    /// </summary>
    public void Stop()
    {
        _player.Stop();
        _queue.Clear();
        _onAir = null;
        _lineLeft = 0f;
        _gapLeft = 0f;
    }

    public override void _Ready() => AddChild(_player);

    private void Enqueue(string name, List<string> lines, float delay, int speakerId, string? speakerName = null)
    {
        // The tolerance is the first line's: the data authors one QUEUE value per mission, so
        // every line of a chain carries the same number anyway.
        float tolerance = _defs.TryGetValue(lines[0], out var first) && first.QueueSeconds is { } q
            ? q + ToleranceBias
            : DefaultToleranceSeconds;
        _queue.Add(new RadioCall
        {
            Cue = name,
            Lines = lines,
            Tolerance = tolerance,
            Delay = delay - Math.Max(0f, LateBy),
            Late = LateBy > 0f,
            Speaker = speakerId,
            SpeakerName = speakerName,
        });
        Log.Debug("sound", $"radio queue cue={name} lines={lines.Count} wait<={tolerance:0.#}s pending={_queue.Count}");
    }

    // Which lines a cue speaks: a chain group in order, a weighted group's pick, or a bare radio
    // definition. Null for anything this channel does not own.
    private List<string>? Resolve(string name, Random rng)
    {
        if (_groups.TryGetValue(name, out var group))
        {
            if (group.Chains.Count > 0)
            {
                var lines = new List<string>();
                foreach (var line in group.Chains[0])
                {
                    if (_defs.TryGetValue(line, out var def) && def.Queued)
                    {
                        lines.Add(line);
                    }
                }

                return lines;
            }

            return group.Pick(rng) is { } member ? Resolve(member, rng) : null;
        }

        return _defs.TryGetValue(name, out var single) && single.Queued
            ? new List<string> { name }
            : null;
    }

    // Starts the call's next playable line, skipping lines whose WAV never decoded. False once the
    // call has nothing left to say. A late call joining in the host's gap waits out its rest first.
    private bool StartNextLine(RadioCall call)
    {
        var (offset, gapLeft) = call.Late ? SkipOverdue(call) : (0.0, 0.0);
        call.Late = false;
        if (gapLeft > 0.0)
        {
            _gapLeft = (float)gapLeft;
            return true;
        }

        while (call.Next < call.Lines.Count)
        {
            string line = call.Lines[call.Next++];
            if (_stream(line) is not { } stream || !_defs.TryGetValue(line, out var def))
            {
                continue;
            }

            call.Current = line;
            _player.Stream = stream;
            _player.VolumeDb = Mathf.LinearToDb(Math.Max(def.Volume, 0.0001f));
            _player.Play((float)offset);
            _lineLeft = (float)(stream.GetLength() - offset);
            offset = 0.0;
            LinesStarted++;
            Log.Debug("sound", $"radio line={line} cue={call.Cue} len={_lineLeft:0.0}s");
            return true;
        }

        return false;
    }

    // A late call's overdue is how far past its delay it starts. The lines the host already said are
    // skipped. Returns the offset into the next line, or the gap left before it when the overdue
    // lands in the silence after a line.
    private (double Offset, double GapLeft) SkipOverdue(RadioCall call)
    {
        var lengths = new List<double>(call.Lines.Count - call.Next);
        var held = new List<double>(lengths.Capacity);
        for (int i = call.Next; i < call.Lines.Count; i++)
        {
            double length = _stream(call.Lines[i]) is { } s && _defs.ContainsKey(call.Lines[i]) ? s.GetLength() : 0.0;
            lengths.Add(length);

            // A line that never decoded is skipped on the spot: it holds the channel for no time
            // and leaves no gap.
            held.Add(length > 0.0 ? length + QueueGapSeconds : 0.0);
        }

        var (index, into) = LateStart.Into(held, -call.Delay);
        double gapLeft = 0.0;
        if (index < held.Count && into >= lengths[index])
        {
            (index, into, gapLeft) = (index + 1, 0.0, held[index] - into);
        }

        for (int i = 0; i < index; i++)
        {
            SkippedLate += lengths[i] > 0.0 ? 1 : 0;
        }

        call.Next += index;
        return (into, gapLeft);
    }

    // ⚠ QUEUE is a deadline, not a busy-time budget. The library stamps an item when it is queued and
    // drops it once the clock passes the stamp, channel busy or not. Here a call counts as queued
    // once its start delay has run out.
    private void Age(float dt, bool busy)
    {
        foreach (var call in _queue)
        {
            call.Delay -= dt;

            // A late call is not overdue while the channel is held: the host's copy waited too.
            if (busy && call.Late)
            {
                call.Delay = Math.Max(0f, call.Delay);
            }

            if (call.Delay <= 0f)
            {
                call.Waited += dt;
            }
        }
    }

    // One queued call: the cue that raised it, the lines it speaks in order, and the pilot it
    // belongs to (NoSpeaker for an objective callout, which no voice gate asks about).
    private sealed class RadioCall
    {
        public string Cue = "";
        public List<string> Lines = new();
        public string Current = "";
        public int Next;
        public float Delay;
        public float Waited;
        public float Tolerance;
        public bool Late;
        public int Speaker = NoSpeaker;
        public string? SpeakerName;

        public bool Names(string name) =>
            string.Equals(Cue, name, StringComparison.OrdinalIgnoreCase)
            || Lines.Contains(name, StringComparer.OrdinalIgnoreCase);
    }
}
