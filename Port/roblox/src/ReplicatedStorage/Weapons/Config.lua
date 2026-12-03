-- CZ 75 B pistol settings (shared by server and clients).
-- Real gun: 9x19 mm, 16-round double-stack magazine + 1 in the chamber, DA/SA, fixed 3-dot sights, last-shot hold-open.
-- The weapon comes from Weapons.Registry (its numbers from GameSettings).
local Registry = require(script.Parent:WaitForChild("Registry"))
local W = Registry.get(Registry.Default)
local P = W.Stats
local C = {}
C.Id = W.Id
C.Template = W.Template
C.Name = W.Name
C.MagSize = P.MagSize -- rounds in a magazine; +1 more when you reload with one still chambered
C.Reserve = P.Reserve -- spare rounds you spawn with
C.FireInterval = P.FireInterval -- fastest it fires (semi-auto: one shot per trigger pull)
C.Damage = P.Damage
C.Range = P.Range
-- accuracy (degrees of cone): steady when aimed, wider moving, from the hip and after each shot
C.SpreadAim = 0.35
C.SpreadHip = P.HipFireSpread
C.SpreadMoving = P.MovingSpread -- per stud/s of movement
C.SpreadPerShot = 0.55
C.SpreadMax = 3.5
C.SpreadRecover = 5 -- how fast the bloom settles (per second)
C.ReloadTime = P.ReloadTime -- with a round still chambered
C.ReloadEmptyTime = P.ReloadEmptyTime -- from slide-lock: needs the slide released
C.RecoilPitch = P.RecoilKick -- how far the reticle dot jumps per shot (degrees); the camera barely moves
C.RecoilYaw = P.RecoilSideways
C.HipFireHold = 0.6 -- firing without aiming raises the gun this long
C.GripY = W.GripY -- grip centre along the hand (toward the fingers)
C.Sounds = W.Sounds
-- where the gun sits in a hand: barrel along the fingers (-Y of the hand), slide top up (-Z of the hand)
C.HandGrip = CFrame.new(0, C.GripY, 0) * CFrame.fromMatrix(Vector3.zero, Vector3.new(0, -1, 0), Vector3.new(0, 0, -1))
-- in the holster on the outside of the right thigh: muzzle down, slide forward, grip back
function C.HolsterGrip(leg)
	return CFrame.new(leg.Size.X / 2 + 0.16, -0.05, 0.05) * CFrame.fromMatrix(Vector3.zero, Vector3.new(0, -1, 0), Vector3.new(0, 0, -1))
end
-- Where the left hand holds a fresh magazine, in the gun Frame's space, when that magazine is fully seated: palm
-- (+X of a left hand) flat under the mag's base, fingers forward along the gun. The reload animation and the mag
-- that appears in the hand both use this, so the held mag lines up with the mag well and slides straight in.
-- Returns the hand CFrame and the mag's long axis (base -> top), both in Frame space.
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
