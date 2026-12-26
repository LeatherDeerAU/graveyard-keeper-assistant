# Notebook UI

**English** · [Русский](ru/UI_GUIDE.md)

After a break, a player should see where they left off and what to do next. Remove duplicate titles, actions and counters. Restore row selection on return.

## Shared components

- In [src/UI](../src/UI), `NotebookPalette` owns colors, `NotebookLayout` sizes and rows, `NotebookTheme` styles. `NotebookShellTheme` and `ShortcutHints` handle the header and hints. Change shared recipe and stock elements in `ItemBrowserTheme`.
- Use `FlatFrame` and `FlatButton` for inner blocks and `Px(26)` for row actions. Use `OverlayPanel.DrawAvailability` for NPC status. Size badges to fit the text.
- `Ink` is primary text, `Muted` explanatory text. Amber highlights choices and actions, green means ready. Use `ChipWarn*` for an unavailable NPC, `ChipMuted*` for a future visit.
- Right-align goal fractions. The name opens the card, the HUD badge toggles visibility. Indent nested production and add a branch. Blue text shows how much to collect, amber how much to craft. [Background at 150%](ui/goal-ink-notebook-background-150.webp).

Compare [goal branches](ui/goal-fertilizer-branches.webp), [peat transfer](ui/goal-peat-transfer.webp) and wheat uses [before](ui/recipe-uses-wheat.webp) and [after folding](ui/wheat-applications-collapsed.webp).

### Typography and spacing at 100%

| Role | Size | Use |
|---|---|---|
| `Header` | 18 bold | Card or goal heading |
| `Title` / `Link` | 16 | List row, primary link |
| `Body` | 15 | Body and dialogue |
| `Section` | 14 bold | Section labels, counts |
| `Secondary` / buttons | 12–13 | Row buttons, filters, `FinderTitle` in regular weight to keep the step prominent |
| `Meta` / `Owner` / badges | 12 | Captions, locations, status badges in regular weight |

Use `Px(...)` for spacing. Allow 16 between major sections, 8 below headings and 4–6 between adjacent cards or rows.

## Unity IMGUI rules

1. **Avoid allocations in `Render` and `OnGUI`.** Create `GUIStyle` and `Texture2D` once in theme constructors and release resources in `NotebookTheme.Dispose()`.
2. **Keep shared styles immutable in panels.** Clone a variant with `new GUIStyle(theme.Meta)` in the tab theme constructor.
3. **Use `DeferUiChange(...)` for UI state.** Keep the same elements between `EventType.Layout` and `EventType.Repaint`.
4. **Leave `GUIStyle.border` unscaled.** It slices the original texture in pixels (5 for `Surface`, 2 for `FlatSurface`). Scaling breaks the fill.
5. **Leave `UICamera.ignoreAllEvents` alone.** `OverlayInputGuard` uses `OverlayWindow.ContainsPointer` to intercept clicks and scrolling above NGUI.
6. **Avoid nested `GUI.Button` calls.** Make the whole row a `NavigationRow` or `ItemLink`, or split a `FlatFrame` into disjoint left and right targets as in NPC search and buyer cards.
7. **Long single lines** use `Notebook.FitSingleLine(...)` after allowing for icons, quality stars and buttons. Add `HoverHint` when truncated.
8. **Multiline cards** need `CalcHeight` and `wordWrap = true` to fit at 200% and in other languages.

## Which screens to check

On Windows run `./tools/ui-review/capture.ps1 --group sales`. For reverse lookup try `--file ItemSalesPanel.cs --plan` or `--case wine-ru --plan`. The [screen map](../tools/ui-review/capture/screen-map.json) lists groups, code paths, illustrations and slide IDs.

### Shared controls and scale

For NotebookPalette, NotebookTheme, NotebookShellTheme, NotebookLayout and OverlayWindow, `smoke` covers `calendar`, `quests`, `recipe-craft` and `stock-items` at 100, 150, 176 and 200% in RU and EN.

