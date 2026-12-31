using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A whole faction recoloured in the paint editor without a stroke, over a paint folder in the run's scratch.</summary>
internal static class PaintRecolourSuites
{
    private const string Suite = "paint-recolour";
    private const string Nation = "british";
    private const string Gang = "black-hat";
    private const string OtherClass = "scimitar";
    private const int British = 3;

    [Suite(Suite,
        "All Planes makes a job for every plane that has the picked pattern, and added again in Fortune it covers the rest. The nose, tail and "
        + "wing decals are picked from the fifty stock ones or none, show on the plane and are saved. The All Planes view shows each "
        + "plane from above with the colours and decals alone beside it, takes a colour at once and a decal by drawing again, and opens the plane that is clicked. "
        + "The zeppelin stands in the job's colours and logo, laid out for the picked faction's kind, for every class picked. The view and the dialogs fit 1024x768 in every language")]
    internal static void Recolour(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterTextures("C1"), $"C1 textures");
        string root = Path.Combine(ctx.ScratchDir, Suite), folder = PaintJobs.FolderIn(root), language = Lines.Language;
        GameFileCopy.TryDelete(root);
        var was = PaintJobs.Current;
        PaintJobs.Current = PaintJobs.Open(folder, PatternLibrary.Load(RofFiles.For(ctx.DataRoot)).Skin);
        PaintEditor? editor = null;
        PaintEditor Open(string aid)
        {
            editor?.Free();
            editor = new PaintEditor(ctx.Data, ctx.DataRoot, folder, Path.Combine(root, "recovery"), null, aid, () => { });
            ctx.Host.AddChild(editor);
            editor.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            editor.Size = new Vector2(1024, 768);
            return editor;
        }

