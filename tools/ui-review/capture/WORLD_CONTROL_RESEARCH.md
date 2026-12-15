# Time and NPC movement in the Graveyard Keeper QA copy

**English** · [Русский](WORLD_CONTROL_RESEARCH.ru.md)

In slot 25, the Farmer closes his house just as Adam closes the pottery. Both remain in the world. The original notebook could send players to an inaccessible character. The Bishop spent more than a third of a game day traveling to his destination.

## Method

Windows 1.407, Unity 2020.3.17f1. All runs used temporary copies of slot 25 from `backups/qa-save/save/`. SHA-256 for `25.dat` was `44fb707792e66f87cfa5ec8f67213790cc972625100e3c8806257eb1dc2367df` and for `Assembly-CSharp.dll` it was `e72e4270e4b88dd0a87ca23c9cf1750aec4c4a0fedb40b6d2dae7902fc9c7fd8`. The keeper remained at home from day 143, fraction 0.372.

The main `review/world-clock-probe-02/npc-transitions.jsonl` trace recorded 26,067 rows in 90.02 s of accelerated simulation from 143.37196 to 149.37284. Of 85 IDs, 61 were known characters. Some names share an object, e.g. `npc_light_keeper` and `npc_lightkeeper`. No matching NPCs appeared for `player`, `npc_church_visitor` or `body_lying`. At least one observation changed for 43 IDs between boundary samples. Alongside are `world-clock.jsonl` with measurement boundaries and `player.log` with game events. All `review/` paths refer to a local project archive.

Two independent `--scan` runs recorded 20,455 rows in 90.03 s under `review/qa-scan-01/` and 22,273 in 90.02 s under `review/world-clock-verified/`. Both observed the same 85 IDs. Frame rate affects sampling and movement. The Astrologer arrived at 144.21107, 144.24369 and 144.22352, a spread of 0.03262 days or about 14.7 game seconds. Capture near the middle of an interval or check arrival at the GD point.

Repeat with `capture.py --scan --game <game-dir> --save <path-to-25.dat> --after <runtime.dll> --output <new-dir>`. The scanner calls the loaded build's `NpcLocations.IsPresent` and `EntranceNotice`, reads `IsDisabled()`, `cur_gd_point`, coordinates, zone and `is_in_home` separately, and logs initial state, transitions and final state. Objects refresh when world list length changes and at least once per game second. For duplicate IDs the scanner prefers a present instance. Sub-frame changes can escape detection.

## Advancing time

- `GameSave.day_of_week` is `day % 6`. The day fraction `k = TimeOfDay.me.GetTimeK()` equals `(time_of_day + 1) / 2`. A full cycle lasts 450 game seconds. 144.21107 means day 144 plus 0.21107 of the day.
- `EnvironmentEngine.Update` adds `Time.deltaTime / 225` within −1 to +1. Crossing +1 subtracts 2 and calls `OnEndOfDay`. This increments `day`, refreshes HUD, checks `end_of_day` quests and runs weather and bank trading. Pause, loading, disabled time or blocked input can stop the clock.
- In a separate copy at 143.372 we set `save.day = 144` and called `TimeOfDay.me.SetTimeK(0.08f)`. This wrote `time_of_day` and passed it to `EnvironmentEngine.SetTime`. Skipped scripts fired together at 144.08. Adam and the blacksmith remained outside and the Astrologer had just started walking. In continuous simulation both residents were home. See `review/world-clock-probe-direct/`. Direct assignment skips `OnEndOfDay`.
- The tool uses continuous simulation at `Time.timeScale = 30`, slows near the target and stops at zero. A world change, death or stalled clock for 12 real seconds aborts the run. The keeper survived this cycle with no sign of saving in the log. World events, movement and trade continue. Order cases chronologically and restart to restore the initial world.
- JSON `weekday` accepts 0–5, `phase` accepts `night` (0.08), `morning` (0.25), `day` (0.50), `evening` (0.82). Game thresholds are 0.15, 0.35 and 0.70. Phase alone picks the next reachable time. Day alone preserves the initial fraction. Repeating an already reached phase that day keeps time still. For `weekday=0, phase=night` the first skip took 11.03 s, the repeat under 0.001 s. Both ended at 144.079999. See `review/world-clock-probe-repeated/world-clock.jsonl`.

## Weekly visitors

First observed transition frames follow. `IsPresent` includes both journeys. The middle columns show acquiring and losing `gd_finish_*`. Individual conversations were not tested at those instants. Decimals identify log rows. Compare runs by ranges due to variable time steps and routes.

