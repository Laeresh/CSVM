using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Anim;

/// <summary>
/// A built generated model's own animations, read from its file by <see cref="GeneratedModels"/>, and the seam through
/// which the shared runtimes play a hull's named animation. Each animation has a manual-callback
/// <see cref="AnimationPlayer"/> of its own, so two play at once. Only the sim step advances them, as it does
/// <see cref="GeneratedModels.Step"/>, so an animation holds while the game is paused and lands alike on every run.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Anim/ModelAnimations.cs.
/// </summary>
public sealed partial class ModelAnimations : Node
{
    /// <summary>This node's name under its hull.</summary>
    public const string NodeName = "pm_animations";

    // The name as the path a lookup takes, built once: Of runs per hook and step.
    private static readonly NodePath OwnPath = NodeName;

    // Kept in ordinal order of the names, so an index names the same animation on every machine that read the file.
    private readonly SortedDictionary<string, AnimationPlayer> _players = new(StringComparer.Ordinal);

    /// <summary>The animations this hull carries, in ordinal order of their names.</summary>
    public IEnumerable<string> Names => _players.Keys;

    /// <summary>Plays the hull animation <paramref name="name"/> where <paramref name="scope"/> stands. A generated hull
    /// plays its own, backward when asked; any other hull plays the original's definitions anchored under
    /// <paramref name="scope"/> through <paramref name="runtime"/>, as it always has. Returns how many started.</summary>
    public static int Play(AnimRuntime? runtime, Node3D scope, string name, bool backward = false) =>
        Of(scope) is { } own ? (own.Play(name, backward) ? 1 : 0) : runtime?.PlayWithin(scope, name, applyReset: false).Count ?? 0;

    /// <summary>Stops the hull animation <paramref name="name"/> where <paramref name="scope"/> stands, as
    /// <see cref="Play(AnimRuntime, Node3D, string, bool)"/> resolves it. A generated hull's part holds where it is.</summary>
    public static void Stop(AnimRuntime? runtime, Node3D scope, string name)
    {
        if (Of(scope) is { } own)
            own.Stop(name);
        else
            runtime?.StopWithin(scope, name);
    }

    /// <summary>The animations of the generated hull <paramref name="scope"/> is or stands under. Null on any other hull.</summary>
    public static ModelAnimations? Of(Node scope)
    {
        for (Node? node = scope; node != null; node = node.GetParent())
        {
            if (node.GetNodeOrNull<ModelAnimations>(OwnPath) is { } own)
                return own;
        }
        return null;
    }

    /// <summary>Adds the animations <paramref name="model"/>'s file carries under <paramref name="hull"/>, each track on the
    /// hull's node of the file node's name. Null where the file carries none.</summary>
    public static ModelAnimations? Attach(Node3D hull, string model)
    {
        if (GeneratedModels.AnimationLibraryOf(model) is not { } library)
            return null;
        var animations = new ModelAnimations { Name = NodeName };
        foreach (StringName name in library.GetAnimationList())
        {
            var animation = (Animation)library.GetAnimation(name).Duplicate();
            for (int t = animation.GetTrackCount() - 1; t >= 0; t--)
            {
                var path = animation.TrackGetPath(t);
                if (Named(hull, path.GetConcatenatedNames()) is not { } node)
                {
                    Log.Warn("world", $"generated models: {model}'s animation '{name}' moves '{path}', which the built hull lacks; the track is dropped");
                    animation.RemoveTrack(t);
                    continue;
                }
                string property = path.GetConcatenatedSubNames();
                animation.TrackSetPath(t, property.Length > 0 ? $"{hull.GetPathTo(node)}:{property}" : hull.GetPathTo(node).ToString());
            }

            var own = new AnimationLibrary();
            own.AddAnimation(name, animation);
            var player = new AnimationPlayer
            {
                Name = name,
                CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual,
                RootNode = "../..",
            };
            player.AddAnimationLibrary(string.Empty, own);
            animations.AddChild(player);
            animations._players[name] = player;
        }
        hull.AddChild(animations);
        return animations;
    }

    /// <summary>Where <paramref name="name"/> stands among <paramref name="names"/> in ordinal order, or -1. It is the
    /// index a co-op world event names a hull animation by, the same on both ends because both read one file.</summary>
    public static int IndexIn(IEnumerable<string> names, string name) =>
        names.Order(StringComparer.Ordinal).ToList().IndexOf(name);

    /// <summary>The index of <paramref name="name"/> among this hull's animations (<see cref="IndexIn"/>), or -1.</summary>
    public int IndexOf(string name) => IndexIn(_players.Keys, name);

    /// <summary>The animation at <paramref name="index"/> in <see cref="Names"/>, or null past either end.</summary>
    public string? NameAt(int index) => index >= 0 && index < _players.Count ? _players.Keys.ElementAt(index) : null;

