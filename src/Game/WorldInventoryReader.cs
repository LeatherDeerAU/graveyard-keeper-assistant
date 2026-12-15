using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Persistence;
using System.Reflection;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;
using Stack = KeeperAssistantMod.Core.ItemAmount;

namespace KeeperAssistantMod.Game
{
    public sealed class WorldInventoryReader
    {
        readonly FieldInfo worldObjectsField = typeof(WorldMap).GetField("_objs", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        // world, indexed, empty, unknown zone, unopened, duplicate, missing, inferred, no station zone
        internal readonly int[] Counts = new int[9];
        HashSet<string> stationIds;
        int stationGeneration;
        // Only these village interiors require discovery. A missing zone alone also occurs
        // on the player's own storage and is not a reason to hide it.
        internal static string VillagePlace(WorldGameObject obj)
        {
            if (obj.obj_id != "obj_church_bookcase" && (obj.obj_id != "chest" || string.IsNullOrEmpty(obj.custom_tag)))
                return null;
            return NpcLocations.StoragePlaceKey(obj.gameObject.scene.name, obj.obj_id, obj.custom_tag, obj.pos);
        }

        public void Read(GameSnapshot s, List<Recipe> recipes, int generation, AssistantSession session)
        {
            System.Array.Clear(Counts, 0, Counts.Length);
            if (stationIds == null || stationGeneration != generation)
            {
                stationIds = new HashSet<string>(recipes.SelectMany(r => r.stations));
                stationGeneration = generation;
            }
            var game = MainGame.me;
            var objects = worldObjectsField == null ? game.GetListOfWorldObjects() : worldObjectsField.GetValue(null) as List<WorldGameObject>;
            if (objects == null)
                return;
            Counts[0] = 1;
            s.worldObjects = objects.Count;
            var seen = new HashSet<long>();
            var knownZones = new HashSet<string>(game.save.known_world_zones ?? new List<string>());
            var stations = new HashSet<string>();
            var locations = new HashSet<string>();
            var unlocked = new HashSet<string>(s.unlockedCrafts);
            foreach (var wgo in objects)
            {
                if (wgo == null || wgo.is_removed || wgo.is_dead || wgo.is_player || wgo.obj_def == null)
                    continue;
                if (wgo.custom_tag == "marble_stand" && wgo.data != null && !wgo.IsDisabled())
                {
                    var parts = PortalParts.None;
                    if (wgo.data.GetParam("emitter_on", 0f) > 0f) parts |= PortalParts.Emitter;
                    if (wgo.data.GetParam("barrel_on", 0f) > 0f) parts |= PortalParts.Barrel;
                    s.installedPortalParts = parts;
                }
                string zone = wgo.GetMyWorldZoneId();
                if (!string.IsNullOrEmpty(zone) && game.save.known_world_zones != null && !knownZones.Contains(zone))
                {
                    if (wgo.obj_def.open_in_multiinventory) Counts[3]++;
                    continue;
                }
                if (stations.Add(wgo.obj_id))
                    s.stations.Add(wgo.obj_id);
                if (stationIds.Contains(wgo.obj_id) && locations.Add(wgo.obj_id + "\n" + zone))
                    s.stationLocations.Add(new StationLocation
                    {
                        id = wgo.unique_id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        objId = wgo.obj_id,
                        zoneId = zone,
                        additionalZoneIds = wgo.obj_def.additional_worldzone_inventories == null
                            ? new List<string>()
                            : new List<string>(wgo.obj_def.additional_worldzone_inventories)
                    });
                // Vanilla shareable inventories only: excludes vendors, bodies, quest NPC bags.
                if (!wgo.obj_def.open_in_multiinventory) continue;
                string storageId = wgo.unique_id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string villagePlace = VillagePlace(wgo);
                // Filter before reading stacks or nested bags. All consumers share this snapshot.
                if (villagePlace != null && !session.HasOpenedStorage(storageId)) { Counts[4]++; continue; }
                if (wgo.data == null || wgo.data.inventory == null) { Counts[6]++; continue; }
                if (!seen.Add(wgo.unique_id)) { Counts[5]++; continue; }
                string stationZone = zone;
                var pos = wgo.pos3;
                if (string.IsNullOrEmpty(zone) && wgo.cur_gd_point != null && wgo.cur_gd_point.Contains("church"))
                    zone = "church_basement";
                var store = new Store { id = storageId, objId = wgo.obj_id, name = ItemLabels.StorageName(wgo.obj_id), zone = ItemLabels.ZoneName(zone), x = pos.x, y = pos.y, z = pos.z };
                store.items.Capacity = wgo.data.inventory.Count;
                bool possibleBags = false;
                foreach (var item in wgo.data.inventory)
                {
                    if (item != null && item.value > 0 && !string.IsNullOrEmpty(item.id))
                        store.items.Add(new Stack { id = item.id, name = ItemLabels.ItemName(item), count = item.value });
                    possibleBags |= item != null && item.inventory != null && item.inventory.Count > 0;
                }
                if (possibleBags)
                    CarriedInventoryReader.ReadStoreBags(s, store, stationZone, wgo.data.inventory);
                store.inferredZone = stationZone != zone;
                store.zoneId = zone;
                if (string.IsNullOrEmpty(zone) && villagePlace != null)
                {
                    store.zone = Localization.ModText.Get(villagePlace, ItemLabels.Language);
                    store.inferredZone = true;
                }
                Counts[1]++;
                if (store.items.Count == 0) Counts[2]++;
                if (store.inferredZone) Counts[7]++;
                if (string.IsNullOrEmpty(stationZone)) Counts[8]++;
                s.stores.Add(store);
            }
            foreach (var r in recipes)
            {
                bool present = r.stations.Count == 0;
                foreach (var id in r.stations)
                    if (id == "inventory" || stations.Contains(id))
                    {
                        present = true;
                        break;
                    }
                r.stationPresent = present;
                string craftId = r.building ? r.id.Substring(6) : r.id;
                r.unlocked = r.catalogEnabled && (!r.needsUnlock || unlocked.Contains(craftId));
            }
        }
    }
}
