# Tool inventories of game-engine MCP servers (Godot, Roblox, Bevy, Defold, web 3D, GameMaker, Phaser, Unreal and others), late 2026, compared with Relic Engine's 62-tool MCP server

Research date: 2026-11-29. Evidence quality labels used below:
- **[vendor]**: the tool's author or seller is the only source.
- **[schema]**: tool schema read directly from an MCP server connected in this research session. This is primary evidence of what the tool claims to do, but none of these tools were invoked.
- **[independent]**: third-party user feedback.
- **[unverified]**: a claim found but not confirmed.

## Godot MCP servers: what tools exactly?

### Takeaway
The Godot ecosystem has fragmented into 10+ servers. They range from a 14-tool headless file editor (Coding-Solo-style) up to 190-321-tool editor plugins. The innovative ideas are concentrated in about five servers:
- satelliteoflove/godot-mcp: clock freeze/step/step-until, `_mcp_state()` opt-in state, signal timelines, mesh validation.
- Beckett: render_probe, compare_screenshots bounding box, UI honesty checks, error echo, frame-exact playtest suites.
- GodotIQ: scene_map, placement with rejected-position reasons, spatial_audit.
- Godot MCP Enhanced: an explicit three-level determinism ladder with RNG seed lock and snapshot/restore.
- Godot MCP Pro: record/replay, watch_signals, assertions, tiered tool modes.

### Cited Findings

