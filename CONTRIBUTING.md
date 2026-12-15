# Contributing to Keeper Assistant

**English** · [Русский](CONTRIBUTING.ru.md)

[Code map](docs/ARCHITECTURE.md) · [All guides](docs/README.md)

Have an idea for a new feature or an existing screen? [Suggest it in an issue](https://github.com/LeatherDeerAU/graveyard-keeper-assistant/issues/new?template=feature_request.md). A short description is enough. No setup, tests or pull request required. If something is broken, see [bug reports](#bug-reports).

You can submit a translation or a code change without the game. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Python 3.12+ with venv and pip. From the repository root run

```sh
python3 scripts/keeper.py check
```

On Windows use `py -3` instead of `python3`. The first run downloads Newtonsoft.Json and installs Pillow locally if needed. The same check runs in CI. It covers portable C# suites, translations, documentation and Python tests. Steam, Unity and saves are optional.

## Choose a first task

- **Translate.** Copy [the template](translations/en.template.json) to e.g. `translations/fr.json`. Keep placeholders like `{0}` and omit untranslated keys for fallback. Run `python3 scripts/keeper.py check --suite LanguagePackTests` for coverage. [Two-string example](translations/README.md).
- **Fix a calculation.** Run `python3 scripts/keeper.py check --suite BudgetReplayTests`. Follow [two crafts](tests/fixtures/budget-two-crafts.json) through [MaterialBudget](src/Features/Goals/MaterialBudget.cs). Use [the replay guide](docs/DIAGNOSTICS.md#reproduce-a-material-allocation) for a bug report with budget inputs. Check storage and workstation access with `python3 scripts/keeper.py check --suite ResourceGoalTests`.
- **Change the UI.** [Preview a six-frame test plan](tools/ui-review/README.md) without starting Unity. To capture changes, use trusted code and a save copy. Without the game, describe the steps a maintainer can check.

Use C# 5 for the runtime and loader. Register sources and tests in [Sources.props](Sources.props) and update the [test map](docs/BUILD.md#test-suites). Keep the loader contract and plugin ID `local.keeper.loader` stable. [Platform builds](docs/BUILD.md).

## Bug reports

Use the [bug template](https://github.com/LeatherDeerAU/graveyard-keeper-assistant/issues/new?template=bug_report.md). For optional local reports see [diagnostics](docs/DIAGNOSTICS.md). Review archives before sharing. Submit minimal numeric test cases with independent expectations.

## Pull request

Run the full check before submitting. Copy the [four-section PR template](.github/pull_request_template.md) if the description is empty. See [two examples](#sample-pull-requests). For UI changes include cropped before/after frames or explain which scenario needs a maintainer. After a capture run `python3 scripts/keeper.py report review/my-run` on the directory containing `capture-job.json` and `results.json`. Paste the Unity summary lines only.

Keep saves, game binaries, exports, raw logs and local reports private. Review the [publication checklist](docs/RELEASE.md#before-making-the-repository-public) before distributing builds.

## Sample pull requests

Use your own results in place of these examples.

<details>
<summary>Translation without a game install</summary>

**What changes for the player?**

The French pickup instruction now includes the item count. For three items it should read “Prendre 3”.

**How did you test it?**

- Full check — passed on macOS, including LanguagePackTests.
- In-game — no game installed. Please switch to French and pin a recipe goal whose workstation is short by three units of an ingredient. Put all three in a distant chest. Fold the notebook, expand the goal in the on-screen overlay and check for “Prendre 3” under the ingredient.

**Screenshots (if applicable)**

No capture available. The only change is the translation of `goals.takeN`.

**Known limitations**

The string still needs a visual check at 200% scale.

</details>

<details>
<summary>UI change with scripted capture</summary>

**What changes for the player?**

The stock card now separates the overall shortage from the amount available to the workstation. With six planks in the backpack and four in a distant chest, a goal requiring 14 planks is short by four.

**How did you test it?**

- Full check — passed on macOS.
- In-game — scripted, Steam 1.407 on macOS. Open the shared budget, select planks and check 10/14 total, four missing and 6/14 accessible. Return to the budget and verify the selection.
- Unity 2048×1280 | PASS | 2 cases | 2 changed | 2 stable repeats

**Screenshots (if applicable)**

[Attach cropped before/after images of the stock card in Russian at 150% scale.]

**Known limitations**

No physical controller or Windows check.

</details>
