# Armed locomotion in third-person shooters (pistol / rifle walk, run, aim, strafe)

Scope: Uncharted 4, The Last of Us Part I/II, Gears of War, Red Dead Redemption 2, Tomb Raider (2013/Rise/Shadow), Max Payne 3, Ghost Recon / The Division, Unreal's Lyra.

Source-quality note for the report writer: Public primary documentation on *armed* locomotion is thin for every shipped AAA title listed. Studios published talks about adjacent systems: motion matching, inertialization, motion warping, physics animation and pipelines. The talks that likely contain the armed-locomotion detail are paywalled on GDC Vault (abstract only) or have no public slides. These are TLOU2 Motion Matching (GDC 2021), RDR2 "Filling Marston's Boots" (GDC 2020) and Gears 4 Motion Warping (GDC 2017). The only fully open, primary, implementation-level documentation is Epic's (Lyra docs plus the Aim Offset docs) and Naughty Dog's Uncharted 1 slides. Every item under "Inferences" marked **[Observation]** comes from general knowledge of how these games look in play. No published source backs it; treat it as observation, not documentation.

## 1. Weapon states (relaxed / low-ready / high-ready / aim) and which gait clips exist per state

### Takeaway
No studio in scope has published a per-state gait clip list. The one documented primary example of state-specific armed gait capture is RDR2. Arthur's actor recorded separate walk, stealth, run-with-one-gun, run-with-two-guns and crouch-run-with-rifle sets. That is evidence the games capture distinct full-body gaits per weapon/stance rather than one generic walk. Lyra's documented model is one full-body locomotion set per weapon, swapped as a linked anim layer.

