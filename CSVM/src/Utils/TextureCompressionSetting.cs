using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// Whether colour textures upload block-compressed (<see cref="BlockCompression"/>), one of <see cref="Words"/>.
/// In <see cref="Lookup"/>, <c>--texture-compression=</c> beats the saved <c>textureCompression</c> option, which
/// beats the <see cref="Key"/> config key, then the fallback: on. Under <c>--det</c> it falls back off, so no
/// golden reads one machine's cache. The VIDEO page's row writes it; textures upload at a load, so it applies at the next one.
/// </summary>
public static class TextureCompressionSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "graphics.textureCompression";

    /// <summary>Textures upload as decoded.</summary>
    public const string Off = "off";

    /// <summary>Textures upload block-compressed, from the cache once encoded.</summary>
    public const string On = "on";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = On;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Off, On };

    /// <summary>The setting's registry entry, beaten by <c>--texture-compression=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.off", "settings.on");

    /// <summary>The word the run resolved, <see cref="Off"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Off;

    // Built in a method rather than inline, as VegetationQualitySetting's is.
    private static WordSetting Register() => new(Key, Words, "--texture-compression")
    {
        SavedField = "textureCompression",
        LogName = "texture_compression",
        LabelSource = static () => TextureCompressionSetting.Labels,
        Detail = static _ => Lines.Text("settings.texture_compression_detail"),
        Shown = static _ => Word,
        Fallback = static context => new ResolvedWord(context.Det ? Off : Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
