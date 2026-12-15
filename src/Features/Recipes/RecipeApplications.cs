using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed class RecipeUse
    {
        public readonly ItemAmount Output;
        public readonly RecipeDefinition Recipe;
        public readonly string[] Via;
        public readonly bool InvolvesResearch, RequiresStudyReward;
        internal RecipeUse[] Alternatives;
        internal int Frequency(IReadOnlyDictionary<string, int> completions)
        {
            int count;
            return completions != null && completions.TryGetValue(Recipe.id, out count) ? count : 0;
        }
        internal RecipeUse Preferred(IReadOnlyDictionary<string, int> completions)
        {
            var best = this;
            if (Alternatives != null)
                foreach (var other in Alternatives)
                    if (other.Frequency(completions) > best.Frequency(completions)) best = other;
            return best;
        }
        // Match the exact accepted quality, except when the request covers a whole family.
        public long? InputCount(string item)
        {
            long count = 0;
            foreach (var part in Recipe.needs)
            {
                if (!RecipeApplications.ActualIds(part).Any(id => id == item || KeeperRecipes.Family(id) == item)) continue;
                if (part.uncertain || part.count <= 0 || !string.IsNullOrEmpty(part.quantityRule)) return null;
                count += part.count;
            }
            return count > 0 ? (long?)count : null;
        }
        public string BuildingSize()
        {
            if (!Recipe.building) return null;
            var size = System.Text.RegularExpressions.Regex.Match(Output.id, @"_([1-9][0-9]*)x([1-9][0-9]*)$");
            return size.Success ? size.Groups[1].Value + "×" + size.Groups[2].Value : null;
        }
        internal RecipeUse(ItemAmount output, RecipeDefinition recipe, string[] via, bool involvesResearch, bool requiresStudyReward)
        {
            Output = output;
            Recipe = recipe;
            Via = via;
            InvolvesResearch = involvesResearch;
            RequiresStudyReward = requiresStudyReward;
        }
    }

    public sealed class RecipeUseGroups
    {
        public readonly ReadOnlyCollection<RecipeUse> Craft, Research, All;
        public readonly int NearbyCraftCount, NearbyStudyCount;
        // A completion is a batch, regardless of the number of items produced.
        // Keep the game's catalogue order for equally useful choices.
        public List<RecipeUse> RankedCraft(IReadOnlyDictionary<string, int> completions)
        {
            return Craft.Where(u => !u.Recipe.building)
                .Select(u => u.Preferred(completions))
                .OrderByDescending(u => u.Recipe.unlocked)
                .ThenByDescending(u => u.Frequency(completions))
                .ThenByDescending(u => u.Recipe.stationPresent)
                .ToList();
        }
        internal RecipeUseGroups(IEnumerable<RecipeUse> crafting, IEnumerable<RecipeUse> research)
        {
            Craft = crafting.ToList().AsReadOnly();
            Research = research.ToList().AsReadOnly();
            NearbyCraftCount = Craft.TakeWhile(u => u.Via.Length <= 1).Count();
            NearbyStudyCount = Research.TakeWhile(u => u.Via.Length <= 1).Count();
            All = Craft.Concat(Research).GroupBy(u => KeeperRecipes.Family(u.Output.id))
                .Select(g => g.First()).ToList().AsReadOnly();
        }
    }

    // Follow actual input IDs. Only the initial query may represent a whole quality family.
    internal sealed class RecipeApplications
    {
        readonly Dictionary<string, List<RecipeDefinition>> byItem = new Dictionary<string, List<RecipeDefinition>>();
        readonly Dictionary<string, List<RecipeDefinition>> byFamily = new Dictionary<string, List<RecipeDefinition>>();
        readonly Dictionary<string, RecipeUseGroups> direct = new Dictionary<string, RecipeUseGroups>();
        string expandedItem;
        RecipeUseGroups indirect;

        public void Add(RecipeDefinition recipe)
        {
            if (!recipe.catalogEnabled || KeeperRecipes.ReturnsExistingItem(recipe)) return;
            var ids = recipe.needs.SelectMany(ActualIds).Distinct().ToArray();
            Index(byItem, ids, recipe);
            Index(byFamily, ids.Select(KeeperRecipes.Family).Distinct(), recipe);
        }
        internal static IEnumerable<string> ActualIds(ItemAmount part)
        {
            if (part.acceptedItems != null && part.acceptedItems.Count > 0) return part.acceptedItems;
            return new[] { part.id };
        }
        static void Index(Dictionary<string, List<RecipeDefinition>> index,
            IEnumerable<string> keys, RecipeDefinition recipe)
        {
            foreach (var key in keys)
            {
                List<RecipeDefinition> list;
                if (!index.TryGetValue(key, out list)) index[key] = list = new List<RecipeDefinition>();
                list.Add(recipe);
            }
        }
        public void Invalidate()
        {
            direct.Clear();
            expandedItem = null;
            indirect = null;
        }
        public RecipeUseGroups For(string item, bool throughIngredients)
        {
            if (throughIngredients)
            {
                if (expandedItem != item || indirect == null)
                {
                    indirect = Find(item, true);
                    expandedItem = item;
                }
                return indirect;
            }
            RecipeUseGroups result;
            if (!direct.TryGetValue(item, out result)) direct[item] = result = Find(item, false);
            return result;
        }
        RecipeUseGroups Find(string item, bool throughIngredients)
        {
            // Search crafting independently: a shorter path via a study bonus must never hide
            // an ordinary production route to the same item or any of its descendants.
            var craft = Walk(item, throughIngredients, false);
            var study = Walk(item, throughIngredients, true);
            // A recipe can legitimately use paper from wheat, or a Story from studying wheat.
            // Keep both explanations. Direct crafts already have their own row above the folds.
            if (throughIngredients)
            {
                var directCraft = new HashSet<string>(For(item, false).Craft.Select(u => KeeperRecipes.Family(u.Output.id)));
                study.RemoveAll(use => directCraft.Contains(KeeperRecipes.Family(use.Output.id)));
            }
            return new RecipeUseGroups(craft, study);
        }
        List<RecipeUse> Walk(string item, bool throughIngredients, bool allowStudy)
        {
            string origin = KeeperRecipes.Family(item);
            var start = Tuple.Create(item, false);
            var seenItems = new HashSet<Tuple<string, bool>> { start };
            var seenFamilies = new HashSet<string> { origin };
            var layer = new Dictionary<Tuple<string, bool>, RecipeUse> { { start, null } };
            var results = new List<RecipeUse>();
            bool first = true;
            while (layer.Count > 0)
            {
                var lookup = first && origin == item ? byFamily : byItem;
                var next = new Dictionary<Tuple<string, bool>, RecipeUse>();
                var uses = new List<RecipeUse>();
                foreach (var input in layer)
                {
                    List<RecipeDefinition> recipes;
                    if (!lookup.TryGetValue(input.Key.Item1, out recipes)) continue;
                    var parent = input.Value;
                    var via = first ? new string[0] : parent.Via.Concat(new[] { input.Key.Item1 }).ToArray();
                    foreach (var recipe in recipes)
                    {
                        bool atStudyTable = recipe.stations.Contains("mf_alchemy_survey");
                        if (atStudyTable && !allowStudy || !throughIngredients && allowStudy && !atStudyTable) continue;
                        foreach (var output in recipe.output)
                        {
                            if (KeeperRecipes.Family(output.id) == origin ||
                                recipe.needs.Any(n => KeeperRecipes.Matches(n, output.id))) continue;
                            bool study = (parent != null && parent.RequiresStudyReward) || IsStudyReward(recipe, output);
                            var use = new RecipeUse(output, recipe, via, atStudyTable || (parent != null && parent.InvolvesResearch), study);
                            if (use.InvolvesResearch == allowStudy) uses.Add(use);
                            if (!throughIngredients) continue;
                            foreach (var id in ActualIds(output))
                            {
                                var key = Tuple.Create(id, use.InvolvesResearch);
                                RecipeUse previous;
                                if (!seenItems.Contains(key) && (!next.TryGetValue(key, out previous) ||
                                    previous.RequiresStudyReward && !study)) next[key] = use;
                            }
                        }
                    }
                }
                foreach (var group in uses.GroupBy(u => KeeperRecipes.Family(u.Output.id)))
                {
                    if (!seenFamilies.Add(group.Key)) continue;
                    if (throughIngredients && first) continue;
                    var routes = group.Any(u => !u.RequiresStudyReward) ? group.Where(u => !u.RequiresStudyReward) : group;
                    var choice = KeeperRecipes.Selected(routes.Select(u => u.Recipe),
                        new KeeperRecipes.Page { item = group.Key });
                    var selected = routes.First(u => u.Recipe == choice);
                    if (!throughIngredients && !allowStudy && !selected.Recipe.building && group.Count() > 1)
                        selected.Alternatives = routes.Where(u => u != selected && u.Recipe.unlocked).ToArray();
                    results.Add(selected);
                }
                seenItems.UnionWith(next.Keys);
                layer = next;
                first = false;
            }
            if (!throughIngredients && !allowStudy) return results;
            return results.OrderBy(u => u.Via.Length)
                .ThenBy(u => KeeperRecipes.Title(u.Output.name ?? u.Output.id), StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(u => u.Output.id, StringComparer.Ordinal).ToList();
        }
        static bool IsStudyReward(RecipeDefinition recipe, ItemAmount output)
        {
            return KeeperRecipes.Family(output.id) == "story" && recipe.stations.Contains("mf_alchemy_survey")
                && output.quantityRule != null && output.quantityRule.IndexOf("p_naturalist", StringComparison.Ordinal) >= 0;
        }
    }
}
