using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    // One building can be offered by several blueprint desks at different prices.
    public sealed class ConstructionSites
    {
        public sealed class Site
        {
            public RecipeDefinition recipe;
            public string zone;
            public List<ItemAmount> differences;
        }
        public readonly List<Site> choices = new List<Site>();
        public readonly List<ItemAmount> common = new List<ItemAmount>();
        public readonly string comparisonItem;

        public ConstructionSites(IEnumerable<RecipeDefinition> methods)
        {
            var buildings = methods.Where(r => r.building).ToList();
            if (buildings.Count == 0) return;
            var parts = buildings.ToDictionary(r => r, r => r.needs.ToLookup(p => KeeperRecipes.FormulaParts(new[] { p })));
            var first = parts[buildings[0]];
            var shared = new HashSet<string>(first.Where(group =>
                parts.Values.All(set => set[group.Key].Count() == group.Count())).Select(group => group.Key));
            common.AddRange(first.Where(group => shared.Contains(group.Key)).SelectMany(group => group));
            foreach (var recipe in buildings)
            {
                var differences = parts[recipe].Where(group => !shared.Contains(group.Key)).SelectMany(group => group).ToList();
                var zones = (recipe.buildZones ?? new List<string>()).Where(z => !string.IsNullOrEmpty(z)).Distinct();
                foreach (var zone in zones.DefaultIfEmpty())
                    choices.Add(new Site { recipe = recipe, zone = zone, differences = differences });
            }
            if (choices.All(site => site.differences.Count == 1) &&
                choices.Select(site => site.differences[0].id).Distinct().Count() == 1 &&
                choices.All(site => site.differences[0].acceptedItems == null && !site.differences[0].uncertain &&
                    string.IsNullOrEmpty(site.differences[0].quantityRule)))
                comparisonItem = choices[0].differences[0].id;
        }
        public Site Selected(RecipeDefinition recipe, string zone)
        {
            return choices.FirstOrDefault(site => site.recipe.id == recipe.id && site.zone == zone)
                ?? choices.FirstOrDefault(site => site.recipe.id == recipe.id);
        }
    }
}
