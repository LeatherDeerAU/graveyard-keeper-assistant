using System;
using System.Collections;
using System.Reflection;
using System.Linq;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.UI;
using UnityEngine;

// Built once against each exact runtime DLL. The production panels draw every frame.
public sealed partial class NotebookCapture : INotebookCapture
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    readonly OverlayContext context;
    readonly OverlayWindow overlay;
    readonly RecipesPanel recipes;
    readonly object runtime;
    static FieldInfo Member(object value, string name)
    {
        var type = value.GetType();
        var field = type.GetField(name, Fields);
        if (field == null) throw new MissingFieldException(type.FullName, name);
        return field;
    }

    static void Set(object value, string name, object data)
    {
        Member(value, name).SetValue(value, data);
    }

    static T Field<T>(object value, string name)
    {
        return (T)Member(value, name).GetValue(value);
    }

    public NotebookCapture(object entry)
    {
        runtime = Field<object>(entry, "runtime");
        context = Field<OverlayContext>(runtime, "context");
        overlay = Field<OverlayWindow>(runtime, "overlay");
        recipes = Field<RecipesPanel>(overlay, "recipesPanel");
    }

    public void Refresh()
    {
        Set(runtime, "nextPoll", 0f);
    }

    public bool Ready(string language)
    {
        var s = context.Snapshot;
        return s != null && s.gameStarted && s.language == language && s.day == MainGame.me.save.day && context.Catalog.Ready &&
            context.Session.IdentityError == null && context.Error == null;
    }

    static int Tab(string screen)
    {
        switch (screen)
        {
            case "calendar": case "npc-search": case "goal-page": case "goal-hud":
            case "world-f7": case "world-crop": case "native-map": case "native-chest": return NotebookTab.Now;
            case "quests": case "quest-card": return NotebookTab.Quests;
            case "stock-items": case "stock-storages": return NotebookTab.Inventory;
            case "recipes-catalog": case "recipe-craft": case "recipe-chain": case "recipe-methods":
            case "recipe-uses": case "recipe-sales": case "ink": case "chain": case "sales": return NotebookTab.Recipes;
            default: throw new ArgumentException("Unknown capture screen " + screen);
        }
    }

    public void Hide() { context.Session.Visible = false; }

    public object OpenOperatorView(CaptureCase scenario)
    {
        // Start on a neutral visible catalogue while retaining the copied slot's
        // goals, storage names, history and display preferences.
        current = scenario;
        var session = context.Session;
        session.ActiveTab = NotebookTab.Recipes;
        ((IRecipesPanelState)session).SearchRecipes("");
        session.Visible = true;
        return overlay;
    }

    public void Open(CaptureCase scenario)
    {
        ResetExperiment();
        var session = context.Session;
        var ui = session.State;
        // A previous scenario or a hot-reload handoff can contain a pinned goal.
        session.Document.markedContainer = null;
        session.Document.markedRecipeStation = null;
        session.Document.resourceGoals.Clear();
        session.Document.activeResourceGoal = null;
        BeginCase(scenario);
        session.RefreshGoals(context.Snapshot, context.Catalog.Index);
        ui.goalsExpanded = ui.onlyFavorites = ui.completedTasks = false;
        ui.expandedTask = ui.questCharacter = ui.goalPageId = ui.taskHistory = ui.taskSpoilers = null;
        ui.worldLabels = scenario.worldLabels || scenario.screen == "world-f7";
        if (ui.worldLabels || scenario.location != null)
            Field<WorldObjectRegistry>(Field<object>(runtime, "worldInspector"), "registry").Clear();
        session.ActiveTab = Tab(scenario.screen);
        var settings = ui.settings;
        settings.autoScale = false;
        settings.scalePercent = scenario.percent;
        settings.notebookWidth = scenario.windowWidth;
        settings.notebookHeight = scenario.windowHeight;
        settings.x = 32;
        settings.y = 56;
        settings.viewportWidth = Screen.width;
        settings.viewportHeight = Screen.height;
        settings.panelScale = KeeperDisplay.Scale(settings, Screen.width, Screen.height);
        Set(overlay, "windowRestored", false);
        var now = Field<object>(overlay, "nowPanel");
        Set(now, "npcQuery", scenario.screen == "npc-search" ? scenario.query : "");
        // The pre-calendar build supports today's card only.
        if (scenario.dayOffset != 0 || now.GetType().GetField("previewDay", Fields) != null)
        {
            Set(now, "lastWeekday", context.Snapshot.weekday);
            Set(now, "previewDay", scenario.dayOffset == 0 ? (int?)null : (context.Snapshot.weekday + scenario.dayOffset) % 6);
        }
        switch (session.ActiveTab)
        {
            case NotebookTab.Quests: OpenJournal(scenario); break;
            case NotebookTab.Recipes: OpenRecipe(scenario); break;
            case NotebookTab.Inventory: OpenInventory(scenario); break;
            case NotebookTab.Now:
                if (scenario.screen == "goal-page" || scenario.screen == "goal-hud" || scenario.showHud || scenario.pinGoal)
                    PinGoal(scenario);
                break;
        }
        settings.goalHud.visible = scenario.showHud || scenario.screen == "goal-hud";
        settings.goalHud.collapsed = false;
        settings.goalHud.scale = scenario.percent;
        if (scenario.pinGoal && scenario.screen == "quest-card") session.ShowQuestOnHud(ui.expandedTask);
        ConfigureHud(scenario);
        session.Visible = !(scenario.hideWindow || scenario.screen == "goal-hud" || scenario.screen == "world-f7" ||
            scenario.screen == "world-crop" || scenario.screen == "native-map" || scenario.screen == "native-chest");
        var list = session.CurrentList;
        list.x = 0;
        list.y = scenario.scroll * settings.panelScale;
        if (session.Visible && Mathf.Abs(settings.panelScale * 100 - scenario.percent) > .01f)
            throw new InvalidOperationException("Requested notebook scale exceeds available screen height");
    }

    TaskInfo FindQuest(CaptureCase c)
    {
        var snapshot = context.Snapshot;
        var task = context.Quests.JournalTasks(snapshot)
            .OrderBy(t => context.Quests.IsComplete(t, snapshot))
            .FirstOrDefault(t => !string.IsNullOrEmpty(c.questId)
                ? t.id == c.questId || QuestGuideService.CardKey(t) == c.questId
                : (context.Quests.CurrentTaskTitle(t, snapshot) + " " + t.text + " " + ItemLabels.NPCName(t.npc))
                    .IndexOf(c.query, StringComparison.OrdinalIgnoreCase) >= 0);
        if (task == null) throw new ArgumentException("Quest not found: " + (c.questId ?? c.query));
        return task;
    }

    void OpenJournal(CaptureCase c)
    {
        var session = context.Session;
        var ui = session.State;
        var panel = Field<object>(overlay, "questPanel");
        if (c.filter == "available" || panel.GetType().GetField("availableNowOnly", Fields) != null)
            Set(panel, "availableNowOnly", c.filter == "available");
        ui.tasks.query = c.query;
        ui.completedTasks = c.filter == "completed";
        ui.onlyFavorites = c.filter == "hud";
        if (ui.onlyFavorites) session.ShowQuestOnHud(QuestGuideService.CardKey(FindQuest(c)));
        if (c.screen != "quest-card") return;
        var task = FindQuest(c);
        ui.expandedTask = QuestGuideService.CardKey(task);
        var help = context.Quests.Describe(task, context.Snapshot, ((IQuestPanelState)session).QuestMethod(ui.expandedTask));
        Set(panel, "readingTask", ui.expandedTask);
        if (c.expandFinder && help.FinderCharacter == null) throw new InvalidOperationException("Quest has no finder: " + ui.expandedTask);
        Set(panel, "expandedFinder", c.expandFinder ? help.FinderCharacter : null);
        var reading = Field<DialogueReadingState>(panel, "reading");
        reading.Reset();
        if (c.expandDialogue)
        {
            if (help.Dialogue == null || help.Dialogue.Conversations.Count == 0)
                throw new InvalidOperationException("No dialogue for " + ui.expandedTask);
            reading.OpenSingle(ui.expandedTask + "/" + help.Dialogue.Conversations[0].Id);
        }
    }

    void OpenInventory(CaptureCase c)
    {
        var ui = context.Session.State;
        ui.stock.query = c.query;
        ui.stockReturnTab = -1;
        ui.exactStockFilter = null;
        ui.stockAcceptedItems = null;
        ui.expandedStock = c.expandItem ?? c.item;
        if (c.markStorage)
        {
            var inventory = context.Snapshot.inventoryIndex;
            var target = inventory.Places(ui.expandedStock)
                .Where(store => c.storage == null || store.id == c.storage)
                .OrderByDescending(store => inventory.InStore(store, ui.expandedStock)).FirstOrDefault();
            if (target == null) throw new ArgumentException("No storage for item " + ui.expandedStock);
            ((IStorageMarkerState)context.Session).ToggleMarker(target);
        }
        var panel = Field<object>(overlay, "inventoryPanel");
        Set(panel, "browsePlaces", c.screen == "stock-storages");
        Set(panel, "selectedPlace", c.storage);
    }

    void PinGoal(CaptureCase c)
    {
        var session = context.Session;
        if (c.questId != null) session.ShowQuestOnHud(QuestGuideService.CardKey(FindQuest(c)));
        else
        {
            string item = ItemId(c.item ?? "ink:ink_jar");
            var chosen = KeeperRecipes.Selected(context.Catalog.Index.Options(item), new KeeperRecipes.Page { item = item });
            if (chosen == null) throw new ArgumentException("No recipe for goal " + item);
            session.PinRecipe(chosen, KeeperRecipes.Output(chosen, item).id, c.quantity, null, c.goalMode != "have");
            if (c.fixture != null && c.fixture.crafted.HasValue)
            {
                var goal = session.Document.resourceGoals.Single();
                int count = c.fixture.crafted.Value;
                session.RecordCraftOutput(new System.Collections.Generic.Dictionary<string, long> { { goal.item, count } });
                Check("crafted", (long)count, goal.craftedCount);
                applied.Add("crafted × " + count);
            }
            if (c.screen == "goal-page") session.OpenGoalStepView(false);
        }
        if (session.ActiveGoal == null) throw new InvalidOperationException("Goal was not pinned");
    }

    static string ItemId(string id)
    {
        switch (id)
        {
            case "health_solution": return "alchemy_2_d_green";
            case "berry_juice": return "potion_berries_juice";
            case "red_wine": return "bottle_red_vine:3";
            default: return id;
        }
    }

    void OpenRecipe(CaptureCase c)
    {
        var session = context.Session;
        var ui = session.State;
        var state = (IRecipesPanelState)session;
        state.SearchRecipes(c.query);
        int filter = Array.IndexOf(new[] { "all", "now", "missing", "no-station" }, c.filter ?? "all");
        Set(recipes, "catalogFilter", filter);
        Set(recipes, "carriedInventory", null);
        if (c.screen == "recipes-catalog") return;
        bool sale = c.screen == "sales" || c.screen == "recipe-sales";
        string item = ItemId(c.item ?? (sale ? "firewood" : "ink:ink_jar"));
        state.OpenRecipe(item, false);
        var page = ui.browser.page;
        page.section = sale ? KeeperRecipes.Page.Section.Sale :
            c.screen == "recipe-uses" ? KeeperRecipes.Page.Section.Uses : KeeperRecipes.Page.Section.Craft;
        var index = context.Catalog.Index;
        var options = index.Options(item);
        if (c.agentRecipe != null) page.recipe = c.agentRecipe;
        if (c.buildZone != null)
        {
            var site = options.FirstOrDefault(r => r.building && r.buildZones.Contains(c.buildZone));
            if (site == null) throw new ArgumentException("No construction site for " + item + " in " + c.buildZone);
            page.recipe = site.id;
            page.buildZone = c.buildZone;
            applied.Add("site " + c.buildZone);
        }
        var chosen = KeeperRecipes.Selected(options, page);
        if (c.agentRecipe != null && (chosen == null || chosen.id != c.agentRecipe))
            throw new InvalidOperationException("Recipe selection failed for " + c.agentRecipe);
        if (c.buildZone != null) Check("blueprint", page.recipe, chosen == null ? null : chosen.id);
        if (c.markStation)
        {
            var target = chosen == null ? null : context.Snapshot.stationLocations
                .Where(s => chosen.stations.Contains(s.objId)).OrderBy(s => s.id, StringComparer.Ordinal).FirstOrDefault();
            if (target == null) throw new ArgumentException("No station for " + item);
            state.ToggleRecipeStation(target);
            Check("workstation", target.id, state.MarkedRecipeStation == null ? null : state.MarkedRecipeStation.id);
            applied.Add("station " + target.objId);
        }
        if (page.section == KeeperRecipes.Page.Section.Craft && chosen == null)
            throw new ArgumentException("Recipe missing for " + item);
        if (c.screen == "recipe-uses" && index.GroupedUses(item, false).All.Count == 0)
            throw new ArgumentException("No recipe uses for " + item);
        if (c.pinDraft)
        {
            Set(recipes, "pinPage", page);
            Set(recipes, "pinDraftRecipe", chosen);
            Set(recipes, "pinDraftItem", KeeperRecipes.Output(chosen, item).id);
            Set(recipes, "pinDraftQuantity", c.quantity.ToString());
            Set(recipes, "pinDraftCraftOnly", c.goalMode != "have");
        }
        if (c.screen == "recipe-methods")
        {
            if (index.Methods(item, page.preferExact).Count < 2) throw new ArgumentException("No alternative methods for " + item);
            state.MethodsOpen = true;
            Set(recipes, "revealChoices", page);
        }
        if (c.screen == "chain" || c.screen == "recipe-chain")
        {
            page.graph = true;
            var expand = typeof(RecipesPanel).GetMethod("ExpandChain", Fields);
            if (expand == null) throw new MissingMethodException(typeof(RecipesPanel).FullName, "ExpandChain");
            expand.Invoke(recipes, new object[] { page, chosen });
            if (page.expanded.Count == 0) throw new InvalidOperationException("Empty ingredient chain");
        }
    }

    public bool HoverCrop(string item)
    {
        var inspector = Field<object>(runtime, "worldInspector");
        var hit = Field<WorldObjectHitTest>(inspector, "hitTest");
        var crop = hit.Objects.Where(p => p.entry.cropItem != null && (item == null || p.entry.cropItem == item)
            && p.rect.width > 0 && new Rect(0, 0, Screen.width, Screen.height).Contains(p.rect.center))
            .OrderBy(p => p.entry.id).FirstOrDefault();
        if (crop == null) return false;
        hit.Show(crop);
        Set(inspector, "hovered", crop);
        return true;
    }

    public Rect Bounds
    {
        get
        {
            if (Scope == "launcher") return (Rect)overlay.GetType().GetProperty("LauncherRect", Fields).GetValue(overlay, null);
            if (Scope == "tooltip")
            {
                // Advance has to open the inventory and start hovering before a tooltip exists.
                var shortcut = runtime.GetType().GetField("shortcut", Fields);
                if (shortcut != null)
                {
                    var hint = Field<Rect>(shortcut.GetValue(runtime), "hintBounds");
                    if (hint.width > 0) return hint;
                }
                return new Rect(0, 0, Screen.width, Screen.height);
            }
            if (Scope == "hud") return Field<Rect>(Hud, "bounds");
            if (Scope == "screen") return new Rect(0, 0, Screen.width, Screen.height);
            return Field<Rect>(overlay, "window");
        }
    }

    public bool Painted(CaptureCase scenario)
    {
        var session = context.Session;
        if (!Ready(scenario.language) || (!ButtonRun && scenario.experiment == null && session.ActiveTab != Tab(scenario.screen)) ||
            session.Visible != Field<bool>(overlay, "notebookDrawnLastPass")) return false;
        if ((scenario.screen == "goal-hud" || Scope == "hud") && !Field<bool>(Hud, "shown")) return false;
        if (session.Visible && !ButtonRun && session.ActiveTab == NotebookTab.Recipes && (scenario.experiment == null ?
            scenario.screen != "recipes-catalog" : session.State.browser.page.item != null))
        {
            var page = session.State.browser.page;
            if (KeeperRecipes.Family(Field<string>(recipes, "currentOutputId")) != KeeperRecipes.Family(page.item) ||
                context.Presentation.Icons.ItemSprite(page.item) == null) return false;
            if (page.section == KeeperRecipes.Page.Section.Sale)
            {
                var quote = context.Snapshot.sales;
                if (quote == null || !quote.complete || !quote.IsCurrent(page.item, 1, DateTime.UtcNow) ||
                    Field<object>(Field<object>(recipes, "sales"), "quote") != quote) return false;
            }
        }
        var pending = Field<ICollection>(context.Presentation.Icons, "pendingTextures");
        return pending.Count == 0 && Bounds.width > 0;
    }
}
