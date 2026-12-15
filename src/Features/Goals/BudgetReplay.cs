using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Goals
{
    // Version 1 is numeric only. IDs are local to a single report, never world IDs.
    // Header [version], demand [1, line, count, confirmed, itemCount, items..., zones...],
    // supply [2, item, count, zone (0 = none), kind (pack, chest, inferred, bag)].
    public sealed partial class MaterialBudget
    {
        static int Number(Dictionary<string, int> map, string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            int n;
            if (!map.TryGetValue(id, out n)) map.Add(id, n = map.Count + 1);
            return n;
        }

        static int[][] Encode(List<Need> needs, GameSnapshot world)
        {
            if (needs.Count == 0 || needs.Count > 64) return null;
            var rows = new List<int[]> { new[] { 1 } };
            var items = new Dictionary<string, int>();
            var zones = new Dictionary<string, int>();
            var lines = new List<Line>();
            foreach (var n in needs)
            {
                if (!lines.Contains(n.line)) lines.Add(n.line);
                if (n.count < 1 || n.count > int.MaxValue || n.line.accepted.Length + n.access.zones.Count > 64) return null;
                rows.Add(new[] { 1, lines.IndexOf(n.line), (int)n.count, n.access.confirmed ? 1 : 0, n.line.accepted.Length }
                    .Concat(n.line.accepted.Select(i => Number(items, i))).Concat(n.access.zones.Select(z => Number(zones, z))).ToArray());
            }
            Action<string, long, string, int> supply = (item, count, zone, kind) =>
            {
                int id;
                if (rows.Count > 512 || count <= 0 || !items.TryGetValue(item, out id)) return;
                if (count > int.MaxValue) throw new OverflowException();
                rows.Add(new[] { 2, id, (int)count, Number(zones, zone), kind });
            };
            foreach (var i in world.inventory)
                if (!i.uncertain) supply(i.id, i.count, null, 0);
            foreach (var s in world.stores)
                foreach (var i in s.items)
                    if (!i.uncertain) supply(i.id, i.count, s.zoneId, s.inferredZone ? 2 : 1);
            if (world.stationBagInventory != null)
                foreach (var bag in world.stationBagInventory)
                    foreach (var i in bag.Value) supply(i.Key, i.Value, bag.Key, 3);
            return rows.Count > 512 ? null : rows.ToArray();
        }

        public static long[][] Replay(int[][] rows)
        {
            if (rows == null || rows.Length < 2 || rows.Length > 512 || rows[0].Length != 1 || rows[0][0] != 1)
                throw new ArgumentException("Unsupported budget");
            var needs = new List<Need>();
            var lines = new List<Line>();
            var world = new GameSnapshot();
            world.stationBagInventory = new Dictionary<string, Dictionary<string, long>>();
            foreach (var row in rows.Skip(1))
            {
                if (row.Length < 5 || row.Length > 69 || row.Any(v => v < 0) || row[2] == 0)
                    throw new ArgumentException("Invalid budget row");
                if (row[0] == 1)
                {
                    if (needs.Count >= 64 || row[1] > lines.Count || row[3] > 1 || row[4] < 1 || row[4] > row.Length - 5)
                        throw new ArgumentException("Invalid demand");
                    var accepted = row.Skip(5).Take(row[4]).Select(i => i.ToString()).ToArray();
                    if (row[1] == lines.Count) lines.Add(new Line { accepted = accepted });
                    var line = lines[row[1]];
                    if (!line.accepted.SequenceEqual(accepted)) throw new ArgumentException("Inconsistent line");
                    var access = new ResourceGoals.StationAccess { confirmed = row[3] == 1 };
                    foreach (int zone in row.Skip(5 + row[4])) access.zones.Add(zone.ToString());
                    line.known &= access.confirmed;
                    line.required += row[2];
                    needs.Add(new Need { line = line, count = row[2], access = access });
                    continue;
                }
                if (row[0] != 2 || row.Length != 5 || row[4] > 3 || row[1] == 0 || needs.Count == 0)
                    throw new ArgumentException("Invalid supply");
                string place = row[3] == 0 ? null : row[3].ToString();
                var item = new ItemAmount { id = row[1].ToString(), count = row[2] };
                if (row[4] == 0) world.inventory.Add(item);
                else if (row[4] == 3)
                {
                    if (place == null) throw new ArgumentException("Missing bag zone");
                    if (!world.stationBagInventory.ContainsKey(place)) world.stationBagInventory.Add(place, new Dictionary<string, long>());
                    world.stationBagInventory[place].Add(item.id, item.count);
                }
                else world.stores.Add(new Store { zoneId = place, inferredZone = row[4] == 2, items = new List<ItemAmount> { item } });
            }
            Allocate(needs, world, false);
            Allocate(needs, world, true);
            return lines.Select(l => new long[] { l.required, l.world, l.known ? l.local : -1 }).ToArray();
        }
    }
}
