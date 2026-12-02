# Production infrastructure around in-house game engines (debugging, profiling, testing, crash reporting, build/CI, shipping)

Context for the report writer: the reader's engine (custom C# on raylib) already has deterministic replays, scenario tests with screenshot baselines, fuzz bots (random and flow-field), a frame profiler with GC tracking, and a dev menu. Notes below focus on what real studio pipelines add beyond that. Research budget was limited (about 30 tool calls). Several GDC talks are behind GDC Vault, so for those only session descriptions or press coverage were read. Those cases are marked.

## 1. Debugging tools inside engines (debug menus, consoles, debug draw, live tweakables, inspectors)

### Takeaway
Public primary material on studio debug menus is thin. Studios mostly present the *heavier* debugging tools: scriptable crash-dump analysis (Naughty Dog), a live connection between tools and the running game (Insomniac), and wholesale tools rewrites. Debug menus themselves are documented mainly by fan datamining of leaked or dev builds. Those sources are second-hand, but they consistently show deep, saveable, per-system menus stripped from retail builds.

### Cited Findings
- Naughty Dog, GDC 2021, "Scriptable Core Dump Debugging and Memory Stomp Tracking" (Artem Kovalovs). The tools were built for and used on The Last of Us Part II. They sit on top of the Visual Studio debugger and expose a scriptable interface, so programmers can write game-specific conditions, analyze variables and parse memory in interactive Python. The case studies are tracking memory stomps found in crash dumps. — [Naughty Dog blog](https://naughtydog.com/blog/naughty_dog_at_gdc_2021)
- Naughty Dog's in-game "Dev Menu" is absent from the retail executable; it lives only in the dev build. The PS4 Remastered menu adds "Crash..." and "Rendering..." submenus. Second-hand (fan datamining wiki): — [TCRF: The Last of Us Remastered](https://www.tcrf.net/The_Last_of_Us_Remastered)
- Uncharted 2's debug menu was opened with button combinations on a PS3 devkit, and its settings persisted to a `devmenu.cfg` loaded at startup. Second-hand: — [TCRF: Uncharted 2](https://tcrf.net/Uncharted_2:_Among_Thieves)
- Insomniac (Mike Acton, PAX Dev 2012, "Rebooting the Insomniac Tools") lists these debugging needs: runtime-only info, a *live connection to the game*, a debug menu, and "peek/poke" of game memory from JavaScript tools. — [SlideShare deck](https://fr.slideshare.net/cellperformance/rebooting-the-insomniac-tools-pax-dev12)
- Insomniac built an engine whose tools used web-application technology ("It Stinks and I Don't Like It", GDC). — [GDC Vault](https://gdcvault.com/play/1015459/It-Stinks-and-I-Don). They later replaced that whole tools stack with a C++ desktop stack mid-production on Marvel's Spider-Man (Ronald Pieket, GDC 2019). — [GDC Vault](https://gdcvault.com/play/1026080/Tools-for-Marvel-s-Spider)
- Rare published tips (GDC 2023) for easier debugging of UE5 games in Visual Studio. This is evidence that debugger ergonomics (natvis-style visualizers, etc.) are treated as studio infrastructure. Content not read in detail: — [Microsoft Game Dev](https://developer.microsoft.com/en-us/games/articles/2023/03/tips-from-rare-easier-debugging-unreal-engine-5-visual-studio/)
- Naughty Dog's ICE Team is a central Sony first-party group that builds graphics tech plus graphics profiling and debugging tools for Sony's worldwide first-party titles. Shared tools across studios is a pattern. — [Naughty Dog careers](https://www.naughtydog.com/careers)

### Inferences
- The reader already has a dev menu. The studio features worth copying are (a) **persisting dev-menu state to a config file**, as Uncharted 2's `devmenu.cfg` does; (b) **compiling the whole menu out of shipping builds**; and (c) **a live connection to the running game**, so external tools can read and write state (Insomniac's peek/poke). The relic MCP's `play_turn` / `settings_set` already partly fill (c).
- Naughty Dog's scriptable dump analysis carries over to a C# engine as scripted analysis of .NET dumps, for example ClrMD (Microsoft.Diagnostics.Runtime) scripts that walk the managed heap of a crash dump. This mapping is my inference; ClrMD was not researched here.

### Gaps
- No primary source found that describes a studio debug menu or console architecture (Naughty Dog, Insomniac, Guerrilla). Such talks may exist in GDC Vault but weren't found. Debug-draw systems, entity inspectors and teleport/cheat tools at named studios are likewise not covered by primary sources here.
- The contents of the Insomniac and Spider-Man tools talks weren't read (Vault/SlideShare only gave titles and short descriptions).

## 2. Profiling (CPU/GPU, memory, IO, automated performance capture, budget enforcement)

### Takeaway
The standard toolkit is layered. Teams run an always-available *instrumented* frame profiler (Tracy-style zones plus frame marks, with locks, allocations and GPU zones), a *sampling* profiler for "what is actually hot" (Superluminal, which also runs on Xbox and PlayStation devkits), and platform GPU tools. Budgets are enforced by running performance captures in CI and graphing them over time, plus per-system memory tags whose totals must add up to the whole process.

### Cited Findings
- **Tracy** (open source) is an instrumented frame profiler aimed at tight game loops. You put `FrameMark` at the end of each frame and `ZoneScoped` at the top of functions. It supports GPU zones for Vulkan, Metal, CUDA, WebGPU and other APIs, plus allocation tracking, lock contention (`TracyLockable`, `LockMark`) and context switches. The manual is a PDF that ships with each release. — [Tracy repo / docs index](https://docsearch.algolia.com/mcp/docs/repo/wolfpld/tracy); manual source mirror [tracy.tex](https://gitea.hak8or.com/mirrors/tracy/src/commit/bb6b646d6e8b7c9c032a08af4dfdfae4c4989219/manual/tracy.tex)
- **Superluminal** is a commercial profiler that samples first, needs no code changes, and offers optional instrumentation through its PerformanceAPI for precise timings shown on the timeline. Vendor-stated sample rates: 8 kHz on Windows, 10 kHz on Xbox One, up to 40 kHz on PlayStation. It supports Xbox One/Series and PS4/PS5, and console access requires verifying developer status. The vendor claims 400+ companies and 50+ AAA studios, naming Guerrilla, Kojima Productions, Housemarque and Avalanche (vendor claims, self-reported). — [Superluminal docs](https://superluminal.eu/docs/documentation.html); [Xbox page](https://superluminal.eu/xbox/); [PlayStation page](https://superluminal.eu/playstation/); [home](https://superluminal.eu/)
- **Memory tracking by tags (Unreal's LLM, for comparison).** Every allocation carries a scoped category tag, so all memory is "tracked once and only once". The categories sum to the game's total memory use, including OS-level allocations, and the tracker is compiled out of Shipping. — [Unreal: Low-Level Memory Tracker](https://dev.epicgames.com/documentation/en-us/unreal-engine/using-the-low-level-memory-tracker-in-unreal-engine). Unreal also has Memory Insights for allocation timelines. — [Unreal: Memory Insights](https://dev.epicgames.com/documentation/en-us/unreal-engine/memory-insights-in-unreal-engine)
- Insomniac (VR work) used telemetry to quickly find frames over budget and show which high-level functions were slow on those frames. Taken from a search snippet of a slide deck; not read in full. — [SlideShare: Console to PC VR, lessons from The Unspoken](https://www.slideshare.net/slideshow/console-to-pc-vr-lessons-learned-from-the-unspoken/73983586)
- Activision presented "Automated Testing and Profiling for Call of Duty" (GDC). The session uses a proprietary CI system to keep the game stable *and performant*. Only the description was read. — [GDC Vault](https://gdcvault.com/play/1025324/contactUs)
- Rare's Sea of Thieves CI runs performance tests overnight, alongside multiplayer tests, and they caught a performance overhead on Xbox One. — [Game Developer](https://gamedeveloper.com/design/how-rare-automates-testing-for-ai-and-more-in-sea-of-thieves-part-4-of-4-)
- Ubisoft's The Division used "wandering bots" partly to gather performance data across the world (GDC 2019, Ubisoft Reflections). — [80.lv](https://80.lv/articles/gdc-using-ai-controlled-players-to-test-the-division/); [GDC Vault](https://gdcvault.com/play/1026069)
- Wargaming's World of Tanks Blitz performance CI tracks process memory, map load time and frame time, and its automated tests allow setting budgets on the run time of individual functions. From a search snippet; the article itself failed to load. — [CodeProject](https://www.codeproject.com/Articles/5296158/World-of-Tanks-Blitz-Automated-Performance-Testing)
- Microsoft's Build Insights analysis cut Call of Duty: Modern Warfare II's build time from 27:49 to 14:25 (C++ compile profiling, GDC 2025). This shows build time itself being profiled. — [Microsoft C++ blog](https://devblogs.microsoft.com/cppblog/optimizing-build-times-with-build-insights-how-activision-cut-call-of-dutys-build-time-by-50)

### Inferences
- The reader has a frame profiler with GC tracking. Things studios add on top:
  1. A *sampling* view for unknown hot spots. For .NET this would be dotnet-trace/PerfView/ETW, or Superluminal, which the vendor says integrates with managed code. Neither was verified here.
  2. **Per-system memory tags that sum to the process total.** In C# this could be per-system counters of native allocations (GPU textures/meshes via raylib) plus GC heap stats. LLM's "tracked once and only once" rule is the property to copy.
  3. **Performance numbers stored per CI run and graphed over time**, so regressions show up as trends, not single failures (Rare, Activision, Wargaming).
  4. **Load-time and streaming/IO timing** as first-class metrics (Wargaming tracks map load time).
- Running `--profile` on fixed replays in CI and failing when a stage exceeds its budget gives roughly what Wargaming describes. Deterministic replays are a real advantage here, because they remove input variance from the measurement.

### Gaps
- PIX, Razor (PlayStation), NVIDIA Nsight, RenderDoc and Remotery were not researched in this session. They are well known (PIX: Microsoft's Windows/Xbox GPU+CPU tool; Razor: Sony's NDA console profiler; Remotery: open-source web-viewer profiler), but none of those descriptions is sourced here.
- No primary source on how a named in-house studio *enforces* frame budgets organizationally (budget owners, sign-off). The Activision and Virtuos ("Automating Optimization: The Power of Continuous Performance Monitoring") talks were found only as titles.
- No source on IO/streaming profilers specifically.

## 3. Automated testing (unit, bots, replays, screenshots, soak)

### Takeaway
The best-documented studio practice is to **gate commits on tests in CI**. At Rare, a failure turns the studio's status screens red and blocks commits until the change is rolled back. Unit tests sit alongside in-engine *integration tests* that run in small test maps. Heavier multiplayer and performance tests run nightly, and AI-controlled "client bots" play missions to find blockers and gather performance data. Riot reports about 100,000 automated test cases a day for League of Legends.

### Cited Findings
- **Rare, Sea of Thieves** (GDC 2019, Robert Masella, "Automated Testing of Gameplay Features"):
  - Automated gameplay testing was used from day one, and the talk positions this against an industry where gameplay test automation was "hard to justify" because tests take time to write and are unreliable. — [GDC Vault](https://gdcvault.com/play/1026366/Automated-Testing-of-Gameplay-Features); [Game Developer preview](https://gamedeveloper.com/production/-i-sea-of-thieves-i-devs-share-automated-testing-tips-at-gdc-2019)
  - Test types are C++ unit tests, integration tests (using test maps and Blueprints, including special tests for AI behaviour trees), multiplayer integration tests that simulate server and client processes nightly, and performance, network-latency and platform tests. — [Game Developer part 4](https://gamedeveloper.com/design/how-rare-automates-testing-for-ai-and-more-in-sea-of-thieves-part-4-of-4-)
  - In CI, tests run when someone tries to commit. Changes must pass the relevant tests in code review and then on the build server (TeamCity plus a build farm). Small tests run "roughly every twenty minutes"; large multiplayer and performance tests run overnight. A failure turns studio status screens red and blocks commits until rollback; the failing change goes back to its author. — same source
  - A complete internal build was available for testing "over 100 times" during development. — same source
  - Rare later presented "Lessons Learned in Adapting the Sea of Thieves Automated Testing Methodology to Minecraft" (GDC). — [GDC Vault](https://gdcvault.com/play/1027345/Lessons-Learned-in-Adapting-the). Rare also gave a Sea of Thieves continuous-delivery talk ("Adopting Continuous Delivery", framed as combating crunch). — [GDC Vault](https://gdcvault.com/play/1025028/Adopting-Continuous); [Game Developer](https://gamedeveloper.com/production/video-adopting-continuous-delivery-to-combat-crunch-on-i-sea-of-thieves-i-)
  - Second-hand: Rare used "actor tests", close to unit tests but treating Unreal concepts (actors, worlds) as first-class dependencies. — search summary of coverage; not verified in a primary source.
- **Ubisoft Reflections, The Division** (GDC 2019, Jose Paredes and Pete Jones). "Client Bots" play like humans and log uncompletable missions and performance stats. Uses include automated mission playthroughs with reports, "follow bots" that let one QC tester or designer test multiplayer missions alone, and wandering bots that collect performance data. — [80.lv](https://80.lv/articles/gdc-using-ai-controlled-players-to-test-the-division/); [Game Developer](https://gamedeveloper.com/programming/see-how-ubisoft-tested-i-the-division-i-with-automated-players-at-gdc-2019-)
- **Ubisoft Montreal, Assassin's Creed Origins** (GDC 2018, Nicholas Routhier) ran daily automated tests and reports to monitor and validate *world design data*, not code. — [Game Developer](https://gamedeveloper.com/production/video-monitoring-and-validating-world-design-data-in-i-assassin-s-creed-origins-i-)
- **Ubisoft La Forge** ML bots: "Building ML Bots at Ubisoft La Forge: From Research to Production" (GDC 2024, Gabriel Robert). These bots simulate players for QC across open-world titles. — [GDC schedule](https://schedule.gdconf.com/session/ai-summit-building-ml-bots-at-ubisoft-la-forge-from-research-to-production/903450). La Forge reportedly built bots that run service games overnight to catch content that creates exploits. Second-hand: — [80.lv](https://80.lv/articles/how-ubisoft-uses-ai-machine-learning-to-build-games/)
- **Riot, League of Legends.** Jim Merrill (BVS-Dev team) reports the team runs about 100,000 test cases a day and builds tools that help other teams write better tests. — [Riot Tech Blog: Automated Testing for League of Legends](https://technology.riotgames.com/node/33) (page timed out on fetch; figure from search snippet of that page)
  - Riot's client team argues test automation is "largely a matter of culture and psychology", with technology secondary. — [Riot: Automated test pipeline for the League Client Update](https://technology.riotgames.com/node/50)
  - A counterpoint from Riot's QA "Bug Blog": for feel-based gameplay, automated testing was "pretty much out of the question", so they relied on manual QA. — [Riot Tech Blog search results / Bug Blog](https://technology.riotgames.com/node/94) (snippet only)
- **Embark Studios** (THE FINALS / ARC Raiders, Unreal plus Perforce). Presubmit runs "thousands of tests and asset validators" and cooks the game; post-submit builds the Xbox/PS5 and Shipping/Test configurations. They accept about a 95% green rate on post-submit. — [Embark: Life of a Changelist](https://www.embark-studios.com/blog/game-development-at-embark-part6)

### Inferences
- The reader already has most of the *kinds* of tests studios describe: scenario tests ≈ Rare's integration tests in test maps, flow-bot ≈ The Division's client bots, screenshot baselines, and replays. What the studio examples add is **process**:
  1. **Gate commits** (Rare: red screens, no commits until rollback).
  2. **Split fast and slow suites**: a fast suite on every change, slow soak/perf/multiplayer suites nightly.
  3. **Data validation** as its own test class (Ubisoft's daily world-data checks; Embark's asset validators). The reader's `level_lint` / `story_lint` already fit this.
  4. **Trend reports** rather than pass/fail only.
- Soak tests (hours-long runs that watch memory growth, leaks and handle counts) are not described by any source found. They would be cheap to add given deterministic fuzz bots: run the fuzz bot for N hours and assert memory stays flat. This is my inference.
- Riot's "feel can't be automated" counterpoint matters for a story game. Automation catches regressions; it doesn't judge pacing or feel.

### Gaps
- EA automated-testing talks were not found in this session.
- Test counts and flaky-test handling for Sea of Thieves are in the talk itself; the press coverage read here doesn't have them. The Unreal Fest 2019 page "Automated Testing at Scale in Sea of Thieves" returned 403.
- No primary source on screenshot-comparison testing at a named in-house studio (tolerances, per-platform baselines).

## 4. Crash reporting and telemetry

### Takeaway
Shipping games collect minidumps automatically through platform crash services (Xbox Partner Center, PlayStation CRS, Nintendo CRPORTAL), often routed into a third-party aggregator (Backtrace, Sentry). Studios **upload symbols for every build**, **bucket crashes by call-stack signature**, give every bucket an owner, and track crash rate per active user and time-to-fix.

### Cited Findings
- **Xbox/Windows** (Microsoft, Nov 2025). On a crash the system auto-generates a minidump plus telemetry: stack, memory state, GPU info, title and version, device configuration, session info and error codes. Partner Center adds CPU/GPU model, driver, device and OS build, then buckets crashes by signature (call-stack similarity). Its Health dashboard graphs crashes, hangs, memory failures and GPU hangs, and lets you download dumps. — [Microsoft: From Crash to Resolution](https://developer.microsoft.com/en-us/games/articles/2025/11/from-crash-to-resolution-practical-guide-for-xbox-windows-developers/)
  - Microsoft's guidance from the same article: upload matching symbols for *every* build (PackageUploader CLI in the build pipeline); missing symbols break bucketing. Assign an owner to every bucket immediately, reproduce locally, and validate the fix against the same bucket. Tackle the largest buckets first (80/20). Track **Crash-per-MAU** (example target under 0.1) and **Time-to-Fix** (many teams target under 7 days for top crashes). Partner Center has limits (missing symbols, privacy scrubbing, incomplete stacks), so they suggest adding third-party tooling. — same source
- **Sentry** made console crash reporting generally available on 8 Sept 2025: Xbox Series X|S/One, PS5 (PS4 in development) and Switch 1/2. It captures stack traces, breadcrumbs ("every event leading up to a crash"), crash screenshots, device context and non-fatal events. PlayStation integration goes through Sony's Crash Reporting Service (CRS); Switch through Nintendo's CRPORTAL. It has a built-in symbol server. Riot is named as a user for VALORANT's console launch. Vendor press release: — [Sentry](https://sentry.io/about/press-releases/sentry-announces-error-monitoring-for-gaming-consoles)
- **Backtrace** (vendor claims) says it has certified integrations with PlayStation, Xbox and Switch, handles minidumps from Windows, macOS and Linux, and symbolicates automatically via private and public symbol servers. Its 2020 release says PS4/Xbox One support needed no game-code changes. — [Backtrace consoles](https://backtrace.io/consoles); [PR Newswire 2020](https://prnewswire.com/news-releases/backtrace-simplifies-crash-reporting-for-ps4-and-xbox-one-games-300988131.html); [Sauce Labs symbol formats](https://docs.saucelabs.com/error-reporting/symbols/symbol-formats/)
- Open-source crash capture: Google Crashpad/Breakpad produce minidumps that services like Backtrace ingest. — [Etterna Crashpad doc](https://github.com/etternagame/etterna/blob/master/Docs/Crashpad.md); [Chromium: decoding crash dumps](https://www.chromium.org/developers/decoding-crash-dumps)
- Naughty Dog built in-house scriptable core-dump analysis on top of Visual Studio (see section 1). — [Naughty Dog blog](https://naughtydog.com/blog/naughty_dog_at_gdc_2021)

### Inferences
- For a C# engine on PC, the minimum equivalent is:
  1. An unhandled-exception hook that writes a **managed stack plus a minidump**, the last N events (the reader already has an events log, which works as "breadcrumbs") and the last few seconds of **replay input**.
  2. A build ID stamped into every crash.
  3. **Kept symbol files (PDBs) per build.**
- The replay-on-crash idea goes beyond what Sentry and Backtrace advertise. Because the engine is deterministic, a crash report with the input log should reproduce exactly. This is a real advantage over studios that rely on dumps alone (my inference).
- No source covered live telemetry dashboards for playtest analytics at in-house studios. For a story game, the useful set is probably: deaths and retries per beat, time per section, and quit points.

### Gaps
- No primary source on in-house playtest analytics or telemetry dashboards (Bungie, Microsoft's Game Studios User Research, etc.) was found in this session.
- Crash collection for managed runtimes on consoles (NativeAOT stack traces) was not researched.

## 5. Build infrastructure (build farms, CI for code and data, Perforce, nightlies, distributed compile, shader farms)

### Takeaway
Studio CI is a pipeline: Perforce sync → compile → cook content → stage → compress/upload. It splits into **presubmit** (fast, gating, about 15-20 minutes at Embark) and **post-submit/nightly** (expensive platform and Shipping configs). Speed comes from reusing binaries across machines, distributed compilation and caching (FASTBuild, Incredibuild), and incremental content builds that skip unchanged inputs.

### Cited Findings
- **Embark Studios CI** ("Life of a Changelist"):
  - A custom submit tool picks which presubmit to run. Game-only changes reuse prebuilt engine binaries; engine changes compile editor, client and server and run both games' tests and validators. Steps run in parallel with binaries passed between machines.
  - Presubmit target is 20 minutes for game changes and 50 minutes for engine changes; about 15-16 minutes is typical.
  - Post-submit batches changes into a blamelist and builds Xbox/PS5 and Shipping/Test.
  - Their CI is `ci.exe`: about 80K lines of Rust driving about 130 pipelines (about 50 per game). It publishes to Steam and PlayStation.
  - A release build takes about 90 minutes; Steam upload via steamcmd takes 20-40 minutes; consoles also need certification.
  - "Tryjobs" build a full game from an unlanded change, about an hour for engine changes. Patch tryjobs that swap scripts take 15-20 minutes. — [Embark part 6](https://www.embark-studios.com/blog/game-development-at-embark-part6); CI performance follow-up: [Embark part 7](https://www.embark-studios.com/blog/game-development-at-embark-part7)
- Embark reports game-only changes are about 10x more common than engine changes, which is why reusing binaries pays off. — [Embark part 6](https://www.embark-studios.com/blog/game-development-at-embark-part6) (via search summary)
- **Rare** runs TeamCity on a build farm (see section 3). — [Game Developer](https://gamedeveloper.com/design/how-rare-automates-testing-for-ai-and-more-in-sea-of-thieves-part-4-of-4-)
- **Riot, Legends of Runeterra**, has a published CI/CD pipeline write-up (not read in detail). — [Riot](https://www.riotgames.com/en/news/legends-runeterra-cicd-pipeline)
- **FASTBuild** is an open-source distributed and cached build system for Windows, macOS and Linux, described as used from small indies to "some of the largest studios". A host machine farms compile jobs out to workers. Objects are reused from a local or network cache when every input matches by path and checksum. Meta advises not enabling it without at least one remote worker (preprocessing overhead) and never exposing its port to the internet. — [Kitware: CMake + FASTBuild](https://www.kitware.com/cmake-fastbuild-distributed-cached-and-fast/); [Meta Unreal docs](https://developers.meta.com/horizon/documentation/unreal/unreal-improve-app-compile-time/)
- **Incredibuild** has an AWS partner case study with CyberConnect2. Not read. — [AWS](https://aws.amazon.com/partners/success/cyberconnect2-incredibuild/)
- **Activision**: C++ build time halved (27:49 → 14:25) using MSVC Build Insights. — [Microsoft C++ blog](https://devblogs.microsoft.com/cppblog/optimizing-build-times-with-build-insights-how-activision-cut-call-of-dutys-build-time-by-50)
- **Unity's incremental player build pipeline** skips build actions whose inputs haven't changed and reuses earlier results. This is the general content-build principle. — [Unity blog](https://unity.com/blog/engine-platform/accelerating-player-builds-with-incremental-build-pipeline)
- A GDC talk on **RavenBuild** (ML predicting build outcomes for code and data submissions) claims up to 43% CI cost reduction. Academic/second-hand: — [GDC Vault listing via search](https://gdcvault.com/play/1034807/css/home.css)
- AWS's Games Industry Lens describes cloud CI/CD for game production. — [AWS](https://docs.aws.amazon.com/wellarchitected/latest/games-industry-lens/games-scenario-3.1.html)

### Inferences
- A solo C# project gains little from distributed C++ compile (dotnet builds are fast). The parts that transfer are:
  1. **A presubmit/post-submit split.** The reader's `check.ps1 -Fast` / default / `-Full` already map to this.
  2. **Content-hash caching of asset processing** (Blender exports, GLB processing, sound renders), so only changed inputs rebuild.
  3. **Recording build ID plus symbols per build** (ties into crash reporting).
  4. **One-command release pipelines** that publish to the store (Embark's `ci.exe` → steamcmd).
- Shader compile farms matter when there are thousands of permutations. A raylib engine with a few hand-written GLSL shaders doesn't need one, but offline shader *validation* in CI is cheap.

### Gaps
- No source found on shader compile farms specifically, or on studio-scale build-time numbers for content cooking at Frostbite, Bungie, Guerrilla or id.
- Perforce-specific workflows (streams, exclusive checkout for binary assets, shelving for tryjobs) were only touched on through Embark. A Perforce/engine integration deck exists but wasn't read: [SlideShare](https://www.slideshare.net/slideshow/slide-deck-perforce-integration-in-a-aaa-game-engine-21791493/21791493).

## 6. Shipping to platforms (platform abstraction, certification, localization, AOT for managed code, patching)

### Takeaway
Console certification checks platform-lifecycle behaviour more than gameplay. The game must survive **suspend/resume and Quick Resume** in every state, handle **user sign-in changes** without losing saves, and keep **saves working after updates**. Managed code must be **compiled ahead of time**, because consoles don't allow JIT. IL2CPP is Unity's route; for custom C# engines today the proven route is **.NET NativeAOT**, which FNA uses to ship on Xbox and Switch (PlayStation in progress). Patches stay small when packed data is laid out with stable ordering and grouped by feature, because Steam diffs in about 1 MB chunks.

### Cited Findings
**Certification (public Xbox material; Sony/Nintendo docs are NDA):**
- **XR-001**: titles must not crash, hang or become unrecoverable in normal play, **suspend/resume or Quick Resume**. Resume should return the player to their last gameplay location with no unintended loss of user data. — [Xbox XR-001](https://devdocs.xbox.com/publishing/certification/xr/xr-001); [MS Learn XR-001](https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/xr/xr001)
- Microsoft lists suspend/resume crashes among the most frequent failures and advises testing suspend/resume in every menu, mode and gameplay scenario, online and offline. — [Top failing test cases](https://learn.microsoft.com/it-it/gaming/gdk/_content/gc/policies/console/console-topfailingtestcases) (summary via search)
- **XR-052** covers user sign-in changes: save data and preferences must survive sign-in changes, saves must not depend on shared content, and saves must roam where supported. — [Xbox XR-052](https://devdocs.xbox.com/publishing/certification/xr/xr-052); [MS Learn XR-052](https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/XR/XR052)
- **XR-003** (title quality): saves and progress must keep working after content updates. — [Xbox XR-003](https://devdocs.xbox.com/publishing/certification/xr/xr-003)
- Full list: [Xbox Requirements for Xbox console games](https://learn.microsoft.com/de-de/gaming/gdk/_content/gc/policies/console/certification-requirements)
- Sony's TRC is reported to cover save-data integrity, trophy unlock behaviour, button-icon accuracy, rest mode, error-message formatting, storage stress and memory under load. Third-party QA vendors, not official: — [iXie Gaming](https://www.ixiegaming.com/console-compliance-testing/); [Juego Studio](https://www.juegostudio.com/blog/console-certification-failures-outsourced-games). Another third-party guide says that when a different user signs in mid-game, the game typically returns to the title screen and loads that user's save. — [Bugnet](https://bugnet.io/blog/how-to-handle-platform-certification-bugs)

**Managed code on consoles (AOT):**
- Unity: "any managed code which depends upon just-in-time (JIT) compilation on the target device will fail", so all managed code must be compiled AOT (IL2CPP). `System.Reflection.Emit` can't be implemented on AOT platforms. The `dynamic` keyword needs JIT and doesn't work. Generic and reflection-based serialization code can be missed by the AOT compiler; Unity's workaround is a dummy method (e.g. `UsedOnlyForAOTCodeGeneration`) that references the generic instantiations. — [Unity 6 IL2CPP limitations](https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/scripting-backends/il2cpp/scripting-restrictions.md); [Unity 2022.3 Scripting restrictions](https://docs.unity3d.com/2022.3/Documentation/Manual/ScriptingRestrictions.html)
- **FNA** (C# XNA reimplementation) uses NativeAOT for every console build. "The public master branch of FNA is exactly what is used to ship for these targets"; the platform code lives entirely in SDL and the NativeAOT bootstrap. — [FNA Appendix B: FNA on Consoles](https://fna-xna.github.io/docs/appendix/Appendix-B:-FNA-on-Consoles)
  - Xbox (GDK): the NativeAOT-Xbox source is public but requires signing the GDK agreement. Switch and PlayStation details are NDA, with access through SDL-switch / SDL-playstation after you have the platform SDK. FNA's docs list PlayStation as in progress. — same source
  - Their warning on reflection: "Don't underestimate this step, especially if your game heavily depends on .NET's reflection features!" — same source
  - Console realities they list: the OS can resize or reset the graphics device "at absolutely any time"; avoid `System.IO.File` and use title-container streams plus SDL3's Storage API; PlayStation shaders "must be precompiled ahead of time" (FNA collects them from a trace of a full playthrough, then dumps SPIR-V). — same source
  - NativeAOT on PC first is the recommended stepping stone. — [FNA Appendix A/E: NativeAOT on PC](https://fna-xna.github.io/docs/appendix/Appendix-E:-NativeAOT-on-PC)
- **MonoGame** is moving its console backends from BRUTE (a closed IL-to-C++ translator) to NativeAOT. It credits FNA and Cellar Door Games with bringing NativeAOT to console hardware and says the MonoGame Foundation voted to join the shared console maintenance effort. — [MonoGame issue #8194](https://www.Github.com/MonoGame/MonoGame/issues/8194)
- Second-hand: a developer blog reported the first NativeAOT game to pass Nintendo Switch certification ("Alchemic Cutie") and an FNA claim that NativeAOT runs on all three consoles. That conflicts with FNA's current docs listing PlayStation as in progress; treat the FNA docs as authoritative. — blog URL now 404 (quillfish-turtle-3xy3.squarespace.com/blog/csharp-on-game-consoles); FNA docs above.
- Microsoft's NativeAOT documentation (general .NET restrictions: no dynamic code generation, trimming and reflection limits). — [Native AOT deployment](https://learn.microsoft.com/dotnet/core/deploying/native-aot)

**Patching / content updates:**
- **SteamPipe** splits files into roughly 1 MB chunks and diffs them against the previous build, so only new or changed chunks download. Valve's advice for pack files:
  - keep changes localized and don't reorder assets;
  - keep the table of contents compact, at the start or end, and avoid absolute offsets scattered through the file;
  - limit pack size and group assets by level or feature, putting new content in *new* packs;
  - don't embed filenames or build timestamps;
  - compress per asset, not across assets (Steam already compresses);
  - very large packs are costly to update, because the client rebuilds the whole file.

  For Unreal, set pak padding/alignment to 1 MB. Use separate depots for language- or OS-specific content and beta branches for testing. — [Steamworks: Uploading to Steam](https://partner.steamgames.com/doc/sdk/uploading)
- Xbox XR-003 requires saves to stay compatible across updates (above). This implies **versioned save formats with migration**. — [Xbox XR-003](https://devdocs.xbox.com/publishing/certification/xr/xr-003)

**Localization:**
- Common practitioner guidance:
  - keep player-facing text out of code, in string tables keyed by **stable IDs** (not source text, which changes);
  - run **pseudo-localization** as soon as the first strings exist, to catch truncation and hard-coded text;
  - leave room for German or French running 20-35% longer than English.

  Practitioner and vendor guides, not studio primary sources: — [Translated: Game Localization for Developers](https://translated.com/resources/game-localization-developer-guide); [Game Developer: pseudo-localization](https://gamedeveloper.com/programming/pseudo-localization-a-must-in-video-gaming); [Alconost workflow](https://alconost.com/en/blog/game-localization-workflow); [GameQA/Loc 2016 deck](https://www.slideshare.net/AdolfoGomezUrda/there-should-be-a-tool-for-that-gameqaloc-barcelona-2016)
- Keywords Studios cites Valve's GDC 2025 data: Simplified Chinese overtook English as the most-used Steam language in 2024 (second-hand). — [Keywords Studios](https://www.keywordsstudios.com/en/about-us/news-events/news/a-step-by-step-guide-to-game-localization/)

### Inferences
- For this engine specifically:
  1. **NativeAOT-compile the PC build now** (FNA's recommended path). It surfaces reflection, `dynamic` and serialization problems years before a console port. raylib is C with no console backends, so a console port would also mean replacing raylib's platform layer, or wrapping SDL3 as FNA does.
  2. Cert-style requirements are cheap to test *in scenarios*. Simulated suspend/resume (pause the clock, drop and recreate the GPU context mid-scenario), controller disconnect, a save written mid-autosave then the "power" cut, and loading old-version saves are all scriptable as deterministic scenarios. The existing `Input`/`Clock` indirection makes this straightforward. The test design is mine; the requirements come from the Xbox XR docs above.
  3. For a story game, localization is mostly dialogue. The reader's `lines_export` tool is the natural seed for a string-table pipeline with stable line IDs, and pseudo-loc can be a `--set` flag.
  4. Steam patch size: if levels and assets are packed, pack per level/chapter with stable ordering.

### Gaps
- Sony TRC and Nintendo Lotcheck specifics are NDA. Only third-party summaries were found, and they are marked as such.
- **Stride** (C# engine) console support: no results found, so nothing can be said here.
- Trophy/achievement implementation requirements (e.g. unlock timing, offline unlock queuing) were not covered by a primary source.
- Platform abstraction layer design at named in-house studios (how they structure per-platform code) wasn't found. FNA's "all platform code in SDL plus the NativeAOT bootstrap" is the only concrete example.
