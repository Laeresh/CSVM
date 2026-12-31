namespace CSVM.Utils;

/// <summary>
/// The visual-layer bits that cameras and geometry agree on across the world build, effects and
/// the display rig. They live below every layer that reads them, so the scene builder and the
/// ocean can name them without depending on the splitscreen rig. The per-player, own-airframe
/// and first-person bands stay private to <c>Display.SplitScreen</c>, which builds the masks.
/// </summary>
public static class CullLayers
{
    /// <summary>The layer the world sun is drawn on under Enhanced Graphics
    /// (<c>Launch.EnhancedLook.ApplySun</c>). Every pane camera draws it and the spyglass disc's
    /// camera does not, so the disc renders no sun shadow pass. The faithful sun keeps layer 1. The
    /// near vegetation models draw on it too (<c>Mech3.Vegetation.VegetationModels.Layer</c>), so no disc
    /// draws them.</summary>
    public const uint SunLayer = 1u << 7;

    /// <summary>The layer of the spyglass disc's shadowless copy of the sun
    /// (<c>Flight.Camera.SpyglassSun</c>). Only the disc's camera draws it; no pane's cull mask
    /// carries it (<c>Display.SplitScreen.PaneCullMask</c>), or a pane would be lit twice.</summary>
    public const uint SpyglassSunLayer = 1u << 6;

    /// <summary>The spyglass disc's flat-sea marker under Enhanced Graphics. No geometry or light is
    /// drawn on it, and only the disc's camera carries it
    /// (<c>Flight.Camera.SpyglassView.DiscMask</c>); no pane's cull mask does. A camera
    /// carrying it without <see cref="SunLayer"/> sees the flat sea: the wave ocean's grid collapses
    /// and the base sheet keeps drawing (<c>Mech3.ShaderText.FlatSeaEye</c>). The vegetation cards
    /// and clumps it sees draw whole, with no near model to hand over to.</summary>
    public const uint FlatSeaLayer = 1u << 5;

    /// <summary>The world's layer 1, which every pane, spyglass and photograph camera draws. A race
    /// ghost of a seat flown on another machine names it as its owner's layer. No camera here then
    /// takes that aeroplane for its own, however many seats the race has.</summary>
    public const uint EveryCameraLayer = 1u;

    /// <summary>The layer of what a headset draws in front of the seat: the theater screen, its
    /// surround and the laser. Every pane camera draws it, the headset's render included. A
    /// camera standing in the world for a picture drops it, as the stereo cutscene's two do.</summary>
    public const uint HeadsetLayer = 1u << 8;

    /// <summary>The layer of a stereo session's overlays on the flown view: the head-locked colour
    /// quads and the flight markers' cards. Every pane camera draws it, the cutscene pair too, so a
    /// mission-end fade still darkens a held film. The spyglass picture drops it, as the flat disc
    /// shows the world alone. It is bit 28, above the editor's gizmo bits, since Godot's 20 named layers
    /// are all taken. The pane masks add it as they add <c>Display.SplitScreen.WorldFlareLayer</c>.</summary>
    public const uint HeadOverlayLayer = 1u << 28;

    /// <summary>The band <c>Display.SplitScreen.WorldFlareLayer</c> takes its bits from, bits 20 to
    /// 23. Every picture camera standing in the world for its own view (the spyglass disc, the
    /// Danger Zone photograph) drops the whole band.</summary>
    public const uint WorldFlareBand = 0xFu << 20;
}
