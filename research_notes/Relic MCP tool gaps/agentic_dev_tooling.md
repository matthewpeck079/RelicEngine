# Agentic dev tooling (MCP servers and agent features) for a large solo C# story-game project, as of late 2026

Scope note: the research ran on 2026-11-29. Most search results came back as model-written summaries, so where it mattered I fetched primary READMEs and docs. A claim that rests only on a search summary is marked "(search summary)". Maturity labels: **Official** = maintained by the vendor or by Anthropic/MCP org. **Established** = large community adoption. **Early** = small repo, few stars, recent. **PoC** = proof of concept.

Relic's baseline (from the brief): its own MCP server already has regex code search, read, outline, symbol (regex, not compiler-accurate), edit, write and code map, plus level and story-event readers, test/scenario/bot tools, resources and prompts. The gaps below are judged against that.

## Q1. Roslyn / C# LSP code intelligence (go-to-definition, references, rename, diagnostics, call graphs): what exists, and how mature is it?

### Takeaway
There are three routes. (a) Anthropic's official `csharp-lsp` Claude Code plugin, which wraps `csharp-ls` and gives read-only navigation plus diagnostics after edits. (b) Serena, a well-established MCP server that uses Microsoft's Roslyn language server for C# and adds symbol-level editing, rename and memories. (c) Many small Roslyn/MSBuildWorkspace MCP servers. Some of them (e.g. taskscape/RoslynMCP) offer exactly what Relic's regex symbol tool lacks: call hierarchy, test impact, diagnostics delta, stack-trace resolution and rename preview. All of them are early-stage single-author projects.

