namespace CSVM.Flight.Hangar;

/// <summary>The five special planes the campaign awards, as builds: the original's template table and
/// the paint its rows share.</summary>
public static class AwardPlanes
{
    // The gun-slot dropdown's explicit empty row, one past the last calibre, as the record stores
    // it (docs/formats/paint.md).
    private const int EmptyGun = 5;

    // One award's build, in the 204-byte record's own field order (docs/formats/paint.md, "Saved
    // custom planes"). First come the airframe, the engine and the two wing hardpoint counts. The four
    // armour zones as dropdown rows and the twin-mount bit field follow. The four gun ids close it,
    // with 5 for an empty slot.
    private static readonly int[][] Templates =
    {
        new[] { 0, 1, 1, 1, 3, 3, 3, 3, 1, 0, 5, 5, 5 },
        new[] { 2, 1, 4, 4, 8, 7, 5, 5, 3, 2, 2, 0, 0 },
        new[] { 3, 4, 1, 1, 4, 4, 4, 4, 3, 1, 0, 5, 5 },
        new[] { 7, 1, 2, 1, 5, 5, 4, 4, 3, 4, 0, 5, 5 },
        new[] { 10, 1, 4, 4, 6, 6, 6, 6, 3, 4, 2, 5, 5 },
    };

    // The paint the five templates share, byte for byte: pattern, the three swatch rows, their
    // shade variants, and the nose, tail and wing decals.
    private static readonly int[] Paint = { 4, 1, 26, 26, 8, 0, 9, 40, 8, 7 };

    /// <summary>The build a granted award flies, or null for an airframe the table does not award. It
    /// comes from the original's special-plane template array at <c>0x0061a9b8</c>, 204-byte records
    /// matched on airframe id. <c>FUN_00405f00</c> copies the class-2 record whole into the profile's
    /// new plane slot before naming it. A fresh def per call, so a caller may name and store it.
    /// The Blue Streak's engine 4 is the nitrous tier a stock Bloodhawk never has.</summary>
    public static CustomPlaneDef? Build(int airframe)
    {
        foreach (var row in Templates)
        {
            if (row[0] != airframe)
            {
                continue;
            }

            var def = new CustomPlaneDef
            {
                Airframe = row[0],
                Engine = row[1],
                LeftHardpoints = row[2],
                RightHardpoints = row[3],
                ArmourNose = row[4],
                ArmourTail = row[5],
                ArmourLeftWing = row[6],
                ArmourRightWing = row[7],
                PaintPattern = Paint[0],
                NoseDecal = Paint[7],
                TailDecal = Paint[8],
                WingDecal = Paint[9],
            };
            for (int slot = 0; slot < HangarPaintTables.Slots; slot++)
            {
                def.PaintColours[slot] = Paint[1 + slot];
                def.PaintShades[slot] = Paint[4 + slot];
            }

            for (int slot = 0; slot < def.Guns.Length; slot++)
            {
                int id = row[9 + slot];
                def.Guns[slot] = new GunChoice(id == EmptyGun ? null : id, (row[8] & (1 << slot)) != 0);
            }

            return def;
        }

        return null;
    }
}
