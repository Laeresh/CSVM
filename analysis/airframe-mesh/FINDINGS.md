# Two measurements on the airframe meshes

Both scripts read the extracted `planes.zbd` (`nodes.json`, `models.json`, `materials.json`,
`textures.json`) and take that folder as their first argument. `planes_mesh.py` is the reader they
share. They need `numpy`.

```
python analysis/airframe-mesh/leading_edge.py <extracted>/planes
python analysis/airframe-mesh/logo_occlusion.py <extracted>/planes [degrees ...]
```

## Where a damage panel's origin lies (`leading_edge.py`)

**Measured.** All 66 origins (`pdp1` to `pdp6` on eleven airframes) lie behind the front of the part
they are on. The nearest is the Hellhound's `pdp2`, 0.21 m aft. The Bloodhawk's lie 0.71 m to 1.87 m
aft. The full table is in `docs/org/vehicleDamage.md`, "Where on the wing a panel's smoke starts".

The script cuts the airframe at the origin's own span and grows one run of touching cuts from the
origin. Propellers and the cockpit interior do not join that run, since nothing touches it from there.
**Inferred:** the run is the wing where the panel is on a wing. On a body, a tail or a boom it is the
length of that part, which the printed node names show.

## How much of the tail logo the rudder hides (`logo_occlusion.py`)

**Measured**, for the Firebrand's fixed right fin, with yaw to the right positive:

| Rudder angle | Hidden | Deepest | Yaw to the left, clearest |
|---|---|---|---|
| 0.5° | 98.3 % | 5 mm | |
| 7° | 99.1 % | 66 mm | 76 mm |
| 14.2° | 100 % | 135 mm | 136 mm |
| 35° | 100 % | 369 mm | 379 mm |

The angles are the visible rudder's at full pedal: 35° times the factor `FUN_0048bdd0` returns, with
the authored `yaw_max` 50, `yaw_fade_out` 400 and `yaw_high_speed` 0.17. That is 1.0 at 50 mph and
below, 0.407 at 300 mph, and the 0.2 floor from 387 mph. **Assumed:** the player holds full pedal.

## Instrument faults to keep in mind

- **A cut plane through a mesh edge loses that edge.** The Warhawk's `pdp3` lies exactly on the centre
  line of its boom, and the strict crossing test found no cut there at all. The plane is moved 0.1 mm.
- **At rest the logo and the rudder are coplanar**, so an angle of 0 reads rounding noise as hidden.
- **The clearest stand-off at 7° to the left is the rudder's thickness.** The turned leading edge has
  left a strip of the logo, and the ray lands on the far skin. It reads 76 mm at 3.5° as well.
- The fallback speeds in the executable (22.5 and 45 mph) give wrong angles. The install authors others.
