using System;
using System.Collections.Generic;
using CSVM.UI.Boards;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The Multiplayer Lobby's Plane Settings, a remake-only page in the outlaw list's pane that Mission
/// Options' plaque opens over the tab page. It holds the four plane rules and the outlaw list's
/// Select.... A tick takes effect at once, so Back is its one way out. A guest and a Ready host open
/// it to read. A Stunt Race greys all but the decals and the paint.
/// </summary>
internal sealed class OriginalPlaneSettings
{
    /// <summary>The key prefix every one of the page's rows carries.</summary>
    internal const string Prefix = "MPL_PLN_";

    /// <summary>Allow Custom Planes.</summary>
    internal const string CustomPlanesKey = Prefix + "C_CUSTOM";

    /// <summary>Outlaw Components.</summary>
    internal const string OutlawKey = Prefix + "C_OUTLAW";

    /// <summary>The outlaw list's Select..., View... on a guest, live while Outlaw Components is
    /// ticked. <see cref="OriginalLobbyScreen"/>, which holds the list, answers it.</summary>
    internal const string SelectKey = Prefix + "B_SELECT";

    /// <summary>Allow Custom Decals, the host's switch the original lacks, which relays players' own
    /// decal pictures.</summary>
    internal const string DecalsKey = Prefix + "C_DECALS";

    /// <summary>Allow Custom Paint, the host's switch the original lacks, which shows everyone the
    /// paint jobs the others fly.</summary>
    internal const string PaintKey = Prefix + "C_PAINT";

    /// <summary>Back to Mission Options.</summary>
    internal const string BackKey = Prefix + "B_BACK";

    private const string BoxArt = "MP_B_READYCHECKBOX8STATES.PNG";
    private const string MediumArt = "MP_B_MEDIUM.PNG";

    // The pane's frame spans y +102 to +270: four 26 px boxes at this pitch stand centred in it.
    private const float RowsX = 60f;
    private const float RowsY = 113f;
    private const float RowPitch = 40f;

    private static readonly BoardTint Black = new(0, 0, 0);

    private readonly MultiplayerBoardText _text;

    /// <summary>A page writing in <paramref name="text"/>'s words and faces.</summary>
    internal OriginalPlaneSettings(MultiplayerBoardText text) => _text = text;

    /// <summary>The page's name, which the plaque that opens it reads too.</summary>
    internal static string Title => Lines.Text("lobby.plane_settings");

    /// <summary>Whether the page stands over the tab page, under the outlaw list while that is open.</summary>
    internal bool IsOpen { get; private set; }

    /// <summary>Whether a key is one of the page's rows.</summary>
    internal static bool Owns(string key) => key.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The row the cursor opens on: the first live box, or Back where none is.</summary>
    internal static string FirstKey(DogfightLobby lobby) =>
        !Live(lobby) ? BackKey : DogfightLobby.IsStuntRace(lobby.Options) ? DecalsKey : CustomPlanesKey;

    /// <summary>Stands the page over the tab page.</summary>
    internal void Open() => IsOpen = true;

    /// <summary>Takes the page down.</summary>
    internal void Close() => IsOpen = false;

    /// <summary>The page's rows: the four boxes, Select... beside its tick, then Back.</summary>
    internal void Widgets(DogfightLobby lobby, List<OriginalRow> rows)
    {
        bool live = Live(lobby);
        bool race = DogfightLobby.IsStuntRace(lobby.Options);
        rows.Add(Box(CustomPlanesKey, 0, 0f, live && !race));
        rows.Add(Box(OutlawKey, 1, 24f, live && !race));

        // Live on either end while the tick stands and greyed while it is clear, a Ready host's
        // included. The mission script's refresh 1015 mails 2 or 1 to it on that alone.
        rows.Add(Plaque(SelectKey, 305f, RowsY + RowPitch - 5f, lobby.Rules.Outlawing && !race));
        rows.Add(Box(DecalsKey, 2, 0f, live));
        rows.Add(Box(PaintKey, 3, 0f, live));
        rows.Add(Plaque(BackKey, 300f, 280f, true));
    }

