--!strict
-- COVER (client): UNCHARTED 1's cover fight, in Roblox.
--   * Walk up to anything waist-high to chest-high (crates, the ship's bulwarks, stone) and press C / Circle.
--     Drake plants his back against it, the camera swings to face out, and the HUD says so.
--   * A / D slides along the cover (clamped to the part). W / S away from it, or C / Circle / Space, leaves it.
--   * Aiming over the cover works exactly as aiming anywhere else (the shoulder camera + PistolClient); firing
--     without aiming is U1's blind fire - the gun comes over the top and the shots scatter wide.
--   * The character is planted while in cover (ExternalMovement), so the shoulder camera's own facing and speed code
--     steps aside instead of fighting the cover.
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local RunService = game:GetService("RunService")
local ContextActionService = game:GetService("ContextActionService")
local UserInputService = game:GetService("UserInputService")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Attr = require(Shared:WaitForChild("Names")).Attr
local MoveInput = require(Shared:WaitForChild("MoveInput"))

local player = Players.LocalPlayer
local camScript = script.Parent:WaitForChild("ShoulderCamera")

local REACH = 3.6 -- studs ahead the cover search looks
local STAND_OFF = 1.25 -- studs the body sits out from the surface
local SLIDE_SPEED = 3.6
local COVER_MIN_TOP = 1.2 -- studs above the feet: waist high
local COVER_MAX_TOP = 6.2 -- never climb the invisible side of a building

local params = RaycastParams.new()
params.FilterType = Enum.RaycastFilterType.Exclude
params.RespectCanCollide = true
params.IgnoreWater = true

local function refreshFilter()
	local list = {}
	for _, p in Players:GetPlayers() do
		if p.Character then
			table.insert(list, p.Character)
		end
	end
	local debris = workspace:FindFirstChild("LocalDebris")
	if debris then table.insert(list, debris) end
	params.FilterDescendantsInstances = list
end

type Candidate = {
	part: BasePart,
	normal: Vector3,
	point: Vector3,
	tangent: Vector3,
	center: Vector3,
	minS: number,
	maxS: number,
	s: number,
	offset: number,
}

local inCover = false
local cover: Candidate? = nil
local coverObject: ObjectValue? = nil -- tells the camera which part to see past
local hiddenPart: BasePart? = nil -- the cover part, hidden on this screen only while you're against it
local hiddenShadow: boolean? = nil
local baseY = 0
local exitHeld = 0
local lastPrompt = ""
local lastKey = ""
local hadExternal = false

local function charParts(): (Model?, Humanoid?, BasePart?)
	local char = player.Character
	local hum = char and char:FindFirstChildOfClass("Humanoid")
	local root = char and char:FindFirstChild("HumanoidRootPart")
	return char, hum, (root :: BasePart?)
end

local function setPrompt(text: string, key: string)
	local char = player.Character
	if not char then return end
	if lastPrompt == text and lastKey == key then return end
	lastPrompt, lastKey = text, key
	char:SetAttribute(Attr.Prompt, text)
	char:SetAttribute(Attr.PromptKey, key)
end

local function clearPrompt()
	local char = player.Character
	if not char then return end
	if lastPrompt == "" then return end
	lastPrompt, lastKey = "", ""
	char:SetAttribute(Attr.Prompt, nil)
	char:SetAttribute(Attr.PromptKey, nil)
end

-- how far the part extends along the tangent, measured from its centre
local function halfAlong(part: BasePart, tangent: Vector3): number
	local axis = part.CFrame:VectorToObjectSpace(tangent)
	return (part.Size.X * math.abs(axis.X) + part.Size.Y * math.abs(axis.Y) + part.Size.Z * math.abs(axis.Z)) * 0.5
end

local function search(): Candidate?
	local char, hum, root = charParts()
	if not (char and hum and root) or hum.Health <= 0 then return nil end
	if hum.FloorMaterial == Enum.Material.Air or hum.PlatformStand or hum.Sit then return nil end
	if char:GetAttribute(Attr.Climbing) == true or char:GetAttribute(Attr.Sliding) == true then return nil end
	if char:GetAttribute("ExternalMovement") == true then return nil end
	refreshFilter()
	local origin = root.Position + Vector3.new(0, 0.5, 0)
	local heading = hum.MoveDirection
	local flat = Vector3.new(heading.X, 0, heading.Z)
	if flat.Magnitude < 0.15 then
		local look = root.CFrame.LookVector
		flat = Vector3.new(look.X, 0, look.Z)
	end
	if flat.Magnitude < 0.01 then return nil end
	heading = flat.Unit
	local feet = root.Position.Y - hum.HipHeight - 0.4
	local best: Candidate? = nil
	local bestScore = math.huge
	for _, off in ipairs({ 0, 22, -22, 44, -44 }) do
		local dir = CFrame.fromAxisAngle(Vector3.yAxis, math.rad(off)) * heading
		local hit = workspace:Raycast(origin, dir * REACH, params)
		if hit and hit.Instance:IsA("BasePart") then
			local part = hit.Instance
			local top = part.Position.Y + part.Size.Y * 0.5
			local outward = hit.Normal
			if math.abs(outward.Y) < 0.55
				and part.CanCollide and part.Transparency < 0.9 and part.CanQuery
				and top >= feet + COVER_MIN_TOP and top <= feet + COVER_MAX_TOP
			then
				-- nothing stacked directly above: a crate under another crate is not cover you can see or shoot over
				local overhead = workspace:Raycast(hit.Position, Vector3.new(0, 4.4, 0), params)
				if overhead then
					continue
				end
				-- the face has to have room for a body: no cover on a 0.4-stud post
				if part.Size.X > 1.2 or part.Size.Z > 1.2 then
					local score = hit.Distance + math.abs(off) * 0.02
					if score < bestScore then
						bestScore = score
						local normal = Vector3.new(outward.X, 0, outward.Z)
						if normal.Magnitude < 0.1 then
							normal = -dir
						end
						normal = normal.Unit
						local tangent = Vector3.new(normal.Z, 0, -normal.X)
						local point = hit.Position
						local center = Vector3.new(part.Position.X, root.Position.Y, part.Position.Z)
						local s = (point - part.Position):Dot(tangent)
						local half = math.max(halfAlong(part, tangent) - 0.6, 0)
						best = {
							part = part,
							normal = normal,
							point = point,
							tangent = tangent,
							center = center,
							minS = -half,
							maxS = half,
							s = math.clamp(s, -half, half),
							offset = halfAlong(part, normal) + STAND_OFF,
						}
					end
				end
			end
		end
	end
	return best
end

local function leave()
	if not inCover then return end
	inCover = false
	cover = nil
	exitHeld = 0
	local char = player.Character
	if char then
		char:SetAttribute(Attr.InCover, nil)
		char:SetAttribute(Attr.CoverNormal, nil)
		char:SetAttribute(Attr.CoverPart, nil)
		if not hadExternal then
			char:SetAttribute("ExternalMovement", nil)
		end
		clearPrompt()
	end
	hadExternal = false
	if hiddenPart then
		hiddenPart.LocalTransparencyModifier = 0
		hiddenPart.CastShadow = if hiddenShadow == nil then true else hiddenShadow
		hiddenPart = nil
		hiddenShadow = nil
	end
	if coverObject then
		coverObject:Destroy()
		coverObject = nil
	end
	ContextActionService:UnbindAction("UC_CoverExit")
end

local function enter(c: Candidate)
	local char, hum, root = charParts()
	if not (char and hum and root) then return end
	if inCover then
		-- cover to cover: restore the old face before hiding the new one
		if hiddenPart then
			hiddenPart.LocalTransparencyModifier = 0
			hiddenPart.CastShadow = if hiddenShadow == nil then true else hiddenShadow
			hiddenShadow = nil
		end
		if coverObject then coverObject:Destroy() coverObject = nil end
		inCover = false
	end
	local wasExternal = char:GetAttribute("ExternalMovement") == true
	baseY = root.Position.Y
	inCover = true
	hadExternal = wasExternal
	-- the camera looks through the face you're pressed against: exclude it from the camera's casts and hide it
	coverObject = Instance.new("ObjectValue")
	coverObject.Name = "CoverObject"
	coverObject.Value = c.part
	coverObject.Parent = char
	hiddenPart = c.part
	hiddenShadow = c.part.CastShadow
	c.part.LocalTransparencyModifier = 1
	c.part.CastShadow = false -- invisible, and it must not throw a shadow across the shot either
	c.s = (Vector3.new(c.point.X, baseY, c.point.Z) - c.center):Dot(c.tangent)
	c.s = math.clamp(c.s, c.minS, c.maxS)
	cover = c
	char:SetAttribute(Attr.InCover, true)
	char:SetAttribute(Attr.CoverNormal, c.normal)
	char:SetAttribute(Attr.CoverPart, c.part.Name)
	-- back to the cover, eyes out over it (the body stands out from the face, never inside the part)
	local planted = c.center + c.normal * c.offset + c.tangent * c.s
	planted = Vector3.new(planted.X, baseY, planted.Z)
	root.CFrame = CFrame.lookAt(planted, planted + c.normal)
	hum.WalkSpeed = 0
	if not wasExternal then
		char:SetAttribute("ExternalMovement", true)
	end
	camScript:SetAttribute(Attr.SetYaw, math.atan2(-c.normal.X, -c.normal.Z))
	setPrompt("AIM TO POP OUT  ·  FIRE TO BLIND FIRE", "C")
	ContextActionService:BindActionAtPriority("UC_CoverExit", function(_, state)
		if state == Enum.UserInputState.Begin then
			leave()
		end
		return Enum.ContextActionResult.Sink
	end, false, Enum.ContextActionPriority.High.Value + 20, Enum.KeyCode.Space, Enum.KeyCode.ButtonA)
end

ContextActionService:BindActionAtPriority("UC_Cover", function(_, state)
	if state ~= Enum.UserInputState.Begin then
		return Enum.ContextActionResult.Pass
	end
	if player:GetAttribute(Attr.InCutscene) == true then
		return Enum.ContextActionResult.Pass
	end
	if inCover then
		leave()
		return Enum.ContextActionResult.Sink
	end
	local c = search()
	if c then
		enter(c)
		return Enum.ContextActionResult.Sink
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.High.Value + 5, Enum.KeyCode.C, Enum.KeyCode.ButtonB)

-- touch: a COVER button that appears whenever there is something to take cover behind
local TB = require(script.Parent:WaitForChild("TouchButtons"))
TB.add("cover", { label = "COVER", slot = 8, onPress = function()
	if inCover then
		leave()
		return
	end
	local c = search()
	if c then enter(c) end
end })

-- test hook (Studio / dev panel): the player's DebugCover attribute toggles cover from the nearest surface
player:GetAttributeChangedSignal("DebugCover"):Connect(function()
	if player:GetAttribute("DebugCover") ~= true then return end
	player:SetAttribute("DebugCover", nil)
	if inCover then
		leave()
	else
		local c = search()
		if c then enter(c) end
	end
end)

player.CharacterAdded:Connect(function()
	inCover = false
	cover = nil
	hadExternal = false
	lastPrompt, lastKey = "", ""
end)

RunService.Heartbeat:Connect(function(dt)
	local char, hum, root = charParts()
	if not (char and hum and root) or hum.Health <= 0 then
		if inCover then leave() end
		camScript:SetAttribute(Attr.CoverAim, nil)
		return
	end
	if player:GetAttribute(Attr.InCutscene) == true or char:GetAttribute(Attr.Climbing) == true then
		if inCover then leave() end
		return
	end

	local aim = camScript:GetAttribute(Attr.AimInput) == true
	char:SetAttribute(Attr.CoverAim, inCover and aim)

	local held = cover
	if inCover and held then
		local c = held
		if not c.part.Parent then
			leave()
			return
		end
		-- slide along the face
		local move = MoveInput.vector()
		c.s = math.clamp(c.s + move.X * SLIDE_SPEED * dt, c.minS, c.maxS)
		local pos = c.center + c.tangent * c.s + c.normal * c.offset
		pos = Vector3.new(pos.X, baseY, pos.Z)
		root.CFrame = CFrame.lookAt(pos, pos + c.normal)
		hum.WalkSpeed = 0
		TB.show("cover", true)
		-- pushing away from the cover for a moment steps out of it
		if move.Z > 0.65 then
			exitHeld += dt
			if exitHeld > 0.22 then
				leave()
			end
		else
			exitHeld = 0
		end
		return
	end

	-- not in cover: look for something to take it behind, and tell the player
	local c = search()
	if script:GetAttribute("HasCover") ~= (c ~= nil) then
		script:SetAttribute("HasCover", c ~= nil)
	end
	if c then
		setPrompt("TAKE COVER", "C")
		TB.show("cover", true)
	else
		clearPrompt()
		TB.show("cover", false)
	end
end)
