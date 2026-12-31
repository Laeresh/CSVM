using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CSVM.Flight.Hangar;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// When the Original shell builds its rows. A frame that asks for nothing, after one that changed nothing, builds none.
/// Every kind of input builds them in its own frame, so a press meets the rows as they stand then. The frame after a
/// compose or a report from outside builds them too. <see cref="OriginalCoverageTests"/> holds every screen to the idle half.
/// </summary>
public class OriginalIdleFrameTests
{
    private static readonly MenuPointer Resting = new(1f, 1f, false, false);

    /// <summary>Every command a frame can carry, read off the record, so a new one that
    /// <see cref="MenuCommands.Silent"/> leaves out fails here.</summary>
    public static IEnumerable<object[]> CommandNames =>
        typeof(MenuCommands).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod != null && p.Name is not (nameof(MenuCommands.Pointer) or nameof(MenuCommands.OnPad)))
            .Select(p => new object[] { p.Name });

    [Theory]
    [MemberData(nameof(CommandNames))]
    public void ACommandReadsTheRowsOfItsOwnFrame(string name)
    {
        var property = typeof(MenuCommands).GetProperty(name)!;
        var commands = new MenuCommands { Pointer = Resting };
        property.SetValue(commands, property.PropertyType == typeof(int) ? 1 : property.PropertyType == typeof(bool) ? true : "a");
        Assert.False(commands.Silent);
        AssertBuilds(shell => shell.Step(commands));
    }

    [Theory]
    [InlineData(2f, false, false, 0, false)]
    [InlineData(1f, true, true, 0, false)]
    [InlineData(1f, true, false, 0, false)]
    [InlineData(1f, false, false, 1, false)]
    [InlineData(1f, false, false, 0, true)]
    public void APointerThatMovesOrHoldsReadsTheRowsOfItsOwnFrame(float x, bool pressed, bool clicked, int wheel, bool right) =>
        AssertBuilds(shell => shell.Step(new MenuCommands { Pointer = new MenuPointer(x, 1f, pressed, clicked, wheel, right) }));

    [Fact]
    public void AReleaseIsReadInItsOwnFrameThoughNothingIsHeldAnyMore()
    {
        var shell = Rested(out _);
        var door = shell.Rows.Single(r => r.Key == OriginalShell.JoinBoardKey);
        var at = new MenuPointer(door.X + 2f, door.Y + 2f, true, true);
        shell.Step(new MenuCommands { Pointer = at });
        shell.Step(new MenuCommands { Pointer = at with { Clicked = false } });
        Assert.Equal(OriginalScreen.TopLevel, shell.Screen);
        shell.Step(new MenuCommands { Pointer = at with { Pressed = false, Clicked = false } });
        Assert.Equal(OriginalScreen.JoinBoard, shell.Screen);
    }

    [Fact]
    public void AReportAndAComposeEachBuildTheNextFramesRowsOnce()
    {
        foreach (var moves in new Action<OriginalShell>[] { s => s.Report(true), s => s.Compose() })
        {
            var shell = Rested(out _);
            moves(shell);
            int built = shell.RowBuilds;
            Idle(shell);
            Assert.True(shell.RowBuilds > built);
            built = shell.RowBuilds;
            Idle(shell);
            Assert.Equal(built, shell.RowBuilds);
        }
    }

    [Fact]
    public void ABoxAndAScreenFromOutsideAFrameAnswerWithTheirOwnFocusAtOnce()
    {
        var shell = Rested(out _);
        string top = shell.FocusedKey;
        shell.RaiseWarning("The disc is full");
        Assert.Equal(shell.Rows[0].Key, shell.FocusedKey);
        Assert.NotEqual(top, shell.FocusedKey);
        shell = Rested(out _);
        shell.Open(OriginalScreen.Options);
        Assert.Equal(shell.Rows[shell.Focus].Key, shell.FocusedKey);
        Assert.NotEqual(top, shell.FocusedKey);
    }

    /// <summary>A row that nothing reported is still there for the press that lands on it. A press never acts on the rows
    /// of an earlier frame.</summary>
    [Fact]
    public void APressMeetsARowNobodyReported()
    {
        var shell = Rested(out var setup, OriginalScreen.JoinBoard);
        var before = shell.Rows.Select(r => r.Key).ToHashSet();
        Assert.True(setup.AddBot());
        Idle(shell);
        var bot = shell.Rows.First(r => r.Enabled && !before.Contains(r.Key));
        var at = new MenuPointer(bot.X + 2f, bot.Y + 2f, true, true);
        shell.Step(new MenuCommands { Pointer = at });
        Assert.Equal(bot.Key, shell.ArmedKey);
    }

    private static void AssertBuilds(Action<OriginalShell> frame)
    {
        var shell = Rested(out _);
        int built = shell.RowBuilds;
        frame(shell);
        Assert.True(shell.RowBuilds > built);
    }

    private static void Idle(OriginalShell shell) => shell.Step(new MenuCommands { Pointer = Resting });

    // A shell that has come to rest: its last frames built no rows.
    private static OriginalShell Rested(out PlayerSetupFeature setup, OriginalScreen screen = OriginalScreen.TopLevel)
    {
        setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        var shell = new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null);
        shell.Open(screen);
        shell.Compose();
        Idle(shell);
        Idle(shell);
        int built = shell.RowBuilds;
        Idle(shell);
        Assert.Equal(built, shell.RowBuilds);
        return shell;
    }
}
