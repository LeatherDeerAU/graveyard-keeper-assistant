using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using UnityEngine;

// Compiled into the QA driver only. Never change the game inventory or rename a live chest.
public sealed partial class NotebookCapture
{
    CaptureCase current;
    GameSnapshot original;
    float originalPoll;
    int originalOpacity;
    KeeperPlanState.StorageMetaStore originalNames;
    readonly List<object> checks = new List<object>();
    readonly List<string> applied = new List<string>();
    object Hud { get { return Field<object>(Field<object>(overlay, "goalsPanel"), "hud"); } }
    object Now { get { return Field<object>(overlay, "nowPanel"); } }
    NpcNavigation Navigation { get { return Field<NpcNavigation>(overlay, "npcNavigation"); } }

    public string Scope
    {
        get
        {
            if (current.compare != null) return current.compare;
            if (current.screen == "goal-hud") return "hud";
            return context.Session.Visible ? "window" : "screen";
        }
    }

    bool ButtonRun { get { return current.screen == "calendar" && current.steps != null && current.steps.Length > 0; } }

    void BeginCase(CaptureCase scenario)
    {
        current = scenario;
        var start = overlay.GetType().GetField("startCatalog", Fields);
        if (start != null) start.SetValue(overlay, -1);
        applied.Clear();
        checks.Clear();
        originalOpacity = context.Session.State.settings.goalHud.opacity;
        var nav = Navigation;
        nav.Refresh();
        nav.Select(null);
        var preview = Now.GetType().GetField("previewNpc", Fields);
        if (preview != null) preview.SetValue(Now, null);
        var focus = Now.GetType().GetField("focusCalendarVisitor", Fields);
        if (focus != null) focus.SetValue(Now, false);
        var fixture = scenario.fixture;
        if (fixture == null) return;
        if (fixture.openedStorages != null) ApplyOpened(fixture.openedStorages);
        if (fixture.inventory != null) ApplyInventory(scenario, fixture.inventory);
        if (fixture.storageNames != null) ApplyNames(fixture.storageNames);
        if (fixture.markedNpc != null) Mark(fixture.markedNpc);
    }

    void ConfigureHud(CaptureCase scenario)
    {
        var session = context.Session;
        var h = session.State.settings.goalHud;
        if (scenario.opaqueHud) h.opacity = 100;
        var fixture = scenario.fixture;
        if (fixture == null) return;
        if (fixture.hudVisible.HasValue) h.visible = fixture.hudVisible.Value;
        if (!fixture.hideGoal) return;
        if (session.ActiveGoal == null) throw new InvalidOperationException("hideGoal requires an active goal");
        session.ActiveGoal.hiddenFromHud = true;
    }

    public void Restore()
    {
        RestoreExperiment();
        context.Session.State.settings.goalHud.opacity = originalOpacity;
        if (originalNames != null)
        {
            context.Session.Document.storageMeta = originalNames;
            originalNames = null;
        }
        if (original != null)
        {
            context.Snapshot = original;
            original = null;
            Set(runtime, "nextPoll", originalPoll);
        }
    }

    string ResolveItem(CaptureCase c, InventoryCount change)
    {
        if (change.item != null) return ItemId(change.item);
        var item = ItemId(c.item ?? "ink:ink_jar");
        var chosen = KeeperRecipes.Selected(context.Catalog.Index.Options(item), new KeeperRecipes.Page { item = item });
        if (chosen == null) throw new ArgumentException("Missing fixture recipe " + item);
        if (change.output) return KeeperRecipes.Output(chosen, item).id;
        int i = change.ingredientIndex.Value;
        if (i < 0 || i >= chosen.needs.Count) throw new ArgumentException("Invalid ingredientIndex for " + item);
        return chosen.needs[i].id;
    }

    void FreezeSnapshot()
    {
        if (original != null) return;
        original = context.Snapshot;
        originalPoll = Field<float>(runtime, "nextPoll");
        // Prevent the periodic reader from replacing the detached snapshot mid-frame.
        Set(runtime, "nextPoll", float.MaxValue);
    }

