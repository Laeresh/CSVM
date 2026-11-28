using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerChrome;
using static CSVM.UI.Menu.Original.CareerCrewContent;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's crew page. The crew's blocks scroll down the left page, each with FIRE and a pilot's raise
/// rows. The recruits' HIRE rows and the Articles stand on the right. The page keeps the scrolled list's top
/// member; its words are those of <see cref="CareerCrewContent"/>.
/// </summary>
internal sealed class CareerCrewPage : CareerScrapbookPage
{
    public const string FireRowPrefix = "CW_FIRE_";

    /// <summary>A pilot's raise row, indexed by crew index times four plus the <see cref="PilotSkill"/>.</summary>
    public const string RaiseRowPrefix = "CW_RAISE_";
    public const string HireRowPrefix = "CW_HIRE_";
    public const string CrewPageKey = "CW_PAGE";

    /// <summary>An Articles choice on the crew page, indexed by <see cref="ArticlesMode"/>.</summary>
    public const string ArticlesRowPrefix = "CW_ARTICLES_";

    // Each member's block runs down the left page: the name with FIRE at its right, a pilot's four
    // raise rows, then caption lines. The blocks scroll above the foot.
    // The right page lists the recruits, a HIRE row and two caption lines each, clear of the plaques.
    private const float FireX = 320f;
    private const float FireWidth = 60f;
    private const float RaiseWidth = 75f;
    private const float BlockGap = 6f;
    private const float HireWidth = 60f;
    private const float RecruitTop = BodyTop + LinePitch;
    private const float RecruitPitch = 54f;
    private const int ListedRecruits = 4;

    // The Articles under the recruits, below MORE: a caption, the three choices in a row, then what is signed.
    private const float ArticlesTop = 424f;
    private const float ArticlesWidth = 90f;
    private const float ArticlesPitch = 96f;

    // The morale cell on a member's name row, right-aligned against FIRE.
    private const float MoraleWidth = 120f;

    // The first crew member the scrolled list shows.
    private int _crewTop;

    /// <summary>The crew page of <paramref name="router"/>'s.</summary>
    public CareerCrewPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerCrew;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        // FIRE right of each name but the captain's, a pilot's raise rows under it, live when
        // the banked experience covers the point. The recruits' HIRE rows on the right page.
        var crew = CrewWindow(state, out int crewLast);
        foreach (var (i, y) in crew)
        {
            var member = state.Hands.Crew[i];
            if (member.Role != CrewRole.Captain)
            {
                rows.Add(ListRow(FireRowPrefix, i, "FIRE", FireX, y) with { Width = FireWidth });
            }

            for (int s = 0; member.IsPilot && s < Skills.Length; s++)
            {
                rows.Add(ListRow(RaiseRowPrefix, (i * Skills.Length) + s, RaiseLabel(member, s), LeftX + (s * RaiseWidth), y + RowHeight,
                    CanRaise(state, member, Skills[s])) with
                { Width = RaiseWidth });
            }
        }

        var candidates = state.Voyage.Recruits.Candidates;
        for (int i = 0; i < Math.Min(candidates.Count, ListedRecruits); i++)
        {
            rows.Add(ListRow(HireRowPrefix, i, "HIRE", RightX, RecruitTop + (i * RecruitPitch), HireRefusal(state, candidates[i]) == null)
                with
            { Width = HireWidth });
        }

        foreach (var mode in ArticlesModes)
        {
            rows.Add(ListRow(ArticlesRowPrefix, (int)mode, mode.ToString().ToUpperInvariant(), RightX + ((int)mode * ArticlesPitch), ArticlesTop + CaptionPitch)
                with
            { Width = ArticlesWidth });
        }

        // MORE scrolls the list on for keys and pads, as the wheel does for the pointer.
        if (crewLast > 0)
        {
            rows.Add(Chrome.Plaque(CrewPageKey, "MORE", 3));
        }

