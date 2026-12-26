# Notebook data

**English** · [Русский](ru/DATA.md)

[Invalidation](#when-to-recompute) · [Player files](#player-files) · [Export](#json-exports) · [Measurements](#measurements)

`AssistantRuntime` reads the world roughly once a second on the Unity thread. Each `Tick` checks for a slot change, a new save object or world loading. Discard addresses, markers and calculations from the previous world.

## When to recompute

The optional Agent client polls the current save every 0.4 seconds. It keeps an unchanged response by reference. A terminal order result triggers one inventory refresh, including a refusal after confirmation. A preview refusal stays in the editable draft. Closing the recipe leaves the order in Agent. The client clears status and receipt state on a save change.

| Owner | Invalidation and update rules |
|---|---|
| `RecipeCatalogReader.Generation` | Save object, technologies, perks or language changed. Rebuild names, search, methods and `RecipeIndex.MethodKey`. For station supplies check `stationCostOnly` and `stationResourceName`. Allow for uncertainty in older exports |
| `RecipeIndex.AvailabilityVersion` | Changes to `stationPresent` or `unlocked` require reassessing methods, qualities and chains. `RecipeApplications` clears direct and indirect use caches. The ingredient index depends on catalog generation |
| `ItemLabels` | Language, catalog, save object, slot, seed, exit and reload. Key on exact case-sensitive `Item.id`. Cache successful names only. Skip temporary ID fallbacks on failure |
| `SnapshotInventory` | On each ready snapshot index backpack and chest slots separately by exact quality. Skip unopened village storage contents. Opening requests an extra snapshot |
| `InventoryPanel` | Snapshot, query, filter, allowed qualities or catalog generation. From two characters onward supplement stock results from the catalog |
| `GoalSession` | A snapshot or goal change updates materials and nested recipes. Other goal summaries are lazy. Production updates `craftedCount` separately for matching unfinished goals. On collection failure clear calculations and highlights |
| `GoalWorldMarkers` | Recompute from the snapshot, demand and outstanding pickup marks. Project every frame. Clear on zone or world change or when highlighting is off |
| `KeeperLegacyPlanning` | Composition, availability, quantity, acceptable qualities, acquisition rules or goals changed. Refresh labels separately. Hidden page calculations stay `pending` until opened |
| `QuestHelpService` | Key by owner, ID, quest state, language and method. Reset on snapshot, index generation or availability changes. Journal and export share the result |
| `WorldObjectRegistry` | Every second and immediately on zone, catalog generation or language change. Clear names on language or world change. Full reset clears scene objects and station IDs |
| `WorldObjectHitTest` and `WorldSpriteOutline` | Masks, textures, sprites and failed reads are zone-specific. Release on zone or world change, shutdown or label failure |
| `OverlayTheme` | First frame and scale changes. Keep texture borders in original pixels |

## Storage

`WorldInventoryReader` collects `stationLocations` with the station zone and `additionalZoneIds`. Goal cards use the prepared index. Check bags inside chests, quality and which source owns an item. A zone inferred from a location name alone cannot establish station access.

[Wheres Ma Storage](https://github.com/p1xel8ted/Graveyard-Keeper-Mods/tree/7257416654750d5bd19a2e64803d800596f15644/src/WheresMaStorage) may extend access through `GetMultiInventory`, rename headers and use F7. This is based on source review. Joint operation is untested. For transfers confirm the chest, original stack and actual decrease. Global `RemoveItem` consumption must leave a pickup marker intact.

## Quests

- Start with the journal owner and ID. `QuestKnowledge` defines requirements, `DialogueDefinition.ResolveStage` picks the stage and `QuestHelpService.BuildJournal` collects actions, history and counts. Check active, completed and same-name quests belonging to someone else.
- The [generator](../tools/dialogue/README.md#quest-catalog-1407) writes associations to `QuestScenarioData.cs`. Dialogue comes from game localization. Exclude locked topics on each snapshot. Fall back to the journal text when a stage is uncertain. Run `QuestCatalogTests` and `QuestHelpTests`.
- `ItemKnowledge` describes acquisition. In `ItemAvailability` check backpack and storage before recipe availability, station and ingredients. A returned catalyst adds no new item. Account for reuse between batches.
- For `installedPortalParts` distinguish an inspected empty pedestal from an unknown state when the object is unavailable. Prepare Gerry’s progress once per snapshot.

## Sales

`GameSnapshot.sales` applies to an exact quality ID and quantity. A new ID requests a price on the next main-thread update. If quantity changes between polls, allow at least 150 ms after a quote. Display only a matching key up to three seconds old.

`currentTier` is the present level. `requiredTier` is the nearest higher tier where `CanBuyItem` allows the purchase under otherwise current conditions. Use a separate `Item` and keep `canBuy=false` for conditional buyers. Avoid predicting future prices. `sales.routes` lists special routes separately. Return `unknown` when evidence is insufficient.

The [static audit](../tools/sales-audit/README.md) cannot confirm tier reachability, funds, schedule or payout. Compare a single item and a whole batch of one quality with an open shop. Test insufficient funds and an unavailable NPC. Slowly move the slider to the end and back, wait three seconds and release outside. Confirm the quantity persists and price refreshes without trading.

## Player files

Paths start at `BepInEx/KeeperAssistant/`. These files persist independently of diagnostic exports.

| File | Contents |
|---|---|
| `user-state/settings.json`, schema 1 | Shared window and scale. `autoScale` applies on first launch and migration |
| `user-state/plans/<hash>.json`, schema 1 | World, plans, favorites, marker and `storageMeta` v2 with names, labels and opened status |

During a runtime swap, `assistantUI` (schema 1) transfers tabs, scroll positions, cards and unsaved documents.

The plan key depends on the full saves path and slot name. Archive the old document when `dungeonSeed` changes. Skip writes for unknown slots and preserve future formats. Test reload after migration with `StateTests`.

## JSON exports

Set `ExportSnapshotJson = true` in `[Diagnostics]` in `BepInEx/config/local.keeper.loader.cfg` and restart. Writing defaults to off. Old files remain on disk. Keep exports private and use a [sanitized report](DIAGNOSTICS.md) for bugs.

| File | Write trigger |
|---|---|
| `state.json`, schema 3 | Each snapshot accepted while the exporter is idle. Preserve `assistantUI`, `goalsPlan`, `viewPlan` and `plan` compatibility |
| `recipes.json` | Ready catalog generation or availability version changes |
| `blueprints.json` | New ready catalog generation |

[ExportCopy](../src/Core/ExportCopy.cs) detaches mutable DTOs and lists on the Unity thread, preserves shared references in the copy and skips `[JsonIgnore]`. For exact `Store` and `ItemAmount` types update typed copying and `OptimizationTests` together. Subclasses and other DTOs use reflection.

[SnapshotExporter](../src/Runtime/SnapshotExporter.cs) serializes in the background and atomically replaces each file. Record a version only after success. Retry failures on the next poll. Wait for `Drained` on F9. Final shutdown allows one second. A late worker deletes its temporary file and leaves the next instance’s output untouched.

## Measurements

On macOS run from the repository root with exported game data.

```sh
python3 tools/Benchmark.py --dotnet /path/to/dotnet \
  --game-root "$KEEPER_GAME_ROOT" \
  --catalog "$KEEPER_GAME_ROOT/BepInEx/KeeperAssistant/recipes.json" \
  --state "$KEEPER_GAME_ROOT/BepInEx/KeeperAssistant/state.json"
```

Each scenario gets 20 warmups. Compare mean time and allocated bytes per operation for `snapshot JSON main thread` (serialization) and `detached snapshot main thread` (DTO copy). To evaluate stutter, run the same route in-game and measure frames that include collection. [Benchmark scenarios](../tools/Benchmark.cs)

## Sources

Read ingredients, yields, quality, technology and quests from the installed game. Verify stage IDs, version and DLC for each route. In `state.json`, `actions[].source` stores links for attributed hints.

Where's Ma Storage, Thoughtful Reminders and Max Buttons Redux in [p1xel8ted’s collection](https://github.com/p1xel8ted/Graveyard-Keeper-Mods) inspired search, reminders and quantity selection. [Vanilla Quest Journal](https://www.nexusmods.com/graveyardkeeper/mods/186) informed cards and favorites. The build contains no code from these mods.

<details>
<summary>Wiki references for route checks</summary>

- Days and Snake’s story — [Days](https://graveyardkeeper.fandom.com/wiki/Days), [Snake](https://graveyardkeeper.fandom.com/wiki/Snake)
- Merchant and Clotho — [Merchant](https://graveyardkeeper.fandom.com/wiki/Merchant)
- Faith for Ms. Charm — [Ms. Charm](https://graveyardkeeper.fandom.com/wiki/Ms._Charm)
- Acid and tools — [Astrologer](https://graveyardkeeper.fandom.com/wiki/Astrologer), [Restoration tools](https://graveyardkeeper.fandom.com/wiki/Restoration_tools)
- Gerry’s key — [Old rusty key](https://graveyardkeeper.fandom.com/wiki/Old_rusty_key)
- First zombie — [Gunter](https://graveyardkeeper.fandom.com/wiki/Gunter)
- Buffet tent — [Buffet tent](https://graveyardkeeper.fandom.com/wiki/Buffet_tent)
- Stamp — [Stamp](https://graveyardkeeper.fandom.com/wiki/Stamp)
- Donkey — [Cookbook](https://graveyardkeeper.fandom.com/wiki/Cookbook), [Donkey](https://graveyardkeeper.fandom.com/wiki/Donkey)
- Fish and pumpkin — [Quality fish fillet](https://graveyardkeeper.fandom.com/wiki/Quality_fish_fillet), [Clotho](https://graveyardkeeper.fandom.com/wiki/Clotho)
- Witness locations — [Locations](https://graveyardkeeper.fandom.com/wiki/Locations)
- Land for the tavern — [Gerry](https://graveyardkeeper.fandom.com/wiki/Gerry)
- Portal — [Portal](https://graveyardkeeper.fandom.com/wiki/Portal), [Emitter](https://graveyardkeeper.fandom.com/wiki/Emitter)
- Honey and well water — [Beekeeping](https://graveyardkeeper.fandom.com/wiki/Beekeeping), [Well](https://graveyardkeeper.fandom.com/wiki/Well)

Some pages were available only as search excerpts. Water yield from a bucket was checked against `ItemDefinition.drop_on_use` in the game.

</details>