    void ApplyInventory(CaptureCase c, InventoryCount[] changes)
    {
        FreezeSnapshot();
        var copy = (GameSnapshot)typeof(object).GetMethod("MemberwiseClone", Fields).Invoke(context.Snapshot, null);
        copy.inventory = context.Snapshot.inventory.ToList();
        var seen = new HashSet<string>();
        foreach (var change in changes)
        {
            string item = ResolveItem(c, change);
            if (string.IsNullOrEmpty(item) || !seen.Add(item)) throw new ArgumentException("Invalid or repeated fixture item " + item);
            copy.inventory.RemoveAll(x => x.id == item);
            if (change.count > 0) copy.inventory.Add(new ItemAmount { id = item, count = change.count });
            applied.Add(item + " × " + change.count);
        }
        copy.inventoryIndex = new SnapshotInventory(copy);
        context.Snapshot = copy;
    }

    KeeperPlanState.StorageMetaStore DetachedStorageMeta()
    {
        var doc = context.Session.Document;
        if (originalNames != null) return doc.storageMeta;
        originalNames = doc.storageMeta;
        return doc.storageMeta = new KeeperPlanState.StorageMetaStore {
            byUniqueId = new Dictionary<string, KeeperPlanState.StorageMeta>(originalNames.byUniqueId)
        };
    }

    void ApplyOpened(string[] ids)
    {
        // Older comparison DLLs already list these stores and have no discovery flag.
        var flag = typeof(KeeperPlanState.StorageMeta).GetField("opened", Fields);
        if (flag != null)
        {
            FreezeSnapshot();
            var copy = DetachedStorageMeta();
            foreach (var id in ids)
            {
                KeeperPlanState.StorageMeta old;
                var meta = new KeeperPlanState.StorageMeta();
                if (copy.byUniqueId.TryGetValue(id, out old) && old != null)
                {
                    meta.customName = old.customName;
                    meta.itemLabels = old.itemLabels;
                }
                flag.SetValue(meta, true);
                copy.byUniqueId[id] = meta;
            }
            var read = runtime.GetType().GetMethod("ReadCompletedSnapshot", Fields);
            context.Snapshot = (GameSnapshot)read.Invoke(runtime, null);
        }
        foreach (var id in ids)
        {
            if (!context.Snapshot.stores.Any(s => s.id == id))
                throw new ArgumentException("Missing fixture storage " + id);
            applied.Add("opened " + id);
        }
    }

    void ApplyNames(StorageName[] names)
    {
        var copy = DetachedStorageMeta();
        var snapshot = context.Snapshot;
        var seen = new HashSet<string>();
        foreach (var entry in names)
        {
            var target = entry.contains == null
                ? snapshot.stores.Where(s => !string.IsNullOrEmpty(s.id) && (entry.empty ? s.items.Count == 0 : s.id == entry.id))
                    .OrderBy(s => s.id, StringComparer.Ordinal).FirstOrDefault()
                : snapshot.inventoryIndex.Places(entry.contains)
                    .OrderByDescending(s => snapshot.inventoryIndex.InStore(s, entry.contains))
                    .ThenBy(s => s.id, StringComparer.Ordinal).FirstOrDefault();
            if (target == null || string.IsNullOrEmpty(target.id) || !seen.Add(target.id))
                throw new ArgumentException("Missing or repeated fixture storage for " + entry.name);
            KeeperPlanState.StorageMeta old;
            var meta = new KeeperPlanState.StorageMeta { customName = entry.name };
            if (copy.byUniqueId.TryGetValue(target.id, out old) && old != null) meta.itemLabels = old.itemLabels;
            copy.byUniqueId[target.id] = meta;
            applied.Add(target.id + " → " + entry.name);
        }
    }

    void Mark(string id)
    {
        Navigation.Track(id);
        if (!Navigation.Marked || !Navigation.IsSelected(id)) throw new ArgumentException("Unknown marker NPC " + id);
    }

    bool InResults(string id)
    {
        return !string.IsNullOrWhiteSpace(Field<string>(Now, "npcQuery")) && Field<string[]>(Now, "npcIds").Contains(id);
    }

    void Check(string name, object expected, object actual)
    {
        checks.Add(new { name, expected, actual, passed = object.Equals(expected, actual) });
    }

    public object[] Checks() { return checks.ToArray(); }

    string sourceId;

