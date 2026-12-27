using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The new gang's captain, made after its name and options: three papers on the table. The newspaper on the left prints the
/// article (<see cref="CaptainStory"/>) with the picture and its arrows. Beside it lie a card with the name and the pronoun,
/// and one with a question at a time. An answer under the cursor prints at once, lit, and a press on a sentence opens its
/// question. The gang is started, and first saved,
/// by START here, so Back leaves nothing on the shelf.
/// </summary>
internal sealed class CareerCaptainPage : CareerLogbookPage
{
    public const string FirstKey = "CP_E_FIRST";
    public const string CallKey = "CP_E_CALL";
    public const string LastKey = "CP_E_LAST";
    public const string WordsKey = "CP_E_WORDS";
    public const string PronounPrefix = "CP_PRONOUN_";
    public const string AnswerPrefix = "CP_ANSWER_";
    /// <summary>A sentence of the article, ahead of its question's index: a press opens the question.</summary>
    public const string SentencePrefix = "CP_SENTENCE_";
    public const string PhotoBackKey = "CP_PHOTO_BACK";
    public const string PhotoOnKey = "CP_PHOTO_ON";
    public const string QuestionBackKey = "CP_QUESTION_BACK";
    public const string QuestionOnKey = "CP_QUESTION_ON";
    public const string BackKey = "CP_BACK";
    public const string RandomKey = "CP_RANDOM";
    public const string StartKey = "CP_START";

    // The newspaper, its photo and its article's box.
    private const float NewsX = 46f, NewsY = 26f, NewsWidth = 560f, NewsHeight = 548f, NewsTilt = -1f;
    private const float PrintX = NewsX + 18f, PrintWidth = NewsWidth - 36f;
    private const float PhotoX = NewsX + 20f, PhotoY = NewsY + 122f, PhotoWidth = 196f, PhotoHeight = 237f;
    private const float TextX = NewsX + 236f, TextWidth = 306f, TextHeight = NewsHeight - 144f;

    // The name card and the question card, one above the other.
    private const float CardX = 652f, CardWidth = 366f;
    private const float NameY = 30f, NameHeight = 178f, NameTilt = 0.6f;
    private const float AskY = 232f, AskHeight = 280f, AskTilt = -0.5f;
    private const float Inset = 16f;
    private const float BoxHeight = 23f, BoxWidth = 170f, FieldPitch = 42f;
    private const float AnswerTop = AskY + 72f, AnswerPitch = 30f, AnswerHeight = 26f;
    private const float Arrow = 22f;
    private const float ButtonY = 524f, ButtonHeight = 26f;

    // The newspaper's type in authored pixels. TUNE.
    private const float MastheadSize = 33f, HeadlineSize = 17f, ArticleSize = 14f, CaptionSize = 11f;

    // An unanswered question's gap in the article.
    private static readonly string Gap = new('_', 31);

    private static readonly BoardTint Newsprint = new(239, 233, 218), CardPaper = new(251, 246, 226), Lit = new(230, 212, 154);

    private static readonly CaptainPronoun[] Pronouns = Enum.GetValues<CaptainPronoun>();
    private static readonly CaptainQuestion[] Questions = Enum.GetValues<CaptainQuestion>();

    private readonly CareerRosterPage _roster;
    private readonly Dictionary<CaptainQuestion, string> _answers = new();

    // The pictures on offer: the player's own files, then the shipped photos' stems.
    private readonly List<(string Name, bool Own)> _photos = new();

    // Where the article's entries were last drawn, the opening first.
    private IReadOnlyList<(float Y, float Height)> _spans = Array.Empty<(float, float)>();

    // The boxes as typed.
    private string _first = string.Empty, _call = string.Empty, _last = string.Empty, _words = string.Empty;
    private CaptainPronoun _pronoun;
    private CaptainQuestion _question;
    private int _photo;
    private int _rolls;

    // The own picture picked, as the save keeps it and as it prints. The view keeps a texture for each image it is given.
    private (byte[] Packed, Image Print)? _own;

