using System;
using System.Collections.Generic;
using System.Globalization;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Localization;
using UnityEngine;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        internal AgentCraftClient AgentCraft { get; set; }
        bool agentDraft, agentAvailable, agentSupported, agentFaulted, agentCommandFailed;
        int agentReserveIndex = -1;
        string agentReserveText = "1";
        Recipe agentCheckedRecipe;
        ItemAmount agentCheckedOutput;
        AgentCraftStatus agentStatus, agentCardStatus, agentResult;
        AgentCraftRequest agentReviewedRequest;
        string agentReviewedId;
        AgentCraftStatus agentProgressStatus;
        string agentProgressLanguage, agentProgressText;
        AgentCraftStatus agentDraftPlan;
        bool agentDraftCanPreview, agentDraftReviewed, agentDraftReady, agentCardOutcome, agentOtherResult;
        bool agentOtherErrand, agentOtherGarden;
        int agentDraftAmount, agentDraftReserve;
        string agentReserveLabelItem, agentReserveLabelLanguage, agentReserveLabel;
        string agentReserveHint, agentReserveHintId, agentReserveHintLanguage;
        long agentReserveAvailable;
        string agentOtherOrderItem, agentOtherOrderLanguage, agentOtherOrderLabel, agentCancelId;

        void SampleAgentCraft(Recipe recipe, ItemAmount output, KeeperRecipes.Page.Section section)
        {
            if (Event.current.type != EventType.Layout || AgentCraft == null) return;
            agentAvailable = AgentCraft.Available;
            if (!agentAvailable)
            {
                agentCardOutcome = false;
                if (agentDraft) CloseDraft();
                agentStatus = agentCardStatus = null;
                agentOtherOrderItem = agentOtherOrderLabel = agentCancelId = null;
                return;
            }
            if (section == KeeperRecipes.Page.Section.Craft &&
                (agentCheckedRecipe != recipe || agentCheckedOutput != output))
            {
                agentSupported = AgentCraftRequest.Supports(recipe, output);
                agentCheckedRecipe = recipe;
                agentCheckedOutput = output;
            }
            agentStatus = AgentCraft.Status;
            agentFaulted = AgentCraft.Faulted;
            agentCardStatus = agentStatus != null && recipe != null && output != null &&
                agentStatus.BelongsTo(recipe.id, output.id) ? agentStatus : null;
            agentCardOutcome = agentCardStatus != null && AgentCraft.HasResult;
            string language = ItemLabels.Language;
            var currentOrder = ShowingErrand && agentStatus != null && agentStatus.IsNotebookJob ? agentStatus : agentCardStatus;
            if (currentOrder == null || !currentOrder.CanContinue || currentOrder.id != agentCancelId)
                agentCancelId = null;
            string otherItem = agentStatus != null && (agentStatus.IsBusy || AgentCraft.HasResult) &&
                (!agentStatus.IsNotebookJob || agentStatus.CanOpenNotebookOrder) &&
                (agentCardStatus == null || section != KeeperRecipes.Page.Section.Craft) ? agentStatus.item : null;
            bool otherErrand = otherItem != null && agentStatus.IsErrand;
            bool otherGarden = otherItem != null && agentStatus.IsGarden;
            if (agentOtherOrderItem != otherItem || agentOtherOrderLanguage != language || agentOtherResult != AgentCraft.HasResult ||
                agentOtherErrand != otherErrand || agentOtherGarden != otherGarden)
            {
                agentOtherResult = AgentCraft.HasResult;
                agentOtherErrand = otherErrand;
                agentOtherGarden = otherGarden;
                agentOtherOrderItem = otherItem;
                agentOtherOrderLanguage = language;
                agentOtherOrderLabel = string.IsNullOrEmpty(otherItem) ? null : otherGarden
                    ? T(agentOtherResult ? "agent.garden.result" : "agent.garden.open") : otherErrand
                    ? T(agentOtherResult ? "agent.errand.result" : "agent.errand.active")
                    : T(agentOtherResult ? "agent.craft.result" : "agent.craft.otherOrder", GoalItemTitle(otherItem));
            }
        }

        void DrawOtherAgentOrder()
        {
            if (agentOtherOrderLabel == null || agentStatus == null) return;
            GUILayout.Space(Px(6));
            GUILayout.BeginHorizontal(RecipeStyle.InfoBanner);
            GUILayout.Label(agentOtherOrderLabel, RecipeStyle.OrderDetail, GUILayout.ExpandWidth(true));
            if (Notebook.Button(T(agentStatus.IsNotebookJob ? "agent.errand.openOrder" : "agent.craft.openOrder"),
                RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
            {
                string item = agentStatus.item;
                string recipe = agentStatus.recipe;
                if (agentStatus.IsNotebookJob) DeferUiChange(OpenErrandOrder);
                else
                    DeferUiChange(() =>
                    {
                        if (ShowingErrand) CloseErrand(false);
                        CloseDraft();
                        state.OpenRecipe(item, false);
                        state.Browser.page.recipe = recipe;
                        state.Browser.page.section = KeeperRecipes.Page.Section.Craft;
                    });
            }
            GUILayout.EndHorizontal();
        }

        bool CanDelegate { get { return agentAvailable && agentSupported && (agentStatus == null || !agentStatus.IsBusy); } }

        void DrawOrderBack()
        {
            if (DrawCenteredButton(T("agent.craft.close"), RecipeStyle.RowButton, Px(48), Px(26)))
            {
                var previous = agentCardStatus;
                DeferUiChange(() => { AgentCraft.DismissResult(previous); CloseDraft(); });
            }
        }

        void DrawAgentEntry(KeeperRecipes.Page page, Recipe recipe, ItemAmount output, ResourceGoal pinned, float height)
        {
            if (!CanDelegate) return;
            if (DrawCenteredButton(T("agent.craft.open"), RecipeStyle.PinButton,
                Px(height), Px(30)))
                DeferUiChange(() => OpenAgentDraft(page, recipe, output, pinned));
            if (height > 30) GUILayout.Space(Px(6));
        }

        void OpenAgentDraft(KeeperRecipes.Page page, Recipe recipe, ItemAmount output, ResourceGoal pinned)
        {
            CloseDraft();
            agentDraft = true;
            pinPage = page;
            pinDraftRecipe = recipe;
            pinDraftItem = output.id;
            pinDraftCraftOnly = pinned != null && pinned.craftOnly;
            long quantity = pinned == null ? Math.Max(1, page.stepQuantity)
                : pinDraftCraftOnly ? Math.Max(0, pinned.quantity - pinned.craftedCount) : pinned.quantity;
            pinDraftQuantity = quantity.ToString(CultureInfo.InvariantCulture);
        }

        void CloseDraft()
        {
            pinPage = null;
            agentDraft = false;
            agentReserveIndex = -1;
            agentReserveText = "1";
            ClearQuestReserve();
            ClearAgentPlan();
            agentCancelId = null;
        }

        void ClearAgentPlan()
        {
            agentResult = null;
            agentReviewedId = null;
            agentReviewedRequest = null;
            agentCommandFailed = false;
        }

        string ReservedItem
        {
            get
            {
                return pinDraftRecipe != null && agentReserveIndex >= 0 && agentReserveIndex < pinDraftRecipe.needs.Count
                    ? pinDraftRecipe.needs[agentReserveIndex].id : null;
            }
        }

        void DrawOrderQuantity()
        {
            bool narrow = Presentation.NotebookWidth < 570;
            float height = Px(28);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.BeginHorizontal(RecipeStyle.SegmentBar, GUILayout.ExpandWidth(false), GUILayout.Height(height));
            if (Notebook.Button(T("goals.modeHave"), pinDraftCraftOnly ? RecipeStyle.OrderMode : RecipeStyle.SegmentActive,
                GUILayout.ExpandWidth(false), GUILayout.Height(Px(24))))
                DeferUiChange(() => pinDraftCraftOnly = false);
            if (Notebook.Button(T("goals.modeCraft"), pinDraftCraftOnly ? RecipeStyle.SegmentActive : RecipeStyle.OrderMode,
                GUILayout.ExpandWidth(false), GUILayout.Height(Px(24))))
                DeferUiChange(() => pinDraftCraftOnly = true);
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(10));
            pinDraftQuantity = GUILayout.TextField(pinDraftQuantity, 4, RecipeStyle.SalesInput, GUILayout.Width(Px(62)), GUILayout.Height(height));
            GUILayout.FlexibleSpace();
            if (narrow)
            {
                GUILayout.EndHorizontal();
                GUILayout.Space(Px(4));
                GUILayout.BeginHorizontal();
            }
            if (draftMath != null)
                GUILayout.Label(draftMath, RecipeStyle.FormulaLabel, GUILayout.Height(height), GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
        }

        void DrawAgentReserve(IGameSnapshotView snapshot)
        {
            if (pinDraftRecipe.needs.Count == 0) return;
            SampleQuestReserve(snapshot);
            GUILayout.Space(Px(8));
            string item = ReservedItem;
            if (item == null)
            {
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                if (Notebook.Button(T("agent.craft.reserve"), RecipeStyle.RowButton, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => { agentReserveIndex = 0; agentReserveText = "1"; agentQuestReserve = null; });
                DrawQuestReserveButton(true);
                GUILayout.EndHorizontal();
                DrawQuestReserveChoices();
                return;
            }
            if (Event.current.type == EventType.Layout &&
                (agentReserveLabel == null || agentReserveLabelItem != item || agentReserveLabelLanguage != ItemLabels.Language))
            {
                agentReserveLabelItem = item;
                agentReserveLabelLanguage = ItemLabels.Language;
                agentReserveLabel = GoalItemTitle(item);
            }
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(T("agent.craft.kept"), RecipeStyle.OrderMeta, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26)));
            GUILayout.Space(Px(8));
            string reserve = GUILayout.TextField(agentReserveText, 4, RecipeStyle.SalesInput, GUILayout.Width(Px(54)), GUILayout.Height(Px(26)));
            if (reserve != agentReserveText)
                DeferUiChange(() => { agentReserveText = reserve; agentQuestReserve = null; });
            GUILayout.Space(Px(8));
            DrawOrderIcon(item, 24);
            GUILayout.Space(Px(6));
            bool choose = pinDraftRecipe.needs.Count > 1;
            GUIStyle nameStyle = choose ? RecipeStyle.RowButton : RecipeStyle.OrderLabel;
            string displayed = Notebook.FitSingleLine(agentReserveLabel, nameStyle, Px(Mathf.Max(60, Presentation.NotebookWidth - 335)));
            if (choose)
            {
                if (Notebook.Button(displayed, nameStyle, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => { agentReserveIndex = (agentReserveIndex + 1) % pinDraftRecipe.needs.Count; agentQuestReserve = null; });
            }
            else GUILayout.Label(displayed, nameStyle, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false));
            if (displayed != agentReserveLabel && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = agentReserveLabel;
            GUILayout.Space(Px(12));
            if (Notebook.Button(T("agent.craft.remove"), RecipeStyle.RowButton, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                DeferUiChange(() => { agentReserveIndex = -1; agentQuestReserve = null; });
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (agentQuestReserve != null || agentQuestOptions != null && agentQuestOptions.Length > 0)
            {
                GUILayout.Space(Px(4));
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                DrawQuestReserveButton();
                if (agentQuestReserve != null)
                {
                    GUILayout.Space(Px(8));
                    string title = Notebook.FitSingleLine(agentQuestReserve.Title, RecipeStyle.OrderLabel,
                        Px(Mathf.Max(80, Presentation.NotebookWidth - 180)));
                    GUILayout.Label(title, RecipeStyle.OrderLabel, GUILayout.Height(Px(26)));
                    if (title != agentQuestReserve.Title && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                        HoverHint = agentQuestReserve.Title;
                }
                GUILayout.EndHorizontal();
            }
            DrawQuestReserveChoices();
        }

        bool AgentInputs(IGameSnapshotView snapshot, out int amount, out int reserve)
        {
            amount = reserve = 0;
            return draft != null && !draft.uncertain && draft.batches > 0 && draft.batches <= int.MaxValue &&
                ReferenceEquals(draftSnapshot, snapshot) && draftMethod == pinDraftRecipe &&
                draftMode == pinDraftCraftOnly && KeeperPlanState.Quantity(pinDraftQuantity, out amount) &&
                amount == draftNumber && (ReservedItem == null || KeeperPlanState.Quantity(agentReserveText, out reserve));
        }

        bool IsReviewed(IGameSnapshotView snapshot, int amount, int reserve, AgentCraftStatus plan)
        {
            var request = agentReviewedRequest;
            return request != null && request.Matches(plan) && !string.IsNullOrEmpty(agentReviewedId) && agentReviewedId == plan.id &&
                request.amount == amount && request.craftMore == pinDraftCraftOnly &&
                request.reserveItem == ReservedItem && request.reserve == reserve &&
                request.batches == draft.batches && request.perBatch == agentCheckedOutput.count &&
                request.language == AgentLanguage(snapshot.Language);
        }

        static string AgentLanguage(string language) { return ModText.IsRussian(language) ? "ru" : "en"; }

        void SampleAgentDraft(IGameSnapshotView snapshot)
        {
            if (!agentDraft || Event.current.type != EventType.Layout) return;
            agentDraftCanPreview = AgentInputs(snapshot, out agentDraftAmount, out agentDraftReserve) && agentSupported;
            agentDraftReady = draft != null && draft.countsOutputStock && draft.remaining == 0 && !draft.uncertain;
            agentDraftPlan = agentCardStatus != null && agentResult != null && agentResult.id == agentCardStatus.id ? agentCardStatus : agentResult;
            agentDraftReviewed = agentDraftCanPreview && agentDraftPlan != null &&
                IsReviewed(snapshot, agentDraftAmount, agentDraftReserve, agentDraftPlan) &&
                agentCardStatus != null && agentCardStatus.id == agentDraftPlan.id;
        }

        void DrawAgentDraft(IGameSnapshotView snapshot)
        {
            DrawSectionRule();
            GUILayout.Space(Px(14));
            DrawOrderQuantity();
            if (draft != null && draft.ReadyInStorage != null)
            {
                GUILayout.Space(Px(10));
                GUILayout.Label(T("agent.craft.inStorage", draft.ReadyInStorage.Missing), RecipeStyle.OrderDetail);
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                if (Notebook.Button(T("goals.showBoxes"), RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                {
                    var item = new ItemAmount { id = pinDraftItem,
                        acceptedItems = new List<string>(draft.ReadyInStorage.accepted) };
                    DeferUiChange(() => state.OpenMaterialStock(item));
                }
                if (ShowErrandEntry)
                {
                    GUILayout.Space(Px(6));
                    if (Notebook.Button(T("agent.errand.collect"), RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                    {
                        string item = pinDraftItem;
                        int amount = draftNumber;
                        DeferUiChange(() => OpenErrand(item, amount: amount));
                    }
                }
                GUILayout.EndHorizontal();
                return;
            }
            if (agentDraftReady) return;
            DrawAgentReserve(snapshot);
            GUILayout.Space(Px(14));
            var plan = agentDraftPlan;
            bool recipeHint = !pinDraftRecipe.unlocked || MissingStation(pinDraftRecipe);
            bool reviewed = agentDraftReviewed && (plan.canPrepare || plan.canExecute);
            if (reviewed)
            {
                DrawOrderSteps(plan);
                if (plan.canPrepare && !plan.canExecute && !string.IsNullOrEmpty(plan.blocker))
                    GUILayout.Label(plan.blocker, RecipeStyle.OrderDetail);
            }
            else if (plan != null && plan.status == "refused" && agentDraftReviewed)
            {
                if (!plan.RecipeUnavailable || !recipeHint) DrawAgentResponse(plan);
            }
            if (recipeHint && !reviewed)
            {
                if (agentDraftReviewed && plan.RecipeUnavailable && ReservedItem != null)
                    DrawReserveRequirement(snapshot, plan);
                if (!pinDraftRecipe.unlocked) DrawStationDetail(pinDraftRecipe, snapshot, null);
                if (MissingStation(pinDraftRecipe))
                {
                    StationGuides(pinDraftRecipe, snapshot);
                    DrawPlaceDetails(pinDraftRecipe, null, null, null);
                }
            }
            if (agentFaulted || agentCommandFailed)
                GUILayout.Label(T("agent.craft.unavailable"), RecipeStyle.OrderDetail);
            if (draft == null || agentDraftAmount > 99 || agentDraftReserve > 999 ||
                (ReservedItem != null && agentDraftReserve < 1))
                GUILayout.Label(T("agent.craft.limit"), RecipeStyle.OrderDetail);
            DrawOrderActions(plan, reviewed);
        }

        void DrawReserveRequirement(IGameSnapshotView snapshot, AgentCraftStatus plan)
        {
            long available;
            snapshot.InventoryIndex.WorldStock.TryGetValue(plan.reserveItem, out available);
            if (Event.current.type == EventType.Layout && (agentReserveHintId != plan.id ||
                agentReserveAvailable != available || agentReserveHintLanguage != ItemLabels.Language))
            {
                long total = plan.reserve;
                foreach (var part in pinDraftRecipe.needs)
                    if (part.id == plan.reserveItem) total += draft.batches * part.count;
                agentReserveHintId = plan.id;
                agentReserveHintLanguage = ItemLabels.Language;
                agentReserveAvailable = available;
                agentReserveHint = T("agent.craft.reserveTotal", total, available);
            }
            GUILayout.Label(agentReserveHint ?? "", RecipeStyle.OrderDetail);
            GUILayout.Space(Px(8));
        }

        void DrawOrderActions(AgentCraftStatus plan, bool reviewed)
        {
            bool narrow = Presentation.NotebookWidth < 565;
            GUILayout.Space(Px(12));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(T("agent.craft.noPurchases"), RecipeStyle.OrderMeta, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28)));
            if (narrow && reviewed && plan.canPrepare && plan.canExecute)
            {
                GUILayout.EndHorizontal();
                GUILayout.Space(Px(4));
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            }
            GUILayout.FlexibleSpace();
            if (reviewed)
            {
                if (plan.canPrepare)
                    DrawAgentCommand("prepare", "agent.craft.prepare", plan, plan.canExecute ? RecipeStyle.OrderSecondary : RecipeStyle.RowActionButton);
                if (plan.canPrepare && plan.canExecute) GUILayout.Space(Px(10));
                if (plan.canExecute) DrawAgentCommand("execute", "agent.craft.execute", plan, RecipeStyle.RowActionButton);
            }
            else
            {
                bool wasEnabled = GUI.enabled;
                GUI.enabled = wasEnabled && agentDraftCanPreview && agentDraftAmount <= 99 && agentDraftReserve <= 999;
                bool refused = agentDraftReviewed && plan.status == "refused";
                if (Notebook.Button(T(refused ? "agent.craft.recheck" : "agent.craft.preview"),
                    refused ? RecipeStyle.OrderSecondary : RecipeStyle.RowActionButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                {
                    var request = new AgentCraftRequest { recipe = pinDraftRecipe.id, item = pinDraftItem,
                        amount = agentDraftAmount, craftMore = pinDraftCraftOnly, perBatch = agentCheckedOutput.count,
                        batches = (int)draft.batches, reserveItem = ReservedItem, reserve = agentDraftReserve,
                        language = AgentLanguage(draftSnapshot.Language) };
                    DeferUiChange(() => ReviewAgentPlan(request));
                }
                GUI.enabled = wasEnabled;
            }
            GUILayout.EndHorizontal();
        }

        void DrawAgentOutcome(KeeperRecipes.Page page, Recipe recipe)
        {
            var result = agentCardStatus;
            DrawSectionRule();
            GUILayout.Space(Px(16));
            DrawAgentResponse(result);
            GUILayout.Space(Px(16));
            if (Notebook.Button(T("agent.craft.newOrder"), RecipeStyle.RowActionButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                DeferUiChange(() =>
                {
                    AgentCraft.DismissResult(result);
                    CloseDraft();
                    agentDraft = true;
                    pinPage = page;
                    pinDraftRecipe = recipe;
                    pinDraftItem = result.item;
                    pinDraftCraftOnly = result.craftMore;
                    pinDraftQuantity = result.amount.ToString(CultureInfo.InvariantCulture);
                    if (result.reserve > 0)
                    {
                        agentReserveIndex = recipe.needs.FindIndex(part => part.id == result.reserveItem);
                        agentReserveText = result.reserve.ToString(CultureInfo.InvariantCulture);
                    }
                });
        }

        void ReviewAgentPlan(AgentCraftRequest request)
        {
            if (Event.current != null) GUIUtility.keyboardControl = 0;
            agentResult = AgentCraft.Preview(request);
            agentReviewedRequest = request.Matches(agentResult) ? request : null;
            agentReviewedId = agentReviewedRequest == null ? null : agentResult.id;
            agentCommandFailed = agentResult == null;
        }

        void DrawAgentOrder(AgentCraftStatus plan)
        {
            string language = ItemLabels.Language;
            if (Event.current.type == EventType.Layout && (agentProgressStatus != plan || agentProgressLanguage != language))
            {
                agentProgressStatus = plan;
                agentProgressLanguage = language;
                agentProgressText = plan.planned <= 0 ? null : T(plan.IsGarden ? "agent.garden.progress" :
                    plan.IsErrand ? "agent.errand.progress" : "agent.craft.progress", plan.produced, plan.planned);
            }
            DrawSectionRule();
            GUILayout.Space(Px(16));
            if (plan.status == "preparing")
            {
                GUILayout.Label(plan.message, RecipeStyle.OrderDetail);
                if (plan.IsNotebookJob) DrawAgentCommand("stop", "agent.craft.stop", plan, RecipeStyle.OrderSecondary);
                return;
            }
            if (plan.CanContinue)
            {
                DrawAgentResponse(plan);
                GUILayout.Space(Px(16));
                DrawStoppedAgentOrder(plan);
            }
            else
            {
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                GUILayout.Label(plan.message ?? "", RecipeStyle.StationTitle, GUILayout.Height(Px(28)));
                GUILayout.FlexibleSpace();
                DrawAgentCommand("stop", "agent.craft.stop", plan, RecipeStyle.OrderSecondary);
                GUILayout.EndHorizontal();
                if (plan.rows != null && plan.step >= 0 && plan.step < plan.rows.Length)
                    DrawOrderSteps(plan);
                else if (!string.IsNullOrEmpty(plan.detail)) GUILayout.Label(plan.detail, RecipeStyle.OrderDetail);
                if (!plan.prepareOnly && plan.produced > 0 && !string.IsNullOrEmpty(agentProgressText))
                    GUILayout.Label(agentProgressText, RecipeStyle.FormulaLabel);
            }
            if (agentCommandFailed)
                GUILayout.Label(T("agent.craft.unavailable"), RecipeStyle.OrderDetail);
        }

        void DrawStoppedAgentOrder(AgentCraftStatus plan)
        {
            bool confirming = plan.id == agentCancelId;
            if (confirming) GUILayout.Label(T("agent.craft.confirmCancelHint"), RecipeStyle.OrderDetail);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (confirming)
            {
                DrawAgentCommand("cancel", "agent.craft.confirmCancel", plan, RecipeStyle.RowActionButton);
                GUILayout.Space(Px(8));
                if (Notebook.Button(T("agent.craft.back"), RecipeStyle.OrderSecondary, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                    DeferUiChange(() => agentCancelId = null);
            }
            else
            {
                DrawAgentCommand("resume", "agent.craft.resume", plan, RecipeStyle.RowActionButton);
                GUILayout.Space(Px(8));
                if (Notebook.Button(T(plan.IsNotebookJob ? "agent.errand.cancel" : "agent.craft.cancel"), RecipeStyle.OrderSecondary,
                    GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                    DeferUiChange(() => agentCancelId = plan.id);
            }
            GUILayout.EndHorizontal();
        }

        void DrawAgentResponse(AgentCraftStatus plan)
        {
            string message = plan.message;
            if (string.IsNullOrEmpty(message) && plan.status == "done") message = T("ui.ready");
            if (string.IsNullOrEmpty(message) && plan.status == "cancelled") message = T("agent.craft.cancelled");
            if (!string.IsNullOrEmpty(message))
            {
                GUILayout.Label(message, plan.status == "done" ? RecipeStyle.OrderReady : RecipeStyle.OrderTitle);
                GUILayout.Space(Px(6));
            }
            if (plan.receipts != null) DrawReceipts(plan);
            string note = plan.receipts == null ? plan.detail : plan.advice;
            if (!string.IsNullOrEmpty(note)) GUILayout.Label(note, RecipeStyle.OrderDetail);
        }

        void DrawAgentCommand(string operation, string label, AgentCraftStatus plan, GUIStyle style, Action success = null)
        {
            if (Notebook.Button(T(label), style, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                DeferUiChange(() =>
                {
                    if (Event.current != null) GUIUtility.keyboardControl = 0;
                    agentCommandFailed = !AgentCraft.Command(operation, plan);
                    if (agentCommandFailed) return;
                    agentCancelId = null;
                    if (success != null) success();
                    var result = AgentCraft.Status;
                    if (operation == "prepare" || operation == "execute")
                    {
                        agentResult = result;
                        if (result.id != plan.id || result.status != "ready")
                        {
                            agentReviewedId = null;
                            agentReviewedRequest = null;
                        }
                    }
                });
        }
    }
}
