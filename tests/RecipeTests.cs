using KeeperAssistantMod.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using KeeperAssistantMod.Features.Recipes;
public static class RecipeTests
{
    static int assertions;
    static void Check(bool ok, string reason)
    {
        assertions++;
        if (!ok)
            throw new Exception(reason);
    }
    public static void Main(string[] args)
    {
        var browser = new KeeperRecipes.Browser();
        browser.Open("beer:1", false);
        browser.page.recipe = "brew";
        browser.page.graph = true;
        browser.page.expanded.Add("root/0");
        browser.Open("water", true);
        browser.Back();
        Check(browser.page.graph && browser.page.expanded.Count == 1, "back restores graph branch");
        browser.Back();
        Check(!browser.page.graph && browser.page.recipe == "brew", "back from graph preserves recipe");
        browser.Open("water", true);
        browser.Search();
        Check(browser.page.item == null && browser.history.Count == 0, "new search clears selection and navigation");
        browser.Open("beer:3", false);
        var session = new KeeperPlanState.Session { browser = browser };
        var restored = KeeperPlanState.Decode(JsonConvert.SerializeObject(session));
        Check(restored.browser.page.item == "beer:3", "hot reload preserves browser");
        KeeperPlanState.ClearTransient(restored);
        Check(restored.browser.page.item == null, "world change clears browser");
        Check(KeeperRecipes.Family("beer:3") == "beer" && KeeperRecipes.Family("alch:water") == "alch:water", "quality family grouping");
        var sharp = new RecipeDefinition { id = "sharp_shovel_1", needs = { new ItemAmount { id = "shovel_1", count = 1 } },
            output = { new ItemAmount { id = "shovel_1", count = 1 } } };
        var forge = new RecipeDefinition { id = "shovel_1", output = { new ItemAmount { id = "shovel_1", count = 1 } } };
        var tools = new RecipeIndex();
        tools.Refresh(new List<RecipeDefinition> { sharp, forge }, 1);
        Check(KeeperRecipes.InspectOutput(tools, sharp) == null, "unsupported sharpening cannot open forging");
        Check(KeeperRecipes.InspectOutput(tools, forge) == "shovel_1", "supported method opens the exact recipe");
        CheckQualityPresentation();
        CheckGathering();
        CheckConstructionSites();
        var supplies = new GameSnapshot();
        supplies.inventory.Add(new ItemAmount { id = "hop:1", count = 2 });
        supplies.inventory.Add(new ItemAmount { id = "hop:2", count = 1 });
        var mixed = new RecipeDefinition();
        mixed.needs.Add(new ItemAmount { id = "hop", count = 2, acceptedItems = new List<string> { "hop:1", "hop:2" } });
        mixed.needs.Add(new ItemAmount { id = "hop:1", count = 2 });
        mixed.needs.Add(new ItemAmount { id = "absent", count = 1 });
        var allocation = KeeperRecipes.CarriedForRecipe(mixed, new SnapshotInventory(supplies));
        Check(allocation.SequenceEqual(new long[] {1, 2, 0}),
            "notebook reserves exact quality first and counts each carried unit once");
        var recipes = new List<RecipeDefinition>();
        for (int q = 1; q <= 3; q++)
            recipes.Add(new RecipeDefinition { id = "beer" + q, stations = new List<string> { "brew" }, needs = new List<ItemAmount> { new ItemAmount { id = "hops:" + q, count = 3 }, new ItemAmount { id = "water", count = 50 } }, output = new List<ItemAmount> { new ItemAmount { id = "beer:" + q, count = 10 } } });
        Check(KeeperRecipes.Options(recipes, "beer").Count == 3, "family includes all qualities");
        Check(recipes.GroupBy(KeeperRecipes.Method).Count() == 1, "quality variants share a method");
        Check(KeeperRecipes.QualityVariants(recipes, recipes[0], recipes[0].needs[0], "beer").Count == 3, "hops control output quality");
        Check(KeeperRecipes.QualityVariants(recipes, recipes[0], recipes[0].needs[1], "beer").Count == 0, "water not marked as quality input");
        recipes[1].needs[1].id = "water:2";
        Check(KeeperRecipes.QualityVariants(recipes, recipes[0], recipes[0].needs[0], "beer").Count == 0, "multiple varying inputs do not imply single cause");
        recipes[1].needs[1].id = "water";
        recipes[1].needs[1].count = 60;
        Check(recipes.GroupBy(KeeperRecipes.Method).Count() == 2, "different quantities remain distinct");
        var r = recipes[0];
        Check(KeeperRecipes.Batches(r, r.output[0], 21) == 3, "batch count rounds up");
        r.output[0].uncertain = true;
        Check(!KeeperRecipes.Batches(r, r.output[0], 21).HasValue, "variable harvest is not exact");
        CheckStationGuides();
        CheckManufacturingDefaults();
        CheckBeerDefaults();
        CheckFirstBatchDefaults();
        CheckWheatPlanting();
        CheckChainSources();
        CheckRecipeUses();
        if (args.Length > 0)
        {
            var catalog = JsonConvert.DeserializeObject<List<RecipeDefinition>>(System.IO.File.ReadAllText(args[0]));
            var qualityIndex = new RecipeIndex();
            qualityIndex.Refresh(catalog, 1);
            CheckMethodPickerCoverage(qualityIndex, catalog);
            foreach (var method in catalog)
            {
                string item = KeeperRecipes.InspectOutput(qualityIndex, method);
                if (item == null) continue;
                var page = new KeeperRecipes.Page { item = item, recipe = method.id };
                Check(KeeperRecipes.Selected(qualityIndex.Options(item), page).id == method.id, "F6 exact method " + method.id);
            }
            Check(qualityIndex.Qualities("fruit:grapes_crop").Contains(1) && qualityIndex.Qualities("fruit:grapes_crop").Contains(2)
                && qualityIndex.Qualities("fruit:grapes_crop").Contains(3), "real grape family has three qualities");
            Check(!qualityIndex.Qualities("pail_berry_juice").Any && !qualityIndex.Qualities("pail_apple_juice").Any,
                "real berry and apple juice have no quality marks");
            Check(!qualityIndex.Qualities("fish_salmon").Contains(1) && qualityIndex.Qualities("fish_salmon").Contains(2)
                && qualityIndex.Qualities("fish_salmon").Contains(3), "real salmon family excludes bronze");
            Check(qualityIndex.Qualities("fish_bream").Contains(1) && qualityIndex.Qualities("fish_bream").Contains(2)
                && !qualityIndex.Qualities("fish_bream").Contains(3), "real bream family excludes gold");
            var paperMethods = qualityIndex.Methods("paper_clean");
            Check(paperMethods.Count == 5 && paperMethods.Select(method => KeeperRecipes.Output(method, "paper_clean").count)
                .OrderBy(n => n).SequenceEqual(new[] { 2, 2, 2, 4, 30 }), "paper picker retains all five individual methods");
            var restoration = paperMethods.Where(method => method.needs.Any(part => part.id == "book_ruined_1")).ToList();
            Check(restoration.SelectMany(method => method.stations).OrderBy(id => id).SequenceEqual(new[] { "desk", "desk_2", "zombie_pulpit" }),
                "equal paper restoration inputs and yields retain a separate choice for each station");
            var beer = KeeperRecipes.Options(catalog, "cup_beer");
            Check(beer.Any(x => x.id == "cup_beer") && beer.Any(x => x.id == "cup_beer_zombie_1"), "manual and zombie recipes available");
            Check(KeeperRecipes.Selected(beer, new KeeperRecipes.Page { item = "cup_beer:1", preferExact = false }).id == "cup_beer",
                "current catalog prefers the built ordinary brewery for Gerry's bronze beer");
            var zombie = beer.First(x => x.id == "cup_beer_zombie_1");
            Check(KeeperRecipes.QualityVariants(beer, zombie, zombie.needs.First(x => x.id.StartsWith("hop_crop")), "cup_beer").Count == 3, "real catalog quality mapping");
            var water = catalog.First(x => x.id == "use:pail_water");
            Check(KeeperRecipes.Batches(water, water.output.First(x => x.id == "water"), 50) == 3, "three buckets for fifty water");
            var index = new RecipeIndex();
            index.Refresh(catalog, 1);
            var wheat = KeeperRecipes.Selected(index.Options("wheat_crop"), new KeeperRecipes.Page { item = "wheat_crop" });
            Check(wheat != null && wheat.id == KeeperRecipes.WheatPlanting && wheat.stations.Contains("garden_empty")
                && wheat.needs.Any(p => p.id == "wheat_seed" && p.count == 4)
                && !KeeperRecipes.Batches(wheat, KeeperRecipes.Output(wheat, "wheat_crop"), 1).HasValue,
                "installed catalog joins four-seed sowing to the variable wheat harvest of the ripe bed");
            Check(index.Methods("wheat_crop").Count(method => method.needs.Any(p => p.id == "wheat_seed" && p.count == 24)) == 2,
                "both large farm methods keep their actual batch of twenty-four seeds");
            var fence = index.Options("grave_bot_wd_1");
            Check(fence.Count == 2 && fence.Any(x => x.id == "grave_bot_wd_1") && fence.Any(x => x.id == "grave_bot_wd_1_2"),
                "real fence has two manufacturing methods, excluding repair and removal");
            var stoneFence = catalog.First(x => x.id == "grave_bot_stn_2");
            var stonePage = new KeeperRecipes.Page { item = "grave_bot_stn_2",
                expanded = new List<string> { "root/0", "root/1", "root/1/1" } };
            var branches = new RecipeChain(index).Get(stonePage, stoneFence);
            Check(branches.All(b => b.recipe != null && !b.recipe.id.StartsWith("destroy_")),
                "real stone fence ingredients use manufacturing instead of dismantling");
            Check(branches[0].children.Any(b => b.need.id == "stone"), "stone piece is made from raw stone");
            Check(branches[1].children.All(b => b.need.id != stonePage.item), "polished stone never requires the root fence");
            Check(index.Options("stone_plate_2").Any(x => x.id == "destroy_grave_bot_stn_2"),
                "real polished stone page still offers dismantling");
            var recoveredItems = catalog.Where(KeeperRecipes.IsRecovery).SelectMany(x => x.output)
                .Select(x => x.id).Distinct().Where(id => index.Options(id).Any(x => !KeeperRecipes.IsRecovery(x)));
            foreach (string item in recoveredItems)
            {
                var page = new KeeperRecipes.Page { item = item };
                var methods = index.Options(item);
                Check(!KeeperRecipes.IsRecovery(KeeperRecipes.Selected(methods, page)) &&
                    !KeeperRecipes.IsRecovery(KeeperRecipes.OrderedMethods(index.Methods(item), item).First()),
                    "ordinary production precedes recovery for " + item);
                var alt = methods.First(KeeperRecipes.IsRecovery);
                page.recipe = alt.id;
                Check(KeeperRecipes.Selected(methods, page) == alt, "manual recovery selection for " + item);
            }
            var peat = index.GroupedUses("peat", false);
            var fertilizers = peat.RankedCraft(null);
            Check(fertilizers.Any(u => u.Recipe.id == "sack_clock_silver" && u.InputCount("peat") == 10)
                && fertilizers.All(u => !u.Recipe.building), "peat shows growth fertilizer and its batch cost before construction");
            var lawns = peat.Craft.Where(u => u.Output.id.StartsWith("build:grass_sward_")).ToList();
            Check(lawns.Any(u => u.BuildingSize() == "2×3" && u.InputCount("peat") == 1) &&
                lawns.Any(u => u.BuildingSize() == "2×4" && u.InputCount("peat") == 1) &&
                lawns.Any(u => u.BuildingSize() == "2×6" && u.InputCount("peat") == 2), "lawn plans have distinct sizes and costs");
            var wheatUses = index.Uses("wheat_crop", false);
            Check(wheatUses.Single(u => KeeperRecipes.Family(u.Output.id) == "cup_beer").Recipe.id == "cup_beer",
                "wheat leads directly to the matching brewery recipe");
            var beerHint = ItemKnowledge.Description("cup_beer", "ru");
            Check(beerHint != null && beerHint == ItemKnowledge.Description("cup_beer:1", "ru") &&
                ItemKnowledge.Description("cup_beer:3", "ru") == null,
                "the brewery page keeps the bronze beer purchase hint without extending it to gold beer");
            Check(index.Uses("wheat_crop", true).Single(u => u.Output.id == "dough").Via.SequenceEqual(new[] { "flour" }),
                "wheat leads to dough through flour");
            Check(wheatUses.Single(u => KeeperRecipes.Family(u.Output.id) == "story").RequiresStudyReward
                && !wheatUses.Single(u => KeeperRecipes.Family(u.Output.id) == "cup_beer").RequiresStudyReward,
                "the actual wheat study reward carries the skill condition, ordinary brewing does not");
            var derivedUses = index.Uses("wheat_crop", true);
            Check(derivedUses.Any(u => u.Via.Any(id => KeeperRecipes.Family(id) == "story") && u.RequiresStudyReward)
                && !derivedUses.Single(u => u.Output.id == "dough").RequiresStudyReward,
                "a study reward stays conditional in later uses and does not leak into the flour route");
        }
        CheckFrequentUses();
        CheckKitchenAndResearchGroups();
        Console.WriteLine(assertions + " recipe assertions passed");
    }

