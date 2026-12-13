# Motion sources

Where the animation in `Content/Animations` comes from, and what each source allows.
`Art/mocap_clips.py -- clips` rebuilds the game's clips from these, through `Art/retarget_clip.py`.

## Mesh2Motion: `mesh2motion/` (used in the game)

- From the human animations of https://github.com/mesh2motion/mesh2motion-app (`static/assets/human/animations`).
- **Licence: CC0 1.0.** Public domain: free for any use, including commercial games. No credit is required.
  The licence file is saved alongside, in `mesh2motion/LICENSE-CC0.MD`.
- **Used:**

  | Game clip | Source file |
  |---|---|
  | idle | idle-subtle |
  | walk | walk |
  | run | jog |
  | sprint | sprint |
  | walk_back | walk-backwards |
  | jump | jump-running |

  The other downloaded files (ledge-hang, climbing, swimming, rope swing, rifle and pistol poses, hits, deaths) are
  ready for motions that don't use clips yet.
- **Not used:** jump-air and freefall, which throw an arm overhead.

## Quaternius Universal Animation Library 1 and 2: `quaternius/` (downloaded, not used in the game yet)

- `universal_animation_librarystandard.zip` (45 animations) and `universal_animation_library_2standard.zip` (parkour,
  combat, ninja jump, climb-up, slide...), from https://opengameart.org/content/universal-animation-library and
  https://opengameart.org/content/universal-animation-library-2. Each GLB carries its mannequin and every animation.
- **Licence: CC0 1.0** (the License.txt in each zip). Free for any use; no credit required.
- Its jog is practically the same animation as Mesh2Motion's (side by side in `Art/shots/compare/choose`): Mesh2Motion
  takes some of its human animations from here.

## CMU Graphics Lab Motion Capture Database: `cmu/` (used in the game)

- Real motion capture (a 12-camera Vicon system), as BVH from https://github.com/una-dinosauria/cmu-mocap (Bruce
  Hahne's conversion). Takes: 09_01, 16_35, 16_55 (runs), 16_01 and 13_11 (jumps), at 120 frames a second.
- **Used:** 49_05, a running leap: the jump on the run (`run_jump`, its arms from the sprint: `leap_poses`, `leap_arms` in `Art/build_roblox_body.py`).
- **Licence:** "This data is free for use in research and commercial projects worldwide" (`cmu/READMEFIRST.txt`).
  No credit is required; CMU asks for a citation only if results are published.

## 100STYLE: `100STYLE/` (downloaded, not used in the game yet)

- The "Neutral" style takes of https://ianxmason.github.io/100style. These are real motion capture: walking and running
  forwards, backwards and sideways, plus idle and transitions, as BVH at 60 fps.
- **Licence: CC BY 4.0.** Free for commercial use **with credit**. If any of it ships, the game's credits must say:
  "The 100STYLE Dataset - Ian Mason".
- **Why its runs aren't used:** it was captured in a small studio, so it is slow. The fastest run is about 1.9 m/s, against
  the game's 5.6 m/s run and 7.8 m/s sprint. Measure takes with `mocap_clips.py -- measure`.
- At 31 MB it may not belong in the repository. Decide before committing it.
