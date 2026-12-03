# Game Animation Fundamentals: lessons from long-form expert talks and core texts

**How these notes were made.** Most of the material comes from YouTube's auto-generated transcripts of GDC talks. I opened each video in a browser, used the "Show transcript" panel, and read the full text. Auto-captions garble names and some words (for example "Christian John G" is Kristjan Zadziuk). Timestamps in the links point to the moment in the talk. Everything below is paraphrased unless marked otherwise.

The read-status labels used in the source table are:
- **TRANSCRIPT-FULL**: I read the whole transcript.
- **TRANSCRIPT-PARTIAL**: I read part of the transcript, or keyword windows from it.
- **WEBFETCH-SUMMARY**: a small model summarised the full page for me. I did not see the raw text.
- **SNIPPET**: a search-result snippet only.
- **NOT RETRIEVED**: I found nothing I could read.

---

## Q1. How do the 12 principles (Thomas & Johnston) apply to game animation?

### Takeaway
All 12 principles still apply. Games bend two of them hardest:
- **Anticipation** has to be short, or moved somewhere else, because the player must feel instant response.
- **Exaggeration and readability** have to work from any camera angle and at any distance.

Overlap, follow-through and secondary motion are more and more handled by procedural layers (springs, physics, additive animation) rather than hand keys. Easing (slow in/out) and arcs are what separate living motion from mechanical motion.

### Cited Findings

