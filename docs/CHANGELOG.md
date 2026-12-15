# Player changelog

**English** · [Русский](ru/CHANGELOG.md)

## 0.5.0

- The single-plugin release shows the version, build and Git commit in About and diagnostic reports. The Windows offline Setup, Manual ZIP and Vortex ZIP were tested on fixtures. Live Windows and Vortex validation are pending.
- The shared estimate now separates total stock from what workstations can reach. The overall shortfall uses all stock.
- Shortcut hints separate keys from actions. Settings describe moving between options. Controller hints show the assigned button for returning to the game.
- The focused Add to goal button has a light outline. Research and indirect chains now sit below recipes and buildings in the list of uses.
- Enable a temporary trace and create a local diagnostic ZIP to report a bug. Budget inputs are optional.
- **F6** shows buyers or uses for the item under the cursor. Shift + F6 opens uses directly. At a workstation you can open the selected recipe.
- **Shared materials** under Now → Goals adds up batch costs, shortages and stock within reach of workstations.
- **Keyboard and controller navigation** is optional. Tab selects rows, Enter opens a card and Ctrl + Tab returns control to the game with the notebook still visible.
- Preview a batch before pinning. Each ingredient shows the amount at the station and total needed. Narrow windows prioritize the For goal column.
- The overlay distinguishes crafted quantities from current stock. Quests and buildings show an overall count only when folded. Enable a hidden overlay from the goals list. An empty list links to recipes or quests with a way back to Now.
- Search Stock by chest name, location or contents. Empty storage is labeled Empty.
- Two chests and a shelf in village houses show addresses after you open them. Until then their contents stay hidden in Stock, Recipes and Goals. After upgrading, reopen unnamed containers there once.
- Character search identifies the marked person and lets you move the marker. With zero stock you see a reference price above buyer quotes.
- The Inquisitor’s buffet tent now correctly shows and counts 15 beams.

## 0.4.0 · December 12, 2026

- **Recipes.** Expand the chain for each ingredient. Below the materials, see the workstation, location and available methods.
- **Calendar.** Choose one of six days for visitors and meeting places. Search, quests and buyer lists show current status. Available now considers the person needed at this step.
- **Shortcuts.** Rebind notebook (F8), world labels (F7) and runtime reload (F9) under `[Hotkeys]` in `BepInEx/config/local.keeper.loader.cfg`.

## Local release candidate · December 5, 2026

- **Goals.** Track multiple goals at once. Toggle each row with On HUD. Expand a goal for remaining materials or select a nested recipe to see its ingredients.
- **Window.** Set a numeric scale and move the notebook or its folded button. Resizing from the lower-right corner keeps text scale.
- **Quests.** Both ingredient hand-in orders work for Clotho’s memory. Opening Gerry from the game journal gives you a link back to the character.
- **Dialogue.** Gerry’s key and Rosa’s vampire conversations use the installed game’s text. Russian and English retain their wording and order.
- **Translations.** External JSON packs fall back for missing strings. Russian and English are built in. [Add a translation](../translations/README.md)
- **Installation.** The Windows ZIP installs over a separate copy of BepInEx 5 x86 and includes English and Russian instructions. [Install and update](INSTALL.md#windows)

[Walkthroughs and screenshots](USER_FLOWS.md)
