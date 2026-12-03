--!strict
-- STORY CLIENT: the title screen, the chapter menu, cutscenes (letterbox, camera moves, subtitles, skip), chapter
-- cards, the AUTOSAVING notice and each chapter's lighting. All content is data in ReplicatedStorage.Story; the
-- save and chapter starts are StoryServer's.
--
-- Flow: join -> title (press any button) -> Continue / New Game / Chapters -> the server puts you in the chapter ->
-- intro cutscene (new game / chapter select) -> chapter card -> play. Reaching the chapter's end plays its closing
-- cutscene, then CHAPTER COMPLETE, then back to the title. Checkpoints autosave (bottom-left notice).
-- Build screen: before the boot cards, a dev (Studio / the game's owner) picks REGULAR (the game as players get it,
-- every dev tool off) or DEV BUILD (skips the boot cards and title, straight to a Level Select; a chapter starts at its
-- opening cutscene). Everyone else never sees it and plays Regular.
-- Test hooks (attributes on this script, in Play): SkipTitle = true starts New Game straight away (as a Dev build).
local ContextActionService = game:GetService("ContextActionService")
local Lighting = game:GetService("Lighting")
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local RunService = game:GetService("RunService")
local TweenService = game:GetService("TweenService")
local UserInputService = game:GetService("UserInputService")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Net = require(Shared:WaitForChild("Net"))
local Names = require(Shared:WaitForChild("Names"))
local Markers = require(Shared:WaitForChild("Markers"))
local Story = require(ReplicatedStorage:WaitForChild("Story"))
local Attr = Names.Attr

local ev = Net.event("Story")
local lp = Players.LocalPlayer
local camScript = script.Parent:WaitForChild("ShoulderCamera")
local Dev = { on = false, access = require(Shared:WaitForChild("DevAccess")) } -- the build screen's choice + its UI
local K: any = {} -- UI constants (fonts, colours, image ids) in one table: keeps this script under Luau's 200-local limit
local toFront: () -> () -- the title (Regular) or the Level Select (Dev): where "quit" and the last chapter's end go

local SERIF = Font.new("rbxasset://fonts/families/Merriweather.json", Enum.FontWeight.Bold)
local SANS = Font.new("rbxasset://fonts/families/Montserrat.json", Enum.FontWeight.SemiBold)
local SANS_LIGHT = Font.new("rbxasset://fonts/families/Montserrat.json", Enum.FontWeight.Regular)
local GOLD = Color3.fromRGB(232, 196, 128)
local DIM = Color3.fromRGB(150, 146, 136)
local WHITE = Color3.fromRGB(240, 236, 226)

---------------------------------------------------------------------------------------------------------- UI
local gui = Instance.new("ScreenGui")
gui.Name = "Story"
gui.ResetOnSpawn = false
gui.IgnoreGuiInset = true
gui.DisplayOrder = 60
gui.ZIndexBehavior = Enum.ZIndexBehavior.Sibling
gui.Parent = lp:WaitForChild("PlayerGui")

local function make(class: string, props: { [string]: any }, parent: Instance?): any
	local o = Instance.new(class)
	for k, v in props do
		(o :: any)[k] = v
	end
	o.Parent = parent or gui
	return o
end
local function label(props: { [string]: any }, parent: Instance?): TextLabel
	props.BackgroundTransparency = 1
	props.TextColor3 = props.TextColor3 or WHITE
	return make("TextLabel", props, parent)
end
local function tween(o: Instance, t: number, props: { [string]: any }, style: Enum.EasingStyle?): Tween
	local tw = TweenService:Create(o, TweenInfo.new(t, style or Enum.EasingStyle.Quad, Enum.EasingDirection.InOut), props)
	tw:Play()
	return tw
end

-- full-screen black for fades (top of everything)
local black = make("Frame", { Name = "Fade", Size = UDim2.fromScale(1, 1), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0, ZIndex = 100 })

-- letterbox bars
local barTop = make("Frame", { Name = "BarTop", Size = UDim2.fromScale(1, 0), BackgroundColor3 = Color3.new(0, 0, 0), BorderSizePixel = 0, ZIndex = 20 })
local barBot = make("Frame", { Name = "BarBottom", AnchorPoint = Vector2.new(0, 1), Position = UDim2.fromScale(0, 1), Size = UDim2.fromScale(1, 0), BackgroundColor3 = Color3.new(0, 0, 0), BorderSizePixel = 0, ZIndex = 20 })

-- subtitles
local subtitle = label({ Name = "Subtitle", AnchorPoint = Vector2.new(0.5, 1), Position = UDim2.new(0.5, 0, 1, -24), Size = UDim2.new(0.72, 0, 0, 60), FontFace = SANS, TextSize = 22, RichText = true, TextWrapped = true, TextYAlignment = Enum.TextYAlignment.Bottom, TextTransparency = 1, TextStrokeTransparency = 1, TextStrokeColor3 = Color3.new(0, 0, 0), ZIndex = 30 })
local skipHint = label({ Name = "SkipHint", AnchorPoint = Vector2.new(1, 0), Position = UDim2.new(1, -28, 0, 22), Size = UDim2.fromOffset(300, 20), FontFace = SANS, TextSize = 14, TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = DIM, TextTransparency = 1, Text = "PRESS AGAIN TO SKIP", ZIndex = 30 })

-- chapter card
local card = make("Frame", { Name = "ChapterCard", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0.07, 0, 0.62, 0), Size = UDim2.fromOffset(700, 120), BackgroundTransparency = 1, ZIndex = 40 })
local cardNum = label({ Name = "Number", Size = UDim2.new(1, 0, 0, 22), FontFace = SANS, TextSize = 16, TextXAlignment = Enum.TextXAlignment.Left, TextColor3 = GOLD, TextTransparency = 1, ZIndex = 40 }, card)
local cardRule = make("Frame", { Name = "Rule", Position = UDim2.fromOffset(0, 30), Size = UDim2.fromOffset(0, 1), BackgroundColor3 = GOLD, BorderSizePixel = 0, BackgroundTransparency = 0.2, ZIndex = 40 }, card)
local cardTitle = label({ Name = "Title", Position = UDim2.fromOffset(0, 40), Size = UDim2.new(1, 0, 0, 56), FontFace = SERIF, TextSize = 46, TextXAlignment = Enum.TextXAlignment.Left, TextTransparency = 1, TextStrokeTransparency = 1, ZIndex = 40 }, card)
local quoteCard = make("Frame", { Name = "QuoteCard", Size = UDim2.fromScale(1, 1), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 1, Visible = false, ZIndex = 90 }, gui)
-- quote card type, matched to the old quote image: an old-style italic serif, set left-aligned in a block, with
-- the attribution in small caps right-aligned under the block
-- (Roblox's "Garamond" family has no italic, so the quote uses Merriweather Light Italic; the caps use Garamond)
K.QUOTE_ITALIC = Font.new("rbxasset://fonts/families/Merriweather.json", Enum.FontWeight.Light, Enum.FontStyle.Italic)
K.QUOTE_CAPS = Font.fromEnum(Enum.Font.Garamond)
local quoteText = label({ Name = "Quote", AnchorPoint = Vector2.new(0.5, 1), Position = UDim2.fromScale(0.5, 0.6), Size = UDim2.fromScale(0.5, 0.3), FontFace = K.QUOTE_ITALIC, TextScaled = true, TextWrapped = true, TextXAlignment = Enum.TextXAlignment.Left, TextYAlignment = Enum.TextYAlignment.Bottom, TextColor3 = Color3.fromRGB(232, 230, 224), TextTransparency = 1, ZIndex = 91 }, quoteCard)
make("UITextSizeConstraint", { MaxTextSize = 42, MinTextSize = 18 }, quoteText)
local quoteBy = label({ Name = "By", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.fromScale(0.5, 0.625), Size = UDim2.fromScale(0.5, 0.07), FontFace = K.QUOTE_CAPS, TextScaled = false, TextSize = 26, RichText = true, TextXAlignment = Enum.TextXAlignment.Right, TextYAlignment = Enum.TextYAlignment.Top, TextColor3 = Color3.fromRGB(232, 230, 224), TextTransparency = 1, ZIndex = 91 }, quoteCard)
-- "Sir Francis Drake, 1587" -> SIR FRANCIS DRAKE, 1587 with the lower-case letters as smaller capitals
local function smallCaps(s: string): string
	-- sized off the screen height so it sits in proportion to the (scaled) quote above it
	local big = math.clamp(math.floor(workspace.CurrentCamera.ViewportSize.Y * 0.036), 14, 36)
	quoteBy.TextSize = big
	local small = math.floor(big * 0.76 + 0.5)
	return (s:gsub("(%l+)", function(w) return '<font size="' .. small .. '">' .. w:upper() .. "</font>" end))
end
-- (the full-screen quote PNG was removed; a Quote shot now shows quoteCard's text instead)

-- autosave notice (bottom-left): a spinning arc + AUTOSAVING
local saveBox = make("Frame", { Name = "Autosave", AnchorPoint = Vector2.new(0, 1), Position = UDim2.new(0, 28, 1, -62), Size = UDim2.fromOffset(170, 24), BackgroundTransparency = 1, Visible = false, ZIndex = 50 })
local spinner = make("Frame", { Name = "Spinner", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0, 2, 0.5, 0), Size = UDim2.fromOffset(16, 16), BackgroundTransparency = 1, ZIndex = 50 }, saveBox)
make("UICorner", { CornerRadius = UDim.new(1, 0) }, spinner)
local spinStroke = make("UIStroke", { Thickness = 2.2, Color = WHITE, Transparency = 0 }, spinner)
local spinGrad = make("UIGradient", { Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0), NumberSequenceKeypoint.new(0.5, 0.15), NumberSequenceKeypoint.new(0.501, 1), NumberSequenceKeypoint.new(1, 1) }) }, spinStroke)
local saveText = label({ Name = "Text", Position = UDim2.fromOffset(28, 0), Size = UDim2.new(1, -28, 1, 0), FontFace = SANS, TextSize = 15, Text = "AUTOSAVING", TextXAlignment = Enum.TextXAlignment.Left, TextColor3 = WHITE, ZIndex = 50 }, saveBox)
make("UIStroke", { Thickness = 1, Transparency = 0.6, Color = Color3.new(0, 0, 0) }, saveText)

-- title screen: U1's main menu, matched to the reference frame-by-frame. Boot cards, then a dark animated map
-- collage behind a distressed UNCHARTED wordmark, tape strip, smoky band, prompt, legal, two-item menu + difficulty.
K.TITLE_SANS = Font.fromEnum(Enum.Font.Oswald)
K.LOGO_FONT = Font.fromEnum(Enum.Font.GothamBlack)
K.MARKER_FONT = Font.fromEnum(Enum.Font.PermanentMarker)
K.TITLE_UI = Font.fromEnum(Enum.Font.SourceSansSemibold)
K.TITLE_UI_LIGHT = Font.fromEnum(Enum.Font.SourceSans)
K.HEADER_SERIF = Font.fromEnum(Enum.Font.Bodoni)

local function hex(r: number, g: number, b: number): Color3 return Color3.fromRGB(r, g, b) end
K.C_LOGO = hex(248, 247, 244)
K.C_TAPE_INK = hex(21, 10, 5)
K.C_BAND_TOP = hex(55, 36, 23)
K.C_BAND_BOT = hex(82, 56, 32)
K.C_BAND_LINE = hex(210, 178, 138)
K.C_BAND_SHADOW = hex(25, 10, 4)
K.C_PROMPT = hex(193, 180, 171)
K.C_SEL = hex(197, 189, 185)
K.C_UNSEL = hex(122, 94, 66)
K.C_SELECTPROMPT = hex(155, 143, 135)
K.C_DIFF_HEAD = hex(69, 45, 27)
K.C_DIFF_SEL = hex(205, 193, 187)
K.C_DIFF_UNSEL = hex(120, 97, 70)
K.C_DIFF_LOCK = hex(95, 73, 45)
K.C_SONY = hex(215, 214, 215)
K.C_ND_PLATE = hex(126, 98, 63)
K.C_ND_INK = hex(11, 6, 5)
K.C_PAW = hex(124, 14, 4)

local title = make("Frame", { Name = "Title", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Visible = false, ZIndex = 10 })
-- vignette: darker top and bottom, clear middle band
local shade = make("Frame", { Name = "Shade", Size = UDim2.fromScale(1, 1), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0, BorderSizePixel = 0, ZIndex = 10 }, title)
make("UIGradient", { Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.30), NumberSequenceKeypoint.new(0.28, 0.82), NumberSequenceKeypoint.new(0.62, 0.82), NumberSequenceKeypoint.new(1, 0.32) }) }, shade)
local warm = make("Frame", { Name = "Warm", Size = UDim2.fromScale(1, 1), BackgroundColor3 = Color3.fromRGB(90, 58, 30), BackgroundTransparency = 0.9, BorderSizePixel = 0, Visible = false, ZIndex = 10 }, title)
-- 2D wordmark: one texture rendered in Blender (tight Arial Black capitals, chipped and scratched
-- off-white paint, thin dark edge and drop shadow baked in), fitted into the x 12-88%, y 13-31% area
K.WORDMARK_IMAGE = "rbxassetid://87169505930467"
K.TAPE_IMAGE = "rbxassetid://97494490431988"
local logo2D = make("Frame", { Name = "Logo", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.5, 0, 0.218, 0), Size = UDim2.new(0.8, 0, 0.2, 0), BackgroundTransparency = 1, ZIndex = 12 }, title)
make("ImageLabel", { Name = "Wordmark", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Image = K.WORDMARK_IMAGE, ScaleType = Enum.ScaleType.Fit, ZIndex = 13 }, logo2D)
-- tape strip (x 20-79%, y 31-46%) + second paler cream strip tucked behind (peeking below left & above right)
local tapeBack = make("Frame", { Name = "TapeBack", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.495, 0, 0.385, 0), Size = UDim2.new(0.59, 0, 0.13, 0), BackgroundTransparency = 1, ZIndex = 11 }, title)
make("Frame", { Name = "PeekBottomLeft", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.fromScale(0.16, 0.72), Size = UDim2.fromScale(0.48, 0.45), Rotation = -2.4, BackgroundColor3 = hex(208, 192, 118), BorderSizePixel = 0, ZIndex = 11 }, tapeBack)
make("Frame", { Name = "PeekTopRight", AnchorPoint = Vector2.new(1, 0.5), Position = UDim2.fromScale(0.92, 0.12), Size = UDim2.fromScale(0.44, 0.42), Rotation = -0.8, BackgroundColor3 = hex(196, 172, 92), BorderSizePixel = 0, ZIndex = 11 }, tapeBack)
local tape = make("Frame", { Name = "Tape", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.495, 0, 0.382, 0), Size = UDim2.new(0.585, 0, 0.125, 0), Rotation = 1.1, BackgroundTransparency = 1, BorderSizePixel = 0, ZIndex = 12 }, title)
make("ImageLabel", { Name = "Paper", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Image = K.TAPE_IMAGE, ScaleType = Enum.ScaleType.Stretch, ZIndex = 12 }, tape)
-- "DRAKE'S FORTUNE" in marker capitals spanning the whole tape, with taller D and F (small caps)
local tapeText = make("Frame", { Name = "Sub", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.5), Size = UDim2.new(0.95, 0, 0.92, 0), BackgroundTransparency = 1, ZIndex = 13 }, tape)
do
	local subChars = {
		{ c = "D", h = 1.48, w = 1.05 },
		{ c = "R", h = 1.24, w = 0.95 },
		{ c = "A", h = 1.24, w = 0.98 },
		{ c = "K", h = 1.24, w = 0.98 },
		{ c = "E", h = 1.24, w = 0.92 },
		{ c = "'", h = 1.15, w = 0.42 },
		{ c = "S", h = 1.24, w = 0.94 },
		{ c = " ", h = 1.00, w = 0.65 },
		{ c = "F", h = 1.46, w = 1.02 },
		{ c = "O", h = 1.24, w = 0.98 },
		{ c = "R", h = 1.24, w = 0.95 },
		{ c = "T", h = 1.24, w = 0.94 },
		{ c = "U", h = 1.24, w = 0.98 },
		{ c = "N", h = 1.24, w = 0.98 },
		{ c = "E", h = 1.24, w = 0.94 },
	}
	local tot = 0
	for _, item in ipairs(subChars) do tot += item.w end
	local x = 0
	for i, item in ipairs(subChars) do
		local w = item.w / tot
		if item.c ~= " " then
			label({
				Name = "C" .. i,
				AnchorPoint = Vector2.new(0.5, 0.5),
				Position = UDim2.fromScale(x + w * 0.5, 0.52),
				Size = UDim2.fromScale(w * 1.25, item.h),
				FontFace = K.MARKER_FONT,
				TextScaled = true,
				Text = item.c,
				TextColor3 = K.C_TAPE_INK,
				ZIndex = 13,
			}, tapeText)
		end
		x += w
	end
