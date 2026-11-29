using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerCrewContent;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Crew tab, the crew page as a spread. The crew stands down the left page, scrolled, the picked member
/// washed. Under it stand the Articles in force with CHANGE, which opens the three choices in its place. The right page shows the
/// pick's file with FIRE and a pilot's raise rows, then the port's recruits with HIRE. Those rows keep
/// <see cref="CareerCrewPage"/>'s keys, and a press goes to that page.
/// </summary>
internal sealed class CareerCrewSpread : CareerLogbookPage
{
    /// <summary>A member's row on the left page ahead of its crew index; a press picks it.</summary>
    public const string MemberRowPrefix = "LW_MEMBER_";

    /// <summary>The Articles' CHANGE plaque, which opens the choice.</summary>
    public const string ChangeKey = "LW_ARTICLES";

    // A member's block: the name row with its morale at the right, then one line under it. The Articles stand above the
    // foot's plaque: the heading with the wage bill, then two lines.
    private const float MemberPitch = 40f;
    private const float LineDrop = 20f;
    private const float ArticlesPitch = 15f;
    private const float ArticlesTop = PageFoot - FootPlaqueHeight - 12f - (3f * ArticlesPitch);
    private const float ListFoot = ArticlesTop - 10f;

    // The pick's file under its name, FIRE at the name's end, four lines' room, then the raises across the writing.
    private const float FirePlaqueWidth = 64f;
    private const float FilePitch = 15f;
    private const float RaiseTop = BodyTop + (4f * FilePitch) + 6f;
    private const float RaiseHeight = 22f;

    // The recruits under their heading: the name with the fee and HIRE at its end, two lines under it. The pool holds four.
    private const float RecruitsHead = RaiseTop + RaiseHeight + 17f;
    private const float RecruitTop = RecruitsHead + 20f;
    private const float RecruitPitch = 54f;
    private const float RecruitLinesDrop = 18f;
    private const float RecruitLinePitch = 14f;
    private const float HireWidth = 56f;
    private const float HireHeight = 20f;
    private const int ShownRecruits = 4;
    private const float RefusalY = PageFoot - 15f;

    private readonly Scroll _members = new(CareerScrapbookPage.ListKey, right: false, BodyTop, ListFoot);
    private int _pick;

    // The pick last scrolled into view, so a new pick shows without undoing the reader's own scroll.
    private int? _revealed;

    // Whether CHANGE has opened the Articles' three choices.
    private bool _choosing;

