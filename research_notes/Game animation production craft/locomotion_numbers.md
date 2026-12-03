# Locomotion numbers: realistic human gait and game-character timing

Research notes, 2026-12-02. Every number below is tagged with how directly it was verified:
- **[page]** seen on the cited page or abstract during this session;
- **[snippet]** seen only in a search-result snippet tied to that URL (page not opened or blocked), so check it before relying on it;
- numbers recalled from memory but not verified this session are kept out of Cited Findings and listed under Gaps as "unverified recall".

## Human biomechanics: speeds, cadence, stride, walk-run transition, support/flight phases, pelvic bounce, aim-walking pace

### Takeaway
Comfortable adult walking is about 1.2-1.4 m/s (Bohannon's normative range: 0.94-1.43 m/s by age and sex), and people switch from walking to running at about 2.0 m/s (Froude number about 0.5, cadence about 140 steps/min). Running speed rises mostly through longer strides up to about 7 m/s, and mostly through faster steps above that. No military or police manual found gives a numeric pace for walking while aiming. Guidance only describes short, smooth steps, "only as fast as you can still hit".

### Cited Findings

**Reference table (sourced values only)**

| Quantity | Value | Units | Source / verification |
|---|---|---|---|
| Normal (self-selected) walking speed, healthy adults | 0.943 (women 80-99) to 1.434 (men 40-49) | m/s | Bohannon & Williams Andrews 2011, *Physiotherapy* 97(3):182-9, meta-analysis of 41 studies, 23,111 adults [page: abstract via PubMed E-utilities] — [PubMed 21820535](https://pubmed.ncbi.nlm.nih.gov/21820535/) |
| Preferred walk-run transition speed (PTS) | ~2.0 (7.2 km/h) | m/s | Wikipedia summary citing Raynor 2002, Hanna 2000, Kram 1997, Turvey 1999 [page] — [Wikipedia: Transition from walking to running](https://en.wikipedia.org/wiki/Transition_from_walking_to_running) |
| PTS, non-runners / runners | 7.23 ± 0.25 km/h (2.01 m/s) / 7.42 ± 0.25 km/h (2.06 m/s) | km/h | Rotstein, Inbar, Berginsky & Meckel 2005, *Med Sci Sports Exerc* [page: abstract] — [PubMed 16286854](https://pubmed.ncbi.nlm.nih.gov/16286854/) |
| Energetically optimal transition speed | 8.02 ± 0.84 (non-runners), 7.90 ± 0.48 (runners), i.e. ~2.2 m/s | km/h | same Rotstein 2005 [page]. PTS was significantly *below* the energetic optimum, so people start running before running is cheaper. |
| Froude number at walk-run transition | ~0.5 (theoretical walking maximum 1.0) | dimensionless (v²/gL) | Wikipedia citing Hreljac 1995 and Biewener 1991 [page] — [Wikipedia](https://en.wikipedia.org/wiki/Transition_from_walking_to_running) |
| Cadence at walk-run transition | ~140 steps/min classifies the transition; 136-161 steps/min across children to young adults | steps/min | [snippet] — [PMC8629136](https://pmc.ncbi.nlm.nih.gov/articles/PMC8629136); [PubMed 37336086](https://www.pubmed.gov/37336086/) |
| Stance / swing share of one leg's gait cycle (walking) | 60 % / 40 % | % of gait cycle | University of Missouri PM&R teaching slides [snippet] — [Normal Gait (Missouri)](https://medicine.missouri.edu/sites/default/files/pm-r/Normal_Gait.pdf) |
| Double support in walking | ~20 % of gait cycle (two ~10 % periods) | % of gait cycle | [snippet] review of spatiotemporal gait parameters; Missouri slides — [Normal Gait (Missouri)](https://medicine.missouri.edu/sites/default/files/pm-r/Normal_Gait.pdf) |
| Average adult cadence (walking) | 100-115 | steps/min | [snippet] clinical trial record — [NCT03687840](https://clinicaltrials.gov/study/NCT03687840) |
| Running speeds studied for stride strategy | 3.5 ± 0.1, 5.2 ± 0.1, 7.0 ± 0.1, 9.0 ± 0.7 (max sprint) | m/s | Dorn, Schache & Pandy 2012, *J Exp Biol* 215:1944-1956 [page] — [JEB](https://journals.biologists.com/jeb/article/215/11/1944/10883/Muscular-strategy-shift-in-human-running) |
| Speed where running strategy shifts | ~7.0: below it, stride length rises by a larger % than stride frequency; above it, frequency rises more | m/s | Dorn et al. 2012 [page] — [JEB](https://journals.biologists.com/jeb/article/215/11/1944/10883/Muscular-strategy-shift-in-human-running) |
| Ground contact time vs running speed | falls monotonically as speed rises (P < 0.01) | — | Dorn et al. 2012 [page]. Absolute values are in its Table 2, which did not come through. |

**Other cited points**
- Faster running brings shorter contact time, longer flight time, and longer and faster steps. Elite and less-experienced runners did not differ in contact time at any speed tested (10 vs 15 km/h). [snippet] — [PubMed 36354527](https://pubmed.ncbi.nlm.nih.gov/36354527/)
- Expert runners show a lower duty factor (fraction of the cycle on the ground) and less variable vertical centre-of-mass oscillation. Oscillation variability rises at 15 km/h compared with 10 km/h. [snippet] — [PubMed 36354527](https://pubmed.ncbi.nlm.nih.gov/36354527/)
- Cueing a higher cadence or less vertical oscillation both lowered loading rates in a 20-runner trial. This shows bounce and cadence can be traded against each other at a given speed. [snippet] — [PubMed 30140556](https://pubmed.ncbi.nlm.nih.gov/30140556/)
- Walking has smaller vertical centre-of-mass excursions than running because it has no flight phase. [snippet] — [PMC1664632](https://pmc.ncbi.nlm.nih.gov/articles/PMC1664632). Saini et al. 1998 (*J Biomech Eng* 120(1):133-139) showed that a single sacral marker estimates walking vertical centre-of-mass displacement about as well as full segmental analysis (p = 0.119 to 0.839 between methods; force-plate method differed, p < 0.01). The abstract gives no cm values [page]. — [Penn State record](https://pure.psu.edu/en/publications/the-vertical-displacement-of-the-center-of-mass-during-walking-a-/)
- **Moving while aiming (tactical walk):** No field manual found states a numeric speed. What was found:
  - The US Army Marksmanship Unit's close-quarters marksmanship course trains shooting while walking, jogging and running, forward and laterally, but gives no speeds [snippet] — [army.mil: USAMU Trains Soldiers in CQM](https://www.army.mil/article/75584/usamu_trains_soldiers_in_cqm).
  - A Canadian police-training article says the pace should be only as fast as you can still hit the target, and that almost everyone slows down when engaging [snippet] — [Blue Line](https://blueline.ca/when_the_chips_are_down-2925).
  - A CQB instructor describes a smooth, almost rhythmic cadence of short steps, with speed coming only with skill [snippet] — [Loadout Room](https://loadoutroom.com/how-to-simultaneously-walk-and-shoot-like-a-pro/).
  - FM 21-18 *Foot Marches* covers unit march rates, not individual shooting on the move — [FM 21-18](https://elon.edu/assets/docs/rotc/FM%2021-18%20Foot%20Marches.pdf).
  - A study of marksmanship while walking with the weapon aimed used self-selected slow, standard and fast speeds; the snippet gives no values. The PMID guessed from the dead link turned out to be an unrelated drop-jump paper. — [bohrium listing (404)](https://bohrium.dp.tech/paper/arxiv/36722162)

### Inferences
- **Derived:** speed = cadence × step length / 60. At 1.4 m/s and 110 steps/min, a step is about 0.76 m and a stride (two steps) about 1.5 m. A teaching slide's "average stride length = 60 cm" is almost certainly a *step* length, or a slow pathological gait; sources disagree, see Gaps.
- **Derived:** Froude 0.5 = v²/(g·L). With leg length L ≈ 0.9 m, v = √(0.5 × 9.81 × 0.9) ≈ 2.1 m/s, which matches the measured 2.0-2.1 m/s. To scale the transition to a character of a different size, use √(leg length).
- **Derived:** At 2.0 m/s and ~140 steps/min, a transition step is about 0.86 m. A walk clip played much past ~2.0-2.2 m/s, or a run clip played much below it, is outside what humans choose.
- **Inference for animation checks:** Up to ~7 m/s, a faster run cycle should mainly show *longer strides*. Only near sprint should cadence climb steeply. A sprint made by speeding up a jog clip's playback gets this backwards.
- **Inference:** A walk-while-aiming pace below normal walking speed (roughly 0.8-1.2 m/s) agrees with "only as fast as you can hit" and "short steps". This is an estimate, not a sourced figure.

### Gaps
- **Running and sprint absolutes not verified this session**: running cadence, contact and flight times, step lengths and vertical oscillation in cm at given speeds. Dorn 2012 Table 2 and the Frontiers 2020 PDF did not render.
  - Unverified recall: recreational running cadence about 160-180 steps/min; elite top sprint speed about 10-12 m/s with step frequency about 4.5-5 Hz and step length about 2.3-2.7 m; ground contact about 0.08-0.10 s at top speed. Check against Weyand et al. 2000 (*J Appl Physiol* 89:1991) and Dorn 2012 Table 2.
- **Pelvis and centre-of-mass vertical bounce in cm was not verified.**
  - Unverified recall: about 4-5 cm peak-to-peak in normal walking (classic Inman/Saunders figure) and about 6-10 cm vertical oscillation in distance running. Check against Gard, Miff & Kuo 2004 (*Hum Mov Sci*) and running-wearable studies.
- **Stride length conflict:** a snippet attributed 1.68-1.72 m stride at fast self-selected walking to a PMC healthy-adult table, and 0.91 m to a hemiplegia study's control group. Neither page was opened, and which PMC table holds which figure is uncertain.
- **Brisk-walking and jogging cadence thresholds not verified.** Unverified recall: about 100 steps/min ≈ moderate intensity (3 METs) and about 130 steps/min ≈ vigorous, for adults. Check against Tudor-Locke et al. 2018/2019 (CADENCE-Adults, *Int J Behav Nutr Phys Act*).
- **No numeric military "tactical walk" speed** was found in any official manual. Unverified recall: infantry individual rushes last about 3-5 s ("I'm up, he sees me, I'm down"). Check against FM 3-21.8 / ATP 3-21.8.

## Game values: published movement speeds, blend/cross-fade times, turn rates, acceleration, start/stop

### Takeaway
Very few game movement numbers are published. Unreal's documented properties use cm/s. Its class default MaxWalkSpeed of 600 cm/s (6 m/s, a fast run in human terms) is attested only by a forum quote of the source. No documented speeds were found for Uncharted, The Last of Us or Gears. Lyra's documentation describes techniques (distance matching, stride warping, orientation warping) but publishes no numbers.

### Cited Findings
| Quantity | Value | Units | Source / verification |
|---|---|---|---|
| Unreal `UCharacterMovementComponent::MaxWalkSpeed` engine default | 600 | cm/s (= 6.0 m/s) | Secondary: a forum/Q&A quote of `MaxWalkSpeed = 600.0f` from CharacterMovementComponent.cpp [snippet] — [Unreal Answers](https://answers.unrealengine.com/questions/814178/view.html); property documented in the [CharacterMovementComponent Python API](https://dev.epicgames.com/documentation/en-us/unreal-engine/python-api/class/CharacterMovementComponent) |
| Unreal `AirControl` meaning | 0 = no lateral control, 1 = full control at MaxWalkSpeed | fraction | [snippet] engine docs — [UE 4.26 API: UCharacterMovementComponent](https://docs.unrealengine.com/4.26/en-US/API/Runtime/Engine/GameFramework/UCharacterMovementComponent/) |
| Unreal `BrakingDecelerationWalking` meaning | constant deceleration when walking with no input | cm/s² | [snippet] — [UE 4.26 API](https://docs.unrealengine.com/4.26/en-US/API/Runtime/Engine/GameFramework/UCharacterMovementComponent/) (default value not shown) |
| Third Person template JumpZVelocity (one user's report) | 600 | cm/s | [snippet], forum answer. It conflicts with the 700 often quoted, see Gaps. — [Unreal Answers: realistic jump](https://answers.unrealengine.com/t/realistic-jump/452106) |
| Lyra stride warping formula | StrideScale = LocomotionSpeed / RootMotionSpeed (1 = unchanged, 0.5 = half stride, 2 = double) | ratio | [snippet] Epic pose-warping docs — [Pose Warping in Unreal Engine](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine); [FAnimNode_StrideWarping](https://dev.epicgames.com/documentation/unreal-engine/API/Plugins/AnimationWarpingRuntime/FAnimNode_StrideWarping) |

**Other cited points**
- **Lyra start states:** they begin with distance matching to keep the authored pose, then blend into stride warping as the character reaches the jog state. Stride warping covers cases that play-rate adjustment alone can't handle. [snippet] — [Epic tech blog: Adapting Lyra animation to your UE5 game](https://www.unrealengine.com/tech-blog/adapting-lyra-animation-to-your-ue5-game) (page returned 403).
- Lyra uses orientation warping because the player can move with 360° of freedom, and authors strafe animations for four cardinal directions. Distance matching "adjusts the playrate" where clip motion and gameplay motion are hard to match. The page gives no numeric clamps, blend times or turn thresholds [page]. — [Animation in Lyra (Epic docs)](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)
- Lyra clamps its play rate. A community user notes that setting "Play Rate Clamp" to (0,0) disables the clamp for testing; no default values are given [page]. — [Unreal forum thread, March 2024](https://forums.unrealengine.com/t/custom-animation-doesnt-work-for-stride-warping-but-retargeted-lyra-anims-work-fine/1593986)
- A tutorial's example settings must **not** be read as defaults: it explicitly says its values (MaxWalkSpeed 500, MaxAcceleration 2048, BrakingDecelerationWalking 2000, GroundFriction 8, JumpZVelocity 700, AirControl 0.2) are "values for this comparison, not the template's defaults" [page]. — [uhiyama-lab UE5 movement guide](https://uhiyama-lab.com/en/notes/ue/character-movement-component-guide/)

### Inferences
- **Derived:** Unreal's 600 cm/s default "walk" (6 m/s) sits far above the human walk-run transition (~2.0 m/s) and near the 5.2-7.0 m/s fast-run band in Dorn 2012. Read an engine "walk speed" as a gameplay jog/run cap, not a walk.
- **Derived:** When checking a game character against human data, convert units first (cm/s ÷ 100 = m/s). Then put each locomotion clip's measured root speed next to the human bands from the section above: walk ~1.2-1.4, transition ~2.0, run 3.5-7, sprint 7-9+ m/s.

### Gaps
- **The engine defaults were not verified.** Unverified recall: the engine class defaults are MaxAcceleration 2048 cm/s², BrakingDecelerationWalking 2048 cm/s², GroundFriction 8 and RotationRate yaw 360 °/s. The UE5 C++ Third Person template overrides them to MaxWalkSpeed 500, RotationRate yaw 500 °/s, JumpZVelocity 700, AirControl 0.35, MinAnalogWalkSpeed 20, BrakingDecelerationWalking 2000 and BrakingDecelerationFalling 1500. Check against `CharacterMovementComponent.cpp` and the template's `*Character.cpp` in the engine source; GitHub access needs an Epic-linked account.
- **Default blend and cross-fade times were not verified.** Unverified recall: the Unreal state-machine transition default blend is 0.2 s, and game locomotion cross-fades are commonly about 0.1-0.3 s. Check against the Unreal "Transition Rules" docs.
- **Turn rates, turn-in-place thresholds (Lyra), acceleration-to-top-speed times and start/stop durations:** no published numbers found.
- **Uncharted, The Last of Us, Gears and Lyra movement speeds and aim-walk speeds:** no official or documented figures found. None were searched in depth, since GDC talks rarely publish them as text.

## How much playback-rate scaling is tolerated before a cycle looks wrong

### Takeaway
The only practitioner figure found is that the industry standard limits play-rate or stride-warp changes to about 15-20% up or down, past which quality drops sharply and foot sliding is often the better trade. It comes from an Epic tech-blog post, verified only from a search snippet because the page returned 403.

### Cited Findings
- "The industry standard of playrate/stride warp adjustments is of 15-20% max increase/decrease." Values beyond that "result in significant visual quality drops", and it's "often better to allow foot sliding". [snippet; page 403] — [Epic tech blog: Adapting Lyra animation to your UE5 game](https://www.unrealengine.com/tech-blog/adapting-lyra-animation-to-your-ue5-game)
- Lyra combines play-rate adjustment (distance matching) with stride warping because play rate alone can't cover some transitions, such as entering jog [snippet]. — same [Epic tech blog](https://www.unrealengine.com/tech-blog/adapting-lyra-animation-to-your-ue5-game); see also [Pose Warping docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine)
- Lyra clamps play rate. The default clamp values were not found [page]. — [Unreal forum thread](https://forums.unrealengine.com/t/custom-animation-doesnt-work-for-stride-warping-but-retargeted-lyra-anims-work-fine/1593986)

### Inferences
- **Derived:** A ±15-20% band means a clip recorded at speed v covers about 0.8v-1.2v. To stay inside it across walk 1.3 → run 3.5 → sprint 7 m/s, the clips must be blended by speed, as a blendspace or a shared-cycle blend does. A single clip cannot be stretched. For example, a 1.3 m/s walk covers only ~1.05-1.55 m/s, and a 3.5 m/s jog covers ~2.8-4.2 m/s, so the 1.55-2.8 m/s gap needs the walk-jog blend itself.
- **Inference from biomechanics plus the 15-20% figure:** play-rate scaling changes cadence while keeping stride length. Real people mostly lengthen their stride as they speed up, below ~7 m/s (Dorn 2012). So stride warping, or blending between clips, is more faithful than play rate for speed changes within the running range.

### Gaps
- No peer-reviewed perceptual study was found that measures human detection thresholds for time-scaled gait cycles. Unverified recall: perceptual animation research, such as work by McDonnell, O'Sullivan and others at Trinity College Dublin, has studied sensitivity to timing changes. Search "perception of time-warped human motion" to verify.
- Lyra's actual Play Rate Clamp defaults (believed to be set per node in ABP_ItemAnimLayersBase / the locomotion layers) are unverified. Open the Lyra project to read them.
