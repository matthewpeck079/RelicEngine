# Unity and Unreal Engine MCP server tool inventories (as of late 2026), with gaps against Relic Engine's MCP

Research date: 2026-11-29. Fifteen sources were fetched or searched: GitHub READMEs, official Unity and Epic docs, PyPI and blog posts. Many repo pages show only a "(c) 2026" GitHub footer. That is the date the page was captured, not a release date. Release dates appear below only where a source states one.

## Q1. What tools do the Unity MCP servers expose? (official Unity, CoplayDev, akiojin, ozankasikci, signal-loop, emeryporter, IvanMurzak)

### Takeaway
Every Unity server covers the same core: scene and GameObject CRUD, components, assets and prefabs, materials and shaders, C# script create/edit/validate, reading the console, menu items, play mode, and running tests. The servers differ in four areas:
- **Execution:** live C# execution (`execute_code`, `csharp-exec`, `RunCommand`).
- **Safety:** scene checkpoints and diffs (emeryporter), Roslyn validation, compilation gates.
- **Discovery:** tool groups or tool search, so the agent doesn't need 50+ flat tools.
- **Breadth:** UI Toolkit/uGUI automation, input simulation, profiler and Frame Debugger, generated assets (image, audio and 3D through fal/Tripo/Meshy), and a runtime MCP inside a built game (IvanMurzak).

### Cited Findings

