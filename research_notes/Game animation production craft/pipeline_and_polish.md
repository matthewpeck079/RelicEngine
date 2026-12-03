# Game animation production craft: from a mocap shoot to shipped clips

Scope note: these notes cover production craft only: shoot planning, solving and cleanup, hand polish, cutting clips, mixing keyframe with mocap, and production numbers. Runtime systems, inertialization, retargeting and data sources are covered in an earlier report and are not repeated here.

Source quality, in brief:
- **Primary or near-primary:** the Naughty Dog workflow slides (Simantov and Yates, no year stated), the CRYENGINE 3 "Mocap Cleanup" documentation, and Vicon Shogun's "Clean up data" help.
- **Practitioner articles, dated:** Kines (Gamasutra, 2000), Stripinis (Gamasutra, 2001) and Donovan (Gamasutra, 2012, quoting animators at Bungie, Rebellion and Creative Assembly).
- **Second-hand:** everything else, flagged inline where it is used. Several key sources could not be read: the GDC Vault talks (login required), GamesBeat (HTTP 403), DualShockers (connection failed) and the body of Jonathan Cooper's *Game Anim* chapter (paywalled).

## 1. How are shoots planned: move lists, dance cards and shot lists, takes, performer direction, props, floor markings?

### Takeaway
Shoot planning runs from an animation list per character to a flowchart, and from there to a shot list with one row per move. Each row records file name, frame estimate, capture-space size, props and loop or transition status, with start and end poses for transitions. Shots are grouped into days by space size and talent. One director gives all performer direction. For locomotion, Ubisoft's "dance cards" replaced one-move-per-take lists with scripted paths that cover starts, stops, turns and speed changes in long takes. Prop practice favours props that don't hide markers: Bungie built a wireframe rifle with a toy-gun grip.

