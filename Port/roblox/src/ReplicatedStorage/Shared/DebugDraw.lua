--!strict
-- DEBUG DRAW (client): Naughty Dog-style debug drawing - thin lines, lat-long wireframe spheres, circles, boxes and
-- text drawn over the world, like the dev builds of Uncharted 4. Any client script can call these every frame; what's
-- queued is drawn on top of everything for that one frame, then cleared:
--   DebugDraw.line(a, b, color)            DebugDraw.sphere(centre, radius, color)
--   DebugDraw.circle(centre, radius, color, normal?)   DebugDraw.box(cframe, size, color)
--   DebugDraw.text(position, text, color, offset?)     -- beside the point; rich text allowed
-- Nothing is queued or drawn unless DebugDraw.enabled is true (the DevDebugDraw script sets it: developers only, F4).
-- Lines are drawn in screen space, so they're always the same thin width and show in Studio screen captures.
local RunService = game:GetService("RunService")
local Players = game:GetService("Players")

local DebugDraw = {
	enabled = false,
	maxLines = 3000,
	thickness = 1.6,
}

type Seg = { a: Vector3, b: Vector3, color: Color3 }
type Txt = { p: Vector3, text: string, color: Color3, offset: Vector2 }
local segs: { Seg } = {}
local texts: { Txt } = {}

function DebugDraw.line(a: Vector3, b: Vector3, color: Color3)
	if DebugDraw.enabled and #segs < DebugDraw.maxLines then
		table.insert(segs, { a = a, b = b, color = color })
	end
end

local function ring(c: Vector3, u: Vector3, v: Vector3, r: number, n: number, color: Color3)
	local prev = c + u * r
	for k = 1, n do
		local t = k / n * math.pi * 2
		local p = c + (u * math.cos(t) + v * math.sin(t)) * r
		DebugDraw.line(prev, p, color)
		prev = p
	end
end

function DebugDraw.circle(c: Vector3, r: number, color: Color3, normal: Vector3?)
	if not DebugDraw.enabled then
		return
	end
	local nrm = (normal or Vector3.yAxis).Unit
	local u = nrm:Cross(if math.abs(nrm.Y) < 0.9 then Vector3.yAxis else Vector3.xAxis).Unit
	local v = nrm:Cross(u)
	ring(c, u, v, r, math.clamp(math.floor(r * 4), 24, 48), color)
end

-- lat-long sphere: seven latitude rings and six meridian circles (twelve meridians), like ND's debug spheres
local LATS = { -67.5, -45, -22.5, 0, 22.5, 45, 67.5 }
function DebugDraw.sphere(c: Vector3, r: number, color: Color3)
	if not DebugDraw.enabled then
		return
	end
	for _, lat in LATS do
		local a = math.rad(lat)
		ring(c + Vector3.yAxis * (math.sin(a) * r), Vector3.xAxis, Vector3.zAxis, math.cos(a) * r, 16, color)
	end
	for k = 0, 5 do
		local a = k / 6 * math.pi
		ring(c, Vector3.new(math.cos(a), 0, math.sin(a)), Vector3.yAxis, r, 16, color)
	end
end

function DebugDraw.box(cf: CFrame, size: Vector3, color: Color3)
	if not DebugDraw.enabled then
		return
	end
	local h = size * 0.5
	local p = {}
	for i = 0, 7 do
		local x = if i % 2 == 0 then -h.X else h.X
		local y = if math.floor(i / 2) % 2 == 0 then -h.Y else h.Y
		local z = if i < 4 then -h.Z else h.Z
		p[i] = cf * Vector3.new(x, y, z)
	end
	for _, e in { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } } do
		DebugDraw.line(p[e[1]], p[e[2]], color)
	end
end

function DebugDraw.text(p: Vector3, text: string, color: Color3, offset: Vector2?)
	if DebugDraw.enabled and #texts < 200 then
		table.insert(texts, { p = p, text = text, color = color, offset = offset or Vector2.new(8, -8) })
	end
end

