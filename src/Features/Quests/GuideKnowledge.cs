using System.Collections.Generic;
using KeeperAssistantMod.Localization;
using Guide = KeeperAssistantMod.Features.Quests.QuestGuideService.Guide;

namespace KeeperAssistantMod.Features.Quests
{
    // Reference routes. Current-save advice is evaluated separately.
    public static class GuideKnowledge
    {
        static Guide G(string title, string next, string location, string source, params string[] steps)
        {
            return new Guide { title = title, next = next, location = location, source = "https://graveyardkeeper.fandom.com/wiki/" + source, steps = steps };
        }
        public static Dictionary<string, Guide> Create(string language)
        {
            System.Func<string, string> T = key => ModText.Get(key, language);
            var d = new Dictionary<string, Guide>();
            Guide g;
            d["player_main"] = G(T("guide.player_main.1"), T("guide.player_main.2"), T("guide.player_main.3"), "Portal");
            d["player_portal"] = G(T("guide.player_portal.1"), T("guide.player_portal.2"), T("guide.player_main.3"), "Portal");
            d["player_laser"] = G(T("guide.player_laser.1"), T("guide.player_laser.2"), T("guide.player_main.3"), "Emitter");
            g = d["dlc_souls_s1"] = G(T("guide.dlc_souls_s1.1"), T("guide.dlc_souls_s1.2"), T("guide.dlc_souls_s1.3"), "Old_rusty_key");
            g.needs.Add("cup_beer:1", 1);
            g.needs.Add("sand_river", 1);
            g.deliver = T("guide.dlc_souls_s1.4");
            d["zombie_blueprints"] = G(T("guide.zombie_blueprints.1"), T("guide.zombie_blueprints.2"), T("guide.zombie_blueprints.3"), "Gunter");
            g = d["astrologer_acid"] = G(T("guide.astrologer_acid.1"), T("guide.astrologer_acid.2"), T("guide.astrologer_acid.3"), "Astrologer");
            g.weekday = 0;
            g.needs.Add("acid", 1);
            g.deliver = T("guide.astrologer_acid.4");
            g = d["astrologer_tools"] = G(T("guide.astrologer_tools.1"), T("guide.astrologer_tools.2"), T("guide.astrologer_tools.3"), "Restoration_tools");
            g.weekday = 0;
            g = d["inquisitor_tent"] = G(T("guide.inquisitor_tent.1"), T("guide.inquisitor_tent.2"), T("guide.inquisitor_tent.3"), "Buffet_tent");
            g.weekday = 5;
            g.needs.Add("rope_hemp", 5);
            g.needs.Add("wooden_plank", 15);
            g.needs.Add("nails", 20);
            g.deliver = T("guide.inquisitor_tent.4");
            g = d["snake_blood"] = G(T("guide.snake_blood.1"), T("guide.snake_blood.2"), T("guide.snake_blood.3"), "Snake");
            g.weekday = 4;
            g.needs.Add("nails_bloody", 5);
            g.needs.Add("pail_blood", 1);
            g.deliver = T("guide.snake_blood.4");
            g = d["merchant_curse"] = G(T("guide.merchant_curse.1"), T("guide.merchant_curse.2"), T("guide.merchant_curse.3"), "Merchant");
            g.weekday = 3;
            g.needs.Add("taste_booster:alchemy_1_spice", 1);
            g.deliver = T("guide.merchant_curse.4");
            g = d["merchant_trade"] = G(T("guide.merchant_trade.1"), T("guide.merchant_trade.2"), T("guide.merchant_trade.3"), "Merchant", T("guide.merchant_trade.4"), T("guide.merchant_trade.5"), T("guide.merchant_trade.6"));
            g.weekday = 3;
            g = d["actress_faith"] = G(T("guide.actress_faith.1"), T("guide.actress_faith.2"), T("guide.actress_faith.3"), "Ms._Charm");
            g.weekday = 2;
            g.needs.Add("faith", 5);
            g.deliver = T("guide.actress_faith.4");
            g = d["dlc_refugees_s_ev_d1_cookbook"] = G(T("guide.dlc_refugees_s_ev_d1_cookbook.1"), T("guide.dlc_refugees_s_ev_d1_cookbook.2"), T("guide.dlc_refugees_s_ev_d1_cookbook.3"), "Cookbook");
            g.needs.Add("book_of_receipts", 1);
            g.deliver = T("guide.dlc_refugees_s_ev_d1_cookbook.4");
            g = d["dlc_refugees_s_ev_d1_5_apples"] = G(T("guide.dlc_refugees_s_ev_d1_5_apples.1"), T("guide.dlc_refugees_s_ev_d1_5_apples.2"), T("guide.dlc_refugees_s_ev_d1_5_apples.3"), "Donkey");
            g.needs.Add("fruit:apple_red_crop", 5);
            g.deliver = T("guide.dlc_refugees_s_ev_d1_5_apples.4");
            d["s_ev_6_rose_vampire"] = G(T("guide.s_ev_6_rose_vampire.1"), T("guide.s_ev_6_rose_vampire.2"), null, "Locations");
            d["s_ev_6_fs_vampire"] = G(T("guide.s_ev_6_fs_vampire.1"), T("guide.s_ev_6_fs_vampire.2"), T("guide.s_ev_6_fs_vampire.3"), "Locations");
            d["s_ev_6_chain_vampire"] = G(T("guide.s_ev_6_chain_vampire.1"), T("guide.s_ev_6_chain_vampire.2"), T("guide.s_ev_6_chain_vampire.3"), "Locations");
            d["s_ev_5_find_the_vampire"] = G(T("guide.s_ev_5_find_the_vampire.1"), T("guide.s_ev_5_find_the_vampire.2"), T("guide.s_ev_5_find_the_vampire.3"), "Locations");
            g = d["horadric_stampedmeat"] = G(T("guide.horadric_stampedmeat.1"), T("guide.horadric_stampedmeat.2"), T("guide.horadric_stampedmeat.3"), "Stamp");
            g.needs.Add("packet_meat", 1);
            g.deliver = T("guide.horadric_stampedmeat.4");
            d["dlc_stories_goal_land_horadric"] = G(T("guide.dlc_stories_goal_land_horadric.1"), T("guide.dlc_stories_goal_land_horadric.2"), T("guide.dlc_stories_goal_land_horadric.3"), "Gerry", T("guide.dlc_stories_goal_land_horadric.4"), T("guide.dlc_stories_goal_land_horadric.5"), T("guide.dlc_stories_goal_land_horadric.6"));
            g = d["gypsy_fish"] = G(T("guide.gypsy_fish.1"), T("guide.gypsy_fish.2"), T("guide.gypsy_fish.3"), "Quality_fish_fillet");
            g.needs.Add("fillet_fish:fillet_fish_red:2", 4);
            g = d["clotho_pumpkin"] = G(T("guide.clotho_pumpkin.1"), T("guide.clotho_pumpkin.2"), T("guide.clotho_pumpkin.3"), "Clotho");
            g.needs.Add("pumpkin_crop:2", 1);
            EditGuides(d, T);
            var direct = new HashSet<string> { "astrologer_acid", "inquisitor_tent", "snake_blood", "actress_faith", "dlc_refugees_s_ev_d1_cookbook", "dlc_refugees_s_ev_d1_5_apples", "gypsy_fish", "clotho_pumpkin" };
            foreach (var pair in d) { pair.Value.id = pair.Key; pair.Value.directMaterials = direct.Contains(pair.Key); }
            return d;
        }
        static void EditGuides(Dictionary<string, Guide> d, System.Func<string, string> T)
        {
            var g = d["player_main"];
            g.next = T("guide.player_main.2");
            g.steps = new[] { T("guide.player_main.4"), T("guide.player_main.5"), T("guide.player_main.6") };
            g = d["player_portal"];
            g.steps = new[] { T("guide.player_portal.3"), T("guide.player_portal.4"), T("guide.player_portal.5") };
            g.notes = new[] { T("guide.player_portal.6"), T("guide.player_portal.7") };
            g = d["player_laser"];
            g.steps = new[] { T("guide.player_laser.2"), T("guide.player_portal.4") };
            g = d["dlc_souls_s1"];
            g.next = T("guide.dlc_souls_s1.2");
            g.steps = new[] { T("guide.dlc_souls_s1.5"), T("guide.dlc_souls_s1.6"), T("guide.dlc_souls_s1.7") };
            g.conditions = new[] { T("guide.dlc_souls_s1.8") };
            g = d["zombie_blueprints"];
            g.steps = new[] { T("guide.zombie_blueprints.4"), T("guide.zombie_blueprints.5"), T("guide.zombie_blueprints.6") };
            g.notes = new[] { T("guide.zombie_blueprints.7") };
            g = d["astrologer_acid"];
            g.steps = new[] { T("guide.astrologer_acid.5"), T("guide.astrologer_acid.6"), T("guide.astrologer_acid.7") };
            g.variants = new[] { T("guide.astrologer_acid.8") };
            g = d["astrologer_tools"];
            g.steps = new[] { T("guide.astrologer_tools.4"), T("guide.astrologer_tools.5"), T("guide.astrologer_tools.6"), T("guide.astrologer_tools.7") };
            g.conditions = new[] { T("guide.astrologer_tools.8") };
            g.notes = new[] { T("guide.astrologer_tools.9") };
            g = d["inquisitor_tent"];
            g.steps = new[] { T("guide.inquisitor_tent.5"), T("guide.inquisitor_tent.6"), T("guide.inquisitor_tent.7") };
            g.notes = new[] { T("guide.inquisitor_tent.8"), T("guide.inquisitor_tent.9") };
            g = d["snake_blood"];
            g.steps = new[] { T("guide.snake_blood.5"), T("guide.snake_blood.6"), T("guide.snake_blood.7") };
            g.conditions = new[] { T("guide.snake_blood.8"), T("guide.snake_blood.9") };
            g.variants = new[] { T("guide.snake_blood.10") };
            g = d["merchant_curse"];
            g.steps = new[] { T("guide.merchant_curse.5"), T("guide.merchant_curse.6"), T("guide.merchant_curse.7") };
            g.conditions = new[] { T("guide.merchant_curse.8") };
            g = d["actress_faith"];
            g.next = T("guide.actress_faith.2");
            g.steps = new[] { T("guide.actress_faith.5"), T("guide.actress_faith.6"), T("guide.actress_faith.7") };
            g.notes = new[] { T("guide.actress_faith.8") };
            g.variants = new[] { T("guide.actress_faith.9") };
            g = d["dlc_refugees_s_ev_d1_cookbook"];
            g.steps = new[] { T("guide.dlc_refugees_s_ev_d1_cookbook.5"), T("guide.dlc_refugees_s_ev_d1_cookbook.6"), T("guide.dlc_refugees_s_ev_d1_cookbook.7") };
            g.conditions = new[] { T("guide.dlc_refugees_s_ev_d1_cookbook.8") };
            g.notes = new[] { T("guide.dlc_refugees_s_ev_d1_cookbook.9") };
            g = d["dlc_refugees_s_ev_d1_5_apples"];
            g.steps = new[] { T("guide.dlc_refugees_s_ev_d1_5_apples.5"), T("guide.dlc_refugees_s_ev_d1_5_apples.6") };
            g.conditions = new[] { T("guide.dlc_refugees_s_ev_d1_5_apples.7") };
            g.notes = new[] { T("guide.dlc_refugees_s_ev_d1_5_apples.8") };
            d["s_ev_6_rose_vampire"].steps = new[] { T("guide.s_ev_6_rose_vampire.4") };
            d["s_ev_6_fs_vampire"].steps = new[] { T("guide.s_ev_6_fs_vampire.4") };
            d["s_ev_6_chain_vampire"].steps = new[] { T("guide.s_ev_6_chain_vampire.4") };
            d["s_ev_6_chain_vampire"].notes = new[] { T("guide.s_ev_6_chain_vampire.5") };
            g = d["s_ev_5_find_the_vampire"];
            g.steps = new[] { T("guide.s_ev_5_find_the_vampire.4"), T("guide.s_ev_5_find_the_vampire.5") };
            g = d["horadric_stampedmeat"];
            g.steps = new[] { T("guide.horadric_stampedmeat.5"), T("guide.horadric_stampedmeat.6"), T("guide.horadric_stampedmeat.7") };
            g.conditions = new[] { T("guide.horadric_stampedmeat.8") };
            g.variants = new[] { T("guide.horadric_stampedmeat.9") };
            g.notes = new[] { T("guide.horadric_stampedmeat.10") };
            g = d["gypsy_fish"];
            g.next = T("guide.gypsy_fish.2");
            g.deliver = T("guide.gypsy_fish.4");
            g.steps = new[] { T("guide.gypsy_fish.5"), T("guide.gypsy_fish.6") };
            g.conditions = new[] { T("guide.gypsy_fish.7") };
            g.variants = new[] { T("guide.gypsy_fish.8") };
            g = d["clotho_pumpkin"];
            g.next = T("guide.clotho_pumpkin.2");
            g.deliver = T("guide.clotho_pumpkin.4");
            g.steps = new[] { T("guide.clotho_pumpkin.5"), T("guide.clotho_pumpkin.6"), T("guide.clotho_pumpkin.7") };
            g.conditions = new[] { T("guide.clotho_pumpkin.8") };
            g.variants = new[] { T("guide.clotho_pumpkin.9") };
            g.notes = new[] { T("guide.clotho_pumpkin.10"), T("guide.clotho_pumpkin.11") };
        }
    }
}
