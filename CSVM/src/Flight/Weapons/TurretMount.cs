namespace CSVM.Flight.Weapons;

/// <summary>One entry of a vehicle def's <c>turrets</c> block (docs/formats/turrets.md): which <c>ai.zrd</c>
/// gunner row drives which turret-rig subtree. The row is <see cref="Title"/>, a <c>MSG_TUR_*</c> key, and the
/// subtree <see cref="Node"/>, <c>kestrel_turret1</c> say. The block is keyed by VIEWPOINT: <c>firstp</c> is the
/// cockpit-view rig (player defs only) and <c>thirdp</c> the external one. The titles' <c>_G1</c>/<c>_G3</c>
/// suffixes select it.</summary>
public sealed class TurretMount
{
    public string Title = "";
    public string Node = "";
    public bool FirstPerson;
}
