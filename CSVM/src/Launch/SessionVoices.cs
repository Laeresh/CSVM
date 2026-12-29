using System;
using System.Collections.Generic;
using System.IO;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>A flight's mission radio and combat voice, one step of the session build. It also
/// holds the ai_skill_parameters table that the voice and the AI activation floor both read.
/// Its <see cref="Build"/> raises both over the world's prewarmed sounds and registers every human.
/// Each AI spawn then registers through <see cref="RegisterAi"/>. The session ticks the radio and
/// the voice in its own step order.
/// Module entry: docs/architecture/Launch.md on src/Launch/SessionVoices.cs.</summary>
internal sealed class SessionVoices
{
    private readonly AircraftSpec _aircraftSpec;
    private readonly MatchSpec _matchSpec;
    private readonly ZrdrSet _zrdr;
    private readonly Node3D _worldRoot;
    private readonly IReadOnlyList<PlayerRig> _rigs;
    private readonly IReadOnlyList<PlayerRig> _seatRigs;
    private readonly IReadOnlyList<Net.NetSeat> _netSeats;
    // Whether the match is on a wire, whose people speak as their lobby pilots. A local match's
    // roster carries no voice, so its panes stay voiceless as without one.
    private readonly bool _onWire;
    // The roster the AI fly from, whose skills table is the first choice. Set by Build.
    private FlightRoster? _roster;
    // ai_skill_parameters, loaded once on the first need: the roster's own copy when it has read
    // one, the file otherwise.
    private AiSkills? _aiSkills;

    /// <summary>The voices over one flight build: its panes, its seats and the match's seat roster.
    /// The roster is empty in a local match without bots. <paramref name="onWire"/> says whether
    /// it is a network match's.</summary>
    public SessionVoices(AircraftSpec aircraftSpec, MatchSpec matchSpec, ZrdrSet zrdr, Node3D worldRoot,
        IReadOnlyList<PlayerRig> rigs, IReadOnlyList<PlayerRig> seatRigs,
        IReadOnlyList<Net.NetSeat> netSeats, bool onWire)
    {
        _aircraftSpec = aircraftSpec;
        _matchSpec = matchSpec;
        _zrdr = zrdr;
        _worldRoot = worldRoot;
        _rigs = rigs;
        _seatRigs = seatRigs;
        _netSeats = netSeats;
        _onWire = onWire;
    }

    /// <summary>The mission radio queue the campaign's objective callouts speak on, null in a
    /// soundless or world-less session.</summary>
    public MissionRadio? Radio { get; private set; }

    /// <summary>The E16 voice dispatch, null in a soundless or world-less session, chatter
    /// simply off.</summary>
    public AiVoiceRuntime? Voice { get; private set; }

    /// <summary>Builds the radio and the voice runtime over the world's WorldSounds and the sound
    /// defs, before any AI spawn so each can register. The players register as event sources, and
    /// a network seat as its chosen pilot too.</summary>
    public void Build(BuildState state, ProjectilePool projectiles, FlightRoster roster)
    {
        _roster = roster;
        if (state.WorldRuntime?.Sounds is not { } worldSounds
            || state.SoundDefs is not { } vDefs || state.SoundGroups is not { } vGroups)
        {
            return;
        }

        // The radio plays the streams the world's prewarm already decoded, so a callout survives
        // the sound archive's build scope closing exactly as a one-shot does.
        var radio = Radio = new MissionRadio(vDefs, vGroups, worldSounds.StreamFor);
        worldSounds.Radio = radio;
        _worldRoot.AddChild(radio);
        AddSubtitles(radio, Extraction.Subtitles.Current);
        var combatVoice = new CombatVoice(vDefs, vGroups, CombatVoice.LoadAccents(state.Zrdr));
        var voice = Voice = new AiVoiceRuntime(combatVoice, worldSounds, radio, Rng.NewSystemRandom(Rng.Ai));
        _worldRoot.AddChild(voice); // its realtime tick; freed with the world subtree
        // WA-Turret: subscribed to the pool, not to a turret list, so the emplacements built
        // further down and every carried gunner report through one seam.
        voice.WatchTurrets(projectiles);
        RegisterPlayers(voice);
        if (_matchSpec.MissionType == DogfightMissionType.CaptureTheFlag)
        {
            worldSounds.Prewarm(FlagRuntime.VoiceLines);
        }

        if (_matchSpec.MissionType == DogfightMissionType.ZeppelinVsZeppelin)
        {
            worldSounds.Prewarm(ZeppelinVersusRuntime.VoiceLines);
        }
    }

    /// <summary>player.json's activation floor, on the lazily loaded skills table the spawner
    /// reads. The shipped default stands in when the table cannot be read, so a roster still
    /// spawns.</summary>
    public float MinAiActiveDist()
    {
        try
        {
            _aiSkills ??= AiSkills.Load(_zrdr);
            return _aiSkills.MinAiActiveDist;
        }
        catch (Exception e)
        {
            Log.Warn("sound", $"campaign: cannot load ai_skill_parameters: {e.Message}");
            return 2000f;
        }
    }

