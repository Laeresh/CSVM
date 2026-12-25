using System.Threading;
using CSVM.Display;
using CSVM.Mech3;
using Godot;

namespace CSVM.Launch;

/// <summary>
/// Hands the stereo cockpit interior (<c>Flight/Hud/XrCockpit.cs</c>) the eyes its frame is drawn
/// with. Godot locates the eye poses on the render thread as a frame begins, in OpenXR's
/// <c>pre_render</c>. Every initialised interface's pre-render runs there, in the order added. This
/// tracking-only interface is added after the headset's, so it reads the poses just located. It
/// writes each eye's offset from the XR origin, and the origin itself, into global uniforms, which
/// Godot uploads before it culls that same frame. The eyes' distance apart sizes the stereo cutscene
/// pair (<see cref="InterocularM"/>), and <see cref="StereoEyes"/> takes both eyes whole; the
/// interface is never primary and draws nothing.
/// </summary>
public partial class XrEyeFeed : XRInterfaceExtension
{
    /// <summary>The name the interface registers under with <see cref="XRServer"/>.</summary>
    public const string InterfaceName = "CSVM xr eye feed";

    // The eyes' projections go to readers of directions and screen places alone, so the planes are nominal.
    private const double NearM = 0.1;
    private const double FarM = 10000.0;

    private static readonly StringName Left = SceneBuilder.XrEyeLeftGlobal;
    private static readonly StringName Right = SceneBuilder.XrEyeRightGlobal;
    private static readonly StringName Origin = SceneBuilder.XrOriginGlobal;

    // Written on the render thread, read on the main one.
    private static float _interocularM = StereoPair.DefaultInterocularM;

    private bool _initialized;

    /// <summary>The distance between the eyes the runtime last located, in world metres, so it
    /// follows the headset's own IPD setting. A typical adult's until the first frame.</summary>
    public static float InterocularM => Volatile.Read(ref _interocularM);

    public override StringName _GetName() => InterfaceName;

    public override uint _GetCapabilities() => 0;

    public override bool _IsInitialized() => _initialized;

    public override bool _Initialize()
    {
        _initialized = true;
        return true;
    }

    public override void _Uninitialize() => _initialized = false;

    // ⚠ Runs on the render thread under the separate thread model. Read only what XRServer keeps
    // for that thread (the origin and the recenter frame) and the headset's per-view poses.
    public override void _PreRender()
    {
        if (XRServer.PrimaryInterface is not { } primary || primary == this)
        {
            return;
        }

        // An identity camera leaves each eye in the tracking space, recentred and world-scaled.
        var origin = XRServer.WorldOrigin;
        var left = primary.GetTransformForView(0, Transform3D.Identity);
        var right = primary.GetTransformForView(1, Transform3D.Identity);
        var leftEye = origin.Basis * left.Origin;
        var rightEye = origin.Basis * right.Origin;
        RenderingServer.GlobalShaderParameterSet(Left, leftEye);
        RenderingServer.GlobalShaderParameterSet(Right, rightEye);
        RenderingServer.GlobalShaderParameterSet(Origin, origin.Origin);
        Volatile.Write(ref _interocularM, leftEye.DistanceTo(rightEye));
        if (!StereoEyes.Wanted)
        {
            return;
        }

        // Asked for as the renderer asks a moment later, so a reader stands on the very same eyes.
        var size = primary.GetRenderTargetSize();
        double aspect = size.X / size.Y;
        StereoEyes.Publish(
            new StereoEye(primary.GetTransformForView(0, origin), primary.GetProjectionForView(0, aspect, NearM, FarM)),
            new StereoEye(primary.GetTransformForView(1, origin), primary.GetProjectionForView(1, aspect, NearM, FarM)));
    }
}
