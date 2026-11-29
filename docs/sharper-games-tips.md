# Sharper Games — every tip and how to set it up

Nov 27, 2026 · @matthew

## How to use this

Sharper Games is a solo Unity developer making two games: **MiniMate**, a tiny chess-puzzle app that docks to a corner of your screen, and **Over Engineered**, a Rube Goldberg physics sandbox. I read the transcript of all 60 videos. About half are pure promo ("wishlist on Steam" pitches) and are left out; everything with a tip, idea, design lesson or workflow is below.

Ten Shorts have no narration at all, just 6–26 seconds of footage. Their titles and descriptions are promo ("always on top", "releasing next week"), so they add nothing beyond the entries here.

Each entry gives the lesson, then a setup with code for **Godot (GDScript)**, **Roblox (Luau)** and **C# for your Relic Engine**. He builds in Unity, but no Unity code is used here. Pure marketing lessons (store art, launch timing) have steps instead of code.

## Direct game dev tips

### A Game Dev Tip About Performance: object pooling

**The tip:** MiniMate created dozens of chess pieces for each puzzle and destroyed them afterwards. Spawning and destroying isn't free and gets expensive fast. Instead, create a pool of objects at the start, take one out when you need it, and hide or disable it instead of destroying it.

**How to set it up:**

1. At load, create N objects (enough for the busiest moment) and deactivate them.
2. `get()` hands out an inactive one (creating more only if the pool is empty); `release()` deactivates it and puts it back.
3. Reset an object's state when you take it out (position, health, colour, velocity).
4. Pool anything spawned often: bullets, particles, enemies, pickups, UI rows, chess pieces.

**Godot (GDScript):**

```gdscript
class_name NodePool extends Node
## Add as a child, set `scene`, then call acquire()/release().
@export var scene: PackedScene
@export var prewarm := 32
var _free: Array[Node2D] = []

func _ready() -> void:
	for i in prewarm:
		_free.append(_make())

func acquire(pos: Vector2) -> Node2D:
	var n: Node2D = _free.pop_back() if not _free.is_empty() else _make()
	n.global_position = pos
	n.visible = true
	n.process_mode = Node.PROCESS_MODE_INHERIT   # turns processing and physics back on
	return n

func release(n: Node2D) -> void:
	n.visible = false
	n.process_mode = Node.PROCESS_MODE_DISABLED
	_free.append(n)

func _make() -> Node2D:
	var n: Node2D = scene.instantiate()
	add_child(n)
	n.visible = false
	n.process_mode = Node.PROCESS_MODE_DISABLED
	return n
```

**Roblox (Luau):**

```lua
--!strict
-- ReplicatedStorage/Pool.lua
local Pool = {}
Pool.__index = Pool

export type Pool = typeof(setmetatable({} :: { template: BasePart, free: { BasePart }, storage: Folder }, Pool))

function Pool.new(template: BasePart, size: number, storageParent: Instance): Pool
	local storage = Instance.new("Folder")
	storage.Name = template.Name .. "Pool"
	storage.Parent = storageParent -- ServerStorage on the server, ReplicatedStorage for client effects
	local self = setmetatable({ template = template, free = {}, storage = storage }, Pool)
	for _ = 1, size do
		local p = template:Clone()
		p.Parent = storage
		table.insert(self.free, p)
	end
	return self
end

function Pool.Get(self: Pool, cf: CFrame): BasePart
	local p = table.remove(self.free) or self.template:Clone()
	p.CFrame = cf
	p.AssemblyLinearVelocity = Vector3.zero
	p.Parent = workspace
	return p
end

function Pool.Release(self: Pool, p: BasePart)
	p.Parent = self.storage
	table.insert(self.free, p)
end

return Pool
```

For very frequent client effects (bullets), keep pooled parts anchored in `workspace` and park them far away (`CFrame.new(0, -10000, 0)`) instead of reparenting.

**C# (Relic Engine):**

```csharp
public sealed class Pool<T> where T : class
{
    readonly Stack<T> free = new();
    readonly Func<T> create; readonly Action<T> onGet, onRelease;

    public Pool(Func<T> create, Action<T> onGet, Action<T> onRelease, int prewarm)
    {
        this.create = create; this.onGet = onGet; this.onRelease = onRelease;
        for (int i = 0; i < prewarm; i++) { var t = create(); onRelease(t); free.Push(t); }
    }
    public T Get() { var t = free.Count > 0 ? free.Pop() : create(); onGet(t); return t; }
    public void Release(T t) { onRelease(t); free.Push(t); }
}

// var bullets = new Pool<Entity>(() => scene.Spawn("bullet"), e => e.Active = true, e => e.Active = false, prewarm: 64);
```

### Game Dev Tip About Interfaces

**The tip:** Don't check what a bullet hit ("is it an enemy? a crate?") and call different functions. Give everything that can be hurt one shared `TakeDamage` entry point; each kind of object decides what that means. The same idea runs his finishers: every finisher has one `Play()` method, so adding new ones never touches the code that triggers them.

**How to set it up:**

1. Define the one method callers need (`take_damage(amount, point)`).
2. Implement it on every kind of object that should respond (enemy loses health, crate breaks, barrel explodes).
3. Callers check "can this take damage?", never "what type is this?".

**Godot (GDScript)** (no interfaces, so use duck typing or a group):

```gdscript
# bullet.gd (Area2D)
@export var damage := 1.0
func _on_body_entered(body: Node) -> void:
	if body.has_method("take_damage"):
		body.take_damage(damage, global_position)
	queue_free()

# enemy.gd
var hp := 10.0
func take_damage(amount: float, _at: Vector2) -> void:
	hp -= amount
	if hp <= 0.0:
		queue_free()

# crate.gd
func take_damage(_amount: float, _at: Vector2) -> void:
	$AnimationPlayer.play("break")
```

**Roblox (Luau):**

