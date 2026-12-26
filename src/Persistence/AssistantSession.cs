using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Localization;
using Newtonsoft.Json;
using KeeperAssistantMod.Core;
using System.Globalization;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.Persistence
{
    public sealed partial class AssistantSession : INowPanelState, IQuestPanelState, IRecipesPanelState, IInventoryPanelState, IErrandsPanelState
    {

        readonly KeeperPlanState.Session ui;
        readonly KeeperPersistence persistence;
        bool settingsLoaded;
        readonly Func<string> language;
        readonly QuestGuideService questGuide;
        string T(string key) { return ModText.Get(key, language()); }
        public bool CanBindLegacy;
        public string IdentityError
        {
            get; private set;
        }
        public KeeperPlanState.Document UnboundDocument = new KeeperPlanState.Document();
        string feedback, feedbackContext;
        double feedbackUntil;
        bool feedbackError;
        public int ActiveTab
        {
            get
            {
                return ui.settings.activeTab;
            }
            set
            {
                if (ui.settings.activeTab == value) return;
                ui.settings.activeTab = value;
                ui.settingsDirty = true;
                FlushUserState();
            }
        }
        public bool Visible
        {
            get
            {
                return ui.settings.visible;
            }
            set
            {
                if (ui.settings.visible == value) return;
                ui.settings.visible = value;
                ui.settingsDirty = true;
                FlushUserState();
            }
        }
        void OpenTab(int tab)
        {
            if (ui.settings.visible && ui.settings.activeTab == tab) return;
            ui.settings.visible = true;
            ui.settings.activeTab = tab;
            ui.settingsDirty = true;
            FlushUserState();
        }
        public IReadOnlyDictionary<string, int> CraftCounts { get { return Document.craftCounts; } }
        public KeeperPlanState.Document Document
        {
            get
            {
                return ui.saveDocument ?? UnboundDocument;
            }
        }
        string IErrandsPanelState.ErrandSaveKey { get { return CanChangeGoal ? ui.activeSaveKey : null; } }
        IReadOnlyList<ErrandKit> IErrandsPanelState.ErrandKits { get { return Document.errandKits; } }

        string IErrandsPanelState.SaveErrandKit(string expectedSaveKey, ErrandKit kit)
        {
            if (!CanChangeGoal || expectedSaveKey != ui.activeSaveKey || kit == null || !kit.IsValid()) return null;
            var kits = Document.errandKits;
            int position = kit.id == null || kits == null ? -1 : kits.FindIndex(value => value.id == kit.id);
            if (kit.id != null && position < 0) return null;
            string name = kit.name.Trim();
            if (kits != null && kits.Any(value => value.id != kit.id &&
                string.Equals(value.name, name, StringComparison.OrdinalIgnoreCase))) return null;
            var stored = kit.Copy();
            stored.name = name;
            if (position < 0)
            {
                if (kits == null) Document.errandKits = kits = new List<ErrandKit>();
                stored.id = Guid.NewGuid().ToString("N");
                kits.Add(stored);
            }
            else kits[position] = stored;
            Commit();
            return stored.id;
        }
        public KeeperPlanState.ListView CurrentList
        {
            get
            {
                if (ActiveTab == NotebookTab.Now)
                {
                    if (ui.goalPageId == null || ui.goalPageId != Document.activeResourceGoal) return ui.now;
                    if (!IsGoalStepOpen) return ui.goalCard;
                    return ui.goalParentOpen ? ui.goalParent : ui.goalStep;
                }
                return ActiveTab == NotebookTab.Quests ? (ui.expandedTask == null ? QuestList : ui.taskCard) : ActiveTab == NotebookTab.Recipes ? ui.craft : ui.stock;
            }
        }
        static double Now
        {
            get
            {
                return (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency;
            }
        }
        void Notify(string message, bool failed, string context)
        {
            feedback = message;
            feedbackError = failed;
            feedbackContext = context;
            feedbackUntil = Now + 5;
        }
        public void Commit()
        {
            if (ui.saveDocument == null || string.IsNullOrEmpty(ui.activeSaveKey))
            {
                Notify("session.noWorld", true, "plan");
                return;
            }
            Document.revision++;
            ui.documentDirty = true;
            FlushUserState();
        }
        public void FlushUserState()
        {
            if (persistence == null || !settingsLoaded)
                return;
            if (ui.legacyPayload != null && ui.activeSaveKey != null)
            {
                if (!persistence.RecoverLegacy(ui.legacyPayload))
                    return;
                ui.legacyPayload = null;
            }
            if (ui.documentDirty && ui.saveDocument != null && ui.activeSaveKey != null && persistence.Save(ui.saveDocument))
                ui.documentDirty = false;
            if (ui.settingsDirty && persistence.SaveSettings(ui.settings))
                ui.settingsDirty = false;
            ui.documentBlocked = persistence.DocumentBlocked;
            ui.settingsBlocked = persistence.SettingsBlocked;
        }
        public void BindWorld(bool started, string folder, string slot, int seed)
        {
            ClearGoalSnapshot();
            LoadSettingsOnce();
            if (!started)
            {
                CanBindLegacy = false;
                IdentityError = null;
                return;
            }
            if (string.IsNullOrWhiteSpace(slot))
            {
                IdentityError = T("session.noSlot");
                return;
            }
            string address = KeeperPersistence.Address(folder, slot);
            string key = address + ":" + seed.ToString(CultureInfo.InvariantCulture);
            IdentityError = null;
            if (ui.activeSaveKey == key && ui.saveDocument != null)
            {
                persistence.DocumentBlocked = ui.documentBlocked;
                if (ui.documentBlocked)
                    persistence.BlockedAddresses.Add(address);
                if (persistence.ArchivedPlan == null)
                    persistence.FindArchive(address);
                FlushUserState();
                return;
            }
            PreserveDirtyWorld();
            var loaded = LoadWorldDocument(address, slot, seed);
            if (ui.activeSaveKey == null && ui.legacyPayload != null && CanBindLegacy && ui.saveDocument != null && !persistence.DocumentBlocked)
            {
                loaded = ui.saveDocument;
                loaded.saveAddressHash = address;
                loaded.slotLabel = slot;
                loaded.dungeonSeed = seed;
                ui.documentDirty = true;
            }
            else
            {
                if (ui.legacyPayload != null && ui.activeSaveKey == null)
                {
                    UnboundDocument = ui.saveDocument ?? UnboundDocument;
                    ui.unboundDocument = UnboundDocument;
                    ui.notice = T("session.legacySeparate");
                }
                KeeperPlanState.ClearTransient(ui);
            }
            ui.activeSaveKey = key;
            ui.saveDocument = loaded;
            ui.loadedDocumentRevision = loaded.revision;
            ui.documentBlocked = persistence.DocumentBlocked;
            if (loaded.expanded.Count > 0)
            {
                ui.expandedTask = loaded.expanded.Last();
                loaded.expanded.Clear();
                ui.documentDirty = true;
            }
            FlushUserState();
        }
        void LoadSettingsOnce()
        {
            if (settingsLoaded)
                return;
            var disk = persistence.LoadSettings();
            if (!hasHandoff)
                ui.settings = disk;
            ui.unboundDocument = ui.unboundDocument ?? persistence.FindUnbound();
            UnboundDocument = ui.unboundDocument ?? UnboundDocument;
            settingsLoaded = true;
        }

        void PreserveDirtyWorld()
        {
            if (ui.activeSaveKey != null && ui.saveDocument != null && ui.documentDirty)
            {
                FlushUserState();
                if (ui.documentDirty)
                    ui.pendingDocuments.Add(KeeperPlanState.Copy(ui.saveDocument));
            }
        }

        KeeperPlanState.Document LoadWorldDocument(string address, string slot, int seed)
        {
            var loaded = persistence.Load(address, slot, seed);
            var pending = ui.pendingDocuments.LastOrDefault(d => d.saveAddressHash == address && d.dungeonSeed == seed);
            if (pending != null)
            {
                loaded = pending;
                ui.pendingDocuments.RemoveAll(d => d.saveAddressHash == address && d.dungeonSeed == seed);
                ui.documentDirty = true;
            }
            else
                ui.documentDirty = persistence.NeedsInitialSave;
            return loaded;
        }

        public void SelectItem(string item, string taskId = null, string recipeId = null)
        {
            ui.stockRecipeReturns.Clear();
            ui.returnGoal = false;
            ui.browser.Open(item, false);
            ui.browser.page.recipe = recipeId;
            ui.browser.page.preferExact = taskId == null;
            if (taskId != null)
                ui.returnTaskId = taskId;
            else
                ui.returnTaskId = null;
            ActiveTab = NotebookTab.Recipes;
            ui.craft.query = "";
            ui.craft.y = 0;
        }
        internal static KeeperRecipes.Page.Section InspectSection(string method, bool hasBuyer, bool hasUses, bool canCraft)
        {
            if (method != null) return KeeperRecipes.Page.Section.Craft;
            if (hasBuyer) return KeeperRecipes.Page.Section.Sale;
            if (hasUses) return KeeperRecipes.Page.Section.Uses;
            return canCraft ? KeeperRecipes.Page.Section.Craft : KeeperRecipes.Page.Section.Default;
        }

        internal void InspectItem(string item, string recipe, KeeperRecipes.Page.Section section)
        {
            SelectItem(item, null, recipe);
            ui.recipeMethodsOpen = false;
            if (section == KeeperRecipes.Page.Section.Default)
            {
                OpenStock(item);
                ui.stockReturnTab = -1;
            }
            else ui.browser.page.section = section;
            Visible = true;
        }

        public void OpenTask(TaskInfo task)
        {
            ActiveTab = NotebookTab.Quests;
            string key = QuestGuideService.CardKey(task);
            Document.focusedTask = key;
            ShowTask(key);
            Commit();
        }
        void ShowTask(string id)
        {
            if (questGuide.SameCard(ui.expandedTask, id, goalSnapshot))
                return;
            ui.expandedTask = id;
            ui.taskHistory = ui.taskSpoilers = null;
            ui.questNeedsOpen = false;
            ui.preferFences = false;
            ui.taskCard = new KeeperPlanState.ListView();
        }
        public void ReturnTask(IGameSnapshotView snapshot)
        {
            var task = VisibleReturnTask(snapshot);
            if (task != null)
                OpenTask(task);
            else BrowseTasks();
        }
        TaskInfo VisibleReturnTask(IGameSnapshotView snapshot)
        {
            return questGuide.CardTask(ui.returnTaskId, snapshot);
        }
        public string ReturnTaskTitle(IGameSnapshotView snapshot)
        {
            var task = VisibleReturnTask(snapshot);
            return task == null ? null : questGuide.CurrentTaskTitle(task, snapshot).TrimEnd(' ', '.');
        }
        public void OpenStock(string item, string taskId = null)
        {
            ui.goalStock = null;
            ui.stockReturnTab = ActiveTab;
            if (taskId != null)
                ui.returnTaskId = taskId;
            ui.expandedStock = item;
            ui.exactStockFilter = item;
            ui.stockAcceptedItems = null;
            ui.stock.query = "";
            ActiveTab = NotebookTab.Inventory;
            ui.stock.y = 0;
            ui.stock.limit = 60;
        }
        public void OpenMaterialStock(ItemAmount material)
        {
            OpenStock(material.id);
            ui.stockAcceptedItems = material.acceptedItems != null && material.acceptedItems.Count > 0
                ? material.acceptedItems.Distinct().ToList() : null;
        }
        public void OpenStockItem(string item)
        {
            if (string.IsNullOrEmpty(item)) return;
            ui.stockRecipeReturns.Add(new KeeperPlanState.StockRecipeReturn
            {
                stock = ui.stock, exact = ui.exactStockFilter, expanded = ui.expandedStock,
                accepted = ui.stockAcceptedItems, returnTab = ui.stockReturnTab, returnTask = ui.returnTaskId, goalStock = ui.goalStock,
                browser = ui.browser, craft = ui.craft, methodsOpen = ui.recipeMethodsOpen, returnGoal = ui.returnGoal
            });
            // Isolate both lists so collecting from a different container cannot overwrite the origin.
            ui.stock = new KeeperPlanState.ListView { query = ui.stock.query, x = ui.stock.x, y = ui.stock.y, limit = ui.stock.limit };
            ui.returnGoal = false;
            ui.browser = new KeeperRecipes.Browser();
            ui.browser.Open(item, false);
            ui.browser.page.stockOrigin = true;
            ui.craft = new KeeperPlanState.ListView { limit = 16 };
            ui.recipeMethodsOpen = false;
            ui.returnTaskId = null;
            ActiveTab = NotebookTab.Recipes;
        }
        public void ViewItemStock(string item)
        {
            if (string.IsNullOrEmpty(item)) return;
            if (ui.browser.page.stockOrigin) OpenStock(item);
            else OpenMaterialStock(new ItemAmount
            {
                id = item,
                acceptedItems = KeeperRecipes.FamilyItems(item).ToList()
            });
        }
        bool IRecipesPanelState.HasReturnStock { get { return ui.stockRecipeReturns.Count > 0; } }
        bool IRecipesPanelState.HasReturnGoal { get { return ui.returnGoal; } }
        void RestoreStockOrigin()
        {
            int last = ui.stockRecipeReturns.Count - 1;
            var origin = ui.stockRecipeReturns[last];
            ui.stockRecipeReturns.RemoveAt(last);
            ui.stock = origin.stock;
            ui.exactStockFilter = origin.exact;
            ui.expandedStock = origin.expanded;
            ui.stockAcceptedItems = origin.accepted;
            ui.goalStock = origin.goalStock;
            ui.stockReturnTab = origin.returnTab;
            ui.returnTaskId = origin.returnTask;
            ui.browser = origin.browser;
            ui.craft = origin.craft;
            ui.recipeMethodsOpen = origin.methodsOpen;
            ui.returnGoal = origin.returnGoal;
            ActiveTab = NotebookTab.Inventory;
        }
        readonly bool hasHandoff;
        public bool HasHandoff
        {
            get
            {
                return hasHandoff;
            }
        }
        public KeeperPlanState.Session State
        {
            get
            {
                return ui;
            }
        }
        public KeeperPersistence Persistence
        {
            get
            {
                return persistence;
            }
        }
        public string Feedback
        {
            get
            {
                return feedback == null ? null : T(feedback);
            }
        }
        public bool FeedbackError
        {
            get
            {
                return feedbackError;
            }
        }
        public bool HasFeedback(string context)
        {
            return feedbackContext == context && feedback != null && (feedbackError || Now < feedbackUntil);
        }
        public AssistantSession(string root, string handoff, bool continuousLegacyGame = false, Func<string> language = null,
            QuestGuideService questGuide = null)
        {
            this.language = language ?? (() => "ru");
            this.questGuide = questGuide ?? new QuestGuideService(id => id);
            persistence = new KeeperPersistence(root, this.language);
            hasHandoff = !string.IsNullOrEmpty(handoff);
            ui = KeeperPlanState.Decode(handoff);
            CanBindLegacy = ui.legacyPayload != null && continuousLegacyGame;
        }
        public string Capture()
        {
            return JsonConvert.SerializeObject(ui);
        }

        KeeperPlanState.ListView IQuestPanelState.List
        {
            get
            {
                return QuestList;
            }
        }
        KeeperPlanState.ListView QuestList { get { return ui.questCharacter == null ? ui.tasks : ui.npcTasks; } }
        bool IQuestPanelState.CompletedTasks
        {
            get { return ui.questCharacter == null ? ui.completedTasks : ui.npcCompletedTasks; }
            set { if (ui.questCharacter == null) ui.completedTasks = value; else ui.npcCompletedTasks = value; }
        }
        string IQuestPanelState.QuestCharacter { get { return ui.questCharacter; } }
        void IQuestPanelState.ClearQuestCharacter() { ui.questCharacter = null; }
        public void BrowseCharacterTasks(string npc, IGameSnapshotView snapshot)
        {
            ShowTask(null);
            if (ui.questCharacter != npc)
            {
                ui.questCharacter = npc;
                ui.npcTasks = new KeeperPlanState.ListView { limit = 16 };
                ui.npcCompletedTasks = !questGuide.CharacterTasks(npc, snapshot).Any(t => questGuide.IsActive(t, snapshot));
            }
            OpenTab(NotebookTab.Quests);
        }
        KeeperPlanState.ListView IQuestPanelState.CardScroll { get { return ui.taskCard; } }
        bool IQuestPanelState.NeedsOpen
        {
            get { return ui.questNeedsOpen; }
            set { ui.questNeedsOpen = value; }
        }
        public string QuestMethod(string task)
        {
            string method;
            return ui.questMethods.TryGetValue(task, out method) ||
                ui.questMethods.TryGetValue(QuestGuideService.TaskId(task), out method) ? method : null;
        }
        public void ChooseQuestMethod(string task, string method)
        {
            ui.questMethods[task] = method;
        }
        KeeperPlanState.ListView IRecipesPanelState.List
        {
            get
            {
                return ui.craft;
            }
        }
        KeeperPlanState.ListView IInventoryPanelState.List
        {
            get
            {
                return ui.stock;
            }
        }
        bool IQuestPanelState.OnlyFavorites
        {
            get
            {
                return ui.questCharacter == null && ui.onlyFavorites;
            }
            set
            {
                if (ui.questCharacter != null) return;
                ui.onlyFavorites = value;
                QuestList.y = 0;
            }
        }
        string IQuestPanelState.ExpandedTask
        {
            get
            {
                return ui.expandedTask;
            }
        }
        string IQuestPanelState.TaskHistory
        {
            get
            {
                return ui.taskHistory;
            }
        }
        string IQuestPanelState.TaskSpoilers
        {
            get
            {
                return ui.taskSpoilers;
            }
        }
        KeeperRecipes.Browser IRecipesPanelState.Browser
        {
            get
            {
                return ui.browser;
            }
        }
        public KeeperPlanState.Marker MarkedRecipeStation { get { return Document.markedRecipeStation; } }
        public void ToggleRecipeStation(StationLocation station)
        {
            if (!CanChangeGoal) return;
            var next = KeeperPlanState.Marker.ToggleStation(Document.markedRecipeStation, station);
            if (ReferenceEquals(next, Document.markedRecipeStation)) return;
            Document.markedRecipeStation = next;
            Commit();
        }
        bool IRecipesPanelState.MethodsOpen
        {
            get
            {
                return ui.recipeMethodsOpen;
            }
            set
            {
                ui.recipeMethodsOpen = value;
            }
        }
        bool IRecipesPanelState.HasReturnTask
        {
            get
            {
                return ui.returnTaskId != null;
            }
        }
        int IInventoryPanelState.ReturnTab
        {
            get
            {
                return ui.stockReturnTab;
            }
        }
        bool IInventoryPanelState.HasReturnTask
        {
            get { return ui.returnTaskId != null; }
        }
        string IInventoryPanelState.ExactFilter
        {
            get
            {
                return ui.exactStockFilter;
            }
        }
        IEnumerable<string> IInventoryPanelState.AcceptedItems
        {
            get { return ui.stockAcceptedItems; }
        }
        string IInventoryPanelState.ExpandedItem
        {
            get
            {
                return ui.expandedStock;
            }
        }

        public bool IsFavorite(string task)
        {
            return Document.resourceGoals.Any(g => questGuide.SameCard(g.task, task, goalSnapshot));
        }
        public int FavoriteOrder(string task)
        {
            return Document.resourceGoals.Where(g => g.task != null).ToList()
                .FindIndex(g => questGuide.SameCard(g.task, task, goalSnapshot));
        }
        public void BrowseTasks()
        {
            ShowTask(null);
            ui.questCharacter = null;
            ui.tasks.query = "";
            ui.onlyFavorites = false;
            ui.completedTasks = false;
            ui.tasks.y = 0;
            ActiveTab = NotebookTab.Quests;
        }
        void IQuestPanelState.ToggleFavorite(string task)
        {
            var goal = Document.resourceGoals.FirstOrDefault(g => questGuide.SameCard(g.task, task, goalSnapshot));
            if (goal == null) PinQuest(task);
            else RemoveGoal(goal.id);
        }
        void IQuestPanelState.ToggleTask(string task)
        {
            ShowTask(questGuide.SameCard(ui.expandedTask, task, goalSnapshot) ? null : task);
        }
        void IQuestPanelState.ToggleTaskHistory(string task)
        {
            ui.taskHistory = ui.taskHistory == task ? null : task;
        }
        void IQuestPanelState.ToggleTaskSpoilers(string task)
        {
            ui.taskSpoilers = ui.taskSpoilers == task ? null : task;
        }
        void IRecipesPanelState.SearchRecipes(string query)
        {
            ui.craft.query = query;
            ui.craft.limit = 16;
            ui.craft.y = 0;
            ui.browser.Search();
            ui.returnTaskId = null;
            ui.returnGoal = false;
            ui.recipeMethodsOpen = false;
        }
        void IRecipesPanelState.OpenRecipe(string item, bool child, int quantity,
            string parentItem, string parentRecipe, int parentQuantity)
        {
            string stepGoalId = ui.browser.page.stepGoalId;
            if (child)
            {
                ui.browser.page.scrollY = ui.craft.y / ui.settings.panelScale;
                ui.browser.page.methodsOpen = ui.recipeMethodsOpen;
            }
            bool fromSearch = ui.browser.page.item == null;
            ui.browser.Open(item, child);
            if (fromSearch) ui.browser.searchScrollY = ui.craft.y / ui.settings.panelScale;
            if (child && !string.IsNullOrEmpty(stepGoalId) && quantity > 0 &&
                !IsDeepestGoalRecipe(ActiveGoal, parentItem))
            {
                // Keep the original goal and the scaled requirement while diving into ingredients.
                ui.browser.page.stepGoalId = stepGoalId;
                ui.browser.page.stepQuantity = quantity;
                ui.browser.page.stepParentItem = parentItem;
                ui.browser.page.stepParentRecipe = parentRecipe;
                ui.browser.page.stepParentQuantity = parentQuantity;
                ui.returnGoal = true;
            }
            ui.recipeMethodsOpen = false;
            ui.craft.y = 0;
        }
        void IRecipesPanelState.BackRecipe(IGameSnapshotView snapshot)
        {
            if (!ui.browser.page.graph && ui.browser.history.Count == 0 && ui.stockRecipeReturns.Count > 0)
            {
                RestoreStockOrigin();
                return;
            }
            if (!ui.browser.page.graph && ui.browser.history.Count == 0 && ui.returnTaskId != null)
            {
                ReturnTask(snapshot);
                return;
            }
            if (!ui.browser.page.graph && ui.browser.history.Count == 0 && ui.returnGoal)
            {
                ui.returnGoal = false;
                OpenGoals();
                return;
            }
            bool returningToParent = !ui.browser.page.graph && ui.browser.history.Count > 0;
            ui.browser.Back();
            ui.recipeMethodsOpen = returningToParent && ui.browser.page.methodsOpen;
            float position = returningToParent ? ui.browser.page.scrollY
                : ui.browser.page.item == null ? ui.browser.searchScrollY : 0;
            ui.craft.y = position * ui.settings.panelScale;
        }
        void IInventoryPanelState.BackFromStock(IGameSnapshotView snapshot)
        {
            if (ui.stockReturnTab < 0)
                return;
            bool budget = FromBudget;
            int destination = ui.stockReturnTab;
            ui.stockReturnTab = -1;
            ui.goalStock = null;
            if (budget) OpenGoalList();
            else if (destination == NotebookTab.Now) OpenGoals();
            else if (destination == NotebookTab.Quests && ui.returnTaskId != null && VisibleReturnTask(snapshot) == null)
                BrowseTasks();
            else
                ActiveTab = destination;
        }
        void IInventoryPanelState.SearchStock(string query)
        {
            if (!FromBudget) ui.goalStock = null;
            ui.stock.query = query;
            ui.exactStockFilter = ui.expandedStock = null;
            ui.stockAcceptedItems = null;
            ui.stock.limit = 60;
            ui.stock.y = 0;
        }
        void IInventoryPanelState.ToggleStockItem(string item)
        {
            ui.expandedStock = ui.expandedStock == item ? null : item;
        }
        internal bool HasOpenedStorage(string uniqueId)
        {
            if (string.IsNullOrEmpty(uniqueId) || ui.saveDocument == null || ui.activeSaveKey == null || IdentityError != null)
                return false;
            KeeperPlanState.StorageMeta meta;
            // Earlier versions allowed renaming only from the actual chest window.
            return Document.storageMeta.byUniqueId.TryGetValue(uniqueId, out meta) && meta != null &&
                (meta.opened || !string.IsNullOrWhiteSpace(meta.customName));
        }

        internal bool RecordStorageOpen(string uniqueId)
        {
            long id;
            if (IdentityError != null || ui.activeSaveKey == null || ui.saveDocument == null || ui.documentBlocked ||
                !long.TryParse(uniqueId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return false;
            KeeperPlanState.StorageMeta meta;
            if (!Document.storageMeta.byUniqueId.TryGetValue(uniqueId, out meta) || meta == null)
                Document.storageMeta.byUniqueId[uniqueId] = meta = new KeeperPlanState.StorageMeta();
            if (meta.opened) return false;
            meta.opened = true;
            Commit();
            return true;
        }

        public string StorageName(string uniqueId)
        {
            if (string.IsNullOrEmpty(uniqueId)) return null;
            KeeperPlanState.StorageMeta meta;
            return Document.storageMeta.byUniqueId.TryGetValue(uniqueId, out meta) && meta != null ? meta.customName : null;
        }
        public bool RenameStorage(string uniqueId, string name)
        {
            long id;
            if (IdentityError != null || ui.activeSaveKey == null || ui.saveDocument == null || ui.documentBlocked
                || !long.TryParse(uniqueId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return false;
            name = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (name.Length > 48) name = name.Substring(0, 48);
            if (StorageName(uniqueId) == (name.Length == 0 ? null : name)) return true;
            KeeperPlanState.StorageMeta meta;
            if (!Document.storageMeta.byUniqueId.TryGetValue(uniqueId, out meta) || meta == null)
                Document.storageMeta.byUniqueId[uniqueId] = meta = new KeeperPlanState.StorageMeta();
            meta.customName = name.Length == 0 ? null : name;
            // Names and item labels have separate lifetimes, including reset.
            if (!meta.opened && meta.customName == null && meta.itemLabels != null && meta.itemLabels.Count == 0)
                Document.storageMeta.byUniqueId.Remove(uniqueId);
            Commit();
            return true;
        }
        bool IsMarked(Store store)
        {
            return Document.markedContainer != null && Document.markedContainer.id == store.id && Document.markedContainer.objId == store.objId;
        }
        public bool CompleteStoragePickup(KeeperPlanState.Marker expected, string saveKey, string storageId,
            string objectId, string item, long moved)
        {
            if (IdentityError != null || ui.activeSaveKey == null || ui.saveDocument == null || ui.documentBlocked
                || saveKey != ui.activeSaveKey || expected == null || !ReferenceEquals(expected, Document.markedContainer)
                || expected.id != storageId || expected.objId != objectId || moved <= 0 || string.IsNullOrEmpty(item)
                || (expected.item ?? ui.expandedStock) != item) return false;
            Document.markedContainer = null;
            Commit();
            return true;
        }
        bool IStorageMarkerState.IsMarked(Store store)
        {
            return IsMarked(store);
        }
        bool IInventoryPanelState.MarkedContainerUnavailable(IGameSnapshotView snapshot)
        {
            return Document.markedContainer != null && !snapshot.Stores.Any(IsMarked);
        }
        void IStorageMarkerState.ToggleMarker(Store store, bool wholeContainer)
        {
            Document.markedContainer = IsMarked(store) ? null : new KeeperPlanState.Marker
            {
                // Null legacy markers follow the expanded item. An explicit empty item marks only the container.
                item = wholeContainer ? string.Empty : ui.expandedStock,
                id = store.id,
                objId = store.objId,
                name = store.name,
                zone = store.zone,
                x = store.x,
                y = store.y,
                z = store.z
            };
            Commit();
        }

    }
}
