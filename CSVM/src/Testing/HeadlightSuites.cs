using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Extraction;
using CSVM.Flight;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Mech3.Vegetation;
using CSVM.Net;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The headlight from the control to the beam, on real <see cref="FlightController"/>s. A
/// headless run holds down no key and no pad button, so the suite supplies each frame's two device
/// sides. The seat's own reads and its own headlight step answer them. Each suite puts the
/// process-wide graphics mode and shadow quality back in a finally.</summary>
internal static class HeadlightSuites
{
    private const float StepDt = 1f / 60f;

    // Frames either side of TapHoldButton.PadHoldSeconds at 60 Hz (15 frames).
    private const int TapFrames = 6;
    private const int HoldFrames = 40;

    private const float SendInterval = 0.1f;
    private const float SpawnAltitudeM = 800f;

    // The vegetation pane's edge in pixels and its field of view, wider than the beam. The tolerance is the linear
    // difference two 8-bit pixels may show where their light agrees.
    private const int BeamPaneEdge = 96;
    private const float BeamPaneFov = 60f;
    private const float BeamTolerance = 0.012f;

    // Dark enough that the beam's full energy clips neither surface.
    private static readonly Color BeamAlbedo = new(0.1f, 0.1f, 0.1f);

    [Suite("headlight-switch",
        "the headlight on bare seats with no game data: a new seat's is off; under Original graphics "
        + "H moves the switch and nothing draws; under Enhanced the beam draws, G to Original hides it "
        + "and back to Enhanced shows it again; a tap of d-pad down cycles the view on release and "
        + "leaves the switch, a hold switches it once and cycles nothing; an AI seat's H does "
        + "nothing; two splitscreen seats each switch their own; the beam casts no shadow with "
        + "Shadow Quality Off and casts one at Ultra")]
    internal static void HeadlightSwitch(TestContext ctx)
    {
        bool enhanced = GraphicsMode.Enhanced;
        string shadows = ShadowQualitySetting.Word;
        var made = new List<FlightController>();
        try
        {
            var seat = Seat(0, true, made);
            ctx.Check(!seat.Headlight.On && !seat.Headlight.Lit && seat.Headlight.Light == null,
                $"a new seat's headlight is off and builds no light");

            GraphicsMode.Set(false);
            Press(seat, Key.H);
            ctx.Check(seat.Headlight.On && !seat.Headlight.Lit,
                $"under Original graphics H moves the switch and nothing draws (on={seat.Headlight.On}, lit={seat.Headlight.Lit})");

            GraphicsMode.Set(true);
            Idle(seat);
            ctx.Check(seat.Headlight.Lit && seat.Headlight.Light!.Position.Z < 0f,
                $"G to Enhanced draws the beam the switch left on, ahead of the origin (z={seat.Headlight.Light?.Position.Z})");
            GraphicsMode.Set(false);
            Idle(seat);
            ctx.Check(seat.Headlight.On && !seat.Headlight.Lit,
                $"…G back to Original hides it and keeps the switch on");
            GraphicsMode.Set(true);
            Idle(seat);
            ctx.Check(seat.Headlight.Lit, $"…and Enhanced shows it again");

            Press(seat, Key.H);
            ctx.Check(!seat.Headlight.On && !seat.Headlight.Lit, $"a second H switches it off");

            PadSplit(ctx, seat);
            Shadows(ctx, seat);

            var ai = Seat(1, false, made);
            Press(ai, Key.H);
            Hold(ai, HoldFrames);
            ctx.Check(!ai.Headlight.On && !ai.Headlight.Lit,
                $"an AI seat's H and held d-pad down switch nothing (on={ai.Headlight.On})");

            var second = Seat(1, true, made);
            Press(seat, Key.H);
            ctx.Check(seat.Headlight.Lit && !second.Headlight.On,
                $"two splitscreen seats: the first seat's H lights its own beam and leaves the second's off");
            Hold(second, HoldFrames);
            ctx.Check(second.Headlight.Lit && seat.Headlight.Lit,
                $"…and the second seat's held d-pad down lights its own, both drawing at once");
        }
        finally
        {
            GraphicsMode.Set(enhanced);
            ShadowQualitySetting.Resolve(shadows, null, null);
            foreach (var rig in made)
            {
                if (GodotObject.IsInstanceValid(rig))
                    rig.Free();
            }
        }

        ctx.Note($"the headlight switches on H and a held d-pad down, and draws under Enhanced alone");
    }