| Cycle day and visitor | Appeared | Arrived | Left destination | Back in reserve |
|---|---:|---:|---:|---:|
| 0 · Astrologer | 143.90154 | 144.21107 | 144.80154 | 145.10761 |
| 1 · Bishop | 144.90152 | 145.26520 | 145.90128 | 146.26338 |
| 2 · Ms. Charm | 146.10252 | 146.20786 | 146.90342 | 147.00948 |
| 3 · Merchant | 147.10167 | 147.17595 | 147.75100 | 147.82187 |
| 4 · Snake | 147.90115 | 148.05960 | 148.65140 | 148.79966 |
| 5 · Inquisitor | 149.10112 | 143.41632 | 143.80647 | 144.11972 |

The Inquisitor was already walking uphill at the start. His appearance was recorded on the next cycle. Visits overlap. The Bishop remains until 146.26338 when Ms. Charm is already at the tavern. Available now needs a travel check because presence alone cannot establish conversation access.

## Residents, traders and doors

Min/max day fractions over six days. Most rows show `IsPresent` switching on and off. Houses use specific events. Ranges straddling midnight are marked.

| Resident or group | Appears / goes out | Disappears / goes in | Evidence |
|---|---:|---:|---|
| Adam | 0.3130–0.3161 | 0.0191–0.0251 | Pottery closed warning while presence stays true |
| Farmer | 0.3927–0.4007 | 0.0942–0.0995 | `is_in_home` changes. Reaches home point by 0.1215–0.1258 |
| Blacksmith | 0.3027–0.3054 | 0.0246–0.0315 | Leaves and returns to `gd_blacksmith_home`. Home flag clears later near 0.32 |
| Carpenter | 0.2925–0.2946 | 0.0071–0.0144 | `gd_carpenter_home` |
| Stonecutter (`npc_engineer`) | 0.2530–0.2550 | 0.9713–0.9830 | `bricklayer_at_home_2_tp_gd` |
| Miller | 0.2626–0.2651 | 0.9772–0.9845 | `miller_in_house_2_gd` |
| Beekeeper | 0.3234–0.3249 | 0.0285–0.0338 | Presence and home flag change |
| Dig | 0.2332–0.2358 | 0.9383–0.9478 | Presence and home flag change |
| Farmer’s son | 0.2428–0.2460 | 0.9880–0.0016 across midnight | One object with two IDs |
| Lighthouse keeper | 0.3628–0.3655 | 0.0669–0.0710 | Two IDs, `is_in_home` clears several frames later |
| Rosa | 0.2428–0.2460 | 0.9516–0.9674 | `npc_rosa` and `npc_shepherds_wife` |
| Shepherd | 0.3525–0.3571 | 0.1029–0.1059 | Home flag clears at 0.4006–0.4088 |
| Clotho | 0.3830–0.3900 | 0.0874–0.0905 | Still absent at the start of the observed day |
| Alice | 0.2825–0.2850 | 0.7889–0.7937 | Tavern |
| Marquis Teodoro | 0.2046–0.2146 | 0.7789–0.7924 | Camp |
| Refugees 1–3 | 0.2040–0.2124 | 0.7604–0.7979 | Second briefly returned at 143.7780 |
| Villagers and tavern visitors | 0.2081–0.2289 | 0.7898–0.8723 | `npc_redneck_1..9` and `npc_citizen_woman_1..2`. Second woman briefly returned at 147.8308 |
| Night guard with torch | 0.7529–0.7556 | 0.1942–0.2393 | Leaves in evening and returns in morning |
| Guards 2–4 | 149.1030–149.1060 | 144.1012–144.1289 | Inquisitor escort, one arrival and departure per cycle |

**Farmer door restriction.** In the copied `resources.assets`, the `Teleport` graph checks relations with Adam at 188 and the Farmer at 200. At 40 or higher, nodes 192 and 204 check `is_in_home`. Zero leads to `DoorIsOpen` and one to `dont_disturb_at_night_say` via 196 and 208. The studied `NpcLocations.EntranceNotice` checked Adam. The first experiment skipped the farm door. Follow-up results appear below. The blacksmith uses node 96 with threshold 80. Being home alone cannot prove other doors are blocked.

**Koukol depends on progress.** With `appear_hunchback=0` he stayed at (12864, −6336) for six days and `IsPresent` excluded him. In a separate fresh copy the sole change was `player.SetParam("appear_hunchback", 1f)`. The game launched `spawn_hunchback` at 143.7001. Koukol appeared at 143.70768, reached `npc_hunchback_finish` at 143.75020, left at 144.20459 and moved to `default_destroy_point` at 144.24558. This one-day test used an artificial condition. Logs and flag change are under `review/world-clock-probe-koukol/`.

**Absence.** No observed object returned true from `IsDisabled()`. This version checks parent GD point activity. Removed NPCs usually moved to `gd_stock_*` or `default_destroy_point`. Track presence, door access and visits separately.

## Moving and capturing the world

