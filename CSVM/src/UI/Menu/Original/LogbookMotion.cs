using System;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>How the logbook arrived at the screen showing, which picks the motion it plays (the prototype's
/// <c>arrival()</c>). The log's opening, a leaf's turn and a sheet's flip are rendered frame strips.</summary>
internal enum LogbookArrival
{
    /// <summary>No motion: a pick on the same screen, or off the logbook.</summary>
    None,

    /// <summary>The Chart from off the logbook or a sortie: the notes drop and the hands tick up.</summary>
    Hub,

    /// <summary>A spread from the Chart or off the logbook: the log flies from its corner to the centre, then opens on its spine.</summary>
    Open,

    /// <summary>The Chart from a spread: the log flies back to its corner.</summary>
    Close,

    /// <summary>A spread from another spread: a leaf turns, backward to a tab left of the last.</summary>
    Turn,

    /// <summary>A sortie chart or the refit blueprint from elsewhere: the sheet unrolls with its document coming in, then its pins drop.</summary>
    Unroll,

    /// <summary>Another step of the same sortie: the document changes.</summary>
    Step,

    /// <summary>Another sheet on one clipboard: the top sheet turns up over the clip like a page, or backward turns down over the sheet under it.</summary>
    Flip,

    /// <summary>A voyage made on the Chart: the zeppelin glides along its route while the rail's day counts up.</summary>
    Voyage,
}

/// <summary>Where the logbook stands, the family a screen belongs to for <see cref="LogbookMotion.ArrivalFor"/>.</summary>
internal enum LogbookPlace
{
    /// <summary>Off the logbook's table: the roster's wall, or another screen.</summary>
    Off,

    /// <summary>The Chart, the log closed in its corner.</summary>
    Chart,

    /// <summary>A tab's spread in the open log.</summary>
    Spread,

    /// <summary>A sortie step on its chart.</summary>
    Sortie,

    /// <summary>The Hangar tab's refit blueprint.</summary>
    Refit,
}

/// <summary>
/// The logbook's flat motion: one clock the router advances, the arrival it last saw and the timings each composer reads.
/// A composer asks how far a motion has gone and draws that pose, so the board is still a function of state and time.
/// A pinned clock reads one time for every motion; <see cref="Settled"/> reads every motion finished and every loop at rest.
/// The timings are the design prototype's (<c>analysis/career-ui-prototype/index.html</c>), lengths at 1/1.2. All TUNE.
/// </summary>
internal sealed class LogbookMotion
{
    /// <summary>The pin that reads every motion finished and every loop at its rest pose.</summary>
    public const double Settled = double.PositiveInfinity;

    /// <summary>The log's flight between its corner and the centre, and the veil coming up and going.</summary>
    public const double FlightTime = 0.5;
    public const double VeilInTime = 0.4;
    public const double VeilOutTime = 0.45;

    /// <summary>A hub note's drop and the stagger between notes.</summary>
    public const double NoteTime = 0.5;
    public const double NoteStagger = 0.07;

    /// <summary>The stopwatch hands' wait, their sweep up to the value and its ticks.</summary>
    public const double HandDelay = 0.6;
    public const double HandTime = 1.5;
    public const int HandTicks = 18;

    /// <summary>A sheet's unroll, then each pin's drop and the stagger between pins.</summary>
    public const double UnrollTime = 0.85;
    public const double PinTime = 0.35;
    public const double PinStagger = 0.12;

    /// <summary>The document's drop on an unroll and on a step. A dropping slip lands as the unroll does; a sliding clipboard comes
    /// in over the whole unroll. The user: "Move Mission Map and clipboard at the same time".</summary>
    public const double DocumentTime = 0.45;
    public const double DocumentDelay = UnrollTime - DocumentTime;
    public const double StepDocumentTime = 0.35;

    /// <summary>A sliding clipboard's curve: how far below its place it enters, and its turn in revolutions. Both settle to 0 as
    /// it lands, as a hand lays it down. The user: "Can we move the clipboard on a curve instead of straight in". TUNE.</summary>
    public const float SlideLow = 90f;
    public const float SlideTurn = -7f / 360f;

    /// <summary>The log's opening on its spine after its flight, a leaf's turn and a sheet's flip, the strips' lengths. The flight
    /// and the opening together run about the prototype's 1.13 s. TUNE.</summary>
    public const double SwingTime = 0.6;
    public const double TurnTime = 0.6;
    public const double FlipTime = 0.45;

    /// <summary>The frames of the strips <c>log_open</c>, <c>leaf_turn</c> and <c>sheet_flip</c> (<c>slots.json</c>), evenly spaced in time.
    /// The opening and the turn change every other 60 Hz refresh, the flip every refresh. The user: "animation could use more
    /// frames". A 60 Hz opening or turn would pass the 16,384 px texture row. The flip holds its end, the sheet turned up over the
    /// clip, as frame <see cref="FlipFrames"/>.</summary>
    public const int OpenFrames = 17;
    public const int TurnFrames = 17;
    public const int FlipFrames = 26;

    /// <summary>A stamp's landing, its wait on an unroll and on a step, and the stagger between stamps.</summary>
    public const double StampTime = 0.25;
    public const double StampDelay = 1.4;
    public const double StepStampDelay = 0.35;
    public const double StampStagger = 0.25;

    /// <summary>How far a dropping card falls, solid, and how large it starts, as paper landing on the table. The user's
    /// call over the prototype's fade-in: "Dropped from above". TUNE.</summary>
    public const float DropHeight = 60f;
    public const float DropSwell = 1.12f;

    /// <summary>How large a landing stamp starts.</summary>
    public const float StampSwell = 2.4f;

    /// <summary>The moored zeppelin's bob, one way, and its reach either side of its place.</summary>
    public const double BobTime = 5.0;
    public const float BobReach = 2f;

    /// <summary>The route's march: the time one run of dashes takes and its length.</summary>
    public const double MarchTime = 1.3;
    public const float MarchRun = 26f / 1.2f;

    /// <summary>One pulse of the picked port's ring.</summary>
    public const double PulseTime = 1.8;

    /// <summary>A voyage's glide on the Chart: the km it covers in a second, and its shortest and longest glide. TUNE.</summary>
    public const double VoyagePace = 700.0;
    public const double VoyageShortest = 1.0;
    public const double VoyageLongest = 4.0;

    private double? _pin;
    private double _now;
    private double _start;

    // When the last motion of this arrival that a composer has read ends, and whether no step has followed the arrival yet.
    private double _ends;
    private bool _fresh;

    /// <summary>A clock pinned at <paramref name="pin"/> seconds, <see cref="Settled"/>, or running on its steps when null.</summary>
    public LogbookMotion(double? pin) => _pin = pin;

    /// <summary>The pin every new router reads: <see cref="Settled"/> unless the launcher lets the clock run or poses a time.
    /// ⚠ A deterministic run must keep it settled or pinned, or a capture lands mid-motion on the frame count.</summary>
    public static double? LaunchPin { get; set; } = Settled;

    /// <summary>The clock's pin, null while it runs.</summary>
    public double? Pin
    {
        get => _pin;
        set => _pin = value;
    }

    /// <summary>The arrival the motion plays.</summary>
    public LogbookArrival Arrival { get; private set; }

    /// <summary>Whether the arrival's strip plays backward: a turn to a tab left of the last, a sheet laid back.</summary>
    public bool Backward { get; private set; }

    /// <summary>Seconds since the arrival, or the pin.</summary>
    public double Since => _pin ?? (_now - _start);

    /// <summary>Whether the clock runs, so the loops move with no arrival playing.</summary>
    public bool Runs => _pin == null;

    /// <summary>Whether every loop holds its rest pose.</summary>
    public bool Still => _pin is Settled;

    /// <summary>Seconds a loop has run: the pin, 0 when settled, else the clock.</summary>
    public double Loop => _pin is { } pin ? (double.IsInfinity(pin) ? 0d : pin) : _now;

    /// <summary>How far the zeppelin stands off its place, in authored pixels down.</summary>
    public float Bob => Still ? 0f : BobReach * (float)Math.Sin(Math.PI * Loop / BobTime);

    /// <summary>How far the route's dashes have marched along it, in authored pixels.</summary>
    public float March => Still ? 0f : (float)(Loop / MarchTime * MarchRun);

    /// <summary>How far into its pulse the picked port's ring is, 0 to 1, or null while the loops rest.</summary>
    public float? Pulse => Still ? null : (float)(Loop % PulseTime / PulseTime);

    /// <summary>How far the sheet has unrolled, 0 to 1.</summary>
    public float Unroll => Ease(Progress(LogbookArrival.Unroll, 0d, UnrollTime), 0.4f, 0f, 0.2f, 1f);

    /// <summary>How far the stopwatch hands have swept up to their values, 0 to 1 in whole ticks.</summary>
    public float Hands => MathF.Floor(Progress(LogbookArrival.Hub, HandDelay, HandTime) * HandTicks) / HandTicks;

    /// <summary>The arrival at <paramref name="to"/> on <paramref name="toScreen"/> from <paramref name="from"/> on
    /// <paramref name="fromScreen"/>.</summary>
    public static LogbookArrival ArrivalFor(LogbookPlace from, OriginalScreen fromScreen, LogbookPlace to, OriginalScreen toScreen) => to switch
    {
        LogbookPlace.Sortie => from != LogbookPlace.Sortie ? LogbookArrival.Unroll : fromScreen != toScreen ? LogbookArrival.Step : LogbookArrival.None,
        LogbookPlace.Refit => from != LogbookPlace.Refit ? LogbookArrival.Unroll : LogbookArrival.None,
        LogbookPlace.Spread => from != LogbookPlace.Spread ? LogbookArrival.Open : fromScreen != toScreen ? LogbookArrival.Turn : LogbookArrival.None,
        LogbookPlace.Chart => from switch
        {
            LogbookPlace.Spread => LogbookArrival.Close,
            LogbookPlace.Chart => LogbookArrival.None,
            _ => LogbookArrival.Hub,
        },
        _ => LogbookArrival.None,
    };

    /// <summary>The CSS cubic-bezier easing through (x1, y1) and (x2, y2) at <paramref name="p"/>, 0 to 1.</summary>
    public static float Ease(float p, float x1, float y1, float x2, float y2)
    {
        if (p <= 0f || p >= 1f)
        {
            return Math.Clamp(p, 0f, 1f);
        }

        // The curve's parameter whose x is p, by halving; x rises with it for every control point the prototype uses.
        static float At(float t, float a, float b) => (3f * (1f - t) * (1f - t) * t * a) + (3f * (1f - t) * t * t * b) + (t * t * t);
        float low = 0f, high = 1f;
        for (int i = 0; i < 24; i++)
        {
            float mid = (low + high) / 2f;
            (low, high) = At(mid, x1, x2) < p ? (mid, high) : (low, mid);
        }

        return At((low + high) / 2f, y1, y2);
    }

    /// <summary>CSS's own <c>ease</c>, the prototype's default.</summary>
    public static float Ease(float p) => Ease(p, 0.25f, 0.1f, 0.25f, 1f);

    /// <summary>The log's flight's easing, quick out of its start and settling slowly.</summary>
    public static float EaseFlight(float p) => Ease(p, 0.3f, 0.9f, 0.3f, 1f);

    /// <summary>The prototype's opening on the spine: slow out of its start, settling quickly.</summary>
    public static float EaseSwing(float p) => Ease(p, 0.45f, 0f, 0.2f, 1f);

    /// <summary>CSS's <c>ease-in-out</c>, the prototype's leaf, and a clipboard sheet's flip.</summary>
    public static float EaseInOut(float p) => Ease(p, 0.42f, 0f, 0.58f, 1f);

    /// <summary>The glide of a voyage of <paramref name="km"/>, so a short hop lands quickly and a long voyage takes longer.</summary>
    public static double VoyageTime(double km) => Math.Clamp(km / VoyagePace, VoyageShortest, VoyageLongest);

    /// <summary>The frame of a strip of <paramref name="frames"/> shown <paramref name="along"/> of its motion's time: -1 for the
    /// still art of its start, <paramref name="frames"/> for its end. Frame k is the pose at (k + 1) / (frames + 1) of the time.</summary>
    public static int Frame(float along, int frames) => Math.Clamp((int)MathF.Round(along * (frames + 1)) - 1, -1, frames);

    /// <summary>The share of its motion that frame <paramref name="frame"/> of a strip eased by <paramref name="ease"/> poses, as
    /// <c>logbook_scene.py</c> rendered it. The start's still art is 0, the end 1.</summary>
    public static float Posed(int frame, int frames, Func<float, float> ease)
    {
        ArgumentNullException.ThrowIfNull(ease);
        return ease((frame + 1f) / (frames + 1f));
    }

    /// <summary>A rectangle <paramref name="p"/> of the way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static (float X, float Y, float Width, float Height) Lerp(
        (float X, float Y, float Width, float Height) from, (float X, float Y, float Width, float Height) to, float p) =>
        (from.X + ((to.X - from.X) * p), from.Y + ((to.Y - from.Y) * p), from.Width + ((to.Width - from.Width) * p), from.Height + ((to.Height - from.Height) * p));

    /// <summary>The part of <paramref name="picture"/>, placed with its width, left of <paramref name="edge"/>: an unrolling
    /// sheet's crop. Whole when the edge is past it, null when none of it shows.</summary>
    public static BoardPicture? Unrolled(BoardPicture picture, float edge)
    {
        ArgumentNullException.ThrowIfNull(picture);
        float share = (edge - picture.X) / picture.Width;
        if (share >= 1f)
        {
            return picture;
        }

        return share <= 0f || picture.Crop is not { } crop ? null
            : picture with { Width = picture.Width * share, Crop = crop with { Width = crop.Width * share } };
    }

    /// <summary>Records <paramref name="arrival"/> as starting now, its strip played <paramref name="backward"/>.</summary>
    public void Arrive(LogbookArrival arrival, bool backward = false) =>
        (Arrival, Backward, _start, _ends, _fresh) = (arrival, backward, _now, 0d, true);

    /// <summary>The frame a strip of <paramref name="frames"/> shows on arrival <paramref name="on"/>, <paramref name="duration"/>
    /// long after <paramref name="delay"/>, as <see cref="Frame"/> numbers them; its easing is in its frames. A backward strip is
    /// the forward one run back in time. Null once it has landed, on any other arrival and under the settled pin.</summary>
    public int? Strip(LogbookArrival on, double delay, double duration, int frames)
    {
        float p = Progress(on, delay, duration);
        return p >= 1f ? null : Frame(Backward ? 1f - p : p, frames);
    }

    /// <summary>Runs the clock on <paramref name="seconds"/>; a pinned one stays. True until the screen has been composed with every
    /// motion of the arrival at its end. The loops ask for no compose: they are drawn on panels that follow the clock
    /// (<see cref="BoardLayers.AddMoving"/>).</summary>
    public bool Advance(double seconds)
    {
        if (_pin != null)
        {
            return false;
        }

        // Read before the clock runs on: the last compose posed this time, not the next.
        bool moving = _fresh || Since < _ends;
        _fresh = false;
        _now += Math.Max(0d, seconds);
        return moving;
    }

    /// <summary>How far a motion of <paramref name="duration"/> after <paramref name="delay"/> has gone, 0 to 1, while
    /// the arrival is <paramref name="on"/>; any other arrival reads it finished. A motion read here keeps
    /// <see cref="Advance"/> asking for composes until it has ended.</summary>
    public float Progress(LogbookArrival on, double delay, double duration)
    {
        if (Arrival != on)
        {
            return 1f;
        }

        _ends = Math.Max(_ends, delay + duration);
        return (float)Math.Clamp((Since - delay) / duration, 0d, 1d);
    }

    /// <summary>Whether the log is still in its <paramref name="flight"/>, <see cref="LogbookArrival.Open"/> or
    /// <see cref="LogbookArrival.Close"/>; how far it has flown when it is.</summary>
    public float? Flying(LogbookArrival flight) => Progress(flight, 0d, FlightTime) is var p && p < 1f ? EaseFlight(p) : null;

    /// <summary>Drops <paramref name="card"/> onto the table on arrival <paramref name="on"/> over <paramref name="duration"/>
    /// after <paramref name="delay"/>: solid, it falls from above its place and shrinks onto it from a little larger. Square
    /// layers shrink about <paramref name="middle"/>; a turned card keeps its own pivot.</summary>
    public void Drop(BoardLayers card, LogbookArrival on, double delay, double duration, (float X, float Y)? middle = null)
    {
        ArgumentNullException.ThrowIfNull(card);
        float p = Ease(Progress(on, delay, duration));
        if (p >= 1f || Unborn(card, on, delay))
        {
            return;
        }

        if (middle is { } at && card.Revs == 0f)
        {
            card.Pivot = at;
        }

        card.Shift = (card.Shift.X, card.Shift.Y - (DropHeight * (1f - p)));
        card.Scale *= DropSwell + ((1f - DropSwell) * p);
    }

    /// <summary>Lays a sortie's document, whose middle is <paramref name="middle"/>, landing as the unroll does, or at once on a step.
    /// It drops, or with a <paramref name="slide"/> comes in solid from that far right over the whole unroll. A sliding one curves up
    /// from <see cref="SlideLow"/> below, turning, on the unroll's easing.</summary>
    public void DropDocument(BoardLayers document, (float X, float Y) middle, float slide = 0f)
    {
        ArgumentNullException.ThrowIfNull(document);
        var on = Arrival == LogbookArrival.Step ? LogbookArrival.Step : LogbookArrival.Unroll;
        bool step = on == LogbookArrival.Step;
        if (slide <= 0f)
        {
            Drop(document, on, step ? 0d : DocumentDelay, step ? StepDocumentTime : DocumentTime, middle);
            return;
        }

        float rest = 1f - Ease(Progress(on, 0d, step ? StepDocumentTime : UnrollTime), 0.4f, 0f, 0.2f, 1f);
        if (rest > 0f)
        {
            // Across linearly, up by the square of what is left: an arc rising into place.
            document.Shift = (document.Shift.X + (slide * rest), document.Shift.Y + (SlideLow * rest * rest));
            document.Pivot = middle;
            document.Revs = SlideTurn * rest;
        }
    }

    /// <summary>Lands stamp <paramref name="index"/> on <paramref name="card"/>: it shrinks onto the paper and fades in, one
    /// after another, after the unroll or a step.</summary>
    public void Stamp(BoardLayers card, int index)
    {
        ArgumentNullException.ThrowIfNull(card);
        double delay = Arrival == LogbookArrival.Step ? StepStampDelay : StampDelay;
        float p = Ease(Progress(Arrival == LogbookArrival.Step ? LogbookArrival.Step : LogbookArrival.Unroll, delay + (index * StampStagger), StampTime));
        card.Scale = p < 1f ? StampSwell + ((1f - StampSwell) * p) : 1f;
        card.Fade *= p;
    }

    // Whether layers coming in on `on` after `delay` have not started yet, which hides them: nothing hangs over the table
    // waiting its turn.
    private bool Unborn(BoardLayers layers, LogbookArrival on, double delay)
    {
        if (Arrival != on || Since >= delay)
        {
            return false;
        }

        layers.Fade = 0f;
        return true;
    }
}
