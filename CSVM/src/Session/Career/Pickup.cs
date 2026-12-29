using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.InstantAction;
using CSVM.Session.Roster;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A rescue's pickup plane, which <see cref="CareerDirector"/> composes as <c>director.Pickup</c>. It spawns inert on the gang's
/// team. Once the site is reached it comes in as a puppet of <see cref="PathFollower"/>, the generator take-off run's law. It lands
/// on the spec's <see cref="MissionSpec.Pickup"/> run and stops for <see cref="CareerTunes.RescueWaitSeconds"/>. Then it takes off
/// and its pilot holds a course away. <see cref="Left"/> meets the rescue's primary and <see cref="Lost"/> loses it. The run's
/// screen and path are static and engine-free (<see cref="HeadingFor"/>, <see cref="PathOver"/>).
/// </summary>
internal sealed class Pickup
{
    /// <summary>How many headings round the compass a site's run is tried on, each a whole degree so a measured file holds it exactly.</summary>
    internal const int RunHeadings = 24;

    // How far over the take-off handoff the pilot climbs away, metres.
    private const float ClimbAway = 150f;

    // Metres between ground samples along a run.
    private const float SampleStep = 10f;

    private readonly CareerDirector _director;
    private readonly Func<float> _elapsed;
    private readonly Action<string> _post;
    private PathFollower? _run;
    private float? _reachedAt;
    private float _waited;
    private bool _landed;
    private bool _away;

    /// <summary>The pickup of <paramref name="director"/>'s rescue, timed on <paramref name="elapsed"/>, posting to the HUD through <paramref name="post"/>.</summary>
    internal Pickup(CareerDirector director, Func<float> elapsed, Action<string> post)
    {
        _director = director;
        _elapsed = elapsed;
        _post = post;
    }

    /// <summary>The pickup's aircraft, null before the spawn, on every job but a rescue, and where the built ground holds no path.
    /// The rescue suite sets one of another airframe.</summary>
    internal FlightController? Aircraft { get; set; }

    /// <summary>Whether the pickup has landed and stands stopped on the site's ground.</summary>
    internal bool Waiting => _run is { Frozen: true };

    /// <summary>Whether the pickup has flown <see cref="SortieTunes.RescueLeave"/> clear of the site after taking off.</summary>
    internal bool Left { get; private set; }

    /// <summary>Whether the pickup was shot down before the sortie ended.</summary>
    internal bool Lost { get; private set; }

    /// <summary>Whether no pickup can come: its plane did not spawn, or the built ground holds no path. The rescue then fails.</summary>
    internal bool Stranded { get; private set; }

    /// <summary>The path the pickup's wheels follow (<see cref="PathOver"/> on the built ground). Null until called in.</summary>
    internal IReadOnlyList<Vector3>? Path { get; private set; }

    /// <summary>The ground-plane direction of <paramref name="headingDeg"/>, the convention of <see cref="AiPilot.HeadingDegOf"/>.</summary>
    internal static Vector3 DirOf(float headingDeg) =>
        new(-Mathf.Sin(Mathf.DegToRad(headingDeg)), 0f, -Mathf.Cos(Mathf.DegToRad(headingDeg)));

    /// <summary>The pickup's path onto <paramref name="site"/> along <paramref name="headingDeg"/> over <paramref name="ground"/>.
    /// It runs from the approach's start to the flare, touchdown and stop, the rollout centred on the site, then the take-off
    /// run's end. The start is raised until its leg clears each sample by <see cref="SortieTunes.RescueClearance"/>, tapering to
    /// none at the flare. Null where a sample is off the world.</summary>
    internal static Vector3[]? PathOver(Vector3 site, float headingDeg, IGroundProbe ground, CareerTunes tunes)
    {
        var dir = DirOf(headingDeg);
        var touch = site - (dir * (tunes.Sortie.RescueRollout / 2f));
        var stop = site + (dir * (tunes.Sortie.RescueRollout / 2f));
        if (ground.Sample(touch.X, touch.Z) is not { } down || ground.Sample(stop.X, stop.Z) is not { } end)
        {
            return null;
        }

        // The line from s to the flare's f clears g at fraction t by c(1-t) when s >= c + (g-ft)/(1-t).
        float flareY = down.Height + tunes.Sortie.RescueFlareHeight;
        float startY = down.Height + tunes.Sortie.RescueApproachHeight;
        float leg = tunes.Sortie.RescueApproach - tunes.Sortie.RescueFlare;
        for (float d = 0f; d < leg; d += SampleStep)
        {
            var p = touch - (dir * (tunes.Sortie.RescueApproach - d));
            if (ground.Sample(p.X, p.Z) is not { } g)
            {
                return null;
            }

            float t = d / leg;
            startY = Math.Max(startY, tunes.Sortie.RescueClearance + ((g.Height - (flareY * t)) / (1f - t)));
        }

        return new[]
        {
            (touch - (dir * tunes.Sortie.RescueApproach)) with { Y = startY },
            (touch - (dir * tunes.Sortie.RescueFlare)) with { Y = flareY },
            touch with { Y = down.Height },
            stop with { Y = end.Height },
            (stop + (dir * PathFollower.FinalLegOvershoot)) with { Y = end.Height },
        };
    }

