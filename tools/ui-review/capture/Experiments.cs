using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Persistence;
using UnityEngine;

// Transitions run only inside the disposable slot-25 runner. Reflection keeps a driver
// built against a pre-feature runtime usable for ordinary smoke comparisons.
public sealed partial class NotebookCapture
{
    int stage;
    BaseGUI experimentWindow;
    static object Call(object owner, string method, params object[] args)
    {
        return owner.GetType().GetMethod(method, Fields).Invoke(owner, args);
    }
    void ResetExperiment()
    {
        stage = 0;
        if (overlay.GetType().GetField("padMode", Fields) != null) Set(overlay, "padMode", false);
        if (overlay.GetType().GetMethod("CloseScaleMenu", Fields) != null) Call(overlay, "CloseScaleMenu");
        var goals = Field<object>(overlay, "goalsPanel");
        if (goals.GetType().GetField("budgetOpen", Fields) != null) Set(goals, "budgetOpen", false);
        if (overlay.GetType().GetMethod("EndNavigation", Fields) != null) Call(overlay, "EndNavigation");
    }

    object originalCounts;
    void RestoreExperiment()
    {
        if (originalCounts != null)
        {
            Set(context.Session.Document, "craftCounts", originalCounts);
            originalCounts = null;
        }
        CapturePlugin.HoverTarget = null;
        if (experimentWindow != null && experimentWindow.is_shown) experimentWindow.OnClosePressed();
        experimentWindow = null;
    }

    void Budget(string mode)
    {
        var c = current;
        int stock = mode == "budget-ready" ? 14 : 10;
        int carried = mode == "budget-remote" ? 6 : stock;
        ApplyInventory(c, new[] { new InventoryCount { item = "wooden_plank", count = carried },
            new InventoryCount { item = "nails", count = 8 } });
        var snapshot = context.Snapshot;
        snapshot.stores = new List<Store>();
        if (carried < stock)
            snapshot.stores.Add(new Store { id = "qa_remote", name = current.language == "ru" ? "Сундук" : "Chest",
                zone = current.language == "ru" ? "Сад" : "Garden", zoneId = "qa_garden",
                items = new List<ItemAmount> { new ItemAmount { id = "wooden_plank", count = stock - carried } } });
        snapshot.stationBagInventory = null;
        snapshot.inventoryIndex = new SnapshotInventory(snapshot);
        var session = context.Session;
        session.RefreshGoals(snapshot, context.Catalog.Index);
        int amount = 6;
        foreach (var id in new[] { "grave_bot_wd_1_2", "grave_top_wd_cross_1_2" })
        {
            var method = context.Catalog.Recipes.First(r => r.id == id);
            session.PinRecipe(method, method.output.First().id, amount, null, true);
            amount += 2;
        }
        session.OpenGoalList();
        var summary = session.GetType().GetProperty("Budget").GetValue(session, null);
        var row = Field<IList>(summary, "lines").Cast<object>().Single(r => Field<string>(r, "item") == "wooden_plank");
        Check("needed", 14L, Field<long>(row, "required"));
        Check("available", (long)stock, Field<long>(row, "world"));
        Check("station accessible", true, Field<bool>(row, "known"));
        Check("at station", (long)carried, Field<long>(row, "local"));
        Set(Field<object>(overlay, "goalsPanel"), "budgetOpen", mode != "budget-closed");
        session.State.goalsExpanded = mode != "budget-hidden";
        applied.Add("detached stock, two production goals");
    }

