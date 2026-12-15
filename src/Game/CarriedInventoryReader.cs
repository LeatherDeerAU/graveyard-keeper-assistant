using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Game
{
    public static class CarriedInventoryReader
    {
        sealed class ReferenceComparer : IEqualityComparer<Item>
        {
            public bool Equals(Item a, Item b) { return ReferenceEquals(a, b); }
            public int GetHashCode(Item item) { return RuntimeHelpers.GetHashCode(item); }
        }
        // Matches the game's one-level bag traversal, plus the separate toolbelt.
        // Do not use GetItemsCount: its empty-main-inventory early exit misses a full belt.
        public static List<ItemAmount> Read(Item data)
        {
            var result = new List<ItemAmount>();
            if (data == null) return result;
            var seen = new HashSet<Item>(new ReferenceComparer());
            if (data.inventory != null)
                foreach (var item in data.inventory)
                {
                    Add(result, seen, item);
                    if (HasBagContents(item))
                        foreach (var content in item.inventory) Add(result, seen, content);
                }
            if (data.secondary_inventory != null)
                foreach (var item in data.secondary_inventory) Add(result, seen, item);
            return result;
        }
        static bool HasBagContents(Item item)
        {
            return item != null && item.inventory != null && item.inventory.Count > 0 && item.is_bag;
        }
        // Shareable chests contribute one level of bag contents to vanilla crafting.
        // Keep ordinary chest slots out of the extra count even if a reference is shared.
        internal static IEnumerable<Item> BagContents(List<Item> inventory)
        {
            HashSet<Item> seen = null;
            foreach (var bag in inventory)
            {
                if (!HasBagContents(bag)) continue;
                if (seen == null) seen = new HashSet<Item>(inventory, new ReferenceComparer());
                foreach (var item in bag.inventory)
                    if (item != null && item.value > 0 && !string.IsNullOrEmpty(item.id) && seen.Add(item))
                        yield return item;
            }
        }
        internal static void ReadStoreBags(GameSnapshot snapshot, Store store, string stationZone, List<Item> inventory)
        {
            Dictionary<string, long> zoneItems = null;
            foreach (var item in BagContents(inventory))
            {
                if (store.bagContents == null) store.bagContents = new Dictionary<string, long>();
                AddCount(store.bagContents, item);
                if (string.IsNullOrEmpty(stationZone)) continue;
                if (zoneItems == null)
                {
                    if (snapshot.stationBagInventory == null)
                        snapshot.stationBagInventory = new Dictionary<string, Dictionary<string, long>>();
                    if (!snapshot.stationBagInventory.TryGetValue(stationZone, out zoneItems))
                        snapshot.stationBagInventory[stationZone] = zoneItems = new Dictionary<string, long>();
                }
                AddCount(zoneItems, item);
            }
        }
        static void AddCount(Dictionary<string, long> counts, Item item)
        {
            long count;
            counts.TryGetValue(item.id, out count);
            counts[item.id] = count + item.value;
        }
        static void Add(List<ItemAmount> result, HashSet<Item> seen, Item item)
        {
            if (item == null || item.value <= 0 || string.IsNullOrEmpty(item.id) || !seen.Add(item)) return;
            result.Add(new ItemAmount { id = item.id, name = ItemLabels.ItemName(item), count = item.value });
        }
    }
}
