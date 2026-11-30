# Replacing the placeholder art with Fab assets (2026-11-29)

All $0, all in the user's Fab library (added 2026-11-29). Raw downloads are in `Art/downloads/fab` (gitignored, 453 MB);
the art they replaced is backed up in `Art/downloads/backup_before_fab`.

Licences: everything is the **Fab Standard License** ("usage is not limited to Unreal Engine", fab.com/eula) except the
**Trawler, which is CC-BY 4.0: credit "Trawler by Romain Ferre (Fab), CC-BY 4.0"** if it's used.
The whole Megascans library has been free on Fab since early Nov 2026 (80.lv 6 Nov; Digital Production 13 Nov).

## Round 2 (everything replaced)

Every model in Content/Models is now from Fab, except **boat_crane** (kept hand-made: the trawler has only a
3 m stern A-frame, and the crane carries the lookout and boom-walk story beats). Added in round 2, all $0 and in
the user's Fab library (credits: CREDITS.md):

| Game asset | Fab listing (file) | Licence | Size |
|---|---|---|---|
| bush_a/b/c, plant_anthurium | [Taro](https://www.fab.com/listings/237e6d64-548d-427c-b07b-bd019ee85742) + [Taro](https://www.fab.com/listings/77c77f1b-b3ee-4682-9579-91237914d15b) (clumps of 3-5 variants) | Std | 14.2 + 14.0 MB |
| plant_bush (unused by levels) | [Bird of Paradise](https://www.fab.com/listings/0b8e2a41-8e4d-447e-989a-68ddc08256a6) | Std | 29.7 MB |
| plant_fern_real, plant_fern_real_b, plant_fern | [Fern](https://www.fab.com/listings/edc17ea3-2f18-41e7-85a1-e97a9f1097f3) + [Fern](https://www.fab.com/listings/bc67dbc4-912f-46ca-ab17-197211fa5d3f) (clumps) | Std | 15.2 + 14.8 MB |
| plant_grass | [Grass Clumps](https://www.fab.com/listings/e6d0a66a-3db0-4049-a1db-a1cfe1c1073b) | Std | 8.3 MB |
| fallen_log | [Mossy Tree Log](https://www.fab.com/listings/d3e7c23f-865d-4045-8116-6d770aed05c8) (1 m thick, stretched along) | Std | 15.7 MB |
| stone texture | [Rough Stone Wall](https://www.fab.com/listings/bf17c043-f1fb-4e56-9823-55c669ae6be9) | Std | 27.4 MB |
| tree_a | [Lowpoly Tree Scan Pack 3: Black Walnut](https://www.fab.com/listings/3d514e60-45f6-40a5-b31a-325d2bacbd22) (sixonetwo) | Std, **Personal** tier | 33.8 MB |
| tree_b | [Tropical Palm Trees Pack](https://www.fab.com/listings/4d8330f8-f559-4bf0-b762-faacc7f0f3a2) (ProngeR; its GLB holds one palm) | Std, **Personal** tier | 16.2 MB |
| tree_c, tree_d | [Rigged, Animated Cinematic Quality Tree 3](https://www.fab.com/listings/88c26b8e-b33c-44ee-858f-d4b0e03d252e) (sixonetwo) | Std, **Personal** tier | 55.4 MB |
| boat_hull, boat_wheelhouse, boat_mast | Trawler (round 1 download) at 1.1x real size | **CC-BY** | |
| explorer (player) | Survival Character + its textures.zip | Std | 581 MB |

**Personal tier**: for creators with no more than $100k revenue or funding in the last 12 months (Fab's wording).
If that stops being true, those three listings need their Professional licence ($4.99 / $1.99 / $3.99).

The boat level was rebuilt around the trawler (see LevelBackups/boat_level_before_trawler.json for the old one).
The player is built by Art/build_real_character.py.

## What's in the game after round 1 (from Art/build_real.py)
crate, barrel, gas_tank, rock_a/b/c, rubble (Ancient Temple Stones), carved_block (Chapel Pillar: mossy ruined
masonry), pillar (two Stone Pillars stacked), pillar_broken (Stone Pillar), plant_banana, and the ground / rock /
bark textures. Downloaded but **not used**, because they looked worse in the levels than what was there:
Large Fallen Tree (a thin branch, not a walkable log), Leather Fern and Tropical Palm (much sparser than the
card bushes and fern scans), Ancient Temple Stone (read as a stump), Ancient Temple Wall texture (its brick
courses showed as stripes on temple floors; the stone texture is still the old one). Before/after pictures: Art/shots/assets_compare.

## What was downloaded (the "Game asset" column was the first plan)

| Game asset | Fab listing (file) | Licence | Size |
|---|---|---|---|
| crate | [Wooden Crate](https://www.fab.com/listings/82ceb7ff-4a2d-4616-b7a1-4dac1e89d4c2) (`wooden_crate_ulehaj3fa_mid.glb`) | Std | 8.6 MB |
| barrel | [Rusty Metal Barrel](https://www.fab.com/listings/5f4c0800-6c8d-4945-8fdf-6855ab6a566d) (`rusty_metal_barrel_ui1maewga_mid.glb`) | Std | 8.4 MB |
| gas_tank | [Gas Cylinder](https://www.fab.com/listings/2499eae3-459f-4f78-97e1-3d6222cf9660) (`gas_cylinder_vk1qadtfa_mid.glb`) | Std | 13.0 MB |
| rock_a (round) | [Mossy Forest Boulder](https://www.fab.com/listings/9fe77d07-75a8-43eb-afed-058b157fdcf9) (`mossy_forest_boulder_wfstchwaw_mid.glb`) | Std | 13.1 MB |
| rock_b (flat) | [Mossy Boulder](https://www.fab.com/listings/993eb4c9-1c91-4194-970d-6a8fdfdbef0e) (`mossy_boulder_rgvwd_mid.glb`) | Std | 14.0 MB |
| rock_c (tall) | [Mossy Boulder](https://www.fab.com/listings/f922bf98-d52e-4f9d-99ef-93227c75fb3a) (`mossy_boulder_ulldfii_mid.glb`) | Std | 11.3 MB |
| carved_block | [Ancient Temple Stone](https://www.fab.com/listings/ef9bc95c-6cfd-4899-b7bd-7d17713c8355) (`ancient_temple_stone_tjqtecada_mid.glb`) | Std | 13.5 MB |
| rubble | [Ancient Temple Stones](https://www.fab.com/listings/1a117f26-677e-4ad9-ab4b-f2177b6cda9c) (`ancient_temple_stones_tixjegefa_mid.glb`) | Std | 13.4 MB |
| pillar | [Stone Pillar](https://www.fab.com/listings/ef9d1118-5f33-4475-87d4-1e663d985b92) (`stone_pillar_selvf_mid.glb`) | Std | 9.9 MB |
| pillar_broken | [Chapel Pillar](https://www.fab.com/listings/796a9f9b-d712-4243-9412-a82a185a22e1) (`chapel_pillar_sbovu_mid.glb`) | Std | 12.5 MB |
| fallen_log | [Large Fallen Tree](https://www.fab.com/listings/5796e9d5-14d8-45fa-874c-1858e2b0730e) (`large_fallen_tree_wd1mbcvbw_mid.glb`, 17 m) | Std | 13.8 MB |
| plant_fern_real(_b), plant_anthurium | [Leather Fern](https://www.fab.com/listings/9b548af1-d8f2-4287-877a-b2d9195b4140) (`leather_fern_tkytbjdia_mid.zip`, FBX, 5 variants) | Std | 12.4 MB |
| bush_a/b/c | [Tropical Palm](https://www.fab.com/listings/a14792bb-cc06-4bfc-b657-ea85cca903d7) (`tropical_palm_rkqjj_mid.zip`, FBX, 3 variants; a low palm shrub) | Std | 12.3 MB |
| plant_banana | [Banana tree (Romain Albenque)](https://www.fab.com/listings/2f4022b4-5356-4636-b45f-9a3b7f6aa58b) (`banana_tree.glb`) | Std | 1.1 MB |
| ground texture | [Jungle Floor](https://www.fab.com/listings/184f8aa4-82c4-4c41-8258-d6ef3925e6bf) (`jungle_floor_wdjkeed_2k.zip`) | Std | 36.1 MB |
| stone texture | [Ancient Temple Wall](https://www.fab.com/listings/8eafe1dd-4631-4308-acfd-bfc69c56a498) (`ancient_temple_wall_vfglcfio_2k.zip`) | Std | 16.3 MB |
| bark texture | [Banyan Bark](https://www.fab.com/listings/7f005254-8cd3-4194-b5ae-dada270235b3) (`banyan_bark_tfhjaeju_2k.zip`) | Std | 31.9 MB |
| rock texture | [Mossy Rock](https://www.fab.com/listings/27ff00ee-c600-4353-98db-30bf34affe5f) (`mossy_rock_sgvkfjxk_2k.zip`) | Std | 34.1 MB |
| boat (later) | [Trawler (Romain Ferre)](https://www.fab.com/listings/d9f54015-6ca4-4a51-91d2-c80bb16316bf) (`trawler.glb`, 1.35M triangles, 36 textures) | **CC-BY** | 168.3 MB |
| player (later) | [Survival Character (Arberry)](https://www.fab.com/listings/11d20d01-b764-4936-8163-cb20d05c369e) (`survival_character.fbx`; its 581 MB 8K `textures.zip` not downloaded) | Std | 9.0 MB |

## Not replaced (no free realistic option on Fab)
- tree_a / tree_b / tree_d (kapok, strangler fig): only paid packs (WorldForge Kapok Trees $24.99).
- tree_c (slender leaning tree), plant_grass, boat_crane, boat_mast: nothing suitable free.
- The old hand-made plant_bush / plant_fern (unused by any level).

## Bigger jobs, kept apart from the name-for-name swap
- **Boat**: the trawler needs cutting down from 1.35M triangles, and the boat level's hidden collision, ladders,
  roof ledge and climb scenarios rebuilt around its shape.
- **Player**: the Survival Character has Epic's skeleton and no animations; it needs re-rigging to the game's bones
  (`build_explorer.py`'s rig) and its textures.

## Things to know
- **Shipping:** Fab's licence lets you ship the assets in a game, but (per its EULA §4, read second-hand) players must
  not be able to extract them. The game loads loose `.glb` files, so pack them before a public release, and don't
  push the converted models to a public git remote. Not legal advice; read fab.com/eula yourself.
- `Art/build_real.py` makes the game models from `Art/downloads/fab`. Running `build_assets.py` for all models
  afterwards overwrites them with the old hand-made ones; run `build_real.py` again after it.