    /// <summary>The Crew spread of <paramref name="router"/>'s.</summary>
    public CareerCrewSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerCrew)
    {
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        var crew = state.Hands.Crew;
        int pick = Pick(state);
        if (pick != _revealed)
        {
            _members.Reveal(pick, crew.Count, MemberPitch);
        }

        _revealed = pick;
        float left = TextX(right: false), right = TextX(right: true);
        foreach (int i in _members.Shown(crew.Count, MemberPitch))
        {
            rows.Add(CareerChrome.ListRow(MemberRowPrefix, i, crew[i].Name, left - 4f, _members.Y(i, MemberPitch) - 2f) with
            { Width = TextWidth + 8f, Height = MemberPitch - 3f });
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
            rows.Add(FootPlaque(ChangeKey, "CHANGE", 2, 3, true, right: false));
        }

        // FIRE at the name's end but for the captain; a pilot's raise rows, live while the banked experience covers the point.
        var member = crew[pick];
        string of = pick.ToString(CultureInfo.InvariantCulture);
        if (member.Role != CrewRole.Captain)
        {
            rows.Add(new OriginalRow(CareerCrewPage.FireRowPrefix + of, "FIRE", OriginalRowKind.TextButton, right + TextWidth - FirePlaqueWidth, HeadingTop,
                FirePlaqueWidth, 24f, true, 0, null));
        }

        float raise = (TextWidth - ((Skills.Length - 1) * FootPlaqueGap)) / Skills.Length;
        for (int s = 0; member.IsPilot && s < Skills.Length; s++)
        {
            rows.Add(new OriginalRow(CareerCrewPage.RaiseRowPrefix + ((pick * Skills.Length) + s).ToString(CultureInfo.InvariantCulture), RaiseLabel(member, s),
                OriginalRowKind.TextButton, right + (s * (raise + FootPlaqueGap)), RaiseTop, raise, RaiseHeight, CanRaise(state, member, Skills[s]), 0, null));
        }

        var recruits = state.Voyage.Recruits.Candidates;
        for (int i = 0; i < Math.Min(recruits.Count, ShownRecruits); i++)
        {
            rows.Add(new OriginalRow(CareerCrewPage.HireRowPrefix + i.ToString(CultureInfo.InvariantCulture), "HIRE", OriginalRowKind.TextButton,
                right + TextWidth - HireWidth, RecruitTop + (i * RecruitPitch) - 1f, HireWidth, HireHeight, HireRefusal(state, recruits[i]) == null, 0, null));
        }
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is { } state)
        {
            lists.Add(_members.List(state.Hands.Crew.Count, MemberPitch));
        }
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, MemberRowPrefix) is { } member)
        {
            _pick = member;
            return;
        }

        if (row.Key == ChangeKey && Career.Current is { } state)
        {
            _choosing = true;
            Chrome.Host.FocusKey(CareerCrewPage.ArticlesRowPrefix + ((int)(state.Hands.ArticlesSigned ?? state.Hands.ArticlesMode)).ToString(CultureInfo.InvariantCulture));
            return;
        }

        Router.ScrapbookAction(row);
        if (OriginalWidgets.Indexed(row.Key, CareerCrewPage.ArticlesRowPrefix) is not null)
        {
            Close();
        }
    }

    /// <summary>Back closes the open choice, signing nothing; otherwise it is the router's.</summary>
    public override bool Back()
    {
        if (!_choosing)
        {
            return false;
        }

        Close();
        return true;
    }

    /// <summary>The crew with each member's morale and line, the Articles, the pick's file and the recruits. A focused
    /// choice wears its tag.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var crew = state.Hands.Crew;
        float left = TextX(right: false), right = TextX(right: true);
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
            }

            Write(layers, ListLine(state, crew[i]), left, y + LineDrop, TextWidth, DetailSize, bold: false, crew[i].IsFit ? Faded : Alarm);
        }

        Write(layers, "THE ARTICLES", left, ArticlesTop, TextWidth, DetailSize, bold: true);
        layers.Lines.Add(new BoardLine(WageBillLine(state), left, ArticlesTop, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
        Write(layers, ArticlesLine(state), left, ArticlesTop + ArticlesPitch + 3f, TextWidth, DetailSize, bold: false);
        Write(layers, ArticlesPay(state.Tunes, state.Hands.ArticlesMode), left, ArticlesTop + (2f * ArticlesPitch) + 3f, TextWidth, DetailSize, bold: false, Faded);

        ComposeFile(layers, state, crew[Pick(state)], right);
        ComposeRecruits(layers, state, right);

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
    }

    /// <summary>A member draws as a page's list row, washed while picked; every other row is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (OriginalWidgets.Indexed(row.Key, MemberRowPrefix) is { } member && Career.Current is { } state)
        {
            Chrome.ComposeListRow(row, focused, member == Pick(state), layers);
            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    // The pick's name, short of FIRE, over its caption lines; a hurt member's injury in red.
    private static void ComposeFile(BoardLayers layers, CareerState state, CrewMember member, float x)
    {
        float width = member.Role == CrewRole.Captain ? TextWidth : TextWidth - FirePlaqueWidth - 8f;
        Write(layers, member.Name, x, HeadingTop, width, HeadingSize, bold: true);
        var lines = CrewLines(state, member);
        for (int k = 0; k < lines.Count; k++)
        {
            bool injury = !member.IsFit && k == lines.Count - 1;
            Write(layers, lines[k], x, BodyTop + (k * FilePitch), TextWidth, DetailSize, bold: false, injury ? Alarm : null);
        }
    }

    // The recruits a block each: the name with the fee before HIRE, the role, wage and skills under it. HIRE's refusals foot the page.
    private static void ComposeRecruits(BoardLayers layers, CareerState state, float x)
    {
        Write(layers, "RECRUITS", x, RecruitsHead, TextWidth, DetailSize, bold: true);
        var recruits = state.Voyage.Recruits.Candidates.Take(ShownRecruits).ToList();
        if (recruits.Count == 0)
        {
            Write(layers, "No one left to hire until payday.", x, RecruitTop, TextWidth, DetailSize, bold: false, Faded);
        }

        for (int i = 0; i < recruits.Count; i++)
        {
            float y = RecruitTop + (i * RecruitPitch);
            Write(layers, recruits[i].Name, x, y, TextWidth - HireWidth - 90f, RowSize, bold: true);
            layers.Lines.Add(new BoardLine("fee " + CareerWords.Money(state.Hands.HireFee(recruits[i])), x, y + 2f, TextWidth - HireWidth - 8f, DetailSize, BoardInk.Row,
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

    // The member the page shows: the captain until another is picked, held on the crew as members leave.
    private int Pick(CareerState state) => Math.Min(_pick, state.Hands.Crew.Count - 1);

    // Shuts the choice and puts the cursor back on CHANGE.
    private void Close()
    {
        _choosing = false;
        Chrome.Host.FocusKey(ChangeKey);
    }
}
