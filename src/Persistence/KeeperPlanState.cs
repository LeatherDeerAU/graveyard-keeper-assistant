using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Features.Recipes;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// User intentions only. No game objects or Unity references cross this boundary.
public static class KeeperPlanState
{
    public const int Version = 1, MaxGoals = 12, MaxQuantity = 9999;
    public sealed class Settings
    {
        public KeeperAssistantMod.Features.Goals.GoalHudSettings goalHud = new KeeperAssistantMod.Features.Goals.GoalHudSettings();
        public int schemaVersion = Version, recipePane = 1, activeTab;
        public bool worldStock = true, visible = true;
        public bool reopenHintShown;
        public float x = 24, y = 90;
        public float notebookWidth = KeeperDisplay.PanelWidth, notebookHeight = KeeperDisplay.PanelHeight;
        public bool launcherPlaced;
        public float launcherXRatio, launcherYRatio;
        public bool autoScale = true; // Legacy auto mode / pending first-launch preset, never shown as a control.
        public int scalePercent = 100, viewportWidth, viewportHeight;
        public float panelScale = 1;
    }
    public sealed class Marker
    {
        public string item;
        public string id, objId, name, zone; public float x, y, z;
        public static Marker ToggleStation(Marker current, KeeperAssistantMod.Core.StationLocation station)
        {
            if (station == null || string.IsNullOrEmpty(station.id) || string.IsNullOrEmpty(station.objId)) return current;
            if (current != null && current.id == station.id && current.objId == station.objId) return null;
            return new Marker { id = station.id, objId = station.objId, zone = station.zoneId };
        }
    }
    public sealed class Issue
    {
        public string id, raw, reason;
    }
    public sealed class Document
    {
        public int schemaVersion = Version, dungeonSeed;
        public Dictionary<string, int> craftCounts = new Dictionary<string, int>();
        public string saveAddressHash, slotLabel, focusedTask;
        public long revision;
        public List<KeeperAssistantMod.Features.Goals.ResourceGoal> resourceGoals = new List<KeeperAssistantMod.Features.Goals.ResourceGoal>();
        public string activeResourceGoal;
        public List<KeeperPlanner.Goal> goals = new List<KeeperPlanner.Goal>();
        public List<string> favorites = new List<string>(), expanded = new List<string>();
        public List<Issue> migrationIssues = new List<Issue>();
        public Marker markedContainer, markedRecipeStation;
        public StorageMetaStore storageMeta = new StorageMetaStore();
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        internal List<ErrandKit> errandKits;