```lua
--!strict
-- ReplicatedStorage/Damageable.lua: one entry point, behaviour picked by CollectionService tag.
local CollectionService = game:GetService("CollectionService")
local Damageable = {}
local handlers: { [string]: (Instance, number) -> () } = {}

function Damageable.Register(tag: string, fn: (Instance, number) -> ())
	handlers[tag] = fn
end

function Damageable.TakeDamage(hit: Instance, amount: number): boolean
	local target: Instance? = hit
	while target and target ~= workspace do -- walk up from the part that was hit
		for _, tag in CollectionService:GetTags(target) do
			local fn = handlers[tag]
			if fn then fn(target, amount) return true end
		end
		target = target.Parent
	end
	return false
end

return Damageable

-- Server setup:
-- Damageable.Register("Enemy", function(m, amt) local h = (m :: Model):FindFirstChildOfClass("Humanoid"); if h then h:TakeDamage(amt) end end)
-- Damageable.Register("Crate", function(c, _) (c :: Model):Destroy() end)
-- Bullet hit: Damageable.TakeDamage(result.Instance, 10)
```

**C# (Relic Engine):**

```csharp
public interface IDamageable { void TakeDamage(float amount, Vector3 hitPoint); }

public sealed class Enemy : Entity, IDamageable
{
    public float Hp = 10f;
    public void TakeDamage(float amount, Vector3 p) { Hp -= amount; if (Hp <= 0) Die(); }
}
public sealed class Crate : Entity, IDamageable
{
    public void TakeDamage(float amount, Vector3 p) => Break();
}

// Bullet: no type checks.
if (world.Raycast(bullet.Prev, bullet.Pos - bullet.Prev, out var hit) && hit.Entity is IDamageable d)
    d.TakeDamage(bullet.Damage, hit.Point);

// Finishers: one entry point. The coroutine yields seconds to wait.
public interface IFinisher { IEnumerable<float> Play(Board board); }
```

### The Game Dev Tip I Wish I Knew Sooner: nine-slicing

**The tip:** He used to draw a new panel sprite for every size of button or window, so his textures folder had hundreds of panels. Nine-slicing uses one sprite: the corners stay fixed, the edges stretch in one direction, and the centre stretches in both, so one image makes a panel of any size. His wider point: "stop watching tutorials and just make things" is good advice, but some techniques you only learn by seeing them.

**How to set it up:** draw one small panel with the border you want (e.g. 32 × 32 px with an 8 px border), then tell the engine the border size.

**Godot (GDScript):**

```gdscript
var panel := NinePatchRect.new()
panel.texture = preload("res://ui/panel.png")
panel.patch_margin_left = 8
panel.patch_margin_right = 8
panel.patch_margin_top = 8
panel.patch_margin_bottom = 8
panel.size = Vector2(240, 96)
add_child(panel)
# For Buttons/Panels: a StyleBoxTexture with texture_margin_* set the same way, saved in a Theme.
```

**Roblox (Luau):**

```lua
local panel = Instance.new("ImageLabel")
panel.Image = "rbxassetid://0000000" -- your uploaded 32x32 panel
panel.ScaleType = Enum.ScaleType.Slice
panel.SliceCenter = Rect.new(8, 8, 24, 24) -- the stretchable inner rectangle, in image pixels
panel.SliceScale = 2 -- draw the border 2x bigger without blurring it
panel.Size = UDim2.fromOffset(240, 96)
panel.BackgroundTransparency = 1
panel.Parent = script.Parent
```

**C# (Relic Engine):**

```csharp
// Draws a 9-slice panel as 9 quads. m = border in texels, scale = screen pixels per texel.
void DrawNineSlice(Texture tex, RectangleF dst, int m, float scale)
{
    float tw = tex.Width, th = tex.Height, b = m * scale;
    float[] xs = { dst.Left, dst.Left + b, dst.Right - b, dst.Right };
    float[] ys = { dst.Top, dst.Top + b, dst.Bottom - b, dst.Bottom };
    float[] us = { 0, m / tw, 1 - m / tw, 1 };
    float[] vs = { 0, m / th, 1 - m / th, 1 };
    for (int y = 0; y < 3; y++)
    for (int x = 0; x < 3; x++)
        Batch.DrawQuad(tex,
            new RectangleF(xs[x], ys[y], xs[x + 1] - xs[x], ys[y + 1] - ys[y]),   // screen rect
            new RectangleF(us[x], vs[y], us[x + 1] - us[x], vs[y + 1] - vs[y]));  // UV rect
}
```

## Game feel, onboarding and retention (MiniMate)

### The One Change That Made My Game Feel Alive: responsiveness

**The tip:** Every action should have a reaction. Hovering over a piece did nothing, so he added a small scale-up on hover. You'd never notice it consciously, but without it the game feels unresponsive, like it isn't a game.

**How to set it up:** on hover, ease the scale to about 1.1× over 0.08 s and back on exit. Add a press state (0.95×) and a release bounce.

**Godot (GDScript):**

```gdscript
extends Area2D   # set input_pickable = true; a Control works the same with its own mouse signals
var _tween: Tween

func _ready() -> void:
	mouse_entered.connect(func(): _pop(1.1))
	mouse_exited.connect(func(): _pop(1.0))
	input_event.connect(func(_vp, e, _i):
		if e is InputEventMouseButton and e.button_index == MOUSE_BUTTON_LEFT:
			_pop(0.95 if e.pressed else 1.1))

func _pop(s: float) -> void:
	if _tween: _tween.kill()
	_tween = create_tween().set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	_tween.tween_property(self, "scale", Vector2.ONE * s, 0.08)
```

**Roblox (Luau):**

```lua
-- LocalScript inside a GuiButton
local TweenService = game:GetService("TweenService")
local button = script.Parent :: GuiButton
local uiScale = Instance.new("UIScale")
uiScale.Parent = button
local info = TweenInfo.new(0.08, Enum.EasingStyle.Back, Enum.EasingDirection.Out)
local function pop(s: number) TweenService:Create(uiScale, info, { Scale = s }):Play() end

button.MouseEnter:Connect(function() pop(1.1) end)
button.MouseLeave:Connect(function() pop(1) end)
button.MouseButton1Down:Connect(function() pop(0.95) end)
button.MouseButton1Up:Connect(function() pop(1.1) end)
-- 3D parts: ClickDetector.MouseHoverEnter/Leave and tween a visual part's Size or a Highlight.
```

**C# (Relic Engine):**

```csharp
public sealed class HoverPop
{
    float scale = 1f;
    // hovered = mouse picking ray hits the entity's bounds; pressed = mouse button down on it.
    public void Update(Entity e, bool hovered, bool pressed, float dt)
    {
        float target = pressed ? 0.95f : hovered ? 1.1f : 1f;
        scale += (target - scale) * (1f - MathF.Exp(-25f * dt));   // frame-rate independent ease
        e.Scale = new Vector3(scale);
    }
}
```