-- renderer: projects the queue onto the screen once per frame, after everything else has queued
if RunService:IsClient() then
	local MONO = Font.fromEnum(Enum.Font.RobotoMono)
	local NEAR = -0.15 -- camera-space depth where lines get clipped
	local gui: ScreenGui? = nil
	local linePool: { Frame } = {}
	local textPool: { TextLabel } = {}
	local usedLines, usedTexts = 0, 0

	local function ensureGui(): ScreenGui
		if gui and gui.Parent then
			return gui
		end
		local player = Players.LocalPlayer
		local g = Instance.new("ScreenGui")
		g.Name = "DebugDraw"
		g.ResetOnSpawn = false
		g.IgnoreGuiInset = true
		g.DisplayOrder = 28
		g.Parent = player:WaitForChild("PlayerGui")
		gui = g
		table.clear(linePool)
		table.clear(textPool)
		usedLines, usedTexts = 0, 0
		return g
	end

	local function lineFrame(i: number): Frame
		local f = linePool[i]
		if not f then
			f = Instance.new("Frame")
			f.AnchorPoint = Vector2.new(0.5, 0.5)
			f.BorderSizePixel = 0
			f.Parent = ensureGui()
			linePool[i] = f
		end
		return f
	end

	local function textLabel(i: number): TextLabel
		local t = textPool[i]
		if not t then
			t = Instance.new("TextLabel")
			t.BackgroundTransparency = 1
			t.AutomaticSize = Enum.AutomaticSize.XY
			t.Size = UDim2.fromOffset(0, 0)
			t.FontFace = MONO
			t.TextSize = 12
			t.RichText = true
			t.TextXAlignment = Enum.TextXAlignment.Left
			t.TextYAlignment = Enum.TextYAlignment.Top
			t.TextStrokeTransparency = 0.2
			t.ZIndex = 2
			t.Parent = ensureGui()
			textPool[i] = t
		end
		return t
	end

	RunService:BindToRenderStep("DebugDraw", Enum.RenderPriority.Last.Value + 1, function()
		if #segs == 0 and #texts == 0 and usedLines == 0 and usedTexts == 0 then
			return
		end
		local cam = workspace.CurrentCamera
		local ccf = cam.CFrame
		local vp = cam.ViewportSize
		local n = 0
		for _, s in segs do
			local a, b = s.a, s.b
			local za, zb = ccf:PointToObjectSpace(a).Z, ccf:PointToObjectSpace(b).Z
			if za > NEAR and zb > NEAR then
				continue
			end
			if za > NEAR then
				a = a + (b - a) * ((NEAR - za) / (zb - za))
			elseif zb > NEAR then
				b = b + (a - b) * ((NEAR - zb) / (za - zb))
			end
			local pa, pb = cam:WorldToViewportPoint(a), cam:WorldToViewportPoint(b)
			if (pa.X < 0 and pb.X < 0) or (pa.X > vp.X and pb.X > vp.X) or (pa.Y < 0 and pb.Y < 0) or (pa.Y > vp.Y and pb.Y > vp.Y) then
				continue
			end
			local dx, dy = pb.X - pa.X, pb.Y - pa.Y
			local len = math.sqrt(dx * dx + dy * dy)
			if len < 0.5 then
				continue
			end
			n += 1
			local f = lineFrame(n)
			f.Position = UDim2.fromOffset((pa.X + pb.X) * 0.5, (pa.Y + pb.Y) * 0.5)
			f.Size = UDim2.fromOffset(len + 0.5, DebugDraw.thickness)
			f.Rotation = math.deg(math.atan2(dy, dx))
			f.BackgroundColor3 = s.color
			f.Visible = true
		end
		for i = n + 1, usedLines do
			linePool[i].Visible = false
		end
		usedLines = n

		local m = 0
		for _, t in texts do
			if ccf:PointToObjectSpace(t.p).Z > NEAR then
				continue
			end
			local v, onScreen = cam:WorldToViewportPoint(t.p)
			if not onScreen then
				continue
			end
			m += 1
			local l = textLabel(m)
			if l.Text ~= t.text then
				l.Text = t.text
			end
			l.TextColor3 = t.color
			l.Position = UDim2.fromOffset(v.X + t.offset.X, v.Y + t.offset.Y)
			l.Visible = true
		end
		for i = m + 1, usedTexts do
			textPool[i].Visible = false
		end
		usedTexts = m
		table.clear(segs)
		table.clear(texts)
	end)
end

return DebugDraw