#### Server-by-server inventory
- **Coding-Solo-style godot-mcp (headless, file-level)** — **[schema]**, from the `mcp__godot__*` tools connected in this session. Attributing them to Coding-Solo is an inference from the matching tool names and is not stated in the schemas.
  - Tools: `launch_editor`, `run_project` ("Run the Godot project and capture output"), `get_debug_output` ("current debug output and errors"), `stop_project`, `get_godot_version`, `list_projects`, `get_project_info`, `create_scene`, `add_node` (type, parent path, properties), `load_sprite`, `save_scene`, `export_mesh_library` (scene to MeshLibrary .res), `get_uid`, `update_project_uids`.
  - There is no runtime inspection, input or screenshot tool. Reference: [Coding-Solo/godot-mcp](https://docsearch.algolia.com/mcp/docs/repo/coding-solo/godot-mcp).
- **satelliteoflove/godot-mcp**: 21 tools / 86 actions — [GitHub](https://github.com/satelliteoflove/godot-mcp).
  - Tools: `godot_scene`, `godot_node_read`, `godot_node_edit`, `godot_editor_read` (screenshots of editor and running game, error log), `godot_editor_edit` (run, stop, restart), `godot_project` (detects addon version skew and stale settings), `godot_animation_read`/`_edit` (down to keyframes), `godot_tilemap_read`/`_edit`, `godot_gridmap_read`/`_edit`, `godot_resource`, `godot_docs` (docs matched to the editor version).
  - `godot_scene3d`: engine-computed 3D transforms, bounding boxes and visibility.
  - `godot_input`: actions with analog strength, joypad sticks, raw keys with modifiers, relative mouse-look, and text. Sequences run with precise timing and can verify that state changed.
  - `godot_profiler`: snapshots and per-frame time series with spike detection.
  - `godot_runtime_state`: JSON digests, watch windows and signal timelines. Nodes in the `mcp_watch` group or with a `_mcp_state()` method expose richer state.
  - `godot_game_time`: freeze, step, and step-until a condition, with inputs applied inside the step window "so observation doesn't race the game".
  - `godot_exec`: GDScript run inside the game to set up scenarios.
  - `godot_validate_meshes`: detects silently corrupt procedural mesh data.
  - Example workflow from the README: boot frozen, run `godot_exec` setup, step until the boss node exists, take a state digest, step 500 ms while dodging, then take a screenshot. Another example holds the left stick at half deflection for 2 s and checks the walk blend.
- **Erodenn/godot-mcp-runtime**: 43 tools — [README](https://raw.githubusercontent.com/Erodenn/godot-mcp-runtime/main/README.md).
  - `run_project` injects an `McpBridge` autoload with a localhost TCP listener. It has background/attach/profiling options.
  - `render_movie` renders N frames with Godot's movie writer in a separate run, then reports whether the output is blank and whether it moves.
  - Screenshots return a 960x540 inline preview plus a full PNG on disk, with pixel stats and a `likelyBlank` verdict.
  - Input batches cover keys, mouse, UI clicks by name/path, actions, text and waits. They report the Control that was hit, the signals fired and the screen changes.
  - UI discovery lists the visible Controls with position, type, text and disabled state.
  - It also has live GDScript execution and profiler ranking of costly functions, FPS, budget misses and render-stage CPU/GPU timing.
  - The bridge is cleaned up on stop, exit or disconnect.
- **Godot MCP Pro (youichi-uda)**: counts conflict at 162 (repo description), 175 or 190 (README category sum) and 163 (Asset Library v1.13.0) — [GitHub](https://github.com/youichi-uda/godot-mcp-pro), [mcpservers.org](https://mcpservers.org/servers/youichi-uda/godot-mcp-pro).
  - Runtime (20): `start_recording`/`stop_recording`/`replay_recording`, `capture_frames`, `record_frames` (PNG to disk), `monitor_properties`, `watch_signals`, `batch_get_properties`, `execute_game_script`, `find_nodes_by_script`, `find_nearby_nodes`, `find_ui_elements`, `wait_for_node`, `click_button_by_text`, `navigate_to`, `move_to`.
  - Testing/QA: `run_test_scenario`, `assert_node_state`, `assert_screen_text`, `run_stress_test`, `set_game_speed`.
  - Analysis: `analyze_signal_flow`, `detect_circular_dependencies`, `analyze_scene_complexity`, `find_unused_resources`.
  - Other groups: Physics (6, including raycasts and collision inspection), Navigation (5, including baking and agents), AnimationTree (9, including IK modifiers) and Batch/Refactor (7).
  - All mutations go through Godot's UndoRedo, so Ctrl+Z works on AI edits.
  - Tool modes are Full 190 / 3D 100 / Lite 88 / Minimal 35. A CLI mode lets the model discover commands via `--help` instead of loading every definition.
  - The MCP server is in a $15 paid package. "No competitor has these" is a [vendor] claim.
- **GodotIQ (salvo10f)**: counts conflict at 24, 35, 36 and 38 — [spatial docs](https://godotiq-website.pages.dev/tools/spatial), [mcpservers.org](https://mcpservers.org/servers/salvo10f/godotiq).
  - `godotiq_scene_map(scene_path, detail, filter_type, region)` returns node count, bounds, and spatial nodes with positions and AABBs. It also returns relationships: "near" (with distance) and "attached".
  - `godotiq_placement(scene_path, object_scene, near|on_surface|marker, min_distance=0.5, use_navmesh=true, count)` returns up to 3 valid positions with their surface and navmesh status. It also returns **rejected positions with reasons**, such as overlapping a collision shape. It tries designer Marker3D slots first, then falls back to a grid search.
  - `godotiq_spatial_audit(checks: floating|clipping|oob|navmesh|scale)` returns issues with severity and summary counts.
  - Also: `godotiq_trace_flow` (signal/script flow), `godotiq_screenshot`, `godotiq_run`, `godotiq_camera`, and the click tools `click_at_world` (click a 3D world position) and `click_at` (UI).
  - Spatial tools are free. Runtime tools need a $19 Pro license.
- **Open Godot MCP (masteryee-labs)**: v0.1.8–0.1.10, MIT — [forum](https://forum.godotengine.org/t/open-godot-mcp-ai-plays-tests-your-game-not-just-edits-files/141986), [Asset Library](https://www.godotengine.org/asset-library/asset/5360).
  - Deterministic playtesting (freeze clock, step time, inject input).
  - Multiplayer testing: runs host and client instances, injects latency and validates sync. The author claims it is the only Godot MCP that does this.
  - DAP debugging (breakpoints, step, variables) and LSP (diagnostics, go-to-definition).
  - AI vision via free external endpoints, plus image and video generation.
  - "Token-efficient JSON state digests, diffs only, ~90% fewer tokens" is a [vendor] claim with no data. Individual tool names are not listed in the post.
- **Godot MCP Enhanced (npm `godot-mcp-enhanced`)**: 46 tools / 272 actions — [README](https://cdn.jsdelivr.net/npm/godot-mcp-enhanced@0.36.0/README.en.md).
  - `run_and_verify` (structured error analysis), `qa` (suite against the running game), `verify_delivery` (gate on tree integrity, script health and performance), `dev_loop` (execute, verify, screenshot), `validate_scripts`, `validate_project` (broken paths), `batch_add_nodes`.
  - The bridge offers record/replay, property sampling and signal watching.
  - Explicit determinism ladder:
    - L1: freeze, fixed-frame step, screenshots.
    - L2: frame-timed `send_input_sequence`.
    - L3: RNG lock via `playtest.seed`, fixed physics delta, `step_until`, and `snapshot/restore`.
  - The README argues that freeze/step alone "is not determinism" without seeding RNG.
- **Beckett**: 92 Full / 56 Lite tools, 52 skill packs, v1.17.0. It is a single GDScript EditorPlugin serving local HTTP with no sidecar — [forum](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177).
  - `ui_snapshot` reads a whole screen in one structured call.
  - `render_probe` gives a staged render diagnosis that names the failing stage: visibility, AABB, frustum, culling or winding.
  - Also `set_debug_draw` and `doctor`.
  - Assertions cover node state, on-screen text, scene structure and screenshot diffs. `compare_screenshots` returns the changed-pixel bounding box.
  - Freeze, step exact physics frames, or run until a live-state condition holds, on a shared tick clock.
  - Playtest suites are saved as project files and replayed frame-exact. Input is injected at recorded physics frames, and there is a headless CI runner.
  - Perf asserts and baselines, and mass placement.
  - "UI honesty": clicks on disabled or covered controls are refused and name the blocker. `ui_audit` flags overlaps, trimmed text, small touch targets and focus-graph problems.
  - **Error echo**: engine errors raised during a tool call are attached to that call's response.
  - Every write is read back as before/after, and uncoercible values are refused.
  - Read-only and confirm-destructive modes, a 200-call audit log, and path confinement.
- **hi-godot/godot-ai**: 46 tools — [TOOLS.md](https://raw.githubusercontent.com/hi-godot/godot-ai/main/docs/TOOLS.md).
  - Core tools always loaded: `editor_state`, `scene_get_hierarchy`, `node_get_properties`, `session_activate`.
  - `batch_execute` is atomic and rolls back on the first error.
  - `test_run`/`test_manage` run GDScript test suites.
  - `editor_screenshot` covers the 3D/2D viewport, the cinematic camera or the running game.
  - `game_manage` handles the running tree, UI elements, suspend/resume, frame stepping and input simulation.
  - `navigation_manage` does baking and **path queries**. `api_manage` inspects ClassDB. `custom_manage` invokes third-party addon tools.
  - It uses a `<domain>_manage(op, params)` rollup design to keep the tool count low.
- **hybridindie/godot-mcp**: 208 tools in 29 categories, with only `core` and `inspection` on by default — [GitHub](https://github.com/hybridindie/godot-mcp).
  - A GDScript function annotated `## @mcp_tool` becomes a `godot_project_*` tool, so projects can add their own tools.
  - Edits report whether they were persisted and whether they are undoable.
  - It ships `llms.txt` and three installable skills.
- **keeveeg/godot-mcp**: "300+ tools" (one listing says 321) in 40+ command modules. `godot_mcp_config.json` can disable tools, for example `delete_scene` or `execute_editor_script` — [README](https://raw.githubusercontent.com/keeveeg/godot-mcp/HEAD/README.md). Individual tool names were not obtained.
- **GDAI MCP (3ddelano)**: an editor-control plugin for scenes, nodes and scripts, plus debugger output, logs and `get_open_script_errors` — [GitHub](https://github.com/3ddelano/gdai-mcp-plugin-godot).
- **Others seen**:
  - GoPeak: 95+ tools including LSP, DAP, screenshots and input — [search listing](https://mcpservers.org/servers/had0yun/godot-mcp) [unverified].
  - yanhuifair/Godot-MCP: `runtime_freeze` and `runtime_step` — [README](https://raw.githubusercontent.com/yanhuifair/Godot-MCP/HEAD/README.md).
  - godot-dap-mcp-server: a debugger adapter bridge — [GitHub](https://github.com/transitionmatrix/godot-dap-mcp-server).
  - Redot Engine ships a native MCP server — [doc](https://raw.githubusercontent.com/Redot-Engine/redot-engine/master/doc/mcp-integration.md).

#### Reported results (Godot)
- GodotIQ author [vendor]: Claude Code built a 3D tower defense, "Crystal Keep", from an empty project.
  - Scope: a 12x10 map, 4 tower types x 3 upgrades, 4 enemy types with bosses every 5 waves, 20 waves, menus and a tutorial.
  - The agent looped build, verify (screenshots and state), fix, then test with simulated input, "hundreds of times".
  - `click_at_world` placed towers.
  - The article reports no failure data or build time.
  - Source: [dev.to](https://dev.to/salvo10f/an-ai-agent-built-a-complete-3d-tower-defense-in-godot-heres-how-lpd).
- Beckett author [vendor]:
  - Reading one screen went from about 170 ms and 9 probe calls to 1 call at about 31 ms.
  - Re-checking an unchanged screen went from about 1,000 tokens to 44.
  - A screenshot dropped from about 4,900 tokens / 2.7 s to about 1,240 tokens / 0.12 s.
  - The v1.12 postmortem: an agent lost **37 minutes to a reversed index buffer** that no health signal flagged, which motivated `render_probe`.
  - v1.16 fixed an Origin-check bypass that allowed calls from a web page.
  - Source: [forum](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177).

### Inferences
- The tools Godot servers converge on are:
  - a live bridge (autoload over TCP/HTTP) inside the running game;
  - structured state before screenshots;
  - input sequences that report what changed;
  - time control (freeze/step/step-until);
  - assertions and saved playtest suites.
  Relic already has the offline equivalents (scenarios, replays, bots). The difference is that Godot servers expose these **interactively against a live, paused game**.
- Several servers treat **cheaper screenshots** as a first-class design goal: SubViewport crops, a 960x540 preview with the full PNG on disk, blank detection, and changed-pixel bounding boxes. Token cost of images is a recurring pain point.

### Gaps
- Full tool names for keeveeg (300+), hybridindie (208), Open Godot MCP and GDAI were not obtained. keeveeg's mcpservers.org page returned 403.
- No independent (non-author) measurements of any Godot MCP's effect on agent success were found.

## Roblox Studio MCP (official): what do the tools do and how well?

### Takeaway
Roblox ships the most complete official server.
- Script read/grep/edit.
- Instance tree search and inspection.
- `execute_luau` in Edit, Client or Server contexts.
- Playtest start/stop and console output.
- Screenshots from any camera pose, plus video capture.
- Input simulation and pathing `character_navigation`.
- A large AI generation suite: mesh, material, texture, animation, avatar, procedural model and scene, plus segment_mesh and auto-rigging.
- Skills, Open Cloud access, subagents, and an agent-filed `submit_feedback` loop.

Developer feedback is mildly positive: generated meshes are treated as placeholders. Reported practical problems are a 1 MB tool-result limit on screenshots and roughly 4x token cost compared with filesystem script sync.

### Cited Findings

#### Tools in Roblox's official docs
Source: [Roblox docs](https://create.roblox.com/docs/studio/mcp.md).
- **Scripts**: `script_read` (path, line range), `multi_edit` (several edits in one operation, creates the file if missing, Edit datamodel only), `script_search` (fuzzy, 10 results), `script_grep` (50 matches).
- **Data model**: `search_game_tree` (flat JSON, filter by path, type and keyword, depth limit) and `inspect_instance` (properties, attributes, children summary).
- **Execution**: `execute_luau` with `datamodel_type` set to Edit, Client or Server.
- **Playtest**: `get_studio_state`, `start_stop_play` and `get_console_output`. Automation "works across teleports".
- **Capture**: `screen_capture` takes an optional camera_position and look_at_position. The docs say "video only when stills aren't enough".
- **Input**:
  - `character_navigation` moves the character to xyz or an instance path, with `speed_multiplier` 0.1–10.
  - `user_keyboard_input` sends ordered key down/up/press, text and wait actions, and can target UI instances.
  - `user_mouse_input` sends move, click, scroll and wait actions to instances or screen coordinates.
- **Generation**:
  - `generate_mesh` (text to textured mesh) and `generate_material` (material variant).
  - `generate_animation`: text to an R15 animation of 10 s or less, or R6-to-R15 conversion.
  - `generate_procedural_model`: built from primitives, accepts reference images. `wait_job_finished` waits for these jobs.
  - `generate_avatar`: a rigged R15 avatar from text.
  - `search_asset`/`insert_asset`, `upload_image` and `store_image`.
- **Other**:
  - `subagent`: the docs list types `explore` and `playtest`.
  - `http_get` (allowed Roblox docs only) and `skill`.
  - `save_place`: saves with a version-history note and "never publishes".
  - `list_roblox_studios`, and `submit_feedback`: the agent reports tool failures or missing capabilities to Roblox, says so each time, and stops if asked.

#### Extra tools in the connected server
These come from the Roblox Studio MCP server connected in this session (2026-11-29) **[schema]**. They are missing from the docs page or more detailed than it.
- `generate_scene(textPrompt | images, boundingBoxPosition, boundingBoxSize, useMeshGen=true)`: "Generates a scene of models and parts … placed within an optional bounding box, and runs the generated script in the DataModel."
- `generate_texture(instance_path, textPrompt, hintImage, model: Fast|Quality)`: re-textures an existing mesh in place. The "Quality" mode is labelled a research preview.
- `segment_mesh(instance_path, parts[≤5])`: AI-splits a mesh into named sub-parts, such as head, body and tail, and returns them as a new sibling Model.
- `auto_setup_avatar(instance_path, classifications[Body|Layered|EyeLayered|Rigid], r15_plus, setup_type Platform|Development, …)`: rigs a static model as an R15 avatar. It "usually takes 3-5 minutes".
- `video_capture(is_start)`: start/stop recording during a playtest.
  - It returns a recording_id, a "completed" or "partial" status, and paths to the video, a manifest and frame_times.
  - "Media is not inlined." The description says to use it only for smoothness, timing or brief events.
- `screen_capture`: the camera pose is set temporarily. The description says "Default to this tool for visual verification".
- `subagent`: the schema lists types `explore`, `screen_capture` and `unit_test`. This conflicts with the docs' `explore`/`playtest`, so the set has likely changed between versions.
- Skills:
  - `list_roblox_skills` / `get_roblox_skill` serve 17 built-in guides, including rbx-debug, rbx-network-simulator, rbx-perf-profiling, rbx-scene-analysis, rbx-unit-test and rbx-device-simulator-lua.
  - `list_roblox_skills` tells the agent to call it "first, before you answer any Roblox question" because training knowledge is stale.
  - `create_skill`/`edit_skill` let the agent author project skills.
- `list_plugin_actions` / `open_plugin`: toggle built-in Studio windows and tools as if clicking toolbar buttons.
- `open_cloud_invoke`: authenticated Open Cloud REST calls with scoped tokens.
  - The agent never sees keys. Uploads are limited to approved directories.
  - On a 403 the description says to ask the creator and not to work around it.

#### Reported results (Roblox)
Source: [DevForum, Mar 19 2026](https://devforum.roblox.com/t/assistant-updates-mesh-generation-new-mcp-server-tools-screenshot-tool-and-more/4527258).
- That announcement added `insert_from_creator_store`, `generate_mesh`, `generate_material` and `screen_capture`. Playtest automation and virtual input came in the previous update.
- [independent] feedback from users in the thread:
  - generate_mesh was "solid" but produces placeholders for artists to replace.
  - Screenshots hit Claude Desktop's **1 MB tool-result limit**. JPEG encoding, about 1/3 of PNG size, was rolling out, and lowering graphics settings worked around the limit.
  - One user found MCP use about **4x more expensive than filesystem script sync** and uses a hybrid approach.
  - One user asked for an MCP-readable "AI context" annotation so agents understand intended behaviour.
- A community server, boshyxd/robloxstudio-mcp, lists 130+ tools, including procedural scene generation — [mcpservers.org](https://mcpservers.org/ko/servers/boshyxd/robloxstudio-mcp) [unverified detail].

### Inferences
- Roblox's design leans on **tool descriptions that steer cost**, for example "prefer screenshots, video only for motion", plus **skills as current, fetched knowledge**. Both are cheap to copy.
- `screen_capture` with an arbitrary camera pose and `character_navigation` with a speed multiplier map directly onto a 3D story game. Seeing a spot from a chosen viewpoint, and walking to a named object, are basic QA needs.

### Gaps
- No quantitative quality evaluation of generate_scene, segment_mesh or auto_setup_avatar was found. The DevForum thread mentions an "LLM leaderboard" without specifics.
- The `subagent` type lists differ between the docs and the live schema, and the cause could not be confirmed.

## Bevy, Defold, O3DE, Babylon/three.js/PlayCanvas, GameMaker, Phaser, Love2D, raylib and others

### Takeaway
Outside Godot and Roblox, the strongest servers are PlayCanvas (official, 130 tools, Runtime category with live state and input), Unreal (official, experimental, in-editor) and bevy_brp_mcp.
- PlayCanvas solved tool-loading cost with tool search (about 1k vs 43k tokens).
- Unreal has runtime toolsets for NavMesh, Scene Capture, Console, Widget Finder, Perf and Input, and four discovery meta-tools.
- bevy_brp_mcp has ECS queries and mutation, a type and mutation-path guide, component watches, and screenshots and keys via extras.

Defold deliberately has no official MCP: it exposes an editor HTTP API with OpenAPI plus a runtime Automation Bridge instead. No O3DE, Love2D-runtime or raylib MCP server was found.

### Cited Findings

#### Bevy (bevy_brp_mcp 0.23, BRP over HTTP)
Sources: [docs.rs](https://docs.rs/bevy_brp_mcp), [repo](https://github.com/tobert/bevy_brp).
- **Discovery, launch and logs**: `brp_list_bevy` (finds apps and examples), `brp_launch`, `read_log`.
- **World tools**: `world_query`, `world_find_entities_by_name` (exact/prefix/suffix/contains, returns canonical IDs), `world_mutate_components`, `world_trigger_event`, and spawn/despawn/insert/remove/reparent/resource operations.
- **Watches**: `world_get_components_watch` logs component changes over time to a file.
- **Type guide**: `brp_type_guide` returns the JSON shape and **mutation paths** before mutating.
- **App-published tools**: `brp_list_agent_tools` + `brp_execute`. Apps publish curated tools, which are checked against `rpc.discover`.
- **Extras**: `brp_extras_screenshot` covers the window, a camera viewport, or a crop to one named entity. It returns only after the PNG is fully written. Also `brp_extras_send_keys` and `brp_extras_get_diagnostics` (FPS, frame time). Mouse, gamepad and gesture exist as BRP methods.
- The original natepiano repo is archived. Development moved to tobert/bevy_brp, which ships Claude Code commands and agentic tests in `.claude/`.

#### Defold
Source: [manual](https://defold.com/manuals/ai-agents).
- The official position is that "Defold does not currently require an MCP server".
- The editor HTTP API can run commands, read build results and console output, search references, render previews, and call editor-script routes. `/openapi.json` gives runtime discovery and `/ref` searches the docs.
- An official **Automation Bridge** extension, with engine service APIs, inspects live state, sends input, captures screenshots, and calls extension-defined operations. Agents should check health, API version and capabilities first.
- Community servers include defold-mcp (bob.jar plus headless engine; `defold_project_info`, `defold_build`, `defold_get_build_errors`), an in-game debug bridge (`defold_run`, `defold_start`, press inputs, read screen and state), and an editor-script gist (`eval_editor_script`) — [glama](https://glama.ai/mcp/servers/rochana-sadila/defold-mcp), [gist](https://gist.github.com/vlaaad/395bd021e8a4ba6561fd4f8d3562456f).

#### PlayCanvas (official @playcanvas/editor-mcp-server)
Sources: [README](https://cdn.jsdelivr.net/gh/playcanvas/editor-mcp-server@main/README.md), [docs](https://developer.playcanvas.com/user-manual/editor/mcp-server/).
- 130 tools in 15 categories: Projects, Entity, Assets (including reference graphs and materials), Scene, Scripts (including parsing and attributes), Store (including Sketchfab import), Animation, Processing, Settings, Editor, Builds, VCS, Viewport, and Runtime.
- Viewport covers camera state, visibility, capture and focus.
- Runtime covers launch, engine version, logs, **live state inspection**, keyboard/mouse/touch input and screenshots of the running app.
- The MCP client is built into the Editor.
- Tool search loads names only, about 1,000 tokens instead of about 43,000.

#### Babylon.js and three.js
- MCP for Babylon (community, Apache license) runs in the browser and connects over a WebSocket tunnel — [forum](https://forum.babylonjs.com/t/mcp-for-babylon-let-ai-agents-control-your-scene/62756).
  - Camera fly-to, orbit and path-follow with easing.
  - Create and modify lights; show/hide meshes, swap materials and animate them.
  - Snapshots and picking. It also supports CesiumJS.
  - It is used by a University of Houston robot-swarm VR simulation.
- [independent] On that thread, a user reported that LLMs fail basic "what am I looking at" spatial questions and paused scene manipulation, citing a paper calling the models "different shades of bad" — [forum](https://forum.babylonjs.com/t/mcp-for-babylon-let-ai-agents-control-your-scene/62756).
- The Babylon.js Editor has built-in MCP via an HTTP server on the live scene. An experimental Inspector CLI for agents runs as `npx @babylonjs/inspector --help` — [forum](https://forum.babylonjs.com/t/inspector-cli-for-ai-agents/63243).
- threejs-devtools-mcp has 47 tools in v0.2.1 and 52 in v0.3.0, using the official three.js devtools API for live scene and renderer inspection — [socket.dev listing via search](https://socket.dev/npm/package/threejs-devtools-mcp). The page returned 403 to direct fetch, so the tool names are unverified.
- Common tip: give meshes explicit names, because scene-tree tools key on names and unnamed objects show up as "(unnamed)" — [search summary of lobehub listing](https://lobehub.com/mcp/dmitriygolub-threejs-devtools-mcp) [unverified].

#### Phaser
- The official Phaser Editor v5 MCP manages scenes: `ide-create-new-scene`, `scene-update-game-objects`, `scene-delete-game-objects`, `scene-move-game-objects-to-parent`, and listing/opening/saving scenes — [docs](https://docs.phaser.io/phaser-editor/ai/mcp-server), [glama](https://glama.ai/mcp/servers/phaserjs/editor-mcp-server).
- Phaser AE is a skill and CLI, not MCP, used by 76 agents.
  - The flow: design a game design doc on phaser.io, the agent builds the game, the agent **plays it in a real browser, finds problems and fixes them**, and it can turn user-marked playtest notes into changes. Expansion packs are optional.
  - The first design is free. Art and audio cost credits.
  - Source: [manual](https://phaser.io/agent/mcp/manual).

#### GameMaker
- gms-mcp (PyPI) is a CLI plus MCP: `gm_build_index` (GML symbol index), `gm_capabilities`, `gm_project_info`, and `gm_safe_delete`, which previews by default and needs `dry_run=false` to apply. An optional runtime bridge supports runtime commands and instrumented logging — [PyPI](https://pypi.org/project/gms-mcp/).
- Petah/gamemaker-mcp is a docs server: `lookup_gamemaker_function`, `search_gamemaker_docs` — [GitHub](https://github.com/Petah/gamemaker-mcp).
- AGMS2 handles room and object mutation plus build/run — [GitHub](https://github.com/Sayarinu/AGMS2).

#### Unreal (official "Unreal MCP", Experimental)
Source: [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor).
- The server runs in the editor at `127.0.0.1:8000/mcp`.
- Tools come from registered toolsets written in C++ or Python.
- **`tools/list` returns only 4 meta-tools**: `list_toolsets`, `describe_toolsets`, `describe_tools`, `call_tool`.
- Runtime-callable toolsets: NavMesh, Scene Capture, Console, Widget Finder, Perf (CSV, GPU profiler, Stats), Input.
- It also runs automation tests, builds Blueprints, and covers Niagara, PCG, Sequencer and MetaSounds.
- Calls run serially on the game thread. Claude Code times out at about 120 s, so long work should be split.
- Cooked builds expose only `AIRuntimeCallable` tools.

#### Unity
- Unity's official MCP is bundled with the AI Assistant package — [Unity blog](https://unity.com/blog/unity-ai-mcp-how-to-get-started).
- A claim that it was deprecated into the Unity CLI in 2026 is **[unverified]** — [third-party guide](https://mcpplaygroundonline.com/blog/unity-mcp-server-guide).
- Coplay unity-mcp has `run_tests` (EditMode and PlayMode, async plus poll), editor play/pause/stop, and `camera screenshot` — [CLI docs](https://coplaydev.github.io/unity-mcp/guides/cli).

#### Others
- **Ebitengine MCP (Go)**: a debugging and recording tool that captures game state — [mcpservers.org](https://mcpservers.org/en/servers/sedyh/ebitengine-mcp). The page returned 403, so the tool names are unverified.
- **s&box** has an editor MCP server — [docs](https://sbox.game/dev/doc/editor/mcp-server). Not read in detail.
- **Love2D**: love2d-mcp is docs-only. Feather (kyonru) is a runtime inspection and profiling CLI, not MCP — [Feather](https://kyonru.github.io/feather).
- **raylib**: no raylib-specific MCP found. The nearest analogues are custom-engine agents such as arcane-engine's `agent/mcp.rs` — [docs.rs](https://docs.rs/arcane-engine/0.10.0/src/arcane_engine/agent/mcp.rs.html) — and a GridWorld exposing `observe`/`move`/`pickup` as tools — [GitHub](https://github.com/Alienware2000/game-agents).

### Inferences
- Official vendors (Roblox, PlayCanvas, Unreal, Defold) are converging on three things:
  - an in-process server or bridge with localhost-only access and Origin checks;
  - runtime categories (live state, input, capture, perf);
  - **lazy tool discovery** to control context cost.
- Defold's "stable HTTP and OpenAPI, no MCP" stance is a reasonable model for a custom engine. Relic's CLI `dotnet run -- <flags>` already plays a similar role.

### Gaps
- **O3DE**: no MCP server or AI-agent integration was found. The search returned nothing O3DE-specific.
- **raylib and Love2D**: no runtime MCP server was found.
- threejs-devtools-mcp and Ebitengine tool lists could not be fetched (HTTP 403).
- bevy_brp's mouse and gamepad MCP tool names exist only as BRP method names in the docs.

## Which unique ideas would transfer to Relic Engine (gap check against its 62 tools)?

### Takeaway
Relic's offline testing stack already matches or exceeds most servers: deterministic replays, scenario expects with baselines and picture diffs, fuzz and flow-field bots, PPO and curiosity bots, profile, and motion strips. The real gaps are interactive, live-session control and diagnostics:
- **Time control on a live session**: freeze, step N, step-until(condition), with inputs inside the window.
- **Mid-run snapshot/restore**.
- **Placement validation with rejection reasons**.
- **Spatial audit for floating, clipping, out-of-bounds and unreachable objects**.
- **Staged render diagnosis**.
- **Mesh/GLB corruption checks**.
- **Error echo per call**.
- **Opt-in per-object rich state and watch windows**.
- **Arbitrary-camera screenshots**.
- **Tool-loading cost controls**.

### Cited Findings
Each idea is listed with its source and a gap label against Relic's existing tools.

#### Time control and determinism
- Freeze / step / step-until(condition), with input applied inside the step window — `godot_game_time` [GitHub](https://github.com/satelliteoflove/godot-mcp); Beckett's run-until-live-condition on a shared tick clock [forum](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177).
  - **Partial overlap**: Relic has scenario `waituntil` (offline) and the turn-based live play session.
  - **New**: an ad-hoc live "step until `player.State == Hanging`, then digest" call inside a play session, without writing a scenario file.
- RNG seed lock + fixed delta + **snapshot/restore** (L3 determinism) — [Godot MCP Enhanced](https://cdn.jsdelivr.net/npm/godot-mcp-enhanced@0.36.0/README.en.md).
  - **Already have**: seed lock and fixed step (`Clock`).
  - **Partial**: `--replay … --until <frame>` jumps into a moment.
  - **New**: in-memory snapshot/restore to branch many attempts from one state. For example: try 20 jump timings from the same ledge.
- Saved playtest suites replayed frame-exact, with a headless CI runner — Beckett [forum](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177). **Already have**: scenarios, baselines and check.ps1.
- Multiplayer host/client with latency injection — [Open Godot MCP](https://forum.godotengine.org/t/open-godot-mcp-ai-plays-tests-your-game-not-just-edits-files/141986). **Not relevant** to a single-player story game.

#### Runtime inspection and tracing
- `_mcp_state()` / `mcp_watch` group: objects opt in to richer state; watch windows over a time span; signal timelines — [GitHub](https://github.com/satelliteoflove/godot-mcp). Also `watch_signals`, `monitor_properties` — [Godot MCP Pro](https://github.com/youichi-uda/godot-mcp-pro). Also `world_get_components_watch` — [docs.rs](https://docs.rs/bevy_brp_mcp).
  - **Partial**: Relic has events/trace readers and state-machine readers.
  - **New**: an `IMcpState` interface that any entity (temple door, boat, enemy) implements to publish curated fields, and a "watch these fields for N frames, return the changes" tool.
- Type and mutation-path guide before setting values (`brp_type_guide`) — [docs.rs](https://docs.rs/bevy_brp_mcp).
  - **Partial**: Relic has GameSettings list/set.
  - **New**: schema discovery for setting arbitrary entity fields at runtime.
- App-published tools (`brp_list_agent_tools`, Godot `## @mcp_tool` annotation, Unreal toolset registry) — [docs.rs](https://docs.rs/bevy_brp_mcp), [hybridindie](https://github.com/hybridindie/godot-mcp), [Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor).
  - **New**: a `[McpTool]` attribute on game C# methods that auto-registers a tool. This fits `--wiring`-style reflection.
- `find_nearby_nodes`, `wait_for_node` — [Godot MCP Pro](https://github.com/youichi-uda/godot-mcp-pro). **Partial**: the play session's "what's around each turn" and probe names.

#### Spatial, placement and navigation
- `godotiq_placement` returns valid positions with surface and navmesh status **plus rejected positions with reasons**, trying designer markers first. `godotiq_spatial_audit` checks floating, clipping, out-of-bounds, navmesh and scale — [GodotIQ docs](https://godotiq-website.pages.dev/tools/spatial).
  - **Partial**: Relic has level_lint, level query and `--map` reachability.
  - **New**:
    - "Place this model near X, on a walkable or climbable surface, at least d from others, reachable by the flow field", returning accepted and rejected positions with reasons. The flow field substitutes for a navmesh.
    - A floating/clipping/out-of-bounds audit using the real collision geometry.
- Scene map with "near" and "attached" relations — GodotIQ (same source).
  - **Partial**: level map in ASCII and PNG.
  - **New**: a relation list so the agent doesn't have to infer adjacency from pictures. This addresses the Babylon user's finding that LLMs are weak at "what am I looking at" [independent, forum](https://forum.babylonjs.com/t/mcp-for-babylon-let-ai-agents-control-your-scene/62756).
- `click_at_world` (world-position targeting); `character_navigation` to an instance with a speed multiplier — [dev.to](https://dev.to/salvo10f/an-ai-agent-built-a-complete-3d-tower-defense-in-godot-heres-how-lpd), [Roblox docs](https://create.roblox.com/docs/studio/mcp.md).
  - **Partial**: flow-field bots go to goals.
  - **New**: a live "walk the player to <entity name> and stop" command in a play session.
- NavMesh path queries as a tool (`navigation_manage`, Unreal NavMesh toolset) — [TOOLS.md](https://raw.githubusercontent.com/hi-godot/godot-ai/main/docs/TOOLS.md), [Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor).
  - **Partial**: flow-field reachability.
  - **New**: a point-to-point "path from A to B: length, climb moves needed, blockers" query.

#### Visual QA
- `render_probe`: names which render stage (visibility, AABB, frustum, culling, winding) broke an image. It was motivated by an agent losing 37 minutes to a reversed index buffer [vendor] — [forum](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177).
  - **New** for Relic. It is highly relevant to Blender-built GLBs, with possible winding, normals and scale issues.
- `godot_validate_meshes`: detects silently corrupt procedural mesh data — [GitHub](https://github.com/satelliteoflove/godot-mcp).
  - **Partial**: GLB model inspect.
  - **New**: an explicit validator for degenerate tris, flipped winding, NaN or zero normals, bad skin weights and bone counts.
- `compare_screenshots` returns a changed-pixel bounding box; `likelyBlank` verdict with pixel stats; `render_movie` "is it blank / does it move" — [Beckett](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177), [Erodenn](https://raw.githubusercontent.com/Erodenn/godot-mcp-runtime/main/README.md).
  - **Partial**: `--diff` and scenario picture diffs.
  - **New**: bounding-box and blank/motion verdicts returned as text, so the agent doesn't need to look at the image.
- Screenshot from an arbitrary camera pose — Roblox `screen_capture(camera_position, look_at_position)` [schema]. Entity-cropped screenshot — `brp_extras_screenshot` [docs.rs](https://docs.rs/bevy_brp_mcp).
  - **Partial**: Relic has `shot` and `camera` in scenarios.
  - **New**: a one-call "shoot entity X from pose P" tool, and entity crops to cut image tokens.
- Image token economy: JPEG, small inline preview with full PNG on disk, and the 1 MB tool-result cap reported on Roblox [independent] — [DevForum](https://devforum.roblox.com/t/assistant-updates-mesh-generation-new-mcp-server-tools-screenshot-tool-and-more/4527258). **Check** whether Relic's shot tools inline full-size PNGs.
- Video with frame_times manifest for motion questions — Roblox `video_capture` [schema]. **Already have**: record/stop motion strips, anim_watch.

#### Errors, safety and tool ergonomics
- **Error echo**: engine errors raised during a call are attached to that call's response — Beckett [forum](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177). **New** unless Relic tools already append log errors.
- Before/after read-back on every write; refuse uncoercible values — Beckett (same source). **Partial**: GameSettings set and level edit.
- Atomic batch with rollback — `batch_execute` [TOOLS.md](https://raw.githubusercontent.com/hi-godot/godot-ai/main/docs/TOOLS.md). Undo-integrated AI edits — [Godot MCP Pro](https://github.com/youichi-uda/godot-mcp-pro). Dry-run-by-default destructive tools — gms-mcp `gm_safe_delete` [PyPI](https://pypi.org/project/gms-mcp/).
  - **New** for level edits: a multi-edit transaction plus editor undo integration.
- Tool-loading cost:
  - Unreal's 4 meta-tools [Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor).
  - Godot MCP Pro tiered modes 190/100/88/35 and a CLI `--help` mode [GitHub](https://github.com/youichi-uda/godot-mcp-pro).
  - PlayCanvas tool search, about 1k vs 43k tokens [README](https://cdn.jsdelivr.net/gh/playcanvas/editor-mcp-server@main/README.md).
  - godot-ai `<domain>_manage(op)` rollups [TOOLS.md](https://raw.githubusercontent.com/hi-godot/godot-ai/main/docs/TOOLS.md).
  - **Consider**: 62 tools is moderate. A Lite/Full profile or rollups would help when Relic tools share the context with Blender and Roblox servers.
- Cost-steering descriptions, e.g. "prefer screenshots; video only for motion" — Roblox [schema]. **Cheap win** for Relic's tool descriptions.
- Agent-filed feedback (`submit_feedback`) — [Roblox docs](https://create.roblox.com/docs/studio/mcp.md).
  - **New**: a `tool_feedback` tool that logs "this tool failed / was missing / took too many steps" to a file in the repo. It would build a gap backlog automatically.
- Agent-authored skills (`create_skill`/`edit_skill`) and "load skill first" guidance — Roblox [schema].
  - **Partial**: Relic has MCP prompts and the tips search.
  - **New**: letting the agent save a project recipe, e.g. "how to add a climbable", as a reusable prompt or resource.
- UI honesty (refuse clicks on covered or disabled controls and name the blocker), `ui_audit` (overlaps, clipped text, focus graph), `ui_snapshot` — [Beckett](https://forum.godotengine.org/t/beckett-zero-sidecar-mcp-server-for-godot-4-2-the-ai-sees-and-optionally-playtests-your-game/141177).
  - **New** if Relic's HUD and menus matter. Lower priority for a story game.
- Version-matched docs (`godot_docs`), addon version-skew detection (`godot_project`) — [GitHub](https://github.com/satelliteoflove/godot-mcp). **Low relevance**: Relic is a custom engine and code search covers it.

#### Generation (Roblox)
Source: Roblox [schema], [docs](https://create.roblox.com/docs/studio/mcp.md).
- Tools: `generate_scene` in a bounding box, `segment_mesh` into named parts, `generate_texture` re-texture in place, `auto_setup_avatar` auto-rig, and `generate_animation` text-to-animation.
- **Partial**: Relic has Blender run/build/render and pose sheets.
- **Transferable ideas**:
  - "Generate a set dressing inside this bounding box" through Blender scripts or level JSON. This must stay within the story-game rule: add just the thing asked for.
  - "Segment this mesh into named parts" to map Blender parts to IK rig bones.
- Text-to-animation clips don't fit Relic's procedural IK rig, which uses no clips.

### Inferences
Priority order for a story game with climbing, judged by impact relative to effort. This is the researcher's judgement.
1. Live step-until with a state digest inside the existing play session.
2. Placement and spatial audit using the flow field and real collision, returning rejection reasons.
3. Mesh/GLB validator and staged render probe, for the Blender pipeline.
4. Error echo and before/after read-back on every mutating tool.
5. `IMcpState` opt-in fields and a watch window.
6. A screenshot-from-pose / entity-crop tool, with JPEG previews and text verdicts (blank, changed bounding box).
7. Snapshot/restore branching.
8. Tool profiles or rollups, plus cost-steering descriptions.
9. A `tool_feedback` gap log.

Relic should **not** chase multiplayer testing, asset-store insertion, Open Cloud-style publishing, or text-to-animation.

The strongest independent evidence comes from users, not vendors:
- LLMs are weak at visual spatial questions (Babylon forum).
- Image size and cost limits bite (Roblox).

This supports giving agents **text-structured spatial relations and verdicts** over more screenshots.

### Gaps
- No controlled or independent study was found that measures how much any of these tools (placement validation, step-until, render_probe) improves agent success. All quantitative claims are vendor self-reports.
- It is not verified whether Relic's existing tools already do error echo, JPEG previews or before/after read-back. That needs checking against the Relic MCP source.