### Cited Findings
- **Planning order:** build an animation list and flowchart for each character, check that every move can transition to every other, then derive the shot list. The shot list "is where you work out how to record each move." — [Animost, Motion capture for games: planning and direction, part 1](https://animost.com/tutorials/motion-capture-for-games-planning-and-direction-part-1/) (search summary; this series appears to republish the Gamasutra article below)
- **Shot list fields (Gamasutra, 2000):** character, talent, move name, description, file name, frame count, capture-space size, props, special set-ups, and whether the move is a loop or a transition. Transitions also record their start and end positions. — [Kines, "Planning and Directing Motion Capture for Games," Game Developer/Gamasutra, 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Transitions to capture:** walk-to-run starting on the left foot and on the right foot, crouch-to-walk, and falls from standing and from crouching, forwards and backwards. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Frame counts are estimates only:** "No human being is going to be able to throw a punch in precisely fifteen frames," so plan with relative timing. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **File naming:** codes such as "SGSA001A" stand for character, stance, action type, move number and version. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Rebellion's naming advice:** capture and name each action as a separate asset, because that matches how the assets are used and saves processing and animator time. — [Donovan, "10 Tips: Getting the Most from Motion and Performance Capture," Gamasutra, 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **Scheduling (Gamasutra, 2000):**
  - Group shots by talent, capture-space size, special set-ups and logical order.
  - Capture rest frames and loops before the moves that branch from them.
  - Example days: day 1 uses a small space for stand, walk, attack and crouch; day 3 uses a large space for runs, transitions, falls and stunt rigs.
  - Plan about "six hours of capture time" per day.
  - Hold principal capture in months 4–8 of a 14-month cycle, split into at least two sessions "spaced several weeks apart."
  
  — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Scheduling (Gamasutra, 2001):**
  - Book an extra half-day of stage time for reshoots and forgotten shots.
  - Don't put the most demanding shots first or last.
  - Give the performer a 15-minute break when they rub a shoulder or ankle.
  - Check the data on the system before leaving, because "a loose marker can mess up the final data."
  
  — [Stripinis, "Exorcising Satan's Rotoscope," Gamasutra, 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)
- **Wait for first-pass animation:** Rebellion delayed mocap on Sniper Elite V2 until the game reached first-pass standard. The animators had already defined the content, which avoided capturing redundant or incompatible data, and the studio gave the mocap house exact prop requirements and measurements. — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **Previs and set matching at Naughty Dog (Uncharted 4):**
  - The whole scene is assembled in the DCC tool before the shoot.
  - "Live animatics" are performed on a real stage or outdoors to test whether the action is physically possible.
  - The capture stage and its props are rebuilt in the DCC tool at the same scale, so the capture matches the game scene.
  
  — [CGWorld GDC 2017 report (Japanese, second-hand, read through translation)](https://cgworld.jp/feature/1704-gdc2017-vol4.html)
- **Get it right on the stage:** the Naughty Dog workflow slides list acting and direction, orientation, origin, Z-axis and naming conventions as things to settle during capture. — [Simantov and Yates, "Uncharted Animation Workflow" slides (no year; the references point to the Uncharted 1 era, which is an inference)](https://www.slideshare.net/mobile/naughty_dog/uncharted-animation-workflow)
- **Dance cards (Ubisoft Toronto, GDC 2016):** Kristjan Zadziuk's team "worked out a set of dance cards." These are paths that actors follow in the mocap volume so the takes cover the full range of motion while avoiding "redundant data." — [O3DE blog on motion matching (second-hand)](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- **Dance card phases:** DualShockers reported that the cards were split into phases for starts and stops, turns, accelerations, decelerations, speed transitions and snaking. The aim was to capture the fewest moves that still cover a basic locomotion set, in less time and less space. — [DualShockers (search summary only; the page could not be fetched)](https://www.dualshockers.com/ubisoft-introduces-motion-matching-the-first-step-to-next-gen-animation/)
- **Crew roles:** Creative Assembly's Pete Clapperton defines three roles in advance: a system operator, a marker watcher and a director. The others "need to know when to shut up." — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **One voice on set:** the director should be the only person who gives the talent direction. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Be specific about the character:**
  - Kate Saxon, a performance director, cites a stunt performer playing a messy street fighter. Without that direction, the fights would have read as trained combat.
  - Creative Assembly hired Britain's Olympic kendo team for Total War: Shogun 2. Their movement was too precise and "processed" for battle scenes, and they had to be told to loosen up.
  
  — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **Casting:** match the performer's height and build to the character, because the performer's skeleton drives the motion. Look for stunt performers, martial artists, gymnasts or athletes who "move fluidly," and avoid idiosyncrasies such as "a bad knee." — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Takes and slating:**
  - Run a slate camera with timecode synced to the mocap data.
  - Show a slate with the file name, move name and take number.
  - Trace rest-frame outlines on acetate over the monitor so the performer can return to the same pose.
  - Mark preferred takes on the shot list and send the take number with timecode in and out points to processing.
  
  — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Trust the performer on takes:** Bungie's Kurt Nellis says actors' instincts about which take is best are often right. — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **Props and suits at Bungie (Halo: Reach):**
  - Realistic guns blocked the chest markers and made hand positions inaccurate.
  - Mocap lead Troy McFarland built a wireframe rifle from the in-game Maya model, with a toy gun as the handle for its comfortable grip and working trigger.
  - One-piece suits stopped hand rotation being captured. The fix was shorter sleeves, gloves with extra fabric, and room for wrist markers.
  
  — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **Prop measurements:** keep an appendix of scene and prop measurements matched to the game environment. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Prop weight and material:** use props of similar size and weight to the real objects, and avoid metal. — LinkedIn post by a mocap practitioner (search summary only; low-authority source; [link](https://mt.linkedin.com/in/antoninocuti))

### Inferences
- The craft has stayed stable for 25 years: one shot list per move, rest poses and loops first, transitions listed by start and end pose, and one director.
- The modern change is the dance card for locomotion. Instead of many short takes of isolated moves, performers follow scripted floor paths in long takes, and the clips are cut out afterwards.
- Hiding fewer markers (Bungie's wireframe gun) mattered more to these studios than prop realism.

### Gaps
- **Weighted prop guns:** I found no primary source that specifies weighted prop guns. Bungie's wireframe rifle is the nearest documented practice.
- **Floor markings:** no source in reach describes taping exact speeds, stride lengths or turn angles (for example 45°, 90° and 180° marks) on the stage floor. Kines mentions only "distances, contact points" and a measurement appendix.
- **Takes per move:** no figure was found.
- **Unread primary sources:** Zadziuk's GDC 2016 slides and video, and Cooper's *Game Anim* chapter 11, "Our Project: Motion Capture" ([Taylor & Francis page](https://www.taylorfrancis.com/books/9781315105871/chapters/10.1201/b22299-11), paywalled). These would be the best sources on dance cards and modern shoot practice.
- **Naughty Dog's GDC 2015 mocap pipeline talk (Damon Shelton):** listed but not watched ([80.lv pointer](https://80.lv/articles/the-motion-capture-pipeline-of-the-last-of-us); video at https://www.youtube.com/watch?v=2GoDlM1Z7BU).

## 2. Solving and cleanup: what goes wrong in raw mocap, and what are the standard cleanup steps?

### Takeaway
Cleanup happens in two stages:
1. **Marker stage** (Vicon Shogun Post): fix label swaps first, then remove bad data, fill gaps, filter noise and re-solve.
2. **Skeleton stage** (MotionBuilder, Max or Maya): filter rotations, with the hands filtered hardest; fix bad clavicle and foot mapping on layers; lower a floating root; plant feet and hands with per-frame plant keys; lock props with IK.

Both official documents insist on keeping the underlying capture instead of deleting keys.

### Cited Findings
- **Vicon Shogun 1.9 cleanup order:**
  1. Assess the data quality.
  2. Fix labeling swaps and errors first: "Before filling gaps, you must find and fix any labeling swaps or errors in your data."
  3. Find bad data (Find Bad Data, with Threshold, Cut-Off and Sensitivity), Cut it, then fill.
  4. Fill gaps.
  5. Filter noise on a selected range (defaults: Cut Off 0.3, Threshold 15; optional Smooth In/Out at 20%).
  6. Run "Solve Solving Ranges" after each cleaned range, then solve the entire take at the end.
  
  — [Vicon Shogun 1.9 help, "Clean up data"](https://vicon-help.atlassian.net/wiki/spaces/Shogun19/pages/13795574/Clean+up+data)
- **Swaps are fixed before gaps** because gap filling predicts a marker from the data before and after the gap. Rigid fill rebuilds a marker from similarly moving markers. Occlusion fixing should run only once, either during capture or at the end of post-processing. — [Vicon help (search summary of the Shogun 1.x pages)](https://vicon-help.atlassian.net/wiki/spaces/Shogun113/pages/84221868/Clean+up+data)
- **CRYENGINE 3 skeleton-stage cleanup, in order** ([CRYENGINE 3 documentation, "Mocap Cleanup"](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1310883)):
  1. Clean "as closely as possible to the original capture without pasting any game poses."
  2. Run rotation blur filters from the root up the spine and down the arms. Preview, and undo if the result looks worse.
  3. Smooth the root position only rarely.
  4. Filter the hands harder, because they carry the most noise.
  5. Fix clavicles rotated too low, a common result of bad MotionBuilder mapping, on a layer and then collapse it.
  6. Replace broken finger poses with an open-hand pose for now.
  7. Fix foot rotation on a layer.
  8. Lower a root that is too high, leaving the feet floating, with "body vertical."
  9. Lock props such as a rifle with IK (left hand following the right) and planted keys across the whole range.
- **Foot and hand contacts (CRYENGINE):**
  - Plant keys per frame across the contact range, using the Cry Plant Key script for planted, sliding or align keys. This "preserves the original knee and elbow angles" better than deleting keys and planting only the endpoints.
  - Fix ground penetration by layering limb corrections or rotating the root slightly.
  - Finish with align-to-snapshot on the hands and feet.
  - Never delete or lock ranges of keys, because that destroys the underlying capture.
  
  — [CRYENGINE 3 "Mocap Cleanup"](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1310883)
- **Uncleaned data:** played at this stage, the motion will show "wild feet sliding and arms flailing." — [CRYENGINE 3 docs (search summary)](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1310883)
- **Why hand editing of dense data is hard:** mocap puts a key on every joint on every frame, so editing one frame creates a spike that shows as a twitch. The author cites 4,320 rotation keys per second for a 24-joint skeleton at 60 fps. — [Stripinis 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)
- **Proportion mismatch:** pick a performer close to the character's proportions, rescale the capture onto the game skeleton, and correct mismatched joint axes per joint with a script. — [Stripinis 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)
- **Blocked markers cost cleanup time:** Bungie found that markers hidden by realistic props lengthened cleanup. — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **Reshoots:** review the processed data with the animators, and reshoot missing moves while that is still possible. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Editing on a control rig:** in MotionBuilder, the combined Story-mode motion is plotted (baked) to an IK/FK Control Rig so the animator can tweak poses and keys. — [Animation Mentor blog (search summary)](https://www.animationmentor.com/?p=99261)
- **Foot contact tools by package:** MotionBuilder has built-in foot contact tools, and Maya uses HumanIK floor contacts. — [MoCap Online blog (vendor; search summary)](https://mocaponline.com/blogs/mocap-news/mocap-data-cleanup-workflow)
- **Cleanup time:** a vendor quotes about 2–4 hours of cleanup per minute of final animation, and 30–60 minutes each for curve filtering and for contact cleanup. — [MoCap Online (vendor marketing, not an industry benchmark)](https://mocaponline.com/blogs/mocap-news/mocap-data-cleanup-workflow)

### Inferences
- The failure list the sources support is:
  - marker label swaps;
  - occlusion gaps, often caused by props or suits;
  - high-frequency noise, worst in the hands and fingers;
  - bad mapping at the clavicles and feet;
  - a root that is too high or too low, so the feet float or sink;
  - foot slide and ground penetration;
  - twitches caused by editing dense keys.
- Intersections (limbs through the body or props) are not named explicitly in the sources I read, but the CRYENGINE layer fixes for limbs and roots address the same class of problem.
- The shared rule is to correct on a layer over the capture, not by deleting keys.

### Gaps
- I found no official MotionBuilder (Autodesk) documentation page on foot-contact or Floor Contact settings.
- No studio-specific numbers for cleanup time were found, apart from vendor marketing and one 2001 author (see question 6).

## 3. Polish: what do animators change by hand after cleanup, and why?

### Takeaway
At Naughty Dog, the stated polish goals for mocap were to sharpen timing (snap, impact, responsiveness, cutting dead pauses) and to push poses (more dynamic, readable in silhouette), adding keyed breakdowns where needed. They worked with a time-warp tool and a "Trace Mocap" tool that rebuilds the motion from extreme poses with fewer keys. A Japanese report of Naughty Dog's GDC 2017 talk says the opposite: that Uncharted 4 capture goes in unaltered. That report is second-hand, and probably refers to cinematic performances.

### Cited Findings
- **Polish steps in the Naughty Dog workflow slides (both pipelines):**
  - Accentuate timing: "add snap and impact," make the motion more responsive, and remove unnecessary pauses.
  - Accentuate poses: make them more dynamic and more readable in silhouette.
  - Add keyframed breakdowns where needed.
  
  — [Simantov and Yates, "Uncharted Animation Workflow" slides (no year)](https://www.slideshare.net/mobile/naughty_dog/uncharted-animation-workflow)
- **Mocap-specific tools in the same slides:**
  - "Time warp" for dense key data, used to fix responsiveness, add snap and impact, and correct cadence.
  - "Trace Mocap," which snaps the extreme poses so the motion can be rebuilt with fewer keys.
  - "Flatten to Mocap."
  - An Arc Tool and a "True" IK/FK spline tool.
  
  The slides contrast mocap ("real-world physics, slower movement") with keyframe ("70% interpolated," with exaggerated, interpreted physics). The team blended the two for a "hyper-real" look. — [Simantov and Yates slides](https://www.slideshare.net/mobile/naughty_dog/uncharted-animation-workflow)
- **Conflicting account:** the Japanese report of Naughty Dog's GDC 2017 talk on Uncharted 4 says captured data goes into the game without post-shoot alteration. It contrasts this with Japanese pipelines, where animators heavily rework performances for appeal. This finding is contradicted by the [Simantov and Yates slides](https://www.slideshare.net/mobile/naughty_dog/uncharted-animation-workflow) above, which list explicit polish. The difference may come from cinematic versus gameplay animation, from different eras, or from the translation. — [CGWorld GDC 2017 report (second-hand)](https://cgworld.jp/feature/1704-gdc2017-vol4.html)
- **Naughty Dog edits its capture:** the studio "doesn't simply take raw mocap and drop it into the game," and edits and refines the material afterwards. Marianne Hayden, a cinematic animator on all four Uncharted games and The Last of Us, lists keyframe and mocap clean-up among her tasks. — [Search summary of Behind the Cinematic, "Marianne Hayden" (second-hand)](https://www.behindthecinematic.com/people/marianne-hayden/)
- **Additive curve fitting (2001):**
  - The mocap is held in a "data holding tank" (dynamic attributes in Maya).
  - The animator adds keys, with tangents, on the real curves only where needed, by scrubbing or hand-posing.
  - This adjusts poses and timing without fighting dense keys, and keeps the export small.
  
  — [Stripinis 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)
- **Blend into game poses (CRYENGINE):**
  - After cleanup, paste the game idle pose on frame 1 of a layer and blend from it into the mocap by about frame 17 (usually within about 50 frames).
  - Lock the last clean frame, for example frame 68, and paste the target end pose at the end, for example a prone pose at frame 84.
  - This keeps the middle of the performance while matching the game's pose library.
  
  — [CRYENGINE 3 "Mocap Cleanup"](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1310883)
- **Mocap as a starting point:** John Lasseter's advice, quoted on a course page, is to use mocap as a starting point and change its timing and poses to caricature it. — [Reallusion course page (second-hand quotation)](https://www.reallusion.com/iclone/maya-motionbuilder-alternative/mocap-animation-courses.html)
- **Review at scale:** Naughty Dog's internal tool Tasker lets reviewers flag specific problems in a sequence, so polish can be targeted without everyone replaying the game. — [GamesBeat on Jeremy Yates's GDC 2017 talk (search summary; page returned HTTP 403)](https://gamesbeat.com/how-planning-and-technology-helped-naughty-dog-animate-uncharted-4-a-thiefs-end); also mentioned in [CGWorld](https://cgworld.jp/feature/1704-gdc2017-vol4.html)

### Inferences
- In the one primary studio source, polish means two things on top of clean data:
  1. **Timing:** faster anticipation into a hit, sharper impacts, and no dead frames. In-game responsiveness matters more than film realism.
  2. **Poses:** extremes pushed for a clearer silhouette.
- Both are done by retiming the dense data (time warp) or by reducing it to key poses and re-keying (Trace Mocap), not by editing frame by frame.
- Arcs are polished with dedicated tools: Naughty Dog lists an Arc Tool.

### Gaps
- I could not reach modern talk-level examples with concrete before-and-after edits: weight shifts, overlap, foot contacts tuned by feel, or exaggeration amounts. Leads that would cover them:
  - GDC Animation Bootcamp talks, such as Yates and Soria at GDC 2017.
  - Santa Monica Studio and Guerrilla animation talks.
  - Cooper's *Game Anim*.
  
  All of these sit behind GDC Vault or a paywall.
- "Overlap" and "removing noise as a style choice" are not named in any source I read.

## 4. How are loops cut from raw takes, and how are starts, stops and transitions cut?

### Takeaway
The sources reached describe the basics:
- A loop needs matching start and end poses and matching tangents (velocities).
- Transitions are captured, and logged, by their start and end poses.
- Shots that open or close in a game pose are blended from and into that pose on a layer.
- World translation is kept (no snap back to the origin).
- Clips that end turned get a world-space body rotation.

I found no primary account of a studio's loop-cutting procedure, such as how frames are chosen or how cycles are cross-blended.

### Cited Findings
- **Why loops are hard:** the start and end poses, and their tangents, must match. With dense keys this is "no more challenging" than looping traditional keyframe animation, once additive curve fitting is used. — [Stripinis 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)
- **Loops and rest poses first:** capture loops and rest frames before the branching moves. Mark loop or transition status on the shot list, with start and end positions for each transition. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Blending into and out of game poses:** CRYENGINE's procedure for making motion "game compatible":
  - Blend from the pasted game idle into the mocap, lock the last clean frame, and paste the target end pose.
  - Delete the body-horizontal key so world translation is kept: "Otherwise the character snaps back to the origin."
  - For a motion that ends rotated, use world-space body rotation to turn the character from its game-facing direction to the capture's final rotation.
  
  — [CRYENGINE 3 "Mocap Cleanup"](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1310883)
- **Dance-card takes are cut afterwards:** Ubisoft's dance cards were reported to still need cleaner file splitting. — [DualShockers (search summary; not fetched)](https://www.dualshockers.com/ubisoft-introduces-motion-matching-the-first-step-to-next-gen-animation/)
- **Stitching cut clips:** a third-party motion-matching asset guide describes stitching cut clips together to mimic a mocap dance card. — [Motion Matching for Unity authoring guide (third-party asset documentation; search summary)](https://motion-matching-for-unity.readthedocs.io/en/latest/Motion%20Matching%20-%20Guide%20for%20Animation%20Authoring.pdf)
- **Loop checklist (third-party asset documentation):**
  - Match the first and last frames for root position, root rotation, limb positions and velocity.
  - Test the loop over 3 or more cycles for pops, foot-contact errors and root jumps.
  - Remove T-pose frames before export.
  - Keep a single frame rate (30 or 60 fps) across all clips.
  
  — [Motion Matching for Unity, animation guide](https://motion-matching-for-unity.readthedocs.io/en/latest/animation-guide/). This is not a studio source. Its locomotion speed table (3–4 m/s for a "normal walk," 9+ m/s for a sprint) is implausible, since a real walk is about 1.4 m/s, so do not use those numbers.
- **Uncharted cleanup step:** the Naughty Dog workflow slides list a step to import the capture onto a "mocap layer, then move it into place," for aligning the take's origin and facing to the game. — [Simantov and Yates slides](https://www.slideshare.net/mobile/naughty_dog/uncharted-animation-workflow)
- **Transitions at Insomniac:** the first few frames of Spider-Man's zip-to-point move are an automated linear blend from the previous animation. — [New Frame Plus video transcript on Amara (second-hand; search summary)](https://amara.org/subtitles/969aFDROorFp/en/1/download/Spider-Mans%20Animation%20The%20Zip%20To%20Point.en.txt)

### Inferences
- Standard practice from these sources is:
  1. Pick a cycle window whose end pose and velocity match its start.
  2. Hand-correct the seam on a layer.
  3. Remove the forward drift for in-place clips, or keep root translation for root-motion clips.
  4. Re-plant the feet across the seam.
- The sources support this only in pieces. No single primary source states the procedure.

### Gaps
- **No primary studio account** of:
  - choosing loop frames (pose or velocity matching across a take);
  - cross-fading cycle ends ("cycle blending");
  - root-motion extraction from the hips: projecting the hip trajectory to the ground, then smoothing;
  - the in-place versus root-motion authoring choice;
  - how start and stop clips are trimmed (for example, cutting a start at the first planted foot).
- Likely sources: Cooper's *Game Anim*, and GDC talks on locomotion such as Zadziuk 2016, Naughty Dog's TLOU2 motion matching talk by Mach and Zhuravlov at GDC 2021 ([listing](https://naughtydog.com/blog/naughty_dog_at_gdc_2021)), and Ubisoft's For Honor talks. None could be read here.

## 5. How are keyframe and mocap mixed: hands, faces, weapons?

### Takeaway
Studios layer them:
- full-body mocap for the base motion;
- keyed or library hands and fingers;
- additive layers for aim, leans, flinches and idles;
- partial layers for faces, reloads and arms;
- IK-locked weapons.

Moves that can't be captured, such as superhero traversal, cartoon motion and creatures, stay keyframed.

### Cited Findings
- **Naughty Dog's layering (Uncharted workflow slides):**
  - Fingers come from an "iToons" animation library.
  - Full-body layers carry the base motion.
  - Additives cover aim, leans, randomness, flinches and idles.
  - Partials cover facial, reloads and arms.
  - Keyframe work used "Poor Man's Mocap," tracing poses from video, alongside real mocap.
  
  — [Simantov and Yates slides](https://www.slideshare.net/mobile/naughty_dog/uncharted-animation-workflow); "poor man's mocap" for most of the Uncharted: Drake's Fortune animation is also reported by [Destructoid, GDC 2008 (search summary)](https://www.destructoid.com/gdc-08-the-animation-of-uncharted-drakes-fortune/)
- **Weapons and hands (CRYENGINE):** use IK to make the left hand follow the right on a weapon, with planted keys across the range. Replace bad finger capture with an open-hand pose, to be revisited. — [CRYENGINE 3 "Mocap Cleanup"](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/1310883)
- **What mocap can't do:** it isn't suited to cartoony styles or to what can't be captured, such as swimming, serious injuries or imaginary creatures. Those are keyframed. — [Stripinis 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)
- **Hand capture at Bungie:** standard suits did not capture hand rotation, so Bungie altered the suit (shorter sleeves, gloves, wrist markers). — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)
- **Insomniac's Spider-Man traversal:** an animator's reel describes the Miles Morales swinging traversal set and tricks as "All keyframe." Animation director Robert Coddington describes directing actors on the mocap stage for other content. — [James Ham reel on Vimeo (one animator's own shots)](https://vimeo.com/490827337); [Sector.sk interview with Robert Coddington (search summary)](https://www.sector.sk/game-news/293005/evolution-of-animation-from-knockout-kings-to-marvel-s-spider-man-2-an-interview-with-animation-director-robert-coddington.htm)
- **Faces:**
  - Uncharted 4 face rigs used "between 300 and 500 bones," against about 90–100 in earlier titles (writer Josh Scherr).
  - The Last of Us Part II's facial animation is covered by a PlayStation Blog piece.
  
  — [Search summary citing GameSpot](https://www.gamespot.com/articles/uncharted-4-dev-flaunts-new-milestone-in-face-anim/1100-6427293/) and [PlayStation Blog](https://blog.playstation.com/?p=334953) (pages not fetched)
- **Full performance capture for cinematics:** House of Moves' Jimmy Corvan contrasts it with the old split: voice recorded in a booth, body captured separately, and animators blending the two. Full capture keeps natural imperfections, such as vocal strain as an actor tires. — [Donovan 2012](https://gamedeveloper.com/design/10-tips-getting-the-most-from-motion-and-performance-capture)

### Inferences
- The consistent split is:
  - **Body:** mocap, cleaned, then retimed and posed.
  - **Fingers:** library or keyed poses, because capture is noisy.
  - **Weapons:** constrained to the hands with IK.
  - **Faces:** captured separately (head-mounted or full performance capture), then layered as partials.
  - **Aim, leans and hit reactions:** additives.

### Gaps
- No primary source in reach details how faces are finished by hand after capture, for example how much animators keyframe over head-cam solves at Naughty Dog, Rockstar or Remedy.
- No source covered how weapon handling is keyed versus captured beyond the IK locking above.

## 6. Numbers: team sizes, clip counts per game or character, time per clip

### Takeaway
The headline counts are large but mostly second-hand: Uncharted 4 had about 34,000 animations, Red Dead Redemption 2 about 300,000, and GTA VI is said to have over 600,000. Team sizes and time per clip are essentially unpublished in the sources I could reach.

### Cited Findings
- **Uncharted 4:** 1,200 story sequences, 34,000 animations and 14.5 hours of animation, from Jeremy Yates's GDC 2017 talk. — [GamesBeat (search summary only; HTTP 403)](https://gamesbeat.com/how-planning-and-technology-helped-naughty-dog-animate-uncharted-4-a-thiefs-end)
- **Uncharted 4, Drake alone:** a DualShockers headline says Drake has 3.5 hours of animation and the market scene has 30 minutes. — [DualShockers (headline only; fetch failed)](https://www.dualshockers.com/uncharted-4-on-ps4-includes-3-5-hours-of-animations-just-for-drake-30-minutes-for-the-market-scene/)
- **Red Dead Redemption 2:**
  - About 300,000 animations and 500,000 lines of dialogue, from Dan Houser via Vulture, as relayed by aggregators.
  - 2,200 days of motion capture (a Guinness record).
  - About 1,200 SAG-AFTRA actors, 700 of them with speaking lines.
  
  — [TechSpot (aggregator)](https://www.techspot.com/news/76927-red-dead-redemption-2-details-revealed-60-hours.html); [Guinness World Records](https://guinnessworldrecords.com/world-records/557479-most-motion-capture-work-performed-for-a-videogame); [Looper (aggregator)](https://www.looper.com/664407/what-red-dead-redemption-2-looks-like-without-the-special-effects/). All are search summaries, not fetched.
- **GTA VI:** "well over" 600,000 animations, against 55,000 for GTA V and 300,000 for RDR2. — [GamingBolt (search summary)](https://gamingbolt.com/grand-theft-auto-6-features-well-over-600000-animations-double-of-red-dead-redemption-2); [TechRadar (search summary)](https://techradar.com/gaming/rockstar-reveals-it-built-a-gta-6-team-that-focused-solely-on-creating-more-realistic-npcs-with-over-600-000-animations-twice-as-many-as-red-dead-redemption-2-had)
- **Time per animation (one author, 2001):** a first pass of 30–60 minutes plus about 2 hours of refinement per animation. This is one author's workflow, not an industry figure. — [Stripinis 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)
- **Shoot-day budget:** about six hours of capture per day, with principal capture in months 4–8 of a 14-month project. — [Kines 2000](https://gamedeveloper.com/production/planning-and-directing-motion-capture-for-games)
- **Import speed:** a 300-frame full-character animation took "roughly 1 second to import." — [Simantov and Yates slides](https://www.slideshare.net/mobile/naughty_dog/uncharted-animation-workflow)
- **Memory cost of raw data:** 4,320 rotation keys per second for 24 joints at 60 fps. — [Stripinis 2001](https://www.gamedeveloper.com/programming/exorcising-satan-s-rotoscope-motion-capture-from-an-animator-s-perspective)

### Inferences
- "Animations" in the Rockstar counts almost certainly include every variant, additive and NPC ambient clip, not distinct mocap performances. They are not comparable to per-character locomotion sets. This is an inference; no source defines the unit.

### Gaps
- **No team sizes** were found for the animation or mocap departments at Naughty Dog, Rockstar, Ubisoft, Santa Monica, Guerrilla, Remedy, Insomniac or EA.
- **No clip counts** were found for The Last of Us Part II, God of War, Horizon, Control or Spider-Man, and no per-character locomotion clip counts.
- **No modern time-per-clip figure** from a studio was found. The "2–4 hours of cleanup per minute" figure is vendor marketing ([MoCap Online](https://mocaponline.com/blogs/mocap-news/mocap-data-cleanup-workflow)).
- **Uncharted 4 and RDR2 figures** should be verified against the original GamesBeat and Vulture articles before they are quoted.
