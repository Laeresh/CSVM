using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hud;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Modes;

/// <summary>The stunt run's own readouts, one per pane: the run-status line (clock + zones
/// cleared), the intro banner, the zone-cleared flash and the all-complete banner. In a race the
/// line under the status line is the live leaderboard (<see cref="StuntRace.LeaderboardLine"/>).
/// A course run reads in course words, with a "+3 s" flash; the Control is fed nothing and reads
/// the run.
/// ⚠ The Danger Zone marker itself is NOT here. A zone is an objective on the pilot's own target
/// cycle (<see cref="StuntMission.CollectTargets"/>). The target HUD draws it like every other
/// objective, so there is one marker style and one cycle.</summary>
public sealed partial class StuntRunHud : Control
{
    /// <summary>The time-attack race this pilot is flying in, or null in a solo run. Set, the
    /// leaderboard line draws and the all-zones-cleared banner reads this run against the
    /// pilot's best. Paired with <see cref="PlayerIndex"/>.</summary>
    public StuntRace? Race;

    /// <summary>Which player's pane this HUD draws in (0-based), picks their row out of
    /// <see cref="Race"/>.</summary>
    public int PlayerIndex;

    /// <summary>This pilot's start count, whose figure draws large in the middle of the pane while
    /// it stands. Null draws none.</summary>
    public StartCount? Count;

    // 1440p reference metrics (scaled by viewport height).
    private const float RefRaceLineGap = 8f; // between the status line and the leaderboard line
    private const float IntroDuration = 5f;  // s the run-start line shows (fades the last second)
    private const float FlashDuration = 1.6f;// s a zone-cleared or penalty flash shows
    private const float FlashFade = 0.4f;    // s either flash takes to fade at its end
    private const float GoFade = 0.4f;       // s GO takes to fade at the end of its stand

    // The status line's, the banners' and the count's sizes, chrome type scale rungs in the same reference.
    private static readonly float RefStatusFont = ChromeType.InReference(ChromeSize.Readout, HudMetrics.ReferenceHeight);
    private static readonly float RefBannerFont = ChromeType.InReference(ChromeSize.Note, HudMetrics.ReferenceHeight);
    private static readonly float RefCountFont = ChromeType.InReference(ChromeSize.Count, HudMetrics.ReferenceHeight);

    private static readonly Color HudBlue = MarkerDraw.HudBlue;
    private static readonly Color HudGreen = new(0.60f, 1f, 0.70f); // completion feedback
    private static readonly Color HudPenalty = new(1f, 0.45f, 0.35f); // time added to a course run

    // The two status lines as last built, and what each was built from: both draw every frame,
    // and the leaderboard's sorts the field. No key starts equal to a live one.
    private readonly string[] _runLine = { "" };
    private readonly string[] _raceLine = { "" };
    private readonly string[] _penaltyLine = { "" };
    private (float Elapsed, int Cleared, int Total, int Penalties) _runLineKey = (-1f, -1, -1, -1);
    private (StuntRace? Race, int Index, StuntRacePhase Phase, int Clock, int Revision) _raceLineKey;

    private StuntMission _mission = null!;
    private float _flash;         // s left on the zone-cleared flash
    private string _flashText = "";
    private (string Text, bool Behind)[] _flashPieces = Array.Empty<(string, bool)>();
    private ScoreStore? _store;
    private float[]? _bestSplits;
    private float[]? _bestSegments;
    private PenaltyFlash _penalty;

    /// <summary>The store a course run's bests are read from, opened afresh at each run's first
    /// entry. A rerun thus compares against the bests as they stood when it began. Each entry's
    /// segment is recorded into it the moment it is flown, so an abandoned run's segments count too. Null
    /// shows no delta and records nothing. Paired with <see cref="ScoreKey"/>.</summary>
    public Func<ScoreStore>? Scores { get; set; }

    /// <summary>The key this run's bests sit under in <see cref="Scores"/>.</summary>
    public string ScoreKey { get; set; } = "";

    /// <summary>The cleared flash's text while it shows, else null.</summary>
    public string? FlashLine => _flash > 0f ? _flashText : null;

