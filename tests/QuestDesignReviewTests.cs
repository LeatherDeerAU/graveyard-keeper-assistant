using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Persistence;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class QuestDesignReviewTests
{
    static int tests;
    static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    public static int Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "KeeperReviewTests-" + Guid.NewGuid().ToString("N"));
        var session = new AssistantSession(root, null);
        session.BindWorld(true, Path.Combine(root, "saves"), "1", 42);
        IQuestPanelState live = session;
        live.ToggleFavorite("bishop_5_qual");
        live.List.query = "кладбище";
        var source = new GameSnapshot
        {
            gameStarted = true, language = "ru", graveyardQuality = -9,
            availableDialogueTopics = new HashSet<string> { "land" },
            assistantUI = session.State,
            tasks = new List<TaskInfo> { new TaskInfo { id = "bishop_5_qual", npc = "npc_bishop", state = "Visible", text = "Достичь 5 ед. качества на Кладбище." } },
            inventory = new List<ItemAmount> { new ItemAmount { id = "repair_wdn", count = 2 } },
            stores = new List<Store> { new Store { items = new List<ItemAmount> { new ItemAmount { id = "wood", count = 10 } } } }
        };
        var catalog = new List<RecipeDefinition>
        {
            new RecipeDefinition { id = "fence", needs = new List<ItemAmount> { new ItemAmount { id = "wood", count = 2 } } }
        };
        string before = session.Capture();
        var review = DesignReviewState.Capture(source, catalog, live, session.State.activeSaveKey, 125);
        IQuestPanelState left = review, right = review;
        Assert(review.snapshot.assistantUI == null && review.snapshot.inventoryIndex != null, "preview contains observations and an inventory index, no writable session");
        Assert(review.snapshot.graveyardQuality == -9 && review.IsFavorite("bishop_5_qual"), "capture retains real progress and pins");
        source.availableDialogueTopics.Clear();
        Assert(review.snapshot.HasDialogueTopic("land"), "review keeps the topics available when the game frame was captured");
        source.tasks[0].text = "changed";
        source.inventory[0].count = 0;
        source.stores[0].items[0].count = 0;
        catalog[0].needs[0].count = 99;
        Assert(review.snapshot.tasks[0].text != "changed" && review.snapshot.inventory[0].count == 2 && review.snapshot.stores[0].items[0].count == 10, "game collection cannot change the frozen preview");
        Assert(review.recipes[0].needs[0].count == 2, "recipe ingredients are detached");
        review.baselineScroll = 100;
        review.candidateScroll = 200;
        left.ToggleTask("bishop_5_qual");
        Assert(right.ExpandedTask == "bishop_5_qual" && review.baselineScroll == 0 && review.candidateScroll == 0, "opening a task synchronizes selection and starts both cards at the top");
        right.NeedsOpen = true;
        right.ChooseQuestMethod("bishop_5_qual", "fences");
        right.ToggleTaskHistory("bishop_5_qual");
        right.ToggleTaskSpoilers("bishop_5_qual");
        Assert(left.NeedsOpen && left.QuestMethod("bishop_5_qual") == "fences" && left.TaskHistory == left.ExpandedTask && left.TaskSpoilers == left.ExpandedTask, "both renderers see the same folds and route");
        left.ToggleFavorite("bishop_5_qual");
        left.List.query = "preview";
        left.SelectItem("wood", "bishop_5_qual");
        Assert(review.tab == 2 && review.browser.page.item == "wood" && review.hasReturnTask, "quest item opens detached recipe with return context");
        review.BackRecipe(review.snapshot);
        Assert(review.tab == 1 && review.expanded == "bishop_5_qual", "recipe returns to the same quest");
        var stages = new GameSnapshot();
        stages.inventory.Add(new ItemAmount { id = "cup_beer:1", count = 1 });
        stages.inventory.Add(new ItemAmount { id = "sand_river", count = 1 });
        Assert(DesignReviewState.GerryJournalStage(stages) == 0, "items do not prove a conversation");
        stages.tasks.Add(new TaskInfo { id = "dlc_souls_s2", npc = "crafting_skull_3", state = "Visible" });
        stages.inventory.Clear();
        Assert(DesignReviewState.GerryJournalStage(stages) == 1, "Gerry s2 proves the request even without items");
        stages.tasks[0].state = "Complete";
        Assert(DesignReviewState.GerryJournalStage(stages) == 2, "completed hand-in remains observed after consumption");
        left.OpenStock("wood", "bishop_5_qual");
        Assert(right.HasFeedback("tasks") && !right.FeedbackError, "external navigation is a local notice");
        Assert(before == session.Capture(), "preview interactions leave live selection filters pins and settings untouched");
        var json = JObject.FromObject(review);
        Assert(json["NeedsOpen"] == null && json["List"] == null && json["Feedback"] == null, "handoff serializes fields without interface aliases");
        var restored = json.ToObject<DesignReviewState>();
        IQuestPanelState hot = restored;
        Assert(restored.percent == 125 && restored.mode == 2 && hot.NeedsOpen && hot.QuestMethod("bishop_5_qual") == "fences" && hot.List.query == "preview", "hot reload retains preview scale mode and navigation");
        Assert(restored.snapshot.inventory[0].count == 2 && restored.recipes[0].needs[0].count == 2 && !hot.IsFavorite("bishop_5_qual"), "hot reload retains the frozen observations and local pins");
        hot.ToggleTask("bishop_5_qual");
        Assert(hot.ExpandedTask == null && !hot.NeedsOpen && hot.TaskSpoilers == null && restored.baselineScroll == 100 && restored.candidateScroll == 200, "back restores separate list positions and clears card folds");
        Assert(DesignReviewState.FitsSideBySide(1920, 1.25f), "125 percent fits two full width panels at 1920");
        Assert(!DesignReviewState.FitsSideBySide(1920, 1.5f) && !DesignReviewState.FitsSideBySide(1920, 2f), "150 and 200 percent use A/B without narrowing panels");
        Assert(DesignReviewState.FitsSideBySide(3840, 2f), "4K fits two panels at 200 percent");
        CheckNowReview(session);
        CheckItemReview(session);
        CheckRetiredDesignSettings();
        Console.WriteLine(tests + " quest design review assertions passed");
        return 0;
    }
    static void CheckNowReview(AssistantSession session)
    {
        IQuestPanelState live = session;
        live.ToggleFavorite("bishop_5_qual");
        live.ToggleFavorite("player_portal");
        live.ToggleFavorite("bishop_5_qual");
        var snapshot = new GameSnapshot { tasks = new List<TaskInfo>
        {
            new TaskInfo { id = "bishop_5_qual", state = "Visible" },
            new TaskInfo { id = "player_portal", state = "Visible" }
        }};
        var review = DesignReviewState.Capture(snapshot, new RecipeDefinition[0], live, session.State.activeSaveKey, 125);
        review.tab = 0;
        INowPanelState preview = review;
        Assert(preview.FavoriteOrder("player_portal") == 0 && preview.FavoriteOrder("bishop_5_qual") == 1,
            "Now comparison preserves pin order independently of snapshot task order");
        string before = session.Capture();
        preview.OpenTask(snapshot.tasks[0]);
        Assert(review.tab == 1 && review.expanded == "bishop_5_qual" && review.needsOpen,
            "Now task opens its current step in the detached quest panel");
        preview.BrowseTasks();
        Assert(review.tab == 1 && review.expanded == null && review.search.query == "" && !review.onlyFavorites,
            "Now empty action opens an unfiltered detached quest list");
        Assert(before == session.Capture() && review.notice != null, "Now preview links cannot navigate or mutate the live session");
        review.PreviewWeekday(1);
        Assert(review.snapshot.weekday == 1 && snapshot.weekday == 0 && before == session.Capture(),
            "calendar scenario changes only the detached snapshot");
        review.tab = 0;
        var hot = JsonConvert.DeserializeObject<DesignReviewState>(JsonConvert.SerializeObject(review));
        Assert(hot.tab == 0 && hot.FavoriteOrder("player_portal") == 0, "Now review restores its tab and pin order after reload");
        Assert(JsonConvert.DeserializeObject<DesignReviewState>("{}").tab == 1, "old quest review handoffs still target Quests");
    }
    static void CheckRetiredDesignSettings()
    {
        Assert(NoDesignChoice(JObject.FromObject(new KeeperPlanState.Settings())),
            "new profiles have no experimental design choice");
        foreach (string flags in new[] { "{}",
            "{ 'questJournalDesign': false, 'nowGameDesign': false }",
            "{ 'questJournalDesign': true, 'nowGameDesign': true }",
            "{ 'questJournalDesign': false, 'nowGameDesign': true }",
            "{ 'questJournalDesign': true, 'nowGameDesign': false }" })
        {
            var root = Path.Combine(Path.GetTempPath(), "KeeperDesignMigration-" + Guid.NewGuid().ToString("N"));
            try
            {
                var settings = JObject.Parse(flags);
                settings["schemaVersion"] = 1;
                settings["scalePercent"] = 150;
                settings["autoScale"] = false;
                settings["activeTab"] = 1;
                settings["visible"] = false;
                string path = Path.Combine(root, "user-state", "settings.json");
                KeeperPersistence.Write(path, settings.ToString());
                var cold = new AssistantSession(root, null);
                cold.BindWorld(true, Path.Combine(root, "saves"), "1", 42);
                Assert(NoDesignChoice(JObject.FromObject(cold.State.settings)),
                    "cold start discards retired flags: " + flags);
                Assert(cold.ActiveTab == 1 && !cold.Visible && cold.State.settings.scalePercent == 150,
                    "cold start preserves tab visibility and scale: " + flags);
                ((IQuestPanelState)cold).ToggleFavorite("bishop_5_qual");
                var handoff = JObject.Parse(cold.Capture());
                handoff["settings"] = settings;
                handoff["designReview"] = new JObject { { "active", true }, { "mode", 0 } };
                handoff["questDesignReview"] = new JObject { { "active", true } };
                var hot = new AssistantSession(root, handoff.ToString());
                hot.BindWorld(true, Path.Combine(root, "saves"), "1", 42);
                var captured = JObject.Parse(hot.Capture());
                Assert(NoDesignChoice((JObject)captured["settings"]) && captured["designReview"] == null && captured["questDesignReview"] == null,
                    "hot reload drops old design flags and review handoffs: " + flags);
                Assert(hot.ActiveTab == 1 && !hot.Visible && hot.State.settings.scalePercent == 150 &&
                    ((IQuestPanelState)hot).IsFavorite("bishop_5_qual"),
                    "hot reload preserves navigation scale and pins: " + flags);
                hot.State.settingsDirty = true;
                hot.FlushUserState();
                Assert(NoDesignChoice(JObject.Parse(File.ReadAllText(path))),
                    "settings writes do not restore retired flags: " + flags);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
    static void CheckItemReview(AssistantSession session)
    {
        session.SelectItem("wood_fence");
        IRecipesPanelState liveRecipes = session;
        liveRecipes.Browser.page.graph = true;
        liveRecipes.Browser.page.expanded.Add("root/0");
        var material = new ItemAmount { id = "hop:1", count = 2,
            acceptedItems = new List<string> { "hop:1", "hop:2", "hop:1" } };
        liveRecipes.OpenMaterialStock(material);
        var snapshot = new GameSnapshot
        {
            gameStarted = true,
            inventory = new List<ItemAmount> { new ItemAmount { id = "hop:1", count = 1 } },
            stores = new List<Store> { new Store { id = "store", objId = "chest", items = new List<ItemAmount>
            {
                new ItemAmount { id = "hop:2", count = 2 }, new ItemAmount { id = "hop:3", count = 50 },
                new ItemAmount { id = "wood", count = 2 }
            } } }
        };
        string before = session.Capture();
        var review = DesignReviewState.Capture(snapshot, new RecipeDefinition[0], session, session.State.activeSaveKey, 125);
        review.tab = 3;
        IInventoryPanelState stock = review;
        Assert(stock.ExactFilter == "hop:1" && stock.ReturnTab == 2 && stock.List.query == "",
            "review captures the exact material filter separately from text search");
        Assert(stock.AcceptedItems.Count() == 2 && review.snapshot.inventoryIndex.Search("", stock.ExactFilter, x => x, stock.AcceptedItems).Sum(x => x.count) == 3,
            "review inventory includes accepted qualities once and excludes the third quality");
        review.BackFromStock();
        Assert(review.tab == 2 && review.browser.page.graph && review.browser.page.expanded.Contains("root/0"),
            "stock return restores the parent recipe and expanded chain");
        review.OpenRecipe("wood", true);
        review.BackRecipe(review.snapshot);
        Assert(review.browser.page.item == "wood_fence" && review.browser.page.graph && review.browser.history.Count == 0,
            "child recipe return keeps the parent chain in both renderers");
        review.baselineScroll = 31;
        review.candidateScroll = 52;
        review.OpenMaterialStock(material);
        material.acceptedItems.Add("hop:3");
        Assert(stock.AcceptedItems.Count() == 2 && review.tab == 3 && review.baselineScroll == 0 && review.candidateScroll == 0,
            "nested material navigation owns its quality filter and resets both stock scrolls");
        review.SearchStock("wood");
        Assert(stock.ExactFilter == null && stock.AcceptedItems == null && stock.ExpandedItem == null && stock.List.query == "wood",
            "text search replaces the material filter");
        review.SearchStock("");
        Assert(review.snapshot.inventoryIndex.Search(stock.List.query, stock.ExactFilter, x => x, stock.AcceptedItems).Count == 4,
            "show all stock restores the complete observed inventory");
        review.BackFromStock();
        Assert(review.baselineScroll == 31 && review.candidateScroll == 52 && review.browser.page.item == "wood_fence",
            "return after clearing the filter keeps separate recipe scroll positions");
        review.ToggleMarker(review.snapshot.stores[0]);
        review.browser.page.expanded.Add("root/0/0");
        Assert(before == session.Capture(), "recipe stock marker and chain interactions cannot mutate the live session");
        string priorReturnTask = session.State.returnTaskId;
        string priorExpandedTask = session.State.expandedTask;
        session.State.returnTaskId = "review-task";
        session.State.expandedTask = "other-task";
        var originSnapshot = new GameSnapshot { tasks = new List<TaskInfo>
        {
            new TaskInfo { id = "review-task", state = "Visible", text = "Review objective." },
            new TaskInfo { id = "other-task", state = "Visible", text = "Other objective." }
        } };
        var capturedOrigin = DesignReviewState.Capture(originSnapshot, new RecipeDefinition[0], session,
            session.State.activeSaveKey, 125);
        Assert(capturedOrigin.journalReturnTask == "review-task" &&
            ((IInventoryPanelState)capturedOrigin).ReturnTaskTitle(capturedOrigin.snapshot) == "Review objective",
            "review captures the return task even when another card is expanded");
        session.State.returnTaskId = priorReturnTask;
        session.State.expandedTask = priorExpandedTask;
        var questSnapshot = new GameSnapshot { tasks = new List<TaskInfo>
        {
            new TaskInfo { id = "review-task", state = "Visible", text = "Review objective." }
        } };
        var questReturn = new DesignReviewState
        {
            hasReturnTask = true, journalReturnTask = "review-task", stockReturnTab = 1,
            tab = 3, expanded = "review-task"
        };
        IInventoryPanelState questStock = questReturn;
        Assert(questStock.HasReturnTask && questStock.ReturnTaskTitle(questSnapshot) == "Review objective",
            "review stock names the active return task");
        questStock.BackFromStock(questSnapshot);
        Assert(questReturn.tab == 1 && questReturn.expanded == "review-task" && questStock.ReturnTab == -1,
            "review stock returns to the active quest card");
        questReturn.hasReturnTask = false;
        questReturn.journalReturnTask = null;
        questReturn.stockReturnTab = 1;
        questReturn.tab = 3;
        questStock.BackFromStock(questSnapshot);
        Assert(questReturn.tab == 1 && questReturn.expanded == "review-task",
            "review stock without quest context preserves the expanded card");
        questReturn.hasReturnTask = true;
        questReturn.journalReturnTask = "inactive-task";
        questReturn.stockReturnTab = 1;
        questReturn.tab = 3;
        questStock.BackFromStock(questSnapshot);
        Assert(questReturn.tab == 1 && questReturn.expanded == null && questStock.ReturnTab == -1,
            "review stock with an inactive return task falls back to the quest list");
        var hot = JsonConvert.DeserializeObject<DesignReviewState>(JsonConvert.SerializeObject(review));
        Assert(hot.tab == 2 && hot.browser.page.expanded.Contains("root/0/0") && hot.IsMarked(hot.snapshot.stores[0]),
            "hot reload keeps item navigation and the review-only marker");
        var refresh = DesignReviewState.Capture(snapshot, new RecipeDefinition[0], review, review.worldKey, review.percent);
        Assert(refresh.browser.page.expanded.Contains("root/0/0") && !ReferenceEquals(refresh.browser.page, review.browser.page),
            "refresh retains item navigation in a fresh detached copy");
    }
    static bool NoDesignChoice(JObject settings)
    {
        return settings["questJournalDesign"] == null && settings["nowGameDesign"] == null;
    }
}
