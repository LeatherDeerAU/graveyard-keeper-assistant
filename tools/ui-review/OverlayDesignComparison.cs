using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Features.Inventory;

namespace KeeperAssistantMod.UI
{
    // One collector, a frozen catalog/snapshot, and a shared scratch navigation state.
    // Each rendering has its own scroll; neither can write settings or issue game commands.
    public sealed class OverlayDesignComparison : IDisposable
    {
        readonly OverlayContext context;
        readonly Action<int, bool> accept;
        DesignReviewState state;
        OverlayPresentation presentation;
        QuestPanel baseline;
        NowPanelCandidate nowCandidate;
        NowPanelBaseline nowBaseline;
        RecipesPanelBaseline recipesBaseline;
        RecipesPanel recipesCandidate;
        InventoryPanel inventoryBaseline;
        InventoryPanelCandidate inventoryCandidate;
        Action pending;
        string previousQuery;
        GUIStyle windowStyle, panelStyle, reviewHeading;
        NotebookTheme reviewHeadingOwner;
        Rect window;
        bool sideBySide;
        static readonly string[] Modes = { "A · Было", "B · Стало", "Рядом" };
        static readonly string[] ItemTabs = { "Рецепты", "Запасы" };
        static readonly int[] Percents = { 100, 125, 150, 200 };
        public bool Active { get { return state != null && state.active; } }
        public bool HasState { get { return state != null; } }
        public void Close() { if (state != null) state.active = false; }
        public bool ContainsPointer(Vector2 position) { return Active && (window.width == 0 || window.Contains(position)); }
        float Scale { get { return presentation.Theme.Scale; } }
        // Kept from the retired game-styled theme so baseline panels keep their look.
        GUIStyle ReviewHeading
        {
            get
            {
                if (reviewHeading == null || reviewHeadingOwner != presentation.Theme.Notebook)
                {
                    reviewHeadingOwner = presentation.Theme.Notebook;
                    reviewHeading = new GUIStyle(presentation.Theme.Text) { fontSize = (int)Px(14), fontStyle = FontStyle.Bold };
                    reviewHeading.normal.textColor = new Color(.87f, .79f, .60f);
                }
                return reviewHeading;
            }
        }
        float Px(float n) { return presentation.Theme.Px(n); }
        public OverlayDesignComparison(OverlayContext context, Action<int, bool> accept)
        {
            this.context = context;
            this.accept = accept;
        }
        public void Open(int tab)
        {
            if (context.Snapshot == null || !context.Snapshot.gameStarted) return;
            state = DesignReviewState.Capture(context.Snapshot, context.Catalog.Recipes,
                context.Session, context.Session.State.activeSaveKey, context.Session.State.settings.scalePercent);
            state.tab = Math.Max(0, Math.Min(3, tab));
            state.baselineScroll = state.candidateScroll = tab == 2 ? state.craft.y : tab == 3 ? state.stock.y : state.search.y;
            Bind();
        }
        void Bind()
        {
            if (presentation != null) presentation.Theme.Dispose();
            var index = new RecipeIndex();
            index.Refresh(state.recipes, 1);
            var labels = new ItemLabels(index);
            var quests = new QuestGuideService(labels.Name, index, ItemLabels.StationName, GJL.L);
            state.questGuide = quests;
            state.snapshot.inventoryIndex = new SnapshotInventory(state.snapshot);
            quests.Prepare(state.snapshot);
            presentation = new OverlayPresentation(labels, context.Presentation.Icons);
            // Quests are navigation within the Now experiment, not a second design comparison.
            // Use the accepted panel on both sides, including after refresh and hot reload.
            baseline = new QuestPanel(presentation, state, quests, id => state.NavigationNotice());
            nowBaseline = new NowPanelBaseline(presentation, state, quests);
            nowCandidate = new NowPanelCandidate(presentation, state, quests);
            recipesBaseline = new RecipesPanelBaseline(presentation, state, index, id => state.NavigationNotice());
            recipesCandidate = new RecipesPanel(presentation, state, null, index, id => state.NavigationNotice());
            inventoryBaseline = new InventoryPanel(presentation, state, null, index);
            inventoryCandidate = new InventoryPanelCandidate(presentation, state);
            previousQuery = state.search.query;
            windowStyle = panelStyle = null;
        }
        public void Prepare()
        {
            if (!Active) return;
            if (Event.current.type == EventType.Layout)
            {
                var change = pending ?? presentation.DeferredChange;
                pending = null;
                presentation.DeferredChange = null;
                if (change != null) change();
                if (!Active) return;
                if (previousQuery != state.search.query)
                {
                    state.ResetScroll();
                    previousQuery = state.search.query;
                }
                if (context.Snapshot == null || !context.Snapshot.gameStarted ||
                    context.Session.State.activeSaveKey != null && state.worldKey != context.Session.State.activeSaveKey)
                {
                    state.active = false;
                    return;
                }
            }
            // Called before OverlayWindow substitutes its skin, so fonts/paddings are scaled once.
            float fitWidth = Math.Max(.1f, (Screen.width - 48) / KeeperDisplay.PanelWidth);
            var previousSkin = presentation.Theme.Skin;
            presentation.Theme.Rebuild(Math.Min(state.percent / 100f, fitWidth));
            nowCandidate.PrepareTheme();
            if (windowStyle == null || previousSkin != presentation.Theme.Skin)
            {
                windowStyle = new GUIStyle(presentation.Theme.Skin.box)
                {
                    padding = new RectOffset(12, 12, 12, 12), margin = new RectOffset()
                };
                windowStyle.normal.background = null;
                // Match the normal window's horizontal padding and background. Only its
                // title area is shorter because the notebook navigation is outside this review.
                panelStyle = new GUIStyle(presentation.Theme.Skin.window) { margin = new RectOffset() };
                panelStyle.padding.top = (int)Px(12);
            }
        }
        public void Render()
        {
            if (!Active) return;
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                pending = () => state.active = false;
                Event.current.Use();
            }
            var oldSkin = GUI.skin;
            GUI.skin = presentation.Theme.Skin;
            try
            {
                sideBySide = state.tab != 1 && state.mode == 2 && DesignReviewState.FitsSideBySide(Screen.width, Scale);
                float panel = KeeperDisplay.PanelWidth * Scale;
                float width = sideBySide ? panel * 2 + Px(16) + 24 : panel + 24;
                window = new Rect((Screen.width - width) / 2, 12, width, Screen.height - 24);
                Fill(window);
                window = GUI.Window(197599141, window, Draw, "", windowStyle);
            }
            finally { GUI.skin = oldSkin; }
        }
        void Draw(int id)
        {
            presentation.HoverHint = null;
            var theme = presentation.Theme;
            GUILayout.BeginHorizontal();
            GUILayout.Label(state.tab == 1 ? "Задания · принятый вид" :
                (state.tab == 0 ? "Сейчас" : "Рецепты и запасы") + " · сравнение", theme.Heading);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Закрыть", GUILayout.ExpandWidth(false))) pending = () => state.active = false;
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(6));
            GUILayout.BeginHorizontal();
            if (state.tab == 1) GUILayout.Label("Задания · принятый вид", theme.SmallText, GUILayout.ExpandWidth(true));
            else
            {
                int next = GUILayout.Toolbar(state.mode, Modes, GUILayout.ExpandWidth(true));
                if (next != state.mode) pending = () => state.mode = next;
            }
            GUILayout.Space(Px(8));
            foreach (int percent in Percents)
            {
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && Screen.width >= KeeperDisplay.PanelWidth * percent / 100f + 48;
                bool selected = GUILayout.Toggle(state.percent == percent, percent + "%", GUI.skin.button, GUILayout.Width(Px(51)));
                if (selected && state.percent != percent)
                    pending = () => { state.percent = percent; state.ResetScroll(); };
                GUI.enabled = enabled;
            }
            GUILayout.EndHorizontal();
            if (state.tab != 1 && state.mode == 2 && !sideBySide)
                GUILayout.Label("Две панели не помещаются. Показан B; переключай A/B или уменьши масштаб.", theme.SmallText);
            GUILayout.Space(Px(5));
            GUILayout.BeginHorizontal();
            bool available = context.Snapshot != null && context.Snapshot.gameStarted;
            bool before = GUI.enabled;
            GUI.enabled = before && available;
            if (GUILayout.Button("Обновить данные"))
                pending = Refresh;
            GUI.enabled = before;
            if (state.tab == 0)
            {
                if (GUILayout.Button("Оставить текущий")) pending = () => { accept(state.tab, false); state.active = false; };
                if (GUILayout.Button("Применить кандидат")) pending = () => { accept(state.tab, true); state.active = false; };
            }
            else if (state.tab >= 2)
            {
                int itemTab = GUILayout.Toolbar(state.tab - 2, ItemTabs);
                if (itemTab != state.tab - 2) pending = () => { state.tab = itemTab + 2; state.ResetScroll(); };
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(state.tab >= 2 ? "Один снимок сейва · общая навигация A/B · игровые данные не меняются"
                : state.tab == 0 ? "Один снимок игры · одинаковые закрепления · действия только в копии"
                : "Один снимок игры · выбор задания общий · переходы в игру отключены", theme.SmallText);
            if (state.tab < 2)
            {
                GUILayout.BeginHorizontal();
                if (state.tab == 1)
                {
                    if (GUILayout.Button("‹ Сейчас")) pending = () => { state.tab = 0; state.ResetScroll(); };
                }
                else
                {
                    if (GUILayout.Button("Задания в копии ›")) pending = state.BrowseTasks;
                    if (GUILayout.Button("Без закреплений")) pending = () => { state.favorites.Clear(); state.ResetScroll(); };
                    bool sermon = CalendarKnowledge.SermonDay(state.snapshot.weekday);
                    if (GUILayout.Button(sermon ? "Копия: обычный день" : "Копия: день проповеди"))
                        pending = () => state.PreviewWeekday(sermon ? 2 : 1);
                }
                GUILayout.EndHorizontal();
            }
            if (state.notice != null) GUILayout.Label(state.notice, theme.SmallText);
            GUILayout.Space(Px(8));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
            if (state.tab == 1) DrawPanel(false);
            else
            {
                if (sideBySide || state.mode == 0) DrawPanel(false);
                if (sideBySide) GUILayout.Space(Px(16));
                if (sideBySide || state.mode != 0) DrawPanel(true);
            }
            GUILayout.EndHorizontal();
            DrawHoverHint();
        }
        void DrawHoverHint()
        {
            if (Event.current.type != EventType.Repaint) return;
            string hint = string.IsNullOrEmpty(presentation.HoverHint) ? GUI.tooltip : presentation.HoverHint;
            if (string.IsNullOrEmpty(hint)) return;
            var style = presentation.Theme.Shell.Tooltip;
            float width = Math.Min(Px(290), window.width - Px(16));
            float height = style.CalcHeight(new GUIContent(hint), width);
            var mouse = Event.current.mousePosition;
            var rect = new Rect(Mathf.Clamp(mouse.x - width, Px(8), window.width - width - Px(8)),
                Mathf.Clamp(mouse.y - height - Px(12), Px(8), window.height - height - Px(8)), width, height);
            GUI.Label(rect, hint, style);
        }
        static void Fill(Rect rect)
        {
            var color = GUI.color;
            GUI.color = new Color(.08f, .1f, .13f, .97f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = color;
        }
        void DrawPanel(bool useCandidate)
        {
            GUILayout.BeginVertical(panelStyle, GUILayout.Width(KeeperDisplay.PanelWidth * Scale), GUILayout.ExpandHeight(true));
            GUILayout.Label(state.tab == 1 ? "Задания" : useCandidate ? "B  /  Стало" : "A  /  Было",
                ReviewHeading);
            GUILayout.Space(Px(6));
            var position = GUILayout.BeginScrollView(new Vector2(0, useCandidate ? state.candidateScroll : state.baselineScroll));
            if (useCandidate) state.candidateScroll = position.y;
            else state.baselineScroll = position.y;
            if (state.tab == 0)
            {
                if (useCandidate) nowCandidate.Render(state.snapshot);
                else nowBaseline.Render(state.snapshot);
            }
            else if (state.tab == 1)
            {
                baseline.Render(state.snapshot);
            }
            else if (state.tab == 2)
            {
                if (useCandidate) recipesCandidate.Render(state.snapshot);
                else recipesBaseline.Render(state.snapshot);
            }
            else
            {
                if (useCandidate) inventoryCandidate.Render(state.snapshot);
                else inventoryBaseline.Render(state.snapshot);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
        void Refresh()
        {
            if (context.Snapshot == null || !context.Snapshot.gameStarted) return;
            int mode = state.mode, tab = state.tab;
            state = DesignReviewState.Capture(context.Snapshot, context.Catalog.Recipes, state,
                context.Session.State.activeSaveKey, state.percent);
            state.mode = mode;
            state.tab = tab;
            Bind();
        }
        public string Capture(string session)
        {
            var obj = JObject.Parse(session);
            if (state != null) obj["designReview"] = JToken.FromObject(state);
            return obj.ToString(Formatting.None);
        }
        public void Restore(string handoff)
        {
            if (string.IsNullOrEmpty(handoff)) return;
            var document = JObject.Parse(handoff);
            var token = document["designReview"] ?? document["questDesignReview"];
            if (token == null) return;
            state = token.ToObject<DesignReviewState>();
            if (state != null && state.snapshot != null && state.recipes != null && state.search != null)
            {
                state.snapshot.availableDialogueTopics = state.dialogueTopics;
                state.mode = Math.Max(0, Math.Min(2, state.mode));
                state.tab = Math.Max(0, Math.Min(3, state.tab));
                state.percent = Math.Max(100, Math.Min(200, state.percent));
                if (state.active) Bind();
            }
            else state = null;
        }
        public void Dispose()
        {
            if (presentation != null) presentation.Theme.Dispose();
        }
    }
}
