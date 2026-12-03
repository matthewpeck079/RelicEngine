// Models and animation: read .glb files directly, drive Blender headless, read the procedural rig.
import fs from "node:fs";
import path from "node:path";
import { walk, rel, readLines } from "../lib.mjs";

const BLENDER = "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe";
const COMP = { 5120: 1, 5121: 1, 5122: 2, 5123: 2, 5125: 4, 5126: 4 };
const NCOMP = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT2: 4, MAT3: 9, MAT4: 16 };

export function readGlb(file) {
  const buf = fs.readFileSync(file);
  if (buf.readUInt32LE(0) !== 0x46546c67) throw new Error(`${file} isn't a .glb`);
  let off = 12, json = null, bin = null;
  while (off < buf.length) {
    const len = buf.readUInt32LE(off), type = buf.readUInt32LE(off + 4);
    const data = buf.subarray(off + 8, off + 8 + len);
    if (type === 0x4e4f534a) json = JSON.parse(data.toString("utf8"));
    else if (type === 0x004e4942) bin = data;
    off += 8 + len;
  }
  return { json, bin };
}

/** Max of a float accessor, from min/max when present, else read from the BIN chunk. */
function accessorMax(g, i) {
  const a = g.json.accessors[i];
  if (a.max) return Math.max(...a.max);
  const bv = g.json.bufferViews[a.bufferView];
  if (!g.bin || a.componentType !== 5126) return NaN;
  let m = -Infinity;
  const stride = bv.byteStride || 4 * NCOMP[a.type];
  for (let k = 0; k < a.count; k++) m = Math.max(m, g.bin.readFloatLE((bv.byteOffset ?? 0) + (a.byteOffset ?? 0) + k * stride));
  return m;
}

function inspect(file) {
  const g = readGlb(file), j = g.json, out = [];
  const acc = j.accessors ?? [];
  let tris = 0, verts = 0;
  const lo = [Infinity, Infinity, Infinity], hi = [-Infinity, -Infinity, -Infinity];
  out.push(`asset: ${JSON.stringify(j.asset)}  scenes ${j.scenes?.length ?? 0}, nodes ${j.nodes?.length ?? 0}, meshes ${j.meshes?.length ?? 0}, materials ${j.materials?.length ?? 0}, textures ${j.textures?.length ?? 0}, images ${j.images?.length ?? 0}, skins ${j.skins?.length ?? 0}, animations ${j.animations?.length ?? 0}`);
  out.push("", "meshes:");
  (j.meshes ?? []).forEach((m, i) => {
    let mt = 0, mv = 0;
    const attrs = new Set(), mats = new Set();
    for (const p of m.primitives) {
      const pos = acc[p.attributes.POSITION];
      mv += pos?.count ?? 0;
      mt += (p.mode ?? 4) === 4 ? (p.indices != null ? acc[p.indices].count : pos?.count ?? 0) / 3 : 0;
      Object.keys(p.attributes).forEach((k) => attrs.add(k));
      if (p.material != null) mats.add(j.materials?.[p.material]?.name ?? p.material);
      if (pos?.min) for (let k = 0; k < 3; k++) { lo[k] = Math.min(lo[k], pos.min[k]); hi[k] = Math.max(hi[k], pos.max[k]); }
    }
    tris += mt; verts += mv;
    out.push(`  [${i}] ${m.name ?? "(unnamed)"}: ${m.primitives.length} primitive(s), ${mt} tris, ${mv} verts, attrs ${[...attrs].join(" ")}, materials ${[...mats].join(", ")}`);
  });
  out.push(`total: ${tris} triangles, ${verts} vertices`);
  if (isFinite(lo[0])) out.push(`bounds (mesh space, before node transforms): min [${lo.map((n) => n.toFixed(3))}] max [${hi.map((n) => n.toFixed(3))}] size [${hi.map((h, k) => (h - lo[k]).toFixed(3))}]`);
  if (j.materials?.length) {
    out.push("", "materials:");
    j.materials.forEach((m, i) => {
      const pbr = m.pbrMetallicRoughness ?? {};
      out.push(`  [${i}] ${m.name}: baseColor ${JSON.stringify(pbr.baseColorFactor ?? [1, 1, 1, 1])}${pbr.baseColorTexture ? ` texture ${pbr.baseColorTexture.index}` : ""}, metallic ${pbr.metallicFactor ?? 1}, roughness ${pbr.roughnessFactor ?? 1}${m.alphaMode ? `, alpha ${m.alphaMode}` : ""}${m.doubleSided ? ", double-sided" : ""}${m.normalTexture ? ", normal map" : ""}`);
    });
  }
  if (j.images?.length) out.push("", "images: " + j.images.map((im, i) => `[${i}] ${im.name ?? im.uri ?? "embedded"} ${im.mimeType ?? ""}`).join(", "));
  out.push("", "node tree:");
  const children = new Set((j.nodes ?? []).flatMap((n) => n.children ?? []));
  const tree = (i, d) => {
    const n = j.nodes[i];
    const bits = [n.mesh != null ? `mesh ${n.mesh}` : "", n.skin != null ? `skin ${n.skin}` : "", n.translation ? `t [${n.translation.map((x) => +x.toFixed(3))}]` : "", n.rotation ? `r [${n.rotation.map((x) => +x.toFixed(3))}]` : "", n.scale ? `s [${n.scale.map((x) => +x.toFixed(3))}]` : ""].filter(Boolean);
    out.push(`${"  ".repeat(d + 1)}${i}: ${n.name ?? "(node)"} ${bits.join(", ")}`);
    if (d < 12) for (const c of n.children ?? []) tree(c, d + 1);
  };
  (j.nodes ?? []).forEach((_, i) => { if (!children.has(i)) tree(i, 0); });
  for (const [i, s] of (j.skins ?? []).entries()) out.push("", `skin [${i}] ${s.name ?? ""}: ${s.joints.length} joints: ${s.joints.map((k) => j.nodes[k].name).join(", ")}`);
  for (const [i, an] of (j.animations ?? []).entries()) {
    const dur = Math.max(0, ...an.samplers.map((s) => accessorMax(g, s.input)).filter(isFinite));
    const targets = [...new Set(an.channels.map((c) => `${j.nodes[c.target.node]?.name}.${c.target.path}`))];
    out.push("", `animation [${i}] ${an.name ?? ""}: ${dur.toFixed(3)} s, ${an.channels.length} channels, frames ${acc[an.samplers[0]?.input]?.count ?? "?"}: ${targets.slice(0, 40).join(", ")}${targets.length > 40 ? "..." : ""}`);
  }
  return out.join("\n");
}

