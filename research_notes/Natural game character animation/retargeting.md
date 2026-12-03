# Retargeting motion-capture animation between humanoid skeletons (rest pose, bone roll, proportions)

Context: retargeting Quaternius / Mesh2Motion / CMU / Mixamo clips onto a custom 53-bone Rigify-style character in Blender, where the arm angle (T vs A), palm orientation, foot shape and limb lengths all differ. Research done 2026-12-01. Doc versions seen: Unreal Engine 5.8/5.9 docs (undated pages), Unity 6.6 manual, Godot 4.7 docs, MotionBuilder 2026 help, Auto-Rig Pro docs (c) 2016-2023. Formulas marked "(derived)" are my own derivations from the sourced descriptions, not quotes from a source.

## 1. Rest-pose alignment: retarget pose, characterization, local vs world-space copying

### Takeaway
Every professional tool makes the two skeletons share one pose (T-pose or a custom "retarget pose") before copying any motion, then copies each bone's change from that shared pose. Copying that change in world space, with a constant per-bone offset, removes bone-roll and axis differences. Copying raw local rotations only works when both rigs have identical rest poses and bone axes. Most twisted limbs come from mismatched rest poses or bad mapping.

### Cited Findings
- Unreal IK Retargeter: a **Retarget Pose** exists for when the reference poses differ (e.g., A-pose source, T-pose target); matching the poses improves accuracy. You can edit it bone by bone, import it from an animation frame (default frame 0) or a Pose Asset, and preview it with "Retarget Pose Blend" (0 = mesh reference pose, 1 = retarget pose) — [Unreal: IK Rig Animation Retargeting (UE 5.9 docs)](https://dev.epicgames.com/documentation/en-us/unreal-engine/ik-rig-animation-retargeting-in-unreal-engine)
- Unreal **Auto Align** builds the retarget pose automatically. **Direction** builds a direction vector from the chain hierarchy. **Local / Global Rotation Axes** match axes to the equivalent bone, which the docs warn can give nonsensical results when rotation directions differ (paraphrased). **Mesh** uses the principal axis of the vertices weighted to the bone. **Snap Character to Ground** restores the height above the floor using a grounded limb bone — [Unreal: IK Rig Animation Retargeting](https://dev.epicgames.com/documentation/en-us/unreal-engine/ik-rig-animation-retargeting-in-unreal-engine)
- Unreal's **Copy Base Pose** op copies source transforms by bone name with no retargeting. The docs list it as a way to handle rest-pose mismatches such as T-pose vs A-pose. The **Retarget Pose** op must come first in the op stack and can override the source or target pose — [Unreal: Retargeting Operation Stack (5.8)](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- MotionBuilder / HumanIK characterization requires a strict T-stance: face +Z, Y up, arms along X (left arm +X), hands flat with **palms facing the ground**, thumbs parallel to X. Feet either perpendicular to the legs with toes along Z, or continuing the leg line with toes pointing down, and **never rotated about Y**. HIK learns proportions and joint transforms from this stance. With a wrong stance, the solvers "will base all of their operations on faulty data" and produce "skewed, awkward or unexpected poses" — [Autodesk MotionBuilder 2026: Prepare a skeleton for HIK](https://help.autodesk.com/cloudhelp/2026/ENU/MotionBuilder-Character-Animation/files/Character-Animation/HIK-character-in-MotionBuilder/Set-up-an-HIK-character/GUID-0C811AED-FF4E-4D70-B388-9F790C7BB4E2.html)
- HumanIK trajectory retargeting converts the source's per-frame delta translation and rotation into the target's character space. Without this, a much smaller character gets delta translations that are far too large — [Autodesk HumanIK SDK: Retargeting Animation Trajectories](https://help.autodesk.com/cloudhelp/2016/ENU/HumanIK-SDK-Help/files/GUID-219876F6-DC2C-49A6-A58D-3DC30689D0BB.htm) (seen in a search summary, not fetched in full)
- Godot explains why matching bone names is not enough. Since Godot 4, animation transforms include the Bone Rest, so the same keys give different poses on rigs with different rests. Its humanoid profile normalizes to a T-pose, facing +Z in a right-handed Y-up system, with +Y pointing from the parent joint to the child joint. **Overwrite Axis** rewrites bone rests to this reference, which the docs call the most important sharing option. **Fix Silhouette** moves an A-pose model to the T-pose silhouette (enable it for A-pose models, leave it off for T-pose ones). It may not fix bone roll (paraphrased), and feet may need excluding through its `filter` array because of heel height — [Godot 4.7 docs: Retargeting 3D Skeletons](https://docs.godotengine.org/en/stable/tutorials/assets_pipeline/retargeting_3d_skeletons.html)
- Auto-Rig Pro Remap: when the rest poses differ (A vs T), use **Redefine Rest Pose**, then **Copy Selected Bones Rotation** on the mismatched bones (usually arms and legs) to copy their directions from the other rig, and Apply. This may fail for very different poses, so manual correction may be needed (paraphrased). Both armatures must face the same way, and object location and rotation must be zeroed. Mismatched rest poses and wrong mappings are named as the most common causes of bad results. When importing FBX, enable "Automatic Bone Orientation" to avoid odd bone axes — [Auto-Rig Pro: Remap docs](https://www.lucky3d.fr/auto-rig-pro/doc/remap_doc.html)
- Rokoko's Blender retargeter has a **"Use Pose"** setting (Rest or Current) that picks which pose is used for retargeting, and "both armatures [must be] in the same pose" — [Rokoko support: Retarget an animation in Blender](https://support.rokoko.com/hc/en-us/articles/4410463481489). Users report best results with Current pose on a frame that matches the target — [Blender Artists thread](https://blenderartists.org/t/arms-crossing-after-rokoko-retargeting-xsens-bvh-mixamo-rig-even-though-both-source-and-target/1649196). The same thread reports crossed arms persisting even after switching to Current on a T-pose frame, so the setting is not a cure-all. Rokoko's Unreal guide states that both skeletons need the same rest pose (both T or both A) — [Rokoko: UE 5.4 custom character](https://support.rokoko.com/hc/en-us/articles/29511401121809-Unreal-Engine-5-4-and-prior-Retarget-a-Rokoko-animation-to-a-Custom-Character)
- Houdini KineFX: **Rig Match Pose** conforms both skeletons in world space and stores the rest transforms. **Match Bounds** scales and translates the source to the target's bounds (leave out roots, and tails or wings). Each frame, Full Body IK computes the offset between each mapped joint pair in the rest poses and applies those offsets to the source transforms to get target goals. Sources without a T-pose get one through **Rig Stash Pose** — [SideFX Houdini: KineFX retargeting](https://www.sidefx.com/docs/houdini/character/kinefx/retargeting.html)
- Community and engine write-ups describe the general math: multiply by the inverse of the source bone's rest world transform to get the animation's change from rest in world space, apply that change to the target bone's rest world transform, then multiply by the inverse of the target parent's world transform to get back to local space — [Wicked Engine: Animation Retargeting (2022)](https://wickedengine.net/2022/09/23/animation-retargeting/) (from a search summary only; the page returned 404 when fetched). A similar per-joint form, `Tb · D · inverse(Sb) · …`, appears in [Khronos forum](https://community.khronos.org/t/skeleton-animation-retargeting-orientation-only-same-skeleton/75872) (a forum post, not a spec).

### Inferences
- **The core math (derived).** Use world rotations in the column-vector convention. `S0_i` and `T0_i` are the source and target world rest rotations of mapped bone i, taken after the target has been posed to match the source silhouette (the "retarget pose"). `S_i(t)` is the animated source world rotation.
  - World-delta copy: `T_i(t) = (S_i(t) · S0_i⁻¹) · T0_i`, which equals `S_i(t) · O_i` with a constant per-bone offset `O_i = S0_i⁻¹ · T0_i` computed once.
  - Convert to the target's local space for keying: `L_i(t) = T_parent(i)(t)⁻¹ · T_i(t)`. In Blender, the pose-bone `rotation_quaternion` is relative to the edit-bone rest, so also left-multiply by `R_rest_local_i⁻¹`, where `R_rest_local_i` is the rest local rotation of the bone relative to its parent.
  - Because `O_i` absorbs each rig's bone roll and axis convention, the source's X-down-the-bone versus the target's Y-down-the-bone (Blender) does not matter. This is why world-delta copying works when rolls differ.
- **Local-delta copy (derived).** `L_T(t) = L_T0 · (L_S0⁻¹ · L_S(t))` reapplies the source's local change about the target's local axes. It is only correct when both bones' local frames match up to a shared constant. With different rolls you must conjugate by the frame difference `C = S0_i⁻¹·T0_i` (in the parent-relative frame): `ΔL_T = C⁻¹ · ΔL_S · C`. Skipping this is the classic cause of twisted, corkscrewed limbs.
- **Why the retarget pose matters (derived).** If `T0` is the target's A-pose but the source rest is a T-pose, the world delta maps "arms horizontal" to "arms at 45°", so every arm pose is offset about 45° downward and the arms pass through the body in crossing motions. The fix is to compute `O_i` from a target pose whose bone directions match the source rest (Unreal Auto Align "Direction", Godot Fix Silhouette, ARP Copy Selected Bones Rotation), while still keying locals relative to the target's true Blender rest.
- For Mixamo and Quaternius sources, which are typically T-pose, and a Rigify-style target that is often A-pose with bent elbows: build the retarget pose on the target, not the source. That way the output plays correctly on the target's own rest.

### Gaps
- I found no official Epic page giving the exact formula Unreal's FK op uses (world vs local delta). Its docs describe behavior only.
- I could not fetch Wicked Engine's page (404) or the Blender extensions "Retarget" add-on page (403), so I could not verify their exact math or features.
- I did not verify whether current Blender (4.x/5.x) ships a built-in retargeting tool. I found no official manual page saying it does.

## 2. Bone roll / twist conventions: anatomical frames, twist bones, twist distribution

### Takeaway
Direction-based alignment fixes swing but not twist. A palm or foot that is wrong after retargeting means the two rest poses differ in twist about the bone axis, so match that twist with anatomical references such as the palm normal or the elbow and knee hinge axis. For twist bones, either leave them out of retargeting and drive them procedurally with swing-twist decomposition, or pin them.

### Cited Findings
- Unreal warns that aligning by Local/Global Rotation Axes can give nonsensical results when rotation directions differ, and offers Direction and Mesh (principal vertex axis) alignment instead — [Unreal: IK Rig Animation Retargeting](https://dev.epicgames.com/documentation/en-us/unreal-engine/ik-rig-animation-retargeting-in-unreal-engine)
- Godot's Fix Silhouette may not fix bone roll (paraphrased). Overwrite Axis unifies bone axes, but can give poor results where the original rest matters — [Godot 4.7: Retargeting 3D Skeletons](https://docs.godotengine.org/en/stable/tutorials/assets_pipeline/retargeting_3d_skeletons.html)
- HumanIK fixes twist by convention: palms facing the ground, thumbs parallel to X, and feet not rotated about Y — [MotionBuilder 2026: Prepare a skeleton for HIK](https://help.autodesk.com/cloudhelp/2026/ENU/MotionBuilder-Character-Animation/files/Character-Animation/HIK-character-in-MotionBuilder/Set-up-an-HIK-character/GUID-0C811AED-FF4E-4D70-B388-9F790C7BB4E2.html)
- Unreal's **Pole Vector Alignment** op twists a limb so the knee or elbow bend matches the source without moving the end effector. Settings are Align Alpha 0–1, Static Angular Offset (degrees) and Maintain Offset — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- Auto-Rig Pro's IK pole modes: Absolute (the real pole vector from the bone plane, for clean data), Relative: Target or Relative: Chain (for sources that break the limb plane, e.g. stretched limbs), and IK World Space (for spinning characters). Leg and arm IK fails on broken limb planes — [Auto-Rig Pro: Remap](https://www.lucky3d.fr/auto-rig-pro/doc/remap_doc.html)
- Unity Humanoid spreads twist with explicit parameters. `upperArmTwist` sets how upper-arm roll is shared between shoulder and elbow, `lowerArmTwist` between elbow and wrist, and `upperLegTwist` and `lowerLegTwist` do the same for the legs — [Unity Scripting API: HumanDescription](https://docs.unity3d.com/ScriptReference/HumanDescription.html). Unity animates humanoid bones in "muscle" space with per-muscle range limits (e.g., Head Nod and Head Tilt default to −40..40°). Translation DoF is an opt-in setting (without it, bones are animated by rotation only), and it applies only to chest, upper chest, neck, upper legs and shoulders — [Unity 6.6 manual: Muscle definitions](https://docs.unity.com/en-us/engine/current/manual/animation-section/animation-mecanim/avatar-creationand-setup/muscle-definitions)
- In practice, users report forearm twist bones behaving erratically after retargeting. Suggested fixes are to exclude twist bones from retargeting or IK, or to pin them, and one thread finds that the real cause was skin weighting that needed blending down the chain — [UE forum: twist bones wreck animations](https://forums.unrealengine.com/t/twist-bones-wreck-animations-and-my-life/781630); [UE forum: 2 bones to 4 bones on a limb](https://forums.unrealengine.com/t/ik-retargeting-2-bones-to-4-bones-on-a-limb/2225950)
- Swing-twist decomposition splits a joint rotation into a 2-DoF swing and a 1-DoF twist about the bone axis. It is described as a fundamental graphics technique — [KITRO (arXiv 2405.19833)](https://arxiv.org/pdf/2405.19833)

### Inferences
- **Build an anatomical frame for each limb bone, on both rigs, in the retarget pose (derived).**
  - Upper arm and forearm: `x = normalize(child_head − head)` (along the bone). Hinge `h = normalize(cross(upper_dir, fore_dir))`, which needs a slightly bent elbow in the rest or retarget pose. If the arm is straight, use the palm normal instead. Then `z = cross(x, h)`.
  - Hand: `x` = wrist→middle-finger base, `n` = palm normal = `normalize(cross(index_base − wrist, pinky_base − wrist))`, with the sign flipped for the left hand.
  - Thigh and shin: knee hinge from `cross(thigh_dir, shin_dir)` with a slight knee bend.
  - Foot: `x` = ankle→ball, with up = world up projected.
  - Then require the target's anatomical frame to equal the source's in world space each frame. Each frame is fixed relative to its own bone: `A_S = S0⁻¹·F_S0` and `A_T = T0⁻¹·F_T0`, where `F_S0` and `F_T0` are the world anatomical frames in the rest/retarget pose. Setting `T(t)·A_T = S(t)·A_S` gives:
    `T_i(t) = S_i(t) · O_i` with `O_i = S0_i⁻¹ · F_S0_i · F_T0_i⁻¹ · T0_i`.
    Sanity check: if the two anatomical frames coincide in the rest poses (`F_S0 = F_T0`), this reduces to the plain `O_i = S0_i⁻¹·T0_i` from section 1. Because the frames are matched in world space, this offset also absorbs swing differences (A vs T arm angle), as well as palm and roll differences. A rig with palms forward (e.g. an A-pose Rigify-style rig) and one with palms down (HIK T-stance) then line up on palm normals instead of arbitrary bone roll.
- **Twist bones (derived).** Retarget only the main bones (upper arm, forearm, hand). Then, per frame, decompose the hand's rotation relative to the forearm with swing-twist about the forearm axis `a`:
  - `twist = normalize(Quaternion(dot(q.xyz, a)·a, q.w))` and `swing = q · twist⁻¹`.
  - Give forearm twist bone k of n `slerp(identity, twist, k/(n+1))`. What the hand keeps then depends on the hierarchy:
    - **Twist segments in the chain** (hand parented under the last twist segment, as in Rigify-style DEF chains): the segments already carry part of the twist, so the hand's local rotation must be reduced to the swing plus the leftover twist fraction. The hand's world rotation must stay equal to the retargeted one.
    - **Twist bones as leaf siblings** (hand parented to the forearm, twist bones are helper leaves): the hand keeps its full retargeted rotation, and the twist bones get their fractions added on top for skinning only.
    - Getting this wrong double-counts or drops the twist and causes the broken wrist this recipe is meant to prevent. Check that the hand's world rotation is unchanged after redistribution.
  - Do the same for the upper-arm twist about the upper-arm axis, driven by the upper arm's twist relative to the clavicle.
  - Rigify's `DEF-forearm.L.001`-style segments and the 53-bone target's twist bones should not receive retargeted keys directly.
- "Broken wrist" usually means the forearm got none of the twist, so the wrist bone does a full 90–180° roll by itself. Spreading twist up the forearm as above plus correct palm-normal alignment fixes most of these cases.

### Gaps
- I found no authoritative source documenting the default values of Unity's twist parameters or the internal formula Unity uses for muscle-space normalization.
- I found no primary source on "candy-wrapper" correction specific to retargeting.

## 3. Proportions: chains, IK goals, pelvis height, foot and hand contact, root motion

### Takeaway
Copy rotations along chains (FK), scale pelvis and root translation by the ratio of hip heights, then fix the end effectors with IK. Plant the feet at scaled source positions with a floor constraint and speed-based planting, and warp stride if needed. Hands holding props get IK to the prop. Generate root motion from the retargeted pelvis, or strip it for in-place loops.

### Cited Findings
- Unreal chains are defined by a start bone and end bone, so chains with different bone counts still map. Chain names are fuzzy-matched — [Unreal: IK Rig Animation Retargeting](https://dev.epicgames.com/documentation/en-us/unreal-engine/ik-rig-animation-retargeting-in-unreal-engine)
- Unreal FK Chains, rotation modes:
  - **Interpolated** (the default): normalizes both chains by length, and each target bone takes the source rotation at the same normalized distance. Best for differing bone counts or proportions.
  - **One to One**: copies bone by bone from the root, and extra target bones stay at reference. Typically best for fingers (paraphrased).
  - **One to One Reversed**: the same, starting from the tip.
  - **None**: no rotation copy.

  Translation modes: **None** (usually the best choice, per the docs), **Globally Scaled** (source translation × the target's relative global scale), **Absolute**, **Stretch Bone Length**, and **Orient and Scale** — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8); [Unreal Python API: RetargetFKChainSettings](https://dev.epicgames.com/documentation/en-us/unreal-engine/python-api/class/RetargetFKChainSettings)
- In the current (5.8) op stack, ops are user-ordered and run top to bottom. The Retarget Pose op must be first, and Scale Source works best at the top — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8). A fixed Root → FK → IK → Post order appeared only in a search-result summary about the older, deprecated retargeter API, and I did not verify it.
- Unreal **Pelvis Motion**: translation is "scaled properly between characters of different proportions". It has Scale Horizontal and Scale Vertical, Translation and Rotation Alpha, Blend to Source Translation (per axis), and "Affect IK Horizontal/Vertical", which moves the IK goals along with the modified pelvis. Its **Floor Constraint** lowers or raises the target pelvis in proportion to relative crotch height when the source pelvis goes below or above its reference height — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- Unreal IK op settings:
  - **Blend to Source**: Translation Alpha (default 1) puts the goal at the source end-bone location. Rotation Alpha (default 0) applies the source end-bone rotation.
  - **Chain Rotation Alpha**: rotates the goal by the source end bone's world rotation.
  - **Scale Goals**: scale along the chain from its origin, roughly `g' = o + s·(g − o)` (my reading of the documented behavior).
  - **Floor Constraint**: below a falloff height, the goal height blends toward the source bone height, with the floor at Z = 0.
  - **Foot Settings**: foot plane, toes, and heel, toe, medial and lateral heights in cm, plus One-Euro-style smoothing.
  - **Speed Plant IK Goals**: below a speed threshold read from a curve, the goal holds its planted position, blending with a critically damped spring.
  - **Stride Warp**: Warp Forwards (<1 shortens strides, >1 lengthens them), Sideways Offset, and Warp Splay.
  - **Pole Vector Alignment** (see section 2).
  - **Body Intersect Goals** (experimental): moves goals to avoid clipping.
  - **Relative IK Retarget** (experimental): uses contact data baked from the source.

  — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- Unreal **Root Motion** op: either Copy From Source Root, "scaled by relative height difference", or Generate From Target Pelvis. Root height is either copied from the source or snapped to ground at Z = 0. "Rotate with Pelvis" can add unwanted rotation if the pelvis yaw is animated — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- Godot **Normalize Position Tracks** divides position values by the hips (`scale_base_bone`) height and multiplies them back by the target's `motion_scale` on playback. The docs say this reduces foot slipping between characters of different heights (paraphrased). **Remove Tracks: Unimportant Positions** keeps position tracks only on Root and Hips — [Godot 4.7: Retargeting 3D Skeletons](https://docs.godotengine.org/en/stable/tutorials/assets_pipeline/retargeting_3d_skeletons.html)
- Auto-Rig Pro: **Set as Root** retargets translation and rotation for the hips. Other bones get rotation only unless **IK** (translation plus pole, for feet and hands) or **Location** (local translation, for face) is enabled. The docs show IK feet not sliding while FK feet slide noticeably. Other features are Auto-Scale, **In Place** for looping walks and runs, and lowering the pelvis with Additive Location for different proportions. Rigify-style control rigs must have their controls switched to IK manually — [Auto-Rig Pro: Remap](https://www.lucky3d.fr/auto-rig-pro/doc/remap_doc.html)
- Expy Kit (Blender) offers "Bind to Active Armature" (constrains one armature's bones to another's), "Create Scale Offset", "Bake Constrained Actions", "Hips to Root Motion", "Rigify Game Friendly" and "Revert dots in Names". The README does not describe the internals — [Expy Kit GitHub](https://github.com/pKrime/Expy-Kit)
- Houdini handles scale with Match Bounds, then solves Full Body IK toward goals derived from the rest-pose offsets. Physical FBIK prefers sparse mappings (root, hips, ankles, shoulders, wrists, head), while FABRIK prefers dense ones — [SideFX: KineFX retargeting](https://www.sidefx.com/docs/houdini/character/kinefx/retargeting.html)
- Unity's `armStretch` sets how far arm length may stretch under IK, and `feetSpacing` sets the minimum distance between the feet — [Unity: HumanDescription](https://docs.unity3d.com/ScriptReference/HumanDescription.html)

### Inferences
- **Pelvis (derived).** With `k = hipHeight_T / hipHeight_S`, both measured from the floor in the retarget pose:
  - `pelvisPos_T(t) = k · (pelvisPos_S(t) − rootPos_S(t)) + root_T(t)`
  - `root_T(t) = k · rootPos_S(t)`, horizontally.

  This is the Godot and Unreal "scale by relative height" rule. Use leg length (hip→ankle) as `k` if the torso proportions differ a lot. A uniform `k` keeps the stride-to-leg-length ratio, which is the main cure for sliding feet.
- **Feet (derived).**
  - Foot goal: `g_T = root_T + k·(footPos_S − rootPos_S)`, with the vertical component then corrected so the sole sits on the floor: `g_T.z = footPos_S.z·k + (ankleHeight_T − k·ankleHeight_S)`. This handles different foot shapes and heel heights.
  - Lock a goal's XY while the source foot speed `|v_S| < threshold` (Unreal's Speed Planting idea), and release it with a short spring.
  - Run two-bone IK (Blender IK constraint, chain length 2, pole target computed from the source knee direction) after the FK copy.
  - Foot rotation: copy it with the world-delta formula using the foot anatomical frame, then flatten pitch and roll while planted.
- **Hands on props or weapons (derived).** Retarget the main hand normally. Parent the prop to a socket on the main hand, then IK the off hand to an off-hand socket on the prop, using Unreal's "Blend to Source" pattern in target space rather than the source's absolute hand position. Different arm lengths otherwise pull the hands apart on two-handed weapons.
- **Root motion and in-place loops (derived).** For clips that move (Mixamo without "In Place", CMU), extract root motion from the retargeted pelvis's ground projection (Unreal's "Generate From Target Pelvis" / Expy Kit's "Hips to Root Motion"), then make the loop by subtracting the linear trend of the pelvis XY over the cycle. For Relic Engine, which plays clips in place, the pelvis XY trend should be stripped and the travel speed recorded as `stride_length·k / cycle_time` to drive locomotion speed. Otherwise the feet slide.
- Recommended order (matching Unreal's op order): retarget pose → scale source → pelvis → FK chains (Interpolated for spine and neck, One-to-One for fingers, world-delta per bone) → twist redistribution → IK goals (feet: planting and floor; hands: props) → pole alignment → root motion and in-place → bake.

### Gaps
- Epic gives no exact formulas for Stretch Chains (uniform or non-uniform), Pin Bones modes or Speed Plant internals, so the formulas above are reconstructions.
- I did not fetch Mesh2Motion's own documentation, and a search found no page describing its bone mapping or retargeting.

## 4. Hands and fingers; avoiding broken wrists; tool and paper overview

### Takeaway
Retarget fingers one-to-one with per-joint world-delta offsets from a matched flat-hand pose (palms aligned by palm normal). Get wrist orientation from the source hand's world rotation (FK copy or Chain Rotation Alpha) with twist spread up the forearm. Most "broken wrist" and "wrong hand" cases come from a rest pose with a mismatched palm or twist, not from the clip itself.

### Cited Findings
- Unreal recommends One to One rotation mode for fingers. Extra target bones stay at their reference pose — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- HIK characterization requires flat hands, palms down, and thumbs parallel to X. This is the shared hand rest all characterized rigs agree on — [MotionBuilder 2026: Prepare a skeleton for HIK](https://help.autodesk.com/cloudhelp/2026/ENU/MotionBuilder-Character-Animation/files/Character-Animation/HIK-character-in-MotionBuilder/Set-up-an-HIK-character/GUID-0C811AED-FF4E-4D70-B388-9F790C7BB4E2.html)
- Unreal's IK "Chain Rotation Alpha" rotates the hand or foot goal by the source end bone's world rotation, and "Blend to Source Rotation Alpha" defaults to 0 — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- Unreal's **Filter Bones** op (a One Euro filter with Min Frequency, Responsiveness 0.3–0.8, and a Velocity Cutoff of 15–30 Hz kept below Nyquist) is available to smooth jittery mocap bones such as fingers and wrists — [Unreal: Retargeting Operation Stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
- Tool landscape:
  - **Unreal IK Retargeter**: chains, op stack, IK goals — [Unreal op stack](https://dev.epicgames.com/documentation/en-us/unreal-engine/retargeting-operation-stack-in-unreal-engine-5-8)
  - **Unity Humanoid**: muscle space, twist distribution parameters — [Unity HumanDescription](https://docs.unity3d.com/ScriptReference/HumanDescription.html)
  - **HumanIK**: strict T-stance characterization — [MotionBuilder 2026](https://help.autodesk.com/cloudhelp/2026/ENU/MotionBuilder-Character-Animation/files/Character-Animation/HIK-character-in-MotionBuilder/Set-up-an-HIK-character/GUID-0C811AED-FF4E-4D70-B388-9F790C7BB4E2.html)
  - **Houdini KineFX**: match pose and FBIK — [SideFX](https://www.sidefx.com/docs/houdini/character/kinefx/retargeting.html)
  - **Auto-Rig Pro Remap**: redefine rest, IK poles, In Place — [ARP Remap](https://www.lucky3d.fr/auto-rig-pro/doc/remap_doc.html)
  - **Rokoko**: Use Pose Rest or Current — [Rokoko support](https://support.rokoko.com/hc/en-us/articles/4410463481489)
  - **Expy Kit**: constraint binding, hips to root motion — [Expy Kit](https://github.com/pKrime/Expy-Kit)
  - **Godot**: rest fixer, overwrite axis, hip-normalized positions — [Godot 4.7](https://docs.godotengine.org/en/stable/tutorials/assets_pipeline/retargeting_3d_skeletons.html)
- **Blender native building blocks** (from the Blender manual bundled with the Blender MCP; online equivalents linked):
  - **Copy Rotation** has a Mix mode: Replace, Add, **Before Original** (as if the owner were a child of the target), or After Original. The Offset option is legacy and deprecated because it does not work correctly with multiple axes. It also has Target/Owner space options — [Blender manual: Copy Rotation](https://docs.blender.org/manual/en/latest/animation/constraints/transform/copy_rotation.html)
  - **Copy Transforms** has Before Original Full / Aligned / Split Channels, plus Remove Target Shear — [Blender manual: Copy Transforms](https://docs.blender.org/manual/en/latest/animation/constraints/transform/copy_transforms.html)
  - **Bake Action** with **Visual Keying** keys the final transforms with constraints applied. It can also Clear Constraints, Overwrite Current Action, and Clean Curves — [Blender manual: Bake Action](https://docs.blender.org/manual/en/latest/editors/nla/editing/strip.html)
- Research: Aberman et al., "Skeleton-Aware Networks for Deep Motion Retargeting" (ACM TOG 39(4), SIGGRAPH 2020). It pools homeomorphic skeletons to a shared "primal skeleton" and retargets through a shared latent space without paired data — [arXiv 2005.05732](https://arxiv.org/abs/2005.05732). Later work such as Motion2Motion uses sparse bone correspondences for cross-topology transfer — [arXiv 2508.13139](https://arxiv.org/html/2508.13139v1). These are research methods and are not needed for a same-topology humanoid pipeline.

### Inferences
- **Fingers (derived).** Pose both hands flat (fingers straight, palms aligned by palm normal, thumbs matched by the thumb's own anatomical frame), compute `O_i` per finger joint, and use `T_i = S_i·O_i`. If the source has 3 phalanges and the target 3, use one-to-one. If counts differ, use the Interpolated idea per finger. The thumb needs its own frame because its rest orientation differs most between rigs.
- Sources with no finger animation (some CMU and Quaternius clips) should leave target fingers at a relaxed hand pose rather than the flat rest pose.
- **Wrist checklist (derived).**
  1. Align palm normals in the retarget pose.
  2. Copy the hand's world-delta.
  3. Split the forearm-relative twist and spread it over the forearm twist bones.
  4. Clamp the residual wrist swing to roughly ±80° flexion and ±30° deviation as a sanity check.
  5. If a prop is held, let IK to the prop own the hand.
- **Blender recipe for `T = S·O` without writing math (derived).**
  1. Pose the target in the retarget pose matching the source rest.
  2. For each mapped bone, add a helper bone parented to the *source* bone, with the target bone's current world orientation and head position. A child with a constant local offset follows `S(t)·O` exactly.
  3. Give each target bone a Copy Rotation (or Copy Transforms for the hips) constraint targeting its helper in World Space with Mix = Replace.
  4. Bake Action with Visual Keying and Clear Constraints.
  5. Add IK (feet and props) before baking, or as a second pass.

  I believe this is the "offset bone" approach constraint-based add-ons use, but I did not verify it from their source code.
- Validation idea for this project (derived): after retargeting, measure per frame the foot-slide distance while planted, the palm-normal angle error versus the source, and the knee and elbow hinge-axis angle error. Any frame where the error is over about 20° points to a rest-pose or frame mismatch rather than the clip.

### Gaps
- I found no primary source giving professional anatomical wrist limits for retargeting. The ±80/±30 figures above are rough anatomical estimates, not sourced.
- I did not search for GDC talks or theorangeduck.com articles on retargeting (out of tool-call budget).
- Assumptions, not verified here: that Mixamo, Quaternius and Mesh2Motion clips are usually T-pose, and that a Rigify-style custom character is often A-pose with palms forward. Check the actual rest poses with the project's GLB inspector before choosing which side to re-pose.
