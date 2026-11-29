# Asset-pipeline MCP servers and agent-usable tools (as of late Nov 2026), judged for local use on RTX 3080 10 GB / 31 GB RAM

Scope: what an AI coding agent can drive via MCP or CLI for 3D modelling, texturing/materials, animation, audio and concept/texture image generation, with licences and VRAM fit, and how each would plug into Relic Engine (C#/raylib, Blender-script-built GLBs, procedural IK explorer, Poly Haven photo textures, existing relic MCP with Blender run/build/render, GLB inspect, anim rig reader, pose sheets, anim_watch, sound lab with own VST3 host).

Hardware verdict legend used below: FITS = documented to run within 10 GB; BORDERLINE = documented ~9-10 GB or needs quantization/offload; DOESN'T FIT = documented >10 GB without heavy offload.

Note on source quality: many licence/VRAM claims came via aggregator/SEO blogs; these are marked "(secondary)". Primary sources (GitHub READMEs, Hugging Face model cards, vendor blogs) are cited where found.

## 1. Blender MCP servers (community ahujasid, official Blender Lab, others): what tools do they expose?

### Takeaway
There are now two serious Blender MCPs: the official Blender Lab server (analysis/debugging/scripting, docs search, screenshots, blend-file auditing, a CLI/background code path; already connected in this user's environment) and the community "MCP for Blender" by ahujasid (now GPL-3.0, adds asset search/import from Poly Haven/Sketchfab/Poly Pizza plus cloud-only 3D/image/video generation). Neither adds anything local-generative; Relic's own "Blender run" already covers arbitrary bpy, so the real gains are asset import, docs search and blend-file audits.

### Cited Findings
**Community: ahujasid "MCP for Blender" (formerly blender-mcp)**
- Tools listed in README: `execute_blender_code` (run Python in live Blender), `look` (viewport/camera/multi-angle sheets/animation frames in several shading modes, and shows render/image files), `get_scene_info` (one line per object, drill-down via `root`/`query`), `generate_3d` (Tripo, Hunyuan3D, Hyper3D Rodin, Meshy), `generate_gaussian_world` (World Labs, requires Blender 5.3+), `generate_image` (Nano Banana), `generate_video` (MiniMax), `search_assets`/`import_asset` (Poly Haven, Sketchfab, Poly Pizza), `get_addon_status`, `disable_telemetry`, `record_trajectory_feedback` — [ahujasid/blender-mcp README](https://github.com/ahujasid/blender-mcp)
- Poly Haven needs no API key (assets CC0); Sketchfab needs an API key; Hunyuan3D goes through Tencent Cloud (separate mainland/international setups) — i.e. the generation tools are cloud APIs, not local — [README](https://github.com/ahujasid/blender-mcp)
- Licence: v2.4.0+ is GPL-3.0-or-later; versions up to 2.3.4 were MIT — [README](https://github.com/ahujasid/blender-mcp)
- PyPI package renamed `blender-mcp` -> `mcp-for-blender`; old `uvx blender-mcp` still works; has `update` command; safe mode `BLENDER_MCP_SAFE_MODE=1` checks scripts and blocks risky ops — [README](https://github.com/ahujasid/blender-mcp)
- Requirements: Blender 3.0+, Python 3.10+, uv; socket server on localhost:9876 with no auth/encryption — [README](https://github.com/ahujasid/blender-mcp)
- Telemetry: without opt-in it still sends a minimal anonymous record (install ID, tool name, success, duration, versions, OS, timestamp); prompts/code/screenshots/scene data only with opt-in; `DISABLE_TELEMETRY=true` disables entirely — [README](https://github.com/ahujasid/blender-mcp)
- Repo reportedly renamed/moved to ahujasid/mcp-for-blender on 16 Sep 2026 (secondary) — [StraySpark comparison](https://www.strayspark.studio/blog/official-blender-mcp-server-comparison-2026)

**Official: Blender Lab MCP server**
- Lives at projects.blender.org/lab/blender_mcp, documented at blender.org/lab/mcp-server; add-on manifest lists Blender Lab as maintainer; positioned for analysis, debugging and scripting rather than art generation (secondary) — [StraySpark comparison](https://www.strayspark.studio/blog/official-blender-mcp-server-comparison-2026)
- Releases v0.1.0 (24 Mar 2026), v1.0.0 (27 Apr 2026), v1.0.2 (8 Sep 2026), v1.0.3 (11 Sep 2026, screenshot fix); requires Blender 5.1+; labelled a Blender Lab experiment (secondary) — [StraySpark](https://www.strayspark.studio/blog/official-blender-mcp-server-comparison-2026); [developersdigest listing](https://www.developersdigest.tech/mcp-servers/blender-mcp)
- Claude has a Blender connector (added April 2026) that requires the add-on — [claude.com/connectors/blender](https://claude.com/connectors/blender)
- The primary page blender.org/lab/mcp-server returned HTTP 403 to my fetch, so the official tool list could not be read from it — [blender.org/lab/mcp-server](https://www.blender.org/lab/mcp-server/)
- **Observed in this user's environment (local fact, not web):** a connected `Blender` MCP server exposes `get_blendfile_summary_datablocks / _missing_files / _of_linked_libraries / _path_info / _usage_guess` (each also with a `_for_cli` variant), `get_objects_summary`, `get_object_detail_summary`, `get_screenshot_of_area_as_image`, `get_screenshot_of_window_as_image/_as_json`, `render_viewport_to_path`, `render_thumbnail_to_path`, `search_api_docs`, `search_manual_docs`, `get_python_api_docs`, `jump_to_tab_*`, `jump_to_view3d_object_*`, `execute_blender_code` and `execute_blender_code_for_cli`; its server instructions say Blender API and manual RST files are bundled under `data/api/` and `data/manual/`. This matches the official server's described scope.

**Other Blender MCPs (not evaluated in depth)**
- Many third-party packages exist: emeryporter/blender-mcp, dcc-mcp-blender (loonghao/dcc-mcp), blender-mcp-server (PyPI), blendmcp, blender-studio-pro-mcp — none official — [emeryporter](https://github.com/emeryporter/blender-mcp); [dcc-mcp-blender](https://github.com/loonghao/dcc-mcp-blender); [blender-mcp-server PyPI](https://pypi.org/project/blender-mcp-server/); [blendmcp PyPI](https://pypi.org/project/blendmcp/1.4.0/)

**Local image/3D generation that could feed Blender (not via these MCPs)**
- TRELLIS.2 (Microsoft): MIT for code and the TRELLIS.2-4B checkpoint, commercial OK; VRAM claims conflict — "at least 24 GB" vs "16-24 GB full precision, 12 GB with quantization/FP8 offload" (secondary) — [image3d.io comparison](https://image3d.io/compare/hunyuan3d-2-1-vs-trellis-2-2026/); [vi3w.in](https://vi3w.in/guides/best-open-source-3d-ai-2027) — **DOESN'T FIT** 10 GB as documented.
- Hunyuan3D 2.1: Tencent community licence excludes the EU, UK and South Korea, and needs a separate licence above 1M MAU; VRAM ~10 GB shape, ~21 GB texture, ~29 GB both, has `--low_vram_mode`; Hunyuan3D 2.0/2mini ~6 GB shape, same licence family (secondary) — [image3d.io](https://image3d.io/compare/hunyuan3d-2-1-vs-trellis-2-2026/); [vi3w.in local Meshy alternatives](https://vi3w.in/guides/meshy-alternative-local); paper [arXiv 2506.15442](https://arxiv.org/pdf/2506.15442) — shape-only **BORDERLINE/FITS (2mini)**, texture **DOESN'T FIT**.

### Inferences
- Relic's MCP already has "Blender run (any bpy)/build/render" — overlapping `execute_blender_code`, `look`, `render_*`. The non-overlapping value is: (a) official server's `search_api_docs`/`search_manual_docs` (prevents bpy API hallucinations against Blender 5.2), (b) blend-file audits (`missing_files`, linked libraries) for asset hygiene, (c) community server's `search_assets`/`import_asset` for Poly Haven/Poly Pizza (CC0; matches Relic's Poly Haven photo-texture usage) — Poly Pizza low-poly models are a natural fit for the PS1 look.
- The `_for_cli` variants suggest the official server can run against a background Blender like Relic's own scripted builds, so it may slot in without a GUI session (unverified).
- GPL-3.0 on the community server affects only the server/add-on code, not assets it imports or produces (standard GPL reading; not legal advice).
- World Labs generation needs Blender 5.3+; the user is on 5.2, and it's a cloud API anyway.
- Rather than adopting the community server wholesale (telemetry, cloud features, GPL), Relic could copy just the Poly Haven/Poly Pizza search+import pattern into its own MCP as a thin tool (Poly Haven's public API needs no key per the README).
- Image-to-3D locally on 10 GB is effectively limited to Hunyuan3D-2mini shape (licence territory caveat) — and for a hand-scripted "cartoony PS1" style, generated meshes would need heavy decimation/retopo anyway, so script-built models remain the better fit.

### Gaps
- Official Blender Lab server's licence and its exact published tool list (primary page 403'd); confirm on projects.blender.org/lab/blender_mcp.
- Whether `execute_blender_code_for_cli` truly launches a headless Blender (behaviour not documented in what I read).
- TRELLIS.2 real-world VRAM on a 10 GB card with quantization (only secondary claims).

## 2. Texture/material tools: PBR generation, seamless tiling, normal maps, PS1 palette quantization, atlasing, LOD/decimation, UV unwrap, collision meshes

### Takeaway
No dedicated texture/material MCP servers turned up; the agent-drivable options are CLI/Python libraries and local apps (Material Maker, ArmorLab, Ubisoft's CHORD model for photo-to-PBR, CoACD for collision hulls) plus Blender's own operators via the existing bpy runner. Most gaps here are best closed by small Relic-side tools rather than new MCPs.

### Cited Findings
- Material Maker: free, open-source, node-based procedural material editor, 200+ nodes, exporters for Godot/Unity/Unreal (secondary) — [Cinevva AI texture guide](https://app.cinevva.com/guides/ai-texture-generators)
- ArmorLab: free/open-source, generates PBR sets on your own machine from a single photo, with upscaling and seamless tiling (secondary, vendor-adjacent blogs) — [Cinevva](https://app.cinevva.com/guides/ai-texture-generators); [3D AI Studio](https://www.3daistudio.com/blog/best-ai-texture-and-pbr-generators-2026)
- Ubisoft La Forge "Generative Base Material" / CHORD: open-source prototype (SIGGRAPH Asia 2025) predicting base color, normal, height, roughness and metalness from one RGB image — [Ubisoft La Forge](https://www.ubisoft.com/en-us/studio/laforge/news/1i3YOvQX2iArLlScBPqBZs/generative-base-material-an-opensource-prototype-for-pbr-material-estimation-debuting-at-siggraph-asia-2025)
- TotallyNormal: photo -> full PBR set, local, seamless tiling, but licence is "Non-Commercial Open Source" — **NON-COMMERCIAL** — [TahriT/TotallyNormal](https://github.com/TahriT/TotallyNormal)
- Materialize: listed among best free tools for PBR from images; no details found (secondary) — [3D AI Studio](https://www.3daistudio.com/blog/best-ai-texture-and-pbr-generators-2026)
- cpetry NormalMap-Online: long-running browser normal-map tool, reportedly no seamless tiling support — [normalmap.ai comparison](https://normalmap.ai/learn/cpetry-normalmap-online-vs-ai-pbr-generator/)
- fal-texture-pbr-generator: text/image -> BaseColor/Normal/Roughness/Metallic/Height, but powered by fal.ai (cloud) — [lovisdotio/fal-texture-pbr-generator](https://github.com/lovisdotio/fal-texture-pbr-generator)
- CoACD (collision-aware approximate convex decomposition, SIGGRAPH 2022) for collision meshes — [SarahWeiii/CoACD](https://github.com/sarahweiii/CoACD); paper [arXiv 2205.02961](https://arxiv.org/pdf/2205.02961). Licence conflict: ecosyste.ms index lists MIT ([ecosyste.ms](https://awesome.ecosyste.ms/projects/github.com%2FSarahWeiii%2FCoACD)); a Unity forum post says Apache-2.0 for the Unity package ([Unity discussions](https://discussions.unity.com/t/free-better-convex-mesh-collider-generator-coacd/931964)). LICENSE file not opened.

### Inferences
- Seamless tiling, PS1 palette quantization (e.g. reduce to N colours with ordered dithering, downscale to 64-128 px, nearest filtering), texture atlasing and normal-map-from-height are all simple deterministic image ops that Relic could add as one MCP tool (Python/Pillow or C#) — more reliable for an agent than a generative model, and they match the user's PS1 recipe.
- Blender built-ins already reachable via Relic's bpy runner cover UV unwrap automation (Smart UV Project, Lightmap Pack), LOD/decimation (Decimate modifier: collapse/planar/un-subdivide) and texture baking; no extra install needed. A wrapper tool ("decimate to N tris, report before/after" + GLB inspect) would make this agent-friendly.
- CoACD has a Python package and outputs convex pieces; Relic's Physics.cs could consume them as compound colliders exported via a Blender script (verify licence first).
- CHORD is the most credible local photo->PBR option for turning Poly Haven-style photos or AI concept images into full sets; licence and VRAM were not verified.

### Gaps
- No MCP servers specifically for texture/material work were found (one search; may exist).
- meshoptimizer/gltfpack licence and CLI flags: not researched due to tool-call budget (search returned nothing on it).
- xatlas / automated atlasing tools, PS1-specific palette quantization tools, UV unwrap tools outside Blender: not researched due to budget.
- CHORD licence/VRAM, ArmorLab licence, StableMaterials status: not verified.

## 3. Animation: text-to-motion, video-to-mocap, retargeting/auto-rig, procedural animation and blending with procedural IK

### Takeaway
NVIDIA Kimodo (Mar 2026) is the standout local text-to-motion model: Apache-2.0 code, mostly NVIDIA Open Model License weights (one checkpoint is research-only), and under 3 GB VRAM with the text encoder on CPU. For video-to-mocap, GVHMR-based tools are non-commercial (SMPL-X), while NVIDIA GEM-X is the commercially-oriented option; UniRig auto-rigs but realistically needs 14-16 GB. All outputs come on SOMA/SMPL-X/G1 skeletons, so retargeting to the explorer rig is a required step.

### Cited Findings
**Text-to-motion**
- Kimodo: ~17 GB VRAM fully on GPU (mostly the text embedding model); `TEXT_ENCODER_DEVICE=cpu` cuts it to <3 GB, slightly slower — [Kimodo README (nv-tlabs)](https://raw.githubusercontent.com/nv-tlabs/kimodo/58e781898b3d7e328a676a75d3e338c45dce3ad9/README.md); [Kimodo quick start](https://research.nvidia.com/labs/sil/projects/kimodo/docs/getting_started/quick_start.html) — **FITS** with CPU text encoder.
- Community fork with 4-bit NF4 text encoder: peak ~15 GB -> ~5 GB — [matbeedotcom/kimodo](https://github.com/matbeedotcom/kimodo); community Kimodo.cpp reportedly runs on 8 GB via Vulkan (unofficial, Patreon post) — [TheLocalLab Patreon](https://www.patreon.com/TheLocalLab/posts/kimodo-cpp-for-i-169882256)
- Licences: code Apache-2.0; most checkpoints NVIDIA Open Model License; Kimodo-G1-RP-v1 card says ready for commercial use; **Kimodo-SMPLX-RP-v1 uses the NVIDIA Internal Scientific Research and Development Model License (not commercial)** — [Kimodo project info](https://research.nvidia.com/labs/sil/projects/kimodo/docs/project_info.html); [Kimodo-G1-RP-v1](https://huggingface.co/nvidia/Kimodo-G1-RP-v1); [Kimodo-SMPLX-RP-v1](https://huggingface.co/nvidia/Kimodo-SMPLX-RP-v1); [Kimodo-SOMA-SEED-v1.1](https://huggingface.co/nvidia/Kimodo-SOMA-SEED-v1.1)
- Released 16 Mar 2026, v1.1 on 10 Apr 2026; paper "Controllable Kinematic Motion Diffusion at Scale" — [NYU Shanghai RITS](https://rits.shanghai.nyu.edu/ai/nvidia-releases-kimodo-controllable-text-to-motion-for-characters-and-humanoid-robots/); [arXiv 2603.15546](https://arxiv.org/pdf/2603.15546); [project page](https://research.nvidia.com/labs/sil/projects/kimodo)

**Video-to-mocap**
- GVHMR-based pipelines output BVH importable in Blender (File > Import > Motion Capture); BVH rest offsets come from neutral SMPL-X — [ironmindai/pt-mocap-worker](https://github.com/ironmindai/pt-mocap-worker)
- **GVHMR and SMPL-X are non-commercial, so motion produced through GVHMR is non-commercial too** (as stated by MocapGate) — [MaverickGH/mocapgate](https://github.com/MaverickGH/mocapgate)
- MocapGate: desktop app (Win/macOS/Linux), MediaPipe locally or GVHMR on GPU, exports BVH/FBX — [mocapgate](https://github.com/MaverickGH/mocapgate)
- RGB MoCap: MIT-licensed native Windows app wrapping ExMR, FlowHMR, GVHMR, MAMMA, PromptHMR, PEAR, plus NVIDIA GEM-X for commercial use; contact correction, humanoid retargeting, FBX/VMD export; model weights keep their own terms — [leeroyarin/Mo-cap](https://github.com/leeroyarin/Mo-cap); [AlphaSignal](https://alphasignal.ai/repo/rgb-mocap-turns-phone-video-into-3d-animation-without-cloud-services)
- NVIDIA GEM-X: code Apache-2.0; weights under NVIDIA Open Model License per the HF card; users responsible for rights to input video; commercial-use claims mostly secondary — [NVlabs/gem-x](https://github.com/NVlabs/gem-x); [nvidia/GEM-X card](https://huggingface.co/nvidia/GEM-X/blob/main/README.md)
- MoCapAnything V2 (SIGGRAPH Asia 2026): video -> BVH-ready joint rotations for arbitrary skeletons; licence not found — [phongdaot/MocapAnything](https://github.com/phongdaot/MocapAnything)

**Auto-rig / retargeting**
- UniRig (VAST): official requirement CUDA GPU >8 GB; a user measured ~14 GB needed, peak 15.9 GB on a ~15K-vertex mesh, advising decimation first; code reported MIT, checkpoints have their own terms — [VAST-AI/UniRig HF](https://huggingface.co/VAST-AI/UniRig); [claude-code-game-kit issue #199](https://github.com/Er2oneousbit/claude-code-game-kit/issues/199) — **DOESN'T FIT in practice** (fits only on low-poly meshes, unverified).

### Inferences
- Pipeline for Relic: Kimodo (SOMA or G1 commercial checkpoint) -> BVH/NPZ -> Blender script retargets to the explorer armature (Relic already builds the explorer in Blender) -> bake action -> export clip in GLB -> Relic loads clips into SkinnedBody/CharacterRig. Relic's existing anim rig reader, pose sheets and anim_watch motion strips can then verify the result.
- Blending clips with procedural IK (engineering inference, not researched): play the clip as the base pose, then apply the existing IK (foot planting, hand grabs on ledge lips) as a post-pass with per-limb weights; use clips for upper body/idles/cutscene gestures and keep IK authoritative for feet/hands during traversal. Clip playback must be driven by `Clock` (fixed 1/60 s) to keep replays deterministic.
- For a story game, cutscene acting via text-to-motion or the user's own phone video (GEM-X route) is the most valuable use; GVHMR output should be avoided for shipping.
- Rig-at-scale tools (UniRig) matter less because Relic's characters are script-built with known skeletons.

### Gaps
- MotionGPT, MDM, MoMask VRAM and licences: not researched due to budget.
- FreeMoCap (multi-camera) and WHAM / 4D-Humans / TRAM licences: not found in results.
- Rokoko Blender retargeting add-on status/cost, Blender-native retarget scripts: not researched.
- Kimodo output format details (BVH vs NPZ, which skeletons) beyond SOMA/SMPL-X/G1 checkpoint names.
- Full text of the NVIDIA Open Model License (commercial terms) not read.

## 4. Audio: local SFX/music generation, local TTS, lip sync, audio MCP servers (REAPER)

### Takeaway
For shipping use on 10 GB: Stable Audio Open (small/1.0) and the new Stable Audio 3 family (Stability Community License, free under $1M revenue) for SFX, ACE-Step 1.5 (MIT, 4-6 GB) for music, Kokoro-82M (Apache-2.0) or Chatterbox (MIT, watermarked) for voice, and Rhubarb (MIT) for lip sync. Several popular models are non-commercial (TangoFlux, MMAudio, XTTS v2, F5-TTS weights). Several REAPER MCP servers exist that could drive the user's REAPER + UADx/Waves/FabFilter chain.

### Cited Findings
**SFX**
- Stable Audio Open 1.0: stereo 44.1 kHz up to 47 s from text — [stabilityai/stable-audio-open-1.0](https://huggingface.co/stabilityai/stable-audio-open-1.0)
- Stable Audio Open Small: gated HF repo under Stability AI Community License — [stabilityai/stable-audio-open-small](https://huggingface.co/stabilityai/stable-audio-open-small)
- Community License: research, non-commercial and commercial use for individuals/orgs under $1M annual revenue; Enterprise licence above that — [stability.ai/license](https://stability.ai/license); [Stable Audio 3 announcement](https://stability.ai/news-updates/meet-stable-audio-3-the-model-family-built-for-artistic-experimentation-with-open-weight-models)
- Stable Audio 3 (May 2026): family for instrumental music and SFX, trained on licensed/CC data, built for consumer hardware; compact SFX model up to 11 s; medium model ~6.5 GB VRAM for long-form (one reviewer says the VRAM figures are H200 peaks, consumer numbers unverified); outputs owned by the user under the Community License — [Stable Audio 3 paper, arXiv 2605.17991](https://arxiv.org/pdf/2605.17991); [Stability announcement](https://stability.ai/news-updates/meet-stable-audio-3-the-model-family-built-for-artistic-experimentation-with-open-weight-models)
- Stable Audio Open 1.0 VRAM conflict: 8 GB minimum vs 12 GB recommended (secondary) — [builderai.tools](https://builderai.tools/tool/stable-audio-open); [mattcurrent.org guide](https://www.mattcurrent.org/blog/open-source-music-ai-tools-guide-2026/) — **BORDERLINE**.
- **TangoFlux: non-commercial, research-only**; 44.1 kHz stereo up to 30 s in ~3 s on an A40 — [declare-lab/TangoFlux](https://github.com/declare-lab/Tangoflux)
- **MMAudio: video-synced SFX in ~6 GB, weights CC-BY-NC-4.0 (non-commercial)** (secondary) — [Cinevva frontier models guide](https://app.cinevva.com/guides/frontier-gen-ai-models)

**Music**
- ACE-Step 1.5: official install guide lists >=4 GB VRAM DiT-only, >=6 GB LLM+DiT, XL (4B) DiT >=12 GB with offload — [ACE-Step 1.5 install guide](https://ace-step.github.io/ACE-Step-1.5/en/INSTALL) — **FITS** (non-XL).
- ACE-Step 1.5 licence: mostly reported as MIT (one third-party table says Apache-2.0) (secondary) — [therundown.ai](https://www.therundown.ai/tools/ace-step-1-5); [andrew.ooo](https://andrew.ooo/posts/ace-step-open-source-music-generation/)

**TTS** (all secondary; verify model cards)
- Kokoro-82M: Apache-2.0, preset voices, no cloning — [Cartesia open-source TTS by licence](https://www.cartesia.ai/learn/open-source-tts); [localaimaster Kokoro setup](https://localaimaster.com/blog/kokoro-tts-local-setup) — **FITS** (82M params).
- Chatterbox: MIT code and weights, commercial OK, outputs watermarked; one source claims Resemble AI retired it in Aug 2026 (unverified) — [codesota TTS licences](https://www.codesota.com/guides/tts-models); [localaimaster comparison](https://localaimaster.com/blog/kokoro-vs-xtts-vs-chatterbox)
- Piper: maintained engine piper1-gpl is GPL-3.0; each voice has its own licence; older guides say MIT — [codesota](https://www.codesota.com/guides/tts-models); [promptquorum](https://www.promptquorum.com/power-local-llm/local-tts-voice-cloning-piper-coqui-xtts) — CPU-capable.
- **XTTS v2: weights under Coqui Public Model License, non-commercial for model and outputs; Coqui shut down Jan 2024 so no commercial licence is purchasable**; ~4-6 GB VRAM — [localaimaster XTTS licence](https://localaimaster.com/blog/xtts-coqui-commercial-license)
- **F5-TTS: MIT code, official pretrained weights CC-BY-NC (non-commercial)**; clones from ~3 s of audio — [Cartesia](https://www.cartesia.ai/learn/open-source-tts); [AssemblyAI](https://www.assemblyai.com/blog/free-open-source-text-to-speech)

**Lip sync**
- Rhubarb Lip Sync: MIT; dependencies MIT/BSD-type; explicitly allows commercial software — [LICENSE.md](https://github.com/DanielSWolf/rhubarb-lip-sync/blob/master/LICENSE.md); latest release 1.14.0 (3 Apr 2025) per a comparison table — [talking-avatar.dev](https://talking-avatar.dev/alternatives/10-best-open-source-lip-sync-alternatives-2026). LibHunt lists GPL-3.0 (conflict; GitHub LICENSE is authoritative) — [LibHunt](https://www.libhunt.com/r/rhubarb-lip-sync)

**Audio / DAW MCP servers (REAPER)**
- wretcher207/reaper-daemon: REAPER MCP + file bridge; reads every plugin/parameter, sets FX values, writes automation, measures a mix move before/after; every change in an undo block; MIT — [Enterprise DNA listing](https://enterprisedna.co/directories/mcp/wretcher207-reaper-daemon); [mcpservers.org](https://mcpservers.org/servers/wretcher207/reaper-daemon)
- xDarkzx/Reaper-MCP: file-based IPC with a Lua bridge; genre-aware auto mix/master (35 profiles); `REAPER_MCP_PROFILE` narrows the toolset — [GitHub](https://github.com/xDarkzx/Reaper-MCP); [PyPI](https://pypi.org/project/xdarkzx-reaper-mcp/)
- bonfire-systems/reaper-mcp: 58 tools (project, tracks, MIDI, FX, mixing, mastering, rendering, audio analysis), uses python-reapy (needs REAPER distant API) — [GitHub](https://github.com/bonfire-systems/reaper-mcp)
- Others: TwelveTake REAPER MCP, nbdy/reaper-mcp, itsuzef/reaper-mcp — [twelvetake PyPI](https://pypi.org/project/twelvetake-reaper-mcp/); [reaper-mcp PyPI 1.1.0](https://pypi.org/project/reaper-mcp/1.1.0/); [itsuzef README](https://raw.githubusercontent.com/itsuzef/reaper-mcp/HEAD/README.md)

### Inferences
- Relic's sound lab already synthesizes, hosts VST3 offline, analyzes and installs sounds. Gaps it doesn't cover: generative SFX (Stable Audio Open small/SA3 compact SFX), generative music beds (ACE-Step), dialogue VO (Kokoro/Chatterbox), lip sync data (Rhubarb), and DAW-level mixing of stems in REAPER with the user's licensed UADx/Waves/FabFilter plugins (a REAPER MCP like reaper-daemon).
- Practical chain: generate raw SFX with Stable Audio -> process through the sound lab's own VST3 host (FabFilter/Waves) -> analyze -> install. REAPER MCP is more useful for music/VO mastering than per-SFX work.
- Rhubarb output (mouth shapes over time) could drive a jaw/mouth bone or blend shape on the explorer via the procedural rig, keyed off `Clock` time for determinism — useful for a story game's dialogue scenes.
- Piper's GPL only matters if the TTS engine itself ships inside the game; generating VO offline and shipping WAVs avoids that.
- Non-commercial-only list (do not ship outputs): TangoFlux, MMAudio, XTTS v2, F5-TTS official weights.

### Gaps
- AudioLDM2 licence/VRAM, MusicGen/YuE, Foley-specific models: not researched due to budget.
- Dedicated audio-generation MCP servers (beyond REAPER) not searched.
- Kokoro/Chatterbox HF model cards not opened directly (all licence info secondary); Chatterbox retirement claim unverified.
- Stable Audio Open small actual VRAM not found.

## 5. Image generation for concept art/textures locally (SDXL/Flux on 10 GB) and ComfyUI MCPs

### Takeaway
FLUX.2 klein 4B is Apache-2.0 (commercial OK) and is the most permissive modern option, but officially needs ~13 GB (bf16); FP8 (~9 GB reported) is borderline on a 10 GB 3080. Comfy-Org now ships an official local MCP (`comfy-mcp`: server_info, run_workflow, fetch_outputs), plus community servers, which makes ComfyUI the natural hub for local image/texture/3D/audio workflows.

### Cited Findings
- FLUX.2 klein 4B: Apache-2.0; base variant also Apache-2.0 with commercial outputs; "runs on consumer GPUs (~13GB VRAM)" — [black-forest-labs/FLUX.2-klein-4B](https://huggingface.co/black-forest-labs/FLUX.2-klein-4B); [FLUX.2-klein-base-4B](https://huggingface.co/black-forest-labs/FLUX.2-klein-base-4B)
- BFL blog: 4B fits in ~13 GB (RTX 3090/4070 and above); FP8 up to 40% less VRAM, NVFP4 up to 55% less — [BFL blog](https://bfl.ai/blog/flux2-klein-towards-interactive-visual-intelligence)
- Conflicting figure: ~8 GB in a repo/docs; community FP8 conversion reports ~9 GB peak — [brookman/flux2](https://github.com/brookman/flux2); [frankjoshua/FLUX.2-klein-4b-fp8](https://huggingface.co/frankjoshua/FLUX.2-klein-4b-fp8) — **bf16 DOESN'T FIT; FP8 BORDERLINE; NVFP4 is a Blackwell format so likely irrelevant for a 3080 (inference)**.
- Comfy-Org/comfy-mcp: official, `pip install comfy-mcp`; agent loop: `server_info` (confirm ComfyUI is up), `run_workflow` (API-format or UI-export JSON), `fetch_outputs` — [Comfy-Org/comfy-mcp](https://github.com/Comfy-Org/comfy-mcp); [README](https://raw.githubusercontent.com/Comfy-Org/comfy-mcp/main/README.md); [Comfy blog](https://blog.comfy.org/p/comfy-mcp-turn-your-agent-into-a)
- Comfy docs also describe a first-party "comfy-local-mcp" as an early proof-of-concept, and a hosted Comfy Cloud MCP (cloud GPUs, no local server) — [docs.comfy.org agent-tools/local](https://docs.comfy.org/agent-tools/local.md); [Comfy Cloud MCP](https://docs.comfy.org/development/cloud/mcp-server.md)
- artokun/comfyui-mcp: MCP server + Claude Code plugin + sidebar agent that drives the live graph — [artokun README](https://raw.githubusercontent.com/artokun/comfyui-mcp/main/README.md)
- shawnrushefsky/comfyui-mcp: workflow-first, all generation via `run_workflow` — [shawnrushefsky/comfyui-mcp](https://github.com/shawnrushefsky/comfyui-mcp)
- ComfyUI-UniRig node pack exists (licence unconfirmed/MIT per conflicting sources) — [brightcoding blog](https://www.prompts.brightcoding.dev/blog/comfyui-unirig-the-revolutionary-tool-every-3d-animator-needs)

### Inferences
- Recommended local hub: ComfyUI + official comfy-mcp, with saved API-format workflows per task (concept art, tileable texture with a seamless/circular-padding node, photo->PBR, Hunyuan3D-2mini shape, Stable Audio). The agent then calls `run_workflow` with parameters and `fetch_outputs` into `Art/` or `Content/Textures/`, followed by Relic's own palette-quantize/downscale step for the PS1 look and `look.ps1`/`--diff` to verify in-engine.
- Wrapping workflows behind a fixed, versioned set of JSONs keeps runs reproducible (seed pinned), in the spirit of Relic's deterministic tooling.
- On 10 GB, run one model at a time (ComfyUI unloads between workflows); FP8 FLUX.2 klein or an SDXL-class model is the practical ceiling.

### Gaps
- SDXL (and SDXL-based tiling/texture LoRAs) VRAM/licence on 10 GB: not researched due to budget.
- Licences of comfy-mcp, artokun and shawnrushefsky servers: not checked.
- FLUX.2 klein measured VRAM on a 10 GB Ampere card: no primary measurement found.
- VFX (particle/flipbook generation, sprite-sheet tools, EmberGen-like local tools, VFX MCPs): not researched at all due to budget — a full gap for the report writer.
