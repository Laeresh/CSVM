using System.Collections.Generic;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using Godot;

namespace CSVM.Testing;

/// <summary>What a definition does when it ends, over constructed definitions on a bare stage. One
/// suite times the RESET_STATE by RESET_TIME, the other removes the library copy a call placed.
/// Decode: docs/org/sequences.md, "What a definition does when it ends".</summary>
internal static class DefinitionEndSuites
{
    private const float Tick = 1f / 60f;

    [Suite("anim-reset-time",
        "an ending definition follows its RESET_TIME: a 0.5 s one switches its node back to the "
        + "RESET_STATE half a second after its last event and not before, a 0 one at once, and a "
        + "negative one never, leaving the node in its last pose; a stop before the end applies a 0 one at once")]
    internal static void ResetTime(TestContext ctx)
    {
        var stage = new Node3D { Name = "ResetTimeStage" };
        var delayed = Lamp(stage, "lamp_delayed");
        var snap = Lamp(stage, "lamp_snap");
        var hold = Lamp(stage, "lamp_hold");
        var stopped = Lamp(stage, "lamp_stopped");
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[]
            {
                LampDef("lamp_delayed", 0.5f), LampDef("lamp_snap", 0f), LampDef("lamp_hold", -1f), LampDef("lamp_stopped", 0f),
            }));
            foreach (var name in new[] { "lamp_delayed", "lamp_snap", "lamp_hold", "lamp_stopped" })
            {
                runtime.Play(name);
            }

            ctx.Check(delayed.Visible && snap.Visible && hold.Visible, $"each definition switches its bulb on");
            // FUN_004ebc80 -> FUN_004ebbb0 runs FUN_004ed6e0 in the stop's own call when RESET_TIME is 0.
            Run(runtime, 0.1f);
            runtime.Stop("lamp_stopped");
            ctx.Check(!stopped.Visible, $"a stop mid-run of a RESET_TIME 0 definition applies its RESET_STATE at once, as a hook retract stopped by the next extend does");
            Run(runtime, 0.5f);
            ctx.Check(runtime.ClockOf("lamp_delayed") == null, $"the definitions end at their last event, 0.2 s in");
            ctx.Check(delayed.Visible, $"RESET_TIME 0.5 still holds the last pose 0.4 s after the end");
            ctx.Check(!snap.Visible, $"RESET_TIME 0 applies the RESET_STATE as the definition ends");
            Run(runtime, 0.2f);
            ctx.Check(!delayed.Visible, $"RESET_TIME 0.5 applies the RESET_STATE once the half second has run");
            ctx.Check(hold.Visible, $"a negative RESET_TIME applies no RESET_STATE, the last pose stands");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }
    }

    [Suite("anim-template-copy-removed",
        "a library copy a mission call places in the world leaves it when its definition ends, "
        + "as the original deletes the template root, and a second call puts the same copy back; "
        + "only the definition whose start added a root removes it, not another one running on it")]
    internal static void TemplateCopyRemoved(TestContext ctx)
    {
        var stage = new Node3D { Name = "CopyStage" };
        stage.AddChild(new Node3D { Name = "site", Position = new Vector3(10f, 0f, 0f) });
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        Node3D? copy = null;
        int built = 0;
        runtime.ResolveLibraryRoot = (name, _, _) =>
        {
            if (copy == null)
            {
                copy = new Node3D { Name = name };
                stage.AddChild(copy);
                runtime.IndexPooledCopy(copy);
                built++;
            }

            return copy;
        };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[] { DropDef(), ChuteDef() }));
            runtime.PlayMissionTrigger("drop");
            ctx.Check(copy != null && copy.Visible, $"the call builds the chute copy and the callee shows it built={built}");
            if (copy == null)
            {
                return;
            }

            ctx.Check(copy.GlobalPosition.DistanceTo(new Vector3(10f, 0f, 0f)) < 0.01f,
                $"at the site the call names, {copy.GlobalPosition}");
            Run(runtime, 0.5f);
            ctx.Check(runtime.ClockOf("chute_fall") == null, $"the callee runs to its end");
            ctx.Check(!copy.Visible && copy.GetParent() == stage,
                $"and its copy leaves the world with it rather than standing in its last pose");
            runtime.PlayMissionTrigger("drop");
            ctx.Check(copy.Visible && built == 1, $"a second call starts the same copy and puts it back built={built}");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }

        CopyOwnership(ctx);
    }

    // Only the definition whose start put the root in the world removes it (FUN_004ed600 sets
    // 0x100 on that record alone). A second definition on the same root ending first leaves it.
    private static void CopyOwnership(TestContext ctx)
    {
        var world = new Node3D { Name = "OwnershipWorld" };
        var root = new Node3D { Name = "piratefighter" };
        world.AddChild(root);
        ctx.Host.AddChild(world);
        try
        {
            var ends = new DefinitionEnds(() => world, (_, _) => { });
            var flight = new AnimDefinition { Name = "piratefighter", AnimName = "flight_leg" };
            var blink = new AnimDefinition { Name = "piratefighter", AnimName = "lights_blink" };
            ends.Mark(root);
            ends.Started(flight, root);
            ends.Started(blink, root);
            ends.Ended(blink, root);
            ctx.Check(root.Visible, $"a definition that found the root already in the world leaves it there as it ends");
            ends.Ended(flight, root);
            ctx.Check(!root.Visible, $"the definition whose start added it removes it as it ends");
            ends.Started(blink, root);
            ctx.Check(root.Visible, $"the next start on the removed root adds it back");
            ends.Ended(flight, root);
            ctx.Check(root.Visible, $"and owns it: the earlier owner's end no longer removes it");
            ends.Ended(blink, root);
            ctx.Check(!root.Visible, $"its own end does");
        }
        finally
        {
            world.Free();
        }
    }

    private static void Run(AnimRuntime runtime, float seconds)
    {
        for (float t = 0f; t < seconds; t += Tick)
        {
            runtime.Advance(Tick);
        }
    }

    private static Node3D Lamp(Node3D stage, string name)
    {
        var lamp = new Node3D { Name = name };
        var bulb = new Node3D { Name = "bulb", Visible = false };
        lamp.AddChild(bulb);
        stage.AddChild(lamp);
        return bulb;
    }

    // Switches its bulb on and holds 0.2 s; its RESET_STATE switches the bulb off.
    private static AnimDefinition LampDef(string name, float resetTime)
    {
        var def = new AnimDefinition { Name = name, AnimName = name, ResetTime = resetTime };
        var seq = new AnimSequence();
        seq.Events.Add(Event("ObjectActiveState", new() { ["node"] = "bulb", ["state"] = true }));
        seq.Events.Add(Event("ObjectActiveState", new() { ["node"] = "bulb", ["state"] = true }, at: 0.2f));
        def.Sequences.Add(seq);
        def.ResetState = new AnimSequence();
        def.ResetState.Events.Add(Event("ObjectActiveState", new() { ["node"] = "bulb", ["state"] = false }));
        return def;
    }

    private static AnimDefinition DropDef()
    {
        var def = new AnimDefinition { Name = "site", AnimName = "drop" };
        var seq = new AnimSequence();
        seq.Events.Add(Event("CallAnimation", new()
        {
            ["name"] = "chute_fall",
            ["parameters"] = new Dictionary<string, object?>
            {
                ["AtNode"] = new Dictionary<string, object?>
                {
                    ["node"] = "site",
                    ["position"] = new Dictionary<string, object?> { ["x"] = 0.0, ["y"] = 0.0, ["z"] = 0.0 },
                },
            },
        }));
        def.Sequences.Add(seq);
        return def;
    }

    // Anchored on the library root `chute`, RESET_TIME -1 like every shipped chute leg.
    private static AnimDefinition ChuteDef()
    {
        var def = new AnimDefinition { Name = "chute", AnimName = "chute_fall" };
        var seq = new AnimSequence();
        seq.Events.Add(Event("ObjectActiveState", new() { ["node"] = "chute", ["state"] = true }));
        seq.Events.Add(Event("ObjectActiveState", new() { ["node"] = "chute", ["state"] = true }, at: 0.3f));
        def.Sequences.Add(seq);
        return def;
    }

    private static AnimEvent Event(string kind, Dictionary<string, object?> data, float? at = null) => new()
    {
        Kind = kind,
        Data = new AnimData(data),
        StartOffset = at != null ? "Animation" : null,
        StartTime = at ?? 0f,
    };
}
