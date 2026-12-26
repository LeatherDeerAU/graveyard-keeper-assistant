using System.Collections.Generic;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    // Notebook counts use the same loose stacks as the Stock tab. An absent endpoint is unknown.
    internal sealed class ErrandStockContext
    {
        readonly SnapshotInventory inventory;
        readonly Dictionary<long, Store> chests;

        internal ErrandStockContext(SnapshotInventory inventory, Dictionary<long, Store> chests)
        {
            this.inventory = inventory;
            this.chests = chests;
        }

        internal Store Chest(long id)
        {
            Store chest;
            return chests.TryGetValue(id, out chest) ? chest : null;
        }

        internal long? Count(long? id, string item)
        {
            if (!id.HasValue) return null;
            if (id.Value == 0) return inventory.InBackpack(item);
            var chest = Chest(id.Value);
            return chest == null ? (long?)null : inventory.InStore(chest, item);
        }

        internal int MatchingPositions(long id, IEnumerable<string> items)
        {
            int count = 0;
            foreach (var item in items)
                if (Count(id, item) > 0) count++;
            return count;
        }
    }
}
