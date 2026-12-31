using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using CSVM.UI.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>Every plane of the open job from above, side by side in the job's colours and decals. A click on one raises
/// <see cref="Picked"/>. The pictures come one a frame. Each is a <see cref="PaintPlates"/>, so another colour shows at once and
/// draws no plane again.</summary>
internal sealed partial class PaintOverview : PanelContainer
{
    private const string Id = "overview";

    // A picture's width to its height. TUNE.
    private const float Shape = 1.15f;

    private static readonly byte[] White = { 255, 255, 255 };

    private readonly GameData _data;
    private readonly string _dataRoot;
    private readonly GridContainer _grid = new();
    private readonly Dictionary<string, Tile> _tiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly byte[][] _colours = { White, White, White };
    private PaintPlaneShots? _shots;
    private PaintJob? _job;
    private PaintJobs _jobs = PaintJobs.Current;

    public PaintOverview(GameData data, string dataRoot)
    {
        (_data, _dataRoot) = (data, dataRoot);
        AddChild(_grid);
        _grid.Resized += Arrange;
    }

    /// <summary>Raised with the model node of the plane that was clicked.</summary>
    public event Action<string>? Picked;

    /// <summary>Gets or sets a value indicating whether the open plane was painted since <see cref="Show"/>.</summary>
    public bool Stale { get; set; }

    /// <summary>Gets how many pictures are still to come.</summary>
    internal int Owed => _tiles.Values.Count(t => !t.Drawn);

    internal IReadOnlyDictionary<string, Tile> Tiles => _tiles;

    /// <summary>Shows <paramref name="planes"/> of <paramref name="job"/>, a <see cref="PaintSession.Snapshot"/>. One whose paint is the same
    /// as at the last call keeps its picture.</summary>
    public void Show(PaintJob job, IReadOnlyList<(string Node, string Name)> planes)
    {
        (_job, _jobs, Stale) = (job, PaintJobs.Over(new Dictionary<string, PaintJob> { [Id] = job }, PaintJobs.Current.Pattern), false);
        foreach (string gone in _tiles.Keys.Except(planes.Select(p => p.Node), StringComparer.OrdinalIgnoreCase).ToList())
        {
            _tiles[gone].Button.Free();
            _tiles.Remove(gone);
        }

        int[] decals = job.Decals ?? PaintPlaneView.NoDecals;
        foreach (var ((node, name), at) in planes.Select((p, i) => (p, i)))
        {
            if (!_tiles.TryGetValue(node, out var tile))
            {
                _grid.AddChild((_tiles[node] = tile = new Tile(name, () => Picked?.Invoke(node))).Button);
            }

            _grid.MoveChild(tile.Button, at);

            // A plane of a snapshot is replaced and never changed, so the same one has the same paint.
            tile.Drawn &= ReferenceEquals(tile.Part, job.Planes[node]) && tile.Decals.AsSpan().SequenceEqual(decals);
            (tile.Part, tile.Decals) = (job.Planes[node], decals);
        }

        for (int slot = 0; slot < _colours.Length; slot++)
        {
            Colour(slot, job.Colors[slot]);
        }

        Arrange();
    }

    /// <summary>Puts one of the three colours on every plane.</summary>
    public void Colour(int slot, byte[] rgb)
    {
        _colours[slot] = rgb;
        foreach (var tile in _tiles.Values)
        {
            tile.Layers[slot].Modulate = Color.Color8(rgb[0], rgb[1], rgb[2]);
        }
    }

    /// <summary>One frame: draws the next picture that is owed.</summary>
    public void Step()
    {
        if (_job == null || _tiles.FirstOrDefault(t => !t.Value.Drawn) is not { Value: { } tile, Key: { } node })
        {
            return;
        }

        if (_shots == null)
        {
            AddChild(_shots = new PaintPlaneShots(_data, _dataRoot, Dressed, HangarPreviewSide.Top));
        }

        if (!_shots.Warmed())
        {
            return;
        }

        // The room is none until the grid is laid out.
        var size = tile.Picture.Size is { X: > 16f, Y: > 16f } room ? (Vector2I)room : new Vector2I(PaintPagePictures.Wide, PaintPagePictures.High);
        tile.Drawn = true;
        if (_shots.Plates(node, size) is { } plates)
        {
            tile.Show(plates, size);
        }
    }

    /// <summary>Lets go of the stage the pictures were drawn on. The pictures stay.</summary>
    public void Rest()
    {
        _shots?.Free();
        _shots = null;
    }

    /// <summary>The columns in which <paramref name="count"/> pictures come out largest in <paramref name="room"/>.</summary>
    internal static int Columns(int count, Vector2 room) => Enumerable.Range(1, Math.Max(1, count))
        .MaxBy(across => MathF.Min(room.X / across / Shape, room.Y / ((count + across - 1) / across)));

    private void Arrange() => _grid.Columns = Columns(_tiles.Count, _grid.Size);

    private PaintScheme Dressed(string plane, int[][] colours) =>
        _jobs.Wear(PaintPlaneView.Fortune(_job!, Array.ConvertAll(colours, c => Array.ConvertAll(c, v => (byte)v))), Id, plane);

    /// <summary>One plane: a button with its name and its picture, a mask for each colour under a plate.</summary>
    internal sealed class Tile
    {
        private readonly TextureRect _plate = Layer();

        public Tile(string name, Action press)
        {
            Button = PaintLook.Press(string.Empty, press);
            (Button.SizeFlagsHorizontal, Button.SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            Button.AddChild(column.Filled());
            Picture = new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
            column.AddChild(Picture);
            column.AddChild(new Label { Text = name, HorizontalAlignment = HorizontalAlignment.Center });
            foreach (var layer in Layers.Append(_plate))
            {
                Picture.AddChild(layer.Filled());
            }
        }

        public Button Button { get; }

        /// <summary>Gets the room the picture has.</summary>
        public Control Picture { get; }

        /// <summary>Gets the three colours' masks.</summary>
        public TextureRect[] Layers { get; } = { Layer(), Layer(), Layer() };

        public PaintJobPlane? Part { get; set; }

        public int[] Decals { get; set; } = Array.Empty<int>();

        public bool Drawn { get; set; }

        public void Show(byte[][] plates, Vector2I size)
        {
            _plate.Texture = TextureUpload.Create(size.X, size.Y, Image.Format.Rgba8, plates[0]);
            foreach (var (mask, layer) in plates.Skip(1).Zip(Layers))
            {
                // White, for the layer's own colour to tint.
                byte[] tint = new byte[size.X * size.Y * 2];
                for (int i = 0; i < size.X * size.Y; i++)
                {
                    (tint[i * 2], tint[(i * 2) + 1]) = (255, mask[(i * 4) + 3]);
                }

                layer.Texture = TextureUpload.Create(size.X, size.Y, Image.Format.La8, tint);
            }
        }

        private static TextureRect Layer() => new() { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
    }
}