Eight locations were checked in `scene_graveyard` using Unity world units, `game.player.pos` and `GetMyWorldZoneId()`. Local archive paths are `review/location-captures/` for frames and log and `review/locations-research.md` for transitions.

| Preset | Place | X, Y | Zone |
|---|---|---|---|
| `yard` | Workyard | 4880, −320 | mf_wood |
| `home` | House | 2498, −6294 | home |
| `garden` | Garden | 5968, −1472 | garden |
| `morgue` | Morgue | 9744, −11206 | morgue |
| `tavern` | Tavern | 4976, −8002 | tavern |
| `pottery` | Pottery | 9840, −14616 | empty string |
| `witch-hill` | Witch Hill | 8108, 1854 | hill |
| `lighthouse` | Lighthouse | 25596, −1982 | sealight |

The tool calls `MainGame.me.player_char.TeleportWithFade(point / 96f, null, onFinished)`. The game recalculates the chunk, moves the camera and clears `dont_update`. The driver waits for the callback and checks player and camera within 96 units. A garden chest collision shifted the keeper to X = 5957.1. `player_component.UpdateZone()` immediately corrected the HUD zone. Lighting and interiors were checked visually.

`player.cur_zone` stayed empty at all eight locations. Before capture after teleport, the tool calls `WorldObjectRegistry.Clear()` and waits for UI refresh. Even `GetMyWorldZoneId()` returned an empty string in the pottery. Check coordinates in `NpcLocations` there. Teleporting inside bypasses the door. Simulation continues and calls `CheckKeyQuests("teleport")`. In the tavern `first_actress_song` started and immediately ended.

The [fast-forward preset](cases-world.json) ran at 1920×1080. In `review/qa-world/after/`, `adam-night.png` shows the closed pottery on day 144, `bishop-day.png` the Bishop's visit on day 145 and `yard-f7.png` labels after moving to the yard. The first two show notebook information while the player was at home.

### Native windows and hints

- `native-chest` finds the closest chest with the item within 120 units, in the garden `mf_box_stuff` ID 96341. The tool marks the item before `GUIElements.me.chest.Open(target)` and waits for `KeeperAssistant_WantedItemFrame` and `KeeperAssistant_StorageTitle`. Both peat stacks (100 and 96) had gold outlines and the title and quill appeared. Naming and transfers were untested.
- `native-map` calls `NpcNavigationOverlay.OpenMap` and waits for the map. Adam and Horadric's tavern entrance markers were checked. Windows close via `OnClosePressed()`.
- The [full set](cases-full.json) also shows the home chest with 155 honey and mature lentil hints. For `world-crop` the driver chooses a real plot from `WorldObjectHitTest` projections and sets hover before rendering. This checks highlighting and text without F7. Physical mouse selection remains untested.

## Interaction checks on December 12, 2026

The original test used isolated copies of slot 25 and compared 22 pairs of screenshots in English and Russian.

**Doors.** In 28 game graph attempts there were 17 refusals and 11 entries. At friendship 39 the Farmer's relationship threshold blocked entry. At 40 and 100 the game returned `homes_at_night_npc` while `is_in_home=1` and opened afterwards. Adam behaved the same. The blacksmith, carpenter, stonecutter and miller houses blocked 79 and allowed 80, even at `is_in_home=1` for the blacksmith. Separate mill and Eirik’s hatch access could not be reproduced on this save.

**Dialogue and trade.** All six visitors gave short replies in both directions. None of 14 road encounters opened a menu, including the Astrologer and Bishop after day rollover. At the lighthouse and graveyard both dialogue and trade opened. At 146.10080 the Bishop was still returning and said `bishop_on_way`. The next visit countdown cannot describe current position.

**Scanner refinement.** The observer checks the loader hash before taking the active mod assembly. `world-clock.jsonl` records its name. Changes to `on_the_way_now` trigger `npc-transitions.jsonl` entries even without movement. `review/npc-scan-main/` contains 24,204 observations across six days for all 85 IDs. All six visitors had an empty point and flag 1 on the road. At `gd_finish_*` it cleared. Some retained 1 in reserve. Check it after `IsPresent`.

**Other residents.** The travel flag appeared during physical presence for 39 IDs. For 23 including the six visitors, graphs contain a single-line reply branch. These include the Farmer, his son, blacksmith, carpenter, Adam, beekeeper, Dig, lighthouse keeper, shepherd, Rosa and camp residents. IDs include aliases. See `review/npc-scan-main/audit.tsv` for graphs and nodes. Only weekly visitors had direct travel dialogue tests. A flag alone cannot establish unavailability for others.

**Repeatability.** After several pauses in a long series a guest could remain on the road through daytime capture. Controls at 144.50 and 145.50 started from the original copy and checked `gd_finish_astrologer` and `gd_finish_bishop` in logs. The Farmer's night frame used 144.134. At 144.08 he was still outside.