    /// <summary>The "+3 s" flash's text while it shows, else null. Only a course run raises it.</summary>
    public string? PenaltyLine => _penalty.Shown ? _penalty.Text : null;

    /// <summary>What sends the status and leaderboard lines away while it answers true: the pane's
    /// held scores. Their Original text runs across the top of the pane. Null keeps them.</summary>
    public Func<bool>? StatusHiddenWhile { get; set; }

    /// <summary>Whether the status line and the leaderboard line draw this frame.</summary>
    public bool StatusShown => StatusHiddenWhile?.Invoke() != true;

    /// <summary>Set while this pane spectates the race: the racer it watches, or null on a free
    /// camera. Read afresh each frame, so the name follows the spectator's target key.</summary>
    public Func<Racer?>? WatchedRacer { get; set; }

    /// <summary>The line under the leaderboard naming the racer watched, or null for none.</summary>
    public string? WatchingLine => WatchedRacer?.Invoke() is { } racer ? Lines.Format("race.watching", racer.Callsign) : null;

    /// <summary>How many status lines this run can stack, whether or not they draw now. A race has the
    /// run's own, the leaderboard and the racer watched, and a solo course its penalty flash.</summary>
    public int StatusLines => Race != null ? 3 : _mission.Course != null ? 2 : 1;

    private static string[] TimeUpLines => new[] { Lines.Text("race.time_up") };

    /// <summary>The status lines' font size at HUD scale <paramref name="s"/>, never rounded down
    /// to 0, since a quarter-height 4P pane scales hard.</summary>
    public static int StatusFontSize(float s) =>
        Mathf.Max(1, Mathf.RoundToInt(RefStatusFont * s * HudMetrics.StatusTextScale));

    /// <summary>The top of status line <paramref name="line"/> (0 the run status, 1 the leaderboard,
    /// 2 the racer watched) at HUD scale <paramref name="s"/>, each line <paramref name="lineHeight"/> tall.</summary>
    public static float LineTop(int line, float s, float lineHeight) =>
        ((HudMetrics.StatusLineTop + (line * RefRaceLineGap)) * s) + (line * lineHeight);

    /// <summary>The run-status line: the clock and zones cleared, or on a course
    /// <see cref="CourseStatusLine"/>.</summary>
    public static string StatusLine(StuntMission run) => run.Course == null
        ? Lines.Format("race.zones", StuntMission.FormatTime(run.Elapsed), run.CompletedCount, run.TotalCount)
        : CourseStatusLine(run.Elapsed, run.CompletedCount, run.TotalCount, run.PenaltyCount);

    /// <summary>A course run's status line: the clock, then the sequence entry to fly next counted
    /// from 1, the last once all are flown. Any time its penalties added follows.</summary>
    public static string CourseStatusLine(float elapsed, int completed, int total, int penalties)
    {
        string line = Lines.Format("race.gates", StuntMission.FormatTime(elapsed), Math.Min(completed + 1, total), total);
        return penalties > 0 ? $"{line}    {PenaltyText(penalties * CourseElements.TouchPenaltySeconds)}" : line;
    }

    /// <summary>Penalty time as the HUD prints it: "+3 s", "+7.5 s".</summary>
    public static string PenaltyText(float seconds) =>
        string.Format(CultureInfo.InvariantCulture, "+{0:0.#} s", seconds);

    /// <summary>The flash for zone <paramref name="z"/> of <paramref name="run"/> just flown, as
    /// <see cref="FlashPieces"/> reads it.</summary>
    public static string ClearedFlash(StuntMission run, StuntZone z, float[]? best = null, float[]? bestSegments = null) =>
        string.Concat(FlashPieces(run, z, best, bestSegments).Select(p => p.Text));

