using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed class RecipeChain
    {
        public sealed class Branch
        {
            public readonly string key;
            public readonly ItemAmount need, output;
            public readonly long required;
            public readonly bool open;
            public readonly RecipeDefinition recipe;
            public readonly long? batches;
            public readonly ReadOnlyCollection<Branch> children;
            internal Branch(string key, ItemAmount need, long required, bool open, RecipeDefinition recipe,
                ItemAmount output, long? batches, ReadOnlyCollection<Branch> children)
            {
                this.key = key;
                this.need = need;
                this.required = required;
                this.open = open;
                this.recipe = recipe;
                this.output = output;
                this.batches = batches;
                this.children = children;
            }
        }
        static readonly ReadOnlyCollection<Branch> EmptyBranches = new List<Branch>().AsReadOnly();
        readonly IRecipeLookup index;
        string fingerprint;
        ReadOnlyCollection<Branch> branches;
        public RecipeChain(IRecipeLookup index)
        {
            this.index = index;
        }
        public ReadOnlyCollection<Branch> Get(KeeperRecipes.Page page, RecipeDefinition recipe)
        {
            string next = index.Generation + "/" + index.AvailabilityVersion + "/" + page.item + "/" + recipe.id + "/" +
                string.Join("|", page.expanded.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            if (next != fingerprint)
            {
                fingerprint = next;
                branches = Build(recipe, 1, "root", new HashSet<string> { KeeperRecipes.Family(page.item) }, 0, new HashSet<string>(page.expanded));
            }
            return branches;
        }
        ReadOnlyCollection<Branch> Build(RecipeDefinition recipe, long batches, string prefix, HashSet<string> path, int depth, HashSet<string> expanded)
        {
            var result = new List<Branch>();
            for (int i = 0; i < recipe.needs.Count; i++)
            {
                var need = recipe.needs[i];
                string key = prefix + "/" + i;
                long required = need.count > 0 && batches <= long.MaxValue / Math.Max(1, need.count) ? batches * need.count : 0;
                bool open = expanded.Contains(key);
                RecipeDefinition childRecipe = null;
                ItemAmount output = null;
                long? childBatches = null;
                var children = EmptyBranches;
                if (depth < 5 && !path.Contains(KeeperRecipes.Family(need.id)))
                {
                    // Balance destroy_* recipes recover materials from finished items.
                    // Keep them in the item browser, but never select them automatically here.
                    // Reject a cyclic source before adding its ingredients to the visible tree.
                    var options = index.Options(need.id).Where(r => !KeeperRecipes.IsDismantling(r)
                        && !r.needs.Any(p => path.Contains(KeeperRecipes.Family(p.id))
                            || KeeperRecipes.Family(p.id) == KeeperRecipes.Family(need.id)));
                    childRecipe = KeeperRecipes.Selected(options, new KeeperRecipes.Page { item = need.id });
                }
                if (open && childRecipe != null)
                {
                    output = KeeperRecipes.Output(childRecipe, need.id);
                    childBatches = need.uncertain ? null : KeeperRecipes.Batches(childRecipe, output, required);
                    if (childBatches.HasValue)
                    {
                        var next = new HashSet<string>(path);
                        next.Add(KeeperRecipes.Family(need.id));
                        children = Build(childRecipe, childBatches.Value, key, next, depth + 1, expanded);
                    }
                }
                result.Add(new Branch(key, need, required, open, childRecipe, output, childBatches, children));
            }
            return result.AsReadOnly();
        }
    }
}
