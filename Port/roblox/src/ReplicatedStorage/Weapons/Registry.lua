--!strict
-- WEAPONS REGISTRY: every weapon in the game is one entry here. To add a gun:
--   1. put its model in ServerStorage.Weapons (a "Frame" part with Grip / Muzzle / Ejection / MagBase / SlideRear /
--      SupportGrip / HolsterPoint attachments, like the CZ75), 2. add its numbers to GameSettings, 3. add an entry here.
-- The server equips the default weapon on spawn and marks the character with the Weapon attribute; every script finds
-- the equipped gun through Registry.equipped(char) instead of looking for a hard-coded name.
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Settings = require(game:GetService("ReplicatedStorage"):WaitForChild("GameSettings"))

export type Weapon = {
	Id: string,
	Name: string,
	Kind: string, -- "Pistol" (poses, reload choreography and sounds are built for this kind)
	Slot: string, -- "Sidearm" (holstered on the right thigh) or "LongGun"
	Template: string, -- model name in ServerStorage.Weapons (and the model's name on the character)
	Stats: { [string]: any }, -- tuning from GameSettings
	Sounds: { [string]: number },
	GripY: number, -- grip centre along the hand (toward the fingers)
}

local Registry = {}

Registry.Weapons = {
	CZ75 = {
		Id = "CZ75",
		Name = Settings.Pistol.Name,
		Kind = "Pistol",
		Slot = "Sidearm",
		Template = "CZ75",
		Stats = Settings.Pistol,
		Sounds = {
			Fire = 74125264456927,
			FireAlt = 84472695849156,
			Reload = 138248399002834,
			Slide = 123026044968461,
			Dry = 72166668675269,
			Casing = 9113631210,
			Impact = 79671891898982,
			ImpactAlt = 131554175554758,
		},
		GripY = -0.12,
	} :: Weapon,
	AK47 = {
		Id = "AK47",
		Name = Settings.Rifle.Name,
		Kind = "Rifle",
		Slot = "LongGun",
		Template = "AK47",
		Stats = Settings.Rifle,
		Sounds = {
			Fire = 74125264456927,
			FireAlt = 84472695849156,
			Reload = 138248399002834,
			Slide = 123026044968461,
			Dry = 72166668675269,
			Casing = 9113631210,
			Impact = 79671891898982,
			ImpactAlt = 131554175554758,
		},
		GripY = -0.15,
	} :: Weapon,
	PM9 = {
		Id = "PM9",
		Name = Settings.Pistol2.Name,
		Kind = "Pistol",
		Slot = "Sidearm",
		Template = "CZ75", -- the same rig, so the pose maths and reload choreography carry over
		Stats = Settings.Pistol2,
		Sounds = {
			Fire = 74125264456927,
			FireAlt = 84472695849156,
			Reload = 138248399002834,
			Slide = 123026044968461,
			Dry = 72166668675269,
			Casing = 9113631210,
			Impact = 79671891898982,
			ImpactAlt = 131554175554758,
		},
		GripY = -0.12,
	} :: Weapon,
}

-- what everyone spawns with
Registry.Default = "CZ75"
-- the two sidearm slots every player carries (U1: one sidearm in hand, one carried)
Registry.Loadout = { "CZ75", "AK47" }

function Registry.get(id: string?): Weapon
	return Registry.Weapons[id or Registry.Default] or Registry.Weapons[Registry.Default]
end

-- the weapon a character has equipped, and its model on them (nil if none)
function Registry.equipped(char: Instance?): (Weapon?, Model?)
	if not char then
		return nil, nil
	end
	local def = Registry.get(char:GetAttribute(Attr.Weapon) :: string?)
	local model = char:FindFirstChild(def.Template) :: Model?
	return def, model
end

return Registry
