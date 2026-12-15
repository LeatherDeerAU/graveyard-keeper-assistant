using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;

public static class QuestCatalogTests
{
    static int checks;

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }

    public static void Main()
    {
        // This process begins with generated data. QuestHelpTests starts
        // with DialogueKnowledge to exercise the other initialization order.
        RuntimeHelpers.RunClassConstructor(typeof(QuestScenarioData).TypeHandle);
        var curse = new TaskInfo { npc = "npc_merchant", id = "merchant_curse", state = "Visible" };
        foreach (var language in new[] { "ru", "en" })
        {
            var world = new GameSnapshot { language = language };
            world.tasks.Add(curse);
            var conversation = QuestDialogueJournal.Describe(curse, world, key => "Game text " + key).Conversations.Single();
            var lines = conversation.Groups.SelectMany(group => group.Lines).ToList();
            var bridge = lines.Single(line => line.Kind == "summary");
            Check(lines.First().TextKey == "@merchant_favore_done" && lines.Last().TextKey == "merchant_favore_done_16" &&
                lines[lines.IndexOf(bridge) - 1].TextKey == "merchant_favore_done_11" &&
                lines[lines.IndexOf(bridge) + 1].TextKey == "merchant_favore_done_13" &&
                bridge.Speaker == null && bridge.Text(language).Contains(language == "ru" ? "Клото" : "Clotho") &&
                !lines.Any(line => line.TextKey.StartsWith("merchant_favore_done_12")),
                "Merchant issue conversation retains its setup without guessing the witch answer in " + language);
        }
        CheckMerchantCurse(curse);
        var definitions = QuestScenarioData.Definitions;
        Check(definitions.Length >= 200 && definitions.All(definition => definition != null) &&
            definitions.GroupBy(definition => new { definition.Task.Id, definition.Task.Npc }).All(group => group.Count() == 1),
            "generated catalog initializes independently and has unique owner/task pairs");
        CheckCharacterFinders(definitions);

        var snapshot = new GameSnapshot { language = "en" };
        var portal = new TaskInfo { id = "player_laser", npc = "player", state = "Visible" };
        snapshot.tasks.Add(portal);
        var stage = DialogueKnowledge.Find(portal).ResolveStage(snapshot);
        var journal = QuestDialogueJournal.Describe(portal, snapshot, key => "Game text " + key);
        Check(stage.Id == "catalog.visible" && journal.CurrentAction == null && journal.MapCharacter == null && journal.Current.Count == 0 &&
            journal.Conversations.Single().Lines.Select(line => line.NodeId).SequenceEqual(new[] { "44", "199", "203", "205", "207" }) &&
            journal.Conversations[0].Groups.Select(group => group.Speaker).SequenceEqual(new[] { "npc_astrologer", "player", "npc_astrologer" }),
            "the portal issue proves the astrologer conversation across journal owners");
        portal.state = "Complete";
        journal = QuestDialogueJournal.Describe(portal, snapshot, key => "Game text " + key);
        Check(journal.Current.Count == 0 && journal.CurrentAction == null && journal.Conversations.Count == 0,
            "the completed portal has no unrelated completion transcript or guessed action");

        const string topic = "@tr_quest_18_dig_accept_rat_1";
        const string title = "Take this rat";
        var rat = new TaskInfo { id = "dlc_stories_rat_for_dig", npc = "npc_dig", state = "Visible" };
        snapshot.tasks.Add(rat);
        Func<string, string> translated = key => key == topic ? title : "Game text " + key;
        Check(QuestDialogueJournal.Describe(rat, snapshot, translated).CurrentAction == null,
            "a statically associated topic is suppressed until the game offers it");
        snapshot.availableDialogueTopics = new HashSet<string>(StringComparer.Ordinal) { topic.TrimStart('@') };
        Check(QuestDialogueJournal.Describe(rat, snapshot, translated).CurrentAction == null,
            "an available topic must match the native key including the at sign");
        snapshot.availableDialogueTopics.Add(topic);
        Check(QuestDialogueJournal.Describe(rat, snapshot, translated).CurrentAction == "Conversation topic: " + title &&
            QuestDialogueJournal.Describe(rat, snapshot, key => key).CurrentAction == null,
            "a verified available topic uses the game translation and hides echoed keys");
        snapshot.language = "ru";
        Check(QuestDialogueJournal.Describe(rat, snapshot, key => "Вот крыса.").CurrentAction == "Тема разговора: Вот крыса.",
            "the available topic is labelled in the current game language");
        rat.state = "Complete";
        Check(QuestDialogueJournal.Describe(rat, snapshot, translated).CurrentAction == null &&
            QuestDialogueJournal.Describe(rat, snapshot, translated).Current.Count == 0,
            "an offered topic never appears as an active instruction after completion");
        var price = QuestScenarioData.Deliveries.Single(candidate => candidate.Matches(rat));
        Check(price.Item.Id == "rat_for_dig" && price.Item.Count == 1 && !price.Matches(new TaskInfo { id = rat.id, npc = "player" }),
            "the additional exact menu price retains its owner");

        var lateFix = new TaskInfo { id = "astrologer_diary", npc = "npc_astrologer", state = "Visible" };
        snapshot.tasks.Add(lateFix);
        journal = QuestDialogueJournal.Describe(lateFix, snapshot, key => "Game text " + key);
        Check(journal == null || journal.Past.Count == 0,
            "a legacy migration setting Visible cannot prove a prior conversation");
        foreach (var definition in definitions)
        {
            var offer = definition.Stages.FirstOrDefault(s => s.TopicKey != null);
            if (offer == null) continue;
            var entry = new TaskInfo { npc = definition.Task.Npc, id = definition.Task.Id, state = "Visible" };
            var world = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { entry },
                availableDialogueTopics = new HashSet<string> { offer.TopicKey } };
            var card = QuestDialogueJournal.Describe(entry, world, translated);
            Check(card.MapCharacter == definition.Task.Npc && card.MapLandmark == null,
                "offered conversation points to its verified actor: " + entry.id);
            entry.state = "Complete";
            Check(QuestDialogueJournal.Describe(entry, world, translated).MapCharacter == null,
                "completed conversation removes its map destination: " + entry.id);
        }
        Console.WriteLine(checks + " quest catalog assertions passed");
    }

    static void CheckMerchantCurse(TaskInfo task)
    {
        const string spice = "taste_booster:alchemy_1_spice";
        var s = new GameSnapshot { language = "ru", availableDialogueTopics = new HashSet<string>() };
        s.tasks.Add(task);
        Func<QuestDialogueJournal> read = () => QuestDialogueJournal.Describe(task, s, key => "Game text " + key);
        s.inventory.Add(new ItemAmount { id = spice, count = 1 });
        Check(read().Conversations.Count == 1 && read().CurrentAction == null, "Possessing spice does not prove a meeting");
        s.availableDialogueTopics.Add("@сlotho_merch");
        Check(read().MapCharacter == "npc_witch" && read().CurrentActionLink == null && read().Conversations.Count == 1,
            "Offer points to the witch without exposing the recipe");
        s.availableDialogueTopics.Clear();
        s.availableDialogueTopics.Add("@сlotho_merch_again");
        Check(read().Conversations.Last().Groups.Sum(g => g.Lines.Count) == 12 && read().CurrentAction == null,
            "Repeat topic proves all twelve spoken lines but not an available hand-in");
        s.availableDialogueTopics.Add("@merchant_on_cure");
        Check(read().MapCharacter == "npc_merchant", "Carried spice and an available offer point to Merchant");
        s.inventory.Clear();
        Check(read().CurrentActionLink.Kind == HelpLinkKind.Item && read().CurrentActionLink.Target == spice &&
            read().CurrentActionLink.Recipe.Contains(":salt:alchemy_2_d_green:"), "The witch's exact recipe is linked");
        s.stores.Add(new Store { items = new List<ItemAmount> { new ItemAmount { id = spice, count = 1 } } });
        Check(read().CurrentActionLink.Kind == HelpLinkKind.Storage, "Stored spice opens storage");
        task.state = "Complete";
        Check(read().Conversations.Count == 3 && read().CurrentAction == null, "Completion preserves history and clears the next step");
        task.state = "Visible";
    }

    static void CheckCharacterFinders(IEnumerable<DialogueDefinition> definitions)
    {
        var service = new QuestGuideService(id => id);
        int people = 0, others = 0;
        foreach (var definition in definitions)
        {
            string owner = definition.Task.Npc;
            bool isPerson = owner != "player" && owner != "npc_royal_box" && owner != "egg_seller";
            if (isPerson) people++; else others++;
            foreach (string state in new[] { "Visible", "Complete" })
            {
                var entry = new TaskInfo { npc = owner, id = definition.Task.Id, state = state, text = "Journal objective" };
                var world = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { entry } };
                var card = service.Describe(entry, world);
                string expected = isPerson ? owner : null;
                if (card.FinderCharacter != expected)
                    throw new Exception("Wrong finder for " + owner + "/" + entry.id + " " + state +
                        ": expected " + expected + ", got " + card.FinderCharacter);
            }
        }
        Check(people > 0 && others > 0, people + " NPC-owned and " + others +
            " other catalog entries selected the expected finder in both visible and completed states");
        var newOwner = new TaskInfo { id = "unlisted_errand", npc = "npc_new_person", state = "Visible", text = "New errand" };
        var snapshot = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { newOwner } };
        Check(service.Describe(newOwner, snapshot).FinderCharacter == newOwner.npc,
            "a newly encountered journal owner supports the finder without a definition for its quest");
        Check(QuestGuideService.FinderCharacter(newOwner, "npc_dig") == "npc_dig",
            "a verified recipient takes precedence over the journal owner");
        Check(QuestGuideService.FinderCharacter(new TaskInfo { id = "no_owner" }, null) == null,
            "an unassigned objective has no invented character");
    }
}