    /// <summary>Starts <paramref name="name"/> toward its end, or toward its start when <paramref name="backward"/>, from
    /// the pose it stands in. False for a name this hull does not carry.</summary>
    public bool Play(string name, bool backward = false)
    {
        if (!_players.TryGetValue(name, out var player))
            return false;

        // Paused first, a reversal mid-way runs back from where it stands rather than carrying on.
        player.Pause();
        if (backward)
            player.PlayBackwards(name);
        else
            player.Play(name);
        return true;
    }

    /// <summary>Poses <paramref name="name"/>'s parts at once at its end, or at its start when <paramref name="backward"/>,
    /// as a hull built or joined mid-way stands. A later <see cref="Play"/> toward the other end runs from there.</summary>
    public void Finish(string name, bool backward = false)
    {
        if (_players.TryGetValue(name, out var player))
            player.Stop();
        foreach (var (part, type, pose) in Poses(name, backward))
        {
            if (type == Animation.TrackType.Rotation3D)
                part.Quaternion = pose.AsQuaternion();
            else if (type == Animation.TrackType.Position3D)
                part.Position = pose.AsVector3();
            else if (type == Animation.TrackType.Scale3D)
                part.Scale = pose.AsVector3();
        }
    }

    /// <summary>How far <paramref name="name"/>'s parts stand from its end pose, or its start when <paramref name="backward"/>.
    /// It is the largest gap over its tracks: metres for a move or a scale, radians for a turn.</summary>
    public float Off(string name, bool backward = false)
    {
        float off = 0f;
        foreach (var (part, type, pose) in Poses(name, backward))
        {
            off = Mathf.Max(off, type == Animation.TrackType.Rotation3D ? part.Quaternion.Normalized().AngleTo(pose.AsQuaternion().Normalized())
                : type == Animation.TrackType.Position3D ? part.Position.DistanceTo(pose.AsVector3())
                : type == Animation.TrackType.Scale3D ? part.Scale.DistanceTo(pose.AsVector3()) : 0f);
        }
        return off;
    }

    /// <summary>Holds <paramref name="name"/> where it stands.</summary>
    public void Stop(string name)
    {
        if (_players.TryGetValue(name, out var player))
            player.Pause();
    }

    /// <summary>Sim seconds <paramref name="name"/> runs from end to end; null for a name this hull does not carry.</summary>
    public float? LengthOf(string name) => _players.TryGetValue(name, out var player) ? (float)player.GetAnimation(name).Length : null;

    /// <summary>Whether <paramref name="name"/> stands still: never played, held, or at the end it was played toward.</summary>
    public bool Finished(string name) => !_players.TryGetValue(name, out var player) || !player.IsPlaying();

    /// <summary>Advances every playing animation by <paramref name="dt"/> sim seconds. The sim step calls it.</summary>
    public void Step(float dt)
    {
        foreach (var player in _players.Values)
        {
            if (player.IsPlaying())
                player.Advance(dt);
        }
    }

    /// <summary>Steps with the sim off the session clock: per frame on a fixed or held clock.</summary>
    public override void _Process(double delta)
    {
        if (GameClock.Current is not { } clock || clock.AuthoredAnimationHeld
            || (clock.Mode == GameClock.RunMode.Realtime && !clock.Halted && !clock.SimHeld))
            return;
        for (int i = 0; i < clock.Steps; i++)
            Step(clock.Dt);
    }

    /// <summary>Steps with the sim on a realtime session's physics tick.</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (GameClock.Current is { Mode: GameClock.RunMode.Realtime } clock && clock.PhysicsDt(delta) is > 0f and var dt)
            Step(dt);
    }

    // The hull's node built for the file node name: its gamez name, which Godot may have renamed.
    private static Node3D? Named(Node node, string name)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D part && (part.HasMeta(BuiltNode.NameMeta) ? part.GetMeta(BuiltNode.NameMeta).AsString() : part.Name.ToString()) == name)
                return part;
            if (Named(child, name) is { } found)
                return found;
        }
        return null;
    }

    // Each part a track of name moves, the track's type and its pose at the animation's end, or its start when backward.
    private IEnumerable<(Node3D Part, Animation.TrackType Type, Variant Pose)> Poses(string name, bool backward)
    {
        if (!_players.TryGetValue(name, out var player))
            yield break;
        var animation = player.GetAnimation(name);
        var root = player.GetNode(player.RootNode);
        for (int t = 0; t < animation.GetTrackCount(); t++)
        {
            if (root.GetNodeOrNull<Node3D>(animation.TrackGetPath(t).GetConcatenatedNames()) is { } part && animation.TrackGetKeyCount(t) > 0)
                yield return (part, animation.TrackGetType(t), animation.TrackGetKeyValue(t, backward ? 0 : animation.TrackGetKeyCount(t) - 1));
        }
    }
}
