using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;

namespace KeeperAssistantMod.Features.Recipes
{
    // One operation of one method. Each physical unit can satisfy only one requirement.
    public sealed class RecipeGathering
    {
        public sealed class Stop
        {
            public Store store;
            public readonly List<ItemAmount> items = new List<ItemAmount>();
            public readonly Dictionary<string, long> inBags = new Dictionary<string, long>();
        }
        public sealed class IngredientSource
        {
            public Store store;
            public long count, inBag;
        }
        public List<IngredientSource>[] sourcesByNeed;
        sealed class Need
        {
            public ItemAmount part;
            public int position;
            public string[] ids;
            public readonly Dictionary<string, long> assigned = new Dictionary<string, long>();
            public long required;
            public long Left { get { return required - assigned.Values.Sum(); } }
        }
        public bool knownAccess, handcraft, variableCost;
        public long[] localCoverage;
        public readonly HashSet<string> anyQuality = new HashSet<string>();
        public readonly List<ItemAmount> missing = new List<ItemAmount>();
        public readonly List<ItemAmount> available = new List<ItemAmount>();
        public readonly List<Stop> stops = new List<Stop>();
        public readonly List<Stop> localStores = new List<Stop>();
        public readonly List<ItemAmount> backpack = new List<ItemAmount>(), stationBags = new List<ItemAmount>();
        public bool CoveredHere { get { return !variableCost && missing.Count == 0 && stops.Count == 0 && available.Count > 0; } }

        static long Get(Dictionary<string, long> pool, string id)
        {
            long count;
            return pool.TryGetValue(id, out count) ? count : 0;
        }
        static void Add(Dictionary<string, long> pool, string id, long count)
        {
            if (count > 0) pool[id] = Get(pool, id) + count;
        }
        static Dictionary<string, long> Contents(IEnumerable<ItemAmount> items, HashSet<string> wanted)
        {
            var result = new Dictionary<string, long>();
            foreach (var item in items)
                if (item != null && !item.uncertain && wanted.Contains(item.id))
                    Add(result, item.id, item.count);
            return result;
        }
        static long Assign(Need need, long count, List<Need> needs, Dictionary<string, long> stock, HashSet<string> path)
        {
            long left = count;
            foreach (var id in need.ids)
            {
                if (path.Contains(id)) continue;
                long take = Math.Min(left, Get(stock, id));
                if (take == 0) continue;
                Add(need.assigned, id, take);
                stock[id] -= take;
                left -= take;
                if (left == 0) return count;
            }
            // Two overlapping quality rules can require moving an earlier allocation to a different quality.
            foreach (var id in need.ids)
            {
                if (!path.Add(id)) continue;
                foreach (var other in needs)
                {
                    if (other == need || other.ids.Length == 1) continue;
                    long replace = Math.Min(left, Get(other.assigned, id));
                    if (replace == 0) continue;
                    long moved = Assign(other, replace, needs, stock, path);
                    other.assigned[id] -= moved;
                    Add(need.assigned, id, moved);
                    left -= moved;
                    if (left == 0) break;
                }
                path.Remove(id);
                if (left == 0) break;
            }
            return count - left;
        }
        static void Allocate(List<Need> needs, Dictionary<string, long> stock)
        {
            foreach (var need in needs)
                if (need.Left > 0) Assign(need, need.Left, needs, stock, new HashSet<string>());
        }
        static ItemAmount Amount(string id, long count)
        {
            return new ItemAmount { id = id, count = (int)Math.Min(int.MaxValue, count) };
        }