    /// <summary>The flash for zone <paramref name="z"/> of <paramref name="run"/> just flown, in
    /// pieces, each flagged when it reads behind. A course entry reads its number and the clock at its
    /// crossing, then its <see cref="SegmentDelta"/> and its <see cref="SplitDelta"/>, "-0.4 / +1.1",
    /// each where there is one. A Danger Zone reads its name CLEARED.</summary>
    public static (string Text, bool Behind)[] FlashPieces(StuntMission run, StuntZone z, float[]? best, float[]? bestSegments)
    {
        if (run.Course == null)
            return new[] { (z.Description.Length > 0 ? Lines.Format("race.cleared", z.Description) : Lines.Text("race.zone_cleared"), false) };
        var pieces = new List<(string Text, bool Behind)>(5)
        {
            (Lines.Format("race.gate_flash", z.CompletionOrder + 1, StuntMission.FormatTime(z.CompletedAt)), false),
        };
        string gap = "  ";
        foreach (var delta in new[] { SegmentDelta(run, z, bestSegments), SplitDelta(run, z, best) })
        {
            if (delta is not { } d)
                continue;
            pieces.Add((gap, false));
            pieces.Add((DeltaText(d), Behind(d)));
            gap = " / ";
        }

        return pieces.ToArray();
    }

    /// <summary>Seconds course entry <paramref name="z"/>'s segment, from the entry before it (the
    /// first's from the clock's start), took over the best stored for it, negative faster. A penalty
    /// counts in the segment it landed in. Null on a Danger Zone run or with no stored segment.</summary>
    public static float? SegmentDelta(StuntMission run, StuntZone z, float[]? bestSegments)
    {
        int n = z.CompletionOrder;
        if (run.Course == null || bestSegments == null || n < 0 || n >= bestSegments.Length || run.OnStartLine(z))
            return null;
        return z.SegmentTime - bestSegments[n];
    }

    /// <summary>Seconds course entry <paramref name="z"/> was crossed behind the best run's split
    /// there, negative ahead, both into the lap (<see cref="StuntZone.LapTime"/>). Null on a Danger
    /// Zone run, on a lap race's start line, or with no stored split for it.</summary>
    public static float? SplitDelta(StuntMission run, StuntZone z, float[]? best) =>
        run.Course != null && best != null && z.CompletionOrder >= 0 && z.CompletionOrder < best.Length && !run.OnStartLine(z)
            ? z.LapTime - best[z.CompletionOrder]
            : null;

    /// <summary>A split delta as the flash prints it, to the tenth: "-0.8" ahead, "+1.3" behind,
    /// and a tie "+0.0".</summary>
    public static string DeltaText(float seconds)
    {
        double tenths = Tenths(seconds);
        return string.Format(CultureInfo.InvariantCulture, "{0}{1:0.0}", tenths < 0 ? "-" : "+", Math.Abs(tenths));
    }

    /// <summary>Whether a split delta reads behind, so the flash draws in the penalty red. A tie
    /// is not behind.</summary>
    public static bool Behind(float seconds) => Tenths(seconds) > 0;

    /// <summary>Binds the run and subscribes to the completion and penalty flashes. Add to the HUD
    /// canvas; nothing needs feeding per frame.</summary>
    public static StuntRunHud Build(StuntMission mission)
    {
        var hud = new StuntRunHud
        {
            _mission = mission,
            MouseFilter = MouseFilterEnum.Ignore,
            FocusMode = FocusModeEnum.None,
        };
        mission.ZoneCompleted += hud.OnZoneCompleted;
        mission.ElementTouched += hud.OnElementTouched;
        return hud;
    }

    public override void _ExitTree()
    {
        _mission.ZoneCompleted -= OnZoneCompleted;
        _mission.ElementTouched -= OnElementTouched;
    }

    public override void _Process(double delta)
    {
        // Track the viewport (resizable window) and repaint, the clock advances every frame.
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;
        if (_flash > 0f)
            _flash -= (float)delta;
        _penalty.Step((float)delta);
        QueueRedraw();
    }

