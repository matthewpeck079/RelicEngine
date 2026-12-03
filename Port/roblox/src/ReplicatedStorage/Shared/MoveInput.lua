--!strict
-- MOVE INPUT (client): the movement stick, read one way by every script that needs it (Locomotion, ClimbController,
-- ShoulderCamera).
--   MoveInput.controls()  the PlayerModule's controls (waits for the PlayerModule the first time; nil if there's none)
--   MoveInput.vector()    the stick as the player pushes it: x right, z back (like GetMoveVector), length 0 to 1.
--                         Keys always give a full push; a thumbstick gives how far it's pushed
--   MoveInput.analog()    moving with an analog stick (a gamepad thumbstick or the on-screen thumbstick), where how far
--                         it's pushed means something - keys don't count
--   MoveInput.jumpHeld()  the jump button is held down right now (Space, gamepad A or the on-screen jump button)
--   MoveInput.jumpPresses() how many times the jump button has gone down (counts taps shorter than a frame too)
--   MoveInput.jumpTracked() jumpHeld() / jumpPresses() follow every device (the PlayerModule's JumpAction); if not,
--                         presses have to come from UserInputService.JumpRequest
-- Testing hooks (attributes on this ModuleScript): DebugStick (Vector3, x right, z back) stands in for the stick,
-- DebugAnalog (true) makes it count as an analog stick, DebugJumpHeld (true / false) stands in for the jump button.
local Players = game:GetService("Players")
local StarterPlayer = game:GetService("StarterPlayer")
local UserInputService = game:GetService("UserInputService")

export type Controls = { GetMoveVector: (any) -> Vector3 }

local MoveInput = {}

local controls: Controls? = nil
local jumpAction: any = nil -- the PlayerModule's JumpAction (an InputAction, held = true), when it has one
local jumpPressCount = 0
script:GetAttributeChangedSignal("DebugJumpHeld"):Connect(function()
	if script:GetAttribute("DebugJumpHeld") == true then
		jumpPressCount += 1
	end
end)
local state = "none" -- "none", "finding", "done"

-- the default PlayerModule lives in PlayerScripts on older setups and directly in StarterPlayer on newer ones; the
-- input-action PlayerModule is read straight off its MoveAction (x right, y forward)
local function find(): Controls?
	local player = Players.LocalPlayer
	local pm = player:WaitForChild("PlayerScripts"):FindFirstChild("PlayerModule") or StarterPlayer:FindFirstChild("PlayerModule")
	if not pm then
		pm = StarterPlayer:WaitForChild("PlayerModule", 5) or player.PlayerScripts:FindFirstChild("PlayerModule")
	end
	if not pm then
		return nil
	end
	local ja = pm:FindFirstChild("JumpAction", true)
	local spm = StarterPlayer:FindFirstChild("PlayerModule")
	if not ja and spm then
		ja = spm:FindFirstChild("JumpAction", true)
	end
	if ja and ja:IsA("InputAction") and jumpAction ~= ja then
		jumpAction = ja
		ja.Pressed:Connect(function()
			jumpPressCount += 1
		end)
	end
	local ok, mod = pcall(require, pm)
	if ok and type(mod) == "table" and mod.GetControls then
		return mod:GetControls()
	end
	local action = pm:FindFirstChild("MoveAction", true)
	if action and action:IsA("InputAction") then
		return {
			GetMoveVector = function()
				local s = action:GetState()
				return if typeof(s) == "Vector2" then Vector3.new(s.X, 0, -s.Y) else Vector3.zero
			end,
		}
	end
	return nil
end

function MoveInput.controls(): Controls?
	if state == "done" then
		return controls
	end
	if state == "finding" then
		while state == "finding" do
			task.wait()
		end
		return controls
	end
	state = "finding"
	controls = find()
	state = "done"
	return controls
end

function MoveInput.vector(): Vector3
	local dbg = script:GetAttribute("DebugStick")
	if typeof(dbg) == "Vector3" then
		return dbg
	end
	if state == "none" then
		task.spawn(MoveInput.controls)
	end
	local c = controls
	if c then
		return c:GetMoveVector()
	end
	return Vector3.zero
end

function MoveInput.jumpHeld(): boolean
	local dbg = script:GetAttribute("DebugJumpHeld")
	if dbg ~= nil then
		return dbg == true
	end
	if state == "none" then
		task.spawn(MoveInput.controls)
	end
	if jumpAction then
		return jumpAction:GetState() == true
	end
	return UserInputService:IsKeyDown(Enum.KeyCode.Space)
		or UserInputService:IsGamepadButtonDown(Enum.UserInputType.Gamepad1, Enum.KeyCode.ButtonA)
end

function MoveInput.jumpPresses(): number
	if state == "none" then
		task.spawn(MoveInput.controls)
	end
	return jumpPressCount
end

function MoveInput.jumpTracked(): boolean
	return jumpAction ~= nil or script:GetAttribute("DebugJumpHeld") ~= nil
end

function MoveInput.analog(): boolean
	if script:GetAttribute("DebugAnalog") == true then
		return true
	end
	local t = UserInputService:GetLastInputType()
	return t == Enum.UserInputType.Touch or string.sub(t.Name, 1, 7) == "Gamepad"
end

return MoveInput
