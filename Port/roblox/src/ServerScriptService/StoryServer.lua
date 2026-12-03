--!strict
-- STORY SERVER: your save, autosaving at checkpoints, starting chapters, finishing them, and kill zones.
--
-- The save (one DataStore entry per player): which chapter you're in, the checkpoint you reached, how many chapters
-- are unlocked. It is written every time you reach a new chapter checkpoint (a Checkpoint part with a Chapter
-- attribute) - your screen shows AUTOSAVING in the bottom-left while it happens.
-- The title menu (StoryClient) asks for: NewGame, Continue, Chapter n. Reaching a part tagged ChapterEnd finishes
-- that chapter: the next one unlocks, the game saves, and your screen plays the chapter's closing cutscene.
-- In Studio the save needs Game Settings > Security > "Enable Studio Access to API Services"; without it the game
-- still runs and still shows the notice, but the save only lasts for that session.
local DevAccess = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("DevAccess"))
local CollectionService = game:GetService("CollectionService")
local DataStoreService = game:GetService("DataStoreService")
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local ServerStorage = game:GetService("ServerStorage")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Net = require(Shared:WaitForChild("Net"))
local Names = require(Shared:WaitForChild("Names"))
local Markers = require(Shared:WaitForChild("Markers"))
local Story = require(ReplicatedStorage:WaitForChild("Story"))
local Attr, Tag = Names.Attr, Names.Tag

local ev = Net.event("Story")
local courseEvents = ServerStorage:WaitForChild("CourseEvents")
local setCheckpoint = courseEvents:WaitForChild("SetCheckpoint") :: BindableEvent

local RunService = game:GetService("RunService")
local STORE_NAME = "BloxchartedSave_v1"
local store: DataStore? = nil
pcall(function()
	store = DataStoreService:GetDataStore(STORE_NAME)
end)
-- In Studio with API access off, Roblox refuses the DataStore. Then (Studio only) saves go to this table instead, through
-- the same save / load code, so saving, autosaving, Continue and a test rejoin can all be tried in Studio. It lasts
-- until you stop playing. The live game always uses the real DataStore.
local studioMemory: { [string]: any }? = nil

type Save = { Version: number, Chapter: number, Checkpoint: number, Unlocked: number, Done: { [string]: boolean }, Found: { [string]: boolean } }
type Session = {
	data: Save,
	loaded: boolean,
	canWrite: boolean, -- false when the load failed: never overwrite a save we couldn't read
	saving: boolean,
	again: boolean,
	chapter: number?, -- the chapter being played right now (nil on the title screen)
	ending: boolean,
	memory: boolean?, -- Studio only: saving to the in-memory stand-in
}
local sessions: { [Player]: Session } = {}

local function fresh(): Save
	return { Version = 2, Chapter = 1, Checkpoint = 0, Unlocked = 1, Done = {}, Found = {} }
end

