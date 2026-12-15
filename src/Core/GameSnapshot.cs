using System.Collections.Generic;
using Newtonsoft.Json;
using Stack = KeeperAssistantMod.Core.ItemAmount;
namespace KeeperAssistantMod.Core
{
    // UI consumers can read game data but cannot reach assistantUI or replace snapshot fields.
    // Elements are catalog/snapshot DTOs; mutations remain the reader's responsibility.
    public interface IGameSnapshotView
    {
        KeeperAssistantMod.Features.Recipes.ItemSaleSnapshot Sales { get; }
        string Language { get; }
        float? GraveyardQuality { get; }
        PortalParts? InstalledPortalParts { get; }
        bool HasDialogueTopic(string id);
        IEnumerable<string> UnlockedCrafts { get; }
        IEnumerable<string> Technologies { get; }
        IEnumerable<StationLocation> StationLocations { get; }
        int Day
        {
            get;
        }
        int Weekday
        {
            get;
        }
        string DayName
        {
            get;
        }
        string Phase
        {
            get;
        }
        IEnumerable<TaskInfo> Tasks
        {
            get;
        }
        IEnumerable<Store> Stores
        {
            get;
        }
        long StationBagCount(IEnumerable<string> zones, IEnumerable<string> acceptedItems);
        IEnumerable<Stack> Inventory
        {
            get;
        }
        SnapshotInventory InventoryIndex
        {
            get;
        }
    }

    public class GameSnapshot : IGameSnapshotView
    {
        KeeperAssistantMod.Features.Recipes.ItemSaleSnapshot IGameSnapshotView.Sales { get { return sales; } }
        public KeeperAssistantMod.Features.Recipes.ItemSaleSnapshot sales;
        string IGameSnapshotView.Language { get { return language; } }
        float? IGameSnapshotView.GraveyardQuality { get { return graveyardQuality; } }
        public float? graveyardQuality;
        PortalParts? IGameSnapshotView.InstalledPortalParts { get { return installedPortalParts; } }
        public PortalParts? installedPortalParts;
        [JsonIgnore] public HashSet<string> availableDialogueTopics;
        public bool HasDialogueTopic(string id)
        { return availableDialogueTopics != null && availableDialogueTopics.Contains(id); }
        IEnumerable<string> IGameSnapshotView.UnlockedCrafts { get { return unlockedCrafts; } }
        IEnumerable<string> IGameSnapshotView.Technologies { get { return technologies; } }
        IEnumerable<StationLocation> IGameSnapshotView.StationLocations { get { return stationLocations; } }
        public string language;
        int IGameSnapshotView.Day
        {
            get
            {
                return day;
            }
        }
        int IGameSnapshotView.Weekday
        {
            get
            {
                return weekday;
            }
        }
        string IGameSnapshotView.DayName
        {
            get
            {
                return dayName;
            }
        }
        string IGameSnapshotView.Phase
        {
            get
            {
                return phase;
            }
        }
        IEnumerable<TaskInfo> IGameSnapshotView.Tasks
        {
            get
            {
                return tasks;
            }
        }
        IEnumerable<Store> IGameSnapshotView.Stores
        {
            get
            {
                return stores;
            }
        }
        public long StationBagCount(IEnumerable<string> zones, IEnumerable<string> acceptedItems)
        {
            if (stationBagInventory == null) return 0;
            long total = 0;
            foreach (var zone in zones)
            {
                Dictionary<string, long> counts;
                if (!stationBagInventory.TryGetValue(zone, out counts)) continue;
                foreach (var item in acceptedItems)
                {
                    long count;
                    if (counts.TryGetValue(item, out count)) total += count;
                }
            }
            return total;
        }
        [JsonIgnore] public Dictionary<string, Dictionary<string, long>> stationBagInventory;
        IEnumerable<Stack> IGameSnapshotView.Inventory
        {
            get
            {
                return inventory;
            }
        }
        SnapshotInventory IGameSnapshotView.InventoryIndex
        {
            get
            {
                return inventoryIndex;
            }
        }
        [JsonIgnore] public SnapshotInventory inventoryIndex;
        public int schemaVersion = 3;
        public string runtimeRevision;
        public string updatedUtc, dayName, visitor, phase, zone;
        public bool gameStarted, paused, clockStopped;
        public int day, weekday;
        public float dayFraction, secondsToDayChange;
        public List<Stack> inventory = new List<Stack>();
        public List<string> technologies = new List<string>(), unlockedCrafts = new List<string>(), questIds = new List<string>();
        public List<TaskInfo> tasks = new List<TaskInfo>();
        public Dictionary<string, float> flags = new Dictionary<string, float>();
        public List<Store> stores = new List<Store>();
        public List<string> stations = new List<string>();
        public List<StationLocation> stationLocations = new List<StationLocation>();
        public string storageScope = "Наблюдаемые контейнеры известных зон";
        public int worldObjects;
        public KeeperPlanner.Result plan;
        public KeeperPlanner.Result goalsPlan, viewPlan;
        public string activeCraftContext, goalsPlanStatus, viewPlanStatus, saveKey;
        public int goalBuilds, viewBuilds;
        public KeeperPlanState.Session assistantUI;
        public DisplayInfo display;
        public List<ActionInfo> actions = new List<ActionInfo>();
        public List<string> guidesMissing = new List<string>();
    }
    [System.Flags]
    public enum PortalParts { None = 0, Emitter = 1, Barrel = 2, Both = Emitter | Barrel }

    public class TaskInfo
    {
        public string npc, id, state, text, targetCharacter;
    }
    public class DisplayInfo
    {
        public int width, height; public float scale; public bool autoScale, visible;
    }
    public class ActionInfo
    {
        public string task, title, gameText, owner, next, source; public string[] steps, conditions, notes, variants; public KeeperQuestProgress.Result progress; public ActionAssessment assessment;
    }
    public class ActionAssessment
    {
        public string taskId, evidence, readiness, reason, weekdayHint; public bool completed, materialsReady;
    }
    public class StationLocation
    {
        public string id, objId, zoneId;
        // Zones the station also reads through ObjectDefinition.additional_worldzone_inventories.
        public List<string> additionalZoneIds = new List<string>();
    }
    public class Store
    {
        public string id, objId, name, zone, zoneId; public float x, y, z; public List<Stack> items = new List<Stack>();
        // Physical source for one-level bags. Ordinary stock totals and the exported schema only contain loose stacks.
        [JsonIgnore] public Dictionary<string, long> bagContents;
        // A map label can be inferred even when the game exposes no shared inventory for this store.
        [JsonIgnore] public bool inferredZone;
    }
}
