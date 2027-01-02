# AGENTS.md

Guidance for AI coding agents working in MakaMek.MapEditor.

## Overview

MakaMek.MapEditor is a standalone, cross-platform hex-map editor for
[MakaMek](https://github.com/anton-makarevich/MakaMek), built with **.NET 11**
(pinned in `global.json`), **C# 14**, and **AvaloniaUI 12**. It runs on Windows,
Linux, macOS, Android, iOS, and the browser (WASM).

The map, hex, terrain, and map-generation model lives in the referenced
`Sanet.MakaMek.Map` package; presentation helpers and map config view models
come from `Sanet.MakaMek.Presentation`. This repository owns the editor UI,
editor view models, wrappers, services, platform bootstrap, and editor-specific
localization. Do not duplicate map/terrain rules from the packages here.

## Build & Test Commands

- **Restore/build the solution (platform heads need their workloads):**
  `dotnet build MakaMek.MapEditor.slnx`
- **Build the editor library:**
  `dotnet build src/MakaMek.MapEditor/MakaMek.MapEditor.csproj`
- **Build the desktop head:**
  `dotnet build src/MakaMek.MapEditor.Desktop/MakaMek.MapEditor.Desktop.csproj`
- **Run all tests:**
  `dotnet test tests/MakaMek.MapEditor.Test/MakaMek.MapEditor.Test.csproj`
- **Run a single test class:**
  `dotnet test tests/MakaMek.MapEditor.Test/MakaMek.MapEditor.Test.csproj --filter "FullyQualifiedName~EditMapViewModelTests"`
- **Coverage (mirrors CI):**
  ```bash
  dotnet test tests/MakaMek.MapEditor.Test/MakaMek.MapEditor.Test.csproj \
    /p:CollectCoverage=true /p:CoverletOutputFormat=opencover \
    /p:ExcludeByAttribute=GeneratedCodeAttribute \
    /p:Include=[Sanet.MakaMek.MapEditor]Sanet.MakaMek.MapEditor.ViewModels*
  ```
  CI coverage is scoped to `Sanet.MakaMek.MapEditor.ViewModels*` (the
  `src/MakaMek.MapEditor/ViewModels` folder and nested wrappers).
- **Analyzer gate (changed C# files only):** `mise run analyzer-gate`
  Analyzes changed C# files against `origin/main` (override with
  `ANALYZER_BASE`, or pass explicit files after `--`:
  `mise run analyzer-gate -- src/MakaMek.MapEditor/SomeFile.cs`). The reusable
  editor library gets both the analyzer and style passes (the same deterministic
  analyzer/Sonar rule set as MakaMek); the desktop head and test project get
  only the style pass, and the shared validator builds and validates the
  Android, browser, and macOS iOS platform heads separately, so the gate skips
  those platform-head paths explicitly. The gate is the pinned
  `Sanet.SharpGate` tool (`.config/dotnet-tools.json`) configured by
  `tools/analyzer-gate/config.json`; its rule set is derived from
  `.editorconfig`, code-metric thresholds live in `CodeMetricsConfig.txt`, and
  the narrow pre-existing allowlist is in `tools/analyzer-gate/exclusions.txt`.
  The gate is zero-tolerance
  for new debt: fix findings, do not add `#pragma warning disable` or
  `[SuppressMessage]` for gated rules, and do not extend the allowlist for new
  code. `AG0001` also rejects record members with collection/array types that
  use reference equality; use a class or define explicit equality.

## Dependency injection

- Do not instantiate shared services, resolvers, map/asset/localization
  services, navigation, or other collaborators inside a class. Inject them
  through the constructor so the dependency graph is explicit, testable, and
  replaceable.
- Composition roots are `src/MakaMek.MapEditor/DI/ServiceCollectionExtensions.cs`
  (`RegisterServices`, `RegisterViewModels`) and the platform composition
  roots in `src/MakaMek.MapEditor.<Platform>/DependencyInjection/*Services.cs`
  plus `App.axaml.cs`. Only those places wire the object graph.
- ViewModels are resolved through navigation (`NavigationService.GetViewModel<T>()`)
  or DI, not constructed directly by other screens. The desktop, Android,
  browser, and iOS heads are thin platform adapters: they register platform
  services, supply the scheduler/caching/external-navigation implementation,
  and start the Avalonia application. Keep business logic out of them.
- Collections, locks, value objects, and stateless internal policy objects may
  still be created inline.

## Code style: one public type per file

- Every public type (class, record, struct, interface, enum, delegate) lives in
  its own file named after that type (`EditMapViewModel.cs`,
  `StringToImageConverter.cs`).
- Group closely related types in a folder that matches the namespace
  (`ViewModels/Wrappers/` → `Sanet.MakaMek.MapEditor.ViewModels.Wrappers`).
- Nested private/internal helper types may stay with their owner; the rule is
  about types consumed from outside their file.

## Code style: comments

- Keep comments to a minimum; code should explain itself through clear names
  and structure.
- XML documentation comments on public methods/contracts are fine (docs are
  allowed). Comments explaining non-obvious "why" are fine; avoid comments that
  merely restate code.

## Code style: MVVM and ViewModels

- ViewModels derive from `Sanet.MVVM.Core.ViewModels.BaseViewModel`; wrapper
  view models adapt domain objects for the views.
- Use `field ??= new AsyncCommand(...)` (C# 14 `field` keyword) for lazy
  commands and `IAsyncCommand` from `AsyncAwaitBestPractices.MVVM`. Use
  `ObservableCollection<T>` for UI-bound collections and `SetProperty` /
  property change notifications for bindable state.
- ViewModels receive `ILocalizationService`, loggers, file/PDF/asset/map
  services, and (when needed) an `IScheduler` through DI. Resolve localized
  text with `ILocalizationService.GetString(...)`; do not hardcode user-facing
  strings. Navigation goes through `INavigationService` (supplied by
  `SetNavigationService` in tests / navigation host).
- UI-heavy controls and views belong in `Controls/`, `Views/`, `Styles/`;
  keep logic that can be unit-tested in ViewModels/wrappers/services.
- File-scoped namespaces, nullable reference types, and implicit usings are
  enabled throughout. Follow the existing primary-constructor / constructor
  injection style of the surrounding code.

## Versioning (required for PRs)

`Directory.Build.props` holds a single `<Version>` for all projects. **Every PR
that modifies files under `src/` must bump this version** —
`pr-version-check.yml` fails the PR if the version is not different from
`main`. Bump it as part of your change.
- Increment the version only once per PR.
- Test-only, docs-only, or infra-only PRs do not require a version bump.
- Agents may only bump the **patch** segment (e.g. `0.7.18` → `0.7.19`). Never
  change Major or Minor without explicit human approval.
- Commit messages follow Conventional Commits (`feat`/`fix`/`docs`/`refactor`/
  `chore`/`build`, imperative subject).

## Architecture

This repository is a small Avalonia application/library plus thin platform
heads; dependencies flow inward to the editor library and the referenced
MakaMek packages.

### Projects and layers (`src/`)

- **`src/MakaMek.MapEditor`** (`src/MakaMek.MapEditor/MakaMek.MapEditor.csproj`
  library, namespace `Sanet.MakaMek.MapEditor`) — the testable editor:
  - `ViewModels/` — screen view models (`MainMenuViewModel`,
    `NewMapViewModel`, `EditMapViewModel`, `AboutViewModel`) and UI wrappers
    (`ViewModels/Wrappers/HexViewModel`,
    `HexRenderConfigurationViewModel`).
  - `Views/`, `Controls/`, `Styles/` — Avalonia AXAML views and controls.
  - `Models/` — editor-only models (`ToolItem`, `ToolType`).
  - `Converters/` — value converters.
  - `Services/` — editor-specific services/resources
    (`EditorLocalizationResources`).
  - `DI/` — composition root (`ServiceCollectionExtensions`).
  - Uses `Sanet.MakaMek.Map` (hexes, terrain, maps, factories, bitmasks),
    `Sanet.MakaMek.Presentation` (map config/available maps), MakaMek
    asset/services packages, `Sanet.MVVM.*`, `Sanet.Localization`, and
    ReactiveUI/AsyncAwaitBestPractices.MVVM.
- **Platform heads** — `src/MakaMek.MapEditor.Desktop`,
  `src/MakaMek.MapEditor.Android`, `src/MakaMek.MapEditor.Browser`, and
  `src/MakaMek.MapEditor.iOS`: executable Avalonia heads and composition roots
  only. Each references the editor library and registers its platform
  services/scheduler/caching/external navigation. Keep them thin; no editor
  rules or business logic.
- **`tests/MakaMek.MapEditor.Test`** — xUnit test project referencing the
  editor library. Tests mirror source folders/namespaces and use Shouldly for
  assertions and NSubstitute for mocks; see `tests/AGENTS.md`.

### Data and scene flow

- The map editor owns an editor session around `Sanet.MakaMek.Map.Models.BattleMap`
  and its `Hex`/terrain data. `NewMapViewModel` creates/selects a map through
  `Sanet.MakaMek.Presentation` services/model; `EditMapViewModel` exposes the
  editing tools, selected hex info, terrain/elevation/water/bridge/road
  changes, settings, save/export (including PDF), and close-confirmation flow.
- `HexViewModel` and `HexRenderConfigurationViewModel` wrap map/render models
  for the views rather than duplicating map-domain logic.
- Platform services (file storage, PDF export, images, caching, external
  navigation, scheduler) are supplied by the referenced MakaMek services
  packages and registered per platform in the composition roots.

## Testing conventions

Tests use **xUnit** + **Shouldly** (assertions) + **NSubstitute** (mocks), as
described in `tests/AGENTS.md`. UI (Avalonia views) is intentionally excluded
from coverage; keep logic in ViewModels/wrappers/services so it can be tested
without a display. Use real `BattleMap`/`Hex`/terrain objects from
`Sanet.MakaMek.Map` where practical and mock services/loggers/navigation.
Pass `ImmediateScheduler.Instance` for deterministic scheduler behavior and
call `SetNavigationService(...)` on view models in tests.

## Skills and MCP tools

- Repo-local skills are installed to `.agents/skills` with
  `mise run install-skills` from pinned, reviewed source revisions:
  `sanet-mvvm` (ViewModels, commands, DI and navigation — consult even for
  small ViewModel changes), `style-avalonia-app` (AXAML/styles),
  `generate-unit-tests` (xUnit/Shouldly/NSubstitute tests — required by the
  test coverage agent), `coverage-check`, `navigate-docs`, `find-skills`,
  `tdd`, `triage`, and `handoff`.
- OpenCode-native skills live under `.opencode/skills/`. The vendored
  `code-review` skill (with its references) is the checklist used by the PR
  Review workflow; keep its upstream attribution and sync it deliberately in
  its own change.
- Prefer Serena MCP tools (`initial_instructions`, symbol overview/find/
  references, diagnostics) and Rider/IDE symbolic tools when available instead
  of reading whole files blindly.

## Automation and PR workflows

See the "Agent workflows and CI" section in `README.md` for `/oc`,
`/code-review`, `/remediate-review`, coverage/Cocodif behavior, required
secrets, trusted-base rollout, and analyzer-gate details. Agent definitions
live in `.opencode/agents/`; CI workflow callers are in `.github/workflows/`
and delegate to the pinned Sanet.Forge workflows.
