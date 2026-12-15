using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    public interface IRecipeLookup
    {
        int Generation
        {
            get;
        }
        int AvailabilityVersion
        {
            get;
        }
        ItemAmount Item(string id);
        ItemQualities Qualities(string id);
        RecipeDefinition BuildingForStation(string id);
        ReadOnlyCollection<RecipeDefinition> Exact(string id);
        ReadOnlyCollection<RecipeDefinition> Options(string item);
        string MethodKey(RecipeDefinition recipe);
        ReadOnlyCollection<RecipeDefinition> Methods(string item, bool preferExact = false);
        RecipeUseGroups GroupedUses(string item, bool throughIngredients);
        ReadOnlyCollection<RecipeUse> Uses(string item, bool throughIngredients);
        ReadOnlyCollection<RecipeDefinition> QualityVariants(RecipeDefinition recipe, ItemAmount need, string item);
        ReadOnlyCollection<ItemAmount> Search(string text, Func<string, string> name);
    }

    // Refresh after catalog extraction and availability updates, before any UI/export reads.
    // Cached collections are read-only views, allocated once per cache entry.
    // Recipe DTOs remain owned and updated by the catalog reader.
    public sealed class RecipeIndex : IRecipeLookup
    {
        readonly Dictionary<string, List<RecipeDefinition>> families = new Dictionary<string, List<RecipeDefinition>>();
        readonly Dictionary<string, List<RecipeDefinition>> exact = new Dictionary<string, List<RecipeDefinition>>();
        static readonly ReadOnlyCollection<RecipeDefinition> EmptyRecipes = new List<RecipeDefinition>().AsReadOnly();
        readonly Dictionary<string, ReadOnlyCollection<RecipeDefinition>> exactViews = new Dictionary<string, ReadOnlyCollection<RecipeDefinition>>();
        readonly Dictionary<string, ItemAmount> items = new Dictionary<string, ItemAmount>();
        readonly Dictionary<string, ItemQualities> itemQualities = new Dictionary<string, ItemQualities>();
        readonly Dictionary<string, List<RecipeDefinition>> stationBuildings = new Dictionary<string, List<RecipeDefinition>>();
        readonly Dictionary<string, RecipeDefinition> selectedBuildings = new Dictionary<string, RecipeDefinition>();
        readonly Dictionary<string, string> methodKeys = new Dictionary<string, string>();
        readonly Dictionary<string, ReadOnlyCollection<RecipeDefinition>> options = new Dictionary<string, ReadOnlyCollection<RecipeDefinition>>();
        readonly Dictionary<string, ReadOnlyCollection<RecipeDefinition>> methods = new Dictionary<string, ReadOnlyCollection<RecipeDefinition>>();
        readonly Dictionary<Tuple<string, string, string>, ReadOnlyCollection<RecipeDefinition>> qualities = new Dictionary<Tuple<string, string, string>, ReadOnlyCollection<RecipeDefinition>>();
        readonly List<ItemAmount> searchable = new List<ItemAmount>();
        RecipeApplications applications = new RecipeApplications();
        bool[] availability = new bool[0];
        string query;
        ReadOnlyCollection<ItemAmount> matches;
        public int Generation
        {
            get; private set;
        }
        public int AvailabilityVersion
        {
            get; private set;
        }
        bool initialized;

        public void Refresh(List<RecipeDefinition> recipes, int generation)
        {
            if (!initialized || generation != Generation || availability.Length != recipes.Count * 2)
            {
                initialized = true;
                Generation = generation;
                families.Clear();
                exact.Clear();
                exactViews.Clear();
                items.Clear();
                itemQualities.Clear();
                stationBuildings.Clear();
                methodKeys.Clear();
                searchable.Clear();
                applications = new RecipeApplications();
                var searchFamilies = new HashSet<string>();
                foreach (var recipe in recipes)
                {
                    methodKeys[recipe.id] = KeeperRecipes.Method(recipe);
                    applications.Add(recipe);
                    if (recipe.building && recipe.catalogEnabled && !string.IsNullOrEmpty(recipe.builtObjectId))
                        Add(stationBuildings, recipe.builtObjectId, recipe);
                    foreach (var part in recipe.output.Concat(recipe.needs))
                    {
                        ItemAmount previous;
                        if (!items.TryGetValue(part.id, out previous) || string.IsNullOrEmpty(previous.name))
                            items[part.id] = part;
                    }
                    if (recipe.catalogEnabled)
                        foreach (var item in recipe.output.Concat(recipe.needs))
                        {
                            string family = KeeperRecipes.Family(item.id);
                            ItemQualities previous;
                            itemQualities.TryGetValue(family, out previous);
                            itemQualities[family] = previous.Union(ItemQualities.ForPart(item));
                            if (searchFamilies.Add(KeeperRecipes.Family(item.id))) searchable.Add(item);
                        }
                    foreach (var output in recipe.output)
                    {
                        Add(exact, output.id, recipe);
                        string family = KeeperRecipes.Family(output.id);
                        Add(families, family, recipe);
                    }
                }
                foreach (string id in ItemKnowledge.Items)
                {
                    if (!items.ContainsKey(id)) items[id] = new ItemAmount { id = id };
                    if (searchFamilies.Add(KeeperRecipes.Family(id))) searchable.Add(items[id]);
                }
                foreach (var pair in exact)
                    exactViews[pair.Key] = pair.Value.AsReadOnly();
                if (availability.Length != recipes.Count * 2)
                    availability = new bool[recipes.Count * 2];
                Invalidate();
            }
            bool changed = false;
            for (int i = 0; i < recipes.Count; i++)
            {
                if (availability[i * 2] != recipes[i].unlocked || availability[i * 2 + 1] != recipes[i].stationPresent)
                    changed = true;
                availability[i * 2] = recipes[i].unlocked;
                availability[i * 2 + 1] = recipes[i].stationPresent;
            }
            if (changed)
            {
                AvailabilityVersion++;
                Invalidate();
            }
        }
        void Invalidate()
        {
            options.Clear();
            methods.Clear();
            qualities.Clear();
            selectedBuildings.Clear();
            applications.Invalidate();
            query = null;
            matches = null;
        }
        static void Add(Dictionary<string, List<RecipeDefinition>> index, string key, RecipeDefinition recipe)
        {
            List<RecipeDefinition> list;
            if (!index.TryGetValue(key, out list))
                index[key] = list = new List<RecipeDefinition>();
            if (!list.Contains(recipe))
                list.Add(recipe);
        }
        public ItemAmount Item(string id)
        {
            ItemAmount item;
            return items.TryGetValue(id, out item) ? item : null;
        }
        public ItemQualities Qualities(string id)
        {
            ItemQualities result;
            return itemQualities.TryGetValue(KeeperRecipes.Family(id), out result) ? result : new ItemQualities();
        }
        public RecipeDefinition BuildingForStation(string id)
        {
            RecipeDefinition result;
            List<RecipeDefinition> candidates;
            if (!selectedBuildings.TryGetValue(id, out result))
                selectedBuildings[id] = result = stationBuildings.TryGetValue(id, out candidates)
                    ? candidates.OrderBy(r => !r.unlocked).ThenBy(r => !r.stationPresent).ThenBy(r => r.id, StringComparer.Ordinal).FirstOrDefault()
                    : null;
            return result;
        }
        public ReadOnlyCollection<RecipeDefinition> Exact(string id)
        {
            ReadOnlyCollection<RecipeDefinition> list;
            return exactViews.TryGetValue(id, out list) ? list : EmptyRecipes;
        }
        public ReadOnlyCollection<RecipeDefinition> Options(string item)
        {
            string family = KeeperRecipes.Family(item);
            ReadOnlyCollection<RecipeDefinition> result;
            List<RecipeDefinition> candidates;
            if (!options.TryGetValue(family, out result))
            {
                result = KeeperRecipes.Options(families.TryGetValue(family, out candidates) ? candidates : new List<RecipeDefinition>(), item).AsReadOnly();
                options[family] = result;
            }
            return result;
        }
        public string MethodKey(RecipeDefinition recipe)
        {
            return methodKeys[recipe.id];
        }
        public ReadOnlyCollection<RecipeDefinition> Methods(string item, bool preferExact = false)
        {
            string key = preferExact ? "=" + item : item;
            ReadOnlyCollection<RecipeDefinition> result;
            if (!methods.TryGetValue(key, out result))
            {
                var ordered = KeeperRecipes.OrderedMethods(Options(item), item, preferExact);
                methods[key] = result = ordered.GroupBy(MethodKey).Select(g => g.First()).ToList().AsReadOnly();
            }
            return result;
        }
        public ReadOnlyCollection<RecipeUse> Uses(string item, bool throughIngredients)
        {
            return GroupedUses(item, throughIngredients).All;
        }
        public RecipeUseGroups GroupedUses(string item, bool throughIngredients)
        {
            return applications.For(item, throughIngredients);
        }
        public ReadOnlyCollection<RecipeDefinition> QualityVariants(RecipeDefinition recipe, ItemAmount need, string item)
        {
            var key = Tuple.Create(recipe.id, need.id, KeeperRecipes.Family(item));
            ReadOnlyCollection<RecipeDefinition> result;
            if (!qualities.TryGetValue(key, out result))
            {
                string method = MethodKey(recipe);
                var group = Options(item).Where(r => MethodKey(r) == method).ToList();
                qualities[key] = result = KeeperRecipes.QualityVariants(group, recipe, need, item).AsReadOnly();
            }
            return result;
        }
        public ReadOnlyCollection<ItemAmount> Search(string text, Func<string, string> name)
        {
            text = KeeperText.SearchSpelling(text).Trim();
            if (matches == null || text != query)
            {
                query = text;
                matches = searchable.Where(p => (KeeperText.SearchSpelling(name(p.id)) + " " + p.id).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(p => name(p.id)).ToList().AsReadOnly();
            }
            return matches;
        }
    }
}
