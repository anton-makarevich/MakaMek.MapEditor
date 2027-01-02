# MakaMek.MapEditor

A cross-platform standalone map editor for [MakaMek](https://github.com/anton-makarevich/MakaMek), built with .NET 11 and AvaloniaUI.

## Overview

MakaMek.MapEditor is a dedicated tool for creating and editing maps to be used with the MakaMek game. This standalone application allows users to design custom battlefields with various terrain types that can be imported into MakaMek for gameplay.

## Features

- **Visual Map Design**: Intuitive graphical interface for creating hex-based maps
- **Terrain Types**: Support for various terrain types (clear, woods, rough, water, etc.)
- **Map Validation**: Built-in validation to ensure maps are compatible with MakaMek
- **Import/Export**: Save and load maps in MakaMek-compatible formats
- **Cross-Platform**: Runs on Windows, Linux, macOS, Web and Mobile

## Technology Stack

- .NET 11
- AvaloniaUI for cross-platform UI

## Project Status

| Component                 | Build Status                                                                                                                                                                                            | Package/Download                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
|---------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| **Test Coverage** | [![codecov](https://codecov.io/gh/anton-makarevich/MakaMek.MapEditor/graph/badge.svg?token=SGZ3J1MTTY)](https://codecov.io/gh/anton-makarevich/MakaMek.MapEditor)                                                 |                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| **MakaMek.MapEditor**     | [![build](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/mapeditor.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/mapeditor.yml)      | [![NuGet Version](https://img.shields.io/nuget/vpre/Sanet.MakaMek.MapEditor?logo=nuget)](https://www.nuget.org/packages/Sanet.MakaMek.MapEditor)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| **Web Version (WASM)**    | [![Build and Release Browser App](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-browser.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-browser.yml)| [![Try in Browser](https://img.shields.io/badge/Play-in%20Browser-blue?logo=github)](https://anton-makarevich.github.io/MakaMek.MapEditor/)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| **Windows Version** | [![Build Windows](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-windows.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-windows.yml) | [![Download Windows](https://img.shields.io/badge/Download-Windows%20Desktop-orange?logo=data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAADIAAAAyCAYAAAAeP4ixAAAACXBIWXMAAAsTAAALEwEAmpwYAAABE0lEQVR4nO3aMUrEYBDF8R/Y2W1hoa29CF7BwgvoEWw9gI2lF9ADWNraiTarWwhewcJKOytL/UTIQhrjsolk17w/pBnCzDd88xjICyGEZWUV2zjAMS7wgDeMLSAb2MUhTnGFJ3ygNDy9MMIO9nGCSzzi/ZfDlj4a+R6FLazXYufVKMx72PJXjaxgE3s4qg56g2d8VgVea+9PY701Mmo5ClNKn41cd1ik10ZKGpEbKRmtBqIR0YhopIloRDQiGmnivqVOxh3mKjPUCEvDpOW133WYq8xQ40eyR2SPyB5pIhoRjYhGmohGRCOikUF8xP43tkJbo+dlkYyeNi7sWi12tqjW2yDM0EHY013/MHA7V8YQBswXmfZIX4+AWlMAAAAASUVORK5CYII=)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-windows.yml) |
| **macOS Version** | [![Build macOS](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-mac.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-mac.yml) | [![Download macOS](https://img.shields.io/badge/Download-macOS%20Desktop-gray?logo=apple)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-mac.yml)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| **Linux Version** | [![Build Linux](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-linux.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-linux.yml) | [![Download Linux](https://img.shields.io/badge/Download-Linux%20Desktop-yellow?logo=linux)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-linux.yml)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| **Android Version**       | [![Build and Release Android APK](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-android.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-android.yml)      | [![Download Android APK](https://img.shields.io/badge/Download-Android%20APK-green?logo=android)](https://github.com/anton-makarevich/MakaMek.MapEditor/actions/workflows/build-android.yml)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |

## Development Setup

### Prerequisites

- .NET 11 SDK
- Your favorite IDE (Visual Studio, Rider or VS Code)

### Building

1. Clone the repository
2. Open `MakaMek.MapEditor.slnx` in your IDE
3. Build the solution

## Agent Workflows and CI

Automation delegates to the centrally managed [Sanet.Forge](https://github.com/anton-makarevich/Sanet.Forge)
reusable workflows, pinned to the immutable commit
`7f79129bdcbad1a89b89d71c3aae96bf28fe81a8`. Caller workflows keep only the
triggers, secret-free eligibility gates, concurrency policy, permissions,
secrets and repository configuration; review/agent definitions and tooling
come from the trusted default branch or the pinned Sanet.Forge revision, and
skill contents are installed from pinned source revisions by the trusted
`mise run install-skills` task.

### Commands

- **`/oc <request>`** — repository-owner-only OpenCode agent. It must be the
  first word of an issue/PR/review comment (non-bot `OWNER` authors only); the
  shared workflow executes the request, commits changes, pushes a branch and
  opens or updates a pull request. Fork pull requests are refused.
- **`/code-review`** — maintainer (`OWNER`/`MEMBER`, non-bot) command as the
  first word of a PR comment, or an automatic review for same-repository,
  non-draft PRs targeting `main` that changed the codebase. The reviewer runs
  read-only with the vendored `.opencode/skills/code-review` checklist and
  posts structured findings. Stacked `agent/*` branches are skipped for
  automatic reviews but can be requested explicitly.
- **`/remediate-review [review run URL]`** — strictly opt-in maintainer
  command. Without a URL it uses the latest valid review result for the live
  PR head; the reviewed head and base must still match the current PR. The
  remediation agent verifies every finding against the checked-out head and
  linked issue, fixes only valid findings, runs builds/tests/analyzer gate, and
  CI validates the candidate before pushing it to an agent-owned stacked PR
  targeting the source PR's head branch. It never auto-merges; validation
  failure means the candidate is not published. Fork PRs are not supported.

### Coverage and Cocodif

`mapeditor.yml` keeps the existing merge-commit `test` job, Codecov upload
(`codecov/codecov-action`, failing CI on upload error) and dependent NuGet
trusted-publishing job. A PR-only `coverage` job additionally checks out the
pull request head, runs the same Coverlet command with the ViewModels-only
filter

```text
/p:Include=[Sanet.MakaMek.MapEditor]Sanet.MakaMek.MapEditor.ViewModels*
```

and uploads `tests/MakaMek.MapEditor.Test/coverage.opencover.xml` as the
`coverage-mapeditor` artifact. Coverage is deliberately scoped to
`Sanet.MakaMek.MapEditor.ViewModels*` — `src/MakaMek.MapEditor/ViewModels`
including nested wrappers — preserving the existing baseline.

`coverage-comment.yml` is triggered by the completion of the
`MakaMek MapEditor Library` workflow on PRs (serialized per PR with
`cancel-in-progress: false`, skipping `agent/*` branches). It invokes the
pinned shared Sanet.Forge coverage workflow with
`module_workflow_regex: mapeditor`,
`instrumented_source_regex: 'MakaMek\.MapEditor/ViewModels'` and
`cocodif_include: src/MakaMek.MapEditor/ViewModels/**`. The shared workflow
installs Cocodif itself (no local CI installation task is required), posts the
Cocodif diff-coverage sticky comment, and, when uncovered lines are reported,
invokes its nested test coverage agent. The agent loads the
`generate-unit-tests` skill (installed into `.agents/skills` by
`mise run install-skills` from pinned, reviewed source revisions), writes
meaningful xUnit/Shouldly/NSubstitute tests
under `tests/MakaMek.MapEditor.Test/`, and may publish a **stacked test PR** on
an `agent/...` branch targeting the source PR branch. If validation fails, the
candidate is still preserved for review as a **draft** stacked PR and must not
be merged until validation passes; successful validation yields a ready PR.
The agent test process can access the provider key (see Security below).
Nothing auto-merges.

### Analyzer gate

Install the .NET SDK pinned in `global.json`, then run:

```bash
mise run analyzer-gate
# or against another base:
ANALYZER_BASE=origin/main mise run analyzer-gate
# or explicitly changed files:
mise run analyzer-gate -- src/MakaMek.MapEditor/ViewModels/EditMapViewModel.cs
```

The diff-scoped gate uses [Sanet.SharpGate](https://github.com/anton-makarevich/Sanet.SharpGate),
pinned to an exact version in `.config/dotnet-tools.json`; `mise run analyzer-gate`
restores the local tool before running it. Repository settings live in
`tools/analyzer-gate/config.json`. The gate applies both analyzer and style
passes to the reusable editor library (`src/MakaMek.MapEditor`) using the same
deterministic analyzer/Sonar rules as MakaMek, and only the style pass to the
desktop head (`src/MakaMek.MapEditor.Desktop`) and test project
(`tests/MakaMek.MapEditor.Test`). Rules are derived from `.editorconfig`,
code-metrics thresholds in `CodeMetricsConfig.txt` (validated through
`.globalconfig`/CA1509), and the narrow pre-existing allowlist in
`tools/analyzer-gate/exclusions.txt`. Platform-head paths
(`src/MakaMek.MapEditor.Android`, `src/MakaMek.MapEditor.Browser`,
`src/MakaMek.MapEditor.iOS`) are explicitly skipped by the gate because the
shared validation workflow installs the Android and browser workloads and
builds those heads, and validates the iOS head in a separate macOS stage.
The gate is zero-tolerance for new debt; do not add suppressions or new
allowlist entries to hide findings. `.github/workflows/analyzers.yml` runs the
gate on pull requests using the base branch's pinned tool and configuration.

### Required secrets and permissions

| Secret | Required | Purpose |
|---|---|---|
| `OPENCODE_API_KEY` | **Yes** for all agent workflows (`/oc`, PR review, remediation and the coverage/test agent) | Provider credential for OpenCode models. |
| `OPENCODE_BOT_TOKEN` | Optional, preferred for publishing | PAT used by the shared workflows to push agent branches / open stacked PRs. Needs Contents write, Pull requests write and (for `/oc`) Workflows write; a classic PAT needs `repo` and `workflow`, or use a fine-grained PAT scoped to this repository. |
| `RELEASE_TOKEN` | Optional fallback for publishing | Fallback PAT used when `OPENCODE_BOT_TOKEN` is not set, with the same permissions. |
| `CODECOV_TOKEN` | Existing Codecov upload | Keeps the existing Codecov upload working. |

NuGet publishing keeps its existing OIDC trusted-publishing configuration
(`id-token: write` and `vars.NUGET_USER`); no long-lived NuGet API key is
needed and `mapeditor.yml` must keep its filename because the nuget.org policy
is bound to it.

### Security and trusted-base rollout

- **Trusted-base requirement:** the shared workflows read trusted instructions
  and tooling from the base/default branch (for example `AGENTS.md`,
  `tests/AGENTS.md`, `.opencode/agents/pr-reviewer.md`,
  `.opencode/agents/pr-review-remediation.md`,
  `.opencode/agents/test-coverage-writer.md`, the vendored
  `.opencode/skills/code-review/**`, `.editorconfig`, `.globalconfig`,
  `CodeMetricsConfig.txt`, `tools/analyzer-gate/**`,
  `.config/dotnet-tools.json` and `mise.toml`). On the PR
  that first adds them they are absent from the base revision, so the shared
  workflows fail closed with a clear "missing from the base revision" message
  until the change is merged to `main` (the default branch). Merge the
  infrastructure change first, then use the commands on later PRs.
- **Provider key exposure:** the agent shell/test processes can read
  `OPENCODE_API_KEY` from their environment by design (the OpenCode CLI needs
  it); only run these workflows from trusted repository/default-branch code.
  PR-controlled content, issues, commits and coverage reports are treated as
  untrusted data by the agent instructions.
- **Fork boundary:** fork PRs receive only the fork notice from
  `pr-review-fork-notice.yml` (`pull_request_target`, no checkout). `/oc` and
  `/remediate-review` refuse fork PRs; `/code-review` runs from the default
  branch without PR code execution for forks.
- **Secrets stay out of caller gates:** the `command_gate` jobs are
  secret-free; only the pinned shared workflow calls receive secrets and write
  permissions.

## License

The source code for this project is licensed under the GNU General Public License v3.0 - see the [LICENSE](LICENSE) file for details.

## Disclaimer

This is a companion tool for the MakaMek fan-made project and is not affiliated with or endorsed by any commercial mech combat game properties. All trademarks belong to their respective owners.
