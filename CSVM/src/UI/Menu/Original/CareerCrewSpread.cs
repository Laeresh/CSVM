using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerCrewContent;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;
using static CSVM.UI.Menu.Original.CareerPrizesContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Crew tab, the crew page as a spread. The crew stands down the left page, scrolled, over the brig and
/// the Articles with CHANGE. The right page lists the port's recruits with HIRE. Picking a member lays their personnel
/// file over the recruits, with FIRE and a pilot's raises or the captain's clipping and EDIT. A captive's file holds RANSOM, RECRUIT and RELEASE, a recruit's HIRE. Those rows keep
/// <see cref="CareerCrewPage"/>'s or the port's sale keys, and a press goes to that page.
/// </summary>
internal sealed class CareerCrewSpread : CareerLogbookPage
{
    /// <summary>A member's row on the left page ahead of its crew index; a press picks it.</summary>
    public const string MemberRowPrefix = "LW_MEMBER_";

    /// <summary>A captive's row in the brig ahead of its index there; a press picks it.</summary>
    public const string CaptiveRowPrefix = "LW_CAPTIVE_";

    /// <summary>A recruit's name on the right page ahead of its place on offer; a press opens its file.</summary>
    public const string RecruitRowPrefix = "LW_RECRUIT_";

    /// <summary>The Articles' CHANGE plaque, which opens the choice.</summary>
    public const string ChangeKey = "LW_ARTICLES";

    /// <summary>The personnel file's paper, a row that is never live, so a click on it misses the page and keeps it open.</summary>
    public const string SheetKey = "LW_SHEET";

    /// <summary>The newspaper clipping in the file of a captain the player made; a press lays the article over the log.</summary>
    public const string ClippingKey = "LW_CLIPPING";

    /// <summary>The open article's CLOSE, the one live row of the spread while it lies there.</summary>
    public const string CloseKey = "LW_CLOSE";

    /// <summary>EDIT in the captain's file, which opens the captain page. A co-op guest's is dead.</summary>
    public const string EditKey = "LW_EDIT";

    /// <summary>A pilot's trait cell, which wears the trait's tag while focused and does nothing pressed. It is indexed
    /// by its owner times eight plus the trait's bit: a recruit's slot, or <see cref="FileOwner"/> for the open file.</summary>
    public const string TraitRowPrefix = "LW_TRAIT_";

    /// <summary>A pilot's skill cell, which wears the skill's tag while focused and does nothing pressed. It is indexed as
    /// the traits are: the open file has a cell a skill, a recruit one over the whole skill line.</summary>
    public const string SkillRowPrefix = "LW_SKILL_";

    /// <summary>The trait and skill cells' owner for the open file.</summary>
    internal const int FileOwner = ShownRecruits;

    /// <summary>The file's stat rows, one a pilot's skill.</summary>
    internal const int StatRows = 6;

    /// <summary>The lines of writing the biography holds, one on each rule but the heading's.</summary>
    internal const int BioLines = 5;

    /// <summary>The width a biography's notes wrap to.</summary>
    internal const float BioWidth = InX + InWidth - BioX;

    // A member's block: the name row with its morale at the right, then one line under it. The Articles stand above the
    // foot's plaque: the heading with the wage bill, then two lines.
    private const float MemberPitch = 40f;
    private const float LineDrop = 20f;
    private const float ArticlesPitch = 15f;
    private const float ArticlesTop = PageFoot - FootPlaqueHeight - 12f - (3f * ArticlesPitch);
    private const float ListFoot = ArticlesTop - BrigGap;

    // The brig between the list and the Articles while it holds captives: its heading, then a captive a row. The list's
    // foot rises over it, so a full brig leaves the list two members and its scroll.
    private const float BrigGap = 10f;
    private const float BrigHead = 20f;
    private const float BrigPitch = 20f;

    // A captive's ransom column at its row's end; its faction stands right-justified to its left.
    private const float RansomColumn = 64f;

    // The recruits under the right page's heading: the name with the fee and HIRE at its end, two lines under it. The
    // pool holds four.
    private const float RecruitPitch = 58f;
    private const float RecruitLinesDrop = 18f;
    private const float RecruitLinePitch = 14f;
    private const float HireWidth = 56f;
    private const float HireHeight = 20f;
    private const float RecruitNameWidth = TextWidth - HireWidth - 90f;
    private const int ShownRecruits = 4;
    private const float RefusalY = PageFoot - 15f;

    // The personnel file: a sheet over the right page, turned a little as a card thrown on it, its writing inset.
    private const float SheetX = RightPageX + 10f;
    private const float SheetY = PageY + 6f;
    private const float SheetWidth = PageWidth - 20f;
    private const float SheetHeight = PageHeight - 8f;
    private const float SheetTilt = -0.8f;
    private const float SheetPad = 16f;
    private const float InX = SheetX + SheetPad;
    private const float InWidth = SheetWidth - (2f * SheetPad);

    // Down the sheet: the title with FIRE, the name, the role with the morale, and the photo box beside the biography's
    // rules. Then the stat rows and the file lines.
    private const float FireWidth = 64f;
    private const float NameY = SheetY + 34f;
    private const float RoleY = SheetY + 62f;
    private const float PhotoY = SheetY + 86f;
    private const float PhotoWidth = 96f;
    private const float PhotoHeight = 116f;
    private const float BioX = InX + PhotoWidth + 12f;
    private const float BioRule = 18f;

    // A glyph's width over its size in the biography's fit. The least size is 8 points, below which the renderer shrinks
    // no block.
    private const float BioGlyph = 0.5f;
    private const float BioLeast = 32f / 3f;

