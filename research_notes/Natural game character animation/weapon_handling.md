# Weapon-handling animation in third-person shooters (rifle and pistol)

Researched 2026-12-01. Every source is marked **[opened]** (the page was fetched and read) or **[snippet]** (only a search-result summary was seen, so the wording is paraphrased and less reliable). Forum posts are community opinions unless marked as Epic staff.

Overall: the primary sources found cover attachment, aim-offset setup, weapon-layer structure and procedural recoil well. They are thin on exact angles, the Naughty Dog / Coalition / Crystal Dynamics internals, and complete clip lists. Those holes are listed under Gaps and not filled from memory.

---

## 1. Weapon attachment: sockets, weapon bones, which hand holds the gun, left-hand IK

### Takeaway
The standard pattern is to attach the gun to one hand or to a dedicated weapon bone, then IK the other hand onto a grip point on the gun. Epic's mannequin carries helper bones for this (`ik_hand_root` > `ik_hand_gun` > `ik_hand_l` / `ik_hand_r`). Engines differ on whether the gun follows the trigger hand or the support hand, and either works.

### Cited Findings
- **UE mannequin IK bone hierarchy** (community explanation, March 2016, no Epic staff reply): `ik_hand_root` is parented to the character root, not to a true root, so the hand chain can move relative to the character in root-motion clips. `ik_hand_gun` is a child of `ik_hand_root`, constrained to the right hand in the DCC tool, and used for arming/unarming and for actions such as working a bolt. `ik_hand_l` and `ik_hand_r` are children of `ik_hand_gun`. `ik_hand_l` can be constrained to another joint so the left hand is free during a reload. The poster calls them "auxiliary effectors" that ease authoring, not bones Unreal's IK reads directly. They can serve as a left-hand target that keeps the hand on the gun through aim offsets. — [UE forum "mannequin hand IK - confusion" (2016) [opened]](https://forums.unrealengine.com/t/mannequin-hand-ik-confusion/56882)
- **Lyra's use of these bones** (Epic staff reply, July 13, 2026): right-hand IK is a standard part of Unreal skeletons. Lyra does not use it directly and only sets it up for retargeting. An animated or procedurally placed bone higher in the hierarchy can be the target the hand IK reaches for. The original poster's understanding (July 2, 2026) was that left-hand IK exists because additive layers such as the aim offset make the left hand drift off its grip. — [UE forum "What's the purpose of right-hand IK in Lyra?" (2026) [opened]](https://forums.unrealengine.com/t/whats-the-purpose-of-right-hand-ik-in-lyra/2743139)
- **Attaching the mesh directly to `ik_hand_gun` is discouraged:** a developer whose gun was attached to `ik_hand_gun` found that procedural edits to upstream bones such as a spine lean did not move the gun, because the bone being edited is not upstream of `ik_hand_gun`. The advice was to attach to a non-IK bone, or to edit bones above the IK chain. — [UE forum "IK" thread [snippet]](https://forums.unrealengine.com/t/ik/1783533)
- **Epic's IK Retargeter "weapon goals" op** has an optional `LeftHandAttachBone` for props held in the left hand. `LeftRightHandIKAlpha` blends the whole hand-gun bone chain between the left hand (0.0) and the right hand (1.0). — [Epic API: FIKRetargetWeaponGoalsOpSettings [snippet]](https://dev.epicgames.com/documentation/unreal-engine/API/Plugins/IKRig/FIKRetargetWeaponGoalsOpSettings)
- **Which hand holds the gun is disputed.** One forum answer prefers a socket on the forward grip hand and says third person is forgiving, since only first person needs precise sight alignment before IK. Another says attach to the outer hand. Others attach to the trigger hand and let the support hand follow by IK. — [UE forum "Weapons, and Hand Placement" [snippet]](https://forums.unrealengine.com/t/weapons-and-hand-placement/12801/2); [UE forum "IK hands weapons" [snippet]](https://forums.unrealengine.com/t/ik-hands-weapons/20899)
- **Crysis 3 / CryEngine** (production example): first-person hands have a "weapon target" bone. Right-hand IK pulls the right arm to that bone, and the gun is attached to the right hand so it moves with it. The left hand IKs to the weapon. A 6DOF offset on the weapon target moves the gun on screen with no new animation. A separate left-hand 6DOF offset aligns the hand to under-barrel attachments. The IK solve runs last in the pipeline. — [CryEngine 3 docs: Procedural Weapon Animations [opened]](https://cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1605638)
- **Kinemation FPS framework (commercial):** a Left Hand IK layer attaches the left hand to a target transform stored per weapon, computed when the gun is equipped. If no target is set, it falls back to a default IK hand bone. — [Kinemation docs: Left Hand IK Layer [snippet]](https://kinemation.gitbook.io/fps-animation-framework/fundamentals/animation-layers/left-hand-ik-layer); [Kinemation: Attach Hand [snippet]](https://kinemation.gitbook.io/character-animation-system-docs/fps-addon/modifiers/attach-hand)
- **Per-weapon grip correction:** one developer plays a generic grip pose and uses an animation curve to blend a left-hand override pose in and out. Example: a reload that ends with the hand on the rail, where the weapon actually has a vertical foregrip. — [UE forum "Hand IK with different grips" [snippet]](https://forums.unrealengine.com/t/hand-ik-with-different-grips/1318018/2)
- **Rifle vs sidearm:** two-bone IK locks the left hand to the gun for one weapon class. Moving from rifle to pistol needs its own additive poses and clips (reload, equip). — [UE forum "Hand IK with different grips" [snippet]](https://forums.unrealengine.com/t/hand-ik-with-different-grips/1318018/2)

### Inferences
- For a custom engine, the minimum is: (a) a weapon bone or socket under the right hand (or a separate `hand_gun` bone parented to the right hand) that the gun mesh attaches to, plus (b) a per-weapon left-hand grip transform in gun space, solved with two-bone IK after all additive layers. Several independent sources agree on this, including CryEngine, the Lyra forum and Kinemation.
- Solve left-hand IK last, after aim offset and recoil. Every source describing the drift problem blames additive layers that run after the hold pose.
- A per-clip curve or weight for left-hand IK is needed so reloads and holstering can release the hand.

### Gaps
- Epic's own mannequin documentation for `ik_hand_gun` was not found. The hierarchy description comes from a 2016 community post.
- No primary source found on how Naughty Dog, The Coalition or Crystal Dynamics attach guns (which hand, which bone).

---

## 2. Aiming: aim-offset pose grids, additive vs override, spine distribution

### Takeaway
Epic's aim offset is a 2D blend space of **Mesh-Space additive** poses applied on top of a forward-aiming base pose. Epic sets no fixed pose count; its example uses **15 poses (5 yaw × 3 pitch)**. Epic also suggests restricting the aim offset to pitch and letting body rotation handle yaw while moving.

### Cited Findings
- An Aim Offset is a Blend Space whose samples are additive, blended and applied on top of a default aiming base. The number of poses depends on the character's needs. Epic's example uses **15 poses in a 5×3 grid**: Up, Horizontal and Down rows across Right Behind, Right, Base, Left and Left Behind. — [Epic docs: Aim Offset (current UE5 page) [opened]](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)
- **Use Mesh Space additive, not Local Space.** Mesh Space applies rotations in component space, so aim direction holds when the base pose leans. Local Space skews the up-aim when the base pose leans. — [Epic docs: Aim Offset [opened]](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)
- **Setup:** each aim sequence uses Base Pose Type = "Selected animation frame", the same base animation, Ref Frame Index = 0. The Preview Base Pose is set on the asset, and the AnimBP feeds a base pose into the Aim Offset node. Yaw and pitch come from the pawn's base aim rotation. — [Epic docs: Aim Offset [opened]](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)
- **Yaw while moving:** side-to-side extremes can look wrong while walking or running. Epic suggests using the full aim offset only when stationary, or limiting it to up/down and letting character rotation handle yaw. — [Epic docs: Aim Offset [opened]](https://dev.epicgames.com/documentation/en-us/unreal-engine/aim-offset-in-unreal-engine)
- Epic's "Creating an Aim Offset" how-to bulk-converts all aim poses to Mesh Space with the Property Matrix. Its example base pose is `Idle_Rifle_Hip`. — [Epic docs: Creating an Aim Offset [snippet]](https://dev.epicgames.com/documentation/en-us/unreal-engine/creating-an-aim-offset-in-unreal-engine)
- **Community 9-pose grid:** users build a 3×3 grid (Left/Center/Right × Up/Center/Down) on `Idle_Rifle_Hip`. Reported fixes for a broken blend were setting the reference frame on each pose, and for character scale-up, Mesh Space plus Base Pose Type "Skeleton Reference Pose". — [UE forum "Aim Offset" (UE4) [snippet]](https://forums.unrealengine.com/t/aim-offset/17076); [UE forum "AIM offsets ... scale up" [snippet]](https://forums.unrealengine.com/t/aim-offsets-and-additive-animations-cause-character-to-scale-up/1772417)
- **Uncharted (2007) layering:** Naughty Dog's "Creating a Character in Uncharted: Drake's Fortune" describes animation as independent layers (movement, breathing, face) blended into a final pose, with additives on top of base motion. The worked example is a "tired" additive on walk, jog and run. The shipped content list includes **80+ "gun-out" poses**. The slides do not say how aiming was layered. — [Naughty Dog slides on SlideShare [snippet]](https://www2.slideshare.net/naughty_dog/creating-a-character-in-uncharted-drakes-fortune)
- **CryEngine layer stack** (Crysis 2): up to 10 concurrent layers (engine maximum 16). Layer 0 is the base pose, layer 1 a base-pose modifier, layers 2–7 additives (recoil, reload and so on), layer 8 bump/jump, layer 9 actions. Crysis 3: layer 0 idle, layer 1 semi-procedural weapon animation, layer 9 actions. — [CryEngine 3 docs: Procedural Weapon Animations [opened]](https://cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1605638)

### Inferences
- **Fit with this project:** project memory says the camera stays locked behind the player, who keeps their back to the camera. Epic's "pitch-only aim offset, body rotation handles yaw" option therefore fits directly. A 1×3 (up / center / down) or 1×5 pitch column of Mesh-Space additive poses may be enough, with yaw coming from rotating the whole character.
- Mesh-Space additive matters for a custom engine. The aim delta has to be applied in character space, not per-bone local space, or the aim breaks whenever locomotion leans the spine.

### Gaps
- **Spine / neck / arm distribution of pitch** (for example the share of pitch taken by each spine bone): no sourced numbers found.
- **Aim-offset degree ranges:** Epic's page gives none. The common ±90° pitch and ±90°/180° yaw ranges were not confirmed by any opened source.
- **9 poses as a standard:** only community posts support a 3×3 grid. The UDK "Creating Animations" page, which might document the Gears-era AnimNodeAimOffset, returned HTTP 403.
- No source found for how The Last of Us, Gears or Tomb Raider build their aim systems (pose counts, procedural vs authored).

---

## 3. Arm posture: rifle and pistol stances, elbows, wrists

### Takeaway
Real-world references agree that the **support arm goes under the gun** and the **pistol support elbow points down**. The rifle firing-side elbow height is disputed: a high "chicken wing" for a full-length rifle (it deepens the shoulder pocket) versus a lower, tucked elbow for modern carbines with pistol grips, especially with body armour. No game-specific angle limits were found.

### Cited Findings
- **Weaver (pistol):** developed by Jack Weaver in 1959. The shooting arm is slightly bent, almost locked. The support elbow is clearly bent and points straight down. The gun hand pushes forward while the support hand pulls back (push-pull tension). — [Wikipedia: Weaver stance [snippet]](https://en.wikipedia.org/wiki/Weaver_stance); [American Rifleman: Choosing a Handgun Shooting Stance [snippet]](https://www.americanrifleman.org/articles/choosing-a-handgun-shooting-stance)
- **Isosceles (pistol):** both arms extended in a symmetric triangle, body square to the target. It relies on skeletal structure more than muscle tension to absorb recoil. It is usually the first stance taught and is easy to remember under stress. — [Gun Digest: Evaluating Shooting Stances [snippet]](https://gundigest.com/more/how-to/firearm-training/shooting-stances); [Primary Arms: basic pistol stances [snippet]](https://blog.primaryarms.com/guide/the-basic-pistol-shooting-stances-explained/)
- **Chapman / modified Weaver:** the shooting arm extends further, sometimes locked, and can give a rifle-like cheek weld on the arm. — [Shooting Illustrated: Top Five Shooting Stances [snippet]](https://www.shootingillustrated.com/content/top-five-shooting-stances/)
- **Pistol elbows:** one guide says not to flare the elbow chicken-wing style but to point it at the ground and keep the strong arm tucked. — [American Rifleman: Sheriff's Tips: What's Your Stance? (2017) [snippet]](https://www.americanrifleman.org/articles/2017/6/22/sheriffs-tips-whats-your-stance)
- **Rifle firing elbow, high vs low** (conflict): one article says the chicken wing deepens the shoulder pocket and seats the stock deeper, citing an older Marine Corps manual that asks for the right elbow at about neck level. The same body of sources says short carbines with adjustable stocks and pistol grips remove the need, that the AR-15 does not need a high elbow, and that modern armour blocks the pec-shoulder pocket. — [GunMag Warehouse: The Tactical Chicken Wing [snippet; page returned 403]](https://gunmagwarehouse.com/blog/the-tactical-chicken-wing/); [AR15.com: AR shooting stances [snippet]](https://ar15.com/forums/t_3_118/284457_AR_shooting_stances.html)
- **Rifle support arm:** keep the support arm and elbow as directly under the rifle as possible. — [Everyday Marksman: standing position guide [snippet]](https://www.everydaymarksman.co/?p=647)
- **Body angle:** one rifle guide says to stand about **45° bladed** toward the strong side, support shoulder toward the target. — [Texas Parks & Wildlife: Rifle Shooting Positions [snippet]](https://tpwd.texas.gov/education/hunter-education/online-course/shooting-skills/rifle-positions)
- **Trigger finger at rest:** in relaxed or alert (non-firing) stances the trigger finger lies along the frame, outside the guard. This is the standard safety habit and an easy believability cue. — [PoseMyArt: Drawing gun holding poses [snippet]](https://posemy.art/blog/drawing-gun-holding-poses/)

### Inferences
- For a modern, story-driven character with a carbine-style rifle, the safer default is a lower, tucked strong elbow (roughly 30–45° below horizontal, an estimate, not sourced) with the support elbow under the handguard. Use a high chicken wing only for a deliberately old-fashioned or long-rifle look.
- For the pistol, isosceles is the easiest to read from a camera behind the player: symmetric arms, elbows slightly unlocked and pointing down. Weaver is a variant with the support elbow bent down and the body bladed.
- Pole vectors: aim the IK pole so the elbow points down and slightly out. For the rifle support arm the elbow goes down, under the gun. This follows from the "elbow at the ground" and "support elbow under the rifle" guidance above, not from a game source.

### Gaps
- No game or animation source gives numeric wrist limits, elbow angles or pole-vector conventions for gun holds. The 30–45° figure above is my own estimate.
- "Low ready" and "high ready" carry poses were not covered by any opened source.

---

## 4. The animation set a third-person shooter needs, and how big studios structure it

### Takeaway
Lyra structures weapons as **per-weapon linked anim layers**: one shared locomotion state machine, with each weapon overriding the clips for each state. This is the clearest public model of how to organise a rifle and pistol set. A full public clip list from Naughty Dog, The Coalition or Crystal Dynamics was not found.

### Cited Findings
- **Lyra (Epic, UE5):** weapon-dependent animation runs through Linked Anim Layers. The main AnimBP exposes the `ALI_ItemAnimLayers` interface. `ABP_ItemAnimLayersBase` is the base layer blueprint, and each weapon has a child blueprint (for example `ABP_PistolAnimLayers`) that swaps assets and variables. The locomotion state machine lives once in the main graph, and weapons override a layer per state. Each weapon's layer and assets load only when that weapon is active. — [Epic docs: Animation in Lyra Sample Game [snippet]](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine); [Epic docs: Animation Blueprint Linking [snippet]](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-blueprint-linking-in-unreal-engine)
- **Game Animation Sample Project (GASP):** the UE 5.7 update (Dec 2025) added Mover, a slide and a foot-placement Control Rig node. The 5.8 update (Aug 12, 2026) improved locomotion. Neither added weapons. GASP is not a weapon reference. — [Unreal tech blog: GASP 5.7 [snippet]](https://www.unrealengine.com/tech-blog/explore-the-updates-to-the-game-animation-sample-project-in-ue-5-7); [Unreal tech blog: GASP 5.8 [snippet]](https://www.unrealengine.com/tech-blog/download-the-latest-game-animation-sample-project-now-updated-for-ue-5-8)
- **CryEngine (Crysis 2/3):** weapons need shoulder-pose assets for **base, idle, run and sprint**. Shoulder-to-zoom transitions are Hermite-interpolated offsets, not new clips. Lowered poses (cinematic, friendly-fire) are blended offsets. — [CryEngine 3 docs: Procedural Weapon Animations [opened]](https://cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1605638)
- **The Last of Us Part II:** player animator Troy Slough covered movement sets such as wading, sprinting and aiming. He refined the weapon-handling system he first helped design for Uncharted 4. Coverage focuses on detailed per-weapon reloads. — [GamesRadar: TLOU2 animator shows off reload animations [snippet]](https://www.gamesradar.com/uk/the-last-of-us-2-animator-shows-off-intricate-reload-animations-you-may-have-missed/)
- **TLOU2 ranged combat talk:** "A Second Shot: Improving Ranged Combat in The Last of Us Part II" (GDC 2024, Derek Mattson, design owner for player weapons). It covers camera-versus-character perception, weapon feel, hit detection and input delay. Snippets mention a projectile rework: the old system used a direction vector with flat velocity and gravity, tilted up so shots land at 10 m. — [GDC Vault listing [snippet]](https://www.gdcvault.com/play/1034215/A-Second-Shot-Improving-Ranged); [Mattson speaker notes PDF [downloaded, text not extractable]](https://media.gdcvault.com/gdc2024/Slides/GDC+slide+presentations/Mattson_Derek_ASecondShot_Notes.pdf)
- **Gears of War 4 (The Coalition):** public animation talks cover motion warping ("Doing More with Less", GDC 2017, Steven Dickinson) and **inertialization** (David Bollo, GDC 2018 and SIGGRAPH 2017). Inertialization drops cross-fade blends and treats transitions as a post-process, which makes cheap, fast changes between states such as hip, aim and cover possible. — [Game Developer: High-performance animation transitions in Gears of War [snippet]](https://gamedeveloper.com/art/video-high-performance-animation-transitions-in-i-gears-of-war-i-); [SIGGRAPH history: High Performance Animation in Gears of War 4 [snippet]](https://history.siggraph.org/?p=84136)
- **Wall tuck (indie technique, Dec 2024):** an additive "tuck" pulls the gun toward the body, its alpha driven by capsule traces near walls or enemies, while the gun still points as close to screen centre as possible. — [80.lv: an elegant solution for third-person weapon handling (Dec 17, 2024) [opened]](https://80.lv/articles/developer-proposes-an-elegant-solution-for-realistic-third-person-weapon-handling)
- **Hand-pose blending:** one developer runs a separate small state machine for the hand alone, blending between gun grip, relaxed hand and sprint hand. — [UE forum "Best practice to implement and animate hands" [snippet]](https://forums.unrealengine.com/t/best-practice-to-implement-and-animate-hands/107264)

### Inferences
- A minimal per-weapon set, compiled from the structures above and not from any one studio's list: idle (relaxed), idle (aim/shouldered), a pitch aim offset, walk/jog (forward plus strafes, or forward only with the camera locked behind), sprint (gun lowered), crouch idle and crouch move, fire (additive), reload, equip, holster, and a wall-tuck additive. Turn-in-place, starts/stops and cover entries are extras that the sources tie to larger productions.
- **Story-game scope (CLAUDE.md):** do not build a gameplay loop around this. Lyra's "shared state machine, per-weapon clip overrides" structure keeps the rifle and pistol sets small.

### Gaps
- No primary source lists the actual clip sets of Uncharted, TLOU, Gears or Tomb Raider. Crystal Dynamics / Eidos Tomb Raider animation talks were not found in the searches made.
- No sourced blend times (for example aim-in in ms) were found. Inertialization is the Gears approach, but no durations were quoted.
- The TLOU2 GDC 2024 notes PDF (76 pages) was downloaded but its text could not be extracted (no PDF library available). A follow-up with a PDF text tool is worthwhile.

---

## 5. Recoil and sway (procedural)

### Takeaway
Production recoil is commonly a **spring-damper** on the weapon or arm target, with a short force pulse per shot and a stronger first shot. CryEngine publishes real tuning values.

### Cited Findings
- **Crysis first-person procedural recoil (XML `proceduralrecoil`):** `dampStrength` 7.5, `fireRecoilTime` 0.05 s (how long the force acts), `fireRecoilStrength` 0.5, `fireRecoilStrengthFirst` 3.0 (first shot of a burst), `angleRecoilStrength` 0.4 (maximum deviation angle), `randomness` 0.1. It is described as a car suspension: a spring pulls back to neutral and a damper filters fast motion. — [CryEngine 3 docs: Procedural Weapon Animations [opened]](https://cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1605638)
- **Crysis third-person recoil:** three values from Crysis 2, `duration` 0.4, `strength` 0.06, `kickIn` 0.3. In Crysis 3 the first- and third-person algorithms still differed. — [CryEngine 3 docs [opened]](https://cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1605638)
- **Sway:** player movement and camera rotation are turned into weapon motion through look and strafe offsets. — [CryEngine 3 docs [opened]](https://cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1605638)
- Springs have a rest state ("static equilibrium") the weapon returns to. — [Opsive docs: Springs [snippet]](https://opsive.com/support/documentation/ultimate-character-controller/animation/springs/)
- TLOU Part II Remastered has a weapon-sway accessibility option under motion-sickness settings, so sway is a separate, scalable layer there. — [Destructoid (accessibility list) [snippet]](https://destructoid.com/?p=447170)

### Inferences
- In this engine, recoil and sway can be a spring offset on the weapon/right-hand IK target, applied before the left-hand IK solve, so the support hand follows the gun. Driving it from `Clock` with seeded randomness keeps replays deterministic (CLAUDE.md rule).

### Gaps
- No Naughty Dog or Coalition recoil numbers were found.

---

## 6. Finger poses on weapons (trigger finger, per-weapon hand poses)

### Takeaway
Hands are usually a separate layer: a per-weapon grip pose blended over the body animation, with the trigger finger posed separately (off the trigger when not firing, on it when firing).

### Cited Findings
- Trigger-finger and grip corrections can be done at runtime by editing finger bones (for example UE's Transform (Modify) Bone node), sometimes several bones per finger. — [UE forum "finger bones ... hold gun" [snippet]](https://forums.unrealengine.com/t/animation-finger-bones-correct-position-modyfication-to-hold-gun/140663)
- A separate hand-pose state machine blends between weapon grip, relaxed and sprint hands. — [UE forum "Best practice to implement and animate hands" [snippet]](https://forums.unrealengine.com/t/best-practice-to-implement-and-animate-hands/107264)
- Use a different animation set per gun and switch on equip. — [UE forum "Weapons, and Hand Placement" [snippet]](https://forums.unrealengine.com/t/weapons-and-hand-placement/12801/2)
- In Bethesda-style third person, a per-weapon "assembly pose" acts as a slave layer under the main animations. — [Nexus Mods forum [snippet]](https://forums.nexusmods.com/topic/13508091-animating-custom-3rd-person-hands-for-wpnidlereadyhkx)
- Trigger finger along the frame outside the guard in non-firing poses. — [PoseMyArt [snippet]](https://posemy.art/blog/drawing-gun-holding-poses/)

### Inferences
- Minimum: two static hand poses per weapon (right grip with the finger indexed along the frame, and with the finger on the trigger) plus one left-hand grip pose. Override the finger bones after the body pose, and blend the trigger finger in only while firing or aiming.

### Gaps
- No studio source (Naughty Dog, Coalition, Crystal Dynamics, Epic Lyra) on hand-pose layering or finger-override authoring was found.
