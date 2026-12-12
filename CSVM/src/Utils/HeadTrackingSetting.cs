using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// Whether opentrack's "UDP over network" output aims the pilot's head in the cockpit views, one of
/// <see cref="Words"/>. On, <c>Flight.Camera.OpentrackReceiver</c> listens on the loopback port
/// <see cref="PortKey"/> names. In <see cref="Lookup"/>, <c>--head-tracking=</c> beats the saved
/// <c>headTracking</c> option, which beats the <see cref="Key"/> config key, then
/// <see cref="Default"/>. Under <c>--det</c> only the flag survives. The GAME OPTIONS page's Head
/// Tracking row writes it, and the cockpit head reads it every frame.
/// </summary>
public static class HeadTrackingSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "headLook.tracking";

    /// <summary>The config key for the UDP port the receiver binds on 127.0.0.1.</summary>
    public const string PortKey = "headLook.trackingPort";

    /// <summary>Opentrack's own default output port.</summary>
    public const int DefaultPort = 4242;

    /// <summary>The head reads no tracker.</summary>
    public const string Off = "off";

    /// <summary>The tracker aims the cockpit head while packets arrive.</summary>
    public const string On = "on";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = Off;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Off, On };

    /// <summary>The setting's registry entry, beaten by <c>--head-tracking=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.off", "settings.on");

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether the tracker aims the head now.</summary>
    public static bool Active => Word == On;

    private static WordSetting Register() => new(Key, Words, "--head-tracking")
    {
        SavedField = "headTracking",
        LogName = "head_tracking",
        LabelSource = static () => HeadTrackingSetting.Labels,
        Detail = static _ => Lines.Text("settings.head_tracking_detail"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
