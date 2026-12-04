# Coal-town model materials

Every photo material `appalachia.py` and `setpieces.py` bake into the coal-town models and the set pieces comes from Poly Haven under
CC0 (public domain, no attribution required). Only the baked atlases in `models/` are in the repo.
The source photos are fetched once, the 1K diffuse (`diff_1k.jpg`) and OpenGL normal
(`nor_gl_1k.jpg`) of each asset, into a folder outside the repo, `<asset>/diff_1k.jpg` and
`<asset>/nor_gl_1k.jpg` under the generator's `--photos` folder:
`https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/<asset>/<asset>_diff_1k.jpg` and
`..._nor_gl_1k.jpg`.

| Asset | Page | Licence | Real size | Used as |
|---|---|---|---|---|
| weathered_planks | https://polyhaven.com/a/weathered_planks | CC0 | 2 m | timber, char |
| weathered_plank_siding | https://polyhaven.com/a/weathered_plank_siding | CC0 | 1.57 m | siding, clap_white, clap_ochre |
| distressed_painted_planks | https://polyhaven.com/a/distressed_painted_planks | CC0 | 1.6 m | batten_grey, batten_buff, trim_white, trim_brown, door_green, oxide, staves |
| rusty_corrugated_iron | https://polyhaven.com/a/rusty_corrugated_iron | CC0 | 2 m | tin, tin_red |
| red_brick | https://polyhaven.com/a/red_brick | CC0 | 1.4 m | brick |
| stacked_stone_wall | https://polyhaven.com/a/stacked_stone_wall | CC0 | 2 m | stone |
| dirty_concrete | https://polyhaven.com/a/dirty_concrete | CC0 | 3 m | concrete |
| gravel_stones | https://polyhaven.com/a/gravel_stones | CC0 | 2 m | coal |
| tarred_gravel | https://polyhaven.com/a/tarred_gravel | CC0 | 2.2 m | tarpaper |
| grey_roof_01 | https://polyhaven.com/a/grey_roof_01 | CC0 | 8 m | shingle (tiled at 4 m) |
| roof_slates_03 | https://polyhaven.com/a/roof_slates_03 | CC0 | 3 m | slate |
| rusty_metal_sheet | https://polyhaven.com/a/rusty_metal_sheet | CC0 | 2 m | steel, black |
| rusty_metal_02 | https://polyhaven.com/a/rusty_metal_02 | CC0 | 1 m | rust |
| sandstone_blocks_05 | https://polyhaven.com/a/sandstone_blocks_05 | CC0 | 3 m | ashlar (the viaduct's and portals' rock-faced walling) |
| stone_block_wall | https://polyhaven.com/a/stone_block_wall | CC0 | 2.1 m | dressed (voussoirs, quoins, copings, the date stone) |
| wood_textured_concrete | https://polyhaven.com/a/wood_textured_concrete | CC0 | 1.8 m | formed (the dam's board-formed concrete) |

`glass` is a flat colour with no photo, as are the set pieces' `lamp`, `water` and `porcelain`; `foam` is generated streaks. The set pieces reuse the table's photos too: `gravel_stones` for ballast, cinder and the yard, `weathered_planks` for ties, `red_brick` for the tunnel lining in three shades, `dirty_concrete` for whitewash, `rusty_metal_sheet` for galvanised and painted steel. The tables `MATS` in `appalachia.py` and `setpieces.py` set each material's
tile, tint and paint over its photo.
