# Style sheet: the prologue building's high-detail models

Every model built for the prologue block (the war-damaged Tehran apartment block you start in, its stairwell, the
floors you pass and the corner shop on its ground floor) follows this sheet so the pieces match.

## The place
- A 1970s ten-storey concrete-frame apartment block in a poor part of Tehran: plastered and painted walls, terrazzo and
  cheap ceramic floors, travertine and yellow-brown brick outside, steel-framed windows, a corner food shop downstairs.
- It is a war zone: a rocket has just hit the block, and there has been fighting in the street. Damage is heavy but
  believable, the way photos of shelled cities look: grey dust on everything, soot above burnt openings, bullet strikes
  (round chips through the paint to grey plaster and brick, pocked in bursts), cracked and spalled plaster, broken glass,
  fallen ceiling, concrete rubble with bent rebar, cables hanging. Nothing cartoonish, no neat piles, no clean breaks.
- Palette: dusty warm greys and beiges, faded paint (pale green, blue-grey, cream), soot black, rust brown, concrete
  grey, brick ochre. Small saturated accents only (a red rug, a blue plastic jug). No glowing or emissive surfaces.

## Units, axes, export
- Metres, real sizes. Blender z up. The model stands on z = 0, centred on its footprint, its front facing -y.
- A wall decal (bullet strikes, scorch, cracks) is a thin panel (1-2 cm) whose visible face faces -y; a floor decal
  (scatter, scorch) lies flat, 0.5-2 cm high. Decals cut their outline with the albedo's alpha (the engine discards
  alpha below 0.45): material(..., cutout=True) with an RGBA PNG.
- Build script: Art/hq/build_<name>.py using Art/hq/hq_kit.py (see its header). Output Content/Models/<model>.glb
  through K.finish(); textures you make go in Art/hq_textures/<name>/. Run: /home/claude/bvenv/bin/python Art/hq/build_<name>.py
- Fixed random seeds: a rerun builds the same model.

## Detail and budget
- Real geometry for every form you can see from 1-2 m (chunks, bent bars, folds, chipped edges, bevelled corners);
  fine relief (pores, grain, hairline cracks, weave) in normal maps.
- Each material's part of a model must stay under 65k vertices (hard: raylib's 16-bit indices); finish() splits big
  materials and refuses over-limit parts. Aim for 5k-60k vertices for a whole model; scatter models can go to ~120k.
- Texel density: about 512 px per metre on big surfaces, 1024 px per metre on small props. 1024 or 2048 px textures.
- Textures are made procedurally with numpy and PIL (pip installed; the asset sites are blocked here): albedo sRGB,
  normal maps OpenGL style (+y green up), tileable where they repeat. Albedo values stay in a believable range
  (no pure black or white; dust lifts darks).
- Optionally K.bake_ao() for self-shadowing in the vertex colours (subdivide big flat faces first so it has vertices).

## Rules
- Touch only your own files: Art/hq/build_<name>.py, Art/hq_textures/<name>/, Content/Models/<model>.glb and
  Art/hq/sizes/<model>.json. Never edit build_city.py, furniture.json, the levels or anyone else's model.
- Use K.start() with the default single thread: many models are built at once on four cores.
- Check your own previews (K.preview) and fix what looks wrong before you finish.

## Round 2: real materials, real weight (this replaces "textures are procedural")

The first round read as computer-made: noise patterns standing in for materials, clip-art prints,
identical repeated pieces, nothing sagging or touching the floor. Every model now follows this:

- **Real scans for every surface.** Base each material on a CC0 photo scan from
  `python3 /home/claude/cc0/cc0.py` (find / files / get / ref). It serves Poly Haven and ambientCG
  textures and Poly Haven scanned models, checksum-checked, cached in /home/claude/cc0/assets/.
  Use the scan's `diff` as albedo and `nor_gl` as the normal map. Procedural noise is only allowed
  as a mask that blends between scans (where dust settles, where paint flaked); never as the
  visible surface itself. Prints and patterns only from scans.
- **Start from a scanned model where one exists** (polyhaven-models-*: armchairs, sofas, bags,
  lights, cables, barrels, jerrycans...) and damage it, rather than modelling from boxes.
- **No repeats.** No two pieces of a set identical: vary size, proportion, rotation, and deform
  each one (bend, slump, squash, twist).
- **Weight and contact.** Soft things sag and slump onto what's below; heavy things settle and
  sink slightly into debris; everything touches the floor or its support, with dust and fines
  gathered at the contact line. Nothing floats.
- **Dirt follows the shape.** Dust on upward-facing surfaces (by normal) and in crevices (by AO),
  soot rising above a burn source, grime where hands and floors touch. Drive these masks from the
  geometry (normal, AO, height) and bake them into the albedo or vertex colour.
- **Engine reads only albedo + OpenGL normal (+ vertex colour).** Bake AO and any roughness
  character you need into the albedo. Textures max 2048 on big pieces, 1024 on small; keep JPEG
  where the scan is JPEG so the .glb stays small (aim under 15 MB).
- **Review against reference, every model.** Make a side-by-side at
  /mnt/project-files/relic_shop/hq/review/<model>_vs_ref.jpg: your Cycles render on the left, the
  real scan photo(s) you used (the `diff` map crop and/or `ref` preview) on the right, same rough
  scale. Judge it harshly: if any part reads as procedural, CG-perfect, clip-art or AI-made,
  redo that part. Say honestly in your report what still looks off.
