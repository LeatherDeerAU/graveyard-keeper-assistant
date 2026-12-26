using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.UI;
using UnityEngine;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        KeeperRecipes.Page pinPage;
        Recipe pinDraftRecipe;
        string pinDraftItem, pinDraftQuantity;
        bool pinDraftCraftOnly;
        GoalProgress draft;
        IGameSnapshotView draftSnapshot;
        Recipe draftMethod;
        string draftItem;
        bool draftMode;
        int draftNumber;
        long[] targets;
        string draftMath;
        readonly GUIContent formulaContent = new GUIContent();
        bool BatchTable { get { return targets != null; } }
        bool PerBatchColumn { get { return BatchTable && Presentation.NotebookWidth >= 660; } }

        void DrawPinAction(KeeperRecipes.Page page, Recipe chosen, ItemAmount output, IGoalsPanelState goals, ResourceGoal pinned,
            bool stepCandidate, bool agentBelow)
        {
            if (chosen != null && output != null && goals != null)
            {
                float headerHeight = Px(48);
                if (stepCandidate)
                {
                    if (DrawCenteredButton(T("goals.trackStep", DisplayItemTitle(output.id), page.stepQuantity), Theme.Link, headerHeight, Px(30)))
                    {
                        string stepItem = output.id;
                        string stepRecipe = chosen.id;
                        int stepQuantity = page.stepQuantity;
                        string parentItem = page.stepParentItem;
                        string parentRecipe = page.stepParentRecipe;
                        int parentQuantity = page.stepParentQuantity;
                        DeferUiChange(() => { goals.TrackGoalStep(stepItem, stepRecipe, stepQuantity, parentItem, parentRecipe, parentQuantity); goals.OpenGoals(); });
                    }
                    GUILayout.Space(Px(12));
                }
                if (!agentBelow) DrawAgentEntry(page, chosen, output, pinned, 48);
                string pinLabel = stepCandidate ? T("goals.pinSeparate") : T("ui.pin");
                if (pinned != null) pinLabel = T("ui.pinned", pinned.quantity);
                bool editing = pinPage == page && !agentDraft;
                if (editing) pinLabel += " " + NotebookLayout.DisclosureMark(true);
                var pinStyle = editing || pinned != null ? RecipeStyle.PinButtonActive : stepCandidate || CanDelegate ? RecipeStyle.RowButton : RecipeStyle.PinButton;
                if (DrawCenteredButton(pinLabel, pinStyle, headerHeight, Px(30)))
                {
                    if (editing) DeferUiChange(CloseDraft);
                    else if (pinned != null)
                        DeferUiChange(() => { goals.ActivateGoal(pinned.id); goals.OpenGoals(); });
                    else if (ResourceGoals.SupportsCraftOnly(chosen))
                        DeferUiChange(() =>
                        {
                            CloseDraft();
                            pinPage = page;
                            pinDraftRecipe = chosen;
                            pinDraftItem = output.id;
                            pinDraftQuantity = "1";
                            pinDraftCraftOnly = false;
                        });
                    else
                        DeferUiChange(() => goals.PinRecipe(chosen, output.id, 1, null));
                }
            }
        }

        void RefreshPreview(IGameSnapshotView snapshot, Recipe method, KeeperRecipes.Page page)
        {
            if (Event.current.type != EventType.Layout) return;
            int n;
            if (pinPage != page || !KeeperPlanState.Quantity(pinDraftQuantity, out n))
            {
                draft = null;
                targets = null;
                draftMath = null;
                draftSnapshot = null;
                return;
            }
            // A published snapshot also owns the language. Keep the formula for the same lifetime as its totals.
            if (draftSnapshot == snapshot && draftMethod == method && draftNumber == n &&
                draftMode == pinDraftCraftOnly && draftItem == pinDraftItem) return;
            draftSnapshot = snapshot;
            draftNumber = n;
            draftMethod = method;
            draftMode = pinDraftCraftOnly;
            draftItem = pinDraftItem;
            draft = ResourceGoals.Calculate(new ResourceGoal { recipe = method.id, item = draftItem,
                quantity = n, craftOnly = draftMode }, snapshot, index, null);
            targets = draft.batches > 0 && !draft.uncertain ? RecipeGathering.Targets(method, draft) : null;
            long b = draft.batches;
            if (draft.uncertain || (b == 0 && !draft.countsOutputStock))
                draftMath = T("recipes.variableYield");
            else if (b == 0)
                draftMath = T("recipes.previewReady", draft.carried + draft.stored, n);
            else
            {
                string key = b % 100 >= 11 && b % 100 <= 14 ? "recipes.op5"
                    : b % 10 == 1 && (snapshot.Language == "ru" || b == 1) ? "recipes.op1"
                    : b % 10 >= 2 && b % 10 <= 4 ? "recipes.op2" : "recipes.op5";
                draftMath = T("recipes.craftMath", b, T(key), draft.produced / b, draft.produced);
            }
            formulaContent.text = draftMath;
        }

        float DrawPinDraft(IGoalsPanelState goals)
        {
            float rowH = Px(28);
            GUILayout.BeginVertical(RecipeStyle.GoalForm);
            GUILayout.BeginHorizontal(GUILayout.Height(rowH));
            GUILayout.BeginHorizontal(RecipeStyle.SegmentBar, GUILayout.ExpandWidth(false), GUILayout.Height(rowH));
            if (Notebook.Button(T("goals.modeHave"), pinDraftCraftOnly ? RecipeStyle.SegmentIdle : RecipeStyle.SegmentActive,
                GUILayout.ExpandWidth(false), GUILayout.Height(Px(24))))
                DeferUiChange(() => pinDraftCraftOnly = false);
            if (Notebook.Button(T("goals.modeCraft"), pinDraftCraftOnly ? RecipeStyle.SegmentActive : RecipeStyle.SegmentIdle,
                GUILayout.ExpandWidth(false), GUILayout.Height(Px(24))))
                DeferUiChange(() => pinDraftCraftOnly = true);
            GUILayout.EndHorizontal();
            var modes = GUILayoutUtility.GetLastRect();
            GUILayout.FlexibleSpace();
            pinDraftQuantity = GUILayout.TextField(pinDraftQuantity, 4, RecipeStyle.SalesInput, GUILayout.Width(Px(54)), GUILayout.Height(rowH));
            var room = Rect.MinMaxRect(modes.xMax, modes.y, GUILayoutUtility.GetLastRect().xMin, modes.yMax);
            GUILayout.Space(Px(5));
            int quantity;
            bool valid = KeeperPlanState.Quantity(pinDraftQuantity, out quantity);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && valid;
            if (Notebook.Button(T("ui.pinConfirm"), RecipeStyle.RowActionButton, GUILayout.ExpandWidth(false), GUILayout.Height(rowH)))
            {
                var recipe = pinDraftRecipe;
                string item = pinDraftItem;
                bool craftOnly = pinDraftCraftOnly;
                DeferUiChange(() =>
                {
                    pinPage = null;
                    goals.PinRecipe(recipe, item, quantity, null, craftOnly);
                    goals.OpenGoals();
                });
            }
            GUI.enabled = wasEnabled;
            GUILayout.Space(Px(5));
            if (Notebook.Button(T("goals.cancel"), RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(rowH)))
                DeferUiChange(() => pinPage = null);
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
            var hint = GUILayoutUtility.GetRect(1, Px(18), GUILayout.ExpandWidth(true), GUILayout.Height(Px(18)));
            if (Event.current.type == EventType.Repaint)
            {
                var text = T(pinDraftCraftOnly ? "goals.targetBatch" : "goals.targetStock");
                if (draftMath != null)
                {
                    float w = Mathf.Ceil(RecipeStyle.FormulaLabel.CalcSize(formulaContent).x) + Px(2);
                    if (Presentation.NotebookWidth >= 605 && room.width >= w + Px(28))
                        GUI.Label(new Rect(room.center.x - w / 2, room.y, w, rowH), formulaContent, RecipeStyle.FormulaLabel);
                    else
                    {
                        text = null;
                        string fit = Notebook.FitSingleLine(draftMath, RecipeStyle.FormulaLabel, hint.width);
                        GUI.Label(hint, fit, RecipeStyle.FormulaLabel);
                        if (fit != draftMath && hint.Contains(Event.current.mousePosition)) HoverHint = draftMath;
                    }
                }
                if (text != null) GUI.Label(hint, text, Theme.Meta);
            }
            GUILayout.EndVertical();
            float treeTop = GUILayoutUtility.GetLastRect().yMax;
            GUILayout.Space(Px(10));
            return treeTop;
        }
    }
}