function modelFile(ctx, name) {
  if (/[\\/]/.test(name) || name.endsWith(".glb")) { const p = ctx.inRoot(name); if (fs.existsSync(p)) return p; }
  const hit = walk(path.join(ctx.root, "Content", "Models"), ctx.root).find((f) => path.basename(f, ".glb") === name.replace(/\.glb$/, ""));
  if (!hit) throw new Error(`No model ${name} in Content/Models`);
  return hit;
}

async function blender(ctx, script, args = [], { only, timeoutSec = 900, cwd } = {}) {
  if (!fs.existsSync(BLENDER)) throw new Error(`Blender not found at ${BLENDER}`);
  let n = 0;   // progress: each line the build scripts log ("[assets] ...") is a step
  const onLine = (l) => { if (/^\[\w+\]/.test(l)) ctx.progress?.(++n, undefined, l); };
  return ctx.run(BLENDER, ["--background", "--factory-startup", "--python", script, ...(args.length ? ["--", ...args] : [])],
    { cwd: cwd ?? path.join(ctx.root, "Art"), timeoutSec, env: only ? { RELIC_ONLY: only } : {}, onLine });
}

const tail = (r, n = 80) => (r.stdout + (r.stderr ? "\n[stderr]\n" + r.stderr : "")).split(/\r?\n/).filter((l) => l.trim()).slice(-n).join("\n");

