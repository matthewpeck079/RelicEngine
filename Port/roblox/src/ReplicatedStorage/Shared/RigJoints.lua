-- RIG JOINTS: convert an R15 rig's AnimationConstraints into Motor6D joints so client scripts can drive them.
-- (AnimationConstraints are not replicated to clients; Motor6D joints are.) Ball sockets are removed because the
-- Motor6D chain holds the limbs for animated NPCs.
local H = {}

function H.toMotor6D(model: Model)
	local list = {}
	for _, d in ipairs(model:GetDescendants()) do
		if d:IsA("AnimationConstraint") then
			table.insert(list, d)
		end
	end
	for _, d in ipairs(list) do
		local m = Instance.new("Motor6D")
		m.Name = d.Name
		m.Part0 = d.Part0
		m.Part1 = d.Part1
		m.C0 = d.C0
		m.C1 = d.C1
		m.Parent = d.Parent
		d:Destroy()
	end
	for _, d in ipairs(model:GetDescendants()) do
		if d:IsA("BallSocketConstraint") then
			d:Destroy()
		end
	end
end

return H
