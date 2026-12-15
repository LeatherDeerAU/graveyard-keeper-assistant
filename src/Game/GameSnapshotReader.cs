using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.Game
{
    public sealed class GameSnapshotReader
    {
        readonly VendorQuoteReader vendors = new VendorQuoteReader();
        public void ReadSales(GameSnapshot snapshot, KeeperRecipes.Page page)
        {
            if (snapshot.gameStarted)
                snapshot.sales = vendors.Read(ItemSales.Item(page), ItemSales.Quantity(page, snapshot.inventoryIndex));
        }
        public GameSnapshot Read()
        {
            var snapshot = new GameSnapshot
            {
                language = KeeperAssistantMod.Game.ItemLabels.Language,
                gameStarted = MainGame.game_started && !MainGame.game_starting,
                paused = MainGame.paused
            };
            var game = MainGame.me;
            if (!snapshot.gameStarted || game == null || game.save == null || game.player == null)
                return snapshot;
            ReadCalendar(snapshot, game.save);
            ReadPlayer(snapshot, game.player);
            ReadJournal(snapshot, game.save);
            var graveyard = WorldZone.GetZoneByID("graveyard", false);
            if (graveyard != null)
            {
                float quality = graveyard.GetTotalQuality();
                if (!float.IsNaN(quality) && !float.IsInfinity(quality))
                    snapshot.graveyardQuality = quality;
            }
            return snapshot;
        }

        static void ReadCalendar(GameSnapshot snapshot, GameSave save)
        {
            snapshot.day = save.day;
            snapshot.weekday = save.day_of_week;
            snapshot.dayName = CalendarKnowledge.Day(snapshot.weekday, snapshot.language);
            snapshot.visitor = ItemLabels.NPCName(CalendarKnowledge.Visitor(snapshot.weekday)) + " · " + CalendarKnowledge.Location(snapshot.weekday, snapshot.language);
            var clock = TimeOfDay.me;
            if (clock != null)
            {
                snapshot.dayFraction = clock.GetTimeK();
                snapshot.phase = clock.time_of_day_enum.ToString();
                snapshot.secondsToDayChange = clock.GetSecondsToTheMidnight();
            }
            var environment = EnvironmentEngine.me;
            snapshot.clockStopped = snapshot.paused || (environment != null && environment.IsTimeStopped());
        }

        static void ReadPlayer(GameSnapshot snapshot, WorldGameObject player)
        {
            snapshot.zone = player.cur_zone;
            var data = player.data;
            if (data == null)
                return;
            var parameters = data.GetParams();
            if (parameters != null)
                foreach (var key in parameters.Types.ToArray())
                    snapshot.flags[key] = parameters.Get(key, 0f);
        }

        // Read labels after catalog refresh has invalidated names affected by perks/localization.
        public void ReadInventory(GameSnapshot snapshot)
        {
            var game = MainGame.me;
            if (!snapshot.gameStarted || game == null || game.save == null || game.player == null || game.player.data == null)
                return;
            snapshot.inventory = CarriedInventoryReader.Read(game.player.data);
        }

        static void ReadJournal(GameSnapshot snapshot, GameSave save)
        {
            if (save.unlocked_phrases != null)
            {
                snapshot.availableDialogueTopics = new HashSet<string>(save.unlocked_phrases);
                // Clotho's two initial offers are ordinary (non-@) menu entries.
                // The game enables them by default and blacklists both after either choice.
                // Intentional Cyrillic 'с' matching vanilla Graveyard Keeper asset ID — do not replace with Latin 'c'
                snapshot.availableDialogueTopics.Add("сlotho_pot");
                snapshot.availableDialogueTopics.Add("сlotho_vat");
                if (save.black_list_of_phrases != null)
                    snapshot.availableDialogueTopics.ExceptWith(save.black_list_of_phrases);
            }
            snapshot.technologies = save.unlocked_techs == null ? new List<string>() : new List<string>(save.unlocked_techs);
            snapshot.unlockedCrafts = save.unlocked_crafts == null ? new List<string>() : new List<string>(save.unlocked_crafts);
            if (save.known_npcs != null && save.known_npcs.npcs != null)
                foreach (var npc in save.known_npcs.npcs)
                {
                    if (npc == null || npc.tasks == null)
                        continue;
                    foreach (var task in npc.tasks)
                    {
                        if (task == null || string.IsNullOrEmpty(task.id) ||
                            (task.state != KnownNPC.TaskState.State.Visible && task.state != KnownNPC.TaskState.State.Complete))
                            continue;
                        snapshot.tasks.Add(new TaskInfo
                        {
                            npc = npc.npc_id,
                            id = task.id,
                            state = task.state.ToString(),
                            text = KeeperText.Journal(ItemLabels.Clean(task.GetTaskText()), snapshot.language)
                        });
                    }
                }
            if (save.quests != null)
                ReadSystemQuests(snapshot, save.quests);
        }

        static void ReadSystemQuests(GameSnapshot snapshot, QuestSystem quests)
        {
            var current = new HashSet<string>();
            foreach (var quest in quests.GetCurrentQuests())
            {
                if (quest == null || quest.definition == null) continue;
                var definition = quest.definition;
                snapshot.questIds.Add(definition.id);
                if (definition.quest_visible && current.Add(definition.id))
                    AddSystemQuest(snapshot, definition.id, "Visible", definition.arrow_wgo_custom_tag, definition.arrow_wgo_obj_id);
            }
            var balance = GameBalance.me;
            if (balance == null || balance.quests_data == null) return;
            foreach (var definition in balance.quests_data)
                if (definition != null && definition.quest_visible && !current.Contains(definition.id) &&
                    quests.IsQuestSucced(definition.id))
                    AddSystemQuest(snapshot, definition.id, "Complete", definition.arrow_wgo_custom_tag, definition.arrow_wgo_obj_id);
        }

        static void AddSystemQuest(GameSnapshot snapshot, string id, string state, string targetTag, string targetId)
        {
            // QuestListItemGUI uses the qt_ prefix, while KnownNPC uses task_.
            string text = KeeperAssistantMod.Features.Quests.QuestGuideService.SystemObjective(id, snapshot.language,
                key => KeeperText.Journal(ItemLabels.Clean(GJL.L(key)), snapshot.language));
            if (text != null)
                snapshot.tasks.Add(new TaskInfo { npc = "player", id = id, text = text, state = state,
                    targetCharacter = KeeperAssistantMod.Features.Quests.QuestGuideService.SystemTargetCharacter(targetTag, targetId) });
        }
    }
}