#### Unity official: Unity MCP, part of the Unity AI Assistant package `com.unity.ai.assistant`
- **Status:** Open beta. The blog post of May 11, 2026 says features "may change, be limited, or be discontinued without notice." — [Unity blog](https://unity.com/blog/unity-ai-mcp-how-to-get-started)
- **Version:** the docs are at 2.6.0-pre.1 (pre-release). The server needs Unity 6 or later. — [Unity MCP landing 2.6](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.6/manual/integration/unity-mcp-landing.html); [search summary of the Unity docs](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.0/manual/unity-mcp-overview.html)
- **Architecture:**
  - The AI client starts a relay binary (`~/.unity/relay/`, run with `--mcp`) over stdio.
  - The relay talks to the Editor's MCP bridge over IPC: named pipes on Windows, Unix sockets elsewhere.
  - Several clients can connect at once.
  - Direct connections need approval in Project Settings. AI Gateway connections are trusted automatically.
  - Tools can be switched on or off in the Unity MCP settings page.
  - Source: [Unity MCP overview 2.6](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.6/manual/integration/unity-mcp-overview.html)
- **Built-in tool classes in `Unity.AI.MCP.Editor.Tools`** (18 classes, from the v2.0 API reference; the current 2.6 list is visible only in the Editor):
  - ApplyTextEdits: small edits by URI.
  - CreateScript.
  - DeleteScript.
  - GetSHA: hash and metadata without the file contents.
  - ImportExternalModel: imports a model from outside the project and makes a scene object plus a prefab.
  - ManageAsset.
  - ManageEditor: editor state, tags and layers.
  - ManageGameObject: CRUD, find and components.
  - ManageMenuItem: execute, list and check menu items, with caching and search.
  - ManageScene: load, save, create and query the hierarchy.
  - ManageScript.
  - ManageScriptCapabilities: reports supported operations, limits and guards.
  - ManageShader.
  - ReadConsole: reads internal LogEntry through reflection.
  - ResourceTools: resource listing and reading exposed as tools, for clients without resource support.
  - RunCommand: compiles and runs C# through a validator.
  - ScriptApplyEdits: structured method- and class-level edits with anchor matching.
  - ValidateScript: returns diagnostics.
  - Source: [Unity.AI.MCP.Editor.Tools API 2.0](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.0/api/Unity.AI.MCP.Editor.Tools.html)
- **Tool names seen by the client** carry a prefix, for example `Unity_ReadConsole`. The blog groups tools into scene management, script editing, GameObject inspection (reading and writing component values) and build-settings inspection. — [Unity blog](https://unity.com/blog/unity-ai-mcp-how-to-get-started)
- **Example agent workflows from the blog:**
  - Create a named GameObject at a set position.
  - Find objects with missing components.
  - Write a camera-follow script and attach it.
  - Run an error-fix loop: read the console, read the script, write a fix, then read the console again to confirm.
  - Source: [Unity blog](https://unity.com/blog/unity-ai-mcp-how-to-get-started)
- **Custom tools:**
  - Attributes: `[McpTool(name, description)]` with `Title` and `Groups`; `[McpDescription]` for parameters, with `Required`, `EnumType` and `Default`; `[McpSchema]` and `[McpOutputSchema]` for hand-written schemas.
  - Interfaces: `IUnityMcpTool<T>` (typed, `ExecuteAsync`) and `IUnityMcpTool` (JObject).
  - Discovery: TypeCache scans at Editor start.
  - Runtime API: `McpToolRegistry.RegisterTool/UnregisterTool`, plus a `ToolsChanged` event (Added/Removed/Refreshed).
  - Source: [Register custom MCP tools 2.6](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.6/manual/integration/unity-mcp-tool-registration.html)

#### CoplayDev unity-mcp ("MCP for Unity")
- **Releases:** v10.3.0 on 2026-10-04; v10.2.0 on 2026-09-01; v10.1.0 and v10.0.2 on 2026-07-13. Supports Unity 2021.3 through 6.x, with a Python 3.10+ server run through uv. — [CoplayDev README](https://github.com/CoplayDev/unity-mcp)
- **Features:**
  - Multi-instance routing.
  - Tool groups, so a session can enable a subset.
  - Roslyn script validation.
  - A remote-hosted server with authentication.
  - Custom tools, including a `CustomTools/RoslynRuntimeCompilation` folder.
  - Source: [CoplayDev README](https://github.com/CoplayDev/unity-mcp)
- **Tool count conflict:** the README says 50 tool entrypoints; a Glama/search snippet says 47. — [README](https://github.com/CoplayDev/unity-mcp); [tool reference](https://coplaydev.github.io/unity-mcp/reference/tools)
- **Full catalogue of 50 tools in 10 groups** — [CoplayDev tool reference](https://coplaydev.github.io/unity-mcp/reference/tools):
  - **core (30)**
    - Scripts: `apply_text_edits`, `create_script`, `delete_script`, `find_in_file` (regex with line excerpts), `get_sha`, `manage_script` (legacy router), `manage_script_capabilities`, `script_apply_edits` (method- and class-level), `validate_script`.
    - Scene and objects: `find_gameobjects` (by name, tag, layer, component or path), `manage_gameobject`, `manage_components`, `manage_scene`, `manage_prefabs`, `manage_asset`, `manage_material`.
    - Rendering and physics: `manage_camera` (Cameras and Cinemachine); `manage_graphics` (volumes, post-processing, **light baking**, rendering stats, pipeline settings, URP renderer features); `manage_physics` (settings, collision matrix, physics materials, joints, **queries**, validation).
    - Project and editor: `manage_build` (builds, platform switch, build profiles); `manage_packages` (install, remove, embed, registries); `manage_editor`; `execute_menu_item`; `read_console` (read or clear); `refresh_unity` (asset DB refresh and recompile).
    - Session and plumbing: `manage_tools` (which tool groups are visible); `set_active_instance`; `batch_execute`; `execute_custom_tool`; `debug_request_context`.
  - **scripting_ext:** `execute_code` (arbitrary C# in the Editor); `manage_scriptable_object` (by SerializedObject property paths).
  - **testing:** `run_tests` (async, returns a job_id) and `get_test_job` (poll).
  - **profiling:** `manage_profiler` (Profiler sessions, counters, **memory snapshots**, **Frame Debugger**).
  - **animation:** `manage_animation` (Animators and AnimationClips); `manage_sprite` (slices sheets and builds an AnimatorController).
  - **ui:** `manage_ui` (UI Toolkit UXML, USS, UIDocument).
  - **vfx:** `manage_shader`, `manage_texture` (procedural textures), `manage_vfx` (ParticleSystem, VisualEffect, Line and Trail renderers).
  - **probuilder:** `manage_probuilder` (in-editor mesh modelling).
  - **docs:** `unity_docs` (fetches the official documentation); `unity_reflect` (inspects the live C# API by reflection).
  - **asset_gen (6):**
    - `blender_bridge`: talks to a running Blender that has the BlenderMCP addon.
    - `generate_audio`: SFX and music through fal.ai.
    - `generate_image`: through fal.ai or OpenRouter.
    - `generate_model`: through Tripo, Meshy or fal.
    - `import_model`: from Sketchfab.
    - `import_model_file`: local FBX, OBJ or glTF.

#### emeryporter UnityMCP (v3.0)
- **Architecture:**
  - A native Unity package with a C HTTP server that survives domain reloads. No Node or Python.
  - A **compilation gate** holds requests during recompiles, so the client sees a delay instead of a disconnect.
  - TLS with an API key for remote access.
  - **Safety hints per action** inside multi-action tools.
  - Custom tools, resources, prompts and recipes declared through C# attributes.
  - GPL-3.0; needs Unity 2022.3 or later.
  - The About text says "40+ tools" but the README lists 51.
  - Source: [emeryporter/UnityMCP](https://github.com/emeryporter/UnityMCP/)
- **Tools (51)** — [emeryporter/UnityMCP](https://github.com/emeryporter/UnityMCP/):
  - **Scene:** `create_scene`, `load_scene`, `save_scene`, `get_active_scene`, `get_scene_hierarchy`.
    - `describe_scene`: summarises the scene and flags issues.
    - **`manage_checkpoint`:** saves, lists, restores or **diffs** scene checkpoints.
    - `vision_capture`: Game or Scene view images.
  - **Objects and assets:** `manage_gameobject`, `find_gameobject`, `manage_component`, `manage_asset`, `manage_prefab` (prefab stages), `manage_material`, `manage_texture` (import settings), `manage_shader` (keywords), `manage_scriptable_object`, `manage_vfx`.
  - **Build and test:** `run_build`, `run_tests`.
  - **Editor:** `manage_playmode` (enter, exit, pause, **step**), `manage_selection`, `execute_menu_item`, `manage_editor`, `refresh_unity`, `focus_editor`, `manage_settings` (Project Settings and EditorPrefs).
  - **Console and profiling:** `read_console` (filtered, paginated), `run_profiler`.
  - **UI Toolkit automation:** `uitoolkit_query`, `uitoolkit_get_styles` (computed USS), `uitoolkit_click`, `uitoolkit_get_value`, `uitoolkit_set_value`, `uitoolkit_navigate`.
  - **Canvas uGUI:** `manage_canvas`, `manage_ui_element`, `inspect_ui`.
    - `build_ui`: builds a whole Canvas UI from JSON, with templates and anchors applied in bulk.
  - **Input:** `manage_input_actions` (CRUD on Input Action assets).
  - **Guides and diagnostics:**
    - `get_unity_guide`: workflow guidance and tool-chaining recipes.
    - **`diagnose_scene`:** missing references, shader issues, errors and **build readiness**.
  - **Export:** `export_scene` (unitypackage, **screenshot gallery** or report).
  - **Recipes:** `list_recipes`, `execute_recipe` (named scene recipes).
  - **Discovery and batching:**
    - `search_tools`.
    - `batch_execute`: runs one tool many times with **auto-checkpoints**.
  - **Debug:** `test_echo`, `test_add`, `test_unity_info`, `test_list_scenes`.
- **Resources (23 plus 6 templates)** — [emeryporter/UnityMCP](https://github.com/emeryporter/UnityMCP/):
  - Scene and editor: `scene://loaded`, `editor://state`, `editor://selection`, `editor://windows`, `editor://prefab_stage`, `editor://active_tool`.
  - Project settings: `project://info`, `project://tags`, `project://layers`, `project://player_settings`, `project://quality`, `project://physics`, `project://audio`, `project://input`, `project://rendering`.
  - Build and packages: `build://settings`, `packages://installed`.
  - Console, tests, profiler and menus: `console://summary`, `console://errors`, `tests://list`, `profiler://state`, `menu://items`.
  - UI: `ui://unitymcp/scene-preview.html`, an **HTML widget for inline scene previews**.
  - Templates: `scene://gameobject/{id}`, `scene://gameobject/{id}/components`, `scene://gameobject/{id}/component/{type}`, `tests://list/{mode}`, `animation://controller/{path}`, `assets://dependencies/{path}`.

#### ozankasikci unity-editor-mcp (Unity package 0.16.0)
- **Tools (63 in 11 categories)** — [ozankasikci/unity-editor-mcp](https://github.com/ozankasikci/unity-editor-mcp):
  - **System:** `ping`, `read_logs`, `refresh_assets`.
  - **GameObjects:** `create_gameobject`, `find_gameobject`, `modify_gameobject`, `delete_gameobject`, `get_hierarchy`.
  - **Components:** `add_component`, `remove_component`, `modify_component` (dot-path for nested fields), `list_components`, `get_component_types`.
  - **Scenes:** `create_scene`, `load_scene` (Single or Additive), `save_scene`, `list_scenes`, `get_scene_info`.
  - **Scene analysis:**
    - `get_gameobject_details`, `get_component_values`, `find_by_component`.
    - `analyze_scene_contents`: statistics and performance metrics.
    - `get_object_references`: maps references between objects.
  - **Assets:**
    - Prefabs: `create_prefab`, `modify_prefab`, `instantiate_prefab`, `open_prefab`, `exit_prefab_mode`, `save_prefab`.
    - Materials: `create_material`, `modify_material`.
    - Import and database: `manage_asset_import_settings` (presets and reimport), `manage_asset_database`.
    - **`analyze_asset_dependencies`:** dependents, circular references, **unused assets**, size impact.
  - **Scripts:** `create_script`, `read_script`, `update_script`, `delete_script` (checks dependencies first), `list_scripts`, `validate_script`.
  - **Play mode:** `play_game`, `pause_game`, `stop_game`, `get_editor_state`.
  - **UI automation:**
    - `find_ui_elements`, `click_ui_element`, `get_ui_element_state`, `set_ui_element_value`.
    - `simulate_ui_input`: multi-step interaction sequences.
  - **Editor operations:**
    - `execute_menu_item`, `clear_console`.
    - `enhanced_read_logs`: search and export.
    - `capture_screenshot`: Game or Scene view at a custom resolution.
    - **`analyze_screenshot`.**
  - **Editor control:**
    - `manage_tags`, `manage_layers`, `manage_selection`, `manage_windows`, `manage_tools`.
    - Compilation: `start_compilation_monitoring`, `stop_compilation_monitoring`, `get_compilation_state`, `wait_for_compilation`.
  - **Tests:** the 0.16.0 notes mention `run_tests` (now needs an explicit `testMode`), `get_test_results` and `cancel_tests`, but these are missing from the 63-tool list. The README contradicts itself here.
- **Distinctive plumbing** — [ozankasikci/unity-editor-mcp](https://github.com/ozankasikci/unity-editor-mcp):
  - Every Editor instance writes a registry entry, and the server auto-discovers among them.
  - A `doctor` command shows which instance would be chosen.
  - **Git-worktree-aware** matching fails with a `WORKTREE_MISMATCH` list instead of connecting to the wrong editor.
  - `ping` and `get_editor_state` answer from cached state even when the main thread is busy.
  - A named `MAIN_THREAD_STALLED` error replaces hanging until timeout.

#### akiojin unity-mcp-server (deprecated, moved to `akiojin/unity-cli`)
- **Scale and setup:**
  - "100+ tools."
  - Categories, switched by `UNITY_MCP_TOOL_INCLUDE_CATEGORIES`: `system`, `scene`, `gameobject`, `analysis`, `script`, `asset`, `ui`, `input`, `addressables`, `video`, `screenshot`, `profiler`.
  - Needs Unity 2020.3 or later and Node 18–24.
  - Source: [akiojin/unity-mcp-server](https://github.com/akiojin/unity-mcp-server)
- **Distinctive features:**
  - **Input simulation:** keyboard, mouse, gamepad and touch for play-mode tests, through the Input System.
  - Screenshots of the Game, Scene, Explorer and Window views, described as "deterministic."
  - Addressables group management and build automation.
  - A `video` capture category.
  - A code index that needs no `.sln`: a bundled C# LSP, with background indexing on worker threads. The README cites 128,040 files indexed.
  - Source: [akiojin/unity-mcp-server](https://github.com/akiojin/unity-mcp-server)
- **Named tools:**
  - `search_tools` (query, category and tag filters).
  - Code index: `build_index`, `update_index`, `find_symbol`, `get_symbols`, `find_refs` (paged with `startAfter` and a cursor), `search`.
  - `ping`, `create_gameobject`, `find_ui_elements`.
  - The full catalogue lives in `mcp-server/src/core/toolManifest.json`, which was not retrieved.
  - Source: [akiojin docs/tools.md](https://raw.githubusercontent.com/akiojin/unity-mcp-server/main/docs/tools.md)

#### IvanMurzak Unity-MCP ("AI Game Developer")
- **Tools:**
  - Uses a query language (RQL) instead of many CRUD tools: `rql-query` reads scenes, objects, assets, console and editor state; `rql-mutate` changes them; `rql-schema` describes what can be queried.
  - `csharp-exec`: Roslyn-compiled C# in the Editor.
  - `tests-run`: EditMode and PlayMode.
  - `screenshot-isolated`: an isolated view of the scene or a model.
  - `package-*` and `assetstore-*` tool families.
  - `unity-tool-list`.
  - Source: [IvanMurzak/Unity-MCP](https://github.com/IvanMurzak/Unity-MCP)
- **Distinctive features:**
  - **Opt-in runtime MCP inside a compiled game** (`UNITY_MCP_RUNTIME`), for NPC logic and live debugging.
  - A single `[AiTool]` attribute makes any method a tool.
  - Can **auto-generate agent Skills** as an alternative to MCP.
  - CI runs on Unity 2022.3, 6000.0, 6000.3 and 6000.6.
  - Other listings claim "70+ built-in tools."
  - Source: [IvanMurzak/Unity-MCP](https://github.com/IvanMurzak/Unity-MCP)

#### Signal-Loop UnityCodeMCPServer and Loop4UnityMCPServer (search snippets only; not fetched)
- **UnityCodeMCPServer:**
  - Core tool: `execute_csharp_script_in_unity_editor`.
  - Play and log tools: `enter_play_mode`, `play_unity_game`, `read_unity_console_logs`, `exit_play_mode`.
  - STDIO through a uv Python bridge, or Streamable HTTP on port 3001.
  - Ships **skill Markdown files** to install into `.claude/skills/` and similar folders.
  - Source: [mcpservers.org listing](https://mcpservers.org/servers/signal-loop/unitycodemcpserver)
- **Loop4UnityMCPServer:** an extensible sibling that supports added tools, async tools, resources and prompts. — [GitHub (search snippet)](https://github.com/signal-loop/loop4unitymcpserver)

### Inferences
- In Unity, the common model is "one `manage_X` tool with an `action` parameter" (CoplayDev, emeryporter, Unity official). It keeps the tool count near 50 and still covers hundreds of operations. IvanMurzak goes further: three RQL tools plus code execution.
- An arbitrary-code tool (`execute_code`, `csharp-exec`, `RunCommand`, `execute_csharp_script_in_unity_editor`) appears in at least four of the seven Unity servers. Agents treat it as the fallback when no dedicated tool exists.
- Long-running work (tests, builds, profiling) is handled asynchronously with job ids and polling (CoplayDev `run_tests` + `get_test_job`, emeryporter `run_build`/`run_tests` job status).

### Gaps
- The current (2.6-pre) list of Unity's official tools couldn't be retrieved. The docs say it is shown only in the Editor's Unity MCP settings page, so the 18-class list is from v2.0.
- akiojin's full tool list (`toolManifest.json`) and its successor `unity-cli` were not fetched.
- IvanMurzak's full `docs/default-mcp-tools.md` wasn't readable through Glama, and no runtime tool names were found.
- The signal-loop facts come from search snippets only.
- CoplayDev's MCP resources page (`/reference/resources`) was not fetched.

## Q2. What do the Unreal MCP servers expose? (Epic official, chir24, flopperam, UECortex, unreal-engine-mcp)

### Takeaway
- **Epic's official Unreal MCP** (experimental, shipped with UE 5.8) is a framework plus default toolsets, not one fixed list. Clients see four meta-tools (`list_toolsets`, `describe_toolsets`, `describe_tools`, `call_tool`) and find the rest lazily. Toolsets include NavMesh, Scene Capture, Console, Widget Finder, Perf and Input, and these are callable at runtime. File import, Sequencer, PCG and Widget Blueprint subsystems are exposed too.
- **The community servers** go much wider: Blueprint graph editing, AnimBP state machines, Niagara, PCG, GAS, landscape and foliage, Sequencer, MetaSounds, World Partition and HLOD, Geometry Script LODs, Movie Render Queue, and PIE test harnesses with assertions.
- **chir24** stands out for safety design: a single gateway tool, consent grants and change receipts.

### Cited Findings

#### Epic official: Unreal MCP plugin + Toolset Registry + All Toolsets / Editor Tools
- **Status:** experimental ("APIs and data formats may change at any time"). The doc page fetched is the UE 5.9 version. — [Epic docs: Unreal MCP in Unreal Editor](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
- **5.8 ship:** UE 5.8 shipped on June 17 with experimental MCP support. This comes from secondary coverage, not Epic's docs. — [cryptobriefing](https://cryptobriefing.com/unreal-engine-5-8-mcp-server-support/)
- **UEFN:** Epic's forum post says the plugin is now available in UEFN. — [Unreal forums](https://forums.unrealengine.com/t/unreal-mcp-is-now-available-in-uefn/2745278)
- **Setup:** enable the Unreal MCP, Toolset Registry and Editor Tools plugins. — [Unreal forums (search snippet)](https://forums.unrealengine.com/t/unreal-mcp-is-now-available-in-uefn/2745278)
- **Architecture** — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor):
  - The server is embedded in the editor at `http://127.0.0.1:8000/mcp`, over Streamable HTTP or SSE only (no stdio).
  - Tool calls run one at a time on the game thread.
  - Tools and Resources are supported, but no resource providers ship. Prompts are not supported.
  - Loopback only, with an Origin allow-list and no authentication.
  - **Tool search is on by default.** `tools/list` returns only `list_toolsets`, `describe_toolsets`, `describe_tools` and `call_tool`.
- **Defining tools** — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor):
  - **C++:** subclass `UToolsetDefinition` and mark functions `UFUNCTION(meta=(AICallable))`.
  - **Python:** subclass `unreal.ToolsetDefinition` with `@toolset_registry.tool_call`.
  - **Blueprint/subsystems:** implement `IToolsetProvider`.
  - **Dynamic:** `IModelContextProtocolTool` for schemas known only at runtime.
  - **Metadata:** `AIRuntimeCallable` (usable in cooked builds); `AIAccessMode` = Read, Write or Execute, mapped to MCP `readOnlyHint`; `AIIgnore`.
  - **Dispatch:** static by default, or instance dispatch to act on an object.
- **Named toolsets and tools** — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor):
  - **Editor:** `EditorToolset.ObjectToolset`; `EditorToolset.MaterialInstanceToolset`; `EditorToolset.EditorAppToolset` (`ExitEditor`, with a restart and `bDiscardUnsavedChanges`); an EditorToolset placing-actors **skill** (guidance on snapping objects to the ground).
  - **Skills:** `AgentSkillToolset` (`GetSkills`, `CreateSkill`, `UpdateSkill`, so the agent can write its own skills at runtime).
  - **GAS:** `GASToolsets.AttributeSetToolset` (experimental, off by default).
  - **File import:** Sound Waves, Textures, Static and Skeletal Meshes, Data Tables, Curve Tables and **String Tables**, with `bReplaceExisting` and `bSave`.
  - **Runtime-callable toolsets:** **NavMesh, Scene Capture, Console, Widget Finder, Perf (CSV, GPU profiler, Stats), Input.**
  - **Editor subsystems as toolsets:** `LevelSequenceEditorSubsystem` (Sequencer), `PCGEditorSubsystem`, `WidgetBlueprintEditorSubsystem`.
  - **Capabilities named in the overview** (no tool names given): build Blueprints and Widget Blueprints, author materials, MetaSounds, PCG, Niagara, run automation tests, inspect Slate.
  - **Media output:** a "Dump Media To Disk" option writes image and audio results to `Saved/ModelContextProtocol/`.
- **Clients:**
  - `ModelContextProtocol.GenerateClientConfig` writes `.mcp.json` (or `.codex/config.toml`) for Claude Code, Codex, Cursor, Gemini and VS Code Copilot.
  - An in-editor **Unreal Assistant panel** hosts ACP agents (Claude Code, Codex, Cursor, OpenCode).
  - Multiple editors need one port each.
  - Source: [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)

#### chir24 unreal_mcp (EngineWire; v0.6.0 stable; UE 5.0–5.8)
- **Gateway design:** clients see **one tool, `unreal`**, with four operations — [chir24/unreal_mcp](https://github.com/chir24/unreal_mcp):
  - `search`: 2–4 plain words in, capabilities out, each with a ready-to-send `nextCall`.
  - `describe`: parameters, schemas, an example, and any **required consent grant**.
  - `execute`: returns data plus a **change receipt**.
  - `configure`: enables or disables internal tool groups.
  - The previous release, 0.5.30, exposed 23 separate tools instead.
- **Safety and transport:**
  - Strict parameters, **consent grants for destructive operations**, and **path gating** (`/Game`, `/Engine`, `/Script`, `/Temp`, `/Niagara`).
  - Native Streamable HTTP with a capability-token header, or a Node stdio proxy.
  - Loopback only.
  - Capability counts conflict: "over 400" in the header, "over 450" in the body.
  - Source: [chir24/unreal_mcp](https://github.com/chir24/unreal_mcp)
- **23 internal tools** — [chir24/unreal_mcp](https://github.com/chir24/unreal_mcp):
  - **Core:**
    - `manage_asset`: materials and material graphs, textures, data tables, structs, enums, **source control**.
    - `manage_blueprint`: components, variables, event graphs, UMG widgets, bindings, **widget animations**.
    - `control_actor`: includes **placement audits**.
    - `control_editor`: **PIE, synthetic input, screenshots, viewport camera, undo**, editor preferences.
    - `manage_level`: stream, import and export levels; world settings; **lighting builds**.
    - `system_control`: console, logs, project settings, **profiling, builds/packaging, tests, Python**.
    - `inspect`: read and write any UObject property.
    - `manage_tools`.
  - **World:**
    - `build_environment`: landscape, foliage, lights and sky, water, **weather**, splines, procedural terrain.
    - `manage_level_structure`: sublevels, World Partition, streaming, data layers, **HLOD**, volumes.
    - `manage_geometry`: Geometry Script meshes, booleans, UVs, collision, **LODs**, subdivision.
    - `manage_pcg`.
  - **Gameplay:**
    - `animation_physics`: AnimBPs, blend spaces, montages, skeletons, **Control Rig, IK**, ragdolls, cloth, vehicles.
    - `manage_character`: includes MetaHuman.
    - `manage_combat`: weapons, projectiles, hit detection.
    - `manage_effect`: Niagara, plus debug shapes.
    - `manage_gas`.
    - `manage_ai`: **Behavior Trees, EQS, State Trees, Smart Objects**, perception, **navmesh**.
    - `manage_inventory`: items, loot tables, crafting.
    - `manage_interaction`: doors and interactables.
  - **Utility:**
    - `manage_audio`: Sound Cues, MetaSounds, attenuation, mixes.
    - **`manage_sequence`:** Level Sequences, **Movie Render Queue**, media, **Take Recorder, replays**.
    - `manage_networking`: replication, RPCs, sessions, Enhanced Input.

#### flopperam unreal-engine-mcp (now owned by Aura; UE 5.5+)
- **Two servers with no shared code:** a hosted "Flop MCP" at `agent.flopperam.com/mcp` with 58 tool names, and an open-source local server with 42 tools (Python 3.12 + C++ plugin). — [flopperam/unreal-engine-mcp](https://github.com/flopperam/unreal-engine-mcp)
- **Hosted server tools** — [flopperam/unreal-engine-mcp](https://github.com/flopperam/unreal-engine-mcp):
  - **Blueprint authoring:** `bp_create`, `bp_class`, `bp_variable`, `bp_component`, `bp_graph`, `bp_nodes`, `bp_wire`, `bp_input`, `bp_commit`, `bp_author`, **`bp_dry_run`**, `bp_skills`. About 40 node types, with compile and verify steps.
  - **Blueprint inspection:** `bp_brief`, `bp_inspect`, `bp_export` (GraphSpec JSON).
  - **Scene and level:** `scene_query`, `scene_brief`, `scene_compose` (declarative spawn, modify and delete), `actor_inspect`, `level_inspect`, `search_assets`, **`asset_references`** (dependency graphs), `project_context`.
  - **Materials:** `material_inspect`, `material_edit`.
  - **VFX and destruction:** `niagara_inspect`, `niagara_edit`, `niagara_script_edit`, `chaos_edit`.
  - **Animation:** `animation_inspect`, `animation_edit`, `animation_graph_edit`, `ik_rig_edit`, `ik_retarget`.
  - **UI:** `widget_inspect`, `widget_edit`.
  - **AI and gameplay:** `behavior_tree`, `gas_edit`, `tag_registry_edit`.
  - **Terrain:** `landscape_inspect`, `landscape_edit`, `foliage_inspect`, `foliage_edit`.
  - **Cinematics and audio:** **`sequencer_edit`**, `metasound_edit`, `sound_asset_edit`.
  - **Procedural:** `pcg_graph_edit`.
  - **Data:** `asset_factory` (enums, structs, DataTables, DataAssets, Enhanced Input).
  - **Editor and diagnostics:** `editor_actions` (undo/redo), `editor_log`, **`performance_audit`**, `window_capture`, `cpp_source` (with Live Coding).
  - **Runtime verification:** **`pie_test_bp`, `pie_test_scene`**, PIE test harnesses with 30+ assertion types.
  - **Execution and docs:** `python_execution`, **`unreal_api`** (API lookup), `skills` (on-demand workflow docs).
- **Local server tools** — [flopperam/unreal-engine-mcp](https://github.com/flopperam/unreal-engine-mcp):
  - **Blueprint graphs:** `add_node`, `connect_nodes`, `delete_node`, `set_node_property`, `create_variable`, `set_blueprint_variable_properties`, `create_function`, `add_function_input`, `add_function_output`, `delete_function`, `rename_function`.
  - **Blueprint analysis:** `read_blueprint_content`, `analyze_blueprint_graph`, `get_blueprint_variable_details`, `get_blueprint_function_details`.
  - **Procedural world-building macros:** `create_town`, `construct_house`, `construct_mansion`, `create_tower`, `create_arch`, `create_staircase`, `create_castle_fortress`, `create_suspension_bridge`, `create_aqueduct`, `create_maze`, `create_pyramid`, `create_wall`.
  - **Physics and materials:** `spawn_physics_blueprint_actor`, `set_physics_properties`, `get_available_materials`, `apply_material_to_actor`, `apply_material_to_blueprint`, `set_mesh_material_color`.
  - **Blueprint system:** `create_blueprint`, `compile_blueprint`, `add_component_to_blueprint`, `set_static_mesh_properties`.
  - **Actors:** `get_actors_in_level`, `find_actors_by_name`, `delete_actor`, `set_actor_transform`, `get_actor_material_info`.

#### UECortex (ashd-007; native plugin; HTTP+SSE on localhost:8737; UE 5.4–5.8)
- **Scale:** claims 169 tools in 17 categories. The README shows 16 section headings. — [ashd-007/uecortex](https://github.com/ashd-007/uecortex)
- **Loading and safety:**
  - Toolsets load only when their plugin is on: PCG, GAS and IK Retarget.
  - Fab responses carry a "CONSENT REQUIRED" notice before any purchase.
  - Source: [ashd-007/uecortex](https://github.com/ashd-007/uecortex)
- **Tools by category** — [ashd-007/uecortex](https://github.com/ashd-007/uecortex):
  - **Meta:** `list_tool_groups`.
  - **Level and actors:**
    - `actor_spawn`, **`actor_spawn_on_surface`** (snapped to the surface below a point), `actor_delete`, `actor_duplicate`, `actor_set_transform`, `actor_set_property`, `actor_get_properties`, `actor_get_selected`, `actor_list`, `actor_find_by_name`.
    - `level_get_info`, **`line_trace`** (raycast query), `viewport_focus`, `viewport_set_camera`, `console_command`.
  - **Blueprints (18):** `blueprint_create`, `blueprint_add_component`, `blueprint_set_component_property`, `blueprint_set_cdo_property`, `blueprint_set_inherited_component_property`, `blueprint_add_variable`, `blueprint_set_variable`, `blueprint_add_function`, `blueprint_add_event_node`, `blueprint_add_function_call`, `blueprint_connect_pins`, `blueprint_compile`, `blueprint_get_graph`, `blueprint_find_node`, `blueprint_set_node_property`, `blueprint_spawn_in_level`, `blueprint_create_input_action`, `blueprint_add_gamemode`.
  - **C++ code generation:**
    - Class generators: `cpp_create_actor`, `cpp_create_component`, `cpp_create_interface`, `cpp_create_gas_ability`, `cpp_create_gas_effect`, `cpp_create_attribute_set`.
    - Edits and queries: `cpp_add_include`, `cpp_add_uproperty`, `cpp_add_ufunction`, `cpp_get_class_info`.
    - Builds: `cpp_hot_reload`, `cpp_run_ubt`.
  - **Rendering and materials:**
    - Lumen and Nanite: `render_set_lumen`, `render_get_lumen_settings`, `render_set_nanite`, `render_get_nanite_settings`.
    - Lighting and atmosphere: `render_set_shadows`, `render_set_post_process`, `render_get_post_process`, `render_set_fog`, `render_set_sky_atmosphere`, `render_set_sky_light`, `render_set_ambient_occlusion`.
    - Materials: `render_get_materials`, `render_set_material`, `render_set_material_param`, `render_create_material_instance`.
  - **Splines and volumes:** `spline_create`, `spline_add_point`, `spline_modify_point`, `spline_query`, `spline_attach_mesh`, `volume_create` (trigger, blocking or post-process), `volume_set_properties`.
  - **PCG (14):**
    - Graph editing: `pcg_create_graph`, `pcg_add_node`, `pcg_connect_pins`, `pcg_disconnect_pins`, `pcg_get_graph`, `pcg_create_attribute_node`, `pcg_create_subgraph`.
    - Parameters and node types: `pcg_get_node_params`, `pcg_set_node_param`, `pcg_set_graph_param`, `pcg_list_node_types`.
    - Running and placing: `pcg_execute_graph`, `pcg_place_volume`, `pcg_place_seed_actor`.
  - **GAS (12):**
    - Abilities: `gas_add_ability_component`, `gas_grant_ability`, `gas_revoke_ability`, `gas_get_abilities`.
    - Effects and attributes: `gas_apply_effect`, `gas_get_active_effects`, `gas_get_attributes`, `gas_set_attribute`.
    - Tags: `gas_add_gameplay_tag`, `gas_remove_gameplay_tag`, `gas_get_gameplay_tags`, `gas_list_registered_tags`.
  - **Niagara (8):** `niagara_list_systems`, `niagara_create_system`, `niagara_list_emitters`, `niagara_get_parameters`, `niagara_set_parameter`, `niagara_spawn_component`, `niagara_activate_component`, `niagara_set_component_parameter`.
  - **Animation:**
    - Inspection: `anim_list_skeletons`, `anim_list_skeletal_meshes`, `anim_list_anim_blueprints`, `anim_list_sequences`, `anim_get_skeleton_bones`, `anim_get_anim_graph`.
    - AnimBP building: `anim_create_anim_blueprint`, `anim_add_state_machine`, `anim_add_state`, `anim_set_state_animation`, `anim_add_transition`, `anim_set_transition_condition`, `anim_set_entry_state`, `anim_compile_anim_blueprint`, **`anim_create_locomotion_setup`** (a whole locomotion setup in one call).
    - IK retargeting: `ik_rig_assign_mesh`, `ik_rig_set_retarget_root`, `ik_rig_add_retarget_chain`, `ik_rig_remove_retarget_chain`, `ik_retarget_create`, `anim_retarget_batch`.
    - Maintenance: `skeleton_fix_broken_references`.
  - **UMG (10):** `umg_list_widgets`, `umg_create_widget`, `umg_get_widget_tree`, `umg_add_widget`, `umg_set_text`, `umg_set_canvas_slot`, `umg_set_anchor`, `umg_set_visibility`, `umg_add_variable`, `umg_compile_widget`.
  - **Sequencer (10):** `seq_create`, `seq_list`, `seq_get_info`, `seq_set_playback_range`, `seq_add_actor_binding`, `seq_add_transform_track`, `seq_add_keyframe`, **`seq_add_camera_cut`**, `seq_add_spawnable_camera`, `seq_add_visibility_track`.
  - **Assets (11):** `asset_list`, `asset_get_info`, `asset_get_references`, `asset_get_dependencies`, `asset_move`, `asset_copy`, `asset_delete`, `asset_create_folder`, `asset_list_redirectors`, `asset_fix_redirectors`, `asset_migrate`.
  - **Viewport and input:** `viewport_capture` (PNG), **`editor_input`** (simulated mouse and keyboard).
  - **Fab:** `fab_login_status`, `fab_search`, `fab_get_asset`.
  - **Python and dynamic tools:**
    - Running code: `python_exec`, `python_exec_file`, `python_check`, `python_set_var`, `python_get_var`, `python_list_scripts`.
    - Dynamic tools: **`python_register_tool`, `python_unregister_tool`, `python_list_dynamic_tools`, `python_reload_tools_from_file`**. New MCP tools can be registered at runtime with no recompile; they take `_mcp_params` and return `_mcp_result`.
  - **Not covered:** PIE control, profiling and tests are not mentioned.

#### unreal-engine-mcp (PyPI; v0.10.0, released 2026-07-31)
- **Architecture:**
  - Stdio MCP. A local layer handles processes and HTTP.
  - An editor layer runs **Python inside the editor through the Remote Control API (port 30010)**, using native Python remote execution first and HTTP as a fallback.
  - **No C++ plugin to compile.**
  - 162 tools, 5 resources and 435 tests are claimed.
  - Source: [PyPI unreal-engine-mcp](https://pypi.org/project/unreal-engine-mcp/)
- **Named tools** — [PyPI unreal-engine-mcp](https://pypi.org/project/unreal-engine-mcp/):
  - **Projects:** `ue_engine_list`; `ue_project_create` (writes a `.uproject` with plugins and a startup script).
  - **Editor lifecycle:** `ue_editor_open` (waits for the bridge), `ue_editor_close`, `ue_status` (transport and capabilities).
  - **C++ and builds:** `ue_cpp_class_create` (creates the whole module if needed); `ue_build_start` and `ue_build_status` (background compile); `ue_live_compile` (Live Coding).
  - **Blueprints:** `ue_reparent_blueprint`; `ue_add_variable` (per-variable replication).
  - **Materials:** `ue_create_material` (node graph wiring).
  - **Feedback:** `ue_screenshot`.
- **Areas without named tools:**
  - Packaging through `RunUAT BuildCookRun`, with phase reports.
  - glb, gltf, fbx and wav import.
  - Actor spawn, move and delete.
  - Multi-client PIE.
  - MetaSounds and Sound Cues.
  - **Free asset downloads from Poly Haven, ambientCG and Kenney.**
  - Source: [PyPI unreal-engine-mcp](https://pypi.org/project/unreal-engine-mcp/)
- **Limitation:** Blueprint graphs can't be authored from Python, so logic goes into a C++ parent class. — [PyPI unreal-engine-mcp](https://pypi.org/project/unreal-engine-mcp/)

### Inferences
- Unreal servers separate into three design camps:
  - **(a) Fine-grained tools:** UECortex has about 169 tools; flopperam's local server has 42.
  - **(b) Routed `manage_X`/gateway tools:** chir24 has 1 tool over 23 internal ones.
  - **(c) Framework plus lazy discovery:** Epic exposes 4 meta-tools.
  - The newest designs (Epic, chir24 0.6.0) both hide the full catalogue behind search/describe/call.
- Blueprint graph editing (add node, connect pins, compile, export graph JSON) is the Unreal-specific feature behind the most tools. In engines that use plain code, like Relic, it maps to code editing.

### Gaps
- Epic's per-toolset tool names (NavMesh, Perf, Input, Scene Capture, Widget Finder, Sequencer subsystem functions) are not listed on the doc page. They are only discoverable at runtime through `list_toolsets`.
- chir24's generated Action Reference (per-action list) was not fetched.
- UECortex's 17th category could not be confirmed.
- Not fetched, though they turned up in search:
  - StraySpark Unreal MCP Server (vendor claims of "200+" and "400+" tools; [forum](https://forums.unrealengine.com/t/strayspark-unreal-mcp-server-200-ai-tools-for-ue5-editor-automation-via-mcp/2707474)).
  - db-lyon ue-mcp ([README](https://raw.githubusercontent.com/db-lyon/ue-mcp/main/README.md)).
  - VibeUE ([forum](https://forums.unrealengine.com/t/buckley603-vibeue-5-8/2731146)).
  - IvanMurzak Unreal-MCP ([README](https://raw.githubusercontent.com/IvanMurzak/Unreal-MCP/main/README.md)).
  - UEMCP (atomantic).
  - unrealmcp (PyPI).

## Q3. Which capabilities are table stakes and which are unique? And what does Relic's MCP lack?

### Takeaway
- **Table stakes**, found in nearly every server: scene and actor CRUD, components and properties, asset management, materials, script create/edit/validate, console/log reading, menu or console commands, play mode, screenshots, test runs, and build.
- **Common but not universal:** arbitrary-code execution, tool grouping or search, profiler hooks, prefab handling, UI widget authoring, and multi-instance routing.
- **Unique:**
  - Checkpoint and diff (emeryporter).
  - Consent grants and change receipts (chir24).
  - Runtime tool registration (UECortex, Epic, Unity).
  - Agent-written skills (Epic `AgentSkillToolset`).
  - PIE assertion harnesses (flopperam).
  - Runtime MCP in shipped builds (IvanMurzak, Epic `AIRuntimeCallable`).
  - Generated and marketplace assets (CoplayDev, UECortex Fab, unreal-engine-mcp Poly Haven).
  - Worktree-aware routing (ozankasikci).
  - Scene-preview HTML widget resources (emeryporter).
- None of the surveyed servers offers deterministic replay, flow-field or RL bots, feel auto-tuning, a sound synth lab, or turn-based "agent plays the game" sessions. These are Relic's differentiators. The likely gaps are cinematics authoring, live code execution in a running game, checkpoints, lazy tool discovery, UI/HUD automation, raycast queries and dependency graphs.

### Cited Findings

#### Capability matrix ("Y" = documented in the sources fetched)

| Capability | Unity official | CoplayDev | emeryporter | ozankasikci | akiojin | IvanMurzak | Epic | chir24 | flopperam | UECortex | ue-mcp (PyPI) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Scene/actor CRUD + hierarchy | Y | Y | Y | Y | Y | Y (RQL) | Y (Object toolset) | Y | Y | Y | Y |
| Component/property read and write | Y | Y | Y | Y | ? | Y | Y | Y (`inspect`) | Y | Y | ? |
| Script create/edit/validate | Y | Y | – | Y | Y (code index) | – | – | – | Y (`cpp_source`) | Y (C++ gen) | Y |
| Arbitrary code execution | Y (`RunCommand`) | Y (`execute_code`) | – | – | ? | Y (`csharp-exec`) | Python toolsets | Y (Python) | Y | Y (`python_exec`) | Y (Python) |
| Console/log read | Y | Y | Y | Y | Y | Y | Y (Console) | Y | Y | Y (`console_command`) | ? |
| Menu/console command | Y | Y | Y | Y | ? | ? | Y | Y | ? | Y | ? |
| Play mode / PIE control | ? | Y (`manage_editor`) | Y (incl. step) | Y | Y | ? | ? | Y | Y (PIE tests) | ? | Y (multi-client PIE) |
| Input simulation | – | – | – | Y (UI input) | Y (kbd/mouse/pad/touch) | ? | Y (Input) | Y | ? | Y (`editor_input`) | – |
| Screenshots | – | – | Y | Y (+analyze) | Y (+video) | Y | Y (Scene Capture) | Y | Y | Y | Y |
| Tests | – | Y (async jobs) | Y | Y | ? | Y | Y (automation) | Y | Y (30+ assertion types) | – | ? |
| Profiler/perf | – | Y (+memory, Frame Debugger) | Y | Y (scene metrics) | Y | ? | Y (CSV/GPU/Stats) | Y | Y (`performance_audit`) | – | – |
| Build/package | – | Y | Y | – | Y (Addressables) | – | ? | Y | ? | Y (UBT) | Y (RunUAT) |
| Packages/marketplace | – | Y (packages, Sketchfab) | – | – | – | Y (Asset Store) | – | – | – | Y (Fab) | Y (Poly Haven etc.) |
| Generative assets | – | Y (image/audio/3D) | – | – | – | – | – | – | – | – | – |
| Materials/shaders | Y (shader) | Y | Y | Y | ? | ? | Y (MaterialInstance) | Y | Y | Y | Y |
| Lighting/post/bake | – | Y (light baking) | – | – | – | – | ? | Y (lighting builds) | – | Y (Lumen, fog, sky, shadows) | – |
| Animation | – | Y | Y (controller resource) | – | – | – | – | Y (Control Rig, IK) | Y (IK retarget) | Y (AnimBP + retarget) | – |
| Cinematics/sequencer | – | (Cinemachine camera) | – | – | – | – | Y (LevelSequence subsystem) | Y (MRQ, Take Recorder) | Y | Y (10 tools) | – |
| UI authoring/automation | – | Y (UI Toolkit) | Y (UI Toolkit + uGUI) | Y (UI automation) | Y (ui) | – | Y (Widget BP, Widget Finder) | Y (UMG) | Y | Y (UMG) | – |
| AI/navmesh/BT | – | – | – | – | – | – | Y (NavMesh) | Y (BT, EQS, StateTree) | Y (BT) | – | – |
| Physics queries/raycast | – | Y (queries) | – | – | – | – | – | ? | – | Y (`line_trace`) | – |
| Asset dependency graph | – | – | Y (resource) | Y (+unused) | – | – | – | – | Y | Y | – |
| Scene checkpoint/diff | – | – | Y | – | – | – | – | Y (change receipts) | – | – | – |
| Tool groups/search | Y (enable/disable) | Y (groups) | Y (`search_tools`) | – | Y (`search_tools`) | Y (`unity-tool-list`) | Y (4 meta-tools) | Y (gateway) | – | Y (`list_tool_groups`) | – |
| Runtime tool registration | Y (`RegisterTool`) | Y (custom tools) | Y (attributes) | – | – | Y (`[AiTool]`) | Y (`IModelContextProtocolTool`) | – | – | Y (`python_register_tool`) | – |
| Skills/recipes/guides | – | (skill file in repo) | Y (recipes + guide) | – | – | Y (auto-generated skills) | Y (`AgentSkillToolset`) | – | Y (`skills`, `bp_skills`) | – | – |
| Docs/API reflection | – | Y (`unity_docs`, `unity_reflect`) | – | – | – | – | – | – | Y (`unreal_api`) | Y (`cpp_get_class_info`) | – |
| Multi-instance routing | Y (several clients) | Y | – | Y (worktree-aware) | – | – | Y (port per editor) | – | – | – | – |
| Safety annotations/consent | Y (connection approval) | – | Y (per-action hints) | Y (dependency check on delete) | – | – | Y (`AIAccessMode` -> `readOnlyHint`) | Y (consent grants, path gating) | Y (`bp_dry_run`) | Y (Fab consent) | – |

Sources for the matrix: [Unity API](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.0/api/Unity.AI.MCP.Editor.Tools.html), [Unity registration](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.6/manual/integration/unity-mcp-tool-registration.html), [CoplayDev tools](https://coplaydev.github.io/unity-mcp/reference/tools), [emeryporter](https://github.com/emeryporter/UnityMCP/), [ozankasikci](https://github.com/ozankasikci/unity-editor-mcp), [akiojin](https://github.com/akiojin/unity-mcp-server), [IvanMurzak](https://github.com/IvanMurzak/Unity-MCP), [Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor), [chir24](https://github.com/chir24/unreal_mcp), [flopperam](https://github.com/flopperam/unreal-engine-mcp), [UECortex](https://github.com/ashd-007/uecortex), [PyPI unreal-engine-mcp](https://pypi.org/project/unreal-engine-mcp/). "?" means not stated in the fetched pages, and "–" means not found. A "?" or "–" is not proof that a capability is absent.

#### Ideas worth copying, with how agents use them
- **Lazy tool discovery.** Epic's `tools/list` returns only `list_toolsets`, `describe_toolsets`, `describe_tools` and `call_tool`. The agent searches, then describes, then calls, which saves context on large catalogues. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
  - chir24 `search` returns a ready-to-send `nextCall`. — [chir24](https://github.com/chir24/unreal_mcp)
  - akiojin and emeryporter both have `search_tools`. — [akiojin](https://github.com/akiojin/unity-mcp-server), [emeryporter](https://github.com/emeryporter/UnityMCP/)
- **Checkpoints before destructive edits.** emeryporter `manage_checkpoint` saves, restores and diffs scene state. Its `batch_execute` takes checkpoints automatically. — [emeryporter](https://github.com/emeryporter/UnityMCP/)
- **Consent grants and change receipts.** chir24's `describe` names the consent grant a call needs, and `execute` returns a receipt of what changed. — [chir24](https://github.com/chir24/unreal_mcp)
- **Dry runs.** flopperam `bp_dry_run` checks a Blueprint before `bp_commit`. — [flopperam](https://github.com/flopperam/unreal-engine-mcp)
- **Agent-authored skills and tools at runtime.**
  - Epic `AgentSkillToolset` has `CreateSkill` and `UpdateSkill`. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
  - UECortex `python_register_tool` adds a tool at runtime. — [UECortex](https://github.com/ashd-007/uecortex)
  - Unity `McpToolRegistry.RegisterTool` plus a `ToolsChanged` event. — [Unity docs](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.6/manual/integration/unity-mcp-tool-registration.html)
- **Read/Write/Execute access annotations** that map to MCP `readOnlyHint`. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
- **Compilation gate and main-thread-stall errors.** Requests wait during recompiles instead of failing. — [emeryporter](https://github.com/emeryporter/UnityMCP/); [ozankasikci](https://github.com/ozankasikci/unity-editor-mcp)
- **Scene diagnosis for build readiness.** `diagnose_scene` reports missing references, shader issues and errors. — [emeryporter](https://github.com/emeryporter/UnityMCP/)
- **Screenshot analysis.** `analyze_screenshot` does basic analysis on a captured image. — [ozankasikci](https://github.com/ozankasikci/unity-editor-mcp)
- **Scene preview as an MCP UI resource.** `ui://unitymcp/scene-preview.html` is an inline HTML widget. — [emeryporter](https://github.com/emeryporter/UnityMCP/)
- **Exports.** `export_scene` produces a screenshot gallery or a report. — [emeryporter](https://github.com/emeryporter/UnityMCP/)
- **Runtime MCP in shipped builds**, for NPC logic and live debugging. — [IvanMurzak](https://github.com/IvanMurzak/Unity-MCP); [Epic `AIRuntimeCallable`](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
- **Surface-snapped placement.** UECortex `actor_spawn_on_surface`; Epic's placing-actors skill covers snapping objects to the ground. — [UECortex](https://github.com/ashd-007/uecortex); [Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
- **One-call macros.**
  - UECortex `anim_create_locomotion_setup`. — [UECortex](https://github.com/ashd-007/uecortex)
  - flopperam's local macros: `create_town`, `create_castle_fortress`, `create_maze`, `create_staircase`. — [flopperam](https://github.com/flopperam/unreal-engine-mcp)
  - emeryporter `execute_recipe`. — [emeryporter](https://github.com/emeryporter/UnityMCP/)
- **Engine API lookup and reflection.** CoplayDev `unity_docs` and `unity_reflect`; flopperam `unreal_api`. — [CoplayDev](https://coplaydev.github.io/unity-mcp/reference/tools); [flopperam](https://github.com/flopperam/unreal-engine-mcp)

### Inferences: candidate gaps in Relic's 62-tool MCP
These are judged against the summary of Relic's tools in the assignment. Relic's server source was not inspected, so each item is a candidate to check, not a confirmed gap. They are ranked by likely value for a story game.
1. **Cutscene and sequence authoring.** Peers have a track model with actor bindings, transform/camera keyframes, camera cuts, playback range and render-to-video: UECortex `seq_*`, chir24 `manage_sequence` (MRQ, Take Recorder), flopperam `sequencer_edit`, Epic `LevelSequenceEditorSubsystem`. Relic has story-event readers but no listed cinematic authoring or preview tool. Relic's deterministic replays plus `record` strips could serve as a "render cutscene to a strip or video" check.
2. **Live code and expression evaluation in the running game.** Peers include `execute_code`, `csharp-exec`, `RunCommand`, `python_exec` and `python_check`. Relic has code edit plus check/build, and `--set`, but no listed REPL that queries or changes live game state mid-session. It would have to go through `Input`/`Clock` to keep determinism.
3. **Checkpoint, diff and restore around level edits** (emeryporter), and **change receipts** (chir24) returned by `level_edit`.
4. **Lazy tool discovery and tool groups** (Epic's 4 meta-tools, chir24's gateway, `search_tools`, CoplayDev `manage_tools`). This would cut the context cost of 62 flat tools.
5. **Access annotations and consent** (`readOnlyHint`, Epic `AIAccessMode`, chir24 consent grants and path gating, ozankasikci's dependency check before delete).
6. **HUD/UI inspection and automation in the running game** (emeryporter `uitoolkit_*`, ozankasikci `click_ui_element`/`simulate_ui_input`, Epic Widget Finder). Relic has `Hud.cs` and menus (`DebugMenu.cs`), but no listed widget-tree query or click tool.
7. **Physics/raycast query tool** (UECortex `line_trace`, CoplayDev `manage_physics` queries). Relic's play session reports "what's around each turn." A direct raycast or overlap query on demand would help climbing and ledge debugging.
8. **Asset reference and dependency graph, plus unused assets** (ozankasikci `analyze_asset_dependencies`, emeryporter `assets://dependencies/{path}`, UECortex `asset_get_references`, flopperam `asset_references`). This would show which levels use which GLB and texture, and which models are orphaned.
9. **Runtime tool registration and agent-written skills** (Epic `CreateSkill`, UECortex `python_register_tool`, Unity `RegisterTool`). Relic already has MCP prompts, and these would extend them.
10. **Lighting, post and fog settings as structured tools** (UECortex `render_set_fog`, `render_set_sky_light`, `render_set_post_process`; CoplayDev `manage_graphics` with light baking). Relic `GameSettings set` may already cover part of this through `WorldLighting.cs`.
11. **Spline tools** (UECortex `spline_*`, `spline_attach_mesh`) for paths, ropes and rivers in jungle and boat levels. **Surface-snapped placement** (`actor_spawn_on_surface`) for `level_edit`.
12. **Scene/level diagnose "ship readiness"** (emeryporter `diagnose_scene`). This partly overlaps Relic's `level_lint`.
13. **Engine/API docs lookup** (`unity_docs`, `unreal_api`) for raylib and Relic's own classes. Relic's code symbol search covers its own code, but probably not raylib's API.
14. **Asset sourcing and generation** (CoplayDev `generate_image`/`generate_model`/`generate_audio`, Sketchfab import; unreal-engine-mcp Poly Haven, ambientCG and Kenney). Relic builds everything in Blender and its sound lab, so this matters less.
15. **Multi-instance or git-worktree routing** (ozankasikci `WORKTREE_MISMATCH`, CoplayDev `set_active_instance`). This applies if agents run Relic in several worktrees at once.
16. **Memory snapshots and a GPU/draw-call breakdown** (CoplayDev `manage_profiler` with memory snapshots and Frame Debugger; Epic Perf GPU profiler). Relic's `--profile` times CPU frame parts; whether it covers draw calls and memory isn't clear.
- **Relic capabilities with no equivalent found in the surveyed servers:** deterministic replay with scenario injection; flow-field and PPO/curiosity bots with replayable findings; feel_measure and feel_tune; pacing timelines; the turn-based "Claude plays" session; the sound lab (synth plus VST3 host); level camera sweeps. The nearest analogues are flopperam's PIE assertion harness and akiojin's input simulation.

### Gaps
- Relic's MCP server code was not examined. The gap list rests only on the tool summary in the assignment.
- Several "?" cells could hide capabilities documented elsewhere in each repo's full reference.

## Q4. Do any servers cover cinematics/cutscenes, dialogue, localization, save systems, UI authoring, lighting bakes, LODs or performance budgets?

### Takeaway
- **Cinematics, UI authoring and performance** are well covered, mostly on the Unreal side.
- **Lighting bakes and LODs** each appear in one or two servers.
- **Localization** appears only as Epic's String Table import.
- **Dialogue systems and save systems** have no dedicated tools in any server surveyed.

### Cited Findings
- **Cinematics and cutscenes:**
  - UECortex Sequencer has 10 tools: `seq_create`, `seq_list`, `seq_get_info`, `seq_set_playback_range`, `seq_add_actor_binding`, `seq_add_transform_track`, `seq_add_keyframe`, `seq_add_camera_cut`, `seq_add_spawnable_camera`, `seq_add_visibility_track`. — [UECortex](https://github.com/ashd-007/uecortex)
  - chir24 `manage_sequence` covers Level Sequences, Movie Render Queue, media, Take Recorder and replays. — [chir24](https://github.com/chir24/unreal_mcp)
  - flopperam's hosted `sequencer_edit`. — [flopperam](https://github.com/flopperam/unreal-engine-mcp)
  - Epic exposes `LevelSequenceEditorSubsystem` as a toolset. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
  - In Unity, CoplayDev `manage_camera` covers Cinemachine. No Unity server lists Timeline tools. — [CoplayDev](https://coplaydev.github.io/unity-mcp/reference/tools)
- **UI authoring:**
  - CoplayDev `manage_ui` covers UI Toolkit UXML, USS and UIDocument. — [CoplayDev](https://coplaydev.github.io/unity-mcp/reference/tools)
  - emeryporter `build_ui` builds a whole Canvas UI from JSON. It also has `manage_canvas`, `manage_ui_element`, `inspect_ui` and the `uitoolkit_*` automation tools. — [emeryporter](https://github.com/emeryporter/UnityMCP/)
  - UECortex has 10 UMG tools. — [UECortex](https://github.com/ashd-007/uecortex)
  - chir24 `manage_blueprint` includes UMG widgets, bindings and widget animations. — [chir24](https://github.com/chir24/unreal_mcp)
  - flopperam has `widget_inspect` and `widget_edit`. — [flopperam](https://github.com/flopperam/unreal-engine-mcp)
  - Epic has `WidgetBlueprintEditorSubsystem` and a runtime Widget Finder. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
- **Lighting bakes:**
  - CoplayDev `manage_graphics` lists "light baking". — [CoplayDev](https://coplaydev.github.io/unity-mcp/reference/tools)
  - chir24 `manage_level` lists "lighting builds". — [chir24](https://github.com/chir24/unreal_mcp)
  - UECortex covers real-time lighting settings (Lumen, shadows, fog, sky, AO) but has no bake tool. — [UECortex](https://github.com/ashd-007/uecortex)
- **LODs:**
  - chir24 `manage_geometry` includes LODs. `manage_level_structure` includes HLOD. — [chir24](https://github.com/chir24/unreal_mcp)
  - UECortex `render_set_nanite` replaces LODs with Nanite. — [UECortex](https://github.com/ashd-007/uecortex)
- **Performance budgets and profiling:**
  - Epic's Perf toolset covers CSV, the GPU profiler and Stats, and is runtime-callable. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
  - flopperam has `performance_audit`. — [flopperam](https://github.com/flopperam/unreal-engine-mcp)
  - CoplayDev `manage_profiler` covers counters, memory snapshots and the Frame Debugger. — [CoplayDev](https://coplaydev.github.io/unity-mcp/reference/tools)
  - emeryporter has `run_profiler`. — [emeryporter](https://github.com/emeryporter/UnityMCP/)
  - ozankasikci `analyze_scene_contents` reports performance metrics. It also has `analyze_asset_dependencies`, which reports size impact. — [ozankasikci](https://github.com/ozankasikci/unity-editor-mcp)
  - No server documents a *budget* check, such as pass/fail against a frame-time or triangle budget.
- **Localization:** the only find is Epic's ImportFile tools, which accept **String Tables**. — [Epic docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor)
- **Dialogue:** no dedicated dialogue tool was found in any of the fetched tool lists. The nearest are chir24 `manage_interaction` (doors and other interactables) and generic DataTable/DataAsset tools (flopperam `asset_factory`, chir24 `manage_asset`). — [chir24](https://github.com/chir24/unreal_mcp); [flopperam](https://github.com/flopperam/unreal-engine-mcp)
- **Save systems:** no tool was found. chir24's "replays" under `manage_sequence` is the nearest analogue to state capture. — [chir24](https://github.com/chir24/unreal_mcp)
- **Audio, for comparison:**
  - chir24 `manage_audio` covers MetaSounds, attenuation and mixes. — [chir24](https://github.com/chir24/unreal_mcp)
  - flopperam has `metasound_edit` and `sound_asset_edit`. — [flopperam](https://github.com/flopperam/unreal-engine-mcp)
  - CoplayDev `generate_audio` uses fal.ai. — [CoplayDev](https://coplaydev.github.io/unity-mcp/reference/tools)
  - None of these synthesise sound procedurally or host VST3 the way Relic's sound lab does.

### Inferences
- For a story game, the biggest whitespace across the whole market is a dialogue/story tool set: authoring, a branch graph and a reachability lint. That is the same gap Relic would fill.
- Relic could also add a performance-budget gate: pass/fail on frame time, draw calls or triangles per level, reusing `--profile` and `--models`. No surveyed server has one, so it would be a differentiator rather than catch-up.
- A cutscene tool on Relic could reuse deterministic replays. A "sequence" is close to a scripted scenario with camera keys, so tools like `seq_add_camera_cut` and `seq_add_keyframe` may fit Relic's scenario format.

### Gaps
- Unity Timeline, Addressables-level localization (Unity Localization package) and save-system tools may exist in repos not surveyed, or in full reference pages that weren't fetched. No source confirmed them.
- No source was found on lightmap UV generation, LOD auto-generation in Unity, or occlusion bakes.
