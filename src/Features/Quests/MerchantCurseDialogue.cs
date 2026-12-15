using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Quests
{
    internal static class MerchantCurseDialogue
    {
        // Intentional Cyrillic 'с' matching vanilla Graveyard Keeper asset ID — do not replace with Latin 'c'
        const string FirstTopic = "@сlotho_merch", RepeatTopic = "@сlotho_merch_again";
        const string HandInTopic = "@merchant_on_cure", Spice = "taste_booster:alchemy_1_spice";
        const string Recipe = "mix:mf_alchemy_craft_02:taste_booster:salt:alchemy_2_d_green::";

        internal static DialogueDefinition Create(DialogueTask task, DialogueLine[] issue, DialogueLine[] history)
        {
            var request = new DialogueExcerpt("catalog.issue", "dialogue.curse.request", issue);
            var ending = new DialogueExcerpt("catalog.completion", "dialogue.catalog.completion", history);
            // npc_witch asset 150568: menu 107 out_0, then twelve consecutive speech nodes.
            var witch = new DialogueExcerpt("curse.witch", "dialogue.curse.witch", new[]
            {
                new DialogueLine("107", FirstTopic, "player", "answer", isMenuTopic: true),
                new DialogueLine("112", "сlotho_merch_1", "player", "speech"),
                new DialogueLine("114", "сlotho_merch_2", "npc_witch", "speech"),
                new DialogueLine("116", "сlotho_merch_3", "npc_witch", "speech"),
                new DialogueLine("118", "сlotho_merch_4", "player", "speech"),
                new DialogueLine("120", "сlotho_merch_5", "npc_witch", "speech"),
                new DialogueLine("122", "сlotho_merch_6", "npc_witch", "speech"),
                new DialogueLine("124", "сlotho_merch_7", "npc_witch", "speech"),
                new DialogueLine("126", "сlotho_merch_8", "player", "speech"),
                new DialogueLine("128", "сlotho_merch_9", "npc_witch", "speech"),
                new DialogueLine("130", "сlotho_merch_10", "npc_witch", "speech"),
                new DialogueLine("132", "сlotho_merch_11", "npc_witch", "speech"),
                new DialogueLine("134", "сlotho_merch_12", "player", "speech"),
            });
            var visible = new DialogueTaskState(task.Npc, task.Id, "Visible");
            var complete = new DialogueTaskState(task.Npc, task.Id, "Complete");
            return new DialogueDefinition(task,
                new DialogueStage("curse.complete", complete, past: new[] { request, witch, ending },
                    hasSummary: false, additionalEvidence: HeardClotho),
                new DialogueStage("curse.complete", complete, past: new[] { request, ending }, hasSummary: false),
                new DialogueStage("curse.active", visible, past: new[] { request, witch },
                    additionalEvidence: HeardClotho, action: AfterClotho),
                new DialogueStage("curse.active", visible, past: new[] { request },
                    additionalEvidence: s => s.HasDialogueTopic(FirstTopic),
                    action: s => new DialogueAction(ModText.Get("dialogue.curse.ask", s.Language),
                        place: ModText.Get("dialogue.curse.place", s.Language), mapCharacter: "npc_witch", directsStep: true)),
                new DialogueStage("curse.active", visible, past: new[] { request }),
                new DialogueStage("catalog.unknown", null, hasSummary: false));
        }

        static bool HeardClotho(IGameSnapshotView s)
        {
            // Both offers are unlocked after the last spoken line (nodes 136 and 140).
            return s.HasDialogueTopic(RepeatTopic) || s.HasDialogueTopic(HandInTopic);
        }

        static DialogueAction AfterClotho(IGameSnapshotView s)
        {
            if (ItemAvailability.Count(s.Inventory, Spice) > 0)
                return s.HasDialogueTopic(HandInTopic) ? new DialogueAction(ModText.Get("dialogue.curse.deliver", s.Language),
                    mapCharacter: "npc_merchant", directsStep: true) : null;
            if (s.Stores.Any(store => ItemAvailability.Count(store.items, Spice) > 0))
                return new DialogueAction(ModText.Get("dialogue.curse.collect", s.Language),
                    link: new HelpLink(HelpLinkKind.Storage, ModText.Get("goals.showBoxes", s.Language), Spice), directsStep: true);
            return new DialogueAction(ModText.Get("dialogue.curse.craft", s.Language),
                link: new HelpLink(HelpLinkKind.Item, ModText.Get("help.recipe", s.Language), Spice, Recipe), directsStep: true);
        }
    }
}
