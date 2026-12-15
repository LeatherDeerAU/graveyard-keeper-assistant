using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.Game
{
    // Reads only the selected item's routes. Never constructs the tavern engine,
    // calls a selling/event node, starts a craft, or edits a live parameter.
    public static class SaleRouteReader
    {
        // PlayersTavernEngine's constructor in the supported game. This fallback
        // lets an unavailable world show an unknown route without constructing it.
        static readonly string[] tavernDrinks = {
            "cup_beer:1", "cup_beer:2", "cup_beer:3",
            "cup_mead:1", "cup_mead:2", "cup_mead:3",
            "bottle_red_vine:1", "bottle_red_vine:2", "bottle_red_vine:3", "bottle_booz_xxx"
        };

        public static List<ItemSaleRoute> Read(string itemId)
        {
            var result = new List<ItemSaleRoute>();
            var game = MainGame.me;
            bool ready = MainGame.game_started && !MainGame.game_starting && game != null
                && game.save != null && game.player != null;
            var supported = ready && game.save.players_tavern_engine != null
                ? game.save.players_tavern_engine.ITEMS_SELLING_IN_TAVERN : null;
            if ((supported ?? tavernDrinks).Contains(itemId, StringComparer.Ordinal))
            {
                var route = Unknown("tavern");
                result.Add(route);
                if (ready && supported != null) ReadTavern(route, game.player.data);
            }
            if (itemId == "cup_beer:3" || itemId == "meal:burger:3")
            {
                var route = Unknown("inquisitorBuffet");
                route.requiredItems.Add(new ItemAmount { id = "cup_beer:3", count = 10 });
                route.requiredItems.Add(new ItemAmount { id = "meal:burger:3", count = 5 });
                result.Add(route);
                if (ready) ReadBuffet(route, itemId);
            }
            return result;
        }

        static ItemSaleRoute Unknown(string id)
        {
            return new ItemSaleRoute { route = id, availability = "unknown", condition = "stateUnknown" };
        }
        static void Set(ItemSaleRoute route, string availability, string condition)
        {
            route.availability = availability;
            route.condition = condition;
        }
        static void ReadTavern(ItemSaleRoute route, Item player)
        {
            try
            {
                if (player == null) return;
                // DLCEngine checks only Application.dataPath/gamedata_2.dat.
                if (!DLCEngine.IsDLCAvailable(DLCEngine.DLCVersion.Stories)) { Set(route, "locked", "dlcStories"); return; }
                float? built = Param(player, "tavern_built"), selling = Param(player, "do_tavern_sellings");
                if (!built.HasValue || !selling.HasValue) return;
                if (built < 1) { Set(route, "locked", "tavernBuild"); return; }
                if (selling < 1) { Set(route, "locked", "tavernStartSelling"); return; }
                // Flow_DoTavernSellings needs both enabled zones. Do not build a
                // MultiInventory or ask for stock: the flow itself changes items.
                if (WorldZone.GetZoneByID("player_tavern_cellar", false) == null
                    || WorldZone.GetZoneByID("players_tavern", false) == null) return;
                Set(route, "available", "tavernCellar");
            }
            catch { /* Missing or inconsistent runtime state stays unknown. */ }
        }
        static void ReadBuffet(ItemSaleRoute route, string itemId)
        {
            try
            {
                var npc = Object("npc_inquisitor");
                if (npc == null) return;
                float? weeks = Param(npc.data, "do_count_weeks_after_first_tasty");
                float? shown = Param(npc.data, "player_shown_the_tent");
                if (!weeks.HasValue || !shown.HasValue) return;
                // vendor_stall's click graph refuses every attempt at >=4.
                // This is elapsed story visits, not a count of sales to predict.
                if (weeks >= 4) { Set(route, "completed", "inquisitorFinished"); return; }
                if (shown < 1) { Set(route, "locked", "inquisitorProgress"); return; }
                var stall = Object("vendor_stall");
                if (stall == null) return;
                float? supplied = Param(stall.data, itemId == "cup_beer:3" ? "beer_active" : "burgers_active");
                float? weekly = Param(npc.data, "burning_once_at_week_available");
                if (!supplied.HasValue || !weekly.HasValue) return;
                if (supplied >= 1) { Set(route, "locked", "inquisitorSupplied"); return; }
                if (weekly < 1) { Set(route, "locked", "inquisitorWeekly"); return; }
                Set(route, "available", "inquisitorSupplies");
            }
            catch { /* Off-scene/missing data does not mean a permanently closed route. */ }
        }
        static WorldGameObject Object(string id)
        {
            var objects = WorldMap.objs;
            if (objects == null) return null;
            return objects.FirstOrDefault(o => o != null && !o.is_removed && !o.is_dead && o.custom_tag == id)
                ?? objects.FirstOrDefault(o => o != null && !o.is_removed && !o.is_dead && o.obj_id == id);
        }
        static float? Param(Item data, string key)
        {
            if (data == null) return null;
            // The game's flag/compare nodes use the same zero default. A missing
            // actor or a failed/nonfinite read is distinct from an absent flag.
            float value = data.GetParam(key, 0f);
            return float.IsNaN(value) || float.IsInfinity(value) ? (float?)null : value;
        }
    }
}
