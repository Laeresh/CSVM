using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Rigs;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>The career's own cargo airship (#589): the generated model <c>cargo_hull</c> flown as a zeppelin. Its record
/// names the model's own nodes, so <c>ZeppelinRuntime</c> drives it as it drives a chapter hull. Every class's model is read,
/// painted and rigged through the same build; the cargo zeppelin adds its read-time rules, logo and fittings.</summary>
internal static class CargoHull
{
    /// <summary>The model's file and the world node its record drives.</summary>
    public const string Node = "cargo_hull";

    /// <summary>The meta on a built hull naming the faction id it is painted as, empty for none.</summary>
    public const string OwnerMeta = "csvm_hull_owner";

    /// <summary>The meta on a built hull naming the mask its paint job asks for (<see cref="PaintJob"/>), empty unpainted.</summary>
    public const string PaintMeta = "csvm_hull_paint";

    /// <summary>The meta on a built hull that lands a boarding plane on its deck (<see cref="DeckPointOf"/>).</summary>
    public const string LandsMeta = "csvm_hull_lands";

    /// <summary>The player's own zeppelin is in service: its crew keeps it better than a pirate's.</summary>
    public const int GangWear = 1;

    // cargo_hull.py's logo material, whose texture is the owner's decal.
    private const string LogoStem = "logo";

    // The gang's livery, which no faction of the table wears.
    private const string GangLivery = "Fortune Hunters";

    // How far under its hook a crane lets a plane go, the least.
    private const float HangDrop = 3f;

    // TUNE by eye. What a gun port's casemate keeps of its baked plate, as dark as the journal's pictures draw every port.
    private static readonly Color CasemateTint = new(0.36f, 0.37f, 0.33f);

    // A skin-only faction's hangar paint pattern, by its livery (hangar_patterns.json's names).
    private static readonly Dictionary<string, string> Patterns = new()
    {
        ["Black Hat"] = "blackhat",
        ["Black Swan"] = "blckswan",
        ["Medusa"] = "medusas",
        ["Broadway Bomber"] = "broadway",
        ["Blake Aviation"] = "blake",
        ["Hughes Aviation"] = "hughes",
        ["Sacred Trust"] = "sactrust",
        ["Studio Security"] = "studio",
        ["Hollywood Knight"] = "hollywd",
        ["British"] = "british",
        ["Russian"] = "cccp",
        ["German"] = "german",
        [GangLivery] = "fortune",
    };

    // TUNE by eye. How a hull looks at each state of wear, factory new first. Dirt and Fade are the shares of its wear map
    // it shows. Loss is how much of the paint that can go has gone.
    private static readonly (float Dirt, float Fade, float Loss)[] Wears = { (0f, 0f, 0f), (0.3f, 0.3f, 0.12f), (0.7f, 0.65f, 0.6f), (1f, 1f, 1f) };

    // The colour the sun bleaches paint toward.
    private static readonly float[] Bleached = { 0.8f, 0.78f, 0.72f };

    // The cranes, in the order the hash of Fittings picks from.
    private static readonly string[] Cranes = { ZeppelinRules.SideCrane, ZeppelinRules.TrapezeCrane, ZeppelinRules.SternCrane };

    // The contract seeds career-cargo-raid flies each fitting on (HullChoiceTests pins them): stern on fins_swept, deck with its stern crane.
    private static readonly Dictionary<string, ulong> RaidSeeds = new() { [ZeppelinRules.SideCrane] = 42, [ZeppelinRules.SternCrane] = 23, [ZeppelinRules.TrapezeCrane] = 49, [Boarding.DeckPart] = 57 };

    // cargo_hull.py's cross tails (TAILS).
    private static readonly string[] Tails = { "fins", "fins_flat", "fins_steep", "fins_long", "fins_swept", "fins_arc" };

    private static SupplyDump.Kit? _kit;
    private static (string Class, string? Owner, string? Mask, int Wear)? _owner;

    /// <summary>The gang's own livery: a pirate gang in the Fortune Hunters' hangar pattern, the Pandora's gang. A save
    /// that names no other livery wears it.</summary>
    public static Faction Gang { get; } = new("gang", "Fortune Hunters", FactionKind.PirateGang, GangLivery, Array.Empty<string>(), Array.Empty<JobType>());

