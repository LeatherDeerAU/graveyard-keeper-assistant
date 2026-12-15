# Gerry’s static dialogue

**English** · [Русский](README.ru.md)

The pilot uses current quests and a verified graph. It neither intercepts dialogue nor records a runtime journal, read flags or extra save data. Generators check RU/EN dictionary keys and store nodes, keys, roles and order in C#. The notebook loads original lines from the installed game. For Rosa’s Russian menu entry it reads the key’s own text before the game substitutes a shared topic. Summaries are written separately.

## Reproduce the data

Run from the root with Python, UnityPy and Node.js.

```powershell
python tools/dialogue/extract-gerry.py $env:KEEPER_GAME_ROOT .cache/gerry-authoring
node tools/dialogue/proof.test.cjs
node tools/dialogue/build-gerry.cjs .cache/gerry-authoring
```

The extractor reads `resources.assets`, finds `crafting_skull_3`, `lng_ru` and `lng_en` by name and checks every s1/s2 writer across the resource’s MonoBehaviours. Full resources and dictionaries stay in `.cache/`. Generated C# records resource and graph SHA-256. The generator accepts only reviewed node types and links. Review new branches, dynamic text and extra state writers. This model covers the studied game version and a subset of FlowCanvas.

To prove a line is mandatory, remove it and test reachability of all state writers from every control entry. With the line removed, no writer may be reachable. Exclude value bindings from control edges, the writer itself and later lines. Tests cover optional branches, multiple writers, alternate entry, a cycle, an unreachable writer and dialogue after a state change.

| Evidence | History | Current conversation |
|---|---|---|
| player/s1 Visible, s2 absent | None | Hidden until conversation |
| crafting_skull_3/s2 Visible (1201) | Answer 1165 and 15 lines 1171–1199 | None |
| crafting_skull_3/s2 Complete (1213) | Previous history plus answer 1207 | 15 lines after 1213 |
| player/s1 Complete (1278) | Both answers and 30 lines | None |
| No positive evidence | Unknown | None |

The second conversation requires `@souls_s_s2_1_ask` unlocked at 1203, unreachable without 1201. Its states therefore confirm the first conversation. Menu 134 and the phrase's sole Flow_UnlockPhrase were checked. Match states by NPC owner. The 1221→1223 loop adds no duplicate text. At 1249, Out drops the key (1251), while On Finished continues dialogue (1262). Writer 1278 cannot prove pickup. Check the backpack separately. A node alone cannot establish that later lines have been heard.

`QuestDialogueJournal` computes stages and blocks, `GerryDialogueData` stores keys and graph findings, `QuestHelpService` adds them to the card and `QuestPanel` renders expandable blocks. Completed s1 remains available and s2 joins the main card. Expansion state is transient and independent of saved settings. `snake_blood` remains unconnected.

## Live check

```powershell
./tools/dialogue/Read-Live.ps1 -Baseline .cache/gerry-live/before.json
```

This reads an existing `state.json` once. In real play check the initial card → first conversation → s2/Visible and conversation history → hand-in → final history. The player handles dialogue. Tools leave stages, inventory and saves unchanged. The current conversation at s2 Complete may exist only between 1213 and 1278. A one-second snapshot can miss it. Tests cover both boundaries separately.

## Rosa’s vampire conversation

Run from the root with Python 3.11+ and UnityPy.

```powershell
python tools/dialogue/build-rose.py $env:KEEPER_GAME_ROOT
python tools/dialogue/build-rose.py $env:KEEPER_GAME_ROOT --check
```

The generator finds `lng_ru` and `lng_en` in the installed `resources.assets` by name (150200 and 150192 in the checked build). It extracts only the chosen phrase and dialogue. `RoseDialogueData.cs` records resource and graph SHA-256. Changes to either verified graph or extra references to the quest or phrase stop generation. `--check` compares regenerated C# without writing.

| Evidence for `npc_shepherds_wife/s_ev_6_rose_vampire` | Established facts |
|---|---|
| `Visible` | The quest appeared. Answer and lines remain hidden. |
| `Complete` | The player chose the vampire topic. The following 13 lines are available as a script. |

Across all MonoBehaviour and TextAsset entries two quest writers were found. `refugee_ev_s6_main_part` (150944) sets `Visible` at 122 with explicit owner `npc_shepherds_wife`. Node 134 later unlocks `@refugees_s7_3`. The previous scene belongs to someone else.

Menu 13 in `npc_shepherds_wife` (150560) calls answer function `@refugees_s7_3` (107). Node 111 blacklists the answer and leads to the only `Complete` writer (113). With empty `NPC id`, `Flow_SetTaskState` takes the current character's `obj_id`. In `Flow_Talk`, `Player talk` identifies the player. Empty unbound `WGO` on other lines means Rosa.

After 113, `On Finished` follows 13 lines at 115–144 with animation and a wait between 125 and 132. A separate `Out` at 117 triggers wait and sound at 150 → 153. After 144, macro `ev_s8_check_start` (146) also considers the Astrologer and farmer’s son. Rosa’s quest confirms the answer was selected because `Complete` precedes her lines.

## Quest catalog 1.407

Run `python tools/dialogue/test-quest-dialogue.py` from the root without the game or UnityPy. These tests are part of `python scripts/keeper.py check`.

Extraction needs Python 3.11+, UnityPy and Windows 1.407 files matching the [profile](quest-system-schema.json). Check current data first.

```powershell
python tools/dialogue/build-quest-dialogue.py $env:KEEPER_GAME_ROOT --check
python tools/dialogue/build-vampire.py $env:KEEPER_GAME_ROOT --check
```

The generator checks SHA-256 of `resources.assets` and `Assembly-CSharp.dll`, reads all `Flow_SetTaskState` writers, RU/EN strings and the `QuestDefinition` array from `GameBalance`. The QuestSystem model preserves system goal declarations, conditions and game navigation points. `--check` compares C# with `QuestScenarioData.cs` and the in-memory JSON hash with `REPORT_SHA256`. Add `--report` to inspect it.

```powershell
python tools/dialogue/build-quest-dialogue.py $env:KEEPER_GAME_ROOT --check --report review/quest-catalog-audit.json
```

Save before and after reports under `review/` and compare them when changing rules. Omit `--check` to update C#. For intended catalog changes update `REPORT_SHA256` from the repeat check and check again. Commit only code and hash. Neither build nor play depends on the report.

For `Visible` and `Complete` trace incoming control flow for the exact owner. Merged paths establish their common section before the write. Multiple writers must agree on confirmed history across all paths. A line requires `On Finished`, an identified speaker and supported game key. An early save changed by `GameSave.LateSaveFixer` alone cannot prove dialogue. The schema records six IL write sites. Later lines require separate evidence.

Link an active topic to a step only if granting the quest already unlocked the exact completion choice. The game requires the exact unlocked key and no blacklist entry. Extract item costs from a literal `Item` in `Flow_Answer.price`. Audit checks, events and point references. A previous scene's point cannot establish present NPC position. Cards without confirmed detail keep the localized journal objective.
