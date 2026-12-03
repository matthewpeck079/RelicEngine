# Why indie/solo game character animation looks fake, stiff or goofy, and the fixes professionals recommend

Note on sourcing: these notes come from about 20 search and fetch calls. Primary professional sources I fetched and read:
- Simon Unger (lead animator, IO Interactive)
- Ricardo Flores (Anthem player animation lead, BioWare)
- JC Delannoy (sports-game animation programmer and blogger)
- Mike Jungbluth (animator)
- Christopher Totten (game animator)
- Raffi Yaniger (animation supervisor, film/VFX rather than games)
- Epic's official IK Retargeter docs
- the Motion Matching for Unity authoring guide (tool vendor docs)

I could not reach the text of Jonathan Cooper's *Game Anim* book. The gameanim.com pages I fetched held only titles and intros. Points marked "(forum)" or "(search snippet only)" are weaker evidence.

## Typical faults: cause, how to spot it, and the fix

### Takeaway
Most "fake" looks come from a mismatch between the animation data and the game systems driving it:
- root speed versus planted-foot speed, which causes sliding
- blend timing versus the frames left in the clip, which causes popping, stalls and hidden anticipation
- feet locked as a pivot instead of the body turning around the centre of mass, which causes stiff turns
- systems fighting each other

Professionals fix the data first: lock contacts, scale speed curves, keep vital poses outside the blend window. They do not hide it with procedural layers. Weight comes from force and anticipation, kept even when blends are very short.

### Cited Findings