    /// <summary>The hull's class, <c>CSVM/data/zeppelins/cargo_hull.json</c>: its counts and hit points, flown on a
    /// borrowed route's motion.</summary>
    public static ZeppelinClass Class => ZeppelinCatalogue.Shipped.Classes[Node];

    /// <summary>Every fitting a launch or the zeppelin lab may ask for by name: the cranes, then the deck.</summary>
    internal static IReadOnlyList<string> FittingNames { get; } = Cranes.Append(Boarding.DeckPart).ToArray();

    /// <summary>The owner the gang's hull is painted as for livery <paramref name="id"/> (<see cref="Zeppelin.Livery"/>):
    /// that faction of the table, else <see cref="Gang"/>.</summary>
    public static Faction Wearing(string? id) => Factions.Shipped.Of(id) ?? Gang;

    /// <summary><paramref name="faction"/>'s three hull colours (body, dark trim, light trim) and its logo's decal:
    /// its own paint where it has one, else its livery's hangar pattern. Null where neither resolves.</summary>
    public static (PaintColour[] Colours, int Logo)? Livery(Faction faction, HangarPaintTables tables)
    {
        // A pattern's nose decal is the shared roundel, so the tail's is the faction's own where there is one.
        static int Logo(IReadOnlyList<int> decals) => decals.Count > 1 && decals[1] >= 0 ? decals[1] : decals.Count > 0 ? decals[0] : -1;
        if (faction.Paint is { Colors.Count: >= 3 } paint)
            return (paint.Colors.Take(3).Select(c => new PaintColour((byte)c[0], (byte)c[1], (byte)c[2])).ToArray(), Logo(paint.Decals));
        return faction.Livery != null && Patterns.TryGetValue(faction.Livery, out string? name)
            && tables.Patterns.FirstOrDefault(p => p.Name == name) is { Colours.Count: >= 3, Shades.Count: >= 3 } entry
            ? (Enumerable.Range(0, 3).Select(i => tables.Resolve(entry.Colours[i], entry.Shades[i])).ToArray(), Logo(entry.Decals))
            : null;
    }

    /// <summary>Builds the hull under <paramref name="parent"/> and indexes its names, so the zeppelin runtime finds it.
    /// It shows <paramref name="seed"/>'s fittings in <paramref name="owner"/>'s colours. The hull's node is <paramref name="node"/>, the
    /// class's name by default. A shown deck is decoration unless <paramref name="lands"/> asks it to take a boarding plane.
    /// Null where the model's file is missing or does not fit <see cref="Class"/>.</summary>
    public static Node3D? Build(Node3D parent, AnimRuntime world, Faction? owner, TextureArchive? decals = null, ulong seed = 0, string? node = null, string? paint = null, int? wear = null, bool lands = false)
    {
        var logo = LogoOf(owner, decals);
        var (fitting, decked, tail) = Fittings(seed);
        // Its turrets fire the chapter's AA gun, as before it had a class; the class file's calibre is recorded only.
        var hull = Build(Class, parent, world, owner, Shown, HullOf, logo, h => Fit(h, fitting, decked, tail, logo != null), chapterGuns: true, node: node, paint: paint, wear: wear);
        hull?.SetMeta(LandsMeta, lands && decked);
        if (hull != null)
            Log.Info("core", $"career: cargo hull built of {hull.GetChildCount()} named part(s), crane {fitting}, tail {tail}{(decked ? ", decked" : string.Empty)}, seed {seed}");
        return hull;
    }

    /// <summary><paramref name="owner"/>'s logo picture out of the session's decals. Null where it has none.</summary>
    public static Image? LogoOf(Faction? owner, TextureArchive? decals) =>
        owner != null && Livery(owner, HangarPaintTables.Default) is { } livery && decals?.FindByDecalIndex(livery.Logo) is { } decal ? decals.FindImage(decal) : null;

    /// <summary>The logo picture of the gang's hull in <paramref name="sortie"/>, which wears <paramref name="livery"/>: the
    /// gang's own choice, else the livery's. A picture of its own, which the painter may write into.</summary>
    public static Image? LogoOf(Spec.CareerSortieSpec sortie, Faction? livery, TextureArchive? decals) =>
        sortie.ZeppelinPicture is { Length: DecalPixels.Bytes } own ? Image.CreateFromData(DecalPixels.Side, DecalPixels.Side, false, Image.Format.Rgba8, own)
        : sortie.ZeppelinDecal is { } index && decals?.FindByDecalIndex(index) is { } stock ? decals.FindImage(stock)
        : LogoOf(livery, decals);

