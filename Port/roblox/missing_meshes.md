# Roblox meshes with no local source (Levels slice)

Made by `py Art/port_roblox_level.py --mesh-report`. A mesh id counts as having a source if any file under
`Port/roblox/art_src` or `Art/` mentions its number; none here do. Nothing was downloaded.
Each place one is used is baked as a magenta box of the part's exact bounds (its collision too).

0 mesh ids, 0 parts.

| mesh id | parts | levels | size studs (min..max of the largest side) | size m (largest) | used at (first) |
|---|---|---|---|---|---|

## PropKit kits at PropSpots (built at runtime by PropBuilder from uploaded Blender meshes)

Their Blender files are not in the repo. Stand-ins use the size in each kit's PropKit.lua comment x KitScale:
rock kits become rock-textured blocks, the rest magenta boxes tagged `standin:<Kit>`.

| kit | spots | levels |
|---|---|---|
| RockCluster | 27 | Prologue |
| BoulderA | 13 | Prologue |