### Fixing My Game With Juice: momentum sway

**The tip:** Juice is everything that isn't the mechanics: animation, particles, sound. When you lift a piece, it now sways with the mouse's movement instead of moving flat and rigid, which gives it weight. Each tweak is small and mostly unnoticed, but they add up fast. His post-launch list also included "added weight to all pieces".

**How to set it up:** tilt the held object against its horizontal velocity, clamp the angle, and ease toward it so it springs back when you stop.

**Godot (GDScript):**

```gdscript
# On the held piece (Node2D)
var _last := Vector2.ZERO
var _tilt := 0.0

func _process(delta: float) -> void:
	var vel := (global_position - _last) / maxf(delta, 0.0001)
	_last = global_position
	var target := clampf(-vel.x * 0.04, -25.0, 25.0)
	_tilt = lerpf(_tilt, target, 1.0 - exp(-12.0 * delta))
	rotation_degrees = _tilt
```

**Roblox (Luau):**

```lua
-- LocalScript: `piece` follows the mouse; tilt a separate visual part welded to it.
local RunService = game:GetService("RunService")
local last = piece.Position
local tilt = 0
RunService.RenderStepped:Connect(function(dt)
	local vel = (piece.Position - last) / dt
	last = piece.Position
	local target = math.clamp(-vel.X * 2, -25, 25)
	tilt += (target - tilt) * (1 - math.exp(-12 * dt))
	visual.CFrame = piece.CFrame * CFrame.Angles(0, 0, math.rad(tilt))
end)
```

**C# (Relic Engine):**

```csharp
Vector3 last; float tilt;
void UpdateHeldPiece(Entity piece, float dt)
{
    Vector3 vel = (piece.Position - last) / MathF.Max(dt, 1e-4f);
    last = piece.Position;
    float target = Math.Clamp(-vel.X * 2f, -25f, 25f);            // degrees
    tilt += (target - tilt) * (1f - MathF.Exp(-12f * dt));
    piece.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt * MathF.PI / 180f);
}
```

### Using Animations to Help New Players: legal-move ripple

**The tip:** New chess players stare at the board not knowing where pieces can go. When you pick up a piece, the legal moves now light up in a ripple spreading outward from the piece (the wordless "Propagating Chess Highlight Animation" Short shows it). This teaches the rules without a tutorial screen. His open question was whether it's too busy; a faint version with an option to turn it off covers both.

**How to set it up:** compute the legal squares, then delay each square's highlight by its distance from the piece (about 0.04 s per square).

**Godot (GDScript):**

```gdscript
func ripple(from: Vector2i, legal: Array[Vector2i]) -> void:
	for sq in legal:
		var tile: CanvasItem = highlights[sq]          # Dictionary Vector2i -> ColorRect/Sprite2D
		tile.modulate.a = 0.0
		tile.show()
		var delay := Vector2(from).distance_to(Vector2(sq)) * 0.04
		var t := create_tween()
		t.tween_interval(delay)
		t.tween_property(tile, "modulate:a", 0.6, 0.12)
```

**Roblox (Luau):**

```lua
local TweenService = game:GetService("TweenService")
local function ripple(from: Vector2, legal: { Vector2 }, highlights: { [string]: BasePart })
	for _, sq in legal do
		local tile = highlights[sq.X .. "," .. sq.Y]
		tile.Transparency = 1
		task.delay((sq - from).Magnitude * 0.04, function()
			TweenService:Create(tile, TweenInfo.new(0.12), { Transparency = 0.4 }):Play()
		end)
	end
end
```

**C# (Relic Engine):**

```csharp
readonly Dictionary<(int, int), float> rippleStart = new();
void Ripple((int x, int y) from, IEnumerable<(int x, int y)> legal, float now)
{
    rippleStart.Clear();
    foreach (var sq in legal)
        rippleStart[sq] = now + MathF.Sqrt((sq.x - from.x) * (sq.x - from.x) + (sq.y - from.y) * (sq.y - from.y)) * 0.04f;
}
// Each frame, per highlighted square:
// float a = Math.Clamp((now - rippleStart[sq]) / 0.12f, 0f, 1f) * 0.6f; DrawHighlight(sq, alpha: a);
```

### Nobody In My Game Uses This: the fun option vs the intended option

**The tip:** Almost everyone picked the easiest difficulty, and in Over Engineered everyone just built long pipe ramps instead of trying the interesting parts. This is the classic gap between the easiest (or most fun) option and the one the designer intends. His fix, which he calls a band-aid: a **Random** difficulty that shuffles puzzle difficulty and pays the most cash, which rewards the choice he wants made.

**How to set it up:** make the intended option the best-paid one, give the dominant strategy diminishing returns, and show the payouts before the player chooses. Keep the payout table in one data file so it's easy to tune.

**Godot (GDScript):**

```gdscript
const PAYOUT := {"easy": 1, "medium": 2, "hard": 3, "random": 4}

func start_puzzle(mode: String) -> void:
	var diff := mode
	if mode == "random":
		diff = ["easy", "medium", "hard"].pick_random()
	load_puzzle(diff, mode)

func on_solved(mode: String) -> void:
	Save.cash += PAYOUT[mode]   # paid by the mode chosen, not the difficulty rolled
```

**Roblox (Luau):**

```lua
-- ServerScriptService: payouts live in one settings module (GameSettings.Payout)
local Payout = { easy = 1, medium = 2, hard = 3, random = 4 }
local function onSolved(player: Player, mode: string)
	local amount = Payout[mode]
	if not amount then return end -- reject unknown modes sent by the client
	local cash = player:FindFirstChild("leaderstats") and player.leaderstats:FindFirstChild("Cash")
	if cash then (cash :: IntValue).Value += amount end
end
```

**C# (Relic Engine):**

```csharp
static readonly Dictionary<string, int> Payout = new() { ["easy"] = 1, ["medium"] = 2, ["hard"] = 3, ["random"] = 4 };
string RollDifficulty(string mode, Random rng) =>
    mode == "random" ? new[] { "easy", "medium", "hard" }[rng.Next(3)] : mode;
void OnSolved(string mode) => save.Cash += Payout[mode];
```