    /// <summary>Builds <paramref name="cls"/>'s generated model under <paramref name="parent"/> in <paramref name="owner"/>'s colours,
    /// rigged and indexed. A class with read-time rules of its own passes them, its logo picture and its fittings, which run
    /// before the rigging. <paramref name="chapterGuns"/> is <c>ZeppelinRigger.Rig</c>'s. The hull's node is <paramref name="node"/>, the
    /// class's name by default. Its strafe wires stand where the class (drawn per hull, <see cref="Strung"/>) or <paramref name="wires"/> asks, and it wears the paint
    /// job <see cref="PaintJob"/> picks. Null where the model's file is missing or does not fit the class.</summary>
    public static Node3D? Build(ZeppelinClass cls, Node3D parent, AnimRuntime world, Faction? owner,
        Func<string, bool?>? shown = null, Func<string, string?>? hullOf = null, Image? logo = null, Action<Node3D>? fit = null, bool chapterGuns = false,
        string? node = null, bool wires = false, string? paint = null, bool seeded = true, int? wear = null)
    {
        if (Dressed(cls, owner, shown, hullOf, logo, fit, node, wires, paint, seeded, wear) is not { } hull)
            return null;
        if (!ZeppelinRigger.Rig(cls, hull, parent, world, chapterGuns))
        {
            hull.Free();
            return null;
        }

        return hull;
    }

    /// <summary><paramref name="cls"/>'s hull to look at, in <paramref name="owner"/>'s colours with the logo picture
    /// <paramref name="logo"/>, in the first paint layout its kind has. It is not rigged, so it needs no world and nothing on it works.
    /// Null where the model's file is missing.</summary>
    public static Node3D? Stand(ZeppelinClass cls, Faction owner, Image? logo)
    {
        var (fitting, decked, tail) = Fittings(0);
        return cls.Name == Node ? Dressed(cls, owner, Shown, HullOf, logo, h => Fit(h, fitting, decked, tail, logo != null), seeded: false)
            : Dressed(cls, owner, logo: logo, seeded: false);
    }

    // Drops the kept kit, so a suite's stand-in parts are read into the next build and leave with the one after.
    internal static void Forget() => _kit = null;

    /// <summary>The fittings <paramref name="seed"/> gives a hull: one of the three cranes, the landing deck on one
    /// hull in four, and its tail. A decked hull wears the H tail, any other one of the six cross tails. The deck is
    /// decoration unless a launch asks for it: the hull docks on its crane.
    /// The hash is its own, so no other roll moves.</summary>
    internal static (string Crane, bool Deck, string Tail) Fittings(ulong seed)
    {
        ulong dice = (seed + 0x9E3779B97F4A7C15UL) * 0xBF58476D1CE4E5B9UL;
        dice ^= dice >> 31;
        bool deck = (dice >> 8) % 4 == 0;
        string crane = Cranes[(int)(dice % (ulong)Cranes.Length)], tail = deck ? "fins_h" : Tails[(int)((dice >> 16) % (ulong)Tails.Length)];

        // The long tail's upper fin stands in the stern crane's doorway, the one tail that does.
        return (crane, deck, crane == ZeppelinRules.SternCrane && tail == "fins_long" ? "fins_swept" : tail);
    }

    /// <summary>The seed a cargo hull that must show <paramref name="fitting"/> (<see cref="FittingNames"/>) is built on: the first
    /// whose <see cref="Fittings"/> show it, from <paramref name="contract"/>'s seed up. With no contract, as in the zeppelin lab,
    /// it is the seed <c>career-cargo-raid</c> flies the fitting on (<see cref="RaidSeeds"/>). A null or unknown fitting keeps
    /// the contract's seed, 0 with none.</summary>
    internal static ulong SeedOf(string? fitting, ulong? contract = null)
    {
        if (fitting == null)
            return contract ?? 0;
        if (!FittingNames.Contains(fitting))
        {
            Log.Warn("core", $"cargo hull: '{fitting}' is no fitting ({string.Join(", ", FittingNames)}), the hull is built on seed {contract ?? 0}");
            return contract ?? 0;
        }

        ulong at = contract ?? RaidSeeds.GetValueOrDefault(fitting);
        while (Fittings(at) is var f && !(fitting == Boarding.DeckPart ? f.Deck : f.Crane == fitting))
            at++;
        return at;
    }

