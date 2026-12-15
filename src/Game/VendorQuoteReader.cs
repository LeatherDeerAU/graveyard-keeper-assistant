using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.Game
{
    public sealed class VendorQuoteReader
    {
        static readonly FieldInfo vendorField = typeof(WorldGameObject).GetField("_vendor",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        public ItemSaleSnapshot Read(string itemId, int quantity)
        {
            var result = new ItemSaleSnapshot { item = itemId, quantity = quantity, readUtcTicks = DateTime.UtcNow.Ticks };
            // Route observations are independent of ordinary NPC price availability.
            try { result.routes = SaleRouteReader.Read(itemId); }
            catch { /* Never invalidate successful ordinary quotes for a route failure. */ }
            try
            {
                var game = MainGame.me;
                if (!MainGame.game_started || MainGame.game_starting || game == null || game.save == null
                    || game.player == null || game.save.known_npcs == null || game.save.known_npcs.npcs == null)
                    return result;
                var objects = WorldMap.objs;
                if (objects == null || GameBalance.me == null) return result;
                var item = new Item(itemId, quantity);
                foreach (string npc in game.save.known_npcs.npcs.Where(n => n != null && !string.IsNullOrEmpty(n.npc_id))
                    .Select(n => n.npc_id).Distinct())
                {
                    if (!NpcLocations.IsCharacterId(npc)) continue;
                    string warehouseTag = WarehouseTag(npc);
                    if (warehouseTag == null && GameBalance.me.GetDataOrNull<VendorDefinition>(npc) == null) continue;
                    string tradeTopic = TradeTopic(npc);
                    if (tradeTopic != null && (game.save.unlocked_phrases == null
                        || !game.save.unlocked_phrases.Contains(tradeTopic)
                        || (game.save.black_list_of_phrases != null && game.save.black_list_of_phrases.Contains(tradeTopic))))
                        continue;
                    var offer = new ItemSaleOffer { npc = npc, name = ItemLabels.NPCName(npc) };
                    result.offers.Add(offer);
                    offer.weekday = CalendarKnowledge.VisitorDay(npc);
                    if (offer.weekday.HasValue)
                    {
                        offer.availableToday = offer.weekday == CalendarKnowledge.Normalize(game.save.day_of_week);
                        offer.location = CalendarKnowledge.Location(offer.weekday.Value, ItemLabels.Language);
                    }
                    try
                    {
                        WorldGameObject known;
                        var present = NpcLocations.Find(objects, npc, out known);
                        var contact = present ?? known;
                        if (contact == null) continue;
                        bool inTransit = NpcLocations.IsVisitorInTransit(npc, present);
                        offer.presentNow = present != null && !inTransit && NpcLocations.EntranceNotice(game.player, present) == null;
                        if (!offer.availableToday.HasValue) offer.availableToday = true;
                        if (inTransit)
                            offer.location = NpcLocations.Read(present).Name;
                        else if (present != null && offer.availableToday == true)
                            offer.location = NpcLocations.Read(present).Name ?? offer.location;
                        if ((warehouseTag != null || npc == "npc_hunchback" || npc == "npc_refugee_moneylender")
                            && contact.GetParam("on_the_way_now", 0f) != 0f)
                            continue;
                        if (npc == "npc_refugee_moneylender" && contact.GetParam("is_player_took_money", 0f) != 0f)
                            continue;
                        var wgo = warehouseTag == null ? contact : FindWarehouse(objects, warehouseTag);
                        if (wgo == null) continue;
                        // Reading wgo.vendor would lazily initialize money, stock and level-up bars.
                        // Only engine-initialized data may be described as current stock and money.
                        var live = vendorField == null ? null : vendorField.GetValue(wgo) as Vendor;
                        var data = live == null ? wgo.data : live.vendor_data;
                        if (data == null || data.GetParam("vendor_inited", 0f) != 1f || item.definition == null)
                            continue;
                        // The save already contains current money/stock even when the lazy Vendor
                        // has not been constructed since loading. Inventory(Item,...) only wraps data.
                        var vendor = Shell(live == null ? wgo.obj_id : live.id, data, live == null
                            ? new MultiInventory(new Inventory(data, "", ""), null, null) : live.inventory);
                        if (vendor.inventory == null) continue;
                        offer.canBuy = vendor.CanBuyItem(item, true);
                        int tier = vendor.cur_tier;
                        if (tier >= 1 && tier <= ItemDefinition.MAX_PRODUCT_TIER)
                        {
                            offer.currentTier = tier;
                            if (offer.canBuy == false) offer.requiredTier = RequiredTier(vendor, item, tier);
                        }
                        float money = vendor.cur_money;
                        if (float.IsNaN(money) || float.IsInfinity(money) || money < 0) continue;
                        offer.money = money;
                        if (offer.canBuy != true) continue;
                        // A real pending purchase may have moved merchant stock into its offer.
                        if (live != null && live.cur_offer != null && live.cur_offer.inventory != null && live.cur_offer.inventory.Count > 0) continue;
                        var trading = Preview(vendor);
                        ItemSales.Price(offer, quantity, money, count =>
                        {
                            trading.player_offer.inventory.Clear();
                            trading.player_offer.inventory.Add(new Item(itemId, count));
                            return trading.GetTotalBalance();
                        });
                    }
                    catch
                    {
                        // An individual NPC failure must not discard other successful observations.
                        offer.canBuy = null;
                        offer.currentTier = offer.requiredTier = null;
                        offer.money = offer.batchPrice = offer.payout = null;
                        offer.affordableQuantity = null;
                    }
                }
                result.complete = true;
            }
            catch { result.complete = false; }
            return result;
        }

        static string WarehouseTag(string npc)
        {
            switch (npc)
            {
                case "npc_refugee_cook": return "vendor_refugee_cook";
                case "npc_refugee_coffin_maker": return "vendor_refugee_undertaker";
                case "npc_refugee_tanner": return "vendor_refugee_tanner";
                default: return null;
            }
        }

        static string TradeTopic(string npc)
        {
            switch (npc)
            {
                case "npc_refugee_cook": return "@cook_vendor_inventory_1";
                case "npc_refugee_coffin_maker": return "@undertaker_vendor_inventory_1";
                case "npc_refugee_tanner": return "@tanner_vendor_inventory_1";
                case "npc_hunchback": return "@koukol_trade";
                default: return null;
            }
        }

        static WorldGameObject FindWarehouse(IEnumerable<WorldGameObject> objects, string tag)
        {
            // Each dialogue finds its current warehouse by custom tag. Its off-map
            // position is intentional. Multiple valid matches leave the quote unknown.
            WorldGameObject warehouse = null;
            foreach (var obj in objects)
            {
                if (obj == null || obj.custom_tag != tag || obj.is_removed || obj.is_dead
                    || !obj.gameObject.scene.isLoaded || obj.IsDisabled()
                    || (obj.obj_id != tag + "_1" && obj.obj_id != tag + "_2" && obj.obj_id != tag + "_3")
                    || GameBalance.me.GetDataOrNull<VendorDefinition>(obj.obj_id) == null)
                    continue;
                if (warehouse != null) return null;
                warehouse = obj;
            }
            return warehouse;
        }

        static Vendor Shell(string id, Item data, MultiInventory inventory)
        {
            var vendor = (Vendor)FormatterServices.GetUninitializedObject(typeof(Vendor));
            vendor.id = id;
            vendor.vendor_data = data;
            vendor.inventory = inventory;
            vendor.cur_offer = new Item();
            return vendor;
        }
        static int? RequiredTier(Vendor vendor, Item item, int currentTier)
        {
            // Audited CanBuyItem reads vendor_data only through cur_tier. A fresh Item gives
            // each probe independent params: neither live Item setters nor the mutating
            // GetMoneyNeededForVendorLevelUp/FillDrawingMultiInventory paths are invoked.
            // Keep current product/quest rules and re-run the full game predicate, including
            // not_buying's permanent (tier < 1) and current-tier-only exclusions.
            try
            {
                for (int tier = currentTier + 1; tier <= ItemDefinition.MAX_PRODUCT_TIER; tier++)
                {
                    var data = new Item();
                    data.SetParam("vendor_tier", tier);
                    var candidate = Shell(vendor.id, data, vendor.inventory);
                    if (candidate.CanBuyItem(item, true)) return tier;
                }
            }
            catch { } // An unknown future condition must not erase the observed current refusal.
            return null;
        }
        static Trading Preview(Vendor vendor)
        {
            // Both game constructors mutate live state. These detached shells only invoke the
            // audited read-only GetTotalBalance -> GetSingleItemCostInPlayerInventory path.
            // Its vendor offer is empty, independently of a currently open real trading window.
            var trading = (Trading)FormatterServices.GetUninitializedObject(typeof(Trading));
            trading.trader = vendor;
            trading.player_offer = new Item();
            return trading;
        }
    }
}