    static RecipeDefinition Conversion(string source, string output)
    {
        return new RecipeDefinition { id = source + "_to_" + output, unlocked = true,
            needs = new List<ItemAmount> { new ItemAmount { id = source, count = 1 } },
            output = new List<ItemAmount> { new ItemAmount { id = output, count = 1 } } };
    }
    static void CheckGathering()
    {
        var world = new GameSnapshot();
        var recipe = new RecipeDefinition { stations = new List<string> { "desk" } };
        world.stationLocations.Add(new StationLocation { objId = "desk", zoneId = "lab", additionalZoneIds = new List<string> { "cellar" } });
        var common = new Store { id = "2", zoneId = "yard" };
        common.items.Add(new ItemAmount { id = "flask", count = 4 });
        common.items.Add(new ItemAmount { id = "water", count = 76 });
        var alternative = new Store { id = "1", zoneId = "yard" };
        alternative.items.Add(new ItemAmount { id = "water", count = 10 });
        alternative.items.Add(new ItemAmount { id = "paint", count = 4, uncertain = true });
        world.stores.Add(alternative);
        world.stores.Add(common);
        foreach (var id in new[] { "flask", "water", "paint" }) recipe.needs.Add(new ItemAmount { id = id, count = 1 });
        var ink = RecipeGathering.For(recipe, world);
        Check(ink.knownAccess && !ink.handcraft && ink.missing.Single().id == "paint" && ink.missing[0].count == 1,
            "a known shortage precedes an incomplete trip and uncertain stacks do not cover it");
        Check(ink.stops.Count == 1 && ink.stops[0].store == common && ink.stops[0].items.Count == 2 &&
            ink.stops[0].items.All(i => i.count == 1), "one chest covers both ingredients with exact trip quantities");

        Check(ink.sourcesByNeed[0].Single().store == common && ink.sourcesByNeed[1].Single().count == 1 &&
            ink.sourcesByNeed[2].Count == 0, "source chips belong to an actual supply for each slot");
        world.stores.Add(new Store { id = "3", zoneId = "cellar",
            items = new List<ItemAmount> { new ItemAmount { id = "flask", count = 2 } } });
        world.stationBagInventory = new Dictionary<string, Dictionary<string, long>> {
            { "lab", new Dictionary<string, long> { { "water", 3 } } } };
        var local = RecipeGathering.For(recipe, world);
        Check(local.stops.Count == 0 && local.available.Count == 2, "additional world zones and station bags cover materials without a pickup");
        world.stationLocations.Add(new StationLocation { objId = "desk", zoneId = "village" });
        var unknown = RecipeGathering.For(recipe, world);
        Check(!unknown.knownAccess && unknown.available.Count == 0 && unknown.stops.Count == 1,
            "conflicting station areas only promise carried materials; physical sources remain available");
        recipe.building = true;
        recipe.buildZones.Add("yard");
        var build = RecipeGathering.For(recipe, world);
        Check(build.knownAccess && !build.handcraft && build.stops.Count == 0 && build.available.Count == 2,
            "construction draws from the selected build area, even when the player is elsewhere");
        recipe.buildZones.Add("other");
        var ambiguousBuild = RecipeGathering.For(recipe, world);
        Check(!ambiguousBuild.knownAccess && ambiguousBuild.available.Count == 0 && ambiguousBuild.stops.Count == 1,
            "two possible construction areas do not combine their inventories");
        recipe.buildZones.Clear();
        Check(!RecipeGathering.For(recipe, world).knownAccess, "a missing build area does not pretend the backpack is the entire supply");

        var storedBag = new GameSnapshot();
        var bagRecipe = new RecipeDefinition { building = true, buildZones = new List<string> { "lab", "yard" } };
        bagRecipe.needs.Add(new ItemAmount { id = "water", count = 3 });
        storedBag.stores.Add(new Store { id = "chest", zoneId = "yard", items = new List<ItemAmount> { new ItemAmount { id = "water", count = 1 } },
            bagContents = new Dictionary<string, long> { { "water", 2 } } });
        storedBag.stationBagInventory = new Dictionary<string, Dictionary<string, long>> {
            { "yard", new Dictionary<string, long> { { "water", 2 } } } };
        var away = RecipeGathering.For(bagRecipe, storedBag, "lab");
        Check(away.sourcesByNeed[0].Single().count == 3 && away.sourcesByNeed[0].Single().inBag == 2,
            "a source chip explains which of its three units are inside a bag");
        var atHome = RecipeGathering.For(bagRecipe, storedBag, "yard");
        Check(away.missing.Count == 0 && away.stops.Single().items.Single().count == 3 && away.stops[0].inBags["water"] == 2,
            "remote bag items have a physical chest and disclose how much is inside the bag");
        Check(atHome.CoveredHere && atHome.localStores[0].inBags["water"] == 2 && atHome.stationBags.Count == 0,
            "local nested units are attributed to the chest and never counted again as a station bag");
        bagRecipe.needs[0].count = 4;
        Check(RecipeGathering.For(bagRecipe, storedBag, "yard").missing.Single().count == 1, "zone total plus physical bag never double counts");

        storedBag.stationBagInventory = null;
        storedBag.stores[0].inferredZone = true;
        var inferred = RecipeGathering.For(bagRecipe, storedBag, "yard");
        Check(inferred.available.Count == 0 && inferred.missing.Single().count == 1 && inferred.stops.Single().items.Single().count == 3,
            "an inferred map label identifies a pickup location without promising loose or bagged materials are shared");

        var qualities = new RecipeDefinition();
        qualities.needs.Add(new ItemAmount { id = "any", count = 1, acceptedItems = new List<string> { "silver", "gold" } });
        qualities.needs.Add(new ItemAmount { id = "gold", count = 1 });
        var wine = new GameSnapshot();
        wine.inventory.Add(new ItemAmount { id = "gold", count = 1 });
        var strict = RecipeGathering.For(qualities, wine);
        Check(strict.missing.Single().id == "any" && strict.available.Single().count == 1, "the only gold bottle is reserved once for its exact row");
        wine.stores.Add(new Store { id = "c", zoneId = "yard", items = new List<ItemAmount> { new ItemAmount { id = "silver", count = 1 } } });
        var both = RecipeGathering.For(qualities, wine);
        Check(both.missing.Count == 0 && both.stops.Single().items.Single().id == "silver", "carried and external bottles satisfy distinct rows");
        var grades = new RecipeDefinition();
        grades.needs.Add(new ItemAmount { id = "wine", count = 2,
            acceptedItems = new List<string> { "wine:1", "wine:2", "wine:3" } });
        var cellar = new GameSnapshot();
        cellar.inventory.Add(new ItemAmount { id = "wine:2", count = 1 });
        var gradePlan = RecipeGathering.For(grades, cellar);
        Check(gradePlan.available.Single().id == "wine:2" && gradePlan.anyQuality.Contains("wine:2") &&
            ItemQualities.ForPart(gradePlan.missing.Single()).Contains(3), "wine keeps its actual quality and the remaining requirement accepts all three");
        grades.needs[0] = new ItemAmount { id = "seeds:3", count = 4 };
        cellar.stores.Add(new Store { id = "seedbox", zoneId = "garden", items = new List<ItemAmount> {
            new ItemAmount { id = "seeds:1", count = 12 }, new ItemAmount { id = "seeds:3", count = 4 } } });
        var seedPlan = RecipeGathering.For(grades, cellar);
        Check(seedPlan.stops.Single().items.Single().id == "seeds:3" && seedPlan.anyQuality.Count == 0,
            "a precise gold seed request points to the gold stack in mixed storage");

        qualities.needs[0].acceptedItems = new List<string> { "gold", "silver" };
        qualities.needs[1].acceptedItems = new List<string> { "gold", "bronze" };
        qualities.needs.Add(new ItemAmount { id = "variable", count = 0, quantityRule = "variable" });
        var overlap = RecipeGathering.For(qualities, wine);
        Check(overlap.variableCost && overlap.missing.Count == 0 && overlap.stops.Count == 1, "overlapping quality sets are reassigned; variable costs stay explicit");
    }