    /// <summary>How far under its hook point <paramref name="hook"/> of <paramref name="hull"/> a crane lets <paramref name="plane"/>
    /// go: <see cref="HangDrop"/>. A stern crane lets it go under the tail's lower fin (<see cref="FinFloor"/>).</summary>
    internal static float LetGoDepth(Node3D hull, HullHook hook, FlightController plane)
    {
        if (hook.Kind != ZeppelinRules.SternCrane || FinFloor(hull) is not { } floor)
            return HangDrop;

        // The plane flies on along the hull's axis, so a stern crane lets it go under the tail's lower fin.
        float tipUnder = hull.ToLocal(hook.Point.GlobalPosition).Y - Math.Min(floor.Drawn, floor.Solid);
        float top = plane.Collider?.Parts.Max(p => (p.Local * p.Hull.Bounds).End.Y) ?? 0f;
        float hang = ZeppelinHooks.ReleaseDepth(HangDrop, tipUnder, top);
        Log.Info("core", $"career: the stern crane lets go {hang:0.0} m under the hook, under the fin tip {tipUnder:0.0} m down (drawn {floor.Drawn:0.00}, solid {floor.Solid:0.00} in the hull's frame)");
        return hang;
    }

    /// <summary>The deckpoint of <paramref name="hull"/> where it was built to land a plane on its shown deck, else null.</summary>
    internal static Node3D? DeckPointOf(Node3D hull, AnimRuntime world) =>
        hull.GetMeta(LandsMeta, false).AsBool() && hull.FindChild(Boarding.DeckPart, recursive: false, owned: false) is Node3D { Visible: true } ? world.FindNodes(Boarding.DeckPoint, hull).FirstOrDefault() : null;

    /// <summary>The lowest fin tip of the tail <paramref name="hull"/> wears, in its frame: of its drawn meshes and of its
    /// collision hulls apart. Null where it shows no tail.</summary>
    internal static (float Drawn, float Solid)? FinFloor(Node3D hull)
    {
        if (Tails.Append("fins_h").Select(t => hull.FindChild(t, recursive: false, owned: false)).OfType<Node3D>().FirstOrDefault(t => t.Visible) is not { } tail)
            return null;
        var inHull = hull.GlobalTransform.AffineInverse();
        var meshes = tail.FindChildren("*", nameof(MeshInstance3D), true, false).Append(tail).OfType<MeshInstance3D>().Where(m => m.Mesh != null).ToList();
        float Floor(bool solid) => meshes.Where(m => m.GetParent().Name.ToString().StartsWith("pm_collision_", StringComparison.Ordinal) == solid)
            .Select(m => (inHull * m.GlobalTransform * m.Mesh.GetAabb()).Position.Y).DefaultIfEmpty(float.MaxValue).Min();
        return (Floor(false), Floor(true));
    }

    /// <summary>The mask and paint job <paramref name="cls"/>'s hull <paramref name="node"/> wears under <paramref name="owner"/>.
    /// That is the owner's kind's job named <paramref name="paint"/>, else the first listing the owner among its owners.
    /// Else it is drawn from the owner's id and the node, the same on every peer and after a load; unseeded, the kind's first.</summary>
    internal static (string Mask, string? Name) PaintJob(ZeppelinClass cls, Faction owner, string node, string? paint = null, bool seeded = true)
    {
        string kind = KindOf(owner);
        var jobs = cls.PaintJobs.GetValueOrDefault(kind)?.ToList() ?? new List<ZeppelinPaintJob>();
        int named = jobs.FindIndex(j => paint != null && j.Name == paint), owned = jobs.FindIndex(j => j.Owners.Contains(owner.Id));
        int pick = named >= 0 ? named : owned >= 0 ? owned : seeded && jobs.Count > 1 ? CareerDice.For(0, $"paint {owner.Id} {node}").Range(0, 0, jobs.Count - 1) : 0;
        return (pick == 0 ? $"{cls.Name}_mask_{kind}" : $"{cls.Name}_mask_{kind}_{jobs[pick].Name}", jobs.Count > 0 ? jobs[pick].Name : null);
    }

