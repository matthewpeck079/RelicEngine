# Levels slice: what's converted, how, and what's missing

**Open question for the coordinator: terrain.** The brief said to use Relic's `TerrainRenderer` (extending it if needed).
I baked the Roblox heightmap into a smooth mesh (`rbx_prologue_terrain.glb`) with merged collision columns instead:
`TerrainRenderer` draws a TileMap of whole-metre plateaus with rocky cliffs between them, which would stair-step
the Prologue's smooth dunes (0-11 m of rolling sand). Extending it to a float heightmap (smooth, material-blended,
with its texture work) is possible: say if you want that instead of the baked mesh.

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
- **See-through parts** (Roblox Transparency 0.3-0.99: glass, shards, curtains, stains, streaks, scorch marks, the
  fence's diamond-plate mesh, the truck's windscreen) go in one `rbx_<level>_clear.glb` with vertex alpha
  1 − Transparency. Its decor item has a see-through colour (`#FFFFFF80`), which DecorRenderer takes as "glass": drawn
  in the transparent pass, one-sided, no depth written, no shadow, without the shader's 45% foliage cut-off.
- **Settling**: the yard and war-zone dressing was placed for flat ground at ~2.5 studs, but the terrain under much of
  it is lower (up to ~0.8 m). Touching parts are grouped into objects (a crater, a car, a coil of wire) and each floating
  one is dropped onto what's under it (terrain or another part), like PropKit.settle; never raised. 233 objects in
  the Prologue. The pole line is left alone (its wires hang).
- **Collision** is hidden boxes: exact for axis-aligned blocks; rotated parts are sliced into vertical columns
  merged to 0.15 m steps (ramps and wedges stay walkable); debris under 0.5 m and paper-thin parts don't collide;
  `CanCollide=false` parts don't either.
- **Terrain**: the dump's heightmap region under the level, cropped to the level's area + 40 m, baked to a smooth
  mesh (vertex normals, material colours) and collision columns merged within 0.25 m, all reaching one floor.
- **Zones** (transparent parts with tags/attributes) are hidden non-solid boxes tagged with the Roblox name and the
  Story slice's fields (`checkpoint`+`order`, `bark`, `hint`, `endChapter`, `kill`, `lookAt`, `event`+`when`).
  Raw names/tags/attributes are also in `Content/Levels/roblox/<level>_markers.json`.
