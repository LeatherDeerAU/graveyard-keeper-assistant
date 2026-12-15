using System.Collections.Generic;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Recipes
{
    // Authored acquisition knowledge, shared by search, item pages and quest help.
    // Recipe ingredients, station names and unlock state still come from the game.
    public static class ItemKnowledge
    {
        static readonly Dictionary<string, string> descriptions = new Dictionary<string, string>
        {
            { "stamp", "item.stamp" }, { "flesh", "item.flesh" },
            { "packet_meat", "item.packet_meat" },
            { "cup_beer", "item.cup_beer" }, { "cup_beer:1", "item.cup_beer" }, { "sand_river", "item.sand_river" },
            { "honey", "item.honey" }, { "crop_waste", "item.crop_waste" }, { "peat", "item.peat" },
            { "nails_bloody", "item.nails_bloody" }, { "faith", "item.faith" }, { "acid", "item.acid" },
            { "fruit:apple_red_crop", "item.fruit:apple_red_crop" }, { "hop_crop", "item.hop_crop" }, { "pail_water", "item.pail_water" }
        };
        public static IEnumerable<string> Items { get { return descriptions.Keys; } }
        public static string Description(string item, string language)
        {
            string key;
            return descriptions.TryGetValue(item, out key) ? ModText.Get(key, language) : null;
        }
    }
}
