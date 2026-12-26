using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        enum ErrandPage { None, Draft, Source, Destination, Items, Kits, Approach, Garden, GardenDestination, Order }
        const int ErrandListPage = 8;

        sealed class ErrandInput
        {
            public string Item, Amount, Reserve;
        }

        readonly List<ErrandInput> errandLines = new List<ErrandInput>();
        ErrandPage errandPage, errandKitsBack;
        KeeperRecipes.Page errandOrigin;
        object errandWorld;
        Action errandReturn;
        string errandBackKey;
        float errandOriginScroll, errandDraftScroll;
        long? errandSource, errandDestination;
        bool errandRestock, errandSaving, errandSaved, errandSaveFailed, errandFromKits;
        bool errandAllowMine, errandAllowCraft, errandShowProduction, errandInputDirty;
        bool errandOfferMine, errandOfferCraft, errandUseContainer;
        internal Action ReturnToGame;
        string errandSaveKey, errandKitId, errandKitName, errandSearch = "";
        int errandLimit;
        SnapshotInventory errandInventory;
        List<ErrandPlaceChoice> errandChests;
        ErrandStockContext errandStock;
        readonly HashSet<long> errandSimilarChests = new HashSet<long>();
        string[] errandItems;
        string errandItemQuery, errandItemLanguage;
        SnapshotInventory errandItemInventory;
        int errandItemGeneration;
        bool errandNumbersInvalid, errandCanPreview, errandReviewed, errandShowingReply;
        AgentErrandRequest errandInputRequest, errandReviewedRequest;
        AgentCraftStatus errandReply, errandPlan;

        internal bool CanOpenErrand
        {
            get { return AgentCraft != null && AgentCraft.SupportsErrands && !AgentCraft.Status.IsBusy; }
        }

        internal bool ShowingErrand { get { return errandPage != ErrandPage.None; } }
        bool ShowErrandEntry { get { return agentAvailable && agentStatus != null && agentStatus.errands && !agentStatus.IsBusy; } }
        bool ShowApproach { get { return agentAvailable && agentStatus != null && agentStatus.errands && agentStatus.supportsApproach; } }

        void SampleErrandContext()
        {
            if (Event.current.type != EventType.Layout || !ShowingErrand) return;
            bool garden = errandPage == ErrandPage.Garden || errandPage == ErrandPage.GardenDestination ||
                errandPage == ErrandPage.Order && AgentCraft != null && AgentCraft.Status != null && AgentCraft.Status.IsGarden;
            if (AgentCraft == null || !AgentCraft.Available ||
                AgentCraft.Status != null && (garden ? !AgentCraft.SupportsGarden : !AgentCraft.SupportsErrands) ||
                !ReferenceEquals(AgentCraft.World, errandWorld) || state.Browser.page != errandOrigin)
                CloseErrand(false);
        }

        internal void OpenErrand(string item, Action returnToStock = null, int amount = 1)
        {
            if (!CanOpenErrand || string.IsNullOrEmpty(item)) return;
            if (ShowingErrand) CloseErrand(false);
            BeginErrand(ErrandPage.Draft, returnToStock, "agent.errand.backStock");
            SetErrandDraft(null, null, new[] { new ErrandLine { item = item, amount = amount } }, null, null);
        }

        internal void OpenQuestErrand(ItemAmount[] materials, Action returnToQuest)
        {
            if (!CanOpenErrand || materials == null || materials.Length == 0) return;
            if (ShowingErrand) CloseErrand(false);
            BeginErrand(ErrandPage.Draft, returnToQuest, "agent.errand.backQuest");
            var targets = materials.Select(item => new ErrandLine { item = item.id, amount = item.count }).ToArray();
            SetErrandDraft(null, null, targets, null, null);
        }

        void BeginErrand(ErrandPage screen, Action returnToOrigin = null, string returnLabel = null)
        {
            if (!ShowingErrand)
            {
                errandOrigin = state.Browser.page;
                errandOriginScroll = state.List.y;
                errandWorld = AgentCraft.World;
                errandReturn = returnToOrigin;
                errandBackKey = returnLabel;
                var store = state as IErrandsPanelState;
                errandSaveKey = store == null ? null : store.ErrandSaveKey;
                CloseDraft();
            }
            ChangeErrandPage(screen);
        }

        void SetErrandDraft(long? source, long? destination, ErrandLine[] lines, string kitId, string kitName,
            string approachKind = null, string approachKey = null)
        {
            errandSource = source;
            errandDestination = destination ?? 0;
            errandRestock = errandDestination > 0;
            errandKitId = kitId;
            errandKitName = kitName ?? "";
            SetErrandApproach(approachKind, approachKey);
            errandSaving = errandSaved = errandSaveFailed = false;
            errandLines.Clear();
            foreach (var line in lines)
                errandLines.Add(new ErrandInput { Item = line.item,
                    Amount = line.amount.ToString(CultureInfo.InvariantCulture), Reserve = line.reserve.ToString(CultureInfo.InvariantCulture) });
            ChangeErrandPage(ErrandPage.Draft);
            ClearErrandPlan();
        }

        void ClearErrandPlan()
        {
            errandShowProduction = errandAllowMine = errandAllowCraft = errandOfferMine = errandOfferCraft = errandUseContainer = false;
            InvalidateErrandReview();
        }

        void InvalidateErrandReview()
        {
            errandInputDirty = true;
            errandInputRequest = errandReviewedRequest = null;
            errandReply = errandPlan = null;
            errandSaved = errandSaveFailed = false;
            agentCommandFailed = false;
        }

        void ChangeErrandPage(ErrandPage screen)
        {
            if (errandPage == ErrandPage.Draft) errandDraftScroll = state.List.y;
            errandPage = screen;
            errandSearch = "";
            errandLimit = ErrandListPage;
            state.List.y = 0;
            if (Event.current != null) GUIUtility.keyboardControl = 0;
        }

        void CloseErrand(bool returnToOrigin)
        {
            if (state.Browser.page == errandOrigin) state.List.y = errandOriginScroll;
            Action done = errandReturn;
            errandPage = ErrandPage.None;
            errandOrigin = null;
            errandWorld = null;
            errandReturn = null;
            errandBackKey = null;
            errandFromKits = false;
            errandLines.Clear();
            errandApproachKind = errandApproachKey = null;
            errandApproachTargets = null;
            ClearGardenPlan();
            ClearErrandPlan();
            agentCancelId = null;
            if (returnToOrigin && done != null) done();
        }

        internal void BackErrand()
        {
            if (!ShowingErrand) return;
            if (errandPage == ErrandPage.Source || errandPage == ErrandPage.Destination || errandPage == ErrandPage.Items ||
                errandPage == ErrandPage.Approach)
                OpenErrandDraftFromPicker();
            else if (errandPage == ErrandPage.GardenDestination)
                ChangeErrandPage(ErrandPage.Garden);
            else if (errandPage == ErrandPage.Kits && errandKitsBack == ErrandPage.Draft)
                OpenErrandDraftFromPicker();
            else if (errandPage == ErrandPage.Draft && errandFromKits)
            {
                errandFromKits = false;
                ChangeErrandPage(ErrandPage.Kits);
            }
            else CloseErrand(true);
        }

        void OpenErrandDraftFromPicker()
        {
            ChangeErrandPage(ErrandPage.Draft);
            state.List.y = errandDraftScroll;
        }

        void DrawErrandNavigation()
        {
            bool atOrigin = errandPage == ErrandPage.Order || errandPage == ErrandPage.Garden || errandPage == ErrandPage.Draft && !errandFromKits ||
                errandPage == ErrandPage.Kits && errandKitsBack != ErrandPage.Draft;
            string key = !atOrigin ? "agent.craft.back" : errandReturn != null ? errandBackKey :
                errandOrigin.item == null ? "agent.errand.backCatalog" : "agent.errand.backItem";
            if (Notebook.Button("‹  " + T(key), Style.Back, GUILayout.ExpandWidth(false)))
                DeferUiChange(BackErrand);
            GUILayout.Space(Px(8));
        }

        void DrawErrandEntry(string item, float slot = 26)
        {
            if (DrawCenteredButton(T("agent.errand.open"), RecipeStyle.RowButton, Px(slot), Px(26)))
                DeferUiChange(() => OpenErrand(item));
        }

        IReadOnlyList<ErrandKit> ErrandKits
        {
            get
            {
                var store = state as IErrandsPanelState;
                return store == null ? null : store.ErrandKits;
            }
        }

        void DrawErrandKitEntry(bool fromDraft)
        {
            var kits = ErrandKits;
            if (!ShowErrandEntry || kits == null || kits.Count == 0) return;
            if (Notebook.Button(T("agent.errand.kits"), RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                DeferUiChange(() =>
                {
                    errandKitsBack = fromDraft ? ErrandPage.Draft : ErrandPage.None;
                    BeginErrand(ErrandPage.Kits);
                });
        }

        void OpenErrandOrder()
        {
            if (AgentCraft != null && AgentCraft.Status != null && AgentCraft.Status.CanOpenNotebookOrder)
                BeginErrand(ErrandPage.Order);
        }

        void SampleErrandChests(IGameSnapshotView snapshot)
        {
            if (Event.current.type != EventType.Layout || errandInventory == snapshot.InventoryIndex) return;
            errandInventory = snapshot.InventoryIndex;
            errandChests = new List<ErrandPlaceChoice>();
            var stores = new Dictionary<long, Store>();
            errandSimilarChests.Clear();
            foreach (var store in snapshot.Stores)
            {
                long id;
                if (!long.TryParse(store.id, NumberStyles.None, CultureInfo.InvariantCulture, out id) || id <= 0 || stores.ContainsKey(id)) continue;
                string label = state.StorageName(store.id) ?? errandInventory.ShortLabel(store);
                if (!string.IsNullOrEmpty(store.zone)) label += " (" + store.zone + ")";
                errandChests.Add(new ErrandPlaceChoice(id, label));
                stores.Add(id, store);
            }
            errandStock = new ErrandStockContext(errandInventory, stores);
            foreach (var group in stores.GroupBy(pair => new { pair.Value.zone, pair.Value.name }).Where(group => group.Count() > 1))
                foreach (var pair in group) errandSimilarChests.Add(pair.Key);
            foreach (var group in errandChests.GroupBy(value => value.Label).Where(group => group.Count() > 1))
            {
                int number = 1;
                foreach (var chest in group.OrderBy(value => value.Id))
                {
                    chest.Label += " (" + number++ + ")";
                    errandSimilarChests.Add(chest.Id);
                }
            }
            errandChests.Sort((left, right) => StringComparer.CurrentCulture.Compare(left.Label, right.Label));
            errandChests.Insert(0, new ErrandPlaceChoice(0, T("agent.errand.bag")));
        }

        string ErrandPlace(long id)
        {
            if (id == 0) return T("agent.errand.bag");
            var chest = errandChests == null ? null : errandChests.Find(value => value.Id == id);
            return chest == null ? null : chest.Label;
        }

        void DrawErrand(IGameSnapshotView snapshot)
        {
            SampleErrandChests(snapshot);
            if (errandPage == ErrandPage.Order)
            {
                DrawErrandOrder();
                return;
            }
            if (agentStatus != null && agentStatus.IsBusy) DrawOtherAgentOrder();
            switch (errandPage)
            {
                case ErrandPage.Draft: DrawErrandDraft(snapshot); break;
                case ErrandPage.Source: DrawErrandChestPicker(true); break;
                case ErrandPage.Destination: DrawErrandChestPicker(false); break;
                case ErrandPage.Items: DrawErrandItemPicker(snapshot); break;
                case ErrandPage.Kits: DrawErrandKits(); break;
                case ErrandPage.Approach: DrawApproachPicker(); break;
                case ErrandPage.Garden: DrawGarden(snapshot.Language); break;
                case ErrandPage.GardenDestination: DrawErrandChestPicker(false); break;
            }
        }

        void DrawErrandMode()
        {
            if (errandKitId != null)
            {
                string title = Notebook.FitSingleLine(errandKitName, Theme.Header, Px(Mathf.Max(80, Presentation.NotebookWidth - 60)));
                GUILayout.Label(title, Theme.Header);
                if (title != errandKitName && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) HoverHint = errandKitName;
                GUILayout.Space(Px(8));
            }
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.BeginHorizontal(RecipeStyle.SegmentBar, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28)));
            ErrandModeButton(false, "agent.errand.collect");
            ErrandModeButton(true, "agent.errand.restock");
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            DrawErrandKitEntry(true);
            GUILayout.EndHorizontal();
        }

        void ErrandModeButton(bool restock, string label)
        {
            if (Notebook.Button(T(label), errandRestock == restock ? RecipeStyle.SegmentActive : RecipeStyle.OrderMode,
                GUILayout.ExpandWidth(false), GUILayout.Height(Px(24))) && errandRestock != restock)
                DeferUiChange(() =>
                {
                    errandRestock = restock;
                    errandDestination = restock ? null : (long?)0;
                    if (!restock && errandSource == 0) errandSource = null;
                    if (restock) SetErrandApproach(null, null);
                    ClearErrandPlan();
                });
        }

        void DrawErrandEndpoint(bool source, bool garden = false)
        {
            var id = garden ? gardenDestination : source ? errandSource : errandDestination;
            bool editable = garden || source || errandRestock;
            string text = id.HasValue ? ErrandPlace(id.Value) ?? T("agent.errand.chestUnavailable") :
                T(source && errandRestock ? "agent.errand.chooseSource" : "agent.errand.chooseChest");
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(T(source ? "agent.errand.from" : "agent.errand.to"), RecipeStyle.OrderMeta, GUILayout.Width(Px(58)), GUILayout.Height(Px(26)));
            if (editable)
            {
                float width = Px(Mathf.Max(90, Presentation.NotebookWidth - 125));
                string shown = Notebook.FitSingleLine(text, RecipeStyle.RowButton, width);
                if (Notebook.Button(shown, RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                    DeferUiChange(() => ChangeErrandPage(garden ? ErrandPage.GardenDestination : source ? ErrandPage.Source : ErrandPage.Destination));
                if (shown != text && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) HoverHint = text;
            }
            else GUILayout.Label(text, RecipeStyle.OrderLabel, GUILayout.Height(Px(26)));
            GUILayout.EndHorizontal();
        }

        void DrawErrandDraft(IGameSnapshotView snapshot)
        {
            if (Event.current.type == EventType.Layout) SampleErrandDraft(snapshot.Language);
            DrawErrandMode();
            GUILayout.Space(Px(12));
            DrawErrandEndpoint(true);
            GUILayout.Space(Px(4));
            DrawErrandEndpoint(false);
            if (!errandRestock && (ShowApproach || errandApproachKey != null)) DrawErrandApproach();
            GUILayout.Space(Px(14));
            DrawSectionRule();
            if (errandLines.Count > 0)
            {
                DrawErrandItemColumns();
                foreach (var line in errandLines) DrawErrandLine(line);
            }
            if (errandLines.Count < AgentErrandRequest.MaxLines &&
                Notebook.Button(T("agent.errand.addItem"), RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                DeferUiChange(() => ChangeErrandPage(ErrandPage.Items));
            if (errandNumbersInvalid) GUILayout.Label(T("agent.errand.quantity"), RecipeStyle.OrderDetail);
            if (agentCommandFailed || agentFaulted) GUILayout.Label(T("agent.craft.unavailable"), RecipeStyle.OrderDetail);
            bool ready = errandReviewed && errandPlan.canExecute;
            if (errandShowingReply)
            {
                GUILayout.Space(Px(12));
                if (ready) DrawOrderSteps(errandPlan);
                else DrawAgentResponse(errandPlan);
            }
            if (errandShowProduction && agentStatus != null && agentStatus.supportsProduction) DrawErrandProduction();
            DrawErrandActions(ready);
        }

        void DrawErrandProduction()
        {
            GUILayout.Space(Px(8));
            if (errandOfferMine || errandAllowMine)
                ErrandPermission(errandAllowMine, "agent.errand.allowMine", value => errandAllowMine = value);
            if (errandOfferCraft || errandAllowCraft)
                ErrandPermission(errandAllowCraft, "agent.errand.allowCraft", value => errandAllowCraft = value);
        }

        void ErrandPermission(bool allowed, string label, Action<bool> set)
        {
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            string caption = label == "agent.errand.allowCraft" && errandUseContainer ? "agent.errand.allowUse" : label;
            GUILayout.Label(T(caption), RecipeStyle.OrderLabel, GUILayout.Width(Px(200)), GUILayout.Height(Px(26)));
            if (Notebook.Button(T(allowed ? "window.hudOn" : "window.hudOff"),
                allowed ? RecipeStyle.RowButtonActive : RecipeStyle.RowButton, GUILayout.Width(Px(66)), GUILayout.Height(Px(26))))
                DeferUiChange(() => { set(!allowed); InvalidateErrandReview(); });
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
        }

        void DrawErrandItemColumns()
        {
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.FlexibleSpace();
            DrawErrandStockColumn("agent.errand.target", "agent.errand.atDestination");
            GUILayout.Space(Px(6));
            DrawErrandStockColumn("agent.errand.minimum", "agent.errand.atSource", "agent.errand.keepHint");
            GUILayout.Space(Px(40));
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
        }

        void DrawErrandStockColumn(string header, string place, string hint = null)
        {
            GUILayout.BeginVertical(GUILayout.Width(Px(88)), GUILayout.ExpandHeight(false));
            GUILayout.Label(T(header), RecipeStyle.OrderLabel);
            GUILayout.Label(T(place), RecipeStyle.OrderMeta);
            GUILayout.EndVertical();
            if (hint != null && Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = T(hint);
        }

        void DrawErrandLine(ErrandInput line)
        {
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            DrawOrderIcon(line.Item, 26);
            GUILayout.Space(Px(6));
            string title = GoalItemTitle(line.Item);
            string shown = Notebook.FitSingleLine(title, RecipeStyle.OrderLabel, Px(Mathf.Max(54, Presentation.NotebookWidth - 285)));
            GUILayout.Label(shown, RecipeStyle.OrderLabel, GUILayout.ExpandWidth(true), GUILayout.Height(Px(26)));
            if (shown != title && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) HoverHint = title;
            string amount = DrawErrandStockInput(line.Amount, 4, errandDestination, line.Item);
            GUILayout.Space(Px(6));
            string reserve = DrawErrandStockInput(line.Reserve, 3, errandSource, line.Item);
            GUILayout.Space(Px(8));
            if (Notebook.Button("×", RecipeStyle.RowButton, GUILayout.Width(Px(32)), GUILayout.Height(Px(26))))
                DeferUiChange(() => { errandLines.Remove(line); ClearErrandPlan(); });
            if (GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) HoverHint = T("agent.errand.removeItem", title);
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
            if (amount != line.Amount || reserve != line.Reserve)
                DeferUiChange(() => { line.Amount = amount; line.Reserve = reserve; ClearErrandPlan(); });
        }

        string DrawErrandStockInput(string value, int digits, long? place, string item)
        {
            GUILayout.BeginVertical(GUILayout.Width(Px(88)), GUILayout.ExpandHeight(false));
            string edited = GUILayout.TextField(value, digits, RecipeStyle.SalesInput, GUILayout.Width(Px(88)), GUILayout.Height(Px(26)));
            var count = errandStock == null ? null : errandStock.Count(place, item);
            if (count.HasValue)
                GUILayout.Label(T("agent.errand.currentStock", count.Value), RecipeStyle.OrderMeta, GUILayout.Width(Px(88)));
            GUILayout.EndVertical();
            return edited;
        }

        void SampleErrandDraft(string language)
        {
            if (errandInputDirty)
            {
                errandInputDirty = false;
                BuildErrandInput();
            }
            if (errandInputRequest != null) errandInputRequest.language = AgentLanguage(language);
            errandCanPreview = CanOpenErrand && errandInputRequest != null &&
                (errandInputRequest.approachKind == null || AgentCraft.SupportsApproach) &&
                ErrandPlace(errandInputRequest.source) != null && ErrandPlace(errandInputRequest.destination) != null;
            errandPlan = agentStatus != null && errandReply != null && agentStatus.id == errandReply.id ? agentStatus : errandReply;
            errandShowingReply = errandInputRequest != null && errandInputRequest.Same(errandReviewedRequest) &&
                errandReviewedRequest.Matches(errandPlan) && errandPlan.status != "idle" &&
                (errandCanPreview || errandPlan.IsPreviewingNotebookJob);
            errandReviewed = errandCanPreview && errandShowingReply && !string.IsNullOrEmpty(errandPlan.id) && agentStatus != null &&
                agentStatus.id == errandPlan.id;
            if (errandReviewed && errandPlan.OffersErrandProduction)
            {
                errandShowProduction = true;
                errandOfferMine = errandPlan.offerMine != false;
                errandOfferCraft = errandPlan.offerCraft != false;
                errandUseContainer = !string.IsNullOrEmpty(errandPlan.useContainer);
            }
        }

        void BuildErrandInput()
        {
            errandNumbersInvalid = false;
            var values = new ErrandLine[errandLines.Count];
            for (int i = 0; i < values.Length; i++)
            {
                var line = errandLines[i];
                int amount, reserve;
                if (!int.TryParse(line.Amount, NumberStyles.None, CultureInfo.InvariantCulture, out amount) || amount < 1 ||
                    amount > AgentErrandRequest.MaxAmount ||
                    !int.TryParse(line.Reserve, NumberStyles.None, CultureInfo.InvariantCulture, out reserve))
                {
                    errandNumbersInvalid = true;
                    return;
                }
                values[i] = new ErrandLine { item = line.Item, amount = amount, reserve = reserve };
            }
            var request = new AgentErrandRequest { source = errandSource ?? -1, destination = errandDestination ?? -1,
                lines = values, allowMine = errandAllowMine, allowCraft = errandAllowCraft,
                approachKind = errandApproachKind, approachKey = errandApproachKey };
            if (request.IsValid()) errandInputRequest = request;
        }

        void DrawErrandActions(bool ready)
        {
            GUILayout.Space(Px(12));
            if (errandSaving) DrawErrandSave();
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (!errandSaving && errandCanPreview && errandSaveKey != null)
            {
                if (Notebook.Button(T(errandKitId == null ? "agent.errand.saveKit" : "agent.errand.updateKit"),
                    RecipeStyle.OrderSecondary, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                    DeferUiChange(() => { errandSaving = true; errandSaved = false; });
            }
            GUILayout.FlexibleSpace();
            if (ready) DrawAgentCommand("execute", "agent.errand.run", errandPlan, RecipeStyle.RowActionButton, OpenErrandOrder);
            else
            {
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && errandCanPreview;
                if (Notebook.Button(T(errandReviewed ? "agent.craft.recheck" : "agent.craft.preview"), RecipeStyle.RowActionButton,
                    GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                    DeferUiChange(ReviewErrand);
                GUI.enabled = enabled;
            }
            GUILayout.EndHorizontal();
            if (errandSaved) GUILayout.Label(T("agent.errand.kitSaved"), RecipeStyle.OrderReady);
        }

        void ReviewErrand()
        {
            var current = errandInputRequest;
            if (current == null) return;
            if (Event.current != null) GUIUtility.keyboardControl = 0;
            var request = new AgentErrandRequest { source = current.source, destination = current.destination,
                lines = current.lines, language = current.language, allowMine = current.allowMine, allowCraft = current.allowCraft,
                approachKind = current.approachKind, approachKey = current.approachKey };
            errandReply = AgentCraft.PreviewErrand(request);
            errandReviewedRequest = request.Matches(errandReply) ? request : null;
            agentCommandFailed = errandReviewedRequest == null;
        }

        void DrawErrandSave()
        {
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            string name = Notebook.SearchField("errandKitName", errandKitName, T("agent.errand.kitName"));
            if (name.Length > ErrandKit.MaxNameLength) name = name.Substring(0, ErrandKit.MaxNameLength);
            if (name != errandKitName) DeferUiChange(() => { errandKitName = name; errandSaveFailed = false; });
            GUILayout.Space(Px(8));
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && errandCanPreview && !string.IsNullOrWhiteSpace(errandKitName);
            if (Notebook.Button(T("goals.saveTarget"), RecipeStyle.OrderSecondary, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                DeferUiChange(SaveErrandKit);
            GUI.enabled = enabled;
            GUILayout.Space(Px(6));
            if (Notebook.Button(T("agent.craft.back"), RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                DeferUiChange(() => { errandSaving = errandSaveFailed = false; });
            GUILayout.EndHorizontal();
            if (errandSaveFailed) GUILayout.Label(T("agent.errand.kitConflict"), RecipeStyle.OrderDetail);
            GUILayout.Space(Px(8));
        }

        void SaveErrandKit()
        {
            if (errandInputRequest == null) return;
            var store = state as IErrandsPanelState;
            if (store == null) return;
            var kit = new ErrandKit { id = errandKitId, name = errandKitName.Trim(), source = errandInputRequest.source,
                destination = errandInputRequest.destination, lines = errandInputRequest.lines,
                approachKind = errandInputRequest.approachKind, approachKey = errandInputRequest.approachKey };
            string id = store.SaveErrandKit(errandSaveKey, kit);
            errandSaveFailed = id == null;
            if (errandSaveFailed) return;
            errandKitId = id;
            errandKitName = kit.name;
            errandSaving = false;
            errandSaved = true;
            if (Event.current != null) GUIUtility.keyboardControl = 0;
        }

        void DrawErrandKits()
        {
            GUILayout.Label(T("agent.errand.kits"), Theme.Header);
            GUILayout.Space(Px(8));
            var kits = ErrandKits;
            if (kits == null) return;
            for (int i = 0; i < Math.Min(kits.Count, errandLimit); i++)
            {
                var kit = kits[i];
                if (Notebook.NavigationRow(kit.name, null, Presentation.Theme.Journal.TaskRow))
                    DeferUiChange(() =>
                    {
                        errandFromKits = errandKitsBack == ErrandPage.None;
                        SetErrandDraft(kit.source, kit.destination, kit.lines, kit.id, kit.name, kit.approachKind, kit.approachKey);
                    });
                GUILayout.Space(Px(4));
            }
            DrawErrandMore(kits.Count);
        }

        void DrawErrandChestPicker(bool source)
        {
            bool garden = errandPage == ErrandPage.GardenDestination;
            GUILayout.Label(T(source ? "agent.errand.chooseSource" : "agent.errand.chooseChest"), Theme.Header);
            if (!garden && errandLines.Count == 1)
                GUILayout.Label(GoalItemTitle(errandLines[0].Item), RecipeStyle.OrderDetail);
            GUILayout.Space(Px(8));
            DrawErrandSearch(T("agent.errand.searchChest"));
            long? excluded = garden ? null : source ? errandDestination : errandSource;
            int matches = 0;
            foreach (var choice in ErrandPlaceChoice.Search(errandChests, source && errandRestock, excluded, errandSearch))
            {
                if (matches++ < errandLimit) DrawErrandChestChoice(choice.Id, choice.Label, source, garden);
            }
            if (matches == 0) GUILayout.Label(T(string.IsNullOrWhiteSpace(errandSearch) ? "agent.errand.noChests" : "common.empty"), RecipeStyle.OrderDetail);
            DrawErrandMore(matches);
        }

        void DrawErrandChestChoice(long id, string label, bool source, bool garden)
        {
            var chest = errandStock.Chest(id);
            bool markable = chest != null && errandSaveKey != null && errandSimilarChests.Contains(id);
            string caption = garden ? null : ErrandStockCaption(id);
            string shown = Notebook.FitSingleLine(label, Theme.Title, Px(Mathf.Max(80, Presentation.NotebookWidth - (markable ? 185 : 80))));
            if (markable) GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (Notebook.NavigationRow(shown, caption, Presentation.Theme.Journal.TaskRow, Theme.Meta))
                DeferUiChange(() =>
                {
                    if (errandPage == ErrandPage.GardenDestination)
                    {
                        ChooseGardenChest(id);
                        return;
                    }
                    if (source) errandSource = id;
                    else errandDestination = id;
                    ClearErrandPlan();
                    OpenErrandDraftFromPicker();
                });
            if (shown != label && Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = label;
            if (markable)
            {
                GUILayout.Space(Px(6));
                bool marked = state.IsMarked(chest);
                if (DrawCenteredButton(T(marked ? "inventory.unmarkAction" : "inventory.markAction"), RecipeStyle.RowButton,
                    Px(caption == null ? 34 : 50), Px(26), Px(88)))
                    DeferUiChange(() => state.ToggleMarker(chest, true));
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(Px(4));
        }

        string ErrandStockCaption(long id)
        {
            if (errandLines.Count == 0) return null;
            if (errandLines.Count > 1)
                return T("agent.errand.availableLines", errandStock.MatchingPositions(id, errandLines.Select(line => line.Item)), errandLines.Count);
            var count = errandStock.Count(id, errandLines[0].Item);
            return count.HasValue ? T("agent.errand.itemStock", count.Value) : null;
        }

        void DrawErrandItemPicker(IGameSnapshotView snapshot)
        {
            GUILayout.Label(T("agent.errand.addItem"), Theme.Header);
            GUILayout.Space(Px(8));
            DrawErrandSearch(T("recipes.search"));
            if (Event.current.type == EventType.Layout && (errandItemInventory != snapshot.InventoryIndex ||
                errandItemQuery != errandSearch || errandItemLanguage != snapshot.Language || errandItemGeneration != index.Generation))
            {
                errandItemInventory = snapshot.InventoryIndex;
                errandItemQuery = errandSearch;
                errandItemLanguage = snapshot.Language;
                errandItemGeneration = index.Generation;
                string query = KeeperText.SearchSpelling(errandSearch.Trim());
                var stock = snapshot.InventoryIndex.Search(query, null, ItemTitle).Select(value => value.id);
                var items = query.Length < 2 ? stock : stock.Concat(index.Search(query, ItemTitle).Select(value => value.id));
                errandItems = items.Distinct().OrderBy(ItemTitle).ThenBy(id => id, StringComparer.Ordinal).ToArray();
            }
            if (errandItems == null) return;
            int matches = 0;
            foreach (var item in errandItems)
            {
                if (errandLines.Exists(value => value.Item == item)) continue;
                if (matches++ >= errandLimit) continue;
                Rect icon;
                if (Notebook.ItemLink(ItemTitle(item), null, null, Style.FlatItemRow, out icon, "›",
                    qualities: ItemQualities.ForItem(item), drawQuality: DrawQualityIcon, centerTextBlock: true))
                    DeferUiChange(() =>
                    {
                        errandLines.Add(new ErrandInput { Item = item, Amount = "1", Reserve = "0" });
                        ClearErrandPlan();
                        OpenErrandDraftFromPicker();
                    });
                Notebook.DrawItemIcon(icon, DrawIcon, item);
                GUILayout.Space(Px(4));
            }
            if (matches == 0) GUILayout.Label(T("common.empty"), RecipeStyle.OrderDetail);
            DrawErrandMore(matches);
        }

        void DrawErrandSearch(string label)
        {
            string next = Notebook.SearchField("errandSearch", errandSearch, label);
            if (next != errandSearch)
                DeferUiChange(() => { errandSearch = next; errandLimit = ErrandListPage; });
            GUILayout.Space(Px(8));
        }

        void DrawErrandMore(int count)
        {
            if (count > errandLimit && Notebook.Button(T("common.more"), RecipeStyle.InlineLink, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                DeferUiChange(() => errandLimit += ErrandListPage);
        }

        void DrawErrandOrder()
        {
            var order = agentStatus;
            if (order == null || !order.IsNotebookJob)
            {
                GUILayout.Label(T("agent.craft.unavailable"), RecipeStyle.OrderDetail);
                return;
            }
            GUILayout.Label(T(order.IsGarden ? "agent.garden.open" : order.destination == 0 ? "agent.errand.collect" : "agent.errand.restock"), Theme.Header);
            if (order.IsBusy) DrawAgentOrder(order);
            else
            {
                GUILayout.Space(Px(12));
                DrawAgentResponse(order);
                GUILayout.Space(Px(12));
                bool arrived = order.status == "done" && !string.IsNullOrEmpty(order.approachKind) && ReturnToGame != null;
                if (arrived && Notebook.Button(T("agent.errand.return"), RecipeStyle.RowActionButton,
                    GUILayout.ExpandWidth(false), GUILayout.Height(Px(28)))) DeferUiChange(ReturnToGame);
                if (arrived) GUILayout.Space(Px(6));
                if (order.lines != null && order.lines.Length > 0 && order.IsOrderResult &&
                    Notebook.Button(T("agent.errand.repeat"), arrived ? RecipeStyle.RowButton : RecipeStyle.RowActionButton,
                        GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                    DeferUiChange(() =>
                    {
                        AgentCraft.DismissResult(order);
                        SetErrandDraft(order.source, order.destination, order.lines, null, null, order.approachKind, order.approachKey);
                    });
            }
        }
    }
}