**Squash and stretch**
- Keep volume constant: as a shape stretches it gets narrower, and as it squashes it gets wider. A falling ball is not stretched for the whole fall. It is mostly normal shape and stretches most just before it hits. More squash/stretch reads as a softer object, less reads as stiffer (water balloon vs bowling ball). — [Alan Becker, 12 Principles (Official Full Series) ~1:06–2:03](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=66s)
- In games, many engines don't scale bones, for memory reasons. Animators fake squash and stretch by extending limbs on takeoff and landing. Pattern for a jump: stretch vertically during the fast part, squash at the apex, squash again on landing. — [Cooper, "The 12 principles of animation in video games" (Game Anim ch. 3 excerpt), Game Developer 2019](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- For realistic characters, compression on landing is the squash. Rosen treats a gymnast's routine as a bouncing ball with a small compression on each landing. He gets it from a crouch keyframe driven by a spring. — [Rosen, GDC 2014 ~2:55–3:12, 7:32](https://www.youtube.com/watch?v=LNidsMesxSE&t=175s)

**Anticipation**
- Anticipation is the most disputed principle in game animation:
  - Designers want as little as possible. Animators want more.
  - Too little and the move feels weightless. Too much and the character feels unresponsive.
  - Enemy telegraphs should be longer so the player can read and dodge them.
  - Bigger windup should mean a bigger effect, which gives a risk/reward trade.
  — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- **"Anticipation at the end of the cycle"** (Riot / League of Legends): fire the arrow immediately on the button press, then play the windup for the next shot at the end of the animation. Players read it as preparation, and the next shot can fire instantly. Combined with a 2-frame blend in, this gives instant response. — [Alex Lehmann, GDC 2016 Tricks of the Trade ~3:09–4:22](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=189s)
- **Multiple levels of anticipation.** Example: a wind-up for the wind-up, then the other arm thrown back before the punch, as a baseball pitcher does. — [Alan Becker ~3:45](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=225s)
- **A "decision" or "recognition" pose before the anticipation** tells the viewer *why* an NPC reacts. Personality and subtext go before the anticipation, not in the action. Young Vo credits his teacher Maya Keller (spelling uncertain from auto-captions) with the idea that acting is reaction, not action. — [Young Vo, GDC 2017 Tricks of the Trade ~18:59–20:25](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=1139s)
- **Watch the blend length.** A long crossfade into a clip that starts with anticipation hides most of the windup. Author clips so the key poses come after the blend weight is high, or shorten the blend. — [Delannoy, "Common mistakes in game animation", Game Developer 2016](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)

**Staging**
- Staging mostly applies to cinematics. In gameplay it is done through level layout and lighting, not by grabbing the camera. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- The main action goes at the centre or on a third, with lead room in the direction the character faces. Let one action finish before another starts. Hold on-screen text long enough to read it aloud three times. — [Alan Becker ~4:17–5:50](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=257s)
- **Camera distance changes everything.** When Lab Zero moved from a fighting game (large characters) to a zoomed-out platformer, subtle detail became noise. They had to simplify and exaggerate. Top-down cameras change how silhouettes read. — [Mariel Cartwright, GDC 2017 ~4:42–6:28](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=282s)
- **First 6–8 and last 6–8 frames of a shot:** don't put fast action there. The audience is still taking in the geography, or is expecting the resolution. — [Speed round, GDC 2016 Tricks ~33:09](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1989s)

**Straight ahead vs pose to pose**
- Pose to pose (block keys, refine later) is preferred in CG game animation because gameplay animation is iterated and cut constantly. Keep work rough as long as possible. With mocap, you start from dense in-betweens and add key poses and retime. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- **Hierarchy:** keys first, then extremes (how far each direction goes), then breakdowns, then in-betweens. Straight ahead suits physics-like, unpredictable motion: fire, water, dust, and appendages such as ears, hair and tails layered on after the body. — [Alan Becker ~6:38–9:13](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=398s)

**Follow-through and overlapping action**
- Parts move at different rates. In a punch the head and torso lead, and the arm lags, then snaps forward. A common junior mistake is having every part start or stop together. Drag on hair, cloaks and bellies can be procedural physics. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- **Order of motion:** the tip of an appendage catches up last and overshoots furthest when the body stops. The elbow leads the forearm, which leads the hand, even in a walk. When standing up, offset the top half from the bottom half. More drag reads as lighter material (feather vs TV antenna). — [Alan Becker ~9:13–11:17](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=553s)
- **Quick blocking trick for overlap:** key the root of a chain (about 4 keys), then slide each lower bone's keys later in the timeline to get instant overlap. Refine on a layer. A cape took under 4 minutes this way. — [Amy Drobeck-Jones, GDC 2016 Tricks ~15:43–17:14](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=943s)
- **Chain spacing:** spacing bones in a dangling chain by the golden ratio, rather than evenly, puts more curvature near the tip. — [Speed round, GDC 2016 Tricks ~31:30](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1890s)
- **Per-bone "softness"** (Overgrowth): each animation sets a softness per bone, so the arms wobble when running. Secondary physics smooths transitions between animations, rotations and velocity changes. — [Rosen ~12:47–13:20](https://www.youtube.com/watch?v=LNidsMesxSE&t=767s)
- **Physics as an enhancement layer:** real-time physics should sit on top of animation to enhance it, not replace it. Animators should be involved in the physics setup. — [Almudena Soria, GDC 2017 Tricks ~31:03](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=1863s)

**Slow in / slow out (easing)**
- **Constant speed looks robotic.** Uneven easing is often correct:
  - Do not ease out of an impact. A ball leaving the ground starts fast.
  - Do ease the rebound up.
  - A bullet leaving a gun is not eased; the gun's recoil is.
  — [Alan Becker ~11:21–12:56](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=681s)
- **Use asymmetric easing to convey weight:**
  - A rock falling off a cliff: slow in, fast out, then a hard stop.
  - A cannonball: fast in, slow out (air resistance).
  - A sword swing: fast in, slow out in the follow-through, which adds weight without delaying the hit.
  - A cannon: instant fire, then slow kickback.
  — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- **Linear interpolation between poses looks bad for organic motion.** Rosen's progression:
  - A weighted average between two keys gives a velocity "jar" at each key.
  - Cubic interpolation keeps both position and velocity continuous.
  - A spring-damper (stiffness plus damping, tuned by eye) between stand and crouch gives ease-in and follow-through for free.
  — [Rosen ~6:53–8:15](https://www.youtube.com/watch?v=LNidsMesxSE&t=413s)

**Arcs**
- Organic motion follows arcs. For a ball, keep x constant and ease y. Add arcs to head turns, landings settling, steps (the body dips down and up before the next step) and kicks. Very fast moves can use smears. — [Alan Becker ~13:00–14:37](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=780s)
- Mocap cleanup removes arc breaks that become obvious when a clip repeats. But perfectly clean arcs everywhere look floaty, so break them on purpose, for example the head snapping after the body stops in a punch. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- Check arcs with editable motion trails. In walk and run passing poses, push contrapposto (hip and shoulder axes counter-rotating) and use the trail to catch head bobbling. — [Amy Drobeck-Jones ~14:30](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=870s)

**Secondary action**
- Secondary action supports the primary action and must not muddy it: tired breathing while running, facial reactions. Additive and partial layers add longer secondary motion on top of base actions. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- Partial and additive layers can re-flavour a whole move set for a character's emotional state, add character-specific actions, and add environment interaction (rain, vegetation, touching walls). — [Almudena Soria ~29:49](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=1789s)
- **Body language comes before dialogue about 8 times out of 10.** People shake their head before saying "no". Animators often wrongly sync the gesture with the line. — [Speed round, GDC 2016 Tricks ~30:24](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1824s)

**Timing**
- **Same head move, different numbers of in-betweens at 24 fps:**

| In-betweens | Reads as |
|---|---|
| 0 | hit by a tremendous force |
| 1 | hit by a rolling pin |
| 2 | muscle twitch |
| 3 | dodging |
| 4 | "get moving, get out of here" |
| 5 | friendly "come on" |
| 6–7 | looking at something attractive / trying to see |
| 8–9 | searching / appraising |
| 10 | stretching a sore muscle |

  Drawing on twos is the norm in 2D. Ones are needed for very fast action. — [Alan Becker ~16:10–18:11](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=970s)
- Time = distance / speed. A punch over 2 frames feels faster than over 5. Faster movement feels lighter. A run start needs lean and push-off rather than an instant ramp to full speed. Hold strong poses after big actions so players can read them. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- **Readability holds:** a viewer needs about **4–6 frames** to absorb a piece of information. Split an action into key beats, hold each one, then add style to the beats. — [Zach Lowery, GDC 2017 Tricks ~12:15–13:11](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=735s)
- **Vary timing and poses:** if a move takes 15 frames, make the next 12 and the next 10. Go A→B→C rather than A→B→A. — [Speed round, GDC 2016 Tricks ~33:57](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=2037s)
- **Find "pose C":** an attack loop that goes A→B(hit)→A is bland. Add a unique pose C, the storytelling pose (how heavy the punch was), even in the same 45-frame loop. — [Alex Lehmann ~1:45–3:00](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=105s)

**Exaggeration**
- Aim for "hyper-real", not literal: games must read from many angles. Keep the level of exaggeration consistent across the project. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- Fast motions need bigger exaggeration to be noticed, because the extreme pose is on screen for only a frame or two. Either hold it longer or push it further. Rule: push until it is too much, then pull back. — [Alan Becker ~18:25–19:49](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=1105s)
- Even good mocap is improved by pushing it: clearer lines of action through the attacking arm, a more aggressive pull back, better contacts, with nearly identical timing. — [Kristjan Zadziuk, GDC 2017 Tricks ~33:45–34:25](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=2025s)

**Imperfection and life**
- Perfect poses with no deformation read as uncanny. Sloppiness sometimes helps:
  - moving holds;
  - slight irregularities;
  - smears and multiples, used even on realistic characters during fast, violent motion to stop strobing.
  — [Amy Drobeck-Jones, GDC 2016 Tricks ~12:40–14:23](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=760s)

**Solid drawing (3D: weight, balance, silhouette)**
- In 3D this means volume and body mechanics: centre of mass, balance, and how a foot contact travels up the leg and spine. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- Avoid "twinning": paired limbs doing the same thing. Lean to one side, put a hand on the hip, slouch. — [Alan Becker ~21:11–21:31](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=1271s)
- **Fresh eyes:** play the animation backwards, and view only the silhouette (lights off). — [Billy Harper, GDC 2016 Tricks ~24:27–25:06](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1467s)

**Appeal**
- Appeal means interesting, not likable, and enemies need it too. It comes from clear shapes, proportions and simplicity as much as from motion. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games); [Alan Becker ~21:37–23:30](https://www.youtube.com/watch?v=uDqjIdI4bF4&t=1297s)

### Inferences
- **Converting the 24 fps frame counts above to 30/60 fps** (plain arithmetic):
  - 1 frame at 24 fps = 41.7 ms = 1.25 frames at 30 fps = 2.5 frames at 60 fps.
  - Becker's "3 in-betweens = dodge" spans about 4 intervals ≈ 167 ms ≈ 10 frames at 60 fps.
  - Lowery's 4–6 frame hold is about 133–200 ms if he meant 30 fps, or 167–250 ms at 24 fps. He did not state the rate.
  - Lehmann's 2-frame blend is about 33–67 ms, depending on the game's rate (not stated).
- For a code-driven animator in an engine running a fixed 1/60 s step:
  - Express timing in **seconds** and convert.
  - Treat "4–6 frames to read a pose" as roughly 0.15–0.2 s.
  - Treat a "2-frame blend" as roughly 0.03–0.07 s.
- A code-side rule set that follows from these sources:
  - Never interpolate organic motion linearly. Use cubic/Hermite or spring interpolation.
  - Ease asymmetrically: fast into impacts, slow out of them.
  - Offset child bones in time for overlap, or use a per-bone spring.
  - Don't ease out of a contact.

### Gaps
- I did not read Thomas & Johnston's *The Illusion of Life* or Williams' *The Animator's Survival Kit* (ASK) directly.
  - A scanned ASK on archive.org was located, but the PDF could not be text-extracted here (no poppler). It is also very likely an unauthorised copy, so I did not use it.
  - The principle definitions above come from Cooper's excerpt and Alan Becker's series.
- Cooper's book beyond chapter 3 was not read. It is commercial; only the Game Developer excerpt is free.

---

## Q2. Weight and physics: centre of mass, walk/run poses and timings, jumps, landings, heavy vs light

### Takeaway
Weight is communicated through **force and inertia**:
- The centre of mass moves on simple ballistic or smooth curves and must stay over the base of support.
- Characters tilt into acceleration.
- A change of direction needs a visible push in the opposite direction.
- The head stays stable while the hips do the work.

Walk cycles are built from two contacts and two passing poses, with down and up poses added for body motion. A tutorial source gives a natural walk as 12 frames per step at 24 fps (0.5 s per step). Exact pose placement varies by source, and Williams' own numbers were not verified.

### Cited Findings

**Centre of mass is simple, even when the body is complex**
- A skater's COM moves in simple curves. Rules:
  - Keep the COM over the support (skates).
  - Tilt into acceleration so that will still be true a moment later.
  - Conserve angular momentum: tuck to spin fast, spread out to slow down.
  — [Rosen ~2:00–2:48](https://www.youtube.com/watch?v=LNidsMesxSE&t=120s)
- Whenever a body is airborne (jumping, flipping, running), it accelerates down at a constant 9.81 m/s². A gymnast's routine is "animation 101", a bouncing ball. — [Rosen ~2:55–3:20](https://www.youtube.com/watch?v=LNidsMesxSE&t=175s)
- **Run bounce scales with cadence.** Because gravity is constant, half the time between footfalls means only a quarter of the fall distance. So a slow jog is bouncy and a fast run is flatter. Rosen added this bounce procedurally. — [Rosen ~6:19–6:45](https://www.youtube.com/watch?v=LNidsMesxSE&t=379s)
- **Procedural level-of-detail chain** (credited to Rosen): model the COM, then a 5-point rig, then a 14-point rig via IK, then display bones. Each lower level constrains the higher one, which preserves COM continuity and hand contact. — [Boxerman, "Physics-based animation in Gibbon: Beyond the Trees", Game Developer 2022](https://www.gamedeveloper.com/programming/deep-dive-physics-based-animation-in-gibbon-beyond-the-trees) (WEBFETCH-SUMMARY)

**Force, inertia and lines of action (heavy vs light)**
- Talk about force and inertia instead of "weight". A character doesn't change direction without applying force in the opposite direction: a foot contacts the ground, pushes up through the legs, and changes the hip, spine and arm rotation.
- Heavy objects show force through strong opposing lines of action. A broken line of action means relaxed muscles and little effort, so the object reads as light.
— [Simon Unger, GDC 2016 Tricks ~5:51–7:20](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=351s)
- **Head stability matters more than hip motion.** Rigs that pivot on the hips or a ground node give erratic head movement during direction changes. Real creatures stabilise their gaze, and an unstable head drops the character into the uncanny valley. Track the head's arcs. The goal is a character that looks like it moved, not one that was moved. — [Simon Unger ~9:42–11:47](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=582s)
- **"Comfort" in poses:** spread a change of position through several bones (shoulder, spine, even hips) rather than isolating one joint. Example mechanics:
  - a slight lean before the first step;
  - a weight shift from the back foot to the front foot before the push;
  - hip rotation transferring weight to the pushing foot;
  - head and shoulders stay stable when the hips drop.
  Hyperextending a joint is allowed only briefly, at an impact. — [Kristjan Zadziuk, GDC 2017 Tricks ~31:45–33:35](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=1905s)
- **"Force" for pose-to-pose rig work:** drive a reach through the chain toward the object, shoulder included, rather than dragging the end effector. — [Kristjan Zadziuk ~32:31–32:55](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=1951s)

**Walk and run cycle structure and timing**
- **Four basic walk stages.** Adobe's guide lists them as:
  - forward contact;
  - passing (back foot swings forward);
  - back contact (legs reversed);
  - second passing.

  It describes "Up and Down poses" only as an optional extra that shows movement in the rest of the body. It gives no frame placement or fps. It says eight is the standard number of frames, without saying whether that is per step or per cycle. — [Adobe "Animation walk cycle"](https://www.adobe.com/creativecloud/animation/discover/animation-walk-cycle.html) (WEBFETCH-SUMMARY)
- **Monmouth University layout** (24 fps), for a 24-frame cycle (12 frames per step):

| Pose | Frames |
|---|---|
| Contact | 1, 13, 25 (25 duplicates 1; loop frames 1–24 to avoid a hitch) |
| Down | 4, 16 |
| Push-off | 10, 22 |
| Passing | exactly between the contacts, body raised slightly |

  The middle contact (frame 13) has arms and legs exactly opposite to frame 1. — [Monmouth "Movement: Walk Cycle"](https://animation.monmouth.edu/instruct/?p=351) (WEBFETCH-SUMMARY)
- **Frames per step at 24 fps** (Animated Cartoon Factory, "Walk Cycle #1 Analysis"):

| Frames per step | Steps per second | Reads as |
|---|---|---|
| 8 | 3 | quick walk |
| 10 | 2.5 | — |
| 12 | 2 | natural human walk |
| 16 | 1.5 | stroll |
| 24 (24-drawing cycle) | 1 | giant's walk |

  A 4-drawing cycle on twos (6 steps per second) reads "more like a run than a walk". Most walk cycles are 10–16 drawings, an even number. The page names the key poses "Y" and "4" (alternatively contact and passing). It does not give frame numbers per pose or say where the body is highest or lowest. — [brianlemay.com Walk Cycle #1 Analysis](https://www.brianlemay.com/Pages/animationschool/animation/1stsemesteranimation/walks/walkcycle1a.html) (WEBFETCH-SUMMARY)
- **Two keyframes per locomotion speed** (Overgrowth): a "pass" pose and a "reach" (extreme) pose per gait. The cycle phase is driven by distance travelled (a "surveyor wheel"), so feet never float or slide at any speed.
  - The walk has a smaller stride, so it gets a smaller wheel.
  - Walk and run are blended synchronously at intermediate speeds, including blending stride length.
  - 6 locomotion keyframes in total (walk, run, crouch-walk), plus 2 standing.
  — [Rosen ~5:23–6:19, 8:30](https://www.youtube.com/watch?v=LNidsMesxSE&t=323s)
- **Don't delete the root's forward motion when making an in-place cycle.** Subtract only the linear distance the game will add. This keeps the hips' natural forward/back surge within the stride, which is especially important for limps and uneven gaits. — [Jay Hosfelt, GDC 2016 Tricks ~28:44–29:47](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1724s)

**Jumps, flips and landings**
- **Jump arc:** the airborne COM follows a gravity parabola. Overgrowth layers poses on top of a physics sphere and never interferes with the physics. — [Rosen ~2:17, 3:30–4:32](https://www.youtube.com/watch?v=LNidsMesxSE&t=137s)
- **Landing absorption without a landing animation:** add a downward impulse to the crouch spring on touchdown. The same spring handles stand↔crouch, so landings work while running or standing. — [Rosen ~8:37–9:02](https://www.youtube.com/watch?v=LNidsMesxSE&t=517s)
- **Flips:** a linear rotation looks wrong because angular momentum appears and vanishes. Fixes: ease the rotation in (anticipation), and sync the end with the transition back to the jump pose. The character spins fast while tucked and slows as the limbs extend. Rolls interpolate between a forward-tuck and a side-tuck pose by direction, so the character rolls over the shoulders, never the spine or head. — [Rosen ~9:10–10:17](https://www.youtube.com/watch?v=LNidsMesxSE&t=550s)
- **Landings carry into the run.** For Splinter Cell: Blacklist, landings flowed into the run with a hand down, the character slightly out of control, and dynamic crouch absorbing more impact. Mocap was taken of a performer moving through an obstacle course as fast as possible. — [Kristjan Zadziuk, GDC 2014 Splinter Cell: Blacklist ~33:33–35:54](https://www.youtube.com/watch?v=OG2opgJzSWY&t=2013s)
- **Assassin's Creed III jumps:** keyframed jump attempts "didn't have the correct weight". The team mocapped parkour performers, using an air ramp to launch a stuntman, then keyframed heavily on top. Animators added the anticipation before the jump and fixed the landings. About 16 jump lengths had to blend with each other, which took 3–4 revision passes for consistency. — [Jonathan Cooper, iAnimate Animation Podcast Ep. 10 ~27:09–28:26](https://www.youtube.com/watch?v=IwrsJsgOX2M&t=1629s)
- **Squash on landing / stretch on takeoff**, and in games extend limbs if bones can't scale. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- **Correcting jump height:** scale the vertical *velocity* rather than adding displacement evenly. Likewise, to add root motion, scale the speed curve proportionally so stationary portions stay at zero and the feet don't slide. — [Delannoy 2016](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)

**Momentum, inertia and transitions in real people**
- Real people don't crossfade. If you are waving and decide to drop your arm, it continues outward with the wave's momentum, then comes down. Crossfades let a wave "bleed" into the next action, which no human does. — [David Bollo, GDC 2018 Inertialization ~4:39–5:43](https://www.youtube.com/watch?v=BYyv4KTegJI&t=279s)

### Inferences
- **Converting walk timing to 60 fps** (arithmetic): 12 frames at 24 fps = 0.5 s per step = 30 frames at 60 fps. Brisk (8 frames) = 0.33 s = 20 frames. Heavy (16 frames) = 0.67 s = 40 frames.
- Rosen's surveyor-wheel approach means cycle *rate* should come from ground speed divided by stride length, not a fixed frame count. That is the more robust choice for a procedural or code-driven animator.
- **Bounce height:** with half-period T between footfalls, ballistic fall ≈ ½·g·(T/2)². Doubling cadence quarters the vertical bob. This lets you derive pelvis bob from cadence instead of hand-tuning it.
- **Heavy vs light, as code-side levers** synthesised from Unger, Cooper and Becker:
  - heavy: longer anticipation and push-off, slower ease out of impacts, more down-pose compression, less squash and stretch, broken arcs at stops, stable head;
  - light: shorter contacts, more air time, more drag and overlap on appendages.

### Gaps
- **Williams' walk was not verified.** I found no authoritative (book-sourced) per-frame pose placement for his walk, and no run timings (frames per step for a run, which frame is airborne).
  - Williams' four-pose "contact, down, passing, up" terminology appears only in search snippets, so it is unverified here.
  - A search snippet attributed to Adobe placed down/recoil at frames 3/15, passing at 7/19 and high at 10/22, and suggested adding frames at passing for floaty cycles. The Adobe page I fetched does not contain this, so it is dropped as unverified.
  - A forum snippet gave 12–14 frames per step for an adult run. It is unverified and probably mixes per-step and per-cycle counts.
- **No numbers for starts, stops, turns and pivots.** No source gave frame counts for these, and coverage of them is thin overall. The best leads are Cooper's AC3 remark about feet pivoting on the ball of the foot (Q3) and Bollo's transition maths.
- I found no primary-source numbers for jump anticipation or landing-recovery frame counts, beyond Cooper's qualitative guidance and Rosen's spring approach.
- The Alan Becker walk and run cycle videos (`2y6aVz0Acx0`, `jggdbxTJPG4`) were found, but their transcripts did not load in the transcript panel. NOT RETRIEVED.

---

## Q3. Game-specific concerns: responsiveness vs realism, cycles and loop seams, transitions, idles, mocap cleanup, layering procedural on mocap

### Takeaway
1. Gameplay comes first ("do no harm"): input drives physics, and animation drapes on top.
2. Responsiveness comes from:
   - very short blends (about 2 frames for snappy actions);
   - starting reactions on an already-big pose;
   - putting anticipation at the end;
   - an animator-set frame where control returns.
3. Smoothness comes from:
   - inertialization (momentum-preserving transitions);
   - springs;
   - layered additive and physics detail.
4. Mocap must be pushed, cleaned (feet, shoulders, neck, contacts) and tightened in time.

### Cited Findings

**Responsiveness vs realism**
- **The core trade-off.** Mario maps input straight to acceleration with minimal animation. Prince of Persia's rotoscoping is smooth but mostly ignores input during transitions, which adds latency. Rosen's answer:
  - build controller → acceleration → physics first;
  - layer all animation on top without ever interfering with it;
  - players then call it "intuitive and responsive", not "floaty or sluggish".
  He calls this a Hippocratic oath for game animation: first, do no harm to gameplay. — [Rosen ~0:56–4:32](https://www.youtube.com/watch?v=LNidsMesxSE&t=56s)
- **Face the actual velocity, not the stick direction**, so sliding along a wall turns the character to face along it. — [Rosen ~4:41–5:00](https://www.youtube.com/watch?v=LNidsMesxSE&t=281s)
- **Let the animator mark the frame where control returns**, so follow-through plays when there is no new input and is cut when there is. Engines without this force animators to cut actions short. Overlong follow-through makes a character feel unresponsive. — [Cooper excerpt](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games)
- **Blend lengths:** early blends of 7, 10 and 12 frames felt sluggish. A 2-frame blend works for responsive actions: you can cut into animations more than you'd expect. — [Alex Lehmann ~3:09–3:34](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=189s)
- **Hit reactions:** don't start them from idle. Start at the big recovery pose (skip the build-up), and push that pose as big as possible. The hit reads as bigger and more responsive. — [Young Vo ~16:47–18:50](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=1007s)
- **Death impacts:** removing the blend on the final bullet impact, cut to about 2 frames, gave the "snap" that made bullets feel violent. Deaths were then varied by hit location, speed and direction. — [Kristjan Zadziuk, Splinter Cell ~47:31–49:25](https://www.youtube.com/watch?v=OG2opgJzSWY&t=2851s)
- **Big, high-energy action starts hide velocity mismatches** (viewers are less sensitive when lots of energy is already being spent). Cutting early also gives control back sooner. — [Bollo Q&A ~39:16–40:34](https://www.youtube.com/watch?v=BYyv4KTegJI&t=2356s)
- **Interruptible spring transitions:** in Receiver, small gun-handling steps are spring-interpolated between 2–3 keyframes and can be interrupted at any moment, while still looking natural. — [Rosen, second half of talk (after ~13:20)](https://www.youtube.com/watch?v=LNidsMesxSE)
- **Analog input:** wait for the stick to settle (a windowed average over a few frames) before triggering stops or turns. Otherwise a 180° flick passes through centre and triggers a stop. The added latency was imperceptible once tuned. — [Delannoy 2016](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- **The "how does it feel" checklist:**
  - Does it read?
  - Should control be taken away, and when does it come back?
  - When can it be interrupted?
  - What plays most often before and after it, and is a custom transition worth making?
  - Put it in game and hand the controller to someone else.
  — [Kristjan Zadziuk, GDC 2017 Tricks ~35:38–37:02](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=2138s)
- **Static and moving versions of the same move,** picked by stick deflection or speed. Moving takedowns carry inertia; static ones give precision. A movement pillar of keeping the character in motion ("everything in motion") blurred the lines between locomotion, traversal and melee. — [Kristjan Zadziuk, Splinter Cell ~33:33–37:15](https://www.youtube.com/watch?v=OG2opgJzSWY&t=2013s)

**Transitions (starts, stops, turns; blending vs inertialization)**
- **Inertialization** (Gears of War 4):
  - Switch to the target animation instantly.
  - Record the pose offset and velocity (by finite difference) at the switch.
  - Decay the offset to zero over the blend time with a quintic polynomial.
  - Only the target is evaluated, so the per-frame cost is fixed. With crossfades, everyone transitioning at once (10 players at 60 fps at match start) doubled animation cost.
  — [Bollo ~1:34–6:21](https://www.youtube.com/watch?v=BYyv4KTegJI&t=94s)
- **Inertialization design goals:**
  1. Leave the authored animation exactly as made outside the transition (for gameplay, e.g. muzzle position).
  2. Smooth and momentum-preserving.
  3. **No overshoot**: stay between the two poses, to avoid hyperextension and body clipping.
  — [Bollo ~7:33–9:00](https://www.youtube.com/watch?v=BYyv4KTegJI&t=453s)
- **Inertialization evolution and maths:**
  - A plain fade of the offset has a velocity kink (visible slow-down then speed-up).
  - A quintic that matches the initial velocity overshoots.
  - The fix: choose the initial acceleration so jerk is zero at the end, clamp velocity heading away from the target to zero, clamp acceleration to ≥ 0, and shorten the duration to t1 = min(t1, −5·x0/v0) so it never overshoots.
  - The quintic form came from biomechanics literature on human movement.
  — [Bollo ~9:58–20:09](https://www.youtube.com/watch?v=BYyv4KTegJI&t=598s)
- **Inertialization for vectors and rotations:**
  - Vectors: inertialize the *magnitude* along the offset's direction, projecting the previous offset onto that direction, rather than each of x/y/z separately (per-axis treatment finishes axes at different times).
  - Quaternions: use the angle about the offset axis, via swing-twist decomposition.
  - Crossfades between periodic motions with different periods produce artifacts that inertialization avoids.
  — [Bollo ~20:09–28:56](https://www.youtube.com/watch?v=BYyv4KTegJI&t=1209s)
- **Spring-based inertialization:** store the source−destination offset in position and velocity, decay it each frame with a critically damped "decay" spring parameterised by **halflife** (the time for the distance to the goal to halve), and add it to the playing animation.
  - The exact damper is `x = lerp(x, g, 1 − exp(−ln2·dt/halflife))`, which is frame-rate independent.
  - The critically damped spring uses damping `d = 4·ln2 / halflife`.
  - Unlike Bollo's polynomial, this can overshoot.
  — ["Spring-It-On: The Game Developer's Spring-Roll-Call", theorangeduck.com, 2021](https://theorangeduck.com/page/spring-roll-call) (WEBFETCH-SUMMARY; author not named on the page, which links the GitHub handle "orangeduck")
- **Springs as character controllers:** spring position = velocity, spring velocity = acceleration, goal = input velocity. Evaluating at future dt predicts the trajectory, as used by motion matching. — [orangeduck 2021](https://theorangeduck.com/page/spring-roll-call) (WEBFETCH-SUMMARY)
- **Spring transitions replace authored transition clips:** a stand↔crouch spring works for any standing or crouching pose, which avoids a combinatorial explosion of transitions. Rosen's whole movement set was **13 keyframes**. — [Rosen ~8:01–8:22, 10:25–10:33](https://www.youtube.com/watch?v=LNidsMesxSE&t=481s)
- **Don't let the outgoing clip run out of frames mid-blend.** A frozen pose reads as zero speed. Start the blend while more frames remain than the blend length. — [Delannoy 2016](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- **The idle is the hub.** Design it first, keep every move's start and end consistent with it, and treat the idle as a motion, not a single pose that things ease into. — [Mariel Cartwright ~3:15–4:35](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=195s)

**Cycles and loop seams**
- **Looping dense data (mocap or simulation):** on an animation layer, key every control on frame 1, copy that key to the last frame, and the clip blends into its own start. About 30 seconds of work. — [Alex Lehmann ~4:30–5:27](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=270s)
- **Non-standard loops** (Splinter Cell's "variety node"): one long sequence split into marked sub-clips A, B, C… that the engine plays in sequence, or randomised, on top of the base set. Used for a poisoned stagger with wall leans: replace 6–7 animations of the base set and mark them A, B, C…. **Replacements**: swapping just a couple of the base walk set's animations produced an injured walk that recovers over the opening scene. — [Kristjan Zadziuk ~25:55–27:54](https://www.youtube.com/watch?v=OG2opgJzSWY&t=1555s)
- **Variety in repeated actions:** break actions into small spring-interpolated stages, then randomise the stages. A stuck cartridge or a partial fill makes each reload different. — [Rosen, Receiver section (after ~13:20)](https://www.youtube.com/watch?v=LNidsMesxSE)

**Idles with life (breathing)**
- **Last of Us Part II breathing system:**
  - Each character has a "heart rate" from 0.0 to 1.0, driven by tension state (ambient / stealth / combat) × sprinting.
  - The target snaps immediately, and the current value slews toward it. Example: 0.3 of change over 18 s for combat sprint.
  - Growth rates differ per character. Joel tires faster than a lighter-footed companion; the auto-caption says "La", most likely Ellie.
  - As heart rate rises, gaps between breaths shrink and breath volume and pitch rise.
  — [Naughty Dog audio team, GDC 2023 "Breathing Life Into The Last of Us" ~9:28–17:25](https://www.youtube.com/watch?v=8PEcUX4HA8Q&t=568s)
- **Breath sounds drive facial animation:** each breath sound selects one of a set of facial breath animations (each 30 frames). The animation is time-stretched or compressed to the breath's duration and weighted by heart rate (brows lower when exhausted). Abby's vertigo used shoulder animation. Scripts can "spike" heart rate at narrative beats. This was built for motion-matched characters, where hand-tagging animation frames was not feasible. — [Naughty Dog GDC 2023 ~27:04–33:51](https://www.youtube.com/watch?v=8PEcUX4HA8Q&t=1624s)
- **Idles need weight shifts and overlapping fidgets** so the character never fully stops. — SNIPPET only, via search: [AnimSchool blog](https://blog.animschool.edu/?p=709), [Animation Mentor](https://www.animationmentor.com/?p=4527)
- **Context-aware idle and navigation layers:** the "closer than ever" blend made Sam progressively stealthier as he neared an enemy, then reach back to the knife. NPCs were given idle activities that explain why their back is turned (washing face, phone, loading boxes). — [Kristjan Zadziuk ~44:17–47:31](https://www.youtube.com/watch?v=OG2opgJzSWY&t=2657s)
- **Head stability and look-at:** a look-at with the torso and head aimed separately makes characters seem alive and aware. — [Rosen ~12:15–12:39](https://www.youtube.com/watch?v=LNidsMesxSE&t=735s)

**Mocap cleanup and editing**
- **Typical raw-mocap problems** (Splinter Cell abductions): too slow for gameplay, broken hand contacts, messy foot positions, shoulders too high and neck pushed forward. Fixes:
  - accentuate lines of action and aggression;
  - clean the feet;
  - fix shoulder and neck positions;
  - keep each move within **5 seconds maximum**.
  A move took about 1 week of animator time early in the project and about 1 day by the end. — [Kristjan Zadziuk ~21:59–25:55](https://www.youtube.com/watch?v=OG2opgJzSWY&t=1319s)
- **Running a mocap shoot:**
  - keep few people on set and one clear director;
  - give the performer goals ("start here, end there, make it look badass") rather than choreography;
  - schedule exhausting moves (crouch work) with performer fatigue in mind;
  - use a stunt partner who doesn't anticipate the hits.
  — [Kristjan Zadziuk ~17:06–20:34](https://www.youtube.com/watch?v=OG2opgJzSWY&t=1026s)
- **Override-layer trick for dense data:** add an override layer at weight 0, key only the important poses (contacts, keys), then set the weight to 1. You get a keyframe-able version on top while the raw data stays untouched beneath for reference. — [Jay Hosfelt ~25:43–27:13](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1543s)
- **Quick retarget:** pose the new character only at the "registration" frames (contacts) on a layer. Clean hitches by attaching IK to a motion-path curve and editing the curve. — [Billy Harper ~21:22–24:11](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1282s)
- **Review at 1/4 speed** to expose arc breaks and over-aggressive weight shifts, at the polish stage. — [Kristjan Zadziuk, GDC 2017 Tricks ~34:25–35:29](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=2065s)
- **Rotoscoping is a valid way to learn complex body motion.** One speaker reported 8 hours for a 13-second clip. — [Speed round, GDC 2016 Tricks ~32:53](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1973s)
- **Act it out or sound it out** to check timing against your own body. — [Mariel Cartwright ~6:37](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=397s); [Jean-Denis Haas ~19:56](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1196s)
- **Batch problems:** for large animation sets, write verification and fix-up scripts rather than fixing by hand. — [Delannoy 2016](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)

- **Mocap vs keyframe split (Cooper, AC3):**
  - Mocap is ideal for the "less interesting" animations: weight shifts, standing, a single step, opening a door.
  - Moves a human can't perform need animators, and any mocap used for them ends up changed beyond recognition.
  - Earlier Assassin's Creed games relied on hand-made transitions "going everywhere", which no animator wants to make. AC3 looked for systems to cut them.
  — [Cooper, iAnimate podcast ~15:37–17:14](https://www.youtube.com/watch?v=IwrsJsgOX2M&t=937s)
- **Foot IK always on (AC3):** IK had previously been switched on only when the character stopped. AC3 ran foot IK all the time, including in fights and on slopes up to 45°, with the upper body angling to compensate. On direction changes, feet stay planted and pivot on the ball of the foot rather than sliding. Cooper credits Splinter Cell as the first game he saw do this. — [Cooper, iAnimate podcast ~35:40–38:33](https://www.youtube.com/watch?v=IwrsJsgOX2M&t=2140s)

**Layering procedural on mocap or keys**
- **Additive and partial layers:** the base layer holds the big motion and timing, and the detail layer holds small curves (shakes, jiggle). "Keep big curves big and little curves little", so weight can be retuned without breaking timing. — [Zach Lowery ~13:22–15:39](https://www.youtube.com/watch?v=VIgHW4ddHLc&t=802s)
- **Memory and authoring savings from layers:**
  - one one-handed base set plus a weapon-arm layer replaced separate zero-, one- and two-handed sets, saving about 6 MB;
  - mirroring half the cover system saved about 4 MB;
  - streamed animation bundles saved about 6 MB;
  - the budget went from 34 MB to about 17 MB.
  — [Kristjan Zadziuk ~28:43–33:16](https://www.youtube.com/watch?v=OG2opgJzSWY&t=1723s)
- **Upper/lower body splits:** splitting at spine1 for upper-body-only actions looks disconnected. Instead, drive the hips with strafe clips plus a root rotation offset, so the hips swivel under the upper-body action. — [Jay Hosfelt ~27:13–28:36](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=1633s)
- **IK:** two-bone IK is simple trigonometry. Overgrowth's ledge climbing was one keyframe plus IK. Rosen prefers interpolating between authored extremes (holding a small ball vs a large ball), or an additive layer, over heavy IK, because animating through IK feels like animating in a text editor. — [Rosen ~11:13–12:08 and Q&A](https://www.youtube.com/watch?v=LNidsMesxSE&t=673s)
- **Reusable procedural curves:** if animators keep hand-keying the same detail (such as a punch overshoot), turn it into a reusable curve applied to a single key. Code should offload repetitive work so animators can focus on performance. — [Rosen, closing section](https://www.youtube.com/watch?v=LNidsMesxSE)
- **Active and delayed ragdoll:**
  - Delay the ragdoll so the victim can react (clutch a wound) before collapsing.
  - Pose matching: joint constraints hold the current animated pose.
  - Falling: flail between 3 keyframes when far from a surface, curl up when close, put arms out if the surface is in front.
  — [Rosen, ragdoll section](https://www.youtube.com/watch?v=LNidsMesxSE)
- **Powered ragdoll on top of animation** (Uncharted 4):
  - Drive rigid bodies with both local-space motors *and* a world-space keyframe controller at the same time.
  - Use soft motors (low tau) for follow-through and overlap, and the keyframe controller for stability.
  - Weights are set per rigid body, and parent acceleration is capped to absorb spikes from sudden player direction changes.
  - Start max friction torque at about 20% of mass.
  - Key hands and feet for contacts, make the spine weak for overlap and the arms strong for climbing.
  - Blend a stiffer profile in while the stick is pressed and a looser one when it is released.
  - Hit reactions stayed authored animation; ragdoll was for deaths.
  — [Michal Mach, GDC 2017 "Physics Animation in Uncharted 4" ~5:17–40:15](https://www.youtube.com/watch?v=7S-_vuoKgR4&t=317s)
- **Ragdoll practicalities** from the same talk:
  - No ragdoll is better than a broken one: run a profile only while the current animation carries an event enabling it.
  - Leg ground-clipping on bumpy terrain was fixed by a profile where the legs match the animation 100% with zero friction.
  — [Michal Mach ~39:29–49:11](https://www.youtube.com/watch?v=7S-_vuoKgR4&t=2369s)
- **Rotational springs for accents:** a rotational spring on the gun accents recoil, footsteps and magazine slams. Shadow of the Colossus models a lost grip as a two-part pendulum (hand→chest, chest→legs) applied over flailing animation. Rain World's tail is always simulated, which smooths every state change. — [Rosen, later section](https://www.youtube.com/watch?v=LNidsMesxSE)
- **Profile the ugliest thing first:** find the stupidest-looking situation, such as sliding along a wall, which exposes the collision sphere, and fix it. In Overgrowth that became a wall-run that players loved. — [Rosen, refinement section](https://www.youtube.com/watch?v=LNidsMesxSE)
- **Polish where players look:** about 20% of animations are seen about 80% of the time, so use play metrics (or watch playtesters) to pick them. Making a female or injured set from an existing one often needs only about 20% of the clips replaced. — [Simon Unger ~7:28–9:33](https://www.youtube.com/watch?v=_1j5Tf6ulII&t=448s)

### Inferences
- **For an AI that animates by code**, the most transferable approach is Rosen's:
  - a small set of authored key poses (pass/reach per gait, crouch, jump, tuck);
  - interpolated with cubic or spring curves;
  - cycle phase driven by distance travelled;
  - procedural acceleration tilt, ballistic bounce, spring landing absorption and per-bone softness;
  - inertialization for every state change;
  - IK only for contacts and look-at.
  This keeps responsiveness by construction, because physics is never overridden.
- **Responsiveness defaults** synthesised from Lehmann, Vo, Zadziuk and Bollo:
  - blend into player-initiated actions in about 2 frames, or inertialize;
  - start hit reactions mid-reaction;
  - put a "control returns here" marker on every action;
  - let follow-through play only when there is no new input.
- **Mocap-to-game recipe** synthesised from Zadziuk, Hosfelt, Delannoy and Cooper:
  1. Trim and speed up.
  2. Fix contacts and feet.
  3. Lower the shoulders and pull the neck back.
  4. Push lines of action.
  5. Keep root motion texture, subtracting only the linear distance.
  6. Loop with an offset layer.
  7. Review at 1/4 speed and in silhouette.

### Gaps
- I found no transcript or slides for these: Naughty Dog's TLOU2 motion-matching animation talk (speaker and year unverified; not found on YouTube), Ghost of Tsushima's animation talk, "Animating the 3rd Assassin", Guerrilla's human-character animation, and EA or Ubisoft mocap-cleanup talks specifically. These were either not found on YouTube by my searches or not attempted. GDC Vault slide PDFs were not accessed.
- Found on YouTube but **not read** for lack of time:
  - "Animation Bootcamp: 2018 Tricks of the Trade" (`o1tti636Kag`)
  - "Bringing Life to the Machines of Horizon Zero Dawn" (`50mIKB-NACU`, 58 min)
  - "Physical Animation in Star Wars Jedi: Fallen Order" (`TmAU8aPekEo`)
  - "Animating Dauntless" (`6TB62YKHwRQ`)
  - "Script to Screen: Marvel's Spider-Man" (`r_rJJyIPrmM`)
  - "First Person Animation of Overwatch" (`7t0hLZd_8Z4`)
  - "Animation Prototyping for Games" (Jay Hosfelt, `a-zKMzboOec`; transcript loaded but not read)
  - "Rocket Man: Creating Flight for Anthem" (`mPtrUFDZzWI`)
- I found no numeric guidance for foot-plant detection thresholds or mocap noise filtering in any source read.

---

## Q4. Source ledger: title, speaker, year, length, where it was read, read-status, key lessons

### Takeaway
Eight long-form talks and videos were read from YouTube's auto-transcripts:
- in full: Rosen 2014, Tricks of the Trade 2016, Tricks of the Trade 2017, Alan Becker's 12 principles;
- in large part: Splinter Cell: Blacklist (to ~52 of 56 min) and Bollo (maths section verbatim, rest via keyword windows);
- in part: the Naughty Dog breathing talk (0–39 min), plus two read via keyword windows only: Uncharted 4 physics, and the Cooper AC3 podcast (a ninth source). The richest sources for a code-driven animator are Rosen 2014 (procedural approach), Bollo 2018 (inertialization maths) and the two Tricks of the Trade sessions (rules of thumb). Book sources (Cooper, Williams) were reached only through an excerpt or snippets.

### Cited Findings

| # | Title | Speaker(s) | Year | Length | Where read | Status | Key lessons |
|---|---|---|---|---|---|---|---|
| 1 | Animation Bootcamp: An Indie Approach to Procedural Animation | David Rosen (Wolfire) | GDC 2014 | 26:13 | [YouTube GDC](https://www.youtube.com/watch?v=LNidsMesxSE) auto-transcript | TRANSCRIPT-FULL | 13 keyframes total; physics-first ("do no harm"); surveyor-wheel cycles; cubic and spring interpolation; spring landings; acceleration tilt; per-bone softness; delayed and active ragdoll; reusable procedural curves |
| 2 | Inertialization: High-Performance Animation Transitions in Gears of War | David Bollo (Microsoft / The Coalition) | GDC 2018 | 43:17 | [YouTube GDC](https://www.youtube.com/watch?v=BYyv4KTegJI) | TRANSCRIPT-PARTIAL (first ~24 min, through the maths, read verbatim; rest via keyword windows) | Momentum-preserving transitions; quintic with zero end jerk; no-overshoot clamps; magnitude-only vector handling; swing-twist; fixed cost |
| 3 | The Best Animation Tricks of the Trade (2016) | Alex Lehmann (Riot), Simon Unger (Phoenix Labs), Amy Drobeck-Jones (5th Cell), Jean-Denis Haas (ILM), Billy Harper (Sucker Punch), Jay Hosfelt (Epic) | GDC 2016 | 34:55 | [YouTube GDC](https://www.youtube.com/watch?v=_1j5Tf6ulII) | TRANSCRIPT-FULL | 2-frame blends; anticipation at the end; pose C; loop via layer; force and inertia; head stability; 80/20 polish; offset-key overlap; override-layer mocap editing; keep root-motion texture; vary timings |
| 4 | 2017 Animation Bootcamp: Tricks of the Trade | Kristjan Zadziuk (host, Ubisoft), Mariel Cartwright (Lab Zero), Zach Lowery (Boss Key), Young Vo (Sparkypants), John Paul Rhinemiller (Vicarious Visions), Almudena Soria (Naughty Dog) | GDC 2017 | 38:34 | [YouTube GDC](https://www.youtube.com/watch?v=VIgHW4ddHLc) | TRANSCRIPT-FULL | Idle first; act it out; 4–6 frame holds; base vs detail layers; hit reacts from the recovery pose; decision pose; comfort and weight-shift mechanics; push mocap; 1/4-speed review; feel checklist; physics enhances, never replaces |
| 5 | Animating the Spy Fantasy of Splinter Cell: Blacklist | Kristjan Zadziuk (Ubisoft Toronto) | GDC 2014 Animation Bootcamp | 55:55 | [YouTube (speaker's channel)](https://www.youtube.com/watch?v=OG2opgJzSWY) | TRANSCRIPT-PARTIAL (read verbatim to ~52 min; last ~3 min not read) | Mocap shoot practice; mocap fixes (shoulders, neck, feet, contacts, ≤5 s); everything in motion; static vs moving variants; layers and mirroring for memory; 2-frame death snap; proximity-blended stealth idle |
| 6 | Physics Animation in Uncharted 4: A Thief's End | Michal Mach (Naughty Dog) | GDC 2017 | 55:05 | [YouTube GDC](https://www.youtube.com/watch?v=7S-_vuoKgR4) | TRANSCRIPT-PARTIAL (keyword windows across the whole talk) | Motors plus keyframe controller together; per-body weights; acceleration capping; profiles blended by input; key hands and feet; ragdoll only via animation events |
| 7 | Breathing Life Into 'The Last of Us': Part I and II | Naughty Dog audio team (two presenters; auto-captions give "Bo" and "Jesse") | GDC 2023 | 63:32 | [YouTube GDC](https://www.youtube.com/watch?v=8PEcUX4HA8Q) | TRANSCRIPT-PARTIAL (0–39 min) | Heart-rate value with slew; breaths drive 30-frame facial animations stretched to breath length; works with motion matching |
| 8 | 12 Principles of Animation (Official Full Series) | Alan Becker | 2017 (year not shown on page; series date) | 24:03 | [YouTube](https://www.youtube.com/watch?v=uDqjIdI4bF4) | TRANSCRIPT-FULL | Definitions and examples for all 12 principles; in-between count vs meaning table; volume conservation; twinning; push exaggeration then back off |
| 8b | Animation Innovations with Jonathan Cooper on Assassin's Creed 3 (iAnimate Animation Podcast Ep. 10) | Jonathan Cooper (interviewed) | c. 2012 (not stated on page; inferred from AC3 timing) | 50:09 | [YouTube iAnimate](https://www.youtube.com/watch?v=IwrsJsgOX2M) | TRANSCRIPT-PARTIAL (keyword windows) | Mocap for mundane moves, keys for superhuman; jumps = mocap plus heavy keys, ~16 blended jump lengths; foot IK always on; feet pivot instead of sliding |
| 9 | The 12 principles of animation in video games (excerpt of *Game Anim*, ch. 3) | Jonathan Cooper | 2019 (book 2019; 2nd ed. 2021) | ~17-min read | [Game Developer](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games) | WEBFETCH-SUMMARY | Each principle applied to games; control-return frame; telegraphing; asymmetric easing examples; faked squash and stretch |
| 10 | Common Mistakes in Game Animation | JC Delannoy | 2016 | article | [Game Developer](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation) | WEBFETCH-SUMMARY | Input settling; blend-frame starvation; long crossfades hide anticipation; scale speed curves, not displacement |
| 11 | Spring-It-On: The Game Developer's Spring-Roll-Call | Author not named on page (site theorangeduck.com) | 2021 | article | [theorangeduck.com](https://theorangeduck.com/page/spring-roll-call) | WEBFETCH-SUMMARY | Halflife-parameterised critically damped springs; spring inertialization; spring character controller |
| 12 | Deep Dive: Physics-based animation in Gibbon: Beyond the Trees | Eddy Boxerman | 2022 | article | [Game Developer](https://www.gamedeveloper.com/programming/deep-dive-physics-based-animation-in-gibbon-beyond-the-trees) | WEBFETCH-SUMMARY | COM-first LOD chain credited to Rosen; ballistic phases; perpendicular grab rule |
| 13 | Movement: Walk Cycle (course page) | Monmouth University animation | n.d. | page | [monmouth.edu](https://animation.monmouth.edu/instruct/?p=351) | WEBFETCH-SUMMARY | 24-frame walk layout (contacts 1/13, downs 4/16, push-offs 10/22) |
| 14 | Overgrowth animation re-implementation (student project) | Texas A&M CSCE student | 2016 | page | [tamu.edu](https://people.engr.tamu.edu/sueda/courses/CSC474/2016W/demos/ismithgr/index.html) | WEBFETCH-SUMMARY | Confirms 4 keys per gait (pass and reach × L/R); transitions start from the current pose |
| 15 | *The Animator's Survival Kit* | Richard Williams | 2001 / expanded 2009 | book | Not read (scan found on archive.org; not used) | NOT RETRIEVED | Only the contact/down/passing/up terminology, via secondary sources |
| 16 | *Game Anim: Video Game Animation Explained* (full book) | Jonathan Cooper | 2019; 2nd ed. 2021 | book | Only the ch. 3 excerpt (#9) | NOT RETRIEVED beyond the excerpt | — |
| 17 | Adobe "Animation walk cycle" | Adobe | n.d. | page | [adobe.com](https://www.adobe.com/creativecloud/animation/discover/animation-walk-cycle.html) | WEBFETCH-SUMMARY | Four stages (two contacts, two passings); up/down poses optional; "8 frames" with an unclear unit |
| 18 | Walk Cycle #1 Analysis | Animated Cartoon Factory (brianlemay.com); author not stated | n.d. | page | [brianlemay.com](https://www.brianlemay.com/Pages/animationschool/animation/1stsemesteranimation/walks/walkcycle1a.html) | WEBFETCH-SUMMARY | Frames per step vs steps per second (8/10/12/16/24); 12 = natural walk |
| 19 | AnimSchool / Animation Mentor idle posts; walk-run timing forum | various | various | pages | search results | SNIPPET | Idle weight shifts and fidgets; unverified run timing |

### Inferences
- Talks hosted on YouTube with auto-captions were the reliable route to full content. GDC Vault pages gave only metadata, and third-party transcript sites returned empty shells to WebFetch.
- The Tricks of the Trade format (6 speakers × 3 tips) gives the densest rules of thumb per minute. The 2018 edition (`o1tti636Kag`) is the obvious next read.

### Gaps
- **YouTube searches and what they found:**
  - **Jonathan Cooper:** found only interviews and podcasts, no GDC talk by him. The iAnimate AC3 podcast was read (#8b). A gameanim.com site search turned up his write-ups of other speakers' talks, not talks he gave.
  - **"Animating the 3rd Assassin":** not found as a talk; the Cooper AC3 podcast substitutes.
  - **TLOU2 motion-matching animation talk:** not found. The "Michal Mach, 2021" attribution in Q3 Gaps comes from memory and is **unverified**.
  - **"Making Movement Feel Good":** not found. Related finds, not read: "Game Feel: Why Your Death Animation Sucks" (`pmSAG51BybY`) and Zadziuk's "GDC 2016 - Motion Matching, The Future of Games Animation... Today" (`KSTn3ePDt50`).
  - **Ghost of Tsushima:** not found (the only GoT GDC talks were on wind and streaming).
  - **Not searched or not found:** Guerrilla's human animation, "The Animation of Gears" (only Bollo and a motion-warping flash-forward were found), EA/Ubisoft mocap-cleanup talks.
- **Recency (task asks for currency as of December 2026):** no source from 2024–2026 was read. The newest is 2023 (Naughty Dog breathing). 2024–2025 searches surfaced these, all **not read**:
  - "Animation Variety Hour – GDC 2024" (AnimationExchange, `FQYqoHgrDX4`);
  - "Riot Games: Animation Workflow Hacks…" (GDC 2025 Dev Summit, `yVJqwj0V2Z4`);
  - "Machine Learning Summit: Ragdoll Motion Matching" (`JZKaqQKcAnw`).
  The fundamentals above are long-standing, but newer practice (ML locomotion, current motion matching) is not covered here.
- **Note on the call budget:** the work exceeded the researcher's ~15-call guideline (about 60 tool calls in all), because transcripts had to be pulled through the browser pane one talk at a time.
