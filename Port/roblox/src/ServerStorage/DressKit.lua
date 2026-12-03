-- DRESS KIT (edit-time only): helpers used to dress the course buildings with facade and rooftop detail.
-- Facade grid (texture rbxassetid://87303006865756, 24 x 48 tile): bays every 6 studs, floors every 12 studs, counted
-- from each face's left edge (as seen from outside) and from the top of the body. Glass runs 0.75..5.25 across a bay
-- and 3..12 down a floor; the spandrel band is the top 2.25 of each floor.
local CollectionService = game:GetService("CollectionService")
local S = game:GetService("ServerStorage"):WaitForChild("PropStaging")

local K = {}
K.GRIME = "rbxassetid://85995428492076"
K.rng = Random.new(2026)

function K.part(parent, name, size, cf, mat, color, opts)
	opts = opts or {}
	local p = Instance.new(opts.class or "Part")
	p.Name = name
	p.Anchored = true
	if opts.shape then
		p.Shape = opts.shape
	end
	p.Size = size
	p.CFrame = cf
	p.Material = mat or Enum.Material.Concrete
	p.Color = color or Color3.fromRGB(120, 116, 110)
	p.TopSurface, p.BottomSurface = Enum.SurfaceType.Smooth, Enum.SurfaceType.Smooth
	if opts.deco then
		p.CanCollide, p.CanQuery, p.CanTouch = false, false, false
	end
	if opts.transparency then
		p.Transparency = opts.transparency
	end
	if opts.reflectance then
		p.Reflectance = opts.reflectance
	end
	if opts.noShadow then
		p.CastShadow = false
	end
	p.Parent = parent
	return p
end

-- a box stretched from a to b
function K.seg(parent, name, a, b, w, h, mat, color, opts)
	return K.part(parent, name, Vector3.new(w, h, (b - a).Magnitude), CFrame.lookAt((a + b) / 2, b), mat, color, opts)
end

-- a round pipe from a to b
function K.pipe(parent, name, a, b, d, mat, color, opts)
	opts = opts or {}
	opts.shape = Enum.PartType.Cylinder
	local len = (b - a).Magnitude
	return K.part(parent, name, Vector3.new(len, d, d), CFrame.lookAt((a + b) / 2, b) * CFrame.Angles(0, math.rad(90), 0), mat, color, opts)
end

function K.tex(p, face, id, u, v, transp)
	local t = Instance.new("Texture")
	t.Texture, t.Face, t.StudsPerTileU, t.StudsPerTileV = id, face, u, v
	t.OffsetStudsU, t.OffsetStudsV = K.rng:NextNumber(0, u), K.rng:NextNumber(0, v)
	t.Transparency = transp or 0
	t.Parent = p
	return t
end

function K.folder(parent, name)
	local f = parent:FindFirstChild(name)
	if f then
		f:Destroy()
	end
	f = Instance.new("Folder")
	f.Name = name
	f.Parent = parent
	return f
end

-- a copy of a staged store model, cleaned (no scripts, sounds or insert tags), anchored, scaled and stood on `pos`
-- (bottom centre) turned `yaw` degrees. deco = no collision (small stuff players shouldn't snag on).
function K.place(name, parent, pos, yaw, scale, opts)
	opts = opts or {}
	local c = S[name]:Clone()
	for _, t in CollectionService:GetTags(c) do
		CollectionService:RemoveTag(c, t)
	end
	for _, d in c:GetDescendants() do
		if d:IsA("LuaSourceContainer") or d:IsA("Sound") then
			d:Destroy()
		elseif d:IsA("BasePart") then
			d.Anchored = true
			for _, t in CollectionService:GetTags(d) do
				CollectionService:RemoveTag(d, t)
			end
			if opts.deco then
				d.CanCollide, d.CanQuery, d.CanTouch = false, false, false
			end
		end
	end
	if scale and scale ~= 1 then
		c:ScaleTo(scale)
	end
	local pv = c:GetPivot()
	local bb, size = c:GetBoundingBox()
	local off = pv:ToObjectSpace(bb)
	local want = CFrame.new(pos + Vector3.new(0, size.Y / 2 + (opts.lift or 0), 0)) * CFrame.Angles(0, math.rad(yaw or 0), 0) * (opts.rot or CFrame.identity)
	c:PivotTo(want * off:Inverse())
	c.Name = opts.rename or name
	c.Parent = parent
	return c, size
end

---------------------------------------------------------------- facade faces
-- faces of an axis-aligned body: origin = the left edge at the top as seen from outside, t = to the viewer's right,
-- n = outwards
function K.faces(body)
	local p, s = body.Position, body.Size
	local top = p.Y + s.Y / 2
	local x0, x1, z0, z1 = p.X - s.X / 2, p.X + s.X / 2, p.Z - s.Z / 2, p.Z + s.Z / 2
	return {
		S = { o = Vector3.new(x0, top, z1), t = Vector3.xAxis, n = Vector3.zAxis, w = s.X },
		N = { o = Vector3.new(x1, top, z0), t = -Vector3.xAxis, n = -Vector3.zAxis, w = s.X },
		E = { o = Vector3.new(x1, top, z1), t = -Vector3.zAxis, n = Vector3.xAxis, w = s.Z },
		W = { o = Vector3.new(x0, top, z0), t = Vector3.zAxis, n = -Vector3.xAxis, w = s.Z },
	}, top
end

-- world point on a face: u along it, y = height, out = distance off the wall
function K.at(face, u, y, out)
	return Vector3.new(face.o.X, y, face.o.Z) + face.t * u + face.n * (out or 0)
end

-- face-aligned CFrame (look = outwards)
function K.frame(face, u, y, out)
	local p = K.at(face, u, y, out)
	return CFrame.lookAt(p, p + face.n)
end

return K
