# Comparing UI changes

**English** · [Русский](README.ru.md)

## Preview a plan without the game

Run the command for your platform from the repository root. You need Python 3.12+ and Git.

| macOS | Windows |
|---|---|
| `./keeper-qa --group rd --quick --plan` | `./tools/ui-review/capture.ps1 --group rd --quick --plan` |

Look for `Frames per pass — 6`. You should see three RU/EN pairs for estimates, keyboard focus and backpack inspection. For your own edits replace the flags with `--changed --plan`. Add `--base origin/main` for committed changes.

Plans and reports default to English. Add `--report-lang ru` for Russian labels. Use `--lang en` independently to select only English game screens.

To capture screenshots, prepare a save copy on [macOS](#background-capture-on-macos) or [Windows](#automatic-capture-on-windows), then run [automatic checks](#automatic-checks). Use [manual comparison with F10](#manual-comparison-with-f10) only to experiment with two versions of a panel.

## Background capture on macOS

The tool runs a separate Graveyard Keeper 1.407 process with Metal. An active macOS graphical session is required. Unity `-batchmode` loaded the world at only 640×480 on the test Mac. Capture therefore uses an application that cannot activate, with transparent, click-through windows. Activation or keyboard focus stops the process with code 72. Unity `ScreenCapture` needs neither screen recording nor desktop control.

The sandbox is silent from startup. Its macOS profile blocks game access to Core Audio services. Expect the FMOD message `running on emulated software output with no sound` in `player.log`. The plugin also keeps `AudioListener` at zero while audio events progress. System volume and the ordinary game stay unchanged.

Install the [game and macOS x64 BepInEx](../../docs/INSTALL.md#macos), Rosetta on Apple Silicon, Command Line Tools with x86_64 support, .NET 10, Python 3.12+, Pillow, Git and `/usr/bin/sandbox-exec`. Capture works without installing the mod in Steam. Run from the root using save copies.

Quit the game. Copy a matching numbered `.dat` and `.info` pair from `~/Library/Application Support/unity.Lazy Bear Games.Graveyard Keeper` to a separate directory. Substitute your paths below. The wrapper finds Pillow after `check`. Set `KEEPER_DOTNET` if the SDK is outside PATH.

```sh
python3 scripts/keeper.py check
./keeper-qa --group rd --quick --plan
./keeper-qa --save /path/to/2.dat --single --case calendar-ru,tomorrow-ru --strict --export
./keeper-qa --save /path/to/2.dat --save /path/to/1.dat --single --case calendar-ru,tomorrow-ru
./keeper-qa --save /path/to/2.dat --case calendar-ru --verify-repeat --watch --strict
```

- Game lookup uses `--game`, `KEEPER_GAME_ROOT` or the default Steam path. Use `--save` or `KEEPER_QA_SAVE`. Default resolution is 2048×1280. If rejected, choose a mode from `player.log` with `--width` and `--height`.
- The tool clones the app into `.cache/` using APFS, builds a loader and copies only BepInEx core. The macOS profile permits game writes in the copy and new report directory. It blocks network, live saves and Steam userdata. Only the copied pair becomes slot 25. The plugin checks directory redirection before loading. A failed launch never falls back to the normal app.
- Results go in `review/` or a fresh `--output` directory. Open `compare.html` for one slot or `index.html` for several. Each slot gets a fresh process. Normal `--watch` takes one slot. `auto` allows a second profile. Create an empty `stop` in the report root to finish watching. Loader or driver changes restart the sandbox.
- On exit `--export` copies available `recipes.json`, `state.json`, `blueprints.json` and `loader-status.json` into the report. Run `python3 scripts/macos/Build-macos.py --check-only --loader --test --catalog /path/to/recipes.json` for a current catalog. Add `--dotnet "$KEEPER_DOTNET"` for an SDK outside PATH.
- For linker error `unknown architecture arm64e.x1` on SDK 27.0, select a compatible installed SDK with `SDKROOT`. The test Mac used `export SDKROOT="$(xcrun --sdk macosx26.5 --show-sdk-path)"`.
- Some scenarios need specific progress. `rd-budget-ru` needs a known station zone. An early save can correctly show an empty screen and fail the assertion. Inspect `results.json` and the PNG. Use `calendar-ru` and `tomorrow-ru` to compare saves without that assumption.

### Test a craft order on macOS

Use the optional local Agent build with a disposable copy of a slot and its matching `.info`. Pick one [order case](capture/cases-orders/) per launch. Make sure its recipe, expected inventory changes and available stations match your copy. Never point a run at personal saves. Specify an existing directory for temporary sandbox files.

```sh
./keeper-qa --single --strict --save "$COPY/25.dat" --sandbox-parent "$WORK" \
  --agent-plugin "$AGENT/Agent.dll" --after "$RUNTIME" --assistant-loader "$BUILD/KeeperLoader.dll" \
  --cases tools/ui-review/capture/cases-orders/meat.json --output "$WORK/meat-report"
```

`RUNTIME` is the path to the exact development runtime DLL. Omit `--assistant-loader` to compile the loader from source. Use trusted DLLs only. The driver selects the recipe and fills numeric fields. It calls visible Unity buttons through the capture probe. It does not simulate physical clicks or keys. Each order uses real game resources. The harness checks position and spending during preview, the final inventory deltas and the wallet. Inspect the screenshots, `*-order.jsonl` and DLL hashes in `capture-job.json`.

The test slot used eight red apples, sixteen sticks, one piece of flesh, a cooking table and an oven. `manual` and `fuel` interrupt just after the first debit. `reopen` leaves the recipe and returns from search. `narrow` checks English at 200%. `nails` expects a refusal on a save without an anvil. To compare Assistant on its own run `--base <revision> --case order-card-ru,order-card-en,draft-ru,draft-en --verify-repeat --strict` with the same save copy and no Agent.

In [fromchest](capture/cases-orders/fromchest.json) the player starts with exactly one piece of flesh. The setup uses the game's chest window to move it to the nearest available chest within 160 game units. This requires a chest with no flesh and a free slot. Only this execution case requests the move with `agentStoreBefore`. The order starts with no flesh in the bag. Check `chest-before-order.png`, `chest.jsonl` and the withdrawal frame. The test verifies both inventories before the move, after storage, on collection and after cooking.

## Automatic capture on Windows

Use CPython 3.12+ with Pillow, NTFS for the temporary directory, .NET Framework with a C# 5 compiler, BepInEx 5 x86 and a matching copied `.dat`/`.info` pair. A separate process runs in the temporary directory with a loader built from current sources, BepInEx core, executables and the copied slot. Junctions to the real `Graveyard Keeper_Data` and `MonoBleedingEdge` folders are used read-only. Even on exceptions, cleanup removes junctions first and compares original filenames, sizes and modification times.

Quit the game. Copy e.g. `2.dat` and `2.info` from `%USERPROFILE%\AppData\LocalLow\Lazy Bear Games\Graveyard Keeper` into another directory. Slot 25 is assigned inside the test environment. Supply the copy with `--save` or set the variable in your terminal.

```powershell
py -3 scripts/keeper.py check
./tools/ui-review/capture.ps1 --group rd --quick --plan
$env:KEEPER_QA_SAVE = "C:\QA\2.dat"
./tools/ui-review/capture.ps1 --single --case calendar-ru,tomorrow-ru --strict --output review/first-run
```

## Automatic checks

Prepare your platform once as above. Coverage requires .NET 10 SDK with Roslyn on both platforms. Pass a late save to `--save` and optionally an early one to `--early-save`, each with a matching `.info` copy. With `KEEPER_QA_SAVE` and `KEEPER_QA_EARLY_SAVE` set, run `./keeper-qa auto`. On Windows use `./tools/ui-review/capture.ps1`.

```sh
./keeper-qa auto --save /path/to/2.dat --early-save /path/to/1.dat
```

The command watches changes against the commit at startup. On a clean tree it waits until the first relevant edit to build and start Unity. Open the printed `index.html` link and keep it open for automatic updates. Create `stop` beside it or press Ctrl+C to finish.

| Goal | Add |
|---|---|
| Preview selection only | `--plan` |
| Capture once | `--once` |
| Sample each feature | `--quick` |
| Compare with a revision | `--base <revision>` |
| Check estimates, navigation and hints on a clean branch | `--once --group rd` |
| Check selection and rebuild index | `--audit` |

**World state.** Today, tomorrow and keyboard day selection use the early save if supplied. Other views use the main save. Each profile gets a separate world copy. Host, plugin, driver, save or build membership changes, time travel and teleportation start a fresh copy. Ordinary runtime edits hot-swap the DLL. Failed reload retries from the original save. Restart the command after editing the Python scripts themselves.

**Frame selection.** [screen-map.json](capture/screen-map.json) defines the minimum. Run `./keeper-qa --group rd --plan` for current item, estimate, navigation and report cases. `diagnostics` covers menus and ZIP creation in both languages at 100, 150 and 200%. For a normal Git diff the index adds cases that executed changed methods. `impact.json` and cards identify file, line and method. Map rules cover new sources, fields, code outside measured methods and known translation keys. `--quick` samples groups. `--file` without a diff uses rules alone.

**Full audit.** The watcher captures the entire registry on the first change without a current index and every 20 runs thereafter. Change this via `--audit-every N`. `--once`, `--quick` and `--lang` skip automatic audits. Explicit `--audit` runs once even on a clean tree.

Roslyn instruments only a temporary baseline from `git archive`. After and its repeat use regular builds. The driver logs method numbers in `before/coverage.jsonl` from case opening to capture on Unity's main thread. Loading and fast-forward are excluded. Background calls during rendering can appear. The reverse index in `.cache/qa-coverage/` depends on base sources, OS, resolution, presets, driver and contents of both save pairs. It lasts seven days and updates only after all frames arrive.

**Read the report.** Changed frames and issues appear first. Choose “All” for all. In `audit.json` compare `predicted` with `changed`. Stable misses appear in `missed`, incomparable or unstable frames including moving backgrounds in `inconclusive`. Review `unselectedIssues` even with no misses. `refreshed` uses the new index. `auto` includes `--verify-repeat --strict`. Failed assertions, repeat differences or audit misses return 2. Review stable pixel changes manually. See [checking conditions](#checking-conditions) for comparison rules and original PNGs.

### Select screens by code

For capture set `KEEPER_QA_SAVE` or add `--save` with a copied save. `--list` and `--plan` work without a save or Pillow. Both wrappers look for Pillow in `.cache/capture-env`, `.cache/check-env` and system Python. Replace `./tools/ui-review/capture.ps1` with `./keeper-qa` on macOS.

```powershell
./tools/ui-review/capture.ps1 --changed --plan
./tools/ui-review/capture.ps1 --changed
./tools/ui-review/capture.ps1 --group sales,quests --quick --watch
./tools/ui-review/capture.ps1 --file NpcLocations.cs --plan
./tools/ui-review/capture.ps1 --case wine-ru
./tools/ui-review/capture.ps1 --list
```

`--changed` compares with HEAD including staged files, deletions, both sides of renames and unignored new files. Comparing with a commit includes local edits. For an existing branch use e.g. `--changed --base main`. For a separate mod checkout pass its root via `--repo`. The tool uses its own map and drivers with Git, sources and builds from that checkout.

```powershell
./tools/ui-review/capture.ps1 --repo "C:\work\other-checkout" --changed --base main --group night
```

Windows finds the game via `KEEPER_GAME_ROOT` or Steam. Output defaults to a new directory in the tool repository’s `review/`. Override with `--game`, `--save` and `--output`. The baseline comes from a temporary `git archive`. Both sides use `Build.ps1 -CheckOnly` without installation or branch switching. If passing DLLs with `--before` and `--after`, check their revisions separately.

| Task | Options |
|---|---|
| One language | `--lang ru` or `--lang en` |
| Sample groups | `--quick` keeps RU/EN pairs from `quick`. Inspect `--group rd --quick --plan`. For `sales,quests` this selects wine and active quests. Explicit `--case` stays. `smoke` keeps four scales |
| Explain selection | `--changed --plan`, `--file src/Game/NpcPresence.cs --plan` or `--case wine-ru --plan` |
| Shared theme and size | `--group smoke` gives 32 frames, four scales per tab and language |
| Initial world | `--group world` for F7 and crop hover |
| Night or Bishop visit | `--changed --group night` or `--group visits`. Allow time for simulation |
| Repeat one frame | Copy `--case` and its ID from the card. Repeat `--base` and `--repo` for committed edits |
| Repeat a set despite map changes | `--cases path/selected-cases.json` with the same resolution, slot and builds |

Group and explicit IDs are deduplicated. Repeat `--file` per path. Unknown runtime sources trigger `smoke` with a warning. Documentation-only or test-only changes get a no-frame explanation. Specific known keys in `InterfaceText.cs`, `GoalText.cs` and `translations/en.template.json` select by prefix. Shared logic changes keep full `smoke`. With `--repo`, report code links point to the tested checkout and reference material to the tool checkout.

Expand a group in `compare.html` and select a frame ID. Cards link back to groups and source paths. `impact.json` records reasons, guide sections, image names and slide IDs to review. Pixel changes can come from the background. Keep the local checkout in place for links.

In `--changed --watch` a changed set triggers fresh baseline captures. Later iterations update only `after`. Both builds finish before advancing time. Returning to the original day restarts the game copy. For sensitive NPC paths run `night` and `visits` separately from slot load.

### Add a screen

1. Add a state to [main](capture/cases-full.json), [world](capture/cases-world.json) or [NPC](capture/cases-npc.json) cases. New screen types need driver changes and `TITLES` in `capture_report.py`.
2. In [screen-map.json](capture/screen-map.json) specify root-relative globs, IDs and related sections. `wine` expands to `wine-ru` and `wine-en`. Exact preset IDs stay single. `also` suggests another fast-forward run. Reference English level-three headings in [UI_GUIDE](../../docs/UI_GUIDE.md), level-two headings in [USER_FLOWS](../../docs/USER_FLOWS.md) and IDs in [gallery.json](../nexus-gallery/gallery.json). Add Russian labels for headings and case titles in [report.ru.json](capture/report.ru.json).
3. Update the [component list](../../docs/UI_GUIDE.md#which-screens-to-check) and its Russian counterpart, then run `python -m unittest discover -s tools/ui-review/capture`. Tests cover paths, sections, frames, slide IDs and preset coverage.

### Explicit paths

Set `KEEPER_GAME_ROOT`, `$baselineDll` and `KEEPER_QA_SAVE` as above. Use a fresh output directory per run.

```powershell
$after = ./scripts/windows/Build.ps1 -CheckOnly -PassThru
$qa = "tools/ui-review/capture"
$common = @("--game", $env:KEEPER_GAME_ROOT, "--save", $env:KEEPER_QA_SAVE, "--after", $after.path)
./tools/ui-review/capture.ps1 @common --before $baselineDll --watch --output "review/notebook-run"
./tools/ui-review/capture.ps1 @common --single --cases "$qa/cases-full.json" --output "review/notebook-full"
./tools/ui-review/capture.ps1 @common --single --cases "$qa/cases-world.json" --width 1920 --height 1080 --output "review/notebook-world"
./tools/ui-review/capture.ps1 @common --scan --output "review/notebook-scan"
py -3 scripts/keeper.py check
```

- Defaults capture `before` and `after`. Add `--verify-repeat` to repeat the latter. `--single` accepts only `--after`.
- With `--watch`, edit runtime sources, `Sources.props` or `translations/en.template.json` to rebuild and write `iteration-001/`, `iteration-002/` and so on. Keep directories together because baseline frames may live at the root or in earlier iterations. Edit a `--cases` JSON during a run to reuse DLLs if only that file changed. Changing the set recaptures Before. Restart for resolution changes. Stop with Ctrl+C or a `stop` file at the first report root.
- Filter `compare.html` by language, case, changes or issues. Compare side by side or click the frame to toggle versions. “Zoom to change” zooms both to the same local difference. Links underneath open full PNGs. Defaults are 2560×1440 on Windows and 2048×1280 on Mac. Compare within one OS and resolution. `frames.jsonl` records revision, window coordinates, day, phase, zone and time since build request.
- `results.json` includes changed pixel count and iteration time including rebuild. Compare notebook and HUD bounds or the full world frame. Different sizes align top left without stretching. Missing pixels count as differences. Movement is recorded separately. `repeatChangedPixels` compares the repeat to `after`.
- `--scan` logs six days in `npc-transitions.jsonl` and measurement boundaries in `world-clock.jsonl`. See [world research](capture/WORLD_CONTROL_RESEARCH.md).

### Checking conditions

Start the tool once for quick iterations. [State fixtures](capture/cases-states.json) include ten cases per language.

```powershell
./tools/ui-review/capture.ps1 --group states --quick --watch
./tools/ui-review/capture.ps1 --group states --verify-repeat --strict
./tools/ui-review/capture.ps1 --group hud --opaque-hud --verify-repeat --strict
```

- **Conditions.** Open “Issues”. Compare screen, mode, language, scale, day, weekday, phase and zone. When `view` is present, also compare actual tab, item, quest, scroll, NPC query and fixtures. Notebook size is checked. HUD height depends on content and stays a visible difference. Movement and resizing are tracked separately. Fractional time `k` is diagnostic.
- **Repeat.** `--verify-repeat` recaptures After and compares pixels, conditions, geometry and checks. For motion behind a translucent `goal-hud` try `--opaque-hud` to force 100% opacity for that frame. Also check the regular appearance without the flag.
- **Outcome.** Expected visual changes between builds are fine. Inspect `ok`, `incomparable`, `problems` and `cases[].issues` in `results.json`. Incomparable pairs retain `changedPixels` but stay outside the changed filter. Resolved baseline failures remain explanatory. `--strict` returns 2 after writing a report with issues. `--watch` continues until stopped. A clean `stop` file exit uses the last iteration.
- **Old captures.** `./tools/ui-review/capture.ps1 --recheck "review/notebook-run" --strict` creates a separate report from PNGs and logs without building or starting the game. Use a fresh `--output` if desired. Keep the original baseline alongside watched iterations. Older logs only supply previously recorded fields. Allow space for PNG copies and keep run files accessible.

### Checking labels and buttons

For window and HUD captures the plugin reads IMGUI labels and buttons during the final Repaint. Each `results.json` case has `textAudit`. `samples` counts labels, `identifiers` lists possible internal IDs and `overflow` flags potential width shortages in pixels. Strings like `wood_plank` appear under issues. Preset chest names are excluded. Review width candidates visually because style padding affects measurement. The test covers clipped single lines. Inspect wrapping, overlaps and shortened strings manually.

No readable labels or a solid region of at least 96 × 96 pixels fail strict checks. Baseline issues remain explanatory. Old logs without `textAudit` still support image checks. Before teleporting, the tool finishes comparison and repeat at the current location. Teleport briefly unpauses the game and can affect NPC availability.

Run these three additional sets on the current build. To compare DLLs replace `--single` with `--before` and `--after`. With moving backgrounds repeat window or opaque HUD cases only.

```powershell
./tools/ui-review/capture.ps1 --single --cases tools/ui-review/capture/cases-buttons.json --strict
./tools/ui-review/capture.ps1 --single --cases tools/ui-review/capture/cases-routes.json --strict
./tools/ui-review/capture.ps1 --single --cases tools/ui-review/capture/cases-sources.json --strict
```

- [Buttons](capture/cases-buttons.json) tests navigation from empty goals to recipes or quests and back to Now. `chooseRecipe`, `openQuests` and `backToNow` send Enter to a visible IMGUI button. The button response and tab after deferred action are checked. The OS receives no events. Test physical mouse hit areas and Esc separately.
- [Ingredient sources](capture/cases-sources.json) tests both lentil marker buttons after opening chest `3562` in the test world. In `recipe-craft` use a single `markSource` with zero-based `ingredientIndex` and `sourceIndex`. The button must be visible from the start. The tool compares marked container ID with the calculated source. A save with one chest fails the second case.
- [Routes](capture/cases-routes.json) covers `buildZone`, `markStation` and `fixture.crafted`. The tool invokes the production result handler and checks the counter without crafting in-game. `home-chest` is beside the home chest in the test save.

### Fixtures and actions

Copy cases into local JSON outside the repository. Supply `--cases` and validate with `--plan`. The driver builds separately and changes only test data on a copied slot. Backpack, name and opacity overrides reset after each frame.

| Field | Behavior |
|---|---|
| `goalMode` | Default `craftMore` or `have` for `pinDraft` and the recipe goal |
| `fixture.inventory` | Set backpack quantity to `count`. Choose one selector per entry, `item` ID, zero-based `ingredientIndex` or `output: true` for recipe output. Zero removes that ID’s stacks. Chest contents remain |
| `fixture.openedStorages` | IDs opened in this save, e.g. `["3562"]`. Rebuild the snapshot with temporary opened flags, check each ID and restore afterwards. Older builds check existence only |
| `fixture.storageNames` | Supply `name` and one selector, string `id`, `contains` with an item ID for the largest stock, or `empty: true` for the first empty chest ordered by ID |
| `pinGoal` | Pin without opening the goal page in `calendar`, `npc-search` or `quest-card`. `fixture.hudVisible` controls the panel and `fixture.hideGoal` hides one goal |
| `compare` | `window` for a visible notebook, `hud` for an overlay, `screen` for a full frame. `goal-hud` defaults to its real bounds. Other screens with the notebook hidden use the full frame. `opaqueHud: true` lasts one case |
| `fixture.markedNpc`, `steps` | Initial marker and actions in `npc-search` |

Sample batch and marker transfer with a Russian search query

```json
[
  {
    "id": "partial-ru", "screen": "recipe-craft", "language": "ru", "percent": 150,
    "item": "ink:ink_jar", "pinDraft": true, "quantity": 10,
    "fixture": {"inventory": [{"ingredientIndex": 0, "count": 1}]}
  },
  {
    "id": "route-ru", "screen": "npc-search", "language": "ru", "percent": 150,
    "fixture": {"markedNpc": "npc_tavern owner"},
    "steps": [
      {"action": "searchNpc", "query": "Адам"},
      {"expect": {"resultNpc": "npc_potter", "markedNpc": "npc_tavern owner"}},
      {"capture": "found-ru"},
      {"action": "inspectNpc", "npc": "npc_potter"},
      {"expect": {"query": ""}},
      {"capture": "inspected-ru"},
      {"action": "markNpc", "npc": "npc_potter"},
      {"expect": {"markedNpc": "npc_potter"}}
    ]
  }
]
```

The driver waits for rendering before each action. Each `capture` becomes a separate case with all preceding steps. A final action without `capture` uses the main ID. Use unique IDs for all frames. Also available are `clearMark` and `{"marked": false}`. `resultNpc` looks for an ID among results. To check marker retention after selection add `"markedNpc": "npc_tavern owner"` to the expectation after `inspectNpc`.

Actions operate programmatically through panel state and navigation. Character selection uses `InspectNpc` or reproduces older inline handler logic. Check mouse hit targets, labels, clipping and usability separately.

### Scenarios

Default selection takes ten RU/EN frames. The [full set](capture/cases-full.json) has 37 cases per language and needs calendar preview and available-quest filtering. [World control](capture/cases-world.json) and [NPC extras](capture/cases-npc.json) are separate. All use copied slot 25.

Each JSON array entry needs a unique lowercase Latin alphanumeric or hyphenated `id`, `screen`, `language` (`ru` or `en`) and `percent` (100–200). Optional fields include `title`, `scroll`, `windowWidth` and `windowHeight`. Lower the scale to fit short displays.

| screen | Parameters |
|---|---|
| `calendar`, `npc-search` | `dayOffset` 0–5 selects without fast-forward. `query` searches in the frame language |
| `quests`, `quest-card` | Lists support `filter` values `active`, `available`, `hud`, `completed` and `query`. Cards take `questId` or `query`, optionally `expandFinder` and `expandDialogue` |
| `recipes-catalog` | `query` and `filter` values `all`, `now`, `missing`, `no-station` |
| `recipe-craft`, `recipe-chain`, `recipe-methods`, `recipe-uses`, `recipe-sales` | `item` ID. In crafting `pinDraft: true` opens Craft more for `quantity` |
| `stock-items`, `stock-storages` | `query`, `expandItem` and string `storage` ID. `markStorage: true` marks that container or the largest stock of the item |
| `goal-page`, `goal-hud` | `item` and `quantity` define a craft goal. Use `questId` for a quest HUD. `showHud` and `hideWindow` control visibility |
| `world-f7`, `world-crop` | World labels or hover over a visible crop. Optionally select `item`. Elsewhere use `worldLabels` |
| `native-map`, `native-chest` | Pass `npc` for the map or `item` and `location` for a nearby chest |

`location` accepts `yard`, `home`, `garden`, `morgue`, `tavern`, `pottery`, `witch-hill` and `lighthouse`. Time advances only forward to `weekday` (0–5) and/or `phase` (`night`, `morning`, `day`, `evening`). World state persists between frames. Each pass through a time group without an explicit `location` starts at the group's initial player position. Repeats may land a week later. For comparable time skips start separate sessions from the same slot copy.

## Estimates, navigation and hovered items

Set `$save` to the copied save. List RU/EN pairs with `--group rd --plan`. The `focus` and `focus-release` pair waits for repaint and checks the header and row highlight. Include both at one language and scale. Baselines lacking the feature keep their original view on the left with a note in `view.fixture`. A missing required API on the right stops the run.

```powershell
$build = (./scripts/windows/Build.ps1 -CheckOnly -PassThru).path
./tools/ui-review/capture.ps1 --save $save --group rd --before $build --after $build --verify-repeat --strict
```

For strict repeat checks use the same capable build on both sides. With `--base main`, differing tabs and fixtures are expected to be incomparable. Use `hideWindow` on `pack` or `workbench` for the native screen before transition.

The tool waits two repaints between actions. It passes a real slot or recipe object to the handler and invokes navigation programmatically. Physical keys, controller connection and pointer position remain untested.

- With `hideWindow`, item cases supply a real cell through a test override of `UICamera.hoveredObject`. The frame records hint and cell coordinates after the game delay. Trade opens without a transaction.
- Estimates use separate snapshots with 10 or 14 planks. `rd-budget-stock` and `rd-budget-return` use IMGUI to select the material and return. In `rd-budget-remote` four of ten planks are outside station zones.
- Compare requested and rendered workbench methods. `rd-retarget` simulates text focus. `rd-focus-pad` enables controller mode and reads rendered header labels for LB/RB, A, B and #11 → disabled → L3. `rd-focus-narrow` uses width 540.
- `rd-pack-tip` and `rd-launcher` compare only F6 and F8 hint regions. Full PNGs remain alongside. For a frame after first Esc use `experiment: "return-list"` in `recipes-catalog`. For a focused menu use `experiment: "focus-menu"` in `calendar`.

### From estimate to regression test

Start at the root with a late save and known station zone. On Windows replace `./keeper-qa` with `./tools/ui-review/capture.ps1` and `python3` with `py -3`. For comparison with a commit add `--base <revision>`. Use a fresh output directory.

```sh
./keeper-qa --save /path/to/copy.dat --group budget --case rd-report-ru --verify-repeat --strict --export --output review/budget
python3 scripts/keeper.py report review/budget
```

Open `review/budget/compare.html`. `rd-report-ru` creates a report with budget inputs. Supply one ZIP from `review/budget/reports` to [reproduce](../../docs/DIAGNOSTICS.md#reproduce-a-material-allocation). Include only the Unity summary lines and relevant crops in a PR. Keep ZIP and report directory local.

## PR and release summary

Pass directories containing `capture-job.json` and `results.json` to `python3 scripts/keeper.py report review/run/late review/run/early`. Supply one directory for one save. Paste Unity summary lines into the PR, inspect local HTML and attach only necessary crops. After `--export` add `--game "$KEEPER_GAME_ROOT"` for seven microbenchmarks. Local `benchmark.json` records input hashes. Compare on the same inputs with `tools/Benchmark.py --baseline <previous.json>` and regular catalog, snapshot and game folder arguments.

[Candidate verification](../../docs/RELEASE.md) takes a trusted ZIP via `--package` and enables export, repeat and strict checks. Public CI runs portable tests only.

## Manual comparison with F10

`tools/ui-review` builds a separate diagnostic runtime for comparing production and experimental panels on one detached game snapshot. Regular builds exclude these sources. The Stock scenario compares search, filters and navigation from recipes with identical data.

## Components

- `DesignReviewState` holds copies of the snapshot, catalog and temporary navigation. `QuestDesignReviewTests` checks isolation from live state and user files.
- `OverlayDesignComparison` shows A/B and side-by-side modes. Call `Prepare` before replacing `GUI.skin`, then `Render` and finally `Dispose` on shutdown.
- Stock **A** uses `InventoryPanel` and **B** uses `InventoryPanelCandidate`. Use Recipes to check the round trip to material stock.
- Old baselines and other candidates are source material for future experiments. Before starting, copy the current panel into the baseline. Afterwards remove unused variants from `UiReviewSource` in `Sources.props`.

The flag adds `UiReviewSource`, `KEEPER_UI_REVIEW` and F10 access. Plain builds use production panels only.

## Run on Windows

Stop the normal watcher to prevent it replacing the diagnostic build. Run from the repository root.

```powershell
./scripts/windows/Stop-Watch.ps1
./scripts/windows/Build.ps1 -UiReview -CheckOnly
./scripts/windows/Test-Planner.ps1
./scripts/windows/Build.ps1 -UiReview
```

An installed loader picks up the runtime without restarting. Afterwards install a regular build without `-UiReview`.

## Run on macOS

```sh
python3 scripts/macos/Build-macos.py --ui-review --test
```

If the SDK is outside PATH, add `--dotnet /absolute/path/to/dotnet`. IDE builds accept `-p:KeeperUiReview=true` and skip installation. Afterwards build without `--ui-review`.

## Use comparison mode

After loading a save, the diagnostic build opens comparison once. Reopen with **F10** (Fn+F10 on some Macs) or the A/B comparison button. Select Stock or call `Open(3)`.

Before (A), After (B) and side by side share a snapshot and navigation. Choose 100/125/150/200%. If both panels cannot fit, side by side shows B and an explanation. Refresh data preserves the selected scenario. Reopening captures a new live snapshot.

Check the Stock candidate for an explicit material filter and allowed qualities, Show all stock, free text across stock, round trips between a recipe and Stock, expanded storage locations and container marking.

Markers change only in the copy. A message replaces navigation to technologies and quests outside the comparison. Closing or hot reload discards candidate choices and leaves the live UI alone. F8 or Close exits. Escape may also pause the game.

## Manual checklist

1. Open a material with several allowed qualities from a recipe. B should show the filter and only matching qualities.
2. Search by text, restore the full list, expand locations, mark one and return to the original recipe with the chain expanded.
3. Check A, B and side by side at 100–200%, long text, an empty list and the end of scrolling.
4. Refresh, close, reopen and hot reload. Live filters, marker, pins and settings should stay unchanged.

If you adopt a change in the live panel, check a normal Unity build with existing settings. See [UI rules](../../docs/UI_GUIDE.md).

When given a release ZIP, the sandbox loads the exact plugin from the ZIP. A runtime copy outside the game is only a compiler reference for the driver. A runtime directory or `current.txt` in the sandbox fails the run. The summary checks the version, a single activation and matching diagnostic reports.
