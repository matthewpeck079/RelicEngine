# Pragmatic Game Developer — every tip and how to set it up

Nov 27, 2026 · @matthew

## How to use this

The channel has 41 uploads, but they reduce to 23 unique lessons: most Shorts are vertical re-cuts of a long video. I read the transcript of every one (the pathfinding Short has no narration, so I used its description). Each entry below gives the tip, then a setup you can follow, then code for Godot (GDScript), Roblox (Luau) and your Relic Engine (plain C# with System.Numerics).

Duplicates I folded in: "Why does a hit feel good?" and "How a sword hit gets satisfying" are the juice video; "How a game paints every pixel" is the triangles video; "Why you got hit behind cover" is lag compensation; "How a game skips 90% of a town" is culling; "No one taught this car to drive" is the neuroevolution video; "Build Multiplayer, One Fix at a Time" is the lockstep video.

The setup steps are my own engineering write-ups of each technique, not code from the videos, so tune the numbers to your game.

## Game feel

### Your game works. Why does it feel dead? (juice)

**The tip:** "Juice" is everything the game does to answer the player when they act. It never changes the rules, only how they feel. Add six layers to one hit: flash, knockback, sound, hit-stop, screen shake, particles. Then size the feedback to how much the hit matters, because too much juice hides the thing it was meant to show.

**How to set it up:**

1. Put every hit through one function, e.g. `on_hit(target, damage, direction, is_kill)`, so all feedback lives in one place.
2. **Hit flash:** turn the target pure white for 2–4 frames (about 0.05 s). Godot 3D: a shader `uniform float flash` mixed into ALBEDO; Godot 2D: `modulate`. Roblox: parent a `Highlight` with white `FillColor`, `FillTransparency = 0`, destroy it after 0.05 s.
3. **Knockback:** push the target along `direction` with an impulse, plus a quick squash (scale y down, x/z up) that springs back on landing.
4. **Sound:** two sounds, a whoosh when the swing starts and a wet impact on contact. Randomise pitch ±5–10% so repeats don't sound robotic.
5. **Hit-stop:** freeze the game for 3–6 frames at the moment of impact. Godot: set `Engine.time_scale = 0.0`, then `await get_tree().create_timer(0.06, true, false, true).timeout` (the last `true` makes the timer ignore time scale), then set it back to 1.0. Roblox can't pause physics globally, so freeze only the attacker's and target's `AnimationTrack`s with `AdjustSpeed(0)` and restore them.
6. **Screen shake:** offset the camera a few pixels or centimetres *in the hit direction*, decaying to zero over about 0.15 s. A common pattern is a `trauma` value (0–1) that decays each frame, with `offset = max_offset * trauma² * noise(time)`.
7. **Particles:** a short burst at the contact point, plus decals that **stay** on the ground so the fight leaves a mark.
8. **Match the juice to the hit:** scale flash length, shake strength, hit-stop frames and particle count by damage. Give the killing blow everything (longer, bigger, louder). Keep these numbers in one settings table so you can tune them.

**Godot (GDScript):** an autoload scene `Juice` (process mode Always, so it keeps running during hit-stop) with a `HitSound` AudioStreamPlayer child.

```gdscript
# juice.gd
extends Node
const BURST := preload("res://fx/slime_burst.tscn")   # one-shot GPUParticles2D
var trauma := 0.0

func hit(target: Node2D, damage: float, dir: Vector2, is_kill: bool) -> void:
	var s := 1.0 if is_kill else clampf(damage / 20.0, 0.2, 0.6)
	var sprite: CanvasItem = target.get_node("Sprite2D")
	# 1. flash (flash.gdshader below)
	var mat := sprite.material as ShaderMaterial
	mat.set_shader_parameter("flash", 1.0)
	get_tree().create_timer(0.05 + 0.05 * s, true, false, true).timeout.connect(
		func(): mat.set_shader_parameter("flash", 0.0))
	# 2. knockback + squash
	if target is CharacterBody2D:
		target.velocity += dir * (150.0 + 300.0 * s)
	sprite.scale = Vector2(1.0 + 0.25 * s, 1.0 - 0.25 * s)
	create_tween().tween_property(sprite, "scale", Vector2.ONE, 0.2).set_trans(Tween.TRANS_ELASTIC).set_ease(Tween.EASE_OUT)
	# 3. sound with pitch variation
	$HitSound.pitch_scale = randf_range(0.92, 1.08)
	$HitSound.play()
	# 4. hit-stop
	hit_stop(6 if is_kill else 3)
	# 5. screen shake
	trauma = minf(1.0, trauma + 0.3 + 0.5 * s)
	# 6. particles
	var p: GPUParticles2D = BURST.instantiate()
	p.global_position = target.global_position
	p.rotation = dir.angle()
	get_tree().current_scene.add_child(p)
	p.emitting = true

func hit_stop(frames: int) -> void:
	Engine.time_scale = 0.0
	await get_tree().create_timer(frames / 60.0, true, false, true).timeout   # ignores time scale
	Engine.time_scale = 1.0

func _process(delta: float) -> void:
	trauma = maxf(0.0, trauma - delta * 1.5)
	var cam := get_viewport().get_camera_2d()
	if cam:
		cam.offset = Vector2(randf_range(-1, 1), randf_range(-1, 1)) * 8.0 * trauma * trauma
```

```glsl
// flash.gdshader
shader_type canvas_item;
uniform float flash = 0.0;
void fragment() {
	vec4 c = texture(TEXTURE, UV);
	COLOR = vec4(mix(c.rgb, vec3(1.0), flash), c.a);
}
```

**Roblox (Luau):** damage and knockback on the server, all the feel on the client.

```lua
-- Server, after validating the hit:
-- root:ApplyImpulse(dir.Unit * root.AssemblyMass * (20 + 40 * s))
-- HitRemote:FireAllClients(targetModel, damage, dir, isKill)

-- ReplicatedStorage/Juice.lua (required by a LocalScript that listens to HitRemote)
local RunService = game:GetService("RunService")
local Debris = game:GetService("Debris")
local Juice = {}
local trauma = 0

function Juice.Hit(target: Model, damage: number, dir: Vector3, isKill: boolean)
	local s = if isKill then 1 else math.clamp(damage / 20, 0.2, 0.6)
	local root = target.PrimaryPart :: BasePart
	-- 1. flash
	local h = Instance.new("Highlight")
	h.FillColor, h.FillTransparency, h.OutlineTransparency = Color3.new(1, 1, 1), 0, 1
	h.Parent = target
	Debris:AddItem(h, 0.05 + 0.05 * s)
	-- 3. sound
	local snd = script.HitSound:Clone()
	snd.PlaybackSpeed = 0.92 + math.random() * 0.16
	snd.Parent = root
	snd:Play()
	Debris:AddItem(snd, 2)
	-- 4. hit-stop: freeze the target's animations for a few frames
	local animator = target:FindFirstChildWhichIsA("Animator", true)
	if animator then
		local tracks = animator:GetPlayingAnimationTracks()
		for _, t in tracks do t:AdjustSpeed(0) end
		task.delay((if isKill then 6 else 3) / 60, function()
			for _, t in tracks do t:AdjustSpeed(1) end
		end)
	end
	-- 5. shake
	trauma = math.min(1, trauma + 0.3 + 0.5 * s)
	-- 6. particles
	local att = Instance.new("Attachment")
	att.Parent = root
	local fx = script.SlimeBurst:Clone() :: ParticleEmitter
	fx.Parent = att
	fx:Emit(math.floor(8 + 24 * s))
	Debris:AddItem(att, 2)
end

RunService:BindToRenderStep("Shake", Enum.RenderPriority.Camera.Value + 1, function(dt)
	trauma = math.max(0, trauma - dt * 1.5)
	local a, t = 0.3 * trauma * trauma, os.clock() * 25
	workspace.CurrentCamera.CFrame *= CFrame.new(math.noise(t) * a, math.noise(t + 100) * a, 0)
end)

return Juice
```

**C# (Relic Engine):** one `Juice` service that every hit calls. Hit-stop works by scaling the delta time your systems use, so the timer itself runs on unscaled time.

```csharp
public sealed class Juice
{
    public float TimeScale { get; private set; } = 1f;
    float _hitStopLeft, _trauma;
    readonly Random _rng = new();

    // Call once per frame with real (unscaled) dt; pass dt * TimeScale to gameplay.
    public void Update(float realDt)
    {
        if (_hitStopLeft > 0f) { _hitStopLeft -= realDt; TimeScale = _hitStopLeft > 0f ? 0f : 1f; }
        _trauma = MathF.Max(0f, _trauma - realDt * 1.5f);
    }

    public void OnHit(Entity target, float damage, Vector3 dir, bool isKill)
    {
        float s = isKill ? 1f : Math.Clamp(damage / 20f, 0.2f, 0.6f); // size feedback to the hit
        target.FlashTimer = 0.05f + 0.05f * s;          // shader reads this: mix(albedo, white, flash)
        target.Velocity += dir * (3f + 6f * s);          // knockback
        target.Squash = 0.25f * s;                       // springs back in the entity update
        Audio.Play("hit_impact", pitch: 1f + ((float)_rng.NextDouble() - 0.5f) * 0.15f);
        _hitStopLeft = (isKill ? 6 : 3) / 60f;
        _trauma = MathF.Min(1f, _trauma + 0.3f + 0.5f * s);
        Particles.Burst("slime_drops", target.Position, dir, count: (int)(8 + 24 * s));
        Decals.Spawn("slime_splat", target.Position);    // stays on the ground
    }

    // Add to the camera position each frame.
    public Vector3 ShakeOffset(float time) =>
        new Vector3(Noise(time * 25f), Noise(time * 25f + 100f), 0f) * (0.3f * _trauma * _trauma);

    static float Noise(float t) => MathF.Sin(t) * MathF.Sin(t * 2.3f + 1.7f); // swap for Perlin if you have it
}
```

`Entity`, `Audio`, `Particles` and `Decals` stand for Relic Engine's own systems.

### How do you make a spell feel cold?

**The tip:** Start from a grey ball and add six layers until the same spell, with the same damage, feels freezing: colour, shape, trail, impact, target reaction, sound.

**How to set it up:**

1. **Colour:** pale blue base with a faint emissive glow (Godot: emission on the material; Roblox: `Neon` material or a `PointLight`).
2. **Shape:** swap the sphere for a sharp, faceted shard pointed along its velocity.
3. **Trail:** two particle emitters on the projectile. One drops frost flakes that fall under gravity; one leaves low, slow mist that lingers a second or two in the air.
4. **Impact:** on hit, shatter the shard into fragment particles, then spawn a frost decal on the ground that grows outward over about 0.3 s.
5. **Target:** grow an ice mesh up over the target and pause its animation (speed 0), so only the eyes or head keep moving. Thaw it when the effect ends.
6. **Sound:** a brittle chime while flying and a sharp crack on impact.
7. The same layering works for any element: fire is orange, wobbly, rising embers, scorch marks.

**Godot (GDScript):** a `SpellLook` Resource so each element is a `.tres` file, not new code.

```gdscript
# spell_look.gd
class_name SpellLook extends Resource
@export var color := Color(0.75, 0.9, 1.0)
@export var glow := 0.6
@export var projectile: PackedScene        # sharp shard mesh/sprite
@export var trail_falling: PackedScene     # GPUParticles with gravity
@export var trail_mist: PackedScene        # slow, long-lifetime particles
@export var impact_burst: PackedScene
@export var impact_decal: PackedScene      # grows from scale 0 to 1
@export var freezes_target := true
@export var sound_fly: AudioStream
@export var sound_hit: AudioStream

# spell.gd (on the projectile)
@export var look: SpellLook
func on_impact(target: Node2D) -> void:
	var burst := look.impact_burst.instantiate(); burst.global_position = global_position
	get_tree().current_scene.add_child(burst)
	var decal: Node2D = look.impact_decal.instantiate(); decal.global_position = global_position; decal.scale = Vector2.ZERO
	get_tree().current_scene.add_child(decal)
	decal.create_tween().tween_property(decal, "scale", Vector2.ONE, 0.3)
	if look.freezes_target and target.has_node("AnimationPlayer"):
		var ap: AnimationPlayer = target.get_node("AnimationPlayer")
		ap.speed_scale = 0.0                      # frozen; only an eye/head child keeps its own animation
		get_tree().create_timer(2.0).timeout.connect(func(): ap.speed_scale = 1.0)
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/SpellLooks.lua
return {
	Frost = {
		Color = Color3.fromRGB(190, 230, 255), Material = Enum.Material.Neon, Mesh = "IceShard",
		TrailFalling = "FrostFlakes", TrailMist = "LowMist",
		ImpactBurst = "IceShatter", ImpactDecal = "FrostSpread",
		Freeze = 2.0, SoundFly = "ChimeLoop", SoundHit = "IceCrack",
	},
}

-- Client impact handler:
local function onImpact(look, pos: Vector3, target: Model?)
	local fx = game.ReplicatedStorage.FX
	local burst = fx[look.ImpactBurst]:Clone(); burst.Position = pos; burst.Parent = workspace
	burst.ParticleEmitter:Emit(30)
	local decal = fx[look.ImpactDecal]:Clone() :: BasePart
	decal.Size = Vector3.new(0.1, 0.05, 0.1); decal.Position = pos; decal.Parent = workspace
	game:GetService("TweenService"):Create(decal, TweenInfo.new(0.3), { Size = Vector3.new(6, 0.05, 6) }):Play()
	if target and look.Freeze then
		local animator = target:FindFirstChildWhichIsA("Animator", true)
		if animator then
			for _, t in animator:GetPlayingAnimationTracks() do t:AdjustSpeed(0) end
			task.delay(look.Freeze, function() for _, t in animator:GetPlayingAnimationTracks() do t:AdjustSpeed(1) end end)
		end
	end
end
```

**C# (Relic Engine):** describe the spell's look as data, so a fire or lightning spell is a new entry, not new code.

```csharp
public record SpellLook(
    Vector3 Color, float Glow, string Mesh,
    string TrailFalling, string TrailMist,
    string ImpactBurst, string ImpactDecal,
    string TargetEffect, string SoundFly, string SoundHit);

public static class SpellLooks
{
    public static readonly SpellLook Frost = new(
        Color: new(0.75f, 0.9f, 1f), Glow: 0.6f, Mesh: "ice_shard",
        TrailFalling: "frost_flakes", TrailMist: "low_mist",
        ImpactBurst: "ice_shatter", ImpactDecal: "frost_spread",
        TargetEffect: "freeze", SoundFly: "chime_loop", SoundHit: "ice_crack");
}

// On impact:
// Particles.Burst(look.ImpactBurst, pos); Decals.SpawnGrowing(look.ImpactDecal, pos, growTime: 0.3f);
// if (look.TargetEffect == "freeze") { target.Animator.Speed = 0f; target.AttachMesh("ice_shell", grow: 0.4f); }
```

## Draw less

### Why games don't draw what you can't see (culling)

**The tip:** The graphics card has a fixed time per frame, so skip what the camera can't see. **Frustum culling** tests each object's bounding box against the camera's view pyramid; skip it only if the whole box is outside (testing just the centre point drops a roof that pokes into view). **Occlusion culling** then skips objects that are inside the view but fully hidden behind nearer walls. Together they skipped more than 90% of the town's triangles.

**How to set it up:**

1. Give every object a bounding box (AABB). Testing 8 box corners is far cheaper than drawing its triangles.
2. Each frame, build the 6 frustum planes from the camera. Cull an object only if all 8 corners are outside the *same* plane. A box slightly bigger than the mesh is fine: you may draw one you didn't need, but you never drop a visible one.
3. For occlusion, mark big solid things (walls, buildings) as occluders with simple shapes that fit *inside* them. Render their depth first, then skip any object whose box is entirely behind that depth.
4. **Godot:** frustum culling is automatic. For occlusion, enable Project Settings > Rendering > Occlusion Culling > Use Occlusion Culling, add an `OccluderInstance3D` and bake it.
5. **Roblox:** the engine culls for you. Your levers are `StreamingEnabled` (so far parts aren't even loaded) and keeping hidden detail out of big open sight lines.
6. **Custom C# engine:** steps 1–3 are the code to write, in that order. Frustum culling alone is usually the biggest single win.

**Godot (GDScript):** rendering is culled for you. Use the same test to skip *logic* for off-screen things, and add occluders for big walls.

```gdscript
# 1. Skip expensive updates when off-screen (VisibleOnScreenNotifier3D child sized to the enemy's box).
@onready var notifier: VisibleOnScreenNotifier3D = $VisibleOnScreenNotifier3D
func _physics_process(delta: float) -> void:
	if not notifier.is_on_screen():
		return
	update_ai(delta)

# 2. Manual box-vs-frustum test (e.g. for your own MultiMesh tiles).
#    Godot's frustum plane normals point outward.
func box_visible(cam: Camera3D, box: AABB) -> bool:
	for plane in cam.get_frustum():
		var n := plane.normal
		var inner := box.position + Vector3(
			box.size.x if n.x < 0.0 else 0.0,
			box.size.y if n.y < 0.0 else 0.0,
			box.size.z if n.z < 0.0 else 0.0)    # corner furthest inside this plane
		if plane.distance_to(inner) > 0.0:
			return false                              # whole box outside one plane
	return true

# 3. Occlusion: Project Settings > Rendering > Occlusion Culling > Use Occlusion Culling = on,
#    add an OccluderInstance3D to the level and press "Bake Occluders".
```

**Roblox (Luau):** Roblox culls rendering itself; turn on `Workspace.StreamingEnabled` in Studio. For logic, test a bounding sphere against the camera (a centre-point test would drop the "roof" case from the video).

```lua
-- Conservative: never says false for something that is visible.
local function sphereVisible(center: Vector3, radius: number): boolean
	local cam = workspace.CurrentCamera
	local vp = cam.ViewportSize
	local tanY = math.tan(math.rad(cam.FieldOfView) / 2)
	local tanX = tanY * vp.X / vp.Y
	local rel = cam.CFrame:PointToObjectSpace(center)  -- camera looks down -Z
	local z = -rel.Z
	if z + radius < 0 then return false end             -- entirely behind the camera
	if math.abs(rel.X) - radius * math.sqrt(1 + tanX * tanX) > z * tanX then return false end
	if math.abs(rel.Y) - radius * math.sqrt(1 + tanY * tanY) > z * tanY then return false end
	return true
end

-- Client: pause animations/VFX for NPCs the camera can't see.
game:GetService("RunService").Heartbeat:Connect(function()
	for _, npc in game:GetService("CollectionService"):GetTagged("NPC") do
		local cf, size = (npc :: Model):GetBoundingBox()
		npc:SetAttribute("OnScreen", sphereVisible(cf.Position, size.Magnitude / 2))
	end
end)
```

**C# (Relic Engine):** frustum planes pulled from the view-projection matrix, then a box test against them. This assumes `System.Numerics` matrices (row vectors, 0–1 depth, as `Matrix4x4.CreatePerspectiveFieldOfView` makes).

```csharp
public struct Frustum
{
    public Plane[] P; // 6 planes, normals point inward

    public static Frustum From(Matrix4x4 m) // m = view * projection
    {
        var f = new Frustum { P = new Plane[6] };
        f.P[0] = N(m.M14 + m.M11, m.M24 + m.M21, m.M34 + m.M31, m.M44 + m.M41); // left
        f.P[1] = N(m.M14 - m.M11, m.M24 - m.M21, m.M34 - m.M31, m.M44 - m.M41); // right
        f.P[2] = N(m.M14 + m.M12, m.M24 + m.M22, m.M34 + m.M32, m.M44 + m.M42); // bottom
        f.P[3] = N(m.M14 - m.M12, m.M24 - m.M22, m.M34 - m.M32, m.M44 - m.M42); // top
        f.P[4] = N(m.M13, m.M23, m.M33, m.M43);                                 // near
        f.P[5] = N(m.M14 - m.M13, m.M24 - m.M23, m.M34 - m.M33, m.M44 - m.M43); // far
        return f;
    }
    static Plane N(float a, float b, float c, float d) => Plane.Normalize(new Plane(a, b, c, d));

    // True if any part of the box may be visible. Never drops a visible box.
    public bool Intersects(Vector3 min, Vector3 max)
    {
        foreach (var p in P)
        {
            var v = new Vector3(p.Normal.X >= 0 ? max.X : min.X,
                                p.Normal.Y >= 0 ? max.Y : min.Y,
                                p.Normal.Z >= 0 ? max.Z : min.Z); // corner furthest inside
            if (Vector3.Dot(p.Normal, v) + p.D < 0) return false;  // whole box outside this plane
        }
        return true;
    }
}

// Render loop:
// var fr = Frustum.From(camera.View * camera.Projection);
// foreach (var obj in scene) if (fr.Intersects(obj.WorldMin, obj.WorldMax)) Draw(obj);
```

For occlusion in a custom engine, the simple next step is hardware occlusion queries (OpenGL `GL_ANY_SAMPLES_PASSED`): draw each big object's box with colour and depth writes off, then skip the real mesh next frame if no pixels passed.

### How does a game turn triangles into pixels? (rasterization and MSAA)

**The tip:** Every frame the game repaints the view from scratch with one recipe per triangle: shade it from the light, project its corners onto the screen, fill the pixels whose centre is inside it, and let the **depth test** keep only the nearest one. Edges look like staircases because each pixel is either in or out. **MSAA** tests several points per pixel (4x = 4 points) and blends by coverage, which smooths edges but multiplies that work.

**How to set it up:**

1. **Shading:** basic diffuse light is `colour = material × max(dot(normal, sun_dir), 0)`. Faces turned away from the sun get no direct light.
2. **Projection:** transform each vertex by Model × View × Projection, divide by w, map to pixel coordinates.
3. **Fill:** for each pixel in the triangle's bounding rectangle, test the pixel centre with three edge functions; inside means shade it.
4. **Depth:** keep a depth buffer; write a pixel only if its depth is nearer than the stored value.
5. **Anti-aliasing:** Godot: Project Settings > Rendering > Anti Aliasing > MSAA 3D (2x/4x/8x), or the cheaper FXAA/TAA. Give players the setting, since 8x does twice the coverage checks of 4x and costs frame rate.
6. The lesson for any engine: cost scales with triangles × pixels × samples, every frame, which is why the culling above matters.

**Godot (GDScript):** the rasterizer is built in. What you code is the anti-aliasing setting for players.

```gdscript
# settings_menu.gd: an OptionButton with items Off / 2x / 4x / 8x / FXAA / TAA
func _on_aa_selected(index: int) -> void:
	var vp := get_viewport()
	vp.msaa_3d = Viewport.MSAA_DISABLED
	vp.screen_space_aa = Viewport.SCREEN_SPACE_AA_DISABLED
	vp.use_taa = false
	match index:
		1: vp.msaa_3d = Viewport.MSAA_2X
		2: vp.msaa_3d = Viewport.MSAA_4X
		3: vp.msaa_3d = Viewport.MSAA_8X
		4: vp.screen_space_aa = Viewport.SCREEN_SPACE_AA_FXAA   # cheapest
		5: vp.use_taa = true
	Settings.save_value("aa", index)   # your preferences file
```

**Roblox:** the engine owns rasterization and anti-aliasing, and players pick graphics quality themselves, so there's nothing to code here. Your lever is how many triangles you send: keep MeshPart triangle counts low, set `RenderFidelity = Automatic` so far meshes use lower detail, and avoid huge numbers of small parts.

**C# (Relic Engine):** your GPU does this for you, but here's the core of a software rasterizer, which is useful for understanding it or for a CPU occlusion buffer.

```csharp
static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);

// v0..v2: screen-space x,y plus depth z. Counter-clockwise winding.
void RasterTriangle(Vector3 v0, Vector3 v1, Vector3 v2, uint color, uint[] colorBuf, float[] depthBuf, int w, int h)
{
    int minX = Math.Max(0, (int)MathF.Floor(MathF.Min(v0.X, MathF.Min(v1.X, v2.X))));
    int maxX = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(v0.X, MathF.Max(v1.X, v2.X))));
    int minY = Math.Max(0, (int)MathF.Floor(MathF.Min(v0.Y, MathF.Min(v1.Y, v2.Y))));
    int maxY = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(v0.Y, MathF.Max(v1.Y, v2.Y))));
    Vector2 a = new(v0.X, v0.Y), b = new(v1.X, v1.Y), c = new(v2.X, v2.Y);
    float area = Edge(a, b, c);
    if (area <= 0) return; // back-facing or degenerate

    for (int y = minY; y <= maxY; y++)
    for (int x = minX; x <= maxX; x++)
    {
        var p = new Vector2(x + 0.5f, y + 0.5f);               // pixel centre
        float w0 = Edge(b, c, p), w1 = Edge(c, a, p), w2 = Edge(a, b, p);
        if (w0 < 0 || w1 < 0 || w2 < 0) continue;             // centre outside triangle
        float z = (w0 * v0.Z + w1 * v1.Z + w2 * v2.Z) / area;  // interpolated depth
        int i = y * w + x;
        if (z >= depthBuf[i]) continue;                        // depth test: nearer wins
        depthBuf[i] = z; colorBuf[i] = color;
    }
}
```

For MSAA in OpenGL (OpenTK or Silk.NET), request a multisampled framebuffer (e.g. 4 samples) and resolve it with `glBlitFramebuffer`. Expose 2x/4x/8x as a graphics setting.

### Minecraft's endless world should melt your computer (chunks)

**The tip:** Drawing every block as a full cube is 33 million triangles and 5 fps. Draw only faces that touch air (98% fewer triangles, 300 fps). Then don't build the world in advance: split it into chunks (16 × 16 wide, 384 tall in Minecraft), generate only chunks near the player from a seeded noise formula, unload ones behind you, and hide the edge with fog. That radius is your render distance.

**How to set it up:**

1. Store each chunk as a 3D array of block IDs (16 × 16 × height).
2. **Meshing:** loop over blocks; for each of the 6 faces, add 2 triangles only if the neighbour in that direction is air (or transparent). Check neighbours across chunk borders too.
3. **Generation:** `height = noise(x, z, seed)`, or 3D `density = noise(x, y, z)` where above zero is solid and below zero is air. The same seed always gives the same hills, so you never need to save untouched terrain.
4. **Streaming:** each frame, work out which chunk coordinates fall within render distance of the player. Queue missing ones to generate and mesh (on a worker thread if you can); unload ones that fall outside, saving only chunks the player changed.
5. Put distance fog at the render distance so popping chunks are hidden.
6. **Godot:** build each chunk's mesh with `SurfaceTool` or `ArrayMesh` and `FastNoiseLite` for noise. **Roblox:** terrain voxels already do this; for block-style worlds, generate parts per chunk and rely on `StreamingEnabled`.

**Godot (GDScript):** one chunk built with `SurfaceTool`, only faces touching air, terrain from `FastNoiseLite`.

```gdscript
# chunk.gd (MeshInstance3D). World calls generate(cx, cz, seed) from a WorkerThreadPool task, then adds it.
const CS := 16
const CH := 64
var blocks := PackedByteArray()
var noise := FastNoiseLite.new()

# Corner offsets of each face, keyed by the direction it faces.
const FACES := {
	Vector3i(1, 0, 0): [Vector3(1,0,0), Vector3(1,1,0), Vector3(1,1,1), Vector3(1,0,1)],
	Vector3i(-1, 0, 0): [Vector3(0,0,1), Vector3(0,1,1), Vector3(0,1,0), Vector3(0,0,0)],
	Vector3i(0, 1, 0): [Vector3(0,1,0), Vector3(0,1,1), Vector3(1,1,1), Vector3(1,1,0)],
	Vector3i(0, -1, 0): [Vector3(0,0,1), Vector3(0,0,0), Vector3(1,0,0), Vector3(1,0,1)],
	Vector3i(0, 0, 1): [Vector3(1,0,1), Vector3(1,1,1), Vector3(0,1,1), Vector3(0,0,1)],
	Vector3i(0, 0, -1): [Vector3(0,0,0), Vector3(0,1,0), Vector3(1,1,0), Vector3(1,0,0)],
}

func idx(x: int, y: int, z: int) -> int: return (y * CS + z) * CS + x

func generate(cx: int, cz: int, seed: int) -> void:
	noise.seed = seed                                  # same seed = same hills
	blocks.resize(CS * CH * CS)
	for x in CS:
		for z in CS:
			var h := int(24 + noise.get_noise_2d(cx * CS + x, cz * CS + z) * 16)
			for y in CH:
				blocks[idx(x, y, z)] = 1 if y < h else 0
	mesh = build_mesh()
	position = Vector3(cx * CS, 0, cz * CS)

func solid(x: int, y: int, z: int) -> bool:
	if x < 0 or z < 0 or x >= CS or z >= CS or y < 0 or y >= CH:
		return false   # better: ask the world for the neighbouring chunk's block
	return blocks[idx(x, y, z)] != 0

func build_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	for x in CS:
		for y in CH:
			for z in CS:
				if not solid(x, y, z): continue
				for d in FACES:
					if solid(x + d.x, y + d.y, z + d.z): continue   # hidden face: skip
					var c: Array = FACES[d]
					var p := Vector3(x, y, z)
					st.set_normal(Vector3(d))
					for i in [0, 2, 1, 0, 3, 2]:                   # two triangles, Godot's clockwise winding
						st.add_vertex(p + c[i])
	return st.commit()
```

Streaming: each frame, compute the player's chunk coordinate; queue missing chunks within render distance; `queue_free()` chunks beyond it (save any the player edited first).

**Roblox (Luau):** Roblox can't mesh custom blocks, so use smooth Terrain (already culls hidden faces) or Parts for block style, streamed by chunk around the player. Never build the whole world up front.

```lua
-- Server: generate terrain chunks near any player.
local CS, RENDER = 16, 4         -- chunk size in blocks, chunks around each player
local BLOCK = 4                  -- studs per block
local SEED = 12345
local built: { [string]: boolean } = {}

local function height(wx: number, wz: number): number
	return math.floor(8 + math.noise(wx / 40, wz / 40, SEED) * 8)
end

local function buildChunk(cx: number, cz: number)
	for x = 0, CS - 1 do
		for z = 0, CS - 1 do
			local wx, wz = cx * CS + x, cz * CS + z
			local h = height(wx, wz)
			local size = Vector3.new(BLOCK, h * BLOCK, BLOCK)
			workspace.Terrain:FillBlock(CFrame.new(wx * BLOCK, size.Y / 2, wz * BLOCK), size, Enum.Material.Grass)
		end
	end
end

game:GetService("RunService").Heartbeat:Connect(function()
	for _, plr in game.Players:GetPlayers() do
		local root = plr.Character and plr.Character:FindFirstChild("HumanoidRootPart") :: BasePart?
		if not root then continue end
		local pcx = math.floor(root.Position.X / (CS * BLOCK))
		local pcz = math.floor(root.Position.Z / (CS * BLOCK))
		for dx = -RENDER, RENDER do
			for dz = -RENDER, RENDER do
				local key = (pcx + dx) .. "," .. (pcz + dz)
				if not built[key] then built[key] = true; task.spawn(buildChunk, pcx + dx, pcz + dz) end
			end
		end
	end
end)
-- Unloading: Terrain:FillBlock(..., Enum.Material.Air) for chunks far from every player, if memory matters.
```

**C# (Relic Engine):** face culling while meshing, plus chunk streaming around the player.

```csharp
public const int CS = 16, CH = 128;
public sealed class Chunk { public byte[,,] B = new byte[CS, CH, CS]; public Mesh? Mesh; }

static readonly (int dx, int dy, int dz)[] Dirs = { (1,0,0), (-1,0,0), (0,1,0), (0,-1,0), (0,0,1), (0,0,-1) };

Mesh BuildMesh(Chunk c, int cx, int cz, Func<int, int, int, byte> worldBlock)
{
    var mb = new MeshBuilder();
    for (int x = 0; x < CS; x++) for (int y = 0; y < CH; y++) for (int z = 0; z < CS; z++)
    {
        byte id = c.B[x, y, z];
        if (id == 0) continue; // air
        for (int f = 0; f < 6; f++)
        {
            var (dx, dy, dz) = Dirs[f];
            int nx = x + dx, ny = y + dy, nz = z + dz;
            byte n = (nx is >= 0 and < CS && nz is >= 0 and < CS && ny is >= 0 and < CH)
                ? c.B[nx, ny, nz]
                : worldBlock(cx * CS + nx, ny, cz * CS + nz); // looks across chunk borders
            if (n == 0) mb.AddFace(x, y, z, f, id);          // only faces touching air
        }
    }
    return mb.Build();
}

// Generation: same seed, same hills.
byte GenBlock(int wx, int y, int wz) =>
    y < 40 + Noise.Perlin2D(wx * 0.02f, wz * 0.02f, seed) * 24f ? (byte)1 : (byte)0;

// Each frame: load chunks inside renderDistance, unload the rest.
void Stream(Vector3 player, int renderDistance)
{
    int pcx = (int)MathF.Floor(player.X / CS), pcz = (int)MathF.Floor(player.Z / CS);
    for (int x = -renderDistance; x <= renderDistance; x++)
    for (int z = -renderDistance; z <= renderDistance; z++)
        if (!_chunks.ContainsKey((pcx + x, pcz + z))) _genQueue.Enqueue((pcx + x, pcz + z)); // build on a worker Task
    foreach (var key in _chunks.Keys.Where(k => Math.Abs(k.Item1 - pcx) > renderDistance + 1 || Math.Abs(k.Item2 - pcz) > renderDistance + 1).ToList())
        Unload(key); // save it first if the player edited it
}
```

`MeshBuilder`, `Mesh` and `Noise.Perlin2D` stand for your engine's types. There's no built-in noise in .NET; port a Perlin or OpenSimplex function (FastNoiseLite has a single-file C# version).

### A million blades of grass should set your computer on fire (Ghost of Tsushima)

**The tip:** 65,000 grass blades as separate objects is 65,000 draw calls (18 fps). Instead: one draw call per tile, build each blade on the GPU from just its index, cull blades behind you, draw fewer, simpler blades far away, scroll a cloudy wind texture across the field for gusts, and widen blades that turn edge-on to the camera so the field has no bald spots.

**How to set it up:**

1. Split the field into tiles (e.g. 8 × 8 m). Each tile is one instanced draw.
2. In the vertex shader, derive each blade from its instance ID: hash the ID to get position inside the tile, height, lean and facing. No per-blade data is uploaded.
3. Make the blade a strip bent along a curve (a few vertices up its length).
4. Cull whole tiles outside the frustum. For far tiles, draw 1 in 4 blades with half the vertices.
5. **Wind:** sample a scrolling noise texture at the blade's world position, bend by that value, and add a small per-blade sway: `sin(time + id_hash)`.
6. **No bald spots:** in the vertex shader, widen the blade as `abs(dot(blade_normal, view_dir))` approaches 0.
7. **Godot:** `MultiMeshInstance3D` per tile plus a vertex shader using `INSTANCE_ID` and `TIME`. **Roblox:** you can't write vertex shaders; use the built-in terrain `Decoration` grass, or a few large textured cards per area.

**Godot (GDScript + shader):** one `MultiMeshInstance3D` per tile, fewer visible blades with distance, wind and edge-widening in the vertex shader.

```gdscript
# grass_tile.gd (MultiMeshInstance3D)
@export var blade_mesh: Mesh            # a thin strip, ~5 vertices tall, origin at its root
@export var tile_size := 8.0
@export var count := 4096

func _ready() -> void:
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	mm.mesh = blade_mesh
	mm.instance_count = count
	var rng := RandomNumberGenerator.new()
	rng.seed = hash(global_position)                 # same field every run
	for i in count:
		var basis := Basis(Vector3.UP, rng.randf() * TAU).scaled(Vector3.ONE * rng.randf_range(0.6, 1.0))
		mm.set_instance_transform(i, Transform3D(basis, Vector3(rng.randf() * tile_size, 0, rng.randf() * tile_size)))
	multimesh = mm

func _process(_d: float) -> void:                       # LOD: draw 1 in 4, then 1 in 16, far away
	var cam := get_viewport().get_camera_3d()
	var d := global_position.distance_to(cam.global_position)
	multimesh.visible_instance_count = count if d < 30.0 else (count / 4 if d < 80.0 else count / 16)
```

```glsl
// grass.gdshader (material on blade_mesh)
shader_type spatial;
render_mode cull_disabled;
uniform sampler2D wind_noise : repeat_enable;
void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz;                                   // this blade's position
	float gust = texture(wind_noise, root.xz * 0.02 + TIME * 0.05).r; // scrolling gust map
	float bend = (gust + 0.15 * sin(TIME * 2.0 + float(INSTANCE_ID))) * VERTEX.y * VERTEX.y;
	VERTEX.x += bend;
	vec3 to_cam = normalize((inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz - VERTEX);
	float edge_on = 1.0 - abs(dot(vec3(0.0, 0.0, 1.0), to_cam));     // blade faces +Z
	VERTEX.x *= 1.0 + 1.5 * edge_on;                                    // widen when seen edge-on
}
```

**Roblox (Luau):** no vertex shaders, but terrain grass already sways with `GlobalWind`, and you can drive gusts from a script.

```lua
-- Server or client: turn on terrain grass and animate gusts.
workspace.Terrain.Decoration = true               -- grass on Grass material (also a Studio checkbox)
local base = Vector3.new(6, 0, 2)
game:GetService("RunService").Heartbeat:Connect(function()
	local t = os.clock()
	local gust = (math.noise(t * 0.2) + 0.5) * 1.5 -- slow-changing strength
	workspace.GlobalWind = base * gust                -- also bends particles that have WindAffectsDrag
end)
```

**C# (Relic Engine):** C# only decides which tiles to draw and how many blades each gets; the GPU builds the blades from their instance index.

```csharp
// CPU side, each frame:
foreach (var tile in grassTiles)
{
    if (!frustum.Intersects(tile.Min, tile.Max)) continue;
    float dist = Vector3.Distance(camera.Position, tile.Center);
    int blades = dist < 30f ? 4096 : dist < 80f ? 1024 : 256; // far tiles: 1 in 4, then 1 in 16
    int lod    = dist < 30f ? 0 : 1;                           // LOD 1 mesh = half the vertices
    shader.Set("uTileOrigin", tile.Min);
    shader.Set("uTime", time);
    gpu.DrawInstanced(bladeMesh[lod], blades);                 // glDrawArraysInstanced in OpenGL
}
```

```glsl
// Vertex shader (GLSL). Every blade comes from gl_InstanceID; no per-blade data uploaded.
float hash(float n) { return fract(sin(n) * 43758.5453); }
void main() {
    float id = float(gl_InstanceID);
    vec2  cell   = vec2(hash(id), hash(id + 17.0)) * uTileSize;
    float height = mix(0.4, 1.0, hash(id + 31.0));
    float facing = hash(id + 53.0) * 6.2831;
    vec3  root   = uTileOrigin + vec3(cell.x, 0.0, cell.y);
    float gust   = texture(uWindNoise, root.xz * 0.02 + uTime * 0.05).r;     // scrolling gust texture
    float bend   = (gust + 0.15 * sin(uTime * 2.0 + id)) * aPos.y * aPos.y; // tip bends most
    vec3  side   = vec3(cos(facing), 0.0, sin(facing));
    vec3  toCam  = normalize(uCamPos - root);
    float edgeOn = 1.0 - abs(dot(cross(side, vec3(0,1,0)), toCam));
    float width  = aPos.x * (1.0 + 1.5 * edgeOn);                            // widen edge-on blades
    vec3  pos    = root + side * width + vec3(0.0, aPos.y * height, 0.0) + vec3(bend, 0.0, 0.0);
    gl_Position  = uViewProj * vec4(pos, 1.0);
}
```

## Simulate lots of things cheaply

### This pile of worms should melt your computer (600 worms)

**The tip:** 600 worms made of 14 rigid bodies each (8,400 bodies with joints) runs under 20 fps. Replace each worm with a chain of simple beads that only keep a set distance from their neighbours. Collide beads with the level using a precomputed distance field, and with each other using a spatial grid (70 million checks become 200,000). The "brain" is one rule per bead: pull toward the player plus a wiggle. Result: over 100 fps.

**How to set it up:**

1. **Beads (Verlet):** store `pos` and `prev_pos` per bead. Each step: `vel = pos - prev_pos; prev_pos = pos; pos += vel * damping + gravity * dt²`.
2. **Distance constraint:** for each neighbouring pair, move both beads half the error toward the rest length. Repeat 2–4 times per step.
3. **Level collision (SDF):** before play, sample a 3D grid where each cell stores the distance to the nearest surface. At runtime a bead reads one number; if it's less than the bead's radius, push the bead out along the field's gradient.
4. **Bead vs bead (spatial hash):** cell size = bead diameter. Insert every bead into its cell each frame, then check only the 27 neighbouring cells (9 in 2D).
5. **Behaviour:** `force = normalize(player - head) * pull + sin(time * f + worm_id) * wiggle`, applied to the head; the chain follows.
6. Store everything in flat arrays, not one object per bead. **Godot:** compute in a script or GDExtension, render all beads with one `MultiMeshInstance3D`. **Roblox:** run it in a `Parallel Luau` actor and move parts with `workspace:BulkMoveTo`.

**Godot (GDScript):** flat arrays plus one `MultiMeshInstance3D` for drawing. GDScript handles about 50 worms; for 600, port `_physics_process` to C# or a GDExtension, keeping the same structure.

```gdscript
# worm_swarm.gd (Node3D) with a MultiMeshInstance3D child "Beads" (sphere mesh, TRANSFORM_3D)
const BEADS := 14
const REST := 0.12
const RADIUS := 0.06
@export var worms := 50
@export var target: Node3D
@onready var mmi: MultiMeshInstance3D = $Beads
var pos := PackedVector3Array()
var prev := PackedVector3Array()
var grid := {}                       # Vector3i -> PackedInt32Array

func _ready() -> void:
	pos.resize(worms * BEADS); prev.resize(worms * BEADS)
	for i in pos.size():
		pos[i] = global_position + Vector3(randf() * 4, randf() * 2, randf() * 4); prev[i] = pos[i]
	mmi.multimesh.instance_count = pos.size()

func _physics_process(dt: float) -> void:
	var g := Vector3(0, -9.8, 0) * dt * dt
	for i in pos.size():                                      # 1. Verlet
		var v := (pos[i] - prev[i]) * 0.98
		prev[i] = pos[i]; pos[i] += v + g
	var t := Time.get_ticks_msec() / 1000.0
	for w in worms:                                           # 2. brain: pull + wiggle
		var h := w * BEADS
		var to := (target.global_position - pos[h]).normalized()
		pos[h] += (to * 0.6 + to.cross(Vector3.UP) * sin(t * 8.0 + w) * 0.4) * dt
	for it in 3:                                              # 3. keep beads REST apart
		for w in worms:
			for b in range(1, BEADS):
				var i := w * BEADS + b - 1
				var d := pos[i + 1] - pos[i]; var l := d.length()
				if l < 0.000001: continue
				var fix := d * (0.5 * (l - REST) / l)
				pos[i] += fix; pos[i + 1] -= fix
	for i in pos.size():                                      # 4. level: baked height/SDF lookup, one number per bead
		var floor_y := Level.height_at(pos[i].x, pos[i].z)
		if pos[i].y < floor_y + RADIUS: pos[i].y = floor_y + RADIUS
	_bead_vs_bead()                                           # 5. spatial hash
	for i in pos.size():
		mmi.multimesh.set_instance_transform(i, Transform3D(Basis(), pos[i] - global_position))

func _bead_vs_bead() -> void:
	grid.clear()
	var cell := RADIUS * 2.0
	for i in pos.size():
		var k := Vector3i((pos[i] / cell).floor())
		if not grid.has(k): grid[k] = PackedInt32Array()
		grid[k].append(i)
	for i in pos.size():
		var k := Vector3i((pos[i] / cell).floor())
		for x in range(-1, 2): for y in range(-1, 2): for z in range(-1, 2):
			for j in grid.get(k + Vector3i(x, y, z), PackedInt32Array()):
				if j <= i: continue
				var d := pos[j] - pos[i]; var l := d.length()
				if l > 0.0 and l < cell:
					var push := d * (0.5 * (cell - l) / l)
					pos[i] -= push; pos[j] += push
```

**Roblox (Luau):** the same arrays on the client, moved in one call with `BulkMoveTo`. Part count is the limit, so start around 60 worms × 14 beads and measure.

```lua
-- LocalScript. `beadTemplate` is a small anchored, CanCollide=false, CanQuery=false Part.
local RunService = game:GetService("RunService")
local BEADS, REST, RADIUS, WORMS = 14, 0.6, 0.3, 60
local pos, prev, parts, cframes = {}, {}, {}, {}
for i = 1, WORMS * BEADS do
	local p = spawnPoint + Vector3.new(math.random() * 20, math.random() * 4, math.random() * 20)
	pos[i], prev[i] = p, p
	parts[i] = beadTemplate:Clone(); parts[i].Parent = workspace
end

local function key(v: Vector3) return math.floor(v.X / (2 * RADIUS)) .. "," .. math.floor(v.Y / (2 * RADIUS)) .. "," .. math.floor(v.Z / (2 * RADIUS)) end

RunService.Heartbeat:Connect(function(dt)
	local g = Vector3.new(0, -workspace.Gravity, 0) * dt * dt
	for i = 1, #pos do local v = (pos[i] - prev[i]) * 0.98; prev[i] = pos[i]; pos[i] += v + g end
	local target = player.Character and player.Character:GetPivot().Position or Vector3.zero
	local t = os.clock()
	for w = 0, WORMS - 1 do
		local h = w * BEADS + 1
		local to = (target - pos[h]).Unit
		pos[h] += (to * 6 + to:Cross(Vector3.yAxis) * math.sin(t * 8 + w) * 4) * dt
	end
	for _ = 1, 3 do
		for w = 0, WORMS - 1 do
			for b = 1, BEADS - 1 do
				local i = w * BEADS + b
				local d = pos[i + 1] - pos[i]; local l = d.Magnitude
				if l > 1e-6 then local fix = d * (0.5 * (l - REST) / l); pos[i] += fix; pos[i + 1] -= fix end
			end
		end
	end
	for i = 1, #pos do                                -- level: precomputed height grid, not a raycast per bead
		local y = HeightGrid.sample(pos[i].X, pos[i].Z) + RADIUS
		if pos[i].Y < y then pos[i] = Vector3.new(pos[i].X, y, pos[i].Z) end
	end
	local grid = {}
	for i = 1, #pos do local k = key(pos[i]); grid[k] = grid[k] or {}; table.insert(grid[k], i) end
	-- (check neighbouring keys exactly like the C# version; omitted here for length)
	for i = 1, #pos do cframes[i] = CFrame.new(pos[i]) end
	workspace:BulkMoveTo(parts, cframes, Enum.BulkMoveMode.FireCFrameChanged)
end)
```

**C# (Relic Engine):** all beads in flat arrays, Verlet steps, an SDF push-out and a spatial hash.

```csharp
public sealed class WormSwarm
{
    const int Beads = 14; const float Rest = 0.12f, Radius = 0.06f;
    readonly Vector3[] pos, prev; readonly int worms;
    readonly Dictionary<(int, int, int), List<int>> grid = new();

    public WormSwarm(int count, Vector3 spawn) { worms = count; pos = new Vector3[count * Beads]; prev = new Vector3[count * Beads]; /* fill around spawn */ }

    public void Step(float dt, Vector3 player, float time, Sdf level)
    {
        var g = new Vector3(0, -9.8f, 0) * dt * dt;
        for (int i = 0; i < pos.Length; i++)                        // 1. Verlet integrate
        { var v = (pos[i] - prev[i]) * 0.98f; prev[i] = pos[i]; pos[i] += v + g; }

        for (int w = 0; w < worms; w++)                             // 2. brain: head pulls toward player + wiggle
        {
            int head = w * Beads;
            var to = Vector3.Normalize(player - pos[head]);
            var side = Vector3.Cross(to, Vector3.UnitY);
            pos[head] += (to * 0.6f + side * MathF.Sin(time * 8f + w) * 0.4f) * dt;
        }

        for (int it = 0; it < 3; it++)                             // 3. keep beads Rest apart
        for (int w = 0; w < worms; w++)
        for (int b = 1; b < Beads; b++)
        {
            int i = w * Beads + b - 1, j = i + 1;
            var d = pos[j] - pos[i]; float len = d.Length();
            if (len < 1e-6f) continue;
            var fix = d * (0.5f * (len - Rest) / len);
            pos[i] += fix; pos[j] -= fix;
        }

        for (int i = 0; i < pos.Length; i++)                        // 4. level collision via SDF
        { float dist = level.Sample(pos[i]); if (dist < Radius) pos[i] += level.Gradient(pos[i]) * (Radius - dist); }

        grid.Clear();                                                // 5. bead vs bead via spatial hash
        for (int i = 0; i < pos.Length; i++) { var k = Cell(pos[i]); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new(); l.Add(i); }
        for (int i = 0; i < pos.Length; i++)
        {
            var (cx, cy, cz) = Cell(pos[i]);
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
            {
                if (!grid.TryGetValue((cx + x, cy + y, cz + z), out var list)) continue;
                foreach (int j in list)
                {
                    if (j <= i) continue;
                    var d = pos[j] - pos[i]; float len = d.Length();
                    if (len > 0 && len < 2 * Radius) { var push = d * (0.5f * (2 * Radius - len) / len); pos[i] -= push; pos[j] += push; }
                }
            }
        }
    }
    static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / (2 * Radius)), (int)MathF.Floor(p.Y / (2 * Radius)), (int)MathF.Floor(p.Z / (2 * Radius)));
}
```

`Sdf` is a baked 3D float grid with trilinear `Sample` and a central-difference `Gradient`. Draw all beads with one instanced call. For speed, replace the dictionary with a fixed-size hash array and parallelise steps 1, 2 and 4 with `Parallel.For`.

### This game simulates every pixel. How? (Noita)

**The tip:** Noita's falling sand is a tiny rule per material: sand checks below, then diagonally; water also slides sideways; gas is water upside down. Checking every pixel every frame cost 15 ms, so the world is cut into 64 × 64 chunks that track a dirty rectangle of what moved, and everything else sleeps (3 ms). Multithreading uses a **checkerboard**: four passes per frame, each updating every other chunk, so two threads never touch the same pixel. Rigid objects are traced into outlines, triangulated and handed to Box2D, then stamped back into the pixel grid each frame.

**How to set it up:**

1. Store the world as a grid of cells (material ID plus a flag for "already moved this frame").
2. Update rules, scanning bottom-to-top and alternating left/right each frame to avoid bias: sand moves down if empty, else down-left or down-right; water does the same, then left or right; gas mirrors water upward.
3. **Chunks:** 64 × 64 cells. Each keeps a dirty rect of cells that changed. Next frame, update only inside dirty rects (expanded by 1 cell); a chunk with no change sleeps. Any change near an edge wakes the neighbour.
4. **Threads:** split chunks into 4 groups by `(cx % 2, cy % 2)`. Run each group in parallel, one group after another. A cell can move up to 32 cells per pass and never reach a chunk another thread is using.
5. **Rigid bodies:** for solid pixel groups, trace the outline (marching squares), simplify it, triangulate, create a physics body. Each frame remove its pixels, step physics, and write the pixels back at the new transform, displacing whatever is in the way.
6. Draw the grid as a texture you update each frame. This fits a 2D project far better than Roblox; in Godot, an `Image` to `ImageTexture` works for a prototype.

**Godot (GDScript):** the rules and chunk sleeping, drawn into an `Image`. Use a small grid (e.g. 320 × 180) in GDScript; full Noita-size grids need C# or GDExtension.

```gdscript
# sand_sim.gd (TextureRect, texture_filter = Nearest)
enum { EMPTY, SAND, WATER, STONE }
const W := 320
const H := 180
const C := 32                                    # chunk size
var cells := PackedByteArray()
var moved := PackedInt32Array()
var awake := {}                                  # Vector2i chunk -> true
var frame := 0
var img := Image.create(W, H, false, Image.FORMAT_RGBA8)
var tex: ImageTexture
const COLORS := [Color.TRANSPARENT, Color(0.86, 0.75, 0.45), Color(0.3, 0.5, 0.9), Color(0.4, 0.4, 0.4)]

func _ready() -> void:
	cells.resize(W * H); moved.resize(W * H)
	tex = ImageTexture.create_from_image(img); texture = tex

func _physics_process(_d: float) -> void:
	frame += 1
	var next := {}
	for chunk in awake.keys():
		var flip := frame % 2 == 0
		for y in range(chunk.y * C + C - 1, chunk.y * C - 1, -1):        # bottom to top
			for k in C:
				var x: int = chunk.x * C + (k if flip else C - 1 - k)
				var i := y * W + x
				if moved[i] == frame: continue
				match cells[i]:
					SAND: _try(x, y, [Vector2i(0, 1), Vector2i(-1, 1), Vector2i(1, 1)], next)
					WATER: _try(x, y, [Vector2i(0, 1), Vector2i(-1, 1), Vector2i(1, 1), Vector2i(-1, 0), Vector2i(1, 0)], next)
	awake = next                                  # chunks where nothing moved go to sleep
	_draw_cells()

func _try(x: int, y: int, dirs: Array, next: Dictionary) -> void:
	for d in dirs:
		var nx: int = x + d.x; var ny: int = y + d.y
		if nx < 0 or nx >= W or ny < 0 or ny >= H: continue
		var a := y * W + x; var b := ny * W + nx
		if cells[b] != EMPTY: continue
		cells[b] = cells[a]; cells[a] = EMPTY; moved[b] = frame
		for cy in range(-1, 2): for cx in range(-1, 2):          # wake this chunk and its neighbours
			next[Vector2i(nx / C + cx, ny / C + cy)] = true
		return

func place(x: int, y: int, m: int) -> void:
	cells[y * W + x] = m
	awake[Vector2i(x / C, y / C)] = true

func _draw_cells() -> void:
	for i in W * H: img.set_pixel(i % W, i / W, COLORS[cells[i]])
	tex.update(img)
```

(Skip chunks outside the grid when iterating `awake`. For threads, run same-parity chunks with `WorkerThreadPool.add_group_task` in the 4 checkerboard passes.)

**Roblox (Luau):** the same rules on a small grid, displayed through an `EditableImage`.

```lua
--!native
local W, H = 160, 90
local EMPTY, SAND, WATER = 0, 1, 2
local cells = buffer.create(W * H)
local frame = 0
local moved = table.create(W * H, 0)
local function get(x, y) return buffer.readu8(cells, y * W + x) end
local function set(x, y, v) buffer.writeu8(cells, y * W + x, v) end

local function try(x, y, dirs)
	for _, d in dirs do
		local nx, ny = x + d[1], y + d[2]
		if nx >= 0 and nx < W and ny >= 0 and ny < H and get(nx, ny) == EMPTY then
			set(nx, ny, get(x, y)); set(x, y, EMPTY); moved[ny * W + nx + 1] = frame
			return
		end
	end
end

local SAND_DIRS = { {0, 1}, {-1, 1}, {1, 1} }
local WATER_DIRS = { {0, 1}, {-1, 1}, {1, 1}, {-1, 0}, {1, 0} }

game:GetService("RunService").Heartbeat:Connect(function()
	frame += 1
	for y = H - 1, 0, -1 do
		for k = 0, W - 1 do
			local x = if frame % 2 == 0 then k else W - 1 - k
			if moved[y * W + x + 1] ~= frame then
				local m = get(x, y)
				if m == SAND then try(x, y, SAND_DIRS) elseif m == WATER then try(x, y, WATER_DIRS) end
			end
		end
	end
	-- Convert cells to RGBA and canvas:WritePixelsBuffer(Vector2.zero, Vector2.new(W, H), rgba)
end)
```

**C# (Relic Engine):** cell rules, chunk sleeping and the checkerboard passes.

```csharp
enum Mat : byte { Empty, Sand, Water, Gas, Stone }
const int W = 1024, H = 512, C = 64;
Mat[] cells = new Mat[W * H];
uint[] movedFrame = new uint[W * H];
bool[] awake = new bool[(W / C) * (H / C)], awakeNext = new bool[(W / C) * (H / C)];
uint frame;

void Update()
{
    frame++;
    Array.Clear(awakeNext);
    for (int pass = 0; pass < 4; pass++)                            // checkerboard: 4 rounds
    {
        int ox = pass & 1, oy = pass >> 1;
        var jobs = new List<(int, int)>();
        for (int cy = oy; cy < H / C; cy += 2) for (int cx = ox; cx < W / C; cx += 2)
            if (awake[cy * (W / C) + cx]) jobs.Add((cx, cy));
        Parallel.ForEach(jobs, j => UpdateChunk(j.Item1, j.Item2)); // no two jobs touch the same pixels
    }
    (awake, awakeNext) = (awakeNext, awake);
}

void UpdateChunk(int cx, int cy)
{
    bool flip = (frame & 1) == 0;                                   // alternate scan direction
    for (int y = cy * C + C - 1; y >= cy * C; y--)                  // bottom to top (y grows downward)
    for (int k = 0; k < C; k++)
    {
        int x = cx * C + (flip ? k : C - 1 - k), i = y * W + x;
        if (movedFrame[i] == frame) continue;
        switch (cells[i])
        {
            case Mat.Sand:  _ = TryMove(x, y, 0, 1) || TryMove(x, y, -1, 1) || TryMove(x, y, 1, 1); break;
            case Mat.Water: _ = TryMove(x, y, 0, 1) || TryMove(x, y, -1, 1) || TryMove(x, y, 1, 1) || TryMove(x, y, -1, 0) || TryMove(x, y, 1, 0); break;
            case Mat.Gas:   _ = TryMove(x, y, 0, -1) || TryMove(x, y, -1, -1) || TryMove(x, y, 1, -1) || TryMove(x, y, -1, 0) || TryMove(x, y, 1, 0); break;
        }
    }
}

bool TryMove(int x, int y, int dx, int dy)
{
    int nx = x + dx, ny = y + dy;
    if (nx < 0 || nx >= W || ny < 0 || ny >= H) return false;
    int a = y * W + x, b = ny * W + nx;
    if (cells[b] != Mat.Empty) return false;
    (cells[a], cells[b]) = (cells[b], cells[a]);
    movedFrame[b] = frame;
    Wake(x, y); Wake(nx, ny);                                       // this chunk and its neighbours stay awake
    return true;
}

void Wake(int x, int y)
{
    int cx = x / C, cy = y / C;
    for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++)
    { int nx = cx + ox, ny = cy + oy; if (nx >= 0 && ny >= 0 && nx < W / C && ny < H / C) awakeNext[ny * (W / C) + nx] = true; }
}
```

This wakes whole chunks rather than tracking a dirty rectangle; add a per-chunk min/max box later for the extra saving. Write `cells` into a texture each frame to draw it. For rigid bodies, the `Aether.Physics2D` NuGet package is a C# port of Box2D.

### How do 300,000 rats find you? (A Plague Tale)

**The tip:** Don't let each rat plan a path (5,000 rats means 5,000 path plans per step). Flip it: compute one **flow field** from the targets outward, where every floor cell holds an arrow toward the nearest person. Each rat just follows the arrow under it. Light sources update the field so the swarm pours around torches. Animate only the nearest \~400 rats fully, share animations for the next band, use near-static "potatoes" at the back, and spread alerts neighbour to neighbour.

**How to set it up:**

1. Grid the walkable floor. Mark walls as blocked and cells near fire as very high cost (or blocked).
2. **Integration field:** multi-source Dijkstra or BFS starting from every target cell at cost 0, flooding outward.
3. **Flow field:** each cell's arrow points to its lowest-cost neighbour.
4. Rebuild the field only when targets move to a new cell or a light changes, not every frame. Spread the rebuild over a few frames if it's large.
5. Each agent: `velocity = lerp(velocity, field[cell] * speed, 0.2)` plus a little separation from neighbours (use the spatial hash from the worms entry).
6. **LOD:** near = full skeleton; middle = shared animation clips with time offsets; far = cheap instanced meshes with a simple bob.
7. **Alerts:** when one rat spots the player, set a timer on neighbours in nearby cells so the alert spreads as a visible wave.
8. **Roblox:** one flow field on the server beats calling `PathfindingService` per NPC. **Godot:** you don't need `AStarGrid2D` here; a plain BFS over an array is the flow field.

**Godot (GDScript):** one BFS from the targets, then each rat reads the arrow under it.

```gdscript
# flow_field.gd (autoload). Grid over the walkable floor; rebuild only when targets/lights change cell.
var w := 128
var h := 128
var cell := 0.5
var origin := Vector3.ZERO
var blocked := PackedByteArray()     # 1 = wall
var extra := PackedInt32Array()      # added cost near fire
var dist := PackedInt32Array()
var dir := PackedVector2Array()

func rebuild(targets: Array[Vector3]) -> void:
	dist.resize(w * h); dist.fill(1 << 30); dir.resize(w * h)
	var open: Array[int] = []
	for t in targets:
		var i := index(t)
		if i >= 0: dist[i] = 0; open.append(i)
	while not open.is_empty():                 # Dijkstra-lite: re-queue when a cheaper cost is found
		var i: int = open.pop_front()
		var x := i % w; var y := i / w
		for d in [Vector2i(1,0), Vector2i(-1,0), Vector2i(0,1), Vector2i(0,-1)]:
			var nx := x + d.x; var ny := y + d.y
			if nx < 0 or ny < 0 or nx >= w or ny >= h: continue
			var n := ny * w + nx
			if blocked[n]: continue
			var nd := dist[i] + 10 + extra[n]
			if nd < dist[n]: dist[n] = nd; open.append(n)
	for i in w * h:                            # arrow toward the cheapest neighbour
		var best := dist[i]; var b := Vector2.ZERO
		for dy in range(-1, 2): for dx in range(-1, 2):
			var nx := i % w + dx; var ny := i / w + dy
			if nx < 0 or ny < 0 or nx >= w or ny >= h: continue
			if dist[ny * w + nx] < best: best = dist[ny * w + nx]; b = Vector2(dx, dy).normalized()
		dir[i] = b

func sample(p: Vector3) -> Vector3:
	var i := index(p)
	return Vector3.ZERO if i < 0 else Vector3(dir[i].x, 0, dir[i].y)

func index(p: Vector3) -> int:
	var x := int((p.x - origin.x) / cell); var y := int((p.z - origin.z) / cell)
	return -1 if x < 0 or y < 0 or x >= w or y >= h else y * w + x

# rat.gd: velocity = velocity.lerp(FlowField.sample(global_position) * speed, 0.2)
```

**Roblox (Luau):** the same field on the server; NPCs read it instead of calling `PathfindingService` each.

```lua
--!strict
local FlowField = {}
local W, H, CELL = 128, 128, 2
local ORIGIN = Vector3.new(-128, 0, -128)
local blocked: { boolean } = table.create(W * H, false)
local extra: { number } = table.create(W * H, 0)
local dir: { Vector3 } = table.create(W * H, Vector3.zero)

local function index(p: Vector3): number?
	local x, y = math.floor((p.X - ORIGIN.X) / CELL), math.floor((p.Z - ORIGIN.Z) / CELL)
	if x < 0 or y < 0 or x >= W or y >= H then return nil end
	return y * W + x + 1
end

function FlowField.Rebuild(targets: { Vector3 })
	local dist = table.create(W * H, math.huge)
	local queue, head = {}, 1
	for _, t in targets do local i = index(t); if i then dist[i] = 0; table.insert(queue, i) end end
	while head <= #queue do
		local i = queue[head]; head += 1
		local x, y = (i - 1) % W, (i - 1) // W
		for _, d in { {1, 0}, {-1, 0}, {0, 1}, {0, -1} } do
			local nx, ny = x + d[1], y + d[2]
			if nx >= 0 and ny >= 0 and nx < W and ny < H then
				local n = ny * W + nx + 1
				local nd = dist[i] + 10 + extra[n]
				if not blocked[n] and nd < dist[n] then dist[n] = nd; table.insert(queue, n) end
			end
		end
	end
	for i = 1, W * H do
		local x, y = (i - 1) % W, (i - 1) // W
		local best, b = dist[i], Vector3.zero
		for dy = -1, 1 do for dx = -1, 1 do
			local nx, ny = x + dx, y + dy
			if nx >= 0 and ny >= 0 and nx < W and ny < H and dist[ny * W + nx + 1] < best then
				best = dist[ny * W + nx + 1]; b = Vector3.new(dx, 0, dy).Unit
			end
		end end
		dir[i] = b
	end
end

function FlowField.Sample(p: Vector3): Vector3
	local i = index(p)
	return if i then dir[i] else Vector3.zero
end

return FlowField
-- Each rat (anchored, moved in bulk): vel = vel:Lerp(FlowField.Sample(pos) * speed, 0.2)
```

**C# (Relic Engine):** one flow field for the whole swarm.

```csharp
public sealed class FlowField
{
    readonly int w, h; readonly float cell; readonly Vector3 origin;
    public readonly bool[] Blocked; public readonly float[] Extra; // Extra = fire/light cost
    readonly int[] dist; readonly Vector2[] dir;

    public FlowField(int w, int h, float cell, Vector3 origin)
    { this.w = w; this.h = h; this.cell = cell; this.origin = origin;
      Blocked = new bool[w * h]; Extra = new float[w * h]; dist = new int[w * h]; dir = new Vector2[w * h]; }

    public void Rebuild(IEnumerable<Vector3> targets)                // only when targets change cell or a torch moves
    {
        Array.Fill(dist, int.MaxValue);
        var pq = new PriorityQueue<int, int>();
        foreach (var t in targets) { int i = Index(t); if (i < 0) continue; dist[i] = 0; pq.Enqueue(i, 0); }
        while (pq.TryDequeue(out int i, out int d))                  // multi-source Dijkstra
        {
            if (d > dist[i]) continue;
            int x = i % w, y = i / w;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                int n = ny * w + nx; if (Blocked[n]) continue;
                int nd = d + 10 + (int)Extra[n];
                if (nd < dist[n]) { dist[n] = nd; pq.Enqueue(n, nd); }
            }
        }
        for (int i = 0; i < w * h; i++)                              // arrow toward the cheapest neighbour
        {
            int x = i % w, y = i / w, best = dist[i]; Vector2 b = Vector2.Zero;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                if (dist[ny * w + nx] < best) { best = dist[ny * w + nx]; b = Vector2.Normalize(new(dx, dy)); }
            }
            dir[i] = b;
        }
    }

    public Vector3 Sample(Vector3 p) { int i = Index(p); return i < 0 ? Vector3.Zero : new(dir[i].X, 0, dir[i].Y); }
    int Index(Vector3 p) { int x = (int)((p.X - origin.X) / cell), y = (int)((p.Z - origin.Z) / cell); return x < 0 || y < 0 || x >= w || y >= h ? -1 : y * w + x; }
}

// Per rat, every frame (cheap): rat.Vel = Vector3.Lerp(rat.Vel, field.Sample(rat.Pos) * speed, 0.2f);
// LOD: sort by camera distance; nearest 400 get full skeletons, the next band shared clips, the rest instanced "potatoes".
```

`PriorityQueue<TElement, TPriority>` is built into .NET 6 and later.

### Why GTA 6 runs at 30 FPS, part 1 (the GPU budget)

**The tip:** At 30 fps a frame has 33 ms; at 60 fps only 16.6 ms. On the video's test rig, ray-traced global illumination at 4K cost 11 ms, 300 pedestrians cost 12 ms and volumetric clouds 8 ms. Rendering at about 1440p and upscaling (PSSR on PS5 Pro) cut the rays from 11 ms to 5. Blending rays across frames removes noise, but fast objects can smear.

**How to set it up (frame budgeting for your game):**

1. Pick your target: 16.6 ms for 60 fps, 33.3 ms for 30 fps.
2. Profile and write down the cost of each feature (Godot: Debugger > Profiler and Visual Profiler; Roblox: MicroProfiler, Ctrl+F6).
3. Give each system a budget, e.g. lighting 5 ms, characters 4 ms, effects 2 ms, and treat going over as a bug.
4. Biggest lever: fewer pixels. Render below native and upscale (Godot: Rendering > Scaling 3D > FSR 2.2, scale 0.67–0.75).
5. Expensive per-pixel effects (GI, volumetrics) can run at half or quarter resolution and accumulate over frames. Where motion is fast, reject the old samples to avoid trails.

**Godot (GDScript):** time each system, and render 3D below native resolution.

```gdscript
# frame_budget.gd (autoload)
var stats := {}            # name -> [smoothed_ms, budget_ms]

func measure(name: String, budget_ms: float, fn: Callable) -> void:
	var t0 := Time.get_ticks_usec()
	fn.call()
	var ms := (Time.get_ticks_usec() - t0) / 1000.0
	var old: float = stats.get(name, [ms, budget_ms])[0]
	stats[name] = [old * 0.9 + ms * 0.1, budget_ms]

func report() -> String:
	var s := "frame %.1f ms\n" % (Performance.get_monitor(Performance.TIME_PROCESS) * 1000.0)
	for k in stats:
		s += "%s: %.2f / %.1f ms%s\n" % [k, stats[k][0], stats[k][1], "  OVER" if stats[k][0] > stats[k][1] else ""]
	return s

# usage: FrameBudget.measure("Crowd", 4.0, crowd.update)

# Fewer pixels: render 3D at 67% and upscale with FSR 2.
func _ready() -> void:
	var vp := get_viewport()
	vp.scaling_3d_mode = Viewport.SCALING_3D_MODE_FSR2
	vp.scaling_3d_scale = 0.67
```

The built-in Debugger > Profiler and Visual Profiler (GPU time per pass) show the same breakdown.

**Roblox (Luau):** label your code so it shows up in the MicroProfiler (Ctrl+F6), and keep your own budget readout.

```lua
local Budget = {}
local stats: { [string]: number } = {}

function Budget.Measure(name: string, budgetMs: number, fn: () -> ())
	debug.profilebegin(name)                 -- named bar in the MicroProfiler
	local t0 = os.clock()
	fn()
	local ms = (os.clock() - t0) * 1000
	debug.profileend()
	stats[name] = (stats[name] or ms) * 0.9 + ms * 0.1
	if stats[name] > budgetMs then warn(("%s over budget: %.2f / %.1f ms"):format(name, stats[name], budgetMs)) end
end

return Budget
-- Budget.Measure("NPCs", 4, function() npcSystem:Update(dt) end)
```

**C# (Relic Engine):** time every system with `Stopwatch` and show it in your dev overlay, so you can see which feature eats the frame.

```csharp
public static class FrameBudget
{
    static readonly Dictionary<string, (double ms, double budget)> stats = new();
    public static readonly double TargetMs = 1000.0 / 60.0;          // 16.6 ms; use 1000/30 for 33.3 ms

    public static Scope Measure(string name, double budgetMs) => new(name, budgetMs);

    public readonly struct Scope : IDisposable
    {
        readonly string n; readonly double b; readonly long t0;
        public Scope(string name, double budget) { n = name; b = budget; t0 = System.Diagnostics.Stopwatch.GetTimestamp(); }
        public void Dispose()
        {
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            stats[n] = (stats.TryGetValue(n, out var s) ? s.ms * 0.9 + ms * 0.1 : ms, b); // smoothed
        }
    }

    public static IEnumerable<string> Report() =>
        stats.Select(kv => $"{kv.Key}: {kv.Value.ms:F2} / {kv.Value.budget:F1} ms{(kv.Value.ms > kv.Value.budget ? "  OVER" : "")}");
}

// using (FrameBudget.Measure("Lighting", 5.0)) RenderLighting();
// using (FrameBudget.Measure("Characters", 4.0)) RenderCharacters();
```

CPU stopwatches don't measure GPU time. For that, use OpenGL timer queries (`GL_TIME_ELAPSED`) around each pass, or RenderDoc. To render below native resolution, draw the 3D scene into a framebuffer at 0.67–0.75 scale and upscale it to the window (bilinear first, FSR later).

### Why GTA 6 runs at 30 FPS, part 2 (the CPU simulation budget)

**The tip:** Rockstar says the processor, not the graphics card, holds GTA 6 at 30. In the test city, 4,000 pedestrians checking every other one is 16 million checks (32 ms); a grid brings that under 1 ms. **Simulation LOD** (near people think every frame, further every 4th, far every 16th) drops it to 0.2 ms. 48 police units planning routes at once cost 22 ms; only the 3 closest planning costs 0.2 ms. Posing 300 skeletons costs 8 ms of CPU before drawing anything.

**How to set it up:**

1. **Spatial grid** for any "who is near me" question (the same hash as the worms entry).
2. **Tick by distance:** `if (frame + npc_id) % interval == 0 then think() end`, with interval 1 near, 4 mid and 16 far. The `npc_id` offset spreads the work evenly across frames. Movement can still run every frame; only decisions are throttled.
3. **Cap expensive jobs:** run full pathfinding or AI planning only for the N closest or most important agents; the rest follow simple routes.
4. **Animation LOD:** update far skeletons at a lower rate, and freeze or fake very far ones.
5. **Roblox:** use `task.wait` staggering or a scheduler module rather than every NPC in `Heartbeat`, and set `Humanoid` and animation work to stop when far from all players. **Godot:** do the same in `_physics_process` with the modulo check, and lower `AnimationTree` update rates far away.

**Godot (GDScript):** movement every frame, thinking by distance, staggered by ID; only the closest few plan routes.

```gdscript
# npc_manager.gd
var npcs: Array[Npc] = []
var frame := 0

func _physics_process(delta: float) -> void:
	frame += 1
	var player_pos: Vector3 = Player.global_position
	for n in npcs:
		n.move(delta)                                       # cheap, every frame
		var d := n.global_position.distance_to(player_pos)
		var interval := 1 if d < 30.0 else (4 if d < 120.0 else 16)
		if (frame + n.id) % interval == 0:
			n.think(delta * interval)                         # expensive, throttled
	# Only the 3 closest NPCs that need a route get one this frame.
	var needing := npcs.filter(func(n): return n.needs_path)
	needing.sort_custom(func(a, b): return a.global_position.distance_squared_to(player_pos) < b.global_position.distance_squared_to(player_pos))
	for n in needing.slice(0, 3):
		n.agent.target_position = n.goal                    # NavigationAgent3D computes the path
		n.needs_path = false
	# Far skeletons: lower AnimationTree update rate, e.g. n.anim_tree.callback_mode_process = MANUAL and advance() every 4th frame.
```

**Roblox (Luau):**

```lua
local RunService = game:GetService("RunService")
local PathfindingService = game:GetService("PathfindingService")
local npcs = {} -- { {Id, Model, Think, Move, NeedsPath, Goal, Path} }
local frame = 0

RunService.Heartbeat:Connect(function(dt)
	frame += 1
	local focus = Vector3.zero -- nearest player position (or average) on the server
	for _, n in npcs do
		n.Move(dt)
		local d = (n.Model:GetPivot().Position - focus).Magnitude
		local interval = if d < 30 then 1 elseif d < 120 then 4 else 16
		if (frame + n.Id) % interval == 0 then n.Think(dt * interval) end
	end
	local needing = {}
	for _, n in npcs do if n.NeedsPath then table.insert(needing, n) end end
	table.sort(needing, function(a, b)
		return (a.Model:GetPivot().Position - focus).Magnitude < (b.Model:GetPivot().Position - focus).Magnitude
	end)
	for i = 1, math.min(3, #needing) do
		local n = needing[i]
		n.NeedsPath = false
		task.spawn(function()
			local path = PathfindingService:CreatePath()
			if pcall(function() path:ComputeAsync(n.Model:GetPivot().Position, n.Goal) end) then n.Path = path:GetWaypoints() end
		end)
	end
end)
```

**C# (Relic Engine):** tick NPCs by distance, staggered by ID, and cap the expensive planners.

```csharp
public sealed class NpcScheduler
{
    public void Update(List<Npc> npcs, Vector3 player, long frame, float dt)
    {
        foreach (var n in npcs)
        {
            n.Move(dt);                                              // movement every frame, so the city keeps moving
            float d = Vector3.Distance(n.Position, player);
            int interval = d < 30f ? 1 : d < 120f ? 4 : 16;          // near think every frame, far every 16th
            if ((frame + n.Id) % interval == 0) n.Think(dt * interval); // offset spreads the work across frames
        }

        // Only the 3 closest units that need a route get one this frame; the rest wait or follow their old route.
        foreach (var n in npcs.Where(n => n.NeedsPath)
                              .OrderBy(n => Vector3.DistanceSquared(n.Position, player))
                              .Take(3))
            n.Path = Pathfinder.Find(n.Position, n.Goal);
    }
}
```

Use the spatial hash from the worms entry for every "who is near me" query instead of looping over all NPCs. For animation LOD, update far skeletons every 2nd or 4th frame and hold the last pose in between.

## Physics

### Why do game objects go through walls? (tunneling)

**The tip:** Physics moves in steps and asks "are these shapes overlapping?" A fast object can be in front of the wall one step and past it the next, so the check never sees a hit. That's **tunneling**. Smaller steps help but cost CPU and fail again at higher speed. **Continuous collision detection (CCD)** sweeps the shape from its old position to its new one and catches the wall in between. It's more expensive, so use it only on fast objects.

**How to set it up:**

1. Quick check: does `speed × timestep` exceed the object's thickness or the wall's? Then it can tunnel.
2. **Godot:** on the `RigidBody3D`, set `continuous_cd = true`; or raise Project Settings > Physics > Common > Physics Ticks Per Second (e.g. 60 to 120) at a CPU cost.
3. **Bullets and projectiles:** skip rigid bodies. Each frame, raycast (or shape-cast for thick projectiles) from last position to new position and handle the first hit. Godot: `PhysicsDirectSpaceState3D.intersect_ray`; Roblox: `workspace:Raycast(origin, newPos - origin, params)` or `workspace:Spherecast`.
4. Make thin walls thicker colliders than they look; it's free insurance.
5. **Custom engine:** for each fast body, sweep its collider along its velocity, find the time of first impact, move it there, resolve, and use the remaining time for the rest of the step.

**Godot (GDScript):** turn on CCD for fast rigid bodies, and move bullets with a ray from last position to new position.

```gdscript
# Fast RigidBody3D (cannonball):
func _ready() -> void:
	continuous_cd = true          # RigidBody2D: continuous_cd = RigidBody2D.CCD_MODE_CAST_SHAPE

# bullet.gd (Node3D, no physics body): never tunnels at any speed.
@export var speed := 300.0
var velocity := Vector3.ZERO
func _physics_process(delta: float) -> void:
	var from := global_position
	var to := from + velocity * delta
	var q := PhysicsRayQueryParameters3D.create(from, to)
	q.collision_mask = 0b101                     # world + enemies
	var hit := get_world_3d().direct_space_state.intersect_ray(q)
	if hit:
		global_position = hit.position
		if hit.collider.has_method("take_damage"): hit.collider.take_damage(10, hit.position)
		queue_free()
	else:
		global_position = to
# Thick projectiles: PhysicsShapeQueryParameters3D + cast_motion() to sweep a sphere instead of a ray.
```

**Roblox (Luau):** Roblox physics has no CCD switch, so fast projectiles should be raycast or spherecast every frame rather than left to the physics engine.

```lua
-- Server-validated projectile stepped by raycast each Heartbeat.
local RunService = game:GetService("RunService")
local params = RaycastParams.new()
params.FilterType = Enum.RaycastFilterType.Exclude

local function fire(origin: Vector3, velocity: Vector3, radius: number, ignore: { Instance })
	params.FilterDescendantsInstances = ignore
	local pos = origin
	local conn
	conn = RunService.Heartbeat:Connect(function(dt)
		velocity += Vector3.new(0, -workspace.Gravity, 0) * dt
		local step = velocity * dt
		local hit = if radius > 0 then workspace:Spherecast(pos, radius, step, params) else workspace:Raycast(pos, step, params)
		if hit then
			conn:Disconnect()
			onHit(hit.Instance, hit.Position)   -- e.g. Damageable.TakeDamage(hit.Instance, 10)
		else
			pos += step
		end
	end)
end
```

**C# (Relic Engine):** sweep fast movers instead of teleporting them. If your engine uses BepuPhysics v2, it has continuous collision built in (`ContinuousDetection.Continuous` on the body's collidable); for bullets and simple bodies, a sweep looks like this:

```csharp
// Move a sphere of radius r from pos by vel*dt without passing through walls.
public static Vector3 SweepMove(Vector3 pos, Vector3 vel, float r, float dt, IPhysicsWorld world, out RayHit? hit)
{
    Vector3 delta = vel * dt;
    float len = delta.Length();
    hit = null;
    if (len < 1e-6f) return pos;
    var dir = delta / len;
    if (world.SphereCast(pos, r, dir, len, out var h))     // shape sweep along the whole path
    {
        hit = h;
        return pos + dir * MathF.Max(0f, h.Distance - 0.001f); // stop at first contact
    }
    return pos + delta;
}

// Bullets: raycast from last frame's position to this frame's.
// if (world.Raycast(bullet.Prev, bullet.Pos - bullet.Prev, out var h)) OnBulletHit(bullet, h);
```

Quick check for which objects need it: `speed * dt > thinnest collider thickness`.

### How did Outer Wilds simulate their solar system? (gravity and floating origin)

**The tip:** Real Newtonian gravity on tiny planets lets a 3-second jetpack burn launch you off forever, so gravity near planets falls off more gently. Everything pulling on everything made moons drift away within minutes, so each planet only feels the sun and each moon only its planet. Far from the world origin, floating-point numbers lose precision and your ship jitters and creeps, so the game never moves the player: it moves the whole universe the opposite way. It still drifts slowly, which is fine because the game resets every 22 minutes.

**How to set it up:**

1. **Gentler gravity:** instead of `g = G·M / r²`, use `g = surface_g × (R / r)` (linear falloff), or clamp it so small bodies stay landable. Tune by feel.
2. **Gravity hierarchy:** give each body one parent (sun > planet > moon). Each body feels only its parent's gravity; the player feels the strongest nearby source, or a weighted blend. This keeps orbits stable for hours.
3. **Floating origin:** keep the player near (0, 0, 0). When they pass a threshold (e.g. 1 km), subtract their position from every object and the player. Outer Wilds goes further and applies the player's forces to everything else in reverse.
4. **Godot:** do the shift on a root node's children, or build Godot with double precision (`precision=double`) for large worlds. **Roblox:** precision gets visibly worse a few tens of thousands of studs out, so keep play areas near the origin or shift a `Model` with `PivotTo`.
5. **Custom C# engine:** store world positions as `double` and convert to `float` relative to the camera only for rendering. That is the standard large-world fix.

**Godot (GDScript):** parent-only gravity with gentler falloff, plus a floating-origin shift. (Or build Godot with `precision=double` for big worlds.)

```gdscript
# body.gd (Node3D that orbits)
class_name OrbitBody extends Node3D
@export var parent_body: OrbitBody
@export var radius := 50.0
@export var surface_g := 9.8
var vel := Vector3.ZERO

func gravity_at(r: float) -> float:
	return surface_g if r < radius else surface_g * (radius / r)   # linear, not 1/r^2

# solar_system.gd
func _physics_process(dt: float) -> void:
	for b: OrbitBody in get_tree().get_nodes_in_group("bodies"):
		if b.parent_body == null: continue
		var d := b.parent_body.global_position - b.global_position
		b.vel += d.normalized() * b.parent_body.gravity_at(d.length()) * dt   # only the parent pulls
	for b: OrbitBody in get_tree().get_nodes_in_group("bodies"):
		b.global_position += b.vel * dt

# floating_origin.gd: keep the player near (0,0,0)
const LIMIT := 1000.0
var world_offset := Vector3.ZERO        # true position = local + world_offset (for saves/UI)
func _physics_process(_d: float) -> void:
	var p: Vector3 = Player.global_position
	if p.length() < LIMIT: return
	for n in get_tree().current_scene.get_children():
		if n is Node3D: n.global_position -= p      # shifts the player too
	world_offset += p
```

**Roblox (Luau):** custom gravity per body using `VectorForce`, with workspace gravity off for the ship or player in space. Keep play areas within a few tens of thousands of studs of the origin, or shift the world model.

```lua
-- Server. Each orbiting body is a Model with attributes: Parent (ObjectValue), Radius, SurfaceG.
local RunService = game:GetService("RunService")
local bodies: { { model: Model, parent: Model?, vel: Vector3 } } = {}

local function gravityAt(body: Model, r: number): number
	local R, g = body:GetAttribute("Radius") :: number, body:GetAttribute("SurfaceG") :: number
	return if r < R then g else g * (R / r)
end

RunService.Heartbeat:Connect(function(dt)
	for _, b in bodies do
		if b.parent then
			local d = b.parent:GetPivot().Position - b.model:GetPivot().Position
			b.vel += d.Unit * gravityAt(b.parent, d.Magnitude) * dt
		end
	end
	for _, b in bodies do b.model:PivotTo(b.model:GetPivot() + b.vel * dt) end  -- anchored planets
end)

-- Player near a planet: a VectorForce on HumanoidRootPart toward the nearest body's centre,
-- strength = mass * gravityAt(planet, distance), with workspace.Gravity set low for that place.
```

**C# (Relic Engine):** a gravity hierarchy, gentler falloff and a floating origin. This also helps your boat-at-sea level if the ocean is large.

```csharp
public sealed class Body { public Body? Parent; public double Mass; public double Radius; public double SurfaceG; public Vector3D Pos, Vel; }

// Gentler than 1/r^2 so small worlds stay landable; tune by feel.
static double GravityAt(Body b, double r) => r < b.Radius ? b.SurfaceG : b.SurfaceG * (b.Radius / r);

void StepOrbits(List<Body> bodies, double dt)
{
    foreach (var b in bodies)
    {
        if (b.Parent is null) continue;                    // the sun stays put
        var d = b.Parent.Pos - b.Pos; double r = d.Length();
        b.Vel += d / r * GravityAt(b.Parent, r) * dt;      // only the parent pulls: stable for hours
    }
    foreach (var b in bodies) b.Pos += b.Vel * dt;
}

// Floating origin: keep the player near zero.
void Rebase(Player p, IEnumerable<Entity> all)
{
    if (p.Position.LengthSquared() < 1000.0 * 1000.0) return; // shift every 1 km
    var shift = p.Position;
    foreach (var e in all) e.Position -= shift;
    p.Position = Vector3D.Zero;
    worldOffset += shift;                                    // remember the true position for saving/UI
}
```

`Vector3D` is a small `double` version of `Vector3`, which .NET doesn't include. Write it yourself (X, Y, Z, operators, `Length`). Keep world positions in `double` and convert to `float` relative to the camera only when building render matrices. That alone fixes jitter far from the origin.

## Multiplayer

### How multiplayer games stay in sync (deterministic lockstep)

**The tip:** Sending every unit's position (1,000 units, 10 updates a second) needs about 640 kbit/s, far beyond the 28.8 kbit/s modem the original Age of Empires targeted. Compression and fewer updates help, and **interpolation** smooths updates but shows the past. The real fix is to send *player inputs* instead of state and have every computer run the same simulation. That requires identical rules, identical random numbers in the same order, and scheduling each order a couple of turns ahead (click on turn 10, it runs on turn 12). Each machine waits until it has every player's input for a turn, even an empty one, before running it.

**How to set it up:**

1. Run the simulation in fixed numbered turns (e.g. 10 per second), separate from rendering.
2. Use one seeded RNG for gameplay, shared by everyone and called in the same order. Never use `math.random()`, wall-clock time or anything machine-specific in game logic.
3. Make the math deterministic: fixed-point or integer math is safest, since floats can differ across CPUs and compilers. Iterate collections in a fixed order (no hash-map iteration order).
4. When a player issues a command, tag it `execute_turn = current_turn + 2` and send it to everyone.
5. Every turn, send a message even with no commands, so others know you're done.
6. Before running turn N, wait until you have every player's input for N. Apply inputs sorted by player ID, then step.
7. Every few turns, exchange a checksum of the game state. A mismatch means a desync bug.
8. Render by interpolating between the last two simulated turns so movement looks smooth.
9. **Fits:** RTS and many-unit games. **Doesn't fit Roblox**, since Roblox's server-authoritative replication already syncs state for you; use the next technique there.

**Godot (GDScript):** a lockstep turn runner on top of Godot's high-level multiplayer (RPCs). Gameplay must use integers or fixed-point and the shared RNG.

```gdscript
# lockstep.gd (autoload)
const DELAY := 2
const TURN_SEC := 0.1                     # 10 turns per second
var turn := 0
var inbox := {}                           # turn -> {peer_id: Array[commands]}
var pending: Array = []
var rng := RandomNumberGenerator.new()    # rng.seed set from the host at match start
var acc := 0.0

func issue(cmd: Dictionary) -> void: pending.append(cmd)

func _process(delta: float) -> void:
	acc += delta
	while acc >= TURN_SEC:
		if not _tick(): break             # waiting for someone's input: don't advance
		acc -= TURN_SEC

func _tick() -> bool:
	if not inbox.has(turn + DELAY) or not inbox[turn + DELAY].has(multiplayer.get_unique_id()):
		_receive.rpc(turn + DELAY, pending)     # call_local below also stores ours; send even when empty
		pending = []
	var got: Dictionary = inbox.get(turn, {})
	if got.size() < multiplayer.get_peers().size() + 1:
		return false
	var ids := got.keys(); ids.sort()          # same order on every machine
	for id in ids:
		for c in got[id]: Sim.apply(c)
	Sim.step(rng)                                # deterministic
	inbox.erase(turn)
	turn += 1
	return true

@rpc("any_peer", "call_local", "reliable")
func _receive(t: int, cmds: Array) -> void:
	var from := multiplayer.get_remote_sender_id()
	if from == 0: from = multiplayer.get_unique_id()
	if not inbox.has(t): inbox[t] = {}
	inbox[t][from] = cmds
# At start, fill inbox[0..DELAY-1] with empty commands for every peer.
```

**Roblox:** Roblox replicates server state for you and doesn't give clients a peer-to-peer input channel, so lockstep is rarely the right tool. The Roblox-shaped version of the idea is to send **inputs, not state**: clients fire commands, the server validates them and runs the single simulation.

```lua
-- Server. Units are simulated only here; clients send orders.
local Orders = game.ReplicatedStorage.Remotes.Order :: RemoteEvent
local TURN = 0.1
local queue: { { player: Player, unitIds: { number }, target: Vector3 } } = {}

Orders.OnServerEvent:Connect(function(player, unitIds, target)
	if typeof(target) ~= "Vector3" or type(unitIds) ~= "table" or #unitIds > 200 then return end
	table.insert(queue, { player = player, unitIds = unitIds, target = target })
end)

task.spawn(function()
	while true do
		local batch = queue; queue = {}
		for _, o in batch do Sim.Order(o.player, o.unitIds, o.target) end -- checks ownership
		Sim.Step(TURN)
		task.wait(TURN)
	end
end)
```

**C# (Relic Engine):** a lockstep turn runner. Gameplay must use only fixed-point or integer math and the shared RNG.

```csharp
public sealed class Lockstep
{
    public const int Delay = 2;                                 // click on turn 10, runs on turn 12
    readonly int players; readonly INet net; readonly GameSim sim;
    readonly Dictionary<int, Dictionary<int, List<Command>>> inbox = new(); // turn -> player -> commands
    public int Turn { get; private set; }
    readonly List<Command> pending = new();

    public Lockstep(int players, INet net, GameSim sim) { this.players = players; this.net = net; this.sim = sim; net.OnTurnMsg += Receive; }

    public void Issue(Command c) => pending.Add(c);

    // Call at a fixed rate, e.g. 10 times a second.
    public void Tick()
    {
        int target = Turn + Delay;
        net.Broadcast(new TurnMsg(net.LocalId, target, pending.ToArray())); // send even when empty
        Receive(new TurnMsg(net.LocalId, target, pending.ToArray()));
        pending.Clear();

        if (!inbox.TryGetValue(Turn, out var got) || got.Count < players) return; // wait: someone's input is missing
        foreach (var pid in got.Keys.OrderBy(k => k))                   // fixed order on every machine
            foreach (var c in got[pid]) sim.Apply(c);
        sim.Step();                                                     // deterministic
        if (Turn % 30 == 0) net.Broadcast(new HashMsg(Turn, sim.Checksum())); // desync detector
        inbox.Remove(Turn);
        Turn++;
    }

    void Receive(TurnMsg m)
    {
        if (!inbox.TryGetValue(m.Turn, out var t)) inbox[m.Turn] = t = new();
        t[m.Player] = m.Commands.ToList();
    }
}

// Deterministic RNG shared by all machines (seed sent at match start). Never use System.Random's default seed or DateTime.
public struct XorShift { uint s; public XorShift(uint seed) => s = seed == 0 ? 1u : seed;
    public uint Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; } }
```

For the first `Delay` turns, seed the inbox with empty commands for every player so the game can start. Avoid `float` in `GameSim`: use an `int` fixed-point type (e.g. 1 unit = 1/1000 m), since float results can differ between machines. Render by interpolating between the last two sim states.

### You hit him. He was behind cover. Who's right? (lag compensation)

**The tip:** Your screen shows the enemy slightly in the past (interpolation), and your shot takes time to reach the server, so testing it against where he is *now* misses, while trusting the client invites cheats. Valve's answer is **lag compensation**: the server records every player's position and hitbox pose every tick for about a second. When a shot arrives, it rewinds everyone to what the shooter saw (now − latency − interpolation delay), tests the shot, then restores them. This favours the shooter, so the target sometimes gets hit after reaching cover.

**How to set it up:**

1. On the server, keep a ring buffer per player: `{time, cframe or position, hitbox pose}` every tick, about 1 s deep.
2. The client sends the shot with its view time (or the server works it out from ping plus your interpolation delay).
3. `rewind_time = now - latency - interp_delay`, clamped to a maximum (e.g. 200–250 ms) so very laggy players can't shoot into the far past.
4. Find the two snapshots around `rewind_time` and interpolate each target's hitbox there.
5. Raycast the shot against those rewound hitboxes, apply damage on a hit, then discard the temporary positions.
6. Validate it: the shooter must be alive, the weapon off cooldown, the origin close to the shooter's real position, and no wall between them in the rewound world.
7. **Roblox:** there's no built-in version. Log each character's `HumanoidRootPart` CFrame on `Heartbeat`, size the rewind from `player:GetNetworkPing()`, and do the check in your one network module's handler for the shoot RemoteEvent. **Godot:** the same buffer works with the high-level multiplayer API.

**Godot (GDScript):** server-side history and rewind.

```gdscript
# hitbox_history.gd (on each player, server only)
const SIZE := 64                                   # ~1 s at 64 ticks/s
var times := PackedFloat64Array(); var positions := PackedVector3Array()
var head := 0
func _ready() -> void: times.resize(SIZE); positions.resize(SIZE)

func record(now: float, pos: Vector3) -> void:
	times[head] = now; positions[head] = pos; head = (head + 1) % SIZE

func at(t: float) -> Vector3:
	var a := -1; var b := -1
	for i in SIZE:
		if times[i] <= t and (a < 0 or times[i] > times[a]): a = i
		if times[i] >= t and (b < 0 or times[i] < times[b]): b = i
	if a < 0: return positions[b]
	if b < 0 or times[b] == times[a]: return positions[a]
	return positions[a].lerp(positions[b], (t - times[a]) / (times[b] - times[a]))

# server: resolving a shot
func resolve_shot(shooter, origin: Vector3, dir: Vector3, now: float) -> void:
	var rewind := minf(shooter.latency + INTERP_DELAY, 0.25)
	var t := now - rewind
	if origin.distance_to(shooter.global_position) > 2.0: return
	for p in players:
		if p == shooter or not p.alive: continue
		var center: Vector3 = p.history.at(t) + Vector3(0, 1.0, 0)
		var hit = Geometry3D.segment_intersects_sphere(origin, origin + dir * 200.0, center, 0.5)
		if not hit.is_empty(): p.take_damage(25); return
```

**Roblox (Luau):**

```lua
-- Server. Record every Heartbeat; rewind on shot.
local RunService = game:GetService("RunService")
local Players = game:GetService("Players")
local SIZE = 60
local history: { [Player]: { { t: number, cf: CFrame } } } = {}

RunService.Heartbeat:Connect(function()
	local now = workspace:GetServerTimeNow()
	for _, p in Players:GetPlayers() do
		local root = p.Character and p.Character:FindFirstChild("HumanoidRootPart") :: BasePart?
		if root then
			local h = history[p] or {}; history[p] = h
			table.insert(h, { t = now, cf = root.CFrame })
			if #h > SIZE then table.remove(h, 1) end
		end
	end
end)

local function cframeAt(p: Player, t: number): CFrame?
	local h = history[p]; if not h or #h == 0 then return nil end
	for i = #h, 2, -1 do
		if h[i - 1].t <= t then
			local a, b = h[i - 1], h[i]
			return a.cf:Lerp(b.cf, math.clamp((t - a.t) / (b.t - a.t), 0, 1))
		end
	end
	return h[1].cf
end

ShootRemote.OnServerEvent:Connect(function(shooter, origin: Vector3, dir: Vector3)
	local rewind = math.min(shooter:GetNetworkPing() + 0.1, 0.25)   -- ping + interpolation delay, capped
	local t = workspace:GetServerTimeNow() - rewind
	for _, p in Players:GetPlayers() do
		if p ~= shooter then
			local cf = cframeAt(p, t)
			if cf then
				local toTarget = cf.Position - origin
				local along = toTarget:Dot(dir.Unit)
				if along > 0 and (toTarget - dir.Unit * along).Magnitude < 2 then   -- ray passes within 2 studs
					local hum = p.Character and p.Character:FindFirstChildOfClass("Humanoid")
					if hum then hum:TakeDamage(25) end
					return
				end
			end
		end
	end
end)
```

**C# (Relic Engine):** a server-side history buffer and a rewind test.

```csharp
public sealed class HitboxHistory
{
    readonly (double time, Vector3 pos)[] buf = new (double, Vector3)[64]; // ~1 s at 64 ticks/s
    int head;
    public void Record(double now, Vector3 pos) { buf[head] = (now, pos); head = (head + 1) % buf.Length; }

    public Vector3 At(double t)                                // interpolate between the two snapshots around t
    {
        (double time, Vector3 pos) a = default, b = default;
        for (int i = 0; i < buf.Length; i++)
        {
            var s = buf[i];
            if (s.time <= t && s.time > a.time) a = s;
            if (s.time >= t && (b.time == 0 || s.time < b.time)) b = s;
        }
        if (a.time == 0) return b.pos; if (b.time == 0 || b.time == a.time) return a.pos;
        return Vector3.Lerp(a.pos, b.pos, (float)((t - a.time) / (b.time - a.time)));
    }
}

// Server, when a shot message arrives:
bool ResolveShot(Player shooter, Ray shot, double now)
{
    double rewind = Math.Min(shooter.LatencySeconds + InterpDelay, 0.25); // cap: no shooting 2 s into the past
    double t = now - rewind;
    if (Vector3.Distance(shot.Origin, shooter.Position) > 2f) return false;  // basic anti-cheat
    foreach (var target in players.Where(p => p != shooter && p.Alive))
    {
        var center = target.History.At(t);                     // where the shooter saw them
        if (RaySphere(shot, center + new Vector3(0, 1.6f, 0), 0.25f)) return Damage(target, headshot: true);
        if (RayCapsule(shot, center, center + new Vector3(0, 1.5f, 0), 0.4f)) return Damage(target, headshot: false);
    }
    return false;
}
```

Call `History.Record` for every player every server tick. Check for walls against static level geometry, which doesn't move, so it needs no rewind.

### Sea of Thieves's ocean: the deterministic part

**The tip:** Syncing the whole sea over the network would take more than a megabyte a frame, so Rare made the ocean a pure function of a seed and the clock. Share two numbers and every machine builds the same waves, so a cannonball that hits on your screen hits on theirs. (The wave maths itself is under Looks.)

**How to set it up:**

1. Write the effect as `height(x, z, t, seed)` with no hidden state: no per-machine randomness, no accumulated frame-by-frame values.
2. The server sends the seed once and a synced time. Roblox: `workspace:GetServerTimeNow()`. Godot: send the server time and offset it by measured ping.
3. Anything gameplay-critical (boat buoyancy, hit tests) samples that same function on the server, so all clients agree.
4. Turn the weather up by changing the inputs (wave amplitude, foam amount), never by simulating something different per client.
5. The same idea works for moving platforms, day/night cycles and patrol routes: compute them from time instead of replicating them.

**Godot (GDScript):** the same pure function on every machine, driven by a shared clock.

```gdscript
# ocean.gd (autoload)
var seed := 0                  # sent once by the host
var amplitude := 1.0           # weather: storms raise it
var time_offset := 0.0         # host_time - local_time, from a ping exchange

func now() -> float: return Time.get_ticks_msec() / 1000.0 + time_offset

func height(x: float, z: float, t: float) -> float:
	var rng := RandomNumberGenerator.new()
	rng.seed = seed                       # the same 8 waves every call
	var h := 0.0
	for i in 8:
		var angle := rng.randf() * TAU
		var wl := 4.0 + rng.randf() * 40.0
		var k := TAU / wl
		var w := sqrt(9.81 * k)
		h += amplitude * wl * 0.01 * sin(k * (x * cos(angle) + z * sin(angle)) - w * t)
	return h
# Boat: sample Ocean.height(x, z, Ocean.now()) at 4 hull points and push each up by its depth.
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Ocean.lua, required by server (buoyancy) and clients (mesh/visuals).
local Ocean = {}
Ocean.Seed = 0          -- server sets via attribute; clients read workspace:GetAttribute("OceanSeed")
Ocean.Amplitude = 1

function Ocean.Height(x: number, z: number, t: number): number
	local rng = Random.new(Ocean.Seed)
	local h = 0
	for _ = 1, 8 do
		local angle = rng:NextNumber() * math.pi * 2
		local wl = 4 + rng:NextNumber() * 40
		local k = 2 * math.pi / wl
		local w = math.sqrt(9.81 * k)
		h += Ocean.Amplitude * wl * 0.01 * math.sin(k * (x * math.cos(angle) + z * math.sin(angle)) - w * t)
	end
	return h
end

-- Always pass workspace:GetServerTimeNow() as t, so every client and the server agree.
return Ocean
```

**C# (Relic Engine):** your boat level can use this directly. One pure function that the renderer, the buoyancy code and (if you add multiplayer) the server all call.

```csharp
public static class Ocean
{
    public static int Seed;                                    // shared once
    public static float Amplitude = 1f;                        // weather input: storms turn it up

    // Same inputs, same wave, on every machine. No state.
    public static float Height(float x, float z, double time)
    {
        var rng = new XorShift((uint)Seed);                    // same 8 waves every call
        float h = 0;
        for (int i = 0; i < 8; i++)
        {
            float angle = rng.Next() / (float)uint.MaxValue * MathF.Tau;
            float wl = 4f + rng.Next() / (float)uint.MaxValue * 40f;   // wavelength 4–44 m
            float k = MathF.Tau / wl, w = MathF.Sqrt(9.81f * k);       // deep-water dispersion
            float a = Amplitude * wl * 0.01f;
            h += a * MathF.Sin(k * (x * MathF.Cos(angle) + z * MathF.Sin(angle)) - w * (float)time);
        }
        return h;
    }
}

// Boat buoyancy: sample Ocean.Height at 4 hull points, push each up by its depth below the surface.
```

Pass `time` as the shared clock (server time), not frame-accumulated time.

## Looks

### How does Red Dead Redemption 2 light a whole world on a PS4?

**The tip:** One sun alone gives pitch-black shadows ("your town is on the moon"). Full bounce lighting every frame is a slideshow, and fully baked light can't follow the day. RDR2 splits the job: bake how much sky each spot can see (the static part), and measure the live sky with a grid of probes that each fire a few dozen rays into the real sky and clouds. Every spot mixes light from its nearest probes. Fog is a 3D grid of boxes (froxels) lit once, which pixels look up, and distant fog is updated for only one pixel in four each frame, borrowing the rest from earlier frames.

**How to set it up:**

1. **Bake visibility, not colour:** bake ambient occlusion or sky visibility per vertex or lightmap texel. It doesn't change with the time of day.
2. **Live probes:** place a coarse 3D grid of light probes. Each frame (or a slice of them per frame), update their ambient colour from the current sky and weather.
3. Shading: `ambient = baked_sky_visibility × interpolated_probe_colour`, plus the sun with shadows.
4. **Volumetric fog:** a low-res 3D grid aligned to the camera (e.g. 160 × 90 × 64). Light each cell once, then integrate front to back; each pixel just samples it. Reproject from last frame to cut cost.
5. **Godot:** `WorldEnvironment` with SDFGI or `VoxelGI` for bounce light, `LightmapGI` for baked, and Volumetric Fog (which is exactly this froxel grid). **Roblox:** Future lighting plus `Atmosphere`; animate `Lighting.ClockTime`, the `Atmosphere` density and colour, and `Lighting.Ambient` for the time of day.

**Godot (GDScript):** Godot 4's Forward+ renderer has both halves built in: SDFGI or VoxelGI for live bounce light, and volumetric fog, which is a froxel grid with temporal reprojection. Drive them from time of day and weather.

```gdscript
# sky_driver.gd
@onready var env: Environment = $WorldEnvironment.environment
@onready var sun: DirectionalLight3D = $Sun
var hours := 8.0
var storm := 0.0                                  # 0 = clear, 1 = thunderstorm

func _ready() -> void:
	env.sdfgi_enabled = true                      # live bounce light from the sky and sun
	env.volumetric_fog_enabled = true
	env.volumetric_fog_temporal_reprojection_enabled = true   # reuse previous frames' fog

func _process(delta: float) -> void:
	hours = fmod(hours + delta * 24.0 / (20.0 * 60.0), 24.0)   # 20-minute day
	var day := clampf(sin((hours - 6.0) / 12.0 * PI), 0.0, 1.0)
	sun.rotation_degrees.x = -((hours - 6.0) / 12.0) * 180.0
	sun.light_energy = day * (1.0 - 0.7 * storm)
	sun.light_color = Color(1.0, 0.55, 0.35).lerp(Color(1.0, 0.97, 0.9), day)   # orange at sunrise/sunset
	env.ambient_light_color = Color(0.55, 0.7, 1.0).lerp(Color(0.5, 0.5, 0.55), storm)
	env.ambient_light_energy = 0.15 + 0.85 * day
	env.volumetric_fog_density = lerpf(0.01, 0.06, storm) + (0.03 if hours < 8.0 else 0.0)  # morning mist
# Static "sky visibility" (the baked half): LightmapGI with ambient occlusion baked into static geometry.
```

**Roblox (Luau):** set `Lighting.Technology = Future` in Studio. The engine handles bounce and fog; you drive the sky.

```lua
local Lighting = game:GetService("Lighting")
local RunService = game:GetService("RunService")
local atmo = Lighting:FindFirstChildOfClass("Atmosphere") or Instance.new("Atmosphere", Lighting)
local DAY_SECONDS = 20 * 60
local storm = 0 -- 0..1, set by your weather system

RunService.Heartbeat:Connect(function(dt)
	Lighting.ClockTime = (Lighting.ClockTime + dt * 24 / DAY_SECONDS) % 24
	local day = math.clamp(math.sin((Lighting.ClockTime - 6) / 12 * math.pi), 0, 1)
	Lighting.Brightness = 3 * day * (1 - 0.6 * storm)
	Lighting.OutdoorAmbient = Color3.fromRGB(70, 80, 110):Lerp(Color3.fromRGB(140, 145, 155), day)
	Lighting.ColorShift_Top = Color3.fromRGB(255, 140, 90):Lerp(Color3.fromRGB(255, 245, 230), day)
	atmo.Density = 0.3 + 0.3 * storm + (if Lighting.ClockTime < 8 then 0.15 else 0)  -- storms and morning mist
	atmo.Haze = 1 + 2 * storm
	atmo.Color = Color3.fromRGB(200, 215, 230):Lerp(Color3.fromRGB(120, 120, 130), storm)
end)
```

**C# (Relic Engine):** bake sky visibility per vertex once, then light it each frame from probes that follow the time of day.

```csharp
// Bake once (offline or at load): what fraction of the sky each vertex can see.
float BakeSkyVisibility(Vector3 p, Vector3 n, IPhysicsWorld world, int rays = 64)
{
    int open = 0; var rng = new Random(1);
    for (int i = 0; i < rays; i++)
    {
        var d = RandomHemisphere(n, rng);
        if (!world.Raycast(p + n * 0.01f, d * 200f, out _)) open++;
    }
    return open / (float)rays; // store in a vertex attribute
}

// Live: a coarse probe grid updated a slice per frame from the current sky and weather.
public sealed class SkyProbes
{
    public Vector3[] Color; int next;
    public void Update(Sky sky, int perFrame = 32)
    {
        for (int i = 0; i < perFrame; i++, next = (next + 1) % Color.Length)
            Color[next] = sky.AverageColor(ProbePos(next), samples: 24); // fires rays into the sky and clouds
    }
}

// Shader: ambient = skyVisibility * trilinear(probeTexture, worldPos); final = ambient * albedo + sun * shadow.
```

Upload the probe colours as a small 3D texture so the shader can sample it trilinearly. For froxel fog, build a camera-aligned 3D texture (e.g. 160 × 90 × 64) in a compute shader, light each cell, integrate front to back, and sample it in the final pass.

### How does Sea of Thieves make its ocean? (FFT waves)

**The tip:** One sine wave looks like a tin roof; a real sea is thousands of waves. Summing a quarter of a million waves per point the obvious way ran at 7 fps. Rare used Jerry Tessendorf's 2001 method (the same one used for *Titanic*): store the ocean as a spectrum (each wave's size and direction), advance each wave's phase every frame, then run an inverse **FFT** to get every point's height at once. **Choppy waves** slide points sideways toward crests for sharp peaks; where the surface folds over itself, add foam that blurs and fades each frame, and let thin crests glow with light shining through.

**How to set it up:**

1. **Start simple:** sum 4–8 Gerstner waves in a vertex shader. Each wave is a direction, wavelength, amplitude and steepness, and it already looks good.
2. **Upgrade to FFT:** generate an initial spectrum h0(k) from a Phillips or JONSWAP spectrum with seeded random numbers. Each frame compute `h(k, t) = h0(k)·e^{iωt} + conj(h0(−k))·e^{−iωt}`, with `ω = √(g·|k|)`, then inverse-FFT into a height texture (256² is typical) on the GPU.
3. **Choppiness:** also inverse-FFT horizontal displacement textures and offset vertices by them times a choppiness factor.
4. **Foam:** compute the Jacobian of the displacement; where it drops below about 0.0–0.3 the surface folds, so write foam there into a texture that fades each frame.
5. **Deterministic:** seed the spectrum and drive it by server time (see Multiplayer).
6. **Godot:** a compute shader for the FFT, or Gerstner in a spatial shader on a subdivided `PlaneMesh`. **Roblox:** no custom shaders; use `Terrain` water, or animate an `EditableMesh` or bone-rigged ocean mesh with a Gerstner sum in Luau.

**Godot (shader):** a Gerstner ocean in a spatial shader on a subdivided `PlaneMesh` (e.g. 200 × 200 subdivisions). Move to a compute-shader FFT later for thousands of waves.

```glsl
shader_type spatial;
uniform float choppiness = 0.8;
uniform float amplitude = 1.0;
uniform vec4 waves[8];        // xy = direction, z = wavelength, w = amplitude, set from GDScript (seeded)
varying float foam;

void vertex() {
	vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 offset = vec3(0.0);
	float fold = 0.0;
	for (int i = 0; i < 8; i++) {
		vec2 d = normalize(waves[i].xy);
		float k = 6.2831 / waves[i].z;
		float c = sqrt(9.81 / k);
		float f = k * (dot(d, world.xz) - c * TIME);
		float a = waves[i].w * amplitude;
		float q = choppiness / (k * a * 8.0);
		offset.xz += q * a * d * cos(f);            // slide toward crests
		offset.y += a * sin(f);
		fold += q * a * k * sin(f);                 // approaches 1 where the surface folds
	}
	VERTEX += offset;
	foam = smoothstep(0.6, 1.0, fold);
}

void fragment() {
	ALBEDO = mix(vec3(0.02, 0.15, 0.25), vec3(0.95), foam);
	ROUGHNESS = mix(0.05, 0.6, foam);
}
```

**Roblox (Luau):** no vertex shaders, so move the bones of a skinned grid mesh (import a plane rigged with a bone grid, e.g. 20 × 20 bones) with the same Gerstner sum.

```lua
-- LocalScript. `ocean` is a MeshPart whose plane is skinned to Bone instances.
local RunService = game:GetService("RunService")
local Ocean = require(game.ReplicatedStorage.Ocean)     -- Ocean.Height from the Sea of Thieves entry
local bones = {}
for _, b in ocean:GetDescendants() do
	if b:IsA("Bone") then table.insert(bones, { bone = b, rest = b.WorldPosition }) end
end

RunService.RenderStepped:Connect(function()
	local t = workspace:GetServerTimeNow()
	for _, e in bones do
		local p = e.rest
		e.bone.WorldPosition = Vector3.new(p.X, p.Y + Ocean.Height(p.X, p.Z, t), p.Z)
	end
end)
-- Only update bones near the camera each frame if the grid is large.
```

**C# (Relic Engine):** start with a Gerstner sum on the CPU (it also drives your boat). Then move the same maths to a vertex shader, and to an FFT compute shader once you want thousands of waves.

```csharp
public readonly record struct Wave(Vector2 Dir, float Length, float Amp, float Steep);

public static Vector3 Gerstner(Vector2 xz, float t, ReadOnlySpan<Wave> waves)
{
    Vector3 p = new(xz.X, 0, xz.Y);
    foreach (var w in waves)
    {
        float k = MathF.Tau / w.Length, c = MathF.Sqrt(9.81f / k);
        var d = Vector2.Normalize(w.Dir);
        float f = k * (Vector2.Dot(d, xz) - c * t);
        float q = w.Steep / (k * w.Amp * waves.Length);       // choppiness: points slide toward crests
        p.X += q * w.Amp * d.X * MathF.Cos(f);
        p.Z += q * w.Amp * d.Y * MathF.Cos(f);
        p.Y += w.Amp * MathF.Sin(f);
    }
    return p;
}

// Foam: where neighbouring displaced points get closer than they started (the surface is folding),
// write foam into a texture that fades a little every frame.
```

For FFT: generate h0(k) once from a Phillips spectrum with your seeded RNG, then each frame run an inverse FFT in a compute shader (OpenGL 4.3+ or Vulkan) into height and displacement textures.

### How does Obra Dinn draw a ghost ship with two colours? (dithering)

**The tip:** Render greyscale, then compare each pixel against a tiled 8 × 8 **Bayer matrix** (64 thresholds): brighter than its number goes white, darker goes black. From a distance your eye mixes the dots back into grey. Add outlines, because edges vanish in two colours. The hard part: screen-fixed dots "swim" when you turn. Lucas Pope's fix was to map the pattern onto a sphere around the camera, so dots stay put when you rotate (walking still slides them, which suits a slow game).

**How to set it up:**

1. Render the scene to greyscale (lighting only, or luminance).
2. Post-process shader: `threshold = bayer8[(px % 8)][(py % 8)] / 64.0`; output white if `gray > threshold`, else black.
3. **Outlines:** an edge-detect pass on depth and normals, drawn black on light areas and white on dark.
4. **Anti-swim:** instead of screen pixel coordinates, compute the pattern coordinate from the view direction mapped onto a sphere (convert the per-pixel view ray to spherical angles and scale). Rotation then doesn't move the pattern.
5. Render at low resolution (Obra Dinn is 640 × 360) with nearest-neighbour upscaling for chunky dots.
6. **Godot:** a full-screen `ColorRect` with a `canvas_item` shader reading `screen_texture`, or a compositor effect. **Roblox:** not possible as a real shader.

**Godot (shader):** a full-screen `ColorRect` (anchors full rect) with this `canvas_item` shader. The Bayer matrix lives in the shader. For the anti-swim sphere mapping, pass the camera's basis and field of view from a script.

```glsl
shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, filter_nearest;
uniform mat3 cam_basis;          // set each frame: $Camera3D.global_transform.basis
uniform float tan_half_fov = 0.577;
uniform float aspect = 1.777;
uniform float pattern_scale = 300.0;
const int BAYER[64] = int[](
	0,32,8,40,2,34,10,42, 48,16,56,24,50,18,58,26, 12,44,4,36,14,46,6,38, 60,28,52,20,62,30,54,22,
	3,35,11,43,1,33,9,41, 51,19,59,27,49,17,57,25, 15,47,7,39,13,45,5,37, 63,31,55,23,61,29,53,21);

void fragment() {
	float g = dot(texture(screen, SCREEN_UV).rgb, vec3(0.299, 0.587, 0.114));
	// World-space view ray for this pixel, mapped onto a sphere around the camera.
	vec2 ndc = SCREEN_UV * 2.0 - 1.0;
	vec3 ray = normalize(cam_basis * vec3(ndc.x * tan_half_fov * aspect, -ndc.y * tan_half_fov, -1.0));
	vec2 sph = vec2(atan(ray.z, ray.x), asin(ray.y)) * pattern_scale;   // turning doesn't move the dots
	ivec2 p = ivec2(mod(floor(sph), 8.0));
	float threshold = (float(BAYER[p.y * 8 + p.x]) + 0.5) / 64.0;
	COLOR = vec4(vec3(g > threshold ? 1.0 : 0.0), 1.0);
}
```

Render the 3D view in a `SubViewport` at 640 × 360 (shown through a `SubViewportContainer` with stretch and nearest filtering) for chunky dots. To get screen-fixed dots instead, use `ivec2(FRAGCOORD.xy) % 8`.

**Roblox:** Roblox doesn't allow custom post-process shaders, so true dithering isn't possible. The closest look comes from `ColorCorrectionEffect` with `Saturation = -1` and high contrast, plus pixel-art textures. 2D games built in UI can pre-dither sprites in Aseprite instead.

**C# (Relic Engine):** generate the Bayer matrix in C# and upload it; the threshold test and the sphere mapping live in the post-process shader.

```csharp
// Recursive Bayer matrix: 2x2 -> 4x4 -> 8x8. Values 0..63.
static int[,] Bayer(int n)
{
    if (n == 1) return new int[,] { { 0 } };
    var s = Bayer(n / 2); var m = new int[n, n]; int h = n / 2;
    for (int y = 0; y < h; y++) for (int x = 0; x < h; x++)
    {
        int v = 4 * s[y, x];
        m[y, x] = v; m[y, x + h] = v + 2; m[y + h, x] = v + 3; m[y + h, x + h] = v + 1;
    }
    return m;
}
// var b = Bayer(8); upload as an 8x8 R8 texture with values b[y,x] * 4 (0..252), GL_NEAREST, GL_REPEAT.
```

```glsl
// Post-process fragment shader.
vec3 viewDir = normalize((uInvViewProj * vec4(uv * 2.0 - 1.0, 1.0, 1.0)).xyz); // world-space ray for this pixel
vec2 sph = vec2(atan(viewDir.z, viewDir.x), asin(viewDir.y));                    // sphere around the camera
vec2 pat = sph * uPatternScale;                                                  // turning the head doesn't move it
float threshold = texture(uBayer, pat / 8.0).r;
float g = dot(texture(uScene, uv).rgb, vec3(0.299, 0.587, 0.114));
fragColor = vec4(vec3(g > threshold ? 1.0 : 0.0), 1.0);
```

Render the scene at 640 × 360 and blit it up with nearest filtering. Add an edge pass on depth and normals for the outlines.

### How do smokes work in Counter-Strike 2? (voxel smoke)

**The tip:** Give smoke volume: divide space into voxels and flood-fill outward from the grenade, stopping at walls, so smoke fills rooms and doorways. Each voxel stores a density. To draw a pixel, march through the voxels behind it and add up the density; more smoke lets less background through. Add soft edges, swirling noise and lighting. Bullets carve a narrow tunnel that closes again; explosions clear an area that refills from the grenade.

**How to set it up:**

1. A voxel grid over the play area (e.g. 32 × 32 × 16 cells, about 0.5 m each) with a solid/empty flag baked from the level.
2. **Spawn:** BFS flood-fill from the grenade cell through empty cells, up to a volume budget, growing over about a second. Store density 0–1 per cell, falling off toward the edge.
3. Upload densities as a 3D texture each time they change.
4. **Render:** a ray-march shader on a box around the smoke. Step through it accumulating `transmittance *= exp(-density × step × sigma)`. Add 3D noise to density for swirl and simple light from the sun direction.
5. **Bullet holes:** on a shot, zero the density of cells along the ray, then let them regrow over 0.5–1 s. **Explosions:** zero a sphere, then re-flood from the source.
6. Gameplay line of sight should use the same grid on the server: sum density along the ray and block if it's above a threshold.
7. **Godot:** a `FogVolume` with a density 3D texture gets you close. **Roblox:** layered `ParticleEmitter`s for visuals, plus the server-side voxel grid for line of sight.

**Godot (GDScript + fog shader):** run the flood-fill in GDScript, upload densities as a 3D texture, and let a `FogVolume` with a fog shader draw it through the built-in volumetric fog.

```gdscript
# smoke_volume.gd (FogVolume; size = grid size * cell; material = ShaderMaterial with smoke.gdshader)
const SX := 32
const SY := 12
const SZ := 32
var density := PackedFloat32Array()
var solid := PackedByteArray()          # baked from the level: 1 = wall
var tex := ImageTexture3D.new()

func _ready() -> void:
	density.resize(SX * SY * SZ); solid.resize(SX * SY * SZ)

func i3(x: int, y: int, z: int) -> int: return (z * SY + y) * SX + x

func spawn(cell: Vector3i, max_cells := 3000) -> void:
	var queue: Array = [[cell, 0]]
	var seen := {}
	var filled := 0
	while not queue.is_empty() and filled < max_cells:
		var item: Array = queue.pop_front()
		var c: Vector3i = item[0]; var d: int = item[1]
		if c.x < 0 or c.y < 0 or c.z < 0 or c.x >= SX or c.y >= SY or c.z >= SZ: continue
		var i := i3(c.x, c.y, c.z)
		if solid[i] or seen.has(i): continue
		seen[i] = true
		density[i] = maxf(density[i], 1.0 - d / 30.0); filled += 1
		for o in [Vector3i(1,0,0), Vector3i(-1,0,0), Vector3i(0,1,0), Vector3i(0,-1,0), Vector3i(0,0,1), Vector3i(0,0,-1)]:
			queue.append([c + o, d + 1])
	upload()

func bullet_tunnel(a: Vector3i, b: Vector3i) -> void:
	for s in 50:
		var c := Vector3i(Vector3(a).lerp(Vector3(b), s / 49.0))
		if c.x >= 0 and c.y >= 0 and c.z >= 0 and c.x < SX and c.y < SY and c.z < SZ:
			density[i3(c.x, c.y, c.z)] *= 0.1
	upload()

func upload() -> void:
	var layers: Array[Image] = []
	for z in SZ:
		var img := Image.create(SX, SY, false, Image.FORMAT_RF)
		for y in SY: for x in SX: img.set_pixel(x, y, Color(density[i3(x, y, z)], 0, 0))
		layers.append(img)
	tex.create(Image.FORMAT_RF, SX, SY, SZ, false, layers)
	(material as ShaderMaterial).set_shader_parameter("density_tex", tex)
```

```glsl
// smoke.gdshader
shader_type fog;
uniform sampler3D density_tex;
uniform sampler3D noise_tex;      // optional swirl
void fog() {
	float d = texture(density_tex, UVW).r;
	d *= 0.7 + 0.6 * texture(noise_tex, UVW * 2.0 + vec3(0.0, TIME * 0.05, 0.0)).r;
	DENSITY = d * 3.0;
	ALBEDO = vec3(0.85);
}
```

**Roblox (Luau):** keep the voxel grid on the server for gameplay line of sight, and draw it with particle emitters on clustered cells.

```lua
-- Server: grid + flood fill + line of sight. Clients get the filled cells and spawn Smoke/ParticleEmitters.
local CELL, SX, SY, SZ = 4, 32, 12, 32
local ORIGIN = Vector3.new(-64, 0, -64)
local density = table.create(SX * SY * SZ, 0)
local function idx(x, y, z) return (z * SY + y) * SX + x + 1 end
local function isSolid(x, y, z): boolean
	local center = ORIGIN + Vector3.new(x + 0.5, y + 0.5, z + 0.5) * CELL
	return #workspace:GetPartBoundsInBox(CFrame.new(center), Vector3.one * CELL * 0.9) > 0 -- bake once instead in production
end

local function spawnSmoke(at: Vector3, maxCells: number)
	local c = (at - ORIGIN) / CELL
	local queue, head, seen, filled = { { math.floor(c.X), math.floor(c.Y), math.floor(c.Z), 0 } }, 1, {}, 0
	while head <= #queue and filled < maxCells do
		local x, y, z, d = table.unpack(queue[head]); head += 1
		if x >= 0 and y >= 0 and z >= 0 and x < SX and y < SY and z < SZ then
			local i = idx(x, y, z)
			if not seen[i] and not isSolid(x, y, z) then
				seen[i] = true; filled += 1
				density[i] = math.max(density[i], 1 - d / 30)
				for _, o in { {1,0,0}, {-1,0,0}, {0,1,0}, {0,-1,0}, {0,0,1}, {0,0,-1} } do
					table.insert(queue, { x + o[1], y + o[2], z + o[3], d + 1 })
				end
			end
		end
	end
end

local function blocksSight(a: Vector3, b: Vector3): boolean
	local sum = 0
	for s = 0, 49 do
		local c = (a:Lerp(b, s / 49) - ORIGIN) / CELL
		local x, y, z = math.floor(c.X), math.floor(c.Y), math.floor(c.Z)
		if x >= 0 and y >= 0 and z >= 0 and x < SX and y < SY and z < SZ then sum += density[idx(x, y, z)] end
	end
	return sum * ((b - a).Magnitude / 50 / CELL) > 2.5
end
```

**C# (Relic Engine):** the voxel flood-fill, bullet tunnels and the line-of-sight check, all on the CPU. Upload `Density` as a 3D texture for the ray-march shader.

```csharp
public sealed class SmokeVolume
{
    readonly int sx, sy, sz; readonly float cell; readonly Vector3 origin; readonly bool[] solid;
    public readonly float[] Density;

    public SmokeVolume(int sx, int sy, int sz, float cell, Vector3 origin, bool[] solid)
    { this.sx = sx; this.sy = sy; this.sz = sz; this.cell = cell; this.origin = origin; this.solid = solid; Density = new float[sx * sy * sz]; }

    public void Spawn(Vector3 at, int maxCells = 3000)        // BFS from the grenade, stopping at walls
    {
        var q = new Queue<(int x, int y, int z, int d)>(); var seen = new HashSet<int>();
        var (x0, y0, z0) = ToCell(at); q.Enqueue((x0, y0, z0, 0)); int filled = 0;
        while (q.Count > 0 && filled < maxCells)
        {
            var (x, y, z, d) = q.Dequeue(); int i = Idx(x, y, z);
            if (i < 0 || solid[i] || !seen.Add(i)) continue;
            Density[i] = MathF.Max(Density[i], 1f - d / 30f); filled++;   // thinner toward the edge
            q.Enqueue((x + 1, y, z, d + 1)); q.Enqueue((x - 1, y, z, d + 1)); q.Enqueue((x, y + 1, z, d + 1));
            q.Enqueue((x, y - 1, z, d + 1)); q.Enqueue((x, y, z + 1, d + 1)); q.Enqueue((x, y, z - 1, d + 1));
        }
    }

    public void BulletTunnel(Vector3 from, Vector3 to)        // clear cells along the shot; let them regrow
    { for (float t = 0; t <= 1; t += 0.02f) { int i = Idx(ToCell(Vector3.Lerp(from, to, t))); if (i >= 0) Density[i] *= 0.1f; } }

    public bool BlocksSight(Vector3 a, Vector3 b, float threshold = 2.5f) // server line-of-sight
    {
        float sum = 0; for (float t = 0; t <= 1; t += 0.02f) { int i = Idx(ToCell(Vector3.Lerp(a, b, t))); if (i >= 0) sum += Density[i]; }
        return sum * (Vector3.Distance(a, b) * 0.02f / cell) > threshold;
    }

    (int, int, int) ToCell(Vector3 p) { var c = (p - origin) / cell; return ((int)c.X, (int)c.Y, (int)c.Z); }
    int Idx((int x, int y, int z) c) => Idx(c.x, c.y, c.z);
    int Idx(int x, int y, int z) => x < 0 || y < 0 || z < 0 || x >= sx || y >= sy || z >= sz ? -1 : (z * sy + y) * sx + x;
}
```

Shader: ray-march the box, `transmittance *= exp(-density * stepLen * sigma)`, and add 3D noise to the density for swirl. To regrow tunnels, keep each cell's spawn density and lerp back toward it over about a second.

## AI and pathfinding

### Nobody wrote this driver. So who did? (neuroevolution)

**The tip:** The car's "eyes" are 5 rays measuring distance to the walls, plus its speed and angle to the road: 7 numbers in. Out come 2 numbers, steering and throttle (−1 to 1). In between is a small neural network with 212 weights. Nobody picks the weights; you breed them. Run 20 cars, score them, keep the best few, and fill the next generation with copies that have a few weights nudged at random. The score matters most: rewarding survival bred cars that just stood still, so score distance along the track instead. The first full lap came at generation 176 (59 s); by generation 500 it was under 33 s on racing lines nobody drew.

**How to set it up:**

1. **Sensors:** 5 raycasts fanned across about 120° in front of the car, each normalised to 0–1 by max range, plus speed / max\_speed and the angle to the track direction.
2. **Network:** for example 7 inputs, one hidden layer of 16, and 2 outputs, with `tanh` on every neuron. Store all weights in one flat array. Forward pass: `out = tanh(W·in + b)` per layer.
3. **Population:** 20 cars with random weights in \[−1, 1\]. Run them all at once and end each car when it crashes or a time limit passes.
4. **Fitness:** progress along the track (checkpoints passed, or distance along a centreline curve), not time alive. Add a small bonus for speed once laps are common.
5. **Next generation:** keep the top 2–4 unchanged (elitism). Fill the rest with copies of them where each weight has about a 5–10% chance of `+= gaussian() × 0.2`.
6. Repeat for hundreds or thousands of generations. Speed up time (Godot: `Engine.time_scale`; or run without rendering) and save the best weights to a file.
7. Ship the saved weights: at runtime, it's just the forward pass, which is very cheap.
8. **Roblox:** the forward pass is a few dozen lines of Luau; train in Studio and store weights in a ModuleScript.

**Godot (GDScript):** 5 `RayCast3D` eyes on the car, a tiny network, and a generation loop.

```gdscript
# brain.gd
class_name Brain extends RefCounted
const IN := 7
const HID := 16
const OUT := 2
var w := PackedFloat32Array()

static func random_brain() -> Brain:
	var b := Brain.new()
	b.w.resize(IN * HID + HID + HID * OUT + OUT)
	for i in b.w.size(): b.w[i] = randf_range(-1.0, 1.0)
	return b

func think(x: PackedFloat32Array) -> Vector2:            # returns (steer, throttle)
	var h := PackedFloat32Array(); h.resize(HID)
	var k := 0
	for j in HID:
		var s := 0.0
		for i in IN: s += x[i] * w[k]; k += 1
		h[j] = tanh(s + w[k]); k += 1
	var o := PackedFloat32Array(); o.resize(OUT)
	for j in OUT:
		var s := 0.0
		for i in HID: s += h[i] * w[k]; k += 1
		o[j] = tanh(s + w[k]); k += 1
	return Vector2(o[0], o[1])

func mutated(rate := 0.08, size := 0.2) -> Brain:
	var c := Brain.new(); c.w = w.duplicate()
	for i in c.w.size():
		if randf() < rate: c.w[i] += randfn(0.0, size)
	return c

# car.gd: inputs each physics frame
func sense() -> PackedFloat32Array:
	var x := PackedFloat32Array()
	for ray: RayCast3D in $Eyes.get_children():            # 5 rays fanned across ~120 degrees
		x.append(global_position.distance_to(ray.get_collision_point()) / 30.0 if ray.is_colliding() else 1.0)
	x.append(speed / max_speed)
	x.append(angle_to_track / PI)
	return x

# trainer.gd: after each generation of 20 cars
func next_generation(cars: Array) -> Array[Brain]:
	cars.sort_custom(func(a, b): return a.track_progress > b.track_progress)   # progress, not time alive
	var parents: Array[Brain] = [cars[0].brain, cars[1].brain, cars[2].brain]
	var next: Array[Brain] = parents.duplicate()
	while next.size() < 20: next.append(parents[next.size() % 3].mutated())
	return next
# Speed up training: Engine.time_scale = 8.0 and Engine.physics_ticks_per_second = 480.
```

**Roblox (Luau):** the same network; sensors are `workspace:Raycast` calls.

```lua
--!strict
local IN, HID, OUT = 7, 16, 2
local Brain = {}
Brain.__index = Brain

function Brain.random(rng: Random)
	local w = table.create(IN * HID + HID + HID * OUT + OUT, 0)
	for i = 1, #w do w[i] = rng:NextNumber(-1, 1) end
	return setmetatable({ w = w }, Brain)
end

function Brain:think(x: { number }): (number, number)
	local w, k, h = self.w, 1, table.create(HID, 0)
	for j = 1, HID do
		local s = 0
		for i = 1, IN do s += x[i] * w[k]; k += 1 end
		h[j] = math.tanh(s + w[k]); k += 1
	end
	local o = table.create(OUT, 0)
	for j = 1, OUT do
		local s = 0
		for i = 1, HID do s += h[i] * w[k]; k += 1 end
		o[j] = math.tanh(s + w[k]); k += 1
	end
	return o[1], o[2]                                   -- steer, throttle
end

function Brain:mutated(rng: Random)
	local w = table.clone(self.w)
	for i = 1, #w do
		if rng:NextNumber() < 0.08 then w[i] += (rng:NextNumber() - 0.5) * 0.4 end
	end
	return setmetatable({ w = w }, Brain)
end

-- Sensors on a car model:
local function sense(car: Model, params: RaycastParams): { number }
	local cf = car:GetPivot()
	local x = {}
	for a = -60, 60, 30 do                               -- 5 rays
		local dir = (cf * CFrame.Angles(0, math.rad(a), 0)).LookVector * 60
		local hit = workspace:Raycast(cf.Position, dir, params)
		table.insert(x, if hit then hit.Distance / 60 else 1)
	end
	table.insert(x, car.PrimaryPart.AssemblyLinearVelocity.Magnitude / 80)
	table.insert(x, car:GetAttribute("AngleToTrack") :: number / math.pi)
	return x
end
return Brain
```

**C# (Relic Engine):** the network, mutation and generation loop in plain C#.

```csharp
public sealed class Brain
{
    public const int In = 7, Hid = 16, Out = 2;
    public readonly float[] W = new float[In * Hid + Hid + Hid * Out + Out]; // 178 weights incl. biases

    public static Brain Random(Random r) { var b = new Brain(); for (int i = 0; i < b.W.Length; i++) b.W[i] = (float)(r.NextDouble() * 2 - 1); return b; }

    public (float steer, float throttle) Think(ReadOnlySpan<float> x)
    {
        Span<float> h = stackalloc float[Hid]; int k = 0;
        for (int j = 0; j < Hid; j++) { float s = 0; for (int i = 0; i < In; i++) s += x[i] * W[k++]; h[j] = MathF.Tanh(s + W[k++]); }
        Span<float> o = stackalloc float[Out];
        for (int j = 0; j < Out; j++) { float s = 0; for (int i = 0; i < Hid; i++) s += h[i] * W[k++]; o[j] = MathF.Tanh(s + W[k++]); }
        return (o[0], o[1]);
    }

    public Brain Mutated(Random r, float rate = 0.08f, float size = 0.2f)
    {
        var c = new Brain(); W.CopyTo(c.W, 0);
        for (int i = 0; i < c.W.Length; i++) if (r.NextDouble() < rate) c.W[i] += (float)Gaussian(r) * size;
        return c;
    }
    static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}

// After each generation (20 cars):
// var ranked = cars.OrderByDescending(c => c.TrackProgress).ToList();  // progress, NOT time alive
// var parents = ranked.Take(3).Select(c => c.Brain).ToList();
// next = parents.Concat(Enumerable.Range(0, 17).Select(i => parents[i % 3].Mutated(rng))).ToList();
```

Inputs: 5 raycasts normalised to 0–1, plus speed / maxSpeed and the angle to the track. Train with rendering off and a fixed timestep, then save `W` to a file with `File.WriteAllBytes` and `MemoryMarshal.AsBytes`.

### One maze. Six pathfinding algorithms.

**The tip:** (A wordless Short, so this comes from its description.) The same maze solved by DFS, BFS, Dijkstra, Greedy Best-First, A\* and Jump Point Search, on an 8-neighbour grid where straight moves cost 1, diagonals cost √2 and corners can't be cut. DFS finds *a* path, not a good one. BFS finds the fewest moves but ignores move costs. Dijkstra finds the cheapest path but searches everywhere. Greedy is fast but can be fooled. A\* is Dijkstra guided by a heuristic, the usual default. JPS is A\* that skips through open space on uniform grids. The description links to Red Blob Games and PathFinding.js.

**How to set it up, using A\* on a grid:**

1. Grid of walkable/blocked cells. The neighbours are 8 directions; skip a diagonal if either adjacent straight cell is blocked (no corner cutting).
2. Costs: 1 straight, 1.414 diagonal. Heuristic (octile distance): `h = (dx + dy) + (1.414 - 2) × min(dx, dy)`.
3. Open set as a priority queue (binary heap) ordered by `f = g + h`. Pop the lowest f; for each neighbour, if `g + cost` beats its best g, record the parent and push it.
4. Stop when you pop the goal, then follow parents back to rebuild the path.
5. **Which to pick:** A\* for one agent to one goal; a flow field (see the rats entry) for many agents to the same goals; JPS on big open uniform grids.
6. **Godot:** `AStarGrid2D` does all of this; set `diagonal_mode = DIAGONAL_MODE_ONLY_IF_NO_OBSTACLES`, `default_compute_heuristic = HEURISTIC_OCTILE`, and `jumping_enabled = true` for JPS. Use `NavigationAgent3D` for 3D navmeshes. **Roblox:** `PathfindingService:CreatePath()` then `ComputeAsync`, and follow the waypoints.

**Godot (GDScript):** `AStarGrid2D` already implements A\* and Jump Point Search on a grid.

```gdscript
var astar := AStarGrid2D.new()

func _ready() -> void:
	astar.region = Rect2i(0, 0, 64, 64)
	astar.cell_size = Vector2(16, 16)
	astar.diagonal_mode = AStarGrid2D.DIAGONAL_MODE_ONLY_IF_NO_OBSTACLES   # no corner cutting
	astar.default_compute_heuristic = AStarGrid2D.HEURISTIC_OCTILE
	astar.default_estimate_heuristic = AStarGrid2D.HEURISTIC_OCTILE
	astar.jumping_enabled = true                                         # JPS; false = plain A*
	astar.update()
	for cell in $TileMapLayer.get_used_cells():                          # walls from your tilemap
		astar.set_point_solid(cell, true)

func find_path(from: Vector2i, to: Vector2i) -> PackedVector2Array:
	return astar.get_point_path(from, to)                                # world positions
# Compare searches: HEURISTIC_MANHATTAN/EUCLIDEAN/OCTILE, or a custom heuristic returning 0 for Dijkstra.
```

**Roblox (Luau):** `PathfindingService` does A\* over a navmesh for you; add costs to steer agents.

```lua
local PathfindingService = game:GetService("PathfindingService")

local function walkTo(humanoid: Humanoid, goal: Vector3)
	local path = PathfindingService:CreatePath({
		AgentRadius = 2, AgentHeight = 5, AgentCanJump = true,
		Costs = { Water = 20, Danger = math.huge },        -- material names or PathfindingModifier labels
	})
	local root = humanoid.RootPart :: BasePart
	local ok = pcall(function() path:ComputeAsync(root.Position, goal) end)
	if not ok or path.Status ~= Enum.PathStatus.Success then return end
	for _, wp in path:GetWaypoints() do
		if wp.Action == Enum.PathWaypointAction.Jump then humanoid.Jump = true end
		humanoid:MoveTo(wp.Position)
		humanoid.MoveToFinished:Wait()
	end
end
-- Many agents to one target: use the flow field from the rats entry instead.
```

**C# (Relic Engine):** A\* on an 8-neighbour grid with no corner cutting and an octile heuristic.

```csharp
public static List<(int x, int y)>? AStar(bool[,] blocked, (int x, int y) start, (int x, int y) goal)
{
    int w = blocked.GetLength(0), h = blocked.GetLength(1);
    var g = new float[w, h]; var parent = new (int, int)?[w, h]; var closed = new bool[w, h];
    for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) g[x, y] = float.MaxValue;
    float H((int x, int y) a) { int dx = Math.Abs(a.x - goal.x), dy = Math.Abs(a.y - goal.y); return dx + dy + (1.4142f - 2f) * Math.Min(dx, dy); }

    var open = new PriorityQueue<(int x, int y), float>();
    g[start.x, start.y] = 0; open.Enqueue(start, H(start));
    while (open.TryDequeue(out var cur, out _))
    {
        if (cur == goal) { var path = new List<(int, int)>(); for ((int, int)? c = cur; c != null; c = parent[c.Value.Item1, c.Value.Item2]) path.Add(c.Value); path.Reverse(); return path; }
        if (closed[cur.x, cur.y]) continue; closed[cur.x, cur.y] = true;
        for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
        {
            if (dx == 0 && dy == 0) continue;
            int nx = cur.x + dx, ny = cur.y + dy;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h || blocked[nx, ny]) continue;
            if (dx != 0 && dy != 0 && (blocked[cur.x + dx, cur.y] || blocked[cur.x, cur.y + dy])) continue; // no corner cutting
            float ng = g[cur.x, cur.y] + (dx != 0 && dy != 0 ? 1.4142f : 1f);
            if (ng < g[nx, ny]) { g[nx, ny] = ng; parent[nx, ny] = cur; open.Enqueue((nx, ny), ng + H((nx, ny))); }
        }
    }
    return null; // no path
}
```

Swap `H` to return 0 and you have Dijkstra; drop `g` from the priority and you have Greedy Best-First. That's a quick way to compare them the way the Short does.

## Memory and workflow

### How Mario fit a whole game into 40 KB

**The tip:** Four cartridge tricks and one RAM trick. (1) Clouds and bushes are the same artwork in different colours. (2) The fire flower stores half its sprite and mirrors it. (3) The Goomba's walk is one pose flipped back and forth. (4) Levels are stored as compact instructions ("a row of bricks here, this long"), not pictures, and built from reusable pieces. (5) The camera never scrolls back, so blocks you changed behind you can be forgotten, which saves working memory.

**How to set it up (the same ideas in a modern game):**

1. **Recolour, don't duplicate:** one mesh or sprite, tinted per use (Godot: `modulate` or a material colour parameter; Roblox: one model with `Color` changed per copy).
2. **Mirror:** symmetrical sprites and meshes are made once and flipped (`flip_h`, or negative scale).
3. **Cheap animation:** a 2-frame flip often reads as walking for small enemies.
4. **Levels as data:** store levels as lists of `{type, x, y, length}` objects that a builder function turns into geometry. They're tiny to save and easy to edit, the same "data-driven content" idea as weapons or enemies as table entries.
5. **Forget what's behind you:** unload or reset state for areas the player can't return to, or only save what changed (as with Minecraft chunks).

**Godot (GDScript):** levels as JSON placements; one scene per piece, reused with tint and mirroring.

```gdscript
# level_builder.gd
const PIECES := {
	"brick_row": preload("res://pieces/brick.tscn"),
	"bush": preload("res://pieces/cloud_bush.tscn"),     # same art as the cloud
	"cloud": preload("res://pieces/cloud_bush.tscn"),
}

# level_1.json: [{"piece":"brick_row","x":10,"y":4,"length":6},{"piece":"cloud","x":3,"y":1,"tint":"ffffff"},
#                {"piece":"bush","x":7,"y":12,"tint":"3fbf3f","mirror":true}]
func build(path: String) -> void:
	var data: Array = JSON.parse_string(FileAccess.get_file_as_string(path))
	for p in data:
		for i in int(p.get("length", 1)):
			var n: Node2D = PIECES[p.piece].instantiate()
			n.position = Vector2(p.x + i, p.y) * 16
			if p.has("tint"): n.modulate = Color(p.tint)          # recolour, don't redraw
			if p.get("mirror", false): n.scale.x = -1             # mirror, don't redraw
			add_child(n)
```

**Roblox (Luau):** the same placement list in a ModuleScript; models cloned and recoloured. Roblox can't negative-scale, so mirror by rotating symmetric pieces 180° or keeping a mirrored copy of the mesh.

```lua
-- ServerScriptService/LevelBuilder.lua
local Pieces = game.ServerStorage.Pieces
local STUDS = 4

local Level1 = {
	{ piece = "BrickRow", x = 10, y = 4, length = 6 },
	{ piece = "CloudBush", x = 3, y = 1, color = Color3.new(1, 1, 1) },           -- cloud
	{ piece = "CloudBush", x = 7, y = 12, color = Color3.fromRGB(63, 191, 63) },  -- same model, bush
}

local function build(level, parent: Instance)
	for _, p in level do
		for i = 0, (p.length or 1) - 1 do
			local m = Pieces[p.piece]:Clone() :: Model
			m:PivotTo(CFrame.new((p.x + i) * STUDS, p.y * STUDS, 0) * (if p.mirror then CFrame.Angles(0, math.pi, 0) else CFrame.identity))
			if p.color then
				for _, part in m:GetDescendants() do
					if part:IsA("BasePart") and part:HasTag("Tintable") then part.Color = p.color end
				end
			end
			m.Parent = parent
		end
	end
end

build(Level1, workspace.Level)
```

**C# (Relic Engine):** levels as compact instructions, plus reuse by tint and mirror.

```csharp
public record Placement(string Piece, Vector3 At, int Length = 1, Vector3? Tint = null, bool Mirror = false);

// A whole stretch of level in a few lines instead of a huge saved scene:
public static readonly Placement[] Dock = {
    new("plank_row", new(0, 0, 0), Length: 12),
    new("crate",     new(3, 0.5f, 1), Tint: new(0.6f, 0.4f, 0.2f)),
    new("crate",     new(4, 0.5f, 1), Tint: new(0.3f, 0.3f, 0.35f)),  // same mesh, other colour
    new("lamp_post", new(11, 0, 0), Mirror: true),                  // same mesh, flipped
};

public static void Build(IEnumerable<Placement> level, Scene scene)
{
    foreach (var p in level)
        for (int i = 0; i < p.Length; i++)
        {
            var e = scene.Spawn(p.Piece, p.At + new Vector3(i, 0, 0)); // one shared mesh per piece
            if (p.Tint is { } t) e.Tint = t;
            if (p.Mirror) e.Scale = e.Scale with { X = -e.Scale.X };   // remember to flip the face winding
        }
}
```

Save levels as JSON with `System.Text.Json`. For Relic Engine's story chapters, unload a chapter's entities when the player can't go back, and save only the ones that changed.

### How AI helped build Slotbound, the $1.33M Steam hit

**The tip:** This one is a workflow tip, not a technique. The developer, Optima Arc, says he couldn't code. He started by asking AI for a square he could move with the keyboard, then built the game in Lua with LÖVE 2D over about a year. He started with GitHub Copilot and Cursor; by the Steam demo, Codex in VS Code did most of the coding, with Claude and Gemini used to think through systems. His loop was to **pick one feature, point the AI at the files it needs, spell out the rules, run the game and see what broke**. Some systems had to be rebuilt entirely. Art mixed AI tools (PixelLab, Gemini "Nano Banana"), bought sprites and an artist. The free demo got it past 100,000 wishlists before launch, and the Steam page discloses the AI use.

**How to set it up (the loop):**

1. Write the feature as rules before asking: inputs, what happens, edge cases, what must not change.
2. Give the AI only the files it touches (plus your settings and constants modules), so it doesn't invent duplicates.
3. Ask for one feature per change, then run the game immediately and test the edge cases yourself.
4. Commit to Git after each working feature so you can roll back a bad change (Rojo + Git for Roblox).
5. When a system keeps breaking, ask for a rewrite of that one module rather than more patches.
6. Ship a free demo early to build wishlists, and disclose AI use where the store asks (Steam does).

**Godot and Roblox:** the loop is the same in any engine. For Godot, keep the project in Git and give the AI the `.gd` files plus your autoload settings. For Roblox, use Rojo so scripts live as files the AI can read, and commit each working feature with Git. Name the Godot version (4.x) or say "strict Luau" in every request, because AI often writes Godot 3 or untyped Lua by default.

**C# (Relic Engine):** the same loop applies to your C# project. A feature request that works well in one go:

```text
Feature: hidden treasure glint
Files: Treasure.cs, Renderer/Effects.cs, GameSettings.cs
Rules:
- A glint plays every 4 s on each uncollected treasure within 25 m of the camera.
- No glint if the treasure is off-screen or behind a wall (raycast).
- Collecting a treasure stops its glint.
Don't change: input, saving, the camera.
Add just this; no new gameplay loop.
```

Then build (`dotnet build`), run it, try the edge cases, and commit with Git when it works.
