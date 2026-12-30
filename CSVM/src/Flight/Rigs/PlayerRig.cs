using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hud;
using Godot;

namespace CSVM.Flight.Rigs;

/// <summary>One built skydome and the gamez <c>zone_id</c> of the <c>horizon/zone*</c> node it was
/// built from, the pair <c>Mech3.ZoneGate.Draws</c> needs to decide whether it is this camera's
/// sky.</summary>
public readonly record struct HorizonDome(Node3D Node, int ZoneId);

/// <summary>
/// Everything one player's *view* owns for a session. A single-player session has
/// exactly one rig wrapping GameSession's original main-viewport camera, so the 1P path is
/// unchanged; splitscreen has one per pane (see <see cref="Display.SplitScreen"/>).
///
/// <para>The skydome, cloud deck and cloud-band whiteout follow <i>the</i> camera every frame,
/// so each player needs private copies on their own visual layer. GameSession's per-frame
/// anchoring loops over rigs. Everything else in the world is shared and rendered in every pane: terrain, clutter,
/// the ambient cloud field, map-edge extension, precipitation and all aircraft.</para>
/// </summary>
public sealed class PlayerRig : IFlightPane
{
    /// <summary>0-based player index (player 1 = 0).</summary>
    public int Index;

    /// <summary>This player's camera. Single player: GameSession's own camera in the main
    /// viewport. Splitscreen: a camera parented to the player's SubViewport, not a Node3D, its
    /// local <c>Position</c> IS the world transform, so per-frame anchoring can read
    /// <c>Camera.Position</c> directly in both modes.</summary>
    public Camera3D Camera = null!;

    /// <summary>The player's SubViewport, or null in single player (the main viewport).</summary>
    public SubViewport? Viewport;

    /// <summary>Where this player's screen-space layers go (HUD canvas, whiteout overlay): the
    /// player's SubViewport in splitscreen, the session root in single player.</summary>
    public Node HudParent = null!;

    /// <summary>Where this pane's flight chrome goes in place of its own parent: the HUD, its message
    /// stack, the held scores and the chat. It is the cockpit-locked HUD panel's surface while a
    /// headset flies the pane (<c>Flight/Hud/XrHudPanel.cs</c>), else null. The world overlays
    /// (whiteout, flare, flash) stay on <see cref="HudParent"/>, since the headset draws them as
    /// quads of their own.</summary>
    public Node? ChromeParent;

    /// <summary>The visual layer carrying this player's private camera-anchored copies, or 0 in
    /// single player (everything stays on the default layer and no cull mask is narrowed).</summary>
    public uint VisualLayer;

    /// <summary>The player's aircraft, once the flight session builds it.</summary>
    public FlightController? Controller;

    /// <summary>The VR seat's rig while the headset flies this pane, null on every flat pane
    /// (<see cref="XrRig.Bind"/> sets it).</summary>
    public XrRig? Xr;

    /// <summary>This player's skydome copy, re-centered on <see cref="SkyAnchor"/> each frame. It is a
    /// CONTAINER holding one <see cref="HorizonDomes"/> entry per built horizon zone,
    /// the anchor moves, the zone gate picks which child draws.</summary>
    public Node3D? Horizon;

    /// <summary>The zone domes under <see cref="Horizon"/>, one per horizon zone the world built.
    /// <c>Session.World.WeatherRig.Tick</c> shows exactly the one matching this rig's own camera
    /// weather state; decode: docs/org/weather.md.
    /// ⚠ A single entry stays visible at every state: a chapter whose data supports no swap must
    /// not render a frame with no sky in it.</summary>
    public List<HorizonDome> HorizonDomes = new();

    /// <summary>This player's cloudlayer deck copy, re-anchored under <see cref="SkyAnchor"/> each frame.</summary>
    public Node3D? Deck;

    // No per-rig ambient cloud field: the authored fogvol clutter is world-anchored static
    // geometry every pane sees (see Effects/FogVolumeClutter), unlike the dome and the deck,
    // which follow a camera and therefore still need a copy each.

    /// <summary>This player's full-pane cloud-band whiteout overlay, faded by camera altitude. It
    /// draws under this pane's own cockpit pass (<c>Display.HudLayers.Whiteout</c>), so the window
    /// whites out and the interior does not.</summary>
    public ColorRect? Whiteout;

    /// <summary>This rig's screen-space layers that depict the WORLD rather than the chrome: the
    /// lens flare's sprites and wash, and the cloud whiteout. A <c>CanvasLayer</c> draws over all
    /// 3D content whatever its depth, so these would otherwise paint the sun and the cloud over a
    /// cutscene's letterbox card, which sits 7.5 m in front of the eye and occludes both in world
    /// terms. <c>Session.World.CutsceneController</c> lowers them while a definition presents (BL-452);
    /// nothing else touches them, so an ordinary flight is unchanged.</summary>
    public List<CanvasLayer> WorldOverlays = new();

    /// <summary>This player's own camera weather state (1/2/3, <c>WeatherState.CameraWeatherState</c>),
    /// published once per frame by
    /// <c>Session.World.WeatherRig.Tick</c>. Per rig, not per session, a splitscreen pane's camera can
    /// sit in a different state than another pane's at the same instant, same as
    /// <see cref="Deck"/>'s regime. Consumed by nothing yet; defaults to 1 (the binary's own
    /// default) until the first <c>Tick</c> resolves it.</summary>
    public int CameraWeatherState = 1;

    /// <summary>Where this pane's camera-anchored sky is centred. While the headset flies the pane it
    /// is the tracked head, so the dome and deck sit on the eyes; otherwise it is <see cref="Camera"/>.</summary>
    public Vector3 SkyAnchor => Xr is { } xr && GodotObject.IsInstanceValid(xr.Head)
        ? xr.Head.GlobalPosition
        : Camera.Position;

    uint IFlightPane.VisualLayer => VisualLayer;

    IFlownAircraft? IFlightPane.Controller => Controller;

    /// <summary>This pane's chat panel over <paramref name="chat"/>: the entry where its seat reads the
    /// keyboard, and out of the way while that seat holds Display Scores. Every pane's chat is built here.
    /// </summary>
    public ChatPanel BuildChat(FlightChat chat) => new()
    {
        Chat = chat,
        ShowsEntry = Controller is { Seat.UseKeyboard: true },
        HiddenWhile = () => Controller is { ScoresShown: true },
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None,
    };
}
