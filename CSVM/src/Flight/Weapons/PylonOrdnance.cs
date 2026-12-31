using System.Collections.Generic;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>Hangs <paramref name="copy"/>, the stereo copy of a pylon's <paramref name="store"/>, in the stereo
/// interior at <paramref name="pylon"/>'s pose. False, with nothing hung, when the interior cannot carry it.</summary>
public delegate bool StereoStoreHanger(Node3D copy, Node3D pylon, Node3D store);

/// <summary>
/// The ordnance hanging under a plane's wings: one <c>FLYOUT MODEL</c> body instanced at each
/// loaded pylon and hidden the moment that pylon runs dry. The body is the round's own prototype
/// from <see cref="ProjectilePool.BuildPylonBody"/> in its <c>RESET_STATE</c> pose, hung at the
/// pylon marker. Its root shows only while the pylon is armed. Built once at
/// session setup, it rides the plane and is freed with it.
/// ⚠ One model per pylon, never one per <c>CLUSTER_SIZE</c> round, the original shows a single
/// rocket per hardpoint. No plane model carries ordnance mesh (pylons are all <c>model_index -1</c>
/// markers), so there is no double-up to guard against.</summary>
public sealed class PylonOrdnance
{
    private readonly List<Mount> _mounts;
    private int _hidesLogged;

    private PylonOrdnance(List<Mount> mounts) => _mounts = mounts;

    /// <summary>The number of pylons currently showing a mounted model, for the setup breadcrumb.</summary>
    public int Count => _mounts.Count;

    /// <summary>Instances one ordnance body per loaded pylon and parents it to that pylon marker,
    /// nose-forward at the mount. Null when nothing could be mounted: no projectile pool, no world
    /// scene, or no prototype root in this chapter's gamez, where the round flies streak-only. With
    /// <paramref name="hangCopy"/> set, a stereo seat's, each body also gets a stereo copy, which it
    /// hangs in the interior.</summary>
    public static PylonOrdnance? Build(Loadout loadout, ProjectilePool? pool, bool infiniteAmmo,
        StereoStoreHanger? hangCopy = null)
    {
        if (pool == null)
        {
            return null;
        }
        var mounts = new List<Mount>();
        foreach (var hp in loadout.Hardpoints)
        {
            var model = pool.BuildPylonBody(hp.Weapon);
            if (model == null)
            {
                continue;   // chapter lacks the prototype (or the ordnance carries no FLYOUT MODEL)
            }
            model.Name = $"ordnance{hp.Index}";
            hp.Pylon.AddChild(model);
            // Identity in the pylon's frame: the body's nose (local -Z) rides the pylon's -Z, which
            // is the direction a human's round leaves along. An AI's round leaves along its clamped
            // mount aim instead, and the original does not slew its mounted body either.
            model.Transform = Transform3D.Identity;
            bool shown = hp.Armed(infiniteAmmo);
            model.Visible = shown;
            // The copy draws steady, and the interior covers it wherever they overlap, as the flat pass
            // does: the interior is not the airframe scaled. The pylon, the launch point, stays put.
            Node3D? copy = null;
            if (hangCopy != null && pool.BuildPylonBody(hp.Weapon, stereo: true) is { } built)
            {
                built.Name = $"stereo_ordnance{hp.Index}";
                built.Visible = shown;
                if (hangCopy(built, hp.Pylon, model))
                {
                    copy = built;
                }
                else
                {
                    built.QueueFree();
                }
            }
            mounts.Add(new Mount { Hardpoint = hp, Model = model, Copy = copy, Shown = shown });
        }
        return mounts.Count > 0 ? new PylonOrdnance(mounts) : null;
    }

    /// <summary>Takes every mounted body back off the wings, detached from its pylon
    /// <b>immediately</b> (not merely queued), so a caller that rebuilds in the same frame cannot
    /// leave the old model hanging beside the new one. The weapon lab's hardpoint swap is the one
    /// caller: rebuilding without this leaks a body per pylon per swap.</summary>
    public void Unmount()
    {
        foreach (var m in _mounts)
        {
            foreach (var model in new[] { m.Model, m.Copy })
            {
                model?.GetParent()?.RemoveChild(model);
                model?.QueueFree();
            }
        }
        _mounts.Clear();
    }

    /// <summary>Syncs each mounted body's visibility to whether its pylon is armed, the firing
    /// path's own <see cref="AmmoSlots.Armed"/> question, <c>--infinite-ammo</c> included, so the
    /// wing can never disagree with the trigger. Cheap: writes <see cref="Node3D.Visible"/> only on
    /// a change. Driven each frame after the rocket-firing update; a respawn refill shows on the
    /// next frame.</summary>
    public void Update(bool infiniteAmmo)
    {
        foreach (var m in _mounts)
        {
            bool want = m.Hardpoint.Armed(infiniteAmmo);
            if (want != m.Shown)
            {
                m.Model.Visible = want;
                if (m.Copy != null)
                {
                    m.Copy.Visible = want;
                }
                m.Shown = want;
                // Verification breadcrumb (the first few hides): the mounted body vanishing as its
                // pylon empties is the depletion behaviour, unobservable headless otherwise; capped.
                if (!want && _hidesLogged < 12)
                {
                    _hidesLogged++;
                    Log.Info("weapons", $"pylon ordnance: pylon{m.Hardpoint.Index} dry, mounted model hidden");
                }
            }
        }
    }

    private sealed class Mount
    {
        public Hardpoint Hardpoint = null!;
        public Node3D Model = null!;
        // The stereo interior's copy of Model, or null outside a stereo seat.
        public Node3D? Copy;
        public bool Shown;
    }
}
