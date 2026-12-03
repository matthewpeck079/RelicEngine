--!strict
-- ANIMATION KIT v2: dense, keyframed R15 poses re-authored from Uncharted 1's motion beats.
-- Every clip lists the pose at each story beat (anticipation, contact, follow-through, settle) and the sampler
-- smoothsteps between them, so the rig reads like a hand-keyed Blender action instead of a procedural sine.
-- Joints cover the full R15 chain including wrists, and each clip names the U1 beat it reinterprets.
local K = {}

type Pose = { [string]: { number } }
type Key = { t: number, pose: Pose }
type Clip = { Length: number, Loop: boolean, Keys: { Key } }
local function key(t: number, pose: Pose): Key return { t = t, pose = pose } end

K.JointNames = {
	"Root", "Waist", "Neck",
	"RightShoulder", "LeftShoulder", "RightElbow", "LeftElbow", "RightWrist", "LeftWrist",
	"RightHip", "LeftHip", "RightKnee", "LeftKnee", "RightAnkle", "LeftAnkle",
}

-- loop anchors (reused as the final key so a loop never pops)
local idle0 = { Root = {0,0,0}, Waist = {0,0,0}, Neck = {0,0,0}, RightShoulder = {0,0,6}, LeftShoulder = {0,0,-6}, RightElbow = {0,0,-8}, LeftElbow = {0,0,8}, RightWrist = {0,0,4}, LeftWrist = {0,0,-4}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {2,0,0}, LeftKnee = {2,0,0}, RightAnkle = {0,0,0}, LeftAnkle = {0,0,0} }
local walk0 = { Root = {0,-0.15,0}, Waist = {2,-6,0}, Neck = {-1,6,0}, RightHip = {-28,0,-2}, RightKnee = {6,0,0}, RightAnkle = {12,0,0}, LeftHip = {24,0,2}, LeftKnee = {18,0,0}, LeftAnkle = {-8,0,0}, RightShoulder = {20,0,8}, RightElbow = {0,0,-22}, RightWrist = {0,0,-6}, LeftShoulder = {-20,0,-8}, LeftElbow = {0,0,22}, LeftWrist = {0,0,6} }
local run0 = { Root = {0,-0.2,0}, Waist = {10,-8,0}, Neck = {-6,6,0}, RightHip = {-42,0,-2}, RightKnee = {18,0,0}, RightAnkle = {14,0,0}, LeftHip = {32,0,2}, LeftKnee = {46,0,0}, LeftAnkle = {-12,0,0}, RightShoulder = {38,0,10}, RightElbow = {0,0,-82}, RightWrist = {0,0,-14}, LeftShoulder = {-38,0,-10}, LeftElbow = {0,0,82}, LeftWrist = {0,0,14} }
local aim0 = { Waist = {-2,12,0}, Neck = {0,8,0}, RightShoulder = {-72,0,18}, RightElbow = {0,0,-8}, RightWrist = {0,0,-4}, LeftShoulder = {-64,0,-28}, LeftElbow = {0,0,-58}, LeftWrist = {0,0,10}, RightHip = {0,0,-3}, LeftHip = {0,0,3}, RightKnee = {3,0,0}, LeftKnee = {3,0,0} }
local cover0 = { Waist = {24,0,0}, Neck = {-18,0,0}, RightShoulder = {-46,0,12}, LeftShoulder = {-40,0,-16}, RightElbow = {0,0,-58}, LeftElbow = {0,0,-64}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-54,0,-3}, LeftHip = {-54,0,3}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-30,0,0} }
local hang0 = { Waist = {-2,0,0}, RightShoulder = {-156,0,14}, RightElbow = {0,0,-12}, RightWrist = {0,0,-8}, LeftShoulder = {-156,0,-14}, LeftElbow = {0,0,12}, LeftWrist = {0,0,8}, RightHip = {-14,0,-4}, LeftHip = {-8,0,4}, RightKnee = {22,0,0}, LeftKnee = {14,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {-6,0,0} }
local shimmy0 = { Waist = {-1,3,0}, RightShoulder = {-158,0,14}, RightElbow = {0,0,-10}, RightWrist = {0,0,-6}, LeftShoulder = {-152,0,-14}, LeftElbow = {0,0,18}, LeftWrist = {0,0,6}, RightHip = {-12,0,-4}, LeftHip = {-6,0,4}, RightKnee = {18,0,0}, LeftKnee = {10,0,0} }
local push0 = { Waist = {18,0,0}, Neck = {-10,0,0}, RightShoulder = {-84,0,14}, RightElbow = {0,0,-18}, RightWrist = {0,0,-8}, LeftShoulder = {-84,0,-14}, LeftElbow = {0,0,18}, LeftWrist = {0,0,8}, RightHip = {-20,0,-2}, LeftHip = {-12,0,2}, RightKnee = {38,0,0}, LeftKnee = {26,0,0}, RightAnkle = {-12,0,0}, LeftAnkle = {-8,0,0} }
local swim0 = { Root = {18,0,0}, Waist = {12,0,0}, Neck = {-22,0,0}, RightShoulder = {-150,0,16}, RightElbow = {0,0,-24}, RightWrist = {0,0,-10}, LeftShoulder = {-60,0,-16}, LeftElbow = {0,0,-40}, LeftWrist = {0,0,10}, RightHip = {-8,0,-3}, LeftHip = {4,0,3}, RightKnee = {14,0,0}, LeftKnee = {6,0,0}, RightAnkle = {8,0,0}, LeftAnkle = {-8,0,0} }
local row0 = { Root = {0,-0.55,0}, Waist = {32,0,0}, Neck = {-16,0,0}, RightShoulder = {-62,0,16}, RightElbow = {0,0,-70}, RightWrist = {0,0,-12}, LeftShoulder = {-58,0,-16}, LeftElbow = {0,0,-64}, LeftWrist = {0,0,12}, RightHip = {-74,0,-4}, LeftHip = {-74,0,4}, RightKnee = {88,0,0}, LeftKnee = {88,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }

K.Clips = {
	Idle = {
		Length = 4.2, Loop = true,
		Keys = {
			key(0.0, idle0),
			key(0.7, { Root = {0,0.12,0}, Waist = {-1.0,1.2,0}, Neck = {1.2,-2.4,0}, RightShoulder = {1.5,0,7}, LeftShoulder = {-1.5,0,-7}, RightElbow = {0,0,-10}, LeftElbow = {0,0,10}, RightWrist = {2,0,5}, LeftWrist = {-2,0,-5}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {3,0,0}, LeftKnee = {1.5,0,0}, RightAnkle = {1,0,0}, LeftAnkle = {0,0,0} }),
			key(1.4, { Root = {0,0.06,0.25}, Waist = {0.6,-2.2,0.4}, Neck = {0.4,3.6,0}, RightShoulder = {-1.0,0,5.5}, LeftShoulder = {1.0,0,-5.5}, RightElbow = {0,0,-8}, LeftElbow = {0,0,8}, RightWrist = {0,0,3}, LeftWrist = {0,0,-3}, RightHip = {0,0,-1.5}, LeftHip = {0.6,0,2}, RightKnee = {1.5,0,0}, LeftKnee = {3.2,0,0}, RightAnkle = {0,0,0}, LeftAnkle = {1.2,0,0} }),
			key(2.1, { Root = {0,-0.02,0}, Waist = {1.2,-0.4,0}, Neck = {0.8,-1.0,0}, RightShoulder = {0.4,0,6.2}, LeftShoulder = {-0.4,0,-6.2}, RightElbow = {0,0,-9}, LeftElbow = {0,0,9}, RightWrist = {0,0,4}, LeftWrist = {0,0,-4}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {2.2,0,0}, LeftKnee = {2.2,0,0}, RightAnkle = {0,0,0}, LeftAnkle = {0,0,0} }),
			key(2.9, { Root = {0,0.1,-0.15}, Waist = {-0.4,-1.0,-0.3}, Neck = {-1.8,11,0}, RightShoulder = {1.2,0,6.5}, LeftShoulder = {-1.2,0,-6.5}, RightElbow = {0,0,-9}, LeftElbow = {0,0,9}, RightWrist = {1.5,0,4.5}, LeftWrist = {-1.5,0,-4.5}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {2,0,0}, LeftKnee = {2.5,0,0}, RightAnkle = {0,0,0}, LeftAnkle = {0.6,0,0} }),
			key(3.5, { Root = {0,0.04,0.1}, Waist = {0.2,1.4,0.2}, Neck = {-0.6,4,0}, RightShoulder = {0.6,0,6}, LeftShoulder = {-0.6,0,-6}, RightElbow = {0,0,-8}, LeftElbow = {0,0,8}, RightWrist = {0.5,0,4}, LeftWrist = {-0.5,0,-4}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {2,0,0}, LeftKnee = {2,0,0}, RightAnkle = {0,0,0}, LeftAnkle = {0,0,0} }),
			key(4.2, idle0),
		},
	},
	IdleCombat = {
		Length = 2.4, Loop = true,
		Keys = {
			key(0.0, { Root = {0,-0.12,0}, Waist = {7,9,0}, Neck = {-4,-4,0}, RightShoulder = {-58,0,16}, RightElbow = {0,0,-52}, RightWrist = {0,0,-8}, LeftShoulder = {-54,0,-20}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10}, RightHip = {-12,0,-3}, LeftHip = {-8,0,3}, RightKnee = {22,0,0}, LeftKnee = {16,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {-6,0,0} }),
			key(0.8, { Root = {0,-0.1,0}, Waist = {7.5,7,0}, Neck = {-4.5,-2,0}, RightShoulder = {-59,0,16}, RightElbow = {0,0,-53}, RightWrist = {0,0,-9}, LeftShoulder = {-55,0,-20}, LeftElbow = {0,0,-69}, LeftWrist = {0,0,11}, RightHip = {-11,0,-3}, LeftHip = {-9,0,3}, RightKnee = {23,0,0}, LeftKnee = {15,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {-6,0,0} }),
			key(1.6, { Root = {0,-0.14,0}, Waist = {8,10,0}, Neck = {-3,-6,0}, RightShoulder = {-57,0,16}, RightElbow = {0,0,-51}, RightWrist = {0,0,-7}, LeftShoulder = {-53,0,-20}, LeftElbow = {0,0,-71}, LeftWrist = {0,0,9}, RightHip = {-13,0,-3}, LeftHip = {-7,0,3}, RightKnee = {21,0,0}, LeftKnee = {17,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {-6,0,0} }),
			key(2.4, { Root = {0,-0.12,0}, Waist = {7,9,0}, Neck = {-4,-4,0}, RightShoulder = {-58,0,16}, RightElbow = {0,0,-52}, RightWrist = {0,0,-8}, LeftShoulder = {-54,0,-20}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10}, RightHip = {-12,0,-3}, LeftHip = {-8,0,3}, RightKnee = {22,0,0}, LeftKnee = {16,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {-6,0,0} }),
		},
	},
	Walk = {
		Length = 1.05, Loop = true,
		Keys = {
			key(0.0, walk0),
			key(0.13, { Root = {0,-0.3,0}, Waist = {2.5,-3,0}, RightHip = {-14,0,-2}, RightKnee = {16,0,0}, RightAnkle = {4,0,0}, LeftHip = {10,0,2}, LeftKnee = {42,0,0}, LeftAnkle = {-14,0,0}, RightShoulder = {12,0,8}, RightElbow = {0,0,-18}, RightWrist = {0,0,-4}, LeftShoulder = {-12,0,-8}, LeftElbow = {0,0,18}, LeftWrist = {0,0,4} }),
			key(0.26, { Root = {0,-0.05,0}, Waist = {2,0,0}, RightHip = {0,0,-2}, RightKnee = {4,0,0}, RightAnkle = {-4,0,0}, LeftHip = {-4,0,2}, LeftKnee = {58,0,0}, LeftAnkle = {-18,0,0}, RightShoulder = {0,0,8}, RightElbow = {0,0,-14}, RightWrist = {0,0,-2}, LeftShoulder = {0,0,-8}, LeftElbow = {0,0,14}, LeftWrist = {0,0,2} }),
			key(0.39, { Root = {0,0.05,0}, Waist = {2,3,0}, RightHip = {16,0,-2}, RightKnee = {10,0,0}, RightAnkle = {-10,0,0}, LeftHip = {-22,0,2}, LeftKnee = {22,0,0}, LeftAnkle = {-2,0,0}, RightShoulder = {-12,0,8}, RightElbow = {0,0,-16}, RightWrist = {0,0,2}, LeftShoulder = {12,0,-8}, LeftElbow = {0,0,16}, LeftWrist = {0,0,-2} }),
			key(0.525, { Root = {0,-0.15,0}, Waist = {2,6,0}, Neck = {-1,-6,0}, RightHip = {24,0,-2}, RightKnee = {18,0,0}, RightAnkle = {-8,0,0}, LeftHip = {-28,0,2}, LeftKnee = {6,0,0}, LeftAnkle = {12,0,0}, RightShoulder = {-20,0,8}, RightElbow = {0,0,-22}, RightWrist = {0,0,6}, LeftShoulder = {20,0,-8}, LeftElbow = {0,0,22}, LeftWrist = {0,0,-6} }),
			key(0.655, { Root = {0,-0.3,0}, Waist = {2.5,3,0}, RightHip = {10,0,-2}, RightKnee = {42,0,0}, RightAnkle = {-14,0,0}, LeftHip = {-14,0,2}, LeftKnee = {16,0,0}, LeftAnkle = {4,0,0}, RightShoulder = {-12,0,8}, RightElbow = {0,0,-18}, RightWrist = {0,0,4}, LeftShoulder = {12,0,-8}, LeftElbow = {0,0,18}, LeftWrist = {0,0,-4} }),
			key(0.79, { Root = {0,-0.05,0}, Waist = {2,0,0}, RightHip = {-4,0,-2}, RightKnee = {58,0,0}, RightAnkle = {-18,0,0}, LeftHip = {0,0,2}, LeftKnee = {4,0,0}, LeftAnkle = {-4,0,0}, RightShoulder = {0,0,8}, RightElbow = {0,0,-14}, RightWrist = {0,0,-2}, LeftShoulder = {0,0,-8}, LeftElbow = {0,0,14}, LeftWrist = {0,0,2} }),
			key(0.92, { Root = {0,0.05,0}, Waist = {2,-3,0}, RightHip = {-22,0,-2}, RightKnee = {22,0,0}, RightAnkle = {-2,0,0}, LeftHip = {16,0,2}, LeftKnee = {10,0,0}, LeftAnkle = {-10,0,0}, RightShoulder = {12,0,8}, RightElbow = {0,0,-16}, RightWrist = {0,0,-2}, LeftShoulder = {-12,0,-8}, LeftElbow = {0,0,16}, LeftWrist = {0,0,2} }),
			key(1.05, walk0),
		},
	},
	Run = {
		Length = 0.72, Loop = true,
		Keys = {
			key(0.0, run0),
			key(0.09, { Root = {0,-0.35,0}, Waist = {11,-4,0}, RightHip = {-24,0,-2}, RightKnee = {30,0,0}, RightAnkle = {6,0,0}, LeftHip = {16,0,2}, LeftKnee = {70,0,0}, LeftAnkle = {-18,0,0}, RightShoulder = {22,0,10}, RightElbow = {0,0,-80}, RightWrist = {0,0,-12}, LeftShoulder = {-22,0,-10}, LeftElbow = {0,0,80}, LeftWrist = {0,0,12} }),
			key(0.18, { Root = {0,0.1,0}, Waist = {10,0,0}, RightHip = {0,0,-2}, RightKnee = {8,0,0}, RightAnkle = {-6,0,0}, LeftHip = {-6,0,2}, LeftKnee = {96,0,0}, LeftAnkle = {-22,0,0}, RightShoulder = {0,0,10}, RightElbow = {0,0,-76}, RightWrist = {0,0,-10}, LeftShoulder = {0,0,-10}, LeftElbow = {0,0,76}, LeftWrist = {0,0,10} }),
			key(0.27, { Root = {0,0.05,0}, Waist = {10,4,0}, RightHip = {24,0,-2}, RightKnee = {26,0,0}, RightAnkle = {-10,0,0}, LeftHip = {-32,0,2}, LeftKnee = {52,0,0}, LeftAnkle = {-8,0,0}, RightShoulder = {-24,0,10}, RightElbow = {0,0,-80}, RightWrist = {0,0,4}, LeftShoulder = {24,0,-10}, LeftElbow = {0,0,80}, LeftWrist = {0,0,-4} }),
			key(0.36, { Root = {0,-0.2,0}, Waist = {10,8,0}, Neck = {-6,-6,0}, RightHip = {32,0,-2}, RightKnee = {46,0,0}, RightAnkle = {-12,0,0}, LeftHip = {-42,0,2}, LeftKnee = {18,0,0}, LeftAnkle = {14,0,0}, RightShoulder = {-38,0,10}, RightElbow = {0,0,-82}, RightWrist = {0,0,14}, LeftShoulder = {38,0,-10}, LeftElbow = {0,0,82}, LeftWrist = {0,0,-14} }),
			key(0.45, { Root = {0,-0.35,0}, Waist = {11,4,0}, RightHip = {16,0,-2}, RightKnee = {70,0,0}, RightAnkle = {-18,0,0}, LeftHip = {-24,0,2}, LeftKnee = {30,0,0}, LeftAnkle = {6,0,0}, RightShoulder = {-22,0,10}, RightElbow = {0,0,-80}, RightWrist = {0,0,12}, LeftShoulder = {22,0,-10}, LeftElbow = {0,0,80}, LeftWrist = {0,0,-12} }),
			key(0.54, { Root = {0,0.1,0}, Waist = {10,0,0}, RightHip = {-6,0,-2}, RightKnee = {96,0,0}, RightAnkle = {-22,0,0}, LeftHip = {0,0,2}, LeftKnee = {8,0,0}, LeftAnkle = {-6,0,0}, RightShoulder = {0,0,10}, RightElbow = {0,0,-76}, RightWrist = {0,0,-10}, LeftShoulder = {0,0,-10}, LeftElbow = {0,0,76}, LeftWrist = {0,0,10} }),
			key(0.63, { Root = {0,0.05,0}, Waist = {10,-4,0}, RightHip = {-32,0,-2}, RightKnee = {52,0,0}, RightAnkle = {-8,0,0}, LeftHip = {24,0,2}, LeftKnee = {26,0,0}, LeftAnkle = {-10,0,0}, RightShoulder = {24,0,10}, RightElbow = {0,0,-80}, RightWrist = {0,0,-4}, LeftShoulder = {-24,0,-10}, LeftElbow = {0,0,80}, LeftWrist = {0,0,4} }),
			key(0.72, run0),
		},
	},
	Jump = {
		Length = 1.0, Loop = false,
		Keys = {
			key(0.0, { Root = {0,-0.5,0}, Waist = {16,0,0}, RightHip = {-32,0,-2}, LeftHip = {-32,0,2}, RightKnee = {64,0,0}, LeftKnee = {64,0,0}, RightAnkle = {-26,0,0}, LeftAnkle = {-26,0,0}, RightShoulder = {-24,0,8}, LeftShoulder = {-24,0,-8}, RightElbow = {0,0,-30}, LeftElbow = {0,0,30}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8} }),
			key(0.12, { Root = {0,-0.62,0}, Waist = {22,0,0}, RightHip = {-44,0,-2}, LeftHip = {-44,0,2}, RightKnee = {82,0,0}, LeftKnee = {82,0,0}, RightAnkle = {-32,0,0}, LeftAnkle = {-32,0,0}, RightShoulder = {-38,0,8}, LeftShoulder = {-38,0,-8}, RightElbow = {0,0,-42}, LeftElbow = {0,0,42}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12} }),
			key(0.22, { Root = {0,0.42,0}, Waist = {5,0,0}, RightHip = {8,0,-2}, LeftHip = {8,0,2}, RightKnee = {4,0,0}, LeftKnee = {4,0,0}, RightAnkle = {12,0,0}, LeftAnkle = {12,0,0}, RightShoulder = {44,0,12}, LeftShoulder = {44,0,-12}, RightElbow = {0,0,-18}, LeftElbow = {0,0,18}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4} }),
			key(0.42, { Root = {0,0.62,0}, Waist = {11,0,0}, RightHip = {-46,0,-3}, LeftHip = {-30,0,3}, RightKnee = {84,0,0}, LeftKnee = {58,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-14,0,0}, RightShoulder = {20,0,16}, LeftShoulder = {20,0,-16}, RightElbow = {0,0,-60}, LeftElbow = {0,0,60}, RightWrist = {0,0,-16}, LeftWrist = {0,0,16} }),
			key(0.58, { Root = {0,0.35,0}, Waist = {0,0,0}, RightHip = {-22,0,-2}, LeftHip = {-22,0,2}, RightKnee = {34,0,0}, LeftKnee = {34,0,0}, RightAnkle = {-10,0,0}, LeftAnkle = {-10,0,0}, RightShoulder = {32,0,14}, LeftShoulder = {32,0,-14}, RightElbow = {0,0,-36}, LeftElbow = {0,0,36}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10} }),
			key(0.78, { Root = {0,-0.18,0}, Waist = {8,0,0}, RightHip = {-24,0,-2}, LeftHip = {-24,0,2}, RightKnee = {42,0,0}, LeftKnee = {42,0,0}, RightAnkle = {-14,0,0}, LeftAnkle = {-14,0,0}, RightShoulder = {8,0,10}, LeftShoulder = {8,0,-10}, RightElbow = {0,0,-24}, LeftElbow = {0,0,24}, RightWrist = {0,0,-6}, LeftWrist = {0,0,6} }),
			key(0.9, { Root = {0,-0.44,0}, Waist = {19,0,0}, RightHip = {-38,0,-2}, LeftHip = {-38,0,2}, RightKnee = {74,0,0}, LeftKnee = {74,0,0}, RightAnkle = {-28,0,0}, LeftAnkle = {-28,0,0}, RightShoulder = {-28,0,8}, LeftShoulder = {-28,0,-8}, RightElbow = {0,0,-40}, LeftElbow = {0,0,40}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10} }),
			key(1.0, { Root = {0,0,0}, Waist = {2,0,0}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {4,0,0}, LeftKnee = {4,0,0}, RightAnkle = {0,0,0}, LeftAnkle = {0,0,0}, RightShoulder = {0,0,6}, LeftShoulder = {0,0,-6}, RightElbow = {0,0,-8}, LeftElbow = {0,0,8}, RightWrist = {0,0,4}, LeftWrist = {0,0,-4} }),
		},
	},
	Fall = {
		Length = 0.9, Loop = true,
		Keys = {
			key(0.0, { Root = {0,0.1,0}, Waist = {-6,0,0}, Neck = {-8,0,0}, RightShoulder = {-118,0,22}, LeftShoulder = {-118,0,-22}, RightElbow = {0,0,-28}, LeftElbow = {0,0,28}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-18,0,-3}, LeftHip = {-10,0,3}, RightKnee = {34,0,0}, LeftKnee = {20,0,0}, RightAnkle = {-6,0,0}, LeftAnkle = {2,0,0} }),
			key(0.3, { Root = {0,0.15,0}, Waist = {-4,0,0}, Neck = {-6,0,0}, RightShoulder = {-132,0,26}, LeftShoulder = {-104,0,-18}, RightElbow = {0,0,-20}, LeftElbow = {0,0,36}, RightWrist = {0,0,-6}, LeftWrist = {0,0,16}, RightHip = {-8,0,-3}, LeftHip = {-22,0,3}, RightKnee = {18,0,0}, LeftKnee = {38,0,0}, RightAnkle = {2,0,0}, LeftAnkle = {-8,0,0} }),
			key(0.6, { Root = {0,0.08,0}, Waist = {-7,0,0}, Neck = {-9,0,0}, RightShoulder = {-104,0,18}, LeftShoulder = {-132,0,-26}, RightElbow = {0,0,-36}, LeftElbow = {0,0,20}, RightWrist = {0,0,-16}, LeftWrist = {0,0,6}, RightHip = {-22,0,-3}, LeftHip = {-8,0,3}, RightKnee = {38,0,0}, LeftKnee = {18,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {2,0,0} }),
			key(0.9, { Root = {0,0.1,0}, Waist = {-6,0,0}, Neck = {-8,0,0}, RightShoulder = {-118,0,22}, LeftShoulder = {-118,0,-22}, RightElbow = {0,0,-28}, LeftElbow = {0,0,28}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-18,0,-3}, LeftHip = {-10,0,3}, RightKnee = {34,0,0}, LeftKnee = {20,0,0}, RightAnkle = {-6,0,0}, LeftAnkle = {2,0,0} }),
		},
	},
	Land = {
		Length = 0.55, Loop = false,
		Keys = {
			key(0.0, { Root = {0,-0.62,0}, Waist = {22,0,0}, Neck = {-14,0,0}, RightHip = {-56,0,-3}, LeftHip = {-42,0,3}, RightKnee = {96,0,0}, LeftKnee = {78,0,0}, RightAnkle = {-34,0,0}, LeftAnkle = {-28,0,0}, RightShoulder = {-36,0,14}, LeftShoulder = {-36,0,-14}, RightElbow = {0,0,-52}, LeftElbow = {0,0,52}, RightWrist = {0,0,-14}, LeftWrist = {0,0,14} }),
			key(0.12, { Root = {0,-0.7,0}, Waist = {26,0,0}, Neck = {-16,0,0}, RightHip = {-62,0,-3}, LeftHip = {-48,0,3}, RightKnee = {104,0,0}, LeftKnee = {86,0,0}, RightAnkle = {-38,0,0}, LeftAnkle = {-32,0,0}, RightShoulder = {-20,0,18}, LeftShoulder = {-20,0,-18}, RightElbow = {0,0,-66}, LeftElbow = {0,0,66}, RightWrist = {0,0,-18}, LeftWrist = {0,0,18} }),
			key(0.28, { Root = {0,-0.32,0}, Waist = {12,0,0}, RightHip = {-30,0,-2}, LeftHip = {-24,0,2}, RightKnee = {52,0,0}, LeftKnee = {42,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-14,0,0}, RightShoulder = {-8,0,10}, LeftShoulder = {-8,0,-10}, RightElbow = {0,0,-26}, LeftElbow = {0,0,26}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8} }),
			key(0.42, { Root = {0,-0.1,0}, Waist = {4,0,0}, RightHip = {-8,0,-2}, LeftHip = {-6,0,2}, RightKnee = {16,0,0}, LeftKnee = {12,0,0}, RightAnkle = {-4,0,0}, LeftAnkle = {-2,0,0}, RightShoulder = {0,0,7}, LeftShoulder = {0,0,-7}, RightElbow = {0,0,-10}, LeftElbow = {0,0,10}, RightWrist = {0,0,2}, LeftWrist = {0,0,-2} }),
			key(0.55, idle0),
		},
	},
	Aim = {
		Length = 2.0, Loop = true,
		Keys = {
			key(0.0, aim0),
			key(0.5, { Waist = {-1.6,11.2,0}, Neck = {0.4,7.2,0}, RightShoulder = {-71,0,18}, RightElbow = {0,0,-9}, RightWrist = {0,0,-3}, LeftShoulder = {-63,0,-28}, LeftElbow = {0,0,-57}, LeftWrist = {0,0,9}, RightHip = {0,0,-3}, LeftHip = {0,0,3}, RightKnee = {3.5,0,0}, LeftKnee = {2.5,0,0} }),
			key(1.1, { Waist = {-2.4,12.8,0}, Neck = {-0.4,8.8,0}, RightShoulder = {-73,0,18}, RightElbow = {0,0,-7}, RightWrist = {0,0,-5}, LeftShoulder = {-65,0,-28}, LeftElbow = {0,0,-59}, LeftWrist = {0,0,11}, RightHip = {0,0,-3}, LeftHip = {0,0,3}, RightKnee = {2.5,0,0}, LeftKnee = {3.5,0,0} }),
			key(1.55, { Waist = {-1.8,11.6,0}, Neck = {0.2,7.6,0}, RightShoulder = {-71.5,0,18}, RightElbow = {0,0,-8.5}, RightWrist = {0,0,-3.5}, LeftShoulder = {-63.5,0,-28}, LeftElbow = {0,0,-57.5}, LeftWrist = {0,0,9.5}, RightHip = {0,0,-3}, LeftHip = {0,0,3}, RightKnee = {3,0,0}, LeftKnee = {3,0,0} }),
			key(2.0, aim0),
		},
	},
	Fire = {
		Length = 0.42, Loop = false,
		Keys = {
			key(0.0, aim0),
			key(0.03, { Waist = {-6,12,0}, Neck = {-3,8,0}, RightShoulder = {-78,0,18}, RightElbow = {0,0,-16}, RightWrist = {0,0,-14}, LeftShoulder = {-68,0,-28}, LeftElbow = {0,0,-64}, LeftWrist = {0,0,14}, RightHip = {0,0,-3}, LeftHip = {0,0,3}, RightKnee = {5,0,0}, LeftKnee = {4,0,0} }),
			key(0.09, { Waist = {-3,13,0}, Neck = {-1,8,0}, RightShoulder = {-75,0,18}, RightElbow = {0,0,-12}, RightWrist = {0,0,-8}, LeftShoulder = {-66,0,-28}, LeftElbow = {0,0,-61}, LeftWrist = {0,0,12}, RightHip = {0,0,-3}, LeftHip = {0,0,3}, RightKnee = {4,0,0}, LeftKnee = {3.5,0,0} }),
			key(0.2, { Waist = {-1.4,12.2,0}, Neck = {0.4,8,0}, RightShoulder = {-71,0,18}, RightElbow = {0,0,-9}, RightWrist = {0,0,-5}, LeftShoulder = {-63.5,0,-28}, LeftElbow = {0,0,-58}, LeftWrist = {0,0,10.5}, RightHip = {0,0,-3}, LeftHip = {0,0,3}, RightKnee = {3,0,0}, LeftKnee = {3,0,0} }),
			key(0.42, aim0),
		},
	},
	Reload = {
		Length = 2.3, Loop = false,
		Keys = {
			key(0.0, { Waist = {0,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftShoulder = {-38,0,-22}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10} }),
			key(0.22, { Waist = {2,10,5}, RightShoulder = {-56,0,14}, RightElbow = {0,0,-34}, RightWrist = {0,0,-16}, LeftShoulder = {-46,0,-18}, LeftElbow = {0,0,-88}, LeftWrist = {0,0,22} }),
			key(0.45, { Waist = {3,12,9}, RightShoulder = {-54,0,14}, RightElbow = {0,0,-38}, RightWrist = {0,0,-24}, LeftShoulder = {-26,0,-30}, LeftElbow = {0,0,-46}, LeftWrist = {0,0,40} }),
			key(0.72, { Waist = {3,13,11}, RightShoulder = {-53,0,14}, RightElbow = {0,0,-40}, RightWrist = {0,0,-28}, LeftShoulder = {-22,0,-34}, LeftElbow = {0,0,-40}, LeftWrist = {0,0,46} }),
			key(0.98, { Waist = {3,12,9}, RightShoulder = {-54,0,14}, RightElbow = {0,0,-38}, RightWrist = {0,0,-22}, LeftShoulder = {-28,0,-30}, LeftElbow = {0,0,-48}, LeftWrist = {0,0,38} }),
			key(1.3, { Waist = {2,10,5}, RightShoulder = {-56,0,14}, RightElbow = {0,0,-34}, RightWrist = {0,0,-14}, LeftShoulder = {-44,0,-20}, LeftElbow = {0,0,-84}, LeftWrist = {0,0,20} }),
			key(1.75, { Waist = {1,8,2}, RightShoulder = {-60,0,14}, RightElbow = {0,0,-28}, RightWrist = {0,0,-6}, LeftShoulder = {-58,0,-26}, LeftElbow = {0,0,-66}, LeftWrist = {0,0,8} }),
			key(2.3, { Waist = {0,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftShoulder = {-38,0,-22}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10} }),
		},
	},
	Cover = {
		Length = 2.2, Loop = true,
		Keys = {
			key(0.0, cover0),
			key(0.55, { Waist = {25,0,1}, Neck = {-18,0,1}, RightShoulder = {-45,0,12}, LeftShoulder = {-39,0,-16}, RightElbow = {0,0,-59}, LeftElbow = {0,0,-63}, RightWrist = {1,0,-13}, LeftWrist = {-1,0,13}, RightHip = {-55,0,-3}, LeftHip = {-53,0,3}, RightKnee = {94,0,0}, LeftKnee = {90,0,0}, RightAnkle = {-31,0,0}, LeftAnkle = {-29,0,0} }),
			key(1.1, { Waist = {24.2,0,-0.6}, Neck = {-17.6,0,-0.6}, RightShoulder = {-46,0,12}, LeftShoulder = {-40,0,-16}, RightElbow = {0,0,-58}, LeftElbow = {0,0,-64}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-54,0,-3}, LeftHip = {-54,0,3}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-30,0,0} }),
			key(1.65, { Waist = {24.8,0,0.8}, Neck = {-18.4,0,0.8}, RightShoulder = {-45.5,0,12}, LeftShoulder = {-39.5,0,-16}, RightElbow = {0,0,-58.5}, LeftElbow = {0,0,-63.5}, RightWrist = {0.5,0,-12.5}, LeftWrist = {-0.5,0,12.5}, RightHip = {-55,0,-3}, LeftHip = {-53,0,3}, RightKnee = {93,0,0}, LeftKnee = {91,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-30,0,0} }),
			key(2.2, cover0),
		},
	},
	CoverBlindFire = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, cover0),
			key(0.16, { Waist = {22,-8,0}, Neck = {-16,6,0}, RightShoulder = {-52,0,16}, RightElbow = {0,0,-54}, RightWrist = {0,0,-10}, LeftShoulder = {-44,0,-18}, LeftElbow = {0,0,-66}, LeftWrist = {0,0,14}, RightHip = {-54,0,-3}, LeftHip = {-52,0,3}, RightKnee = {92,0,0}, LeftKnee = {90,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-29,0,0} }),
			key(0.32, { Waist = {18,-20,-3}, Neck = {-12,14,0}, RightShoulder = {-82,-12,26}, RightElbow = {0,0,-18}, RightWrist = {0,0,-16}, LeftShoulder = {-48,0,-16}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,14}, RightHip = {-54,0,-3}, LeftHip = {-50,0,3}, RightKnee = {92,0,0}, LeftKnee = {88,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-29,0,0} }),
			key(0.38, { Waist = {16,-21,-4}, Neck = {-11,14,0}, RightShoulder = {-88,-12,28}, RightElbow = {0,0,-14}, RightWrist = {0,0,-22}, LeftShoulder = {-48,0,-16}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,14}, RightHip = {-54,0,-3}, LeftHip = {-50,0,3}, RightKnee = {92,0,0}, LeftKnee = {88,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-29,0,0} }),
			key(0.55, { Waist = {20,-12,-1}, Neck = {-14,10,0}, RightShoulder = {-70,-4,20}, RightElbow = {0,0,-34}, RightWrist = {0,0,-14}, LeftShoulder = {-46,0,-17}, LeftElbow = {0,0,-68}, LeftWrist = {0,0,14}, RightHip = {-54,0,-3}, LeftHip = {-51,0,3}, RightKnee = {92,0,0}, LeftKnee = {89,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-29,0,0} }),
			key(0.9, cover0),
		},
	},
	Melee = {
		Length = 1.1, Loop = false,
		Keys = {
			key(0.0, { Waist = {0,12,0}, RightShoulder = {10,20,10}, RightElbow = {0,0,-50}, RightWrist = {0,0,-12}, LeftShoulder = {-10,-10,-8}, LeftElbow = {0,0,-60}, LeftWrist = {0,0,12}, RightHip = {-8,0,-2}, LeftHip = {-4,0,2}, RightKnee = {16,0,0}, LeftKnee = {8,0,0} }),
			key(0.12, { Waist = {-4,26,0}, Neck = {0,-8,0}, RightShoulder = {4,54,16}, RightElbow = {0,0,-26}, RightWrist = {0,0,-22}, LeftShoulder = {-24,-6,-12}, LeftElbow = {0,0,-72}, LeftWrist = {0,0,18}, RightHip = {-10,0,-2}, LeftHip = {-2,0,2}, RightKnee = {18,0,0} }),
			key(0.22, { Waist = {2,-28,-4}, Neck = {0,16,0}, RightShoulder = {-8,-66,8}, RightElbow = {0,0,-16}, RightWrist = {0,0,12}, LeftShoulder = {14,18,-14}, LeftElbow = {0,0,-40}, LeftWrist = {0,0,8}, RightHip = {-14,0,-2}, LeftHip = {-6,0,2}, RightKnee = {24,0,0} }),
			key(0.34, { Waist = {4,18,2}, Neck = {0,-6,0}, RightShoulder = {0,28,12}, RightElbow = {0,0,-70}, RightWrist = {0,0,-10}, LeftShoulder = {-18,-4,-10}, LeftElbow = {0,0,-54}, LeftWrist = {0,0,10}, RightHip = {-6,0,-2}, LeftHip = {-2,0,2}, RightKnee = {12,0,0} }),
			key(0.46, { Waist = {-2,-22,-3}, Neck = {0,12,0}, RightShoulder = {6,10,8}, RightElbow = {0,0,-46}, RightWrist = {0,0,-8}, LeftShoulder = {4,58,-20}, LeftElbow = {0,0,-30}, LeftWrist = {0,0,20}, RightHip = {-10,0,-2}, LeftHip = {-4,0,2}, LeftKnee = {20,0,0} }),
			key(0.58, { Waist = {2,24,4}, Neck = {0,-14,0}, RightShoulder = {-6,46,10}, RightElbow = {0,0,-64}, RightWrist = {0,0,-14}, LeftShoulder = {-12,4,-12}, LeftElbow = {0,0,-50}, LeftWrist = {0,0,10}, RightHip = {-12,0,-2}, LeftHip = {-4,0,2}, RightKnee = {22,0,0} }),
			key(0.72, { Waist = {6,-10,0}, Neck = {0,4,0}, RightShoulder = {-4,18,10}, RightElbow = {0,0,-38}, RightWrist = {0,0,-6}, LeftShoulder = {-8,-4,-9}, LeftElbow = {0,0,-44}, LeftWrist = {0,0,8}, RightHip = {-8,0,-2}, LeftHip = {-3,0,2}, RightKnee = {14,0,0} }),
			key(0.9, { Waist = {2,4,0}, RightShoulder = {0,6,7}, RightElbow = {0,0,-16}, RightWrist = {0,0,-2}, LeftShoulder = {-2,-2,-7}, LeftElbow = {0,0,-18}, LeftWrist = {0,0,4}, RightHip = {-3,0,-2}, LeftHip = {-1,0,2}, RightKnee = {6,0,0} }),
			key(1.1, idle0),
		},
	},
	Takedown = {
		Length = 1.0, Loop = false,
		Keys = {
			key(0.0, { Root = {0,-0.18,0}, Waist = {10,0,0}, Neck = {-6,0,0}, RightShoulder = {-58,0,18}, LeftShoulder = {-58,0,-18}, RightElbow = {0,0,-56}, LeftElbow = {0,0,-56}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-20,0,-3}, LeftHip = {-16,0,3}, RightKnee = {36,0,0}, LeftKnee = {30,0,0}, RightAnkle = {-12,0,0}, LeftAnkle = {-10,0,0} }),
			key(0.18, { Root = {0,-0.1,0}, Waist = {14,0,0}, RightShoulder = {-92,0,22}, LeftShoulder = {-92,0,-22}, RightElbow = {0,0,-34}, LeftElbow = {0,0,-34}, RightWrist = {0,0,-16}, LeftWrist = {0,0,16}, RightHip = {-24,0,-3}, LeftHip = {-20,0,3}, RightKnee = {42,0,0}, LeftKnee = {36,0,0} }),
			key(0.36, { Root = {0,-0.32,0}, Waist = {26,0,-4}, Neck = {-20,0,0}, RightShoulder = {-108,0,26}, LeftShoulder = {-108,0,-26}, RightElbow = {0,0,-20}, LeftElbow = {0,0,-20}, RightWrist = {0,0,-24}, LeftWrist = {0,0,24}, RightHip = {-48,0,-3}, LeftHip = {-44,0,3}, RightKnee = {78,0,0}, LeftKnee = {72,0,0}, RightAnkle = {-24,0,0}, LeftAnkle = {-22,0,0} }),
			key(0.52, { Root = {0,-0.44,0}, Waist = {40,0,-8}, Neck = {-26,0,0}, RightShoulder = {-124,0,30}, LeftShoulder = {-124,0,-30}, RightElbow = {0,0,-10}, LeftElbow = {0,0,-10}, RightWrist = {0,0,-30}, LeftWrist = {0,0,30}, RightHip = {-62,0,-4}, LeftHip = {-58,0,4}, RightKnee = {96,0,0}, LeftKnee = {90,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-28,0,0} }),
			key(0.68, { Root = {0,-0.36,0}, Waist = {30,0,-4}, Neck = {-18,0,0}, RightShoulder = {-86,0,20}, LeftShoulder = {-86,0,-20}, RightElbow = {0,0,-46}, LeftElbow = {0,0,-46}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-50,0,-3}, LeftHip = {-46,0,3}, RightKnee = {80,0,0}, LeftKnee = {74,0,0} }),
			key(1.0, idle0),
		},
	},
	ClimbHang = {
		Length = 2.4, Loop = true,
		Keys = {
			key(0.0, hang0),
			key(0.6, { Waist = {-2.4,0.8,0.3}, RightShoulder = {-157,0,14}, RightElbow = {0,0,-13}, RightWrist = {0,0,-9}, LeftShoulder = {-155,0,-14}, LeftElbow = {0,0,11}, LeftWrist = {0,0,7}, RightHip = {-15,0,-4}, LeftHip = {-7,0,4}, RightKnee = {24,0,0}, LeftKnee = {12,0,0}, RightAnkle = {-9,0,0}, LeftAnkle = {-5,0,0} }),
			key(1.2, { Waist = {-1,1.5,0.6}, RightShoulder = {-154,0,14}, RightElbow = {0,0,-14}, RightWrist = {0,0,-10}, LeftShoulder = {-157,0,-14}, LeftElbow = {0,0,11}, LeftWrist = {0,0,7}, RightHip = {-16,0,-4}, LeftHip = {-6,0,4}, RightKnee = {26,0,0}, LeftKnee = {10,0,0}, RightAnkle = {-10,0,0}, LeftAnkle = {-4,0,0} }),
			key(1.9, { Waist = {-2.2,-0.6,0.2}, RightShoulder = {-155,0,14}, RightElbow = {0,0,-12}, RightWrist = {0,0,-8}, LeftShoulder = {-157,0,-14}, LeftElbow = {0,0,13}, LeftWrist = {0,0,9}, RightHip = {-14,0,-4}, LeftHip = {-8,0,4}, RightKnee = {22,0,0}, LeftKnee = {14,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {-6,0,0} }),
			key(2.4, hang0),
		},
	},
	ClimbUp = {
		Length = 1.4, Loop = false,
		Keys = {
			key(0.0, hang0),
			key(0.22, { Waist = {-6,0,0}, Neck = {-10,0,0}, RightShoulder = {-176,0,10}, RightElbow = {0,0,-4}, RightWrist = {0,0,-4}, LeftShoulder = {-176,0,-10}, LeftElbow = {0,0,4}, LeftWrist = {0,0,4}, RightHip = {-26,0,-4}, LeftHip = {-22,0,4}, RightKnee = {54,0,0}, LeftKnee = {46,0,0}, RightAnkle = {-16,0,0}, LeftAnkle = {-14,0,0} }),
			key(0.44, { Root = {0,0.5,0}, Waist = {14,0,0}, Neck = {-18,0,0}, RightShoulder = {-120,0,20}, RightElbow = {0,0,-70}, RightWrist = {0,0,-18}, LeftShoulder = {-120,0,-20}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,18}, RightHip = {-64,0,-4}, LeftHip = {-56,0,4}, RightKnee = {100,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-34,0,0}, LeftAnkle = {-30,0,0} }),
			key(0.64, { Root = {0,0.72,0}, Waist = {26,0,0}, Neck = {-22,0,0}, RightShoulder = {-70,0,16}, RightElbow = {0,0,-42}, RightWrist = {0,0,-10}, LeftShoulder = {-70,0,-16}, LeftElbow = {0,0,-42}, LeftWrist = {0,0,10}, RightHip = {-80,0,-4}, LeftHip = {-46,0,4}, RightKnee = {104,0,0}, LeftKnee = {64,0,0}, RightAnkle = {-36,0,0}, LeftAnkle = {-24,0,0} }),
			key(0.88, { Root = {0,0.42,0}, Waist = {14,0,0}, RightShoulder = {-30,0,12}, RightElbow = {0,0,-24}, RightWrist = {0,0,-6}, LeftShoulder = {-30,0,-12}, LeftElbow = {0,0,-24}, LeftWrist = {0,0,6}, RightHip = {-44,0,-3}, LeftHip = {-26,0,3}, RightKnee = {64,0,0}, LeftKnee = {42,0,0}, RightAnkle = {-22,0,0}, LeftAnkle = {-14,0,0} }),
			key(1.08, { Root = {0,0.18,0}, Waist = {8,0,0}, RightShoulder = {-8,0,8}, RightElbow = {0,0,-14}, RightWrist = {0,0,-2}, LeftShoulder = {-8,0,-8}, LeftElbow = {0,0,-14}, LeftWrist = {0,0,2}, RightHip = {-18,0,-2}, LeftHip = {-12,0,2}, RightKnee = {28,0,0}, LeftKnee = {20,0,0}, RightAnkle = {-8,0,0}, LeftAnkle = {-6,0,0} }),
			key(1.4, idle0),
		},
	},
	Shimmy = {
		Length = 1.3, Loop = true,
		Keys = {
			key(0.0, shimmy0),
			key(0.32, { Waist = {-1,0,0}, RightShoulder = {-164,0,14}, RightElbow = {0,0,-6}, RightWrist = {0,0,-4}, LeftShoulder = {-146,0,-14}, LeftElbow = {0,0,26}, LeftWrist = {0,0,14}, RightHip = {-16,0,-4}, LeftHip = {-4,0,4}, RightKnee = {22,0,0}, LeftKnee = {8,0,0} }),
			key(0.65, { Waist = {-1,-3,0}, RightShoulder = {-152,0,14}, RightElbow = {0,0,-18}, RightWrist = {0,0,-12}, LeftShoulder = {-158,0,-14}, LeftElbow = {0,0,10}, LeftWrist = {0,0,6}, RightHip = {-12,0,-4}, LeftHip = {-8,0,4}, RightKnee = {14,0,0}, LeftKnee = {14,0,0} }),
			key(0.98, { Waist = {-1,0,0}, RightShoulder = {-146,0,14}, RightElbow = {0,0,-24}, RightWrist = {0,0,-16}, LeftShoulder = {-164,0,-14}, LeftElbow = {0,0,6}, LeftWrist = {0,0,4}, RightHip = {-8,0,-4}, LeftHip = {-14,0,4}, RightKnee = {10,0,0}, LeftKnee = {20,0,0} }),
			key(1.3, shimmy0),
		},
	},
	Leap = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, { Waist = {6,0,0}, RightShoulder = {-120,0,14}, LeftShoulder = {-120,0,-14}, RightElbow = {0,0,-30}, LeftElbow = {0,0,30}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-30,0,-3}, LeftHip = {-20,0,3}, RightKnee = {60,0,0}, LeftKnee = {40,0,0} }),
			key(0.12, { Waist = {18,0,0}, RightShoulder = {-60,0,16}, LeftShoulder = {-60,0,-16}, RightElbow = {0,0,-54}, LeftElbow = {0,0,54}, RightWrist = {0,0,-18}, LeftWrist = {0,0,18}, RightHip = {-56,0,-4}, LeftHip = {-46,0,4}, RightKnee = {92,0,0}, LeftKnee = {84,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-28,0,0} }),
			key(0.28, { Waist = {-6,0,0}, RightShoulder = {-168,0,10}, LeftShoulder = {-168,0,-10}, RightElbow = {0,0,-6}, LeftElbow = {0,0,6}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4}, RightHip = {10,0,-3}, LeftHip = {10,0,3}, RightKnee = {8,0,0}, LeftKnee = {8,0,0}, RightAnkle = {10,0,0}, LeftAnkle = {10,0,0} }),
			key(0.55, { Waist = {6,0,0}, RightShoulder = {-148,0,12}, LeftShoulder = {-148,0,-12}, RightElbow = {0,0,-22}, LeftElbow = {0,0,22}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-46,0,-4}, LeftHip = {-32,0,4}, RightKnee = {82,0,0}, LeftKnee = {64,0,0} }),
			key(0.75, { Waist = {8,0,0}, RightShoulder = {-84,0,14}, LeftShoulder = {-84,0,-14}, RightElbow = {0,0,-42}, LeftElbow = {0,0,42}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-18,0,-3}, LeftHip = {-12,0,3}, RightKnee = {36,0,0}, LeftKnee = {28,0,0} }),
			key(0.9, { Waist = {2,0,0}, RightShoulder = {-16,0,10}, LeftShoulder = {-16,0,-10}, RightElbow = {0,0,-20}, LeftElbow = {0,0,20}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4}, RightHip = {-6,0,-3}, LeftHip = {-4,0,3}, RightKnee = {12,0,0}, LeftKnee = {10,0,0} }),
		},
	},
	Vault = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, { Waist = {10,0,0}, RightShoulder = {-40,0,10}, LeftShoulder = {-70,0,-8}, RightElbow = {0,0,-40}, LeftElbow = {0,0,-50}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-20,0,-2}, LeftHip = {-10,0,2}, RightKnee = {40,0,0}, LeftKnee = {20,0,0} }),
			key(0.16, { Waist = {20,0,4}, RightShoulder = {-82,0,16}, LeftShoulder = {-88,0,-18}, RightElbow = {0,0,-24}, LeftElbow = {0,0,-28}, RightWrist = {0,0,-16}, LeftWrist = {0,0,16}, RightHip = {-54,0,-3}, LeftHip = {-40,0,3}, RightKnee = {82,0,0}, LeftKnee = {64,0,0} }),
			key(0.32, { Waist = {30,0,8}, RightShoulder = {-96,0,18}, LeftShoulder = {-100,0,-20}, RightElbow = {0,0,-14}, LeftElbow = {0,0,-16}, RightWrist = {0,0,-22}, LeftWrist = {0,0,22}, RightHip = {-78,0,-4}, LeftHip = {-60,0,4}, RightKnee = {104,0,0}, LeftKnee = {88,0,0}, RightAnkle = {-34,0,0}, LeftAnkle = {-30,0,0} }),
			key(0.5, { Waist = {16,0,2}, RightShoulder = {-34,0,12}, LeftShoulder = {-44,0,-12}, RightElbow = {0,0,-44}, LeftElbow = {0,0,-44}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-22,0,-2}, LeftHip = {-8,0,2}, RightKnee = {36,0,0}, LeftKnee = {18,0,0} }),
			key(0.7, { Waist = {8,0,0}, RightShoulder = {-16,0,10}, LeftShoulder = {-22,0,-10}, RightElbow = {0,0,-30}, LeftElbow = {0,0,-30}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4}, RightHip = {-30,0,-2}, LeftHip = {-16,0,2}, RightKnee = {52,0,0}, LeftKnee = {30,0,0} }),
			key(0.9, { Waist = {4,0,0}, RightShoulder = {0,0,6}, LeftShoulder = {0,0,-6}, RightElbow = {0,0,-10}, LeftElbow = {0,0,10}, RightWrist = {0,0,4}, LeftWrist = {0,0,-4}, RightHip = {-6,0,-2}, LeftHip = {-4,0,2}, RightKnee = {12,0,0}, LeftKnee = {10,0,0} }),
		},
	},
	GrenadeThrow = {
		Length = 1.1, Loop = false,
		Keys = {
			key(0.0, { Waist = {2,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-56}, RightWrist = {0,0,-14}, LeftShoulder = {-50,0,-24}, LeftElbow = {0,0,-64}, LeftWrist = {0,0,12}, RightHip = {-8,0,-2}, LeftHip = {-4,0,2}, RightKnee = {14,0,0}, LeftKnee = {8,0,0} }),
			key(0.2, { Waist = {4,14,2}, RightShoulder = {-40,0,18}, RightElbow = {0,0,-84}, RightWrist = {0,0,-26}, LeftShoulder = {-58,0,-20}, LeftElbow = {0,0,-58}, LeftWrist = {0,0,10}, RightHip = {-10,0,-2}, LeftHip = {-4,0,2}, RightKnee = {18,0,0} }),
			key(0.36, { Waist = {-6,26,4}, Neck = {0,-8,0}, RightShoulder = {-140,0,24}, RightElbow = {0,0,-46}, RightWrist = {0,0,-20}, LeftShoulder = {-72,0,-18}, LeftElbow = {0,0,-44}, LeftWrist = {0,0,8}, RightHip = {-14,0,-2}, LeftHip = {-6,0,2}, RightKnee = {22,0,0} }),
			key(0.5, { Waist = {8,-18,-4}, Neck = {0,12,0}, RightShoulder = {-46,0,14}, RightElbow = {0,0,-18}, RightWrist = {0,0,6}, LeftShoulder = {-30,0,-16}, LeftElbow = {0,0,-30}, LeftWrist = {0,0,6}, RightHip = {-18,0,-2}, LeftHip = {-8,0,2}, RightKnee = {28,0,0} }),
			key(0.72, { Waist = {4,6,0}, RightShoulder = {-52,0,14}, RightElbow = {0,0,-34}, RightWrist = {0,0,-6}, LeftShoulder = {-40,0,-20}, LeftElbow = {0,0,-48}, LeftWrist = {0,0,8}, RightHip = {-10,0,-2}, LeftHip = {-5,0,2}, RightKnee = {18,0,0} }),
			key(1.1, idle0),
		},
	},
	Pickup = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, { Root = {0,0,0}, Waist = {6,0,0}, Neck = {4,0,0}, RightShoulder = {0,0,8}, LeftShoulder = {0,0,-8}, RightElbow = {0,0,-12}, LeftElbow = {0,0,12}, RightHip = {-14,0,-2}, LeftHip = {-10,0,2}, RightKnee = {24,0,0}, LeftKnee = {18,0,0} }),
			key(0.22, { Root = {0,-0.34,0}, Waist = {34,-6,0}, Neck = {14,4,0}, RightShoulder = {-56,0,16}, RightElbow = {0,0,-34}, RightWrist = {0,0,-10}, LeftShoulder = {-30,0,-14}, LeftElbow = {0,0,-24}, LeftWrist = {0,0,6}, RightHip = {-76,0,-3}, LeftHip = {-62,0,3}, RightKnee = {104,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-34,0,0}, LeftAnkle = {-30,0,0} }),
			key(0.42, { Root = {0,-0.42,0}, Waist = {40,-4,0}, Neck = {16,2,0}, RightShoulder = {-82,0,18}, RightElbow = {0,0,-26}, RightWrist = {0,0,-18}, LeftShoulder = {-26,0,-12}, LeftElbow = {0,0,-20}, LeftWrist = {0,0,4}, RightHip = {-84,0,-3}, LeftHip = {-70,0,3}, RightKnee = {112,0,0}, LeftKnee = {100,0,0}, RightAnkle = {-38,0,0}, LeftAnkle = {-34,0,0} }),
			key(0.6, { Root = {0,-0.22,0}, Waist = {24,-2,0}, Neck = {6,0,0}, RightShoulder = {-64,0,16}, RightElbow = {0,0,-58}, RightWrist = {0,0,-14}, LeftShoulder = {-18,0,-10}, LeftElbow = {0,0,-16}, LeftWrist = {0,0,2}, RightHip = {-52,0,-2}, LeftHip = {-42,0,2}, RightKnee = {74,0,0}, LeftKnee = {62,0,0} }),
			key(0.9, idle0),
		},
	},
	Push = {
		Length = 1.6, Loop = true,
		Keys = {
			key(0.0, push0),
			key(0.4, { Waist = {20,0,0}, Neck = {-11,0,0}, RightShoulder = {-86,0,14}, RightElbow = {0,0,-14}, RightWrist = {0,0,-6}, LeftShoulder = {-86,0,-14}, LeftElbow = {0,0,14}, LeftWrist = {0,0,6}, RightHip = {-24,0,-2}, LeftHip = {-16,0,2}, RightKnee = {44,0,0}, LeftKnee = {32,0,0}, RightAnkle = {-14,0,0}, LeftAnkle = {-10,0,0} }),
			key(0.8, { Waist = {17,0,0}, Neck = {-9,0,0}, RightShoulder = {-83,0,14}, RightElbow = {0,0,-20}, RightWrist = {0,0,-10}, LeftShoulder = {-83,0,-14}, LeftElbow = {0,0,20}, LeftWrist = {0,0,10}, RightHip = {-18,0,-2}, LeftHip = {-10,0,2}, RightKnee = {34,0,0}, LeftKnee = {22,0,0}, RightAnkle = {-10,0,0}, LeftAnkle = {-6,0,0} }),
			key(1.2, { Waist = {19,0,0}, Neck = {-10.5,0,0}, RightShoulder = {-85,0,14}, RightElbow = {0,0,-16}, RightWrist = {0,0,-7}, LeftShoulder = {-85,0,-14}, LeftElbow = {0,0,16}, LeftWrist = {0,0,7}, RightHip = {-22,0,-2}, LeftHip = {-14,0,2}, RightKnee = {41,0,0}, LeftKnee = {29,0,0}, RightAnkle = {-13,0,0}, LeftAnkle = {-9,0,0} }),
			key(1.6, push0),
		},
	},
	Death = {
		Length = 1.2, Loop = false,
		Keys = {
			key(0.0, { Waist = {-8,0,0}, Neck = {-12,0,0}, RightShoulder = {10,0,26}, LeftShoulder = {10,0,-26}, RightElbow = {0,0,-30}, LeftElbow = {0,0,30}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-10,0,-3}, LeftHip = {6,0,3}, RightKnee = {20,0,0}, LeftKnee = {6,0,0} }),
			key(0.18, { Waist = {-18,2,-4}, Neck = {-20,0,0}, RightShoulder = {24,0,34}, LeftShoulder = {24,0,-34}, RightElbow = {0,0,-26}, LeftElbow = {0,0,26}, RightWrist = {0,0,-14}, LeftWrist = {0,0,14}, RightHip = {-22,0,-4}, LeftHip = {14,0,4}, RightKnee = {46,0,0}, LeftKnee = {12,0,0} }),
			key(0.42, { Waist = {-38,6,-8}, Neck = {-30,0,0}, RightShoulder = {44,0,48}, LeftShoulder = {44,0,-48}, RightElbow = {0,0,-18}, LeftElbow = {0,0,18}, RightWrist = {0,0,-18}, LeftWrist = {0,0,18}, RightHip = {-16,0,-4}, LeftHip = {22,0,4}, RightKnee = {78,0,0}, LeftKnee = {34,0,0} }),
			key(0.68, { Waist = {-54,9,-12}, Neck = {-32,0,0}, RightShoulder = {60,0,56}, LeftShoulder = {60,0,-56}, RightElbow = {0,0,-10}, LeftElbow = {0,0,10}, RightWrist = {0,0,-20}, LeftWrist = {0,0,20}, RightHip = {0,0,-4}, LeftHip = {18,0,4}, RightKnee = {74,0,0}, LeftKnee = {48,0,0} }),
			key(0.92, { Waist = {-62,10,-14}, Neck = {-26,0,0}, RightShoulder = {68,0,60}, LeftShoulder = {68,0,-60}, RightElbow = {0,0,-6}, LeftElbow = {0,0,6}, RightWrist = {0,0,-16}, LeftWrist = {0,0,16}, RightHip = {10,0,-4}, LeftHip = {10,0,4}, RightKnee = {62,0,0}, LeftKnee = {56,0,0} }),
			key(1.2, { Waist = {-66,10,-15}, Neck = {-22,0,0}, RightShoulder = {72,0,62}, LeftShoulder = {72,0,-62}, RightElbow = {0,0,-4}, LeftElbow = {0,0,4}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {12,0,-4}, LeftHip = {8,0,4}, RightKnee = {58,0,0}, LeftKnee = {54,0,0} }),
		},
	},
	Swim = {
		Length = 1.6, Loop = true,
		Keys = {
			key(0.0, swim0),
			key(0.4, { Root = {17,0,0}, Waist = {11,-3,0}, Neck = {-21,3,0}, RightShoulder = {-170,0,10}, RightElbow = {0,0,-6}, RightWrist = {0,0,-4}, LeftShoulder = {-84,0,-14}, LeftElbow = {0,0,-58}, LeftWrist = {0,0,14}, RightHip = {-4,0,-3}, LeftHip = {2,0,3}, RightKnee = {8,0,0}, LeftKnee = {12,0,0}, RightAnkle = {4,0,0}, LeftAnkle = {-10,0,0} }),
			key(0.8, { Root = {18,0,0}, Waist = {12,0,0}, Neck = {-22,0,0}, RightShoulder = {-104,0,16}, RightElbow = {0,0,-46}, RightWrist = {0,0,-14}, LeftShoulder = {-54,0,-16}, LeftElbow = {0,0,-30}, LeftWrist = {0,0,10}, RightHip = {-2,0,-3}, LeftHip = {0,0,3}, RightKnee = {10,0,0}, LeftKnee = {8,0,0}, RightAnkle = {-6,0,0}, LeftAnkle = {-4,0,0} }),
			key(1.2, { Root = {17,0,0}, Waist = {11,3,0}, Neck = {-21,-3,0}, RightShoulder = {-84,0,14}, RightElbow = {0,0,-58}, RightWrist = {0,0,-14}, LeftShoulder = {-170,0,-10}, LeftElbow = {0,0,-6}, LeftWrist = {0,0,4}, RightHip = {2,0,-3}, LeftHip = {-4,0,3}, RightKnee = {12,0,0}, LeftKnee = {8,0,0}, RightAnkle = {-10,0,0}, LeftAnkle = {4,0,0} }),
			key(1.6, swim0),
		},
	},
	BoatRow = {
		Length = 1.2, Loop = true,
		Keys = {
			key(0.0, row0),
			key(0.3, { Root = {0,-0.55,0}, Waist = {36,0,0}, Neck = {-18,0,0}, RightShoulder = {-92,0,16}, RightElbow = {0,0,-30}, RightWrist = {0,0,-8}, LeftShoulder = {-88,0,-16}, LeftElbow = {0,0,-26}, LeftWrist = {0,0,8}, RightHip = {-80,0,-4}, LeftHip = {-80,0,4}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-20,0,0}, LeftAnkle = {-20,0,0} }),
			key(0.6, { Root = {0,-0.55,0}, Waist = {24,0,0}, Neck = {-12,0,0}, RightShoulder = {-30,0,14}, RightElbow = {0,0,-84}, RightWrist = {0,0,-16}, LeftShoulder = {-28,0,-14}, LeftElbow = {0,0,-80}, LeftWrist = {0,0,16}, RightHip = {-66,0,-4}, LeftHip = {-66,0,4}, RightKnee = {78,0,0}, LeftKnee = {78,0,0}, RightAnkle = {-14,0,0}, LeftAnkle = {-14,0,0} }),
			key(0.9, { Root = {0,-0.55,0}, Waist = {30,0,0}, Neck = {-15,0,0}, RightShoulder = {-62,0,16}, RightElbow = {0,0,-76}, RightWrist = {0,0,-14}, LeftShoulder = {-58,0,-16}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,14}, RightHip = {-74,0,-4}, LeftHip = {-74,0,4}, RightKnee = {88,0,0}, LeftKnee = {88,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }),
			key(1.2, row0),
		},
	},
	Point = {
		Length = 1.4, Loop = false,
		Keys = {
			key(0.0, idle0),
			key(0.35, { Waist = {-2,18,0}, Neck = {0,-14,0}, RightShoulder = {-86,0,16}, RightElbow = {0,0,-10}, RightWrist = {0,0,-4}, LeftShoulder = {-4,0,-8}, LeftElbow = {0,0,10}, LeftWrist = {0,0,2}, RightHip = {-2,0,-2}, LeftHip = {-2,0,2}, RightKnee = {4,0,0}, LeftKnee = {4,0,0} }),
			key(1.4, { Waist = {-2,18,0}, Neck = {0,-14,0}, RightShoulder = {-86,0,16}, RightElbow = {0,0,-10}, RightWrist = {0,0,-4}, LeftShoulder = {-4,0,-8}, LeftElbow = {0,0,10}, LeftWrist = {0,0,2}, RightHip = {-2,0,-2}, LeftHip = {-2,0,2}, RightKnee = {4,0,0}, LeftKnee = {4,0,0} }),
		},
	},
	Examine = {
		Length = 2.0, Loop = true,
		Keys = {
			key(0.0, { Waist = {0,0,0}, Neck = {6,0,0}, RightShoulder = {-62,0,26}, RightElbow = {0,0,-82}, RightWrist = {0,0,-18}, LeftShoulder = {-58,0,-26}, LeftElbow = {0,0,-76}, LeftWrist = {0,0,18}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(0.65, { Waist = {0,3,0}, Neck = {7,4,0}, RightShoulder = {-60,0,28}, RightElbow = {0,0,-86}, RightWrist = {0,0,-26}, LeftShoulder = {-56,0,-24}, LeftElbow = {0,0,-72}, LeftWrist = {0,0,12}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(1.3, { Waist = {0,-3,0}, Neck = {6,-4,0}, RightShoulder = {-64,0,24}, RightElbow = {0,0,-78}, RightWrist = {0,0,-10}, LeftShoulder = {-60,0,-28}, LeftElbow = {0,0,-80}, LeftWrist = {0,0,24}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(2.0, { Waist = {0,0,0}, Neck = {6,0,0}, RightShoulder = {-62,0,26}, RightElbow = {0,0,-82}, RightWrist = {0,0,-18}, LeftShoulder = {-58,0,-26}, LeftElbow = {0,0,-76}, LeftWrist = {0,0,18}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
		},
	},
	CoverPeek = {
		Length = 1.2, Loop = false,
		Keys = {
			key(0.0, cover0),
			key(0.18, { Waist = {10,20,0}, Neck = {-4,-10,0}, RightShoulder = {-74,0,20}, RightElbow = {0,0,-30}, RightWrist = {0,0,-7}, LeftShoulder = {-66,0,-26}, LeftElbow = {0,0,-52}, LeftWrist = {0,0,8}, RightHip = {-40,0,-3}, LeftHip = {-34,0,3}, RightKnee = {70,0,0}, LeftKnee = {62,0,0}, RightAnkle = {-22,0,0}, LeftAnkle = {-20,0,0} }),
			key(0.34, { Waist = {12,22,0}, Neck = {-2,-12,0}, RightShoulder = {-72,0,18}, RightElbow = {0,0,-8}, RightWrist = {0,0,-4}, LeftShoulder = {-64,0,-28}, LeftElbow = {0,0,-58}, LeftWrist = {0,0,10}, RightHip = {-42,0,-3}, LeftHip = {-36,0,3}, RightKnee = {72,0,0}, LeftKnee = {64,0,0}, RightAnkle = {-24,0,0}, LeftAnkle = {-20,0,0} }),
			key(0.42, { Waist = {8,24,0}, Neck = {-5,-12,0}, RightShoulder = {-78,0,18}, RightElbow = {0,0,-16}, RightWrist = {0,0,-14}, LeftShoulder = {-68,0,-28}, LeftElbow = {0,0,-64}, LeftWrist = {0,0,14}, RightHip = {-44,0,-3}, LeftHip = {-38,0,3}, RightKnee = {76,0,0}, LeftKnee = {66,0,0}, RightAnkle = {-24,0,0}, LeftAnkle = {-20,0,0} }),
			key(0.7, { Waist = {14,16,0}, Neck = {-8,-6,0}, RightShoulder = {-64,0,18}, RightElbow = {0,0,-38}, RightWrist = {0,0,-8}, LeftShoulder = {-56,0,-24}, LeftElbow = {0,0,-60}, LeftWrist = {0,0,10}, RightHip = {-48,0,-3}, LeftHip = {-42,0,3}, RightKnee = {82,0,0}, LeftKnee = {74,0,0}, RightAnkle = {-26,0,0}, LeftAnkle = {-24,0,0} }),
			key(1.2, cover0),
		},
	},
	LedgeGrab = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, { Root = {0,0.15,0}, Waist = {-8,0,0}, Neck = {-10,0,0}, RightShoulder = {-120,0,20}, LeftShoulder = {-120,0,-20}, RightElbow = {0,0,-26}, LeftElbow = {0,0,26}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-18,0,-3}, LeftHip = {-10,0,3}, RightKnee = {30,0,0}, LeftKnee = {18,0,0} }),
			key(0.16, { Root = {0,0.05,0}, Waist = {-4,0,0}, Neck = {-14,0,0}, RightShoulder = {-172,0,12}, LeftShoulder = {-172,0,-12}, RightElbow = {0,0,-6}, LeftElbow = {0,0,6}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4}, RightHip = {-6,0,-4}, LeftHip = {-2,0,4}, RightKnee = {20,0,0}, LeftKnee = {12,0,0} }),
			key(0.28, { Root = {0,-0.18,0}, Waist = {6,0,0}, Neck = {-18,0,0}, RightShoulder = {-164,0,14}, LeftShoulder = {-164,0,-14}, RightElbow = {0,0,-14}, LeftElbow = {0,0,14}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-18,0,-4}, LeftHip = {-10,0,4}, RightKnee = {30,0,0}, LeftKnee = {18,0,0}, RightAnkle = {-10,0,0}, LeftAnkle = {-8,0,0} }),
			key(0.45, { Root = {0,0.05,0}, Waist = {0,0,0}, Neck = {-6,0,0}, RightShoulder = {-158,0,14}, LeftShoulder = {-158,0,-14}, RightElbow = {0,0,-12}, LeftElbow = {0,0,12}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-16,0,-4}, LeftHip = {-8,0,4}, RightKnee = {26,0,0}, LeftKnee = {16,0,0}, RightAnkle = {-9,0,0}, LeftAnkle = {-7,0,0} }),
			key(0.9, hang0),
		},
	},
	ZipLine = {
		Length = 2.0, Loop = true,
		Keys = {
			key(0.0, { Root = {0,0.05,0}, Waist = {-3,0,0}, Neck = {-4,0,0}, RightShoulder = {-170,0,12}, RightElbow = {0,0,-6}, RightWrist = {0,0,-4}, LeftShoulder = {-54,0,-18}, LeftElbow = {0,0,-36}, LeftWrist = {0,0,10}, RightHip = {-10,0,-4}, LeftHip = {-6,0,4}, RightKnee = {18,0,0}, LeftKnee = {12,0,0}, RightAnkle = {4,0,0}, LeftAnkle = {-4,0,0} }),
			key(0.5, { Root = {0,0.08,0}, Waist = {-1,3,1}, Neck = {-2,2,0}, RightShoulder = {-168,0,13}, RightElbow = {0,0,-8}, RightWrist = {0,0,-5}, LeftShoulder = {-58,0,-16}, LeftElbow = {0,0,-40}, LeftWrist = {0,0,12}, RightHip = {-16,0,-4}, LeftHip = {-2,0,4}, RightKnee = {26,0,0}, LeftKnee = {8,0,0}, RightAnkle = {8,0,0}, LeftAnkle = {0,0,0} }),
			key(1.0, { Root = {0,0.05,0}, Waist = {-3,0,0}, Neck = {-4,0,0}, RightShoulder = {-170,0,12}, RightElbow = {0,0,-6}, RightWrist = {0,0,-4}, LeftShoulder = {-54,0,-18}, LeftElbow = {0,0,-36}, LeftWrist = {0,0,10}, RightHip = {-10,0,-4}, LeftHip = {-6,0,4}, RightKnee = {18,0,0}, LeftKnee = {12,0,0}, RightAnkle = {4,0,0}, LeftAnkle = {-4,0,0} }),
			key(1.5, { Root = {0,0.08,0}, Waist = {-1,-3,-1}, Neck = {-2,-2,0}, RightShoulder = {-172,0,11}, RightElbow = {0,0,-5}, RightWrist = {0,0,-3}, LeftShoulder = {-50,0,-20}, LeftElbow = {0,0,-32}, LeftWrist = {0,0,8}, RightHip = {-4,0,-4}, LeftHip = {-12,0,4}, RightKnee = {8,0,0}, LeftKnee = {26,0,0}, RightAnkle = {0,0,0}, LeftAnkle = {8,0,0} }),
			key(2.0, { Root = {0,0.05,0}, Waist = {-3,0,0}, Neck = {-4,0,0}, RightShoulder = {-170,0,12}, RightElbow = {0,0,-6}, RightWrist = {0,0,-4}, LeftShoulder = {-54,0,-18}, LeftElbow = {0,0,-36}, LeftWrist = {0,0,10}, RightHip = {-10,0,-4}, LeftHip = {-6,0,4}, RightKnee = {18,0,0}, LeftKnee = {12,0,0}, RightAnkle = {4,0,0}, LeftAnkle = {-4,0,0} }),
		},
	},
	JetSki = {
		Length = 1.6, Loop = true,
		Keys = {
			key(0.0, { Root = {0,-0.5,0}, Waist = {20,0,0}, Neck = {-10,0,0}, RightShoulder = {-70,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-8}, LeftShoulder = {-70,0,-14}, LeftElbow = {0,0,-30}, LeftWrist = {0,0,8}, RightHip = {-78,0,-4}, LeftHip = {-78,0,4}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }),
			key(0.4, { Root = {0,-0.42,0}, Waist = {22,0,2}, Neck = {-11,0,1}, RightShoulder = {-72,0,14}, RightElbow = {0,0,-28}, RightWrist = {0,0,-7}, LeftShoulder = {-68,0,-14}, LeftElbow = {0,0,-32}, LeftWrist = {0,0,9}, RightHip = {-80,0,-4}, LeftHip = {-76,0,4}, RightKnee = {94,0,0}, LeftKnee = {90,0,0}, RightAnkle = {-20,0,0}, LeftAnkle = {-16,0,0} }),
			key(0.8, { Root = {0,-0.5,0}, Waist = {20,0,0}, Neck = {-10,0,0}, RightShoulder = {-70,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-8}, LeftShoulder = {-70,0,-14}, LeftElbow = {0,0,-30}, LeftWrist = {0,0,8}, RightHip = {-78,0,-4}, LeftHip = {-78,0,4}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }),
			key(1.2, { Root = {0,-0.44,0}, Waist = {18,0,-2}, Neck = {-9,0,-1}, RightShoulder = {-68,0,14}, RightElbow = {0,0,-32}, RightWrist = {0,0,-9}, LeftShoulder = {-72,0,-14}, LeftElbow = {0,0,-28}, LeftWrist = {0,0,7}, RightHip = {-76,0,-4}, LeftHip = {-80,0,4}, RightKnee = {90,0,0}, LeftKnee = {94,0,0}, RightAnkle = {-16,0,0}, LeftAnkle = {-20,0,0} }),
			key(1.6, { Root = {0,-0.5,0}, Waist = {20,0,0}, Neck = {-10,0,0}, RightShoulder = {-70,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-8}, LeftShoulder = {-70,0,-14}, LeftElbow = {0,0,-30}, LeftWrist = {0,0,8}, RightHip = {-78,0,-4}, LeftHip = {-78,0,4}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }),
		},
	},
	CoverEnter = {
		Length = 0.55, Loop = false,
		Keys = {
			key(0.0, idle0),
			key(0.18, { Waist = {18,0,0}, Neck = {-8,0,0}, RightShoulder = {-30,0,12}, LeftShoulder = {-30,0,-12}, RightElbow = {0,0,-30}, LeftElbow = {0,0,-30}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-30,0,-3}, LeftHip = {-30,0,3}, RightKnee = {58,0,0}, LeftKnee = {58,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }),
			key(0.35, { Waist = {22,0,0}, Neck = {-12,0,0}, RightShoulder = {-40,0,12}, LeftShoulder = {-40,0,-12}, RightElbow = {0,0,-52}, LeftElbow = {0,0,-52}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-50,0,-3}, LeftHip = {-50,0,3}, RightKnee = {86,0,0}, LeftKnee = {86,0,0}, RightAnkle = {-28,0,0}, LeftAnkle = {-28,0,0} }),
			key(0.55, cover0),
		},
	},
	CoverExit = {
		Length = 0.55, Loop = false,
		Keys = {
			key(0.0, cover0),
			key(0.2, { Waist = {16,0,0}, Neck = {-8,0,0}, RightShoulder = {-24,0,12}, LeftShoulder = {-24,0,-12}, RightElbow = {0,0,-36}, LeftElbow = {0,0,-36}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-38,0,-3}, LeftHip = {-38,0,3}, RightKnee = {68,0,0}, LeftKnee = {68,0,0}, RightAnkle = {-22,0,0}, LeftAnkle = {-22,0,0} }),
			key(0.36, { Waist = {6,6,0}, Neck = {-2,-2,0}, RightShoulder = {-8,0,10}, LeftShoulder = {-8,0,-10}, RightElbow = {0,0,-20}, LeftElbow = {0,0,-20}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4}, RightHip = {-14,0,-2}, LeftHip = {-12,0,2}, RightKnee = {26,0,0}, LeftKnee = {24,0,0} }),
			key(0.55, idle0),
		},
	},
	WeaponDraw = {
		Length = 0.65, Loop = false,
		Keys = {
			key(0.0, idle0),
			key(0.16, { Waist = {5,8,0}, Neck = {-4,4,0}, RightShoulder = {18,0,10}, RightElbow = {0,0,-12}, RightWrist = {0,0,18}, LeftShoulder = {-6,-4,-8}, LeftElbow = {0,0,-10}, LeftWrist = {0,0,4}, RightHip = {-8,0,-2}, LeftHip = {-2,0,2}, RightKnee = {14,0,0}, LeftKnee = {6,0,0} }),
			key(0.34, { Waist = {3,10,0}, Neck = {-3,4,0}, RightShoulder = {-24,0,14}, RightElbow = {0,0,-64}, RightWrist = {0,0,-12}, LeftShoulder = {-12,-4,-14}, LeftElbow = {0,0,-20}, LeftWrist = {0,0,6}, RightHip = {-6,0,-2}, LeftHip = {-2,0,2}, RightKnee = {12,0,0}, LeftKnee = {6,0,0} }),
			key(0.52, { Waist = {0,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftShoulder = {-38,0,-22}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {6,0,0}, LeftKnee = {6,0,0} }),
			key(0.65, { Waist = {0,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftShoulder = {-38,0,-22}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {6,0,0}, LeftKnee = {6,0,0} }),
		},
	},
	WeaponHolster = {
		Length = 0.65, Loop = false,
		Keys = {
			key(0.0, { Waist = {0,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftShoulder = {-38,0,-22}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {6,0,0}, LeftKnee = {6,0,0} }),
			key(0.22, { Waist = {3,8,0}, RightShoulder = {-20,0,12}, RightElbow = {0,0,-56}, RightWrist = {0,0,-8}, LeftShoulder = {-16,0,-14}, LeftElbow = {0,0,-26}, LeftWrist = {0,0,6}, RightHip = {-6,0,-2}, LeftHip = {-2,0,2}, RightKnee = {10,0,0}, LeftKnee = {6,0,0} }),
			key(0.44, { Waist = {5,8,0}, RightShoulder = {16,0,10}, RightElbow = {0,0,-14}, RightWrist = {0,0,16}, LeftShoulder = {-6,-2,-8}, LeftElbow = {0,0,-10}, LeftWrist = {0,0,4}, RightHip = {-8,0,-2}, LeftHip = {-2,0,2}, RightKnee = {14,0,0}, LeftKnee = {6,0,0} }),
			key(0.65, idle0),
		},
	},
	LandHard = {
		Length = 0.85, Loop = false,
		Keys = {
			key(0.0, { Root = {0,0.1,0}, Waist = {-4,0,0}, Neck = {-10,0,0}, RightShoulder = {-118,0,22}, LeftShoulder = {-118,0,-22}, RightElbow = {0,0,-28}, LeftElbow = {0,0,28}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-16,0,-3}, LeftHip = {-10,0,3}, RightKnee = {30,0,0}, LeftKnee = {18,0,0} }),
			key(0.12, { Root = {0,-0.72,0}, Waist = {30,0,0}, Neck = {-16,0,0}, RightShoulder = {-30,0,16}, LeftShoulder = {-30,0,-16}, RightElbow = {0,0,-60}, LeftElbow = {0,0,60}, RightWrist = {0,0,-16}, LeftWrist = {0,0,16}, RightHip = {-72,0,-4}, LeftHip = {-66,0,4}, RightKnee = {112,0,0}, LeftKnee = {104,0,0}, RightAnkle = {-40,0,0}, LeftAnkle = {-38,0,0} }),
			key(0.28, { Root = {0,-0.62,0}, Waist = {54,0,-8}, Neck = {-24,0,0}, RightShoulder = {-70,0,20}, LeftShoulder = {-60,0,-20}, RightElbow = {0,0,-40}, LeftElbow = {0,0,-30}, RightWrist = {0,0,-12}, LeftWrist = {0,0,10}, RightHip = {-90,0,-4}, LeftHip = {-70,0,4}, RightKnee = {118,0,0}, LeftKnee = {104,0,0}, RightAnkle = {-42,0,0}, LeftAnkle = {-38,0,0} }),
			key(0.48, { Root = {0,-0.38,0}, Waist = {38,0,-3}, Neck = {-16,0,0}, RightShoulder = {-30,0,16}, LeftShoulder = {-30,0,-16}, RightElbow = {0,0,-46}, LeftElbow = {0,0,-46}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-58,0,-3}, LeftHip = {-50,0,3}, RightKnee = {92,0,0}, LeftKnee = {84,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-28,0,0} }),
			key(0.66, { Root = {0,-0.16,0}, Waist = {16,0,0}, Neck = {-4,0,0}, RightShoulder = {-10,0,10}, LeftShoulder = {-10,0,-10}, RightElbow = {0,0,-24}, LeftElbow = {0,0,-24}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4}, RightHip = {-24,0,-2}, LeftHip = {-18,0,2}, RightKnee = {44,0,0}, LeftKnee = {34,0,0} }),
			key(0.85, idle0),
		},
	},
	DeathHeadshot = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, { Waist = {0,0,0}, Neck = {-28,0,0}, RightShoulder = {20,0,10}, LeftShoulder = {20,0,-10}, RightElbow = {0,0,-20}, LeftElbow = {0,0,-20}, RightWrist = {0,0,-4}, LeftWrist = {0,0,4}, RightHip = {-4,0,-2}, LeftHip = {-2,0,2}, RightKnee = {8,0,0}, LeftKnee = {6,0,0} }),
			key(0.14, { Waist = {-14,0,-4}, Neck = {-46,0,0}, RightShoulder = {34,0,22}, LeftShoulder = {30,0,-22}, RightElbow = {0,0,-12}, LeftElbow = {0,0,-14}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-10,0,-2}, LeftHip = {4,0,2}, RightKnee = {18,0,0}, LeftKnee = {8,0,0} }),
			key(0.34, { Root = {0,-0.22,0}, Waist = {-26,6,-8}, Neck = {-38,0,0}, RightShoulder = {46,0,34}, LeftShoulder = {42,0,-34}, RightElbow = {0,0,-10}, LeftElbow = {0,0,-10}, RightHip = {-20,0,-3}, LeftHip = {10,0,3}, RightKnee = {44,0,0}, LeftKnee = {20,0,0} }),
			key(0.58, { Root = {0,-0.5,0}, Waist = {-48,8,-12}, Neck = {-32,0,0}, RightShoulder = {60,0,50}, LeftShoulder = {58,0,-50}, RightElbow = {0,0,-8}, LeftElbow = {0,0,-8}, RightHip = {-8,0,-4}, LeftHip = {20,0,4}, RightKnee = {78,0,0}, LeftKnee = {44,0,0} }),
			key(0.9, { Root = {0,-0.6,0}, Waist = {-64,10,-14}, Neck = {-24,0,0}, RightShoulder = {72,0,60}, LeftShoulder = {70,0,-60}, RightElbow = {0,0,-6}, LeftElbow = {0,0,-6}, RightHip = {10,0,-4}, LeftHip = {8,0,4}, RightKnee = {58,0,0}, LeftKnee = {54,0,0} }),
		},
	},
	HangTurn = {
		Length = 1.1, Loop = false,
		Keys = {
			key(0.0, hang0),
			key(0.25, { Waist = {-2,18,0}, Neck = {-8,-8,0}, RightShoulder = {-110,0,22}, RightElbow = {0,0,-46}, RightWrist = {0,0,-16}, LeftShoulder = {-158,0,-14}, LeftElbow = {0,0,12}, LeftWrist = {0,0,8}, RightHip = {-14,0,-4}, LeftHip = {-6,0,4}, RightKnee = {22,0,0}, LeftKnee = {14,0,0} }),
			key(0.5, { Waist = {-1,40,0}, Neck = {-6,-20,0}, RightShoulder = {-90,0,24}, RightElbow = {0,0,-56}, RightWrist = {0,0,-20}, LeftShoulder = {-150,0,-14}, LeftElbow = {0,0,18}, LeftWrist = {0,0,10}, RightHip = {-10,0,-4}, LeftHip = {-10,0,4}, RightKnee = {18,0,0}, LeftKnee = {18,0,0} }),
			key(0.75, { Waist = {-1,18,0}, Neck = {-4,-8,0}, RightShoulder = {-155,0,14}, RightElbow = {0,0,-14}, RightWrist = {0,0,-8}, LeftShoulder = {-160,0,-14}, LeftElbow = {0,0,10}, LeftWrist = {0,0,6}, RightHip = {-12,0,-4}, LeftHip = {-8,0,4}, RightKnee = {20,0,0}, LeftKnee = {16,0,0} }),
			key(1.1, hang0),
		},
	},
	QTEStruggle = {
		Length = 1.2, Loop = false,
		Keys = {
			key(0.0, { Waist = {6,0,0}, Neck = {-4,0,0}, RightShoulder = {-80,0,20}, LeftShoulder = {-80,0,-20}, RightElbow = {0,0,-70}, LeftElbow = {0,0,-70}, RightWrist = {0,0,-14}, LeftWrist = {0,0,14}, RightHip = {-12,0,-3}, LeftHip = {-8,0,3}, RightKnee = {22,0,0}, LeftKnee = {16,0,0} }),
			key(0.18, { Waist = {12,10,0}, Neck = {-6,-6,0}, RightShoulder = {-110,0,26}, LeftShoulder = {-90,0,-24}, RightElbow = {0,0,-40}, LeftElbow = {0,0,-50}, RightWrist = {0,0,-18}, LeftWrist = {0,0,16}, RightHip = {-24,0,-3}, LeftHip = {-16,0,3}, RightKnee = {40,0,0}, LeftKnee = {28,0,0} }),
			key(0.36, { Waist = {18,0,0}, Neck = {-8,0,0}, RightShoulder = {-120,0,30}, LeftShoulder = {-120,0,-30}, RightElbow = {0,0,-30}, LeftElbow = {0,0,-30}, RightWrist = {0,0,-20}, LeftWrist = {0,0,20}, RightHip = {-30,0,-3}, LeftHip = {-30,0,3}, RightKnee = {52,0,0}, LeftKnee = {52,0,0} }),
			key(0.58, { Waist = {10,-24,-6}, Neck = {0,16,0}, RightShoulder = {-130,0,34}, LeftShoulder = {-100,0,-26}, RightElbow = {0,0,-24}, LeftElbow = {0,0,-40}, RightWrist = {0,0,-24}, LeftWrist = {0,0,18}, RightHip = {-26,0,-3}, LeftHip = {-34,0,3}, RightKnee = {48,0,0}, LeftKnee = {56,0,0} }),
			key(0.78, { Waist = {4,18,2}, Neck = {0,-10,0}, RightShoulder = {-80,0,20}, LeftShoulder = {-110,0,-30}, RightElbow = {0,0,-50}, LeftElbow = {0,0,-20}, RightWrist = {0,0,-14}, LeftWrist = {0,0,12}, RightHip = {-70,0,-3}, LeftHip = {-20,0,3}, RightKnee = {105,0,0}, LeftKnee = {40,0,0} }),
			key(1.0, { Waist = {8,-8,0}, Neck = {0,6,0}, RightShoulder = {-70,0,16}, LeftShoulder = {-70,0,-16}, RightElbow = {0,0,-20}, LeftElbow = {0,0,-20}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-20,0,-2}, LeftHip = {-14,0,2}, RightKnee = {32,0,0}, LeftKnee = {24,0,0} }),
			key(1.2, idle0),
		},
	},
	AmmoCheck = {
		Length = 2.0, Loop = false,
		Keys = {
			key(0.0, { Waist = {0,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftShoulder = {-38,0,-22}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {6,0,0}, LeftKnee = {6,0,0} }),
			key(0.3, { Waist = {4,10,0}, Neck = {6,10,0}, RightShoulder = {-80,0,20}, RightElbow = {0,0,-70}, RightWrist = {0,0,-30}, LeftShoulder = {-70,0,-24}, LeftElbow = {0,0,-90}, LeftWrist = {0,0,20}, RightHip = {-6,0,-2}, LeftHip = {-6,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(0.7, { Waist = {4,12,0}, Neck = {8,14,0}, RightShoulder = {-82,0,22}, RightElbow = {0,0,-86}, RightWrist = {0,0,-50}, LeftShoulder = {-66,0,-28}, LeftElbow = {0,0,-96}, LeftWrist = {0,0,26}, RightHip = {-6,0,-2}, LeftHip = {-6,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(1.1, { Waist = {3,10,0}, Neck = {4,8,0}, RightShoulder = {-78,0,20}, RightElbow = {0,0,-76}, RightWrist = {0,0,-40}, LeftShoulder = {-58,0,-30}, LeftElbow = {0,0,-60}, LeftWrist = {0,0,30}, RightHip = {-5,0,-2}, LeftHip = {-5,0,2}, RightKnee = {7,0,0}, LeftKnee = {7,0,0} }),
			key(1.5, { Waist = {1,8,0}, Neck = {2,4,0}, RightShoulder = {-62,0,16}, RightElbow = {0,0,-40}, RightWrist = {0,0,-12}, LeftShoulder = {-44,0,-24}, LeftElbow = {0,0,-74}, LeftWrist = {0,0,12}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {6,0,0}, LeftKnee = {6,0,0} }),
			key(2.0, { Waist = {0,8,0}, RightShoulder = {-58,0,14}, RightElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftShoulder = {-38,0,-22}, LeftElbow = {0,0,-70}, LeftWrist = {0,0,10}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {6,0,0}, LeftKnee = {6,0,0} }),
		},
	},
	LookAround = {
		Length = 3.0, Loop = true,
		Keys = {
			key(0.0, idle0),
			key(0.8, { Root = {0,0.05,0}, Waist = {-1,7,0}, Neck = {-3,26,0}, RightShoulder = {0,0,7}, LeftShoulder = {0,0,-7}, RightElbow = {0,0,-8}, LeftElbow = {0,0,8}, RightWrist = {0,0,4}, LeftWrist = {0,0,-4}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {2,0,0}, LeftKnee = {3,0,0} }),
			key(1.6, { Root = {0,0.02,0}, Waist = {0.5,-5,0}, Neck = {0,-22,0}, RightShoulder = {1,0,6}, LeftShoulder = {-1,0,-6}, RightElbow = {0,0,-9}, LeftElbow = {0,0,9}, RightWrist = {0,0,4}, LeftWrist = {0,0,-4}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {3,0,0}, LeftKnee = {2,0,0} }),
			key(2.4, { Root = {0,0.04,0}, Waist = {0.2,3,0}, Neck = {-2,8,0}, RightShoulder = {0.5,0,6}, LeftShoulder = {-0.5,0,-6}, RightElbow = {0,0,-8}, LeftElbow = {0,0,8}, RightWrist = {0,0,4}, LeftWrist = {0,0,-4}, RightHip = {0,0,-2}, LeftHip = {0,0,2}, RightKnee = {2,0,0}, LeftKnee = {2,0,0} }),
			key(3.0, idle0),
		},
	},
	DeathFall = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, { Root = {10,0.1,0}, Waist = {-6,0,0}, Neck = {-10,0,0}, RightShoulder = {-120,0,22}, LeftShoulder = {-120,0,-22}, RightElbow = {0,0,-28}, LeftElbow = {0,0,28}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-16,0,-3}, LeftHip = {-10,0,3}, RightKnee = {30,0,0}, LeftKnee = {18,0,0} }),
			key(0.18, { Root = {20,0.1,0}, Waist = {-22,0,-6}, Neck = {-30,0,0}, RightShoulder = {30,0,30}, LeftShoulder = {30,0,-30}, RightElbow = {0,0,-16}, LeftElbow = {0,0,-16}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-30,0,-3}, LeftHip = {10,0,3}, RightKnee = {50,0,0}, LeftKnee = {20,0,0} }),
			key(0.42, { Root = {45,0.1,0}, Waist = {-44,6,-12}, Neck = {-34,0,0}, RightShoulder = {50,0,44}, LeftShoulder = {50,0,-44}, RightElbow = {0,0,-12}, LeftElbow = {0,0,-12}, RightWrist = {0,0,-18}, LeftWrist = {0,0,18}, RightHip = {-10,0,-4}, LeftHip = {22,0,4}, RightKnee = {70,0,0}, LeftKnee = {36,0,0} }),
			key(0.66, { Root = {55,0.1,0}, Waist = {-56,8,-14}, Neck = {-28,0,0}, RightShoulder = {64,0,54}, LeftShoulder = {62,0,-54}, RightElbow = {0,0,-8}, LeftElbow = {0,0,-8}, RightWrist = {0,0,-20}, LeftWrist = {0,0,20}, RightHip = {0,0,-4}, LeftHip = {18,0,4}, RightKnee = {66,0,0}, LeftKnee = {48,0,0} }),
			key(0.9, { Root = {60,0.1,0}, Waist = {-64,10,-14}, Neck = {-24,0,0}, RightShoulder = {72,0,60}, LeftShoulder = {70,0,-60}, RightElbow = {0,0,-6}, LeftElbow = {0,0,-6}, RightWrist = {0,0,-16}, LeftWrist = {0,0,16}, RightHip = {10,0,-4}, LeftHip = {8,0,4}, RightKnee = {58,0,0}, LeftKnee = {54,0,0} }),
		},
	},
	CoverTurn = {
		Length = 0.9, Loop = false,
		Keys = {
			key(0.0, cover0),
			key(0.2, { Waist = {20,10,0}, Neck = {-14,-6,0}, RightShoulder = {-46,0,12}, LeftShoulder = {-40,0,-16}, RightElbow = {0,0,-58}, LeftElbow = {0,0,-64}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-50,0,-3}, LeftHip = {-50,0,3}, RightKnee = {90,0,0}, LeftKnee = {90,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-30,0,0} }),
			key(0.45, { Waist = {18,26,0}, Neck = {-10,-14,0}, RightShoulder = {-46,0,12}, LeftShoulder = {-40,0,-16}, RightElbow = {0,0,-58}, LeftElbow = {0,0,-64}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-48,0,-3}, LeftHip = {-48,0,3}, RightKnee = {88,0,0}, LeftKnee = {88,0,0}, RightAnkle = {-29,0,0}, LeftAnkle = {-29,0,0} }),
			key(0.7, { Waist = {22,0,0}, Neck = {-16,0,0}, RightShoulder = {-46,0,12}, LeftShoulder = {-40,0,-16}, RightElbow = {0,0,-58}, LeftElbow = {0,0,-64}, RightWrist = {0,0,-12}, LeftWrist = {0,0,12}, RightHip = {-54,0,-3}, LeftHip = {-54,0,3}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-30,0,0} }),
			key(0.9, cover0),
		},
	},
	Sit = {
		Length = 2.4, Loop = true,
		Keys = {
			key(0.0, { Root = {0,-0.45,0}, Waist = {12,0,0}, Neck = {-4,0,0}, RightShoulder = {-24,0,12}, LeftShoulder = {-24,0,-12}, RightElbow = {0,0,-30}, LeftElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftWrist = {0,0,6}, RightHip = {-80,0,-4}, LeftHip = {-80,0,4}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }),
			key(0.8, { Root = {0,-0.44,0}, Waist = {13,0,0}, Neck = {-5,0,0}, RightShoulder = {-23,0,12}, LeftShoulder = {-23,0,-12}, RightElbow = {0,0,-32}, LeftElbow = {0,0,-28}, RightWrist = {0,0,-6}, LeftWrist = {0,0,6}, RightHip = {-81,0,-4}, LeftHip = {-79,0,4}, RightKnee = {93,0,0}, LeftKnee = {91,0,0}, RightAnkle = {-19,0,0}, LeftAnkle = {-17,0,0} }),
			key(1.6, { Root = {0,-0.46,0}, Waist = {11,0,0}, Neck = {-3,0,0}, RightShoulder = {-25,0,12}, LeftShoulder = {-25,0,-12}, RightElbow = {0,0,-28}, LeftElbow = {0,0,-32}, RightWrist = {0,0,-6}, LeftWrist = {0,0,6}, RightHip = {-79,0,-4}, LeftHip = {-81,0,4}, RightKnee = {91,0,0}, LeftKnee = {93,0,0}, RightAnkle = {-17,0,0}, LeftAnkle = {-19,0,0} }),
			key(2.4, { Root = {0,-0.45,0}, Waist = {12,0,0}, Neck = {-4,0,0}, RightShoulder = {-24,0,12}, LeftShoulder = {-24,0,-12}, RightElbow = {0,0,-30}, LeftElbow = {0,0,-30}, RightWrist = {0,0,-6}, LeftWrist = {0,0,6}, RightHip = {-80,0,-4}, LeftHip = {-80,0,4}, RightKnee = {92,0,0}, LeftKnee = {92,0,0}, RightAnkle = {-18,0,0}, LeftAnkle = {-18,0,0} }),
		},
	},
	Kneel = {
		Length = 2.4, Loop = true,
		Keys = {
			key(0.0, { Root = {0,-0.55,0}, Waist = {20,0,0}, Neck = {-8,0,0}, RightShoulder = {-30,0,14}, LeftShoulder = {-30,0,-14}, RightElbow = {0,0,-40}, LeftElbow = {0,0,-40}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-80,0,-4}, LeftHip = {-30,0,4}, RightKnee = {100,0,0}, LeftKnee = {80,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-20,0,0} }),
			key(0.8, { Root = {0,-0.54,0}, Waist = {21,0,0}, Neck = {-9,0,0}, RightShoulder = {-29,0,14}, LeftShoulder = {-29,0,-14}, RightElbow = {0,0,-42}, LeftElbow = {0,0,-38}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-81,0,-4}, LeftHip = {-29,0,4}, RightKnee = {101,0,0}, LeftKnee = {79,0,0}, RightAnkle = {-31,0,0}, LeftAnkle = {-19,0,0} }),
			key(1.6, { Root = {0,-0.56,0}, Waist = {19,0,0}, Neck = {-7,0,0}, RightShoulder = {-31,0,14}, LeftShoulder = {-31,0,-14}, RightElbow = {0,0,-38}, LeftElbow = {0,0,-42}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-79,0,-4}, LeftHip = {-31,0,4}, RightKnee = {99,0,0}, LeftKnee = {81,0,0}, RightAnkle = {-29,0,0}, LeftAnkle = {-21,0,0} }),
			key(2.4, { Root = {0,-0.55,0}, Waist = {20,0,0}, Neck = {-8,0,0}, RightShoulder = {-30,0,14}, LeftShoulder = {-30,0,-14}, RightElbow = {0,0,-40}, LeftElbow = {0,0,-40}, RightWrist = {0,0,-8}, LeftWrist = {0,0,8}, RightHip = {-80,0,-4}, LeftHip = {-30,0,4}, RightKnee = {100,0,0}, LeftKnee = {80,0,0}, RightAnkle = {-30,0,0}, LeftAnkle = {-20,0,0} }),
		},
	},
	Shrug = {
		Length = 1.2, Loop = false,
		Keys = {
			key(0.0, idle0),
			key(0.2, { Waist = {2,0,0}, Neck = {-4,0,0}, RightShoulder = {-20,0,36}, LeftShoulder = {-20,0,-36}, RightElbow = {0,0,-60}, LeftElbow = {0,0,-60}, RightWrist = {0,0,-24}, LeftWrist = {0,0,24}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(0.5, { Waist = {2,0,0}, Neck = {-6,0,0}, RightShoulder = {-24,0,40}, LeftShoulder = {-24,0,-40}, RightElbow = {0,0,-66}, LeftElbow = {0,0,-66}, RightWrist = {0,0,-28}, LeftWrist = {0,0,28}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(0.9, { Waist = {1,0,0}, Neck = {-2,0,0}, RightShoulder = {-10,0,20}, LeftShoulder = {-10,0,-20}, RightElbow = {0,0,-30}, LeftElbow = {0,0,-30}, RightWrist = {0,0,-10}, LeftWrist = {0,0,10}, RightHip = {-3,0,-2}, LeftHip = {-3,0,2}, RightKnee = {5,0,0}, LeftKnee = {5,0,0} }),
			key(1.2, idle0),
		},
	},
	Wave = {
		Length = 1.4, Loop = false,
		Keys = {
			key(0.0, idle0),
			key(0.2, { Waist = {0,6,0}, Neck = {0,-4,0}, RightShoulder = {-150,0,20}, RightElbow = {0,0,-30}, RightWrist = {0,0,-10}, LeftShoulder = {-4,0,-8}, LeftElbow = {0,0,-10}, LeftWrist = {0,0,4}, RightHip = {-2,0,-2}, LeftHip = {-2,0,2}, RightKnee = {3,0,0}, LeftKnee = {3,0,0} }),
			key(0.45, { Waist = {0,8,0}, Neck = {0,-6,0}, RightShoulder = {-150,0,40}, RightElbow = {0,0,-20}, RightWrist = {0,0,20}, LeftShoulder = {-4,0,-8}, LeftElbow = {0,0,-10}, LeftWrist = {0,0,4}, RightHip = {-2,0,-2}, LeftHip = {-2,0,2}, RightKnee = {3,0,0}, LeftKnee = {3,0,0} }),
			key(0.7, { Waist = {0,4,0}, Neck = {0,-2,0}, RightShoulder = {-150,0,-10}, RightElbow = {0,0,-40}, RightWrist = {0,0,-30}, LeftShoulder = {-4,0,-8}, LeftElbow = {0,0,-10}, LeftWrist = {0,0,4}, RightHip = {-2,0,-2}, LeftHip = {-2,0,2}, RightKnee = {3,0,0}, LeftKnee = {3,0,0} }),
			key(1.0, { Waist = {0,2,0}, RightShoulder = {-60,0,14}, RightElbow = {0,0,-20}, RightWrist = {0,0,-4}, LeftShoulder = {-4,0,-8}, LeftElbow = {0,0,-10}, LeftWrist = {0,0,4}, RightHip = {-2,0,-2}, LeftHip = {-2,0,2}, RightKnee = {3,0,0}, LeftKnee = {3,0,0} }),
			key(1.4, idle0),
		},
	},
	InspectMap = {
		Length = 2.6, Loop = true,
		Keys = {
			key(0.0, { Waist = {2,0,0}, Neck = {12,0,0}, RightShoulder = {-64,0,28}, RightElbow = {0,0,-86}, RightWrist = {0,0,-20}, LeftShoulder = {-64,0,-28}, LeftElbow = {0,0,-86}, LeftWrist = {0,0,20}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(0.9, { Waist = {2,3,0}, Neck = {14,4,0}, RightShoulder = {-62,0,30}, RightElbow = {0,0,-90}, RightWrist = {0,0,-26}, LeftShoulder = {-62,0,-26}, LeftElbow = {0,0,-82}, LeftWrist = {0,0,16}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(1.8, { Waist = {2,-3,0}, Neck = {12,-4,0}, RightShoulder = {-66,0,26}, RightElbow = {0,0,-82}, RightWrist = {0,0,-16}, LeftShoulder = {-66,0,-30}, LeftElbow = {0,0,-90}, LeftWrist = {0,0,24}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
			key(2.6, { Waist = {2,0,0}, Neck = {12,0,0}, RightShoulder = {-64,0,28}, RightElbow = {0,0,-86}, RightWrist = {0,0,-20}, LeftShoulder = {-64,0,-28}, LeftElbow = {0,0,-86}, LeftWrist = {0,0,20}, RightHip = {-4,0,-2}, LeftHip = {-4,0,2}, RightKnee = {8,0,0}, LeftKnee = {8,0,0} }),
		},
	},
} :: { [string]: Clip }

K.ClipNames = {}
for name in K.Clips do table.insert(K.ClipNames, name) end
table.sort(K.ClipNames)

function K.sample(id: string, t: number): Pose
	local clip = K.Clips[id]
	if not clip then return {} end
	if clip.Loop then
		t = t % clip.Length
		if t < 0 then t += clip.Length end
	else
		t = math.clamp(t, 0, clip.Length)
	end
	local keys = clip.Keys
	if t <= keys[1].t then return keys[1].pose end
	for i = 1, #keys - 1 do
		local a, b = keys[i], keys[i + 1]
		if t <= b.t then
			local u = (t - a.t) / math.max(b.t - a.t, 1e-4)
			u = u * u * (3 - 2 * u)
			local pose: Pose = {}
			for name, va in a.pose do
				local vb = b.pose[name] or va
				pose[name] = { va[1] + (vb[1] - va[1]) * u, va[2] + (vb[2] - va[2]) * u, va[3] + (vb[3] - va[3]) * u }
			end
			for name, vb in b.pose do
				if a.pose[name] == nil then pose[name] = { vb[1], vb[2], vb[3] } end
			end
			return pose
		end
	end
	return keys[#keys].pose
end

function K.duration(id: string): number
	local clip = K.Clips[id]
	return clip and clip.Length or 0
end

local function mixPose(a: Pose, b: Pose, alpha: number): Pose
	local pose: Pose = {}
	for name, va in a do
		local vb = b[name] or va
		pose[name] = { va[1] + (vb[1] - va[1]) * alpha, va[2] + (vb[2] - va[2]) * alpha, va[3] + (vb[3] - va[3]) * alpha }
	end
	for name, vb in b do
		if a[name] == nil then pose[name] = { vb[1], vb[2], vb[3] } end
	end
	return pose
end

-- crossfade two clips: sample each at its own time and mix the joint angles
function K.blend(idA: string, tA: number, idB: string, tB: number, alpha: number): Pose
	return mixPose(K.sample(idA, tA), K.sample(idB, tB), math.clamp(alpha, 0, 1))
end

return K