    /// <summary>Whether <paramref name="path"/> (<see cref="PathOver"/>) is a run <paramref name="ground"/> holds. The start lies
    /// within <see cref="SortieTunes.RescueApproachCeiling"/> of touchdown. The flare leg's ground stays under it, and the rollout's
    /// is land within <see cref="SortieTunes.RescueRunRise"/>. Both are clear of nodes by <see cref="SortieTunes.RescueRunClear"/>.
    /// The take-off run's ground rises no faster than <see cref="SortieTunes.RescueClimbOut"/>.</summary>
    internal static bool Fits(IReadOnlyList<Vector3> path, IGroundProbe ground, CareerTunes tunes)
    {
        var (flare, touch, stop, end) = (path[1], path[2], path[3], path[4]);
        if (path[0].Y - touch.Y > tunes.Sortie.RescueApproachCeiling)
        {
            return false;
        }

        bool Clear(Vector3 p) => !ground.Occupied(p.X, p.Z, tunes.Sortie.RescueRunClear);
        float low = touch.Y, high = touch.Y;
        foreach (var p in Samples(flare, touch))
        {
            if (ground.Sample(p.X, p.Z) is not { } g || g.Height > p.Y || !Clear(p))
            {
                return false;
            }
        }

        foreach (var p in Samples(touch, stop).Append(stop))
        {
            if (ground.Sample(p.X, p.Z) is not { Water: false } g || !Clear(p))
            {
                return false;
            }

            (low, high) = (Math.Min(low, g.Height), Math.Max(high, g.Height));
        }

        return high - low <= tunes.Sortie.RescueRunRise
            && Samples(stop, end).All(p => ground.Sample(p.X, p.Z) is { } g
                && g.Height <= stop.Y + tunes.Sortie.RescueRunRise + (tunes.Sortie.RescueClimbOut * new Vector2(p.X - stop.X, p.Z - stop.Z).Length()));
    }

    /// <summary>The heading, degrees, of the run <paramref name="ground"/> holds at <paramref name="site"/> whose approach starts
    /// lowest, the first of <see cref="RunHeadings"/> on a tie. Null where none <see cref="Fits"/>.</summary>
    internal static float? HeadingFor(Vector3 site, IGroundProbe ground, CareerTunes tunes)
    {
        float? best = null;
        float lowest = float.MaxValue;
        for (int i = 0; i < RunHeadings; i++)
        {
            float heading = 360f * i / RunHeadings;
            if (PathOver(site, heading, ground, tunes) is { } path && path[0].Y < lowest && Fits(path, ground, tunes))
            {
                (best, lowest) = (heading, path[0].Y);
            }
        }

        return best;
    }

    /// <summary>Spawns the pickup inert where its approach begins, on the gang's team. Called after the opposition, so the
    /// spawn order stays the same on every machine of a co-op sortie.</summary>
    internal void Spawn(InstantActionDirector.ActorBuildInputs inputs)
    {
        if (_director.Contract.Job != JobType.Rescue || _director.Mission.Pickup is not { } site)
        {
            return;
        }

        var tunes = _director.Tunes;
        var dir = DirOf(site.HeadingDeg);
        var at = site.Position - (dir * (tunes.Sortie.RescueApproach + (tunes.Sortie.RescueRollout / 2f)));
        var pilot = AiPilot.HoldingCourse(at, at + dir);
        Aircraft = inputs.Spawn(new AiSpawn(StockAirframes.Node(tunes.Sortie.RescuePickupAirframe), at, at + dir, pilot, null, AimAssist.PlayerTeam,
            Inert: true, ShippedSkins: true, AttackRating: 3, PilotName: "Pickup"));
        if (Aircraft == null)
        {
            Log.Warn("core", $"career: the pickup did not spawn, no pickup comes");
            Stranded = true;
            return;
        }

        Aircraft.Downed += (_, _) =>
        {
            // A guest's director decides nothing; its host's ending word ends the sortie.
            if (!_director.Replicated && _director.Ending == null && !Left)
            {
                Lost = true;
                Log.Info("core", $"career: the pickup is shot down after {_elapsed():0.0} s");
            }
        };
        Log.Info("core", $"career: the pickup, a {StockAirframes.Node(tunes.Sortie.RescuePickupAirframe)}, waits inert out from the site at ({site.Position.X:0},{site.Position.Z:0}), heading {site.HeadingDeg:0}");
    }

