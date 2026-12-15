using KeeperAssistantMod.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;
using Part = KeeperAssistantMod.Core.ItemAmount;

public static class LegacyPlanningTests
{
    static int tests;
    static void Assert(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    static Recipe Craft(string id, string item, int count = 1)
    {
        return new Recipe
        {
            id = id,
            unlocked = true,
            stationPresent = true,
            output = new List<Part> { new Part { id = item, name = item, count = count } },
            needs = new List<Part> { new Part { id = "raw", count = 1 } }
        };
    }
    public static int Main()
    {
        var recipes = new List<Recipe> { Craft("fertRecipe", "fert"), Craft("beerRecipe", "beer"), Craft("beerOther", "beer", 2), Craft("rawRecipe", "raw") };
        var document = new KeeperPlanState.Document();
        string message;
        KeeperPlanState.Add(document, new[] { new KeeperPlanner.Goal { item = "fert", quantity = 3 } }, out message);
        var browser = new KeeperRecipes.Browser();
        browser.Open("beer", false);
        browser.page.recipe = "beerRecipe";
        var stock = new Dictionary<string, long>();
        var planner = new KeeperLegacyPlanning();
        var export = planner.Refresh(recipes, stock, document, browser, 0, true, true);
        Assert(export.goalsPlan.nodes[0].item == "fert" && export.viewPlan.nodes[0].item == "beer", "retained goals and browser preview are independent");
        Assert(export.plan == export.goalsPlan && export.activeCraftContext == "recipe", "legacy alias preserved while active context is browser");
        int builds = planner.GoalBuilds, views = planner.ViewBuilds;
        planner.Refresh(recipes, stock, document, browser, 0, true, true);
        Assert(planner.GoalBuilds == builds && planner.ViewBuilds == views, "unchanged inputs do not rebuild");
        stock["raw"] = 1;
        planner.Refresh(recipes, stock, document, browser, 0, true, true);
        builds = planner.GoalBuilds;
        stock["raw"] = 2;
        export = planner.Refresh(recipes, stock, document, browser, 0, true, true);
        Assert(planner.GoalBuilds == builds + 1 && export.goalsPlan.used["raw"] == 2, "stock quantity change invalidates calculation");
        browser.page.recipe = "beerOther";
        export = planner.Refresh(recipes, stock, document, browser, 0, true, false);
        Assert(export.viewPlan == null && export.viewPlanStatus == "pending", "hidden changed browser never exports previous recipe");
        export = planner.Refresh(recipes, stock, document, browser, 0, true, true);
        Assert(export.viewPlan.nodes[0].recipe == "beerOther" && export.viewPlan.nodes[0].requested == 2, "selected method exports the card batch");
        browser.Open("raw", true);
        export = planner.Refresh(recipes, stock, document, browser, 0, true, true);
        Assert(export.viewPlan.nodes[0].item == "raw", "ingredient navigation updates exported item");
        browser.Back();
        export = planner.Refresh(recipes, stock, document, browser, 0, true, true);
        Assert(export.viewPlan.nodes[0].item == "beer", "back navigation updates exported item");
        builds = planner.GoalBuilds;
        planner.Refresh(recipes, stock, document, browser, 0, false, true);
        Assert(planner.GoalBuilds == builds + 1, "stock mode invalidates both contexts");
        recipes[0].stationPresent = false;
        export = planner.Refresh(recipes, new Dictionary<string, long>(), document, browser, 0, false, true);
        Assert(export.goalsPlan.nodes[0].blocked, "station availability updates blockers");
        builds = planner.GoalBuilds;
        recipes[0].output[0].name = "Удобрение";
        export = planner.Refresh(recipes, new Dictionary<string, long>(), document, browser, 1, false, true);
        Assert(planner.GoalBuilds == builds && export.goalsPlan.nodes[0].name == "Удобрение", "locale refreshes labels without numeric rebuild");
        document.goals.Clear();
        export = planner.Refresh(recipes, stock, document, browser, 1, false, true);
        Assert(export.plan == export.viewPlan, "legacy alias uses browser when no retained goals");
        browser.Search();
        export = planner.Refresh(recipes, stock, document, browser, 1, false, true);
        Assert(export.viewPlan == null && export.viewPlanStatus == "current", "search clears exported preview");
        var old = KeeperPlanState.Decode("{\"schemaVersion\":1,\"recipeView\":{\"item\":\"beer\",\"recipe\":\"beerOther\",\"quantityText\":\"99\",\"committedQuantity\":99}}");
        Assert(old.browser.page.item == "beer" && old.browser.page.recipe == "beerOther", "pre-browser handoff migrates selected item and method");
        old.recipeView.item = "unrelatedLegacyDraft";
        export = planner.Refresh(recipes, stock, document, old.browser, 1, false, true);
        Assert(export.viewPlan.nodes[0].item == "beer" && export.viewPlan.nodes[0].requested == 2, "legacy draft cannot steer current browser export");
        var current = KeeperPlanState.Decode(JsonConvert.SerializeObject(old));
        Assert(current.browser.page.item == "beer" && current.recipeView.item == "unrelatedLegacyDraft", "roundtrip preserves current browser and legacy payload separately");
        Console.WriteLine(tests + " compatibility assertions passed");
        return 0;
    }
}
