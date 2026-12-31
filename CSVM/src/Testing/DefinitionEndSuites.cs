using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using Godot;

namespace CSVM.Testing;

/// <summary>What a definition does when it ends, over constructed definitions on a bare stage. A
/// refused wake leaves a running one to reach its end. Decode: docs/org/sequences.md,
/// "What a definition does when it ends" and "The restart refusal".</summary>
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

    [Suite("anim-bomb-drop",
        "a bomb definition of CM02's shape: the six-number AT_NODE call launches it along its site's nose, "
        + "its untimed-fall body and its nose-down tween drive one node together, its DETONATE_WEAPON reaches "
        + "the sink at the node's live position, and its copy counts as airborne until it ends")]
    internal static void BombDrop(TestContext ctx)
    {
        var stage = new Node3D { Name = "BombStage" };
        // Nose along -X: a quarter turn to the left of the world's -Z.
        stage.AddChild(new Node3D { Name = "site", Position = new Vector3(0f, 500f, 0f), RotationDegrees = new Vector3(0f, 90f, 0f) });
        var copy = new Node3D { Name = "bomb" };
        var body = new Node3D { Name = "bombbody" };
        copy.AddChild(body);
        stage.AddChild(copy);
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        runtime.ResolveLibraryRoot = (_, _, _) => copy;
        var bursts = new List<(string Weapon, Vector3 At)>();
        runtime.DetonateWeaponSink = (weapon, at) => bursts.Add((weapon, at));
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var drop = DropDef("bomb_fall", turned: true);
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[] { drop, BombDef() }));
            runtime.PlayMissionTrigger("drop");
            Run(runtime, 1f);
            var at = body.GlobalPosition;
            ctx.Check(at.X < -70f && Mathf.Abs(at.Z) < 1f, $"the bomb flies along its site's nose, {at}");
            ctx.Check(at.Y is < 497f and > 490f, $"and falls under its tween, {at}");
            float pitch = Mathf.RadToDeg(body.Rotation.X);
            ctx.Check(pitch is < -15f and > -50f, $"while the tween turns its nose down, {pitch:0.0} deg after 1 s of a 90 deg / 3 s turn");
            ctx.Check(runtime.Motions.AirborneUnder(copy), $"its copy is in the air, so a second drop takes another");
            Run(runtime, 0.6f);
            ctx.Check(bursts.Count == 1 && bursts[0].Weapon == "wep_25" && bursts[0].At.X < at.X && bursts[0].At.Y < at.Y,
                $"DETONATE_WEAPON reaches the sink once, where the bomb is by then ({bursts.Count})");
            Run(runtime, 2f);
            ctx.Check(!runtime.Motions.AirborneUnder(copy), $"the copy is free again once the fall is over");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }
    }

    [Suite("anim-end-teardown",
        "a definition that runs out switches off the light, puffer and looping sound it started and "
        + "stops its LOCAL_NAME callee, leaving a plain callee running, as the original's teardown does; "
        + "a caller held open on a waited call ends once that callee ends, though a LOCAL_NAME callee "
        + "still runs; a teardown owed past RESET_TIME still stops the sound of an anchor freed meanwhile; "
        + "a stop switches off only the stopped definition's own light, not another's at the same anchor, "
        + "and ambient off keeps the lights of the definition it keeps playing on a shared anchor, held open "
        + "on a waited callee or sharing a light's name with a torn-down definition; "
        + "and on a runtime without the whole end (effects, crash rig) a definition that runs out still stops its LOCAL_NAME callee, "
        + "keeping a pooled copy shown and its emitter for the next play, tearing an input-governed callee's light and motion down, "
        + "and retiring a callee held open on its waited call; an input-governed finish there clears every light on its pooled copy")]
    internal static void EndTeardown(TestContext ctx)
    {
        var stage = new Node3D { Name = "EndTeardownStage" };
        stage.AddChild(new Node3D { Name = "lamp" });
        var doomed = new Node3D { Name = "doomed" };
        stage.AddChild(doomed);
        var sounds = new WorldSounds(new Dictionary<string, SoundDef>
        {
            ["lamp_snd"] = new SoundDef { Name = "lamp_snd", WavName = "lamp_snd", Looped = true },
            ["doomed_snd"] = new SoundDef { Name = "doomed_snd", WavName = "doomed_snd", Looped = true },
        })
        {
            Name = "EndTeardownSounds",
            Loader = (_, _) => new AudioStreamWav(),
        };
        var emitters = new CountingEmitterFactory();
        var runtime = new AnimRuntime
        {
            AutoStart = false,
            ManualAdvance = true,
            EndsDefinitions = true,
            Sounds = sounds,
            EmitterFactory = emitters,
        };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(sounds);
        ctx.Host.AddChild(runtime);
        try
        {
            var doomedDef = ShowDef("doomed_show", "doomed", "doomed_local", "doomed_plain");
            doomedDef.ResetTime = 0.2f;
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[]
            {
                ShowDef("lamp_show", "lamp", "lamp_local", "lamp_plain"),
                Long("lamp_local", "lamp"), Long("lamp_plain", "lamp"),
                HeldDef(), Long("held_local", "lamp"), Long("held_wait", "lamp", 0.4f),
                doomedDef, Long("doomed_local", "lamp"), Long("doomed_plain", "lamp"),
            }));
            var ended = new List<string>();
            runtime.OnInstanceFinished += (def, _) => ended.Add(def.AnimName ?? "");
            bool Lit(string anchor) => runtime.LightSnapshot().Any(l => l.Name == $"{anchor}_light" && l.Active);
            bool Smoking(string anchor) => emitters.Built.Any(e => e.Key == $"{anchor}_smoke" && e.Sustaining);

            runtime.Play("lamp_show");
            runtime.Play("held_show");
            runtime.Play("doomed_show");
            Run(runtime, 0.1f);
            ctx.Check(Lit("lamp") && Smoking("lamp") && sounds.AnyActive("lamp_snd") && runtime.AnimStateOf("lamp_local") == 2,
                $"CONTROL: the running definition has its light, puffer, looping sound and callee on");

            Run(runtime, 0.25f);

            // Ended at 0.3 s, its 0.2 s RESET_TIME owes the teardown; the anchor goes before it.
            ctx.Check(ended.Contains("doomed_show") && sounds.AnyActive("doomed_snd"),
                $"CONTROL: a RESET_TIME 0.2 definition has ended and its sound plays on until the reset");
            doomed.Free();
            Run(runtime, 0.25f);
            ctx.Check(runtime.ClockOf("lamp_show") == null, $"the near definition has run out");
            ctx.Check(!Lit("lamp") && !Smoking("lamp") && !sounds.AnyActive("lamp_snd"), $"its end switched its light, its puffer and its sound off");
            ctx.Check(runtime.AnimStateOf("lamp_local") != 2, $"its end stopped its LOCAL_NAME callee");
            ctx.Same(2, runtime.AnimStateOf("lamp_plain"), $"a callee with no LOCAL_NAME runs on past its caller's end");
            ctx.Check(ended.Contains("held_show") && runtime.AnimStateOf("held_local") != 2,
                $"a caller held open on its waited call ends once that callee ends, though its LOCAL_NAME callee still ran, and stops that callee");
            ctx.Check(!sounds.AnyActive("doomed_snd"),
                $"its owed teardown runs on the anchor freed meanwhile and stops its looping sound");
        }
        finally
        {
            runtime.Free();
            sounds.Free();
            stage.Free();
        }

        StopKeepsOthersLights(ctx);
        PooledEndStopsCallees(ctx);
    }

    [Suite("anim-wake-running",
        "a WAKE_ANIM onto a definition that is still running starts nothing, leaves its clock and pose "
        + "where they stand and applies no RESET_STATE, as the original's start gate refuses it; once "
        + "the definition has ended the next wake starts it again; a caller held open on its waited "
        + "callee is refused too, and ends once, with its own teardown, when that callee ends")]
    internal static void WakeRunning(TestContext ctx)
    {
        var stage = new Node3D { Name = "WakeRunningStage" };
        var bulb = Lamp(stage, "lamp_ride");
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var def = LampDef("lamp_ride", -1f);
            def.Sequences[0].Events[1].StartTime = 1f;
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[] { def }));
            ctx.Same(1, runtime.PlayMissionTrigger("lamp_ride").Count, $"the first wake starts the definition");
            Run(runtime, 0.5f);
            float before = runtime.ClockOf("lamp_ride") ?? -1f;
            ctx.Same(0, runtime.PlayMissionTrigger("lamp_ride").Count, $"a second wake while it runs starts nothing");
            float after = runtime.ClockOf("lamp_ride") ?? -1f;
            ctx.Check(before > 0.4f && after == before, $"and leaves its clock where it stood, {before:0.000} s -> {after:0.000} s");
            ctx.Check(bulb.Visible, $"and applies no RESET_STATE, so the bulb stays on");
            Run(runtime, 0.7f);
            ctx.Check(runtime.ClockOf("lamp_ride") == null, $"the first run ends at its 1 s event, not 1 s after the refused wake");
            ctx.Same(1, runtime.PlayMissionTrigger("lamp_ride").Count, $"a wake after the end starts it again");
            ctx.Check(runtime.ClockOf("lamp_ride") is < 0.01f, $"from its start");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }

        WakeHeldOpen(ctx);
    }

    // A caller held open on its waited callee still runs to the start gate. Its waited event leaves
    // its slot in state 1 (004eba08), so the end walk never reaches FUN_004ebbb0.
    private static void WakeHeldOpen(TestContext ctx)
    {
        var stage = new Node3D { Name = "WakeHeldStage" };
        stage.AddChild(new Node3D { Name = "lamp_held" });
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var caller = new AnimDefinition { Name = "lamp_held", AnimName = "held_ride" };
            var seq = new AnimSequence();
            seq.Events.Add(Event("LightState", new()
            {
                ["name"] = "lamp_held_light",
                ["active_state"] = true,
                ["range"] = new Dictionary<string, object?> { ["min"] = 1.0, ["max"] = 20.0 },
            }));
            var wait = Event("CallAnimation", new() { ["name"] = "held_ride_wait" });
            wait.WaitsForCompletion = true;
            seq.Events.Add(wait);
            caller.Sequences.Add(seq);
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[] { caller, Long("held_ride_wait", "lamp_held", 0.4f) }));
            bool Lit() => runtime.LightSnapshot().Any(l => l.Name == "lamp_held_light" && l.Active);

            ctx.Same(1, runtime.PlayMissionTrigger("held_ride").Count, $"the first wake starts the caller");
            Run(runtime, 0.1f);
            ctx.Check(runtime.ClockOf("held_ride") == null && runtime.AnimStateOf("held_ride_wait") == 2 && Lit(),
                $"CONTROL: the caller has run its events and is held open on its waited callee, its light on");
            ctx.Same(0, runtime.PlayMissionTrigger("held_ride").Count, $"a wake onto the held caller starts nothing");
            Run(runtime, 0.5f);
            ctx.Check(runtime.AnimStateOf("held_ride_wait") != 2 && !Lit(),
                $"once the callee ends the caller ends with its own teardown, its light off");
            ctx.Same(1, runtime.PlayMissionTrigger("held_ride").Count, $"a wake after that end starts it again");
            Run(runtime, 0.1f);
            ctx.Check(Lit(), $"and no stale end of the first run switches the new run's light off");
            Run(runtime, 0.5f);
            ctx.Check(!Lit(), $"the second run ends once with its own teardown");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }
    }

    // FUN_004eba60 walks the stopped definition's own light table. A light another definition
    // declared on the same anchor stays on, as on C1B/M03's freighter.
    private static void StopKeepsOthersLights(TestContext ctx)
    {
        var stage = new Node3D { Name = "SharedAnchorStage" };
        stage.AddChild(new Node3D { Name = "ship" });
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[] { LitLong("ship_lite", "ship"), LitLong("ship_wave", "ship") }));
            runtime.Play("ship_lite");
            runtime.Play("ship_wave");
            Run(runtime, 0.1f);
            bool Lit(string name) => runtime.LightSnapshot().Any(l => l.Name == name && l.Active);
            ctx.Check(Lit("ship_lite_light") && Lit("ship_wave_light"), $"CONTROL: both definitions on the one anchor have their light on");
            runtime.Stop("ship_wave");
            Run(runtime, 0.1f);
            ctx.Check(!Lit("ship_wave_light"), $"the stop switched the stopped definition's own light off");
            ctx.Check(Lit("ship_lite_light"), $"and left the light the other definition on that anchor declared on");

            runtime.StartAmbient();
            runtime.Play("ship_wave");
            Run(runtime, 0.1f);
            ctx.Check(Lit("ship_wave_light"), $"CONTROL: the replayed definition has its light on again");
            runtime.StopAmbient("ship_lite");
            Run(runtime, 0.1f);
            ctx.Check(!Lit("ship_wave_light"), $"ambient off forgot the torn-down definition's light");
            ctx.Check(Lit("ship_lite_light"), $"and kept the light of the definition it keeps playing on that anchor");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }

        AmbientOffKeepsHeldAndSameNameLights(ctx);
    }

    // Ambient off keeps the kept definition's lights while it is held open on a waited callee.
    // It keeps them too when a torn-down definition there declares a light of the same name.
    private static void AmbientOffKeepsHeldAndSameNameLights(TestContext ctx)
    {
        var stage = new Node3D { Name = "AmbientOffStage" };
        stage.AddChild(new Node3D { Name = "ship" });
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var held = new AnimDefinition { Name = "ship", AnimName = "ship_held" };
            var seq = new AnimSequence();
            seq.Events.Add(Event("LightState", new()
            {
                ["name"] = "ship_held_light",
                ["active_state"] = true,
                ["range"] = new Dictionary<string, object?> { ["min"] = 1.0, ["max"] = 20.0 },
            }));
            var wait = Event("CallAnimation", new() { ["name"] = "ship_wait" });
            wait.WaitsForCompletion = true;
            seq.Events.Add(wait);
            held.Sequences.Add(seq);
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[]
            {
                held, Long("ship_wait", "ship"), LitLong("ship_wave", "ship"),
                LitLong("ship_lite", "ship", "ship_light"), LitLong("ship_twin", "ship", "ship_light"),
            }));
            bool Lit(string name) => runtime.LightSnapshot().Any(l => l.Name == name && l.Active);

            runtime.StartAmbient();
            runtime.Play("ship_held");
            runtime.Play("ship_wave");
            Run(runtime, 0.1f);
            ctx.Check(runtime.ClockOf("ship_held") == null && Lit("ship_held_light") && Lit("ship_wave_light"),
                $"CONTROL: the kept definition is held open on its waited callee with its light on, beside another lit definition");
            // Read before the next tick: the torn-down callee then lets the held caller end.
            runtime.StopAmbient("ship_held");
            ctx.Check(!Lit("ship_wave_light") && Lit("ship_held_light"),
                $"ambient off forgot the torn-down light and kept the held-open kept definition's light");

            runtime.StartAmbient();
            runtime.Play("ship_lite");
            runtime.Play("ship_twin");
            Run(runtime, 0.1f);
            ctx.Check(Lit("ship_light"), $"CONTROL: two definitions on the anchor have the light of one name on");
            runtime.StopAmbient("ship_lite");
            Run(runtime, 0.1f);
            ctx.Check(runtime.ClockOf("ship_twin") == null && Lit("ship_light"),
                $"ambient off tore the twin down and kept the light of that name, which the kept definition owns too");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }
    }

    // A runtime without EndsDefinitions takes no RESET_TIME or root removal. Its definitions still
    // stop their LOCAL_NAME callees as they run out, as a death stops its firetrails. Both callees
    // run on a pooled copy: a site's first call runs on the site, so a throwaway call takes it.
    private static void PooledEndStopsCallees(TestContext ctx)
    {
        var stage = new Node3D { Name = "PooledEndStage" };
        var wreck = new Node3D { Name = "wreck" };
        var site = new Node3D { Name = "site" };
        wreck.AddChild(site);
        stage.AddChild(wreck);
        for (int slot = 0; slot < 2; slot++)
        {
            var pool = new Node3D { Name = $"pool{slot}" };
            pool.SetMeta(AnimRuntime.PoolSlotMeta, slot);
            foreach (var root in new[] { "trail", "glow" })
            {
                var copy = new Node3D { Name = root, Visible = false };
                copy.AddChild(new Node3D { Name = $"{root}_part" });
                pool.AddChild(copy);
            }

            stage.AddChild(pool);
        }

        var emitters = new CountingEmitterFactory();
        var runtime = AnimRuntime.ForCrashRig(AnimRuntime.NewTemplateStage(pooled: true, shown: true, placesCalled: true), 1, emitters, false);
        runtime.ManualAdvance = true;
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var trail = Long("wreck_trail", "trail");
            trail.Sequences[0].Events.Insert(0, Event("PufferState", new() { ["name"] = "wreck_trail_smoke", ["active_state"] = 1.0, ["at_node"] = "trail_part" }));
            trail.Sequences[0].Events.Insert(1, Slide("trail_part", 1f));
            var death = ShowDef("wreck_death", "wreck", "wreck_trail", "wreck_plain");
            var calls = death.Sequences[0].Events;
            calls.Insert(0, Call("trail_first", "site", local: false));
            calls[calls.FindIndex(e => e.Data.Str("name") == "wreck_trail")] = Call("wreck_trail", "site", local: true);
            calls.Insert(0, Call("glow_first", "site", local: false));
            calls.InsertRange(calls.Count - 1, new[] { Call("wreck_glow", "site", local: true), Call("wreck_held", null, local: true) });
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[]
            {
                death, trail, Long("wreck_plain", "wreck"), Long("trail_first", "trail", 0.05f),
                Long("glow_first", "glow", 0.05f), GlowDef(), Waiter("wreck_held", "wreck_held_local", "wreck_held_wait", 0.05f),
                Long("wreck_held_local", "wreck"), Long("wreck_held_wait", "wreck", 2f),
            }));
            // As the session's crash rig does: a pooled copy's emitters are built before anything plays.
            runtime.PrewarmEmitters();
            var trailCopy = stage.GetNode<Node3D>("pool1/trail");
            var glowCopy = stage.GetNode<Node3D>("pool1/glow");
            CountingEmitter? Emitter(string key) => emitters.Built.LastOrDefault(e => e.Key == key);
            bool Trailing() => Emitter("wreck_trail_smoke")?.Sustaining == true;
            bool Lit(string name) => runtime.LightSnapshot().Any(l => l.Name == name && l.Active);
            runtime.Play("wreck_death");
            Run(runtime, 0.1f);
            ctx.Check(runtime.AnimStateOf("wreck_trail") == 2 && Trailing() && trailCopy.Visible,
                $"CONTROL: the death's LOCAL_NAME callee runs on its pooled copy and trails, copy shown={trailCopy.Visible}");
            ctx.Check(runtime.AnimStateOf("wreck_glow") == 2 && Lit("glow_light") && glowCopy.Visible && Emitter("glow_smoke")?.Sustaining == true,
                $"CONTROL: the input-governed LOCAL_NAME callee runs on its copy, lit, moving and emitting");
            ctx.Check(runtime.AnimStateOf("wreck_held_local") == 2 && runtime.AnimStateOf("wreck_held_wait") == 2 && runtime.ClockOf("wreck_held") == null,
                $"CONTROL: the LOCAL_NAME callee that ran out is held open on its waited call, its own LOCAL_NAME callee running");
            Run(runtime, 0.4f);
            ctx.Check(runtime.ClockOf("wreck_death") == null, $"the death has run out");
            ctx.Check(runtime.AnimStateOf("wreck_trail") != 2 && !Trailing(), $"its end stopped its LOCAL_NAME callee and ended the trail's emission");
            ctx.Same(2, runtime.AnimStateOf("wreck_plain"), $"a callee with no LOCAL_NAME runs on");
            ctx.Check(trailCopy.Visible, $"the retired trail's copy stays shown while its motion runs");
            ctx.Check(!Lit("glow_light"), $"the retired input-governed callee's light is off");
            ctx.Check(!glowCopy.Visible, $"its motion was torn down, so its copy hides at once");
            ctx.Check(Emitter("glow_smoke")?.Sustaining == false, $"and its emission ended");
            ctx.Check(runtime.AnimStateOf("wreck_held_local") != 2,
                $"the held-open callee was retired too, and stopped its own LOCAL_NAME callee");
            Run(runtime, 1f);
            ctx.Check(!trailCopy.Visible, $"the trail's copy hides once its motion is done");
            int Count(string key) => emitters.Built.Count(e => e.Key == key);
            var (trails, glows) = (Count("wreck_trail_smoke"), Count("glow_smoke"));
            runtime.Play("wreck_death");
            Run(runtime, 0.1f);
            // A forgotten entry would make the second death build a new emitter.
            ctx.Check(Trailing() && Count("wreck_trail_smoke") == trails,
                $"a second death revives the same trail emitter rather than building another, built={trails}");
            ctx.Check(Emitter("glow_smoke")?.Sustaining == true && Count("glow_smoke") == glows,
                $"and the input-governed callee's emitter, kept through its teardown, built={glows}");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }

        PooledGovernedFinishClearsCopy(ctx, lampLive: false);
        PooledGovernedFinishClearsCopy(ctx, lampLive: true);
        HeldCallersSettleTogether(ctx);
        StopReachesHeldCallee(ctx);
    }

    // An input-governed effect ending on its pooled copy switches off a light an ended callee left
    // there, as the TTL sweep and the checkout do. A still-live callee keeps its light.
    private static void PooledGovernedFinishClearsCopy(TestContext ctx, bool lampLive)
    {
        var stage = new Node3D { Name = "GovernedFinishStage" };
        var site = new Node3D { Name = "site" };
        stage.AddChild(site);
        var pool = new Node3D { Name = "pool0" };
        pool.SetMeta(AnimRuntime.PoolSlotMeta, 0);
        pool.AddChild(new Node3D { Name = "beacon", Visible = false });
        stage.AddChild(pool);
        var emitters = new CountingEmitterFactory();
        var runtime = AnimRuntime.ForEffects(AnimRuntime.NewTemplateStage(pooled: true, shown: true, placesCalled: true),
            1, emitters, false, 32f, () => Vector3.Zero);
        runtime.ManualAdvance = true;
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var glow = Long("beacon_glow", "beacon", 0.2f);
            glow.Sequences[0].Events.InsertRange(0, new[]
            {
                InputGate(), Event("Endif", new()), Event("CallAnimation", new() { ["name"] = "beacon_lamp" }),
                Event("PufferState", new() { ["name"] = "beacon_smoke", ["active_state"] = 1.0 }),
            });
            var lamp = LitLong("beacon_lamp", "beacon");
            lamp.Sequences[0].Events[^1].StartTime = lampLive ? 60f : 0.05f;
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[] { glow, lamp }));
            bool Lit() => runtime.LightSnapshot().Any(l => l.Name == "beacon_lamp_light" && l.Active);
            int Smokes() => emitters.Built.Count(e => e.Key == "beacon_smoke");
            runtime.PlayEffectAt("beacon_glow", Vector3.Zero, inputNode: site);
            Run(runtime, 0.1f);
            ctx.Check(runtime.AnimStateOf("beacon_glow") == 2 && Lit() && (runtime.AnimStateOf("beacon_lamp") == 2) == lampLive,
                $"CONTROL: the input-governed effect runs on its copy and the callee it made lit a light there, callee live={lampLive}");
            Run(runtime, 0.3f);
            if (lampLive)
            {
                ctx.Check(runtime.ClockOf("beacon_glow") == null && Lit(),
                    $"its finish leaves the light of a callee still live on its pooled copy");
                return;
            }

            ctx.Check(runtime.ClockOf("beacon_glow") == null && !Lit(),
                $"its finish switched off the light an ended callee left on its pooled copy");
            int built = Smokes();
            runtime.PlayEffectAt("beacon_glow", Vector3.Zero, inputNode: site);
            Run(runtime, 0.1f);
            ctx.Check(Smokes() == built && emitters.Built.LastOrDefault(e => e.Key == "beacon_smoke")?.Sustaining == true,
                $"its own run-out kept its emitter, which the next play revives, built={built}");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }
    }

    // B, a LOCAL_NAME callee of A, is held open on C; A is then held open on D. D's end settles A,
    // whose end retires B out of the held list in the middle of the settle walk.
    private static void HeldCallersSettleTogether(TestContext ctx)
    {
        var stage = new Node3D { Name = "HeldSettleStage" };
        stage.AddChild(new Node3D { Name = "wreck" });
        var runtime = AnimRuntime.ForCrashRig(AnimRuntime.NewTemplateStage(placesCalled: true), 1, new CountingEmitterFactory(), false);
        runtime.ManualAdvance = true;
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[]
            {
                Waiter("held_a", "held_b", "held_d", 0.1f), Waiter("held_b", "held_e", "held_c", 0.05f),
                Long("held_c", "wreck", 2f), Long("held_d", "wreck", 0.3f), Long("held_e", "wreck"),
            }));
            runtime.Play("held_a");
            Run(runtime, 0.2f);
            ctx.Check(runtime.ClockOf("held_a") == null && runtime.ClockOf("held_b") == null && runtime.AnimStateOf("held_e") == 2,
                $"CONTROL: both callers are held open on their waited calls, B's LOCAL_NAME callee running");
            Run(runtime, 0.3f);
            ctx.Check(runtime.AnimStateOf("held_d") != 2 && runtime.AnimStateOf("held_e") != 2,
                $"D's end settles A, whose end retires the held B and stops B's LOCAL_NAME callee");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }
    }

    // A tearing-down stop of a caller reaches its LOCAL_NAME callee held open on its waited call.
    private static void StopReachesHeldCallee(TestContext ctx)
    {
        var stage = new Node3D { Name = "StopHeldStage" };
        stage.AddChild(new Node3D { Name = "wreck" });
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, SoundHandledElsewhere = true, EndsDefinitions = true };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var caller = Long("stop_x", "wreck");
            caller.Sequences[0].Events.Insert(0, Call("stop_y", null, local: true));
            runtime.Bind(stage, AnimProgram.FromDefinitions(new[]
            {
                caller, Waiter("stop_y", "stop_z", "stop_w", 0.05f), Long("stop_z", "wreck"), Long("stop_w", "wreck", 2f),
            }));
            runtime.Play("stop_x");
            Run(runtime, 0.1f);
            ctx.Check(runtime.ClockOf("stop_y") == null && runtime.AnimStateOf("stop_z") == 2,
                $"CONTROL: the callee is held open on its waited call, its own LOCAL_NAME callee running");
            runtime.Stop("stop_x");
            ctx.Check(runtime.AnimStateOf("stop_z") != 2, $"the caller's stop ends the held callee and stops its LOCAL_NAME callee");
        }
        finally
        {
            runtime.Free();
            stage.Free();
        }
    }

    // Makes a LOCAL_NAME call at once, then a waited call later as its last event, so its own caller
    // records it while it is live.
    private static AnimDefinition Waiter(string name, string local, string waited, float waitAt)
    {
        var def = new AnimDefinition { Name = "wreck", AnimName = name };
        var seq = new AnimSequence();
        seq.Events.Add(Call(local, null, local: true));
        var wait = Call(waited, null, local: false);
        wait.WaitsForCompletion = true;
        (wait.StartOffset, wait.StartTime) = ("Animation", waitAt);
        seq.Events.Add(wait);
        def.Sequences.Add(seq);
        return def;
    }

    // Loops on its INPUT_NODE, with a light, a puffer and a motion on its own copy.
    private static AnimDefinition GlowDef()
    {
        var def = Long("wreck_glow", "glow");
        def.Sequences[0].Events.InsertRange(0, new[]
        {
            InputGate(), Event("Endif", new()),
            Event("LightState", new()
            {
                ["name"] = "glow_light",
                ["active_state"] = true,
                ["range"] = new Dictionary<string, object?> { ["min"] = 1.0, ["max"] = 20.0 },
            }),
            Event("PufferState", new() { ["name"] = "glow_smoke", ["active_state"] = 1.0 }),
            Slide("glow_part", 60f),
        });
        return def;
    }

    // NODE_ACTIVE on the INPUT_NODE sentinel, what makes a definition input-governed.
    private static AnimEvent InputGate() =>
        Event("If", new() { ["condition"] = new Dictionary<string, object?> { ["NodeActive"] = 4294967295.0 } });

    private static AnimEvent Slide(string node, float seconds) => Event("ObjectMotionFromTo", new()
    {
        ["node"] = node,
        ["run_time"] = (double)seconds,
        ["translate"] = new Dictionary<string, object?>
        {
            ["from"] = new Dictionary<string, object?> { ["x"] = 0.0, ["y"] = 0.0, ["z"] = 0.0 },
            ["to"] = new Dictionary<string, object?> { ["x"] = 0.0, ["y"] = 5.0, ["z"] = 0.0 },
        },
    });

    private static AnimEvent Call(string name, string? atNode, bool local)
    {
        var data = new Dictionary<string, object?> { ["name"] = name };
        if (atNode != null)
        {
            data["parameters"] = new Dictionary<string, object?>
            {
                ["AtNode"] = new Dictionary<string, object?>
                {
                    ["node"] = atNode,
                    ["position"] = new Dictionary<string, object?> { ["x"] = 0.0, ["y"] = 0.0, ["z"] = 0.0 },
                },
            };
        }

        var ev = Event("CallAnimation", data);
        ev.StopsWithCaller = local;
        return ev;
    }

    // Declares a light on the anchor, its own unless named, and runs for a minute.
    private static AnimDefinition LitLong(string name, string anchor, string? light = null)
    {
        var def = Long(name, anchor);
        def.Sequences[0].Events.Insert(0, Event("LightState", new()
        {
            ["name"] = light ?? $"{name}_light",
            ["active_state"] = true,
            ["range"] = new Dictionary<string, object?> { ["min"] = 1.0, ["max"] = 20.0 },
        }));
        return def;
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

    // Starts a light, a puffer, a looping sound and two calls, and ends 0.3 s in.
    private static AnimDefinition ShowDef(string name, string anchor, string localCallee, string plainCallee)
    {
        var def = new AnimDefinition { Name = anchor, AnimName = name };
        var seq = new AnimSequence();
        seq.Events.Add(Event("LightState", new()
        {
            ["name"] = $"{anchor}_light",
            ["active_state"] = true,
            ["range"] = new Dictionary<string, object?> { ["min"] = 1.0, ["max"] = 20.0 },
        }));
        seq.Events.Add(Event("PufferState", new() { ["name"] = $"{anchor}_smoke", ["active_state"] = 1.0 }));
        seq.Events.Add(Event("SoundNode", new() { ["name"] = $"{anchor}_snd", ["active_state"] = true }));
        var local = Event("CallAnimation", new() { ["name"] = localCallee });
        local.StopsWithCaller = true;
        seq.Events.Add(local);
        seq.Events.Add(Event("CallAnimation", new() { ["name"] = plainCallee }));
        seq.Events.Add(Event("ObjectActiveState", new() { ["node"] = anchor, ["state"] = true }, at: 0.3f));
        def.Sequences.Add(seq);
        return def;
    }

    // Makes a LOCAL_NAME call to a long callee, then waits on a short one as its last event.
    private static AnimDefinition HeldDef()
    {
        var def = new AnimDefinition { Name = "lamp", AnimName = "held_show" };
        var seq = new AnimSequence();
        var local = Event("CallAnimation", new() { ["name"] = "held_local" });
        local.StopsWithCaller = true;
        seq.Events.Add(local);
        var wait = Event("CallAnimation", new() { ["name"] = "held_wait" });
        wait.WaitsForCompletion = true;
        seq.Events.Add(wait);
        def.Sequences.Add(seq);
        return def;
    }

    // Runs for a minute by default, standing in for a looping callee.
    private static AnimDefinition Long(string name, string anchor, float seconds = 60f)
    {
        var def = new AnimDefinition { Name = anchor, AnimName = name };
        var seq = new AnimSequence();
        seq.Events.Add(Event("ObjectActiveState", new() { ["node"] = anchor, ["state"] = true }, at: seconds));
        def.Sequences.Add(seq);
        return def;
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

    private static Dictionary<string, object?> Vec(double x, double y, double z) => new() { ["x"] = x, ["y"] = y, ["z"] = z };

    // CM02's bomb_away cut to its flight: a ballistic body and a rotate tween on one node.
    private static AnimDefinition BombDef()
    {
        var def = new AnimDefinition { Name = "bomb", AnimName = "bomb_fall" };
        var fall = new AnimSequence { Name = "pushforward" };
        fall.Events.Add(Event("ObjectMotion", new()
        {
            ["node"] = "bombbody",
            ["gravity"] = new Dictionary<string, object?> { ["value"] = -9.8 },
            ["translation"] = new Dictionary<string, object?> { ["initial"] = Vec(0, 0, -80), ["delta"] = Vec(0, 0, -1), ["rnd_xz"] = Vec(0, 0, 0) },
            ["run_time"] = 3.0,
        }));
        var turn = new AnimSequence { Name = "rotdown" };
        turn.Events.Add(Event("ObjectMotionFromTo", new()
        {
            ["name"] = "bombbody",
            ["run_time"] = 3.0,
            ["rotate"] = new Dictionary<string, object?> { ["from"] = Vec(0, 0, 0), ["to"] = Vec(-1.5707964, 0, 0) },
        }));
        var burst = new AnimSequence { Name = "burst" };
        burst.Events.Add(Event("DetonateWeapon", new()
        {
            ["weapon"] = "wep_25",
            ["at_node"] = new Dictionary<string, object?> { ["name"] = "bombbody", ["pos"] = Vec(0, 0, 0) },
        }, at: 1.5f));
        def.Sequences.AddRange(new[] { fall, turn, burst });
        return def;
    }

    private static AnimDefinition DropDef(string callee = "chute_fall", bool turned = false)
    {
        var def = new AnimDefinition { Name = "site", AnimName = "drop" };
        var seq = new AnimSequence();
        seq.Events.Add(Event("CallAnimation", new()
        {
            ["name"] = callee,
            ["parameters"] = new Dictionary<string, object?>
            {
                ["AtNode"] = new Dictionary<string, object?>
                {
                    ["node"] = "site",
                    ["position"] = Vec(0, 0, 0),
                    ["translate"] = turned ? Vec(0, 0, 0) : null,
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
