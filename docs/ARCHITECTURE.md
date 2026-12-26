# Code map

**English** · [Русский](ru/ARCHITECTURE.md)

[Build](BUILD.md) · [Test suites](BUILD.md#test-suites) · [Caches and exports](DATA.md) · [UI](UI_GUIDE.md)

`KeeperLoader` lives for the BepInEx session and loads a replaceable DLL containing `AssistantRuntime`. Game adapters read the world on the Unity thread. The session combines a snapshot and the current world's plans. Panels render the result and send commands back to the session.

## Find a feature

Start in [src/](../src). Find the rule you want to change, then follow the data to the next component.

| Task | Code path |
|---|---|
| Reload DLL, F9 | [Host/KeeperLoader](../src/Host/KeeperLoader.cs) → [Runtime/KeeperAssistant](../src/Runtime/KeeperAssistant.cs) → [AssistantRuntime](../src/Runtime/AssistantRuntime.cs) |
| Backpack, workstations and storage | [Game/GameSnapshotReader](../src/Game/GameSnapshotReader.cs), [WorldInventoryReader](../src/Game/WorldInventoryReader.cs) → [Core/SnapshotInventory](../src/Core/SnapshotInventory.cs) → [InventoryPanel](../src/Features/Inventory/InventoryPanel.cs) |
| Chest names and markers | [Game/StorageTitleEditor](../src/Game/StorageTitleEditor.cs), `AssistantSession.RenameStorage`, [UI/StorageWorldMarker](../src/UI/StorageWorldMarker.cs), `StorageMarkerPickup` |
| Recipes, qualities and chains | [Game/RecipeCatalogReader](../src/Game/RecipeCatalogReader.cs) → [Features/Recipes](../src/Features/Recipes), specifically `RecipeIndex`, `RecipeChain`, `RecipeApplications` and `RecipesPanel` |
| Batch and estimate | [Persistence/GoalSession](../src/Persistence/GoalSession.cs) → [ResourceGoal](../src/Features/Goals/ResourceGoal.cs) and [MaterialBudget](../src/Features/Goals/MaterialBudget.cs) → [GoalsPanel](../src/Features/Goals/GoalsPanel.cs) and `UI/GoalHud` |
| Buyers and coins | `Game/VendorQuoteReader` and `SaleRouteReader` → `Features/Recipes/ItemSales`, `ItemSalesPanel`. Denominations live in `Core/KeeperMoney` and `UI/NotebookMoney` |
| Characters and calendar | `Game/NpcPresence` → `NpcAvailability` → [NowPanel](../src/Features/Now/NowPanel.cs). `UI/QuestCharacterNavigation` opens the native view |
| Quests and dialogue | [Features/Quests](../src/Features/Quests) → `QuestGuideService.Describe` → `QuestHelpService.Describe` → `QuestPanel`. [Check a stage](DATA.md#quests) |
| F7 and hover | `Game/WorldObjectRegistry`, `WorldObjectHitTest`, `WorldSpriteOutline` → [WorldObjectInspector](../src/Features/World/WorldObjectInspector.cs) → `UI/WorldObjectLabelRenderer` |
| Window and input | [UI/OverlayWindow](../src/UI/OverlayWindow.cs), `Game/KeeperHotkeys` and `OverlayInputGuard`. Pointer position and focus determine input capture |
| Text and icons | [Localization](../src/Localization) for original strings and [translations](../translations/README.md), `Game/ItemLabels` and `ItemIcons` for game names and sprites |
| Diagnostics | `Host/KeeperDiagnostics` and `DiagnosticFiles` → `Features/Goals/BudgetReplay`. [Replay a calculation](DIAGNOSTICS.md#reproduce-a-material-allocation) |
| Persistence and exports | [Persistence](../src/Persistence) manages player files. `Core/ExportCopy` → `Runtime/SnapshotExporter` writes [diagnostic snapshots](DATA.md#json-exports) |

## Optional craft orders

`AgentCraftClient` resolves the in-process delegate `local.keeper.agent.craft.v1` from the current AppDomain. Both sides check the current save object. Agent builds the plan on the game thread. The notebook submits a recipe, mode, amount, batch yield and optional reserve. Only a separate command carrying the reviewed ID can start preparation or execution. A status poll can reattach after a runtime reload. It never submits a recipe. A save change discards the client state.

The notebook publishes its key and visibility while loaded. With the default key, Agent moves its panel to F5 and hides it while the notebook is open. F9 stops active work. Assistant also works without Agent. The loader contract is unchanged.

Stock, Recipes and Quests open the same draft in `RecipesPanel.Errands`. `ErrandStockContext` reads stock by chest identity. The runtime exposes controls based on Agent capabilities. Stock counts help the player choose an origin. Only a newly confirmed quote for the same save object can authorize movement.

The optional `errandKits` field in the companion plan document stores names, lines, quantities and places. Reopening a kit requires a new quote. Gathering and crafting permissions, execution progress and receipts stay out of the file. `RecipesPanel.Receipts` displays the Agent response. Preserve the difference between an unknown balance and a confirmed zero. See [order replay](../tools/ui-review/capture/ORDER_REPLAY.md) and [notebook operator](../tools/ui-review/capture/NOTEBOOK_OPERATOR.md) for runtime checks.

## Change boundaries

- In [Sources.props](../Sources.props), `CoreSource` holds Unity-independent logic, `RuntimeSource` contains game adapters and UI, `HostSource` covers the loader and `UiReviewSource` covers UI comparison.
- Distinguish total stock, selected zone, actual station access and sources. One item can contribute to multiple indicators. Never allocate a unit twice across goals in a shared estimate.
- The crafting observer updates `craftedCount`. Have uses the current snapshot. `hiddenFromHud` is independent of the active goal. Keep the legacy plan for migration and export. Use `browser.page` for current navigation.
- A failing `RuntimeComponent` should release its resources and leave the rest running. Test failures in `Tick`, `Render` and game handlers, reactivation and world changes.

## Loader contract

The loader uses reflection to find the global `KeeperAssistant` type. Keep `local.keeper.loader` and these signatures stable.

```text
Initialize(string, Action<string>, string) : void
Tick() : void
Render() : void
CaptureState() : string
TryStop() : bool
Resume() : void
```

1. Release (`KEEPER_RELEASE`) checks the embedded runtime SHA-256 once at startup and ignores F9 and `current.txt`. Development checks the name and SHA-256 in `current.txt` and supports F9. Both call `ConfigureDiagnostics` and `ConfigureHotkeys` before `Initialize`. Steps 2 and 3 describe Development swaps.
2. `CaptureState` pauses the old version, completes accepted actions, saves input and releases the editor and handlers. Window state, tabs and unsaved documents pass to the candidate.
3. While `TryStop` waits for export, the old `Tick` and `Render` stay paused. On capture, initialization or shutdown failure or timeout, `AbortSwap` drops the candidate and calls `Resume` on the old version.
4. `Initialize` leaves the profile and mouse alone. Game adapters attach on the accepted version’s first `Tick`.

After contract changes run `LoaderLifecycleTests`, `RuntimeLifecycleTests` and `ContractTests` against the built DLL. Test F9 while naming a chest and during export. Replacing the loader itself requires a restart.