### Estimates, navigation and hovered items

`rd` covers inventory, trade, chest and workbench entry, card switching, folded and sufficient estimates, the round trip to Stock, method choice, action focus and scale menu.

- `rd-budget-stock` should have only navigation above the card, a shortfall of four and one 10/14 counter. `rd-budget-remote` should read “Short by 4 overall · At stations 6/14”. `rd-budget-return` should restore the expanded estimate.
- In `rd-focus-pin` a light outline surrounds + Goal. In `rd-inspect` crafting and buildings above the divider sum to the tab count. Research and chains sit below it.
- `rd-focus` has four key/action pairs. `rd-focus-pad` shows LB/RB, A, B and the assigned Back to game button. Gear hints describe moving between options. `rd-focus-narrow` allows two rows inside the header.
- Check action alignment and F6 in `rd-pack-tip` and F8 in `rd-launcher`. After leaving focus, the normal header returns and row highlighting clears. [Commands and simulated input](../tools/ui-review/README.md#estimates-navigation-and-hovered-items)

### Calendar, characters and world

- `now` → NowPanel, NowGameTheme, calendar and search (`calendar`, `npc-search`).
- `npc` → NpcLocations, NpcPresence, NpcFinderCard and navigation (`npc-search`, `quest-card`, `recipe-sales`, `native-map`).
- `night` and `visits` → pottery at night, traveling Astrologer and fast-forward to the Bishop’s day.
- `world` → F7 labels and crop hover (`world-f7`, `world-crop`).

### Quests, goals and HUD

- `quests` → QuestPanel, QuestJournalTheme, journal, filters, card and dialogue (`quests`, `quest-card`, `goal-hud`).
- `goals` → GoalsPanel, pinning and steps (`recipe-craft`, `goal-page`, `goal-hud`).
- `hud` → GoalHud, goals and quests over gameplay (`goal-hud`). Compare the HUD rectangle by default. Use `--opaque-hud` for an opaque second check.
- `states` → RU and EN fixtures for partial stock, completed goal, named storage, search, moving a marker, disabled HUD and hidden goal. [Change conditions](../tools/ui-review/README.md#checking-conditions).

### Catalog, sales and stock

With the optional Agent, **Delegate** sits beside the goal action or below it in a narrow header. Draft, plan, work and outcome share the recipe body. Keep one primary action, display the selected amount beside its mode and put fuel on its own line. At 500 logical pixels the yield and the station move below the row. A missing station links to its blueprint where available. Receipt navigation must work from recipe search after the player leaves the recipe.

- `recipes` → RecipesPanel and RecipeTheme (`recipes-catalog`, `recipe-craft`, `recipe-chain`, `recipe-methods`).
- `uses` and `sales` → uses, buyers, prices and quantity (`recipe-uses`, `recipe-sales`).
- Before opening village storage, verify no F7 hint, Stock row or recipe source. Set `fixture.openedStorages` with IDs from the save under test and check address, contents and markers. [Two-source example](../tools/ui-review/capture/cases-sources.json).
- `stock` → InventoryPanel, storage and markers (`stock-items`, `stock-storages`, `native-chest`). For shared ItemBrowserTheme use `recipes,stock`.

## Verify a UI change

[Compare frames](BUILD.md#compare-ui-by-changed-file) on the same save copy in RU and EN at 100%, 150% and 200%. Check clipping, overlaps, wrapping, visible focus and restored selection. Show both sides of a transition. [Player walkthroughs](USER_FLOWS.md)

### Bug report

Open the gear → Report a bug. Budget inclusion defaults to off. Check returning to settings, Esc, path visibility and write status in both languages. `diagnostics` captures both pages at 100, 150 and 200%. At 150% the tool includes the budget and creates a ZIP through IMGUI buttons. Other scales check the initial state.
