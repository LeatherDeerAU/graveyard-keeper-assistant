# Using the notebook

**English** · [Русский](ru/USAGE.md)

Load a save. If the notebook is folded, press **F8**. Some Macs require **Fn** for function keys. Open **Stock**, look up a familiar item and compare the carried amount with your backpack to check that the notebook sees your world.

[Installation](INSTALL.md) · [Walkthroughs with screenshots](product/index.html) · [Report a bug](#report-a-bug)

## Where to start

| I want to… | Try this |
|---|---|
| See who visits today | In **Now**, choose a day in the six-day cycle. Search for a name and open the map. A visitor marked “On the way” may be unavailable for trade |
| Resume a quest | In **Quests**, choose the character and the request. Read past dialogue, check what to bring and open the item recipe. Pin the quest to follow it while playing |
| Find an ingredient | Open **Stock → By item**, search by name, expand the quality you need and mark the chest. Fold the notebook and follow the arrow |
| Remember a chest | Click the quill beside the open chest's name, type a name and press Enter. Search **Stock → By storage** by name, place or contents. Names work even on empty chests |
| Choose a recipe | In **Recipes**, filter by **Ready now**, **Missing** or **No station**. Compare **Methods** or open the crafting chain to see what goes into an ingredient |
| Sell or use a find | Hover over a stack and press **F6** for buyers. With no buyer, you see uses. **Shift + F6** goes straight to uses. At a workbench, F6 opens the selected recipe if the notebook knows it |

In **Sell**, compare payouts for the selected quantity and quality. Coins under a name show the buyer's funds. At zero stock you see a reference price. **Uses** counts recipes and buildings. Research and indirect chains appear separately.

## Delegate a recipe with Keeper Agent

The experimental `codex/assistant-integration` branch adds **Order** to supported recipes when [Keeper Agent](https://sourcecraft.dev/cptmactavish208/keeper-agent) is loaded from `main`. On the default keys **F8** opens the notebook and **F5** opens the separate Agent panel. With Assistant alone the recipe and goal controls stay as before.

1. Open **Recipes → Craft** and select a method. Use **Order** for a one-off order. **+ Goal** still tracks a goal.
2. Choose **Have** to count existing stock or **Craft more** to make a new batch. Check the actual yield. **Keep in reserve** protects a minimum quantity of one ingredient. Click its name to switch ingredients.
3. Choose **Preview plan**. The character stays put. Review stations, materials and fuel. This build makes no purchases.
4. Choose **Prepare only** to stop before the last recipe, when preparation is needed. **Run order** includes the last recipe. The result appears after the game confirms the output in the bag.

If an ingredient is in a chest, open that chest once after loading the save. Close it and preview the plan again. Agent can then list the chest as a source and collect the ingredient after you confirm.

Use **Stop** or **F9** to take over. **Resume** checks what is left. If a cycle has already started, follow the message at the station before resuming. **Cancel order** requires confirmation and leaves completed actions in place. Return from recipe search with **Open order**. **New order** opens an editable draft.

## Moving supplies

On this branch with Agent, open **Stock** or a recipe card and choose **Deliver**. To carry five baked apples, choose **Collect into bag**, select a chest and set **Bring up to** to **5**. If you already carry one, the plan collects four. To fill a particular chest, choose **Restock a chest**. Check its name, location and contents. In the second column, set the minimum that must stay at the source.

1. Add any other items you need together. **Save kit** stores these choices for this save. Open **Kits** to use them again.
2. Choose **Preview plan**. If supplies run short, check the available options. Gathering and crafting each require permission and a new preview. Extra items from a batch stay in your bag.
3. Review quantities and choose **Run errand**. **Edit errand** returns to the draft. The next preview checks live stock again. Kits do not store permission to gather or craft.

Use **Approach after collecting** to reach a known character or blueprint desk. You start the conversation, choose replies and place buildings. Some quests offer **Collect for quest**. In a craft order, **For a quest** can reserve an ingredient when the notebook knows the required item and amount.

For the kitchen garden, open **Recipes → Garden**, choose a chest for the harvest and review the seed costs. **Harvest and resow** only covers ripe beds on your own plot. If you run out of seeds, the harvested crops stay in your bag. Bring the missing seeds and choose **Resume**.

## Goals and overlay

In a recipe, select **+ Goal**, enter a quantity and choose what counts.

- **Have** counts existing items. Spending them reduces progress.
- **Craft more** tracks output since pinning. If you cook 20 carrot cutlets and eat them, progress stays at 20.

Ten bottles of ink take two batches of five. **1/2** beside the flasks means the station can already use one. Bring one more. Select **Pin goal** and fold the notebook. The HUD badge toggles visibility while keeping the goal in your list.

**Shared materials.** Open **Now → Goals → Shared materials → Show estimate**. Fences and crosses need six and eight planks. With ten in stock, craft four more. If you see “At stations 6/14”, four of the ten are out of reach. Select the planks to find their chests. The estimate covers direct ingredients for remaining batches. It excludes quests, fuel and intermediate steps.

## Controls

| Action | Keyboard | Xbox controller |
|---|---|---|
| Start navigating the open notebook | Tab | L3 |
| Switch tabs | Tab, Shift + Tab or ← → | LB / RB |
| Select a row | ↑ ↓ | Stick up or down |
| Open or go back | Enter or Esc | A or B |
| Return control to the game with the window open | Ctrl + Tab | L3 again |

In settings and bug reports, Tab and LB/RB move between options. Text entry requires a keyboard.

**F7** labels storage and workstations. Hover over a crop or tree to check its growth percentage or see “Ready to harvest”. Hold the game's F key to harvest.

**Window.** Drag the title bar to move, the lower-right corner to resize. Click the percentage in the header to scale text. The gear controls overlay visibility, position, scale and opacity. Closing with × leaves a movable notebook button.

**Gear → About** shows the version, build and Git commit. Copy details also includes game and BepInEx versions, platform and process bitness.

**Shortcuts.** After first launch edit `[Hotkeys]` in `BepInEx/config/local.keeper.loader.cfg` and restart. Defaults are `ToggleNotebook` F8, `InspectItem` F6, `ToggleWorldLabels` F7. `ReloadRuntime` (F9) is Development only. Use `None` to disable a key. `NavigateNotebook` accepts buttons 2, 3 and 6–19. The default is 8 (L3). Use −1 to disable. Numbers depend on your driver.

## Limits of the hints

- Open village house storage once per save. After updating, reopen unnamed containers there. Wait a second and check the quality filter.
- Stock can miss items on the ground, deep inside bags or waiting at a machine's output. A chest shows the bag itself, while a linked workstation may count its contents. Shared storage mods can extend access beyond what you see.
- Some quests only have a journal entry. Dialogue history depends on your progress.
- Plans, chest names and markers belong to a world. Display settings apply across saves. With Assistant alone you move items yourself. With Agent you can confirm a delivery. You always turn in quests yourself.

## Report a bug

1. Open the gear → **Report a bug**. For more detail, enable tracing and repeat the action. Tracing stops after five minutes, when you return to the menu or when you switch saves.
2. For calculation issues, you can select **Include budget** for this report. It requires two active goals with estimates. If unavailable, create a regular report.
3. Select **Create ZIP**. Review `report-*.zip` under `BepInEx/KeeperAssistant/reports`. If the notebook failed to load, try the loader's button. After a failure look for the latest `error-*.zip`.
4. Describe the steps, expected result and actual result. Share the ZIP yourself if you wish. It contains versions, display settings, events, counts and component timings. Optional budget data uses quantities and temporary numbers for zone relationships. Keep saves, full logs and `state.json` private.

The mod never uploads files. Save a separate copy of any ZIP you need. Reports expire after 14 days, with a 10 MiB limit and at most five automatic archives.