        // Preserve fields written by other builds when editing the same world's plan.
        [JsonExtensionData]
        IDictionary<string, JToken> ExtraFields { get; set; }
    }
    public sealed class StorageMeta
    {
        public string customName;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool opened;
        public List<string> itemLabels = new List<string>();
    }
    public sealed class StorageMetaStore
    {
        public int version = 2;
        public Dictionary<string, StorageMeta> byUniqueId = new Dictionary<string, StorageMeta>();
    }
    // Former planner preview, retained only for decoding and preserving old handoffs.
    public sealed class View
    {
        public string item, quantityText = "10", recipe, originTaskId, originGoalId;
        public int? committedQuantity = 10;
        public bool isComponent;
        public Dictionary<string, string> componentRecipes = new Dictionary<string, string>();
    }
    public sealed class ListView
    {
        public string query = ""; public float x, y; public int limit;
    }
    public sealed class StockRecipeReturn
    {
        public ListView stock, craft;
        public string exact, expanded, returnTask;
        public List<string> accepted;
        public int returnTab;
        public KeeperRecipes.Browser browser;
        public bool methodsOpen, returnGoal;
        public GoalStockOrigin goalStock;
    }
    public sealed class GoalStockOrigin
    {
        public string goalId, item, recipeItem, recipe;
        public bool budget;
        public string[] accepted;
    }
    public sealed class Session
    {
        public int schemaVersion = Version, craftMode;
        public string activeSaveKey, exactStockFilter, returnTaskId, notice;
        public List<string> stockAcceptedItems;
        public long loadedDocumentRevision;
        public Document saveDocument;
        public Settings settings = new Settings();
        public View recipeView = new View();
        public KeeperRecipes.Browser browser = new KeeperRecipes.Browser();
        public ListView tasks = new ListView { limit = 16 }, craft = new ListView { limit = 16 }, stock = new ListView { limit = 60 }, now = new ListView();
        public bool onlyFavorites, completedTasks, npcCompletedTasks, documentDirty, settingsDirty;
        public string questCharacter;
        public ListView npcTasks = new ListView { limit = 16 };
        public bool worldLabels;
        public bool goalsExpanded;
        public ListView goalStep = new ListView(), goalCard = new ListView(), goalParent = new ListView();
        public string goalPageId, goalOverviewId, goalStepItem;
        public bool goalParentOpen;
        public string expandedTask, taskHistory, taskSpoilers, expandedStock;
        public int stockReturnTab = -1;
        public GoalStockOrigin goalStock;
        public bool returnGoal;
        public bool recipeMethodsOpen;
        public List<StockRecipeReturn> stockRecipeReturns = new List<StockRecipeReturn>();
        public bool questNeedsOpen, preferFences; // preferFences is read only for old handoff migration.
        public Dictionary<string, string> questMethods = new Dictionary<string, string>();
        public ListView taskCard = new ListView();
        public float graphX, graphY;
        // Preserved in memory until a valid save identity permits a recovery write.
        public string legacyPayload;
        public List<Document> pendingDocuments = new List<Document>();
        public Document unboundDocument;
        public bool documentBlocked, settingsBlocked;
    }
    public static bool Quantity(string text, out int quantity)
    {
        quantity = 0;
        return !string.IsNullOrWhiteSpace(text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out quantity) && quantity >= 1 && quantity <= MaxQuantity;
    }
    public static KeeperPlanner.Goal Copy(KeeperPlanner.Goal goal)
    {
        var result = new KeeperPlanner.Goal
        {
            id = goal.id,
            item = goal.item,
            quantity = goal.quantity,
            recipe = goal.recipe,
            componentRecipes = new Dictionary<string, string>(goal.componentRecipes ?? new Dictionary<string, string>())
        };
        result.componentRecipes.Remove(goal.item);
        return result;
    }
    public static Document Copy(Document doc)
    {
        return JsonConvert.DeserializeObject<Document>(JsonConvert.SerializeObject(doc));
    }
    public static string Signature(KeeperPlanner.Goal goal)
    {
        return JsonConvert.SerializeObject(new
        {
            goal.item,
            recipe = string.IsNullOrEmpty(goal.recipe) ? null : goal.recipe,
            overrides = (goal.componentRecipes ?? new Dictionary<string, string>()).Where(p => !string.IsNullOrEmpty(p.Value)).OrderBy(p => p.Key, StringComparer.Ordinal).ToArray()
        });
    }
    public static bool Add(Document doc, IEnumerable<KeeperPlanner.Goal> incoming, out string message)
    {
        var next = doc.goals.Select(Copy).ToList();
        int added = 0;
        foreach (var source in incoming)
        {
            if (source == null || string.IsNullOrEmpty(source.item) || source.quantity < 1 || source.quantity > MaxQuantity)
            {
                message = "Количество должно быть целым от 1 до 9999.";
                return false;
            }
            var goal = Copy(source);
            string signature = Signature(goal);
            var existing = next.FirstOrDefault(g => Signature(g) == signature);
            if (existing != null)
            {
                long sum = (long)existing.quantity + goal.quantity;
                if (sum > MaxQuantity)
                {
                    message = "Сумма превышает 9999. План не изменён.";
                    return false;
                }
                existing.quantity = (int)sum;
            }
            else
            {
                goal.id = Guid.NewGuid().ToString("N");
                next.Add(goal);
            }
            added++;
        }
        if (next.Count + doc.migrationIssues.Count > MaxGoals)
        {
            message = "В плане максимум 12 целей. Объедини или удали одну.";
            return false;
        }
        if (added == 0)
        {
            message = "Нет материалов для добавления.";
            return false;
        }
        doc.goals = next;
        message = "Добавлены материалы: " + added + ". В плане " + next.Count + " целей.";
        return true;
    }
    public static Session Decode(string payload)
    {
        if (string.IsNullOrEmpty(payload))
            return new Session();
        var obj = JObject.Parse(payload);
        var schema = (int?)obj["schemaVersion"] ?? 0;
        if (schema > Version)
            throw new InvalidOperationException("State from a newer version is unsupported.");
        if (schema == Version)
        {
            var session = obj.ToObject<Session>();
            Normalize(session);
            if (obj["browser"] == null)
                RestoreLegacyBrowser(session);
            return session;
        }
        var s = new Session { legacyPayload = payload, saveDocument = new Document() };
        s.settings.x = (float?)obj["x"] ?? 24;
        s.settings.y = (float?)obj["y"] ?? 90;
        s.settings.visible = (bool?)obj["visible"] ?? true;
        s.settings.activeTab = Math.Max(NotebookTab.Now, Math.Min(NotebookTab.Inventory, (int?)obj["tab"] ?? NotebookTab.Now));
        s.settings.worldStock = (bool?)obj["worldStock"] ?? true;
        s.settings.recipePane = (int?)obj["recipePane"] ?? 0;
        s.saveDocument.favorites = obj["favorites"] == null ? new List<string>() : obj["favorites"].ToObject<List<string>>() ?? new List<string>();
        s.saveDocument.expanded = obj["expanded"] == null ? new List<string>() : obj["expanded"].ToObject<List<string>>() ?? new List<string>();
        s.saveDocument.focusedTask = (string)obj["focusedTask"];
        s.onlyFavorites = (bool?)obj["onlyFavorites"] ?? false;
        var alternatives = obj["alternatives"] == null ? new Dictionary<string, string>() : obj["alternatives"].ToObject<Dictionary<string, string>>() ?? new Dictionary<string, string>();
        var goals = obj["goals"] as JArray;
        if (goals != null)
            foreach (var token in goals)
            {
                int n;
                string raw = token["quantity"] == null ? "10" : token["quantity"].ToString();
                if (!Quantity(raw, out n) || string.IsNullOrEmpty((string)token["item"]))
                {
                    var recovery = (JObject)token.DeepClone();
                    recovery["componentRecipes"] = JObject.FromObject(alternatives);
                    string preferred;
                    if (string.IsNullOrEmpty((string)recovery["recipe"]) && alternatives.TryGetValue((string)token["item"] ?? "", out preferred))
                        recovery["recipe"] = preferred;
                    s.saveDocument.migrationIssues.Add(new Issue { id = Guid.NewGuid().ToString("N"), raw = recovery.ToString(Formatting.None), reason = "Исправь количество старой цели (1–9999)." });
                    continue;
                }
                var migrated = new KeeperPlanner.Goal { id = Guid.NewGuid().ToString("N"), item = (string)token["item"], recipe = (string)token["recipe"], quantity = n, componentRecipes = new Dictionary<string, string>(alternatives) };
                if (string.IsNullOrEmpty(migrated.recipe))
                {
                    string preferred;
                    if (alternatives.TryGetValue(migrated.item, out preferred))
                        migrated.recipe = preferred;
                }
                migrated.componentRecipes.Remove(migrated.item);
                s.saveDocument.goals.Add(migrated);
            }
        s.recipeView.item = (string)obj["selection"] ?? (string)obj.SelectToken("preview.item");
        string quantityText = obj["quantity"] == null ? "10" : obj["quantity"].ToString();
        int quantity;
        s.recipeView.quantityText = quantityText;
        s.recipeView.committedQuantity = Quantity(quantityText, out quantity) ? (int?)quantity : null;
        if (s.recipeView.committedQuantity.HasValue)
            s.recipeView.quantityText = quantity.ToString(CultureInfo.InvariantCulture);
        s.recipeView.componentRecipes = new Dictionary<string, string>(alternatives);
        string selected;
        if (s.recipeView.item != null && alternatives.TryGetValue(s.recipeView.item, out selected))
            s.recipeView.recipe = selected;
        if (s.recipeView.item != null)
            s.recipeView.componentRecipes.Remove(s.recipeView.item);
        var active = s.settings.activeTab == NotebookTab.Quests ? s.tasks : s.settings.activeTab == NotebookTab.Inventory ? s.stock : s.craft;
        active.query = (string)obj["query"] ?? "";
        active.x = (float?)obj["scrollX"] ?? 0;
        active.y = (float?)obj["scrollY"] ?? 0;
        s.tasks.query = (string)obj["taskQuery"] ?? (s.settings.activeTab == NotebookTab.Quests ? active.query : "");
        if (s.saveDocument.goals.Count > MaxGoals)
            throw new InvalidOperationException("The legacy plan contains more than 12 goals.");
        RestoreLegacyBrowser(s);
        s.documentDirty = s.settingsDirty = true;
        return s;
    }
    static void RestoreLegacyBrowser(Session s)
    {
        if (string.IsNullOrEmpty(s.recipeView.item))
            return;
        s.browser.Open(s.recipeView.item, false);
        s.browser.page.recipe = s.recipeView.recipe;
    }
    public static void Normalize(Session s)
    {
        if (s.settings == null)
            s.settings = new Settings();
        if (s.recipeView == null)
            s.recipeView = new View();
        if (s.browser == null || s.browser.page == null || s.browser.history == null)
            s.browser = new KeeperRecipes.Browser();
        if (s.questMethods == null) s.questMethods = new Dictionary<string, string>();
        if (s.stockRecipeReturns == null) s.stockRecipeReturns = new List<StockRecipeReturn>();
        if (s.preferFences && !s.questMethods.ContainsKey("bishop_5_qual")) s.questMethods["bishop_5_qual"] = "fences";
        s.preferFences = false;
        if (s.pendingDocuments == null)
            s.pendingDocuments = new List<Document>();
        if (s.tasks == null)
            s.tasks = new ListView { limit = 16 };
        if (s.taskCard == null)
            s.taskCard = new ListView();
        if (s.craft == null)
            s.craft = new ListView { limit = 16 };
        if (s.stock == null)
            s.stock = new ListView { limit = 60 };
        if (s.now == null)
            s.now = new ListView();
        if (s.goalStep == null)
            s.goalStep = new ListView();
        if (s.goalCard == null) s.goalCard = new ListView();
        if (s.goalParent == null) s.goalParent = new ListView();
        if (s.recipeView.componentRecipes == null)
            s.recipeView.componentRecipes = new Dictionary<string, string>();
        if (s.recipeView.committedQuantity.HasValue && (s.recipeView.committedQuantity.Value < 1 || s.recipeView.committedQuantity.Value > MaxQuantity))
            throw new InvalidOperationException("Invalid preview quantity.");
        s.settings.activeTab = Math.Max(NotebookTab.Now, Math.Min(NotebookTab.Inventory, s.settings.activeTab));
        s.settings.recipePane = Math.Max(0, Math.Min(2, s.settings.recipePane));
        KeeperDisplay.Validate(s.settings);
        if (s.settings.goalHud == null) s.settings.goalHud = new KeeperAssistantMod.Features.Goals.GoalHudSettings();
        s.settings.goalHud.Normalize();
        if (s.saveDocument != null)
            Validate(s.saveDocument);
    }
    public static void Validate(Document doc)
    {
        if (doc.errandKits != null)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kit in doc.errandKits)
                if (kit == null || string.IsNullOrEmpty(kit.id) || !kit.IsValid() ||
                    !keys.Add(kit.id) || !names.Add(kit.name.Trim()))
                    throw new InvalidOperationException("Invalid errand kit in plan.");
        }
        if (doc.resourceGoals == null) doc.resourceGoals = new List<KeeperAssistantMod.Features.Goals.ResourceGoal>();
        KeeperAssistantMod.Features.Goals.ResourceGoals.Validate(doc.resourceGoals);
        if (!doc.resourceGoals.Any(g => g.id == doc.activeResourceGoal)) doc.activeResourceGoal = null;
        if (doc.storageMeta == null) doc.storageMeta = new StorageMetaStore();
        if (doc.storageMeta.version != 2 || doc.storageMeta.byUniqueId == null)
            throw new InvalidOperationException("Unsupported storage names format.");
        if (doc.craftCounts == null) doc.craftCounts = new Dictionary<string, int>();
        if (doc.schemaVersion != Version)
            throw new InvalidOperationException("Unsupported plan document version.");
        if (doc.goals == null || doc.favorites == null || doc.expanded == null || doc.migrationIssues == null || doc.goals.Count + doc.migrationIssues.Count > MaxGoals)
            throw new InvalidOperationException("Invalid plan structure.");
        var ids = new HashSet<string>();
        foreach (var g in doc.goals)
        {
            if (g == null || string.IsNullOrEmpty(g.item) || g.quantity < 1 || g.quantity > MaxQuantity || string.IsNullOrEmpty(g.id) || !ids.Add(g.id))
                throw new InvalidOperationException("Invalid goal in plan.");
            if (g.componentRecipes == null)
                g.componentRecipes = new Dictionary<string, string>();
        }
        foreach (var issue in doc.migrationIssues)
        {
            if (issue == null || string.IsNullOrEmpty(issue.id) || !ids.Add(issue.id))
                throw new InvalidOperationException("Invalid recovery entry.");
            JObject.Parse(issue.raw);
        }
    }
    public static void ClearTransient(Session s)
    {
        s.worldLabels = false;
        s.craftMode = 0;
        s.recipeView = new View();
        s.browser = new KeeperRecipes.Browser();
        s.tasks = new ListView { limit = 16 };
        s.npcTasks = new ListView { limit = 16 };
        s.questCharacter = null;
        s.completedTasks = s.npcCompletedTasks = false;
        s.taskCard = new ListView();
        s.questNeedsOpen = false;
        s.preferFences = false;
        s.questMethods.Clear();
        s.craft = new ListView { limit = 16 };
        s.stock = new ListView { limit = 60 };
        s.now = new ListView();
        s.goalStep = new ListView();
        s.goalCard = new ListView();
        s.goalParent = new ListView();
        s.goalPageId = s.goalOverviewId = s.goalStepItem = null;
        s.goalParentOpen = false;
        s.goalsExpanded = false;
        s.expandedTask = s.taskHistory = s.taskSpoilers = s.expandedStock = null;
        s.stockReturnTab = -1;
        s.goalStock = null;
        s.returnGoal = false;
        s.recipeMethodsOpen = false;
        s.stockRecipeReturns.Clear();
        s.exactStockFilter = s.returnTaskId = null;
        s.stockAcceptedItems = null;
        s.onlyFavorites = false;
        s.graphX = s.graphY = 0;
    }
    public static string AddFingerprint(string key, IEnumerable<KeeperPlanner.Goal> incoming)
    {
        return key + "/add/" + JsonConvert.SerializeObject(incoming.Select(g => new { key = Signature(g), g.quantity }).OrderBy(g => g.key).ThenBy(g => g.quantity));
    }
    public static bool Apply(Document doc, View view, out string message)
    {
        var origin = doc.goals.FirstOrDefault(g => g.id == view.originGoalId);
        if (origin == null)
        {
            message = "Исходная цель удалена; применить способ нельзя.";
            return false;
        }
        var copy = Copy(origin);
        if (view.isComponent)
        {
            if (string.IsNullOrEmpty(view.recipe))
                copy.componentRecipes.Remove(view.item);
            else
                copy.componentRecipes[view.item] = view.recipe;
        }
        else
        {
            copy.recipe = view.recipe;
            copy.componentRecipes = new Dictionary<string, string>(view.componentRecipes);
            copy.componentRecipes.Remove(copy.item);
        }
        if (doc.goals.Any(g => g.id != origin.id && Signature(g) == Signature(copy)))
        {
            message = "Такой способ уже есть у другой цели. Удали одну или добавь количество через рецепт.";
            return false;
        }
        doc.goals[doc.goals.IndexOf(origin)] = copy;
        message = "Способ применён к исходной цели; количество сохранено.";
        return true;
    }
}