- **Markers** (Markers.tsv) in the level's area go in the level's `markers` list: name, position, look.
- **Climbing**: ClimbLadder → Relic `ladder` box, ClimbPole → `pipe` box (drawn, not solid, like the test level's); parts named rock / shiny ledge →
  `climbable` (Roblox's ClimbableNames). Holds are lifted to the surface they sit against (within 10 cm).
- **Lights**: PointLight/SpotLight → decor `light` at the parent part (colour, brightness, range × 0.36).
- **PropSpots** (PropBuilder kits): the kit's size × KitScale, turned to the nearest quarter turn, settled onto the
  ground like PropKit.settle. BoulderA and RockCluster draw our own low-poly rocks (`rbx_boulder_a`,
  `rbx_rock_cluster`, built from code at the kits' proportions by `Art/build_port_rocks.py`: original, nothing
  downloaded), with a hidden collision box at 80% of the footprint and 85% of the height, tagged `prop:<Kit>`. Other
  kits stay magenta stand-in boxes tagged `standin:<Kit>`.
- **Spawn**: the first checkpoint's x/z dropped onto the ground, facing the `<…>_Start` marker's look.
- **Our own edits** (`Art/port_prologue_edits.py`, applied on every run, so a regenerate keeps them):
  - The station's ground: everything in the yard was built for ground at 0.9 m (the tower's and annex's bottoms, the
    crates, the door step), but the dump's terrain there is a flat pad at 0.18 m, so it all stood 0.72 m in the air
    and the crates couldn't be clambered onto from the ground (found by the Climb slice). The pad
    (x -19..19, z -19..13) is raised to 0.9 m and eased back into the dunes over 3 m; 706 terrain columns.
  - War damage made real: the dump's 7 "holes" were dark backing blocks stuck on an intact wall. Each hole now cuts
    the shell, window and stains it sits on (123 parts out), keeping the pale chunks and rebar round its edge.
  - The fence's 55%-see-through diamond-plate sheets are welded wire (15 cm), so they no longer ghost what's behind.
  - Near-black colours (tyres, chassis) are lifted a little. The truck's back still reads dark from the south: it's in
    full shade there (backlit), not a missing material.
  - Floating satellite dishes get an arm back to the wall.
  - Decrepit, from a distance too (`carve`: box parts cut back around a region, turned ones dropped): the north-east
    top comes down in steps (the top floor and roof's north-east half, the 6th floor's corner, a notch below), the
    north wall of floors 3-6 and the south wall of floors 2-5 (west half, with its fins) are open to the air, and the
    blasted south-west top corner is cleared to the top floor's slab and rebuilt as four fallen slabs and three beams.
    Inside walls are darkened so a break reads as a hole. Rubble fans (a few big slabs solid) lie under the breaks;
    long runoff stains and cracks run down the piers; 22% of window frames are gone, boards hang crooked. All clear of
    the story's way up (east side), the archive (west, 6th floor) and the checkpoints; `port_prologue_climb` passes.
  - The start reads from the yard: the crates have the pale lid and worn yellow edges, and the annex's band wraps
    round its south-east corner onto a real (climbable) lip facing the yard.
  - The truck by the south approach is seen from its shaded back: its near-black rubber and chassis are lifted to a
    dusty grey (#737373) so the shapes read. It was a colour in shade, not a missing material.
  - The drainpipe was a trap: off the ladder you naturally take it from its east side, and from there the balcony
    (and its little brackets) are right over your head at 25 m, so the climb stopped for good. The brackets are
    walk-through now and a broken pillar stub (2 m) closes the pipe's east side: you take it from the south, where it
    reaches the balcony.
  - One look for "grab this": a pale chipped top with a worn yellow edge, on the annex roof's edge, the shaft top and the
    balcony edge. The service ladder and the drainpipe are painted the same worn yellow (`MARK`).
  - Broken stones (`hold(...)`: stone body = a climbable "rock", pale cap, yellow edge, a hanging chunk, a rebar stub,
    broken render round it) from the 27.2 m balcony up the east pier to its top at 36.0 m, 1.1 m apart (0.7 of
    the measured 1.86 m leap up would allow 1.3 m), through a gap broken in the cornice and parapet.
- **The climb** (`port_prologue_climb`): crate → annex edge (4.5 m) → ladder → shaft top (14.3 m, CP4, the halfway
  rest) → drainpipe → balcony (27.2 m) → stones → roof (36.0 m, the view). A shot from the player's camera at each stop
  looks at the next hold. The ladder and pipe stay because the lines name them ("service ladder", "Drainpipe it is").
  It starts on the ground and walks onto the crates with the controls (no `at` onto them).
- **Three ruined towers** (ours, `Art/port_prologue_ruins.py`, built by the edits on every run): Hollow (-24, 28; 16 m:
  the shell, one floor left, the roof's south-east corner), Fallen (-31, -2; 22 m: the west half down in a mound of
  blocks) and Split (27, 25; 18.5 m: cracked through, the west half sheared off), each more gone than standing: only
  the corner carrying the route and the roof's remnant stands full height. Walls are axis-aligned 0.5 m stone columns
  (collision = what you see) with tops broken a stone or two at a time (0.25 m steps), stones hanging on, ragged
  windows (ground-floor sills kept at 1.1 m so you don't clamber in by walking into the wall), a value swell across each
  face; on them, 0.35 m courses with staggered joints, proud and sunk stones, render left in patches, a dark foot band,
  stains under openings, shadowed inner faces, cracks. Inside: floor stubs, a fallen beam, a stair fragment. Off the
  grid: a leaning wall panel and a tipped slab (solid; the converter gives turned parts stepped box collision), a beam,
  sand drifted up the windward (west) side. The Fallen's mound is tilted slabs and half-buried stones of every size.
  Nothing but the holds is pale with a yellow edge.
  Each is climbed on one face: stones (the same `hold` look) 2.2 m over the sand for the first, then at most 1.15 m
  apart, into a breach at the remaining floor (the rest), out of a second breach onto a broken floor lip, stones to
  the roof's remnant (the view). `prologue_ruins` climbs all three bottom to top (shots at each stop);
  `prologue_towers` films each from four sides.
- **A corner crossing on the Hollow** (`Tower.corner`, a second way up): beside the upper column's first stone
  (centre x -22.0, top 10.0, on the south face z 24.5), a stone at x -21.31 (its near end 0.5 m short of the
  south-east corner at x -20.5, z 24.5); round the corner, level, a stone on the east face (x -20.5) at z 25.31 (its
  near end 0.5 m past the corner), then that face's stones every 0.97 m to the roof at 15.8. Stones stick out 0.28 m
  (0.33 deep, 5 cm into the wall); tower wall under the target. No south stone lies past the corner stone, so jump +
  toward the corner goes round. The east stones stick out past the corner's edge, so from the corner stone (and the
  game's camera turns that way) you see the way on. `prologue_ruins` does it: on the lip, catch the first stone, jump +
  left (toward the corner, the camera behind) to the corner stone, jump + left round it (CornerLeaps 1, hanging at
  -19.87 7.82 25.2 facing -x), up to the roof; game-camera shots before and after, a strip of the leap.
  Found on the way: with the near ends 0.4 m from the corner the leap didn't go. The hang on the east stone (its near
  end + 0.2 m margin) then fell exactly on z 25.1, the seam between the south wall's end box and the east wall's first
  box, and the corner leap refused it (the wall-under ray or the room check at the seam). At 0.5 m it goes.
- **Flow bot** (`--fuzz prologue.json --flowbot`): plays the whole story route by itself in 43.5 s: every checkpoint
  and the chapter's end (crates, annex, ladder, round to the pipe's south side, balcony, top floor). Map tool and bot
  now know ladders, pipes and chains of holds as links (Editor/MapTool.cs AddLinks; the bot heads for a link's foot
  from its clear side, keeps the camera behind while climbing and doesn't jump on pipes). It doesn't go up the roof's
  stones before the chapter ends; `port_prologue_climb` and the map (the roof is reachable) cover those.
  With `--goals "-22 15.8 26.5;-28.4 21.8 -0.5;28.9 18.3 23.5"` (the ruins' roofs) it reaches the Split's and the
  Fallen's roofs and every checkpoint in 300 s (the chapter's end is the bot's last stop, like an exit). It doesn't get
  the Hollow: it climbs the first column into the breach, then tries a 3.2 m jump along the outside to the lip (the map
  allows it; it's cheaper than walking the floor), falls, and its bans pile up. The Hollow's climb is proven by
  `prologue_ruins`, and walking the floor between the breaches works. Bot planning, not the level.

## Prologue (`prologue.json`) — done
- 4,333 solid parts and 520 see-through parts drawn, 11,225 collision boxes (9,297 terrain), 16 zones, 16 markers,
  40 rock props, 12 lights.
- Scenarios: `port_prologue` (loads, stands at the start, shots incl. an overhead of the yard and a boulder),
  `port_prologue_climb` (crate → ledge → annex roof, ladder → 14.2 m, up the drainpipe and onto the 27.2 m balcony),
  `port_prologue_models` (windows, the fence mesh, wall pocks, the mural, both wrecked cars, the pole line, a boulder
  and standing on it, a rock cluster, and each floor on the climb route).
- `--map`: every checkpoint reachable. The map tool follows ladders and pipes to the places beside their tops, and a
  climbable hold flush with a top makes that top grabbable (Editor/MapTool.cs, MapToolTests).
- level_lint: no findings (the rock props' collision is hidden now, under their models).
- Compared: `Art/shots/plan_prologue*.png` (from the dump) against `Art/shots/map_prologue/map.png` and the overhead
  shot: tower, yard, bus, truck, craters, hedgehogs and the pole line all line up. The plan uses the converter's own
  transform, so as an independent check of the rotations: the Cam_Pro1 marker's look vector points at the tower
  (cos 0.95 with the direction to it, tilted up 15° at a 36 m tower); a transposed rotation would point it away.

## Missing / lost (Prologue)
- **Window blockers are invisible walls, on purpose**: 7 `Tower/Blockers/WindowBlocker` parts (Transparency 1,
  CanCollide) cover the tower's faces so nobody climbs in or out of a window, as in Roblox. Where a window has glass
  you now see it; a broken window (shards only) or an empty frame still stops you with nothing drawn in it.
- Only 12 see-through parts collide (11 shards and 1 pane, top floors); all are drawn now.
- **Craters on slopes**: settled objects move as a whole and aren't tilted, so a flat crater on a dune's side still
  overhangs the downhill sand a little.
- **Pole cross-arms**: on the two 14° leaning poles the cross-arm sits ~0.4 m off the pole's line. That's in the dump
  (the converter's rotations put the lean toward the arm; a transposed reading would put it 1.5 m off).
- **Performance**: `--profile prologue.json` (10 s, flow bot, every look on): 3.8 ms a frame on average (budget 16.7),
  physics 0.1 ms; the worst frames are the level loading. Before the physics grid, the same run never finished.
- **Terrain caves/overhangs**: only the top surface is kept (10,109 of 67,512 columns in the crop have a gap under
  them). The baked terrain is not Relic's TerrainRenderer: that draws whole-metre plateaus of a TileMap and would
  stair-step Roblox's smooth dunes.
- **Charred** attribute (160 parts, the burnt look the story switches on) is kept only as the part's own colour.
- **PropKit meshes** aren't in the repo: BoulderA and RockCluster use our own rocks instead (see missing_meshes.md).
- Sky, fog, sun and atmosphere are placeholders for the Look slice (`world/_scene.txt` has the Roblox values).

## Other levels: not ported, on purpose
Jungle, Ambushed, Chapter3, Chapter5, Chapter6 and U1Coffin were built as recreations of Uncharted: Drake's Fortune's
chapters (Story.lua's header and chapter comments say so), so they stay out of the port whatever their geometry looks
like (coordinating session's decision, 2026-12-03). The converter stays general: a future original level is one
`LEVELS_CFG` entry (origin, terrain region, start checkpoint and marker) and a rerun. MeshParts in such a level are
baked as magenta boxes of their exact bounds and listed by `--mesh-report`.
Terrain: only region P (the one the Prologue's parts sit on) is converted.