    private const float StatsHead = PhotoY + PhotoHeight + 12f;
    private const float StatTop = StatsHead + 20f;
    private const float StatPitch = 22f;
    private const float Pip = 10f;
    private const float PipGap = 3f;
    private const float PipsX = InX + 64f;
    private const float RaiseWidth = 64f;
    private const float FileTop = StatTop + (StatRows * StatPitch) + 8f;
    private const float FilePitch = 15f;

    // A trait's cell at its line's right end, wide enough for the longest word at the caption size. The cells take no
    // more than this share of the line, which leaves the role and wage theirs; a third trait's word may scroll.
    private const float TraitCell = 84f;
    private const float TraitShare = 0.5f;

    // A captive file's three plaques at its title's end.
    private const float CaptiveWidth = 76f;
    private const float CaptiveGap = 6f;

    // The captain's clipping over the biography's place, and the article over the middle of the log.
    private const float ClipX = BioX + 6f, ClipWidth = BioWidth - 14f;
    private const float ClipTilt = 2.2f;
    private const float NewsX = LogX + LogHalf - (CareerNewspaper.Width / 2f), NewsY = LogY + 6f, NewsHeight = LogHeight - 12f;
    private const float NewsTilt = -0.8f, NewsDim = 0.4f;
    private const float CloseWidth = 84f;

    private static readonly BoardTint Paper = new(250, 246, 232);

    private readonly Scroll _members;
    private readonly CareerPortPage _port;
    private readonly CareerCrewPage _crew;

    // The picked member's id, whose file lies open; none shows the recruits. A member who leaves closes the file.
    private int? _pickId;

    // The picked captive, whose file lies open instead; one that leaves the brig closes it.
    private Captive? _captive;

    // The recruit whose file lies open instead; one hired or no longer on offer closes it.
    private CrewMember? _recruit;

    // Whether CHANGE has opened the Articles' three choices.
    private bool _choosing;

    // Whether the captain's article lies over the log.
    private bool _reading;

