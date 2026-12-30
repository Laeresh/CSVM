using System;
using System.IO;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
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
        var print = PersonPhotos.OfCaptain(captain.Picture);
        ctx.Check(print != null && print.GetData().AsSpan().SequenceEqual(straight.GetData()), $"the packed picture ({captain.Picture?.Length ?? 0} bytes) prints as the file did");
        ctx.Check(PersonPhotos.OfCaptain(null) == null, $"a captain without a picture prints none");

        var files = CrewFiles.Shipped;
        foreach (bool woman in new[] { false, true })
        {
            foreach (string stem in files.PilotPhotos(woman))
            {
                ctx.Check(files.PhotoPath(stem) is { } art && Godot.FileAccess.FileExists(art), $"{stem} has its art");
            }
        }
    }

    [Suite("career-captain-page",
        "with pictures of the player's own in the captains' folder the captain page opens on the first, its arrows go on to the next and then to the "
        + "shipped photos. In the newspaper's own type a press on each sentence opens its question, and the longest article there is keeps three quarters of its size on both papers. START writes the picture into the save, where it stays when its file is gone, through an edit too")]
    internal static void CaptainPage(TestContext ctx)
    {
        MenuSuiteHost.RequireLayout(ctx);
        var layout = OriginalAvailability.Load(ctx.DataRoot, out string? why);
        ctx.Check(layout != null, $"the install's layout passes the availability check ({why ?? "ok"})");
        if (layout == null)
        {
            return;
        }

        string root = Directory.CreateDirectory(Path.Combine(ctx.ScratchDir, "captain-page-" + Guid.NewGuid().ToString("N"))).FullName;
        string folder = Directory.CreateDirectory(Path.Combine(root, "Captains")).FullName;
        foreach (var (name, colour) in new[] { ("b-first.png", Colors.Black), ("c-second.png", Colors.White) })
        {
            var image = Image.CreateEmpty(200, 300, false, Image.Format.Rgb8);
            image.Fill(colour);
            image.SavePng(Path.Combine(folder, name));
        }

        var before = CaptainPictures.Folder;
        CaptainPictures.Folder = folder;
        try
        {
            var store = new CareerStore(Path.Combine(root, "Careers"));
            var shell = new OriginalShell(layout, new FreeFlightFeature(), new PlayerSetupFeature(), _ => null, dataRoot: ctx.DataRoot, data: ctx.Data,
                career: new CareerFeature(() => store, newSeed: () => 7));
            void Press(string key)
            {
                ((IOriginalScreenHost)shell).FocusKey(key);
                shell.Step(new MenuCommands { Accept = true });
            }

            string Shown() => shell.Compose().Overlays.SelectMany(o => o.Pictures).Select(p => p.Art)
                .Where(a => a.Library == BoardArtLibrary.Held || a.Name.Contains("crew_photos", StringComparison.Ordinal)).Select(a => Path.GetFileName(a.Name)).SingleOrDefault() ?? "none";

            Press(OriginalShell.CareerKey);
            Press(CareerRosterShelf.BlankKey);
            shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
            shell.Step(new MenuCommands { Accept = true });
            ctx.Check(shell.Screen == OriginalScreen.CareerCaptain && Shown() == "b-first.png", $"the page opens on the player's first picture ({shell.Screen}, {Shown()})");
            Press(CareerCaptainPage.PhotoOnKey);
            ctx.Check(Shown() == "c-second.png", $"then the second ({Shown()})");
            Press(CareerCaptainPage.PhotoOnKey);
            ctx.Check(Shown() == "pilot_man_01.jpg.bin", $"then the first shipped photo ({Shown()})");
            Press(CareerCaptainPage.PhotoBackKey);
            for (int i = 0; i < 5; i++)
            {
                Press(CareerCaptainPage.AnswerPrefix + "0");
            }

            for (int i = 0; i < CaptainStory.OwnPoints; i++)
            {
                Press(CareerCaptainPage.StatUpPrefix + "2");
            }

            Sentences(ctx, shell, Press);
            Press(CareerCaptainPage.StartKey);
            Directory.Delete(folder, recursive: true);
            var captain = store.Load("Rusty Gulls")?.OwnCaptain;
            ctx.Check(captain is { Photo: null } && PersonPhotos.OfCaptain(captain.Picture) is { } print && print.GetPixel(PersonPhotos.Width / 2, PersonPhotos.Height / 2).R > 0.9f,
                $"START wrote the second picture into the save ({captain?.Picture?.Length ?? 0} bytes, photo {captain?.Photo ?? "none"})");

            Press(OriginalLogbookScreen.TabKey(3));
            Press(CareerCrewSpread.MemberRowPrefix + "0");
            ctx.Check(Shown() == "captain", $"the captain's file shows it ({Shown()})");
            Press(CareerCrewSpread.EditKey);
            Press(CareerCaptainPage.PhotoOnKey);
            ctx.Check(shell.Screen == OriginalScreen.CareerCaptain && Shown() == "pilot_man_01.jpg.bin", $"EDIT opens the page on it, ahead of the shipped photos ({shell.Screen}, {Shown()})");
            Press(CareerCaptainPage.PhotoBackKey);
            Press(CareerCaptainPage.StartKey);
            var edited = store.Load("Rusty Gulls")?.OwnCaptain;
            ctx.Check(shell.Screen == OriginalScreen.CareerCrew && edited?.Picture != null && captain?.Picture != null && edited.Picture.AsSpan().SequenceEqual(captain.Picture),
                $"DONE keeps the picture whose file is gone ({shell.Screen}, {edited?.Picture?.Length ?? 0} bytes)");
        }
        finally
        {
            CaptainPictures.Folder = before;
        }
    }

    // The article's sentences where the renderer draws them, at a Deck's window and a desktop's.
    private static void Sentences(TestContext ctx, OriginalShell shell, Action<string> press)
    {
        var view = new ComposedBoardView();
        try
        {
            foreach (var (width, height) in new[] { (1280f, 800f), (1920f, 1080f) })
            {
                var fit = BoardFit.For(width, height, BoardFit.WideWidth);
                BoardNote Drawn(BoardNote note)
                {
                    var font = view.Installed(note.Face!.Value) ?? view.GetThemeDefaultFont();
                    var fitted = ComposedBoardView.Fitted(fit, font, note);
                    fitted.Light(ComposedBoardView.Measure(fit, font, fitted));
                    return fitted;
                }

                Drawn(shell.Compose().Overlays.SelectMany(o => o.Notes).Single());
                var rows = shell.Rows.Where(r => r.Key.StartsWith(CareerCaptainPage.SentencePrefix, StringComparison.Ordinal)).ToList();
                bool apart = rows.Zip(rows.Skip(1)).All(p => p.First.Height > 10f && p.First.Y + p.First.Height <= p.Second.Y);
                ctx.Check(rows.Count == 5 && apart, $"{width}x{height}: the {rows.Count} sentences stand one under another ({string.Join(", ", rows.Select(r => $"{r.Y:0}+{r.Height:0}"))})");
                for (int i = 0; i < rows.Count; i++)
                {
                    press(rows[i].Key);
                    string asked = CaptainStory.Shipped.Ask((CaptainQuestion)i);
                    ctx.Check(shell.Compose().Overlays.SelectMany(o => o.Lines).Any(l => l.Text == asked), $"a press on sentence {i + 1} opens \"{asked}\"");
                }

                // The longest of everything the player types and picks, on the captain page's paper and on the lower one over the log.
                static string Wide(int letters) => string.Concat(Enumerable.Repeat("Wom ", letters)).Substring(0, letters - 1) + "m";
                var longest = Enum.GetValues<StartingPosition>().Select(p => CaptainStory.Shipped.Print(
                    new OwnCaptain(new string('m', OwnCaptain.MaxFirst), new string('m', OwnCaptain.MaxCall), new string('m', OwnCaptain.MaxLast), CaptainPronoun.They)
                    {
                        Answers = Enum.GetValues<CaptainQuestion>().ToDictionary(q => q, q => CaptainStory.Shipped.Answers(q).MaxBy(a => a.Print.Length)!.Key),
                        Words = Wide(OwnCaptain.MaxWords),
                    },
                    Wide(CareerFeature.NameLimit), CareerOptions.Default with { Position = p })).MaxBy(a => a.Text.Length)!;
                foreach (float paper in new[] { 548f, 482f })
                {
                    var note = CareerNewspaper.Print(0f, 0f, paper, 0f, longest, "x", null).Notes.Single();
                    var fitted = Drawn(note);
                    ctx.Check(fitted.Size >= note.Size * 0.75f, $"{width}x{height}: the longest article ({longest.Text.Length} letters) draws at {fitted.Size:0.0} of {note.Size:0.0} on a paper {paper:0} high");
                }
            }
        }
        finally
        {
            view.Free();
        }
    }
}