    public override void _Draw()
    {
        // A draw can land before _Process has sized us; Godot's font cache errors on zero size.
        float s = Size.Y <= 0f ? 0f : HudMetrics.Scale(this);
        if (s <= 0f)
            return;
        var font = ChromeType.Face(this);
        int statusFont = StatusFontSize(s);
        int bannerFont = Mathf.Max(1, Mathf.RoundToInt(RefBannerFont * s));
        float lineHeight = font.GetHeight(statusFont);
        float cx = Size.X / 2f;

        // Run-status: elapsed time + zones done, top-centre under the compass tape.
        bool status = StatusShown;
        if (status)
        {
            var runKey = (_mission.Elapsed, _mission.CompletedCount, _mission.TotalCount, _mission.PenaltyCount);
            if (runKey != _runLineKey)
            {
                _runLineKey = runKey;
                _runLine[0] = StatusLine(_mission);
            }

            DrawLines(font, new Vector2(cx, LineTop(0, s, lineHeight)), _runLine,
                statusFont, HudBlue, topAnchored: true);
        }

        // A course is solo, so the line under the clock is free for the time a touch added to it.
        if (status && Race == null && _penalty.Shown)
        {
            _penaltyLine[0] = _penalty.Text;
            DrawLines(font, new Vector2(cx, LineTop(1, s, lineHeight)), _penaltyLine,
                statusFont, new Color(HudPenalty, _penalty.Alpha), topAnchored: true);
        }

        // The live leaderboard, the next line down, so it shares the status line's clear band
        // between the compass tape and the message slots.
        if (status && Race != null)
        {
            DrawLines(font, new Vector2(cx, LineTop(1, s, lineHeight)), RaceLine(Race),
                statusFont, HudBlue, topAnchored: true);
            // Centred on the pane's width like the leaderboard's leader name, so no name box scrolls.
            if (WatchingLine is { } watching)
            {
                DrawLines(font, new Vector2(cx, LineTop(2, s, lineHeight)), new[] { watching },
                    statusFont, HudBlue, topAnchored: true);
            }
        }

        // A spectating pane's middle belongs to the racer it watches: no banner, flash or count.
        if (WatchedRacer != null)
            return;

        // One-shot intro banner (fades over the last second of its window).
        if (_mission.Elapsed < IntroDuration && !_mission.AllComplete && _mission.IntroLine.Length > 0)
        {
            float a = Mathf.Clamp(IntroDuration - _mission.Elapsed, 0f, 1f);
            DrawLines(font, new Vector2(cx, Size.Y * 0.26f), new[] { _mission.IntroLine },
                bannerFont, new Color(HudBlue, a));
        }

        // Brief zone-cleared flash (fades over its last 0.4 s).
        if (_flash > 0f)
            DrawFlash(font, new Vector2(cx, Size.Y * 0.34f), bannerFont, Mathf.Clamp(_flash / FlashFade, 0f, 1f));

        if (_mission.AllComplete)
            DrawLines(font, new Vector2(cx, Size.Y * 0.26f), CompleteBanner(), bannerFont, HudGreen);
        else if (Race?.Of(PlayerIndex) is { InRun: false } && Race.Phase is StuntRacePhase.FinalRun or StuntRacePhase.Ended)
            DrawLines(font, new Vector2(cx, Size.Y * 0.26f), TimeUpLines, bannerFont, HudBlue);

        // The start count's figure, centred; GO in the completion green, fading out at the end.
        if (Count?.Figure is { } figure)
        {
            int countFont = Mathf.Max(1, Mathf.RoundToInt(RefCountFont * s));
            bool go = !Count.Running;
            var color = go
                ? new Color(HudGreen, Mathf.Clamp((StartCount.GoSeconds - Count.FigureAge) / GoFade, 0f, 1f))
                : HudBlue;
            DrawLines(font, new Vector2(cx, Size.Y * 0.5f), new[] { figure }, countFont, color);
        }
    }

    private static double Tenths(float seconds) => Math.Round(seconds, 1, MidpointRounding.AwayFromZero);

    private void OnZoneCompleted(StuntZone z)
    {
        // The board records a new best on the previous run's last entry, before this read.
        if (z.CompletionOrder == 0)
        {
            _store = _mission.Course != null ? Scores?.Invoke() : null;
            _bestSplits = _store?.GetSplits(ScoreKey);
            _bestSegments = _store?.GetSegments(ScoreKey);
        }

        _flash = FlashDuration;
        _flashPieces = FlashPieces(_mission, z, _bestSplits, _bestSegments);
        _flashText = string.Concat(_flashPieces.Select(p => p.Text));
        if (!_mission.OnStartLine(z))
            _store?.RecordSegments(ScoreKey, ScoreStore.SegmentsOf(_mission)[..(z.CompletionOrder + 1)]);
    }