    /// <summary>How worn <paramref name="owner"/>'s hull <paramref name="node"/> is, 0 factory new to 3 run down, drawn the same on
    /// every peer. Navies, security companies and liners keep theirs near new, freighters show service, and pirates neglect theirs.</summary>
    internal static int Wear(ZeppelinClass cls, Faction? owner, string node)
    {
        int least = owner == null ? 0 : KindOf(owner) switch { "pirate" => 2, "corporation" when !cls.Role.Contains("Passenger", StringComparison.Ordinal) => 1, _ => 0 };
        return CareerDice.For(0, $"wear {owner?.Id} {node}").Range(0, least, least + 1);
    }

    /// <summary>Whether a hull of a wired class strings its strafe wires: most military and pirate hulls do, few freighters
    /// and liners. Drawn per owner and hull, as <see cref="Wear"/> is; a hull with no owner always does.</summary>
    internal static bool Strung(ZeppelinClass cls, Faction? owner, string node)
    {
        if (owner == null)
            return true;
        bool armed = KindOf(owner) is "pirate" or "nation" or "security" && !cls.Role.Contains("Passenger", StringComparison.Ordinal);
        return CareerDice.For(0, $"wires {owner.Id} {node}").Unit(0) < (armed ? 0.7 : 0.2);
    }

    /// <summary>The light baked into a hull's corner whose normal rises by <paramref name="up"/>, as the original's Vostok holds it
    /// (C1B). It is full down to 30 degrees under the waist, 175 of 255 at 60 degrees and 71 at the keel.</summary>
    internal static float KeelLight(float up)
    {
        float under = Mathf.RadToDeg(MathF.Asin(Math.Clamp(-up, -1f, 1f)));
        return (under <= 60f ? Mathf.Lerp(255f, 175f, Math.Max(under - 30f, 0f) / 30f) : Mathf.Lerp(175f, 71f, (under - 60f) / 30f)) / 255f;
    }

    // The mask kind an owner wears: a gang the pirate's, a nation or militia the nation's.
    internal static string KindOf(Faction owner) => owner.Kind switch
    {
        FactionKind.PirateGang => "pirate",
        FactionKind.Corporation => "corporation",
        FactionKind.SecurityCompany => "security",
        _ => "nation",
    };

    // The painted hull with its fittings and its cranes stowed, before anything on it works.
    private static Node3D? Dressed(ZeppelinClass cls, Faction? owner, Func<string, bool?>? shown = null, Func<string, string?>? hullOf = null, Image? logo = null,
        Action<Node3D>? fit = null, string? node = null, bool wires = false, string? paint = null, bool seeded = true, int? wear = null)
    {
        int worn = wear ?? Wear(cls, owner, node ?? cls.Name);
        var job = owner == null ? ((string Mask, string? Name)?)null : PaintJob(cls, owner, node ?? cls.Name, paint, seeded);

        // One painted kit is kept: a session flies one hull, and each kit holds a 4K atlas.
        // Its colours too: the paint editor can repaint a faction between two sorties.
        string? wears = owner == null ? null : Livery(owner, HangarPaintTables.Default) is { } livery
            ? $"{owner.Id} {string.Join(' ', livery.Colours)} {livery.Logo}" : owner.Id;
        // The gang may wear a logo off no livery, so the picture itself tells two kits apart.
        wears += logo == null ? null : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(logo.GetData()));
        if (_kit == null || _owner != (cls.Name, wears, job?.Mask, worn))
            (_kit, _owner) = (Own(cls.Name, owner, job, worn, logo, shown ?? (part => ZeppelinRigger.Shown(part)), hullOf ?? ZeppelinRigger.HullOf), (cls.Name, wears, job?.Mask, worn));
        if (_kit?.Template(cls.Name) is not { } template
            || _kit.Scene.BuildSubtree(template, collisionSkip: n => WorldParts.NoCollisionNode(_kit.Gamez, n), applyActive: true) is not { } hull)
        {
            Log.Warn("core", $"zeppelin: no generated '{cls.Name}' to build, the hull is not built");
            return null;
        }

