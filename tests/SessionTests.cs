using KeeperAssistantMod.Core;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Features.Recipes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

public static class SessionTests
{
    static string saveFolder, slot;
    static int seed;
    static void Bind(AssistantSession session, bool started)
    {
        session.BindWorld(started, saveFolder, slot, seed);
    }
    static int tests;
    static void Assert(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    static KeeperPlanner.Goal Goal(string item, int n = 1)
    {
        return new KeeperPlanner.Goal { item = item, quantity = n };
    }
    static AssistantSession Create(string root, string payload = null)
    {
        return new AssistantSession(root, payload);
    }
    // Populate retained documents as fixtures, without keeping unreachable production commands alive.
    static bool SeedGoals(AssistantSession assistant, IEnumerable<KeeperPlanner.Goal> requested, string context)
    {
        string message;
        if (!KeeperPlanState.Add(assistant.Document, requested, out message))
            return false;
        assistant.Commit();
        return true;
    }
    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "KeeperSessionTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var quick = Create(Path.Combine(root, "inspect"));
        quick.InspectItem("wine:2", null, AssistantSession.InspectSection(null, true, true, true));
        Assert(quick.Visible && quick.State.browser.page.item == "wine:2" &&
            quick.State.browser.page.section == KeeperRecipes.Page.Section.Sale, "inspect preserves exact sale quality");
        Assert(AssistantSession.InspectSection(null, false, true, true) == KeeperRecipes.Page.Section.Uses &&
            AssistantSession.InspectSection(null, false, false, true) == KeeperRecipes.Page.Section.Craft,
            "no buyers prefers uses then production");
        quick.InspectItem("rare", null, AssistantSession.InspectSection(null, false, false, false));
        Assert(quick.ActiveTab == NotebookTab.Inventory && quick.State.expandedStock == "rare",
            "no buyers, uses or recipe opens stock instead of a dead end");
        quick.InspectItem("dough", null, KeeperRecipes.Page.Section.Uses);
        Assert(quick.State.browser.page.section == KeeperRecipes.Page.Section.Uses, "shift chooses applications");
        quick.InspectItem("ink", "ink_jar", AssistantSession.InspectSection("ink_jar", true, true, true));
        Assert(quick.State.browser.page.recipe == "ink_jar" && quick.State.browser.page.section == KeeperRecipes.Page.Section.Craft
            && quick.State.browser.history.Count == 0, "workbench opens the exact method without a stale return");
        string locale = "en";
        var localized = new AssistantSession(Path.Combine(root, "locale"), null, false, () => locale);
        localized.Commit();
        Assert(localized.Feedback == "The world is not identified; plan saving is disabled.", "session feedback uses the active game language");
        locale = "ru";
        Assert(localized.Feedback == "Мир не определён; запись плана отключена.", "existing feedback follows language changes without repeating the action");
        locale = "en";
        localized.ReturnTask(new GameSnapshot());
        Assert(localized.ActiveTab == 1 && !localized.HasFeedback("tasks"),
            "missing quest return opens the list without an error");
        saveFolder = Path.Combine(root, "game-saves");
        var visits = Create(Path.Combine(root, "visits"));
        Assert(!visits.RecordStorageOpen("7") && !visits.HasOpenedStorage("7"), "unbound chests stay unknown");
        visits.BindWorld(true, saveFolder, "25", 3);
        Assert(!visits.HasOpenedStorage("7") && !visits.RecordStorageOpen(null), "seeing a storage ID does not open it");
        Assert(visits.RecordStorageOpen("7") && !visits.HasOpenedStorage("8"), "only the opened chest is visible");
        long first = visits.Document.revision;
        Assert(!visits.RecordStorageOpen("7") && visits.Document.revision == first, "another visit does not write the document");
        visits.RenameStorage("7", "Seed");
        visits.RenameStorage("7", "");
        var restored = Create(Path.Combine(root, "visits"));
        restored.BindWorld(true, saveFolder, "25", 3);
        Assert(restored.HasOpenedStorage("7") && restored.StorageName("7") == null, "opened flag survives clearing a name and a cold restart");
        restored.Document.storageMeta.byUniqueId["8"] = new KeeperPlanState.StorageMeta { customName = "Existing name" };
        restored.Document.storageMeta.byUniqueId["9"] = new KeeperPlanState.StorageMeta();
        Assert(restored.HasOpenedStorage("8") && !restored.HasOpenedStorage("9"), "an old custom name is evidence of opening, empty metadata is not");
        var handed = Create(Path.Combine(root, "visits"), restored.Capture());
        handed.BindWorld(true, saveFolder, "25", 3);
        Assert(handed.HasOpenedStorage("7"), "storage discovery survives reload");
        handed.BindWorld(true, saveFolder, "other", 3);
        Assert(!handed.HasOpenedStorage("7"), "discovery does not cross save slots");
        handed.BindWorld(true, saveFolder, "25", 4);
        Assert(!handed.HasOpenedStorage("7"), "a new world in the same slot has its own discoveries");
        CheckErrandKits(root);

        var pendingSession = Create(Path.Combine(root, "pending"));
        string address = KeeperPersistence.Address(saveFolder, "pending");
        var older = new KeeperPlanState.Document { saveAddressHash = address, dungeonSeed = 42 };
        var newer = new KeeperPlanState.Document { saveAddressHash = address, dungeonSeed = 42 };
        var other = new KeeperPlanState.Document { saveAddressHash = address, dungeonSeed = 43 };
        pendingSession.State.pendingDocuments.Add(older);
        pendingSession.State.pendingDocuments.Add(other);
        pendingSession.State.pendingDocuments.Add(newer);
        pendingSession.BindWorld(true, saveFolder, "pending", 42);
        Assert(ReferenceEquals(pendingSession.Document, newer) && pendingSession.State.pendingDocuments.Single() == other,
            "binding consumes all duplicate pending documents for the world and retains the latest");
        var a = Create(root);
        Bind(a, false);
        Assert(a.State.activeSaveKey == null && !Directory.Exists(Path.Combine(root, "user-state")), "menu initialization creates no profile");
        Bind(a, true);
        Assert(a.IdentityError != null && a.State.activeSaveKey == null, "unknown slot refuses mutation");
        slot = "2";
        seed = 0;
        Bind(a, true);
        Assert(a.State.activeSaveKey.EndsWith(":0") && a.Document.dungeonSeed == 0, "identity permits seed zero");
        Assert(a.RenameStorage("123", "  Ресурсы у базы  ") && a.StorageName("123") == "Ресурсы у базы", "storage names use unique ID and trim whitespace");
        a.Document.storageMeta.byUniqueId["123"].itemLabels.Add("wood");
        a.Document.markedContainer = new KeeperPlanState.Marker { id = "123", objId = "chest" };
        a.Commit();
        var names = Create(root);
        Bind(names, true);
        var bench = new StationLocation { id = "11", objId = "desk", zoneId = "church" };
        var desk = new StationLocation { id = "12", objId = "desk_2", zoneId = "church" };
        names.ToggleRecipeStation(bench);
        ((IRecipesPanelState)names).OpenRecipe("paper_clean", false);
        ((IRecipesPanelState)names).Browser.page.recipe = "old_paper";
        Assert(names.MarkedRecipeStation.id == bench.id, "browsing a different method preserves the station marker");
        names.ToggleRecipeStation(desk);
        var stationReload = Create(root);
        Bind(stationReload, true);
        Assert(stationReload.MarkedRecipeStation.id == desk.id && stationReload.MarkedRecipeStation.objId == desk.objId,
            "station choice replaces the old one and survives cold reload without a pinned goal");
        names.ToggleRecipeStation(desk);
        Assert(names.MarkedRecipeStation == null, "marking the same recipe station again clears it");
        Assert(names.StorageName("123") == "Ресурсы у базы", "storage name survives cold reload");
        names.RenameStorage("123", "");
        Assert(names.StorageName("123") == null && names.Document.storageMeta.byUniqueId["123"].itemLabels.Single() == "wood"
            && names.Document.markedContainer.id == "123", "clearing storage name preserves item labels and marker");
        names.RenameStorage("456", "Другой сундук");
        Assert(names.StorageName("123") == null && names.StorageName("456") == "Другой сундук", "storage IDs do not share names");
        var nameHandoff = Create(root, names.Capture());
        Bind(nameHandoff, true);
        Assert(nameHandoff.StorageName("456") == "Другой сундук", "names survive hot reload");
        var unknownNames = Create(Path.Combine(root, "unknown-names"));
        Assert(!unknownNames.RenameStorage("123", "Wrong world") && unknownNames.StorageName("123") == null, "unknown world refuses renaming");
        Assert(SeedGoals(a, new[] { Goal("fert", 5) }, "test") && a.Document.goals.Single().quantity == 5, "add in bound world");
        Assert(SeedGoals(a, new[] { Goal("beer", 1) }, "test"), "retained goals fixture includes another item");
        SeedGoals(a, new[] { Goal("fert", 5) }, "test");
        string handoff = JsonConvert.SerializeObject(a.State);
        var hot = Create(root, handoff);
        Bind(hot, true);
        Assert(hot.Document.goals.Count == 2 && hot.Document.goals.First().quantity == 10 && hot.State.activeSaveKey == a.State.activeSaveKey, "hot handoff restores bound working state");
        var stale = KeeperPlanState.Copy(a.Document);
        stale.goals[0].quantity = 1;
        a.Persistence.Save(stale);
        var memory = Create(root, handoff);
        Bind(memory, true);
        Assert(memory.Document.goals[0].quantity == 10, "hot memory beats stale disk");
        a.State.documentDirty = true;
        a.FlushUserState();
        var cold = Create(root);
        Bind(cold, true);
        Assert(cold.Document.goals.First().quantity == 10 && cold.State.browser.page.item == null, "cold restores persistent intentions resets preview");
        string keyA = cold.State.activeSaveKey;
        slot = "3";
        Bind(cold, true);
        Assert(cold.Document.goals.Count == 0 && cold.State.activeSaveKey != keyA && cold.State.browser.page.item == null, "save switch does not carry goals or preview");
        SeedGoals(cold, new[] { Goal("worldB", 2) }, "test");
        slot = "2";
        Bind(cold, true);
        Assert(cold.Document.goals.Count == 2 && cold.Document.goals[0].item == "fert", "return A restores A only");
        seed = 1;
        Bind(cold, true);
        Assert(cold.Document.goals.Count == 0 && cold.Persistence.ArchivedPlan != null, "changed seed creates empty generation");
        var newGeneration = Create(root);
        Bind(newGeneration, true);
        Assert(newGeneration.Document.goals.Count == 0 && newGeneration.Document.dungeonSeed == 1, "new generation saved immediately");
        cold.SelectItem("beer", "task");
        Assert(cold.State.browser.page.item == "beer" && cold.State.returnTaskId == "task" && cold.ActiveTab == 2, "task opens current recipe browser");
        cold.State.browser.Open("raw", true);
        Assert(cold.State.browser.history.Single().item == "beer", "ingredient navigation retains browser history");
        var task = new TaskInfo { id = "guide", state = "Visible" };
        cold.OpenTask(task);
        Assert(cold.ActiveTab == 1 && cold.State.expandedTask == "guide" && cold.Document.expanded.Count == 0,
            "opening a task keeps expansion in transient session state");
        cold.State.taskHistory = "history";
        cold.State.taskSpoilers = "spoilers";
        cold.OpenStock("beer", "guide");
        cold.State.recipeMethodsOpen = true;
        var navigation = Create(root, cold.Capture());
        Bind(navigation, true);
        Assert(navigation.State.expandedTask == "guide" && navigation.State.taskHistory == "history" &&
            navigation.State.taskSpoilers == "spoilers" && navigation.State.expandedStock == "beer" &&
            navigation.State.stockReturnTab == 1 && navigation.State.recipeMethodsOpen,
            "hot handoff retains panel expansion and stock return navigation");
        navigation.ReturnTask(new GameSnapshot { tasks = new List<TaskInfo> { task } });
        Assert(navigation.ActiveTab == 1 && navigation.State.expandedTask == "guide" && navigation.State.taskHistory == "history",
            "stock returns to the visible source task preserving card state");
        navigation.State.returnTaskId = "completed";
        navigation.ReturnTask(new GameSnapshot());
        Assert(navigation.ActiveTab == 1 && !navigation.HasFeedback("tasks"),
            "missing return task opens the list quietly");
        slot = "4";
        Bind(navigation, true);
        Assert(navigation.State.expandedTask == null && navigation.State.expandedStock == null &&
            navigation.State.stockReturnTab == -1 && !navigation.State.recipeMethodsOpen,
            "world change clears transient panel navigation");
        navigation.Document.expanded.Add("old-task");
        navigation.Commit();
        var migratedExpansion = Create(root);
        Bind(migratedExpansion, true);
        Assert(migratedExpansion.State.expandedTask == "old-task" && migratedExpansion.Document.expanded.Count == 0,
            "legacy persistent task expansion migrates once to session state");
        var afterMigration = Create(root);
        Bind(afterMigration, true);
        Assert(afterMigration.State.expandedTask == null, "cold reload does not replay migrated task expansion");
        string legacy = JsonConvert.SerializeObject(new
        {
            goals = new[] { Goal("unbound", 4) },
            quantity = "1k",
            selection = "beer"
        });
        var UnboundDocument = Create(Path.Combine(root, "unbound"), legacy);
        Bind(UnboundDocument, false);
        Bind(UnboundDocument, true);
        Assert(UnboundDocument.Document.goals.Count == 0 && UnboundDocument.UnboundDocument.goals.Count == 1 && UnboundDocument.State.notice != null, "v0 without continuous game is quarantined");
        var live = Create(Path.Combine(root, "legacy-live"), legacy);
        live.CanBindLegacy = true;
        Bind(live, true);
        Assert(live.Document.goals.Count == 1 && live.State.recipeView.committedQuantity == null && live.State.recipeView.quantityText == "1k", "continuous legacy handoff preserves invalid draft and valid goals");
        CheckPanelAccess(Path.Combine(root, "panel-access"));
        CheckMaterialStock(Path.Combine(root, "material-stock"));
        CheckStockItemReturn(Path.Combine(root, "stock-item-return"));
        CheckDirectStockSale(Path.Combine(root, "direct-stock-sale"));
        Console.WriteLine(tests + " session assertions passed; fixtures: " + root);
        return 0;
    }

