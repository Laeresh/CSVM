using System;
using System.IO;
using CSVM.Session.Career;
using CSVM.UI.Menu.Original;
using Godot;

namespace CSVM.Testing;

/// <summary>The pictures of the player's own people (<see cref="PersonPhotos"/>), from a pack in the run's scratch folder.</summary>
internal static class PersonPhotoSuites
{
    [Suite("career-person-photo",
        "a people pack's pictures come out at the photo's size: a wide one keeps its middle and a tall one its top, both on white paper and toned to the "
        + "brown print from its darkest ink to its lightest, one that keeps its colours stays as it was, a see-through ground prints as paper, "
        + "and a hand of the career's own has no picture")]
    internal static void PersonPhoto(TestContext ctx)
    {
        string root = Directory.CreateDirectory(Path.Combine(ctx.ScratchDir, "person-photo-" + Guid.NewGuid().ToString("N"))).FullName;
        const int W = PersonPhotos.Width, H = PersonPhotos.Height;

        // Red outside what the crop keeps, which is dark over light.
        Image Framed(int width, int height, int left)
        {
            var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
            image.Fill(Colors.Red);
            image.FillRect(new Rect2I(left, 0, W, H / 2), Colors.Black);
            image.FillRect(new Rect2I(left, H / 2, W, H - (H / 2)), Colors.White);
            return image;
        }

        Framed(3 * W, H, W).SavePng(Path.Combine(root, "wide.png"));
        Framed(W, 3 * H, 0).SaveJpg(Path.Combine(root, "tall.jpg"), 1f);
        var clear = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
        clear.FillRect(new Rect2I(0, 0, W, H / 2), Colors.Blue);
        clear.SavePng(Path.Combine(root, "clear.png"));
        File.WriteAllText(Path.Combine(root, "people.json"), """
            [{ "name": "Wide", "job": "Pilot", "image": "wide.png" }, { "name": "Tall", "job": "Pilot", "image": "tall.jpg" },
             { "name": "Clear", "job": "Pilot", "image": "clear.png", "keepColours": true }]
            """);

        var before = ModPeople.Current;
        ModPeople.Current = ModPeople.Open(root);
        try
        {
            static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 0.06f;
            void Shows(string id, Color top, Color foot)
            {
                var photo = PersonPhotos.Of(id);
                bool sized = photo != null && photo.GetWidth() == W && photo.GetHeight() == H;
                ctx.Check(sized, $"{id}: the picture comes out at {W}x{H}");
                if (sized)
                {
                    const int In = PersonPhotos.Edge + 4;
                    ctx.Check(Near(photo!.GetPixel(0, H / 2), PersonPhotos.Paper) && Near(photo.GetPixel(W / 2, H - 1), PersonPhotos.Paper), $"{id}: the paper shows round the picture");
                    var corners = new[] { photo.GetPixel(In, In), photo.GetPixel(W - 1 - In, In), photo.GetPixel(In, H - 1 - In), photo.GetPixel(W - 1 - In, H - 1 - In) };
                    ctx.Check(Near(corners[0], top) && Near(corners[1], top) && Near(corners[2], foot) && Near(corners[3], foot),
                        $"{id}: {top.ToHtml(false)} over {foot.ToHtml(false)} to every corner, read {string.Join(" ", Array.ConvertAll(corners, c => c.ToHtml(false)))}");
                }
            }

            Color ink = new("100a08"), paper = new("faf8f0");
            Shows("Wide", ink, paper);
            Shows("Tall", ink, paper);
            Shows("Clear", Colors.Blue, Colors.White);
            ctx.Check(ReferenceEquals(PersonPhotos.Of("Wide"), PersonPhotos.Of("wide")), $"a picture is read once");
            ctx.Check(PersonPhotos.Of("Nobody") == null && PersonPhotos.Of(null) == null, $"an unknown person and a rolled hand have none");
        }
        finally
        {
            ModPeople.Current = before;
        }
    }

    [Suite("career-captain-photo",
        "the player's own picture of their captain packs into the save's bytes and prints from them as a people pack's picture does, pixel for pixel, "
        + "after its file is gone, every shipped pilot photo has its art, and a captain without a picture prints nothing")]
    internal static void CaptainPhoto(TestContext ctx)
    {
        string root = Directory.CreateDirectory(Path.Combine(ctx.ScratchDir, "captain-photo-" + Guid.NewGuid().ToString("N"))).FullName;
        string path = Path.Combine(root, "me.png");
        var ramp = Image.CreateEmpty(800, 600, false, Image.Format.Rgb8);
        for (int x = 0; x < 800; x += 8)
        {
            ramp.FillRect(new Rect2I(x, 0, 8, 600), Color.FromHsv(x / 800f, 0.6f, 0.2f + (x / 1000f)));
        }

        ramp.SavePng(path);
        var captain = new OwnCaptain("Edna", "Bandit", "Iverson", CaptainPronoun.She) { Picture = PersonPhotos.Packed(path) };
        var straight = PersonPhotos.Print(Image.LoadFromFile(path), keepColours: false);
        File.Delete(path);
        var print = PersonPhotos.OfCaptain(captain);
        ctx.Check(print != null && print.GetData().AsSpan().SequenceEqual(straight.GetData()), $"the packed picture ({captain.Picture?.Length ?? 0} bytes) prints as the file did");
        ctx.Check(PersonPhotos.OfCaptain(captain with { Picture = null }) == null, $"a captain without a picture prints none");

        var files = CrewFiles.Shipped;
        foreach (bool woman in new[] { false, true })
        {
            foreach (string stem in files.PilotPhotos(woman))
            {
                ctx.Check(files.PhotoPath(stem) is { } art && Godot.FileAccess.FileExists(art), $"{stem} has its art");
            }
        }
    }
}