    void MarkSource(CaptureStep step)
    {
        var gathering = Field<RecipeGathering>(recipes, "gathering");
        var rows = gathering == null ? null : gathering.sourcesByNeed;
        int i = step.ingredientIndex, j = step.sourceIndex;
        bool found = rows != null && i < rows.Length && rows[i] != null && j < rows[i].Count;
        Check("source " + i + "/" + j, true, found);
        if (!found) return;
        sourceId = rows[i][j].store.id;
        // Buttons appear in ingredient order. Verify the resulting marker by its physical store ID.
        int skip = rows.Take(i).Where(row => row != null).Sum(row => row.Count) + j;
        ButtonProbe.Begin(KeeperAssistantMod.Localization.ModText.Get("ui.marker", current.language), Bounds, skip);
    }

    public void VerifyButton(string action, bool clicked)
    {
        Check(action + " activation", true, clicked);
        if (action == "markSource")
        {
            var marker = context.Session.Document.markedContainer;
            Check("marked container", sourceId, marker == null ? null : marker.id);
            return;
        }
        int target = action == "chooseRecipe" ? NotebookTab.Recipes :
            action == "openQuests" ? NotebookTab.Quests : NotebookTab.Now;
        Check(action + " tab", target, context.Session.ActiveTab);
    }

    // Steps run after the previous state has actually been painted. No OS input.
    public void Step(CaptureStep step)
    {
        var nav = Navigation;
        var expect = step.expect;
        if (expect != null)
        {
            if (expect.marked.HasValue) Check("marked", expect.marked.Value, nav.Marked);
            if (expect.markedNpc != null) Check("markedNpc", expect.markedNpc, nav.Marked ? nav.TargetId : null);
            if (expect.query != null) Check("query", expect.query, Field<string>(Now, "npcQuery"));
            if (expect.resultNpc != null) Check("resultNpc " + expect.resultNpc, true, InResults(expect.resultNpc));
            return;
        }
        switch (step.action)
        {
            case "markSource": MarkSource(step); break;
            case "chooseRecipe":
            case "openQuests":
            case "backToNow":
                string key = step.action == "chooseRecipe" ? "goals.pickRecipe" :
                    step.action == "openQuests" ? "goals.pickQuest" : "window.now";
                var label = KeeperAssistantMod.Localization.ModText.Get(key, current.language);
                ButtonProbe.Begin(key == "window.now" ? "‹  " + label : label + "  ›", Bounds);
                break;
            case "markNpc": Mark(step.npc); break;
            case "clearMark": nav.ClearMark(); break;
            case "searchNpc": Set(Now, "npcQuery", step.query); break;
            case "inspectNpc":
                bool found = InResults(step.npc);
                Check("inspectNpc " + step.npc, true, found);
                if (!found) break;
                string visitor = CalendarKnowledge.Visitor(context.Snapshot.weekday);
                if (visitor == "npc_ms_charm") visitor = "npc_actress";
                var inspect = Now.GetType().GetMethod("InspectNpc", Fields);
                if (inspect != null) inspect.Invoke(Now, new object[] { step.npc, visitor });
                else
                {
                    // Older NowPanel versions inline the selection in the row callback.
                    if (!nav.IsSelected(step.npc)) nav.Select(step.npc);
                    Set(Now, "npcQuery", "");
                    Set(Now, "focusCalendarVisitor", nav.IsSelected(visitor));
                }
                break;
            default: throw new ArgumentException("Unknown QA action " + step.action);
        }
    }

    public object ViewState()
    {
        var session = context.Session;
        var ui = session.State;
        bool recipe = session.ActiveTab == NotebookTab.Recipes && ui.browser.page.item != null;
        var scroll = Scope == "hud" ? Field<Vector2>(Hud, "scroll") : Vector2.zero;
        return new {
            tab = session.ActiveTab, item = recipe ? ui.browser.page.item : null, quest = ui.expandedTask,
            scrollX = Mathf.RoundToInt(session.Visible ? session.CurrentList.x : scroll.x),
            scrollY = Mathf.RoundToInt(session.Visible ? session.CurrentList.y : scroll.y),
            scale = Scope == "hud" ? ui.settings.goalHud.scale : Mathf.RoundToInt(ui.settings.panelScale * 100),
            query = current.screen == "npc-search" ? Field<string>(Now, "npcQuery") : null,
            markedNpc = Navigation.Marked ? Navigation.TargetId : null,
            markerLabel = Navigation.Marked ? ItemLabels.NPCName(Navigation.TargetId) : null,
            fixture = applied.ToArray()
        };
    }
}