    static void CheckErrandKits(string root)
    {
        var assistantRoot = Path.Combine(root, "errands");
        var session = Create(assistantRoot);
        var errands = (IErrandsPanelState)session;
        var draft = new ErrandKit { name = " Kitchen ", source = 17, destination = 0,
            approachKind = "npc", approachKey = "merchant/key-5",
            lines = new[] { new ErrandLine { item = "red_apple", amount = 12, reserve = 2 } } };
        Assert(errands.SaveErrandKit(null, draft) == null, "errand kits cannot be saved without a world");
        session.BindWorld(true, saveFolder, "kitchen", 33);
        var saveKey = errands.ErrandSaveKey;
        Assert(errands.ErrandKits == null && saveKey != null, "an older save document opens without errand kits");
        string id = errands.SaveErrandKit(saveKey, draft);
        draft.lines[0].amount = 7;
        Assert(id != null && errands.ErrandKits.Single().name == "Kitchen" && errands.ErrandKits.Single().lines[0].amount == 12,
            "saving keeps a copy of the exact target and normalizes its kit name");
        Assert(errands.SaveErrandKit(saveKey, draft) == null, "a second kit cannot silently take an existing name");
        var reopened = Create(assistantRoot);
        var reopenedErrands = (IErrandsPanelState)reopened;
        reopened.BindWorld(true, saveFolder, "kitchen", 33);
        var kit = reopenedErrands.ErrandKits.Single();
        Assert(kit.id == id && kit.source == 17 && kit.destination == 0 && kit.lines[0].item == "red_apple" &&
            kit.lines[0].amount == 12 && kit.lines[0].reserve == 2 && kit.approachKind == "npc" && kit.approachKey == "merchant/key-5",
            "the named kit retains its targets, endpoints, reserve and follow-up destination after a restart");
        draft.id = id;
        draft.destination = 44;
        draft.approachKind = draft.approachKey = null;
        Assert(reopenedErrands.SaveErrandKit(saveKey, draft) == id && reopenedErrands.ErrandKits.Single().destination == 44 &&
            reopenedErrands.ErrandKits.Single().lines[0].amount == 7, "editing a kit keeps its ID and updates its target without making a duplicate");
        reopened.BindWorld(true, saveFolder, "another-slot", 33);
        Assert(reopenedErrands.ErrandKits == null && reopenedErrands.SaveErrandKit(saveKey, draft) == null,
            "an errand kit and its edit do not cross save slots");
        reopened.BindWorld(true, saveFolder, "kitchen", 34);
        Assert(reopenedErrands.ErrandKits == null && reopenedErrands.SaveErrandKit(saveKey, draft) == null,
            "a new world in the same slot has its own kits");
    }

