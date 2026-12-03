# Levels slice: what's converted, how, and what's missing

Converter: `py Art/port_roblox_level.py [Level ...]` (stdlib Python, re-runnable, overwrites its own outputs).
Plan picture: `py Art/port_roblox_plan.py <Level> [x0 x1 z0 z1 [px/m]]` (top-down from the dump, the map tool's frame).
Mesh report: `py Art/port_roblox_level.py --mesh-report` → `Port/roblox/missing_meshes.md`.

## Transform
relic m = (roblox studs − origin) × 0.36, same axes (y up, right-handed). 0.36 because the Roblox avatar is 5 studs
and Relic's player 1.8 m (PORT.md's 0.28 was wrong). Origins per level are in the converter's `LEVELS_CFG`.

## How a level is made
- **Visible parts** (Block, Wedge, Cylinder, Ball; any rotation; real colours) are baked into
  `Content/Models/rbx_<level>_NN.glb`, one per 64 m tile, drawn as decor `model` (turn 0, size = exact bounds).
  Relic boxes can't rotate, so this is the only way to keep the look exact.
- **Collision** is hidden boxes: exact for axis-aligned blocks; rotated parts are sliced into vertical columns
  merged to 0.15 m steps (ramps and wedges stay walkable); debris under 0.5 m and paper-thin parts don't collide;
  `CanCollide=false` parts don't either.
- **Terrain**: the dump's heightmap region under the level, cropped to the level's area + 40 m, baked to a smooth
  mesh (vertex normals, material colours) and collision columns merged within 0.25 m, all reaching one floor.
- **Zones** (transparent parts with tags/attributes) are hidden non-solid boxes tagged with the Roblox name and the
  Story slice's fields (`checkpoint`+`order`, `bark`, `hint`, `endChapter`, `kill`, `lookAt`, `event`+`when`).
  Raw names/tags/attributes are also in `Content/Levels/roblox/<level>_markers.json`.
- **Markers** (Markers.tsv) in the level's area go in the level's `markers` list: name, position, look.
- **Climbing**: ClimbLadder → Relic `ladder` box, ClimbPole → `pipe` box; parts named rock / shiny ledge →
  `climbable` (Roblox's ClimbableNames). Holds are lifted to the surface they sit against (within 10 cm).
- **Lights**: PointLight/SpotLight → decor `light` at the parent part (colour, brightness, range × 0.36).
- **PropSpots** (PropBuilder kits): stand-ins of the kit's size × KitScale, settled onto the ground like
  PropKit.settle; rock kits as Relic rocks, others magenta, tagged `standin:<Kit>`.
- **Spawn**: the first checkpoint's x/z dropped onto the ground, facing the `<…>_Start` marker's look.

## Prologue (`prologue.json`) — done
- 4,495 parts drawn, 11,227 collision boxes (9,297 terrain), 16 zones, 16 markers, 40 prop stand-ins, 12 lights.
- Scenarios: `port_prologue` (loads, stands at the start, shots incl. an overhead of the yard),
  `port_prologue_climb` (crate → ledge → annex roof, ladder → 14.2 m, drainpipe → hang under the 27.2 m balcony).
- `--map`: 14 s, start reaches the yard and CP2; CP3-5 need the ladder/pipe, which the map tool doesn't model
  (the climb scenario proves them). Flow bot: 60 s, no rule broken; it pushed against the tilted wrecked car for 8 s.
- level_lint: 24 "floating" findings, all prop stand-ins resting on terrain: the lint only counts visible boxes as
  support, and terrain collision is hidden under the baked terrain model.
- Compared: `Art/shots/plan_prologue*.png` (from the dump) against `Art/shots/map_prologue/map.png` and the overhead
  shot: tower, yard, bus, truck, craters, hedgehogs and the pole line all line up.

## Missing / lost (Prologue)
- **Pull-up onto the 6th-floor balcony** fails: Relic's climb-up needs a free 0.7 m box and a Roblox window blocker
  clips it by 7 cm (Climb slice; repro at the end of port_prologue_climb.txt).
- **See-through parts** (358: glass, smoke) are left out of the baked models.
- **Terrain caves/overhangs**: only the top surface is kept (10,109 of 67,512 columns in the crop have a gap under
  them). The baked terrain is not Relic's TerrainRenderer: that draws whole-metre plateaus of a TileMap and would
  stair-step Roblox's smooth dunes.
- **Charred** attribute (160 parts, the burnt look the story switches on) is kept only as the part's own colour.
- **PropKit meshes** (BoulderA, RockCluster here) aren't in the repo: stand-ins (see missing_meshes.md).
- Sky, fog, sun and atmosphere are placeholders for the Look slice (`world/_scene.txt` has the Roblox values).

## Other levels: not ported, on purpose
Jungle, Ambushed, Chapter3, Chapter5, Chapter6 and U1Coffin were built as recreations of Uncharted: Drake's Fortune's
chapters (Story.lua's header and chapter comments say so), so they stay out of the port whatever their geometry looks
like (coordinating session's decision, 2026-12-03). The converter stays general: a future original level is one
`LEVELS_CFG` entry (origin, terrain region, start checkpoint and marker) and a rerun. MeshParts in such a level are
baked as magenta boxes of their exact bounds and listed by `--mesh-report`.
Terrain: only region P (the one the Prologue's parts sit on) is converted.
