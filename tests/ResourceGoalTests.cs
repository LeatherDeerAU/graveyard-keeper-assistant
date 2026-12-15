using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Localization;
using KeeperAssistantMod.Persistence;

public static class ResourceGoalTests
{
    static int checks;
    static void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
    static ItemAmount Part(string id, int count) { return new ItemAmount { id = id, count = count }; }
    static RecipeDefinition Recipe(string id, string output, int count, params ItemAmount[] needs)
    { return new RecipeDefinition { id = id, unlocked = true, stationPresent = true, output = new List<ItemAmount> { Part(output, count) }, needs = needs.ToList() }; }
    static void CheckBudget()
    {
        var world = new GameSnapshot();
        var board = Part("plank", 6);
        var other = Part("plank", 8);
        var a = Recipe("table", "table", 1, board);
        var b = Recipe("bench", "bench", 1, other);
        a.stations.Add("saw");
        b.stations.Add("lathe");
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { a, b }, 1);
        var goals = new[] { new ResourceGoal { item = "table", recipe = "table", craftOnly = true },
            new ResourceGoal { item = "bench", recipe = "bench", craftOnly = true, hiddenFromHud = true } };
        world.inventory.Add(Part("plank", 2));
        world.stores.Add(new Store { zoneId = "yard", items = new List<ItemAmount> { Part("plank", 8) } });
        world.stationLocations.Add(new StationLocation { objId = "saw", zoneId = "yard" });
        Func<MaterialBudget> read = () => MaterialBudget.Calculate(goals, world, index);
        var row = read().lines.Single();
        Check(row.required == 14 && row.world == 10 && !row.known, "6 + 8 shares ten, unknown access stays unknown");
        world.stationLocations.Add(new StationLocation { objId = "lathe", zoneId = "home" });
        row = read().lines.Single();
        Check(row.known && row.local == 8, "reroute carried units to the station without storage");
        world.stationBagInventory = new Dictionary<string, Dictionary<string, long>> {
            { "home", new Dictionary<string, long> { { "plank", 1 } } } };
        Check(read().lines.Single().local == 9 && read().lines.Single().world == 10, "bags are local only");
        int[][] inputs = null;
        MaterialBudget.Calculate(goals, world, index, rows => inputs = rows);
        Check(MaterialBudget.Replay(inputs).Single().SequenceEqual(new long[] { 14, 10, 9 }),
            "reported inputs preserve bag access without leaking item or station names");
        world.stores[0].inferredZone = true;
        MaterialBudget.Calculate(goals, world, index, rows => inputs = rows);
        Check(MaterialBudget.Replay(inputs).Single().SequenceEqual(new long[] { 14, 10, 3 }),
            "inferred zones count only toward world stock");
        world.stores[0].inferredZone = false;
        board.acceptedItems = new List<string> { "plank:1" };
        world.inventory.Add(Part("plank:1", 4));
        Check(read().lines.Sum(l => l.world) == 14, "exact quality first, no double spending");
        board.acceptedItems.Add("plank:2");
        other.acceptedItems = new List<string> { "plank:3", "plank:4" };
        Check(read().lines.Sum(l => l.world) == 14, "overlapping equal-size sets use an augmenting path");
        goals[1].craftedCount = 1;
        Check(read() == null, "finished batches and single goals have no budget");
        goals[1].craftedCount = 0;
        goals[0].completed = true;
        Check(read() == null, "completed goals do not consume stock");
    }
    static void CheckBudgetStock(string root)
    {
        var world = new GameSnapshot { gameStarted = true };
        var first = Recipe("table", "table", 1, Part("plank", 6));
        var second = Recipe("bench", "bench", 1, Part("plank", 8));
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { first, second }, 1);
        world.inventory.Add(Part("plank", 10));
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "1", 42);
        session.RefreshGoals(world, index);
        session.PinRecipe(first, "table", 1, null, true);
        session.PinRecipe(second, "bench", 1, null, true);
        session.OpenGoalList();
        var active = session.ActiveGoal.id;
        session.OpenBudgetStock(session.Budget.lines.Single());
        var stock = (IInventoryPanelState)session;
        bool rootIngredient;
        var line = session.BudgetStockLine;
        Check(stock.ExactFilter == "plank" && session.GoalStockRequirement(out rootIngredient) == null &&
            line.required == 14 && line.world == 10 && line.local == 10, "stock keeps the combined shortage, not the last goal");
        world.inventory[0].count = 14;
        session.RefreshGoals(world, index);
        Check(session.BudgetStockLine.world == 14, "budget stock updates after pickup");
        session.OpenStockItem("plank");
        ((IRecipesPanelState)session).BackRecipe(world);
        Check(session.FromBudget && session.BudgetStockLine.required == 14, "item card returns to budget stock");
        stock.BackFromStock(world);
        Check(session.ActiveTab == NotebookTab.Now && session.GoalsExpanded && session.State.goalPageId == null &&
            session.ActiveGoal.id == active && !session.FromBudget, "back returns to the list without selecting another goal");
        first.needs[0].acceptedItems = new List<string> { "plank:1" };
        second.needs[0].acceptedItems = new List<string> { "plank:1" };
        session.RefreshGoals(world, index);
        session.OpenBudgetStock(session.Budget.lines.Single());
        Check(stock.AcceptedItems.SequenceEqual(new[] { "plank", "plank:1" }), "keep the budget quality set");
        session.CompleteGoal(active, true);
        Check(session.BudgetStockLine == null && session.FromBudget, "retired budget never shows stale totals");
        stock.BackFromStock(world);
        Check(session.State.goalPageId == null, "back from a retired budget still opens the list");
    }

    static void CheckStorageQuantities()
    {
        var wood = Part("wood", 20);
        wood.acceptedItems = new List<string> { "wood:1", "wood", "wood:1" };
        var recipe = Recipe("boards", "board", 1, wood);
        recipe.stations.Add("saw");
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { recipe }, 1);
        var world = new GameSnapshot();
        world.stationLocations.Add(new StationLocation { objId = "saw", zoneId = "yard" });
        world.inventory.Add(Part("wood:1", 1));
        world.stores.Add(new Store { zoneId = "yard", name = "Z", items = new List<ItemAmount> {
            Part("wood", 1), Part("wood:1", 3), Part("wood:2", 99), Part("wood", -4),
            new ItemAmount { id = "wood", count = 99, uncertain = true } } });
        world.stores.Add(new Store { zoneId = "yard", zone = "A", inferredZone = true,
            items = new List<ItemAmount> { Part("wood", 4) } });
        world.stores.Add(new Store { items = new List<ItemAmount> { Part("wood:1", 6) } });
        world.stores.Add(new Store { items = new List<ItemAmount> { Part("wood", 0) } });
        world.stationBagInventory = new Dictionary<string, Dictionary<string, long>> {
            { "yard", new Dictionary<string, long> { { "wood:1", 2 } } } };
        var goal = new ResourceGoal { item = "board", recipe = "boards", quantity = 1, zone = "yard" };
        var row = ResourceGoals.Calculate(goal, world, index, null).rows.Single();
        Check(row.carried == 1 && row.stored == 14 && row.inZone == 8 && row.station == 7 &&
            row.stationBagContents == 2, "accepted loose stock, inferred zone, and station bags retain separate totals");
        Check(row.sources.Select(source => source.label).SequenceEqual(new string[] { null, "A", "Z" }) &&
            row.sources.Select(source => source.count).SequenceEqual(new long[] { 6, 4, 4 }) &&
            row.sources.Select(source => source.availableAtStation).SequenceEqual(new[] { false, false, true }),
            "anonymous stores retain separate rows ordered by count then ordinal label");
        goal.zone = null;
        Check(ResourceGoals.Calculate(goal, world, index, null).rows.Single().inZone == 0,
            "an unspecified goal zone never selects stores whose zone is missing");
    }
    static void CheckBatchTable()
    {
        var ink = Recipe("ink", "ink", 5, Part("flask",1), Part("water",1), Part("paint",1));
        ink.stations.Add("desk");
        var snapshot = new GameSnapshot();
        snapshot.stationLocations.Add(new StationLocation { objId = "desk", zoneId = "lab" });
        snapshot.stores.Add(new Store { zoneId = "lab", items = new List<ItemAmount> { Part("flask", 1) } });
        snapshot.stores.Add(new Store { zoneId = "yard", items = new List<ItemAmount> { Part("water", 2) } });
        var book = new RecipeIndex();
        book.Refresh(new List<RecipeDefinition> { ink }, 1);
        var target = new ResourceGoal { recipe = ink.id, item = "ink", craftOnly = true };
        foreach (var n in new [] { 1, 5, 6, 10, 11, 9999 })
        {
            target.quantity = n;
            var progress = ResourceGoals.Calculate(target, snapshot, book, null);
            var totals = RecipeGathering.Targets(ink, progress);
            var rows = RecipeGathering.For(ink, snapshot, null, totals);
            long count = (n + 4) / 5;
            Check(progress.batches == count && totals.All(x => x == count), "batch math " + n);
            Check(rows.localCoverage.SequenceEqual(new long[]{1,0,0}), "counts at station " + n);
            Check(rows.sourcesByNeed[1].Sum(x => x.count) == Math.Min(count, 2) && rows.sourcesByNeed[2].Count == 0,
                "only offer available pickup " + n);
        }
        target.quantity = 10;
        target.craftOnly = false;
        snapshot.inventory.Add(Part("ink", 5));
        Check(ResourceGoals.Calculate(target,snapshot,book,null).batches == 1, "stock mode deducts existing output");
        target.craftOnly = true;
        Check(ResourceGoals.Calculate(target,snapshot,book,null).batches == 2, "craft mode ignores output");
        ink.output.Add(Part("flask", 1));
        Check(RecipeGathering.Targets(ink,ResourceGoals.Calculate(target,snapshot,book,null))[0] == 1, "reuse returned flask");
        ink.output[0].uncertain = true;
        Check(ResourceGoals.Calculate(target,snapshot,book,null).uncertain, "no estimate on uncertain output");
    }
    public static void Main()
    {
        CheckBudget();
        CheckStorageQuantities();
        CheckBatchTable();
        var recipe = Recipe("boards", "board", 4, Part("wood", 2));
        var index = new RecipeIndex(); index.Refresh(new List<RecipeDefinition> { recipe }, 1);
        var quests = new QuestGuideService(x => x, index);
        var world = new GameSnapshot { gameStarted = true, language = "en", zone = "yard" };
        var goal = new ResourceGoal { id = "goal", item = "board", recipe = "boards", quantity = 10, zone = "yard" };
        var result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.batches == 3 && result.produced == 12 && result.rows.Single().required == 6, "round up result quantity to full batches");
        world.inventory.Add(Part("wood", 3));
        result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.rows.Single().Missing == 3 && result.wanted.Contains("wood"), "partial transfer retains highlight");
        world.inventory[0].count = 6;
        result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.wanted.Count == 0 && result.status == "goals.craft" && !result.completed, "materials ready does not complete goal");
        world.inventory.Clear();
        world.stores.Add(new Store { id = "chest", zoneId = "yard", items = new List<ItemAmount> { Part("wood", 9), Part("board", 4) } });
        result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.batches == 2 && result.rows.First().item == "board" && result.rows.First().required == 4, "stored result replaces work with pickup");
        Check(result.IngredientsForHud(true).Single() == result.rows.Last(),
            "a partially stocked output is a collection action and never appears as its own ingredient");
        Check(result.rows.Last().carried == 0 && result.rows.Last().inZone == 9 && result.rows.Last().stored == 9, "zone stock is separate and not counted twice");
        world.zone = "cellar";
        Check(ResourceGoals.Calculate(goal, world, index, quests).rows.Last().inZone == 9 && goal.zone == "yard", "moving player does not retarget construction zone");
        world.inventory.Add(Part("board", 10));
        result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.status == "goals.ready" && result.outputReady && result.rows.Count == 0,
            "owned result is shown once in the header without an ingredient row");
        goal.completed = true; world.inventory.Clear();
        Check(ResourceGoals.Calculate(goal, world, index, quests).status == "goals.complete", "manual completion survives material consumption");
        goal.completed = false; recipe.uncertain = true;
        Check(ResourceGoals.Calculate(goal, world, index, quests).uncertain, "random yield does not claim exact readiness");
        recipe.uncertain = false;
        var construction = Recipe("build:table", "build:table", 1, Part("wood", 5));
        construction.building = true; construction.buildZones.Add("cellar");
        index.Refresh(new List<RecipeDefinition> { recipe, construction }, 3);
        result = ResourceGoals.Calculate(new ResourceGoal { item = "build:table", recipe = "build:table", quantity = 2, zone = "cellar" }, world, index, quests);
        Check(result.batches == 2 && result.rows.Single().required == 10, "construction quantity counts direct materials without a fabricated finished item");
        Check(result.CountLabel("en") == "0 / 1",
            "a building counts its prepared material types, not finished workstations");
        var many = Enumerable.Range(1, 8).Select(i => Part("input_" + i, 1)).ToArray();
        var assembly = Recipe("assembly", "kit", 1, many);
        var component = Recipe("component", "input_1", 1, Part("sub_input", 1));
        index.Refresh(new List<RecipeDefinition> { assembly, component }, 4);
        var kit = new ResourceGoal { item = "kit", recipe = "assembly", quantity = 1 };
        result = ResourceGoals.Calculate(kit, world, index, quests);
        Check(result.focusedStep == null && result.IngredientsForHud(true).Select(row => row.item)
            .SequenceEqual(many.Select(part => part.id)), "all eight direct materials appear in recipe order without opening a subrecipe");
        var catalyst = Recipe("meat", "packet", 1, Part("stamp", 1), Part("meat", 1)); catalyst.output.Add(Part("stamp", 1));
        var any = Part("beer:1", 1); any.acceptedItems = new List<string> { "beer:2" };
        var qualities = Recipe("quality", "dish", 1, any, Part("beer:2", 1));
        index.Refresh(new List<RecipeDefinition> { recipe, catalyst, qualities }, 2);
        world.stores.Clear(); world.inventory.Add(Part("beer:2", 1));
        result = ResourceGoals.Calculate(new ResourceGoal { item = "dish", recipe = "quality" }, world, index, quests);
        Check(result.rows.Sum(r => r.carried) == 1 && result.rows.Sum(r => r.Missing) == 1, "one quality stack cannot cover two requirements");
        result = ResourceGoals.Calculate(new ResourceGoal { item = "packet", recipe = "meat", quantity = 5 }, world, index, quests);
        Check(result.rows.First(r => r.item == "stamp").required == 1 && result.rows.First(r => r.item == "meat").required == 5, "reuse catalyst between batches");
        var groupedBeer = Recipe("brew", "cup_beer", 10, Part("water", 50));
        groupedBeer.uncertain = true;
        groupedBeer.output[0].acceptedItems = new List<string> { "cup_beer:1", "cup_beer:2", "cup_beer:3" };
        var beerIndex = new RecipeIndex(); beerIndex.Refresh(new List<RecipeDefinition> { groupedBeer }, 1);
        var beerWorld = new GameSnapshot { gameStarted = true };
        beerWorld.stores.Add(new Store { items = new List<ItemAmount> { Part("cup_beer:2", 10) } });
        var beerGoal = new ResourceGoal { item = "cup_beer", recipe = "brew", quantity = 1 };
        result = ResourceGoals.Calculate(beerGoal, beerWorld, beerIndex, quests);
        Check(result.status == "goals.collect" && result.rows.Single().stored == 10 && result.wanted.Contains("cup_beer:2"), "generic output offers stored quality variants even when crafting yield is uncertain");
        beerWorld.inventory.Add(Part("cup_beer:3", 1));
        Check(ResourceGoals.Calculate(beerGoal, beerWorld, beerIndex, quests).status == "goals.ready", "generic output accepts a carried quality variant");
        world.tasks.Add(new TaskInfo { id = QuestKnowledge.Gerry, npc = "player", state = "Visible" });
        goal = new ResourceGoal { id = "quest", task = QuestKnowledge.Gerry };
        Check(ResourceGoals.Calculate(goal, world, index, quests).rows.Count == 0, "optional future preparation is not silently tracked");
        Check(ResourceGoals.CalculateSummary(goal, world, index, quests).CountLabel("en") == null,
            "a conversation goal has no preparation counter until the journal unlocks its requirements");
        world.tasks.Add(new TaskInfo { id = QuestKnowledge.GerryFollowUp, npc = "crafting_skull_3", state = "Visible" });
        result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.rows.Count == 2 && result.rows.Any(r => r.item == "sand_river") && result.questAction == null,
            "full stage requirements even before first item obtained");
        world.inventory.Add(Part("cup_beer:2", 1)); world.inventory.Add(Part("sand_river", 1));
        result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.rows.First(r => r.item == "cup_beer:1").carried == 0, "quest requires exact bronze quality");
        Check(ResourceGoals.CalculateSummary(goal, world, index, quests).CountLabel("en") == "1 / 2",
            "an inactive delivery goal counts the prepared sand but not beer of the wrong quality");
        world.inventory.Add(Part("cup_beer:1", 1));
        // An inventory update produces a new snapshot and invalidates the quest card cache.
        world = new GameSnapshot { gameStarted = true, language = world.language, zone = world.zone,
            inventory = world.inventory, tasks = world.tasks, stores = world.stores };
        result = ResourceGoals.Calculate(goal, world, index, quests);
        Check(result.status == "goals.deliver" && !result.completed && result.rows.Count == 2 &&
            result.questAction == ModText.Get("quests.gerryReturn", "en"), "possessions preserve material rows and show the return action");
        world.tasks[0].state = "Complete";
        Check(ResourceGoals.Calculate(goal, world, index, quests).completed, "journal completion proves hand-in");
        var root = Path.Combine(Path.GetTempPath(), "Goals-" + Guid.NewGuid().ToString("N"));
        CheckBudgetStock(Path.Combine(root, "budget-stock"));
        CheckRosePin(root, index, quests);
        CheckQuestGoalTitles(root, index);
        CheckTrackedQuestPreparation(root, index);
        CheckProductionGoals(root);
        CheckGoalListAndStationMarks(root);
        var session = new AssistantSession(root, null);
        Check(!session.GoalsExpanded, "goals management is collapsed by default");
        session.BindWorld(true, root, "1", 42);
        session.RefreshGoals(world, index);
        session.PinRecipe(recipe, "board", 10, "yard");
        var first = session.ActiveGoal.id;
        session.PinRecipe(catalyst, "packet", 5, null);
        Check(session.ResourceGoals.Count() == 2 && session.ActiveGoal.id != first, "new pin active and earlier pin preserved");
        session.ActivateGoal(first);
        Check(session.GoalHud.collapsed && session.ResourceGoals.All(g => !g.hiddenFromHud),
            "new goals are pinned together and start compact");
        var other = session.ResourceGoals.Single(g => g.id != first);
        session.SetGoalPinned(first, false);
        session.ActivateGoal(other.id);
        Check(session.ResourceGoals.Single(g => g.id == first).hiddenFromHud && !other.hiddenFromHud,
            "opening another goal preserves independent pins");
        var reloaded = new AssistantSession(root, null);
        reloaded.BindWorld(true, root, "1", 42);
        Check(reloaded.ResourceGoals.Count() == 2 && reloaded.ResourceGoals.Single(g => g.id == first).hiddenFromHud,
            "unpinned goal survives a cold reload in the notebook");
        session.ActivateGoal(first);
        session.SetGoalPinned(first, true);
        Check(session.ActiveGoal.quantity == 10 && session.ActiveGoal.zone == "yard", "switch restores quantity recipe and zone");
        session.Visible = false;
        Check(session.GoalHud.visible && session.GoalProgress != null, "hiding notebook preserves HUD and active calculation");
        session.OpenGoals();
        Check(session.Visible && session.ActiveTab == 0 && session.GoalsExpanded, "HUD navigation opens and expands goal management");
        session.ActiveTab = 2;
        session.GoalsExpanded = false;
        session.OpenGoalItem("beer:1", true, new[] { "beer:1", "beer:2" });
        var stockPanel = (IInventoryPanelState)session;
        Check(stockPanel.AcceptedItems.Contains("beer:2"), "stock navigation preserves accepted qualities");
        stockPanel.BackFromStock(world);
        Check(session.ActiveTab == 0 && session.GoalsExpanded && session.ActiveGoal.id == first,
            "stock opened from a resource goal returns to that goal even when the recipe tab was active");
        session.OpenGoalOrigin();
        Check(((IRecipesPanelState)session).Browser.page.recipe == recipe.id, "opening goal origin preserves selected recipe");
        session.ClearGoalSnapshot();
        Check(session.GoalProgress == null && !session.GoalWants("wood"), "collector failure clears automatic highlighting");
        session.RefreshGoals(world, index);
        session.Document.markedContainer = new KeeperPlanState.Marker { id = "manual", item = "wood" };
        session.CompleteGoal(first, true);
        Check(session.Document.markedContainer.id == "manual" && !session.GoalWants("wood"), "completion preserves manual marker");
        session.CompleteGoal(first, false); session.SetGoalQuantity(first, 8);
        var restored = new AssistantSession(root, null); restored.BindWorld(true, root, "1", 42);
        Check(restored.ActiveGoal.quantity == 8 && restored.ResourceGoals.Count() == 2, "cold load retains goals and active selection");
        session.PinQuest(QuestKnowledge.Gerry);
        session.RefreshGoals(world, index);
        Check(session.ActiveGoal.completed, "quest goal auto-completes from journal");
        session.BindWorld(true, root, "2", 42);
        Check(session.ActiveGoal == null && session.GoalProgress == null && !session.GoalWants("wood"), "world switch clears old progress and highlight");
        world.tasks[0].state = "Visible";
        world.tasks.RemoveAll(t => t.id == QuestKnowledge.GerryFollowUp);
        session.Document.favorites.Add(QuestKnowledge.Gerry);
        session.Document.favorites.Add(QuestKnowledge.Gerry);
        session.RefreshGoals(world, index);
        Check(session.Document.favorites.Count == 0 && session.ResourceGoals.Count() == 1 &&
            session.GoalProgress.questAction == ModText.Get("quests.gerryTalk", world.language),
            "legacy pins merge into a single active conversation goal with the card's action");
        ((IQuestPanelState)session).ToggleFavorite(QuestKnowledge.Gerry);
        var migrated = new AssistantSession(root, null);
        migrated.BindWorld(true, root, "2", 42);
        migrated.RefreshGoals(world, index);
        Check(!migrated.ResourceGoals.Any(), "untracked migrated quest stays removed after reload");
        var legacy = JsonConvert.DeserializeObject<KeeperPlanState.Document>("{\"schemaVersion\":1}"); KeeperPlanState.Validate(legacy);
        Check(legacy.resourceGoals.Count == 0, "existing document loads with empty resource goals");

        // Station availability follows the zone plus additional_worldzone_inventories,
        // while the goal counter remains backpack-only.
        var stove = Recipe("stove", "dish", 1, Part("peat", 2));
        stove.stations.Add("stove_1");
        var stationIndex = new RecipeIndex(); stationIndex.Refresh(new List<RecipeDefinition> { stove }, 1);
        var stationWorld = new GameSnapshot { gameStarted = true, language = "en" };
        stationWorld.stationLocations.Add(new StationLocation { id = "27", objId = "stove_1", zoneId = "yard", additionalZoneIds = new List<string> { "cellar" } });
        stationWorld.stores.Add(new Store { id = "chest_yard", zoneId = "yard", zone = "Yard", name = "Chest", items = new List<ItemAmount> { Part("peat", 1) } });
        stationWorld.stores.Add(new Store { id = "chest_cellar", zoneId = "cellar", zone = "Cellar", name = "Box", items = new List<ItemAmount> { Part("peat", 1) } });
        var stationGoal = new ResourceGoal { id = "station", item = "dish", recipe = "stove", quantity = 1 };
        result = ResourceGoals.Calculate(stationGoal, stationWorld, stationIndex, quests);
        var peat = result.rows.Single(r => r.item == "peat");
        Check(peat.stationConfirmed && peat.station == 2 && result.status == "goals.craft", "station sees its zone and additional zones");
        Check(peat.sources.Count == 2 && peat.sources.Sum(s => s.count) == 2, "ingredient sources keep both chests");
        stationWorld.inventory.Add(Part("peat", 1));
        stationWorld.stationBagInventory = new Dictionary<string, Dictionary<string, long>>
        {
            { "yard", new Dictionary<string, long> { { "peat", 4 } } },
            { "cellar", new Dictionary<string, long> { { "peat", 8 } } },
            { "far", new Dictionary<string, long> { { "peat", 16 } } }
        };
        peat = ResourceGoals.Calculate(stationGoal, stationWorld, stationIndex, quests).rows.Single();
        Check(peat.carried == 1 && peat.station == 15 && peat.stored == 2 && peat.sources.Sum(s => s.count) == 2,
            "station adds only its own and linked chest bag contents without changing other stock counters");
        stationGoal.quantity = 10;
        peat = ResourceGoals.Calculate(stationGoal, stationWorld, stationIndex, quests).rows.Single();
        Check(peat.required == 20 && peat.PickupRemaining == 5 && peat.ToCraft == 5,
            "a partial supply in local bags reduces both the quantity to fetch and the missing recipe batch");
        stationWorld.inventory.Clear();
        stationWorld.stationBagInventory = null;
        stationWorld.stores[0].items.Add(Part("dish", 1));
        stationGoal.quantity = 2;
        result = ResourceGoals.Calculate(stationGoal, stationWorld, stationIndex, quests);
        Check(result.canMarkStation && result.craftStation.id == "27" && result.remaining == 1 && result.rows.Any(r => r.pickup),
            "ready station can be marked while finished output still waits in storage");
        stationWorld.stores[1].zoneId = "far";
        result = ResourceGoals.Calculate(stationGoal, stationWorld, stationIndex, quests);
        peat = result.rows.Single(r => r.item == "peat");
        Check(peat.stationConfirmed && peat.station == 1 && result.status == "goals.collect", "foreign zone is not claimed as station stock");
        Check(result.canMarkStation && !result.stationReady && result.craftStation.id == "27",
            "the player can mark the known station while still gathering its ingredients");
        stationWorld.stationLocations.Add(new StationLocation { objId = "stove_1", zoneId = "far" });
        Check(!ResourceGoals.Calculate(stationGoal, stationWorld, stationIndex, quests).rows.Single(r => r.item == "peat").stationConfirmed,
            "two station zones are ambiguous");

        // Output sources and the pickup amount are separate from carried progress.
        var outputWorld = new GameSnapshot { gameStarted = true, language = "en" };
        outputWorld.stores.Add(new Store { id = "a", zoneId = "yard", zone = "Yard", name = "Chest", items = new List<ItemAmount> { Part("board", 7) } });
        outputWorld.stores.Add(new Store { id = "b", zoneId = "house", zone = "House", name = "Box", items = new List<ItemAmount> { Part("board", 7) } });
        var outputGoal = new ResourceGoal { id = "output", item = "board", recipe = "boards", quantity = 15 };
        result = ResourceGoals.Calculate(outputGoal, outputWorld, index, quests);
        var pickup = result.rows.Single(r => r.pickup);
        Check(result.carried == 0 && pickup.Missing == 14 && pickup.sources.Count == 2 && result.remaining == 1,
            "two output chests produce one pickup amount and one craft remainder");
        var finishedWorld = new GameSnapshot { gameStarted = true };
        var finishedGoal = new ResourceGoal { item = "board", recipe = "boards", quantity = 109 };
        result = ResourceGoals.Calculate(finishedGoal, finishedWorld, index, quests);
        Check(result.countsOutputStock && result.AvailableOutput == 0 && result.remaining == 109 &&
            !result.rows.Any(r => r.pickup), "empty stock leaves only the craft remainder");
        var inChest = Part("board", 39);
        var inBag = Part("board", 0);
        finishedWorld.stores.Add(new Store { items = new List<ItemAmount> { inChest } });
        finishedWorld.inventory.Add(inBag);
        result = ResourceGoals.Calculate(finishedGoal, finishedWorld, index, quests);
        Check(result.AvailableOutput == 39 && result.remaining == 70 && !result.outputReady, "39 available out of 109 leaves 70 to craft");
        inChest.count = 27; inBag.count = 12;
        result = ResourceGoals.Calculate(finishedGoal, finishedWorld, index, quests);
        Check(result.AvailableOutput == 39 && result.rows.Single(r => r.pickup).Missing == 27 && result.remaining == 70,
            "moving output to the backpack preserves total availability and the craft remainder");
        inChest.count = 120;
        result = ResourceGoals.Calculate(finishedGoal, finishedWorld, index, quests);
        Check(result.AvailableOutput == 109 && !result.outputReady && result.remaining == 0 &&
            result.rows.Single().pickup && result.rows[0].Missing == 97, "enough in storage requests only the missing pickup and no ingredients");
        Check(result.ReadyInStorage == result.rows[0], "the HUD can offer one storage action for the finished product");
        inBag.count = 109; inChest.count = 0;
        result = ResourceGoals.Calculate(finishedGoal, finishedWorld, index, quests);
        Check(result.AvailableOutput == 109 && result.outputReady && result.rows.Count == 0 && result.ReadyInStorage == null,
            "the completion mark requires the output in the backpack and clears the storage action");

        // A tracked step is a selected ingredient recipe with its own quantity.
        var extract = Recipe("extract", "life_extract", 1, Part("yellow_flower", 1));
        var flavor = Recipe("flavor", "flavor_enhancer", 1, Part("ash", 1), Part("life_extract", 1));
        var amplifier = Recipe("amp", "amplifier", 1, Part("life_extract", 1));
        var fertilizer = Recipe("fert", "fertilizer_2", 5, Part("amplifier", 1), Part("peat", 5));
        var stepIndex = new RecipeIndex(); stepIndex.Refresh(new List<RecipeDefinition> { extract, flavor, amplifier, fertilizer }, 1);
        var batchRecipe = Recipe("fert_ii", "fertilizer_ii", 10, Part("flavor_enhancer", 2), Part("peat", 10));
        batchRecipe.stations.Add("church_bench");
        var batchIndex = new RecipeIndex(); batchIndex.Refresh(new List<RecipeDefinition> { batchRecipe, flavor, extract }, 1);
        var batchWorld = new GameSnapshot { gameStarted = true };
        batchWorld.stationLocations.Add(new StationLocation { id = "bench", objId = "church_bench", zoneId = "lab" });
        var localStock = Part("flavor_enhancer", 12);
        var carriedStock = Part("flavor_enhancer", 0);
        batchWorld.inventory.AddRange(new[] { carriedStock, Part("life_extract", 2) });
        batchWorld.stores.Add(new Store { zoneId = "lab", items = new List<ItemAmount> { localStock, Part("fertilizer_ii", 39) } });
        var ashChest = new Store { zoneId = "yard", items = new List<ItemAmount> { Part("ash", 5) } };
        batchWorld.stores.Add(ashChest);
        var batchGoal = new ResourceGoal { item = "fertilizer_ii", recipe = "fert_ii", quantity = 109,
            stepItem = "flavor_enhancer", stepRecipe = "flavor", stepQuantity = 2 };
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(result.carried == 0 && result.AvailableOutput == 39 && result.required == 109 && result.remaining == 70,
            "tracking the enhancer keeps the stored fertilizer in the root counter");
        Check(result.focusedStep.title == "flavor_enhancer" && result.focusedStep.StepQuantity == 2 &&
            result.stepAction.kind == "pickup" && result.stepAction.item == "ash" &&
            result.stepAction.required == 2 && result.stepAction.carried == 0 && result.stepAction.stored == 5,
            "the tracked recipe identifies two enhancers and the separate pickup identifies two ash");

        batchWorld.stores.Remove(ashChest);
        batchWorld.inventory.Add(Part("ash", 2));
        batchGoal.quantity = 100;
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(result.remaining == 61 && result.stepAction.kind == "craft" && result.stepAction.carried == 12 &&
            result.stepAction.required == 14 && result.step.remaining == 2, "craft only the shortage for the remaining parent batches");
        localStock.count -= 2; carriedStock.count += 2;
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(result.stepAction.kind == "craft" && result.stepAction.carried == 12 && result.step.remaining == 2,
            "transferring existing units from the station chest does not complete a step");
        carriedStock.count++;
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(result.stepAction.carried == 13 && result.step.remaining == 1 &&
            result.step.rows.Single(r => r.item == "ash").required == 1, "one new unit reduces the actual production batch");
        batchWorld.stores.Add(new Store { name = "Garden chest", zoneId = "garden", items = new List<ItemAmount> { Part("flavor_enhancer", 1) } });
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(!result.step.outputReady && result.stepAction.kind == "pickup" && result.stepAction.carried == 13 &&
            result.stepAction.stored == 1 && result.stepAction.sources.Single().label == "Garden chest",
            "off-site output must reach the parent station; only the remote source is offered");
        batchWorld.stores.RemoveAt(1);
        localStock.count++;
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(result.step.outputReady && result.stepAction == null && result.wanted.Contains("peat") &&
            !result.wanted.Contains("flavor_enhancer"), "fourteen available at the parent station return focus to fertilizer");
        batchGoal.stepParentItem = batchGoal.stepItem; batchGoal.stepParentRecipe = batchGoal.stepRecipe;
        batchGoal.stepParentQuantity = 2;
        batchGoal.stepItem = "life_extract"; batchGoal.stepRecipe = "extract";
        batchWorld.inventory.RemoveAll(i => i.id == "life_extract");
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(result.stepAction == null && result.wanted.Contains("peat"), "consumed extract is not requested after the amplifier is ready");
        localStock.count--;
        result = ResourceGoals.Calculate(batchGoal, batchWorld, batchIndex, quests);
        Check(result.focusedStep.title == "life_extract" && result.focusedStep.StepQuantity == 1 &&
            result.stepAction.item == "yellow_flower" && result.stepAction.required == 1,
            "the nested recipe follows the parent's live deficit of one amplifier");
        Check(result.stepPurposeItem == "flavor_enhancer" && result.stepPurposeQuantity == 1,
            "the displayed purpose uses the remaining amplifier count at the destination station");

        var stepWorld = new GameSnapshot { gameStarted = true, language = "en" };
        var stepGoal = new ResourceGoal { id = "fert", item = "fertilizer_2", recipe = "fert", quantity = 10,
            stepItem = "life_extract", stepRecipe = "extract", stepQuantity = 2,
            stepParentItem = "flavor_enhancer", stepParentRecipe = "flavor", stepParentQuantity = 2 };
        result = ResourceGoals.Calculate(stepGoal, stepWorld, stepIndex, quests);
        Check(result.stepAction != null && result.stepAction.kind == "collect" && result.stepAction.item == "yellow_flower",
            "step shows the missing base ingredient");
        Check(result.wanted.Contains("yellow_flower") && !result.wanted.Contains("peat"), "step drives automatic highlighting");
        var finishedStack = Part("fertilizer_2", 10);
        stepWorld.inventory.Add(finishedStack);
        result = ResourceGoals.Calculate(stepGoal, stepWorld, stepIndex, quests);
        Check(result.outputReady && result.rows.Count == 0 && result.stepAction == null && result.wanted.Count == 0,
            "finished acquisition clears obsolete step and highlights");
        stepWorld.inventory.Remove(finishedStack);
        result = ResourceGoals.Calculate(stepGoal, stepWorld, stepIndex, quests);
        Check(!result.outputReady && result.wanted.Contains("yellow_flower"), "spent output restores the selected step");
        stepWorld.inventory.Add(Part("yellow_flower", 2));
        result = ResourceGoals.Calculate(stepGoal, stepWorld, stepIndex, quests);
        Check(result.stepAction.kind == "craft" && result.stepAction.item == "life_extract" && result.stepAction.required == 2,
            "collected ingredient switches the step to crafting");
        stepWorld.inventory.Add(Part("life_extract", 2));
        result = ResourceGoals.Calculate(stepGoal, stepWorld, stepIndex, quests);
        Check(result.step.outputReady && result.stepActionParent && result.stepAction.item == "ash" &&
            result.wanted.Contains("ash") && !result.wanted.Contains("peat") &&
            result.stepPurposeItem == "flavor_enhancer" && result.stepPurposeQuantity == 2,
            "finished step moves to the parent amplifier ingredients");
        stepWorld.inventory.Add(Part("ash", 2));
        result = ResourceGoals.Calculate(stepGoal, stepWorld, stepIndex, quests);
        Check(result.stepActionParent && result.stepAction.kind == "craft" && result.stepAction.item == "flavor_enhancer" &&
            result.stepPurposeItem == null,
            "parent materials switch to crafting the amplifier");
        stepWorld.inventory.Add(Part("flavor_enhancer", 2));
        result = ResourceGoals.Calculate(stepGoal, stepWorld, stepIndex, quests);
        Check(result.step.outputReady && result.stepAction == null && result.wanted.Contains("peat"),
            "finished parent returns the HUD to the root goal");

        var stepSession = new AssistantSession(root, null);
        stepSession.BindWorld(true, root, "3", 42);
        stepSession.RefreshGoals(stepWorld, stepIndex);
        stepSession.PinRecipe(fertilizer, "fertilizer_2", 10, null);
        stepSession.TrackGoalStep("life_extract", "extract", 2, "flavor_enhancer", "flavor", 2);
        Check(stepSession.ActiveGoal.stepItem == "life_extract" && stepSession.ActiveGoal.stepQuantity == 2 &&
            stepSession.ActiveGoal.stepParentItem == "flavor_enhancer", "step and parent are saved on the goal");
        stepWorld.inventory.RemoveAll(item => item.id == "flavor_enhancer");
        stepSession.RefreshGoals(stepWorld, stepIndex);
        Check(stepSession.IsGoalStepOpen && stepSession.GoalProgress.focusedStep.title == "flavor_enhancer",
            "the step view shows the parent when its nested ingredient is ready");
        stepSession.OpenGoalStepView(false);
        Check(!stepSession.IsGoalStepOpen && stepSession.ActiveGoal.HasStep(), "opening the goal overview preserves tracking");
        stepSession.CurrentList.y = 271;
        var overviewHandoff = new AssistantSession(root, stepSession.Capture());
        overviewHandoff.BindWorld(true, root, "3", 42);
        overviewHandoff.RefreshGoals(stepWorld, stepIndex);
        Check(!overviewHandoff.IsGoalStepOpen && overviewHandoff.CurrentList.y == 271, "reload preserves the visible overview and its position");
        stepSession.OpenGoalStepView(true);
        Check(stepSession.IsGoalStepOpen && stepSession.CurrentList != stepSession.State.now && stepSession.CurrentList.y == 0 &&
            stepSession.State.goalCard.y == 271 && stepSession.State.now.y == 0, "opening the tracked recipe preserves the dedicated goal page scroll independently of Now");
        stepSession.CurrentList.y = 87;
        stepSession.OpenTrackedRecipe();
        Check(stepSession.ActiveTab == 2 && stepSession.State.browser.page.recipe == "flavor" &&
            stepSession.State.browser.page.stepQuantity == 2, "the active step opens its selected recipe and quantity");
        ((IRecipesPanelState)stepSession).BackRecipe(stepWorld);
        Check(stepSession.ActiveTab == 0 && stepSession.IsGoalStepOpen && stepSession.CurrentList.y == 87,
            "leaving the selected recipe returns to the same position in the step");
        stepSession.OpenGoalItem("ash", true);
        ((IInventoryPanelState)stepSession).BackFromStock(stepWorld);
        Check(stepSession.IsGoalStepOpen && stepSession.CurrentList.y == 87, "return from ash storage preserves the tracked recipe scroll");
        stepSession.OpenGoalStepView(false);
        Check(stepSession.CurrentList.y == 271, "the named back link restores the scrolled fertilizer overview");
        stepSession.OpenGoalItem("flavor_enhancer", false, null, 2);
        Check(stepSession.State.browser.page.stepGoalId == stepSession.ActiveGoal.id && stepSession.State.browser.page.stepQuantity == 2,
            "recipe navigation carries the missing quantity");
        stepSession.State.settings.panelScale = 1.5f;
        stepSession.CurrentList.y = 120;
        ((IRecipesPanelState)stepSession).OpenRecipe("life_extract", true, 2, "flavor_enhancer", "flavor", 2);
        Check(stepSession.CurrentList.y == 0, "a child recipe starts at its own heading");
        Check(stepSession.State.browser.page.stepGoalId == stepSession.ActiveGoal.id &&
            stepSession.State.browser.page.stepQuantity == 2 &&
            stepSession.State.browser.page.stepParentItem == "flavor_enhancer",
            "nested ingredient keeps the goal and parent step context");
        stepSession.State.settings.panelScale = 2;
        ((IRecipesPanelState)stepSession).BackRecipe(stepWorld);
        Check(stepSession.CurrentList.y == 160 && stepSession.State.browser.page.item == "flavor_enhancer",
            "back from a nested ingredient restores the same recipe position at the new scale");
        stepSession.OpenStock("ash");
        stepSession.OpenStockItem("ash");
        ((IRecipesPanelState)stepSession).BackRecipe(stepWorld);
        ((IInventoryPanelState)stepSession).BackFromStock(stepWorld);
        Check(stepSession.ActiveTab == 2 && ((IRecipesPanelState)stepSession).HasReturnGoal && stepSession.CurrentList.y == 160,
            "opening an item from a recipe's stock list preserves its route back to the goal");
        ((IRecipesPanelState)stepSession).BackRecipe(stepWorld);
        Check(stepSession.ActiveTab == 0 && stepSession.GoalsExpanded && stepSession.CurrentList.y == 271,
            "back from a recipe restores the expanded goal card and its position");
        stepSession.OpenGoalItem("flavor_enhancer", false);
        Check(stepSession.ActiveTab == 2 && stepSession.State.browser.page.item == "flavor_enhancer" &&
            stepSession.State.browser.page.stepGoalId == null, "a collected ingredient opens for inspection");
        ((IRecipesPanelState)stepSession).BackRecipe(stepWorld);
        Check(stepSession.ActiveTab == 0 && stepSession.GoalsExpanded && stepSession.ActiveGoal.stepItem == "life_extract",
            "back from a collected ingredient preserves the tracked step");
        var stepReloaded = new AssistantSession(root, null); stepReloaded.BindWorld(true, root, "3", 42);
        Check(stepReloaded.ActiveGoal.stepRecipe == "extract" && stepReloaded.ActiveGoal.stepQuantity == 2 &&
            stepReloaded.ActiveGoal.stepParentRecipe == "flavor", "step and parent survive a cold reload");
        stepReloaded.ClearGoalStep();
        Check(!stepReloaded.ActiveGoal.HasStep() && !stepReloaded.ActiveGoal.HasStepParent(), "stop tracking clears the step and its parent");

        CheckPickupTracking(root);
        CheckNestedPickupTracking(root);
        Console.WriteLine(checks + " goal assertions passed");
    }

    static void CheckPickupTracking(string root)
    {
        var fertilizer = Recipe("blend", "fertilizer_ii", 10, Part("flavor_enhancer", 2), Part("peat", 10), Part("water", 1));
        fertilizer.stations.Add("church_bench");
        var flavor = Recipe("flavor", "flavor_enhancer", 1, Part("ash", 1), Part("life_extract", 1));
        var alternateFlavor = Recipe("flavor_alternate", "flavor_enhancer", 1, Part("water", 2));
        var extract = Recipe("extract", "life_extract", 1, Part("yellow_flower", 1));
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { fertilizer, flavor, alternateFlavor, extract }, 1);
        var world = new GameSnapshot { gameStarted = true };
        var station = new StationLocation { id = "bench", objId = "church_bench", zoneId = "lab" };
        world.stationLocations.Add(station);
        var labPeat = Part("peat", 5);
        var gardenPeat = Part("peat", 60);
        var bagPeat = Part("peat", 0);
        world.inventory.AddRange(new[] { bagPeat, Part("life_extract", 2) });
        var labStock = new Store { id = "lab-box", zone = "Lab", zoneId = "lab", items = new List<ItemAmount> { labPeat, Part("flavor_enhancer", 12) } };
        var gardenStock = new Store { id = "garden-box", zone = "Garden", zoneId = "garden", items = new List<ItemAmount> { gardenPeat } };
        world.stores.AddRange(new[] { labStock, gardenStock });
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "pickup", 42);
        session.RefreshGoals(world, index);
        session.PinRecipe(fertilizer, "fertilizer_ii", 70, null);
        IGoalsPanelState goals = session;
        Func<GoalRequirement> enhancer = () => goals.GoalProgress.rows.Single(row => row.item == "flavor_enhancer");
        Func<GoalRequirement> peat = () => goals.GoalProgress.pickupRows.Single(row => row.item == "peat");
        Check(goals.ActiveGoal.pickupItems.Count == 0 && goals.GoalProgress.wanted.Contains("water"),
            "a goal without collection marks continues highlighting its missing ingredients");
        goals.ToggleGoalPickup("not_an_ingredient");
        goals.ToggleGoalPickup("peat");
        Check(goals.ActiveGoal.pickupItems.SequenceEqual(new[] { "peat" }) &&
            goals.GoalProgress.wanted.SetEquals(new[] { "peat" }) && peat().PickupRemaining == 65 &&
            peat().sources.Single(source => !source.availableAtStation).label == "Garden",
            "marked peat uses local station stock and highlights only the marked collection");
        var stock = (IInventoryPanelState)session;
        bool rootIngredient;
        goals.OpenGoalStepView(false);
        var overview = session.CurrentList;
        goals.OpenGoalItem("peat", true);
        Check(goals.GoalStockRequirement(out rootIngredient) == peat() && rootIngredient && stock.ReturnTab == 0 &&
            stock.ExpandedItem == "peat", "the target stock screen opens on the live root ingredient");
        var stockHandoff = new AssistantSession(root, session.Capture());
        stockHandoff.BindWorld(true, root, "pickup", 42);
        stockHandoff.RefreshGoals(world, index);
        Check(stockHandoff.GoalStockRequirement(out rootIngredient).PickupRemaining == 65 && rootIngredient &&
            stockHandoff.ActiveTab == 3, "the target stock context survives a runtime handoff");
        stock.ToggleMarker(labStock);
        stock.ToggleMarker(gardenStock);
        Check(stock.IsMarked(gardenStock) && !stock.IsMarked(labStock), "both local and remote stock can be marked from the target screen");
        session.OpenStockItem("peat");
        session.ViewItemStock("peat");
        Check(goals.GoalStockRequirement(out rootIngredient) == null, "ordinary stock opened from the recipe does not inherit the goal context");
        stock.BackFromStock(world);
        ((IRecipesPanelState)session).BackRecipe(world);
        Check(goals.GoalStockRequirement(out rootIngredient) == peat() && rootIngredient,
            "returning from the recipe restores the target stock context");
        stock.BackFromStock(world);
        Check(session.CurrentList == overview && !goals.IsGoalStepOpen, "returning from root ingredient stock restores the goal overview");
        goals.OpenGoalItem("fertilizer_ii", true, parent: goals.GoalProgress);
        Check(goals.GoalStockRequirement(out rootIngredient) == null && stock.ExactFilter == "fertilizer_ii",
            "finished output uses the standard stock screen");
        stock.BackFromStock(world);
        Check(enhancer().ToCraft == 2 && goals.GetGoalIngredientRecipe(enhancer()) == flavor &&
            goals.GetGoalIngredientRecipe(peat()) == null, "the direct recipe toggle uses a craftable ingredient's world shortage");
        session.SelectItem("flavor_enhancer", recipeId: alternateFlavor.id);
        Check(goals.GetGoalIngredientRecipe(enhancer()) == alternateFlavor, "an explicit eligible method overrides the default");
        session.SelectItem("flavor_enhancer");
        var gardenEnhancer = Part("flavor_enhancer", 2);
        world.stores[1].items.Add(gardenEnhancer);
        session.RefreshGoals(world, index);
        goals.ToggleGoalIngredientRecipe(enhancer());
        Check(!goals.ActiveGoal.HasStep() && enhancer().ToCraft == 0, "remote finished ingredients remove the production deficit");
        world.stores[1].items.Remove(gardenEnhancer);
        session.RefreshGoals(world, index);
        goals.ToggleGoalPickup("flavor_enhancer");
        Check(!goals.ActiveGoal.HasStep() && goals.OffersIngredientRecipe(enhancer(), true) &&
            !goals.OffersIngredientRecipe(peat(), true), "an existing pickup mark offers the recipe when there are no finished units to collect");
        goals.OpenGoalItem(enhancer().item, false, enhancer().accepted, (int)enhancer().ToCraft, goals.GoalProgress);
        var markedRecipe = ((IRecipesPanelState)session).Browser.page;
        Check(markedRecipe.stepGoalId == goals.ActiveGoal.id && markedRecipe.stepQuantity == 2,
            "opening the recipe for a marked empty ingredient preserves the parent goal and the two-unit deficit");
        ((IRecipesPanelState)session).BackRecipe(world);
        goals.ToggleGoalPickup("flavor_enhancer");
        goals.ToggleGoalIngredientRecipe(enhancer());
        Check(goals.ActiveGoal.stepQuantity == 2 && goals.GoalProgress.stepAction.item == "ash" &&
            goals.GoalProgress.wanted.SetEquals(new[] { "peat", "ash" }), "ash and peat branches highlight together without adding water");

        goals.ToggleGoalPickup("flavor_enhancer");
        Check(!goals.GoalProgress.SeparatePickupAmount(goals.GoalProgress, enhancer()).HasValue &&
            goals.GoalProgress.SeparatePickupAmount(goals.GoalProgress, peat()) == 65,
            "the enhancer recipe covers both missing units while peat keeps an independent collection row");
        gardenEnhancer.count = 1;
        gardenStock.items.Add(gardenEnhancer);
        session.RefreshGoals(world, index);
        Check(!goals.OffersIngredientRecipe(enhancer(), true) && goals.GoalProgress.SeparatePickupAmount(goals.GoalProgress, enhancer()) == 1 &&
            goals.GoalProgress.step.remaining == 1, "one finished remote enhancer can be collected while one still needs manufacturing");
        gardenEnhancer.count = 2;
        session.RefreshGoals(world, index);
        Check(!goals.GoalProgress.SeparatePickupAmount(goals.GoalProgress, enhancer()).HasValue &&
            goals.GoalProgress.step.remaining == 0 && goals.GoalProgress.stepAction.kind == "pickup",
            "when both enhancers are already in storage their recipe has one collection action");
        gardenStock.items.Remove(gardenEnhancer);
        session.RefreshGoals(world, index);
        goals.ToggleGoalPickup("flavor_enhancer");

        gardenPeat.count -= 10;
        bagPeat.count += 10;
        session.RefreshGoals(world, index);
        Check(peat().PickupRemaining == 55 && peat().station == 15 && peat().stored == 55 &&
            peat().sources.Single(source => !source.availableAtStation).count == 50,
            "moving ten peat from the garden leaves 55 to gather with five in the lab");
        labPeat.count -= 3;
        bagPeat.count += 3;
        session.RefreshGoals(world, index);
        Check(peat().PickupRemaining == 55 && peat().station == 15 && peat().stored == 52,
            "moving peat from the destination chest leaves locally available stock unchanged");
        world.stationLocations.Clear();
        session.RefreshGoals(world, index);
        Check(!peat().stationConfirmed && peat().PickupRemaining == 57 &&
            peat().sources.All(source => !source.availableAtStation),
            "an unconfirmed station counts only known backpack stock for collection");
        world.stationLocations.Add(station);
        world.inventory.RemoveAll(item => item.id == "life_extract");
        session.RefreshGoals(world, index);
        goals.ToggleGoalIngredientRecipe(goals.GoalProgress.step.rows.Single(row => row.item == "life_extract"));
        Check(goals.GoalProgress.stepAction.item == "yellow_flower" && goals.GoalProgress.focusedStep.title == "life_extract" &&
            goals.GoalProgress.stepParent.title == "flavor_enhancer" && goals.GoalProgress.wanted.Contains("peat"),
            "the nested flower, extract and enhancer chain keeps the parallel collection mark");
        goals.OpenGoalStepView(true, true);
        var parentView = session.CurrentList;
        goals.OpenGoalItem("ash", true);
        Check(goals.GoalStockRequirement(out rootIngredient) == goals.GoalProgress.stepParent.rows.Single(row => row.item == "ash") &&
            !rootIngredient, "ash stock resolves the viewed parent recipe while the extract recipe is focused");
        stock.BackFromStock(world);
        Check(session.CurrentList == parentView && goals.IsGoalStepOpen && goals.ViewedGoalRecipe == goals.GoalProgress.stepParent,
            "returning from ash stock restores the selected recipe card");

        string fertilizerGoal = goals.ActiveGoal.id;
        goals.PinRecipe(extract, "life_extract", 1, null);
        Check(goals.ActiveGoal.pickupItems.Count == 0 && !goals.ActiveGoal.HasStep(),
            "another goal does not inherit collection or recipe selections");
        goals.ActivateGoal(fertilizerGoal);
        session.BindWorld(true, root, "pickup-other", 42);
        Check(goals.GoalProgress == null && !session.GoalWants("peat"), "leaving a world clears collection highlights");

        var reloaded = new AssistantSession(root, null);
        reloaded.BindWorld(true, root, "pickup", 42);
        reloaded.RefreshGoals(world, index);
        goals = reloaded;
        Check(goals.ActiveGoal.pickupItems.SequenceEqual(new[] { "peat" }) && peat().PickupRemaining == 55 &&
            goals.ActiveGoal.HasStepParent() && goals.GoalProgress.stepAction.item == "yellow_flower",
            "cold reload restores both selections and recalculates the remaining collection from live stock");
        goals.ClearGoalStep(true);
        Check(goals.ActiveGoal.stepItem == "flavor_enhancer" && goals.ActiveGoal.stepQuantity == 2 &&
            !goals.ActiveGoal.HasStepParent() && goals.ActiveGoal.pickupItems.Contains("peat"),
            "clearing a nested recipe restores its parent without clearing the peat mark");
        goals.ToggleGoalIngredientRecipe(enhancer());
        Check(!goals.ActiveGoal.HasStep() && goals.GoalProgress.wanted.SetEquals(new[] { "peat" }),
            "clearing the root recipe keeps the independent collection mark");
        goals.ToggleGoalPickup("peat");
        Check(goals.ActiveGoal.pickupItems.Count == 0 && goals.GoalProgress.wanted.Contains("water"),
            "clearing the last collection mark restores the default goal highlighting");

        var old = JsonConvert.DeserializeObject<ResourceGoal>("{\"id\":\"older\",\"item\":\"fertilizer_ii\",\"recipe\":\"blend\"}");
        ResourceGoals.Validate(new List<ResourceGoal> { old });
        Check(old.pickupItems.Count == 0, "goals saved before collection marks open with an empty selection");
    }

    static void CheckNestedPickupTracking(string root)
    {
        var fertilizer = Recipe("blend", "fertilizer_ii", 10, Part("flavor_enhancer", 2), Part("yellow_flower", 1));
        var enhancer = Recipe("flavor", "flavor_enhancer", 1, Part("life_extract", 1), Part("ash", 1));
        var extract = Recipe("extract_flower", "life_extract", 2, Part("yellow_flower", 1));
        var alternate = Recipe("extract_alt", "life_extract", 2, Part("yellow_flower", 1));
        var flower = Recipe("grow_flower", "yellow_flower", 1, Part("seed_flower", 1));
        fertilizer.stations.Add("bench");
        enhancer.stations.Add("alchemy");
        extract.stations.Add("distiller");
        alternate.stations.Add("distiller");
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { fertilizer, enhancer, extract, alternate, flower }, 1);
        var world = new GameSnapshot { gameStarted = true };
        world.stationLocations.Add(new StationLocation { id = "bench", objId = "bench", zoneId = "lab" });
        world.stationLocations.Add(new StationLocation { id = "alchemy", objId = "alchemy", zoneId = "lab" });
        world.stationLocations.Add(new StationLocation { id = "distiller", objId = "distiller", zoneId = "cellar" });
        var localFlower = Part("yellow_flower", 1);
        world.stores.Add(new Store { zoneId = "lab", items = new List<ItemAmount> {
            Part("flavor_enhancer", 12), Part("life_extract", 16), Part("ash", 18) } });
        world.stores.Add(new Store { zoneId = "cellar", items = new List<ItemAmount> { localFlower } });
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "nested-pickup", 42);
        session.RefreshGoals(world, index);
        session.PinRecipe(fertilizer, "fertilizer_ii", 150, null);
        session.TrackGoalStep(extract.output[0].id, extract.id, 2, enhancer.output[0].id, enhancer.id, 18);
        var progress = session.GoalProgress;
        var step = progress.step;
        Check(step.remaining == 2 && step.rows.Single().PickupRemaining == 0 && step.rows.Single().station == 1 &&
            step.rows.Single().required == 1 && step.pickupRows.Count == 0 && step.IngredientsForHud(true).Single() == step.rows[0],
            "two extracts need one already local flower without an automatic collection action");
        session.ToggleGoalPickup(step, "yellow_flower");
        progress = session.GoalProgress;
        Check(progress.pickupRows.Count == 0 && progress.step.pickupRows.Single().PickupRemaining == 0 &&
            progress.step.pickupRows.Single().stationConfirmed && !progress.wanted.Contains("yellow_flower"),
            "a ready flower stays explicitly visible on the extract recipe without highlighting in the world");
        Check(progress.step.IngredientsForHud(true).Single().item == "yellow_flower" &&
            !progress.step.IngredientsForHud(false).Any(),
            "a tracked subrecipe follows the same collected-material filter as the root");
        var rootFlower = Part("yellow_flower", 15);
        world.stores[0].items.Add(rootFlower);
        session.RefreshGoals(world, index);
        session.ToggleGoalPickup("yellow_flower");
        Check(session.GoalProgress.IngredientsForHud(true).Select(row => row.item)
                .SequenceEqual(new[] { "flavor_enhancer", "yellow_flower" }) &&
            session.GoalProgress.IngredientsForHud(false).Single().item == "flavor_enhancer",
            "a saved selection of one ingredient never restricts the whole recipe to that ingredient");
        session.ToggleGoalPickup("yellow_flower");
        world.stores[0].items.Remove(rootFlower);
        session.RefreshGoals(world, index);
        progress = session.GoalProgress;
        session.OpenGoalStepView(true);
        var extractView = session.CurrentList;
        session.OpenGoalItem("yellow_flower", true, parent: progress.step);
        bool rootIngredient;
        Check(session.GoalStockRequirement(out rootIngredient) == progress.step.pickupRows.Single() && !rootIngredient,
            "nested flower stock resolves the extract requirement instead of its same-name root row");
        ((IInventoryPanelState)session).BackFromStock(world);
        Check(session.IsGoalStepOpen && session.CurrentList == extractView && session.ViewedGoalRecipe == progress.step,
            "return from flower stock restores the exact extract card");
        localFlower.count = 0;
        session.RefreshGoals(world, index);
        progress = session.GoalProgress;
        var missingFlower = progress.step.pickupRows.Single();
        Check(progress.stepAction.requirement == missingFlower && progress.step.IngredientsForHud(true).Single() == missingFlower &&
            progress.wanted.Contains("yellow_flower"), "explicitly marked flower replaces the automatic leaf for the same recipe row");
        Check(!session.CanTrackGoalIngredientRecipe(missingFlower) && session.GetGoalIngredientRecipe(missingFlower) == flower,
            "a craftable ingredient beyond the supported recipe depth remains independently collectable");
        session.ToggleGoalIngredientRecipe(missingFlower);
        session.OpenGoalItem("yellow_flower", false, craft: 1, parent: progress.step);
        Check(session.ActiveGoal.stepRecipe == extract.id && ((IRecipesPanelState)session).Browser.page.stepGoalId == null,
            "inspecting the deepest ingredient does not advertise an unavailable third recipe level");
        session.OpenGoalStepView(true);
        session.OpenTrackedRecipe();
        var recipes = (IRecipesPanelState)session;
        recipes.OpenRecipe("yellow_flower", true, 1, "life_extract", extract.id, 2);
        session.TrackGoalStep("yellow_flower", flower.id, 1, "life_extract", extract.id, 2);
        Check(recipes.Browser.page.stepGoalId == null && session.ActiveGoal.stepRecipe == extract.id,
            "the exact recipe view and tracking command also prevent dropping an ancestor at maximum depth");
        session.TrackGoalStep(alternate.output[0].id, alternate.id, 2, enhancer.output[0].id, enhancer.id, 18);
        Check(session.GoalProgress.step.pickupRows.Count == 0 && session.GoalProgress.step.IngredientsForHud(false).Single().item == "yellow_flower",
            "another method for the same extract does not inherit its collection marks");
        session.TrackGoalStep(extract.output[0].id, extract.id, 2, enhancer.output[0].id, enhancer.id, 18);
        session.ToggleGoalPickup("yellow_flower");
        session.ToggleGoalPickup(session.GoalProgress.stepParent, "ash");
        Check(session.GoalProgress.pickupRows.Single().required == 15 && session.GoalProgress.step.pickupRows.Single().required == 1 &&
            session.GoalProgress.stepParent.pickupRows.Single().PickupRemaining == 0,
            "same-name root and nested rows and a ready parent ingredient have separate marks and quantities");

        var reloaded = new AssistantSession(root, null);
        reloaded.BindWorld(true, root, "nested-pickup", 42);
        reloaded.RefreshGoals(world, index);
        Check(reloaded.GoalProgress.step.pickupRows.Single().item == "yellow_flower" &&
            reloaded.GoalProgress.pickupRows.Single().item == "yellow_flower" &&
            reloaded.GoalProgress.stepParent.pickupRows.Single().item == "ash", "cold reload preserves the marks on all three levels");
        reloaded.ToggleGoalPickup(reloaded.GoalProgress.step, "yellow_flower");
        Check(reloaded.GoalProgress.step.pickupRows.Count == 0 && reloaded.GoalProgress.pickupRows.Count == 1,
            "removing the nested mark leaves the root mark intact");

        reloaded.OpenGoalStepView(true);
        progress = reloaded.GoalProgress;
        var extractNeed = progress.stepParent.rows.Single(row => row.item == "life_extract");
        Check(progress.VisibleIngredientRecipe(progress.stepParent, extractNeed) == progress.step,
            "a deficient extract has a visible recipe branch in the parent card");
        world.stores[0].items.Add(Part("fertilizer_ii", 39));
        reloaded.RefreshGoals(world, index);
        reloaded.SetGoalQuantity(reloaded.ActiveGoal.id, 109);
        progress = reloaded.GoalProgress;
        extractNeed = progress.stepParent.rows.Single(row => row.item == "life_extract");
        Check(progress.step.outputReady && progress.focusedStep == progress.stepParent &&
            extractNeed.required == 2 && extractNeed.PickupRemaining == 0 &&
            progress.VisibleIngredientRecipe(progress.stepParent, extractNeed) == null &&
            !progress.stepParent.pickupRows.Contains(extractNeed) && reloaded.ActiveGoal.stepRecipe == extract.id,
            "a ready 2/2 extract stops showing as an active branch while keeping its selected recipe");
        reloaded.ToggleGoalPickup(progress.stepParent, extractNeed.item);
        progress = reloaded.GoalProgress;
        Check(progress.stepParent.IngredientsForHud(true).Single(row => row.item == "life_extract").PickupRemaining == 0 &&
            !progress.stepParent.IngredientsForHud(false).Any(row => row.item == "life_extract") &&
            reloaded.ActiveGoal.stepRecipe == extract.id && reloaded.ActiveGoal.stepParentRecipe == enhancer.id,
            "a legacy mark preserves the retained branch and respects the explicit collected-material filter");
        var enhancerView = reloaded.CurrentList;
        reloaded.OpenGoalItem("life_extract", true, parent: progress.stepParent);
        ((IInventoryPanelState)reloaded).BackFromStock(world);
        Check(reloaded.IsGoalStepOpen && reloaded.ViewedGoalRecipe == progress.stepParent && reloaded.CurrentList == enhancerView,
            "returning from ready extract stock keeps the current enhancer card");
    }

    static void CheckGoalListAndStationMarks(string root)
    {
        var cutlets = Recipe("cook", "cutlets", 4, Part("carrot", 2));
        cutlets.stations.Add("oven");
        cutlets.uncertain = cutlets.stationCostOnly = true;
        cutlets.stationResourceName = "Fuel";
        var ink = Recipe("ink_recipe", "ink", 5, Part("paint", 1));
        ink.output[0].acceptedItems = new List<string> { "ink:1" };
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { cutlets, ink }, 1);
        var world = new GameSnapshot { gameStarted = true, language = "ru" };
        world.stationLocations.Add(new StationLocation { id = "kitchen", objId = "oven", zoneId = "home" });
        world.inventory.Add(Part("ink", 1));
        var chest = new Store { zoneId = "home", items = new List<ItemAmount> { Part("carrot", 44), Part("ink:1", 2) } };
        world.stores.Add(chest);
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "goal-list", 42);
        session.RefreshGoals(world, index);
        session.PinRecipe(cutlets, "cutlets", 100, null, true);
        var batch = session.ActiveGoal;
        session.PinRecipe(ink, "ink", 10, null);
        var stock = session.ActiveGoal;
        session.RecordCraftOutput(new Dictionary<string, long> { { "cutlets", 20 } }, cutlets.id);
        session.RecordCraftOutput(new Dictionary<string, long>(), cutlets.id);
        Check(session.CraftCounts[cutlets.id] == 1, "one completion counts once regardless of batch yield");
        session.FlushUserState();
        var restoredCounts = new AssistantSession(root, null);
        restoredCounts.BindWorld(true, root, "goal-list", 42);
        Check(restoredCounts.CraftCounts[cutlets.id] == 1, "completion counts survive reload");
        restoredCounts.BindWorld(true, root, "other-crafts", 42);
        Check(restoredCounts.CraftCounts.Count == 0, "another save has its own recipe order");
        string crafted = "20 / 100";
        string have = "3 / 10";
        Check(session.ProgressForGoal(batch).CountLabel("ru") == crafted && session.GoalProgress.CountLabel("ru") == have &&
            session.ActiveGoal == stock, "opening the list reads an inactive batch and active stock without selecting the batch");
        session.ActivateGoal(batch.id);
        var p = session.GoalProgress;
        Check(session.ProgressForGoal(stock).CountLabel("ru") == have && p.CountLabel("ru") == crafted,
            "both counters retain their units and amounts when active selection switches");
        Check(p.remaining == 80 && p.batches == 20 && p.rows.Single().required == 40 &&
            p.rows[0].station == 44 && p.rows[0].PickupRemaining == 0, "the oven can use forty of the forty-four available carrots");
        Check(p.pickupRows.Count == 0 && p.IngredientsForHud(true).Single() == p.rows[0] &&
            !p.IngredientsForHud(false).Any(), "an unmarked batch shows all forty ready carrots by default");
        Check(p.status == "goals.checkStationResource" && !p.stationReady && !p.HasRecipeWarning &&
            p.canMarkStation && p.craftStation.id == "kitchen", "fixed inputs and a real oven do not certify its fuel supply");
        session.ToggleGoalPickup("carrot");
        session.ToggleGoalStation("kitchen");
        Check(session.GoalProgress.pickupRows.Single().item == "carrot" && session.MarkedGoalStation == "kitchen",
            "the carrot pin and oven marker are independent controls on the batch");
        chest.items[0].count = 2;
        chest.items[1].count = 20;
        session.RefreshGoals(world, index);
        Check(session.GoalProgress.rows.Single().PickupRemaining == 38 && session.GoalProgress.status == "goals.collect" &&
            session.ProgressForGoal(stock).AvailableOutput == 10 && session.ActiveGoal == batch,
            "a new snapshot updates inactive stock and reports the missing batch materials");
        session.ToggleGoalStation("kitchen");
        session.ToggleGoalPickup("carrot");
        Check(session.MarkedGoalStation == null && session.GoalProgress.pickupRows.Count == 0,
            "each mark can be removed without unpinning the goal");
        cutlets.output[0].uncertain = true;
        session.RefreshGoals(world, index);
        Check(session.GoalProgress.batches == 0 && session.GoalProgress.rows.Count == 0 &&
            session.GoalProgress.canMarkStation && session.GoalProgress.remaining == 80,
            "a variable yield keeps the known station and produced count without estimating the batch");
        world.stationLocations.Clear();
        session.RefreshGoals(world, index);
        Check(!session.GoalProgress.canMarkStation, "no oven target is offered without a physical oven");
        session.RecordCraftOutput(new Dictionary<string, long> { { "cutlets", 90 } });
        session.ActivateGoal(stock.id);
        var done = session.ProgressForGoal(batch);
        Check(done.outputReady && done.AvailableOutput == 100 && !done.canMarkStation, "completed inactive batch is capped and has no station action");
        session.ClearGoalSnapshot();
        Check(session.ProgressForGoal(batch) == null && session.ProgressForGoal(stock) == null, "list counters clear when leaving the world");
    }

    static void CheckProductionGoals(string root)
    {
        var recipe = Recipe("boards", "board", 4, Part("wood", 2));
        recipe.output[0].acceptedItems = new List<string> { "board:1", "board:2" };
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { recipe }, 1);
        var world = new GameSnapshot { gameStarted = true, language = "en" };
        world.inventory.Add(Part("board", 99));
        world.stores.Add(new Store { items = new List<ItemAmount> { Part("board:1", 99) } });
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "production", 42);
        session.RefreshGoals(world, index);
        session.PinRecipe(recipe, "board", 9, null, true);
        string id = session.ActiveGoal.id;
        Check(session.GoalProgress.AvailableOutput == 0 && session.GoalProgress.remaining == 9 &&
            session.GoalProgress.batches == 3 && session.GoalProgress.rows.All(row => !row.pickup),
            "production starts at zero despite matching carried and stored output");

        session.RecordCraftOutput(new Dictionary<string, long> { { "board", 4 }, { "board:2", 2 }, { "unrelated", 10 } });
        Check(session.GoalProgress.AvailableOutput == 6 && session.GoalProgress.remaining == 3 &&
            session.GoalProgress.batches == 1 && session.GoalProgress.rows.Single().required == 2,
            "completed stacks and accepted qualities reduce production and remaining ingredients");
        world.inventory.Clear();
        world.stores.Clear();
        session.RefreshGoals(world, index);
        Check(session.GoalProgress.AvailableOutput == 6, "spending or moving finished output leaves production credited");
        recipe.uncertain = true;
        session.RefreshGoals(world, index);
        Check(session.GoalProgress.uncertain && session.GoalProgress.batches == 0 &&
            session.GoalProgress.AvailableOutput == 6 && session.GoalProgress.remaining == 3,
            "an unpriced station resource still leaves an exact finished count and production remainder");
        recipe.uncertain = false;
        session.SetGoalTarget(id, 5, true);
        Check(session.ActiveGoal.craftedCount == 6 && session.GoalProgress.AvailableOutput == 5 && session.GoalProgress.outputReady,
            "lowering quantity preserves actual output and caps displayed progress");
        session.SetGoalQuantity(id, 10);
        Check(session.ActiveGoal.craftedCount == 6 && session.GoalProgress.remaining == 4,
            "raising quantity preserves all previously credited production");

        session.BindWorld(true, root, "production-other", 42);
        session.RefreshGoals(world, index);
        session.PinRecipe(recipe, "board", 8, null, true);
        session.RecordCraftOutput(new Dictionary<string, long> { { "board", 4 } });
        Check(session.ActiveGoal.id != id && session.ActiveGoal.craftedCount == 4, "another save accumulates its own production");
        session = new AssistantSession(root, null);
        session.BindWorld(true, root, "production", 42);
        session.RefreshGoals(world, index);
        Check(session.ActiveGoal.id == id && session.ActiveGoal.craftOnly && session.GoalProgress.AvailableOutput == 6,
            "reloading restores the original world's production goal and counter");

        session.SetGoalTarget(id, 8, false);
        session.RecordCraftOutput(new Dictionary<string, long> { { "board", 4 } });
        Check(!session.ActiveGoal.craftOnly && session.ActiveGoal.craftedCount == 0, "stock mode ignores completed production");
        session.SetGoalTarget(id, 8, true);
        Check(session.GoalProgress.AvailableOutput == 0 && session.GoalProgress.remaining == 8, "switching to production starts a new count");
        var old = JsonConvert.DeserializeObject<ResourceGoal>("{\"id\":\"old\",\"item\":\"board\",\"recipe\":\"boards\"}");
        Check(!old.craftOnly && old.craftedCount == 0, "goals saved before production mode retain the stock default");
    }

    static void CheckQuestGoalTitles(string root, RecipeIndex index)
    {
        const string quest = "player/player_laser";
        const string legacy = "another_task";
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "quest_titles", 42);
        session.PinQuest(quest);
        session.PinQuest(legacy);
        Check(session.QuestGoalTitle(quest, "en") == "Tracked quest" && session.QuestGoalTitle(quest, "ru") == "Закреплённое задание",
            "before the snapshot every quest key has a localized title fallback");

        var snapshot = new GameSnapshot { gameStarted = true, language = "en" };
        var main = new TaskInfo { npc = "player", id = "player_laser", text = "Power the portal", state = "Visible" };
        snapshot.tasks.AddRange(new[] {
            new TaskInfo { npc = "another_npc", id = "player_laser", text = "Another owner's task", state = "Complete" }, main,
            new TaskInfo { npc = "another_npc", id = legacy, text = "Legacy journal title", state = "Visible" }
        });
        session.RefreshGoals(snapshot, index);
        Check(session.ActiveGoal.task == legacy && session.GoalProgress.title == "Legacy journal title" &&
            session.QuestGoalTitle(legacy, "en") == "Legacy journal title" && session.QuestGoalTitle(quest, "en") == "Power the portal",
            "old pins and inactive owner-qualified pins use the actual journal title");

        session.ActivateGoal(session.ResourceGoals.First(goal => goal.task == quest).id);
        Check(!session.GoalProgress.completed && session.GoalProgress.title == session.QuestGoalTitle(quest, "en"),
            "activating a qualified pin preserves its title and its own completion state");
        snapshot.language = "ru";
        main.text = "qt_player_laser";
        session.RefreshGoals(snapshot, index);
        Check(session.QuestGoalTitle(quest, "ru") == "Закреплённое задание" && session.GoalProgress.title == "Закреплённое задание",
            "a missing native translation stays readable in both the calculated goal and title cache");
        session.BindWorld(true, root, "different_quest_titles", 43);
        Check(session.QuestGoalTitle(legacy, "en") == "Tracked quest", "the previous world's journal titles are cleared");
    }

    static void CheckTrackedQuestPreparation(string root, RecipeIndex index)
    {
        var task = new TaskInfo { id = "astrologer_acid", npc = "npc_astrologer", state = "Visible", text = "Find acid" };
        var snapshot = new GameSnapshot { gameStarted = true, language = "en" };
        snapshot.tasks.Add(task);
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "astrologer_preparation", 42);
        session.RefreshGoals(snapshot, index);
        var journal = (IQuestPanelState)session;
        string key = QuestGuideService.CardKey(task);
        journal.ToggleFavorite(key);
        var target = session.ResourceGoals.Single();
        session.SetGoalPinned(target.id, false);
        Check(journal.IsFavorite(key) && !journal.QuestOnHud(key), "a hidden quest remains tracked but leaves the HUD filter");
        journal.ShowQuestOnHud(key);
        Check(journal.QuestOnHud(key) && session.ResourceGoals.Single() == target,
            "showing a hidden quest reuses the saved goal and its preparation");
        var acid = session.GoalProgress.rows.Single();
        Check(session.GoalHud.visible && !session.GoalHud.collapsed && target.task == key && target.item == null &&
            acid.item == "acid" && acid.carried == 0 && acid.required == 1,
            "tracking the Astrologer's quest expands one goal with acid beneath it");
        Check(session.GoalProgress.QuestCompactCaption("en") == null && session.GoalProgress.QuestCaption("en") != null,
            "expanded quest goals and the HUD rely on requirement rows for generic collection");
        var recipes = (IRecipesPanelState)session;
        session.OpenGoalItem(acid.item, false, acid.accepted);
        Check(session.ActiveTab == 2 && recipes.Browser.page.item == "acid" && recipes.HasReturnGoal,
            "opening the acid requirement leads to its recipe with a return to the goal");
        recipes.BackRecipe(snapshot);
        Check(session.ActiveTab == 0 && session.ActiveGoal == target && session.GoalsExpanded,
            "back from the acid recipe restores the same expanded quest goal");

        session.PinQuest("another_quest");
        journal.OpenTrackedQuestGoal(key);
        Check(session.ActiveGoal == target && session.ActiveTab == 0 && session.GoalsExpanded && session.Visible &&
            session.ResourceGoals.Count() == 2, "opening the quest from its card selects the existing goal without another pin");
        session.OpenGoalOrigin();
        Check(session.ActiveTab == 1 && journal.ExpandedTask == key, "tracked goal returns to the same quest card");

        snapshot = new GameSnapshot { gameStarted = true, language = "en", tasks = snapshot.tasks };
        snapshot.inventory.Add(Part("acid", 1));
        session.RefreshGoals(snapshot, index);
        Check(session.GoalProgress.rows.Single().carried == 1 && session.GoalProgress.status == "goals.deliver" &&
            !session.GoalProgress.completed, "carrying acid satisfies the child requirement while the quest awaits delivery");
        Check(!string.IsNullOrEmpty(session.GoalProgress.QuestCompactCaption("en")),
            "quest HUD keeps delivery guidance when the requirement is met");
        journal.ToggleFavorite(key);
        Check(!session.IsFavorite(key) && session.ResourceGoals.Single().task == "another_quest",
            "untracking removes only the quest and its nested preparation");
    }

    static void CheckRosePin(string root, RecipeIndex index, QuestGuideService quests)
    {
        const string id = "s_ev_6_rose_vampire";
        var rose = new TaskInfo { id = id, npc = "npc_shepherds_wife", state = "Visible", text = "Ask her about the vampire" };
        var snapshot = new GameSnapshot { gameStarted = true, language = "en" };
        snapshot.tasks.AddRange(new[] { rose, new TaskInfo { id = id, npc = "other_npc", state = "Complete" } });
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "rose", 42);
        session.PinQuest(id);
        session.RefreshGoals(snapshot, index);
        Check(!session.ActiveGoal.completed && !ResourceGoals.Calculate(session.ActiveGoal, snapshot, index, quests).completed,
            "another NPC's completion with the same task ID leaves the pinned Rose goal active");
        Check(session.GoalProgress.title == "Ask Rose about the vampire" && session.GoalProgress.npc == rose.npc &&
            session.GoalProgress.questAction == quests.Describe(rose, snapshot).JournalAction &&
            session.GoalProgress.questAction.Contains("Rose") && session.GoalProgress.questAction.Contains("dairy farm north of the Dead Horse Tavern"),
            "pinned Rose uses the current card's English action, including the NPC and location");
        Check(session.GoalProgress.QuestCompactCaption("en") == "Where to find: the dairy farm north of the Dead Horse Tavern",
            "the English HUD shows the separate location without repeating the title");
        snapshot.language = "ru";
        session.RefreshGoals(snapshot, index);
        Check(session.GoalProgress.questAction == ModText.Get("guide.s_ev_6_rose_vampire.4", "ru"),
            "pinned Rose uses the Russian action after a language change");
        Check(session.GoalProgress.QuestCompactCaption("ru") == "Где найти: молочная ферма севернее таверны «Дохлая Кляча»",
            "the Russian HUD shows only the native place clue under the title");
        session.OpenGoalOrigin();
        Check(session.Visible && session.ActiveTab == 1 && ((IQuestPanelState)session).ExpandedTask == id,
            "opening a pinned quest selects its journal card");
        var unknown = ResourceGoals.Calculate(session.ActiveGoal, new GameSnapshot { language = "en" }, index, quests);
        Check(unknown.QuestStepUnknown,
            "missing task state does not borrow a reference route");
        var portal = new ResourceGoal { id = "portal", task = "test_portal" };
        var portalSnapshot = new GameSnapshot { language = "en" };
        portalSnapshot.tasks.Add(new TaskInfo { id = portal.task, text = "Activate the portal", state = "Visible" });
        var portalProgress = ResourceGoals.Calculate(portal, portalSnapshot, index, quests);
        Check(portalProgress.QuestStepUnknown && portalProgress.QuestCompactCaption("en") == "Open quest" &&
            portalProgress.QuestCompactCaption("ru") == "Открыть задание", "an unknown active quest step offers a journal link in both languages");
        rose.state = "Complete";
        session.RefreshGoals(snapshot, index);
        Check(session.ActiveGoal.completed && session.GoalProgress.questAction == null &&
            session.GoalProgress.title == "Расспросить Розу о вампире" && session.GoalProgress.QuestCompactCaption("ru") == "Выполнено",
            "Rose's own completion keeps her named title and clears the completed action");
        Check(new GoalProgress { QuestTitleIsAction = true }.QuestCompactCaption("en") == null,
            "a known title-only step does not reserve a redundant caption");
        Check(new GoalProgress { status = "goals.stageUnknown", questAction = "Bring the sun cream." }.QuestCompactCaption("en") ==
            "Current step · Bring the sun cream.", "distinct instructions retain the actionable second line");
    }
}
