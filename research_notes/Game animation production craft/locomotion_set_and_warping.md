# Locomotion that never slides: the clip set and the runtime tricks that fit clips to gameplay speed and direction

Scope note: inertialization and the general runtime architecture are covered in another report and are mentioned here only in passing. **Pages actually opened:** Epic's UE5 docs (Distance Matching, Pose Warping, Sync Groups, Lyra animation, the Game Animation Sample), Daniel Holden's (Ubisoft La Forge) "Code vs Data Driven Displacement", the O3DE motion-matching blog, and two Chinese attendee-note pages (cnblogs) on Clavet's and on Delayen/Arnett's talks.

**Citations marked "(search snippet only)"** rest on a search-engine summary; I never opened those pages.

**Quotes:** quoted strings are English text shown as quoted in the fetched page. Anything from the cnblogs notes is the fetch tool's translation, so it is paraphrased and not in quote marks.

**Talks I could not watch:** Clavet 2016, Delayen/Arnett Paragon GDC 2016, Zadziuk GDC 2016, Naughty Dog GDC 2021 and Gears of War 4 SIGGRAPH 2017 are video or paywalled. They are represented here only through attendee notes, press reports or search summaries.

## 1. The complete locomotion clip set: what is essential and what is nice to have

### Takeaway
A minimal set that still looks grounded is: idle, forward walk and run cycles, starts, stops, a 180-degree plant or pivot, and turn-in-place. Strafing can be cut to 4 cardinal cycles because orientation warping covers the angles between them (this is how Paragon and Lyra work). Diagonals, 45/90/135-degree plants, idle breaks, fatigue variants and slope sets are the expansion layer. Big motion-matching productions shoot a "dance card", a fixed path the actor follows to cover all of these in a few long takes.