    static void CheckConstructionSites()
    {
        var yard = new RecipeDefinition { id = "build:yard:chest", building = true, buildZones = new List<string> { "yard" } };
        var garden = new RecipeDefinition { id = "build:garden:chest", building = true, buildZones = new List<string> { "garden" } };
        foreach (var build in new[] { yard, garden })
        {
            build.needs.Add(new ItemAmount { id = "boards", count = 4 });
            build.needs.Add(new ItemAmount { id = "iron", count = build == yard ? 4 : 2 });
        }
        var sites = new ConstructionSites(new[] { yard, garden });
        Check(sites.choices.Count == 2 && sites.common.Single().id == "boards" && sites.comparisonItem == "iron" &&
            sites.Selected(garden, null).differences.Single().count == 2, "construction choices are sites with a comparable cost and a common base");
        var world = new GameSnapshot();
        var boxes = new Store { id = "b", zoneId = "yard", items = new List<ItemAmount> {
            new ItemAmount { id = "boards", count = 9 }, new ItemAmount { id = "iron", count = 4 } } };
        world.stores.Add(boxes);
        var here = RecipeGathering.For(yard, world);
        var there = RecipeGathering.For(garden, world);
        Check(here.CoveredHere && here.localCoverage.SequenceEqual(new long[] { 4, 4 }) && here.localStores.Single().store == boxes && here.localStores[0].items.Sum(i => i.count) == 8,
            "a fully supplied building explains why there is no pickup and can show the actual local chest");
        Check(!there.CoveredHere && there.localCoverage.SequenceEqual(new long[] { 0, 0 }) && there.stops.Single().items.Single(i => i.id == "iron").count == 2,
            "choosing a different site updates both the real address and its price");
        yard.buildZones.Add("upper_yard");
        var sameDesk = new ConstructionSites(new[] { yard });
        Check(sameDesk.choices.Count == 2 && sameDesk.Selected(yard, "upper_yard").zone == "upper_yard" &&
            !RecipeGathering.For(yard, world, "upper_yard").CoveredHere && RecipeGathering.For(yard, world, "yard").CoveredHere,
            "one blueprint can offer two sites with the same ingredients without combining the areas");
        var page = new KeeperRecipes.Page { item = "box", recipe = garden.id, buildZone = "garden", gatheringOpen = true };
        var browser = new KeeperRecipes.Browser { page = page };
        browser.Open("iron", true); browser.Back();
        Check(browser.page.buildZone == "garden" && browser.page.gatheringOpen, "opening a material and returning preserves the selected site and overview");
        Check(new ConstructionSites(new[] { garden }).choices.Count == 1, "single-site blueprint has one fixed location");
    }