end
local tmLabel = label({ Name = "TM", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.795, 0.462), Size = UDim2.fromOffset(28, 18), FontFace = K.TITLE_UI, TextSize = 14, Text = "TM", TextColor3 = K.C_LOGO, ZIndex = 13 }, title)
-- smoky band + prompt + legal
local band = make("Frame", { Name = "Band", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.5, 0, 0.6675, 0), Size = UDim2.new(1, 0, 0.095, 0), BackgroundColor3 = K.C_BAND_BOT, BackgroundTransparency = 0.32, BorderSizePixel = 0, ZIndex = 11 }, title)
make("UIGradient", { Color = ColorSequence.new(K.C_BAND_TOP, K.C_BAND_BOT) }, band)
make("Frame", { Name = "BandTop", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.fromScale(0.5, 0), Size = UDim2.new(1, 0, 0, 1), BackgroundColor3 = K.C_BAND_LINE, BackgroundTransparency = 0.5, BorderSizePixel = 0, ZIndex = 12 }, band)
make("Frame", { Name = "BandBottom", AnchorPoint = Vector2.new(0.5, 1), Position = UDim2.fromScale(0.5, 1), Size = UDim2.new(1, 0, 0, 2), BackgroundColor3 = K.C_BAND_SHADOW, BackgroundTransparency = 0.3, BorderSizePixel = 0, ZIndex = 12 }, band)
local prompt = label({ Name = "Prompt", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.6675), Size = UDim2.new(0.26, 0, 0.042, 0), FontFace = K.TITLE_UI, TextScaled = true, Text = "Press the START button", TextColor3 = K.C_PROMPT, ZIndex = 12 }, title)
make("UIStroke", { Thickness = 1.2, Transparency = 0.45, Color = Color3.new(0, 0, 0) }, prompt)
local legal = label({ Name = "Legal", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.new(0.5, 0, 0.83, 0), Size = UDim2.new(0.72, 0, 0.065, 0), FontFace = K.TITLE_UI, TextSize = 19, TextXAlignment = Enum.TextXAlignment.Center, TextYAlignment = Enum.TextYAlignment.Top, TextColor3 = hex(172, 162, 156), ZIndex = 11, Text = "\"UNCHARTED: Drake's Fortune\"™ is a trademark of Sony Computer Entertainment America Inc.\nCreated and developed by Naughty Dog Inc. © 2007 Sony Computer Entertainment America Inc." }, title)
make("UIStroke", { Thickness = 1.1, Transparency = 0.4, Color = Color3.new(0, 0, 0) }, legal)
-- main menu list (New Game / Options), centered in the taller band
-- same center and height as the menu-state band (0.6775, 0.135), with the rows stacked from the middle out
local menu = make("Frame", { Name = "Menu", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.5, 0, 0.6775, 0), Size = UDim2.new(0.3, 0, 0.135, 0), BackgroundTransparency = 1, Visible = false, ZIndex = 12 }, title)
make("UIListLayout", { Padding = UDim.new(0, 6), HorizontalAlignment = Enum.HorizontalAlignment.Center, VerticalAlignment = Enum.VerticalAlignment.Center, SortOrder = Enum.SortOrder.LayoutOrder }, menu)

-- save preview: when there's a save, a framed picture of the chapter you're on sits to the right of the menu,
-- laid over the band like a photo, with the chapter name under it. Pictures are in-game shots of each chapter's
-- opening; the carved wood frame is a Blender render with a see-through window.
local CHAPTER_THUMBS: { [number]: string } = {
	-- chapter 1, the prologue (Field Station Seven), has no picture yet
	[2] = "rbxassetid://120973195367146",
	[3] = "rbxassetid://93284293811228",
	[4] = "rbxassetid://139644033142588",
	[5] = "rbxassetid://82471707571321",
	[6] = "rbxassetid://71884314123444",
	[7] = "rbxassetid://98857190175920",
}
K.THUMB_FRAME_IMAGE = "rbxassetid://106060083416173"
local thumbWrap = make("Frame", { Name = "SavePreview", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Visible = false, ZIndex = 13 }, title)
-- the frame texture is 1024x630; height is 21% of the screen and the width follows the texture's shape
local saveThumb = make("CanvasGroup", { Name = "Thumb", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.735, 0, 0.6775, 0), Size = UDim2.new(1, 0, 0.21, 0), BackgroundTransparency = 1, GroupTransparency = 1, ZIndex = 13 }, thumbWrap)
make("UIAspectRatioConstraint", { AspectRatio = 1024 / 630 }, saveThumb)
local thumbPhoto = make("ImageLabel", { Name = "Photo", Position = UDim2.fromScale(0.054, 0.09), Size = UDim2.fromScale(0.892, 0.82), BackgroundColor3 = Color3.new(0, 0, 0), BorderSizePixel = 0, ScaleType = Enum.ScaleType.Crop, ZIndex = 14 }, saveThumb)
make("ImageLabel", { Name = "Frame", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Image = K.THUMB_FRAME_IMAGE, ZIndex = 15 }, saveThumb)
local thumbCaption = label({ Name = "Caption", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.new(0.735, 0, 0.6775 + 0.105, 6), Size = UDim2.fromOffset(420, 20), FontFace = K.TITLE_UI, TextSize = 15, TextColor3 = K.C_SEL, TextTransparency = 1, TextStrokeTransparency = 1, TextStrokeColor3 = Color3.new(0, 0, 0), ZIndex = 13 }, thumbWrap)
-- difficulty panel
local difficulty = make("Frame", { Name = "Difficulty", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Visible = false, ZIndex = 12 }, title)
label({ Name = "Header", AnchorPoint = Vector2.new(1, 0.5), Position = UDim2.new(0.45, 0, 0.61, 0), Size = UDim2.new(0.4, 0, 0.04, 0), FontFace = K.HEADER_SERIF, TextScaled = true, Text = "NEW GAME", TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = K.C_DIFF_HEAD, ZIndex = 13 }, difficulty)
make("Frame", { Name = "Divider", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.47, 0, 0.675, 0), Size = UDim2.new(0, 2, 0.23, 0), BackgroundColor3 = K.C_DIFF_HEAD, BackgroundTransparency = 0.2, BorderSizePixel = 0, ZIndex = 12 }, difficulty)
local diffList = make("Frame", { Name = "List", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0.50, 0, 0.6675, 0), Size = UDim2.new(0.3, 0, 0.20, 0), BackgroundTransparency = 1, ZIndex = 13 }, difficulty)
make("UIListLayout", { Padding = UDim.new(0, 4), SortOrder = Enum.SortOrder.LayoutOrder }, diffList)
local diffButtons: { TextButton } = {}
local selectPrompt = label({ Name = "SelectPrompt", AnchorPoint = Vector2.new(1, 0.5), Position = UDim2.new(0.80, 0, 0.785, 0), Size = UDim2.fromOffset(140, 20), FontFace = K.TITLE_UI, TextSize = 14, Text = "SELECT", TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = K.C_SELECTPROMPT, Visible = false, ZIndex = 13 }, title)
local backPrompt = label({ Name = "BackPrompt", AnchorPoint = Vector2.new(1, 0.5), Position = UDim2.new(0.92, 0, 0.83, 0), Size = UDim2.fromOffset(120, 20), FontFace = K.TITLE_UI, TextSize = 14, Text = "BACK", TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = K.C_SELECTPROMPT, Visible = false, ZIndex = 13 }, title)

-- button icons, drawn from shapes (the menu font has no ✕ or ○ glyphs): a small dark round button
-- with a light-blue cross (SELECT) or a red ring (BACK), sitting just left of the word
local function buttonIcon(prompt: TextLabel, kind: string)
	local icon = make("Frame", {
		Name = "Icon", AnchorPoint = Vector2.new(1, 0.5), Size = UDim2.fromOffset(16, 16),
		BackgroundColor3 = if kind == "cross" then Color3.fromRGB(58, 54, 72) else Color3.fromRGB(70, 42, 38),
		BorderSizePixel = 0, ZIndex = 14,
	}, prompt)
	make("UICorner", { CornerRadius = UDim.new(1, 0) }, icon)
	make("UIStroke", { Color = Color3.fromRGB(20, 14, 10), Thickness = 1, Transparency = 0.3 }, icon)
	if kind == "cross" then
		for _, rot in { 45, -45 } do
			make("Frame", {
				Name = "Bar", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.5), Size = UDim2.fromOffset(10, 2),
				Rotation = rot, BackgroundColor3 = Color3.fromRGB(128, 178, 236), BorderSizePixel = 0, ZIndex = 15,
			}, icon)
		end
	else
		local ring = make("Frame", {
			Name = "Ring", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.5), Size = UDim2.fromOffset(9, 9),
			BackgroundTransparency = 1, BorderSizePixel = 0, ZIndex = 15,
		}, icon)
		make("UICorner", { CornerRadius = UDim.new(1, 0) }, ring)
		make("UIStroke", { Color = Color3.fromRGB(232, 96, 96), Thickness = 1.6 }, ring)
	end
	-- the words are right-aligned, so keep the icon 7 px left of wherever the text starts
	local function place()
		icon.Position = UDim2.new(1, -(prompt.TextBounds.X + 7), 0.5, 0)
	end
	prompt:GetPropertyChangedSignal("TextBounds"):Connect(place)
	place()
end
buttonIcon(selectPrompt, "cross")
buttonIcon(backPrompt, "circle")
-- OPTIONS page (unchanged)
local options = make("Frame", { Name = "Options", Size = UDim2.fromScale(1, 1), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0.35, Visible = false, ZIndex = 13 }, title)
label({ Name = "OptionsTitle", Position = UDim2.new(0.075, 6, 0.16, 0), Size = UDim2.fromOffset(600, 40), FontFace = K.TITLE_SANS, TextSize = 44, Text = "OPTIONS", TextXAlignment = Enum.TextXAlignment.Left, ZIndex = 14 }, options)
label({ Name = "OptionsBody", Position = UDim2.new(0.075, 6, 0.24, 0), Size = UDim2.fromOffset(760, 380), FontFace = SANS_LIGHT, TextSize = 18, TextColor3 = Color3.fromRGB(220, 216, 206), TextXAlignment = Enum.TextXAlignment.Left, TextYAlignment = Enum.TextYAlignment.Top, RichText = true, ZIndex = 14, Text = "MOVE   W A S D  /  LEFT STICK\nLOOK   MOUSE  /  RIGHT STICK\nAIM    RIGHT MOUSE  /  L2\nFIRE   LEFT MOUSE  /  R2\nRELOAD   R  /  Y\nGUN  1  /  D-PAD LEFT\nJUMP / CLIMB   SPACE  /  A\nROLL   C  /  B\nCOVER   SPACE AT COVER  /  A\nPAUSE   P  /  START" }, options)
label({ Name = "OptionsHint", Position = UDim2.new(0.075, 6, 0.90, 0), Size = UDim2.fromOffset(600, 22), FontFace = SANS_LIGHT, TextSize = 13, TextColor3 = DIM, TextXAlignment = Enum.TextXAlignment.Left, ZIndex = 14, Text = "ESC / B  BACK" }, options)
-- boot logo cards
local boot = make("Frame", { Name = "Boot", Size = UDim2.fromScale(1, 1), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0, BorderSizePixel = 0, Visible = false, ZIndex = 101 }, gui)
-- the two cards are CanvasGroups so each fades as one piece (plate, text, paw together)
local sony = make("CanvasGroup", { Name = "Sony", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, GroupTransparency = 1, Visible = false, ZIndex = 102 }, boot)
label({ Name = "SonyLine", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.47), Size = UDim2.new(0.45, 0, 0.06, 0), FontFace = K.TITLE_UI_LIGHT, TextScaled = true, Text = "Sony Computer Entertainment", TextColor3 = K.C_SONY, ZIndex = 102 }, sony)
label({ Name = "SonyPresents", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.53), Size = UDim2.new(0.09, 0, 0.04, 0), FontFace = K.TITLE_UI_LIGHT, TextScaled = true, Text = "presents", TextColor3 = K.C_SONY, ZIndex = 102 }, sony)
local nd = make("CanvasGroup", { Name = "ND", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, GroupTransparency = 1, Visible = false, ZIndex = 102 }, boot)
local ndPlate = make("Frame", { Name = "Plate", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.485, 0.485), Size = UDim2.new(0.82, 0, 0.21, 0), BackgroundColor3 = K.C_ND_PLATE, BorderSizePixel = 0, ZIndex = 103 }, nd)
make("UIStroke", { Thickness = 2, Color = hex(160, 130, 80) }, ndPlate)
label({ Name = "Wordmark", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.465, 0.5), Size = UDim2.new(0.80, 0, 0.72, 0), FontFace = K.LOGO_FONT, TextScaled = true, Text = "NAUGHTY DOG", TextColor3 = K.C_ND_INK, ZIndex = 104 }, ndPlate)
-- the paw print: four toe pads + a broad palm pad, stamped dark red over a black keyline, tipped a few degrees
local ndPaw = make("Frame", { Name = "Paw", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.755, 0.5), Size = UDim2.new(0.075, 0, 0.66, 0), Rotation = -9, BackgroundTransparency = 1, ZIndex = 105 }, ndPlate)
make("UIAspectRatioConstraint", { AspectRatio = 1, AspectType = Enum.AspectType.FitWithinMaxSize }, ndPaw)
make("Frame", { Name = "Toe1", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.155, 0.285), Size = UDim2.fromScale(0.255, 0.335), Rotation = -24, BackgroundColor3 = K.C_PAW, BorderSizePixel = 0, ZIndex = 106 }, ndPaw)
make("UICorner", { CornerRadius = UDim.new(0.5, 0) }, ndPaw.Toe1)
make("UIStroke", { Thickness = 2.4, Color = K.C_ND_INK }, ndPaw.Toe1)
make("UIGradient", { Rotation = 90, Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.10), NumberSequenceKeypoint.new(0.55, 0), NumberSequenceKeypoint.new(1, 0.32) }) }, ndPaw.Toe1)
make("Frame", { Name = "Toe2", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.375, 0.165), Size = UDim2.fromScale(0.265, 0.375), Rotation = -8, BackgroundColor3 = K.C_PAW, BorderSizePixel = 0, ZIndex = 106 }, ndPaw)
make("UICorner", { CornerRadius = UDim.new(0.5, 0) }, ndPaw.Toe2)
make("UIStroke", { Thickness = 2.4, Color = K.C_ND_INK }, ndPaw.Toe2)
make("UIGradient", { Rotation = 90, Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.10), NumberSequenceKeypoint.new(0.55, 0), NumberSequenceKeypoint.new(1, 0.32) }) }, ndPaw.Toe2)
make("Frame", { Name = "Toe3", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.625, 0.165), Size = UDim2.fromScale(0.265, 0.375), Rotation = 8, BackgroundColor3 = K.C_PAW, BorderSizePixel = 0, ZIndex = 106 }, ndPaw)
make("UICorner", { CornerRadius = UDim.new(0.5, 0) }, ndPaw.Toe3)
make("UIStroke", { Thickness = 2.4, Color = K.C_ND_INK }, ndPaw.Toe3)
make("UIGradient", { Rotation = 90, Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.10), NumberSequenceKeypoint.new(0.55, 0), NumberSequenceKeypoint.new(1, 0.32) }) }, ndPaw.Toe3)
make("Frame", { Name = "Toe4", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.845, 0.285), Size = UDim2.fromScale(0.255, 0.335), Rotation = 24, BackgroundColor3 = K.C_PAW, BorderSizePixel = 0, ZIndex = 106 }, ndPaw)
make("UICorner", { CornerRadius = UDim.new(0.5, 0) }, ndPaw.Toe4)
make("UIStroke", { Thickness = 2.4, Color = K.C_ND_INK }, ndPaw.Toe4)
make("UIGradient", { Rotation = 90, Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.10), NumberSequenceKeypoint.new(0.55, 0), NumberSequenceKeypoint.new(1, 0.32) }) }, ndPaw.Toe4)
make("Frame", { Name = "MainPad", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.7), Size = UDim2.fromScale(0.66, 0.5), Rotation = 0, BackgroundColor3 = K.C_PAW, BorderSizePixel = 0, ZIndex = 106 }, ndPaw)
make("UICorner", { CornerRadius = UDim.new(0.5, 0) }, ndPaw.MainPad)
make("UIStroke", { Thickness = 2.4, Color = K.C_ND_INK }, ndPaw.MainPad)
make("UIGradient", { Rotation = 90, Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.10), NumberSequenceKeypoint.new(0.55, 0), NumberSequenceKeypoint.new(1, 0.32) }) }, ndPaw.MainPad)
-- camcorder viewfinder overlay (shows on camcorder shots)
local camOverlay = make("Frame", { Name = "Camcorder", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Visible = false, ZIndex = 95 }, gui)
make("Frame", { Name = "Battery", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0.035, 0, 0.105, 0), Size = UDim2.new(0.09, 0, 0.05, 0), BackgroundTransparency = 1, ZIndex = 96 }, camOverlay)
make("UIStroke", { Thickness = 2, Color = Color3.new(1, 1, 1) }, camOverlay.Battery)
label({ Name = "Bat", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0.135, 0, 0.105, 0), Size = UDim2.new(0.10, 0, 0.05, 0), FontFace = SANS, TextScaled = true, Text = "97min", TextColor3 = Color3.new(1, 1, 1), ZIndex = 96 }, camOverlay)
label({ Name = "SP", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0.35, 0, 0.105, 0), Size = UDim2.new(0.05, 0, 0.05, 0), FontFace = SANS, TextScaled = true, Text = "SP", TextColor3 = Color3.new(1, 1, 1), ZIndex = 96 }, camOverlay)
local recDot = make("Frame", { Name = "RecDot", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.new(0.515, 0, 0.105, 0), Size = UDim2.fromOffset(12, 12), BackgroundColor3 = hex(212, 20, 9), ZIndex = 96 }, camOverlay)
make("UICorner", { CornerRadius = UDim.new(1, 0) }, recDot)
label({ Name = "REC", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0.535, 0, 0.105, 0), Size = UDim2.new(0.10, 0, 0.05, 0), FontFace = SANS, TextScaled = true, Text = "REC", TextColor3 = hex(210, 25, 15), ZIndex = 96 }, camOverlay)
label({ Name = "Timecode", AnchorPoint = Vector2.new(1, 0.5), Position = UDim2.new(0.94, 0, 0.105, 0), Size = UDim2.new(0.18, 0, 0.05, 0), FontFace = SANS, TextScaled = true, Text = "00:16:30", TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = Color3.new(1, 1, 1), ZIndex = 96 }, camOverlay)
label({ Name = "FN", AnchorPoint = Vector2.new(1, 1), Position = UDim2.new(0.90, 0, 0.94, 0), Size = UDim2.new(0.11, 0, 0.10, 0), FontFace = SANS, TextScaled = true, Text = "FN", TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = Color3.new(1, 1, 1), ZIndex = 96 }, camOverlay)
make("UIStroke", { Thickness = 1, Color = Color3.new(1, 1, 1), Transparency = 0.3 }, camOverlay.FN)

