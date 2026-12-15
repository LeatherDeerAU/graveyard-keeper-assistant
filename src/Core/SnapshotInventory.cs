using System;
using System.Collections.Generic;
using System.Linq;

namespace KeeperAssistantMod.Core
{
    // Derived once from a completed snapshot, never serialized or shared with game objects.
    public sealed class SnapshotInventory
    {
        public sealed class Entry
        {
            public string id; public long count;
        }
        struct StoreLabels
        {
            public string Name;
            public string WithZone;
        }
        public readonly Dictionary<string, long> Backpack = new Dictionary<string, long>();
        public readonly Dictionary<string, long> WorldStock = new Dictionary<string, long>();
        readonly Dictionary<string, List<Store>> places = new Dictionary<string, List<Store>>();
        readonly Dictionary<Store, Dictionary<string, long>> quantities = new Dictionary<Store, Dictionary<string, long>>();
        readonly Dictionary<Store, StoreLabels> labels = new Dictionary<Store, StoreLabels>();
        readonly Dictionary<string, Store> storesById = new Dictionary<string, Store>(StringComparer.Ordinal);
        public SnapshotInventory(GameSnapshot snapshot)
        {
            foreach (var item in snapshot.inventory)
                Add(Backpack, item.id, item.count);
            foreach (var item in Backpack)
                WorldStock[item.Key] = item.Value;
            foreach (var store in snapshot.stores)
            {
                if (!string.IsNullOrEmpty(store.id))
                    storesById[store.id] = store;
                var totals = new Dictionary<string, long>();
                quantities[store] = totals;
                foreach (var item in store.items)
                {
                    Add(totals, item.id, item.count);
                    Add(WorldStock, item.id, item.count);
                }
                foreach (var item in totals.Where(p => p.Value > 0))
                {
                    List<Store> list;
                    if (!places.TryGetValue(item.Key, out list))
                        places[item.Key] = list = new List<Store>();
                    list.Add(store);
                }
            }
            foreach (var group in snapshot.stores.GroupBy(s => Tuple.Create(s.zone, s.name)))
            {
                var peers = group.OrderBy(s => s.id, StringComparer.Ordinal).ToList();
                for (int i = 0; i < peers.Count; i++)
                {
                    var store = peers[i];
                    string name = store.name + (peers.Count > 1 ? " " + (i + 1) : "");
                    labels[store] = new StoreLabels { Name = name, WithZone = store.zone + " · " + name };
                }
            }
            foreach (var key in places.Keys.ToList())
                places[key] = places[key].OrderBy(s => s.zone).ThenBy(s => s.name).ThenBy(s => s.id, StringComparer.Ordinal).ToList();
        }
        static void Add(Dictionary<string, long> values, string id, long count)
        {
            long old;
            values.TryGetValue(id, out old);
            values[id] = old + count;
        }
        public long InBackpack(string item)
        {
            long count;
            return Backpack.TryGetValue(item, out count) ? count : 0;
        }
        public long InStore(Store store, string item)
        {
            long count;
            return quantities[store].TryGetValue(item, out count) ? count : 0;
        }
        public string Label(Store store)
        {
            return labels[store].WithZone;
        }
        public string ShortLabel(Store store)
        {
            return labels[store].Name;
        }
        public string ShortLabel(string id, string objId)
        {
            Store store;
            return id != null && storesById.TryGetValue(id, out store) && store.objId == objId ? ShortLabel(store) : null;
        }
        public List<Store> Places(string item)
        {
            List<Store> stores;
            return places.TryGetValue(item, out stores) ? stores : new List<Store>();
        }
        public List<Entry> Search(string query, string exact, Func<string, string> name, IEnumerable<string> acceptedItems = null)
        {
            query = KeeperText.SearchSpelling(query);
            var accepted = acceptedItems == null ? null : new HashSet<string>(acceptedItems);
            return WorldStock.Where(p => p.Value > 0 && (exact != null ? (accepted == null ? p.Key == exact : accepted.Contains(p.Key))
                    : (KeeperText.SearchSpelling(name(p.Key)) + " " + p.Key).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
                .Select(p => new Entry { id = p.Key, count = p.Value }).OrderBy(p => name(p.id)).ThenBy(p => p.id, StringComparer.Ordinal).ToList();
        }
    }
}
