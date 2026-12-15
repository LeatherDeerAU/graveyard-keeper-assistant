using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Persistence;
using Newtonsoft.Json;

namespace KeeperAssistantMod.UI
{
    // A detached review document. No persistence service or game commands are reachable here.
    public sealed class DesignReviewState : IQuestPanelState, INowPanelState, IRecipesPanelState, IInventoryPanelState
    {
        public GameSnapshot snapshot;
        public HashSet<string> dialogueTopics;
        public List<RecipeDefinition> recipes;
        public List<string> favorites = new List<string>();
        public KeeperPlanState.ListView search = new KeeperPlanState.ListView { limit = 16 };
        public string expanded, history, spoilers, notice, worldKey;
        public bool needsOpen, preferFences, onlyFavorites;
        public Dictionary<string, string> methods = new Dictionary<string, string>();
        public bool active;
        public int tab = 1, mode = 2, percent = 125;
        public float baselineScroll, candidateScroll, baselineListScroll, candidateListScroll;
        public KeeperRecipes.Browser browser = new KeeperRecipes.Browser();
        public KeeperPlanState.ListView craft = new KeeperPlanState.ListView { limit = 16 };
        public KeeperPlanState.ListView stock = new KeeperPlanState.ListView { limit = 60 };
        public bool methodsOpen, hasReturnTask;
        public int stockReturnTab = -1;
        public string exactStock, expandedStock;
        public List<string> acceptedStock;
        public KeeperPlanState.Marker marker;
        public Dictionary<string, string> storageNames = new Dictionary<string, string>();
        public float recipeBaselineScroll, recipeCandidateScroll;
        [JsonIgnore] public QuestGuideService questGuide;