### I Added Finishers to my Chess Indie Game

**The tip:** Players lost interest in solving puzzle after puzzle, so a solved puzzle now has a random *chance* to play a short "bowling alley" style celebration cutscene. Random rewards keep a repetitive loop surprising. Each finisher has the same `Play()` entry point (see Interfaces).

**How to set it up:** roll on success (about 15%), pick a random finisher, keep it 2–4 s and skippable, and match it to the winning piece where you can.

**Godot (GDScript):**

```gdscript
@export var finishers: Array[PackedScene]   # each scene has an AnimationPlayer with a "finisher" animation
@export_range(0.0, 1.0) var chance := 0.15

func on_puzzle_solved() -> void:
	if finishers.is_empty() or randf() >= chance:
		return
	var f: Node = finishers.pick_random().instantiate()
	add_child(f)
	var anim: AnimationPlayer = f.get_node("AnimationPlayer")
	anim.play("finisher")
	await anim.animation_finished
	f.queue_free()
```

**Roblox (Luau):**

```lua
-- Client. Finishers module: { [string]: (board: Model) -> () }, each function yields until its sequence ends.
local Finishers = require(script.Parent.Finishers)
local CHANCE = 0.15
local names = {}
for name in Finishers do table.insert(names, name) end

local function onPuzzleSolved(board: Model)
	if #names > 0 and math.random() < CHANCE then
		Finishers[names[math.random(#names)]](board)
	end
end
```

**C# (Relic Engine):**

```csharp
readonly List<IFinisher> finishers = new() { new RookBowlingFinisher(), new KnightLeapFinisher() };
IEnumerator<float>? playing;

void OnPuzzleSolved(Board board, Random rng)
{
    if (finishers.Count > 0 && rng.NextDouble() < 0.15)
        playing = finishers[rng.Next(finishers.Count)].Play(board).GetEnumerator();
}
// Each frame: wait out the yielded seconds, then MoveNext(); a skip button sets playing = null.
```

### These chess skins fix my game: cosmetics as the habit loop

**The tip:** Skins look minor but hold the game together. Every solved puzzle earns cash, cash buys board and piece themes, and that goal turns "do a puzzle" into a habit you come back to.

**How to set it up:** award a little currency for every core action plus streak bonuses, price cosmetics so the next unlock is a few sessions away, and show progress toward it on the main screen. Save it properly.

**Godot (GDScript):**

```gdscript
# save.gd (autoload)
var cash := 0
var streak := 0
var owned: Array[String] = ["classic"]

func solved() -> void:
	streak += 1
	cash += 1 + streak / 5          # streak bonus every 5 in a row
	persist()

func buy(skin: String, price: int) -> bool:
	if cash < price or skin in owned: return false
	cash -= price; owned.append(skin); persist(); return true

func persist() -> void:
	var cfg := ConfigFile.new()
	cfg.set_value("p", "cash", cash); cfg.set_value("p", "owned", owned)
	cfg.save("user://save.cfg")
```

**Roblox (Luau):**

```lua
-- Server only. Use a session-locked profile library (e.g. ProfileStore) for the real save.
local function onSolved(player: Player, data: { Cash: number, Streak: number })
	data.Streak += 1
	data.Cash += 1 + data.Streak // 5
end
local function buy(data: { Cash: number, Owned: { [string]: boolean } }, skin: string, price: number): boolean
	if data.Owned[skin] or data.Cash < price then return false end
	data.Cash -= price
	data.Owned[skin] = true
	return true
end
```

**C# (Relic Engine):**

```csharp
public sealed class Progress { public int Cash, Streak; public HashSet<string> Owned = new() { "classic" }; }
void Solved(Progress p) { p.Streak++; p.Cash += 1 + p.Streak / 5; Save(p); }
bool Buy(Progress p, string skin, int price)
{ if (p.Cash < price || !p.Owned.Add(skin)) return false; p.Cash -= price; Save(p); return true; }
void Save(Progress p) => File.WriteAllText(SavePath, System.Text.Json.JsonSerializer.Serialize(p));
```

### Creating pieces for my chess puzzle game: colour variants

**The tip:** Each piece set is hand-coloured with accent colours. The usual recolour (greyscale art times a tint) would lose those accents. His options were fixed colours with limited variants, or dropping the palette so pieces tint easily.

**How to set it up (a third option that keeps the accents):** paint a mask texture where red marks the main colour area and green marks the accent area. A shader then tints each area separately, so one sprite supports unlimited colourways.

**Godot (shader):**

```glsl
shader_type canvas_item;
uniform sampler2D mask_tex;                       // R = main area, G = accent area
uniform vec4 main_color : source_color = vec4(1.0);
uniform vec4 accent_color : source_color = vec4(1.0);

void fragment() {
	vec4 base = texture(TEXTURE, UV);
	vec4 m = texture(mask_tex, UV);
	vec3 c = base.rgb;
	c = mix(c, c * main_color.rgb, m.r);
	c = mix(c, c * accent_color.rgb, m.g);
	COLOR = vec4(c, base.a);
}
```

**Roblox (Luau):** no custom shaders, so split each piece into a main layer and an accent layer and tint them separately.

```lua
local function applySkin(piece: Frame, main: Color3, accent: Color3)
	(piece:FindFirstChild("Main") :: ImageLabel).ImageColor3 = main     -- greyscale main-colour layer
	(piece:FindFirstChild("Accent") :: ImageLabel).ImageColor3 = accent -- greyscale accent layer on top
end
-- 3D: separate MeshParts for main and accent, set .Color on each.
```

**C# (Relic Engine):** use the same fragment shader in GLSL and set uniforms per skin.

```csharp
public record Skin(Vector3 Main, Vector3 Accent);
void DrawPiece(Sprite s, Skin skin)
{
    maskShader.Use();
    maskShader.Set("main_color", skin.Main);
    maskShader.Set("accent_color", skin.Accent);
    maskShader.SetTexture("mask_tex", s.Mask, unit: 1);
    Batch.Draw(s);
}
```

## Launch, Steam and player feedback

### How I Failed My Steam Launch: three mistakes

**The tip:**

