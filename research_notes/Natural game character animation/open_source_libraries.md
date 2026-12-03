# Open-source character-animation runtimes and IK libraries for a C# (.NET 8) + raylib engine

Context: Relic Engine is C# on .NET 8 and uses raylib, which does CPU skinning from model-space bone matrices. "Usable" here means one of three things: a .NET 8 package, a clean port of permissively licensed code, or a P/Invoke wrapper. Research date: December 2026. NuGet dates below come from nuget.org (m/d/yyyy there) and are written out here as day, month, year.

## 1. ozz-animation (C++, MIT): features, gltf2ozz, ports (OzzAnimation.NET, ozz-animation-rs), P/Invoke, maturity

### Takeaway
ozz-animation is a mature, MIT-licensed, engine-agnostic C++17 runtime. It covers sampling, local-to-model, N-way, partial and additive blending, two-bone and aim IK, user tracks, root motion and compression. A pure-managed MIT port, OzzAnimation.NET, now exists and claims byte-compatible archives and near-C++ speed. However, it targets **net10.0 only** (Relic Engine is on .NET 8), has had a single release, and still needs the C++ `gltf2ozz` tool offline. The Rust port is MPL-2.0, which is weak copyleft.

### Cited Findings
- **ozz-animation core**
  - It is an "open source c++ 3d skeletal animation library and toolset", licensed MIT. The repo shows about 3.2k stars, 380 forks and 1,648 commits, with CI badges for Linux, macOS, Windows and WebAssembly. Tests use GoogleTest, and the runtime requires C++17. — [GitHub guillaumeblanc/ozz-animation](https://github.com/guillaumeblanc/ozz-animation)
  - The repo page does not mention a C API, and the Releases section is empty on GitHub. — [GitHub guillaumeblanc/ozz-animation](https://github.com/guillaumeblanc/ozz-animation)
- **Runtime features** (the version that introduced each is in brackets) — [ozz features page](https://guillaumeblanc.github.io/ozz-animation/documentation/features)
  - Sampling in local space (0.1.0); local-to-model conversion (0.1.0).
  - N-way blending of local-space poses (0.2.0); partial animation with joint masks (0.3.0); additive animation (0.8.0).
  - Matrix-palette skinning (0.7.0).
  - Two-bone IK (0.11.0) and aim IK (0.12.0).
  - User channels: float, float3 and quaternion tracks (0.10.0).
  - Motion extraction, i.e. root motion (0.16.0).
  - Faster backward sampling and random seek (0.15.0); serialization with endianness support.
- **Offline features** — [ozz features page](https://guillaumeblanc.github.io/ozz-animation/documentation/features)
  - Keyframe optimization (0.1.0) and hierarchical keyframe optimization (0.8.0).
  - Keyframe compression (0.6.0) and per-joint compression settings (0.11.0); multi-take import (0.9.0).
  - FBX pipeline (0.4.0) and glTF import (0.13.0).
  - Planned items: retargeting, gradient-band interpolation and dual-quaternion skinning are listed as "to be planned".
- **OzzAnimation.NET**
  - Package facts: version 0.17.0, MIT (its LICENSE also carries ozz's MIT notice), owner "quabug", repo [ParadiseEngine/OzzAnimation.NET](https://github.com/ParadiseEngine/OzzAnimation.NET). Its only target is **net10.0**, with no dependencies. It has **one version**, 0.17.0, published 5 Sep 2026, and 188 downloads in total. — [NuGet OzzAnimation.NET](https://www.nuget.org/packages/OzzAnimation.NET)
  - Ported:
    - Sampling (`SamplingContext.Sample`), and `BlendingJob` with weighted, per-joint, additive and subtractive layers.
    - `IKTwoBoneJob` and `IKAimJob`.
    - `LocalToModel.Compute` with from/to/from_excluded.
    - Float through quaternion tracks, `TrackTriggering` and `MotionBlending`.
    - Keyframe compression and the archive formats (skeleton v2, animation v7, tracks v1).

    — [NuGet OzzAnimation.NET](https://www.nuget.org/packages/OzzAnimation.NET)
  - Not ported: the glTF importer and the FBX toolchain. The README says to build archives with C++ `gltf2ozz` and states, "A file written by `gltf2ozz` loads here." Big-endian archives are refused. — [NuGet OzzAnimation.NET](https://www.nuget.org/packages/OzzAnimation.NET)
  - Self-reported benchmarks (Apple M3 Max, .NET 10, 64 joints):
    - Playback 1.128 µs against 1.197 µs for C++ ozz 0.17, and scrubbing 3.607 µs against 3.201 µs. Both allocate 0 B per frame.
    - Two-layer blend 175 ns, or 397 ns with an additive layer; local-to-model 435 ns; IKTwoBoneJob 155 ns; IKAimJob 92 ns.
    - Test claim: "93 tests cover 99.7% of the library's lines". The embedded C++-built archives round-trip byte for byte.

    — [NuGet OzzAnimation.NET](https://www.nuget.org/packages/OzzAnimation.NET)
  - Another C# ozz-related package, Paradise.Animation, appeared in search results (title only, not researched). — [NuGet Paradise.Animation](https://www.nuget.org/packages/Paradise.Animation/)
- **ozz-animation-rs**
  - Licence **MPL-2.0**. It is a Rust rewrite rather than a wrapper, made for cross-platform determinism in lock-step networking. The author tried fixed-point first and moved to f32.
  - It supports "almost all runtime features supported by C++ version ozz": sampling, partial and additive blending, two-bone and aim IK, local-to-model, user channels, root motion and skinning. Offline tooling is not supported.
  - Version mapping: 0.12.x matches ozz 0.17.x. The repo has 52 stars and 301 commits; CI covers Windows, Ubuntu and macOS plus x64 and Arm64; it needs nightly Rust; no C FFI is mentioned.

  — [GitHub SlimeYummy/ozz-animation-rs](https://github.com/SlimeYummy/ozz-animation-rs)
- Other wrappers turned up in search results (titles only, not researched): a Beef-language wrapper ([jazzbre/ozz-animation-beef](https://github.com/jazzbre/ozz-animation-beef)) and an older Rust port ([FenQiDian/ozz-animation-rust](https://github.com/FenQiDian/ozz-animation-rust)). — [search results](https://github.com/jazzbre/ozz-animation-beef)

### Inferences
- **Using OzzAnimation.NET from .NET 8:** a net10.0-only package cannot be referenced from a net8.0 project. The options are to retarget Relic Engine to .NET 10, vendor the MIT source and back-port it (it may use .NET 9/10 APIs, unverified), or treat it as reference code.
- **Fit with raylib:** ozz's `LocalToModel` output is model-space matrices, exactly what raylib's CPU skinning consumes. Either way, integration is mostly about feeding `Matrix4x4[]` into the model's bone matrices.
- **Maturity:** OzzAnimation.NET is young, with one release, one owner and low downloads. Its strong test and byte-compatibility claims make it a good reference even if it isn't adopted as a dependency.
- **P/Invoke:** ozz exposes no C API, so wrapping the C++ library means writing a thin `extern "C"` shim DLL per platform. That is more work than the managed port, and it adds a native build step.
- **Rust port:** MPL-2.0 is file-level copyleft, which is fine to link but adds obligations for modified files. Port from the MIT C++ original or the MIT C# port instead.

### Gaps
- Last-commit dates for ozz-animation, ozz-animation-rs and OzzAnimation.NET did not render on GitHub. The latest C++ ozz version is inferred as 0.17 only from the two ports' compatibility tables.
- Not checked: whether OzzAnimation.NET's source compiles under net8.0, and its GitHub stars and issues.
- The exact `gltf2ozz` command-line and JSON-config options were not fetched.
- Paradise.Animation was not investigated.

## 2. ACL (Animation Compression Library): what it is and whether it matters for a small game

### Takeaway
ACL is a mature, MIT, header-only C++11 compression library. Its stated priorities are accuracy first, then fast decompression, then memory. It is now bundled with Unreal. For a small single-player story game it is unlikely to matter. ozz's built-in keyframe reduction (or plain uniform sampling) is enough unless clip memory becomes a measured problem.

### Cited Findings
- ACL is MIT, a "100% header-based" C++ library that requires C++11 or later. The repo has about 1.6k stars and 129 forks, and a Conan package exists. — [GitHub nfrechette/acl](https://github.com/nfrechette/acl)
- Stated priorities, in order: minimize compression artifacts, then fast decompression, then small memory footprint. Decompression speed is never traded for memory, and accuracy is not compromised. — [GitHub nfrechette/acl](https://github.com/nfrechette/acl)
- An Unreal Engine plugin exists and is bundled with engine releases. The README links separate performance reports (CMU, Paragon, a fight scene, decompression benchmarks). — [GitHub nfrechette/acl](https://github.com/nfrechette/acl)
- The README describes animation compression as "a fundamental aspect of modern video game engines", motivated by runtime memory pressure and disk and network size. It does not mention small games. — [GitHub nfrechette/acl](https://github.com/nfrechette/acl)
- ozz already ships keyframe optimization and compression with per-joint error settings. — [ozz features page](https://guillaumeblanc.github.io/ozz-animation/documentation/features)
- Prowl.Motion advertises "uniformly sampled and compressed clips". — [NuGet Prowl.Motion](https://www.nuget.org/packages/Prowl.Motion)

### Inferences
- A story game with a few dozen mocap clips and a handful of characters will hold its clip data in a few MB even uncompressed. ACL's benefit (smaller memory and disk at high accuracy) would be marginal there.
- ACL has no C# port, so adopting it would mean native interop or a port of a large templated codebase. The cost-to-benefit ratio is poor at this scale.
- ACL's error metric (measured on virtual vertices in object space, not per-joint angles) is worth borrowing as a quality check, if any compression is added.

### Gaps
- No compression ratios or decompression timings were fetched. They are only in the linked performance pages.
- The Unreal version that started bundling ACL was not verified. The page summary gave "UE 5.13", which is not a real Unreal version, so it was treated as a summariser error.
- No .NET port or C binding of ACL was found, but none was searched for specifically.

## 3. C# options: Prowl.Motion, OpenBone, other .NET animation/IK libraries (2024-2026)

### Takeaway
**Prowl.Motion** (MIT, net8.0+) is the most complete standalone C# runtime found. It covers sampling, compressed clips, additive and masked layers, state machines with **inertialized transitions**, two-bone/chain/multi-effector IK, look-at, **foot grounding and foot lock**, stride warping and humanoid retargeting. Its costs are a math-library dependency, churn from a pre-1.0 parent engine, and no glTF import or joint limits on its feature list. **OpenBone is a 2D skeletal format runtime**, like Spine, and is not relevant. OzzAnimation.NET (section 1) is the other strong candidate.

### Cited Findings
- **Prowl.Motion: package facts**
  - Prowl.Motion 4.0.0 (27 Nov 2026) is MIT, by owners Wulferis and ProwlEngine. It targets **net8.0**, net9.0, net10.0 and net11.0, and depends on **Prowl.Vector (≥ 4.0.0)**. — [NuGet Prowl.Motion](https://www.nuget.org/packages/Prowl.Motion)
  - Downloads: 3.1K in total. Recent versions shipped very fast: 3.6.2 on 30 Sep 2026, 3.8.x through 3.9.3 between 17 and 23 Oct 2026, and 4.0.0 on 27 Nov 2026. — [NuGet Prowl.Motion](https://www.nuget.org/packages/Prowl.Motion)
  - It describes itself as "Pure C#, no engine dependency and no reflection". — [search result citing NuGet Prowl.Motion 3.8.7](https://www.nuget.org/packages/Prowl.Motion)
- **Prowl.Motion: feature list** — [NuGet Prowl.Motion](https://www.nuget.org/packages/Prowl.Motion)
  - **Clips:** uniformly sampled and compressed clips, additive clips, root motion tracks, sync tracks, events, scalar channels, and playback on other rigs via skeleton mapping.
  - **Graphs:**
    - Nodes: 1D, 2D, velocity and weighted blends, selectors, random selector, sequence, speed scale.
    - State machines with timed, synchronized or frozen transitions, **inertialized transitions** and pose snapshots.
    - Override, additive and masked layers, plus springs, curves, sub-graphs and custom nodes.
  - **IK and warping:**
    - **Two-bone IK, chain IK, a multi-effector IK rig, look-at, foot grounding and foot lock.**
    - Aim and copy constraints, twist distribution, spring bones.
    - Orientation and target warping of root motion, target matching, stride warping, root-motion filtering.
  - **Humanoid:** automatic bone mapping, a 95-muscle pose, retargeting, mirroring, muscle-space blending and masking.
  - **Runtime:** "no allocations after warm-up", shared immutable skeletons and clips, and a binary format.
  - Not listed: FABRIK or CCD by name, full-body IK by name, joint limits, glTF import.
- **Prowl.Motion: parent repo**
  - Prowl.Motion lives in `Anthology/Motion` of [ProwlEngine/Prowl](https://github.com/ProwlEngine/Prowl), which is MIT with about 1.3k stars, 159 forks and 10,763 commits.
  - The engine is Vulkan-based (Prowl.Graphite). It is "currently in **1.0 Preview 5**", with breaking changes expected, and has runtime and editor test projects.

  — [GitHub ProwlEngine/Prowl](https://github.com/ProwlEngine/Prowl)
- **OpenBone.Runtime**
  - Version 0.4.15 (1 Dec 2026), MIT, targeting net8.0 and netstandard2.1. It is "a native C# runtime for OpenBone, an open-source **2D** skeletal animation format": skins, attachments, mixing, IK, transform, path and physics constraints, and a draw list.
  - Repo: [UXCentury/open-bone](https://github.com/UXCentury/open-bone). It released 0.3.0 through 0.4.15 between 11 Nov and 1 Dec 2026, about 17 versions in three weeks.

  — [NuGet OpenBone.Runtime](https://www.nuget.org/packages/OpenBone.Runtime)
- **OzzAnimation.NET:** MIT, net10.0, two-bone and aim IK, blending and additive layers (see section 1). — [NuGet OzzAnimation.NET](https://www.nuget.org/packages/OzzAnimation.NET)

### Inferences
- Prowl.Motion is the only library found that bundles locomotion-quality features in C#: inertialized transitions, foot lock, stride warping and multi-effector IK. It targets net8.0 directly.
- Prowl.Motion's main integration costs:
  - Converting Prowl.Vector types to `System.Numerics` / raylib at the boundary, or adopting Prowl.Vector.
  - Writing a glTF to Prowl-binary importer, since raylib already loads glTF and the joint data would need mapping.
  - API churn: four minor or major versions in about two months.
- A practical option is to **vendor selected source files** (inertialization, foot lock, two-bone IK, look-at) under MIT with attribution, rather than taking the whole graph system. A story game needs a small subset.
- OpenBone should be excluded: it is 2D only.

### Gaps
- Not inspected: Prowl.Motion's actual source, including how "chain IK" works (FABRIK, CCD or other), whether joint limits exist in code, test coverage, and API shape. Only the NuGet description was read.
- No other actively maintained standalone .NET 3D animation or IK libraries (2024-2026) were searched for beyond these. Examples would be MonoGame/Stride community IK code or BEPU-adjacent projects. This was not researched within budget, so it is not a confirmed absence.
- GitHub stars and last-commit dates were not obtained for the OzzAnimation.NET repo or the Prowl.Motion subfolder.

## 4. IK algorithms and reference implementations (two-bone with pole, FABRIK, CCD, Jacobian/DLS, full-body, foot placement, swing-twist joint limits)

### Takeaway
The best directly portable references are Daniel Holden's small MIT C/C++ raylib demos:
- **GenoView-InverseKinematics:** two-joint IK, toe and heel handling, foot locking with cubic inertialization, contact labelling.
- **Joint-Limits:** data-fitted box, ellipse and k-DOP limits on swing/twist-style rotation vectors, with tanh softening.

Both are raylib-based, the same graphics stack as Relic Engine. ozz, OzzAnimation.NET and Prowl.Motion supply production two-bone and aim solvers. TheComet/ik (MIT, C89) has FABRIK and 1- and 2-bone solvers but no constraints yet. Unity Animation Rigging is under Unity's own licence and should not be ported.

### Cited Findings
- **Holden, "Inverse Kinematics and Foot Locking" (30 Jul 2026)** — [theorangeduck.com](https://theorangeduck.com/page/inverse-kinematics-foot-locking)
  - Two-bone analytic IK uses the cosine rule, with the target **softly clamped to a max extension**. It uses a knee "side vector" for a stable rotation axis instead of a pole vector, and presents pole vectors as the rigging-style alternative.
  - The heel target is derived from the toe target, and heel and toe are oriented toward their targets. Targets are clamped to ground height (flat plane assumed; raycasting suggested for terrain).
  - Foot locking is a per-toe state with **cubic inertialization** blending into and out of the lock. Contacts are labelled by toe-velocity and height thresholds plus a majority-vote filter.
  - An offline PBD-style lock pass is also described.
  - Key points: "Foot sliding is about velocity", "The toe is what needs locking", and IK should be "a modification, not a replacement" of the pose.
- **GenoView-InverseKinematics:** code is **MIT**, written in C (`genoview.c`) as "a really basic example raylib application", with 64 stars. Its data comes from LaFAN, ZeroEGGS, Motorica, 100STYLE and InterAct retargeted datasets; the data licences are not stated on the page. — [GitHub orangeduck/GenoView-InverseKinematics](https://github.com/orangeduck/GenoView-InverseKinematics)
- **Holden, "Joint Limits" (6 Nov 2021)** — [theorangeduck.com](https://theorangeduck.com/page/joint-limits)
  - Limits are projection functions that map a rotation to the nearest valid rotation.
  - Shapes: axis-aligned and SVD-oriented **box** limits; **elliptical** limits, with a Newton-style projection since there is no closed form; and **k-DOP** limits (rhombicuboctahedron axes).
  - The limits are fitted from mocap in scaled angle-axis space, relative to a reference pose, with `tanh` softening.
  - **Swing-twist decomposition** is discussed: twist is about 1D and swing about 2D. The article does not cover dedicated 1D and 2D (cone) limits.
  - Applications: IK, look-at (spine exhausted before head), FABRIK, Verlet ragdolls. Known issue: projections can "switch sides" for rotations more than 180° from the reference.
- **Joint-Limits code:** **MIT**, C/C++ (`jointlimits.cpp`), uses raylib and raygui, 85 stars, 11 commits. — [GitHub orangeduck/Joint-Limits](https://github.com/orangeduck/Joint-Limits)
- **Other Holden articles relevant to IK and rotations:** "Simple Two Joint IK" (18 Jan 2017), "Joint Error Propagation" (17 Aug 2025), "Exponential Map, Angle Axis, and Angular Velocity" (10 Jul 2021), "Quaternion Weighted Average" (31 Dec 2023), "Cubic Interpolation of Quaternions" (25 Apr 2023). — [theorangeduck.com article index](https://theorangeduck.com/page/all)
- **TheComet/ik:** **MIT**, C89 with no dependencies. It has a FABRIK solver and specialised 1-bone and 2-bone solvers. CCD is not mentioned. **Joint constraints** and a mass/spring/damper solver are listed as work in progress. Python-bindings tag; 551 stars; no deprecation notice. — [GitHub TheComet/ik](https://github.com/TheComet/ik)
- **Production solvers in the runtimes above:**
  - ozz: two-bone IK (0.11.0) and aim IK (0.12.0). — [ozz features](https://guillaumeblanc.github.io/ozz-animation/documentation/features)
  - OzzAnimation.NET ports `IKTwoBoneJob` (155 ns) and `IKAimJob` (92 ns). — [NuGet OzzAnimation.NET](https://www.nuget.org/packages/OzzAnimation.NET)
  - ozz-animation-rs has two-bone and aim (look-at) IK. — [GitHub ozz-animation-rs](https://github.com/SlimeYummy/ozz-animation-rs)
  - Prowl.Motion has two-bone, chain and multi-effector IK, look-at, foot grounding, foot lock and twist distribution. — [NuGet Prowl.Motion](https://www.nuget.org/packages/Prowl.Motion)
- **Unity Companion License:**
  - It ties use to authoring and distributing content under a valid Unity engine licence. It states that "in no event may the Work be used ... to develop a competing product or service." — [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license)
  - Unity packages such as Timeline have used this licence. — [Unity manual 2020.2 legal](https://docs.unity3d.com/2020.2/Documentation/Manual/cus-legal.html)

### Inferences
- **For raylib + C#:** Holden's code ports almost line for line. It is plain C structs and math on raylib, so `vec3`/`quat` map to `System.Numerics`. The foot-lock and inertialization pieces are exactly what a story game needs for grounded walking.
- **Joint limits:** Holden's data-fitted approach suits mocap characters, since limits come from the clips themselves. For a few hand-tuned joints (neck, shoulders), a simpler swing-twist split with a cone or ellipse on swing and a min/max on twist is cheaper. That is an inference; no cited reference implementation was fetched.
- **Unity Animation Rigging:** treat it as **not portable**. The Companion License restricts use to Unity-engine content and forbids competing products, and its source licence could not be confirmed as permissive.
- **TheComet/ik:** usable as a FABRIK reference (MIT), but it lacks constraints, so pair it with Holden's joint-limit projections.

### Gaps
- **Not researched within budget** (no claims made): reference code for **CCD**, **Jacobian transpose / pseudo-inverse / damped least squares**, and **full-body IK** (FinalIK-style). No open-source reference was fetched for these, and FinalIK's licence was not checked.
- The content of "Simple Two Joint IK" was not fetched (title and date only).
- Unity Animation Rigging's own LICENSE.md was not found. Only the general Companion License text and its use by other Unity packages are cited.
- TheComet/ik's last-activity date and binding status were not visible.
- Licences of the GenoView datasets were not checked. They matter only if that data is shipped; the code itself is MIT.

## 5. Motion matching and inertialization reference code (orangeduck/Motion-Matching, LaFAN licence, other implementations)

### Takeaway
Holden's **Motion-Matching** repo is **MIT code** on **raylib and raygui**, so it fits Relic Engine's stack. Its bundled Ubisoft La Forge data is **CC BY-NC-ND 4.0** (non-commercial, no derivatives): use it only for prototyping, never ship it. Inertialization techniques (cubic inertializer, dead blending, springs) are documented with code on theorangeduck.com, and Prowl.Motion has inertialized transitions in C#. The other open-source motion-matching projects are Unity-bound C#, mostly MIT.

### Cited Findings
- **orangeduck/Motion-Matching:** code "licensed under MIT", mainly C/C++ with Python training scripts, and the demo "uses raylib and raygui" (Emscripten for web). It has 948 stars and 30 commits, includes `spring.h`, and covers Learned Motion Matching. — [GitHub orangeduck/Motion-Matching](https://github.com/orangeduck/Motion-Matching)
- **Dataset licence:** the bundled Ubisoft La Forge animation dataset is "licensed under Creative Commons Attribution-NonCommercial-NoDerivatives 4.0 International Public License". — [GitHub orangeduck/Motion-Matching](https://github.com/orangeduck/Motion-Matching)
- **Inertialization and spring articles on theorangeduck.com:**
  - "Spring-It-On: The Game Developer's Spring-Roll-Call" (4 Mar 2021); "Perfect Tracking with Springs" (25 Jan 2023).
  - "Inertialization Transition Cost" (2 Jun 2022); "Dead Blending" (25 Feb 2023); "Dead Blending Node in Unreal Engine" (13 Aug 2023); "Inertial Easing" (22 Mar 2026).
  - "Learned Motion Matching" (1 Aug 2020); "Code vs Data Driven Displacement" (23 Sep 2021); "Fitting Code Driven Displacement Revisited" (15 Feb 2026).
  - "Animation Blend Spaces without Triangulation" (19 Feb 2024); "Propagating Velocities through Animation Systems" (1 Jun 2023).

  — [theorangeduck.com article index](https://theorangeduck.com/page/all)
- A microblog post describes a cubic inertializer and a combined weighting tied to the transition-cost article. "Inertial Easing" includes code for a scaled smoothstep and a solver for its parameters. — [theorangeduck microblog](https://theorangeduck.com/page/microblog); [Inertial Easing](https://theorangeduck.com/page/inertial-easing)
- The 2026 IK article applies **cubic inertialization** to foot-lock transitions. — [Inverse Kinematics and Foot Locking](https://theorangeduck.com/page/inverse-kinematics-foot-locking)
- **JLPM22/MotionMatching:**
  - MIT, a Unity 6+ package (URP samples), "work-in-progress", with toggles for **inertialization** and **foot locking** in its controller.
  - Its citation is "Environment-aware Motion Matching" (Ponton et al., SIGGRAPH Asia 2025, DOI 10.1145/3763334).

  — [JLPM22/MotionMatching README](https://raw.githubusercontent.com/JLPM22/MotionMatching/main/README.md); docs at [jlpm22.github.io/motionmatching-docs](https://jlpm22.github.io/motionmatching-docs)
- **Other Unity motion-matching projects** (from search snippets; licences not verified by opening each repo):
  - [unitycoder/MotionMatchingUnity](https://github.com/unitycoder/MotionMatchingUnity) and [mcsantiago/Unity_MotionMatching](https://github.com/mcsantiago/Unity_MotionMatching): MIT per snippet.
  - Kinema ([nekuzaky/kinema](https://awesome.ecosyste.ms/projects/github.com%2Fnekuzaky%2Fkinema)): MIT, Unity 6000.3+, Burst search.
  - MxM, the formerly paid "Motion Matching for Unity" asset, made free by its author ([docs](https://motion-matching-for-unity.readthedocs.io/en/latest/)): licence unconfirmed.
  - [learnMoreCode/MotionMatching](https://github.com/learnMoreCode/MotionMatching): a thesis project, licence unconfirmed.
- **C# runtime with inertialization:** Prowl.Motion lists "inertialized transitions" and pose snapshots in its state machines. — [NuGet Prowl.Motion](https://www.nuget.org/packages/Prowl.Motion)
- An Unreal motion-matching project and a simple procedural MM repo also appeared in search results ([Spr-Aachen/Unreal-MotionMatchingSystem](https://github.com/Spr-Aachen/Unreal-MotionMatchingSystem), [tomcatmew/procedural_and_simple_mm](https://www.github.com/tomcatmew/procedural_and_simple_mm)). Not researched. — search results

### Inferences
- The fastest route to inertialized transitions in Relic Engine is to port Holden's `spring.h` and cubic inertializer, a few hundred lines of math with no dependencies. Prowl.Motion's implementation is the C# alternative.
- Holden's Motion-Matching demo is the closest architectural match to Relic Engine, since it is raylib-based and so has the same skinning path. Its database build, feature normalisation and search code can be ported under MIT. The LaFAN data must be replaced with licensed or own mocap before shipping, because NC-ND forbids commercial use and derivatives such as retargeted clips.
- The Unity projects are useful as design references (feature sets, trajectory handling), but they depend on Unity APIs (Burst, Jobs, PlayableGraph). Porting them means rewriting, not translating.
- Per project rules this is a story game, so full motion matching may be more than is needed. Inertialization plus foot locking gives most of the visible quality gain at a fraction of the cost.

### Gaps
- The Motion-Matching repo page did not confirm whether its code includes inertialization, foot IK or look-at. Those are attributed only to the articles. Its last-commit date was not visible.
- The article bodies for "Learned Motion Matching", "Dead Blending" and "Inertialization Transition Cost" were not fetched (titles and dates only).
- The LaFAN1 dataset's own repo and licence page were not fetched directly. The CC BY-NC-ND 4.0 statement comes from the Motion-Matching README.
- Licences of the non-JLPM22 Unity motion-matching repos are from search snippets only.