const RENDER_PY = String.raw`
import bpy, sys, math, json
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
glb, out, views, engine, res = a[0], a[1], json.loads(a[2]), a[3], int(a[4])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
# Only meshes that render: the glTF importer adds a hidden icosphere as the bone display shape.
objs = [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.hide_render and o.visible_get() and not o.users_collection[0].name.startswith("glTF_not_exported")]
objs = [o for o in objs if not any(b.custom_shape == o for a in bpy.data.objects if a.type == "ARMATURE" for b in a.pose.bones)] or objs
if not objs: raise SystemExit("no meshes in " + glb)
dg = bpy.context.evaluated_depsgraph_get()
# Bounds from the evaluated (skinned, posed) vertices: an armature's bound_box can be far off.
pts = [o.matrix_world @ v.co for o in objs for v in o.evaluated_get(dg).to_mesh().vertices]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
center, size = (lo + hi) / 2, max(hi - lo) * 1.15
sc = bpy.context.scene
sc.render.resolution_x = sc.render.resolution_y = res
sc.render.film_transparent = False
try: sc.render.engine = "BLENDER_EEVEE" if engine == "eevee" else "BLENDER_WORKBENCH"
except Exception: sc.render.engine = "BLENDER_WORKBENCH"
if sc.render.engine == "BLENDER_WORKBENCH":
    sc.display.shading.light = "STUDIO"; sc.display.shading.show_shadows = True
    # The project's models carry their colours as vertex colours (COLOR_0), materials are mostly white.
    sc.display.shading.color_type = "VERTEX" if any(len(o.data.color_attributes) for o in objs) else "MATERIAL"
world = bpy.data.worlds.new("w"); sc.world = world; world.color = (0.35, 0.37, 0.4)
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 3; sun.rotation_euler = (math.radians(50), 0, math.radians(30)); sc.collection.objects.link(sun)
fill = bpy.data.objects.new("fill", bpy.data.lights.new("fill", "SUN")); fill.data.energy = 1; fill.rotation_euler = (math.radians(70), 0, math.radians(210)); sc.collection.objects.link(fill)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); cam.data.lens = 50; sc.collection.objects.link(cam); sc.camera = cam
for name, yaw, pitch in views:
    d = size * 1.6 + 0.5
    y, p = math.radians(yaw), math.radians(pitch)
    # glTF imports Y-up as Blender Z-up; yaw 0 = looking at the model's front (-Y in Blender = glTF +Z)
    cam.location = center + Vector((math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p))) * d
    cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = out + "_" + name + ".png"
    bpy.ops.render.render(write_still=True)
    print("RENDERED", sc.render.filepath)
print("SIZE", [round(v, 3) for v in (hi - lo)])
`;

const VIEWS = { front: [0, 10], side: [90, 10], back: [180, 10], three_quarter: [45, 25], top: [0, 89] };

