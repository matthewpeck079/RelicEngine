# Runtime character-animation architecture in AAA third-person games, and how a solo dev can build it

Research date: 2026-12-01. Source dates are given inline. Most primary AAA material (GDC slides and videos) sits behind the GDC Vault or in huge downloads. Where only the session listing or press coverage could be reached, that is said, and the details come from Daniel Holden's articles and code (theorangeduck.com, Ubisoft La Forge) and from Epic's documentation.

Overall pipeline (my own inference, put together from the sources below; no single source states it), in order each frame:
1. Gameplay simulation: a capsule moved by input through a critically damped spring. This produces a desired velocity and a future trajectory.
2. Pose source: a blend tree or state machine, or motion matching, which picks or blends clips in local space.
3. Transition smoothing: crossfade, or inertialization / dead blending.
4. Layers: upper-body masked layers, additive layers (breathing, lean, aim offset).
5. Root reconciliation: character entity versus simulation object, with clamping and adjustment.
6. Procedural pass: foot locking with two-bone IK, look-at spread over the spine, hand IK onto props, joint-limit projection.
7. Optional physics layer: Naughty Dog's physics on top of animation, or Rockstar's Euphoria.

---

## 1. Pose representation and blending (local space, nlerp vs slerp, blend trees and spaces, phase sync)

### Takeaway
Store and blend poses as per-joint local (parent-relative) translation and rotation quaternions. Blend rotations with nlerp, after a shortest-path sign fix. Keep locomotion clips in sync by normalized phase or by foot markers, so that blending walk and run never mixes a left-foot plant with a right-foot plant.

