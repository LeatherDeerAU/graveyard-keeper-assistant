using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    // Detached, short-lived observations. No game objects or price history are retained.
    public sealed class ItemSaleSnapshot
    {
        public string item;
        public int quantity;
        public long readUtcTicks;
        public bool complete;
        public List<ItemSaleOffer> offers = new List<ItemSaleOffer>();
        public List<ItemSaleRoute> routes = new List<ItemSaleRoute>();

        public bool IsCurrent(string requestedItem, int requestedQuantity, DateTime now)
        {
            var age = TimeSpan.FromTicks(now.Ticks - readUtcTicks);
            return item == requestedItem && quantity == requestedQuantity
                && age.TotalSeconds >= 0 && age.TotalSeconds <= 3;
        }
        public ItemSaleOffer Best()
        {
            return offers.Where(o => o.canBuy == true && o.availableToday == true && o.presentNow == true
                    && o.payout.HasValue && o.payout.Value > 0 && o.affordableQuantity > 0)
                .OrderByDescending(o => o.payout.Value).ThenByDescending(o => o.affordableQuantity)
                .ThenBy(o => o.npc, StringComparer.Ordinal).FirstOrDefault();
        }
    }
    public sealed class ItemSaleOffer
    {
        public string npc, name, location;
        public int? weekday;
        public int? currentTier, requiredTier;
        public bool? canBuy, availableToday, presentNow;
        public float? money, batchPrice, payout;
        public int? affordableQuantity;
    }
    public sealed class ItemSaleRoute
    {
        public string route, availability, condition;
        // A route's fixed recipe, not a quote or a claim about missing inventory.
        public List<ItemAmount> requiredItems = new List<ItemAmount>();
    }
    public static class ItemSales
    {
        // Bound the amount of work in one quote on the Unity thread.
        public const int MaxQuotedQuantity = 10000;
        public static string Item(KeeperRecipes.Page page)
        {
            return !string.IsNullOrEmpty(page.saleItem) && KeeperRecipes.Family(page.saleItem) == KeeperRecipes.Family(page.item)
                ? page.saleItem : page.item;
        }
        public static int Quantity(KeeperRecipes.Page page, SnapshotInventory inventory)
        {
            long count;
            inventory.WorldStock.TryGetValue(Item(page), out count);
            return (int)Math.Max(1, Math.Min(MaxQuotedQuantity, Math.Min(count, page.saleQuantity)));
        }
        public static void Price(ItemSaleOffer offer, int quantity, float money, Func<int, float> batchPrice)
        {
            if (quantity < 1 || quantity > MaxQuotedQuantity || !Valid(money)) return;
            float total = batchPrice(quantity);
            if (!Valid(total)) return;
            int affordable = quantity;
            float payout = total;
            if (total > money)
            {
                int low = 0, high = quantity - 1;
                payout = 0;
                // Every probe asks the game for that complete party; unit prices are never multiplied.
                while (low < high)
                {
                    int middle = low + (high - low + 1) / 2;
                    float price = batchPrice(middle);
                    if (!Valid(price)) return;
                    if (price <= money) low = middle;
                    else high = middle - 1;
                }
                affordable = low;
                if (affordable > 0) payout = batchPrice(affordable);
                if (!Valid(payout) || payout > money) return;
            }
            offer.money = money;
            offer.batchPrice = total;
            offer.affordableQuantity = affordable;
            offer.payout = payout;
        }
        static bool Valid(float value) { return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0; }
    }
}
