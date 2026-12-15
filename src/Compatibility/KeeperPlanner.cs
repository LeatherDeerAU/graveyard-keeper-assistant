using System;
using System.Collections.Generic;
using System.Linq;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;

// Pure calculation: no game objects, inventory writes or craft execution.
public sealed class KeeperPlanner
{
    public class Goal
    {
        public string id, item, recipe; public int quantity = 10; public Dictionary<string, string> componentRecipes = new Dictionary<string, string>();
    }
    public class Node
    {
        public int index, parent = -1, depth, requested, stock, planned, batches, produced;
        public string goalId, item, name, recipe, note;
        public bool blocked;
        public int missing;
        public List<int> children = new List<int>();
        public Dictionary<int, int> providers = new Dictionary<int, int>();
    }
    public class Result
    {
        public List<Node> nodes = new List<Node>();
        public Dictionary<string, long> missing = new Dictionary<string, long>();
        public Dictionary<string, long> used = new Dictionary<string, long>();
        public List<string> warnings = new List<string>();
        public List<int> operationOrder = new List<int>();
        public List<Allocation> allocations = new List<Allocation>();
        public List<int> warningNodes = new List<int>();
    }
    public class Allocation
    {
        public string goalId, itemId; public int nodeIndex, count;
    }
    readonly Dictionary<string, string> choices;
    readonly Dictionary<string, long> pool;
    readonly Dictionary<string, long> original;
    sealed class Supply
    {
        public int node; public long count;
    }
    readonly Dictionary<string, List<Supply>> supplies = new Dictionary<string, List<Supply>>();
    readonly Dictionary<string, string> names = new Dictionary<string, string>();
    readonly Dictionary<string, List<Recipe>> candidates = new Dictionary<string, List<Recipe>>();
    readonly Result result = new Result();
    readonly IDictionary<string, KeeperRules.AcquisitionRule> acquisition;
    void Warn(Node node)
    {
        result.warningNodes.Add(node.index);
        result.warnings.Add(Name(node.item) + ": " + node.note);
    }
    public static string RecipeNote(Recipe recipe)
    {
        var blockers = new List<string>();
        if (!recipe.unlocked)
            blockers.Add("Открыть: " + (recipe.technology ?? "рецепт"));
        if (!recipe.stationPresent)
            blockers.Add("Построить / найти станцию");
        if (!string.IsNullOrEmpty(recipe.condition) && recipe.condition != "1" && recipe.condition != "True")
            blockers.Add("Проверить условие рецепта");
        return blockers.Count == 0 ? "Изготовить" : string.Join(" · ", blockers.ToArray());
    }
    public KeeperPlanner(List<Recipe> catalog, Dictionary<string, long> stock, Dictionary<string, string> alternatives, IDictionary<string, KeeperRules.AcquisitionRule> rules = null)
    {
        pool = new Dictionary<string, long>(stock);
        original = new Dictionary<string, long>(stock);
        choices = alternatives ?? new Dictionary<string, string>();
        acquisition = rules ?? KeeperRules.Acquisition;
        foreach (var r in catalog)
        {
            foreach (var p in r.output.Concat(r.needs))
                if (!names.ContainsKey(p.id) && !string.IsNullOrEmpty(p.name))
                    names[p.id] = p.name;
            foreach (var p in r.output)
            {
                List<Recipe> list;
                if (!candidates.TryGetValue(p.id, out list))
                    candidates[p.id] = list = new List<Recipe>();
                if (!list.Contains(r))
                    list.Add(r);
            }
        }
    }
    public Result Build(IEnumerable<Goal> goals)
    {
        foreach (var goal in goals)
        {
            if (goal.quantity < 1 || goal.quantity > 9999 || string.IsNullOrEmpty(goal.item))
                throw new ArgumentException("Invalid goal quantity/item");
            var scoped = goal.componentRecipes != null && goal.componentRecipes.Count > 0 ? goal.componentRecipes : choices;
            Expand(goal.item, goal.quantity, goal.recipe, -1, 0, new HashSet<string>(), scoped, goal.id);
        }
        return result;
    }
    public List<Recipe> Alternatives(string item)
    {
        List<Recipe> list;
        if (!candidates.TryGetValue(item, out list))
            return new List<Recipe>();
        return list.Where(r => !KeeperRecipes.ReturnsExistingItem(r) && r.output.Any(p => p.id == item && p.count > 0) && !r.needs.Any(p => p.id == item))
            .OrderBy(KeeperRecipes.IsRecovery).ThenBy(r => r.uncertain || r.output.Any(p => p.id == item && p.uncertain)).ThenBy(r => !r.unlocked).ThenBy(r => KeeperRecipes.IsFallbackSource(r, item)).ThenBy(r => !r.stationPresent)
            .ThenBy(r => KeeperRecipes.ProductionPreference(r, item))
            .ThenBy(r => !string.IsNullOrEmpty(r.condition) && r.condition != "1" && r.condition != "True")
            .ThenBy(r => r.needs.Sum(p => (long)p.count)).ThenBy(r => r.needs.Count).ThenBy(r => r.id, StringComparer.Ordinal).ToList();
    }
    static void Add(Dictionary<string, long> values, string item, long amount)
    {
        long value;
        values.TryGetValue(item, out value);
        values[item] = value + amount;
    }
    void TakeSources(string item, long count, Node consumer)
    {
        List<Supply> list;
        if (!supplies.TryGetValue(item, out list))
            return;
        foreach (var source in list)
        {
            long taken = Math.Min(count, source.count);
            source.count -= taken;
            count -= taken;
            if (consumer != null && taken > 0)
            {
                int previous;
                consumer.providers.TryGetValue(source.node, out previous);
                consumer.providers[source.node] = previous + (int)taken;
            }
            if (count == 0)
                break;
        }
    }
    int Expand(string item, int quantity, string forced, int parent, int depth, HashSet<string> path, IDictionary<string, string> scoped, string goalId, List<string> acceptedItems = null)
    {
        var node = new Node { index = result.nodes.Count, parent = parent, depth = depth, goalId = goalId, item = item, name = Name(item), requested = quantity };
        result.nodes.Add(node);
        if (parent >= 0)
            result.nodes[parent].children.Add(node.index);
        int shortage = quantity;
        // Only qualities explicitly accepted by this game recipe share the same requirement.
        // Consume real item IDs from one ledger so a later silver-only quest cannot reuse them.
        foreach (var stockId in new[] { item }.Concat(acceptedItems ?? new List<string>()).Distinct())
        {
            long available;
            pool.TryGetValue(stockId, out available);
            int reserved = (int)Math.Min(shortage, Math.Max(0, available));
            long owned;
            original.TryGetValue(stockId, out owned);
            int taken = (int)Math.Min(reserved, Math.Max(0, owned));
            node.stock += taken;
            node.planned += reserved - taken;
            TakeSources(stockId, reserved - taken, node);
            original[stockId] = owned - taken;
            pool[stockId] = available - reserved;
            Add(result.used, stockId, taken);
            shortage -= reserved;
            if (taken > 0)
                result.allocations.Add(new Allocation { goalId = goalId, nodeIndex = node.index, itemId = stockId, count = taken });
            if (shortage == 0)
                break;
        }
        if (shortage == 0)
        {
            node.note = node.planned > 0 ? "Из предыдущего крафта плана" : "Есть в запасах";
            return node.index;
        }
        if (depth >= 18 || result.nodes.Count >= 240 || path.Contains(item))
        {
            node.blocked = true;
            node.missing = shortage;
            node.note = path.Contains(item) ? "Замкнутая цепочка — добудь отдельно" : "Слишком длинная цепочка — добудь отдельно";
            Add(result.missing, item, shortage);
            Warn(node);
            return node.index;
        }
        string chosen;
        if (string.IsNullOrEmpty(forced) && scoped.TryGetValue(item, out chosen))
            forced = chosen;
        KeeperRules.AcquisitionRule rule;
        if (acquisition.TryGetValue(item, out rule) && rule.gatherByDefault && (string.IsNullOrEmpty(forced) || !rule.allowExplicitRecipe))
        {
            node.missing = shortage;
            node.note = rule.hint;
            Add(result.missing, item, shortage);
            return node.index;
        }
        var options = Alternatives(item);
        Recipe recipe = string.IsNullOrEmpty(forced) ? options.FirstOrDefault(r => !r.needs.Any(p => path.Contains(p.id))) : options.FirstOrDefault(r => r.id == forced);
        if (recipe == null || recipe.uncertain || recipe.output.Any(p => p.id == item && p.uncertain))
        {
            node.missing = shortage;
            node.note = recipe == null ? (string.IsNullOrEmpty(forced) ? "Добыть / купить" : "Закреплённый способ недоступен: выбери другой") : KeeperText.Uncertain;
            Add(result.missing, item, shortage);
            if (!string.IsNullOrEmpty(forced) || recipe != null)
                Warn(node);
            return node.index;
        }
        int output = recipe.output.Where(p => p.id == item).Sum(p => p.count);
        long batches = ((long)shortage + output - 1) / output;
        if (batches > 9999 || recipe.needs.Any(p => (long)p.count * batches > 999999))
        {
            node.blocked = true;
            node.missing = shortage;
            node.note = "Слишком большое количество";
            Add(result.missing, item, shortage);
            Warn(node);
            return node.index;
        }
        node.recipe = recipe.id;
        node.batches = (int)batches;
        node.produced = (int)Math.Min(int.MaxValue, (long)output * batches);
        var blockers = new List<string>();
        if (!recipe.unlocked)
            blockers.Add("Открыть: " + (recipe.technology ?? "рецепт"));
        if (!recipe.stationPresent)
            blockers.Add("Построить / найти станцию");
        if (!string.IsNullOrEmpty(recipe.condition) && recipe.condition != "1" && recipe.condition != "True")
            blockers.Add("Проверить условие рецепта");
        node.blocked = blockers.Count > 0;
        node.note = RecipeNote(recipe);
        var next = new HashSet<string>(path);
        next.Add(item);
        foreach (var need in recipe.needs.Where(p => p.count > 0))
        {
            // Reusable catalysts (e.g. the meat stamp) return after each craft.
            bool returned = recipe.output.Any(p => p.id == need.id && !p.uncertain && p.count >= need.count);
            Expand(need.id, returned ? need.count : (int)(need.count * batches), null, node.index, depth + 1, next, scoped, goalId, need.acceptedItems);
        }
        // Byproducts and batch surplus enter one shared ledger, then the target is reserved.
        foreach (var part in recipe.output.Where(p => p.count > 0 && !p.uncertain))
        {
            var catalyst = recipe.needs.FirstOrDefault(p => p.id == part.id && part.count >= p.count);
            long produced = (long)part.count * batches - (catalyst == null ? 0 : catalyst.count * (batches - 1));
            Add(pool, part.id, produced);
            List<Supply> list;
            if (!supplies.TryGetValue(part.id, out list))
                supplies[part.id] = list = new List<Supply>();
            list.Add(new Supply { node = node.index, count = produced });
        }
        pool[item] -= shortage;
        TakeSources(item, shortage, null);
        result.operationOrder.Add(node.index);
        return node.index;
    }
    public string Name(string id)
    {
        string name;
        return names.TryGetValue(id, out name) ? name : id;
    }
}