    /// <summary>One step. The pickup is called in once the site is <paramref name="reached"/> and the delay has run. It is then
    /// driven down its path, held for the wait and released at the run's end. Once away it has left at the leave distance.
    /// Another machine's copy is flown by its owner's samples, so it is never driven here.</summary>
    internal void Step(float dt, bool reached)
    {
        if (Aircraft is not { } plane || Left || Lost || plane.RemoteOwned)
        {
            return;
        }

        var tunes = _director.Tunes;
        if (_run == null)
        {
            _reachedAt ??= reached ? _elapsed() : null;
            if (_reachedAt is { } at && _elapsed() - at >= tunes.Sortie.RescuePickupDelay)
            {
                CallIn(plane);
            }

            return;
        }

        if (_away)
        {
            var off = plane.WorldPosition - _director.Mission.Waypoints[0];
            if (new Vector2(off.X, off.Z).Length() >= tunes.Sortie.RescueLeave)
            {
                Left = true;
                Log.Info("core", $"career: the pickup leaves the area after {_elapsed():0.0} s");
            }

            return;
        }

        // Legs 1 and 2 are the approach and the flare, leg 3 the rollout.
        _run.LegSpeed = _run.Leg <= 2 ? tunes.Sortie.RescueApproachSpeed : PathFollower.TaxiSpeed;
        _run.Step(dt);
        if (!_landed && _run.OnFinalLeg)
        {
            // The leg into the stop is done, so the run's last leg, the take-off, waits out the pickup's time on the ground.
            _landed = true;
            _run.Frozen = true;
            _post(Lines.Text("career_flight.the_pickup_touched_down"));
            Log.Info("core", $"career: the pickup lands after {_elapsed():0.0} s");
        }
        else if (_run.Frozen && (_waited += dt) >= tunes.RescueWaitSeconds)
        {
            _run.Frozen = false;
            _post(Lines.Text("career_flight.the_pickup_is_taking"));
        }

        if (_run.Following)
        {
            plane.PlaceHeld(_run.Position, _run.Position + _run.DrawnNose);
            return;
        }

        plane.ReleaseHeld(_run.HandoffVelocity, PathFollower.HandoffThrottle);
        if (plane.Pilot is { } pilot)
        {
            pilot.TargetHeadingDeg = _director.Mission.Pickup!.Value.HeadingDeg;
            pilot.TargetAltitude = _run.Position.Y + ClimbAway;
            if (pilot.Gunner is { } gunner)
            {
                // It flies the rescued pilot home and fights nobody on the way.
                gunner.AutoTarget = false;
                gunner.Target = null;
            }
        }

        _away = true;
        Log.Info("core", $"career: the pickup takes off at {_run.Speed:0.#} m/s after {_elapsed():0.0} s");
    }

    // Points every SampleStep from a toward b, b itself excluded, each at the straight line's height.
    private static IEnumerable<Vector3> Samples(Vector3 a, Vector3 b)
    {
        float length = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        for (float d = 0f; d < length; d += SampleStep)
        {
            yield return a.Lerp(b, d / length);
        }
    }

    // The path over the built ground the spec's site was screened on. A world built without a probe, or whose ground leaves the
    // run, gets no pickup: it never lands at a flying height.
    private void CallIn(FlightController plane)
    {
        var tunes = _director.Tunes;
        var site = _director.Mission.Pickup!.Value;
        Path = _director.Site.Ground is { } ground ? PathOver(site.Position, site.HeadingDeg, ground, tunes) : null;
        if (Path == null)
        {
            Log.Warn("core", $"career: the built world holds no pickup path at ({site.Position.X:0},{site.Position.Z:0}), no pickup comes");
            Aircraft = null;
            Stranded = true;
            return;
        }

        // ⚠ Lift the driven points alone. Path is the ground's, which Fits screened.
        var lift = Vector3.Up * (plane.Collider?.Depth ?? 0f);
        var points = Path.Select(p => p + lift).ToList();
        _run = new PathFollower(points, points[0], Mathf.DegToRad(site.HeadingDeg)) { Frozen = false };
        plane.Activate(points[0], points[0] + _run.DrawnNose);
        plane.Held = true;
        plane.PlaceHeld(points[0], points[0] + _run.DrawnNose);
        _post(Lines.Text("career_flight.the_pickup_is_coming"));
        Log.Info("core", $"career: the pickup comes in after {_elapsed():0.0} s from {Path[0].Y - Path[2].Y:0} m over touchdown at {Path[2].Y:0} m, stop at {Path[3].Y:0} m, its origin {lift.Y:0.00} m over its wheels");
    }
}
