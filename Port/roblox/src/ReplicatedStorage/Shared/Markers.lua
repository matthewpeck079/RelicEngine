--!strict
-- MARKERS: positions in the world come from marker parts (workspace.Markers, tagged "Marker"), not numbers typed into
-- scripts. Move a marker in Studio and everything that uses it follows. Each lookup has a fallback, so a missing
-- marker never breaks the game (it just warns once).
--   Markers.get(name) -> the marker part (or nil)
--   Markers.cframe(name, fallback) / Markers.position(name, fallback) / Markers.size(name, fallback)
local Markers = {}
local warned: { [string]: boolean } = {}

function Markers.get(name: string, timeout: number?): BasePart?
	local folder = workspace:FindFirstChild("Markers") or workspace:WaitForChild("Markers", timeout or 10)
	local p = folder and (folder:FindFirstChild(name) or folder:WaitForChild(name, timeout or 10))
	if not p and not warned[name] then
		warned[name] = true
		warn("[Markers] no marker named " .. name .. " in workspace.Markers - using the built-in fallback")
	end
	return p :: BasePart?
end

function Markers.cframe(name: string, fallback: CFrame): CFrame
	local p = Markers.get(name)
	return if p then p.CFrame else fallback
end

function Markers.position(name: string, fallback: Vector3): Vector3
	local p = Markers.get(name)
	return if p then p.Position else fallback
end

function Markers.size(name: string, fallback: Vector3): Vector3
	local p = Markers.get(name)
	return if p then p.Size else fallback
end

return Markers
