using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    public sealed class GoalHud : OverlayPanel, IDisposable
    {
        readonly IGoalsPanelState state;
        NotebookTheme theme;
        ItemBrowserTheme items;
        GUIStyle frame, gripLabel, goalTitle, questTitle, body, small, status, questStatus, count, button, itemButton, itemLink;
        GUIStyle materialTitle, materialAmount, detailText, pickupText, craftText, pickupAmount;
        float scale;
        Rect bounds;
        bool shown, collapsed, compactItem, worldLabels;
        bool? collapseWhileWorldLabels;
        GoalRequirement[] rows = new GoalRequirement[0];
        GoalProgress progress, focus;
        GoalStepAction action;
        int total;
        string questStatusText;
        float questStatusWidth, questStatusHeight, questHeaderHeight;
        float panelContentHeight, contentWidth, activeHeight;
        bool trackedView, placeDirty;
        Vector2 scroll;
        string language;
        readonly List<ResourceGoal> pinnedGoals = new List<ResourceGoal>();
        sealed class TrackedLine
        {
            public string item, amount, detail;
            public int depth;
            public float height, detailHeight, amountWidth;
            public GoalRequirement requirement;
            public GoalProgress owner;
            public bool stock, ready, pickupCaption;
            public int craftQuantity;
            public GoalProgress recipe;
            public GoalStepAction ingredient;
        }
        readonly List<TrackedLine> lines = new List<TrackedLine>();
        // For each visible depth, keep the end of the last connector from that parent.
        readonly List<float> branchEnds = new List<float>();
        GoalProgress lineSource;
        float linesWidth, linesHeight;
        GoalRequirement outputPickup;
        string recipeStatus;
        bool includeCollected;
        public GoalHud(OverlayPresentation p, IGoalsPanelState state) : base(p) { this.state = state; }
        public bool Contains(Vector2 point) { return shown && bounds.Contains(point) && !NativeQuestHud.HasActiveInteraction(); }
        public bool Overlaps(Rect rect) { return shown && bounds.Overlaps(rect) && !NativeQuestHud.HasActiveInteraction(); }
        public void Hide() { shown = false; }
        public void Dispose() { Hide(); if (theme != null) theme.Dispose(); theme = null; }
        float S(float value) { return Mathf.Round(value * scale); }
        float IconLeft(int depth) { return S(10 + 22 * depth); }
        float IconSize(int depth) { return S(depth == 0 ? 24 : 21); }
        float TitleLeft(int depth) { return S(42 + 22 * depth); }
        float CountRight(float width) { return width - S(38); }
        float NoteWidth(float width) { return Mathf.Max(1, width - IconLeft(1) - S(10)); }
        public void Render(GameSnapshot snapshot, bool showWorldLabels, Rect? notebook)
        {
            var h = state.GoalHud;
            worldLabels = showWorldLabels;
            if (!worldLabels) collapseWhileWorldLabels = null;
            collapsed = worldLabels ? collapseWhileWorldLabels ?? true : h.collapsed;
            var goal = state.ActiveGoal;
            if (!h.visible || snapshot == null || !snapshot.gameStarted || MainGame.paused ||
                NativeQuestHud.HasActiveInteraction())
            { Hide(); return; }
            pinnedGoals.Clear();
            foreach (var candidate in state.ResourceGoals)
                if (!candidate.hiddenFromHud) pinnedGoals.Add(candidate);
            if (pinnedGoals.Count == 0) { Hide(); return; }
            if (language != snapshot.language) lineSource = null;
            language = snapshot.language;
            compactItem = collapsed || goal == null || goal.hiddenFromHud;
            float nextScale = Mathf.Min(h.scale / 100f, Mathf.Max(.25f, Screen.width / 300f));
            if (theme == null || scale != nextScale)
            {
                if (theme != null) theme.Dispose();
                scale = nextScale;
                theme = new NotebookTheme(Resources.GetBuiltinResource<Font>("Arial.ttf"), scale);
                items = new ItemBrowserTheme(theme);
                frame = theme.Frame(NotebookPalette.Page, NotebookPalette.SteelEdge, 10, 10);
                gripLabel = new GUIStyle(theme.Body) { alignment = TextAnchor.MiddleLeft, wordWrap = false };
                body = new GUIStyle(theme.Body) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
                goalTitle = new GUIStyle(body) { fontStyle = FontStyle.Bold };
                questTitle = new GUIStyle(goalTitle) { wordWrap = true, alignment = TextAnchor.UpperLeft };
                small = new GUIStyle(theme.Meta) { wordWrap = false, clipping = TextClipping.Clip };
                status = new GUIStyle(theme.Meta);
                questStatus = new GUIStyle(status);
                questStatus.hover.textColor = theme.Link.normal.textColor;
                questStatus.active.textColor = theme.Link.normal.textColor;
                questStatusText = null;
                count = new GUIStyle(body) { alignment = TextAnchor.MiddleRight };
                button = theme.Text(16, NotebookPalette.Muted);
                button.alignment = TextAnchor.MiddleCenter;
                button.hover.textColor = button.focused.textColor = button.active.textColor = NotebookPalette.Ink;
                itemButton = new GUIStyle();
                itemButton.hover.background = itemButton.focused.background =
                    theme.Fill(Color.Lerp(NotebookPalette.Page, NotebookPalette.RowHover, .6f));
                itemButton.active.background = theme.Fill(NotebookPalette.RowHover);
                itemLink = new GUIStyle(theme.Text(12, NotebookPalette.Amber)) { wordWrap = false, clipping = TextClipping.Clip };
                materialTitle = new GUIStyle(theme.Body) { alignment = TextAnchor.MiddleLeft };
                materialAmount = new GUIStyle(theme.Text(13, NotebookPalette.Amber)) { alignment = TextAnchor.MiddleRight, wordWrap = false };
                detailText = new GUIStyle(theme.Meta) { alignment = TextAnchor.MiddleLeft };
                pickupText = new GUIStyle(detailText);
                pickupText.normal.textColor = NotebookPalette.Pickup;
                craftText = new GUIStyle(detailText);
                craftText.normal.textColor = NotebookPalette.Amber;
                pickupAmount = new GUIStyle(materialAmount);
                pickupAmount.normal.textColor = NotebookPalette.Pickup;
                lineSource = null;
            }
            progress = state.GoalProgress;
            focus = progress == null || progress.outputReady ? null : progress.focusedStep;
            action = focus == null ? null : progress.stepAction;
            trackedView = !compactItem && goal.task == null && progress != null && !progress.outputReady &&
                (focus != null || progress.ReadyInStorage != null || progress.batches > 0 && progress.rows.Count > 0);
            var visibleRows = compactItem || trackedView || progress == null || progress.outputReady ? new GoalRequirement[0]
                : progress.rows.Where(r => h.showCollected || r.uncertain ||
                    (r.stationConfirmed && !r.pickup ? r.station < r.required : r.Missing > 0)).ToArray();
            total = visibleRows.Length;
            rows = visibleRows.Take(6).ToArray();
            float width = Math.Min(S(380), Screen.width);
            bool inventoryReady = progress != null && progress.status == "goals.ready" && progress.outputReady;
            // Reserve a scrollbar only when needed. Measure details at the available width.
            float maxHeight = Mathf.Max(S(75), Screen.height * .65f);
            float grip = S(30);
            contentWidth = width;
            float contentHeight = S(collapsed || total == 0 ? 82 : 120 + rows.Length * 48 + (total > rows.Length ? 25 : 0));
            if (compactItem || inventoryReady) contentHeight = S(42);
            if (!compactItem && trackedView)
            {
                MeasureLines(width, h.showCollected);
                contentHeight = S(46) + linesHeight;
            }
            else if (!compactItem && goal.task != null)
            {
                string text = progress == null ? T("goals.waiting") : progress.QuestCompactCaption(snapshot.language);
                MeasureQuestCaption(text, width);
                MeasureQuestHeader(goal, width);
                contentHeight = QuestContentHeight();
            }
            activeHeight = contentHeight;
            panelContentHeight = S(42) * pinnedGoals.Count + (compactItem ? 0 : activeHeight - S(42));
            if (panelContentHeight + grip > maxHeight)
            {
                contentWidth = Mathf.Max(S(80), width - GUI.skin.verticalScrollbar.fixedWidth - S(6));
                if (!compactItem && trackedView)
                {
                    MeasureLines(contentWidth, h.showCollected);
                    activeHeight = S(46) + linesHeight;
                }
                else if (!compactItem && goal.task != null)
                {
                    MeasureQuestCaption(questStatusText, contentWidth);
                    MeasureQuestHeader(goal, contentWidth);
                    activeHeight = QuestContentHeight();
                }
                panelContentHeight = S(42) * pinnedGoals.Count + (compactItem ? 0 : activeHeight - S(42));
            }
            float height = Mathf.Min(maxHeight, panelContentHeight + grip);
            // The original default was saved as ordinary coordinates. Keep manually placed panels where they are.
            bool automatic = h.x == GoalHudSettings.DefaultX && h.y == GoalHudSettings.DefaultY;
            float x = automatic ? Screen.width - width - S(12) : h.x;
            float y = automatic ? Mathf.Max(Screen.height * .14f, S(60)) : h.y;
            bounds = new Rect(Mathf.Clamp(x, 0, Math.Max(0, Screen.width - width)), Mathf.Clamp(y, 0, Math.Max(0, Screen.height - height)), width, Math.Min(height, Screen.height));
            if (notebook.HasValue && bounds.Overlaps(notebook.Value)) { Hide(); return; }
            shown = true;
            var color = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = new Color(1, 1, 1, h.opacity / 100f);
                var moved = GUI.Window(197599141, bounds, Draw, "", frame);
                if (moved.position != bounds.position)
                { h.x = moved.x; h.y = moved.y; bounds = moved; placeDirty = true; }
                if (placeDirty && Event.current.rawType == EventType.MouseUp)
                { state.SaveGoalHud(); placeDirty = false; }
            }
            finally { GUI.backgroundColor = color; }
        }
        static float TextHeight(GUIStyle style, string text, float width)
        { return Mathf.Ceil(style.CalcHeight(new GUIContent(text), Mathf.Max(1, width))); }
        void MeasureQuestCaption(string text, float width)
        {
            float available = NoteWidth(width);
            if (text != questStatusText || available != questStatusWidth)
            {
                questStatusText = text; questStatusWidth = available;
                questStatusHeight = text == null ? 0f : TextHeight(questStatus, text, available);
            }
        }
        static bool HasQuestOwner(string npc) { return !string.IsNullOrEmpty(npc) && npc != "player"; }
        float QuestTitleTop(string npc) { return S(HasQuestOwner(npc) ? 17 : 7); }
        void MeasureQuestHeader(ResourceGoal goal, float width)
        {
            string title = progress == null ? state.QuestGoalTitle(goal.task, language) : progress.title;
            float top = QuestTitleTop(progress == null ? null : progress.npc);
            float textWidth = CountRight(width) - TitleLeft(0) - S(5);
            questHeaderHeight = Mathf.Max(S(42), top + TextHeight(questTitle, title, textWidth) + S(5));
        }
        float QuestRowsTop() { return questHeaderHeight + S(2) + (questStatusText == null ? 0 : questStatusHeight + S(7)); }
        float QuestContentHeight()
        {
            if (total == 0) return questStatusText == null ? questHeaderHeight : QuestRowsTop();
            return QuestRowsTop() + S(4 + rows.Length * 48 + (total > rows.Length ? 27 : 0));
        }
        void MeasureLines(float width, bool showCollected)
        {
            if (lineSource == progress && width == linesWidth && includeCollected == showCollected) return;
            if (lineSource != progress || includeCollected != showCollected)
            {
                lineSource = progress;
                includeCollected = showCollected;
                lines.Clear();
                AddIngredients(progress, 1, showCollected);
                outputPickup = progress.rows.FirstOrDefault(row => row.pickup);
                bool hiddenByFilter = !showCollected && lines.Count == 0 && progress.rows.Any(row => !row.pickup);
                if (progress.HasRecipeWarning || progress.status == "goals.build") recipeStatus = GoalStatusText(progress);
                else recipeStatus = hiddenByFilter ? T("goals.collectedHidden") : null;
            }
            linesWidth = width;
            linesHeight = 0;
            foreach (var line in lines)
            {
                line.amountWidth = Mathf.Ceil(LineAmountStyle(line).CalcSize(new GUIContent(line.amount)).x) + S(2);
                float titleLeft = TitleLeft(line.depth);
                float textWidth = Mathf.Max(1, CountRight(width) - line.amountWidth - S(6) - titleLeft);
                line.detailHeight = line.detail == null ? 0 : TextHeight(detailText, line.detail, width - titleLeft - S(10)) + S(2);
                line.height = Mathf.Max(S(26), TextHeight(materialTitle, GoalItemTitle(line.item), textWidth)) + line.detailHeight + S(4);
                linesHeight += line.height;
            }
            if (outputPickup != null) linesHeight += S(29);
            if (recipeStatus != null) linesHeight += TextHeight(status, recipeStatus, NoteWidth(width)) + S(5);
        }
        void AddIngredients(GoalProgress owner, int depth, bool showCollected)
        {
            // Only descend into the production step the player actually chose.
            var branch = progress.TrackedChild(owner);
            foreach (var row in owner.IngredientsForHud(showCollected))
            {
                if (branch != null && branch.destinationRequirement == row)
                {
                    long? take = progress.SeparatePickupAmount(owner, row);
                    if (take.HasValue)
                        lines.Add(new TrackedLine { item = row.item, amount = T("goals.takeN", take.Value),
                            requirement = row, owner = owner, stock = true, pickupCaption = true, depth = depth });
                    AddBranch(branch, depth, showCollected);
                    branch = null;
                }
                else AddIngredient(owner, row, depth);
            }
            // Older goals can have a selected method whose parent requirement has changed.
            if (branch != null) AddBranch(branch, depth, showCollected);
        }
        void AddIngredient(GoalProgress owner, GoalRequirement row, int depth)
        {
            bool ready = !row.uncertain && row.PickupRemaining == 0;
            bool stock = !row.uncertain && row.HasRemoteStock && !ready;
            int craft = !ready && !stock && state.OffersIngredientRecipe(row, true)
                ? (int)Math.Min(int.MaxValue, row.ToCraft) : 0;
            long take = stock ? Math.Min(row.PickupRemaining, row.sources.Where(s => !s.availableAtStation).Sum(s => s.count)) : 0;
            string detail = ready ? null : stock ? T("goals.takeN", take) :
                craft > 0 ? T("goals.makeN", craft) : T("goals.getIngredient");
            lines.Add(new TrackedLine { item = row.item, amount = Amount(row), detail = detail,
                requirement = row, owner = owner, craftQuantity = craft, stock = stock, ready = ready, depth = depth });
        }
        void AddBranch(GoalProgress recipe, int depth, bool showCollected)
        {
            var need = recipe.destinationRequirement;
            bool fetch = recipe.remaining == 0 && recipe == focus && action != null && action.item == recipe.title && action.kind == "pickup";
            long qty = fetch ? Math.Min(action.stored, Math.Max(0, action.required - action.carried)) : recipe.StepQuantity;
            string verb = T(fetch ? "goals.takeN" : "goals.makeN", qty);
            lines.Add(new TrackedLine { item = need == null ? recipe.title : need.item, amount = need == null ? verb : Amount(need),
                detail = need == null ? null : verb, requirement = need, recipe = recipe, stock = fetch, ingredient = fetch ? action : null, depth = depth });
            AddIngredients(recipe, depth + 1, showCollected);
        }
        void DrawHeader(ResourceGoal goal, bool expanded)
        {
            var summary = state.ProgressForGoal(goal);
            string npc = summary == null ? null : summary.npc;
            bool expandedQuest = goal.task != null && expanded;
            string label = goal.task == null ? GoalItemTitle(goal.item)
                : summary == null ? state.QuestGoalTitle(goal.task, language) : summary.title;
            // Once the materials are visible, their own counts replace the row total.
            // Crafted and stocked quantities still describe the output.
            bool showCount = summary != null && !expandedQuest &&
                (!expanded || summary.completed || summary.craftOnly || summary.countsOutputStock);
            string amount = showCount ? summary.CountLabel(language) : null;
            float right = CountRight(contentWidth);
            GUIStyle numberStyle = amount == null ? count : theme.ProgressCount(summary.CountAvailable, summary.CountRequired);
            float countWidth = amount == null ? 0 : Mathf.Min(contentWidth * .50f,
                Mathf.Ceil(numberStyle.CalcSize(new GUIContent(amount)).x) + S(4));
            var hit = new Rect(S(5), 0, right - S(5), expandedQuest ? questHeaderHeight - S(2) : S(40));
            if (GUI.Button(hit, new GUIContent("", label), itemButton))
                DeferUiChange(() =>
                {
                    if (state.ActiveGoal != goal) state.ActivateGoal(goal.id);
                    if (goal.task != null) state.OpenGoalOrigin();
                    else state.OpenGoalStepView(false);
                });
            if (Event.current.type == EventType.Repaint)
            {
                var icon = new Rect(IconLeft(0), S(9), IconSize(0), IconSize(0));
                if (goal.task == null) DrawIcon(icon, goal.item);
                else DrawQuestIcon(icon, npc);
            }
            string metric = amount == null || summary.completed && !summary.craftOnly && !summary.countsOutputStock ? null :
                T(summary.craftOnly ? "goals.madeLabel" : summary.countsOutputStock ? "goals.stockLabel" : "goals.rowsLabel");
            float metricWidth = metric == null ? 0 : Mathf.Ceil(small.CalcSize(new GUIContent(metric)).x) + S(10);
            float titleWidth = Mathf.Max(1, right - countWidth - metricWidth - S(5) - TitleLeft(0));
            string owner = HasQuestOwner(npc) ? NPCName(npc) : null;
            if (owner != null)
                GUI.Label(new Rect(TitleLeft(0), S(1), titleWidth, S(17)), theme.Layout.FitSingleLine(owner, small, titleWidth), small);
            if (expandedQuest)
            {
                float top = QuestTitleTop(npc);
                GUI.Label(new Rect(TitleLeft(0), top, titleWidth, questHeaderHeight - top), label, questTitle);
            }
            else
            {
                var title = owner == null ? new Rect(TitleLeft(0), 0, titleWidth, S(40))
                    : new Rect(TitleLeft(0), S(16), titleWidth, S(24));
                GUI.Label(title, theme.Layout.FitSingleLine(label, goalTitle, titleWidth), goalTitle);
            }
            if (metric != null)
                GUI.Label(new Rect(right - countWidth - metricWidth, (S(40) - small.lineHeight) * .5f,
                    metricWidth, small.lineHeight + S(2)), metric, small);
            if (amount != null)
                GUI.Label(new Rect(right - countWidth, 0, countWidth, S(40)),
                    amount, numberStyle);
            bool details = summary == null || goal.task != null || !summary.outputReady || summary.status != "goals.ready";
            if (details && GUI.Button(new Rect(right + S(2), S(4), S(31), S(32)), NotebookLayout.DisclosureMark(expanded), button))
                DeferUiChange(() =>
                {
                    if (state.ActiveGoal != goal) state.ActivateGoal(goal.id);
                    if (worldLabels) collapseWhileWorldLabels = expanded;
                    else { state.GoalHud.collapsed = expanded; state.SaveGoalHud(); }
                });
        }
        void DrawTrackedLines()
        {
            float y = S(42);
            bool repaint = Event.current.type == EventType.Repaint;
            if (repaint)
            {
                branchEnds.Clear();
                branchEnds.Add(S(9) + IconSize(0) + S(2));
            }
            foreach (var line in lines)
            {
                int depth = line.depth;
                float size = IconSize(depth), left = IconLeft(depth);
                float mainHeight = line.height - line.detailHeight - S(4);
                float center = Mathf.Round(y + S(2) + mainHeight / 2);
                float hitLeft = left - S(3);
                var hit = new Rect(hitLeft, y, contentWidth - S(8) - hitLeft, line.height);
                string hint = line.stock ? "goals.showBoxes" : line.recipe != null || line.craftQuantity > 0
                    ? "goals.hudOpenRecipe" : "goals.getIngredient";
                if (!line.ready && GUI.Button(hit, new GUIContent("", T(hint)), itemButton)) OpenLine(line);
                if (repaint)
                {
                    var icon = new Rect(left, center - size / 2, size, size);
                    float parentX = IconLeft(depth - 1) + IconSize(depth - 1) / 2;
                    theme.Layout.TreeConnector(parentX, branchEnds[depth - 1], icon, theme.Fill(NotebookPalette.SteelEdge));
                    branchEnds[depth - 1] = center;
                    float childStart = icon.yMax + S(2);
                    if (branchEnds.Count == depth) branchEnds.Add(childStart);
                    else branchEnds[depth] = childStart;
                    DrawIcon(icon, line.item);
                    float textX = TitleLeft(depth);
                    float right = CountRight(contentWidth);
                    GUI.Label(new Rect(textX, y + S(2), Mathf.Max(1, right - line.amountWidth - S(6) - textX), mainHeight),
                        GoalItemTitle(line.item), materialTitle);
                    GUI.Label(new Rect(right - line.amountWidth, y + S(2), line.amountWidth, mainHeight), line.amount, LineAmountStyle(line));
                    if (!line.ready) GUI.Label(new Rect(right + S(2), y + S(2), S(31), mainHeight), "›", button);
                    if (line.detail != null)
                        GUI.Label(new Rect(textX, y + mainHeight + S(3), contentWidth - textX - S(10), line.detailHeight), line.detail,
                            line.stock ? pickupText : line.craftQuantity > 0 || line.recipe != null ? craftText : detailText);
                }
                y += line.height;
            }
            float inset = IconLeft(1), availableWidth = NoteWidth(contentWidth);
            if (outputPickup != null)
            {
                var pickup = outputPickup;
                if (GUI.Button(new Rect(inset, y, availableWidth, S(26)), T("goals.outputPickup", pickup.Missing), itemLink))
                    DeferUiChange(() => { state.OpenGoalStepView(false); state.OpenGoalItem(pickup.item, true, pickup.accepted); });
            }
            if (recipeStatus != null)
            {
                if (outputPickup != null) y += S(29);
                GUI.Label(new Rect(inset, y, availableWidth, TextHeight(status, recipeStatus, availableWidth) + S(4)),
                    recipeStatus, status);
            }
        }
        void OpenLine(TrackedLine line)
        {
            var root = progress;
            DeferUiChange(() =>
            {
                if (line.recipe == null && line.requirement != null)
                {
                    var owner = line.owner;
                    state.OpenGoalStepView(owner != root, owner == root.stepParent);
                    state.OpenGoalItem(line.item, line.stock, line.requirement.accepted, line.craftQuantity, owner);
                }
                else if (line.ingredient != null)
                {
                    state.OpenGoalStepView(true, line.recipe == root.stepParent);
                    state.OpenGoalItem(line.ingredient.item, true, line.ingredient.accepted, parent: line.recipe);
                }
                else state.OpenGoalStepView(true, line.recipe == root.stepParent);
            });
        }
        void Draw(int id)
        {
            float grip = S(30);
            if (Event.current.type == EventType.Repaint)
            {
                var ink = theme.Fill(NotebookPalette.Muted);
                GUI.DrawTexture(new Rect(S(12), S(12), S(12), S(2)), ink);
                GUI.DrawTexture(new Rect(S(12), S(17), S(12), S(2)), ink);
            }
            GUI.Label(new Rect(S(32), S(2), bounds.width - S(44), grip - S(2)),
                new GUIContent(T("goals.hudHeader"), T("goals.move")), gripLabel);
            var view = new Rect(0, grip, bounds.width, bounds.height - grip);
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, contentWidth, panelContentHeight));
            float y = 0;
            foreach (var goal in pinnedGoals)
            {
                if (y > 0 && Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(new Rect(S(10), y - S(1), contentWidth - S(20), Mathf.Max(1, S(1))), theme.Fill(NotebookPalette.SteelEdge));
                bool expanded = !compactItem && goal == state.ActiveGoal;
                float height = expanded ? activeHeight : S(42);
                GUI.BeginGroup(new Rect(0, y, contentWidth, height));
                DrawHeader(goal, expanded);
                if (expanded)
                {
                    if (trackedView) DrawTrackedLines();
                    else DrawGoalStatus(goal);
                }
                GUI.EndGroup();
                y += height;
            }
            GUI.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, bounds.width, grip));
        }
        void DrawGoalStatus(ResourceGoal goal)
        {
            bool inventoryReady = progress != null && progress.outputReady && progress.status == "goals.ready";
            bool quest = goal.task != null;
            string statusText = progress == null ? T("goals.waiting") : progress.status == null ? "" : GoalStatusText(progress);
            if (progress != null && (progress.status == "goals.collect" || progress.status == "goals.craft"))
            {
                var pickup = progress.rows.FirstOrDefault(row => row.pickup);
                if (pickup != null && progress.batches > 0)
                    statusText = T("goals.hudPickupCraft", pickup.Missing, progress.remaining);
                else if (pickup != null && progress.rows.Count == 1)
                    statusText = T("goals.hudPickup", pickup.Missing);
                else if (progress.status == "goals.craft")
                    statusText = T("goals.craftMore", progress.remaining);
            }
            if (progress != null && progress.stationReady)
                statusText += " · " + StationName(progress.craftStation.objId);
            float inset = IconLeft(1), available = NoteWidth(contentWidth);
            if (quest)
            {
                var statusRect = new Rect(inset, questHeaderHeight + S(2), available, questStatusHeight);
                if (questStatusText != null && GUI.Button(statusRect, questStatusText, questStatus))
                    DeferUiChange(state.OpenGoalOrigin);
            }
            else if (!inventoryReady) GUI.Label(new Rect(inset, S(38), available, S(36)), statusText, status);
            if (!collapsed && total > 0)
            {
                if (!quest) GUI.Label(new Rect(inset, S(80), available, S(22)), T("goals.progress"), small);
                float parentX = IconLeft(0) + IconSize(0) / 2, branchEnd = S(9) + IconSize(0) + S(2);
                float textX = TitleLeft(1), right = CountRight(contentWidth);
                float rowY = quest ? QuestRowsTop() : S(105);
                foreach (var row in rows)
                {
                    bool stored = row.stored > 0 && (!quest || row.Missing > 0);
                    string caption = T(stored ? "goals.showBoxes" : "goals.hudOpenRecipe");
                    var hit = new Rect(inset - S(3), rowY - S(2), available + S(3), S(46));
                    if (GUI.Button(hit, new GUIContent("", caption), itemButton))
                        DeferUiChange(() => state.OpenGoalItem(row.item, stored, row.accepted));
                    var icon = new Rect(inset, rowY + S(2), IconSize(1), IconSize(1));
                    if (Event.current.type == EventType.Repaint)
                    {
                        theme.Layout.TreeConnector(parentX, branchEnd, icon, theme.Fill(NotebookPalette.SteelEdge));
                        DrawIcon(icon, row.item);
                        branchEnd = Mathf.Round(icon.center.y);
                    }
                    string amount = Amount(row);
                    var numberStyle = AmountStyle(row);
                    float numberWidth = Math.Max(S(64), numberStyle.CalcSize(new GUIContent(amount)).x);
                    var qualities = ItemQualities.ForVariants(row.item, row.accepted);
                    int stars = Enumerable.Range(1, 3).Count(q => qualities.Contains(q));
                    float nameWidth = Math.Max(0, right - textX - S(8 + stars * 20) - numberWidth);
                    string name = theme.Layout.FitSingleLine(DisplayItemTitle(row.item), body, nameWidth);
                    GUI.Label(new Rect(textX, rowY, nameWidth, S(24)), name, body);
                    float starX = textX + S(4) + body.CalcSize(new GUIContent(name)).x;
                    for (int q = 1; q <= 3; q++) if (qualities.Contains(q))
                    { items.DrawQualityMark(new Rect(starX, rowY, S(20), S(20)), q); starX += S(20); }
                    GUI.Label(new Rect(right - numberWidth, rowY, numberWidth, S(24)), amount, numberStyle);
                    float captionWidth = contentWidth - textX - S(10);
                    GUI.Label(new Rect(textX, rowY + S(24), captionWidth, S(20)),
                        theme.Layout.FitSingleLine(caption, itemLink, captionWidth), itemLink);
                    rowY += S(48);
                }
                if (total > rows.Length && GUI.Button(new Rect(inset, rowY, available, S(24)),
                    T("goals.more", total - rows.Length), small)) DeferUiChange(state.OpenGoals);
            }
        }
        static long Available(GoalRequirement row)
        {
            return !row.pickup && row.stationConfirmed && !row.handcraft ? row.station : row.carried;
        }
        GUIStyle LineAmountStyle(TrackedLine line)
        {
            if (line.pickupCaption || (line.requirement == null && line.stock)) return pickupAmount;
            return line.requirement == null ? materialAmount : AmountStyle(line.requirement);
        }
        GUIStyle AmountStyle(GoalRequirement row)
        {
            return theme.ProgressCount(Available(row), row.uncertain ? 0 : row.required);
        }
        static string Amount(GoalRequirement row)
        {
            return row.uncertain ? row.carried + " / ?" : KeeperText.Ratio(Math.Min(Available(row), row.required), row.required);
        }

    }
}
