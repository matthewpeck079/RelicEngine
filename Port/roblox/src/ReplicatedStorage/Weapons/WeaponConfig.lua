-- WEAPON CONFIG (per id): the same runtime numbers Weapons.Config builds for the default pistol, but for any
-- registry weapon. PistolClient swaps between slots by building one of these; GunPose keeps using the default.
local Registry = require(script.Parent:WaitForChild("Registry"))

local function build(id)
	local W = Registry.get(id)
	local P = W.Stats
	local C = {}
	C.Id = W.Id
	C.Template = W.Template
	C.Name = W.Name
	C.Slot = W.Slot
	C.MagSize = P.MagSize
	C.Reserve = P.Reserve
	C.FireInterval = P.FireInterval
	C.Damage = P.Damage
	C.Range = P.Range
	C.SpreadAim = 0.35
	C.SpreadHip = P.HipFireSpread
	C.SpreadMoving = P.MovingSpread
	C.SpreadPerShot = 0.55
	C.SpreadMax = 3.5
	C.SpreadRecover = 5
	C.ReloadTime = P.ReloadTime
	C.ReloadEmptyTime = P.ReloadEmptyTime
	C.RecoilPitch = P.RecoilKick
	C.RecoilYaw = P.RecoilSideways
	C.HipFireHold = 0.6
	C.Auto = P.Auto == true -- hold the trigger for long guns
	C.GripY = W.GripY
	C.Sounds = W.Sounds
	C.HandGrip = CFrame.new(0, C.GripY, 0) * CFrame.fromMatrix(Vector3.zero, Vector3.new(0, -1, 0), Vector3.new(0, 0, -1))
	function C.HolsterGrip(leg)
		return CFrame.new(leg.Size.X / 2 + 0.16, -0.05, 0.05) * CFrame.fromMatrix(Vector3.zero, Vector3.new(0, -1, 0), Vector3.new(0, 0, -1))
	end
	function C.MagHand(gun, half)
		local frame = gun:FindFirstChild("Frame")
		local mag = gun:FindFirstChild("Magazine")
		local mb = frame and frame:FindFirstChild("MagBase")
		if not (frame and mag and mb) then
			return nil
		end
		local rel = frame.CFrame:ToObjectSpace(mag.CFrame)
		local base = mb.Position
		local axis = rel.Position - base
		axis = if axis.Magnitude > 1e-3 then axis.Unit else Vector3.yAxis
		local fwd = Vector3.new(0, 0, -1)
		fwd = (fwd - axis * fwd:Dot(axis)).Unit
		return CFrame.fromMatrix(base - axis * ((half or 0.15) + 0.02), axis, -fwd), axis
	end
	return C
end

return {
	forWeapon = build,
	default = build(Registry.Default),
}
