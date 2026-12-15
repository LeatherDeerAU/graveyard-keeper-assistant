using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using KeeperAssistantMod.Features.Recipes;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;

// Retained goals and schema-3 plan fields. The current UI owns only Browser state.
public sealed class KeeperLegacyPlanning
{
    string topologyFingerprint, goalFingerprint, viewFingerprint;
    Dictionary<string, long> previousStock;
    readonly Dictionary<string, int> previousRules = new Dictionary<string, int>();
    bool previousWorldStock;
    int availabilityVersion = -1;
    readonly RecipeIndex localIndex = new RecipeIndex();
    RecipeIndex index;
    public int TopologyVersion
    {
        get; private set;
    }
    public int StockVersion
    {
        get; private set;
    }
    int catalogGeneration = -1;
    public KeeperPlanner.Result GoalsPlan
    {
        get; private set;
    }
    public KeeperPlanner.Result ViewPlan
    {
        get; private set;
    }
    public int GoalBuilds
    {
        get; private set;
    }
    public int ViewBuilds
    {
        get; private set;
    }

    public sealed class Export
    {
        public KeeperPlanner.Result goalsPlan, viewPlan, plan;
        public string goalsPlanStatus, viewPlanStatus;
        public string activeCraftContext = "recipe";
        public int goalBuilds, viewBuilds;
    }

    public void Reset()
    {
        topologyFingerprint = goalFingerprint = viewFingerprint = null;
        previousStock = null;
        catalogGeneration = -1;
        availabilityVersion = -1;
        GoalsPlan = ViewPlan = null;
    }

    public string Name(string id)
    {
        var item = index == null ? null : index.Item(id);
        return item == null || string.IsNullOrEmpty(item.name) ? id : item.name;
    }

    public Export Refresh(List<Recipe> recipes, Dictionary<string, long> stock,
        KeeperPlanState.Document document, KeeperRecipes.Browser browser,
        int generation, bool worldStock, bool previewVisible, RecipeIndex recipeIndex = null)
    {
        index = recipeIndex ?? localIndex;
        if (recipeIndex == null)
            index.Refresh(recipes, generation);
        bool labelsChanged = catalogGeneration != generation;
        bool topologyChanged = false;
        // Only extraction generations can change topology; station/unlock flags change each poll.
        if (labelsChanged)
        {
            string topology = JsonConvert.SerializeObject(recipes.Select(r => new
            {
                r.id,
                r.condition,
                r.uncertain,
                r.catalogEnabled,
                needs = r.needs.Select(p => new { p.id, p.count, p.uncertain, p.quantityRule, p.acceptedItems }),
                output = r.output.Select(p => new { p.id, p.count, p.uncertain, p.quantityRule })
            }));
            topologyChanged = topology != topologyFingerprint;
            topologyFingerprint = topology;
            if (topologyChanged)
                TopologyVersion++;
        }
        bool stockChanged = previousStock == null || previousStock.Count != stock.Count || stock.Any(p =>
        {
            long count;
            return !previousStock.TryGetValue(p.Key, out count) || count != p.Value;
        });
        if (stockChanged)
        {
            previousStock = new Dictionary<string, long>(stock);
            StockVersion++;
        }
        bool rulesChanged = previousRules.Count != KeeperRules.Acquisition.Count;
        foreach (var rule in KeeperRules.Acquisition)
        {
            int flags = (rule.Value.gatherByDefault ? 1 : 0) + (rule.Value.allowExplicitRecipe ? 2 : 0), old;
            if (!previousRules.TryGetValue(rule.Key, out old) || old != flags)
                rulesChanged = true;
        }
        if (rulesChanged)
        {
            previousRules.Clear();
            foreach (var rule in KeeperRules.Acquisition)
                previousRules[rule.Key] = (rule.Value.gatherByDefault ? 1 : 0) + (rule.Value.allowExplicitRecipe ? 2 : 0);
        }
        if (topologyChanged || stockChanged || rulesChanged || previousWorldStock != worldStock || availabilityVersion != index.AvailabilityVersion)
            goalFingerprint = viewFingerprint = null;
        previousWorldStock = worldStock;
        availabilityVersion = index.AvailabilityVersion;
        catalogGeneration = generation;

        string goals = JsonConvert.SerializeObject(document.goals) + "/" + document.migrationIssues.Count;
        if (goals != goalFingerprint)
        {
            GoalsPlan = document.migrationIssues.Count == 0
                ? new KeeperPlanner(recipes, stock, null).Build(document.goals) : null;
            goalFingerprint = goals;
            GoalBuilds++;
        }

        var preview = BrowserGoal(index, browser.page);
        string view = JsonConvert.SerializeObject(preview);
        if (view != viewFingerprint && previewVisible)
        {
            ViewPlan = preview == null ? null
                : new KeeperPlanner(recipes, stock, null).Build(new[] { preview });
            viewFingerprint = view;
            ViewBuilds++;
        }
        if (labelsChanged)
        {
            RefreshLabels(GoalsPlan, recipes);
            RefreshLabels(ViewPlan, recipes);
        }
        var currentView = view == viewFingerprint ? ViewPlan : null;
        return new Export
        {
            goalsPlan = GoalsPlan,
            viewPlan = currentView,
            plan = document.goals.Count > 0 ? GoalsPlan : currentView,
            goalsPlanStatus = document.migrationIssues.Count > 0 ? "invalid" : "current",
            viewPlanStatus = view == viewFingerprint ? "current" : "pending",
            goalBuilds = GoalBuilds,
            viewBuilds = ViewBuilds
        };
    }

    static KeeperPlanner.Goal BrowserGoal(RecipeIndex index, KeeperRecipes.Page page)
    {
        if (string.IsNullOrEmpty(page.item))
            return null;
        var selected = KeeperRecipes.Selected(index.Options(page.item), page);
        var output = selected == null ? null : KeeperRecipes.Output(selected, page.item);
        // The card shows one batch. Old quantity drafts belong to archived planner state.
        return new KeeperPlanner.Goal
        {
            id = "preview",
            item = output == null ? page.item : output.id,
            recipe = selected == null ? null : selected.id,
            quantity = output == null ? 1 : Math.Max(1, Math.Min(KeeperPlanState.MaxQuantity, output.count))
        };
    }

    void RefreshLabels(KeeperPlanner.Result result, List<Recipe> recipes)
    {
        if (result == null)
            return;
        foreach (var node in result.nodes)
        {
            node.name = Name(node.item);
            var recipe = recipes.FirstOrDefault(r => r.id == node.recipe);
            if (recipe != null)
                node.note = KeeperPlanner.RecipeNote(recipe);
        }
        result.warnings = result.warningNodes.Select(i => result.nodes[i])
            .Select(n => Name(n.item) + ": " + n.note).ToList();
    }
}