        // Map the goal calculator's grouped requirements back onto the recipe's displayed rows.
        // Reusable inputs are returned once per group, not once for every matching row.
        internal static long[] Targets(RecipeDefinition recipe, GoalProgress preview)
        {
            var amounts = new long[recipe.needs.Count];
            var rows = preview.rows.Where(r => !r.pickup).GetEnumerator();
            foreach (var group in Enumerable.Range(0, recipe.needs.Count).GroupBy(i =>
                recipe.needs[i].id + "|" + string.Join(",", (recipe.needs[i].acceptedItems ?? new List<string>()).OrderBy(x => x).ToArray())))
            {
                if (!rows.MoveNext()) return null;
                long left = rows.Current.required;
                foreach (int i in group) { amounts[i] = recipe.needs[i].count; left -= amounts[i]; }
                foreach (int i in group)
                {
                    long extra = Math.Min(Math.Max(0, left), (preview.batches - 1) * recipe.needs[i].count);
                    amounts[i] += extra;
                    left -= extra;
                }
            }
            return amounts;
        }
        public static RecipeGathering For(RecipeDefinition recipe, IGameSnapshotView snapshot, string buildZone = null, long[] targets = null)
        {
            var plan = new RecipeGathering { localCoverage = new long[recipe.needs.Count] };
            var needs = new List<Need>();
            for (int position = 0; position < recipe.needs.Count; position++)
            {
                var part = recipe.needs[position];
                if (part == null || string.IsNullOrEmpty(part.id) || part.count <= 0 ||
                    part.uncertain || !string.IsNullOrEmpty(part.quantityRule))
                {
                    plan.variableCost = true;
                    continue;
                }
                var ids = part.acceptedItems == null || part.acceptedItems.Count == 0
                    ? new[] { part.id } : part.acceptedItems.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToArray();
                needs.Add(new Need { part = part, ids = ids, position = position,
                    required = targets == null ? part.count : targets[position] });
            }
            needs = needs.OrderBy(n => n.ids.Length).ToList();
            var wanted = new HashSet<string>(needs.SelectMany(n => n.ids));
            var access = ResourceGoals.ResolveStation(recipe, snapshot, buildZone);
            plan.knownAccess = access.confirmed;
            plan.handcraft = access.handcraft;
            var carried = Contents(snapshot.Inventory, wanted);
            var bags = new Dictionary<string, long>();
            var local = new Dictionary<string, long>(carried);
            foreach (var id in wanted)
            {
                long n = snapshot.StationBagCount(access.zones, new[] { id });
                Add(bags, id, n);
            }
            var nearby = new Dictionary<Store, Dictionary<string, long>>();
            var remote = new Dictionary<Store, Dictionary<string, long>>();
            foreach (var store in snapshot.Stores)
            {
                var supplies = Contents(store.items, wanted);
                bool localStore = !store.inferredZone && access.zones.Contains(store.zoneId);
                if (store.bagContents != null)
                    foreach (var nested in store.bagContents)
                    {
                        if (!wanted.Contains(nested.Key)) continue;
                        Add(supplies, nested.Key, nested.Value);
                        if (localStore) bags[nested.Key] = Math.Max(0, Get(bags, nested.Key) - nested.Value);
                    }
                if (supplies.Count == 0) continue;
                if (localStore)
                {
                    nearby.Add(store, supplies);
                    foreach (var pair in supplies) Add(local, pair.Key, pair.Value);
                }
                else remote.Add(store, supplies);
            }
            // Older in-memory feeds may know the zone total without a specific container.
            foreach (var pair in bags) Add(local, pair.Key, pair.Value);
            var spare = new Dictionary<string, long>(local);
            Allocate(needs, spare);
            foreach (var box in remote.Values)
                foreach (var pair in box) Add(spare, pair.Key, pair.Value);
            Allocate(needs, spare);

            var required = new Dictionary<string, long>();
            var anyQuality = new Dictionary<string, bool>();
            foreach (var need in needs)
            {
                if (need.Left > 0)
                {
                    var shortage = Amount(need.part.id, need.Left);
                    shortage.acceptedItems = need.part.acceptedItems;
                    plan.missing.Add(shortage);
                }
                var qualities = ItemQualities.ForPart(need.part);
                bool allTiers = qualities.Contains(1) && qualities.Contains(2) && qualities.Contains(3);
                foreach (var pair in need.assigned)
                {
                    if (pair.Value <= 0) continue;
                    Add(required, pair.Key, pair.Value);
                    bool prior;
                    anyQuality[pair.Key] = (!anyQuality.TryGetValue(pair.Key, out prior) || prior) && allTiers;
                }
            }
            foreach (var pair in anyQuality)
                if (pair.Value) plan.anyQuality.Add(pair.Key);
            var pick = new Dictionary<string, long>();
            var onSite = new Dictionary<string, long>();
            foreach (var pair in required)
            {
                long here = Math.Min(pair.Value, Get(local, pair.Key));
                if (here > 0) plan.available.Add(Amount(pair.Key, here));
                Add(onSite, pair.Key, here);
                Add(pick, pair.Key, pair.Value - here);
            }
            TakeFrom(onSite, carried, plan.backpack);
            TakeFrom(onSite, bags, plan.stationBags);
            PickStores(onSite, nearby, plan.localStores);
            PickStores(pick, remote, plan.stops);
            plan.sourcesByNeed = recipe.needs.Select(part => new List<IngredientSource>()).ToArray();
            // Attribute the final allocation after overlapping quality slots have been reconciled.
            // A physical unit is either available here or assigned to one pickup for one slot.
            foreach (var need in needs)
                foreach (var id in need.assigned.Keys.ToList())
                {
                    long here = Math.Min(need.assigned[id], Get(local, id));
                    if (here == 0) continue;
                    need.assigned[id] -= here;
                    local[id] -= here;
                    plan.localCoverage[need.position] += here;
                }
            foreach (var stop in plan.stops)
            {
                foreach (var item in stop.items)
                {
                    long remaining = item.count;
                    long loose = remaining - Get(stop.inBags, item.id);
                    foreach (var need in needs)
                    {
                        var sources = plan.sourcesByNeed[need.position];
                        long take = Math.Min(remaining, Get(need.assigned, item.id));
                        if (take <= 0) continue;
                        var source = sources.FirstOrDefault(x => x.store == stop.store);
                        if (source == null) sources.Add(source = new IngredientSource { store = stop.store });
                        source.count += take;
                        long fromLoose = Math.Min(take, loose);
                        source.inBag += take - fromLoose;
                        loose -= fromLoose;
                        need.assigned[item.id] -= take;
                        remaining -= take;
                        if (remaining == 0) break;
                    }
                }
            }
            return plan;
        }
        static void TakeFrom(Dictionary<string, long> needed, Dictionary<string, long> source, List<ItemAmount> taken)
        {
            foreach (var need in needed.ToList())
            {
                long count = Math.Min(need.Value, Get(source, need.Key));
                if (count == 0) continue;
                taken.Add(Amount(need.Key, count));
                if (count == need.Value) needed.Remove(need.Key);
                else needed[need.Key] -= count;
            }
        }
        static void PickStores(Dictionary<string, long> pick, Dictionary<Store, Dictionary<string, long>> stores, List<Stop> stops)
        {
            // Prefer a box that covers several materials, then the amount it can contribute.
            // Distance is not known. Use a stable tie break so the target doesn't jump on refresh.
            while (pick.Count > 0)
            {
                var best = stores.Select(box => new { store = box.Key, amounts = box.Value,
                    kinds = box.Value.Keys.Count(pick.ContainsKey),
                    units = box.Value.Sum(x => Math.Min(x.Value, Get(pick, x.Key))) })
                    .Where(box => box.kinds > 0).OrderByDescending(box => box.kinds)
                    .ThenByDescending(box => box.units).ThenBy(box => box.store.id, StringComparer.Ordinal).FirstOrDefault();
                if (best == null) break;
                var stop = new Stop { store = best.store };
                TakeFrom(pick, best.amounts, stop.items);
                if (best.store.bagContents != null)
                    foreach (var item in stop.items)
                    {
                        long loose = Get(best.amounts, item.id) - Get(best.store.bagContents, item.id);
                        Add(stop.inBags, item.id, item.count - loose);
                    }
                stops.Add(stop);
                stores.Remove(best.store);
            }
        }
    }
}
