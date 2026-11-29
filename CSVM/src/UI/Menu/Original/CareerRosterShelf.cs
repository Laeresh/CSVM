using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's gang roster, the CAREER door: the saved gangs' logs stand spine out across the bare table,
/// the blank one last. A spine opens its gang, the SCUTTLE plaque under it asks to scuttle it. The blank
/// log's label is the name box, with START under it. The rows keep <see cref="CareerRosterPage"/>'s keys, and a press
/// on them is that page's, so its words and rules (<see cref="CareerRosterContent"/>) hold here unchanged.
/// </summary>
internal sealed class CareerRosterShelf : CareerLogbookPage
{
    /// <summary>A saved gang's SCUTTLE plaque ahead of its index, as <c>LB_SCUTTLE_0</c>.</summary>
    public const string ScuttleRowPrefix = "LB_SCUTTLE_";

    /// <summary>A standing log's body, the gap between two and the row's top; the plaque under each and its gap.</summary>
    internal const float SpineWidth = 84f;
    internal const float SpineHeight = 400f;
    internal const float SpineGap = 16f;
    internal const float SpineY = 70f;
    internal const float PlaqueHeight = 26f;
    internal const float PlaqueGap = 14f;

    // The scrapbook roster lists eight gangs; nine logs fill the shelf.
    private const int ListedGangs = 8;

    private static readonly BoardCaret Caret = new(35, 26, 10, 1f, 18f);

    private readonly OriginalCareerScreen _scrapbook;

    /// <summary>The roster of <paramref name="router"/>'s; <paramref name="scrapbook"/> holds the typed name and the actions.</summary>
    public CareerRosterShelf(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, OriginalCareerScreen scrapbook)
        : base(router, career, chrome, OriginalScreen.CareerRoster, spread: false) =>
        _scrapbook = scrapbook ?? throw new ArgumentNullException(nameof(scrapbook));

    /// <summary>Where the log <paramref name="index"/> of <paramref name="count"/> stands: the row is centred on the board.</summary>
    public static float SpineX(int index, int count) =>
        ((BoardFit.WideWidth - (count * SpineWidth) - ((count - 1) * SpineGap)) / 2f) + (index * (SpineWidth + SpineGap));

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var gangs = Career.Careers.Take(ListedGangs).ToList();
        float plaqueY = SpineY + SpineHeight + PlaqueGap;
        for (int i = 0; i < gangs.Count; i++)
        {
            float x = SpineX(i, gangs.Count + 1);
            string index = i.ToString(CultureInfo.InvariantCulture);
            rows.Add(new OriginalRow(CareerRosterPage.GangRowPrefix + index, CareerRosterContent.GangLabel(Career, gangs[i]), OriginalRowKind.TextButton,
                x, SpineY, SpineWidth, SpineHeight, true, 0, null));
            rows.Add(new OriginalRow(ScuttleRowPrefix + index, "SCUTTLE", OriginalRowKind.TextButton, x, plaqueY, SpineWidth, PlaqueHeight, true, 0, null));
        }

        float blank = SpineX(gangs.Count, gangs.Count + 1);
        var (lx, ly, lw, lh) = CareerLogbookChrome.SpineLabel(blank, SpineY);
        rows.Add(new OriginalRow(CareerRosterPage.NameKey, _scrapbook.Draft, OriginalRowKind.TextField, lx, ly, lw, lh, true, 0, null));
        rows.Add(new OriginalRow(CareerRosterPage.StartKey, "START", OriginalRowKind.TextButton, blank, plaqueY, SpineWidth, PlaqueHeight,
            Career.NameRefusal(_scrapbook.Draft) == null, 0, null));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, ScuttleRowPrefix) is { } gang)
        {
            if (gang < Career.Careers.Count)
            {
                _scrapbook.AskScuttle(Career.Careers[gang]);
            }

            return;
        }

        Router.ScrapbookAction(row);
    }

    /// <summary>The logs on the bare table, each over its plaque, and the name box's refusal under START.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        bool dialog = Chrome.Host.DialogOpen;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            bool focused = i == focus && !dialog;
            if (OriginalWidgets.Indexed(row.Key, CareerRosterPage.GangRowPrefix) != null)
            {
                Chrome.ComposeSpine(layers, row.X, row.Y, blank: false, row.Label, focused ? row : null);
            }
            else if (row.Key == CareerRosterPage.NameKey)
            {
                // An empty box shows what it asks for until the cursor stands in it.
                bool prompt = row.Label.Length == 0 && !focused;
                Chrome.ComposeSpine(layers, row.X - 20f, SpineY, blank: true, prompt ? "Name the gang" : row.Label, focused ? row : null,
                    focused ? Caret : null, prompt ? CareerLogbookChrome.Faded : null);
            }
            else
            {
                Chrome.ComposePlaque(row, focused, layers);
            }
        }

        if (CareerRosterContent.Refusal(Career, _scrapbook.Draft) is { } refusal && rows.FirstOrDefault(r => r.Key == CareerRosterPage.StartKey) is { } start)
        {
            float width = 2f * (SpineWidth + SpineGap);
            float x = Math.Clamp(start.X + (SpineWidth / 2f) - (width / 2f), 0f, BoardFit.WideWidth - width);
            layers.Lines.Add(new BoardLine(refusal, x, start.Y + PlaqueHeight + 6f, width, CareerLogbookChrome.DetailSize, BoardInk.Row,
                Justify: BoardJustify.Center, Bold: true, Colour: CareerLogbookChrome.Alarm));
        }
    }
}
