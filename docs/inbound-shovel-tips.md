# Inbound Shovel — every tip and how to set it up

Nov 27, 2026 · @matthew

## How to use this

Inbound Shovel is Kenneth, a professional game developer (he worked on Halo Infinite) building **Isidora's Edge**, a pixel-art metroidvania ("Hollow Knight meets Mega Man X"), in Godot. I read the full transcript of all 102 "Game Dev Secrets" Shorts and his long devlogs, tutorials and talks. Every tip, idea and workflow is grouped by topic below. Left out: promo and sponsor clips (a Viverse ad, game-jam announcements), off-topic uploads (Genshin Impact guides, League of Legends clips), and the roughly 75 multi-hour livestream VODs (Silksong playthroughs and community game showcases).

Each entry gives the lesson, then a setup with code for **Godot (GDScript)**, **Roblox (Luau)** and **C# for your Relic Engine**. Pure art or design lessons get steps instead of code where code wouldn't help.

Two ideas run through the whole channel and are worth knowing first:

- **Persistence keys:** small facts ("switch 12 is on", "Rung Tonk is dead") stored somewhere that never unloads. They're also what a save file is.
- **Decoupling:** physics, animation, input and hitboxes are separate components, so any system can say "launch the player" without knowing about the others.

**What's covered:** every video on the channel was picked through.

- **Shorts:** every short.
- **Long videos:** all 48, read from their full transcripts (devlogs, jam breakdowns, system deep-dives, Q&As and community game reviews).
- **Livestreams:** all 76 VODs (about 300 hours) of Showcase Saturday, Feedback Friday, the InboundShovel Jam streams, Silksong and House of Ashes. Each full transcript was loaded and scanned in three passes, each with a different set of design keywords. The third pass covered all 76, including the let's plays, and also looked for "idea", "consider", "maybe", "improve" and "fix", and skipped anything the first two passes had already found. Every passage where he gives a tip, critique or explanation was read. Those passages are collected in "Lessons from the livestreams", "More from the streams (second pass)" and "Third pass from the streams". Gameplay chatter and chat banter weren't transcribed word for word.

Each topic section starts with the tips from the shorts, followed by the longer write-ups. Game jams and devlogs come last.

Left out: one members-only bonus video with no transcript, off-topic videos (Genshin, League of Legends, a Zac bug clip, a Squid Game analysis, which gets one line in the jam ideation entry), chat banter, and all promo (sponsors, jam theme reveals, merch, Kickstarter, Patreon and membership pitches).

## Movement, physics and collision

The Godot snippets assume a `CharacterBody2D` player with `velocity`, `GRAVITY` and `JUMP_VELOCITY` constants, and `move_and_slide()` at the end of `_physics_process`. The Roblox snippets use the default `Humanoid` character. The C# snippets assume a Relic Engine `Player` with `Vector3 Velocity`, an `IsGrounded` flag from your collision step, and `Y` as up.

### How does gravity actually work? Fast falling

**The tip:** A jump is an upward burst of speed that gravity slows down. Using the same gravity up and down feels floaty. Increase gravity only while falling, by about 50% (his example: 750 units/s² rising, 1,125 falling).

**Godot (GDScript):**

```gdscript
const GRAVITY := 750.0
const FALL_MULT := 1.5
func apply_gravity(delta: float) -> void:
	var g := GRAVITY * (FALL_MULT if velocity.y > 0.0 else 1.0)   # +y is down in 2D
	velocity.y += g * delta
```

**Roblox (Luau):**

```lua
-- LocalScript in StarterCharacterScripts: extra downward force only while falling.
local char = script.Parent
local root = char:WaitForChild("HumanoidRootPart") :: BasePart
local att = Instance.new("Attachment", root)
local force = Instance.new("VectorForce")
force.Attachment0, force.RelativeTo, force.ApplyAtCenterOfMass = att, Enum.ActuatorRelativeTo.World, true
force.Parent = root
game:GetService("RunService").Heartbeat:Connect(function()
	local falling = root.AssemblyLinearVelocity.Y < 0
	force.Force = if falling then Vector3.new(0, -workspace.Gravity * 0.5 * root.AssemblyMass, 0) else Vector3.zero
end)
```

**C# (Relic Engine):**

```csharp
const float Gravity = 30f, FallMult = 1.5f;
void ApplyGravity(Player p, float dt)
{
    float g = Gravity * (p.Velocity.Y < 0 ? FallMult : 1f);
    p.Velocity.Y -= g * dt;
}
```

### Why am I so heavy? Gravity piling up while grounded

**The tip:** If gravity keeps adding to downward speed while you stand on the ground, walking off a ledge drops you like a rock. Set vertical speed to zero when grounded, and fix the same bug in your enemies. It's easy to miss without careful playtesting.

**Godot (GDScript):** `move_and_slide()` already zeroes `velocity.y` on floor contact; if you integrate gravity yourself, add `if is_on_floor() and velocity.y > 0.0: velocity.y = 0.0`.

**Roblox (Luau):** the Humanoid handles this, but custom physics characters need it:

```lua
if grounded and vel.Y < 0 then vel = Vector3.new(vel.X, 0, vel.Z) end
```

**C# (Relic Engine):**

```csharp
if (p.IsGrounded && p.Velocity.Y < 0) p.Velocity.Y = 0;   // players AND enemies
```

### Bro, why didn't it jump? Jump buffering

**The tip:** If the player presses jump a few frames before landing, remember the press and jump the moment it becomes possible. Without it, the game feels like it eats inputs.

**Godot (GDScript):**

```gdscript
const BUFFER := 0.1          # seconds
var buffer_left := 0.0
func _physics_process(delta: float) -> void:
	if Input.is_action_just_pressed("jump"): buffer_left = BUFFER
	buffer_left -= delta
	if buffer_left > 0.0 and can_jump():
		velocity.y = JUMP_VELOCITY
		buffer_left = 0.0
```

**Roblox (Luau):**

```lua
local UIS = game:GetService("UserInputService")
local humanoid = script.Parent:WaitForChild("Humanoid") :: Humanoid
local bufferedUntil = 0
UIS.JumpRequest:Connect(function() bufferedUntil = os.clock() + 0.1 end)
humanoid.StateChanged:Connect(function(_, new)
	if new == Enum.HumanoidStateType.Landed and os.clock() < bufferedUntil then
		humanoid:ChangeState(Enum.HumanoidStateType.Jumping)
	end
end)
```

**C# (Relic Engine):**

```csharp
float bufferLeft;
void HandleJump(Player p, Input input, float dt)
{
    if (input.Pressed(Action.Jump)) bufferLeft = 0.1f;
    bufferLeft -= dt;
    if (bufferLeft > 0 && CanJump(p)) { p.Velocity.Y = JumpSpeed; bufferLeft = 0; }
}
```

### What's up with ledges? Coyote time

**The tip:** Let the player still jump for a short time after walking off a ledge. Isidora's Edge uses 1/12 s. Exaggerated it looks silly; tuned, the game never seems to ignore a jump press.

**Godot (GDScript):**

```gdscript
const COYOTE := 1.0 / 12.0
var since_floor := 0.0
func can_jump() -> bool: return since_floor < COYOTE
func _physics_process(delta: float) -> void:
	since_floor = 0.0 if is_on_floor() else since_floor + delta
	# when jumping: since_floor = COYOTE (so it can't be reused mid-air)
```

**Roblox (Luau):**

```lua
local lastGrounded = 0
game:GetService("RunService").Heartbeat:Connect(function()
	if humanoid.FloorMaterial ~= Enum.Material.Air then lastGrounded = os.clock() end
end)
UIS.JumpRequest:Connect(function()
	if humanoid.FloorMaterial == Enum.Material.Air and os.clock() - lastGrounded < 1/12 then
		humanoid:ChangeState(Enum.HumanoidStateType.Jumping)    -- late jump after leaving a ledge
		lastGrounded = 0
	end
end)
```

**C# (Relic Engine):**

```csharp
float sinceGround;
bool CanJump(Player p) => sinceGround < 1f / 12f;
void Tick(Player p, float dt) { sinceGround = p.IsGrounded ? 0 : sinceGround + dt; }
// On jump: sinceGround = 1f;  // consume it
```

### REAL control over your character? Jump cutting

**The tip:** A fixed jump burst always reaches maximum height. When the player releases the button while still rising, set vertical speed to zero (or cut it), so a tap is a short hop and holding is a full jump.

**Godot (GDScript):**

```gdscript
if Input.is_action_just_released("jump") and velocity.y < 0.0:
	velocity.y = 0.0          # or velocity.y *= 0.4 for a softer cut
```

**Roblox (Luau):**

```lua
UIS.InputEnded:Connect(function(input)
	if input.KeyCode == Enum.KeyCode.Space or input.KeyCode == Enum.KeyCode.ButtonA then
		local v = root.AssemblyLinearVelocity
		if v.Y > 0 then root.AssemblyLinearVelocity = Vector3.new(v.X, v.Y * 0.4, v.Z) end
	end
end)
```

**C# (Relic Engine):**

```csharp
if (input.Released(Action.Jump) && p.Velocity.Y > 0) p.Velocity.Y *= 0.4f;
```

### Schrodinger's Physics? / Pogo-ing: decoupling and the pogo

**The tip:** Isidora's physics controller is completely separate from animation, input and hitboxes. You could replace all her animations with one sprite and the game still works. Because of that, anything can tell physics "launch upward": getting hit, an attack, or a pogo. Pogo (from Hollow Knight) is then trivial: the down-air attack's hitbox hits an enemy's hurtbox, and it signals the physics controller to jump.

**Godot (GDScript):**

```gdscript
# physics_controller.gd: the only thing that writes velocity
signal launched
func launch(vy: float) -> void:
	velocity.y = vy
	launched.emit()

# down_air_hitbox.gd (Area2D on the hitbox layer)
@export var physics: Node
func _on_area_entered(hurtbox: Area2D) -> void:
	hurtbox.owner.take_damage(1)
	physics.launch(-420.0)       # pogo bounce
```

**Roblox (Luau):**

```lua
-- Client: down-attack hits something pogo-able -> bounce. Server still validates damage.
local function onDownAttackHit(target: Model)
	local v = root.AssemblyLinearVelocity
	root.AssemblyLinearVelocity = Vector3.new(v.X, 50, v.Z)
	AttackRemote:FireServer(target)
end
```

**C# (Relic Engine):**

```csharp
public sealed class PhysicsController { public Vector3 Velocity; public event Action? Launched;
    public void Launch(float vy) { Velocity.Y = vy; Launched?.Invoke(); } }

// Hitbox system, decoupled from physics:
hitboxes.OnHit += (hitbox, hurtbox) =>
{
    hurtbox.Owner.TakeDamage(hitbox.Damage);
    if (hitbox.Tag == "DownAir") hitbox.Owner.Physics.Launch(14f);
};
```

### How to make icy floors (Isadora on Ice?)

**The tip:** Find out what the player is standing on, then change acceleration and friction. Ice is low acceleration and low friction. High acceleration with low friction is a different ice. Low acceleration, high friction and a lower max speed is sticky goo. The same knobs give speed floors or bouncy floors.

**Godot (GDScript):**

```gdscript
const FLOORS := {
	"normal": {"accel": 2000.0, "friction": 2000.0, "max": 200.0},
	"ice":    {"accel": 300.0,  "friction": 80.0,   "max": 220.0},
	"goo":    {"accel": 400.0,  "friction": 4000.0, "max": 90.0},
}
func floor_type() -> String:
	for i in get_slide_collision_count():
		var c := get_slide_collision(i).get_collider()
		if c and c.has_meta("floor"): return c.get_meta("floor")
	return "normal"
func move_x(dir: float, delta: float) -> void:
	var f: Dictionary = FLOORS[floor_type()]
	if dir != 0.0: velocity.x = move_toward(velocity.x, dir * f.max, f.accel * delta)
	else: velocity.x = move_toward(velocity.x, 0.0, f.friction * delta)
```

**Roblox (Luau):**

```lua
-- Humanoid walking ignores part friction, so steer it yourself on special floors.
local FLOORS = { [Enum.Material.Ice] = { accel = 8, friction = 1 }, [Enum.Material.Mud] = { accel = 10, friction = 60, max = 8 } }
local vel = Vector3.zero
game:GetService("RunService").Heartbeat:Connect(function(dt)
	local f = FLOORS[humanoid.FloorMaterial]
	if not f then vel = root.AssemblyLinearVelocity * Vector3.new(1, 0, 1); return end
	local want = humanoid.MoveDirection * (f.max or humanoid.WalkSpeed)
	local rate = if want.Magnitude > 0 then f.accel else f.friction
	vel = vel:Lerp(want, math.min(1, rate * dt / math.max(1, (want - vel).Magnitude)))
	root.AssemblyLinearVelocity = Vector3.new(vel.X, root.AssemblyLinearVelocity.Y, vel.Z)
end)
```

**C# (Relic Engine):**

```csharp
public record FloorType(float Accel, float Friction, float MaxSpeed);
static readonly Dictionary<string, FloorType> Floors = new()
{ ["normal"] = new(60, 60, 8), ["ice"] = new(8, 2, 9), ["goo"] = new(10, 120, 3) };

void MoveX(Player p, float dir, float dt)
{
    var f = Floors[p.GroundTag ?? "normal"];
    float target = dir * f.MaxSpeed, rate = dir != 0 ? f.Accel : f.Friction;
    p.Velocity.X = MoveToward(p.Velocity.X, target, rate * dt);
}
static float MoveToward(float a, float b, float d) => MathF.Abs(b - a) <= d ? b : a + MathF.Sign(b - a) * d;
```

### Conveyor Belts!

**The tip:** Don't add the belt's force to the player's move speed, because it builds up until you can't walk against it. Compute the player's own move speed normally, then add the belt's velocity only when actually moving. When jumping off, lower air friction and add a momentum burst equal to the belt speed, so belt jumps carry you.

**Godot (GDScript):**

```gdscript
var belt_speed := 0.0      # set from the floor's metadata each frame (0 off-belt)
var carry := 0.0           # momentum kept after jumping off a belt
func _physics_process(delta: float) -> void:
	# ... compute velocity.x from input as normal ...
	var own := velocity.x
	velocity.x = own + belt_speed + carry          # belt added only for this move
	move_and_slide()
	velocity.x = own                               # never let the belt accumulate
	carry = move_toward(carry, 0.0, 200.0 * delta) # low air friction

func jump() -> void:
	carry = belt_speed                             # burst of belt momentum into the air
```

**Roblox (Luau):** an anchored part with `AssemblyLinearVelocity` set is already a conveyor: characters standing on it are carried, and walking against it works.

```lua
local belt = workspace.Belt :: BasePart
belt.Anchored = true
belt.AssemblyLinearVelocity = belt.CFrame.LookVector * 12   -- studs/s along the belt
-- Jump momentum: on Jumping state, if FloorMaterial was the belt, add belt velocity to the root once.
```

**C# (Relic Engine):**

```csharp
float carry;
void Move(Player p, float dt)
{
    Vector3 own = p.Velocity;
    Vector3 belt = p.GroundEntity is ConveyorBelt c ? c.Direction * c.Speed : Vector3.Zero;
    p.Position += (own + belt + new Vector3(carry, 0, 0)) * dt;   // collide/slide here
    carry = MoveToward(carry, 0, 6f * dt);
}
void Jump(Player p) { p.Velocity.Y = JumpSpeed; if (p.GroundEntity is ConveyorBelt c) carry = c.Speed; }
```

### Anti-Gravity!

**The tip:** An anti-gravity zone is an area that flips the gravity direction while the player is inside. Flip the sprite vertically rather than rotating it: rotation looks worse, and an off-centre collider can rotate in and out of the zone every frame. Left and right also swap when upside down, and the ceiling is now a floor, so watch for out-of-bounds. It's simple enough to be a button-press ability.

**Godot (GDScript):**

```gdscript
var grav_dir := 1.0                     # 1 = down, -1 = up
func _on_zone_body_entered(b: Node) -> void: if b == self: set_flipped(true)
func _on_zone_body_exited(b: Node) -> void: if b == self: set_flipped(false)
func set_flipped(on: bool) -> void:
	grav_dir = -1.0 if on else 1.0
	up_direction = Vector2.UP * grav_dir   # so is_on_floor() works on the ceiling
	$Sprite2D.flip_v = on                  # flip, don't rotate
func apply_gravity(delta: float) -> void:
	velocity.y += GRAVITY * grav_dir * delta
# Facing: if grav_dir < 0, invert any "facing right" logic that depends on screen direction.
```

**Roblox (Luau):**

```lua
-- LocalScript. Zone part has CanCollide off. Inside it, a VectorForce reverses gravity.
local zone = workspace.AntiGravZone :: BasePart
local params = OverlapParams.new()
params.FilterType = Enum.RaycastFilterType.Include
params.FilterDescendantsInstances = { char }
local force: VectorForce -- created on the character's root as in the fast-fall example

game:GetService("RunService").Heartbeat:Connect(function()
	local inside = #workspace:GetPartsInPart(zone, params) > 0
	-- 2x gravity upward = cancel normal gravity, then pull up by the same amount
	force.Force = if inside then Vector3.new(0, 2 * workspace.Gravity * root.AssemblyMass, 0) else Vector3.zero
end)
```

**C# (Relic Engine):**

```csharp
float gravDir = -1f;    // -1 = down (Y up), +1 = up
void OnZoneEnter(Player p) { gravDir = 1f;  p.Visual.FlipY = true; }
void OnZoneExit(Player p)  { gravDir = -1f; p.Visual.FlipY = false; }
void ApplyGravity(Player p, float dt) => p.Velocity.Y += Gravity * gravDir * dt;
// Ground check must test the surface in the gravity direction (ceiling while flipped).
```

### Some Game Dev problems with SLOPES (Part 1)

**The tip:** He removed slopes from Isidora's Edge because every fix created a new problem. Gravity pulls you down slopes. Snapping to the floor fixes that but blocks jumping, so you turn snapping off when jumping. Walking downhill combines horizontal speed with gravity and you bounce off. Then enemies need all the same fixes. Without slopes, none of that exists. (His long video on slopes goes deeper; see the long-video sections.)

**Godot (GDScript):** if you keep slopes, `CharacterBody2D` has the fixes built in:

```gdscript
func _ready() -> void:
	floor_snap_length = 8.0          # stick to slopes going down
	floor_stop_on_slope = true       # don't slide when idle
	floor_constant_speed = true      # same speed up and down slopes
	floor_max_angle = deg_to_rad(46)
func jump() -> void:
	velocity.y = JUMP_VELOCITY
	apply_floor_snap()               # (snap is skipped automatically while moving up)
```

**Roblox (Luau):** the Humanoid already walks slopes; tune `humanoid.MaxSlopeAngle = 50` for what counts as walkable.

**C# (Relic Engine):**

```csharp
// Downhill: project movement onto the ground plane so you don't bounce off.
Vector3 MoveOnGround(Vector3 desired, Vector3 groundNormal) =>
    desired - groundNormal * Vector3.Dot(desired, groundNormal);
// Snap down a short distance when grounded and not jumping:
if (p.WasGrounded && p.Velocity.Y <= 0 && world.Raycast(p.Position, -Vector3.UnitY * 0.3f, out var hit))
    p.Position = hit.Point;
```

### Time is just an illusion: delta time

**The tip:** Applying gravity once per frame means a 144 Hz monitor gets 2.4× the gravity of a 60 Hz one: the game is "on the moon" at 60 fps. Multiply by the time since the last frame. It also protects against lag spikes and slower hardware.

**Godot (GDScript):** use the `delta` argument: `velocity.y += GRAVITY * delta`. Put physics in `_physics_process` (fixed 60 Hz by default).

**Roblox (Luau):** use the `dt` passed to `RunService.Heartbeat` / `RenderStepped`: `vel += gravity * dt`.

**C# (Relic Engine):** run gameplay at a fixed timestep and render in between.

```csharp
const float Step = 1f / 60f;
float acc;
void Frame(float realDt)
{
    acc += MathF.Min(realDt, 0.25f);          // clamp huge spikes
    while (acc >= Step) { Simulate(Step); acc -= Step; }
    Render(alpha: acc / Step);                // interpolate between the last two states
}
```

### NUMBER GO UP: floating-point imprecision

**The tip:** Walk far enough from the world's origin and physics breaks: jittering, failed wall jumps, getting stuck, teleporting into the floor. A 32-bit float has 1 sign bit, 8 exponent bits (which power-of-two range the number is in) and 23 mantissa bits (the steps within that range). Bigger numbers mean bigger ranges, so the steps get coarse. Fix: keep numbers small (shift the world back toward the origin) or use a bigger type.

**Godot:** build with `scons precision=double` for huge worlds, or shift the world when the player passes \~10 km (see the Outer Wilds entry in the Pragmatic Game Developer doc).

**Roblox:** precision is noticeably worse tens of thousands of studs from the origin; keep play areas close to it.

**C# (Relic Engine):** store world positions as `double` and convert to camera-relative `float` only for rendering.

### Collisions? / Schrodinger's Physics: collision layers and masks

**The tip:** His birdmen kept bumping into each other because one enemy's hitbox hit another enemy's hurtbox. Projectiles bounced off each other and Isidora could wall-climb on them. Fix both with layers: each object says which layer it's on and which layers it checks (the mask). Give the player and enemies separate hitbox and hurtbox layers; enemy hurtboxes only check the player's hitbox, and projectiles only check walls, ceilings and floors. Fewer checks also improves performance.

**Godot (GDScript):** name the layers in Project Settings > Layer Names > 2D Physics, then:

```gdscript
# 1 world, 2 player_body, 3 player_hitbox, 4 player_hurtbox, 5 enemy_hitbox, 6 enemy_hurtbox, 7 projectile
func setup_enemy_hurtbox(a: Area2D) -> void:
	a.collision_layer = 0; a.set_collision_layer_value(6, true)
	a.collision_mask = 0;  a.set_collision_mask_value(3, true)    # only the player's attacks
func setup_projectile(b: CharacterBody2D) -> void:
	b.collision_layer = 0; b.set_collision_layer_value(7, true)
	b.collision_mask = 0;  b.set_collision_mask_value(1, true)    # walls/floors only
```

**Roblox (Luau):**

```lua
local PhysicsService = game:GetService("PhysicsService")
for _, g in { "Players", "Enemies", "Projectiles" } do PhysicsService:RegisterCollisionGroup(g) end
PhysicsService:CollisionGroupSetCollidable("Enemies", "Enemies", false)
PhysicsService:CollisionGroupSetCollidable("Projectiles", "Projectiles", false)
PhysicsService:CollisionGroupSetCollidable("Projectiles", "Players", false)
-- part.CollisionGroup = "Enemies". For hit detection queries, OverlapParams/RaycastParams
-- .CollisionGroup or FilterDescendantsInstances choose what a hitbox can see.
```

**C# (Relic Engine):**

```csharp
[Flags] public enum Layer : uint { World = 1, PlayerBody = 2, PlayerHit = 4, PlayerHurt = 8, EnemyHit = 16, EnemyHurt = 32, Projectile = 64 }
public struct Collider { public Layer Layer; public Layer Mask; /* shape */ }
static bool ShouldTest(in Collider a, in Collider b) => (a.Mask & b.Layer) != 0 || (b.Mask & a.Layer) != 0;
// enemyHurt = new() { Layer = Layer.EnemyHurt, Mask = Layer.PlayerHit };
// projectile = new() { Layer = Layer.Projectile, Mask = Layer.World };
// Check ShouldTest in the broadphase, before any shape math.
```

### How do items work? Trigger zones

**The tip:** A trigger zone is a collision shape without collision: you walk through it, but it knows you entered. Unity calls them trigger colliders, Unreal trigger volumes, Godot `Area2D`/`Area3D`. A chest becomes openable with a larger zone that shows an "open" prompt; the zone's shape controls where you can open it from. They're used everywhere: cutscenes, signs, hitboxes, hurtboxes.

**Godot (GDScript):**

```gdscript
# chest.gd with an Area2D child "Reach" bigger than the chest
var player_near := false
func _ready() -> void:
	$Reach.body_entered.connect(func(b): if b.is_in_group("player"): player_near = true; $Prompt.show())
	$Reach.body_exited.connect(func(b): if b.is_in_group("player"): player_near = false; $Prompt.hide())
func _unhandled_input(e: InputEvent) -> void:
	if player_near and e.is_action_pressed("interact"): open()
```

**Roblox (Luau):** `ProximityPrompt` is a built-in trigger zone with a prompt; `MaxActivationDistance` sets its reach.

```lua
local prompt = Instance.new("ProximityPrompt")
prompt.ActionText, prompt.MaxActivationDistance = "Open", 8
prompt.Parent = chest.PrimaryPart
prompt.Triggered:Connect(function(player) openChest(chest, player) end)  -- server-side
-- Invisible zones (cutscene start): a CanCollide=false part + workspace:GetPartsInPart each Heartbeat, or .Touched.
```

**C# (Relic Engine):**

```csharp
public sealed class TriggerZone
{
    public BoundingBox Box; readonly HashSet<Entity> inside = new();
    public event Action<Entity>? Entered, Exited;
    public void Update(IEnumerable<Entity> candidates)
    {
        foreach (var e in candidates)
        {
            bool now = Box.Contains(e.Position) != ContainmentType.Disjoint;
            if (now && inside.Add(e)) Entered?.Invoke(e);
            else if (!now && inside.Remove(e)) Exited?.Invoke(e);
        }
    }
}
```

### Lock your movement before you build the world (the movement playtest build)

**The tip:** In a Metroidvania, every room depends on how far and how high the player can move. If you change the jump or the dash after building fifty rooms, you redo fifty rooms. Kenneth paused Isidora's Edge and shipped a movement-only playtest on Steam for one week: no enemies, no final art, just five regions that each stress one thing. These were Piston Hall (basic platforming and backtracking loops), the Lab (pogo and aim precision), the Solar Array (simple moving platforms, timing and a long exploration puzzle), the Cargo Bay (complex moving platforms and the limits of the surging dash) and the Finale Climb (a Path of Pain style late-game gauntlet). A hub connected them, with a tutorial and placeholder menus, saving and key binds. He also built **difficulty options into the rooms themselves**: an easy route plus a faster, harder route (for example a precise dash-jump that skips a loop). Players rated the movement 1–10. His target was an average above 9 for every skill level. The surprising lessons: the simple, straightforward area (Solar Array) was loved by everyone, the precision pogo area was the most disliked, and keyboard scored 9.1 against 7.5 on controller.

**How to set it up:**

1. Freeze content work. Build one tiny region per movement verb (jump, wall, dash, pogo, moving platforms), plus one "everything at once" finale.
2. Give every room a safe route and a skill route, so beginners and experts can both rate the same build.
3. Record where players die and how long each room takes (code below). Twenty hours of footage of people failing one hallway told him the surging dash itself was wrong, not the room.
4. Ask for a 1–10 score, a favourite area and a least favourite area. Collect controller and keyboard scores separately.
5. Only start building the real world once movement scores are high for both input types.

**Godot (GDScript):**

```gdscript
# playtest_log.gd — autoload. Records deaths and time per room to user:// as CSV.
extends Node

var _room := ""
var _room_start := 0.0
var _file: FileAccess

func _ready() -> void:
	var path := "user://playtest_%s.csv" % Time.get_datetime_string_from_system().replace(":", "-")
	_file = FileAccess.open(path, FileAccess.WRITE)
	_file.store_line("event,room,seconds,x,y,device")

func enter_room(room_name: String) -> void:
	if _room != "":
		_log("leave", Vector2.ZERO)
	_room = room_name
	_room_start = Time.get_ticks_msec() / 1000.0
	_log("enter", Vector2.ZERO)

func player_died(at: Vector2) -> void:
	_log("death", at)

func _log(event: String, at: Vector2) -> void:
	var t := Time.get_ticks_msec() / 1000.0 - _room_start
	var device := "pad" if Input.get_connected_joypads().size() > 0 else "keyboard"
	_file.store_line("%s,%s,%.2f,%d,%d,%s" % [event, _room, t, at.x, at.y, device])
	_file.flush()
```

**Roblox (Luau):**

```lua
-- ServerScriptService/PlaytestLog.server.lua
-- Clients report room changes and deaths; the server keeps a per-session log in a DataStore.
local DataStoreService = game:GetService("DataStoreService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local store = DataStoreService:GetDataStore("MovementPlaytest_v1")

local remote = Instance.new("RemoteEvent")
remote.Name = "PlaytestEvent"
remote.Parent = ReplicatedStorage

local sessions = {} -- [player] = { room = "", start = 0, rows = {} }

remote.OnServerEvent:Connect(function(player, event: string, room: string)
	if typeof(event) ~= "string" or typeof(room) ~= "string" then return end
	local s = sessions[player]
	if not s then
		s = { room = room, start = os.clock(), rows = {} }
		sessions[player] = s
	end
	if event == "enter" then
		s.room, s.start = room, os.clock()
	end
	local root = player.Character and player.Character:FindFirstChild("HumanoidRootPart")
	local pos = root and root.Position or Vector3.zero
	table.insert(s.rows, string.format("%s,%s,%.2f,%d,%d", event, s.room, os.clock() - s.start, pos.X, pos.Y))
end)

game.Players.PlayerRemoving:Connect(function(player)
	local s = sessions[player]
	if s then
		pcall(function()
			store:SetAsync(player.UserId .. "_" .. os.time(), table.concat(s.rows, "\n"))
		end)
		sessions[player] = nil
	end
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.IO;
using System.Numerics;

public sealed class PlaytestLog : IDisposable
{
    readonly StreamWriter _out;
    string _room = "";
    double _roomStart;

    public PlaytestLog(string folder)
    {
        Directory.CreateDirectory(folder);
        _out = new StreamWriter(Path.Combine(folder, $"playtest_{DateTime.Now:yyyyMMdd_HHmmss}.csv"));
        _out.WriteLine("event,room,seconds,x,y,device");
    }

    public void EnterRoom(string room, double now, bool usingPad)
    {
        if (_room.Length > 0) Write("leave", now, Vector3.Zero, usingPad);
        _room = room; _roomStart = now;
        Write("enter", now, Vector3.Zero, usingPad);
    }

    public void PlayerDied(double now, Vector3 at, bool usingPad) => Write("death", now, at, usingPad);

    void Write(string evt, double now, Vector3 at, bool pad)
    {
        _out.WriteLine($"{evt},{_room},{now - _roomStart:F2},{at.X:F0},{at.Y:F0},{(pad ? "pad" : "keyboard")}");
        _out.Flush();
    }

    public void Dispose() => _out.Dispose();
}
```

### Make the controller feel as good as the keyboard

**The tip:** His biggest playtest mistake was never testing on a controller. Keyboard players rated movement 9.1, controller players 7.5. The issues were all stick handling: dead zones too small, so the character slid when the stick rested near the centre. Micro-adjusting on a stick was hard. A small left/right bias in the axis made the down-pogo unreliable. And controllers differed from brand to brand. Fix the dead zone shape, snap near-cardinal inputs, and expose the dead zone in options.

**How to set it up:**

1. Use a **radial** dead zone on the stick's magnitude (not per axis), then rescale so movement starts at 0 just outside the dead zone.
2. For actions that need a pure direction (down-pogo, up-attack), snap the stick to the nearest of 8 directions when it is within about 22° of it.
3. Treat "down" as pressed when the down component is clearly dominant, not when it is the only non-zero axis.
4. Put "stick dead zone" and "snap strength" in the settings menu, and test with at least two controller brands.

**Godot (GDScript):**

```gdscript
const DEADZONE := 0.25
const SNAP_DEG := 22.5

func read_stick() -> Vector2:
	var raw := Vector2(Input.get_joy_axis(0, JOY_AXIS_LEFT_X), Input.get_joy_axis(0, JOY_AXIS_LEFT_Y))
	var mag := raw.length()
	if mag < DEADZONE:
		return Vector2.ZERO
	var scaled := (mag - DEADZONE) / (1.0 - DEADZONE)  # 0 just past the dead zone, 1 at full tilt
	return raw / mag * clampf(scaled, 0.0, 1.0)

func snapped_direction(v: Vector2) -> Vector2:
	if v == Vector2.ZERO:
		return v
	var step := deg_to_rad(45.0)
	var snapped_angle := roundf(v.angle() / step) * step
	if absf(angle_difference(v.angle(), snapped_angle)) <= deg_to_rad(SNAP_DEG):
		return Vector2.from_angle(snapped_angle) * v.length()
	return v

func wants_down_attack(v: Vector2) -> bool:
	return v.y > 0.5 and v.y > absf(v.x) * 1.5  # down clearly dominant
```

**Roblox (Luau):**

```lua
local UserInputService = game:GetService("UserInputService")
local DEADZONE, SNAP = 0.25, math.rad(22.5)

local stick = Vector2.zero
UserInputService.InputChanged:Connect(function(input)
	if input.KeyCode == Enum.KeyCode.Thumbstick1 then
		stick = Vector2.new(input.Position.X, -input.Position.Y) -- make +Y = down like 2D screen space
	end
end)

local function radial(v: Vector2): Vector2
	local mag = v.Magnitude
	if mag < DEADZONE then return Vector2.zero end
	local scaled = math.clamp((mag - DEADZONE) / (1 - DEADZONE), 0, 1)
	return v.Unit * scaled
end

local function snap8(v: Vector2): Vector2
	if v.Magnitude == 0 then return v end
	local a = math.atan2(v.Y, v.X)
	local step = math.pi / 4
	local s = math.floor(a / step + 0.5) * step
	if math.abs(a - s) <= SNAP then
		return Vector2.new(math.cos(s), math.sin(s)) * v.Magnitude
	end
	return v
end

local function wantsDownAttack(v: Vector2): boolean
	return v.Y > 0.5 and v.Y > math.abs(v.X) * 1.5
end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public static class StickFilter
{
    public static float DeadZone = 0.25f;               // exposed in the options menu
    const float SnapRad = 22.5f * MathF.PI / 180f;

    public static Vector2 Radial(Vector2 raw)
    {
        float mag = raw.Length();
        if (mag < DeadZone) return Vector2.Zero;
        float scaled = Math.Clamp((mag - DeadZone) / (1f - DeadZone), 0f, 1f);
        return raw / mag * scaled;
    }

    public static Vector2 Snap8(Vector2 v)
    {
        float len = v.Length();
        if (len == 0) return v;
        float a = MathF.Atan2(v.Y, v.X), step = MathF.PI / 4f;
        float s = MathF.Round(a / step) * step;
        return MathF.Abs(a - s) <= SnapRad ? new Vector2(MathF.Cos(s), MathF.Sin(s)) * len : v;
    }

    public static bool WantsDownAttack(Vector2 v) => v.Y > 0.5f && v.Y > MathF.Abs(v.X) * 1.5f;
}
```

### A dash you can cancel into another dash (the "surging dash")

**The tip:** For Metroidvania exploration he added a sprint, ledge flips that keep sprint momentum in the air, ledge climbing while sprinting, and a "surging dash" that goes through dash targets and can be cancelled into another surge. Grace timers, input buffers and dash cancels went everywhere. Playtesters found the surging dash too fast, too precise and disorienting. The ideas to fix it were to slow time briefly while aiming, or to limit aiming to 8 directions. Speedrunners also discovered a pogo-cancel right after the surge's speed applied ("David dash"). He liked it, because it is timing-based and satisfying. Keep tech that rewards timing. Fix tech that is just inconsistent.

**How to set it up:**

1. The dash is a state with its own timer. During the dash, gravity is off and velocity is fixed.
2. A "cancel window" opens after a few frames. Pressing dash in that window, while touching a dash target, starts a new surge in the newly aimed direction.
3. While the player is choosing the next surge direction, scale time down (0.3) for up to 0.25 s, and snap the aim to 8 directions.
4. Buffer the dash press for about 0.1 s so slightly early presses still count.

**Godot (GDScript):**

```gdscript
extends CharacterBody2D

const DASH_SPEED := 520.0
const DASH_TIME := 0.18
const CANCEL_OPEN := 0.06        # can cancel after this many seconds into the dash
const BUFFER := 0.1
const AIM_SLOWMO := 0.3

var dash_timer := 0.0
var dash_dir := Vector2.RIGHT
var buffer_timer := 0.0
var touching_target := false     # set by an Area2D on dash targets

func _physics_process(delta: float) -> void:
	if Input.is_action_just_pressed("dash"):
		buffer_timer = BUFFER
	buffer_timer -= delta

	var aim := snapped_aim()
	if dash_timer > 0.0:
		dash_timer -= delta
		var elapsed := DASH_TIME - dash_timer
		Engine.time_scale = AIM_SLOWMO if touching_target else 1.0
		if buffer_timer > 0.0 and touching_target and elapsed >= CANCEL_OPEN:
			start_dash(aim)              # surge again
		velocity = dash_dir * DASH_SPEED
		if dash_timer <= 0.0:
			Engine.time_scale = 1.0
	elif buffer_timer > 0.0:
		start_dash(aim)
	move_and_slide()

func start_dash(dir: Vector2) -> void:
	dash_dir = dir if dir != Vector2.ZERO else Vector2(signf(velocity.x) if velocity.x != 0 else 1.0, 0)
	dash_timer = DASH_TIME
	buffer_timer = 0.0

func snapped_aim() -> Vector2:
	var v := Input.get_vector("left", "right", "up", "down")
	if v == Vector2.ZERO:
		return v
	return Vector2.from_angle(roundf(v.angle() / (PI / 4)) * (PI / 4))
```

**Roblox (Luau):**

```lua
-- LocalScript in StarterCharacterScripts: surge dash using LinearVelocity.
local RunService = game:GetService("RunService")
local UIS = game:GetService("UserInputService")
local char = script.Parent
local root = char:WaitForChild("HumanoidRootPart")

local DASH_SPEED, DASH_TIME, CANCEL_OPEN, BUFFER = 90, 0.18, 0.06, 0.1
local att = Instance.new("Attachment", root)
local lv = Instance.new("LinearVelocity")
lv.Attachment0 = att; lv.MaxForce = math.huge; lv.Enabled = false; lv.Parent = root

local dashT, bufferT, dir = 0, 0, Vector3.new(1, 0, 0)
local touchingTarget = false -- set true by a Touched handler on parts tagged "DashTarget"

local function aim(): Vector3
	local cam = workspace.CurrentCamera
	local move = char.Humanoid.MoveDirection
	if move.Magnitude < 0.1 then return cam.CFrame.LookVector end
	local a = math.atan2(move.Z, move.X)
	local s = math.floor(a / (math.pi / 4) + 0.5) * (math.pi / 4)
	return Vector3.new(math.cos(s), 0, math.sin(s))
end

local function startDash()
	dir = aim(); dashT = DASH_TIME; bufferT = 0
	lv.VectorVelocity = dir * DASH_SPEED; lv.Enabled = true
end

UIS.InputBegan:Connect(function(i, gp)
	if not gp and i.KeyCode == Enum.KeyCode.LeftShift then bufferT = BUFFER end
end)

RunService.Heartbeat:Connect(function(dt)
	bufferT -= dt
	if dashT > 0 then
		dashT -= dt
		if bufferT > 0 and touchingTarget and (DASH_TIME - dashT) >= CANCEL_OPEN then startDash() end
		if dashT <= 0 then lv.Enabled = false end
	elseif bufferT > 0 then
		startDash()
	end
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class SurgeDash
{
    public float Speed = 9f, Duration = 0.18f, CancelOpen = 0.06f, Buffer = 0.1f, AimSlowMo = 0.3f;
    float _timer, _buffer;
    Vector3 _dir = Vector3.UnitX;
    public bool Active => _timer > 0;
    public float TimeScale { get; private set; } = 1f;   // the game loop multiplies dt by this

    public void PressDash() => _buffer = Buffer;

    // touchingTarget comes from your trigger query; aim is the stick direction on the XZ plane
    public Vector3 Tick(float dt, Vector2 aim, bool touchingTarget, Vector3 currentVelocity)
    {
        _buffer -= dt;
        if (Active)
        {
            _timer -= dt;
            TimeScale = touchingTarget ? AimSlowMo : 1f;
            if (_buffer > 0 && touchingTarget && Duration - _timer >= CancelOpen) Start(aim);
            if (!Active) TimeScale = 1f;
            return _dir * Speed;
        }
        if (_buffer > 0) { Start(aim); return _dir * Speed; }
        return currentVelocity;
    }

    void Start(Vector2 aim)
    {
        if (aim != Vector2.Zero)
        {
            float step = MathF.PI / 4f, a = MathF.Round(MathF.Atan2(aim.Y, aim.X) / step) * step;
            _dir = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
        }
        _timer = Duration; _buffer = 0;
    }
}
```

### Split the player into a "brain" and a "body"

**The tip:** In the jam version, input reading, state changes and movement were jammed into one script, so he could never get the dash to feel good. In the rewrite, one component reads input and decides the state ("wants to move right", "dashing", "wall sliding"). A separate component executes whatever state is current. The dash felt good almost immediately, because he could tune it in isolation. Two more fixes came from the same split. First, an animation controller that just *watches* the state exposed bugs he hadn't seen (leaving wall hangs early, missed wall jumps). Second, a turn-around animation bug came from the state machine favouring the left key, so switching left→right played the animation one frame late. The fix was "last pressed direction wins" input reading. He also added jump cutting (release jump early to fall sooner) and coyote time in this rewrite.

**How to set it up:**

1. `PlayerInput` builds an intent each frame: horizontal axis (last-pressed wins), jump pressed/held/released, dash pressed.
2. `PlayerStateMachine` turns intent plus physics facts (on floor, on wall) into one current state.
3. `PlayerMotor` executes the current state: accelerates, applies gravity, jump-cuts.
4. `PlayerAnimator` only reads the state and plays animations. If an animation looks wrong, the state is wrong.

**Godot (GDScript):**

```gdscript
# player_input.gd — "last pressed wins" so both directions behave the same.
class_name PlayerInput extends Node
var axis := 0.0
var _stack: Array[int] = []   # pressed directions in order

func _physics_process(_d: float) -> void:
	for pair in [["left", -1], ["right", 1]]:
		if Input.is_action_just_pressed(pair[0]): _stack.push_back(pair[1])
		if Input.is_action_just_released(pair[0]): _stack.erase(pair[1])
	axis = float(_stack.back()) if _stack.size() > 0 else 0.0

# player_motor.gd — executes the state chosen elsewhere.
class_name PlayerMotor extends Node
@export var body: CharacterBody2D
@export var input: PlayerInput
const SPEED := 160.0
const ACCEL := 1400.0
const GRAVITY := 980.0
const JUMP_V := -340.0
const JUMP_CUT := 0.45   # keep 45% of upward speed when jump is released early

func run(state: StringName, delta: float) -> void:
	var v := body.velocity
	v.x = move_toward(v.x, input.axis * SPEED, ACCEL * delta)
	if state != &"dash":
		v.y += GRAVITY * delta
	if state == &"jump_start":
		v.y = JUMP_V
	if Input.is_action_just_released("jump") and v.y < 0.0:
		v.y *= JUMP_CUT
	body.velocity = v
	body.move_and_slide()
```

**Roblox (Luau):**

```lua
-- ModuleScript PlayerInput: last-pressed-wins horizontal axis + jump cut flag.
local UIS = game:GetService("UserInputService")
local PlayerInput = { axis = 0, jumpReleased = false }
local stack = {}
local keys = { [Enum.KeyCode.A] = -1, [Enum.KeyCode.D] = 1 }

UIS.InputBegan:Connect(function(i, gp)
	if gp then return end
	local d = keys[i.KeyCode]
	if d then table.insert(stack, d) end
end)
UIS.InputEnded:Connect(function(i)
	local d = keys[i.KeyCode]
	if d then table.remove(stack, table.find(stack, d)) end
	if i.KeyCode == Enum.KeyCode.Space then PlayerInput.jumpReleased = true end
end)

function PlayerInput.update()
	PlayerInput.axis = stack[#stack] or 0
end
return PlayerInput

-- In the motor (LocalScript, Heartbeat): jump cut on the root's AssemblyLinearVelocity.
-- local v = root.AssemblyLinearVelocity
-- if PlayerInput.jumpReleased and v.Y > 0 then root.AssemblyLinearVelocity = Vector3.new(v.X, v.Y * 0.45, v.Z) end
-- PlayerInput.jumpReleased = false
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class PlayerInput
{
    readonly List<int> _stack = new();
    public float Axis => _stack.Count > 0 ? _stack[^1] : 0f;
    public void Press(int dir) { _stack.Remove(dir); _stack.Add(dir); }
    public void Release(int dir) => _stack.Remove(dir);
    public bool JumpPressed, JumpReleased;
}

public enum PState { Idle, Run, JumpStart, Air, WallSlide, Dash }

public sealed class PlayerMotor
{
    public float Speed = 6f, Accel = 60f, Gravity = 30f, JumpV = 12f, JumpCut = 0.45f;

    public Vector3 Run(PState s, PlayerInput input, Vector3 v, float dt)
    {
        float target = input.Axis * Speed;
        v.X += Math.Clamp(target - v.X, -Accel * dt, Accel * dt);
        if (s != PState.Dash) v.Y -= Gravity * dt;          // Y is up in Relic
        if (s == PState.JumpStart) v.Y = JumpV;
        if (input.JumpReleased && v.Y > 0) v.Y *= JumpCut;
        input.JumpPressed = input.JumpReleased = false;
        return v;
    }
}
```

### Should your platformer have slopes?

**The tip:** He loved slopes (Mega Man X dashing up them felt amazing) and still cut every one. **Physics:** gravity slides you down, so you need floor snapping, but then snapping stops you jumping, so you disable it when jumping. Speed differs uphill and downhill, so you compensate by the slope angle. Enemy ledge raycasts miss steep slopes and see a hole. Wall raycasts see the slope as a wall. Projectiles need all of that again. **Art:** wide stances float or clip, you need slope animations, and slopes demand tile perspective, which constrains the art style. **Level design:** slopes remove *ledge guarding* (an enemy on a ledge above you is a real challenge, and a slope lets you just walk up to it). Where you only need a height change, a jump does the job. Constraints breed creativity, and Hollow Knight has no slopes. Keep them only if they are core to your game. (In the relay jam, one dev added slopes only to unlock grind rails and half-pipes for a bike game, which is exactly that case.)

**How to set it up (if you keep them):**

1. Snap to the floor while grounded, and turn snapping off on the frame you jump.
2. Keep horizontal speed constant along the slope, or deliberately make it slower uphill and faster downhill.
3. For enemies: when the ledge ray finds nothing, cast a second, longer ray. If it hits a surface whose normal is within your max slope angle, keep walking.
4. For wall detection: only treat a hit as a wall if its normal is nearly horizontal.

**Godot (GDScript):**

```gdscript
extends CharacterBody2D
const MAX_SLOPE := deg_to_rad(46.0)

func _ready() -> void:
	floor_max_angle = MAX_SLOPE
	floor_snap_length = 6.0
	floor_constant_speed = true        # same speed up and down slopes
	floor_stop_on_slope = true         # no sliding while standing

func jump() -> void:
	velocity.y = -340.0
	floor_snap_length = 0.0            # don't glue the jump to the slope
	await get_tree().physics_frame
	floor_snap_length = 6.0

# Enemy helpers
func is_wall(normal: Vector2) -> bool:
	return absf(normal.angle_to(Vector2.UP)) > MAX_SLOPE

func ground_continues(ledge_ray: RayCast2D, slope_ray: RayCast2D) -> bool:
	if ledge_ray.is_colliding():
		return true
	return slope_ray.is_colliding() and not is_wall(slope_ray.get_collision_normal())
```

**Roblox (Luau):**

```lua
-- Humanoid already walks slopes; tune MaxSlopeAngle, and give NPCs the same checks.
local humanoid = script.Parent:WaitForChild("Humanoid")
humanoid.MaxSlopeAngle = 46

local MAX_SLOPE = math.rad(46)
local params = RaycastParams.new()
params.FilterDescendantsInstances = { script.Parent }

local function isWall(normal: Vector3): boolean
	return math.acos(math.clamp(normal:Dot(Vector3.yAxis), -1, 1)) > MAX_SLOPE
end

-- NPC: is there ground ahead (flat or walkable slope)?
local function groundAhead(root: BasePart, facing: Vector3): boolean
	local origin = root.Position + facing * 2
	local hit = workspace:Raycast(origin, Vector3.new(0, -4, 0), params)    -- short ledge ray
	if hit then return true end
	local deep = workspace:Raycast(origin, Vector3.new(0, -8, 0), params)   -- longer slope ray
	return deep ~= nil and not isWall(deep.Normal)
end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public static class SlopeRules
{
    public static float MaxSlope = 46f * MathF.PI / 180f;

    public static bool IsWall(Vector3 normal) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(normal), Vector3.UnitY), -1f, 1f)) > MaxSlope;

    // Move along the ground plane at constant speed instead of fighting gravity on the slope.
    public static Vector3 AlongSlope(Vector3 groundNormal, float horizontalInput, float speed)
    {
        var right = Vector3.Normalize(Vector3.Cross(groundNormal, -Vector3.UnitZ)); // 2.5D: tangent in XY plane
        if (right.X < 0) right = -right;
        return right * horizontalInput * speed;
    }

    // Raycast is your engine's query: (origin, dir, maxDist) -> (hit, normal)
    public static bool GroundAhead(Func<Vector3, Vector3, float, (bool hit, Vector3 n)> raycast, Vector3 feet, float facing)
    {
        var origin = feet + new Vector3(facing * 0.6f, 0.1f, 0);
        if (raycast(origin, -Vector3.UnitY, 0.4f).hit) return true;
        var deep = raycast(origin, -Vector3.UnitY, 1.2f);
        return deep.hit && !IsWall(deep.n);
    }
}
```

### Hazards that hurt and send you back to safe ground (instead of instant death)

**The tip:** He hates instant-death spikes and bottomless pits that make you redo a long section for one mistake. In Isidora's Edge, spikes and pits deal damage and put you back at the edge you fell from. Each checkpointed room is its own tough challenge instead. In the relay jam, one dev also replaced "fall damage holes" that felt unfair with visible spikes: if it can hurt you, it should look dangerous.

**How to set it up:**

1. Every frame you stand on solid, non-hazard ground, store that position as `last_safe`. Ignore moving platforms and crumbling platforms.
2. On touching a hazard: deal damage, give i-frames, freeze input briefly, then teleport to `last_safe` (optionally with a quick fade).
3. Only respawn at the room checkpoint when HP reaches 0.

**Godot (GDScript):**

```gdscript
extends CharacterBody2D
@export var hazard_damage := 1
var last_safe := Vector2.ZERO
var hp := 5
var invuln := 0.0

func _physics_process(delta: float) -> void:
	invuln -= delta
	move_and_slide()
	if is_on_floor():
		var floor_body: Object = get_last_slide_collision().get_collider() if get_slide_collision_count() > 0 else null
		if floor_body and not floor_body.is_in_group("unsafe_ground"):   # moving/crumbling platforms
			last_safe = global_position

func on_hazard_touched() -> void:   # connect from the spike/pit Area2D body_entered
	if invuln > 0.0:
		return
	hp -= hazard_damage
	if hp <= 0:
		get_tree().call_group("checkpoint", "respawn_player", self)
		return
	invuln = 1.0
	set_physics_process(false)
	await get_tree().create_timer(0.25).timeout
	global_position = last_safe
	velocity = Vector2.ZERO
	set_physics_process(true)
```

**Roblox (Luau):**

```lua
-- Server Script inside each hazard part (tagged "Hazard").
local CollectionService = game:GetService("CollectionService")
local lastSafe = {} -- [humanoid] = CFrame

game:GetService("RunService").Heartbeat:Connect(function()
	for _, player in game.Players:GetPlayers() do
		local char = player.Character
		local hum = char and char:FindFirstChildOfClass("Humanoid")
		local root = char and char:FindFirstChild("HumanoidRootPart")
		if hum and root and hum.FloorMaterial ~= Enum.Material.Air then
			local ray = workspace:Raycast(root.Position, Vector3.new(0, -4, 0))
			if ray and not CollectionService:HasTag(ray.Instance, "UnsafeGround") and not CollectionService:HasTag(ray.Instance, "Hazard") then
				lastSafe[hum] = root.CFrame
			end
		end
	end
end)

for _, part in CollectionService:GetTagged("Hazard") do
	local debounce = {}
	part.Touched:Connect(function(hit)
		local hum = hit.Parent:FindFirstChildOfClass("Humanoid")
		if not hum or debounce[hum] then return end
		debounce[hum] = true
		hum:TakeDamage(20)
		if hum.Health > 0 and lastSafe[hum] then
			hum.Parent:PivotTo(lastSafe[hum])
		end
		task.delay(1, function() debounce[hum] = nil end)
	end)
end
```

**C# (Relic Engine):**

```csharp
using System.Numerics;

public sealed class SafeGroundTracker
{
    public Vector3 LastSafe { get; private set; }
    float _invuln;

    // Call after physics each tick.
    public void Tick(float dt, bool grounded, bool groundIsUnsafe, Vector3 position)
    {
        _invuln -= dt;
        if (grounded && !groundIsUnsafe) LastSafe = position;
    }

    // Returns the new position; caller deals damage and handles death.
    public bool TryHazardHit(ref int hp, int damage, ref Vector3 position, ref Vector3 velocity)
    {
        if (_invuln > 0) return false;
        hp -= damage;
        _invuln = 1f;
        if (hp > 0) { position = LastSafe; velocity = Vector3.Zero; }
        return true;
    }
}
```

### Status conditions: slowing puddles with a "difficult walk" animation

**The tip:** The frog boss spits puddles that slow you and block dashing. To support that he built a status-condition handler on the player. The artist made a "difficult walk" cycle (like walking into a snowstorm) whose **playback speed scales with how strong the slow is**. A slight slow plays it fast, a heavy slow plays it slowly. The player feels the slow and sees it at the same moment. The same system later carries poison from the frame-data hitboxes.

**How to set it up:**

1. A `StatusHandler` holds active effects: `{id, strength, time_left}`. Effects refresh rather than stack.
2. Movement asks the handler for a speed multiplier and whether dashing is allowed.
3. The animator switches walk → difficult\_walk while any slow is active, with `speed_scale = 1 - strength`.

**Godot (GDScript):**

```gdscript
# status_handler.gd (child of the player)
class_name StatusHandler extends Node
var effects := {}   # id -> {"strength": float, "time": float, "blocks_dash": bool}

func apply(id: StringName, strength: float, duration: float, blocks_dash := false) -> void:
	effects[id] = {"strength": strength, "time": duration, "blocks_dash": blocks_dash}

func _physics_process(delta: float) -> void:
	for id in effects.keys():
		effects[id].time -= delta
		if effects[id].time <= 0.0:
			effects.erase(id)

func speed_multiplier() -> float:
	var m := 1.0
	for e in effects.values():
		m = minf(m, 1.0 - e.strength)
	return m

func can_dash() -> bool:
	return not effects.values().any(func(e): return e.blocks_dash)

# in the player: velocity.x = input_axis * SPEED * status.speed_multiplier()
# in the animator:
func update_walk_anim(sprite: AnimatedSprite2D, status: StatusHandler) -> void:
	var m := status.speed_multiplier()
	if m < 1.0:
		sprite.play("difficult_walk")
		sprite.speed_scale = clampf(m, 0.3, 1.0)
	else:
		sprite.play("walk")
		sprite.speed_scale = 1.0
```

**Roblox (Luau):**

```lua
-- ModuleScript StatusHandler (server-authoritative), one per character.
local StatusHandler = {}
StatusHandler.__index = StatusHandler

function StatusHandler.new(humanoid: Humanoid, baseSpeed: number)
	return setmetatable({ hum = humanoid, base = baseSpeed, effects = {} }, StatusHandler)
end

function StatusHandler:apply(id: string, strength: number, duration: number, blocksDash: boolean?)
	self.effects[id] = { strength = strength, t = duration, blocksDash = blocksDash == true }
end

function StatusHandler:step(dt: number)
	local mult = 1
	for id, e in self.effects do
		e.t -= dt
		if e.t <= 0 then self.effects[id] = nil else mult = math.min(mult, 1 - e.strength) end
	end
	self.hum.WalkSpeed = self.base * mult
	self.hum:SetAttribute("SlowMult", mult)          -- client animates difficult walk from this
	self.hum:SetAttribute("CanDash", not self:_blocksDash())
end

function StatusHandler:_blocksDash(): boolean
	for _, e in self.effects do if e.blocksDash then return true end end
	return false
end

return StatusHandler
-- Client: local m = hum:GetAttribute("SlowMult") or 1
-- if m < 1 then difficultTrack:Play(); difficultTrack:AdjustSpeed(math.max(m, 0.3)) end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed class StatusHandler
{
    sealed class Effect { public float Strength, Time; public bool BlocksDash; }
    readonly Dictionary<string, Effect> _fx = new();

    public void Apply(string id, float strength, float duration, bool blocksDash = false) =>
        _fx[id] = new Effect { Strength = strength, Time = duration, BlocksDash = blocksDash };

    public void Tick(float dt)
    {
        foreach (var id in _fx.Keys.ToList())
            if ((_fx[id].Time -= dt) <= 0) _fx.Remove(id);
    }

    public float SpeedMultiplier => _fx.Count == 0 ? 1f : _fx.Values.Min(e => 1f - e.Strength);
    public bool CanDash => !_fx.Values.Any(e => e.BlocksDash);

    // Animator: choose clip and playback rate
    public (string clip, float rate) WalkAnim() =>
        SpeedMultiplier < 1f ? ("difficult_walk", Math.Clamp(SpeedMultiplier, 0.3f, 1f)) : ("walk", 1f);
}
```

### What speedrunners will break (and what to keep)

**The tip:** Speedrunners played his movement build and found every hole. There was a death-warp reset. An up-attack had no knockback (a skip). An aesthetic ledge one tile too low let players skip the whole Lab (one tile higher would have blocked it). Touching a moving platform twice gave a speed boost ("zoop"), but too inconsistently to be fun. Save-and-quit reset moving platforms, and players could *move during the fade-in* and make blind jumps before seeing the screen. He also noticed that moving platforms act like **bus stops**: a skip only saves time if it catches an earlier cycle. And random junk in the way ("sewage" RNG) is just not fun in a speedrun. Keep timing-based tech that feels satisfying, and fix tech that is inconsistent or skips whole areas by accident.

**How to set it up:**

1. Never give the player control before the screen is visible: lock input until the fade-in completes.
2. Decide for every decorative ledge whether it should be standable. Block the ones that create skips with an invisible collider or a taller wall.
3. Moving platforms should continue their cycle from a global clock, not restart when a room loads, so save-and-quit gives no advantage.
4. Watch runs with an input display; mark each discovered trick "keep", "make consistent" or "remove".

**Godot (GDScript):**

```gdscript
# room_loader.gd — no input until the fade is finished; platforms follow a global clock.
@onready var fade: ColorRect = $FadeLayer/Fade

func enter_room(player: Node) -> void:
	player.set_process_input(false)
	player.set_physics_process(false)
	fade.modulate.a = 1.0
	var t := create_tween()
	t.tween_property(fade, "modulate:a", 0.0, 0.35)
	await t.finished
	player.set_process_input(true)
	player.set_physics_process(true)

# moving_platform.gd
extends AnimatableBody2D
@export var a := Vector2.ZERO
@export var b := Vector2(128, 0)
@export var period := 4.0
@export var phase := 0.0
@onready var origin := position

func _physics_process(_d: float) -> void:
	var now := Time.get_ticks_msec() / 1000.0   # global clock: reloading the room can't reset it
	var k := 0.5 - 0.5 * cos(TAU * fposmod(now / period + phase, 1.0))
	position = origin + a.lerp(b, k)
```

**Roblox (Luau):**

```lua
-- Moving platforms driven by server time so rejoining/respawning never resets them.
local RunService = game:GetService("RunService")
local CollectionService = game:GetService("CollectionService")

RunService.Heartbeat:Connect(function()
	local now = workspace:GetServerTimeNow()
	for _, p in CollectionService:GetTagged("MovingPlatform") do
		local a = p:GetAttribute("A") or Vector3.zero
		local b = p:GetAttribute("B") or Vector3.new(16, 0, 0)
		local period = p:GetAttribute("Period") or 4
		local origin = p:GetAttribute("Origin") or p.Position
		p:SetAttribute("Origin", origin)
		local k = 0.5 - 0.5 * math.cos(2 * math.pi * ((now / period) % 1))
		p.CFrame = CFrame.new(origin + a:Lerp(b, k))
	end
end)

-- Client: block controls until the loading fade is done.
-- local controls = require(player.PlayerScripts.PlayerModule):GetControls()
-- controls:Disable(); TweenService:Create(fade, TweenInfo.new(0.35), {BackgroundTransparency = 1}):Play()
-- task.wait(0.35); controls:Enable()
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class MovingPlatform
{
    public Vector3 Origin, A, B;
    public float Period = 4f, Phase;

    // globalTime = seconds since the save file started (stored in the save), not since room load
    public Vector3 PositionAt(double globalTime)
    {
        double cyc = (globalTime / Period + Phase) % 1.0;
        float k = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * (float)cyc);
        return Origin + Vector3.Lerp(A, B, k);
    }
}

public sealed class RoomEntry
{
    public float FadeTime = 0.35f;
    float _t;
    public bool InputAllowed => _t >= FadeTime;
    public float FadeAlpha => 1f - Math.Clamp(_t / FadeTime, 0f, 1f);
    public void Begin() => _t = 0;
    public void Tick(float dt) => _t += dt;
}
```

### Momentum platformers: control at low speed, readable surfaces

**The tip:** Reviewing a Sonic-like momentum game (Shortcutter), he found you couldn't stop on a ledge because momentum was hard to control at low speed. Sections that forced you to go slow broke the flow of a speed game. One-way cloud platforms didn't show how far through you had to go before landing. In a fast game, terrain must read at a glance. Make foreground tiles saturated with a dark outline on the walkable top edge, fade the background, and patch holes in background tiles so they read as solid. Use lights and level shapes as arrows toward the goal (a background shape pointing the wrong way misleads players). In a fall-heavy game (Tethergeist), a generous, slow terminal velocity gives time to react. Failing when it isn't your fault is the most frustrating feeling in a platformer.

**How to set it up:**

1. Use a speed-dependent acceleration curve: high control (snappy accel/decel) below a threshold, momentum physics above it.
2. Cap fall speed lower than feels "realistic" if the game is about falling.
3. Give one-way platforms a clear top edge and land the player on them as soon as their feet pass the top.
4. Do a squint test on screenshots: if you can't tell walkable from background, raise the contrast.

**Godot (GDScript):**

```gdscript
const LOW_SPEED := 120.0
const LOW_ACCEL := 2400.0      # precise when slow
const HIGH_ACCEL := 500.0      # momentum when fast
const FRICTION_LOW := 3000.0
const FRICTION_HIGH := 250.0
const MAX_FALL := 300.0        # generous terminal velocity

func horizontal(delta: float, axis: float) -> void:
	var slow := absf(velocity.x) < LOW_SPEED
	if axis != 0.0:
		var accel := LOW_ACCEL if slow else HIGH_ACCEL
		velocity.x = move_toward(velocity.x, axis * 600.0, accel * delta)
	else:
		velocity.x = move_toward(velocity.x, 0.0, (FRICTION_LOW if slow else FRICTION_HIGH) * delta)
	velocity.y = minf(velocity.y, MAX_FALL)
```

**Roblox (Luau):**

```lua
-- Custom momentum on a character using a VectorForce-free approach: set velocity directly each step.
local LOW_SPEED, LOW_ACCEL, HIGH_ACCEL = 12, 240, 50
local FRICTION_LOW, FRICTION_HIGH, MAX_FALL = 300, 25, 30

local function stepMomentum(root: BasePart, moveDir: Vector3, dt: number)
	local v = root.AssemblyLinearVelocity
	local flat = Vector3.new(v.X, 0, v.Z)
	local slow = flat.Magnitude < LOW_SPEED
	local target = moveDir * 60
	local rate = if moveDir.Magnitude > 0
		then (if slow then LOW_ACCEL else HIGH_ACCEL)
		else (if slow then FRICTION_LOW else FRICTION_HIGH)
	local delta = target - flat
	if delta.Magnitude > rate * dt then delta = delta.Unit * rate * dt end
	flat += delta
	root.AssemblyLinearVelocity = Vector3.new(flat.X, math.max(v.Y, -MAX_FALL), flat.Z)
end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class MomentumMotor
{
    public float LowSpeed = 2f, LowAccel = 40f, HighAccel = 8f, FrictionLow = 50f, FrictionHigh = 4f, MaxFall = 5f, TopSpeed = 10f;

    public Vector3 Step(Vector3 v, float axis, float dt)
    {
        bool slow = MathF.Abs(v.X) < LowSpeed;
        float target = axis * TopSpeed;
        float rate = axis != 0 ? (slow ? LowAccel : HighAccel) : (slow ? FrictionLow : FrictionHigh);
        if (axis == 0) target = 0;
        v.X += Math.Clamp(target - v.X, -rate * dt, rate * dt);
        v.Y = MathF.Max(v.Y, -MaxFall);   // Y up
        return v;
    }
}
```

## Combat, enemies and game feel

### About Combo Attacks: a 3-hit combo with two timers

**The tip:** Each attack starts a **cooldown timer** (you can't attack again until it ends) and a slightly longer **combo timer**. Attacking after the cooldown but while the combo timer still runs plays the next combo step instead of the basic attack. Track which step you're on. Stretching the combo timer lets you loop the combo endlessly.

**Godot (GDScript):**

```gdscript
const COOLDOWN := 0.25
const COMBO_WINDOW := 0.5
const STEPS := ["slash_1", "slash_2", "slash_3"]
var cooldown_left := 0.0
var combo_left := 0.0
var step := 0

func _physics_process(delta: float) -> void:
	cooldown_left -= delta
	combo_left -= delta
	if Input.is_action_just_pressed("attack") and cooldown_left <= 0.0:
		step = (step + 1) % STEPS.size() if combo_left > 0.0 else 0
		$AnimationPlayer.play(STEPS[step])
		cooldown_left = COOLDOWN
		combo_left = COMBO_WINDOW
```

**Roblox (Luau):**

```lua
local COOLDOWN, WINDOW = 0.25, 0.5
local steps = { animator:LoadAnimation(slash1), animator:LoadAnimation(slash2), animator:LoadAnimation(slash3) }
local readyAt, comboUntil, step = 0, 0, 0

local function attack()
	local now = os.clock()
	if now < readyAt then return end
	step = if now < comboUntil then step % #steps + 1 else 1
	steps[step]:Play()
	readyAt, comboUntil = now + COOLDOWN, now + WINDOW
	AttackRemote:FireServer(step) -- server checks its own cooldown too
end
```

**C# (Relic Engine):**

```csharp
public sealed class Combo
{
    public float Cooldown = 0.25f, Window = 0.5f;
    readonly string[] steps = { "slash_1", "slash_2", "slash_3" };
    float cooldownLeft, comboLeft; int step = -1;
    public string? TryAttack()
    {
        if (cooldownLeft > 0) return null;
        step = comboLeft > 0 ? (step + 1) % steps.Length : 0;
        cooldownLeft = Cooldown; comboLeft = Window;
        return steps[step];                       // animation + hitbox to play
    }
    public void Update(float dt) { cooldownLeft -= dt; comboLeft -= dt; }
}
```

### Stealing from Fighting Games! Hit-stop

**The tip:** Freeze the game for a moment when an attack lands. It adds weight and gives the player a beat to register the hit. He compared 1/20, 1/10, 1/5 and 1/4 s; 1/20–1/10 s suits Isidora's main slash, and heavier attacks (Bobo the frog's big kick) get more. Scale hit-stop by attack power.

**Godot (GDScript):**

```gdscript
func hit_stop(seconds: float) -> void:
	Engine.time_scale = 0.0
	await get_tree().create_timer(seconds, true, false, true).timeout   # last arg: ignore time scale
	Engine.time_scale = 1.0
# light slash: hit_stop(0.05)   heavy kick: hit_stop(0.15)
```

**Roblox (Luau):**

```lua
-- Freeze the attacker's and victim's animations (physics can't be paused globally).
local function hitStop(models: { Model }, seconds: number)
	local frozen = {}
	for _, m in models do
		local a = m:FindFirstChildWhichIsA("Animator", true)
		if a then for _, t in a:GetPlayingAnimationTracks() do t:AdjustSpeed(0); table.insert(frozen, t) end end
	end
	task.delay(seconds, function() for _, t in frozen do t:AdjustSpeed(1) end end)
end
```

**C# (Relic Engine):**

```csharp
float hitStopLeft;
public void HitStop(float seconds) => hitStopLeft = MathF.Max(hitStopLeft, seconds);
public float GameDelta(float realDt)          // pass this to gameplay systems
{
    if (hitStopLeft > 0) { hitStopLeft -= realDt; return 0f; }
    return realDt;
}
```

### Juice up basically anything! Screen shake

**The tip:** Shake the screen when something heavy happens: the boss frog landing, the player taking damage, or a small shake when the charging Rung Tonk stuns himself on a wall. Scale the shake to the strength of the event.

**Godot (GDScript):**

```gdscript
# camera_shake.gd on the Camera2D
var trauma := 0.0
func shake(amount: float) -> void: trauma = minf(1.0, trauma + amount)   # land: 0.6, hurt: 0.4, stun: 0.15
func _process(delta: float) -> void:
	trauma = maxf(0.0, trauma - delta * 1.5)
	var s := trauma * trauma
	offset = Vector2(randf_range(-1, 1), randf_range(-1, 1)) * 10.0 * s
	rotation = randf_range(-1, 1) * 0.03 * s
```

**Roblox (Luau):**

```lua
local trauma = 0
local function shake(amount: number) trauma = math.min(1, trauma + amount) end
game:GetService("RunService"):BindToRenderStep("Shake", Enum.RenderPriority.Camera.Value + 1, function(dt)
	trauma = math.max(0, trauma - dt * 1.5)
	local s, t = trauma * trauma, os.clock() * 30
	workspace.CurrentCamera.CFrame *= CFrame.new(math.noise(t) * s, math.noise(t + 50) * s, 0)
		* CFrame.Angles(0, 0, math.noise(t + 99) * 0.03 * s)
end)
```

**C# (Relic Engine):**

```csharp
float trauma;
public void Shake(float amount) => trauma = MathF.Min(1, trauma + amount);
public Matrix4x4 ShakeView(Matrix4x4 view, float time, float dt)
{
    trauma = MathF.Max(0, trauma - dt * 1.5f);
    float s = trauma * trauma;
    var offset = new Vector3(Noise(time * 30), Noise(time * 30 + 50), 0) * 0.3f * s;
    return view * Matrix4x4.CreateTranslation(offset);
}
```

### Sound Effect Magic! Pitch variation

**The tip:** Playing the identical sword swish over and over gets grating. Randomise its pitch each time between 90% and 110%; even a tiny shift removes the repetition. Add a couple of variants for your most important sounds and the soundscape feels full for little effort.

**Godot (GDScript):**

```gdscript
@export var variants: Array[AudioStream]
func play_varied(player: AudioStreamPlayer2D) -> void:
	player.stream = variants.pick_random()
	player.pitch_scale = randf_range(0.9, 1.1)
	player.play()
# Or use an AudioStreamRandomizer resource: add streams, set random_pitch = 1.1 — no code.
```

**Roblox (Luau):**

```lua
local function playVaried(variants: { Sound }, parent: Instance)
	local s = variants[math.random(#variants)]:Clone()
	s.PlaybackSpeed = 0.9 + math.random() * 0.2      -- PlaybackSpeed also shifts pitch
	s.Parent = parent
	s:Play()
	game:GetService("Debris"):AddItem(s, s.TimeLength + 0.5)
end
```

**C# (Relic Engine):**

```csharp
readonly Random rng = new();
public void PlayVaried(string[] variants, Vector3 at) =>
    Audio.Play(variants[rng.Next(variants.Length)], at, pitch: 0.9f + (float)rng.NextDouble() * 0.2f);
```

### A Simple Hitbox Trick! Generous hitboxes

**The tip:** Games aren't fair; they cheat in the player's favour. A whip that touches Isidora by one pixel technically hits, but feels unfair ("how did that hit me?"). Hollow Knight's knight has about a quarter of his head outside his hurtbox. Make the player's hurtbox smaller than the sprite, and aim for generosity, not accuracy.

**Godot:** size the player's hurtbox `CollisionShape2D` about 60–75% of the sprite and keep the head and hair outside it. Enemy hurtboxes can be full size or slightly larger, which is generous in the other direction.

**Roblox (Luau):** don't use the character's real parts for hits; check an invisible, smaller box.

```lua
local HURT_SIZE = Vector3.new(2.4, 4, 1.2)     -- smaller than the ~4x5x1 character
local function playerHurtboxHit(char: Model, attackCF: CFrame, attackSize: Vector3): boolean
	local root = char:FindFirstChild("HumanoidRootPart") :: BasePart
	local params = OverlapParams.new()
	params.FilterType = Enum.RaycastFilterType.Include
	params.FilterDescendantsInstances = { hurtboxPartFor(char) } -- a welded CanCollide=false part of HURT_SIZE
	return #workspace:GetPartBoundsInBox(attackCF, attackSize, params) > 0
end
```

**C# (Relic Engine):**

```csharp
// Player hurtbox = visual bounds shrunk around the torso.
BoundingBox PlayerHurtbox(Player p) {
    var c = p.Position + new Vector3(0, 0.8f, 0);
    var half = new Vector3(0.25f, 0.6f, 0.2f);     // visual is ~0.4 x 1.0 x 0.3 half-extents
    return new BoundingBox(c - half, c + half);
}
```

### How to Playtest! Hitbox on frame 1

**The tip:** Several testers said the pogo needed an input buffer, but it already had one. A buffer is a *solution*; the real problem was "I pressed pogo and it didn't happen". The attack had wind-up frames before the hitbox appeared, so players pressed in time but hit the spikes during the wind-up. Fix: shorter wind-up and the pogo hitbox active on frame 1 (plus a slightly longer buffer). See the playtesting entry under Design for the general lesson.

**Godot (GDScript):** in the attack animation, key `$PogoHitbox/CollisionShape2D:disabled = false` at time 0.0 rather than after the wind-up. Or enable it in code the moment the input arrives:

```gdscript
func start_pogo() -> void:
	$PogoHitbox/CollisionShape2D.set_deferred("disabled", false)   # active immediately
	$AnimationPlayer.play("pogo")                                     # visuals can still wind up
```

**Roblox (Luau):** check the hit volume on the same frame the input is received, not on an animation marker that comes later.

**C# (Relic Engine):**

```csharp
public record AttackData(string Anim, int ActiveFrom, int ActiveTo);   // frames
static readonly AttackData Pogo = new("pogo", ActiveFrom: 0, ActiveTo: 10);  // was 4..10
```

### Running Attacks can't be THAT hard, right? Split upper and lower body

**The tip:** Playing a running-attack animation made Isidora's legs stutter, because the attack's legs always started from one specific running frame, jumping ahead by however far the run animation had got. Fix: split the sprite in half. Torso, head, arms, scarf and sword are one sprite; the legs are another, and the legs just keep playing the run while the top half attacks.

**Godot (GDScript):**

```gdscript
# Two AnimatedSprite2D children: Upper and Legs
func start_running_attack() -> void:
	$Upper.play("run_attack_upper")        # legs untouched: keep their current run frame
func _process(_d: float) -> void:
	if is_on_floor() and absf(velocity.x) > 1.0 and $Legs.animation != "run":
		$Legs.play("run")
# 3D: AnimationTree with a Blend2 / OneShot filtered to upper-body bones.
```

**Roblox (Luau):** play the attack on upper-body joints only. Animations with only arm and torso keyframes, at a higher priority, layer over the running legs.

```lua
local attack = animator:LoadAnimation(runAttackUpperBodyOnly) -- authored with only torso/arm keys
attack.Priority = Enum.AnimationPriority.Action
attack:Play()                                                  -- legs keep the Movement-priority run
```

**C# (Relic Engine):**

```csharp
// Skeletal: an upper-body mask. Bones in the mask take the attack pose, others keep the run.
void BlendUpperBody(Pose run, Pose attack, Pose output, HashSet<int> upperBones)
{
    for (int b = 0; b < output.Count; b++)
        output[b] = upperBones.Contains(b) ? attack[b] : run[b];
}
```

### How to make your Aerial Attacks feel SUPER smooth! Separate smear VFX

**The tip:** The blue smear trail is mostly what makes the aerial attack look good. If landing cancels the attack animation, the smear gets cut off and looks bad. Play the smear as its own animation, separate from the character. Then canceling the character is fine, and it opens up animation-cancel mechanics to master: dash out of attacks, jump out of attacks, landing-cancel combos.

**Godot (GDScript):**

```gdscript
const SMEAR := preload("res://fx/air_smear.tscn")   # AnimatedSprite2D that frees itself when done
func air_attack() -> void:
	$AnimationPlayer.play("air_attack")
	var s := SMEAR.instantiate()
	s.flip_h = $Sprite2D.flip_h
	add_child(s)                                    # follows the player but has its own lifetime
	s.animation_finished.connect(s.queue_free)
func on_landed() -> void:
	$AnimationPlayer.play("land")                  # cancels the attack; the smear keeps playing
```

**Roblox (Luau):** use a `Trail` or a `Beam` on the sword attachment, or a separate effect part with its own tween, so stopping the character's track doesn't stop the effect.

**C# (Relic Engine):**

```csharp
// Effects live in their own list, owned by the effect system, not by the character's animator.
public void AirAttack(Player p) { p.Animator.Play("air_attack"); effects.Spawn("air_smear", attachTo: p, flipX: p.FacingLeft); }
public void OnLanded(Player p) => p.Animator.Play("land");   // smear unaffected
```

### Why don't enemies just walk off ledges? Raycasts

**The tip:** Enemies can't "see" the ground or walls. Give each one a raycast pointing down just in front of its feet (no ground means turn around) and one pointing forward (wall means turn around). Don't trap an enemy between a ledge and a wall, or it'll spin forever.

**Godot (GDScript):**

```gdscript
# Two RayCast2D children: LedgeCheck (in front, pointing down) and WallCheck (pointing forward)
var dir := 1
func _physics_process(delta: float) -> void:
	if is_on_floor() and (not $LedgeCheck.is_colliding() or $WallCheck.is_colliding()):
		dir = -dir
		$LedgeCheck.position.x *= -1
		$WallCheck.target_position.x *= -1
	velocity.x = dir * SPEED
	velocity.y += GRAVITY * delta
	move_and_slide()
```

**Roblox (Luau):**

```lua
local function patrolStep(npc: Model, dir: number): number
	local root = npc.PrimaryPart :: BasePart
	local params = RaycastParams.new(); params.FilterDescendantsInstances = { npc }
	local ahead = root.Position + Vector3.new(dir * 2, 0, 0)
	local ground = workspace:Raycast(ahead, Vector3.new(0, -6, 0), params)
	local wall = workspace:Raycast(root.Position, Vector3.new(dir * 2.5, 0, 0), params)
	if not ground or wall then dir = -dir end
	(npc:FindFirstChildOfClass("Humanoid") :: Humanoid):Move(Vector3.new(dir, 0, 0))
	return dir
end
```

**C# (Relic Engine):**

```csharp
void Patrol(Enemy e, float dt)
{
    var ahead = e.Position + new Vector3(e.Dir * 0.6f, 0.1f, 0);
    bool ground = world.Raycast(ahead, new Vector3(0, -1.5f, 0), out _, ignore: e);
    bool wall = world.Raycast(e.Position + Vector3.UnitY * 0.5f, new Vector3(e.Dir * 0.7f, 0, 0), out _, ignore: e);
    if (e.IsGrounded && (!ground || wall)) e.Dir = -e.Dir;
    e.Velocity.X = e.Dir * e.Speed;
}
```

### Enemy design notes from the enemy showcase Shorts

These Shorts show off enemies rather than teach a technique, but the designs carry lessons:

- **Tetri** (an evil wooden tree-ant): raises a shield you must get around before he takes damage, slaps you if you stay close, and throws things at range. Every distance gets a different answer.
- **Sorg** (a corrupted bunny-eared slime): squiggles along the path and charges up a slime shot. The charge-up is the readable tell.
- **Rung Tonk** (an elite, "not quite a mini-boss"): a fast charge that stuns him if he hits a wall, so you bait him into walls and jump over him for free hits. His jump attack spawns vines around where he lands, so you can't just stand next to him; you have to fully dodge. Each attack teaches a counter.
- **Usher → Corrupted Usher:** a cute mushroom with a clumsy tackle and a charged telekinetic blast, then a "fully corrupted" version with stronger, wilder versions of the same moves. Variants that escalate known moves teach the player while raising the difficulty.
- **Bobo** (a frog mini-boss): hops across the stage, licks with his tongue, body-slams and spits. Big moves get big hit-stop and screen shake.

**How to set it up:** give each attack a clear wind-up tell and a counter the player can learn, and build variants as data (same attacks with bigger numbers or extra projectiles) rather than new code.

**Godot (GDScript):**

```gdscript
# enemy_data.gd
class_name EnemyData extends Resource
@export var hp := 10
@export var speed := 60.0
@export var attacks: Array[AttackData]       # each: anim, windup, damage, projectile_count, cooldown
# usher.tres and usher_corrupted.tres share the scene; corrupted has more hp, faster windups, 3 projectiles.
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/EnemyData.lua
return {
	Usher = { HP = 10, Speed = 8, Attacks = { { Name = "Tackle", Windup = 0.6, Damage = 1 }, { Name = "Blast", Windup = 1.0, Damage = 1, Projectiles = 1 } } },
	UsherCorrupted = { HP = 25, Speed = 12, Attacks = { { Name = "Tackle", Windup = 0.35, Damage = 2 }, { Name = "Blast", Windup = 0.7, Damage = 1, Projectiles = 3 } } },
}
```

**C# (Relic Engine):**

```csharp
public record AttackDef(string Name, float Windup, int Damage, int Projectiles = 0);
public record EnemyDef(int Hp, float Speed, AttackDef[] Attacks);
public static class Enemies
{
    public static readonly EnemyDef Usher = new(10, 3f, new[] { new AttackDef("Tackle", 0.6f, 1), new AttackDef("Blast", 1.0f, 1, 1) });
    public static readonly EnemyDef UsherCorrupted = Usher with { Hp = 25, Speed = 4.5f,
        Attacks = new[] { new AttackDef("Tackle", 0.35f, 2), new AttackDef("Blast", 0.7f, 1, 3) } };
}
```

### A fighting-game frame data system for every attack

**The tip:** Fighting games describe each attack as startup frames, active frames and recovery frames, plus data for each hitbox (damage, knockback and so on). Kenneth wanted the same for every enemy attack in a 2D action platformer. He set three requirements. (1) Author hitboxes visually in the editor, never in JSON. (2) One generic system for every attack, instead of per-attack scripts full of `set_whip_frame_1()` calls. (3) Drive it from the AnimationPlayer so the data lives in one place. Storing "animation name + frame number" in each hitbox is tedious, and it breaks silently when the animator adds or removes a frame. His solution: a `FrameData` node per attack. Its children are frames: single hitbox, multi-hitbox (two or three shapes, like Zoro's three swords) or empty (hitboxes off between hits). Each hitbox has its own damage, knockback force, hit-stop, screen shake and status effect. That lets the tip of a whip poison you, or let only Bobo's feet launch you across the room. The AnimationPlayer just calls `start_attack()`, `next_frame()` and `end_attack()` on method tracks. Inspector buttons (Add single frame / Add multi-frame / Add empty frame / Clear, and per frame Add hitbox, Remove, Insert before/after) create the shapes and keep an ordered internal array in sync. A `@tool` script sets the collision layers automatically when the node is added.

**How to set it up:**

1. Create an `Area2D`-based `AttackFrameData` script with `@tool`. In `_enter_tree`, set its layer to "enemy\_hitbox" and its mask to "player\_hurtbox" if they are still at their defaults.
2. Each frame is a child `Node2D` holding one or more `CollisionShape2D` hitboxes, with exported per-hitbox data.
3. The runtime keeps an index: `start_attack()` sets index 0 and enables that frame's shapes, `next_frame()` disables the current frame's shapes and enables the next, `end_attack()` disables all.
4. In the AnimationPlayer, add a method track calling those three methods on the frames where the hit is active. Turn on Debug → Visible Collision Shapes to check the timing frame by frame.
5. Design note from the video: weak "transitional" hitboxes before a strong one let a player eat the weak hit to get i-frames through the strong one. Decide if that is a feature.

**Godot (GDScript):**

```gdscript
# attack_frame_data.gd
@tool
class_name AttackFrameData extends Area2D

const ENEMY_HITBOX_LAYER := 1 << 4
const PLAYER_HURTBOX_LAYER := 1 << 2

var _index := -1

func _enter_tree() -> void:
	if Engine.is_editor_hint() and collision_layer == 1 and collision_mask == 1:
		collision_layer = ENEMY_HITBOX_LAYER
		collision_mask = PLAYER_HURTBOX_LAYER

func _ready() -> void:
	if not Engine.is_editor_hint():
		_set_all(false)
		area_entered.connect(_on_hit)

# --- called from AnimationPlayer method tracks ---
func start_attack() -> void:
	_index = 0
	_set_frame(_index, true)

func next_frame() -> void:
	_set_frame(_index, false)
	_index += 1
	_set_frame(_index, true)

func end_attack() -> void:
	_set_all(false)
	_index = -1

# --- helpers ---
func _frames() -> Array[Node]:
	return get_children().filter(func(c): return c is Node2D)

func _set_frame(i: int, on: bool) -> void:
	var f := _frames()
	if i < 0 or i >= f.size():
		return
	for shape in f[i].get_children():
		if shape is CollisionShape2D:
			shape.set_deferred("disabled", not on)

func _set_all(on: bool) -> void:
	for i in _frames().size():
		_set_frame(i, on)

func _on_hit(hurtbox: Area2D) -> void:
	# find which active shape touched; each hitbox shape carries metadata set in the inspector
	for shape in _frames()[_index].get_children():
		if shape is CollisionShape2D and not shape.disabled:
			hurtbox.owner.take_hit({
				"damage": shape.get_meta("damage", 1),
				"knockback": shape.get_meta("knockback", 150.0),
				"hit_stop": shape.get_meta("hit_stop", 0.05),
				"shake": shape.get_meta("shake", 0.0),
				"status": shape.get_meta("status", &""),
				"from": global_position,
			})
			return
```

**Roblox (Luau):**

```lua
-- ModuleScript FrameData: an attack is a list of frames; each frame is a list of hitbox specs.
-- Hitboxes are Parts inside a Folder per frame ("Frame1", "Frame2"...), with attributes Damage, Knockback, Status.
local Players = game:GetService("Players")

local FrameData = {}
FrameData.__index = FrameData

function FrameData.new(attackFolder: Folder, owner: Model)
	local frames = {}
	for _, f in attackFolder:GetChildren() do table.insert(frames, f) end
	table.sort(frames, function(a, b) return a.Name < b.Name end)
	return setmetatable({ frames = frames, owner = owner, index = 0, hitThisAttack = {} }, FrameData)
end

local function overlapPlayers(part: BasePart, ignore: Model)
	local params = OverlapParams.new()
	params.FilterDescendantsInstances = { ignore }
	local hits = {}
	for _, p in workspace:GetPartsInPart(part, params) do
		local plr = Players:GetPlayerFromCharacter(p.Parent)
		if plr then hits[plr] = p.Parent end
	end
	return hits
end

function FrameData:startAttack() self.index = 1; self.hitThisAttack = {}; self:_check() end
function FrameData:nextFrame() self.index += 1; self:_check() end
function FrameData:endAttack() self.index = 0 end

function FrameData:_check()
	local frame = self.frames[self.index]
	if not frame then return end
	for _, box in frame:GetChildren() do
		if box:IsA("BasePart") then
			for plr, char in overlapPlayers(box, self.owner) do
				if not self.hitThisAttack[plr] then
					self.hitThisAttack[plr] = true
					local hum = char:FindFirstChildOfClass("Humanoid")
					hum:TakeDamage(box:GetAttribute("Damage") or 10)
					local dir = (char:GetPivot().Position - self.owner:GetPivot().Position).Unit
					char.PrimaryPart:ApplyImpulse(dir * (box:GetAttribute("Knockback") or 300))
				end
			end
		end
	end
end

return FrameData
-- Server: animTrack:GetMarkerReachedSignal("StartAttack"):Connect(function() fd:startAttack() end)
--         ...("NextFrame") -> fd:nextFrame(), ...("EndAttack") -> fd:endAttack()
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class Hitbox
{
    public Vector3 LocalCenter, HalfExtents;
    public int Damage = 1;
    public float Knockback = 4f, HitStop = 0.05f, Shake;
    public string Status;            // e.g. "poison"
}

public sealed class AttackFrame { public readonly List<Hitbox> Boxes = new(); } // empty list = "empty frame"

public sealed class FrameDataAttack
{
    public readonly List<AttackFrame> Frames = new();
    int _index = -1;
    readonly HashSet<object> _alreadyHit = new();

    // Called by animation events
    public void StartAttack() { _index = 0; _alreadyHit.Clear(); }
    public void NextFrame() => _index++;
    public void EndAttack() => _index = -1;

    public IEnumerable<Hitbox> ActiveBoxes =>
        _index >= 0 && _index < Frames.Count ? Frames[_index].Boxes : Array.Empty<Hitbox>();

    // overlaps(worldCenter, halfExtents) returns the hurtbox owners touching that box
    public void Resolve(Matrix4x4 ownerWorld, Func<Vector3, Vector3, IEnumerable<IHurtable>> overlaps)
    {
        foreach (var box in ActiveBoxes)
        {
            var center = Vector3.Transform(box.LocalCenter, ownerWorld);
            foreach (var target in overlaps(center, box.HalfExtents))
                if (_alreadyHit.Add(target)) target.TakeHit(box, center);
        }
    }
}

public interface IHurtable { void TakeHit(Hitbox box, Vector3 from); }
```

### One projectile controller for every projectile (with real ballistic arcs)

**The tip:** He had hand-coded every projectile: its own physics, animation, spawning and pooling. That cost 50–100 hours, and it made the game unmaintainable. When he added moving "lifter" platforms, every potion ignored them, and fixing it meant touching every projectile. Projectile-wide features (reflecting projectiles with a sword or shield and flipping their hitbox to hurt enemies) were impossible. The fix was a `ProjectilePhysicsController` node that lives inside every projectile and handles all movement, built on the engine's physics. Its settings: run on spawn (or wait for `enable()`, so Bonnie can launch her spores on an animation frame), gravity on/off and strength, horizontal/vertical speed and acceleration, **ballistics** (give a target, an arc height and a duration and it solves the launch velocity and gravity), pass through environment, stop on floor/wall/ceiling (so impact VFX don't slide), bounce off floor/wall/ceiling with a bounce ratio (1 = elastic, 0.5 = decaying, >1 = gaining) and max bounces (−1 = unlimited). It emits `hit_floor`, `hit_wall`, `hit_ceiling` and `movement_stopped`. Tune arcs by *feel*: high and fast feels like a heavy chuck, high and slow is floaty, low and fast is a heavy toss, low and slow looks weak. A stress test with hundreds of never-destroyed, perfectly elastic projectiles ran fine at 144 physics ticks per second.

**How to set it up:**

1. Ballistic solve for a 2D arc: pick a duration `T` and an apex height `h` above the higher of start/target. Gravity `g = 2h / t_up²` and `vy = -g * t_up`, where `t_up` comes from the apex height. Then `vx = dx / T`. (Code below solves it exactly.)
2. Move with `move_and_collide` each physics tick so you get the collision normal. Classify the normal as floor, wall or ceiling and apply stop or bounce rules.
3. A reflect feature then lives in one place: flip velocity, swap the hitbox's collision mask.

**Godot (GDScript):**

```gdscript
# projectile_physics.gd — child of a CharacterBody2D projectile
class_name ProjectilePhysics extends Node
signal hit_floor
signal hit_wall
signal hit_ceiling
signal movement_stopped

@export var run_on_spawn := true
@export var gravity_enabled := true
@export var gravity := 600.0
@export var initial_velocity := Vector2(200, 0)
@export var use_ballistics := false
@export var arc_height := 48.0
@export var arc_duration := 0.8
@export var stop_on_floor := false
@export var bounce_off_floor := false
@export var floor_bounce := 0.6
@export var max_floor_bounces := -1
@export var bounce_off_wall := false
@export var wall_bounce := 1.0

var body: CharacterBody2D
var velocity := Vector2.ZERO
var active := false
var _floor_bounces := 0

func _ready() -> void:
	body = get_parent()
	velocity = initial_velocity
	active = run_on_spawn

func enable() -> void: active = true

func aim_ballistic(target: Vector2) -> void:
	var d := target - body.global_position          # +y is down in Godot 2D
	var apex := minf(0.0, d.y) - arc_height          # apex above both start and target
	# time to rise to apex (t1) and fall to target (t2) under gravity g, with t1 + t2 = T
	# rise: apex = -0.5*g*t1^2  ; fall: d.y - apex = 0.5*g*t2^2
	var a := sqrt(-apex)
	var b := sqrt(d.y - apex)
	var g := 2.0 * pow((a + b) / arc_duration, 2.0)
	var t1 := a * sqrt(2.0 / g)
	gravity = g
	velocity = Vector2(d.x / arc_duration, -g * t1)

func _physics_process(delta: float) -> void:
	if not active:
		return
	if gravity_enabled:
		velocity.y += gravity * delta
	var col := body.move_and_collide(velocity * delta)
	if col == null:
		return
	var n := col.get_normal()
	if n.y < -0.7:                                   # floor
		hit_floor.emit()
		if bounce_off_floor and (max_floor_bounces < 0 or _floor_bounces < max_floor_bounces):
			_floor_bounces += 1
			velocity.y = -velocity.y * floor_bounce
		elif stop_on_floor or bounce_off_floor:
			_stop()
		else:
			velocity = velocity.slide(n)
	elif n.y > 0.7:
		hit_ceiling.emit()
		velocity.y = absf(velocity.y) * 0.5
	else:
		hit_wall.emit()
		if bounce_off_wall:
			velocity.x = -velocity.x * wall_bounce
		else:
			_stop()

func reflect(new_mask: int) -> void:                 # e.g. called by the player's sword hitbox
	velocity = -velocity
	body.collision_mask = new_mask

func _stop() -> void:
	velocity = Vector2.ZERO
	active = false
	movement_stopped.emit()
```

**Roblox (Luau):**

```lua
-- ModuleScript ProjectilePhysics: manual integration + raycasts (server-side, anchored part).
local ProjectilePhysics = {}
ProjectilePhysics.__index = ProjectilePhysics

function ProjectilePhysics.new(part: BasePart, opts)
	local self = setmetatable({}, ProjectilePhysics)
	self.part = part
	self.vel = opts.velocity or Vector3.new(30, 0, 0)
	self.gravity = opts.gravity or 60
	self.floorBounce = opts.floorBounce        -- nil = no bounce
	self.maxBounces = opts.maxBounces or -1
	self.bounces = 0
	self.active = opts.runOnSpawn ~= false
	self.onStopped = Instance.new("BindableEvent")
	self.params = RaycastParams.new()
	self.params.FilterDescendantsInstances = { part, opts.ignore }
	return self
end

-- Solve launch velocity to hit `target` in `duration` seconds with an apex `height` above the higher point.
function ProjectilePhysics:aimBallistic(target: Vector3, height: number, duration: number)
	local start = self.part.Position
	local d = target - start
	local apex = math.max(0, d.Y) + height           -- +Y is up in Roblox
	local a, b = math.sqrt(apex), math.sqrt(apex - d.Y)
	local g = 2 * ((a + b) / duration) ^ 2
	local tUp = a * math.sqrt(2 / g)
	self.gravity = g
	local flat = Vector3.new(d.X, 0, d.Z) / duration
	self.vel = flat + Vector3.new(0, g * tUp, 0)
end

function ProjectilePhysics:step(dt: number)
	if not self.active then return end
	self.vel -= Vector3.new(0, self.gravity * dt, 0)
	local move = self.vel * dt
	local hit = workspace:Raycast(self.part.Position, move, self.params)
	if not hit then
		self.part.Position += move
		return
	end
	self.part.Position = hit.Position + hit.Normal * 0.05
	if hit.Normal.Y > 0.7 and self.floorBounce and (self.maxBounces < 0 or self.bounces < self.maxBounces) then
		self.bounces += 1
		self.vel = Vector3.new(self.vel.X, -self.vel.Y * self.floorBounce, self.vel.Z)
	elseif math.abs(hit.Normal.Y) < 0.7 and self.floorBounce then
		self.vel = self.vel - 2 * self.vel:Dot(hit.Normal) * hit.Normal          -- wall reflect
	else
		self.active = false
		self.onStopped:Fire(hit)
	end
end

return ProjectilePhysics
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class ProjectilePhysics
{
    public Vector3 Position, Velocity;
    public float Gravity = 20f;
    public bool Active = true, StopOnFloor, BounceOffWalls;
    public float FloorBounce = -1f;      // <0 = no floor bounce
    public int MaxBounces = -1, Bounces;
    public event Action<Vector3> HitFloor, HitWall, Stopped;

    public void AimBallistic(Vector3 target, float height, float duration)
    {
        var d = target - Position;
        float apex = MathF.Max(0, d.Y) + height;               // Y up
        float a = MathF.Sqrt(apex), b = MathF.Sqrt(apex - d.Y);
        float g = 2f * MathF.Pow((a + b) / duration, 2f);
        float tUp = a * MathF.Sqrt(2f / g);
        Gravity = g;
        Velocity = new Vector3(d.X / duration, g * tUp, d.Z / duration);
    }

    // sweep(origin, motion) -> (hit, point, normal); your engine's shape cast
    public void Step(float dt, Func<Vector3, Vector3, (bool hit, Vector3 point, Vector3 normal)> sweep)
    {
        if (!Active) return;
        Velocity.Y -= Gravity * dt;
        var motion = Velocity * dt;
        var r = sweep(Position, motion);
        if (!r.hit) { Position += motion; return; }
        Position = r.point + r.normal * 0.01f;
        if (r.normal.Y > 0.7f)
        {
            HitFloor?.Invoke(r.point);
            if (FloorBounce >= 0 && (MaxBounces < 0 || Bounces < MaxBounces)) { Bounces++; Velocity.Y = -Velocity.Y * FloorBounce; }
            else Stop();
        }
        else
        {
            HitWall?.Invoke(r.point);
            if (BounceOffWalls) Velocity = Vector3.Reflect(Velocity, r.normal); else Stop();
        }
    }

    public void Reflect() => Velocity = -Velocity;   // sword parry: also swap the hitbox's team
    void Stop() { Velocity = Vector3.Zero; Active = false; Stopped?.Invoke(Position); }
}
```

### Enemy architecture: shared components, and one small coded brain per enemy

**The tip:** His first AI system had three layers: States, State Executives (which run states sequentially, randomly and so on) and an AI Controller that picks the highest-priority *valid* executive (an "unaware" patrol that is always valid, a "threatened" one when the player is in range). He built it as drag-and-drop nodes so enemies could be made without code. Two problems appeared. Enemies flipped executives mid-jump, which he fixed by marking states **interruptible** (walk) or **non-interruptible** (attack jump), with some states that **force** an interrupt (death). Worse, even "walk back and forth and tackle" became a spaghetti of nodes, and per-placement tweaks were impossible inside nested instanced scenes. His big lesson: he had designed the tool for a non-programmer designer (a habit from Halo), but on his own game *he* is the designer, and programming is his strongest skill. Build tools for your own strengths. Version 2 keeps what was good: shared drop-in components (an `EnemyPhysicsController` for walking/jumping/gravity, toggle gravity for fliers; an `EnemyHurtbox` that instantly gives health, damage and i-frames; a hitbox controller). Each enemy gets a small state machine *in code* on its root node, with all per-placement settings exported on the root. Behaviour levels are switched by detection zones: unthreatened, aware (in projectile range), threatened (in melee range), and optionally hyper-threatened or an "overhead" zone against pogo. A base enemy class with idle/move/turn states is duplicated for each new enemy.

**How to set it up:**

1. Make `Enemy` a base class with exports for physics, hurtbox and the per-level behaviour choices.
2. Add `Area2D` children named `AwareZone` and `ThreatZone`. Their enter/exit signals set `level`.
3. `_physics_process` runs `match level`, but only switches state when the current state is interruptible or the new state forces it.
4. Expose behaviour per placement (patrol time, which attack, start state). A level designer can then make one enemy idle-only just by changing an inspector field.

**Godot (GDScript):**

```gdscript
# enemy.gd — base class; each enemy type extends it and overrides _think().
class_name Enemy extends CharacterBody2D

enum Level { UNTHREATENED, AWARE, THREATENED }
@export var patrol_time := 3.0
@export var unthreatened_state := &"patrol"     # per-placement: "idle" makes it stand still
@export var threatened_attack := &"random"       # or "tackle", "spit"...

@onready var physics: EnemyPhysics = $EnemyPhysics      # shared component
@onready var hurtbox: EnemyHurtbox = $EnemyHurtbox      # shared component
var level := Level.UNTHREATENED
var state := &"idle"
var state_interruptible := true
var player: Node2D

func _ready() -> void:
	$AwareZone.body_entered.connect(_on_aware_entered)
	$AwareZone.body_exited.connect(_on_aware_exited)
	$ThreatZone.body_entered.connect(_on_threat_entered)
	$ThreatZone.body_exited.connect(_on_threat_exited)
	hurtbox.died.connect(_on_died)

func _on_aware_entered(b: Node2D) -> void:
	if b.is_in_group("player"):
		player = b
		level = Level.AWARE

func _on_aware_exited(b: Node2D) -> void:
	if b == player:
		level = Level.UNTHREATENED

func _on_threat_entered(b: Node2D) -> void:
	if b == player:
		level = Level.THREATENED

func _on_threat_exited(b: Node2D) -> void:
	if b == player:
		level = Level.AWARE

func _on_died() -> void:
	change_state(&"die", false, true)

func change_state(s: StringName, interruptible := true, force := false) -> void:
	if not state_interruptible and not force:
		return
	state = s
	state_interruptible = interruptible

func finish_state() -> void:                 # call when a non-interruptible state ends
	state_interruptible = true

func _physics_process(delta: float) -> void:
	if state_interruptible:
		_think()
	physics.run(state, delta)

func _think() -> void:                       # override per enemy
	match level:
		Level.UNTHREATENED: change_state(unthreatened_state)
		Level.AWARE: change_state(&"chase")
		Level.THREATENED: change_state(&"tackle", false)   # finish_state() at the end of the anim
```

**Roblox (Luau):**

```lua
-- ModuleScript Enemy: shared base; per-enemy modules override think().
local Enemy = {}
Enemy.__index = Enemy

function Enemy.new(model: Model, config)
	local self = setmetatable({}, Enemy)
	self.model, self.config = model, config        -- config from attributes, e.g. model:GetAttribute("UnthreatenedState")
	self.hum = model:FindFirstChildOfClass("Humanoid")
	self.state, self.interruptible = "idle", true
	self.level = "unthreatened"
	self.hum.Died:Connect(function() self:changeState("die", false, true) end)
	return self
end

function Enemy:changeState(s: string, interruptible: boolean?, force: boolean?)
	if not self.interruptible and not force then return end
	self.state, self.interruptible = s, interruptible ~= false
end

function Enemy:finishState() self.interruptible = true end

function Enemy:updateLevel(playerPos: Vector3?)
	if not playerPos then self.level = "unthreatened"; return end
	local d = (playerPos - self.model:GetPivot().Position).Magnitude
	self.level = if d < self.config.threatRange then "threatened"
		elseif d < self.config.awareRange then "aware" else "unthreatened"
end

function Enemy:think()            -- override per enemy type
	if self.level == "unthreatened" then self:changeState(self.config.unthreatenedState or "patrol")
	elseif self.level == "aware" then self:changeState("chase")
	else self:changeState("tackle", false) end
end

function Enemy:step(dt: number, playerPos: Vector3?)
	self:updateLevel(playerPos)
	if self.interruptible then self:think() end
	-- shared physics component runs self.state (walk, chase via hum:MoveTo, etc.)
end

return Enemy
```

**C# (Relic Engine):**

```csharp
using System.Numerics;

public enum ThreatLevel { Unthreatened, Aware, Threatened }

public abstract class Enemy
{
    public float AwareRange = 8f, ThreatRange = 2.5f;
    public string UnthreatenedState = "patrol";     // per-placement setting from the level file
    public string State { get; private set; } = "idle";
    bool _interruptible = true;
    public ThreatLevel Level { get; private set; }
    public Vector3 Position;

    protected readonly EnemyPhysics Physics = new();    // shared component
    public readonly EnemyHurtbox Hurtbox = new();       // shared component

    protected Enemy() => Hurtbox.Died += () => ChangeState("die", false, force: true);

    public void ChangeState(string s, bool interruptible = true, bool force = false)
    {
        if (!_interruptible && !force) return;
        State = s; _interruptible = interruptible;
    }
    public void FinishState() => _interruptible = true;

    public void Tick(float dt, Vector3? player)
    {
        float d = player.HasValue ? Vector3.Distance(player.Value, Position) : float.MaxValue;
        Level = d < ThreatRange ? ThreatLevel.Threatened : d < AwareRange ? ThreatLevel.Aware : ThreatLevel.Unthreatened;
        if (_interruptible) Think();
        Physics.Run(this, State, dt);
    }

    protected virtual void Think()
    {
        switch (Level)
        {
            case ThreatLevel.Unthreatened: ChangeState(UnthreatenedState); break;
            case ThreatLevel.Aware: ChangeState("chase"); break;
            default: ChangeState("tackle", interruptible: false); break;
        }
    }
}

public sealed class EnemyPhysics { public void Run(Enemy e, string state, float dt) { /* walk/jump/gravity per state */ } }
public sealed class EnemyHurtbox { public int Hp = 3; public event System.Action Died; public void Hit(int dmg) { if ((Hp -= dmg) <= 0) Died?.Invoke(); } }
```

### Flying enemies that chase, flee and hover naturally (the donut)

**The tip:** Version 1 was a stationary sentry that threw potions, plus a Mega Man-style owl flying a path and dropping eggs. Once the sentry looked like a creature, not reacting to hits broke the illusion, and nobody felt the need to engage the owl. He studied Hollow Knight's flying bugs. They pick a target point at a set distance from the player, attack if in range with line of sight and off cooldown, "chill" (jitter in place) at the target, and otherwise fly toward it. That alone gives chasing and fleeing. Version 2 bolted flight onto the grounded physics controller as a "direction type" and caused side effects (what does "turn around at a wall" mean for a flier?). Lesson: make separate `FlyingEnemyPhysics` and `GroundedEnemyPhysics` controllers. Version 3 is the **donut**: an inner radius (too close → flee to a point in the ring), an outer radius (too far → chase toward the ring) and the ring itself (happy: hover and face the player directly). This fixed enemies overshooting their target point, turning around and stopping while facing the wrong way. Sprites that must face their travel direction only flip when the normalized horizontal component passes a threshold, which stops flicker while flying straight down after a knockback.

**How to set it up:**

1. Compute the distance to the player. If it is inside the inner radius, pick a flee target on the ring along the line away from the player. If it is outside the outer radius, target the nearest point on the ring. Otherwise stay in "chill" and hover.
2. Accelerate toward the target with max speed and damping (no gravity).
3. Attack when in range, with line of sight, and the cooldown is ready.
4. Flip the sprite only when `abs(dir.x) > 0.3`, or always face the player for creatures that can hover backwards.

**Godot (GDScript):**

```gdscript
class_name FlyingEnemy extends CharacterBody2D
@export var inner_radius := 60.0
@export var outer_radius := 110.0
@export var max_speed := 90.0
@export var accel := 300.0
@export var attack_range := 140.0
@export var attack_cooldown := 2.0
@export var faces_travel := false
var player: Node2D
var _cd := 0.0
@onready var sprite: Sprite2D = $Sprite2D

func _physics_process(delta: float) -> void:
	_cd -= delta
	var to_player := player.global_position - global_position
	var dist := to_player.length()
	var desired := Vector2.ZERO
	if dist < inner_radius:
		var ring_point := player.global_position - to_player.normalized() * (inner_radius + outer_radius) * 0.5
		desired = (ring_point - global_position).normalized() * max_speed      # flee
	elif dist > outer_radius:
		desired = to_player.normalized() * max_speed                          # chase
	else:
		desired = Vector2(sin(Time.get_ticks_msec() * 0.004), cos(Time.get_ticks_msec() * 0.003)) * 12.0  # chill jitter
	velocity = velocity.move_toward(desired, accel * delta)
	move_and_slide()

	if dist < attack_range and _cd <= 0.0 and _has_line_of_sight():
		_cd = attack_cooldown
		attack()

	var dir := velocity.normalized()
	if faces_travel:
		if absf(dir.x) > 0.3:
			sprite.flip_h = dir.x < 0.0
	else:
		sprite.flip_h = to_player.x < 0.0

func _has_line_of_sight() -> bool:
	var q := PhysicsRayQueryParameters2D.create(global_position, player.global_position, 1)  # layer 1 = world
	return get_world_2d().direct_space_state.intersect_ray(q).is_empty()

func attack() -> void:
	pass  # spawn projectile aimed at player
```

**Roblox (Luau):**

```lua
-- Server: donut flight for an anchored-free flying NPC using AlignPosition-free direct velocity.
local INNER, OUTER, MAX_SPEED, ACCEL = 12, 22, 25, 60

local function stepFlyer(root: BasePart, playerPos: Vector3, vel: Vector3, dt: number): Vector3
	local toP = playerPos - root.Position
	local dist = toP.Magnitude
	local desired
	if dist < INNER then
		local ring = playerPos - toP.Unit * (INNER + OUTER) / 2
		desired = (ring - root.Position).Unit * MAX_SPEED
	elseif dist > OUTER then
		desired = toP.Unit * MAX_SPEED
	else
		local t = os.clock()
		desired = Vector3.new(math.sin(t * 4), math.cos(t * 3), 0) * 3
	end
	local delta = desired - vel
	if delta.Magnitude > ACCEL * dt then delta = delta.Unit * ACCEL * dt end
	vel += delta
	root.AssemblyLinearVelocity = vel
	-- face the player (yaw only)
	local flat = Vector3.new(playerPos.X, root.Position.Y, playerPos.Z)
	root.CFrame = CFrame.lookAt(root.Position, flat)
	return vel
end

return stepFlyer
-- Give the root a VectorForce/AntiGravity (or set workspace gravity compensation) so it doesn't fall.
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class DonutFlyer
{
    public float Inner = 3f, Outer = 6f, MaxSpeed = 5f, Accel = 15f, FlipThreshold = 0.3f;
    public Vector3 Position, Velocity;
    public bool FacingLeft;

    public void Tick(float dt, Vector3 player, float time)
    {
        var toP = player - Position;
        float dist = toP.Length();
        Vector3 desired;
        if (dist < Inner)
        {
            var ring = player - Vector3.Normalize(toP) * (Inner + Outer) * 0.5f;
            desired = Vector3.Normalize(ring - Position) * MaxSpeed;
        }
        else if (dist > Outer) desired = Vector3.Normalize(toP) * MaxSpeed;
        else desired = new Vector3(MathF.Sin(time * 4f), MathF.Cos(time * 3f), 0) * 0.5f;   // chill

        var delta = desired - Velocity;
        float max = Accel * dt;
        if (delta.Length() > max) delta = Vector3.Normalize(delta) * max;
        Velocity += delta;
        Position += Velocity * dt;

        if (Velocity.LengthSquared() > 0.0001f)
        {
            var dir = Vector3.Normalize(Velocity);
            if (MathF.Abs(dir.X) > FlipThreshold) FacingLeft = dir.X < 0;   // no flicker on vertical moves
        }
    }
}
```

### A shield enemy that is fun: hit the shield, get countered

**The tip:** Tetri, a rooted tree enemy, took two and a half years to become fun. The design mixed Mega Man's Hammer Joe (big telegraphed windup) with the Met (hides in a shell, vulnerable when attacking). The goal was an enemy that controls space while the player chooses when to engage. Each fix improved something without solving it. A ranged branch-throw covered the "too far for the shield, too close to ignore" distance. Hitting the shield shortened the shield timer, so players could control the pace (risky: you might be mid-combo when he swings). A ballistic arcing throw with real targeting replaced a straight stick that "hit nobody". The old one felt dumb, and getting hit by it felt like your own fault. The ballistic throw made dodging satisfying and getting hit fair. He also left a weak spot directly above, because he can't throw too high. But standing in front of the shield was still boring waiting. The real fix came from Hollow Knight's Stalking Devout: **when you hit the shield, he instantly counterattacks with no windup**. Fusing the "lower shield" and "attack" animations into one counter animation created the loop he wanted: wait it out safely, or bait the counter, dodge it and punish. The lessons: step back and look for the simple answer, and keep playtesting and changing what isn't fun.

**How to set it up:**

1. States: `idle`, `shield` (when the player is in melee range), `throw` (mid range), `slap` (after the shield timer ends), `counter`.
2. While shielded, any hit on the shield is blocked and immediately enters `counter`: a short, fast attack with no windup.
3. After `counter` or `slap`, open a vulnerable window before shielding again.
4. Prototype it with a coloured rectangle first. Prototyping is cheap, and art is the expensive part.

**Godot (GDScript):**

```gdscript
class_name ShieldEnemy extends Enemy
@export var shield_time := 2.5
@export var vulnerable_time := 0.8
var _t := 0.0
@onready var anim: AnimationPlayer = $AnimationPlayer

func _think() -> void:
	match level:
		Level.THREATENED:
			if state not in [&"shield", &"counter", &"slap", &"vulnerable"]:
				change_state(&"shield", true)
				_t = shield_time
				anim.play("shield_up")
		Level.AWARE:
			change_state(&"throw", false)
			anim.play("throw")          # anim calls spawn_ballistic_branch() then finish_state()
		_:
			change_state(&"idle")

func _physics_process(delta: float) -> void:
	super(delta)
	_t -= delta
	if state == &"shield" and _t <= 0.0:
		change_state(&"slap", false, true)
		anim.play("deshield_slap")
	elif state == &"vulnerable" and _t <= 0.0:
		finish_state()

# called by EnemyHurtbox before damage is applied; return true to block
func on_hit_received(_from: Vector2) -> bool:
	if state == &"shield":
		change_state(&"counter", false, true)
		anim.play("counter")          # fused deshield+attack, no windup
		return true
	return false

func on_attack_anim_finished() -> void:       # from anim track at end of counter/slap
	state_interruptible = true
	change_state(&"vulnerable", false, true)
	_t = vulnerable_time
```

**Roblox (Luau):**

```lua
-- Server module piece for a shield enemy; damage goes through blockOrTake().
local ShieldEnemy = setmetatable({}, { __index = require(script.Parent.Enemy) })
ShieldEnemy.__index = ShieldEnemy

function ShieldEnemy.new(model, config)
	local self = setmetatable(require(script.Parent.Enemy).new(model, config), ShieldEnemy)
	self.shieldT, self.vulnT = 0, 0
	return self
end

function ShieldEnemy:think()
	if self.level == "threatened" and self.state ~= "shield" then
		self:changeState("shield"); self.shieldT = 2.5
	elseif self.level == "aware" then
		self:changeState("throw", false)            -- animation marker spawns a ballistic projectile
	elseif self.level == "unthreatened" then
		self:changeState("idle")
	end
end

function ShieldEnemy:step(dt, playerPos)
	self.shieldT -= dt; self.vulnT -= dt
	if self.state == "shield" and self.shieldT <= 0 then self:changeState("slap", false, true) end
	if self.state == "vulnerable" and self.vulnT <= 0 then self:finishState() end
	getmetatable(ShieldEnemy).__index.step(self, dt, playerPos)
end

-- Player hits call this instead of hum:TakeDamage directly.
function ShieldEnemy:blockOrTake(damage: number)
	if self.state == "shield" then
		self:changeState("counter", false, true)   -- instant counter, no windup
		return
	end
	self.hum:TakeDamage(damage)
end

function ShieldEnemy:onAttackFinished()             -- animation "End" marker
	self.interruptible = true
	self:changeState("vulnerable", false, true)
	self.vulnT = 0.8
end

return ShieldEnemy
```

**C# (Relic Engine):**

```csharp
public sealed class ShieldEnemy : Enemy
{
    public float ShieldTime = 2.5f, VulnerableTime = 0.8f;
    float _t;

    protected override void Think()
    {
        if (Level == ThreatLevel.Threatened && State is not ("shield" or "counter" or "slap" or "vulnerable"))
        { ChangeState("shield"); _t = ShieldTime; }
        else if (Level == ThreatLevel.Aware) ChangeState("throw", interruptible: false);
        else if (Level == ThreatLevel.Unthreatened) ChangeState("idle");
    }

    public void Update(float dt)
    {
        _t -= dt;
        if (State == "shield" && _t <= 0) ChangeState("slap", false, force: true);
        if (State == "vulnerable" && _t <= 0) FinishState();
    }

    // Returns true if the hit was blocked.
    public bool OnHitReceived()
    {
        if (State != "shield") return false;
        ChangeState("counter", false, force: true);   // fused deshield+attack anim, zero windup
        return true;
    }

    public void OnAttackAnimFinished()
    {
        FinishState();
        ChangeState("vulnerable", false, force: true);
        _t = VulnerableTime;
    }
}
```

### Boss AI that reacts to the player instead of rolling dice

**The tip:** Bobo, the frog mini-boss, first chose moves with a six-sided die. It felt like all six eyes were closed. He missed a player who just stood still, so it felt stupid. The fix: the boss watches **zones** of the arena (rectangles). Each zone maps to attacks that can actually hit there. If the player is airborne, use the upward tongue swipes or the spit. If grounded, use the low tongues or the shockwave. Each action has a **weight that decreases every time it is used**. An action used three times in a row is removed from the list until something else happens. If the player keeps doing the same thing, the boss hops to the other side to change the pace. Now his attacks only miss when the player dodges them. The other fix was the hop phase: it was trivial (dash under, chase and hit his back), and landing shockwaves were trivial too (just jump them). So when the player stays close behind him during a hop, he randomly does a "potato kick". The player can wait it out, or keep chasing and be ready to dodge.

**How to set it up:**

1. Define zones as rectangles in arena space, each with a list of `{action, base_weight}`.
2. Each decision: find the player's zone, copy its action list, multiply each weight by `decay^uses` (for example 0.6) and drop any action with 3 consecutive uses. Pick by weighted random.
3. Reset the consecutive counter when a different action is picked. Slowly restore weights over time.
4. Add a fallback "reposition" action whose weight grows while the player stays in the same zone.

**Godot (GDScript):**

```gdscript
class_name ZoneBossBrain extends Node
const DECAY := 0.6
const MAX_REPEAT := 3

# zones: Array of {"rect": Rect2, "actions": {StringName: float}}
@export var zones: Array[Dictionary] = []
var uses := {}             # action -> times used recently
var last_action := &""
var repeat := 0
var same_zone_time := 0.0
var _last_zone := -1

func choose(player_pos: Vector2, delta_since_last: float) -> StringName:
	var zi := -1
	for i in zones.size():
		if (zones[i].rect as Rect2).has_point(player_pos):
			zi = i
			break
	same_zone_time = same_zone_time + delta_since_last if zi == _last_zone else 0.0
	_last_zone = zi
	var options := {}
	if zi >= 0:
		for a in zones[zi].actions:
			if a == last_action and repeat >= MAX_REPEAT:
				continue
			options[a] = zones[zi].actions[a] * pow(DECAY, uses.get(a, 0))
	options[&"hop_to_other_side"] = 0.2 + same_zone_time * 0.3    # grows if the player camps
	var pick := _weighted(options)
	repeat = repeat + 1 if pick == last_action else 1
	last_action = pick
	uses[pick] = uses.get(pick, 0) + 1
	for a in uses.keys():                     # slowly forgive older uses
		if a != pick:
			uses[a] = maxi(0, uses[a] - 1)
	return pick

func _weighted(options: Dictionary) -> StringName:
	var total := 0.0
	for w in options.values(): total += w
	var r := randf() * total
	for a in options:
		r -= options[a]
		if r <= 0.0:
			return a
	return options.keys()[0]
```

**Roblox (Luau):**

```lua
-- ModuleScript ZoneBossBrain (server)
local Brain = {}
Brain.__index = Brain
local DECAY, MAX_REPEAT = 0.6, 3

function Brain.new(zones)   -- zones = { {min=Vector3, max=Vector3, actions={tongueHigh=1, spit=0.7}}, ... }
	return setmetatable({ zones = zones, uses = {}, last = nil, rep = 0, campT = 0, lastZone = nil }, Brain)
end

local function inside(z, p: Vector3)
	return p.X >= z.min.X and p.X <= z.max.X and p.Y >= z.min.Y and p.Y <= z.max.Y and p.Z >= z.min.Z and p.Z <= z.max.Z
end

function Brain:choose(playerPos: Vector3, dt: number): string
	local zone
	for _, z in self.zones do if inside(z, playerPos) then zone = z break end end
	self.campT = if zone == self.lastZone then self.campT + dt else 0
	self.lastZone = zone
	local opts, total = {}, 0
	if zone then
		for a, w in zone.actions do
			if not (a == self.last and self.rep >= MAX_REPEAT) then
				opts[a] = w * DECAY ^ (self.uses[a] or 0)
			end
		end
	end
	opts.hopToOtherSide = 0.2 + self.campT * 0.3
	for _, w in opts do total += w end
	local r, pick = math.random() * total, "hopToOtherSide"
	for a, w in opts do r -= w; if r <= 0 then pick = a break end end
	self.rep = if pick == self.last then self.rep + 1 else 1
	self.last = pick
	for a, n in self.uses do if a ~= pick then self.uses[a] = math.max(0, n - 1) end end
	self.uses[pick] = (self.uses[pick] or 0) + 1
	return pick
end

return Brain
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

public sealed class ZoneBossBrain
{
    public sealed class Zone { public Vector3 Min, Max; public Dictionary<string, float> Actions = new(); }
    public readonly List<Zone> Zones = new();
    public float Decay = 0.6f; public int MaxRepeat = 3;
    readonly Dictionary<string, int> _uses = new();
    readonly Random _rng = new();
    string _last; int _repeat; float _campT; Zone _lastZone;

    public string Choose(Vector3 p, float dt)
    {
        var zone = Zones.FirstOrDefault(z => p.X >= z.Min.X && p.X <= z.Max.X && p.Y >= z.Min.Y && p.Y <= z.Max.Y);
        _campT = zone == _lastZone ? _campT + dt : 0; _lastZone = zone;

        var opts = new Dictionary<string, float>();
        if (zone != null)
            foreach (var (a, w) in zone.Actions)
                if (!(a == _last && _repeat >= MaxRepeat))
                    opts[a] = w * MathF.Pow(Decay, _uses.GetValueOrDefault(a));
        opts["hop_to_other_side"] = 0.2f + _campT * 0.3f;

        float r = (float)_rng.NextDouble() * opts.Values.Sum();
        string pick = opts.Keys.First();
        foreach (var (a, w) in opts) { r -= w; if (r <= 0) { pick = a; break; } }

        _repeat = pick == _last ? _repeat + 1 : 1; _last = pick;
        foreach (var k in _uses.Keys.ToList()) if (k != pick) _uses[k] = Math.Max(0, _uses[k] - 1);
        _uses[pick] = _uses.GetValueOrDefault(pick) + 1;
        return pick;
    }
}
```

### Boss attack design: distinct tells, counter windows and "fling" hits

**The tip:** Bobo's three tongue patterns (both high: stay grounded; both low: jump; one high, one low: cling to the wall) shared one windup animation, so they were undodgeable. Each needed its own tell. He prototyped the tells as a coloured rectangle next to the boss's head before any art existed, and it was fun immediately. When the fight got stale he refused to just lower the HP, because then players brute-force it instead of learning the patterns. He added a spit attack whose puddle slows you and blocks dashing, which changes how you dodge the hops. He followed it with a short-delay tongue, which punishes players who camp, dash in, hit and retreat. He also added a close-range body slam with a ground shockwave that stops players mashing in front of him. For skilled players there is a **counter window**: on one frame of the slam the boss flashes gold, and hitting him then counters him into a stunned damage window. That is a risk-reward choice: go for it when healthy, skip it when low. Bobo's kick uses a new **fling** damage type with a custom knockback vector and force, because that kick should send you flying. In the plague doctor (VimJam) the two arena attacks forced opposite movement: lanterns that fire lasers between them are the vulnerability window (close in), and a mask lock-on dash with a tracking red laser means make distance. A signature attack where the boss retreats *into the parallax background* breaks up the pacing. A 9-slice stretched tongue looked bad, so the artist hand-drew 4 tongue animations (2 positions × 2 tongues) that combine into the 3 patterns.

**How to set it up:**

1. Every attack gets a unique windup: a pose, a sound or a colour flash. Check that it lasts at least \~0.3 s (human reaction is about 200–250 ms).
2. A counter window: on a chosen animation frame, set `counterable = true` for a few frames and tint the sprite gold. If a player hit lands while it's true, play the "countered" animation and stun.
3. Fling: a hit carries `knockback_vector` and `force`, and the player enters a "flung" state that ignores input until landing or a timeout.

**Godot (GDScript):**

```gdscript
# boss_counter.gd — attach to the boss; AnimationPlayer calls open_counter()/close_counter().
extends Node2D
@onready var sprite: Sprite2D = $Sprite2D
@onready var anim: AnimationPlayer = $AnimationPlayer
var counterable := false

func open_counter() -> void:
	counterable = true
	sprite.modulate = Color(1.6, 1.3, 0.4)     # gold flash (HDR >1 also glows with a glow shader)

func close_counter() -> void:
	counterable = false
	sprite.modulate = Color.WHITE

func on_player_hit(damage: int) -> void:
	if counterable:
		close_counter()
		anim.play("countered")                # stunned; player gets a free damage window
		damage *= 2
	$Health.take(damage)

# player side: fling hit
func receive_fling(direction: Vector2, force: float, player: CharacterBody2D) -> void:
	player.velocity = direction.normalized() * force
	player.state = &"flung"                   # ignores input until is_on_floor() or 0.6 s pass
```

**Roblox (Luau):**

```lua
-- Server: counter window via animation markers + fling hit on players.
local boss = workspace.Bobo
local hum = boss:FindFirstChildOfClass("Humanoid")
local counterable = false

local function setGold(on: boolean)
	for _, p in boss:GetDescendants() do
		if p:IsA("BasePart") then p.Color = if on then Color3.fromRGB(255, 200, 60) else p:GetAttribute("BaseColor") or p.Color end
	end
end

local slam = hum:LoadAnimation(boss.Animations.Slam)
slam:GetMarkerReachedSignal("CounterOpen"):Connect(function() counterable = true; setGold(true) end)
slam:GetMarkerReachedSignal("CounterClose"):Connect(function() counterable = false; setGold(false) end)

-- Called by your player-weapon server code
local function onBossHit(damage: number)
	if counterable then
		counterable = false; setGold(false)
		slam:Stop()
		hum:LoadAnimation(boss.Animations.Countered):Play()
		damage *= 2
	end
	hum:TakeDamage(damage)
end

local function fling(char: Model, dir: Vector3, force: number)
	local root = char:FindFirstChild("HumanoidRootPart")
	char.Humanoid:ChangeState(Enum.HumanoidStateType.FallingDown)
	root:ApplyImpulse(dir.Unit * force * root.AssemblyMass)
end

return { onBossHit = onBossHit, fling = fling }
```

**C# (Relic Engine):**

```csharp
using System.Numerics;

public sealed class BossCounterWindow
{
    public bool Counterable { get; private set; }
    public Vector4 Tint = Vector4.One;
    public event System.Action Countered;

    public void Open() { Counterable = true; Tint = new Vector4(1.6f, 1.3f, 0.4f, 1f); }   // gold
    public void Close() { Counterable = false; Tint = Vector4.One; }

    public int ModifyIncomingDamage(int damage)
    {
        if (!Counterable) return damage;
        Close();
        Countered?.Invoke();      // boss plays "countered", becomes stunned
        return damage * 2;
    }
}

public struct FlingHit
{
    public Vector3 Direction; public float Force; public float LockTime;
    public void Apply(ref Vector3 playerVelocity, ref float inputLockTimer)
    {
        playerVelocity = Vector3.Normalize(Direction) * Force;
        inputLockTimer = LockTime;          // player ignores input while > 0 or until grounded
    }
}
```

### Give your boss moods: aggression, confidence and danger

**The tip:** The VimJam plague doctor's AI was driven by three numbers. **Aggression** rises as he takes damage: he attacks more. **Health thresholds** trigger his signature plague attack and raise a **danger level**, which controls details like how many follow-up mask dashes he does and how many lanterns he summons. **Confidence** rises while the player *fails* to hit him. At maximum confidence he unleashes the plague attack, but then resets aggression and confidence to zero. So a struggling player is punished, then given more openings to finally land hits. That builds an adaptive difficulty that never feels like rubber-banding.

**How to set it up:**

1. On damage: `aggression += k * damage`, `confidence = 0`. Check health thresholds (for example 75%, 50%, 25%). Each triggers the signature attack once and raises `danger`.
2. Every second without being hit: `confidence += 1`. At the cap, signature attack, then `aggression = 0` and `confidence = 0`.
3. Use aggression to shorten the idle between attacks. Use danger to scale attack parameters.

**Godot (GDScript):**

```gdscript
class_name BossMood extends Node
signal signature_attack

@export var max_hp := 100
@export var thresholds := [0.75, 0.5, 0.25]
@export var confidence_cap := 8.0
var hp := 100
var aggression := 0.0
var confidence := 0.0
var danger := 0
var _next_threshold := 0

func on_damaged(amount: int) -> void:
	hp -= amount
	aggression += amount * 0.05
	confidence = 0.0
	while _next_threshold < thresholds.size() and float(hp) / max_hp <= thresholds[_next_threshold]:
		_next_threshold += 1
		danger += 1
		signature_attack.emit()

func _process(delta: float) -> void:
	confidence += delta
	if confidence >= confidence_cap:
		signature_attack.emit()
		aggression = 0.0
		confidence = 0.0

func idle_between_attacks() -> float:
	return clampf(1.5 - aggression * 0.3, 0.35, 1.5)

func lantern_count() -> int:
	return 2 + danger

func mask_followups() -> int:
	return danger
```

**Roblox (Luau):**

```lua
-- ModuleScript BossMood
local BossMood = {}
BossMood.__index = BossMood

function BossMood.new(humanoid: Humanoid)
	local self = setmetatable({ hum = humanoid, aggression = 0, confidence = 0, danger = 0,
		thresholds = { 0.75, 0.5, 0.25 }, nextT = 1, cap = 8, signature = Instance.new("BindableEvent") }, BossMood)
	local last = humanoid.Health
	humanoid.HealthChanged:Connect(function(h)
		if h < last then self:onDamaged(last - h) end
		last = h
	end)
	return self
end

function BossMood:onDamaged(amount: number)
	self.aggression += amount * 0.05
	self.confidence = 0
	local frac = self.hum.Health / self.hum.MaxHealth
	while self.thresholds[self.nextT] and frac <= self.thresholds[self.nextT] do
		self.nextT += 1
		self.danger += 1
		self.signature:Fire()
	end
end

function BossMood:step(dt: number)
	self.confidence += dt
	if self.confidence >= self.cap then
		self.signature:Fire()
		self.aggression, self.confidence = 0, 0
	end
end

function BossMood:idleTime(): number return math.clamp(1.5 - self.aggression * 0.3, 0.35, 1.5) end
function BossMood:lanterns(): number return 2 + self.danger end

return BossMood
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class BossMood
{
    public int MaxHp = 100, Hp = 100, Danger;
    public float Aggression, Confidence, ConfidenceCap = 8f;
    readonly float[] _thresholds = { 0.75f, 0.5f, 0.25f };
    int _next;
    public event Action SignatureAttack;

    public void OnDamaged(int amount)
    {
        Hp -= amount; Aggression += amount * 0.05f; Confidence = 0;
        while (_next < _thresholds.Length && (float)Hp / MaxHp <= _thresholds[_next])
        { _next++; Danger++; SignatureAttack?.Invoke(); }
    }

    public void Tick(float dt)
    {
        Confidence += dt;
        if (Confidence < ConfidenceCap) return;
        SignatureAttack?.Invoke();
        Aggression = 0; Confidence = 0;       // punish, then give openings
    }

    public float IdleBetweenAttacks => Math.Clamp(1.5f - Aggression * 0.3f, 0.35f, 1.5f);
    public int LanternCount => 2 + Danger;
}
```

### Hidden mercy: secretly give the player more health after each death

**The tip:** In the VimJam game the boss was meant to be hard: learn the patterns over several attempts, then earn the win, Mega Man style. To make that win feel great for everyone, the player's **max HP quietly increases after each death**. After two deaths it has almost doubled, and after five or six you can face-tank most of it. It is never shown. Players just notice they have more health left than last time and conclude they got better, which they partly did. Telling players about it would rob them of the feeling of earning it. The boss is still beatable first try (he did no-hit runs). Pair it with a checkpoint right before the boss, so dying never means replaying the level.

**How to set it up:**

1. Keep a `deaths_to_this_boss` counter that persists while the player retries this boss, and reset it on victory.
2. Max HP on respawn = `base * (1 + 0.45 * deaths)` with a cap, for example 3×. Tune it so attempt three feels noticeably better.
3. Never show the multiplier, and don't change the HP bar's size. Draw it as a fraction of the bar.

**Godot (GDScript):**

```gdscript
# boss_arena.gd
extends Node2D
@export var base_hp := 6
@export var per_death := 0.45
@export var max_mult := 3.0
var deaths := 0

func on_player_died(player) -> void:
	deaths += 1
	respawn(player)

func respawn(player) -> void:
	var mult := minf(1.0 + per_death * deaths, max_mult)
	player.max_hp = int(round(base_hp * mult))
	player.hp = player.max_hp
	player.global_position = $BossCheckpoint.global_position
	# the HUD draws hp / max_hp as a fraction of the same bar size, so nothing visibly changes

func on_boss_defeated() -> void:
	deaths = 0
```

**Roblox (Luau):**

```lua
-- Server: per-player hidden HP scaling for one boss arena.
local BASE_HP, PER_DEATH, MAX_MULT = 100, 0.45, 3
local deaths = {} -- [player] = n
local arenaCheckpoint = workspace.BossArena.Checkpoint

game.Players.PlayerAdded:Connect(function(player)
	player.CharacterAdded:Connect(function(char)
		local hum = char:WaitForChild("Humanoid")
		if player:GetAttribute("InBossFight") then
			local n = deaths[player] or 0
			hum.MaxHealth = BASE_HP * math.min(1 + PER_DEATH * n, MAX_MULT)
			hum.Health = hum.MaxHealth
			char:PivotTo(arenaCheckpoint.CFrame + Vector3.new(0, 3, 0))
		end
		hum.Died:Connect(function()
			if player:GetAttribute("InBossFight") then deaths[player] = (deaths[player] or 0) + 1 end
		end)
	end)
end)

-- Health bar UI should use Health / MaxHealth so the bar never grows.
local function onBossDefeated(player) deaths[player] = 0; player:SetAttribute("InBossFight", false) end
return onBossDefeated
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class HiddenMercy
{
    public int BaseHp = 6; public float PerDeath = 0.45f, MaxMult = 3f;
    int _deaths;

    public void OnDeath() => _deaths++;
    public void OnBossDefeated() => _deaths = 0;

    public int MaxHpForNextAttempt() => (int)MathF.Round(BaseHp * MathF.Min(1f + PerDeath * _deaths, MaxMult));

    // HUD: fill = hp / maxHp on a fixed-size bar, so the player never sees the bar grow
    public static float BarFill(int hp, int maxHp) => maxHp <= 0 ? 0 : (float)hp / maxHp;
}
```

### Boss fight rules from reviewing other people's games

**The tip:** Reviewing a boss-rush roguelike and other community games, he kept giving the same notes. Attacks must be **reactable**: human reaction is about 200–250 ms, so count your windup frames (scrub them in a video editor). Don't put dialogue between death and retry, because it kills the "one more try" drive. Front-loaded exposition (names and factions with no context) loses players, so get buy-in through gameplay first. The first big boss had too much HP. Give early wins (quick win, quick win, then a tough satisfying win). Long animation locks on attacks and dodges encourage passive play, so let players move while attacking and you can throw more at them, because aggressive play is more fun. A boss healing phase with no threat is just waiting, and so is mana that forces you to wait. Adds (floating minions) should react to the player and keep a buffer distance, not follow fixed paths. And in a 3D platformer, a blob shadow under the character is required to judge landings.

**How to set it up:**

1. Write a tiny validator that runs in debug builds and warns about any attack whose telegraph is under 0.25 s or whose recovery lock is over 0.6 s.
2. Make death → respawn → control take under \~2 s, with no text in between.
3. Order bosses by HP and complexity so the first one or two fall quickly.

**Godot (GDScript):**

```gdscript
# attack_audit.gd — run on boss _ready() in debug builds.
const MIN_TELEGRAPH := 0.25
const MAX_LOCK := 0.6

static func audit(anim_player: AnimationPlayer) -> void:
	if not OS.is_debug_build():
		return
	for name in anim_player.get_animation_list():
		var anim := anim_player.get_animation(name)
		var start_time := -1.0
		var end_time := -1.0
		for t in anim.get_track_count():
			if anim.track_get_type(t) != Animation.TYPE_METHOD:
				continue
			for k in anim.track_get_key_count(t):
				var m: StringName = anim.method_track_get_name(t, k)
				if m == &"start_attack" and start_time < 0.0:
					start_time = anim.track_get_key_time(t, k)
				if m == &"end_attack":
					end_time = anim.track_get_key_time(t, k)
		if start_time >= 0.0 and start_time < MIN_TELEGRAPH:
			push_warning("%s: telegraph %.2fs is under human reaction time" % [name, start_time])
		if end_time >= 0.0 and anim.length - end_time > MAX_LOCK:
			push_warning("%s: %.2fs recovery lock may feel sluggish" % [name, anim.length - end_time])
```

**Roblox (Luau):**

```lua
-- Studio-only audit of attack animations: marker "StartAttack" must be >= 0.25 s in.
local KeyframeSequenceProvider = game:GetService("KeyframeSequenceProvider")
local RunService = game:GetService("RunService")
local MIN_TELEGRAPH, MAX_LOCK = 0.25, 0.6

local function audit(animation: Animation)
	if not RunService:IsStudio() then return end
	local ok, seq = pcall(function() return KeyframeSequenceProvider:GetKeyframeSequenceAsync(animation.AnimationId) end)
	if not ok then return end
	local length, startT, endT = 0, nil, nil
	for _, kf in seq:GetKeyframes() do
		length = math.max(length, kf.Time)
		for _, marker in kf:GetMarkers() do
			if marker.Name == "StartAttack" and not startT then startT = kf.Time end
			if marker.Name == "EndAttack" then endT = kf.Time end
		end
	end
	if startT and startT < MIN_TELEGRAPH then warn(animation.Name, "telegraph too short:", startT) end
	if endT and length - endT > MAX_LOCK then warn(animation.Name, "long recovery lock:", length - endT) end
end

for _, anim in game.ReplicatedStorage.BossAnimations:GetChildren() do audit(anim) end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;

public sealed record AttackTiming(string Name, float StartAttackTime, float EndAttackTime, float Length);

public static class AttackAudit
{
    public const float MinTelegraph = 0.25f, MaxLock = 0.6f;

    [Conditional("DEBUG")]
    public static void Run(IEnumerable<AttackTiming> attacks, Action<string> warn)
    {
        foreach (var a in attacks)
        {
            if (a.StartAttackTime < MinTelegraph) warn($"{a.Name}: telegraph {a.StartAttackTime:F2}s < reaction time");
            float lockTime = a.Length - a.EndAttackTime;
            if (lockTime > MaxLock) warn($"{a.Name}: recovery lock {lockTime:F2}s");
        }
    }
}
```

### A badge (charm) system: rewards that don't snowball

**The tip:** Badges work like Hollow Knight's charms or Paper Mario: The Thousand-Year Door's badge points. They let players customise their style: aggressive, defensive, or just "I get hit a lot, give me HP". They also solve a classic problem. A reward for beating a hard challenge goes to the player who no longer needs it, and permanent stat boosts snowball, trivialising later content. With a **limited point budget**, a new badge feels like power but is a trade-off, not a strict upgrade. Implementation was easy: an autoloaded `BadgeSystem` scene where each badge is a node with title, description, point cost, icon and value. The UI equips and unequips within the budget. Any code can ask `is_active(id)` and `value(id)`, so the high-jump badge is one line in the jump code, and tuning is "change one number". Badges double as debug toggles. They can carry lore in their descriptions, and they drop from hidden bosses and secret areas. Two badge families: **assist badges** (3× damage, more HP, float), unlocked in settings for accessibility, and **challenge badges** (die in one hit, like Cassette Beasts). Swap badges only at checkpoints or benches, not mid-fight. Cosmetic badges (sound effects) work too.

**How to set it up:**

1. Define badges as data (`Resource` or table): `id, title, description, cost, icon, value, category`.
2. `BadgeSystem` holds the owned set, the equipped set and the point budget. `equip()` refuses if over budget.
3. Gameplay code checks `Badges.is_active(&"fast_attack")` and multiplies by `Badges.value(...)`.
4. Only open the equip menu at benches or checkpoints.

**Godot (GDScript):**

```gdscript
# badge.gd
class_name Badge extends Resource
@export var id: StringName
@export var title := ""
@export_multiline var description := ""
@export var cost := 1
@export var icon: Texture2D
@export var value := 1.0
@export_enum("normal", "assist", "challenge", "cosmetic") var category := "normal"

# badge_system.gd — autoload "Badges"
extends Node
signal changed
@export var all_badges: Array[Badge] = []
var budget := 3
var owned: Array[StringName] = []
var equipped: Array[StringName] = []

func get_badge(id: StringName) -> Badge:
	for b in all_badges:
		if b.id == id: return b
	return null

func used_points() -> int:
	var total := 0
	for id in equipped: total += get_badge(id).cost
	return total

func equip(id: StringName) -> bool:
	var b := get_badge(id)
	if b == null or id not in owned or id in equipped or used_points() + b.cost > budget:
		return false
	equipped.append(id)
	changed.emit()
	return true

func unequip(id: StringName) -> void:
	equipped.erase(id)
	changed.emit()

func is_active(id: StringName) -> bool:
	return id in equipped

func value(id: StringName, default := 1.0) -> float:
	return get_badge(id).value if is_active(id) else default

# usage in player.gd:
# anim.speed_scale = Badges.value(&"fast_attack")     # 1.25 when equipped, 1.0 otherwise
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/BadgeDefs (ModuleScript): pure data
return {
	fast_attack = { title = "Quick Edge", cost = 2, value = 1.25, category = "normal" },
	long_iframes = { title = "Second Wind", cost = 1, value = 1.6, category = "normal" },
	one_hit = { title = "Glass Heart", cost = 0, value = 1, category = "challenge" },
}

-- ServerScriptService/BadgeService (server-authoritative, attributes replicate to the client)
local Defs = require(game.ReplicatedStorage.BadgeDefs)
local BUDGET = 3
local BadgeService = {}

local function equippedList(player) return string.split(player:GetAttribute("Equipped") or "", ",") end

function BadgeService.equip(player: Player, id: string): boolean
	local def = Defs[id]
	if not def or not player:GetAttribute("AtBench") then return false end
	local list, used = equippedList(player), 0
	for _, e in list do if Defs[e] then used += Defs[e].cost end end
	if table.find(list, id) or used + def.cost > BUDGET then return false end
	table.insert(list, id)
	player:SetAttribute("Equipped", table.concat(list, ","))
	return true
end

function BadgeService.value(player: Player, id: string, default: number?): number
	if table.find(equippedList(player), id) then return Defs[id].value end
	return default or 1
end

return BadgeService
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Linq;

public enum BadgeCategory { Normal, Assist, Challenge, Cosmetic }
public sealed record BadgeDef(string Id, string Title, string Description, int Cost, float Value, BadgeCategory Category);

public sealed class BadgeSystem
{
    readonly Dictionary<string, BadgeDef> _defs;
    readonly HashSet<string> _owned = new(), _equipped = new();
    public int Budget = 3;
    public bool AtBench;

    public BadgeSystem(IEnumerable<BadgeDef> defs) => _defs = defs.ToDictionary(d => d.Id);

    public int UsedPoints => _equipped.Sum(id => _defs[id].Cost);
    public void Grant(string id) => _owned.Add(id);

    public bool Equip(string id)
    {
        if (!AtBench || !_owned.Contains(id) || !_defs.TryGetValue(id, out var d)) return false;
        if (UsedPoints + d.Cost > Budget) return false;
        return _equipped.Add(id);
    }
    public void Unequip(string id) { if (AtBench) _equipped.Remove(id); }

    public bool IsActive(string id) => _equipped.Contains(id);
    public float Value(string id, float fallback = 1f) => IsActive(id) ? _defs[id].Value : fallback;
}
```

### Badges worth making: longer i-frames and a regenerating shield

**The tip:** From his test set, longer invulnerability after a hit was the keeper, because a little breathing room lets you clutch up. To keep the blinking readable he added two longer blinks before the normal pattern. Fun fact: his tuned i-frame duration matched Hollow Knight's exactly. Faster attacks were tuned by changing one number. 3× looks amazing but drops the combo window, and 1.25× feels snappy. Faster running was hard to control at high values with acceleration, and it made jumps feel tiny. A faster dash (same distance, shorter time) actually travelled further because of momentum carry-over, so a dash-cooldown "athletics" badge may be better. The most interesting one was a **shield** that charges after N seconds without taking damage. Its outline shader alpha tweens up while charging, flashes to 100% for 0.1 s when ready, then rests at 80%. A hit pops the shield instead of costing HP, but you still get knocked back. Removing knockback raised awkward questions about i-frames. It rewards dodge streaks and enables damageless runs. Hover at the end of a jump was too strong for a badge and needed its own animation, so it's better as an armor upgrade.

**How to set it up:**

1. Shield: `time_since_hit += delta`. Charge progress = `clamp((time_since_hit - delay) / charge_time, 0, 1)`. Drive the outline alpha from it.
2. When a hit arrives and the shield is full, consume the shield, apply knockback, skip the HP loss, and reset `time_since_hit`.
3. Extended i-frames: multiply the i-frame timer by the badge value and prepend two long blinks.

**Godot (GDScript):**

```gdscript
# shield_badge.gd — child of the player
extends Node
@export var delay := 6.0
@export var charge_time := 1.5
@onready var outline: ShaderMaterial = get_parent().get_node("Sprite2D").material
var since_hit := 0.0
var ready_flag := false

func _process(delta: float) -> void:
	if not Badges.is_active(&"shield"):
		outline.set_shader_parameter("alpha", 0.0)
		return
	since_hit += delta
	var p := clampf((since_hit - delay) / charge_time, 0.0, 1.0)
	if p >= 1.0 and not ready_flag:
		ready_flag = true
		outline.set_shader_parameter("alpha", 1.0)
		await get_tree().create_timer(0.1).timeout
	outline.set_shader_parameter("alpha", 0.8 if ready_flag else p * 0.6)

# called by the player's hurt function; returns true if the shield absorbed the damage
func absorb() -> bool:
	since_hit = 0.0
	if ready_flag:
		ready_flag = false
		return true
	return false

# player.gd
# func hurt(dmg, knockback):
#     apply_knockback(knockback)
#     if not $ShieldBadge.absorb(): hp -= dmg
#     invuln_timer = BASE_IFRAMES * Badges.value(&"long_iframes")
```

**Roblox (Luau):**

```lua
-- Server: regenerating shield on a Humanoid. Uses a Highlight for the outline.
local DELAY, CHARGE = 6, 1.5

local function attachShield(char: Model, badgeActive: () -> boolean)
	local hum = char:WaitForChild("Humanoid")
	local hl = Instance.new("Highlight")
	hl.FillTransparency = 1; hl.OutlineTransparency = 1; hl.Parent = char
	local sinceHit, ready, last = 0, false, hum.Health

	hum.HealthChanged:Connect(function(h)
		if h < last then
			sinceHit = 0
			if ready then
				ready = false
				hum.Health = last          -- shield absorbs the damage (knockback still applied elsewhere)
				h = last
			end
		end
		last = h
	end)

	game:GetService("RunService").Heartbeat:Connect(function(dt)
		if not badgeActive() then hl.OutlineTransparency = 1 return end
		sinceHit += dt
		local p = math.clamp((sinceHit - DELAY) / CHARGE, 0, 1)
		if p >= 1 and not ready then
			ready = true
			hl.OutlineTransparency = 0
			task.delay(0.1, function() if ready then hl.OutlineTransparency = 0.2 end end)
		elseif not ready then
			hl.OutlineTransparency = 1 - p * 0.6
		end
	end)
end

return attachShield
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class ShieldBadge
{
    public float Delay = 6f, ChargeTime = 1.5f;
    float _sinceHit, _flash;
    public bool Ready { get; private set; }

    public float OutlineAlpha { get; private set; }

    public void Tick(float dt, bool equipped)
    {
        if (!equipped) { OutlineAlpha = 0; Ready = false; return; }
        _sinceHit += dt; _flash -= dt;
        float p = Math.Clamp((_sinceHit - Delay) / ChargeTime, 0f, 1f);
        if (p >= 1f && !Ready) { Ready = true; _flash = 0.1f; }
        OutlineAlpha = Ready ? (_flash > 0 ? 1f : 0.8f) : p * 0.6f;
    }

    // Returns true when the shield took the hit (skip HP loss, still knock back).
    public bool Absorb()
    {
        _sinceHit = 0;
        if (!Ready) return false;
        Ready = false;
        return true;
    }

    public static float IFrames(float baseTime, float badgeMultiplier) => baseTime * badgeMultiplier;
}
```

### Attacking while moving: the hybrid combo, jump cancels and detached slash effects

**The tip:** Running attacks were debated for weeks. Locking the player in place felt clunky, not "methodical". Upper-body-only attacks over a running cycle felt weightless. He made a test build with an **on-screen toggle** between the two styles and sent it to his Discord. Feedback was split, so he picked one and kept the other option open. He later settled on a hybrid, and playtesting the frog boss convinced him that moving while attacking feels much better. The first hit (or first two) of the 3-hit combo can happen while moving, and the final, stronger hit plants you, so it has weight. Combo damage scales 100% → 150% → 200% to reward staying in the fight. Never lock out jumping during an attack: let the jump cancel it. **Decouple the slash VFX (the smear) from the player's animation**. Once spawned, the smear and its hitbox finish even if the animation is cancelled by landing or jumping. A landing animation covers the cancel visually. Two-frame transition animations (slash → run, run → idle, fall → run) make all of this look smooth.

**How to set it up:**

1. A combo counter with a window timer: each attack press within the window advances to the next hit, otherwise reset.
2. Hits 1–2: keep the horizontal velocity at, say, 70%. Hit 3: zero the horizontal velocity for its duration.
3. Spawn the smear as its own scene at the attack frame, parented to the world (or the player but not the animation), with its own lifetime.
4. Jump input during an attack: cancel the attack state and jump. The spawned smear stays.

**Godot (GDScript):**

```gdscript
const COMBO_WINDOW := 0.35
const DAMAGE_MULT := [1.0, 1.5, 2.0]
const MOVE_FACTOR := [0.7, 0.7, 0.0]
@export var smear_scene: PackedScene
var combo := -1
var combo_timer := 0.0
var attacking := false

func _physics_process(delta: float) -> void:
	combo_timer -= delta
	if Input.is_action_just_pressed("attack"):
		combo = (combo + 1) % 3 if combo_timer > 0.0 else 0
		combo_timer = COMBO_WINDOW + 0.2
		attacking = true
		$AnimationPlayer.play("slash_%d" % (combo + 1))
	if attacking and Input.is_action_just_pressed("jump"):
		attacking = false                        # jump cancels; smear already spawned keeps going
		velocity.y = JUMP_V
	var move_mult: float = MOVE_FACTOR[combo] if attacking and combo >= 0 else 1.0
	velocity.x = input_axis() * SPEED * move_mult

# AnimationPlayer method track at the active frame:
func spawn_smear() -> void:
	var s := smear_scene.instantiate()
	s.damage = int(BASE_DAMAGE * DAMAGE_MULT[combo])
	s.global_position = $SmearPoint.global_position
	s.scale.x = -1.0 if $Sprite2D.flip_h else 1.0
	get_parent().add_child(s)                    # not a child of the animated sprite

func _on_animation_finished(_n: StringName) -> void:
	attacking = false
```

**Roblox (Luau):**

```lua
-- LocalScript: hybrid combo; server validates damage via a RemoteEvent.
local UIS = game:GetService("UserInputService")
local hum = script.Parent:WaitForChild("Humanoid")
local remote = game.ReplicatedStorage:WaitForChild("SwingRemote")
local BASE_SPEED = hum.WalkSpeed
local WINDOW, MOVE = 0.35, { 0.7, 0.7, 0 }
local combo, lastPress, attacking = 0, 0, false

local function swing()
	local now = os.clock()
	combo = if now - lastPress <= WINDOW + 0.2 then (combo % 3) + 1 else 1
	lastPress = now
	attacking = true
	hum.WalkSpeed = BASE_SPEED * MOVE[combo]
	remote:FireServer(combo)           -- server spawns the smear/hitbox independently of the animation
	task.delay(0.3, function()
		if os.clock() - lastPress >= 0.3 then attacking = false; hum.WalkSpeed = BASE_SPEED end
	end)
end

UIS.InputBegan:Connect(function(i, gp)
	if gp then return end
	if i.UserInputType == Enum.UserInputType.MouseButton1 then swing() end
	if i.KeyCode == Enum.KeyCode.Space and attacking then
		attacking = false; hum.WalkSpeed = BASE_SPEED   -- jump cancel (Humanoid jumps normally)
	end
end)
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class HybridCombo
{
    public float Window = 0.35f;
    static readonly float[] DamageMult = { 1f, 1.5f, 2f };
    static readonly float[] MoveFactor = { 0.7f, 0.7f, 0f };
    int _combo = -1; float _timer; public bool Attacking;

    public event Action<int, float> SpawnSmear;   // (comboIndex, damageMultiplier) -> world-space effect + hitbox

    public void PressAttack()
    {
        _combo = _timer > 0 ? (_combo + 1) % 3 : 0;
        _timer = Window + 0.2f;
        Attacking = true;
    }

    public void OnActiveFrame() => SpawnSmear?.Invoke(_combo, DamageMult[_combo]);
    public void OnAnimationEnd() => Attacking = false;
    public bool TryJumpCancel() { if (!Attacking) return false; Attacking = false; return true; }

    public float MoveMultiplier => Attacking && _combo >= 0 ? MoveFactor[_combo] : 1f;
    public void Tick(float dt) => _timer -= dt;
}
```

### Boss reward abilities that help without trivialising

**The tip:** Like Mega Man X4's Zero, beating a boss teaches a *technique*, not a recoloured shot. Each ability fits a situation rather than being spammable. The spin attack (down + attack) handles being surrounded front and back. The shadow special is a Smash Bros-style up-B recovery that also reaches flying enemies. The plague dive is a ground-pound burst whose knockback scales with closeness. Bosses keep a weakness cycle, but it gives an *advantage*, not an instant win: the spin attack disperses the plague doctor's mist cloud attack, which you'd otherwise have to dodge. For accessibility, the spin continues if you mash *or hold* the button, because not everyone can mash. The same applies to the grasping-roots escape: hold to escape, not just mash. The shadow recovery needs careful tuning (start moment, ramp up, ramp down, return of gravity), with exposed knobs and outside feedback, and a fresh look a week later.

**How to set it up:**

1. Spin: while in the spin state, continue as long as `attack` was pressed within the last 0.2 s or is being held. Stop otherwise.
2. A weakness interaction is a tag check: projectiles tagged `dispersible` are destroyed by the spin's hitbox.
3. Recovery move: an exported curve for the upward boost over its duration, so tuning is visual.

**Godot (GDScript):**

```gdscript
const MASH_GRACE := 0.2
var spin_input_timer := 0.0
var spinning := false
@export var recovery_curve: Curve        # boost multiplier over normalized time
@export var recovery_time := 0.35
@export var recovery_boost := 420.0
var recovery_t := -1.0

func _physics_process(delta: float) -> void:
	if Input.is_action_just_pressed("attack") or Input.is_action_pressed("attack"):
		spin_input_timer = MASH_GRACE          # mashing OR holding keeps it going
	spin_input_timer -= delta
	if Input.is_action_pressed("down") and Input.is_action_just_pressed("attack"):
		spinning = true
	if spinning and spin_input_timer <= 0.0:
		spinning = false
	if recovery_t >= 0.0:
		recovery_t += delta
		var k := recovery_t / recovery_time
		if k >= 1.0:
			recovery_t = -1.0                  # gravity takes over again
		else:
			velocity.y = -recovery_boost * recovery_curve.sample(k)

func _on_spin_hitbox_area_entered(area: Area2D) -> void:
	if area.is_in_group("dispersible"):        # e.g. plague mist
		area.queue_free()
```

**Roblox (Luau):**

```lua
-- LocalScript: spin continues while mashing OR holding (accessibility).
local UIS = game:GetService("UserInputService")
local RunService = game:GetService("RunService")
local GRACE = 0.2
local spinning, inputTimer = false, 0
local spinRemote = game.ReplicatedStorage:WaitForChild("SpinRemote")

UIS.InputBegan:Connect(function(i, gp)
	if gp or i.UserInputType ~= Enum.UserInputType.MouseButton1 then return end
	inputTimer = GRACE
	if UIS:IsKeyDown(Enum.KeyCode.S) and not spinning then
		spinning = true
		spinRemote:FireServer(true)
	end
end)

RunService.Heartbeat:Connect(function(dt)
	if UIS:IsMouseButtonPressed(Enum.UserInputType.MouseButton1) then inputTimer = GRACE end
	inputTimer -= dt
	if spinning and inputTimer <= 0 then
		spinning = false
		spinRemote:FireServer(false)
	end
end)
-- Server: while spinning, parts tagged "Dispersible" touching the spin hitbox are destroyed.
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class SpinAbility
{
    public float MashGrace = 0.2f;
    float _inputTimer;
    public bool Spinning { get; private set; }

    public void Tick(float dt, bool attackPressedThisFrame, bool attackHeld, bool downHeld)
    {
        if (attackPressedThisFrame || attackHeld) _inputTimer = MashGrace;   // mash or hold
        _inputTimer -= dt;
        if (downHeld && attackPressedThisFrame) Spinning = true;
        if (Spinning && _inputTimer <= 0) Spinning = false;
    }

    // Weakness interaction: the spin clears dispersible hazards instead of trivialising the boss.
    public bool Clears(string[] targetTags) => Spinning && Array.IndexOf(targetTags, "dispersible") >= 0;
}
```

### Prototype enemies as rectangles, and make every enemy an encounter

**The tip:** Before the artist animates anything, he prototypes each enemy as a coloured rectangle running placeholder AI, so he never spends a week animating an enemy that isn't fun. He keeps a list of archetypes to prototype: defenders (shield then attack, like Hammer Joe), shooters, fighters, jumpers, chargers (charge at you, you jump over or dash under, they stun themselves on walls and don't turn instantly), slam-jumpers, zig-zag fliers that drop things, rollers (an armadillo that rolls at you on sight) and ambushers that hide in bushes so the forest always feels uneasy. The design rule is that every enemy should be an interesting encounter, with no filler. Jam players hated a bat that took several hits and only got in the way. Enemies should also *use the level's mechanics*: a rolling rat riding the auto-lifters to change elevation, or a fast enemy launching off them. That gives enemies more options without new code. Creature designs fuse two animals plus extra sauce, like Avatar's cat-badger.

**How to set it up:**

1. Describe archetypes as data: speed, aggro range, attack type, windup, cooldown, HP.
2. A single `PrototypeEnemy` scene reads that data and draws a coloured rectangle per archetype.
3. Playtest in greybox rooms. Only send the enemies that survive to the artist, with the prototype footage as reference.

**Godot (GDScript):**

```gdscript
# archetype.gd
class_name EnemyArchetype extends Resource
@export var name := "charger"
@export var color := Color.RED
@export var size := Vector2(24, 24)
@export var speed := 60.0
@export var aggro_range := 160.0
@export_enum("contact", "charge", "projectile", "slam", "shield") var attack := "contact"
@export var windup := 0.4
@export var cooldown := 1.5
@export var hp := 3

# prototype_enemy.gd
extends CharacterBody2D
@export var archetype: EnemyArchetype
var hp := 0

func _ready() -> void:
	hp = archetype.hp
	var shape := RectangleShape2D.new()
	shape.size = archetype.size
	$CollisionShape2D.shape = shape
	queue_redraw()

func _draw() -> void:
	draw_rect(Rect2(-archetype.size / 2.0, archetype.size), archetype.color)
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Archetypes: data only
return {
	charger = { color = Color3.fromRGB(220, 60, 60), size = Vector3.new(4, 4, 4), speed = 18, aggro = 40,
		attack = "charge", windup = 0.4, cooldown = 1.5, hp = 30 },
	roller = { color = Color3.fromRGB(160, 120, 60), size = Vector3.new(3, 3, 3), speed = 26, aggro = 30,
		attack = "contact", windup = 0.2, cooldown = 0.5, hp = 20 },
}

-- ServerScript: spawn greybox prototypes from data
local Archetypes = require(game.ReplicatedStorage.Archetypes)
local function spawnPrototype(kind: string, cf: CFrame): Part
	local a = Archetypes[kind]
	local p = Instance.new("Part")
	p.Size, p.Color, p.CFrame = a.size, a.color, cf
	p:SetAttribute("Kind", kind); p:SetAttribute("HP", a.hp)
	p.Parent = workspace.Enemies
	return p
end
return spawnPrototype
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Numerics;

public enum AttackKind { Contact, Charge, Projectile, Slam, Shield }

public sealed record EnemyArchetype(string Name, Vector4 Color, Vector3 Size, float Speed, float AggroRange,
                                    AttackKind Attack, float Windup, float Cooldown, int Hp);

public static class Archetypes
{
    public static readonly Dictionary<string, EnemyArchetype> All = new()
    {
        ["charger"] = new("charger", new Vector4(0.86f, 0.24f, 0.24f, 1), new Vector3(1, 1, 1), 6f, 10f, AttackKind.Charge, 0.4f, 1.5f, 3),
        ["roller"]  = new("roller",  new Vector4(0.63f, 0.47f, 0.24f, 1), new Vector3(0.8f, 0.8f, 0.8f), 8f, 8f, AttackKind.Contact, 0.2f, 0.5f, 2),
        ["shield"]  = new("shield",  new Vector4(0.3f, 0.6f, 0.3f, 1), new Vector3(1, 1.6f, 1), 0f, 6f, AttackKind.Shield, 0.5f, 2.5f, 5),
    };
    // A PrototypeEnemy renders a coloured box of Size and runs the generic AI for Attack.
}
```

## Camera, maps and levels

### Camera Smoothing! A follow target that lags

**The tip:** A camera locked to the player jerks on the first frame of every jump, because a jump is a big instant burst of vertical speed. Instead, have the camera follow an invisible target (he draws it as Usher with a bow) that chases the player at limited speed, with a maximum distance it may fall behind. Tune its speed and limits until the motion feels right.

**Godot (GDScript):**

```gdscript
# follow_target.gd (Node2D); the Camera2D is its child
@export var player: Node2D
@export var follow_speed := 6.0          # higher = tighter
@export var max_lag := Vector2(80, 60)   # pixels it may fall behind

func _physics_process(delta: float) -> void:
	var to := player.global_position
	global_position = global_position.lerp(to, 1.0 - exp(-follow_speed * delta))
	var d := global_position - to
	global_position = to + Vector2(clampf(d.x, -max_lag.x, max_lag.x), clampf(d.y, -max_lag.y, max_lag.y))
# (Camera2D also has position_smoothing_enabled / position_smoothing_speed built in.)
```

**Roblox (Luau):**

```lua
-- LocalScript: a scriptable side-view camera chasing a lagging target.
local RunService = game:GetService("RunService")
local cam = workspace.CurrentCamera
cam.CameraType = Enum.CameraType.Scriptable
local target = Vector3.zero
local SPEED, MAX_LAG = 6, Vector3.new(8, 6, 0)

RunService:BindToRenderStep("FollowCam", Enum.RenderPriority.Camera.Value, function(dt)
	local root = player.Character and player.Character:FindFirstChild("HumanoidRootPart") :: BasePart?
	if not root then return end
	local to = root.Position
	target = target:Lerp(to, 1 - math.exp(-SPEED * dt))
	local d = target - to
	target = to + Vector3.new(math.clamp(d.X, -MAX_LAG.X, MAX_LAG.X), math.clamp(d.Y, -MAX_LAG.Y, MAX_LAG.Y), 0)
	cam.CFrame = CFrame.lookAt(target + Vector3.new(0, 2, 30), target)   -- side view
end)
```

**C# (Relic Engine):**

```csharp
public sealed class FollowCamera
{
    public float Speed = 6f; public Vector3 MaxLag = new(3, 2, 3);
    public Vector3 Target;
    public void Update(Vector3 player, float dt)
    {
        Target = Vector3.Lerp(Target, player, 1f - MathF.Exp(-Speed * dt));
        Target = player + Vector3.Clamp(Target - player, -MaxLag, MaxLag);
    }
}
```

### Oops, we broke the camera: look-ahead

**The tip:** Smoothing makes the camera lag behind the player, so in the extreme less than a quarter of the screen shows what's ahead, which is the part that matters for fighting and jumping. Push the camera ahead of the player in the direction they're moving, and combine that with smoothing. Well-tuned values are subtle.

**Godot (GDScript):** add to the follow target above:

```gdscript
@export var look_ahead := 64.0
var ahead := 0.0
func _physics_process(delta: float) -> void:
	var dir := signf(player.velocity.x) if absf(player.velocity.x) > 10.0 else 0.0
	ahead = lerpf(ahead, dir * look_ahead, 1.0 - exp(-3.0 * delta))   # ease the lead in and out
	var to := player.global_position + Vector2(ahead, 0)
	# ...then smooth toward `to` as before
```

**Roblox (Luau):** in the follow camera above, use `local to = root.Position + Vector3.new(ahead, 0, 0)`, where `ahead` eases toward `math.sign(root.AssemblyLinearVelocity.X) * 6` while moving.

**C# (Relic Engine):**

```csharp
float ahead;
Vector3 LookAheadTarget(Player p, float dt)
{
    float dir = MathF.Abs(p.Velocity.X) > 0.3f ? MathF.Sign(p.Velocity.X) : 0f;
    ahead += (dir * 2.5f - ahead) * (1f - MathF.Exp(-3f * dt));
    return p.Position + new Vector3(ahead, 0, 0);     // feed into FollowCamera.Update
}
```

### Spooky Scary Dead Zones! Camera and joystick dead zones

**The tip:** Two different things share the name. A **camera dead zone** is an area around the camera's centre the player must leave before the camera follows, so stutter-stepping doesn't jiggle the screen. A **joystick dead zone** is how far the stick must move before it counts as input, which prevents drift and accidental movement. Keep it small.

**Godot (GDScript):**

```gdscript
# Camera: Camera2D has it built in.
$Camera2D.drag_horizontal_enabled = true
$Camera2D.drag_left_margin = 0.1          # fraction of the screen
$Camera2D.drag_right_margin = 0.1
# Joystick: per action in Project Settings > Input Map (deadzone), or read it with one:
var move := Input.get_vector("left", "right", "up", "down", 0.2)   # 0.2 = dead zone
```

**Roblox (Luau):**

```lua
-- Camera dead zone: only move the camera target when the player leaves a box around it.
local ZONE = Vector3.new(3, 2, 0)
local function applyDeadZone(camTarget: Vector3, player: Vector3): Vector3
	local d = player - camTarget
	local function push(v, z) return if math.abs(v) > z then v - math.sign(v) * z else 0 end
	return camTarget + Vector3.new(push(d.X, ZONE.X), push(d.Y, ZONE.Y), 0)
end
-- Joystick: ignore thumbstick input with Position.Magnitude < 0.2 in UserInputService.InputChanged.
```

**C# (Relic Engine):**

```csharp
static Vector2 StickWithDeadZone(Vector2 raw, float dz = 0.2f)
{
    float m = raw.Length();
    if (m < dz) return Vector2.Zero;
    return raw / m * ((m - dz) / (1 - dz));      // rescale so output still reaches 1
}
static Vector3 CameraDeadZone(Vector3 cam, Vector3 player, Vector3 zone)
{
    var d = player - cam;
    static float Push(float v, float z) => MathF.Abs(v) > z ? v - MathF.Sign(v) * z : 0;
    return cam + new Vector3(Push(d.X, zone.X), Push(d.Y, zone.Y), Push(d.Z, zone.Z));
}
```

### A trick for environmental immersion! / A simple environment mistake! Parallax

**The tip:** A background moving at the camera's speed looks like a flat painting. Move background layers slower than the camera, and slower the further back they are; that creates depth. Very slow layers feel huge and far away; faster ones feel small and close. The common beginner bug is offsetting layers by the **player's** movement: when the camera stops at a map boundary, the background keeps moving. Always offset by the **camera's** position.

**Godot (GDScript):** `Parallax2D` (Godot 4.3+) uses the camera automatically; set `scroll_scale` per layer, e.g. `Vector2(0.2, 0.2)` for far mountains and `Vector2(0.6, 0.6)` for near trees. Manually:

```gdscript
# parallax_layer.gd
@export var factor := 0.3            # 0 = fixed to the sky, 1 = moves with the world
var origin := Vector2.ZERO
func _ready() -> void: origin = position
func _process(_d: float) -> void:
	var cam := get_viewport().get_camera_2d()
	position = origin + cam.get_screen_center_position() * (1.0 - factor)   # camera, not player
```

**Roblox (Luau):** a 2D side view with background parts at different depths gets parallax for free from the camera's perspective. In an orthographic-style setup, move layers from the camera:

```lua
local layers = { { model = workspace.FarMountains, factor = 0.2 }, { model = workspace.NearTrees, factor = 0.6 } }
local start = {}
for _, l in layers do start[l] = l.model:GetPivot() end
game:GetService("RunService").RenderStepped:Connect(function()
	local camX = workspace.CurrentCamera.CFrame.Position.X
	for _, l in layers do
		l.model:PivotTo(start[l] + Vector3.new(camX * (1 - l.factor), 0, 0))
	end
end)
```

**C# (Relic Engine):**

```csharp
public record ParallaxLayer(Sprite Sprite, Vector2 Origin, float Factor);
void DrawParallax(IEnumerable<ParallaxLayer> layers, Vector2 cameraPos)
{
    foreach (var l in layers.OrderBy(l => l.Factor))                     // far first
        Batch.Draw(l.Sprite, l.Origin + cameraPos * (1f - l.Factor));    // camera position, never player
}
```

### Maps and Transitions! A single source of truth

**The tip:** Defining a cave door's transition in both levels ("mountain → cave" in one, "cave → mountain" in the other) means the two can disagree; one typo and leaving the cave drops you in a random other cave. Make one transition object outside both levels that both doors reference. In Godot that's a Resource; a JSON file or ScriptableObject works too.

**Godot (GDScript):**

```gdscript
# transition.gd
class_name Transition extends Resource
@export_file("*.tscn") var level_a: String
@export var door_a: StringName
@export_file("*.tscn") var level_b: String
@export var door_b: StringName

# door.gd (in both levels; both point at the SAME mountain_cave.tres)
@export var transition: Transition
@export var my_id: StringName
func use() -> void:
	var going_to_b := my_id == transition.door_a
	var level := transition.level_b if going_to_b else transition.level_a
	var arrive := transition.door_b if going_to_b else transition.door_a
	Game.change_level(level, arrive)     # spawn the player at the door named `arrive`
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Transitions.lua: the only place connections are defined.
return {
	MountainCave = { A = { level = "Mountain", door = "CaveDoor" }, B = { level = "Cave", door = "ExitDoor" } },
}
-- Each door has attributes Transition = "MountainCave" and Side = "A" or "B".
local Transitions = require(game.ReplicatedStorage.Transitions)
local function useDoor(door: BasePart, player: Player)
	local t = Transitions[door:GetAttribute("Transition")]
	local dest = if door:GetAttribute("Side") == "A" then t.B else t.A
	local target = workspace.Levels[dest.level][dest.door] :: BasePart
	player.Character:PivotTo(target.CFrame + target.CFrame.LookVector * 4)
end
```

**C# (Relic Engine):**

```csharp
public record DoorRef(string Level, string Door);
public record Transition(string Id, DoorRef A, DoorRef B);
// transitions.json: [{ "Id": "MountainCave", "A": {"Level":"Mountain","Door":"CaveDoor"}, "B": {"Level":"Cave","Door":"ExitDoor"} }]
public DoorRef Destination(string transitionId, string fromLevel)
{
    var t = transitions[transitionId];
    return t.A.Level == fromLevel ? t.B : t.A;
}
```

### Loading Zone Trick! Persistence keys

**The tip:** Isidora's Edge has seamless levels with invisible loading zones. Kill Rung Tonk near a loading zone, step across, step back, and the area reloads with him alive again, which makes no sense to the player. Fix: a **persistence key**, data stored somewhere that never unloads. Store keys on Isidora (she's never unloaded). When Rung Tonk dies, he hands her a key that says "I'm dead", signed with his ID. When he loads, he asks if she has his key; if so he loads defeated. The same trick keeps switches pressed and doors open, and saved to disk it becomes the save file (see Programming).

**Godot (GDScript):**

```gdscript
# persistence.gd (autoload; never unloaded)
var keys := {}                                   # "level/enemy_id" -> value
func set_key(k: String, v = true) -> void: keys[k] = v
func has_key(k: String) -> bool: return keys.has(k)

# enemy.gd
@export var persist_id := ""                     # unique per placed enemy, e.g. "forest_3/rung_tonk_1"
func _ready() -> void:
	if Persistence.has_key(persist_id + "/dead"):
		load_defeated()                           # corpse pose, or queue_free()
func die() -> void:
	Persistence.set_key(persist_id + "/dead")
```

**Roblox (Luau):**

```lua
-- ServerScriptService/Persistence.lua: per-player keys kept in the player's session data.
local Persistence = {}
local keys: { [Player]: { [string]: any } } = {}
function Persistence.Set(p: Player, k: string, v: any?) keys[p] = keys[p] or {}; keys[p][k] = if v == nil then true else v end
function Persistence.Has(p: Player, k: string): boolean return keys[p] ~= nil and keys[p][k] ~= nil end
return Persistence
-- Enemy spawner (StreamingEnabled or level loading): if Persistence.Has(player, enemy:GetAttribute("PersistId") .. "/dead") then skip it.
-- Multiplayer note: decide whether a kill is per-player or shared, and key accordingly.
```

**C# (Relic Engine):**

```csharp
public sealed class Persistence
{
    public Dictionary<string, string> Keys { get; set; } = new();     // serialized as the save file
    public void Set(string key, string value = "1") => Keys[key] = value;
    public bool Has(string key) => Keys.ContainsKey(key);
}
// Enemy spawn: if (persistence.Has($"{e.PersistId}/dead")) e.LoadDefeated();
// Enemy death: persistence.Set($"{e.PersistId}/dead");
```

### Tiles and Maps! Autotiling

**The tip:** Isidora's ground is 32 × 32 px tiles with a few random variants. Hand-placing every edge and corner tile is tedious, so use **autotiling**: rules saying where each tile is legal, based on its neighbours, like a tic-tac-toe board. A top-left corner needs neighbours to its right and below; a ground-top tile needs neighbours below, left and right. The tilemap picks the matching tile automatically.

**Godot:** TileSet > Terrains ("Match Corners and Sides"); paint each tile's terrain bits in the TileSet editor, then draw with the Terrain tool. In code:

```gdscript
# Place ground cells and let terrain rules choose edges/corners.
var cells: Array[Vector2i] = []
for x in range(0, 40): cells.append(Vector2i(x, 10))
$TileMapLayer.set_cells_terrain_connect(cells, 0, 0)    # terrain_set 0, terrain 0
```

**Roblox (Luau):** for tile-based building, choose the model from a neighbour bitmask.

```lua
-- Bits: 1 = up, 2 = right, 4 = down, 8 = left. 16 models named "Tile_0".."Tile_15".
local function mask(grid, x, y): number
	local m = 0
	if grid[y - 1] and grid[y - 1][x] then m += 1 end
	if grid[y][x + 1] then m += 2 end
	if grid[y + 1] and grid[y + 1][x] then m += 4 end
	if grid[y][x - 1] then m += 8 end
	return m
end
-- local tile = Tiles["Tile_" .. mask(grid, x, y)]:Clone()
```

**C# (Relic Engine):**

```csharp
int Mask(bool[,] g, int x, int y)
{
    bool At(int i, int j) => i >= 0 && j >= 0 && i < g.GetLength(0) && j < g.GetLength(1) && g[i, j];
    return (At(x, y - 1) ? 1 : 0) | (At(x + 1, y) ? 2 : 0) | (At(x, y + 1) ? 4 : 0) | (At(x - 1, y) ? 8 : 0);
}
// tileIndex = tileset.ByMask[Mask(grid, x, y)];  then pick a random variant for that mask
```

### THE SNAIL SWARM THEORY! Placing decoration

**The tip:** Humans are bad at randomness: hand-scattering grass ends up uniform and dull. Use the "snail swarm theory" from JoJo's Bizarre Adventure's Araki: place things in small **clusters**, then scatter a few **individual** pieces between the clusters. It looks far more natural, for grass, ground detail, rubble or manga speed lines.

**Godot (GDScript):**

```gdscript
func scatter(span: Vector2, clusters := 6, per_cluster := 5, loners := 8) -> Array[Vector2]:
	var pts: Array[Vector2] = []
	for c in clusters:
		var center := Vector2(randf() * span.x, 0)
		for i in randi_range(per_cluster - 2, per_cluster + 2):
			pts.append(center + Vector2(randfn(0.0, 10.0), 0))    # tight clump
	for i in loners:
		pts.append(Vector2(randf() * span.x, 0))                # a few strays between
	return pts
```

**Roblox (Luau):**

```lua
local rng = Random.new()
local function scatter(from: Vector3, to: Vector3, clusters: number, perCluster: number, loners: number): { Vector3 }
	local pts = {}
	for _ = 1, clusters do
		local c = from:Lerp(to, rng:NextNumber())
		for _ = 1, rng:NextInteger(perCluster - 2, perCluster + 2) do
			table.insert(pts, c + Vector3.new(rng:NextNumber(-2, 2), 0, rng:NextNumber(-2, 2)))
		end
	end
	for _ = 1, loners do table.insert(pts, from:Lerp(to, rng:NextNumber())) end
	return pts
end
```

**C# (Relic Engine):**

```csharp
IEnumerable<Vector3> SnailSwarm(Vector3 a, Vector3 b, int clusters, int perCluster, int loners, Random r)
{
    for (int c = 0; c < clusters; c++)
    {
        var center = Vector3.Lerp(a, b, (float)r.NextDouble());
        int n = r.Next(perCluster - 2, perCluster + 3);
        for (int i = 0; i < n; i++) yield return center + new Vector3((float)(r.NextDouble() - 0.5) * 0.8f, 0, (float)(r.NextDouble() - 0.5) * 0.8f);
    }
    for (int i = 0; i < loners; i++) yield return Vector3.Lerp(a, b, (float)r.NextDouble());
}
```

### Camera directors: false boundaries that move without jerking

**The tip:** A Metroidvania camera needs *false* boundaries. The room's camera bounds hide secrets, and smaller zones inside a room can take over the bounds while the player is inside, for example raising the bottom bound in a tall hallway to frame the ceiling cinematically. Kenneth's system: every room has a default **camera director**, and **director zones** (triggers) override its bounds. Snapping bounds jumps, so the bounds tween. That created two bugs. (a) During a tween the camera ignored the player's movement past the current bound. The fix is **player push-ahead**: add the player's movement during the tween on top. Limit it to the final bound, and don't reset it when the player moves back inside the boundary's influence (that prevents wiggle). (b) Huge tween distances: a bound far off-screen took ages to arrive. The fix is to **tween toward the new on-screen boundary**. Clamp the tween target to at most half a screen from the player, because anything farther is off-screen anyway. Tween distance is then always 0 to half a screen, so every transition feels the same. After the tween, the final snap to the true bound happens off-screen. Watch the edge cases: the player off-screen when a zone takes over, and push-ahead offsets.

**How to set it up:**

1. A `CameraDirector` resource or node holds `Rect2 bounds`. The room has one default. `DirectorZone` areas hold their own and push/pop themselves on a stack when the player enters or exits.
2. On takeover: `from = current_limits`. `to = new_bounds`, with each edge clamped to `player_pos ± half_screen`. Tween `from → to` over a fixed time.
3. Each frame of the tween, compute the camera target as usual (player plus look-ahead), clamped by the *tweened* limits, then add any push-ahead beyond those limits up to the final limits.
4. When the tween ends, set the limits to the real `new_bounds`. That last snap is off-screen by construction.

**Godot (GDScript):**

```gdscript
# camera_brain.gd — on the Camera2D. Directors call take_over(rect).
extends Camera2D
@export var tween_time := 0.6
var final_bounds := Rect2(-10000, -10000, 20000, 20000)
var cur := Rect2()          # bounds currently applied (tweened)
var _from := Rect2()
var _to := Rect2()
var _t := 1.0
var _push := Vector2.ZERO
var _last_player := Vector2.ZERO
var player: Node2D

func half_screen() -> Vector2:
	return get_viewport_rect().size / zoom * 0.5

func take_over(bounds: Rect2) -> void:
	final_bounds = bounds
	var p := player.global_position
	var h := half_screen()
	# clamp each edge of the target to at most half a screen from the player (the on-screen boundary)
	var l := clampf(bounds.position.x, p.x - h.x * 2.0, p.x)
	var r := clampf(bounds.end.x, p.x, p.x + h.x * 2.0)
	var t := clampf(bounds.position.y, p.y - h.y * 2.0, p.y)
	var b := clampf(bounds.end.y, p.y, p.y + h.y * 2.0)
	_from = cur
	_to = Rect2(l, t, r - l, b - t)
	_t = 0.0

func _process(delta: float) -> void:
	if _t < 1.0:
		_t = minf(_t + delta / tween_time, 1.0)
		var k := ease(_t, -2.0)          # ease in-out
		cur = Rect2(_from.position.lerp(_to.position, k), _from.size.lerp(_to.size, k))
		if _t >= 1.0:
			cur = final_bounds            # off-screen snap to the real bounds
	else:
		cur = final_bounds
	var h := half_screen()
	var target := player.global_position + look_ahead()
	var clamped := Vector2(
		clampf(target.x, cur.position.x + h.x, maxf(cur.end.x - h.x, cur.position.x + h.x)),
		clampf(target.y, cur.position.y + h.y, maxf(cur.end.y - h.y, cur.position.y + h.y)))
	# push-ahead: during the tween, add the player's movement toward the new bounds on top,
	# never past the final bounds, and never undone by moving back (prevents wiggle)
	var final_clamped := Vector2(
		clampf(target.x, final_bounds.position.x + h.x, final_bounds.end.x - h.x),
		clampf(target.y, final_bounds.position.y + h.y, final_bounds.end.y - h.y))
	if _t < 1.0:
		var d := player.global_position - _last_player
		for axis in 2:
			var toward := signf(final_clamped[axis] - clamped[axis])
			if toward != 0.0 and signf(d[axis]) == toward:
				_push[axis] += d[axis]
		clamped += _push
		clamped.x = clampf(clamped.x, minf(clamped.x - _push.x, final_clamped.x), maxf(clamped.x - _push.x, final_clamped.x))
		clamped.y = clampf(clamped.y, minf(clamped.y - _push.y, final_clamped.y), maxf(clamped.y - _push.y, final_clamped.y))
	else:
		_push = Vector2.ZERO
	_last_player = player.global_position
	global_position = clamped

func look_ahead() -> Vector2:
	return Vector2.ZERO        # see the look-ahead entry
```

**Roblox (Luau):**

```lua
-- LocalScript: side-view camera with director zones (Parts tagged "CameraZone" with attribute bounds).
local RunService = game:GetService("RunService")
local CollectionService = game:GetService("CollectionService")
local cam = workspace.CurrentCamera
cam.CameraType = Enum.CameraType.Scriptable
local player = game.Players.LocalPlayer
local DIST, HALF_W, HALF_H, TWEEN = 40, 22, 12, 0.6

local roomBounds = { minX = -1000, maxX = 1000, minY = -1000, maxY = 1000 }
local cur, from, to, final = roomBounds, roomBounds, roomBounds, roomBounds
local t = 1

local function lerpB(a, b, k)
	return { minX = a.minX + (b.minX - a.minX) * k, maxX = a.maxX + (b.maxX - a.maxX) * k,
		minY = a.minY + (b.minY - a.minY) * k, maxY = a.maxY + (b.maxY - a.maxY) * k }
end

local function takeOver(b, p: Vector3)
	final = b
	from = cur
	to = { minX = math.clamp(b.minX, p.X - HALF_W * 2, p.X), maxX = math.clamp(b.maxX, p.X, p.X + HALF_W * 2),
		minY = math.clamp(b.minY, p.Y - HALF_H * 2, p.Y), maxY = math.clamp(b.maxY, p.Y, p.Y + HALF_H * 2) }
	t = 0
end

local activeZone
RunService.RenderStepped:Connect(function(dt)
	local root = player.Character and player.Character:FindFirstChild("HumanoidRootPart")
	if not root then return end
	local p = root.Position
	local zone
	for _, z in CollectionService:GetTagged("CameraZone") do
		local rel = z.CFrame:PointToObjectSpace(p)
		if math.abs(rel.X) < z.Size.X / 2 and math.abs(rel.Y) < z.Size.Y / 2 then zone = z break end
	end
	if zone ~= activeZone then
		activeZone = zone
		takeOver(if zone then { minX = zone:GetAttribute("MinX"), maxX = zone:GetAttribute("MaxX"),
			minY = zone:GetAttribute("MinY"), maxY = zone:GetAttribute("MaxY") } else roomBounds, p)
	end
	if t < 1 then
		t = math.min(t + dt / TWEEN, 1)
		cur = if t >= 1 then final else lerpB(from, to, 1 - (1 - t) ^ 3)
	end
	local x = math.clamp(p.X, cur.minX + HALF_W, math.max(cur.maxX - HALF_W, cur.minX + HALF_W))
	local y = math.clamp(p.Y, cur.minY + HALF_H, math.max(cur.maxY - HALF_H, cur.minY + HALF_H))
	cam.CFrame = CFrame.new(Vector3.new(x, y, p.Z + DIST), Vector3.new(x, y, p.Z))
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public struct Bounds2 { public float MinX, MaxX, MinY, MaxY;
    public static Bounds2 Lerp(Bounds2 a, Bounds2 b, float k) => new() {
        MinX = a.MinX + (b.MinX - a.MinX) * k, MaxX = a.MaxX + (b.MaxX - a.MaxX) * k,
        MinY = a.MinY + (b.MinY - a.MinY) * k, MaxY = a.MaxY + (b.MaxY - a.MaxY) * k }; }

public sealed class CameraDirectorBrain
{
    public Vector2 HalfScreen = new(10, 5.6f);
    public float TweenTime = 0.6f;
    Bounds2 _cur, _from, _to, _final;
    float _t = 1;

    public void TakeOver(Bounds2 b, Vector2 player)
    {
        _final = b; _from = _cur;
        _to = new Bounds2 {
            MinX = Math.Clamp(b.MinX, player.X - HalfScreen.X * 2, player.X),
            MaxX = Math.Clamp(b.MaxX, player.X, player.X + HalfScreen.X * 2),
            MinY = Math.Clamp(b.MinY, player.Y - HalfScreen.Y * 2, player.Y),
            MaxY = Math.Clamp(b.MaxY, player.Y, player.Y + HalfScreen.Y * 2) };
        _t = 0;
    }

    public Vector2 Tick(float dt, Vector2 target)
    {
        if (_t < 1)
        {
            _t = MathF.Min(_t + dt / TweenTime, 1);
            float k = _t < 0.5f ? 4 * _t * _t * _t : 1 - MathF.Pow(-2 * _t + 2, 3) / 2;
            _cur = _t >= 1 ? _final : Bounds2.Lerp(_from, _to, k);
        }
        float x = Math.Clamp(target.X, _cur.MinX + HalfScreen.X, MathF.Max(_cur.MaxX - HalfScreen.X, _cur.MinX + HalfScreen.X));
        float y = Math.Clamp(target.Y, _cur.MinY + HalfScreen.Y, MathF.Max(_cur.MaxY - HalfScreen.Y, _cur.MinY + HalfScreen.Y));
        return new Vector2(x, y);
    }
}
```

### Camera look-ahead in both directions, and vertical focus that reads your jump

**The tip:** Platformer cameras like Mario lock ahead to the right. A Metroidvania goes both ways, so look ahead horizontally in the facing direction (Hollow Knight style) and tween the offset when the player turns. Vertically, the focus point changes with state. Grounded or on a wall, focus a few pixels **above the head**, because you're planning a jump. At the apex, tween to the body centre. When falling, tween **below the feet** to show where you'll land. That produces a natural "camera bump" on landing. A manual look up/down by holding up or down is a genre staple, even if it's rarely used.

**How to set it up:**

1. `look_x` eases toward `facing * LOOK_AHEAD` (for example 48 px) with a smooth damp, so turning slides the view.
2. `look_y` targets: grounded/wall → `-HEAD_OFFSET`; rising → toward 0; falling (velocity.y > threshold) → `+FALL_OFFSET`.
3. Holding up/down while idle for 0.5 s adds an extra offset of about 60% of half the screen height.

**Godot (GDScript):**

```gdscript
const LOOK_AHEAD := 48.0
const HEAD_OFFSET := -20.0
const FALL_OFFSET := 40.0
const LOOK_HOLD := 0.5
var look := Vector2.ZERO
var hold_t := 0.0

func compute_look(player: CharacterBody2D, facing: float, delta: float) -> Vector2:
	var target_x := facing * LOOK_AHEAD
	var target_y := 0.0
	if player.is_on_floor() or player.is_on_wall():
		target_y = HEAD_OFFSET
	elif player.velocity.y > 60.0:
		target_y = FALL_OFFSET
	# manual look up/down
	var v := Input.get_axis("up", "down")
	if player.is_on_floor() and player.velocity.x == 0.0 and v != 0.0:
		hold_t += delta
		if hold_t > LOOK_HOLD:
			target_y = v * get_viewport_rect().size.y * 0.3
	else:
		hold_t = 0.0
	look.x = lerpf(look.x, target_x, 1.0 - exp(-4.0 * delta))
	look.y = lerpf(look.y, target_y, 1.0 - exp(-6.0 * delta))
	return look
```

**Roblox (Luau):**

```lua
local LOOK_AHEAD, HEAD, FALL, HOLD = 6, 2, -5, 0.5   -- studs; +Y up in Roblox
local look = Vector2.zero
local holdT = 0
local UIS = game:GetService("UserInputService")

local function computeLook(root: BasePart, hum: Humanoid, facing: number, dt: number): Vector2
	local vy = root.AssemblyLinearVelocity.Y
	local tx = facing * LOOK_AHEAD
	local ty = 0
	if hum.FloorMaterial ~= Enum.Material.Air then ty = HEAD
	elseif vy < -6 then ty = FALL end
	local v = (if UIS:IsKeyDown(Enum.KeyCode.W) then 1 else 0) - (if UIS:IsKeyDown(Enum.KeyCode.S) then 1 else 0)
	if hum.MoveDirection.Magnitude < 0.05 and v ~= 0 and hum.FloorMaterial ~= Enum.Material.Air then
		holdT += dt
		if holdT > HOLD then ty = v * 8 end
	else
		holdT = 0
	end
	look = Vector2.new(look.X + (tx - look.X) * (1 - math.exp(-4 * dt)), look.Y + (ty - look.Y) * (1 - math.exp(-6 * dt)))
	return look
end
return computeLook
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class LookAhead
{
    public float Ahead = 1.5f, Head = 0.6f, Fall = -1.2f, Hold = 0.5f, ManualOffset = 2.5f;   // Y up
    Vector2 _look; float _holdT;

    public Vector2 Tick(float dt, float facing, bool grounded, bool onWall, float velY, float moveX, float lookInput)
    {
        float tx = facing * Ahead, ty = 0;
        if (grounded || onWall) ty = Head;
        else if (velY < -2f) ty = Fall;
        if (grounded && MathF.Abs(moveX) < 0.01f && lookInput != 0)
        {
            _holdT += dt;
            if (_holdT > Hold) ty = lookInput * ManualOffset;
        }
        else _holdT = 0;
        _look.X += (tx - _look.X) * (1 - MathF.Exp(-4 * dt));
        _look.Y += (ty - _look.Y) * (1 - MathF.Exp(-6 * dt));
        return _look;
    }
}
```

### Camera focus objects: nudge the view toward something important

**The tip:** A focus object is a trigger zone. While the player is inside, the camera moves part of the way from the player toward the object, by a configurable percentage: 10% is a gentle nudge, 95% almost centres the object. It supports moving objects and several at once (a weighted average). His idea for later: put focus objects on enemies to get a soft lock-on.

**How to set it up:**

1. A `FocusZone` holds a reference to a target node and a `weight` from 0 to 1.
2. Each frame, gather the active zones the player is inside: `focus = Σ(target.pos * w) / Σw` and `strength = max(w)`.
3. Camera target = `player.lerp(focus, strength)`, before clamping to the bounds.

**Godot (GDScript):**

```gdscript
# focus_zone.gd
class_name FocusZone extends Area2D
@export var target: Node2D
@export_range(0.0, 1.0) var weight := 0.4
var active := false
func _ready() -> void:
	add_to_group("focus_zone")
	body_entered.connect(_on_enter)
	body_exited.connect(_on_exit)

func _on_enter(b: Node2D) -> void:
	if b.is_in_group("player"):
		active = true

func _on_exit(b: Node2D) -> void:
	if b.is_in_group("player"):
		active = false

# in camera_brain.gd
func apply_focus(player_pos: Vector2) -> Vector2:
	var sum := Vector2.ZERO
	var total := 0.0
	var strength := 0.0
	for z in get_tree().get_nodes_in_group("focus_zone"):
		if z.active and is_instance_valid(z.target):
			sum += z.target.global_position * z.weight
			total += z.weight
			strength = maxf(strength, z.weight)
	if total == 0.0:
		return player_pos
	return player_pos.lerp(sum / total, strength)
```

**Roblox (Luau):**

```lua
-- Focus zones: Parts tagged "FocusZone" with ObjectValue "Target" and attribute Weight (0..1).
local CollectionService = game:GetService("CollectionService")

local function inside(zone: BasePart, p: Vector3): boolean
	local rel = zone.CFrame:PointToObjectSpace(p)
	return math.abs(rel.X) <= zone.Size.X / 2 and math.abs(rel.Y) <= zone.Size.Y / 2 and math.abs(rel.Z) <= zone.Size.Z / 2
end

local function applyFocus(playerPos: Vector3): Vector3
	local sum, total, strength = Vector3.zero, 0, 0
	for _, z in CollectionService:GetTagged("FocusZone") do
		local targetValue = z:FindFirstChild("Target")
		if inside(z, playerPos) and targetValue and targetValue.Value then
			local w = z:GetAttribute("Weight") or 0.4
			sum += targetValue.Value:GetPivot().Position * w
			total += w
			strength = math.max(strength, w)
		end
	end
	if total == 0 then return playerPos end
	return playerPos:Lerp(sum / total, strength)
end
return applyFocus
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class FocusZone
{
    public Vector3 Min, Max; public Func<Vector3> TargetPosition; public float Weight = 0.4f;
    public bool Contains(Vector3 p) => p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;
}

public static class CameraFocus
{
    public static Vector3 Apply(Vector3 player, IEnumerable<FocusZone> zones)
    {
        Vector3 sum = Vector3.Zero; float total = 0, strength = 0;
        foreach (var z in zones)
        {
            if (!z.Contains(player)) continue;
            sum += z.TargetPosition() * z.Weight; total += z.Weight; strength = MathF.Max(strength, z.Weight);
        }
        return total == 0 ? player : Vector3.Lerp(player, sum / total, strength);
    }
}
```

### Zooming a pixel-art camera without wrecking the pixels

**The tip:** Camera zoom in a pixel-art game looks horrible when you scale the camera itself, because pixels get resampled unevenly. Kenneth's solution: leave the game camera alone and change the **final render scale** instead. At 1080p the game normally draws at 3×, so zooming out means drawing at 2.6×. The non-integer scale is barely noticeable for a short zoom. Render a larger internal canvas (for example 720p internally instead of 640×360) so there is content to show when zoomed out. That costs some performance.

**How to set it up:**

1. Render the game into a SubViewport at a base size (640×360) plus a margin, for example 768×432.
2. Show it through a `TextureRect`/`Sprite2D` whose scale is `window_height / 360 * zoom_factor`, centred on screen.
3. Tween `zoom_factor` (1.0 normally, 0.87 for a zoom-out) and keep it short. When at rest, return to an integer scale.

**Godot (GDScript):**

```gdscript
# pixel_zoom.gd — on a Node2D that displays $SubViewport's texture via a Sprite2D child.
extends Node2D
const BASE := Vector2(640, 360)
@onready var vp: SubViewport = $SubViewport
@onready var screen: Sprite2D = $Screen
var zoom_factor := 1.0

func _ready() -> void:
	vp.size = Vector2i(768, 432)            # margin so zooming out has pixels to show
	vp.canvas_item_default_texture_filter = Viewport.DEFAULT_CANVAS_ITEM_TEXTURE_FILTER_NEAREST
	screen.texture = vp.get_texture()
	screen.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST

func _process(_d: float) -> void:
	var win := get_viewport_rect().size
	var base_scale := floorf(win.y / BASE.y)  # 3 at 1080p, 4 at 1440p, 6 at 4K
	screen.scale = Vector2.ONE * base_scale * zoom_factor
	screen.position = win / 2.0

func zoom_to(f: float, time := 0.4) -> void:
	create_tween().tween_property(self, "zoom_factor", f, time).set_trans(Tween.TRANS_SINE)
```

**Roblox (Luau):**

```lua
-- Roblox renders at native resolution, so "pixel art zoom" means keeping sprite pixels on a grid.
-- For a 2D UI-based pixel game: draw into a fixed-size Frame and scale it with UIScale.
local gui = script.Parent             -- ScreenGui containing Frame "Game" sized 640x360 offset
local frame = gui:WaitForChild("Game")
local uiScale = Instance.new("UIScale", frame)
local TweenService = game:GetService("TweenService")
local zoomFactor = Instance.new("NumberValue"); zoomFactor.Value = 1

local function update()
	local vp = workspace.CurrentCamera.ViewportSize
	local base = math.floor(vp.Y / 360)          -- integer base scale
	uiScale.Scale = base * zoomFactor.Value
	frame.AnchorPoint = Vector2.new(0.5, 0.5)
	frame.Position = UDim2.fromScale(0.5, 0.5)
end
zoomFactor.Changed:Connect(update)
workspace.CurrentCamera:GetPropertyChangedSignal("ViewportSize"):Connect(update)
update()

local function zoomTo(f: number) TweenService:Create(zoomFactor, TweenInfo.new(0.4, Enum.EasingStyle.Sine), { Value = f }):Play() end
return zoomTo
-- In 3D, use cam.FieldOfView tweening instead; pixel resampling isn't an issue there.
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class PixelZoom
{
    public Vector2 Base = new(640, 360);
    public Vector2 InternalSize = new(768, 432);   // render target with margin
    public float ZoomFactor = 1f;

    // Returns the destination rectangle for blitting the low-res render target (nearest filtering).
    public (Vector2 pos, Vector2 size) Blit(Vector2 window)
    {
        float baseScale = MathF.Floor(window.Y / Base.Y);
        float scale = baseScale * ZoomFactor;
        var size = InternalSize * scale;
        return (window / 2 - size / 2, size);
    }
}
```

### A pixel-perfect camera that still moves smoothly (sub-pixel shift)

**The tip:** Pixel-art cameras show four artifacts. **Jitter**: sprites wiggle as the camera settles. **Frame stutter**: the camera lags, then snaps. **Boiling**: pixels change size while settling, from non-integer scale or snapping. **Tearing**: gaps or overlaps between tiles. His fix. First, a base resolution of 640×360, which integer-scales to 1080p, 1440p and 4K. Second, move the world camera only by **whole pixels** and render it to a pixel-perfect viewport. Then shift the final image by the leftover **sub-pixel fraction** in a shader. The result is smooth and crisp. Test with non-integer speeds: 180 px/s at 60 fps is exactly 3 px per frame and hid a math bug. The trade-off is that a pixel-perfect viewport ruins rotation and squash-and-stretch, so hand-draw squash and stretch. For particles that need rotation, add separate non-pixel-perfect viewport layers in front of and behind the world. He ended up with a "lasagna" of about 13 layers. One master camera broadcasts its position to every layer's camera. Debug by attaching a visible sprite (his was a snail) to each camera. He also built screen shake into the same camera system.

**How to set it up:**

1. The world renders in a SubViewport at 640×360 (+2 px margin). Its Camera2D position = `floor(target)`.
2. Display the viewport texture with a shader `offset` uniform = `-(target - floor(target)) * pixel_scale` in screen pixels (or shift the sprite by the fraction).
3. Integer-scale the display (×3 at 1080p).
4. Extra layers (UI particles, foreground FX) are separate viewports rendered at full resolution, whose cameras copy the master camera's unrounded position.

**Godot (GDScript):**

```gdscript
# smooth_pixel_camera.gd — on the display node; world_cam lives inside $WorldViewport.
extends Node2D
@onready var world_vp: SubViewport = $WorldViewport
@onready var world_cam: Camera2D = $WorldViewport/Camera2D
@onready var screen: Sprite2D = $Screen          # shows world_vp texture, nearest filter
var target := Vector2.ZERO                       # set by camera brain (unrounded, world px)
var fx_cams: Array[Camera2D] = []                # cameras of non-pixel-perfect layers

func _ready() -> void:
	world_vp.size = Vector2i(642, 362)          # 1 px margin each side hides the shifted edge
	screen.texture = world_vp.get_texture()

func _process(_d: float) -> void:
	var whole := target.floor()
	var frac := target - whole
	world_cam.position = whole                   # world only ever moves whole pixels
	var s := floorf(get_viewport_rect().size.y / 360.0)
	screen.scale = Vector2(s, s)
	screen.position = get_viewport_rect().size / 2.0 - frac * s   # sub-pixel shift on the final image
	for c in fx_cams:
		c.position = target                      # smooth layers follow exactly
```

**Roblox (Luau):**

```lua
-- 2D pixel game on a Frame-based renderer: move the "world" Frame by whole pixels,
-- then offset the container by the fractional remainder at screen scale.
local RunService = game:GetService("RunService")
local gui = script.Parent
local container = gui:WaitForChild("Container")   -- scaled with UIScale (integer)
local world = container:WaitForChild("World")     -- holds pixel-art ImageLabels positioned in world px
local SCALE = math.floor(workspace.CurrentCamera.ViewportSize.Y / 360)
local camTarget = Vector2.zero                     -- update from gameplay

RunService.RenderStepped:Connect(function()
	local whole = Vector2.new(math.floor(camTarget.X), math.floor(camTarget.Y))
	local frac = camTarget - whole
	world.Position = UDim2.fromOffset(-whole.X + 320, -whole.Y + 180)      -- whole pixels in the 640x360 space
	container.Position = UDim2.new(0.5, -frac.X * SCALE, 0.5, -frac.Y * SCALE) -- sub-pixel at screen scale
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class SubPixelCamera
{
    public Vector2 Target;          // unrounded camera position in game pixels
    public int PixelScale = 3;

    // World pass: render with camera at whole-pixel position into the low-res target.
    public Vector2 WorldCameraPosition => new(MathF.Floor(Target.X), MathF.Floor(Target.Y));

    // Present pass: offset (in window pixels) applied when blitting the low-res target to the screen.
    public Vector2 PresentOffset
    {
        get
        {
            var frac = Target - WorldCameraPosition;
            return -frac * PixelScale;
        }
    }

    // Non-pixel-perfect FX layers use Target directly at full resolution.
}
```

### A Metroidvania world map: one scene that knows every room and door

**The tip:** A big interconnected map needs a **data model** (where each room is, how rooms connect, how to transition) and a **view** (draw rooms and connections, hide what you haven't seen). Look for an existing solution first. He tried MetSys for Godot, but it didn't fit. One **World Map scene** is the single source of truth for how the world connects. A *world room* is the gameplay scene. A *map room* is a node on the map that references a world room. Each world room has a "map metadata" node listing its **room transitions**. Each transition creates a `RoomTransitionData` resource (a readable name and a unique ID), from an inspector button. On the world map, **map transition** nodes have two slots, room A and room B. Assigning a room fills a dropdown with that room's transitions, and you pick the pair. You never open the rooms to connect them. At runtime, touching a transition gets its ID, asks the world map for the paired ID, loads the connected room and spawns the player at the paired transition. Start simple: keep only the current room in memory, and preload neighbours later if needed.

**How to set it up:**

1. `RoomTransitionData` (Resource): `id: String` (UUID), `display_name`.
2. `RoomTransition` (Area2D in a world room): exports its `data`. On body enter, it calls `World.travel(data.id)`.
3. `MapTransition` (node in WorldMap): `room_a`, `transition_a`, `room_b`, `transition_b`.
4. `WorldMap` builds a dictionary `id → (room_scene, partner_id)` in both directions at startup. `travel(id)` looks up the partner, swaps the room and places the player at the partner's spawn point.

**Godot (GDScript):**

```gdscript
# room_transition_data.gd
class_name RoomTransitionData extends Resource
@export var id := ""
@export var display_name := ""

# map_transition.gd — lives in world_map.tscn
class_name MapTransition extends Node2D
@export var room_a: PackedScene
@export var transition_a: RoomTransitionData
@export var room_b: PackedScene
@export var transition_b: RoomTransitionData

# world_map.gd — autoload or root of the world map scene
extends Node
var links := {}   # id -> {"room": PackedScene, "partner": String}
var current_room: Node

func _ready() -> void:
	for t in find_children("*", "MapTransition", true, false):
		links[t.transition_a.id] = {"room": t.room_b, "partner": t.transition_b.id}
		links[t.transition_b.id] = {"room": t.room_a, "partner": t.transition_a.id}

func travel(from_id: String, player: Node2D) -> void:
	var link: Dictionary = links.get(from_id, {})
	if link.is_empty():
		push_error("Unlinked transition %s" % from_id)
		return
	if current_room:
		current_room.queue_free()
	current_room = (link.room as PackedScene).instantiate()
	get_tree().current_scene.add_child.call_deferred(current_room)
	await current_room.ready
	for t in current_room.find_children("*", "RoomTransition", true, false):
		if t.data.id == link.partner:
			player.global_position = t.get_node("Spawn").global_position
			return
```

**Roblox (Luau):**

```lua
-- ServerStorage/Rooms/<RoomName> are Models. Each door is a Part with attribute TransitionId.
-- ServerScriptService/WorldMap: links = ModuleScript table { {roomA, idA, roomB, idB}, ... }
local ServerStorage = game:GetService("ServerStorage")
local LINKS = require(script.Links)   -- e.g. { {"Forest1","f1_east","Forest2","f2_west"} }

local partner = {}
for _, l in LINKS do
	partner[l[2]] = { room = l[3], id = l[4] }
	partner[l[4]] = { room = l[1], id = l[2] }
end

local loaded = {} -- [player] = Model

local function travel(player: Player, fromId: string)
	local link = partner[fromId]
	if not link then warn("Unlinked", fromId) return end
	if loaded[player] then loaded[player]:Destroy() end
	local room = ServerStorage.Rooms[link.room]:Clone()
	room.Parent = workspace
	loaded[player] = room
	for _, door in room:GetDescendants() do
		if door:IsA("BasePart") and door:GetAttribute("TransitionId") == link.id then
			player.Character:PivotTo(door.CFrame * CFrame.new(0, 0, -4))   -- spawn in front of the door
			return
		end
	end
end

-- Doors: Touched -> travel(player, door:GetAttribute("TransitionId")) with a debounce.
return travel
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed record RoomTransitionData(string Id, string DisplayName);
public sealed record MapTransition(string RoomA, string TransitionA, string RoomB, string TransitionB);

public sealed class WorldMap
{
    readonly Dictionary<string, (string room, string partner)> _links = new();

    public WorldMap(IEnumerable<MapTransition> transitions)
    {
        foreach (var t in transitions)
        {
            _links[t.TransitionA] = (t.RoomB, t.TransitionB);
            _links[t.TransitionB] = (t.RoomA, t.TransitionA);
        }
    }

    // loadRoom(name) returns the loaded room; room.FindSpawn(transitionId) returns the spawn point.
    public (string room, string spawnTransition) Resolve(string fromTransitionId) =>
        _links.TryGetValue(fromTransitionId, out var l) ? l : throw new InvalidOperationException($"Unlinked transition {fromTransitionId}");

    public IEnumerable<string> Validate(IEnumerable<string> allTransitionIdsInRooms)
    {
        foreach (var id in allTransitionIdsInRooms)
            if (!_links.ContainsKey(id)) yield return id;   // doors nobody connected
    }
}
```

### Room transitions you can't place wrong (editor gizmos)

**The tip:** A transition trigger should sit just outside the camera bounds, so the room changes when the player actually leaves the screen. If it triggers at the exact edge, players can trigger it after they've visibly stopped. Three problems made placement painful and error-prone. Camera bounds were invisible in the editor. The trigger had to cover the full hallway height, or players could jump over it and end up out of bounds. And resizing the trigger moved its position, so spawns became inconsistent (spawning midair). The fixes were all editor tooling. Camera boundary nodes override `_draw` to show a yellow line with a red padding stripe, so it stays visible at any zoom. Transitions get a `size` parameter that resizes the trigger without moving the spawn point. They also get a `direction` parameter and draw a blue rectangle with a red border where the camera boundary should be. Placing a transition is then "line the red border up with the gold boundary", like Lego.

**How to set it up:**

1. `@tool` script on the camera boundary node: `_draw()` draws a thick red rectangle and a 1 px yellow line, and calls `queue_redraw()` when properties change.
2. `@tool` on `RoomTransition`: exports `direction` (left/right/up/down) and `size`. A setter repositions the CollisionShape so it extends *away* from the room from a fixed edge, while `Spawn` stays put.
3. `_draw()` shows the zone in blue and the boundary-side edge in red.

**Godot (GDScript):**

```gdscript
# room_transition.gd
@tool
class_name RoomTransition extends Area2D
enum Dir { RIGHT, LEFT, UP, DOWN }
@export var data: RoomTransitionData
@export var direction := Dir.RIGHT:
	set(v):
		direction = v
		_layout()
@export var size := Vector2(32, 64):
	set(v):
		size = v
		_layout()
@onready var shape: CollisionShape2D = $CollisionShape2D

func _ready() -> void:
	_layout()
	if not Engine.is_editor_hint():
		body_entered.connect(_on_body_entered)

func _on_body_entered(b: Node2D) -> void:
	if b.is_in_group("player"):
		WorldMap.travel(data.id, b)

func _layout() -> void:
	if not is_inside_tree():
		return
	var rect := RectangleShape2D.new()
	rect.size = size
	shape.shape = rect
	# the node's origin is the boundary edge; the zone extends outward, so resizing never moves the edge
	match direction:
		Dir.RIGHT: shape.position = Vector2(size.x / 2, 0)
		Dir.LEFT: shape.position = Vector2(-size.x / 2, 0)
		Dir.DOWN: shape.position = Vector2(0, size.y / 2)
		Dir.UP: shape.position = Vector2(0, -size.y / 2)
	queue_redraw()

func _draw() -> void:
	if not Engine.is_editor_hint():
		return
	var r := Rect2(shape.position - size / 2, size)
	draw_rect(r, Color(0.2, 0.4, 1.0, 0.35))
	var edge := {Dir.RIGHT: [r.position, Vector2(r.position.x, r.end.y)],
		Dir.LEFT: [Vector2(r.end.x, r.position.y), r.end],
		Dir.DOWN: [r.position, Vector2(r.end.x, r.position.y)],
		Dir.UP: [Vector2(r.position.x, r.end.y), r.end]}[direction]
	draw_line(edge[0], edge[1], Color.RED, 3.0)   # align this with the camera boundary
```

**Roblox (Luau):**

```lua
-- Studio plugin snippet (Plugin script): visualize door triggers and keep spawn fixed when resizing.
-- Doors are Parts with attributes Direction ("Right"/"Left"/"Up"/"Down") and Depth (number).
local CollectionService = game:GetService("CollectionService")

local function layout(door: BasePart)
	local dir = door:GetAttribute("Direction") or "Right"
	local depth = door:GetAttribute("Depth") or 4
	local edge = door:GetAttribute("EdgeCFrame") or door.CFrame        -- fixed boundary edge
	door:SetAttribute("EdgeCFrame", edge)
	local offsets = { Right = Vector3.xAxis, Left = -Vector3.xAxis, Up = Vector3.yAxis, Down = -Vector3.yAxis }
	local axis = offsets[dir]
	door.CFrame = edge * CFrame.new(axis * depth / 2)                    -- grows outward from the edge
	door.Transparency = 0.6
	door.Color = Color3.fromRGB(60, 110, 255)
	local spawn = door:FindFirstChild("Spawn")
	if spawn then spawn.WorldCFrame = edge * CFrame.new(-axis * 3) end   -- spawn stays inside the room
end

for _, d in CollectionService:GetTagged("RoomDoor") do
	layout(d)
	d:GetAttributeChangedSignal("Depth"):Connect(function() layout(d) end)
	d:GetAttributeChangedSignal("Direction"):Connect(function() layout(d) end)
end
```

**C# (Relic Engine):**

```csharp
using System.Numerics;

public enum DoorDir { Right, Left, Up, Down }

public sealed class RoomTransitionVolume
{
    public Vector3 Edge;            // fixed: lines up with the camera boundary
    public DoorDir Direction;
    public Vector2 Size = new(1, 3);
    public Vector3 Spawn => Edge - Axis * 1.5f;    // never moves when Size changes

    Vector3 Axis => Direction switch
    {
        DoorDir.Right => Vector3.UnitX, DoorDir.Left => -Vector3.UnitX,
        DoorDir.Up => Vector3.UnitY, _ => -Vector3.UnitY,
    };

    public (Vector3 center, Vector3 half) TriggerBox()
    {
        float depth = Direction is DoorDir.Right or DoorDir.Left ? Size.X : Size.Y;
        float span = Direction is DoorDir.Right or DoorDir.Left ? Size.Y : Size.X;
        var center = Edge + Axis * depth / 2;
        var half = Direction is DoorDir.Right or DoorDir.Left ? new Vector3(depth / 2, span / 2, 0.5f) : new Vector3(span / 2, depth / 2, 0.5f);
        return (center, half);
    }
    // Editor overlay: draw TriggerBox in blue, the Edge line in red, camera bounds in yellow.
}
```

### Drawing the map: brute-force first, then a hand-painted map layer and fog of war

**The tip:** His classic gameplay-engineering advice: **try the dumbest brute-force solution first**. If it works, you saved a lot of time. If not, you understand the problem better, cheaply. Brute force here meant shrinking each room's real tileset onto the map. He tested 300 rooms (Hollow Knight has 462), and the game dropped from about 2500 fps to 40, so it was not viable. Next he tried an invisible **mapping tileset** painted over each room to describe its map shape, generating a polygon from it. Shaders on the polygon failed (no UVs or texture), so he generated a texture and used it as a sprite directly, and the shaders worked. For fog of war, like Symphony of the Night, where crawling every corner raises your map percentage, mapping tiles detect being touched by the player and only touched tiles draw. His big lesson: **decide the map's visual style before designing the display system**, otherwise the edge cases are endless.

**How to set it up:**

1. Each room has a `MapLayer` TileMapLayer, hidden in game, painted at a coarse grid (for example 8×8 world tiles per map cell).
2. At runtime, track visited cells: `cell = floor(player_pos / CELL)`. Store them in a `Dictionary` per room and save them.
3. To draw the map, build an `Image` per room with one pixel (or 4×4 block) per visited map cell, make an `ImageTexture` and show it as a `Sprite2D` at the room's map position. Shaders (outlines, holo effect) then work on it.
4. Map percentage = visited cells / total painted cells.

**Godot (GDScript):**

```gdscript
# room_map_data.gd — in each world room
extends Node
@export var map_layer: TileMapLayer          # painted, hidden
@export var room_id := ""
const CELL_PX := 4                            # each map cell drawn as 4x4 pixels
var visited := {}                            # Vector2i -> true

func _ready() -> void:
	map_layer.visible = false

func mark(player_global: Vector2) -> void:
	var cell := map_layer.local_to_map(map_layer.to_local(player_global))
	if map_layer.get_cell_source_id(cell) != -1 and not visited.has(cell):
		visited[cell] = true

func build_texture() -> ImageTexture:
	var used := map_layer.get_used_rect()
	var img := Image.create(used.size.x * CELL_PX, used.size.y * CELL_PX, false, Image.FORMAT_RGBA8)
	for cell in visited:
		var local: Vector2i = cell - used.position
		img.fill_rect(Rect2i(local * CELL_PX, Vector2i(CELL_PX, CELL_PX)), Color(0.6, 0.9, 1.0))
	return ImageTexture.create_from_image(img)

func completion() -> float:
	var total := map_layer.get_used_cells().size()
	return 0.0 if total == 0 else float(visited.size()) / total
```

**Roblox (Luau):**

```lua
-- Client: fog-of-war map using an EditableImage (or a grid of Frames for smaller maps).
local AssetService = game:GetService("AssetService")
local CELL = 8                       -- studs per map cell
local visited = {}                   -- ["x,y"] = true
local roomOrigin = Vector3.zero      -- set per room
local W, H = 128, 128

local img = AssetService:CreateEditableImage({ Size = Vector2.new(W, H) })
local label = script.Parent:WaitForChild("MapImage")      -- ImageLabel
label.ImageContent = Content.fromObject(img)

local function mark(pos: Vector3)
	local cx = math.floor((pos.X - roomOrigin.X) / CELL)
	local cy = math.floor((pos.Y - roomOrigin.Y) / CELL)
	local key = cx .. "," .. cy
	if visited[key] or cx < 0 or cy < 0 or cx >= W or cy >= H then return end
	visited[key] = true
	img:DrawRectangle(Vector2.new(cx, H - 1 - cy), Vector2.new(1, 1), Color3.fromRGB(150, 230, 255), 0, Enum.ImageCombineType.Overwrite)
end

game:GetService("RunService").Heartbeat:Connect(function()
	local root = game.Players.LocalPlayer.Character and game.Players.LocalPlayer.Character:FindFirstChild("HumanoidRootPart")
	if root then mark(root.Position) end
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class RoomFogMap
{
    public float CellSize = 2f;
    public readonly HashSet<(int x, int y)> Painted = new();   // authored map shape
    public readonly HashSet<(int x, int y)> Visited = new();   // saved per profile
    public Vector3 RoomOrigin;

    public void Mark(Vector3 playerPos)
    {
        var c = ((int)MathF.Floor((playerPos.X - RoomOrigin.X) / CellSize), (int)MathF.Floor((playerPos.Y - RoomOrigin.Y) / CellSize));
        if (Painted.Contains(c)) Visited.Add(c);
    }

    public float Completion => Painted.Count == 0 ? 0 : (float)Visited.Count / Painted.Count;

    // Build RGBA pixels for a texture: 1 pixel per cell (scale up with nearest filtering in the map UI)
    public byte[] BuildPixels(int w, int h, int minX, int minY)
    {
        var px = new byte[w * h * 4];
        foreach (var (x, y) in Visited)
        {
            int ix = x - minX, iy = h - 1 - (y - minY);
            if (ix < 0 || iy < 0 || ix >= w || iy >= h) continue;
            int i = (iy * w + ix) * 4;
            px[i] = 150; px[i + 1] = 230; px[i + 2] = 255; px[i + 3] = 255;
        }
        return px;
    }
}
```

### Seamless rooms: keep the neighbours loaded

**The tip:** His early room loader kept the current room *and its adjacent rooms* in memory. Entering room N starts loading N+1 in the background, an activation volume places it, and entering N+1 unloads N−1. Transitions become instant without keeping the whole world in memory. He admits it may have been unnecessary early on. Later, in the Metroidvania rewrite, he started with only the current room loaded and planned neighbour preloading as an optimisation. When room instancing caused lag spikes, profiling found three causes: every tile set to "use kinematic" (so each tile was its own body), a Godot 3→4 converter that made every tile its own TileMap with collision, and shader compilation ("idle time"). See the programming section for those fixes.

**How to set it up:**

1. The world map knows each room's neighbours (from its transitions).
2. On entering a room: request background loads of all neighbours that aren't loaded yet, and free loaded rooms that are neither the current room nor its neighbours.
3. On travel: if the destination is already loaded, just swap it in. Otherwise load synchronously behind a short fade.

**Godot (GDScript):**

```gdscript
# room_streamer.gd
extends Node
var neighbours := {}        # room_path -> Array[String] (from the world map)
var loaded := {}            # room_path -> PackedScene
var current := ""

func enter(room_path: String) -> void:
	current = room_path
	var keep := [room_path] + neighbours.get(room_path, [])
	for p in keep:
		if not loaded.has(p) and ResourceLoader.load_threaded_get_status(p) == ResourceLoader.THREAD_LOAD_INVALID_RESOURCE:
			ResourceLoader.load_threaded_request(p)
	for p in loaded.keys():
		if p not in keep:
			loaded.erase(p)       # drop the reference; Godot frees it when unused

func _process(_d: float) -> void:
	for p in [current] + neighbours.get(current, []):
		if not loaded.has(p) and ResourceLoader.load_threaded_get_status(p) == ResourceLoader.THREAD_LOAD_LOADED:
			loaded[p] = ResourceLoader.load_threaded_get(p)

func get_scene(room_path: String) -> PackedScene:
	if loaded.has(room_path):
		return loaded[room_path]
	return load(room_path)        # fallback: synchronous behind a fade
```

**Roblox (Luau):**

```lua
-- Server: per-player room streaming (clone neighbour rooms ahead of time, parented to a hidden folder).
local ServerStorage = game:GetService("ServerStorage")
local NEIGHBOURS = require(script.Neighbours)    -- { Forest1 = {"Forest2","Cave1"}, ... }
local cache = {}                                  -- [roomName] = Model (pre-cloned, Parent = nil)

local function enter(roomName: string)
	local keep = { [roomName] = true }
	for _, n in NEIGHBOURS[roomName] or {} do keep[n] = true end
	for name in keep do
		if not cache[name] then
			task.spawn(function() cache[name] = ServerStorage.Rooms[name]:Clone() end)
		end
	end
	for name, model in cache do
		if not keep[name] and model.Parent == nil then model:Destroy(); cache[name] = nil end
	end
end

local function swapIn(roomName: string): Model
	local m = cache[roomName] or ServerStorage.Rooms[roomName]:Clone()
	cache[roomName] = m
	m.Parent = workspace.ActiveRooms
	return m
end
return { enter = enter, swapIn = swapIn }
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public sealed class RoomStreamer<TRoom> where TRoom : class
{
    readonly Func<string, TRoom> _load;                       // heavy: parse level file, build meshes
    readonly Dictionary<string, string[]> _neighbours;
    readonly ConcurrentDictionary<string, Task<TRoom>> _loaded = new();
    public string Current { get; private set; }

    public RoomStreamer(Func<string, TRoom> load, Dictionary<string, string[]> neighbours) { _load = load; _neighbours = neighbours; }

    public void Enter(string room)
    {
        Current = room;
        var keep = new HashSet<string>(_neighbours.GetValueOrDefault(room, Array.Empty<string>())) { room };
        foreach (var r in keep) _loaded.GetOrAdd(r, n => Task.Run(() => _load(n)));
        foreach (var r in _loaded.Keys.Where(k => !keep.Contains(k)).ToList()) _loaded.TryRemove(r, out _);
    }

    public TRoom Get(string room) => _loaded.GetOrAdd(room, n => Task.FromResult(_load(n))).Result;
}
```

### A recipe for rooms: mechanic, challenge type, difficulty 0–5

**The tip:** Each room gets three parameters. A **mechanic**, for example the auto-lifter, a platform that launches up every few seconds and falls back. A **challenge type**: platforming or combat. A **difficulty from 0 to 5**, where 0 is a tutorial. That doesn't mean a sidekick explaining things. It means introducing the mechanic with **no danger**, then with the **appearance of danger**. Spikes beside a lifter can't hit you while you stand on it, but they block wall-climbing, which forces you to use the lifter's momentum. Twenty to thirty seconds teaches almost everything, so later hard versions feel fair. At difficulty 4, momentum flings you into spikes, and you need a precise jump using the lifter as a platform while it's airborne over spikes. Combat rooms let enemies use the mechanic too. He makes tons of greybox rooms (blue squares and Godot-icon placeholders), playtests them and keeps the fun ones. His overall level-design pattern for each mechanic comes from Mega Man, Mario and Donkey Kong: **Introduction** (safe), **Challenge** (the logical harder follow-up, with real risk), **Twist** (same mechanic, new way to interact) and **Integration** (combine it with the level's other mechanics as a final exam before the boss). Don't fill the game with filler, and explore each mechanic meaningfully. Constraints breed creativity.

**How to set it up:**

1. Tag each room scene with metadata: `mechanics`, `challenge_type`, `difficulty`, `stage` (intro/challenge/twist/integration).
2. Keep a spreadsheet or a generated report listing every mechanic and which stages it has rooms for, so gaps stand out.
3. Playtest rooms in isolation from a debug room-select menu, and cut the ones that aren't fun.

**Godot (GDScript):**

```gdscript
# room_info.gd — attach to each room's root
@tool
class_name RoomInfo extends Node2D
@export var mechanics: Array[StringName] = [&"auto_lifter"]
@export_enum("platforming", "combat") var challenge_type := "platforming"
@export_range(0, 5) var difficulty := 0
@export_enum("intro", "challenge", "twist", "integration") var stage := "intro"

# tools/coverage_report.gd — run from the editor (EditorScript) to find missing stages
@tool
extends EditorScript
func _run() -> void:
	var coverage := {}
	for path in DirAccess.get_files_at("res://rooms"):
		if not path.ends_with(".tscn"):
			continue
		var root := (load("res://rooms/" + path) as PackedScene).instantiate()
		if root is RoomInfo:
			for m in root.mechanics:
				coverage.get_or_add(m, {})[root.stage] = true
		root.free()
	for m in coverage:
		for s in ["intro", "challenge", "twist", "integration"]:
			if not coverage[m].has(s):
				print("%s has no %s room" % [m, s])
```

**Roblox (Luau):**

```lua
-- Command-bar/plugin script: report mechanic coverage from room Models' attributes.
-- Each room Model in ServerStorage.Rooms has attributes: Mechanics ("auto_lifter,spikes"), Stage, Difficulty.
local STAGES = { "intro", "challenge", "twist", "integration" }
local coverage = {}
for _, room in game.ServerStorage.Rooms:GetChildren() do
	local stage = room:GetAttribute("Stage")
	for _, m in string.split(room:GetAttribute("Mechanics") or "", ",") do
		if m ~= "" then
			coverage[m] = coverage[m] or {}
			coverage[m][stage] = (coverage[m][stage] or 0) + 1
		end
	end
end
for m, stages in coverage do
	for _, s in STAGES do
		if not stages[s] then print(m, "is missing a", s, "room") end
	end
end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public enum ChallengeType { Platforming, Combat }
public enum MechanicStage { Intro, Challenge, Twist, Integration }
public sealed record RoomInfo(string Name, string[] Mechanics, ChallengeType Type, int Difficulty, MechanicStage Stage);

public static class RoomCoverage
{
    public static IEnumerable<string> Gaps(IEnumerable<RoomInfo> rooms)
    {
        var byMechanic = rooms.SelectMany(r => r.Mechanics.Select(m => (m, r.Stage))).GroupBy(x => x.m);
        foreach (var g in byMechanic)
            foreach (MechanicStage s in Enum.GetValues(typeof(MechanicStage)))
                if (!g.Any(x => x.Stage == s)) yield return $"{g.Key} has no {s} room";
    }
}
```

### Teach without a tutorial: let the level do the talking

**The tip:** In his Ben Bonk jam game, the first level teaches everything without text. A wall on the left teaches "go right". An obstacle teaches jump. A first pit with a guaranteed safe floor teaches jumping over pits and the level's verticality. A second, real pit shows that death is cheap (restart the level). The first enemy sits below you with a height advantage, and its knockback lands you back on a safe ledge. A faster enemy on the same level is the first real test. Then a pickup grants the shoot ability with an enemy right behind you to try it on, and the only way forward is the portal. The next level opens with an enemy you can't jump over, so you must shoot it. More rules from his reviews. **Don't call the tutorial "Tutorial"**, because players rush it, so name it like a level. Teach a mechanic and then **reuse it** (rule of three). A spin jump taught once and never used again until it's needed is forgotten. In a 3D jam game, a mouse-click prompt appearing right where it's needed worked well. In VimJam he hovered button prompts above the player that disappear once pressed.

**How to set it up:**

1. List every verb and rule the player needs. For each one, design a beat where the only way forward is to use it, safely first.
2. For prompts, place `TutorialTrigger` areas that show an icon above the player until the matching action is performed, then advance to the next trigger.
3. Plan at least three uses of each mechanic: intro, a soon reuse, and a later reuse.

**Godot (GDScript):**

```gdscript
# tutorial_prompt.gd — Area2D; shows a key icon above the player until the action happens.
extends Area2D
@export var action := &"jump"
@export var icon: Texture2D
var _player: Node2D
var _done := false
@onready var bubble: Sprite2D = $Bubble

func _ready() -> void:
	bubble.texture = icon
	bubble.visible = false
	body_entered.connect(_on_enter)

func _on_enter(b: Node2D) -> void:
	if b.is_in_group("player") and not _done:
		_player = b
		bubble.visible = true

func _process(_d: float) -> void:
	if _player and bubble.visible:
		bubble.global_position = _player.global_position + Vector2(0, -32)
		if Input.is_action_just_pressed(action):
			_done = true
			create_tween().tween_property(bubble, "modulate:a", 0.0, 0.25)
```

**Roblox (Luau):**

```lua
-- LocalScript: billboard prompt above the character until the action is used.
local UIS = game:GetService("UserInputService")
local CollectionService = game:GetService("CollectionService")
local player = game.Players.LocalPlayer
local done = {}

local function showPrompt(zone: BasePart)
	local key = zone:GetAttribute("Key") or "Space"
	if done[zone] then return end
	local char = player.Character
	local bb = Instance.new("BillboardGui")
	bb.Size = UDim2.fromOffset(48, 48); bb.StudsOffset = Vector3.new(0, 4, 0); bb.AlwaysOnTop = true
	local t = Instance.new("TextLabel", bb)
	t.Size = UDim2.fromScale(1, 1); t.Text = key; t.TextScaled = true; t.BackgroundTransparency = 0.3
	bb.Adornee = char:WaitForChild("Head"); bb.Parent = char
	local conn
	conn = UIS.InputBegan:Connect(function(i, gp)
		if not gp and i.KeyCode == Enum.KeyCode[key] then
			done[zone] = true; bb:Destroy(); conn:Disconnect()
		end
	end)
end

for _, zone in CollectionService:GetTagged("TutorialZone") do
	zone.Touched:Connect(function(hit)
		if hit:IsDescendantOf(player.Character or game) then showPrompt(zone) end
	end)
end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class TutorialPrompt
{
    public string Action; public Vector3 Min, Max; public bool Done, Showing;
    public bool Contains(Vector3 p) => p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y;
}

public sealed class TutorialPrompts
{
    readonly List<TutorialPrompt> _prompts = new();
    public void Add(TutorialPrompt p) => _prompts.Add(p);

    // Returns the prompt to draw above the player's head this frame, if any.
    public TutorialPrompt Tick(Vector3 player, Func<string, bool> actionPressed)
    {
        foreach (var p in _prompts)
        {
            if (p.Done) continue;
            if (p.Contains(player)) p.Showing = true;
            if (p.Showing && actionPressed(p.Action)) { p.Done = true; p.Showing = false; continue; }
            if (p.Showing) return p;
        }
        return null;
    }
}
```

### Keep players oriented: landmarks, breadcrumbs and paths that point the right way

**The tip:** In his dice horror game, playtesters got lost in a forest of randomly rotated trees, which was disorienting by design. He fixed it with **unique landmarks**: a group of four shovels, a picnic table, rusty barrels, an axe in the ground and a well, each appearing exactly once. Each landmark also holds a dice pickup, so finding it is rewarded and memorable. Key items always sit on one specific crate and barrel style, so players learn to spot them. Positional wind sounds act as audio landmarks. In reviews he praised breadcrumbs (cauldrons guiding the path in Lumina Noctis) and a sign hinting at the destination in the relay jam. He warned that background shapes accidentally forming an arrow the wrong way mislead players, while lights on platforms make them inviting. Forests need far more trees than you think: he placed 200, then 200 more, and it still looked sparse.

**How to set it up:**

1. Make a landmark list: each one has a unique silhouette and colour, used once, and visible from far away.
2. Put a small reward at each landmark (pickup, lore note, save point).
3. Use consistent "item container" art so players learn what to look for.
4. Run a "where am I?" playtest: teleport testers to random spots and ask them to point to the goal.

**Godot (GDScript):**

```gdscript
# landmark.gd — registers itself; the map/compass UI and analytics use the registry.
class_name Landmark extends Node3D
@export var landmark_name := "Four Shovels"
@export var reward_scene: PackedScene
static var all: Array[Landmark] = []

func _ready() -> void:
	all.append(self)
	if reward_scene:
		var r := reward_scene.instantiate()
		add_child(r)
		r.position = Vector3(0, 0.5, 1.0)

func _exit_tree() -> void:
	all.erase(self)

static func nearest(pos: Vector3) -> Landmark:
	var best: Landmark = null
	var best_d := INF
	for l in all:
		var d := pos.distance_squared_to(l.global_position)
		if d < best_d:
			best_d = d
			best = l
	return best
# Playtest log: every 10 s record nearest(player).landmark_name to see where people get lost.
```

**Roblox (Luau):**

```lua
-- Server: landmarks tagged "Landmark" each get a pickup and are logged as orientation points.
local CollectionService = game:GetService("CollectionService")
local pickupTemplate = game.ServerStorage.DicePickup

for _, lm in CollectionService:GetTagged("Landmark") do
	local p = pickupTemplate:Clone()
	p:PivotTo(lm:GetPivot() * CFrame.new(0, 2, 3))
	p.Parent = lm
end

local function nearestLandmark(pos: Vector3): string?
	local best, bestD = nil, math.huge
	for _, lm in CollectionService:GetTagged("Landmark") do
		local d = (lm:GetPivot().Position - pos).Magnitude
		if d < bestD then best, bestD = lm.Name, d end
	end
	return best
end

-- every 10 seconds log where each player is relative to landmarks
task.spawn(function()
	while true do
		task.wait(10)
		for _, plr in game.Players:GetPlayers() do
			local root = plr.Character and plr.Character:FindFirstChild("HumanoidRootPart")
			if root then print(plr.Name, "near", nearestLandmark(root.Position)) end
		end
	end
end)
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

public sealed record Landmark(string Name, Vector3 Position);

public sealed class LandmarkRegistry
{
    readonly List<Landmark> _all = new();
    public void Add(Landmark l)
    {
        if (_all.Any(x => x.Name == l.Name)) throw new System.InvalidOperationException($"Landmark '{l.Name}' used twice; landmarks must be unique");
        _all.Add(l);
    }
    public Landmark Nearest(Vector3 p) => _all.OrderBy(l => Vector3.DistanceSquared(l.Position, p)).FirstOrDefault();
}
```

### Choosing structure: level select vs Metroidvania, the lock-and-key flowchart, set pieces and secrets

**The tip:** After three years he changed Isidora's Edge from Mega Man-style level select to a Metroidvania. He had started small and linear to finish solo within a year. Then he took a job, brought on an artist, and scope grew without anyone reconsidering the genre. **Periodically re-examine early decisions after the scope changes.** His reasons: exploration lets his years of world-building (15 years as a D&D dungeon master) live in the levels instead of shallow references. Complex enemies fit better when players choose when to engage and can sometimes fly over them, while linear levels needed inelegant restrictions. His favourite parts, secrets and branching paths, felt out of place in linear levels. And level select made boss difficulty impossible to tune, because the plague doctor could be the first boss or the last. After switching he felt revitalised. The process: rewrite the story for exploration and discovery, draw a **lock-and-key flowchart** (bosses, story beats, and abilities that open areas, split into early, mid and late game plus finale while staying open), sketch the map on paper from the existing lore regions, then build the map tool. From his first design guide: memorable **set pieces** (Castlevania's clock tower, the library, Mega Man 11's inflatable frog) beat forgettable hallways, and **secrets** (hidden armor pieces, lore players piece together) beat esoteric ones like holding up in a hole for 20 seconds. In a jam game he hid collectibles off the main path, with extra ones that only exist on the second playthrough, to refresh repeated levels.

**How to set it up:**

1. Write each region, each gate (what blocks progress) and each key (ability or item that opens it) as data. Draw it as a graph.
2. Validate it: from the start, with the keys reachable so far, can every key and the ending be reached? Do any keys go unused?
3. Place at least one set piece per region and secrets behind optional uses of abilities.

**Godot (GDScript):**

```gdscript
# lock_and_key.gd — validate progression: every area reachable, no soft-locks.
extends Node
# areas: {name: {"requires": [ability...], "grants": [ability...]}}
var areas := {
	"village": {"requires": [], "grants": []},
	"forest": {"requires": [], "grants": ["wall_climb"]},
	"cliffs": {"requires": ["wall_climb"], "grants": ["dash"]},
	"tundra": {"requires": ["dash"], "grants": ["double_jump"]},
	"sky": {"requires": ["double_jump", "dash"], "grants": []},
}

func validate() -> void:
	var have := {}
	var reached := {}
	var changed := true
	while changed:
		changed = false
		for a in areas:
			if reached.has(a):
				continue
			if areas[a].requires.all(func(r): return have.has(r)):
				reached[a] = true
				for g in areas[a].grants: have[g] = true
				changed = true
	for a in areas:
		if not reached.has(a):
			push_error("Unreachable area: %s" % a)
	print("Reachable: ", reached.keys(), " abilities: ", have.keys())
```

**Roblox (Luau):**

```lua
-- ModuleScript LockAndKey: run in Studio to validate progression data.
local AREAS = {
	village = { requires = {}, grants = {} },
	forest = { requires = {}, grants = { "wallClimb" } },
	cliffs = { requires = { "wallClimb" }, grants = { "dash" } },
	tundra = { requires = { "dash" }, grants = { "doubleJump" } },
	sky = { requires = { "doubleJump", "dash" }, grants = {} },
}

local have, reached, changed = {}, {}, true
while changed do
	changed = false
	for name, a in AREAS do
		if not reached[name] then
			local ok = true
			for _, r in a.requires do if not have[r] then ok = false break end end
			if ok then
				reached[name] = true
				for _, g in a.grants do have[g] = true end
				changed = true
			end
		end
	end
end
for name in AREAS do if not reached[name] then warn("Unreachable:", name) end end
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Linq;

public sealed record Area(string Name, string[] Requires, string[] Grants);

public static class LockAndKey
{
    public static (HashSet<string> reached, HashSet<string> abilities) Simulate(IEnumerable<Area> areas)
    {
        var list = areas.ToList();
        var have = new HashSet<string>(); var reached = new HashSet<string>();
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (var a in list.Where(a => !reached.Contains(a.Name) && a.Requires.All(have.Contains)))
            {
                reached.Add(a.Name); foreach (var g in a.Grants) have.Add(g); changed = true;
            }
        }
        return (reached, have);
    }
    // Any Area not in 'reached' is a soft-lock; any granted ability never required is a key with no lock.
}
```

### Level hazards with a warning beat: plague pits, crumbling platforms, grasping roots, laser lanterns

**The tip:** The Corrupted Forest got four or five unique mechanics. **Plague pits** are a liquid with fluid surface dynamics and bubbles. They slow you slightly and only deal damage over time after you've stayed in them for a few seconds, so hopping through is fine but getting knocked in hurts. **Collapsing platforms** pair naturally with pits over them (they need a regrow animation). **Grasping roots** pop out of the ground, wiggle for a moment as a warning, then grab, and you mash to escape (or hold, for accessibility). If you're busy with other threats you get caught, which lets him control where players can stand. **Laser lanterns** reuse a boss attack as a level hazard: lanterns linked by waypoints fire beams between each other, drawn in fun shapes. A debugging note: an earlier bug came from computing the pit width at compile time from default values instead of at runtime from the inspector, so compute derived sizes in `_ready()`.

**How to set it up:**

1. Plague pit: an Area2D. On enter, start `time_inside`. Above the threshold, tick damage every 0.5 s and apply a mild slow while inside.
2. Collapsing platform: on body enter, shake 0.4 s, disable collision and hide, regrow after 2 s (only when nobody is overlapping).
3. Grasping root: proximity → `emerge` (0.6 s wiggle tell) → `grab` if the player is still inside → lock movement until `escape_progress` reaches 1 (+0.15 per press or +0.6 per second held).

**Godot (GDScript):**

```gdscript
# plague_pit.gd
extends Area2D
@export var grace := 1.5
@export var tick := 0.5
@export var damage := 1
@export var slow := 0.25
var inside := {}     # body -> time

func _ready() -> void:
	body_entered.connect(_on_enter)
	body_exited.connect(_on_exit)

func _on_enter(b: Node2D) -> void:
	if b.is_in_group("player"):
		inside[b] = 0.0
		b.status.apply(&"pit", slow, 999.0)

func _on_exit(b: Node2D) -> void:
	inside.erase(b)
	if b.is_in_group("player"):
		b.status.effects.erase(&"pit")

func _physics_process(delta: float) -> void:
	for b in inside:
		var before: float = inside[b]
		inside[b] = before + delta
		if inside[b] > grace and floor((inside[b] - grace) / tick) > floor((before - grace) / tick):
			b.take_damage(damage)

# grasping_root.gd
extends Area2D
enum S { HIDDEN, EMERGE, GRAB, RETRACT }
var s := S.HIDDEN
var t := 0.0
var victim: Node2D
var escape := 0.0

func _physics_process(delta: float) -> void:
	t -= delta
	match s:
		S.HIDDEN:
			for b in get_overlapping_bodies():
				if b.is_in_group("player"):
					s = S.EMERGE
					t = 0.6
					$Anim.play("wiggle")      # the warning beat
		S.EMERGE:
			if t <= 0.0:
				var caught := get_overlapping_bodies().filter(func(b): return b.is_in_group("player"))
				if caught.is_empty():
					s = S.RETRACT
					t = 1.0
				else:
					victim = caught[0]
					victim.locked = true
					escape = 0.0
					s = S.GRAB
					$Anim.play("grab")
		S.GRAB:
			if Input.is_action_just_pressed("attack"): escape += 0.15
			if Input.is_action_pressed("attack"): escape += 0.6 * delta     # hold works too
			if escape >= 1.0:
				victim.locked = false
				s = S.RETRACT
				t = 1.5
		S.RETRACT:
			if t <= 0.0: s = S.HIDDEN
```

**Roblox (Luau):**

```lua
-- Server: collapsing platforms tagged "Crumble".
local CollectionService = game:GetService("CollectionService")

for _, part in CollectionService:GetTagged("Crumble") do
	local busy = false
	part.Touched:Connect(function(hit)
		if busy or not hit.Parent:FindFirstChildOfClass("Humanoid") then return end
		busy = true
		local base = part.CFrame
		for i = 1, 8 do                                   -- 0.4 s shake tell
			part.CFrame = base * CFrame.new(math.random() * 0.2 - 0.1, 0, 0)
			task.wait(0.05)
		end
		part.CFrame = base
		part.CanCollide = false; part.Transparency = 1
		task.wait(2)
		-- regrow only when nothing is standing in the space
		while #workspace:GetPartsInPart(part) > 0 do task.wait(0.2) end
		part.CanCollide = true; part.Transparency = 0
		busy = false
	end)
end

-- Plague pit: damage only after a grace period inside
for _, pit in CollectionService:GetTagged("PlaguePit") do
	local inside = {}
	pit.Touched:Connect(function(h) local hum = h.Parent:FindFirstChildOfClass("Humanoid") if hum and not inside[hum] then inside[hum] = os.clock() end end)
	pit.TouchEnded:Connect(function(h) local hum = h.Parent:FindFirstChildOfClass("Humanoid") if hum then inside[hum] = nil end end)
	task.spawn(function()
		while true do
			task.wait(0.5)
			for hum, t0 in inside do if os.clock() - t0 > 1.5 then hum:TakeDamage(5) end end
		end
	end)
end
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class GraspingRoot
{
    enum S { Hidden, Emerge, Grab, Retract }
    S _s = S.Hidden; float _t, _escape;
    public float TellTime = 0.6f, PressValue = 0.15f, HoldRate = 0.6f;
    public bool PlayerLocked => _s == S.Grab;

    public void Tick(float dt, bool playerInside, bool attackPressed, bool attackHeld)
    {
        _t -= dt;
        switch (_s)
        {
            case S.Hidden: if (playerInside) { _s = S.Emerge; _t = TellTime; } break;      // wiggle = warning
            case S.Emerge: if (_t <= 0) { _s = playerInside ? S.Grab : S.Retract; _t = 1f; _escape = 0; } break;
            case S.Grab:
                if (attackPressed) _escape += PressValue;
                if (attackHeld) _escape += HoldRate * dt;                                    // accessibility
                if (_escape >= 1f) { _s = S.Retract; _t = 1.5f; }
                break;
            case S.Retract: if (_t <= 0) _s = S.Hidden; break;
        }
    }
}

public sealed class PlaguePit
{
    public float Grace = 1.5f, TickTime = 0.5f; float _inside;
    // Returns damage ticks to apply this frame.
    public int Tick(float dt, bool playerInside)
    {
        if (!playerInside) { _inside = 0; return 0; }
        float before = _inside; _inside += dt;
        if (_inside <= Grace) return 0;
        return (int)MathF.Floor((_inside - Grace) / TickTime) - (int)MathF.Floor(MathF.Max(0, before - Grace) / TickTime);
    }
}
```

## Pixel art, animation, colour, lighting and shaders

### Sprite sizes: powers of two, canvas size and detail vs time

Three Shorts cover picking sizes:

- **Pixel Art Requirements?** 16 × 16 and 32 × 32 exist because of old data packing. An NES sprite was 8 × 8 at 2 bits per pixel (4 colours) = 16 bytes, and four of them made 16 × 16. Those limits are gone, so any size (36 × 40) is fine.
- **How to pick pixel sizes?** Pixel art can't be scaled, so the canvas size *is* the in-game size. Pick it relative to your main character. A 60 × 100 vase came out twice the size he wanted; Isidora is 50 px tall, so a vase near her height needs a canvas around 50 px tall.
- **What makes pixel art "good"?** Bigger sprites allow more detail but cost far more to animate: 16 × 16 is 256 pixels, 64 × 64 is 4,096 (16× as many). One Isidora's Edge enemy's hand alone is 16 × 16. 32 × 32 is popular because it balances detail and animation time.

**How to set it up:** decide your character's height in pixels first, write a scale sheet ("door = 1.3× player, chest = 0.5×"), and size every canvas from it.

### Resolution! / UI/UX and Resolution!: 640 × 360 and a separate UI layer

**The tip:** Render pixel art at a small resolution and scale it up, but only by whole numbers (2×, 3×), never 2.4×. 480 × 270 is a clean 4× on 1080p but 5.33× on 1440p. **640 × 360** divides evenly into 720p, 1080p, 1440p and 4K (as does 320 × 180), so Isidora's Edge uses it. But text rendered at 640 × 360 and upscaled is blurry. Fix: two viewports, the pixel-art game at 640 × 360 scaled up, and the UI on top at native resolution, so you get HD UI over pixel-perfect gameplay.

**Godot (GDScript):** set Display > Window > Viewport 640 × 360, Stretch Mode `viewport`, Scale Mode `integer`. For HD UI, put the game in a `SubViewport`:

```gdscript
# main.tscn: Main (Control) -> SubViewportContainer (stretch = true, stretch_shrink = 1) -> SubViewport(640x360) -> Game
#                          -> UI (CanvasLayer at native resolution)
# Project: Stretch Mode = "canvas_items" so the UI is crisp, while the SubViewport keeps the game at 640x360.
func _ready() -> void:
	var sv: SubViewport = $SubViewportContainer/SubViewport
	sv.size = Vector2i(640, 360)
	sv.canvas_item_default_texture_filter = Viewport.DEFAULT_CANVAS_ITEM_TEXTURE_FILTER_NEAREST
	get_tree().root.size_changed.connect(_fit)
	_fit()
func _fit() -> void:
	var win := get_tree().root.size
	var s := maxi(1, mini(win.x / 640, win.y / 360))        # integer scale only
	$SubViewportContainer.scale = Vector2(s, s)
	$SubViewportContainer.position = (Vector2(win) - Vector2(640, 360) * s) / 2.0
```

**Roblox:** the 3D view always renders at screen resolution. For a pixel-art look, use pixel textures with `ResampleMode = Pixelated` on `ImageLabel`s/`Decal`s, and keep UI built from `ScreenGui`s, which are always crisp.

**C# (Relic Engine):**

```csharp
// Render the world into a 640x360 framebuffer, blit it up with an integer scale, then draw UI at native res.
const int GameW = 640, GameH = 360;
void RenderFrame(int winW, int winH)
{
    gameTarget.Bind(); DrawWorld();                            // nearest-filtered 640x360 color texture
    int scale = Math.Max(1, Math.Min(winW / GameW, winH / GameH));
    int w = GameW * scale, h = GameH * scale;
    BindBackbuffer(winW, winH);
    Blit(gameTarget.Texture, x: (winW - w) / 2, y: (winH - h) / 2, w, h, nearest: true);
    DrawUi(winW, winH);                                          // fonts at native resolution
}
```

### Oops, mixels! / Pixels vs Texels!

**The tip:** **Mixels** are pixels of different sizes on screen at once, for example a boss scaled up 2× in engine next to a 1× Isidora and background. It almost always looks bad. Don't scale pixel art in engine: scale it in your art program and clean it up so pixel size stays consistent. Related: pixels on a texture are really **texels**. When rotating a sprite you choose **pixel-perfect** (snapped to the 640 × 360 grid; shapes like a 3 × 3 eye change at each angle, which looks crunchy and retro) or **texel-perfect** (keeps the sprite's shapes but leaves the grid). There's no right answer; pick the look you like.

**Godot:** pixel-perfect = render in a 640 × 360 `SubViewport` (rotation happens at low resolution). Texel-perfect = render at native resolution with nearest filtering and `snap_2d_transforms_to_pixel` off. **Roblox / Relic:** the same choice is low-res render target (pixel-perfect) versus full-res with nearest filtering (texel-perfect).

### Pixel Art Roughness? (jaggies) and doubles

**The tip:** For straight lines, every pixel "step" must be the same length (1, 2, 3...). For curves, step lengths should increase or decrease steadily. Breaking those rules makes **jaggies**, which look rough. Jaggies aren't mistakes but tools: the top of Isidora's ponytail is deliberately jaggy to feel spiky. **Doubles** are stray pixels where a line pixel has three neighbours instead of one or two, making the line look thicker in spots. Delete them, or turn on Aseprite's brush "Pixel-perfect" option to avoid them. Use doubles deliberately where you want thickness, like the back of Mega Man X's helmet.

**How to set it up:** after drawing a line, check step lengths left to right; for curves, write the steps down (1, 1, 2, 3...) and fix any that break the pattern. Highlight pixels with three neighbours and decide whether each is a double.

### The Key to Colors! Hue shifting

**The tip:** Shades that only change brightness look washed out. For highlights, shift the hue toward the light's colour (usually yellow for sunlight) and lower saturation. For shadows, shift the hue away from the light (toward purple) and raise saturation. Use four shades per material: base, highlight, shadow and deep shadow.

**Godot (GDScript):** a palette helper for tools or runtime recolours.

```gdscript
func hue_shifted_ramp(base: Color, steps := 2, hue_step := 0.04, val_step := 0.15, sat_step := 0.1) -> Array[Color]:
	var ramp: Array[Color] = []
	for i in range(-steps, steps + 1):          # -2 deep shadow ... +2 highlight
		var h := wrapf(base.h - i * hue_step, 0.0, 1.0)  # toward yellow (~0.15) when lighter, away when darker; flip the sign if your base sits on the other side of yellow
		var s := clampf(base.s - i * sat_step, 0.0, 1.0)
		var v := clampf(base.v + i * val_step, 0.0, 1.0)
		ramp.append(Color.from_hsv(h, s, v))
	return ramp
```

**Roblox (Luau):**

```lua
local function hueShiftedRamp(base: Color3, steps: number): { Color3 }
	local h, s, v = base:ToHSV()
	local ramp = {}
	for i = -steps, steps do
		table.insert(ramp, Color3.fromHSV((h - i * 0.04) % 1, math.clamp(s - i * 0.1, 0, 1), math.clamp(v + i * 0.15, 0, 1)))
	end
	return ramp
end
```

**C# (Relic Engine):**

```csharp
static IEnumerable<Vector3> HueShiftedRamp(float h, float s, float v, int steps = 2)
{
    for (int i = -steps; i <= steps; i++)
        yield return HsvToRgb((h - i * 0.04f + 1f) % 1f, Math.Clamp(s - i * 0.1f, 0, 1), Math.Clamp(v + i * 0.15f, 0, 1));
}
static Vector3 HsvToRgb(float h, float s, float v)
{
    float c = v * s, x = c * (1 - MathF.Abs(h * 6 % 2 - 1)), m = v - c;
    var (r, g, b) = (int)(h * 6) switch { 0 => (c, x, 0f), 1 => (x, c, 0f), 2 => (0f, c, x), 3 => (0f, x, c), 4 => (x, 0f, c), _ => (c, 0f, x) };
    return new Vector3(r + m, g + m, b + m);
}
```

### How do colors work? Limited palettes

**The tip:** Two versions of Tetri: one with 9 body and 7 leaf colours looks muddy and pseudo-3D; one with 4 colours each (base, highlight, shadow, deep shadow) looks cleaner, with more retro charm. Add a colour only when it's really needed. Limited palettes are also far easier to animate; adding the extra shading to one idle frame took him an hour.

**How to set it up:** in Aseprite, lock a palette per character (4 colours per material plus outline), and use Indexed colour mode so you can't drift.

### SUB-PIXEL ANIMATION

**The tip:** You can suggest motion smaller than a pixel by animating the colours and anti-aliasing along the edge instead of moving the outline. In Metal Slug, Eri Kasamoto's idle breathing moves her shoulder entirely through colour changes; in a black-and-white version, the outline doesn't move at all.

**How to set it up:** keep the silhouette fixed, and on alternate frames shift where the mid-tone and highlight pixels sit along the edge, so they "slide" by a fraction of a pixel. Use it for breathing, cloth and subtle idle motion.

### Easier Animations! Blockouts

**The tip:** Drawing a detailed animation frame by frame means eyeballing poses and then cleaning up details each frame, which makes fixing bad motion a huge hassle. Instead, make a **blockout**: colour each body part a flat, distinct colour (pink arm, dark purple legs, light green head) with no detail. Animate those blobs, test the motion in-game, fix it cheaply, and only then add detail to each pose.

**How to set it up:** in Aseprite, duplicate the sprite and fill each part with one colour on its own layer; animate the layers; export and drop it into the game with real timings and hitboxes; once approved, draw detail over each blockout frame on a new layer.

### A Fundamental Key to Animating! Smear frames

**The tip:** The plague doctor's scythe jumped from above her head to below her in one frame, which was jarring and made the hitbox unclear. A **smear frame** stretches or exaggerates the moving thing for a frame (a huge blade, a circular blur while spinning it during the wind-up) to sell the motion.

**How to set it up:** in the fastest frame of a swing, draw the weapon as an arc covering its whole path, and match the attack hitbox to that arc for that frame.

### A super easy animation trick! Transitions and squash & stretch

**The tip:** Isidora's movement looks smooth thanks to tiny 1–2-frame transition animations (dash → run is 1 frame, jump → fall is 2, plus a landing frame). For more impact on landing, add **squash and stretch**: scale the sprite flatter on landing and taller when jumping. In-engine scaling of pixel art needs care: pixel-perfect scaling distorts details, while texel scaling squashes them smoothly. He prefers texel scaling for subtle squash.

**Godot (GDScript):**

```gdscript
func on_landed(fall_speed: float) -> void:
	var amount := clampf(fall_speed / 600.0, 0.1, 0.35)
	$Sprite2D.scale = Vector2(1.0 + amount, 1.0 - amount)         # squash
	var t := create_tween().set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	t.tween_property($Sprite2D, "scale", Vector2.ONE, 0.18)
func on_jump() -> void:
	$Sprite2D.scale = Vector2(0.85, 1.15)                          # stretch
	create_tween().tween_property($Sprite2D, "scale", Vector2.ONE, 0.15)
# Keep the sprite's origin at its feet so it squashes into the ground, not around its middle.
```

**Roblox (Luau):**

```lua
local TweenService = game:GetService("TweenService")
local function squash(model: Model, amount: number)
	local base = model:GetScale()
	-- Model:ScaleTo is uniform; for squash on a character, scale a visual MeshPart instead:
	local mesh = model:FindFirstChild("Body") :: MeshPart
	local size = mesh.Size
	mesh.Size = Vector3.new(size.X * (1 + amount), size.Y * (1 - amount), size.Z * (1 + amount))
	TweenService:Create(mesh, TweenInfo.new(0.18, Enum.EasingStyle.Back), { Size = size }):Play()
end
```

**C# (Relic Engine):**

```csharp
Vector2 squash = Vector2.One;
public void OnLanded(float fallSpeed) { float a = Math.Clamp(fallSpeed / 20f, 0.1f, 0.35f); squash = new(1 + a, 1 - a); }
public void OnJump() => squash = new(0.85f, 1.15f);
public void Update(float dt) => squash = Vector2.Lerp(squash, Vector2.One, 1f - MathF.Exp(-14f * dt));
// Model matrix: Matrix4x4.CreateScale(squash.X, squash.Y, squash.X) * rotation * translation (pivot at the feet).
```

### Shaders! A hit flash in a few lines

**The tip:** Game logic runs on the CPU; **shaders** run on the GPU. Vertex shaders run per vertex, fragment shaders per pixel, light shaders compute lighting, and compute shaders do heavy number-crunching without drawing. A fragment shader that turns every non-transparent pixel white, switched on briefly when Isidora is hit, gives a flash effect for almost no effort.

**Godot (shader):**

```glsl
shader_type canvas_item;
uniform float flash : hint_range(0.0, 1.0) = 0.0;
void fragment() {
	vec4 c = texture(TEXTURE, UV);
	COLOR = vec4(mix(c.rgb, vec3(1.0), flash), c.a);   // alpha untouched, so transparent pixels stay clear
}
// GDScript: material.set_shader_parameter("flash", 1.0); then back to 0.0 after 0.08 s
```

**Roblox (Luau):** no custom shaders; use a `Highlight`.

```lua
local function flash(model: Model, seconds: number)
	local h = Instance.new("Highlight")
	h.FillColor, h.FillTransparency, h.OutlineTransparency = Color3.new(1, 1, 1), 0, 1
	h.DepthMode = Enum.HighlightDepthMode.Occluded
	h.Parent = model
	game:GetService("Debris"):AddItem(h, seconds)
end
```

**C# (Relic Engine):** the same GLSL in your sprite/mesh shader; set `uFlash` per draw.

```glsl
uniform sampler2D uTex; uniform float uFlash; in vec2 vUv; out vec4 color;
void main() { vec4 c = texture(uTex, vUv); color = vec4(mix(c.rgb, vec3(1.0), uFlash), c.a); }
```

### Palette Swaps! Recolour enemies with a shader

**The tip:** Two identical birdmen on screen are hard to tell apart. A **palette swap** recolours an enemy (emerald suit → ruby suit). Rather than repainting every frame and shipping extra sprite files, a shader takes an *in palette* (the original colours) and an *out palette*, finds each pixel's colour in the first and outputs the matching colour from the second.

**Godot (shader):**

```glsl
shader_type canvas_item;
uniform sampler2D palette_in : filter_nearest;    // 1 x N strip of original colours
uniform sampler2D palette_out : filter_nearest;   // 1 x N strip of replacement colours
uniform int count = 8;
void fragment() {
	vec4 c = texture(TEXTURE, UV);
	COLOR = c;
	for (int i = 0; i < count; i++) {
		vec2 uv = vec2((float(i) + 0.5) / float(count), 0.5);
		if (distance(c.rgb, texture(palette_in, uv).rgb) < 0.01) {
			COLOR = vec4(texture(palette_out, uv).rgb, c.a);
		}
	}
}
```

**Roblox (Luau):** no shaders, so split the sprite into a layer per recolourable part and tint each with `ImageColor3` (2D), or set `Color` on separate parts (3D).

```lua
local Palettes = { Emerald = { Suit = Color3.fromRGB(40, 160, 90) }, Ruby = { Suit = Color3.fromRGB(190, 30, 50) } }
local function applyPalette(enemy: Model, name: string)
	for part, color in Palettes[name] do
		for _, p in enemy:GetDescendants() do
			if p:IsA("BasePart") and p:GetAttribute("PaletteSlot") == part then p.Color = color end
		end
	end
end
```

**C# (Relic Engine):** the same lookup in GLSL, with the palettes passed as uniform arrays.

```glsl
uniform sampler2D uTex; uniform vec3 uIn[8]; uniform vec3 uOut[8]; in vec2 vUv; out vec4 color;
void main() {
    vec4 c = texture(uTex, vUv); color = c;
    for (int i = 0; i < 8; i++) if (distance(c.rgb, uIn[i]) < 0.01) color = vec4(uOut[i], c.a);
}
```

### How does light work? Normal maps for 2D sprites

**The tip:** Lamps on a flat sprite just tint it, which the eye reads as wrong. A **normal map** is a texture whose colours encode which way each pixel faces (green = up, pink = right, blue = left in his example). With one, light from the right brightens right-facing pixels and so on, so lighting feels 3D.

**Godot:** give the `Sprite2D` a `CanvasTexture` with Diffuse = your sprite and Normal Map = the generated normal sheet, then add `PointLight2D`s. Tools such as Laigter or SpriteIlluminator generate normal maps from sprites.

**Roblox:** 2D UI has no lighting. For 3D, a `SurfaceAppearance` takes a `NormalMap`.

**C# (Relic Engine):**

```glsl
// Fragment shader for lit sprites. uNormal is the normal-map texture (rgb in 0..1 -> -1..1).
uniform sampler2D uTex, uNormal; uniform vec3 uLightPos; uniform vec3 uLightColor; uniform vec3 uAmbient;
in vec2 vUv; in vec3 vWorldPos; out vec4 color;
void main() {
    vec4 albedo = texture(uTex, vUv);
    vec3 n = normalize(texture(uNormal, vUv).rgb * 2.0 - 1.0);
    vec3 l = normalize(uLightPos - vWorldPos);
    float diff = max(dot(n, l), 0.0);
    color = vec4(albedo.rgb * (uAmbient + uLightColor * diff), albedo.a);
}
```

### More Fancy Lighting Tricks! Ambient light and SSAO

**The tip:** In a dark subway with light coming through ceiling holes, simulating every bounce is too expensive. **Ambient light** lights everything evenly for free. But real bounced light is darker where lots of geometry crowds together, so **screen-space ambient occlusion (SSAO)** darkens each point based on how much is nearby. It's cheap and looks good.

**Godot (GDScript):**

```gdscript
var env: Environment = $WorldEnvironment.environment
env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
env.ambient_light_color = Color(0.35, 0.38, 0.45)
env.ambient_light_energy = 0.6
env.ssao_enabled = true
env.ssao_radius = 1.0
env.ssao_intensity = 2.0
```

**Roblox (Luau):** ambient is two Lighting properties; Future/ShadowMap lighting handle occlusion-like darkening automatically.

```lua
local Lighting = game:GetService("Lighting")
Lighting.Ambient = Color3.fromRGB(70, 75, 90)         -- indoor ambient
Lighting.OutdoorAmbient = Color3.fromRGB(110, 115, 130)
```

**C# (Relic Engine):** start with a constant ambient term, then add SSAO as a post-pass.

```glsl
// SSAO pass (simplified): sample the depth buffer around each pixel; occluded samples darken it.
uniform sampler2D uDepth, uNormal; uniform vec3 uKernel[16]; uniform mat4 uProj; uniform float uRadius;
in vec2 vUv; out float ao;
void main() {
    vec3 p = ViewPosFromDepth(vUv), n = texture(uNormal, vUv).xyz * 2.0 - 1.0;
    float occ = 0.0;
    for (int i = 0; i < 16; i++) {
        vec3 s = p + (dot(uKernel[i], n) < 0.0 ? -uKernel[i] : uKernel[i]) * uRadius;  // hemisphere
        vec4 q = uProj * vec4(s, 1.0); vec2 suv = q.xy / q.w * 0.5 + 0.5;
        float sceneZ = ViewPosFromDepth(suv).z;
        occ += (sceneZ >= s.z + 0.02 ? 1.0 : 0.0) * smoothstep(0.0, 1.0, uRadius / abs(p.z - sceneZ));
    }
    ao = 1.0 - occ / 16.0;     // blur, then multiply into the ambient term
}
```

### What are UVs, really?

**The tip:** X, Y, Z place a model in space (and W is used for rotation). To wrap a 2D image (texture) around a 3D model, each vertex also gets a point on the image: its texture coordinate. The letters U and V were next, so they're **UVs**, and laying the 3D surface flat onto the image is called **unwrapping**.

**How to set it up:** unwrap in Blender (Smart UV Project for quick results, or mark seams for clean ones), keep texel density consistent between parts, and export with UVs. In Relic Engine, UVs are a vertex attribute (`Vector2 Uv`) passed to the fragment shader as `vUv`.

### Baking! Turn expensive VFX into a sprite sheet

**The tip:** Acid bubbles with a shimmering shader and particles tanked the frame rate when many were on screen, but he wanted lots of them for a pogo playtest. **Bake** them, just as lighting is pre-calculated into lightmaps: run the shader and particles ahead of time and record the result into a sprite sheet (a "flipbook"), then play it as a plain animated sprite. There's a small quality loss that's barely noticeable, and with pixel art basically invisible, and the screen can be full of bubbles at almost no cost.

**Godot (GDScript):** render the effect in a `SubViewport` and save each frame.

```gdscript
# bake_vfx.gd: run once in a tool scene. SubViewport (64x64, transparent_bg = true) contains the live effect.
@export var frames := 16
@export var fps := 12.0
func bake() -> void:
	var sv: SubViewport = $SubViewport
	var sheet := Image.create(64 * frames, 64, false, Image.FORMAT_RGBA8)
	for i in frames:
		await get_tree().create_timer(1.0 / fps).timeout
		await RenderingServer.frame_post_draw
		sheet.blit_rect(sv.get_texture().get_image(), Rect2i(0, 0, 64, 64), Vector2i(i * 64, 0))
	sheet.save_png("res://fx/acid_bubble_sheet.png")   # use as SpriteFrames / AnimatedSprite2D
```

**Roblox:** bake the effect in an external tool (Blender, Aseprite, EmberGen) to a grid texture, then play it with a `ParticleEmitter` using `FlipbookLayout = Grid4x4`, `FlipbookMode = Loop` and `FlipbookFramerate`, or animate an `ImageLabel`'s `ImageRectOffset` for UI.

**C# (Relic Engine):**

```csharp
public sealed class Flipbook
{
    public Texture Sheet = null!; public int Columns, Rows, Frames; public float Fps = 12f;
    public RectangleF FrameUv(float time)
    {
        int f = (int)(time * Fps) % Frames;
        float w = 1f / Columns, h = 1f / Rows;
        return new RectangleF(f % Columns * w, f / Columns * h, w, h);
    }
}
// Every bubble draws the same sheet with its own time offset; batch them into one instanced draw.
```

### Glow for pixel art: HDR colours, sampled from the low-res image

**The tip:** Kenneth wants a "modern pixel" look: pixel-perfect sprites plus modern effects (glow, fog, gradients, dynamic light). Ask your environment artist early which one you're doing, so concept art includes it. Godot's WorldEnvironment glow blacked out his multi-viewport canvas setup, so he wrote a screen-space glow shader. Any pixel whose colour goes **above 1.0** glows, so you make something glow by setting its modulate to, say, red 1.1. His attempts are instructive. Sampling the full 2K screen gave a 1-pixel halo. Sampling only in the four cardinal directions made a star shape (nice for night-sky stars, not for everything). A big sampling loop over every pixel crashed his whole computer. Over-sensitive thresholds gave "mega glow". The fix was to **sample the 640×360 viewport texture** (optionally downscaled for blur) instead of the 2K screen. The result was a subtle, tweakable glow at low cost.

**How to set it up:**

1. Enable HDR for 2D in the SubViewport (`use_hdr_2d = true`) so colours above 1.0 survive.
2. Apply a glow shader to the sprite that displays the low-res world texture: for each pixel, sum `max(sample - 1.0, 0)` over a small kernel (for example 9 taps in a circle) in low-res texel units, and add it back.
3. Mark glowing things with `modulate = Color(1.0, 1.2, 1.4)` or an emission texture.

**Godot (GDScript):**

```gdscript
# glow_display.gd — on the Sprite2D that shows the world SubViewport texture.
extends Sprite2D
@export var world_vp: SubViewport
@export var strength := 0.9
@export var radius_texels := 2.0

func _ready() -> void:
	world_vp.use_hdr_2d = true
	texture = world_vp.get_texture()
	var mat := ShaderMaterial.new()
	mat.shader = Shader.new()
	mat.shader.code = """
shader_type canvas_item;
uniform float strength = 0.9;
uniform float radius = 2.0;
void fragment() {
	vec2 px = TEXTURE_PIXEL_SIZE;            // one low-res texel
	vec4 base = texture(TEXTURE, UV);
	vec3 glow = vec3(0.0);
	for (int i = 0; i < 8; i++) {
		float a = float(i) * 0.785398;       // 8 directions
		for (float r = 1.0; r <= radius; r += 1.0) {
			vec3 s = texture(TEXTURE, UV + vec2(cos(a), sin(a)) * px * r).rgb;
			glow += max(s - vec3(1.0), vec3(0.0)) / r;
		}
	}
	COLOR = vec4(min(base.rgb, vec3(1.0)) + glow * strength / 8.0, base.a);
}
"""
	material = mat
	mat.set_shader_parameter("strength", strength)
	mat.set_shader_parameter("radius", radius_texels)

# make something glow: $Lantern.modulate = Color(1.3, 1.1, 0.6)
```

**Roblox (Luau):**

```lua
-- Roblox has built-in Bloom; pixel-art "glow" = Neon material / emissive parts + Bloom tuned subtle.
local Lighting = game:GetService("Lighting")
local bloom = Lighting:FindFirstChildOfClass("BloomEffect") or Instance.new("BloomEffect", Lighting)
bloom.Threshold = 0.95      -- only very bright things glow (like "colour > 1")
bloom.Intensity = 0.6
bloom.Size = 18             -- small, subtle halo

local function makeGlow(part: BasePart, color: Color3)
	part.Material = Enum.Material.Neon      -- Neon renders above normal brightness
	part.Color = color
	local light = Instance.new("PointLight")
	light.Color = color; light.Range = 8; light.Brightness = 1.2
	light.Parent = part
end

-- For 2D UI pixel art: put a blurred, additive copy of the glowing ImageLabel behind it.
local function uiGlow(img: ImageLabel)
	local g = img:Clone()
	g.ZIndex = img.ZIndex - 1
	g.ImageTransparency = 0.6
	g.Size = UDim2.new(img.Size.X.Scale, img.Size.X.Offset + 6, img.Size.Y.Scale, img.Size.Y.Offset + 6)
	g.Position = img.Position - UDim2.fromOffset(3, 3)
	g.Parent = img.Parent
end
return { makeGlow = makeGlow, uiGlow = uiGlow }
```

**C# (Relic Engine):**

```csharp
// HLSL-style post shader string for Relic's renderer + CPU reference for testing.
using System;
using System.Numerics;

public static class PixelGlow
{
    public const string Shader = @"
Texture2D src; SamplerState pointClamp;
cbuffer P { float2 texel; float strength; float radius; };
float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float4 b = src.Sample(pointClamp, uv);
    float3 g = 0;
    [unroll] for (int i = 0; i < 8; i++) {
        float a = i * 0.785398;
        for (float r = 1; r <= radius; r += 1) {
            float3 s = src.Sample(pointClamp, uv + float2(cos(a), sin(a)) * texel * r).rgb;
            g += max(s - 1.0, 0.0) / r;
        }
    }
    return float4(min(b.rgb, 1.0) + g * strength / 8.0, b.a);
}";

    // Use an HDR (R16G16B16A16_FLOAT) render target for the 640x360 world pass so values > 1 survive.
    public static Vector3 Emissive(Vector3 baseColor, float intensity) => baseColor * intensity; // >1 glows
}
```

### Normal-mapped sprites and a day-to-night cycle

**The tip:** A normal map is a second image that tells the renderer how each pixel faces, so 2D sprites react to light as if they had volume. He used **Laigter** to generate normal maps from his sprite sheets, with settings for bumpiness, softness and pixelation. Without normal maps, a point light just brightens the sprite. With them, light falls across the tree's leaves and lights Isidora's armour convincingly. In his layered camera, lights must be cloned into every viewport layer, which also let him fade the light's strength on background layers. A `CanvasModulate` darkens the whole scene for night, and tweening it from day to night while lanterns switch on looks great. Fog was a procedural-noise strip along the bottom of the screen. A Godot detail from his Q&A: an `AnimatedSprite2D` can't take a normal map from an imported `CompressedTexture2D`. Create a `CanvasTexture` resource instead (diffuse = sprite sheet, normal = normal sheet) and build the SpriteFrames from it. He usually uses `Sprite2D` + `AnimationPlayer`.

**How to set it up:**

1. Export your sprite sheet, run it through Laigter, and save `name_n.png` with the same layout.
2. Create a `CanvasTexture`: `diffuse_texture` = sheet, `normal_texture` = normal sheet. Use it on the `Sprite2D` (or in SpriteFrames).
3. Add `PointLight2D`s (and a `CanvasModulate` for the ambient level). For night, tween the modulate colour down and the lights' energy up.

**Godot (GDScript):**

```gdscript
# lit_sprite_setup.gd — builds a CanvasTexture so the sprite reacts to 2D lights.
extends Sprite2D
@export var diffuse: Texture2D
@export var normal: Texture2D

func _ready() -> void:
	var ct := CanvasTexture.new()
	ct.diffuse_texture = diffuse
	ct.normal_texture = normal
	ct.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	texture = ct

# day_night.gd — on a node with a CanvasModulate child and lanterns in group "lantern"
extends Node
@onready var mod: CanvasModulate = $CanvasModulate

func go_night(time := 3.0) -> void:
	var t := create_tween().set_parallel()
	t.tween_property(mod, "color", Color(0.25, 0.28, 0.45), time)
	for l in get_tree().get_nodes_in_group("lantern"):
		(l as PointLight2D).energy = 0.0
		t.tween_property(l, "energy", 1.4, time * 0.5).set_delay(time * 0.5)
```

**Roblox (Luau):**

```lua
-- 3D equivalent: SurfaceAppearance with NormalMap on MeshParts, plus a day/night tween.
local Lighting = game:GetService("Lighting")
local TweenService = game:GetService("TweenService")
local CollectionService = game:GetService("CollectionService")

local function goNight(duration: number)
	TweenService:Create(Lighting, TweenInfo.new(duration), {
		ClockTime = 20.5,
		Ambient = Color3.fromRGB(40, 45, 75),
		OutdoorAmbient = Color3.fromRGB(50, 55, 90),
		Brightness = 0.6,
	}):Play()
	task.delay(duration / 2, function()
		for _, lantern in CollectionService:GetTagged("Lantern") do
			local light = lantern:FindFirstChildOfClass("PointLight")
			if light then
				light.Brightness = 0
				light.Enabled = true
				TweenService:Create(light, TweenInfo.new(duration / 2), { Brightness = 1.5 }):Play()
			end
		end
	end)
end

-- Normal maps: MeshPart > SurfaceAppearance (ColorMap = sprite, NormalMap = Laigter output).
return goNight
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class LitSprite { public int DiffuseTexture, NormalTexture; }   // bound to slots 0 and 1

public sealed class DayNight
{
    public Vector3 DayAmbient = new(1, 1, 1), NightAmbient = new(0.25f, 0.28f, 0.45f);
    public float LanternMax = 1.4f;
    float _t, _duration = 3f; bool _toNight;

    public void GoNight(float duration) { _duration = duration; _t = 0; _toNight = true; }

    public (Vector3 ambient, float lanternEnergy) Tick(float dt)
    {
        if (!_toNight) return (DayAmbient, 0);
        _t = MathF.Min(_t + dt / _duration, 1);
        var amb = Vector3.Lerp(DayAmbient, NightAmbient, _t);
        float lantern = _t < 0.5f ? 0 : (_t - 0.5f) * 2 * LanternMax;   // lanterns come on in the second half
        return (amb, lantern);
    }
    // Sprite shader: light = ambient + sum(max(dot(normalFromMap, L), 0) * lightColor * atten)
}
```

### Animation tricks that make a character feel alive

**The tip:** **Two-frame transition animations** made the most surprising difference. Fall → run, dash → run, land → idle, idle → dash, slash → run and run → idle each take less than 0.2 s, and movement goes from robotic to smooth. A short jump → fall transition makes short hops (jump-cut) feel natural. **Idle variants:** the artist drew an idle with a foot fidget (Isidora is anxious) and a variant with scarf and hair blowing. Pick variants programmatically so the idle never feels stale. **Layered animation:** in the VimJam game he exported torso and legs as separate layers, so the player could attack while running or jumping without breaking the leg animation. A damage "wince" frame sells hits, and a death animation that pulls the character into her own scarf was a favourite. Compare old and new animations side by side to see the improvement, and to stay motivated.

**How to set it up:**

1. In the animator, map `(from_state, to_state)` pairs to optional transition clips, and play the transition before the target loop.
2. Idle: after each idle loop finishes, pick the next variant at random with weights (base idle 70%, fidget 20%, wind 10%), never the same rare variant twice in a row.
3. Layers: one `AnimatedSprite2D` for legs (driven by movement) and one for the torso (driven by attacks), with matching origins.

**Godot (GDScript):**

```gdscript
# player_animator.gd
extends AnimatedSprite2D
const TRANSITIONS := {
	[&"fall", &"run"]: &"fall_to_run",
	[&"dash", &"run"]: &"dash_to_run",
	[&"fall", &"idle"]: &"land",
	[&"run", &"idle"]: &"run_to_idle",
	[&"jump", &"fall"]: &"apex",
}
const IDLES := {&"idle": 0.7, &"idle_fidget": 0.2, &"idle_wind": 0.1}
var logical := &"idle"
var _queued := &""
var _last_idle := &"idle"

func _ready() -> void:
	animation_finished.connect(_on_finished)

func set_state(s: StringName) -> void:
	if s == logical:
		return
	var t: StringName = TRANSITIONS.get([logical, s], &"")
	logical = s
	if t != &"" and sprite_frames.has_animation(t):
		_queued = s
		play(t)
	else:
		play(_pick_idle() if s == &"idle" else s)

func _on_finished() -> void:
	if _queued != &"":
		var s := _queued
		_queued = &""
		play(_pick_idle() if s == &"idle" else s)
	elif logical == &"idle":
		play(_pick_idle())

func _pick_idle() -> StringName:
	var r := randf()
	for k in IDLES:
		r -= IDLES[k]
		if r <= 0.0:
			if k != &"idle" and k == _last_idle:
				return &"idle"
			_last_idle = k
			return k
	return &"idle"
```

**Roblox (Luau):**

```lua
-- LocalScript: transition clips between states + weighted idle variants (Animator tracks).
local animator = script.Parent:WaitForChild("Humanoid"):WaitForChild("Animator")
local anims = script:WaitForChild("Anims")         -- Animation objects named like the states
local tracks = {}
for _, a in anims:GetChildren() do tracks[a.Name] = animator:LoadAnimation(a) end

local TRANSITIONS = { ["fall>run"] = "fall_to_run", ["run>idle"] = "run_to_idle", ["fall>idle"] = "land" }
local IDLES = { { "idle", 0.7 }, { "idle_fidget", 0.2 }, { "idle_wind", 0.1 } }
local state, current = "idle", nil

local function play(name: string)
	if current then current:Stop(0.05) end
	current = tracks[name]
	if current then current:Play(0.05) end
end

local function pickIdle(): string
	local r = math.random()
	for _, v in IDLES do r -= v[2]; if r <= 0 then return v[1] end end
	return "idle"
end

local function setState(s: string)
	if s == state then return end
	local t = TRANSITIONS[state .. ">" .. s]
	state = s
	if t and tracks[t] then
		play(t)
		tracks[t].Stopped:Once(function() if state == s then play(if s == "idle" then pickIdle() else s) end end)
	else
		play(if s == "idle" then pickIdle() else s)
	end
end
return setState
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class SpriteAnimator
{
    readonly Dictionary<(string, string), string> _transitions = new()
    {
        [("fall", "run")] = "fall_to_run", [("dash", "run")] = "dash_to_run",
        [("fall", "idle")] = "land", [("run", "idle")] = "run_to_idle", [("jump", "fall")] = "apex",
    };
    readonly (string clip, float w)[] _idles = { ("idle", 0.7f), ("idle_fidget", 0.2f), ("idle_wind", 0.1f) };
    readonly Random _rng = new();
    string _logical = "idle", _queued;
    public string Playing { get; private set; } = "idle";

    public void SetState(string s)
    {
        if (s == _logical) return;
        if (_transitions.TryGetValue((_logical, s), out var t)) { _queued = s; Playing = t; }
        else Playing = s == "idle" ? PickIdle() : s;
        _logical = s;
    }

    public void OnClipFinished()
    {
        if (_queued != null) { Playing = _queued == "idle" ? PickIdle() : _queued; _queued = null; }
        else if (_logical == "idle") Playing = PickIdle();
    }

    string PickIdle()
    {
        float r = (float)_rng.NextDouble();
        foreach (var (clip, w) in _idles) { r -= w; if (r <= 0) return clip; }
        return "idle";
    }
}
```

### Designing (or redesigning) your main character

**The tip:** When a professional pixel artist joined, the first job was redesigning Isidora. His reasoning was the Mario 64 principle: running around in circles as the main character must be fun on its own, so the protagonist must look and animate great. The process: mockup poses at two sprite sizes. 32×32 is more retro and easier to animate. 48×48 is more expressive, but needs a higher game resolution (480×270 → 640×360) so the character doesn't fill the screen. Iterate pose, then hair (a unique pointed ponytail beats the generic ponytail seen "100 million times"), then outfit and palette in a grid of columns and colour rows. Judge the **silhouette**: the strongest silhouette reads from far away and makes animation clearer. Let the audience vote in comments, and pick the design where you think "that's her", not just "that's cool". Check that armor upgrades (scarf, torso, gloves, boots) still read on the design. To find the artist: follow pixel artists you love on Twitter and ask your first choice, and trust the artist's pushback. For resolution, 640×360 and 320×180 integer-scale to 1080p, 1440p and 4K. 480×270 fits 1080p and 4K but not 1440p (letterbox it). From jam reviews: avoid **mixels** (smooth, high-res elements next to chunky pixel art). Keep a consistent style, or make the UI deliberately HD. Presentation is part of design: even "ugly" art (Nubby's Number Factory) works when everything fits together.

**How to set it up:**

1. Pick the base resolution first. In Godot: Project Settings → Display → Window: viewport 640×360, stretch mode `viewport`, scale mode `integer`.
2. Sprite size: character height about 1/6–1/8 of the screen height for an action platformer (48 px on 360 = 1/7.5).
3. Silhouette test: fill each candidate solid black and compare them at 1× scale.

**Godot (GDScript):**

```gdscript
# Set up integer pixel scaling from code (or do it in Project Settings once).
func _ready() -> void:
	var w := get_window()
	w.content_scale_size = Vector2i(640, 360)
	w.content_scale_mode = Window.CONTENT_SCALE_MODE_VIEWPORT
	w.content_scale_aspect = Window.CONTENT_SCALE_ASPECT_KEEP
	w.content_scale_stretch = Window.CONTENT_SCALE_STRETCH_INTEGER
	get_viewport().canvas_item_default_texture_filter = Viewport.DEFAULT_CANVAS_ITEM_TEXTURE_FILTER_NEAREST

# Silhouette check tool: draw any sprite as solid black.
@tool
extends Sprite2D
@export var silhouette := false:
	set(v):
		silhouette = v
		modulate = Color(0, 0, 0) if v else Color.WHITE
```

**Roblox (Luau):**

```lua
-- 2D pixel UI: choose the biggest integer scale of a 640x360 canvas that fits the screen.
local cam = workspace.CurrentCamera
local canvas = script.Parent:WaitForChild("Canvas")   -- Frame sized 640x360 offset, AnchorPoint 0.5
local uiScale = canvas:FindFirstChildOfClass("UIScale") or Instance.new("UIScale", canvas)

local function rescale()
	local vp = cam.ViewportSize
	local s = math.max(1, math.floor(math.min(vp.X / 640, vp.Y / 360)))   -- 3 at 1080p, 4 at 1440p, 6 at 4K
	uiScale.Scale = s
	canvas.Position = UDim2.fromScale(0.5, 0.5)
end
cam:GetPropertyChangedSignal("ViewportSize"):Connect(rescale)
rescale()
-- ImageLabels: ResampleMode = Enum.ResamplerMode.Pixelated to keep pixels crisp.
```

**C# (Relic Engine):**

```csharp
using System;

public static class PixelResolution
{
    public const int BaseW = 640, BaseH = 360;

    // Largest integer scale that fits; letterbox the rest.
    public static (int scale, int offsetX, int offsetY) Fit(int windowW, int windowH)
    {
        int s = Math.Max(1, Math.Min(windowW / BaseW, windowH / BaseH));
        return (s, (windowW - BaseW * s) / 2, (windowH - BaseH * s) / 2);
    }

    // 640x360 -> 1920x1080 (x3), 2560x1440 (x4), 3840x2160 (x6): all exact.
    public static bool IsExact(int windowW, int windowH) => windowW % BaseW == 0 && windowH % BaseH == 0 && windowW / BaseW == windowH / BaseH;
}
```

### Environment art pipeline and environmental storytelling

**The tip:** His environment artist's pipeline was: rough concept (just shapes and colours), then **8 colour variants**, picked with the team (contrast, and how corrupted this part of the forest should look), then a polished tileset, then blockouts of assets, then polish rounds, then a mockup screen, then plug it into the game. Concepts done in **greyscale** let you judge shapes without getting lost in colour, and he picked the concept that suggested the best platforming. When a new artist joined, they asked for an **Environment Definition Document**: per level, every asset needed and details about it. He wrote one per region (Corrupted Forest, Quiet Tundra, Underwater Fairyland, Shadowed Sky). Feedback that a previous artist's style didn't match the sprites made him switch artists. Composition: big foreground overhangs and trees frame the play space and separate it from the parallax background (in Tethergeist, foreground moss with holes showing the background gave depth). **Environmental storytelling:** the Corrupted Forest starts lush, green and beautiful. Corruption increases through the level (purple vines, then a yellow, poisonous palette, more gnarled shapes, not just a palette swap). By halfway you're fully in the corrupted forest. Players *see* what was lost, which makes them care more than an intro text would.

**How to set it up:**

1. Give each room a `corruption` value from 0 to 1 (by position in the level).
2. Swap decoration sets by thresholds (healthy, sick, corrupted), and blend a palette or LUT shader by the value.
3. Write the environment doc as a table: area, mood, palette, tiles needed, props needed, one-off set pieces, and which mechanics live there.

**Godot (GDScript):**

```gdscript
# corruption_room.gd — on each room root
@tool
extends Node2D
@export_range(0.0, 1.0) var corruption := 0.0:
	set(v):
		corruption = v
		_apply()
@export var healthy_props: Node2D
@export var sick_props: Node2D
@export var corrupt_props: Node2D
@export var palette_material: ShaderMaterial   # shader mixes toward a corrupted palette by "amount"

func _ready() -> void:
	_apply()

func _apply() -> void:
	if not is_inside_tree():
		return
	if healthy_props: healthy_props.visible = corruption < 0.34
	if sick_props: sick_props.visible = corruption >= 0.34 and corruption < 0.67
	if corrupt_props: corrupt_props.visible = corruption >= 0.67
	if palette_material:
		palette_material.set_shader_parameter("amount", corruption)

# palette shader (canvas_item):
# uniform float amount; uniform vec3 corrupt_tint = vec3(0.75, 0.85, 0.35);
# void fragment(){ vec4 c = texture(TEXTURE, UV);
#   float l = dot(c.rgb, vec3(0.299,0.587,0.114));
#   COLOR = vec4(mix(c.rgb, l * corrupt_tint * 1.3, amount * 0.6), c.a); }
```

**Roblox (Luau):**

```lua
-- Server: set corruption per room Model; swap prop folders and tint parts/atmosphere.
local Lighting = game:GetService("Lighting")
local TweenService = game:GetService("TweenService")

local function applyCorruption(room: Model, amount: number)
	for _, name in { "Healthy", "Sick", "Corrupt" } do
		local f = room:FindFirstChild(name)
		if f then
			local show = (name == "Healthy" and amount < 0.34) or (name == "Sick" and amount >= 0.34 and amount < 0.67)
				or (name == "Corrupt" and amount >= 0.67)
			for _, p in f:GetDescendants() do
				if p:IsA("BasePart") then p.Transparency = if show then 0 else 1; p.CanCollide = show end
			end
		end
	end
end

-- Client: when entering a room, tween the color correction toward the corrupted mood.
local cc = Lighting:FindFirstChildOfClass("ColorCorrectionEffect") or Instance.new("ColorCorrectionEffect", Lighting)
local function enterRoomMood(amount: number)
	TweenService:Create(cc, TweenInfo.new(1.5), {
		TintColor = Color3.new(1, 1, 1):Lerp(Color3.fromRGB(200, 220, 120), amount),
		Saturation = -0.2 * amount,
	}):Play()
end
return { applyCorruption = applyCorruption, enterRoomMood = enterRoomMood }
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class CorruptionMood
{
    public Vector3 CorruptTint = new(0.75f, 0.85f, 0.35f);

    public static string PropSet(float corruption) => corruption < 0.34f ? "healthy" : corruption < 0.67f ? "sick" : "corrupt";

    // CPU version of the palette shift (same math in the sprite shader).
    public Vector3 Shade(Vector3 color, float amount)
    {
        float l = Vector3.Dot(color, new Vector3(0.299f, 0.587f, 0.114f));
        return Vector3.Lerp(color, l * CorruptTint * 1.3f, Math.Clamp(amount, 0, 1) * 0.6f);
    }

    // Corruption from progress through the level (0 at the entrance, 1 at the halfway point onward).
    public static float FromProgress(float t) => Math.Clamp(t / 0.5f, 0f, 1f);
}
```

### Endless variety from a few parts: modular, palette-swapped characters

**The tip:** In his hotel tower-defence jam game, customers were built from five parts: body (5 skin tones), hair, face, shirt and pants. Each part was palette-swapped into many colours, and a spawn picked one of each, so every customer looked unique. He also randomised each customer's **run animation playback speed** and **squash-and-stretch amount**, so some looked bouncy and fast and others stiff and slow. That is a lot of life for very little art. In the Miz Jam (fixed art kit) he got creative the same way: a campfire recoloured purple became an "elixir of wisdom" glow, a plus sign on a potion became a healing potion, and the three supplied characters were recoloured with plant leaves as ears to make more. In the 1-hour challenge, a pre-made Kenney asset pack let him skip art entirely.

**How to set it up:**

1. Draw every part on the same frame grid and pivot, as separate sprite sheets.
2. Palette swap with a shader that maps a few greyscale "key" values to palette colours, or bake recoloured sheets.
3. On spawn: random part indices, random palette per part, `speed_scale = randf_range(0.85, 1.25)`, `squash = randf_range(0.05, 0.18)`.

**Godot (GDScript):**

```gdscript
# customer.gd — five stacked AnimatedSprite2D layers that share SpriteFrames layouts.
extends Node2D
@export var bodies: Array[SpriteFrames]
@export var hairs: Array[SpriteFrames]
@export var faces: Array[SpriteFrames]
@export var shirts: Array[SpriteFrames]
@export var pants: Array[SpriteFrames]
@onready var layers := [$Body, $Pants, $Shirt, $Face, $Hair]
var squash := 0.1
var _t := 0.0

func _ready() -> void:
	var picks := [bodies.pick_random(), pants.pick_random(), shirts.pick_random(), faces.pick_random(), hairs.pick_random()]
	var spd := randf_range(0.85, 1.25)
	squash = randf_range(0.05, 0.18)
	for i in layers.size():
		layers[i].sprite_frames = picks[i]
		layers[i].speed_scale = spd
		layers[i].play("run")

func _process(delta: float) -> void:
	_t += delta * 10.0 * layers[0].speed_scale
	var s := sin(_t) * squash
	scale = Vector2(1.0 - s * 0.5, 1.0 + s)     # squash and stretch while running
```

**Roblox (Luau):**

```lua
-- Server: build a varied NPC from part pools, then vary its animation speed.
local POOLS = game.ServerStorage.CustomerParts          -- folders: Hair, Shirt, Pants (Accessories/Clothing)
local SKIN = { Color3.fromRGB(255, 224, 189), Color3.fromRGB(224, 172, 105), Color3.fromRGB(141, 85, 36),
	Color3.fromRGB(198, 134, 66), Color3.fromRGB(255, 205, 148) }

local function pick(folder: Folder) local c = folder:GetChildren() return c[math.random(#c)] end

local function makeCustomer(template: Model): Model
	local m = template:Clone()
	local skin = SKIN[math.random(#SKIN)]
	for _, p in m:GetChildren() do
		if p:IsA("BasePart") and p.Name ~= "HumanoidRootPart" then p.Color = skin end
	end
	pick(POOLS.Hair):Clone().Parent = m
	pick(POOLS.Shirt):Clone().Parent = m
	pick(POOLS.Pants):Clone().Parent = m
	m:SetAttribute("AnimSpeed", 0.85 + math.random() * 0.4)  -- client AdjustSpeed() on the run track
	return m
end
return makeCustomer
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class ModularCharacter
{
    public int Body, Hair, Face, Shirt, Pants;      // indices into part atlases
    public int[] PaletteIndex = new int[5];         // palette row per part (shader swap)
    public float AnimSpeed, Squash;

    public static ModularCharacter Random(Random rng, IReadOnlyList<int> partCounts, int paletteRows) => new()
    {
        Body = rng.Next(partCounts[0]), Hair = rng.Next(partCounts[1]), Face = rng.Next(partCounts[2]),
        Shirt = rng.Next(partCounts[3]), Pants = rng.Next(partCounts[4]),
        PaletteIndex = new[] { rng.Next(paletteRows), rng.Next(paletteRows), rng.Next(paletteRows), rng.Next(paletteRows), rng.Next(paletteRows) },
        AnimSpeed = 0.85f + (float)rng.NextDouble() * 0.4f,
        Squash = 0.05f + (float)rng.NextDouble() * 0.13f,
    };

    public (float sx, float sy) SquashStretch(float time)
    {
        float s = MathF.Sin(time * 10f * AnimSpeed) * Squash;
        return (1f - s * 0.5f, 1f + s);
    }
}
```

### Water that reads as water: waterfalls and "partly underwater" sprites

**The tip:** For his TeamSeas trash-robot game, the rivers became a waterfall sprite effect, and the ocean a blue colour with a slow downward wave (particle "waves" all looked bad). The trash just slid over the water until he used a shader that distorts **only the lower part of a sprite** so it looks partly submerged. He started from someone else's full-sprite underwater shader and modified it, and he applied it to the robot's wheels and net too. A pixel-art scale lesson came from the same project: draw art at the right pixel size and never scale pixel art non-uniformly. Redraw instead, or the pixels won't match.

**How to set it up:**

1. A shader with a `waterline` uniform (0–1 in UV.y). Below it, offset UV.x by a sine of time and UV.y, and tint toward the water colour with a little alpha.
2. Animate a thin bright line at the waterline for the foam.
3. Keep the wave amplitude in whole texels to stay pixel-crisp.

**Godot (GDScript):**

```gdscript
# float_in_water.gd — applies a partial-submersion shader to a Sprite2D.
extends Sprite2D
@export_range(0.0, 1.0) var waterline := 0.6

func _ready() -> void:
	var sh := Shader.new()
	sh.code = """
shader_type canvas_item;
uniform float waterline = 0.6;
uniform vec4 water_color : source_color = vec4(0.2, 0.5, 0.9, 1.0);
uniform float amp_texels = 1.0;
void fragment() {
	vec2 uv = UV;
	if (uv.y > waterline) {
		float wave = sin(TIME * 3.0 + uv.y * 40.0) * amp_texels;
		uv.x += round(wave) * TEXTURE_PIXEL_SIZE.x;          // whole-texel offsets stay crisp
	}
	vec4 c = texture(TEXTURE, uv);
	if (UV.y > waterline) {
		c.rgb = mix(c.rgb, water_color.rgb, 0.45);
		c.a *= 0.8;
	}
	if (abs(UV.y - waterline) < TEXTURE_PIXEL_SIZE.y && c.a > 0.0) c.rgb = vec3(0.9, 0.97, 1.0); // foam line
	COLOR = c;
}
"""
	var m := ShaderMaterial.new()
	m.shader = sh
	m.set_shader_parameter("waterline", waterline)
	material = m
```

**Roblox (Luau):**

```lua
-- 3D: bob floating debris on a water plane and hide the submerged part behind a translucent water part.
local RunService = game:GetService("RunService")
local CollectionService = game:GetService("CollectionService")
local WATER_Y = workspace.WaterPlane.Position.Y

RunService.Heartbeat:Connect(function()
	local t = os.clock()
	for _, item in CollectionService:GetTagged("Floating") do
		local base = item:GetAttribute("BaseCF") or item:GetPivot()
		item:SetAttribute("BaseCF", base)
		local bob = math.sin(t * 2 + base.Position.X) * 0.25
		local tilt = math.sin(t * 1.3 + base.Position.Z) * 0.08
		local pos = base.Position
		item:PivotTo(CFrame.new(pos.X, WATER_Y - 0.4 + bob, pos.Z) * CFrame.Angles(tilt, 0, tilt * 0.5))
	end
end)
-- WaterPlane: Material = Glass, Transparency = 0.35, Color = deep blue; the lower 40% of items sits beneath it.
```

**C# (Relic Engine):**

```csharp
public static class PartialSubmersion
{
    // Fragment shader for sprites: distort and tint below the waterline.
    public const string Shader = @"
Texture2D tex; SamplerState pointClamp;
cbuffer P { float waterline; float time; float2 texel; float4 waterColor; };
float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float2 s = uv;
    if (uv.y > waterline) s.x += round(sin(time * 3 + uv.y * 40)) * texel.x;
    float4 c = tex.Sample(pointClamp, s);
    if (uv.y > waterline) { c.rgb = lerp(c.rgb, waterColor.rgb, 0.45); c.a *= 0.8; }
    if (abs(uv.y - waterline) < texel.y && c.a > 0) c.rgb = float3(0.9, 0.97, 1.0);
    return c;
}";
}
```

### Juice the moments that matter: boss deaths, pickups, the core interaction

**The tip:** Spend your polish budget where the player feels the most. **The boss death** (VimJam), studied from Mega Man X: explosion particles, a screen fade, the boss silhouette fading in and out, and **slow motion on the final blow**, so the player hangs in the air or finishes the swing slowly and savours it. **Pickups** (Ben Bonk jam): hidden collectibles must feel amazing to find. The character holds the item up with a special pose, the camera zooms a little, text pops ("You got the thing!") and a jingle plays. Turn the fun moments up to 11. **The core interaction** (GMTK 2021, melting ice with a flame spirit): the sprite shakes, emits more particles and glows harder while a sound builds. On melt, three layered sounds play (a pop, an ice shatter, a splash), plus two particle systems (ice chunks and a splash) and screen shake. Other small juice he used: white hit-flash shaders, a blue flash and after-image on dash, a checkpoint activation shader, and distinct death particles per enemy. A title screen where the characters walk toward the hovered button and away when you stop hovering.

**How to set it up:**

1. Build a reusable `Juice` sequence helper: slow-mo (time scale tween), camera zoom tween, screen shake, flash, spawn particles, play layered sounds.
2. Boss death: `time_scale 0.25 for 1.2 s → explosions every 0.12 s → fade to white → silhouette in/out → restore`.
3. Pickup: freeze gameplay input, play the "hold up" pose, zoom the camera 1.1× for 1 s, show text and jingle, then resume.

**Godot (GDScript):**

```gdscript
# juice.gd — autoload "Juice"
extends Node
var camera: Camera2D

func slow_mo(scale := 0.25, duration := 1.2) -> void:
	Engine.time_scale = scale
	await get_tree().create_timer(duration, true, false, true).timeout   # ignore time scale
	Engine.time_scale = 1.0

func zoom_punch(amount := 1.1, duration := 1.0) -> void:
	var base := camera.zoom
	var t := create_tween()
	t.tween_property(camera, "zoom", base * amount, duration * 0.3).set_trans(Tween.TRANS_BACK)
	t.tween_property(camera, "zoom", base, duration * 0.7)

func boss_death(boss: Node2D, explosion: PackedScene, fade: ColorRect, silhouette: Sprite2D) -> void:
	slow_mo(0.25, 1.2)
	for i in 10:
		var e := explosion.instantiate()
		e.global_position = boss.global_position + Vector2(randf_range(-24, 24), randf_range(-24, 24))
		boss.get_parent().add_child(e)
		await get_tree().create_timer(0.12, true, false, true).timeout
	var t := create_tween()
	t.tween_property(fade, "modulate:a", 1.0, 0.3)
	t.tween_callback(silhouette.show)
	t.tween_callback(boss.hide)
	t.tween_property(silhouette, "modulate:a", 0.0, 0.8)
	t.tween_property(fade, "modulate:a", 0.0, 0.5)

func pickup_moment(player: Node, item_icon: Texture2D, label: Label, jingle: AudioStreamPlayer) -> void:
	player.set_physics_process(false)
	player.get_node("AnimatedSprite2D").play("hold_up")
	zoom_punch(1.12, 1.2)
	label.text = "You got the %s!" % item_icon.resource_name
	label.visible = true
	jingle.play()
	await jingle.finished
	label.visible = false
	player.set_physics_process(true)
```

**Roblox (Luau):**

```lua
-- Client juice helpers.
local TweenService = game:GetService("TweenService")
local Lighting = game:GetService("Lighting")
local cam = workspace.CurrentCamera
local Juice = {}

function Juice.zoomPunch(fovDelta: number, duration: number)
	local base = cam.FieldOfView
	local t1 = TweenService:Create(cam, TweenInfo.new(duration * 0.3, Enum.EasingStyle.Back), { FieldOfView = base - fovDelta })
	t1:Play(); t1.Completed:Wait()
	TweenService:Create(cam, TweenInfo.new(duration * 0.7), { FieldOfView = base }):Play()
end

function Juice.flash(duration: number)
	local cc = Instance.new("ColorCorrectionEffect", Lighting)
	cc.Brightness = 0.8
	TweenService:Create(cc, TweenInfo.new(duration), { Brightness = 0 }):Play()
	task.delay(duration, function() cc:Destroy() end)
end

function Juice.layeredSound(parent: Instance, ids: { string })
	for i, id in ids do
		local s = Instance.new("Sound")
		s.SoundId = id; s.PlaybackSpeed = 0.95 + math.random() * 0.1; s.Parent = parent
		task.delay((i - 1) * 0.03, function() s:Play() end)
		s.Ended:Once(function() s:Destroy() end)
	end
end

-- Roblox has no global time scale; for "slow-mo", slow your own systems via a shared multiplier.
Juice.timeScale = 1
function Juice.slowMo(scale: number, duration: number)
	Juice.timeScale = scale
	task.delay(duration, function() Juice.timeScale = 1 end)
end
return Juice
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

// A tiny timeline: each step waits its delay (real time), then runs.
public sealed class JuiceSequence
{
    readonly Queue<(float delay, Action act)> _steps = new();
    float _elapsed;
    public float TimeScale { get; private set; } = 1f;

    public JuiceSequence Then(float delay, Action act) { _steps.Enqueue((delay, act)); return this; }
    public JuiceSequence SlowMo(float scale, float duration) =>
        Then(0, () => TimeScale = scale).Then(duration, () => TimeScale = 1f);

    // Call with UNSCALED delta time.
    public void Tick(float realDt)
    {
        _elapsed += realDt;
        while (_steps.Count > 0 && _elapsed >= _steps.Peek().delay)
        {
            var (delay, act) = _steps.Dequeue();
            _elapsed -= delay;
            act();
        }
    }
}
// Boss death: steps run in order, e.g. Then(0, () => scale 0.25) -> 10x Then(0.12f, SpawnExplosion) -> Then(0.3f, FadeWhite) -> Then(0.8f, ShowSilhouette) -> Then(0, () => scale 1)
```

### Doing a lot with a little: polish details that cost almost nothing

**The tip:** Reviewing *One Mistake* (a vertical climbing jam game that won a community award), he listed polish that takes little art. A shadow cast from the background sun. Rolling particles. A ring on each jump. Grass particles only on grass tiles, and the slide sound only on grass. Tiny character rotation adjustments. A jump counter that tweens behind the player. A background colour that changes with height. The background kept to one flat, faded value so platforms read clearly (value contrast). The character turns red when out of jumps, Celeste style. When you fall, the **music cuts out or distorts**: tension as punishment, with music returning as a reward when you climb back. A scribbled "sign of risk" tempts players onto an optional risky route. His advice: new devs should *study* games like this and their decisions. Other small wins: the bouncing walk of customers in the Miz Jam game (40 minutes that were "completely worth it"), and a random-thought generator for idle characters ("thinking about tacos"), which gave them huge personality.

**How to set it up:**

1. Surface-aware effects: raycast down on landing or sliding, read the tile's custom data (`surface = "grass"`), and pick particles and sounds from a table.
2. Height-based background: `bg_color = gradient.sample(clamp(height / max_height, 0, 1))`.
3. Falling music: when fall time is over 0.4 s, tween a low-pass filter cutoff down and the volume down. Restore when grounded again higher than the last checkpoint height.

**Godot (GDScript):**

```gdscript
# polish.gd — on the player
@export var tilemap: TileMapLayer
@export var bg_gradient: Gradient
@export var max_height := 4000.0
@export var surface_fx := {"grass": preload("res://fx/grass_puff.tscn"), "stone": preload("res://fx/dust.tscn")}
var fall_time := 0.0
var jumps_left := 1
@onready var music_bus := AudioServer.get_bus_index("Music")
@onready var lowpass: AudioEffectLowPassFilter = AudioServer.get_bus_effect(music_bus, 0)

func on_landed(feet: Vector2) -> void:
	var cell := tilemap.local_to_map(tilemap.to_local(feet + Vector2(0, 2)))
	var data := tilemap.get_cell_tile_data(cell)
	var surface: String = data.get_custom_data("surface") if data else "stone"
	if surface_fx.has(surface):
		var fx: Node2D = surface_fx[surface].instantiate()
		fx.global_position = feet
		get_parent().add_child(fx)

func _process(delta: float) -> void:
	RenderingServer.set_default_clear_color(bg_gradient.sample(clampf(-global_position.y / max_height, 0.0, 1.0)))
	fall_time = fall_time + delta if (not is_on_floor() and velocity.y > 0.0) else 0.0
	var target_cut := 600.0 if fall_time > 0.4 else 20000.0
	lowpass.cutoff_hz = lerpf(lowpass.cutoff_hz, target_cut, 1.0 - exp(-5.0 * delta))
	$Sprite2D.modulate = Color(1, 0.5, 0.5) if jumps_left == 0 else Color.WHITE
```

**Roblox (Luau):**

```lua
-- LocalScript: material-aware landing FX, height-tinted sky, muffled music while falling.
local RunService = game:GetService("RunService")
local Lighting = game:GetService("Lighting")
local char = script.Parent
local hum, root = char:WaitForChild("Humanoid"), char:WaitForChild("HumanoidRootPart")
local music = workspace:WaitForChild("Music")                       -- Sound
local eq = music:FindFirstChildOfClass("EqualizerSoundEffect") or Instance.new("EqualizerSoundEffect", music)
local FX = { [Enum.Material.Grass] = "GrassPuff", [Enum.Material.Slate] = "Dust" }
local MAX_H, fallT = 600, 0

hum.StateChanged:Connect(function(_, new)
	if new == Enum.HumanoidStateType.Landed then
		local fxName = FX[hum.FloorMaterial]
		if fxName then
			local fx = game.ReplicatedStorage.FX[fxName]:Clone()
			fx.Parent = root; fx:Emit(12)
			task.delay(1, function() fx:Destroy() end)
		end
	end
end)

RunService.RenderStepped:Connect(function(dt)
	local h = math.clamp(root.Position.Y / MAX_H, 0, 1)
	Lighting.Ambient = Color3.fromRGB(70, 90, 140):Lerp(Color3.fromRGB(250, 170, 120), h)
	local falling = hum.FloorMaterial == Enum.Material.Air and root.AssemblyLinearVelocity.Y < -5
	fallT = if falling then fallT + dt else 0
	local target = if fallT > 0.4 then -30 else 0
	eq.HighGain += (target - eq.HighGain) * math.min(1, dt * 5)       -- muffle highs while falling
	eq.MidGain += (target * 0.5 - eq.MidGain) * math.min(1, dt * 5)
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class CheapPolish
{
    public Dictionary<string, string> SurfaceParticles = new() { ["grass"] = "grass_puff", ["stone"] = "dust" };
    public Vector3 LowColor = new(0.27f, 0.35f, 0.55f), HighColor = new(0.98f, 0.67f, 0.47f);
    public float MaxHeight = 400f;
    float _fallTime, _cutoff = 20000f;

    public string LandingEffect(string surface) => SurfaceParticles.TryGetValue(surface, out var fx) ? fx : null;

    public Vector3 Background(float height) => Vector3.Lerp(LowColor, HighColor, Math.Clamp(height / MaxHeight, 0, 1));

    // Returns the music low-pass cutoff in Hz for this frame.
    public float MusicCutoff(float dt, bool grounded, float velY)
    {
        _fallTime = !grounded && velY < 0 ? _fallTime + dt : 0;
        float target = _fallTime > 0.4f ? 600f : 20000f;
        _cutoff += (target - _cutoff) * (1 - MathF.Exp(-5 * dt));
        return _cutoff;
    }
}
```

## Programming and architecture

### What ARE Save Files? Persistence keys on disk

**The tip:** Persistence keys on Isidora survive room changes, but quitting the game wipes them, and a player who hit a switch and quit can end up trapped. A save file is simply those keys written to disk and handed back to Isidora on load. His Hollow Knight save is literally a long list of keys like that.

**Godot (GDScript):**

```gdscript
# persistence.gd (autoload) — extends the keys from the Loading Zone entry
const SAVE_PATH := "user://save_%d.json"
func save_game(slot: int) -> void:
	var f := FileAccess.open(SAVE_PATH % slot, FileAccess.WRITE)
	f.store_string(JSON.stringify({"version": 1, "keys": keys}))
func load_game(slot: int) -> void:
	if not FileAccess.file_exists(SAVE_PATH % slot): return
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(SAVE_PATH % slot))
	keys = data.get("keys", {})
```

**Roblox (Luau):** the keys go into the player's DataStore profile; use a session-locking library (ProfileStore) and save on leave and on a timer.

```lua
local DataStoreService = game:GetService("DataStoreService")
local store = DataStoreService:GetDataStore("Saves_v1")
local function saveKeys(player: Player, keys: { [string]: any })
	local ok, err = pcall(function()
		store:UpdateAsync("u_" .. player.UserId, function(old) return { version = 1, keys = keys } end)
	end)
	if not ok then warn("save failed", err) end
end
local function loadKeys(player: Player): { [string]: any }
	local ok, data = pcall(function() return store:GetAsync("u_" .. player.UserId) end)
	return if ok and data then data.keys else {}
end
```

**C# (Relic Engine):**

```csharp
public sealed record SaveFile(int Version, Dictionary<string, string> Keys);
static string SavePath(int slot) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RelicGame", $"save_{slot}.json");
public void Save(int slot, Persistence p)
{
    Directory.CreateDirectory(Path.GetDirectoryName(SavePath(slot))!);
    var tmp = SavePath(slot) + ".tmp";
    File.WriteAllText(tmp, JsonSerializer.Serialize(new SaveFile(1, p.Keys)));
    File.Move(tmp, SavePath(slot), overwrite: true);    // atomic-ish: never leave a half-written save
}
public Persistence Load(int slot) =>
    File.Exists(SavePath(slot)) ? new Persistence { Keys = JsonSerializer.Deserialize<SaveFile>(File.ReadAllText(SavePath(slot)))!.Keys } : new();
```

### Keybindings? A separate settings file

**The tip:** Keybindings kept only in memory reset every launch. Putting them in the save file is worse: starting a new game wipes them, so every speedrun attempt starts with rebinding. Use a separate **player preferences file** that persists across all playthroughs: keybinds, audio, graphics and controller settings. (Toby Fox even stores bits of past playthroughs there to mess with players later.)

**Godot (GDScript):**

```gdscript
# settings.gd (autoload)
const PATH := "user://settings.cfg"
var cfg := ConfigFile.new()
func _ready() -> void:
	cfg.load(PATH)
	for action in InputMap.get_actions():
		var ev = cfg.get_value("keys", action, null)
		if ev is InputEvent:
			InputMap.action_erase_events(action); InputMap.action_add_event(action, ev)
	AudioServer.set_bus_volume_db(0, cfg.get_value("audio", "master_db", 0.0))
func rebind(action: String, ev: InputEvent) -> void:
	InputMap.action_erase_events(action); InputMap.action_add_event(action, ev)
	cfg.set_value("keys", action, ev); cfg.save(PATH)
```

**Roblox (Luau):** store settings in a separate DataStore key from game progress, so a new save slot never touches them.

```lua
local settingsStore = game:GetService("DataStoreService"):GetDataStore("Settings_v1")
local Defaults = { MasterVolume = 1, Sensitivity = 0.5, Binds = { Dash = "LeftShift" } }
local function loadSettings(player: Player)
	local ok, s = pcall(function() return settingsStore:GetAsync("u_" .. player.UserId) end)
	return if ok and s then s else table.clone(Defaults)
end
-- Client-only settings (graphics) can also live in attributes on the player, saved by the server.
```

**C# (Relic Engine):**

```csharp
public sealed class Settings
{
    public Dictionary<string, string> Binds { get; set; } = new() { ["Jump"] = "Space", ["Dash"] = "LeftShift" };
    public float MasterVolume { get; set; } = 1f;
    public int AntiAliasing { get; set; } = 2;
    static string Path_ => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RelicGame", "settings.json");
    public static Settings Load() => File.Exists(Path_) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path_))! : new();
    public void Save() => File.WriteAllText(Path_, JsonSerializer.Serialize(this));
}
// Separate from save slots: New Game never touches settings.json.
```

### Memory Management! Measure before you worry

**The tip:** Commenters worried that storing a key for every defeated enemy would eat memory, so he tested it. One enemy per second didn't move memory at all; neither did ten. Even an absurd stress test — every enemy in Hollow Knight (164) defeated every second, with 50 keys each, for a minute (about 10,000 kills and half a million keys) — used about 20 MB. Measure before optimising.

**Godot:** `print(OS.get_static_memory_usage() / 1048576.0, " MB")` or the Debugger > Monitors tab. **Roblox:** `Stats:GetTotalMemoryUsageMb()` and the Developer Console's Memory tab. **C# (Relic Engine):** `GC.GetTotalMemory(false) / 1048576.0` plus `dotnet-counters` for the whole process.

### The Most Common Programming Mistake: magic numbers

**The tip:** A bare `200` (jump force) or `12` (gravity) in code is a **magic number**. Changing gravity means hunting down every `12`, and nobody can tell what `0.9` means in a gravity function. Name every value.

**Godot (GDScript):**

```gdscript
@export var jump_force := 200.0        # tweakable in the inspector
@export var gravity := 12.0
const COYOTE_TIME := 1.0 / 12.0
func jump() -> void: velocity.y = -jump_force
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/GameSettings.lua: every tunable number in one module
return table.freeze({
	JumpForce = 50,
	GravityMultiplierFalling = 1.5,
	CoyoteTime = 1 / 12,
})
-- local S = require(game.ReplicatedStorage.GameSettings); root.AssemblyLinearVelocity += Vector3.yAxis * S.JumpForce
```

**C# (Relic Engine):**

```csharp
public static class Tuning
{
    public const float JumpForce = 12f;
    public const float Gravity = 30f;
    public const float FallGravityMultiplier = 1.5f;
    public const float CoyoteTime = 1f / 12f;
}
// Better still: load these from a JSON file at startup so you can tune without recompiling.
```

### How to store data? Dictionaries

**The tip:** Storing collected badges in a list means checking "do I have badge X?" walks the whole list. A dictionary hashes the key (e.g. the badge name) to find the entry directly. Rule of thumb: if you look things up, use a dictionary.

**Godot (GDScript):**

```gdscript
var badges := {}                         # name -> BadgeData
func add_badge(b: BadgeData) -> void: badges[b.name] = b
func has_badge(name: String) -> bool: return badges.has(name)    # O(1)
```

**Roblox (Luau):**

```lua
local badges: { [string]: BadgeData } = {}
badges["Dash Echo"] = data
if badges["Dash Echo"] then --[[ owned ]] end   -- table keys are hashed lookups
```

**C# (Relic Engine):**

```csharp
readonly Dictionary<string, Badge> badges = new();
bool HasBadge(string name) => badges.ContainsKey(name);
// Only need membership? HashSet<string> owned = new(); owned.Contains("Dash Echo");
```

### Becoming a Billionaire? Integer overflow

**The tip:** Past about 2.1 billion coins, the total suddenly went massively negative. A 32-bit integer uses one bit for the sign and 31 for the value (each bit a power of two). Go past the maximum and the computer happily flips the sign bit: **integer overflow**. Fix: cap the value well below the maximum, or use more bits (64-bit).

**Godot (GDScript):** GDScript `int` is already 64-bit; still clamp: `coins = mini(coins + amount, 999_999_999)`.

**Roblox (Luau):** numbers are doubles, exact up to 2^53, but `IntValue` is 64-bit and DataStores have limits, so clamp: `coins = math.min(coins + amount, 1e12)`.

**C# (Relic Engine):**

```csharp
long coins;                                            // 64-bit
const long MaxCoins = 999_999_999;
void AddCoins(long amount) => coins = Math.Min(coins + amount, MaxCoins);
// To catch mistakes in debug builds: checked { coins += amount; }  // throws OverflowException instead of wrapping
```

### Multithreaded Optimization! / Async/Await/Ahelpme / Alright, things are getting complex! (threads, async and thread safety)

**The tip:**

- **Main thread:** all game code (movement, state machine, hitboxes, parallax) runs on one thread, so one slow job (a million math loops) drops everything to 10 fps. Moving it to a **background thread** brought it back to 144 fps.
- **What threads can't do:** background threads can't touch the scene tree (Godot) or game objects (Unity). Treat them as job workers: give them all the data up front and collect the answer later. Good jobs: pathfinding, loading assets, procedural generation.
- **Async isn't threading:** `async`/`await` code still runs on the main thread. It's just *non-blocking*: the frame can continue while the awaiting code pauses. You can combine it with threads, but it isn't multithreaded by itself.
- **Thread safety:** if the main thread heals Isidora (read HP, add 1, write) while a background thread applies damage (read HP, calculate, write), you can't control the order. One write overwrites the other, or data corrupts. That's why engines restrict background threads; look up mutexes and semaphores.

**Godot (GDScript):**

```gdscript
# Job pattern: copy the inputs, compute on a worker, apply results on the main thread.
func request_path(from: Vector2i, to: Vector2i) -> void:
	var grid_copy := walkable.duplicate()                # never share live scene data
	WorkerThreadPool.add_task(func():
		var path := compute_path(grid_copy, from, to)    # pure function, no nodes touched
		call_deferred("_on_path_ready", path))           # back to the main thread

func _on_path_ready(path: Array) -> void:
	current_path = path                                  # safe: main thread

# Shared data that two threads must write: guard it.
var hp_lock := Mutex.new()
func change_hp(d: int) -> void:
	hp_lock.lock(); hp += d; hp_lock.unlock()
```

**Roblox (Luau):** Parallel Luau uses Actors. Inside `task.desynchronize()` you can't change instances; call `task.synchronize()` before writing results.

```lua
-- Script inside an Actor
local actor = script:GetActor()
actor:BindToMessageParallel("ComputePath", function(gridCopy, from, to, replyTo: BindableEvent)
	local path = computePath(gridCopy, from, to)   -- parallel: pure computation only
	task.synchronize()                              -- back to serial before touching the world
	replyTo:Fire(path)
end)
-- Caller: actor:SendMessage("ComputePath", copy, a, b, resultEvent)
```

**C# (Relic Engine):**

```csharp
// Job pattern with Task.Run; results come back through a thread-safe queue drained on the main thread.
readonly ConcurrentQueue<Action> mainThreadQueue = new();
public void RequestPath(Point from, Point to)
{
    var gridCopy = (bool[,])walkable.Clone();
    Task.Run(() =>
    {
        var path = Pathfinder.Compute(gridCopy, from, to);       // pure, no engine objects
        mainThreadQueue.Enqueue(() => currentPath = path);
    });
}
public void Update() { while (mainThreadQueue.TryDequeue(out var a)) a(); }

// Shared state written by two threads: lock it (or use Interlocked for single numbers).
readonly object hpLock = new();
public void ChangeHp(int d) { lock (hpLock) hp += d; }
// async/await alone: `await File.ReadAllTextAsync(path)` doesn't block, but continuations
// may resume on a pool thread in a custom engine, so marshal results back via mainThreadQueue.
```

### Super Smooth Motion! Tweens and easing

**The tip:** A spiked ball moving up and down at constant speed looks robotic and snaps direction unfairly. A **tween** (interpolation, "lerp") changes one number into another over time, and an **easing curve** controls how. On an easing graph the bottom is the start value, the top is the target, and you move along it over time; cubic starts slow, then rushes. You don't need to understand the graphs: try several eases and pick the one that looks best.

**Godot (GDScript):**

```gdscript
func _ready() -> void:
	var t := create_tween().set_loops()
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)       # try CUBIC, BACK, ELASTIC...
	t.tween_property(self, "position:y", position.y - 48.0, 1.2)
	t.tween_property(self, "position:y", position.y, 1.2)
```

**Roblox (Luau):**

```lua
local TweenService = game:GetService("TweenService")
local ball = workspace.SpikeBall :: BasePart
local info = TweenInfo.new(1.2, Enum.EasingStyle.Sine, Enum.EasingDirection.InOut, -1, true) -- loop forever, reverse
TweenService:Create(ball, info, { Position = ball.Position + Vector3.new(0, 12, 0) }):Play()
```

**C# (Relic Engine):**

```csharp
public static class Ease
{
    public static float SineInOut(float t) => -(MathF.Cos(MathF.PI * t) - 1) / 2;
    public static float CubicIn(float t) => t * t * t;
    public static float CubicInOut(float t) => t < 0.5f ? 4 * t * t * t : 1 - MathF.Pow(-2 * t + 2, 3) / 2;
    public static float BackOut(float t) { const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * MathF.Pow(t - 1, 3) + c1 * MathF.Pow(t - 1, 2); }
}
// Ping-pong spike ball:
float phase = (time / 1.2f) % 2f;
float t = phase < 1 ? phase : 2 - phase;
ball.Position = Vector3.Lerp(bottom, top, Ease.SineInOut(t));
```

### One Huge Mistake about Ray Tracing! Raycasting is cheap

**The tip:** A ray is a point plus a direction. **Raycasting** shoots one ray and reports the first thing it hits; it's cheap and useful everywhere (ledge checks, bullets, line of sight). **Ray tracing** is a whole rendering method that fires light rays from every pixel and simulates bounces; that's what's expensive. Don't avoid raycasts because of the name.

**Godot:** a `RayCast2D` node, or `get_world_2d().direct_space_state.intersect_ray(PhysicsRayQueryParameters2D.create(a, b))`. **Roblox:** `workspace:Raycast(origin, direction, params)`. **C# (Relic Engine):** your physics world's ray query (or BepuPhysics `Simulation.RayCast`).

### Projectiles aren't real? Object pooling

**The tip:** The mushroom girl's orbs are complex, and spawning a bunch in one physics frame caused a lag spike. Give her all her projectiles when she spawns, hidden. When she fires, she takes a hidden one; when it explodes, it's hidden and handed back instead of deleted. Creation happens once, so no spikes in combat. (Full pool code for all three engines is in the Sharper Games doc.)

**Godot (GDScript):**

```gdscript
var orbs: Array[Node2D] = []
func _ready() -> void:
	for i in 12:
		var o: Node2D = ORB.instantiate(); o.hide(); o.process_mode = PROCESS_MODE_DISABLED
		get_parent().add_child.call_deferred(o); orbs.append(o)
func fire(dir: Vector2) -> void:
	for o in orbs:
		if not o.visible:
			o.global_position = global_position; o.velocity = dir * 120.0
			o.show(); o.process_mode = PROCESS_MODE_INHERIT
			return
# orb.gd on explode: hide(); process_mode = PROCESS_MODE_DISABLED   (not queue_free)
```

**Roblox / C#:** the same pattern — prewarm on enemy spawn, toggle active, never destroy in combat.

### Increase your FPS by ten thousand percent! Time slicing

**The tip:** An owl running a deliberately slow pathfinding algorithm every frame (over 100 times during a short pause) dropped the game to 10 fps with six owls. It doesn't need updating that often: every 15 frames (about 10× a second) put it back above 100 fps, and twice a second supported about 30 owls at once.

**Godot (GDScript):**

```gdscript
@export var repath_every := 15         # frames
var frame_offset := randi() % 15        # spread owls across frames
func _physics_process(_d: float) -> void:
	if (Engine.get_physics_frames() + frame_offset) % repath_every == 0:
		path = compute_path(global_position, Player.global_position)
	follow(path)
```

**Roblox (Luau):**

```lua
local REPATH = 0.5                       -- seconds
local nextRepath = os.clock() + math.random() * REPATH
game:GetService("RunService").Heartbeat:Connect(function()
	if os.clock() >= nextRepath then
		nextRepath += REPATH
		path = computePath(owl:GetPivot().Position, target.Position)
	end
	followPath(path)
end)
```

**C# (Relic Engine):**

```csharp
public sealed class Owl
{
    public int Id; float sinceRepath; const float Repath = 0.5f;
    public void Update(float dt, Vector3 player)
    {
        sinceRepath += dt;
        if (sinceRepath >= Repath + (Id % 8) * 0.01f) { sinceRepath = 0; path = Pathfinder.Find(Position, player); }
        Follow(path, dt);
    }
}
```

### Upgrading to a new engine version without losing your mind (Godot 3 → 4)

**The tip:** Kenneth held off upgrading Isidora's Edge from Godot 3.2 to 4 for a long time. The longer you wait the more there is to convert, but if nothing forces you, the effort is pure cost. The trigger was a lag spike when instancing streamed rooms that he could only fix in 4 (more below). His process: **back up or branch in version control first**, because the converter rewrites files in place. Opening the converted project gave about 200 errors in three categories. (1) `export` syntax: he changed every one by hand, faster than writing a script. (2) Tween nodes were removed, so he deleted every Tween node and rewrote them with `create_tween()` chains. (3) Renamed or removed APIs: `instance()` → `instantiate()`, file APIs, and AnimatedSprite's `playing = false` → `play()`/`stop()`. Other breakage: pixel-art import settings, shaders (new syntax), hitbox collision shapes reset, and tilesets destroyed. One hours-long bug: in Godot 3, a camera re-entering a viewport automatically became current. In 4 it doesn't. When the player died, he moved the player node out of the level and back in, and the camera silently stopped following. The fix was one line: `make_current()` when the player re-enters the world.

**How to set it up:**

1. `git checkout -b godot4-upgrade`, then commit before opening in the new version.
2. Fix compile errors category by category (search for `export(`, `Tween`, `.instance(`).
3. Run every scene once and list what looks wrong: imports, tilesets, collision shapes, shaders, UI anchors.
4. Re-test anything that reparents nodes (cameras, players moved between trees).

**Godot (GDScript):**

```gdscript
# --- Godot 3 ---
# export(float) var speed = 120.0
# onready var tween = $Tween
# func flash():
#     tween.interpolate_property(sprite, "modulate", Color.white, Color.red, 0.2, Tween.TRANS_SINE, Tween.EASE_IN)
#     tween.start()
# var e = enemy_scene.instance()

# --- Godot 4 ---
@export var speed := 120.0

func flash() -> void:
	var t := create_tween()                                   # no Tween node in the scene any more
	t.tween_property(sprite, "modulate", Color.RED, 0.1).set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN)
	t.tween_property(sprite, "modulate", Color.WHITE, 0.1)    # chained steps run in sequence

func spawn_enemy() -> Node:
	var e := enemy_scene.instantiate()
	add_child(e)
	return e

# Camera no longer auto-activates when its node re-enters the tree:
func _enter_tree() -> void:
	if has_node("Camera2D"):
		$Camera2D.make_current.call_deferred()
```

**Roblox (Luau):**

```lua
-- Roblox's equivalent "big upgrade" is moving deprecated APIs to their replacements.
-- Run this in the command bar to find old calls across your scripts before they break.
local DEPRECATED = {
	["wait%("] = "task.wait(",
	["spawn%("] = "task.spawn(",
	["delay%("] = "task.delay(",
	["BodyVelocity"] = "LinearVelocity",
	["BodyGyro"] = "AlignOrientation",
	["BodyPosition"] = "AlignPosition",
	[":connect%("] = ":Connect(",
	["Humanoid:LoadAnimation"] = "Animator:LoadAnimation",
}

for _, s in game:GetDescendants() do
	if s:IsA("LuaSourceContainer") then
		local ok, src = pcall(function() return s.Source end)
		if ok then
			for pattern, replacement in DEPRECATED do
				if string.find(src, pattern) then
					print(s:GetFullName(), "uses", pattern:gsub("%%", ""), "->", replacement)
				end
			end
		end
	end
end
```

**C# (Relic Engine):**

```csharp
// Relic is your own engine, so "upgrades" are breaking changes to your own APIs.
// Mark them [Obsolete] for one version so the compiler lists every call site, like Godot's converter errors.
using System;

public static class EntitySpawner
{
    [Obsolete("Use Instantiate(prefab, parent). Remove in Relic 0.9.", error: false)]
    public static Entity Instance(Prefab prefab) => Instantiate(prefab, null);

    public static Entity Instantiate(Prefab prefab, Entity parent)
    {
        var e = prefab.Build();
        parent?.AddChild(e);
        return e;
    }
}

public sealed class CameraComponent
{
    public static CameraComponent Current { get; private set; }
    public void MakeCurrent() => Current = this;
    // Be explicit: when an entity holding a camera is re-parented into the world, call MakeCurrent().
}

public sealed class Prefab { public Func<Entity> Build = () => new Entity(); }
public class Entity { public void AddChild(Entity e) { } }
```

### Hunting lag spikes: profile, then delete things until it goes away

**The tip:** Three real lag-spike stories from Isidora's Edge. (1) Room loading hitched for about 250 ms. The profiler showed a huge `integrate_forces` call, because every tileset was set to *use kinematic*, so each tile became its own physics body. One checkbox fixed it. (2) After that, a spike showed up as **idle time** (the CPU waiting) when instancing rooms. It was shader compilation, and caching or warming shaders needed Godot 4. (3) After the upgrade, the spike was *bigger*, this time in physics. His general debugging tip: **turn things off and see if the problem still exists.** He deleted enemies, then props, then everything except the tileset, and the spike remained. The converter had replaced every tile with an entire TileMap, all with collision enabled. Rebuilding the tileset made room loads instant. Turn on Debug → Visible Collision Shapes too: misaligned poison pits were obvious immediately. The cause was a pit width computed at init time from default values instead of in `_ready()` from inspector values.

**How to set it up:**

1. Reproduce the spike consistently, then open the profiler (Godot: Debugger → Profiler/Monitors) and look at which category spikes: physics, idle or script.
2. Bisect: remove half the scene's content and test. Keep halving until it disappears. The last thing removed is the culprit.
3. Warm shaders at startup: spawn one instance of every material or effect offscreen during the loading screen, render a frame, then free them.
4. Compute anything derived from exported properties in `_ready()`, not in `_init()` or at declaration.

**Godot (GDScript):**

```gdscript
# shader_warmup.gd — run during the loading screen.
extends Node2D
@export var warm_scenes: Array[PackedScene] = []     # enemies, projectiles, VFX with custom shaders

func warm_up() -> void:
	var spawned: Array[Node] = []
	for s in warm_scenes:
		var n := s.instantiate()
		n.position = Vector2(-10000, -10000)             # offscreen but still inside the viewport's draw list
		add_child(n)
		spawned.append(n)
	await RenderingServer.frame_post_draw                # forces pipeline/shader compilation now
	await RenderingServer.frame_post_draw
	for n in spawned:
		n.queue_free()

# quick spike detector — prints which frames exceed budget, with the physics/process split.
func _process(_d: float) -> void:
	var p := Performance.get_monitor(Performance.TIME_PROCESS) * 1000.0
	var ph := Performance.get_monitor(Performance.TIME_PHYSICS_PROCESS) * 1000.0
	if p + ph > 20.0:
		print("Spike: process %.1f ms physics %.1f ms objects %d" % [p, ph, Performance.get_monitor(Performance.OBJECT_COUNT)])
```

**Roblox (Luau):**

```lua
-- Find what makes a room heavy: count parts, collidable parts, unanchored parts, scripts per Model.
local function audit(model: Instance)
	local parts, collide, unanchored, scripts = 0, 0, 0, 0
	for _, d in model:GetDescendants() do
		if d:IsA("BasePart") then
			parts += 1
			if d.CanCollide then collide += 1 end
			if not d.Anchored then unanchored += 1 end    -- unanchored = simulated physics bodies
		elseif d:IsA("Script") or d:IsA("LocalScript") then
			scripts += 1
		end
	end
	print(model.Name, "parts", parts, "collide", collide, "unanchored", unanchored, "scripts", scripts)
end
for _, room in game.ServerStorage.Rooms:GetChildren() do audit(room) end

-- Time a room clone/parent to see the spike directly:
local t0 = os.clock()
local r = game.ServerStorage.Rooms.Forest1:Clone()
r.Parent = workspace
print("Forest1 spawn ms", (os.clock() - t0) * 1000)
-- Use the MicroProfiler (Ctrl+F6) and look for long "physicsStepped"/"Heartbeat" bars on that frame.
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;

public sealed class FrameProfiler
{
    readonly Dictionary<string, double> _ms = new();
    readonly Stopwatch _sw = new();
    public double BudgetMs = 16.6;

    public IDisposable Scope(string name) => new ScopeTimer(this, name);

    public void EndFrame(Action<string> log)
    {
        double total = 0; foreach (var v in _ms.Values) total += v;
        if (total > BudgetMs)
        {
            var parts = new List<string>();
            foreach (var (k, v) in _ms) parts.Add($"{k} {v:F1}ms");
            log($"Spike {total:F1}ms: {string.Join(", ", parts)}");
        }
        _ms.Clear();
    }

    sealed class ScopeTimer : IDisposable
    {
        readonly FrameProfiler _p; readonly string _n; readonly long _start = Stopwatch.GetTimestamp();
        public ScopeTimer(FrameProfiler p, string n) { _p = p; _n = n; }
        public void Dispose()
        {
            double ms = (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;
            _p._ms[_n] = _p._ms.GetValueOrDefault(_n) + ms;
        }
    }
}
// using (profiler.Scope("physics")) physics.Step(dt);  using (profiler.Scope("roomLoad")) LoadRoom();
// Warm shaders: during loading, draw one quad with every material into an offscreen target.
```

### Build a separate "decoration project" instead of a runtime level editor

**The tip:** Decorating levels in the main project was painful. Parallax background layers showed as a useless coloured rectangle in the editor, so every tweak was "change an offset by vibes, run the game, look". Single-use background assets (a mushroom house) didn't fit the parallax setup. Tiles had to be split into foreground and background tilesets with render tags that the editor didn't show. His new environment artist had never used Godot, and the project was far too complex to hand over. He wrote down four requirements: (1) see and edit parallax in real time, (2) load the gameplay rooms and save decorations back, (3) handle render layers automatically, (4) keep the artist away from the complex project. Then he made a big mistake: a runtime, Mario Maker-style level builder. After 10–11 hours it was about 5% done, and he was reinventing tilemaps and asset management. The realisation was that requirement 4 meant "can't use *this project*", not "can't use Godot". So he made a **second, simple Godot project** ("Isidora's Editor") with import and export. Its parts: `@tool` parallax layers that preview in the editor. A "show Isidora view" that pins a character and camera frame to the editor viewport, so parallax makes sense (resizing the editor window moves the viewport). Layer nodes with forward/back buttons that manage `z_index` and convert to render tags on export. Room tilemaps exported to JSON and imported as hidden-at-runtime collision geometry. And the full player controller ported 1:1 so the artist can playtest decorations. He deliberately didn't formalise export until he knew the artist's workflow.

**How to set it up:**

1. Main project: an `EditorScript` that writes each room's tilemap cells to `rooms/<name>.json`.
2. Editor project: a `@tool` `LevelGeometry` node that reads the JSON and fills a TileMapLayer with blue builder tiles, hidden when running.
3. A `@tool` parallax layer script (code below) that offsets itself by `editor_viewport_position * (1 - factor)`.
4. An export script that writes decoration nodes (texture, position, layer) to JSON, which the main project imports.

**Godot (GDScript):**

```gdscript
# editor_parallax_layer.gd — previews parallax inside the editor.
@tool
extends Node2D
@export_range(0.0, 1.0) var factor := 0.25      # 0 = static background, 1 = moves with the world
var _base := Vector2.ZERO

func _ready() -> void:
	_base = position

func _process(_d: float) -> void:
	var cam_pos := Vector2.ZERO
	if Engine.is_editor_hint():
		# centre of the 2D editor viewport in world coordinates
		var vp := EditorInterface.get_editor_viewport_2d()
		cam_pos = vp.global_canvas_transform.affine_inverse() * (vp.get_visible_rect().size / 2.0)
	else:
		cam_pos = get_viewport().get_camera_2d().get_screen_center_position()
	# the viewport moved by cam_pos; a layer at "factor" should only appear to move factor * cam_pos
	position = _base + cam_pos * (1.0 - factor)

# export_room.gd (main project, EditorScript): rooms -> JSON for the decoration project
@tool
extends EditorScript
func _run() -> void:
	var room := EditorInterface.get_edited_scene_root()
	var layer: TileMapLayer = room.get_node("Geometry")
	var cells := []
	for c in layer.get_used_cells():
		cells.append([c.x, c.y, layer.get_cell_source_id(c), layer.get_cell_atlas_coords(c).x, layer.get_cell_atlas_coords(c).y])
	var f := FileAccess.open("res://export/%s.json" % room.name, FileAccess.WRITE)
	f.store_string(JSON.stringify({"room": room.name, "cells": cells}))
```

**Roblox (Luau):**

```lua
-- Roblox version of "separate decoration place": a Studio plugin that exports a room's
-- decoration Models to JSON (via a StringValue) and imports them into the gameplay place.
local HttpService = game:GetService("HttpService")

local function exportDecorations(room: Model): string
	local out = {}
	for _, deco in room.Decorations:GetChildren() do
		local cf = room:GetPivot():ToObjectSpace(deco:GetPivot())
		table.insert(out, { asset = deco.Name, cf = { cf:GetComponents() }, layer = deco:GetAttribute("Layer") or 0 })
	end
	return HttpService:JSONEncode(out)
end

local function importDecorations(room: Model, json: string, library: Folder)
	for _, d in HttpService:JSONDecode(json) do
		local src = library:FindFirstChild(d.asset)
		if src then
			local m = src:Clone()
			m:PivotTo(room:GetPivot() * CFrame.new(table.unpack(d.cf)))
			m:SetAttribute("Layer", d.layer)
			m.Parent = room.Decorations
		end
	end
end

return { export = exportDecorations, import = importDecorations }
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json;

public sealed record DecorationEntry(string Asset, float X, float Y, float Z, float RotY, int Layer);
public sealed record RoomDecorations(string Room, List<DecorationEntry> Items);

public static class DecorationIO
{
    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static void Export(string path, RoomDecorations d) => File.WriteAllText(path, JsonSerializer.Serialize(d, Opts));
    public static RoomDecorations Import(string path) => JsonSerializer.Deserialize<RoomDecorations>(File.ReadAllText(path));

    // Editor preview of a parallax layer: offset by the editor camera so the layer moves at 'factor'.
    public static Vector3 ParallaxOffset(Vector3 editorCamera, float factor) => editorCamera * (1f - factor);

    // Layer -> render order (the decoration tool's forward/back buttons edit Layer only).
    public static int RenderOrder(int layer, int baseOrder = 100) => baseOrder + layer * 10;
}
```

### Editor tools that make mistakes impossible: gizmos, inspector buttons, auto-setup

**The tip:** A theme across his systems: small editor tools save huge amounts of time and prevent bugs. **Auto-setup on add**: when a frame-data node is added to a scene, its `@tool` script sets the correct collision layer and mask once. It never fights later manual changes, and you can never forget. **Inspector buttons**: "Add single frame", "Add multi-frame", "Add empty frame", "Clear", "Create transition + resource". Buttons do two things at once, creating the child nodes *and* keeping an internal ordered data structure in sync, which would be tedious and bug-prone by hand. He used a plugin for buttons and edited it to show custom names. Godot 4.4+ has `@export_tool_button` built in. **Gizmos**: override `_draw()` so invisible things (camera bounds, trigger edges) are visible at any editor zoom. Note that the AnimationPlayer doesn't run tool scripts from its timeline, so he still clicks over to the inspector to edit frame data.

**How to set it up:**

1. Put `@tool` at the top of the script, and gate editor-only behaviour with `Engine.is_editor_hint()`.
2. Do one-time setup in `_enter_tree()` only if values are still at their defaults.
3. Add buttons with `@export_tool_button("Label") var b = method_name` (Godot 4.4+).
4. Draw helpers in `_draw()`, and call `queue_redraw()` from property setters.

**Godot (GDScript):**

```gdscript
@tool
extends Area2D
const HITBOX_LAYER := 1 << 4
const HURTBOX_MASK := 1 << 2

@export_tool_button("Add single frame") var _b1 = add_single_frame
@export_tool_button("Add empty frame") var _b2 = add_empty_frame
@export_tool_button("Clear data") var _b3 = clear_frames
@export var frames: Array[Dictionary] = []      # internal ordered representation, kept in sync by the buttons

func _enter_tree() -> void:
	if Engine.is_editor_hint() and collision_layer == 1 and collision_mask == 1:
		collision_layer = HITBOX_LAYER
		collision_mask = HURTBOX_MASK

func add_single_frame() -> void:
	var holder := Node2D.new()
	holder.name = "Frame%d" % frames.size()
	add_child(holder)
	holder.owner = get_tree().edited_scene_root          # so it saves with the scene
	var shape := CollisionShape2D.new()
	shape.shape = RectangleShape2D.new()
	shape.name = "Hitbox0"
	holder.add_child(shape)
	shape.owner = holder.owner
	frames.append({"type": "single", "node": holder.name})
	notify_property_list_changed()

func add_empty_frame() -> void:
	frames.append({"type": "empty", "node": ""})

func clear_frames() -> void:
	for c in get_children():
		c.queue_free()
	frames.clear()

func _draw() -> void:
	if Engine.is_editor_hint():
		draw_circle(Vector2.ZERO, 3.0, Color.ORANGE)      # origin marker visible at any zoom
```

**Roblox (Luau):**

```lua
-- Studio plugin: toolbar buttons that create correctly configured objects (no forgotten settings).
local toolbar = plugin:CreateToolbar("Combat Tools")
local addHitbox = toolbar:CreateButton("Add Hitbox Frame", "Adds a hitbox frame to the selected attack", "rbxassetid://0")
local Selection = game:GetService("Selection")
local ChangeHistoryService = game:GetService("ChangeHistoryService")

addHitbox.Click:Connect(function()
	local attack = Selection:Get()[1]
	if not attack or not attack:IsA("Folder") then warn("Select an attack Folder") return end
	local recording = ChangeHistoryService:TryBeginRecording("Add hitbox frame")
	local frame = Instance.new("Folder")
	frame.Name = string.format("Frame%02d", #attack:GetChildren() + 1)
	local box = Instance.new("Part")
	box.Name = "Hitbox0"
	box.Size = Vector3.new(4, 4, 4)
	box.Anchored, box.CanCollide, box.CanQuery, box.CanTouch = true, false, true, false
	box.Transparency, box.Color = 0.6, Color3.fromRGB(255, 60, 60)
	box.CollisionGroup = "EnemyHitbox"            -- auto-set: impossible to forget
	box:SetAttribute("Damage", 10)
	box:SetAttribute("Knockback", 300)
	box.Parent = frame
	frame.Parent = attack
	if recording then ChangeHistoryService:FinishRecording(recording, Enum.FinishRecordingOperation.Commit) end
	Selection:Set({ box })
end)
```

**C# (Relic Engine):**

```csharp
// Relic editor: attribute-driven inspector buttons and gizmos.
using System;
using System.Reflection;

[AttributeUsage(AttributeTargets.Method)]
public sealed class InspectorButtonAttribute : Attribute
{
    public string Label { get; }
    public InspectorButtonAttribute(string label) => Label = label;
}

public interface IOnAddedInEditor { void OnAddedInEditor(); }   // one-time auto setup
public interface IDrawGizmos { void DrawGizmos(IGizmoDrawer g); }
public interface IGizmoDrawer { void Line(System.Numerics.Vector3 a, System.Numerics.Vector3 b, System.Numerics.Vector4 color, float width); }

public static class InspectorButtons
{
    // The inspector calls this to render a button per [InspectorButton] method.
    public static void Draw(object component, Func<string, bool> button)
    {
        foreach (var m in component.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            var a = m.GetCustomAttribute<InspectorButtonAttribute>();
            if (a != null && m.GetParameters().Length == 0 && button(a.Label)) m.Invoke(component, null);
        }
    }
}

public sealed class AttackFrameDataComponent : IOnAddedInEditor
{
    public int CollisionLayer = 1, CollisionMask = 1;
    public void OnAddedInEditor() { if (CollisionLayer == 1 && CollisionMask == 1) { CollisionLayer = 1 << 4; CollisionMask = 1 << 2; } }
    [InspectorButton("Add single frame")] void AddSingle() { /* create child + update ordered list */ }
}
```

### Goofy-but-smart pathfinding: a waypoint graph with random search

**The tip:** In his first Godot game (Miz Jam, 48 hours), the engine's pathfinding nodes wouldn't cooperate, so he abandoned them after losing valuable time. He built his own: **waypoint nodes** (crosses on the map) that each store a list of neighbours. It's just a graph. Shortest-path search worked, but a **randomised depth-first search** felt better: the little shopkeepers took odd routes, which became the comedy of the game. It also gave each character an "intelligence" stat: smarter characters generate more candidate paths and pick the shortest. Some players hated the dumb pathing. He stood by it. He also noted that wiring neighbours by hand was time-consuming and error-prone, so auto-connect waypoints that can see each other.

**How to set it up:**

1. `Waypoint` nodes in a group. At startup, connect pairs within `max_dist` that have line of sight (raycast).
2. `find_path(start, goal, tries)`: run a randomised DFS `tries` times and return the shortest found path.
3. Move along the path with simple steering, and recompute if blocked.

**Godot (GDScript):**

```gdscript
# waypoint_graph.gd
extends Node2D
@export var max_link_dist := 160.0
var neighbours := {}    # Node2D -> Array[Node2D]

func _ready() -> void:
	var pts := get_tree().get_nodes_in_group("waypoint")
	var space := get_world_2d().direct_space_state
	for a in pts:
		neighbours[a] = []
		for b in pts:
			if a == b or a.global_position.distance_to(b.global_position) > max_link_dist:
				continue
			var q := PhysicsRayQueryParameters2D.create(a.global_position, b.global_position, 1)
			if space.intersect_ray(q).is_empty():
				neighbours[a].append(b)

func find_path(start: Node2D, goal: Node2D, tries := 1) -> Array:
	var best: Array = []
	for i in tries:                       # "intelligence" = how many random paths to compare
		var p := _random_dfs(start, goal)
		if not p.is_empty() and (best.is_empty() or _length(p) < _length(best)):
			best = p
	return best

func _random_dfs(start: Node2D, goal: Node2D) -> Array:
	var stack := [[start]]
	var seen := {start: true}
	while not stack.is_empty():
		var path: Array = stack.pop_back()
		var last: Node2D = path[-1]
		if last == goal:
			return path
		var next: Array = neighbours[last].duplicate()
		next.shuffle()                    # the goofy part
		for n in next:
			if not seen.has(n):
				seen[n] = true
				stack.push_back(path + [n])
	return []

func _length(p: Array) -> float:
	var d := 0.0
	for i in range(1, p.size()):
		d += p[i - 1].global_position.distance_to(p[i].global_position)
	return d
```

**Roblox (Luau):**

```lua
-- ModuleScript WaypointGraph: Parts tagged "Waypoint"; auto-link by distance + line of sight.
local CollectionService = game:GetService("CollectionService")
local Graph = { neighbours = {} }

function Graph.build(maxDist: number)
	local pts = CollectionService:GetTagged("Waypoint")
	local params = RaycastParams.new(); params.FilterDescendantsInstances = pts
	for _, a in pts do
		Graph.neighbours[a] = {}
		for _, b in pts do
			local d = b.Position - a.Position
			if a ~= b and d.Magnitude <= maxDist and not workspace:Raycast(a.Position, d, params) then
				table.insert(Graph.neighbours[a], b)
			end
		end
	end
end

local function shuffle(t) for i = #t, 2, -1 do local j = math.random(i); t[i], t[j] = t[j], t[i] end return t end

local function randomDfs(start, goal)
	local stack, seen = { { start } }, { [start] = true }
	while #stack > 0 do
		local path = table.remove(stack)
		local last = path[#path]
		if last == goal then return path end
		for _, n in shuffle(table.clone(Graph.neighbours[last] or {})) do
			if not seen[n] then
				seen[n] = true
				local p = table.clone(path); table.insert(p, n); table.insert(stack, p)
			end
		end
	end
end

local function length(p) local d = 0 for i = 2, #p do d += (p[i].Position - p[i - 1].Position).Magnitude end return d end

function Graph.findPath(start, goal, intelligence: number)
	local best
	for _ = 1, intelligence do
		local p = randomDfs(start, goal)
		if p and (not best or length(p) < length(best)) then best = p end
	end
	return best
end
return Graph
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

public sealed class Waypoint { public Vector3 Position; public readonly List<Waypoint> Neighbours = new(); }

public sealed class WaypointGraph
{
    readonly Random _rng = new();

    public static void AutoLink(IReadOnlyList<Waypoint> pts, float maxDist, Func<Vector3, Vector3, bool> lineOfSight)
    {
        foreach (var a in pts)
            foreach (var b in pts)
                if (a != b && Vector3.Distance(a.Position, b.Position) <= maxDist && lineOfSight(a.Position, b.Position))
                    a.Neighbours.Add(b);
    }

    public List<Waypoint> FindPath(Waypoint start, Waypoint goal, int intelligence)
    {
        List<Waypoint> best = null;
        for (int i = 0; i < intelligence; i++)
        {
            var p = RandomDfs(start, goal);
            if (p != null && (best == null || Length(p) < Length(best))) best = p;
        }
        return best;
    }

    List<Waypoint> RandomDfs(Waypoint start, Waypoint goal)
    {
        var stack = new Stack<List<Waypoint>>(); stack.Push(new() { start });
        var seen = new HashSet<Waypoint> { start };
        while (stack.Count > 0)
        {
            var path = stack.Pop(); var last = path[^1];
            if (last == goal) return path;
            foreach (var n in last.Neighbours.OrderBy(_ => _rng.Next()))
                if (seen.Add(n)) stack.Push(new List<Waypoint>(path) { n });
        }
        return null;
    }

    static float Length(List<Waypoint> p) { float d = 0; for (int i = 1; i < p.Count; i++) d += Vector3.Distance(p[i - 1].Position, p[i].Position); return d; }
}
```

### Keep managers and UI apart (a jam mistake worth learning from)

**The tip:** In the Miz Jam game he merged the customer-manager logic and the customer-UI logic into one script. There were parallel arrays for customers at the desk, desk assignments and UI slots, all keyed by a generated customer ID. It worked, but he called it "the dumbest architecture I've ever made" and the first thing to refactor. It should have been three parts: a **manager** (customers, orders, patience), a **UI handler** the manager calls (or that listens to signals), and a **slot or sprite manager** for desk positions. The rule that also fixed his dating-sim jam: game state lives in one place and emits signals. UI only listens and renders. Godot's node structure nudges you toward this (a manager node plus a separate Control node), and he ignored it under time pressure.

**How to set it up:**

1. The manager owns the data and emits `customer_added(c)`, `customer_updated(c)` and `customer_left(c, satisfied)`.
2. The UI subscribes and creates or updates one panel per customer ID. It never mutates game state.
3. The slot manager assigns desk spots and queue spots. If none are free, the customer leaves.

**Godot (GDScript):**

```gdscript
# customer_manager.gd — data + rules only
class_name CustomerManager extends Node
signal customer_added(c: Dictionary)
signal customer_updated(c: Dictionary)
signal customer_left(c: Dictionary, satisfied: bool)
@export var slots: SlotManager
var customers := {}   # id -> {"id", "name", "items", "patience"}
var _next_id := 0

func spawn(customer_name: String, items: Array) -> void:
	var spot := slots.claim()
	if spot == null:
		return                                   # no room: they just leave
	var c := {"id": _next_id, "name": customer_name, "items": items, "patience": 1.0, "spot": spot}
	_next_id += 1
	customers[c.id] = c
	customer_added.emit(c)

func _process(delta: float) -> void:
	for c in customers.values():
		c.patience -= delta * 0.02
		customer_updated.emit(c)
		if c.patience <= 0.0:
			_remove(c, false)

func _remove(c: Dictionary, satisfied: bool) -> void:
	slots.release(c.spot)
	customers.erase(c.id)
	customer_left.emit(c, satisfied)

# customer_panel_list.gd — UI only listens
extends VBoxContainer
@export var manager: CustomerManager
@export var panel_scene: PackedScene
var panels := {}

func _ready() -> void:
	manager.customer_added.connect(_on_added)
	manager.customer_updated.connect(_on_updated)
	manager.customer_left.connect(_on_left)

func _on_updated(c: Dictionary) -> void:
	panels[c.id].set_patience(c.patience)

func _on_left(c: Dictionary, _satisfied: bool) -> void:
	panels[c.id].queue_free()
	panels.erase(c.id)

func _on_added(c: Dictionary) -> void:
	var p := panel_scene.instantiate()
	add_child(p)
	p.setup(c.name, c.items)
	panels[c.id] = p
```

**Roblox (Luau):**

```lua
-- Server ModuleScript CustomerManager: state + rules; replicate via attributes/RemoteEvents. No UI here.
local CustomerManager = { customers = {}, nextId = 0 }
local Changed = Instance.new("RemoteEvent"); Changed.Name = "CustomerChanged"; Changed.Parent = game.ReplicatedStorage

function CustomerManager.spawn(name: string, items: { string })
	local id = CustomerManager.nextId; CustomerManager.nextId += 1
	CustomerManager.customers[id] = { id = id, name = name, items = items, patience = 1 }
	Changed:FireAllClients("added", CustomerManager.customers[id])
end

function CustomerManager.step(dt: number)
	for id, c in CustomerManager.customers do
		c.patience -= dt * 0.02
		if c.patience <= 0 then
			CustomerManager.customers[id] = nil
			Changed:FireAllClients("left", { id = id, satisfied = false })
		end
	end
end
return CustomerManager

-- Client LocalScript CustomerUI: renders only.
-- Changed.OnClientEvent:Connect(function(kind, c)
--     if kind == "added" then makePanel(c) elseif kind == "left" then panels[c.id]:Destroy() end
-- end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class Customer { public int Id; public string Name; public List<string> Items = new(); public float Patience = 1f; public int Spot = -1; }

public sealed class SlotManager
{
    readonly bool[] _used;
    public SlotManager(int count) => _used = new bool[count];
    public int Claim() { for (int i = 0; i < _used.Length; i++) if (!_used[i]) { _used[i] = true; return i; } return -1; }
    public void Release(int i) { if (i >= 0) _used[i] = false; }
}

public sealed class CustomerManager
{
    readonly Dictionary<int, Customer> _customers = new();
    readonly SlotManager _slots; int _nextId;
    public event Action<Customer> Added, Updated;
    public event Action<Customer, bool> Left;

    public CustomerManager(SlotManager slots) => _slots = slots;

    public void Spawn(string name, List<string> items)
    {
        int spot = _slots.Claim();
        if (spot < 0) return;
        var c = new Customer { Id = _nextId++, Name = name, Items = items, Spot = spot };
        _customers[c.Id] = c; Added?.Invoke(c);
    }

    public void Tick(float dt)
    {
        foreach (var c in new List<Customer>(_customers.Values))
        {
            c.Patience -= dt * 0.02f; Updated?.Invoke(c);
            if (c.Patience <= 0) { _customers.Remove(c.Id); _slots.Release(c.Spot); Left?.Invoke(c, false); }
        }
    }
}
// The UI class subscribes to Added/Updated/Left and never touches CustomerManager's data.
```

## UI, menus, controls, dialogue and tutorials

### MENUS MENUS MENUS: nine-slicing

**The tip:** Stretching a menu box along one axis distorts its corners, and redrawing the panel at every size wastes art time. Nine-slicing cuts the panel into four corners (never scaled), four edges (each stretched along one axis) and a centre (stretched both ways). Most engines support it out of the box. (Code for all three engines is in the Sharper Games doc's nine-slicing entry: Godot `NinePatchRect`, Roblox `ScaleType.Slice`, a 9-quad C# draw.)

### Making UI Fast and Easy! Themes

**The tip:** Styling buttons one by one (pixel font, border) means restyling every one of them whenever the look changes, or copy-pasting and rewiring them. Put the styling in a **theme** object and assign it to the buttons; change the theme and every button updates. Godot has themes built in. In Unity he wrote his own crude theme component for the same effect; the concept works in any engine. He used it even for his level-editor plugin's in-engine buttons.

**Godot (GDScript):** usually done in the editor (a `Theme` resource on the root `Control`), but in code:

```gdscript
var theme := Theme.new()
var normal := StyleBoxTexture.new()
normal.texture = preload("res://ui/button.png")
normal.set_texture_margin_all(4)                    # nine-slice border
theme.set_stylebox("normal", "Button", normal)
theme.set_font("font", "Button", preload("res://ui/pixel_font.ttf"))
theme.set_color("font_color", "Button", Color("f4e9d0"))
$UIRoot.theme = theme                                # every Button under UIRoot uses it
```

**Roblox (Luau):** no theme object, so make one: a module of styles and a function that applies them to everything tagged.

```lua
-- ReplicatedStorage/UITheme.lua
local CollectionService = game:GetService("CollectionService")
local Theme = {
	Button = { BackgroundColor3 = Color3.fromRGB(40, 32, 52), TextColor3 = Color3.fromRGB(244, 233, 208), Font = Enum.Font.Arcade, TextSize = 18 },
}
local function apply(gui: Instance, style)
	for prop, v in style do (gui :: any)[prop] = v end
end
for tag, style in Theme do
	for _, g in CollectionService:GetTagged(tag) do apply(g, style) end
	CollectionService:GetInstanceAddedSignal(tag):Connect(function(g) apply(g, style) end)
end
return Theme
-- Tag buttons "Button" in Studio. Change Theme.Button once and every tagged button follows.
```

**C# (Relic Engine):**

```csharp
public sealed record ButtonStyle(Texture Panel, int Border, Font Font, Vector4 TextColor, Vector4 HoverTint);
public static class UiTheme { public static ButtonStyle Button = null!; }   // loaded from ui_theme.json at start

public sealed class Button
{
    public string Text = ""; public RectangleF Rect;
    public ButtonStyle? StyleOverride;                       // null = use the theme
    public void Draw(bool hovered)
    {
        var s = StyleOverride ?? UiTheme.Button;
        DrawNineSlice(s.Panel, Rect, s.Border, uiScale);
        DrawText(s.Font, Text, Rect, hovered ? s.HoverTint : s.TextColor);
    }
}
```

### An Easy Dialogue Fix! Typewriter text without word-wrap jumps

**The tip:** Revealing dialogue one letter at a time feels nicer than dumping it, but if you add letters to the box, word-wrapping kicks in mid-word and the word jumps to the next line while you're reading it (watch "impossible"). It's surprisingly distracting. Fix: put the whole text in the box at the start (so wrapping is already decided) and reveal characters by making them visible one at a time. Godot's text node has a `visible_characters` field for exactly this.

**Godot (GDScript):**

```gdscript
@onready var label: RichTextLabel = $Dialogue
func show_line(text: String, cps := 40.0) -> void:
	label.text = text                    # full text first: wrapping is computed now
	label.visible_characters = 0
	var t := create_tween()
	t.tween_property(label, "visible_characters", text.length(), text.length() / cps)
func skip() -> void:
	label.visible_characters = -1        # show all
```

**Roblox (Luau):** `TextLabel.MaxVisibleGraphemes` does the same thing.

```lua
local function showLine(label: TextLabel, text: string, cps: number)
	label.Text = text                        -- full text first
	label.MaxVisibleGraphemes = 0
	for i = 1, utf8.len(text) or #text do
		label.MaxVisibleGraphemes = i
		task.wait(1 / cps)
	end
	label.MaxVisibleGraphemes = -1
end
```

**C# (Relic Engine):**

```csharp
// Lay out the FULL string once, then draw only the first N glyphs of that layout.
public sealed class Typewriter
{
    List<PositionedGlyph> layout = new(); float shown; public float Cps = 40f;
    public void Show(string text, Font font, float maxWidth) { layout = font.Layout(text, maxWidth); shown = 0; }
    public void Update(float dt) => shown = MathF.Min(layout.Count, shown + Cps * dt);
    public void Draw(Vector2 at) { for (int i = 0; i < (int)shown; i++) DrawGlyph(layout[i], at); }
    public void Skip() => shown = layout.Count;
}
```

### Localization! Keys instead of text

**The tip:** Typing "pancakes" into a UI label, then adding an if-statement per language for every label, is a nightmare. Use **localization keys**: the label holds an ID (`PANCAKES`), and one file per language maps every key to its text. Switching language just swaps which file the game reads.

**Godot (GDScript):** make a CSV (`keys,en,es,zh`) and add it in Project Settings > Localization > Translations. Then put `PANCAKES` as a label's text and it translates automatically. In code:

```gdscript
$Label.text = tr("PANCAKES")
TranslationServer.set_locale("es")     # every auto-translated label updates
```

**Roblox (Luau):** use a `LocalizationTable` (Localization > Tools in Studio) and a Translator.

```lua
local LocalizationService = game:GetService("LocalizationService")
local ok, translator = pcall(function() return LocalizationService:GetTranslatorForPlayerAsync(game.Players.LocalPlayer) end)
if ok then label.Text = translator:FormatByKey("PANCAKES") end
-- Plain GUI text is also auto-translated from the table when AutoLocalize is on.
```

**C# (Relic Engine):**

```csharp
public static class Loc
{
    static Dictionary<string, string> table = new();
    public static void Load(string lang) =>
        table = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText($"loc/{lang}.json"))!;
    public static string T(string key) => table.TryGetValue(key, out var s) ? s : $"#{key}";  // visible when missing
}
// loc/en.json: { "PANCAKES": "Pancakes" }   loc/es.json: { "PANCAKES": "Panqueques" }
// label.Text = Loc.T("PANCAKES");
```

### Control Schemes! Default to what players already know

**The tip:** A common beginner mistake is jump on W in a 2D platformer. Most games with jumping put it on Space (W means "forward" in 3D games), so players' muscle memory will keep hitting the wrong key, and you'll get a flood of "clunky controls" feedback. Make keys remappable, and pick defaults by checking popular games in your genre. (There's a reason everyone uses WASD and not ESDF.)

**Godot (GDScript):**

```gdscript
# Defaults in Project Settings > Input Map: jump = Space + Gamepad A, dash = Shift + Gamepad RB.
# Remapping (saved through the settings file from the Programming section):
func _input(e: InputEvent) -> void:
	if waiting_for_action != "" and (e is InputEventKey or e is InputEventJoypadButton) and e.pressed:
		Settings.rebind(waiting_for_action, e)
		waiting_for_action = ""
		get_viewport().set_input_as_handled()
```

**Roblox (Luau):** bind through `ContextActionService` so keys come from your settings table and mobile gets buttons automatically.

```lua
local CAS = game:GetService("ContextActionService")
local binds = { Dash = { Enum.KeyCode.LeftShift, Enum.KeyCode.ButtonR1 } }   -- loaded from the player's settings
local function onDash(_, state) if state == Enum.UserInputState.Begin then dash() end end
CAS:BindAction("Dash", onDash, true, table.unpack(binds.Dash))
-- Rebind: CAS:UnbindAction("Dash") then BindAction again with the new KeyCode.
```

**C# (Relic Engine):**

```csharp
public enum GameAction { Jump, Dash, Attack, Interact }
public sealed class InputMap
{
    readonly Dictionary<GameAction, List<Key>> binds = new()
    { [GameAction.Jump] = new() { Key.Space }, [GameAction.Dash] = new() { Key.ShiftLeft } };
    public bool Pressed(GameAction a, KeyboardState kb) => binds[a].Any(kb.WasPressed);
    public void Rebind(GameAction a, Key k) { binds[a] = new() { k }; settings.Binds[a.ToString()] = k.ToString(); settings.Save(); }
}
```

### The Most Common Problem with Tutorials! Teach in context

**The tip:** Don't open the game with a dense "PowerPoint" tutorial. It delays play for people you worked hard to attract, and the info has no context yet, so it has to be explained in long text. Teach with context instead: Isidora can air-dash, so put an early obstacle that needs a mid-air dash, and show the Shift key on screen only when the player reaches it. The player teaches themselves, and tutorials get paced through the game.

**Godot (GDScript):**

```gdscript
# prompt_zone.gd (Area2D placed right before the gap that needs an air dash)
@export var action := "dash"
@export var hide_after_use := true
func _ready() -> void:
	body_entered.connect(func(b): if b.is_in_group("player") and not Persistence.has_key("tut/" + action): $Prompt.show())
	body_exited.connect(func(_b): $Prompt.hide())
func _unhandled_input(e: InputEvent) -> void:
	if $Prompt.visible and e.is_action_pressed(action) and hide_after_use:
		Persistence.set_key("tut/" + action)
		$Prompt.hide()
# $Prompt shows the CURRENT binding: InputMap.action_get_events(action)[0].as_text()
```

**Roblox (Luau):**

```lua
-- Client: a CanCollide=false part named "TutDash" in front of the gap; show a key hint while inside it.
local zone = workspace.Tutorials.TutDash :: BasePart
local hint = player.PlayerGui.Hints.DashHint :: TextLabel
local used = false

local function insidePart(part: BasePart, point: Vector3): boolean
	local p = part.CFrame:PointToObjectSpace(point)
	local h = part.Size / 2
	return math.abs(p.X) <= h.X and math.abs(p.Y) <= h.Y and math.abs(p.Z) <= h.Z
end

game:GetService("RunService").Heartbeat:Connect(function()
	local root = player.Character and player.Character:FindFirstChild("HumanoidRootPart") :: BasePart?
	hint.Visible = root ~= nil and insidePart(zone, root.Position) and not used
end)
-- When the dash action fires while the hint is visible: used = true, and save it so it never shows again.
```

**C# (Relic Engine):**

```csharp
public sealed class ContextPrompt
{
    public BoundingBox Zone; public GameAction Action; public string Key => $"tut/{Action}";
    public bool Visible(Player p, Persistence save) =>
        !save.Has(Key) && Zone.Contains(p.Position) != ContainmentType.Disjoint;
    public void OnActionUsed(Player p, Persistence save, GameAction a)
    { if (a == Action && Visible(p, save)) save.Set(Key); }
}
```

### A conversation system as a directed graph of typed nodes

**The tip:** For his dating sim Suitor Season, Kenneth explained his conversation manager. A conversation is a **directed graph** of nodes. A node is just data: an `id`, a `speaker`, a `line` and a `next` id. "Directed" means connections go one way, so Bob's reply leads to Alice's next line, not back to her first one ("like awkward co-workers"). Every conversation ends by pointing at one global `END_OF_CONVERSATION` node, which makes the end obvious when you read the data. Choices need different data, so each node gets a **type**. A dialogue node has a speaker, line and next. A choice node has a list of options, each with its own id, line and next, so a choice can lead into an entirely separate branch. Then the system becomes extensible: an `interest_change` node lowers a prince's interest when you say something rude, and you can add `item_gain`, `set_flag` ("you can only enter the cave after talking to him"), `heal_party` (Nurse Joy) or `conditional` ("she only says this if it's raining"). Complex behaviour then needs no bespoke code, just graph data the manager knows how to parse. The manager's only job is to traverse the graph, signal the UI and handle the end. In the jam version each prince had his own JSON file of conversations, chosen by the day and the prince's interest level.

**How to set it up:**

1. Store conversations as JSON: `{"id": "...", "nodes": {"a1": {"type": "dialogue", "speaker": "Alice", "line": "...", "next": "b1"}, ...}}`.
2. `ConversationManager.start(conv)` sets `current = "start"` and calls `_enter(node)`.
3. `_enter` matches on `type`. Dialogue → emit `show_line`, wait for advance. Choice → emit `show_choices`, wait for a pick. Effect nodes (interest, flag, item) → apply and immediately continue. Conditional → pick `next_true` or `next_false`. `END` → emit `finished`.

**Godot (GDScript):**

```gdscript
# conversation_manager.gd
class_name ConversationManager extends Node
signal show_line(speaker: String, line_id: String)
signal show_choices(options: Array)           # [{ "id", "line_id" }]
signal finished
const END := "END_OF_CONVERSATION"
var nodes := {}
var conv_id := ""
var current := ""
var flags := {}

func start(path: String) -> void:
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(path))
	conv_id = data.id
	nodes = data.nodes
	_enter(data.get("start", "start"))

func advance() -> void:                         # UI calls this when the player presses "next"
	var n: Dictionary = nodes[current]
	if n.type == "dialogue":
		_enter(n.next)

func choose(option_index: int) -> void:
	var n: Dictionary = nodes[current]
	_enter(n.options[option_index].next)

func _enter(id: String) -> void:
	current = id
	if id == END:
		finished.emit()
		return
	var n: Dictionary = nodes[id]
	match n.type:
		"dialogue":
			show_line.emit(n.speaker, "%s.%s" % [conv_id, id])   # line text comes from the localization table
		"choice":
			var opts := []
			for o in n.options:
				opts.append({"id": o.id, "line_id": "%s.%s" % [conv_id, o.id]})
			show_choices.emit(opts)
		"interest_change":
			get_tree().call_group("prince_" + n.prince, "change_interest", n.amount)
			_enter(n.next)
		"set_flag":
			flags[n.flag] = n.get("value", true)
			_enter(n.next)
		"conditional":
			_enter(n.next_true if flags.get(n.flag, false) else n.next_false)
		_:
			push_error("Unknown node type %s" % n.type)
```

**Roblox (Luau):**

```lua
-- ModuleScript ConversationManager (client-side presentation; server validates effects).
local Manager = { nodes = nil, current = nil, flags = {} }
Manager.ShowLine = Instance.new("BindableEvent")      -- (speaker, lineId)
Manager.ShowChoices = Instance.new("BindableEvent")   -- ({ {id, lineId} })
Manager.Finished = Instance.new("BindableEvent")
local EffectRemote = game.ReplicatedStorage:WaitForChild("ConversationEffect")
local END = "END_OF_CONVERSATION"

local enter
local HANDLERS = {
	dialogue = function(id, n) Manager.ShowLine:Fire(n.speaker, Manager.convId .. "." .. id) end,
	choice = function(id, n)
		local opts = {}
		for _, o in n.options do table.insert(opts, { id = o.id, lineId = Manager.convId .. "." .. o.id }) end
		Manager.ShowChoices:Fire(opts)
	end,
	interest_change = function(_, n) EffectRemote:FireServer("interest", n.prince, n.amount); enter(n.next) end,
	set_flag = function(_, n) Manager.flags[n.flag] = n.value ~= false; enter(n.next) end,
	conditional = function(_, n) enter(if Manager.flags[n.flag] then n.next_true else n.next_false) end,
}

function enter(id: string)
	Manager.current = id
	if id == END then Manager.Finished:Fire() return end
	local n = Manager.nodes[id]
	local h = HANDLERS[n.type]
	if h then h(id, n) else warn("Unknown node type", n.type) end
end

function Manager.start(conv)        -- conv = decoded JSON table { id = "...", nodes = {...}, start = "..." }
	Manager.convId, Manager.nodes = conv.id, conv.nodes
	enter(conv.start or "start")
end
function Manager.advance() local n = Manager.nodes[Manager.current]; if n.type == "dialogue" then enter(n.next) end end
function Manager.choose(i: number) enter(Manager.nodes[Manager.current].options[i].next) end
return Manager
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Text.Json;

public sealed class ConvNode
{
    public string Type { get; set; }          // dialogue | choice | interest_change | set_flag | conditional
    public string Speaker { get; set; }
    public string Next { get; set; }
    public string NextTrue { get; set; }
    public string NextFalse { get; set; }
    public string Flag { get; set; }
    public string Prince { get; set; }
    public int Amount { get; set; }
    public List<ConvOption> Options { get; set; }
}
public sealed class ConvOption { public string Id { get; set; } public string Next { get; set; } }
public sealed class Conversation { public string Id { get; set; } public string Start { get; set; } = "start"; public Dictionary<string, ConvNode> Nodes { get; set; } }

public sealed class ConversationManager
{
    public const string End = "END_OF_CONVERSATION";
    public event Action<string, string> ShowLine;           // speaker, lineId
    public event Action<List<(string id, string lineId)>> ShowChoices;
    public event Action Finished;
    public event Action<string, int> InterestChanged;
    public readonly HashSet<string> Flags = new();
    Conversation _c; string _cur;

    public void Start(string json) { _c = JsonSerializer.Deserialize<Conversation>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); Enter(_c.Start); }
    public void Advance() { if (_c.Nodes[_cur].Type == "dialogue") Enter(_c.Nodes[_cur].Next); }
    public void Choose(int i) => Enter(_c.Nodes[_cur].Options[i].Next);

    void Enter(string id)
    {
        _cur = id;
        if (id == End) { Finished?.Invoke(); return; }
        var n = _c.Nodes[id];
        switch (n.Type)
        {
            case "dialogue": ShowLine?.Invoke(n.Speaker, $"{_c.Id}.{id}"); break;
            case "choice": ShowChoices?.Invoke(n.Options.ConvertAll(o => (o.Id, $"{_c.Id}.{o.Id}"))); break;
            case "interest_change": InterestChanged?.Invoke(n.Prince, n.Amount); Enter(n.Next); break;
            case "set_flag": Flags.Add(n.Flag); Enter(n.Next); break;
            case "conditional": Enter(Flags.Contains(n.Flag) ? n.NextTrue : n.NextFalse); break;
            default: throw new InvalidOperationException($"Unknown node type {n.Type}");
        }
    }
}
```

### Auto mode, skip-seen-text mode and a history log (and localize from day one)

**The tip:** He asked dating-sim fans what his conversation system was missing. They named three features. **Auto mode** keeps advancing at the end of each line. He already had auto-advance for effect nodes, so he generalised it and added a toggle. **Skip mode** fast-forwards through dialogue nodes **you've already seen**, at a much higher text speed, and turns itself off at the first unseen node. That needs a **persistent "seen" record across all save files**, because players expect to skip text they read in a previous playthrough. So it's separate from the save system: a list of composite IDs (prince + conversation + node), stored as dictionaries per conversation for fast lookup, and split into one file per prince so only the relevant one is in memory. He added a variable text speed (a settings option anyway) for skip. The **log** is a ring buffer of the last 100 lines. Full history would need an overflow file and pagination. And the lesson: **don't store the actual text in the nodes**. Store composite IDs and look the text up through a localization table, otherwise localizing later is a rewrite.

**How to set it up:**

1. `SeenStore`: `Dictionary<conv_id, Set<node_id>>` saved to `user://seen_<prince>.json` at autosave and at conversation end, loaded at boot. Never reset with a new save.
2. On every dialogue node: `seen.mark(conv, node)`. In skip mode, if `seen.has(conv, node)`, advance after 0.05 s at 10× text speed. Otherwise turn skip off.
3. Auto mode: after the line finishes typing, wait `0.8 + chars * 0.02` s, then advance.
4. Log: push `{speaker, line_id}`, drop the oldest beyond 100, and render by looking up `line_id` in the strings table.

**Godot (GDScript):**

```gdscript
# seen_store.gd — autoload. Persists across ALL save files.
extends Node
var seen := {}   # conv_id -> {node_id: true}

func _ready() -> void:
	if FileAccess.file_exists("user://seen.json"):
		seen = JSON.parse_string(FileAccess.get_file_as_string("user://seen.json"))

func mark(conv: String, node: String) -> void:
	seen.get_or_add(conv, {})[node] = true

func has_seen(conv: String, node: String) -> bool:
	return seen.has(conv) and seen[conv].has(node)

func flush() -> void:
	FileAccess.open("user://seen.json", FileAccess.WRITE).store_string(JSON.stringify(seen))

# dialogue_box.gd — auto, skip, log
extends Control
@export var manager: ConversationManager
const LOG_MAX := 100
var auto_mode := false
var skip_mode := false
var base_cps := 40.0               # characters per second (settings menu)
var log_lines: Array = []

func _ready() -> void:
	manager.show_line.connect(_on_line)

func _on_line(speaker: String, line_id: String) -> void:
	var parts := line_id.split(".")
	var conv := parts[0]
	var node := parts[1]
	if skip_mode and not SeenStore.has_seen(conv, node):
		skip_mode = false            # stop at the first unseen line
	SeenStore.mark(conv, node)
	log_lines.append({"speaker": speaker, "line_id": line_id})
	if log_lines.size() > LOG_MAX:
		log_lines.pop_front()
	var text := tr(line_id)          # localization table lookup
	$Speaker.text = speaker
	$Text.text = text
	$Text.visible_characters = 0
	var cps := base_cps * (10.0 if skip_mode else 1.0)
	var t := create_tween()
	t.tween_property($Text, "visible_characters", text.length(), text.length() / cps)
	await t.finished
	if skip_mode:
		await get_tree().create_timer(0.05).timeout
		manager.advance()
	elif auto_mode:
		await get_tree().create_timer(0.8 + text.length() * 0.02).timeout
		manager.advance()
```

**Roblox (Luau):**

```lua
-- Server: persistent "seen lines" per player across all save slots (separate DataStore key).
local DataStoreService = game:GetService("DataStoreService")
local seenStore = DataStoreService:GetDataStore("SeenDialogue_v1")
local cache = {} -- [player] = { [convId] = { [nodeId] = true } }

game.Players.PlayerAdded:Connect(function(p)
	local ok, data = pcall(function() return seenStore:GetAsync(tostring(p.UserId)) end)
	cache[p] = ok and data or {}
end)
game.Players.PlayerRemoving:Connect(function(p)
	if cache[p] then pcall(function() seenStore:SetAsync(tostring(p.UserId), cache[p]) end) end
	cache[p] = nil
end)

local Seen = {}
function Seen.mark(p, conv: string, node: string)
	cache[p][conv] = cache[p][conv] or {}
	cache[p][conv][node] = true
end
function Seen.has(p, conv: string, node: string): boolean
	return cache[p][conv] ~= nil and cache[p][conv][node] == true
end
return Seen

-- Client dialogue box logic (sketch):
-- if skipMode and not seenRemote:InvokeServer(conv, node) then skipMode = false end
-- table.insert(logLines, { speaker, lineId }); if #logLines > 100 then table.remove(logLines, 1) end
-- textLabel.Text = Strings[lineId]  -- localization table, never inline text
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

public sealed class SeenStore
{
    readonly string _path;
    Dictionary<string, HashSet<string>> _seen = new();
    public SeenStore(string path) { _path = path; if (File.Exists(path)) _seen = JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(File.ReadAllText(path)); }
    public void Mark(string conv, string node) { if (!_seen.TryGetValue(conv, out var s)) _seen[conv] = s = new(); s.Add(node); }
    public bool Has(string conv, string node) => _seen.TryGetValue(conv, out var s) && s.Contains(node);
    public void Flush() => File.WriteAllText(_path, JsonSerializer.Serialize(_seen));
}

public sealed class DialogueLog
{
    readonly Queue<(string speaker, string lineId)> _lines = new();
    public int Max = 100;
    public void Push(string speaker, string lineId) { _lines.Enqueue((speaker, lineId)); while (_lines.Count > Max) _lines.Dequeue(); }
    public IEnumerable<(string speaker, string text)> Render(Func<string, string> localize) { foreach (var (s, id) in _lines) yield return (s, localize(id)); }
}

public sealed class DialoguePlayback
{
    public bool Auto, Skip; public float BaseCps = 40f;
    public float CharsPerSecond => BaseCps * (Skip ? 10f : 1f);
    // Returns how long to wait after the line finishes before auto-advancing, or null to wait for input.
    public float? AdvanceDelay(string conv, string node, int length, SeenStore seen)
    {
        if (Skip && !seen.Has(conv, node)) Skip = false;
        seen.Mark(conv, node);
        if (Skip) return 0.05f;
        if (Auto) return 0.8f + length * 0.02f;
        return null;
    }
}
```

### Lines that fit the emotional moment

**The tip:** His critique of *12 Minutes*: the voice acting is phenomenal, but the dialogue system keeps breaking the mood. After the most harrowing scene, when the time loop finally resets and the player feels pure relief, the husband says "Oh, are you serious?". It's a generic "loop reset" line with the opposite emotion, and he checked 30+ playthroughs, all ruined the same way. The wife jokes casually after you show wrong evidence even while she's supposed to be scared. She forgets the danger you just explained to her when the cop arrives. The fix is structural: track **context** (what just happened, what the character knows, the emotional state) and pick lines from it. Don't fire the same reaction line from any trigger.

**How to set it up:**

1. Keep a small context state: `mood` (calm/tense/terrified/relieved), `knows` flags (knows about the loop, knows about the cop) and `last_event`.
2. Each reaction has variants with conditions. The selector picks the most specific variant whose conditions match.
3. Events update the context *before* the line is chosen (for example, "loop reset after a death scene" sets mood = relieved).

**Godot (GDScript):**

```gdscript
# reaction_lines.gd
class_name ReactionLines extends Node
var context := {"mood": "calm", "knows_loop": false, "last_event": ""}
# event -> variants, most specific first: {"when": {...}, "line": "line_id"}
var table := {
	"loop_reset": [
		{"when": {"last_event": "witnessed_death"}, "line": "husband.relief_thank_god"},
		{"when": {"mood": "tense"}, "line": "husband.reset_again_tense"},
		{"when": {}, "line": "husband.reset_generic"},
	],
	"wrong_evidence": [
		{"when": {"mood": "terrified"}, "line": "wife.not_now_please"},
		{"when": {}, "line": "wife.joking_shrug"},
	],
}

func react(event: String) -> String:
	for v in table.get(event, []):
		var ok := true
		for k in v.when:
			if context.get(k) != v.when[k]:
				ok = false
				break
		if ok:
			context.last_event = event
			return v.line
	return ""

func set_mood(m: String) -> void:
	context.mood = m
```

**Roblox (Luau):**

```lua
-- ModuleScript ReactionLines: condition-matched variants (most specific first).
local Reaction = { context = { mood = "calm", knowsLoop = false, lastEvent = "" } }
local TABLE = {
	loop_reset = {
		{ when = { lastEvent = "witnessed_death" }, line = "husband.relief_thank_god" },
		{ when = { mood = "tense" }, line = "husband.reset_again_tense" },
		{ when = {}, line = "husband.reset_generic" },
	},
	wrong_evidence = {
		{ when = { mood = "terrified" }, line = "wife.not_now_please" },
		{ when = {}, line = "wife.joking_shrug" },
	},
}

function Reaction.react(event: string): string?
	for _, v in TABLE[event] or {} do
		local ok = true
		for k, val in v.when do if Reaction.context[k] ~= val then ok = false break end end
		if ok then Reaction.context.lastEvent = event return v.line end
	end
	return nil
end
return Reaction
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Linq;

public sealed class ReactionLines
{
    public readonly Dictionary<string, string> Context = new() { ["mood"] = "calm", ["last_event"] = "" };
    readonly Dictionary<string, List<(Dictionary<string, string> when, string line)>> _table = new();

    public void Add(string evt, string line, params (string key, string value)[] when)
    {
        if (!_table.TryGetValue(evt, out var list)) _table[evt] = list = new();
        list.Add((when.ToDictionary(w => w.key, w => w.value), line));
        list.Sort((a, b) => b.when.Count.CompareTo(a.when.Count));   // most specific first
    }

    public string React(string evt)
    {
        if (!_table.TryGetValue(evt, out var list)) return null;
        foreach (var (when, line) in list)
            if (when.All(kv => Context.TryGetValue(kv.Key, out var v) && v == kv.Value)) { Context["last_event"] = evt; return line; }
        return null;
    }
}
```

### Dialogue box polish: no orphan words, no mid-word wrapping

**The tip:** Reviewing Tethergeist he pointed out two text-box details. **Orphans**: a single word alone on the last line looks bad. Hearthstone had rules against them, so push one more word down. **Typewriter wrap**: when text types out letter by letter, a long word starts on one line and then jumps to the next once it no longer fits. Lay out the *full* text first and reveal characters into that fixed layout.

**How to set it up:**

1. Wrap the whole string up front with your font metrics. If the last line has one word and the line above has more than one, move the last word of the previous line down.
2. Insert explicit line breaks (`\n`) into the string, then typewrite by revealing characters (`visible_characters`) on the pre-wrapped text.

**Godot (GDScript):**

```gdscript
# wrap_no_orphans.gd
static func wrap(text: String, font: Font, font_size: int, max_width: float) -> String:
	var words := text.split(" ")
	var lines: Array[PackedStringArray] = [PackedStringArray()]
	for w in words:
		var candidate := " ".join(lines[-1] + PackedStringArray([w]))
		if font.get_string_size(candidate, HORIZONTAL_ALIGNMENT_LEFT, -1, font_size).x > max_width and lines[-1].size() > 0:
			lines.append(PackedStringArray([w]))
		else:
			lines[-1].append(w)
	# fix an orphan: last line has 1 word, previous line has 2+
	if lines.size() >= 2 and lines[-1].size() == 1 and lines[-2].size() > 2:
		var moved := lines[-2][lines[-2].size() - 1]
		lines[-2].remove_at(lines[-2].size() - 1)
		lines[-1].insert(0, moved)
	var out := PackedStringArray()
	for l in lines:
		out.append(" ".join(l))
	return "\n".join(out)

# usage: label.autowrap_mode = TextServer.AUTOWRAP_OFF
#        label.text = wrap(full_text, label.get_theme_font("font"), label.get_theme_font_size("font_size"), label.size.x)
#        then tween label.visible_characters from 0 to label.text.length()
```

**Roblox (Luau):**

```lua
local TextService = game:GetService("TextService")

local function wrapNoOrphans(text: string, font: Enum.Font, size: number, maxWidth: number): string
	local lines = { {} }
	for word in string.gmatch(text, "%S+") do
		local cur = lines[#lines]
		local candidate = table.concat(cur, " ") .. (if #cur > 0 then " " else "") .. word
		local w = TextService:GetTextSize(candidate, size, font, Vector2.new(10000, 1000)).X
		if w > maxWidth and #cur > 0 then table.insert(lines, { word }) else table.insert(cur, word) end
	end
	local n = #lines
	if n >= 2 and #lines[n] == 1 and #lines[n - 1] > 2 then
		table.insert(lines[n], 1, table.remove(lines[n - 1]))
	end
	local out = {}
	for _, l in lines do table.insert(out, table.concat(l, " ")) end
	return table.concat(out, "\n")
end

-- Typewriter on pre-wrapped text: label.Text = wrapped; then increase label.MaxVisibleGraphemes over time.
return wrapNoOrphans
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public static class TextWrap
{
    // measure(text) returns the pixel width with your font.
    public static string WrapNoOrphans(string text, Func<string, float> measure, float maxWidth)
    {
        var lines = new List<List<string>> { new() };
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var cur = lines[^1];
            string candidate = cur.Count == 0 ? word : string.Join(' ', cur) + " " + word;
            if (measure(candidate) > maxWidth && cur.Count > 0) lines.Add(new() { word });
            else cur.Add(word);
        }
        if (lines.Count >= 2 && lines[^1].Count == 1 && lines[^2].Count > 2)
        {
            var moved = lines[^2][^1]; lines[^2].RemoveAt(lines[^2].Count - 1); lines[^1].Insert(0, moved);
        }
        return string.Join('\n', lines.ConvertAll(l => string.Join(' ', l)));
    }
    // Typewriter: render the wrapped string with only the first N glyphs visible.
}
```

### UI clarity: show when you can act and what just happened

**The tip:** From his reviews. In *Witch Way* (a memory-match roguelike), slow card tweens felt unresponsive. The game needs feedback on **when you can click**, and it needs to **communicate effects** (a log bar or an animation showing what happened). In Tethergeist, reusing the collectible's sprite as the UI counter was confusing. In Shortcutter (a web game), restart was bound to a movement-adjacent key. Use a dedicated quick-restart key (R), and never Escape in a browser game, because Escape exits fullscreen. In his dice horror game, the UI was **diegetic**: a phone held in the hand shows the info, doubles as the flashlight, and its battery is the timer (lose the light and you lose). In the Miz Jam game, a status line per character ("going to the warehouse", "brewing an elixir") made a busy screen readable.

**How to set it up:**

1. Input lock with a visible state: while animations resolve, dim the board or show a "wait" cursor. When ready, pulse the clickable things.
2. An effect log: every effect pushes a short message. Show the last 3 and fade older ones.
3. Bind restart to its own key, with a 0.3 s hold to avoid accidents.

**Godot (GDScript):**

```gdscript
# board_ui.gd
extends Control
signal input_ready_changed(ready: bool)
var input_ready := true
@onready var log_box: VBoxContainer = $EffectLog

func set_input_ready(r: bool) -> void:
	input_ready = r
	modulate = Color.WHITE if r else Color(0.75, 0.75, 0.75)
	mouse_default_cursor_shape = Control.CURSOR_ARROW if r else Control.CURSOR_WAIT
	input_ready_changed.emit(r)

func play_resolution(tweens: Array[Tween]) -> void:
	set_input_ready(false)
	for t in tweens:
		await t.finished
	set_input_ready(true)

func log_effect(msg: String) -> void:
	var l := Label.new()
	l.text = msg
	log_box.add_child(l)
	while log_box.get_child_count() > 3:
		log_box.get_child(0).queue_free()
	create_tween().tween_property(l, "modulate:a", 0.0, 3.0).set_delay(2.0)

# restart.gd — hold R for 0.3 s
var hold := 0.0
func _process(delta: float) -> void:
	hold = hold + delta if Input.is_action_pressed("restart") else 0.0
	if hold >= 0.3:
		hold = 0.0
		get_tree().reload_current_scene()
```

**Roblox (Luau):**

```lua
-- LocalScript: input lock + effect log + hold-to-restart.
local UIS = game:GetService("UserInputService")
local TweenService = game:GetService("TweenService")
local gui = script.Parent
local board, logFrame = gui:WaitForChild("Board"), gui:WaitForChild("EffectLog")
local inputReady = true

local function setInputReady(r: boolean)
	inputReady = r
	board.BackgroundTransparency = if r then 0 else 0.4
	for _, b in board:GetDescendants() do if b:IsA("GuiButton") then b.Active = r end end
end

local function logEffect(msg: string)
	local l = Instance.new("TextLabel")
	l.Size = UDim2.new(1, 0, 0, 20); l.BackgroundTransparency = 1; l.Text = msg; l.Parent = logFrame
	local labels = {}
	for _, c in logFrame:GetChildren() do if c:IsA("TextLabel") then table.insert(labels, c) end end
	if #labels > 3 then labels[1]:Destroy() end
	task.delay(2, function() TweenService:Create(l, TweenInfo.new(3), { TextTransparency = 1 }):Play() end)
end

local holdStart
UIS.InputBegan:Connect(function(i, gp) if not gp and i.KeyCode == Enum.KeyCode.R then holdStart = os.clock() end end)
UIS.InputEnded:Connect(function(i)
	if i.KeyCode == Enum.KeyCode.R and holdStart and os.clock() - holdStart >= 0.3 then
		game.ReplicatedStorage.RestartRemote:FireServer()
	end
	holdStart = nil
end)
return { setInputReady = setInputReady, logEffect = logEffect }
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;

public sealed class BoardInputGate
{
    int _pending;                       // animations still resolving
    public bool InputReady => _pending == 0;
    public void BeginAnimation() => _pending++;
    public void EndAnimation() { if (_pending > 0) _pending--; }
    // UI: dim the board and show a wait cursor while !InputReady; pulse clickables when it flips to true.
}

public sealed class EffectLog
{
    readonly LinkedList<(string msg, float age)> _items = new();
    public int Max = 3; public float Visible = 2f, Fade = 3f;
    public void Push(string msg) { _items.AddLast((msg, 0)); while (_items.Count > Max) _items.RemoveFirst(); }
    public IEnumerable<(string msg, float alpha)> Tick(float dt)
    {
        var node = _items.First;
        while (node != null)
        {
            var next = node.Next;
            var (m, a) = node.Value; a += dt; node.Value = (m, a);
            float alpha = a < Visible ? 1 : 1 - (a - Visible) / Fade;
            if (alpha <= 0) _items.Remove(node); else yield return (m, alpha);
            node = next;
        }
    }
}

public sealed class HoldToRestart
{
    float _t; public float HoldTime = 0.3f;
    public bool Tick(float dt, bool held) { _t = held ? _t + dt : 0; if (_t < HoldTime) return false; _t = 0; return true; }
}
```

### End-of-run results screens that make players want "one more"

**The tip:** Two of his games ended a run with a graded summary. In the relay jam, one dev added a **Yoshi's Island-style results screen** (deaths, collectibles, time → a letter grade). In the TeamSeas game, each in-game day ends with the trash you recycled emptying into a bin (so you feel how well you did), then a grade, then money from "donations" based on the grade, then an upgrade shop, then the next day. The win condition is a perfect day with no trash reaching the ocean. The structure is the key: **break the game into rounds, grade each round, explain how the grade was earned, and convert it into currency for upgrades.** In the Miz Jam game, adding a visible gold counter late on fixed "no reason to keep playing".

**How to set it up:**

1. Track round stats: time, deaths, collected / total, missed.
2. Grade = weighted score mapped to letters (S/A/B/C/D) with clear thresholds. Show each stat's contribution, animating the tallies.
3. Currency = base + grade bonus. Then the shop, then the next round. A perfect round can be the win condition.

**Godot (GDScript):**

```gdscript
# round_results.gd
class_name RoundResults extends Control
const GRADES := [[0.95, "S"], [0.85, "A"], [0.7, "B"], [0.5, "C"], [0.0, "D"]]

static func score(collected: int, total: int, deaths: int, time_s: float, par_s: float) -> float:
	var collect := float(collected) / maxf(total, 1)
	var survival := 1.0 / (1.0 + deaths * 0.5)
	var speed := clampf(par_s / maxf(time_s, 0.01), 0.0, 1.0)
	return collect * 0.5 + survival * 0.3 + speed * 0.2

static func grade(s: float) -> String:
	for g in GRADES:
		if s >= g[0]:
			return g[1]
	return "D"

func show_results(stats: Dictionary) -> void:
	var s := score(stats.collected, stats.total, stats.deaths, stats.time, stats.par)
	for row in [["Collected", "%d / %d" % [stats.collected, stats.total]], ["Deaths", str(stats.deaths)], ["Time", "%.1fs" % stats.time]]:
		var l := Label.new()
		l.text = "%s: %s" % row
		l.modulate.a = 0.0
		$Rows.add_child(l)
		await create_tween().tween_property(l, "modulate:a", 1.0, 0.3).finished
	$Grade.text = grade(s)
	$Grade.scale = Vector2.ONE * 2.0
	create_tween().tween_property($Grade, "scale", Vector2.ONE, 0.25).set_trans(Tween.TRANS_BACK)
	stats.money_earned = 50 + int(s * 100)
```

**Roblox (Luau):**

```lua
-- ModuleScript RoundResults (server computes; client animates)
local RoundResults = {}
local GRADES = { { 0.95, "S" }, { 0.85, "A" }, { 0.7, "B" }, { 0.5, "C" }, { 0, "D" } }

function RoundResults.score(st): number
	local collect = st.collected / math.max(st.total, 1)
	local survival = 1 / (1 + st.deaths * 0.5)
	local speed = math.clamp(st.par / math.max(st.time, 0.01), 0, 1)
	return collect * 0.5 + survival * 0.3 + speed * 0.2
end

function RoundResults.grade(s: number): string
	for _, g in GRADES do if s >= g[1] then return g[2] end end
	return "D"
end

function RoundResults.finish(player: Player, st)
	local s = RoundResults.score(st)
	local leaderstats = player:FindFirstChild("leaderstats")
	local money = 50 + math.floor(s * 100)
	if leaderstats then leaderstats.Money.Value += money end
	game.ReplicatedStorage.ShowResults:FireClient(player, st, RoundResults.grade(s), money)
end
return RoundResults
```

**C# (Relic Engine):**

```csharp
using System;

public sealed record RoundStats(int Collected, int Total, int Deaths, float Time, float Par);

public static class RoundResults
{
    static readonly (float min, string letter)[] Grades = { (0.95f, "S"), (0.85f, "A"), (0.7f, "B"), (0.5f, "C"), (0f, "D") };

    public static float Score(RoundStats s)
    {
        float collect = (float)s.Collected / Math.Max(s.Total, 1);
        float survival = 1f / (1f + s.Deaths * 0.5f);
        float speed = Math.Clamp(s.Par / Math.Max(s.Time, 0.01f), 0f, 1f);
        return collect * 0.5f + survival * 0.3f + speed * 0.2f;
    }

    public static string Grade(float score) { foreach (var (min, l) in Grades) if (score >= min) return l; return "D"; }
    public static int Money(float score) => 50 + (int)(score * 100);
}
```

## Game design and playtesting

### Bounded Rationality! Player-facing heuristics

**The tip:** Designers assume players pick the best of three upgrades. Real people, with limited time, information and attention, pick something that's *good enough* (bounded rationality). That's good: as players learn, their "good enough" grows into "best", and that shift is very satisfying. But new players who keep failing to make even good-enough choices quit. Give them **player-facing heuristics**, easy shortcuts to a decent decision. Rarity is the classic: a legendary next to two commons is an easy pick even for someone who knows nothing.

**Godot (GDScript):**

```gdscript
enum Rarity { COMMON, RARE, LEGENDARY }
const RARITY_COLOR := {Rarity.COMMON: Color("b0b0b0"), Rarity.RARE: Color("4aa3ff"), Rarity.LEGENDARY: Color("ffb000")}
const RARITY_WEIGHT := {Rarity.COMMON: 70, Rarity.RARE: 25, Rarity.LEGENDARY: 5}
func style_card(card: PanelContainer, upgrade: UpgradeData) -> void:
	card.self_modulate = RARITY_COLOR[upgrade.rarity]      # the heuristic: colour = how good
	card.get_node("Glow").visible = upgrade.rarity == Rarity.LEGENDARY
```

**Roblox (Luau):**

```lua
local RarityColor = { Common = Color3.fromRGB(176, 176, 176), Rare = Color3.fromRGB(74, 163, 255), Legendary = Color3.fromRGB(255, 176, 0) }
local function styleCard(card: Frame, upgrade)
	card.BackgroundColor3 = RarityColor[upgrade.Rarity]
	(card:FindFirstChildOfClass("UIStroke") :: UIStroke).Thickness = if upgrade.Rarity == "Legendary" then 3 else 1
end
```

**C# (Relic Engine):**

```csharp
public enum Rarity { Common, Rare, Legendary }
static readonly Dictionary<Rarity, (Vector4 Color, int Weight)> RarityInfo = new()
{ [Rarity.Common] = (new(0.7f, 0.7f, 0.7f, 1), 70), [Rarity.Rare] = (new(0.3f, 0.64f, 1, 1), 25), [Rarity.Legendary] = (new(1, 0.69f, 0, 1), 5) };
// Card border colour = RarityInfo[u.Rarity].Color; draw weights from RarityInfo too, so the signal stays honest.
```

### &#91;Placeholder title, change later\]: the visual minimum

**The tip:** Playtesters can't ignore placeholders, however you ask, because presentation is part of design. But you want to test before all the art and polish exist. Aim for the **visual minimum**: placeholder assets, implemented well enough to communicate the mechanic. His crumbling platforms were plain squares that vanished after a second: unreadable and awful. With wiggling pieces and cracked edges (it will break), a timer on the front (when), and a simple break particle (it broke), the same placeholder mechanic got meaningful feedback.

**Godot (GDScript):**

```gdscript
# crumble_platform.gd (StaticBody2D)
@export var delay := 1.0
@export var respawn := 3.0
var t := -1.0
func on_player_landed() -> void:
	if t < 0.0: t = delay
func _process(delta: float) -> void:
	if t < 0.0: return
	t -= delta
	$Sprite2D.position.x = randf_range(-1, 1) * (1.0 - t / delay) * 2.0   # wiggle grows
	$Timer.text = "%.1f" % maxf(t, 0.0)                                   # readable countdown
	if t <= 0.0:
		$CPUParticles2D.restart()                                          # it broke
		$CollisionShape2D.set_deferred("disabled", true); $Sprite2D.hide()
		t = -1.0
		await get_tree().create_timer(respawn).timeout
		$CollisionShape2D.set_deferred("disabled", false); $Sprite2D.show()
```

**Roblox (Luau):**

```lua
local function crumble(platform: BasePart, delay: number, respawn: number)
	local busy = false
	platform.Touched:Connect(function(hit)
		if busy or not hit.Parent:FindFirstChildOfClass("Humanoid") then return end
		busy = true
		local origin = platform.CFrame
		local t0 = os.clock()
		while os.clock() - t0 < delay do                      -- wiggle harder as time runs out
			local k = (os.clock() - t0) / delay
			platform.CFrame = origin * CFrame.new(math.random(-10, 10) / 100 * k, 0, 0)
			task.wait()
		end
		platform.CFrame = origin
		platform.ParticleEmitter:Emit(20)
		platform.Transparency, platform.CanCollide = 1, false
		task.wait(respawn)
		platform.Transparency, platform.CanCollide, busy = 0, true, false
	end)
end
```

**C# (Relic Engine):**

```csharp
public sealed class CrumblePlatform : Entity
{
    public float Delay = 1f, Respawn = 3f; float t = -1, down;
    public void OnPlayerLanded() { if (t < 0 && down <= 0) t = Delay; }
    public override void Update(float dt)
    {
        if (down > 0) { down -= dt; if (down <= 0) { Solid = true; Visible = true; } return; }
        if (t < 0) return;
        t -= dt;
        VisualOffset = new Vector3((Random.Shared.NextSingle() - 0.5f) * (1 - t / Delay) * 0.1f, 0, 0);
        CountdownText = MathF.Max(t, 0).ToString("0.0");
        if (t <= 0) { Particles.Burst("crumble", Position); Solid = false; Visible = false; down = Respawn; t = -1; }
    }
}
```

### How to Playtest! Testers find problems, not solutions

**The tip:** Playtesters are very good at spotting problems and bad at proposing fixes. When several said "the pogo needs an input buffer" (it already had one), the useful move was to ask what problem a buffer would solve: "I pressed the button and nothing happened". That led to the real fix, a shorter wind-up and a frame-1 hitbox (see Combat). Treat every suggestion as a clue to a problem.

**How to set it up:**

1. Record playtests (screen plus input display) so you can see what they pressed and when.
2. For each suggestion, write "What did they feel?" before "What will I change?".
3. Log inputs with timestamps in test builds (below) to check "it ate my input" reports.

**Godot (GDScript):**

```gdscript
# input_log.gd (autoload, test builds only)
var log: Array[String] = []
func _input(e: InputEvent) -> void:
	for a in ["jump", "attack", "dash", "pogo"]:
		if e.is_action_pressed(a):
			log.append("%d %s state=%s" % [Engine.get_physics_frames(), a, Player.state_name()])
func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_CLOSE_REQUEST:
		FileAccess.open("user://input_log.txt", FileAccess.WRITE).store_string("\n".join(log))
```

**Roblox (Luau):**

```lua
-- Client, test place only: log actions with the frame and character state, send to the server on demand.
local log = {}
local frame = 0
game:GetService("RunService").Heartbeat:Connect(function() frame += 1 end)
game:GetService("UserInputService").InputBegan:Connect(function(input, processed)
	if processed then return end
	table.insert(log, ("%d %s %s"):format(frame, input.KeyCode.Name, humanoid:GetState().Name))
end)
```

**C# (Relic Engine):**

```csharp
[Conditional("PLAYTEST")]
void LogInput(long frame, GameAction a, string state) => inputLog.Add($"{frame} {a} state={state}");
// On quit: File.WriteAllLines("input_log.txt", inputLog);
```

### How to handle Rewards? Don't reward hard optional bosses with power

**The tip:** Players who beat a very hard hidden boss (he stood a cat sprite in for it to avoid spoilers) are skilled enough already; giving them more power trivialises the rest of the game. Reward without power: a **lore reveal** (a hidden room with a juicy journal), **cosmetics** (outfits, alternate music, a sound pack, skins) or **more challenge** (a key to another hard boss or platforming gauntlet).

**How to set it up:** make the reward data say what kind it is, so power rewards on optional content are easy to catch in review.

**Godot / Roblox / C#:** a reward table such as `{ id = "cat_boss", kind = "cosmetic", grants = "outfit_cat" }`, with a simple check in your content audit (an editor script, a Studio plugin or a unit test) that flags any optional boss whose reward `kind` is `"power"`.

### Risks and Rewards! What are you incentivising?

**The tip:** Taking risks is fun, but players do whatever gives them the best chance of winning, even if it's boring. He added health regeneration to make players fight more aggressively; instead they stood around waiting to heal to full before every fight. Anything low-risk and high-reward becomes the default, and a truly risk-free strategy will be used even if it ruins the game. Before adding something, ask what behaviour it actually rewards.

**How to set it up:** if you want aggression, reward it directly: regenerate health *by dealing damage* (Bloodborne-style rally) rather than over time.

**Godot (GDScript):**

```gdscript
var rally := 0.0                  # health you can win back after being hit
func on_damaged(amount: float) -> void:
	hp -= amount; rally = amount
func on_hit_enemy(damage: float) -> void:
	var back := minf(rally, damage * 0.5)   # attacking, not waiting, restores health
	hp += back; rally -= back
func _process(delta: float) -> void:
	rally = maxf(0.0, rally - 2.0 * delta)  # the window closes if you hang back
```

**Roblox (Luau):**

```lua
-- Server, per player
local rally = 0
humanoid.HealthChanged:Connect(function(new) if new < lastHealth then rally = lastHealth - new end; lastHealth = new end)
local function onPlayerDealtDamage(damage: number)
	local back = math.min(rally, damage * 0.5)
	humanoid.Health += back; rally -= back
end
-- In Heartbeat: rally = math.max(0, rally - 2 * dt)
```

**C# (Relic Engine):**

```csharp
float rally;
public void OnDamaged(float amount) { Hp -= amount; rally = amount; }
public void OnHitEnemy(float damage) { float back = MathF.Min(rally, damage * 0.5f); Hp += back; rally -= back; }
public void Update(float dt) => rally = MathF.Max(0, rally - 2f * dt);
```

### Stress? Squeeze and release

**The tip:** A stress-free game isn't fun, and a game that's all stress isn't either. **Squeeze** the player with challenges, then **release** with rewards, level-ups and, one of the strongest, a checkpoint after a hard section. Too much squeeze without release and players get frustrated and quit; too much release and they get bored and quit. Balancing the two is basically how fun your game is.

**Godot (GDScript):**

```gdscript
# checkpoint.gd (Area2D) — the release beat
func _on_body_entered(b: Node) -> void:
	if not b.is_in_group("player"): return
	Persistence.set_key("checkpoint", {"level": get_tree().current_scene.scene_file_path, "pos": global_position})
	b.heal_full()
	$Flame.show(); $Chime.play()                         # make the relief felt
	Persistence.save_game(0)
```

**Roblox (Luau):**

```lua
local checkpoint = workspace.Checkpoints.AfterSpikeHall :: BasePart
checkpoint.Touched:Connect(function(hit)
	local player = game.Players:GetPlayerFromCharacter(hit.Parent)
	if not player then return end
	player.RespawnLocation = checkpoint:FindFirstChildOfClass("SpawnLocation") -- or store the CFrame
	local hum = hit.Parent:FindFirstChildOfClass("Humanoid")
	if hum then hum.Health = hum.MaxHealth end
end)
```

**C# (Relic Engine):**

```csharp
public void OnCheckpoint(Player p, Checkpoint c)
{
    save.Set("checkpoint", $"{c.Level}|{c.Position.X}|{c.Position.Y}|{c.Position.Z}");
    p.Hp = p.MaxHp;
    Audio.Play("checkpoint_chime"); c.Light.Enabled = true;
    saves.Save(slot, save);
}
```

### Extreme Design Technique! Extreme tuning

**The tip:** Testing an attack-speed upgrade at 10%, 20%, 30%... finds a value. Testing an unreasonable value (300% faster) shows the system's limits and sparks ideas: the absurd speed became a **flurry attack** that's great fun to unleash on a boss.

**How to set it up:** expose tuning values in an in-game debug panel so you can crank them live.

**Godot (GDScript):**

```gdscript
# debug_panel.gd (only in debug builds): sliders bound to tuning values
func _ready() -> void:
	if not OS.is_debug_build(): queue_free(); return
	add_slider("attack_speed", 0.25, 5.0)     # go far past sensible on purpose
	add_slider("jump_force", 50, 1200)
func add_slider(prop: String, lo: float, hi: float) -> void:
	var s := HSlider.new(); s.min_value = lo; s.max_value = hi; s.step = 0.01
	s.value = Tuning.get(prop)
	s.value_changed.connect(func(v): Tuning.set(prop, v))
	$VBox.add_child(s)
```

**Roblox (Luau):** keep tunables as attributes so you can drag them live in Studio's Properties window while playtesting.

```lua
-- Server: tuning lives in attributes on a Configuration object
local Tuning = workspace:WaitForChild("Tuning") :: Configuration
Tuning:SetAttribute("AttackSpeed", 1)
local function attackCooldown(): number return 0.4 / (Tuning:GetAttribute("AttackSpeed") :: number) end
-- During a Studio playtest, set AttackSpeed to 3 in Properties and feel it immediately.
```

**C# (Relic Engine):**

```csharp
// Dear ImGui (ImGui.NET) debug window, compiled only in debug builds.
#if DEBUG
void DrawTuningPanel()
{
    ImGui.Begin("Tuning");
    ImGui.SliderFloat("Attack speed", ref Tuning.AttackSpeed, 0.25f, 5f);
    ImGui.SliderFloat("Jump force", ref Tuning.JumpForce, 2f, 40f);
    ImGui.End();
}
#endif
```

### How do you study games? Game studies

**The tip:** Playing lots of games doesn't make you a designer by itself. Do **game studies**, but don't play with a notepad, pausing to analyse; that changes the experience. Play normally, then reflect critically afterwards. Recording yourself helps: you can watch your real-time decisions and remember what you were thinking.

**How to set it up:** record with OBS; afterwards, note moments where you felt confused, delighted, frustrated or bored, and for each one write what the game did to cause it and whether you'd copy or avoid it.

### Do you like instant death spikes?

**The tip:** His poll split: some find instant-death pits and spikes cheap and overused; others like the tension. In his test room (two wall jumps, then a dash through spikes), instant death made it far more stressful; with 1 damage per touch it's straightforward. His view: high tension should only come when the player has made enough mistakes that one more means replaying a big section. So stakes should depend on checkpoint distance and the health the player has left, not on instant death everywhere.

**How to set it up:** spikes deal damage and respawn you at the last safe ground (the Hollow Knight approach), while health and checkpoint spacing create the real stakes.

**Godot (GDScript):**

```gdscript
# Track the last safe ground; spikes cost health and put you back there.
var last_safe := Vector2.ZERO
func _physics_process(_d: float) -> void:
	if is_on_floor() and not on_hazard_adjacent(): last_safe = global_position
func on_spikes() -> void:
	take_damage(1)
	if hp > 0: global_position = last_safe       # not instant death; stakes come from hp + checkpoints
```

**Roblox (Luau):**

```lua
local lastSafe: CFrame
game:GetService("RunService").Heartbeat:Connect(function()
	if humanoid.FloorMaterial ~= Enum.Material.Air and not nearHazard(root.Position) then lastSafe = root.CFrame end
end)
local function onSpikes()
	humanoid:TakeDamage(10)
	if humanoid.Health > 0 then root.CFrame = lastSafe end
end
```

**C# (Relic Engine):**

```csharp
Vector3 lastSafe;
public void Track(Player p) { if (p.IsGrounded && !world.NearHazard(p.Position)) lastSafe = p.Position; }
public void OnSpikes(Player p) { p.TakeDamage(1); if (p.Hp > 0) p.Position = lastSafe; }
```

### Puzzles: build a contradiction, give the information, and give tools many uses

**The tip:** Patterns from his own puzzle games and his reviews. **The core contradiction** (GMTK 2021): a lost boy can only move by following his flame spirit. Each of his five puzzles had a contradiction at its heart. You want to melt an obstacle but don't want the boy to follow you there. You need to unfreeze something *and* press a button that's far away. Solving one means severing or routing the connection. His puzzle-enthusiast friend told him level 5 wasn't a good puzzle. He shipped it anyway, and "level 5 isn't obvious" became the most common feedback. Listen to the puzzle person. **Information must be available**: "pick power-ups in the right order" is memorisation, not a puzzle. A good puzzle isn't trivially intuitive, but it's never "how was I supposed to know?". Storing boons before a platforming section also kills flow. **Tools need many uses** (Lumina Noctis review). A light potion that only clears smog is thin. Add timed cannons, moving platforms and light-activated doors with timers. The bounce goo had two uses (drop it, and self-bounce), and goblins that throw goo you can bait gave player agency. **Give the core resource more jobs** (Little Pen That Could, where your ink trail is platforms): let ink block projectiles and trap enemies near saw blades. Add a recovery move (an eraser or spin-clear) so the flow doesn't stop when you're stuck, and add micro-goals (pickups, coloured inks) so time pressure comes with decisions.

**How to set it up:**

1. Write each puzzle as "the player wants X, but doing X causes Y". If you can't write that sentence, it's probably a corridor, not a puzzle.
2. For every solution step, ask: was everything needed visible or learned before this screen?
3. List every use of each tool or resource. If one has fewer than three, add interactions before adding new tools.
4. Have a puzzle-minded tester try each puzzle cold. Cut or rework any puzzle that gets a "how was I supposed to know".

**Godot (GDScript):**

```gdscript
# tool_usage_audit.gd — log which interactions each tool actually has, to find thin tools.
extends Node
# register interactions as: tool_id -> [interaction names]
var interactions := {}

func register(tool_id: StringName, interaction: StringName) -> void:
	var list: Array = interactions.get_or_add(tool_id, [])
	if interaction not in list:
		list.append(interaction)

func report() -> void:
	for t in interactions:
		var n: int = interactions[t].size()
		print("%s: %d uses %s%s" % [t, n, interactions[t], "  <- thin, add more uses" if n < 3 else ""])

# Example: each reactive object registers what it responds to in _ready():
# ToolAudit.register(&"light_potion", &"clears_smog")
# ToolAudit.register(&"light_potion", &"opens_light_door")
# ToolAudit.register(&"bounce_goo", &"drop_platform")
```

**Roblox (Luau):**

```lua
-- Tag-based interactions: objects declare which tools affect them; audit finds thin tools.
local CollectionService = game:GetService("CollectionService")

-- Each reactive object has attribute ReactsTo = "light_potion,bounce_goo"
local function audit()
	local uses = {}
	for _, obj in workspace:GetDescendants() do
		local reacts = obj:GetAttribute("ReactsTo")
		if reacts then
			for _, tool in string.split(reacts, ",") do
				uses[tool] = uses[tool] or {}
				uses[tool][obj:GetAttribute("Reaction") or obj.ClassName] = true
			end
		end
	end
	for tool, set in uses do
		local n = 0
		for _ in set do n += 1 end
		print(tool, n, "distinct uses", if n < 3 then "<- thin" else "")
	end
end
audit()
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed class PuzzleSpec
{
    public string Name, Want, ButCauses;               // "melt the ice" / "the boy follows the spirit into the pit"
    public List<string> RequiredKnowledge = new();       // things the solution needs
    public HashSet<string> TaughtBefore = new();         // things taught before this screen

    public IEnumerable<string> Problems()
    {
        if (string.IsNullOrWhiteSpace(Want) || string.IsNullOrWhiteSpace(ButCauses)) yield return $"{Name}: no core contradiction";
        foreach (var k in RequiredKnowledge.Where(k => !TaughtBefore.Contains(k))) yield return $"{Name}: needs '{k}' that was never shown";
    }
}

public static class ToolAudit
{
    public static IEnumerable<string> ThinTools(Dictionary<string, HashSet<string>> usesByTool) =>
        usesByTool.Where(kv => kv.Value.Count < 3).Select(kv => $"{kv.Key} has only {kv.Value.Count} uses");
}
```

### Roguelikes are about decisions

**The tip:** Reviewing *Witch Way* (a memory-matching roguelike), the biggest problem was **no meaningful decisions**: you just clicked randomly. His fixes. Start with abilities (like scans) so the player has a strategy from turn one. Make the **first board smaller**, so it's easier, pays more gold early and gets players into upgrades sooner. Add **board customisation** (column rules). Add **multiple upgrade layers** (deck, board, abilities) so runs become unique builds. In the 2025 jam winners: *Never Gonna Start* offered a level-up choice of 1 of 3 upgrades with clear build paths (dash build, throwing build), and *Morning Starter* (Suika meets Balatro) was replayable because element spawns depend on your highest element. That can leave "dead" elements on the board, so you must plan several turns ahead and pivot on what the shop offers. Wizard War had roguelike shop rotation and talismans. A roguelike shop with **rerolls** makes "pick 1 of 3" much more fun.

**How to set it up:**

1. Every turn or round, the player should face at least one choice with trade-offs (risk vs reward, now vs later).
2. Scale the early rounds down (a smaller board, weaker enemies) so the first upgrade comes fast.
3. Offer upgrades as "pick 1 of 3" from weighted pools tagged by build. Weight toward tags the player already owns to help builds form. Allow a paid reroll.

**Godot (GDScript):**

```gdscript
# upgrade_offer.gd
class_name UpgradeOffer extends Node
# pool: Array of {"id", "tags": [..], "weight": float}
@export var pool: Array[Dictionary] = []
var owned_tags := {}       # tag -> count
var reroll_cost := 10

func offer(count := 3) -> Array:
	var candidates := pool.duplicate()
	var picks := []
	for i in count:
		if candidates.is_empty():
			break
		var total := 0.0
		var weights := []
		for c in candidates:
			var w: float = c.weight
			for t in c.tags:
				w *= 1.0 + 0.5 * owned_tags.get(t, 0)    # synergy bias helps builds form
			weights.append(w)
			total += w
		var r := randf() * total
		for j in candidates.size():
			r -= weights[j]
			if r <= 0.0:
				picks.append(candidates[j])
				candidates.remove_at(j)
				break
	return picks

func take(upgrade: Dictionary) -> void:
	for t in upgrade.tags:
		owned_tags[t] = owned_tags.get(t, 0) + 1

func board_size_for_round(round: int) -> Vector2i:
	return Vector2i(3, 3) if round == 1 else Vector2i(4, 4) if round < 4 else Vector2i(5, 5)
```

**Roblox (Luau):**

```lua
-- ModuleScript UpgradeOffer: weighted pick-1-of-3 with build synergy and rerolls (server).
local UpgradeOffer = {}
UpgradeOffer.__index = UpgradeOffer

function UpgradeOffer.new(pool) return setmetatable({ pool = pool, owned = {}, rerollCost = 10 }, UpgradeOffer) end

function UpgradeOffer:offer(count: number)
	local cands, picks = table.clone(self.pool), {}
	for _ = 1, count do
		if #cands == 0 then break end
		local weights, total = {}, 0
		for i, c in cands do
			local w = c.weight
			for _, t in c.tags do w *= 1 + 0.5 * (self.owned[t] or 0) end
			weights[i] = w; total += w
		end
		local r = math.random() * total
		for i, w in weights do
			r -= w
			if r <= 0 then table.insert(picks, table.remove(cands, i)) break end
		end
	end
	return picks
end

function UpgradeOffer:take(u) for _, t in u.tags do self.owned[t] = (self.owned[t] or 0) + 1 end end

function UpgradeOffer:reroll(player, count)
	local gold = player.leaderstats.Gold
	if gold.Value < self.rerollCost then return nil end
	gold.Value -= self.rerollCost
	self.rerollCost += 5
	return self:offer(count)
end
return UpgradeOffer
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed record Upgrade(string Id, string[] Tags, float Weight);

public sealed class UpgradeOffer
{
    readonly List<Upgrade> _pool; readonly Dictionary<string, int> _owned = new(); readonly Random _rng = new();
    public int RerollCost = 10;
    public UpgradeOffer(IEnumerable<Upgrade> pool) => _pool = pool.ToList();

    public List<Upgrade> Offer(int count = 3)
    {
        var cands = new List<Upgrade>(_pool); var picks = new List<Upgrade>();
        while (picks.Count < count && cands.Count > 0)
        {
            var w = cands.Select(c => c.Weight * c.Tags.Aggregate(1f, (m, t) => m * (1 + 0.5f * _owned.GetValueOrDefault(t)))).ToList();
            float r = (float)_rng.NextDouble() * w.Sum();
            for (int i = 0; i < cands.Count; i++) { r -= w[i]; if (r <= 0) { picks.Add(cands[i]); cands.RemoveAt(i); break; } }
        }
        return picks;
    }

    public void Take(Upgrade u) { foreach (var t in u.Tags) _owned[t] = _owned.GetValueOrDefault(t) + 1; }
    public static (int w, int h) BoardSize(int round) => round == 1 ? (3, 3) : round < 4 ? (4, 4) : (5, 5);
}
```

### Time-loop games: make the loop the puzzle

**The tip:** His critique of *12 Minutes* (he loves time loops; Majora's Mask is his favourite game). The puzzles were arbitrary and specific: "look at the picture *exactly* when the game wants". In a point-and-click game, trying a different solution takes seconds. In a time loop it takes **minutes of replaying the same events**, so arbitrary solutions become brutal repetition. Some steps were effectively "random fiddling until it works". The game only once used the loop's real strength, **planning around NPC behaviour you learned in earlier loops**: hide in the closet as soon as you get home, before your wife sees you, to overhear where the watch is. His improvement for the sleeping-pill puzzle: the wife grabs lemonade from the fridge at a set time, notices if you tamper while she's in the room, and leaves for the bedroom at another set time. Now you must learn her schedule to drug the drink. Another good pattern: **split information across characters and loops**. The wife's account plus the cop's account, plus a photo, lets you deduce the truth. Reveals must be **earned from clues**. Plant them early, or the twist feels like nonsense, and develop the theme through the gameplay instead of cramming it into the ending. Also, don't subtly encourage dead-end actions (the game invites you to try to kill the cop, which wastes players' first hour).

**How to set it up:**

1. Give every NPC a timeline: `[(time, action, location, conditions)]`. It replays identically each loop unless the player intervenes.
2. Puzzle hooks are windows in those timelines ("fridge, 3:10–3:25, wife in bedroom").
3. Offer a fast-forward or "skip to time" for already-seen stretches, to cut the cost of retrying.

**Godot (GDScript):**

```gdscript
# npc_schedule.gd — deterministic per-loop timeline with interruptible entries
class_name NpcSchedule extends Node
signal action_started(action: StringName, location: StringName)
# entries sorted by time: {"t": seconds_into_loop, "action": &"pour_lemonade", "at": &"kitchen", "needs": [flags]}
@export var entries: Array[Dictionary] = []
var _next := 0
var loop_time := 0.0
var world_flags := {}         # e.g. {"wife_knows_loop": true, "husband_visible": false}

func reset_loop() -> void:
	_next = 0
	loop_time = 0.0

func _process(delta: float) -> void:
	loop_time += delta
	while _next < entries.size() and entries[_next].t <= loop_time:
		var e: Dictionary = entries[_next]
		_next += 1
		var ok := true
		for f in e.get("needs", []):
			if not world_flags.get(f, false):
				ok = false
		if ok:
			action_started.emit(e.action, e.at)

func skip_to(t: float) -> void:     # fast-forward for retries; replays state changes instantly
	while _next < entries.size() and entries[_next].t <= t:
		action_started.emit(entries[_next].action, entries[_next].at)
		_next += 1
	loop_time = t
```

**Roblox (Luau):**

```lua
-- Server ModuleScript NpcSchedule: identical timeline every loop; interventions set flags.
local NpcSchedule = {}
NpcSchedule.__index = NpcSchedule

function NpcSchedule.new(entries, onAction)   -- entries: { {t=190, action="pour_lemonade", at="Kitchen", needs={}}, ... }
	table.sort(entries, function(a, b) return a.t < b.t end)
	return setmetatable({ entries = entries, nextI = 1, t = 0, flags = {}, onAction = onAction }, NpcSchedule)
end

function NpcSchedule:reset() self.nextI, self.t = 1, 0 end

function NpcSchedule:step(dt: number)
	self.t += dt
	while self.entries[self.nextI] and self.entries[self.nextI].t <= self.t do
		local e = self.entries[self.nextI]
		self.nextI += 1
		local ok = true
		for _, f in e.needs or {} do if not self.flags[f] then ok = false end end
		if ok then self.onAction(e.action, e.at) end
	end
end

function NpcSchedule:skipTo(t: number)
	while self.entries[self.nextI] and self.entries[self.nextI].t <= t do
		local e = self.entries[self.nextI]; self.nextI += 1; self.onAction(e.action, e.at)
	end
	self.t = t
end
return NpcSchedule
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed record ScheduleEntry(float Time, string Action, string Location, string[] Needs);

public sealed class NpcSchedule
{
    readonly List<ScheduleEntry> _entries; int _next; public float LoopTime { get; private set; }
    public readonly HashSet<string> Flags = new();
    public event Action<string, string> ActionStarted;

    public NpcSchedule(IEnumerable<ScheduleEntry> entries) => _entries = entries.OrderBy(e => e.Time).ToList();
    public void ResetLoop() { _next = 0; LoopTime = 0; }

    public void Tick(float dt)
    {
        LoopTime += dt;
        while (_next < _entries.Count && _entries[_next].Time <= LoopTime)
        {
            var e = _entries[_next++];
            if (e.Needs.All(Flags.Contains)) ActionStarted?.Invoke(e.Action, e.Location);
        }
    }

    public void SkipTo(float t) { while (_next < _entries.Count && _entries[_next].Time <= t) { var e = _entries[_next++]; ActionStarted?.Invoke(e.Action, e.Location); } LoopTime = t; }
}
```

### Horror on a budget: an ambient sound director

**The tip:** His GMTK 2022 horror game was set in a forest, where a monster "plays" children's games without understanding them (more below). The biggest tension boost came from a cheap **ambient sound manager**. He placed sound emitters at fixed points *behind* the player: directly left, directly right, behind, back-left and back-right. Every 5–25 seconds (about 15 on average) one random sound plays from one random emitter: breathing, a twig snap, leaves crunching, often his own voice recorded into the mic. Positional wind emitters in certain tree clusters also work as audio landmarks. Sound design was done *first* this time, not in the last sleep-deprived 30 minutes, because a horror game without sound isn't scary. A Game Boy camera shader hid weak 3D art, and a phone held in-hand served as the UI, the flashlight and the battery timer.

**How to set it up:**

1. Make 5 `AudioStreamPlayer3D` children of the player's camera rig, placed behind and to the sides, about 6 m away.
2. A timer with a random wait of 5–25 s: pick a random sound and a random emitter, play it, and randomise the pitch a little.
3. Never play two sounds within 3 s of each other, and lower the chance near scripted scares.

**Godot (GDScript):**

```gdscript
# ambient_director.gd — child of the player camera
extends Node3D
@export var sounds: Array[AudioStream] = []
@export var min_wait := 5.0
@export var max_wait := 25.0
var emitters: Array[AudioStreamPlayer3D] = []

func _ready() -> void:
	for offset in [Vector3(-6, 0, 0), Vector3(6, 0, 0), Vector3(0, 0, 6), Vector3(-4, 0, 4), Vector3(4, 0, 4)]:   # +Z = behind camera
		var e := AudioStreamPlayer3D.new()
		e.position = offset
		e.unit_size = 4.0
		add_child(e)
		emitters.append(e)
	_loop()

func _loop() -> void:
	while is_inside_tree():
		await get_tree().create_timer(randf_range(min_wait, max_wait)).timeout
		var e: AudioStreamPlayer3D = emitters.pick_random()
		e.stream = sounds.pick_random()
		e.pitch_scale = randf_range(0.9, 1.1)
		e.play()
```

**Roblox (Luau):**

```lua
-- LocalScript: random positional sounds behind the player every 5-25 s.
local RunService = game:GetService("RunService")
local SOUND_IDS = { "rbxassetid://0", "rbxassetid://0" }   -- breathing, twig snap, leaves...
local OFFSETS = { Vector3.new(-12, 0, 0), Vector3.new(12, 0, 0), Vector3.new(0, 0, 12), Vector3.new(-8, 0, 8), Vector3.new(8, 0, 8) }
local cam = workspace.CurrentCamera

local emitters = {}
for i, off in OFFSETS do
	local p = Instance.new("Part")
	p.Anchored, p.CanCollide, p.Transparency, p.Size = true, false, 1, Vector3.one
	p.Name = "AmbientEmitter" .. i
	p.Parent = workspace
	emitters[i] = { part = p, offset = off }
end

RunService.RenderStepped:Connect(function()
	local flat = CFrame.new(cam.CFrame.Position) * CFrame.Angles(0, select(2, cam.CFrame:ToEulerAnglesYXZ()), 0)
	for _, e in emitters do e.part.CFrame = flat * CFrame.new(e.offset) end   -- +Z = behind camera
end)

task.spawn(function()
	while true do
		task.wait(5 + math.random() * 20)
		local e = emitters[math.random(#emitters)]
		local s = Instance.new("Sound")
		s.SoundId = SOUND_IDS[math.random(#SOUND_IDS)]
		s.PlaybackSpeed = 0.9 + math.random() * 0.2
		s.RollOffMaxDistance = 60
		s.Parent = e.part
		s:Play()
		s.Ended:Once(function() s:Destroy() end)
	end
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class AmbientDirector
{
    readonly Vector3[] _offsets = { new(-6, 0, 0), new(6, 0, 0), new(0, 0, 6), new(-4, 0, 4), new(4, 0, 4) };  // camera space, +Z behind
    readonly Random _rng = new();
    public float MinWait = 5f, MaxWait = 25f; float _timer;
    public string[] Sounds = Array.Empty<string>();
    public Action<string, Vector3, float> Play;      // (soundId, worldPos, pitch) -> your audio system

    public AmbientDirector() => _timer = 10f;

    public void Tick(float dt, Matrix4x4 cameraWorld)
    {
        _timer -= dt;
        if (_timer > 0 || Sounds.Length == 0) return;
        _timer = MinWait + (float)_rng.NextDouble() * (MaxWait - MinWait);
        var local = _offsets[_rng.Next(_offsets.Length)];
        var world = Vector3.Transform(local, cameraWorld);
        Play?.Invoke(Sounds[_rng.Next(Sounds.Length)], world, 0.9f + (float)_rng.NextDouble() * 0.2f);
    }
}
```

### A monster that only moves when you're not looking (and plays games wrong)

**The tip:** The monster mashes children's games together. Red light, green light: it only moves when unseen. Hide-and-seek and tag: it hunts you. Dice: when you throw a die you found in the forest, it stops and counts down that number slowly, then calls "ready or not, here I come". Collecting keys opens the gate to escape. The monster never needs a walk animation, only a few poses of a rigged free asset, which cut scope a lot. His AI: frozen while seen. On becoming unseen it either **chases** (comes straight for you) or **roams** (moves toward you with sideways variance, and each time you lose sight of it, it may teleport elsewhere near you, never right beside you). Decisions are weighted random: closer makes chasing more likely, and a bad angle (you're backing along the fence) makes teleporting more likely. Unfinished ideas he liked: hidden "lives", where your first deaths become jump scares (it appears beside you) rather than game over, and footsteps when it's close. Don't explain the rules up front, but add one hint on the game-over screen ("it seems to only move when you're not looking"). Throwing a die and then switching off the flashlight to save battery was an emergent strategy.

**How to set it up:**

1. "Seen" test: the monster is inside the camera frustum *and* a raycast from the camera to it isn't blocked.
2. While seen: no movement. When it changes from seen to unseen: roll `chase` vs `roam` (and maybe `teleport`).
3. Dice: `freeze_time = number * COUNT_INTERVAL`. Play the counting voice lines and resume after.

**Godot (GDScript):**

```gdscript
# unseen_monster.gd
extends CharacterBody3D
@export var player: Node3D
@export var camera: Camera3D
@export var speed := 3.5
@export var count_interval := 2.2         # it counts slowly
var mode := &"roam"
var frozen_for := 0.0
var _was_seen := false

func is_seen() -> bool:
	if not camera.is_position_in_frustum(global_position + Vector3.UP):
		return false
	var q := PhysicsRayQueryParameters3D.create(camera.global_position, global_position + Vector3.UP)
	q.exclude = [self, player]
	return get_world_3d().direct_space_state.intersect_ray(q).is_empty()

func on_die_thrown(value: int) -> void:
	frozen_for = value * count_interval    # play "one... two..." voice lines meanwhile

func _physics_process(delta: float) -> void:
	frozen_for -= delta
	var seen := is_seen()
	if seen or frozen_for > 0.0:
		_was_seen = seen
		velocity = Vector3.ZERO
		return
	if _was_seen:                          # just lost sight of it: decide what to do
		_was_seen = false
		var dist := global_position.distance_to(player.global_position)
		var chase_chance := clampf(1.0 - dist / 30.0, 0.1, 0.9)
		mode = &"chase" if randf() < chase_chance else &"roam"
		if mode == &"roam" and randf() < 0.35:
			_teleport_near_player()
	var to := (player.global_position - global_position)
	to.y = 0.0
	var dir := to.normalized()
	if mode == &"roam":
		dir = dir.rotated(Vector3.UP, randf_range(-0.6, 0.6))
	velocity = dir * speed
	move_and_slide()

func _teleport_near_player() -> void:
	var angle := randf() * TAU
	var r := randf_range(12.0, 20.0)       # never right next to you
	global_position = player.global_position + Vector3(cos(angle), 0, sin(angle)) * r
```

**Roblox (Luau):**

```lua
-- Server sees each player's camera via an attribute the client updates (CameraCFrame) — or run AI on the client for single player.
local RunService = game:GetService("RunService")
local monster = workspace.Monster
local root = monster.PrimaryPart
local SPEED, COUNT_INTERVAL = 14, 2.2
local frozenUntil, mode, wasSeen = 0, "roam", false

local function isSeen(camCF: CFrame): boolean
	local toM = root.Position - camCF.Position
	if camCF.LookVector:Dot(toM.Unit) < math.cos(math.rad(40)) then return false end   -- outside ~80° view cone
	local params = RaycastParams.new(); params.FilterDescendantsInstances = { monster }
	local hit = workspace:Raycast(camCF.Position, toM, params)
	return hit == nil
end

local function onDieThrown(value: number) frozenUntil = os.clock() + value * COUNT_INTERVAL end

RunService.Heartbeat:Connect(function(dt)
	local plr = game.Players:GetPlayers()[1]
	local camCF = plr and plr:GetAttribute("CameraCFrame")
	local pRoot = plr and plr.Character and plr.Character:FindFirstChild("HumanoidRootPart")
	if not camCF or not pRoot then return end
	local seen = isSeen(camCF)
	if seen or os.clock() < frozenUntil then wasSeen = seen; return end
	if wasSeen then
		wasSeen = false
		local dist = (pRoot.Position - root.Position).Magnitude
		mode = if math.random() < math.clamp(1 - dist / 120, 0.1, 0.9) then "chase" else "roam"
		if mode == "roam" and math.random() < 0.35 then
			local a = math.random() * math.pi * 2
			monster:PivotTo(CFrame.new(pRoot.Position + Vector3.new(math.cos(a), 0, math.sin(a)) * (48 + math.random() * 32)))
		end
	end
	local dir = (pRoot.Position - root.Position) * Vector3.new(1, 0, 1)
	dir = dir.Unit
	if mode == "roam" then dir = (CFrame.Angles(0, (math.random() - 0.5) * 1.2, 0) * dir) end
	monster:PivotTo(CFrame.lookAt(root.Position + dir * SPEED * dt, pRoot.Position * Vector3.new(1, 0, 1) + Vector3.new(0, root.Position.Y, 0)))
end)
return onDieThrown
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class UnseenMonster
{
    public Vector3 Position; public float Speed = 3.5f, CountInterval = 2.2f;
    string _mode = "roam"; bool _wasSeen; float _frozen; readonly Random _rng = new();

    public void OnDieThrown(int value) => _frozen = value * CountInterval;

    // seen = inFrustum && lineOfSight, computed by the caller with the camera.
    public void Tick(float dt, Vector3 player, bool seen)
    {
        _frozen -= dt;
        if (seen || _frozen > 0) { _wasSeen = seen; return; }
        if (_wasSeen)
        {
            _wasSeen = false;
            float dist = Vector3.Distance(Position, player);
            _mode = _rng.NextDouble() < Math.Clamp(1 - dist / 30f, 0.1f, 0.9f) ? "chase" : "roam";
            if (_mode == "roam" && _rng.NextDouble() < 0.35)
            {
                double a = _rng.NextDouble() * Math.PI * 2; float r = 12 + (float)_rng.NextDouble() * 8;
                Position = player + new Vector3((float)Math.Cos(a), 0, (float)Math.Sin(a)) * r;
            }
        }
        var to = player - Position; to.Y = 0;
        var dir = Vector3.Normalize(to);
        if (_mode == "roam") dir = Vector3.Transform(dir, Matrix4x4.CreateRotationY(((float)_rng.NextDouble() - 0.5f) * 1.2f));
        Position += dir * Speed * dt;
    }
}
```

### A spot-the-difference engine (GMTK 2024 "Built to Scale")

**The tip:** He read "built to scale" through his software background (systems built to scale). Combined with an anomaly-spotting horror game he'd just played (*13F*), that became a game where you're the construction worker checking that video-game worlds were built correctly. A hub with three portals leads to three stage worlds. You count the total differences, press one of three answer buttons, and a door unlocks to the next floor. Win 10 in a row. Each **DifferenceNode** has a default and a list of variants: scale it up (on theme), a *drastic* colour change (subtle changes aren't fun and are unfair to colour-blind players), rotate, flip, hide or inflate a part. **Holder nodes** collect their children automatically instead of hand-serialising every node into the engine. That realisation saved a lot of time. The **DifferenceEngine** picks how many differences each world gets, applies them, records the answer and fills three buttons (one correct). **Global difference nodes**, like a mage girl who can appear in only one of the stages, add surprises. The **model floor** comes first with zero differences and an open door, so players learn the layouts. Feedback: a scoreboard with 3 tries (check marks and X marks), or simply "wrong sends you back to the start". He noted you can't playtest your own spot-the-difference game, because you placed every difference.

**How to set it up:**

1. `DifferenceNode`: `default` child plus `variants` (callables or child alternatives). `apply(i)` and `reset()`.
2. `DifferenceEngine.roll(floor)`: for each world, choose `k` (0..max, ramping with floor) and pick `k` random nodes to apply random variants to. Answer = Σk.
3. Answer buttons: the correct value plus two distractors (±1..3, non-negative), shuffled.

**Godot (GDScript):**

```gdscript
# difference_node.gd
class_name DifferenceNode extends Node2D
enum V { SCALE_UP, RECOLOR, ROTATE, FLIP, HIDE }
@export var allowed: Array[V] = [V.SCALE_UP, V.RECOLOR, V.FLIP, V.HIDE]
var _base := {}

func _ready() -> void:
	_base = {"scale": scale, "rot": rotation, "mod": modulate, "vis": visible}

func reset() -> void:
	scale = _base.scale
	rotation = _base.rot
	modulate = _base.mod
	visible = _base.vis

func apply_random() -> void:
	match allowed.pick_random():
		V.SCALE_UP: scale = _base.scale * 1.8
		V.RECOLOR: modulate = Color.from_hsv(randf(), 0.9, 1.0)     # drastic, not subtle
		V.ROTATE: rotation = _base.rot + PI / 2.0
		V.FLIP: scale.y = -absf(_base.scale.y)
		V.HIDE: visible = false

# difference_engine.gd
extends Node
@export var worlds: Array[Node] = []      # each world has a "Differences" holder node
var answer := 0

func roll(floor_index: int) -> Array[int]:
	answer = 0
	var max_k := clampi(1 + floor_index / 2, 1, 4)
	for w in worlds:
		var nodes: Array = w.get_node("Differences").get_children()
		for n in nodes: n.reset()
		if floor_index == 0:
			continue                                  # model floor: no differences
		nodes.shuffle()
		var k := randi_range(0, mini(max_k, nodes.size()))
		for i in k: nodes[i].apply_random()
		answer += k
	var options: Array[int] = [answer]
	while options.size() < 3:
		var d := maxi(0, answer + [-3, -2, -1, 1, 2, 3].pick_random())
		if d not in options: options.append(d)
	options.shuffle()
	return options
```

**Roblox (Luau):**

```lua
-- Server: differences are Models/Parts inside each world's "Differences" folder.
local Engine = { answer = 0 }

local function snapshot(p: BasePart)
	if not p:GetAttribute("BaseSize") then
		p:SetAttribute("BaseSize", p.Size); p:SetAttribute("BaseColor", p.Color); p:SetAttribute("BaseCF", p.CFrame)
	end
end
local function reset(p: BasePart)
	snapshot(p)
	p.Size, p.Color, p.CFrame, p.Transparency = p:GetAttribute("BaseSize"), p:GetAttribute("BaseColor"), p:GetAttribute("BaseCF"), 0
end
local VARIANTS = {
	function(p) p.Size *= 1.8 end,
	function(p) p.Color = Color3.fromHSV(math.random(), 0.9, 1) end,     -- drastic recolour
	function(p) p.CFrame *= CFrame.Angles(0, 0, math.rad(90)) end,
	function(p) p.Transparency = 1 end,
}

function Engine.roll(worlds: { Folder }, floorIndex: number)
	Engine.answer = 0
	local maxK = math.clamp(1 + floorIndex // 2, 1, 4)
	for _, w in worlds do
		local parts = w.Differences:GetChildren()
		for _, p in parts do reset(p) end
		if floorIndex > 0 then
			for i = #parts, 2, -1 do local j = math.random(i); parts[i], parts[j] = parts[j], parts[i] end
			local k = math.random(0, math.min(maxK, #parts))
			for i = 1, k do VARIANTS[math.random(#VARIANTS)](parts[i]) end
			Engine.answer += k
		end
	end
	local opts = { Engine.answer }
	while #opts < 3 do
		local d = math.max(0, Engine.answer + ({ -3, -2, -1, 1, 2, 3 })[math.random(6)])
		if not table.find(opts, d) then table.insert(opts, d) end
	end
	return opts
end
return Engine
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public interface IDifference { void Reset(); void ApplyRandom(Random rng); }

public sealed class DifferenceEngine
{
    readonly Random _rng = new();
    public int Answer { get; private set; }

    public List<int> Roll(IReadOnlyList<List<IDifference>> worlds, int floor)
    {
        Answer = 0;
        int maxK = Math.Clamp(1 + floor / 2, 1, 4);
        foreach (var w in worlds)
        {
            foreach (var d in w) d.Reset();
            if (floor == 0) continue;                         // model floor
            var shuffled = w.OrderBy(_ => _rng.Next()).ToList();
            int k = _rng.Next(0, Math.Min(maxK, shuffled.Count) + 1);
            for (int i = 0; i < k; i++) shuffled[i].ApplyRandom(_rng);
            Answer += k;
        }
        var opts = new List<int> { Answer };
        int[] deltas = { -3, -2, -1, 1, 2, 3 };
        while (opts.Count < 3) { int d = Math.Max(0, Answer + deltas[_rng.Next(deltas.Length)]); if (!opts.Contains(d)) opts.Add(d); }
        return opts.OrderBy(_ => _rng.Next()).ToList();
    }
}
```

### Economy and balance pitfalls (from a tower-defence jam)

**The tip:** His IndieTales jam game *One Room* was a tower defence. A hotel manager has overbooked a hotel that has only one room, and keeps guests awake (coffee makers, muffin trays that slow, stereos, wet-floor signs that block) so they never reach the room and discover the overbooking. A five-star rating acts as lives. What he learned: after day one a playtester said the paths felt odd, so he let the player **drag customers around** like an escorting manager. That fixed the map, kept the player busy after building towers, and forced the customer AI to **resume from any position**, not a fixed sequence. Building all your towers and then waiting was boring, so he added upgrades (damage, fire rate, range). Then the balance went wrong. He nerfed upgrades *and later* raised their prices (a double nerf). A formula bug multiplied prices unintentionally. The range upgrade was a trap. Muffins were strictly worse than coffee. The dominant strategy was replacing everything with stereos. And he didn't tell players that a guest who sleeps pays more than one who leaves. Playtesters said it was too hard, because **the designer is always the best player**, so tune easier than feels right. Also missing: any HP indicator, and hit or death feedback, which a jam game still needs.

**How to set it up:**

1. Write the price curve as one formula (`base * growth^level`) and unit-test it.
2. Compute damage per gold for each tower and upgrade level. Flag any option dominated everywhere (worse damage per gold *and* worse utility).
3. Tell players every income rule in the tutorial.
4. When balancing at the deadline, change one variable at a time and retest.

**Godot (GDScript):**

```gdscript
# balance_check.gd — run in the editor to spot dominated towers and price-curve bugs.
@tool
extends EditorScript
var towers := {
	"coffee": {"cost": 50, "dps": 10.0, "slow": 0.0},
	"muffin": {"cost": 60, "dps": 7.0, "slow": 0.1},
	"stereo": {"cost": 90, "dps": 20.0, "slow": 0.0},
}
const GROWTH := 1.5

func upgrade_price(base: int, level: int) -> int:
	return int(round(base * pow(GROWTH, level)))         # ONE formula, nothing else multiplies it

func _run() -> void:
	for lvl in 5:
		print("upgrade L%d price for base 40: %d" % [lvl, upgrade_price(40, lvl)])
	for a in towers:
		for b in towers:
			if a == b:
				continue
			var ta: Dictionary = towers[a]
			var tb: Dictionary = towers[b]
			var a_eff := ta.dps / ta.cost
			var b_eff := tb.dps / tb.cost
			if b_eff >= a_eff and tb.slow >= ta.slow:
				print("%s is dominated by %s (dps/gold %.3f vs %.3f, utility %.2f vs %.2f)" % [a, b, a_eff, b_eff, ta.slow, tb.slow])
```

**Roblox (Luau):**

```lua
-- Command bar: dominated-option check over a data table.
local TOWERS = {
	coffee = { cost = 50, dps = 10, slow = 0 },
	muffin = { cost = 60, dps = 7, slow = 0.1 },
	stereo = { cost = 90, dps = 20, slow = 0 },
}
local GROWTH = 1.5
local function upgradePrice(base: number, level: number): number return math.round(base * GROWTH ^ level) end

for lvl = 0, 4 do print("L" .. lvl, upgradePrice(40, lvl)) end
for a, ta in TOWERS do
	for b, tb in TOWERS do
		if a ~= b and tb.dps / tb.cost >= ta.dps / ta.cost and tb.slow >= ta.slow then
			print(a, "is dominated by", b)
		end
	end
end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed record TowerStats(string Name, int Cost, float Dps, float Utility);

public static class BalanceCheck
{
    public const float Growth = 1.5f;
    public static int UpgradePrice(int basePrice, int level) => (int)MathF.Round(basePrice * MathF.Pow(Growth, level));

    public static IEnumerable<string> Dominated(IEnumerable<TowerStats> towers)
    {
        var list = towers.ToList();
        foreach (var a in list)
            foreach (var b in list.Where(b => b != a))
                if (b.Dps / b.Cost >= a.Dps / a.Cost && b.Utility >= a.Utility)
                    yield return $"{a.Name} is dominated by {b.Name}";
    }
}
// Unit test: Assert.Equal(90, BalanceCheck.UpgradePrice(40, 2));  // catches accidental extra multipliers
```

### Ramping difficulty that keeps a jam game alive

**The tip:** In his Miz Jam magic-shop game, the difficulty was absurd from the first second, so he added **ramping**. Every 30–45 seconds, one of three difficulty categories increases at random: customer spawn rate, reputation loss rate or patience loss rate. Players start with 3 shopkeepers, and the other 3 arrive over time. Customer patience drains, an empty patience bar costs reputation, and zero reputation means game over. When the game still went stale, a visible **gold counter** for completed orders gave a sense of reward. In the 1-hour endless runner, a global `game_speed` raised both spawn rate and scroll speed. But he forgot to shorten the jump and slide (0.8 s each) as speed increased, so the game eventually became impossible, which at least gave it an ending.

**How to set it up:**

1. Keep difficulty as named multipliers in one place: `spawn_rate`, `rep_loss`, `patience_loss`.
2. A ramp timer with a random wait of 30–45 s bumps one random multiplier by 10–15%, with a cap.
3. Scale player-facing timings (action durations) inversely with speed if you want the game to stay winnable.

**Godot (GDScript):**

```gdscript
# difficulty.gd — autoload
extends Node
var mult := {"spawn_rate": 1.0, "rep_loss": 1.0, "patience_loss": 1.0}
const CAP := 3.0
var _timer := 0.0

func _ready() -> void:
	_timer = randf_range(30.0, 45.0)

func _process(delta: float) -> void:
	_timer -= delta
	if _timer <= 0.0:
		_timer = randf_range(30.0, 45.0)
		var key: String = mult.keys().pick_random()
		mult[key] = minf(mult[key] * randf_range(1.10, 1.15), CAP)

func spawn_interval(base: float) -> float:
	return base / mult.spawn_rate

# endless runner: keep reactions possible as the world speeds up
func action_duration(base: float, game_speed: float) -> float:
	return base / sqrt(game_speed)
```

**Roblox (Luau):**

```lua
-- ModuleScript Difficulty (server)
local Difficulty = { mult = { spawnRate = 1, repLoss = 1, patienceLoss = 1 } }
local CAP = 3
local KEYS = { "spawnRate", "repLoss", "patienceLoss" }

task.spawn(function()
	while true do
		task.wait(30 + math.random() * 15)
		local k = KEYS[math.random(#KEYS)]
		Difficulty.mult[k] = math.min(Difficulty.mult[k] * (1.10 + math.random() * 0.05), CAP)
	end
end)

function Difficulty.spawnInterval(base: number): number return base / Difficulty.mult.spawnRate end
function Difficulty.actionDuration(base: number, gameSpeed: number): number return base / math.sqrt(gameSpeed) end
return Difficulty
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed class DifficultyRamp
{
    public readonly Dictionary<string, float> Mult = new() { ["spawn_rate"] = 1f, ["rep_loss"] = 1f, ["patience_loss"] = 1f };
    public float Cap = 3f; float _timer; readonly Random _rng = new();
    public DifficultyRamp() => _timer = Next();
    float Next() => 30f + (float)_rng.NextDouble() * 15f;

    public void Tick(float dt)
    {
        if ((_timer -= dt) > 0) return;
        _timer = Next();
        var key = Mult.Keys.ElementAt(_rng.Next(Mult.Count));
        Mult[key] = MathF.Min(Mult[key] * (1.10f + (float)_rng.NextDouble() * 0.05f), Cap);
    }

    public float SpawnInterval(float baseInterval) => baseInterval / Mult["spawn_rate"];
    public static float ActionDuration(float baseDuration, float gameSpeed) => baseDuration / MathF.Sqrt(gameSpeed);
}
```

### Attention games: cheat while they're not looking (and make it more than waiting)

**The tip:** Reviewing *Wizard War*, a card game where you cast spells while your opponent looks away, he liked that **mana is spent at the start of a cast and lost if you're caught**: a real risk. But the opponent's look pattern was too predictable, so it became a waiting game. Add **distraction mechanics** (toss a coin, start a conversation) that buy time, especially for longer spells. The player also outgrew a static opponent, so opponents must **scale and bring their own mechanics**: a wizard who casts spells you can catch *him* doing, a rogue who swaps cards, a knight you must beat by 3 or more. Portrait animations gave the opponents personality. The decorum minigame from his dating-sim jam is a related "read the room" pattern. The king and queen speak in symbols (symbol + bubble shape + colour), and every answer except one matches them in at least one category. Only the totally mismatched answer loses points, and it's the one you want, because the princess is trying to fail.

**How to set it up:**

1. The opponent's attention is a state machine: `looking` and `away`, with durations drawn from ranges that tighten as the match goes on, plus a short "glance back" fake-out.
2. A cast takes `cast_time`. Mana is deducted at start. If `looking` becomes true during the cast, the cast fails and you're penalised.
3. A distraction extends the current `away` window by X seconds, with a cooldown so it can't be spammed.

**Godot (GDScript):**

```gdscript
# opponent_attention.gd
extends Node
signal caught
var looking := true
var _t := 2.0
var away_range := Vector2(1.5, 3.0)
var look_range := Vector2(1.0, 2.5)
var distract_cd := 0.0
var casting := false
var cast_left := 0.0

func _process(delta: float) -> void:
	_t -= delta
	distract_cd -= delta
	if _t <= 0.0:
		looking = not looking
		var r := look_range if looking else away_range
		_t = randf_range(r.x, r.y)
		if looking and randf() < 0.2:
			_t = 0.25                                      # quick glance fake-out
	if casting:
		cast_left -= delta
		if looking:
			casting = false
			caught.emit()                                  # mana already spent: that's the risk
		elif cast_left <= 0.0:
			casting = false
			$"../Spells".resolve_current()

func start_cast(spell: Dictionary, player: Node) -> void:
	player.mana -= spell.cost                            # spent up front
	casting = true
	cast_left = spell.cast_time

func distract(extra := 1.5) -> void:
	if distract_cd > 0.0 or looking:
		return
	_t += extra
	distract_cd = 6.0

func escalate() -> void:                                 # call between rounds
	away_range *= 0.9
	look_range *= 1.05
```

**Roblox (Luau):**

```lua
-- ModuleScript OpponentAttention (server, one per match)
local Attention = {}
Attention.__index = Attention

function Attention.new()
	return setmetatable({ looking = true, t = 2, away = { 1.5, 3 }, look = { 1, 2.5 }, cd = 0,
		casting = nil, caught = Instance.new("BindableEvent"), resolved = Instance.new("BindableEvent") }, Attention)
end

local function rand(r) return r[1] + math.random() * (r[2] - r[1]) end

function Attention:step(dt)
	self.t -= dt; self.cd -= dt
	if self.t <= 0 then
		self.looking = not self.looking
		self.t = rand(if self.looking then self.look else self.away)
		if self.looking and math.random() < 0.2 then self.t = 0.25 end
	end
	if self.casting then
		self.casting.left -= dt
		if self.looking then self.caught:Fire(self.casting.spell); self.casting = nil
		elseif self.casting.left <= 0 then self.resolved:Fire(self.casting.spell); self.casting = nil end
	end
end

function Attention:startCast(player, spell)
	player:SetAttribute("Mana", player:GetAttribute("Mana") - spell.cost)   -- spent up front
	self.casting = { spell = spell, left = spell.castTime }
end

function Attention:distract(extra: number)
	if self.cd > 0 or self.looking then return end
	self.t += extra; self.cd = 6
end
return Attention
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class OpponentAttention
{
    public bool Looking { get; private set; } = true;
    float _t = 2f, _cd, _castLeft; bool _casting; readonly Random _rng = new();
    public (float min, float max) Away = (1.5f, 3f), Look = (1f, 2.5f);
    public event Action Caught, Resolved;

    float R((float min, float max) r) => r.min + (float)_rng.NextDouble() * (r.max - r.min);

    public void Tick(float dt)
    {
        _t -= dt; _cd -= dt;
        if (_t <= 0)
        {
            Looking = !Looking; _t = R(Looking ? Look : Away);
            if (Looking && _rng.NextDouble() < 0.2) _t = 0.25f;     // glance fake-out
        }
        if (!_casting) return;
        _castLeft -= dt;
        if (Looking) { _casting = false; Caught?.Invoke(); }
        else if (_castLeft <= 0) { _casting = false; Resolved?.Invoke(); }
    }

    public void StartCast(ref int mana, int cost, float castTime) { mana -= cost; _casting = true; _castLeft = castTime; }
    public void Distract(float extra) { if (_cd > 0 || Looking) return; _t += extra; _cd = 6f; }
    public void Escalate() { Away = (Away.min * 0.9f, Away.max * 0.9f); Look = (Look.min * 1.05f, Look.max * 1.05f); }
}
```

### Playtest smarter: A/B toggles, outside eyes, real devices

**The tip:** His playtesting habits across the channel. For contested decisions (running attack vs stop-to-attack, control schemes), ship a test build with an **on-screen toggle** between variants and collect votes. When feedback is split, pick one and keep the other option open. **Get outside feedback on feel**, like his shadow recovery move: you've tuned it so long you can't see it, and newcomers spot the big problem immediately. Revisit it with fresh eyes a week later. **You can't playtest content you placed yourself** (spot-the-difference, puzzles), so watch first-timers. **Test on the target devices**: the controller gap (9.1 vs 7.5) was his biggest miss. Speedrunners and experts reveal late-game movement and exploits. Recording testers and watching the footage (20 hours of one hallway) shows exactly where a mechanic, not a room, is wrong. In jams, send a build to a friend after day one, not at the end.

**How to set it up:**

1. A debug overlay with buttons for each variant (`attack_style`, `control_preset`). Store the choice in the playtest log.
2. A short form after the session: a score per area, favourite and least favourite, controller or keyboard.
3. Play order: friend/tester → you fix → new tester (fresh eyes each round).

**Godot (GDScript):**

```gdscript
# variant_toggle.gd — CanvasLayer with buttons; gameplay reads Variants.get_value("attack_style")
extends CanvasLayer
var variants := {
	"attack_style": ["stop_to_attack", "running_attack"],
	"control_preset": ["snappy", "floaty", "momentum"],
}
var current := {}

func _ready() -> void:
	var box := VBoxContainer.new()
	add_child(box)
	for key in variants:
		current[key] = variants[key][0]
		var b := Button.new()
		b.text = "%s: %s" % [key, current[key]]
		b.pressed.connect(_cycle.bind(key, b))
		box.add_child(b)

func _cycle(key: String, b: Button) -> void:
	var list: Array = variants[key]
	current[key] = list[(list.find(current[key]) + 1) % list.size()]
	b.text = "%s: %s" % [key, current[key]]
	print("[playtest] %s -> %s" % [key, current[key]])   # also write it to your playtest log

func get_value(key: String) -> String:
	return current[key]
```

**Roblox (Luau):**

```lua
-- Server: per-player A/B variant via attributes; a client UI button asks to cycle it.
local VARIANTS = { attackStyle = { "stopToAttack", "runningAttack" }, controlPreset = { "snappy", "floaty", "momentum" } }
local remote = Instance.new("RemoteEvent"); remote.Name = "CycleVariant"; remote.Parent = game.ReplicatedStorage

game.Players.PlayerAdded:Connect(function(p)
	for key, list in VARIANTS do p:SetAttribute(key, list[1]) end
end)

remote.OnServerEvent:Connect(function(p, key: string)
	local list = VARIANTS[key]
	if not list then return end
	local i = table.find(list, p:GetAttribute(key)) or 1
	p:SetAttribute(key, list[(i % #list) + 1])
	print("[playtest]", p.Name, key, "->", p:GetAttribute(key))
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class Variants
{
    readonly Dictionary<string, string[]> _options = new()
    {
        ["attack_style"] = new[] { "stop_to_attack", "running_attack" },
        ["control_preset"] = new[] { "snappy", "floaty", "momentum" },
    };
    readonly Dictionary<string, int> _index = new();
    public event Action<string, string> Changed;     // hook to the playtest log

    public string Get(string key) => _options[key][_index.GetValueOrDefault(key)];

    public void Cycle(string key)
    {
        _index[key] = (_index.GetValueOrDefault(key) + 1) % _options[key].Length;
        Changed?.Invoke(key, Get(key));
    }
    // Debug overlay: one button per key calling Cycle(key).
}
```

## Engines, tools, workflow and motivation

### TOOLS: everything he uses, with free options

| Job | What he uses | Free option |
| --- | --- | --- |
| Engine | Godot (free, no revenue share) | same |
| Code editor | JetBrains Rider (free for non-commercial use) | Godot's built-in editor or VS Code |
| Source control | GitHub | same (free) |
| Pixel art | Aseprite ($20) | Aseprite compiled from its public source (they publish a guide) |
| Tasks | Jira (code and design) + Trello (art), free tiers | any task tracker |
| Docs, mockups, roadmaps | Google Docs/Sheets + Figma (free tier for most of the project) | same |

All of it can be used without spending money, apart from the computer.

### Working in the Editor! Tool scripts

**The tip:** Tweaking moving-platform speed by closing the game, editing a number and relaunching is painfully slow. A **tool script** runs in the editor, so the platforms move right there while you change values. Careful: there's no safety net. If a tool script deletes or moves things by accident, those changes get saved and you fix them by hand.

**Godot (GDScript):**

```gdscript
@tool
extends AnimatableBody2D
@export var travel := Vector2(0, -96)
@export var speed := 1.0:
	set(v): speed = v; _t = 0.0         # re-run preview when you change it in the inspector
var _t := 0.0
var _origin := Vector2.ZERO

func _ready() -> void: _origin = position
func _physics_process(delta: float) -> void:
	_t += delta * speed
	position = _origin + travel * (0.5 - 0.5 * cos(_t))
	if Engine.is_editor_hint() and _t > TAU * 4: _t = 0.0   # loop the preview in the editor
# Guard anything destructive: if Engine.is_editor_hint(): return  before freeing or spawning nodes.
```

**Roblox (Luau):** a Studio plugin script, or a Script with `RunContext = Plugin`, can preview motion in Edit mode; do it on a clone so nothing gets saved by accident.

```lua
-- Plugin script: preview a platform's path on a ghost copy while editing.
local RunService = game:GetService("RunService")
local platform = workspace.MovingPlatform :: BasePart
local ghost = platform:Clone(); ghost.Name = "_Preview"; ghost.Transparency = 0.6; ghost.Archivable = false
ghost.Parent = workspace
local t = 0
RunService.Heartbeat:Connect(function(dt)
	t += dt * (platform:GetAttribute("Speed") or 1)
	ghost.CFrame = platform.CFrame + (platform:GetAttribute("Travel") or Vector3.new(0, 12, 0)) * (0.5 - 0.5 * math.cos(t))
end)
-- Archivable = false keeps the ghost out of saved places.
```

**C# (Relic Engine):** if Relic has an editor mode, give components an `UpdateInEditor` flag; otherwise add hot-reload of tuning values.

```csharp
// Hot-reload tuning.json while the game runs: tweak numbers, save the file, see the change instantly.
var watcher = new FileSystemWatcher("data", "tuning.json") { EnableRaisingEvents = true };
watcher.Changed += (_, _) => mainThreadQueue.Enqueue(() => Tuning.Load("data/tuning.json"));
```

### Which game engine is the best? / Game Engines!: picking an engine

**The tip:** ("Godot. Good chat, see you next time.") Really: decide what game you're making, then pick the engine that suits it. Unreal for high-fidelity open-world 3D; Unity for VR. If you're new and don't have a dream game yet, pick something beginner-friendly and general-purpose. He recommends Godot, but Unity and GameMaker are fine too. An engine is a tool. And consider who controls it: Unity announced a per-install runtime fee, then cancelled it, but a company that owns the engine can change terms on future versions. Open-source Godot can't do that, which is the main reason he picked it for Isidora's Edge.

### Making BIG Changes! Version control

**The tip:** Imagine spending two months turning Isidora into a big frog, and playtesting shows it's a terrible idea. With version control (Git) you don't spend two more months undoing it: every commit is a saved version you can return to, such as June 15, 2022, in a click, and come back just as easily. If your computer dies, you download the latest version on a new one.

**How to set it up (all engines):**

1. Install Git and create a GitHub (or GitLab) repository.
2. Add a `.gitignore` for your engine: Godot ignores `.godot/`; Roblox with Rojo commits the `src/` folder and `default.project.json`, not the `.rbxl`; Relic Engine ignores `bin/` and `obj/`.
3. Set up Git LFS for big binaries (`git lfs track "*.png" "*.wav" "*.aseprite"`).
4. Commit after every working change with a clear message; try risky features (the frog) on a branch: `git switch -c frog-isidora`.
5. To abandon the experiment: `git switch main`. To recover an old version: `git log`, then `git switch --detach <commit>`.

### Can AI Make Games? Know its limits

**The tip:** ChatGPT writes bad Godot code. Asked for a bouncy button, it produced code that errored, gave wrong explanations for the errors ("not properly typed at compile time"), and kept producing broken fixes. The reason: it was writing **Godot 3** code (the old Tween node) while claiming it was Godot 4, because it was trained mostly on Godot 3 code. Keep that in mind, or use Unity, since AI is much better at C#.

**How to set it up:** always state the version ("Godot 4.4, GDScript 2.0", "Roblox strict Luau", ".NET 8 C#"), paste the actual error text, and check the engine docs for any API it suggests. For Godot, watch for Godot 3 tells: `Tween` nodes, `yield`, `export var`, `onready var`, `KinematicBody2D`.

### Burning out? No motivation?

**The tip:** He's no stranger to burnout (weeks of severe crunch on Halo Infinite, and now a full-time game dev job plus YouTube plus Isidora's Edge). His two strategies:

1. **Rest is as important as dev time.** You can't work well tired. He sometimes feels guilty playing a game instead of working, but he has to rest or he'll burn out.
2. **Focus on the task, not the release.** Plan the end product, but once a sprint's tasks are set, focus only on them and enjoy making them. Thinking about a release years away makes it hard to care about one enemy's new attack. "If you have fun making a game, you'll make a more fun game."

**How to set it up:** plan in short sprints (1–2 weeks) with a small task list; schedule days off like tasks; keep a "done" list so progress is visible.

### Which engine should you use? Match it to your goal

**The tip:** His New Year's resolution guide. **Total beginner → Godot.** GDScript is the easiest language to start with. The node tree works like folders on your computer, and it quietly forces good architecture: a player made of a Sprite node, an AnimationPlayer, a CharacterBody and a Hurtbox is already a modular component system. It's also very lightweight. He timed it: Godot download → 3D character walking in a scene took 2 min 15 s, while Unity took over 3 minutes just to open an empty project. **Want a job in the industry → Unreal**, because more and more studios are moving to it. **Game jams and hobby projects → Godot** (lightweight, 2D and 3D, transferable skills, huge community). **Dream game:** 2D → Godot (the best UI system with Control nodes, and an easy AnimationPlayer). Realistic or open-world 3D → Unreal (the steepest learning curve). Stylised, level-based 3D → Godot or Unity, but Unity for online multiplayer. VR → Unity, by far the best tooling. **Excited about a specific engine or tutorial → use that one**, because excitement is worth its weight in gold. From his Q&A: when a decision is easily reversible (download an engine, try it, delete it), just try it. Skills transfer: he started in Halo's proprietary Slipspace engine, and GDScript knowledge carries over to C#.

**How to set it up:**

1. Write down your actual goal (job, jam, a specific dream game, learning).
2. Pick from the list above, install it, and get *something* on screen today. In Godot: put the default icon in a scene, then make it move, then add gravity, then platform with it.
3. If you're truly blocked for days, ask the engine's community (official Discord or forums) before switching engines.

**Godot (GDScript):**

```gdscript
# Your first 10 minutes in Godot: the icon that moves, falls and jumps.
# Scene: CharacterBody2D (this script) > Sprite2D (icon.svg) + CollisionShape2D (RectangleShape2D).
# Add a StaticBody2D floor below it.
extends CharacterBody2D
const SPEED := 200.0
const JUMP := -400.0
var gravity: float = ProjectSettings.get_setting("physics/2d/default_gravity")

func _physics_process(delta: float) -> void:
	if not is_on_floor():
		velocity.y += gravity * delta
	if Input.is_action_just_pressed("ui_accept") and is_on_floor():
		velocity.y = JUMP
	velocity.x = Input.get_axis("ui_left", "ui_right") * SPEED
	move_and_slide()
```

**Roblox (Luau):**

```lua
-- Your first 10 minutes in Roblox Studio: a part that does something when touched.
-- Insert a Part in Workspace, add a Script inside it, paste this, press Play.
local part = script.Parent
part.Anchored = true
part.BrickColor = BrickColor.new("Bright green")

local debounce = false
part.Touched:Connect(function(hit)
	local humanoid = hit.Parent:FindFirstChildOfClass("Humanoid")
	if humanoid and not debounce then
		debounce = true
		humanoid.JumpPower = 100                      -- touch it to get a super jump
		part.BrickColor = BrickColor.new("Bright red")
		task.wait(1)
		part.BrickColor = BrickColor.new("Bright green")
		debounce = false
	end
end)
```

**C# (Relic Engine):**

```csharp
// Your first 10 minutes in Relic: a box that moves, falls and jumps.
using System.Numerics;

public sealed class FirstBox
{
    public Vector3 Position, Velocity;
    const float Speed = 5f, Jump = 9f, Gravity = 25f, FloorY = 0f;

    public void Tick(float dt, float axis, bool jumpPressed)
    {
        bool grounded = Position.Y <= FloorY + 0.001f;
        if (!grounded) Velocity.Y -= Gravity * dt;
        else { Position.Y = FloorY; if (Velocity.Y < 0) Velocity.Y = 0; if (jumpPressed) Velocity.Y = Jump; }
        Velocity.X = axis * Speed;
        Position += Velocity * dt;
    }
}
```

### Use version control from day one (and write commit messages you can use later)

**The tip:** He admitted working in "risky business mode" for months, where one mistake or a dead drive would lose everything, until he finally set up a Git repo. His reasons: a backup off your machine, easy reverting, and seeing old states of the project. It later paid off twice. Upgrading Godot 3 → 4 happened on a separate branch, because the converter rewrites files in place. And for devlogs, checking out old commits to record footage of earlier versions beats recording constantly. That works best with descriptive commit messages, not his "a bunch of stuff" and "oof, I did a bunch of stuff". The same cleanup session, he followed GDQuest's project-structure style guide and rebuilt the jam-era project into a fresh one, importing only what he recognised.

**How to set it up:**

1. `git init`, add an engine-appropriate `.gitignore`, commit, push to a private GitHub/GitLab repo.
2. Commit at least daily, with messages that say *what changed in the game* ("Frog boss: add potato kick + fling damage").
3. Use branches for risky changes (engine upgrades, big refactors). Tag milestones (`demo-v0.3`) so you can find them for footage.
4. Large binary art: use Git LFS for `.psd`, `.aseprite`, `.wav`, `.blend`.

**Godot (GDScript):**

```gdscript
# .gitignore for a Godot 4 project (save as .gitignore in the project root):
#   .godot/
#   *.translation
#   export_presets.cfg      # if it contains credentials
#   /builds/
#
# .gitattributes for LFS:
#   *.png filter=lfs diff=lfs merge=lfs -text
#   *.wav filter=lfs diff=lfs merge=lfs -text
#   *.aseprite filter=lfs diff=lfs merge=lfs -text
#
# Optional: show the current commit in your debug overlay so playtest bugs map to a version.
extends Label
func _ready() -> void:
	var out := []
	if OS.execute("git", ["rev-parse", "--short", "HEAD"], out) == 0 and out.size() > 0:
		text = "build " + str(out[0]).strip_edges()
```

**Roblox (Luau):**

```lua
-- Roblox: real version control means syncing scripts to files with Rojo, then Git.
-- default.project.json (Rojo):
-- {
--   "name": "MyGame",
--   "tree": {
--     "$className": "DataModel",
--     "ReplicatedStorage": { "Shared": { "$path": "src/shared" } },
--     "ServerScriptService": { "Server": { "$path": "src/server" } },
--     "StarterPlayer": { "StarterPlayerScripts": { "Client": { "$path": "src/client" } } }
--   }
-- }
-- Then: rojo serve   (Studio plugin connects), and commit src/ with Git.
-- Put the commit hash into a StringValue at build time so bug reports carry the version:
local versionValue = game.ReplicatedStorage:FindFirstChild("BuildVersion")
print("Running build", versionValue and versionValue.Value or "dev")
```

**C# (Relic Engine):**

```csharp
// .gitignore for a C# engine repo:
//   bin/  obj/  *.user  .vs/  /Builds/
// Embed the commit hash at build time (in the .csproj):
//   <Target Name="GitHash" BeforeTargets="BeforeBuild">
//     <Exec Command="git rev-parse --short HEAD" ConsoleToMSBuild="true"><Output TaskParameter="ConsoleOutput" PropertyName="GitHash" /></Exec>
//     <ItemGroup><AssemblyAttribute Include="System.Reflection.AssemblyInformationalVersionAttribute"><_Parameter1>$(GitHash)</_Parameter1></AssemblyAttribute></ItemGroup>
//   </Target>
using System.Reflection;

public static class BuildInfo
{
    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
}
```

### Engineer like a pro: define the problem, brute-force first, build for your own strengths

**The tip:** Three habits he brought from Amazon and 343 Industries. **Define the requirements before building a system**: "if you don't know what you want your system to do, how could you possibly make it do it?" His frame-data system had three requirements (author visually, generic for every attack, data lives in the AnimationPlayer). His decoration editor had four. Listing them exposed his biggest mistake, misreading "the artist can't use *this project*" as "the artist can't use Godot", and saved months. **Try the dumbest solution first.** If it works with no drawbacks, you saved a lot of time. If not, you learned about the problem cheaply (shrinking real tilesets onto the map: 2500 fps → 40 fps, so not viable, but it told him why). **Build tools for your own strengths.** He made a no-code, drag-and-drop AI system out of habit (at Halo he handed systems to designers who didn't program), but he's the designer *and* a strong programmer. So per-enemy state machines in code were simpler and faster. The flip side, for a team: build external tools for teammates who won't open the engine (he built card-authoring tools for designers at a card-game studio). **Look for an existing solution first** (he tried MetSys before writing his own map), and don't build a level editor when the engine already is one.

**How to set it up:**

1. Before coding a system, write 3–5 numbered requirements and one sentence on who will use it.
2. Spend an hour on the brute-force version and measure it. Only then design the clever version.
3. Ask: "Is there a plugin or built-in feature that already does this?" and "Am I rebuilding something the engine has?"

**Godot (GDScript):**

```gdscript
# A tiny "measure before you optimise" harness: run the brute-force idea N times and time it.
extends Node
func benchmark(label: String, iterations: int, fn: Callable) -> void:
	var t0 := Time.get_ticks_usec()
	for i in iterations:
		fn.call()
	var ms := (Time.get_ticks_usec() - t0) / 1000.0
	print("%s: %.2f ms total, %.4f ms each" % [label, ms, ms / iterations])

func _ready() -> void:
	# e.g. how expensive is instancing 300 shrunken room tilemaps for a world map?
	var room := preload("res://rooms/forest_01.tscn")
	benchmark("instance 300 rooms", 300, func(): add_child(room.instantiate()))
	await get_tree().process_frame
	print("FPS with brute-force map: ", Engine.get_frames_per_second())
```

**Roblox (Luau):**

```lua
-- Brute-force benchmark in the command bar before committing to a design.
local function benchmark(label: string, iterations: number, fn: () -> ())
	local t0 = os.clock()
	for _ = 1, iterations do fn() end
	local ms = (os.clock() - t0) * 1000
	print(string.format("%s: %.2f ms total, %.4f ms each", label, ms, ms / iterations))
end

local template = game.ServerStorage.Rooms.Forest1
local folder = Instance.new("Folder", workspace)
benchmark("clone 300 rooms", 300, function() template:Clone().Parent = folder end)
task.wait(1)
print("Heartbeat FPS:", math.floor(1 / game:GetService("RunService").Heartbeat:Wait()))
folder:Destroy()
```

**C# (Relic Engine):**

```csharp
using System;
using System.Diagnostics;

public static class Bench
{
    public static double Run(string label, int iterations, Action fn, Action<string> log)
    {
        fn();                                    // warm-up (JIT)
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < iterations; i++) fn();
        sw.Stop();
        double ms = sw.Elapsed.TotalMilliseconds;
        log($"{label}: {ms:F2} ms total, {ms / iterations:F4} ms each");
        return ms / iterations;
    }
}
// Requirements first, as a checklist in the system's header comment:
//   R1 author hitboxes visually  R2 one generic system  R3 timing lives in the animation  -> then build.
```

### Scope it like a series of game jams (and re-check your big decisions)

**The tip:** When he started Isidora's Edge he scoped it as a level-by-level game, deliberately not a Metroidvania, because a big interconnected map was an unknown and a source of scope creep, and he gets overwhelmed easily. Each level would be a **vertical slice**, built like a long game jam (1–1.5 months each). His estimate: 4 levels in 5–6 months, an intro and finale in 2–3, and polish and engine features (save/load, accessibility, menus) in 2–3, for 10–12 months total. Years later, with a part-time job and a growing team, he changed genre. **Re-examine early decisions whenever the scope or situation changes**, because the reason you made them may no longer apply. He also scoped the original structure to his capacity: four richly built levels, each with a mid-boss acting like a second final boss (instead of Mega Man's eight), reused enemies within a level, and secret bosses found through map coordinates. Under-promise release dates ("I ain't trying to be Silksong").

**How to set it up:**

1. Break the game into slices that are each playable start to finish. Estimate each slice from your jam experience.
2. Add explicit buckets for engine features, polish, accessibility and porting. They're always bigger than you think.
3. Every few months, re-read your original "why" for each major decision and check it still holds.

**Godot (GDScript):**

```gdscript
# scope_estimate.gd — EditorScript: sum estimates from a simple CSV (slice, weeks_low, weeks_high).
@tool
extends EditorScript
func _run() -> void:
	var f := FileAccess.open("res://docs/scope.csv", FileAccess.READ)
	var low := 0.0
	var high := 0.0
	f.get_csv_line()                              # header
	while not f.eof_reached():
		var row := f.get_csv_line()
		if row.size() < 3:
			continue
		low += float(row[1])
		high += float(row[2])
		print("%-28s %4s – %4s weeks" % [row[0], row[1], row[2]])
	print("TOTAL: %.0f – %.0f weeks (%.1f – %.1f months)" % [low, high, low / 4.33, high / 4.33])
	print("Reality check: multiply by 1.5–2 if you're part-time.")
```

**Roblox (Luau):**

```lua
-- Keep the scope list as data in the place file so it travels with the project.
local SCOPE = {
	{ "Level 1 vertical slice", 4, 6 }, { "Level 2", 4, 6 }, { "Level 3", 4, 6 }, { "Level 4", 4, 6 },
	{ "Intro + finale", 8, 12 }, { "Save/load, settings, accessibility", 6, 10 }, { "Polish + bugs", 6, 12 },
}
local low, high = 0, 0
for _, s in SCOPE do
	low += s[2]; high += s[3]
	print(string.format("%-36s %d-%d weeks", s[1], s[2], s[3]))
end
print(string.format("TOTAL %d-%d weeks (%.1f-%.1f months)", low, high, low / 4.33, high / 4.33))
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed record ScopeItem(string Name, float WeeksLow, float WeeksHigh, bool Done = false);

public static class ScopeEstimate
{
    public static (float lowMonths, float highMonths) Remaining(IEnumerable<ScopeItem> items, float partTimeFactor = 1.5f)
    {
        var open = items.Where(i => !i.Done).ToList();
        return (open.Sum(i => i.WeeksLow) * partTimeFactor / 4.33f, open.Sum(i => i.WeeksHigh) * partTimeFactor / 4.33f);
    }
}
```

### Working with a team: what to outsource and how to brief people

**The tip:** Running Isidora's Edge part-time, he had five jobs: design, art, programming, filming devlogs and editing them. He could only sustain three. He kept the ones he's best at or must do himself (design, programming, being on camera) and brought in a pixel artist and a video editor, which also let him post on a regular schedule (every two weeks). Finding people: follow artists you love (he found his animator on Twitter) and reach out to your first choice. Many environment artists he contacted were busy or never replied, so keep contacting people and keep promoting the game, because a visible project attracts collaborators. Brief them well. His environment artist asked for an **Environment Definition Document**, and writing it clarified his own design. **Trust the artist's pushback** on art decisions. Partners can also help with production (his wife ran sprints, scheduling, moderation and community), lore review (a writer friend checked for plot holes) and music. When someone has to step back for health reasons, their health comes first. Say so publicly so the community knows what happened.

**How to set it up:**

1. List every role the project needs, rate yourself on each, and outsource the lowest-rated one that's costing the most time.
2. For each hire, write a one-page brief: style references, technical specs (resolution, sprite sizes, palette limits, file formats), deliverables, deadlines and feedback rounds.
3. Hold a weekly short sync or sprint review, and keep a shared task board.

**Godot (GDScript):**

```gdscript
# asset_spec_check.gd — EditorScript that validates incoming art against the brief
# (sizes on the grid, nearest filtering) so feedback to artists is concrete.
@tool
extends EditorScript
const GRID := 16
const MAX_SPRITE := Vector2i(96, 96)

func _run() -> void:
	for f in DirAccess.get_files_at("res://art/incoming"):
		if not f.ends_with(".png"):
			continue
		var img := Image.load_from_file("res://art/incoming/" + f)
		var s := img.get_size()
		var issues := []
		if s.x % GRID != 0 or s.y % GRID != 0:
			issues.append("size %s not on %d px grid" % [s, GRID])
		if s.x > MAX_SPRITE.x * 16:
			issues.append("sheet wider than 16 frames")
		print("%s: %s" % [f, "OK" if issues.is_empty() else ", ".join(issues)])
```

**Roblox (Luau):**

```lua
-- Validate incoming meshes against the brief (triangle budget, size) before they enter the game.
local BUDGET_TRIS, MAX_SIZE = 4000, Vector3.new(40, 40, 40)
for _, m in game.ServerStorage.Incoming:GetDescendants() do
	if m:IsA("MeshPart") then
		local issues = {}
		local size = m.Size
		if size.X > MAX_SIZE.X or size.Y > MAX_SIZE.Y or size.Z > MAX_SIZE.Z then table.insert(issues, "too big " .. tostring(size)) end
		if m.RenderFidelity ~= Enum.RenderFidelity.Automatic then table.insert(issues, "set RenderFidelity to Automatic") end
		if m.CollisionFidelity == Enum.CollisionFidelity.PreciseConvexDecomposition then table.insert(issues, "use Box/Hull collision") end
		print(m:GetFullName(), if #issues == 0 then "OK" else table.concat(issues, "; "))
	end
end
-- (Triangle counts: check in the asset's import report; note the budget in the brief.)
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;

public sealed record AssetBrief(int Grid, int MaxWidth, int MaxHeight, string[] Formats);

public static class AssetCheck
{
    public static IEnumerable<string> Validate(string file, int width, int height, string format, AssetBrief brief)
    {
        if (System.Array.IndexOf(brief.Formats, format) < 0) yield return $"{file}: format {format} not in brief";
        if (width % brief.Grid != 0 || height % brief.Grid != 0) yield return $"{file}: {width}x{height} not on {brief.Grid}px grid";
        if (width > brief.MaxWidth || height > brief.MaxHeight) yield return $"{file}: exceeds {brief.MaxWidth}x{brief.MaxHeight}";
    }
}
```

### Getting started and staying motivated

**The tip:** His most repeated message. **Just start.** Download any engine, follow the most-viewed tutorial, and make anything. "Being ready is a myth: if you wait until you feel ready, you'll never start." **Getting stuck *is* progress**: the hours you spend stuck are how you learn the engine. **Ignore the gatekeeping** ("games aren't for most people", "if it takes more than two years it failed"). If you want to make art, make art. A business is a different question. Game jams are the best on-ramp. Isidora's Edge began as a VimJam game, and a single comment that the boss "reminded me of Hollow Knight" gave him the confidence to grow it. Long projects have bursts of feeling demoralised ("this is insurmountable"). That's normal and worth talking about. A finished piece of great art or a new animation can reinvigorate you. When he dreaded level design, the dread made the work worse, which made the dread worse. The fix was to step back and question the underlying decision (the genre), not to grind harder. Recording a daily devlog kept him accountable and stopped him getting sidetracked.

**How to set it up:**

1. Today: install, follow one tutorial to the end, and change one thing in it.
2. This month: enter one game jam (10-day jams fit around work or school).
3. Keep a visible log (a devlog, a Discord channel, a notes file) of what you did each session.
4. When you dread a part of the project for weeks, write down *why*, and check whether an earlier decision is causing it.

**Godot (GDScript):**

```gdscript
# session_log.gd — autoload: appends what you worked on each time you run the project from the editor.
extends Node
func _ready() -> void:
	if not OS.has_feature("editor"):
		return
	var path := "res://docs/dev_log.md"
	var f := FileAccess.open(path, FileAccess.READ_WRITE) if FileAccess.file_exists(path) else FileAccess.open(path, FileAccess.WRITE)
	f.seek_end()
	f.store_line("- %s ran project (scene: %s)" % [Time.get_datetime_string_from_system(), get_tree().current_scene.scene_file_path if get_tree().current_scene else "?"])
	# Add a line by hand at the end of each session: what changed, what's next.
```

**Roblox (Luau):**

```lua
-- Studio command bar: append a dated note to a "DevLog" StringValue that lives in the place file.
local log = game.ServerStorage:FindFirstChild("DevLog") or Instance.new("StringValue", game.ServerStorage)
log.Name = "DevLog"
local function note(text: string)
	log.Value ..= string.format("\n- %s %s", os.date("%Y-%m-%d"), text)
	print(log.Value)
end
note("Added grasping roots; next: playtest forest rooms 3-5")
```

**C# (Relic Engine):**

```csharp
using System;
using System.IO;

public static class DevLog
{
    // Call from your editor's "session end" hook or a hotkey.
    public static void Note(string projectRoot, string text) =>
        File.AppendAllText(Path.Combine(projectRoot, "docs", "dev_log.md"), $"- {DateTime.Now:yyyy-MM-dd HH:mm} {text}{Environment.NewLine}");
}
```

## Steam, marketing and career

### About Steam: put the page up early, and build art from one key art file

**The tip:** Don't drop your game on Steam the day it's done; nobody will find it. Put the store page up early to collect wishlists. He's seen 7,000–12,000 wishlists cited as the amount needed to reach the Popular Upcoming list. A page costs $100 (the Steam Direct fee) and needs lots of art assets in different sizes (capsules, library art and so on, all listed in the Steamworks docs). Instead of drawing each from scratch, make one layered piece of **key art** and rearrange the layers to fit each size (e.g. the 920 × 430 header capsule).

**How to set it up:**

1. Paint key art at a large size with separate layers: background, characters, logo.
2. For each required asset, make a new canvas at its exact size, paste the layers, and reposition and scale them (the logo must stay readable at small sizes).
3. Keep one source file per asset so updates are quick.

### Steam Achievements? The Steamworks SDK through a plugin

**The tip:** Detecting "bounced off Usher's head three times" is easy; telling Steam is the question. That's the **Steamworks SDK**, Steam's software development kit. Most engines have a plugin that wraps it, such as GodotSteam for Godot, and it also unlocks multiplayer, leaderboards and voice chat. Unlocking the achievement is one line.

**Godot (GDScript, GodotSteam):**

```gdscript
func _ready() -> void:
	var init := Steam.steamInitEx()             # app id from steam_appid.txt while developing
	if init.status != 0: push_warning("Steam not running: %s" % init.verbal)
var usher_bounces := 0
func on_pogo_usher() -> void:
	usher_bounces += 1
	if usher_bounces == 3:
		Steam.setAchievement("POGO_USHER_3")
		Steam.storeStats()
```

**Roblox (Luau):** Roblox has no Steam; its equivalent is Badges, awarded from the server.

```lua
local BadgeService = game:GetService("BadgeService")
local POGO_BADGE = 0000000000 -- your badge id
local function onPogoUsher(player: Player, count: number)
	if count == 3 then
		pcall(function() BadgeService:AwardBadge(player.UserId, POGO_BADGE) end)
	end
end
```

**C# (Relic Engine, Steamworks.NET):**

```csharp
using Steamworks;
// Startup: if (!SteamAPI.Init()) Log("Steam not running");   Each frame: SteamAPI.RunCallbacks();
int usherBounces;
void OnPogoUsher()
{
    if (++usherBounces == 3)
    {
        SteamUserStats.SetAchievement("POGO_USHER_3");
        SteamUserStats.StoreStats();
    }
}
```

### Steam Patching! Keep big assets separate from code

**The tip:** He pushed a one-tile fix for an out-of-bounds hole. The build is 125 MB, but players only downloaded 2.3 MB. Steam slices builds into roughly 1 MB chunks and only ships chunks that changed. So keep big assets (textures, music) packed separately from code and frequently changed data, so a small code change doesn't force players to redownload unchanged assets. Unreal needs extra care here because it packs everything into large .pak files.

**Godot:** export with "Embed PCK" off and consider splitting big audio and texture packs into separate `.pck` files loaded with `ProjectSettings.load_resource_pack("res://music.pck")`, so code updates only touch the main pack.

**Roblox:** there's no download patching to manage; updates are server-side and assets stream by ID.

**C# (Relic Engine):** ship assets as separate files or packs grouped by how often they change (e.g. `audio.pak`, `textures.pak`, `levels.pak`), with code in its own DLLs, and keep pack contents in a stable order so unchanged data produces identical bytes.

### Read a Steam page like a buyer (the Steam Guesser exercise)

**The tip:** Playing Jonas Tyroller's Steam Guesser (guess a random game's review count from its store page), he spelled out the signals he reads. **Release year and price** (a $20 Minecraft-looking game made him guess lower, because younger audiences spend less, but it had updates and 13k reviews). **Genre and length** (a 20-minute $5 game: almost surely few reviews). **Streamer exposure**: he'd seen Northern Lion play several of them, which hugely boosts sales. A **capsule that delivers the fantasy** (one 2012 capsule fit 2020 standards but not 2025). A **trailer that gets to the action fast** (17 seconds before you even see a spaceship is bad) and runs smoothly (laggy trailer footage hurts). Many **languages**, **Steam Deck** verified and **free-to-play** push numbers up. **Updates** imply success. A **consistent art style** and a trailer that makes you want to play matter most. A rough rule: sales ≈ reviews × 7 (it varies a lot). From his reviews of community games: screenshots showing **many distinct biomes** signal lots of content and value, and a polished jam game can go on Steam cheaply ($5) or with more levels. Steam Direct costs $100 per game, which is why his jam prizes were $100.

**How to set it up:**

1. Do the exercise yourself: pick 20 games in your genre, guess their reviews from the page alone, then check, and note which signals fooled you.
2. Audit your own page against that list: capsule fantasy, the first 5 seconds of the trailer, screenshot variety, languages, Deck support, price for the length.
3. Plan post-launch updates. They signal life and bring players back.

**Godot (GDScript):**

```gdscript
# steam_page_audit.gd — EditorScript checklist you fill in; prints what's missing.
@tool
extends EditorScript
var page := {
	"capsule_shows_fantasy": true,
	"trailer_action_within_seconds": 3.0,
	"trailer_60fps": true,
	"screenshot_biomes": 4,
	"languages": 5,
	"steam_deck_tested": false,
	"price_usd": 14.99,
	"hours_of_content": 6.0,
}

func _run() -> void:
	if not page.capsule_shows_fantasy: print("Capsule: show the core fantasy, not just a logo")
	if page.trailer_action_within_seconds > 5.0: print("Trailer: gameplay must start within ~5 s")
	if not page.trailer_60fps: print("Trailer: record smooth footage (no lag)")
	if page.screenshot_biomes < 3: print("Screenshots: show at least 3 distinct areas")
	if page.languages < 3: print("Localization: more languages widen the audience")
	if not page.steam_deck_tested: print("Test on Steam Deck and request verification")
	print("Price per hour: $%.2f" % (page.price_usd / maxf(page.hours_of_content, 0.1)))
	print("Rough sales estimate from reviews: reviews x 7 (very rough)")
```

**Roblox (Luau):**

```lua
-- Roblox equivalent: audit your experience page signals before a push.
local CHECK = {
	thumbnailsShowGameplay = true,      -- first thumbnail = the fantasy, not just a logo
	iconReadableAtSmallSize = true,
	videoThumbnailFirst5sAction = false,
	descriptionFirstLineHook = true,
	supportedLanguages = 3,
	mobileTested = true,
	updatesLast30Days = 2,
}
if not CHECK.videoThumbnailFirst5sAction then print("Video thumbnail: show gameplay in the first 5 seconds") end
if CHECK.supportedLanguages < 4 then print("Add translations: Roblox audience is global") end
if CHECK.updatesLast30Days < 1 then print("Ship an update: activity signals a living game") end
-- Track: Visits -> Play rate (thumbnail/icon quality) and D1 retention (first-session fun).
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed record StorePage(bool CapsuleShowsFantasy, float TrailerActionSeconds, bool Trailer60Fps, int ScreenshotBiomes,
                               int Languages, bool DeckTested, decimal PriceUsd, float HoursOfContent);

public static class StorePageAudit
{
    public static IEnumerable<string> Check(StorePage p)
    {
        if (!p.CapsuleShowsFantasy) yield return "Capsule should show the core fantasy";
        if (p.TrailerActionSeconds > 5) yield return "Trailer: get to gameplay within ~5 s";
        if (!p.Trailer60Fps) yield return "Trailer: capture smooth footage";
        if (p.ScreenshotBiomes < 3) yield return "Screenshots: show 3+ distinct areas";
        if (p.Languages < 3) yield return "Add languages";
        if (!p.DeckTested) yield return "Test on Steam Deck";
    }
    public static int RoughSalesFromReviews(int reviews) => reviews * 7;   // very rough rule of thumb
}
```

### Trailers that make people imagine playing

**The tip:** From his reviews. In Tethergeist's trailer, the viewer watches the character. When control switches to the spirit or ability, the viewer doesn't notice. When control shifts, zoom the camera, fade the character or otherwise emphasise the thing being controlled. A good trailer makes the viewer **imagine pulling off those smooth inputs themselves**. His other trailer notes: get to the action fast, avoid laggy footage, and show lots of distinct scenes, cool animations and choices (he called Soulcesto's trailer one that "makes you want to play"). For capturing footage he relies on version control: check out old commits to record past states for devlogs. For trailers, a dedicated **trailer mode** with a hidden HUD, a smooth cinematic camera and slow-motion hotkeys makes clean capture much easier.

**How to set it up:**

1. Add a debug "trailer mode" toggle: hide the HUD, disable debug overlays, lock 60 fps, and give the camera smoothing extra damping.
2. Hotkeys: slow-mo (0.5×), freeze, and toggle character visibility (to emphasise abilities).
3. Record input replays of your best runs, so you can re-record the same gameplay at higher quality or from different angles.

**Godot (GDScript):**

```gdscript
# trailer_mode.gd — autoload; F9 toggles. Also records and replays inputs.
extends Node
var enabled := false
var recording := false
var replaying := false
var frames: Array = []        # per physics frame: {action: pressed}
var _i := 0
const ACTIONS := ["left", "right", "up", "down", "jump", "dash", "attack"]

func _unhandled_input(e: InputEvent) -> void:
	if e is InputEventKey and e.pressed and not e.echo:
		match e.keycode:
			KEY_F9: _toggle()
			KEY_F10: Engine.time_scale = 0.5 if Engine.time_scale == 1.0 else 1.0
			KEY_F11:
				recording = not recording
				if recording: frames.clear()
			KEY_F12:
				replaying = true
				_i = 0

func _toggle() -> void:
	enabled = not enabled
	get_tree().call_group("hud", "set_visible", not enabled)
	Engine.max_fps = 60 if enabled else 0

func _physics_process(_d: float) -> void:
	if recording:
		var f := {}
		for a in ACTIONS: f[a] = Input.is_action_pressed(a)
		frames.append(f)
	elif replaying:
		if _i >= frames.size():
			replaying = false
			return
		for a in ACTIONS:
			if frames[_i][a]: Input.action_press(a)
			else: Input.action_release(a)
		_i += 1
```

**Roblox (Luau):**

```lua
-- LocalScript: trailer mode (hide UI, cinematic camera smoothing). Toggle with F9.
local UIS = game:GetService("UserInputService")
local RunService = game:GetService("RunService")
local StarterGui = game:GetService("StarterGui")
local player = game.Players.LocalPlayer
local cam = workspace.CurrentCamera
local trailer = false
local smoothCF

UIS.InputBegan:Connect(function(i, gp)
	if gp or i.KeyCode ~= Enum.KeyCode.F9 then return end
	trailer = not trailer
	for _, gui in player.PlayerGui:GetChildren() do
		if gui:IsA("ScreenGui") and gui.Name ~= "TrailerOverlay" then gui.Enabled = not trailer end
	end
	StarterGui:SetCoreGuiEnabled(Enum.CoreGuiType.All, not trailer)
	cam.CameraType = if trailer then Enum.CameraType.Scriptable else Enum.CameraType.Custom
	smoothCF = cam.CFrame
end)

RunService.RenderStepped:Connect(function(dt)
	if not trailer then return end
	local root = player.Character and player.Character:FindFirstChild("HumanoidRootPart")
	if not root then return end
	local target = CFrame.lookAt(root.Position + Vector3.new(0, 6, 22), root.Position)
	smoothCF = smoothCF:Lerp(target, 1 - math.exp(-2.5 * dt))        -- heavy damping = cinematic
	cam.CFrame = smoothCF
end)
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;

public sealed class InputRecorder
{
    readonly List<uint> _frames = new();        // bitmask of pressed actions per fixed tick
    int _i; public bool Recording, Replaying;

    public void Tick(ref uint liveMask)
    {
        if (Recording) _frames.Add(liveMask);
        else if (Replaying)
        {
            if (_i >= _frames.Count) { Replaying = false; return; }
            liveMask = _frames[_i++];             // feed the recorded input into the game instead of the device
        }
    }
    public void StartRecording() { _frames.Clear(); Recording = true; Replaying = false; }
    public void StartReplay() { _i = 0; Replaying = true; Recording = false; }
    // Determinism: run gameplay on a fixed timestep and seed RNG identically for faithful replays.
}

public sealed class TrailerMode
{
    public bool Enabled; public float TimeScale = 1f, CameraDamping = 8f;
    public void Toggle() { Enabled = !Enabled; CameraDamping = Enabled ? 2.5f : 8f; }   // HUD.Visible = !Enabled
    public void ToggleSlowMo() => TimeScale = TimeScale == 1f ? 0.5f : 1f;
}
```

### Key art that covers every Steam asset size, and briefing the artist

**The tip:** He commissioned key art from an illustrator he loved. Steam asks for the same art in many resolutions and aspect ratios (header, small and main capsules, vertical capsule, library hero, page background). The artist planned **one huge layered piece** with a breakdown of how each required asset would be cropped or adjusted from it. Kenneth gave the artist a big list of **lore, enemy sprites, story moments and world details**, and the final piece is packed with them, so fans can zoom in and find details. He waited for the key art before launching the Kickstarter pre-launch page and updating the Steam page. Isidora's Edge also has a Kickstarter pre-launch page to follow.

**How to set it up:**

1. List Steam's required graphic assets and sizes from the Steamworks documentation (they change, so check the current list) and give the artist the full list up front.
2. Ask for a layered master file with the logo on its own layer and safe areas marked for each crop.
3. Automate the crops from the master (code below) so updates to the art regenerate every asset.

**Godot (GDScript):**

```gdscript
# export_capsules.gd — EditorScript: crop/scale the key art master into each store asset.
# Sizes below are examples; use the current list from the Steamworks docs.
@tool
extends EditorScript
const ASSETS := {
	"header_capsule": Vector2i(920, 430),
	"small_capsule": Vector2i(462, 174),
	"main_capsule": Vector2i(1232, 706),
	"vertical_capsule": Vector2i(748, 896),
	"library_hero": Vector2i(3840, 1240),
}
# per asset: focus point in the master (0..1), so crops keep the character centred
const FOCUS := {"vertical_capsule": Vector2(0.42, 0.5), "library_hero": Vector2(0.5, 0.45)}

func _run() -> void:
	var master := Image.load_from_file("res://marketing/key_art_master.png")
	for name in ASSETS:
		var target: Vector2i = ASSETS[name]
		var aspect := float(target.x) / target.y
		var src := master.get_size()
		var crop := Vector2i(src.x, int(src.x / aspect)) if float(src.x) / src.y < aspect else Vector2i(int(src.y * aspect), src.y)
		crop = Vector2i(mini(crop.x, src.x), mini(crop.y, src.y))
		var f: Vector2 = FOCUS.get(name, Vector2(0.5, 0.5))
		var pos := Vector2i(clampi(int(src.x * f.x - crop.x / 2.0), 0, src.x - crop.x), clampi(int(src.y * f.y - crop.y / 2.0), 0, src.y - crop.y))
		var out := master.get_region(Rect2i(pos, crop))
		out.resize(target.x, target.y, Image.INTERPOLATE_LANCZOS)
		out.save_png("res://marketing/out/%s.png" % name)
		print("wrote ", name, " ", target)
```

**Roblox (Luau):**

```lua
-- Roblox store assets are fewer: game icon (512x512) and thumbnails (16:9, e.g. 1920x1080).
-- Keep a checklist in the place so the team knows what each needs.
local ASSETS = {
	{ name = "Icon", size = Vector2.new(512, 512), note = "readable at 50 px; one character + one colour block" },
	{ name = "Thumbnail1", size = Vector2.new(1920, 1080), note = "the fantasy: hero mid-action" },
	{ name = "Thumbnail2", size = Vector2.new(1920, 1080), note = "a second biome / mode" },
	{ name = "Thumbnail3", size = Vector2.new(1920, 1080), note = "social / co-op moment" },
}
for _, a in ASSETS do print(string.format("%-11s %dx%d  %s", a.name, a.size.X, a.size.Y, a.note)) end
```

**C# (Relic Engine):**

```csharp
using System;

public static class CapsuleCrop
{
    // Returns the source rectangle (x, y, w, h) to crop from a master image for a target aspect,
    // centred on a focus point (0..1) and clamped inside the image.
    public static (int x, int y, int w, int h) Crop(int srcW, int srcH, int targetW, int targetH, float focusX = 0.5f, float focusY = 0.5f)
    {
        float aspect = (float)targetW / targetH;
        int w = srcW, h = (int)(srcW / aspect);
        if (h > srcH) { h = srcH; w = (int)(srcH * aspect); }
        int x = Math.Clamp((int)(srcW * focusX - w / 2f), 0, srcW - w);
        int y = Math.Clamp((int)(srcH * focusY - h / 2f), 0, srcH - h);
        return (x, y, w, h);
    }
}
```

### Consoles, Kickstarter stretch goals and a community for playtests

**The tip:** Players constantly asked about a Switch or PlayStation release. Godot **can't legally export to consoles out of the box**. Console SDKs are under NDA, and an open-source engine can't include them. So you work with porting companies that maintain private Godot forks with the SDKs built in, which costs money. That makes a console port a natural **Kickstarter stretch goal**. He also expected Steam Deck to "just work" as a PC build after testing on the device. On community: he built a Discord (with a "find a team" forum for his jam), a subreddit for longer discussions and feedback, monthly "Reddit recap" or feedback streams, and a Patreon tier that gives **permanent playtest access**. That's a pool of motivated testers for builds like the movement playtest. He reads every comment, because commenters often give better ideas than he'd have alone, and he takes suggestions into videos.

**How to set it up:**

1. Keep platform-specific code behind one small interface (save paths, input glyphs, achievements, store overlays) so a porting partner has less to change.
2. Test on Steam Deck early: 1280×800, controller-only, text legibility.
3. Run playtests through a community channel with a signup list, and keep a testers document so you can invite people again later.

**Godot (GDScript):**

```gdscript
# platform.gd — autoload. Everything platform-specific goes through here.
extends Node
enum Kind { PC, STEAM_DECK, CONSOLE }
var kind := Kind.PC

func _ready() -> void:
	if OS.has_feature("steamdeck") or OS.get_environment("SteamDeck") == "1":
		kind = Kind.STEAM_DECK

func save_dir() -> String:
	return "user://saves"                # a console port replaces this with the platform save API

func button_glyph(action: StringName) -> Texture2D:
	var using_pad := Input.get_connected_joypads().size() > 0 or kind == Kind.STEAM_DECK
	var path := "res://ui/glyphs/%s_%s.png" % ["pad" if using_pad else "kb", action]
	return load(path) if ResourceLoader.exists(path) else null

func ui_scale() -> float:
	return 1.25 if kind == Kind.STEAM_DECK else 1.0     # 800p screen: bigger text
```

**Roblox (Luau):**

```lua
-- Roblox "platforms" are input types: keyboard, gamepad, touch, VR. Branch UI and prompts on them.
local UIS = game:GetService("UserInputService")
local GuiService = game:GetService("GuiService")

local function platform(): string
	if UIS.VREnabled then return "vr" end
	if UIS.GamepadEnabled and not UIS.KeyboardEnabled then return "console" end
	if UIS.TouchEnabled and not UIS.KeyboardEnabled then return "mobile" end
	return "pc"
end

local function glyphFor(action: string): string
	local p = platform()
	local map = {
		pc = { jump = "Space", attack = "LMB" },
		console = { jump = "ButtonA", attack = "ButtonX" },
		mobile = { jump = "Tap Jump", attack = "Tap Attack" },
	}
	return (map[p] or map.pc)[action]
end

UIS.LastInputTypeChanged:Connect(function() print("Input now:", platform()) end)
return { platform = platform, glyphFor = glyphFor, isTenFoot = GuiService:IsTenFootInterface() }
```

**C# (Relic Engine):**

```csharp
using System;
using System.IO;

public interface IPlatform
{
    string SaveDirectory { get; }
    string GlyphFor(string action, bool usingPad);
    float UiScale { get; }
    void UnlockAchievement(string id);
}

public sealed class PcPlatform : IPlatform
{
    public string SaveDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RelicGame", "saves");
    public string GlyphFor(string action, bool usingPad) => usingPad ? $"pad_{action}" : $"kb_{action}";
    public float UiScale => Environment.GetEnvironmentVariable("SteamDeck") == "1" ? 1.25f : 1f;
    public void UnlockAchievement(string id) { /* Steamworks call */ }
}
// A console port implements IPlatform with the platform SDK; game code never calls OS APIs directly.
```

## Lessons from the livestreams (Showcase Saturday, Feedback Friday, jam streams, Silksong)

All 76 stream VODs (about 300 hours) were read from their transcripts. Most of the time is spent playing community games, so the useful content is his feedback. The entries below collect every recurring point, grouped by topic, with the games he was reviewing as examples. Points that already have a full entry earlier in the doc are only cross-referenced here.

### Make the optimal strategy the fun strategy (players will optimise the fun out)

**The tip:** His most-repeated design note across the streams: "if you let players optimise the fun out of a game, they will." Examples he caught:

- **Spam-punch dominance:** in a kaiju brawler, spamming punch beat everything. Fix: fatigue, where each successive punch comes out slower.
- **Stalling for money:** in a card game, sitting around stacking cash was optimal. Fix: pay out for every spare turn left at the end of a job, and keep the reward currency separate from the resource you use to finish the job.
- **Unfair redraws:** "recycle" could draw back cards you already held. Fix: set drawn cards aside, and cycle through the whole deck before reshuffling. That's more predictable, so it's easier to balance.
- **The turtle:** in a Beyblade game, a super-defensive turtle playstyle was optimal ("accidentally incentivised a boring play style").
- **Suiciding on purpose:** in a platformer, respawning at the same checkpoint with full HP beat continuing on low HP, so players killed themselves on spikes. Players follow incentives, so avoid perverse ones.
- **Dash and shotgun trivialising content:** an overpowered dash trivialised the boss, and a shotgun trivialised every enemy.
- **Design for the base kit:** in a one-row shooter, design the fights around *not* having the multi-shot upgrade. Then the upgrade adds options instead of being required.
- **Watch for positive feedback loops for losing:** a weak deck makes you lose more, which weakens the deck further.

Counter-design he praised: Slay the Spire's Time Eater, which ends your turn after 12 cards and so punishes the 100-cards-a-turn build. That forces backup strategies. His guiding question: "what are the ways you can make playing optimally more fun?"

**How to set it up:**

1. In every playtest, note what strategy testers converge on. If it's boring, that's a design bug, not a player problem.
2. Add soft counters (diminishing returns, fatigue, cooldowns, enemies that punish the habit) rather than hard bans.
3. Reward finishing efficiently (unused turns, time left) so stalling isn't optimal.

**Godot (GDScript):**

```gdscript
# diminishing_action.gd: each repeat of the same action within a window gets slower or weaker.
# Attach to the player; call use("punch") before performing an attack.
extends Node
@export var window := 1.2            # seconds before the fatigue resets
@export var slowdown_per_use := 0.15 # +15% startup per consecutive use
@export var max_stacks := 4
var _last_action := ""
var _stacks := 0
var _t := 0.0

func _process(delta: float) -> void:
	_t += delta
	if _t > window:
		_stacks = 0

func use(action: String) -> float:
	# Returns the multiplier to apply to the attack's startup time.
	if action == _last_action and _t <= window:
		_stacks = mini(_stacks + 1, max_stacks)
	else:
		_stacks = 0
	_last_action = action
	_t = 0.0
	return 1.0 + _stacks * slowdown_per_use

# Card game: reward spare turns so finishing fast is optimal.
static func spare_turn_payout(turns_left: int, difficulty: int) -> int:
	return turns_left * (2 + difficulty)
```

**Roblox (Luau):**

```lua
-- ServerScript module: fatigue per player per action, validated on the server.
local Fatigue = {}
local WINDOW, SLOW_PER_USE, MAX_STACKS = 1.2, 0.15, 4
local state = {} -- [player] = { last = "", stacks = 0, t = 0 }

function Fatigue.use(player: Player, action: string): number
	local s = state[player] or { last = "", stacks = 0, t = 0 }
	local now = os.clock()
	if s.last == action and now - s.t <= WINDOW then
		s.stacks = math.min(s.stacks + 1, MAX_STACKS)
	else
		s.stacks = 0
	end
	s.last, s.t = action, now
	state[player] = s
	return 1 + s.stacks * SLOW_PER_USE -- startup multiplier
end

game.Players.PlayerRemoving:Connect(function(p) state[p] = nil end)

-- Deck that never redraws held cards: draw pile, hand, discard. Reshuffle only when the draw pile is empty.
function Fatigue.newDeck(cards: { string })
	local deck = { draw = table.clone(cards), discard = {}, hand = {} }
	local rng = Random.new()
	local function shuffle(t) for i = #t, 2, -1 do local j = rng:NextInteger(1, i); t[i], t[j] = t[j], t[i] end end
	shuffle(deck.draw)
	function deck.drawCard()
		if #deck.draw == 0 then deck.draw, deck.discard = deck.discard, {}; shuffle(deck.draw) end
		local c = table.remove(deck.draw)
		if c then table.insert(deck.hand, c) end
		return c
	end
	function deck.recycle(n: number) -- set the hand aside FIRST, then draw new cards
		for _ = 1, #deck.hand do table.insert(deck.discard, table.remove(deck.hand)) end
		for _ = 1, n do deck.drawCard() end
	end
	return deck
end
return Fatigue
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class ActionFatigue
{
    public float Window = 1.2f, SlowPerUse = 0.15f; public int MaxStacks = 4;
    string _last = ""; int _stacks; float _sinceLast = float.MaxValue;

    public void Tick(float dt) => _sinceLast += dt;

    public float Use(string action)
    {
        _stacks = action == _last && _sinceLast <= Window ? Math.Min(_stacks + 1, MaxStacks) : 0;
        _last = action; _sinceLast = 0f;
        return 1f + _stacks * SlowPerUse;           // multiply attack startup by this
    }
}

public sealed class Deck<T>
{
    readonly List<T> _draw, _discard = new(), _hand = new(); readonly Random _rng = new();
    public IReadOnlyList<T> Hand => _hand;
    public Deck(IEnumerable<T> cards) { _draw = new List<T>(cards); Shuffle(_draw); }

    public bool Draw()
    {
        if (_draw.Count == 0) { _draw.AddRange(_discard); _discard.Clear(); Shuffle(_draw); }
        if (_draw.Count == 0) return false;
        _hand.Add(_draw[^1]); _draw.RemoveAt(_draw.Count - 1); return true;
    }
    public void Recycle(int n) { _discard.AddRange(_hand); _hand.Clear(); for (int i = 0; i < n; i++) Draw(); }
    void Shuffle(List<T> l) { for (int i = l.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); (l[i], l[j]) = (l[j], l[i]); } }
}
```

### Boss fights that read, feel fair and use your core mechanic

**The tip:** His boss checklist from dozens of reviews.

- **Clear windups *and* cooldowns:** players should react to *the boss*, not "get out of the way of any hitbox". Make attacks **reactable**. He measures them by scrubbing the video in an editor, timing from the first visible tell to the hit, and comparing that to human reaction time (his own is \~200–250 ms).
- **No unfair entrances:** attacks from off-screen with no warning feel unfair. Draw attention to hazard entrances (saw blades summoned from a pose were easy to miss).
- **No hits during phase transitions:** the boss shouldn't hit you mid-transition, because you want to be ready for what comes next.
- **Watch the HP:** if the boss is immune for long windows, it needs less HP. The first real boss usually has far too much HP, while long gauntlets suit late bosses.
- **Mind the curve:** a trivial first boss followed by a fast, brutal one is a spike. Save the hard boss for later, and fight the single version before the double version.
- **Teach the interaction before the fight:** introduce every element beforehand so players piece it together ("it's glowing and venting, I can break its parts now"). Reflecting projectiles that *look* like they should hurt the boss, but don't, read as missing hit feedback.
- **Use the core mechanic:** a health-balance game whose bosses constantly drain HP bypasses its own conceit. Undertale's green healing projectiles show how to fold the mechanic into the fight.
- **Build the fight around the mechanic:** with a grapple mech boss, climb it while it shakes you off. Don't put a messy brute-forceable fight around grapple points.
- **Sell the theme in the moveset:** a figure skater spins up projectiles, and a DJ should headbang and leave spinning turntables that fire.
- **Area control and positional management:** this is what makes Hollow Knight and Silksong bosses engaging, not just telegraph, dodge, punish. Bosses that threaten the space above you discourage pogo abuse, and a fast repositioning jump is fair when *your* action (pogoing) is the telegraph. Silksong gives early bosses longer jump tells because the diagonal pogo is harder to abuse early.
- **Design the player kit with the bosses in mind:** Silksong's in-air healing forces every boss to handle it (Lace climbs the wall after you), so he chose grounded Hollow Knight-style healing.
- **Cadence:** quick win, quick win, then a tough satisfying win, and players are hooked.

**How to set it up:**

1. Give every attack data: telegraph time, active time, recovery time. Assert that telegraph ≥ the reaction floor for its difficulty tier.
2. Make the boss invulnerable and passive during phase transitions.
3. Check boss HP against your measured DPS: target fight length = (HP ÷ realistic DPS) + time spent in immune windows.

**Godot (GDScript):**

```gdscript
# boss_attack.gd: Resource describing one attack. A validator flags unreactable tells.
class_name BossAttack
extends Resource
@export var name := "slam"
@export var telegraph := 0.6   # seconds from first visible tell to the hitbox going active
@export var active := 0.15
@export var recovery := 0.5    # the punish window
@export var tier := 1          # 1 = early game ... 3 = late game

const REACTION_FLOOR := {1: 0.45, 2: 0.35, 3: 0.25}

func validate() -> String:
	var floor_s: float = REACTION_FLOOR.get(tier, 0.3)
	if telegraph < floor_s:
		return "%s: telegraph %.2fs is below the %.2fs floor for tier %d" % [name, telegraph, floor_s, tier]
	return ""

# boss.gd (excerpt): phase transition = invulnerable + passive.
# var transitioning := false
# func take_damage(amount: int) -> void:
# 	if transitioning:
# 		return
# 	hp -= amount
# 	if hp <= phase_threshold and phase == 1:
# 		_start_phase_two()
# func _start_phase_two() -> void:
# 	transitioning = true
# 	$AttackTimer.stop()
# 	$AnimationPlayer.play("phase_transition")
# 	await $AnimationPlayer.animation_finished
# 	phase = 2
# 	transitioning = false
# 	$AttackTimer.start()
```

**Roblox (Luau):**

```lua
-- ModuleScript BossAttacks: attack data plus a validator you run in Studio.
local REACTION_FLOOR = { [1] = 0.45, [2] = 0.35, [3] = 0.25 }
local Attacks = {
	slam = { telegraph = 0.6, active = 0.15, recovery = 0.5, tier = 1 },
	dash = { telegraph = 0.3, active = 0.2, recovery = 0.4, tier = 1 }, -- flagged below
}
for name, a in Attacks do
	local floorS = REACTION_FLOOR[a.tier] or 0.3
	if a.telegraph < floorS then
		warn(string.format("%s: telegraph %.2fs < %.2fs floor (tier %d)", name, a.telegraph, floorS, a.tier))
	end
end

-- Boss phase transition on the server: invulnerable + passive.
local Boss = { hp = 1000, phase = 1, transitioning = false }
function Boss.damage(amount: number)
	if Boss.transitioning then return end
	Boss.hp -= amount
	if Boss.phase == 1 and Boss.hp <= 500 then
		Boss.transitioning = true
		task.delay(2.0, function() Boss.phase = 2; Boss.transitioning = false end) -- play the transition anim meanwhile
	end
end
return { Attacks = Attacks, Boss = Boss }
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;

public sealed record BossAttack(string Name, float Telegraph, float Active, float Recovery, int Tier);

public static class BossTuning
{
    static readonly Dictionary<int, float> ReactionFloor = new() { [1] = 0.45f, [2] = 0.35f, [3] = 0.25f };

    public static IEnumerable<string> Validate(IEnumerable<BossAttack> attacks)
    {
        foreach (var a in attacks)
        {
            float floor = ReactionFloor.TryGetValue(a.Tier, out var f) ? f : 0.3f;
            if (a.Telegraph < floor) yield return $"{a.Name}: telegraph {a.Telegraph:F2}s < floor {floor:F2}s (tier {a.Tier})";
        }
    }

    // Expected fight length: HP over realistic DPS, plus time the boss is immune.
    public static float ExpectedFightSeconds(float hp, float realisticDps, float immuneFraction) =>
        hp / realisticDps / (1f - immuneFraction);
}

public sealed class BossPhases
{
    public float Hp = 1000; public int Phase = 1; public bool Transitioning;
    float _t; const float TransitionTime = 2f;
    public void Damage(float amount)
    {
        if (Transitioning) return;
        Hp -= amount;
        if (Phase == 1 && Hp <= 500) { Transitioning = true; _t = 0; }  // stop the attack AI here
    }
    public void Tick(float dt) { if (Transitioning && (_t += dt) >= TransitionTime) { Phase = 2; Transitioning = false; } }
}
```

### Generous hurtboxes, i-frames and readable hazards

**The tip:** Getting hit should never feel like the game's fault.

- **Player hitbox:** make the player's hurtbox slightly smaller than the sprite, and extend i-frames **2–3 frames after a dash ends** so a dodge never "almost" works.
- **Bullet hells:** harder difficulties can give a less generous player hitbox, with expert getting the "honest" one.
- **Readability:** contact damage must be extremely readable (wolves hit him when he felt safe). Particle-heavy flame hazards hide their hitbox. Spike colliders taller than the visible spikes, or a pixel-thin bounce hitbox, feel unfair. A landing shockwave bigger than its visual "feels stupid". Pixel-perfect hitboxes made many jam games too hard.
- **Coyote time:** infinite coyote time is fine to *give*, but don't build obstacles that *require* it.
- **Floor touches:** touching the floor during an otherwise successful jump shouldn't kill. Use a grace period, for example death only after about 2 s on the deadly floor.
- **Bullets outlive their shooter:** projectiles in flight should persist when the enemy that fired them dies.

**How to set it up:**

1. Draw hurtboxes in a debug overlay. Shrink the player's to about 70–80% of the visible body.
2. Make every hazard's visual cover its collider (never the reverse). Add a warning frame (a red ring) before flames or AoE.
3. Use a single i-frame timer that dash, hurt and parry all extend.

**Godot (GDScript):**

```gdscript
# player_defense.gd: i-frames that outlast the dash a little, plus a floor-death grace period.
extends CharacterBody2D
const IFRAME_TAIL := 3.0 / 60.0   # 3 frames after the dash ends
const LETHAL_FLOOR_GRACE := 2.0
var invuln_until := 0.0
var _on_lethal_floor_t := 0.0

func start_dash(duration: float) -> void:
	invuln_until = maxf(invuln_until, _now() + duration + IFRAME_TAIL)

func can_be_hit() -> bool:
	return _now() >= invuln_until

func _physics_process(delta: float) -> void:
	if is_on_floor() and _standing_on_lethal_floor():
		_on_lethal_floor_t += delta
		if _on_lethal_floor_t >= LETHAL_FLOOR_GRACE:
			die()
	else:
		_on_lethal_floor_t = 0.0

func _standing_on_lethal_floor() -> bool:
	for i in get_slide_collision_count():
		var c := get_slide_collision(i).get_collider()
		if c is Node and (c as Node).is_in_group("lethal_floor"):
			return true
	return false

func _now() -> float:
	return Time.get_ticks_msec() / 1000.0

func die() -> void:
	pass  # respawn logic
# Hurtbox: a child Area2D whose CollisionShape2D is ~75% of the sprite size, centred on the torso.
```

**Roblox (Luau):**

```lua
-- Server: i-frames tracked per character, with a tail after dash; hazards check before damaging.
local IFRAME_TAIL = 3 / 60
local invulnUntil = {} -- [Model] = os.clock() time

local Defense = {}
function Defense.startDash(char: Model, duration: number)
	invulnUntil[char] = math.max(invulnUntil[char] or 0, os.clock() + duration + IFRAME_TAIL)
end
function Defense.canBeHit(char: Model): boolean
	return os.clock() >= (invulnUntil[char] or 0)
end

-- Readable hazard: a smaller invisible hit part inside a bigger visible flame effect.
function Defense.makeFlameHazard(visual: BasePart)
	local hit = Instance.new("Part")
	hit.Size = visual.Size * 0.7 -- hitbox smaller than the visual, never bigger
	hit.CFrame = visual.CFrame; hit.Transparency = 1; hit.CanCollide = false; hit.Anchored = true
	hit.Parent = visual
	hit.Touched:Connect(function(other)
		local char = other:FindFirstAncestorOfClass("Model")
		local hum = char and char:FindFirstChildOfClass("Humanoid")
		if hum and Defense.canBeHit(char) then
			hum:TakeDamage(10)
			invulnUntil[char] = os.clock() + 1.0 -- hurt i-frames
		end
	end)
end
return Defense
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class Defense
{
    public const float IFrameTail = 3f / 60f, LethalFloorGrace = 2f, HurtIFrames = 1f;
    float _time, _invulnUntil, _onLethalFloor;
    public bool CanBeHit => _time >= _invulnUntil;

    public void StartDash(float duration) => _invulnUntil = MathF.Max(_invulnUntil, _time + duration + IFrameTail);

    // Returns true if the player should die this tick.
    public bool Tick(float dt, bool onLethalFloor)
    {
        _time += dt;
        _onLethalFloor = onLethalFloor ? _onLethalFloor + dt : 0f;
        return _onLethalFloor >= LethalFloorGrace;
    }

    public bool TryHit()
    {
        if (!CanBeHit) return false;
        _invulnUntil = _time + HurtIFrames;
        return true;
    }
}
// Hurtbox: use a capsule about 75% of the visual body. Hazards: collider extents must be <= visual extents.
```

### Checkpoints, restarts and runbacks

**The tip:**

- **Instant restart** is "a very good choice". Never make players watch a slow respawn.
- **Put a checkpoint right before every boss.** Having to replay level 1 to reach the boss "would have suffered a lot".
- **Add a couple more checkpoints in the hardest stretches.** Less skilled players benefit and speedrunners don't care, but a checkpoint before *every* obstacle trivialises the challenge.
- **Save persistent finds the moment they're seen.** Dying shouldn't erase a collected witness, or secret-ending hunters get ruined.
- **Runbacks:** Silksong's "too hard" complaints are often really about runbacks. A runback longer than the attempt, a fake bench, or "long runback into a gauntlet into a boss" is cheap artificial difficulty. The boss itself is the satisfying difficulty.
- **Limited checkpoint lives** were rage-inducing. If you keep them, give more (about 10 per checkpoint). Don't make players opt in to the checkpoint after death (a "hold R to use your checkpoint" prompt).
- **Roguelikes:** the whole run is the runback, so tune the boss accordingly.
- **Pace the hard part first:** a checkpoint after the hard section, then an easier "clutch" stretch to the exit, feels great.
- **Offer a "load at checkpoint" option** in games built around returning to a save point.

**How to set it up:**

1. Make restart one button and under 0.5 s (no respawn cutscene).
2. Split state in two: *run state* (resets on death) and *persistent state* (collectibles, unlocks, story flags), which commits immediately.
3. Measure each boss's runback time against its average attempt time. If the runback is longer, add a checkpoint or a shortcut.

**Godot (GDScript):**

```gdscript
# checkpoints.gd: autoload "Checkpoints". Persistent finds commit instantly; restart is instant.
extends Node
var respawn_point := Vector2.ZERO
var persistent := {}   # e.g. {"witness_3": true}, never reset by death

func set_checkpoint(pos: Vector2) -> void:
	respawn_point = pos

func collect(id: String) -> void:
	persistent[id] = true
	save_persistent()

func save_persistent() -> void:
	var f := FileAccess.open("user://persistent.json", FileAccess.WRITE)
	f.store_string(JSON.stringify(persistent))

func restart(player: Node2D) -> void:
	# No fade, no wait: reset run state and teleport.
	get_tree().call_group("resettable", "reset_run_state")
	player.global_position = respawn_point
	player.set("velocity", Vector2.ZERO)

func _unhandled_input(e: InputEvent) -> void:
	if e.is_action_pressed("restart"):
		var p := get_tree().get_first_node_in_group("player") as Node2D
		if p:
			restart(p)
# Collectibles: in _ready(), queue_free() if Checkpoints.persistent.has(id).
```

**Roblox (Luau):**

```lua
-- Server: checkpoint parts set a player's spawn; collectibles save to the profile immediately.
local CollectionService = game:GetService("CollectionService")
local Players = game:GetService("Players")
local spawnCF = {} -- [player] = CFrame
local found = {}   -- [player] = { [id] = true } (persist through your DataStore module)

for _, cp in CollectionService:GetTagged("Checkpoint") do
	cp.Touched:Connect(function(hit)
		local p = Players:GetPlayerFromCharacter(hit.Parent)
		if p then spawnCF[p] = cp.CFrame + Vector3.new(0, 3, 0) end
	end)
end

for _, item in CollectionService:GetTagged("Collectible") do
	item.Touched:Connect(function(hit)
		local p = Players:GetPlayerFromCharacter(hit.Parent)
		if not p then return end
		found[p] = found[p] or {}
		found[p][item.Name] = true -- commit now, not at the next checkpoint
		-- ProfileStore:Save(p) or mark dirty for autosave
	end)
end

Players.PlayerAdded:Connect(function(p)
	p.CharacterAdded:Connect(function(char)
		if spawnCF[p] then char:PivotTo(spawnCF[p]) end -- instant respawn at the checkpoint
	end)
end)
Players.RespawnTime = 0 -- instant restart
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Numerics;

public sealed class CheckpointSystem
{
    public Vector3 RespawnPoint;
    readonly HashSet<string> _persistent = new();
    readonly List<IResettable> _runState = new();
    public System.Action<IReadOnlyCollection<string>>? SavePersistent;   // write to disk

    public void Register(IResettable r) => _runState.Add(r);
    public void SetCheckpoint(Vector3 p) => RespawnPoint = p;
    public bool IsCollected(string id) => _persistent.Contains(id);

    public void Collect(string id) { if (_persistent.Add(id)) SavePersistent?.Invoke(_persistent); }

    public void Restart(ref Vector3 playerPos, ref Vector3 playerVel)
    {
        foreach (var r in _runState) r.ResetRunState();     // enemies, timers, breakables
        playerPos = RespawnPoint; playerVel = Vector3.Zero; // instant, no wait
    }
}
public interface IResettable { void ResetRunState(); }
```

### Difficulty without making players doubt themselves

**The tip:**

- **Ease players in.** A brutal wall at the start makes people bounce before they're engaged. He disagreed with viewers who praise games that "don't ease you in". Early game must give **wins**.
- **Designers are too good at their own games.** He can no-hit his own first boss, and a dev who has played hard mode 30 times isn't a new player. Test with others, including skilled players for genres you're weak at. Extreme difficulty isn't better design, and most jam games are too hard (making a jam game "toddler difficulty" so more people finish is sensible).
- **Players want the intended experience** without fearing they're on the wrong difficulty. So:
  - Start new players on the regular curve automatically, and offer hard mode on a second file. Never ask for difficulty before players have any buy-in.
  - Build choices into the level: an optional hard platforming route that skips a hard boss.
  - Use ascension-style unlocks: early runs on easier difficulty, with friendlier wave events.
  - Offer granular options (The Last of Us Part II's separate loot and enemy sliders).
  - Prefer a transparent assist mode (Celeste) over hidden dynamic difficulty, which he dislikes.
  - Keep accessibility options (motor impairment) distinct from difficulty, and make easier routes discoverable.
- **Silksong detail:** bosses deal 2 masks and regular enemies 1. Effective health is higher while exploring, so exploring isn't tense and risk-averse.

**How to set it up:**

1. Define difficulty as data (damage taken, enemy aggression, checkpoint density, hitbox generosity, event pool), not scattered `if hard:` checks.
2. Default new saves to "Normal". Unlock "Hard" after the first clear. Put assists in a clearly labelled Accessibility menu.
3. Split damage by context: exploration damage vs boss damage.

**Godot (GDScript):**

```gdscript
# difficulty_profile.gd: one Resource per difficulty; every system reads Game.difficulty.
class_name DifficultyProfile
extends Resource
@export var display_name := "Normal"
@export var damage_taken_mult := 1.0
@export var enemy_damage_explore := 1   # masks per hit from regular enemies
@export var enemy_damage_boss := 2
@export var hurtbox_scale := 0.75       # smaller = more generous
@export var enemy_attack_rate_mult := 1.0
@export var extra_checkpoints := false
@export var event_pool: Array[String] = ["friendly_wave", "normal_wave"]

# game.gd autoload (excerpt):
# var difficulty: DifficultyProfile = preload("res://difficulty/normal.tres")
# var unlocked_hard := false   # set true after the first clear; offered on a new file
# func damage_for(source_is_boss: bool) -> int:
# 	return difficulty.enemy_damage_boss if source_is_boss else difficulty.enemy_damage_explore
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Shared/Difficulty: data, not if-statements.
local Difficulty = {
	Normal = { damageTaken = 1.0, exploreDamage = 1, bossDamage = 2, hurtboxScale = 0.75, attackRate = 1.0,
		events = { "friendly_wave", "normal_wave" } },
	Hard = { damageTaken = 1.25, exploreDamage = 1, bossDamage = 2, hurtboxScale = 0.85, attackRate = 1.2,
		events = { "normal_wave", "elite_wave" } },
	-- Accessibility assists are separate toggles, not a "difficulty":
	Assists = { slowGameSpeed = false, extraIFrames = false, infiniteDash = false },
}
function Difficulty.damageFor(profile, isBoss: boolean): number
	return if isBoss then profile.bossDamage else profile.exploreDamage
end
return Difficulty
```

**C# (Relic Engine):**

```csharp
public sealed record DifficultyProfile(
    string Name, float DamageTakenMult, int ExploreDamage, int BossDamage,
    float HurtboxScale, float AttackRateMult, string[] EventPool)
{
    public static readonly DifficultyProfile Normal = new("Normal", 1f, 1, 2, 0.75f, 1f, new[] { "friendly_wave", "normal_wave" });
    public static readonly DifficultyProfile Hard = new("Hard", 1.25f, 1, 2, 0.85f, 1.2f, new[] { "normal_wave", "elite_wave" });
    public int DamageFor(bool isBoss) => isBoss ? BossDamage : ExploreDamage;
}

public sealed class Assists { public bool SlowGameSpeed, ExtraIFrames, InfiniteDash; }   // accessibility, kept separate

public sealed class SaveMeta
{
    public bool HasClearedOnce;
    public DifficultyProfile DefaultForNewFile() => DifficultyProfile.Normal;   // never ask before buy-in
    public bool CanChooseHard => HasClearedOnce;
}
```

### Tutorials that teach in context (and only once)

**The tip:**

- **Make the tutorial as invisible as possible.** "If your player realises they're in a tutorial, that's already a step in the wrong direction."
- **Teach through what's there, not text:**
  - An NPC saying "I need a coffee" taught pick up, combine (cup into machine) and use (drink) with no prompts.
  - A rising block taught dash chaining and diagonal dashing.
  - A mouse-click icon on screen taught potion throwing.
  - A control hint shown in context, the moment you start moving, beats pre-game text.
  - Making you recharge the panel again on retry reminds you how the boss fight works.
- **Text and prompts done right:**
  - Show a tutorial popup on the **first** pickup only.
  - If the player fails to damage a shielded boss for a while, show one sparse contextual hint.
  - Tiny tutorial text in a corner gets missed, so make it big.
  - Players skip lines they've read before, so new lines in a repeated tutorial get missed.
  - In crunch time, pause and fade in a modal popup ("Flying Tank 101") at the first moment it matters.
- **Get players into the game fast:**
  - Cut dialogue boxes between the tutorial and the first run.
  - Let players blow stuff up *before* the dialogue starts.
  - Choose the control scheme first so the tutorial matches it.
  - Make the first roguelite room drop one powerful weapon for an immediate dopamine hit.
- **Keep abilities alive:**
  - An ability shown once and never reinforced gets forgotten (the spin jump). Reinforce it, or put it on the button players naturally try (Shift).
  - Strip tutorial elements from later roguelike runs.
- **Ease into what's hard:** make the hardest-to-understand part the focus of the tutorial (movement, for one roguelike).
- **Build it late, or rebuild it:** the advice "build the tutorial last" has merit but lacks nuance. Once most of the game exists, consider redoing the tutorial with what you've learned.

**How to set it up:**

1. Keep one `TutorialHints` service with persistent "seen" flags.
2. Use three hint types: *first-time* (shown once), *stuck* (shown after N seconds without progress) and *context prompt* (shown until the action is performed).
3. Track it in playtests: if testers need chat or you to explain something, that's a missing hint or a level-design fix.

**Godot (GDScript):**

```gdscript
# tutorial_hints.gd: autoload. Persistent "seen" flags plus stuck-timers.
extends Node
signal show_hint(text: String)
var seen := {}
var _stuck := {}   # id -> {"t": float, "after": float, "text": String}

func first_time(id: String, text: String) -> void:
	if seen.has(id):
		return
	seen[id] = true
	show_hint.emit(text)

func start_stuck_timer(id: String, after_seconds: float, text: String) -> void:
	if seen.has(id):
		return
	_stuck[id] = {"t": 0.0, "after": after_seconds, "text": text}

func progress_made(id: String) -> void:
	_stuck.erase(id)   # e.g. call when the boss shield finally breaks

func _process(delta: float) -> void:
	for id in _stuck.keys():
		_stuck[id].t += delta
		if _stuck[id].t >= _stuck[id].after:
			first_time(id, _stuck[id].text)
			_stuck.erase(id)

# Usage:
# TutorialHints.first_time("berry_pickup", "Berries heal you during combat.")
# TutorialHints.start_stuck_timer("shield_boss", 25.0, "Shields only break with your charged blast.")
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Shared/TutorialHints (client). Seen flags should sync to the player's saved data.
local RunService = game:GetService("RunService")
local Hints = { seen = {}, stuck = {}, onShow = Instance.new("BindableEvent") }

function Hints.firstTime(id: string, text: string)
	if Hints.seen[id] then return end
	Hints.seen[id] = true
	Hints.onShow:Fire(text)
end

function Hints.startStuck(id: string, after: number, text: string)
	if Hints.seen[id] then return end
	Hints.stuck[id] = { t = 0, after = after, text = text }
end

function Hints.progress(id: string) Hints.stuck[id] = nil end

RunService.Heartbeat:Connect(function(dt)
	for id, s in Hints.stuck do
		s.t += dt
		if s.t >= s.after then Hints.firstTime(id, s.text); Hints.stuck[id] = nil end
	end
end)
return Hints
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class TutorialHints
{
    readonly HashSet<string> _seen = new();
    readonly Dictionary<string, (float t, float after, string text)> _stuck = new();
    public event Action<string>? ShowHint;
    public IReadOnlyCollection<string> Seen => _seen;            // persist with the save

    public void FirstTime(string id, string text) { if (_seen.Add(id)) ShowHint?.Invoke(text); }
    public void StartStuck(string id, float after, string text) { if (!_seen.Contains(id)) _stuck[id] = (0, after, text); }
    public void Progress(string id) => _stuck.Remove(id);

    public void Tick(float dt)
    {
        foreach (var id in new List<string>(_stuck.Keys))
        {
            var s = _stuck[id]; s.t += dt;
            if (s.t >= s.after) { _stuck.Remove(id); FirstTime(id, s.text); } else _stuck[id] = s;
        }
    }
}
```

### "It needs more polish": what that actually means

**The tip:** A dev was told his game "needs more polish" and didn't know what that meant, so Shovel made it concrete.

- **Shooting:** shooting had SFX and screen shake, but no muzzle flash, no impact hits and no recoil animation on the shooter's arm. Enemies that just vanish should explode, and colour-change-and-fall deaths need particles.
- **Projectiles:** they should burst with particles when they land, not shrink away, and blob enemies should explode into a pink mass.
- **Hits:** boss *and* player hits need a colour flash, shake and particles. A deep, distinct hurt SFX plus a visible change on the character can replace a health bar.
- **Celebrations:** celebrate rank-ups (points glow, turn into gems, fly into a bar that fills with a "boink", and the full bar explodes), boss defeats and level-ups. Add a battle-start stinger. Make damage numbers readable.
- **Juice amount:** "always juice more, people are too afraid". Hollow Knight's boss deaths fill the screen with particles, and so do Street Fighter's hits. Overdo it, then dial it back if it gets dizzy: lower the screen-shake amplitude or raise its frequency.
- **Sound:** there must be SFX for hit, get-hit *and* miss.
- **Small things:** juice the UI around tiny enemies (their marker glitches out and emits particles). Any button you give the player should be fun even when it isn't mission-critical (gardening shears that grow flowers). Small details like grass SFX matter.
- **Juice changes feel:** Lizard-Like (One Mistake) is his study case for new devs. Simple mechanics become great through character micro-rotation, grass particles only on grass tiles, and similar details. Juice doesn't only look better, "it literally makes it feel better to play."
- **Even polish:** keep polish consistent. A slow-typing, rough narrator text box stood out in an otherwise clean game.

**How to set it up:**

1. Make a feedback table: for each gameplay event (shoot, hit, kill, land, get hit, miss, level up, rank up), list the SFX, particles, shake, flash, hit-stop and UI tween.
2. Fire events from gameplay code, and let one `Feedback` system play the table. This is data-driven, so polish passes never touch gameplay code.
3. Fill every cell before calling a feature done. Then do a "turn it up to 11, dial back" pass.

**Godot (GDScript):**

```gdscript
# feedback.gd: autoload "Feedback". Data-driven juice per event.
extends Node
const TABLE := {
	"shoot": {"sfx": "res://sfx/shoot.wav", "particles": "res://vfx/muzzle_flash.tscn", "shake": 2.0, "hitstop": 0.0},
	"hit": {"sfx": "res://sfx/hit.wav", "particles": "res://vfx/impact.tscn", "shake": 4.0, "hitstop": 0.05, "flash": true},
	"kill": {"sfx": "res://sfx/pop.wav", "particles": "res://vfx/burst.tscn", "shake": 6.0, "hitstop": 0.08},
	"player_hurt": {"sfx": "res://sfx/hurt_deep.wav", "shake": 8.0, "hitstop": 0.1, "flash": true},
	"miss": {"sfx": "res://sfx/whiff.wav"},
}

func play(event: String, at: Vector2, target: CanvasItem = null) -> void:
	var row: Dictionary = TABLE.get(event, {})
	if row.has("sfx"):
		var p := AudioStreamPlayer2D.new()
		p.stream = load(row.sfx)
		p.pitch_scale = randf_range(0.92, 1.08)
		p.global_position = at
		add_child(p)
		p.play()
		p.finished.connect(p.queue_free)
	if row.has("particles"):
		var fx: Node2D = load(row.particles).instantiate()
		fx.global_position = at
		get_tree().current_scene.add_child(fx)
	if row.get("shake", 0.0) > 0.0:
		get_tree().call_group("camera", "add_trauma", row.shake)
	if row.get("hitstop", 0.0) > 0.0:
		_hitstop(row.hitstop)
	if row.get("flash", false) and target:
		var tw := create_tween()
		target.modulate = Color(3, 3, 3)
		tw.tween_property(target, "modulate", Color.WHITE, 0.12)

func _hitstop(seconds: float) -> void:
	Engine.time_scale = 0.05
	await get_tree().create_timer(seconds, true, false, true).timeout
	Engine.time_scale = 1.0
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Shared/Feedback (client): fire from client predictions or RemoteEvent echoes.
local TweenService = game:GetService("TweenService")
local Debris = game:GetService("Debris")
local Assets = game.ReplicatedStorage.FeedbackAssets
local TABLE = {
	shoot = { sfx = "Shoot", vfx = "MuzzleFlash", shake = 0.2 },
	hit = { sfx = "Hit", vfx = "Impact", shake = 0.4, flash = true },
	kill = { sfx = "Pop", vfx = "Burst", shake = 0.6 },
	playerHurt = { sfx = "HurtDeep", shake = 0.8, flash = true },
	miss = { sfx = "Whiff" },
}
local Feedback = { onShake = Instance.new("BindableEvent") } -- the camera script listens and adds trauma

function Feedback.play(event: string, at: Vector3, target: Model?)
	local row = TABLE[event]; if not row then return end
	local anchor = Instance.new("Attachment"); anchor.WorldPosition = at; anchor.Parent = workspace.Terrain
	Debris:AddItem(anchor, 3)
	if row.sfx then
		local s = Assets.Sounds[row.sfx]:Clone(); s.PlaybackSpeed = 0.92 + math.random() * 0.16
		s.Parent = anchor; s:Play()
	end
	if row.vfx then
		for _, e in Assets.VFX[row.vfx]:GetChildren() do
			local c = e:Clone(); c.Parent = anchor
			if c:IsA("ParticleEmitter") then c:Emit(c:GetAttribute("Burst") or 20) end
		end
	end
	if row.shake then Feedback.onShake:Fire(row.shake) end
	if row.flash and target then
		local h = Instance.new("Highlight"); h.FillColor = Color3.new(1, 1, 1); h.FillTransparency = 0; h.Parent = target
		TweenService:Create(h, TweenInfo.new(0.12), { FillTransparency = 1 }):Play()
		Debris:AddItem(h, 0.15)
	end
end
return Feedback
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed record FeedbackRow(string? Sfx = null, string? Vfx = null, float Shake = 0, float HitStop = 0, bool Flash = false);

public sealed class FeedbackSystem
{
    public readonly Dictionary<string, FeedbackRow> Table = new()
    {
        ["shoot"] = new("shoot", "muzzle_flash", 2),
        ["hit"] = new("hit", "impact", 4, 0.05f, true),
        ["kill"] = new("pop", "burst", 6, 0.08f),
        ["player_hurt"] = new("hurt_deep", null, 8, 0.1f, true),
        ["miss"] = new("whiff"),
    };
    // Hook these to your audio, VFX and camera systems.
    public Action<string, Vector3, float>? PlaySfx; public Action<string, Vector3>? SpawnVfx;
    public Action<float>? AddTrauma; public Action<object>? FlashTarget;
    public float TimeScale { get; private set; } = 1f;
    float _hitStopLeft; readonly Random _rng = new();

    public void Play(string evt, Vector3 at, object? target = null)
    {
        if (!Table.TryGetValue(evt, out var r)) return;
        if (r.Sfx != null) PlaySfx?.Invoke(r.Sfx, at, 0.92f + (float)_rng.NextDouble() * 0.16f);
        if (r.Vfx != null) SpawnVfx?.Invoke(r.Vfx, at);
        if (r.Shake > 0) AddTrauma?.Invoke(r.Shake);
        if (r.HitStop > 0) { _hitStopLeft = MathF.Max(_hitStopLeft, r.HitStop); TimeScale = 0.05f; }
        if (r.Flash && target != null) FlashTarget?.Invoke(target);
    }
    public void Tick(float realDt) { if (_hitStopLeft > 0 && (_hitStopLeft -= realDt) <= 0) TimeScale = 1f; }
}
```

### Camera and parallax mistakes he kept seeing

**The tip:**

- **Look ahead, not behind.** One game's camera trailed the player.
- **Don't use linear smoothing.** Moving a fixed distance per frame lets you outrun the camera and leaves it behind on falls. Scale the smoothing by distance, so it uses an exponential or proportional approach.
- **Push the camera ahead with speed.** Offset it in the facing direction, scaled by speed, and interpolate that offset so turnarounds don't whiplash.
- **Use camera zones** that lock onto the current fight.
- **Avoid abrupt camera changes,** and fix off-screen or lagging character framing.
- **Controller look speed:** an FPS needs a much faster default for controller than mouse, plus a setting.
- **Parallax rule:** background layers must move *less* than the player and foreground layers *more*. Mountains moving more than the player looks uncanny, and many YouTube tutorials give values that go the wrong way.
- **3D cameras are harder.** In Unity, Cinemachine solves a lot (it has shake built in). In Godot, Phantom Camera is the closest equivalent but less complete.

**How to set it up:**

1. Smooth with `pos = lerp(pos, target, 1 - exp(-k * dt))`, which is frame-rate independent and catches up faster when further away.
2. target = player + facing × clamp(speed / max\_speed) × look\_ahead\_distance, with the look-ahead offset itself lerped.
3. Parallax factor per layer: 0 < factor < 1 for background (0.2 far, 0.6 near), factor > 1 for foreground.

**Godot (GDScript):**

```gdscript
# follow_camera.gd: proportional smoothing + speed-scaled look-ahead. Group: "camera".
extends Camera2D
@export var target: CharacterBody2D
@export var smoothing := 6.0
@export var look_ahead := 80.0
@export var max_speed := 300.0
@export var look_ahead_smoothing := 3.0
var _offset_x := 0.0
var trauma := 0.0

func _physics_process(delta: float) -> void:
	if not target:
		return
	var speed_ratio := clampf(absf(target.velocity.x) / max_speed, 0.0, 1.0)
	var desired_offset := signf(target.velocity.x) * speed_ratio * look_ahead
	_offset_x = lerpf(_offset_x, desired_offset, 1.0 - exp(-look_ahead_smoothing * delta))
	var goal := target.global_position + Vector2(_offset_x, 0)
	global_position = global_position.lerp(goal, 1.0 - exp(-smoothing * delta))
	trauma = maxf(trauma - delta * 1.5, 0.0)
	offset = Vector2(randf_range(-1, 1), randf_range(-1, 1)) * trauma * trauma * 8.0

func add_trauma(amount: float) -> void:
	trauma = minf(trauma + amount * 0.1, 1.0)

# Parallax2D layers (Godot 4.3+): set scroll_scale. Background < 1 (e.g. 0.2 far, 0.6 near), foreground > 1 (e.g. 1.3).
```

**Roblox (Luau):**

```lua
-- LocalScript: side-view follow camera with proportional smoothing + speed look-ahead.
local RunService = game:GetService("RunService")
local cam = workspace.CurrentCamera
local player = game.Players.LocalPlayer
cam.CameraType = Enum.CameraType.Scriptable
local SMOOTH, LOOK_AHEAD, MAX_SPEED, LA_SMOOTH, DIST = 6, 10, 30, 3, 40
local offsetX, camPos = 0, nil

RunService:BindToRenderStep("SideCam", Enum.RenderPriority.Camera.Value, function(dt)
	local root = player.Character and player.Character:FindFirstChild("HumanoidRootPart")
	if not root then return end
	local vx = root.AssemblyLinearVelocity.X
	local desired = math.sign(vx) * math.clamp(math.abs(vx) / MAX_SPEED, 0, 1) * LOOK_AHEAD
	offsetX += (desired - offsetX) * (1 - math.exp(-LA_SMOOTH * dt))
	local goal = root.Position + Vector3.new(offsetX, 2, 0)
	camPos = camPos and camPos:Lerp(goal, 1 - math.exp(-SMOOTH * dt)) or goal
	cam.CFrame = CFrame.lookAt(camPos + Vector3.new(0, 0, DIST), camPos)
end)
-- Parallax in 3D comes free from depth; for 2D UI backdrops, move each layer by cameraDelta * factor (bg < 1, fg > 1).
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class FollowCamera
{
    public Vector3 Position; public float Smoothing = 6f, LookAhead = 3f, MaxSpeed = 10f, LookAheadSmoothing = 3f;
    float _offsetX;

    public void Tick(float dt, Vector3 targetPos, Vector3 targetVel)
    {
        float ratio = Math.Clamp(MathF.Abs(targetVel.X) / MaxSpeed, 0f, 1f);
        float desired = MathF.Sign(targetVel.X) * ratio * LookAhead;
        _offsetX += (desired - _offsetX) * (1f - MathF.Exp(-LookAheadSmoothing * dt));
        var goal = targetPos + new Vector3(_offsetX, 0, 0);
        Position = Vector3.Lerp(Position, goal, 1f - MathF.Exp(-Smoothing * dt));   // proportional, not linear
    }
}

public static class Parallax
{
    // factor < 1 = background (moves less than the camera), > 1 = foreground (moves more).
    public static Vector2 LayerOffset(Vector2 cameraPos, float factor) => cameraPos * (1f - factor);
}
```

### Movement feel: what numbers alone don't fix

**The tip:**

- **Iterate the controller in an empty room** with target dummies until moving, dashing and attacking feels good *before* adding enemies. Polish the core until you play with it absent-mindedly (he sprints and climbs while testing). A prototype needs enough juice to judge whether the core has legs (Fruit Ninja's prototype already had splats).
- **Footsteps must match speed,** with no foot slide. Otherwise the character feels slippery or too fast even at the right speed. Jumps and landings need squash and stretch plus landing particles.
- **Low-speed control:** in momentum games, slow movement that's hard to control makes mistakes compound (lose speed → harder control → more mistakes). Give leeway at low speed.
- **Fix early what changes level layout,** like the diagonal speed bug. Screen shake can wait.
- **Some features aren't worth it:** he no longer recommends slopes for beginners (they add little unless you're making Sonic), and rotating sprites on slopes looks bad to him.
- **Prototype many mechanics and keep only the best.** Isidora's Edge cut lots of abilities that didn't feel good enough, and he couldn't get a parry to feel right. Test whether a new ability (a "turn around") invalidates the core movement.
- **Before a playtest, fix what you already plan to change** (moving-platform jump momentum), so feedback isn't redundant.
- **Other details:**
  - A double jump that's silently consumed by falling feels bugged, and players blame the game.
  - A character "wants a dash" when the pace calls for one.
  - Merge the dash into the sprint animation and effects.
  - Add Space as jump alongside W.
  - Confine the mouse to the window.

**How to set it up:**

1. Keep a `test_room` scene with dummies, every hazard type and a stopwatch, and iterate there.
2. Drive the walk/run animation speed from the actual horizontal speed.
3. Normalise diagonal input. Add extra low-speed acceleration for momentum characters.

**Godot (GDScript):**

```gdscript
# movement_feel.gd (excerpt): normalised input, footstep-synced animation, low-speed control assist.
extends CharacterBody2D
const MAX_SPEED := 260.0
const ACCEL := 1400.0
const LOW_SPEED_ASSIST := 1.8      # extra accel below 40% speed so recovery is easy
const RUN_ANIM_SPEED_AT_MAX := 1.0 # the run cycle authored for MAX_SPEED
@onready var anim: AnimatedSprite2D = $AnimatedSprite2D

func _physics_process(delta: float) -> void:
	var input := Input.get_vector("left", "right", "up", "down")   # already normalised: no diagonal speed bug
	var target_x := input.x * MAX_SPEED
	var accel := ACCEL
	if absf(velocity.x) < MAX_SPEED * 0.4:
		accel *= LOW_SPEED_ASSIST
	velocity.x = move_toward(velocity.x, target_x, accel * delta)
	move_and_slide()
	_sync_animation()

func _sync_animation() -> void:
	var speed := absf(velocity.x)
	if speed < 5.0:
		anim.play("idle")
		anim.speed_scale = 1.0
	else:
		anim.play("run")
		anim.speed_scale = (speed / MAX_SPEED) * RUN_ANIM_SPEED_AT_MAX   # feet match the ground
```

**Roblox (Luau):**

```lua
-- LocalScript: sync the run animation speed to actual movement speed (no foot slide).
local char = game.Players.LocalPlayer.Character or game.Players.LocalPlayer.CharacterAdded:Wait()
local hum = char:WaitForChild("Humanoid")
local animator = hum:WaitForChild("Animator")
local runTrack = animator:LoadAnimation(script.RunAnimation) -- authored for WalkSpeed 16
local AUTHORED_SPEED = 16

hum.Running:Connect(function(speed)
	if speed > 0.5 then
		if not runTrack.IsPlaying then runTrack:Play(0.1) end
		runTrack:AdjustSpeed(speed / AUTHORED_SPEED)
	else
		runTrack:Stop(0.15)
	end
end)
-- Humanoid MoveDirection is already normalised; for custom controllers use dir.Unit when dir.Magnitude > 1.
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class MovementFeel
{
    public float MaxSpeed = 6f, Accel = 40f, LowSpeedAssist = 1.8f, RunCycleAuthoredSpeed = 6f;
    public Vector3 Velocity;

    public void Tick(float dt, Vector2 rawInput)
    {
        var input = rawInput.LengthSquared() > 1f ? Vector2.Normalize(rawInput) : rawInput;   // diagonal fix
        float accel = MathF.Abs(Velocity.X) < MaxSpeed * 0.4f ? Accel * LowSpeedAssist : Accel;
        Velocity.X = MoveToward(Velocity.X, input.X * MaxSpeed, accel * dt);
    }

    public float RunAnimationRate => MathF.Abs(Velocity.X) / RunCycleAuthoredSpeed;     // feed to the animator

    static float MoveToward(float a, float b, float d) => MathF.Abs(b - a) <= d ? b : a + MathF.Sign(b - a) * d;
}
```

### Playtesting and reading feedback like a pro

**The tip:**

- **Just watch.** One dev fixed hitboxes, deceleration and added quick restart just from watching him play, before any feedback was spoken. Watching people play reveals your assumptions.
- **Players can't name the problem.** They feel something is wrong but can't name the root cause, so finding it is your job. They also mostly suggest *content* (new enemies, bosses, attacks), the most common feedback type.
- **Questions bias answers.** Asking "how was the screen shake?" makes people notice it and report "too much". Decide what you want to learn (recent changes) before writing the survey.
- **Reach a visual minimum.** Playtesters can't see past greybox, so find the visual minimum fast and time-box visuals. Jams force this. Build playtest builds by gluing slices together (his movement playtest was slices of several stages; the combat test will be the same).
- **Polish what you already know about first,** so feedback is new. Expect roughly the response you plan for: he predicted 20–30 forms from his key list and got about that.
- **Don't hide behind the vision.** Don't use "it's against my vision" as a get-out-of-jail card. Take every note seriously, then find a way to reach your vision that's satisfying for that player. If a boss meant to take 10–15 attempts is called "annoying", shorten or remove the runback, or move it after the skill it needs is taught. Ignore feedback only after you've considered it (for example capsule advice that doesn't fit).
- **Build a frank team.** His wife told him "those lights aren't clear, add red", and his animator can tell him he's wrong. Know that people giving advice are often talking to themselves through you.
- **Study genres the same way.** Record yourself playing and talk through your thoughts.
- **Designers and players think differently.** Designers ask "what does the designer want me to do?" while players ask "how do I get out of this?" Make both questions have the same answer: always give an out, then extra tools allow creative solutions.
- **Specific is useful.** "Specific feedback is more useful", so give and ask for specifics.

**How to set it up:**

1. Each playtest build logs deaths per room, time per room, retries per boss and quits. Find the hotspots before reading comments.
2. Survey: 3–5 neutral questions about recent changes ("Describe the dash" rather than "Was the dash too fast?"), plus an open "what frustrated you?".
3. Sort feedback into *root-cause problems* (act on them) and *content suggestions* (log them for later).

**Godot (GDScript):**

```gdscript
# playtest_log.gd: autoload. Writes a CSV the tester can send back with their survey.
extends Node
var _file: FileAccess
var _room := "start"
var _room_t := 0.0

func _ready() -> void:
	_file = FileAccess.open("user://playtest_%d.csv" % int(Time.get_unix_time_from_system()), FileAccess.WRITE)
	_file.store_line("time,event,room,detail")

func _process(delta: float) -> void:
	_room_t += delta

func log_event(event: String, detail: String = "") -> void:
	_file.store_line("%.1f,%s,%s,%s" % [Time.get_ticks_msec() / 1000.0, event, _room, detail])
	_file.flush()

func enter_room(room: String) -> void:
	log_event("room_exit", "%.1fs" % _room_t)
	_room = room
	_room_t = 0.0
	log_event("room_enter")

# Call PlaytestLog.log_event("death", cause), ("boss_attempt", boss_id), ("quit") from gameplay.
```

**Roblox (Luau):**

```lua
-- Server: aggregate playtest events per place version (use AnalyticsService custom events in production).
local AnalyticsService = game:GetService("AnalyticsService")
local Log = {}
local counts = {} -- [room] = { deaths = n, time = s }

function Log.death(player: Player, room: string, cause: string)
	counts[room] = counts[room] or { deaths = 0, time = 0 }
	counts[room].deaths += 1
	pcall(function() AnalyticsService:LogCustomEvent(player, "Death", 1, { [Enum.AnalyticsCustomFieldKeys.CustomField01.Name] = room }) end)
	print(string.format("[playtest] death %s in %s (%s)", player.Name, room, cause))
end

function Log.hotspots(n: number)
	local list = {}
	for room, c in counts do table.insert(list, { room = room, deaths = c.deaths }) end
	table.sort(list, function(a, b) return a.deaths > b.deaths end)
	for i = 1, math.min(n, #list) do print(list[i].room, list[i].deaths) end
end
return Log
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed class PlaytestLog : IDisposable
{
    readonly StreamWriter _w; readonly Dictionary<string, int> _deaths = new();
    string _room = "start"; float _clock;
    public PlaytestLog(string dir) { _w = new StreamWriter(Path.Combine(dir, $"playtest_{DateTime.Now:yyyyMMdd_HHmmss}.csv")); _w.WriteLine("time,event,room,detail"); }

    public void Tick(float dt) => _clock += dt;
    public void Event(string evt, string detail = "") { _w.WriteLine($"{_clock:F1},{evt},{_room},{detail}"); _w.Flush(); }
    public void EnterRoom(string room) { Event("room_exit"); _room = room; Event("room_enter"); }
    public void Death(string cause) { _deaths[_room] = _deaths.GetValueOrDefault(_room) + 1; Event("death", cause); }
    public IEnumerable<(string room, int deaths)> Hotspots(int n) => _deaths.OrderByDescending(kv => kv.Value).Take(n).Select(kv => (kv.Key, kv.Value));
    public void Dispose() => _w.Dispose();
}
```

### Trailers, capsules and Steam pages (from his stream reviews)

**The tip:** (adds to the Steam section above)

- **Trailer framing:** the in-game look-ahead camera is good for gameplay but bad trailer framing. Centre the character and use **trailer-only camera moves**: zoom in, then out during a long fall, pans, forced framing (study Celeste's trailer).
- **Teach the viewer what to watch.** Viewers watch the player character, so a spirit or tether mechanic reads as "waiting, then teleporting". Add a shot that teaches viewers to watch the spirit (slow-mo, letterboxing).
- **Order and selling:**
  - Save speedrun tech for near the end, because early tech scares casual players.
  - Sell every pillar (platforming *and* incremental), and sell the character's likability.
  - Score the SFX last, after the visuals lock.
  - Make trailer-only flashy content (overpowered tiles or spells, or show them as legendary drops) that communicates how the game works.
  - Mention progression (new spells). Keep the action and juice up so viewers think "I want to play that". Avoid too much text.
  - You can't see your own trailer fresh, so reset to "what does a stranger learn?"
- **Steam page:**
  - The capsule must match the fantasy (you *are* the sword) and its name must be readable. Don't publish without capsule art.
  - Screenshots of distinct tilesets and characters signal lots of content.
  - The **description must say what the player does**, because pretty poetic prose isn't enough. Clarity of gameplay was his #1 note.
  - Put the page up early (he made his once the shorts got traction and wishes he'd done it sooner). Push for wishlists only once the game is presentable and sells its fantasy, and work toward that point before then.
- **Marketing:**
  - Chris Zukowski for deep dives. Next Fest is a big moment because of the active-wishlist multiplier.
  - You don't have to do social-media marketing, but do community building and the Steam page.
  - For horror, get it to horror YouTubers.
  - Being a helpful community member means people show up for your playtests.

**How to set it up:**

1. Add a trailer camera mode with scripted shots (zoom curve, pan, hold) triggered by markers in the level.
2. Edit order: hook (core fantasy in the first seconds) → each pillar → progression/variety → hardest tech → logo and call to action.
3. Steam description, first line: "You \[verb\] \[object\] to \[goal\]".

**Godot (GDScript):**

```gdscript
# trailer_shot.gd: Area2D marker; when the player enters (trailer mode only), the camera runs a scripted shot.
extends Area2D
@export var zoom_from := Vector2(2.5, 2.5)
@export var zoom_to := Vector2(1.0, 1.0)
@export var duration := 1.6
@export var centre_on_player := true

func _ready() -> void:
	body_entered.connect(_on_body_entered)

func _on_body_entered(body: Node) -> void:
	if not TrailerMode.enabled or not body.is_in_group("player"):
		return
	var cam := get_viewport().get_camera_2d()
	if centre_on_player and cam.has_method("set_look_ahead_enabled"):
		cam.set_look_ahead_enabled(false)   # centre the hero for the shot
	cam.zoom = zoom_from
	var tw := create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	tw.tween_property(cam, "zoom", zoom_to, duration)
	await tw.finished
	if cam.has_method("set_look_ahead_enabled"):
		cam.set_look_ahead_enabled(true)
```

**Roblox (Luau):**

```lua
-- LocalScript: trailer shot — zoom FOV from tight to wide while centred on the character (e.g. a long fall).
local TweenService = game:GetService("TweenService")
local RunService = game:GetService("RunService")
local cam = workspace.CurrentCamera
local function trailerFallShot(root: BasePart, duration: number)
	cam.CameraType = Enum.CameraType.Scriptable
	cam.FieldOfView = 25
	local conn = RunService.RenderStepped:Connect(function()
		cam.CFrame = CFrame.lookAt(root.Position + Vector3.new(0, 4, 30), root.Position) -- always centred
	end)
	local tw = TweenService:Create(cam, TweenInfo.new(duration, Enum.EasingStyle.Sine), { FieldOfView = 70 })
	tw:Play(); tw.Completed:Wait()
	conn:Disconnect()
	cam.CameraType = Enum.CameraType.Custom
end
return trailerFallShot
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class TrailerShot
{
    public float ZoomFrom = 2.5f, ZoomTo = 1f, Duration = 1.6f; public bool CentreOnPlayer = true;
    float _t = -1;
    public bool Active => _t >= 0 && _t < Duration;
    public void Start() => _t = 0;

    // Returns the zoom to apply this frame. While Active, the camera should ignore look-ahead and centre the player.
    public float Tick(float dt, float currentZoom)
    {
        if (_t < 0) return currentZoom;
        _t += dt;
        float k = Math.Clamp(_t / Duration, 0f, 1f);
        float eased = MathF.Sin(k * MathF.PI * 0.5f);                 // ease-out sine
        if (_t >= Duration) _t = -1;
        return ZoomFrom + (ZoomTo - ZoomFrom) * eased;
    }
}
```

### Roguelite, deck builder and arcade structure

**The tip:**

- **PvP vs PvE is a fundamental choice.** PvP balance (The Bazaar, which he worked on) constrains design, while PvE lets players build something broken, which is fun.
- **Build-testing bosses:** stages should build to a boss, then harder stages and a harder boss (Slay the Spire). Players want a challenge that tests their overpowered build.
- **Boss augments:** after each boss, offer a choice of boss-specific augments (+300% bullet trail, +100% multishot). These are run-defining but discovered in play rather than locked in the meta tree. Minor bosses give weaker augments.
- **Upgrade pacing:**
  - Make the first upgrade tiers very cheap so players buy 1–3 on their first shop visit, which teaches the system. Show the shop more often (every 3 stages, not 4).
  - Make the first weapon pickup powerful.
  - Mechanics that discourage buying upgrades clash with roguelike fun (getting a cool build).
  - "Roguelike" without a pick-1-of-3 doesn't feel like one.
- **Tension and release:** high-score games build tension forever. His "squeeze and release" short says to add release beats.
- **Card UI:**
  - Represent each bonus or modifier type as its own icon with a hover tooltip. More types (steam, gas or acid leaks) stacking means more decisions.
  - Show which card triggered each effect.
  - Study the board layout, hover effects, timers and keyword tooltips of popular card games (Yu-Gi-Oh, The Bazaar), and ask *why* they're laid out that way.
- **Arcade growth:** tie visible growth to score (the worm gets longer, its tail wiggles, the camera zooms out).
- **Loops:** after the last level, loop back to level 1 with higher difficulty (an NG+ loop as a mechanic).
- **Balance:** one "big box" choice dominating every other is a balance bug. Study Brotato for twin-stick weapons and upgrades.

**How to set it up:**

1. Make an augment pool per boss with tiers (minor/major), and offer 3 at random after the kill.
2. Price curve: tier-1 upgrades cost ≤ the average gold at the first shop. Later tiers ramp up.
3. Show every modifier as an icon in the HUD with a tooltip, and log its trigger source.

**Godot (GDScript):**

```gdscript
# augments.gd: boss-specific augment offers, minor/major tiers, pick 1 of 3.
extends Node
const POOL := {
	"trailer_boss": {
		"major": [{"id": "trail_300", "desc": "+300% bullet trail"}, {"id": "multishot_100", "desc": "+100% multishot"}],
		"minor": [{"id": "trail_50", "desc": "+50% bullet trail"}],
	},
}
var owned: Array[String] = []

func offer(boss_id: String, major: bool, count: int = 3) -> Array:
	var tier := "major" if major else "minor"
	var options: Array = POOL.get(boss_id, {}).get(tier, []).filter(_not_owned)
	options.shuffle()
	return options.slice(0, count)

func _not_owned(a: Dictionary) -> bool:
	return not owned.has(a.id)

func take(augment: Dictionary) -> void:
	owned.append(augment.id)

# Shop pricing: first tier is always affordable on the first visit.
static func price(tier: int, avg_gold_first_shop: int) -> int:
	return int(avg_gold_first_shop * 0.3 * pow(1.8, tier - 1))
```

**Roblox (Luau):**

```lua
-- ServerScript module: augment offers per boss; the server validates the pick.
local Augments = {
	POOL = {
		trailerBoss = {
			major = { { id = "trail_300", desc = "+300% bullet trail" }, { id = "multishot_100", desc = "+100% multishot" } },
			minor = { { id = "trail_50", desc = "+50% bullet trail" } },
		},
	},
	offers = {}, -- [player] = { id = true }
}
function Augments.offer(player: Player, bossId: string, major: boolean)
	local list = table.clone((Augments.POOL[bossId] or {})[if major then "major" else "minor"] or {})
	local rng = Random.new()
	for i = #list, 2, -1 do local j = rng:NextInteger(1, i); list[i], list[j] = list[j], list[i] end
	local picks, allowed = {}, {}
	for i = 1, math.min(3, #list) do table.insert(picks, list[i]); allowed[list[i].id] = true end
	Augments.offers[player] = allowed
	return picks -- send to the client UI
end
function Augments.choose(player: Player, id: string): boolean
	local allowed = Augments.offers[player]
	if not allowed or not allowed[id] then return false end -- reject spoofed picks
	Augments.offers[player] = nil
	return true
end
return Augments
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed record Augment(string Id, string Description, bool Major);

public sealed class AugmentOffers
{
    readonly Dictionary<string, List<Augment>> _pool = new();
    readonly HashSet<string> _owned = new(); readonly Random _rng = new();

    public void Add(string bossId, Augment a) { if (!_pool.TryGetValue(bossId, out var l)) _pool[bossId] = l = new(); l.Add(a); }

    public IReadOnlyList<Augment> Offer(string bossId, bool major, int count = 3) =>
        (_pool.TryGetValue(bossId, out var l) ? l : new())
            .Where(a => a.Major == major && !_owned.Contains(a.Id))
            .OrderBy(_ => _rng.Next()).Take(count).ToList();

    public void Take(Augment a) => _owned.Add(a.Id);

    public static int Price(int tier, int avgGoldFirstShop) => (int)(avgGoldFirstShop * 0.3 * Math.Pow(1.8, tier - 1));
}
```

### Level design rules: build your own guidelines (the Mega Man method)

**The tip:**

- **Write your own rules.** His go-to level design tip is to establish *your own* level design rules from the experience you want players to have, then follow them. To learn from another game, infer its guidelines: what did they want players to think and feel, and what rules got that across?
- **Mega Man's rule set:** introduce a mechanic several ways, **invert** it (a helpful lift platform now carries you into spikes), combine it with other mechanics, and build to a final test.
- **Squeeze the juice:** Celeste uses each mechanic many times until it's satisfied.
- **Introduce new things safely:** a new enemy appears alone in a non-threatening space first, then in combination with others, which feels fair.
- **Ask questions per room:** what emotion should players feel? What should they think about the story? Is there environmental storytelling? Is this a lead-in to another area or boss? Do blockout (mechanics) first, then storytelling passes.
- **Guide and pace:**
  - Breadcrumb with crystals, and make sure breadcrumbs don't point to the wrong place. Frame the goal before players move on.
  - Put the hard part first, behind a checkpoint, then an easier clutch stretch.
  - The best rooms let players use a fun movement trick *inside* a hard puzzle.
  - Room design that forces the only solution is "immaculate", and timing hazards should give players time to read them.
- **Fundamentals first:** don't paper over weak level design with extra features.
- **Which genres need it most:** platformers and competitive shooters (a flat-plane shooter suffers, though platform fighters can be flat). Survivor-likes, incrementals and Balatro-likes need little.

**How to set it up:**

1. Write a one-page "level rules" doc: intended feelings, mechanic introduction stages, max new things per room, checkpoint spacing.
2. Tag each room with the mechanics it uses and the stage (*intro / variation / invert / combine / test*).
3. Run a validator that flags a mechanic tested before it's introduced, or a room introducing two new things at once.

**Godot (GDScript):**

```gdscript
# level_rules_check.gd: EditorScript. Each room scene root has metadata "mechanics" = {"lift": "intro", ...}.
@tool
extends EditorScript
const ORDER := ["intro", "variation", "invert", "combine", "test"]
const ROOMS := ["res://rooms/r01.tscn", "res://rooms/r02.tscn", "res://rooms/r03.tscn"]

func _run() -> void:
	var stage_reached := {}
	for path in ROOMS:
		var root := (load(path) as PackedScene).instantiate()
		var mech: Dictionary = root.get_meta("mechanics", {})
		var intros := 0
		for m in mech:
			var stage: String = mech[m]
			var idx := ORDER.find(stage)
			var prev: int = stage_reached.get(m, -1)
			if idx > prev + 1:
				print("%s: '%s' jumps to %s before earlier stages" % [path, m, stage])
			if stage == "intro":
				intros += 1
			stage_reached[m] = maxi(prev, idx)
		if intros > 1:
			print("%s introduces %d new mechanics at once" % [path, intros])
		root.free()
	print("Level rules check done")
```

**Roblox (Luau):**

```lua
-- Studio command bar: rooms are Models in workspace.Rooms with a StringValue "Mechanics" like "lift=intro,spikes=combine".
local ORDER = { intro = 1, variation = 2, invert = 3, combine = 4, test = 5 }
local reached = {}
local rooms = workspace.Rooms:GetChildren()
table.sort(rooms, function(a, b) return a.Name < b.Name end)
for _, room in rooms do
	local tag = room:FindFirstChild("Mechanics")
	local intros = 0
	if tag then
		for mech, stage in string.gmatch(tag.Value, "(%w+)=(%w+)") do
			local idx, prev = ORDER[stage] or 0, reached[mech] or 0
			if idx > prev + 1 then warn(room.Name, mech, "skips to", stage) end
			if stage == "intro" then intros += 1 end
			reached[mech] = math.max(prev, idx)
		end
	end
	if intros > 1 then warn(room.Name, "introduces", intros, "mechanics at once") end
end
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;

public enum MechStage { Intro = 1, Variation, Invert, Combine, Test }
public sealed record RoomSpec(string Name, Dictionary<string, MechStage> Mechanics);

public static class LevelRules
{
    public static IEnumerable<string> Check(IEnumerable<RoomSpec> roomsInOrder)
    {
        var reached = new Dictionary<string, int>();
        foreach (var room in roomsInOrder)
        {
            int intros = 0;
            foreach (var (mech, stage) in room.Mechanics)
            {
                int idx = (int)stage, prev = reached.GetValueOrDefault(mech, 0);
                if (idx > prev + 1) yield return $"{room.Name}: '{mech}' skips to {stage}";
                if (stage == MechStage.Intro) intros++;
                reached[mech] = System.Math.Max(prev, idx);
            }
            if (intros > 1) yield return $"{room.Name}: introduces {intros} mechanics at once";
        }
    }
}
```

### Character design and sound design answers from chat

**The tip:** Two topics viewers asked about constantly.

- **Character design:**
  - Think in **silhouettes and shape language**: distinct readable silhouettes, sharp shapes for tough characters, round shapes for friendly ones (Chim, the trustworthy sidekick). Break the rules intentionally for contrast (a tough personality in round shapes).
  - "Character design is an art of subtraction": know when to pare back and when to go full detail.
  - His process: write the character's story, lore and what the design should evoke, *then* design. Personality is his hardest part, with style handled together with his artist.
  - Ideation: mash random things together. Fakemon exercises train character design.
  - A slide move needs a bigger silhouette change, plus particles that show the kick hitbox.
- **Sound:**
  - Good SFX come from **layering disparate sounds** (a sound designer on The Bazaar taught him a wolf attack isn't just a bark).
  - Study games with great SFX (Hornet's dash, Silksong's bell pogo) and break them into components. Record your own, even with a headset.
  - Silksong matches reverb and echo to each room. Short music loops and repetitive, loud SFX grate during exploration, so use longer loops and variation.
  - Music must conform to your other design decisions, and a great song can be wrong for the game. Silence can build tension when the theme fits: add a stinger as the fight starts, then go quiet.
  - He plans to run Isidora's sound mockups past professional sound designers he worked with.
  - One great sound can define a game (the rolling SFX in a jam game).

**How to set it up:**

1. Silhouette check: render each character as a flat black fill at gameplay size next to the others. You should be able to tell them apart instantly.
2. SFX layering: build each important sound from 2–4 layers (transient/click, body, tail/sweetener), each with its own random pitch and volume.
3. Add reverb zones per room type (cave, hall, outdoors).

**Godot (GDScript):**

```gdscript
# layered_sfx.gd: plays several layers at once with per-layer randomisation.
class_name LayeredSfx
extends Node2D
@export var layers: Array[AudioStream] = []      # e.g. click, body, tail
@export var pitch_jitter := 0.06
@export var volume_jitter_db := 2.0

func play() -> void:
	for s in layers:
		var p := AudioStreamPlayer2D.new()
		p.stream = s
		p.pitch_scale = 1.0 + randf_range(-pitch_jitter, pitch_jitter)
		p.volume_db = randf_range(-volume_jitter_db, 0.0)
		p.bus = "SFX"
		add_child(p)
		p.play()
		p.finished.connect(p.queue_free)

# Room reverb: an Area2D per room sets its bus effect. AudioServer bus "SFX" has an AudioEffectReverb at index 0.
static func set_room_reverb(room_size: float, wet: float) -> void:
	var bus := AudioServer.get_bus_index("SFX")
	var fx := AudioServer.get_bus_effect(bus, 0) as AudioEffectReverb
	if fx:
		fx.room_size = room_size
		fx.wet = wet

# Silhouette check: a CanvasItem shader on a debug duplicate of each sprite:
# shader_type canvas_item; void fragment() { COLOR = vec4(0.0, 0.0, 0.0, texture(TEXTURE, UV).a); }
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Shared/LayeredSfx: play 2-4 layers with jitter; per-room reverb via SoundService.AmbientReverb.
local SoundService = game:GetService("SoundService")
local Debris = game:GetService("Debris")
local LayeredSfx = {}

function LayeredSfx.play(layers: { Sound }, parent: Instance)
	for _, template in layers do
		local s = template:Clone()
		s.PlaybackSpeed = 1 + (math.random() - 0.5) * 0.12
		s.Volume = template.Volume * (0.8 + math.random() * 0.2)
		s.Parent = parent
		s:Play()
		Debris:AddItem(s, s.TimeLength / s.PlaybackSpeed + 0.1)
	end
end

function LayeredSfx.setRoom(kind: string)
	local map = { cave = Enum.ReverbType.Cave, hall = Enum.ReverbType.ConcertHall, outdoors = Enum.ReverbType.Plain }
	SoundService.AmbientReverb = map[kind] or Enum.ReverbType.NoReverb
end
return LayeredSfx
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed record SfxLayer(string ClipId, float BaseVolume);

public sealed class LayeredSfx
{
    readonly Random _rng = new();
    public Action<string, float, float>? Play;          // (clip, volume, pitch) -> your audio backend
    public float PitchJitter = 0.06f, VolumeJitter = 0.2f;

    public void Fire(IEnumerable<SfxLayer> layers)
    {
        foreach (var l in layers)
        {
            float pitch = 1f + ((float)_rng.NextDouble() * 2f - 1f) * PitchJitter;
            float vol = l.BaseVolume * (1f - (float)_rng.NextDouble() * VolumeJitter);
            Play?.Invoke(l.ClipId, vol, pitch);
        }
    }
}

public enum RoomAcoustics { Outdoors, Cave, Hall }
public static class Reverb
{
    public static (float roomSize, float wet) For(RoomAcoustics r) => r switch
    {
        RoomAcoustics.Cave => (0.8f, 0.45f), RoomAcoustics.Hall => (0.6f, 0.3f), _ => (0.1f, 0.05f),
    };
}
```

### Technical gotchas from community builds

**The tip:**

- **Bake expensive particles.** Fire particles killing cutscene frame rate can be baked: precompute them into a flipbook texture.
- **Warm up shaders in web builds.** Godot web builds freeze the first time a shader or particle spawns (shader compilation), so preload and warm them up.
- **Despawn projectiles.** Never despawning them is a classic beginner bug: hundreds pile up and the game becomes unplayable.
- **Projectiles persist when their shooter dies.**
- **Confine the mouse** to the window in mouse-aimed games.
- **Test builds before showing them,** because web builds can lag.
- **Godot for experienced programmers:** use composition, and "signal up, call down". Keep your own readability conventions consistent (he puts `class_name` on its own line after `extends`).
- **Version control:** community devs who finally adopted it agreed it's essential.
- **Engine updates:** be careful updating the engine mid-development.
- **Engine choice is context:** VR → Unity. Godot is fine for 3D production (his day-job studio uses it for a 3D game). If you're experienced in Unity with no reason to switch, stay. For multiplayer, Unity may be a little easier (his knowledge was dated).
- **2D vs 3D:** 3D physics "just makes sense", while 2D needs many physics decisions yourself. 3D adds modelling and performance costs, plus harder cameras and materials.

**How to set it up:**

1. Every projectile has a lifetime and despawns off-screen. Bullets are owned by a pool, not by the shooter.
2. On the loading screen, spawn each particle and shader material once, off-screen, for a frame.
3. Make "signal up, call down" a code-review rule.

**Godot (GDScript):**

```gdscript
# projectile.gd: lifetime + off-screen despawn. Parent bullets to a "Projectiles" node, not the shooter.
extends Area2D
@export var speed := 400.0
@export var lifetime := 4.0
var direction := Vector2.RIGHT

func _ready() -> void:
	get_tree().create_timer(lifetime).timeout.connect(queue_free)
	var notifier := VisibleOnScreenNotifier2D.new()
	add_child(notifier)
	notifier.screen_exited.connect(queue_free)

func _physics_process(delta: float) -> void:
	position += direction * speed * delta

# warmup.gd: run on the loading screen so web builds don't hitch on the first explosion.
static func warm_up(parent: Node, scenes: Array[PackedScene]) -> void:
	for s in scenes:
		var fx := s.instantiate()
		parent.add_child(fx)
		if fx is Node2D:
			(fx as Node2D).position = Vector2(-10000, -10000)
		if fx is GPUParticles2D:
			(fx as GPUParticles2D).emitting = true
		await parent.get_tree().process_frame
		fx.queue_free()
```

**Roblox (Luau):**

```lua
-- Server: projectiles owned by a folder, always cleaned up by lifetime.
local Debris = game:GetService("Debris")
local folder = workspace:FindFirstChild("Projectiles") or Instance.new("Folder", workspace)
folder.Name = "Projectiles"

local function fire(origin: Vector3, dir: Vector3, speed: number, lifetime: number)
	local p = Instance.new("Part")
	p.Size = Vector3.new(0.5, 0.5, 0.5); p.CanCollide = false; p.Anchored = false
	p.CFrame = CFrame.new(origin); p.AssemblyLinearVelocity = dir.Unit * speed
	p.Parent = folder -- NOT the shooter: the bullet survives if the enemy dies
	Debris:AddItem(p, lifetime) -- never leaks
	return p
end

-- Client: preload VFX/sounds before gameplay so the first use doesn't hitch.
-- game:GetService("ContentProvider"):PreloadAsync(game.ReplicatedStorage.FeedbackAssets:GetDescendants())
return fire
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Numerics;

public sealed class Projectile { public Vector3 Pos, Vel; public float Age, Lifetime = 4f; public bool Alive; }

public sealed class ProjectilePool
{
    readonly List<Projectile> _items = new();
    public Projectile Fire(Vector3 pos, Vector3 vel, float lifetime = 4f)
    {
        var p = _items.Find(x => !x.Alive) ?? Add();
        p.Pos = pos; p.Vel = vel; p.Age = 0; p.Lifetime = lifetime; p.Alive = true;
        return p;                                  // owned by the pool: survives the shooter's death
    }
    Projectile Add() { var p = new Projectile(); _items.Add(p); return p; }

    public void Tick(float dt, System.Func<Vector3, bool> isOnScreen)
    {
        foreach (var p in _items)
        {
            if (!p.Alive) continue;
            p.Pos += p.Vel * dt; p.Age += dt;
            if (p.Age >= p.Lifetime || !isOnScreen(p.Pos)) p.Alive = false;   // never accumulate
        }
    }
}
```

### Learning game dev: his advice to beginners in chat

**The tip:**

- **Learn the engine first.** Get comfortable with the engine itself: file system, folders, the editor.
- **Set learning objectives for every tutorial.** Afterwards, open a **fresh project** and rebuild it without guidance (press a button and the thing moves), then expand. His Discord has a 30-day Godot guide written like a syllabus: tutorials, questions to answer, and a project to build.
- **Getting out of tutorial hell:** pick something *you* want to make, and look things up only for that goal. Winging small projects trains you for big ones.
- **AI:** use it to find out what you did wrong, then do it yourself next time. Don't let it do the learning for you (at most, use it as a quiz master).
- **Where to start:**
  - Godot/GDScript for beginners (Brackeys' Godot intro). C++ devs pick up GDScript easily. Already know Scratch? Use it to practise art and design, or outgrow it into Godot.
  - Pong teaches physics and every engine system.
  - Make a small single-player game, then a small multiplayer game, then the big multiplayer one.
  - Don't make a Metroidvania first, because of the scope.
  - Use asset packs if art is holding you back (modify them if the licence allows). The "it's just a Unity game" stigma isn't worth worrying about.
- **Process:**
  - Keep a game design document as a *living* document. It's especially valuable for teams, to stay aligned on why the game is fun.
  - Set deadlines that are generous but real, and don't beat yourself up if you miss one.
  - Make a Mini Jam (every other week) a consistent milestone.
- **First jam:** you only fail if you learn nothing. Keep scope small, write a design doc, sleep and eat, and **kill your darlings** (scrap mechanics that aren't working, because submitting matters). "It's easier to make a fun game if you're having fun making it." Don't compare yourself to other entries.
- **Career:** for a job in the industry, Unreal (he watched Unity listings shrink). He has been a gameplay engineer, content engineer, technical designer (a designer who scripts) and game designer.
- **Teaching and videos:**
  - To teach design, learn teaching first. Pitch at a level beginners and intermediates both grasp, and keep it engine-agnostic (why his videos skip code).
  - "Everyone knows coyote time" isn't true for beginners.
  - Make the YouTube content you love, though devlog channels mostly attract devs, not players.
- **Mindset:** playing a wide variety of genres makes you a better designer. "Your best is enough" to feel good, not necessarily to hit a million copies, so keep improving. Don't take yourself too seriously (Mega Man 11): games are for having fun with your player.

**How to set it up:** Build Pong from scratch in your engine without a tutorial (the code below is a reference to check against afterwards, not to copy first). Then add one twist of your own.

**Godot (GDScript):**

```gdscript
# pong.gd: the whole game in one script on a Node2D. Shows input, movement, collision, scoring and UI.
extends Node2D
const W := 640.0
const H := 360.0
const PADDLE := Vector2(10, 60)
const BALL := 8.0
var left_y := H / 2
var right_y := H / 2
var ball := Vector2(W / 2, H / 2)
var vel := Vector2(220, 140)
var score := [0, 0]

func _process(delta: float) -> void:
	left_y = clampf(left_y + Input.get_axis("ui_up", "ui_down") * 300.0 * delta, PADDLE.y / 2, H - PADDLE.y / 2)
	right_y = move_toward(right_y, ball.y, 220.0 * delta)          # simple AI
	ball += vel * delta
	if ball.y < BALL or ball.y > H - BALL:
		vel.y = -vel.y
	if _hits(Vector2(20, left_y)) and vel.x < 0:
		vel.x = -vel.x * 1.05
	if _hits(Vector2(W - 20, right_y)) and vel.x > 0:
		vel.x = -vel.x * 1.05
	if ball.x < 0 or ball.x > W:
		score[0 if ball.x > W else 1] += 1
		ball = Vector2(W / 2, H / 2)
		vel = Vector2(220 * signf(vel.x), 140)
	queue_redraw()

func _hits(p: Vector2) -> bool:
	return absf(ball.x - p.x) < PADDLE.x / 2 + BALL and absf(ball.y - p.y) < PADDLE.y / 2 + BALL

func _draw() -> void:
	draw_rect(Rect2(Vector2(15, left_y - PADDLE.y / 2), PADDLE), Color.WHITE)
	draw_rect(Rect2(Vector2(W - 25, right_y - PADDLE.y / 2), PADDLE), Color.WHITE)
	draw_circle(ball, BALL, Color.WHITE)
	draw_string(ThemeDB.fallback_font, Vector2(W / 2 - 20, 30), "%d  %d" % [score[0], score[1]])
```

**Roblox (Luau):**

```lua
-- LocalScript in StarterPlayerScripts: Pong in a ScreenGui (teaches UI, input, RenderStepped, collision maths).
local UIS = game:GetService("UserInputService")
local RunService = game:GetService("RunService")
local gui = Instance.new("ScreenGui", game.Players.LocalPlayer:WaitForChild("PlayerGui"))
local field = Instance.new("Frame", gui); field.Size = UDim2.fromOffset(640, 360); field.Position = UDim2.new(0.5, -320, 0.5, -180)
field.BackgroundColor3 = Color3.new(0, 0, 0)
local function box(w, h) local f = Instance.new("Frame", field); f.Size = UDim2.fromOffset(w, h); f.AnchorPoint = Vector2.new(0.5, 0.5); f.BackgroundColor3 = Color3.new(1, 1, 1); return f end
local left, right, ballF = box(10, 60), box(10, 60), box(12, 12)
local ly, ry, ball, vel = 180, 180, Vector2.new(320, 180), Vector2.new(220, 140)

RunService.RenderStepped:Connect(function(dt)
	local dir = (UIS:IsKeyDown(Enum.KeyCode.S) and 1 or 0) - (UIS:IsKeyDown(Enum.KeyCode.W) and 1 or 0)
	ly = math.clamp(ly + dir * 300 * dt, 30, 330)
	ry += math.clamp(ball.Y - ry, -220 * dt, 220 * dt)
	ball += vel * dt
	if ball.Y < 6 or ball.Y > 354 then vel = Vector2.new(vel.X, -vel.Y) end
	if math.abs(ball.X - 20) < 11 and math.abs(ball.Y - ly) < 36 and vel.X < 0 then vel = Vector2.new(-vel.X * 1.05, vel.Y) end
	if math.abs(ball.X - 620) < 11 and math.abs(ball.Y - ry) < 36 and vel.X > 0 then vel = Vector2.new(-vel.X * 1.05, vel.Y) end
	if ball.X < 0 or ball.X > 640 then ball, vel = Vector2.new(320, 180), Vector2.new(220 * math.sign(vel.X), 140) end
	left.Position = UDim2.fromOffset(20, ly); right.Position = UDim2.fromOffset(620, ry); ballF.Position = UDim2.fromOffset(ball.X, ball.Y)
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class Pong
{
    public const float W = 640, H = 360, PaddleH = 60, PaddleW = 10, Ball = 8;
    public float LeftY = H / 2, RightY = H / 2; public Vector2 BallPos = new(W / 2, H / 2), Vel = new(220, 140);
    public int ScoreL, ScoreR;

    public void Tick(float dt, float inputAxis)
    {
        LeftY = Math.Clamp(LeftY + inputAxis * 300 * dt, PaddleH / 2, H - PaddleH / 2);
        RightY += Math.Clamp(BallPos.Y - RightY, -220 * dt, 220 * dt);     // AI
        BallPos += Vel * dt;
        if (BallPos.Y < Ball || BallPos.Y > H - Ball) Vel.Y = -Vel.Y;
        if (Hits(20, LeftY) && Vel.X < 0) Vel.X = -Vel.X * 1.05f;
        if (Hits(W - 20, RightY) && Vel.X > 0) Vel.X = -Vel.X * 1.05f;
        if (BallPos.X < 0 || BallPos.X > W)
        {
            if (BallPos.X > W) ScoreL++; else ScoreR++;
            BallPos = new(W / 2, H / 2); Vel = new(220 * MathF.Sign(Vel.X), 140);
        }
    }
    bool Hits(float x, float y) => MathF.Abs(BallPos.X - x) < PaddleW / 2 + Ball && MathF.Abs(BallPos.Y - y) < PaddleH / 2 + Ball;
    // Render: two rects + a circle + score text with your renderer.
}
```

### What playing Silksong taught him (design notes from 13 episodes)

**The tip:**

- **Contact damage:** bosses deal 2 masks and regular enemies 1, so exploring isn't tense or risk-averse while bosses stay dangerous.
- **Your kit shapes the bosses:**
  - Hollow Knight's i-frame spells (Shade Cloak, Descending Dark) close positional design space but open space for huge, hard-to-dodge late bosses. Silksong cut many i-frames, so it's more positional.
  - In-air healing is fun but forces every boss to answer it.
- **Telegraphs:**
  - Early bosses get long jump tells because the diagonal pogo is harder to abuse early. The tells shorten as your tools improve.
  - A fast reposition is fair when your pogo invited it.
  - Silksong's telegraphs are so clear some bosses got easy. Balance clear tells with fast, fluid motion.
- **The bosses themselves:**
  - The best bosses (Phantom, Lace 2, Seth) become a "delicate dance" once learned, and the moment a once-impossible boss "moves in slow motion" is mastery. They're so good players miss them ("I can't fight him anymore"), which drives replays. His artist 100%'d it and started a second run to fight the bosses again.
  - Many bosses felt a little too easy to him, and Bell Beast is easy but "served its purpose" as a beginner fight. Lace dying first try was disappointing, because a fun boss deserves to be grinded.
- **Runbacks and debuffs:** Bilewater's runback and fake bench are cheap difficulty, and he'd "rather die" than deal with the maggot debuff. He's considering a "what's the point of a runback?" video.
- **Fairness details:** a landing AoE bigger than its visual feels bad. A slashed enemy whose hitbox touched you first explodes on you, which feels like you hit it. Fleeing flying minions during short boss windows are smart AI but unfun. Abrupt camera changes are jarring.
- **Good design he flagged:** using an enemy to pull yourself up to a map. Optional mechanics so punishing you avoid them at all costs. Room-matched reverb and SFX. Fourth Chorus's animation.
- **Other games he'd mention:** Celeste's assist mode over hidden dynamic difficulty. Symphony of the Night's back-dash as the most satisfying speedrun movement. House of Ashes: choose the control scheme up front so the tutorial matches it, foreshadowing pictures hint at outcomes, QTE windows should be a touch more generous even on "challenging", and fix wonky cameras and janky input.

**How to set it up:** Write down what your player kit allows (healing anywhere? i-frame dodges? pogo?) and, for each boss, how it answers or exploits that. Scale tell length by when the player gets the tool that beats it.

**Godot (GDScript):**

```gdscript
# damage_rules.gd: context-scaled contact damage + telegraph scaling by player progression.
class_name DamageRules
extends RefCounted
const EXPLORE_DAMAGE := 1
const BOSS_DAMAGE := 2

static func contact_damage(source: Node) -> int:
	return BOSS_DAMAGE if source.is_in_group("boss") else EXPLORE_DAMAGE

# Shorter jump tells once the player has the tool that makes pogo-abuse easy.
static func jump_telegraph(base: float, player_has_down_pogo: bool) -> float:
	return base * (0.6 if player_has_down_pogo else 1.0)
```

**Roblox (Luau):**

```lua
local DamageRules = { EXPLORE = 1, BOSS = 2 }
function DamageRules.contact(source: Instance): number
	return if source:HasTag("Boss") then DamageRules.BOSS else DamageRules.EXPLORE
end
function DamageRules.jumpTelegraph(base: number, hasDownPogo: boolean): number
	return base * (if hasDownPogo then 0.6 else 1.0)
end
return DamageRules
```

**C# (Relic Engine):**

```csharp
public static class DamageRules
{
    public const int ExploreDamage = 1, BossDamage = 2;
    public static int Contact(bool sourceIsBoss) => sourceIsBoss ? BossDamage : ExploreDamage;
    public static float JumpTelegraph(float baseTell, bool playerHasDownPogo) => baseTell * (playerHasDownPogo ? 0.6f : 1f);
}
```

### Running community feedback streams and a game jam (host lessons)

**The tip:**

- **What Showcase Saturday / Feedback Friday is:** devs post a game in a Discord forum and he plays it live and gives feedback. The point is mostly feedback, plus some wishlists, and devs get to see chat react to their game.
- **How he picks games:** longest-waiting or time-sensitive ones first (an imminent release or jam), then a mix of genres and art styles so later devs still get fresh feedback. He re-balances the list between streams.
- **Stream practice:**
  - He mutes game audio during feedback sections, because of copyright claims on VODs.
  - He tests web builds beforehand.
  - He keeps the game's name on screen.
  - He re-plays updated games to check whether additions hurt or helped.
- **Jam host lesson:** saying he'd prioritise "high-karma" games created a perverse incentive to bulk-rate. Be specific about criteria (he also checks feedback quality). His wife curated lists behind the scenes, and running jam streams alone wouldn't have been possible.
- **Judging:** A Swift Journey won best newbie because it explored its idea most fully. "Small and juicy beats extra features" for jam scoring, so polish a single boss fully before adding more. Lock features and content with 2–3 days left for tutorials. Have gameplay playtestable around the halfway point.
- **Teams:** teams form from jams, a bonding experience where you find people with matching design philosophies. Get everyone into the same engine. He also has an idea for a Godot vs Unity team challenge series.

**How to set it up:** Make a submission form with these fields: build link, what feedback you want, deadline, and genre. Pick games with a weighted list (wait time × urgency), skipping the genre you just played.

**Godot (GDScript):**

```gdscript
# showcase_picker.gd: pick the next game: prioritise waiting time + urgency, avoid repeating the last genre.
extends Node
func pick(subs: Array, last_genre: String, today_unix: int) -> Dictionary:
	# sub: {"title": String, "genre": String, "submitted_unix": int, "deadline_unix": int (0 = none)}
	var best := {}
	var best_score := -1.0
	for s in subs:
		var days_waiting := (today_unix - int(s.submitted_unix)) / 86400.0
		var urgency := 0.0
		if int(s.deadline_unix) > 0:
			urgency = 10.0 / maxf(1.0, (int(s.deadline_unix) - today_unix) / 86400.0)
		var score := days_waiting + urgency
		if s.genre == last_genre:
			score *= 0.3
		if score > best_score:
			best_score = score
			best = s
	return best
```

**Roblox (Luau):**

```lua
local function pick(subs, lastGenre: string, now: number)
	local best, bestScore = nil, -1
	for _, s in subs do
		local waiting = (now - s.submitted) / 86400
		local urgency = if s.deadline then 10 / math.max(1, (s.deadline - now) / 86400) else 0
		local score = (waiting + urgency) * (if s.genre == lastGenre then 0.3 else 1)
		if score > bestScore then best, bestScore = s, score end
	end
	return best
end
return pick
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed record Submission(string Title, string Genre, DateTime Submitted, DateTime? Deadline);

public static class ShowcasePicker
{
    public static Submission? Pick(IEnumerable<Submission> subs, string lastGenre, DateTime now) =>
        subs.OrderByDescending(s =>
        {
            double waiting = (now - s.Submitted).TotalDays;
            double urgency = s.Deadline is DateTime d ? 10.0 / Math.Max(1.0, (d - now).TotalDays) : 0;
            return (waiting + urgency) * (s.Genre == lastGenre ? 0.3 : 1.0);
        }).FirstOrDefault();
}
```

### Narrative, horror and presentation notes (the rest of the stream feedback)

**The tip:**

- **Narrative:**
  - Name factions and characters so players can keep them straight. A twist should build on a connection players can make ("she's spying for X" is compelling, "she actually works for someone else entirely" isn't).
  - Stagger the reveals: let players get curious about a character before a dialogue dump, and give enough story up front to make them want to continue.
  - Story and mechanics together: the Hollow Knight boss stabs himself as he fights the infection, yet the fight is still a real challenge. Tell the story without removing the difficulty. A mirror boss that uses *your* charge mechanic is a great foundation.
  - If the game is about one villain, make them the final fight: thematically resonant *and* testing everything learned.
  - Don't take yourself too seriously. Comedy that uses "unpolished" asset jokes (explosion.png on a microwave) only lands when everything else is polished.
- **Horror:**
  - Clicking to breathe on rhythm while fleeing amps up the tension.
  - Not understanding a mechanic can serve horror, but clarity still matters.
  - Combine your two systems instead of shipping two games at once (anomaly spotting + FNAF pressure: the monster appears on a camera so you must leave to look). FNAF's cameras are a vehicle for control, not gameplay in themselves.
  - Give a desk tool for checking (a photo album of the rooms). Do sound design early.
  - Too dark? Offer a brightness setting or use stylistic darkness (a fog shader). A Game Boy-style camera shader hides weak art.
- **UI consistency:**
  - Buttons should grow on hover in a consistent direction; mixed directions "feel wrong".
  - Show whose turn it is.
  - Show a progress bar for click-and-hold, and tooltips for curses and modifiers.
  - Enemies firing while you're in a shop or menu is frustrating.
- **Presentation:**
  - A 3D final boss among 2D billboard sprites gives an imposing presence.
  - For a LittleBigPlanet look, use a 3D world with billboarded 2D sprites rather than isometric 2D.
  - Outline tangible platforms in pure black and background elements in coloured outlines, for readability.
  - Colour-code threats (red enemy projectiles).
  - Distinct visual styling per faction or mission location.
- **Genre formulas he liked:**
  - Undertale × Hollow Knight (spare bosses, multiple endings).
  - Mega Man-style bosses that sell their theme.
  - Beat-synced bosses (good bosses already feel like a rhythm dance).
  - A parry-duel game with bash fake-outs that deal no damage but bait you, with multi-enemy fights later.
  - An idle fish game whose core is many appealing fish designs.
- **Flow:** aim for "the most difficult yet achievable", unless you're making a cozy game, which is a different goal.

**How to set it up:** Add a hover-tween component that anchors growth to a chosen side, and a brightness/gamma setting in the options menu on day 1 (one slider, saved with the other settings).

**Godot (GDScript):**

```gdscript
# hover_grow.gd: attach to any Button; it always grows in the same direction.
extends Button
@export var grow := 1.08
@export var grow_from_left := true   # every menu button should use the same anchor

func _ready() -> void:
	pivot_offset = Vector2(0, size.y / 2) if grow_from_left else size / 2
	mouse_entered.connect(_tween_to.bind(grow))
	mouse_exited.connect(_tween_to.bind(1.0))
	focus_entered.connect(_tween_to.bind(grow))   # controller users too
	focus_exited.connect(_tween_to.bind(1.0))

func _tween_to(s: float) -> void:
	create_tween().tween_property(self, "scale", Vector2(s, s), 0.08)

# Brightness: a full-screen ColorRect with this shader on a CanvasLayer above the game.
# shader_type canvas_item; uniform float brightness = 1.0; uniform sampler2D screen : hint_screen_texture;
# void fragment() { COLOR = vec4(texture(screen, SCREEN_UV).rgb * brightness, 1.0); }
```

**Roblox (Luau):**

```lua
-- Client: consistent hover growth for all menu buttons + a brightness setting via ColorCorrection.
local TweenService = game:GetService("TweenService")
local Lighting = game:GetService("Lighting")
local function hoverGrow(button: GuiButton, grow: number)
	local scale = button:FindFirstChildOfClass("UIScale") or Instance.new("UIScale", button)
	button.AnchorPoint = Vector2.new(0, 0.5) -- same anchor for every button: grows to the right
	local function to(s) TweenService:Create(scale, TweenInfo.new(0.08), { Scale = s }):Play() end
	button.MouseEnter:Connect(function() to(grow) end)
	button.MouseLeave:Connect(function() to(1) end)
	button.SelectionGained:Connect(function() to(grow) end)
	button.SelectionLost:Connect(function() to(1) end)
end
local cc = Lighting:FindFirstChildOfClass("ColorCorrectionEffect") or Instance.new("ColorCorrectionEffect", Lighting)
local function setBrightness(v: number) cc.Brightness = math.clamp(v, -0.3, 0.3) end -- bind to an options slider
return { hoverGrow = hoverGrow, setBrightness = setBrightness }
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class HoverGrow
{
    public float Grow = 1.08f, Speed = 12f; public Vector2 Pivot = new(0f, 0.5f);   // same pivot for every menu button
    public float Scale { get; private set; } = 1f;
    public void Tick(float dt, bool hoveredOrFocused)
    {
        float target = hoveredOrFocused ? Grow : 1f;
        Scale += (target - Scale) * (1f - MathF.Exp(-Speed * dt));
    }
    // Draw: rect scaled by Scale around (rect.Position + rect.Size * Pivot).
}

public sealed class DisplaySettings
{
    public float Brightness { get; set; } = 1f;     // multiply the final colour in the post-process pass
    public Vector3 Apply(Vector3 rgb) => Vector3.Clamp(rgb * Brightness, Vector3.Zero, Vector3.One);
}
```

### More from the streams (second pass): enemy AI that's fun, not smart

**The tip:** A second scan of every stream turned up his views on enemy behaviour:

- **Smartest isn't best.** "The smartest possible enemy is obviously not the most fun type of enemy." Stealth guards should be **predictable**, so players can plan routes, yet lifelike. As the game gets harder, add *new behaviours that make them appear smarter* so players keep outsmarting them.
- **Competitive AI:** a weighted random choice among good options is unpredictable yet beatable. "Not every chess bot should be Stockfish", so offer different strengths and personalities.
- **Tracking:** a ranged enemy that polls the player's position every frame is perfectly accurate (often too good). Tracking on a timer, or with a delay, gives players a reaction gap.
- **Metroidvania enemies** need a **default action system** so they drive themselves from any state or approach direction. Isidora's old enemies were placed as obstacles for one-way traversal, and his refactor gives them goals and plans.
- **Bosses should react** to what the player does, not just cycle through a list. A boss with nothing for your abilities to hit gets monotonous, so add meaningful adds; useless adds (a pointless tower) don't help.
- **Bad enemies:** enemies whose best counter is to ignore them are questionable.
- **Small enemies can be cheap:** Team Cherry is economical with small enemies (a little guy that only hops), so don't spend a week on every minor hitter.
- **Pogo and other late additions:** add core moves *before* designing most enemies. Isidora's pogo came after many enemies, leaving design debt.

**How to set it up:**

1. Give each enemy a small set of actions, each with a utility score. Pick by weighted random among the top options, not always the best one.
2. Expose "skill" knobs: reaction delay, aim error and how greedy the choice is. Raise them per area or difficulty.
3. Always have a default action (patrol, return home, or idle-look) the AI falls back to from any state.

**Godot (GDScript):**

```gdscript
# enemy_brain.gd: weighted choice + reaction delay + default action. Child of an enemy CharacterBody2D.
extends Node
@export var reaction_delay := 0.35     # seconds behind the real player position (lower = smarter)
@export var greed := 0.5               # 0 = random among options, 1 = always the best
var _seen_positions: Array[Vector2] = []
var _seen_times: Array[float] = []

func remember_player(pos: Vector2) -> void:
	_seen_positions.append(pos)
	_seen_times.append(Time.get_ticks_msec() / 1000.0)
	while _seen_times.size() > 2 and _seen_times[1] < Time.get_ticks_msec() / 1000.0 - reaction_delay:
		_seen_positions.pop_front()
		_seen_times.pop_front()

func perceived_player() -> Vector2:
	return _seen_positions[0] if not _seen_positions.is_empty() else Vector2.INF

func choose(actions: Dictionary) -> String:
	# actions: {"slash": score, "shoot": score, ...}; scores <= 0 mean unavailable
	var names := actions.keys().filter(_is_available.bind(actions))
	if names.is_empty():
		return "default"   # patrol / return home / look around
	names.sort_custom(_by_score.bind(actions))
	var pick_from := maxi(1, int(round(names.size() * (1.0 - greed))))
	return names[randi() % pick_from]

func _is_available(n: String, actions: Dictionary) -> bool:
	return actions[n] > 0.0

func _by_score(a: String, b: String, actions: Dictionary) -> bool:
	return actions[a] > actions[b]
```

**Roblox (Luau):**

```lua
-- ServerScript module: enemy brain with a reaction delay and a weighted choice.
local Brain = {}
Brain.__index = Brain

function Brain.new(reactionDelay: number, greed: number)
	return setmetatable({ delay = reactionDelay, greed = greed, history = {} }, Brain)
end

function Brain:remember(pos: Vector3)
	local now = os.clock()
	table.insert(self.history, { pos = pos, t = now })
	while #self.history > 2 and self.history[2].t < now - self.delay do table.remove(self.history, 1) end
end

function Brain:perceived(): Vector3?
	return self.history[1] and self.history[1].pos
end

function Brain:choose(actions: { [string]: number }): string
	local names = {}
	for n, s in actions do if s > 0 then table.insert(names, n) end end
	if #names == 0 then return "default" end
	table.sort(names, function(a, b) return actions[a] > actions[b] end)
	local pickFrom = math.max(1, math.round(#names * (1 - self.greed)))
	return names[math.random(pickFrom)]
end
return Brain
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

public sealed class EnemyBrain
{
    public float ReactionDelay = 0.35f, Greed = 0.5f;
    readonly Queue<(Vector3 pos, float t)> _history = new(); readonly Random _rng = new(); float _now;

    public void Tick(float dt, Vector3 playerPos)
    {
        _now += dt; _history.Enqueue((playerPos, _now));
        while (_history.Count > 2 && _history.ElementAt(1).t < _now - ReactionDelay) _history.Dequeue();
    }
    public Vector3? Perceived => _history.Count > 0 ? _history.Peek().pos : null;

    public string Choose(IReadOnlyDictionary<string, float> actions)
    {
        var names = actions.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).ToList();
        if (names.Count == 0) return "default";
        int pickFrom = Math.Max(1, (int)MathF.Round(names.Count * (1f - Greed)));
        return names[_rng.Next(pickFrom)];
    }
}
```

### Power fantasy: let players get overpowered, and make upgrades you can see

**The tip:**

- **Power is fun.** Beginners fear making players too powerful, but power is fun: "just let the player be OP sometimes". If great synergies let a build steamroll to the boss, that feels amazing in a roguelike and makes players want to try other builds. Balance *later* content around overpowered players (a racing roguelike where you become a rocket ship). Competitive games are the exception.
- **Synergies must pay off visibly.** A "melt everything" fire laser that deals 2 damage per tick and doesn't set enemies on fire kills the dopamine. Lean into what players expect the upgrade to do.
- **Upgrades must be meaningful and visible:** a much bigger explosion, or explosions that shoot projectiles, rather than invisible stat bumps. Ability upgrades should also be cheaper so players buy more.
- **Let players choose upgrade packs.** Offer a choice of 3 themed packs (a musical-clown pack that unlocks juggling balls and speakers), and base future offers on previous picks. That gives agency, and lets you add more items without unfair rolls.
- **Consumables:** promise the uses back. The Estus Flask and Silksong's one bind of silk, refilled at every bench, mean players actually use their emergency heal. Breath of the Wild always puts new tools around the corner, so players don't hoard.
- **Give the fun button a target.** Breakables are "underrated design tech": popping them with your best attack is fun even with no enemies around.
- **The first boss sets expectations for every boss.** A trivial first boss says "bosses aren't fun here, refund". False Knight is the platonic ideal: big, imposing and challenging for newcomers, which primes players to see every later boss as intense.

**How to set it up:**

1. Make upgrade tiers multiplicative and visual (scale the VFX with the stat).
2. Offer packs: on level-up, show 3 packs weighted toward themes the player already owns.
3. Refill limited consumables at rest points, and say so on screen ("Restored at benches").

**Godot (GDScript):**

```gdscript
# upgrade_packs.gd: offer 3 packs, weighting themes the player already invested in.
extends Node
const PACKS := {
	"clown": ["juggling_balls", "speakers", "pie_launcher"],
	"fire": ["burning_laser", "ember_trail", "inferno_core"],
	"frost": ["ice_shards", "slow_field", "glacier_armor"],
	"storm": ["chain_lightning", "static_dash", "thunder_ring"],
}
var theme_counts := {}   # theme -> picks so far

func offer(count: int = 3) -> Array[String]:
	var pool: Array[String] = []
	for theme in PACKS:
		var weight := 1 + int(theme_counts.get(theme, 0)) * 2   # lean into existing builds
		for i in weight:
			pool.append(theme)
	var picks: Array[String] = []
	while picks.size() < count and not pool.is_empty():
		var t: String = pool[randi() % pool.size()]
		if not picks.has(t):
			picks.append(t)
		pool.assign(pool.filter(_not_equal.bind(t)))
	return picks

func _not_equal(x: String, t: String) -> bool:
	return x != t

func take(theme: String) -> void:
	theme_counts[theme] = int(theme_counts.get(theme, 0)) + 1

# Visible upgrades: scale the effect, not just the number.
static func explosion_scale(tier: int) -> float:
	return 1.0 + 0.6 * tier   # tier 3 explosion is 2.8x the size
```

**Roblox (Luau):**

```lua
-- Server: pack offers weighted by what the player already picked.
local PACKS = {
	clown = { "JugglingBalls", "Speakers", "PieLauncher" },
	fire = { "BurningLaser", "EmberTrail", "InfernoCore" },
	frost = { "IceShards", "SlowField", "GlacierArmor" },
	storm = { "ChainLightning", "StaticDash", "ThunderRing" },
}
local picks = {} -- [player] = { [theme] = n }

local function offer(player: Player, count: number): { string }
	local counts = picks[player] or {}
	local pool = {}
	for theme in PACKS do
		for _ = 1, 1 + (counts[theme] or 0) * 2 do table.insert(pool, theme) end
	end
	local chosen, seen = {}, {}
	while #chosen < count and #pool > 0 do
		local t = table.remove(pool, math.random(#pool))
		if not seen[t] then seen[t] = true; table.insert(chosen, t) end
	end
	return chosen
end

local function take(player: Player, theme: string)
	picks[player] = picks[player] or {}
	picks[player][theme] = (picks[player][theme] or 0) + 1
end
return { offer = offer, take = take, PACKS = PACKS }
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed class UpgradePacks
{
    public readonly Dictionary<string, string[]> Packs = new()
    {
        ["clown"] = new[] { "juggling_balls", "speakers", "pie_launcher" },
        ["fire"] = new[] { "burning_laser", "ember_trail", "inferno_core" },
        ["frost"] = new[] { "ice_shards", "slow_field", "glacier_armor" },
    };
    readonly Dictionary<string, int> _picks = new(); readonly Random _rng = new();

    public List<string> Offer(int count = 3)
    {
        var pool = Packs.Keys.SelectMany(t => Enumerable.Repeat(t, 1 + _picks.GetValueOrDefault(t) * 2)).ToList();
        var chosen = new List<string>();
        while (chosen.Count < count && pool.Count > 0)
        {
            var t = pool[_rng.Next(pool.Count)];
            chosen.Add(t); pool.RemoveAll(x => x == t);
        }
        return chosen;
    }
    public void Take(string theme) => _picks[theme] = _picks.GetValueOrDefault(theme) + 1;
    public static float ExplosionScale(int tier) => 1f + 0.6f * tier;   // visible, not just numeric
}
```

### Frustration psychology: blame, limits and when to be hard

**The tip:**

- **Give players an outlet for blame.** "Your players should be mad at themselves and not the game when they lose", but they also need an outlet. If it's entirely their fault, they get discouraged. If it's entirely the game's fault, "this game sucks". One answer: give a fair boss **one attack that's a little harder** than the rest, so players can vent ("that attack is so unfair") while the fight stays fair.
- **Validate players' feelings.** If a player didn't like something, explaining that they "played it wrong" doesn't matter.
- **The holy grail** is a challenge that *isn't* that difficult yet feels very rewarding. The worst sign is one that's hard to get through and still unsatisfying.
- **Push players to their limit, not past it.** Fun is being pushed right up to your limit. It stops being fun when it feels *impossible* for you, which is where much of the Silksong difficulty discourse came from.
- **Investment first, then the wall.** Fun, moderate early levels made him *want* to beat an impossible fourth level. Path of Pain works because it comes once the player's skill and stress tolerance are high (and it has checkpoints), so put hard content in the right place.
- **Rage design has to be the whole design.** A rage game works when everything supports it. A non-rage game that's rage-hard clashes and people quit. Jam players expect bad balance, so a brutal first boss makes them assume the whole game is too hard.
- **Punish in interesting ways.** In Lizard-Like (One Mistake), falling **cuts the music**. Re-climbing an area you already beat becomes tense, and the music returning when you get back is a reward.
- **Don't end a hard level with a trial-and-error jump** (short hop? long hop? how much momentum?). The final challenge must be one players know how to attempt.
- **Humour can be an assist.** Unique fall quips soften failure but grate on the ninth miss. Idea: after several misses at one spot, a gremlin mocks you and adds a platform with a baby's dummy on it.
- **Don't break your own rules unfairly.** Breaking expectations your mechanics set up (Silksong's fake bench) can feel unfair rather than clever.

**How to set it up:**

1. Track deaths per hazard. After N failures, offer a diegetic, optional assist (an extra platform, a hint line).
2. Fail-state feedback: change something atmospheric (music low-pass or cut) instead of only resetting.
3. Audit hard sections: is the *method* clear, so only *execution* is hard?

**Godot (GDScript):**

```gdscript
# struggle_helper.gd: after repeated deaths at one hazard, enable a cheeky optional assist; music cuts on falls.
extends Node
@export var deaths_before_assist := 6
@export var assist_platform: Node2D          # hidden by default, e.g. a platform with a baby's dummy on it
@export var quip_label: Label
var _deaths := {}

func on_player_died(hazard_id: String) -> void:
	_deaths[hazard_id] = int(_deaths.get(hazard_id, 0)) + 1
	if _deaths[hazard_id] == deaths_before_assist and assist_platform:
		assist_platform.show()
		assist_platform.process_mode = Node.PROCESS_MODE_INHERIT
		quip_label.text = "Wow, you're really struggling with that jump, huh? Here, little one."

# Music cut on a big fall (One Mistake style): fade the music bus down, restore when back at the high point.
func on_fell_from(height_lost: float) -> void:
	if height_lost > 300.0:
		var bus := AudioServer.get_bus_index("Music")
		create_tween().tween_method(_set_bus_db.bind(bus), 0.0, -40.0, 0.6)

func on_returned_to_peak() -> void:
	var bus := AudioServer.get_bus_index("Music")
	create_tween().tween_method(_set_bus_db.bind(bus), -40.0, 0.0, 1.2)

func _set_bus_db(db: float, bus: int) -> void:
	AudioServer.set_bus_volume_db(bus, db)
```

**Roblox (Luau):**

```lua
-- Client: count deaths per hazard; reveal an assist part; duck music on falls.
local TweenService = game:GetService("TweenService")
local SoundService = game:GetService("SoundService")
local deaths = {}
local DEATHS_BEFORE_ASSIST = 6

local function onDied(hazardId: string)
	deaths[hazardId] = (deaths[hazardId] or 0) + 1
	if deaths[hazardId] == DEATHS_BEFORE_ASSIST then
		local assist = workspace.Assists:FindFirstChild(hazardId)
		if assist then assist.Transparency = 0; assist.CanCollide = true end
		print("Wow, you're really struggling with that jump, huh?") -- show in your dialogue UI
	end
end

local function duckMusic(on: boolean)
	TweenService:Create(SoundService.Music, TweenInfo.new(on and 0.6 or 1.2), { Volume = on and 0 or 0.5 }):Play()
end
return { onDied = onDied, duckMusic = duckMusic }
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class StruggleHelper
{
    public int DeathsBeforeAssist = 6;
    readonly Dictionary<string, int> _deaths = new();
    public event Action<string>? AssistUnlocked;          // enable the extra platform + quip
    public event Action<bool>? MusicDuck;                 // true = cut, false = restore

    public void OnDied(string hazardId)
    {
        int n = _deaths.GetValueOrDefault(hazardId) + 1; _deaths[hazardId] = n;
        if (n == DeathsBeforeAssist) AssistUnlocked?.Invoke(hazardId);
    }
    public void OnFell(float heightLost) { if (heightLost > 10f) MusicDuck?.Invoke(true); }
    public void OnReturnedToPeak() => MusicDuck?.Invoke(false);
}
```

### Show the player what happened (feedback and communication)

**The tip:** Many second-pass notes were about telling players what just happened.

- **Celebrate progress:**
  - **Level-ups must be shown:** a screen where the max-HP number slams in and grows, attack goes up, and there's a choice (HP, attack or a new ability). Celebrate it like damage. A level-up that silently happens "doesn't feel like anything".
  - **Celebrate new best times** with visual noise. It feels good *and* reads clearly in trailers.
  - **Puzzle answers:** give explicit correct or incorrect feedback (a big check, or a big red X showing the process) so players learn the rule.
- **Show results and state:**
  - Show the **effectiveness of decisions** (damage numbers or unit stats) so players don't play "on vibes". Damage and heal numbers improve combat feedback.
  - Show **when the player can act:** slow card tweens with no "effects resolving" indicator feel unresponsive.
- **Don't mislead:**
  - **Don't reuse SFX across meanings.** The ammo pickup sounding like a reload made him think he'd reloaded. Players read state from sound.
  - The UI shouldn't look like part of the level (a tether-count display read as level geometry).
  - A kick animation that does nothing makes players think they missed something. Remove it or give it a purpose.
  - **Hide implementation details.** Clones "asleep by default" for code convenience make no sense to the player, so wake them instantly.
- **Practical touches:**
  - Tell players whether an endless mode has an ending. Always allow skipping dialogue.
  - Provide separate music and SFX sliders, and randomise jump SFX.
  - Firefox web builds may need a click before music plays (autoplay rules).

**How to set it up:**

1. Make a level-up sequence: pause, show a panel, count up each changed stat with a tween and an SFX tick, then offer a choice.
2. Show an input-lock indicator (dim the board and show a wait icon) whenever the player can't act.
3. Run a sound audit: list every SFX and its meaning. No sound may mean two things.

**Godot (GDScript):**

```gdscript
# level_up_panel.gd: counts stats up with tweens so the player SEES the level-up.
extends Control
@onready var hp_label: Label = $HP
@onready var atk_label: Label = $ATK
@onready var tick: AudioStreamPlayer = $Tick
signal finished

func show_level_up(old_hp: int, new_hp: int, old_atk: int, new_atk: int) -> void:
	show()
	get_tree().paused = true
	process_mode = Node.PROCESS_MODE_ALWAYS
	await _count(hp_label, "MAX HP", old_hp, new_hp)
	await _count(atk_label, "ATTACK", old_atk, new_atk)
	finished.emit()   # then show the upgrade choice

func _count(label: Label, stat_name: String, from: int, to: int) -> void:
	label.text = "%s %d" % [stat_name, from]
	var tw := create_tween().set_pause_mode(Tween.TWEEN_PAUSE_PROCESS)
	tw.tween_method(_set_value.bind(label, stat_name), from, to, 0.6)
	tw.tween_property(label, "scale", Vector2(1.4, 1.4), 0.08)
	tw.tween_property(label, "scale", Vector2.ONE, 0.12)
	await tw.finished

func _set_value(v: int, label: Label, stat_name: String) -> void:
	if label.text != "%s %d" % [stat_name, v]:
		label.text = "%s %d" % [stat_name, v]
		tick.play()
```

**Roblox (Luau):**

```lua
-- LocalScript: level-up panel that counts stats up.
local TweenService = game:GetService("TweenService")
local function countUp(label: TextLabel, name: string, from: number, to: number, tickSound: Sound)
	local value = Instance.new("NumberValue"); value.Value = from
	local last = from
	value.Changed:Connect(function(v)
		local n = math.floor(v)
		if n ~= last then last = n; label.Text = string.format("%s %d", name, n); tickSound:Play() end
	end)
	local tw = TweenService:Create(value, TweenInfo.new(0.6), { Value = to })
	tw:Play(); tw.Completed:Wait()
	local pop = Instance.new("UIScale", label)
	TweenService:Create(pop, TweenInfo.new(0.08), { Scale = 1.4 }):Play(); task.wait(0.08)
	TweenService:Create(pop, TweenInfo.new(0.12), { Scale = 1 }):Play()
	value:Destroy()
end
return countUp
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class StatCountUp
{
    readonly Queue<(string name, int from, int to)> _queue = new();
    (string name, int from, int to)? _cur; float _t; int _shown;
    public float Duration = 0.6f;
    public event Action<string, int>? Display;     // update the label
    public event Action? TickSfx;                  // play a tick SFX per number
    public event Action? Done;                     // then show the upgrade choice

    public void Show(params (string name, int from, int to)[] stats) { foreach (var s in stats) _queue.Enqueue(s); }

    public void Tick(float unscaledDt)
    {
        if (_cur == null) { if (_queue.Count == 0) return; _cur = _queue.Dequeue(); _t = 0; _shown = _cur.Value.from; }
        var c = _cur.Value; _t += unscaledDt;
        int v = (int)MathF.Round(c.from + (c.to - c.from) * Math.Clamp(_t / Duration, 0f, 1f));
        if (v != _shown) { _shown = v; Display?.Invoke(c.name, v); TickSfx?.Invoke(); }
        if (_t >= Duration) { _cur = null; if (_queue.Count == 0) Done?.Invoke(); }
    }
}
```

### Responsive controls: buffers, cancels and animation priorities

**The tip:** From his Isidora playtest results and community reviews.

- **What his playtest found:** attack **input buffers** weren't generous enough (it felt unresponsive), and you couldn't cancel a horizontal attack into a pogo (you should be able to). He also refuses to build combat on hits he isn't happy with, so he worked on smoother attacks, animation cancelling, input buffering and hit VFX.
- **Make the dash actionable near the end of an attack animation,** not only after it finishes. Otherwise players press it a frame early, nothing happens, and they start mashing. You keep the "can't interrupt your own attack" rule.
- **Combos:** a combo where slash 1 must fully finish (with long windup and cooldown) feels sluggish and has weak impact. A short-range three-hit combo that bosses always punish needs bosses with weave-then-punish windows.
- **Parries:**
  - A parry that answers any attack means enemies can't threaten space, which makes level and boss design hard.
  - Conditional parries (some attacks unparryable) frustrate unless it's very clear which is which (Nine Sols' red attacks).
  - Souls parries work partly *because* they're hard, so they don't centralise the game.
  - A parry that's too strong means skilled players are never in danger.
- **Animation priorities:** the player character deserves the best animation (walk cycle, attacks), because players forgive a wonky boss animation, not the hero's. Where the player spends most of their time, polish most: a jump-heavy game needs a *distinct* double-jump animation.
- **Running vs standing attacks:** he uses cancellation windows (the standing attack can't be cancelled for a set time) and calls it imperfect. His controller also stitches leg animations for whichever movement state you're in.

**How to set it up:**

1. Buffer every action for about 0.12–0.15 s. When the current action reaches its cancel frame, consume the buffer.
2. Give each attack animation a `cancel_from` time for dash, jump and pogo, earlier than the animation's end.
3. List the hero's animations and make sure the most-used one has the most polish.

**Godot (GDScript):**

```gdscript
# action_buffer.gd: buffered inputs + per-attack cancel windows.
extends Node
const BUFFER_TIME := 0.14
var _buffered := {}      # action -> time pressed
var attack_t := -1.0     # time since the current attack started (-1 = not attacking)
# cancel_from: when each follow-up becomes allowed during the attack
var cancel_from := {"dash": 0.22, "pogo": 0.10, "jump": 0.25}

func _unhandled_input(e: InputEvent) -> void:
	for a in ["dash", "pogo", "jump", "attack"]:
		if e.is_action_pressed(a):
			_buffered[a] = Time.get_ticks_msec() / 1000.0

func consume(action: String) -> bool:
	var now := Time.get_ticks_msec() / 1000.0
	if not _buffered.has(action) or now - float(_buffered[action]) > BUFFER_TIME:
		return false
	if attack_t >= 0.0 and attack_t < float(cancel_from.get(action, INF)):
		return false            # still locked; the buffer survives until it expires
	_buffered.erase(action)
	return true

func _process(delta: float) -> void:
	if attack_t >= 0.0:
		attack_t += delta
```

**Roblox (Luau):**

```lua
-- LocalScript module: action buffer with cancel windows.
local UIS = game:GetService("UserInputService")
local BUFFER = 0.14
local CANCEL_FROM = { Dash = 0.22, Pogo = 0.10, Jump = 0.25 }
local KEYS = { [Enum.KeyCode.LeftShift] = "Dash", [Enum.KeyCode.S] = "Pogo", [Enum.KeyCode.Space] = "Jump" }
local buffered, attackStart = {}, nil

UIS.InputBegan:Connect(function(i, gp)
	if gp then return end
	local a = KEYS[i.KeyCode]; if a then buffered[a] = os.clock() end
end)

local Buffer = {}
function Buffer.startAttack() attackStart = os.clock() end
function Buffer.endAttack() attackStart = nil end
function Buffer.consume(action: string): boolean
	local t = buffered[action]
	if not t or os.clock() - t > BUFFER then return false end
	if attackStart and os.clock() - attackStart < (CANCEL_FROM[action] or math.huge) then return false end
	buffered[action] = nil
	return true
end
return Buffer
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;

public sealed class ActionBuffer
{
    public float BufferTime = 0.14f;
    public readonly Dictionary<string, float> CancelFrom = new() { ["dash"] = 0.22f, ["pogo"] = 0.10f, ["jump"] = 0.25f };
    readonly Dictionary<string, float> _pressed = new();
    float _now, _attackStart = -1;

    public void Tick(float dt) => _now += dt;
    public void Press(string action) => _pressed[action] = _now;
    public void StartAttack() => _attackStart = _now;
    public void EndAttack() => _attackStart = -1;

    public bool Consume(string action)
    {
        if (!_pressed.TryGetValue(action, out var t) || _now - t > BufferTime) return false;
        if (_attackStart >= 0 && _now - _attackStart < CancelFrom.GetValueOrDefault(action, float.MaxValue)) return false;
        _pressed.Remove(action); return true;
    }
}
```

### Production habits he mentioned on stream

**The tip:**

- **Feature cutoff:** the professional practice of a date after which no new features are added, only polish, playtesting, bug fixing and small level tweaks. Do it in jams too, because late features ship untested bugs.
- **Jam prototype → full game:** *don't* redo art or UI yet. Prototype extended gameplay and test whether it sustains "run after run after run". Only then go full steam on art, UI and music. Let the game evolve: build what you need to test, make the UI work once it's fun, then polish it.
- **Polish movement early, but don't start by polishing.** Platforming, level layouts and jump distances are tuned to the movement, so polish it early (though not locked), or later changes break everything. Don't start the whole game by polishing it, though polishing a whole jam game (doing the "final 10%") is valuable practice.
- **Design thinking:**
  - "Game design is mostly about understanding people": setting expectations and guiding behaviour.
  - "Hell yeah, that sounds fun, let's add it" *is* informed design, as long as you then test whether it's fun.
  - Good or bad design is decided by what you want the player to feel. Horror decisions would be terrible in Animal Crossing.
- **Audience and scope:**
  - Find your **core audience** (his is Hollow Knight fans). It guides both design and marketing, and the game should do the marketing's heavy lifting when shown to the right people. Don't over-target streamers ("fun with chat") or solo players think it isn't for them.
  - A short fun game beats a long boring one, so he feels no pressure to make it long. "A few bosses" for a first game means 2–3, not 12.
- **Feedback:**
  - Ask testers for their favourite and least favourite sections or rooms, and write questions that confirm or challenge your intent. Did they feel what you wanted? If not, why not?
  - Weigh criticism by whether genre fans echo it. If fans of the genre consistently say a mechanic removes what they love, re-evaluate even if it works as intended.
  - Triage feedback: act on what you can now and file the rest. Teachers shouldn't overwhelm learners ("don't dump all of calculus").
- **Studying a game:** he plans to list every Silksong check, where it is and what blocks it, to learn its map and secret placement.
- **Technical:** test on **lower-end PCs**, because a strong dev machine hides optimisation problems. Code-quality notes he'd give: when to use AnimationPlayer vs AnimatedSprite, structured tween usage, file structure, no magic constants (a bare 0.3).
- **Wellbeing:**
  - When overwhelmed (opening the animation file and seeing all the remaining work), set today's goal ("just the idle") and ignore the rest.
  - Rest without guilt, because guilty breaks don't recharge you. Stop when you run out of steam late at night.
  - Everyone hides their struggles, so don't compare your level 1 to others' highlight reels.
- **Money and sound:**
  - Set **regional pricing** on Steam (US$15 is a lot in Brazil).
  - Rev share is an alternative way to pay collaborators.
  - Sound done well takes time. Ideally hire a composer who also does sound design (the Christopher Larkin model).

**How to set it up:** Put the feature cutoff date in code. New feature flags added after it fail the build unless explicitly approved.

**Godot (GDScript):**

```gdscript
# feature_freeze.gd: EditorScript or CI check. features.json: {"cutoff": "2026-12-01", "features": [{"id": "grapple", "added": "2026-11-20"}]}
@tool
extends EditorScript
func _run() -> void:
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://features.json"))
	var cutoff: String = data.cutoff
	var late := []
	for f in data.features:
		if String(f.added) > cutoff and not f.get("approved_after_cutoff", false):
			late.append(f.id)
	if late.is_empty():
		print("Feature freeze OK (cutoff %s)" % cutoff)
	else:
		push_error("Features added after cutoff %s: %s (polish, bugs and playtests only!)" % [cutoff, ", ".join(late)])
```

**Roblox (Luau):**

```lua
-- Studio command bar: features registry kept as a ModuleScript (ReplicatedStorage.Features).
local Features = require(game.ReplicatedStorage.Features) -- { cutoff = "2026-12-01", list = { { id = "grapple", added = "2026-11-20" } } }
local late = {}
for _, f in Features.list do
	if f.added > Features.cutoff and not f.approvedAfterCutoff then table.insert(late, f.id) end
end
if #late > 0 then warn("Added after feature cutoff:", table.concat(late, ", ")) else print("Feature freeze OK") end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

public sealed record FeatureEntry(string Id, DateOnly Added, bool ApprovedAfterCutoff = false);

public static class FeatureFreeze
{
    // Call from a unit test or build step; fail the build if anything new sneaks in after the cutoff.
    public static IReadOnlyList<string> Violations(DateOnly cutoff, IEnumerable<FeatureEntry> features) =>
        features.Where(f => f.Added > cutoff && !f.ApprovedAfterCutoff).Select(f => f.Id).ToList();
}
```

### Level and puzzle notes from the second pass

**The tip:**

- **Room intent:** for every room, ask what the player should **feel, think and do**. Build difficulty options into rooms (an easy route vs a hard route with a reward, even just saving time). **Early-game levels stay simple**, because the expectation there is *learning*. Judge a level in the context of the whole game: with complex combat, unlocks and minigames, keep levels simpler.
- **Implicit cues:**
  - Tutorial levels that go *down* show where you're jumping better than ones going up.
  - After climbing levels, the camera stopping its scroll to the right tells players to climb.
  - At high speed, players can't read the environment, so add signposts and landmarks (Sonic's "going backwards" warning).
  - Lay levels out so players *see* the falling tiles behind them.
  - A split view or half-visible level needs heavy breadcrumbing (collectible dots on the jump path).
- **Playing with expectations:** a section that *looks* brutal (lasers and pogo pegs) but that you can just climb past created dread, then relief, in Isidora's playtest. You can't judge your own puzzles, because you know the solution, so playtest.
- **Puzzles in context:** a puzzle fine in a vacuum can be unfair in context (level 2 of a rage game that just taught you to run through enemies).
- **Teach the odd mechanic:** if one mechanic is unintuitive, add puzzles specifically around it. Limited actions, plus things that move when you act, make great expectation-based puzzles.
- **Integrated mechanics:** a jam-mandated mechanic feels bolted on until it has many uses. Use mechanics in several ways (a possession drop that's never used for platforming is wasted). Rooms beatable with different mechanics are good.
- **Ability scope:** a big new player ability (bullet time) changes every level, so tie it to an *enemy* instead (it only appears where placed). New enemy types create new ways to adapt: shielders, AoE enemies, shotgunners you can't sneak around, wall-phasers.
- **Planning and approaches:** planning sections must offer **multiple approaches**. Fun is having a plan, executing half of it, then adapting on the fly.
- **Variety:** break up repetitive "jump, fight, jump, fight" with level hazards (timed lava), and introduce the most important mechanic early.
- **Learning the craft:** play games while thinking only about why their levels are built that way, then build your own framework of level rules. When you're bored of a mechanic after testing a section, switch to another, because variety keeps level design fun for you too.

**How to set it up:** Give every room a small intent record (feel, think, do, routes, rewards) and review it during playtests against what testers actually did.

**Godot (GDScript):**

```gdscript
# room_intent.gd: Resource attached to each room scene; printed in a debug overlay during playtests.
class_name RoomIntent
extends Resource
@export_multiline var feel := "Dread, then relief"
@export_multiline var think := "This looks impossible..."
@export_multiline var act := "Notice the climbable wall and bypass the lasers"
@export var routes: Array[String] = ["easy: wall climb", "hard: pogo pegs -> secret"]
@export var hard_route_reward := "Shortcut + 30 rosaries"
@export var mechanics: Array[String] = ["wall_climb", "pogo", "laser"]

func summary() -> String:
	return "FEEL: %s\nTHINK: %s\nDO: %s\nROUTES: %s (reward: %s)" % [feel, think, act, ", ".join(routes), hard_route_reward]
```

**Roblox (Luau):**

```lua
-- Attributes on each room Model, readable in Studio and shown in a dev overlay.
local function setIntent(room: Model, intent)
	room:SetAttribute("Feel", intent.feel)
	room:SetAttribute("Think", intent.think)
	room:SetAttribute("Do", intent.act)
	room:SetAttribute("Routes", table.concat(intent.routes, " | "))
	room:SetAttribute("HardReward", intent.reward)
end
setIntent(workspace.Rooms.LaserHall, {
	feel = "Dread, then relief", think = "This looks impossible...", act = "Spot the climbable wall",
	routes = { "easy: wall climb", "hard: pogo pegs -> secret" }, reward = "Shortcut + coins",
})
```

**C# (Relic Engine):**

```csharp
public sealed record RoomIntent(string Feel, string Think, string Do, string[] Routes, string HardRouteReward, string[] Mechanics)
{
    public override string ToString() =>
        $"FEEL: {Feel}\nTHINK: {Think}\nDO: {Do}\nROUTES: {string.Join(", ", Routes)} (reward: {HardRouteReward})";
}
```

### Trailers and marketing: notes from the second pass

**The tip:**

- **Trailers:**
  - Many trailers are made "from the perspective of someone who already knows it's fun" (his Tethergeist critique). Instead, explain to a stranger: this is the gameplay, this is why it's fun, this is why you must play it.
  - Lay out *everything* a player does (combat, puzzles, talking, story).
  - Every cut should show new information. Two clips of "fun platforming" in a row waste time, while a cut from a runner to its clones running the course explains the mechanic instantly.
  - Add a 10-second intro to the core mechanic. If hits look weaker in the trailer than they feel in play, exaggerate the VFX.
- **Juice and trailer framework:**
  1. What should the player feel? Show it.
  2. Improve the gameplay juice to enhance those feelings.
  3. Prove the game delivers the fantasy (upgrades, speedrun times).
- **Design moments that feel cool to pull off.** They also look cool to watchers, so they double as marketing.
- **Outreach:** reduce friction for content creators (keys, a press kit) and reach out to them. Set regional pricing. Make a channel where jam devs post their Steam pages so everyone can wishlist each other.

**How to set it up:** Log "highlight moments" automatically during your own playtests (multi-kills, near-misses, new best times) with timestamps, so you know exactly which recordings to cut into the trailer.

**Godot (GDScript):**

```gdscript
# highlight_log.gd: autoload. Marks trailer-worthy moments with timestamps while you record gameplay.
extends Node
var _start_ms := Time.get_ticks_msec()
var _kills_window: Array[float] = []
var marks: Array[String] = []

func on_enemy_killed() -> void:
	var t := (Time.get_ticks_msec() - _start_ms) / 1000.0
	_kills_window.append(t)
	_kills_window.assign(_kills_window.filter(_within_two_seconds.bind(t)))
	if _kills_window.size() >= 3:
		_mark("multi-kill x%d" % _kills_window.size(), t)

func _within_two_seconds(k: float, t: float) -> bool:
	return t - k <= 2.0

func on_near_miss() -> void:
	_mark("near miss", (Time.get_ticks_msec() - _start_ms) / 1000.0)

func on_best_time(seconds: float) -> void:
	_mark("new best %.2fs" % seconds, (Time.get_ticks_msec() - _start_ms) / 1000.0)

func _mark(label: String, t: float) -> void:
	var stamp := "%02d:%05.2f  %s" % [int(t / 60), fmod(t, 60.0), label]
	marks.append(stamp)
	print("[HIGHLIGHT] ", stamp)   # match against your recording's timeline
```

**Roblox (Luau):**

```lua
-- Client: highlight markers printed with timestamps during your own recorded sessions.
local start = os.clock()
local recentKills = {}
local Highlights = {}
local function mark(label: string)
	local t = os.clock() - start
	print(string.format("[HIGHLIGHT] %02d:%05.2f  %s", t // 60, t % 60, label))
end
function Highlights.kill()
	local now = os.clock()
	table.insert(recentKills, now)
	while recentKills[1] and now - recentKills[1] > 2 do table.remove(recentKills, 1) end
	if #recentKills >= 3 then mark("multi-kill x" .. #recentKills) end
end
function Highlights.nearMiss() mark("near miss") end
function Highlights.bestTime(s: number) mark(string.format("new best %.2fs", s)) end
return Highlights
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class HighlightLog
{
    readonly Queue<float> _kills = new(); float _t;
    public readonly List<string> Marks = new();
    public void Tick(float dt) => _t += dt;
    public void Kill()
    {
        _kills.Enqueue(_t);
        while (_kills.Count > 0 && _t - _kills.Peek() > 2f) _kills.Dequeue();
        if (_kills.Count >= 3) Mark($"multi-kill x{_kills.Count}");
    }
    public void NearMiss() => Mark("near miss");
    public void BestTime(float s) => Mark($"new best {s:F2}s");
    void Mark(string label) => Marks.Add($"{(int)(_t / 60):00}:{_t % 60:00.00}  {label}");
}
```

### Third pass from the streams: room recipes and layering mechanics

**The tip:** A third scan of all 61 feedback streams found more tips. This time it looked for words like "idea", "consider", "maybe", "improve" and "fix". His method for building levels out of mechanics:

- **The room recipe method.** Label your mechanics A, B, C and D (a bridge lever, an ice block, a fan, spikes). Give each room a recipe such as "A+B+D" without overthinking what it means. Build the room, test it, and **delete the rooms that aren't fun**. Deleting is costly in a jam, but it's how a full game gets good.
- **Introduce, combine, invert.** Teach each mechanic alone, then mix mechanics, then *invert* one. A threat becomes a tool: a platform that lifts automatically can carry you up to higher platforms. The final level should test "can you do both at once?".
- **New mechanics must layer on old ones.** When each new mechanic is isolated, "the game I was playing just totally shifted to a new game" (a fire level that suddenly switches to poison). Add poison *on top of* fire, and make the fire grow (an inferno blocked by platforms that you time around). Fire levels went stale by level 7 when nothing new was added.
- **Give the core trait more uses.** A trail of ink that is only ever a platform wastes it. Let it block an enemy's shots or trap a boss.
- **The bubble method** (from running D&D): write each thing you want the player to do in a bubble, then connect the bubbles into a chain of story beats or puzzle steps. Multi-step goals ("possess Samson to get Rosalind into the garden") feel like real progress.
- **Solve one problem at a time.** Fix a level problem in the level's targets. Don't bolt on a new feature (a changed pivot) to cover it.
- **Keep testing mechanics for each region** until one is "S-tier": unique, novel and fun. Most will be "okay", like moving platforms.

**How to set it up:**

1. List your mechanics. Generate recipes in this order: singles (introduce), pairs (combine), "invert:X", then triples.
2. Build a greybox room for the next untested recipe and play it. Mark it kept or deleted.
3. Make sure the final room of a world uses the world's two main mechanics together.

**Godot (GDScript):**

```gdscript
# room_recipes.gd: the ABCD room method. Add as an autoload, or run from a tool script.
extends Node
@export var mechanics: PackedStringArray = ["bridge_lever", "ice_block", "fan", "spikes"]
var results := {}   # recipe -> "kept" or "deleted"

func all_recipes() -> PackedStringArray:
	var out := PackedStringArray()
	out.append_array(_combos(1))                 # introduce
	out.append_array(_combos(2))                 # combine
	for m in mechanics:
		out.append("invert:" + m)                # use the threat as a tool
	out.append_array(_combos(3))                 # master
	return out

func next_recipe() -> String:
	for r in all_recipes():
		if not results.has(r):
			return r
	return ""

func record(recipe: String, fun: bool) -> void:
	results[recipe] = "kept" if fun else "deleted"
	print("%s -> %s (%d tested)" % [recipe, results[recipe], results.size()])

func _combos(size: int) -> PackedStringArray:
	var out: Array[String] = []          # Arrays are shared by reference; Packed arrays are copied
	_build(0, size, PackedStringArray(), out)
	return PackedStringArray(out)

func _build(start: int, size: int, current: PackedStringArray, out: Array[String]) -> void:
	if current.size() == size:
		out.append("+".join(current))
		return
	for i in range(start, mechanics.size()):
		var next := current.duplicate()
		next.append(mechanics[i])
		_build(i + 1, size, next, out)
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/RoomRecipes (ModuleScript): the ABCD room method.
local RoomRecipes = {}
RoomRecipes.mechanics = { "bridge_lever", "ice_block", "fan", "spikes" }
RoomRecipes.results = {} -- recipe -> "kept" | "deleted"

local function combos(list: { string }, size: number): { string }
	local out = {}
	local function build(start: number, current: { string })
		if #current == size then
			table.insert(out, table.concat(current, "+"))
			return
		end
		for i = start, #list do
			local nextList = table.clone(current)
			table.insert(nextList, list[i])
			build(i + 1, nextList)
		end
	end
	build(1, {})
	return out
end

function RoomRecipes.all(): { string }
	local out = {}
	for _, r in combos(RoomRecipes.mechanics, 1) do table.insert(out, r) end
	for _, r in combos(RoomRecipes.mechanics, 2) do table.insert(out, r) end
	for _, m in RoomRecipes.mechanics do table.insert(out, "invert:" .. m) end
	for _, r in combos(RoomRecipes.mechanics, 3) do table.insert(out, r) end
	return out
end

function RoomRecipes.nextRecipe(): string?
	for _, r in RoomRecipes.all() do
		if RoomRecipes.results[r] == nil then return r end
	end
	return nil
end

function RoomRecipes.record(recipe: string, fun: boolean)
	RoomRecipes.results[recipe] = if fun then "kept" else "deleted"
end

return RoomRecipes
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Linq;

public sealed class RoomRecipes
{
    public List<string> Mechanics = new() { "bridge_lever", "ice_block", "fan", "spikes" };
    public readonly Dictionary<string, bool> Results = new(); // recipe -> kept?

    public IEnumerable<string> All()
    {
        foreach (var r in Combos(1)) yield return r;               // introduce
        foreach (var r in Combos(2)) yield return r;               // combine
        foreach (var m in Mechanics) yield return "invert:" + m;   // threat becomes a tool
        foreach (var r in Combos(3)) yield return r;               // master
    }

    public string? NextRecipe() => All().FirstOrDefault(r => !Results.ContainsKey(r));
    public void Record(string recipe, bool fun) => Results[recipe] = fun;

    IEnumerable<string> Combos(int size, int start = 0, List<string>? cur = null)
    {
        cur ??= new List<string>();
        if (cur.Count == size) { yield return string.Join("+", cur); yield break; }
        for (int i = start; i < Mechanics.Count; i++)
            foreach (var r in Combos(size, i + 1, new List<string>(cur) { Mechanics[i] })) yield return r;
    }
}
```

### Production schedule: feature-complete at halfway, then freeze

**The tip:**

- **Mark feature-complete at about halfway.** If you plan to finish in six months or a year, all mechanics should be in, fun and playtested (not polished) by the halfway point. Spend the second half on polish and content.
- **Jams use the same rule, compressed.** In a 7-day jam, lock the core gameplay by day 3 or 4, then just get it releasable. In a 30-day team jam, spend about two weeks on prototype and features, with the first week making the core feel good and getting early feedback. After that comes a **feature cutoff**: only polish and bug fixing, as AAA studios do.
- **The 80/20 trap.** The last 20% takes 80% of the time because "your goalposts can keep moving further as you try to perfect it". Decide when to call it done.
- **Prototype polish:** polish just enough to tell whether it's fun. Polish more and you might be polishing something that isn't good.
- **"Lipstick on a pig."** Get the fundamentals (each puzzle satisfying) in place before adding bells and whistles.
- **Get a vertical slice fun first.** Overscoping can be motivating, but don't get attached. Build one vertical slice, prove it's fun, then build around it.
- **Scope the hero first.** One jam team planned 15 levels and 15 bosses, but had a single frame of animation for the main character. Cut a boss and give the hero attack frames and movement polish. Optional bosses that might never be met should be their own stages.
- **A Steam price needs content.** Steam games generally want a couple of hours of content for a $5–10 indie price. A $15 price is a "no-brainer" when the demo is solid.

**How to set it up:**

1. Put your start date and target date in one settings file. The tool works out the freeze date (halfway point).
2. Register every new feature through one function. After the freeze, it logs a warning instead of adding the feature quietly.
3. Show the current phase in your dev overlay, so you always know whether you should be adding or polishing.

**Godot (GDScript):**

```gdscript
# production.gd (autoload "Production"): phases and a feature freeze.
extends Node
@export var start_unix := 1767225600.0      # 2026-01-01 00:00 UTC; set to your real start
@export var total_days := 180
@export var freeze_fraction := 0.5          # 0.5 for full games; about 0.45 for a 7-day jam (day 3)
var features: Array[String] = []

func days_in() -> float:
	return (Time.get_unix_time_from_system() - start_unix) / 86400.0

func phase() -> String:
	var t := days_in() / total_days
	if t < freeze_fraction * 0.5:
		return "prototype"
	if t < freeze_fraction:
		return "features"
	return "polish + content"

func add_feature(feature_name: String) -> bool:
	if phase() == "polish + content":
		push_warning("Feature freeze: '%s' rejected on day %d. Log it for a sequel or update." % [feature_name, int(days_in())])
		return false
	features.append(feature_name)
	return true
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Production (ModuleScript)
local Production = {
	startUnix = 1767225600, -- 2026-01-01 UTC
	totalDays = 180,
	freezeFraction = 0.5,
	features = {} :: { string },
}

function Production.daysIn(): number
	return (os.time() - Production.startUnix) / 86400
end

function Production.phase(): string
	local t = Production.daysIn() / Production.totalDays
	if t < Production.freezeFraction * 0.5 then return "prototype" end
	if t < Production.freezeFraction then return "features" end
	return "polish + content"
end

function Production.addFeature(name: string): boolean
	if Production.phase() == "polish + content" then
		warn(`Feature freeze: '{name}' rejected on day {math.floor(Production.daysIn())}`)
		return false
	end
	table.insert(Production.features, name)
	return true
end

return Production
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public static class Production
{
    public static DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static int TotalDays = 180;
    public static double FreezeFraction = 0.5;
    public static readonly List<string> Features = new();

    public static double DaysIn => (DateTime.UtcNow - Start).TotalDays;

    public static string Phase()
    {
        double t = DaysIn / TotalDays;
        if (t < FreezeFraction * 0.5) return "prototype";
        if (t < FreezeFraction) return "features";
        return "polish + content";
    }

    public static bool AddFeature(string name)
    {
        if (Phase() == "polish + content")
        {
            Console.WriteLine($"[Production] Feature freeze: '{name}' rejected on day {(int)DaysIn}");
            return false;
        }
        Features.Add(name);
        return true;
    }
}
```

For Relic Engine's story-game focus, use this to stop adding systems late. Once you are frozen, new scenes and dialogue count as content, not features.

### Clarity: fewer choices, honest names and colours that explain rules

**The tip:**

- **Choice overload kills engagement.** Ten unexplained abilities to assign to buttons means "I'm just not going to engage". Offer two clear choices instead. Four complex unit cards before the player knows how the game works causes analysis paralysis, so teach first.
- **Don't obfuscate mechanics.** A card game that named its elements "Rasm" and "Glaggle", and gave two of them the same icon, stayed opaque even after its tutorial. Name things plainly, and use a unique icon for each mechanic.
- **Use genre-standard terms.** Don't call HP "lives". Lives are how many times you can die.
- **Show information on hover, not on click.** Show current stats, the result of an upgrade and what each stat does in tooltips. Show the full card effect without scrolling, and use the same format every time ("Cost 0:", never blank).
- **Telegraph requirements with colour.** A cat that turns yellow, then orange, as it speeds up feels great and makes speed gates readable.
- **One bar, many sources.** Don't clutter the UI with separate fire and poison bars. Use one hazard bar tinted by source: yellow for fire, green for poison, swirled for both.
- **Communicate timers.** Players shouldn't time a popping bubble "on vibes". Show it shrinking or flashing.
- **Communicate damage.** Knockback "rubber bands" didn't read as damage. Use white hit flashes, or a starter enemy that dies to one hit.
- **Each tower or unit needs a clear identity.** The skeleton shoots bones, the eyeball fires a laser, the nose sprays gas. That cuts the player's mental load.

**How to set up the hazard bar and speed tiers:**

1. Store hazard exposure per source (fire, poison) in one dictionary, and draw one bar from the total.
2. Blend the bar colour by each source's share.
3. Tint the player sprite by speed tier, using the same thresholds the speed gates check.

**Godot (GDScript):**

```gdscript
# hazard_bar.gd: one bar, tinted by source. Attach to a ProgressBar.
extends ProgressBar
const SOURCE_COLORS := {"fire": Color(1.0, 0.8, 0.1), "poison": Color(0.3, 0.9, 0.3)}
var exposure := {"fire": 0.0, "poison": 0.0}

func add(source: String, amount: float) -> void:
	exposure[source] = clampf(float(exposure.get(source, 0.0)) + amount, 0.0, max_value)

func _process(delta: float) -> void:
	var total := 0.0
	for s in exposure:
		exposure[s] = maxf(0.0, float(exposure[s]) - 5.0 * delta)   # slow recovery
		total += float(exposure[s])
	value = minf(total, max_value)
	var tint := Color.WHITE
	if total > 0.0:
		tint = Color(0, 0, 0)
		for s in exposure:
			tint += SOURCE_COLORS[s] * (float(exposure[s]) / total)
		tint.a = 1.0
	modulate = tint

# speed_tint.gd (on the player sprite): the same thresholds the speed gates use.
# const TIERS := [[0.0, Color.WHITE], [300.0, Color.YELLOW], [450.0, Color.ORANGE], [600.0, Color.RED]]
# func tier_color(speed: float) -> Color:
# 	var c: Color = TIERS[0][1]
# 	for t in TIERS:
# 		if speed >= t[0]:
# 			c = t[1]
# 	return c
```

**Roblox (Luau):**

```lua
-- StarterPlayerScripts/HazardBar (LocalScript). Bar = a Frame with a child "Fill" Frame.
local RunService = game:GetService("RunService")
local bar = script.Parent:WaitForChild("Bar") :: Frame
local fill = bar:WaitForChild("Fill") :: Frame

local COLORS = { fire = Color3.fromRGB(255, 205, 25), poison = Color3.fromRGB(75, 230, 75) }
local MAX = 100
local exposure = { fire = 0, poison = 0 }

local HazardBar = {}
function HazardBar.add(source: string, amount: number)
	exposure[source] = math.clamp((exposure[source] or 0) + amount, 0, MAX)
end

RunService.RenderStepped:Connect(function(dt)
	local total, r, g, b = 0, 0, 0, 0
	for s, v in exposure do
		exposure[s] = math.max(0, v - 5 * dt)
		total += exposure[s]
	end
	for s, v in exposure do
		if total > 0 then
			local w = v / total
			r += COLORS[s].R * w; g += COLORS[s].G * w; b += COLORS[s].B * w
		end
	end
	fill.Size = UDim2.fromScale(math.min(total, MAX) / MAX, 1)
	fill.BackgroundColor3 = if total > 0 then Color3.new(r, g, b) else Color3.new(1, 1, 1)
end)

-- Speed tiers: tint the character's Highlight using the same numbers your speed gates check.
local TIERS = { { 0, Color3.new(1, 1, 1) }, { 40, Color3.fromRGB(255, 230, 0) }, { 60, Color3.fromRGB(255, 140, 0) } }
function HazardBar.tierColor(speed: number): Color3
	local c = TIERS[1][2]
	for _, t in TIERS do
		if speed >= t[1] then c = t[2] end
	end
	return c
end
```

If other scripts need to call `HazardBar.add`, move the `HazardBar` table and its functions into a ModuleScript and `require` it from here.

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class HazardBar
{
    public float Max = 100f, RecoverPerSecond = 5f;
    public readonly Dictionary<string, float> Exposure = new() { ["fire"] = 0, ["poison"] = 0 };
    static readonly Dictionary<string, Vector3> Colors = new()
    { ["fire"] = new(1f, 0.8f, 0.1f), ["poison"] = new(0.3f, 0.9f, 0.3f) };

    public void Add(string source, float amount) =>
        Exposure[source] = Math.Clamp(Exposure.GetValueOrDefault(source) + amount, 0, Max);

    // Returns the fill fraction (0-1) and the RGB tint to draw with.
    public (float fill, Vector3 tint) Tick(float dt)
    {
        float total = 0;
        foreach (var k in new List<string>(Exposure.Keys))
        { Exposure[k] = MathF.Max(0, Exposure[k] - RecoverPerSecond * dt); total += Exposure[k]; }
        var tint = Vector3.One;
        if (total > 0)
        {
            tint = Vector3.Zero;
            foreach (var (k, v) in Exposure) tint += Colors[k] * (v / total);
        }
        return (MathF.Min(total, Max) / Max, tint);
    }

    // Use the same thresholds in your speed gates so the colour never lies.
    public static Vector3 SpeedTier(float speed) =>
        speed >= 18 ? new(1, 0.55f, 0) : speed >= 12 ? new(1, 0.9f, 0) : Vector3.One;
}
```

### Bosses: damage windows, tension and no stacked frustration

**The tip:**

- **Give players windows to deal damage.** One boss had the player "just busy dodging" with no chance to hit. Spawn the boss on both sides, or leave openings after big attacks. After an enemy's spinning combo, give the player a fair window to step in and punish it.
- **Tension means a threat of death.** A regen upgrade let him "survive forever as long as I keep dodging", which "really kills the tension". A fight that lingers without DPS upgrades needs its HP retuned. Early bosses had too much HP after he had already proved he could dodge.
- **Remove stacked frustration, not difficulty.** A multi-mode boss stacked undodgeable bullets on mode entry, bad RNG patterns, no ammo spawns and weapons fading away. Each of these wears players down until it's "I hope I get good RNG". Take them out and the hard fight is fun. Heal the player a little (or spawn a health pickup) on every phase switch, and you can then make the boss *harder*.
- **Breaking a shield or stagger bar** should deal a big chunk of damage.
- **Give each attack two answers.** For example, run from the big burst, *or* destroy four orbs in time.
- **The boss must be fun with just the basic weapon.** If a fight only works when you juggle every weapon and power-up, it's balanced for the developer. Make it fun with the sword alone, then add weapons to amplify it.
- **Time your fastest attacks.** A cleaver that came out in about two frames was unreactable. Measure each wind-up and tune it to the reaction window you want.
- **Use the unique mechanic in every pattern.** A health-bar game whose bosses only froze or poisoned the bar didn't change the gameplay. Lifesteal that forced players to walk into attacks was an anti-pattern.
- **Bosses must not fall through the floor.** Test the boss spawn.
- **Study well-loved bosses** (Paper Mario, Super Mario RPG, Sea of Stars, Dragon Quest, Undertale, Hollow Knight) and ask *why* players love them.

**How to set it up:**

1. Disable player regen inside boss arenas, or cap it.
2. On each phase change, spawn a small heal and briefly block attacks so the player isn't hit on entry.
3. Give the boss a stagger bar. When it breaks, deal a big chunk of damage and open a punish window.
4. Log each attack's wind-up in seconds, and warn when it's below your reaction floor (for example 0.3 s).

**Godot (GDScript):**

```gdscript
# boss_phases.gd: phase-switch grace, stagger break and wind-up audit. Child of the boss.
extends Node
signal phase_changed(index: int)
@export var phase_hp: Array[float] = [0.66, 0.33]   # switch phases at these HP fractions
@export var heal_scene: PackedScene                 # small health pickup
@export var entry_grace := 0.8                      # seconds with no attacks after a switch
@export var stagger_max := 100.0
@export var stagger_burst := 0.08                   # fraction of max HP dealt when stagger breaks
@export var reaction_floor := 0.3                   # seconds
var phase := 0
var stagger := 0.0
var attacks_locked_until := 0.0
@onready var boss := get_parent()                   # needs hp, max_hp, global_position

func on_damaged() -> void:
	var frac: float = boss.hp / boss.max_hp
	if phase < phase_hp.size() and frac <= phase_hp[phase]:
		phase += 1
		attacks_locked_until = Time.get_ticks_msec() / 1000.0 + entry_grace
		if heal_scene:
			var h := heal_scene.instantiate() as Node2D
			boss.get_parent().add_child(h)
			h.global_position = boss.global_position + Vector2(randf_range(-200, 200), 0)
		phase_changed.emit(phase)

func add_stagger(amount: float) -> void:
	stagger += amount
	if stagger >= stagger_max:
		stagger = 0.0
		boss.hp -= boss.max_hp * stagger_burst   # the big reward for breaking it
		attacks_locked_until = Time.get_ticks_msec() / 1000.0 + 1.5   # punish window

func can_attack() -> bool:
	return Time.get_ticks_msec() / 1000.0 >= attacks_locked_until

func audit_windup(attack_name: String, windup_seconds: float) -> void:
	if windup_seconds < reaction_floor:
		push_warning("%s wind-up %.2fs is under the %.2fs reaction floor" % [attack_name, windup_seconds, reaction_floor])
```

Turn off the player's regen in the arena with an `Area2D` that sets `player.regen_enabled = false` on `body_entered`.

**Roblox (Luau):**

```lua
-- ServerScriptService/BossPhases (ModuleScript). Call BossPhases.new(bossModel, humanoid).
local BossPhases = {}
BossPhases.__index = BossPhases

function BossPhases.new(model: Model, hum: Humanoid)
	local self = setmetatable({
		model = model, hum = hum, phase = 0,
		phaseHp = { 0.66, 0.33 }, entryGrace = 0.8,
		stagger = 0, staggerMax = 100, staggerBurst = 0.08,
		lockedUntil = 0, reactionFloor = 0.3,
	}, BossPhases)
	hum.HealthChanged:Connect(function() self:_checkPhase() end)
	return self
end

function BossPhases:_checkPhase()
	local frac = self.hum.Health / self.hum.MaxHealth
	local nextHp = self.phaseHp[self.phase + 1]
	if nextHp and frac <= nextHp then
		self.phase += 1
		self.lockedUntil = os.clock() + self.entryGrace
		local heal = game.ServerStorage.HealPickup:Clone()   -- small heal part with its own Touched handler
		heal:PivotTo(self.model:GetPivot() * CFrame.new(math.random(-20, 20), 0, 0))
		heal.Parent = workspace
	end
end

function BossPhases:addStagger(amount: number)
	self.stagger += amount
	if self.stagger >= self.staggerMax then
		self.stagger = 0
		self.hum:TakeDamage(self.hum.MaxHealth * self.staggerBurst)
		self.lockedUntil = os.clock() + 1.5 -- punish window
	end
end

function BossPhases:canAttack(): boolean
	return os.clock() >= self.lockedUntil
end

function BossPhases:auditWindup(name: string, seconds: number)
	if seconds < self.reactionFloor then
		warn(`{name} wind-up {seconds}s is under the {self.reactionFloor}s floor`)
	end
end

return BossPhases
```

Turn off regen in the arena by disabling the character's `Health` script while the player is inside the arena region. Turn it back on when they leave.

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class BossPhases
{
    public float[] PhaseHp = { 0.66f, 0.33f };
    public float EntryGrace = 0.8f, StaggerMax = 100f, StaggerBurst = 0.08f, ReactionFloor = 0.3f;
    public int Phase { get; private set; }
    public event Action<int, Vector3>? PhaseChanged;   // spawn a small heal at the position
    float _stagger, _lockedUntil, _now;

    public void Tick(float dt) => _now += dt;
    public bool CanAttack => _now >= _lockedUntil;

    public void OnDamaged(ref float hp, float maxHp, Vector3 bossPos)
    {
        if (Phase < PhaseHp.Length && hp / maxHp <= PhaseHp[Phase])
        {
            Phase++;
            _lockedUntil = _now + EntryGrace;
            PhaseChanged?.Invoke(Phase, bossPos + new Vector3(Random.Shared.Next(-5, 6), 0, 0));
        }
    }

    public void AddStagger(float amount, ref float hp, float maxHp)
    {
        _stagger += amount;
        if (_stagger < StaggerMax) return;
        _stagger = 0; hp -= maxHp * StaggerBurst; _lockedUntil = _now + 1.5f; // punish window
    }

    public void AuditWindup(string attack, float seconds)
    {
        if (seconds < ReactionFloor)
            Console.WriteLine($"[Boss] {attack} wind-up {seconds:0.00}s is under {ReactionFloor:0.00}s");
    }
}
```

In a story game like Relic, the phase-switch heal also makes a good beat for a line of dialogue or a camera cut.

### Enemies that threaten fairly: explicit attacks, wind-ups and spawn tells

**The tip:**

- **Swap contact damage for explicit attacks.** In a living-sword game the fantasy is "constantly getting in there and slicing enemies while dodging their attacks". Contact damage fights that fantasy. Give enemies fireballs, or a big-mode slam that makes them a real threat.
- **Everything dangerous needs a wind-up.** Dash attacks need a wind-up; a freeze "only barely enough to react" isn't enough. Mines need a countdown. Without these, it feels unfair from the player's side.
- **Spawn tells.** Enemies that appear from nothing (no indication) feel cheap. Show a marker first.
- **Room-entry grace.** Enemies attacking before the room has even loaded "is not fair". Give the player a moment to process.
- **Make players engage.** Sentries are great because the interaction is clear: dodge their shots and shoot back. Make mobile versions too, and design enemies that force more than run-and-shoot.
- **Small, simple, fun first.** For a digging/bug game: "start with just the ants until it's super fun to fight the ants". Add **fast falling** for more satisfying platformer combat, then juice it.
- **Recovering from a bad spot is fun** if everything is communicated, because the player blames themselves ("I made a mistake, now how do I fix it?").

**How to set it up:**

1. Give enemies a `contact_damage` flag that is off by default. Their attacks are hitboxes enabled during the active frames.
2. Spawn through a telegraph: show a marker (flash, dust, shadow) for 0.6–1 s, then spawn.
3. Every room broadcasts "entered". Enemies ignore attack decisions for about 1 s afterwards.

**Godot (GDScript):**

```gdscript
# spawner.gd: telegraphed spawns plus room-entry grace. Place one in each room.
extends Node2D
signal room_entered
@export var marker_scene: PackedScene    # a flashing circle or dust puff
@export var telegraph_time := 0.8
@export var entry_grace := 1.0
var grace_until := 0.0

func on_player_entered() -> void:
	grace_until = Time.get_ticks_msec() / 1000.0 + entry_grace
	room_entered.emit()

func enemies_may_attack() -> bool:
	return Time.get_ticks_msec() / 1000.0 >= grace_until

func spawn(enemy_scene: PackedScene, at: Vector2) -> void:
	var marker := marker_scene.instantiate() as Node2D
	add_child(marker)
	marker.global_position = at
	await get_tree().create_timer(telegraph_time).timeout
	marker.queue_free()
	var e := enemy_scene.instantiate() as Node2D
	add_child(e)
	e.global_position = at
	if "contact_damage" in e:
		e.set("contact_damage", false)  # threats come from explicit attacks
	if "spawner" in e:
		e.set("spawner", self)          # the enemy checks spawner.enemies_may_attack()
```

For mines, run a visible countdown (a blinking light that speeds up) before they explode.

**Roblox (Luau):**

```lua
-- ServerScriptService/Spawner (ModuleScript)
local Spawner = { telegraphTime = 0.8, entryGrace = 1.0, graceUntil = {} :: { [Instance]: number } }

function Spawner.onPlayerEnteredRoom(room: Instance)
	Spawner.graceUntil[room] = os.clock() + Spawner.entryGrace
end

function Spawner.mayAttack(room: Instance): boolean
	return os.clock() >= (Spawner.graceUntil[room] or 0)
end

function Spawner.spawn(room: Instance, template: Model, at: CFrame)
	local marker = Instance.new("Part")
	marker.Anchored, marker.CanCollide = true, false
	marker.Shape = Enum.PartType.Cylinder
	marker.Size = Vector3.new(0.2, 6, 6)
	marker.CFrame = at * CFrame.Angles(0, 0, math.rad(90))
	marker.Material = Enum.Material.Neon
	marker.Color = Color3.fromRGB(255, 60, 60)
	marker.Parent = workspace
	task.delay(Spawner.telegraphTime, function()
		marker:Destroy()
		local e = template:Clone()
		e:PivotTo(at)
		e:SetAttribute("ContactDamage", false)
		e:SetAttribute("Room", room:GetFullName())
		e.Parent = room
	end)
end

return Spawner
```

Enemy AI should call `Spawner.mayAttack(room)` before starting any attack.

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class Spawner
{
    public float TelegraphTime = 0.8f, EntryGrace = 1.0f;
    public event Action<Vector3>? ShowMarker;          // draw the flash or shadow
    public event Action<string, Vector3>? SpawnEnemy;  // create the enemy (ContactDamage = false)
    readonly List<(string type, Vector3 at, float time)> _pending = new();
    float _now, _graceUntil;

    public void OnPlayerEnteredRoom() => _graceUntil = _now + EntryGrace;
    public bool EnemiesMayAttack => _now >= _graceUntil;

    public void Queue(string type, Vector3 at) { _pending.Add((type, at, _now + TelegraphTime)); ShowMarker?.Invoke(at); }

    public void Tick(float dt)
    {
        _now += dt;
        for (int i = _pending.Count - 1; i >= 0; i--)
            if (_now >= _pending[i].time) { SpawnEnemy?.Invoke(_pending[i].type, _pending[i].at); _pending.RemoveAt(i); }
    }
}
```

### Input you can trust: beat windows, turnaround frames and consistent coyote time

**The tip:**

- **A rhythm input must be 100% consistent.** "If the player presses the button on the beat, or even close to the beat, the attack needs to come out." In one game, attacks sometimes fired on the *next* beat without a new press. That's broken compensation that makes the main mechanic feel random. Rhythm bosses also need tells, and feedback that shows *what mistake* you made when hit.
- **Turnaround during startup.** In a beat-'em-up, let players turn during the first startup frame of an attack. If they press attack and back one frame late, they still get the turnaround attack. Move evade to its own button.
- **Coyote time everywhere.** If plain jumps have coyote time but slide jumps don't, "it feels a little bit strange". Apply the same grace to every kind of jump.
- **Restart-heavy games need instant restarts.** Otherwise the game "turns into a rage game accidentally".
- **Cancel on the last frame.** Make the sword's recovery frame actionable. The timing is the same, but it *feels* cancellable.
- **Let people hold buttons.** If attacks auto-repeat when held, say so. In his case, only chat told him.
- **Tell players about controls.** Shooter controls that felt clean on mouse and keyboard felt weak on controller. Playtest on controller, or say "best with M&K". Support both WASD and the arrow keys, and offer inverted look.

**How to set it up:**

1. Judge each press against the nearest beat. A beat can be "consumed" only once, and never fires without a press.
2. Buffer the facing direction during the first N frames of an attack's startup.
3. Use one `coyote_timer` that every jump type (normal, slide, wall) reads.

**Godot (GDScript):**

```gdscript
# beat_judge.gd: honest beat timing. Feed it the music player's playback position.
extends Node
@export var bpm := 120.0
@export var window := 0.12              # seconds either side of a beat that still counts
@export var music: AudioStreamPlayer
var _last_consumed_beat := -1

func song_time() -> float:
	# Compensate for output latency so "on the beat" matches what the player hears.
	return music.get_playback_position() + AudioServer.get_time_since_last_mix() - AudioServer.get_output_latency()

func judge_press() -> String:
	var beat_len := 60.0 / bpm
	var t := song_time()
	var nearest := int(round(t / beat_len))
	var offset := t - nearest * beat_len
	if absf(offset) > window or nearest == _last_consumed_beat:
		return "miss"                     # never queue the attack for a later beat
	_last_consumed_beat = nearest
	return "perfect" if absf(offset) < window * 0.4 else "good"

# turnaround.gd idea (in your attack state):
# const TURN_FRAMES := 2
# if attack_frame < TURN_FRAMES and Input.get_axis("left", "right") != 0.0:
# 	facing = signf(Input.get_axis("left", "right"))
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/BeatJudge (ModuleScript). Use the Sound's TimePosition on the client.
local BeatJudge = {}
BeatJudge.__index = BeatJudge

function BeatJudge.new(sound: Sound, bpm: number, window: number?)
	return setmetatable({ sound = sound, bpm = bpm, window = window or 0.12, lastBeat = -1 }, BeatJudge)
end

function BeatJudge:judgePress(): string
	local beatLen = 60 / self.bpm
	local t = self.sound.TimePosition
	local nearest = math.round(t / beatLen)
	local offset = t - nearest * beatLen
	if math.abs(offset) > self.window or nearest == self.lastBeat then
		return "miss" -- never fire on a later beat without a press
	end
	self.lastBeat = nearest
	return if math.abs(offset) < self.window * 0.4 then "perfect" else "good"
end

return BeatJudge
```

Judge on the client for responsiveness. Send only "perfect", "good" or "miss" plus the beat index to the server, and have the server check that the beat index is plausible for the song's elapsed time.

**C# (Relic Engine):**

```csharp
using System;

public sealed class BeatJudge
{
    public float Bpm = 120f, Window = 0.12f, OutputLatency = 0.03f;
    int _lastBeat = -1;

    public string JudgePress(float songTimeSeconds)
    {
        float beatLen = 60f / Bpm;
        float t = songTimeSeconds - OutputLatency;
        int nearest = (int)MathF.Round(t / beatLen);
        float offset = t - nearest * beatLen;
        if (MathF.Abs(offset) > Window || nearest == _lastBeat) return "miss";
        _lastBeat = nearest;
        return MathF.Abs(offset) < Window * 0.4f ? "perfect" : "good";
    }
}

// One coyote timer shared by every jump type.
public sealed class JumpGrace
{
    public float Coyote = 0.1f; float _sinceGrounded = 99f;
    public void Tick(float dt, bool grounded) => _sinceGrounded = grounded ? 0 : _sinceGrounded + dt;
    public bool CanJump => _sinceGrounded <= Coyote;   // normal, slide and wall jumps all ask this
    public void Consume() => _sinceGrounded = 99f;
}
```

### Camera and scene presentation: look-ahead, billboards and themed rooms

**The tip:**

- **Look-ahead camera.** A platformer where you can't see below you "would feel a lot more forgiving" if the camera put the player toward the top of the screen when falling, and leaned in the direction of travel.
- **Billboard sprites toward the player, not the camera,** for a "cardboard cutout, Paper Mario" look (from a jam game called Avast).
- **Give each area a distinct visual identity.** When every area (even the secret rooms) has the same visual treatment, the map feels as repetitive as the mechanics. Show a new environment in the *medium* levels too, so players know there's more than the tutorial and the finale.
- **Themed combat rooms.** A snowy boss with snowy enemies gets snow particles; rainy enemies bring rain. Add background motion: enemies bobbing, smoke, shadows moving through it, eyes that glow.
- **Animated menus sell polish.** Water in front of the menu buttons, sounds on button hover, and pixel-perfect menu scaling.
- **Detect resolution at launch** and set the zoom to match. One jam game's lag came from screen scaling.
- **Break the art rules on purpose.** A plain 3D sphere boss in a pixel art game works when it's clearly an artistic choice.
- **Juice and vibe beat fidelity.** Simple parts, like crunchy clouds moving in the background, add up to a game that "looks amazing".

**How to set it up:**

1. Make the camera offset = facing × look-ahead distance, plus a downward bias while falling. Smooth it with lerp.
2. For 3D billboards, rotate around the Y axis only, toward the player's position.
3. Store a "weather" field on each room or arena (none, snow, rain), and enable the matching particle system on entry.

**Godot (GDScript):**

```gdscript
# lookahead_camera.gd: attach to a Camera2D that's a child of the player (CharacterBody2D).
extends Camera2D
@export var ahead := 90.0          # pixels in the movement direction
@export var fall_bias := 120.0     # extra pixels downward while falling fast
@export var smoothing := 4.0
@onready var body := get_parent() as CharacterBody2D

func _process(delta: float) -> void:
	var target := Vector2.ZERO
	if absf(body.velocity.x) > 10.0:
		target.x = signf(body.velocity.x) * ahead
	if body.velocity.y > 250.0:
		target.y = fall_bias           # show what you're falling into
	offset = offset.lerp(target, 1.0 - exp(-smoothing * delta))

# player_billboard.gd (3D): Sprite3D that faces the PLAYER, Paper Mario style.
# extends Sprite3D
# @export var player: Node3D
# func _process(_d: float) -> void:
# 	var to := player.global_position - global_position
# 	rotation.y = atan2(to.x, to.z)
```

**Roblox (Luau):**

```lua
-- StarterPlayerScripts/LookAhead (LocalScript): shifts the camera toward travel and down when falling.
local RunService = game:GetService("RunService")
local player = game:GetService("Players").LocalPlayer
local camera = workspace.CurrentCamera
local AHEAD, FALL_BIAS, SMOOTH = 6, 5, 4
local offset = Vector3.zero

RunService:BindToRenderStep("LookAhead", Enum.RenderPriority.Camera.Value + 1, function(dt)
	local char = player.Character
	local root = char and char:FindFirstChild("HumanoidRootPart") :: BasePart?
	if not root then return end
	local v = root.AssemblyLinearVelocity
	local flat = Vector3.new(v.X, 0, v.Z)
	local target = Vector3.zero
	if flat.Magnitude > 2 then target = flat.Unit * AHEAD end
	if v.Y < -30 then target -= Vector3.new(0, FALL_BIAS, 0) end
	offset = offset:Lerp(target, 1 - math.exp(-SMOOTH * dt))
	camera.CFrame = camera.CFrame + offset
end)

-- Billboard toward the player: in a server or client loop for each cutout part:
-- part.CFrame = CFrame.lookAt(part.Position, Vector3.new(rootPos.X, part.Position.Y, rootPos.Z))
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class LookAheadCamera
{
    public float Ahead = 2.5f, FallBias = 2f, Smoothing = 4f;
    Vector3 _offset;

    // Call after your normal follow/orbit camera; add the result to the camera position.
    public Vector3 Tick(float dt, Vector3 playerVelocity)
    {
        var flat = new Vector3(playerVelocity.X, 0, playerVelocity.Z);
        var target = flat.Length() > 0.5f ? Vector3.Normalize(flat) * Ahead : Vector3.Zero;
        if (playerVelocity.Y < -8f) target.Y -= FallBias;
        _offset = Vector3.Lerp(_offset, target, 1f - MathF.Exp(-Smoothing * dt));
        return _offset;
    }

    // Yaw that makes a cutout face the player (rotate around Y only).
    public static float BillboardYaw(Vector3 spritePos, Vector3 playerPos)
    {
        var to = playerPos - spritePos;
        return MathF.Atan2(to.X, to.Z);
    }
}
```

For Relic's Uncharted-style climbing, the fall bias also helps players see the next handhold below them while dropping.

### Climbing games, risk paths and difficulty you opt into in the world

**The tip:**

- **Don't send players back to world 1.** In a climbing game, "falling back to this first level is when I would have stopped playing". He was about to praise the game until he fell. Jump King 2 sold far less than the first. Make reaching a new area a safe floor. Or, as a chat member suggested, unlock recovery tubes for lower levels the higher you get.
- **Rage games must still be fun.** After a fall, players must feel they're now good enough to climb back quickly. A rising-lava timer adds constant pressure.
- **Charge strengths.** For a launch mechanic, holding to charge a big burst versus a small hop allows "incredibly sick jumps".
- **In-world opt-in difficulty.** A hard path with a small pickup lets skilled players say "yeah, I'm doing the difficult path", while others take the safe route. Use a roguelite node marked "dangerous" with better rewards, or a skip that unlocks after you beat a boss once. A danger sign players can route around is also a difficulty choice. Indies with limited resources can also just add a difficulty option, as Celeste's assist mode does.
- **Silksong is intentionally out of your depth.** It wants you to turn back, gather resources and return. That design targets hardcore players.
- **Start generous.** A game that starts generous lets players experiment with mechanics before being punished.
- **High-score games ramp with score.** Cars speed up, so nobody first-tries a top score, and players think "almost 10k, I can beat that".

**How to set it up:**

1. Tag each area's entrance as a checkpoint "floor". When the player falls below the current floor, respawn them at that floor (or add a recovery tube there).
2. Charge launch: accumulate hold time, map it to launch force with a curve, and show a growing arc or meter.
3. Split routes: put a better reward on the hard path, and a sign at the fork.

**Godot (GDScript):**

```gdscript
# climb_safety.gd: safe floors plus a charge launch. Attach to the player (CharacterBody2D).
extends CharacterBody2D
@export var min_launch := 350.0
@export var max_launch := 1100.0
@export var max_charge := 1.2          # seconds to a full charge
var floors: Array[float] = []          # y positions of area entrances reached (smaller y = higher)
var floor_spawns: Array[Vector2] = []
var charge := 0.0

func reached_area(entrance: Vector2) -> void:
	if floors.is_empty() or entrance.y < floors.back():
		floors.append(entrance.y)
		floor_spawns.append(entrance)

func _physics_process(delta: float) -> void:
	if not floors.is_empty() and global_position.y > floors.back() + 400.0:
		global_position = floor_spawns.back()   # never fall below the newest area
		velocity = Vector2.ZERO
	if is_on_floor() and Input.is_action_pressed("jump"):
		charge = minf(charge + delta, max_charge)
	elif is_on_floor() and Input.is_action_just_released("jump"):
		var t := ease(charge / max_charge, 0.6)                # quick early growth
		var dir := Vector2(Input.get_axis("left", "right"), -1.0).normalized()
		velocity = dir * lerpf(min_launch, max_launch, t)
		charge = 0.0
	velocity.y += 1800.0 * delta
	move_and_slide()
```

**Roblox (Luau):**

```lua
-- StarterCharacterScripts/ClimbSafety (LocalScript). Area entrances are parts tagged "AreaFloor".
local CollectionService = game:GetService("CollectionService")
local RunService = game:GetService("RunService")
local UIS = game:GetService("UserInputService")
local char = script.Parent
local root = char:WaitForChild("HumanoidRootPart") :: BasePart
local hum = char:WaitForChild("Humanoid") :: Humanoid

local highestFloor: BasePart? = nil
for _, part in CollectionService:GetTagged("AreaFloor") do
	(part :: BasePart).Touched:Connect(function(hit)
		if hit:IsDescendantOf(char) and (not highestFloor or part.Position.Y > highestFloor.Position.Y) then
			highestFloor = part
		end
	end)
end

local charge, MAX_CHARGE, MIN_F, MAX_F = 0, 1.2, 40, 120
RunService.Heartbeat:Connect(function(dt)
	if highestFloor and root.Position.Y < highestFloor.Position.Y - 60 then
		root.CFrame = highestFloor.CFrame + Vector3.new(0, 4, 0) -- safe floor: never back to world 1
		root.AssemblyLinearVelocity = Vector3.zero
	end
	if UIS:IsKeyDown(Enum.KeyCode.Space) and hum.FloorMaterial ~= Enum.Material.Air then
		charge = math.min(charge + dt, MAX_CHARGE)
	end
end)

UIS.InputEnded:Connect(function(input)
	if input.KeyCode == Enum.KeyCode.Space and charge > 0 then
		local t = (charge / MAX_CHARGE) ^ 0.6
		local look = root.CFrame.LookVector
		root.AssemblyLinearVelocity = (look * 0.6 + Vector3.yAxis).Unit * (MIN_F + (MAX_F - MIN_F) * t)
		charge = 0
	end
end)
```

Set `Humanoid.JumpPower` to 0 (or remove the Space binding from the default jump) so the charge launch replaces the normal jump.

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class ClimbSafety
{
    public float MinLaunch = 6f, MaxLaunch = 18f, MaxCharge = 1.2f, FallMargin = 12f;
    readonly List<Vector3> _floors = new();   // area entrances reached, in climbing order
    float _charge;

    public void ReachedArea(Vector3 entrance)
    { if (_floors.Count == 0 || entrance.Y > _floors[^1].Y) _floors.Add(entrance); }

    // Returns a respawn point if the player fell below the newest safe floor.
    public Vector3? CheckFall(Vector3 playerPos) =>
        _floors.Count > 0 && playerPos.Y < _floors[^1].Y - FallMargin ? _floors[^1] : null;

    public void HoldCharge(float dt) => _charge = MathF.Min(_charge + dt, MaxCharge);

    public Vector3 ReleaseLaunch(Vector3 aimFlat)
    {
        float t = MathF.Pow(_charge / MaxCharge, 0.6f); _charge = 0;
        var dir = Vector3.Normalize(aimFlat * 0.6f + Vector3.UnitY);
        return dir * (MinLaunch + (MaxLaunch - MinLaunch) * t);
    }
}
```

Relic is a story game, so use only the safe-floor half for long climbs. Skip the launch unless the story needs it.

### Tutorials, third pass: one lesson per wave, hidden in the first puzzle

**The tip:**

- **Breadcrumb lessons across waves.** Show one modal popup per wave, each introducing one thing: fight a wave with the basics, then a wave with a bit more. Don't gate gameplay behind a wall of reading. A shooter: wave 1 teaches left/right shooting; a thrower enemy teaches the dodge roll; a flyer teaches shooting up.
- **Make the tutorial the first puzzle.** In one immaculate example, the first room teaches fire spreading just by letting you play, with no text. Extra controls (skip level, back, menu) arrive across puzzles 1–7, so it never feels like "tutorial time". The new element (missiles) arrives at puzzle 9.
- **Hide it inside level 1.** Don't make tutorial levels 1, 2 and 3. Make the first half of level 1 the tutorial, without calling it that.
- **Teach things more than once.** He was told about illusory walls once, then got completely stuck. Put a pot to attack in front of one, so breaking the pot also breaks the wall.
- **Teach with the world.** A box that blocks progress teaches stomp. Breaking through with particles feels great.
- **Replayable tutorials.** For memory-heavy mechanics (a generator order to remember), let players replay the tutorial whenever they die.
- **Long tutorials can be content.** A rhythm game with very unusual controls makes worlds 1–5 all tutorials, each ending with a fun song. Mid-song checkpoints let casual players finish.
- **Match the tutorial's tone to the game.** A tutorial that makes a simple adding game sound like "the most complicated game in the world" confuses players.
- **NPC talk should start on a button press,** not automatically when you walk up. Don't let players miss most of a key companion's lines.
- **Word tutorials precisely.** "Use the arrow keys" made testers think the arrows redirected the dash.

**How to set it up:**

1. Make a list of `{wave, text, required_action}`. Show the tip when the wave starts, and dismiss it when the action is performed (not on a click).
2. Save which tips were shown, but keep a "replay tutorial" option on the death screen.
3. Tag teach-moments in levels (a pot in front of a fake wall). Count how many times each mechanic is taught, and aim for at least two.

**Godot (GDScript):**

```gdscript
# wave_tutor.gd (autoload "WaveTutor"): one lesson per wave, dismissed by doing it.
extends CanvasLayer
signal lesson_done(action: String)
const LESSONS := [
	{"wave": 1, "text": "Shoot left and right", "action": "shoot"},
	{"wave": 2, "text": "Roll through thrown rocks", "action": "roll"},
	{"wave": 3, "text": "Hold Up to shoot flyers", "action": "shoot_up"},
]
@onready var label: Label = $Panel/Label
var current: Dictionary = {}
var seen: Array[int] = []

func on_wave_started(wave: int, replay := false) -> void:
	for l in LESSONS:
		if l.wave == wave and (replay or not seen.has(wave)):
			current = l
			label.text = l.text
			$Panel.show()
			return
	$Panel.hide()

func _unhandled_input(event: InputEvent) -> void:
	if current.is_empty():
		return
	if event.is_action_pressed(current.action):
		seen.append(int(current.wave))
		lesson_done.emit(current.action)
		current = {}
		$Panel.hide()
```

From the death screen, call `WaveTutor.on_wave_started(wave, true)` to replay a lesson.

**Roblox (Luau):**

```lua
-- StarterPlayerScripts/WaveTutor (LocalScript). WaveStarted is a RemoteEvent fired by the server.
local UIS = game:GetService("UserInputService")
local wave = game.ReplicatedStorage:WaitForChild("WaveStarted") :: RemoteEvent
local gui = script.Parent:WaitForChild("Tutor") :: ScreenGui
local label = gui:WaitForChild("Label") :: TextLabel

local LESSONS = {
	[1] = { text = "Click to shoot left and right", key = Enum.UserInputType.MouseButton1 },
	[2] = { text = "Press Q to roll through rocks", key = Enum.KeyCode.Q },
	[3] = { text = "Hold W to shoot flyers", key = Enum.KeyCode.W },
}
local seen, current = {}, nil

wave.OnClientEvent:Connect(function(n: number, replay: boolean?)
	local l = LESSONS[n]
	if l and (replay or not seen[n]) then
		current = { n = n, key = l.key }
		label.Text = l.text
		gui.Enabled = true
	else
		gui.Enabled = false
	end
end)

UIS.InputBegan:Connect(function(input)
	if current and (input.KeyCode == current.key or input.UserInputType == current.key) then
		seen[current.n] = true
		current = nil
		gui.Enabled = false
	end
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public sealed class Tutor
{
    public record Lesson(int Step, string Text, string Action);
    public readonly List<Lesson> Lessons = new()
    {
        new(1, "Climb: hold toward the ledge", "climb"),
        new(2, "Jump between handholds", "jump"),
        new(3, "Aim before you shoot", "aim"),
    };
    public event Action<string>? Show;
    public event Action? Hide;
    readonly HashSet<int> _seen = new();
    Lesson? _current;

    public void OnStep(int step, bool replay = false)
    {
        _current = Lessons.Find(l => l.Step == step && (replay || !_seen.Contains(step)));
        if (_current != null) Show?.Invoke(_current.Text); else Hide?.Invoke();
    }

    // Call from your input layer with the action name the player just performed.
    public void OnAction(string action)
    {
        if (_current == null || _current.Action != action) return;
        _seen.Add(_current.Step); _current = null; Hide?.Invoke();
    }
}
```

In Relic, call `OnStep` from story triggers (the first ledge, the first gap) instead of from waves. That keeps it to "just that thing", with no gameplay loop.

### Juice and audio details from the third pass

**The tip:**

- **Layer impact sounds on multi-hits.** Popping 14 ticks at once layered 14 pop sounds, and it felt great. Cap the layers so it doesn't clip.
- **Don't parent a bullet's sound to the bullet.** When the projectile is freed before the sound ends, the sound cuts out ("it goes pe"). Play it on a separate pooled player at that position.
- **Block feedback:** when a stop-sign shield blocks a bullet, play a "ding ding ding" and show a VFX.
- **Hover sounds on buttons** make a title screen feel great. A pickup sound, a drop thud and an error sound on things you can't click all add up.
- **Music as a cue.** Music that changes when the day is about to end tells you to get ready to defend. In a clicker, the music stopping tells you to click again.
- **Rotate tracks.** One looping track gets repetitive over long sessions, so move between a few.
- **Match the music's tone to the game.** A disconcerting soundtrack on a cute slime world is funny, but it suits a darker game.
- **Camera shake timed with the SFX and VFX** of an impact feels good.
- **Gun feel:** polish each gun, especially the starting pistol: reload speed, bullet speed and sound.
- **Exaggerate attack animations.** The third hit of a combo is often the weakest.

**How to set it up:**

1. Make an autoload pool of about 16 audio players. `play_at(stream, position)` never parents to the caller.
2. Count plays per stream each frame, and skip beyond a cap (for example 6). Vary pitch slightly on each layer.
3. Keep a playlist that crossfades to the next track every N minutes or on area change.

**Godot (GDScript):**

```gdscript
# sfx.gd (autoload "Sfx"): pooled, detached, layer-capped sounds plus a music rotation.
extends Node
const POOL_SIZE := 16
const LAYER_CAP := 6
var _pool: Array[AudioStreamPlayer2D] = []
var _next := 0
var _plays_this_frame := {}
@export var playlist: Array[AudioStream] = []
var _music := AudioStreamPlayer.new()
var _track := 0

func _ready() -> void:
	for i in POOL_SIZE:
		var p := AudioStreamPlayer2D.new()
		add_child(p)
		_pool.append(p)
	add_child(_music)
	_music.finished.connect(next_track)
	if not playlist.is_empty():
		_music.stream = playlist[0]
		_music.play()

func play_at(stream: AudioStream, pos: Vector2, pitch_jitter := 0.08) -> void:
	var n := int(_plays_this_frame.get(stream, 0))
	if n >= LAYER_CAP:
		return
	_plays_this_frame[stream] = n + 1
	var p := _pool[_next]
	_next = (_next + 1) % POOL_SIZE
	p.stream = stream
	p.global_position = pos
	p.pitch_scale = 1.0 + randf_range(-pitch_jitter, pitch_jitter) + 0.03 * n   # stacked pops rise slightly
	p.play()

func _process(_delta: float) -> void:
	_plays_this_frame.clear()

func next_track() -> void:
	if playlist.is_empty():
		return
	_track = (_track + 1) % playlist.size()
	_music.stream = playlist[_track]
	_music.play()
```

A bullet calls `Sfx.play_at(hit_sound, global_position)` and then `queue_free()`, so the sound survives the bullet.

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Sfx (ModuleScript): detached, layer-capped sounds and a rotating playlist.
local RunService = game:GetService("RunService")
local SoundService = game:GetService("SoundService")
local Sfx = { layerCap = 6 }
local playsThisFrame: { [string]: number } = {}
RunService.Heartbeat:Connect(function() table.clear(playsThisFrame) end)

function Sfx.playAt(soundId: string, position: Vector3)
	local n = playsThisFrame[soundId] or 0
	if n >= Sfx.layerCap then return end
	playsThisFrame[soundId] = n + 1
	local att = Instance.new("Attachment")
	att.WorldPosition = position
	att.Parent = workspace.Terrain       -- not the bullet, so the sound survives it
	local s = Instance.new("Sound")
	s.SoundId = soundId
	s.PlaybackSpeed = 1 + (math.random() - 0.5) * 0.16 + 0.03 * n
	s.Parent = att
	s:Play()
	s.Ended:Once(function() att:Destroy() end)
end

function Sfx.startPlaylist(ids: { string })
	local i = 1
	local music = Instance.new("Sound")
	music.Parent = SoundService
	local function play()
		music.SoundId = ids[i]
		music:Play()
	end
	music.Ended:Connect(function()
		i = i % #ids + 1
		play()
	end)
	play()
end

return Sfx
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

// Engine-agnostic: plug Play into Relic's audio backend (for example OpenAL or NAudio).
public sealed class Sfx
{
    public int LayerCap = 6;
    public Action<string, Vector3, float>? Play;   // (clip, position, pitch)
    readonly Dictionary<string, int> _playsThisFrame = new();
    readonly Random _rng = new();

    public void PlayAt(string clip, Vector3 pos)
    {
        int n = _playsThisFrame.GetValueOrDefault(clip);
        if (n >= LayerCap) return;
        _playsThisFrame[clip] = n + 1;
        float pitch = 1f + ((float)_rng.NextDouble() - 0.5f) * 0.16f + 0.03f * n;
        Play?.Invoke(clip, pos, pitch);   // owned by the audio system, never by the projectile
    }

    public void EndFrame() => _playsThisFrame.Clear();
}

public sealed class Playlist
{
    public List<string> Tracks = new(); int _i;
    public string Next() { _i = (_i + 1) % Tracks.Count; return Tracks[_i]; }
}
```

### Trailers, capsules and Steam pages: third-pass notes

**The tip:**

- **Show a payoff moment.** A dice-and-cards trailer cut to the beat had no "huge payoff moment". Show big combos and multipliers going off, and sell the fantasy of playing.
- **Less mechanics, more fantasy.** Tell a story in the trailer. Use camera motion and framing (pans, zooms) to highlight moments. A mechanic's limitation ("he can only know four things") can read as restrictive out of context. Show mechanics a newcomer wouldn't guess: a portal teacher reads as time travel.
- **Cut bosses in quick succession** ("look at all the tough bosses you're going to deal with"). Keep the first clip short. Avoid two clips in a row from the same environment. Add a montage of distinct environments to sell exploration, and a story shot with a character.
- **Show the genre early.** One roguelike trailer looked like a visual novel for too long, and its capsule didn't say "platformer". Viewers should know what the game is at a glance.
- **Screenshots should show things not in the trailer** (a new tileset), so viewers think "there's even more".
- **The trailer's job is to get people to try the demo.** Common mistakes: not getting to the action, not showing enough, and not making viewers curious.
- **Make gameplay look as fun as it feels.** When the trailer is the only disconnect, "you've done the hard part".
- **Trailers need sound effects,** not just music.
- **Spectacle sells.** Throwing a plane at a plane, or parrying the water, is great trailer material, even if it isn't the best design philosophy.
- **Key art composition:** make the hero object (a living sword) the focus, give it motion, put broken enemies around it, and show characters reaching for it to sell that it acts on its own.
- **Streamers:** if your game is visually appealing and its start is convincing, get it in front of streamers who will showcase it well. "The people who would like this game just need to know it exists."
- **Polish first.** Polish the movement and the core loop first; the trailer will naturally showcase it. Strong art is a commercial asset: the capsule and screenshots drive wishlists.

**How to set it up (trailer capture tools):**

1. Add a dev hotkey that hides the HUD.
2. Add a slow-motion toggle (Engine time scale 0.25) for capture.
3. Add a free camera (detach and fly) for pans and zooms.
4. Record at the game's native resolution with game audio and SFX on.

**Godot (GDScript):**

```gdscript
# trailer_tools.gd (autoload, dev builds only): hide HUD, slow-mo, free camera.
extends Node
@export var hud_group := "hud"
var free_cam: Camera2D
var slow := false

func _unhandled_input(event: InputEvent) -> void:
	if not OS.is_debug_build():
		return
	if event.is_action_pressed("dev_hide_hud"):           # map to F1
		for n in get_tree().get_nodes_in_group(hud_group):
			n.visible = not n.visible
	elif event.is_action_pressed("dev_slowmo"):           # F2
		slow = not slow
		Engine.time_scale = 0.25 if slow else 1.0
	elif event.is_action_pressed("dev_freecam"):          # F3
		_toggle_free_cam()

func _toggle_free_cam() -> void:
	if free_cam:
		free_cam.queue_free()
		free_cam = null
		return
	var current := get_viewport().get_camera_2d()
	free_cam = Camera2D.new()
	get_tree().current_scene.add_child(free_cam)
	free_cam.global_position = current.global_position if current else Vector2.ZERO
	free_cam.make_current()

func _process(delta: float) -> void:
	if free_cam:
		var real_dt := delta / maxf(Engine.time_scale, 0.01)   # move at normal speed during slow-mo
		var dir := Input.get_vector("left", "right", "up", "down")
		free_cam.global_position += dir * 400.0 * real_dt
		if Input.is_action_pressed("dev_zoom_in"):
			free_cam.zoom *= 1.0 + real_dt
```

**Roblox (Luau):**

```lua
-- StarterPlayerScripts/TrailerTools (LocalScript). Only enable for your own UserId.
local Players = game:GetService("Players")
local UIS = game:GetService("UserInputService")
local RunService = game:GetService("RunService")
local player = Players.LocalPlayer
local DEV_IDS = { [123456789] = true } -- replace with your UserId
if not DEV_IDS[player.UserId] then return end

local camera = workspace.CurrentCamera
local freeCam = false

UIS.InputBegan:Connect(function(input, processed)
	if processed then return end
	if input.KeyCode == Enum.KeyCode.F1 then
		for _, gui in player.PlayerGui:GetChildren() do
			if gui:IsA("ScreenGui") then gui.Enabled = not gui.Enabled end
		end
	elseif input.KeyCode == Enum.KeyCode.F3 then
		freeCam = not freeCam
		camera.CameraType = if freeCam then Enum.CameraType.Scriptable else Enum.CameraType.Custom
	end
end)

RunService.RenderStepped:Connect(function(dt)
	if not freeCam then return end
	local move = Vector3.zero
	if UIS:IsKeyDown(Enum.KeyCode.I) then move += Vector3.new(0, 0, -1) end
	if UIS:IsKeyDown(Enum.KeyCode.K) then move += Vector3.new(0, 0, 1) end
	if UIS:IsKeyDown(Enum.KeyCode.J) then move += Vector3.new(-1, 0, 0) end
	if UIS:IsKeyDown(Enum.KeyCode.L) then move += Vector3.new(1, 0, 0) end
	camera.CFrame = camera.CFrame * CFrame.new(move * 20 * dt)
end)
```

Roblox has no global time scale. For slow motion, slow your own systems: animation `AdjustSpeed(0.25)` and your custom movement code.

**C# (Relic Engine):**

```csharp
using System.Numerics;

public sealed class TrailerTools
{
    public bool HudVisible = true, FreeCam, SlowMo;
    public Vector3 FreeCamPos;
    public float TimeScale => SlowMo ? 0.25f : 1f;   // multiply your game dt by this, not the UI dt

    public void ToggleHud() => HudVisible = !HudVisible;
    public void ToggleSlowMo() => SlowMo = !SlowMo;
    public void ToggleFreeCam(Vector3 currentCamPos) { FreeCam = !FreeCam; FreeCamPos = currentCamPos; }

    // Use unscaled dt so the camera moves at normal speed during slow motion.
    public void TickFreeCam(float unscaledDt, Vector3 inputDir, float speed = 8f)
    { if (FreeCam) FreeCamPos += inputDir * speed * unscaledDt; }
}
```

For Relic's boat-at-sea level, a slow-motion free camera across the waves makes an easy cinematic trailer shot.

### Giving and taking feedback, learning and staying motivated

**The tip:**

- **Make critique specific.** "It bothers me that it's not aligned to the pixel grid" is useful, because the developer can fix it or decide those players aren't their audience. "The presentation isn't good enough" isn't. His three-part test from chat: good advice is easy to understand, true (objective), and the listener knows how to implement it from the start.
- **"Should have" is a weasel word.** Say what *could* improve the game. Making art, a story and a possession mechanic in 10 days is already more than you could expect from a jam.
- **Genuine positive feedback matters.** "Positive feedback tells you you're moving in the right direction." Learn to separate politeness from real praise.
- **Don't take genre feedback from non-players.** "Never make a game for people who won't play it." He keeps his feedback on tactical shooters to technical and aesthetic points.
- **Reference, don't compare.** Ask "they did this; is it a good decision; how would it affect *my* gameplay?", rather than "they did it better than me".
- **Play games and think about them.** Mindless play doesn't make you a better designer; reflecting on what you play does.
- **The learning-guide method:** read a guide's questions *before* a tutorial, do the tutorial and its project, then answer the questions to prove you learned. Brackeys' Godot tutorial is still great for beginners.
- **Join a game jam next.** For someone who has finished a Flappy Bird clone: the deadline stops you cycling forever, and people are prompted to give feedback.
- **itch.io jam karma.** Rating games earns "coolness", and karma is coolness reduced by the ratings you've received. Don't rush ratings: you can get flagged and disqualified. Hosts read your comments, not just your karma, so leave helpful, non-judgemental criticism.
- **You are the max-skill player of your own game.** Early sections are the hardest to judge because you understand every mechanic, which is why jam games are almost always too hard. Your flow state isn't theirs.
- **Motivation works like stamina.** It drains over the day and the week, refills with rest, and can be trained up over time.
- **Imposter syndrome:** everyone has strengths. One person's design is strong and their art is weaker; another's is the reverse. Keep developing the weaker side.
- **Lore bible:** keep one, so narration feels intentional and you never need to retcon.
- **Version control** lets you restore any past state (handy for showing your progress).
- **Test your stream or recording setup** on an unlisted stream first.

**How to set up playtest telemetry (find frustration without asking):**

1. Log every death and quit with the room ID, the time in the room and the cause.
2. Dump to CSV at the end of the session, and sort by deaths per room.
3. Rooms where testers quit, or die more than about 5 times, are where to look for unfairness.

**Godot (GDScript):**

```gdscript
# playtest_log.gd (autoload "Playtest"): deaths and quits per room, written to user://playtest.csv
extends Node
var rows: Array[String] = []
var room := "start"
var room_enter_time := 0.0

func enter_room(room_id: String) -> void:
	room = room_id
	room_enter_time = Time.get_ticks_msec() / 1000.0

func death(cause: String) -> void:
	_log("death", cause)

func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_CLOSE_REQUEST:
		_log("quit", "")
		_save()

func _log(kind: String, cause: String) -> void:
	var t := Time.get_ticks_msec() / 1000.0 - room_enter_time
	rows.append("%s,%s,%.1f,%s" % [kind, room, t, cause])

func _save() -> void:
	var f := FileAccess.open("user://playtest.csv", FileAccess.WRITE)
	f.store_line("kind,room,seconds_in_room,cause")
	for r in rows:
		f.store_line(r)
	print("Playtest log: %d events -> %s" % [rows.size(), ProjectSettings.globalize_path("user://playtest.csv")])
```

**Roblox (Luau):**

```lua
-- ServerScriptService/PlaytestLog (Script): logs deaths per room to the output and a DataStore.
local Players = game:GetService("Players")
local DataStoreService = game:GetService("DataStoreService")
local store = DataStoreService:GetDataStore("PlaytestLog_v1")
local counts: { [string]: number } = {}

local function roomOf(char: Model): string
	return char:GetAttribute("Room") or "unknown" -- set this from your room trigger parts
end

Players.PlayerAdded:Connect(function(plr)
	plr.CharacterAdded:Connect(function(char)
		local hum = char:WaitForChild("Humanoid") :: Humanoid
		hum.Died:Connect(function()
			local key = roomOf(char)
			counts[key] = (counts[key] or 0) + 1
			print(`[Playtest] death in {key} (total {counts[key]})`)
		end)
	end)
end)

game:BindToClose(function()
	for room, n in counts do
		pcall(function()
			store:UpdateAsync(room, function(old) return (old or 0) + n end)
		end)
	end
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed class PlaytestLog
{
    readonly List<string> _rows = new();
    string _room = "start"; DateTime _enter = DateTime.UtcNow;

    public void EnterRoom(string id) { _room = id; _enter = DateTime.UtcNow; }
    public void Death(string cause) => Log("death", cause);
    public void Quit() { Log("quit", ""); Save(); }

    void Log(string kind, string cause) =>
        _rows.Add($"{kind},{_room},{(DateTime.UtcNow - _enter).TotalSeconds:0.0},{cause}");

    public void Save(string path = "playtest.csv")
    {
        File.WriteAllLines(path, new[] { "kind,room,seconds_in_room,cause" }.Concat(_rows));
        Console.WriteLine($"[Playtest] {_rows.Count} events -> {Path.GetFullPath(path)}");
    }
}
```

In Relic, log story-scene skips as well as deaths. They show where players lose interest.

### Third pass on the Silksong and let's-play streams: runbacks, resources and world design

**The tip:** The third scan also covered the 15 let's-play and jam-countdown streams (Silksong, House of Ashes):

- **"That's not difficult, that's annoying."** One Silksong boss made him run back through a long path, clear a gauntlet and relearn the boss every attempt. "The individual fights are not even particularly difficult. It's doing it all in one string." Player frustration is valid feedback. Runbacks disproportionately punish lower-skill players, so keep some stakes without the "instant salty runback". When the runback is harder than the boss, it's too much. He says penalties like Silksong's maggot water won't be in Isidora's Edge.
- **Don't make tools cost the heal resource.** When a tool spends the same silk you heal with, players stop using it. A chat suggestion he liked: always keep a minimum of two charges that regenerate.
- **Hold dash to run.** Silksong's sprint-after-dash beats spamming dash as in Hollow Knight, and he's considering it for Isidora. He also wants to keep i-frames minimal in Isidora.
- **"Open" means the number of paths to a goal.** In Hollow Knight, the City can be reached through Fungal Wastes, Deepnest or the Resting Grounds. Hollow Knight's openness is his guiding principle for Isidora's world design.
- **Wave rooms are cheaper than bosses.** Gauntlet rooms test combat differently from bosses, and "you can only make so many boss fights". The problem is overuse.
- **Introduce a new enemy safely.** Show it alone in a non-threatening spot, then mix it into areas with other enemies. That feels completely fair.
- **Hitboxes must match the art.** A boss whose hitbox is bigger than it looks (you can't duck under it) feels unfair. Very forgiving boss hitboxes made one fight feel amazing ("got away with murder"), but made another too easy.
- **Telegraph everything.** Bosses that reposition without tells, contact damage from a boss jumping into its attack, and a brand-new attack at low HP that one-shots you before you can learn it all feel bad.
- **Beginner bug: despawn your projectiles.** Otherwise hundreds pile up and the game becomes unplayable.
- **Heal feedback:** pop a green number showing how much you healed. **Tween UI everywhere**; an auto-save icon that just appears looks hand-placed.
- **Give systems in-world reasons.** Hornet's hunter's journal makes recording enemies part of her identity as a huntress, and rewards completion (a bigger tool pouch).
- **Other notes:**
  - Silk eaters fix the corpse run, which otherwise discourages exploration.
  - Low controller battery causes stick drift.
  - He sends Hollow Knight and Undertale tracks to his composer as references, and uses Silksong's dash sound as his reference for Isidora's dash.
  - Don't put the same text in a video's title and thumbnail.
  - He prefers high-level APIs, because low-level work distracts from the game.
  - Don't force work when you can't focus.
  - A design framework lets you decide quickly ("you can rationalise just about any decision").
  - High-level architecture (tidy node trees) matters.
- **Unverified Steam rule of thumb he heard:** about 1,000 wishlists before the algorithm does anything, and about 7,000 to appear in Upcoming.

**How to set it up:**

1. Boss-door checkpoint: once the player has reached a boss, respawn them at the arena door on death. Skip the gauntlet on retries.
2. Give tools their own regenerating charges with a floor (for example 2), separate from the heal resource.
3. Give every projectile a lifetime and an off-screen despawn.
4. Spawn a floating green "+N" when the player heals.

**Godot (GDScript):**

```gdscript
# boss_retry.gd (autoload "BossRetry"): skip runbacks once a boss has been reached.
extends Node
var reached := {}            # boss_id -> respawn position at the arena door
var gauntlet_cleared := {}   # boss_id -> true

func reached_boss_door(boss_id: String, door_pos: Vector2) -> void:
	reached[boss_id] = door_pos

func cleared_gauntlet(boss_id: String) -> void:
	gauntlet_cleared[boss_id] = true

func respawn_point(default_bench: Vector2, last_boss: String) -> Vector2:
	return reached.get(last_boss, default_bench)

func should_spawn_gauntlet(boss_id: String) -> bool:
	return not gauntlet_cleared.has(boss_id)

# tool_charges.gd: tools never spend the heal resource.
# @export var min_charges := 2
# @export var max_charges := 5
# @export var regen_seconds := 6.0
# var charges := 2
# var _t := 0.0
# func _process(delta: float) -> void:
# 	if charges < min_charges:
# 		_t += delta
# 		if _t >= regen_seconds:
# 			_t = 0.0
# 			charges += 1

# projectile.gd: lifetime plus despawn when off screen.
# @export var lifetime := 4.0
# func _ready() -> void:
# 	get_tree().create_timer(lifetime).timeout.connect(queue_free)
# 	var n := VisibleOnScreenNotifier2D.new()
# 	add_child(n)
# 	n.screen_exited.connect(queue_free)
```

**Roblox (Luau):**

```lua
-- ServerScriptService/BossRetry (ModuleScript)
local BossRetry = { reached = {}, cleared = {} } :: any

function BossRetry.reachedBossDoor(player: Player, bossId: string, door: CFrame)
	BossRetry.reached[player] = BossRetry.reached[player] or {}
	BossRetry.reached[player][bossId] = door
	player:SetAttribute("LastBoss", bossId)
end

function BossRetry.respawnCFrame(player: Player, bench: CFrame): CFrame
	local last = player:GetAttribute("LastBoss")
	local doors = BossRetry.reached[player]
	return (doors and last and doors[last]) or bench
end

function BossRetry.clearedGauntlet(bossId: string) BossRetry.cleared[bossId] = true end
function BossRetry.shouldSpawnGauntlet(bossId: string): boolean return not BossRetry.cleared[bossId] end

game:GetService("Players").PlayerRemoving:Connect(function(p) BossRetry.reached[p] = nil end)

-- Projectiles: always give them a lifetime.
function BossRetry.fireProjectile(template: BasePart, cf: CFrame, lifetime: number?)
	local p = template:Clone()
	p.CFrame = cf
	p.Parent = workspace
	game:GetService("Debris"):AddItem(p, lifetime or 4)
	return p
end

return BossRetry
```

Hook `respawnCFrame` into `player.CharacterAdded`. Move the character with `PivotTo` once it loads.

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class BossRetry
{
    readonly Dictionary<string, Vector3> _doors = new();
    readonly HashSet<string> _gauntletCleared = new();
    public string? LastBoss;

    public void ReachedBossDoor(string bossId, Vector3 door) { _doors[bossId] = door; LastBoss = bossId; }
    public void ClearedGauntlet(string bossId) => _gauntletCleared.Add(bossId);
    public bool ShouldSpawnGauntlet(string bossId) => !_gauntletCleared.Contains(bossId);
    public Vector3 RespawnPoint(Vector3 checkpoint) =>
        LastBoss != null && _doors.TryGetValue(LastBoss, out var d) ? d : checkpoint;
}

public sealed class Projectile
{
    public Vector3 Position, Velocity; public float Life = 4f; public bool Dead;
    public void Tick(float dt, Func<Vector3, bool> isOnScreen)
    {
        Position += Velocity * dt; Life -= dt;
        if (Life <= 0 || !isOnScreen(Position)) Dead = true;   // remove Dead projectiles every frame
    }
}
```

Relic has no gameplay loop, so use only `RespawnPoint` for set-piece fights and climbs. A failed story beat restarts at its door, not at the last chapter save.

## Game jams and devlogs

### Script your devlogs in three steps (scripted ones got about 5× the views)

**The tip:** Across his own channel, his 15 scripted devlogs averaged about 45k views and his 9 unscripted ones about 9k. His three-step method: **(1) Outline:** bullet every update, funny bug and joke. **(2) Define the flow:** reorder the bullets and write the *transitions*, so the video has one through-line instead of reading like a checklist. **(3) Write it word for word by talking out loud.** Riff, then write down what sounded good, so you don't sound like you're reading an essay. Pick a format. A **showcase** covers a feature (why it was needed, what you learned, how you built it, the bugs, the result). A **story** narrates the development (his slopes video). Blending the two works best. Do the outline step after every big task: if it produces enough interesting bullets, that's a video (the hitbox video surprised him). **Show your game on screen constantly**, because "more gameplay footage" is the #1 comment. Match footage to narration, or use B-roll. Get footage by **checking out old commits** after writing the script, instead of recording constantly. Study other creators like game studies: Jonas Tyroller writes for three audiences (fans, devs, general gamers), Sebastian Lague shows that technical depth is fine, and Internet Shaquille's "confusing groceries" format inspired his Game Dev Secrets series. Your first devlogs will be bad. Keep practising, and ignore the gatekeeping. Keep devlogs to demo content, to avoid spoilers and keep expectations accurate.

**How to set it up:**

1. After each big task, run the outline generator below (it lists your commits since the last devlog), then add the bugs and jokes.
2. Reorder the bullets and write one transition sentence between each pair.
3. Record yourself riffing on each section, then write the script from the recording.
4. Make a shot list from the script. For each shot, find the commit (or tag) to check out for footage.

**Godot (GDScript):**

```gdscript
# devlog_outline.gd — EditorScript: turns commits since the last devlog tag into an outline file.
@tool
extends EditorScript
const LAST_TAG := "devlog-12"

func _run() -> void:
	var out := []
	OS.execute("git", ["log", "--reverse", "--pretty=format:%h %s", LAST_TAG + "..HEAD"], out)
	var lines := str(out[0]).split("\n", false) if out.size() > 0 else PackedStringArray()
	var f := FileAccess.open("res://docs/devlog_outline.md", FileAccess.WRITE)
	f.store_line("# Devlog outline (since %s)\n\n## 1. Bullets (add bugs + jokes)" % LAST_TAG)
	for l in lines:
		f.store_line("- " + l)
	f.store_line("\n## 2. Flow + transitions\n\n## 3. Script (riffed aloud)\n\n## Shot list (commit to check out per shot)")
	print("Outline written with %d commits" % lines.size())
```

**Roblox (Luau):**

```lua
-- Command bar: build a devlog outline from the DevLog StringValue notes (see the motivation entry).
local log = game.ServerStorage:FindFirstChild("DevLog")
local since = "2026-11-01"
local outline = { "# Devlog outline since " .. since, "## 1. Bullets" }
if log then
	for line in string.gmatch(log.Value, "[^\n]+") do
		local date = string.match(line, "%d%d%d%d%-%d%d%-%d%d")
		if date and date >= since then table.insert(outline, line) end
	end
end
table.insert(outline, "## 2. Flow + transitions")
table.insert(outline, "## 3. Script")
table.insert(outline, "## Shot list")
print(table.concat(outline, "\n"))
```

**C# (Relic Engine):**

```csharp
using System.Diagnostics;
using System.IO;
using System.Text;

public static class DevlogOutline
{
    public static void Write(string repo, string lastTag, string outFile)
    {
        var psi = new ProcessStartInfo("git", $"log --reverse --pretty=format:\"%h %s\" {lastTag}..HEAD")
        { WorkingDirectory = repo, RedirectStandardOutput = true, UseShellExecute = false };
        using var p = Process.Start(psi)!;
        string commits = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        var sb = new StringBuilder($"# Devlog outline (since {lastTag})\n\n## 1. Bullets\n");
        foreach (var line in commits.Split('\n', System.StringSplitOptions.RemoveEmptyEntries)) sb.AppendLine("- " + line.Trim());
        sb.AppendLine("\n## 2. Flow + transitions\n\n## 3. Script\n\n## Shot list");
        File.WriteAllText(outFile, sb.ToString());
    }
}
```

### Jam ideation: throw out the first idea (and its subversion)

**The tip:** His brainstorming rules, collected across about ten jams. **Discard your first idea, and the obvious subversion of it too.** For VimJam's "On the Edge", half the entries made "on the edge of being fired by your boss". For Ben Bonk's "Two Sides", many made world-flip puzzle platformers. For "Roll of the Dice", he skipped board games and D&D and made a horror game. **Invert the theme** (the 2025 winners included a procrastination monkey for "Just Get Started"). **Play to your background and strengths**: he programmed Halo Infinite's final boss, so his VimJam game was a real boss fight; his software background turned "Built to Scale" into a QA-worker spot-the-difference game. **Draw on recent inspiration** (an anomaly-spotting horror game). **Combine two themes** when a jam offers several. **Build the theme into the structure, not a tuning value.** "7 seconds per level" for the theme "Seven" is a number you'll want to tune, so he used 7 princes (the seven deadly sins), 7 days and 7 actions a day. **Use wildcards as twists** (failure is progress → an anti-dating sim where you make every prince lose interest; minigames rigged in your favour so you must fail on purpose). **Theme puns can be mechanics** (damage only from the sword's *tip*, like Marth's tipper). In an art-kit jam, **take the concept from the kit**. Light extra note from his Squid Game analysis: deliberate unfairness can carry a theme, and a rule set can be "fair" yet thematically unfair. When ideation stalls or panic hits, step away, breathe, then commit.

**How to set it up:**

1. Set a 10-minute timer and write every idea. Cross out the first one and anything half the jam will make.
2. For each remaining idea, write the "theme in structure" version (counts, rules, win condition) instead of a tuning number.
3. Pick the idea that matches a skill you already have. Write the core mechanic in one sentence, then start.

**Godot (GDScript):**

```gdscript
# theme_structure.gd — keep theme-defining constants separate from tuning values.
# Theme constants are part of the design and never change. Tuning lives in a Resource you tweak freely.
class_name ThemeStructure
extends RefCounted
const PRINCE_COUNT := 7          # theme "Seven": structure
const DAYS := 7
const ACTIONS_PER_DAY := 7

# tuning.tres (a Resource with exported vars) holds what you tune:
#   @export var minigame_duration := 18.0
#   @export var interest_loss_per_fail := 12
static func is_week_over(day: int) -> bool:
	return day >= DAYS
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Shared/ThemeStructure: theme constants (design) vs tuning (tweakable).
local ThemeStructure = table.freeze({
	PRINCE_COUNT = 7,
	DAYS = 7,
	ACTIONS_PER_DAY = 7,
})
-- Tuning goes in GameSettings (see "easier to build on top of"): minigame duration, interest loss, etc.
return ThemeStructure
```

**C# (Relic Engine):**

```csharp
public static class ThemeStructure
{
    public const int PrinceCount = 7, Days = 7, ActionsPerDay = 7;      // the theme, baked into structure
}

public sealed class Tuning                                              // load from JSON; tweak freely
{
    public float MinigameDuration { get; set; } = 18f;
    public int InterestLossPerFail { get; set; } = 12;
}
```

### Jam time management: component list, time-boxing, non-negotiables, cut order

**The tip:** His jam schedule rules. **List the components up front**: about 10 core systems plus a tutorial, title screen and audio. **Time-box the jam to avoid burnout.** He tried GMTK 2024 in 4 hours, failed, and finished in 8. **Spend half the time on systems and half on content**, because content *is* the gameplay. **Make the core character and movement fun first**, or the game can't be good. When he was sick for GMTK 2021, he scoped to 5 puzzle levels and **finished the level design the first night**, so an uploadable loop existed before any art or juice. **Do the non-negotiables early**: builds, test builds, fixing major bugs, and itch page assets (about 2 hours). **Whatever you make early stays forever** (placeholder prompts become final text), so make it acceptable the first time. Speed tricks: buy a cheap itch asset (under a minute) instead of drawing, don't spend 15 minutes choosing environment packs, and convert tilesets to the autotile format you already know. **Panic-cut order**: audio first, then the tutorial becomes a text blurb, then the game shrinks to one stage. **Writing takes far longer than you think**: his "Seven" dating sim needed about 50 pages of dialogue, more than the code and art combined. Sound went in 6 hours before the deadline, buggy, and the endings broke. Estimate writing time separately. A jam game that did well, plus feedback you already agreed with, is a good seed for a full game.

**How to set it up:**

1. Write the component list with an hour estimate each. Mark the non-negotiables (export + upload + itch page).
2. Set up export and an upload script on day 1 (Godot: `godot --headless --export-release "Web" builds/web/index.html`, then `butler push builds/web you/game:html5`).
3. Check the cut tracker at each meal. When estimates exceed the hours left, cut in the preset order.

**Godot (GDScript):**

```gdscript
# jam_plan.gd — autoload or EditorScript: remaining work vs hours left, with a preset cut order.
extends Node
var tasks := [
	{"name": "builds + itch page", "hours": 2.0, "must": true, "done": false},
	{"name": "player movement feel", "hours": 4.0, "must": true, "done": true},
	{"name": "core mechanic", "hours": 6.0, "must": true, "done": false},
	{"name": "5 levels", "hours": 6.0, "must": true, "done": false},
	{"name": "audio", "hours": 3.0, "must": false, "done": false, "cut_rank": 1},
	{"name": "interactive tutorial", "hours": 2.0, "must": false, "done": false, "cut_rank": 2},
	{"name": "extra stages", "hours": 5.0, "must": false, "done": false, "cut_rank": 3},
]

func report(hours_left: float) -> void:
	var open := tasks.filter(func(t): return not t.done)
	var need := 0.0
	for t in open:
		need += t.hours
	print("Need %.1f h, have %.1f h" % [need, hours_left])
	var cuttable := open.filter(func(t): return not t.must)
	cuttable.sort_custom(func(a, b): return a.cut_rank < b.cut_rank)
	for t in cuttable:
		if need <= hours_left:
			break
		need -= t.hours
		print("CUT (or shrink): ", t.name)
```

**Roblox (Luau):**

```lua
local tasks = {
	{ name = "publish + game page", hours = 2, must = true, done = false },
	{ name = "core mechanic", hours = 6, must = true, done = false },
	{ name = "audio", hours = 3, must = false, done = false, cutRank = 1 },
	{ name = "interactive tutorial", hours = 2, must = false, done = false, cutRank = 2 },
	{ name = "extra stages", hours = 5, must = false, done = false, cutRank = 3 },
}
local function report(hoursLeft: number)
	local need, cuttable = 0, {}
	for _, t in tasks do
		if not t.done then
			need += t.hours
			if not t.must then table.insert(cuttable, t) end
		end
	end
	table.sort(cuttable, function(a, b) return a.cutRank < b.cutRank end)
	print(string.format("Need %d h, have %d h", need, hoursLeft))
	for _, t in cuttable do
		if need <= hoursLeft then break end
		need -= t.hours
		print("CUT (or shrink):", t.name)
	end
end
report(10)
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Linq;

public sealed record JamTask(string Name, float Hours, bool Must, bool Done = false, int CutRank = 0);

public static class JamPlan
{
    public static IEnumerable<string> CutsNeeded(IReadOnlyList<JamTask> tasks, float hoursLeft)
    {
        float need = tasks.Where(t => !t.Done).Sum(t => t.Hours);
        foreach (var t in tasks.Where(t => !t.Done && !t.Must).OrderBy(t => t.CutRank))
        {
            if (need <= hoursLeft) yield break;
            need -= t.Hours;
            yield return t.Name;
        }
    }
}
```

### Design for jam players (they quit fast)

**The tip:** Jam players give your game a few minutes, so design for that. **Make the level before the boss trivial and add checkpoints** (the boss is the point), and give the boss **hidden mercy HP** (see the combat section). **Surface the theme early.** His Ben Bonk game placed 9th overall but scored low on theme, because the twist (the enemies were innocent, so replay as a pacifist) came at the end and players quit before it. **Err easier**, because the designer is always the best player (his tower defense and horror forest both ran too hard). **Tell players the hidden rules** (more money if the guest falls asleep), and add a hint line on the game-over screen ("it only moves when you're not looking"). **Tutorial with personality**: text in the controlled character's voice ("press R if *we* get stuck"), a conversational NPC instead of a text blurb, button prompts that hover above the player until pressed, or a tutorial that "takes over" the manager ("I'm in control now") with each prompt advancing on action. **A playful title screen** (characters walk toward the hovered button and away when it's unhovered). Unlock an **endless mode after the win**, and add a hard mode when playtesters ask. **Ask a genre enthusiast to play, and listen**: his puzzle-loving tester said level 5 was bad, and he was right. Playtest after day 1. That's how he found dragging customers in his hotel tower defense, which kept players busy after building their towers.

**How to set it up:**

1. Play your first 3 minutes as a stranger. Does the theme appear? Is the first challenge easy? Is there a checkpoint before the hard part?
2. Add a game-over hint pool (one random tip per death).
3. Add hover prompts that disappear once the player performs the action.

**Godot (GDScript):**

```gdscript
# action_prompt.gd — Label above the player that hides once the action is performed.
# Add as a child of the player; set `action` and `text` in the inspector.
extends Label
@export var action: StringName = &"jump"
@export var bob_height := 3.0
var _t := 0.0

func _process(delta: float) -> void:
	_t += delta
	position.y = -40.0 + sin(_t * 4.0) * bob_height
	if Input.is_action_just_pressed(action):
		var tw := create_tween()
		tw.tween_property(self, "modulate:a", 0.0, 0.25)
		tw.tween_callback(queue_free)
		set_process(false)

# game_over.gd: one random hint per death
const HINTS := ["It only moves when you're not looking.", "Throw the die, then turn off your light."]
func hint() -> String:
	return HINTS[randi() % HINTS.size()]
```

**Roblox (Luau):**

```lua
-- LocalScript: a BillboardGui prompt over the character that fades out once the action happens.
local UIS = game:GetService("UserInputService")
local TweenService = game:GetService("TweenService")
local char = game.Players.LocalPlayer.Character or game.Players.LocalPlayer.CharacterAdded:Wait()

local gui = Instance.new("BillboardGui")
gui.Size = UDim2.fromOffset(160, 40); gui.StudsOffset = Vector3.new(0, 3.5, 0); gui.AlwaysOnTop = true
gui.Adornee = char:WaitForChild("Head"); gui.Parent = char
local label = Instance.new("TextLabel")
label.Size = UDim2.fromScale(1, 1); label.BackgroundTransparency = 1
label.Text = "Press SPACE to jump"; label.TextScaled = true; label.TextColor3 = Color3.new(1, 1, 1)
label.Parent = gui

local conn
conn = UIS.InputBegan:Connect(function(input, gp)
	if gp or input.KeyCode ~= Enum.KeyCode.Space then return end
	conn:Disconnect()
	TweenService:Create(label, TweenInfo.new(0.25), { TextTransparency = 1 }):Play()
	task.delay(0.3, function() gui:Destroy() end)
end)
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public sealed class ActionPrompt
{
    public string Action, Text; public float Alpha = 1f; public bool Done;
    float _t, _fade;
    public ActionPrompt(string action, string text) { Action = action; Text = text; }

    // Call each frame; returns the draw offset above the player. Draw Text at playerPos + offset with Alpha.
    public Vector3 Tick(float dt, Func<string, bool> justPressed)
    {
        _t += dt;
        if (!Done && justPressed(Action)) Done = true;
        if (Done) { _fade += dt; Alpha = MathF.Max(0f, 1f - _fade / 0.25f); }
        return new Vector3(0f, 2.2f + MathF.Sin(_t * 4f) * 0.05f, 0f);
    }
    public bool CanRemove => Done && Alpha <= 0f;
}
```

### Build a reusable cutscene manager (cutscenes eat jam hours)

**The tip:** In his Ben Bonk jam, cutscenes took hours, and in GMTK 2021 he ran the ending cutscene "on timers", which was hacky but worked. His lesson: build a **reusable cutscene manager** once and carry it into every jam. A cutscene is a list of steps (move actor, say line, wait, camera to, play animation, fade) run one after another. Also bring a cinematic-boss rule from the relay jam: **switch the music for the cinematic moment and sync dramatic beats to the music.**

**How to set it up:**

1. Write a runner that takes an array of step dictionaries and `await`s each one.
2. Each step type is one small function. Add types only when a cutscene needs them.
3. Freeze player input while it runs. Give it a skip button for replays.

**Godot (GDScript):**

```gdscript
# cutscene.gd — autoload "Cutscene". Usage:
#   await Cutscene.play([
#     {"type": "move", "node": $Boss, "to": Vector2(400, 200), "time": 1.5},
#     {"type": "say", "who": "Boss", "text": "You came back..."},
#     {"type": "camera", "to": Vector2(400, 180), "time": 0.8},
#     {"type": "wait", "time": 0.5},
#     {"type": "anim", "player": $Boss/AnimationPlayer, "name": "roar"},
#   ])
extends Node
signal finished
var running := false
var skip_requested := false

func play(steps: Array) -> void:
	running = true
	skip_requested = false
	get_tree().call_group("player", "set_input_enabled", false)
	for s in steps:
		if skip_requested:
			break
		await _run_step(s)
	get_tree().call_group("player", "set_input_enabled", true)
	running = false
	finished.emit()

func _run_step(s: Dictionary) -> void:
	match s.type:
		"wait":
			await get_tree().create_timer(s.time).timeout
		"move":
			var tw := create_tween()
			tw.tween_property(s.node, "global_position", s.to, s.time)
			await tw.finished
		"camera":
			var cam := get_viewport().get_camera_2d()
			var tw := create_tween()
			tw.tween_property(cam, "global_position", s.to, s.time)
			await tw.finished
		"anim":
			s.player.play(s.name)
			await s.player.animation_finished
		"say":
			DialogueBox.show_line(s.who, s.text)       # your dialogue autoload (replace with yours)
			await DialogueBox.line_finished

func _unhandled_input(e: InputEvent) -> void:
	if running and e.is_action_pressed("pause"):
		skip_requested = true
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Shared/Cutscene (client). Steps run in order; each yields until done.
local TweenService = game:GetService("TweenService")
local Cutscene = {}

local handlers = {
	wait = function(s) task.wait(s.time) end,
	move = function(s)
		local tw = TweenService:Create(s.part, TweenInfo.new(s.time), { CFrame = s.to })
		tw:Play(); tw.Completed:Wait()
	end,
	camera = function(s)
		local cam = workspace.CurrentCamera
		cam.CameraType = Enum.CameraType.Scriptable
		local tw = TweenService:Create(cam, TweenInfo.new(s.time, Enum.EasingStyle.Sine), { CFrame = s.to })
		tw:Play(); tw.Completed:Wait()
	end,
	anim = function(s)
		local track = s.animator:LoadAnimation(s.animation)
		track:Play(); track.Stopped:Wait()
	end,
	say = function(s) s.dialogue.ShowLine(s.who, s.text) end,   -- your dialogue module (yields until dismissed)
}

function Cutscene.play(steps)
	local controls = require(game.Players.LocalPlayer.PlayerScripts:WaitForChild("PlayerModule")):GetControls()
	controls:Disable()
	for _, s in steps do handlers[s.type](s) end
	workspace.CurrentCamera.CameraType = Enum.CameraType.Custom
	controls:Enable()
end
return Cutscene
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

public interface ICutsceneStep { void Start(); bool Tick(float dt); }   // Tick returns true when done

public sealed class WaitStep : ICutsceneStep
{
    float _t; readonly float _d; public WaitStep(float d) => _d = d;
    public void Start() => _t = 0; public bool Tick(float dt) => (_t += dt) >= _d;
}

public sealed class ActionStep : ICutsceneStep            // fire-and-forget (play anim, set flag)
{
    readonly Action _a; public ActionStep(Action a) => _a = a;
    public void Start() => _a(); public bool Tick(float dt) => true;
}

public sealed class CutscenePlayer
{
    readonly Queue<ICutsceneStep> _steps = new(); ICutsceneStep? _cur;
    public bool Running => _cur != null || _steps.Count > 0;
    public event Action? Finished;

    public void Play(IEnumerable<ICutsceneStep> steps) { foreach (var s in steps) _steps.Enqueue(s); }
    public void Skip() { _steps.Clear(); _cur = null; Finished?.Invoke(); }

    public void Tick(float dt)      // the game disables player input while Running
    {
        if (_cur == null) { if (_steps.Count == 0) return; _cur = _steps.Dequeue(); _cur.Start(); }
        if (_cur.Tick(dt)) { _cur = null; if (_steps.Count == 0) Finished?.Invoke(); }
    }
}
// Add MoveStep / CameraStep / SayStep by lerping over a duration in Tick.
```

### Jam audio fast: a four-section music shuffler, free tools, homemade SFX

**The tip:** His jam audio toolkit. **Music:** split a one-minute track into **4 loopable sections plus transitions**. At the end of each loop, flip a coin: 50% repeat, 50% move on. That gives about 20 minutes without obvious repetition. In no-premade-assets jams he made music in **BeepBox** and SFX with **BFXR** (randomise, then tweak), and in the relay jam **ChipTone** SFX dramatically improved the feel. **Homemade SFX** (mouth noises, foley) distorted in **Audacity** work well. In VimJam, audio got the whole last day: 207 SFX, his partner's music and voice, and boss call-outs ("Die", "Burn", "Plague") layered with pitch-shifted echoes and reverb, so players learned the attack tells by sound. For horror, do **sound early**, because sound is most of the tension. Match the music's mood to the palette, and change the music for cinematic boss moments.

**How to set it up:**

1. Export each section (A, B, C, D) as its own loopable file at the same BPM, ending on the bar line.
2. The sequencer below plays a section, then flips a coin at its end to repeat it or go to the next.
3. SFX: make 3–4 variants per sound and randomise pitch ±5–10% on playback.

**Godot (GDScript):**

```gdscript
# music_shuffler.gd — AudioStreamPlayer that loops sections with a 50/50 repeat-or-advance flip.
extends AudioStreamPlayer
@export var sections: Array[AudioStream] = []      # A, B, C, D (each loop exactly N bars)
@export var repeat_chance := 0.5
var index := 0

func _ready() -> void:
	finished.connect(_on_section_end)
	if not sections.is_empty():
		stream = sections[0]
		play()

func _on_section_end() -> void:
	if randf() >= repeat_chance:
		index = (index + 1) % sections.size()
	stream = sections[index]
	play()

# SFX helper: random variant + pitch jitter
static func play_sfx(player: AudioStreamPlayer, variants: Array[AudioStream]) -> void:
	player.stream = variants[randi() % variants.size()]
	player.pitch_scale = randf_range(0.92, 1.08)
	player.play()
```

**Roblox (Luau):**

```lua
-- LocalScript in StarterPlayerScripts: section shuffler. Put Sound objects A..D in a folder (Looped = false).
local SoundService = game:GetService("SoundService")
local sections = { SoundService.Music.A, SoundService.Music.B, SoundService.Music.C, SoundService.Music.D }
local REPEAT_CHANCE = 0.5
local index = 1

local function playSection()
	local s = sections[index]
	s:Play()
	s.Ended:Wait()
	if math.random() >= REPEAT_CHANCE then index = index % #sections + 1 end
end

task.spawn(function()
	while true do playSection() end
end)

-- SFX with variants + pitch jitter
local function playSfx(variants: { Sound })
	local s = variants[math.random(#variants)]:Clone()
	s.PlaybackSpeed = 0.92 + math.random() * 0.16
	s.Parent = SoundService
	s:Play()
	s.Ended:Once(function() s:Destroy() end)
end
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class MusicShuffler
{
    readonly string[] _sections; readonly Random _rng = new(); readonly float _repeatChance;
    public int Index { get; private set; }
    public MusicShuffler(string[] sectionClipIds, float repeatChance = 0.5f) { _sections = sectionClipIds; _repeatChance = repeatChance; }

    public string Current => _sections[Index];

    // Call when the audio backend reports the current section finished; returns the next clip to play.
    public string OnSectionEnded()
    {
        if (_rng.NextDouble() >= _repeatChance) Index = (Index + 1) % _sections.Length;
        return _sections[Index];
    }

    public float SfxPitch() => 0.92f + (float)_rng.NextDouble() * 0.16f;
}
```

### Make a game in one hour (what the endless runner taught him)

**The tip:** His 1-hour endless runner. He used a **pre-made asset pack** (Kenney) to skip art. The mistakes: **no plan**; copying the wrong (edited) squash-and-stretch script, which cost 6 minutes (10% of the time) on polish; fighting TextureRect region docs; and **magic numbers**. The build: run/jump/slide animations; separate **standing and sliding hitboxes** switched by state; obstacles moved by script (ground spikes → jump, floating saw → slide); a **spawner that coin-flips the obstacle type**; **instant restart on death**; and a global `game_speed` that ramps both spawn rate and scroll speed. He forgot to **shorten the jump and slide durations** (0.8 s) as speed rose, so the game eventually became impossible. A sky texture scrolling slower than the ground made cheap parallax. Lesson: plan first, skip nonessential polish.

**How to set it up:**

1. Spend the first 5 minutes writing the plan: player states, obstacle types, the spawner, the death/restart loop, the speed ramp.
2. Put every number in one config (speeds, durations, ramp rates).
3. Scale action durations by 1 / speed so the game stays possible.

**Godot (GDScript):**

```gdscript
# runner_game.gd — global speed ramp that also shortens action windows.
extends Node
const BASE_SPEED := 300.0
const RAMP_PER_SEC := 6.0
const BASE_SPAWN_INTERVAL := 1.6
const BASE_ACTION_TIME := 0.8          # jump/slide duration at base speed
@export var spike_scene: PackedScene
@export var saw_scene: PackedScene
var game_speed := BASE_SPEED
var _spawn_t := 0.0

func speed_factor() -> float:
	return game_speed / BASE_SPEED

func action_time() -> float:            # the fix he forgot: faster game, shorter jump/slide
	return BASE_ACTION_TIME / speed_factor()

func _process(delta: float) -> void:
	game_speed += RAMP_PER_SEC * delta
	_spawn_t -= delta
	if _spawn_t <= 0.0:
		_spawn_t = BASE_SPAWN_INTERVAL / speed_factor()
		var scene: PackedScene = spike_scene if randf() < 0.5 else saw_scene    # coin-flip obstacle type
		var o: Node2D = scene.instantiate()
		o.position = Vector2(1400, 520 if scene == spike_scene else 440)
		add_child(o)
	for ob in get_tree().get_nodes_in_group("obstacle"):
		ob.position.x -= game_speed * delta

func on_player_died() -> void:
	get_tree().reload_current_scene()   # instant restart
```

**Roblox (Luau):**

```lua
-- ServerScript: runner speed ramp; obstacles move toward the player along -X.
local RunService = game:GetService("RunService")
local CFG = { baseSpeed = 30, rampPerSec = 0.6, baseInterval = 1.6, baseActionTime = 0.8 }
local speed, spawnT = CFG.baseSpeed, 0
local folder = workspace:WaitForChild("Obstacles")
local templates = { game.ServerStorage.Spike, game.ServerStorage.Saw }

local shared = Instance.new("NumberValue"); shared.Name = "ActionTime"; shared.Parent = game.ReplicatedStorage

RunService.Heartbeat:Connect(function(dt)
	speed += CFG.rampPerSec * dt
	local factor = speed / CFG.baseSpeed
	shared.Value = CFG.baseActionTime / factor           -- client reads this for jump/slide duration
	spawnT -= dt
	if spawnT <= 0 then
		spawnT = CFG.baseInterval / factor
		local o = templates[math.random(2)]:Clone()        -- coin-flip obstacle type
		o:PivotTo(CFrame.new(200, o.Name == "Saw" and 6 or 1, 0))
		o.Parent = folder
	end
	for _, o in folder:GetChildren() do
		o:PivotTo(o:GetPivot() - Vector3.new(speed * dt, 0, 0))
		if o:GetPivot().X < -50 then o:Destroy() end
	end
end)
```

**C# (Relic Engine):**

```csharp
using System;

public sealed class RunnerDirector
{
    public float BaseSpeed = 12f, RampPerSec = 0.25f, BaseInterval = 1.6f, BaseActionTime = 0.8f;
    public float Speed { get; private set; }
    float _spawnT; readonly Random _rng = new();
    public RunnerDirector() => Speed = BaseSpeed;

    public float Factor => Speed / BaseSpeed;
    public float ActionTime => BaseActionTime / Factor;

    // Returns the obstacle kind to spawn this tick (0 = none, 1 = spike/jump, 2 = saw/slide).
    public int Tick(float dt)
    {
        Speed += RampPerSec * dt;
        _spawnT -= dt;
        if (_spawnT > 0) return 0;
        _spawnT = BaseInterval / Factor;
        return _rng.Next(2) == 0 ? 1 : 2;
    }
}
```

### Relay jams with no communication: leave the project better for the next dev

**The tip:** In his 9-dev relay (10 hours each, no talking), the best contributors made life easier for whoever came next. Dev 1 tested movement on a test map first, used a **placeholder circle until the core worked**, added parallax backgrounds early (so it felt like a world, not a debug room), spent 2 hours cleaning the movement, and **did the boring work**: a settings menu that saves volume to JSON. Dev 2 added a player outline to stand out, swapped unfair fall-damage holes for spikes, added a sign hinting at the destination, and **left concept art and files** for features he couldn't finish. Dev 3 **studied the existing art** to match its style (an ice-palette recolour of the tiles). Dev 4 added one-hand mouse controls while **keeping the old controls as an option**, and introduced new mechanics at low risk first. Dev 6 merged the levels into 3 polished ones **respecting the prior direction**. As Dev 7, he did the non-negotiables first (builds, test builds, major bugs, itch page assets: about 2 hours), then finished half-done enemies, added death feedback text ("Oof I'm dead"), and resolved two conflicting endings with a third boss phase (ride over buttons to launch missiles, because the player has no attack). The same handoff habits help any team or future you.

**How to set it up:**

1. Keep a `HANDOFF.md` in the repo: what works, what's half-done, ideas, where the concept files are.
2. Do one "boring" system for the team each session (settings save, pause menu, volume sliders).
3. New controls go alongside the old ones as an option, never replacing them silently.

**Godot (GDScript):**

```gdscript
# settings.gd — autoload "Settings": the "boring stuff" every jam game needs. Saves to user://settings.json.
extends Node
const PATH := "user://settings.json"
var data := {"master": 0.8, "music": 0.7, "sfx": 0.9, "one_hand_controls": false}

func _ready() -> void:
	if FileAccess.file_exists(PATH):
		var parsed: Variant = JSON.parse_string(FileAccess.get_file_as_string(PATH))
		if parsed is Dictionary:
			data.merge(parsed, true)
	apply()

func set_value(key: String, value: Variant) -> void:
	data[key] = value
	apply()
	FileAccess.open(PATH, FileAccess.WRITE).store_string(JSON.stringify(data))

func apply() -> void:
	for bus in ["Master", "Music", "SFX"]:
		var idx := AudioServer.get_bus_index(bus)
		if idx >= 0:
			AudioServer.set_bus_volume_db(idx, linear_to_db(float(data[bus.to_lower()])))
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Shared/Settings (client): volume + options, persisted via a server DataStore remote.
local SoundService = game:GetService("SoundService")
local Settings = { data = { master = 0.8, music = 0.7, sfx = 0.9, oneHandControls = false } }

function Settings.apply()
	SoundService.Music.Volume = Settings.data.master * Settings.data.music      -- SoundGroups named Music / SFX
	SoundService.SFX.Volume = Settings.data.master * Settings.data.sfx
end

function Settings.set(key: string, value: any)
	Settings.data[key] = value
	Settings.apply()
	game.ReplicatedStorage.Remotes.SaveSettings:FireServer(Settings.data)    -- server validates + saves
end

function Settings.load(saved: { [string]: any }?)
	if saved then for k, v in saved do if Settings.data[k] ~= nil and typeof(v) == typeof(Settings.data[k]) then Settings.data[k] = v end end end
	Settings.apply()
end
return Settings
```

**C# (Relic Engine):**

```csharp
using System;
using System.IO;
using System.Text.Json;

public sealed class GameSettings
{
    public float Master { get; set; } = 0.8f, Music { get; set; } = 0.7f, Sfx { get; set; } = 0.9f;
    public bool OneHandControls { get; set; }

    static string PathFor() => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RelicGame", "settings.json");

    public static GameSettings Load()
    {
        try { return JsonSerializer.Deserialize<GameSettings>(File.ReadAllText(PathFor())) ?? new(); }
        catch { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PathFor())!);
        File.WriteAllText(PathFor(), JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
```

### First time in a new engine during a jam: tutorials, resolution settings, asset reuse

**The tip:** His Miz Jam entry (48 hours) was his first time in Godot. Lessons: **learn through the top tutorials** (Heartbeast). **Learn the project display settings before you start.** His game shipped in a tiny window with no scaling, so set the base resolution and stretch mode on day 1. **Don't paint collision shapes you won't use** (he painted them, then switched to position updates, and the shapes were wasted). **Reuse assets creatively**: a recoloured campfire became a purple magic glow, a plus sign on a potion made a healing potion, and recoloured gooblers got plant ears. Personality is cheap and huge: a **random-thought generator** for idle characters ("thinking about tacos") and customers that bounce as they walk (40 minutes, worth it). Ramping difficulty, the waypoint graph and the manager/UI split are covered in their own entries. On his other jams: draw pixel art at the right pixel size and never scale it non-uniformly (redraw instead).

**How to set it up:**

1. Godot: Project Settings → Display → Window. Set the viewport to your pixel resolution (e.g. 480×270), the window override to 3×, stretch mode `viewport` (pixel art) or `canvas_items` (HD), and aspect `keep`.
2. Test fullscreen and a resized window before the jam's halfway point.
3. Keep a "recolour shader" ready so one sprite becomes several assets.

**Godot (GDScript):**

```gdscript
# display_setup.gd — EditorScript that applies pixel-art display settings in one click.
@tool
extends EditorScript
func _run() -> void:
	ProjectSettings.set_setting("display/window/size/viewport_width", 480)
	ProjectSettings.set_setting("display/window/size/viewport_height", 270)
	ProjectSettings.set_setting("display/window/size/window_width_override", 1440)
	ProjectSettings.set_setting("display/window/size/window_height_override", 810)
	ProjectSettings.set_setting("display/window/stretch/mode", "viewport")
	ProjectSettings.set_setting("display/window/stretch/aspect", "keep")
	ProjectSettings.set_setting("rendering/textures/canvas_textures/default_texture_filter", 0)   # nearest
	ProjectSettings.save()
	print("Pixel-art display settings applied")

# idle_thoughts.gd (on a character): random thought bubble when idle
const THOUGHTS := ["thinking about tacos", "is that a ghost?", "I should reorganise the shelf"]
func random_thought() -> String:
	return THOUGHTS[randi() % THOUGHTS.size()]
```

**Roblox (Luau):**

```lua
-- Roblox handles window scaling for you; the equivalent "resolution" job is UI that scales on every screen.
-- Put a UIScale in each ScreenGui and size it from a design resolution.
local DESIGN = Vector2.new(1280, 720)
local cam = workspace.CurrentCamera
local function rescale(gui: ScreenGui)
	local scale = gui:FindFirstChildOfClass("UIScale") or Instance.new("UIScale", gui)
	local vp = cam.ViewportSize
	scale.Scale = math.min(vp.X / DESIGN.X, vp.Y / DESIGN.Y)
end
local pg = game.Players.LocalPlayer:WaitForChild("PlayerGui")
cam:GetPropertyChangedSignal("ViewportSize"):Connect(function()
	for _, g in pg:GetChildren() do if g:IsA("ScreenGui") then rescale(g) end end
end)

-- Idle thoughts: personality for NPCs
local THOUGHTS = { "thinking about tacos", "is that a ghost?", "I should reorganise the shelf" }
local function randomThought() return THOUGHTS[math.random(#THOUGHTS)] end
```

**C# (Relic Engine):**

```csharp
using System;
using System.Numerics;

public static class VirtualResolution
{
    // Integer-scaled letterbox for pixel art: returns the scale and the top-left offset of the game image.
    public static (int scale, Vector2 offset) Fit(int gameW, int gameH, int windowW, int windowH)
    {
        int scale = Math.Max(1, Math.Min(windowW / gameW, windowH / gameH));
        var offset = new Vector2((windowW - gameW * scale) / 2f, (windowH - gameH * scale) / 2f);
        return (scale, offset);
    }
}

public static class IdleThoughts
{
    static readonly string[] Thoughts = { "thinking about tacos", "is that a ghost?", "I should reorganise the shelf" };
    static readonly Random Rng = new();
    public static string Next() => Thoughts[Rng.Next(Thoughts.Length)];
}
```

### Hosting a game jam: rules, judging and prizes

**The tip:** When he hosted the InboundShovel Jam (2025 theme "Just Get Started": about 5000 joined, 1165 games, 755 by first-timers, and 49 of the top 100 by beginners), his setup was: **10 days**, so people with jobs or school can join; **$100 prizes** (the Steam Direct fee); a **beginner-only award**; **teams of up to 4**; any engine; pre-made or bought assets allowed if legal, but no prepping game-specific assets beforehand; a permissive theme; and judging on **Fun, Presentation and Creativity**. He quoted Matt Colville: "presentation is part of design". Presentation doesn't require beauty, only cohesion (Nubby's Number Factory is ugly but cohesive). He runs a Discord with a "find a team" forum. Game jams are the best way to get started: his own game was born in one.

**How to set it up:**

1. Write the rules page: dates (10 days), team size, asset rules, criteria, prizes, beginner award.
2. Set up the itch.io jam page with the criteria as rating categories and a community-voting period.
3. Rank by average score, but require a minimum number of ratings, so games with two lucky votes don't win (code below).

**Godot (GDScript):**

```gdscript
# jam_results.gd — rank entries by average across criteria, requiring a minimum number of ratings.
extends Node
const CRITERIA := ["fun", "presentation", "creativity"]
const MIN_RATINGS := 10

func rank(entries: Array) -> Array:
	# entry: {"title": String, "beginner": bool, "ratings": [{"fun": 4, "presentation": 3, "creativity": 5}, ...]}
	var eligible := entries.filter(_has_enough_ratings)
	for e in eligible:
		var total := 0.0
		for r in e.ratings:
			for c in CRITERIA:
				total += float(r[c])
		e["score"] = total / (e.ratings.size() * CRITERIA.size())
	eligible.sort_custom(_by_score)
	return eligible

func _has_enough_ratings(e: Dictionary) -> bool:
	return e.ratings.size() >= MIN_RATINGS

func _by_score(a: Dictionary, b: Dictionary) -> bool:
	return a.score > b.score

func best_beginner(ranked: Array) -> Variant:
	for e in ranked:
		if e.beginner:
			return e
	return null
```

**Roblox (Luau):**

```lua
local CRITERIA = { "fun", "presentation", "creativity" }
local MIN_RATINGS = 10

local function rank(entries)
	local out = {}
	for _, e in entries do
		if #e.ratings >= MIN_RATINGS then
			local total = 0
			for _, r in e.ratings do for _, c in CRITERIA do total += r[c] end end
			e.score = total / (#e.ratings * #CRITERIA)
			table.insert(out, e)
		end
	end
	table.sort(out, function(a, b) return a.score > b.score end)
	return out
end
-- Beginner award: first entry in the ranked list with e.beginner == true.
```

**C# (Relic Engine):**

```csharp
using System.Collections.Generic;
using System.Linq;

public sealed record Rating(int Fun, int Presentation, int Creativity);
public sealed record Entry(string Title, bool Beginner, List<Rating> Ratings);

public static class JamResults
{
    public static List<(Entry entry, double score)> Rank(IEnumerable<Entry> entries, int minRatings = 10) =>
        entries.Where(e => e.Ratings.Count >= minRatings)
               .Select(e => (e, e.Ratings.Average(r => (r.Fun + r.Presentation + r.Creativity) / 3.0)))
               .OrderByDescending(x => x.Item2)
               .ToList();
}
```

### Ideas worth stealing from the 2025 jam winners

**The tip:** His favourite games from his 2025 jam, as a bank of mechanics:

- **Morning Starter** (winner): a Suika + Balatro fusion. Elements merge in a ring with special particles and shop items, and spawns are based on your highest element, so "dead" elements force you to plan ahead. High replay value.
- **Nullus** (community winner): restarting resets everything *except* the player, plus no-reload zones and scripted traps.
- **Not Quite a Retry**: momentum is kept when you restart (a bug turned into a mechanic).
- **Freaking Jeff**: draw on post-its to add platforms, and cover parts of the level to delete them; ripping and re-placing them makes the order you do things in the puzzle.
- **Director's Cut**: wind-up bots walk on their own, and you build the level around them (plan ahead or improvise).
- **Pursuit**: a platformer themed on UI elements (close buttons kill pop-ups, progress bars are platforms).
- **Time Golf**: BotW-style stasis on a golf ball, with escalating obstacles that move, plus mid-flight redirects.
- **Trashbot**: ability cartridges are consumed on use, and more slots make it a combo puzzle-platformer.
- **Sleepy Battery Bots**: shoot energy to charge defenders (active vs turret types), and merge them to upgrade. Some enemy types need specific bots, so it's about budgeting energy.
- **A Swift Journey** (best newbie): you dodge-parry by moving away, some bash attacks must not be parried, and boss patterns have clean wind-ups you can learn, so you learn, die and master them (the Wukong feeling).
- **Others**: Restricted by Assistant (varied minigames plus hilarious writing, "everything placed for the player's fun"), a pick-1-of-3 level-up upgrade system with builds, animation personality (squish, a stun flex), WarioWare microgames of iconic game openings, a Game Boy palette love letter, a 30-minute escape room, a hopeful counter-theme story, and a meta game where the start button runs away and there are many ways to press it, plus a boss. Remember that meta still needs fun gameplay.

From his community reviews he added: give the core resource more uses, give a recovery move when the player gets stuck, add micro-goals for decision points, and evolve the setting each level so the game feels like it progresses. "People want to keep going" means it's good design.

**How to set it up:**

1. Pick one mechanic from the list and prototype it in an hour with rectangles.
2. Ask what *rule* makes it interesting (restart keeps X, a resource is consumed on use, spawns depend on your best item) and try changing just that rule.

**Godot (GDScript):**

```gdscript
# Example: "Not Quite a Retry", where restarting keeps your momentum. Autoload "RunCarry".
extends Node
var carried_velocity := Vector2.ZERO

func restart_keep_momentum(player: CharacterBody2D) -> void:
	carried_velocity = player.velocity
	get_tree().reload_current_scene()

# player.gd
# func _ready() -> void:
# 	velocity = RunCarry.carried_velocity
# 	RunCarry.carried_velocity = Vector2.ZERO
```

**Roblox (Luau):**

```lua
-- Example: Trashbot-style consumable ability cartridges with limited slots.
local Cartridges = { slots = 3, held = {} }
function Cartridges.pickup(kind: string): boolean
	if #Cartridges.held >= Cartridges.slots then return false end
	table.insert(Cartridges.held, kind)
	return true
end
function Cartridges.use(index: number, abilities: { [string]: () -> () })
	local kind = table.remove(Cartridges.held, index)     -- consumed on use
	if kind and abilities[kind] then abilities[kind]() end
end
return Cartridges
```

**C# (Relic Engine):**

```csharp
using System;
using System.Collections.Generic;

// Example: Morning Starter-style spawning based on the player's highest element,
// so low "dead" elements stop appearing and the player must plan ahead.
public static class ElementSpawner
{
    static readonly Random Rng = new();
    public static int Next(int highestElementOnBoard, int window = 3)
    {
        int max = Math.Max(1, highestElementOnBoard - 1);
        int min = Math.Max(0, max - window);
        return Rng.Next(min, max + 1);
    }
}
```