    static void CheckFrequentUses()
    {
        var index = new RecipeIndex();
        var a = Conversion("peat", "z");
        var b = Conversion("peat", "a");
        var locked = Conversion("peat", "locked"); locked.unlocked = false;
        var alt = Conversion("peat", "z"); alt.id = "alternate"; alt.needs[0].count = 3;
        var first = new List<RecipeDefinition> { a, b, locked };
        index.Refresh(first, 1);
        var uses = index.GroupedUses("peat", false);
        var counts = new Dictionary<string, int> { { b.id, 3 }, { locked.id, 10 } };
        Check(uses.RankedCraft(null)[0].Recipe == a && uses.RankedCraft(counts)[0].Recipe == b,
            "craft history overrides catalog order without promoting locked recipes");
        counts[a.id] = 4;
        Check(uses.RankedCraft(counts)[0].Recipe == a, "new completions rerank the cached uses");
        first.Add(alt); index.Refresh(first, 2);
        counts[alt.id] = 8;
        var preferred = index.GroupedUses("peat", false).RankedCraft(counts).First();
        Check(preferred.Recipe == alt && preferred.InputCount("peat") == 3, "the preferred method has its own cost");
        alt.needs[0].uncertain = true;
        Check(!preferred.InputCount("peat").HasValue, "an uncertain amount is never a fixed cost");
        alt.needs[0].uncertain = false; alt.needs[0].acceptedItems = new List<string> { "peat:1", "peat:2" };
        Check(preferred.InputCount("peat") == 3 && preferred.InputCount("peat:2") == 3 &&
            !preferred.InputCount("peat:3").HasValue, "qualities count once and exact input is respected");
    }
    static void CheckKitchenAndResearchGroups()
    {
        Check(KeeperRecipes.IsBaseHarvest("fruit:grapes_crop:1", "grapes_seed:2", "fruit:grapes_crop:2", "Ife(WGOpar(\"seed_qual\"),2)") &&
            !KeeperRecipes.IsBaseHarvest("fruit:grapes_crop:1", "grapes_seed:1", "fruit:grapes_crop:3", "Ife(WGOpar(\"seed_qual\"),3)") &&
            !KeeperRecipes.IsBaseHarvest("fruit:grapes_crop:1", "grapes_seed:2", "fruit:grapes_crop:2",
                "Ife(WGOpar(\"seed_qual\"),1)*Ifn(WGOpar(\"grow_qual\")>1)"), "planting uses the matching seed's base harvest");
        Check(KeeperRecipes.IsBaseHarvest("hamp_crop:1", "hamp_seed:3", "hamp_crop:1", "", 1) &&
            !KeeperRecipes.IsBaseHarvest("hamp_crop:1", "hamp_seed:3", "hamp_crop:1", "", 0),
            "unconditional harvest follows the ripe bed even when its quality differs from the seed");
        var home = Conversion("beet_crop", "grated_beetroot");
        home.id = "grated_beetroot";
        home.stations.Add("cooking_table");
        home.unlocked = false;
        home.stationPresent = true;
        var camp = Conversion("beet_crop", "grated_beetroot");
        camp.id = "camp_kitchen_grated_beetroot";
        camp.stations.Add("refugee_camp_cooking_table");
        var page = new KeeperRecipes.Page { item = "grated_beetroot" };
        var choices = KeeperRecipes.Options(new[] { camp, home }, page.item);
        Check(choices.First() == home && KeeperRecipes.Selected(choices, page) == home &&
            !home.unlocked, "the table at home is preferred to an absent camp without granting its cooking technology");
        page.recipe = camp.id;
        Check(KeeperRecipes.Selected(choices, page) == camp, "an explicit camp choice remains available");
        camp.stationPresent = true; page.recipe = null;
        Check(KeeperRecipes.Selected(choices, page) == camp, "a genuinely available camp can cook a locked home dish");
        var study = Conversion("grain", "story:1");
        study.stations.Add("mf_alchemy_survey");
        study.output[0].quantityRule = "p_naturalist";
        var key = Conversion("grain", "research_key");
        key.stations.Add("mf_alchemy_survey");
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { study, key, Conversion("grain", "flour"),
            Conversion("flour", "dough"), Conversion("dough", "story:1"), Conversion("story:1", "note"),
            Conversion("research_key", "relic") }, 1);
        var direct = index.GroupedUses("grain", false);
        var through = index.GroupedUses("grain", true);
        Check(direct.Craft.Single().Output.id == "flour" && direct.Research.Count == 2 &&
            !direct.Research.Single(u => u.Recipe == key).RequiresStudyReward, "study and its conditional reward are distinct from crafting");
        Check(through.Craft.Single(u => u.Output.id == "note").Via.SequenceEqual(new[] { "flour", "dough", "story:1" }) &&
            through.Research.Any(u => u.Output.id == "relic") &&
            through.Research.Single(u => u.Output.id == "note").Via.SequenceEqual(new[]{"story:1"}),
            "both research and normal uses survive when they lead to the same result");
        Check(index.GroupedUses("absent", false).All.Count == 0, "no empty usage category for an item without applications");
    }

    static void CheckRecipeUses()
    {
        var split = Conversion("raw", "liquid");
        split.output[0].acceptedItems = new List<string> { "liquid:1", "liquid:2" };
        var silver = Conversion("liquid:2", "dye");
        var any = Conversion("liquid", "paint");
        any.needs[0].acceptedItems = new List<string> { "liquid:1", "liquid:3" };
        var catalog = new List<RecipeDefinition> { split, silver, any, Conversion("liquid:3", "gold"),
            Conversion("dye", "hat"), Conversion("hat", "raw"), Conversion("raw", "hat") };
        var disabled = Conversion("raw", "missing");
        disabled.catalogEnabled = false;
        catalog.Add(disabled);
        var index = new RecipeIndex();
        index.Refresh(catalog, 1);
        Check(index.Uses("liquid:2", false).Single().Recipe == silver, "exact stock quality accepts only matching inputs");
        Check(index.Uses("liquid", false).Count == 3, "family inquiry covers its qualities");
        Check(index.Uses("raw", false).Count == 2 && index.Uses("raw", false).Any(u => u.Output.id == "hat"),
            "disabled recipes and cycles do not create direct uses");
        var indirect = index.Uses("raw", true);
        Check(indirect.Count == 2 && indirect.Single(u => u.Recipe == silver).Via.Single() == "liquid:2"
            && indirect.Single(u => u.Recipe == any).Via.Single() == "liquid:1",
            "indirect uses follow possible output qualities and omit direct results and cycles");
        Check(Object.ReferenceEquals(indirect, index.Uses("raw", true)), "expanded usage list is reused while browsing");
        catalog.Remove(silver);
        index.Refresh(catalog, 2);
        Check(index.Uses("raw", true).Count == 1, "catalog reload invalidates reverse paths");
        var bonus = Conversion("bean", "story:1");
        bonus.stations.Add("mf_alchemy_survey");
        bonus.output[0].quantityRule = "min=1*Ppar(\"p_naturalist\"); self=0.1";
        var note = Conversion("story:1", "note");
        var studyKey = Conversion("bean", "key");
        studyKey.stations.Add("mf_alchemy_survey");
        var ordinary = Conversion("bean", "story:1");
        index.Refresh(new List<RecipeDefinition> { bonus, studyKey, note }, 3);
        Check(index.Uses("bean", true).Single().RequiresStudyReward && !index.Uses("bean", false).Single(u => u.Recipe == studyKey).RequiresStudyReward,
            "only the perk-dependent Story from study marks a route");
        index.Refresh(new List<RecipeDefinition> { bonus, studyKey, note, ordinary }, 4);
        Check(!index.Uses("bean", true).Single().RequiresStudyReward && index.Uses("bean", false).Any(u => u.Recipe == ordinary),
            "an equally short guaranteed route wins over study both directly and downstream");
    }

    static void CheckQualityPresentation()
    {
        var silver = ItemQualities.ForPart(new ItemAmount { id = "wine:2" });
        Check(silver.Contains(2) && !silver.Contains(1) && !silver.Contains(3) && !silver.Multiple,
            "a fixed quality never becomes a group badge");
        Check(!ItemQualities.ForItem(null).Any && !ItemQualities.ForItem("water").Any,
            "unrated items do not gain a quality mark");
        var restricted = new ItemAmount { id = "wine", acceptedItems = new List<string> { "wine:2", "wine:3", "wine:3" } };
        var qualities = ItemQualities.ForPart(restricted);
        Check(qualities.Multiple && !qualities.Contains(1) && qualities.Contains(2) && qualities.Contains(3),
            "recipe part uses its accepted subset without duplicate or invented qualities");
        Check(!ItemQualities.ForPart(new ItemAmount { id = "meal", acceptedItems = new List<string> { "meal:bread", "meal:burger:3" } }).Any,
            "different substitute items are not presented as qualities of one item");
        var recipe = new RecipeDefinition { id = "wine", output = new List<ItemAmount> { restricted },
            needs = new List<ItemAmount> { new ItemAmount { id = "wine:1" } } };
        var disabled = new RecipeDefinition { id = "disabled", catalogEnabled = false,
            output = new List<ItemAmount> { new ItemAmount { id = "wine:1" } } };
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { recipe, disabled }, 1);
        Check(index.Qualities("wine").Contains(1) && index.Qualities("wine").Contains(3),
            "catalog group includes concrete ingredients and accepted-only variants");
        Check(!ItemQualities.ForPart(restricted).Contains(1), "catalog family does not widen the selected recipe subset");
        recipe.unlocked = true;
        recipe.stationPresent = true;
        index.Refresh(new List<RecipeDefinition> { recipe, disabled }, 1);
        Check(index.Qualities("wine").Contains(3), "availability changes do not remove catalog qualities");
        recipe.needs.Clear();
        restricted.acceptedItems.RemoveAll(id => id == "wine:3");
        index.Refresh(new List<RecipeDefinition> { recipe, disabled }, 2);
        Check(index.Qualities("wine:2").Contains(2) && !index.Qualities("wine").Contains(1) && !index.Qualities("wine").Contains(3),
            "catalog refresh clears obsolete qualities and ignores disabled recipes");
        Check(KeeperRecipes.Title("Вино · ★★★") == "Вино" && KeeperRecipes.Title("Wine · any quality · ★★") == "Wine"
            && KeeperRecipes.Title(KeeperRecipes.Title("Вино · любое качество")) == "Вино", "display title cleanup is localized and idempotent");
        Check(KeeperRecipes.Title("★ Название · ★ внутри") == "★ Название · ★ внутри", "cleanup preserves stars inside a name");
        var snapshot = new GameSnapshot { inventory = new List<ItemAmount> { new ItemAmount { id = "wine:2", count = 4 }, new ItemAmount { id = "wine:3", count = 2 } } };
        var stock = new SnapshotInventory(snapshot);
        Check(stock.Search("черн", null, id => "Чёрная краска").Count == stock.Search("чёрн", null, id => "Чёрная краска").Count &&
            stock.Search("черн", null, id => "Чёрная краска").Count > 0, "inventory search accepts either Russian spelling");
        var found = stock.Search("Вино", null, id => KeeperRecipes.Title(KeeperText.Quality(id, "Вино")));
        Check(found.Count == 2 && found.Any(p => p.id == "wine:2" && p.count == 4) && found.Any(p => p.id == "wine:3" && p.count == 2),
            "clean display names preserve text search, exact quality IDs and separate stock counts");
    }

    static void CheckWheatPlanting()
    {
        var wheat = new ItemAmount { id = "wheat_crop", uncertain = true };
        var bed = new RecipeDefinition { id = KeeperRecipes.WheatPlanting, unlocked = true,
            stations = new List<string> { "garden_empty" }, output = new List<ItemAmount> { wheat },
            needs = new List<ItemAmount> { new ItemAmount { id = "wheat_seed", count = 4 } } };
        var farm = new RecipeDefinition { id = "garden_wheat_grow_desk_planting", unlocked = true, stationPresent = true,
            stations = new List<string> { "zombie_garden_desk_0" }, output = new List<ItemAmount> { wheat },
            needs = new List<ItemAmount> { new ItemAmount { id = "wheat_seed", count = 24 } } };
        var choices = KeeperRecipes.Options(new[] { farm, bed }, wheat.id);
        var page = new KeeperRecipes.Page { item = wheat.id };
        Check(choices.First() == bed && KeeperRecipes.Selected(choices, page) == bed
            && KeeperRecipes.OrderedMethods(choices, wheat.id).First() == bed,
            "wheat opens at manual sowing even when only the batch farm is seen in the world");
        page.recipe = farm.id;
        Check(KeeperRecipes.Selected(choices, page) == farm && !KeeperRecipes.Batches(bed, wheat, 10).HasValue,
            "explicit bulk farming survives navigation and a variable harvest never becomes a fixed batch");
    }

    static void CheckChainSources()
    {
        var root = new RecipeDefinition { id = "fence", output = new List<ItemAmount> { new ItemAmount { id = "fence", count = 1 } },
            needs = new List<ItemAmount> { new ItemAmount { id = "stone", count = 5 } } };
        var dismantle = new RecipeDefinition { id = "destroy_other_fence", unlocked = true,
            needs = new List<ItemAmount> { new ItemAmount { id = "other_fence", count = 1 } },
            output = new List<ItemAmount> { new ItemAmount { id = "stone", count = 2 } } };
        var cycle = new RecipeDefinition { id = "a_cycle", unlocked = true, needs = root.output, output = dismantle.output };
        var manufacture = new RecipeDefinition { id = "stone", needs = new List<ItemAmount> { new ItemAmount { id = "raw", count = 1 } },
            output = dismantle.output };
        var catalog = new List<RecipeDefinition> { root, dismantle, cycle, manufacture };
        var index = new RecipeIndex();
        index.Refresh(catalog, 1);
        var page = new KeeperRecipes.Page { item = "fence", expanded = new List<string> { "root/0" } };
        var chain = new RecipeChain(index);
        var branch = chain.Get(page, root).Single();
        Check(branch.recipe == manufacture && branch.children.Single().need.id == "raw" && branch.children.Single().required == 3,
            "chain skips dismantling and ancestor cycles and calculates ordinary manufacturing batches");
        Check(index.Options("stone").Contains(dismantle), "item page retains dismantling methods");
        catalog.Remove(manufacture);
        index.Refresh(catalog, 2);
        branch = chain.Get(page, root).Single();
        Check(branch.recipe == null && branch.children.Count == 0 && branch.required == 5,
            "only dismantling or cyclic sources leave a material leaf with its required amount");
        catalog.Add(manufacture);
        index.Refresh(catalog, 3);
        Check(chain.Get(page, root).Single().recipe == manufacture, "catalog refresh restores valid chain sources");
    }

    static void CheckFirstBatchDefaults()
    {
        var paper = new ItemAmount { id = "paper_clean", count = 4 };
        var church = new RecipeDefinition { id = "paper_bad", stationPresent = true, unlocked = true,
            output = new List<ItemAmount> { paper }, needs = new List<ItemAmount> { new ItemAmount { id = "skroll_skin_pig", count = 1 } } };
        var desk = new RecipeDefinition { id = "old_paper", stationPresent = true, unlocked = true,
            output = new List<ItemAmount> { paper }, needs = new List<ItemAmount> { new ItemAmount { id = "book_ruined_1", count = 1 } } };
        var choices = new[] { desk, church };
        var page = new KeeperRecipes.Page { item = paper.id };
        Check(KeeperRecipes.Selected(choices, page) == church && KeeperRecipes.OrderedMethods(choices, paper.id)[0] == church,
            "first paper batch and variant order use pigskin when both stations are built");
        page.recipe = desk.id;
        Check(KeeperRecipes.Selected(choices, page) == desk, "explicit book restoration overrides pigskin");
        page.recipe = null;
        church.stationPresent = false;
        Check(KeeperRecipes.Selected(choices, page) == desk, "usable desk wins when the church workbench is missing");
        var goo = new RecipeDefinition { id = "alch:test", unlocked = true, stationPresent = true,
            output = church.output, needs = new List<ItemAmount> { new ItemAmount { id = "goo_test", count = 4 } } };
        church.unlocked = false;
        Check(KeeperRecipes.Selected(new[] { goo, church }, page) == goo, "accessible recovery stays usable when direct source is locked");
    }

    static void CheckBeerDefaults()
    {
        var regular = new RecipeDefinition { id = "cup_beer", unlocked = true, stationPresent = true, uncertain = true,
            stations = new List<string> { "brewing_stand" },
            output = new List<ItemAmount> { new ItemAmount { id = "cup_beer", count = 10,
                acceptedItems = new List<string> { "cup_beer:1", "cup_beer:2", "cup_beer:3" } } } };
        var bronze = new RecipeDefinition { id = "cup_beer_zombie_1", unlocked = true,
            stations = new List<string> { "mf_zombie_brewing" },
            output = new List<ItemAmount> { new ItemAmount { id = "cup_beer:1", count = 10 } } };
        var silver = new RecipeDefinition { id = "cup_beer_zombie_2", unlocked = true,
            stations = new List<string> { "mf_zombie_brewing" },
            output = new List<ItemAmount> { new ItemAmount { id = "cup_beer:2", count = 10 } } };
        var recipes = new[] { regular, bronze, silver };
        var quest = new KeeperRecipes.Page { item = "cup_beer:1", preferExact = false };
        Check(KeeperRecipes.Selected(KeeperRecipes.Options(recipes, quest.item), quest) == regular && quest.recipe == null,
            "quest uses the available ordinary brewery without storing an automatic choice");
        bronze.stationPresent = silver.stationPresent = true;
        Check(KeeperRecipes.Selected(KeeperRecipes.Options(recipes, quest.item), quest) == regular,
            "quest still prefers the ordinary brewery when both stations exist");
        Check(KeeperRecipes.OrderedMethods(new[] { bronze, regular }, quest.item).SequenceEqual(new[] { regular, bronze }),
            "ordinary brewery appears first in the method list when both stations exist");
        var search = new KeeperRecipes.Page { item = "cup_beer:2" };
        Check(KeeperRecipes.Selected(KeeperRecipes.Options(recipes, search.item), search) == silver,
            "searching silver beer selects its exact recipe when both stations exist");
        Check(KeeperRecipes.VariantForMethod(recipes, bronze, search.item) == silver,
            "switching back to zombie brewing retains the searched quality");
        silver.stationPresent = bronze.stationPresent = false;
        Check(KeeperRecipes.Selected(KeeperRecipes.Options(recipes, search.item), search) == regular,
            "an absent exact station does not displace an available ordinary brewery");
        quest.recipe = bronze.id;
        Check(KeeperRecipes.Selected(KeeperRecipes.Options(recipes, quest.item), quest) == bronze,
            "an explicit zombie method remains selected even when its station is absent");
        quest.recipe = null;
        regular.stationPresent = false;
        bronze.stationPresent = true;
        Check(KeeperRecipes.Selected(KeeperRecipes.Options(recipes, quest.item), quest) == bronze,
            "zombie brewery becomes the default when it is the only available station");
        var restored = JsonConvert.DeserializeObject<KeeperRecipes.Page>(JsonConvert.SerializeObject(quest));
        Check(!restored.preferExact && restored.recipe == null && KeeperRecipes.Selected(KeeperRecipes.Options(recipes, restored.item), restored) == bronze,
            "automatic choice stays automatic after hot reload");
    }

    static void CheckMethodPickerCoverage(RecipeIndex index, IEnumerable<RecipeDefinition> catalog)
    {
        int multiMethodItems = 0;
        var items = catalog.Where(r => r.catalogEnabled).SelectMany(r => r.output).Select(p => p.id).Distinct();
        foreach (var item in items)
        {
            var methods = index.Methods(item, true);
            if (methods.Count < 2) continue;
            multiMethodItems++;
            var options = index.Options(item);
            var methodKeys = new HashSet<string>(methods.Select(index.MethodKey));
            Check(methodKeys.Count == methods.Count && methodKeys.SetEquals(options.Select(index.MethodKey)),
                "there is one picker choice for every method of " + item);
            foreach (var method in methods)
            {
                var variant = KeeperRecipes.VariantForMethod(options, method, item);
                Check(index.MethodKey(variant) == index.MethodKey(method)
                    && KeeperRecipes.Output(variant, item).count == KeeperRecipes.Output(method, item).count,
                    "applying a row preserves the selected station and yield for " + item);
            }
        }
        Console.WriteLine("Method picker checked for " + multiMethodItems + " catalog items with alternative recipes.");
    }

    static void CheckManufacturingDefaults()
    {
        const string item = "grave_bot_wd_1";
        var basic = new RecipeDefinition { id = item, technologyId = "Simple gravestones",
            stations = new List<string> { "mf_workbench_1" },
            needs = new List<ItemAmount> { new ItemAmount { id = "wooden_plank", count = 1 } },
            output = new List<ItemAmount> { new ItemAmount { id = item, count = 1 } } };
        var advanced = new RecipeDefinition { id = item + "_2", stations = new List<string> { "mf_workbench_2" },
            needs = basic.needs, output = basic.output };
        var repair = new RecipeDefinition { id = "fix_" + item, unlocked = true, stationPresent = true,
            needs = new List<ItemAmount> { new ItemAmount { id = "repair_wdn", count = 1 } }, output = basic.output };
        var removal = new RecipeDefinition { id = "rem_" + item, unlocked = true, stationPresent = true,
            stations = new List<string> { "grave_ground" }, output = basic.output };
        var catalog = new List<RecipeDefinition> { removal, repair, advanced, basic };
        var index = new RecipeIndex();
        index.Refresh(catalog, 1);
        var browser = new KeeperRecipes.Browser();
        browser.Open(item, false);
        Check(KeeperRecipes.Selected(index.Options(item), browser.page) == basic,
            "opening an unresearched fence selects manufacturing, not available repair or removal");
        Check(index.Methods(item).SequenceEqual(new[] { basic, advanced }), "method selector includes only manufacturing stations");
        browser.page.recipe = repair.id;
        Check(KeeperRecipes.Selected(index.Options(item), browser.page) == basic, "old repair selection falls back to manufacturing after reload");
        browser.page.recipe = advanced.id;
        Check(KeeperRecipes.Selected(index.Options(item), browser.page) == advanced, "explicit manufacturing choice is preserved");
        var snapshot = new GameSnapshot();
        var availability = ItemAvailability.Check(snapshot, index, item);
        Check(availability.Recipe == basic && availability.State == ItemState.Technology,
            "removing an existing fence never makes crafting ready with empty inventory");
        var parent = new RecipeDefinition { id = "parent", needs = basic.output };
        var page = new KeeperRecipes.Page { item = "parent" };
        page.expanded.Add("root/0");
        Check(new RecipeChain(index).Get(page, parent)[0].recipe == basic, "ingredient chains use manufacturing rather than repair");
        var planner = new KeeperPlanner(catalog, new Dictionary<string, long>(), null);
        Check(planner.Alternatives(item).SequenceEqual(new[] { basic, advanced }), "legacy plans do not offer free items from removal");
        advanced.unlocked = advanced.stationPresent = true;
        index.Refresh(catalog, 1);
        browser.Open(item, false);
        Check(KeeperRecipes.Selected(index.Options(item), browser.page) == advanced, "available manufacturing station remains preferred");
        var repairKit = new RecipeDefinition { id = "repair_wdn", output = repair.needs };
        var water = new RecipeDefinition { id = "use:pail_water", stations = new List<string> { "inventory" },
            needs = new List<ItemAmount> { new ItemAmount { id = "pail_water", count = 1 } },
            output = new List<ItemAmount> { new ItemAmount { id = "water", count = 20 } } };
        Check(KeeperRecipes.Options(new[] { repairKit }, "repair_wdn").Single() == repairKit, "manufacturing repair kits remains available");
        Check(KeeperRecipes.Options(new[] { water }, "water").Single() == water, "obtaining water from a bucket remains available");
    }

    static void CheckStationGuides()
    {
        var unavailable = new RecipeDefinition { id = "build:remote", building = true, builtObjectId = "bench",
            buildZones = new List<string> { "remote" }, output = new List<ItemAmount> { new ItemAmount { id = "build:bench_site", count = 1 } } };
        var available = new RecipeDefinition { id = "build:yard", building = true, builtObjectId = "bench", unlocked = true, stationPresent = true,
            buildZones = new List<string> { "yard" }, output = new List<ItemAmount> { new ItemAmount { id = "build:bench_site", count = 1 } } };
        var disabled = new RecipeDefinition { id = "build:disabled", building = true, builtObjectId = "bench", catalogEnabled = false,
            unlocked = true, stationPresent = true, output = new List<ItemAmount> { new ItemAmount { id = "build:disabled_site", count = 1 } } };
        var recipes = new List<RecipeDefinition> { unavailable, available, disabled };
        var index = new RecipeIndex();
        index.Refresh(recipes, 1);
        var snapshot = new GameSnapshot();
        var missing = new StationGuide("bench", snapshot, index);
        Check(!missing.Present && missing.Building == available && missing.Zones.Single() == "yard", "missing station links to an available construction recipe and a possible build zone");
        var directBuild = new KeeperRecipes.Page { item = "build:bench_site", recipe = unavailable.id };
        Check(KeeperRecipes.Selected(index.Options(directBuild.item), directBuild) == unavailable,
            "direct station-building link keeps its explicit construction recipe");
        Check(missing.Building.output[0].id == "build:bench_site", "navigation keeps the construction site item rather than the finished station ID");
        snapshot.stationLocations.Add(new StationLocation { objId = "bench", zoneId = "cellar" });
        snapshot.stationLocations.Add(new StationLocation { objId = "bench", zoneId = "cellar" });
        snapshot.stationLocations.Add(new StationLocation { objId = "other", zoneId = "forest" });
        var present = new StationGuide("bench", snapshot, index);
        Check(present.Present && present.Zones.SequenceEqual(new[] { "cellar" }), "observed station location wins over blueprint zones and excludes other stations");
        Check(StationGuide.OnlyLocation(new[] { present }) == null, "two known workplaces require an explicit marker target");
        snapshot.stationLocations[0].zoneId = null;
        snapshot.stationLocations.RemoveAt(1);
        var noZone = new StationGuide("bench", snapshot, index);
        Check(noZone.Present && noZone.Zones.Count == 0, "an observed station with unknown location does not inherit a possible build zone");
        var unknown = new StationGuide("unknown", snapshot, index);
        Check(!unknown.Present && unknown.Building == null && unknown.Zones.Count == 0, "unknown station has no invented construction or location");
        Check(StationGuide.OnlyLocation(new[] { unknown, noZone }) == snapshot.stationLocations[0],
            "one observed workplace is the direct marker target even when an eligible upgrade is missing");
        Check(StationGuide.OnlyLocation(new[] { unknown }) == null &&
            StationGuide.OnlyLocation(new[] { noZone, new StationGuide("inventory", snapshot, index) }) == null,
            "a missing or optional workplace is not offered as the only target");
        Check(new StationGuide("inventory", snapshot, index).Present, "using an item in the backpack needs no world station");
        available.unlocked = false;
        unavailable.unlocked = unavailable.stationPresent = true;
        index.Refresh(recipes, 1);
        Check(index.BuildingForStation("bench") == unavailable, "availability changes refresh the selected construction recipe");
        available.builtObjectId = unavailable.builtObjectId = null;
        index.Refresh(recipes, 2);
        Check(index.BuildingForStation("bench") == null, "catalog rebuild removes obsolete station links and ignores disabled construction");
    }
}
