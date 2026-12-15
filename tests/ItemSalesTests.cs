using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Game;
using Newtonsoft.Json.Linq;

public static class ItemSalesTests
{
    static int tests;
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        tests++;
    }
    static ItemSaleOffer Quote(int count, float funds, Func<int, float> total)
    {
        var offer = new ItemSaleOffer();
        ItemSales.Price(offer, count, funds, total);
        return offer;
    }
    static WorldGameObject Merchant(string id, float funds, bool buys = true, bool initialized = true)
    {
        var vendor = (Vendor)FormatterServices.GetUninitializedObject(typeof(Vendor));
        vendor.id = id;
        vendor.inventory = new MultiInventory { buys = buys, stock = 7 };
        vendor.vendor_data = new Item("vendor", 1);
        vendor.vendor_data.parameters["money"] = funds;
        vendor.vendor_data.parameters["vendor_inited"] = initialized ? 1 : 0;
        vendor.vendor_data.parameters["stock"] = 7;
        vendor.vendor_data.parameters["vendor_tier"] = 1;
        vendor.vendor_data.isLive = true;
        vendor.cur_offer = new Item();
        var wgo = new WorldGameObject { obj_id = id, _vendor = vendor, data = vendor.vendor_data };
        WorldMap.objs.Add(wgo);
        MainGame.me.save.known_npcs.npcs.Add(new KnownNPC { npc_id = id });
        GameBalance.me.ids.Add(id);
        return wgo;
    }
    public static int Main()
    {
        Check(KeeperMoney.Format(.33f, "ru") == "33 б." && KeeperMoney.Format(1f, "ru") == "1 с.",
            "sub-silver prices use bronze and whole silver has no decimal tail");
        Check(KeeperMoney.Format(148.969971f, "ru") == "1 з. 48 с. 97 б."
            && KeeperMoney.Format(100f, "en") == "1 g", "money uses mixed game denominations and omits zero denominations");
        Check(KeeperMoney.Format(.999f, "ru") == "1 с." && KeeperMoney.Format(0f, "ru") == "0 б."
            && KeeperMoney.Format(99.999f, "ru") == "1 з.", "rounding carries across coin boundaries and preserves factual zero");
        var nonlinear = Quote(4, 50, n => new[] { 0f, 4f, 7f, 9f, 10f }[n]);
        Check(nonlinear.batchPrice == 10 && nonlinear.payout == 10 && nonlinear.affordableQuantity == 4,
            "party uses the game total rather than the first price times quantity");
        var partial = Quote(4, 8, n => new[] { 0f, 4f, 7f, 9f, 10f }[n]);
        Check(partial.batchPrice == 10 && partial.payout == 7 && partial.affordableQuantity == 2,
            "funds buy a complete affordable prefix rather than truncating the payout to money");
        Check(Quote(4, 3, n => 4 * n).affordableQuantity == 0 && Quote(4, 0, n => n).payout == 0,
            "insufficient funds for one item and zero funds are valid observations");
        Check(Quote(2, 5, n => 2.5f * n).affordableQuantity == 2, "exact funds cover the full party");
        Check(!Quote(2, float.NaN, n => n).payout.HasValue && !Quote(2, 10, n => float.PositiveInfinity).batchPrice.HasValue
            && !Quote(0, 10, n => 0).payout.HasValue, "invalid observations stay unknown");
        Check(!Quote(ItemSales.MaxQuotedQuantity + 1, 10, n => { throw new Exception("unbounded quote"); }).payout.HasValue,
            "oversized requests do not block the Unity thread or silently shorten the party");
        var snapshot = new GameSnapshot { inventory = new List<ItemAmount> { new ItemAmount { id = "beer:1", count = 1 } },
            stores = new List<Store> { new Store { items = new List<ItemAmount> {
                new ItemAmount { id = "beer:1", count = 12 }, new ItemAmount { id = "beer:2", count = 30 } } } } };
        var stock = new SnapshotInventory(snapshot);
        var page = new KeeperRecipes.Page { item = "beer:1" };
        Check(ItemSales.Quantity(page, stock) == 1, "a new page starts with one even when stock is available");
        page.saleQuantity = 50;
        Check(ItemSales.Quantity(page, stock) == 13, "the slider counts the exact quality across backpack and storage");
        page.saleItem = "beer:2";
        Check(ItemSales.Item(page) == "beer:2" && ItemSales.Quantity(page, stock) == 30, "quality selection has independent stock");
        page.saleItem = "unrelated";
        Check(ItemSales.Item(page) == "beer:1", "handoff cannot select another family for selling");
        Check(ItemSales.Quantity(page, stock) == 13, "owned party cannot exceed the real stock of the exact quality");
        page.saleItem = "beer:3";
        Check(ItemSales.Quantity(page, stock) == 1, "a missing quality still gets a one-item reference");
        var actualBeer = new GameSnapshot { stores = new List<Store> { new Store { items = new List<ItemAmount> {
            new ItemAmount { id = "beer:3", count = 10 }, new ItemAmount { id = "beer:1", count = 40 } } } } };
        var actualParty = new KeeperRecipes.Page { item = "beer:3", saleQuantity = 10 };
        var actualStock = new SnapshotInventory(actualBeer);
        Check(ItemSales.Quantity(actualParty, actualStock) == 10 && actualStock.InBackpack("beer:3") == 0,
            "ten stored gold beers form a ten-item gold party without bronze beers or remote backpack stock");
        var largeStock = new SnapshotInventory(new GameSnapshot { inventory = new List<ItemAmount> {
            new ItemAmount { id = "beer:3", count = 50000 } } });
        actualParty.saleQuantity = 50000;
        Check(ItemSales.Quantity(actualParty, largeStock) == ItemSales.MaxQuotedQuantity,
            "stock above the quote limit is clamped consistently");
        var now = DateTime.UtcNow;
        var sales = new ItemSaleSnapshot { item = "beer:1", quantity = 4, readUtcTicks = now.Ticks, complete = true };
        sales.offers.Add(new ItemSaleOffer { npc = "expensive", canBuy = true, availableToday = true, presentNow = true,
            batchPrice = 40, payout = 4, affordableQuantity = 1 });
        sales.offers.Add(new ItemSaleOffer { npc = "best", canBuy = true, availableToday = true, presentNow = true,
            batchPrice = 10, payout = 10, affordableQuantity = 4 });
        sales.offers.Add(new ItemSaleOffer { npc = "away", canBuy = true, availableToday = false, presentNow = true,
            payout = 100, affordableQuantity = 4 });
        sales.offers.Add(new ItemSaleOffer { npc = "not-buying", canBuy = false, availableToday = true, presentNow = true,
            payout = 200, affordableQuantity = 4 });
        sales.offers.Add(new ItemSaleOffer { npc = "unknown", canBuy = true, availableToday = null, presentNow = true,
            payout = 300, affordableQuantity = 4 });
        Check(sales.Best().npc == "best", "best uses payable party and excludes unavailable, refusing and unknown NPCs");
        Check(sales.IsCurrent("beer:1", 4, now.AddSeconds(2)) && !sales.IsCurrent("beer:2", 4, now)
            && !sales.IsCurrent("beer:1", 1, now) && !sales.IsCurrent("beer:1", 4, now.AddSeconds(4)),
            "freshness includes item quality, quantity and successful recent read");
        snapshot.sales = sales;
        var copy = new ExportCopy().Capture(snapshot);
        Check(JToken.DeepEquals(JToken.FromObject(snapshot), JToken.FromObject(copy))
            && copy.sales != sales && copy.sales.offers[0] != sales.offers[0], "price DTOs export as detached fields");
        CheckAdapter();
        CheckRoutes();
        Console.WriteLine(tests + " sales assertions passed.");
        return 0;
    }
    static void CheckAdapter()
    {
        MainGame.game_started = true;
        MainGame.me = new MainGame();
        var horadric = Merchant("npc_tavern", 100);
        var refusing = Merchant("npc_blacksmith", 3, false);
        var uninitialized = Merchant("npc_uninitialized", 80, true, false);
        var poor = Merchant("npc_poor", 0);
        var astrologer = Merchant("npc_astrologer", 100);
        MainGame.me.save.day_of_week = 1;
        horadric.gameObject.activeInHierarchy = false;
        GameBalance.me.ids.Add("npc_secret");
        WorldMap.objs.Add(new WorldGameObject { obj_id = "npc_secret", _vendor = horadric._vendor });
        var reader = new VendorQuoteReader();
        var result = reader.Read("beer:2", 4);
        var good = result.offers.Single(o => o.npc == "npc_tavern");
        Check(result.complete && result.offers.Count == 5 && result.offers.All(o => o.npc != "npc_secret"),
            "adapter only reveals known vendor NPCs");
        Check(good.canBuy == true && good.batchPrice == 38 && good.payout == 38 && Trading.lastItem == "beer:2",
            "adapter invokes party calculation with exact quality and current merchant stock");
        Check(good.presentNow == true, "off-screen scene culling is not mistaken for merchant unavailability");
        Check(KeeperAssistantMod.Features.Now.CalendarKnowledge.VisitorDay("npc_actress") == 2,
            "saved Miss Charm NPC ID shares the calendar weekday");
        Check(horadric._vendor.inventory.stock == 7 && horadric._vendor.vendor_data.parameters["money"] == 100
            && horadric._vendor.cur_offer.inventory.Count == 0 && Vendor.constructors == 0 && Trading.constructors == 0,
            "quotes never run mutating constructors, fill stock, move items or change merchant funds/offers");
        Check(result.offers.Single(o => o.npc == "npc_blacksmith").canBuy == false
            && !result.offers.Single(o => o.npc == "npc_blacksmith").batchPrice.HasValue,
            "refusal remains distinct from missing price data");
        Check(result.offers.Single(o => o.npc == "npc_uninitialized").canBuy == null
            && !result.offers.Single(o => o.npc == "npc_uninitialized").money.HasValue,
            "uninitialized engine vendor has no current data rather than a zero price");
        Check(result.offers.Single(o => o.npc == "npc_poor").money == 0
            && result.offers.Single(o => o.npc == "npc_poor").affordableQuantity == 0, "initialized zero money remains factual zero");
        Check(result.offers.Single(o => o.npc == "npc_astrologer").availableToday == false
            && result.offers.Single(o => o.npc == "npc_astrologer").weekday == 0, "weekday is separate from purchase eligibility");
        horadric._vendor.cur_offer.inventory.Add(new Item("merchant-offer", 1));
        Check(!reader.Read("beer:1", 1).offers.Single(o => o.npc == "npc_tavern").batchPrice.HasValue,
            "pending real merchant offer cannot contaminate a preview or be overwritten");
        horadric._vendor.cur_offer.inventory.Clear();
        var savedVendor = horadric._vendor;
        horadric._vendor = null;
        Check(reader.Read("beer:2", 4).offers.Single(o => o.npc == "npc_tavern").batchPrice == 38
            && horadric._vendor == null && horadric.data.parameters["money"] == 100,
            "saved current vendor data is quoted without creating the lazy live vendor");
        horadric._vendor = savedVendor;
        horadric._vendor.inventory.fail = true;
        result = reader.Read("beer:1", 1);
        Check(result.offers.Single(o => o.npc == "npc_tavern").canBuy == null
            && result.offers.Single(o => o.npc == "npc_astrologer").batchPrice.HasValue,
            "one failed merchant does not invalidate other successful quotes");
        CheckLiveLocations(reader, astrologer);
        CheckUnavailableBuyers(reader, astrologer);
        CheckTierRules(reader);
        CheckCampVendors(reader);
        MainGame.game_starting = true;
        Check(!reader.Read("beer:1", 1).complete, "loading never exposes a current quote from another world");
        MainGame.game_starting = false;
        MainGame.me = null;
        Check(!reader.Read("beer:1", 1).complete, "missing world stays unknown");
    }
    static void CheckCampVendors(VendorQuoteReader reader)
    {
        const string cookId = "npc_refugee_cook";
        const string topic = "@cook_vendor_inventory_1";
        var cook = new WorldGameObject { obj_id = cookId, zone = "refugees_camp", data = new Item() };
        WorldMap.objs.Add(cook);
        var save = MainGame.me.save;
        var oldWarehouse = Merchant("vendor_refugee_cook_1", 36);
        oldWarehouse.custom_tag = "vendor_refugee_cook";
        var warehouse = Merchant("vendor_refugee_cook_2", 73);
        warehouse.custom_tag = oldWarehouse.custom_tag;
        warehouse.cur_gd_point = "default_destroy_point";
        warehouse._vendor = null;
        Merchant("body_spawn", 45);
        save.unlocked_phrases.Add(topic);
        Check(reader.Read("beer:1", 1).offers.All(o => o.npc != cookId && o.npc != "body_spawn"
            && o.npc != oldWarehouse.obj_id && o.npc != warehouse.obj_id),
            "unknown camp NPCs and hidden warehouse or body-spawn IDs never become public sellers");
        save.known_npcs.npcs.Add(new KnownNPC { npc_id = cookId });
        Check(!reader.Read("beer:1", 1).offers.Single(o => o.npc == cookId).money.HasValue,
            "two enabled warehouses with the same tag keep the quote unknown");
        oldWarehouse.disabled = true;
        GameBalance.me.rules[warehouse.obj_id] = new VendorDefinition {
            not_buying = new List<VendorDefinition.ItemModificator> {
                new VendorDefinition.ItemModificator { item_name = "beer:2", tier = 0 } } };
        var quote = reader.Read("beer:1", 1).offers.Single(o => o.npc == cookId);
        Check(quote.money == 73 && quote.payout == 8 && quote.presentNow == true
            && quote.location == "Лагерь беженцев" && warehouse._vendor == null,
            "active saved warehouse prices use the current balance and the visible NPC's location");
        Check(reader.Read("beer:2", 1).offers.Single(o => o.npc == cookId).canBuy == false,
            "detached warehouse quote uses the warehouse definition rather than the NPC ID");
        cook.data.parameters["on_the_way_now"] = 1;
        Check(!reader.Read("beer:1", 1).offers.Single(o => o.npc == cookId).payout.HasValue,
            "moving camp NPC does not advertise an actionable quote");
        save.black_list_of_phrases.Add(topic);
        Check(reader.Read("beer:1", 1).offers.All(o => o.npc != cookId),
            "a blacklisted topic cannot advertise trade");
        var lender = Merchant("npc_refugee_moneylender", 100);
        lender.zone = cook.zone;
        lender.data.parameters["is_player_took_money"] = 1;
        Check(!reader.Read("beer:1", 1).offers.Single(o => o.npc == lender.obj_id).payout.HasValue,
            "the moneylender's outstanding debt branch has no trade option");
        lender.data.parameters["is_player_took_money"] = 0;
        Check(reader.Read("beer:1", 1).offers.Single(o => o.npc == lender.obj_id).payout == 8,
            "moneylender quotes from the contact's own warehouse when trade is available");
        var koukol = Merchant("npc_hunchback", 100);
        Check(reader.Read("beer:1", 1).offers.All(o => o.npc != koukol.obj_id),
            "Koukol is a known character before his trade topic unlocks");
        save.unlocked_phrases.Add("@koukol_trade");
        Check(reader.Read("beer:1", 1).offers.Single(o => o.npc == koukol.obj_id).payout == 8,
            "Koukol uses his own vendor after the introductory dialogue");
    }

    static void CheckLiveLocations(VendorQuoteReader reader, WorldGameObject astrologer)
    {
        var dig = Merchant("npc_dig", 8);
        dig.zone = "";
        dig.pos = new UnityEngine.Vector2(20904, -1864);
        dig.cur_gd_point = "npc_dig_finish";
        var absentClone = new WorldGameObject { obj_id = dig.obj_id, _vendor = dig._vendor, disabled = true };
        WorldMap.objs.Insert(0, absentClone);
        var offer = reader.Read("beer:1", 1).offers.Single(o => o.npc == dig.obj_id);
        Check(offer.location == "Между деревней и маяком" && offer.presentNow == true && offer.availableToday == true && offer.money == 8,
            "a present unzoned Dig's campsite is part of the current quote and wins over inactive duplicates");
        dig.disabled = true;
        offer = reader.Read("beer:1", 1).offers.Single(o => o.npc == dig.obj_id);
        Check(offer.location == null && offer.presentNow == false && offer.availableToday == true && offer.money == 8,
            "a static landmark cannot imply current presence or change observed funds");
        astrologer.cur_gd_point = "gd_stock_astrologer";
        offer = reader.Read("beer:1", 1).offers.Single(o => o.npc == astrologer.obj_id);
        Check(offer.presentNow == false && offer.availableToday == false && offer.location ==
            KeeperAssistantMod.Features.Now.CalendarKnowledge.Location(0, "ru"),
            "scheduled visitors keep their calendar location as a separate signal while away");
        var horadric = Merchant("npc_tavern owner", 100);
        horadric.zone = "tavern";
        horadric.pos = new UnityEngine.Vector2(5368, -7744);
        Check(reader.Read("beer:1", 1).offers.Single(o => o.npc == horadric.obj_id).location == "Дохлая Кляча",
            "Horadric's offer uses the native Russian zone name");
        ItemLabels.Language = "en";
        Check(reader.Read("beer:1", 1).offers.Single(o => o.npc == horadric.obj_id).location == "Dead Horse",
            "Horadric's next offer follows the changed game language");
        ItemLabels.Language = "ru";
    }
    static void CheckUnavailableBuyers(VendorQuoteReader reader, WorldGameObject astrologer)
    {
        var save = MainGame.me.save;
        int day = save.day_of_week;
        save.day_of_week = 0;
        astrologer.cur_gd_point = "";
        astrologer.zone = "";
        astrologer.data.parameters["on_the_way_now"] = 1;
        var road = reader.Read("beer:1", 1).offers.Single(o => o.npc == astrologer.obj_id);
        Check(road.availableToday == true && road.presentNow == false && road.location == null && road.batchPrice.HasValue,
            "A travelling buyer keeps the quote but has no invented meeting location");
        astrologer.cur_gd_point = "gd_finish_astrologer";
        astrologer.data.parameters["on_the_way_now"] = 0;
        var here = reader.Read("beer:1", 1).offers.Single(o => o.npc == astrologer.obj_id);
        Check(here.presentNow == true && here.location == "у маяка", "An arrived buyer regains the scheduled location");
        astrologer.cur_gd_point = "gd_stock_astrologer";
        save.day_of_week = day;
        var farmer = Merchant("npc_farmer", 100);
        farmer.pos = new UnityEngine.Vector2(12782, -14646);
        farmer.data.parameters["is_in_home"] = 1;
        var closed = reader.Read("beer:1", 1).offers.Single(o => o.npc == farmer.obj_id);
        Check(closed.presentNow == false && closed.availableToday == true && closed.canBuy == true,
            "The closed farmhouse blocks today's buyer without removing price information");
        var choices = new ItemSaleSnapshot { offers = { road, closed } };
        Check(choices.Best() == null, "A travelling visitor and an inaccessible farmer cannot be recommended");
        farmer.data.parameters["is_in_home"] = 0;
        Check(reader.Read("beer:1", 1).offers.Single(o => o.npc == farmer.obj_id).presentNow == true,
            "A new quote recognizes the reopened farmhouse");
    }

    static void CheckTierRules(VendorQuoteReader reader)
    {
        Item.definitions["tier-beer:3"] = new ItemDefinition { product_tier = 3 };
        var locked = Merchant("npc_tier_locked", 100);
        var permanent = Merchant("npc_permanent_refusal", 100);
        var currentOnly = Merchant("npc_current_tier_refusal", 100);
        var wrongProduct = Merchant("npc_wrong_product", 100, false);
        GameBalance.me.rules[permanent.obj_id] = new VendorDefinition { not_buying = new List<VendorDefinition.ItemModificator> {
            new VendorDefinition.ItemModificator { item_name = "beer:2", tier = 0 } } };
        GameBalance.me.rules[currentOnly.obj_id] = new VendorDefinition { not_buying = new List<VendorDefinition.ItemModificator> {
            new VendorDefinition.ItemModificator { item_name = "beer:2", tier = 1 } } };
        string liveParams = JObject.FromObject(locked.data.parameters).ToString();
        int liveStock = locked._vendor.inventory.stock;
        var result = reader.Read("tier-beer:3", 10);
        var future = result.offers.Single(o => o.npc == locked.obj_id);
        Check(future.canBuy == false && future.currentTier == 1 && future.requiredTier == 3,
            "product tier is checked against each higher game tier and the first eligible tier is reported");
        Check(!future.batchPrice.HasValue && !future.payout.HasValue && !future.affordableQuantity.HasValue,
            "a possible future buyer never becomes a current offer or receives a hypothetical future price");
        Check(JObject.FromObject(locked.data.parameters).ToString() == liveParams && locked._vendor.cur_tier == 1
            && locked._vendor.inventory.stock == liveStock && locked._vendor.cur_offer.inventory.Count == 0,
            "future-tier probes preserve live tier, all parameters, inventory and real offer");
        result = reader.Read("beer:2", 4);
        var conditional = result.offers.Single(o => o.npc == currentOnly.obj_id);
        Check(conditional.canBuy == false && conditional.requiredTier == 2 && conditional.currentTier == 1,
            "not_buying restricted to the current tier is re-evaluated at the next tier");
        var never = result.offers.Single(o => o.npc == permanent.obj_id);
        Check(never.canBuy == false && !never.requiredTier.HasValue,
            "tier-zero not_buying remains a refusal at every candidate tier");
        Check(!result.offers.Single(o => o.npc == wrongProduct.obj_id).requiredTier.HasValue,
            "raising tier does not invent an unlocked product type or quest unlock");
        locked.data.parameters["vendor_tier"] = 3;
        result = reader.Read("tier-beer:3", 1);
        Check(result.offers.Single(o => o.npc == locked.obj_id).canBuy == true
            && result.offers.Single(o => o.npc == locked.obj_id).currentTier == 3
            && !result.offers.Single(o => o.npc == locked.obj_id).requiredTier.HasValue,
            "an already eligible tier produces only a current price and no future-tier requirement");
        currentOnly.data.parameters["vendor_tier"] = 3;
        GameBalance.me.rules[currentOnly.obj_id].not_buying[0].tier = 3;
        result = reader.Read("beer:2", 1);
        Check(!result.offers.Single(o => o.npc == currentOnly.obj_id).requiredTier.HasValue,
            "a refusal at the highest supported game tier does not invent a fourth tier");
        currentOnly.data.parameters["vendor_tier"] = 1;
        GameBalance.me.rules[currentOnly.obj_id].not_buying[0].tier = 1;
        GameBalance.me.rules[currentOnly.obj_id].failFromTier = 2;
        result = reader.Read("beer:2", 1);
        Check(result.offers.Single(o => o.npc == currentOnly.obj_id).canBuy == false
            && !result.offers.Single(o => o.npc == currentOnly.obj_id).requiredTier.HasValue,
            "unknown future rules do not erase an observed current refusal or invent a tier requirement");
    }
    static ItemSaleRoute Route(string item, string route)
    {
        return SaleRouteReader.Read(item).SingleOrDefault(r => r.route == route);
    }
    static void CheckRoutes()
    {
        MainGame.me = null;
        Check(Route("cup_beer:3", "tavern").availability == "unknown"
            && Route("cup_beer:3", "inquisitorBuffet").availability == "unknown",
            "known applicable routes stay unknown when no save is loaded");
        Check(SaleRouteReader.Read("cup_beer:4").Count == 0 && SaleRouteReader.Read("meal:burger:1").Count == 0
            && SaleRouteReader.Read("wheat_crop").Count == 0,
            "route applicability uses exact IDs and never suggests gold-only buffet for other qualities");
        Check(Route("cup_beer:1", "inquisitorBuffet") == null
            && Route("meal:burger:3", "tavern") == null && Route("burger:3", "inquisitorBuffet") == null,
            "buffet accepts the actual meal:burger:3 ID and tavern drinks do not imply event food sales");
        MainGame.me = new MainGame();
        MainGame.game_started = true;
        MainGame.me.player.data = new Item("player", 1) { isLive = true };
        var player = MainGame.me.player.data;
        player.parameters["tavern_built"] = 1;
        player.parameters["do_tavern_sellings"] = 1;
        Check(Route("cup_mead:2", "tavern").availability == "unknown" && PlayersTavernEngine.constructors == 0,
            "a missing tavern engine is not lazily constructed or treated as an available route");
        var engine = (PlayersTavernEngine)FormatterServices.GetUninitializedObject(typeof(PlayersTavernEngine));
        engine.ITEMS_SELLING_IN_TAVERN = new[] { "cup_beer:1", "cup_beer:2", "cup_beer:3",
            "cup_mead:1", "cup_mead:2", "cup_mead:3", "bottle_red_vine:1", "bottle_red_vine:2", "bottle_red_vine:3", "bottle_booz_xxx" };
        MainGame.me.save.players_tavern_engine = engine;
        WorldZone.ids.Add("player_tavern_cellar");
        WorldZone.ids.Add("players_tavern");
        DLCEngine.stories = false;
        Check(Route("bottle_red_vine:2", "tavern").condition == "dlcStories"
            && Route("bottle_red_vine:2", "tavern").availability == "locked", "missing installed Stories content is an explicit DLC condition");
        DLCEngine.stories = true;
        DLCEngine.fail = true;
        Check(Route("cup_beer:1", "tavern").availability == "unknown", "failed DLC observation is unknown rather than locked");
        var routeFailureMerchant = Merchant("npc_route_failure", 100);
        var withRouteFailure = new VendorQuoteReader().Read("cup_beer:1", 1);
        Check(withRouteFailure.offers.Single(o => o.npc == routeFailureMerchant.obj_id).batchPrice.HasValue
            && withRouteFailure.routes.Single(r => r.route == "tavern").availability == "unknown",
            "a failed route observation does not erase an independently successful merchant quote");
        MainGame.me.save.known_npcs.npcs.Clear();
        DLCEngine.fail = false;
        player.parameters.Remove("tavern_built");
        Check(Route("cup_beer:1", "tavern").condition == "tavernBuild", "canonical absent build flag means tavern construction is required");
        player.parameters["tavern_built"] = 1;
        player.parameters["do_tavern_sellings"] = 0;
        Check(Route("cup_mead:3", "tavern").condition == "tavernStartSelling",
            "built tavern with the selling gate still off does not promise sales");
        player.parameters["do_tavern_sellings"] = 1;
        string playerBefore = JObject.FromObject(player.parameters).ToString();
        string supportedBefore = string.Join(",", engine.ITEMS_SELLING_IN_TAVERN);
        Check(engine.ITEMS_SELLING_IN_TAVERN.All(id => Route(id, "tavern").availability == "available"),
            "all exact engine-supported beers, meads, wines and spirits have the cellar route");
        WorldZone.ids.Remove("player_tavern_cellar");
        Check(Route("cup_beer:3", "tavern").availability == "unknown", "missing runtime cellar does not invent an operational tavern");
        WorldZone.ids.Add("player_tavern_cellar");
        player.parameters["do_tavern_sellings"] = float.NaN;
        Check(Route("cup_beer:3", "tavern").availability == "unknown", "nonfinite game flags are not treated as opened routes");
        player.parameters["do_tavern_sellings"] = 1;
        WorldMap.objs.Clear();
        Check(Route("cup_beer:3", "inquisitorBuffet").availability == "unknown",
            "missing Inquisitor data remains unknown, independently of an open tavern");
        var npc = new WorldGameObject { obj_id = "npc_inquisitor", custom_tag = "npc_inquisitor", data = new Item("npc", 1) { isLive = true } };
        var stall = new WorldGameObject { obj_id = "vendor_stall", custom_tag = "vendor_stall", data = new Item("stall", 1) { isLive = true } };
        WorldMap.objs.Add(npc);
        WorldMap.objs.Add(stall);
        Check(Route("meal:burger:3", "inquisitorBuffet").condition == "inquisitorProgress",
            "before the tent introduction the buffet reports story progress rather than a current buyer");
        npc.data.parameters["player_shown_the_tent"] = 1;
        Check(Route("cup_beer:3", "inquisitorBuffet").condition == "inquisitorWeekly",
            "the game's exhausted weekly burning flag is a current condition, not permanent closure");
        npc.data.parameters["burning_once_at_week_available"] = 1;
        var buffet = Route("cup_beer:3", "inquisitorBuffet");
        Check(buffet.availability == "available" && buffet.condition == "inquisitorSupplies"
            && buffet.requiredItems.Count == 2 && buffet.requiredItems[0].id == "cup_beer:3" && buffet.requiredItems[0].count == 10
            && buffet.requiredItems[1].id == "meal:burger:3" && buffet.requiredItems[1].count == 5,
            "open buffet exposes the exact fixed ten-gold-beer and five-gold-burger set, without a fabricated quote");
        stall.data.parameters["beer_active"] = 1;
        Check(Route("cup_beer:3", "inquisitorBuffet").condition == "inquisitorSupplied"
            && Route("cup_beer:3", "inquisitorBuffet").availability == "locked"
            && Route("meal:burger:3", "inquisitorBuffet").availability == "available",
            "already delivered beer cannot be offered again while the missing burger component remains eligible");
        npc.data.parameters["do_count_weeks_after_first_tasty"] = 3;
        Check(Route("meal:burger:3", "inquisitorBuffet").availability == "available",
            "third story visit remains within the exact game's less-than-four gate");
        npc.data.parameters["do_count_weeks_after_first_tasty"] = 4;
        Check(Route("cup_beer:3", "inquisitorBuffet").availability == "completed"
            && Route("meal:burger:3", "inquisitorBuffet").condition == "inquisitorFinished",
            "fourth story visit follows the game's permanent buffet closure even if weekly and supply flags remain set");
        npc.data.parameters["do_count_weeks_after_first_tasty"] = float.PositiveInfinity;
        Check(Route("meal:burger:3", "inquisitorBuffet").availability == "unknown", "invalid story counter never implies completion");
        npc.data.parameters["do_count_weeks_after_first_tasty"] = 1;
        WorldMap.objs.Remove(stall);
        Check(Route("meal:burger:3", "inquisitorBuffet").availability == "unknown",
            "a missing stall after introduction is missing data rather than a refusal");
        WorldMap.objs.Add(stall);
        string npcBefore = JObject.FromObject(npc.data.parameters).ToString();
        string stallBefore = JObject.FromObject(stall.data.parameters).ToString();
        var actual = new VendorQuoteReader().Read("cup_beer:3", 10);
        Check(actual.routes.Count == 2 && actual.routes.Any(r => r.availability == "available")
            && JObject.FromObject(player.parameters).ToString() == playerBefore
            && JObject.FromObject(npc.data.parameters).ToString() == npcBefore
            && JObject.FromObject(stall.data.parameters).ToString() == stallBefore
            && string.Join(",", engine.ITEMS_SELLING_IN_TAVERN) == supportedBefore
            && PlayersTavernEngine.constructors == 0 && Vendor.constructors == 0 && Trading.constructors == 0,
            "integrated route reads preserve live player/NPC/stall parameters and supported item lists without mutating constructors");
        var copied = new ExportCopy().Capture(actual);
        Check(JToken.DeepEquals(JToken.FromObject(actual), JToken.FromObject(copied))
            && copied.routes != actual.routes && copied.routes[1] != actual.routes[1]
            && copied.routes[1].requiredItems[0] != actual.routes[1].requiredItems[0],
            "route DTOs and bundle items export as detached primitive data");
        MainGame.game_starting = true;
        Check(Route("cup_beer:3", "tavern").availability == "unknown"
            && Route("cup_beer:3", "inquisitorBuffet").availability == "unknown",
            "loading suppresses old-world route statuses as well as ordinary prices");
        MainGame.game_starting = false;
    }
}