    bool BudgetStock(int step, bool back)
    {
        var s = context.Session;
        var panel = Field<object>(overlay, "goalsPanel");
        var stock = s.GetType().GetProperty("BudgetStockLine");
        if (step == 0) Budget(current.experiment);
        else if (step == 1) ButtonProbe.Begin((string)Call(panel, "GoalItemTitle", "wooden_plank"), Bounds);
        else if (step == 2)
        {
            Check("opened planks", true, ButtonProbe.Finish());
            Check("stock tab", NotebookTab.Inventory, s.ActiveTab);
            // Older versions showed only the last goal. Keep their original return path for comparison.
            if (stock != null)
            {
                var line = stock.GetValue(s, null);
                Check("combined demand", 14L, Field<long>(line, "required"));
                Check("world stock", 10L, Field<long>(line, "world"));
                Check("at stations", current.experiment == "budget-remote" ? 6L : 10L, Field<long>(line, "local"));
            }
            if (!back) return false;
            string label = stock != null ? KeeperAssistantMod.Localization.ModText.Get("budget.back", current.language)
                : (string)Call(Field<object>(overlay, "inventoryPanel"), "GoalBackLabel", s, false);
            ButtonProbe.Begin(label, Bounds);
        }
        else
        {
            Check("pressed stock back", true, ButtonProbe.Finish());
            Check("returned to Now", NotebookTab.Now, s.ActiveTab);
            if (stock != null)
                Check("estimate still open", true, s.State.goalPageId == null && Field<bool>(panel, "budgetOpen"));
            return false;
        }
        return true;
    }

    bool Inspect(bool preview)
    {
        var gui = GUIElements.me;
        var inspect = Field<object>(runtime, "shortcut");
        var session = context.Session;
        session.Visible = current.experiment == "retarget";
        GameObject target;
        string recipe = null;
        if (current.experiment == "workbench")
        {
            var row = gui.craft.GetComponentsInChildren<CraftItemGUI>().First(r => r.current_craft != null &&
                context.Catalog.Recipes.Any(m => m.id == r.current_craft.id && !m.hidden && (!m.needsUnlock || m.unlocked) &&
                    m.output.Count > 0 && context.Catalog.Index.Options(m.output[0].id).Any(o => o.id == m.id)));
            recipe = row.current_craft.id;
            target = row.gameObject;
        }
        else
        {
            bool pack = current.experiment != "inspect";
            var cells = current.experiment == "trade" ? gui.vendor.vendor_panel.GetComponentsInChildren<BaseItemCellGUI>() :
                pack ? gui.inventory.GetComponentsInChildren<BaseItemCellGUI>() :
                gui.chest.chest_panel.GetComponentsInChildren<BaseItemCellGUI>();
            var cell = cells.First(x => x.item != null && x.item.value > 0 && !string.IsNullOrEmpty(x.item_id) &&
                (current.item == null || x.item_id == current.item));
            target = cell.gameObject;
        }
        if (preview)
        {
            CapturePlugin.HoverTarget = target;
            if (Field<int>(inspect, "hintFrame") != Time.frameCount) return true;
            var hint = Field<Rect>(inspect, "hintBounds");
            var slot = Field<Rect>(inspect, "slot");
            if (recipe == null) Check("native slot measured", true, slot.width > 0 && slot.height > 0);
            if (current.compare == "tooltip")
            {
                Check("painted F6", true, TextAudit.HasLabel("F6"));
                Check("painted Shift", true, TextAudit.HasLabel("Shift"));
                Check("painted sale action", true, TextAudit.HasLabel(current.language == "ru" ? "Кому продать" : "Who buys it?"));
                Check("painted uses action", true, TextAudit.HasLabel(current.language == "ru" ? "Применение" : "Uses"));
            }
            Check("tooltip drawn", true, hint.width > 0 && !hint.Overlaps(slot));
            applied.Add("tip " + (int)hint.x + " " + (int)hint.y + " " + (int)hint.width + " " + (int)hint.height);
            applied.Add("slot " + (int)slot.x + " " + (int)slot.y + " " + (int)slot.width + " " + (int)slot.height);
            Check("tooltip target", current.item ?? Field<string>(inspect, "item"), Field<string>(inspect, "item"));
            Check("shortcut shown", Application.platform == RuntimePlatform.OSXPlayer ? "Fn+F6" : "F6", Field<string>(inspect, "keyLabel"));
            Check("action shown", true, !string.IsNullOrEmpty(Field<string>(inspect, "primary")));
            return false;
        }
        if (current.experiment == "retarget")
        {
            var rect = Field<Rect>(overlay, "window");
            Check("inside window ignored", false, Call(inspect, "Handle", target, rect.center, true, false));
            Check("already open", true, session.Visible);
        }
        var outside = new Vector2(Screen.width - 4, Screen.height - 4);
        if (current.experiment == "retarget" && overlay.GetType().GetField("notebookHasFocus", Fields) != null)
        {
            var key = Field<KeyCode>(inspect, "Key");
            bool focus = Field<bool>(overlay, "notebookHasFocus");
            try
            {
                Set(inspect, "Key", KeyCode.K);
                Set(overlay, "notebookHasFocus", true);
                Check("letter ignored while typing", false, Call(inspect, "Handle", target, outside, true, false));
            }
            finally
            {
                Set(inspect, "Key", key);
                Set(overlay, "notebookHasFocus", focus);
            }
        }
        bool ok = (bool)Call(inspect, "Handle", target, outside, true, current.experiment == "pack");
        Check("native target accepted", true, ok);
        Check("opened", true, session.Visible);
        var page = session.State.browser.page;
        if (current.experiment != "trade")
            Check("opened section", recipe != null ? KeeperRecipes.Page.Section.Craft :
                current.experiment == "pack-sale" || current.experiment == "retarget" ?
                KeeperRecipes.Page.Section.Sale : KeeperRecipes.Page.Section.Uses, page.section);
        if (recipe != null) Check("exact method", recipe, page.recipe);
        else Check("exact stack", current.item ?? target.GetComponent<BaseItemCellGUI>().item_id, page.item);
        if (ok) Refresh();
        return true;
    }

