using System;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    public sealed partial class OverlayWindow
    {
        readonly NotebookCursor cursor = new NotebookCursor();
        public int NavigationButton = 8;
        int releaseFrame = -1;
        bool padMode;
        float nextMove;

        bool NavigationOwnsInput() { return cursor.Active || releaseFrame == Time.frameCount; }
        void EndNavigation()
        {
            if (cursor.Active) releaseFrame = Time.frameCount;
            cursor.Stop();
        }

        // Opt-in focus. Native text/menus keep their original keyboard and controller.
        void PollNavigation()
        {
            if (suspended || NativeMenuOpen() || UICamera.inputHasFocus ||
                npcOverlay.MapOpen || npcOverlay.HasQuestMenu || questCharacters.HasNativeWindow ||
                snapshot == null || !snapshot.gameStarted || IdentityError != null)
            {
                EndNavigation();
                return;
            }
            bool pad = NavigationButton >= 0 &&
                Input.GetKeyDown((KeyCode)((int)KeyCode.JoystickButton0 + NavigationButton));
            if (pad && !visible) visible = true;
            if (!visible) { EndNavigation(); return; }
            bool cycle = Input.GetKeyDown(KeyCode.Tab);
            if (cycle && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
            {
                if (cursor.Active) Navigate("release");
                return;
            }
            if (!cursor.Active)
            {
                if (!pad && !cycle) return;
                padMode = pad;
                cursor.Start();
                return;
            }
            if (pad) { Navigate("release"); return; }
            bool back = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace) ||
                Input.GetKeyDown(KeyCode.JoystickButton1);
            if (back) { Navigate("back"); return; }
            int delta = cycle ? (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1)
                : Input.GetKeyDown(KeyCode.JoystickButton4) || Input.GetKeyDown(KeyCode.LeftArrow) ? -1
                : Input.GetKeyDown(KeyCode.JoystickButton5) || Input.GetKeyDown(KeyCode.RightArrow) ? 1 : 0;
            if (delta != 0) { Navigate(delta < 0 ? "previous" : "next"); return; }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetKeyDown(KeyCode.JoystickButton0)) { Navigate("select"); return; }
            float axis = padMode ? OverlayInputGuard.ReadDirection().y : 0;
            int move = Input.GetKey(KeyCode.UpArrow) || axis > .55f ? -1 :
                Input.GetKey(KeyCode.DownArrow) || axis < -.55f ? 1 : 0;
            if (move == 0) nextMove = 0;
            else if (Time.realtimeSinceStartup >= nextMove)
            {
                Navigate(move < 0 ? "up" : "down");
                nextMove = Time.realtimeSinceStartup + (nextMove == 0 ? .35f : .13f);
            }
        }

        void Navigate(string command)
        {
            if (command == "release") { EndNavigation(); return; }
            if (!cursor.Active) cursor.Start();
            // The header follows the list in focus order. Up from the first row reaches it
            // without moving the scroll view or renumbering the page's actions.
            if (command == "up" || command == "down")
            {
                if (!ScaleMenuOpen && command == "up" && cursor.Index == 0) cursor.Move(cursor.Count - 1);
                else if (!ScaleMenuOpen && command == "down" && cursor.Index == cursor.Count - 1) cursor.Move(-cursor.Index);
                else cursor.Move(command == "up" ? -1 : 1);
            }
            else if (command == "select") cursor.Select();
            else if (command == "next" || command == "previous")
            {
                if (ScaleMenuOpen) { cursor.Move(command == "next" ? 1 : -1); return; }
                startCatalog = -1;
                tab = NotebookCursor.Tab(tab, command == "next" ? 1 : -1);
                cursor.Reset();
            }
            else if (command == "back")
            {
                inputGuard.ConsumeEscape();
                if (ScaleMenuOpen) { BackFromSettings(); return; }
                var session = Context.Session;
                if (tab == NotebookTab.Recipes && recipesPanel.ShowingErrand) recipesPanel.BackErrand();
                else if (CanReturnToNow()) BackToNow();
                else if (tab == NotebookTab.Recipes && ui.browser.page.item != null)
                    ((IRecipesPanelState)session).BackRecipe(snapshot);
                else if (tab == NotebookTab.Quests && ui.expandedTask != null)
                    ((IQuestPanelState)session).ToggleTask(ui.expandedTask);
                else if (tab == NotebookTab.Now && CurrentList != ui.now) session.OpenGoalList();
                else if (tab == NotebookTab.Inventory && session.FromBudget)
                    ((IInventoryPanelState)session).BackFromStock(snapshot);
                else if (tab == NotebookTab.Inventory && ui.expandedStock != null)
                    ((IInventoryPanelState)session).ToggleStockItem(ui.expandedStock);
                else if (tab == NotebookTab.Inventory && ui.stockReturnTab >= 0)
                    ((IInventoryPanelState)session).BackFromStock(snapshot);
                else visible = false;
                cursor.Reset();
            }
        }

        void BeginNavigationRows()
        {
            Notebook.Cursor = cursor.Active ? cursor : null;
            Notebook.keepFocus = false;
            Notebook.focusRows = 0;
            Notebook.focusRect = new Rect();
            if (cursor.Active && Event.current.type == EventType.Layout) GUIUtility.keyboardControl = 0;
        }
        void EndNavigationRows(KeeperPlanState.ListView list)
        {
            var hit = Notebook.focusRect;
            if (list != null && Notebook.Focus(ScaleButtonRect, false)) DeferUiChange(OpenScaleMenu);
            Notebook.Cursor = null;
            if (!cursor.Active) return;
            if (Event.current.type == EventType.Layout && cursor.Submit)
            {
                // All activation handlers enqueue their state change for the next layout.
                if (list != null && !Notebook.keepFocus && DeferredUiChange != null) cursor.Reset();
                else cursor.Measure(Notebook.focusRows);
            }
            if (Event.current.type != EventType.Repaint) return;
            if (list != null && hit.height > 0 && contentViewport.height > 0)
            {
                if (hit.y < list.y) list.y = Mathf.Max(0, hit.y - Px(6));
                else if (hit.yMax > list.y + contentViewport.height)
                    list.y = hit.yMax - contentViewport.height + Px(6);
            }
            cursor.Measure(Notebook.focusRows);
        }
    }
}
