using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// Draws the newspaper with the captain's article. The front page (<see cref="Print"/>) lies on the captain page and over the
/// log, the folded <see cref="Clipping"/> in the captain's file.
/// </summary>
internal static class CareerNewspaper
{
    public const float Width = 560f;

    // From the paper's corner: the photo, and the article's column beside it.
    public const float PhotoX = 20f, PhotoY = 122f, PhotoWidth = 196f, PhotoHeight = 237f;
    public const float TextX = 236f, TextWidth = 306f;

    private const float PrintX = 18f, PrintWidth = Width - 36f;

    // The type in authored pixels. TUNE.
    private const float MastheadSize = 33f, HeadlineSize = 17f, ArticleSize = 14f, CaptionSize = 11f;
    private const float ClipMastheadSize = 12f, ClipHeadlineSize = 15f;

    private static readonly BoardTint Newsprint = new(239, 233, 218);

    /// <summary>A paper with its shadow, turned about its middle with all that is laid on it.</summary>
    public static BoardLayers Sheet(float x, float y, float width, float height, float tilt, BoardTint paper)
    {
        var sheet = CareerLogbookChrome.Card(tilt, x + (width / 2f), y + (height / 2f));
        sheet.Fills.Add(new BoardFill(x + 3f, y + 4f, width, height, 0, 0, 0, 0.3f));
        sheet.Fills.Add(new BoardFill(x, y, width, height, paper.R, paper.G, paper.B));
        return sheet;
    }

    /// <summary>The front page at (<paramref name="x"/>, <paramref name="y"/>), with the paper's name, the headline, the photo and
    /// the article. The captain's <paramref name="name"/> stands <paramref name="nameDrop"/> under the photo. <paramref name="lit"/> marks one
    /// sentence. <paramref name="spans"/> hears where each was drawn.</summary>
    public static BoardLayers Print(float x, float y, float height, float tilt, CaptainArticle article, string name, BoardArt? photo,
        float nameDrop = 10f, (int Entry, BoardTint Colour)? lit = null, Action<IReadOnlyList<(float Y, float Height)>>? spans = null)
    {
        ArgumentNullException.ThrowIfNull(article);
        var news = Sheet(x, y, Width, height, tilt, Newsprint);
        BoardTint ink = CareerLogbookChrome.Ink, faded = CareerLogbookChrome.Faded;
        news.Lines.Add(Serif(article.Paper, x + PrintX, y + 14f, PrintWidth, MastheadSize));
        news.Strokes.Add(new BoardStroke(x + PrintX, y + 62f, x + PrintX + PrintWidth, y + 62f, ink.R, ink.G, ink.B));
        news.Strokes.Add(new BoardStroke(x + PrintX, y + 66f, x + PrintX + PrintWidth, y + 66f, ink.R, ink.G, ink.B) { Width = 1f });
        if (article.Headline.Length > 0)
        {
            news.Lines.Add(Serif(article.Headline, x + PrintX, y + 78f, PrintWidth, HeadlineSize));
        }
        else
        {
            news.Strokes.Add(new BoardStroke(x + PrintX + 97f, y + 98f, x + PrintX + PrintWidth - 97f, y + 98f, faded.R, faded.G, faded.B) { Width = 1f });
        }

        news.Fills.Add(new BoardFill(x + PhotoX, y + PhotoY, PhotoWidth, PhotoHeight, faded.R, faded.G, faded.B, Border: true));
        if (photo != null)
        {
            news.Pictures.Add(new BoardPicture(photo, x + PhotoX + 1f, y + PhotoY + 1f, Width: PhotoWidth - 2f, Height: PhotoHeight - 2f));
        }

        news.Lines.Add(Serif(name, x + PhotoX, y + PhotoY + PhotoHeight + nameDrop, PhotoWidth, CaptionSize));
        news.Notes.Add(new BoardNote(article.Sentences.ToList(), x + TextX, y + PhotoY - 2f, TextWidth, height - PhotoY - 22f, 7f, ArticleSize, BoardInk.Row, Shrink: true)
        {
            Face = LanguiFace.Chart(bold: false),
            Colour = ink,
            Lit = lit,
            Spans = spans,
        });
        return news;
    }

    /// <summary>The clipping folded to its top: the paper's name, the headline and the first lines of print, too small to read.</summary>
    public static BoardLayers Clipping(float x, float y, float width, float height, float tilt, CaptainArticle article)
    {
        ArgumentNullException.ThrowIfNull(article);
        var clip = Sheet(x, y, width, height, tilt, Newsprint);
        BoardTint ink = CareerLogbookChrome.Ink, faded = CareerLogbookChrome.Faded;
        clip.Lines.Add(Serif(article.Paper, x + 8f, y + 6f, width - 16f, ClipMastheadSize));
        clip.Strokes.Add(new BoardStroke(x + 8f, y + 25f, x + width - 8f, y + 25f, ink.R, ink.G, ink.B) { Width = 1f });
        clip.Lines.Add(new BoardLine(article.Headline, x + 8f, y + 31f, width - 16f, ClipHeadlineSize, BoardInk.Row, Justify: BoardJustify.Center,
            Face: LanguiFace.Chart(bold: true), Colour: ink)
        { Height = 40f });
        float column = (width - 24f) / 2f;
        for (int i = 0; i < 10; i++)
        {
            float left = x + 8f + (i / 5 * (column + 8f)), top = y + 78f + (i % 5 * 6f);
            clip.Strokes.Add(new BoardStroke(left, top, left + (i % 5 == 3 ? column * 0.7f : column), top, faded.R, faded.G, faded.B, 0.45f) { Width = 2f });
        }

        // The fold at its foot, the back of the paper in shade.
        clip.Fills.Add(new BoardFill(x, y + height - 6f, width, 6f, 0, 0, 0, 0.12f));
        return clip;
    }

    // A line centred in the newspaper's own type.
    private static BoardLine Serif(string text, float x, float y, float width, float size) =>
        new(text, x, y, width, size, BoardInk.Row, Justify: BoardJustify.Center, Face: LanguiFace.Chart(bold: true), Colour: CareerLogbookChrome.Ink) { Marquee = true };
}