### Cited Findings
**Official Claude Code LSP plugin (Official, but be careful setting up C#)**
- Claude Code's "code intelligence plugins" connect a language server over LSP. Claude gets "diagnostics after edits" (it sees type errors and missing imports it introduced without running a compiler) and an `LSP` tool for symbol lookup, which "is read-only." — [Claude Code docs: Code intelligence plugins](https://code.claude.com/docs/en/plugins/code-intelligence.md)
- The C# plugin is `csharp-lsp`, which uses the binary "`csharp-ls`, a .NET tool". Install it with `/plugin install csharp-lsp@claude-plugins-official` inside Claude Code. On Windows, check the binary with `Get-Command`. The plugin doesn't bundle the server. — [Claude Code docs](https://code.claude.com/docs/en/plugins/code-intelligence.md)
- Plugin language servers don't start in cloud sessions. Known issues are high memory use while indexing and false unresolved-import diagnostics in monorepos. — [Claude Code docs](https://code.claude.com/docs/en/plugins/code-intelligence.md)
- A Dev Leader article (2026-10-19) found that the plugin README says .NET SDK ≥6 while the csharp-ls docs say .NET 10 SDK or later, and recommends checking. Only `.cs` files are documented. Its advice: clean diagnostics aren't proof of correctness, so combine LSP navigation with text search, tests and compiler builds. — [devleader.ca](https://www.devleader.ca/2026/10/19/c-code-intelligence-in-claude-code-setup-and-limits)
- (search summary) A third-party NuGet adapter, `CSharpLspAdapter`, claims Claude Code's LSP client lacks several protocol methods csharp-ls needs, which can make csharp-ls hang. There's also a community `zircote/csharp-lsp` plugin built on OmniSharp and a `claude-roslyn-lsp` NuGet package. All are unverified. — [CSharpLspAdapter NuGet](https://www.nuget.org/packages/CSharpLspAdapter); [zircote/csharp-lsp](https://github.com/zircote/csharp-lsp); [claude-roslyn-lsp](https://www.nuget.org/packages/claude-roslyn-lsp)

**Serena (Established, ~31.8k stars)**
- It bills itself as "the IDE for your agent". It works at the symbol level, with tools for find symbol, symbol overview, find referencing symbols, find declaration, find implementations, rename, replace symbol body, insert after/before symbol, safe delete, and a cross-session memory system. Basic file and shell tools are "usually disabled inside harnesses like Claude Code". v2 adds a REPL-based agent interface. It has 31.8k stars, 2.2k forks and 3,660 commits, and is licensed GPL-3.0 (SolidLSP part MIT). Install with `uv tool install -p 3.13 serena-agent` then `serena init`. — [oraios/serena GitHub](https://github.com/oraios/serena)
- The language-server backend covers 40+ languages including C#. A paid JetBrains plugin backend adds move, inline and debugging, but **Rider is unsupported**, so for C# Relic would use the LSP backend. — [oraios/serena](https://github.com/oraios/serena)
- (search summary of changelog) Serena moved C# from OmniSharp to Microsoft's official Roslyn-based C# language server, and added a wait for C# server initialization so cross-file references resolve. C# needs `dotnet` installed. — [Serena CHANGELOG on glama](https://glama.ai/mcp/servers/@oraios/serena/blob/855818da6357ab37fe1d413f5451f1b7027a99e6/CHANGELOG.md)

**Standalone Roslyn MCP servers (all Early)**
- **taskscape/RoslynMCP ("CSharpMCP")** is read-only, a .NET 10 stdio server built on Roslyn 5.6.0 and MSBuildWorkspace. It has 32 default tools, including `solution_overview`, `workspace_health`, `semantic_search`, `find_references`, `call_hierarchy`, `implementation_map`, `inheritance_graph`, `project_dependencies`, `affected_symbols`, `test_impact`, `rename_preview`, `diagnostics`, `diagnostics_delta`, `unused_symbol_audit`, `event_flow`, `resolve_stack_trace`, `context_bundle`, `conditional_compilation_matrix` and an optional `architecture_rule_check`. You must call `trust_solution` first, because loading evaluates MSBuild files and analyzers. It ships Windows/PowerShell installers. Maturity is low: 3 stars, 13 commits. It's explicit about limits: no runtime reflection, and its results are compile-time facts, not proof of runtime behavior. — [taskscape/RoslynMCP](https://github.com/taskscape/RoslynMCP)
- **sharpdaddy59/RoslynMcp** has find references, go to definition, diagnostics and a rename preview that never writes, plus a separate apply-rename built on `Microsoft.CodeAnalysis.Rename.Renamer`. (search summary) — [GitHub](https://github.com/sharpdaddy59/RoslynMcp)
- **MadQ/RoslynMcp** has about 46 tools, with preview-then-apply rename, references and diagnostics. (search summary) — [GitHub](https://github.com/MadQ/RoslynMcp)
- **MBrekhof/mcpRoslyn** has 13 symbol tools (find_references, goto_definition, find_implementations, semantic_search, …). Its rename previews by default and writes only when `applyEdits=true`. (search summary) — [GitHub](https://github.com/MBrekhof/mcpRoslyn)
- Others: kirnot92/roslyn-mcp-server (read-only navigation, hover and diagnostics for large repos), VuDZ/RoslynMcpServer ("safe refactoring without full rebuilds"), JoshuaRamirez/RoslynMcpServer (refactoring operations), SunNull/roslyn-mcp-server (.NET 11, 16 tools incl. code fixes), and the NuGet package `RoslynMcp.Server` 0.4.0. — [kirnot92](https://github.com/kirnot92/roslyn-mcp-server); [VuDZ](https://github.com/VuDZ/RoslynMcpServer); [JoshuaRamirez](https://github.com/JoshuaRamirez/RoslynMcpServer); [SunNull](https://github.com/SunNull/roslyn-mcp-server); [NuGet RoslynMcp.Server](https://www-1.nuget.org/packages/RoslynMcp.Server/0.4.0); [carquiza/RoslynMCP listing](https://mcpservers.org/servers/carquiza/RoslynMCP)

### Inferences
- Relic's regex `symbol` and outline tools are the biggest accuracy gap. The cheapest fix is the official `csharp-lsp` plugin, which costs one `dotnet tool install`, but check it doesn't hang and that it loads `RelicEngine.csproj` correctly. It's read-only, so it gives no rename.
- To get compiler-accurate rename and "what calls this / what breaks if I change it", add Serena (mature, with symbol edits) *or* wrap Roslyn MSBuildWorkspace inside Relic's own MCP server. With only ~100 files and a single csproj, an in-process Roslyn `find_references` / `call_hierarchy` / `rename_preview` / `diagnostics` set is a few hundred lines. It avoids depending on 3-star repos. Relic is Windows-only, and taskscape is Windows-first.
- Those servers model "diagnostics_delta" (diagnostics before and after an edit) and "test_impact" (tests reachable from changed symbols). Both are directly useful for Relic's `check.ps1 -Fast` loop.

### Gaps
- I couldn't confirm how stable csharp-ls is under Claude Code on Windows. The hang claim comes from a third-party adapter's README.
- I didn't verify which exact Roslyn LS binary Serena downloads for C#, or how it handles a single-csproj, non-sln repo.

## Q2. Serena, code knowledge-graph MCPs and memory MCPs: what do they add over grep?

### Takeaway
Knowledge-graph MCPs pre-index the code (usually with Tree-sitter) into SQLite or a graph DB, so an agent can ask about callers/callees, impact radius and dead code in one call instead of many greps. They aren't compiler-accurate. Memory MCPs store facts across sessions as a small entity/relation graph. Relic's CODEMAP.md plus CLAUDE.md auto-memory already cover much of that.

### Cited Findings
- **sdsrss/code-graph-mcp** builds an AST knowledge graph with semantic search, call-graph traversal (recursive CTE queries), HTTP route tracing and impact analysis. It auto-indexes 10 languages via Tree-sitter, and is installable as a Claude Code plugin or a plain MCP server. (Early, search summary) — [GitHub](https://github.com/sdsrss/code-graph-mcp); [npm](https://www.npmjs.com/package/@sdsrs/code-graph)
- **CodeGraphContext** indexes local code into a graph database and answers callers, callees, class hierarchies and call chains, plus a dead-code check. (search summary) — [GitHub](https://github.com/codegraphcontext/codegraphcontext)
- **codebase-memory-mcp** has 14 tools, including `trace_call_path` and a Cypher-like `query_graph`. It's described in an arXiv paper ("Codebase-Memory: Tree-Sitter-Based Knowledge Graphs for LLM Code Exploration via MCP"), and it can commit a graph snapshot to the repo. — [arXiv 2603.27277](https://arxiv.org/pdf/2603.27277); [DEV Community](https://dev.to/arshtechpro/stop-making-your-ai-coding-agent-grep-your-whole-repo-try-codebase-memory-mcp-4g8l)
- **mooyee0929/codegraph-mcp** covers Python/JS/TS only, using SQLite+FTS5, with callers, impact radius and diff risk. It isn't applicable to C#. — [GitHub](https://github.com/mooyee0929/codegraph-mcp)
- **Official Knowledge Graph Memory Server** (`@modelcontextprotocol/server-memory`) stores entities, relations and observations in a JSONL file (`MEMORY_FILE_PATH`, default `memory.jsonl`), with `read_graph` and a `memory://knowledge-graph` resource. One caveat: each client spawns its own process, so concurrent clients write the same file. (Official reference server) — [README](https://unpkg.com/@modelcontextprotocol/server-memory@2.1.1/README.md); [mcpservers.org listing](https://mcpservers.org/servers/modelcontextprotocol/memory)
- Serena also has a project-memory system (markdown memories shared across sessions). — [oraios/serena](https://github.com/oraios/serena)

### Inferences
- What these add over grep: (1) one-call transitive queries, such as "everything that ends up calling `StoryTriggers.Fire`". (2) Ranked semantic search when you don't know the identifier. (3) A persistent index, so context isn't spent re-discovering structure. For a C# repo of ~100 files, a Roslyn-based call graph (Q1) is more accurate than Tree-sitter graphs, and Relic's CODEMAP generator already covers orientation.
- A Relic-specific "knowledge graph" with more value than a generic one would link *game* entities: level JSON → trigger → story event → C# handler → scenario that tests it. No generic MCP does this.
- Generic memory MCPs overlap with Claude Code's built-in auto-memory (MEMORY.md) and CLAUDE.md, so they're low priority.

### Gaps
- I didn't benchmark Tree-sitter graph accuracy on C# (partial classes, extension methods, events). Relic uses partial classes heavily (e.g. `EditorScene.*.cs`), and Tree-sitter graphs may mis-attribute them. This is unverified.
- Embedding-only semantic code search MCPs (vector DB) weren't researched separately. code-context-mcp is mentioned in the code-graph-mcp listing as combining embeddings and a dependency graph — [glama](https://glama.ai/mcp/servers/sdsrss/code-graph-mcp).

## Q3. Git / bisect / CI MCPs; test-impact selection; mutation testing (Stryker.NET) for agents

### Takeaway
Git MCPs cover log, blame, diff, worktree and stash well, but **none of the main ones has bisect**. An agent automates `git bisect run` through the shell with a deterministic test script, which Relic is unusually well placed to do (deterministic replays and scenarios). Test-impact selection exists in Roslyn MCPs (`test_impact`). Stryker.NET has agent *skills* but no official MCP.

### Cited Findings
- **Official `mcp-server-git`** (modelcontextprotocol/servers, Python) reads and manipulates repos. (search summary) Listed tools include reading files at a ref, file history and commit. Blame and bisect weren't seen. — [PyPI mcp-server-git](https://pypi.org/project/mcp_server_git); [mcpservers.org](https://mcpservers.org/servers/modelcontextprotocol/git)
- **cyanheads/git-mcp-server** has 28 tools: `git_log`, `git_show`, `git_blame`, `git_reflog`, `git_changelog_analyze`, `git_worktree`, `git_stash`, `git_rebase`, `git_cherry_pick` and more. **It has no `git_bisect`.** Destructive operations (`git clean`, `git reset --hard`) need explicit confirmation flags, `GIT_BASE_DIR` sandboxing is available, and it runs over stdio or streamable HTTP. (Established community) — [README v2.15.1](https://unpkg.com/@cyanheads/git-mcp-server@2.15.1/README.md)
- (search summary) A bisect tool exists in a third-party GitHub MCP server by jungchihoon. — [glama listing](https://glama.ai/mcp/servers/jungchihoon/github-mcp-server/tools/git-bisect)
- **Test impact:** taskscape/RoslynMCP exposes `affected_symbols` and `test_impact` (tests reachable from changed symbols) and `diagnostics_delta`. — [taskscape/RoslynMCP](https://github.com/taskscape/RoslynMCP)
- **Stryker.NET** mutates source via the Roslyn syntax tree, runs tests and produces a report, and can run in Azure Pipelines or GitHub Actions. — [Microsoft Learn: mutation testing](https://learn.microsoft.com/en-us/dotnet/core/testing/mutation-testing). The current tool is `dotnet-stryker` 5.1.0 — [NuGet](https://www.nuget.org/packages/dotnet-stryker)
- For agents, there are Stryker skills (instructions, not MCP): managedcode/dotnet-skills "stryker" and Tessl "stryker-net-mutation". (search summary) — [skills.sh](https://skills.sh/managedcode/dotnet-skills/stryker); [tessl.io](https://tessl.io/registry/testland/stryker-net-mutation). One article argues mutation score is a better quality signal than line coverage for AI-written tests — [Augment Code guide](https://www.augmentcode.com/guides/mutation-testing-ai-generated-code)
- **Crash and CI telemetry:** Sentry's official MCP server (remote at mcp.sentry.dev, or local `@sentry/mcp-server`) gives agents issues, errors, releases and projects, and is often paired with a GitHub MCP to go from error to PR. (Official) — [getsentry/sentry-mcp](https://github.com/getsentry/sentry-mcp); [DEV Community overview](https://dev.to/grove_chatforest/the-sentry-mcp-server-debug-production-errors-without-leaving-your-editor-2bel)

### Inferences
- Relic gap 1 is a `bisect` tool. Relic has deterministic replays (`--replay`), scenarios with `expect`, and `check.ps1` exit codes, so a `bisect_scenario(good, bad, scenario)` tool wrapping `git bisect run pwsh Art\scenarios.ps1 -Only X` gives agents automated regression hunting that no general git MCP offers.
- Relic gap 2 is a `blame_symbol` / `history_of(symbol)` tool. It would combine Roslyn symbol spans with `git log -L` so an agent can ask why a block of code exists. Today the agent has to stitch this together by hand.
- Relic gap 3 is test-impact selection. Map changed files or symbols to scenarios, for example with `coverage.ps1` data, so the agent runs only the affected scenarios between `-Fast` and the full run.
- Stryker.NET is only worth running on pure-logic units (physics math, triggers, save data). Mutating render or game-loop code would be slow and noisy.

### Gaps
- I didn't fetch the GitHub official MCP server (github/github-mcp-server) docs in this pass, so its issue/PR/Actions tool list is unverified here. Other researchers or the report writer should confirm it.
- I found no MCP that does build-graph impact analysis for .NET specifically, other than the Roslyn servers above.

## Q4. Narrative tools: ink, Yarn Spinner, Twine, articy:draft (MCPs/CLIs); dialogue linting, branch validation, voice-line export, localization

### Takeaway
There are real but early narrative MCPs. **inkcheck** compiles ink, playtests it and does a bounded exhaustive exploration. **Twine MCPs** (file-based `.twee` editing, plus play/QA servers) and a **Yarn Spinner workbench MCP** (check and preview scripts) also exist. I found no articy:draft MCP. The pattern worth copying is "compile + bounded exhaustive branch exploration + report unvisited content", which maps directly onto Relic's JSON story triggers. On localization, MCPs exist for string catalogs and i18n JSON, but none for game dialogue pseudo-loc.

### Cited Findings
- **inkcheck** (chaoz23, MIT, npm) is an MCP server "for AI agents to compile, playtest, and exhaustively explore ink" stories. It has five tools: `compile_story` (errors, warnings and TODOs with file:line), `inspect_story` (maps the project without compiling), `start_search` (a bounded, resumable exploration that returns findings), `inkcheck_workflow` (routes `playtest_story` and others) and `inkcheck_capabilities`. It needs Node ≥18 and `inklecate` (it auto-downloads ink 1.2.1) and runs stories in inkjs. It reports possible non-terminating forced-choice cycles and unvisited knots ("candidates for review, not proof" of unreachability). It's at v0.6–0.7 and listed as "Maintained", with no recent community issues. (Early) — [glama: inkcheck](https://glama.ai/mcp/servers/chaoz23/inkcheck)
- **Dink** is a dialogue pipeline for ink, not an MCP. It compiles with inklecate and does extra processing for dialogue lines (voice and localization pipelines). — [Dink (Medium)](https://wildwinter.medium.com/dink-a-dialogue-pipeline-for-ink-5020894752ee)
- **Unveil-gg/twine-mcp** (unofficial) edits `.twee` files, builds playable HTML, summarizes stories, maps branches and lists endings. It works only with Desktop/Electron Twine. (Early) — [GitHub](https://github.com/Unveil-gg/twine-mcp); [glama](https://glama.ai/mcp/servers/Unveil-gg/twine-mcp)
- **twine-play-mcp** lets agents "play, test and QA Twine / interactive-fiction HTML games". (Early) — [PSRandT/twine-play-mcp](https://github.com/PSRandT/twine-play-mcp). Also Claude Twine Bridge (Harlowe, SugarCube, Chapbook, Snowman; 24 tools; search summary) — [mcpmarket](https://mcpmarket.com/server/claude-twine-bridge) — and twinery-mcp-poc (PoC) — [lobehub](https://lobehub.com/mcp/abilucksanv2-twinery-mcp&gsessionid=OIU8OSbgSckGGfqOlJM2_1TuH-P_4KXxbf6KOK8RK8ch7c_Pn04WAw)
- **Correction:** one search summary called docs.twine.se "Twine's own official MCP server". That page belongs to *Twine Integrations*, an unrelated company, not the Twine IF tool. Ignore it. — [docs.twine.se](https://docs.twine.se/api-reference/mcp)
- **Yarn Spinner:** the community "moon-yarn-workbench" (README in Chinese) has a web workbench with MCP tools `list_scripts`, `get_script`, `create_script`, `save_script`, `check_script` and `preview_script`. The preview returns option IDs, so an agent can walk branches. It uses Yarn Spinner 3.2.2. (Early, search summary) — [HinaKalo/moon-yarn-workbench](https://github.com/HinaKalo/moon-yarn-workbench)
- **Yarn Spinner CLI `ysc`** (YarnSpinner.Console 3.2.2 on NuGet): `ysc compile` writes the `.yarnc` program plus `-Lines.csv` (string table) and `-Metadata.csv`. `ysc extract` takes `--format csv|xlsx`, `--columns` and `--output`, and `ysc tag` adds line IDs. Voice-over assets are keyed by line ID (e.g. `line:tom-1`). (search summary of README mirror) — [NuGet YarnSpinner.Console](https://www.nuget.org/packages/yarnspinner.console); [YarnSpinner-Console mirror](https://github.imc.re/YarnSpinnerTool/YarnSpinner-Console); [Yarn Spinner localisation docs](https://docs.yarnspinner.dev/using-yarnspinner-with-unity/assets-and-localization/inbuilt-localisation)
- The Yarn Spinner core compiler is engine-agnostic C#, and the `Yarn.Dialogue` C# API exists. — [YarnSpinner GitHub](https://github.com/YarnSpinnerTool/YarnSpinner); [Yarn.Dialogue API](https://docs.yarnspinner.dev/api/csharp/yarn/yarn.dialogue)
- **articy:draft:** no MCP server was found in the searches. — (absence noted; see Gaps)
- **Localization MCPs:** xcstrings-mcp (Apple String Catalogs, 26 tools, `extract_strings` prompt that pulls hard-coded strings out of source) — [docs.rs](https://docs.rs/crate/xcstrings-mcp/1.3.1); globalize.now (hosted; scans a never-i18n'd codebase for user-facing text and creates locale JSON plus a glossary) — [mcpservers.org](https://mcpservers.org/servers/globalize-now-en-developers); ai-l10n-mcp by L10n.dev (translates JSON/ARB/PO/XLIFF on the server and validates placeholders) — [mcpservers.org](https://mcpservers.org/hi/servers/github-com-l10n-dev-ai-l10n-tree-main-mcp). None covers game dialogue or pseudo-localization.

### Inferences
- Relic already stores story in JSON triggers (say/checkpoint/goToLevel/cutsceneText), so it doesn't need to adopt ink or Yarn. It should copy their **tooling patterns** into its own MCP:
  1. A `story_lint` tool modelled on inkcheck: a bounded exploration of the trigger graph across levels. It would report unreachable triggers, `goToLevel` targets that don't exist, checkpoints never hit, say-lines with no speaker, duplicate line IDs, and cycles. It reports findings, not proof.
  2. Stable line IDs in the style of `ysc tag` on every `say` and `cutsceneText`, plus a `ysc extract`-style export of `lines.csv` (id, level, speaker, text, context, max length). That one file is both the voice-line recording script and the localization source.
  3. A `pseudo_loc` run mode. Expand strings ~30–40% and add accents, then use Relic's existing `shot` and `look.ps1` to catch clipped HUD or subtitle text. No existing MCP does this for games.
- If branching dialogue later becomes a real need, embedding Yarn Spinner's engine-agnostic C# core is the lowest-friction path for a C# engine. It comes with `ysc` for CLI linting and string export.

### Gaps
- articy:draft: no MCP or CLI found. articy has an export and API ecosystem, but I didn't research it in this pass.
- I found no maintained MCP for "story beat boards" or story-graph visualization separate from Twine.
- Cutscene or timeline authoring MCPs weren't found in this pass. Not researched in depth.

## Q5. Release tooling: steamcmd/butler automation, store-page asset checks, crash report collection

### Takeaway
Steam and itch MCPs exist but are early. **steamworks-mcp** uploads builds through steamcmd/SteamPipe with a builder account and deliberately keeps "publish/release" out of automation. **dcc-itchio** wraps butler with a preview check before pushing. Plain CI (GitHub Actions for butler) is more mature than any MCP. Crash collection is best covered by Sentry plus its official MCP.

### Cited Findings
- **steamworks-mcp** (wazzapsenk): (search summary of CAPABILITIES.md, doc reviewed 2026-10-03) build uploads run through steamcmd with a builder account. When steamcmd isn't configured, it writes the app and depot build VDFs and the command to run. Publishing, reverting and releasing are kept out of automation, and build upload is marked verified. A direct fetch returned HTTP 503, so I couldn't confirm it firsthand. (Early) — [CAPABILITIES.md](https://github.com/wazzapsenk/steamworks-mcp/blob/main/docs/CAPABILITIES.md)
- **Sarg338/steam-mcp** is a read-only Steam MCP (37 tools). Its "release automation" PR is about its own Python package, not game builds. (search summary) — [PR #12](https://github.com/Sarg338/steam-mcp/pull/12)
- **dcc-itchio** (dcc-mcp) has an itchio-publish skill that lists projects, inspects butler channels and runs a preview check before an authenticated `butler push`. It needs the butler binary and `BUTLER_API_KEY`. Cancelling only stops the local process and doesn't roll back the remote build. (Early, search summary) — [glama](https://glama.ai/mcp/servers/dcc-mcp/dcc-itchio)
- **glitch-mcp** is a hosted platform whose distribution tools push to itch.io, Steam and others. For stores that need a local step, it returns butler or steamcmd commands to run. (search summary) — [npm.io](https://npm.io/package/glitch-mcp)
- Non-MCP CI: GitHub Actions "Butler Push" and "Publish to Itch.io with Butler" (yeslayla) — [Butler Push](https://github.com/marketplace/actions/butler-push); [yeslayla/butler-publish-itchio-action](https://github.com/yeslayla/butler-publish-itchio-action); a walkthrough — [jdno.dev](https://jdno.dev/automate-building-and-publishing-a-game-on-itch-io/)
- Crash reports: Sentry official MCP (issues, errors, releases; symbol-source and debug-file management appear in Composio tool listings). — [getsentry/sentry-mcp](https://github.com/getsentry/sentry-mcp); [Composio Sentry toolkit](https://composio.dev/toolkits/sentry)

### Inferences
- For Relic, a release MCP should be thin and safe. It would produce the SteamPipe VDFs and a `steamcmd +run_app_build` command line, upload only to a non-default beta branch, and leave "set live" to the human. That matches steamworks-mcp's design, and Steam login and Steam Guard are credentials an agent shouldn't handle. butler pushes to a private itch channel follow the same rule.
- Store-page asset checks (capsule sizes, screenshot counts, trailer presence) could live in Relic's own tooling as a local validator. No MCP that checks Steam capsule and image specs offline was found.
- Crash collection: Relic already has F9 replays and deterministic runs. Pairing an in-game crash handler that writes the replay, log and stack trace to a folder with a `crash_triage` tool (resolving stack frames to symbols, as taskscape's `resolve_stack_trace` does) would beat a hosted service for a solo dev before launch. Sentry and its MCP become worth it once there are external players.

### Gaps
- I couldn't fetch steamworks-mcp directly (503), so its claims are second-hand.
- I didn't verify current Steam capsule and asset dimension specs in this pass.
- Steam's own crash reporting (minidump upload via Steamworks) and how agent-accessible it is weren't researched.

## Q6. "Game design" agents/MCPs (GDD assistants, balance spreadsheets, telemetry dashboards) and playtest feedback management

### Takeaway
I found little that is game-design-specific and agent-usable. Most "game design" AI offerings are hosted generators (GDDs, assets) rather than MCP tools that read a project's real data. For a story game, the useful pieces are traceability (design doc ↔ level JSON ↔ code ↔ scenario) and playtest notes, and Relic is better off building those into its own MCP.

### Cited Findings
- The CellCog game-asset skill installed in this environment advertises GDD and level-design generation. It's a hosted generator, not project-aware. (Observed in the local skill listing; not web-verified.)
- The Twine MCPs' "summarize story / map branches / list endings" tools are the closest thing to a story-design assistant over real project files. — [Unveil-gg/twine-mcp](https://github.com/Unveil-gg/twine-mcp)
- PostHog, Sentry and similar analytics/error MCPs exist (Sentry confirmed above). Game-telemetry-specific MCPs weren't found. — [getsentry/sentry-mcp](https://github.com/getsentry/sentry-mcp)

### Inferences
- Design-doc ↔ code traceability for Relic: put stable IDs in the design docs (e.g. `BEAT-jungle-03`), refer to them from level JSON trigger fields and scenario names, and add a `trace(id)` MCP tool that lists every doc section, trigger, C# handler and scenario mentioning that ID, flagging beats with no scenario. Relic's existing `--wiring` tool is a natural base.
- Playtest feedback: Relic's F9 replays could carry a note field. A `playtest_inbox` tool (list notes, attach `--replay ... --until <frame>`, turn a note into a scenario) would turn feedback straight into reproducible checks, using the "every feature ships with a scenario" rule.
- Issue tracking for a solo dev: a GitHub Issues MCP (if the repo is on GitHub) or simply a `docs/todo.md` read by the agent. The heavier trackers (Linear, Jira, Asana) are overkill. (Linear, Asana and Atlassian MCPs appear as available connectors in this environment, which means they exist as MCPs.)

### Gaps
- I found no MCP for balance spreadsheets or game telemetry dashboards. They're also low relevance for a story game.
- I didn't search for game-specific GDD MCPs (beyond hosted generators) or cutscene/timeline authoring MCPs in depth. Treat their absence as "not found in limited search", not "doesn't exist".
- Documentation-generation MCPs (DocFX or XML-doc → markdown) weren't researched. Relic's CODEMAP generator already fills this role.
