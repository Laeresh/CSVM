# Photo materials of the baked models

Every photo material `coal_town.py`, `setpieces.py`, `harbour.py`, `fort.py`, `ruins.py`, `derelicts.py`, `farms.py` and `airfield.py` bake into the coal-town models, the set pieces, the farms and the control tower comes from Poly Haven under
CC0 (public domain, no attribution required). Only the baked atlases in `models/` are in the repo.
The source photos are fetched once, the 1K diffuse (`diff_1k.jpg`) and OpenGL normal
(`nor_gl_1k.jpg`) of each asset, into a folder outside the repo, `<asset>/diff_1k.jpg` and
`<asset>/nor_gl_1k.jpg` under the generator's `--photos` folder, by default `<data-root>/build-inputs/polyhaven`, which `scripts/FetchPhotos.ps1` fills:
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
| old_stone_wall | https://polyhaven.com/a/old_stone_wall | CC0 | 2 m | fieldstone (`farms.py`) |
| rustic_stone_wall | https://polyhaven.com/a/rustic_stone_wall | CC0 | 1.52 m | tanstone (`farms.py`), fort_wash, fort_wash_low (`fort.py`) |
| bark_brown_02 | https://polyhaven.com/a/bark_brown_02 | CC0 | 1 m | bark (`farms.py`) |
| wood_chips | https://polyhaven.com/a/wood_chips | CC0 | 2 m | sawdust (`farms.py`) |
| withered_grass | https://polyhaven.com/a/withered_grass | CC0 | 2 m | corn, hay, sod (`farms.py`), sod_dry (`fort.py`) |
| forest_leaves_03 | https://polyhaven.com/a/forest_leaves_03 | CC0 | 2.3 m | brush (`farms.py`) |
| clay_block_wall | https://polyhaven.com/a/clay_block_wall | CC0 | 2 m | adobe (`ruins.py`) |
| clay_plaster | https://polyhaven.com/a/clay_plaster | CC0 | 2 m | adobe_wash, adobe_dim, adobe_melt (`ruins.py`) |
| clay_roof_tiles_02 | https://polyhaven.com/a/clay_roof_tiles_02 | CC0 | 2.5 m | roof_tile (`ruins.py`) |
| mossy_sandstone | https://polyhaven.com/a/mossy_sandstone | CC0 | 1.89 m | temple_stone, temple_dark, temple_pale (tiled at 3.8 m) (`ruins.py`) |
| mossy_cobblestone | https://polyhaven.com/a/mossy_cobblestone | CC0 | 2 m | temple_paving (tiled at 5 m) (`ruins.py`) |
| concrete_moss | https://polyhaven.com/a/concrete_moss | CC0 | 3 m | temple_moss (`ruins.py`) |

`glass` is a flat colour with no photo, as are the set pieces' `lamp`, `water` and `porcelain`; `foam` is generated streaks. The set pieces reuse the table's photos too: `gravel_stones` for ballast, cinder and the yard, `weathered_planks` for ties and the trestle's silvered deck, `red_brick` for the tunnel lining in three shades, `dirty_concrete` for whitewash, `rusty_metal_sheet` for galvanised and painted steel. `farms.py` draws `log_end` (growth rings) and `stack_ends` (stacked stove wood) itself, and repaints the table's photos for barn red, brown tin, limewash, earth, copper, canvas and the drums. `cargo_hull.py` repaints `dirty_concrete` for its canvas and `rusty_metal_sheet`, `rusty_metal_02` and `weathered_planks` for its plating, girders and deck, at a ship's tile sizes. `airfield.py` tints `red_brick` toward C1's hangars and repaints `dirty_concrete` for its cream render, its checks and its windsock, and `rusty_metal_sheet` for its rails; its `red_glass` is a flat colour. `harbour.py` repaints `dirty_concrete` for its quay deck, weed line and tarpaulins, `wood_textured_concrete` for the quay's face, `weathered_planks` for creosoted piles and varnished joinery, `rusty_corrugated_iron` for the sheds' roofs, `rusty_metal_sheet` for ship, tank and crane paint, and `rusty_metal_02` for rust. `ruins.py` repaints `stone_block_wall` for dressed stone, `weathered_planks` for beams, `rusty_metal_sheet` for bronze, `gravel_stones` for the pyramid's rubble, `withered_grass` for its turf and `forest_leaves_03` for creepers; its `hollow` is a flat colour. `derelicts.py` tints `red_brick` and `sandstone_blocks_05` for walls clean and sooted, and repaints `weathered_planks` for charred timber, `dirty_concrete` for the silos, `rusty_metal_sheet` and `rusty_corrugated_iron` for rust, `gravel_stones` for ash, rubble, dust and slag, and `withered_grass` for its grass. Each generator's table `MATS` sets a material's
tile, tint and paint over its photo.