-- complete card
local done = make("Frame", { Name = "Complete", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Visible = false, ZIndex = 45 })
local doneTop = label({ Name = "Top", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.44), Size = UDim2.fromOffset(900, 26), FontFace = SANS, TextSize = 18, TextColor3 = GOLD, TextTransparency = 1, ZIndex = 45 }, done)
local doneMain = label({ Name = "Main", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.51), Size = UDim2.fromOffset(900, 56), FontFace = SERIF, TextSize = 44, TextTransparency = 1, ZIndex = 45 }, done)
local doneSub = label({ Name = "Sub", AnchorPoint = Vector2.new(0.5, 0.5), Position = UDim2.fromScale(0.5, 0.58), Size = UDim2.fromOffset(900, 22), FontFace = SANS_LIGHT, TextSize = 16, TextColor3 = DIM, TextTransparency = 1, ZIndex = 45 }, done)

------------------------------------------------------------------------------------- the world: lighting, hiding
local original: { [string]: any } = {}
local function lightingObject(class: string, name: string): any
	local o = Lighting:FindFirstChildOfClass(class)
	if not o then
		o = Instance.new(class)
		o.Name = name
		o.Parent = Lighting
	end
	return o
end
local function applyLighting(name: string?)
	local p = name and Story.Lighting[name]
	if not p then return end
	for _, k in { "ClockTime", "Brightness", "Ambient", "OutdoorAmbient", "ExposureCompensation" } do
		if original[k] == nil then original[k] = (Lighting :: any)[k] end
		(Lighting :: any)[k] = p[k]
	end
	for class, values in { Atmosphere = p.Atmosphere, ColorCorrectionEffect = p.ColorCorrection, BloomEffect = p.Bloom, SunRaysEffect = p.SunRays } do
		if values then
			local o = lightingObject(class, "Story" .. class)
			for k, v in values do
				o[k] = v
			end
		end
	end
end

-- sound: ambience beds, 3D spots, title music (Story.Audio)
local SoundService = game:GetService("SoundService")
local soundFolder = Instance.new("Folder")
soundFolder.Name = "StorySounds"
soundFolder.Parent = SoundService
local ambienceSet: string? = nil
local ambience: { Instance } = {}
local function newSound(id: number, volume: number, parent: Instance): Sound
	local s = Instance.new("Sound")
	s.SoundId = "rbxassetid://" .. id
	s.Looped = true
	s.Volume = 0
	s.Parent = parent
	s:SetAttribute("Target", volume)
	return s
end
local function fadeSound(s: Sound, to: number, t: number)
	TweenService:Create(s, TweenInfo.new(t, Enum.EasingStyle.Sine), { Volume = to }):Play()
end
local function setAmbience(name: string?)
	if name == ambienceSet then return end
	ambienceSet = name
	for _, o in ambience do
		local s = if o:IsA("Sound") then o else o:FindFirstChildWhichIsA("Sound", true)
		if s then fadeSound(s, 0, 1.5) end
		task.delay(1.6, function() o:Destroy() end)
	end
	ambience = {}
	local set = name and Story.Audio[name]
	if not set then return end
	for _, a in set.Ambience or {} do
		local s = newSound(a.Id, a.Volume, soundFolder)
		s:Play()
		fadeSound(s, a.Volume, 2.5)
		table.insert(ambience, s)
	end
	for _, sp in set.Spots or {} do
		local m = Markers.get(sp.Marker, 2)
		if m then
			local at = Instance.new("Attachment")
			at.Name = "StorySpot"
			at.WorldPosition = m.Position
			at.Parent = workspace.Terrain
			local s = newSound(sp.Id, sp.Volume, at)
			s.RollOffMode = Enum.RollOffMode.InverseTapered
			s.RollOffMinDistance = sp.Near or 10
			s.RollOffMaxDistance = sp.Far or 100
			s:Play()
			fadeSound(s, sp.Volume, 2.5)
			table.insert(ambience, at)
		end
	end
end
local titleMusic: Sound? = nil
local function playTitleMusic(on: boolean)
	local tm = Story.Audio.TitleMusic
	if on and tm then
		if not titleMusic then
			titleMusic = newSound(tm.Id, tm.Volume, soundFolder)
		end
		local s = titleMusic :: Sound
		-- start silent and swell in, instead of jumping in at full volume
		if not s.IsPlaying then s.Volume = 0 s.TimePosition = 0 s:Play() end
		fadeSound(s, tm.Volume, 3)
	elseif titleMusic then
		local s = titleMusic
		fadeSound(s, 0, 1.5)
		task.delay(1.6, function() if s.Volume < 0.01 then s:Stop() end end)
	end
end

local hiddenHolder = Instance.new("Folder")
hiddenHolder.Name = "HiddenByStory"
hiddenHolder.Parent = ReplicatedStorage
local hideNames: { [string]: boolean } = {}
local function hide(list: { string })
	local want: { [string]: boolean } = {}
	for _, n in list do want[n] = true end
	-- whatever the last chapter hid but this one shows comes back
	for _, o in hiddenHolder:GetChildren() do
		if not want[o.Name] then o.Parent = workspace end
	end
	table.clear(hideNames)
	for n in want do
		hideNames[n] = true
		local o = workspace:FindFirstChild(n)
		if o then o.Parent = hiddenHolder end
	end
end
workspace.ChildAdded:Connect(function(c)
	if hideNames[c.Name] then
		task.defer(function() c.Parent = hiddenHolder end)
	end
end)

-------------------------------------------------------------------------- control: camera, character, inputs
-- this game moves with its own input (Shared.MoveInput), so there may be no PlayerModule: the hero is anchored
-- and the action keys are sunk instead. If a PlayerModule is there, its controls are switched off too.
local controls: any = nil
task.spawn(function()
	local pm = lp:WaitForChild("PlayerScripts"):WaitForChild("PlayerModule", 3)
	if pm then
		pcall(function()
			controls = (require(pm :: any) :: any):GetControls()
		end)
	end
end)
local SINK_KEYS = {
	Enum.UserInputType.MouseButton1, Enum.UserInputType.MouseButton2,
	Enum.KeyCode.Space, Enum.KeyCode.LeftShift, Enum.KeyCode.LeftControl, Enum.KeyCode.C, Enum.KeyCode.E, Enum.KeyCode.F,
	Enum.KeyCode.Q, Enum.KeyCode.R, Enum.KeyCode.X, Enum.KeyCode.Z, Enum.KeyCode.G, Enum.KeyCode.V, Enum.KeyCode.Tab,
	Enum.KeyCode.One, Enum.KeyCode.Two, Enum.KeyCode.Three,
	Enum.KeyCode.ButtonA, Enum.KeyCode.ButtonB, Enum.KeyCode.ButtonX, Enum.KeyCode.ButtonY, Enum.KeyCode.ButtonL1,
	Enum.KeyCode.ButtonR1, Enum.KeyCode.ButtonL2, Enum.KeyCode.ButtonR2, Enum.KeyCode.ButtonL3, Enum.KeyCode.ButtonR3,
	Enum.KeyCode.DPadUp, Enum.KeyCode.DPadDown,
}

local busy = false -- title screen or a cutscene is up
local function freeze(on: boolean, cursor: boolean?)
	busy = on
	lp:SetAttribute(Attr.InCutscene, on)
	ev:FireServer("Cutscene", on)
	camScript:SetAttribute(Attr.CameraPaused, on)
	local cam = workspace.CurrentCamera
	if on then
		cam.CameraType = Enum.CameraType.Scriptable
		ContextActionService:BindActionAtPriority("Story_Sink", function()
			return Enum.ContextActionResult.Sink
		end, false, Enum.ContextActionPriority.High.Value + 500, table.unpack(SINK_KEYS))
		if controls then controls:Disable() end
	else
		ContextActionService:UnbindAction("Story_Sink")
		if controls then controls:Enable() end
		cam.FieldOfView = 70
	end
	UserInputService.MouseBehavior = Enum.MouseBehavior.Default
	UserInputService.MouseIconEnabled = on and cursor == true
	-- the gameplay HUD hides while the story has the screen (the dev panel and loading cover stay as they are)
	for _, g in lp.PlayerGui:GetChildren() do
		if g:IsA("ScreenGui") and g ~= gui and g.Name ~= "DevPanel" and g.Name ~= "LoadingCover" then
			if on then
				if g:GetAttribute("StoryWasOn") == nil then g:SetAttribute("StoryWasOn", g.Enabled) end
				g.Enabled = false
			elseif g:GetAttribute("StoryWasOn") ~= nil then
				g.Enabled = g:GetAttribute("StoryWasOn") == true
				g:SetAttribute("StoryWasOn", nil)
			end
		end
	end
end

local function root(): BasePart?
	local ch = lp.Character
	local r = ch and ch:FindFirstChild("HumanoidRootPart")
	return if r and r:IsA("BasePart") then r else nil
end
local function holdHero(cf: CFrame?)
	local r = root()
	if not r then return end
	if cf then
		r.Anchored = true
		r.CFrame = cf
		r.AssemblyLinearVelocity = Vector3.zero
	else
		r.Anchored = false
	end
end

local function fade(to: number, t: number)
	local tw = tween(black, t, { BackgroundTransparency = to })
	tw.Completed:Wait()
end

local function streamAround(names: { string })
	for _, n in names do
		local p = Markers.get(n, 1)
		if p then
			pcall(function() lp:RequestStreamAroundAsync(p.Position, 3) end)
		end
	end
end

------------------------------------------------------------------------------------------- autosave notice
local saveShownAt = 0
local saveToken = 0
local function showSaving()
	saveToken += 1
	saveShownAt = os.clock()
	saveBox.Visible = true
	saveText.TextTransparency = 1
	spinStroke.Transparency = 1
	tween(saveText, 0.25, { TextTransparency = 0 })
	tween(spinStroke, 0.25, { Transparency = 0 })
end
local function hideSaving()
	local my = saveToken
	task.delay(math.max(0, 2.2 - (os.clock() - saveShownAt)), function()
		if my ~= saveToken then return end
		tween(saveText, 0.45, { TextTransparency = 1 })
		tween(spinStroke, 0.45, { Transparency = 1 }).Completed:Wait()
		if my == saveToken then saveBox.Visible = false end
	end)
end
RunService.RenderStepped:Connect(function(dt)
	if saveBox.Visible then
		spinGrad.Rotation = (spinGrad.Rotation + dt * 360) % 360
	end
end)

----------------------------------------------------------------------------------------------- cutscenes
local skipArmed = 0
local skipNow = false
local inCutscene = false
local function easeOf(name: string?, t: number): number
	if name == "Linear" then return t end
	if name == "Out" then return 1 - (1 - t) ^ 3 end
	return t * t * (3 - 2 * t)
end

local function boatModel(): Model?
	local props = workspace:FindFirstChild("Jungle") and (workspace :: any).Jungle:FindFirstChild("Props")
	local b = props and props:FindFirstChild("Boat", true)
	return if b and b:IsA("Model") then b else nil
end

