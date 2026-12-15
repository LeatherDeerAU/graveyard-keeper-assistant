# Keeper Assistant 0.5.0

**English** · [Русский](ru/RELEASE.md)

| Environment | Coverage | Limitations |
|---|---|---|
| Steam 1.407, Unity 2020.3.17f1, macOS Apple Silicon, Rosetta, BepInEx 5.4.23.3 x64 | macOS ZIP, background game copy, RU and EN, 2048×1280 | Normal launch from the Steam folder, physical clicks and controller need manual checks |
| Steam 1.407, Windows, BepInEx 5.4.23.3 x86 | Previously tested project configuration | Live Windows installation and Vortex validation are pending |
| Linux, .NET 10 | Portable CI tests | Linux game build untested |

Compatibility with other versions, mod sets and DLC is unconfirmed. Use a save copy for testing. GitHub downloads are pending. Check gear → About for the version, build and Git commit. BepInEx shows loader version 0.5.0.

## Package

Use the [reproducible release build](BUILD_RELEASE.md) for new tags. It records SHA-256 and checks installation, update and rollback on fixtures. Validate clean and existing BepInEx installations, migration, repair, rollback and removal on Windows. Verify that plans and another mod survive. Test Deploy, launch, update, Disable and Purge separately in Vortex. After loading a save copy, run `python3 scripts/keeper.py doctor --game "$KEEPER_GAME_ROOT" --archive "$zip"`. Confirm the DLL disappears when disabled.

For a layout check with Node.js, add `--vortex-extension path/to/index.js` to the `--vortex` command. Use the [1.2.1 source](https://github.com/p1xel8ted/Game-Mods/blob/0ba8ba39a8c589c55d90dd04c1f438da89b99300/Vortex%20Extensions/Graveyard%20Keeper/index.js) with the original line endings. The test checks its SHA-256 and calls its installer callbacks with Windows paths without touching the game. With extra mod types on and off, expect one `BepInEx/plugins/KeeperAssistant` directory. The [Nexus catalog](https://api.nexusmods.com/v3/vortex/extensions) lists 1.2.2 as of December 15, 2026. A 1.2.1 callback test cannot establish support in the current client. For Vortex runs combine `--vortex` and `--diagnostic`. This also accepts the extension pack's BepInEx 5.4.23.6 on Windows. Record the observed version separately.

## In-game checks

Run only your own builds or reviewed changes. [Prepare capture](../tools/ui-review/README.md). On Windows use the capture environment's Python and `tools/ui-review/capture/capture.py`. Choose a fresh output directory for each run.

```sh
./keeper-qa --save /path/to/late.dat --package "$zip" --group rd,diagnostics --output review/rc-late
./keeper-qa --save /path/to/early.dat --package "$zip" --case calendar-ru,tomorrow-ru,rd-focus-day-ru,calendar-en,tomorrow-en,rd-focus-day-en --output review/rc-early
python3 scripts/keeper.py report review/rc-late review/rc-early --archive "$zip" --game "$KEEPER_GAME_ROOT"
```

Use one candidate throughout. To compare versions use regular `auto` mode. The summary checks loader and runtime hashes, activation, coverage of the three features and repeat stability. On failure inspect local `compare.html` and resolve issues before release. Scripted checks exclude hardware input. .NET microbenchmarks use current sources and the first export. Measure game FPS separately.

For a remote test, request a fresh ZIP from gear → Report a bug → Create ZIP after loading a save copy. Leave budget and tracing off. Record the install method separately. Compare the report with the matching manual ZIP using `python3 scripts/keeper.py verify "$zip" --diagnostic report.zip`. This checks platform, process bitness, game and BepInEx versions, active runtime hash, single activation and component health. A stale loader status can survive reinstallation. The report alone cannot verify the install method, upgrade or removal.

## Before upload

1. Match the commit hash to the branch and CI. Check [install, update and rollback](INSTALL.md) on a save copy. After restarting check F8, pinned goals and settings.
2. Run `python3 scripts/keeper.py doctor --game "/path/to/Graveyard Keeper"`. Inspect the three installation indicators and `last_status`. A value of `matches` means the installed runtime matches. An earlier session may have left a stale status.
3. Prepare the ZIP and SHA-256 separately. Keep game libraries, saves, logs and reports local.

## Nexus Mods

[English preview](nexus/en/nexus-draft.html) · [Russian preview](nexus/ru/nexus-draft.html) · [English PDF](nexus/Keeper-Assistant-EN.pdf) · [Update the gallery](../tools/nexus-gallery/README.md)

Publish only after approval and testing. The draft flags Windows as experimental. Remove unavailable choices before publishing. Keep a separate macOS ZIP, BepInEx x64 requirement and Rosetta note for Apple Silicon.

- Use Manual Download for Setup and Manual. Enable manager downloads only for the Vortex ZIP after client validation. In Requirements note that Setup already includes BepInEx 5 x86.
- Offer Third-Party Sources in Miscellaneous beside the EXE with equivalent access. Check both downloads on each host. If [Nexus scanning](https://help.nexusmods.com/article/117-why-has-my-mod-been-quarantined) quarantines the EXE, request moderator review. Until acceptance is confirmed, publish only verified ZIPs.

| Field | English | Russian |
|---|---|---|
| Summary | [EN](nexus/en/summary.txt) | [RU](nexus/ru/summary.txt) |
| Description | [EN](nexus/en/description.bbcode.txt) | [RU](nexus/ru/description.bbcode.txt) |
| Cover | [EN](nexus/en/00.jpeg) | [RU](nexus/ru/00.jpeg) |
| 21 gameplay images | [EN](nexus/en/gallery) | [RU](nexus/ru/gallery) |
| Upload order | [EN](nexus/en/gallery-order.txt) | [RU](nexus/ru/gallery-order.txt) |

Preview the 22 slides, dependency link and order. Check [tinyBuild terms](https://www.tinybuild.com/tou) and [Nexus terms](https://help.nexusmods.com/article/18-terms-of-service) for the plugin, quest index and screenshots. Leave Donation Points off pending confirmation of commercial rights.

[Disclose AI involvement](https://help.nexusmods.com/article/180-ai-policy-changes-2026). Use AI Media for the cover and page. For the mod use AI-Generated Content if AI contributed most of the code or UI. For limited use, AI Assisted should describe tools and contributions. Check Credits, forks and AI usage rights.

## Distributed quest data

The DLL includes [335 character–quest pairs, 2,650 dialogue references and 20 requirements](../src/Features/Quests/QuestScenarioData.cs). Localized text comes from the game. Generate the [detailed report](../tools/dialogue/README.md#quest-catalog-1407) locally with `--report`.

## Before making the repository public

Check author names and addresses in commits, private branch links and screenshot rights, including images embedded in HTML and PDF. MIT covers the project's own code.

In a full clone with current refs, check both history and the unpacked release tree. Save reports in `review/`.

```sh
git fetch origin --tags
git rev-list --objects --all
gitleaks git --log-opts="--all" --redact=100 --no-banner .
gitleaks dir --redact=100 --no-banner /path/to/clean-export
```

Review each finding, archive, image and metadata manually. Check public CI logs, artifacts, old branches, descriptions and attachments. Test links without signing in using an exported copy. For external PRs isolate CI from personal computers, secrets, the game and saves.
