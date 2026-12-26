using System.Collections.Generic;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.Persistence
{
    // Stored in settings.json and in navigation history.
    public static class NotebookTab
    {
        public const int Now = 0, Quests = 1, Recipes = 2, Inventory = 3;
    }

    // Panels see their own transient state and explicit navigation/persistence commands.
    // AssistantSession keeps ownership of the complete session and saved document.
    public interface INowPanelState
    {
        string QuestMethod(string task);
        bool IsFavorite(string task);
        int FavoriteOrder(string task);
        void OpenTask(TaskInfo task);
        void BrowseTasks();
    }

    public interface IQuestPanelState
    {
        KeeperPlanState.ListView CardScroll { get; }
        bool NeedsOpen { get; set; }
        string QuestMethod(string task);
        void ChooseQuestMethod(string task, string method);
        KeeperPlanState.ListView List
        {
            get;
        }
        bool OnlyFavorites
        {
            get; set;
        }
        bool CompletedTasks { get; set; }
        string QuestCharacter { get; }
        void ClearQuestCharacter();
        string ExpandedTask
        {
            get;
        }
        string TaskHistory
        {
            get;
        }
        string TaskSpoilers
        {
            get;
        }
        string Feedback
        {
            get;
        }
        bool FeedbackError
        {
            get;
        }
        bool HasFeedback(string context);
        bool IsFavorite(string task);
        void ToggleFavorite(string task);
        bool QuestOnHud(string task);
        void ShowQuestOnHud(string task);
        void OpenTrackedQuestGoal(string task);
        void ToggleTask(string task);
        void ToggleTaskHistory(string task);
        void ToggleTaskSpoilers(string task);
        void SelectItem(string item, string taskId = null, string recipeId = null);
        void OpenStock(string item, string taskId = null);
    }

    public interface IStorageMarkerState
    {
        bool IsMarked(Store store);
        void ToggleMarker(Store store, bool wholeContainer = false);
        string StorageName(string uniqueId);
    }

    public interface IRecipesPanelState : IStorageMarkerState
    {
        IReadOnlyDictionary<string, int> CraftCounts { get; }
        void ViewItemStock(string item);
        bool HasReturnStock { get; }
        KeeperPlanState.Marker MarkedRecipeStation { get; }
        void ToggleRecipeStation(StationLocation station);
        KeeperPlanState.ListView List
        {
            get;
        }
        KeeperRecipes.Browser Browser
        {
            get;
        }
        bool MethodsOpen
        {
            get; set;
        }
        bool HasReturnTask
        {
            get;
        }
        bool HasReturnGoal
        {
            get;
        }
        string ReturnTaskTitle(IGameSnapshotView snapshot);
        void SearchRecipes(string query);
        void OpenRecipe(string item, bool child, int quantity = 0,
            string parentItem = null, string parentRecipe = null, int parentQuantity = 0);
        void BackRecipe(IGameSnapshotView snapshot);
        void OpenStock(string item, string taskId = null);
        void OpenMaterialStock(ItemAmount material);
        void ReturnTask(IGameSnapshotView snapshot);
    }

    internal interface IErrandsPanelState
    {
        string ErrandSaveKey { get; }
        IReadOnlyList<ErrandKit> ErrandKits { get; }
        string SaveErrandKit(string expectedSaveKey, ErrandKit kit);
    }

    public interface IInventoryPanelState : IStorageMarkerState
    {
        void OpenStockItem(string item);
        KeeperPlanState.ListView List
        {
            get;
        }
        int ReturnTab
        {
            get;
        }
        bool HasReturnTask
        {
            get;
        }
        string ExactFilter
        {
            get;
        }
        IEnumerable<string> AcceptedItems { get; }
        string ExpandedItem
        {
            get;
        }
        string ReturnTaskTitle(IGameSnapshotView snapshot);
        void BackFromStock(IGameSnapshotView snapshot);
        void SearchStock(string query);
        void ToggleStockItem(string item);
        bool MarkedContainerUnavailable(IGameSnapshotView snapshot);
    }
}
