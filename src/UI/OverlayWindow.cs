using KeeperAssistantMod.Persistence;
using System;
using System.Linq;
using UnityEngine;
using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Game;

namespace KeeperAssistantMod.UI
{
    public sealed partial class OverlayWindow : OverlayPanel
    {
        readonly OverlayContext Context;
        KeeperPlanState.Session ui
        {
            get
            {
                return Context.Session.State;
            }
        }
        KeeperPlanState.Document Document
        {
            get
            {
                return Context.Session.Document;
            }
        }
        KeeperAssistantMod.Core.GameSnapshot snapshot
        {
            get
            {
                return Context.Snapshot;
            }
        }
        int tab
        {
            get
            {
                return Context.Session.ActiveTab;
            }
            set
            {
                Context.Session.ActiveTab = value;
            }
        }
        bool visible
        {
            get
            {
                return Context.Session.Visible;
            }
            set
            {
                if (!value) EndNavigation();
                if (!value && Context.Session.Visible)
                    GUIUtility.keyboardControl = 0;
                if (!value && Context.Session.Visible && !ui.settings.reopenHintShown)
                {
                    ui.settings.reopenHintShown = true;
                    reopenHintUntil = Time.realtimeSinceStartup + 10f;
                }
                if (value)
                    reopenHintUntil = 0;
                Context.Session.Visible = value;
            }
        }
        string IdentityError
        {
            get
            {
                return Context.Session.IdentityError;
            }
        }
        KeeperPersistence persistence
        {
            get
            {
                return Context.Session.Persistence;
            }
        }
        KeeperPlanState.ListView CurrentList
        {
            get
            {
                return Context.Session.CurrentList;
            }
        }
        void FlushUserState()
        {
            Context.Session.FlushUserState();
        }
        string tabsLanguage;
        string[] tabs;
        string[] Tabs
        {
            get
            {
                string language = KeeperAssistantMod.Game.ItemLabels.Language;
                if (tabs == null || tabsLanguage != language)
                {
                    tabsLanguage = language;
                    tabs = new[] { T("window.now"), T("window.quests"), T("window.recipes"), T("window.inventory") };
                }
                return tabs;
            }
        }
        Rect window = new Rect(24, 90, 620, 590);
        NotebookShellTheme Shell { get { return Presentation.Theme.Shell; } }
        int dragControl;
        bool dragged;
        Vector2 pressPoint;
        Rect pressBounds;
        Rect LauncherRect
        {
            get
            {
                float width = Px(216), height = Px(40);
                float right = Mathf.Max(0, Screen.width - width), bottom = Mathf.Max(0, Screen.height - height);
                return new Rect(ui.settings.launcherPlaced ? ui.settings.launcherXRatio * right : Mathf.Min(Px(12), right),
                    ui.settings.launcherPlaced ? ui.settings.launcherYRatio * bottom : Mathf.Max(0, bottom - Px(12)), width, height);
            }
        }
        const int NotebookWindowId = 197599140;
        const int ScaleMenuWindowId = 197599142;
        bool notebookDrawnLastPass;
        bool windowRestored, scaleMenuNeedsFront, suspended, disposalStarted;
        ScaleMenuLayout scaleMenu;
        string scaleInput;
        NotebookTheme scaleMenuTheme;
        NotebookShellTheme scaleMenuShell;
        bool ScaleMenuOpen { get { return scaleMenu != null; } }
        string technologyError;
        float reopenHintUntil;
        internal KeyCode ToggleNotebookKey = KeeperHotkeys.DefaultNotebook;
        string ToggleShortcut
        {
            get
            {
                bool macOS = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor;
                return KeeperHotkeys.Format(ToggleNotebookKey, macOS);
            }
        }
        readonly KeeperAssistantMod.Features.Now.NowPanel nowPanel;
        readonly KeeperAssistantMod.Game.NpcNavigation npcNavigation;
        readonly NpcNavigationOverlay npcOverlay;
        readonly QuestPanel questPanel;
        readonly QuestCharacterNavigation questCharacters;
        readonly NativeQuestReturn questReturn;
        readonly GoalWorldMarkers goalMarkers;
        readonly KeeperAssistantMod.Features.Goals.GoalsPanel goalsPanel;
        readonly KeeperAssistantMod.Features.Recipes.RecipesPanel recipesPanel;
        readonly KeeperAssistantMod.Features.Inventory.InventoryPanel inventoryPanel;
        KeeperAssistantMod.Game.OverlayInputGuard inputGuard;
#if KEEPER_UI_REVIEW
        readonly OverlayDesignComparison comparison;
        int reviewRequest = -1;
        bool reviewAutoOpen = true;
#endif
        public OverlayWindow(OverlayContext context) : base(context.Presentation)
        {
            Context = context;
            Presentation.Plaques.CoversInterface = CoversWorldLabel;
            window.x = Math.Max(24, Screen.width - KeeperDisplay.PanelWidth - 24);
            if (!Context.Session.HasHandoff)
                ui.settings.x = window.x;
            npcNavigation = new KeeperAssistantMod.Game.NpcNavigation();
            questReturn = new NativeQuestReturn(Presentation);
            npcOverlay = new NpcNavigationOverlay(Presentation, npcNavigation, questReturn);
            nowPanel = new KeeperAssistantMod.Features.Now.NowPanel(Presentation,
                npcNavigation, npcOverlay);
            questCharacters = new QuestCharacterNavigation(Presentation, Context.Quests, questReturn,
                id => Context.Session.BrowseCharacterTasks(id, snapshot));
            questPanel = new QuestPanel(Presentation, Context.Session, Context.Quests, OpenTechnology,
                id => questCharacters.Open(id, Context.Session.State.expandedTask == null), questCharacters.CanOpen,
                npcOverlay.OpenQuestMap, () => npcOverlay.CanOpenMap, npcNavigation, Context.Catalog.Index);
            recipesPanel = new KeeperAssistantMod.Features.Recipes.RecipesPanel(Presentation, Context.Session, Context.Session,
                Context.Catalog.Index, OpenTechnology, npcNavigation, npcOverlay.OpenMap, () => npcOverlay.CanOpenMap);
            recipesPanel.AgentCraft = Context.AgentCraft;
            recipesPanel.ReturnToGame = () => { visible = false; CloseScaleMenu(); };
            recipesPanel.Quests = Context.Quests;
            questPanel.CanCollectQuest = () => recipesPanel.CanOpenErrand;
            questPanel.OpenQuestErrand = targets =>
            {
                if (!recipesPanel.CanOpenErrand) return;
                recipesPanel.OpenQuestErrand(targets, () => tab = NotebookTab.Quests);
                tab = NotebookTab.Recipes;
            };
            goalMarkers = new GoalWorldMarkers(Presentation, Context.Session);
            goalsPanel = new KeeperAssistantMod.Features.Goals.GoalsPanel(Presentation, Context.Session, Context.Catalog.Index);
            goalsPanel.StartGoal = OpenGoalCatalog;
            inventoryPanel = new KeeperAssistantMod.Features.Inventory.InventoryPanel(Presentation, Context.Session, Context.Session, Context.Catalog.Index);
            inventoryPanel.CanOpenErrand = () => recipesPanel.CanOpenErrand;
            inventoryPanel.OpenErrand = item =>
            {
                if (!recipesPanel.CanOpenErrand) return;
                recipesPanel.OpenErrand(item, () => tab = NotebookTab.Inventory);
                tab = NotebookTab.Recipes;
            };
            inputGuard = new KeeperAssistantMod.Game.OverlayInputGuard(ContainsPointer, NotebookOwnsEscape, NavigationOwnsInput);
#if KEEPER_UI_REVIEW
            comparison = new OverlayDesignComparison(context, (selectedTab, candidate) => { });
#endif
        }
        public bool ContainsWorldPointer(Vector2 position) { return ContainsPointer(position); }
        static bool NativeMenuOpen()
        {
            var gui = GUIElements.me;
            return gui != null && (gui.options != null && gui.options.is_shown ||
                gui.ingame_menu != null && gui.ingame_menu.is_shown || gui.dialog != null && gui.dialog.is_shown);
        }
        bool NotebookOwnsEscape()
        {
            return visible && !suspended && (ScaleMenuOpen || PageOwnsEscape()) &&
                !NativeMenuOpen() && !npcOverlay.MapOpen && !npcOverlay.HasQuestMenu && !questCharacters.HasNativeWindow;
        }
        int startCatalog = -1;
        void OpenGoalCatalog(int destination)
        {
            if (destination == NotebookTab.Recipes)
            {
                ui.stockRecipeReturns.Clear();
                ((IRecipesPanelState)Context.Session).SearchRecipes(ui.craft.query);
            }
            else
            {
                ui.expandedTask = null;
                ui.questCharacter = null;
            }
            startCatalog = destination;
            tab = destination;
        }
        bool CanReturnToNow()
        {
            return startCatalog == tab && (tab == NotebookTab.Recipes && ui.browser.page.item == null
                || tab == NotebookTab.Quests && ui.expandedTask == null);
        }
        void BackToNow()
        {
            startCatalog = -1;
            tab = NotebookTab.Now;
        }
        bool PageOwnsEscape()
        {
            return tab == NotebookTab.Recipes && recipesPanel.ShowingErrand || CanReturnToNow() ||
                tab == NotebookTab.Now && CurrentList == ui.goalCard && goalsPanel.EditingGoalQuantity;
        }
        int hudFrame = -1;
        Rect clockBounds, energyBounds;
        static Rect StatusBarBounds(UIProgressBar bar, Camera fallback, float gap)
        {
            if (bar == null || !bar.isActiveAndEnabled) return new Rect();
            var camera = bar.cachedCamera ?? fallback;
            return InteractionHintBounds.Enclose(
                InteractionHintBounds.VisibleWidget(camera, bar.backgroundWidget, gap),
                InteractionHintBounds.VisibleWidget(camera, bar.foregroundWidget, gap));
        }
        bool CoversWorldLabel(Rect rect)
        {
            if (hudFrame != Time.frameCount)
            {
                hudFrame = Time.frameCount;
                var hud = GUIElements.me == null ? null : GUIElements.me.hud;
                var camera = MainGame.me == null ? null : MainGame.me.gui_cam;
                clockBounds = new Rect();
                energyBounds = new Rect();
                if (camera != null && hud != null)
                {
                    clockBounds = InteractionHintBounds.VisibleWidget(camera, hud.sins_circle, Px(4));
                    energyBounds = InteractionHintBounds.Enclose(
                        StatusBarBounds(hud.bar_energy, camera, Px(6)), StatusBarBounds(hud.bar_hp, camera, Px(6)));
                    clockBounds = InteractionHintBounds.Enclose(clockBounds, StatusBarBounds(hud.time_meter, camera, Px(4)));
                    clockBounds = InteractionHintBounds.Enclose(clockBounds, InteractionHintBounds.VisibleWidget(camera, hud.day_label, Px(4)));
                    // The dial rim and energy frame also use native decoration outside
                    // the NGUI fill widgets. Their top-left anchors scale with HUD height.
                    if (hud.panel != null && hud.panel.isActiveAndEnabled && hud.panel.finalAlpha > .01f)
                    {
                        float unit = Screen.height / 1080f;
                        clockBounds = InteractionHintBounds.Enclose(clockBounds, new Rect(0, 0, 185 * unit, 185 * unit));
                        energyBounds = InteractionHintBounds.Enclose(energyBounds, new Rect(0, 28 * unit, 338 * unit, 55 * unit));
                    }
                }
            }
            return rect.Overlaps(clockBounds) || rect.Overlaps(energyBounds) || OccludesGuiRect(rect);
        }
        public bool OccludesWorldRect(Rect screenRect)
        {
            var rect = new Rect(screenRect.x, Screen.height - screenRect.yMax, screenRect.width, screenRect.height);
            return OccludesGuiRect(rect);
        }
        bool OccludesGuiRect(Rect rect)
        {
            return goalsPanel.Overlaps(rect) || (visible ? window.Overlaps(rect) ||
                ScaleMenuOpen && scaleMenu.Bounds.Overlaps(rect) : LauncherRect.Overlaps(rect));
        }
        bool ContainsPointer(Vector2 position)
        {
            if (suspended || NativeMenuOpen()) return false;
            if (questReturn.Contains(position)) return true;
            if (npcOverlay.HasQuestMenu || npcOverlay.MapOpen) return false;
            if (questCharacters.HasNativeWindow) return questCharacters.ContainsPointer(position);
            if (Screen.width < 64 || Screen.height < 64) return false;
#if KEEPER_UI_REVIEW
            if (comparison.Active) return comparison.ContainsPointer(position);
#endif
            if (dragControl != 0 || goalsPanel.Contains(position)) return true;
            if (visible) return window.Contains(position) || ScaleMenuOpen && scaleMenu.Bounds.Contains(position);
            return LauncherRect.Contains(position);
        }
        void OpenTechnology(string id)
        {
            var gui = GUIElements.me;
            var balance = GameBalance.me;
            var tech = balance == null || string.IsNullOrEmpty(id) ? null
                : balance.techs_data.FirstOrDefault(t => t != null && t.id == id);
            if (!MainGame.game_started || MainGame.game_starting || gui == null ||
                gui.tech_tree == null || gui.tech_dialog == null || tech == null)
            {
                technologyError = T("window.technologyError");
                return;
            }
            try
            {
                gui.tech_tree.OpenTech(id);
                // OpenTech selects only a branch. The standard dialog identifies the exact
                // technology and keeps the game's own cost and prerequisite checks.
                gui.tech_dialog.Open(tech, null, false, false, true, false);
                technologyError = null;
                CloseScaleMenu();
                visible = false;
            }
            catch (Exception ex)
            {
                technologyError = T("window.technologyFailure", ex.Message);
            }
        }
        public void CapturePosition()
        {
            ui.settings.x = window.x;
            ui.settings.y = window.y;
        }
        public void Suspend()
        {
            suspended = true;
            // A click accepted before capture must be included in the handoff even
            // if its next IMGUI Layout has not happened yet.
            var change = DeferredUiChange;
            DeferredUiChange = null;
            if (change != null) change();
        }
        public void Resume()
        {
            if (disposalStarted)
            {
                inputGuard.Dispose();
                inputGuard = new KeeperAssistantMod.Game.OverlayInputGuard(ContainsPointer, NotebookOwnsEscape, NavigationOwnsInput);
                disposalStarted = false;
            }
            suspended = false;
        }
        public void Dispose()
        {
            disposalStarted = true;
            ResetWorldMarker();
#if KEEPER_UI_REVIEW
            comparison.Dispose();
#endif
            inputGuard.Dispose();
            CloseScaleMenu();
            goalsPanel.Dispose();
            Presentation.Theme.Dispose();
        }
        public void Activate() { inputGuard.Activate(); PollNavigation(); }
        public void ResetWorldMarker() { Presentation.WorldMarker.Reset(); goalMarkers.Reset(); }
        public string CaptureReview(string session)
        {
#if KEEPER_UI_REVIEW
            return comparison.Capture(session);
#else
            return session;
#endif
        }
        public void RestoreReview(string handoff)
        {
#if KEEPER_UI_REVIEW
            comparison.Restore(handoff);
            reviewAutoOpen = !comparison.HasState;
#endif
        }
        public void Render()
        {
            // Native menus and the collapsed launcher temporarily omit the notebook. Unity
            // retains the HUD's window order even after the notebook becomes visible again.
            bool showInFront = !notebookDrawnLastPass;
            notebookDrawnLastPass = false;
            if (suspended) return;
            if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.ScrollWheel) EndNavigation();
            if (NavigationOwnsInput() && Event.current.type == EventType.KeyDown &&
                (Event.current.keyCode == KeyCode.Tab || Event.current.keyCode == KeyCode.Return ||
                 Event.current.keyCode == KeyCode.Escape || Event.current.keyCode == KeyCode.Backspace))
                Event.current.Use();
            if (NativeMenuOpen()) { EndDrag(); goalsPanel.HideHud(); return; }
            bool togglePressed = Event.current.type == EventType.KeyDown && Event.current.keyCode == ToggleNotebookKey
                && KeeperHotkeys.AllowsToggle(ToggleNotebookKey, UICamera.inputHasFocus, GUIUtility.keyboardControl != 0);
#if KEEPER_UI_REVIEW
            if (Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.F10
                || comparison.Active && togglePressed))
            {
                if (comparison.Active) DeferUiChange(comparison.Close);
                else reviewRequest = tab;
                Event.current.Use();
            }
#endif
            if (!npcOverlay.MapOpen && !npcOverlay.HasQuestMenu && !questCharacters.HasNativeWindow &&
                togglePressed && Event.current.type == EventType.KeyDown)
            {
                EndDrag();
                visible = !visible;
                CloseScaleMenu();
                Event.current.Use();
            }
            if (Screen.width < 64 || Screen.height < 64)
                return;
            if (Event.current.type == EventType.Layout)
            {
                npcOverlay.CloseOrphanedMap();
                var change = DeferredUiChange;
                DeferredUiChange = null;
                if (change != null) change();
                npcNavigation.Refresh();
            }
#if KEEPER_UI_REVIEW
            if (Event.current.type == EventType.Layout && snapshot != null && snapshot.gameStarted && IdentityError == null
                && (reviewRequest >= 0 || reviewAutoOpen))
            {
                comparison.Open(reviewRequest >= 0 ? reviewRequest : tab);
                reviewRequest = -1;
                reviewAutoOpen = false;
            }
            comparison.Prepare();
            if (comparison.Active)
            {
                comparison.Render();
                return;
            }
#endif
            PrepareDisplay();
            var previousSkin = GUI.skin;
            var previousMatrix = GUI.matrix;
            GUI.skin = Presentation.Theme.Skin;
            GUI.matrix = Matrix4x4.identity;
            try
            {
                if (IdentityError == null) questReturn.Render();
                if (IdentityError == null && npcOverlay.HasQuestMenu) { npcOverlay.Render(); return; }
                if (IdentityError == null && Context.Error == null)
                    questCharacters.Render(snapshot);
                if (questCharacters.HasNativeWindow) return;
                if (IdentityError == null) npcOverlay.Render();
                // The map temporarily covers the notebook. Keep its visibility and page state.
                if (npcOverlay.MapOpen) return;
                if (IdentityError == null)
                    Presentation.WorldMarker.Render(snapshot, Document.markedContainer, Px, Presentation.Theme.StorageMarker,
                        Document.markedContainer == null ? null : Context.Session.StorageName(Document.markedContainer.id), ui.expandedStock,
                        Document.markedContainer == null || Presentation.HoveredWorldStorage != Document.markedContainer.id);
                if (IdentityError == null && Context.Error == null) { goalMarkers.Render(snapshot); goalsPanel.RenderHud(snapshot, ui.worldLabels, visible ? (Rect?)window : null); }
                else goalsPanel.HideHud();
                if (!visible)
                {
                    var launcher = LauncherRect;
                    bool open = HandleDrag(launcher, true);
                    if (Event.current.type == EventType.Repaint)
                    {
                        Shell.Launcher.Draw(launcher, GUIContent.none, launcher.Contains(Event.current.mousePosition), dragControl != 0, false, false);
                        for (int i = 0; i < 3; i++)
                            GUI.DrawTexture(new Rect(launcher.x + Px(7), launcher.center.y + Px(4) * (i - 1), Px(2), Px(2)), Shell.TabRule);
                    }
                    if (open) visible = true;
                    string shortcut = ToggleShortcut;
                    float badgeWidth = shortcut.Length == 0 ? 0
                        : Mathf.Min(Shell.Hints.KeyWidth(shortcut), Px(94));
                    float titleWidth = launcher.width - Px(28) - badgeWidth;
                    if (badgeWidth > 0) titleWidth -= Px(6);
                    GUI.Label(new Rect(launcher.x + Px(14), launcher.y, titleWidth, launcher.height),
                        T("window.launcher"), Shell.LauncherTitle);
                    if (badgeWidth > 0)
                    {
                        var badge = new Rect(launcher.xMax - Px(14) - badgeWidth, launcher.y + Px(9), badgeWidth, Px(22));
                        Shell.Hints.DrawKeys(badge, shortcut);
                    }
                    if (Time.realtimeSinceStartup < reopenHintUntil)
                    {
                        var hint = new Rect(launcher.x, launcher.y - Px(72), Math.Min(Px(380), Screen.width - Px(24)), Px(64));
                        hint.x = Mathf.Clamp(hint.x, 0, Screen.width - hint.width);
                        if (hint.y < 0) hint.y = Mathf.Min(launcher.yMax + Px(8), Screen.height - hint.height);
                        GUI.Label(hint, shortcut.Length == 0 ? T("window.reopenNoShortcut") : T("window.reopen", shortcut), Shell.Tooltip);
                    }
                    return;
                }
                window.width = Mathf.Min(Screen.width, ui.settings.notebookWidth * displayScale);
                window.height = Mathf.Min(Screen.height, ui.settings.notebookHeight * displayScale);
                Presentation.NotebookWidth = window.width / displayScale;
                window.x = Mathf.Clamp(window.x, 0, Screen.width - window.width);
                window.y = Mathf.Clamp(window.y, 0, Screen.height - window.height);
                HandleScaleMenuInput();
                window = GUI.Window(NotebookWindowId, window, DrawWindow, "", Shell.Window);
                notebookDrawnLastPass = true;
                if (showInFront) GUI.BringWindowToFront(NotebookWindowId);
                if (ScaleMenuOpen && visible)
                {
                    var menu = scaleMenu;
                    Rect moved = GUI.Window(ScaleMenuWindowId, menu.Bounds, DrawScaleMenu, "", scaleMenuShell.Popup);
                    moved.x = Mathf.Clamp(moved.x, 0, Screen.width - moved.width);
                    moved.y = Mathf.Clamp(moved.y, 0, Screen.height - moved.height);
                    menu.Bounds = moved;
                    if (scaleMenuNeedsFront || showInFront)
                    {
                        GUI.BringWindowToFront(ScaleMenuWindowId);
                        scaleMenuNeedsFront = false;
                    }
                }
                if (window.x != ui.settings.x || window.y != ui.settings.y)
                {
                    ui.settings.x = window.x;
                    ui.settings.y = window.y;
                    ui.settingsDirty = true;
                }
                if (ui.settingsDirty && Event.current.type == EventType.MouseUp)
                    FlushUserState();
            }
            finally { GUI.skin = previousSkin; GUI.matrix = previousMatrix; }
        }
        Rect contentViewport;
        // GUI.Window restores the outer keyboard control before the next Update.
        bool notebookHasFocus, settingsHaveFocus;
        internal bool HasKeyboardFocus
        {
            get { return visible && (ScaleMenuOpen ? settingsHaveFocus : notebookHasFocus); }
        }
        void DrawWindow(int id)
        {
            HoverHint = null;
            var evt = Event.current;
            EventType input = evt.type;
            if (input == EventType.KeyDown && evt.keyCode == KeyCode.Escape && PageOwnsEscape())
            {
                inputGuard.ConsumeEscape();
                if (tab == NotebookTab.Recipes && recipesPanel.ShowingErrand && !ScaleMenuOpen)
                {
                    evt.Use();
                    DeferUiChange(recipesPanel.BackErrand);
                }
                else if (CanReturnToNow() && !ScaleMenuOpen)
                {
                    evt.Use();
                    DeferUiChange(BackToNow);
                }
            }
            var corner = new Rect(window.width - Px(19), window.height - Px(19), Px(19), Px(19));
            if (!ScaleMenuOpen) HandleDrag(corner, false);
            DrawNotebookContents();
            notebookHasFocus = GUIUtility.keyboardControl != 0;
            if (!ScaleMenuOpen) DrawHoverHint();
            if (!ScaleMenuOpen && evt.type == EventType.Repaint)
            {
                var ink = corner.Contains(evt.mousePosition) || dragControl != 0 ? Shell.ActiveRule : Shell.TabRule;
                for (int y = 0; y < 3; y++)
                    for (int x = 0; x <= y; x++)
                        GUI.DrawTexture(new Rect(corner.xMax - Px(5 + 4 * x), corner.y + Px(5 + 4 * y), Px(2), Px(2)), ink);
            }
            GUI.DragWindow(new Rect(Px(6), Px(6), ScaleButtonRect.x - Px(12), Px(40)));
        }
        void EndDrag()
        {
            if (dragControl == 0) return;
            if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            dragControl = 0;
            if (dragged) FlushUserState();
            dragged = false;
        }
        bool HandleDrag(Rect hit, bool launcher)
        {
            var evt = Event.current;
            int id = GUIUtility.GetControlID(launcher ? 197599151 : 197599152, FocusType.Passive);
            var point = GUIUtility.GUIToScreenPoint(evt.mousePosition);
            if (dragControl != 0 && GUIUtility.hotControl != dragControl) EndDrag();
            var type = evt.GetTypeForControl(id);
            if (type == EventType.MouseDown && evt.button == 0 && hit.Contains(evt.mousePosition))
            {
                GUIUtility.hotControl = dragControl = id;
                pressPoint = point;
                pressBounds = launcher ? hit : window;
                dragged = false;
                evt.Use();
            }
            else if (dragControl == id && (type == EventType.MouseDrag || type == EventType.MouseUp) && evt.button == 0)
            {
                Vector2 delta = point - pressPoint;
                if (delta.sqrMagnitude >= Px(4) * Px(4)) dragged = true;
                if (dragged)
                {
                    if (launcher)
                    {
                        float right = Mathf.Max(1, Screen.width - pressBounds.width);
                        float bottom = Mathf.Max(1, Screen.height - pressBounds.height);
                        ui.settings.launcherPlaced = true;
                        ui.settings.launcherXRatio = Mathf.Clamp01((pressBounds.x + delta.x) / right);
                        ui.settings.launcherYRatio = Mathf.Clamp01((pressBounds.y + delta.y) / bottom);
                    }
                    else
                    {
                        ui.settings.notebookWidth = KeeperDisplay.ResizeExtent(pressBounds.width + delta.x,
                            Px(540), Screen.width - pressBounds.x) / displayScale;
                        ui.settings.notebookHeight = KeeperDisplay.ResizeExtent(pressBounds.height + delta.y,
                            Px(310), Screen.height - pressBounds.y) / displayScale;
                    }
                    ui.settingsDirty = true;
                }
                bool clicked = type == EventType.MouseUp && launcher && !dragged && hit.Contains(evt.mousePosition);
                if (type == EventType.MouseUp) EndDrag();
                evt.Use();
                return clicked;
            }
            else if (dragControl == id && type == EventType.Ignore) EndDrag();
            return false;
        }
        void DrawNotebookContents()
        {
            DrawNotebookHeader();
            var e = Event.current;
            var pointer = e.mousePosition;
            bool contentEnabled = GUI.enabled;
            if (ScaleMenuOpen)
            {
                GUI.enabled = false;
                // Some rows draw hover feedback from IMGUI coordinates directly.
                // The scale menu owns that pointer while the body still lays out and paints.
                e.mousePosition = new Vector2(-10000, -10000);
            }
            try { DrawNotebookBody(); }
            finally { GUI.enabled = contentEnabled; e.mousePosition = pointer; }
        }
        void DrawNotebookBody()
        {
            DrawTabs();
            GUILayout.Space(Px(8));
            if (technologyError != null)
                Small(technologyError);
            if (Context.Error != null)
                Label(T("window.stale", snapshot == null ? T("window.noUpdate") : snapshot.updatedUtc, Context.Error));
            if (IdentityError != null)
                Small(IdentityError);
            if (persistence != null && persistence.Error != null)
            {
                Small(persistence.Error);
                if (GUILayout.Button(T("window.retrySave"), Shell.Control))
                    FlushUserState();
            }
            if (ui.pendingDocuments.Count > 0)
                Small(T("window.pending", ui.pendingDocuments.Count));
            var s = snapshot;
            if (s == null || !s.gameStarted || IdentityError != null)
                Label(T("window.load"));
            else
            {
#if KEEPER_UI_REVIEW
                if (tab != NotebookTab.Quests && GUILayout.Button("Сравнить A/B · Fn+F10", Shell.Control))
                    reviewRequest = tab;
                GUILayout.Space(Px(6));
#endif
                if (!ScaleMenuOpen) BeginNavigationRows();
                if (!(tab == NotebookTab.Recipes && recipesPanel.ShowingErrand) && CanReturnToNow() &&
                    Notebook.Button("‹  " + T("window.now"), Presentation.Theme.Items.Back, GUILayout.ExpandWidth(false)))
                    DeferUiChange(BackToNow);
                var list = CurrentList;
                if (tab == NotebookTab.Quests) questPanel.HandleStickyInput();
                if (tab == NotebookTab.Recipes) recipesPanel.DrawFixedNavigation(s);
                Vector2 position = GUILayout.BeginScrollView(new Vector2(list.x, list.y));
                list.x = position.x;
                list.y = position.y;
                if (tab == NotebookTab.Now)
                {
                    if (list == ui.goalStep || list == ui.goalParent) goalsPanel.RenderStep();
                    else if (list == ui.goalCard) goalsPanel.RenderGoal();
                    else nowPanel.Render(s, window.width - Shell.Window.padding.horizontal,
                        () => goalsPanel.Render(s), Context.Session.ActiveGoal != null);
                }
                else if (tab == NotebookTab.Quests)
                    questPanel.Render(s, window.width - Shell.Window.padding.horizontal);
                else if (tab == NotebookTab.Recipes)
                    recipesPanel.Render(s, true);
                else
                    inventoryPanel.Render(s);
                GUILayout.EndScrollView();
                if (Event.current.type == EventType.Repaint) contentViewport = GUILayoutUtility.GetLastRect();
                if (!ScaleMenuOpen) EndNavigationRows(list);
                if (tab == NotebookTab.Quests) questPanel.DrawSticky(Event.current.type == EventType.Repaint ? GUILayoutUtility.GetLastRect() : new Rect());
                if (tab == NotebookTab.Recipes && Event.current.type == EventType.Repaint) recipesPanel.MeasureViewport(contentViewport);
            }
        }
        void DrawTabs()
        {
            var names = Tabs;
            float left = Px(20), width = window.width - Px(40);
            GUI.DrawTexture(new Rect(left, Px(90), width, Px(1)), Shell.TabRule);
            for (int i = 0; i < names.Length; i++)
            {
                float x = left + Mathf.Round(width * i / names.Length);
                float end = left + Mathf.Round(width * (i + 1) / names.Length);
                var rect = new Rect(x, Px(54), end - x, Px(36));
                if (GUI.Button(rect, names[i], i == tab ? Shell.SelectedTab : Shell.Tab) && i != tab)
                {
                    int destination = i;
                    DeferUiChange(() => { startCatalog = -1; tab = destination; });
                }
                if (i == tab)
                    GUI.DrawTexture(new Rect(rect.x, rect.yMax - Px(2), rect.width, Px(2)), Shell.ActiveRule);
            }
        }
        void PrepareDisplay()
        {
            if (KeeperDisplay.InitializeScale(ui.settings, Screen.width, Screen.height))
                ui.settingsDirty = true;
            float scale = KeeperDisplay.Scale(ui.settings, Screen.width, Screen.height);
            if (!windowRestored)
            {
                window.x = ui.settings.x;
                window.y = ui.settings.y;
                windowRestored = true;
            }
            if (ui.settings.viewportWidth != Screen.width || ui.settings.viewportHeight != Screen.height || ui.settings.panelScale != scale)
            {
                if (ui.settings.viewportWidth != Screen.width || ui.settings.viewportHeight != Screen.height)
                    CloseScaleMenu();
                float ratio = scale / ui.settings.panelScale;
                foreach (var list in new[] { ui.now, ui.goalCard, ui.goalStep, ui.goalParent, ui.tasks, ui.npcTasks, ui.taskCard, ui.craft, ui.stock })
                {
                    list.x *= ratio;
                    list.y *= ratio;
                }
                ui.graphX *= ratio;
                ui.graphY *= ratio;
                window.x = KeeperDisplay.Position(window.x, ui.settings.viewportWidth, ui.settings.notebookWidth * ui.settings.panelScale, Screen.width, ui.settings.notebookWidth * scale);
                window.y = KeeperDisplay.Position(window.y, ui.settings.viewportHeight, ui.settings.notebookHeight * ui.settings.panelScale, Screen.height, ui.settings.notebookHeight * scale);
                ui.settings.viewportWidth = Screen.width;
                ui.settings.viewportHeight = Screen.height;
                ui.settings.panelScale = scale;
                ui.settings.x = window.x;
                ui.settings.y = window.y;
                ui.settingsDirty = true;
            }
            Presentation.Theme.Rebuild(scale);
        }
        Rect ScaleButtonRect
        {
            get { return new Rect(window.width - Px(166), Px(12), Px(108), Px(32)); }
        }
        void OpenScaleMenu()
        {
            CloseScaleMenu();
            scaleInput = ((int)Math.Round(displayScale * 100)).ToString();
            scaleMenu = new ScaleMenuLayout(window, new Rect(0, 0, Screen.width, Screen.height), displayScale);
            scaleMenuTheme = new NotebookTheme(Presentation.Theme.Notebook.Body.font, scaleMenu.Scale);
            scaleMenuShell = new NotebookShellTheme(scaleMenuTheme);
            scaleMenuNeedsFront = true;
        }
        internal Func<string, int[], Exception, string> Diagnostic;
        internal Func<int[][], string> SaveReport;
        bool aboutOpen, copied;
        bool reportOpen, includeBudget, budgetUnavailable, requested;

        internal void ResetReport()
        {
            aboutOpen = copied = false;
            reportOpen = includeBudget = budgetUnavailable = requested = false;
        }
        void BackFromSettings()
        {
            if (!reportOpen && !aboutOpen) { CloseScaleMenu(); return; }
            ResetReport();
            if (cursor.Active) cursor.Reset();
        }
        void OpenReport()
        {
            aboutOpen = false;
            reportOpen = true;
            if (cursor.Active) cursor.Reset();
        }
        void CreateReport()
        {
            try
            {
                var rows = includeBudget ? Context.Session.CaptureBudget() : null;
                budgetUnavailable = includeBudget && rows == null;
                if (budgetUnavailable) return;
                string language = ItemLabels.Language;
                Diagnostic("display", new[] { language == "ru" ? 1 : language == "en" ? 2 : 0,
                    (int)Math.Round(displayScale * 100), tab, visible ? 1 : 0 }, null);
                SaveReport(rows);
                requested = true;
                Diagnostic("budget", null, null);
            }
            catch (Exception ex)
            {
                budgetUnavailable = true;
                Diagnostic("budget", null, ex);
            }
            finally { includeBudget = false; }
        }
        void OpenAbout()
        {
            aboutOpen = true;
            copied = false;
            if (cursor.Active) cursor.Reset();
        }

        string Info(string key) { return Diagnostic(key, null, null); }

        void AboutRow(int y, string label, string value)
        {
            var left = scaleMenu.Row(y, 26);
            var right = left;
            left.width = scaleMenuTheme.Px(142);
            right.xMin = left.xMax;
            GUI.Label(left, label, scaleMenuShell.HudLabel);
            GUI.Label(right, value, scaleMenuShell.HudLabel);
        }

        void DrawAbout(Rect title)
        {
            GUI.Label(title, T("window.about"), scaleMenuTheme.Section);
            AboutRow(54, "Keeper Assistant", Info("version"));
            string commit = Info("sourceCommit");
            AboutRow(90, T("window.build"), Info("build"));
            GUI.DrawTexture(scaleMenu.Divider, scaleMenuShell.TabRule);
            AboutRow(140, "Graveyard Keeper", Info("gameVersion"));
            AboutRow(176, "BepInEx", Info("bepVersion"));
            AboutRow(212, T("window.platform"), Info("platform"));
            if (commit != null) AboutRow(248, "Git", commit.Substring(0, 10));
            if (MenuButton(scaleMenu.Row(282, 32), T(copied ? "window.copied" : "window.copyInfo"), scaleMenuShell.Control))
                DeferUiChange(() => {
                    GUIUtility.systemCopyBuffer = "Keeper Assistant " + Info("version") + " (" + Info("build") +
                        ")" + (commit == null ? "" : "\nGit " + commit) + "\nGraveyard Keeper " + Info("gameVersion") + "\nBepInEx " + Info("bepVersion") + "\n" + Info("platform");
                    copied = true;
                });
            if (MenuButton(scaleMenu.Row(332, 28), T("window.report"), scaleMenuShell.HudAction))
                DeferUiChange(OpenReport);
            if (MenuButton(scaleMenu.About, T("window.reportBack"), scaleMenuShell.HudAction))
                DeferUiChange(BackFromSettings);
        }

        void DrawReport(Rect title)
        {
            GUI.Label(title, T("window.report"), scaleMenuTheme.Section);
            GUI.Label(scaleMenu.Row(46, 26), T("window.reportLocal"), scaleMenuShell.HudLabel);
            GUI.Label(scaleMenu.Row(73, 26), T("window.reportPrivate"), scaleMenuShell.HudLabel);
            bool tracing = Diagnostic("tracing", null, null) == "on";
            if (MenuButton(scaleMenu.Row(111, 32), T(tracing ? "window.reportStop" : "window.reportTrace"),
                tracing ? scaleMenuShell.HudOn : scaleMenuShell.HudAction))
                DeferUiChange(() => Diagnostic("trace", null, null));
            if (HudToggle(scaleMenu.Row(157, 28), "window.reportBudget", includeBudget) != includeBudget)
                DeferUiChange(() => { includeBudget = !includeBudget; budgetUnavailable = false; });
            GUI.Label(scaleMenu.Row(186, 26), T("window.reportInputs"), scaleMenuShell.HudLabel);
            string status = Diagnostic("status", null, null);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && status != "writing";
            if (MenuButton(scaleMenu.Row(227, 34), T("window.reportCreate"), scaleMenuShell.Control))
                DeferUiChange(CreateReport);
            GUI.enabled = enabled;
            string message = budgetUnavailable ? "window.reportMissing" : !requested ? "window.reportFolder" :
                status == "saved" ? "window.reportSaved" : status == "writing" ? "window.reportWriting" : "window.reportFailed";
            GUI.Label(scaleMenu.Row(276, 26), T(message), scaleMenuShell.HudLabel);
            GUI.Label(scaleMenu.Row(305, 26), "BepInEx/KeeperAssistant/reports", scaleMenuShell.HudLabel);
            if (HasVersion()) GUI.Label(scaleMenu.Row(349, 26), Info("version") + " · " + Info("build"), scaleMenuShell.HudLabel);
            if (MenuButton(scaleMenu.About, T("window.reportBack"), scaleMenuShell.HudAction))
                DeferUiChange(BackFromSettings);
        }
        void CloseScaleMenu()
        {
            ResetReport();
            if (ScaleMenuOpen && cursor.Active) cursor.Reset();
            settingsHaveFocus = false;
            scaleMenu = null;
            scaleMenuShell = null;
            if (scaleMenuTheme != null) scaleMenuTheme.Dispose();
            scaleMenuTheme = null;
        }
        void HandleScaleMenuInput()
        {
            if (!ScaleMenuOpen) return;
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                inputGuard.ConsumeEscape();
                BackFromSettings();
                e.Use();
            }
            else if (e.type == EventType.MouseDown && !scaleMenu.Bounds.Contains(e.mousePosition) &&
                !ScaleButtonRect.Contains(e.mousePosition - window.position))
            {
                CloseScaleMenu();
                if (window.Contains(e.mousePosition)) e.Use();
            }
        }
        void DrawNotebookHeader()
        {
            var title = new Rect(Px(20), Px(12), ScaleButtonRect.x - Px(30), Px(32));
            if (!cursor.Active) GUI.Label(title, T("window.title"), Shell.Title);
            else if (Event.current.type == EventType.Repaint)
                HoverHint = Shell.Hints.Navigation(title, padMode, NavigationButton,
                    T(ScaleMenuOpen ? "window.navigation.items" : "window.navigation.tabs"),
                    T("window.navigation.select"), T("window.navigation.back"), T("window.navigation.release"));
            if (GUI.Button(ScaleButtonRect, Math.Round(displayScale * 100) + "%", Shell.Control))
            {
                if (ScaleMenuOpen) CloseScaleMenu();
                else OpenScaleMenu();
            }
            var close = new Rect(window.width - Px(50), Px(12), Px(30), Px(32));
            string shortcut = ToggleShortcut;
            string hide = shortcut.Length == 0 ? T("window.hideNoShortcut") : T("window.hide", shortcut);
            if (GUI.Button(close, GUIContent.none, Shell.Close))
            {
                visible = false;
                CloseScaleMenu();
            }
            if (Event.current.type == EventType.Repaint)
            {
                float gearSize = Px(16);
                GUI.DrawTexture(new Rect(ScaleButtonRect.x + Px(8), Mathf.Round(ScaleButtonRect.center.y - gearSize / 2),
                    gearSize, gearSize), Shell.Gear);
                if (ScaleButtonRect.Contains(Event.current.mousePosition)) HoverHint = T("window.displayHint");
                float dot = Mathf.Max(1, Px(2));
                for (int i = -3; i <= 3; i++)
                {
                    GUI.DrawTexture(new Rect(close.center.x + (i - .5f) * dot, close.center.y + (i - .5f) * dot, dot, dot), Shell.ActiveRule);
                    GUI.DrawTexture(new Rect(close.center.x + (i - .5f) * dot, close.center.y - (i + .5f) * dot, dot, dot), Shell.ActiveRule);
                }
                for (int i = 0; i < 3; i++)
                    GUI.DrawTexture(new Rect(ScaleButtonRect.xMax - Px(17) + dot * i,
                        ScaleButtonRect.center.y + dot * (i - 1), dot * (5 - 2 * i), dot), Shell.ActiveRule);
            }
            if (Event.current.type == EventType.Repaint && close.Contains(Event.current.mousePosition))
                HoverHint = hide;
        }
        bool MenuButton(Rect rect, string label, GUIStyle style)
        {
            return Notebook.Focus(rect, GUI.Button(rect, label, style));
        }
        void DrawScaleMenu(int id)
        {
            BeginNavigationRows();
            int max = KeeperDisplay.VisibleMaxPercent(Screen.width, Screen.height);
            int current = Math.Min(ui.settings.scalePercent, max);
            var title = scaleMenu.Title;
            float dot = scaleMenuTheme.Px(2), spacing = scaleMenuTheme.Px(5);
            if (Event.current.type == EventType.Repaint)
                for (int i = 0; i < 6; i++)
                    GUI.DrawTexture(new Rect(title.x + spacing * (i % 2),
                        title.center.y - scaleMenuTheme.Px(6) + spacing * (i / 2), dot, dot), scaleMenuShell.ActiveRule);
            title.xMin += scaleMenuTheme.Px(14);
            if (aboutOpen) DrawAbout(title);
            else if (reportOpen) DrawReport(title);
            else DrawSettings(title, current, max);
            EndNavigationRows(null);
            settingsHaveFocus = GUIUtility.keyboardControl != 0;
            GUI.DragWindow(scaleMenu.Title);
            var e = Event.current;
            if (new Rect(0, 0, scaleMenu.Bounds.width, scaleMenu.Bounds.height).Contains(e.mousePosition) &&
                (e.type == EventType.MouseDown || e.type == EventType.MouseUp || e.type == EventType.ScrollWheel))
                e.Use();
        }
        void DrawSettings(Rect title, int current, int max)
        {
            GUI.Label(title, T("window.scaleRange", KeeperDisplay.MinPercent, max), scaleMenuTheme.Section);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && current > KeeperDisplay.MinPercent;
            if (MenuButton(scaleMenu.Minus, "-", scaleMenuShell.Control))
                SetDisplayScale(KeeperDisplay.Step(current, -1, Screen.width, Screen.height));
            GUI.enabled = enabled;
            // A focused GUI.Window receives editing keys before the outer window.
            // Handle them before the single-line field consumes Return or Escape.
            var e = Event.current;
            bool editing = enabled && e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "notebook-scale";
            bool enter = editing && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            if (editing && e.keyCode == KeyCode.Escape)
            {
                inputGuard.ConsumeEscape();
                DeferUiChange(CloseScaleMenu);
                e.Use();
            }
            else if (enter) e.Use();
            GUI.SetNextControlName("notebook-scale");
            scaleInput = GUI.TextField(scaleMenu.Value, scaleInput, 3, scaleMenuTheme.Search);
            GUI.enabled = enabled && current < max;
            if (MenuButton(scaleMenu.Plus, "+", scaleMenuShell.Control))
                SetDisplayScale(KeeperDisplay.Step(current, 1, Screen.width, Screen.height));
            GUI.enabled = enabled;
            if (MenuButton(scaleMenu.Reset, T("window.scaleReset"), scaleMenuShell.Control))
                SetDisplayScale(Math.Min(100, max), true);
            int value;
            bool valid = int.TryParse(scaleInput, out value) && value >= KeeperDisplay.MinPercent && value <= max;
            GUI.enabled = enabled && valid;
            if ((MenuButton(scaleMenu.Apply, T("window.scaleApply"), scaleMenuShell.Control) || enter) && valid)
                SetDisplayScale(value, true);
            GUI.enabled = enabled;
            GUI.DrawTexture(scaleMenu.Divider, scaleMenuShell.TabRule);
            GUI.Label(scaleMenu.HudTitle, T("window.hudTitle"), scaleMenuTheme.Section);
            DrawHudSettings();
            if (Diagnostic != null && SaveReport != null &&
                MenuButton(scaleMenu.Report, T("window.report"), scaleMenuShell.HudAction))
                DeferUiChange(OpenReport);
            if (HasVersion() && MenuButton(scaleMenu.About, T("window.about") + " · " + Info("version"), scaleMenuShell.HudAction))
                DeferUiChange(OpenAbout);
        }
        // Older development hosts return a status word for unknown diagnostic requests.
        bool HasVersion()
        {
            string value = Diagnostic == null ? null : Info("version");
            return !string.IsNullOrEmpty(value) && char.IsDigit(value[0]);
        }
        void DrawHudSettings()
        {
            var h = Context.Session.GoalHud;
            bool visible = HudToggle(scaleMenu.Visible, "goals.visible", h.visible);
            bool collected = HudToggle(scaleMenu.Collected, "goals.collected", h.showCollected);
            bool highlight = HudToggle(scaleMenu.Highlight, "goals.highlight", h.highlight);
            int scale = HudAdjustment(scaleMenu.HudScale, "goals.scale", h.scale,
                GoalHudSettings.MinScale, GoalHudSettings.MaxScale, 25);
            int opacity = HudAdjustment(scaleMenu.Opacity, "goals.opacity", h.opacity,
                GoalHudSettings.MinOpacity, GoalHudSettings.MaxOpacity, 10);
            bool reset = MenuButton(scaleMenu.Position, T("goals.resetPosition"), scaleMenuShell.HudAction);
            if (reset || visible != h.visible || collected != h.showCollected || highlight != h.highlight ||
                scale != h.scale || opacity != h.opacity)
                DeferUiChange(() =>
                {
                    h.visible = visible;
                    h.showCollected = collected;
                    h.highlight = highlight;
                    h.scale = scale;
                    h.opacity = opacity;
                    if (reset) { h.x = GoalHudSettings.DefaultX; h.y = GoalHudSettings.DefaultY; }
                    Context.Session.SaveGoalHud();
                });
        }
        bool HudToggle(Rect row, string label, bool value)
        {
            float width = scaleMenuTheme.Px(66);
            var button = new Rect(row.xMax - width, row.y, width, row.height);
            GUI.Label(new Rect(row.x, row.y, row.width - width - scaleMenuTheme.Px(6), row.height),
                T(label), scaleMenuShell.HudLabel);
            return MenuButton(button, T(value ? "window.hudOn" : "window.hudOff"),
                value ? scaleMenuShell.HudOn : scaleMenuShell.HudOff) ? !value : value;
        }
        int HudAdjustment(Rect row, string label, int value, int min, int max, int step)
        {
            float width = scaleMenuTheme.Px(30), gap = scaleMenuTheme.Px(6);
            var plus = new Rect(row.xMax - width, row.y, width, row.height);
            var minus = new Rect(plus.x - gap - width, row.y, width, row.height);
            var count = new Rect(minus.x - scaleMenuTheme.Px(58), row.y, scaleMenuTheme.Px(48), row.height);
            GUI.Label(new Rect(row.x, row.y, count.x - row.x, row.height), T(label), scaleMenuShell.HudLabel);
            GUI.Label(count, value + "%", scaleMenuShell.HudValue);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && value > min;
            bool down = MenuButton(minus, "−", scaleMenuShell.HudAction);
            GUI.enabled = enabled && value < max;
            bool up = MenuButton(plus, "+", scaleMenuShell.HudAction);
            GUI.enabled = enabled;
            return up ? Math.Min(max, value + step) : down ? Math.Max(min, value - step) : value;
        }
        void SetDisplayScale(int percent, bool closeMenu = false)
        {
            DeferUiChange(() =>
            {
                ui.settings.scalePercent = percent;
                scaleInput = percent.ToString();
                ui.settings.autoScale = false;
                ui.settingsDirty = true;
                if (closeMenu) CloseScaleMenu();
                FlushUserState();
            });
        }
        string pendingHint;
        float pendingHintSince;
        const float HoverHintDelay = .4f;
        void DrawHoverHint()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (string.IsNullOrEmpty(HoverHint))
            {
                pendingHint = null;
                return;
            }
            // A short dwell keeps hints from flashing while the pointer crosses rows.
            if (HoverHint != pendingHint)
            {
                pendingHint = HoverHint;
                pendingHintSince = Time.realtimeSinceStartup;
            }
            if (Time.realtimeSinceStartup - pendingHintSince < HoverHintDelay) return;
            var content = new GUIContent(HoverHint);
            float width = Mathf.Ceil(Mathf.Min(Shell.TooltipLine.CalcSize(content).x, Math.Min(Px(290), window.width - Px(16))));
            float height = Shell.Tooltip.CalcHeight(content, width);
            var mouse = Event.current.mousePosition;
            // Below and to the left of the pointer: the hovered control, the row above and
            // the action column on the right stay readable.
            float y = mouse.y + Px(22);
            if (y + height > window.height - Px(8)) y = mouse.y - height - Px(10);
            var rect = new Rect(Mathf.Clamp(mouse.x - width + Px(12), Px(8), window.width - width - Px(8)),
                Mathf.Clamp(y, Px(8), window.height - height - Px(8)), width, height);
            GUI.Label(rect, content, Shell.Tooltip);
        }

    }
}