### Cited Findings
- RDR2: Roger Clark (Arthur Morgan) described the mocap he cycled through: crouch-running, walking, stealth, running with one gun, running with two guns, and crouch-running with a rifle. He called crouch-running the hardest part of the role, with his thighs hurting for days. This is actor testimony that each weapon/stance had its own captured gait — [GamesRadar](https://gamesradar.com/games/red-dead/red-dead-redemption-2-actor-says-the-hardest-part-about-playing-arthur-was-the-crouch-running-3-days-later-my-thighs-were-absolutely-killing-me); [PC Gamer](https://www.pcgamer.com/games/action/my-thighs-were-absolutely-killing-me-red-dead-redemption-2s-roger-clark-discusses-the-perils-of-crouch-running)
- RDR2: Rockstar's Mike Jones was scheduled to give "Filling Marston's Boots: Player Locomotion in 'Red Dead Redemption 2'" in the GDC 2020 Visual Arts track. It was billed as covering "the creative and technical choices made to create the locomotion of Arthur Morgan" and his distinctive slow pace. I couldn't confirm the talk took place (GDC 2020 was postponed), and no slides were found — [GDC news](https://gdconf.com/news/learn-secrets-red-dead-redemption-2s-player-locomotion-gdc)
- Lyra: each weapon has a child Anim Blueprint inheriting from `ABP_ItemAnimLayersBase`; the docs' example is `ABP_PistolAnimLayers`. In it, "animators can swap animations and edit variables per weapon". The Anim Layer Interface `ALI_ItemAnimLayers` defines the overridable layers, covering locomotion, aiming (including a "FullBody_Aiming" layer) and skeletal controls. Per-weapon turn-in-place settings live under "Anim Set - Turn In Place" — [Epic: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Uncharted: Drake's Fortune shipped "80+ Gun-out poses", alongside 60+ deaths, 70+ hit reactions and 40+ cover entries. A "Pose Index" selected which pose was added to the base animation — [Naughty Dog, "Creating a Character in Uncharted: Drake's Fortune" (slides)](https://www.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- Tomb Raider (2013): a hands-on reviewer reported that drawing the bow and walking while aiming kept a hunting sequence quiet, while running through brush startled the deer. So an aim-walk exists as a distinct, slower, quieter gait — [Siliconera](https://www.siliconera.com/?p=225597)
- Tomb Raider (2013): creative director Noah Hughes described the bow as a central piece of gear that moved combat away from Lara's classic dual pistols — [Shacknews](https://shacknews.com/article/107756/ascendant-the-fall-of-tomb-raider-and-the-rise-of-lara-croft?page=6)

### Inferences
- [Observation] Most of these games have roughly three upper-body states:
  - **Relaxed carry**: rifle slung low or across the body, pistol at the side or holstered. Played over a full-body "armed relaxed" walk/jog/sprint that still has a natural arm swing on the free arm (pistol) or a gentle weapon bob (rifle).
  - **Combat/ready**: weapon at low-ready after firing or when enemies are near. Characters typically stay in it for a few seconds after the last shot.
  - **Aim**: over-the-shoulder, weapon up, slower strafing gait.
- [Observation] Crouched "tactical" walks (knees bent, weapon at high/low ready) are tied to stealth/crouch states, not to aiming itself, in Uncharted 4, TLOU1/2, RDR2 and Tomb Raider. Upright aim-walks are used when standing. Gears and The Division make the aim-walk itself fairly hunched and weighted, consistent with their cover-shooter tone; Ghost Recon Wildlands/Breakpoint, in the mil-sim register, make it more of a "tactical" rifle gait.
- [Observation] RDR2 is the strongest example of per-weapon *full-body* gait sets. Pistol, two pistols and long gun each visibly change the whole walk, consistent with Clark's account.

### Gaps
- No primary source gives a per-state clip list for any of the shipped games. The TLOU2 and RDR2 GDC talks would be the likeliest sources but are paywalled or have no public slides.
- No sourced information on The Division or Ghost Recon player weapon-state sets.

## 2. Combining upper body and legs: per-weapon sets vs layers, additive aim offsets, keeping the upper body alive

### Takeaway
Documented practice has three parts:
1. Author locomotion **full-body**, per weapon where possible.
2. Overlay upper-body actions (fire, reload) with a **per-bone layered blend** (mask).
3. Apply aiming as a **mesh-space additive Aim Offset** on top, so the aim follows the camera while the locomotion's motion "texture" survives underneath.

Naughty Dog found as early as Uncharted 1 that replacing the spine/neck with partial (override) animations "made the character look stiff". They switched to additives because additives "preserve base animation motion (texture)". That is the core anti-"frozen torso" lesson.

### Cited Findings
- Lyra: locomotion is authored full-body (e.g. "jog_fwd") and combined with upper-body actions such as fire and reload. This uses the "Layered blend per bone" node in an "Upperbody/lowerbody split" section, with Blend Masks controlling per-bone weights — [Epic: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Unreal Aim Offset: "An Aim Offset is a type of Blend Space in which the animation samples are additive." Samples must use Additive Anim Type **Mesh Space**, which applies rotations in the space of the Skeletal Mesh Component so aim directions stay consistent when the character leans. The doc's example grid has 15 poses (3 pitch rows × 5 yaw columns, out to "Right Behind"/"Left Behind"). Each pose is relative to a base aim pose (frame 0 of a base aim animation) — [Epic: Aim Offset](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)
- Unreal Aim Offset: Epic warns that yaw "may produce issues if you allow it to play during other animation states, such as running or walking". It suggests limiting yaw so extremes only play while stationary, or having the Aim Offset handle up/down only and letting character rotation handle side-to-side — [Epic: Aim Offset](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)
- Lyra: the Turn-in-Place yaw offset is fed into the Aim Offset in the FullBody Aiming layer — [Epic: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Uncharted 1, from the Naughty Dog slides:
  - Separate layers handle independent actions ("Moving", "Breathing", "Facial") and are blended to the final pose.
  - Example layers: "Facial – 160 Frames" and "Additive: Run Noise – 300 Frames". A long additive noise loop over the run keeps it from looking cyclic.
  - Additive Tired walk/run/jog variants are made by adding a "Tired" additive to base cycles.
  - "Partial Animations (neck/spine only)… Made the character look stiff", so the team moved to additive animations, which "Preserve base animation motion (texture)".
  - Additive pitfalls: "Severe swaying", "Feet through the ground", and the rule "No Y-translation on hip joints in base anim".
  - Cost: "9 clips and 9 blends in normal battle – 10 us".
  - Aim poses spanned "Aim Right (-50°)", "Aim Forward" and "Aim Left (50°)". Arms and head were "combined in Look-At" with a "special look-at animation" per pose.
  - "Hands and weapon not lining up" is listed as a known problem.
  - [Naughty Dog slides](https://www.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- Uncharted 4 had a physics-animation layer over gameplay animation, the subject of Michal Mach's GDC 2017 talk "Physics Animation in 'Uncharted 4: A Thief's End'" — [GDC news](https://www.gdconf.com/news/see-naughty-dog-deconstruct-uncharted-4s-physics-animation-gdc-2017); [GDC Vault](https://gdcvault.com/play/1024087/contactUs)
- Uncharted 4: reports say its IK systems drove physically moving gun straps — [PSU](https://www.psu.com/news/uncharted-4-features-animated-gun-straps-and-jaw-dropping-ik-tech) (secondary press)
- Max Payne 3 used NaturalMotion Euphoria to mix animation and physics. Art director Rob Nelson described shoot-dodges as "physics and an animation pose library running together", with Max aware of and bracing against his environment — [TechRadar](https://www.techradar.com/news/gaming/the-technology-of-max-payne-3-1082751); [GameSpot](https://www.gamespot.com/features/rockstar-on-bringing-max-payne-into-the-era-of-cover-shooters-and-regenerating-health-6344714/)
- TLOU2 adopted Motion Matching, described as then "pretty experimental". Technical animators Michal Mach and Maksym Zhuravlov presented it at GDC 2021. The public abstract gives no detail on aiming or strafing — [GDC Vault](https://gdcvault.com/play/1027118/Motion-Matching-in-The-Last); [Naughty Dog blog](https://www.naughtydog.com/blog/naughty_dog_at_gdc_2021)
- A TLOU2 gameplay animator's reel lists work on "NPC motion matching locomotion, traversal systems, gestures/aims" — [Jason Lei reel (Vimeo)](https://vimeo.com/432669552)
- Ubisoft's motion-matching work (GDC 2016, "Motion Matching and The Road to Next-Gen Animation", Simon Clavet, Ubisoft Montreal / For Honor) and Kristjan Zadziuk's Ubisoft Toronto Animation Bootcamp talk both broke mocap into "dance cards": starts/stops, turns, accelerations, decelerations, speed transitions and snaking. Sources conflict on which speaker gave which session — [GDC Vault](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road); [DualShockers](https://www.dualshockers.com/ubisoft-introduces-motion-matching-the-first-step-to-next-gen-animation/)

### Inferences
- The documented recipe is full-body per-weapon locomotion, plus a masked upper-body slot for actions, plus a mesh-space additive aim offset. Mesh space is the key detail: in local space, the leg cycle's pelvis and spine motion would throw the aim off. In mesh space, the gun points where the camera says while the body under it still bobs.
- The torso stays alive because the arms/spine are never fully *replaced* while moving. Aim is *added* to a base that already contains the gait's bob, sway and breathing (Naughty Dog's explicit lesson). Long additive noise loops (300 frames vs a ~30-frame cycle) break up the visible repetition.
- [Observation] Uncharted 4 and TLOU2 visibly keep weapon sway and procedural recoil (camera and weapon kick plus recovery) on top of the aim pose. Moving while aiming still transfers step impacts into the shoulders and gun.

### Gaps
- No public source on how Gears, RDR2, The Division or Ghost Recon technically layer aim over locomotion (per-weapon full-body vs masked layer).
- No public numbers for procedural sway/recoil amplitudes in any of these games.

## 3. Strafing while aiming: 4/8-way sets, hip vs torso orientation, foot crossing ("hip flip"), backpedal

### Takeaway
Lyra ships only **four cardinal strafe clips per weapon**. It covers the other directions procedurally with **Orientation Warping**, which twists the lower body toward the actual movement angle while the upper body keeps facing the aim. The general foot-crossing problem comes from blending clips whose feet are out of phase or whose hips face different ways. The usual fixes are a chosen "flip" diagonal, phase/sync markers, and rotating the root or lower body instead of authoring more clips. Those fixes are documented only in practitioner forums, not in the studios' sources.

### Cited Findings
- Lyra: strafe animations exist for the four cardinal directions. Because movement has 360° of freedom, Orientation Warping procedurally bends the lower body to match the root-motion movement angle. Lyra uses it during starts "due to limited animation coverage". Distance Matching adjusts playrate for starts, stops and landings. Stride Warping adjusts stride length where playrate changes won't work, such as entering Jog. Starts begin with Distance Matching to keep the pose, then blend toward Stride Warping as the character nears jog speed — [Epic: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Lyra turn-in-place: the actor faces controller yaw, and a Rotate Root Bone node counter-rotates to stop foot sliding. Root Yaw Offset modes:
  - **Accumulate** (idle): fully counters the actor's rotation.
  - **Hold** (starts): keeps the offset the animation began with.
  - **Blend Out** (entering jog): smoothly returns to the default orient-to-controller behaviour.

  The Turn Yaw Anim Modifier bakes root rotation into curves — [Epic: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Epic's tech blog notes that a forward-facing (orient-to-movement) character doesn't need Orientation Warping for starts — [Unreal tech blog (search summary; page returned 403 on fetch)](https://www.unrealengine.com/tech-blog/adapting-lyra-animation-to-your-ue5-game)
- Practitioner reports, all secondary (Unreal forums):
  - Blending clips where one has the right foot forward and the other the right foot back at the same normalized time produces tangled feet.
  - Squaring the hips avoids the flip but makes sidesteps clash. Turning the hips makes them mismatch adjacent diagonals.
  - One developer found that, after capturing all 8 directions, only one diagonal backward-left was needed to cover the hip turnover.
  - Others add sync markers or time the blend to a "safe" foot phase.
  - Leg crossing shows up at some aim/move angles in top-down shooters that face the cursor.
  - [UE forums: 8-way run cycle blending](https://forums.unrealengine.com/t/8-way-run-cycle-blending/46841); [UE forums: legs crossing during 8-way](https://forums.unrealengine.com/t/legs-crossing-during-8-waymovement-animation/1814003)
- Uncharted 1: movement angle is measured "relative to forward direction", and transitions are guarded by rules such as "IF MoveAngle > 80° Then…" — [Naughty Dog slides](https://www.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- Gears of War 4 (David Bollo, GDC 2018 "Inertialization: High-Performance Animation Transitions in Gears of War"):
  - The team removed blended transitions and handled transitions as a post-process (inertialization).
  - A foot-phase heuristic lines the feet up when returning to locomotion from non-locomotion states.
  - [GDC Vault](https://gdcvault.com/play/1025165/Inertialization-High-Performance-Animation-Transitions); [SIGGRAPH 2017 talk record](https://history.siggraph.org/?p=84136); [Game Developer](https://gamedeveloper.com/art/video-high-performance-animation-transitions-in-i-gears-of-war-i-)
- Gears of War 4 (Steven Dickinson, GDC 2017 "Motion Warping in 'Gears of War 4': Doing More with Less") covered warping animations to fit varying obstacles to cut scope — [GDC news](https://gdconf.com/news/attend-gdc-2017-study-gears-war-4-less)

### Inferences
- For a game whose camera stays locked behind the character (as in Relic Engine), the pattern Lyra documents fits directly: capsule faces the aim, 4 cardinal strafe clips per weapon, Orientation Warping twisting pelvis/legs toward the movement direction, and spine counter-rotating so the chest stays on the aim. Back-diagonals are the hard case: choose one side for the hip flip and add an extra diagonal clip there, per the practitioner reports.
- [Observation] Uncharted 4 and TLOU2 aim-strafes keep the torso locked to the reticle while the legs turn up to roughly ±90° toward travel, then flip to a backpedal for rearward motion. The flip on back-diagonals is visible but fast. Gears' aim-walk is a slow, wide-stance shuffle in which foot crossing is rare.

### Gaps
- No studio source gives clip counts for strafing (4-way vs 8-way vs motion-matched) in Uncharted 4, TLOU, Gears, RDR2, Tomb Raider, The Division or Ghost Recon.
- No primary source on how any of them handles the hip flip specifically.

## 4. Aim-walk vs normal walk speeds; transitions into and out of aim

### Takeaway
I found no published speed numbers or aim-raise blend times for any of the listed games. The documented transition technology is inertialization (Gears 4; also in Lyra's montages), which replaces cross-fades with a post-process decay. Lyra also documents Distance Matching and Stride Warping to keep gait speed and foot contact consistent when speeds change.

### Cited Findings
- Gears 4 eliminated blended transitions in favour of inertialization (transitions as an animation post-process) — [GDC Vault](https://gdcvault.com/play/1025165/Inertialization-High-Performance-Animation-Transitions)
- Lyra: montages support Blend Profiles and Inertialization, but enabling both at once is not supported in UE 5.0. Notifies are exposed to state-machine transitions to control exactly when states may exit — [Epic: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Uncharted 1 used blend-in/out of aiming as its example of runtime modification of the blend tree — [Naughty Dog slides](https://www.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- RDR2's walk speed is a deliberate design choice: the GDC listing frames Arthur as known for "the unique pace at which [he] moseys" — [GDC news](https://gdconf.com/news/learn-secrets-red-dead-redemption-2s-player-locomotion-gdc)
- Tomb Raider: aim-walk is slow and quiet enough for bow hunting, while running startles animals (reviewer observation) — [Siliconera](https://www.siliconera.com/?p=225597)

### Inferences
- [Observation] In all of these games the aim-walk is clearly slower than the unaimed jog, roughly normal-walk pace or slower, and sprinting is not allowed while aiming. Raising the weapon is a short upper-body transition, visually about 0.1–0.25 s. Lowering back to carry is slower and often delayed by a combat "stay-ready" timer after firing. These are estimates from watching gameplay, not measured or published values.

### Gaps
- No published aim-walk / walk / jog speeds (m/s) or aim-in/aim-out blend durations for any of the listed titles.
- No public source for the "stay at ready after firing" duration in any title.

## 5. Hand placement: left-hand IK, holding rifles vs pistols while running vs aiming

### Takeaway
Primary sources are sparse. Uncharted 1 named "hands and weapon not lining up" as a known problem with additive layering. Uncharted 4 reportedly uses IK extensively, including on gun straps. The standard fix in the field is support-hand IK to a socket on the weapon after all additives. I found no title-specific primary documentation of it for the listed games.

### Cited Findings
- Uncharted 1 lists "Hands and weapon not lining up" as a problem of additive animation. Its procedural IK was mentioned only on neck/spine joints — [Naughty Dog slides](https://www.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- Uncharted 4: IK systems and physically animated gun straps, from press coverage — [PSU](https://www.psu.com/news/uncharted-4-features-animated-gun-straps-and-jaw-dropping-ik-tech); [GamingBolt](https://gamingbolt.com/?p=216601)
- TLOU2: a Naughty Dog animator worked on movement sets "like wading, sprinting and aiming" and on improving the weapon-handling system he helped design for Uncharted 4. A TLOU2 animator also showed intricate reload animations — [GamesRadar](https://www.gamesradar.com/uk/the-last-of-us-2-animator-shows-off-intricate-reload-animations-you-may-have-missed/) (secondary)
- RDR2 captured running with one gun, two guns, and crouch-running with a rifle as separate performances, so hand/weapon carry is baked into the full-body gait — [GamesRadar](https://gamesradar.com/games/red-dead/red-dead-redemption-2-actor-says-the-hardest-part-about-playing-arthur-was-the-crouch-running-3-days-later-my-thighs-were-absolutely-killing-me)
- Lyra exposes skeletal-control layers in its per-weapon anim layer interface. The docs page doesn't detail hand IK — [Epic: Animation in Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)

### Inferences
- [Observation] Across these games:
  - **Rifles** are carried two-handed even in relaxed sprint (muzzle down/across, support hand on the handguard). Uncharted/TLOU sometimes drop the support hand off at full sprint.
  - **Pistols** are carried one-handed at the side with a free off-arm swing when relaxed, and go to a two-hand grip only when aiming. A one-handed pistol run with full arm swing is a big part of why they don't look stiff.
  - **Max Payne 3** is the notable exception: Max visibly carries his long gun in his off hand while firing a pistol one-handed.
- The support-hand IK pass must run *after* the aim offset and additives. That is exactly where Naughty Dog's "hands and weapon not lining up" problem arises.

### Gaps
- No primary source describes left-hand IK implementation, weapon grip sockets, or when IK turns off (sprint, reload) for any listed shipped game.

## 6. Specific talks / interviews (index)

### Takeaway
The talks that matter, with what is public for each:

| Talk | What is public |
|---|---|
| Naughty Dog, Uncharted 1 slides | Full slides public; the best open primary source on additive layering |
| TLOU2 Motion Matching (GDC 2021) | Abstract only |
| Uncharted 4 Physics Animation (GDC 2017) | Abstract only |
| Gears 4 Inertialization (GDC 2018) | Vault page, plus a SIGGRAPH 2017 talk record |
| Gears 4 Motion Warping (GDC 2017) | Announcement only |
| RDR2 "Filling Marston's Boots" (GDC 2020) | Announcement only |
| Ubisoft Motion Matching (GDC 2016) | Vault page; press write-ups |
| Tomb Raider "One with Lara" (GDC 2013) | Systems design talk; members-only summary |
| Epic Lyra docs | Fully public, implementation-level |

### Cited Findings
- "Creating a Character in Uncharted: Drake's Fortune" (Naughty Dog) — [SlideShare](https://www.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- "Motion Matching in 'The Last of Us Part II'", Michal Mach and Maksym Zhuravlov, GDC 2021 — [GDC Vault](https://gdcvault.com/play/1027118/Motion-Matching-in-The-Last)
- "Physics Animation in 'Uncharted 4: A Thief's End'", Michal Mach, GDC 2017 — [GDC Vault](https://gdcvault.com/play/1024087/contactUs)
- Uncharted 4 animation pipeline bootcamp, Jeremy Yates and Almudena Soria — [80.lv](https://80.lv/articles/learn-from-naughty-dog-at-gdc-2017/?amp=1); [Naughty Dog blog](https://www.naughtydog.com/blog/naughty_dog_gdc_2017)
- Jonathan Cooper (Uncharted 4 animator, author of *Game Anim*), "Interactive Cinematics in Uncharted 4". Cinematics, not locomotion — [80.lv](https://80.lv/articles/a-talk-on-interactive-cinematics-in-uncharted-4/)
- "Inertialization: High-Performance Animation Transitions in Gears of War", David Bollo — [GDC Vault](https://gdcvault.com/play/1025165/Inertialization-High-Performance-Animation-Transitions)
- "Motion Warping in 'Gears of War 4': Doing More with Less", Steven Dickinson, GDC 2017 — [GDC news](https://gdconf.com/news/attend-gdc-2017-study-gears-war-4-less)
- "Filling Marston's Boots: Player Locomotion in RDR2", Mike Jones (Rockstar), GDC 2020 listing — [GDC news](https://gdconf.com/news/learn-secrets-red-dead-redemption-2s-player-locomotion-gdc)
- "Motion Matching and The Road to Next-Gen Animation", GDC 2016 (Ubisoft) — [GDC Vault](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road)
- "One with Lara: The Croft of Systems Design", Jonathan Hamel, GDC 2013 — [GDC Vault](https://gdcvault.com/play/1017767/One-with-Lara-The-Croft)
- Epic Lyra animation docs — [Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine); Aim Offset docs — [Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)

### Inferences
- For Relic Engine, the following are the most transferable, documented pieces. Each is consistent with the project's mocap-first recipe; none is a procedural correction layer:
  - Uncharted 1's lesson: additive, not override, for anything layered over moving legs.
  - Epic's mesh-space additive aim offsets.
  - Lyra's 4-cardinal strafe plus orientation-warp (or root counter-rotation) structure.

### Gaps
- I couldn't access TLOU2, RDR2, Gears Motion Warping or the Uncharted 4 locomotion content beyond abstracts (paywalled or never published).
- I found no Crystal Dynamics talk on Lara's armed locomotion, and no Massive (The Division) or Ubisoft Paris (Ghost Recon) talk on player aim/strafe locomotion.
- The Max Payne 3 sources are press/executive interviews about Euphoria, not animator breakdowns.
- The Unreal tech blog "Adapting Lyra animation" returned 403. Only the search-snippet claim is used.