    [Suite("headlight-respawn-remote",
        "the headlight on flown aircraft: a lit beam sits ahead of the hull's front, a crashed "
        + "aircraft draws none, a respawn keeps the switch on and the beam lights again; a remote "
        + "aircraft takes its owner's switch from the received samples, on and then off")]
    internal static void HeadlightRespawnRemote(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures(ctx.Chapter);
        ctx.RequireData(texturesPath, $"{ctx.Chapter} textures");

        bool enhanced = GraphicsMode.Enhanced;
        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var received = new RemotePoseBuffer(SendInterval);
        FlightController? local = null;
        FlightController? remote = null;
        try
        {
            GraphicsMode.Set(true);
            local = Rig(ctx, textures, pool, new Vector3(0f, SpawnAltitudeM, 0f), null, 0, "HeadlightLocal");
            remote = Rig(ctx, textures, pool, new Vector3(4000f, SpawnAltitudeM, 0f), received, 1, "HeadlightRemote");
            Respawn(ctx, local);
            Remote(ctx, remote, received);
        }
        finally
        {
            GraphicsMode.Set(enhanced);
            local?.Free();
            remote?.Free();
            pool.Free();
            textures.Dispose();
        }

        ctx.Note($"the headlight survives a respawn and crosses the wire");
    }