    static void CheckStockItemReturn(string root)
    {
        var session = Create(root);
        Bind(session, true);
        IRecipesPanelState recipes = session;
        IInventoryPanelState stock = session;
        var snapshot = new GameSnapshot();
        session.SelectItem("old:3", "source-task", "old-recipe");
        recipes.List.query = "old filter";
        recipes.List.y = 91;
        recipes.MethodsOpen = true;
        recipes.OpenMaterialStock(new ItemAmount { id = "beer:2", acceptedItems = new List<string> { "beer:2", "beer:3" } });
        stock.List.query = "original filter";
        stock.List.x = 11;
        stock.List.y = 460;
        stock.List.limit = 180;
        long revision = session.Document.revision;
        stock.OpenStockItem("beer:2");
        Assert(session.ActiveTab == 2 && recipes.HasReturnStock && recipes.Browser.page.item == "beer:2"
            && recipes.Browser.page.preferExact && recipes.Browser.page.stockOrigin
            && recipes.Browser.page.saleQuantity == 1 && recipes.List.y == 0, "expanded stock opens the exact-quality item page at one");
        recipes.Browser.page.saleBuyer = "buyer";
        recipes.Browser.page.saleQuantity = 12;
        recipes.OpenRecipe("hop:3", true);
        Assert(!recipes.Browser.page.stockOrigin && recipes.Browser.page.saleQuantity == 1, "ingredient navigation starts at one");
        session = Create(root, session.Capture());
        Bind(session, true);
        recipes = session;
        stock = session;
        recipes.BackRecipe(snapshot);
        Assert(recipes.HasReturnStock && recipes.Browser.page.item == "beer:2" && recipes.Browser.page.saleBuyer == "buyer"
            && recipes.Browser.page.saleQuantity == 12 && recipes.Browser.page.stockOrigin,
            "child and hot-reload return preserve sales party context and stock origin");
        recipes.OpenStock("wood");
        stock.OpenStockItem("wood");
        recipes.BackRecipe(snapshot);
        Assert(session.ActiveTab == 3 && stock.ExactFilter == "wood" && recipes.HasReturnStock,
            "nested stock item return restores its nearest inventory origin");
        stock.BackFromStock(snapshot);
        Assert(session.ActiveTab == 2 && recipes.Browser.page.item == "beer:2", "collecting from another stock returns to the sale page");
        recipes.SearchRecipes("sand");
        recipes.BackRecipe(snapshot);
        Assert(session.ActiveTab == 3 && !recipes.HasReturnStock && stock.List.query == "original filter"
            && stock.List.x == 11 && stock.List.y == 460 && stock.List.limit == 180
            && stock.ExactFilter == "beer:2" && stock.ExpandedItem == "beer:2"
            && stock.AcceptedItems.SequenceEqual(new[] { "beer:2", "beer:3" }) && stock.ReturnTab == 2,
            "root or search return restores exact filter, accepted qualities, expanded item, limits and both scroll axes");
        stock.BackFromStock(snapshot);
        Assert(session.ActiveTab == 2 && recipes.Browser.page.item == "old:3" && recipes.Browser.page.recipe == "old-recipe"
            && recipes.List.query == "old filter" && recipes.List.y == 91 && recipes.MethodsOpen && recipes.HasReturnTask,
            "return also preserves the inventory's previous recipe and quest navigation");
        Assert(session.Document.revision == revision, "item and sales browsing never changes the saved document");
        recipes.OpenStock("beer:2");
        stock.OpenStockItem("beer:2");
        session.BindWorld(true, saveFolder, "sales-other-world", seed);
        Assert(!recipes.HasReturnStock && session.State.stockRecipeReturns.Count == 0,
            "changing worlds discards all stock-to-item return frames");
    }

