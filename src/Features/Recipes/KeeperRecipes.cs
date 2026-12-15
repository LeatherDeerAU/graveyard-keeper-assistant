using System;
using System.Collections.Generic;
using System.Linq;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;
using Part = KeeperAssistantMod.Core.ItemAmount;

// Recipe browsing never consumes inventory or changes saved goals.
public static class KeeperRecipes
{
    // Reserve exact-quality stacks before alternatives, sharing the pool across the recipe.
    // Each result is the amount of that requirement covered for one operation.
    public static long[] CarriedForRecipe(Recipe recipe, KeeperAssistantMod.Core.SnapshotInventory inventory)
    {
        var result = new long[recipe.needs.Count];
        var remaining = new Dictionary<string, long>();
        var parts = Enumerable.Range(0, recipe.needs.Count).OrderBy(i =>
            recipe.needs[i].acceptedItems == null ? 1 : Math.Max(1, recipe.needs[i].acceptedItems.Count));
        foreach (int i in parts)
        {
            var part = recipe.needs[i];
            IEnumerable<string> ids = part.acceptedItems;
            if (part.acceptedItems == null || part.acceptedItems.Count == 0) ids = new[] { part.id };
            foreach (string id in ids)
            {
                long count;
                if (!remaining.TryGetValue(id, out count)) count = inventory.InBackpack(id);
                long take = Math.Min(count, Math.Max(0, part.count - result[i]));
                result[i] += take;
                remaining[id] = count - take;
                if (result[i] >= part.count) break;
            }
        }
        return result;
    }
    public const string WheatPlanting = "garden_wheat_planting_1";
    static readonly string[] StarSuffixes = { " · ★★★", " · ★★", " · ★" };
    public sealed class Page
    {
        public string item, recipe;
        public string buildZone;
        public string saleItem, saleBuyer;
        public enum Section { Default, Craft, Uses, Sale }
        public Section section;
        public bool stockOrigin;
        public int saleQuantity = 1;
        // Quest links show a required item; search links favor its exact quality.
        public bool preferExact = true;
        public bool graph, methodsOpen, gatheringOpen, gatheringSourcesOpen;
        public bool showCraftUses = true;
        public bool showUses, showIndirectUses, showStudyUses, showStudyChains, showBuildings;
        public int directUseLimit = 4, indirectUseLimit = 5, studyUseLimit = 5, studyChainLimit = 5, buildingUseLimit = 4;
        // Remember this recipe's position in notebook units across scale changes.
        public float scrollY;
        public List<string> expanded = new List<string>();
        // Goal navigation context: lets a nested ingredient page offer "track this step"
        // with the quantity actually missing from the original goal.
        public string stepGoalId;
        public int stepQuantity;
        public string stepParentItem, stepParentRecipe;
        public int stepParentQuantity;
        // Legacy handoff field; no active UI reads or writes it.
        public Dictionary<string, string> ingredients = new Dictionary<string, string>();
    }
    public sealed class Browser
    {
        public Page page = new Page();
        public float searchScrollY;
        public List<Page> history = new List<Page>();
        public void Search()
        {
            page = new Page();
            searchScrollY = 0;
            history.Clear();
        }
        public void Open(string item, bool child)
        {
            if (child && page.item != null)
                history.Add(page);
            else
            {
                searchScrollY = 0;
                history.Clear();
            }
            page = new Page { item = item };
        }
        public void Back()
        {
            if (page.graph)
            {
                page.graph = false;
                return;
            }
            page = history.Count == 0 ? new Page() : history[history.Count - 1];
            if (history.Count > 0)
                history.RemoveAt(history.Count - 1);
        }
    }
    public static int Quality(string id)
    {
        return id != null && id.Length > 2 && id[id.Length - 2] == ':' && id[id.Length - 1] >= '1' && id[id.Length - 1] <= '3' ? id[id.Length - 1] - '0' : 0;
    }
    public static string Family(string id)
    {
        return Quality(id) > 0 ? id.Substring(0, id.Length - 2) : id;
    }
    public static IEnumerable<string> FamilyItems(string item)
    {
        string family = Family(item);
        if (string.IsNullOrEmpty(family)) yield break;
        yield return family;
        for (int quality = 1; quality <= 3; quality++) yield return family + ":" + quality;
    }
    public static string Title(string name)
    {
        string title = KeeperText.ItemSpelling(name ?? "");
        while (title.IndexOf(" · ", StringComparison.Ordinal) >= 0)
        {
            string match = null;
            foreach (string suffix in StarSuffixes)
                if (title.EndsWith(suffix, StringComparison.Ordinal)) match = suffix;
            foreach (string suffix in KeeperAssistantMod.Localization.ModText.QualitySuffixes)
                if ((match == null || suffix.Length > match.Length) && title.EndsWith(suffix, StringComparison.Ordinal))
                    match = suffix;
            if (match == null) break;
            title = title.Substring(0, title.Length - match.Length);
        }
        return title;
    }
    public static bool Matches(Part p, string item)
    {
        return Family(p.id) == Family(item);
    }
    public static bool ReturnsExistingItem(Recipe recipe)
    {
        // Balance IDs fix_<item> and rem_<item> repair or return an existing grave
        // decoration. Their output is not a source of a newly manufactured item.
        // Classify the exported IDs too, so old catalogs follow the same rule.
        return recipe.output.Any(p => recipe.id == "fix_" + p.id || recipe.id == "rem_" + p.id);
    }
    public static bool IsDismantling(Recipe recipe)
    {
        return recipe.id != null && recipe.id.StartsWith("destroy_", StringComparison.Ordinal);
    }
    public static bool IsRecovery(Recipe recipe)
    {
        // The same furnaces handle raw ore, scrap metal and broken glass.
        return IsDismantling(recipe) || recipe.needs.Any(p => p.id == "detail_trash"
            || p.id == "glass_broken" || p.id == "broken_sword");
    }
    public static List<Recipe> Options(IEnumerable<Recipe> recipes, string item)
    {
        var candidates = recipes.Where(r => r.catalogEnabled && !ReturnsExistingItem(r) && r.output.Any(p => Matches(p, item)) && !r.needs.Any(p => Matches(p, item)));
        return Ranked(candidates, Family(item), false).ToList();
    }
    public static bool IsGardenBed(string station)
    {
        return station == "garden_empty" || station == "garden_empty_stick" || station == "vineyard_grapes_stick";
    }
    public static bool IsBaseHarvest(string crop, string seed, string drop, string chance, float defaultChance = 1f)
    {
        int quality = Quality(seed);
        if (Family(crop) != Family(drop)) return false;
        if (string.IsNullOrEmpty(chance)) return defaultChance >= 1f;
        if (chance == "1") return true;
        // Quality beds also list bonus drops from lower-grade seed. Only the base yield
        // belongs to the ordinary planting recipe; fertilizer bonuses are conditional.
        return Quality(drop) == quality && chance.Replace(" ", "") ==
            "Ife(WGOpar(\"seed_qual\")," + quality + ")";
    }
    public static bool IsManualPlanting(Recipe r)
    {
        return r.stations.Any(IsGardenBed) && r.needs.Any(p => Family(p.id).EndsWith("_seed", StringComparison.Ordinal));
    }
    public static bool IsSpecialistMethod(Recipe r)
    {
        return r.stations.Count > 0 && r.stations.All(s => s.IndexOf("zombie", StringComparison.Ordinal) >= 0 ||
            s.StartsWith("refugee_", StringComparison.Ordinal));
    }
    static int MethodPriority(Recipe r)
    {
        if (r.unlocked && IsManualPlanting(r)) return -1;
        if (!r.stationPresent && IsSpecialistMethod(r)) return 3;
        if (!r.unlocked) return 2;
        return r.stationPresent ? 0 : 1;
    }
    // A workbench shortcut promises the hovered method. A ranked fallback would
    // silently replace repairs and sharpening with manufacturing recipes.
    public static string InspectOutput(KeeperAssistantMod.Features.Recipes.IRecipeLookup index, Recipe method)
    {
        if (method == null || method.hidden || (method.needsUnlock && !method.unlocked) || method.output.Count == 0)
            return null;
        string item = method.output[0].id;
        if (string.IsNullOrEmpty(item)) return null;
        foreach (var option in index.Options(item))
            if (option.id == method.id) return item;
        return null;
    }
    public static Recipe Selected(IEnumerable<Recipe> options, Page page)
    {
        var available = options.ToList();
        var explicitChoice = available.FirstOrDefault(r => r.id == page.recipe);
        if (explicitChoice != null) return explicitChoice;
        return Ranked(available, page.item, page.preferExact).FirstOrDefault();
    }
    // Recycling goo needs four failed mixtures. A study reward is incidental.
    // Keep these as alternatives whenever the player can use a direct source.
    public static bool IsFallbackSource(Recipe r, string item)
    {
        return (r.id != null && r.id.StartsWith("alch:", StringComparison.Ordinal) && r.needs.Any(p => p.id != null && p.id.StartsWith("goo_", StringComparison.Ordinal)))
            || (Family(item) == "story" && r.stations.Contains("mf_alchemy_survey"));
    }
    public static int ProductionPreference(Recipe r, string item)
    {
        // Interchangeable sources on the same alchemy apparatus. Ordinary
        // gathering and composting supply these without spending a rare organ.
        if (r.id != null && r.id.StartsWith("alch:", StringComparison.Ordinal) && r.needs.Count == 1)
        {
            switch (r.needs[0].id)
            {
                case "crop_waste": case "maggot": case "flw_chamomile": case "flw_dandelion":
                case "shr_agaric": return -1;
                case "faceted_emerald": case "heart_dark": case "brain_dark": case "intestine_dark": return 1;
            }
        }
        switch (Family(item))
        {
            case "paper_clean":
                if (r.needs.Any(p => p.id == "skroll_skin_pig")) return -1;
                return r.needs.Any(p => p.id == "book_ruined_1") ? 1 : 0;
            case "black_paint":
                if (r.needs.Any(p => p.id == "powder_graphite")) return -2;
                return r.needs.Any(p => p.id == "ash") ? -1 : 0;
            case "white_paint": return r.needs.Any(p => p.id == "powder_white") ? -1 : 0;
            case "drop_oil": return r.id == "use:seed_oil" ? -1 : 0;
            case "cup_beer": return r.stations.Contains("brewing_stand") ? -1 : 0;
            default: return 0;
        }
    }
    static IOrderedEnumerable<Recipe> Ranked(IEnumerable<Recipe> recipes, string item, bool preferExact)
    {
        return recipes.OrderBy(IsRecovery)
            .ThenBy(r => Math.Max(MethodPriority(r), IsFallbackSource(r, item) ? 1 : -1))
            .ThenBy(r => IsFallbackSource(r, item))
            .ThenBy(r => preferExact && r.output.Any(p => p.id == item) ? 0 : 1)
            .ThenBy(IsSpecialistMethod).ThenBy(r => ProductionPreference(r, item))
            .ThenBy(r => r.output.Any(p => p.id == item) ? 0 : 1)
            .ThenBy(r => r.uncertain).ThenBy(r => r.id, StringComparer.Ordinal);
    }
    public static List<Recipe> OrderedMethods(IEnumerable<Recipe> methods, string item, bool preferExact = false)
    {
        return Ranked(methods, item, preferExact).ToList();
    }
    // Only quality suffixes may differ inside a method. Different quantities, stations,
    // conditions and byproducts remain separate recipes.
    public static string Method(Recipe r)
    {
        if (r.building) return "build/" + r.id;
        return string.Join("|", r.stations.OrderBy(x => x).ToArray()) + "/" + r.condition + "/" +
            string.Join("|", r.needs.Select(p => Family(p.id) + "=" + p.count + ":" + p.quantityRule).OrderBy(x => x).ToArray()) + "/" +
            string.Join("|", r.output.Select(p => Family(p.id) + "=" + p.count + ":" + p.quantityRule).OrderBy(x => x).ToArray());
    }
    internal static string FormulaParts(IEnumerable<Part> parts)
    {
        return string.Join("|", parts.Select(p => p.id + "=" + p.count + ":" + p.uncertain + ":" + p.quantityRule + ":" +
            (p.acceptedItems == null ? "" : string.Join(",", p.acceptedItems.OrderBy(id => id, StringComparer.Ordinal).ToArray())))
            .OrderBy(value => value, StringComparer.Ordinal).ToArray());
    }
    public static Recipe VariantForMethod(IEnumerable<Recipe> options, Recipe method, string item)
    {
        string key = Method(method);
        return options.FirstOrDefault(r => Method(r) == key && r.output.Any(p => p.id == item)) ?? method;
    }
    public static Part Output(Recipe r, string item)
    {
        return r.output.FirstOrDefault(p => p.id == item) ?? r.output.First(p => Matches(p, item));
    }
    public static List<Recipe> QualityVariants(List<Recipe> options, Recipe current, Part need, string item)
    {
        var variants = options.Where(r => Method(r) == Method(current)).ToList();
        if (variants.Select(r => Output(r, item).id).Distinct().Count() < 2)
            return new List<Recipe>();
        // Don't infer causality when several inputs change together.
        var varying = current.needs.Where(n => variants.Select(r => r.needs.FirstOrDefault(p => Family(p.id) == Family(n.id)))
            .Where(p => p != null).Select(p => p.id).Distinct().Count() > 1).ToList();
        if (varying.Count != 1 || Family(varying[0].id) != Family(need.id))
            return new List<Recipe>();
        return variants.Where(r => Quality(Output(r, item).id) > 0 && r.needs.Any(p => Family(p.id) == Family(need.id) && Quality(p.id) > 0))
            .GroupBy(r => r.needs.First(p => Family(p.id) == Family(need.id)).id).Select(g => g.First())
            .OrderBy(r => Quality(r.needs.First(p => Family(p.id) == Family(need.id)).id)).ToList();
    }
    public static long? Batches(Recipe r, Part output, long required)
    {
        if (r.uncertain || output.uncertain || !string.IsNullOrEmpty(output.quantityRule) || output.count <= 0 || required < 1)
            return null;
        return required / output.count + (required % output.count == 0 ? 0 : 1);
    }
}