**Foot sliding / skating**
- Cause: sliding usually means root motion does not match foot contact. Fix it by locking planted feet with foot IK, making sure the planted foot is truly stationary, and matching root speed to foot speed. — [Motion Matching for Unity: Animation Guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- How to spot it: verify that each clip moves across the floor without skating, sliding or floating. Play loops for at least 3 cycles and watch for:
  - pops and root jumps
  - velocity changes
  - floating and ground penetration
  - foot contact problems

  — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Root motion setup in that guide:
  - Bake root rotation and Y position into the pose.
  - Leave root XZ unbaked so the horizontal motion drives the character and its velocity.
  - Keep character scale at 1.0.

  — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Retargeting cause: when the source and target characters have very different leg lengths and stances, leg retargeting is imperfect and the feet slide. — [Epic: Fix foot sliding with IK Retargeter](https://dev.epicgames.com/documentation/en-us/unreal-engine/fix-foot-sliding-with-ik-retargeter-in-unreal-engine)
- Epic's fix, step by step:
  1. Extract a per-foot translation-speed curve from the toe/ball bone with a Motion Extractor modifier. Flat low parts of the curve are planted frames.
  2. Turn on "Speed Planting" in the IK Retargeter, with a speed threshold just above the flat part of the curve (their example uses 30).
  3. Pin the feet with Full Body IK goals, rooted at the pelvis.
  4. Set preferred angles on the thigh and calf (thigh −45°, calf +45°) so the knees bend correctly.

  — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/fix-foot-sliding-with-ik-retargeter-in-unreal-engine)
- Stride warping adjusts the animated stride to match capsule speed, using the foot bones. It only works when the clip has real root motion. One user's custom Blender-exported clip had a root-motion delta near zero, so warping did nothing (forum). — [Epic: Pose Warping](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine); [Unreal forum](https://forums.unrealengine.com/t/custom-animation-doesnt-work-for-stride-warping-but-retargeted-lyra-anims-work-fine/1593986)
- Matching max walk speed to the clip's speed reduces forward/back sliding but not sideways sliding (forum). — [Unreal forum](https://forums.unrealengine.com/t/i-buy-animtaions-form-marketplace-but-when-i-walk-my-character-is-sway/793435)
- A cause of idle drift and sliding: extra displacement (for example, reaching a door knob) gets spread evenly across every frame, including the stationary ones. The fix is to scale the existing speed curve proportionally, so stationary segments stay at zero velocity. The same applies to jumps: spreading displacement evenly between take-off and landing looked unnatural, and scaling vertical velocity looked natural. — [JC Delannoy, "Common mistakes in game animation", Game Developer](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- One mocap cleanup guide says even small amounts of foot slide "destroy the illusion of weight and contact" (search snippet only). — [MocapOnline cleanup workflow](https://mocaponline.com/blogs/mocap-news/mocap-data-cleanup-workflow)

**Popping transitions / wrong blend times**
- Cause: the outgoing clip runs out of frames before the blend ends. The blender then holds a static pose with no defined velocity, which reads as a stall.
  - How to spot it: a break in the blended speed curve during the transition.
  - Fix: start the blend while the outgoing clip still has more frames left than the blend length.

  — [Delannoy, Game Developer](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- Cause: a long crossfade hides the anticipation at the start of the incoming clip, because the old clip still dominates the pose.
  - Fix: author clips so vital poses don't appear until the incoming clip has enough blend weight. Their baseball example: don't start the actual swing too early. Alternatively, vary the blend type or length dynamically.

  — [Delannoy](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- Cause: reacting to analog stick values before they settle. A 180° flick passes through zero or through 90°, which fires a stop clip or a wrong turn.
  - Fix: compare a windowed average of the last few frames with the current value. This adds a few frames of latency, which players did not notice once it was tuned.

  — [Delannoy](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- Pro numbers: Anthem's fast combat and traversal used very short blends of 1–5 frames. The anticipations were made to overshoot the blend slightly, so actions felt weighty even with near-instant input feedback. Most mechanics were allowed to chain into each other, with branch windows tuned aggressively against game metrics. — [Ricardo Flores, BioWare, 80.lv](https://80.lv/articles/animation-production-at-bioware/)
- Stance mismatch between clips also causes pops and drift: in one clip the feet are wide apart, in the other close together. The fix is to edit clips so they share specific poses that blend easily (Packt UE5 book, search snippet only). — [Packt: Planning your mocap edit](https://www.packtpub.com/en-kr/product/unreal-engine-5-character-creation-animation-and-cinematics-23-9781801812443/chapter/chapter-19-motion-capture-editing-and-cleanup-using-control-rig-and-sequencer/planning-your-mocap-edit)

**Missing starts, stops and turns (instant direction changes)**
- What locomotion coverage should include:
  - several start and stop variations (idle→walk, walk→stop)
  - turns at 45°, 90°, 135° and 180° in both directions; turn clips run about 0.3–1 s
  - transitions between gaits (walk→run)
  - speed bands 0, 1–2, 3–4, 5–6, 7–8 and 9+ m/s
  - at least 4 directions, 8 better, 16 best
  - about 10–15 clips for basic locomotion, 40–80 for rich locomotion

  — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Unger says core locomotion (starts, stops, turns) is where to spend polish. It is the most-played animation, so focus on the 80% and avoid heavy effort on content seen less than about 20% of the time. — [Simon Unger, IO Interactive, "Head over heels", Game Developer](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- Unger's 90° running turn, broken down:
  1. The character decelerates and redirects mass. The first foot plants out front and to the outside of the centre of mass.
  2. The second foot plants behind, redirecting the mass and accelerating forward.
  3. Throughout the turn, the body pivots under the head.

  — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- Transitions carry character. A timid character looks first and turns slowly, while a headstrong one turns decisively. Match the transition to the input too: a slow stick push gives a tentative turn, a jammed stick a sharp one. NPCs in particular deserve more transitional polish. — [Mike Jungbluth, Game Developer](https://www.gamedeveloper.com/art/opinion-growing-game-animation---transitions-player-input)
- In an AI-locomotion layered setup, turns, walk-starts and walk-stops are separate layers. Code has to tell the character when to start the stop clip (search snippet only). — [Unreal tech blog, The Occupation](https://www.unrealengine.com/tech-blog/a-layered-approach-to-ai-locomotion-in-the-occupation?lang=de)

**Stiff upper body / pivoting around the feet**
- Cause: locking the feet to the ground creates a fulcrum, so characters pivot in extreme ways, especially on big direction changes and during interactions (melee, high fives). Real bodies pivot around the mid-to-lower torso, not the feet. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- How to spot it: trace the head's path through space. The head should stay relatively still compared with the limbs, even in sharp turns, because reflexes stabilise the torso, eyes and head. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- In third-person gameplay, the head is the main upper-body focus because the camera usually sits behind the character. Film priorities run eyes, then head, then silhouette. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- Stiffness and weight problems often come from several systems working against each other: head tracking, IK, layers and procedural systems. They need to be authored together, and each new component should support responsive, believable movement. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)

**Floaty / weightless motion**
- Weight is "the most important part" of building animation (Flores). Mocap has a natural weight by default that is hard to keyframe; polish it by adding anticipation and shakes or overshoots. — [Flores, 80.lv](https://80.lv/articles/animation-production-at-bioware/)
- Movement needs force in the opposite direction, and the amount of force shows the weight. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- For player characters, anticipation adds input lag. A fix: a squash frame at the start of the jump while the character leaves the ground immediately. Save full anticipation for enemies and bosses, where it warns the player. Keep attack follow-through short so control returns sooner. — [Christopher Totten, "12 principles for game animation", Game Developer](https://www.gamedeveloper.com/game-platforms/12-principles-for-game-animation)
- Mocap supplies the noise and weight that are hard to hand-animate (Jonathan Colin, Guerrilla, per the 80.lv search summary; not fetched directly). — [80.lv search results](https://80.lv/articles/animation-details-in-character-movements/)

**Robotic idles**
- Provide at least 1–2 idle clips with variation: breathing, looking around, weight shifts, fidgets, alert stances. Idles run about 2–5 s and need not loop. — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- When hand-keying, avoid over-polishing, copy-pasted clips and identical mirrored clips. — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Avoid "twinning" (overly symmetrical poses). Add secondary action such as idle fidgets. — [Totten](https://www.gamedeveloper.com/game-platforms/12-principles-for-game-animation)
- People hide emotion, so look for where it leaks out, for example in weight shifts. (Film animator, not games.) — [Raffi Yaniger, 80.lv](https://80.lv/articles/believable-character-animation-tips-and-tricks)

**Retargeting artefacts: knee pops and hyperextension**
- An IK solver is weak near full extension, so a straight leg pops. A workaround is a rest pose with the knee slightly bent (Blender bug tracker). — [Blender issue #41097](https://projects.blender.org/blender/blender/issues/41097)
- Animator practice (forum and blog, not studio-attributed):
  - Lower the centre-of-gravity control on the frames where the leg is fully extended, so it no longer quite straightens, then bake.
  - To spot pops, constrain a locator to the heel and watch its motion trail.
  - Soft IK eases the limb toward full extension but makes the end joint imprecise, and one studio went back to plain IK: "easier not to extend a limb."

  — [Polycount thread](https://polycount.com/discussion/comment/2364090); [Animation Apprentice: fixing knee pops](https://animationapprentice.blogspot.com/2023/11/how-to-fix-knee-pops-in-walk-cycle.html)
- Leg overextension in mocap and generated animation is a big enough problem that Slava Baravik (technical animator, now at CD Projekt Red) wrote a dedicated Maya tool, "Smart Layer", for it and for fixing foot sliding. — [80.lv](https://80.lv/articles/how-to-fix-foot-sliding-in-animation-using-maya)

**Arms clipping through or stuck to the body (Mixamo)**
- Developers report Mixamo arms bending inward from the shoulder and sticking to the sides of the body. The suggested fix is to reposition and rotate the arm bones by hand (forum). Other threads blame differences in proportion and rig, and retargeting to MetaHuman (forum). — [Roblox DevForum](https://devforum.roblox.com/t/mixamo-animations-looking-for-methods-on-how-to-make-arms-not-adhesive-to-the-torso/1302443); [Unreal forum](https://forums.unrealengine.com/t/metahuman-mixamo-animations-some-work-some-dont/2684744)

**Mocap played raw / clips played 1:1**
- Treat mocap as a base, not a finished product. Edits run from small pose and timing tweaks to splicing several takes together and adding keyed actions. Don't use mocap "1 to 1": Flores retimed captured melee and reordered a combo in-game so it flowed better. — [Flores, 80.lv](https://80.lv/articles/animation-production-at-bioware/)
- Flores captured locomotion because human-scale characters must move like real people. He hand-keyed short, snappy actions (recoils, grenade throws) and anything impossible to capture. — [Flores](https://80.lv/articles/animation-production-at-bioware/)
- The first step of cleanup is to stay as close to the original capture as possible, without pasting in game poses (CryEngine docs, search snippet only). — [CryEngine Mocap Cleanup](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1310883)

**Playback speed and timing**
- Engines can change playback speed. A clip that looks right at 0.25× can look far too fast at 1×. Timing (the number of frames per action) has to be judged at the speed the game actually plays it. — [Totten](https://www.gamedeveloper.com/game-platforms/12-principles-for-game-animation)
- For reuse, vary playback speed by about ±5%. — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)

**Frame rate and compression**
- Use 30 or 60 fps consistently across all clips, and never mix frame rates in one database. — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Use lower compression ratios for mocap than for hand-keyed animation (search snippet attributed to an engine or vendor guide). — [search result summary; see Motion Matching guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)

**Camera making motion look wrong**
- Check poses from several angles, and preview 3D characters from the in-game camera view. — [Totten](https://www.gamedeveloper.com/game-platforms/12-principles-for-game-animation)
- The behind-the-character camera is why the head dominates how gameplay animation reads. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)

### Inferences
- The engine behind this project already follows several of these professional fixes:
  - It measures clip speed from planted-toe slide, which is Epic's speed-curve "planting" idea applied to playback speed.
  - It uses a shared locomotion cycle.
  - It uses a 0.15 s ground/air cross-fade.

  Per Delannoy, any fixed cross-fade should be checked against frames left in the outgoing clip and against the anticipation at the start of the incoming one. A fixed 0.15 s (9 frames at 60 fps) is far longer than Anthem's 1–5 frames for fast actions. It may be fine for ground→air, but it could swallow a push-off anticipation.
- Unger's head-path check is the single cheapest stiffness test: trace the head and confirm it stays steadier than the limbs on turns, starts and stops.
- If the locomotion set has no turn-in-place or 90°/180° turn clips, instant facing changes will read as "goofy" whatever the mocap quality. The coverage list above (45/90/135/180°, 0.3–1 s) is the benchmark.

### Gaps
- I could not reach Jonathan Cooper's *Game Anim* text: no book excerpt was found, and the gameanim.com pages fetched held only titles and intros. His specific checklists remain unsourced here.
- I found no sourced professional numbers for default locomotion blend times beyond Anthem's 1–5 frames for fast actions.
- I found no professional source on stepped or low-rate playback or on compression jitter, beyond the frame-rate consistency rule and the "compress mocap less" snippet.
- I found no professional-authored fix for arms intersecting the body beyond forum advice.
- Camera effects on animation (FOV, camera lag making feet look like they slide) were not sourced.

## Using asset-store and free mocap (Mixamo etc.) well, and making mixed libraries consistent

### Takeaway
Professionals treat library or captured mocap as raw material:
- Retarget everything to one skeleton, one frame rate and one scale.
- Clean every clip to the same standard: foot locks, root continuity, no T-pose frames.
- Retime and splice the clips.
- Add anticipation and overshoot for weight.

Mixed libraries mainly break at blend points: different stances, speeds and root handling. The fix is shared poses at transitions and a consistent root-motion convention.

### Cited Findings
- Normalise first:
  - same bone hierarchy and naming
  - a clearly defined root bone
  - a matching reference rig, with unnecessary bones removed
  - T-pose frames at the start or end of clips removed
  - consistent scale (1.0)
  - one frame rate (30 or 60)

  — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Standard cleanup on every clip:
  - remove foot sliding
  - stabilise ground contact
  - clean finger and hand jitter
  - ensure root-motion continuity

  — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Downloaded mocap comes "in a variety of forms", so results after conversion vary. Check the T-pose and export settings before blaming the retarget (forum). — [Reallusion forum](https://forum.reallusion.com/PrintTopic495196.aspx)
- Retargeting trade-off reported by users: either off-balance posture or good posture with a solid amount of foot sliding (forum). — [Unreal forum](https://forums.unrealengine.com/t/metahuman-mocap-retargeting-tips-best-practices-on-getting-good-results-without-foot-sliding/2723262)
- Flores's polish recipe for mocap:
  - retime it
  - splice takes
  - add keyed actions
  - add anticipation and overshoots
  - test in game

  It took "a few hours to polish" heavily edited mocap, against "a few days" to key the same action from scratch. — [Flores, 80.lv](https://80.lv/articles/animation-production-at-bioware/)
- When capturing or choosing clips: take several takes per action, look for performer variation, and include transitions and connective moves. Before and after any action there should be continuous motion or idle (one guide asks for 1 s; search snippet). — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/); [Motion Matching authoring PDF](https://motion-matching-for-unity.readthedocs.io/en/latest/Motion%20Matching%20-%20Guide%20for%20Animation%20Authoring.pdf)
- Polish-stage layering: add extra hip rotation and leg noise on layers, and use layers as sliders to tune how strongly each effect applies (80.lv search summary, animators not individually verified). — [80.lv: animation details in character movements](https://80.lv/articles/animation-details-in-character-movements/)
- Indie precedent: David Rosen (Wolfire) gave the GDC 2014 Animation Bootcamp talk "An Indie Approach to Procedural Animation". It shows fluid, interactive animation built from very few keyframes in Overgrowth, Receiver and Black Shades. The claim that Overgrowth used "13 keyframes" for everything is forum-only and unverified. — [GDC Vault](https://gdcvault.com/play/1020049/Animation-Bootcamp-An-Indie-Approach); [Unity discussion (forum)](https://discussions.unity.com/t/an-indie-approach-to-procedural-animation-gdc-video-talk/538228)
- Build verification and fixup scripts that run across the whole clip set, rather than fixing data issues one at a time as they appear. Re-running them catches newly added clips. — [Delannoy](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- Vendor claim: body-capture cleanup takes about 2–4 hours per minute of final animation (search snippet only). — [MocapOnline](https://mocaponline.com/blogs/mocap-news/mocap-data-cleanup-workflow)

### Inferences
- For a solo project, Delannoy's "scripts over hand fixes" maps onto automated checks over every clip:
  - planted-foot speed near zero
  - first and last frame match
  - no T-pose frames
  - consistent root convention
  - shared stance at transition frames

  These checks make a mixed library behave like one.
- Style mismatch between libraries (different performers' energy and posture) has no automated fix in the sources. Flores's retiming plus shared transition poses is the closest professional practice.

### Gaps
- I found no professional (non-forum) article specifically on Mixamo polish. The Mixamo material here is forum troubleshooting.
- I found no sourced method for matching the performance "style" (energy, posture) across libraries.

## Reviewing animation: checklists, reference video, silhouette and weight-shift checks, feel versus looks

### Takeaway
Review in context and in motion:
- in game, from the game camera, alongside the character's other clips
- for at least 3 loop cycles
- with traced paths (head path, heel motion trail)
- with a fresh eye (flip the video, come back later)

Then test in game with many retakes, because the tuning of feel (branch windows, blend lengths) belongs to the animator too.

### Cited Findings
- Loop check: match the first and last frames for root position and rotation, limb positions and velocity. Play at least 3 cycles and look for:
  - pops and root jumps
  - velocity changes
  - floating and ground penetration
  - foot-contact problems

  — [Motion Matching for Unity guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/)
- Head-path check: trace the path the head travels. It should stay relatively still compared with the limbs, and on sharp turns the body should appear to rotate around the head. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- Heel motion-trail check for knee and leg pops (forum practice). — [Polycount](https://polycount.com/discussion/comment/2364090)
- Speed-curve check: look for breaks in the blended speed curve during transitions. — [Delannoy](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)
- Foot-speed curve check: flat low parts mean the foot is planted, peaks mean it is moving. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/fix-foot-sliding-with-ik-retargeter-in-unreal-engine)
- Silhouette and staging: the action should read at a glance from a clear silhouette. Check poses from several angles and preview from the in-game camera. Avoid twinning. — [Totten](https://www.gamedeveloper.com/game-platforms/12-principles-for-game-animation)
- Fresh eye:
  - Watch the clip in context, alongside the character's other animations.
  - Flip the video horizontally, or step away and come back later.
  - Ask: "Does anything unintended jump out? Does the character feel authentic?"

  — [Yaniger, 80.lv](https://80.lv/articles/believable-character-animation-tips-and-tricks)
- Feel versus looks:
  - Test in game, get feedback, and do many retakes (Arthur Munoz, per 80.lv search summary). — [80.lv Arthur Munoz](https://80.lv/articles/insight-into-character-animation-for-games-from-arthur-munoz)
  - Flores credits Anthem's movement feel largely to aggressive tuning of branch windows around game metrics. — [Flores](https://80.lv/articles/animation-production-at-bioware/)
  - Prioritise by metrics: polish the most-played clips (core locomotion) first. — [Unger](https://www.gamedeveloper.com/art/head-over-heels-upper-body-movement-in-gameplay)
- Analog-input review: check that the 180° flicks and quick reversals players actually make don't fire stop or turn clips by accident. — [Delannoy](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation)

### Inferences
- A practical solo checklist built from the above:
  1. 3-cycle loop check.
  2. Head-path trace on turns, starts and stops.
  3. Planted-foot speed curve near zero.
  4. Blend never outlasts the frames left in the outgoing clip.
  5. Anticipation not hidden by the blend.
  6. View from the game camera.
  7. Flipped or next-day review.
  8. Side-by-side with the source clip or reference video.
  9. Playtest for feel.

### Gaps
- No fetched source gave a formal studio review checklist or a reference-video protocol (for example, filming yourself, frame-by-frame comparison). Cooper's book likely covers this but was not reachable.
- The "weight shift" check is sourced only indirectly, through Unger's centre-of-mass and force points and Yaniger's "emotion leaks through weight shifts".