    bool SettingsMenu(int step)
    {
        var hud = context.Session.State.settings.goalHud;
        var goals = Field<object>(overlay, "goalsPanel");
        if (goals.GetType().GetField("settingsOpen", Fields) != null)
        {
            if (step == 0) Call(overlay, "OpenScaleMenu");
            return step == 0;
        }
        // Go up from the first row, activate the header, then change and restore HUD visibility.
        switch (step)
        {
            case 0: case 1: Call(overlay, "Navigate", "up"); break;
            case 2: case 4: case 5: Call(overlay, "Navigate", "select"); break;
            case 3:
                Check("menu navigation hint", true, TextAudit.HasLabel(current.language == "ru" ? "По пунктам" : "Menu items"));
                Check("opened display menu", true, Field<object>(overlay, "scaleMenu") != null);
                if (current.experiment == "focus-menu") return false;
                for (int i = 0; i < 4; i++) Call(overlay, "Navigate", "down");
                break;
            case 6:
                Check("restored HUD", false, hud.visible);
                Call(overlay, "Navigate", "back");
                break;
            case 7:
                Check("settings back keeps notebook", true, context.Session.Visible && Field<object>(overlay, "scaleMenu") == null);
                Call(overlay, "Navigate", "release");
                ButtonProbe.Begin(current.percent + "%", Bounds);
                break;
            case 8:
                Check("pressed header button", true, ButtonProbe.Finish());
                Check("display menu reopened", true, Field<object>(overlay, "scaleMenu") != null);
                return false;
        }
        if (step == 5) Check("enabled HUD from menu", true, hud.visible);
        return true;
    }

    int GoalRow()
    {
        // Older builds have another disclosure above the goals header.
        return Now.GetType().GetField("Notes", Fields) == null ? 9 : 10;
    }

    bool ToggleEstimate(int step)
    {
        var goals = Field<object>(overlay, "goalsPanel");
        if (step == 0)
        {
            Budget("budget-closed");
            Call(overlay, "Navigate", "up");
        }
        else if (step == 1)
        {
            // Six days, two visitor actions and the goals header.
            for (int i = 0, steps = GoalRow(); i < steps; i++) Call(overlay, "Navigate", "down");
        }
        else if (step <= 4)
        {
            Check("estimate open " + step, step == 3, Field<bool>(goals, "budgetOpen"));
            Check("goals still open " + step, true, context.Session.State.goalsExpanded);
            Call(overlay, "Navigate", "select");
        }
        else if (step == 5)
        {
            Check("estimate reopened", true, Field<bool>(goals, "budgetOpen"));
            Call(overlay, "Navigate", "release");
        }
        else return false;
        return true;
    }

