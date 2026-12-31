using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Mech3;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The options module alone over the hand-authored layout fixture, and what every page draws.
/// It drives the five leaves behind the Preferences hub: Game Options, AUDIO, VIDEO, CONTROLS
/// and KEYS AND BUTTONS. It covers the words each page opens on, the settings its one apply
/// carries, and the dropdown lists and their windows. The four sliders and the mix they preview
/// are here, with the seven rebinding tabs and the captures their cells arm. The hub itself is
/// the shell's screen, so the seam to it is one wiring fact in <see cref="OriginalShellTests"/>.
/// Everything here drives the module over a hand-written host.
/// </summary>
public class OriginalOptionsTests
{
    [Fact]
    public void TheGameOptionsPageTakesEveryChoiceAndAppliesThemAsOneExit()
    {
        var host = Host();
        host.Module.GameOptions.Open();

        Assert.Equal(OriginalScreen.GameOptions, host.Screen);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Normal, host.Module.GameOptions.DifficultyChoice);
        Assert.Equal(GraphicsMode.Default, host.Module.Video.GraphicsChoice);
        Assert.Equal(OriginalGameOptionsPage.DifficultyKey, host.FocusedKey);

        // The first row is the original's own Difficulty dropdown over the three campaign tiers:
        // its list opens on Accept, and the third item picks Hardest.
        Accept(host);
        Assert.Equal(OriginalGameOptionsPage.DifficultyKey, host.Module.GameOptions.OpenOption);
        Assert.Equal(new[] { "Normal", "Hard", "Hardest" }, host.Rows.Select(r => r.Label));
        Down(host);
        Down(host);
        Accept(host);
        Assert.Null(host.Module.GameOptions.OpenOption);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Hardest, host.Module.GameOptions.DifficultyChoice);
        Assert.Equal("Hardest", Row(host, OriginalGameOptionsPage.DifficultyKey).Label);
        // A sideways step wraps back onto Normal, then on to Hard.
        StepX(host, 1);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Normal, host.Module.GameOptions.DifficultyChoice);
        StepX(host, 1);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Hard, host.Module.GameOptions.DifficultyChoice);

        // The second row is the original's own Default View dropdown. Its own list carries the
        // three views in its own order: Cockpit, First Person, Exterior.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.DefaultViewKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.DefaultViewChoice);
        Assert.Equal("Exterior", Row(host, OriginalGameOptionsPage.DefaultViewKey).Label);
        Accept(host);
        Assert.Equal(OriginalGameOptionsPage.DefaultViewKey, host.Module.GameOptions.OpenOption);
        Assert.Equal(new[] { "Cockpit", "First Person", "Exterior" }, host.Rows.Select(r => r.Label));
        // The list opens on the item the row stands at, which with nothing saved is Exterior, the
        // last of the three. Two steps up reach the first.
        MoveY(host, -1);
        MoveY(host, -1);
        Accept(host);
        Assert.Null(host.Module.GameOptions.OpenOption);
        Assert.Equal("cockpit", host.Module.GameOptions.DefaultViewChoice);
        StepX(host, 1);
        Assert.Equal("nose", host.Module.GameOptions.DefaultViewChoice);
        StepX(host, 1);
        Assert.Equal("chase", host.Module.GameOptions.DefaultViewChoice);
        StepX(host, 1);
        Assert.Equal("cockpit", host.Module.GameOptions.DefaultViewChoice);

        // The third row is the original's own Auto Head Turn checkbox, which reads OFF while
        // nothing is saved. An unset field leaves the headLook.autohead config key deciding, and
        // that ships off.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.AutoHeadTurnKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.AutoHeadTurnChoice);
        Accept(host);
        Assert.True(host.Module.GameOptions.AutoHeadTurnChoice);
        StepX(host, 1);
        Assert.False(host.Module.GameOptions.AutoHeadTurnChoice);
        StepX(host, 1);
        Assert.True(host.Module.GameOptions.AutoHeadTurnChoice);

        // The fourth row is the remake-only Next Target checkbox, straight under the head turn.
        // The page offers no menu presentation row, the command line alone choosing one. Accept
        // flips it, and a sideways step is the same flip, so the row is walkable either way.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.NearestAfterKillKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.NearestAfterKillChoice);
        Accept(host);
        Assert.True(host.Module.GameOptions.NearestAfterKillChoice);
        StepX(host, 1);
        Assert.False(host.Module.GameOptions.NearestAfterKillChoice);
        StepX(host, 1);
        Assert.True(host.Module.GameOptions.NearestAfterKillChoice);

        // The remake-only Target Ahead dropdown, the decoded range rule while nothing is saved.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.CrosshairPickKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.Choice(CSVM.Utils.CrosshairPickSetting.Lookup));
        StepX(host, 1);
        Assert.Equal(CSVM.Utils.CrosshairPickSetting.Angle, host.Module.GameOptions.Choice(CSVM.Utils.CrosshairPickSetting.Lookup));

        // The next row is the rumble toggle, which reads ON while nothing is saved, so its first
        // press is the one that turns it off.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.RumbleKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.RumbleChoice);
        Accept(host);
        Assert.False(host.Module.GameOptions.RumbleChoice);
        StepX(host, 1);
        Assert.True(host.Module.GameOptions.RumbleChoice);

        // The aim assist, Original while nothing is saved, Off before it and Strong after it.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.AimAssistKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.AimAssistChoice);
        Assert.Equal("Original", Row(host, OriginalGameOptionsPage.AimAssistKey).Label);
        StepX(host, -1);
        Assert.Equal("off", host.Module.GameOptions.AimAssistChoice);
        StepX(host, 1);
        StepX(host, 1);
        Assert.Equal("strong", host.Module.GameOptions.AimAssistChoice);
        Assert.Equal("Strong", Row(host, OriginalGameOptionsPage.AimAssistKey).Label);

        // The zeppelin guns, a plane's rate while nothing is saved, then half of it.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.ZeppelinGunsKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.ZeppelinGunsChoice);
        StepX(host, 1);
        Assert.Equal("half", host.Module.GameOptions.ZeppelinGunsChoice);

        // The lead marker, off while nothing is saved.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.LeadMarkerKey, host.FocusedKey);
        Accept(host);
        Assert.True(host.Module.GameOptions.LeadMarkerChoice);

        // The remake-only throttle plate, off while nothing is saved.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.ThrottlePlateKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.ThrottlePlateChoice);
        Accept(host);
        Assert.True(host.Module.GameOptions.ThrottlePlateChoice);

        // The remake-only HUD mode beside it, Full while nothing is saved, and a sideways step takes Minimal.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.HudModeKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.HudModeChoice);
        Assert.Equal("Full", Row(host, OriginalGameOptionsPage.HudModeKey).Label);
        StepX(host, 1);
        Assert.Equal("minimal", host.Module.GameOptions.HudModeChoice);

        // The remake-only HUD layout under it, Original while nothing is saved, and a sideways step takes Sides.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.HudLayoutKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.HudLayoutChoice);
        Assert.Equal("Original", Row(host, OriginalGameOptionsPage.HudLayoutKey).Label);
        StepX(host, 1);
        Assert.Equal("sides", host.Module.GameOptions.HudLayoutChoice);

        // The remake-only instruments and horizon gauge, New and Horizon while nothing is saved.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.InstrumentsKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.Choice(InstrumentsSetting.Lookup));
        Assert.Equal("New", Row(host, OriginalGameOptionsPage.InstrumentsKey).Label);
        StepX(host, 1);
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.HorizonGaugeKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.Choice(HorizonGaugeSetting.Lookup));
        Assert.Equal("Horizon", Row(host, OriginalGameOptionsPage.HorizonGaugeKey).Label);
        StepX(host, 1);

        // The remake-only spyglass size, 100% while nothing is saved, and a sideways step takes 125%.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.SpyglassScaleKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.Choice(SpyglassScaleSetting.Lookup));
        Assert.Equal("100%", Row(host, OriginalGameOptionsPage.SpyglassScaleKey).Label);
        StepX(host, 1);
        Assert.Equal("125", host.Module.GameOptions.Choice(SpyglassScaleSetting.Lookup));

        // The remake-only bracket size under it, 100% while nothing is saved, and a sideways step takes 125%.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.BracketScaleKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.Choice(BracketScaleSetting.Lookup));
        Assert.Equal("100%", Row(host, OriginalGameOptionsPage.BracketScaleKey).Label);
        StepX(host, 1);
        Assert.Equal("125", host.Module.GameOptions.Choice(BracketScaleSetting.Lookup));

        // The remake-only zoom keeper, ON while nothing is saved, so its first press turns it off.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.KeepCameraZoomKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.KeepCameraZoomChoice);
        Accept(host);
        Assert.False(host.Module.GameOptions.KeepCameraZoomChoice);

        // The remake-only Capture the Flag markers, ON while nothing is saved, so its first press turns it off.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.FlagMarksKey, host.FocusedKey);
        Accept(host);

        // The remake-only Reduce Flashing, OFF while nothing is saved, so its first press turns it on.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.ReduceFlashingKey, host.FocusedKey);
        Accept(host);

        // The remake-only Head Tracking, OFF while nothing is saved.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.HeadTrackingKey, host.FocusedKey);

        // The remake-only Hide Others' Decals, OFF while nothing is saved, so its first press hides them.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.OthersDecalsKey, host.FocusedKey);
        Accept(host);

        // The remake-only Pilot Stats, ON while nothing is saved, so its first press turns them off.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.PilotStatsKey, host.FocusedKey);
        Accept(host);

        // The remake-only Modding Folder row, Off while nothing is saved and nothing is offered.
        Down(host);
        Assert.Equal(OriginalGameOptionsPage.ModFolderKey, host.FocusedKey);
        Assert.Null(host.Module.GameOptions.ModFolderChoice);
        Assert.Equal("Off", Row(host, OriginalGameOptionsPage.ModFolderKey).Label);

        Down(host);
        Assert.Equal(OriginalGameOptionsPage.AcceptKey, host.FocusedKey);
        var exit = Assert.IsType<OptionsApplyExit>(Accept(host));
        Assert.Equal("strong", exit.AimAssist);
        Assert.True(exit.LeadMarker);
        Assert.True(exit.ThrottlePlate);
        Assert.Equal("minimal", exit.HudMode);
        Assert.Equal("sides", exit.HudLayout);
        Assert.Equal(InstrumentsSetting.Original, exit.Words[InstrumentsSetting.Lookup]);
        Assert.Equal(HorizonGaugeSetting.HorizonCompass, exit.Words[HorizonGaugeSetting.Lookup]);
        Assert.Equal("125", exit.Words[SpyglassScaleSetting.Lookup]);
        Assert.Equal("125", exit.Words[BracketScaleSetting.Lookup]);
        Assert.False(exit.KeepCameraZoom);
        Assert.Equal(FlagMarksSetting.Off, exit.Words[FlagMarksSetting.Lookup]);
        Assert.Equal(ReduceFlashingSetting.On, exit.Words[ReduceFlashingSetting.Lookup]);
        Assert.Equal(OthersDecalsSetting.Hide, exit.Words[OthersDecalsSetting.Lookup]);
        Assert.Equal(PilotStatsSetting.Off, exit.Words[PilotStatsSetting.Lookup]);
        Assert.True(exit.NearestAfterKill);
        Assert.True(exit.Rumble);
        Assert.Equal("cockpit", exit.DefaultView);
        Assert.True(exit.AutoHeadTurn);
        // The graphics word rides this page's apply unchanged. It is the VIDEO page's row, and the
        // apply carries every saved choice whichever page sends it.
        Assert.Equal(GraphicsMode.Default, exit.Graphics);
        Assert.Equal("hard", exit.Difficulty);
        Assert.Null(exit.ModFolder);
    }

    [Fact]
    public void TheModdingFolderRowOffersTheSavedAndOfferedFoldersAndItsPickRidesTheExit()
    {
        string saved = System.IO.Path.GetFullPath(System.IO.Path.Combine(TestData.TempDir(), "mods"));
        string extracted = System.IO.Path.GetFullPath(System.IO.Path.Combine(TestData.TempDir(), "extracted"));
        var host = new OptionsHost(Measure);
        host.Module = new OriginalOptionsScreen(
            MenuLayoutReaderTests.OriginalLayout(), host, () => new OptionsDef { ModFolder = saved }, modFolders: () => new[] { extracted, saved });
        host.Module.GameOptions.OpenOn(OriginalGameOptionsPage.ModFolderKey);

        Assert.Equal(saved, host.Module.GameOptions.ModFolderChoice);
        Assert.Equal("mods", Row(host, OriginalGameOptionsPage.ModFolderKey).Label);
        Accept(host);
        Assert.Equal(new[] { "Off", "mods", "extracted", OriginalGameOptionsPage.ChooseFolderWord }, host.Rows.Select(r => r.Label));
        Down(host);
        Accept(host);
        Assert.Equal(extracted, host.Module.GameOptions.ModFolderChoice);
        // A sideways step wraps past the picker's item, which only the open list offers.
        StepX(host, 1);
        Assert.Null(host.Module.GameOptions.ModFolderChoice);
        StepX(host, -1);
        Assert.Equal(extracted, host.Module.GameOptions.ModFolderChoice);
        Assert.False(host.Module.GameOptions.TakeFolderRequest());
        Assert.Equal(extracted, ((IOriginalOptionsForm)host.Module).Apply().ModFolder);
    }

    [Fact]
    public void ChooseFolderAsksForTheDialogAndAPickedFolderIsStagedOfferedAndApplied()
    {
        string empty = System.IO.Path.GetFullPath(System.IO.Path.Combine(TestData.TempDir(), "newmod"));
        System.IO.Directory.CreateDirectory(empty);
        string filled = System.IO.Path.GetFullPath(System.IO.Path.Combine(TestData.TempDir(), "filled"));
        System.IO.Directory.CreateDirectory(filled);
        System.IO.File.WriteAllText(System.IO.Path.Combine(filled, "messages.json"), "{}");
        var host = new OptionsHost(Measure);
        host.Module = new OriginalOptionsScreen(MenuLayoutReaderTests.OriginalLayout(), host, () => new OptionsDef());
        host.Module.GameOptions.OpenOn(OriginalGameOptionsPage.ModFolderKey);

        Accept(host);
        Assert.Equal(new[] { "Off", OriginalGameOptionsPage.ChooseFolderWord }, host.Rows.Select(r => r.Label));
        Down(host);
        Accept(host);
        Assert.Null(host.Module.GameOptions.OpenOption);
        Assert.Null(host.Module.GameOptions.ModFolderChoice);
        Assert.True(host.Module.GameOptions.TakeFolderRequest());
        Assert.False(host.Module.GameOptions.TakeFolderRequest());

        // An empty folder warns and is taken all the same; a folder of output does not warn.
        Assert.Contains("holds no unzbd output", host.Module.GameOptions.TakeFolder(empty + System.IO.Path.DirectorySeparatorChar));
        Assert.Equal(empty, host.Module.GameOptions.ModFolderChoice);
        Assert.Equal("newmod", Row(host, OriginalGameOptionsPage.ModFolderKey).Label);
        Assert.Null(host.Module.GameOptions.TakeFolder(filled));
        Assert.Equal(filled, ((IOriginalOptionsForm)host.Module).Apply().ModFolder);

        // Both stay offered once Off is staged and once the page reopens on the saved options.
        StepX(host, -2);
        Assert.Null(host.Module.GameOptions.ModFolderChoice);
        host.Module.GameOptions.OpenOn(OriginalGameOptionsPage.ModFolderKey);
        Accept(host);
        Assert.Equal(new[] { "Off", "newmod", "filled", OriginalGameOptionsPage.ChooseFolderWord }, host.Rows.Select(r => r.Label));
    }

    [Fact]
    public void EditCustomEndsTheHudLayoutListAsksForTheEditorOnceAndStagesCustomOnlyOnASave()
    {
        var host = Host();
        host.Module.GameOptions.OpenOn(OriginalGameOptionsPage.HudLayoutKey);
        StepX(host, 1);
        Assert.Equal("sides", host.Module.GameOptions.HudLayoutChoice);

        Accept(host);
        Assert.Equal(new[] { "Original", "Sides", "Custom", OriginalGameOptionsPage.EditLayoutWord }, host.Rows.Select(r => r.Label));
        Down(host);
        Down(host);
        Assert.False(host.Module.GameOptions.TakeEditRequest());
        Accept(host);
        Assert.Null(host.Module.GameOptions.OpenOption);
        Assert.True(host.Module.GameOptions.TakeEditRequest());
        Assert.False(host.Module.GameOptions.TakeEditRequest());

        // The pick stages nothing, so a cancelled edit leaves the row and the staged exit on Sides.
        Assert.Equal("sides", host.Module.GameOptions.HudLayoutChoice);
        Assert.Equal("sides", host.Module.GameOptions.Staged().HudLayout);

        // A saved edit stages Custom, which the exit then carries.
        host.Module.GameOptions.TakeSavedCustom();
        Assert.Equal("custom", host.Module.GameOptions.Staged().HudLayout);

        // A sideways step wraps past the editor's item, which only the open list offers.
        StepX(host, 1);
        Assert.Equal("original", host.Module.GameOptions.HudLayoutChoice);
        Assert.False(host.Module.GameOptions.TakeEditRequest());
    }

    [Fact]
    public void CancelChangesAndBackBothDropTheEditsAndReturnToPreferences()
    {
        var host = Host();
        host.Module.GameOptions.Open();
        StepX(host, 1);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Hard, host.Module.GameOptions.DifficultyChoice);
        Down(host);
        StepX(host, 1);
        Assert.Equal("cockpit", host.Module.GameOptions.DefaultViewChoice);
        Down(host);
        StepX(host, 1);
        Assert.True(host.Module.GameOptions.AutoHeadTurnChoice);
        Down(host);
        StepX(host, 1);
        Assert.True(host.Module.GameOptions.NearestAfterKillChoice);
        Down(host);
        Down(host);
        StepX(host, 1);
        Assert.False(host.Module.GameOptions.RumbleChoice);

        while (host.FocusedKey != OriginalGameOptionsPage.AcceptKey)
        {
            Down(host);
        }

        MoveX(host, 1);
        Assert.Equal(OriginalGameOptionsPage.CancelKey, host.FocusedKey);
        Assert.Null(Accept(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Normal, host.Module.GameOptions.DifficultyChoice);
        Assert.Null(host.Module.GameOptions.NearestAfterKillChoice);
        Assert.Null(host.Module.GameOptions.RumbleChoice);
        Assert.Null(host.Module.GameOptions.DefaultViewChoice);
        Assert.Null(host.Module.GameOptions.AutoHeadTurnChoice);

        // Back on the open list closes it; the next Back is CANCEL CHANGES.
        host.Module.GameOptions.Open();
        Accept(host);
        Assert.Equal(OriginalGameOptionsPage.DifficultyKey, host.Module.GameOptions.OpenOption);
        // The open list is only as tall as its own items: three tiers, three rows, and the panel
        // under them no taller. That is how the original draws a list shorter than its box allows.
        var open = Assert.Single(Compose(host).Overlays);
        Assert.Equal(3, open.Lines.Count);
        Assert.Equal(3f * 17f, open.Fills[0].Height);
        Assert.True(Back(host));
        Assert.Null(host.Module.GameOptions.OpenOption);
        Assert.Equal(OriginalScreen.GameOptions, host.Screen);
        Assert.True(Back(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
    }

    /// <summary>The AUDIO page opens on the saved mix with Master focused. A sideways step moves
    /// the focused level and clamps rather than wrapping. ACCEPT CHANGES leaves as the one apply
    /// exit, carrying the four levels beside the settings the page never showed.</summary>
    [Fact]
    public void TheAudioPageMovesALevelAndAppliesTheMixAsOneExit()
    {
        var saved = new OptionsDef
        {
            AudioMaster = 80, AudioMusic = 20, AudioEffects = 55, AudioVoice = 5,
            Difficulty = "hard", VSync = "120",
        };
        var host = Host(() => saved);
        host.Module.Audio.Open();

        // The page opens on the saved mix, not on the shipped defaults.
        Assert.Equal(OriginalScreen.Audio, host.Screen);
        Assert.Equal(OriginalAudioPage.MasterKey, host.FocusedKey);
        Assert.Equal(80, host.Module.Audio.MasterChoice);
        Assert.Equal(20, host.Module.Audio.MusicChoice);
        Assert.Equal(55, host.Module.Audio.EffectsChoice);
        Assert.Equal(5, host.Module.Audio.VoiceChoice);

        // A sideways step moves the focused level by the control's own step. It clamps at silence
        // instead of wrapping to full, which is what every other stepped row on this shell does.
        StepX(host, 1);
        Assert.Equal(85, host.Module.Audio.MasterChoice);
        Down(host);
        Down(host);
        Down(host);
        Assert.Equal(OriginalAudioPage.VoiceKey, host.FocusedKey);
        StepX(host, -1);
        Assert.Equal(0, host.Module.Audio.VoiceChoice);
        StepX(host, -1);
        Assert.Equal(0, host.Module.Audio.VoiceChoice);

        // Accept on a slider is a no-op: the level moves under the pointer or by a step alone.
        Accept(host);
        Assert.Equal(0, host.Module.Audio.VoiceChoice);

        // The two switches under the levels. A press flips the sound mode off its never-set
        // Enhanced, and an untouched Hit Confirm follows it off. A sideways step turns it back on.
        Down(host);
        Assert.Equal(OriginalAudioPage.SoundModeKey, host.FocusedKey);
        Assert.Null(host.Module.Audio.SoundModeChoice);
        Accept(host);
        Assert.Equal(SoundModeSetting.Original, host.Module.Audio.SoundModeChoice);
        Down(host);
        Assert.Equal(OriginalAudioPage.HitConfirmKey, host.FocusedKey);
        Assert.Null(host.Module.Audio.HitConfirmChoice);
        StepX(host, 1);
        Assert.True(host.Module.Audio.HitConfirmChoice);

        Down(host);
        Assert.Equal(OriginalAudioPage.AcceptKey, host.FocusedKey);
        var exit = Assert.IsType<OptionsApplyExit>(Accept(host));
        Assert.Equal(85, exit.AudioMaster);
        Assert.Equal(20, exit.AudioMusic);
        Assert.Equal(55, exit.AudioEffects);
        Assert.Equal(0, exit.AudioVoice);
        Assert.Equal(SoundModeSetting.Original, exit.SoundMode);
        Assert.True(exit.HitConfirm);
        // The settings this page never showed ride the apply unchanged, read back when it opened.
        Assert.Equal("hard", exit.Difficulty);
        Assert.Equal("120", exit.VSync);
    }

    /// <summary>A level the options file has never carried opens the row on the shipped default.
    /// CANCEL CHANGES and Back both leave with the edits dropped.</summary>
    [Fact]
    public void TheAudioPageOpensOnTheShippedDefaultsAndDropsAnEditOnCancelAndOnBack()
    {
        var host = Host();
        host.Module.Audio.Open();
        Assert.Null(host.Module.Audio.MasterChoice);
        Assert.Equal(AudioMix.DefaultMaster, Row(host, OriginalAudioPage.MasterKey).Slider!.Value);
        Assert.Equal(AudioMix.DefaultMusic, Row(host, OriginalAudioPage.MusicKey).Slider!.Value);
        Assert.Equal(AudioMix.DefaultEffects, Row(host, OriginalAudioPage.EffectsKey).Slider!.Value);
        Assert.Equal(AudioMix.DefaultVoice, Row(host, OriginalAudioPage.VoiceKey).Slider!.Value);

        Down(host);
        StepX(host, -1);
        Assert.Equal(AudioMix.DefaultMusic - SliderControl.KeyStep, host.Module.Audio.MusicChoice);
        Down(host);
        Down(host);
        Down(host);
        MoveX(host, 1);
        Assert.Equal(OriginalAudioPage.CancelKey, host.FocusedKey);
        Assert.Null(Accept(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
        Assert.Null(host.Module.Audio.MusicChoice);

        host.Module.Audio.Open();
        // A step at an end moves nothing, so it writes nothing and the level is still never set.
        StepX(host, 1);
        Assert.Null(host.Module.Audio.MasterChoice);
        StepX(host, -1);
        Assert.Equal(95, host.Module.Audio.MasterChoice);
        Assert.True(Back(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
        Assert.Null(host.Module.Audio.MasterChoice);
    }

    /// <summary>The AUDIO page's live preview as the module states it. While the page is open it
    /// names the four levels it stands at, and off the page it names no mix at all. It names the
    /// level a frame moved only on the frames that moved one. A host cannot sound a category once
    /// per pointer frame of a drag.</summary>
    [Fact]
    public void TheAudioPageStatesItsMixWhileOpenAndNamesAMovedLevelOnlyWhenOneMoved()
    {
        var host = Host();
        Assert.Null(host.Module.Audio.PreviewMix);
        host.Module.Audio.Open();
        Assert.Equal(
            new AudioLevels(AudioMix.DefaultMaster, AudioMix.DefaultMusic, AudioMix.DefaultEffects, AudioMix.DefaultVoice),
            host.Module.Audio.PreviewMix);
        Assert.Equal(MenuMixLevel.None, host.Module.Audio.TakeMoved());

        // A sideways step on the Effects row names Effects, and names it once. The moved level is
        // taken rather than read, so a second ask cannot sound the same move again.
        Down(host);
        Down(host);
        Assert.Equal(OriginalAudioPage.EffectsKey, host.FocusedKey);
        StepX(host, -1);
        Assert.Equal(MenuMixLevel.Effects, host.Module.Audio.TakeMoved());
        Assert.Equal(MenuMixLevel.None, host.Module.Audio.TakeMoved());
        Assert.Equal(AudioMix.DefaultEffects - SliderControl.KeyStep, host.Module.Audio.PreviewMix!.Value.Effects);

        // A drag: the frame that takes hold moves the level and names it. A held frame at the same
        // point moves nothing and names nothing. The same holds at the far end of the track.
        var row = Row(host, OriginalAudioPage.EffectsKey);
        float left = row.X + 1f;
        float right = row.X + row.Width - 1f;
        Drag(host, left, row.Y + 5f, pressed: true, clicked: true);
        Assert.Equal(AudioMix.MinLevel, host.Module.Audio.EffectsChoice);
        Assert.Equal(MenuMixLevel.Effects, host.Module.Audio.TakeMoved());
        Drag(host, left, row.Y + 5f, pressed: true);
        Assert.Equal(MenuMixLevel.None, host.Module.Audio.TakeMoved());
        Drag(host, right, row.Y + 5f, pressed: true);
        Assert.Equal(AudioMix.MaxLevel, host.Module.Audio.EffectsChoice);
        Assert.Equal(MenuMixLevel.Effects, host.Module.Audio.TakeMoved());
        Drag(host, right, row.Y + 5f, pressed: true);
        Assert.Equal(MenuMixLevel.None, host.Module.Audio.TakeMoved());
        Assert.Equal(AudioMix.MaxLevel, host.Module.Audio.PreviewMix!.Value.Effects);

        // And off the page there is no mix to apply, which is what drops the preview whichever door
        // the page was left by.
        Assert.True(Back(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
        Assert.Null(host.Module.Audio.PreviewMix);
    }

    /// <summary>The AUDIO page over its own section: four sliders in the section's slider column,
    /// each on its own authored line. The pitch is uneven, so a first row and one pitch would
    /// misplace the rows below the second. The Master row stands on the In-Game Music line at the
    /// slider offset, not at that row's checkbox corner. The two plaques stand under them.
    /// </summary>
    [Fact]
    public void TheAudioPageIsComposedOverItsSectionsOwnRowShape()
    {
        var host = Host();
        host.Module.Audio.Open();

        // Each row is the authored slot inset by 0, -10, 1 and -10. That is 137 wide of press
        // region over a three-pixel line, at the slider column and 26 pixels under its own title.
        var master = Row(host, OriginalAudioPage.MasterKey);
        Assert.Equal((130f, 266f, 170f, 23f), Rect(master));
        Assert.Equal((130f, 326f, 170f, 23f), Rect(Row(host, OriginalAudioPage.MusicKey)));
        Assert.Equal((130f, 381f, 170f, 23f), Rect(Row(host, OriginalAudioPage.EffectsKey)));
        Assert.Equal((130f, 431f, 170f, 23f), Rect(Row(host, OriginalAudioPage.VoiceKey)));
        // The two switches stand under Voice, and the plaques move down by what they would reach into.
        Assert.Equal(458f, Row(host, OriginalAudioPage.SoundModeKey).Y);
        Assert.Equal(OriginalRowKind.Radio, Row(host, OriginalAudioPage.HitConfirmKey).Kind);
        Assert.Equal((200f, 504f, 240f, 50f), Rect(Row(host, OriginalAudioPage.AcceptKey)));

        var board = Compose(host);
        // The logo and the plate are the backdrop, not pictures. A board draws its fills between
        // the two layers, so a plate among the pictures would bury the focused row's own mark. The
        // page would then show no focus at all. The flag under them is the shell's own movie layer.
        Assert.Equal(new[] { "PM_Logo.png", "PP_ApBack.png" }, board.Backdrop.Select(p => p.Art.Name));
        Assert.DoesNotContain(board.Pictures, p => p.Art.Name is "PM_Logo.png" or "PP_ApBack.png");
        Assert.Contains(board.Lines, l => l.Text == "AUDIO" && l.X == 120f && l.Justify == BoardJustify.Center);
        Assert.Contains(board.Lines, l => l.Text == "Master" && l.X == 130f && l.Y == 250f && l.Width == 112f);
        Assert.Contains(board.Lines, l => l.Text == "Set the overall volume of all sounds."
            && l.X == 340f && l.Y == 260f && l.Width == 310f);
        Assert.Contains(board.Lines, l => l.Text == "Music Volume" && l.X == 130f && l.Y == 310f && l.Width == 170f);
        Assert.Contains(board.Lines, l => l.Text == "Effects Volume" && l.X == 130f && l.Y == 365f && l.Width == 170f);
        Assert.Contains(board.Lines, l => l.Text == "Voice Volume" && l.X == 130f && l.Y == 415f && l.Width == 170f);
        Assert.Contains(board.Lines, l => l.Text == "Enhanced Sound" && l.X == 130f);
        Assert.Contains(board.Lines, l => l.Text == "Hit Confirm" && l.X == 130f);
        Assert.Equal(13, board.Lines.Count(l => l.Row < 0));

        // The focused row is marked twice and the others not at all. There is an outline around the
        // row the page opens on, and that row's title alone in the focused ink. Both halves are
        // asserted because either alone is a mark a player at a pad can miss.
        Assert.Equal(
            new[] { (130f, 266f, 170f, 23f) },
            board.Fills.Where(f => f.Border).Select(f => (f.X, f.Y, f.Width, f.Height)));
        Assert.Contains(board.Lines, l => l.Text == "Master" && l.Ink == BoardInk.RowFocused);
        Assert.All(
            new[] { "Music Volume", "Effects Volume", "Voice Volume" },
            title => Assert.Contains(board.Lines, l => l.Text == title && l.Ink == BoardInk.Row));

        // And the mark follows the cursor rather than sticking to the first row.
        Down(host);
        var moved = Compose(host);
        Assert.Equal(
            new[] { (130f, 326f, 170f, 23f) },
            moved.Fills.Where(f => f.Border).Select(f => (f.X, f.Y, f.Width, f.Height)));
        Assert.Contains(moved.Lines, l => l.Text == "Music Volume" && l.Ink == BoardInk.RowFocused);
        Assert.Contains(moved.Lines, l => l.Text == "Master" && l.Ink == BoardInk.Row);

        // The slot is drawn at the track's corner, the thumb at the level's own place on it. The
        // Master row authors no slider, so it draws the music slider's slot and thumb.
        Assert.DoesNotContain(board.Pictures, p => p.Art.Name.StartsWith("PF_B_Slider", StringComparison.Ordinal));
        var masterSlot = board.Pictures.Single(p => p.Art.Name == "PP_B_SliderSlot.png" && p.Y == 276f);
        Assert.Equal(130f, masterSlot.X);
        var masterThumb = board.Pictures.Single(p => p.Art.Name == "PP_B_Slider.png" && p.Y == 267f);
        Assert.Equal(258f, masterThumb.X);
        // The music row stands at its shipped default, that fraction of the 128-pixel run along its
        // slot. The Master thumb crosses the same run from 130 to 258.
        Assert.Equal(130f, board.Pictures.Single(p => p.Art.Name == "PP_B_SliderSlot.png" && p.Y == 336f).X);
        Assert.Equal(
            130f + (128f * AudioMix.DefaultMusic / AudioMix.MaxLevel),
            board.Pictures.Single(p => p.Art.Name == "PP_B_Slider.png" && p.Y == 327f).X,
            2);
    }

    /// <summary>The VIDEO page opens on the saved words with its first row focused. The checkbox
    /// under that flips the graphics word. ACCEPT CHANGES leaves as the one apply exit, carrying
    /// both display choices beside the two the Game Options page owns.</summary>
    [Fact]
    public void TheVideoPageFlipsEnhancedGraphicsAndAppliesItAsOneExit()
    {
        var host = Host();
        host.Module.Video.Open();

        Assert.Equal(OriginalScreen.Video, host.Screen);
        Assert.Equal(OriginalVideoPage.MonitorKey, host.FocusedKey);
        Assert.Null(host.Module.Video.MonitorChoice);
        Assert.Null(host.Module.Video.ResolutionChoice);
        Assert.Null(host.Module.Video.DisplayModeChoice);
        Assert.Null(host.Module.Video.VSyncChoice);
        Assert.Equal(GraphicsMode.Default, host.Module.Video.GraphicsChoice);

        // Five steps, not six: the size row is dead under the borderless default, which owns the
        // size. A dead row is out of the walk, and VR Mode waits under the window.
        Down(host);
        Down(host);
        Down(host);
        Down(host);
        Down(host);
        Assert.Equal(OriginalVideoPage.GraphicsKey, host.FocusedKey);
        Accept(host);
        Assert.Equal(GraphicsMode.EnhancedWord, host.Module.Video.GraphicsChoice);
        float graphicsY = Row(host, OriginalVideoPage.GraphicsKey).Y;
        Assert.Equal(4 + 2, Compose(host).Plaques.Single(p => p.Art.Name == "PP_B_Check8.png" && p.Y == graphicsY).Frame);

        // A sideways step takes the next word with wrap, as a Game Options row does.
        StepX(host, 1);
        Assert.Equal(GraphicsMode.Default, host.Module.Video.GraphicsChoice);
        StepX(host, 1);
        Assert.Equal(GraphicsMode.EnhancedWord, host.Module.Video.GraphicsChoice);

        // The walk past the window's foot scrolled it, View Distance taking the bottom line dead and
        // Monitor leaving the top one. Enhanced brings View Distance and Ocean Waves live.
        Assert.Equal(1, host.Module.Video.Top);
        Assert.False(Row(host, OriginalVideoPage.MonitorKey).Visible);
        MoveY(host, -1);
        Assert.Equal(OriginalVideoPage.WaterQualityKey, host.FocusedKey);
        MoveY(host, -1);
        Assert.Equal(OriginalVideoPage.ViewDistanceKey, host.FocusedKey);
        // Every row moved up one line: Shadow Quality now wears the Lighting Quality line's box.
        Assert.Equal((260f, 440f, 70f, 17f), Rect(Row(host, OriginalVideoPage.ShadowQualityKey)));

        // The wheel over the window scrolls it as well, clamped at either end, VR Mode on the bottom
        // line at the foot.
        Wheel(host, 200f, 300f, -1);
        Assert.Equal(0, host.Module.Video.Top);
        Assert.True(Row(host, OriginalVideoPage.MonitorKey).Visible);
        Wheel(host, 200f, 300f, 15);
        Assert.Equal(15, host.Module.Video.Top);
        Assert.True(Row(host, OriginalVideoPage.VrModeKey).Visible);
        Wheel(host, 200f, 300f, -14);
        Assert.Equal(1, host.Module.Video.Top);
        Assert.Equal(OriginalVideoPage.ViewDistanceKey, host.FocusedKey);

        // Up off the window's top line scrolls it back. The dead size row scrolls in under Display
        // Mode, so the press steps on past it to Monitor, and Down walks back to View Distance.
        for (int i = 0; i < 5; i++)
        {
            MoveY(host, -1);
        }

        Assert.Equal(OriginalVideoPage.DisplayModeKey, host.FocusedKey);
        MoveY(host, -1);
        Assert.Equal(OriginalVideoPage.MonitorKey, host.FocusedKey);
        Assert.Equal(0, host.Module.Video.Top);
        for (int i = 0; i < 6; i++)
        {
            Down(host);
        }

        Assert.Equal(OriginalVideoPage.ViewDistanceKey, host.FocusedKey);
        Assert.Equal(1, host.Module.Video.Top);

        // Down scrolls every dropdown under View Distance in, stopping on VR Mode where live, then crosses both checkboxes.
        // Under the window the column holds only value rows, so Down from the checkbox leaves for ACCEPT CHANGES, with
        // CANCEL CHANGES under it.
        for (int i = 0; i < (OperatingSystem.IsWindows() ? 16 : 15); i++)
        {
            Down(host);
        }

        Assert.Equal(OriginalVideoPage.GraphicsKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.CancelKey, host.FocusedKey);
        MoveY(host, -1);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        var exit = Assert.IsType<OptionsApplyExit>(Accept(host));
        Assert.Equal(GraphicsMode.EnhancedWord, exit.Graphics);
        Assert.Null(exit.VrMode);
        Assert.Null(exit.MonitorIndex);
        Assert.Null(exit.Resolution);
        Assert.Null(exit.DisplayMode);
        Assert.Null(exit.VSync);
        Assert.Null(exit.Words[RenderScaleSetting.Lookup]);
        Assert.Null(exit.Words[AntiAliasingSetting.Lookup]);
        Assert.Equal("normal", exit.Difficulty);
    }

    /// <summary>The VR Mode dropdown, the window's last row, opens on the saved choice. A sideways
    /// step flips it, and ACCEPT CHANGES carries it on the one apply exit. Off Windows it stands
    /// dead.</summary>
    [Fact]
    public void TheVideoPageVrModeRowFlipsAndRidesTheApply()
    {
        var host = Host(() => new OptionsDef { VrMode = true });
        host.Module.Video.Open();
        Assert.True(host.Module.Video.VrModeChoice);
        if (!OperatingSystem.IsWindows())
        {
            Assert.False(Row(host, OriginalVideoPage.VrModeKey).Enabled);
            return;
        }

        host.Module.Video.OpenOn(OriginalVideoPage.VrModeKey);
        Assert.Equal(OriginalVideoPage.VrModeKey, host.FocusedKey);
        Assert.Equal(15, host.Module.Video.Top);
        Assert.Equal("On", Row(host, OriginalVideoPage.VrModeKey).Label);
        StepX(host, 1);
        Assert.False(host.Module.Video.VrModeChoice);
        StepX(host, 1);
        Assert.True(host.Module.Video.VrModeChoice);
        StepX(host, 1);
        Assert.False(host.Module.Video.VrModeChoice);

        // Down past the dead Ocean Waves onto Enhanced Graphics, then ACCEPT CHANGES.
        Down(host);
        Assert.Equal(OriginalVideoPage.GraphicsKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        var exit = Assert.IsType<OptionsApplyExit>(Accept(host));
        Assert.False(exit.VrMode);
    }

    /// <summary>Under a live headset the two comfort rows take the Display Mode and V-Sync lines. Each
    /// opens on the saved word and steps with wrap, and the apply carries both beside the hidden rows'
    /// saved words, unchanged.</summary>
    [Fact]
    public void UnderAHeadsetTheComfortRowsStandInForDisplayModeAndVSync()
    {
        string windowed = DisplayWords.DisplayModes[0];
        string vsyncOff = DisplayWords.VSyncChoices[1];
        var host = Host(() => new OptionsDef { VrRenderScale = "70", DisplayMode = windowed, VSync = vsyncOff });
        host.Module.Video.Headset = () => true;
        host.Module.Video.Open();
        var keys = host.Rows.Select(r => r.Key).ToArray();
        Assert.DoesNotContain(OriginalVideoPage.DisplayModeKey, keys);
        Assert.DoesNotContain(OriginalVideoPage.VSyncKey, keys);
        Assert.True(Array.IndexOf(keys, OriginalVideoPage.VrVignetteKey) == 2 && Array.IndexOf(keys, OriginalVideoPage.VrRenderScaleKey) == 3,
            "the vignette stands on the third line and the render scale on the fourth");

        host.Module.Video.OpenOn(OriginalVideoPage.VrVignetteKey);
        Assert.Equal("Off", Row(host, OriginalVideoPage.VrVignetteKey).Label);
        StepX(host, 1);
        Assert.Equal("mild", host.Module.Video.VrVignetteChoice);
        Down(host);
        Assert.Equal(OriginalVideoPage.VrRenderScaleKey, host.FocusedKey);
        Assert.Equal("70%", Row(host, OriginalVideoPage.VrRenderScaleKey).Label);
        StepX(host, 1);
        Assert.Equal("80", host.Module.Video.VrRenderScaleChoice);
        StepX(host, -1);
        StepX(host, -1);
        Assert.Equal("60", host.Module.Video.VrRenderScaleChoice);

        var exit = ((IOriginalOptionsForm)host.Module).Apply();
        Assert.Equal("60", exit.VrRenderScale);
        Assert.Equal("mild", exit.VrVignette);
        Assert.Equal(windowed, exit.DisplayMode);
        Assert.Equal(vsyncOff, exit.VSync);

        host.Module.Video.Headset = () => false;
        host.Module.Video.Open();
        keys = host.Rows.Select(r => r.Key).ToArray();
        Assert.Contains(OriginalVideoPage.DisplayModeKey, keys);
        Assert.DoesNotContain(OriginalVideoPage.VrRenderScaleKey, keys);
    }

    /// <summary>The display-mode row: its list opens over the three words at the authored Viewing
    /// Range dropdown's own box. Picking one closes the list on it. ACCEPT CHANGES carries the
    /// store word rather than the label the row draws.</summary>
    [Fact]
    public void TheVideoPageDisplayModeRowPicksAWordAndCarriesItOnTheApply()
    {
        var host = Host();
        host.Module.Video.OpenOn(OriginalVideoPage.DisplayModeKey);
        Assert.Equal("Borderless", Row(host, OriginalVideoPage.DisplayModeKey).Label);

        // The list opens focused on the row's own word, the borderless default here, not on its first.
        Accept(host);
        Assert.Equal(OriginalVideoPage.DisplayModeKey, host.Module.Video.OpenOption);
        Assert.Equal(DisplayWords.DisplayModes.Count, host.Rows.Count);
        Assert.Equal((260f, 352f, 70f, 17f), Rect(host.Rows[0]));
        Down(host);
        Accept(host);
        Assert.Null(host.Module.Video.OpenOption);
        Assert.Equal(DisplayWords.Fullscreen, host.Module.Video.DisplayModeChoice);
        Assert.Equal("Fullscreen", Row(host, OriginalVideoPage.DisplayModeKey).Label);

        // A sideways step wraps past the last word back to the first, as every word row does.
        StepX(host, 1);
        Assert.Equal(DisplayWords.Windowed, host.Module.Video.DisplayModeChoice);
        StepX(host, 1);
        Assert.Equal(DisplayWords.Borderless, host.Module.Video.DisplayModeChoice);

        StepX(host, -1);
        Assert.Equal(DisplayWords.Windowed, host.Module.Video.DisplayModeChoice);

        // The checkbox is the column's last live row. Down leaves the value column for ACCEPT
        // CHANGES, whose centre lies below the checkbox's though its top stands level with it.
        Down(host);
        Down(host);
        Down(host);
        Down(host);
        Down(host);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.CancelKey, host.FocusedKey);
        MoveY(host, -1);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        var exit = Assert.IsType<OptionsApplyExit>(Accept(host));
        Assert.Equal(DisplayWords.Windowed, exit.DisplayMode);
    }

    /// <summary>The V-Sync row's dropdown: Accept opens the list over every choice at the row's own
    /// box. Picking closes it on that word. Back closes an open list before it leaves the
    /// page.</summary>
    [Fact]
    public void TheVideoPageVSyncRowOpensItsListPicksAndCloses()
    {
        var host = Host();
        host.Module.Video.OpenOn(OriginalVideoPage.VSyncKey);
        Assert.Equal("Off", Row(host, OriginalVideoPage.VSyncKey).Label);

        // The list opens focused on the row's own word, the off default here, so two steps down
        // land on the third choice after it.
        Accept(host);
        Assert.Equal(OriginalVideoPage.VSyncKey, host.Module.Video.OpenOption);
        // Five words in the row's authored four-row window, so the list carries its two arrows
        // beside the five item rows. The rows narrow by the column those stand in.
        Assert.Equal(DisplayWords.VSyncChoices.Count + 2, host.Rows.Count);
        Assert.Equal((260f, 397f, 54f, 17f), Rect(host.Rows[0]));
        Down(host);
        Down(host);
        Accept(host);
        Assert.Null(host.Module.Video.OpenOption);
        Assert.Equal("120", host.Module.Video.VSyncChoice);
        Assert.Equal("120 FPS", Row(host, OriginalVideoPage.VSyncKey).Label);

        // Back on the open list closes it; the next Back is CANCEL CHANGES.
        Accept(host);
        Assert.Equal(OriginalVideoPage.VSyncKey, host.Module.Video.OpenOption);
        Assert.True(Back(host));
        Assert.Null(host.Module.Video.OpenOption);
        Assert.Equal(OriginalScreen.Video, host.Screen);
        Assert.True(Back(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
    }

    /// <summary>A leaf's list that fits the window its own row authors stands exactly as tall as
    /// its items. It carries no chrome: no arrows, no thumb, no column given up and nothing for
    /// the pointer to scroll.</summary>
    [Fact]
    public void AnOptionListInsideItsWindowIsAsTallAsItsItemsAndCarriesNoBar()
    {
        var host = Host();
        host.Module.GameOptions.Open();
        Accept(host);

        Assert.Equal(OriginalGameOptionsPage.DifficultyKey, host.Module.GameOptions.OpenOption);
        Assert.Equal(3, host.Rows.Count);
        Assert.All(host.Rows, r => Assert.Equal(OriginalRowKind.ListRow, r.Kind));
        Assert.All(host.Rows, r => Assert.True(r.Visible));
        // The fixture's box is 144 wide at x 135, and a list with nowhere to scroll keeps all of it.
        Assert.Equal((135f, 312f, 144f, 17f), Rect(host.Rows[0]));
        Assert.Empty(Lists(host));
        Assert.Empty(Box(host).Pictures);
    }

    /// <summary>A leaf's list longer than the window its own row authors. Every word is still a
    /// row, so the walk reaches it, and only the window's are drawn and hit. The arrows and the
    /// thumb stand inside the box's own right edge. A wheel step, an arrow press and a press on a
    /// hidden row each do what they should.</summary>
    [Fact]
    public void AnOptionListPastItsWindowScrollsOnItsOwnBarInsideTheBox()
    {
        var host = Host();
        host.Module.Video.OpenOn(OriginalVideoPage.VSyncKey);
        Accept(host);

        // Five words in the authored four-row window: five item rows, four of them visible.
        Assert.Equal(5, host.Rows.Count(r => r.Kind == OriginalRowKind.ListRow));
        Assert.Equal(4, host.Rows.Count(r => r.Kind == OriginalRowKind.ListRow && r.Visible));
        var up = Row(host, OriginalVideoPage.VSyncKey + ":up");
        var down = Row(host, OriginalVideoPage.VSyncKey + ":down");
        Assert.False(up.Enabled);
        Assert.True(down.Enabled);

        // The chrome stands inside the box, whose right edge is at 260 + 70. A 16-wide arrow stands
        // at its head and its foot, the thumb between them. The two arrow pictures and the thumb
        // ride the list's own panel.
        Assert.Equal((314f, 397f, 16f, 11f), Rect(up));
        Assert.Equal((314f, 454f, 16f, 11f), Rect(down));
        var window = Assert.Single(Lists(host)).Window;
        Assert.Equal(314f, window.ThumbX);
        Assert.Equal((260f, 397f, 70f, 68f), (window.X, window.Y, window.Width, window.Height));
        Assert.Equal(3, Box(host).Pictures.Count);

        // A wheel over the window moves it by a row, and the word that was outside it is the one
        // drawn. The up arrow then has somewhere to go and the down one does not.
        Wheel(host, window.X + 2f, window.Y + 2f, 1);
        Assert.True(Row(host, OriginalVideoPage.VSyncKey + ":4").Visible);
        Assert.False(Row(host, OriginalVideoPage.VSyncKey + ":0").Visible);
        Assert.True(Row(host, OriginalVideoPage.VSyncKey + ":up").Enabled);
        Assert.False(Row(host, OriginalVideoPage.VSyncKey + ":down").Enabled);

        // The up arrow puts the window back where it stood, and picks nothing on the way.
        var arrow = Row(host, OriginalVideoPage.VSyncKey + ":up");
        ClickAt(host, arrow.X + 2f, arrow.Y + 2f);
        Assert.False(Row(host, OriginalVideoPage.VSyncKey + ":4").Visible);
        Assert.Equal(OriginalVideoPage.VSyncKey, host.Module.Video.OpenOption);
        Assert.Null(host.Module.Video.VSyncChoice);

        // A press on the row outside the window lands on no row at all. That row is built for the
        // walk and hidden, so the list closes on nothing rather than picking the word under it.
        var hidden = Row(host, OriginalVideoPage.VSyncKey + ":4");
        Assert.False(hidden.Visible);
        Assert.Equal(string.Empty, HitTestKey(host, hidden.X + 2f, hidden.Y + 2f));
        ClickAt(host, hidden.X + 2f, hidden.Y + 2f);
        Assert.Null(host.Module.Video.OpenOption);
        Assert.Null(host.Module.Video.VSyncChoice);
    }

    /// <summary>CANCEL CHANGES and Back both leave the VIDEO page with every choice dropped: the
    /// page's own plaques are its two doors back to Preferences.</summary>
    [Fact]
    public void TheVideoPageDropsTheChoiceOnCancelAndOnBack()
    {
        var host = Host();
        host.Module.Video.Open();
        // The size row is dead under the borderless default, which owns the size, so the walk goes
        // from the monitor row straight onto Display Mode.
        Down(host);
        StepX(host, 1);
        Assert.Equal(DisplayWords.Fullscreen, host.Module.Video.DisplayModeChoice);
        Down(host);
        StepX(host, 1);
        Assert.Equal("60", host.Module.Video.VSyncChoice);
        Down(host);
        StepX(host, 1);
        Assert.Equal("125", host.Module.Video.Choice(RenderScaleSetting.Lookup));
        Down(host);
        StepX(host, 1);
        Assert.Equal(DisplayWords.AntiAliasingFxaa, host.Module.Video.Choice(AntiAliasingSetting.Lookup));
        Down(host);
        Accept(host);
        Assert.Equal(GraphicsMode.EnhancedWord, host.Module.Video.GraphicsChoice);
        // The checkbox is the column's foot, so Down leaves for ACCEPT CHANGES, then CANCEL CHANGES.
        Down(host);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.CancelKey, host.FocusedKey);
        Assert.Null(Accept(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
        Assert.Equal(GraphicsMode.Default, host.Module.Video.GraphicsChoice);
        Assert.Null(host.Module.Video.DisplayModeChoice);
        Assert.Null(host.Module.Video.VSyncChoice);
        Assert.Null(host.Module.Video.Choice(RenderScaleSetting.Lookup));
        Assert.Null(host.Module.Video.Choice(AntiAliasingSetting.Lookup));

        host.Module.Video.Open();
        Down(host);
        Down(host);
        Down(host);
        Down(host);
        Down(host);
        Assert.Equal(OriginalVideoPage.GraphicsKey, host.FocusedKey);
        Accept(host);
        Assert.Equal(GraphicsMode.EnhancedWord, host.Module.Video.GraphicsChoice);
        Assert.True(Back(host));
        Assert.Equal(OriginalScreen.Options, host.Screen);
        Assert.Equal(GraphicsMode.Default, host.Module.Video.GraphicsChoice);
    }

    /// <summary>The Anti-aliasing row follows the page's own graphics choice while nothing is
    /// saved. Picking FSR 2.2 pulls a scale above native down to 100. It also narrows the Render
    /// Scale list to the scales FSR 2.2 can run, on the page as it stands.</summary>
    [Fact]
    public void TheAntiAliasingRowNarrowsTheRenderScaleRowLive()
    {
        var saved = new OptionsDef { Words = { [RenderScaleSetting.Lookup] = "200" } };
        var host = Host(() => saved);
        host.Module.Video.OpenOn(OriginalVideoPage.AntiAliasingKey);
        Assert.Equal("Off", Row(host, OriginalVideoPage.AntiAliasingKey).Label);
        Assert.Equal("200%", Row(host, OriginalVideoPage.RenderScaleKey).Label);

        // A step back from the first word wraps onto the last, FSR 2.2.
        StepX(host, -1);
        Assert.Equal(DisplayWords.AntiAliasingFsr2, host.Module.Video.Choice(AntiAliasingSetting.Lookup));
        Assert.Equal("FSR 2.2", Row(host, OriginalVideoPage.AntiAliasingKey).Label);
        Assert.Equal("100", host.Module.Video.Choice(RenderScaleSetting.Lookup));
        Assert.Equal("100%", Row(host, OriginalVideoPage.RenderScaleKey).Label);
        Assert.Equal(new[] { "50", "67", "77", "100" }, host.Module.Video.Offered(RenderScaleSetting.Lookup));

        // Off again offers every scale, and leaves the clamped 100 where it stands.
        StepX(host, 1);
        Assert.Equal(DisplayWords.RenderScaleChoices, host.Module.Video.Offered(RenderScaleSetting.Lookup));
        Assert.Equal("100", host.Module.Video.Choice(RenderScaleSetting.Lookup));

        // With nothing saved the row reads the default of the graphics choice on the same page.
        saved.Words[RenderScaleSetting.Lookup] = null;
        host.Module.Video.OpenOn(OriginalVideoPage.GraphicsKey);
        Assert.Equal("Off", Row(host, OriginalVideoPage.AntiAliasingKey).Label);
        Accept(host);
        Assert.Equal(GraphicsMode.EnhancedWord, host.Module.Video.GraphicsChoice);
        Assert.Equal("TAA", Row(host, OriginalVideoPage.AntiAliasingKey).Label);
        Assert.Null(host.Module.Video.Choice(AntiAliasingSetting.Lookup));
    }

    /// <summary>The Shadow Quality row follows the page's own graphics choice. It is dead under
    /// Original, whose world casts no sun shadow, and live once the checkbox is ticked. A saved word shows
    /// back, a never-set row shows Ultra, and ACCEPT CHANGES carries the stepped word.</summary>
    [Fact]
    public void TheShadowQualityRowIsLiveUnderEnhancedAndCarriesItsWord()
    {
        var saved = new OptionsDef { Words = { [ShadowQualitySetting.Lookup] = ShadowQualitySetting.Medium } };
        var host = Host(() => saved);
        host.Module.Video.Open();
        Assert.False(Row(host, OriginalVideoPage.ShadowQualityKey).Enabled);
        Assert.Equal("Medium", Row(host, OriginalVideoPage.ShadowQualityKey).Label);

        saved.Words[ShadowQualitySetting.Lookup] = null;
        saved.GraphicsMode = GraphicsMode.EnhancedWord;
        host.Module.Video.OpenOn(OriginalVideoPage.ShadowQualityKey);
        Assert.Equal(OriginalVideoPage.ShadowQualityKey, host.FocusedKey);
        Assert.True(Row(host, OriginalVideoPage.ShadowQualityKey).Enabled);
        Assert.Equal("Ultra", Row(host, OriginalVideoPage.ShadowQualityKey).Label);
        Assert.Null(host.Module.Video.Choice(ShadowQualitySetting.Lookup));

        // Ultra is the last word, so a step right wraps onto Off and a step left comes back.
        StepX(host, 1);
        Assert.Equal(ShadowQualitySetting.Off, host.Module.Video.Choice(ShadowQualitySetting.Lookup));
        StepX(host, -1);
        StepX(host, -1);
        Assert.Equal(ShadowQualitySetting.High, host.Module.Video.Choice(ShadowQualitySetting.Lookup));
        Assert.Equal("High", Row(host, OriginalVideoPage.ShadowQualityKey).Label);

        // The shadow row is the window's foot. Down scrolls each row under it onto it, stopping on VR Mode
        // where it is live. It walks the two checkboxes under the window and leaves the value column for
        // ACCEPT and CANCEL CHANGES.
        Down(host);
        Assert.Equal(OriginalVideoPage.ViewDistanceKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.VegetationQualityKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.VegetationModelsKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.GroundCoverKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.CloudShadowsKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.ShadowDistanceKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.PostProcessingKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.VolumetricCloudsKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.CloudGlowKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.GlobalIlluminationKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.SpeedWispsKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.BrightTracersKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.TextureCompressionKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.PrepareTexturesKey, host.FocusedKey);
        if (OperatingSystem.IsWindows())
        {
            Down(host);
            Assert.Equal(OriginalVideoPage.VrModeKey, host.FocusedKey);
        }

        Down(host);
        Assert.Equal(OriginalVideoPage.WaterQualityKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.GraphicsKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        Down(host);
        Assert.Equal(OriginalVideoPage.CancelKey, host.FocusedKey);
        MoveY(host, -1);
        Assert.Equal(OriginalVideoPage.AcceptKey, host.FocusedKey);
        var exit = Assert.IsType<OptionsApplyExit>(Accept(host));
        Assert.Equal(ShadowQualitySetting.High, exit.Words[ShadowQualitySetting.Lookup]);
        Assert.Equal(GraphicsMode.EnhancedWord, exit.Graphics);
    }

    /// <summary>The Subtitles row stands only while a subtitle table is loaded, and its word rides
    /// the options file.</summary>
    [Fact]
    public void TheSubtitlesRowStandsOnlyWithASubtitleTable()
    {
        var before = CSVM.Extraction.Subtitles.Current;
        string dir = System.IO.Directory.CreateDirectory(
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "csvm-subtitles-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var host = Host();
            host.Module.GameOptions.Open();
            Assert.DoesNotContain(host.Rows, r => r.Key == OriginalGameOptionsPage.SubtitlesKey);

            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "c1.json"), "{\"a.wav\":{\"text\":\"Hello\"}}");
            CSVM.Extraction.Subtitles.Current = CSVM.Extraction.Subtitles.Open(dir, ".");
            host.Module.GameOptions.OpenOn(OriginalGameOptionsPage.SubtitlesKey);
            Assert.Equal("Low", Row(host, OriginalGameOptionsPage.SubtitlesKey).Label);
            StepX(host, 1);
            Assert.Equal(SubtitlesSetting.High, host.Module.GameOptions.SubtitlesChoice);
            Assert.Equal(SubtitlesSetting.High,
                OptionsStore.Deserialize(OptionsStore.Serialize(new OptionsDef { Subtitles = SubtitlesSetting.High }))!.Subtitles);
            Assert.Null(OptionsStore.Deserialize(OptionsStore.Serialize(new OptionsDef { Subtitles = "loud" }))!.Subtitles);
        }
        finally
        {
            CSVM.Extraction.Subtitles.Current = before;
            System.IO.Directory.Delete(dir, true);
        }
    }

    /// <summary>Opening a page shows back the saved words, not what this process resolved. A flag
    /// or the config key can have decided the running mode. The rows owe the player the choices
    /// their own ACCEPT CHANGES saved. The module never writes the options file.</summary>
    [Fact]
    public void TheRowsOpenOnTheSavedWords()
    {
        var saved = new OptionsDef
        {
            GraphicsMode = GraphicsMode.EnhancedWord,
            Difficulty = "hardest", VSync = "120", DisplayMode = DisplayWords.Fullscreen,
            Resolution = "1920x1080", MonitorIndex = "0", NearestAfterKill = true, Rumble = false,
        };
        var host = Host(() => saved);
        host.Module.GameOptions.Open();

        Assert.Equal(GraphicsMode.EnhancedWord, host.Module.Video.GraphicsChoice);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Hardest, host.Module.GameOptions.DifficultyChoice);
        Assert.True(host.Module.GameOptions.NearestAfterKillChoice);
        Assert.False(host.Module.GameOptions.RumbleChoice);
        // The option rows, none of them a menu presentation: the command line alone picks one.
        Assert.Equal(
            new[]
            {
                OriginalGameOptionsPage.DifficultyKey, OriginalGameOptionsPage.DefaultViewKey, OriginalGameOptionsPage.AutoHeadTurnKey,
                OriginalGameOptionsPage.NearestAfterKillKey, OriginalGameOptionsPage.CrosshairPickKey, OriginalGameOptionsPage.RumbleKey,
                OriginalGameOptionsPage.AimAssistKey, OriginalGameOptionsPage.ZeppelinGunsKey, OriginalGameOptionsPage.LeadMarkerKey,
                OriginalGameOptionsPage.ThrottlePlateKey, OriginalGameOptionsPage.HudModeKey,
                OriginalGameOptionsPage.HudLayoutKey, OriginalGameOptionsPage.InstrumentsKey,
                OriginalGameOptionsPage.HorizonGaugeKey, OriginalGameOptionsPage.SpyglassScaleKey,
                OriginalGameOptionsPage.BracketScaleKey,
                OriginalGameOptionsPage.KeepCameraZoomKey, OriginalGameOptionsPage.FlagMarksKey, OriginalGameOptionsPage.ReduceFlashingKey,
                OriginalGameOptionsPage.HeadTrackingKey, OriginalGameOptionsPage.OthersDecalsKey, OriginalGameOptionsPage.PilotStatsKey, OriginalGameOptionsPage.ModFolderKey,
                OriginalGameOptionsPage.AcceptKey, OriginalGameOptionsPage.CancelKey,
                OriginalGameOptionsPage.WindowKey + ":" + OriginalDropLists.UpSuffix,
                OriginalGameOptionsPage.WindowKey + ":" + OriginalDropLists.DownSuffix,
            },
            host.Rows.Select(r => r.Key));
        Assert.Equal("Hardest", Row(host, OriginalGameOptionsPage.DifficultyKey).Label);
        host.Module.Video.Open();
        Assert.Equal("120", host.Module.Video.VSyncChoice);
        Assert.Equal("120 FPS", Row(host, OriginalVideoPage.VSyncKey).Label);
        Assert.Equal(DisplayWords.Fullscreen, host.Module.Video.DisplayModeChoice);
        Assert.Equal("Fullscreen", Row(host, OriginalVideoPage.DisplayModeKey).Label);
        Assert.Equal("1920x1080", host.Module.Video.ResolutionChoice);
        Assert.Equal("1920x1080", Row(host, OriginalVideoPage.ResolutionKey).Label);
        Assert.Equal("0", host.Module.Video.MonitorChoice);
        Assert.Equal("Screen 0", Row(host, OriginalVideoPage.MonitorKey).Label);

        // A file that never set the fields opens the rows on the shipped defaults, each agreeing
        // with its own setting's fallback rule. That is off and borderless, not either vocabulary's
        // first word; the size list's project size, with no screen to ask; the standing screen.
        saved.GraphicsMode = null;
        saved.Difficulty = null;
        saved.NearestAfterKill = null;
        saved.Rumble = null;
        saved.VSync = null;
        saved.DisplayMode = null;
        saved.Resolution = null;
        saved.MonitorIndex = "9";
        host.Module.GameOptions.Open();
        Assert.Equal(GraphicsMode.Default, host.Module.Video.GraphicsChoice);
        Assert.Equal(CSVM.Flight.Hangar.Difficulty.Normal, host.Module.GameOptions.DifficultyChoice);
        Assert.Null(host.Module.GameOptions.NearestAfterKillChoice);
        Assert.Null(host.Module.GameOptions.RumbleChoice);
        host.Module.Video.Open();
        Assert.Null(host.Module.Video.VSyncChoice);
        Assert.Equal("Off", Row(host, OriginalVideoPage.VSyncKey).Label);
        Assert.Null(host.Module.Video.DisplayModeChoice);
        Assert.Equal("Borderless", Row(host, OriginalVideoPage.DisplayModeKey).Label);
        Assert.Null(host.Module.Video.ResolutionChoice);
        Assert.Equal(ResolutionSetting.ProjectSize, Row(host, OriginalVideoPage.ResolutionKey).Label);
        Assert.Equal("9", host.Module.Video.MonitorChoice);
        Assert.Equal("Screen 0", Row(host, OriginalVideoPage.MonitorKey).Label);
    }

    /// <summary>The graphics row's description owes no restart for either saved word, since the
    /// apply switches the running world.</summary>
    [Fact]
    public void TheGraphicsRowOwesNoRestart()
    {
        var saved = new OptionsDef { GraphicsMode = GraphicsMode.EnhancedWord };
        var host = Host(() => saved);
        host.Module.Video.Open();
        string enhanced = Compose(host).Lines.Single(l => l.Text.StartsWith("Select the lit world.", StringComparison.Ordinal)).Text;

        saved.GraphicsMode = GraphicsMode.Default;
        host.Module.Video.Open();
        string original = Compose(host).Lines.Single(l => l.Text.StartsWith("Select the lit world.", StringComparison.Ordinal)).Text;

        Assert.Equal(enhanced, original);
        Assert.DoesNotContain("restart", enhanced, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheGameOptionsPageIsComposedOverItsSectionsOwnRowShape()
    {
        var host = Host();
        host.Module.GameOptions.Open();

        // Row one's dropdown box at the authored Difficulty dropdown's corner and width, the Default
        // View row's one whole band down, then the two decoded plaques.
        Assert.Equal((135f, 295f, 144f, 17f), Rect(Row(host, OriginalGameOptionsPage.DifficultyKey)));
        Assert.Equal((135f, 355f, 144f, 17f), Rect(Row(host, OriginalGameOptionsPage.DefaultViewKey)));
        // The exit pair side by side on one line, ACCEPT left of CANCEL, which is the arrangement
        // this section authors and the film shows; the VIDEO page's own section stacks them instead.
        // Both stand one whole band below their authored 470, the band the plate grew by.
        Assert.Equal((200f, 532f, 240f, 50f), Rect(Row(host, OriginalGameOptionsPage.AcceptKey)));
        Assert.Equal((450f, 532f, 240f, 50f), Rect(Row(host, OriginalGameOptionsPage.CancelKey)));

        var board = Compose(host);
        // Backdrop, not pictures, for the reason the AUDIO page's own case states. A fill is drawn
        // between the layers, so a plate among the pictures buries every focus mark. It arrives as
        // four crops (head, row band twice, tail), this page holding more rows than the section has.
        Assert.Equal(new[] { "PM_Logo.png", "PP_GoBack.png", "PP_GoBack.png", "PP_GoBack.png", "PP_GoBack.png" },
            board.Backdrop.Select(p => p.Art.Name));
        Assert.Equal(
            new[] { (200f, 0f, 116f), (316f, 116f, 62f), (378f, 116f, 62f), (440f, 178f, 111f) },
            board.Backdrop.Skip(1).Select(p => (p.Y, p.Crop!.Value.Y, p.Crop!.Value.Height)));
        Assert.DoesNotContain(board.Pictures, p => p.Art.Name is "PM_Logo.png" or "PP_GoBack.png");
        Assert.Contains(board.Lines, l => l.Text == "GAME OPTIONS" && l.X == 120f && l.Justify == BoardJustify.Center);
        Assert.Contains(board.Lines, l => l.Text == "Difficulty" && l.X == 130f && l.Y == 280f && l.Width == 170f);
        // The descriptions stop short of the window's scroll column, as the VIDEO page's do.
        float descWidth = board.Lines.Single(l => l.Text == "Select the difficulty level for a solo campaign.").Width;
        Assert.InRange(descWidth, 280f, 300f);
        Assert.Contains(board.Lines, l => l.Text == "Select the difficulty level for a solo campaign." && l.X == 340f && l.Y == 290f);
        // Four rows of the seven stand in the window over a three-row section, and the plate grows one
        // band. Each row stands on a band of its own, its description on its own row's line.
        Assert.Contains(board.Lines, l => l.Text == "Default View" && l.X == 130f && l.Y == 340f && l.Width == 170f);
        Assert.Contains(board.Lines, l => l.Text == "Select your default view." && l.X == 340f && l.Y == 350f && l.Width == descWidth);
        // A checkbox row takes the narrower title box the head-turn row carries, in the dropdown
        // rows' own column and left-aligned there. It keeps a band of its own, and each title stands on its
        // box's centre line, a pixel under the row.
        Assert.Contains(board.Lines, l => l.Text == "Auto Head Turn" && l.X == 130f && l.Y == 401f
            && l.Width == 112f && l.Justify == BoardJustify.Left);
        // No row offers the menu presentation: the command line alone chooses it.
        Assert.DoesNotContain(board.Lines, l => l.Text is "Menu" or "Select the menu presentation.");
        Assert.Contains(board.Lines, l => l.Text == "Next Target" && l.X == 130f && l.Y == 461f
            && l.Width == 112f && l.Justify == BoardJustify.Left);
        Assert.Contains(board.Lines,
            l => l.Text == "Take the nearest target after a kill instead of the first of the list."
                && l.X == 340f && l.Y == 470f && l.Width == descWidth);
        // Four titles, four descriptions and the page's own tab title. Rumble and the two gun aids wait below.
        Assert.Equal(9, board.Lines.Count(l => l.Row < 0));
        Assert.DoesNotContain(board.Lines, l => l.Text is "Rumble" or "Aim Assist" or "Lead Marker");
        // The scroll column's two arrows on the window's right edge, the up one dead at the top.
        Assert.False(Row(host, OriginalGameOptionsPage.WindowKey + ":" + OriginalDropLists.UpSuffix).Enabled);
        Assert.True(Row(host, OriginalGameOptionsPage.WindowKey + ":" + OriginalDropLists.DownSuffix).Enabled);

        // The box is this page's focus mark, not standing chrome, so exactly one row carries it and
        // it is the focused one.
        Assert.Equal(
            new[] { (135f, 295f, 144f, 17f) },
            board.Fills.Where(f => f.Border).Select(f => (f.X, f.Y, f.Width, f.Height)));
        Down(host);
        Assert.Equal(
            new[] { (135f, 355f, 144f, 17f) },
            Compose(host).Fills.Where(f => f.Border).Select(f => (f.X, f.Y, f.Width, f.Height)));
    }

    /// <summary>The VIDEO page over its own section. The dropdowns stand at the authored Graphics,
    /// Resolution, Viewing Range and Effects Level boxes, and the checkbox at the authored Shadows
    /// box. Each title box stops at the control beside it and each description at the description
    /// column. The Shadows description wraps at the plaque column, since that authored row carries
    /// no width of its own. The Graphics title keeps its authored width, that row's title already
    /// stopping before the control beside it.</summary>
    [Fact]
    public void TheVideoPageIsComposedOverItsSectionsOwnRowShape()
    {
        var host = Host();
        host.Module.Video.Open();

        Assert.Equal((240f, 245f, 90f, 15f), Rect(Row(host, OriginalVideoPage.MonitorKey)));
        var resolution = Row(host, OriginalVideoPage.ResolutionKey);
        Assert.Equal((260f, 290f, 70f, 17f), Rect(resolution));
        // The size row keeps its authored geometry under the borderless default and draws dead.
        Assert.False(resolution.Enabled);
        Assert.Equal((260f, 335f, 70f, 17f), Rect(Row(host, OriginalVideoPage.DisplayModeKey)));
        Assert.Equal((260f, 380f, 70f, 17f), Rect(Row(host, OriginalVideoPage.VSyncKey)));
        Assert.Equal((260f, 402f, 70f, 17f), Rect(Row(host, OriginalVideoPage.RenderScaleKey)));
        // Anti-aliasing stands on the authored Lighting Quality line under Render Scale.
        Assert.Equal((260f, 440f, 70f, 17f), Rect(Row(host, OriginalVideoPage.AntiAliasingKey)));
        // Shadow Quality stands on the authored Texture Quality line, dead under the Original
        // default, whose world casts no sun shadow.
        var shadow = Row(host, OriginalVideoPage.ShadowQualityKey);
        Assert.Equal((260f, 465f, 70f, 17f), Rect(shadow));
        Assert.False(shadow.Enabled);
        // The two checkboxes keep the authored Clutter Detail and Shadows corners, Ocean Waves dead
        // under the Original default as Shadow Quality is.
        Assert.Equal((260f, 500f, 16f, 16f), Rect(Row(host, OriginalVideoPage.WaterQualityKey)));
        Assert.False(Row(host, OriginalVideoPage.WaterQualityKey).Enabled);
        Assert.Equal((260f, 540f, 16f, 16f), Rect(Row(host, OriginalVideoPage.GraphicsKey)));
        // VR Mode waits under the window, its last row, live on Windows alone.
        var vr = Row(host, OriginalVideoPage.VrModeKey);
        Assert.False(vr.Visible);
        Assert.Equal(OperatingSystem.IsWindows(), vr.Enabled);
        Assert.Equal((500f, 470f, 240f, 50f), Rect(Row(host, OriginalVideoPage.AcceptKey)));
        Assert.Equal((500f, 520f, 240f, 50f), Rect(Row(host, OriginalVideoPage.CancelKey)));

        var board = Compose(host);
        // Backdrop, not pictures, for the reason the AUDIO page's own case states. A board draws
        // its fills between the two layers, so a plate among the pictures buries every focus mark.
        Assert.Equal(new[] { "PM_Logo.png", "PP_VpBack.png" }, board.Backdrop.Select(p => p.Art.Name));
        Assert.DoesNotContain(board.Pictures, p => p.Art.Name is "PM_Logo.png" or "PP_VpBack.png");
        Assert.Contains(board.Lines, l => l.Text == "VIDEO" && l.X == 120f && l.Justify == BoardJustify.Center);
        Assert.Contains(board.Lines, l => l.Text == "Monitor" && l.X == 130f && l.Y == 245f && l.Width == 90f);
        Assert.Contains(board.Lines, l => l.Text.StartsWith("Select the monitor", StringComparison.Ordinal)
            && l.X == 350f && l.Y == 245f && l.Width == 292f);
        Assert.Contains(board.Lines, l => l.Text == "Resolution" && l.X == 130f && l.Y == 290f && l.Width == 130f);
        // The size row's description is the mode's, and nothing saved stands on the borderless
        // default, which owns the size.
        Assert.Contains(board.Lines, l => l.Text.StartsWith("Borderless runs at", StringComparison.Ordinal)
            && l.X == 350f && l.Y == 290f && l.Width == 292f);
        Assert.Contains(board.Lines, l => l.Text == "Display Mode" && l.X == 130f && l.Y == 335f && l.Width == 130f);
        Assert.Contains(board.Lines, l => l.Text.StartsWith("Select how the window sits", StringComparison.Ordinal)
            && l.X == 350f && l.Y == 335f && l.Width == 292f);
        Assert.Contains(board.Lines, l => l.Text == "V-Sync" && l.X == 130f && l.Y == 380f && l.Width == 130f);
        Assert.Contains(board.Lines, l => l.Text.StartsWith("Select the frame pacing.", StringComparison.Ordinal)
            && l.X == 350f && l.Y == 380f && l.Width == 292f);
        Assert.Contains(board.Lines, l => l.Text == "Render Scale" && l.X == 130f && l.Y == 402f && l.Width == 130f);
        Assert.Contains(board.Lines, l => l.Text.StartsWith("Render the world below native", StringComparison.Ordinal)
            && l.X == 350f && l.Y == 402f && l.Width == 292f);
        Assert.Contains(board.Lines, l => l.Text == "Anti-aliasing" && l.X == 130f && l.Y == 440f && l.Width == 130f);
        Assert.Contains(board.Lines, l => l.Text.StartsWith("Select how edges are smoothed.", StringComparison.Ordinal)
            && l.X == 350f && l.Y == 440f && l.Width == 292f);
        Assert.Contains(board.Lines, l => l.Text == "Shadow Quality" && l.X == 130f && l.Y == 465f && l.Width == 130f);
        Assert.Contains(board.Lines, l => l.Text == "Enhanced Graphics only."
            && l.X == 350f && l.Y == 465f && l.Width == 150f);
        Assert.Contains(board.Lines, l => l.Text == "Ocean Waves" && l.X == 130f && l.Y == 505f && l.Width == 130f);
        Assert.Contains(board.Lines, l => l.Text == "Enhanced Graphics" && l.X == 130f && l.Y == 545f && l.Width == 130f);
        Assert.Contains(board.Lines, l => l.Text == "Select the lit world."
            && l.X == 350f && l.Y == 545f && l.Width == 150f);
        // Every description is its first sentence alone, and View Distance, out of the window, draws
        // neither title nor description.
        Assert.DoesNotContain(board.Lines, l => l.Row < 0 && l.Text.Contains(". ", StringComparison.Ordinal));
        Assert.DoesNotContain(board.Lines, l => l.Text == "View Distance");
        Assert.Equal(19, board.Lines.Count(l => l.Row < 0));
        // The graphics checkbox draws unchecked and unfocused, the page opening on the monitor row:
        // the second of its eight frames.
        Assert.Equal(1, board.Plaques.Single(p => p.Art.Name == "PP_B_Check8.png" && p.Y == 540f).Frame);

        // The box marks the focused dropdown and no other, and it follows the cursor past the dead
        // size row onto the display mode's. Four rows further down it stands on the checkbox, a
        // plaque strip that takes no box at all, so the page draws none.
        Assert.Equal(
            new[] { (240f, 245f, 90f, 15f) },
            board.Fills.Where(f => f.Border).Select(f => (f.X, f.Y, f.Width, f.Height)));
        Down(host);
        Assert.Equal(
            new[] { (260f, 335f, 70f, 17f) },
            Compose(host).Fills.Where(f => f.Border).Select(f => (f.X, f.Y, f.Width, f.Height)));
        Down(host);
        Down(host);
        Down(host);
        Down(host);

        Assert.Equal(OriginalVideoPage.GraphicsKey, host.FocusedKey);
        Assert.Empty(Compose(host).Fills.Where(f => f.Border));
    }

    /// <summary>The dropdown window's scroll column ends on the widest description's right edge (the
    /// fixture's 350 + 310). The window's descriptions wrap short of it.
    /// The D rows' own arrows stand at its two ends, each live only towards more rows. Their thumb
    /// spans the seven rows that show of all there are. A click on the down arrow scrolls one line.</summary>
    [Fact]
    public void TheVideoDropdownWindowCarriesItsOwnScrollColumn()
    {
        var host = Host();
        host.Module.Video.Open();
        var up = Row(host, OriginalVideoPage.WindowKey + ":up");
        var down = Row(host, OriginalVideoPage.WindowKey + ":down");
        Assert.Equal(660f, up.X + up.Width);
        Assert.Equal(245f, up.Y);
        Assert.Equal(down.X, up.X);
        Assert.False(up.Enabled);
        Assert.True(down.Enabled);
        var window = Assert.Single(Lists(host)).Window;
        Assert.Equal(up.X, window.ThumbX);
        Assert.Equal(7f / 22f * window.TrackHeight, window.ThumbHeight, 3);
        var composed = Compose(host);
        Assert.Contains(composed.Pictures, p => p.X == window.ThumbX && p.Y == window.ThumbY);
        var monitorDesc = Assert.Single(composed.Lines, l => l.Y == 245f && l.X == 350f);
        Assert.True(monitorDesc.X + monitorDesc.Width <= up.X);

        Click(host, OriginalVideoPage.WindowKey + ":down");
        Assert.Equal(1, host.Module.Video.Top);
        Assert.True(Row(host, OriginalVideoPage.ViewDistanceKey).Visible);
        // Resolution stands on Monitor's line now but keeps its own box, not Monitor's wider one.
        Assert.Equal((260f, 245f, 70f, 17f), Rect(Row(host, OriginalVideoPage.ResolutionKey)));
        Assert.True(Row(host, OriginalVideoPage.WindowKey + ":up").Enabled);
        // Fourteen more clicks reach the foot, VR Mode on the bottom line, where down goes dead.
        for (int i = 0; i < 14; i++)
        {
            Click(host, OriginalVideoPage.WindowKey + ":down");
        }

        Assert.Equal(15, host.Module.Video.Top);
        Assert.True(Row(host, OriginalVideoPage.VrModeKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.WindowKey + ":down").Enabled);
        for (int i = 0; i < 15; i++)
        {
            Click(host, OriginalVideoPage.WindowKey + ":up");
        }

        Assert.Equal(0, host.Module.Video.Top);
    }

    [Fact]
    public void EveryActionBelongsToExactlyOneCategoryTab()
    {
        var seen = new Dictionary<InputAction, int>();
        foreach (var tab in OriginalKeysPage.ControlTabs)
        {
            foreach (var row in tab.Rows)
            {
                seen[row.Action] = seen.TryGetValue(row.Action, out int count) ? count + 1 : 1;
            }
        }

        foreach (var action in Enum.GetValues<InputAction>())
        {
            Assert.True(seen.TryGetValue(action, out int count) && count == 1,
                $"{action} is listed {(seen.TryGetValue(action, out int n) ? n : 0)} times across the seven tabs");
        }
    }

    [Fact]
    public void TheSixNamedTabsAreFlightActionsAndOtherHoldsWhatTheOriginalNeverBound()
    {
        var tabs = OriginalKeysPage.ControlTabs;
        Assert.Equal(7, tabs.Count);
        Assert.Equal(
            new[] { "Movement", "Throttle", "Weapons", "Targeting", "Views 1", "Views 2", "Other" },
            tabs.Select(t => t.Name).ToArray());
        for (int i = 0; i < 6; i++)
        {
            Assert.All(tabs[i].Rows, row => Assert.Equal(InputContext.Flight, row.Context));
        }

        var other = tabs[6].Rows;
        Assert.Contains(other, row => row.Context == InputContext.Menu);
        Assert.Contains(other, row => row.Context == InputContext.Camera);
        // Every menu and free-camera action, which the original binds on no page of its own.
        foreach (var context in new[] { InputContext.Menu, InputContext.Camera })
        {
            foreach (var action in DefaultBindings.ActionsIn(context))
            {
                Assert.Contains(other, row => row.Context == context && row.Action == action);
            }
        }
    }

    /// <summary>The Movement tab is the six attitude half-axes in the original page's own order.
    /// That order begins with Point Nose Down, not with the enum's first member
    /// (<c>OriginalScreenshots/Keybinds Movement.png</c>).</summary>
    [Fact]
    public void TheMovementTabIsTheSixAttitudeHalfAxesInTheOriginalsOrder()
    {
        Assert.Equal(
            new[]
            {
                InputAction.PitchDown, InputAction.PitchUp, InputAction.RollLeft, InputAction.RollRight,
                InputAction.YawLeft, InputAction.YawRight,
            },
            OriginalKeysPage.ControlTabs[0].Rows.Select(r => r.Action).ToArray());
    }

    /// <summary>The Throttle tab is the two lever keys and then the nine absolute eighths on the
    /// original's digit row. The port's stick lever row comes last.</summary>
    [Fact]
    public void TheThrottleTabCarriesTheNineEighthsBelowTheLeverPairAndTheLeverRowLast()
    {
        var rows = OriginalKeysPage.ControlTabs[1].Rows.Select(r => r.Action).ToArray();

        Assert.Equal(InputAction.ThrottleUp, rows[0]);
        Assert.Equal(InputAction.ThrottleDown, rows[1]);
        for (int eighths = 0; eighths <= 8; eighths++)
        {
            Assert.Equal(InputAction.ThrottleSet0 + eighths, rows[2 + eighths]);
        }

        Assert.Equal(InputAction.ThrottleLever, rows[11]);
        Assert.Equal(12, rows.Length);
    }

    /// <summary>The Targeting tab lists all eleven of the original's targeting actions in the
    /// original page's own order. That is Next then Previous then Nearest per class, and the two
    /// class-less ones last (<c>OriginalScreenshots/Keybinds Targeting.png</c>). Pinned because the
    /// order is read off that page rather than off the enum, which appends new members at its end.
    /// </summary>
    [Fact]
    public void TheTargetingTabIsTheOriginalsElevenInItsOwnOrder()
    {
        Assert.Equal(
            new[]
            {
                InputAction.TargetNextEnemy, InputAction.TargetPreviousEnemy, InputAction.TargetNearestEnemy,
                InputAction.TargetNextAlly, InputAction.TargetPreviousAlly, InputAction.TargetNearestAlly,
                InputAction.TargetNextNonAircraft, InputAction.TargetPreviousNonAircraft,
                InputAction.TargetNearestNonAircraft, InputAction.TargetNearest, InputAction.TargetClear,
            },
            OriginalKeysPage.ControlTabs[3].Rows.Select(r => r.Action).ToArray());
    }

    [Fact]
    public void TheKeysPageAuthorsCancelLeftOfAccept()
    {
        var host = Host(controls: Controls(out _, out _));
        host.Module.Keys.Open();
        var cancel = Row(host, OriginalKeysPage.CancelKey);
        var accept = Row(host, OriginalKeysPage.AcceptKey);
        Assert.True(cancel.X < accept.X, $"CANCEL CHANGES stands left of ACCEPT CHANGES ({cancel.X} vs {accept.X})");
        Assert.Equal(cancel.Y, accept.Y);
    }

    [Fact]
    public void ACellNamesTheActionItsRowStandsOnAndArmsACaptureOnItsOwnSlot()
    {
        var controls = Controls(out _, out _);
        var host = Host(controls: controls);
        host.Module.Keys.Open();
        var tab = OriginalKeysPage.ControlTabs[0];
        int row = tab.Rows.Count - 1;
        Click(host, OriginalKeysPage.CellKey(row, second: false));
        Assert.Equal(tab.Rows[row].Context, controls.Context);
        Assert.Equal(tab.Rows[row].Action, controls.Focused);
        Assert.Equal(0, controls.Slot);
        Assert.True(controls.Capturing);

        controls.CancelCapture();
        Click(host, OriginalKeysPage.CellKey(row, second: true));
        Assert.Equal(tab.Rows[row].Action, controls.Focused);
        Assert.Equal(Math.Min(1, controls.FocusedBindings.Count), controls.Slot);
    }

    [Fact]
    public void ARowWithMoreControlsThanColumnsListsEveryOneInControlB()
    {
        var controls = Controls(out _, out _);
        var host = Host(controls: controls);
        host.Module.Keys.Open();
        var action = OriginalKeysPage.ControlTabs[0].Rows[0].Action;
        controls.Context = InputContext.Flight;
        controls.Focus(IndexOf(controls, action));
        while (controls.FocusedBindings.Count > 0)
        {
            controls.MoveSlot(0);
            controls.UnbindSlot();
        }

        foreach (var key in new[] { Godot.Key.M, Godot.Key.N, Godot.Key.B })
        {
            controls.MoveSlot(9);
            controls.Offer(new Binding(DeviceId.Keyboard, BindingControl.Key((int)key)));
            // A key the shipped set already holds asks first; this row wants all three either way.
            controls.ConfirmSteal();
        }

        var text = host.Module.Keys.CellText(0);
        Assert.Equal("M", text.A);
        Assert.Equal("N / B", text.B);
    }

    [Fact]
    public void TheKeysPageDrawsItsTabsWithTheStandingOneDepressed()
    {
        var host = Host(controls: Controls(out _, out _));
        host.Module.Keys.Open();
        Click(host, OriginalKeysPage.TabKey(2));
        var board = Compose(host);
        var tabs = board.Plaques.Where(p => p.Label.Length > 0).ToList();
        Assert.Equal(OriginalKeysPage.ControlTabs.Select(t => t.Name).ToArray(), tabs.Select(p => p.Label).ToArray());
        Assert.Equal(3, tabs[2].Frame);
        Assert.All(tabs.Where((_, i) => i != 2), p => Assert.NotEqual(3, p.Frame));
        Assert.Contains(board.Lines, l => l.Text == "Weapons");
        Assert.Contains(board.Lines, l => l.Text == "Action");
        Assert.Contains(board.Lines, l => l.Text == "Control A");
        Assert.Contains(board.Lines, l => l.Text == "Control B");
        Assert.Contains(board.Lines, l => l.Text == "Stick");
    }

    [Fact]
    public void TheControlsPageDrawsItsSeatRowAndItsFlyingSchemeRow()
    {
        var controls = Controls(out _, out _);
        var host = Host(controls: controls);
        host.Module.Controls.Open();
        Assert.Equal("Player 1", Row(host, OriginalControlsPage.PlayerKey).Label);
        Assert.Equal("Look", Row(host, OriginalControlsPage.MouseKey).Label);
        var board = Compose(host);
        Assert.Contains(board.Lines, l => l.Text == "CONTROLS");
        Assert.Contains(board.Lines, l => l.Text == "Player");
        Assert.Contains(board.Lines, l => l.Text == "Mouse");
        Assert.DoesNotContain(board.Lines, l => l.Text == "Mouse Sensitivity");
        Assert.Contains(board.Lines, l => l.Text.StartsWith("Configure the keyboard", StringComparison.Ordinal));
        Assert.Equal(1, controls.Players.Count);
    }

    /// <summary>Each CONTROLS row takes its rectangle from its own layout entry. The seat chooser
    /// takes the Controller Type dropdown's box, and the sensitivity slider the Mouse Sensitivity
    /// slider's own press region. The scheme chooser takes the right half of the seat box's
    /// column, on the Mouse Sensitivity title's line.</summary>
    [Fact]
    public void TheControlsRowsTakeTheirBoxesFromTheirOwnLayoutEntries()
    {
        var host = Host(controls: Controls(out _, out _));
        host.Module.Controls.Open();
        Assert.Equal((128f, 305f, 175f, 17f), Rect(Row(host, OriginalControlsPage.PlayerKey)));
        // 16 rather than the item height's 17: the fixture's slider region starts at 371.
        Assert.Equal((215.5f, 355f, 87.5f, 16f), Rect(Row(host, OriginalControlsPage.MouseKey)));
        Assert.Equal((136f, 371f, 170f, 23f), Rect(Row(host, OriginalControlsPage.SensitivityKey)));
    }

    /// <summary>The scheme chooser's arrow ends where the seat row's does. The panel's title stops
    /// where the chooser on its line starts, so the two share the line without touching.
    /// </summary>
    [Fact]
    public void TheFlyingSchemeRowSharesTheTitleLineAndTheSeatRowsArrowColumn()
    {
        var host = Host(controls: Controls(out _, out _));
        host.Module.Controls.Open();
        var seat = Row(host, OriginalControlsPage.PlayerKey);
        var scheme = Row(host, OriginalControlsPage.MouseKey);
        Assert.Equal(seat.X + seat.Width, scheme.X + scheme.Width);

        var board = Compose(host);
        var arrows = board.Pictures.Where(p => p.Art.Name == seat.Art!.Name).ToArray();
        // The seat, mouse-scheme and control-scheme choosers, every arrow in one column.
        Assert.Equal(3, arrows.Length);
        Assert.All(arrows, a => Assert.Equal(arrows[0].X, a.X));

        var title = board.Lines.Single(l => l.Text == "Mouse");
        Assert.Equal(scheme.Y, title.Y);
        Assert.Equal(scheme.X, title.X + title.Width);
    }

    /// <summary>The authored Mouse Sensitivity slider is drawn as authored, slot and thumb. It
    /// stands at the default's level in the middle of its scale. Moving it stages the seat's
    /// sensitivity until ACCEPT CHANGES writes it.</summary>
    [Fact]
    public void TheSensitivitySliderStagesTheMultiplierAndAcceptWritesIt()
    {
        var controls = Controls(out _, out var written);
        var host = Host(controls: controls);
        host.Module.Controls.Open();
        var slider = Row(host, OriginalControlsPage.SensitivityKey);
        Assert.Equal(OriginalRowKind.Slider, slider.Kind);
        Assert.Equal(SensitivityScale.Level(SensitivityScale.Default), slider.Slider!.Value);
        Assert.Contains(Compose(host).Pictures, p => p.Art.Name == slider.Slider.Slot!.Name);

        slider.Slider.SetValue(75);

        Assert.Equal(2f, controls.MouseSensitivity);
        Assert.Empty(written);
        Assert.Equal(75, Row(host, OriginalControlsPage.SensitivityKey).Slider!.Value);

        Click(host, OriginalControlsPage.AcceptKey);

        Assert.Equal(new[] { 1 }, written);
        Assert.Equal(2f, controls.MouseSensitivity);
    }

    /// <summary>The scheme row is the Controls door's own. A press flips it, a sideways step flips
    /// it back, and neither reaches the seat until ACCEPT CHANGES.</summary>
    [Fact]
    public void TheFlyingSchemeRowStagesTheChoiceAndAcceptWritesIt()
    {
        var controls = Controls(out _, out var written);
        var host = Host(controls: controls);
        host.Module.Controls.Open();

        Click(host, OriginalControlsPage.MouseKey);

        Assert.True(controls.MouseFlying);
        Assert.Equal("Fly", Row(host, OriginalControlsPage.MouseKey).Label);
        Assert.Empty(written);

        StepX(host, 1);

        Assert.False(controls.MouseFlying);

        StepX(host, -1);
        Click(host, OriginalControlsPage.AcceptKey);

        Assert.True(controls.MouseFlying);
        Assert.Equal(new[] { 1 }, written);
    }

    /// <summary>The grown panel's one chooser reads Original on a fresh seat, centred between the
    /// panel's two authored lines. A press stages Assisted and ACCEPT CHANGES writes it. The plate is
    /// drawn as head, two bands and tail, its door and plaques a band lower.</summary>
    [Fact]
    public void TheAssistPanelStagesTheSchemeOnAGrownPlate()
    {
        var controls = Controls(out _, out var written);
        var host = Host(controls: controls);
        host.Module.Controls.Open();
        Assert.Equal("Original", Row(host, OriginalControlsPage.SchemeKey).Label);
        var seat = Row(host, OriginalControlsPage.PlayerKey);
        var scheme = Row(host, OriginalControlsPage.SchemeKey);
        Assert.Equal(seat.X + seat.Width, scheme.X + scheme.Width);
        float seatTitle = Compose(host).Lines.Single(l => l.Text == "Player").Y;
        Assert.Equal(MathF.Round((seatTitle + seat.Y) / 2f) + 138f, scheme.Y);
        Assert.Equal(scheme.Y, Compose(host).Lines.Single(l => l.Text == "Controls").Y);
        Assert.Equal(420f + 69f, Row(host, OriginalControlsPage.KeysDoorKey).Y);
        Assert.Equal(4, Compose(host).Backdrop.Count(p => p.Art.Name == "PP_CpBack.png"));

        Click(host, OriginalControlsPage.SchemeKey);
        Assert.Equal("Assisted", Row(host, OriginalControlsPage.SchemeKey).Label);
        Assert.Empty(written);

        Click(host, OriginalControlsPage.AcceptKey);

        Assert.Equal(new[] { 1 }, written);
        Assert.Equal(ControlScheme.Assisted, controls.ControlScheme);
    }

    [Fact]
    public void TheGameOptionsRowsClearEachOtherAndTheirWordsOverTheFixture()
    {
        GameOptionRowsAreClearOfEachOther(MenuLayoutReaderTests.OriginalLayout(), Measure);
    }

    [GameFilesFact]
    public void TheGameOptionsRowsClearEachOtherAndTheirWordsOverTheInstall()
    {
        GameOptionRowsAreClearOfEachOther(InstallLayout(out var measure), measure);
    }

    [Fact]
    public void TheAudioRowsClearEachOtherAndTheirWordsOverTheFixture()
    {
        AudioRowsAreClearOfEachOther(MenuLayoutReaderTests.OriginalLayout(), Measure);
    }

    [GameFilesFact]
    public void TheAudioRowsClearEachOtherAndTheirWordsOverTheInstall()
    {
        AudioRowsAreClearOfEachOther(InstallLayout(out var measure), measure);
    }

    [Fact]
    public void TheVideoRowsClearEachOtherAndTheirWordsOverTheFixture()
    {
        VideoRowsAreClearOfEachOther(MenuLayoutReaderTests.OriginalLayout(), Measure);
    }

    [GameFilesFact]
    public void TheVideoRowsClearEachOtherAndTheirWordsOverTheInstall()
    {
        VideoRowsAreClearOfEachOther(InstallLayout(out var measure), measure);
    }

    [Fact]
    public void TheVideoRowsUnderAHeadsetClearEachOtherAndTheirWordsOverTheFixture()
    {
        VideoRowsAreClearOfEachOther(MenuLayoutReaderTests.OriginalLayout(), Measure, headset: true);
    }

    [GameFilesFact]
    public void TheVideoRowsUnderAHeadsetClearEachOtherAndTheirWordsOverTheInstall()
    {
        VideoRowsAreClearOfEachOther(InstallLayout(out var measure), measure, headset: true);
    }

    [Fact]
    public void TheControlsRowsClearEachOtherAndTheirWordsOverTheFixture()
    {
        ControlsRowsAreClearOfEachOther(MenuLayoutReaderTests.OriginalLayout(), Measure);
    }

    [GameFilesFact]
    public void TheControlsRowsClearEachOtherAndTheirWordsOverTheInstall()
    {
        ControlsRowsAreClearOfEachOther(InstallLayout(out var measure), measure);
    }

    // The Game Options page's sixteen rows share one plate, so no two of them may overlap. No control
    // may sit over a title or a description, at either end of the window's scroll. The first three
    // are the original's own, in its order; the thirteen under them are this port's.
    private static void GameOptionRowsAreClearOfEachOther(MenuLayout layout, Func<string, (int Width, int Height)?> measure)
    {
        var host = Host(layout, measure);
        host.Module.GameOptions.Open();
        var rows = host.Rows.ToArray();
        Assert.Equal(
            new[]
            {
                OriginalGameOptionsPage.DifficultyKey, OriginalGameOptionsPage.DefaultViewKey,
                OriginalGameOptionsPage.AutoHeadTurnKey,
                OriginalGameOptionsPage.NearestAfterKillKey, OriginalGameOptionsPage.CrosshairPickKey, OriginalGameOptionsPage.RumbleKey,
                OriginalGameOptionsPage.AimAssistKey, OriginalGameOptionsPage.ZeppelinGunsKey, OriginalGameOptionsPage.LeadMarkerKey,
                OriginalGameOptionsPage.ThrottlePlateKey, OriginalGameOptionsPage.HudModeKey,
                OriginalGameOptionsPage.HudLayoutKey, OriginalGameOptionsPage.InstrumentsKey,
                OriginalGameOptionsPage.HorizonGaugeKey, OriginalGameOptionsPage.SpyglassScaleKey,
                OriginalGameOptionsPage.BracketScaleKey,
                OriginalGameOptionsPage.KeepCameraZoomKey, OriginalGameOptionsPage.FlagMarksKey, OriginalGameOptionsPage.ReduceFlashingKey,
                OriginalGameOptionsPage.HeadTrackingKey, OriginalGameOptionsPage.OthersDecalsKey, OriginalGameOptionsPage.PilotStatsKey, OriginalGameOptionsPage.ModFolderKey,
                OriginalGameOptionsPage.AcceptKey, OriginalGameOptionsPage.CancelKey,
                OriginalGameOptionsPage.WindowKey + ":" + OriginalDropLists.UpSuffix,
                OriginalGameOptionsPage.WindowKey + ":" + OriginalDropLists.DownSuffix,
            },
            rows.Select(r => r.Key));
        // Four rows stand in the window at a time, one to a frame, the rest below it unseen until it scrolls.
        RowsAreClearOfEachOther(host, rows.Where(r => r.Visible).ToArray(), "GAME OPTIONS", 8);
        for (int i = 0; i < 4; i++)
        {
            Click(host, OriginalGameOptionsPage.WindowKey + ":" + OriginalDropLists.DownSuffix);
        }

        Assert.Equal(4, host.Module.GameOptions.Top);
        RowsAreClearOfEachOther(host, host.Rows.Where(r => r.Visible).ToArray(), "GAME OPTIONS", 8);
    }

    // The AUDIO page's rows, the same rule over its own plate. Its press regions are the widest of
    // any option page, the authored slot grown ten pixels above and below. The Master row's slider
    // stands on a line the layout authors for a checkbox. A row that took the checkbox's own corner
    // would land in the title column beside the words, not under them.
    private static void AudioRowsAreClearOfEachOther(MenuLayout layout, Func<string, (int Width, int Height)?> measure)
    {
        var host = Host(layout, measure);
        host.Module.Audio.Open();
        var rows = host.Rows.ToArray();
        Assert.Equal(
            new[]
            {
                OriginalAudioPage.MasterKey, OriginalAudioPage.MusicKey,
                OriginalAudioPage.EffectsKey, OriginalAudioPage.VoiceKey,
                OriginalAudioPage.SoundModeKey, OriginalAudioPage.HitConfirmKey,
                OriginalAudioPage.AcceptKey, OriginalAudioPage.CancelKey,
            },
            rows.Select(r => r.Key));
        RowsAreClearOfEachOther(host, rows, "AUDIO", 12);
    }

    // The VIDEO page's rows, the same rule over its own plate. Each control must stand clear of the
    // title beside it, and the description must stop before the plaque column. That is what makes
    // the authored Shadows row carry a longer title and description than it was written for. The
    // rows come back in authored order, since that is the order the cursor walks. Under a headset
    // the comfort rows stand on the Display Mode and V-Sync lines.
    private static void VideoRowsAreClearOfEachOther(MenuLayout layout, Func<string, (int Width, int Height)?> measure,
        bool headset = false)
    {
        var host = Host(layout, measure);
        host.Module.Video.Headset = () => headset;
        host.Module.Video.Open();
        var rows = host.Rows.ToArray();
        Assert.Equal(
            new[]
            {
                OriginalVideoPage.MonitorKey, OriginalVideoPage.ResolutionKey,
                headset ? OriginalVideoPage.VrVignetteKey : OriginalVideoPage.DisplayModeKey,
                headset ? OriginalVideoPage.VrRenderScaleKey : OriginalVideoPage.VSyncKey,
                OriginalVideoPage.RenderScaleKey, OriginalVideoPage.AntiAliasingKey,
                OriginalVideoPage.ShadowQualityKey, OriginalVideoPage.ViewDistanceKey,
                OriginalVideoPage.VegetationQualityKey, OriginalVideoPage.VegetationModelsKey, OriginalVideoPage.GroundCoverKey,
                OriginalVideoPage.CloudShadowsKey, OriginalVideoPage.ShadowDistanceKey, OriginalVideoPage.PostProcessingKey,
                OriginalVideoPage.VolumetricCloudsKey, OriginalVideoPage.CloudGlowKey, OriginalVideoPage.GlobalIlluminationKey,
                OriginalVideoPage.SpeedWispsKey, OriginalVideoPage.BrightTracersKey, OriginalVideoPage.TextureCompressionKey, OriginalVideoPage.PrepareTexturesKey,
                OriginalVideoPage.VrModeKey, OriginalVideoPage.WaterQualityKey, OriginalVideoPage.GraphicsKey,
                OriginalVideoPage.AcceptKey, OriginalVideoPage.CancelKey,
                OriginalVideoPage.WindowKey + ":up", OriginalVideoPage.WindowKey + ":down",
            },
            rows.Select(r => r.Key));
        // View Distance, both Vegetation rows, Ground Cover, Cloud Shadows, Post-processing and VR Mode wait under the
        // window unseen. Only the rows on screen must stand clear.
        Assert.False(Row(host, OriginalVideoPage.ViewDistanceKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.VegetationQualityKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.VegetationModelsKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.GroundCoverKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.CloudShadowsKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.ShadowDistanceKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.PostProcessingKey).Visible);
        Assert.False(Row(host, OriginalVideoPage.VrModeKey).Visible);
        RowsAreClearOfEachOther(host, rows.Where(r => r.Visible).ToArray(), "VIDEO", 18);

        // Scrolled to its foot, Monitor and Resolution leave the top lines and VR Mode takes the
        // bottom one, still clear.
        host.Module.Video.OpenOn(OriginalVideoPage.VrModeKey);
        RowsAreClearOfEachOther(host, host.Rows.Where(r => r.Visible).ToArray(), "VIDEO", 18);
    }

    // The CONTROLS page's rows, the same rule over its own plate. The sensitivity slider is pinned
    // to the Mouse Sensitivity row's own authored press region. The slot art stands at that row's
    // corner, with the four insets applied. A layout whose entries differ in size or column puts
    // the slider where its own entry says. The scheme chooser goes on the title line above it.
    private static void ControlsRowsAreClearOfEachOther(MenuLayout layout, Func<string, (int Width, int Height)?> measure)
    {
        var host = Host(layout, measure, controls: Controls(out _, out _));
        host.Module.Controls.Open();
        var rows = host.Rows.ToArray();
        Assert.Equal(
            new[]
            {
                OriginalControlsPage.PlayerKey, OriginalControlsPage.MouseKey,
                OriginalControlsPage.SensitivityKey,
                OriginalControlsPage.SchemeKey,
                OriginalControlsPage.KeysDoorKey, OriginalControlsPage.AcceptKey,
                OriginalControlsPage.CancelKey,
            },
            rows.Select(r => r.Key));

        var mouse = layout.Screen(OriginalControlsPage.Section)!.Widget(OriginalControlsPage.SensitivityKey)!;
        var slot = measure(mouse.Art[0])!.Value;
        Assert.Equal(
            ((float)(mouse.Int("X") + mouse.Int("Left")),
             (float)(mouse.Int("Y") + mouse.Int("Top")),
             (float)(slot.Width - mouse.Int("Right") - mouse.Int("Left")),
             (float)(slot.Height - mouse.Int("Bottom") - mouse.Int("Top"))),
            Rect(Row(host, OriginalControlsPage.SensitivityKey)));

        RowsAreClearOfEachOther(host, rows, "CONTROLS", 7);
    }

    // No row of an option page may overlap another, and no control may sit over a title or a
    // description. A control that covered the words beside it is what sent the options off the
    // Preferences page. The authored space scales uniformly, so disjoint here is disjoint at every
    // window size.
    private static void RowsAreClearOfEachOther(OptionsHost host, OriginalRow[] rows, string pageTitle, int wordCount)
    {
        var words = Compose(host).Lines.Where(l => l.Row < 0 && l.Text != pageTitle).ToArray();
        Assert.Equal(wordCount, words.Length);
        foreach (var row in rows)
        {
            foreach (var line in words)
            {
                bool clear = line.Y + line.Size <= row.Y || row.Y + row.Height <= line.Y
                    || line.X + line.Width <= row.X || row.X + row.Width <= line.X;
                Assert.True(clear, $"{row.Key} at ({row.X}, {row.Y}, {row.Width}, {row.Height}) covers " +
                    $"'{line.Text}' at ({line.X}, {line.Y}, {line.Width}, {line.Size})");
            }
        }

        for (int i = 0; i < rows.Length; i++)
        {
            for (int j = i + 1; j < rows.Length; j++)
            {
                var a = rows[i];
                var b = rows[j];
                bool clear = a.X + a.Width <= b.X || b.X + b.Width <= a.X
                    || a.Y + a.Height <= b.Y || b.Y + b.Height <= a.Y;
                Assert.True(clear, $"{a.Key} at ({a.X}, {a.Y}, {a.Width}, {a.Height}) overlaps " +
                    $"{b.Key} at ({b.X}, {b.Y}, {b.Width}, {b.Height})");
            }
        }
    }

    // The install's own decoded layout and the art beside it, which the three clearance facts walk
    // as well as the fixture. The authored rectangles there are the original's, not this repo's.
    private static MenuLayout InstallLayout(out Func<string, (int Width, int Height)?> measure)
    {
        string dataRoot = TestRof.InstallRoot;
        var layout = MenuLayout.TryLoad(dataRoot, out var reason);
        Assert.True(layout != null, reason ?? "the install's decoded layout reads");
        measure = art => OriginalCoverageTests.PngSize(dataRoot, art);
        return layout!;
    }

    // The module over the layout fixture and the fixture's own art sizes. With no options reader
    // the pages open on the shipped defaults, which is what an engine-free test wants. No test can
    // reach the player's own user://options.json.
    private static OptionsHost Host(Func<OptionsDef>? options = null, ControlsFeature? controls = null) =>
        Host(MenuLayoutReaderTests.OriginalLayout(), Measure, options, controls);

    private static OptionsHost Host(
        MenuLayout layout, Func<string, (int Width, int Height)?> measure,
        Func<OptionsDef>? options = null, ControlsFeature? controls = null)
    {
        var host = new OptionsHost(measure);
        host.Module = new OriginalOptionsScreen(layout, host, options, controls: controls);
        return host;
    }

    // The shared rebinding feature with one seat on the shipped keymaps and a save that only
    // counts. The two CONTROLS pages stage their edits in it, and ACCEPT CHANGES is the one writer.
    private static ControlsFeature Controls(out OriginalControlsTests.FakeCaptureDevices devices, out List<int> written)
    {
        var saved = new List<int>();
        written = saved;
        devices = new OriginalControlsTests.FakeCaptureDevices();
        var controls = new ControlsFeature((player, _) => saved.Add(player));
        controls.AddSeat(1, OriginalControlsTests.Profile(), devices, readsKeyboard: true);
        return controls;
    }

    private static int IndexOf(ControlsFeature controls, InputAction action)
    {
        var actions = controls.Actions;
        for (int i = 0; i < actions.Count; i++)
        {
            if (actions[i] == action)
            {
                return i;
            }
        }

        return 0;
    }

    private static OriginalRow Row(OptionsHost host, string key) => host.Rows.Single(r => r.Key == key);

    private static (float X, float Y, float Width, float Height) Rect(OriginalRow row) =>
        (row.X, row.Y, row.Width, row.Height);

    // The cursor's walk down and up, the shell's own spatial step.
    private static void Down(OptionsHost host) => MoveY(host, 1);

    private static void MoveY(OptionsHost host, int direction)
    {
        host.Press(0, direction);
        EndFrame(host);
    }

    // A sideways press on a row that takes no value, which moves the focus.
    private static void MoveX(OptionsHost host, int direction)
    {
        host.Press(direction, 0);
        EndFrame(host);
    }

    // A sideways step, the shell's own cascade restated as far as this module reaches. A slider
    // comes first, since it belongs to no one screen, then the page's own row. Where neither takes
    // it the shell moves the focus, which is its business and not the module's.
    private static bool StepX(OptionsHost host, int direction)
    {
        var rows = host.Rows;
        int focus = host.Focus;
        bool took = SliderControl.StepValue(rows, focus, direction)
            || host.Module.StepSideways(rows, focus, direction);
        EndFrame(host);
        return took;
    }

    private static MenuExit? Accept(OptionsHost host)
    {
        var exit = host.Module.Activate(host.Rows[host.Focus]);
        EndFrame(host);
        return exit;
    }

    private static bool Back(OptionsHost host)
    {
        bool answered = host.Module.Back();
        EndFrame(host);
        return answered;
    }

    // One click at a point, as the shell reads it. The topmost visible row the point lands on takes
    // the press, and the release on it activates. A click on no row at all closes an open list.
    private static MenuExit? ClickAt(OptionsHost host, float x, float y)
    {
        var rows = host.Rows;
        int over = HitTest(rows, x, y);
        MenuExit? exit = null;
        if (over >= 0 && rows[over].Enabled)
        {
            host.PointAt(over, rows[over]);
            exit = host.Module.Activate(rows[over]);
        }
        else
        {
            host.Module.CloseDropdown();
        }

        EndFrame(host);
        return exit;
    }

    // The same click on the centre of the row carrying a key, since two authored rows may share an
    // edge pixel.
    private static MenuExit? Click(OptionsHost host, string key)
    {
        var row = Row(host, key);
        return ClickAt(host, row.X + (row.Width / 2f), row.Y + (row.Height / 2f));
    }

    // One frame of the pointer against a slider, which is the shell's own hold-and-move. It has the
    // press before any row does, so the click that took hold of a track is spent on it.
    private static void Drag(OptionsHost host, float x, float y, bool pressed, bool clicked = false)
    {
        host.Slider.Drive(host.Rows, new MenuPointer(x, y, pressed, clicked), out _);
        EndFrame(host);
    }

    // A wheel step over whatever list the point stands in, the shell's own reading.
    private static void Wheel(OptionsHost host, float x, float y, int steps)
    {
        foreach (var list in Lists(host))
        {
            if (!list.Window.Contains(x, y))
            {
                continue;
            }

            int top = list.Window.TopAfterWheel(steps);
            if (top != list.Window.Top)
            {
                list.ScrollTo(top);
            }

            return;
        }
    }

    // The end of a frame, where the shell puts the list windows back over the cursor.
    private static void EndFrame(OptionsHost host) => host.Module.SyncWindows();

    private static int HitTest(IReadOnlyList<OriginalRow> rows, float x, float y)
    {
        // Later rows draw over earlier ones, so the last hit wins.
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            if (rows[i].Visible && rows[i].Contains(x, y))
            {
                return i;
            }
        }

        return -1;
    }

    private static string HitTestKey(OptionsHost host, float x, float y)
    {
        var rows = host.Rows;
        int over = HitTest(rows, x, y);
        return over >= 0 ? rows[over].Key : string.Empty;
    }

    private static IReadOnlyList<OriginalList> Lists(OptionsHost host)
    {
        var lists = new List<OriginalList>();
        if (host.Module.Owns(host.Screen))
        {
            host.Module.Lists(lists);
        }

        return lists;
    }

    // The standing list's panel: the one overlay carrying words.
    private static BoardPanel Box(OptionsHost host) => Compose(host).Overlays.First(o => o.Lines.Count > 0);

    // The page as the module draws it, assembled the way the shell assembles its own board. The
    // shell's own layers (the flag movie, the strokes and the pointer overlay) are not the
    // module's. None of the five pages writes a note, so the note layer comes back empty.
    private static ComposedBoard Compose(OptionsHost host)
    {
        var rows = host.Rows;
        // The pen the seam offers is the campaign scrapbook's alone, so no option page writes a stroke.
        var layers = new BoardLayers();
        host.Module.Compose(rows, host.Focus, layers);
        return new ComposedBoard(layers.Pictures, layers.Strokes, layers.Lines, layers.Plaques, layers.Notes,
            backdrop: layers.Backdrop, fills: layers.Fills, overlays: layers.Overlays);
    }

    // The fixture's strips: every button strip 240x200 (four 50-pixel frames), the checkbox 16x128
    // (eight 16-pixel frames). The dropdown arrows are 15x56 and the tab strip 120x148. The
    // slider's slot and thumb and the scroll art stand at their shipped sizes, the other two
    // plates unmeasured.
    private static (int Width, int Height)? Measure(string art) => art switch
    {
        // The Game Options plate at the shipped size, the one plate this fixture measures. An
        // unmeasured plate has no band to repeat and no height to cap the growth against. Leaving
        // it out would take the whole plate-growth rule out of these facts.
        "PP_GoBack.png" => (566, 289),
        // The CONTROLS plate, which grows by one band for the assist panel.
        "PP_CpBack.png" => (566, 306),
        "PM_B_Paper.png" => (160, 112),
        "PP_B_Large.png" => (120, 148),
        "PP_B_Check8.png" => (16, 128),
        "PP_B_DropUp.png" or "PP_B_DropDown.png" => (15, 56),
        // The option pages' scroll art at the shipped sizes: four-frame arrows and a one-frame bar.
        "PP_B_ScrollUp.png" or "PP_B_ScrollDown.png" or "PP_B_KbUp.png" or "PP_B_KbDown.png" => (16, 44),
        "PP_B_ScrollBar.png" or "PP_B_KbBar.png" => (16, 11),
        // The section's own slider art and the shipped names a row with no slider widget falls
        // back to, both at the shipped sizes. That is a three-pixel slot and a thumb that clears it.
        "PP_B_SliderSlot.png" or "PF_B_SliderSlot.png" => (171, 3),
        "PP_B_Slider.png" or "PF_B_Slider.png" => (43, 21),
        _ when art.StartsWith("PM_B_", StringComparison.Ordinal) => (240, 200),
        _ when art.StartsWith("PP_B_", StringComparison.Ordinal) => (240, 200),
        _ => null,
    };

    // The options pages' side of the seam, over the shared fake. It holds the slider the shell
    // drives ahead of its rows, the plate-row rule a page's drawing is read through, and the
    // pointer. Every screen opened is told to the module, which re-reads the saved settings.
    private sealed class OptionsHost : OriginalTestHost<OriginalOptionsScreen>
    {
        // The shell's own plate-page numbers, so a row this fake places or marks stands where the
        // shell would place or mark it.
        private const float ArrowWidth = 15f;
        private const float ArrowHeight = 14f;
        private const float ItemFont = 13f;

        internal OptionsHost(Func<string, (int Width, int Height)?> measure)
            : base(OriginalScreen.Options, measure)
        {
        }

        /// <summary>The shell's one slider, which is no module's: a page's four tracks are driven
        /// through it because the pointer's hold crosses screens.</summary>
        internal SliderControl Slider { get; } = new();

        public override void Open(OriginalScreen screen)
        {
            base.Open(screen);
            Slider.LetGo();
            PressedRow = -1;
            // The shell tells the module every screen it opens, which is what re-reads the saved
            // settings the three showing pages owe the player.
            Module.ScreenOpened(screen);
        }

        /// <summary>⚠ Keep this in step with <c>OriginalShell.ComposePlateRow</c>. The facts that
        /// pin a row's art, its words and its focus mark read what this writes. It restates the
        /// shell's own plate-row rule, so a page's drawing can be read with no shell behind it. A
        /// dropdown's value stands in its box under the focus outline. A slider's slot and thumb
        /// stand over the wash, and the two plaque kinds in their state frames.</summary>
        public override void ComposeGenericRow(
            OriginalRow row, bool focused, bool pressed, int index, BoardLayers layers)
        {
            var fills = layers.Fills;
            var lines = layers.Lines;
            var plaques = layers.Plaques;
            var pictures = layers.Pictures;
            switch (row.Kind)
            {
                case OriginalRowKind.Dropdown:
                    if (focused)
                    {
                        fills.Add(FocusMark(row));
                    }

                    float arrowWidth = 0f;
                    if (row.Art != null)
                    {
                        var size = StripSize(row.Art, ArrowWidth, ArrowHeight);
                        arrowWidth = size.Width;
                        int frame = row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0;
                        pictures.Add(new BoardPicture(
                            row.Art, row.X + row.Width - size.Width, row.Y + ((row.Height - size.Height) / 2f), frame));
                    }

                    lines.Add(new BoardLine(row.Label, row.X + 4f, row.Y + 2f, Math.Max(1f, row.Width - arrowWidth - 6f),
                        ItemFont, focused ? BoardInk.RowFocused : BoardInk.Row, index));
                    break;
                case OriginalRowKind.Slider:
                    ComposeSlider(row, focused, layers);
                    break;
                case OriginalRowKind.TextButton when row.Art != null:
                    plaques.Add(new BoardPlaque(
                        row.Art, row.X, row.Y, index,
                        row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0,
                        row.Label, row.Enabled ? ComposedBoard.PlaqueInk(focused, pressed) : BoardInk.Detail));
                    break;
                case OriginalRowKind.Button when row.Art != null:
                    plaques.Add(new BoardPlaque(
                        row.Art, row.X, row.Y, index,
                        row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0,
                        string.Empty, BoardInk.LabelNormal));
                    break;
            }
        }

        // The pointer put on one row, as a frame under the cursor leaves the shell. The row is
        // hovered, pressed and, where it is live, focused. The frame a click fires on is the one
        // that still holds the row down.
        internal void PointAt(int index, OriginalRow row)
        {
            HoveredRow = index;
            PressedRow = index;
            Pointer = (row.X + 3f, row.Y + 3f);
            if (row.Enabled)
            {
                FocusedRow = index;
            }
        }

        // A slider as the shell draws one: the slot, then the thumb at the value's own place on it.
        // The wash and the outline stand under a focused row, and rectangles where art is missing.
        private void ComposeSlider(OriginalRow row, bool focused, BoardLayers layers)
        {
            if (row.Slider is not { } slider)
            {
                return;
            }

            var fills = layers.Fills;
            var pictures = layers.Pictures;
            var track = slider.Track;
            if (focused)
            {
                fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 0, 0, 0, 0.10f));
                fills.Add(FocusMark(row));
            }

            float thumbX = track.ThumbX(slider.Value);
            if (slider.Slot != null && row.Art != null && Measure(slider.Slot.Name) != null && Measure(row.Art.Name) != null)
            {
                pictures.Add(new BoardPicture(slider.Slot, track.X, track.Y));
                pictures.Add(new BoardPicture(row.Art, thumbX, track.ThumbY));
                return;
            }

            fills.Add(new BoardFill(track.X, track.Y, track.Width, track.Height, 255, 255, 255, 0.6f, Border: true));
            fills.Add(new BoardFill(thumbX, track.ThumbY, track.ThumbWidth, track.ThumbHeight, 255, 255, 255, 0.6f));
        }

        private (float Width, float Height) StripSize(BoardArt art, float fallbackWidth, float fallbackHeight)
        {
            if (Measure(art.Name) is not { } size)
            {
                return (fallbackWidth, fallbackHeight);
            }

            return (size.Width, (float)Math.Floor(size.Height / (float)Math.Max(1, art.Frames)));
        }
    }
}
