using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Persistence
{
    public interface IGoalsPanelState
    {
        IEnumerable<ResourceGoal> ResourceGoals { get; }
        ResourceGoal ActiveGoal { get; }
        GoalProgress GoalProgress { get; }
        MaterialBudget Budget { get; }
        bool FromBudget { get; }
        MaterialBudget.Line BudgetStockLine { get; }
        void OpenBudgetStock(MaterialBudget.Line line);
        GoalProgress ProgressForGoal(ResourceGoal goal);
        string QuestGoalTitle(string task, string language);
        GoalHudSettings GoalHud { get; }
        bool GoalsExpanded { get; set; }
        bool IsGoalStepOpen { get; }
        GoalProgress ViewedGoalRecipe { get; }
        GoalRequirement GoalStockRequirement(out bool rootIngredient);
        void OpenGoalStepView(bool step, bool parent = false);
        void OpenGoalList();
        void PinRecipe(RecipeDefinition recipe, string item, int quantity, string zone, bool craftOnly = false);
        void PinQuest(string task);
        void ActivateGoal(string id);
        void SetGoalPinned(string id, bool pinned);
        void RemoveGoal(string id);
        void CompleteGoal(string id, bool completed);
        void SetGoalQuantity(string id, int quantity);
        void SetGoalTarget(string id, int quantity, bool craftOnly);
        void SetGoalZone(string id, string zone);
        void TrackGoalStep(string item, string recipe, int quantity,
            string parentItem = null, string parentRecipe = null, int parentQuantity = 0);
        void ClearGoalStep();
        void ClearGoalStep(bool restoreParent);
        RecipeDefinition GetGoalIngredientRecipe(GoalRequirement row);
        bool CanTrackGoalIngredientRecipe(GoalRequirement row);
        bool OffersIngredientRecipe(GoalRequirement row, bool pickupMarked);
        void ToggleGoalIngredientRecipe(GoalRequirement row);
        void ToggleGoalPickup(string item);
        void ToggleGoalPickup(GoalProgress recipe, string item);
        void ToggleGoalStation(string stationId);
        void SaveGoalHud();
        void OpenGoalItem(string item, bool stock, string[] accepted = null, int craft = 0, GoalProgress parent = null);
        void OpenTrackedRecipe();
        void OpenGoalOrigin();
        void OpenGoals();
    }
    public sealed partial class AssistantSession : IGoalsPanelState
    {
        GameSnapshot goalSnapshot;
        IRecipeLookup goalIndex;
        KeeperPlanState.Document goalDocument;
        GoalProgress goalProgress;
        readonly Dictionary<string, GoalProgress> goalSummaries = new Dictionary<string, GoalProgress>(StringComparer.Ordinal);
        readonly Dictionary<string, string> questGoalTitles = new Dictionary<string, string>(StringComparer.Ordinal);
        public IEnumerable<ResourceGoal> ResourceGoals { get { return Document.resourceGoals.AsReadOnly(); } }
        public ResourceGoal ActiveGoal { get { return Document.resourceGoals.FirstOrDefault(g => g.id == Document.activeResourceGoal); } }
        public GoalProgress GoalProgress { get { return ReferenceEquals(goalDocument, Document) ? goalProgress : null; } }
        MaterialBudget budget;
        bool budgetReady;
        internal int[][] CaptureBudget()
        {
            if (goalSnapshot == null || !ReferenceEquals(goalDocument, Document)) return null;
            int[][] rows = null;
            MaterialBudget.Calculate(Document.resourceGoals, goalSnapshot, goalIndex, captured => rows = captured);
            return rows;
        }
        public MaterialBudget Budget
        {
            get
            {
                if (goalSnapshot == null || !ReferenceEquals(goalDocument, Document)) return null;
                if (!budgetReady)
                {
                    budget = MaterialBudget.Calculate(Document.resourceGoals, goalSnapshot, goalIndex);
                    budgetReady = true;
                }
                return budget;
            }
        }
        public bool FromBudget
        {
            get { return ui.stockReturnTab == NotebookTab.Now && ui.goalStock != null && ui.goalStock.budget; }
        }
        public MaterialBudget.Line BudgetStockLine
        {
            get
            {
                if (!FromBudget || ui.exactStockFilter == null || ui.goalStock.accepted == null) return null;
                var current = Budget;
                if (current == null) return null;
                // The allowed qualities identify a line. Resolve fresh amounts on every snapshot.
                foreach (var line in current.lines)
                    if (line.accepted.SequenceEqual(ui.goalStock.accepted)) return line;
                return null;
            }
        }
        public void OpenBudgetStock(MaterialBudget.Line line)
        {
            Visible = true;
            OpenStock(line.item);
            if (line.accepted.Length > 1) ui.stockAcceptedItems = line.accepted.ToList();
            ui.stockReturnTab = NotebookTab.Now;
            ui.goalStock = new KeeperPlanState.GoalStockOrigin { budget = true, item = line.item, accepted = line.accepted };
        }
        public GoalProgress ProgressForGoal(ResourceGoal goal)
        {
            if (goal == null || goalSnapshot == null || !ReferenceEquals(goalDocument, Document)) return null;
            if (goal.id == Document.activeResourceGoal) return goalProgress;
            GoalProgress progress;
            if (!goalSummaries.TryGetValue(goal.id, out progress))
            {
                progress = Features.Goals.ResourceGoals.CalculateSummary(goal, goalSnapshot, goalIndex, questGuide);
                goalSummaries.Add(goal.id, progress);
            }
            return progress;
        }
        public string QuestGoalTitle(string task, string locale)
        {
            string title;
            return goalSnapshot != null && goalSnapshot.language == locale && ReferenceEquals(goalDocument, Document) &&
                questGoalTitles.TryGetValue(task, out title) ? title : ModText.Get("goals.trackedQuest", locale);
        }
        public GoalHudSettings GoalHud { get { return ui.settings.goalHud; } }
        public bool GoalsExpanded { get { return ui.goalsExpanded; } set { ui.goalsExpanded = value; } }
        public bool IsGoalStepOpen
        {
            get
            {
                var goal = ActiveGoal;
                return goal != null && goal.id == ui.goalPageId && goal.id != ui.goalOverviewId && ViewedGoalRecipe != null;
            }
        }
        public GoalProgress ViewedGoalRecipe
        {
            get
            {
                var progress = GoalProgress;
                if (progress == null) return null;
                return ui.goalParentOpen && progress.stepParent != null ? progress.stepParent : progress.focusedStep;
            }
        }
        public void OpenGoalStepView(bool step, bool parent = false)
        {
            var goal = ActiveGoal;
            if (goal == null) { OpenGoalList(); return; }
            if (ui.goalPageId != goal.id) { ui.goalCard.y = 0; ui.goalParent.y = 0; }
            ui.goalParentOpen = step && parent && GoalProgress != null && GoalProgress.stepParent != null;
            ui.goalOverviewId = step ? null : goal.id;
            OpenGoals();
        }
        public void OpenGoalList()
        {
            ui.goalPageId = null;
            ui.goalParentOpen = false;
            OpenTab(NotebookTab.Now);
            GoalsExpanded = true;
        }
        public bool GoalWants(string item)
        { return GoalHud.highlight && GoalProgress != null && GoalProgress.wanted.Contains(item); }
        public void ClearGoalSnapshot() { goalSnapshot = null; goalProgress = null; goalDocument = null; questGoalTitles.Clear(); goalSummaries.Clear(); }
        public void RefreshGoals(GameSnapshot snapshot, IRecipeLookup index)
        {
            ClearGoalSnapshot();
            if (snapshot == null || !snapshot.gameStarted || IdentityError != null || ui.activeSaveKey == null) return;
            goalSnapshot = snapshot; goalIndex = index; goalDocument = Document;
            bool changed = false;
            if (CanChangeGoal && Document.favorites.Count > 0)
            {
                foreach (string task in Document.favorites.Where(id => !string.IsNullOrEmpty(id)))
                {
                    if (Document.resourceGoals.Any(g => g.task == task)) continue;
                    Document.resourceGoals.Add(new ResourceGoal { id = Guid.NewGuid().ToString("N"), task = task });
                }
                Document.favorites.Clear();
                if (ActiveGoal == null)
                {
                    var firstVisible = Document.resourceGoals.FirstOrDefault(g =>
                    {
                        var task = questGuide.CardTask(g.task, snapshot);
                        return !g.completed && task != null && task.state == "Visible";
                    });
                    if (firstVisible != null) Document.activeResourceGoal = firstVisible.id;
                }
                changed = true;
            }
            foreach (var goal in Document.resourceGoals.Where(g => g.task != null))
            {
                var task = questGuide.CardTask(goal.task, snapshot);
                questGoalTitles[goal.task] = questGuide.TrackedTaskTitle(task, snapshot);
                bool completed = task != null && task.state == "Complete";
                if (goal.completed == completed) continue;
                goal.completed = completed;
                changed = true;
            }
            if (changed) Commit();
            RecalculateGoal();
        }
        void RecalculateGoal()
        {
            budgetReady = false;
            goalSummaries.Clear();
            goalProgress = goalSnapshot == null || !ReferenceEquals(goalDocument, Document) || ActiveGoal == null ? null
                : Features.Goals.ResourceGoals.Calculate(ActiveGoal, goalSnapshot, goalIndex, questGuide);
            var step = goalProgress == null ? null : goalProgress.focusedStep;
            string item = step == null ? null : step.title;
            if (ui.goalStepItem != item)
            {
                ui.goalStepItem = item;
                ui.goalStep.y = 0;
            }
        }
        bool CanChangeGoal { get { return ui.saveDocument != null && ui.activeSaveKey != null && !ui.documentBlocked && IdentityError == null; } }
        void ChangedGoal() { RecalculateGoal(); Commit(); }
        public void PinRecipe(RecipeDefinition recipe, string item, int quantity, string zone, bool craftOnly = false)
        {
            if (!CanChangeGoal || recipe == null || !recipe.output.Any(o => o.id == item) || quantity < 1 || quantity > 9999) return;
            if (craftOnly && !Features.Goals.ResourceGoals.SupportsCraftOnly(recipe)) return;
            var goal = Document.resourceGoals.FirstOrDefault(g => !g.completed && g.item == item && g.recipe == recipe.id && g.zone == zone);
            if (goal == null)
            {
                goal = new ResourceGoal { id = Guid.NewGuid().ToString("N"), item = item, recipe = recipe.id, quantity = quantity, zone = zone, craftOnly = craftOnly };
                Document.resourceGoals.Add(goal);
                GoalHud.collapsed = true;
            }
            Document.activeResourceGoal = goal.id;
            GoalHud.visible = true; SaveGoalHud(); ChangedGoal();
        }
        public void PinQuest(string task)
        {
            if (!CanChangeGoal || string.IsNullOrEmpty(task)) return;
            var goal = Document.resourceGoals.FirstOrDefault(g => questGuide.SameCard(g.task, task, goalSnapshot));
            if (goal == null)
            {
                goal = new ResourceGoal { id = Guid.NewGuid().ToString("N"), task = task };
                Document.resourceGoals.Add(goal);
                GoalHud.collapsed = false;
            }
            Document.activeResourceGoal = goal.id;
            GoalHud.visible = true; SaveGoalHud(); ChangedGoal();
        }
        public bool QuestOnHud(string task)
        {
            return Document.resourceGoals.Any(g => !g.hiddenFromHud && questGuide.SameCard(g.task, task, goalSnapshot));
        }
        public void ShowQuestOnHud(string task)
        {
            PinQuest(task);
            if (ActiveGoal != null && questGuide.SameCard(ActiveGoal.task, task, goalSnapshot))
                SetGoalPinned(ActiveGoal.id, true);
        }
        public void OpenTrackedQuestGoal(string task)
        {
            if (!CanChangeGoal || string.IsNullOrEmpty(task)) return;
            var goal = Document.resourceGoals.FirstOrDefault(g => questGuide.SameCard(g.task, task, goalSnapshot));
            if (goal == null) return;
            if (goal != ActiveGoal) ActivateGoal(goal.id);
            ui.now.y = 0;
            OpenGoals();
        }
        public void SetGoalPinned(string id, bool pinned)
        {
            if (!CanChangeGoal) return;
            var goal = Document.resourceGoals.FirstOrDefault(g => g.id == id);
            if (goal == null || goal.hiddenFromHud == !pinned) return;
            goal.hiddenFromHud = !pinned;
            Commit();
        }
        public void ActivateGoal(string id)
        {
            if (!CanChangeGoal || !Document.resourceGoals.Any(g => g.id == id)) return;
            ui.goalOverviewId = null;
            ui.goalParentOpen = false;
            if (Document.activeResourceGoal != id) { ui.goalCard.y = ui.goalParent.y = ui.goalStep.y = 0; }
            Document.activeResourceGoal = id;
            ChangedGoal();
        }
        public void RemoveGoal(string id)
        {
            if (!CanChangeGoal) return;
            Document.resourceGoals.RemoveAll(g => g.id == id);
            if (Document.activeResourceGoal == id) Document.activeResourceGoal = Document.resourceGoals.Where(g => !g.completed).Select(g => g.id).FirstOrDefault();
            ChangedGoal();
        }
        public void CompleteGoal(string id, bool completed)
        {
            var goal = Document.resourceGoals.FirstOrDefault(g => g.id == id);
            if (!CanChangeGoal || goal == null || goal.task != null) return;
            goal.completed = completed; ChangedGoal();
        }
        public void SetGoalQuantity(string id, int quantity)
        {
            var goal = Document.resourceGoals.FirstOrDefault(g => g.id == id);
            if (goal != null) SetGoalTarget(id, quantity, goal.craftOnly);
        }
        public void SetGoalTarget(string id, int quantity, bool craftOnly)
        {
            var goal = Document.resourceGoals.FirstOrDefault(g => g.id == id);
            if (!CanChangeGoal || goal == null || goal.task != null || quantity < 1 || quantity > 9999) return;
            if (goal.craftOnly != craftOnly)
            {
                if (craftOnly && !Features.Goals.ResourceGoals.SupportsCraftOnly(GoalRecipe(goal))) return;
                goal.craftOnly = craftOnly;
                goal.craftedCount = 0;
            }
            goal.quantity = quantity;
            ChangedGoal();
        }
        RecipeDefinition GoalRecipe(ResourceGoal goal)
        {
            return goalIndex == null ? null : goalIndex.Options(goal.item).FirstOrDefault(r => r.id == goal.recipe);
        }
        public void RecordCraftOutput(IReadOnlyDictionary<string, long> items)
        {
            RecordCraftOutput(items, null);
        }
        public void RecordCraftOutput(IReadOnlyDictionary<string, long> items, string recipeId)
        {
            if (!CanChangeGoal || items == null || items.Count == 0) return;
            // PublishOutput fires once per successful batch. Flush with the next world poll
            // instead of rewriting the document for each worker while goals are unchanged.
            if (!string.IsNullOrEmpty(recipeId) && items.Any(p => p.Value > 0))
            {
                int batches;
                if (!Document.craftCounts.TryGetValue(recipeId, out batches)) batches = 0;
                if (batches < int.MaxValue)
                {
                    Document.craftCounts[recipeId] = batches + 1;
                    Document.revision++;
                    ui.documentDirty = true;
                }
            }
            bool changed = false;
            foreach (var goal in Document.resourceGoals)
            {
                if (!goal.craftOnly || goal.completed || goal.craftedCount == long.MaxValue) continue;
                var recipe = GoalRecipe(goal);
                var output = recipe == null ? null : recipe.output.FirstOrDefault(o => o.id == goal.item);
                long count = goal.craftedCount;
                foreach (var item in items)
                    if (item.Value > 0 && (item.Key == goal.item ||
                        (output != null && output.acceptedItems != null && output.acceptedItems.Contains(item.Key))))
                        count += Math.Min(item.Value, long.MaxValue - count);
                if (goal.craftedCount == count) continue;
                goal.craftedCount = count;
                changed = true;
            }
            if (changed) ChangedGoal();
        }
        public void SetGoalZone(string id, string zone)
        {
            var goal = Document.resourceGoals.FirstOrDefault(g => g.id == id);
            if (!CanChangeGoal || goal == null || goal.task != null) return;
            goal.zone = zone; ChangedGoal();
        }
        static bool IsDeepestGoalRecipe(ResourceGoal goal, string item)
        { return goal != null && goal.HasStepParent() && goal.stepParentItem != goal.item && goal.stepItem == item; }
        public void TrackGoalStep(string item, string recipe, int quantity,
            string parentItem = null, string parentRecipe = null, int parentQuantity = 0)
        {
            var goal = ActiveGoal;
            if (!CanChangeGoal || goal == null || goal.task != null ||
                string.IsNullOrEmpty(item) || string.IsNullOrEmpty(recipe) || quantity < 1 || quantity > 1000000 ||
                IsDeepestGoalRecipe(goal, parentItem)) return;
            goal.stepItem = item;
            goal.stepRecipe = recipe;
            goal.stepQuantity = quantity;
            bool parent = parentItem != goal.item && !string.IsNullOrEmpty(parentItem) && !string.IsNullOrEmpty(parentRecipe)
                && parentQuantity > 0 && parentQuantity <= 1000000;
            goal.stepParentItem = parent ? parentItem : null;
            goal.stepParentRecipe = parent ? parentRecipe : null;
            goal.stepParentQuantity = parent ? parentQuantity : 0;
            ui.goalOverviewId = null;
            ui.goalPageId = goal.id;
            ui.goalParentOpen = false;
            ui.goalStep.y = 0;
            ChangedGoal();
        }
        public void ClearGoalStep() { ClearGoalStep(false); }
        public void ClearGoalStep(bool restoreParent)
        {
            var goal = ActiveGoal;
            if (!CanChangeGoal || goal == null || !goal.HasStep()) return;
            if (restoreParent && goal.HasStepParent())
            {
                TrackGoalStep(goal.stepParentItem, goal.stepParentRecipe, goal.stepParentQuantity);
                return;
            }
            goal.stepItem = goal.stepRecipe = null;
            goal.stepQuantity = 0;
            goal.stepParentItem = goal.stepParentRecipe = null;
            goal.stepParentQuantity = 0;
            ui.goalOverviewId = null;
            ChangedGoal();
        }
        public void ToggleGoalPickup(string item) { ToggleGoalPickup(GoalProgress, item); }
        public void ToggleGoalPickup(GoalProgress recipe, string item)
        {
            var goal = ActiveGoal;
            if (!CanChangeGoal || goal == null || goal.task != null || string.IsNullOrEmpty(item)) return;
            var progress = GoalProgress;
            if (recipe == null || progress == null) return;
            if (recipe == progress)
            {
                if (!goal.pickupItems.Remove(item))
                {
                    if (FindStockIngredient(recipe, item, null) == null) return;
                    goal.pickupItems.Add(item);
                }
            }
            else
            {
                if ((recipe != progress.stepParent && recipe != progress.step) || FindStockIngredient(recipe, item, null) == null) return;
                if (goal.recipePickups.RemoveAll(mark => mark.Matches(recipe) && mark.item == item) == 0)
                    goal.recipePickups.Add(new GoalRecipePickup { recipeItem = recipe.title, recipe = recipe.recipe, item = item });
            }
            ChangedGoal();
        }
        public bool CanTrackGoalIngredientRecipe(GoalRequirement row) { return IngredientParent(row) != null; }
        public bool OffersIngredientRecipe(GoalRequirement row, bool pickupMarked)
        {
            return row != null && row.ToCraft > 0 && (!pickupMarked || !row.HasRemoteStock) &&
                CanTrackGoalIngredientRecipe(row) && GetGoalIngredientRecipe(row) != null;
        }
        GoalProgress IngredientParent(GoalRequirement row)
        {
            var progress = GoalProgress;
            if (row == null || row.pickup || row.uncertain || progress == null) return null;
            if (progress.rows.Contains(row)) return progress;
            var parent = progress.stepParent ?? progress.step;
            return parent != null && parent.rows.Contains(row) ? parent : null;
        }
        public RecipeDefinition GetGoalIngredientRecipe(GoalRequirement row)
        {
            if (row == null || goalIndex == null || row.uncertain || row.pickup) return null;
            var current = ui.browser.page;
            var options = row.accepted.SelectMany(goalIndex.Options).Distinct().Where(recipe =>
                !recipe.building && (!recipe.uncertain || recipe.stationCostOnly) && recipe.output.Any(output =>
                    row.accepted.Contains(output.id) && output.count > 0 && !output.uncertain &&
                    string.IsNullOrEmpty(output.quantityRule)));
            var page = new KeeperRecipes.Page
            {
                item = row.item,
                preferExact = true,
                recipe = row.accepted.Contains(current.item) ? current.recipe : null
            };
            return KeeperRecipes.Selected(options, page);
        }
        public void ToggleGoalIngredientRecipe(GoalRequirement row)
        {
            var goal = ActiveGoal;
            if (!CanChangeGoal || goal == null || goal.task != null) return;
            var parent = IngredientParent(row);
            if (parent == null) return;
            bool root = parent == GoalProgress;
            if (goal.HasStep() && root && row.accepted.Contains(goal.HasStepParent() ? goal.stepParentItem : goal.stepItem))
            {
                var overview = ui.goalOverviewId;
                ClearGoalStep();
                ui.goalOverviewId = overview;
                return;
            }
            if (goal.HasStepParent() && !root && row.accepted.Contains(goal.stepItem))
            {
                ClearGoalStep(true);
                return;
            }
            if (row.ToCraft <= 0 || row.ToCraft > 1000000) return;
            var recipe = GetGoalIngredientRecipe(row);
            if (recipe == null) return;
            var output = recipe.output.Where(part => row.accepted.Contains(part.id) &&
                part.count > 0 && !part.uncertain && string.IsNullOrEmpty(part.quantityRule))
                .OrderByDescending(part => part.id == row.item).First();
            var previousOverview = ui.goalOverviewId;
            TrackGoalStep(output.id, recipe.id, (int)row.ToCraft,
                root ? null : parent.title, root ? null : parent.recipe,
                root ? 0 : (int)Math.Min(1000000, parent.StepQuantity));
            ui.goalOverviewId = previousOverview;
        }
        public void SaveGoalHud() { GoalHud.Normalize(); ui.settingsDirty = true; FlushUserState(); }
        public string MarkedGoalStation
        {
            get
            {
                var progress = GoalProgress;
                var goal = ActiveGoal;
                return goal != null && HasGoalStation(progress, goal.markedStationId) ? goal.markedStationId : null;
            }
        }
        static bool HasGoalStation(GoalProgress progress, string stationId)
        {
            return !string.IsNullOrEmpty(stationId) && progress != null &&
                ((progress.canMarkStation && progress.craftStation.id == stationId) ||
                 (progress.focusedStep != null && progress.focusedStep.canMarkStation && progress.focusedStep.craftStation.id == stationId) ||
                 (progress.stepParent != null && progress.stepParent.canMarkStation && progress.stepParent.craftStation.id == stationId));
        }
        public void ToggleGoalStation(string stationId)
        {
            var progress = GoalProgress;
            var goal = ActiveGoal;
            if (!CanChangeGoal || goal == null || !HasGoalStation(progress, stationId)) return;
            goal.markedStationId = goal.markedStationId == stationId ? null : stationId;
            Commit();
        }
        public void OpenGoals()
        {
            var goal = ActiveGoal;
            ui.goalPageId = goal != null && goal.task == null ? goal.id : null;
            OpenTab(NotebookTab.Now);
            GoalsExpanded = true;
        }
        public void OpenGoalOrigin()
        {
            var goal = ActiveGoal;
            if (goal == null) return;
            Visible = true;
            if (goal.task == null)
            {
                SelectItem(goal.item, null, goal.recipe);
                ui.browser.page.stepGoalId = goal.id;
                ui.browser.page.stepQuantity = goal.quantity;
                ui.returnGoal = true;
            }
            else { ShowTask(goal.task); ActiveTab = NotebookTab.Quests; }
        }
        public void OpenTrackedRecipe()
        {
            var goal = ActiveGoal;
            var step = ViewedGoalRecipe;
            if (goal == null || step == null || string.IsNullOrEmpty(step.recipe)) return;
            SelectItem(step.title, null, step.recipe);
            ui.returnGoal = true;
            ui.browser.page.stepGoalId = goal.id;
            ui.browser.page.stepQuantity = (int)Math.Min(int.MaxValue, step.StepQuantity);
            if (goal.HasStepParent() && goal.stepItem == step.title && goal.stepRecipe == step.recipe)
            {
                ui.browser.page.stepParentItem = goal.stepParentItem;
                ui.browser.page.stepParentRecipe = goal.stepParentRecipe;
                ui.browser.page.stepParentQuantity = goal.stepParentQuantity;
            }
        }
        static GoalRequirement FindStockIngredient(GoalProgress recipe, string item, string[] accepted)
        {
            return recipe == null ? null : recipe.rows.FirstOrDefault(row => row.item == item && !row.pickup && !row.uncertain &&
                (accepted == null || (row.accepted.Length == accepted.Length && row.accepted.All(accepted.Contains))));
        }
        public GoalRequirement GoalStockRequirement(out bool rootIngredient)
        {
            rootIngredient = false;
            var origin = ui.goalStock;
            var goal = ActiveGoal;
            var progress = GoalProgress;
            if (origin == null || origin.budget || ui.stockReturnTab != NotebookTab.Now || goal == null || goal.id != origin.goalId || progress == null)
                return null;
            foreach (var candidate in new[] { progress, progress.stepParent, progress.step })
            {
                if (candidate == null || candidate.title != origin.recipeItem || candidate.recipe != origin.recipe) continue;
                var row = FindStockIngredient(candidate, origin.item, origin.accepted);
                if (row != null) rootIngredient = candidate == progress;
                return row;
            }
            return null;
        }
        public void OpenGoalItem(string item, bool stock, string[] accepted = null, int craft = 0, GoalProgress parent = null)
        {
            Visible = true;
            var goal = ActiveGoal;
            if (stock && accepted != null && accepted.Length > 1)
                ((IRecipesPanelState)this).OpenMaterialStock(new ItemAmount { id = item, count = 1, acceptedItems = accepted.ToList() });
            else if (stock) ((IRecipesPanelState)this).OpenStock(item);
            else
            {
                SelectItem(item);
                ui.returnGoal = goal != null;
                var progress = GoalProgress;
                bool deepest = parent != null && IsDeepestGoalRecipe(goal, parent.title);
                if (goal != null && goal.task == null && !deepest && craft > 0)
                {
                    ui.browser.page.stepGoalId = goal.id;
                    ui.browser.page.stepQuantity = craft;
                    if (parent != null && parent != progress && parent.remaining > 0 && !string.IsNullOrEmpty(parent.recipe))
                    {
                        ui.browser.page.stepParentItem = parent.title;
                        ui.browser.page.stepParentRecipe = parent.recipe;
                        ui.browser.page.stepParentQuantity = (int)Math.Min(int.MaxValue, parent.remaining);
                    }
                }
            }
            if (stock && goal != null && goal.task == null)
            {
                ui.stockReturnTab = NotebookTab.Now;
                var recipe = parent ?? (IsGoalStepOpen ? ViewedGoalRecipe : GoalProgress);
                var row = FindStockIngredient(recipe, item, accepted);
                if (row != null)
                    ui.goalStock = new KeeperPlanState.GoalStockOrigin
                    {
                        goalId = goal.id, item = item, recipeItem = recipe.title, recipe = recipe.recipe, accepted = row.accepted
                    };
            }
        }
    }
}