    /// <summary>The page of <paramref name="router"/>'s; <paramref name="roster"/> holds the gang's name and options.</summary>
    public CareerCaptainPage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerRosterPage roster)
        : base(router, career, chrome, OriginalScreen.CareerCaptain, spread: false) =>
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));

    /// <summary>Whether the focused row is one of the text boxes.</summary>
    public bool CapturingText => Chrome.Host.FocusedKey is FirstKey or CallKey or LastKey or WordsKey;

    private bool Named => (ModPeople.Plain(_first, OwnCaptain.MaxFirst) + ModPeople.Plain(_last, OwnCaptain.MaxLast)).Length > 0;

    private string OwnWords => ModPeople.Plain(_words, OwnCaptain.MaxWords);

    private bool Finished => Named && Questions.All(Answered) && Career.NameRefusal(_roster.Draft) == null;

    /// <summary>Forgets the captain, so the next gang's page rolls a new one.</summary>
    public void Clear() => _photos.Clear();

    /// <summary>Readies the page: the captain left by Back, or a rolled name and photo with nothing answered. A player with pictures
    /// of their own starts on the first of them.</summary>
    public void Ready()
    {
        if (_photos.Count > 0)
        {
            return;
        }

        _photos.AddRange(CaptainPictures.In(CaptainPictures.Folder).Select(p => (p, true)));
        int own = _photos.Count;
        _photos.AddRange(new[] { false, true }.SelectMany(CrewFiles.Shipped.PilotPhotos).Select(p => (p, false)));
        if (_photos.Count == 0)
        {
            _photos.Add((string.Empty, false));
        }

        Fill(Career.RollCaptain(_rolls++) with { Answers = new Dictionary<CaptainQuestion, string>() }, Questions[0]);
        if (own > 0)
        {
            _photo = _photos.Count - 1;
            StepPhoto(1);
        }
    }

    /// <summary>Lays <paramref name="captain"/> on the page at <paramref name="question"/>, for a posed capture.</summary>
    public void Pose(OwnCaptain captain, CaptainQuestion question)
    {
        Ready();
        Fill(captain, question);
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        static OriginalRow Plaque(string key, string label, float x, float y, float width, float height, bool enabled = true) =>
            new(key, label, OriginalRowKind.TextButton, x, y, width, height, enabled, 0, null);
        static OriginalRow Box(string key, string text, float x, float y, float width) =>
            new(key, text, OriginalRowKind.TextField, x, y, width, BoxHeight, true, 0, null);

        rows.Add(Plaque(PhotoBackKey, "<", PhotoX + 4f, PhotoY + PhotoHeight + 7f, Arrow, Arrow, _photos.Count > 1));
        rows.Add(Plaque(PhotoOnKey, ">", PhotoX + PhotoWidth - Arrow - 4f, PhotoY + PhotoHeight + 7f, Arrow, Arrow, _photos.Count > 1));
        for (int i = 0; i < Questions.Length && i + 1 < _spans.Count; i++)
        {
            rows.Add(Plaque(SentencePrefix + i.ToString(CultureInfo.InvariantCulture), string.Empty, TextX - 3f, _spans[i + 1].Y, TextWidth + 6f, _spans[i + 1].Height));
        }

        rows.Add(Box(FirstKey, _first, CardX + Inset, FieldY(0), BoxWidth));
        rows.Add(Box(CallKey, _call, CardX + Inset, FieldY(1), BoxWidth));
        rows.Add(Box(LastKey, _last, CardX + Inset, FieldY(2), BoxWidth));
        for (int i = 0; i < Pronouns.Length; i++)
        {
            rows.Add(Plaque(PronounPrefix + i.ToString(CultureInfo.InvariantCulture), Lines.Text(Pronouns[i] switch
            {
                CaptainPronoun.He => "career.captain_he",
                CaptainPronoun.She => "career.captain_she",
                _ => "career.captain_they",
            }), CardX + 200f + (i * 51f), FieldY(0), 45f, BoxHeight));
        }

        float right = CardX + CardWidth - Inset;
        rows.Add(Plaque(QuestionBackKey, "<", right - (2f * Arrow) - 4f, AskY + 14f, Arrow, Arrow, _question != Questions[0]));
        rows.Add(Plaque(QuestionOnKey, ">", right - Arrow, AskY + 14f, Arrow, Arrow, _question != Questions[^1]));
        var answers = CaptainStory.Shipped.Answers(_question);
        for (int i = 0; i < answers.Count; i++)
        {
            rows.Add(CareerLogbookChrome.ListRow(AnswerPrefix, i, answers[i].Say ?? $"\"{answers[i].Print}\"", CardX + Inset, AnswerTop + (i * AnswerPitch)) with
            { Width = CardWidth - (2f * Inset), Height = AnswerHeight });
        }

        if (_question == CaptainQuestion.Words)
        {
            rows.Add(Box(WordsKey, _words, CardX + Inset, AskY + AskHeight - Inset - BoxHeight, CardWidth - (2f * Inset)));
        }

        rows.Add(Plaque(BackKey, Lines.Text("career.captain_back"), 640f, ButtonY, 84f, ButtonHeight));
        rows.Add(Plaque(RandomKey, Lines.Text("career.captain_random"), 732f, ButtonY, 104f, ButtonHeight));
        rows.Add(Plaque(StartKey, Lines.Text("career.start"), 844f, ButtonY, 96f, ButtonHeight, Finished));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, PronounPrefix) is { } pronoun)
        {
            _pronoun = Pronouns[pronoun];
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, AnswerPrefix) is { } answer)
        {
            Answer(answer);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, SentencePrefix) is { } sentence)
        {
            _question = Questions[sentence];
            FocusAnswer();
            return;
        }

        switch (row.Key)
        {
            case PhotoBackKey or PhotoOnKey:
                StepPhoto(row.Key == PhotoOnKey ? 1 : -1);
                break;
            case QuestionBackKey or QuestionOnKey:
                Turn(row.Key == QuestionOnKey ? 1 : -1);
                break;
            case FirstKey or CallKey or LastKey:
                // Enter goes down the card and on to the interview.
                Chrome.Host.FocusKey(row.Key == FirstKey ? CallKey : row.Key == CallKey ? LastKey : AnswerPrefix + "0");
                break;
            case RandomKey:
                Fill(Career.RollCaptain(_rolls++), Questions[^1]);
                break;
            case BackKey:
                Back();
                break;
            case WordsKey or StartKey when Finished:
                Router.StartGang(Made());
                break;
        }
    }

    /// <summary>Back to the gang's name and options, the captain kept.</summary>
    public override bool Back()
    {
        Chrome.Host.Open(OriginalScreen.CareerRoster);
        Chrome.Host.FocusKey(CareerRosterPage.StartKey);
        return true;
    }

    /// <summary>Typed characters and Backspace into the focused box; false when the frame typed nothing.</summary>
    public bool Type(MenuCommands commands, List<string> cues)
    {
        static bool Takes(char c) => !char.IsControl(c);
        return Chrome.Host.FocusedKey switch
        {
            FirstKey => OriginalHangarScreen.TypeInto(ref _first, commands, cues, Takes, OwnCaptain.MaxFirst),
            CallKey => OriginalHangarScreen.TypeInto(ref _call, commands, cues, Takes, OwnCaptain.MaxCall),
            LastKey => OriginalHangarScreen.TypeInto(ref _last, commands, cues, Takes, OwnCaptain.MaxLast),
            WordsKey => OriginalHangarScreen.TypeInto(ref _words, commands, cues, Takes, OwnCaptain.MaxWords),
            _ => false,
        };
    }

    /// <inheritdoc/>
    public override void ComposeTable(BoardLayers table)
    {
        ArgumentNullException.ThrowIfNull(table);
        table.Backdrop.Add(CareerLogbookChrome.Picture("table", 0f, 0f, BoardFit.WideWidth, BoardFit.AuthoredHeight));
    }

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        string? focused = focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen ? rows[focus].Key : null;
        var news = Sheet(NewsX, NewsY, NewsWidth, NewsHeight, NewsTilt, Newsprint);
        var name = Sheet(CardX, NameY, CardWidth, NameHeight, NameTilt, CardPaper);
        var ask = Sheet(CardX, AskY, CardWidth, AskHeight, AskTilt, CardPaper);
        ComposeNews(news, focused);
        ComposeCards(name, ask);

        foreach (var row in rows)
        {
            var paper = row.Y >= ButtonY ? layers : row.X < CardX ? news : row.Y < AskY ? name : ask;
            bool marked = row.Key == focused;
            if (row.Kind == OriginalRowKind.TextField)
            {
                CareerLogbookChrome.ComposeNameBox(paper, row.Label, row.X, row.Y, row.Width, row.Height, marked);
                if (marked)
                {
                    Chrome.ComposeFocus(row with { X = row.X - 3f, Y = row.Y - 3f, Width = row.Width + 6f, Height = row.Height + 6f }, paper);
                }
            }
            else if (OriginalWidgets.Indexed(row.Key, AnswerPrefix) is { } answer)
            {
                paper.Strokes.Add(new BoardStroke(row.X, row.Y + AnswerPitch - 2f, row.X + row.Width, row.Y + AnswerPitch - 2f, 157, 179, 196) { Width = 1f });
                if (Picked(answer))
                {
                    // The marker pen's colour, since a list row's own wash does not show on this paper.
                    paper.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, Lit.R, Lit.G, Lit.B));
                }

                Chrome.ComposeListRow(row, marked, picked: false, paper, plain: _question == CaptainQuestion.Words);
            }
            else if (row.Key.StartsWith(SentencePrefix, StringComparison.Ordinal))
            {
                if (marked)
                {
                    Chrome.ComposeFocus(row, paper);
                }
            }
            else
            {
                // The pronouns that are not picked stand greyed, though each takes a press.
                bool lit = OriginalWidgets.Indexed(row.Key, PronounPrefix) is { } pronoun ? Pronouns[pronoun] == _pronoun : row.Enabled;
                Chrome.ComposePlaque(row with { Enabled = lit }, marked, paper);
            }
        }

        layers.AddPage(news, 0f);
        layers.AddPage(name, 0f);
        layers.AddPage(ask, 0f);
    }

    private static float FieldY(int field) => NameY + 52f + (field * FieldPitch);

    // A paper on the table with its shadow, turned about its middle with all that is laid on it.
    private static BoardLayers Sheet(float x, float y, float width, float height, float tilt, BoardTint paper)
    {
        var sheet = CareerLogbookChrome.Card(tilt, x + (width / 2f), y + (height / 2f));
        sheet.Fills.Add(new BoardFill(x + 3f, y + 4f, width, height, 0, 0, 0, 0.3f));
        sheet.Fills.Add(new BoardFill(x, y, width, height, paper.R, paper.G, paper.B));
        return sheet;
    }

    // A line centred in the newspaper's own type.
    private static BoardLine Serif(string text, float x, float y, float width, float size) =>
        new(text, x, y, width, size, BoardInk.Row, Justify: BoardJustify.Center, Face: LanguiFace.Chart(bold: true), Colour: CareerLogbookChrome.Ink) { Marquee = true };

    private bool Answered(CaptainQuestion question) =>
        (question == CaptainQuestion.Words && OwnWords.Length > 0) || CaptainStory.Shipped.Answers(question).Any(a => a.Key == _answers.GetValueOrDefault(question));

    private bool Picked(int answer) =>
        CaptainStory.Shipped.Answers(_question)[answer].Key == _answers.GetValueOrDefault(_question) && (_question != CaptainQuestion.Words || OwnWords.Length == 0);

    // The captain as the page stands. One without any name reads as dots in the article and cannot start.
    private OwnCaptain Made() => new(Named ? _first : "...", _call, _last, _pronoun)
    {
        Answers = new Dictionary<CaptainQuestion, string>(_answers),
        Words = OwnWords.Length > 0 ? OwnWords : null,
        Photo = _own == null && _photos[_photo].Name.Length > 0 ? _photos[_photo].Name : null,
        Picture = _own?.Packed,
    };

    private void Fill(OwnCaptain captain, CaptainQuestion question)
    {
        (_first, _call, _last, _pronoun, _words) = (captain.First, captain.Call, captain.Last, captain.Pronoun, captain.Words ?? string.Empty);
        _answers.Clear();
        foreach (var (asked, key) in captain.Answers)
        {
            _answers[asked] = key;
        }

        (_photo, _own, _question) = (Math.Max(0, _photos.IndexOf((captain.Photo ?? string.Empty, false))), null, question);
    }

    private void Answer(int answer)
    {
        _answers[_question] = CaptainStory.Shipped.Answers(_question)[answer].Key;
        if (_question != CaptainQuestion.Words)
        {
            Turn(1);
        }
        else
        {
            _words = string.Empty;
        }

        if (_question == CaptainQuestion.Words && Finished && !Chrome.Host.Press.Pointer)
        {
            Chrome.Host.FocusKey(StartKey);
        }
        else
        {
            FocusAnswer();
        }
    }

    // The cursor on the question's picked answer, or its first. A click leaves it where the pointer is.
    private void FocusAnswer()
    {
        if (!Chrome.Host.Press.Pointer)
        {
            int picked = CaptainStory.Shipped.Answers(_question).ToList().FindIndex(a => a.Key == _answers.GetValueOrDefault(_question));
            Chrome.Host.FocusKey(AnswerPrefix + Math.Max(0, picked).ToString(CultureInfo.InvariantCulture));
        }
    }

    private void Turn(int step) => _question = Questions[Math.Clamp((int)_question + step, 0, Questions.Length - 1)];

    // The next picture along, wrapping. An own file that does not decode is passed over.
    private void StepPhoto(int step)
    {
        for (int tried = 0; tried < _photos.Count; tried++)
        {
            _photo = (_photo + step + _photos.Count) % _photos.Count;
            _own = null;
            if (!_photos[_photo].Own)
            {
                return;
            }

            if (PersonPhotos.Packed(_photos[_photo].Name) is { } packed && PersonPhotos.OfCaptain(new OwnCaptain("...", null, null, _pronoun) { Picture = packed }) is { } print)
            {
                _own = (packed, print);
                return;
            }
        }
    }

    // The newspaper: its name, the headline, the photo with the captain's name under it, and the article. The answer under the
    // cursor prints before it is picked, and the question's sentence is lit.
    private void ComposeNews(BoardLayers news, string? focused)
    {
        var captain = Made();
        var answers = CaptainStory.Shipped.Answers(_question);
        if (focused != null && OriginalWidgets.Indexed(focused, AnswerPrefix) is { } at && at < answers.Count)
        {
            captain = captain with
            {
                Answers = new Dictionary<CaptainQuestion, string>(_answers) { [_question] = answers[at].Key },
                Words = _question == CaptainQuestion.Words ? null : captain.Words,
            };
        }

        var article = CaptainStory.Shipped.Print(captain, _roster.Draft.Trim(), _roster.Options);
        news.Lines.Add(Serif(article.Paper, PrintX, NewsY + 14f, PrintWidth, MastheadSize));
        var ink = CareerLogbookChrome.Ink;
        news.Strokes.Add(new BoardStroke(PrintX, NewsY + 62f, PrintX + PrintWidth, NewsY + 62f, ink.R, ink.G, ink.B));
        news.Strokes.Add(new BoardStroke(PrintX, NewsY + 66f, PrintX + PrintWidth, NewsY + 66f, ink.R, ink.G, ink.B) { Width = 1f });
        if (article.Headline.Length > 0)
        {
            news.Lines.Add(Serif(article.Headline, PrintX, NewsY + 78f, PrintWidth, HeadlineSize));
        }
        else
        {
            var faded = CareerLogbookChrome.Faded;
            news.Strokes.Add(new BoardStroke(PrintX + 97f, NewsY + 98f, PrintX + PrintWidth - 97f, NewsY + 98f, faded.R, faded.G, faded.B) { Width = 1f });
        }

        var frame = CareerLogbookChrome.Faded;
        news.Fills.Add(new BoardFill(PhotoX, PhotoY, PhotoWidth, PhotoHeight, frame.R, frame.G, frame.B, Border: true));
        var art = _own is { } own ? new BoardArt(BoardArtLibrary.Held, _photos[_photo].Name, Pixels: own.Print)
            : CrewFiles.Shipped.PhotoPath(captain.Photo) is { } path ? new BoardArt(BoardArtLibrary.Loose, path) : null;
        if (art != null)
        {
            news.Pictures.Add(new BoardPicture(art, PhotoX + 1f, PhotoY + 1f, Width: PhotoWidth - 2f, Height: PhotoHeight - 2f));
        }

        news.Lines.Add(Serif(captain.Name, PhotoX, PhotoY + PhotoHeight + 36f, PhotoWidth, CaptionSize));
        var printed = article.Sentences;
        news.Notes.Add(new BoardNote(printed.Select(s => s.Length > 0 ? s : Gap).ToList(), TextX, PhotoY - 2f, TextWidth, TextHeight, 7f, ArticleSize, BoardInk.Row, Shrink: true)
        {
            Face = LanguiFace.Chart(bold: false),
            Colour = CareerLogbookChrome.Ink,
            Spans = spans => _spans = spans,
            Lit = printed[(int)_question + 1].Length > 0 ? ((int)_question + 1, Lit) : null,
        });
    }

    private void ComposeCards(BoardLayers name, BoardLayers ask)
    {
        float x = CardX + Inset, width = CardWidth - (2f * Inset), size = CareerLogbookChrome.DetailSize;
        CareerLogbookChrome.Write(name, Lines.Text("career.captain_card"), x, NameY + 12f, width, size, bold: true, CareerLogbookChrome.Faded);
        string[] fields = { "career.captain_first", "career.captain_call", "career.captain_last" };
        for (int i = 0; i < fields.Length; i++)
        {
            CareerLogbookChrome.Write(name, Lines.Text(fields[i]), x, FieldY(i) - 18f, BoxWidth, size, bold: false, CareerLogbookChrome.Faded);
        }

        CareerLogbookChrome.Write(ask, Lines.Format("career.captain_question", (int)_question + 1, Questions.Length), x, AskY + 16f, width - 60f, size, bold: false, CareerLogbookChrome.Faded);
        CareerLogbookChrome.Write(ask, CaptainStory.Shipped.Ask(_question), x, AskY + 40f, width, CareerLogbookChrome.RowSize, bold: true);
        if (_question == CaptainQuestion.Words)
        {
            CareerLogbookChrome.Write(ask, Lines.Text("career.captain_words"), x, AskY + AskHeight - Inset - BoxHeight - 18f, width, size, bold: false, CareerLogbookChrome.Faded);
        }
    }
}
