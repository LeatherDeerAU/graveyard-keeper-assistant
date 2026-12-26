# Keeper Assistant

**English** · [Русский](README.ru.md) · [Player guide](docs/USAGE.md) · [Contribute](CONTRIBUTING.md) · [All guides](docs/README.md)

> **Experimental branch · `codex/assistant-integration`**
>
> We branched from [Keeper Assistant 0.5.0](https://github.com/LeatherDeerAU/graveyard-keeper-assistant/commit/ee9739a22097d5346a091ecf647c212c67bb6399) to try a simple idea. Once you have planned a recipe in the notebook, can you hand that same plan to the character without entering it again? The first version added kitchen orders. Playtests led to stock targets, reserves and delivery between chests.
>
> The notebook shows the plan and takes the order. [Keeper Agent](https://sourcecraft.dev/cptmactavish208/keeper-agent) on `main` handles movement, work and confirmation. The matching Agent source revision is `008316a53ff7`. See [how to try an order](docs/USAGE.md#delegate-a-recipe-with-keeper-agent). Use a separate test installation and save. This experiment is paused for playtesting and is separate from the [standard notebook](https://github.com/LeatherDeerAU/graveyard-keeper-assistant/tree/main).

Keeper Assistant is an in-game notebook for **Graveyard Keeper**. Pick up a quest after a break, find ingredients across your chests and track a crafting goal while you play. The notebook follows the game language and includes English and Russian.

**[Keeper Assistant 0.5.0](docs/RELEASE.md).** You can [build from source](docs/BUILD.md) or follow the [installation guide](docs/INSTALL.md) if you have a build. GitHub downloads are pending.

[![The recipe for ten bottles of ink shows the cost of two crafts](docs/product/screenshots/routes/ink-en.webp)](docs/product/screenshots/routes/ink-en.webp)

*Need ten bottles of ink? Open **Recipes → Ink → + Goal → Craft more** and enter 10. Each craft makes five bottles. The **For goal** column shows the ingredients for both crafts before you pin the goal.*

## See it in action

[English gallery](docs/nexus/en/nexus-draft.html) · [Русская галерея](docs/nexus/ru/nexus-draft.html) · [English PDF](docs/nexus/Keeper-Assistant-EN.pdf)

Download the HTML and open it offline. The gallery has 22 slides. The last seven follow the Astrologer’s request from the journal to a pinned goal.

| In the notebook | What you can do |
|---|---|
| **Now** | Check today’s visitor or pick another day on the calendar. Mark a character on the map. |
| **Quests** | Read past conversations and check what to bring. |
| **Recipes** | Compare ingredients, workstations, uses and buyers. |
| **Stock** | Find an item by quality and follow the arrow to its chest. |

## Start playing

Quit the game and back up your saves. For Steam 1.407 use [BepInEx 5.4.23.3](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3). Follow the [macOS instructions](docs/INSTALL.md#macos) for x64 and Rosetta on Apple Silicon. For [Windows](docs/INSTALL.md#windows) we are testing three options. The Setup EXE includes BepInEx x86. Choose the Manual ZIP for a manual install or the Vortex ZIP for the mod manager.

Load a save and press **F8** to open the notebook (**Fn + F8** on some Macs). Try searching **Stock** for an item in your backpack. Open village house containers once to include them. A distant chest can count towards your total even if a workstation cannot use it.

[Controls](docs/USAGE.md#controls) · [Walkthroughs](docs/product/index.html) · [Update or remove](docs/INSTALL.md#update-or-remove) · [Known limitations](docs/USAGE.md#limits-of-the-hints)

## Help improve the mod

[Suggest a feature](https://github.com/LeatherDeerAU/graveyard-keeper-assistant/issues/new?template=feature_request.md) or [report a bug](https://github.com/LeatherDeerAU/graveyard-keeper-assistant/issues/new?template=bug_report.md). Review any [diagnostic ZIP](docs/USAGE.md#report-a-bug) before sharing. Keep saves, full logs and `state.json` private.

You can [translate the notebook](translations/README.md) or [run tests](CONTRIBUTING.md) without the game. [Code map](docs/ARCHITECTURE.md) · [Changelog](docs/CHANGELOG.md)

Keeper Assistant code uses the [MIT License](LICENSE). The game, assets and third-party materials belong to their respective owners.
