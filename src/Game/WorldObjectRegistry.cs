using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using KeeperAssistantMod.Localization;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // Game discovery, classification and localized names; no screen layout or session state.
    public sealed class WorldObjectRegistry
    {
        public sealed class Entry
        {
            public WorldGameObject obj;
            public string id, objectId, name;
            public string cropItem;
            public bool storage, well, builder, gardenBed, hideOverview;
            public SpriteRenderer[] ReadRenderers()
            {
                var renderers = obj.GetComponentsInChildren<SpriteRenderer>(false)
                    .Where(renderer => WorldSpriteOutline.Usable(renderer) && renderer.GetComponentInParent<WorldGameObject>() == obj).ToArray();
                // The soil belongs to the bed and remains a hover target before shoots appear.
                if (gardenBed) return renderers;
                // Vanilla separates the body from ground decorations (e.g. well_well_ground).
                var body = renderers.Where(renderer => !RoundAndSortComponent.DoesSpriteBelongToGround(renderer)).ToArray();
                return body.Length == 0 ? renderers : body;
            }
        }
        readonly RecipeCatalogReader catalog;
        readonly List<Entry> objects = new List<Entry>();
        readonly ReadOnlyCollection<Entry> view;
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        readonly HashSet<string> stationIds = new HashSet<string>();
        readonly List<WorldGameObject> sceneObjects = new List<WorldGameObject>();
        readonly HashSet<WorldGameObject> seen = new HashSet<WorldGameObject>();
        static readonly System.Reflection.FieldInfo WorldObjects = AccessTools.Field(typeof(WorldMap), "_objs");
        static readonly System.Reflection.FieldInfo ObjectComponents = AccessTools.Field(typeof(WorldGameObject), "_components_manager");
        static readonly Dictionary<string, string> CropItems = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "garden_wheat", "wheat_crop" },
            { "garden_cabbage", "cabbage_crop" },
            { "garden_carrot", "carrot_crop" },
            { "garden_cannabis", "hamp_crop:1" },
            { "garden_beet", "beet_crop" },
            { "garden_grapes", "fruit:grapes_crop:1" },
            { "garden_lentils", "lentils_crop:1" },
            { "garden_pumpkin", "pumpkin_crop:1" },
            { "garden_onion", "onion_crop:1" },
            { "garden_hop", "hop_crop:1" }
        };
        internal static string CropForBed(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id.EndsWith("_ready", StringComparison.Ordinal)) id = id.Substring(0, id.Length - "_ready".Length);
            string crop;
            return CropItems.TryGetValue(id, out crop) ? crop : null;
        }
        string sceneZone, language;
        int generation = -1;
        float nextScan;
        public IList<Entry> Objects { get { return view; } }
        public bool ZoneChanged { get; private set; }

        readonly Func<string, bool> opened;
        public WorldObjectRegistry(RecipeCatalogReader catalog, Func<string, bool> opened)
        {
            this.catalog = catalog;
            this.opened = opened;
            view = objects.AsReadOnly();
        }
        // Called only for a ready world. A scan is still limited to once a second,
        // except when location, catalog or language changed.
        public bool Tick()
        {
            string zone = MainGame.me.player == null ? "" : MainGame.me.player.cur_zone ?? "";
            ZoneChanged = sceneZone != zone;
            string currentLanguage = ItemLabels.Language;
            if (!ZoneChanged && Time.realtimeSinceStartup < nextScan && generation == catalog.Generation && language == currentLanguage)
                return false;
            if (generation != catalog.Generation)
            {
                stationIds.Clear();
                foreach (var recipe in catalog.Recipes)
                    if (!recipe.building)
                        foreach (var id in recipe.stations) stationIds.Add(id);
                generation = catalog.Generation;
            }
            if (language != currentLanguage) { names.Clear(); language = currentLanguage; }
            objects.Clear();
            var tracked = WorldObjects == null ? null : WorldObjects.GetValue(null) as List<WorldGameObject>;
            if (ZoneChanged)
            {
                sceneZone = zone;
                sceneObjects.Clear();
                seen.Clear();
                if (tracked != null) foreach (var obj in tracked) if (obj != null) seen.Add(obj);
                foreach (var obj in MainGame.me.GetListOfWorldObjects())
                    if (obj != null && seen.Add(obj)) sceneObjects.Add(obj);
            }
            IEnumerable<WorldGameObject> all = tracked == null ? sceneObjects : tracked.Concat(sceneObjects);
            seen.Clear();
            foreach (var obj in all)
            {
                if (obj == null || obj.is_removed || obj.is_dead || obj.is_player || obj.obj_def == null || !obj.gameObject.activeInHierarchy) continue;
                if (string.IsNullOrEmpty(obj.obj_id) || !seen.Add(obj)) continue;
                if (obj.obj_def.type == ObjectDefinition.ObjType.NPC || obj.obj_def.type == ObjectDefinition.ObjType.Mob) continue;
                bool storage = obj.obj_def.open_in_multiinventory;
                bool well = IsWell(obj.obj_id);
                bool builder = obj.obj_def.interaction_type == ObjectDefinition.InteractionType.Builder;
                bool workstation = obj.obj_def.interaction_type == ObjectDefinition.InteractionType.Craft
                    || obj.obj_def.has_craft || stationIds.Contains(obj.obj_id);
                string id = obj.obj_id;
                bool ready = id.EndsWith("_ready", StringComparison.Ordinal);
                string crop = CropForBed(id);
                bool bed = crop != null || KeeperRecipes.IsGardenBed(id);
                if (!storage && !well && !builder && !workstation && !bed) continue;
                var uniqueId = obj.unique_id.ToString(CultureInfo.InvariantCulture);
                if (storage && WorldInventoryReader.VillagePlace(obj) != null && !opened(uniqueId)) continue;
                string name;
                if (crop != null) name = CropName(obj, crop, ready);
                else if (!names.TryGetValue(id, out name))
                {
                    name = ItemLabels.Clean(GJL.L(id));
                    if ((string.IsNullOrEmpty(name) || name == id) && (id == "bush" || id.StartsWith("bush_", StringComparison.Ordinal)))
                        name = ModText.Get("world.bush", language);
                    names[id] = name;
                }
                if (bed && (string.IsNullOrEmpty(name) || name == id)) name = ModText.Get("world.gardenBed", language);
                if (well && (string.IsNullOrEmpty(name) || name == obj.obj_id)) name = ModText.Get("world.well", language);
                if (builder) name = ModText.Get("world.builddesk", language) + " · " + name;
                objects.Add(new Entry { obj = obj, id = uniqueId, objectId = id,
                    name = name, cropItem = crop, storage = storage, well = well, builder = builder, gardenBed = bed,
                    hideOverview = bed || obj.obj_id == "tree_micro" || obj.obj_id.StartsWith("tree_micro_", StringComparison.Ordinal)
                        || obj.obj_id == "v_obj_compost_heap" || obj.obj_id.StartsWith("v_obj_compost_heap_", StringComparison.Ordinal)
                        || obj.obj_id == "compost_heap" || obj.obj_id.StartsWith("compost_heap_", StringComparison.Ordinal)
                        || !storage && !builder && (obj.obj_id.StartsWith("garden_", StringComparison.Ordinal) || obj.obj_id.StartsWith("tree_", StringComparison.Ordinal)) });
            }
            nextScan = Time.realtimeSinceStartup + 1f;
            return true;
        }
        string CropName(WorldGameObject obj, string crop, bool ready)
        {
            string name;
            if (!names.TryGetValue(crop, out name))
            {
                name = ItemLabels.ItemName(new Item(crop));
                if (!string.IsNullOrEmpty(name) && name != crop) names[crop] = name;
                else name = ModText.Get("world.gardenBed", language);
            }
            if (ready) return name + " · " + ModText.Get("world.cropReady", language);
            // Read the existing manager so inspecting a bed does not initialize gameplay components.
            var components = obj.obj_def.has_craft && ObjectComponents != null
                ? ObjectComponents.GetValue(obj) as ComponentsManager : null;
            var craft = components == null ? null : components.craft;
            var active = craft != null && craft.is_crafting ? craft.current_craft : null;
            // The automatic craft mirrors normalized progress to "growing" and replaces the bed on completion.
            float progress = active != null && active.is_auto && active.game_res_to_mirror_name == "growing"
                && active.game_res_to_mirror_max > 0f && active.change_wgo == obj.obj_id + "_ready" && obj.data != null
                ? obj.progress : float.NaN;
            string status = progress >= 0f && progress <= 1f
                ? Math.Min(99, (int)(progress * 100f)).ToString(CultureInfo.InvariantCulture) + "%"
                : ModText.Get("world.cropGrowing", language);
            return name + " · " + status;
        }
        static bool IsWell(string id)
        {
            return id == "well" || id.StartsWith("well_", StringComparison.Ordinal)
                || id.EndsWith("_well", StringComparison.Ordinal) || id.IndexOf("_well_", StringComparison.Ordinal) >= 0;
        }
        public void Clear()
        {
            objects.Clear(); sceneObjects.Clear(); seen.Clear(); names.Clear(); stationIds.Clear();
            sceneZone = language = null;
            generation = -1;
            nextScan = 0;
            ZoneChanged = false;
        }
    }
}