    public bool Advance(bool baseline)
    {
        int step = stage++;
        string mode = current.experiment;
        var s = context.Session;
        if (baseline && (mode.StartsWith("budget") ? s.GetType().GetProperty("Budget") == null :
            mode.StartsWith("focus") || mode == "select" || mode == "return-list" || mode == "return" ? overlay.GetType().GetField("cursor", Fields) == null :
            (mode == "pack" || mode == "pack-sale" || mode == "trade" || mode == "retarget" || mode == "workbench" || mode == "inspect") &&
                runtime.GetType().GetField("shortcut", Fields) == null))
        {
            applied.Add("base screen only (feature unavailable)");
            return false;
        }
        if (mode == "craft-closed" || mode == "craft-reopen")
        {
            var page = s.State.browser.page;
            if (baseline && page.GetType().GetField("showCraftUses", Fields) == null) return false;
            if (step > 0) Check("craft header pressed " + step, true, ButtonProbe.Finish());
            Check("craft expanded " + step, step != 1, Field<bool>(page, "showCraftUses"));
            Check("buildings unchanged " + step, false, Field<bool>(page, "showBuildings"));
            if (step == 2 || step == 1 && mode == "craft-closed") return false;
            int count = Field<IList>(recipes, "crafts").Count;
            Check("craft recipes " + step, current.item == "peat" ? 4 : 9, count);
            ButtonProbe.Begin(KeeperAssistantMod.Localization.ModText.Get("ui.craft", current.language)
                + " (" + count + ")", Bounds);
            return true;
        }
        if (mode == "peat-buildings" || mode == "peat-history")
        {
            if (s.Document.GetType().GetField("craftCounts", Fields) == null) return false;
            if (mode == "peat-history")
            {
                if (step == 0)
                {
                    originalCounts = Field<object>(s.Document, "craftCounts");
                    Set(s.Document, "craftCounts", new Dictionary<string, int> { { "sack_star_gold", 5 }, { "sack_clock_silver", 2 } });
                    Set(recipes, "rankedPage", null);
                    applied.Add("QA history: five quality II and two growth I batches");
                    return true;
                }
                var ranked = Field<IList>(recipes, "crafts");
                Check("most frequent first", "sack_star_gold", Field<RecipeDefinition>(ranked[0], "Recipe").id);
                return false;
            }
            if (step == 0)
            {
                var count = Field<IList>(recipes, "buildings").Count;
                Check("peat blueprints", 19, count);
                ButtonProbe.Begin(KeeperAssistantMod.Localization.ModText.Get("recipes.buildingUses", current.language)
                    + " (" + count + ")", Bounds);
                return true;
            }
            if (step == 1)
            {
                Check("building list clicked", true, ButtonProbe.Finish());
                Check("buildings expanded", true, Field<bool>(s.State.browser.page, "showBuildings"));
                s.CurrentList.y = 220 * s.State.settings.panelScale;
                return true;
            }
            return false;
        }
        if (mode == "about")
        {
            if (step == 0) { Call(overlay, "OpenScaleMenu"); return true; }
            if (baseline && overlay.GetType().GetMethod("OpenAbout", Fields) == null) return false;
            var signal = Field<Func<string, int[], Exception, string>>(overlay, "Diagnostic");
            var version = signal("version", null, null);
            if (step == 1)
            {
                ButtonProbe.Begin(KeeperAssistantMod.Localization.ModText.Get("window.about", current.language) + " · " + version,
                    new Rect(0, 0, Screen.width, Screen.height));
                return true;
            }
            Check("about button", true, ButtonProbe.Finish());
            Check("about opened", true, Field<bool>(overlay, "aboutOpen"));
            Check("version shown", true, TextAudit.HasLabel(version));
            Check("build shown", true, TextAudit.HasLabel(signal("build", null, null)));
            var commit = signal("sourceCommit", null, null);
            if (commit != null) Check("commit shown", true, TextAudit.HasLabel(commit.Substring(0, 10)));
            return false;
        }
        if (mode == "report")
        {
            if (step == 0 && s.GetType().GetProperty("Budget") != null) Budget("budget-closed");
            if (overlay.GetType().GetMethod("OpenReport", Fields) == null)
            {
                if (step == 0) Call(overlay, "OpenScaleMenu");
                return step == 0;
            }
            var signal = Field<Func<string, int[], Exception, string>>(overlay, "Diagnostic");
            if (step == 0)
            {
                Call(overlay, "OpenScaleMenu");
                return true;
            }
            if (step == 2)
            {
                Check("report menu pressed", true, ButtonProbe.Finish());
                Check("report menu opened", true, Field<bool>(overlay, "reportOpen"));
                Check("no budget by default", false, Field<bool>(overlay, "includeBudget"));
                if (current.percent != 150) return false;
            }
            if (step == 3 || step == 4)
            {
                Check("trace button", true, ButtonProbe.Finish());
                Check("trace state", step == 3 ? "on" : "off", signal("tracing", null, null));
            }
            if (step == 5)
            {
                Check("budget pressed", true, ButtonProbe.Finish());
                Check("explicit budget opt-in", true, Field<bool>(overlay, "includeBudget"));
            }
            if (step >= 6)
            {
                if (step == 6) Check("create pressed", true, ButtonProbe.Finish());
                // The worker can finish after Repaint but before the status check.
                string status = signal("status", null, null);
                string saved = KeeperAssistantMod.Localization.ModText.Get("window.reportSaved", current.language);
                if (status == "writing" || (status == "saved" && !TextAudit.HasLabel(saved) && step < 15)) return true;
                Check("zip created", "saved", status);
                Check("confirmation painted", true, TextAudit.HasLabel(saved));
                Check("consent reset", false, Field<bool>(overlay, "includeBudget"));
                return false;
            }
            string reportKey = step == 1 ? "window.report" : step == 2 ? "window.reportTrace" :
                step == 3 ? "window.reportStop" : step == 4 ? "window.hudOff" : "window.reportCreate";
            ButtonProbe.Begin(KeeperAssistantMod.Localization.ModText.Get(reportKey, current.language),
                new Rect(0, 0, Screen.width, Screen.height));
            return true;
        }
        if (mode == "launcher")
        {
            Check("painted F8", true, TextAudit.HasLabel("F8"));
            return false;
        }
        if (mode == "scale" || mode == "focus-menu") return SettingsMenu(step);
        if (mode == "budget-stock" || mode == "budget-remote" || mode == "budget-return") return BudgetStock(step, mode == "budget-return");
        if (mode == "budget" && Field<object>(overlay, "goalsPanel").GetType().GetField("settingsOpen", Fields) == null)
            return ToggleEstimate(step);
        if (mode == "focus-day" || mode == "focus-map")
        {
            if (step == 0) { Call(overlay, "Navigate", "up"); return true; }
            int row = mode == "focus-day" ? 1 : 6;
            if (step == 1)
            {
                for (int i = 0; i < row; i++) Call(overlay, "Navigate", "down");
                return true;
            }
            if (step == 2)
            {
                var cursor = Field<object>(overlay, "cursor");
                Check("calendar focus", row, cursor.GetType().GetProperty("Index").GetValue(cursor, null));
                if (mode == "focus-map") return false;
                Call(overlay, "Navigate", "select"); return true;
            }
            Check("day changed", true, Field<int?>(Now, "previewDay").HasValue);
            return false;
        }
        if (mode == "focus-catalog")
        {
            if (step < 2) { Call(overlay, "Navigate", "previous"); return true; }
            if (step == 2)
            {
                Check("back on Now", NotebookTab.Now, s.ActiveTab);
                int steps = GoalRow();
                if (Field<object>(overlay, "goalsPanel").GetType().GetField("settingsOpen", Fields) != null) steps++;
                for (int i = 0; i < steps; i++) Call(overlay, "Navigate", "down");
                return true;
            }
            if (step == 3) { Call(overlay, "Navigate", "select"); return true; }
            if (step == 4)
            {
                Check("goal picker tab", NotebookTab.Recipes, s.ActiveTab);
                Check("return to Now available", true, Call(overlay, "CanReturnToNow"));
                Call(overlay, "Navigate", "back");
                return true;
            }
            if (step == 5)
            {
                Check("Back returns to Now", true, s.Visible && s.ActiveTab == NotebookTab.Now);
                Call(overlay, "OpenGoalCatalog", NotebookTab.Recipes);
                return true;
            }
            return false;
        }
        if (mode == "focus" || mode == "focus-pad" || mode == "select" || mode == "return-list" || mode == "return" || mode == "focus-pin" || mode == "focus-release")
        {
            var cursor = Field<object>(overlay, "cursor");
            if (step == 0) { Call(overlay, "Navigate", "previous"); return true; }
            if (step == 1) { Check("previous tab", NotebookTab.Quests, s.ActiveTab); Call(overlay, "Navigate", "next"); return true; }
            if (step <= 6) { Call(overlay, "Navigate", "down"); return true; }
            if (step == 7)
            {
                Check("row index", 5, cursor.GetType().GetProperty("Index").GetValue(cursor, null));
                if (mode == "focus-pad")
                {
                    Set(overlay, "padMode", true);
                    Set(overlay, "NavigationButton", 11);
                    return true;
                }
                if (mode == "focus")
                {
                    foreach (string key in new[] { "Tab", "Enter", "Esc", "Ctrl", current.language == "ru" ? "В игру" : "Back to game" })
                        Check("keyboard hint " + key, true, TextAudit.HasLabel(key));
                    return false;
                }
                if (mode == "focus-release")
                {
                    Call(overlay, "Navigate", "release");
                    Check("window kept", true, s.Visible);
                    Check("focus released", false, cursor.GetType().GetProperty("Active").GetValue(cursor, null));
                    // Advance runs after painting. Capture the next settled repaint without the focus chrome.
                    return true;
                }
                Call(overlay, "Navigate", "select"); return true;
            }
            if (mode == "focus-pad")
            {
                foreach (string key in new[] { "LB", "RB", "A", "B" })
                    Check("controller hint " + key, true, TextAudit.HasLabel(key));
                Check("keyboard hidden", false, TextAudit.HasLabel("Tab"));
                Check("default binding", step == 10, TextAudit.HasLabel("L3"));
                Check("custom binding", step == 8, TextAudit.HasLabel("#11"));
                Check("return action", step != 9, TextAudit.HasLabel(current.language == "ru" ? "В игру" : "Back to game"));
                if (step == 10) return false;
                Set(overlay, "NavigationButton", step == 8 ? -1 : 8);
                return true;
            }
            if (mode == "focus-release") return false;
            if (mode == "focus-pin" && step >= 9)
            {
                if (step == 9)
                {
                    Check("opened recipe", true, s.State.browser.page.item != null);
                    for (int i = 0; i < 5; i++) Call(overlay, "Navigate", "down");
                    return true;
                }
                Check("recipe action focus", 5, cursor.GetType().GetProperty("Index").GetValue(cursor, null));
                return false;
            }
            if (step == 8) return true;
            if (step == 9)
            {
                Check("card", true, s.State.browser.page.item != null);
                if (mode == "select") return false;
                Call(overlay, "Navigate", "back"); return true;
            }
            if (step == 10)
            {
                Check("back to list", null, s.State.browser.page.item);
                if (mode == "return-list") return false;
                Call(overlay, "Navigate", "back");
                Check("closed", false, s.Visible);
                return true;
            }
            if (step == 11) { s.Visible = true; return true; }
            return false;
        }
        if (mode == "pack" || mode == "pack-sale" || mode == "trade" || mode == "retarget" || mode == "workbench")
        {
            if (step == 0)
            {
                if (mode == "trade")
                {
                    var npc = WorldMap.objs.First(o => o != null && !o.is_removed && o.obj_id == "npc_tavern owner");
                    GUIElements.me.vendor.Open(npc, null);
                    experimentWindow = GUIElements.me.vendor;
                }
                else if (mode != "workbench")
                {
                    GUIElements.me.game_gui.OpenAtTab((GameGUI.TabType)0);
                    experimentWindow = GUIElements.me.game_gui;
                }
                else
                {
                    var bench = WorldMap.objs.First(o => o != null && !o.is_removed && o.obj_id == current.storage);
                    GUIElements.me.craft.OpenCraftList(bench);
                    experimentWindow = GUIElements.me.craft;
                }
                return true;
            }
            if (current.hideWindow) return Inspect(true);
            if (step == 2 && mode == "workbench")
                Check("rendered exact method", s.State.browser.page.recipe, Field<string>(recipes, "currentRecipeId"));
            return step == 1 && Inspect(false);
        }
        if (mode == "inspect" && current.hideWindow) return Inspect(true);
        if (step != 0) return false;
        if (mode == "inspect") return Inspect(false);
        if (mode.StartsWith("budget")) Budget(mode);
        return true;
    }
}