        try
        {
            CheckPlanes(ctx, Open(":new"));
            CheckDecals(ctx, editor!, folder);
            CheckOverview(ctx, editor!);
            CheckZeppelin(ctx, editor!);
            foreach (string each in new[] { "en", "de", "ja" })
            {
                Lines.Use(each);
                foreach (string aid in new[] { ":decal:", ":zeppelin:", ":all:" })
                {
                    var open = Open(aid + "Navy");
                    open.Bench.Layers.Texture.ButtonPressed = true;
                    var needs = open.Bench.GetParent().GetParent<Control>().GetCombinedMinimumSize();
                    ctx.Check(needs.X <= 1024 && needs.Y <= 768 && open.Dialog is null or { Size: { X: <= 1024, Y: <= 736 } } && open.Dialog == null == (aid == ":all:"),
                        $"{aid} fits 1024x768 in {each} (window {needs}, dialog {open.Dialog?.Size})");
                }
            }
        }
        finally
        {
            editor?.Free();
            Lines.Use(language);
            PaintJobs.Current = was;
        }
    }

    private static void CheckPlanes(TestContext ctx, PaintEditor editor)
    {
        var name = Under<LineEdit>(editor.Dialog!)[0];
        name.Text = "Navy";
        name.EmitSignal(LineEdit.SignalName.TextChanged, "Navy");
        var lists = Under<OptionButton>(editor.Dialog!);
        var (planes, patterns) = (lists[1], lists[2]);
        ctx.Check(planes.GetItemText(planes.ItemCount - 1) == Lines.Text("paint.all_planes") && planes.Selected != planes.ItemCount - 1, $"All Planes stands last and is not picked by itself");
        int devastator = patterns.ItemCount;
        Pick(planes, planes.ItemCount - 1);
        ctx.Check(patterns.ItemCount == HangarPaintTables.PatternCount + 1 && devastator < patterns.ItemCount, $"it offers every pattern and Blank ({patterns.ItemCount}, one plane {devastator})");
        Pick(patterns, patterns.GetItemIndex(British));
        Press(editor.Dialog!.GetOkButton());
        var all = ModPlanes.Current.Nodes.ToList();
        var british = all.Where(n => HangarPaintTables.Default.Available(British, ModPlanes.Current.AirframeOf(n) ?? 0)).ToList();
        var job = editor.Session!.Job;
        ctx.Check(british.Count > 1 && british.Count < all.Count && job.Planes.Keys.ToHashSet().SetEquals(british) && job.Planes.Values.All(p => p.Base == "BRITISH" && p.Skins.Count == 0),
            $"the job covers the {british.Count} planes that have the pattern ({string.Join(", ", job.Planes.Keys)})");

        var add = Under<Button>(editor).First(b => b.Text == Lines.Text("paint.add_plane"));
        Press(add);
        lists = Under<OptionButton>(editor.Dialog!);
        Pick(lists[0], lists[0].ItemCount - 1);
        Pick(lists[1], lists[1].GetItemIndex(CustomPlaneDef.StockPattern));
        Press(editor.Dialog!.GetOkButton());
        ctx.Check(job.Planes.Count == all.Count && add.Disabled && british.All(n => job.Planes[n].Base == "BRITISH") && !british.Contains(editor.Session.Plane!),
            $"Fortune on All Planes covers the other {all.Count - british.Count}, opens one of them ({editor.Session.Plane}) and leaves the first ones alone");
    }

    private static void CheckDecals(TestContext ctx, PaintEditor editor, string folder)
    {
        var buttons = editor.Bench.Layers.DecalButtons;
        ctx.Check(editor.Session!.Job.Decals is { Length: 3 } && buttons.All(b => b.Icon != null), $"the job starts with the pattern's decals ({string.Join(", ", editor.Session.Job.Decals ?? new int[0])})");
        ctx.Check(editor.Save() && !editor.Session.Unsaved, $"saved before the picks");
        var before = buttons[1].Icon;
        foreach (var (slot, item) in new[] { (1, 14), (0, 0) })
        {
            Press(buttons[slot]);
            var list = Under<ItemList>(editor.Dialog!)[0];
            ctx.Check(list.ItemCount == HangarPaintTables.DecalCount + 1 && list.IsSelected(editor.Session.Job.Decals![slot] + 1), $"slot {slot} offers none and the {list.ItemCount - 1} stock decals, opening on its own");
            list.Select(item);
            Press(editor.Dialog!.GetOkButton());
        }

        ctx.Check(editor.Session is { Unsaved: true, Job.Decals: [-1, 13, _] } && buttons[1].Icon != before && buttons[0] is { Icon: null } none && none.Text == Lines.Text("paint.none"),
            $"the picks are unsaved work and stand on the buttons ({string.Join(", ", editor.Session.Job.Decals!)})");
        var worn = editor.Bench.Plane.Stage!.Livery!();
        ctx.Check(worn is { TailDecal: 13, CustomDecals: [{ Length: DecalPixels.Bytes }, null, null] }, $"the plane wears them, and nothing where there is none");
        ctx.Check(editor.Save() && PaintJobFile.Load(Path.Combine(folder, "Navy")).Decals is [-1, 13, _], $"and the file has them");
    }

    private static void CheckOverview(TestContext ctx, PaintEditor editor)
    {
        var (bench, view, layers) = (editor.Bench, editor.Bench.Overview, editor.Bench.Layers);
        var all = Under<Button>(editor).First(b => b.ToggleMode && b.Text == Lines.Text("paint.all_planes"));
        int Draw()
        {
            int steps = 0;
            for (; view.Owed > 0 && steps < 100; steps++)
            {
                editor.Step(0);
            }

            return steps;
        }

        ctx.Check(!view.Visible && bench.Paints, $"a job opens on one plane");
        all.ButtonPressed = true;
        var job = editor.Session!.Job;
        ctx.Check(view.IsVisibleInTree() && !bench.Paints && !bench.Plane.Visible && !bench.Tools.IsVisibleInTree() && !layers.Surface.IsVisibleInTree()
            && layers.ColourButtons[0].IsVisibleInTree() && layers.DecalButtons[0].IsVisibleInTree(), $"All Planes takes the plane's place and leaves the colours and the decals");
        ctx.Check(view.Tiles.Keys.ToHashSet().SetEquals(job.Planes.Keys) && view.Owed == job.Planes.Count, $"it owes a picture of each of the {view.Tiles.Count} planes");
        int steps = Draw();
        ctx.Check(view.Owed == 0 && steps >= view.Tiles.Count, $"they come one a frame ({steps} frames)");
        if (DisplayServer.GetName() == SuiteRender.Headless)
        {
            ctx.Note($"headless draws no pictures");
        }
        else
        {
            ctx.Check(view.Tiles.Values.All(t => t.Layers.All(l => l.Texture != null)) && view.Tiles.Values.Select(t => Shown(t.Layers[0])).Min() > 0.03, $"each shows a plane, its first colour on at least {view.Tiles.Values.Select(t => Shown(t.Layers[0])).Min():P0} of the picture");
        }

        var tile = view.Tiles.Values.First();
        var was = layers.ColourButtons[0].Color;
        layers.ColourButtons[0].EmitSignal(ColorPickerButton.SignalName.ColorChanged, Colors.Lime);
        ctx.Check(view.Tiles.Values.All(t => t.Layers[0].Modulate == Colors.Lime) && view.Owed == 0 && editor.Session.Job.Colors[0][1] == was.G8, $"a colour being picked shows on every plane at once and is not the job's yet");
        all.ButtonPressed = false;
        all.ButtonPressed = true;
        ctx.Check(view.Owed == 0 && tile.Layers[0].Modulate == was, $"shown again it has the job's colour and its pictures still");
        Press(layers.DecalButtons[2]);
        Under<ItemList>(editor.Dialog!)[0].Select(3);
        Press(editor.Dialog!.GetOkButton());
        ctx.Check(view.Visible && view.Owed == job.Planes.Count && job.Decals![2] == 2, $"another decal owes every picture again");
        Draw();
        string other = job.Planes.Keys.First(n => n != editor.Session.Plane);
        Press(view.Tiles[other].Button);
        ctx.Check(!view.Visible && !all.ButtonPressed && bench.Paints && bench.Plane.Visible && layers.Surface.IsVisibleInTree() && editor.Session.Plane == other, $"a click opens the plane to paint on ({other})");
        ctx.Check(PaintOverview.Columns(1, new Vector2(800, 600)) == 1 && PaintOverview.Columns(2, new Vector2(800, 400)) == 2 && PaintOverview.Columns(11, new Vector2(1040, 650)) == 4, $"the columns give the largest pictures");
        ctx.Check(editor.Save(), $"saved after it");
    }

    // The share of a picture a colour lies on.
    private static double Shown(TextureRect layer)
    {
        var image = layer.Texture.GetImage();
        byte[] texels = image.GetData();
        return Enumerable.Range(0, texels.Length / 2).Count(i => texels[(i * 2) + 1] > 64) / (texels.Length / 2.0);
    }

    private static void CheckZeppelin(TestContext ctx, PaintEditor editor)
    {
        editor.Session!.SetColour(0, new byte[] { 12, 34, 56 });
        var open = Under<Button>(editor).First(b => b.Text == Lines.Text("paint.zeppelin"));
        Press(open);
        var form = Under<PaintHullForm>(editor.Dialog!)[0];
        var factions = Factions.Shipped.All.Where(f => f.Kind != FactionKind.Broker).ToList();
        ctx.Check(form.Faction.ItemCount == factions.Count, $"it offers the {form.Faction.ItemCount} factions that fly");
        string Shown() => $"{form.Hull?.Name} of {form.Hull?.GetMeta(CargoHull.OwnerMeta)}, {form.Hull?.GetMeta(CargoHull.PaintMeta)}";
        foreach (var (faction, kind) in new[] { (Nation, "nation"), (Gang, "pirate") })
        {
            Pick(form.Faction, factions.FindIndex(f => f.Id == faction));
            ctx.Check(form.Hull is { } hull && hull.GetMeta(CargoHull.OwnerMeta).AsString() == faction && hull.GetMeta(CargoHull.PaintMeta).AsString() == $"{CargoHull.Node}_mask_{kind}"
                && hull.FindChild("logo_fin_r", recursive: false, owned: false) is Node3D { Visible: true }, $"{Shown()}, with its logo");
        }

        Pick(form.Class, Enumerable.Range(0, form.Class.ItemCount).First(i => form.Class.GetItemText(i).ToLowerInvariant() == OtherClass));
        ctx.Check(form.Hull?.Name == OtherClass && Under<Node3D>(form.View).Count(n => n.HasMeta(CargoHull.OwnerMeta)) == 1, $"another class stands in its place ({Shown()})");
        Press(editor.Dialog!.GetOkButton());
        Press(open);
        form = Under<PaintHullForm>(editor.Dialog!)[0];
        ctx.Check(factions[form.Faction.Selected].Id == Gang && form.Hull?.Name == OtherClass, $"opened again, it shows the last one picked ({Shown()})");
        Press(editor.Dialog!.GetOkButton());
        ctx.Check(editor.Save(), $"and the job is saved");
    }

    private static List<T> Under<T>(Node node)
        where T : Node => node.FindChildren("*", recursive: true, owned: false).OfType<T>().ToList();

    private static void Press(Button button) => button.EmitSignal(BaseButton.SignalName.Pressed);

    // A choice made in code raises nothing, so the signal a click sends goes with it.
    private static void Pick(OptionButton list, int at)
    {
        list.Selected = at;
        list.EmitSignal(OptionButton.SignalName.ItemSelected, at);
    }
}