    // The cleared flash on one line centred on anchor, piece by piece. Behind draws in the penalty
    // red, the rest in the completion green.
    private void DrawFlash(Font font, Vector2 anchor, int fontSize, float alpha)
    {
        float width = font.GetStringSize(_flashText, HorizontalAlignment.Left, -1f, fontSize).X;
        var at = new Vector2(anchor.X - (width / 2f), anchor.Y - (font.GetHeight(fontSize) / 2f) + font.GetAscent(fontSize));
        foreach (var (text, behind) in _flashPieces)
        {
            MarkerDraw.Text(this, font, at + Vector2.One, text, fontSize, MarkerDraw.Shadow);
            MarkerDraw.Text(this, font, at, text, fontSize, new Color(behind ? HudPenalty : HudGreen, alpha));
            at.X += font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize).X;
        }
    }

    private void OnElementTouched(CourseTouch touch) => _penalty.Touched(touch);

    // The banner shown in this player's pane once they have cleared every zone. Solo: the run is
    // simply over, a course's with its penalty time. In a race: this run against the pilot's best,
    // and while the window is open, that a held respawn flies another.
    private string[] CompleteBanner()
    {
        if (_mission.Course != null && Race?.Of(PlayerIndex) == null)
        {
            var course = new List<string>(3) { Lines.Text("race.course_complete"), StuntMission.FormatTime(_mission.Elapsed) };
            if (_mission.PenaltyCount > 0)
                course.Add(Lines.Format("race.penalty_line", PenaltyText(_mission.PenaltyCount * CourseElements.TouchPenaltySeconds)));
            return course.ToArray();
        }

        if (Race?.Of(PlayerIndex) is not { } me)
            return new[] { Lines.Text("race.all_cleared"), StuntMission.FormatTime(_mission.Elapsed) };
        var lines = new List<string>(3) { Lines.Text("race.run_complete"), StuntMission.FormatTime(_mission.Elapsed) };
        if (me.BestTime is { } best)
            lines.Add(best == _mission.Elapsed ? Lines.Text("race.best_run") : Lines.Format("race.best", StuntMission.FormatTime(best)));
        lines.Add(Race.MayStartRun ? Lines.Text("race.fly_again") : Lines.Text("race.time_up"));
        return lines.ToArray();
    }

    // The leaderboard line, rebuilt only when the race moved or its clock shows another second.
    private string[] RaceLine(StuntRace race)
    {
        int clock = Mathf.CeilToInt(race.Phase == StuntRacePhase.FinalRun ? race.FinalRunLeft : race.TimeLeft);
        var key = (race, PlayerIndex, race.Phase, clock, race.Revision);
        if (key != _raceLineKey)
        {
            _raceLineKey = key;
            _raceLine[0] = race.LeaderboardLine(PlayerIndex);
        }

        return _raceLine;
    }

    private void DrawLines(Font font, Vector2 anchor, string[] lines, int fontSize, Color color,
        bool topAnchored = false) =>
        MarkerDraw.Lines(this, font, anchor, lines, fontSize, color, topAnchored);

    /// <summary>The "+3 s" flash under a course run's status line. A touch that added time shows it
    /// for the flash's stand, and one while it shows adds to the figure. A touch that added none
    /// shows nothing. Stepped on the frame time, as the cleared flash is.</summary>
    public struct PenaltyFlash
    {
        public float Left { get; private set; }

        public float Seconds { get; private set; }

        public readonly bool Shown => Left > 0f;

        public readonly string Text => PenaltyText(Seconds);

        public readonly float Alpha => Mathf.Clamp(Left / FlashFade, 0f, 1f);

        public void Touched(CourseTouch touch)
        {
            if (!touch.TimeAdded)
                return;
            Seconds = (Shown ? Seconds : 0f) + CourseElements.TouchPenaltySeconds;
            Left = FlashDuration;
        }

        public void Step(float dt) => Left = Math.Max(0f, Left - dt);
    }
}