    /// <summary>The Crew spread of <paramref name="router"/>'s, pressing through to <paramref name="crew"/>, its brig to
    /// <paramref name="port"/>'s sale.</summary>
    public CareerCrewSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerCrewPage crew, CareerPortPage port)
        : base(router, career, chrome, OriginalScreen.CareerCrew)
    {
        _crew = crew ?? throw new ArgumentNullException(nameof(crew));
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _members = new(chrome, CareerLogbookChrome.ListKey, right: false, BodyTop, ListFoot);
    }

    private static string[] CaptiveControls => new[] { Utils.Lines.Text("career_crew.ransom"), Utils.Lines.Text("career_crew.recruit"), Utils.Lines.Text("career.release") };

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        int first = rows.Count;
        BuildLog(rows, state);
        if (Reading(state) == null)
        {
            return;
        }

        // The article lies over the whole log, so nothing under it takes a press but its CLOSE.
        for (int i = first; i < rows.Count; i++)
        {
            rows[i] = rows[i] with { Enabled = false };
        }

        rows.Add(OriginalRow.Cover("LW_ARTICLE", LogX, LogY, 2f * LogHalf, LogHeight));
        rows.Add(new OriginalRow(CloseKey, Utils.Lines.Text("career_crew.close_caps"), OriginalRowKind.TextButton,
            NewsX + CareerNewspaper.PhotoX + ((CareerNewspaper.PhotoWidth - CloseWidth) / 2f), NewsY + NewsHeight - 44f, CloseWidth, 26f, true, 0, null));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is { } state)
        {
            _ = BrigTop(state);
            lists.Add(_members.List(state.Hands.Crew.Count, MemberPitch));
        }
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OnlyTags(row))
        {
            return;
        }

        if (row.Key is ClippingKey or CloseKey)
        {
            Read(row.Key == ClippingKey);
            return;
        }

        if (row.Key == EditKey)
        {
            Router.EditCaptain();
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, MemberRowPrefix) is { } member && Career.Current is { } picking)
        {
            (_pickId, _captive, _recruit) = (picking.Hands.Crew.ElementAtOrDefault(member)?.Id, null, null);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, CaptiveRowPrefix) is { } captive && Career.Current is { } holding)
        {
            (_captive, _pickId, _recruit) = (holding.Spoils.Captives.ElementAtOrDefault(captive), null, null);
            return;
        }

        // The file covers the name, so the cursor goes on to its HIRE.
        if (OriginalWidgets.Indexed(row.Key, RecruitRowPrefix) is { } recruit && Career.Current is { } hiring)
        {
            _recruit = hiring.Voyage.Recruits.Candidates.ElementAtOrDefault(recruit);
            Chrome.Host.FocusKey(CareerCrewPage.HireRowPrefix + recruit.ToString(CultureInfo.InvariantCulture));
            return;
        }

        if (row.Key == ChangeKey && Career.Current is { } state)
        {
            _choosing = true;
            Chrome.Host.FocusKey(CareerCrewPage.ArticlesRowPrefix + ((int)(state.Hands.ArticlesSigned ?? state.Hands.ArticlesMode)).ToString(CultureInfo.InvariantCulture));
            return;
        }

        // A captive's control is the sale's row, so the port turns to its sale for the press.
        if (OriginalWidgets.Indexed(row.Key, CareerPortPage.TradeRowPrefix) is not null)
        {
            _port.TurnTo(CareerPortPage.SellPage);
            _port.Activate(row);
            return;
        }

        _crew.Activate(row);
        if (OriginalWidgets.Indexed(row.Key, CareerCrewPage.ArticlesRowPrefix) is not null)
        {
            Close();
        }
    }

    /// <summary>The row of the member or captive whose file lies open; none while the recruits show.</summary>
    public override string? PickKey()
    {
        if (Career.Current is not { } state)
        {
            return null;
        }

        if (CaptivePick(state) is { } held)
        {
            return CaptiveRowPrefix + held.ToString(CultureInfo.InvariantCulture);
        }

        if (Pick(state) is not { } at)
        {
            return null;
        }

        _members.Reveal(at, state.Hands.Crew.Count, MemberPitch);
        return MemberRowPrefix + at.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A pilot's RAISEs, then FIRE, which asks first; the captain's clipping and EDIT; a captive's RANSOM, RECRUIT and RELEASE.</summary>
    public override IEnumerable<string> PickActions()
    {
        if (Career.Current is not { } state)
        {
            return Array.Empty<string>();
        }

        if (CaptivePick(state) is { } held)
        {
            int top = CaptiveTop(state) + (3 * held);
            return Enumerable.Range(top, CaptiveControls.Length).Select(k => CareerPortPage.TradeRowPrefix + k.ToString(CultureInfo.InvariantCulture));
        }

        int at = Pick(state) ?? 0;
        return Enumerable.Range(at * Skills.Length, Skills.Length).Select(s => CareerCrewPage.RaiseRowPrefix + s.ToString(CultureInfo.InvariantCulture))
            .Append(CareerCrewPage.FireRowPrefix + at.ToString(CultureInfo.InvariantCulture)).Append(ClippingKey).Append(EditKey);
    }

    /// <summary>Back closes the open choice, signing nothing, then the open article, then the open file; otherwise it is the router's.</summary>
    public override bool Back()
    {
        if (_choosing)
        {
            Close();
            return true;
        }

        return ClickOff();
    }

    /// <summary>A click off every row, on the bare paper or the table, puts the open file away, bringing the recruits back.
    /// The cursor returns to the name of a recruit whose file it was.</summary>
    public override bool ClickOff()
    {
        if (Career.Current is { } open && Reading(open) != null)
        {
            Read(false);
            return true;
        }

        if (_pickId == null && _captive == null && _recruit == null)
        {
            return false;
        }

        int? offered = Career.Current is { } state ? RecruitPick(state) : null;
        (_pickId, _captive, _recruit) = (null, null, null);
        if (offered is { } at)
        {
            Chrome.Host.FocusKey(RecruitRowPrefix + at.ToString(CultureInfo.InvariantCulture));
        }

        return true;
    }

    /// <summary>The crew with each member's morale and line, and the Articles. The right page holds the recruits, or the
    /// pick's file laid over it. A focused choice wears its tag.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var crew = state.Hands.Crew;
        float left = TextX(right: false), right = TextX(right: true), brig = BrigTop(state);
        ComposeHeading(layers, CrewHeading(state), right: false);
        _members.ComposeCount(layers, crew.Count, MemberPitch);
        _members.ComposeBar(layers, crew.Count, MemberPitch);
        foreach (int i in _members.Shown(crew.Count, MemberPitch))
        {
            float y = _members.Y(i, MemberPitch);
            if (MoraleCell(state, crew[i]) is { } morale)
            {
                layers.Lines.Add(new BoardLine(morale.Text, left, y + 2f, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right,
                    Colour: morale.Marked ? Alarm : Faded));
                if (MoraleCauseWords(crew[i]) is { } cause)
                {
                    layers.Lines.Add(new BoardLine(cause, left, y + LineDrop, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
                }
            }

            Write(layers, ListLine(state, crew[i]), left, y + LineDrop, TextWidth, DetailSize, bold: false, crew[i].IsFit ? Faded : Alarm);
        }

        // The brig against its cells, each captive's faction and ransom at its row's end under the ransom's column head; an
        // empty brig is left off.
        var captives = state.Spoils.Captives;
        if (captives.Count > 0)
        {
            Write(layers, Utils.Lines.Format("career_crew.the_brig_of", captives.Count, state.Zeppelin.BrigCap), left, brig, TextWidth, DetailSize, bold: true);
            layers.Lines.Add(new BoardLine(Utils.Lines.Text("career_crew.ransom_column"), left, brig, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
        }

        for (int i = 0; i < captives.Count; i++)
        {
            float y = brig + BrigHead + (i * BrigPitch) + 2f;
            layers.Lines.Add(new BoardLine(CareerWords.Money(captives[i].Ransom), left, y, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
            if ((Factions.Shipped.Of(captives[i].Faction)?.Name ?? captives[i].Faction) is { } faction)
            {
                layers.Lines.Add(new BoardLine(faction, left, y, TextWidth - RansomColumn, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
            }
        }

        Write(layers, Utils.Lines.Text("career_crew.the_articles"), left, ArticlesTop, TextWidth, DetailSize, bold: true);
        layers.Lines.Add(new BoardLine(WageBillLine(state), left, ArticlesTop, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
        Write(layers, ArticlesLine(state, hint: false), left, ArticlesTop + ArticlesPitch + 3f, TextWidth, DetailSize, bold: false);
        Write(layers, ArticlesPay(state.Tunes, state.Hands.ArticlesMode), left, ArticlesTop + (2f * ArticlesPitch) + 3f, TextWidth, DetailSize, bold: false, Faded);

        if (Pick(state) is { } pick)
        {
            var member = crew[pick];
            var lines = CrewLines(state, member);
            ComposeSheet(rows, focus, layers, (Utils.Lines.Text("career_crew.personnel_file"), InWidth - FireWidth - 8f), member.Name, (CareerWords.Words(member.Role), MoraleCell(state, member)), member,
                lines.Select((l, k) => (l, !member.IsFit && k == lines.Count - 1)).ToList());
        }
        else if (CaptivePick(state) is { } held)
        {
            ComposeCaptive(rows, focus, layers, state, held);
        }
        else if (RecruitPick(state) is { } offered)
        {
            var recruit = state.Voyage.Recruits.Candidates[offered];
            var lines = RecruitLines(recruit).Take(1).Select(l => (l, false));
            ComposeSheet(rows, focus, layers, (Utils.Lines.Text("career_crew.personnel_file"), InWidth - FireWidth - 8f), recruit.Name,
                (CareerWords.Words(recruit.Role), (Utils.Lines.Format("career_crew.fee_of", CareerWords.Money(state.Hands.HireFee(recruit))), false)), recruit,
                (HireRefusal(state, recruit) is { } why ? lines.Append((why + ".", true)) : lines).ToList());
        }
        else
        {
            ComposeRecruits(layers, state, right);
            WriteTraits(rows, layers);
        }

        if (Reading(state) is { } captain)
        {
            var article = CaptainStory.Shipped.Print(captain, state.Name, state.Options);
            var news = CareerNewspaper.Print(NewsX, NewsY, NewsHeight, NewsTilt, article with { Sentences = article.Sentences.Where(s => s.Length > 0).ToList() },
                captain.Name, PersonPhotos.ArtOf(captain));
            foreach (var row in rows.Where(r => r.Key == CloseKey))
            {
                Chrome.ComposePlaque(row, focus >= 0 && focus < rows.Count && rows[focus].Key == CloseKey && !Chrome.Host.DialogOpen, news);
            }

            layers.AddPage(news, NewsDim);
        }

        // The tag says what a choice pays and the bill it makes. It hangs over the crew above the Articles, which stay readable.
        if (focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, CareerCrewPage.ArticlesRowPrefix) is { } at
            && at < ArticlesModes.Length)
        {
            var row = rows[focus];
            var lines = ArticlesTip(state, ArticlesModes[at]);
            float height = TagHeightFor(lines), top = ArticlesTop - TagPinInset - height;
            float x = Math.Clamp(row.X + ((row.Width - TagWidth) / 2f), left, left + TextWidth - TagWidth);
            var tag = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            ComposeTag(tag, x, top, lines, (row.X + row.Width - TagPinInset, row.Y), height);
            layers.AddPage(tag, 0f);
        }

        // A focused trait's or skill's tag says what it does. Every one stands on the right page, so it hangs on the left beside it.
        if (focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen && (TraitTipOf(state, rows[focus]) ?? SkillTipOf(state, rows[focus])) is { } tip)
        {
            var row = rows[focus];
            float height = TagHeightFor(tip), y = Math.Clamp(row.Y + (row.Height / 2f) - (height / 2f), BodyTop, PageFoot - height);
            var tag = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            ComposeTag(tag, left + TextWidth - TagWidth, y, tip, (row.X, row.Y + (row.Height / 2f)), height);
            layers.AddPage(tag, 0f);
        }
    }

    /// <summary>A member draws as a page's list row, washed while picked. The sheet's own rows draw on its card, and its
    /// paper draws nothing; every other row is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);

        // The page keeps its ink under the article.
        row = _reading ? row with { Enabled = true } : row;
        if (OriginalWidgets.Indexed(row.Key, MemberRowPrefix) is { } member && Career.Current is { } state)
        {
            Chrome.ComposeListRow(row, focused, member == Pick(state), layers);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, CaptiveRowPrefix) is { } captive && Career.Current is { } holding)
        {
            Chrome.ComposeListRow(row, focused, captive == CaptivePick(holding), layers);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, RecruitRowPrefix) is not null)
        {
            Chrome.ComposeListRow(row, focused, picked: false, layers);
            return;
        }

        // A trait's or skill's word is the page's or the card's writing; its focus shows as its tag.
        if (!OnSheet(row) && row.Key is not (SheetKey or ClippingKey or CloseKey) && !OnlyTags(row))
        {
            Chrome.ComposePlaque(row, focused, layers);
        }
    }

    /// <summary>A hand's biography in type that fits it on its rules (<see cref="BioRows"/>). A player's own person's stands
    /// in place of the drawn notes. One too long for the smallest type is cut at a word, with three dots.</summary>
    internal static (string Text, float Size) Biography(CrewMember hand)
    {
        string text = hand.Bio ?? (hand.File is { } file ? string.Join(" ", CrewFiles.Shipped.Notes(file, hand.Role)) : string.Empty);

        // The renderer breaks no word, so one longer than the line fits in no size.
        bool Fits(string words, float size) => WordRows(words, BioWidth, size, BioGlyph) <= BioRows(size)
            && Utils.LineBreaks.Pieces(words).All(p => p.Text.Length * BioGlyph * size <= BioWidth);
        foreach (float size in new[] { DetailSize, 12f, BioLeast })
        {
            if (Fits(text, size))
            {
                return (text, size);
            }
        }

        int end = Math.Min(text.Length, (int)(BioRows(BioLeast) * BioWidth / (BioGlyph * BioLeast)));
        string cut;
        do
        {
            // At the last word's start, or a letter back in a text without spaces.
            end = text.LastIndexOf(' ', end - 1) is > 0 and var space ? space : end - 1;
            cut = text[..end].TrimEnd(' ', '.', ',', ';', ':') + "...";
        }
        while (end > 1 && !Fits(cut, BioLeast));

        return (cut, BioLeast);
    }

    /// <summary>The lines of writing in type of <paramref name="size"/> that the biography's box holds, their rules drawn closer
    /// for smaller type.</summary>
    internal static int BioRows(float size) => (int)((BioLines * DetailSize / size) + 0.001f);

    /// <summary>The row of the open file's cell for <paramref name="skill"/>, for a posed capture.</summary>
    internal static string FileSkillKey(PilotSkill skill) => SkillRowPrefix + ((FileOwner * 8) + (int)skill).ToString(CultureInfo.InvariantCulture);

    /// <summary>A rating's pips at (x, y), filled to it out of the top rating, and its figure after them. The last
    /// <paramref name="own"/> of the filled stand in <paramref name="pen"/>.</summary>
    internal static void Pips(BoardLayers layers, int rating, float x, float y, int own = 0, BoardTint pen = default)
    {
        for (int p = 0; p < CrewMember.MaxSkill; p++)
        {
            // A thick stroke, which a turned card draws smooth where a fill would step.
            var tint = p >= rating ? Faded : p < rating - own ? Ink : pen;
            float left = x + (p * (Pip + PipGap));
            layers.Strokes.Add(new BoardStroke(left, y + 3f + (Pip / 2f), left + Pip, y + 3f + (Pip / 2f), tint.R, tint.G, tint.B, p < rating ? 1f : 0.25f) { Width = Pip });
        }

        Write(layers, rating.ToString(CultureInfo.InvariantCulture), x + (CrewMember.MaxSkill * (Pip + PipGap)) + 4f, y, 24f, DetailSize, bold: true);
    }

    // The recruits under the right page's heading, a block each: the fee before HIRE, then the role, wage and skills. The
    // name is a row of its own. HIRE's refusals foot the page.
    private static void ComposeRecruits(BoardLayers layers, CareerState state, float x)
    {
        ComposeHeading(layers, Utils.Lines.Text("career_crew.recruits"), right: true);
        var recruits = state.Voyage.Recruits.Candidates.Take(ShownRecruits).ToList();
        for (int i = 0; i < recruits.Count; i++)
        {
            float y = BodyTop + (i * RecruitPitch);
            layers.Lines.Add(new BoardLine(Utils.Lines.Format("career_crew.fee_of", CareerWords.Money(state.Hands.HireFee(recruits[i]))), x, y + 2f, TextWidth - HireWidth - 8f, DetailSize, BoardInk.Row,
                Justify: BoardJustify.Right, Colour: Faded));
            var lines = RecruitLines(recruits[i]);
            for (int k = 0; k < lines.Count; k++)
            {
                Write(layers, lines[k], x, y + RecruitLinesDrop + (k * RecruitLinePitch), TextWidth, DetailSize, bold: false, Faded);
            }
        }

        var refused = recruits.Select(r => HireRefusal(state, r)).OfType<string>().Distinct().ToList();
        if (refused.Count > 0)
        {
            Write(layers, string.Join(". ", refused) + ".", x, RefusalY, TextWidth, DetailSize, bold: false, Alarm);
        }
    }

    private static OriginalRow SheetRow() =>
        new(SheetKey, string.Empty, OriginalRowKind.Button, SheetX, SheetY, SheetWidth, SheetHeight, false, 0, null);

    // Recruit i's HIRE, beside its name in the list or on its file.
    private static OriginalRow HireRow(CareerState state, int i, float x, float y, float width, float height) =>
        new(CareerCrewPage.HireRowPrefix + i.ToString(CultureInfo.InvariantCulture), Utils.Lines.Text("career_crew.hire"), OriginalRowKind.TextButton, x, y, width, height,
            HireRefusal(state, state.Voyage.Recruits.Candidates[i]) == null, 0, null);

    // A pilot's trait cells at the right end of the line whose top is y, each the row its tag hangs from.
    private static IEnumerable<OriginalRow> TraitRows(PilotTraits traits, int owner, float x, float y, float width)
    {
        var held = TraitsOf(traits);
        // Whole pixels, so one cell's end is exactly the next one's start.
        float cell = held.Length == 0 ? 0f : MathF.Floor(Math.Min(TraitCell, width * TraitShare / held.Length));
        return held.Select((t, k) => new OriginalRow(TraitRowPrefix + ((owner * 8) + BitOperations.Log2((uint)t)).ToString(CultureInfo.InvariantCulture),
            CareerWords.Words(t), OriginalRowKind.ListRow, x + width - ((held.Length - k) * cell), y + 1f, cell, FilePitch - 2f, true, 0, null));
    }

    private static OriginalRow SkillRow(int owner, int skill, string label, float x, float y, float width, float height) =>
        new(SkillRowPrefix + ((owner * 8) + skill).ToString(CultureInfo.InvariantCulture), label, OriginalRowKind.ListRow, x, y, width, height, true, 0, null);

    // The open file's skill cells, each over its word and pips and clear of its RAISE; none for the ground crew.
    private static IEnumerable<OriginalRow> FileSkillRows(CrewMember member) => !member.IsGroundCrew
        ? Skills.Select((_, s) => SkillRow(FileOwner, s, SkillWord(s), InX, StatTop + (s * StatPitch), InWidth - RaiseWidth - 4f, StatPitch - 4f))
        : Enumerable.Empty<OriginalRow>();


    // Whether a row is a trait or skill cell, which only wears a tag.
    private static bool OnlyTags(OriginalRow row) =>
        OriginalWidgets.Indexed(row.Key, TraitRowPrefix) is not null || OriginalWidgets.Indexed(row.Key, SkillRowPrefix) is not null;

    // Each trait cell's word on its line, in the ink: the cells are live where the line's other words are not.
    private static void WriteTraits(IReadOnlyList<OriginalRow> rows, BoardLayers layers)
    {
        foreach (var row in rows.Where(r => OriginalWidgets.Indexed(r.Key, TraitRowPrefix) is not null))
        {
            Write(layers, row.Label, row.X, row.Y - 1f, row.Width, DetailSize, bold: false);
        }
    }

    // What recruiting captive held would enlist, pure in its seed.
    private static CrewMember CaptiveRecruit(CareerState state, int held)
    {
        var captive = state.Spoils.Captives[held];
        return captive.Recruit(state.Spoils.CapturedAce(captive), AceNames.Shipped, state.Tunes);
    }

    // A faint ruled line across the sheet, as a form's.
    private static void Rule(BoardLayers layers, float x, float y, float width) =>
        layers.Strokes.Add(new BoardStroke(x, y, x + width, y, Faded.R, Faded.G, Faded.B, 0.5f) { Width = 1f });

    // The biography on its rules and the photo over its box, which says PHOTO without one, as a rolled captain's does. The
    // clipping takes the biography's place for a captain the player made.
    private static void ComposeFile(BoardLayers card, CrewMember hand, OwnCaptain? captain)
    {
        var art = captain != null ? PersonPhotos.ArtOf(captain)
            : PersonPhotos.Of(hand.Person) is { } own ? new BoardArt(BoardArtLibrary.Held, hand.Person!, Pixels: own)
            : hand.File is { } file && CrewFiles.Shipped.PhotoPath(file) is { } photo ? new BoardArt(BoardArtLibrary.Loose, photo) : null;
        if (art == null)
        {
            card.Lines.Add(new BoardLine(Utils.Lines.Text("career_crew.photo"), InX, BoardLine.InkCentredTop(PhotoY, PhotoHeight, DetailSize), PhotoWidth, DetailSize,
                BoardInk.Row, Justify: BoardJustify.Center, Colour: Faded));
        }
        else
        {
            card.Pictures.Add(new BoardPicture(art, InX + 1f, PhotoY + 1f, Width: PhotoWidth - 2f, Height: PhotoHeight - 2f));
        }

        if (captain != null)
        {
            return;
        }

        Write(card, Utils.Lines.Text("career_crew.biography"), BioX, PhotoY, BioWidth, DetailSize, bold: true, Faded);
        var (bio, size) = Biography(hand);
        float pitch = BioRule * size / DetailSize, top = PhotoY + 4f + BioRule;
        for (int k = 0; k <= BioRows(size); k++)
        {
            Rule(card, BioX, top + (k * pitch), BioWidth);
        }

        if (bio.Length > 0)
        {
            card.Lines.Add(new BoardLine(bio, BioX, top + pitch - size - 3f, BioWidth, size, BoardInk.Row, Leading: pitch, Colour: Ink) { Height = BioRows(size) * pitch });
        }
    }

    // A captive's file: its name, what it was and the ransom. The skills and terms are those RECRUIT would enlist, pure in
    // the captive's seed; the tag's recruit and release lines follow. A refused control's words stand in red under them.
    private void ComposeCaptive(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers, CareerState state, int held)
    {
        var captive = state.Spoils.Captives[held];
        var recruit = CaptiveRecruit(state, held);
        var controls = CaptiveLines(Career, state).Skip(3 * held).Take(CaptiveControls.Length).ToList();
        var tag = controls[0].Tag;
        var lines = RecruitLines(recruit).Take(1).Concat(tag.Skip(2)).Select(l => (l, false))
            .Concat(controls.Select((c, k) => c.Why == null ? null : CaptiveControls[k] + ": " + c.Why).OfType<string>().Select(l => (l, true)));
        float title = InWidth - (CaptiveControls.Length * (CaptiveWidth + CaptiveGap)) - 8f;
        ComposeSheet(rows, focus, layers, (Utils.Lines.Text("career_crew.captive"), title), tag[0], (tag[1], (Utils.Lines.Format("career_crew.ransom_of", CareerWords.Money(captive.Ransom)), false)), recruit, lines.ToList());
    }

    // A file as a card over the right page: a member's personnel file, a captive's or a recruit's. The file's rows turn
    // with the card.
    private void ComposeSheet(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers, (string Text, float Width) title, string name,
        (string Text, (string Text, bool Marked)? Cell) role, CrewMember member, List<(string Text, bool Alarm)> lines)
    {
        var card = Card(SheetTilt, SheetX + (SheetWidth / 2f), SheetY + (SheetHeight / 2f));
        card.Fills.Add(new BoardFill(SheetX + 3f, SheetY + 4f, SheetWidth, SheetHeight, 0, 0, 0, 0.3f));
        card.Fills.Add(new BoardFill(SheetX, SheetY, SheetWidth, SheetHeight, Paper.R, Paper.G, Paper.B));
        card.Fills.Add(new BoardFill(SheetX, SheetY, SheetWidth, SheetHeight, 58, 47, 31, Border: true));
        Write(card, title.Text, InX, SheetY + 14f, title.Width, DetailSize, bold: true, Faded);
        Write(card, name, InX, NameY, InWidth, HeadingSize, bold: true);
        Write(card, role.Text, InX, RoleY, InWidth, DetailSize, bold: false, Faded);
        if (role.Cell is { } cell)
        {
            card.Lines.Add(new BoardLine(cell.Text, InX, RoleY, InWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: cell.Marked ? Alarm : Faded));
        }

        card.Fills.Add(new BoardFill(InX, PhotoY, PhotoWidth, PhotoHeight, Faded.R, Faded.G, Faded.B, 0.12f));
        card.Fills.Add(new BoardFill(InX, PhotoY, PhotoWidth, PhotoHeight, Faded.R, Faded.G, Faded.B, Border: true));
        var captain = member.Role == CrewRole.Captain && Career.Current is { } state ? Filed(state) : null;
        ComposeFile(card, member, captain);

        Write(card, Utils.Lines.Text("career_crew.skills"), InX, StatsHead, InWidth, DetailSize, bold: true, Faded);
        for (int s = 0; s < StatRows; s++)
        {
            float y = StatTop + (s * StatPitch);
            Rule(card, InX, y + StatPitch - 3f, InWidth);
            (string Word, int Rating)? stat = !member.IsGroundCrew && s < Skills.Length ? (SkillWord(s), member[Skills[s]])
                : member.IsGroundCrew && s == 0 ? (Utils.Lines.Text("career_crew.skill"), member.Skill) : null;
            if (stat is { } shown)
            {
                Write(card, shown.Word, InX, y + 1f, PipsX - InX - 4f, DetailSize, bold: true);
                Pips(card, shown.Rating, PipsX, y);
            }
        }

        for (int k = 0; k < lines.Count; k++)
        {
            Write(card, lines[k].Text, InX, FileTop + (k * FilePitch), InWidth, DetailSize, bold: false, lines[k].Alarm ? Alarm : null);
        }

        WriteTraits(rows, card);

        for (int i = 0; i < rows.Count; i++)
        {
            if (OnSheet(rows[i]))
            {
                Chrome.ComposePlaque(rows[i], i == focus && !Chrome.Host.DialogOpen, card);
            }
        }

        layers.AddPage(card, 0f);
        if (captain != null)
        {
            var clip = CareerNewspaper.Clipping(ClipX, PhotoY, ClipWidth, PhotoHeight, ClipTilt, CaptainStory.Shipped.Print(captain, Career.Current!.Name, Career.Current.Options));
            if (focus >= 0 && focus < rows.Count && rows[focus].Key == ClippingKey && !Chrome.Host.DialogOpen)
            {
                Chrome.ComposeFocus(rows[focus], clip);
            }

            layers.AddPage(clip, 0f);
        }
    }

    // Whether a row stands on the open file: FIRE and the raises, the captain's EDIT, a captive's three controls, or an open recruit's HIRE.
    private bool OnSheet(OriginalRow row) =>
        row.Key == EditKey || OriginalWidgets.Indexed(row.Key, CareerCrewPage.FireRowPrefix) is not null || OriginalWidgets.Indexed(row.Key, CareerCrewPage.RaiseRowPrefix) is not null
        || OriginalWidgets.Indexed(row.Key, CareerPortPage.TradeRowPrefix) is not null
        || (OriginalWidgets.Indexed(row.Key, CareerCrewPage.HireRowPrefix) is not null && Career.Current is { } state && RecruitPick(state) != null);

    // The tag of the skill cell a row is, or null for any other row.
    private string[]? SkillTipOf(CareerState state, OriginalRow row) => OriginalWidgets.Indexed(row.Key, SkillRowPrefix) is not { } at ? null
        : at / 8 != FileOwner ? SkillsTip() : Pick(state) is { } open && state.Hands.Crew[open].Role == CrewRole.Captain ? CaptainTip(at % 8) : SkillTip(at % 8);

    // The tag of the trait a row stands for, or null for any other row. Its owner is the open file's hand or a shown
    // recruit.
    private string[]? TraitTipOf(CareerState state, OriginalRow row)
    {
        if (OriginalWidgets.Indexed(row.Key, TraitRowPrefix) is not { } at)
        {
            return null;
        }

        int owner = at / 8;
        var pilot = owner != FileOwner ? state.Voyage.Recruits.Candidates.ElementAtOrDefault(owner)
            : Pick(state) is { } pick ? state.Hands.Crew[pick]
            : CaptivePick(state) is { } held ? CaptiveRecruit(state, held)
            : RecruitPick(state) is { } offered ? state.Voyage.Recruits.Candidates[offered] : null;
        return pilot == null ? null : TraitTip(state, pilot, (PilotTraits)(1 << (at % 8)));
    }

    // The picked member's index on the crew, or none while no file is open or its member has left.
    private int? Pick(CareerState state)
    {
        int at = state.Hands.Crew.ToList().FindIndex(c => c.Id == _pickId);
        return _pickId != null && at >= 0 ? at : null;
    }

    // The spread's own rows.
    private void BuildLog(List<OriginalRow> rows, CareerState state)
    {
        var crew = state.Hands.Crew;
        float brig = BrigTop(state);
        int? pick = Pick(state);
        _members.Follow(pick, pick ?? -1, crew.Count, MemberPitch);
        float left = TextX(right: false), right = TextX(right: true);
        foreach (int i in _members.Shown(crew.Count, MemberPitch))
        {
            rows.Add(CareerLogbookChrome.ListRow(MemberRowPrefix, i, crew[i].Name, left - 4f, _members.Y(i, MemberPitch) - 2f) with
            { Width = TextWidth + 8f, Height = MemberPitch - 3f });
        }

        var captives = state.Spoils.Captives;
        for (int i = 0; i < captives.Count; i++)
        {
            rows.Add(CareerLogbookChrome.ListRow(CaptiveRowPrefix, i, captives[i].Name(Career.Names), left - 4f, brig + BrigHead + (i * BrigPitch) - 2f) with
            { Width = TextWidth + 8f, Height = BrigPitch - 2f });
        }

        if (_choosing)
        {
            foreach (var mode in ArticlesModes)
            {
                rows.Add(FootPlaque(CareerCrewPage.ArticlesRowPrefix + ((int)mode).ToString(CultureInfo.InvariantCulture), mode.ToString().ToUpperInvariant(),
                    (int)mode, ArticlesModes.Length, true, right: false));
            }
        }
        else
        {
            rows.Add(FootPlaque(ChangeKey, Utils.Lines.Text("career_crew.change"), 2, 3, true, right: false));
        }

        // A captive's file: its paper, then RANSOM, RECRUIT and RELEASE at the title's end, keyed as the sale page's rows.
        if (CaptivePick(state) is { } held)
        {
            rows.Add(SheetRow());
            var controls = CaptiveLines(Career, state);
            int top = CaptiveTop(state) + (3 * held);
            for (int k = 0; k < CaptiveControls.Length; k++)
            {
                rows.Add(new OriginalRow(CareerPortPage.TradeRowPrefix + (top + k).ToString(CultureInfo.InvariantCulture), CaptiveControls[k], OriginalRowKind.TextButton,
                    InX + InWidth - ((CaptiveControls.Length - k) * (CaptiveWidth + CaptiveGap)) + CaptiveGap, SheetY + 10f, CaptiveWidth, 22f,
                    controls[(3 * held) + k].Why == null, 0, null));
            }

            var recruit = CaptiveRecruit(state, held);
            rows.AddRange(FileSkillRows(recruit));
            rows.AddRange(TraitRows(recruit.Traits, FileOwner, InX, FileTop, InWidth));
            return;
        }

        // A recruit's file: its paper, then HIRE at the title's end under the list's own key.
        if (RecruitPick(state) is { } offered)
        {
            var recruit = state.Voyage.Recruits.Candidates[offered];
            rows.Add(SheetRow());
            rows.Add(HireRow(state, offered, InX + InWidth - FireWidth, SheetY + 10f, FireWidth, 22f));
            rows.AddRange(FileSkillRows(recruit));
            rows.AddRange(TraitRows(recruit.Traits, FileOwner, InX, FileTop, InWidth));
            return;
        }

        if (pick is not { } at)
        {
            var recruits = state.Voyage.Recruits.Candidates;
            for (int i = 0; i < Math.Min(recruits.Count, ShownRecruits); i++)
            {
                rows.Add(CareerLogbookChrome.ListRow(RecruitRowPrefix, i, recruits[i].Name, right - 4f, BodyTop + (i * RecruitPitch) - 2f) with
                { Width = RecruitNameWidth + 8f, Height = HireHeight });
                rows.Add(HireRow(state, i, right + TextWidth - HireWidth, BodyTop + (i * RecruitPitch) - 1f, HireWidth, HireHeight));
                rows.AddRange(TraitRows(recruits[i].Traits, i, right, BodyTop + (i * RecruitPitch) + RecruitLinesDrop, TextWidth));
                if (recruits[i].IsPilot)
                {
                    rows.Add(SkillRow(i, 0, Utils.Lines.Text("career_crew.skills_line"), right, BodyTop + (i * RecruitPitch) + RecruitLinesDrop + RecruitLinePitch, TextWidth, RecruitLinePitch));
                }
            }

            return;
        }

        // The sheet's paper, then FIRE at its title's end but for the captain. A raise stands at each skill's row
        // end, live while there is a point to spend. A guest never raises the host's captain.
        rows.Add(SheetRow());
        var member = crew[at];
        string of = at.ToString(CultureInfo.InvariantCulture);
        if (member.Role != CrewRole.Captain)
        {
            rows.Add(new OriginalRow(CareerCrewPage.FireRowPrefix + of, Utils.Lines.Text("career_crew.fire_caps"), OriginalRowKind.TextButton, InX + InWidth - FireWidth, SheetY + 10f,
                FireWidth, 22f, true, 0, null));
        }
        else
        {
            if (state.OwnCaptain != null)
            {
                rows.Add(new OriginalRow(ClippingKey, string.Empty, OriginalRowKind.TextButton, ClipX, PhotoY, ClipWidth, PhotoHeight, true, 0, null));
            }

            rows.Add(new OriginalRow(EditKey, Utils.Lines.Text("career_crew.edit_caps"), OriginalRowKind.TextButton, InX + InWidth - FireWidth, SheetY + 10f, FireWidth, 22f,
                !Career.Following && !state.Finished, 0, null));
        }

        for (int s = 0; !member.IsGroundCrew && s < Skills.Length; s++)
        {
            rows.Add(new OriginalRow(CareerCrewPage.RaiseRowPrefix + ((at * Skills.Length) + s).ToString(CultureInfo.InvariantCulture), Utils.Lines.Text("career_crew.raise"),
                OriginalRowKind.TextButton, InX + InWidth - RaiseWidth, StatTop + (s * StatPitch), RaiseWidth, StatPitch - 4f, CanRaise(state, member, Skills[s]) && (member.IsPilot || !Career.Following), 0, null));
        }

        rows.AddRange(FileSkillRows(member));
        rows.AddRange(TraitRows(member.Traits, FileOwner, InX, FileTop, InWidth));
    }

    // The captain the player made while their file lies open, or null.
    private OwnCaptain? Filed(CareerState state) => Pick(state) is { } at && state.Hands.Crew[at].Role == CrewRole.Captain ? state.OwnCaptain : null;

    // The captain whose article lies over the log, or null.
    private OwnCaptain? Reading(CareerState state) => _reading ? Filed(state) : null;

    // Lays the article over the log, or puts it back into the file.
    private void Read(bool open)
    {
        _reading = open;
        Chrome.Host.FocusKey(open ? CloseKey : ClippingKey);
    }

    // The picked captive's index in the brig, or none while no captive's file is open or it has left. A co-op host's next
    // snapshot reads the hand anew, so it is no part of the match.
    private int? CaptivePick(CareerState state)
    {
        int at = _captive == null ? -1 : state.Spoils.Captives.ToList().FindIndex(c => c with { Hand = _captive.Hand } == _captive);
        return at >= 0 ? at : null;
    }

    // The place on offer of the recruit whose file lies open, or none.
    private int? RecruitPick(CareerState state)
    {
        int at = _recruit == null ? -1 : state.Voyage.Recruits.Candidates.ToList().IndexOf(_recruit);
        return at >= 0 ? at : null;
    }

    // The brig's top over the Articles, the list's foot cut above it; the Articles' own top while the brig is empty.
    private float BrigTop(CareerState state)
    {
        int held = state.Spoils.Captives.Count;
        float top = held == 0 ? ArticlesTop : ArticlesTop - BrigGap - BrigHead - (held * BrigPitch);
        _members.Cut(top - BrigGap);
        return top;
    }

    // Shuts the choice and puts the cursor back on CHANGE.
    private void Close()
    {
        _choosing = false;
        Chrome.Host.FocusKey(ChangeKey);
    }
}
