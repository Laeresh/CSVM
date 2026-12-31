using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>The timber trestles that carry the town road over the river, where a descent (<see cref="GeneratedDescents"/>) fords
/// it. Each is bays of <see cref="SetPieceKit.Trestle"/>, level over the water and ramped down to the bank at both ends. The road's
/// own picture ends where its deck meets the ground.</summary>
public static class GeneratedTrestles
{
    // The deck's height over the water, and the metres it stays level past the water's edge.
    private const float OverWater = 4f, PastWater = 8f;

    /// <summary>The trestles of a solved grid, one for each descent the town road crosses the river on.</summary>
    internal static List<Trestle> Lay(GeneratedWorld.Grid g)
    {
        const float Q = GeneratedWorld.MeshMetres;
        var laid = new List<Trestle>();
        foreach (var way in g.Descents)
        {
            var start = way.Corner(0);
            var along = way.AlongZ ? Vector2.Down : Vector2.Right;
            int last = way.Level.Length - 1;
            bool Town(float s) => (int)(s / Q) is var k && (way.AlongZ ? g.TownRoadAt(way.Edge, way.From + k, -1, 0) : g.TownRoadAt(way.From + k, way.Edge, 0, -1)) == GeneratedWorld.TownWay.Road;
            var wet = Enumerable.Range(0, (int)(last * Q)).Select(s => (Along: (float)s, Water: g.Lines?.WaterAt((start + (along * s)).X, (start + (along * s)).Y)))
                .Where(w => w.Water != null).ToList();
            if (wet.Count == 0 || !wet.TrueForAll(w => Town(w.Along)))
                continue;
            float deck = wet.Max(w => w.Water!.Value) + OverWater;
            // The drawn ground runs straight between the mesh's corners.
            float Depth(float s) => Math.Clamp(s / Q, 0f, last - 0.001f) is var q ? deck - Mathf.Lerp(way.Level[(int)q], way.Level[(int)q + 1], q % 1f) : 0f;
            var pieces = SetPieceKit.Trestle(wet[0].Along - PastWater, wet[^1].Along + PastWater, Depth);
            var level = pieces.Where(p => p.Model == "trestle_bay").Select(p => p.Along).ToList();
            float from = level.Min() - (0.5f * SetPieceKit.TrestleBay), to = level.Max() + (0.5f * SetPieceKit.TrestleBay);
            // Out along each ramp to where it runs into the ground.
            float Foot(float end, int down) => end + (down * Enumerable.Range(0, 1000).Select(k => 0.25f * k)
                .First(s => Depth(end + (down * s)) <= s * SetPieceKit.TrestleDrop / SetPieceKit.TrestleBay));
            laid.Add(new Trestle(start, along, Foot(from, -1), Foot(to, 1), deck, pieces));
        }
        return laid;
    }

    /// <summary>One trestle: its road's line from <paramref name="Start"/>, the metres along it where its deck meets the ground, its
    /// level deck's height and its pieces.</summary>
    internal sealed record Trestle(Vector2 Start, Vector2 Along, float From, float To, float Deck, IReadOnlyList<SetPieceKit.Piece> Pieces)
    {
        /// <summary>The middle of its deck.</summary>
        internal Vector2 Middle => Start + (Along * (0.5f * (From + To)));

        /// <summary>Half its length between the two feet.</summary>
        internal float Half => 0.5f * (To - From);

        /// <summary>Its pieces stood in the world.</summary>
        internal IEnumerable<GeneratedWorld.PlacedObject> Models() => Pieces.Select(p => Start + (Along * p.Along) is var at
            ? new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(at.X, Deck + p.Y, at.Y), (Along.Y > 0f ? 90f : 0f) + p.Heading, 8f, Origin: true)
            : default!);

        /// <summary>Metres from the middle of its deck along its line, whichever way.</summary>
        internal float OffMiddle(Vector2 p) => MathF.Abs((p - Middle).Dot(Along));

        /// <summary>Whether a quad side with its middle at <paramref name="p"/> lies along its line and reaches it.</summary>
        internal bool Carries(Vector2 p) => MathF.Abs((p - Middle).Cross(Along)) < 1f && OffMiddle(p) < Half + (0.5f * GeneratedWorld.MeshMetres);
    }
}
