using System.Collections.Generic;
using Newtonsoft.Json;

namespace KeeperAssistantMod.Core
{
    public class ItemAmount
    {
        public string id, name, icon, quantityRule; public int count; public bool uncertain; public List<string> acceptedItems;
    }
    public sealed class BlueprintDefinition
    {
        public string id, output, type, name, icon;
        public bool enabled;
        public List<ItemAmount> needs;
        public List<string> builders;
    }
    public class RecipeDefinition
    {
        public string id, name, condition, technology, technologyId, builtObjectId;
        public bool needsUnlock, unlocked, hidden, automatic, stationPresent, uncertain, building;
        // The item quantities are fixed, but the workstation also consumes its own resource.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool stationCostOnly;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string stationResourceName;
        public bool catalogEnabled = true;
        public List<ItemAmount> needs = new List<ItemAmount>(), output = new List<ItemAmount>();
        public List<string> stations = new List<string>();
        public List<string> buildZones = new List<string>();
    }
}
