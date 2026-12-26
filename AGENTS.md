# Keeper Assistant

## Integration branch

On `codex/assistant-integration`, read the [branch note](README.md) first. The notebook builds the request. [Keeper Agent](https://sourcecraft.dev/cptmactavish208/keeper-agent) on `main` owns execution and records the KA-16 and KA-23 playtests in `docs/ASSISTANT_ORDERS.ru.md` and `research/playtests/015/`. Keep the stock notebook usable without Agent. Resume this experiment when the owner brings a gameplay scenario or requests a test. An order replay exercises Unity handlers. It does not establish that a player found the controls or completed a DLC quest.

## Before editing

Find the [feature owner](docs/ARCHITECTURE.md#find-a-feature) and select checks by task.

| Change | Preserve and verify |
|---|---|
| Gameplay | Check [walkthroughs](docs/USER_FLOWS.md) and [open checks](docs/TODO.md). Reproduce on a save copy. Update the [player guide](docs/USAGE.md) and affected frames |
| Interface | Read [IMGUI rules](docs/UI_GUIDE.md#unity-imgui-rules). Capture before editing. [Add a case](tools/ui-review/README.md#add-a-screen) for each new screen |
| Stock and goals | In `ResourceGoalTests` separate total stock, zone, station access and sources. Add `BudgetReplayTests` for estimates. [Measurements](docs/BUILD.md#measurements) |
| Snapshots, caches, exports | Check [invalidation rules](docs/DATA.md#when-to-recompute). Cover JSON compatibility with `OptimizationTests` |
| Loader and entry points | Verify named Unity calls and the [contract](docs/ARCHITECTURE.md#loader-contract). Run `ContractTests` on a regular DLL |

## Before handoff

- Write guides in English first and update the Russian edition in the same change. Use `docs/ru/` for translated guides and `*.ru.md` next to tool and root guides. Keep `AGENTS.md` English only. Update the screen map and Russian labels when referenced headings change.
- Loader and runtime use C# 5. Register changed source and test lists in [Sources.props](Sources.props). Capture sources are listed separately in [capture.py](tools/ui-review/capture/capture.py).
- For code changes run [platform build and tests](docs/BUILD.md#standard-checks). For capture changes include Python tests. For prose check commands, links and behavior. [Rebuild HTML](docs/BUILD.md#rebuild-html).
- For UI run [automatic checks](tools/ui-review/README.md#automatic-checks) on save copies. For commits supply `--base <revision>`. On Mac use only the silent background sandbox. Never fall back to the normal game on failure.
- Review differences, unstable repeats and audit misses. Check illustrations and slides in `impact.json`. Keep current frames under `docs/product/` and reports in `review/`.
- Report OS, Unity checks, tests and gaps. Calling a handler cannot prove physical clicks. Supply before and after PNGs for UI and both states of a transition.
- Fetch origin and check upstream changes before pushing a tracked branch. For PRs use the [GitHub template](.github/pull_request_template.md).