local function clean(raw: any): Save
	local d = fresh()
	if type(raw) == "table" and type(raw.Chapter) == "number" and (type(raw.Version) ~= "number" or raw.Version < 2) then
		-- save version 2 put the prologue in front as chapter 1, so every chapter number in an older save moves up
		-- one (checkpoint orders and treasure ids didn't change)
		local done = {}
		if type(raw.Done) == "table" then
			for k, val in raw.Done do
				local n = tonumber(k)
				done[if n then tostring(n + 1) else k] = val
			end
		end
		raw = table.clone(raw)
		raw.Chapter = raw.Chapter + 1
		raw.Unlocked = (if type(raw.Unlocked) == "number" then raw.Unlocked else 1) + 1
		raw.Done = done
	end
	if type(raw) == "table" then
		if Net.isNumber(raw.Chapter, 1, 99) and Story.chapter(raw.Chapter) then d.Chapter = raw.Chapter end
		if Net.isNumber(raw.Checkpoint, 0, 1e6) then d.Checkpoint = raw.Checkpoint end
		if Net.isNumber(raw.Unlocked, 1, 99) then d.Unlocked = math.floor(raw.Unlocked) end
		if type(raw.Done) == "table" then
			for k, v in raw.Done do
				if type(k) == "string" and v == true then d.Done[k] = true end
			end
		end
		if type(raw.Found) == "table" then
			for k, v in raw.Found do
				if type(k) == "string" and v == true and Story.treasure(k) then d.Found[k] = true end
			end
		end
	end
	return d
end

local function key(p: Player): string
	return "u" .. p.UserId
end

local function publicSave(s: Session)
	local found = {}
	for id in s.data.Found do table.insert(found, id) end
	return {
		Found = found,
		HasSave = s.data.Checkpoint > 0 or next(s.data.Done) ~= nil,
		Chapter = s.data.Chapter,
		Unlocked = s.data.Unlocked,
		Persistent = s.canWrite and store ~= nil,
	}
end

local function load(p: Player)
	local s: Session = { data = fresh(), loaded = false, canWrite = false, saving = false, again = false, chapter = nil, ending = false }
	sessions[p] = s
	if store then
		for attempt = 1, 3 do
			local ok, res = pcall(function()
				return (store :: DataStore):GetAsync(key(p))
			end)
			if ok then
				s.data = clean(res)
				s.canWrite = true
				break
			end
			warn("[StoryServer] couldn't load the save (" .. tostring(res) .. ")" .. (if attempt < 3 then ", retrying" else " - this session won't be saved"))
			if attempt < 3 then task.wait(attempt * 1.5) end
		end
	end
	if not s.canWrite and RunService:IsStudio() then
		if not studioMemory then
			studioMemory = {}
			warn("[StoryServer] Studio: saving to memory for this play session (turn on Game Settings > Security > Enable Studio Access to API Services to use the real save)")
		end
		s.data = clean((studioMemory :: any)[key(p)])
		s.canWrite = true
		s.memory = true
	end
	s.loaded = true
	if p.Parent then
		ev:FireClient(p, "Save", publicSave(s))
	end
end

-- writes the save; the player's screen shows the AUTOSAVING notice around it
local function save(p: Player)
	local s = sessions[p]
	if not s or not s.loaded then return end
	if s.saving then
		s.again = true -- one more write once this one is done (DataStore keys take ~1 write per 6 s)
		return
	end
	s.saving = true
	ev:FireClient(p, "Autosave", "start")
	local ok = false
	if s.memory and studioMemory then
		-- Studio's stand-in: a deep copy, the same shape UpdateAsync writes
		local snapshot = table.clone(s.data)
		snapshot.Done = table.clone(s.data.Done)
		snapshot.Found = table.clone(s.data.Found)
		studioMemory[key(p)] = snapshot
		ok = true
	elseif store and s.canWrite then
		local snapshot = table.clone(s.data)
		snapshot.Done = table.clone(s.data.Done)
		snapshot.Found = table.clone(s.data.Found)
		ok = pcall(function()
			(store :: DataStore):UpdateAsync(key(p), function()
				return snapshot
			end)
		end)
		if not ok then warn("[StoryServer] autosave failed for " .. p.Name) end
	end
	if p.Parent then
		ev:FireClient(p, "Autosave", "done", ok)
	end
	task.wait(6)
	s.saving = false
	if s.again then
		s.again = false
		save(p)
	end
end

local function checkpointPart(order: number, chapter: number?): BasePart?
	for _, cp in CollectionService:GetTagged(Tag.Checkpoint) do
		if cp:GetAttribute(Attr.Order) == order and cp:IsDescendantOf(workspace) and cp:IsA("BasePart") then
			-- only this chapter's checkpoints: the archived courses in ServerStorage and the other chapter's
			-- parts reuse small order numbers and must never capture a player
			if chapter == nil or cp:GetAttribute(Attr.Chapter) == chapter then
				return cp
			end
		end
	end
	return nil
end

-- puts the player in a chapter: at its start (intro) or at a checkpoint (continue)
local function begin(p: Player, n: number, checkpoint: number, intro: boolean, quiet: boolean?)
	local s = sessions[p]
	local ch = Story.chapter(n)
	if not s or not ch then return end
	s.chapter = n
	s.ending = false
	p:SetAttribute(Attr.InCutscene, intro == true)
	local cpOrder = if checkpoint > 0 then checkpoint else ch.FirstCheckpoint
	if not checkpointPart(cpOrder, n) then cpOrder = ch.FirstCheckpoint end
	setCheckpoint:Fire(p, cpOrder)
	local char = p.Character or p.CharacterAdded:Wait()
	local cf: CFrame
	if intro or cpOrder == ch.FirstCheckpoint then
		cf = Markers.cframe(ch.Start, CFrame.new(0, 10, 0))
	else
		local cp = checkpointPart(cpOrder) :: BasePart
		local pos = cp.Position - Vector3.new(0, cp.Size.Y / 2 - 3, 0)
		local ahead = cp.CFrame.XVector * Vector3.new(1, 0, 1) -- face the way the trail goes on (the part's X axis)
		if ahead.Magnitude < 0.1 then ahead = Vector3.xAxis end
		cf = CFrame.lookAt(pos, pos + ahead.Unit)
	end
	p:RequestStreamAroundAsync(cf.Position, 10)
	char:PivotTo(cf)
	ev:FireClient(p, "Begin", { Chapter = n, Intro = intro, Quiet = quiet == true })
end

local park: (Player, Model) -> ()

-- finishing a chapter: the next one unlocks, the game saves, the player's screen plays the closing cutscene
local function finishChapter(p: Player, n: number)
	local s = sessions[p]
	if not s or s.ending or s.chapter ~= n then return end
	s.ending = true
	p:SetAttribute(Attr.InCutscene, true)
	s.data.Done[tostring(n)] = true
	s.data.Unlocked = math.max(s.data.Unlocked, n + 1)
	if Story.chapter(n + 1) then
		s.data.Chapter = n + 1
		s.data.Checkpoint = 0
	end
	task.spawn(save, p)
	ev:FireClient(p, "ChapterEnd", n, Story.chapter(n + 1) ~= nil)
end

ev.OnServerEvent:Connect(function(p: Player, what: any, arg: any)
	-- Invulnerability toggles are never rate-limited: a dropped true would leave the player shootable in a cutscene.
	if what == "Cutscene" then
		if type(arg) == "boolean" then p:SetAttribute(Attr.InCutscene, arg) end
		return
	end
	-- the build screen's choice (Regular / Dev), once per session, never rate-limited (it's sent right after Hello)
	if what == "BuildMode" then
		DevAccess.setMode(p, arg)
		return
	end
	if type(what) ~= "string" or not Net.allow(p, "story", 0.4) then return end
	local s = sessions[p]
	if not s then return end
	while not s.loaded and p.Parent do task.wait(0.1) end
	if what == "Hello" then
		ev:FireClient(p, "Save", publicSave(s))
	elseif what == "NewGame" then
		s.data.Chapter = 1
		s.data.Checkpoint = 0
		begin(p, 1, 0, true)
	elseif what == "Continue" then
		begin(p, s.data.Chapter, s.data.Checkpoint, false)
	elseif what == "Chapter" then
		if Net.isNumber(arg, 1, s.data.Unlocked) and Story.chapter(math.floor(arg)) then
			local n = math.floor(arg)
			s.data.Chapter = n
			s.data.Checkpoint = 0
			begin(p, n, 0, true)
		end
	elseif what == "Restart" then
		-- pause menu: back to the last checkpoint of the chapter you're in. A real respawn (Checkpoints puts the new
		-- character at your checkpoint), so set pieces that reset on respawn - the collapsing towers - come back too
		if s.chapter then
			p:LoadCharacter()
		end
	elseif what == "Title" then
		s.chapter = nil
		s.ending = false
		if p.Character then task.spawn(park, p, p.Character) end
	elseif what == "DevChapter" and DevAccess.isDev(p) then
		-- Dev builds only (the build screen's Level Select): jump to any chapter, from its opening cutscene,
		-- unlocking it for this session
		if Net.isNumber(arg, 1, 99) and Story.chapter(math.floor(arg)) then
			local n = math.floor(arg)
			s.data.Unlocked = math.max(s.data.Unlocked, n)
			s.data.Chapter = n
			s.data.Checkpoint = 0
			begin(p, n, 0, true)
		end
	elseif what == "DevRejoin" and DevAccess.isDev(p) then
		-- test hook (Studio only): forget this session and load the save back, exactly like leaving and joining again
		sessions[p] = nil
		load(p)
	end
end)

-- autosave: every time Checkpoints moves a player to a new chapter checkpoint
local function watch(p: Player)
	p:GetAttributeChangedSignal(Attr.Checkpoint):Connect(function()
		local s = sessions[p]
		local order = p:GetAttribute(Attr.Checkpoint)
		if not s or type(order) ~= "number" or order <= 0 then return end
		if not s.chapter then return end -- on the title screen (waiting at the start) nothing is saved
		local cp = checkpointPart(order, s.chapter)
		local n = cp and cp:GetAttribute(Attr.Chapter)
		if type(n) ~= "number" or n ~= s.chapter then return end -- never save a checkpoint from another chapter
		s.data.Chapter = n
		s.data.Checkpoint = order
		task.spawn(save, p)
	end)
end

-- on the title screen your character waits at the chapter's start (out of sight), so the jungle the title cameras
-- show is streamed in around it
park = function(p: Player, char: Model)
	local s = sessions[p]
	if s and s.chapter then return end
	char:WaitForChild("HumanoidRootPart", 5)
	task.wait()
	if sessions[p] and sessions[p].chapter then return end
	local cf = Markers.cframe(Story.TitleHold, CFrame.new(0, 10, 0))
	p:RequestStreamAroundAsync(cf.Position, 10)
	char:PivotTo(cf)
end
local function joined(p: Player)
	watch(p)
	p.CharacterAdded:Connect(function(char) park(p, char) end)
	if p.Character then task.spawn(park, p, p.Character) end
	load(p)
end
Players.PlayerAdded:Connect(joined)
for _, p in Players:GetPlayers() do
	task.spawn(joined, p)
end
Players.PlayerRemoving:Connect(function(p)
	sessions[p] = nil
end)

local function playerFrom(hit: BasePart): Player?
	local model = hit:FindFirstAncestorOfClass("Model")
	return model and Players:GetPlayerFromCharacter(model)
end

-- reaching the end of a chapter
local function hookEnd(part: Instance)
	if not part:IsA("BasePart") then return end
	part.Touched:Connect(function(hit)
		local p = playerFrom(hit)
		local n = part:GetAttribute(Attr.Chapter)
		if p and type(n) == "number" then
			finishChapter(p, n)
		end
	end)
end
for _, p in CollectionService:GetTagged(Tag.ChapterEnd) do hookEnd(p) end
CollectionService:GetInstanceAddedSignal(Tag.ChapterEnd):Connect(hookEnd)

-- treasures: touching one picks it up (kept in the save from the next autosave, like checkpoints keep everything)
local function hookTreasure(part: Instance)
	if not part:IsA("BasePart") then return end
	part.Touched:Connect(function(hit)
		local p = playerFrom(hit)
		local s = p and sessions[p]
		local id = part:GetAttribute(Attr.Treasure)
		local t = type(id) == "string" and Story.treasure(id)
		if not (p and s and t) or not s.chapter or s.data.Found[id] then return end
		s.data.Found[id] = true
		local have, total = 0, 0
		for _, other in Story.Treasures do
			if other.Chapter == t.Chapter then
				total += 1
				if s.data.Found[other.Id] then have += 1 end
			end
		end
		ev:FireClient(p, "Treasure", id, have, total)
	end)
end
for _, p in CollectionService:GetTagged(Tag.Treasure) do hookTreasure(p) end
CollectionService:GetInstanceAddedSignal(Tag.Treasure):Connect(hookTreasure)

-- chasms: falling in kills you, you come back at your last checkpoint
local function hookKill(part: Instance)
	if not part:IsA("BasePart") then return end
	part.Touched:Connect(function(hit)
		local model = hit:FindFirstAncestorOfClass("Model")
		local hum = model and model:FindFirstChildOfClass("Humanoid")
		if hum and hum.Health > 0 then
			hum.Health = 0
		end
	end)
end
for _, p in CollectionService:GetTagged(Tag.KillZone) do hookKill(p) end
CollectionService:GetInstanceAddedSignal(Tag.KillZone):Connect(hookKill)

-- build mode: anyone who can't be a dev is "Regular" straight away (only devs see the build screen)
local function initBuildMode(p: Player)
	if not DevAccess.eligible(p) then
		DevAccess.setMode(p, "Regular")
	end
end
game:GetService("Players").PlayerAdded:Connect(initBuildMode)
for _, p in game:GetService("Players"):GetPlayers() do
	initBuildMode(p)
end
