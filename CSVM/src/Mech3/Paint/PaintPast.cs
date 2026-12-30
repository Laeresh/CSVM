using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;

namespace CSVM.Mech3.Paint;

/// <summary>What the pieces of one stroke have settled so far, so the next one works out only what it adds. A texel of a face
/// that the eye does not see stays unseen for the whole stroke, as the plane and the view stand still. For one view and one brush.
/// ⚠ The pieces of a stroke run one after the other.</summary>
public sealed class PaintPast
{
    private readonly ConcurrentDictionary<(int Face, int X, int Y), Piece> _pieces = new();
    private readonly ConcurrentDictionary<(int Face, int X, int Y), Sliver> _slivers = new();

    /// <summary>The block of a face whose first texel is at a place.</summary>
    internal Piece Of(int face, int x, int y, int width, int height) => _pieces.GetOrAdd((face, x, y), _ => new Piece(width, height));

    /// <summary>One texel of a face too thin for blocks.</summary>
    internal Sliver Thin(int face, int x, int y) => _slivers.GetOrAdd((face, x, y), _ => new Sliver());

    /// <summary>The strongest amount each texel of a block had, 255 also where none can come.</summary>
    internal sealed class Piece(int width, int height)
    {
        private readonly byte[] _had = new byte[width * height];

        /// <summary>Gets how many texels can still gain.</summary>
        public int Left { get; private set; } = width * height;

        public byte At(int x, int y) => _had[(y * width) + x];

        public void Set(int x, int y, byte amount)
        {
            _had[(y * width) + x] = amount;
            Left -= amount == byte.MaxValue ? 1 : 0;
        }
    }

    /// <summary>The strongest amount the texel had, and the points of the face there that the eye does not see.</summary>
    internal sealed class Sliver
    {
        public byte Had { get; set; }

        public HashSet<Vector3> Hidden { get; } = new();
    }
}
