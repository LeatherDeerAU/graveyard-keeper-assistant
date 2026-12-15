using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    public enum ItemState { Owned, Stored, Unknown, Technology, Locked, Station, Materials, Ready }

    // Observed facts only. Owning an item never proves a conversation or hand-in.
    public sealed class ItemAvailability
    {
        public string Item { get; private set; }
        public int Required { get; private set; }
        public int Backpack { get; private set; }
        public Store Storage { get; private set; }
        public RecipeDefinition Recipe { get; private set; }
        public ItemState State { get; private set; }

        public static int Count(IEnumerable<ItemAmount> items, string id)
        {
            return (int)Math.Min(int.MaxValue, items.Where(i => i.id == id && !i.uncertain && i.count > 0)
                .Sum(i => (long)i.count));
        }
        public static ItemAvailability Check(IGameSnapshotView snapshot, IRecipeLookup index,
            string item, int required = 1, IEnumerable<string> recipeIds = null)
        {
            if (required < 1) throw new ArgumentOutOfRangeException("required");
            var result = new ItemAvailability { Item = item, Required = required, Backpack = Count(snapshot.Inventory, item) };
            result.Storage = snapshot.Stores.FirstOrDefault(s => Count(s.items, item) > 0);
            var recipes = index.Exact(item).Where(r => r.catalogEnabled && !KeeperRecipes.ReturnsExistingItem(r) &&
                (recipeIds == null || recipeIds.Contains(r.id)) && NetOutput(r, item) > 0).ToList();
            result.Recipe = recipes.OrderBy(KeeperRecipes.IsRecovery).ThenByDescending(r => r.unlocked).ThenByDescending(r => r.stationPresent)
                .ThenByDescending(r => MaterialsReady(snapshot, r, item, Math.Max(1, required - result.Backpack)))
                .ThenBy(r => KeeperRecipes.IsFallbackSource(r, item)).ThenBy(r => KeeperRecipes.ProductionPreference(r, item))
                .ThenBy(r => r.id, StringComparer.Ordinal).FirstOrDefault();
            var recipe = result.Recipe;
            result.State = result.Backpack >= required ? ItemState.Owned
                : result.Storage != null ? ItemState.Stored
                : recipe == null ? ItemState.Unknown
                : !recipe.unlocked ? (!string.IsNullOrEmpty(recipe.technologyId) ? ItemState.Technology : ItemState.Locked)
                : !recipe.stationPresent ? ItemState.Station
                : !MaterialsReady(snapshot, recipe, item, required - result.Backpack) ? ItemState.Materials : ItemState.Ready;
            return result;
        }
        static int NetOutput(RecipeDefinition recipe, string item)
        {
            // Returning a stamp or tool as a catalyst is not a way of obtaining it.
            return recipe.output.Where(i => i.id == item).Sum(i => i.count) - recipe.needs.Where(i => i.id == item).Sum(i => i.count);
        }
        static bool Exact(ItemAmount amount)
        {
            return !amount.uncertain && amount.count > 0 && string.IsNullOrEmpty(amount.quantityRule) &&
                (amount.acceptedItems == null || amount.acceptedItems.Count == 0);
        }
        static bool MaterialsReady(IGameSnapshotView snapshot, RecipeDefinition recipe, string item, int quantity)
        {
            var outputs = recipe.output.Where(i => i.id == item).ToList();
            if (recipe.uncertain || outputs.Count == 0 || outputs.Any(i => !Exact(i)) || recipe.needs.Any(i => !Exact(i))) return false;
            long batches = (long)Math.Ceiling((double)quantity / NetOutput(recipe, item));
            foreach (var needs in recipe.needs.GroupBy(i => i.id))
            {
                long perBatch = needs.Sum(i => (long)i.count);
                var returns = recipe.output.Where(i => i.id == needs.Key).ToList();
                if (returns.Any(i => !Exact(i))) return false;
                long returned = returns.Sum(i => (long)i.count);
                long required = perBatch + Math.Max(0, perBatch - returned) * (batches - 1);
                if (Count(snapshot.Inventory, needs.Key) < required) return false;
            }
            return true;
        }
    }
}
