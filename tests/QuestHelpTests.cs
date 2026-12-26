using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Localization;

public static class QuestHelpTests
{
    static int assertions;
    static void Assert(bool value, string message) { if (!value) throw new Exception(message); assertions++; }
    static ItemAmount Stack(string id, int count = 1) { return new ItemAmount { id = id, count = count }; }
    static RecipeDefinition Recipe(string id, string output, bool unlocked = false)
    {
        return new RecipeDefinition { id = id, unlocked = unlocked, stationPresent = true,
            output = new List<ItemAmount> { Stack(output) } };
    }
    static RecipeIndex Index(params RecipeDefinition[] recipes)
    {
        var index = new RecipeIndex(); index.Refresh(recipes.ToList(), 1); return index;
    }
    static QuestHelp Card(string task, GameSnapshot snapshot, RecipeIndex index, string method = null)
    {
        return new QuestGuideService(id => id, index).Describe(new TaskInfo { id = task, text = "Journal goal", state = "Visible" }, snapshot, method);
    }
    static Store Store(string id, int count = 1)
    {
        return new Store { id = "7", zone = "Church", name = "Chest", items = new List<ItemAmount> { Stack(id, count) } };
    }
    public static int Main(string[] args)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(DialogueKnowledge).TypeHandle);
        CheckGraveyard(); CheckMeat(); CheckDelivery(); CheckJournal(); CheckDialogue(); CheckRoseDialogue();
        CheckVampireDialogue(); CheckCardRoutes(); CheckPortalRoute(); CheckInterviewTitles(); CheckCatalogScenarios();
        CheckAuditedDeliveries(); CheckExpandedCatalog(); CheckSeparateHandIns(); CheckTutorialObjectives();
        CheckReviewedObjectives(); CheckDialogueReading(); CheckAvailability();
        CheckCraftReserveAndErrandTargets();
        CheckLocalizationAndSearch(); CheckHandoff();
        if (args.Length > 0) CheckCatalog(args[0]);
        Console.WriteLine(assertions + " quest help assertions passed");
        return 0;
    }

    static void CheckCraftReserveAndErrandTargets()
    {
        const string apple = "fruit:apple_red_crop";
        const string appleTask = "dlc_refugees_s_ev_d1_5_apples";
        var task = new TaskInfo { npc = "donkey", id = appleTask, state = "Hidden" };
        var snapshot = new GameSnapshot { language = "ru", tasks = new List<TaskInfo> { task } };
        var guide = new QuestGuideService(id => id);
        var recipe = new RecipeDefinition { id = "baked_apple", needs = new List<ItemAmount> { Stack(apple, 5) } };
        string key = QuestGuideService.CardKey(task);
        Assert(!guide.CraftReserveOptions(recipe, snapshot).Any() && guide.ActiveMaterialTargets(key, snapshot).Length == 0,
            "an unopened apple task is neither a reserve suggestion nor a prefilled errand");
        task.state = "Visible";
        var reserve = guide.CraftReserveOptions(recipe, snapshot).Single();
        Assert(reserve.TaskKey == key && reserve.Item == apple && reserve.Ingredient == 0 && reserve.Amount == 5 && !string.IsNullOrEmpty(reserve.Title),
            "visible Donkey task offers an explicit five-red-apple reserve on baked apples");
        var target = guide.ActiveMaterialTargets(key, snapshot).Single();
        Assert(target.id == apple && target.count == 5, "a quest errand copies the full exact hand-in target without guessing a destination");
        recipe.needs[0].id = "golden_apple";
        Assert(!guide.CraftReserveOptions(recipe, snapshot).Any(), "a recipe using a different apple gets no reserve suggestion");
        recipe.needs[0].id = apple;
        task.state = "Complete";
        Assert(!guide.CraftReserveOptions(recipe, snapshot).Any() && guide.ActiveMaterialTargets(key, snapshot).Length == 0,
            "completed quests never suggest collecting or reserving their past requirements");
        task.state = "Visible";
        task.id = "unsupported_donkey_task";
        Assert(!guide.CraftReserveOptions(recipe, snapshot).Any() &&
            guide.ActiveMaterialTargets(QuestGuideService.CardKey(task), snapshot).Length == 0,
            "visible quests without structured material data do not invent requirements");
    }
    static void CheckReviewedObjectives()
    {
        var task = new TaskInfo { id = "merchant_trade", npc = "npc_merchant", state = "Visible", text = "Goal" };
        var snapshot = new GameSnapshot { language = "ru", availableDialogueTopics = new HashSet<string>() };
        Func<QuestHelp> read = () => new QuestGuideService(id => id, Index()).Describe(task, snapshot, null);
        Assert(read().CardAction.Contains("королевских") && read().FinderCharacter == null, "License source when absent");
        snapshot.stores.Add(Store("merchant_traide_license"));
        Assert(read().CardAction.Contains("из запасов"), "Stored license is collected before hand-in");
        snapshot.inventory.Add(Stack("merchant_traide_license"));
        Assert(read().CardAction == null, "Possession alone does not prove a hand-in topic on migrated saves");
        snapshot.availableDialogueTopics.Add("@merchant_traide_license");
        Assert(read().CardAction.Contains("Показать") && read().FinderCharacter == task.npc, "Carried license and available topic");
        task.state = "Complete";
        Assert(read().CardAction == null, "Completed license has no future action");
        task.state = "Visible"; task.npc = "player";
        Assert(read().CardAction == null, "Owner guard");
        task.id = "npc_clotho_task_1"; task.npc = "npc_witch";
        snapshot.availableDialogueTopics.Clear();
        Assert(read().CardAction == null, "Unknown witch menu does not invent a choice");
        snapshot.availableDialogueTopics.UnionWith(new[] { "сlotho_pot", "сlotho_vat" });
        Assert(read().CardAction.Contains("или") && !read().CardAction.Contains("пчел"), "Both initial options, later ingredients hidden");
        snapshot.availableDialogueTopics.Remove("сlotho_pot");
        Assert(read().CardAction.Contains("котёл") && !read().CardAction.Contains("эликсир"), "Only cauldron offered");
        snapshot.availableDialogueTopics.Clear(); snapshot.availableDialogueTopics.Add("сlotho_pot");
        Assert(read().CardAction.Contains("эликсир"), "Only healing potion offered");
        snapshot.availableDialogueTopics.Clear();
        snapshot.availableDialogueTopics.UnionWith(new[] { "@сlotho_bee", "@сlotho_intence" });
        Assert(read().CardAction.Contains("порошок") && read().CardAction.Contains("пчел"), "Both unpaid ingredients required after cauldron");
        snapshot.availableDialogueTopics.Remove("@сlotho_bee");
        Assert(!read().CardAction.Contains("пчел") && read().CardAction.Contains("порошок"), "Only unpaid powder shown");
        snapshot.availableDialogueTopics.Clear(); snapshot.availableDialogueTopics.Add("@сlotho_bee");
        Assert(read().CardAction.Contains("пчел") && !read().CardAction.Contains("порошок"), "Only unpaid bee shown");
        task.state = "Complete";
        Assert(read().CardAction == null, "Finished memory step has no action");
        task.state = "Visible";
        task.id = "inq_get_perm"; task.npc = "npc_inquisitor";
        Assert(read().CardAction == null, "No unlock hint without unlocked topic");
        snapshot.availableDialogueTopics.Add("@grv_broken_2");
        Assert(read().CardAction.Contains("Разблокировать") && read().FinderCharacter == null, "Unlock is at the cemetery");
        task.id = "s_ev_25_teodoro_ask"; task.npc = "npc_marquis_teodoro_jr";
        foreach (var topic in new[] { "@refugees_s26_1", "@refugee_s26_3" })
        {
            snapshot.availableDialogueTopics.Clear();
            snapshot.availableDialogueTopics.Add(topic);
            Assert(read().CardAction.Contains("Теодоро"), "Both native conversation branches name Teodoro");
        }
    }
    static void CheckDialogue()
    {
        var s = new GameSnapshot { language = "ru" };
        Assert(QuestDialogueJournal.Describe("unmapped-test-quest", s) == null, "Unknown chains do not inherit Gerry history");
        var j = QuestDialogueJournal.Describe(QuestKnowledge.Gerry, s);
        Assert(j.StageId == "gerry.unknown" && j.Past.Count == 0, "Missing facts are unknown, not proof of an initial stage");
        var main = new TaskInfo { npc = "player", id = QuestKnowledge.Gerry, state = "Visible" };
        s.tasks.Add(main);
        j = QuestDialogueJournal.Describe(main, s, key => s.language + " " + key);
        Assert(j.StageId == "gerry.beforeTalk" && j.Past.Count == 0 && j.Current.Count == 0,
            "Initial stage has no reconstructed conversations and no future dialogue");
        Assert(GerryDialogueData.Intro.Length == 16 && GerryDialogueData.Wash.Length == 16,
            "Both original conversations are available in the static catalog");
        s.inventory.AddRange(new[] { Stack("cup_beer:1"), Stack("sand_river"), Stack("souls_zone_key") });
        Assert(QuestDialogueJournal.Describe(main, s, key => s.language + " " + key).Past.Count == 0, "Items cannot manufacture a conversation");
        var follow = new TaskInfo { npc = "other_npc", id = QuestKnowledge.GerryFollowUp, state = "Visible" };
        s.tasks.Add(follow);
        Assert(QuestDialogueJournal.Describe(main, s, key => s.language + " " + key).Past.Count == 0, "Task owner is part of the evidence");
        follow.npc = "crafting_skull_3";
        j = QuestDialogueJournal.Describe(main, s, key => s.language + " " + key);
        Assert(j.StageId == "gerry.materials" && j.Past.Count == 1 && j.Past[0].Lines.Count == 16,
            "s2 visible proves intro answer and all fifteen preceding lines");
        Assert(j.Past[0].Lines[0].Kind == "answer" && j.Past[0].Lines[1].Kind == "thought",
            "Chosen response and player thought retain their original roles");
        Assert(j.Past[0].Lines[1].Text("ru") == "ru souls_s_s2_1", "Gerry resolves the thought from the active game locale");
        Assert(j.Current.Count == 0 && !j.Past.SelectMany(b => b.Lines).Any(l => l.TextKey == "souls_s_s2_1_1"),
            "Future wash dialogue is not in history at s2 visible");
        Assert(j.Conversations.Count == 1 && j.Conversations[0].Id == "gerry.intro",
            "The presentation exposes only the intro before the wash option is chosen");
        var guides = new QuestGuideService(id => id, Index());
        Assert(guides.IsBrowsable(main, s) && !guides.IsBrowsable(follow, s), "One browsable card represents the chain");
        follow.state = "Complete";
        j = QuestDialogueJournal.Describe(main, s, key => s.language + " " + key);
        Assert(j.StageId == "gerry.handInStarted" && j.Past.Count == 2 && j.Past[1].Lines.Count == 1,
            "s2 complete proves only the wash answer, not any later speech");
        Assert(j.Current.Count == 1 && j.Current[0].Lines.Count == 15 &&
            !j.Past.SelectMany(b => b.Lines).Any(l => l.NodeId == "1215"), "Post-completion speech stays current");
        Assert(j.Conversations.Count == 2 && j.Conversations[1].Id == "gerry.wash" &&
            j.Conversations[1].Lines.SequenceEqual(j.Past[1].Lines.Concat(j.Current[0].Lines)),
            "Gerry's selected wash presents one ordered transcript separate from the intro");
        Assert(j.Conversations.All(conversation => conversation.Groups[0].Kind == "answer"),
            "Gerry's substantive choices remain visible");
        main.state = "Complete";
        s.inventory.Clear();
        j = QuestDialogueJournal.Describe(main, s, key => s.language + " " + key);
        Assert(j.StageId == "gerry.finished" && j.Current.Count == 0 && j.Past.Sum(b => b.Lines.Count) == 32,
            "s1 complete proves both conversations once");
        Assert(j.CurrentAction == null && j.ItemFact == null && !j.Summary.Contains("получен"), "Completion does not assert pickup or activate another quest");
        Assert(guides.IsBrowsable(main, s) && !guides.IsActive(main, s), "Finished history stays accessible without an active objective");
        var card = guides.Describe(main, s);
        Assert(card.Dialogue != null && card.JournalItems.Count == 0, "Finished card exposes history without material counters");
        Assert(!card.ShowPreparation && card.CardAction == null && card.JournalAction == null &&
            !string.IsNullOrEmpty(card.Description),
            "Completed Gerry keeps his history without an action from Euric");
        var delivery = new TaskInfo { npc = "npc_euric", id = "dlc_souls_s2_1", state = "Visible" };
        Assert(QuestDialogueJournal.Describe(delivery, s).CurrentAction == null,
            "The key hint stays hidden until Euric has a journal entry");
        s.tasks.Add(delivery);
        var keyCard = guides.Describe(delivery, s);
        Assert(keyCard.CardAction == ModText.Get("dialogue.findKey", "ru") && keyCard.Dialogue.ItemFact.EndsWith("0") &&
            keyCard.MapCharacter == null, "Searching for the key does not direct the player to the eventual recipient");
        var emptyStorage = Store("souls_zone_key", 0);
        var keyStorage = Store("souls_zone_key"); keyStorage.name = "Key chest";
        s.stores.Add(emptyStorage); s.stores.Add(keyStorage);
        j = QuestDialogueJournal.Describe(delivery, s);
        Assert(j.CurrentAction == ModText.Get("dialogue.collectKey", "ru") && j.CurrentActionLink != null && j.MapCharacter == null,
            "Known stored key replaces the search near Gerry with collection");
        Assert(j.CurrentActionLink.Kind == HelpLinkKind.Storage && j.CurrentActionLink.Target == "souls_zone_key" &&
            j.CurrentActionLink.Label.Contains("Key chest"), "Key storage link opens item stocks and names the actual chest");
        s.language = "en";
        Assert(QuestDialogueJournal.Describe(delivery, s).CurrentAction == "Collect the key from storage.",
            "Stored key action is localized");
        s.language = "ru";
        s.inventory.Add(Stack("souls_zone_key"));
        j = QuestDialogueJournal.Describe(delivery, s);
        Assert(j.CurrentAction.Contains("Отнести") && j.ItemFact.EndsWith("1") && j.CurrentActionLink == null &&
            j.MapCharacter == delivery.npc && j.MapLandmark == null, "Carrying the key makes Euric the map destination");
        delivery.state = "Complete";
        s.inventory.Clear();
        j = QuestDialogueJournal.Describe(delivery, s);
        Assert(j.CurrentAction == null && j.ItemFact == null && j.CurrentActionLink == null && j.MapCharacter == null,
            "Later hand-in suppresses storage collection even when a key remains stored");
        // Old save/rollback: history is a pure projection, no remembered occurrences.
        var fresh = new GameSnapshot { language = "en" };
        fresh.tasks.Add(new TaskInfo { npc = "player", id = main.id, state = "Visible" });
        Assert(QuestDialogueJournal.Describe(main.id, fresh).Past.Count == 0, "A new snapshot cannot inherit old history");
        var duplicate = new TaskInfo { npc = "player", id = main.id, state = "Complete", text = "Original goal" };
        fresh.tasks.Add(duplicate);
        fresh.tasks.Add(new TaskInfo { npc = "player", id = main.id, state = "Complete" });
        fresh.tasks.Add(new TaskInfo { npc = "crafting_skull_3", id = QuestKnowledge.GerryFollowUp, state = "Complete" });
        for (int order = 0; order < 2; order++)
        {
            var entries = guides.JournalTasks(fresh).ToList();
            Assert(entries.Count == 1 && entries[0].id == main.id && entries[0].state == "Complete" &&
                guides.IsComplete(entries[0], fresh), "Visible and complete records produce one completed row, order " + order);
            Assert(guides.CardTask(main.id, fresh) == entries[0], "List and detail use the same canonical record, order " + order);
            var detail = new QuestGuideService(id => id, Index()).Describe(entries[0], fresh);
            Assert(detail.Completed && detail.Dialogue.StageId == "gerry.finished",
                "Canonical completed row opens completed history, order " + order);
            fresh.tasks.Reverse();
        }
        Assert(fresh.tasks.Count == 4, "Canonical selection never rewrites snapshot tasks");
        var visible = fresh.tasks.First(t => t.state == "Visible");
        Assert(guides.IsComplete(visible, fresh) && !guides.IsActive(visible, fresh),
            "Completion label uses the same aggregate predicate as task visibility");
    }
    static void CheckRoseDialogue()
    {
        const string id = "s_ev_6_rose_vampire";
        var rose = new TaskInfo { id = id, npc = "npc_shepherds_wife", state = "Visible" };
        var other = new TaskInfo { id = id, npc = "other_npc", state = "Visible" };
        var unrelatedCompletion = new TaskInfo { id = id, npc = other.npc, state = "Complete" };
        var snapshot = new GameSnapshot { language = "ru" };
        var guide = new QuestGuideService(n => n, Index(), dialogueText: key => "<" + key + ">");

        Assert(QuestDialogueJournal.Supports(id), "Rose is registered");
        Assert(QuestDialogueJournal.Describe(id, snapshot).StageId == "rose.unknown", "Missing Rose state does not prove a selection");
        snapshot.tasks.AddRange(new[] { unrelatedCompletion, rose });
        var wrongCard = guide.Describe(other, snapshot);
        var visibleCard = guide.Describe(rose, snapshot);
        Assert(wrongCard.Dialogue == null && wrongCard.Completed && visibleCard.Dialogue != null && !visibleCard.Completed,
            "Same ID and requested state cannot leak completion or history across NPCs or cache entries");
        Assert(guide.JournalTasks(snapshot).Single() == rose && guide.CardTask(id, snapshot) == rose,
            "Rose remains accessible when another owner completes a task with the same ID");
        Assert(visibleCard.Dialogue.StageId == "rose.beforeTalk" && visibleCard.Dialogue.Past.Count == 0 &&
            visibleCard.Dialogue.Current.Count == 0 && visibleCard.Dialogue.Conversations.Count == 0 &&
            visibleCard.CardAction == null && visibleCard.JournalAction == ModText.Get("guide.s_ev_6_rose_vampire.4", "ru"),
            "Visible Rose task shows where to go without disclosing a future conversation");
        Assert(!visibleCard.ShowRoute,
            "An interview already expressed in the goal and location needs no repeated route");
        Assert(visibleCard.Goal == "Расспросить Розу о вампире" &&
            ModText.Get("quests.findAt", "ru", visibleCard.Dialogue.Place) == "Где найти: молочная ферма севернее таверны «Дохлая Кляча»" &&
            visibleCard.Description == null && !visibleCard.ShowPreparation && !visibleCard.ShowRoute,
            "Rose's opening goal and location replace repeated description, preparation and route sections");
        var english = new GameSnapshot { language = "en" };
        english.tasks.Add(rose);
        var englishCard = guide.Describe(rose, english);
        Assert(englishCard.Dialogue.Goal == "Ask Rose about the vampire" &&
            ModText.Get("quests.findAt", "en", englishCard.Dialogue.Place) == "Where to find: the dairy farm north of the Dead Horse Tavern",
            "Rose's opening goal and location are localized in English");

        var old = new GameSnapshot { language = "en" };
        var complete = new TaskInfo { id = id, npc = rose.npc, state = "Complete" };
        old.tasks.AddRange(new[] { unrelatedCompletion, rose, complete });
        var entry = guide.JournalTasks(old).Single();
        Assert(entry == complete && guide.CardTask(id, old) == entry && !guide.IsActive(rose, old),
            "A saved Rose completion wins over stale visible records and remains browsable");
        var completedCard = guide.Describe(entry, old);
        Assert(!completedCard.ShowRoute, "Rose's English route also includes its location once");
        var journal = completedCard.Dialogue;
        Assert(completedCard.Completed && completedCard.Message == ModText.Get("help.complete", "en") &&
            journal.CurrentAction == null && journal.StageId == "rose.selected" &&
            completedCard.Description == null && !completedCard.ShowPreparation && completedCard.CardAction == null,
            "Rose's completed status has no duplicate description or empty preparation section");
        var answer = journal.Past.Single().Lines.Single();
        Assert(answer.Kind == "answer" && answer.IsMenuTopic &&
            answer.Text("en") == "<@refugees_s7_3>",
            "The answer is the only historical line proven by Rose's completion writer");
        var lines = journal.Current.Single().Lines;
        var bloodType = lines.Single(l => l.NodeId == "142");
        var spit = lines.Single(l => l.NodeId == "136");
        Assert(bloodType.DisplayText("en") == "<color=#E09455>refugees_s7_3_12</color>" &&
            spit.DisplayText("en") == "<color=#E09455>refugees_s7_3_9</color>",
            "Resolved game text retains the speech-bubble highlight");
        Assert(lines.Count == 13 && lines.Last().Text("en") == "<refugees_s7_3_13>" &&
            lines.Any(l => l.Speaker == rose.npc) && lines.Any(l => l.Speaker == "player"),
            "The full transcript is separate from history and preserves localized text and speakers");
        var conversation = journal.Conversations.Single();
        Assert(conversation.Title == "Conversation with Rosa about the vampire" &&
            conversation.IncludesScript && conversation.Lines.SequenceEqual(new[] { answer }.Concat(lines)),
            "Rose's menu topic and speech remain in the recorded transcript in their original order");
        Assert(conversation.Groups.First().Kind == "speech" &&
            conversation.Groups.SelectMany(group => group.Lines).SequenceEqual(lines),
            "Rose's disclosure starts with actual speech and omits only the menu topic");
        Assert(DialogueKnowledge.SpeakerName(rose.npc, "ru", n => n) == "Роза" &&
            DialogueKnowledge.SpeakerName(rose.npc, "en", n => n) == "Rosa",
            "Rose's dialogue speaker uses the original game localization");
    }
    static TaskInfo Task(string npc, string id, string state, string goal = null)
    { return new TaskInfo { npc = npc, id = id, state = state, text = goal }; }
    static string FixtureDialogue(string key) { return "Game line " + key; }
    static void CheckCardRoutes()
    {
        var guides = new QuestGuideService(id => id, dialogueText: FixtureDialogue);
        foreach (var language in new[] { "ru", "en" })
        {
            var gerry = Task("player", QuestKnowledge.Gerry, "Visible");
            var rose = Task("npc_shepherds_wife", "s_ev_6_rose_vampire", "Visible");
            var farmer = Task("npc_farmers son", "s_ev_6_fs_vampire", "Visible");
            var chain = Task("npc_mrs chain", "s_ev_6_chain_vampire", "Visible");
            var horadric = Task("npc_tavern owner", "s_ev_5_find_the_vampire", "Visible");
            var snapshot = new GameSnapshot { language = language,
                tasks = new List<TaskInfo> { gerry, rose, farmer, chain, horadric } };
            foreach (var task in new[] { gerry, rose, farmer })
            {
                var card = guides.Describe(task, snapshot);
                Assert(card.Goal != null && card.Place != null && card.Description == null && card.CardAction == null &&
                    card.JournalAction != null && !card.ShowRoute,
                    "The current conversation goal and location need no duplicate description: " + task.id + " " + language);
            }
            Assert(guides.Describe(gerry, snapshot).MapLandmark == "map container/morgue_group" &&
                guides.Describe(gerry, snapshot).MapCharacter == "crafting_skull_3" &&
                guides.Describe(rose, snapshot).MapCharacter == rose.npc &&
                guides.Describe(rose, snapshot).MapLandmark == null,
                "The map distinguishes a known meeting place from an observed interview target");
            var chainCard = guides.Describe(chain, snapshot);
            string tavern = language == "ru" ? "таверна «Дохлая Кляча»" : "the Dead Horse Tavern";
            Assert(!chainCard.ShowRoute && chainCard.Place == tavern,
                "Chain has the same interview card as Rose and the farmer's son: " + language);
            var investigation = guides.Describe(horadric, snapshot);
            Assert(investigation.CardAction != null && !investigation.ShowRoute,
                "Horadric keeps the confirmed leads: " + language);
            var handIn = Task(horadric.npc, "s_ev_13_lie", "Visible");
            var handInSnapshot = new GameSnapshot { language = language, tasks = new List<TaskInfo> { horadric, handIn } };
            Assert(guides.Describe(horadric, snapshot).MapCharacter == null &&
                guides.Describe(horadric, handInSnapshot).Place == tavern &&
                guides.Describe(horadric, handInSnapshot).MapCharacter == handIn.npc,
                "Horadric's hand-in names the native tavern in " + language);

            var fallback = guides.Describe(Task(null, gerry.id, "Visible"), new GameSnapshot { language = language });
            Assert(fallback.Dialogue == null && fallback.Description == ModText.Get("quests.gerryBefore", language),
                "A legacy task without a native conversation header retains the fallback description: " + language);
            var followUp = Task("crafting_skull_3", QuestKnowledge.GerryFollowUp, "Visible");
            var advanced = new GameSnapshot { language = language, tasks = new List<TaskInfo> { gerry, followUp } };
            var materialCard = guides.Describe(gerry, advanced);
            Assert(materialCard.Description == ModText.Get("dialogue.gerry.materials", language) &&
                materialCard.ShowPreparation && materialCard.ShowRoute &&
                guides.Export(gerry, advanced).source == materialCard.Source,
                "Gerry's later facts and export attribution remain while the in-game route needs no Wiki link: " + language);
            gerry.state = "Complete";
            var completed = guides.Describe(gerry, advanced);
            Assert(completed.Description == ModText.Get("dialogue.gerry.finished", language) &&
                completed.CardAction == null && completed.JournalAction == null && completed.MapCharacter == null,
                "Gerry preserves his completion summary and history without an active action: " + language);
            rose.state = "Complete";
            Assert(guides.Describe(rose, snapshot).Dialogue.Conversations.Count > 0,
                "Finished Rose exposes the game transcript: " + language);

            foreach (string id in guides.Guides.Keys)
            {
                if (id == QuestKnowledge.Gerry || id == QuestKnowledge.GerryFollowUp) continue;
                foreach (string state in new[] { "Visible", "Complete" })
                {
                    var task = Task("npc_merchant", id, state);
                    var card = guides.Describe(task, new GameSnapshot { language = language, tasks = new List<TaskInfo> { task } });
                    Assert(!card.ShowRoute, "A reference entry alone cannot create a step history: " + id + " " + state);
                }
            }
        }
    }
    static void CheckPortalRoute()
    {
        var service = new QuestGuideService(id => id);
        var task = Task("player", "player_laser", "Visible", "Create the soul laser");
        var overall = Task("player", "player_portal", "Visible");
        string[] emitter = { "mirror_of_pride", "fork_salty", "eternal_burning_coil" };
        string[] barrel = { "sextant", "endless_book", "necklace" };
        foreach (string language in new[] { "ru", "en" })
        {
            Func<PortalParts?, GameSnapshot> snapshot = parts => new GameSnapshot { language = language,
                installedPortalParts = parts, tasks = new List<TaskInfo> { task, overall } };
            foreach (var state in new[] { PortalParts.None, PortalParts.Emitter, PortalParts.Barrel, PortalParts.Both })
            {
                var s = snapshot(state);
                var card = service.Describe(task, s);
                int installed = ((state & PortalParts.Emitter) != 0 ? 1 : 0) + ((state & PortalParts.Barrel) != 0 ? 1 : 0);
                Assert(card.IndependentRouteSteps && card.RouteSteps.Count == installed &&
                    card.RouteSteps.All(row => row.Mark == "✓") && card.MaterialSets.Count == 2 - installed && !card.Completed &&
                    (installed == 2 ? card.MaterialsSummary == null :
                        card.MaterialsSummary == ModText.Get("portal.relicCount", language, installed * 3)),
                    "Only installed parts enter history; outstanding kits belong to the current step: " + state);
                string action = state == PortalParts.Both ? "built" : state == PortalParts.Emitter ? "collectBarrel"
                    : state == PortalParts.Barrel ? "collectEmitter" : "collect";
                Assert(card.JournalAction == service.Describe(overall, s).JournalAction &&
                    card.JournalAction == ModText.Get("portal." + action, language),
                    "Both known journal objectives reflect the same pedestal: " + state);
            }
            foreach (var part in new[] { emitter, barrel })
            {
                var s = snapshot(PortalParts.None);
                s.inventory.AddRange(part.Take(2).Select(id => Stack(id)));
                s.stores.Add(Store(part.Last()));
                var card = service.Describe(task, s);
                bool isEmitter = part == emitter;
                int branch = isEmitter ? 0 : 1;
                Assert(card.JournalAction == ModText.Get(isEmitter ? "portal.fetchEmitter" : "portal.fetchBarrel", language)
                    && card.MaterialSets[branch].CanAct && card.MaterialSets[branch].Title.Contains("3/3")
                    && !card.MaterialSets[1 - branch].CanAct,
                    "The missing carried relic must be collected from its chest");
                s = snapshot(PortalParts.None);
                s.inventory.AddRange(part.Select(id => Stack(id)));
                card = service.Describe(task, s);
                Assert(card.JournalAction == ModText.Get(isEmitter ? "portal.buildEmitter" : "portal.buildBarrel", language)
                    && card.MaterialSets[branch].CanAct && !card.MaterialSets[1 - branch].CanAct,
                    "Either part can be assembled first, without marking the other set complete");
            }
            var bothReady = snapshot(PortalParts.None);
            bothReady.inventory.AddRange(emitter.Concat(barrel).Select(id => Stack(id)));
            Assert(service.Describe(task, bothReady).JournalAction == ModText.Get("portal.buildBoth", language),
                "Both carried kits give one assembly action");
            Assert(service.Describe(task, snapshot(null)).JournalAction == ModText.Get("portal.inspect", language),
                "An unavailable pedestal does not imply missing installed parts");
            Assert(!service.Describe(Task("other", task.id, "Visible"), snapshot(PortalParts.Both)).ShowRoute,
                "Another owner's objective cannot inherit player pedestal progress");
            var finished = service.Describe(Task("player", task.id, "Complete"), snapshot(null));
            Assert(finished.Completed && finished.JournalAction == null && finished.RouteSteps.All(row => row.Mark == "✓"),
                "Journal completion survives spent items and an unavailable pedestal");
        }
    }
    static void CheckInterviewTitles()
    {
        var guides = new QuestGuideService(id => id);
        foreach (string language in new[] { "ru", "en" })
        {
            bool ru = language == "ru";
            string femaleObjective = ru ? "Расспросить её о вампире" : "Question her about the vampire";
            string maleObjective = ru ? "Расспросить его о вампире" : "Question him about the vampire";
            var interviews = new[] {
                new { Npc = "npc_shepherds_wife", Id = "s_ev_6_rose_vampire", Name = ru ? "Роза" : "Rosa",
                    Native = femaleObjective, Title = ru ? "Расспросить Розу о вампире" : "Ask Rose about the vampire" },
                new { Npc = "npc_mrs chain", Id = "s_ev_6_chain_vampire", Name = ru ? "госпожа Чейн" : "Ms. Chain",
                    Native = femaleObjective, Title = ru ? "Расспросить госпожу Чейн о вампире" : "Ask Ms. Chain about the vampire" },
                new { Npc = "npc_farmers son", Id = "s_ev_6_fs_vampire", Name = ru ? "Сын фермера" : "Farmer's son",
                    Native = maleObjective, Title = ru ? "Расспросить сына фермера о вампире" : "Ask the farmer's son about the vampire" }
            };
            foreach (var interview in interviews)
            {
                foreach (string state in new[] { "Visible", "Complete" })
                {
                    var task = Task(interview.Npc, interview.Id, state, interview.Native);
                    var snapshot = new GameSnapshot { language = language, tasks = new List<TaskInfo> { task } };
                    var card = guides.Describe(task, snapshot);
                    Assert(card.Completed == (state == "Complete") && card.Goal == interview.Title &&
                        guides.CurrentTaskTitle(task, snapshot) == interview.Title,
                        "An interview has the same specific objective in the card and list: " + interview.Id + " " + state + " " + language);
                    Assert(guides.MatchesSearch(task, snapshot, interview.Name, interview.Title.ToUpperInvariant()) &&
                        guides.MatchesSearch(task, snapshot, interview.Name, interview.Native) &&
                        guides.MatchesSearch(task, snapshot, interview.Name, interview.Name),
                        "Both titles and the character's name remain searchable: " + interview.Id + " " + language);
                    var exported = guides.Export(task, snapshot);
                    Assert(exported.title == interview.Native && exported.gameText == interview.Native,
                        "The official exported objective still matches the game text: " + interview.Id + " " + language);
                }
                var otherOwner = Task("npc_unrelated", interview.Id, "Complete", interview.Native);
                Assert(guides.CurrentTaskTitle(otherOwner, new GameSnapshot { language = language }) == interview.Native,
                    "A different owner cannot borrow the named interview title: " + interview.Id);
            }
            string nativeGerry = ru ? "Взять ключ у Герри." : "Get the key from Gerry.";
            var activeGerry = Task("player", QuestKnowledge.Gerry, "Visible", nativeGerry);
            var activeSnapshot = new GameSnapshot { language = language, tasks = new List<TaskInfo> { activeGerry } };
            string shown = guides.CurrentTaskTitle(activeGerry, activeSnapshot);
            Assert(shown == ModText.Get("dialogue.gerry.goal", language) && shown == guides.Describe(activeGerry, activeSnapshot).Goal &&
                guides.MatchesSearch(activeGerry, activeSnapshot, null, shown) && guides.MatchesSearch(activeGerry, activeSnapshot, null, nativeGerry),
                "Gerry's list and card share the revealed objective and both titles remain searchable: " + language);
            var gerry = Task("player", QuestKnowledge.Gerry, "Complete", nativeGerry);
            var investigation = Task("npc_tavern owner", "s_ev_5_find_the_vampire", "Complete",
                ru ? "Найти вампира" : "Find the vampire");
            var portal = Task("player", "player_portal", "Complete", ru ? "Активировать портал" : "Activate the portal");
            var otherQuests = new GameSnapshot { language = language, tasks = new List<TaskInfo> { gerry, investigation, portal } };
            foreach (var task in otherQuests.tasks)
                Assert(guides.Describe(task, otherQuests).Goal == task.text &&
                    guides.CurrentTaskTitle(task, otherQuests) == task.text,
                    "A completed quest outside the three interviews uses its native objective: " + task.id + " " + language);
        }
    }
    static void CheckVampireDialogue()
    {
        const string chain = "npc_mrs chain", farmer = "npc_farmers son", horadric = "npc_tavern owner";
        var a = Task(chain, "s_ev_6_chain_vampire", "Visible");
        var b = Task(farmer, "s_ev_6_fs_vampire", "Visible");
        var c = Task(horadric, "s_ev_5_find_the_vampire", "Visible", "Найти вампира");
        var apology = Task(horadric, "s_ev_7_1_say_sorry", "Visible");
        var s = new GameSnapshot { language = "ru", tasks = new List<TaskInfo> { a, b, c } };
        var service = new QuestGuideService(id => id);
        Assert(service.Describe(a, s).Goal.Contains("Чейн") && service.Describe(b, s).Place.Contains("пшеничная"),
            "The first two exact interview objectives include their game character and location");
        Assert(QuestDialogueJournal.Describe(a, s).Conversations.Count == 0 &&
            QuestDialogueJournal.Describe(b, s).Conversations.Count == 0 &&
            service.Describe(c, s).CardAction.Contains("Чейн"),
            "Visible interviews expose an objective but leave unselected speech hidden");
        a.state = b.state = "Complete";
        var chainScript = QuestDialogueJournal.Describe(a, s, FixtureDialogue);
        Assert(chainScript.Past.Single().Lines.Single().NodeId == "455" &&
            chainScript.Current.Single().Lines.Count == 3 && chainScript.Conversations.Single().IncludesScript,
            "Chain's completion proves selection before any of the three subsequent lines");
        s.tasks.Add(Task("wrong_npc", apology.id, "Visible"));
        Assert(QuestDialogueJournal.Describe(a, s, FixtureDialogue).Current.Count == 1, "A foreign apology marker does not prove Chain's lines");
        s.tasks.Add(apology);
        var chainHistory = QuestDialogueJournal.Describe(a, s, FixtureDialogue);
        Assert(chainHistory.Past.Sum(block => block.Lines.Count) == 4 &&
            !chainHistory.Conversations.Single().IncludesScript,
            "Horadric's own apology issue step proves Chain's preceding speech");
        var farmerScript = QuestDialogueJournal.Describe(b, s, FixtureDialogue);
        Assert(farmerScript.Current.Single().Lines.Count == 12 && farmerScript.Current[0].Lines.Last().NodeId == "198" &&
            farmerScript.Current[0].Lines.Any(line => line.Speaker == farmer),
            "The farmer's son uses his own graph and retains his scenario distinction");
        apology.state = "Complete";
        Assert(QuestDialogueJournal.Describe(c, s).Conversations.Count == 0 &&
            QuestDialogueJournal.Describe(apology, s, FixtureDialogue).Current.Single().Lines.Count == 7,
            "Horadric's apology and vampire-report branches belong to different tasks");
        var handIn = Task(horadric, "s_ev_13_lie", "Visible");
        var handInSnapshot = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { c, handIn } };
        Assert(service.Describe(c, handInSnapshot).CardAction == "Give Alaric's sun cream to Horadric.",
            "The hand-in action waits until the exact native hand-in objective is visible");
        c.state = "Complete";
        var report = QuestDialogueJournal.Describe(c, handInSnapshot, FixtureDialogue);
        Assert(report.Current.Single().Lines.Count == 14 && report.Current[0].Lines.First().NodeId == "787" &&
            report.Current[0].Lines.All(line => line.TextKey.StartsWith("refugees_s15_3_")),
            "The investigation finale starts at its own graph writer");
        handIn.state = "Complete";
        report = QuestDialogueJournal.Describe(c, handInSnapshot, FixtureDialogue);
        Assert(report.Current.Count == 0 && report.Past.Sum(block => block.Lines.Count) == 15 &&
            !report.Conversations.Single().IncludesScript, "The downstream hand-in marker proves the 14 report lines");
    }
    static void CheckCatalogScenarios()
    {
        Assert(QuestScenarioData.Definitions.Length >= 100, "The strict graph verifier covers the wider catalog");
        var actor = Task("npc_actor", "actor_song", "Visible", "Get Vagner the infusion");
        var other = Task("other_npc", actor.id, "Complete", "Foreign objective");
        var hidden = Task("npc_actor", "unreleased", "Unknown", "Hidden objective");
        var unknown = Task("npc_gypsy", "unmapped_quest", "Complete", "A game journal objective");
        var s = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { actor, other, hidden, unknown } };
        const string english = "Ok. I'll try to make this infusion for you.";
        const string russian = "Не вопрос. Я приготовлю такую настойку для тебя.";
        var service = new QuestGuideService(id => id, dialogueText:
            key => key == "actor_song_9" ? (s.language == "ru" ? russian : english) : FixtureDialogue(key));
        var card = service.Describe(actor, s);
        Assert(card.Goal == actor.text && !card.Completed && card.ShowPreparation && !card.ShowRoute &&
            card.Dialogue.Past.Single().Lines.Last().NodeId == "348" &&
            card.Dialogue.Past[0].Lines.Last().DisplayText("en") == english &&
            card.Dialogue.Current.Count == 0, "Visible actor quest proves only the issue conversation");
        s.language = "ru";
        Assert(service.Describe(actor, s).Dialogue.Past[0].Lines.Last().DisplayText("ru") == russian,
            "Reopening the issue conversation uses the newly selected game language");
        Assert(QuestDialogueJournal.Describe(actor, s).Conversations.Count == 0 &&
            QuestDialogueJournal.Describe(actor, s, key => " " + key + " ").Conversations.Count == 0 &&
            QuestDialogueJournal.Describe(actor, s, key => key == "actor_song_9" ? "" : FixtureDialogue(key)).Conversations.Count == 0,
            "Missing, echoed and partial translations suppress the unresolved dialogue block");
        Assert(service.CardTask(QuestGuideService.CardKey(actor), s) == actor &&
            service.CardTask(QuestGuideService.CardKey(other), s) == other && service.JournalTasks(s).Count() == 3,
            "Completed unknown tasks stay accessible and exact owner keys keep distinct cards");
        Assert(service.Describe(other, s).Dialogue == null && service.CardTask(hidden.id, s) == null &&
            service.Describe(unknown, s).Goal == unknown.text,
            "Foreign, hidden and unmapped records do not inherit a transcript");
        actor.state = "Complete";
        var complete = QuestDialogueJournal.Describe(actor, s, FixtureDialogue);
        Assert(complete.Past.Single().Lines.Single().TextKey == "@actor_inspiration" &&
            complete.Current.Count == 0 && complete.Conversations.Count == 0,
            "An old completion proves the selection and does not reveal later script");
        Assert(QuestDialogueJournal.Describe(actor, new GameSnapshot(), FixtureDialogue).Conversations.Count == 0,
            "Loading another save cannot inherit the catalog dialogue");
    }
    static void CheckAuditedDeliveries()
    {
        var service = new QuestGuideService(id => id);
        Assert(QuestScenarioData.Deliveries.Length >= 16 && QuestScenarioData.Deliveries.Any(d => d.Item.Id == "rat_for_dig"),
            "Audited menu prices include the Rat for Dig hand-in");
        foreach (var entry in QuestScenarioData.Definitions)
        {
            var task = Task(entry.Task.Npc, entry.Task.Id, "Visible");
            var delivery = QuestScenarioData.Deliveries.SingleOrDefault(candidate => candidate.Matches(task));
            if (delivery == null) continue;
            var item = delivery.Item;
            var other = Task("another_npc", task.id, "Complete");
            var snapshot = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { task, other } };
            var card = service.Describe(task, snapshot);
            var requirement = service.GoalRequirements(task, snapshot).Single();
            Assert(card.JournalItems.Single().Id == item.Id && !card.MaterialsReady &&
                requirement.id == item.Id && requirement.count == item.Count && !card.Completed,
                "Card and tracking share the audited active requirement: " + task.id);
            var ready = new GameSnapshot { language = "ru", tasks = snapshot.tasks,
                inventory = new List<ItemAmount> { Stack(item.Id, item.Count) } };
            card = service.Describe(task, ready);
            Assert(card.MaterialsReady && !card.Completed && card.JournalItems[0].State == ItemState.Owned,
                "Ready inventory never claims hand-in: " + task.id);
            var hidden = Task(task.npc, task.id, "Unknown");
            var foreign = Task(other.npc, task.id, "Visible", "Another character's objective");
            Assert(!service.Describe(hidden, ready).ShowPreparation && !service.Describe(foreign, snapshot).ShowPreparation,
                "Hidden stages and other owners have no audited preparation: " + task.id);
            task.state = "Complete";
            Assert(!service.Describe(task, ready).ShowPreparation && service.GoalRequirements(task, ready).Count == 0,
                "Hand-in removes preparation from the completed card and tracking: " + task.id);
        }
        var fish = Task("npc_gypsy", "gypsy_fish", "Visible");
        var fishStock = new GameSnapshot { inventory = new List<ItemAmount> {
            Stack("fillet_fish:fillet_fish_red", 4), Stack("fillet_fish:fillet_fish_red:2", 3) } };
        Assert(!service.Describe(fish, fishStock).MaterialsReady && service.GoalRequirements(fish, fishStock)[0].count == 4,
            "The Baron requires four exact silver red-fish fillets.");
    }
    static void CheckExpandedCatalog()
    {
        var service = new QuestGuideService(id => id, dialogueText: FixtureDialogue);
        var logger = Task("npc_wood_cutter", "logger_axe", "Visible", "Bring the axe");
        var tent = Task("npc_marquis_teodoro_jr", "dlc_refugees_city_1_1_tent", "Visible", "Build the tent");
        var letter = Task("npc_royal_box", "dlc_souls_s12_2", "Visible", "Wait for a letter");
        var tavern = Task("npc_tavern owner", "dlc_souls_s35", "Visible", "Talk about the incident");
        var clay = Task("tavern_skull", "dlc_stories_hinge", "Visible", "Find the hinge");
        var dagger = Task("npc_engineer", "dlc_stories_cory_dagger", "Visible", "Talk to Cory");
        var report = Task("npc_marquis_teodoro_jr", "s_ev_44_teodoro", "Visible", "Speak to Teodoro");
        var queen = Task("crafting_skull_3", "s_ev_20_about_queen", "Visible", "Ask about the Queen");
        var tasks = new List<TaskInfo> { logger, tent, letter, tavern, clay, dagger, report, queen };
        foreach (var task in tasks)
        {
            var before = QuestDialogueJournal.Describe(task, new GameSnapshot(), FixtureDialogue);
            Assert(before.StageId == "catalog.unknown" && before.Conversations.Count == 0 &&
                before.CurrentAction == null, "Catalog evidence starts with the exact staged task: " + task.id);
        }
        var visible = new GameSnapshot { language = "en", tasks = tasks, availableDialogueTopics =
            new HashSet<string> { "@logger_recipe_1", "@refugees_s21", "@souls_s_s36_ask" } };
        var loggerCard = service.Describe(logger, visible);
        Assert(loggerCard.Dialogue.Conversations.Single().Lines.First().TextKey == "logger_intro_1" &&
            loggerCard.CardAction.Contains("@logger_recipe_1") && loggerCard.JournalItems.Single().Id == "axe_1" &&
            !loggerCard.ShowRoute, "Visible item choice separates topic, preparation and issue history");
        var markedTopic = QuestDialogueJournal.Describe(logger, visible,
            key => key == "@logger_recipe_1" ? "About the <axe>..." : FixtureDialogue(key));
        Assert(markedTopic.CurrentAction.Contains("the axe") && !markedTopic.CurrentAction.Contains("<") &&
            markedTopic.DisplayAction.Contains("<color=#E09455>axe</color>"),
            "Topic emphasis uses readable copper in the card and plain words in the HUD");
        var tentCard = service.Describe(tent, visible);
        Assert(tentCard.Goal == tent.text && !tentCard.ShowPreparation && !tentCard.ShowRoute &&
            tentCard.Dialogue.Conversations.Single().Lines.Last().Speaker == tent.npc,
            "The camp issue history resolves the actor from its attached graph");
        var hinge = service.Describe(clay, visible);
        Assert(hinge.Dialogue.Conversations.Single().Lines.Any(line => line.Speaker == "tavern_skull") &&
            !hinge.ShowPreparation && hinge.CardAction == null,
            "A scripted pickup keeps only the proven issue history");
        var cory = service.Describe(dagger, visible).Dialogue.Conversations.Single();
        Assert(cory.Lines.Last().Speaker == "npc_wood_cutter",
            "An issuer in another graph keeps its own voice");
        Assert(service.Describe(letter, visible).Dialogue.Conversations.Single().Groups.Single().Kind == "answer",
            "A stand-alone menu choice renders as a player answer");
        var horadric = service.Describe(tavern, visible);
        Assert(horadric.CardAction.Contains("@souls_s_s36_ask") && !horadric.ShowPreparation &&
            horadric.Dialogue.Conversations.Single().Lines.All(line => !line.TextKey.StartsWith("souls_s_s36_")),
            "The unlocked hand-in topic can appear before its transcript");
        Assert(service.Describe(queen, visible).Dialogue.Conversations.Count == 0 &&
            service.Describe(queen, visible).CardAction == null &&
            service.Describe(report, visible).Dialogue.Conversations.Count == 0 &&
            service.Describe(report, visible).CardAction == null,
            "A completion-only excerpt and a locked topic stay hidden while the task is visible");
        foreach (var task in tasks) task.state = "Complete";
        var completed = new GameSnapshot { language = "ru", tasks = tasks, availableDialogueTopics = visible.availableDialogueTopics };
        var done = service.Describe(logger, completed);
        Assert(done.Completed && done.CardAction == null && !done.ShowPreparation &&
            done.Dialogue.Conversations.Single().Groups.Single().Lines.Single().TextKey == "@logger_recipe_1",
            "A completed delivery remembers the chosen menu entry and removes the active action and materials");
        Assert(service.Describe(tent, completed).Dialogue.Conversations.Count == 0 &&
            service.Describe(clay, completed).Dialogue.Conversations.Count == 0 &&
            service.Describe(report, completed).Dialogue.Conversations.Count == 1 &&
            service.Describe(queen, completed).Dialogue.Conversations.Single().Lines.Single().TextKey == "@refugees_s21",
            "The completed card only opens its own proven history");
        var completedTalk = service.Describe(tavern, completed).Dialogue;
        Assert(completedTalk.CurrentAction == null && completedTalk.Current.Count == 0 &&
            completedTalk.Past.Single().Lines.Last().TextKey == "souls_s_s36_9",
            "Only finished lines from before the completion writer enter history");
    }

    static void CheckSeparateHandIns()
    {
        const string bucket = "@give_blod_bucket", nails = "@give_blod_nails";
        var task = Task("npc_cultist", "snake_blood", "Visible", "Bring the bucket and nails");
        var service = new QuestGuideService(id => id, dialogueText: FixtureDialogue);
        foreach (var topics in new[] { new string[0], new[] { bucket, nails }, new[] { nails }, new[] { bucket } })
        {
            var s = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { task },
                availableDialogueTopics = new HashSet<string>(topics) };
            string[] expected = topics.Select(topic => topic == bucket ? "pail_blood" : "nails_bloody").ToArray();
            var card = service.Describe(task, s);
            var goals = service.GoalRequirements(task, s);
            Assert(card.FinderCharacter == task.npc && card.MapCharacter == null,
                "Snake can be looked up while gathering even when the journal has no hand-in destination");
            Assert(card.ShowPreparation == (topics.Length > 0) && card.JournalItems.Select(item => item.Id).SequenceEqual(expected) &&
                card.JournalItems.All(item => item.Detail == null && item.Page.Recipe == null &&
                    item.CompactCount == (item.Id == "pail_blood" ? "0 / 1" : "0 / 5")) &&
                goals.Select(item => item.id).SequenceEqual(expected) &&
                goals.All(item => item.count == (item.id == "pail_blood" ? 1 : 5)) &&
                card.Dialogue == null && card.CardAction == null && !card.ShowRoute,
                "Only outstanding, unlocked item choices enter the card and tracking");
        }
        var ready = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { task },
            availableDialogueTopics = new HashSet<string> { nails }, inventory = new List<ItemAmount> { Stack("nails_bloody", 5) } };
        Assert(service.Describe(task, ready).MapCharacter == task.npc && service.Describe(task, ready).FinderCharacter == task.npc &&
            service.Describe(task, new GameSnapshot { language = "en", tasks = ready.tasks,
                availableDialogueTopics = ready.availableDialogueTopics }).MapCharacter == null,
            "A remaining hand-in points to its recipient only when the outstanding items are carried");
        task.state = "Complete";
        var completed = new GameSnapshot { language = "ru", tasks = new List<TaskInfo> { task },
            availableDialogueTopics = new HashSet<string> { bucket, nails } };
        Assert(service.Describe(task, completed).FinderCharacter == task.npc && service.Describe(task, completed).MapCharacter == null,
            "The completed Snake card keeps its owner lookup without reviving the hand-in");
        Assert(service.Describe(task, completed).Completed && !service.Describe(task, completed).ShowPreparation &&
            service.GoalRequirements(task, completed).Count == 0 && service.Describe(task, completed).CardAction == null,
            "A completed multipart hand-in never keeps a stale outstanding item");
    }
    static void CheckTutorialObjectives()
    {
        string[] ids = { "start", "get_out_from_house", "dig_graved_skull", "go_to_talk_with_donkey_first_time",
            "go_to_mortuary_after_skull", "go_to_graveyard_and_talk_with_skull", "take_tools_from_grave_chest",
            "goto_tavern", "goto_tavern_2", "player_repairs_sword" };
        foreach (var id in ids)
        {
            string russian = QuestGuideService.SystemObjective(id, "ru", key => key);
            string english = QuestGuideService.SystemObjective(id, "en", key => key);
            Assert(!string.IsNullOrWhiteSpace(russian) && !string.IsNullOrWhiteSpace(english) && russian != english,
                "A visible tutorial task has a Russian and English fallback: " + id);
        }
        Assert(QuestGuideService.SystemObjective("get_out_from_house", "en", key => "Native objective") == "Native objective" &&
            QuestGuideService.SystemObjective("get_out_from_house_tech", "ru", key => key) == null,
            "Tutorial cards prefer available native text and omit unidentified internal tasks");
        var service = new QuestGuideService(id => id);
        foreach (var tag in new[] { "donkey", "talking_skull", "grave_chest", "morgue", "Tavern_1", "graved_skull", "grinder_bs" })
        {
            var task = Task("player", "tutorial", "Visible", "Tutorial objective");
            task.targetCharacter = QuestGuideService.SystemTargetCharacter(tag, "");
            var snapshot = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { task } };
            string expected = tag == "donkey" || tag == "talking_skull" ? tag : null;
            Assert(service.Describe(task, snapshot).FinderCharacter == expected,
                "Only a native character target adds a finder to a player-owned tutorial: " + tag);
        }
        Assert(QuestGuideService.SystemTargetCharacter(null, "npc_dig") == "npc_dig" &&
            QuestGuideService.SystemTargetCharacter(null, "npc_royal_box") == null, "Respect explicit actor object IDs too");
    }
    static void CheckDialogueReading()
    {
        var lines = new[] {
            new DialogueLine("1", "a", "player", "answer", "a", "a"),
            new DialogueLine("2", "b", "player", "answer", "b", "b"),
            new DialogueLine("3", "c", "player", "thought", "c", "c"),
            new DialogueLine("4", "d", "player", "speech", "d", "d"),
            new DialogueLine("5", "e", "crafting_skull_3", "speech", "e", "e"),
            new DialogueLine("6", "f", "crafting_skull_3", "speech", "f", "f"),
            new DialogueLine("7", "g", "player", "speech", "g", "g") };
        var groups = DialogueGroup.Build(lines);
        Assert(groups.Count == 6 && groups[4].Lines.Count == 2, "Only consecutive speech of the same role is grouped");
        Assert(groups.SelectMany(g => g.Lines).SequenceEqual(lines), "Grouping preserves exact original lines and order");
        Assert(DialogueGroup.Build(new DialogueLine[0]).Count == 0, "Empty dialogue has no invented role group");
        var reading = new DialogueReadingState();
        Assert(reading.Toggle("first", 800, 150, 150, 0, 0) == 800 && reading.OpenKey == "first", "Opening preserves the header position");
        Assert(reading.Toggle("second", 800, 400, 400, 150, 500) == 300 && reading.OpenKey == "second",
            "Opening the next dialogue closes the previous and compensates removed content above");
        Assert(reading.Toggle("second", 1000, -500, 100, -500, 700) == 400 && reading.OpenKey == null,
            "Sticky collapse brings the real header to the clicked sticky position");
        Assert(reading.Padding == 700, "Temporary trailing space prevents bottom clamping after collapse");
        reading.TrimPadding(80);
        Assert(reading.Padding == 80, "Only necessary trailing space remains");
        reading.ReleasePadding();
        Assert(reading.Padding == 0, "Manual scrolling releases anchor padding");
        reading.Toggle("first", 100, 150, 150, 0, 0);
        Assert(reading.Toggle("earlier", 100, 120, 120, 250, 500) == 100 && reading.OpenKey == "earlier",
            "Collapsing content below the clicked header does not shift its anchor");
        reading.Reset();
        Assert(reading.OpenKey == null && reading.Padding == 0, "Changing cards resets transient reading state");
        Assert(DialogueReadingState.StickyVisible(-40, 0, 600, 20, 400), "Sticky appears only while the dialogue intersects the viewport");
        Assert(!DialogueReadingState.StickyVisible(30, 60, 600, 20, 400), "Normal visible header needs no sticky duplicate");
        Assert(!DialogueReadingState.StickyVisible(-40, -10, 20, 20, 400), "Sticky disappears when the dialogue scrolls out");
    }
    static void CheckGraveyard()
    {
        var fence = Recipe("grave_bot_wd_1", "grave_bot_wd_1");
        fence.technologyId = "simple_gravestones"; fence.technology = "Простые надгробия";
        fence.stations.Add("workbench"); fence.needs.Add(Stack("wood"));
        var removal = Recipe("rem_grave_bot_wd_1", "grave_bot_wd_1", true);
        var upgraded = Recipe("grave_bot_wd_1_2", "grave_bot_wd_1", true); upgraded.stationPresent = false;
        var index = Index(fence, removal);
        var s = new GameSnapshot { language = "ru", graveyardQuality = -9 };
        var card = Card(QuestKnowledge.Graveyard, s, index);
        Assert(card.Progress == "Качество кладбища: -9 / 5" && !card.GoalReached, "Negative rating remains visible");
        Assert(card.Items.Single().State == ItemState.Technology && card.Items[0].Page.Recipe == fence.id, "Fence manufacturing excludes removal despite removal being unlocked");
        Assert(card.Items[0].Action.Kind == HelpLinkKind.Technology && card.Items[0].Action.Target == fence.technologyId, "Blocked fence exposes separate technology and recipe destinations");
        Assert(card.Items[0].Page.Label == "Рецепт ›" && card.Items[0].Title == "grave_bot_wd_1", "Recipe link does not repeat the item title");
        foreach (float rating in new[] { 5f, 6.5f })
        {
            s.graveyardQuality = rating; s.inventory.Add(Stack("repair_wdn"));
            card = Card(QuestKnowledge.Graveyard, s, index);
            Assert(card.GoalReached && !card.Completed && card.Items.Count == 0 && card.Choices.Count == 0, "Reached rating stops repair advice without inventing quest completion " + rating);
        }
        s.graveyardQuality = null; s.inventory.Clear();
        Assert(Card(QuestKnowledge.Graveyard, s, index).Progress == null, "Unknown rating is not zero");
        s.graveyardQuality = 0;
        Assert(Card(QuestKnowledge.Graveyard, s, index).Progress.Contains(": 0 /"), "Actual zero remains visible");
        var chest = Store("repair_stn", 3); s.stores.Add(chest);
        card = Card(QuestKnowledge.Graveyard, s, index);
        Assert(card.Items.Single().Id == "repair_stn" && card.Items[0].Action.Kind == HelpLinkKind.Storage, "Observed kits offer the real storage");
        Assert(card.Items[0].Action.Label.Contains("Church → Chest") && !card.Summary.Contains("инструменты"), "Collection does not invent unobserved tools");
        Assert(card.Choices.Single().Id == "fences", "Fences remain an alternative while kits exist");
        Assert(Card(QuestKnowledge.Graveyard, s, index, "fences").Items.Single().Id == "grave_bot_wd_1", "Explicit method changes only the chosen route");
        s.inventory.Add(Stack("repair_wdn"));
        card = Card(QuestKnowledge.Graveyard, s, index);
        Assert(card.Items.Single(i => i.Id == "repair_wdn").State == ItemState.Owned, "Owned kit can be used without assuming a damaged grave exists");
        s.inventory.Clear(); chest.items.Clear();
        fence.unlocked = true; fence.stationPresent = false;
        Assert(Card(QuestKnowledge.Graveyard, s, index).Items[0].State == ItemState.Station, "Unlocked technology does not promise crafting without a station");
        fence.stationPresent = true;
        Assert(Card(QuestKnowledge.Graveyard, s, index).Items[0].State == ItemState.Materials, "Fence checks materials after station");
        s.inventory.Add(Stack("wood"));
        Assert(Card(QuestKnowledge.Graveyard, s, index).Items[0].State == ItemState.Ready, "Fence becomes craftable with observed ingredients");
        s.inventory.Add(Stack("grave_bot_wd_1"));
        Assert(Card(QuestKnowledge.Graveyard, s, index).Items[0].State == ItemState.Owned, "Owned fence precedes further crafting");
        s.inventory.Clear(); chest.items.Add(Stack("grave_bot_wd_1"));
        Assert(Card(QuestKnowledge.Graveyard, s, index).Items[0].State == ItemState.Stored, "Stored fence precedes crafting");
        chest.items.Clear(); fence.unlocked = false;
        index = Index(fence, removal, upgraded);
        Assert(Card(QuestKnowledge.Graveyard, s, index).Items[0].Page.Recipe == upgraded.id, "Unlocked upgraded manufacturing recipe is selected");
    }
    static void CheckMeat()
    {
        var oldRecipe = Recipe("stamped_meat", "packet_meat");
        oldRecipe.needs.AddRange(new[] { Stack("flesh"), Stack("paper_clean"), Stack("stamp") });
        oldRecipe.output.Add(Stack("stamp"));
        var newRecipe = Recipe("stamped_meat_new", "packet_meat");
        newRecipe.needs.AddRange(new[] { Stack("flesh"), Stack("paper_clean") });
        var index = Index(oldRecipe, newRecipe);
        var s = new GameSnapshot { language = "ru" };
        Assert(Card(QuestKnowledge.Meat, s, Index()).Items[0].Id == "packet_meat", "Missing catalog does not invent a stamp prerequisite");
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].Id == "stamp", "Known locked recipes use the authored access requirement");
        Assert(ItemAvailability.Check(s, index, "stamp").Recipe == null, "Returned stamp is a catalyst, not an acquisition recipe");
        s.stores.Add(Store("stamp"));
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].State == ItemState.Stored, "Stored access item uses shared storage rule");
        s.inventory.Add(Stack("stamp"));
        Assert(Card(QuestKnowledge.Meat, s, index).Message == ModText.Get("meat.talk", "ru"), "Owning a stamp suggests conversation, not completed access");
        newRecipe.unlocked = true;
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].Id == "packet_meat", "Unlocked recipe takes precedence over access item");
        s.inventory.Clear(); s.inventory.AddRange(new[] { Stack("flesh"), Stack("paper_clean") });
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].State == ItemState.Ready, "No-stamp recipe works without stamp");
        newRecipe.needs[0].uncertain = true;
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].State == ItemState.Materials, "Uncertain ingredient never promises readiness");
        newRecipe.needs[0].uncertain = false; newRecipe.stationPresent = false;
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].State == ItemState.Station, "Meat uses shared station check");
        oldRecipe.unlocked = true; s.inventory.Add(Stack("stamp"));
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].Page.Recipe == oldRecipe.id, "Usable alternate method is preferred");
        s.stores.Add(Store("packet_meat"));
        Assert(Card(QuestKnowledge.Meat, s, index).Items[0].State == ItemState.Stored, "Stored package precedes crafting");
        s.inventory.Add(Stack("packet_meat"));
        Assert(Card(QuestKnowledge.Meat, s, index).Message == ModText.Get("meat.sell", "ru"), "Owned package suggests sale");
        var ownedService = new QuestGuideService(id => id, index);
        var meatTask = new TaskInfo { id = QuestKnowledge.Meat, state = "Visible" };
        Assert(ownedService.Export(meatTask, s).assessment.materialsReady, "Export recognizes prepared package through the same model");
        var stampOnly = new GameSnapshot { language = "ru", inventory = new List<ItemAmount> { Stack("stamp") } };
        Assert(!ownedService.Export(meatTask, stampOnly).assessment.materialsReady, "Access item alone is not prepared meat");
    }
    static void CheckDelivery()
    {
        var s = new GameSnapshot { language = "ru" }; var index = Index();
        Assert(Card(QuestKnowledge.Gerry, s, index).Items.Single().Id == "cup_beer:1", "Gerry starts with required beer quality");
        s.inventory.Add(Stack("cup_beer:3"));
        Assert(Card(QuestKnowledge.Gerry, s, index).Items[0].Id == "cup_beer:1", "Gold beer cannot satisfy bronze beer request");
        s.stores.Add(Store("cup_beer:1"));
        Assert(Card(QuestKnowledge.Gerry, s, index).Items[0].State == ItemState.Stored, "Gerry uses same storage rule");
        s.inventory.Add(Stack("cup_beer:1"));
        Assert(Card(QuestKnowledge.Gerry, s, index).Items.Single().Id == "sand_river", "Prepared beer reveals next preparation item");
        s.inventory.Add(Stack("sand_river"));
        var card = Card(QuestKnowledge.Gerry, s, index);
        Assert(card.Items.Count == 2 && !card.Completed && card.Message == ModText.Get("help.gerryReady", "ru"), "Both items prepared does not prove hand-in");
        s.tasks.Add(new TaskInfo { id = QuestKnowledge.Gerry, npc = "player", state = "Complete" });
        card = Card(QuestKnowledge.Gerry, s, index);
        Assert(card.Completed && card.Items.Count == 0, "Actual journal completion suppresses preparation");
    }
    static void CheckJournal()
    {
        var index = Index();
        var before = new GameSnapshot { language = "ru" };
        before.inventory.AddRange(new[] { Stack("cup_beer:1"), Stack("sand_river") });
        var gerry = new TaskInfo { npc = "player", id = QuestKnowledge.Gerry, state = "Visible" };
        before.tasks.Add(gerry);
        var card = new QuestGuideService(id => id, index).Describe(gerry, before);
        Assert(card.JournalAction == ModText.Get("quests.gerryTalk", "ru") && card.JournalItems.Count == 0,
            "Possessing both materials does not skip the first conversation");
        Assert(card.CardAction == null && card.Goal == "Поговорить с Герри о ключе" &&
            ModText.Get("quests.findAt", "ru", card.Dialogue.Place) == "Где найти: морг" &&
            !card.ShowPreparation && !card.ShowRoute,
            "Gerry's opening goal and location replace the redundant preparation and route sections");
        var after = new GameSnapshot { language = "ru" };
        after.tasks.Add(gerry);
        after.tasks.Add(new TaskInfo { id = "dlc_souls_s2", npc = "crafting_skull_3", state = "Visible" });
        card = new QuestGuideService(id => id, index).Describe(gerry, after);
        Assert(card.JournalAction == ModText.Get("quests.gerryPrepare", "ru") &&
            card.JournalItems.Count == 2 && card.PreparationCount == "0 / 2" && card.ShowPreparation &&
            card.RouteSteps.Single().Text == ModText.Get("quests.gerryTalk", "ru"),
            "After conversation, both materials appear with a shared count");
        Assert(card.JournalItems[0].CompactCount == "0 / 1" && card.JournalItems[0].Detail.Contains("бронзовое"),
            "Beer row shows the required quality and compact count");
        Assert(card.JournalItems[0].Page.Recipe == null,
            "journal beer link leaves crafting method selection to the recipe browser");
        Assert(ItemKnowledge.Description("cup_beer:1", "ru").Contains("Хорадрика")
            && !ItemKnowledge.Description("cup_beer:1", "ru").Contains("Герри"),
            "beer recipe hint only describes where to buy the item");
        Assert(Card("dlc_souls_s2", after, index).JournalItems.Count == 2,
            "Gerry's follow-up objective uses the same journal preparation");
        after.inventory.AddRange(new[] { Stack("cup_beer:1"), Stack("sand_river") });
        card = new QuestGuideService(id => id, index).Describe(gerry, after);
        Assert(card.JournalAction == ModText.Get("quests.gerryReturn", "ru") && card.JournalItems.Count == 0,
            "Prepared materials advance the journal action without claiming hand-in");
        after.tasks.Single(t => t.id == QuestKnowledge.GerryFollowUp).state = "Complete";
        after.inventory.Clear();
        card = new QuestGuideService(id => id, index).Describe(gerry, after);
        Assert(card.RouteSteps.Count == 2 && card.RouteSteps.All(row => row.Mark == "✓") &&
            card.Dialogue.StageId == "gerry.handInStarted", "Starting the hand-in reveals only the completed steps");
        gerry.state = "Complete";
        card = new QuestGuideService(id => id, index).Describe(gerry, after);
        Assert(card.RouteSteps.Count == 3 && card.RouteSteps.All(row => row.Mark == "✓") && card.CardAction == null,
            "The completed journal entry retains the full observed history");
    }
    static void CheckAvailability()
    {
        var r = Recipe("batch", "result", true); r.output[0].count = 2;
        r.needs.Add(Stack("wood", 3)); r.needs.Add(Stack("tool")); r.output.Add(Stack("tool"));
        var index = Index(r); var s = new GameSnapshot();
        s.inventory.AddRange(new[] { Stack("wood", 3), Stack("tool") });
        Assert(ItemAvailability.Check(s, index, "result", 3).State == ItemState.Materials, "Required quantity counts multiple batches");
        s.inventory[0].count = 6;
        Assert(ItemAvailability.Check(s, index, "result", 3).State == ItemState.Ready, "Reusable catalyst is needed once across batches");
        s.inventory.Add(new ItemAmount { id = "result", count = 99, uncertain = true });
        Assert(ItemAvailability.Check(s, index, "result").State != ItemState.Owned, "Uncertain holdings do not prove ownership");
        s.stores.Add(Store("result")); s.stores[0].items[0].uncertain = true;
        Assert(ItemAvailability.Check(s, index, "result").State != ItemState.Stored, "Uncertain storage does not suggest collection");
        r.needs[0].acceptedItems = new List<string> { "wood", "alternate" };
        Assert(ItemAvailability.Check(s, index, "result").State == ItemState.Materials, "Unresolved alternative ingredients stay conservative");
    }
    static void CheckLocalizationAndSearch()
    {
        var recipe = Recipe("wood_item", "product", true); recipe.needs.Add(Stack("ingredient_only"));
        var index = Index(recipe);
        Assert(index.Search("ingredient_only", id => id).Count == 1, "Ingredient-only items are searchable");
        Assert(index.Search("stamp", id => id).Any(i => i.id == "stamp"), "Knowledge-only items are searchable");
        foreach (var language in new[] { "ru", "en", "de", "ru-RU" })
        {
            foreach (string item in ItemKnowledge.Items) Assert(!string.IsNullOrWhiteSpace(ItemKnowledge.Description(item, language)), "Item knowledge translated " + item + " " + language);
            var guides = GuideKnowledge.Create(language);
            Assert(guides.Count == 22 && guides.Values.All(g => g.steps.Length > 0), "All reference routes retained " + language);
            foreach (var guide in guides.Values)
                foreach (var text in new[] { guide.title, guide.next, guide.location, guide.deliver }.Concat(guide.steps).Concat(guide.conditions).Concat(guide.notes).Concat(guide.variants).Where(t => t != null))
                    Assert(ModText.IsRussian(language) || !Regex.IsMatch(text, "[А-Яа-яЁё]"), "No Russian leaks into English reference " + guide.id);
            Assert(CalendarKnowledge.Visitor(1) == "npc_bishop" && CalendarKnowledge.Location(1, language).Length > 0, "Calendar uses stable NPC IDs " + language);
        }
        Assert(ModText.Get("help.recipe", "de") == ModText.Get("help.recipe", "en"), "Unsupported language falls back to English");
        Assert(KeeperText.Journal("5(wskull), (d2)", "en") == "5 quality, Wrath day", "Journal sprite replacements follow language");
        Assert(KeeperText.NPCName("player", id => id, "en") == "General quests", "General quest group is localized");
        var snapshot = new GameSnapshot { language = "ru", graveyardQuality = 5 };
        var service = new QuestGuideService(id => id, index);
        var task = new TaskInfo { id = QuestKnowledge.Graveyard, state = "Visible", text = "Journal goal" };
        var help = service.Describe(task, snapshot);
        Assert(object.ReferenceEquals(help, service.Describe(task, snapshot)), "Completed snapshot caches presentation across GUI events");
        Assert(service.Export(task, snapshot).next == help.Summary, "Export and UI share the same evaluated advice");
        var assessment = service.Export(task, snapshot).assessment;
        Assert(assessment.readiness == "Цель достигнута" && !assessment.completed && !assessment.materialsReady,
            "Exported metric readiness matches the reached goal without claiming journal completion");
        Assert(service.CurrentTaskTitle(task, snapshot) == task.text, "Objective stays the game's journal title");
        snapshot = new GameSnapshot { language = "en", graveyardQuality = 5 };
        Assert(service.Describe(task, snapshot).Message.StartsWith("The required quality"), "Fresh locale/snapshot invalidates help cache");
    }
    static void CheckHandoff()
    {
        var legacy = KeeperPlanState.Decode("{\"schemaVersion\":1,\"preferFences\":true}");
        Assert(legacy.questMethods[QuestKnowledge.Graveyard] == "fences" && !legacy.preferFences, "Old route handoff migrates once");
        var copied = new ExportCopy().Capture(legacy);
        copied.questMethods[QuestKnowledge.Graveyard] = "repair";
        Assert(legacy.questMethods[QuestKnowledge.Graveyard] == "fences", "Export detaches generic route selections");
        KeeperPlanState.ClearTransient(legacy);
        Assert(legacy.questMethods.Count == 0, "Switching worlds clears method preferences");
    }
    static void CheckCatalog(string path)
    {
        var recipes = JsonConvert.DeserializeObject<List<RecipeDefinition>>(File.ReadAllText(path));
        var index = Index(recipes.ToArray());
        foreach (var definition in QuestKnowledge.All)
            foreach (var method in definition.Methods)
                foreach (var item in method.Items)
                {
                    foreach (string id in item.Recipes)
                        Assert(index.Exact(item.Id).Any(r => r.id == id), "Authored recipe exists in installed catalog " + id);
                    Assert(ModText.Contains(method.TitleKey) && (item.UseKey == null || ModText.Contains(item.UseKey)), "Authored text keys resolve " + item.Id);
                }
    }
}
