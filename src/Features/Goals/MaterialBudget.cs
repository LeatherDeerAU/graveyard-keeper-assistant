using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.Features.Goals
{
    // One allocation of loose world stock, another for actual workstation reach.
    public sealed partial class MaterialBudget
    {
        public sealed class Line
        {
            public string item;
            public string[] accepted;
            public long required, world, local;
            public bool known = true;
        }

        sealed class Need
        {
            public Line line;
            public long count;
            public ResourceGoals.StationAccess access;
        }

        public readonly List<Line> lines = new List<Line>();
        public int goals, skipped;

        public static MaterialBudget Calculate(IEnumerable<ResourceGoal> goals, GameSnapshot world, IRecipeLookup index, Action<int[][]> capture = null)
        {
            var active = goals.Where(g => !g.completed && g.task == null).ToList();
            if (active.Count < 2) return null;
            var result = new MaterialBudget();
            var needs = new List<Need>();
            foreach (var goal in active)
            {
                var progress = ResourceGoals.CalculateCore(goal, world, index, null);
                if (progress.uncertain || progress.status == "goals.recipeUnknown") { result.skipped++; continue; }
                if (progress.batches == 0) continue;
                var method = index.Options(goal.item).First(r => r.id == goal.recipe);
                var access = ResourceGoals.ResolveStation(method, world, goal.zone);
                result.goals++;
                foreach (var part in progress.rows.Where(r => !r.pickup))
                {
                    if (part.uncertain) { result.skipped++; continue; }
                    var ids = part.accepted.OrderBy(id => id, StringComparer.Ordinal).ToArray();
                    var line = result.lines.FirstOrDefault(l => l.accepted.SequenceEqual(ids));
                    if (line == null)
                    {
                        line = new Line { item = part.item, accepted = ids };
                        result.lines.Add(line);
                    }
                    line.known &= access.confirmed;
                    line.required = checked(line.required + part.required);
                    needs.Add(new Need { line = line, count = part.required, access = access });
                }
            }
            if (result.goals + result.skipped < 2) return null;
            needs = needs.OrderBy(n => n.line.accepted.Length).ToList();
            if (capture != null) capture(Encode(needs, world));
            Allocate(needs, world, false);
            Allocate(needs, world, true);
            result.lines.Sort((a, b) => (b.required - b.world).CompareTo(a.required - a.world));
            return result;
        }

        sealed class Edge
        {
            public int to;
            public long remaining;
            public Edge reverse;
        }
        static Edge Connect(List<Edge>[] graph, int from, int to, long capacity)
        {
            var edge = new Edge { to = to, remaining = capacity };
            edge.reverse = new Edge { to = from, reverse = edge };
            graph[from].Add(edge);
            graph[to].Add(edge.reverse);
            return edge;
        }

        // Reassign flexible demand along residual paths when another recipe can only
        // use one of its qualities or zones. Capacities count units, never individual nodes.
        static void Allocate(List<Need> needs, GameSnapshot world, bool local)
        {
            var ids = new HashSet<string>(needs.SelectMany(n => n.line.accepted));
            var sources = new Dictionary<Tuple<string, string>, long>();
            Action<string, string, long> add = (zone, id, amount) => {
                if (amount <= 0 || !ids.Contains(id)) return;
                var key = Tuple.Create(zone, id);
                long old;
                sources.TryGetValue(key, out old);
                sources[key] = checked(old + amount);
            };
            foreach (var item in world.inventory)
                if (!item.uncertain) add(null, item.id, item.count);
            foreach (var store in world.stores)
            {
                if (local && (store.inferredZone || string.IsNullOrEmpty(store.zoneId))) continue;
                foreach (var item in store.items)
                    if (!item.uncertain) add(local ? store.zoneId : null, item.id, item.count);
            }
            if (local && world.stationBagInventory != null)
                foreach (var bag in world.stationBagInventory)
                    foreach (var item in bag.Value) add(bag.Key, item.Key, item.Value);

            int sink = needs.Count + sources.Count + 1;
            var graph = Enumerable.Range(0, sink + 1).Select(i => new List<Edge>()).ToArray();
            var demands = needs.Select((n, i) => Connect(graph, 0, i + 1, n.count)).ToArray();
            int node = needs.Count;
            foreach (var source in sources)
            {
                string zone = source.Key.Item1;
                Connect(graph, ++node, sink, source.Value);
                for (int i = 0; i < needs.Count; i++)
                {
                    var n = needs[i];
                    if (!n.line.accepted.Contains(source.Key.Item2)) continue;
                    if (local && (!n.access.confirmed || zone != null && !n.access.zones.Contains(zone))) continue;
                    Connect(graph, i + 1, node, n.count);
                }
            }
            var via = new Edge[sink + 1];
            var queue = new Queue<int>();
            while (true)
            {
                Array.Clear(via, 0, via.Length);
                queue.Clear();
                queue.Enqueue(0);
                while (queue.Count > 0 && via[sink] == null)
                    foreach (var e in graph[queue.Dequeue()])
                        if (e.remaining > 0 && e.to != 0 && via[e.to] == null)
                        {
                            via[e.to] = e;
                            queue.Enqueue(e.to);
                        }
                if (via[sink] == null) break;
                long amount = long.MaxValue;
                for (int v = sink; v != 0; v = via[v].reverse.to)
                    amount = Math.Min(amount, via[v].remaining);
                for (int v = sink; v != 0; v = via[v].reverse.to)
                {
                    via[v].remaining -= amount;
                    via[v].reverse.remaining += amount;
                }
            }
            for (int i = 0; i < needs.Count; i++)
            {
                long assigned = needs[i].count - demands[i].remaining;
                if (local) needs[i].line.local += assigned;
                else needs[i].line.world += assigned;
            }
        }
    }
}