    [Suite("headlight-vegetation",
        "the beam on the unshaded vegetation, drawn in an off-screen pane beside a wall the engine lights: under "
        + "Enhanced a farm fence takes half the wall's light over the whole cone at three ranges and nothing outside "
        + "it, its back as its front; a tree brightens in the beam alone, near model and far side alike; two beams add; "
        + "with every beam off the pane draws the bytes it drew before one was lit; under Original no shader names the beam")]
    internal static void HeadlightVegetation(TestContext ctx)
    {
        bool enhanced = GraphicsMode.Enhanced;
        string shadows = ShadowQualitySetting.Word;
        var pane = new SubViewport
        {
            Size = new Vector2I(BeamPaneEdge, BeamPaneEdge),
            OwnWorld3D = true,
            World3D = new World3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        try
        {
            GraphicsMode.Set(true);
            ShaderTwins.EnsureCurrent();
            ShadowQualitySetting.Resolve(ShadowQualitySetting.Off, null, null);
            ctx.Host.AddChild(pane);
            var host = new Node3D();
            pane.AddChild(host);
            var headlight = new Headlight();
            headlight.Show(host, null, true);
            headlight.Show(host, null, false);
            var lamp = headlight.Light!.Position;
            // ⚠ Never exactly on the lamp: some GPUs then light nothing by it, though a centimetre behind is enough.
            var eye = new Camera3D { Fov = BeamPaneFov, Near = 0.5f, Far = 1000f, Current = true, Position = lamp + new Vector3(0f, 0f, 0.01f) };
            pane.AddChild(eye);

            var fence = GeneratedFences.Material("no_such_texture", BeamAlbedo.LinearToSrgb());
            var fenceQuad = new MeshInstance3D { Mesh = new QuadMesh(), MaterialOverride = fence };
            var wallQuad = new MeshInstance3D { Mesh = new QuadMesh(), MaterialOverride = Wall() };
            pane.AddChild(fenceQuad);
            pane.AddChild(wallQuad);
            foreach (float range in new[] { 40f, 200f, 340f })
                FenceBesideWall(ctx, pane, headlight, host, (fenceQuad, wallQuad), lamp, range);
            fenceQuad.Visible = wallQuad.Visible = false;

            var tree = VegetationModels.ForMean("C3", "palmtree1", null);
            ctx.Check(tree != null, $"C3's palm has a shipped model");
            if (tree == null)
                return;
            TreeInAndOut(ctx, pane, headlight, host, tree, lamp);

            var forest = VegetationModels.ForestMaterial(tree, 8f, 0, Vector4.Zero, Vector2.One, Vector4.One, Vector3.One);
            var twins = new[] { fence, forest, VegetationModels.Material(tree, true, true, 8f), VegetationModels.Material(tree, false, true, 8f, canopy: true) };
            int lit = twins.Count(m => m.Shader.Code.Contains("csky_beam_light(", StringComparison.Ordinal));
            GraphicsMode.Set(false);
            ShaderTwins.EnsureCurrent();
            int plain = twins.Count(m => !m.Shader.Code.Contains("csky_beam", StringComparison.Ordinal));
            ctx.Check(lit == twins.Length && plain == twins.Length,
                $"a live switch takes the beam off the fence, forest, tree and canopy shaders under Original and puts it on under Enhanced ({lit} and {plain} of {twins.Length})");
        }
        finally
        {
            GraphicsMode.Set(enhanced);
            ShaderTwins.EnsureCurrent();
            ShadowQualitySetting.Resolve(shadows, null, null);
            pane.Free();
            VegetationBeams.Publish();
        }

        ctx.Same(0, VegetationBeams.Count, $"a freed beam leaves the vegetation's table");
    }

    // The fence on the pane's right half and the wall on its left, both across the beam at one range. A pixel and its
    // mirror stand at one angle off the beam, so their gains differ by the facing alone.
    private static void FenceBesideWall(TestContext ctx, SubViewport pane, Headlight headlight, Node3D host,
        (MeshInstance3D Fence, MeshInstance3D Wall) quads, Vector3 lamp, float range)
    {
        float edge = 2f * range * Mathf.Tan(Mathf.DegToRad(BeamPaneFov / 2f)) * 1.1f;
        var half = new Vector2(edge / 2f, edge);
        ((QuadMesh)quads.Fence.Mesh).Size = half;
        ((QuadMesh)quads.Wall.Mesh).Size = half;
        quads.Fence.Position = lamp + new Vector3(edge / 4f, 0f, -range);
        quads.Wall.Position = lamp + new Vector3(-edge / 4f, 0f, -range);
        var before = Linear(pane);
        headlight.Show(host, null, true);
        var front = Linear(pane);
        quads.Fence.RotationDegrees = new Vector3(0f, 180f, 0f);
        var back = Linear(pane);
        quads.Fence.Rotation = Vector3.Zero;
        headlight.Show(host, null, false);
        ctx.Check(before.AsSpan().SequenceEqual(Linear(pane)), $"{range:0} m: with the beam off again the pane draws the bytes it drew before");
        ctx.Check(front.AsSpan().SequenceEqual(back), $"{range:0} m: the fence's back takes what its front takes");

        float worst = 0f, peak = 0f, outside = 0f;
        for (int y = 0; y < BeamPaneEdge; y++)
        {
            for (int x = BeamPaneEdge / 2; x < BeamPaneEdge; x++)
            {
                var (fx, fy) = ((x + 0.5f - (BeamPaneEdge / 2f)) / (BeamPaneEdge / 2f), (y + 0.5f - (BeamPaneEdge / 2f)) / (BeamPaneEdge / 2f));
                float facing = 1f / MathF.Sqrt(1f + (((fx * fx) + (fy * fy)) * MathF.Pow(MathF.Tan(Mathf.DegToRad(BeamPaneFov / 2f)), 2f)));
                for (int c = 0; c < 3; c++)
                {
                    int at = (((y * BeamPaneEdge) + x) * 3) + c, mirror = (((y * BeamPaneEdge) + BeamPaneEdge - 1 - x) * 3) + c;
                    float took = front[at] - before[at], wall = (front[mirror] - before[mirror]) / facing;
                    peak = MathF.Max(peak, took);
                    worst = MathF.Max(worst, MathF.Abs(took - (wall / 2f)));
                    if (facing < Mathf.Cos(Mathf.DegToRad(Headlight.ConeDegrees + 1f)))
                        outside = MathF.Max(outside, MathF.Abs(took));
                }
            }
        }

        ctx.Note($"{range:0} m: the fence's peak gain {peak:0.000} linear, worst difference from half the wall's {worst:0.0000}, outside the cone {outside:0.0000}");
        ctx.Check(peak > 0.02f && worst < BeamTolerance && outside == 0f,
            $"{range:0} m: the fence takes half the light of a wall facing the lamp over the whole cone, none outside");
    }

    // One tree on the beam's axis on the pane's left and one far off it on the right, the eye turned between the two.
    private static void TreeInAndOut(TestContext ctx, SubViewport pane, Headlight headlight, Node3D host, VegetationModels.Model tree, Vector3 lamp)
    {
        const float Aside = 35f;
        var eye = pane.GetCamera3D();
        eye.Fov = 80f;
        eye.RotationDegrees = new Vector3(0f, -Aside / 2f, 0f);
        float lift = tree.Mesh.GetAabb().GetCenter().Y;
        foreach (bool far in new[] { false, true })
        {
            var material = VegetationModels.Material(tree, false, false, 8f, canopy: true, far: far);
            // The near side stands alone inside the band's near edge, the far one past its far edge.
            material.SetShaderParameter(VegetationModels.BandParam, far ? new Vector2(1f, 2f) : new Vector2(1e5f, 2e5f));
            var inside = new MeshInstance3D { Mesh = tree.Mesh, MaterialOverride = material, Position = lamp + new Vector3(0f, -lift, -30f) };
            var away = new MeshInstance3D { Mesh = tree.Mesh, MaterialOverride = material, Position = lamp + (new Vector3(0f, 0f, -30f).Rotated(Vector3.Up, Mathf.DegToRad(-Aside))) + new Vector3(0f, -lift, 0f) };
            pane.AddChild(inside);
            pane.AddChild(away);
            var before = Linear(pane);
            headlight.Show(host, null, true);
            var one = Linear(pane);
            var second = new Headlight();
            second.Show(host, null, true);
            var two = Linear(pane);
            headlight.Show(host, null, false);
            second.Light!.Free();
            var (gain, stray) = (Gain(before, one, 0), Gain(before, one, BeamPaneEdge / 2));
            float both = Gain(before, two, 0);
            ctx.Note($"the {(far ? "far" : "near")} tree's gain in the beam {gain:0.00}, outside it {stray:0.00}, under two beams {both:0.00}");
            ctx.Check(gain > 0f && stray == 0f && MathF.Abs((both / gain) - 2f) < 0.2f,
                $"a tree's {(far ? "far" : "near")} model takes the beam inside it and none outside, and a second beam doubles it");
            inside.Free();
            away.Free();
        }
    }

    // The light a half of the pane took, summed over its pixels, the half starting at that column.
    private static float Gain(float[] before, float[] after, int column)
    {
        float sum = 0f;
        for (int y = 0; y < BeamPaneEdge; y++)
        {
            for (int i = column * 3; i < (column + (BeamPaneEdge / 2)) * 3; i++)
                sum += after[(y * BeamPaneEdge * 3) + i] - before[(y * BeamPaneEdge * 3) + i];
        }

        return sum;
    }

    // A matt surface the engine lights by N.L alone, as dark as the fence beside it.
    private static StandardMaterial3D Wall() => new()
    {
        AlbedoColor = BeamAlbedo.LinearToSrgb(),
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert,
        SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        Roughness = 1f,
    };

    // The pane drawn now, its Rgb8 bytes as linear light.
    private static float[] Linear(SubViewport pane)
    {
        // The suite runs inside one frame, so no node has sent its transform to the renderer yet.
        foreach (var node in pane.FindChildren("*", nameof(Node3D), true, false))
            ((Node3D)node).ForceUpdateTransform();
        RenderingServer.ForceDraw();
        RenderingServer.ForceDraw();
        byte[] bytes = pane.GetTexture().GetImage().GetData();
        var linear = new float[bytes.Length];
        for (int i = 0; i < bytes.Length; i++)
            linear[i] = new Color(bytes[i] / 255f, 0f, 0f).SrgbToLinear().R;
        return linear;
    }

    private static void PadSplit(TestContext ctx, FlightController seat)
    {
        int cycles = 0;
        for (int i = 0; i < TapFrames; i++)
            cycles += Frame(seat, null, JoyButton.DpadDown).CyclePad ? 1 : 0;
        bool beforeRelease = cycles == 0;
        cycles += Frame(seat, null, null).CyclePad ? 1 : 0;
        ctx.Check(beforeRelease && cycles == 1 && !seat.Headlight.On,
            $"a tap of d-pad down cycles the view once, on release, and leaves the switch off (cycles {cycles})");

        cycles = Hold(seat, HoldFrames);
        ctx.Check(cycles == 0 && seat.Headlight.On && seat.Headlight.Lit,
            $"a held d-pad down switches the headlight on and cycles nothing (cycles {cycles})");
        Hold(seat, HoldFrames);
        ctx.Check(!seat.Headlight.On, $"…and a second hold switches it off");
        Press(seat, Key.H);
    }

    private static void Shadows(TestContext ctx, FlightController seat)
    {
        ShadowQualitySetting.Resolve(ShadowQualitySetting.Off, null, null);
        Idle(seat);
        bool off = seat.Headlight.Light!.ShadowEnabled;
        ShadowQualitySetting.Resolve(ShadowQualitySetting.Ultra, null, null);
        Idle(seat);
        ctx.Check(!off && seat.Headlight.Light.ShadowEnabled,
            $"the beam casts no shadow with Shadow Quality Off and one at Ultra (off={off}, ultra={seat.Headlight.Light.ShadowEnabled})");
        ctx.Check(seat.Headlight.Light.SpotRange == Headlight.Range,
            $"and the shadow reaches the whole beam (shadowed range {seat.Headlight.Light.SpotRange} of {Headlight.Range})");
        Press(seat, Key.H);
    }

    private static void Respawn(TestContext ctx, FlightController rig)
    {
        Press(rig, Key.H);
        var light = rig.Headlight.Light;
        float front = HullFront(rig);
        ctx.Check(rig.Headlight.Lit && light != null && light.Position.Z < front,
            $"H lights the beam ahead of the hull's front (light z={light?.Position.Z:0.00}, front z={front:0.00})");

        rig.DebugForceCrash();
        Idle(rig);
        ctx.Check(rig.Crashed && rig.Headlight.On && !rig.Headlight.Lit,
            $"a crashed aircraft draws no beam and keeps the switch");
        rig.HoldActionForTest(InputAction.Respawn, true);
        rig.SimStep(StepDt);
        rig.HoldActionForTest(InputAction.Respawn, false);
        Idle(rig);
        ctx.Check(!rig.Crashed && rig.Headlight.On && rig.Headlight.Lit,
            $"…and the respawned aircraft's switch is still on and its beam lit (crashed={rig.Crashed})");
    }

    private static void Remote(TestContext ctx, FlightController remote, RemotePoseBuffer received)
    {
        int sent = 0;
        var spawn = remote.WorldPosition;
        bool lit = Stream(remote, received, spawn, ref sent, true);
        ctx.Check(remote.Headlight.On && lit,
            $"a remote aircraft takes its owner's switch from the samples and lights its beam");
        bool still = Stream(remote, received, spawn, ref sent, false);
        ctx.Check(!remote.Headlight.On && !still,
            $"…and turns it off when the samples do");
    }

    // Two seconds of samples carrying one headlight state, the rig stepped through them. Answers
    // whether the beam drew on the last frame.
    private static bool Stream(FlightController remote, RemotePoseBuffer received, Vector3 spawn,
        ref int sent, bool headlight)
    {
        for (int step = 0; step < 120; step++)
        {
            while (sent * SendInterval <= received.Now + 1e-4)
            {
                double at = sent * SendInterval;
                received.Add(new AircraftStateMessage(1, (ushort)(sent + 1), spawn + new Vector3(0f, 0f, -100f * (float)at),
                    Quaternion.Identity, new Vector3(0f, 0f, -100f), 0.5f, 0f, 0f, 0f, false, headlight), at);
                sent++;
            }

            remote.SimStep(StepDt);
        }

        Idle(remote);
        return remote.Headlight.Lit;
    }

    // The front of the drawn hull in the rig's own frame, forward being -Z.
    private static float HullFront(FlightController rig)
    {
        var toRig = rig.GlobalTransform.AffineInverse();
        float front = float.MaxValue;
        foreach (var node in rig.PlaneModel!.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            if (node is MeshInstance3D { Mesh: not null } mesh && mesh.IsVisibleInTree())
                front = Mathf.Min(front, (toRig * mesh.GlobalTransform * mesh.GetAabb()).Position.Z);
        }

        return front;
    }

    // A seat the way a splitscreen roster builds one, out of the tree.
    private static FlightController Seat(int player, bool human, List<FlightController> made)
    {
        var rig = new FlightController
        {
            PlayerIndex = player,
            IsHumanPiloted = human,
            Seat = { UseKeyboard = true, PadDevices = Array.Empty<int>() },
            Name = $"HeadlightSeat{made.Count}",
        };
        made.Add(rig);
        return rig;
    }

    private static FlightController Rig(TestContext ctx, TextureArchive textures, ProjectilePool pool,
        Vector3 spawn, RemotePoseBuffer? received, int index, string name)
    {
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var model = new PlaneBuilder(ctx.Planes, textures).Build(ctx.PlaneName);
        var rig = new FlightController
        {
            PlaneModel = model,
            Collider = PlaneCollider.Build(model),
            PlayerIndex = index,
            IsHumanPiloted = true,
            Weapons = { Projectiles = pool },
            RemotePoses = received,
            Seat = { UseKeyboard = true, PadDevices = Array.Empty<int>(), AllowPause = false },
            Name = name,
        };
        rig.AddChild(model);
        rig.Setup(new FlightModel(stats), null, new CamParams(), spawn, spawn + Vector3.Forward);
        ctx.Host.AddChild(rig);
        return rig;
    }

    // One press and release of a key, a frame each.
    private static void Press(FlightController rig, Key key)
    {
        Frame(rig, key, null);
        Idle(rig);
    }

    // A held d-pad down for that many frames and its release. Answers the view cycles it read.
    private static int Hold(FlightController rig, int frames)
    {
        int cycles = 0;
        for (int i = 0; i < frames; i++)
            cycles += Frame(rig, null, JoyButton.DpadDown).CyclePad ? 1 : 0;
        return cycles + (Frame(rig, null, null).CyclePad ? 1 : 0);
    }

    private static void Idle(FlightController rig) => Frame(rig, null, null);

    // One rendered frame with at most one key and one pad button down.
    private static (bool CycleKey, bool CyclePad) Frame(FlightController rig, Key? key, JoyButton? button)
    {
        var keyboard = new OneSide();
        if (key is { } k)
            keyboard.Keys.Add((int)k);
        var pad = new OneSide();
        if (button is { } b)
            pad.Buttons.Add((DefaultBindings.AnyPad, (int)b));
        rig.ObserveDeviceForTest(keyboard, pad);
        return rig.StepHeadlightForTest(StepDt);
    }

    // One side's hardware for a frame the suite writes itself.
    private sealed class OneSide : IDeviceState
    {
        public HashSet<int> Keys { get; } = new();

        public HashSet<(DeviceId Device, int Index)> Buttons { get; } = new();

        public bool IsKeyDown(DeviceId device, int keyCode) =>
            device == DeviceId.Keyboard && Keys.Contains(keyCode);

        public bool IsButtonDown(DeviceId device, int button) => Buttons.Contains((device, button));

        public bool IsMouseButtonDown(DeviceId device, int button) => false;

        public float AxisValue(DeviceId device, int axis) => 0f;

        public HatDirection HatState(DeviceId device, int hat) => HatDirection.None;
    }
}
