# Local bug reports

**English** · [Русский](ru/DIAGNOSTICS.md)

See [Report a bug](USAGE.md#report-a-bug). Gear → About shows `environment.mod` and `build`, the first 10 characters of the active runtime SHA-256. Release ships one DLL. Restart the game after updating.

To check an installation from a checkout, run `python3 scripts/keeper.py doctor --game "/path/to/Graveyard Keeper"`. This reads the installed files and last loader status.

## What survives a failure

KeeperLoader owns the event history. It optionally calls `ConfigureDiagnostics` before runtime initialization. An old runtime can still run. A missing or failed runtime leaves a ZIP button on the loader banner. If the loader itself cannot start, that button is unavailable. A hard crash can interrupt a pending write. Check the latest completed `error-*.zip` before restarting.

The runtime sends component codes, timings, counts and exceptions. The loader accepts known codes, groups failures by component and exception class, and keeps up to four mod method names. It emits one BepInEx warning per group per world, including alternating failures. The history covers up to 500 events and 64 failure groups. Trace mode adds timing samples and scan events for up to five minutes. It survives F9 in Development. Leaving the world clears the current session context. Existing archives remain separate.

Creating a report copies the counters and event references on the Unity thread. The optional calculation runs against the current goal snapshot. Compression and publication run on a worker. There is at most one manual and one automatic job in flight. A failed manual write can be retried. A new failure group triggers a checkpoint, repeated errors are coalesced for one minute. If a checkpoint write fails, the loader retries after one minute or at shutdown, even without another error. Changing worlds cancels the pending retry. The loader never uploads files, pauses the runtime to capture a report or truncates BepInEx logs.

The reports directory contains manual `report-*.zip` and automatic `error-*.zip` archives. Cleanup at startup and publication caps each archive at 512 KiB, retains five error archives and removes files older than 14 days. The oldest of five valid checkpoints is retired only after the new ZIP has been published. A locked file can delay cleanup until the next publication, hourly cleanup or startup. The combined 10 MiB budget includes the mod's temporary archives and startup profiles. Legacy opt-in development exports such as `state.json` are separate. Do not share them.

## Read report.json (schema 1)

- `environment` records the loader, game, BepInEx, platform and process bitness. `display` records language, scale, tab and notebook visibility. A loader-only report can have unknown values.
- `scanAgeMs` is null until a poll succeeds. Check `scan.worldAvailable` and `catalogReady` before treating zero counts as empty storage. An unopened village chest is counted without reading its contents. `empty`, `inferredZone` and `noStationZone` can overlap with `indexed`.
- `scan.activeGoal` counts ingredient rows by known station availability. Remote stock is an overlapping count. An unconfirmed station is different from a confirmed shortage.
- `components` distinguishes a recent success, a fault and an unobserved component. `lastMicroseconds` samples work on the game thread, including a single overlay pass. Use a frame profiler for frame time.
- `events` and `faults` use elapsed milliseconds since loader startup. `reloads` includes the first activation. Paths, save keys, exception messages and raw stack traces stay out of the report.

## Reproduce a material allocation

First try `python3 scripts/keeper.py check --suite BudgetReplayTests` with the [two-craft fixture](../tests/fixtures/budget-two-crafts.json). This needs neither a ZIP nor a save. For a real bug, use a trusted checkout with the [portable toolchain](../CONTRIBUTING.md). Keep incoming reports outside the source tree. No extraction or game installation is required.

```sh
python3 scripts/keeper.py reproduce /path/to/report.zip
```

Only an explicit one-time opt-in adds `budget.json`. Use the reported steps to derive the correct result independently. In the two-craft example the player needs six and eight boards plus eight nails. Ten boards and eight nails are in the backpack. Both stations can use them. The expected rows are therefore (14, 10, 10) and (8, 8, 8).

```sh
python3 scripts/keeper.py reproduce /path/to/report.zip --expect 14 10 10 --expect 8 8 8
python3 scripts/keeper.py reproduce /path/to/report.zip --expect 14 10 10 --expect 8 8 8 --save-fixture my-case
python3 scripts/keeper.py check --suite BudgetReplayTests
```

Supply `--expect` once per CLI line in the order printed. The first line is 1 in the CLI and 0 in the file. The UI sorts by shortage and may show a different order. Each triple means required, allocated worldwide, allocated at the station. Use -1 for an unknown station. The CLI writes a new numeric fixture only with explicit expectations. A mismatch prints the line, expected and actual numbers and preserves the failing test. Repeat `reproduce` without `--save-fixture` to try the same ZIP or a new one. It runs the allocator independently. The suite stays red until the regression is fixed. Review and minimize the fixture before committing. Never commit an incoming ZIP or fetch issue attachments in CI. CI runs only the reviewed `tests/fixtures/budget-*.json` files.

## Budget format v1

The numeric header is `[1]`. All item and zone numbers are local to one report. A demand row contains `[1, line, quantity, confirmed, acceptedCount, ...items, ...zones]`. Lines start at zero in first-demand order. A supply row contains `[2, item, quantity, zone, kind]`. Zone zero means absent. Kinds 0 through 3 represent backpack, chest, inferred-zone chest and station bag. Inferred zones contribute to world stock only. Bags contribute to station access only. The production allocator runs twice with these rules. The example [station bag](../tests/fixtures/budget-station-bag.json) checks 14 required, 10 worldwide and 9 accessible.

Inputs are limited to 64 demands, 512 rows including the header and 64 KiB. Only the two named JSON members are accepted for replay. The command checks versions, member names, sizes and numeric rows. It passes the input array on stdin to a locally compiled test runner. It never uses archive code, paths or proposed expected values. This reproduces allocation after station resolution. It cannot reproduce Unity object discovery, menu input or a broken game save.