    /// <summary>Gives a spawned AI aircraft its voice. Each chance comes from ai_skill_parameters
    /// at the rating its pilot spawned with, so talker and constitution read two independent curves.
    /// A missing accent or skills table means a silent pilot whose mode machine is still watched. The
    /// constitution chance is the aircraft's bail chance, set with or without a voice runtime.
    /// </summary>
    public void RegisterAi(FlightController? ai, int? accentId)
    {
        if (ai == null)
        {
            return;
        }
        _aiSkills ??= _roster?.AiSkills;
        float constitution = _aiSkills?.At("constitution_chance", ai.Pilot?.Constitution ?? 5) ?? 0f;
        if (Voice == null)
        {
            ai.BailChance = constitution;
            if (accentId != null)
            {
                Log.Info("sound", $"ai voice: accent {accentId} ignored, no voice runtime in this session");
            }
            return;
        }
        // ⚠ Hand over every AI, accent or none. The runtime watches an accentless aircraft's mode
        // machine, and the shipped rosters leave nearly every enemy on accentID -1. Dropping those
        // here silences the call-outs the player's own flight speaks about them.
        if (_aiSkills is not { } skills)
        {
            Voice.RegisterAi(ai, null, 0f, 0f);
            return;
        }
        Voice.RegisterAi(ai, accentId, skills.At("talker_chance", ai.Pilot?.Talker ?? 5), constitution);
    }

    // One subtitle per pane over the shared radio, on a layer of its own so a cutscene's hidden HUD
    // leaves it up. It goes where the pane's chrome goes, the headset's HUD panel in a stereo session.
    // The rigs are built by now, so each pane's run HUD says how many status lines to stay clear of.
    private void AddSubtitles(MissionRadio radio, Extraction.Subtitles table)
    {
        if (table.Count == 0)
        {
            return;
        }

        foreach (var rig in _rigs)
        {
            (rig.ChromeParent ?? rig.HudParent).AddChild(Flight.Hud.SubtitleLine.OnLayer(
                Display.HudLayers.Subtitles, "subtitles", () => (radio.OnAirWav, radio.OnAirSeconds, radio.OnAirSpeaker), table,
                statusLines: rig.Controller?.PilotHud.StuntRun?.StatusLines ?? 1));
        }
    }

    // Every human aircraft joins the voice runtime. Outside a network match that is each pane's,
    // voiceless. In one, every human seat speaks on every machine as the pilot its roster voice
    // names, rolling the session's talker rating. A bot seat speaks in its militia's accent and at
    // the ratings its pilot flies, in either kind of match.
    private void RegisterPlayers(AiVoiceRuntime voice)
    {
        var seats = _netSeats;
        if (!_onWire || seats.Count == 0)
        {
            foreach (var rig in _rigs)
            {
                if (rig.Controller is { } human)
                {
                    voice.RegisterPlayer(human);
                }
            }
        }

        bool bots = System.Linq.Enumerable.Any(seats, s => s.IsBot);
        if (!_onWire && !bots)
        {
            return;
        }

        // A match may fly no AI, so the table the spawner loads on its first AI may not be read yet.
        try
        {
            _aiSkills ??= _roster?.AiSkills ?? AiSkills.Load(_zrdr);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            Log.Warn("sound", $"player voice: cannot load ai_skill_parameters, so no player speaks: {e.Message}");
        }

        int rating = _aircraftSpec.AiAttackSkill ?? 5;
        float Chance(string curve, int? own) => _aiSkills?.At(curve, own ?? rating) ?? 0f;
        float talker = Chance("talker_chance", null);
        float constitution = Chance("constitution_chance", null);
        for (int seat = 0; seat < seats.Count && seat < _seatRigs.Count; seat++)
        {
            if (_seatRigs[seat].Controller is not { } human || (!_onWire && !seats[seat].IsBot))
            {
                continue;
            }

            if (seats[seat].IsBot)
            {
                if (seats[seat].BotAccent is { } accent)
                {
                    var own = _aircraftSpec.AiAttackSkillExplicit ? default : BotSeats.RatingsOf(seat, seats[seat].Skill);
                    voice.RegisterBot(human, accent, Chance("talker_chance", own.Talker), Chance("constitution_chance", own.Constitution));
                }

                continue;
            }
            int? voId = UI.Menu.PilotVoices.SpeakerFor(seats[seat].Voice);
            if (seats[seat].HasPane)
            {
                voice.RegisterPlayer(human, voId, talker);
            }
            else
            {
                voice.RegisterRemotePlayer(human, voId, talker, constitution);
            }
        }
    }
}