// Engine boundary substitutes. The constructors deliberately fail if the adapter calls them.
public class Item
{
    public string id; public int value;
    public List<Item> inventory = new List<Item>();
    public Dictionary<string, float> parameters = new Dictionary<string, float>();
    public bool isLive;
    public static Dictionary<string, ItemDefinition> definitions = new Dictionary<string, ItemDefinition>();
    public ItemDefinition definition
    {
        get { ItemDefinition known; return id == "unknown" ? null : definitions.TryGetValue(id ?? "", out known) ? known : new ItemDefinition(); }
    }
    public Item() { }
    public Item(string id, int value) { this.id = id; this.value = value; }
    public float GetParam(string id, float fallback) { float value; return parameters.TryGetValue(id, out value) ? value : fallback; }
    public void SetParam(string id, float value)
    {
        if (isLive) throw new Exception("live vendor parameter mutation");
        parameters[id] = value;
    }
}
public class ItemDefinition { public const int MAX_PRODUCT_TIER = 3; public int product_tier = 1; }
public class Inventory { public Item data; public Inventory(Item data, string name, string preset) { this.data = data; } }
public class MultiInventory
{
    public bool buys = true, fail; public int stock;
    public MultiInventory() { }
    public MultiInventory(Inventory first, Inventory second, Inventory third) { stock = (int)first.data.GetParam("stock", 0); }
}
public class Vendor
{
    public static int constructors;
    public string id; public Item vendor_data, cur_offer; public MultiInventory inventory;
    public Vendor() { constructors++; throw new Exception("mutating vendor constructor"); }
    public float cur_money { get { return vendor_data.GetParam("money", 0); } }
    public int cur_tier { get { return (int)vendor_data.GetParam("vendor_tier", 0); } }
    public bool CanBuyItem(Item item, bool tier)
    {
        if (!inventory.buys || item.definition == null || tier && item.definition.product_tier > cur_tier) return false;
        VendorDefinition rules;
        if (GameBalance.me.rules.TryGetValue(id, out rules))
        {
            if (rules.failFromTier > 0 && cur_tier >= rules.failFromTier) throw new Exception("unknown future product rule");
            foreach (var rule in rules.not_buying)
                if (rule.item_name == item.id && (rule.tier < 1 || rule.tier == cur_tier)) return false;
        }
        return true;
    }
}
public class Trading
{
    public static int constructors; public static string lastItem;
    public Vendor trader; public Item player_offer;
    public Trading() { constructors++; throw new Exception("mutating trading constructor"); }
    public float GetTotalBalance()
    {
        if (trader.inventory.fail) throw new Exception("engine calculation failed");
        CheckEmptyVendorOffer();
        var item = player_offer.inventory.Single(); lastItem = item.id;
        float total = 0;
        for (int n = 1; n <= item.value; n++) total += trader.inventory.stock + n;
        return total;
    }
    void CheckEmptyVendorOffer() { if (trader.cur_offer.inventory.Count != 0) throw new Exception("real offer leaked"); }
}
public class VendorDefinition
{
    public class ItemModificator { public string item_name; public int tier; }
    public int failFromTier;
    public List<ItemModificator> not_buying = new List<ItemModificator>();
}
public class GameBalance
{
    public static GameBalance me = new GameBalance(); public HashSet<string> ids = new HashSet<string>();
    public Dictionary<string, VendorDefinition> rules = new Dictionary<string, VendorDefinition>();
    public T GetDataOrNull<T>(string id) where T : class, new() { return ids.Contains(id) ? new T() : null; }
}
public class WorldGameObject
{
    public string obj_id, custom_tag, cur_gd_point, zone = "village";
    public bool is_removed, is_dead, is_player, disabled;
    public Vendor _vendor;
    public UnityEngine.Vector2 pos;
    public Item data;
    public FakeGameObject gameObject = new FakeGameObject();
    public string GetMyWorldZoneId() { return zone; }
    public float GetParam(string name, float fallback) { return data == null ? fallback : data.GetParam(name, fallback); }
    public bool IsDisabled() { return disabled; }
    public Vendor vendor { get { throw new Exception("lazy vendor initialization"); } }
}
public class FakeGameObject { public bool activeInHierarchy = true; public FakeScene scene = new FakeScene(); }
public class FakeScene { public bool isLoaded = true; public string name = "scene_graveyard"; }
public class KnownNPC { public string npc_id; }
public class KnownNPCList { public List<KnownNPC> npcs = new List<KnownNPC>(); }
public class GameSave
{
    public KnownNPCList known_npcs = new KnownNPCList(); public int day_of_week;
    public List<string> unlocked_phrases = new List<string>(), black_list_of_phrases = new List<string>();
    public PlayersTavernEngine players_tavern_engine;
}
public class PlayersTavernEngine
{
    public static int constructors;
    public string[] ITEMS_SELLING_IN_TAVERN;
    public PlayersTavernEngine() { constructors++; throw new Exception("tavern engine initialization"); }
}
public static class DLCEngine
{
    public enum DLCVersion { None = 0, BreakingDead = 1, Stories = 2, Refugees = 3, Souls = 4 }
    public static bool stories = true, fail;
    public static bool IsDLCAvailable(DLCVersion version)
    {
        if (fail) throw new Exception("DLC read failed");
        return version != DLCVersion.Stories || stories;
    }
}
public class WorldZone
{
    public static HashSet<string> ids = new HashSet<string>();
    public static WorldZone GetZoneByID(string id, bool error) { return ids.Contains(id) ? new WorldZone() : null; }
    public UnityEngine.Bounds GetBounds() { return new UnityEngine.Bounds(); }
}
public class MainGame
{
    public static bool game_started, game_starting; public static MainGame me;
    public GameSave save = new GameSave(); public WorldGameObject player = new WorldGameObject();
}
public class WorldMap { public static List<WorldGameObject> objs = new List<WorldGameObject>(); }
namespace UnityEngine
{
    public struct Bounds { public Vector2 min, max; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Rect
    {
        float left, bottom, right, top;
        public static Rect MinMaxRect(float left, float bottom, float right, float top)
        { return new Rect { left = left, bottom = bottom, right = right, top = top }; }
        public bool Contains(Vector2 p) { return p.x >= left && p.x < right && p.y >= bottom && p.y < top; }
    }
}
namespace KeeperAssistantMod.Game
{
    public static class ItemLabels
    {
        public static string Language = "ru";
        public static string NPCName(string id) { return id; }
        public static string ZoneName(string id) { return id == "refugees_camp" ? "Лагерь беженцев" : id; }
    }
}