    /// <summary>The page's answer to a box or to Back.</summary>
    internal void Activate(DogfightLobby? lobby, string key)
    {
        switch (key)
        {
            case CustomPlanesKey:
                lobby?.SetAllowCustomPlanes(!lobby.Rules.AllowCustom);
                break;
            case OutlawKey:
                lobby?.SetOutlawComponents(!lobby.Rules.Outlawing);
                break;
            case DecalsKey:
                lobby?.SetAllowCustomDecals(!lobby.Rules.AllowDecals);
                break;
            case PaintKey:
                lobby?.SetAllowCustomPaint(!lobby.Rules.AllowPaint);
                break;
            case BackKey:
                Close();
                break;
        }
    }

    /// <summary>The page's title.</summary>
    internal void ComposePage(BoardLayers layers) =>
        layers.Lines.Add(_text.Line(-1, Title, OriginalOutlawList.Pane.X + 15f, OriginalOutlawList.Pane.Y + 45f, 0f, Black, faceId: 10136));

    /// <summary>One of the page's widgets in its state, with the words beside or on it.</summary>
    internal void ComposeWidget(DogfightLobby lobby, OriginalRow row, bool focused, bool pressed, BoardLayers layers)
    {
        if (row.Kind != OriginalRowKind.Radio)
        {
            layers.Pictures.Add(new BoardPicture(row.Art!, row.X, row.Y,
                !row.Enabled ? 0 : ComposedBoard.PlaqueFrame(row.Art!.Frames, focused, pressed)));
            var (plaque, name) = row.Key == BackKey ? (-1, Lines.Text("lobby.back")) : lobby.IsHost ? (10103, "Select...") : (10508, "View...");
            layers.Lines.Add(_text.Label(row, plaque, name, MultiplayerBoardText.LabelTint(row.Enabled, focused, pressed),
                faceId: plaque > 0 ? 0 : 10103));
            return;
        }

        // No langui row words the decals or the paint, so their fallback always shows, in Allow Custom Planes' face.
        var (id, word, ticked) = row.Key switch
        {
            CustomPlanesKey => (10112, "Allow Custom Planes", lobby.Rules.AllowCustom),
            OutlawKey => (10113, "Outlaw Components", lobby.Rules.Outlawing),
            DecalsKey => (-1, Lines.Text("lobby.custom_decals"), lobby.Rules.AllowDecals),
            _ => (-1, Lines.Text("lobby.custom_paint"), lobby.Rules.AllowPaint),
        };
        int state = !row.Enabled ? 0 : pressed ? 3 : focused ? 2 : 1;
        layers.Pictures.Add(new BoardPicture(row.Art!, row.X, row.Y, (ticked ? 4 : 0) + state));
        layers.Lines.Add(_text.Line(id, word, row.X + 60f, row.Y + 4f, 0f, Black, faceId: id > 0 ? 0 : 10112));
    }

    // The host's alone, and only while it is not Ready.
    private static bool Live(DogfightLobby lobby) => lobby.IsHost && !lobby.Ready;

    private static OriginalRow Box(string key, int row, float indent, bool enabled) =>
        new(key, string.Empty, OriginalRowKind.Radio, OriginalOutlawList.Pane.X + RowsX + indent, OriginalOutlawList.Pane.Y + RowsY + (RowPitch * row),
            216f, 26f, enabled, 1, new BoardArt(BoardArtLibrary.Ui, BoxArt, 8));

    private OriginalRow Plaque(string key, float x, float y, bool enabled) =>
        _text.Strip(key, MediumArt, OriginalOutlawList.Pane.X + x, OriginalOutlawList.Pane.Y + y, enabled, 1, 96f, 37f);
}