### Cited Findings
- **For Honor's capture list (dance card):** walks and runs, small repositions, starts and stops, circles, plant turns at 45/90/135/180 degrees, a strafe square, and strafe plants for 180-degree direction changes. Fatigued movement was captured near the end of each shoot. Each character has its own move set. — [Notes on Clavet's 2016 For Honor talk, cnblogs (Chinese attendee notes; whether it was the GDC 2016 or the nucl.ai 2016 talk is unconfirmed)](https://www.cnblogs.com/corgi/p/5513049.html)
- **Ubisoft Toronto's dance card:** the routine listed every action needed for the capture and was repeated for walk, jog and run. The goal was the fewest moves for the most coverage of a basic locomotion set. — [DualShockers report on Zadziuk's GDC 2016 panel (search snippet only)](https://www.dualshockers.com/ubisoft-introduces-motion-matching-the-first-step-to-next-gen-animation/)
  - **Speaker conflict:** press reports credit Zadziuk (Ubisoft Toronto) with the motion-matching panel, while GDC Vault lists "Motion Matching and The Road to Next-Gen Animation" under Simon Clavet (Ubisoft Montreal). They are probably separate talks (Zadziuk's was "Animation Bootcamp: Motion Matching" per O3DE), but this is unresolved. — [GDC Vault listing](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road)
- O3DE credits dance cards to Zadziuk's team's GDC 2016 "Animation Bootcamp: Motion Matching" talk. They describe "paths actors move along in a motion capture studio" and also cut redundant data, which hurts the search. Example moves: slow walk, fast run, narrow and wide turns, acceleration and deceleration. — [O3DE motion matching blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- **Animator workflow under motion matching (For Honor):** animators clean the mocap and add events, but they don't chop clips or build cycles. Clips are tagged (Tired, Heavy Attack…) and the gameplay state machine still owns the logic. — [Clavet notes, cnblogs](https://www.cnblogs.com/corgi/p/5513049.html)
- **Lyra's (state-machine) set:** an idle state with turn-in-place, directional starts, jog cycles such as `jog_fwd` layered under upper-body actions, and jump → fall → land back to cycle or idle. "Strafe animations are created for four cardinal directions", and orientation warping fills the 360 degrees between them. Turn-in-place angle and wait time are set per weapon ("Anim Set – Turn In Place"). — [UE docs: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- **Paragon:** used only 4-direction locomotion animations, made possible by orientation warping (the character aims forward while moving in any direction). — [Noah Zuo, "Better Orientation Warping in UE4" (secondary; search snippet only)](https://noahzuo.github.io/2022/01/06/better-orientation-warping)
- **Paragon also had:** pivots built from two animations (one into the pivot point, one leaving it), turn-in-place driven by a rotation curve, jumps split into InAir/Apex/Landing, a landing-recovery additive over any locomotion, and a `JogForwardSlopeLean` blend space with slope angle and speed as inputs. — [Delayen/Arnett GDC 2016 listening notes, cnblogs (no subtitles, terms approximate)](https://cnblogs.com/corgi/p/5405448.html)
- **Epic's Game Animation Sample (motion matching, UE 5.4+):**
  - It covers free-rotation and strafe modes, walk/run gaits picked by Chooser (walk databases only while walking), starts, stops, pivots (45-degree pivots when strafing), and turn-in-place (triggered when root and capsule differ by more than 50 degrees while aiming).
  - It also has "stick flick" turns after a stop, light and heavy lands, and an additive lean on all locomotion driven by relative acceleration.
  - Refacing starts replace spin transitions.
  - Idle is not used for steering, to prevent sliding.
  - Source: [UE docs: Game Animation Sample](https://dev.epicgames.com/documentation/en-us/unreal-engine/game-animation-sample-project-in-unreal-engine)
- **A layered build-up for a small team (White Paper Games, "The Occupation"):**
  1. Turn-on-spot at 45, 90 and 180 degrees.
  2. Walk starts.
  3. Stops: the same setup as starts, plus code that decides when to trigger them.
  - Source: [Unreal tech blog: Layered AI locomotion in The Occupation (search snippet only)](https://www.unrealengine.com/tech-blog/a-layered-approach-to-ai-locomotion-in-the-occupation)
- **A plugin vendor's tiered list:**
  - Core 10–15 clips: idle, walk forward, run forward and walk/run strafe L/R are "essential/high". A 180-degree turn, walk-to-stop and idle-to-walk are "medium".
  - Expanded 40–80 clips: diagonals, slow walk/jog/sprint, start and stop variants, 45/90/135/180-degree turns both ways, weight-shift shuffles, idle variants.
  - Clip lengths: loops 1–3 s, idles 2–5 s, turns 0.3–1 s.
  - Caution: its speed table (normal walk "3–4 m/s", run "7–8 m/s") is not realistic. Holden's measured mocap gives a walk of about 1.75 m/s and a run of just over 4 m/s (below). Use its clip list, not its speeds.
  - Source: [Motion Matching for Unity animation guide (third-party)](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- **Measured mocap speeds** (one dataset): run forward just over 4 m/s, strafe just under 3 m/s, backward about 2 m/s. Walk forward about 1.75 m/s, sideways about 1.5 m/s, backward about 1.25 m/s. Directional speed limits should therefore differ by direction. — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)

### Inferences
- **Essential for a small team** (state-machine or blend approach): idle; walk, jog and sprint forward cycles; 4 cardinal strafe cycles if the game has an aim/strafe mode; one start per gait (forward), ideally with 90 and 180-degree variants; stops on the left and right foot; a 180-degree pivot or plant; turn-in-place at 90 and 180 degrees; jump, fall and land. Orientation warping removes the need for diagonals, and stride warping removes the need for many speed variants (see §3).
- **Nice to have:** 45 and 135-degree starts and plants, idle breaks, fatigue variants, slope and stair sets (a lean blend plus foot IK is what Paragon did), and gait-to-gait transition clips (most engines blend these with phase sync instead, see §2).
- **Foot-crossing during strafes:** none of the sources I reached say how it is handled. Lyra and Paragon avoid authoring the in-between angles by warping a 4-way set. Stride and orientation warping move IK feet, so warping too far away from a cardinal clip plausibly risks crossing legs. Epic's orientation warping does cap over-rotation with a 90-degree delta threshold (§3), but the docs don't tie that cap to foot-crossing.

### Gaps
- I could not reach the Zadziuk GDC 2016 video or slides, so the exact Ubisoft Toronto dance-card diagram (paths, radii, speeds) is unconfirmed.
- I could not reach the Naughty Dog GDC 2021 "Motion Matching in The Last of Us Part II" content (Mach and Zhuravlov; [listing](https://www.naughtydog.com/blog/naughty_dog_at_gdc_2021)); the talk is in GDC Vault.
- I found no primary source for Lyra's cardinal-direction hysteresis or dead-zone values, or for its backward-diagonal hip-flip logic. A third-party Lyra reconstruction page returned 404.
- I found no source with quantified essential-vs-nice-to-have advice for small teams beyond the vendor list above.
- gameanim.com (Jonathan Cooper), a named suggested source, returned nothing relevant in search.
- Epic's "Adapting Lyra animation to your UE5 game" tech blog returned 403.

## 2. Clean loops and phase sharing between gaits (sync markers, foot phase)

### Takeaway
Gait blends stay in step by syncing on **foot-phase markers**, not on normalised time. UE's marker-based sync groups do this with markers (for example "Right Foot Down") that must exist in every clip of the group. Per attendee notes, Paragon chose to mark the moment the **foot crosses under the root**, not plant or lift, because it gave the least sliding. Loops need a matching root position, rotation, limb pose and velocity on the first and last frames.

### Cited Findings
- **Why UE sync groups exist:** they align cycles of different lengths during a blend so walk and run don't fall out of step. The leader (highest weight by default) sets the length and the followers stretch to match. With run as leader, the walk plays faster; with walk as leader, the run plays slower. — [UE docs: Animation Sync Groups](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-sync-groups-in-unreal-engine)
- **How to set them up:**
  - Use **marker-based** sync when step counts differ, when stride lengths differ, or when blending non-looping start and stop animations. Set those clips to Always Leader.
  - "Only markers common to all animations within a group are synced." A marker missing from one clip is ignored for the whole group.
  - Synced clips should share the same overall body motion, with the same foot planted on the first and last frames. Large differences in length cause play-rate "pops" when the leader switches.
  - Source: [UE docs: Animation Sync Groups](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-sync-groups-in-unreal-engine)
- Epic ships a footstep animation modifier that generates notifies and/or sync markers for any chosen bones, so markers can be placed automatically. — [UE API: UFootstepAnimEventsModifier (search snippet only)](https://dev.epicgames.com/documentation/unreal-engine/API/Plugins/AnimationModifierLibrary/UFootstepAnimEventsModifier)
- **Paragon** added a notify when the toe and root cross. It chose to sync on that foot position rather than on plant or lift events, to minimise sliding. During transitions it matches the closest foot-based position to the capsule's position. — [Delayen/Arnett notes, cnblogs](https://cnblogs.com/corgi/p/5405448.html)
- **Gears of War 4** (SIGGRAPH 2017 talk, sections on Motion Path Warping, Motion Transitions and Phase Matching): when the target animation's foot phase doesn't match the source's, the transition shows unnatural footwork. They used a scalar phase quotient that maps back to a locomotion-cycle frame. — [Bollo, High Performance Animation in Gears of War 4 (PDF; search snippet only, plus section titles)](https://history.siggraph.org/wp-content/uploads/2022/09/2017-Talks-Bollo_High-Performance-Animation-in-Gears-of-War-4.pdf)
- **Arma Reforger** uses a sync table that defines where in animation time the footfall events happen. Walk, run and sprint all have different cycles but share the same events. — [Bohemia wiki: Animation Editor Sync Tutorial (search snippet only)](https://community.bistudio.com/wiki/Arma_Reforger:Animation_Editor:_Sync_Tutorial)
- Foot sync fails if a clip has more than one support phase per foot in its cycle, so use one support phase per foot. — [Autodesk Golaem: Setting footprints (search snippet only)](https://help.autodesk.com/cloudhelp/ENU/GOLAEM-Maya/files/tutorials/assets-conversion-0/converting-motions/glm_setting-footprints-your-motions.html)
- **Loop hygiene:** match the root position, rotation, limb positions and velocity at the first and last frames, remove T-pose frames, and use one frame rate (30 or 60) across all clips. — [Motion Matching for Unity guide (third-party)](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Under motion matching, cycles aren't hand-built: the clips stay long takes. Pose features include foot positions and velocities, but the feet don't need to be in the same gait phase, and they are ignored during turn-on-the-spot. — [Clavet notes, cnblogs](https://www.cnblogs.com/corgi/p/5513049.html)

### Inferences
- **For a speed-blended idle/walk/jog/sprint on one shared cycle** (what Relic Engine does now):
  - Put L and R foot-phase markers in every cycle and warp each clip's local time piecewise between markers.
  - This beats normalised-time sync whenever the clips have different step counts or uneven left/right timing.
  - Paragon's "toe crosses root" marker is the most robust choice.
- Starts and stops can join the same phase system. Pick the stop clip (left or right foot) whose marker comes next in the current cycle phase.

### Gaps
- I found no reachable Bobby Anguelov talk or blog on sync or locomotion. Searches for his name with sync or locomotion returned nothing relevant, so his positions are not represented here.
- I could not extract the Gears of War 4 phase-quotient formula or its numbers (the PDF didn't parse).

## 3. Foot locking and speed matching: play rate, distance matching, stride, orientation and speed warping, motion matching

### Takeaway
There are four main tools, and production systems layer them:
1. **Play-rate scaling**, clamped to a narrow band.
2. **Distance matching:** drive clip time from distance, not time, for non-looping starts, stops, pivots and lands.
3. **Stride (speed) warping:** scale the IK feet along the travel direction by `LocomotionSpeed / RootMotionSpeed`, with a pelvis drop.
4. **Orientation warping:** rotate the legs toward the travel direction and counter-twist the spine.

Motion matching (For Honor, TLOU2, the UE Game Animation Sample) picks the clip whose trajectory already fits. It keeps a small residual mismatch, which is clamped or damped, and foot IK or toe locking cleans up the rest.

### Cited Findings
**Distance matching (UE)**
- **What it does:** sequences "can be driven by a calculated distance variable rather than time-based linear playback".
- **Distance curve:** a Distance Curve modifier bakes root-motion distance into a curve. Sample rate 30 "covers most use cases". Stop Speed Threshold defaults to 0. Axis XY is for starts, stops and pivots; Z is for lands.
- **Requirements:** root motion on the sequence, and Uniform Indexable curve compression.
- **Nodes:** `Distance Match to Target` (for stops and lands), `Advance Time By Distance Matching` (for starts, using distance travelled each frame) and `Set Playrate to Match Speed` (for cycles, assuming constant speed).
- Source: [UE docs: Distance Matching](https://dev.epicgames.com/documentation/en-us/unreal-engine/distance-matching-in-unreal-engine)
- **Play-rate clamp:** `AdvanceTimeByDistanceMatching` has a `PlayRateClamp` whose default is **[0.75, 1.25]**; (0,0) disables it. Epic's API text notes it is common to clamp the play rate so clips don't play too slow or too fast, with techniques like stride warping covering the gap. — [UE Python API: AnimDistanceMatchingLibrary](https://dev.epicgames.com/documentation/en-us/unreal-engine/python-api/class/AnimDistanceMatchingLibrary); [UE C++ API](https://dev.epicgames.com/documentation/unreal-engine/API/Plugins/AnimationLocomotionLibraryRuntim-/UAnimDistanceMatchingLibrary) (search snippet only: the page now redirects to 404 and the docs.unrealengine.com mirror returns 403. The 0.75/1.25 default is consistent with Epic's sample code as I remember it, but I couldn't open the page to confirm.)
- **Known bug:** with a non-zero clamp and DistanceTraveled = 0, the clip doesn't advance at the minimum rate (UE 5.0, backlogged). — [UE-166375 (search snippet only)](https://issues.unrealengine.com/issue/UE-166375)
- **Lyra** uses distance matching first during starts "to preserve the pose", then blends toward stride warping as the character reaches Jog. It also uses distance matching for stops and landings. — [UE docs: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- **Paragon (the origin of distance matching):**
  - The capsule's movement picks the animation frame, "the inverse of root motion". On a start, a marker is placed at the origin and the distance curve maps distance covered to a frame.
  - It predicts where the character will stop and reserves a few frames for anticipating the stop.
  - Remapping recorded motion by distance gives precise foot placement with no sliding.
  - Source: [Delayen/Arnett notes, cnblogs](https://cnblogs.com/corgi/p/5405448.html)

**Stride / speed warping**
- **Formula:** `StrideScale = LocomotionSpeed / RootMotionSpeed`. 1 is no change, 0.5 halves the stride and 2 doubles it.
- **Settings:**
  - Min Locomotion Speed Threshold: below it, no warping.
  - Stride Scale Modifier: *Clamp Result* (min/max) and *Interp Result* (separate increase and decrease speeds).
  - Pelvis IK foot solver: Interp Alpha keeps some of the original pelvis motion; Max Distance caps pelvis displacement. It also has spring stiffness and damping, error tolerance and max iterations.
  - Options to orient the stride using the floor normal, compensate IK with FK thigh rotation, and clamp IK to FK limits so the leg doesn't over-extend.
- Source: [UE docs: Pose Warping](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine)
- **Paragon's speed warping:** at low speeds a full-speed clip looks slow-motion, so foot IK bones are moved by a speed scale (at 2x, the IK target sits at twice the distance). The character takes smaller steps but keeps the clip's motion. Shown working for backward movement too. — [Delayen/Arnett notes, cnblogs](https://cnblogs.com/corgi/p/5405448.html)

**Orientation warping**
- **Formula:** `Orientation = RotationBetween(RootMotionDirection, LocomotionDirection)`. It warps the leg IK bones toward the travel direction and twists the spine back so the character keeps facing its aim.
- **Settings:**
  - "Location Angle Delta Threshold" (spelled that way on the page): **90 degrees by default** (0 disables it), to prevent over-rotation.
  - Spine Bones list (index 0 rotates least).
  - Distributed Bone Orientation Alpha: 1 puts all rotation on bone 0, 0 puts it on the last spine bone; the default is biased to the upper body.
  - Rotation Interp Speed in alpha/s (0 = instant). Rotation axis Z for a body twist.
- Source: [UE docs: Pose Warping](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine)
- Lyra uses it during starts "because animation coverage is limited". — [UE docs: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)

**Slope warping**
- Warps the feet to floor normals, with Max Step Height, Pull Pelvis Down and Keep Mesh Inside Capsule. Epic marks it "still in development". — [UE docs: Pose Warping](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine)
- Paragon combined a slope-lean blend space with two-bone foot IK on the floor and admitted "floating feet are unavoidable in some cases". — [Delayen/Arnett notes, cnblogs](https://cnblogs.com/corgi/p/5405448.html)

**Turn-in-place without foot slide (Lyra)**
- The actor follows controller yaw while a Rotate Root Bone node cancels that turn, using Root Yaw Offset. Offset modes:
  - **Accumulate** (idle): fully cancels the turn.
  - **Hold** (starts): keeps the offset from the start.
  - **Blend Out** (jog): blends back to facing the controller.
- When the offset is large enough, a turn clip plays. Its baked root-yaw curve (from the Turn Yaw Anim Modifier) eats the offset.
- Source: [UE docs: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Paragon's turn-in-place is looked up by angle: the current actor angle picks the frame on a rotation curve. — [Delayen/Arnett notes, cnblogs](https://cnblogs.com/corgi/p/5405448.html)

**Motion matching (For Honor, Simon Clavet, GDC 2016 / nucl.ai 2016)**
- **Movement:** code drives movement and animation is "a cosmetic detail on top". A spring-damper on the desired velocity moves a simulated point, and the character's centre of mass is **clamped to about 15 cm** around it.
- **Search:** brute force, scoring about 10 pose features (a few bones, local velocity, foot positions and velocities, weapon positions) plus trajectory features (future position, orientation, velocity).
- **Blending:** playback jumps straight to the chosen frame and blends only when no good transition exists.
- **Feet:** foot sliding is cut by locking each toe at runtime to a ground socket that matches the toe in the animation. Hip-drop IK on slopes and stairs lowers the hips to the lowest foot without hyperextending the knees.
- Clavet's stated goal (paraphrased via translation): be as predictable as possible, not as responsive as possible.
- Source: [Clavet notes, cnblogs (attendee notes; GDC or nucl.ai talk unconfirmed)](https://www.cnblogs.com/corgi/p/5513049.html); talk listing: [GDC Vault](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road)

**Motion matching (UE Game Animation Sample)**
- **Leg IK** pins the feet to IK foot bones that pose warping has moved.
- **Offset Root Bone** (experimental) lets the mesh drift from the capsule during starts and pivots, then re-centres it on stop.
- **Steering** aims at the future facing direction.
- **Starts** are detected when future velocity exceeds current velocity; **pivots** when the predicted trajectory turns past a threshold.
- **Stops** come from current plus future velocity, with forced interrupts for responsiveness.
- Source: [UE docs: Game Animation Sample](https://dev.epicgames.com/documentation/en-us/unreal-engine/game-animation-sample-project-in-unreal-engine)
- The default Pose Search schema uses a trajectory channel plus a pose channel with `foot_l`/`foot_r`. — [UE docs: Motion Matching](https://dev.epicgames.com/documentation/unreal-engine/motion-matching-in-unreal-engine)

**Trajectory and data sizes (O3DE example)**
- Trajectory: 4 past samples over 0.7 s and 6 future samples over 1.2 s, plus root-relative foot positions and velocities ("a good start").
- One hour of mocap at 30 Hz is 108,000 frames, which is about 24.3 MB of features.
- Source: [O3DE motion matching blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)

**Holden's catalogue of capsule-to-animation reconciliation** (Ubisoft La Forge)
- **The options:**
  - Sync the entity to the simulation: you get sliding, floatiness and spinning.
  - Sync the simulation to the entity: grounded but sluggish.
  - Blend the two.
  - Damped adjustment toward the simulation with a halflife, with rotation adjusted more slowly. A velocity-limited version caps the correction at a ratio of the character's own speed (`max_adjustment_ratio = 0.5` in his example), which reduces sliding while standing and during plant-and-turn.
  - Clamp to a maximum distance and angle.
  - Edit the data: speed up mocap by about 10%, mirror clips.
  - Foot locking "as a last resort": lock the toe at contact, IK the heel, use an unlock radius, inertialize.
  - Procedural look-at toward the travel direction.
  - Move the camera so the feet are out of view.
- "Small amounts of sliding often look better than poor posing."
- Source: [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)

### Inferences
- **The common production layer cake:**
  1. **Pick the clip:** by state and direction (4-way plus orientation warp), by speed blend with phase sync, or by motion matching.
  2. **Fit time:** distance matching for non-looping clips (play rate clamped to about 0.75–1.25); a play rate held to about 0.8–1.1 for cycles (§5).
  3. **Fit space:** stride warp for the speed left over, orientation warp for the angle left over.
  4. **Ground it:** foot IK or toe locking, plus a pelvis drop.
  5. **Absorb the remaining capsule-versus-root error:** clamp, damp or offset the root bone.
- **In Relic Engine terms:** the user's recipe ("blend by speed using each clip's speed measured from planted toe slide") is step 1–2. The usual next additions would be a clamped stride-warp node and toe locking.
- **Careful:** the user's global rule says "never put a procedural correction layer over the clips". Stride warping, orientation warping, slope warping, foot IK and toe locking are all procedural layers on the legs. Any of them should be raised with the user as an explicit choice, not slipped in. Distance matching and clamped play-rate scaling only retime the clip, so they don't conflict.

### Gaps
- I found no published default clamp values for UE's Stride Warping Stride Scale Modifier, or for Lyra's Stride Warping and Orientation Warping node settings. Epic's docs give no defaults beyond the 90-degree threshold and a stride scale of 1.
- I found no reachable primary source for Bobby Anguelov's locomotion or animation talks.
- The standalone UE pages "Stride Warping in Unreal Engine" and "Orientation Warping in Unreal Engine" rendered empty (client-side). The node details above come from the combined Pose Warping page.

## 4. Timing starts and stops to gameplay, and trading responsiveness against realism

### Takeaway
**Stops:** predict where the movement component will come to rest, then use distance matching to play the stop clip so its root reaches zero distance exactly there. **Starts:** advance the clip by the distance actually travelled. **Pivots:** two halves, distance-matched into and out of the pivot point. Responsiveness comes from the capsule, which drives gameplay instantly. Realism comes from letting the mesh lag slightly (15 cm clamp, damped offset, root offset) and from tuning the movement component's acceleration and braking to resemble the mocap.

### Cited Findings
- Paragon predicts where the character will stop and reserves a few frames for stop anticipation. Animation evaluates after physics, so jump and land events are seen late; distance curves give a few extra frames so the feet reach the ground on time. — [Delayen/Arnett notes, cnblogs](https://cnblogs.com/corgi/p/5405448.html)
- **UE's nodes:**
  - `Distance Match to Target` picks a pose from the remaining distance (stops and lands).
  - `Advance Time By Distance Matching` advances by the distance travelled (starts).
  - The Distance Curve modifier's *Stop at End* option makes only the last frame count as stopped. *Stop Speed Threshold* exists because "a pivot may never fully stop".
  - Source: [UE docs: Distance Matching](https://dev.epicgames.com/documentation/en-us/unreal-engine/distance-matching-in-unreal-engine)
- **Under motion matching:**
  - Starts are detected when future velocity exceeds current velocity.
  - Stops are detected from current and future velocity; "forced interrupts" keep them responsive, and Continuing Pose Bias tuning lets a stop come out of a cycle.
  - Starts are suppressed during pivots.
  - Relative acceleration is normalised to −1…1 against the movement component's Max Braking Deceleration and Max Acceleration, and drives a lean additive.
  - Source: [UE docs: Game Animation Sample](https://dev.epicgames.com/documentation/en-us/unreal-engine/game-animation-sample-project-in-unreal-engine)
- **For Honor:**
  - Stopping and starting had **about a 1 m delay**. The translated notes don't say exactly what lags what.
  - A **realism-versus-comfort slider** trades transition fidelity against responsiveness.
  - Two-character moves (throws, finishers) switch to animation-driven displacement to stay in sync.
  - Source: [Clavet notes, cnblogs](https://www.cnblogs.com/corgi/p/5513049.html)
- **Holden:**
  - Make the simulation's speed, acceleration, deceleration and turning statistics match the mocap: compare histograms.
  - Tune velocity and rotation responsiveness separately; high rotational responsiveness causes "unrealistic spinning on the spot".
  - Velocity-limited adjustment (a ratio of 0.5) reduces sliding during plants.
  - A head look-at toward the travel direction adds perceived responsiveness for free.
  - Source: [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)

### Inferences
- **Stop timing recipe:**
  1. Each frame, compute the braking distance `d = v² / (2·decel)` while input is released. UE has a helper for this, recalled as `PredictGroundMovementStopLocation`; that name is unverified and appeared in no source I fetched.
  2. Pick a stop clip whose baked distance-to-rest is at least d, and whose foot phase suits the current cycle phase (left or right foot).
  3. Each frame, play the clip frame whose remaining-distance curve value equals the actual remaining distance.
  - This assumes the movement component brakes at constant deceleration, which matches UE's `BrakingDecelerationWalking` model. That is an inference: I did not fetch the UE source.
- **The trade-off knob:** the capsule always reacts the same frame (gameplay stays responsive), while the visible mesh is allowed a bounded error: about 15 cm in For Honor, a halflife-damped correction in Holden's example, the Offset Root Bone in UE's sample.

### Gaps
- I found no primary source for the exact stop-prediction function in Lyra, or for how it selects left- versus right-foot stops.
- I found no published numbers for how many frames of stop anticipation Paragon reserved.

## 5. Acceptable ranges: how much play-rate scaling or stride warping before it looks wrong

### Takeaway
The best-sourced numbers are Epic's default distance-matching play-rate clamp of **0.75–1.25** and Clavet's For Honor rule of **no more than +10% faster or −20% slower**, with foot IK covering the rest. Speeding mocap up by about 10% offline is considered safe (Holden). Stride-warp limits are left to the user's clamp: Epic documents the range 0.5–2 as the meaning of the scale, not as a recommended limit.

### Cited Findings
- Don't timescale animations beyond about +10% faster or −20% slower; let the character slide slightly and let foot IK handle the rest (translated attendee notes). — [Clavet notes, cnblogs](https://www.cnblogs.com/corgi/p/5513049.html)
- `PlayRateClamp` defaults to [0.75, 1.25] for distance matching, and stride warping is meant to cover the gap. — [UE Python API (search snippet only)](https://dev.epicgames.com/documentation/en-us/unreal-engine/python-api/class/AnimDistanceMatchingLibrary)
- Speeding up mocap data by about 10% to raise maximum speed and responsiveness is listed as an acceptable data edit. — [Holden](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Stride Scale 0.5 halves and 2 doubles the effective stride. Clamp Result sets the min and max (no defaults documented). — [UE docs: Pose Warping](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine)
- Orientation warping's default safety limit is a 90-degree locomotion angle delta. — [UE docs: Pose Warping](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine)
- UE sync-group play-rate "pops" appear when the leader changes between clips whose lengths differ a lot. — [UE docs: Sync Groups](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-sync-groups-in-unreal-engine)

### Inferences
- **A practical budget:**
  - Play rate about 0.8–1.1 on cycles (For Honor), up to 0.75–1.25 on distance-matched transitions (UE default).
  - Beyond that, stride warp rather than retime: cadence is what reads as fast-forward or slow-motion, while stride length reads as speed.
  - Keep stride scale well inside 0.5–2 and clamp IK to FK limits so knees don't lock.
  - With 4 cardinal clips, the worst-case warp from the nearest cardinal is 45 degrees (geometry, not a sourced perceptual limit). This sits well inside Epic's 90-degree default cap.
- **Gait spacing:** each gait clip needs to cover the speed band between its neighbours within those limits. If walk is 1.5 m/s and jog is 3.5 m/s, a +10%/−20% band doesn't meet in the middle, so either a blend or stride warping has to bridge the gap.

### Gaps
- I found no published perceptual study or official guideline giving a maximum stride-warp scale. All stride limits above are inference.
- I found no primary-source numbers for Paragon's speed-warping limits (the notes say they weren't given).
