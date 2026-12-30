using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// How far the Rich vegetation draws its near 3D models (<c>Mech3.Vegetation.VegetationModels</c>), one of
/// <see cref="Words"/>: none, the near band or the far one. Very Far and Extreme push the far band further. In <see cref="Lookup"/>,
/// <c>--vegetation-models=</c> beats the saved <c>vegetationModels</c> option, which beats the
/// <see cref="Key"/> config key, then <see cref="Default"/> on every machine. Under <c>--det</c> only
/// the flag survives. It acts only while <see cref="VegetationQualitySetting.RichOn"/>. The VIDEO
/// page's 3D Scenery row writes it, applied live by ranging the model cells again, and
/// it gates C5's city (<c>Mech3.City.CityModels.On</c>).
/// </summary>
public static class VegetationModelsSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "graphics.vegetationModels";

    /// <summary>No model: every card draws as the Rich vegetation draws it without one.</summary>
    public const string Off = "off";

    /// <summary>Models inside the near band, the default.</summary>
    public const string Near = "near";

    /// <summary>Models out to the far band.</summary>
    public const string Far = "far";

    /// <summary>Models out to the far band at one and a half times its distance.</summary>
    public const string VeryFar = "veryfar";

    /// <summary>Models out to the far band at twice its distance.</summary>
    public const string Extreme = "extreme";

    /// <summary>The word every machine runs with nothing set, the Deck and Linux included until a
    /// measurement there says otherwise, and under <c>--det</c>.</summary>
    public const string Default = Near;

    /// <summary>The log's name for the rule that draws a generated forest at <see cref="Off"/> on a SteamOS device.</summary>
    public const string SteamOsForestRule = "default_steamos_forest";

    /// <summary>Every word, the cheaper first, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Off, Near, Far, VeryFar, Extreme };

    /// <summary>The setting's registry entry, beaten by <c>--vegetation-models=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.off", "settings.near", "settings.far", "settings.very_far", "settings.extreme");

    /// <summary>The word the run resolved, <see cref="Default"/> until <see cref="Resolve"/> runs.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Which source chose <see cref="Word"/>.</summary>
    public static SettingSource Source { get; private set; } = SettingSource.Default;

    /// <summary>The word a generated forest (<c>Mech3.Generated.GeneratedForest</c>) draws by, from this run's sources.</summary>
    public static ResolvedWord Forest => ForestFor(new ResolvedWord(Word, Source), SteamOs.Device);

    /// <summary>The word the sources resolve to, stored as <see cref="Word"/>.</summary>
    public static ResolvedWord Resolve(string? flagWord, string? savedWord, string? configWord)
    {
        var resolved = Lookup.Resolve(flagWord, savedWord, configWord, Default, null);
        (Word, Source) = (resolved.Word, resolved.Source);
        return resolved;
    }

    /// <summary>The forest's word for <paramref name="resolved"/>: <see cref="Off"/> under <see cref="SteamOsForestRule"/> on a
    /// SteamOS device where nothing set the option, else the word itself. The chapters' models keep <see cref="Default"/>.</summary>
    public static ResolvedWord ForestFor(ResolvedWord resolved, bool steamOs) =>
        steamOs && resolved.Source == SettingSource.Default ? new ResolvedWord(Off, SettingSource.Default, SteamOsForestRule) : resolved;

    // Built in a method rather than inline, as VegetationQualitySetting's is.
    private static WordSetting Register() => new(Key, Words, "--vegetation-models")
    {
        SavedField = "vegetationModels",
        LogName = "vegetation_models",
        LabelSource = static () => VegetationModelsSetting.Labels,
        EnhancedOnly = true,
        Detail = static enhanced => enhanced
            ? Lines.Text("settings.vegetation_models_detail")
            : Lines.Text("settings.vegetation_models_original"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            (Word, Source) = (resolved.Word, resolved.Source);
            return resolved;
        },
        Apply = static world => world.FollowSession(),
    };
}