        public static DesignReviewState Capture(GameSnapshot source, IEnumerable<RecipeDefinition> recipes,
            IQuestPanelState state, string worldKey, int percent)
        {
            var copy = new ExportCopy();
            var now = state as INowPanelState;
            var result = new DesignReviewState
            {
                snapshot = copy.Capture(source),
                dialogueTopics = source.availableDialogueTopics == null ? null : new HashSet<string>(source.availableDialogueTopics),
                recipes = copy.Capture(recipes.ToList()),
                worldKey = worldKey,
                percent = Math.Max(100, Math.Min(200, percent)),
                expanded = state.ExpandedTask,
                history = state.TaskHistory,
                spoilers = state.TaskSpoilers,
                needsOpen = state.NeedsOpen,
                methods = source.tasks.Where(t => state.QuestMethod(t.id) != null).ToDictionary(t => t.id, t => state.QuestMethod(t.id)),
                onlyFavorites = state.OnlyFavorites,
                search = new KeeperPlanState.ListView { query = state.List.query, limit = state.List.limit },
                favorites = source.tasks.Where(t => state.IsFavorite(t.id))
                    .OrderBy(t => now == null ? 0 : now.FavoriteOrder(t.id)).Select(t => t.id).Distinct().ToList(),
                active = true
            };
            // The review contains game observations, not a second writable assistant session.
            result.snapshot.assistantUI = null;
            result.snapshot.availableDialogueTopics = result.dialogueTopics;
            result.snapshot.inventoryIndex = new SnapshotInventory(result.snapshot);
            result.CaptureItems(state);
            return result;
        }
        static T Copy<T>(T source) { return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(source)); }
        void CaptureItems(IQuestPanelState source)
        {
            var recipesState = source as IRecipesPanelState;
            if (recipesState != null)
            {
                browser = Copy(recipesState.Browser);
                craft = Copy(recipesState.List);
                methodsOpen = recipesState.MethodsOpen;
                recipeStation = Copy(recipesState.MarkedRecipeStation);
                hasReturnTask = recipesState.HasReturnTask;
            }
            var stockState = source as IInventoryPanelState;
            if (stockState == null) return;
            stock = Copy(stockState.List);
            foreach (var store in snapshot.stores.Where(s => !string.IsNullOrEmpty(s.id)))
            {
                var name = stockState.StorageName(store.id);
                if (name != null) storageNames[store.id] = name;
            }
            stockReturnTab = stockState.ReturnTab;
            exactStock = stockState.ExactFilter;
            expandedStock = stockState.ExpandedItem;
            acceptedStock = stockState.AcceptedItems == null ? null : stockState.AcceptedItems.Distinct().ToList();
            var marked = snapshot.stores.FirstOrDefault(stockState.IsMarked);
            if (marked != null) marker = new KeeperPlanState.Marker { id = marked.id, objId = marked.objId };
            var review = source as DesignReviewState;
            var live = source as AssistantSession;
            journalReturnTask = review != null ? review.journalReturnTask
                : live != null ? live.State.returnTaskId : null;
            recipeBaselineScroll = review == null ? craft.y : review.recipeBaselineScroll;
            recipeCandidateScroll = review == null ? craft.y : review.recipeCandidateScroll;
        }
        public static bool FitsSideBySide(int width, float scale)
        {
            // 24 px of window padding and 12 px of clearance at each screen edge.
            return width >= (KeeperDisplay.PanelWidth * 2 + 16) * scale + 48;
        }
        // Explicit interface properties keep the serialized handoff field-only.
        KeeperPlanState.ListView IQuestPanelState.List { get { return search; } }
        readonly KeeperPlanState.ListView dialogueCardScroll = new KeeperPlanState.ListView();
        KeeperPlanState.ListView IQuestPanelState.CardScroll { get { return dialogueCardScroll; } }
        bool IQuestPanelState.NeedsOpen { get { return needsOpen; } set { needsOpen = value; } }
        public string QuestMethod(string task)
        {
            string method;
            return methods.TryGetValue(task, out method) ? method : null;
        }
        public void ChooseQuestMethod(string task, string method) { methods[task] = method; }
        bool IQuestPanelState.OnlyFavorites
        {
            get { return onlyFavorites; }
            set { onlyFavorites = value; ResetScroll(); }
        }
        string IQuestPanelState.ExpandedTask { get { return expanded; } }
        bool IQuestPanelState.CompletedTasks { get; set; }
        string IQuestPanelState.QuestCharacter { get { return null; } }
        void IQuestPanelState.ClearQuestCharacter() { }
        string IQuestPanelState.TaskHistory { get { return history; } }
        string IQuestPanelState.TaskSpoilers { get { return spoilers; } }
        string IQuestPanelState.Feedback { get { return notice; } }
        bool IQuestPanelState.FeedbackError { get { return false; } }
        public bool HasFeedback(string context) { return context == "tasks" && notice != null; }
        public bool QuestOnHud(string task) { return IsFavorite(task); }
        public void ShowQuestOnHud(string task) { if (!IsFavorite(task)) ToggleFavorite(task); }
        public bool IsFavorite(string task) { return favorites.Contains(task); }
        public int FavoriteOrder(string task) { return favorites.IndexOf(task); }
        public void OpenTask(TaskInfo task)
        {
            BrowseTasks();
            expanded = task.id;
            needsOpen = true;
        }
        public void BrowseTasks()
        {
            tab = 1;
            expanded = history = spoilers = null;
            needsOpen = preferFences = onlyFavorites = false;
            search.query = "";
            search.limit = 16;
            notice = "Закрепления и переходы меняются только в копии сравнения.";
            ResetScroll();
        }
        public void PreviewWeekday(int weekday)
        {
            int target = KeeperAssistantMod.Features.Now.CalendarKnowledge.Normalize(weekday);
            snapshot.day += (target - KeeperAssistantMod.Features.Now.CalendarKnowledge.Normalize(snapshot.weekday) + 6) % 6;
            snapshot.weekday = target;
            snapshot.dayName = KeeperAssistantMod.Features.Now.CalendarKnowledge.Day(target, snapshot.language);
            notice = "День изменён только в копии. «Обновить данные» вернёт календарь игры.";
        }
        public void ToggleFavorite(string task)
        {
            if (!favorites.Remove(task)) favorites.Add(task);
        }
        void IQuestPanelState.OpenTrackedQuestGoal(string task) { NavigationNotice(); }
        public void ToggleTask(string task)
        {
            if (expanded == null)
            {
                baselineListScroll = baselineScroll;
                candidateListScroll = candidateScroll;
            }
            expanded = expanded == task ? null : task;
            needsOpen = preferFences = false;
            history = spoilers = notice = null;
            baselineScroll = expanded == null ? baselineListScroll : 0;
            candidateScroll = expanded == null ? candidateListScroll : 0;
        }
        public void ToggleTaskHistory(string task) { history = history == task ? null : task; }
        public void ToggleTaskSpoilers(string task) { spoilers = spoilers == task ? null : task; }
        public static int GerryJournalStage(IGameSnapshotView snapshot)
        {
            return QuestGuideService.GerryJournalStage(snapshot);
        }
        public string journalReturnTask;
        public void SelectItem(string item, string taskId = null, string recipeId = null)
        {
            journalReturnTask = taskId;
            browser.Open(item, false);
            hasReturnTask = taskId != null;
            tab = 2;
            notice = null;
            baselineScroll = candidateScroll = 0;
        }
        public void OpenStock(string item, string taskId = null)
        {
            if (tab < 2) { NavigationNotice(); return; }
            if (tab == 2)
            {
                recipeBaselineScroll = baselineScroll;
                recipeCandidateScroll = candidateScroll;
            }
            stockReturnTab = tab;
            tab = 3;
            exactStock = expandedStock = item;
            acceptedStock = null;
            stock.query = "";
            stock.limit = 60;
            ResetScroll();
        }
        IReadOnlyDictionary<string, int> IRecipesPanelState.CraftCounts { get { return null; } }
        KeeperPlanState.ListView IRecipesPanelState.List { get { return craft; } }
        bool IRecipesPanelState.HasReturnStock { get { return false; } }
        public void OpenStockItem(string item) { NavigationNotice(); }
        public void ViewItemStock(string item)
        {
            if (browser.page.stockOrigin) OpenStock(item);
            else OpenMaterialStock(new ItemAmount { id = item, acceptedItems = KeeperRecipes.FamilyItems(item).ToList() });
        }
        KeeperRecipes.Browser IRecipesPanelState.Browser { get { return browser; } }
        public KeeperPlanState.Marker recipeStation;
        KeeperPlanState.Marker IRecipesPanelState.MarkedRecipeStation { get { return recipeStation; } }
        void IRecipesPanelState.ToggleRecipeStation(StationLocation station)
        {
            recipeStation = KeeperPlanState.Marker.ToggleStation(recipeStation, station);
        }
        bool IRecipesPanelState.MethodsOpen { get { return methodsOpen; } set { methodsOpen = value; } }
        bool IRecipesPanelState.HasReturnTask { get { return hasReturnTask; } }
        bool IRecipesPanelState.HasReturnGoal { get { return false; } }
        TaskInfo VisibleReturnTask(IGameSnapshotView source)
        {
            return !hasReturnTask || journalReturnTask == null ? null
                : source.Tasks.FirstOrDefault(t => t.id == journalReturnTask && t.state == "Visible");
        }
        public string ReturnTaskTitle(IGameSnapshotView source)
        {
            var task = VisibleReturnTask(source);
            return task == null ? null : (questGuide == null ? task.text ?? task.id
                : questGuide.CurrentTaskTitle(task, source)).TrimEnd(' ', '.');
        }
        public void SearchRecipes(string query)
        {
            craft.query = query;
            craft.limit = 16;
            browser.Search();
            hasReturnTask = methodsOpen = false;
            ResetScroll();
        }
        public void OpenRecipe(string item, bool child, int quantity = 0,
            string parentItem = null, string parentRecipe = null, int parentQuantity = 0)
        {
            browser.Open(item, child);
            methodsOpen = false;
            tab = 2;
            ResetScroll();
        }
        public void BackRecipe(IGameSnapshotView snapshot)
        {
            if (!browser.page.graph && browser.history.Count == 0 && hasReturnTask)
            { ReturnTask(snapshot); return; }
            browser.Back();
            methodsOpen = false;
            ResetScroll();
        }
        public void ReturnTask(IGameSnapshotView snapshot)
        {
            var task = VisibleReturnTask(snapshot);
            if (task == null) { BrowseTasks(); return; }
            expanded = task.id; tab = 1; baselineScroll = candidateScroll = 0;
        }
        public void OpenMaterialStock(ItemAmount material)
        {
            OpenStock(material.id);
            acceptedStock = material.acceptedItems == null || material.acceptedItems.Count == 0
                ? null : material.acceptedItems.Distinct().ToList();
        }
        KeeperPlanState.ListView IInventoryPanelState.List { get { return stock; } }
        int IInventoryPanelState.ReturnTab { get { return stockReturnTab; } }
        bool IInventoryPanelState.HasReturnTask { get { return hasReturnTask; } }
        string IInventoryPanelState.ExactFilter { get { return exactStock; } }
        IEnumerable<string> IInventoryPanelState.AcceptedItems { get { return acceptedStock; } }
        string IInventoryPanelState.ExpandedItem { get { return expandedStock; } }
        public void BackFromStock()
        {
            if (stockReturnTab < 2) { NavigationNotice(); return; }
            tab = stockReturnTab;
            stockReturnTab = -1;
            baselineScroll = recipeBaselineScroll;
            candidateScroll = recipeCandidateScroll;
        }
        void IInventoryPanelState.BackFromStock(IGameSnapshotView source)
        {
            if (stockReturnTab != 1) { BackFromStock(); return; }
            stockReturnTab = -1;
            if (hasReturnTask && VisibleReturnTask(source) == null) BrowseTasks();
            else tab = 1;
        }
        public void SearchStock(string query)
        {
            stock.query = query;
            exactStock = expandedStock = null;
            acceptedStock = null;
            stock.limit = 60;
            ResetScroll();
        }
        public void ToggleStockItem(string item) { expandedStock = expandedStock == item ? null : item; }
        public string StorageName(string id)
        {
            string name;
            return id != null && storageNames.TryGetValue(id, out name) ? name : null;
        }
        public bool IsMarked(Store store) { return marker != null && marker.id == store.id && marker.objId == store.objId; }
        public bool MarkedContainerUnavailable(IGameSnapshotView snapshot) { return marker != null && !snapshot.Stores.Any(IsMarked); }
        public void ToggleMarker(Store store, bool wholeContainer = false)
        {
            marker = IsMarked(store) ? null : new KeeperPlanState.Marker
            {
                id = store.id, objId = store.objId,
                item = wholeContainer ? string.Empty : expandedStock
            };
            notice = "Метка в сравнении меняется только в копии данных.";
        }
        public void NavigationNotice()
        {
            notice = "Переходы между вкладками и в игру доступны после выхода из сравнения.";
        }
        public void ResetScroll()
        {
            baselineScroll = candidateScroll = baselineListScroll = candidateListScroll = search.y = 0;
        }
    }
}