### Cited Findings
- **nlerp vs slerp.** Slerp needs 4 trig evaluations and gives constant angular velocity. Nlerp needs one lerp and one normalize, which is cheap with SIMD rsqrt, and follows the same shortest arc at non-uniform speed. Nlerp's maximum angle error is about 8.15° over the full input range and about 0.91° when the inputs are within 90° of each other. A polynomial correction of t (t' ≈ K(d,t)(t−1)(t−0.5)t + t, with d = dot(q0,q1)) cuts this to about 0.04° and about 0.004°. The article notes that non-uniform velocity matters less in animation, because keys are sampled data anyway. — [Kapoulkine, "Approximating slerp", zeux.io, 2015-07-23](https://zeux.io/2015/07/23/approximating-slerp/)
- **Double cover.** If dot(q0,q1) < 0, negate one input, otherwise the blend takes the long way round. — [Kapoulkine 2015](https://zeux.io/2015/07/23/approximating-slerp/)
- **Unrolling clip data.** Remove sign flips from clip data by flipping each quaternion whose dot product with the previous frame is negative. Express rotations relative to a meaningful reference pose (`quat_inv_mul(reference_rotation, rotation)`) rather than identity. — [Holden, "Joint Limits", theorangeduck.com, 2021-11-06 (printed 06/11/2021; the site uses day/month)](https://theorangeduck.com/page/joint-limits)
- **Sync groups (Unreal).** Sync groups keep related animations' lengths and playback aligned during a blend, so that walk-to-run blends don't drift foot plants. The animation with the highest blend weight is the leader. Sync markers (foot-contact notifies) are reused across clips. Marker-based sync is used automatically when the clips in a group share markers, and otherwise falls back to length (normalized-time) sync. — [Epic, "Animation Sync Groups" docs (UE5, undated page)](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-sync-groups-in-unreal-engine)
- **Known edge cases.** UE forum users report pops when a blend space passes a sync marker (it only syncs correctly between markers), and marker sync misbehaving on montage blend-outs and non-looping leaders. — [UE forums thread](https://forums.unrealengine.com/t/blendspace-does-not-correctly-synchronize-when-using-syncmarkers-in-samples/2704885); [UE forums "Animation pops when using Sync Groups"](https://forums.unrealengine.com/t/animation-pops-when-using-sync-groups/1565718)
- **Paragon (Epic, Laurent Delayen, nucl.ai 2016).** A shared locomotion template, sync markers in blend spaces, and reverse root motion for starts, stops and pivots. Stride/speed warping scales foot placement instead of changing playback rate, and slope warping rotates foot targets by the ground normal. — [Delannoy, "Most inspiring game animation tech talks of 2016", Game Developer, 2017-01-24](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- **History (Clavet's framing).** Simple state machines led to blend trees, then motion graphs, then motion fields, which is the progression that led to motion matching. — [Delannoy 2017](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)

### Inferences
- **Why local space.** Blending parent-relative rotations keeps bone lengths intact automatically (translations are usually constant), and it keeps a child's motion attached to its parent. Blending world or model-space rotations and then converting back can twist children whenever two parents disagree. Model space is kept for specific additive cases (see section 2).
- **N-way blends (2D blend space, 3 or 4 samples).** Use a weighted sum of quaternions, each first sign-aligned to a reference such as the highest-weight sample, then normalize once. This is the multi-way form of nlerp. It is order-independent, which chained slerps are not. Translations and scales are plain weighted sums.
- **1D blend space (speed).** Choose 2 neighbours by speed and set w = (speed − s0)/(s1 − s0). For a 2D space (speed × direction, or strafe X/Y), use triangulation (barycentric) or bilinear weights on a grid.
- **Phase sync without markers.** Advance one normalized phase p in [0,1) at rate Σ wᵢ/durationᵢ (cycles per second, blended) and sample every clip at p·durationᵢ. This only works if every loop starts on the same foot contact, so author or trim the clips that way. Marker sync generalizes this per segment, from marker to marker.
- **Stride matching to speed.** Pick blend weights so the blended root speed equals the requested speed. Any leftover mismatch goes into playback rate (keep it within a small range; ±15–20% is an untested starting guess) or into stride warping (scaling foot IK targets along the motion direction), which is Paragon's approach.
- **Relic Engine.** `Game/CharacterRig.cs` already keeps a `phase`, `cycleRate`, `moveAmt` and `runAmt`, plus foot locking. That is the procedural equivalent of a phase-synced 1D speed blend. With mocap clips, the step up is sampling them at the shared phase and nlerping per joint.

### Gaps
- No primary Naughty Dog, Rockstar or Ubisoft source was found that states the exact quaternion blend math in their engines. Game Engine Architecture (Gregory), which covers this, was not reachable online and is not cited.
- No source found for how Ghost of Tsushima or Tomb Raider structure blend trees.
- The case for blending in local space, and the blend tree and blend space weight maths, rest on inference only. No primary source on these was reached.

---

## 2. Layered and additive animation (masks, additive deltas, aim offsets)

### Takeaway
An additive clip stores per-joint deltas from a reference pose. These are applied on top of whatever the base layer produces: rotation = base ⊗ delta in local space, or in mesh space for aim. Aim offsets are a 2D yaw/pitch blend space of mesh-space additive poses laid over a neutral aim pose. Upper-body layers are per-bone weight masks applied when blending a second pose over the base.

### Cited Findings
- **Layers in Naughty Dog's engine.** Naughty Dog's character pipeline (Uncharted: Drake's Fortune) used animation layers for independent actions such as moving, breathing and facial animation, blended together into the final pose. Look-at and aim used procedural IK on the neck and spine joints. (From a search snippet; the deck itself was not opened.) — [Naughty Dog, "Creating a Character in Uncharted: Drake's Fortune" (SlideShare)](https://www2.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- **Additive reference pose.** An additive is stored as an offset from a reference pose. In Unreal it defaults to the skeleton's import pose (T- or A-pose), or can be any chosen animation and frame. An additive with zero offset is the identity. — [UE forums, "In additive animations, what pose is the additive offset taken from?"](https://forums.unrealengine.com/t/in-additive-animations-what-pose-is-the-additive-offset-taken-from/19161); [UE forums, "LS ref pose and Additive Identity pose"](https://forums.unrealengine.com/t/what-is-ls-ref-pose-and-additive-identity-pose-for/478394.md)
- **Computing the delta in local space.** Computing and applying additive deltas in local space was confirmed to work in a practitioner thread (Houdini KineFX). Unreal has a separate path that accumulates a mesh-space rotation additive into a local pose, and that function does not normalize rotations. — [SideFX forum](https://www.sidefx.com/forum/topic/98956/lofi); [UE API FAnimationRuntime::AccumulateMeshSpaceRotationAdditiveToLocalPose](https://dev.epicgames.com/documentation/unreal-engine/API/Runtime/Engine/FAnimationRuntime/AccumulateMeshSp-?lang=en-US)
- **Aim offsets (Unreal).** An Aim Offset is a blend space whose samples are additive, applied over a base pose (usually a neutral aim-forward pose) and driven by yaw and pitch. Samples must be Mesh Space additive, so that rotations move the same way whatever each bone's parent orientation is. Local-space additive breaks when the character leans: the "aim up" pose is skewed. Each sample's base pose is a selected frame of the base animation, Ref Frame Index 0. The doc's example grid is 5×3 = 15 poses: three rows (up, a horizontal row containing the base, and down), with five columns covering left, right and behind variants. The doc says the number of poses needed depends on the character's motions. Advice: limit extreme yaw to stationary states, or use the aim offset for pitch only and let body rotation handle yaw. — [Epic, "Aim Offset" docs (UE5, undated page)](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)

### Inferences
- **Additive math (local space, column-vector convention).** For each joint:
  - Bake: Δq = inverse(q_ref) ⊗ q_clip and Δt = t_clip − t_ref.
  - Apply: q = q_base ⊗ slerp(identity, Δq, w), then normalize, and t = t_base + w·Δt.
  - Multiply in the same order in bake and apply. Swapping the order is the classic bug.
- **Mesh-space additive (aim).** Bake Δq_ms = Q_clip_ms ⊗ inverse(Q_ref_ms) from the model-space rotations. At runtime, compute the base pose's model-space rotations, pre-multiply each joint by its weighted Δq_ms, then convert back to local space (q_local = inverse(Q_parent_ms) ⊗ Q_ms). This costs an FK pass, which is why it is kept for aim.
- **Upper-body mask.** Use a per-joint weight array (0 below the spine, ramping 0.3 → 0.6 → 1.0 up the spine joints, 1 for the arms) and blend per joint: q = nlerp(q_base, q_upper, mask[j]·layerWeight). A ramp avoids a visible kink at the waist. Lower-body locomotion plus upper-body action (reload, carry, gesture) is the standard use.
- **Recoil.** Recoil works well as a short additive clip, or as a procedural spring added in mesh space to the hand or weapon bone, then hand IK. This keeps recoil independent of locomotion.
- **Relic Engine.** Per-joint weights and the delta formula are a few dozen lines. A 3×3 (9-pose) aim grid is the smallest useful set. If the rifle hold needs to aim up and down while walking, this is the piece to add.

### Gaps
- No primary source found for the exact layer stack of Uncharted 4, TLOU2, RDR2 or Ghost of Tsushima. The Drake's Fortune deck is the only Naughty Dog layering source reached.
- Unreal's exact multiplication order for local additives was not confirmed from engine source.

---

## 3. Transitions: crossfade vs inertialization vs dead blending

### Takeaway
A crossfade evaluates both clips for the whole blend. Inertialization (Bollo, Gears of War 4, GDC 2018) evaluates only the destination and adds a decaying offset recorded at the switch, which halves the cost and keeps the motion responsive. A solo dev can build the spring version (Holden 2021) or dead blending (Holden 2023) as a small, self-contained piece of code.

### Cited Findings
- **Gears of War.** David Bollo (Microsoft) presented "Inertialization: High-Performance Animation Transitions in Gears of War" at GDC 2018, with the math for vector and quaternion values. — [GDC Vault 1025165](https://gdcvault.com/play/1025165/Inertialization-High-Performance-Animation-Transitions)
- **Why Gears used it.** Traditional blending evaluates both the source and target states, which roughly doubles cost. Gears of War 4 removed blended transitions and handled transitions as a post-process. (From search snippets; neither page was opened.) — [Game Developer video page](https://gamedeveloper.com/art/video-high-performance-animation-transitions-in-i-gears-of-war-i-); see also [SIGGRAPH history "High Performance Animation in Gears of War 4"](https://history.siggraph.org/?p=84136)
- **Bollo's curve (secondary source).** Per a 2026 secondary paper, Bollo's method fits a fifth-order (quintic) polynomial that matches the offset's position and velocity and enforces zero jerk. It can overshoot, which is partly fixed by setting the projected velocity to zero when it would carry the value further from the target. — [arXiv 2602.21702, "Half Pound Filter for Real-Time Animation Blending" (2026)](https://arxiv.org/html/2602.21702)
- **Spring inertialization (Holden).** On transition, record offset = (source + previous offset) − destination for position and velocity. Each frame, decay the offset to zero with a critically damped "decay spring" parameterized by halflife, and output = input + offset. It is cheap, especially when all bones share one halflife and dt. Downsides: no fixed duration, and it can overshoot. For quaternions, the spring article's approach converts the quaternion difference to scaled angle-axis (angular velocity) so the spring terms apply. — [Holden, "Spring-It-On: The Game Developer's Spring-Roll-Call", 2021-03-04](https://theorangeduck.com/page/spring-roll-call)
- **Dead blending (Holden, 2023-02-25).** On transition, store the current pose and velocity (finite differences are fine). Extrapolate the source forward (`ext_x += ext_v * dt`) while decaying its velocity (`x * negexp(ln2 * dt / halflife)`), and crossfade with `lerp(ext, dest, smoothstep(t / blendtime))`. Rotations are extrapolated with angular velocity and blended with slerp. Only the current pose and velocity are needed, and the output always lies between the extrapolated source and the destination.
  - Pitfalls: linear extrapolation gives extreme poses or over-rotation at about 0.2 s blend times. Shortest-path side-switching pops, fixed by storing the blend direction at the transition. Destination detail gets damped ("mushiness"), and feet can slide.
  - A learned extrapolator (2 layers × 128 hidden units, about 300 KB, about 30 µs per frame) handles long blends.
  — [Holden, "Dead Blending", 2023-02-25](https://theorangeduck.com/page/dead-blending)
- **Unreal's version.** Unreal's motion matching node exposes "Use Inertial Blend" with blend time, blend profile and curve mode (Linear, Ease In/Out), plus a blend stack (Max Active Blends). — [Epic, "Motion Matching in Unreal Engine" (UE 5.9 docs)](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)

### Inferences
- **Solo-dev recommendation.**
  - Start with per-joint spring inertialization in local space. Positions use vector offsets. Rotations use offset = log(q_src_with_old_offset ⊗ inverse(q_dst)) as scaled angle-axis, offset angular velocity = ω_src − ω_dst, decay both, and output q = exp(offset) ⊗ q_dst.
  - Also inertialize the root (hips) and keep root displacement separate.
  - The halflife is the only knob. 0.05–0.1 s is an untested starting guess; no source gives a number.
- **Choosing between them.** Dead blending is simpler when the destination's velocity is unknown or the destination keeps changing, for example motion matching jumping every few frames. Inertialization is better at preserving destination detail.
- **Velocities.** Both need per-joint velocities. Store the previous frame's local pose and difference them; in a deterministic 1/60 s engine this is exact and replay-safe.
- **Pitfall.** Re-triggering a transition mid-blend must carry the current offset forward, which is exactly the "+ previous offset" term above. Otherwise it pops.

### Gaps
- Bollo's exact quintic coefficients and his clamp rules (for example, limiting the blend time from x0/v0) could not be verified from the slides. The GDC Vault page was reachable but the content is behind the video. Implementers should use the slides directly or Holden's spring version.

---

## 4. Motion matching (For Honor, TLOU2, Learned MM, UE5)

### Takeaway
Motion matching replaces hand-built blend trees with a nearest-neighbour search over every frame of a mocap database. Each frame gets a small feature vector (foot positions and velocities, hip velocity, a few future trajectory points and directions). The search runs every few frames and transitions are inertialized. A minimal version is within one person's reach (a modest amount of code); Holden's MIT-licensed raylib C++ demo is a direct reference. The hard part is the data (long unstructured mocap takes covering every speed and turn), not the code.

### Cited Findings
- **For Honor (Simon Clavet, Ubisoft Montreal, GDC 2016 "Motion Matching and The Road to Next-Gen Animation").** Confirmed by the GDC Vault listing. — [GDC Vault 1022985](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road)
- **Clavet's method (nucl.ai 2016 version, as reported).**
  - Each candidate frame gets a cost from pose similarity, velocity similarity, and how well the frame's upcoming motion matches a desired future trajectory. The lowest cost wins.
  - World context (walls, narrow paths) biases the predicted trajectory, so planted turns get chosen.
  - Cost weights trade responsiveness against fluidity and smoothness, and can be tuned by animators.
  - A kd-tree speeds up the search. Only a few bones need matching: mainly the feet, plus the weapon in For Honor.
  - Foot-lock heuristics use foot velocity and ground proximity.
  - Trajectory error is corrected by sliding the character, sometimes with foot IK, not by time-scaling.
  - Quote: "Let's just directly markup the mocap with the controller inputs that should trigger the moves."
  - Michael Büttner (Ubisoft Toronto, nucl.ai 2015) gave the first public AAA motion matching talk.
  — [Delannoy, Game Developer, 2017-01-24](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- **For Honor's mocap.** A search summary of press coverage said the For Honor team held weekly mocap sessions to fill gaps in the data. This came from a search snippet with no page opened, so treat it as unverified. — [DualShockers (listed in results, not opened)](https://www.dualshockers.com/ubisoft-introduces-motion-matching-the-first-step-to-next-gen-animation/)
- **TLOU2.** "Motion Matching in The Last of Us Part II" (GDC 2021, Michal Mach, Lead Animator, and Maksym Zhuravlov, Principal Gameplay Animator). Naughty Dog describes switching to the "at that time pretty experimental" motion matching and a development arc of enthusiasm, then frustration, then fear, solved with "many clever solutions". The slide deck is a 3.8 GB download and was not read. — [Naughty Dog blog, "Naughty Dog at GDC 2021"](https://www.naughtydog.com/blog/naughty_dog_at_gdc_2021); [GDC Vault 1027118](https://gdcvault.com/play/1027118/Motion-Matching-in-The-Last)
- **Learned Motion Matching (Holden et al., Ubisoft La Forge; blog 2020-07-30).**
  - Matching features: foot positions, foot velocities, hip velocity, and a few future trajectory samples (position and direction).
  - The search runs "every few frames", with transitions "say 5 times per second".
  - Short crossfade or inertialization, then foot locking and IK.
  - With 47 extra hand and finger joints and about 30 extra locomotion styles, the MM database exceeds 500 MB (590 MB controller cited). The learned version (Decompressor + Stepper + Projector networks) is about 17 MB, or about 8.5 MB quantized to 16-bit, about 70× smaller.
  — [Ubisoft La Forge, "Introducing Learned Motion Matching", 2020-07-30](https://www.ubisoft.com/en-us/studio/laforge/news/6xXL85Q3bF2vEj76xmnmIu/introducing-learned-motion-matching)
- **Holden's demo (2021-09-23).**
  - The search matches the simulation object's future trajectory relative to the character entity, so drift self-corrects (animations that speed up or slow down get picked).
  - Simulation object: a capsule whose desired velocity comes from input through a critically damped spring, with separate forward, side and back speeds. Run: about 4, about 3 and about 2 m/s. Walk: 1.75, 1.5 and 1.25 m/s. Trajectories are 1 s.
  - The "simulation bone" is generated by projecting an upper-spine bone to the ground and smoothing with a Savitzky-Golay filter. Facing comes from the projected hip forward. This works best on long takes that start and end standing.
  - Data was augmented by speeding up 10% and mirroring.
  - Sync options: character locked to simulation (slides), simulation locked to character (sluggish), clamping (max distance and angle), or adjustment. Adjustment uses a damper toward the simulation, capped at `max_adjustment_ratio` (0.5) × speed × dt to avoid sliding during plants.
  — [Holden, "Code vs Data Driven Displacement", 2021-09-23](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- **Holden's demo code.** C++ with raylib and raygui (Windows Makefile, optional WASM build), MIT-licensed. The search is in `database.h`, plus `spring.h` and `quat.h`, and Python training scripts for the LMM networks. It uses the Ubisoft LAFORGE dataset, which is CC BY-NC-ND 4.0, so it can't be shipped in a commercial game. — [github.com/orangeduck/Motion-Matching](https://github.com/orangeduck/Motion-Matching)
- **Unreal 5 (Pose Search plugin, UE 5.9 docs).**
  - The schema holds Trajectory and Pose channels; the default pose bones are foot_l and foot_r. The example weights are Trajectory 3.0 and Pose 1.0, normalized automatically by a "Normalize" data preprocessor.
  - Databases hold sequences, composites or blend spaces, with root motion required.
  - Search modes: Brute Force, PCA + KD-tree, and VP-tree (experimental).
  - Tuning knobs: Continuing Pose Cost Bias, Looping Cost Bias, Search Throttle Time, Pose Jump Threshold Time and Pose Reselect History.
  - Mirror Data Table, inertial blending, and pose history (which generates the trajectory).
  - The docs advise few channels and samples, since each adds cost. The Game Animation Sample ships a fully built MM locomotion setup.
  — [Epic, "Motion Matching in Unreal Engine"](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- **Other open implementations.** O3DE has a documented open-source motion matching implementation. — [O3DE blog, "Motion Matching in O3DE"](https://docs.o3de.org/blog/posts/blog-motionmatching/)

### Inferences
- **Minimal feature vector**, drawn from the LMM description; the dimension counts are my arithmetic, not a source. Each frame, in the character's root space:
  - Left and right foot positions (6 numbers).
  - Left and right foot velocities (6).
  - Hip velocity (3).
  - Future trajectory 2D positions at +0.33, +0.67 and +1.0 s (6).
  - Future trajectory 2D facing directions at those times (6).
  - That is 27 floats. Normalize each feature group by its standard deviation times a user weight.
- **Cost.** An illustrative estimate, not measured: a brute-force L2 search over a hypothetical 30k frames × 27 floats is about 0.8M float operations per search, likely sub-millisecond, run every 0.1–0.2 s. An AABB or kd-tree is optional for a solo-scale database.
- **Continuity.** Skip a search if the current frame plus a small bias is already best. Forbid frames within about 0.2 s of the current one, and the last few frames of a take (so there is room to play forward).
- **What it costs a solo dev.** The code is easy. The cost is mocap: you need "dance card" coverage of starts, stops, turns at many angles, plants, strafes and speed changes, for each stance. Without your own capture, licensing is the blocker; the LAFORGE dataset is non-commercial.
- **Fit for this project.** For a story game (not a gameplay-loop game) with one main character, a phase-synced blend space, inertialization and foot IK will likely give most of the quality for much less effort (a judgement, not measured). Motion matching pays off once there are many authored transitions (turn-in-place, starts and stops at angles).
- **AAA-scale only:** Learned Motion Matching (neural network training), multi-hundred-MB databases, weekly mocap shoots, motion matching for every NPC type (TLOU2), and GPU search.

### Gaps
- TLOU2's specific feature set, how it was combined with state machines and procedural layers, and its data volume were not reachable (deck download too large or not accessible).
- Clavet's GDC 2016 slides were not reached directly; details come from a nucl.ai-era summary.
- UE's Game Animation Sample size and animation count are not stated in the docs.
- The UE docs do not say in which engine version Motion Matching became production-ready.

---

## 5. Procedural layers (foot IK and locking, look-at, recoil, hand IK, full-body IK; Naughty Dog and Rockstar)

### Takeaway
AAA games play mocap and then correct it procedurally. Foot locking plus two-bone IK keeps planted feet still. Look-at is spread across spine, neck and head within joint limits. Hands are IK'd onto weapons and props. A physics layer adds momentum: Naughty Dog's physics animation in Uncharted 4, and Rockstar's Euphoria for hit and collision reactions in RDR2. Everything except Euphoria-style active ragdolls is solo-feasible.

### Cited Findings
- **Two-bone IK (Holden, 2017-01-18).** Compute in world space.
  - Clamp the hip-to-target distance to [eps, l_ab + l_cb − eps].
  - Get the current interior angles with acos(clamp(dot, −1, 1)) and the desired angles from the law of cosines.
  - Rotate hip and knee about the chain-plane normal, converted into each joint's local frame with the inverse global rotation and right-multiplied onto the local rotations. Then swing the hip about cross(c−a, t−a).
  - Use a reference "knee forward" vector d (cross(c−a, d)) instead of cross(c−a, b−a) to avoid pops when the leg is nearly straight. Recompute FK before the axes are used.
  — [Holden, "Simple Two Joint IK", 2017-01-18](https://theorangeduck.com/page/simple-two-joint)
- **Foot locking (Holden demo).** Lock the contact position while a foot is planted and release it when contact ends. An unlock radius releases the lock if the animation drifts too far. Inertialize the lock and unlock transitions, pin the foot with two-joint IK, and add toe bending and ground-penetration fixes. Treat it as a last resort, because bad locking looks worse than slight sliding. — [Holden 2021](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- **For Honor.** Foot locks came from foot velocity and ground-proximity heuristics, and trajectory error was fixed by sliding plus foot IK. — [Delannoy 2017](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- **Paragon (UE4).** Slope warping rotates foot IK targets by the ground normal, and stride warping scales foot placement. — [Delannoy 2017](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- **Naughty Dog look-at and aim.** Procedural IK on neck and spine joints, with independent actions on layers. — [Naughty Dog, Drake's Fortune deck](https://www2.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- **Look-at within joint limits.** Procedural look-at can use joint limits so the spine exhausts its range before the head turns (an application listed in the joint-limits article). — [Holden, "Joint Limits"](https://theorangeduck.com/page/joint-limits)
- **Uncharted 4 physics layer.** "Physics Animation in Uncharted 4" (GDC 2017, Michal Mach): Naughty Dog "chose to take a risky step and experiment with adding a layer of physics simulation on top of their gameplay animation for added fluidity and momentum." — [GDC Vault 1024087](https://gdcvault.com/play/1024087/Physics-Animation-in-Uncharted-4); [GDC news](https://www.gdconf.com/news/see-naughty-dog-deconstruct-uncharted-4s-physics-animation-gdc-2017)
- **RDR2 and Euphoria.** Rockstar technology director Phil Hooker: "We use Euphoria specifically to enhance the physics-based reactions of both humans and animals and have really evolved it on Red Dead Redemption 2" (examples include collisions such as running a horse into trees or vehicles). Euphoria is NaturalMotion's middleware, based on Dynamic Motion Synthesis and integrated into RAGE. A GTA IV-era critique noted visible blending between Euphoria reactions and scripted animation cycles. — [Wccftech citing VG247](https://wccftech.com/rockstar-euphoria-evolved-rdr2/); [Wikipedia, Euphoria (software)](https://en.wikipedia.org/wiki/Euphoria_(software))
- **Physics-based characters (research).** DReCon (Ubisoft La Forge) is "data-driven responsive control of physics-based characters" (the page was not opened; its title only). It is research-grade. — [Ubisoft La Forge, DReCon](https://www.ubisoft.com/en-us/studio/laforge/news/VjEIwquaIyEZZSw5RZI0V/drecon-datadriven-responsive-control-of-physicsbased-characters)

### Inferences
- **Order of the procedural pass** (after all blending and inertialization, in local space → FK):
  1. Root/pelvis offset: lower the pelvis by the larger of the two foot-ground deltas, smoothed with a spring.
  2. Foot IK: raycast under each foot, set the target height and align the foot to the ground normal, with locking.
  3. Spine look-at: distribute the yaw/pitch across N spine joints with weights (for example 0.15, 0.2, 0.25, then neck 0.2, head 0.2; untested starting guesses), each clamped by its limit, with the remainder passed upward.
  4. Hand IK onto weapon or prop sockets: two-bone IK, with the off-hand target taken from a socket on the weapon in mesh space after the main hand is placed.
  5. Recoil spring on the weapon bone.
  6. Joint-limit projection.
- **Smoothing.** Smooth every IK target and weight with critically damped springs (same halflife API as inertialization) to avoid pops when raycasts change.
- **Full-body IK** (FABRIK, or Jacobian-based as in UE Control Rig's FBIK) is rarely needed for a third-person story game. Two-bone IK, pelvis offset and spine distribution cover climbing, hanging and ledge hand placement with much less risk. Flag FBIK as optional.
- **Active ragdoll / Euphoria-style behaviours** (balance, bracing, grabbing): AAA-scale. Solo-feasible alternatives are blend-to-ragdoll on death (a powered ragdoll whose joint motors track the animation pose with falling stiffness, then inertialize back) and a hit-reaction additive or spring "flinch" on the spine.
- **Relic Engine.** `Game/CharacterRig.cs` already implements foot locking (a "foot on the ground stays where it landed in the world until it lifts"). Holden's unlock radius plus inertialized lock and unlock transitions are the documented upgrade if pops appear.

### Gaps
- Recoil, hand IK onto props and full-body IK rest on inference only. The Unity Animation Rigging and UE Control Rig docs were suggested but not consulted.
- No primary detail found on TLOU2's or Uncharted 4's procedural IK stack, Ghost of Tsushima's or Tomb Raider's (Crystal Dynamics) foot IK and traversal systems, or RDR2's mocap-to-Euphoria handoff. The sources reached are session listings or press quotes.

---

## 6. Joint limits (swing-twist, cone and ellipse limits, wrist limits, twist bones)

### Takeaway
Represent each joint's rotation relative to a reference pose. Split it into swing (2D, the direction the bone points) and twist (1D, rotation about the bone axis), and clamp each: twist to [min, max], swing to a cone or ellipse or a fitted shape. Soften the clamp so it doesn't lock hard. Twist bones take a fraction of the parent's twist so forearms and upper arms don't "candy-wrap".

### Cited Findings
- **Limits as projections (Holden, 2021).**
  - A limit is a projection to the nearest allowed rotation. A rotation is valid if the projection leaves it unchanged, and the size of the change measures the violation.
  - Rotations are taken relative to a reference pose, unrolled to remove sign flips, then converted to scaled angle-axis (the exponential map). The point cloud from mocap defines the range, and is subsampled with a distance threshold of 0.05.
  - Fitted primitives:
    - AABB: clamp each axis.
    - OBB: orientation from SVD via power iteration.
    - Ellipsoid: no closed-form projection, so about 8 Newton iterations on a scalar.
    - K-DOP: a rhombicuboctahedron, clamped along each axis in turn.
  - Softening: soft = tanh(falloff·dist)·radius (defaults 1.0 and 0.1), pulled back toward the original.
  — [Holden, "Joint Limits"](https://theorangeduck.com/page/joint-limits)
- **Swing-twist in code.** The twist axis is the average direction of the child joints, or (1,0,0) for leaves. `twist = quat_normalize(quat(q.w, p.x, p.y, p.z))`, where p is q's vector part projected onto the axis, and `swing = -quat_mul_inv(q, twist)`. Twist is a 1D limit and swing a 2D limit. — [Holden, "Joint Limits"](https://theorangeduck.com/page/joint-limits)
- **Pitfalls.**
  - Sharp edges on OBB and K-DOP limits give discontinuous projections.
  - Beyond 180° from the reference, the nearest valid point can jump sides. Mitigations: track the double cover, inertialize detected switches, or best, avoid rotations more than 180° from the reference.
  - Poor reference poses give meaningless rotations.
  — [Holden, "Joint Limits"](https://theorangeduck.com/page/joint-limits)
- **Where limits are used.** Look-at (spine before head), IK, Verlet and ragdoll physics, and physics characters such as DReCon. — [Holden, "Joint Limits"](https://theorangeduck.com/page/joint-limits)

### Inferences
- **Cone and elliptical swing limit (hand-authored, cheap).** Take the swing as scaled angle-axis s, which lies in the plane perpendicular to the twist axis, and split it into 2D components (sx, sy) on the joint's two other axes.
  - Ellipse limit: if (sx/ax)² + (sy/ay)² > 1, scale (sx, sy) by 1/√(that value). This is a radial projection, not the exact nearest point, but it is stable.
  - A circular cone is the case ax = ay.
  - Recombine as q = swing ⊗ twist, in the same order the decomposition used.
- **Wrist.** Use per-axis (box) limits on the swing components plus a separate twist range, because flexion/extension and radial/ulnar deviation have different ranges (see Gaps for the numbers). Put most forearm pronation in the forearm twist bones, not the wrist.
- **Twist-bone distribution.** Decompose the hand's local rotation (relative to the forearm) into swing and twist about the forearm axis. Leave the swing on the wrist. Give the twist to forearm twist bones as slerp(identity, twist, kᵢ), for example k = 0.33 and 0.66 along the bone, and keep the remainder on the wrist. Upper-arm twist does the same from the shoulder. This is the usual rig convention; no source confirms specific weights.
- **When to apply.** After IK and look-at, as the final pass. The limits can also feed back into the look-at distribution: each joint takes min(remaining, its limit).

### Gaps
- Sourced anatomical wrist ranges (flexion/extension, radial/ulnar deviation) were not looked up. Measure them from mocap with Holden's fitting method, or take them from an anatomy reference.
- Sources on hand-authored cone or ellipse limits in shipped AAA engines (Naughty Dog, Rockstar) and on their twist-bone weight conventions were not found. The numbers above are inference.
- Game Engine Architecture's animation chapter (Gregory) could not be fetched for cross-checking.
