using System;
using System.IO;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Session.Campaign;
using CSVM.Spec;
using CSVM.UI.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>What the process hangs off one set of game files, for the <see cref="Launcher"/>: at the start, and again when
/// the player picks others. Nothing rebinds itself.</summary>
internal static class GameDataBinding
{
    /// <summary>Binds <paramref name="paths"/>' UI archive view to the data root for the consumers that hold only a root.
    /// Then it applies planes.zbd's shipped polygon patches and grafts the plane mods. A synthetic tree bound its own view while it
    /// was built, and has no game files to patch. A mod's missing pictures render under <paramref name="host"/> on the next
    /// idle frame, which is when <paramref name="textures"/> is asked.</summary>
    public static void Bind(BasePaths paths, SessionSpec spec, Node host, Func<TextureSet> textures)
    {
        if (!spec.Host.SyntheticData)
        {
            RofFiles.Bind(paths.DataRoot, paths.Data.Rof);
            paths.Data.Planes?.ApplyShippedPolygonPatches("planes");
        }

        // With no game files only the source screen shows, in the player's own language. A scripted
        // run reads English there on every machine.
        Lines.Use(paths.Game != null || spec.Host.SyntheticData ? Lines.OfResource(UiStrings.TryLoad(paths.DataRoot)?.Language ?? 0)
            : spec.Det || spec.IsScripted ? Lines.English : OS.GetLocaleLanguage());
        Log.Info("ui", $"lines: language={Lines.Language}");
        BindModPlanes(paths, host, textures);
    }

    // Each plane mod's airframe into the game data's planes.zbd, and its id into the airframe registry
    // once. A mod whose model or id fails here is skipped as a load skip is.
    private static void BindModPlanes(BasePaths paths, Node host, Func<TextureSet> textures)
    {
        if (paths.Data.Planes is not { } planes)
        {
            return;
        }

        foreach (var mod in ModPlanes.Current.Planes)
        {
            try
            {
                byte[] model = mod.Read(ModPlanes.ModelFile) ?? throw new InvalidDataException($"{ModPlanes.ModelFile} is unreadable");
                var livery = mod.Livery();
                ModAirframes.Add(planes, mod.Id, mod.Cockpit ?? mod.KindOf, model);
                AirframeLivery.Bring(mod.Id, livery);
                if (AirframeRegistry.Shared.Find(mod.Id) == null)
                {
                    AirframeRegistry.Shared.Register(mod.Id, mod.Name, mod.KindOf);
                }
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException)
            {
                ModPlanes.Current = ModPlanes.Current.Skip(mod, e.Message);
            }
        }

        var missions = CampaignSequence.Load(paths.Data.Zrdr);
        foreach (var mod in ModPlanes.Current.Planes)
        {
            mod.BindCampaign(missions);
        }

        ModPlaneArt.Bind(planes, ModPlanes.Current, Path.Combine(OS.GetUserDataDir(), ModPlaneArt.CacheFolder));
        Callable.From(() => ModPlaneArt.RenderPending(host, textures)).CallDeferred();
    }
}