    static void CheckDirectStockSale(string root)
    {
        var session = Create(root);
        Bind(session, true);
        IRecipesPanelState recipes = session;
        IInventoryPanelState stock = session;
        session.SelectItem("beer:1", "source-task", "root-recipe");
        var page = recipes.Browser.page;
        page.graph = true;
        page.expanded.Add("root/0");
        recipes.MethodsOpen = true;
        recipes.List.y = 143;
        stock.List.query = "other inventory filter";
        stock.List.y = 460;
        var snapshot = new GameSnapshot
        {
            inventory = new List<ItemAmount> { new ItemAmount { id = "beer:1", count = 2 } },
            stores = new List<Store> { new Store { items = new List<ItemAmount> {
                new ItemAmount { id = "beer:2", count = 3 }, new ItemAmount { id = "beer:3", count = 10 },
                new ItemAmount { id = "other:3", count = 50 } } } }
        };
        var index = new SnapshotInventory(snapshot);
        long revision = session.Document.revision;
        page.saleItem = "beer:3";
        page.saleQuantity = 10;
        page.saleBuyer = "buyer";
        Assert(session.ActiveTab == 2 && ReferenceEquals(page, recipes.Browser.page)
            && ItemSalesQuantity(page, index) == 10, "a recipe quotes the exact selected stock directly on the same page");
        Assert(page.recipe == "root-recipe" && page.graph && page.expanded.Single() == "root/0"
            && recipes.MethodsOpen && recipes.List.y == 143 && session.State.stockRecipeReturns.Count == 0
            && stock.List.query == "other inventory filter" && stock.List.y == 460 && recipes.HasReturnTask,
            "starting a stock calculation preserves recipe, chain, task, stock filters and both navigation paths");
        recipes.OpenStock("beer:3");
        var exactRows = index.Search(stock.List.query, stock.ExactFilter, id => id, stock.AcceptedItems);
        Assert(session.ActiveTab == 3 && stock.ExactFilter == "beer:3" && stock.AcceptedItems == null
            && exactRows.Single().count == 10, "viewing a calculated party opens only its exact owned quality");
        stock.BackFromStock(snapshot);
        Assert(session.ActiveTab == 2 && ReferenceEquals(recipes.Browser.page, page) && page.saleBuyer == "buyer"
            && recipes.List.y == 143, "viewing party storage returns to the unchanged calculation");
        recipes.ViewItemStock("beer:1");
        var familyRows = index.Search(stock.List.query, stock.ExactFilter, id => id, stock.AcceptedItems);
        Assert(familyRows.Count == 3 && familyRows.Sum(r => r.count) == 15
            && familyRows.All(r => KeeperRecipes.Family(r.id) == "beer"),
            "ordinary bronze recipe opens every owned beer quality without unrelated items");
        var restored = Create(root, session.Capture());
        Bind(restored, true);
        recipes = restored;
        stock = restored;
        Assert(index.Search(stock.List.query, stock.ExactFilter, id => id, stock.AcceptedItems).Count == 3,
            "all-quality inventory filter survives hot reload");
        stock.BackFromStock(snapshot);
        Assert(!recipes.Browser.page.stockOrigin && recipes.Browser.page.saleItem == "beer:3"
            && recipes.Browser.page.saleQuantity == 10 && recipes.Browser.page.saleBuyer == "buyer",
            "return after hot reload restores the recipe sale selection");
        Assert(restored.Document.revision == revision, "reference and direct stock calculations do not change saved intentions");
    }
    static int ItemSalesQuantity(KeeperRecipes.Page page, SnapshotInventory index)
    {
        return KeeperAssistantMod.Features.Recipes.ItemSales.Quantity(page, index);
    }

