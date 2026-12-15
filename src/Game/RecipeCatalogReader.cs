using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Reflection;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;
using Stack = KeeperAssistantMod.Core.ItemAmount;

namespace KeeperAssistantMod.Game
{
    public sealed class RecipeCatalogReader
    {
        readonly Action<string> log;
        readonly List<Recipe> recipes = new List<Recipe>();
        static readonly FieldInfo nextObjectId = typeof(ChancedStringValue).GetField("_id", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo randomNextObject = typeof(ChancedStringValue).GetField("_chanced", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        bool catalogBuilt;
        GameSave catalogSave;
        string catalogPerks, catalogLocale;
        public readonly KeeperAssistantMod.Features.Recipes.RecipeIndex Index = new KeeperAssistantMod.Features.Recipes.RecipeIndex();
        public List<Recipe> Recipes
        {
            get
            {
                return recipes;
            }
        }
        public bool Ready
        {
            get
            {
                return catalogBuilt;
            }
        }
        public int Generation
        {
            get; private set;
        }
        public List<BlueprintDefinition> Blueprints
        {
            get; private set;
        }
        public RecipeCatalogReader(Action<string> log)
        {
            this.log = log;
        }
        public bool Refresh(GameSnapshot s)
        {
            if (!s.gameStarted || MainGame.me == null || MainGame.me.save == null || MainGame.me.player == null)
                return false;
            var save = MainGame.me.save;
            string perks = string.Join("|", s.technologies.Concat(s.flags.Where(p => p.Key.StartsWith("p_")).OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value)).ToArray());
            string locale = s.language + "|" + GJL.L("npc_bishop") + "|" + GJL.L("nails");
            if (catalogSave == save && catalogPerks == perks && catalogLocale == locale && catalogBuilt)
                return false;
            if (catalogSave != save || catalogPerks != perks || catalogLocale != locale)
            {
                catalogSave = save;
                catalogPerks = perks;
                catalogLocale = locale;
                catalogBuilt = false;
                recipes.Clear();
            }
            if (!catalogBuilt && GameBalance.me != null)
            {
                ItemLabels.InvalidateCatalog();
                BuildCatalog();
                return true;
            }
            return false;
        }
        void BuildCatalog()
        {
            var objects = new Dictionary<string, ObjectDefinition>();
            foreach (var obj in GameBalance.me.objs_data)
                if (obj != null && obj.id != null && !objects.ContainsKey(obj.id)) objects.Add(obj.id, obj);
            var crafts = new Dictionary<string, CraftDefinition>();
            foreach (var craft in GameBalance.me.craft_data)
                if (craft != null && craft.id != null && !crafts.ContainsKey(craft.id)) crafts.Add(craft.id, craft);
            var technologies = new Dictionary<string, TechDefinition>();
            foreach (var technology in GameBalance.me.techs_data)
            {
                if (technology == null || technology.crafts == null) continue;
                foreach (string id in technology.crafts)
                    if (id != null && !technologies.ContainsKey(id)) technologies.Add(id, technology);
            }
            var next = new List<Recipe>();
            foreach (var c in GameBalance.me.craft_data)
            {
                if (c == null) continue;
                var outputs = c.output;
                if (c.craft_in != null && c.craft_in.Any(KeeperRecipes.IsGardenBed) &&
                    !string.IsNullOrEmpty(c.craft_after_finish))
                {
                    // Planting pays XP. Its harvest belongs to the ripe object reached by the growth craft.
                    CraftDefinition growth;
                    ObjectDefinition ripe = null;
                    if (crafts.TryGetValue(c.craft_after_finish, out growth) && growth.change_wgo != null)
                        objects.TryGetValue(growth.change_wgo, out ripe);
                    string crop = ripe == null ? null : WorldObjectRegistry.CropForBed(ripe.id);
                    var seed = c.needs == null ? null : c.needs.FirstOrDefault(i => i != null &&
                        KeeperRecipes.Family(i.id).EndsWith("_seed", StringComparison.Ordinal));
                    if (crop != null && seed != null && ripe.drop_items != null)
                    {
                        var harvest = ripe.drop_items.FirstOrDefault(i => i != null &&
                            KeeperRecipes.IsBaseHarvest(crop, seed.id, i.id, Raw(i.self_chance),
                                i.self_chance == null ? 1f : i.self_chance.default_value));
                        if (harvest != null) outputs = new List<Item> { harvest };
                    }
                }
                if (outputs == null || outputs.Count == 0) continue;
                var r = new Recipe { id = c.id, needsUnlock = c.needs_unlock, hidden = c.hidden, automatic = c.is_auto };
                r.output = outputs.Where(i => i != null && i.id != "r" && i.id != "g" && i.id != "b").Select(CatalogPart).ToList();
                if (r.output.Count == 0)
                    continue;
                r.name = string.Join(", ", r.output.Select(p => p.name).ToArray());
                if (c.needs != null)
                    r.needs = c.needs.Where(i => i != null).Select(CatalogPart).ToList();
                if (c.craft_in != null)
                    r.stations = new List<string>(c.craft_in);
                r.condition = c.condition == null ? "" : c.condition.GetRawExpressionString();
                bool variableItems = r.needs.Any(p => p.uncertain || p.count < 1) ||
                    (c.out_items_expressions != null && c.out_items_expressions.Count > 0);
                bool usesStationResource = c.needs_from_wgo != null && c.needs_from_wgo.Count > 0;
                r.uncertain = variableItems || usesStationResource;
                r.stationCostOnly = usesStationResource && !variableItems;
                if (r.stationCostOnly)
                    r.stationResourceName = string.Join(", ", c.needs_from_wgo.Where(i => i != null)
                        .Select(StationResourceName).Where(name => !string.IsNullOrEmpty(name)).Distinct().ToArray());
                TechDefinition tech = null;
                if (c.id != null) technologies.TryGetValue(c.id, out tech);
                r.technology = tech == null ? null : ItemLabels.Clean(GJL.L(tech.id));
                r.technologyId = tech == null ? null : tech.id;
                next.Add(r);
            }
            AddBuildingRecipes(next, objects, technologies);
            // Inventory conversions are item actions rather than station crafts.
            foreach (string containerId in new[] { "pail_water", "bottle_booz_xxx", "seed_oil" })
            {
                var container = new Item(containerId);
                if (container.definition == null || container.definition.drop_on_use == null) continue;
                var outputs = container.definition.drop_on_use.Where(p => p != null && p.value > 0).Select(CatalogPart).ToList();
                if (outputs.Count == 0) continue;
                var use = new Recipe { id = "use:" + containerId, name = ItemLabels.ItemName(container), output = outputs,
                    unlocked = true, stationPresent = true };
                use.needs.Add(new Stack { id = containerId, name = use.name, count = 1 });
                use.stations.Add("inventory");
                next.Add(use);
            }
            // Generated manual alchemy entries omit multiquality_items. The corresponding
            // balance recipe supplies the accepted IDs for the same generic ingredient.
            var qualityInputs = next.SelectMany(r => r.needs).Where(p => p.acceptedItems != null && p.acceptedItems.Count > 0)
                .GroupBy(p => p.id).ToDictionary(g => g.Key, g => g.First());
            foreach (var r in next.Where(r => r.id.StartsWith("alch:", StringComparison.Ordinal)))
                foreach (var need in r.needs.Where(p => p.acceptedItems == null))
                {
                    Stack generic;
                    if (qualityInputs.TryGetValue(need.id, out generic))
                    {
                        need.acceptedItems = new List<string>(generic.acceptedItems);
                        need.name = generic.name;
                        if (string.IsNullOrEmpty(need.icon))
                            need.icon = generic.icon;
                    }
                }
            recipes.Clear();
            recipes.AddRange(next);
            Generation++;
            catalogBuilt = true;
            log("Recipe catalog: " + next.Count + " entries.");
        }
        static string StationResourceName(Item item)
        {
            if (item.id == "fire")
                return Localization.ModText.Get("goals.fuel", ItemLabels.Language);
            string name = ItemLabels.ItemName(item);
            return name == item.id ? null : name;
        }
        Stack CatalogPart(Item item)
        {
            int count = item.value;
            bool uncertain = false;
            if (item.min_value != null && !string.IsNullOrEmpty(item.min_value.GetRawExpressionString()))
            {
                float min = 0, max = 0;
                bool minKnown = CountExpression(item.min_value, out min);
                bool hasMax = item.max_value != null && !string.IsNullOrEmpty(item.max_value.GetRawExpressionString());
                bool maxKnown = !hasMax || CountExpression(item.max_value, out max);
                if (!hasMax)
                    max = min;
                if (minKnown && maxKnown && min > 0 && min == max)
                    count = (int)min;
                else if (!minKnown || !maxKnown || min != max)
                    uncertain = true;
            }
            float chance;
            if (item.self_chance != null && (!Constant(item.self_chance, out chance) || (chance > 0 && chance < 1)))
                uncertain = true;
            if (item.common_chance != null && (!Constant(item.common_chance, out chance) || (chance > 0 && chance < 1)))
                uncertain = true;
            string icon = "";
            try
            {
                icon = item.GetIcon();
            }
            catch { }
            string rule = uncertain ? "min=" + Raw(item.min_value) + "; max=" + Raw(item.max_value) + "; self=" + Raw(item.self_chance) + "; common=" + Raw(item.common_chance) : null;
            return new Stack { id = item.id, name = ItemLabels.ItemName(item), icon = icon, count = count, uncertain = uncertain, quantityRule = rule, acceptedItems = item.multiquality_items == null || item.multiquality_items.Count == 0 ? null : new List<string>(item.multiquality_items) };
        }
        static string Raw(SmartExpression expression)
        {
            return expression == null ? "" : expression.GetRawExpressionString();
        }
        static bool Constant(SmartExpression expression, out float value)
        {
            value = 0;
            if (expression == null)
                return true;
            var raw = expression.GetRawExpressionString();
            if (string.IsNullOrEmpty(raw))
            {
                value = expression.default_value;
                return true;
            }
            return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
        static bool CountExpression(SmartExpression expression, out float value)
        {
            if (Constant(expression, out value))
                return true;
            // Observed read-only quantity rules: blacksmith and scientist perks. Never execute game expressions.
            var match = Regex.Match(expression.GetRawExpressionString(), "^([0-9]+(?:\\.[0-9]+)?)\\+Ppar\\(\"(p_[a-zA-Z0-9_]+)\"\\)(?:\\*([0-9]+(?:\\.[0-9]+)?))?$");
            if (!match.Success || MainGame.me == null || MainGame.me.player == null)
                return false;
            float factor = match.Groups[3].Success ? float.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : 1;
            value = float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + MainGame.me.player.data.GetParams().Get(match.Groups[2].Value, 0f) * factor;
            return true;
        }
        void AddBuildingRecipes(List<Recipe> next, Dictionary<string, ObjectDefinition> objects,
            Dictionary<string, TechDefinition> technologies)
        {
            var stationIds = new HashSet<string>(next.SelectMany(r => r.stations));
            Blueprints = GameBalance.me.craft_obj_data.Where(c => c != null).Select(c => new BlueprintDefinition
            {
                id = c.id,
                output = c.out_obj,
                type = c.build_type.ToString(),
                enabled = c.enabled,
                name = c.custom_name,
                icon = c.icon,
                needs = c.needs == null ? new List<Stack>() : c.needs.Where(i => i != null).Select(CatalogPart).ToList(),
                builders = c.builder_ids == null ? null : new List<string>(c.builder_ids)
            }).ToList();
            foreach (var c in GameBalance.me.craft_obj_data)
            {
                if (c == null || string.IsNullOrEmpty(c.out_obj) || c.build_type != ObjectCraftDefinition.BuildType.Put)
                    continue;
                if (c.builder_ids != null && c.builder_ids.Any(id => id.IndexOf("test", StringComparison.OrdinalIgnoreCase) >= 0))
                    continue;
                ObjectDefinition definition;
                objects.TryGetValue(c.out_obj, out definition);
                var r = new Recipe { id = "build:" + c.id, name = ItemLabels.Clean(GJL.L(string.IsNullOrEmpty(c.custom_name) ? c.out_obj : c.custom_name)), needsUnlock = c.needs_unlock, building = true, catalogEnabled = c.enabled };
                r.builtObjectId = CompletedStation(c.out_obj, stationIds, objects);
                r.output.Add(new Stack { id = "build:" + c.out_obj, name = r.name, count = 1, icon = string.IsNullOrEmpty(c.icon) ? (definition == null ? "" : definition.custom_icon) : c.icon });
                if (c.needs != null)
                    r.needs = c.needs.Where(i => i != null).Select(CatalogPart).ToList();
                r.stations = c.builder_ids == null ? new List<string>() : new List<string>(c.builder_ids);
                r.buildZones = r.stations.Where(objects.ContainsKey).Select(id => objects[id].zone_id)
                    .Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
                r.condition = c.condition == null ? "" : c.condition.GetRawExpressionString();
                r.uncertain = r.needs.Any(p => p.uncertain || p.count < 1);
                TechDefinition tech = null;
                if (c.id != null) technologies.TryGetValue(c.id, out tech);
                r.technology = tech == null ? null : ItemLabels.Clean(GJL.L(tech.id));
                r.technologyId = tech == null ? null : tech.id;
                next.Add(r);
            }
        }

        static string CompletedStation(string id, HashSet<string> stations, Dictionary<string, ObjectDefinition> objects)
        {
            // Construction sites become a finished object after the work is done.
            // Read only deterministic links; evaluating ChancedStringValue could roll RNG.
            var visited = new HashSet<string>();
            while (!string.IsNullOrEmpty(id) && visited.Add(id))
            {
                if (stations.Contains(id)) return id;
                ObjectDefinition definition;
                if (nextObjectId == null || randomNextObject == null || !objects.TryGetValue(id, out definition)
                    || definition.after_hp_0 == null || (bool)randomNextObject.GetValue(definition.after_hp_0)) return null;
                id = nextObjectId.GetValue(definition.after_hp_0) as string;
            }
            return null;
        }

    }
}