1. **Time.** Give the Steam page time to collect wishlists before launch, because the more wishlists you have, the more Steam promotes the game. He launched a month after making the page, which suited his goal of just shipping but not of selling well.
2. **Bundles.** Email other developers to set up bundles (buy these together, get a discount) *before* launch, not on launch day like he did.
3. **Community.** Have a place, such as a Discord, for people to talk about the game, report bugs and playtest. He calls this the most important one and wishes he'd started it sooner.

**How to set it up:** put the Steam page up months before launch. Start a Discord and link it from the page, the game's menu and your channel. List three to five similar games and email their developers about a bundle four to six weeks before launch.

### I WASTED my Indie Game Launch Day / This Change FIXED my Indie Game: the capsule image

**The tip:** MiniMate had over 100,000 Steam impressions, but only 2% of viewers clicked through. The self-drawn capsule (the store's thumbnail art) didn't say "chess buddy that reminds you to do puzzles". He asked viewers for brutal feedback, then made a capsule that looks like the actual pixel-art game, so people who like that style click on it. Click-through went from 2% to 13%, about 6×.

**How to set it up:**

1. In Steamworks, check the **UTM / traffic breakdown** (impressions vs visits) for your store page.
2. If the click rate is low, the capsule is failing. Make it show the real game's style, the core idea and a readable logo at small size.
3. Change one thing at a time, then compare the click rate over a week or two.
4. Ask strangers, not friends, "what is this game?" from the capsule alone.

### I Launched With A Game Breaking Bug

**The tip:** Some chess puzzles have more than one correct solution, but the game only accepted the one stored in the data. Players could be 100% right and still lose. A player found it early.

**How to set it up:** check *results*, not inputs. For chess, accept any move that leads to mate, or that a chess engine scores as equally winning. More generally, write a test pass over your content data (every puzzle or level) that looks for alternate solutions and impossible states, and run it before every release.

**Godot (GDScript):**

```gdscript
# Accept any winning move, not only the stored one.
func is_move_correct(puzzle: Puzzle, board: Board, move: Move) -> bool:
	if move.equals(puzzle.solution[puzzle.step]):
		return true
	var test := board.copy()
	test.apply(move)
	var last_step := puzzle.step == puzzle.solution.size() - 1
	return last_step and test.is_checkmate()

# Content check: run from an @tool EditorScript before each release.
func audit(puzzles: Array[Puzzle]) -> void:
	for p in puzzles:
		var mates := p.final_position().legal_moves().filter(func(m): return p.final_position().after(m).is_checkmate())
		if mates.size() > 1:
			push_warning("Puzzle %s has %d mating moves" % [p.id, mates.size()])
```

**Roblox (Luau):**

```lua
-- Server validates; never trust the client's "I solved it".
local function isMoveCorrect(puzzle, board, move): boolean
	if ChessRules.equals(move, puzzle.solution[puzzle.step]) then return true end
	local test = ChessRules.copy(board)
	ChessRules.apply(test, move)
	return puzzle.step == #puzzle.solution and ChessRules.isCheckmate(test)
end
```

**C# (Relic Engine):**

```csharp
bool IsMoveCorrect(Puzzle p, Board b, Move m)
{
    if (m == p.Solution[p.Step]) return true;
    var test = b.Clone(); test.Apply(m);
    return p.Step == p.Solution.Count - 1 && test.IsCheckmate();
}

// Content audit as a unit test (dotnet test) over every puzzle file.
[Fact] public void NoPuzzleHasAlternateMates()
{
    foreach (var p in PuzzleDb.LoadAll())
    {
        var pos = p.PositionBeforeLastMove();
        int mates = pos.LegalMoves().Count(m => pos.After(m).IsCheckmate());
        Assert.True(mates == 1, $"Puzzle {p.Id} has {mates} mating moves");
    }
}
```

### EVERY Change to my Indie Game Since Launch: the post-launch checklist

What he did in the weeks after launch, in order:

1. Fixed day-one bugs, including multiple-solution puzzles and the same puzzle coming up twice in a row (use a shuffle bag or a "recently seen" list).
2. Gave pieces weight (see the juice entry).
3. Added a highlight animation when you pick something up.
4. Added new chess themes for personality.
5. Added a leaderboard.
6. Redid all the Steam art and trailers.
7. Added a full-screen mode.
8. Made a press kit to send to YouTubers and press.

The "same puzzle twice in a row" bug is fixed with a **shuffle bag**: shuffle the whole list, deal from it until it's empty, then reshuffle, making sure the first new item isn't the one just played.

**Godot (GDScript):**

```gdscript
var _bag: Array = []
var _last = null

func next_item(all: Array):
	if _bag.is_empty():
		_bag = all.duplicate()
		_bag.shuffle()
		if _bag.size() > 1 and _bag.back() == _last:   # pop_back serves from the end
			_bag.push_front(_bag.pop_back())
	_last = _bag.pop_back()
	return _last
```

**Roblox (Luau):**

```lua
local bag, last = {}, nil
local rng = Random.new()
local function nextItem(all: { any })
	if #bag == 0 then
		bag = table.clone(all)
		rng:Shuffle(bag)
		if #bag > 1 and bag[#bag] == last then
			table.insert(bag, 1, table.remove(bag))
		end
	end
	last = table.remove(bag)
	return last
end
```

**C# (Relic Engine):**

```csharp
public sealed class ShuffleBag<T>
{
    readonly List<T> bag = new(); readonly Random rng = new(); T? last;
    public T Next(IReadOnlyList<T> all)
    {
        if (bag.Count == 0)
        {
            bag.AddRange(all);
            for (int i = bag.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (bag[i], bag[j]) = (bag[j], bag[i]); }
            if (bag.Count > 1 && EqualityComparer<T>.Default.Equals(bag[^1], last)) (bag[0], bag[^1]) = (bag[^1], bag[0]);
        }
        last = bag[^1]; bag.RemoveAt(bag.Count - 1);
        return last;
    }
}
```

### My Indie Game has an Attention PROBLEM: marketing a "tool" game

**The tip:** A tiny app in the corner of the screen is hard to market. No YouTuber wants to play something that doesn't fill the screen. His fix was a maximize toggle: one button turns off docking and adds a full background so the game can be streamed. Then he added the finisher system for showy moments.

**Takeaway:** if your game is small or ambient, build a "show mode" for trailers and streamers, plus a few spectacle moments that clip well.

### Fixing My Game With Your Suggestions: dock while idle

**The tip:** Players said the app took too much screen space while it just counted down to the next puzzle. Now it docks to a small handle while inactive and expands when a puzzle is ready: big when needed, tiny when not.

**How to set it up:** a two-state window (expanded and collapsed) driven by game state, with a tween between them. An always-on-top window needs engine or OS support, shown below.

**Godot (GDScript):**

```gdscript
const DOCKED := Vector2i(56, 56)
const EXPANDED := Vector2i(360, 400)

func _ready() -> void:
	var w := get_window()
	w.always_on_top = true
	w.borderless = true

func set_docked(docked: bool) -> void:
	var w := get_window()
	var area := DisplayServer.screen_get_usable_rect(w.current_screen)
	var size := DOCKED if docked else EXPANDED
	w.size = size
	w.position = area.position + area.size - size - Vector2i(16, 16)   # bottom-right corner

# Dock while waiting, expand when the next puzzle is ready:
# timer.timeout.connect(func(): set_docked(false))
```

**Roblox (Luau):** you can't control the OS window, so the same idea applies to an in-game panel that collapses to a tab.

```lua
local TweenService = game:GetService("TweenService")
local panel = script.Parent :: Frame
local info = TweenInfo.new(0.25, Enum.EasingStyle.Quad, Enum.EasingDirection.Out)
local function setDocked(docked: boolean)
	local size = if docked then UDim2.fromOffset(48, 48) else UDim2.fromOffset(360, 400)
	TweenService:Create(panel, info, { Size = size }):Play()
	panel.Content.Visible = not docked
end
```

**C# (Relic Engine, Windows):**

```csharp
using System.Runtime.InteropServices;

[DllImport("user32.dll")]
static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
static readonly IntPtr HWND_TOPMOST = new(-1);
const uint SWP_SHOWWINDOW = 0x0040;

// hwnd: from your windowing layer (GLFW: glfwGetWin32Window; Silk.NET: window.Native.Win32.Value.Hwnd).
void SetDocked(IntPtr hwnd, bool docked, System.Drawing.Rectangle workArea)
{
    int w = docked ? 56 : 360, h = docked ? 56 : 400;
    SetWindowPos(hwnd, HWND_TOPMOST, workArea.Right - w - 16, workArea.Bottom - h - 16, w, h, SWP_SHOWWINDOW);
}
```

### Why I CAN'T Add a Leaderboard (yet)

**The tip:** Steam doesn't let you add scores by hand, so he couldn't test the leaderboard code in Unity. He chose the safe route: ship the leaderboard empty and let real player submissions test it before relying on it.

**How to set it up:** wrap Steam calls in an interface (`ILeaderboardService`) with a fake implementation for the editor that stores scores locally, so you can test the UI and logic. Use the real Steamworks.NET or Facepunch.Steamworks implementation in builds, and keep a test leaderboard separate from the live one.

**Godot (GDScript, GodotSteam):**

```gdscript
# leaderboard.gd (autoload). Uses a fake in the editor, Steam in exported builds.
var _use_steam := not OS.has_feature("editor")
var _fake := {}            # name -> best score
var _handle := 0

func _ready() -> void:
	if _use_steam:
		Steam.leaderboard_find_result.connect(func(handle, found): if found: _handle = handle)
		Steam.findLeaderboard("Puzzles")

func submit(player_name: String, score: int) -> void:
	if _use_steam:
		Steam.uploadLeaderboardScore(score, true, PackedInt32Array(), _handle)   # keep_best = true
	else:
		_fake[player_name] = maxi(_fake.get(player_name, 0), score)
```

**Roblox (Luau):** OrderedDataStore can be tested in Studio (turn on API access), so keep a separate test store.

```lua
local DataStoreService = game:GetService("DataStoreService")
local RunService = game:GetService("RunService")
local board = DataStoreService:GetOrderedDataStore(if RunService:IsStudio() then "Puzzles_TEST" else "Puzzles")

local function submit(player: Player, score: number)
	pcall(function()
		board:UpdateAsync(tostring(player.UserId), function(old: number?) return math.max(old or 0, score) end)
	end)
end

local function top(n: number): { { key: string, value: number } }
	local ok, pages = pcall(function() return board:GetSortedAsync(false, n) end)
	return if ok then pages:GetCurrentPage() else {}
end
```

**C# (Relic Engine):**

```csharp
public interface ILeaderboardService { void Submit(string player, int score); IReadOnlyList<(string Name, int Score)> Top(int n); }

public sealed class FakeLeaderboard : ILeaderboardService     // dev builds: test the UI and logic locally
{
    readonly Dictionary<string, int> best = new();
    public void Submit(string p, int s) => best[p] = Math.Max(best.GetValueOrDefault(p), s);
    public IReadOnlyList<(string, int)> Top(int n) => best.OrderByDescending(kv => kv.Value).Take(n).Select(kv => (kv.Key, kv.Value)).ToList();
}
// Release builds: a SteamLeaderboard : ILeaderboardService wrapping Steamworks.NET (FindLeaderboard, UploadLeaderboardScore).
// ILeaderboardService board = Debugger.IsAttached ? new FakeLeaderboard() : new SteamLeaderboard("Puzzles");
```

### The game I forgot to release

**The lesson:** He shelved Over Engineered after its Steam page didn't get the numbers he hoped for, even though it was basically done, and it kept bugging him. So he's finishing it. A nearly finished game is worth shipping; wishlists still help, and shipping teaches more than shelving.

## Over Engineered devlog lessons

### The core loop

Balls keep spawning; you build machines to keep each one alive as long as possible on its way to the goal, because the longer it lives, the more it's worth. In puzzle mode you have a fixed set of parts. There's also a sandbox, blueprints to share builds with friends, and co-op and 1v1 modes. He put a playable prototype from 3 months earlier on his account to show the core concept.

### This is boring: an upgrade system that supports the loop

**The tip:** Players got bored of the loop (drop a ball, earn points for time alive, build, repeat). He's adding an **upgrade ball**: buy it, and if it reaches the goal you choose 1 of 3 permanent upgrades. Upgrades should *support* the loop, not disrupt it. Simple modifiers like fire, ice or water balls are "one and done", so they need upgrades players will strive for.

**How to set it up:** keep a data table of upgrades `{id, name, rarity, effect}`. On the trigger, draw 3 without duplicates (weighted by rarity) and show a pick-one screen. Good upgrades change *how* you play the loop: extra part slots, a slower ball timer, more income per second alive, or a new part unlocked.

**Godot (GDScript):**

```gdscript
# upgrades.gd: data-driven upgrade table
const UPGRADES := [
	{"id": "extra_slot", "name": "+1 part slot", "weight": 10},
	{"id": "slow_timer", "name": "Balls age 10% slower", "weight": 6},
	{"id": "income", "name": "+15% points per second alive", "weight": 6},
	{"id": "unlock_fan", "name": "Unlock the Fan part", "weight": 2},
]

func draw_choices(count := 3, taken: Array = []) -> Array:
	var pool := UPGRADES.filter(func(u): return u.id not in taken)
	var picks := []
	while picks.size() < count and not pool.is_empty():
		var total := pool.reduce(func(s, u): return s + u.weight, 0)
		var r := randf() * total
		for u in pool:
			r -= u.weight
			if r <= 0.0:
				picks.append(u); pool.erase(u); break
	return picks   # show these 3 on a pick-one screen when the upgrade ball reaches the goal
```

**Roblox (Luau):**

```lua
-- ReplicatedStorage/Upgrades.lua (data) + server draws, so clients can't pick their own.
local Upgrades = {
	{ id = "extra_slot", weight = 10 }, { id = "slow_timer", weight = 6 },
	{ id = "income", weight = 6 }, { id = "unlock_fan", weight = 2 },
}
local rng = Random.new()
local function drawChoices(count: number, taken: { [string]: boolean })
	local pool = {}
	for _, u in Upgrades do if not taken[u.id] then table.insert(pool, u) end end
	local picks = {}
	while #picks < count and #pool > 0 do
		local total = 0
		for _, u in pool do total += u.weight end
		local r = rng:NextNumber() * total
		for i, u in pool do
			r -= u.weight
			if r <= 0 then table.insert(picks, table.remove(pool, i)) break end
		end
	end
	return picks -- remember them server-side; only accept a pick that is in this list
end
```

**C# (Relic Engine):**

```csharp
public record Upgrade(string Id, string Name, int Weight);
List<Upgrade> DrawChoices(IReadOnlyList<Upgrade> all, ISet<string> taken, int count, Random rng)
{
    var pool = all.Where(u => !taken.Contains(u.Id)).ToList();
    var picks = new List<Upgrade>();
    while (picks.Count < count && pool.Count > 0)
    {
        int r = rng.Next(pool.Sum(u => u.Weight));
        int i = 0; while ((r -= pool[i].Weight) >= 0) i++;
        picks.Add(pool[i]); pool.RemoveAt(i);
    }
    return picks;
}
```

### I NEED new ideas for this game: community item contests

**The workflow:** Over Engineered needs lots of items, and many of the best came from viewers. He runs contests where the top comment gets built into the game, with credit to whoever suggested it. Rules:

1. No duplicates of existing items (show the current item list).
2. It must benefit the player; no useless items.
3. It must be implementable within the sandbox ("summon god" is out).

He also gives context so ideas fit: the goal is keeping balls alive, and there's a power system (a laser powers whatever it touches, which can be overclocked or underclocked to change speed).

**Results:** Schrödinger's Box, where a ball enters and comes out either "dead" (dense like a rock, losing all momentum) or "alive" (light and bouncy like a ping-pong ball). Then logic gates won from 75+ suggestions, so he built 7 logic gates plus a shock absorber that turns a ball's kinetic energy into power. Now a laser can switch on only after a force hits it.

**How to set it up:** a power graph. Every part has an `IPowered` input and output; gates combine inputs (AND, OR, NOT, XOR...); sources such as the shock absorber emit power when `impulse > threshold`. Evaluate the graph once per physics tick.

**Godot (GDScript):**

```gdscript
# Every power part has an is_powered() method (duck typing, so any node type can join the graph).

# and_gate.gd
extends Node2D
@export var a: Node
@export var b: Node
func is_powered() -> bool: return a.is_powered() and b.is_powered()

# not_gate.gd
extends Node2D
@export var input: Node
func is_powered() -> bool: return not input.is_powered()

# shock_absorber.gd (a RigidBody2D with contact_monitor = true, max_contacts_reported = 4)
extends RigidBody2D
@export var threshold := 200.0
var _until := 0.0
func _integrate_forces(state: PhysicsDirectBodyState2D) -> void:
	for i in state.get_contact_count():
		if state.get_contact_impulse(i).length() > threshold:
			_until = Time.get_ticks_msec() / 1000.0 + 0.5
func is_powered() -> bool: return Time.get_ticks_msec() / 1000.0 < _until

# laser.gd
@export var input: Node
func _physics_process(_d: float) -> void:
	$Beam.visible = input.is_powered()
```

**Roblox (Luau):**

```lua
--!strict
-- Each part has a Powered BoolValue/attribute; gates are evaluated every Heartbeat.
local RunService = game:GetService("RunService")
type Gate = { kind: "AND" | "OR" | "NOT", inputs: { Instance }, output: Instance }
local gates: { Gate } = {}

local function powered(i: Instance): boolean return i:GetAttribute("Powered") == true end

RunService.Heartbeat:Connect(function()
	for _, g in gates do
		local v = if g.kind == "AND" then powered(g.inputs[1]) and powered(g.inputs[2])
			elseif g.kind == "OR" then powered(g.inputs[1]) or powered(g.inputs[2])
			else not powered(g.inputs[1])
		g.output:SetAttribute("Powered", v)
	end
end)

-- Shock absorber: power for 0.5 s after a hard hit.
local function makeAbsorber(part: BasePart, threshold: number)
	part.Touched:Connect(function(other: BasePart)
		local rel = (other.AssemblyLinearVelocity - part.AssemblyLinearVelocity).Magnitude * other.AssemblyMass
		if rel > threshold then
			part:SetAttribute("Powered", true)
			task.delay(0.5, function() part:SetAttribute("Powered", false) end)
		end
	end)
end
```

**C# (Relic Engine):**

```csharp
public interface IPowered { bool Powered { get; } }
public sealed class AndGate : IPowered { public IPowered A = null!, B = null!; public bool Powered => A.Powered && B.Powered; }
public sealed class OrGate  : IPowered { public IPowered A = null!, B = null!; public bool Powered => A.Powered || B.Powered; }
public sealed class NotGate : IPowered { public IPowered In = null!; public bool Powered => !In.Powered; }

public sealed class ShockAbsorber : Entity, IPowered
{
    public float Threshold = 2f; double until;
    public bool Powered => Time.Now < until;
    public override void OnCollision(in Contact c)          // called by your physics step
    { if (c.Impulse.Length() > Threshold) until = Time.Now + 0.5; }
}
// A laser checks its input each tick: if (input.Powered) FireBeam();
```

### This mechanic took me WAY too long: player-made content

**The tip:** He's weak at art, so he built an in-game editor where players draw their own backgrounds, paintings and even parts: "the best way to make a game is let the player make it themselves". The decorator also fills idle time while machines earn income. He admits it took far longer than just drawing more backgrounds himself, so weigh that scope before building one.

**How to set it up:** a small pixel canvas (e.g. 64 × 64) that the player paints on, saved as PNG, then applied as a sprite to background, painting or part slots and shared through the blueprint system.

**Godot (GDScript):**

```gdscript
extends TextureRect
var img := Image.create(64, 64, false, Image.FORMAT_RGBA8)
var tex: ImageTexture
var brush := Color.BLACK

func _ready() -> void:
	img.fill(Color.TRANSPARENT)
	tex = ImageTexture.create_from_image(img)
	texture = tex
	texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST

func _gui_input(e: InputEvent) -> void:
	if (e is InputEventMouseButton or e is InputEventMouseMotion) and Input.is_mouse_button_pressed(MOUSE_BUTTON_LEFT):
		var p := Vector2i(e.position / size * Vector2(img.get_size()))
		if Rect2i(Vector2i.ZERO, img.get_size()).has_point(p):
			img.set_pixelv(p, brush)
			tex.update(img)

func save(path: String) -> void:
	img.save_png(path)   # e.g. "user://paintings/1.png"
```

**Roblox (Luau):** use an `EditableImage` (check Roblox's current publishing rules for it), or build the canvas from a grid of Frames for small sizes.

```lua
local AssetService = game:GetService("AssetService")
local SIZE = Vector2.new(64, 64)
local canvas = AssetService:CreateEditableImage({ Size = SIZE })
local label = script.Parent :: ImageLabel
label.ImageContent = Content.fromObject(canvas)
label.ResampleMode = Enum.ResamplerMode.Pixelated

local function paint(x: number, y: number, color: Color3)
	local buf = buffer.create(4)
	buffer.writeu8(buf, 0, color.R * 255); buffer.writeu8(buf, 1, color.G * 255)
	buffer.writeu8(buf, 2, color.B * 255); buffer.writeu8(buf, 3, 255)
	canvas:WritePixelsBuffer(Vector2.new(x, y), Vector2.one, buf)
end
-- To save: read pixels with ReadPixelsBuffer and store them (compressed) in the player's data.
```

**C# (Relic Engine):**

```csharp
public sealed class PixelCanvas
{
    public const int W = 64, H = 64;
    public readonly byte[] Rgba = new byte[W * H * 4];
    public bool Dirty;
    public void Paint(int x, int y, byte r, byte g, byte b)
    {
        if ((uint)x >= W || (uint)y >= H) return;
        int i = (y * W + x) * 4; Rgba[i] = r; Rgba[i + 1] = g; Rgba[i + 2] = b; Rgba[i + 3] = 255; Dirty = true;
    }
    // Each frame: if (Dirty) { texture.Upload(Rgba, W, H); Dirty = false; }  (glTexSubImage2D, nearest filtering)
    // Save: a PNG library such as StbImageWriteSharp or ImageSharp writes Rgba to a .png file.
}
```

### My game NEEDS jokes / Does this sound off to you?: the mascot

**The tip:** The mascot, a bobblehead ball, is the voice of the game: he teaches the tutorial and acts as an in-game guidebook where the player picks a question and he answers. Standing in the background doing nothing made him boring, so he's getting personality: crowdsourced jokes, riddles and puns, plus an "ask a joke" option. For his voice, he made several candidate sounds (bubbly, to match his round shape) and had the audience vote.

**How to set it up:** store the guide's Q&A and jokes as data entries. For a voice, use "animalese" style blips: short syllables with pitch shifted per character. Test 3–4 variants with players before committing.

**Godot (GDScript):**

```gdscript
# mascot_voice.gd: "animalese" blips while the text types out
@export var blip: AudioStream
@export var base_pitch := 1.4          # higher = bubblier
@onready var player := AudioStreamPlayer.new()

func _ready() -> void:
	player.stream = blip
	add_child(player)

func say(label: RichTextLabel, text: String) -> void:
	label.text = text
	label.visible_characters = 0
	for i in text.length():
		label.visible_characters = i + 1
		if text[i] != " " and i % 2 == 0:
			player.pitch_scale = base_pitch + randf_range(-0.1, 0.1)
			player.play()
		await get_tree().create_timer(0.03).timeout
```

**Roblox (Luau):**

```lua
local blip = script.Blip :: Sound
local BASE = 1.4
local function say(label: TextLabel, text: string)
	label.Text = text
	label.MaxVisibleGraphemes = 0
	for i = 1, #text do
		label.MaxVisibleGraphemes = i
		if text:sub(i, i) ~= " " and i % 2 == 0 then
			blip.PlaybackSpeed = BASE + (math.random() - 0.5) * 0.2
			blip:Play()
		end
		task.wait(0.03)
	end
end
```

**C# (Relic Engine):**

```csharp
public sealed class MascotVoice
{
    public float BasePitch = 1.4f, CharDelay = 0.03f;
    string text = ""; int shown; float t; readonly Random rng = new();
    public void Say(string s) { text = s; shown = 0; t = 0; }
    public string Visible => text[..shown];
    public void Update(float dt)
    {
        for (t += dt; t >= CharDelay && shown < text.Length; t -= CharDelay)
        {
            shown++;
            if (text[shown - 1] != ' ' && shown % 2 == 0)
                Audio.Play("blip", pitch: BasePitch + ((float)rng.NextDouble() - 0.5f) * 0.2f);
        }
    }
}
// Q&A and jokes live in a data file: [{ "q": "How do I power a laser?", "a": "..." }, ...]
```