    static void CheckMaterialStock(string root)
    {
        var session = Create(root);
        Bind(session, true);
        IRecipesPanelState recipes = session;
        IInventoryPanelState inventory = session;
        session.SelectItem("fish_fillet");
        var need = new ItemAmount { id = "fish", acceptedItems = new List<string> { "fish:1", "fish:2", "fish:1" } };
        var snapshot = new GameSnapshot
        {
            inventory = new List<ItemAmount> { new ItemAmount { id = "fish:1", count = 2 } },
            stores = new List<Store> { new Store { id = "chest", items = new List<ItemAmount> {
                new ItemAmount { id = "fish:2", count = 3 }, new ItemAmount { id = "fish:3", count = 8 }
            } } }
        };
        var stock = new SnapshotInventory(snapshot);
        recipes.OpenMaterialStock(need);
        var rows = stock.Search(inventory.List.query, inventory.ExactFilter, id => id, inventory.AcceptedItems);
        Assert(rows.Count == 2 && rows.Sum(row => row.count) == 5,
            "material stock opens all accepted qualities and excludes unsupported ones");
        need.acceptedItems.Clear();
        var restored = Create(root, session.Capture());
        var restoredInventory = (IInventoryPanelState)restored;
        Assert(stock.Search("", restoredInventory.ExactFilter, id => id, restoredInventory.AcceptedItems).Sum(row => row.count) == 5,
            "material stock selection is detached from the catalog and survives hot reload");
        inventory.BackFromStock(snapshot);
        Assert(session.ActiveTab == 2 && recipes.Browser.page.item == "fish_fillet",
            "return from material stock restores the recipe");
        recipes.OpenStock("fish:3");
        Assert(inventory.AcceptedItems == null && stock.Search("", inventory.ExactFilter, id => id).Single().count == 8,
            "opening an exact item clears the previous material alternatives");
        need.acceptedItems.Add("fish:1");
        recipes.OpenMaterialStock(need);
        inventory.SearchStock("fish:2");
        Assert(inventory.AcceptedItems == null && inventory.ExactFilter == null
            && stock.Search(inventory.List.query, inventory.ExactFilter, id => id, inventory.AcceptedItems).Single().count == 3,
            "manual stock search clears the material filter");
        recipes.OpenMaterialStock(need);
        session.BindWorld(true, saveFolder, "another-material-world", seed);
        Assert(inventory.AcceptedItems == null && inventory.ExactFilter == null,
            "switching worlds clears accepted material alternatives");
    }