        hull.Name = node ?? cls.Name;
        hull.SetMeta(OwnerMeta, owner?.Id ?? string.Empty);
        hull.SetMeta(PaintMeta, job?.Mask ?? string.Empty);
        // The world indexes a node by its source name, so a hull under another node carries that name too.
        if (node != null)
            hull.SetMeta(BuiltNode.NameMeta, node);
        GeneratedModels.HideHullsOf(hull);

        // A logo panel with no picture would draw its missing texture.
        if (logo == null)
        {
            foreach (var panel in hull.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("logo_", StringComparison.Ordinal)))
                AnimRuntime.SetSubtreeActive(panel, false);
        }

        fit?.Invoke(hull);

        // A hidden subtree's colliders are disabled (WorldCollision), so unasked wires neither draw nor stop a plane.
        bool strung = wires || (cls.Wires && Strung(cls, owner, node ?? cls.Name));
        if (hull.FindChild(ZeppelinRigger.WiresPart, recursive: false, owned: false) is Node3D cables)
            AnimRuntime.SetSubtreeActive(cables, strung);
        else if (strung)
            Log.Info("core", $"zeppelin: {cls.Name}'s model has no wires, none are strung");

        // Stowed before the rigging, so the stand-ins range from the hull's box with its cranes in.
        ModelAnimations.Attach(hull, cls.Name);
        ZeppelinHooks.Stow(hull);
        return hull;
    }

    // The cargo zeppelin's own fittings on its built hull: the seed's crane, deck and tail, and the logo panels.
    private static void Fit(Node3D hull, string fitting, bool decked, string tail, bool logo)
    {
        Node3D? Part(string name) => hull.FindChild(name, recursive: false, owned: false) as Node3D;
        void Show(string name, bool on)
        {
            if (Part(name) is { } part)
                AnimRuntime.SetSubtreeActive(part, on);
        }

        // The seed's fittings: one crane, and the deck with the H tail that leaves its approach clear.
        foreach (string other in Tails.Append("fins_h"))
            Show(other, other == tail);
        foreach (string part in new[] { Boarding.DeckPart, "mid_deck" })
            Show(part, decked);

        // The owner's logo on both flanks and both faces of the tail the hull wears.
        foreach (string panel in new[] { "logo_r", "logo_l", "logo_fin_r", "logo_fin_l", "logo_finh_r", "logo_finh_l" })
            Show(panel, logo && (!panel.Contains("fin", StringComparison.Ordinal) || panel.Contains("finh", StringComparison.Ordinal) == decked));

        // A flank's logo lies on the middle gas bag's canvas, so it hangs under that canvas and burns with it.
        foreach (string panel in new[] { "logo_r", "logo_l" })
        {
            if (Part(panel) is { } flank && Part("envelope2")?.FindChild("body", recursive: false, owned: false) is Node3D canvas)
                AnimRuntime.Reparent(flank, canvas);
        }

        // A crane's hoist is a part of its own beside the crane, so it hides with it.
        foreach (string other in Cranes)
        {
            Show("crane_" + other, other == fitting);
            Show("crane_" + other + "_hoist", other == fitting);
        }
    }

    // The fittings a seed may not show are built switched off for a later swap.
    private static bool? Shown(string part) =>
        part is not (Boarding.DeckPart or "mid_deck" or "crane_trapeze" or "crane_stern") && !part.StartsWith("fins_", StringComparison.Ordinal) && ZeppelinRigger.Shown(part);

    // The deck's island has a hull of its own beside the deck's.
    private static string? HullOf(string part) => part == Boarding.DeckPart ? "col_deck_island" : ZeppelinRigger.HullOf(part);

    // One of the hull's atlases under its owner's colours and its wear, tinted on the CPU as the texture loads, a row to a
    // thread. Each channel of its paint job's mask takes one colour; the wear map's are dirt, lost paint and fading.
    private static Image Painted(string stem, Image atlas, Faction? owner, string? mask, int wear = 0, string? paint = null, IReadOnlyDictionary<int, float[]>? fixedColours = null)
    {
        Image? weightsImage = null;
        var livery = owner == null ? null : Livery(owner, HangarPaintTables.Default);
        if (owner != null && mask != null)
        {
            string first = $"{stem}_mask_{KindOf(owner)}";
            weightsImage = GeneratedModels.Picture(mask);
            if (weightsImage == null && mask.StartsWith(first + "_", StringComparison.Ordinal))
            {
                Log.Warn("core", $"zeppelin: no mask {mask}, {stem} wears {first}");
                (weightsImage, mask) = (GeneratedModels.Picture(first), first);
            }

            if (livery == null || weightsImage == null)
                Log.Warn("core", $"zeppelin: no livery for {owner.Id}'s {stem}, it flies unpainted");
        }

        var (dirt, fade, loss) = Wears[wear];
        var wearImage = wear > 0 ? GeneratedModels.Picture(stem + "_wear") : null;
        if (wear > 0 && wearImage == null)
            Log.Warn("core", $"zeppelin: no wear map for {stem}, it flies as new");
        byte[]? weights = livery != null && weightsImage != null ? Pixels(weightsImage, atlas) : null, worn = wearImage != null ? Pixels(wearImage, atlas) : null;
        if (weights == null && worn == null)
            return atlas;
        atlas.Convert(Image.Format.Rgb8);
        byte[] pixels = atlas.GetData();
        var colours = livery?.Colours.Select((c, k) => fixedColours?.GetValueOrDefault(k + 1) ?? new[] { c.R / 255f, c.G / 255f, c.B / 255f }).ToArray() ?? Array.Empty<float[]>();
        int row = atlas.GetWidth() * 3;
        System.Threading.Tasks.Parallel.For(0, atlas.GetHeight(), y =>
        {
            for (int i = y * row; i < (y + 1) * row; i += 3)
            {
                float kept = 1f, pale = 0f, clean = 1f;
                if (worn != null)
                {
                    kept = 1f - (0.8f * Math.Clamp(((worn[i + 1] / 255f) - (1f - loss)) / 0.06f, 0f, 1f));
                    (clean, pale) = (1f - (dirt * worn[i] / 255f), fade * worn[i + 2] / 255f);
                }

                for (int c = 0; c < 3; c++)
                {
                    // Each mask channel pulls the texel from white toward its colour by its share, and the canvas multiplies
                    // through. The shares add, so where a filtered edge splits a texel between two colours no white shows.
                    float tint = 1f;
                    for (int k = 0; weights != null && k < 3; k++)
                        tint += (colours[k][c] + ((Bleached[c] - colours[k][c]) * pale) - 1f) * kept * weights[i + k] / 255f;
                    pixels[i + c] = (byte)((pixels[i + c] * clean * Math.Max(tint, 0f)) + 0.5f);
                }
            }
        });

        if (paint != null)
            Log.Info("core", $"zeppelin: {stem} painted as {owner!.Id}, layout {mask![(stem.Length + 6)..]}, paint {paint}, wear {wear}, colours {string.Join(" ", livery?.Colours.Select(c => $"{c.R},{c.G},{c.B}") ?? Array.Empty<string>())}, logo {livery?.Logo}");
        return Image.CreateFromData(atlas.GetWidth(), atlas.GetHeight(), false, Image.Format.Rgb8, pixels);
    }

    private static byte[] Pixels(Image picture, Image atlas)
    {
        picture.Convert(Image.Format.Rgb8);
        if (picture.GetSize() != atlas.GetSize())
            picture.Resize(atlas.GetWidth(), atlas.GetHeight());
        return picture.GetData();
    }

    // The hull's atlas under its canvas lines, a brightness over each texel in a file of its own.
    private static Image Lined(string model, Image atlas)
    {
        if (GeneratedModels.Picture(model + "_lines") is not { } lines)
        {
            Log.Warn("core", $"zeppelin: no canvas lines for {model}, its canvas is plain");
            return atlas;
        }

        atlas.Convert(Image.Format.Rgb8);
        lines.Convert(Image.Format.L8);
        if (lines.GetSize() != atlas.GetSize())
            lines.Resize(atlas.GetWidth(), atlas.GetHeight());
        byte[] pixels = atlas.GetData(), shade = lines.GetData();
        int width = atlas.GetWidth();
        System.Threading.Tasks.Parallel.For(0, atlas.GetHeight(), y =>
        {
            for (int i = y * width; i < (y + 1) * width; i++)
            {
                for (int c = 0; c < 3; c++)
                    pixels[(i * 3) + c] = (byte)(pixels[(i * 3) + c] * shade[i] / 255);
            }
        });
        return Image.CreateFromData(width, atlas.GetHeight(), false, Image.Format.Rgb8, pixels);
    }

    // Bakes KeelLight into every corner of the hull's skin and its fixed parts, as the original's hulls carry it. A fin's
    // underside keeps the 114 of 255 the Vostok's has. An engine or a turret keeps none, since it may turn. A gun port's
    // casemate takes CasemateTint, its lit lining left as baked, so a gun run out still reads against it.
    private static void Shade(GameZ gamez, string model)
    {
        var worn = new HashSet<int>(Enumerable.Range(0, gamez.Materials.Count)
            .Where(i => gamez.Materials[i].TextureName is { } name && (name == GeneratedModels.TextureOf(model) + ".tif" || name == GeneratedModels.TextureOf(model + "_near") + ".tif")));
        foreach (var node in gamez.Nodes.Where(n => n.MeshIndex >= 0))
        {
            var mesh = gamez.Meshes[node.MeshIndex];
            float least = node.Name.StartsWith("fins", StringComparison.Ordinal) ? 114f / 255f : 0f;
            bool casemate = node.Name.EndsWith("_case", StringComparison.Ordinal);
            var tint = casemate ? CasemateTint : Colors.White;
            foreach (var poly in mesh.Polygons.Where(p => p.NormalIndices != null && (casemate ? !Lining(mesh, p) : worn.Contains(p.MaterialIndex))))
            {
                poly.VertexColors = new List<Color>(poly.NormalIndices!.Count);
                foreach (int n in poly.NormalIndices)
                {
                    float light = Math.Max(KeelLight(mesh.Normals[n].Y), least);
                    poly.VertexColors.Add(new Color(light * tint.R, light * tint.G, light * tint.B));
                }
            }
        }
    }

    // A face of a port's lining or frame, under 4 m high on a casemate 8.4 m high.
    private static bool Lining(GameZMesh mesh, GameZPolygon poly)
    {
        var heights = poly.VertexIndices.Select(i => mesh.Vertices[i].Y).ToList();
        return heights.Max() - heights.Min() is > 0.1f and < 4f;
    }

    private static SupplyDump.Kit? Own(string model, Faction? owner, (string Mask, string? Name)? job, int wear, Image? logo, Func<string, bool?> shown, Func<string, string?> hullOf)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez);
        if (builder.AddNamed(model, model, shown, hullOf, ZeppelinRigger.ParentOf) is not { } root)
            return null;
        Shade(gamez, model);
        var textures = new TextureArchive(TextureSet.Empty);
        int loaded = GeneratedModels.AddTextures(textures, builder.Stems.Where(s => s != LogoStem), (stem, image) =>
        {
            if (stem == model)
                image = Lined(model, image);
            if (stem == model || stem == model + "_near")
                return Painted(stem, image, owner, stem + job?.Mask[model.Length..], wear, stem == model && owner != null ? job?.Name ?? KindOf(owner) : null,
                    owner == null ? null : ZeppelinCatalogue.Shipped.Classes.GetValueOrDefault(model)?.PaintJobs.GetValueOrDefault(KindOf(owner))?.FirstOrDefault(j => j.Name == job?.Name)?.Colours);
            // The placed parts' atlas wears the owner's paint on its plates as the hull's fittings do.
            return (stem == model + "_fit" || stem == GeneratedModels.PartsKit + "_fit") && owner != null ? Painted(stem, image, owner, stem + "_mask") : image;
        });
        if (logo != null)
        {
            // The panels' v runs up and a picture's rows run down. A decal is 64 pixels, so it is drawn up smoothly.
            logo.FlipY();
            logo.Resize(256, 256, Image.Interpolation.Cubic);
            GeneratedModels.AddPicture(textures, LogoStem, logo);
        }

        Log.Info("core", $"zeppelin: {model} model read, {loaded} of {builder.Stems.Count} textures in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");
        var node = gamez.Nodes[root];
        return new SupplyDump.Kit(gamez, new SceneBuilder(gamez, textures, fullbright: true, generateCollision: true, cullBackfaces: true), _ => node);
    }
}
