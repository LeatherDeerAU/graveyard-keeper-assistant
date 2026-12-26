# Build and test

**English** · [Русский](ru/BUILD.md)

Run commands from the repository root. [First PR](../CONTRIBUTING.md) · [Test suites](#test-suites) · [UI checks](#compare-ui-by-changed-file) · [Release ZIP](RELEASE.md)

Development builds use `KeeperLoader.dll` and a separate runtime. Move the release `KeeperAssistant.dll` out of `plugins` before installing a development build. To build without installing use `--check-only` (Windows `-CheckOnly`).

## Quick check without the game

Install .NET 10 SDK and Python 3.12+ with venv and pip. On Windows use `py -3` in place of `python3`.

```sh
python3 scripts/keeper.py check --suite ResourceGoalTests
python3 scripts/keeper.py check
```

The first command runs one suite. The second runs the [CI check](../.github/workflows/check.yml) for pushes and PRs. The first run needs Newtonsoft.Json and Pillow. Use `KEEPER_DOTNET` and `KEEPER_JSON_PATH` for local dependencies. Register new C# files in [Sources.props](../Sources.props) and tests in the table below. The loader and runtime use C# 5.

## Standard checks

Install the [game and BepInEx](INSTALL.md). Set `KEEPER_GAME_ROOT` to the game directory. The following checks leave the installation untouched and write to `builds/`. Catalog tests require a [fresh export](DATA.md#json-exports) or a capture run with `--single --export`.

### macOS

```sh
export KEEPER_GAME_ROOT="$HOME/Library/Application Support/Steam/steamapps/common/Graveyard Keeper"
python3 scripts/macos/Build-macos.py --check-only --loader --test
python3 scripts/macos/Build-macos.py --check-only --ui-review
```

To use another catalog, add `--catalog /path/to/recipes.json` to the first build. For an SDK outside PATH add `--dotnet /path/to/dotnet` to both.

### Windows

Use PowerShell 5.1 or 7 and the .NET Framework compiler. The variable is optional if Steam finds a single installation.

```powershell
$env:KEEPER_GAME_ROOT = Read-Host 'Folder containing Graveyard Keeper.exe'
$build = ./scripts/windows/Build.ps1 -CheckOnly -Loader -PassThru
./scripts/windows/Build.ps1 -CheckOnly -UiReview
./scripts/windows/Test-Planner.ps1 -RuntimePath $build.path -RequireCatalog
```

For a quick run without a catalog omit `-RequireCatalog`. Supply the regular runtime to `-RuntimePath` so the contract tests exercise that build.

### IDE and installing from source

Open `KeeperAssistant.sln` or run `dotnet build KeeperAssistant.sln --disable-build-servers -m:1`. Add `-p:KeeperManagedRoot=/path/to/Managed` for a custom game library path. Building the solution alone skips tests and installation.

Quit the game before first installation or after changes in `src/Host`. After checking, use the commands for your system.

| Task | macOS | Windows |
|---|---|---|
| Install loader and runtime | `python3 scripts/macos/Build-macos.py --loader --test` | `./scripts/windows/Build.ps1 -Loader` |
| Update only the runtime | `python3 scripts/macos/Build-macos.py --test` | `./scripts/windows/Build.ps1` |

On Mac developers can start the installed mod with `sh scripts/macos/Launch-macos.sh`. For automation use only the [background game copy](../tools/ui-review/README.md#background-capture-on-macos). Windows offers `Start-Watch.ps1`, `Check-Reload.ps1` and `Stop-Watch.ps1` under `scripts/windows/`. The watcher installs changes. Return to the game to accept the update.

## Compare UI by changed file

Preview the affected screens without launching the game. Run `./keeper-qa --changed --plan` on macOS or `./tools/ui-review/capture.ps1 --changed --plan` on Windows. See [UI checks](../tools/ui-review/README.md) for a sample, save copies, screenshots and reports.

## Test suites

Select a suite with `--suite`. Only `ContractTests` requires a built DLL and a platform-specific command above. Full coverage of `PlannerTests`, `QuestHelpTests`, `RecipeTests` and `OptimizationTests` requires a game catalog.

| Suite | Coverage |
|---|---|
| `LanguagePackTests` | Translations and placeholders |
| `BudgetReplayTests` | Replay with numeric fixtures |
| `ResourceGoalTests` | Goals, estimates, zones and sources |
| `AgentCraftClientTests` | Optional Agent connection, order terms, status and recovery |
| `PlannerTests` | Plans and dependencies |
| `LegacyPlanningTests` | Legacy plan compatibility |
| `CarriedInventoryTests` | Backpack, bags and duplicates |
| `RecipeTests` | Recipes, quality, output and methods |
| `ItemLabelsTests` | Names, language and world changes |
| `ItemSalesTests` | Batch prices, funds and buyer selection |
| `GuideTests` | Journal routes and preparation |
| `QuestHelpTests` | Requirements, quest stages and relics |
| `QuestCatalogTests` | Dialogue, topics and character–quest pairs |
| `QuestDesignReviewTests` | Data isolation in UI comparisons |
| `NpcNavigationTests` | Schedules and NPC markers |
| `StateTests` | Migration and safe file writes |
| `SessionTests` | Switching worlds, commands and recovery |
| `DisplayTests` | Window scale, position and bounds |
| `OverlayInputTests` | Mouse capture, focus and release |
| `PopupTests` | Menus, selection and dismissal |
| `QuantitySliderTests` | Quantity and dragging |
| `StorageTitleEditorTests` | Chest names, focus and rebinding |
| `StorageWorldMarkerTests` | Specific chest markers and counts |
| `WorldObjectHitTestTests` | Hover, masks and projection |
| `WorldObjectLabelTests` | F7 labels and draw order |
| `WorldObjectRegistryTests` | Object registry and name cache |
| `WorldObjectInspectorTests` | Hover priority and UI overlap |
| `OptimizationTests` | Indexes, DTO copies, export and retries |
| `DiagnosticsTests` | Diagnostics, limits and archives |
| `LoaderLifecycleTests` | Candidate loading, rejection and timeout |
| `RuntimeLifecycleTests` | Failure isolation and recovery |
| `ContractTests` | Reflection, pointer and SHA-256 |

## Measurements

- **Chest scans on Windows.** `./docs/engineering/probe/Compare-GoalRow.ps1` compares working sources with `HEAD`. Use `-Baseline` for another revision. You need installed game DLLs. For ten chests expect 20 wood overall, 10 in the zone and 10 sources. Optimization reduced visits from 50 to 20.
- **Code complexity.** `pwsh -NoProfile -File docs/engineering/metrics/Measure.ps1 -Baseline HEAD -Output .cache/metrics -Details` compares sources from `Sources.props` against a revision. Requires Git and PowerShell 7.2+ with Roslyn. Inspect `comparison.csv` and both JSON files. Syntax metrics help prioritize review but can miss reflection.
- **Time and memory.** Run the [benchmark on exported JSON](DATA.md#measurements).

## Rebuild HTML

Edit the [English](USER_FLOWS.md) and [Russian](ru/USER_FLOWS.md) walkthroughs together. Both versions use the same original screenshots. Preserve headings used by links and the [screen map](../tools/ui-review/capture/screen-map.json). Update matching thumbnails in `docs/product/previews/` when replacing images.

```sh
npm install --prefix docs/tooling
npx --prefix docs/tooling playwright install chromium
node docs/tooling/build.cjs
node docs/tooling/check.cjs
```

The first two commands set up dependencies. Set `DOCS_BROWSER` for an existing browser. Open the [atlas](product/index.html) locally. The [Nexus gallery](../tools/nexus-gallery/README.md) has its own generator. Keep local reports, archives and save copies in `review/`.