    static void CheckPanelAccess(string root)
    {
        var session = Create(root);
        Bind(session, true);
        INowPanelState now = session;
        IQuestPanelState quests = session;
        IRecipesPanelState recipes = session;
        IInventoryPanelState inventory = session;
        var task = new TaskInfo { id = "panel-task", text = "Взять ключ у Герри.", state = "Visible" };
        var snapshot = new GameSnapshot { tasks = new List<TaskInfo> { task } };

        var gerry = new TaskInfo { npc = "player", id = "dlc_souls_s1", state = "Visible" };
        var rose = new TaskInfo { npc = "npc_shepherds_wife", id = "s_ev_6_rose_vampire", state = "Complete" };
        var known = new GameSnapshot { language = "en", tasks = new List<TaskInfo> { gerry, rose } };
        var guide = new KeeperAssistantMod.Features.Quests.QuestGuideService(id => id);
        quests.OnlyFavorites = true;
        quests.List.query = "old global search";
        session.BrowseCharacterTasks("crafting_skull_3", known);
        Assert(!quests.OnlyFavorites && !quests.CompletedTasks && quests.List.query == "" &&
            guide.CharacterTasks("crafting_skull_3", known).Single() == gerry,
            "opening the native character shows Gerry's active tasks regardless of global search and pins");
        quests.ToggleTask("player/dlc_souls_s1");
        quests.ToggleTask("player/dlc_souls_s1");
        quests.List.y = 44;
        session.BrowseCharacterTasks("crafting_skull_3", known);
        Assert(quests.ExpandedTask == null && quests.QuestCharacter == "crafting_skull_3" && quests.List.y == 44,
            "returning from the same native character restores the scoped list position");
        session.BrowseCharacterTasks(rose.npc, known);
        Assert(quests.CompletedTasks && quests.List.y == 0 && guide.CharacterTasks(rose.npc, known).Single() == rose,
            "a different character opens their own completed quests when there are no active ones");
        quests.ClearQuestCharacter();
        Assert(quests.OnlyFavorites && quests.List.query == "old global search",
            "All quests restores the previous global filter");

        quests.List.query = "filter";
        quests.List.y = 30;
        quests.OnlyFavorites = true;
        now.BrowseTasks();
        Assert(session.ActiveTab == 1 && quests.List.query == "" && !quests.OnlyFavorites && quests.List.y == 0,
            "now panel opens unfiltered task list through a command");
        quests.ToggleFavorite(task.id);
        Assert(now.IsFavorite(task.id) && now.FavoriteOrder(task.id) == 0 && !session.State.documentDirty,
            "favorite command updates now panel and persists document");
        now.OpenTask(task);
        quests.ToggleTaskHistory(task.id);
        quests.ToggleTaskSpoilers(task.id);
        quests.ToggleTask(task.id);
        Assert(quests.ExpandedTask == null && quests.TaskHistory == null && quests.TaskSpoilers == null,
            "closing task resets history and spoiler folds");

        quests.List.query = "panel";
        quests.List.y = 170;
        quests.ToggleTask(task.id);
        Assert(quests.ExpandedTask == task.id && session.CurrentList != quests.List && session.CurrentList.y == 0,
            "opening card uses separate scroll without replacing task list");
        quests.NeedsOpen = true;
        quests.ChooseQuestMethod(task.id, "fences");
        session.CurrentList.y = 90;
        Assert(quests.CardScroll == session.CurrentList && quests.CardScroll != quests.List,
            "dialogue anchor targets the visible card scroll, not the quest list");
        quests.SelectItem("repair_wdn", task.id);
        Assert(recipes.ReturnTaskTitle(snapshot) == "Взять ключ у Герри",
            "active recipe return names the game journal objective");
        recipes.OpenRecipe("nails", true);
        recipes.Browser.page.graph = true;
        recipes.BackRecipe(snapshot);
        Assert(recipes.Browser.page.item == "nails" && !recipes.Browser.page.graph && session.ActiveTab == 2,
            "back from graph stays on ingredient");
        recipes.BackRecipe(snapshot);
        Assert(recipes.Browser.page.item == "repair_wdn" && session.ActiveTab == 2,
            "back from ingredient restores root recipe first");
        recipes.BackRecipe(snapshot);
        Assert(session.ActiveTab == 1 && quests.QuestMethod(task.id) == "fences", "single root back returns to task with selected route");
        Assert(quests.NeedsOpen && session.CurrentList.y == 90 && quests.List.query == "panel" && quests.List.y == 170,
            "return from ingredient preserves card fold and scroll and list filter");
        var cardReload = Create(root, session.Capture());
        Bind(cardReload, true);
        Assert(((IQuestPanelState)cardReload).NeedsOpen && ((IQuestPanelState)cardReload).QuestMethod(task.id) == "fences" && cardReload.CurrentList.y == 90 && cardReload.State.tasks.y == 170,
            "hot reload retains independent list and card navigation");
        quests.ToggleTask(task.id);
        Assert(quests.ExpandedTask == null && session.CurrentList == quests.List && quests.List.query == "panel" && quests.List.y == 170,
            "back restores original search and list position");
        quests.ToggleTask("different-task");
        Assert(!quests.NeedsOpen && quests.QuestMethod("different-task") == null && session.CurrentList.y == 0, "another card starts with collapsed needs and fresh scroll");
        session.State.returnTaskId = "completed-task";
        Assert(recipes.ReturnTaskTitle(snapshot) == null,
            "inactive recipe return targets the quest list");
        recipes.BackRecipe(snapshot);
        Assert(quests.ExpandedTask == null && session.CurrentList == quests.List,
            "completed source task returns to list instead of stale card");
        quests.ToggleTask(task.id);
        now.BrowseTasks();
        Assert(quests.ExpandedTask == null && quests.List.query == "", "browse command leaves open card");

        quests.SelectItem("grave_bot_wd_1", task.id, "grave_bot_wd_1");
        Assert(recipes.Browser.page.recipe == "grave_bot_wd_1" && recipes.HasReturnTask,
            "quest item link selects manufacturing recipe while retaining quest origin");
        recipes.OpenRecipe("wooden_plank", true);
        recipes.BackRecipe(snapshot);
        Assert(recipes.Browser.page.recipe == "grave_bot_wd_1", "ingredient back retains selected manufacturing method");
        quests.SelectItem("beer", task.id);
        Assert(recipes.Browser.page.recipe == null && !recipes.Browser.page.preferExact,
            "quest item navigation leaves the recipe automatic and keeps its quality context");
        recipes.MethodsOpen = true;
        Assert(!recipes.Browser.page.showUses, "new recipe pages start with applications collapsed");
        recipes.Browser.page.showUses = true;
        recipes.Browser.page.showStudyUses = true;
        recipes.Browser.page.studyUseLimit = 15;
        recipes.Browser.page.showIndirectUses = true;
        recipes.Browser.page.indirectUseLimit = 15;
        recipes.List.y = 80;
        recipes.OpenRecipe("raw", true);
        Assert(recipes.Browser.page.item == "raw" && recipes.Browser.history.Single().item == "beer" &&
            !recipes.MethodsOpen && !recipes.Browser.page.showUses && recipes.List.y == 0 && recipes.HasReturnTask,
            "ingredient command retains task origin and resets method menu and scroll");
        recipes.BackRecipe(snapshot);
        Assert(recipes.Browser.page.item == "beer" && recipes.Browser.history.Count == 0 &&
            recipes.MethodsOpen && recipes.List.y == 80 && recipes.Browser.page.showStudyUses && recipes.Browser.page.studyUseLimit == 15 && recipes.Browser.page.showUses && recipes.Browser.page.showIndirectUses &&
            recipes.Browser.page.indirectUseLimit == 15,
            "recipe back restores parent scroll, open methods and usage list");
        recipes.OpenStock("beer");
        Assert(session.ActiveTab == 3 && inventory.ReturnTab == 2 && inventory.ExactFilter == "beer" && inventory.ExpandedItem == "beer",
            "recipe stock command opens exact item with return route");
        session.ActiveTab = 0;
        var stockReload = Create(root, session.Capture());
        Bind(stockReload, true);
        Assert(((IInventoryPanelState)stockReload).ReturnTab == 2 && stockReload.ActiveTab == 0,
            "tab switch and hot reload keep the stock return route");
        session.ActiveTab = 3;
        inventory.SearchStock("raw");
        Assert(inventory.List.query == "raw" && inventory.ExactFilter == null && inventory.ExpandedItem == null && recipes.Browser.page.item == "beer",
            "inventory search changes only inventory state");
        inventory.ToggleStockItem("raw");
        inventory.ToggleStockItem("raw");
        Assert(inventory.ExpandedItem == null, "inventory expansion toggles through command");
        inventory.BackFromStock(snapshot);
        Assert(session.ActiveTab == 2 && inventory.ReturnTab == -1 && recipes.Browser.page.recipe == null
            && !recipes.Browser.page.preferExact, "inventory back restores the automatic quest recipe");
        var recipeReload = Create(root, session.Capture());
        Bind(recipeReload, true);
        Assert(((IRecipesPanelState)recipeReload).Browser.page.recipe == null
            && !((IRecipesPanelState)recipeReload).Browser.page.preferExact
            && ((IRecipesPanelState)recipeReload).ReturnTaskTitle(snapshot) == "Взять ключ у Герри",
            "hot reload keeps the automatic recipe and named quest return");
        recipes.ReturnTask(snapshot);
        Assert(session.ActiveTab == 1 && quests.ExpandedTask == task.id, "recipe returns to visible source task");
        quests.OpenStock("raw", task.id);
        Assert(inventory.ReturnTaskTitle(snapshot) == task.text.TrimEnd('.'),
            "stock return also names the active quest");
        session.ActiveTab = 0;
        session.ActiveTab = 3;
        inventory.BackFromStock(snapshot);
        Assert(session.ActiveTab == 1, "inventory back also restores source quest tab");
        session.State.returnTaskId = null;
        quests.OpenStock("raw");
        Assert(!inventory.HasReturnTask && inventory.ReturnTaskTitle(snapshot) == null,
            "stock without a quest origin keeps the generic return label");
        inventory.BackFromStock(snapshot);
        Assert(session.ActiveTab == 1 && quests.ExpandedTask == task.id && inventory.ReturnTab == -1,
            "stock return without a quest origin preserves the expanded quest card");
        quests.OpenStock("raw", task.id);
        var inactiveSnapshot = new GameSnapshot();
        Assert(inventory.HasReturnTask && inventory.ReturnTaskTitle(inactiveSnapshot) == null,
            "inactive stock return targets the quest list");
        inventory.BackFromStock(inactiveSnapshot);
        Assert(session.ActiveTab == 1 && quests.ExpandedTask == null && inventory.ReturnTab == -1,
            "inactive stock return opens the quest list without a stale card");

        var store = new Store { id = "7", objId = "chest", name = "Chest", x = 12 };
        inventory.ToggleStockItem("marker_item");
        inventory.ToggleMarker(store);
        inventory.ToggleStockItem("another_item");
        store.x = 99;
        Assert(inventory.IsMarked(store) && session.Document.markedContainer.x == 12 && !session.State.documentDirty,
            "marker command persists detached coordinates");
        Assert(session.Document.markedContainer.item == "marker_item", "marker keeps its item when browsing other stock");
        Assert(inventory.MarkedContainerUnavailable(snapshot), "unobserved marker is unavailable");
        snapshot.stores.Add(store);
        Assert(!inventory.MarkedContainerUnavailable(snapshot), "matching observed container resolves marker");
        var cold = Create(root);
        Bind(cold, true);
        Assert(((INowPanelState)cold).IsFavorite(task.id) && ((IInventoryPanelState)cold).IsMarked(store),
            "panel commands survive cold reload");
        Assert(cold.Document.markedContainer.item == "marker_item", "marked item survives cold reload");
        var hot = Create(root, session.Capture());
        Bind(hot, true);
        Assert(((IRecipesPanelState)hot).Browser.page.item == "beer" && ((IInventoryPanelState)hot).ExactFilter == "raw",
            "panel navigation survives hot handoff");
        var pickupMarker = session.Document.markedContainer;
        string pickupSave = session.State.activeSaveKey;
        long pickupRevision = session.Document.revision;
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "marker_item", 0),
            "failed or cancelled pickup keeps the marker");
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "marker_item", -1),
            "putting the marked item into storage keeps the marker");
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "another_item", 1),
            "taking a different item keeps the marker");
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "marker_item:1", 1),
            "taking another quality keeps the marker");
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, "other-storage", store.objId, "marker_item", 1)
            && !session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, "other-object", "marker_item", 1),
            "taking the same item from another storage keeps the marker");
        Assert(!session.CompleteStoragePickup(pickupMarker, "other-world", store.id, store.objId, "marker_item", 1),
            "pickup from another world cannot clear the marker");
        session.State.documentBlocked = true;
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "marker_item", 1),
            "blocked documents refuse automatic marker edits");
        session.State.documentBlocked = false;
        Assert(session.Document.markedContainer == pickupMarker && session.Document.revision == pickupRevision,
            "ignored transfers do not rewrite the marker document");
        Assert(session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "marker_item", 1)
            && session.Document.markedContainer == null && !session.State.documentDirty,
            "taking even one marked item clears and persists the marker");
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "marker_item", -1)
            && session.Document.markedContainer == null, "returning an item never reactivates a completed marker");
        var pickedUpCold = Create(root);
        Bind(pickedUpCold, true);
        Assert(pickedUpCold.Document.markedContainer == null, "completed marker stays cleared after cold reload");
        var pickedUpHot = Create(root, session.Capture());
        Bind(pickedUpHot, true);
        Assert(pickedUpHot.Document.markedContainer == null, "completed marker stays cleared after hot reload");
        inventory.ToggleMarker(store);
        Assert(!session.CompleteStoragePickup(pickupMarker, pickupSave, store.id, store.objId, "marker_item", 1)
            && inventory.IsMarked(store), "an old pickup callback cannot clear a newly enabled marker");
        inventory.ToggleMarker(store);
        quests.ToggleFavorite(task.id);
        Assert(!inventory.IsMarked(store) && !now.IsFavorite(task.id), "marker and favorite can be removed through commands");
        inventory.ToggleMarker(store, true);
        var placeMarker = session.Document.markedContainer;
        Assert(placeMarker.item == string.Empty && !session.CompleteStoragePickup(placeMarker, pickupSave,
            store.id, store.objId, session.State.expandedStock, 1), "marking a container ignores the previously browsed item");
        var placeCold = Create(root);
        Bind(placeCold, true);
        Assert(placeCold.Document.markedContainer.item == string.Empty, "container-only marker survives a cold reload");
        inventory.ToggleMarker(store, true);
        recipes.MethodsOpen = true;
        recipes.SearchRecipes("nails");
        Assert(recipes.Browser.page.item == null && recipes.Browser.history.Count == 0 && !recipes.HasReturnTask &&
            !recipes.MethodsOpen && recipes.List.query == "nails", "recipe search clears previous navigation context");
        recipes.List.y = 312;
        recipes.OpenRecipe("nails", false);
        recipes.OpenRecipe("iron", true);
        recipes.BackRecipe(snapshot);
        recipes.BackRecipe(snapshot);
        Assert(Math.Abs(recipes.List.y - 312) < 0.01f, "return through child restores recipe search scroll");
        recipes.SearchRecipes("wood");
        Assert(recipes.List.y == 0 && recipes.Browser.searchScrollY == 0, "new query starts at the top");
        Assert(recipes.Browser.page.item == null && !recipes.HasReturnTask, "ordinary root back returns to recipe search");
        quests.SelectItem("beer", task.id);
        session.SelectItem("sand_river");
        Assert(recipes.Browser.page.item == "sand_river" && !recipes.HasReturnTask && recipes.Browser.page.preferExact,
            "independent item navigation clears the previous quest return context");
        quests.ChooseQuestMethod(task.id, "fences");
        session.BindWorld(true, saveFolder, "other-panel-world", seed);
        Assert(recipes.List.query == "" && inventory.ExactFilter == null && quests.ExpandedTask == null && quests.QuestMethod(task.id) == null,
            "existing panel interfaces follow transient state replacement on world change");
    }
}