        rows.Add(Chrome.Corner(PageBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is not { } state)
        {
            return;
        }

        // The crew scrolls a member at a time; its last top is where the last member just fits.
        _ = CrewWindow(state, out int last);
        float height = CrewFoot - BodyTop;
        var window = new ListWindow(LeftX, BodyTop, RightX - LeftX - 20f, height, RightX - 20f, BodyTop, 0f, 0f, BodyTop, height,
            state.Hands.Crew.Count, state.Hands.Crew.Count - last, Math.Min(_crewTop, last));
        lists.Add(new OriginalList(OriginalCareerScreen.ListKey, window, top => _crewTop = top));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, FireRowPrefix) is { } fire)
        {
            AskFire(fire);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, RaiseRowPrefix) is { } raise && Career.Current is { } training
            && raise / Skills.Length < training.Hands.Crew.Count)
        {
            Career.RaiseSkill(training.Hands.Crew[raise / Skills.Length].Id, Skills[raise % Skills.Length]);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, ArticlesRowPrefix) is { } articles && articles < ArticlesModes.Length)
        {
            Career.SetArticles(ArticlesModes[articles]);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, HireRowPrefix) is { } hire && Career.Current is { } hiring)
        {
            // Read afresh: a save or load rerolls the pool's candidates as new objects.
            if (hiring.Voyage.Recruits.Candidates.ElementAtOrDefault(hire) is { } candidate)
            {
                Career.Hire(candidate);
            }

            return;
        }

        switch (row.Key)
        {
            case CrewPageKey when Career.Current is { } paged:
                int shown = CrewWindow(paged, out int last).Count;
                _crewTop = _crewTop >= last ? 0 : Math.Min(last, _crewTop + shown);
                break;
            case PageBackKey:
                Router.OpenBridge();
                break;
        }
    }

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var crew = CrewWindow(state, out int last);
        Line(layers, "THE CREW", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        if (last > 0)
        {
            Line(layers, string.Format(CultureInfo.InvariantCulture, "{0} to {1} of {2}; scroll for more.", crew[0].Member + 1, crew[^1].Member + 1, state.Hands.Crew.Count),
                LeftX, BodyTop - 18f, SmallFont, BoardInk.Detail);
        }

        foreach (var (i, y) in crew)
        {
            var member = state.Hands.Crew[i];
            layers.Lines.Add(new BoardLine(member.Name, LeftX + 2f, y + 2f, FireX - LeftX - MoraleWidth - 8f, BodyFont, BoardInk.Row) { Marquee = true });
            if (MoraleCell(state, member) is { } morale)
            {
                layers.Lines.Add(new BoardLine(morale.Text, FireX - MoraleWidth - 6f, y + 4f, MoraleWidth, SmallFont, morale.Marked ? BoardInk.Alarm : BoardInk.Detail,
                    Justify: BoardJustify.Right)
                { Marquee = true });
            }

            var lines = CrewLines(state, member);
            float top = y + (member.IsPilot ? 2 * RowHeight : RowHeight) + 2f;
            for (int k = 0; k < lines.Count; k++)
            {
                Line(layers, lines[k], LeftX + 2f, top + (k * CaptionPitch), SmallFont, BoardInk.Detail);
            }
        }

        Line(layers, "RECRUITS", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, string.Format(CultureInfo.InvariantCulture, "Wage bill {0} a week.", Money(state.Hands.WageBill)),
            RightX, BodyTop, SmallFont, BoardInk.Detail);

        // HIRE's refusals stand under the Articles, clear of the recruits.
        var recruits = state.Voyage.Recruits.Candidates.Take(ListedRecruits).ToList();
        Refusals(layers, recruits.Select(r => HireRefusal(state, r)), RightX, ArticlesTop + RowHeight + (3 * CaptionPitch) + 8f);
        if (recruits.Count == 0)
        {
            Line(layers, "No one left to hire until payday.", RightX, RecruitTop, SmallFont, BoardInk.Detail);
        }

        for (int i = 0; i < recruits.Count; i++)
        {
            float y = RecruitTop + (i * RecruitPitch);
            Line(layers, recruits[i].Name, RightX + HireWidth + 4f, y + 2f, BodyFont, BoardInk.Row);
            layers.Lines.Add(new BoardLine("fee " + Money(state.Hands.HireFee(recruits[i])), RightX + HireWidth + 4f, y + 4f, RowWidth - HireWidth - 4f,
                SmallFont, BoardInk.Detail, Justify: BoardJustify.Right));
            var lines = RecruitLines(recruits[i]);
            for (int k = 0; k < lines.Count; k++)
            {
                Line(layers, lines[k], RightX + 2f, y + RowHeight + (k * CaptionPitch), SmallFont, BoardInk.Detail);
            }
        }

        Line(layers, "THE ARTICLES", RightX, ArticlesTop, SmallFont, BoardInk.Row, bold: true);
        Line(layers, ArticlesLine(state), RightX, ArticlesTop + CaptionPitch + RowHeight + 4f, SmallFont, BoardInk.Detail);
        if (focus >= 0 && focus < rows.Count && !Host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, ArticlesRowPrefix) is { } at && at < ArticlesModes.Length)
        {
            var row = rows[focus];
            OriginalTooltip.Compose(layers, row.X + (row.Width / 2f), row.Y, ArticlesTip(state, ArticlesModes[at]), SmallFont,
                (RightX, BodyTop, LeftX + PickWidth - RightX, row.Y - BodyTop));
        }
    }

    /// <summary>Opens the crew page at the top of its list.</summary>
    public void Open()
    {
        _crewTop = 0;
        Host.Open(OriginalScreen.CareerCrew);
    }

    /// <summary>Scrolls the list to its end, where the last member's block just fits, for the crew-scrolled aid.</summary>
    public void ScrollToEnd()
    {
        if (Career.Current is { } state)
        {
            _ = CrewWindow(state, out _crewTop);
        }
    }

    // A crew member's block height: the name row, a pilot's raise row, the caption lines and the gap.
    private static float CrewBlock(CareerState state, CrewMember member) =>
        (member.IsPilot ? 2 * RowHeight : RowHeight) + (CrewLines(state, member).Count * CaptionPitch) + BlockGap;

    // The crew window from its top member, each block and its y, down to the block that would pass
    // the foot; at least one. The last top is where the last member's block just fits.
    private List<(int Member, float Y)> CrewWindow(CareerState state, out int last)
    {
        var heights = state.Hands.Crew.Select(m => CrewBlock(state, m)).ToList();
        last = heights.Count - 1;
        for (float room = CrewFoot - BodyTop - heights[^1]; last > 0 && heights[last - 1] <= room; last--)
        {
            room -= heights[last - 1];
        }

        var shown = new List<(int Member, float Y)>();
        float y = BodyTop;
        for (int i = Math.Min(_crewTop, last); i < heights.Count && (shown.Count == 0 || y + heights[i] <= CrewFoot); i++)
        {
            shown.Add((i, y));
            y += heights[i];
        }

        return shown;
    }

    // FIRE asks first, as SCUTTLE does: a fired member is gone for good.
    private void AskFire(int index)
    {
        if (Career.Current?.Hands.Crew.ElementAtOrDefault(index) is not { } member)
        {
            return;
        }

        Host.RaiseDialog(
            "Fire " + member.Name + "? They leave the gang for good.",
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, "Fire", () => Career.Fire(member.Id)),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, "Keep", null));
    }
}