-- the boat's way up the river: a smooth curve through marker points, walked at an even speed, bow along the curve.
-- k = 0..1 along it. Near the end the bow swings round to the last marker's heading (how it sits at the dock).
local function riverCurve(pts: { CFrame }): (number) -> CFrame
	local P: { Vector3 } = {}
	for i, c in pts do
		P[i] = c.Position
	end
	local n = #P
	local function seg(i: number, t: number): Vector3
		local p0, p1, p2, p3 = P[math.max(i - 1, 1)], P[i], P[i + 1], P[math.min(i + 2, n)]
		local t2, t3 = t * t, t * t * t
		return 0.5 * ((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t3)
	end
	local pos: { Vector3 } = { P[1] }
	local dist: { number } = { 0 }
	for i = 1, n - 1 do
		for s = 1, 24 do
			local p = seg(i, s / 24)
			table.insert(dist, dist[#dist] + (p - pos[#pos]).Magnitude)
			table.insert(pos, p)
		end
	end
	local total = dist[#dist]
	local lastRot = pts[n].Rotation
	return function(k: number): CFrame
		local want = math.clamp(k, 0, 1) * total
		local j = 2
		while j < #dist and dist[j] < want do
			j += 1
		end
		local span = dist[j] - dist[j - 1]
		local f = if span > 0 then math.clamp((want - dist[j - 1]) / span, 0, 1) else 0
		local p = pos[j - 1]:Lerp(pos[j], f)
		local dir = pos[j] - pos[j - 1]
		dir = Vector3.new(dir.X, 0, dir.Z)
		local cf = if dir.Magnitude > 1e-3 then CFrame.lookAt(p, p + dir) else CFrame.new(p) * lastRot
		local settle = math.clamp((k - 0.9) / 0.1, 0, 1)
		return cf:Lerp(CFrame.new(p) * lastRot, settle * settle * (3 - 2 * settle))
	end
end

-- a small creature's first-person walk along a marker curve: quick little steps (bob + sway scale with speed),
-- stops to glance around, a last look up at the end. names = marker names in order; returns (u, el) -> CFrame.
local WALK_KEYS = { -- fallback when a Walk shot has no WalkKeys: { fraction of shot, progress, yaw, pitch }
	{ 0.00, 0.00, 0, 2 }, { 0.26, 0.34, 0, 2 }, { 0.33, 0.355, 28, 6 }, { 0.43, 0.365, -18, 22 },
	{ 0.50, 0.38, 0, 4 }, { 0.80, 0.86, 0, 2 }, { 0.88, 0.88, 4, 16 }, { 1.00, 0.90, 2, 24 },
}
-- keys: { seconds, progress along the path 0..1, look yaw (deg, + = left), look pitch (deg, + = up) }
-- opts.Glide: a smooth cinematic camera (spline through the keys, no stops, no footsteps) instead of the creature walk
-- opts.Lift: studs added to the path's height
local function walkPath(names: { string }, keys: { { number } }?, total: number, opts: { Glide: boolean?, Lift: number? }?): (number) -> CFrame
	local glide = opts ~= nil and opts.Glide == true
	local lift = (opts and opts.Lift) or 0
	local K: { { number } } = {}
	if keys then
		K = keys
	else
		for _, k in WALK_KEYS do table.insert(K, { k[1] * total, k[2], k[3], k[4] }) end
	end
	local pts: { CFrame } = {}
	for _, n in names do
		table.insert(pts, Markers.cframe(n, CFrame.identity))
	end
	local curve = riverCurve(pts)
	local pathLen = 0
	for i = 2, #pts do
		pathLen += (pts[i].Position - pts[i - 1].Position).Magnitude
	end
	local function sm(t: number): number return t * t * (3 - 2 * t) end
	-- stepped keys (creature: eases into each key, so it stops there)
	local function stepped(tt: number): (number, number, number)
		for i = 1, #K - 1 do
			local k0, k1 = K[i], K[i + 1]
			if tt <= k1[1] then
				local t = sm(math.clamp((tt - k0[1]) / math.max(k1[1] - k0[1], 1e-3), 0, 1))
				return k0[2] + (k1[2] - k0[2]) * t, k0[3] + (k1[3] - k0[3]) * t, k0[4] + (k1[4] - k0[4]) * t
			end
		end
		local k = K[#K]
		return k[2], k[3], k[4]
	end
	-- spline keys (glide: one continuous move that never stops between keys)
	local function slope(i: number, c: number): number
		local p, n = K[math.max(i - 1, 1)], K[math.min(i + 1, #K)]
		return (n[c] - p[c]) / math.max(n[1] - p[1], 1e-3)
	end
	local function spline(tt: number): (number, number, number)
		tt = math.clamp(tt, K[1][1], K[#K][1])
		for i = 1, #K - 1 do
			local k0, k1 = K[i], K[i + 1]
			if tt <= k1[1] then
				local h = math.max(k1[1] - k0[1], 1e-3)
				local t = (tt - k0[1]) / h
				local t2, t3 = t * t, t * t * t
				local h00, h10, h01, h11 = 2 * t3 - 3 * t2 + 1, t3 - 2 * t2 + t, -2 * t3 + 3 * t2, t3 - t2
				local v = {}
				for c = 2, 4 do
					v[c] = h00 * k0[c] + h10 * h * slope(i, c) + h01 * k1[c] + h11 * h * slope(i + 1, c)
				end
				return v[2], v[3], v[4]
			end
		end
		local k = K[#K]
		return k[2], k[3], k[4]
	end
	local lastP, lastEl, phase, speedS = 0, 0, 0, 0
	return function(el: number): CFrame
		if glide then
			local p, yaw, pitch = spline(el)
			-- a slow, barely-there drift so it feels like a real camera on a slider
			local dy = math.noise(el * 0.18, 1.7) * math.rad(1.2)
			local dp = math.noise(el * 0.15, 5.3) * math.rad(0.8)
			local base = curve(math.clamp(p, 0, 1))
			return (base + Vector3.new(0, lift + math.noise(el * 0.12, 9.1) * 0.08, 0))
				* CFrame.Angles(0, math.rad(yaw) + dy, 0)
				* CFrame.Angles(math.rad(pitch) + dp, 0, 0)
		end
		local p, yaw, pitch = stepped(el)
		local dt = math.max(el - lastEl, 1 / 240)
		local speed = math.abs(p - lastP) * pathLen / dt
		lastP, lastEl = p, el
		speedS += (speed - speedS) * math.min(dt * 8, 1)
		phase += speedS * dt / 0.5 * math.pi
		local m = math.clamp(speedS / 5, 0, 1)
		local bob = math.abs(math.sin(phase)) * 0.09 * m
		local sway = math.sin(phase * 0.5) * 0.06 * m
		local roll = math.sin(phase * 0.5) * math.rad(2.2) * m
		local nod = math.sin(phase) * math.rad(1.4) * m
		local twitchY = math.noise(el * 1.3, 3.1) * math.rad(4) * (1 - m * 0.6)
		local twitchP = math.noise(el * 1.1, 7.7) * math.rad(2.5) * (1 - m * 0.6)
		local breathe = math.sin(el * 2.4) * 0.015
		return (curve(p) + Vector3.new(0, lift, 0)) * CFrame.new(sway, bob + breathe, 0)
			* CFrame.Angles(0, math.rad(yaw) + twitchY, 0)
			* CFrame.Angles(math.rad(pitch) + nod + twitchP, 0, roll)
	end
end

local function say(line: any)
	local who = Story.Cast[line.Who]
	local name = who and who.Name or line.Who
	local col = who and who.Color or WHITE
	subtitle.Text = string.format('<font color="#%s"><b>%s</b></font>   %s', col:ToHex(), name, line.Text)
	subtitle.TextTransparency = 0
	subtitle.TextStrokeTransparency = 0.45
end

-- Cutscene prop actions: a shot's Fx field runs one of these when the shot starts. They only touch the client's
-- copy of the world, so a cutscene can open the coffin or blow a hole in the hull without changing the save.
local fxHandlers: { [string]: () -> () } = {}
fxHandlers.Forest = function()
	local amb = workspace:FindFirstChild("Ambushed")
	local forest = amb and amb:FindFirstChild("Forest")
	if not forest then return end
	local cam = workspace.CurrentCamera
	local sway: { { p: BasePart, base: CFrame, h: number, ph: number, amp: number } } = {}
	for _, p in forest:GetDescendants() do
		if p:IsA("BasePart") and (p.Name:find("^Grass") or p.Name:find("^Fern") or p.Name:find("^Weed")) then
			table.insert(sway, { p = p, base = p.CFrame, h = p.Size.Y, ph = (p.Position.X * 0.37 + p.Position.Z * 0.21) % 6.28, amp = if p.Name:find("^Fern") then 0.035 elseif p.Name:find("^Weed") then 0.045 else 0.07 })
		end
	end
	local eye = Instance.new("Part")
	eye.Name = "ForestEyeLight"; eye.Anchored = true; eye.CanCollide = false; eye.CanQuery = false; eye.CanTouch = false
	eye.Transparency = 1; eye.Size = Vector3.one
	local glow = Instance.new("PointLight")
	glow.Color = Color3.fromRGB(150, 175, 220); glow.Brightness = 0.9; glow.Range = 11; glow.Shadows = false
	glow.Parent = eye
	eye.Parent = workspace
	local t0 = os.clock()
	while inCutscene and os.clock() - t0 < 60 do
		eye.CFrame = cam.CFrame * CFrame.new(0, 1.2, 1.5)
		local t = os.clock() - t0
		local camPos = cam.CFrame.Position
		for _, s in sway do
			-- only bother with what's near the camera
			if (s.p.Position - camPos).Magnitude < 70 then
				local gust = 0.6 + 0.4 * math.sin(t * 0.7 + s.ph * 0.3)
				local rx = math.sin(t * 1.4 + s.ph) * s.amp * gust
				local rz = math.cos(t * 1.1 + s.ph * 1.3) * s.amp * 0.8 * gust
				local foot = s.base * CFrame.new(0, -s.h / 2, 0)
				s.p.CFrame = foot * CFrame.Angles(rx, 0, rz) * CFrame.new(0, s.h / 2, 0)
			end
		end
		RunService.RenderStepped:Wait()
	end
	for _, s in sway do s.p.CFrame = s.base end
	eye:Destroy()
end
fxHandlers.Coffin = function()
	local amb = workspace:FindFirstChild("Ambushed")
	local coffin = amb and amb:FindFirstChild("Coffin", true)
	local lid = coffin and coffin:FindFirstChild("Lid")
	if not lid then return end
	-- hinge the lid open at the foot (the -X end, where Drake is standing)
	local hinge = CFrame.new(lid.Position.X - lid.Size.X / 2, lid.Position.Y, lid.Position.Z)
	local lidOffset = lid.Position - hinge.Position
	local open = hinge * CFrame.Angles(0, 0, math.rad(96)) * CFrame.new(lidOffset.X, lidOffset.Y, lidOffset.Z)
	tween(lid, 1.7, { CFrame = open }, Enum.EasingStyle.Quart)
	-- after the lid is off, lift the diary up out of the coffin
	local diary = coffin:FindFirstChild("DiaryCover")
	local pages = coffin:FindFirstChild("DiaryPages")
	task.delay(2.0, function()
		if not diary then return end
		local lift = Vector3.new(0, 2.1, 1.1)
		tween(diary, 0.9, { CFrame = CFrame.new(diary.Position + lift) }, Enum.EasingStyle.Quad)
		if pages then tween(pages, 0.9, { CFrame = CFrame.new(pages.Position + lift) }, Enum.EasingStyle.Quad) end
	end)
end
fxHandlers.Explosion = function()
	local at = Vector3.new(46, 9, -3012)
	local ball = Instance.new("Part")
	ball.Shape = Enum.PartType.Ball
	ball.Anchored = true
	ball.CanCollide, ball.CanQuery, ball.CanTouch = false, false, false
	ball.Material = Enum.Material.Neon
	ball.Color = Color3.fromRGB(255, 154, 66)
	ball.Size = Vector3.new(4, 4, 4)
	ball.CFrame = CFrame.new(at)
	ball.Parent = workspace
	local light = Instance.new("PointLight")
	light.Brightness = 9
	light.Range = 90
	light.Color = Color3.fromRGB(255, 150, 70)
	light.Parent = ball
	local smoke = Instance.new("ParticleEmitter")
	smoke.Color = ColorSequence.new(Color3.fromRGB(42, 40, 38))
	smoke.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, 6), NumberSequenceKeypoint.new(1, 26) })
	smoke.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.1), NumberSequenceKeypoint.new(1, 1) })
	smoke.Lifetime = NumberRange.new(2.5, 4.5)
	smoke.Speed = NumberRange.new(10, 24)
	smoke.SpreadAngle = Vector2.new(180, 180)
	smoke.Rate = 0
	smoke.Parent = ball
	smoke:Emit(42)
	tween(ball, 0.55, { Size = Vector3.new(18, 18, 18) })
	tween(ball, 1.8, { Transparency = 1 })
	camScript:SetAttribute(Attr.Shake, 1.3)
	task.delay(1.3, function()
		if camScript:GetAttribute(Attr.Shake) == 1.3 then
			camScript:SetAttribute(Attr.Shake, 0)
		end
	end)
	task.delay(3.2, function()
		smoke.Enabled = false
	end)
	task.delay(8, function()
		ball:Destroy()
	end)
end

local fadeOutScoreHook: ((number) -> ())? = nil
local function playCutscene(id: string): boolean
	local shots = Story.Cutscenes[id]
	if not shots then return false end
	if fadeOutScoreHook then fadeOutScoreHook(1.5) end
	inCutscene = true
	skipNow = false
	skipArmed = 0
	local names = {}
	for _, s in shots do
		table.insert(names, s.From)
		if s.To then table.insert(names, s.To) end
	end
	local boatPath = Story.BoatPath or { "Ch1_BoatFrom", "Ch1_BoatTo" }
	for _, n in boatPath do
		table.insert(names, n)
	end
	streamAround(names)
	local cam = workspace.CurrentCamera
	cam.CameraType = Enum.CameraType.Scriptable
	tween(barTop, 0.6, { Size = UDim2.fromScale(1, 0.11) })
	tween(barBot, 0.6, { Size = UDim2.fromScale(1, 0.11) })
	local boat = boatModel()
	local boatHome = boat and boat:GetPivot()
	local boatPts: { CFrame } = {}
	for _, n in boatPath do
		table.insert(boatPts, Markers.cframe(n, boatHome or CFrame.identity))
	end
	local boatTo = boatPts[#boatPts]
	local boatAt = riverCurve(boatPts)
	local hum = lp.Character and lp.Character:FindFirstChildOfClass("Humanoid")
	local standUp = hum and (hum.HipHeight + 1) or 3
	for i, s in shots do
		if skipNow then break end
		if s.Quote and not s.QuoteAt then -- (QuoteAt = the quote fades in over the shot instead; handled below)
			-- a quote on black: the words fade in, the attribution fades in ByDelay seconds later, both fade off,
			-- and the black stays so the next shot fades up from it (give that shot a FadeIn)
			quoteCard.Visible = true
			quoteCard.BackgroundTransparency = 0
			quoteText.Text = s.Quote
			quoteBy.Text = smallCaps(s.QuoteBy or "")
			quoteText.Visible = true
			quoteBy.Visible = true
			quoteText.TextTransparency = 1
			quoteBy.TextTransparency = 1
			black.BackgroundTransparency = 1 -- the card is its own black
			tween(quoteText, 1.6, { TextTransparency = 0 }, Enum.EasingStyle.Sine)
			local byAt = s.ByDelay or 0
			local byShown = false
			local qt0 = os.clock()
			while os.clock() - qt0 < (s.Time or 7) do
				if skipNow then break end
				if not byShown and os.clock() - qt0 >= byAt then
					byShown = true
					tween(quoteBy, 1.4, { TextTransparency = 0 }, Enum.EasingStyle.Sine)
				end
				RunService.RenderStepped:Wait()
			end
			if skipNow then
				quoteCard.Visible = false
				break
			end
			tween(quoteText, 0.9, { TextTransparency = 1 }, Enum.EasingStyle.Sine)
			tween(quoteBy, 0.9, { TextTransparency = 1 }, Enum.EasingStyle.Sine)
			task.wait(0.95)
			black.BackgroundTransparency = 0
			quoteCard.Visible = false
			quoteCard.BackgroundTransparency = 1
			local nxt = shots[i + 1]
			if nxt and not nxt.FadeIn then fade(1, 0.55) end
			continue
		end
		local a = Markers.cframe(s.From, cam.CFrame)
		local b = if s.To then Markers.cframe(s.To, a) else a
		local walk = if s.Walk then walkPath(s.Walk, s.WalkKeys, s.Time, { Glide = s.Glide, Lift = s.Lift }) else nil
		if walk then a = walk(0) end
		-- a quote over the shot: words at QuoteAt, attribution ByDelay later, both gone at QuoteOut
		local qState = 0
		if s.QuoteAt then
			quoteText.Text = s.Quote or ""
			quoteBy.Text = smallCaps(s.QuoteBy or "")
			quoteText.TextTransparency = 1
			quoteBy.TextTransparency = 1
			quoteText.Visible = true
			quoteBy.Visible = true
			quoteCard.BackgroundTransparency = 1
			quoteCard.Visible = false
		end
		cam.FieldOfView = s.Fov or 50
		camOverlay.Visible = s.Camcorder == true
		local heroAt = s.Hero and Markers.cframe(s.Hero, CFrame.identity)
		local said: { [number]: boolean } = {}
		local clearAt = math.huge
		if s.Fx and fxHandlers[s.Fx] then
			task.spawn(fxHandlers[s.Fx])
		end
		if i == 1 or s.FadeIn then
			cam.CFrame = a
			tween(black, s.FadeIn or 0.8, { BackgroundTransparency = 1 })
		end
		local t0 = os.clock()
		while true do
			local el = os.clock() - t0
			local u = math.clamp(el / s.Time, 0, 1)
			cam.CFrame = if walk then walk(el) else a:Lerp(b, easeOf(s.Ease, u))
			if s.QuoteAt then
				if qState == 0 and el >= s.QuoteAt then
					qState = 1
					quoteCard.Visible = true
					tween(quoteCard, 2.0, { BackgroundTransparency = 0.45 }, Enum.EasingStyle.Sine) -- dim the forest behind the words
					tween(quoteText, 2.0, { TextTransparency = 0 }, Enum.EasingStyle.Sine)
				elseif qState == 1 and el >= s.QuoteAt + (s.ByDelay or 0) then
					qState = 2
					tween(quoteBy, 1.6, { TextTransparency = 0 }, Enum.EasingStyle.Sine)
				elseif qState == 2 and s.QuoteOut and el >= s.QuoteOut then
					qState = 3
					tween(quoteCard, 1.8, { BackgroundTransparency = 1 }, Enum.EasingStyle.Sine)
					tween(quoteText, 1.6, { TextTransparency = 1 }, Enum.EasingStyle.Sine)
					tween(quoteBy, 1.6, { TextTransparency = 1 }, Enum.EasingStyle.Sine)
				end
			end
			-- the boat and the hero
			if boat and boatHome then
				if s.Boat == "In" then
					local k = 1 - (1 - u) ^ 2.2 -- motoring in, easing off the throttle at the dock
					local bob = CFrame.Angles(math.sin(el * 2.1) * 0.025, 0, math.sin(el * 1.6) * 0.03) + Vector3.new(0, math.sin(el * 2.7) * 0.12, 0)
					local bcf = boatAt(k) * bob
					boat:PivotTo(bcf)
					-- standing on the boards between the stern seat and the middle thwart, hand near the tiller
					holdHero(bcf * CFrame.new(0, -0.45 + standUp, 3.2))
				else
					boat:PivotTo(boatTo * CFrame.new(0, math.sin(el * 1.8) * 0.06, 0))
				end
			end
			if heroAt then holdHero(heroAt) end
			-- subtitles
			for li, line in s.Lines or {} do
				if not said[li] and el >= line.At then
					said[li] = true
					say(line)
					clearAt = el + (line.Hold or 2.5)
				end
			end
			if el > clearAt then
				subtitle.TextTransparency = 1
				subtitle.TextStrokeTransparency = 1
				clearAt = math.huge
			end
			if s.FadeOut and el > s.Time - s.FadeOut and black.BackgroundTransparency > 0.99 then
				tween(black, s.FadeOut, { BackgroundTransparency = 0 })
			end
			if u >= 1 or skipNow then break end
			RunService.RenderStepped:Wait()
		end
		if s.QuoteAt then
			quoteCard.Visible = false
			quoteCard.BackgroundTransparency = 1
		end
	end
	if skipNow then fade(0, 0.35) end
	subtitle.TextTransparency = 1
	subtitle.TextStrokeTransparency = 1
	skipHint.TextTransparency = 1
	camOverlay.Visible = false
	if boat and boatHome then boat:PivotTo(boatHome) end
	tween(barTop, 0.4, { Size = UDim2.fromScale(1, 0) })
	tween(barBot, 0.4, { Size = UDim2.fromScale(1, 0) })
	inCutscene = false
	return true
end

-- skipping: one press arms it, a second press within 2 s skips
UserInputService.InputBegan:Connect(function(input)
	if not inCutscene then return end
	local k = input.KeyCode
	if input.UserInputType == Enum.UserInputType.Touch or input.UserInputType == Enum.UserInputType.MouseButton1 or k == Enum.KeyCode.Space or k == Enum.KeyCode.Return or k == Enum.KeyCode.ButtonA or k == Enum.KeyCode.ButtonStart or k == Enum.KeyCode.Backspace then
		if os.clock() - skipArmed < 2 then
			skipNow = true
		else
			skipArmed = os.clock()
			skipHint.TextTransparency = 0
			task.delay(2, function()
				if os.clock() - skipArmed >= 1.95 then tween(skipHint, 0.3, { TextTransparency = 1 }) end
			end)
		end
	end
end)

-------------------------------------------------------------------------------------------- chapter card
local function chapterCard(n: number)
	local ch = Story.chapter(n)
	if not ch then return end
	cardNum.Text = string.gsub("CHAPTER " .. n, "(.)", "%1 ")
	cardTitle.Text = ch.Title
	cardRule.Size = UDim2.fromOffset(0, 1)
	tween(cardNum, 0.8, { TextTransparency = 0 })
	tween(cardRule, 1.2, { Size = UDim2.fromOffset(260, 1) }, Enum.EasingStyle.Quart)
	task.wait(0.35)
	tween(cardTitle, 1.0, { TextTransparency = 0, TextStrokeTransparency = 0.7 })
	task.wait(4)
	tween(cardNum, 1.2, { TextTransparency = 1 })
	tween(cardTitle, 1.2, { TextTransparency = 1, TextStrokeTransparency = 1 })
	tween(cardRule, 1.2, { Size = UDim2.fromOffset(0, 1) })
end

------------------------------------------------------------------------------------------------ the title
local saveInfo: any = nil
local realSave: any = nil -- what the server last sent; saveInfo can be a dev override of it (DebugSavePreview)
local state = "boot" -- boot, press, menu, chapters, starting, playing, paused, dead, ending
local currentChapter: number? = nil
local items: { { text: string, enabled: boolean, act: () -> () } } = {}
local buttons: { TextButton } = {}
local sel = 1
local titleLoop = 0

-- the menu has two looks, like U1: "centered" (no save: New Game / Options centered in the band) and "save"
-- (a framed picture on the left, a left-aligned title-case list on the right, grouped with gaps, and a dark
-- pill naming the chapter beside Continue). Chapter Select reuses the "save" look with the chapter list.
local menuMode = "main" -- main, chapters
local menuLook = "centered" -- centered, save
K.C_UNSEL_LIGHT = hex(176, 152, 118)
local setThumbChapter: (n: number?) -> ()

local function paint()
	for i, b in buttons do
		local it = items[i]
		local on = i == sel and it.enabled
		b.TextColor3 = if not it.enabled then K.C_DIFF_LOCK elseif on then K.C_SEL elseif menuLook == "save" then K.C_UNSEL_LIGHT else K.C_UNSEL
		b.Text = it.text
	end
	-- in Chapter Select the picture follows the highlighted chapter
	local it = items[sel]
	if menuMode == "chapters" and it and it.chapter and setThumbChapter then setThumbChapter(it.chapter) end
end

local menuExtras: { Instance } = {}
local function setItems(list: { any })
	for _, b in buttons do b:Destroy() end
	for _, x in menuExtras do x:Destroy() end
	table.clear(buttons)
	table.clear(menuExtras)
	items = list
	sel = 1
	while items[sel] and not items[sel].enabled do sel += 1 end
	local save = menuLook == "save"
	for i, it in items do
		if save and it.gapBefore then
			local gap = make("Frame", { Name = "Gap" .. i, LayoutOrder = i * 2 - 1, Size = UDim2.new(1, 0, 0.075, 0), BackgroundTransparency = 1 }, menu)
			table.insert(menuExtras, gap)
		end
		local b = make("TextButton", {
			Name = "Item" .. i, LayoutOrder = i * 2,
			Size = if save then UDim2.new(1, 0, 0.15, 0) else UDim2.new(1, 0, 0.28, 0),
			BackgroundTransparency = 1, FontFace = K.TITLE_UI,
			TextSize = 20, TextScaled = save,
			TextXAlignment = if save then Enum.TextXAlignment.Left else Enum.TextXAlignment.Center,
			AutoButtonColor = false, Text = it.text, TextColor3 = K.C_SEL, ZIndex = 12,
		}, menu)
		if save then make("UITextSizeConstraint", { MaxTextSize = 30, MinTextSize = 14 }, b) end
		-- the dark pill naming your chapter, just right of "Continue"
		if save and it.pill then
			local pill = make("Frame", { Name = "Pill", AnchorPoint = Vector2.new(0, 0.5), Size = UDim2.new(0, 0, 0.62, 0), AutomaticSize = Enum.AutomaticSize.X, BackgroundColor3 = hex(16, 11, 7), BackgroundTransparency = 0.1, BorderSizePixel = 0, ZIndex = 13 }, b)
			make("UICorner", { CornerRadius = UDim.new(1, 0) }, pill)
			make("UIStroke", { Color = hex(96, 74, 48), Thickness = 1, Transparency = 0.3 }, pill)
			make("UIPadding", { PaddingLeft = UDim.new(0, 10), PaddingRight = UDim.new(0, 10) }, pill)
			local pt = label({ Name = "Text", Size = UDim2.new(0, 0, 1, 0), AutomaticSize = Enum.AutomaticSize.X, FontFace = K.TITLE_UI, TextScaled = true, Text = it.pill, TextColor3 = hex(222, 212, 198), ZIndex = 14 }, pill)
			make("UITextSizeConstraint", { MaxTextSize = 16, MinTextSize = 10 }, pt)
			local function place() pill.Position = UDim2.new(0, b.TextBounds.X + 12, 0.5, 0) end
			b:GetPropertyChangedSignal("TextBounds"):Connect(place)
			place()
		end
		b.MouseEnter:Connect(function()
			if it.enabled then sel = i paint() end
		end)
		b.Activated:Connect(function()
			if it.enabled and state == "menu" then it.act() end
		end)
		table.insert(buttons, b)
	end
	paint()
end

-- declared up here so the difficulty buttons (built below) can call it
local start: (what: string, arg: any?) -> ()

-- difficulty select
local diffItems = { "EASY", "NORMAL", "HARD", "CRUSHING" }
local diffLocked = { false, false, false, true }
local diffSel = 2
local diffButtons: { TextButton } = {}
local function diffPaint()
	for i, b in diffButtons do
		local locked = diffLocked[i]
		b.TextColor3 = if locked then K.C_DIFF_LOCK elseif i == diffSel then K.C_DIFF_SEL else K.C_DIFF_UNSEL
	end
end
local function showDifficulty()
	state = "difficulty"
	menu.Visible = false
	legal.Visible = false
	prompt.Visible = false
	selectPrompt.Visible = true
	backPrompt.Visible = true
	difficulty.Visible = true
	-- the band grows to its tallest state (56-79% of the screen) so it sits behind all four difficulties
	band.Size = UDim2.new(1, 0, 0.23, 0)
	band.Position = UDim2.new(0.5, 0, 0.675, 0)
	-- SELECT and BACK share one row just below the band
	selectPrompt.Position = UDim2.new(0.80, 0, 0.83, 0)
	for _, b in diffButtons do b:Destroy() end
	table.clear(diffButtons)
	diffSel = 2
	for i, txt in diffItems do
		local b = make("TextButton", {
			Name = "Diff" .. i, LayoutOrder = i, Size = UDim2.new(1, 0, 0.21, 0), BackgroundTransparency = 1,
			FontFace = K.TITLE_UI, TextSize = 20, TextXAlignment = Enum.TextXAlignment.Left, AutoButtonColor = false,
			Text = txt, TextColor3 = K.C_DIFF_SEL, ZIndex = 13,
		}, diffList)
		b.MouseEnter:Connect(function()
			diffSel = i diffPaint()
		end)
		b.Activated:Connect(function()
			if state == "difficulty" and not diffLocked[i] then start("NewGame") end
		end)
		table.insert(diffButtons, b)
	end
	diffPaint()
end

local mainMenu: () -> ()

start = function(what: string, arg: any?)
	if state == "starting" then return end
	state = "starting"
	titleLoop += 1
	menu.Visible = false
	difficulty.Visible = false
	legal.Visible = false
	prompt.Visible = false
	selectPrompt.Visible = false
	backPrompt.Visible = false
	fade(0, 0.7)
	title.Visible = false
	camOverlay.Visible = false
	ev:FireServer(what, arg)
end

local function openOptions()
	state = "options"
	menu.Visible = false
	difficulty.Visible = false
	legal.Visible = false
	prompt.Visible = false
	selectPrompt.Visible = false
	backPrompt.Visible = false
	options.Visible = true
end

local function closeOptions()
	options.Visible = false
	mainMenu()
end

-- the framed picture: shown with the menu in the "save" look, picture = your save's chapter (or, in Chapter
-- Select, the highlighted chapter). Fades in the first time it appears.
local thumbChapter: number? = nil
setThumbChapter = function(n: number?)
	thumbChapter = n
	local img = n and CHAPTER_THUMBS[n]
	if img then thumbPhoto.Image = img end
end
local function refreshThumb()
	local show = menu.Visible and menuLook == "save" and thumbChapter ~= nil and CHAPTER_THUMBS[thumbChapter :: number] ~= nil
	thumbCaption.Visible = false
	if show then
		if not thumbWrap.Visible then
			thumbWrap.Visible = true
			saveThumb.GroupTransparency = 1
			tween(saveThumb, 0.5, { GroupTransparency = 0 }, Enum.EasingStyle.Sine)
		end
	else
		thumbWrap.Visible = false
	end
end
menu:GetPropertyChangedSignal("Visible"):Connect(refreshThumb)

-- dev hook (DevPanel > Save preview): set DebugSavePreview on this script to fake what the main menu sees.
-- 1-6 = a save on that chapter, 0 = no save, unset = the real save. Only changes what the menu shows; the
-- server's real save is untouched (CONTINUE still continues the real save).
local function applySaveOverride(real: any): any
	local o = script:GetAttribute("DebugSavePreview")
	if type(o) ~= "number" then return real end
	local fake = table.clone(real or { Found = {}, Unlocked = 1 })
	if o <= 0 then
		fake.HasSave = false
	else
		fake.HasSave = true
		fake.Chapter = math.floor(o)
		fake.Unlocked = math.max(fake.Unlocked or 1, math.floor(o))
	end
	return fake
end

-- lay out the band / list / picture / prompts for one of the two looks
local function applyMenuLook(look: string)
	menuLook = look
	local layout = menu:FindFirstChildOfClass("UIListLayout") :: UIListLayout
	if look == "save" then
		-- taller band; picture on the left half, list starting just right of centre
		band.Size = UDim2.new(1, 0, 0.27, 0)
		band.Position = UDim2.new(0.5, 0, 0.70, 0)
		saveThumb.Position = UDim2.new(0.335, 0, 0.70, 0)
		saveThumb.Size = UDim2.new(1, 0, 0.26, 0)
		menu.AnchorPoint = Vector2.new(0, 0.5)
		menu.Position = UDim2.new(0.455, 0, 0.70, 0)
		menu.Size = UDim2.new(0.42, 0, 0.25, 0)
		layout.HorizontalAlignment = Enum.HorizontalAlignment.Left
		layout.Padding = UDim.new(0, 0)
		selectPrompt.Position = UDim2.new(0.80, 0, 0.875, 0)
		backPrompt.Position = UDim2.new(0.92, 0, 0.875, 0)
	else
		band.Size = UDim2.new(1, 0, 0.135, 0)
		band.Position = UDim2.new(0.5, 0, 0.6775, 0)
		menu.AnchorPoint = Vector2.new(0.5, 0.5)
		menu.Position = UDim2.new(0.5, 0, 0.6775, 0)
		menu.Size = UDim2.new(0.3, 0, 0.135, 0)
		layout.HorizontalAlignment = Enum.HorizontalAlignment.Center
		layout.Padding = UDim.new(0, 6)
		selectPrompt.Position = UDim2.new(0.92, 0, 0.785, 0)
		backPrompt.Position = UDim2.new(0.92, 0, 0.83, 0)
	end
	layout.VerticalAlignment = Enum.VerticalAlignment.Center
end

local function openChapters()
	menuMode = "chapters"
	backPrompt.Visible = true
	-- only chapters the server will really start (the real save's unlocks, not a dev fake)
	local unlocked = math.max((realSave and tonumber(realSave.Unlocked)) or 1, 1)
	local list = {}
	local n = 1
	while Story.chapter(n) do
		local ch = Story.chapter(n)
		local num = n
		table.insert(list, { text = num .. "   " .. tostring(ch.Title), enabled = num <= unlocked, chapter = num, act = function() start("Chapter", num) end })
		n += 1
	end
	applyMenuLook("save")
	setItems(list)
	refreshThumb()
end

mainMenu = function()
	state = "menu"
	menuMode = "main"
	options.Visible = false
	difficulty.Visible = false
	legal.Visible = false
	prompt.Visible = false
	selectPrompt.Visible = true
	backPrompt.Visible = false
	menu.Visible = true
	local hasSave = saveInfo and saveInfo.HasSave and tonumber(saveInfo.Chapter)
	local list = {}
	if hasSave then
		local n = tonumber(saveInfo.Chapter) :: number
		local ch = Story.chapter(n)
		setThumbChapter(n)
		applyMenuLook("save")
		table.insert(list, { text = "Continue", enabled = true, pill = ch and ch.Title or ("Chapter " .. n), act = function() start("Continue") end })
		table.insert(list, { text = "Options", enabled = true, act = openOptions })
		table.insert(list, { text = "Chapter Select", enabled = true, gapBefore = true, act = openChapters })
		table.insert(list, { text = "New Game", enabled = true, gapBefore = true, act = showDifficulty })
	else
		setThumbChapter(nil)
		applyMenuLook("centered")
		table.insert(list, { text = "New Game", enabled = true, act = showDifficulty })
		table.insert(list, { text = "Options", enabled = true, act = openOptions })
	end
	setItems(list)
	refreshThumb()
end

local function titleCamera()
	titleLoop += 1
	local my = titleLoop
	task.spawn(function()
		local map = workspace:WaitForChild("TitleDiorama", 10)
		local cam = workspace.CurrentCamera
		cam.CameraType = Enum.CameraType.Scriptable
		cam.FieldOfView = 30
		local fallback = Vector3.new(0, 5000, 0)
		while my == titleLoop do
			local base = if map and map:IsA("Model") then map:GetPivot().Position else fallback
			local t = os.clock()
			local eye = base + Vector3.new(0, 21.9 + math.sin(t * 0.07) * 0.14, 8.0 + math.cos(t * 0.085) * 0.55)
			local at = base + Vector3.new(0, 0.38, 0)
			cam.CFrame = CFrame.lookAt(eye, at)
			cam.FieldOfView = 30 + math.sin(t * 0.065) * 0.2
			local baseBrightness = (Story.Lighting.TitleChart and Story.Lighting.TitleChart.Brightness) or 2.6
			Lighting.Brightness = baseBrightness * (1 + math.sin(t * 6.2) * 0.018 + math.sin(t * 15.7) * 0.008)
			RunService.RenderStepped:Wait()
		end
	end)
end

local function hideTitleLogo(on: boolean)
	local map = workspace:FindFirstChild("TitleDiorama")
	if not map then return end
	for _, n in ipairs({ "U1Title_Title_White", "U1Title_Title_Shadow", "U1Title_Tape_Gold", "U1Title_Tape_Shadow", "U1Title_Tape_Highlight", "U1Title_Tape_Ink" }) do
		local node = map:FindFirstChild(n)
		if node then
			for _, d in ipairs(node:GetDescendants()) do
				if d:IsA("BasePart") then d.LocalTransparencyModifier = if on then 1 else 0 end
			end
		end
	end
end

local function showTitle()
	state = "press"
	freeze(true, true)
	holdHero(nil)
	applyLighting("TitleChart")
	hide(Story.Chapters[1].Hide)
	setAmbience(nil)
	playTitleMusic(true)
	hideTitleLogo(true)
	title.Visible = true
	shade.Visible = true
	warm.Visible = false
	logo2D.Visible = true
	tape.Visible = true
	tapeBack.Visible = true
	tapeText.Visible = true
	tmLabel.Visible = true
	band.Visible = true
	band.Size = UDim2.new(1, 0, 0.095, 0)
	band.Position = UDim2.new(0.5, 0, 0.6675, 0)
	prompt.Visible = true
	legal.Visible = true
	menu.Visible = false
	difficulty.Visible = false
	selectPrompt.Visible = false
	backPrompt.Visible = false
	titleCamera()
	-- let the title's first frames settle under black, then a slow eased fade up
	task.wait(0.25)
	TweenService:Create(black, TweenInfo.new(2.2, Enum.EasingStyle.Sine, Enum.EasingDirection.Out), { BackgroundTransparency = 1 }):Play()
	task.wait(2.2)
end

local function bootSequence()
	state = "boot"
	freeze(true, true)
	hideTitleLogo(true)
	boot.Visible = true
	black.BackgroundTransparency = 0
	-- each card eases in and out as one piece (Sine), with short black beats between
	local function card(c: CanvasGroup, inT: number, hold: number, outT: number)
		c.GroupTransparency = 1
		c.Visible = true
		local plate = c:FindFirstChild("Plate")
		local paw = plate and plate:FindFirstChild("Paw")
		if paw and paw:IsA("Frame") then
			-- the paw prints itself onto the plate a beat after the card starts fading up
			paw.Rotation = -21
			paw.Position = UDim2.fromScale(0.755, 0.462)
			TweenService:Create(paw, TweenInfo.new(0.34, Enum.EasingStyle.Back, Enum.EasingDirection.Out, 0, false, inT + 0.15), { Rotation = -9, Position = UDim2.fromScale(0.755, 0.5) }):Play()
		end
		tween(c, inT, { GroupTransparency = 0 }, Enum.EasingStyle.Sine)
		task.wait(inT + hold)
		tween(c, outT, { GroupTransparency = 1 }, Enum.EasingStyle.Sine)
		task.wait(outT)
		c.Visible = false
	end
	task.wait(0.8)
	card(sony, 0.9, 1.9, 0.9)
	task.wait(0.45)
	card(nd, 0.8, 2.2, 0.9)
	-- a brief black beat (was 3.6 s of dead air) before the title fades up
	task.wait(1.2)
	boot.Visible = false
	showTitle()
end

-- prompt pulse (smooth breathe, ~1.5 s)
task.spawn(function()
	while true do
		if state == "press" and prompt.Visible then
			local b = 0.45 + 0.55 * (0.5 + 0.5 * math.sin(os.clock() * (2 * math.pi / 1.5)))
			prompt.TextTransparency = 1 - b
		end
		RunService.RenderStepped:Wait()
	end
end)

-- camcorder REC dot blink
task.spawn(function()
	while true do
		if camOverlay.Visible then
			recDot.Visible = not recDot.Visible
			task.wait(0.35)
		else
			RunService.RenderStepped:Wait()
		end
	end
end)

UserInputService.InputBegan:Connect(function(input, processed)
	local k = input.KeyCode
	local t = input.UserInputType
	if state == "press" then
		if t == Enum.UserInputType.Keyboard or t == Enum.UserInputType.MouseButton1 or t == Enum.UserInputType.Touch or t == Enum.UserInputType.Gamepad1 then
			if k == Enum.KeyCode.Escape then return end
			prompt.Visible = false
			legal.Visible = false
			ev:FireServer("Hello")
			mainMenu()
		end
		return
	end
	if state == "options" then
		if k == Enum.KeyCode.Escape or k == Enum.KeyCode.Backspace or k == Enum.KeyCode.ButtonB or k == Enum.KeyCode.Return or k == Enum.KeyCode.ButtonA then
			closeOptions()
		end
		return
	end
	if state == "difficulty" then
		if k == Enum.KeyCode.Up or k == Enum.KeyCode.W or k == Enum.KeyCode.DPadUp then
			diffSel = if diffSel == 1 then 4 else diffSel - 1
			diffPaint()
		elseif k == Enum.KeyCode.Down or k == Enum.KeyCode.S or k == Enum.KeyCode.DPadDown then
			diffSel = if diffSel == 4 then 1 else diffSel + 1
			diffPaint()
		elseif k == Enum.KeyCode.Return or k == Enum.KeyCode.KeypadEnter or k == Enum.KeyCode.ButtonA then
			if not diffLocked[diffSel] then start("NewGame") end
		elseif k == Enum.KeyCode.Backspace or k == Enum.KeyCode.ButtonB or k == Enum.KeyCode.Escape then
			mainMenu()
		end
		return
	end
	if state ~= "menu" then return end
	if processed and t == Enum.UserInputType.MouseButton1 then return end
	local function step(d: number)
		for _ = 1, #items do
			sel = (sel - 1 + d) % #items + 1
			if items[sel].enabled then break end
		end
		paint()
	end
	if k == Enum.KeyCode.Up or k == Enum.KeyCode.W or k == Enum.KeyCode.DPadUp then
		step(-1)
	elseif k == Enum.KeyCode.Down or k == Enum.KeyCode.S or k == Enum.KeyCode.DPadDown then
		step(1)
	elseif k == Enum.KeyCode.Return or k == Enum.KeyCode.KeypadEnter or k == Enum.KeyCode.ButtonA then
		local it = items[sel]
		if it and it.enabled then it.act() end
	elseif k == Enum.KeyCode.Backspace or k == Enum.KeyCode.ButtonB or k == Enum.KeyCode.Escape then
		if menuMode == "chapters" then mainMenu() end
	end
end)

------------------------------------------------------------------------------------ hints and treasures
local CollectionService = game:GetService("CollectionService")
local Tag = Names.Tag

-- a control hint, top-centre: a key cap and what it does
local hintBox = make("Frame", { Name = "Hint", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.new(0.5, 0, 0, 78), Size = UDim2.fromOffset(620, 54), BackgroundColor3 = Color3.fromRGB(10, 10, 8), BackgroundTransparency = 1, Visible = false, ZIndex = 35 })
make("UICorner", { CornerRadius = UDim.new(0, 6) }, hintBox)
local hintStroke = make("UIStroke", { Color = GOLD, Thickness = 1, Transparency = 1 }, hintBox)
local hintKey = label({ Name = "Key", AnchorPoint = Vector2.new(0, 0.5), Position = UDim2.new(0, 14, 0.5, 0), Size = UDim2.fromOffset(120, 30), FontFace = SANS, TextSize = 15, TextColor3 = Color3.fromRGB(20, 16, 8), TextTransparency = 1, ZIndex = 36 }, hintBox)
hintKey.BackgroundTransparency = 1
hintKey.BackgroundColor3 = GOLD
make("UICorner", { CornerRadius = UDim.new(0, 4) }, hintKey)
local hintText = label({ Name = "Text", Position = UDim2.fromOffset(148, 0), Size = UDim2.new(1, -160, 1, 0), FontFace = SANS_LIGHT, TextSize = 17, TextXAlignment = Enum.TextXAlignment.Left, TextWrapped = true, TextTransparency = 1, ZIndex = 36 }, hintBox)

local function inputKind(): string
	local t = UserInputService:GetLastInputType()
	if t == Enum.UserInputType.Touch then return "Touch" end
	if string.find(t.Name, "Gamepad", 1, true) then return "Gamepad" end
	return "Keyboard"
end

local hintToken = 0
local shownHints: { [string]: boolean } = {}
local function showHint(id: string)
	local h = Story.Hints[id]
	if not h then return end
	hintToken += 1
	local my = hintToken
	hintKey.Text = h.Keys[inputKind()] or h.Keys.Keyboard
	hintKey.Size = UDim2.fromOffset(math.max(56, 14 + #hintKey.Text * 10), 30)
	hintText.Position = UDim2.fromOffset(hintKey.Size.X.Offset + 30, 0)
	hintText.Size = UDim2.new(1, -(hintKey.Size.X.Offset + 42), 1, 0)
	hintText.Text = h.Text
	hintBox.Visible = true
	tween(hintBox, 0.3, { BackgroundTransparency = 0.3 })
	tween(hintStroke, 0.3, { Transparency = 0.55 })
	tween(hintKey, 0.3, { BackgroundTransparency = 0, TextTransparency = 0 })
	tween(hintText, 0.3, { TextTransparency = 0 })
	task.delay(6, function()
		if my ~= hintToken then return end
		tween(hintBox, 0.5, { BackgroundTransparency = 1 })
		tween(hintStroke, 0.5, { Transparency = 1 })
		tween(hintKey, 0.5, { BackgroundTransparency = 1, TextTransparency = 1 })
		tween(hintText, 0.5, { TextTransparency = 1 }).Completed:Wait()
		if my == hintToken then hintBox.Visible = false end
	end)
end

-- walking into a hint zone (checked a few times a second; zones are plain boxes, no physics)
task.spawn(function()
	while true do
		task.wait(0.2)
		if state == "playing" and not busy then
			local r = root()
			if r then
				for _, z in CollectionService:GetTagged(Tag.HintZone) do
					local id = z:GetAttribute(Attr.Hint)
					if type(id) == "string" and not shownHints[id] and z:IsA("BasePart") then
						local q = z.CFrame:PointToObjectSpace(r.Position)
						local h = z.Size / 2
						if math.abs(q.X) < h.X and math.abs(q.Y) < h.Y and math.abs(q.Z) < h.Z then
							shownHints[id] = true
							showHint(id)
							break
						end
					end
				end
			end
		end
	end
end)

-------------------------------------------------------------------------------------- banter and LOOK
local function inside(z: BasePart, p: Vector3): boolean
	local q = z.CFrame:PointToObjectSpace(p)
	local h = z.Size / 2
	return math.abs(q.X) < h.X and math.abs(q.Y) < h.Y and math.abs(q.Z) < h.Z
end

-- banter: Rook to himself, Marta on the radio. You keep control; a cutscene cuts it off.
local barkToken = 0
local spokenBarks: { [string]: boolean } = {}
local function playBark(id: string)
	local lines = (Story :: any).Barks and (Story :: any).Barks[id]
	if not lines then return end
	barkToken += 1
	local my = barkToken
	task.spawn(function()
		for _, line in lines do
			if my ~= barkToken or busy then return end
			say(line)
			task.wait(line.Hold or 3)
		end
		if my == barkToken and not busy then
			tween(subtitle, 0.4, { TextTransparency = 1, TextStrokeTransparency = 1 })
		end
	end)
end

-- the score (Story.Music): one track at a time, cross-faded
local SoundService = game:GetService("SoundService")
local scoreToken = 0
local scoreSound: Sound? = nil
local playedCues: { [string]: boolean } = {}
local function fadeOutScore(t: number)
	local s = scoreSound
	scoreSound = nil
	if s then
		tween(s, t, { Volume = 0 }).Completed:Connect(function()
			s:Destroy()
		end)
	end
end
fadeOutScoreHook = fadeOutScore
local function playCue(id: string)
	local cue = (Story :: any).Music and (Story :: any).Music[id]
	if not cue then return end
	fadeOutScore(1.2)
	scoreToken += 1
	local my = scoreToken
	local s = Instance.new("Sound")
	s.Name = "Score_" .. id
	s.SoundId = cue.Id
	s.Volume = 0
	s.Parent = SoundService
	scoreSound = s
	s:Play()
	tween(s, cue.FadeIn or 1, { Volume = cue.Volume or 0.4 })
	s.Ended:Connect(function()
		if scoreSound == s then scoreSound = nil end
		s:Destroy()
	end)
	if cue.Length then
		task.delay(cue.Length, function()
			if my == scoreToken and scoreSound == s then fadeOutScore(cue.FadeOut or 2) end
		end)
	end
end

-- LOOK: inside a look zone a prompt shows; hold it and the camera swings to what the zone wants you to see
local lookPrompt = make("TextButton", { Name = "LookPrompt", AnchorPoint = Vector2.new(0.5, 1), Position = UDim2.new(0.5, 0, 1, -104), Size = UDim2.fromOffset(150, 38), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 1, AutoButtonColor = false, Text = "", Visible = false, ZIndex = 40 })
make("UICorner", { CornerRadius = UDim.new(0, 6) }, lookPrompt)
local lookStroke = make("UIStroke", { Color = GOLD, Transparency = 1, Thickness = 1 }, lookPrompt)
local lookKey = label({ Name = "Key", Position = UDim2.fromOffset(8, 5), Size = UDim2.fromOffset(44, 28), FontFace = SANS, TextSize = 16, TextColor3 = Color3.fromRGB(20, 18, 14), BackgroundTransparency = 1, TextTransparency = 1, ZIndex = 41 }, lookPrompt)
lookKey.BackgroundColor3 = GOLD
make("UICorner", { CornerRadius = UDim.new(0, 4) }, lookKey)
local lookText = label({ Name = "Text", Position = UDim2.fromOffset(60, 0), Size = UDim2.new(1, -66, 1, 0), FontFace = SANS, TextSize = 16, Text = "L O O K", TextXAlignment = Enum.TextXAlignment.Left, TextTransparency = 1, ZIndex = 41 }, lookPrompt)

local lookZone: BasePart? = nil
local lookHeld = false
local function setLook(on: boolean)
	lookHeld = on
	local z = lookZone
	local target = if on and z then z:GetAttribute(Attr.Look) else nil
	camScript:SetAttribute(Attr.LookAt, if typeof(target) == "Vector3" then target else nil)
end
local function showLookPrompt(on: boolean)
	if on then
		local keys = (Story :: any).LookKeys or {}
		lookKey.Text = keys[inputKind()] or "T"
		lookPrompt.Visible = true
		tween(lookPrompt, 0.25, { BackgroundTransparency = 0.35 })
		tween(lookStroke, 0.25, { Transparency = 0.5 })
		tween(lookKey, 0.25, { BackgroundTransparency = 0, TextTransparency = 0 })
		tween(lookText, 0.25, { TextTransparency = 0 })
	else
		tween(lookPrompt, 0.3, { BackgroundTransparency = 1 })
		tween(lookStroke, 0.3, { Transparency = 1 })
		tween(lookKey, 0.3, { BackgroundTransparency = 1, TextTransparency = 1 })
		tween(lookText, 0.3, { TextTransparency = 1 }).Completed:Connect(function()
			if not lookZone then lookPrompt.Visible = false end
		end)
	end
end
local function setLookZone(z: BasePart?)
	if z == lookZone then return end
	lookZone = z
	if not z and lookHeld then setLook(false) end
	showLookPrompt(z ~= nil)
end
ContextActionService:BindActionAtPriority("Story_Look", function(_, st, _)
	if st == Enum.UserInputState.Begin then
		if not lookZone or busy then return Enum.ContextActionResult.Pass end
		setLook(true)
		return Enum.ContextActionResult.Sink
	elseif lookHeld then
		setLook(false)
		return Enum.ContextActionResult.Sink
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.High.Value, Enum.KeyCode.T, Enum.KeyCode.DPadRight)
lookPrompt.Activated:Connect(function() -- touch: a tap looks for a couple of seconds
	if not lookZone or busy then return end
	setLook(true)
	task.delay(2.5, function()
		if lookHeld then setLook(false) end
	end)
end)

task.spawn(function()
	while true do
		task.wait(0.15)
		local r = root()
		local zone: BasePart? = nil
		if state == "playing" and not busy and r then
			for _, z in CollectionService:GetTagged(Tag.BarkZone) do
				local id = z:GetAttribute(Attr.Bark)
				if type(id) == "string" and not spokenBarks[id] and z:IsA("BasePart") and inside(z, r.Position) then
					spokenBarks[id] = true
					playBark(id)
					break
				end
			end
			for _, z in CollectionService:GetTagged(Tag.MusicZone) do
				local id = z:GetAttribute(Attr.Music)
				if type(id) == "string" and not playedCues[id] and z:IsA("BasePart") and inside(z, r.Position) then
					playedCues[id] = true
					playCue(id)
					break
				end
			end
			for _, z in CollectionService:GetTagged(Tag.LookZone) do
				if z:IsA("BasePart") and inside(z, r.Position) then
					zone = z
					break
				end
			end
		end
		setLookZone(zone)
	end
end)

-- TREASURE FOUND, bottom-right
local treasureBox = make("Frame", { Name = "Treasure", AnchorPoint = Vector2.new(1, 1), Position = UDim2.new(1, -30, 1, -62), Size = UDim2.fromOffset(380, 76), BackgroundTransparency = 1, Visible = false, ZIndex = 50 })
local tTop = label({ Name = "Top", Size = UDim2.new(1, 0, 0, 18), FontFace = SANS, TextSize = 14, Text = string.gsub("TREASURE FOUND", "(.)", "%1 "), TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = GOLD, TextTransparency = 1, ZIndex = 50 }, treasureBox)
local tName = label({ Name = "Name", Position = UDim2.fromOffset(0, 22), Size = UDim2.new(1, 0, 0, 30), FontFace = SERIF, TextSize = 26, TextXAlignment = Enum.TextXAlignment.Right, TextTransparency = 1, TextStrokeTransparency = 1, ZIndex = 50 }, treasureBox)
local tCount = label({ Name = "Count", Position = UDim2.fromOffset(0, 54), Size = UDim2.new(1, 0, 0, 18), FontFace = SANS_LIGHT, TextSize = 14, TextXAlignment = Enum.TextXAlignment.Right, TextColor3 = DIM, TextTransparency = 1, ZIndex = 50 }, treasureBox)
local treasureToken = 0
local function showTreasure(name: string, have: number, total: number)
	treasureToken += 1
	local my = treasureToken
	tName.Text = name
	tCount.Text = string.format("%d / %d", have, total)
	treasureBox.Visible = true
	tween(tTop, 0.35, { TextTransparency = 0 })
	tween(tName, 0.35, { TextTransparency = 0, TextStrokeTransparency = 0.6 })
	tween(tCount, 0.35, { TextTransparency = 0 })
	task.delay(4.5, function()
		if my ~= treasureToken then return end
		tween(tTop, 0.6, { TextTransparency = 1 })
		tween(tName, 0.6, { TextTransparency = 1, TextStrokeTransparency = 1 })
		tween(tCount, 0.6, { TextTransparency = 1 }).Completed:Wait()
		if my == treasureToken then treasureBox.Visible = false end
	end)
end

-- treasures already found are hidden (on your screen; another player may still be looking for theirs)
local found: { [string]: boolean } = {}
local function refreshTreasure(touch: Instance)
	local id = touch:GetAttribute(Attr.Treasure)
	local m = touch.Parent
	if type(id) ~= "string" or not m then return end
	local gone = found[id] == true
	for _, d in m:GetDescendants() do
		if d:IsA("BasePart") and d ~= touch then
			d.LocalTransparencyModifier = if gone then 1 else 0
		elseif d:IsA("ParticleEmitter") then
			d.Enabled = not gone
		end
	end
end
local function refreshAll()
	for _, t in CollectionService:GetTagged(Tag.Treasure) do refreshTreasure(t) end
end
CollectionService:GetInstanceAddedSignal(Tag.Treasure):Connect(function(t) task.defer(refreshTreasure, t) end)

------------------------------------------------------------------------------------------- server messages
ev.OnClientEvent:Connect(function(what: string, a: any, b: any, c: any)
	if what == "Save" then
		realSave = a
		saveInfo = applySaveOverride(a)
		table.clear(found)
		for _, id in a.Found or {} do found[id] = true end
		refreshAll()
		if state == "menu" then mainMenu() end
	elseif what == "Treasure" then
		found[a] = true
		refreshAll()
		local t = Story.treasure(a)
		if t then showTreasure(t.Name, b, c or b) end
	elseif what == "Autosave" then
		if a == "start" then showSaving() else hideSaving() end
	elseif what == "Begin" then
		if state ~= "starting" and state ~= "playing" and state ~= "paused" then return end
		local n = a.Chapter
		local ch = Story.chapter(n)
		if not ch then return end
		titleLoop += 1 -- stop the title camera
		title.Visible = false
		playTitleMusic(false)
		applyLighting(ch.Lighting)
		hide(ch.Hide)
		setAmbience(ch.Lighting)
		freeze(true, false)
		task.wait(0.2)
		if a.Intro and ch.Intro then
			playCutscene(ch.Intro)
			holdHero(Markers.cframe(ch.Start, CFrame.new(0, 10, 0)))
		end
		-- into the game: the camera sits behind the hero again, then the picture fades up
		holdHero(nil)
		freeze(false)
		state = "playing"
		currentChapter = n
		task.wait(0.15)
		fade(1, 1.0)
		if not a.Quiet then chapterCard(n) end
	elseif what == "Quake" then
		-- the hull taking the hit: shake the shoulder camera, then let it settle
		local mag = if type(a) == "number" then a else 1
		camScript:SetAttribute(Attr.Shake, mag)
		task.delay(1.3, function()
			if camScript:GetAttribute(Attr.Shake) == mag then
				camScript:SetAttribute(Attr.Shake, 0)
			end
		end)
	elseif what == "Bark" then
		playBark(a)
	elseif what == "ChapterEnd" then
		local n = a
		local hasNext = b == true
		local ch = Story.chapter(n)
		if not ch or state == "ending" then return end
		state = "ending"
		freeze(true, false)
		local r = root()
		if r then holdHero(r.CFrame) end
		if ch.Outro then playCutscene(ch.Outro) else fade(0, 1) end
		-- CHAPTER COMPLETE
		done.Visible = true
		doneTop.Text = string.gsub("CHAPTER " .. n .. "  COMPLETE", "(.)", "%1 ")
		doneMain.Text = ch.Title
		doneSub.Text = if Story.chapter(n + 1) then "" else "TO BE CONTINUED"
		for _, o in { doneTop, doneMain, doneSub } do tween(o, 1.2, { TextTransparency = 0 }) end
		task.wait(5)
		for _, o in { doneTop, doneMain, doneSub } do tween(o, 1, { TextTransparency = 1 }) end
		task.wait(1.1)
		done.Visible = false
		holdHero(nil)
		if hasNext then
			-- straight on into the next chapter, like the game it's modelled on (the screen is still black)
			state = "starting"
			ev:FireServer("Chapter", n + 1)
		else
			ev:FireServer("Title")
			ev:FireServer("Hello")
			toFront()
		end
	end
end)

---------------------------------------------------------------------------------------------- pause menu
-- P / Start: the chapter you're in, your treasures, and Resume / Restart from checkpoint / Quit to title
local pause = make("Frame", { Name = "Pause", Size = UDim2.fromScale(1, 1), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0.22, Visible = false, ZIndex = 70 })
label({ Name = "Paused", Position = UDim2.new(0.07, 0, 0.28, 0), Size = UDim2.fromOffset(500, 22), FontFace = SANS, TextSize = 16, Text = string.gsub("PAUSED", "(.)", "%1 "), TextXAlignment = Enum.TextXAlignment.Left, TextColor3 = GOLD, ZIndex = 71 }, pause)
local pChapter = label({ Name = "Chapter", Position = UDim2.new(0.07, 0, 0.28, 30), Size = UDim2.fromOffset(700, 44), FontFace = SERIF, TextSize = 36, TextXAlignment = Enum.TextXAlignment.Left, ZIndex = 71 }, pause)
local pTreasure = label({ Name = "Treasures", Position = UDim2.new(0.07, 0, 0.28, 80), Size = UDim2.fromOffset(500, 20), FontFace = SANS_LIGHT, TextSize = 15, TextXAlignment = Enum.TextXAlignment.Left, TextColor3 = DIM, ZIndex = 71 }, pause)
local pMenu = make("Frame", { Name = "Menu", Position = UDim2.new(0.07, 6, 0.28, 124), Size = UDim2.fromOffset(520, 180), BackgroundTransparency = 1, ZIndex = 71 }, pause)
make("UIListLayout", { Padding = UDim.new(0, 8), SortOrder = Enum.SortOrder.LayoutOrder }, pMenu)

-- the gear panel on the right: both carried weapons with their own magazines and the grenade count
local pWeapons = make("Frame", { Name = "Weapons", Position = UDim2.new(0.56, 0, 0.28, 0), Size = UDim2.fromOffset(620, 320), BackgroundTransparency = 1, ZIndex = 71 }, pause)
label({ Name = "Header", Size = UDim2.fromOffset(400, 20), FontFace = SANS, TextSize = 14, Text = string.gsub("WEAPONS", "(.)", "%1 "), TextColor3 = GOLD, TextXAlignment = Enum.TextXAlignment.Left, ZIndex = 72 }, pWeapons)
make("Frame", { Name = "Rule", Position = UDim2.fromOffset(0, 28), Size = UDim2.fromOffset(360, 1), BackgroundColor3 = GOLD, BackgroundTransparency = 0.4, BorderSizePixel = 0, ZIndex = 72 }, pWeapons)
local pSlotRows = {}
for i = 1, 2 do
	local row = make("Frame", { Name = "Slot" .. i, Position = UDim2.fromOffset(0, 44 + (i - 1) * 58), Size = UDim2.fromOffset(540, 52), BackgroundTransparency = 1, ZIndex = 72 }, pWeapons)
	local bar = make("Frame", { Name = "Active", Position = UDim2.fromOffset(-14, 4), Size = UDim2.fromOffset(2, 40), BackgroundColor3 = GOLD, BackgroundTransparency = 1, BorderSizePixel = 0, ZIndex = 72 }, row)
	local num = label({ Name = "Num", Size = UDim2.fromOffset(24, 44), FontFace = SANS, TextSize = 18, Text = tostring(i), TextColor3 = DIM, TextXAlignment = Enum.TextXAlignment.Left, ZIndex = 72 }, row)
	local name = label({ Name = "Name", Position = UDim2.fromOffset(30, 0), Size = UDim2.fromOffset(400, 26), FontFace = SANS, TextSize = 21, Text = "", TextXAlignment = Enum.TextXAlignment.Left, ZIndex = 72 }, row)
	local ammo = label({ Name = "Ammo", Position = UDim2.fromOffset(30, 27), Size = UDim2.fromOffset(400, 20), FontFace = SANS_LIGHT, TextSize = 15, TextColor3 = DIM, Text = "", TextXAlignment = Enum.TextXAlignment.Left, ZIndex = 72 }, row)
	pSlotRows[i] = { name = name, ammo = ammo, bar = bar, num = num }
end
local pGrenades = label({ Name = "Grenades", Position = UDim2.fromOffset(0, 176), Size = UDim2.fromOffset(460, 24), FontFace = SANS_LIGHT, TextSize = 15, TextColor3 = DIM, TextXAlignment = Enum.TextXAlignment.Left, Text = "", ZIndex = 72 }, pWeapons)

local pistolEv = Net.event("Pistol")
local function paintLoadout(data)
	if not pause.Visible then return end
	local slots = data and data.slots or {}
	local active = data and data.active or 1
	for i, ui in pSlotRows do
		local s = slots[i]
		if s then
			ui.name.Text = s.name or s.id or ""
			ui.ammo.Text = string.format("%d  /  %d", s.ammo or 0, s.reserve or 0)
			ui.name.TextColor3 = if i == active then GOLD else WHITE
			ui.num.TextColor3 = if i == active then GOLD else DIM
			ui.bar.BackgroundTransparency = if i == active then 0 else 1
		else
			ui.name.Text = "-"
			ui.ammo.Text = ""
			ui.name.TextColor3 = DIM
			ui.bar.BackgroundTransparency = 1
		end
	end
	local pc = script.Parent:FindFirstChild("PistolClient")
	local n = pc and pc:GetAttribute("Grenades") or 0
	pGrenades.Text = string.format("GRENADES   %d / 4", n)
end
pistolEv.OnClientEvent:Connect(function(kind, data)
	if kind == "loadout" then
		paintLoadout(data)
	end
end)
local pItems: { { text: string, act: () -> () } } = {}
local pButtons: { TextButton } = {}
local pSel = 1
local function pPaint()
	for i, b in pButtons do
		b.TextColor3 = if i == pSel then GOLD else WHITE
		b.Text = (if i == pSel then "—  " else "     ") .. pItems[i].text
	end
end

local function closePause(resume: boolean)
	pause.Visible = false
	if resume then
		state = "playing"
		holdHero(nil)
		camScript:SetAttribute(Attr.CameraKeepView, true) -- carry on looking the way you were
		freeze(false)
	end
end

local function openPause()
	if state ~= "playing" or busy then return end
	state = "paused"
	local r = root()
	if r then holdHero(r.CFrame) end
	freeze(true, true)
	local ch = currentChapter and Story.chapter(currentChapter)
	pChapter.Text = ch and string.format("Chapter %d  —  %s", ch.Number, ch.Title) or ""
	local have, total = 0, 0
	for _, t in Story.Treasures do
		if t.Chapter == currentChapter then
			total += 1
			if found[t.Id] then have += 1 end
		end
	end
	pTreasure.Text = if total > 0 then string.format("TREASURES  %d / %d", have, total) else ""
	pistolEv:FireServer("loadout")
	for _, b in pButtons do b:Destroy() end
	table.clear(pButtons)
	pItems = {
		{ text = "RESUME", act = function() closePause(true) end },
		{ text = "RESTART FROM CHECKPOINT", act = function()
			closePause(false)
			fade(0, 0.5)
			holdHero(nil)
			freeze(false)
			state = "dead" -- the server respawns you at the checkpoint; the picture fades back in on the new character
			ev:FireServer("Restart")
		end },
		{ text = if Dev.on then "QUIT TO LEVEL SELECT" else "QUIT TO TITLE", act = function()
			closePause(false)
			fade(0, 0.6)
			holdHero(nil)
			currentChapter = nil
			ev:FireServer("Title")
			ev:FireServer("Hello")
			toFront()
		end },
	}
	pSel = 1
	for i, it in pItems do
		local b = make("TextButton", { Name = "Item" .. i, LayoutOrder = i, Size = UDim2.fromOffset(520, 34), BackgroundTransparency = 1, FontFace = SANS, TextSize = 22, TextXAlignment = Enum.TextXAlignment.Left, AutoButtonColor = false, Text = it.text, ZIndex = 72 }, pMenu)
		b.MouseEnter:Connect(function() pSel = i pPaint() end)
		b.Activated:Connect(function() if state == "paused" then it.act() end end)
		table.insert(pButtons, b)
	end
	pPaint()
	pause.Visible = true
end

UserInputService.InputBegan:Connect(function(input, processed)
	local k = input.KeyCode
	if k == Enum.KeyCode.P or k == Enum.KeyCode.ButtonStart then
		if state == "playing" then
			openPause()
		elseif state == "paused" then
			closePause(true)
		end
		return
	end
	if state ~= "paused" then return end
	if k == Enum.KeyCode.Up or k == Enum.KeyCode.W or k == Enum.KeyCode.DPadUp then
		pSel = (pSel - 2) % #pItems + 1
		pPaint()
	elseif k == Enum.KeyCode.Down or k == Enum.KeyCode.S or k == Enum.KeyCode.DPadDown then
		pSel = pSel % #pItems + 1
		pPaint()
	elseif k == Enum.KeyCode.Return or k == Enum.KeyCode.KeypadEnter or k == Enum.KeyCode.ButtonA then
		pItems[pSel].act()
	elseif k == Enum.KeyCode.Backspace or k == Enum.KeyCode.ButtonB then
		closePause(true)
	end
end)

-- a small pause button for touch screens (top-left, under the Roblox buttons)
local pauseTouch = make("TextButton", { Name = "PauseTouch", Position = UDim2.fromOffset(14, 64), Size = UDim2.fromOffset(44, 44), BackgroundColor3 = Color3.new(0, 0, 0), BackgroundTransparency = 0.45, Text = "II", FontFace = SANS, TextSize = 18, TextColor3 = WHITE, Visible = false, ZIndex = 60 })
make("UICorner", { CornerRadius = UDim.new(1, 0) }, pauseTouch)
pauseTouch.Activated:Connect(openPause)
RunService.Heartbeat:Connect(function()
	pauseTouch.Visible = state == "playing" and UserInputService.TouchEnabled and not busy
end)

-------------------------------------------------------------------------------------- falling to your death
-- the picture fades out as you die and fades back in at the checkpoint
local function watchDeath(char: Model)
	local hum = char:WaitForChild("Humanoid", 5) :: Humanoid?
	if not hum then return end
	hum.Died:Connect(function()
		if state == "playing" then
			state = "dead"
			tween(black, 1.1, { BackgroundTransparency = 0 })
		end
	end)
end
if lp.Character then task.spawn(watchDeath, lp.Character) end
lp.CharacterAdded:Connect(function(char)
	task.spawn(watchDeath, char)
	if state == "dead" then
		task.wait(0.6)
		state = "playing"
		fade(1, 0.9)
	end
end)

------------------------------------------------------------------------------------------------- boot
lp.CharacterAdded:Connect(function()
	-- respawned mid-game (a fall): the HUD comes back with the new character, the story stays out of the way
	if busy and (state == "press" or state == "menu" or state == "chapters") then
		task.wait(0.1)
		freeze(true, true)
	end
end)

-- dev hook: DebugSavePreview changed (see applySaveOverride). Re-applies the override and refreshes the menu;
-- on the "Press START" screen it also skips to the main menu so the preview can be seen straight away.
script:GetAttributeChangedSignal("DebugSavePreview"):Connect(function()
	if not Dev.on then return end
	saveInfo = applySaveOverride(realSave)
	if state == "press" then
		prompt.Visible = false
		legal.Visible = false
		mainMenu()
	elseif state == "menu" then
		mainMenu()
	end
end)

-- dev hook: set DebugCutscene to a cutscene id to play it in place (framing / line checks)
script:GetAttributeChangedSignal("DebugCutscene"):Connect(function()
	local id = script:GetAttribute("DebugCutscene")
	if not Dev.on or type(id) ~= "string" or not Story.Cutscenes[id] then
		return
	end
	script:SetAttribute("DebugCutscene", nil)
	if state == "paused" then
		return
	end
	task.spawn(function()
		freeze(true, false)
		playCutscene(id)
		freeze(false)
		state = "playing"
	end)
end)

------------------------------------------------------------------------------ build screen + level select (devs)
-- one vertical list of rows on black: { title, sub? } each; returns the picked index. Up/down (W/S, D-pad) moves,
-- Enter / Space / A picks, the mouse hovers and clicks. thumbs (optional): a framed chapter picture on the left that
-- follows the highlighted row.
function Dev.pick(header: string, tag: string, rows: { { any } }, footer: string, thumbs: { [number]: string }?): number
	local root = make("CanvasGroup", { Name = "DevPicker", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, GroupTransparency = 1, ZIndex = 300 }, gui)
	local hasThumb = thumbs ~= nil
	local listX = if hasThumb then 0.53 else 0.5
	label({ Name = "Tag", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.fromScale(0.5, 0.17), Size = UDim2.fromScale(0.6, 0.03), FontFace = SANS, TextScaled = true, Text = string.gsub(tag, "(.)", "%1 "), TextColor3 = GOLD, ZIndex = 301 }, root)
	label({ Name = "Header", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.fromScale(0.5, 0.21), Size = UDim2.fromScale(0.6, 0.065), FontFace = K.TITLE_UI, TextScaled = true, Text = header, TextColor3 = WHITE, ZIndex = 301 }, root)
	make("Frame", { Name = "Rule", AnchorPoint = Vector2.new(0.5, 0), Position = UDim2.fromScale(0.5, 0.295), Size = UDim2.new(0.5, 0, 0, 1), BackgroundColor3 = GOLD, BackgroundTransparency = 0.5, BorderSizePixel = 0, ZIndex = 301 }, root)
	local list = make("Frame", { Name = "List", AnchorPoint = Vector2.new(if hasThumb then 0 else 0.5, 0), Position = UDim2.fromScale(if hasThumb then listX else 0.5, 0.34), Size = UDim2.fromScale(if hasThumb then 0.34 else 0.44, 0.5), BackgroundTransparency = 1, ZIndex = 301 }, root)
	make("UIListLayout", { Padding = UDim.new(0.012, 0), SortOrder = Enum.SortOrder.LayoutOrder }, list)
	local photo: ImageLabel? = nil
	if thumbs then
		local frame = make("Frame", { Name = "Thumb", AnchorPoint = Vector2.new(1, 0), Position = UDim2.fromScale(0.49, 0.345), Size = UDim2.fromScale(0.26, 0.26), BackgroundTransparency = 1, ZIndex = 301 }, root)
		make("UIAspectRatioConstraint", { AspectRatio = 1024 / 630 }, frame)
		photo = make("ImageLabel", { Name = "Photo", Position = UDim2.fromScale(0.054, 0.09), Size = UDim2.fromScale(0.892, 0.82), BackgroundColor3 = Color3.new(0, 0, 0), ScaleType = Enum.ScaleType.Crop, ZIndex = 302 }, frame)
		make("ImageLabel", { Name = "Frame", Size = UDim2.fromScale(1, 1), BackgroundTransparency = 1, Image = K.THUMB_FRAME_IMAGE, ZIndex = 303 }, frame)
	end
	label({ Name = "Footer", AnchorPoint = Vector2.new(0.5, 1), Position = UDim2.fromScale(0.5, 0.92), Size = UDim2.fromScale(0.7, 0.026), FontFace = SANS_LIGHT, TextScaled = true, Text = footer, TextColor3 = DIM, ZIndex = 301 }, root)

	local sel, chosen = 1, nil :: number?
	local items = {}
	local rowH = if #rows > 3 then 0.12 else 0.3
	for i, r in rows do
		local b = make("TextButton", { Name = "Row" .. i, LayoutOrder = i, Size = UDim2.new(1, 0, rowH, 0), BackgroundTransparency = 1, AutoButtonColor = false, Text = "", ZIndex = 302 }, list)
		local bar = make("Frame", { Name = "Bar", Position = UDim2.fromScale(0, 0.12), Size = UDim2.new(0, 3, if r[2] then 0.76 else 0.76, 0), BackgroundColor3 = GOLD, BorderSizePixel = 0, ZIndex = 303 }, b)
		local t = label({ Name = "Title", Position = UDim2.new(0, 16, 0, 0), Size = UDim2.new(1, -16, if r[2] then 0.5 else 1, 0), FontFace = K.TITLE_UI, TextScaled = true, TextXAlignment = Enum.TextXAlignment.Left, Text = r[1], ZIndex = 303 }, b)
		make("UITextSizeConstraint", { MaxTextSize = 34 }, t)
		local d: TextLabel? = nil
		if r[2] then
			d = label({ Name = "Sub", Position = UDim2.new(0, 16, 0.52, 0), Size = UDim2.new(1, -16, 0.4, 0), FontFace = SANS_LIGHT, TextScaled = true, TextWrapped = true, TextXAlignment = Enum.TextXAlignment.Left, TextYAlignment = Enum.TextYAlignment.Top, Text = r[2], ZIndex = 303 }, b)
			make("UITextSizeConstraint", { MaxTextSize = 17 }, d :: TextLabel)
		end
		items[i] = { b = b, bar = bar, t = t, d = d }
		b.MouseEnter:Connect(function() sel = i end)
		b.Activated:Connect(function() chosen = i end)
	end
	local function paint()
		for i, it in items do
			local on = i == sel
			it.bar.Visible = on
			it.t.TextColor3 = if on then WHITE else DIM
			if it.d then it.d.TextColor3 = if on then Color3.fromRGB(200, 194, 182) else Color3.fromRGB(110, 106, 98) end
		end
		if photo and thumbs then
			photo.Image = thumbs[sel] or ""
		end
	end
	local conn = UserInputService.InputBegan:Connect(function(input, processed)
		local k = input.KeyCode
		if k == Enum.KeyCode.Up or k == Enum.KeyCode.W or k == Enum.KeyCode.DPadUp then
			sel = math.max(1, sel - 1)
		elseif k == Enum.KeyCode.Down or k == Enum.KeyCode.S or k == Enum.KeyCode.DPadDown then
			sel = math.min(#rows, sel + 1)
		elseif k == Enum.KeyCode.Return or k == Enum.KeyCode.KeypadEnter or k == Enum.KeyCode.Space or k == Enum.KeyCode.ButtonA then
			chosen = sel
		end
	end)
	tween(root, 0.45, { GroupTransparency = 0 }, Enum.EasingStyle.Sine)
	while not chosen do
		paint()
		RunService.RenderStepped:Wait()
	end
	conn:Disconnect()
	sel = chosen :: number
	paint()
	tween(root, 0.3, { GroupTransparency = 1 }, Enum.EasingStyle.Sine)
	task.wait(0.3)
	root:Destroy()
	return chosen :: number
end

-- the build screen: REGULAR or DEV BUILD
function Dev.buildScreen(): string
	state = "build"
	freeze(true, true)
	black.BackgroundTransparency = 0
	local i = Dev.pick("Select Build", "BLOXCHARTED", {
		{ "Regular", "The game as players get it - every dev tool is off for this session." },
		{ "Dev Build", "Dev panel, readouts and debug drawing on. Skips the intro and title: pick a chapter and it starts at its opening cutscene." },
	}, "W / S  or  ↑ / ↓  to choose     ·     ENTER  to confirm", nil)
	return if i == 2 then "Dev" else "Regular"
end

-- Dev builds: every chapter (locked or not), each starts at its opening cutscene
function Dev.levelSelect()
	state = "levels"
	titleLoop += 1
	title.Visible = false
	freeze(true, true)
	playTitleMusic(false)
	black.BackgroundTransparency = 0
	local rows, nums = {}, {}
	local n = 1
	while Story.chapter(n) do
		local ch = Story.chapter(n) :: any
		table.insert(rows, { string.format("%d   %s", n, tostring(ch.Title)) })
		table.insert(nums, n)
		n += 1
	end
	local thumbs = {}
	for i, num in nums do thumbs[i] = CHAPTER_THUMBS[num] end
	local i = Dev.pick("Level Select", "DEV BUILD", rows, "ENTER  starts the chapter at its opening cutscene", thumbs)
	state = "starting"
	ev:FireServer("DevChapter", nums[i])
end

toFront = function()
	if Dev.on then Dev.levelSelect() else showTitle() end
end

if not lp.Character then lp.CharacterAdded:Wait() end
task.wait(0.5)
ev:FireServer("Hello")
local skipTitle = script:GetAttribute("SkipTitle") == true
ev:FireServer("BuildMode", if skipTitle then "Dev" elseif Dev.access.eligible(lp) then Dev.buildScreen() else "Regular")
-- the server has the final say ("Dev" only sticks for a dev)
local modeWait = os.clock()
while lp:GetAttribute(Dev.access.ModeAttr) == nil and os.clock() - modeWait < 10 do task.wait(0.05) end
Dev.on = Dev.access.isDev(lp)
if skipTitle then
	freeze(true, false)
	state = "menu"
	start("NewGame")
elseif Dev.on then
	Dev.levelSelect()
else
	bootSequence()
end