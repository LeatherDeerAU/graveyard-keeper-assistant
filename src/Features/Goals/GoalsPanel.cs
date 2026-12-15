using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.UI;
using UnityEngine;

namespace KeeperAssistantMod.Features.Goals
{
    public sealed class GoalsPanel : OverlayPanel, IDisposable
    {
        const int GoalActionHeight = 24;
        readonly IGoalsPanelState state;
        readonly IRecipeLookup index;
        readonly GoalHud hud;
        string quantity, confirmRemove;
        internal Action<int> StartGoal;
        bool budgetOpen;
        string editingGoalId;
        bool focusQuantity, editingCraftOnly;
        public bool EditingGoalQuantity
        {
            get { return editingGoalId != null && state.ActiveGoal != null && state.ActiveGoal.id == editingGoalId; }
        }
        public GoalsPanel(OverlayPresentation p, IGoalsPanelState state, IRecipeLookup index) : base(p)
        {
            this.state = state;
            this.index = index;
            hud = new GoalHud(p, state);
        }
        public bool Contains(Vector2 point) { return hud.Contains(point); }
        public bool Overlaps(Rect rect) { return hud.Overlaps(rect); }
        public void HideHud() { hud.Hide(); }
        public void RenderHud(GameSnapshot s, bool worldLabels, Rect? notebook) { hud.Render(s, worldLabels, notebook); }
        public void Dispose() { hud.Dispose(); }
        public void Render(IGameSnapshotView s)
        {
            var theme = Presentation.Theme.Notebook;
            var style = Presentation.Theme.Items;
            var now = Presentation.Theme.NowGame;
            GUILayout.Space(Px(10));
            if (Notebook.RuledHeading(T("goals.title") + " · " + state.ResourceGoals.Count(), now.PinnedHeading, now.PinnedRule, NotebookLayout.DisclosureMark(state.GoalsExpanded)))
                DeferUiChange(() => { state.GoalsExpanded = !state.GoalsExpanded; confirmRemove = null; });
            GUILayout.Space(Px(6));
            if (!state.ResourceGoals.Any() && StartGoal != null)
            {
                GUILayout.BeginHorizontal();
                if (Notebook.Button(T("goals.pickRecipe") + "  ›", style.PickRecipe, GUILayout.ExpandWidth(false), GUILayout.Height(Px(30))))
                    DeferUiChange(() => StartGoal(NotebookTab.Recipes));
                GUILayout.Space(Px(8));
                if (Notebook.Button(T("goals.pickQuest") + "  ›", style.PickQuest, GUILayout.ExpandWidth(false), GUILayout.Height(Px(30))))
                    DeferUiChange(() => StartGoal(NotebookTab.Quests));
                GUILayout.EndHorizontal();
                return;
            }
            if (state.ResourceGoals.Any() && (!state.GoalHud.visible || state.ResourceGoals.All(g => g.hiddenFromHud)))
            {
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                bool none = state.ResourceGoals.All(g => g.hiddenFromHud);
                string note = none ? T("goals.noneSelected") : T("goals.offNote");
                GUILayout.Label(note, style.RecipeMeta);
                if (none && state.ActiveGoal != null)
                {
                    if (Notebook.Button(T("goals.showChoice"), style.PickQuest, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                        DeferUiChange(() => { state.SetGoalPinned(state.ActiveGoal.id, true); state.GoalHud.visible = true; state.SaveGoalHud(); });
                }
                else if (Notebook.Button(T("goals.turnOn"), style.PickQuest, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => { state.GoalHud.visible = true; state.SaveGoalHud(); });
                GUILayout.EndHorizontal();
                GUILayout.Space(Px(6));
            }
            if (!state.GoalsExpanded)
            {
                var active = state.ActiveGoal;
                if (active == null) { GUILayout.Label(T("goals.empty"), theme.Meta); return; }
                Notebook.BeginBlock(style.OpenCard);
                DrawGoalRow(active, state.GoalProgress, s.Language, style, true);
                Notebook.EndBlock();
                return;
            }

            var budget = state.Budget;
            if (budget != null) DrawBudget(budget, theme, style);
            var selectedGoal = state.ActiveGoal;
            foreach (var goal in state.ResourceGoals)
            {
                bool active = goal == selectedGoal;
                var progress = state.ProgressForGoal(goal);
                Notebook.BeginBlock(active ? style.OpenCard : style.Card);
                DrawGoalRow(goal, progress, s.Language, style, false);
                Notebook.EndBlock();
                GUILayout.Space(Px(8));
            }
            if (state.ActiveGoal == null) GUILayout.Label(T("goals.empty"), theme.Meta);
        }
        void DrawBudget(MaterialBudget budget, NotebookTheme theme, ItemBrowserTheme style)
        {
            int missing = budget.lines.Count(l => l.required > l.world);
            string status = budget.skipped > 0 ? T("budget.partial") :
                missing == 0 ? T("budget.ready") : T("budget.short", missing);
            var now = Presentation.Theme.NowGame;
            Notebook.BeginBlock(now.BudgetCard);
            string action = T(budgetOpen ? "budget.hide" : "budget.show");
            var row = GUILayoutUtility.GetRect(0, Px(26), GUILayout.ExpandWidth(true));
            // The summary and its button share a single hit target and keyboard stop.
            if (Notebook.Focus(row, GUI.Button(row, GUIContent.none, GUIStyle.none)))
            {
                Notebook.keepFocus = true;
                DeferUiChange(() => budgetOpen = !budgetOpen);
            }
            if (Event.current.type == EventType.Repaint)
            {
                float width = Mathf.Min(row.width * .38f, Mathf.Max(Px(128), Mathf.Ceil(style.PickQuest.CalcSize(new GUIContent(action)).x)));
                var button = new Rect(row.xMax - width, row.y, width, row.height);
                var label = new Rect(row.x, row.y, Mathf.Max(0, button.x - row.x - Px(12)), row.height);
                float statusWidth = Mathf.Min(label.width * .5f, Mathf.Ceil(now.BudgetStatus.CalcSize(new GUIContent(status)).x));
                var summary = new Rect(label.xMax - statusWidth, row.y, statusWidth, row.height);
                label.width = Mathf.Max(0, summary.x - label.x - Px(8));
                BudgetLabel(label, T("budget.title", budget.goals), now.BudgetTitle);
                BudgetLabel(summary, status, missing == 0 && budget.skipped == 0 ? now.BudgetReady : now.BudgetStatus);
                string fitted = Notebook.FitSingleLine(action, style.PickQuest, width);
                if (fitted != action && button.Contains(Event.current.mousePosition)) HoverHint = action;
                style.PickQuest.Draw(button, new GUIContent(fitted),
                    row.Contains(Event.current.mousePosition), false, false, false);
            }
            if (budgetOpen)
            {
                GUILayout.Space(Px(8));
                Notebook.Rule();
                GUILayout.Space(Px(8));
                GUILayout.BeginHorizontal();
                GUILayout.Label(T("budget.ingredient"), theme.Section, GUILayout.ExpandWidth(true));
                GUILayout.Label(T("budget.world"), theme.Count, GUILayout.Width(Px(102)));
                GUILayout.Label(T("budget.missing"), theme.Count, GUILayout.Width(Px(102)));
                GUILayout.Label(T("budget.station"), theme.Count, GUILayout.Width(Px(102)));
                GUILayout.EndHorizontal();
                GUILayout.Space(Px(5));
                foreach (var line in budget.lines)
                {
                    GUILayout.BeginHorizontal();
                    var icon = GUILayoutUtility.GetRect(Px(26), Px(26), GUILayout.Width(Px(26)));
                    GUILayout.Space(Px(6));
                    if (Event.current.type == EventType.Repaint) DrawIcon(icon, line.item);
                    var title = line.accepted.Length == 1 ? GoalItemTitle(line.item) :
                        DisplayItemTitle(line.item) + " · " + string.Join(" / ", line.accepted.Select(id =>
                            KeeperRecipes.Quality(id) > 0 ? T("quality." + KeeperRecipes.Quality(id)) : Name(id)).ToArray());
                    if (Notebook.ActionLink(title))
                        DeferUiChange(() => state.OpenBudgetStock(line));
                    GUILayout.Label(KeeperText.Ratio(line.world, line.required), theme.ProgressCount(line.world, line.required), GUILayout.Width(Px(102)));
                    long missingCount = line.required - line.world;
                    GUILayout.Label(missingCount == 0 ? "–" : missingCount.ToString(), missingCount == 0 ?
                        theme.ProgressCount(0, 0) : theme.Count, GUILayout.Width(Px(102)));
                    GUILayout.Label(line.known ? KeeperText.Ratio(line.local, line.required) : "?",
                        theme.ProgressCount(line.known ? line.local : 0, line.required), GUILayout.Width(Px(102)));
                    GUILayout.EndHorizontal();
                }
                if (budget.skipped > 0)
                {
                    GUILayout.Space(Px(5));
                    GUILayout.Label(T("budget.skipped"), theme.Owner);
                }
            }
            Notebook.EndBlock();
            GUILayout.Space(Px(6));
        }
        void BudgetLabel(Rect rect, string text, GUIStyle style)
        {
            string fitted = Notebook.FitSingleLine(text, style, rect.width);
            GUI.Label(rect, fitted, style);
            if (fitted != text && rect.Contains(Event.current.mousePosition)) HoverHint = text;
        }

        Rect GoalActionRect(GUIContent label, GUIStyle style, float? rowCenter, params GUILayoutOption[] options)
        {
            var rect = GUILayoutUtility.GetRect(label, style, options);
            if (rowCenter.HasValue) rect.y = Mathf.Round(rowCenter.Value - rect.height / 2);
            return rect;
        }
        void DrawPin(ResourceGoal goal, float rowCenter)
        {
            var style = Presentation.Theme.Items;
            var content = new GUIContent((goal.hiddenFromHud ? "○ " : "✓ ") + T("ui.hud"), T("goals.showChoice"));
            var control = goal.hiddenFromHud ? style.Control : style.SelectedControl;
            float width = Mathf.Ceil(control.CalcSize(content).x) + Px(4);
            var rect = GoalActionRect(content, control, rowCenter, GUILayout.Width(width), GUILayout.Height(Px(GoalActionHeight)));
            if (Notebook.Focus(rect, GUI.Button(rect, content, control)))
                DeferUiChange(() => state.SetGoalPinned(goal.id, goal.hiddenFromHud));
            if (rect.Contains(Event.current.mousePosition)) HoverHint = content.tooltip;
        }
        void DrawGoalRow(ResourceGoal goal, GoalProgress progress, string language, ItemBrowserTheme style, bool summary)
        {
            var theme = Presentation.Theme.Notebook;
            bool quest = goal.task != null;
            string title, detail = null, count = null;
            var titleStyle = theme.Title;
            var detailStyle = theme.Meta;
            string npc = progress == null ? null : progress.npc;
            if (quest)
            {
                title = (progress == null ? state.QuestGoalTitle(goal.task, language) : progress.title)
                    + (goal.completed ? " ✓" : "");
                if (state.ActiveGoal == goal) titleStyle = Presentation.Theme.NowGame.ActiveGoalTitle;
                if (npc != null && npc != "player")
                {
                    detail = title;
                    detailStyle = titleStyle;
                    title = NPCName(npc);
                    titleStyle = theme.Owner;
                }
                if (progress != null && !progress.completed && progress.rows.Count > 0) count = progress.CountLabel(language);
            }
            else
            {
                title = GoalItemTitle(goal.item);
                count = progress == null ? T("goals.waiting") : progress.CountLabel(language) ?? T(progress.status);
                if (summary && progress != null && progress.craftOnly && !progress.completed && progress.remaining > 0)
                    detail = BatchNextAction(progress, goal);
            }
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            Rect icon;
            if (Notebook.ItemLink(title, detail, count, style.GoalItemRow, out icon,
                titleStyle: titleStyle, detailStyle: detailStyle,
                countStyle: progress == null ? null : theme.ProgressCount(progress.CountAvailable, progress.CountRequired)))
                DeferUiChange(() =>
                {
                    if (state.ActiveGoal != goal) state.ActivateGoal(goal.id);
                    if (quest) state.OpenGoalOrigin();
                    else state.OpenGoalStepView(false);
                });
            if (quest) Notebook.DrawItemIcon(icon, DrawQuestIcon, npc);
            else Notebook.DrawItemIcon(icon, DrawIcon, goal.item);
            GUILayout.Space(Px(8));
            DrawPin(goal, icon.center.y);
            if (!summary) DrawRemoveControls(goal, icon.center.y);
            GUILayout.EndHorizontal();
            if (!quest && progress != null && !progress.uncertain && progress.CountRequired > 0)
            {
                var bar = GUILayoutUtility.GetRect(0, Px(2), GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    GUI.DrawTexture(bar, theme.Fill(NotebookPalette.SteelEdge));
                    float fraction = Mathf.Clamp01((float)progress.CountAvailable / progress.CountRequired);
                    bar.width *= fraction;
                    if (bar.width > 0) GUI.DrawTexture(bar, theme.Fill(fraction >= 1 ? NotebookPalette.Success : NotebookPalette.Amber));
                }
            }
        }
        string BatchNextAction(GoalProgress progress, ResourceGoal active)
        {
            var step = progress.focusedStep ?? progress;
            if (!step.uncertain && step.stationReady && step.craftStation != null)
                return T("goals.materialsAt", StationName(step.craftStation.objId));
            if (!step.uncertain && step.status == "goals.collect")
            {
                var need = step.rows.FirstOrDefault(r => !r.uncertain && r.PickupRemaining > 0);
                if (need != null)
                    return T("goals.batchMaterial", GoalItemTitle(need.item), need.PickupRemaining);
            }
            if (step == progress && step.uncertain)
            {
                var method = index.Options(active.item).FirstOrDefault(r => r.id == active.recipe);
                if (method != null && method.unlocked && method.stationPresent && method.stations.Count == 1)
                    return T("goals.recipeStation", StationName(method.stations[0]));
            }
            return null;
        }
        void DrawRemoveControls(ResourceGoal goal, float? rowCenter = null)
        {
            bool compact = rowCenter.HasValue;
            var now = Presentation.Theme.NowGame;
            float height = Px(GoalActionHeight);
            bool confirming = confirmRemove == goal.id;
            if (confirming)
            {
                var cancel = new GUIContent(T("goals.cancel"));
                var cancelRect = GoalActionRect(cancel, now.GoalRemove, rowCenter, GUILayout.ExpandWidth(true), GUILayout.Height(height));
                if (Notebook.Focus(cancelRect, GUI.Button(cancelRect, cancel, now.GoalRemove)))
                    DeferUiChange(() => confirmRemove = null);
            }
            var style = confirming ? now.GoalRemoveConfirm : now.GoalRemove;
            var label = new GUIContent(compact && !confirming ? "×" : T("goals.remove"), T("goals.remove"));
            var rect = GoalActionRect(label, style, rowCenter, GUILayout.ExpandWidth(!compact), GUILayout.MinWidth(Px(24)), GUILayout.Height(height));
            DrawRemoveGoal(goal, rect, style, confirming, label);
            if (rect.Contains(Event.current.mousePosition)) HoverHint = label.tooltip;
        }
        public void RenderGoal()
        {
            var goal = state.ActiveGoal;
            if (goal == null) return;
            var theme = Presentation.Theme.Notebook;
            var style = Presentation.Theme.Items;
            var progress = state.GoalProgress;
            Notebook.BeginBlock(style.Page);
            if (Notebook.Button(T("goals.allGoals"), style.Back)) DeferUiChange(state.OpenGoalList);
            GUILayout.Space(Px(8));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            var icon = GUILayoutUtility.GetRect(Px(36), Px(36), GUILayout.Width(Px(36)));
            if (Event.current.type == EventType.Repaint) DrawIcon(icon, goal.item);
            GUILayout.Space(Px(10));
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(GoalItemTitle(goal.item), theme.Header, GUILayout.ExpandWidth(true));
            string count = progress == null ? null : progress.CountLabel(ItemLabels.Language);
            if (count != null) GUILayout.Label(count,
                theme.ProgressCount(progress.CountAvailable, progress.CountRequired), GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            if (progress != null && progress.countsOutputStock)
                DrawOutputLocation(progress, theme, style, 0);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(12));
            if (progress == null) GUILayout.Label(T("goals.waiting"), theme.Meta);
            else
            {
                if (!progress.outputReady || goal.completed)
                    DrawRecipeDetails(goal, progress, theme, style, progress.countsOutputStock || progress.craftOnly);
                GUILayout.Space(Px(8));
                DrawGoalControls(goal, theme, style);
            }
            Notebook.EndBlock();
            GUILayout.FlexibleSpace();
        }
        void DrawRemoveGoal(ResourceGoal goal, Rect rect, GUIStyle style, bool confirming, GUIContent label)
        {
            if (!Notebook.Focus(rect, GUI.Button(rect, label, style))) return;
            DeferUiChange(() =>
            {
                if (confirming) state.RemoveGoal(goal.id);
                confirmRemove = confirming ? null : goal.id;
            });
        }
        void DrawOutputLocation(GoalProgress progress, NotebookTheme theme, ItemBrowserTheme style, float inset)
        {
            if (progress.stored == 0 && progress.carried == 0) return;
            var pickup = progress.rows.FirstOrDefault(row => row.pickup);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Space(inset);
            if (pickup == null)
                GUILayout.Label(T("goals.outputInBackpack"), theme.Meta);
            else
            {
                bool collectOnly = progress.AvailableOutput >= progress.required;
                if (!collectOnly && progress.carried > 0)
                    GUILayout.Label(T("goals.outputCarried", progress.carried) + " ·", theme.Meta, GUILayout.ExpandWidth(false));
                string link = collectOnly ? T("goals.outputPickup", pickup.Missing) : T("goals.outputStockLink", progress.stored);
                if (Notebook.Button(link, style.GoalOutputLink, GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => state.OpenGoalItem(pickup.item, true, pickup.accepted));
            }
            GUILayout.EndHorizontal();
        }
        void DrawGoalControls(ResourceGoal goal, NotebookTheme theme, ItemBrowserTheme style)
        {
            if (editingGoalId == goal.id) { DrawQuantityControl(goal, theme, style); return; }
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (Notebook.Button(T("goals.recipe"), style.Control, GUILayout.ExpandWidth(false)))
                DeferUiChange(state.OpenGoalOrigin);
            GUILayout.Space(Px(8));
            if (Notebook.Button(T("goals.editTarget"), style.Control, GUILayout.ExpandWidth(false)))
                DeferUiChange(() =>
                {
                    editingGoalId = goal.id;
                    quantity = goal.quantity.ToString();
                    editingCraftOnly = goal.craftOnly;
                    focusQuantity = true;
                });
            GUILayout.FlexibleSpace();
            DrawRemoveControls(goal);
            GUILayout.EndHorizontal();
        }
        public void RenderStep()
        {
            var theme = Presentation.Theme.Notebook;
            var style = Presentation.Theme.Items;
            var goal = state.ActiveGoal;
            var progress = state.GoalProgress;
            var step = state.ViewedGoalRecipe;
            if (progress == null || step == null || goal == null) return;
            Notebook.BeginBlock(style.Page);
            var parent = progress.stepParent != null && step != progress.stepParent ? progress.stepParent : null;
            string back = parent == null ? GoalBackLabel(state, true) : T("goals.backNamedRecipe", GoalItemTitle(parent.title), parent.StepQuantity);
            if (Notebook.Button(back, style.Back))
                DeferUiChange(() => state.OpenGoalStepView(parent != null, parent != null));
            GUILayout.Space(Px(4));
            Notebook.BeginBlock(style.OpenCard);
            var action = step == progress.focusedStep ? progress.stepAction : null;
            long quantity = step.StepQuantity;
            bool crafting = step.remaining > 0 || action == null || action.kind != "pickup";
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            var output = GUILayoutUtility.GetRect(Px(36), Px(36), GUILayout.Width(Px(36)));
            if (Event.current.type == EventType.Repaint) DrawIcon(output, step.title);
            GUILayout.Space(Px(10));
            GUILayout.Label(GoalItemTitle(step.title) + " ×" + quantity, theme.Header);
            if (!string.IsNullOrEmpty(step.recipe) &&
                Notebook.Button(T("goals.openStepRecipe"), style.GoalStepLink, GUILayout.ExpandWidth(false), GUILayout.MinHeight(Px(28))))
                DeferUiChange(state.OpenTrackedRecipe);
            GUILayout.EndHorizontal();
            if (crafting)
            {
                if (step.craftStation != null) DrawStation(goal, step, style);
                else
                {
                    var method = index.Options(step.title).FirstOrDefault(recipe => recipe.id == step.recipe);
                    if (method != null && method.stations.Count > 0)
                        GUILayout.Label(string.Join(" / ", method.stations.Select(StationName).Distinct().ToArray()), style.RecipeMeta);
                }
            }
            GUILayout.Space(Px(8));
            if (action != null && action.kind == "pickup" && action.item == step.title)
                DrawStepAction(action, style);
            var ingredients = step.rows.Where(row => !row.pickup).ToList();
            if (ingredients.Count > 0)
            {
                var first = ingredients[0];
                string source = first.handcraft ? "goals.carriedHeading" : first.stationConfirmed ? "goals.stationHeading" : "goals.totalHeading";
                IngredientHeading(T("goals.stepIngredients", quantity), T(source));
                foreach (var row in ingredients) DrawIngredientRow(row, style, step);
            }
            if (step.HasRecipeWarning)
                GUILayout.Label(GoalStatusText(step), theme.Body);
            GUILayout.Space(Px(6));
            if (Notebook.Button(T("goals.stopStep"), theme.Secondary, GUILayout.ExpandWidth(false)))
                DeferUiChange(() => { state.ClearGoalStep(parent != null); state.OpenGoalStepView(parent != null); });
            Notebook.EndBlock();
            Notebook.EndBlock();
            GUILayout.FlexibleSpace();
        }
        void DrawStepAction(GoalStepAction action, ItemBrowserTheme style)
        {
            float size = Px(28);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            var slot = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size));
            if (Event.current.type == EventType.Repaint)
                DrawIcon(new Rect(slot.x, Mathf.Round(slot.center.y - size / 2), size, size), action.item);
            GUILayout.Space(Px(8));
            GUILayout.Label(GoalItemTitle(action.item), style.GoalStepLine, GUILayout.MinHeight(size));
            GUILayout.Space(Px(8));
            GUILayout.Label(KeeperText.Ratio(Math.Min(action.carried, action.required), action.required),
                Presentation.Theme.Notebook.ProgressCount(action.carried, action.required), GUILayout.ExpandWidth(false), GUILayout.MinHeight(size));
            GUILayout.Space(Px(12));
            if (Notebook.Button(T("goals.showBoxes"), style.GoalStepLink, GUILayout.ExpandWidth(false), GUILayout.MinHeight(size)))
                DeferUiChange(() => state.OpenGoalItem(action.item, true, action.accepted));
            GUILayout.EndHorizontal();
        }
        void DrawRecipeDetails(ResourceGoal goal, GoalProgress progress, NotebookTheme theme, ItemBrowserTheme style, bool outputHeader)
        {
            if (progress == null) return;
            bool building = index.Options(goal.item).Any(r => r.id == goal.recipe && r.building);
            var ingredients = progress.rows.Where(r => !r.pickup).ToList();
            string trackedItem = goal.HasStepParent() ? goal.stepParentItem : goal.stepItem;
            var trackedRow = progress.focusedStep == null ? null :
                ingredients.FirstOrDefault(row => row.item == trackedItem) ??
                ingredients.FirstOrDefault(row => row.accepted.Contains(trackedItem));
            long trackedQuantity = goal.HasStepParent() ? goal.stepParentQuantity : goal.stepQuantity;
            if (progress.focusedStep != null && progress.focusedStep.title == trackedItem && progress.focusedStep.remaining > 0)
                trackedQuantity = progress.focusedStep.remaining;
            if (ingredients.Count > 0)
            {
                var first = ingredients[0];
                string countHeading = first.handcraft ? "goals.carriedHeading" :
                    first.stationConfirmed ? "goals.stationHeading" : "goals.totalHeading";
                IngredientHeading(T(outputHeader ? "goals.outputRemainder" : "goals.stepIngredients", progress.remaining), T(countHeading));
                foreach (var row in ingredients)
                    DrawIngredientRow(row, style, progress);
                GUILayout.Space(Px(8));
            }
            if (progress.focusedStep != null && trackedRow == null)
            {
                if (Notebook.NavigationRow(DisplayItemTitle(trackedItem), T("goals.recipeMissing", trackedQuantity),
                    Presentation.Theme.NowGame.GoalRow, theme.Meta))
                    DeferUiChange(() => state.OpenGoalStepView(true));
                GUILayout.Space(Px(8));
            }
            string craft = null;
            if (progress.remaining > 0 && progress.batches > 0)
            {
                if (building) craft = T("goals.buildMore", progress.remaining, GoalItemTitle(goal.item));
                else if (ingredients.Count == 0)
                    GUILayout.Label(T("goals.outputRemainder", progress.remaining), style.RecipeSection);
            }
            if (craft != null)
            {
                if (progress.craftStation != null) DrawStation(goal, progress, style, craft);
                else GUILayout.Label(craft, theme.Body);
                GUILayout.Space(Px(6));
            }
            else if (progress.remaining > 0 && progress.craftStation != null)
            {
                DrawStation(goal, progress, style);
                GUILayout.Space(Px(6));
            }
            if (progress.HasRecipeWarning)
            {
                GUILayout.Space(Px(4));
                GUILayout.Label(GoalStatusText(progress), theme.Body);
            }
            if (building || goal.completed)
            {
                GUILayout.Space(Px(8));
                if (Notebook.Button(T(goal.completed ? "goals.restore" : "goals.done"), style.Control, GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => state.CompleteGoal(goal.id, !goal.completed));
            }
        }
        void DrawStation(ResourceGoal goal, GoalProgress progress, ItemBrowserTheme style, string craft = null)
        {
            var station = progress.craftStation;
            if (station == null) return;
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (craft != null)
            {
                GUILayout.Label(craft, style.GoalStockSummary, GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(true));
                GUILayout.Space(Px(10));
            }
            GUILayout.Label(StationName(station.objId) + " · " + ItemLabels.ZoneName(station.zoneId),
                style.RecipeMeta, GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(true));
            if (progress.canMarkStation)
            {
                GUILayout.Space(Px(8));
                bool marked = goal.markedStationId == station.id;
                var mark = new GUIContent(T("goals.markStation"));
                var unmark = new GUIContent(T("goals.clearMark"));
                var markerStyle = marked ? style.GoalMarkerOn : style.GoalMarker;
                var size = markerStyle.CalcSize(mark);
                float width = Mathf.Ceil(Mathf.Max(size.x, markerStyle.CalcSize(unmark).x));
                var slot = GUILayoutUtility.GetRect(mark, markerStyle, GUILayout.Width(width), GUILayout.ExpandHeight(true));
                var button = new Rect(slot.x, Mathf.Round(slot.center.y - size.y / 2), width, size.y);
                if (Notebook.Focus(button, GUI.Button(button, marked ? unmark : mark, markerStyle)))
                    DeferUiChange(() => state.ToggleGoalStation(station.id));
                if (Event.current.type == EventType.Repaint && button.Contains(Event.current.mousePosition))
                    HoverHint = T(marked ? "goals.unmarkStation" : "goals.markStation");
            }
            GUILayout.EndHorizontal();
        }
        void IngredientHeading(string title, string numbers)
        {
            var style = Presentation.Theme.Items;
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(title, Presentation.Theme.Notebook.Title, GUILayout.ExpandWidth(true));
            GUILayout.Label(numbers, style.GoalCountHeading, GUILayout.ExpandWidth(false));
            GUILayout.Space(Px(26));
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
            Notebook.Rule();
            GUILayout.Space(Px(3));
        }
        void DrawIngredientRow(GoalRequirement row, ItemBrowserTheme style, GoalProgress parent)
        {
            var progress = state.GoalProgress;
            var visibleRecipe = progress.VisibleIngredientRecipe(parent, row);
            bool tracked = visibleRecipe != null;
            long missing = row.PickupRemaining;
            int toCraft = (int)Math.Min(int.MaxValue, row.ToCraft);
            bool ready = !row.uncertain && missing == 0;
            bool recipe = tracked || (!ready && state.OffersIngredientRecipe(row, true));
            bool stock = !recipe && !row.uncertain && (ready || row.HasRemoteStock);
            long available = row.stationConfirmed ? row.station : row.carried + row.stored;
            string amount = row.uncertain ? "?" : KeeperText.Ratio(Math.Min(available, row.required), row.required);
            string detail = ready ? null : recipe
                ? (toCraft > 0 ? T("goals.recipeMissing", toCraft) : T("recipes.openItemRecipe"))
                : stock && row.HasRemoteStock ? T("goals.pickupMissing", missing) : T("goals.getIngredient");
            if (row.uncertain) detail = T("goals.getIngredient");
            var theme = Presentation.Theme.Notebook;
            var hit = GUILayoutUtility.GetRect(0, Px(ready ? 38 : 51), GUILayout.ExpandWidth(true));
            if (Notebook.Focus(hit, GUI.Button(hit, GUIContent.none, style.GoalItemRow.Background)))
            {
                if (tracked)
                    DeferUiChange(() => state.OpenGoalStepView(true, visibleRecipe == progress.stepParent));
                else DeferUiChange(() => state.OpenGoalItem(row.item, stock, row.accepted, recipe ? toCraft : 0, parent));
            }
            float axis = hit.center.y - (ready ? 0 : Px(7));
            float textX = hit.x + Px(43);
            var amountStyle = theme.ProgressCount(available, row.uncertain ? 0 : row.required);
            float countWidth = Mathf.Max(Px(35), amountStyle.CalcSize(new GUIContent(amount)).x);
            var countRect = new Rect(hit.xMax - Px(26) - countWidth, axis - Px(12), countWidth, Px(24));
            var qualities = ItemQualities.ForVariants(row.item, row.accepted);
            int stars = 0;
            for (int i = 1; i <= 3; i++) if (qualities.Contains(i)) stars++;
            float titleWidth = Mathf.Max(1, countRect.x - textX - Px(10 + stars * 18));
            string full = DisplayItemTitle(row.item);
            string fitted = Notebook.FitSingleLine(full, theme.TitleSingleLine, titleWidth);
            if (Event.current.type == EventType.Repaint)
            {
                DrawIcon(new Rect(hit.x + Px(5), hit.center.y - Px(14), Px(28), Px(28)), row.item);
                GUI.Label(new Rect(textX, axis - Px(11), titleWidth, Px(22)), fitted, theme.TitleSingleLine);
                float starX = textX + theme.TitleSingleLine.CalcSize(new GUIContent(fitted)).x + Px(3);
                for (int i = 1; i <= 3; i++) if (qualities.Contains(i))
                { style.DrawQualityMark(new Rect(starX, axis - Px(9), Px(18), Px(18)), i); starX += Px(18); }
                if (detail != null) GUI.Label(new Rect(textX, axis + Px(8), Mathf.Max(1, hit.xMax - textX - Px(8)), Px(19)), detail, theme.Meta);
                GUI.Label(countRect, amount, amountStyle);
                GUI.Label(new Rect(hit.xMax - Px(23), axis - Px(12), Px(20), Px(24)), "›", theme.Arrow);
                if (fitted != full && hit.Contains(Event.current.mousePosition)) HoverHint = full;
            }
        }
        void DrawQuantityControl(ResourceGoal goal, NotebookTheme theme, ItemBrowserTheme style)
        {
            var method = index.Options(goal.item).FirstOrDefault(recipe => recipe.id == goal.recipe);
            bool canChoose = ResourceGoals.SupportsCraftOnly(method);
            if (canChoose)
            {
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                if (Notebook.Button(T("goals.modeHave"), editingCraftOnly ? style.Control : style.SelectedControl, GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => editingCraftOnly = false);
                GUILayout.Space(Px(5));
                if (Notebook.Button(T("goals.modeCraft"), editingCraftOnly ? style.SelectedControl : style.Control, GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => editingCraftOnly = true);
                GUILayout.EndHorizontal();
                GUILayout.Space(Px(6));
            }
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(T(canChoose ? (editingCraftOnly ? "goals.targetBatch" : "goals.targetStock") : "goals.quantity"), theme.Body, GUILayout.ExpandWidth(false));
            GUILayout.Space(Px(6));
            var evt = Event.current;
            bool keyDown = GUI.enabled && evt.type == EventType.KeyDown;
            bool enter = keyDown && GUI.GetNameOfFocusedControl() == "KeeperGoalQuantity" &&
                (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter);
            bool escape = keyDown && evt.keyCode == KeyCode.Escape;
            if (enter || escape) evt.Use();
            GUI.SetNextControlName("KeeperGoalQuantity");
            quantity = GUILayout.TextField(quantity, 4, theme.Search, GUILayout.Width(Px(64)));
            if (focusQuantity && Event.current.type == EventType.Repaint)
            { GUI.FocusControl("KeeperGoalQuantity"); focusQuantity = false; }
            int value;
            bool valid = KeeperPlanState.Quantity(quantity, out value);
            GUILayout.Space(Px(6));
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && valid;
            bool apply = Notebook.Button(T("goals.saveTarget"), style.Control, GUILayout.ExpandWidth(false));
            GUI.enabled = enabled;
            if ((apply || enter) && valid)
                DeferUiChange(() => { state.SetGoalTarget(goal.id, value, editingCraftOnly); editingGoalId = null; GUI.FocusControl(null); });
            GUILayout.Space(Px(6));
            if (Notebook.Button(T("goals.cancel"), theme.Secondary, GUILayout.ExpandWidth(false)) || escape)
                DeferUiChange(() => { editingGoalId = null; GUI.FocusControl(null); });
            GUILayout.EndHorizontal();
        }
    }
}
