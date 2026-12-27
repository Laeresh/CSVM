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
/// question. The gang is started, and first saved, by START here, so Back leaves nothing on the shelf. EDIT in the captain's
/// file opens the page on a running career's captain (<see cref="Edit"/>), where the button reads DONE.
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

    // The newspaper, and its photo's left and foot.
    private const float NewsX = 46f, NewsY = 26f, NewsHeight = 548f, NewsTilt = -1f;
    private const float PhotoX = NewsX + CareerNewspaper.PhotoX, PhotoFoot = NewsY + CareerNewspaper.PhotoY + CareerNewspaper.PhotoHeight;

    // The name under the photo clears its arrows.
    private const float NameDrop = 36f;

    // The name card and the question card, one above the other.
    private const float CardX = 652f, CardWidth = 366f;
    private const float NameY = 30f, NameHeight = 178f, NameTilt = 0.6f;
    private const float AskY = 232f, AskHeight = 280f, AskTilt = -0.5f;
    private const float Inset = 16f;
    private const float BoxHeight = 23f, BoxWidth = 170f, FieldPitch = 42f;
    private const float AnswerTop = AskY + 72f, AnswerPitch = 30f, AnswerHeight = 26f;
    private const float Arrow = 22f;
    private const float ButtonY = 524f, ButtonHeight = 26f;

    // An unanswered question's gap in the article.
    private static readonly string Gap = new('_', 31);

    private static readonly BoardTint CardPaper = new(251, 246, 226), Lit = new(230, 212, 154);

    private static readonly CaptainPronoun[] Pronouns = Enum.GetValues<CaptainPronoun>();
    private static readonly CaptainQuestion[] Questions = Enum.GetValues<CaptainQuestion>();

    private readonly CareerRosterPage _roster;
    private readonly Dictionary<CaptainQuestion, string> _answers = new();

    // The pictures on offer: the one in the save, the player's own files, then the shipped photos' stems.
    private readonly List<Shot> _photos = new();

    // The shipped photos the crew wears, which are not on offer.
    private HashSet<string> _worn = new();

    // Where the article's entries were last drawn, the opening first.
    private IReadOnlyList<(float Y, float Height)> _spans = Array.Empty<(float, float)>();

    // The boxes as typed.
    private string _first = string.Empty, _call = string.Empty, _last = string.Empty, _words = string.Empty;
    private CaptainPronoun _pronoun;
    private CaptainQuestion _question;
    private int _photo;
    private int _rolls;

    // Whether the page changes the open career's captain, in place of making a new gang's.
    private bool _editing;

    // The own picture picked, as the save keeps it and as it prints. The view keeps a texture for each image it is given.
    private (byte[] Packed, Image Print)? _own;

    /// <summary>The page of <paramref name="router"/>'s; <paramref name="roster"/> holds the gang's name and options.</summary>
    public CareerCaptainPage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerRosterPage roster)
        : base(router, career, chrome, OriginalScreen.CareerCaptain, spread: false) =>
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));

    /// <summary>Whether the focused row is one of the text boxes.</summary>
    public bool CapturingText => Chrome.Host.FocusedKey is FirstKey or CallKey or LastKey or WordsKey;

    /// <summary>The row of the question's picked answer, or of its first.</summary>
    public string AnswerKey => AnswerPrefix
        + Math.Max(0, CaptainStory.Shipped.Answers(_question).ToList().FindIndex(a => a.Key == _answers.GetValueOrDefault(_question))).ToString(CultureInfo.InvariantCulture);

    private bool Named => (ModPeople.Plain(_first, OwnCaptain.MaxFirst) + ModPeople.Plain(_last, OwnCaptain.MaxLast)).Length > 0;

    private string OwnWords => ModPeople.Plain(_words, OwnCaptain.MaxWords);

    private bool Finished => Named && Questions.All(Answered) && (_editing || Career.NameRefusal(_roster.Draft) == null);

    // The career whose captain is changed, or null for a new gang's.
    private CareerState? Edited => _editing ? Career.Current : null;

    /// <summary>Forgets the captain, so the next gang's page rolls a new one.</summary>
    public void Clear()
    {
        _photos.Clear();
        (_editing, _worn) = (false, new HashSet<string>());
    }

    /// <summary>Readies the page: the captain left by Back, or a rolled name and photo with nothing answered. A player with pictures
    /// of their own starts on the first of them.</summary>
    public void Ready()
    {
        if (_photos.Count > 0)
        {
            return;
        }

        OfferPhotos();
        Fill(Career.RollCaptain(_rolls++, _worn) with { Answers = new Dictionary<CaptainQuestion, string>() }, Questions[0]);
        ShowOwnFirst();
    }

    /// <summary>Lays <paramref name="state"/>'s captain on the page to be changed. One the career rolled comes with their name alone.</summary>
    public void Edit(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Clear();
        _editing = true;
        _worn = state.Hands.Crew.Select(c => c.File?.Photo).OfType<string>().ToHashSet();
        var captain = state.OwnCaptain ?? CaptainStory.Named(state.Hands.Captain.Name, CrewFiles.Shipped, _worn);
        if (captain.Picture is { } saved)
        {
            _photos.Add(new Shot(string.Empty, Own: true, saved));
        }

        OfferPhotos();
        Fill(captain, Questions[0]);
        if (state.OwnCaptain == null)
        {
            ShowOwnFirst();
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

        rows.Add(Plaque(PhotoBackKey, "<", PhotoX + 4f, PhotoFoot + 7f, Arrow, Arrow, _photos.Count > 1));
        rows.Add(Plaque(PhotoOnKey, ">", PhotoX + CareerNewspaper.PhotoWidth - Arrow - 4f, PhotoFoot + 7f, Arrow, Arrow, _photos.Count > 1));
        for (int i = 0; i < Questions.Length && i + 1 < _spans.Count; i++)
        {
            rows.Add(Plaque(SentencePrefix + i.ToString(CultureInfo.InvariantCulture), string.Empty, NewsX + CareerNewspaper.TextX - 3f, _spans[i + 1].Y,
                CareerNewspaper.TextWidth + 6f, _spans[i + 1].Height));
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
        rows.Add(Plaque(StartKey, Lines.Text(_editing ? "career_sortie.done" : "career.start"), 844f, ButtonY, 96f, ButtonHeight, Finished));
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
                Fill(Career.RollCaptain(_rolls++, _worn), Questions[^1]);
                break;
            case BackKey:
                Back();
                break;
            case WordsKey or StartKey when Finished && _editing:
                Career.EditCaptain(Made());
                Router.LeaveCaptain();
                break;
            case WordsKey or StartKey when Finished:
                Router.StartGang(Made());
                break;
        }
    }

    /// <summary>Back to the gang's name and options, the captain kept. A captain being changed stays as they were.</summary>
    public override bool Back()
    {
        if (_editing)
        {
            Router.LeaveCaptain();
            return true;
        }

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
        var news = ComposeNews(focused);
        var name = CareerNewspaper.Sheet(CardX, NameY, CardWidth, NameHeight, NameTilt, CardPaper);
        var ask = CareerNewspaper.Sheet(CardX, AskY, CardWidth, AskHeight, AskTilt, CardPaper);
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

        _question = question;

        // A photo that is not on offer leaves the first shipped one.
        int at = _photos.FindIndex(p => captain.Picture != null ? p.Saved == captain.Picture : !p.Own && p.Name == captain.Photo);
        Show(at >= 0 ? at : Math.Max(0, _photos.FindIndex(p => !p.Own)));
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
            Chrome.Host.FocusKey(AnswerKey);
        }
    }

    private void Turn(int step) => _question = Questions[Math.Clamp((int)_question + step, 0, Questions.Length - 1)];

    // The next picture along, wrapping. An own file that does not decode is passed over.
    private void StepPhoto(int step)
    {
        for (int tried = 0; tried < _photos.Count; tried++)
        {
            if (Show((_photo + step + _photos.Count) % _photos.Count))
            {
                return;
            }
        }
    }

    // Shows picture `at`; false for an own one that does not decode.
    private bool Show(int at)
    {
        (_photo, _own) = (at, null);
        var shot = _photos[at];
        if (shot.Own && (shot.Saved ?? PersonPhotos.Packed(shot.Name)) is { } packed && PersonPhotos.OfCaptain(packed) is { } print)
        {
            _own = (packed, print);
        }

        return !shot.Own || _own != null;
    }

    private void OfferPhotos()
    {
        _photos.AddRange(CaptainPictures.In(CaptainPictures.Folder).Select(p => new Shot(p, Own: true)));
        _photos.AddRange(new[] { false, true }.SelectMany(CrewFiles.Shipped.PilotPhotos).Where(p => !_worn.Contains(p)).Select(p => new Shot(p, Own: false)));
        if (_photos.TrueForAll(p => p.Own))
        {
            _photos.Add(new Shot(string.Empty, Own: false));
        }
    }

    // The player's first own picture that decodes, where there is one.
    private void ShowOwnFirst()
    {
        if (_photos[0].Own)
        {
            _photo = _photos.Count - 1;
            StepPhoto(1);
        }
    }

    // The newspaper, a gap for each unanswered question. The answer under the cursor prints before it is picked, and the
    // question's sentence is lit.
    private BoardLayers ComposeNews(string? focused)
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

        var article = CaptainStory.Shipped.Print(captain, Edited?.Name ?? _roster.Draft.Trim(), Edited?.Options ?? _roster.Options);
        var photo = _own is { } own ? new BoardArt(BoardArtLibrary.Held, _photos[_photo].Name, Pixels: own.Print) : PersonPhotos.ArtOf(captain);
        int asked = (int)_question + 1;
        return CareerNewspaper.Print(NewsX, NewsY, NewsHeight, NewsTilt, article with { Sentences = article.Sentences.Select(s => s.Length > 0 ? s : Gap).ToList() },
            captain.Name, photo, NameDrop, article.Sentences[asked].Length > 0 ? (asked, Lit) : null, spans => _spans = spans);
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

    // A picture on offer: an own file's path or a shipped photo's stem, or the packed one the save holds.
    private sealed record Shot(string Name, bool Own, byte[]? Saved = null);
}