export default [
  {
    name: "model_list",
    description: "Every model in Content/Models: file, size, last change. Then model_inspect one.",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      const list = walk(path.join(ctx.root, "Content", "Models"), ctx.root).filter((f) => f.endsWith(".glb")).sort();
      return { text: list.map((f) => { const s = fs.statSync(f); return `${rel(ctx.root, f).padEnd(48)} ${(s.size / 1024).toFixed(0).padStart(6)} KB  ${s.mtime.toISOString().slice(0, 16)}`; }).join("\n") };
    },
  },
  {
    name: "model_inspect",
    description: "Read a .glb directly: meshes with triangle/vertex counts and attributes, bounds, materials (base color, textures, alpha), the node tree with transforms, skins with joint names, animations with duration and channels. Name (e.g. explorer) or path.",
    inputSchema: { type: "object", required: ["model"], properties: { model: { type: "string" } } },
    async run(a, ctx) { const f = modelFile(ctx, a.model); return { text: `${rel(ctx.root, f)} (${(fs.statSync(f).size / 1024).toFixed(0)} KB)\n${inspect(f)}` }; },
  },
  {
    name: "blender_run",
    description: "Run a Blender Python (bpy) script headless (Blender 5.2, factory settings): either an Art/*.py file by name, or inline code (written to a temp file). Full control to model, rig, animate and export (bpy.ops.export_scene.gltf). args go after --; only sets RELIC_ONLY. Returns the tail of Blender's output.",
    inputSchema: { type: "object", properties: {
      script: { type: "string", description: "Art/<name>.py, e.g. build_assets.py" }, code: { type: "string", description: "inline Python instead" },
      args: { type: "array", items: { type: "string" } }, only: { type: "string" }, timeout: { type: "integer", description: "seconds (default 900)" },
      lines: { type: "integer", description: "output lines to return (default 80)" } } },
    async run(a, ctx) {
      let file;
      if (a.code) { file = path.join(ctx.scratch, `blender_${Date.now()}.py`); fs.writeFileSync(file, a.code); }
      else if (a.script) { file = ctx.inRoot(path.join("Art", path.basename(a.script))); if (!fs.existsSync(file)) throw new Error(`No ${a.script} in Art/`); }
      else throw new Error("give script or code");
      const r = await blender(ctx, file, a.args ?? [], { only: a.only, timeoutSec: a.timeout ?? 900 });
      const bad = r.code !== 0 || /Traceback \(most recent call last\)|Error:/.test(r.stdout + r.stderr);
      return { text: `blender exit ${r.code}${r.timedOut ? " (timed out)" : ""}\n${tail(r, a.lines ?? 80)}`, isError: bad };
    },
  },
  {
    name: "model_build",
    description: "Rebuild models with the project's Blender scripts: assets (build_assets.py: rocks, trees, props, boat), foliage (build_foliage.py), explorer (build_explorer.py: the player). only = comma-separated model names.",
    inputSchema: { type: "object", required: ["which"], properties: { which: { type: "string", enum: ["assets", "foliage", "explorer"] }, only: { type: "string" }, timeout: { type: "integer" } } },
    async run(a, ctx) {
      const file = path.join(ctx.root, "Art", `build_${a.which}.py`);
      if (a.only) a.only.split(",").forEach((n) => ctx.safeName(n.trim()));
      const r = await blender(ctx, file, [], { only: a.only, timeoutSec: a.timeout ?? 1800 });
      return { text: `build_${a.which}.py exit ${r.code}${r.timedOut ? " (timed out)" : ""}\n${tail(r)}`, isError: r.code !== 0 || /Traceback/.test(r.stdout + r.stderr) };
    },
  },
  {
    name: "model_render",
    description: "Render a .glb in Blender headless from front, side, back, three_quarter and/or top (or custom [name, yaw, pitch] views) to Art/shots/mcp_models/<name>_<view>.png. engine workbench (fast, default) or eevee.",
    inputSchema: { type: "object", required: ["model"], properties: {
      model: { type: "string" }, views: { type: "array", items: {}, description: 'e.g. ["front","side"] or [["low", 30, -10]]' },
      engine: { type: "string", enum: ["workbench", "eevee"] }, size: { type: "integer", description: "pixels (default 512)" } } },
    async run(a, ctx) {
      const f = modelFile(ctx, a.model);
      const name = path.basename(f, ".glb");
      const views = (a.views ?? ["front", "side", "three_quarter"]).map((v) => (Array.isArray(v) ? [ctx.safeName(String(v[0])), +v[1], +v[2]] : [v, ...(VIEWS[v] ?? (() => { throw new Error(`unknown view ${v}: ${Object.keys(VIEWS).join(", ")}`); })())]));
      const outDir = path.join(ctx.root, "Art", "shots", "mcp_models");
      fs.mkdirSync(outDir, { recursive: true });
      const script = path.join(ctx.scratch, "render_glb.py");
      fs.writeFileSync(script, RENDER_PY);
      const r = await blender(ctx, script, [f, path.join(outDir, name), JSON.stringify(views), a.engine ?? "workbench", String(a.size ?? 512)], { timeoutSec: 600 });
      const images = views.map(([v]) => path.join(outDir, `${name}_${v}.png`)).filter((p) => fs.existsSync(p));
      return { text: `${(r.stdout.match(/^SIZE .*/m) ?? [""])[0]}\nexit ${r.code}${images.length < views.length ? "\n" + tail(r, 40) : ""}`, images, isError: images.length === 0 };
    },
  },
  {
    name: "anim_catalog",
    description: "Every real mocap clip we have (Quaternius UAL1 and UAL2, Mesh2Motion in Art/mocap), to pick a new move from real motion: " +
      "source, seconds, loop, ground speed m/s (hips travel, or an in-place clip's planted-toe slide) and lint scores (foot slide cm, below ground cm, " +
      "joint degrees past a human range, jerk). query = words to match in clip or file names (any word). Built once into Art/mocap/catalog.json (refresh to rebuild, ~5 min). " +
      "Then anim_strip to see one.",
    inputSchema: { type: "object", properties: { query: { type: "string" }, refresh: { type: "boolean" }, max: { type: "integer", description: "rows (default 80)" } } },
    async run(a, ctx) {
      const json = path.join(ctx.root, "Art", "mocap", "catalog.json");
      if (a.refresh || !fs.existsSync(json)) {
        const r = await blender(ctx, path.join(ctx.root, "Art", "anim_catalog.py"), ["list"], { timeoutSec: 1500 });
        if (!fs.existsSync(json)) return { text: `catalogue failed\n${tail(r, 40)}`, isError: true };
      }
      const rows = JSON.parse(fs.readFileSync(json, "utf8"));
      const words = (a.query ?? "").toLowerCase().split(/\s+/).filter(Boolean);
      const hit = rows.filter((r) => !words.length || words.some((w) => `${r.clip} ${r.source}`.toLowerCase().includes(w)));
      const line = (r) => `${path.basename(r.source).padEnd(34)} ${r.clip.padEnd(30)} ${String(r.seconds).padStart(5)}s ${r.loop ? "loop" : "    "} ` +
        `${String(r.speed).padStart(5)} m/s  slide ${r.slide_cm}  below ${r.below_cm}  ${r.joint_over > 0 ? `joint +${r.joint_over} ${r.joint_at.split(" ")[0]}` : "joints ok"}  jerk ${r.jerk}`;
      return { text: `${hit.length} of ${rows.length} clips${words.length ? ` matching ${words.join("/")}` : ""}\n` + hit.slice(0, a.max ?? 80).map(line).join("\n") };
    },
  },
  {
    name: "anim_strip",
    description: "See a mocap clip on its own skeleton: Blender films it (side, front or back) as one strip of evenly spaced frames, with a ground plane. " +
      "clip = its name from anim_catalog (source found there), or give source (a .glb/.fbx path) for any file, e.g. Content/Models/explorer_full.glb to see a fitted clip.",
    inputSchema: { type: "object", required: ["clip"], properties: {
      clip: { type: "string" }, source: { type: "string" }, tiles: { type: "integer", description: "default 8" },
      view: { type: "string", enum: ["side", "front", "back"] } } },
    async run(a, ctx) {
      let src = a.source ? ctx.inRoot(a.source) : null;
      if (!src) {
        const json = path.join(ctx.root, "Art", "mocap", "catalog.json");
        if (!fs.existsSync(json)) throw new Error("no catalogue yet: run anim_catalog first, or give source");
        const row = JSON.parse(fs.readFileSync(json, "utf8")).find((r) => r.clip.toLowerCase() === a.clip.toLowerCase());
        if (!row) throw new Error(`no clip ${a.clip} in the catalogue`);
        src = path.join(ctx.root, "Art", row.source);
      }
      const out = path.join(ctx.root, "Art", "shots", "anim_catalog", `${ctx.safeName(a.clip)}_${a.view ?? "side"}.png`);
      fs.mkdirSync(path.dirname(out), { recursive: true });
      const r = await blender(ctx, path.join(ctx.root, "Art", "anim_catalog.py"), ["sheet", src, a.clip, out, String(a.tiles ?? 8), a.view ?? "side"], { timeoutSec: 600 });
      const ok = fs.existsSync(out) && r.code === 0;
      return { text: ok ? (r.stdout.match(/^\[catalog\] wrote .*/m) ?? [""])[0] : tail(r, 30), images: ok ? [out] : [], isError: !ok };
    },
  },
  {
    name: "anim_lint",
    description: "Score clips for what makes motion read as fake (Art/anim_lint.py in Blender): foot slide on planted feet, feet below ground, the worst joint past a human range, " +
      "jerk (sudden acceleration changes of hips and hands), balance (standing clips: centre of mass outside the feet), loop seam. model = a Content/Models name or a path; clips = which (default all).",
    inputSchema: { type: "object", required: ["model"], properties: { model: { type: "string" }, clips: { type: "array", items: { type: "string" } }, loop: { type: "boolean" } } },
    async run(a, ctx) {
      const f = /\.(fbx|bvh)$/i.test(a.model) ? ctx.inRoot(a.model) : modelFile(ctx, a.model);
      const r = await blender(ctx, path.join(ctx.root, "Art", "anim_lint.py"), [f, ...(a.clips ?? []), ...(a.loop ? ["--loop"] : [])], { timeoutSec: 900 });
      const lines = (r.stdout.match(/^\[lint\].*/gm) ?? []);
      return { text: lines.length ? lines.join("\n") : tail(r, 30), isError: !lines.length };
    },
  },
  {
    name: "anim_rig",
    description: "How characters are animated, from the code: procedural IK posing in Game/CharacterRig.cs (no animation clips). The CharacterMotion and RigBone enums, the CharacterInput fields the brain fills in, every method with its line, what each motion does (switch cases), the tunable constants, and the bone names Game/SkinnedBody.cs maps onto the skinned model.",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      const rig = readLines(path.join(ctx.root, "Game", "CharacterRig.cs"));
      const out = [];
      const block = (re) => { const i = rig.findIndex((l) => re.test(l)); if (i < 0) return []; const o = []; for (let k = i; k < rig.length; k++) { o.push(`  ${k + 1}: ${rig[k]}`); if (/^\s*}/.test(rig[k]) || (k === i && /}\s*$/.test(rig[k]))) break; } return o; };
      out.push("== CharacterMotion / RigBone", ...rig.map((l, i) => [l, i]).filter(([l]) => /\benum\s+(CharacterMotion|RigBone)\b/.test(l)).map(([l, i]) => `  ${i + 1}: ${l.trim()}`));
      out.push("", "== CharacterInput (what the brain tells the body)", ...block(/struct\s+CharacterInput/));
      out.push("", "== Constants and tunables");
      // Class-level only (4-space indent): locals inside the posing methods are noise here.
      rig.forEach((l, i) => { if (/^ {4}(public |private |internal )?(static )?(const |readonly )?(float|int|bool)\s+\w+\s*=/.test(l)) out.push(`  ${i + 1}: ${l.trim()}`); });
      out.push("", "== Methods");
      rig.forEach((l, i) => { if (/^\s*(public|private|internal|static|void|Vector3|float|bool)\b[^=;]*\([^;]*\)\s*(\{|=>|$)/.test(l) && !/^\s*(if|while|for|return)\b/.test(l)) out.push(`  ${i + 1}: ${l.trim().slice(0, 150)}`); });
      out.push("", "== Per motion (case CharacterMotion.X)");
      rig.forEach((l, i) => { if (/case\s+CharacterMotion\.\w+/.test(l) || /CharacterMotion\.\w+\s*(=>|\?)/.test(l)) out.push(`  ${i + 1}: ${l.trim().slice(0, 160)}`); });
      const sk = readLines(path.join(ctx.root, "Game", "SkinnedBody.cs"));
      const bi = sk.findIndex((l) => /BoneNames\s*=/.test(l));
      if (bi >= 0) { out.push("", "== SkinnedBody.BoneNames (model bone for each RigBone)"); for (let k = bi; k < sk.length; k++) { out.push(`  ${k + 1}: ${sk[k].trim()}`); if (/;\s*$/.test(sk[k])) break; } }
      return { text: out.join("\n") };
    },
  },
  {
    name: "anim_poses",
    description: "Run the game's pose sheet (--poses): every character pose rendered by the real engine into Art/shots/mcp_poses. The game is used here to test how the rig looks.",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      await ctx.buildGame();
      const out = path.join(ctx.root, "Art", "shots", "mcp_poses");
      fs.rmSync(out, { recursive: true, force: true });
      const r = await ctx.game(["--poses", out], { timeoutSec: 300 });
      const images = fs.existsSync(out) ? fs.readdirSync(out).filter((f) => f.endsWith(".png")).map((f) => path.join(out, f)) : [];
      return { text: `exit ${r.code}, ${images.length} pose pictures\n${(r.stdout + r.stderr).split(/\r?\n/).filter((l) => l.trim() && !/^INFO:/.test(l)).slice(-20).join("\n")}`, images, isError: r.code !== 0 };
    },
  },
  {
    name: "anim_watch",
    description: "Watch a move as an animation: the real game plays it and films the player from the side (or any angle) as a motion strip (frames in rows, with times), plus a state timeline and trace summary (airtime, peak height, speed). " +
      "move = idle | walk | run | sprint | jump | running_jump | sprint_jump, or your own scenario lines in `moves` (the camera is at the player's left, so 'left' = the player's forward). " +
      "Change a GameSettings number for this run with set: {JumpVelocity: 8.2} to compare. The game is used here to test how the animation looks.",
    inputSchema: {
      type: "object",
      properties: {
        move: { type: "string", enum: ["idle", "walk", "run", "sprint", "jump", "running_jump", "sprint_jump"] },
        moves: { type: "string", description: "scenario lines instead of a preset" },
        level: { type: "string", description: "default test_level.json" },
        at: { type: "string", description: "'spawn', 'x y z' or 'tag <name>' (default spawn)" },
        angle: { type: "number", description: "camera degrees round the player: 0 behind, 90 their left (default), 180 front" },
        distance: { type: "number", description: "camera distance, default 4" },
        every: { type: "number", description: "every Nth frame in the strip (default 3 = 20 a second)" },
        set: { type: "object", description: "GameSettings numbers for this run, {Name: value}" },
      },
    },
    async run(a, ctx) {
      const presets = {
        idle: "wait 1.5",
        walk: "hold left\nwait 1.5\nrelease all\nwait 0.5",
        run: "hold left run\nwait 1.5\nrelease all\nwait 0.6",
        sprint: "hold left run\nwait 2\nrelease all\nwait 0.6",
        jump: "wait 0.2\npress jump\nwait 1.4",
        running_jump: "hold left run\nwait 1\npress jump\nwait 1.4\nrelease all\nwait 0.4",
        sprint_jump: "hold left run\nwait 1.5\npress jump\nwait 1.6\nrelease all\nwait 0.4",
      };
      const moves = a.moves ?? presets[a.move ?? "run"];
      if (!moves) throw new Error(`move is one of ${Object.keys(presets).join(", ")}, or give moves`);
      const level = a.level ?? "test_level.json";
      if (!/^[A-Za-z0-9_-]+\.json$/.test(level)) throw new Error(`"${level}" isn't a level file name`);
      const sets = Object.entries(a.set ?? {}).map(([k, v]) => { ctx.safeName(k); if (!/^-?[\d.]+$|^(true|false)$/.test(String(v))) throw new Error(`set ${k}: ${v} isn't a number`); return `set ${k} ${v}`; });
      const script = [`level ${level}`, ...sets, `at ${a.at ?? "spawn"}`, "wait 0.3", `camera ${a.angle ?? 90} 0.12 ${a.distance ?? 4}`, "wait 0.2",
        `record anim every ${Math.max(1, Math.round(a.every ?? 3))}`, "trace anim", ...moves.split(/\r?\n/), "stop", "events anim_events"].join("\n");
      await ctx.buildGame();
      const out = path.join(ctx.root, "Art", "shots", "mcp_anim");
      fs.rmSync(out, { recursive: true, force: true });
      fs.mkdirSync(ctx.scratch, { recursive: true });
      const file = path.join(ctx.scratch, "anim_watch.txt");
      fs.writeFileSync(file, script + "\n");
      const r = await ctx.game(["--scenario", file, "--out", out], { timeoutSec: 300 });
      const report = fs.existsSync(path.join(out, "scenario_report.txt")) ? fs.readFileSync(path.join(out, "scenario_report.txt"), "utf8") : "(no report)";
      const states = fs.existsSync(path.join(out, "anim_events.csv"))
        ? fs.readFileSync(path.join(out, "anim_events.csv"), "utf8").split(/\r?\n/).filter((l) => /,state,/.test(l)).map((l) => { const c = l.split(","); return `  ${c[1]}s  ${c.slice(4).join(",").replace(/^"|"$/g, "")}`; })
        : [];
      const images = ["anim.png"].map((f) => path.join(out, f)).filter((f) => fs.existsSync(f));
      return { text: `exit ${r.code}\nstate changes:\n${states.join("\n") || "  (none)"}\n\n${report.trim()}\n\nscript:\n${script}`, images, isError: r.code !== 0 };
    },
  },
];
