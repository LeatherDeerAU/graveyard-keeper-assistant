using System.Collections.Generic;

namespace KeeperAssistantMod.Core
{
    // A value used by presentation, independent of stock, unlocks and localization.
    public struct ItemQualities
    {
        readonly int mask;
        ItemQualities(int mask) { this.mask = mask; }
        public bool Any { get { return mask != 0; } }
        public bool Multiple { get { return (mask & (mask - 1)) != 0; } }
        public bool Contains(int quality)
        {
            return quality >= 1 && quality <= 3 && (mask & (1 << (quality - 1))) != 0;
        }
        public ItemQualities Union(ItemQualities other) { return new ItemQualities(mask | other.mask); }
        public static ItemQualities ForItem(string id)
        {
            int quality = KeeperRecipes.Quality(id);
            return new ItemQualities(quality == 0 ? 0 : 1 << (quality - 1));
        }
        public static ItemQualities ForPart(ItemAmount part)
        {
            if (part == null) return new ItemQualities();
            return part.acceptedItems != null && part.acceptedItems.Count > 0
                ? ForVariants(part.id, part.acceptedItems) : ForItem(part.id);
        }
        public static ItemQualities ForVariants(string item, IEnumerable<string> variants)
        {
            var result = new ItemQualities();
            string family = KeeperRecipes.Family(item);
            if (variants != null)
                foreach (string id in variants)
                    // Food/tool substitute categories are not qualities of one item.
                    if (KeeperRecipes.Family(id) == family) result = result.Union(ForItem(id));
            return result;
        }
    }
}
