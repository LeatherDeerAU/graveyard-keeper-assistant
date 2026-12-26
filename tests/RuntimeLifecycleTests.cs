using System;
using System.Collections.Generic;
using System.IO;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Features.World;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Runtime;
using KeeperAssistantMod.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

public static class RuntimeLifecycleTests
{
    static int assertions;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException) { Assert(true, message); return; }
        throw new Exception("Expected rejection: " + message);
    }
    public static int Main()
    {
        var logs = new List<string>();
        string root = Path.Combine(Path.GetTempPath(), "KeeperRuntimeTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        CheckBackoff();
        var disabled = new AssistantRuntime(root, logs.Add, null);
        Assert(AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookKey) == null,
            "candidate initialization does not publish a notebook key");
        Assert(AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookOpen) == null,
            "candidate initialization does not publish visibility");
        Time.realtimeSinceStartup = 0;
        disabled.Tick();
        Assert((int)AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookKey) == (int)KeyCode.F8,
            "active runtime publishes the effective notebook key from its first tick");
        Assert((bool)AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookOpen),
            "active runtime publishes its initial notebook visibility");
        OverlayWindow.Last.session.Visible = false;
        disabled.Render();
        Assert(!(bool)AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookOpen),
            "closing the notebook publishes visibility without waiting for another tick");
        OverlayWindow.Last.session.Visible = true;
        disabled.ConfigureHotkeys((int)KeyCode.K, (int)KeyCode.F7);
        disabled.Tick();
        Assert((int)AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookKey) == (int)KeyCode.K,
            "rebinding publishes the updated notebook key");
        Assert(SnapshotExporter.published == 0 && disabled.TryStop(), "default runtime collects without publishing JSON");
        Assert(AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookKey) == null,
            "stopping removes the published notebook key");
        Assert(AppDomain.CurrentDomain.GetData(AgentCraftClient.NotebookOpen) == null,
            "stopping removes published notebook visibility");
        VerifyHotkeyConfiguration(root, logs.Add);
        var runtime = new AssistantRuntime(root, logs.Add, null, true);
        var title = StorageTitleEditor.Last;
        var highlight = StorageItemHighlight.Last;
        var pickup = StorageMarkerPickup.Last;
        var labels = WorldObjectInspector.Last;
        var overlay = OverlayWindow.Last;
        title.failTick = true;
        Time.realtimeSinceStartup = 0;
        runtime.Tick();
        Assert(title.clears == 1 && highlight.ticks == 1 && pickup.ticks == 1 && labels.ticks == 1, "a broken title does not prevent other components from ticking");
        Assert(SnapshotExporter.published == 1, "component failure does not starve collection/export");
        Time.realtimeSinceStartup = 1;
        runtime.Tick();
        Assert(title.ticks == 1 && SnapshotExporter.published == 2, "backoff skips the broken adapter while snapshots continue");
        labels.failRender = true;
        runtime.Render();
        Assert(labels.clears == 1 && overlay.renders == 1, "world rendering failure clears its visuals and still renders the notebook");
        runtime.Render();
        Assert(labels.renders == 1 && overlay.renders == 2, "failed rendering stays disabled until a successful Tick");
        title.failTick = false;
        Time.realtimeSinceStartup = 2;
        runtime.Tick();
        Assert(title.ticks == 2 && labels.ticks == 2 && SnapshotExporter.published == 3, "title retries after two seconds independently of world labels");
        labels.failRender = false;
        Time.realtimeSinceStartup = 3;
        runtime.Tick();
        runtime.Render();
        Assert(labels.renders == 2, "world captions resume after recovery");

        pickup.OnError(new InvalidOperationException("native callback"));
        int pickupTicks = pickup.ticks;
        Time.realtimeSinceStartup = 4;
        runtime.Tick();
        Assert(!pickup.active && pickup.ticks == pickupTicks && SnapshotExporter.published == 5, "native patch failure uses the same backoff without blocking snapshots");
        Time.realtimeSinceStartup = 5;
        runtime.Tick();
        Assert(pickup.active, "native hook is reinstalled after its backoff");

        overlay.pending = () => overlay.session.State.settings.scalePercent = 150;
        title.draft = "typed before reload";
        SnapshotExporter.drained = false;
        string state = runtime.CaptureState();
        var captured = JsonConvert.DeserializeObject<KeeperPlanState.Session>(state);
        Assert(captured.settings.scalePercent == 150 && captured.expandedStock == "typed before reload", "accepted deferred commands and typed input enter the handoff");
        Assert(!title.active && !pickup.active && overlay.suspended, "capture immediately releases native mutation callbacks");
        int published = SnapshotExporter.published, rendered = overlay.renders;
        int titles = title.ticks, highlights = highlight.ticks, pickups = pickup.ticks;
        for (int frame = 0; frame < 4; frame++)
        {
            title.TryRename("during reload");
            pickup.TryPickup();
            runtime.Tick(); runtime.Render();
            Assert(!runtime.TryStop(), "artificially delayed export holds shutdown");
        }
        Assert(SnapshotExporter.published == published && overlay.renders == rendered && title.ticks == titles
            && highlight.ticks == highlights && pickup.ticks == pickups, "stopping runtime does not update, render or publish");
        Assert(overlay.session.State.expandedStock == "typed before reload", "native rename/pickup attempts while stopping cannot alter the captured state");
        runtime.Resume();
        Time.realtimeSinceStartup = 10;
        runtime.Tick(); runtime.Render();
        Assert(title.active && pickup.active && !overlay.suspended && overlay.renders == rendered + 1, "resume restores UI and native callbacks on the next tick");
        title.TryRename("after timeout");
        Assert(overlay.session.State.expandedStock == "after timeout", "renaming is available again after resume");
        SnapshotExporter.drained = true;
        Assert(runtime.TryStop() && !title.active && !pickup.active && overlay.disposed, "drained export permits disposal of all UI");
        Assert(logs.Exists(s => s.Contains("Storage title")) && logs.Exists(s => s.Contains("World labels")), "component failures identify their owner in diagnostics");

        runtime = new AssistantRuntime(Path.Combine(root, "cleanup"), logs.Add, null, true);
        overlay = OverlayWindow.Last; highlight = StorageItemHighlight.Last;
        Time.realtimeSinceStartup = 20; runtime.Tick();
        highlight.failClear = true;
        Reject(() => runtime.CaptureState(), "handoff refuses incomplete native cleanup");
        Assert(!StorageMarkerPickup.Last.active && WorldObjectInspector.Last.clears > 0,
            "remaining adapters are cleaned even if an earlier cleanup fails");
        Reject(() => runtime.TryStop(), "failed cleanup cannot be bypassed by calling TryStop again");
        Assert(!overlay.disposed, "failed component cleanup prevents final window disposal");
        runtime.Resume();
        int beforeTicks = highlight.ticks;
        int beforePublish = SnapshotExporter.published;
        Time.realtimeSinceStartup = 22; runtime.Tick(); runtime.Render();
        Assert(highlight.ticks == beforeTicks && SnapshotExporter.published == beforePublish + 1 && overlay.renders == 1,
            "retry cleans before reactivation while other features and snapshots continue");
        highlight.failClear = false;
        Time.realtimeSinceStartup = 26; runtime.Tick();
        Assert(highlight.ticks == beforeTicks + 1, "component recovers only after cleanup succeeds");
        runtime.CaptureState();
        highlight.failClear = true;
        Reject(() => runtime.TryStop(), "stop rechecks cleanup after a previously successful capture");
        runtime.Resume();
        highlight.failClear = false;
        Time.realtimeSinceStartup = 28; runtime.Tick();
        Assert(runtime.TryStop(), "a later clean shutdown remains possible");

        foreach (bool windowFailure in new[] { true, false })
        {
            runtime = new AssistantRuntime(Path.Combine(root, windowFailure ? "window" : "icons"), logs.Add, null);
            overlay = OverlayWindow.Last;
            Time.realtimeSinceStartup += 1; runtime.Tick(); runtime.CaptureState();
            if (windowFailure) overlay.failDispose = true;
            else ItemIcons.Last.failClear = true;
            Reject(() => runtime.TryStop(), "partial final cleanup is reported; window=" + windowFailure);
            Assert(overlay.disposed, "test failure happens after window disposal has begun");
            runtime.Resume();
            Time.realtimeSinceStartup += 1; runtime.Tick(); runtime.Render();
            Assert(!overlay.disposed && overlay.renders == 1 && StorageMarkerPickup.Last.active,
                "Resume restores UI and native adapters after partial final disposal");
            Assert(runtime.TryStop(), "recovered runtime can shut down successfully");
        }
        CheckProductionHandoff(root, logs);
        CheckSaleTiming(root, logs);
        CheckAgentSnapshotRefresh(root, logs);
        runtime = new AssistantRuntime(root, logs.Add, null, true);
        Time.realtimeSinceStartup += 1;
        runtime.Tick();
        overlay = OverlayWindow.Last;
        overlay.pending = () => overlay.session.State.settings.scalePercent = 175;
        overlay.failDispose = true;
        SnapshotExporter.drained = false;
        int iconClears = ItemIcons.Last.clears;
        int finishes = SnapshotExporter.finishes;
        runtime.Shutdown();
        int publications = SnapshotExporter.published;
        runtime.Tick();
        runtime.Render();
        Assert(!StorageMarkerPickup.Last.active && !StorageTitleEditor.Last.active && overlay.disposed && ItemIcons.Last.clears == iconClears + 1,
            "terminal shutdown clears native callbacks and icons even when window cleanup throws");
        Assert(overlay.session.State.settings.scalePercent == 175 && SnapshotExporter.finishes == finishes + 1 &&
            SnapshotExporter.published == publications && logs.Exists(s => s.Contains("Export: shutdown timed out")),
            "accepted UI input is applied before terminal shutdown, and a delayed worker cannot restart polling");
        Console.WriteLine(assertions + " runtime lifecycle assertions passed");
        return 0;
    }

    static void VerifyHotkeyConfiguration(string root, Action<string> log)
    {
        using (var assistant = new KeeperAssistant())
        {
            assistant.Initialize(root, log, null);
            Assert(NativeItemShortcut.Last.Key == KeyCode.F6, "older host gets inspect default");
            Assert(OverlayWindow.Last.ToggleNotebookKey == KeyCode.F8 &&
                WorldObjectInspector.Last.ToggleWorldLabelsKey == KeyCode.F7, "an older host gets default runtime keys");
        }
        using (var assistant = new KeeperAssistant())
        {
            assistant.ConfigureInspectKey((int)KeyCode.None);
            assistant.ConfigureHotkeys((int)KeyCode.K, (int)KeyCode.None);
            assistant.Initialize(root, log, null);
            Assert(NativeItemShortcut.Last.Key == KeyCode.None, "inspect can be disabled independently");
            var notebook = OverlayWindow.Last;
            var world = WorldObjectInspector.Last;
            Assert(notebook.ToggleNotebookKey == KeyCode.K && world.ToggleWorldLabelsKey == KeyCode.None,
                "key configuration survives initialization and respects disabled shortcuts");
            assistant.ConfigureHotkeys(int.MaxValue, (int)KeyCode.L);
            Assert(ReferenceEquals(notebook, OverlayWindow.Last) && ReferenceEquals(world, WorldObjectInspector.Last)
                && notebook.ToggleNotebookKey == KeyCode.F8 && world.ToggleWorldLabelsKey == KeyCode.L,
                "live updates reuse existing UI and reset invalid keys to their own defaults");
            foreach (int reserved in new[] { 0, 1, 4, 5 })
            {
                assistant.ConfigureNavigationButton(reserved);
                Assert(notebook.NavigationButton == -1, "reserved controller buttons cannot consume navigation actions");
            }
            Assert(!KeeperHotkeys.AllowsToggle(KeyCode.K, false, true) &&
                KeeperHotkeys.AllowsToggle(KeyCode.F6, false, true) && !KeeperHotkeys.AllowsToggle(KeyCode.F6, true, false),
                "typing protects letter shortcuts and native focus suppresses inspection");
            assistant.ConfigureNavigationButton(11);
            Assert(notebook.NavigationButton == 11, "controller activation can be rebound");
            assistant.ConfigureNavigationButton(26);
            Assert(notebook.NavigationButton == -1, "invalid controller button disables the shortcut");
            assistant.ConfigureHotkeys((int)KeyCode.None, -1);
            Assert(notebook.ToggleNotebookKey == KeyCode.None && world.ToggleWorldLabelsKey == KeyCode.F7,
                "None remains disabled while an invalid world-label shortcut falls back to F7");
        }
    }

    static void CheckBackoff()
    {
        var logs = new List<string>();
        string problem = "first";
        int calls = 0;
        var component = new RuntimeComponent("adapter", delegate {
            calls++;
            if (problem != null) throw new Exception(problem);
        }, null, delegate { }, logs.Add);
        Time.realtimeSinceStartup = 0;
        component.Tick();
        foreach (float time in new float[] { 2, 6, 14, 30, 62, 122, 182 })
        {
            int before = calls;
            Time.realtimeSinceStartup = time - 0.1f;
            component.Tick();
            Assert(calls == before, "retry waits until " + time);
            Time.realtimeSinceStartup = time;
            if (time == 62) problem = "second";
            if (time == 182) problem = null;
            component.Tick();
            Assert(calls == before + 1, "retry runs at " + time);
        }
        Assert(logs.Count == 2, "each distinct consecutive failure logged once");
        problem = "second";
        component.Tick();
        Time.realtimeSinceStartup += 2;
        component.Tick();
        Assert(calls == 10 && logs.Count == 3, "successful tick resets delay and failure diagnostics");
    }

    static void CheckSaleTiming(string root, List<string> logs)
    {
        MainGame.me = new MainGame { save = new MainGame.Save(), save_slot = new MainGame.SaveSlot { filename_no_extension = "1" } };
        MainGame.game_started = true;
        GameSnapshotReader.saleStock = 425;
        var runtime = new AssistantRuntime(Path.Combine(root, "sales"), logs.Add, null);
        Time.realtimeSinceStartup = 40;
        runtime.Tick();
        var session = OverlayWindow.Last.session;
        session.ActiveTab = 2;
        session.State.browser.Open("wheat_crop", false);
        const int fps = 60;
        int frames;
        for (frames = 1; frames <= fps; frames++)
        {
            Time.realtimeSinceStartup = 40 + frames / (float)fps;
            runtime.Tick();
            if (GameSnapshotReader.saleReads > 0) break;
        }
        Console.WriteLine("Sale quote published on update {0} at 60 Hz, {1:F1} ms from the preceding update",
            frames, frames * 1000.0 / fps);
        Assert(frames == 1 && GameSnapshotReader.lastSale.item == "wheat_crop" && GameSnapshotReader.lastSale.quantity == 1,
            "a populated item page gets its one-item quote on the first update");
        var wheat = session.State.browser.page;
        for (int frame = 2; frame <= 15; frame++)
        {
            wheat.saleQuantity = frame;
            Time.realtimeSinceStartup = 40 + frame / (float)fps;
            runtime.Tick();
        }
        Assert(GameSnapshotReader.saleReads == 2 && GameSnapshotReader.lastSale.quantity > 1,
            "continuous quantity input gets interim quotes while rate limiting calculation");
        Time.realtimeSinceStartup = 40.4f;
        runtime.Tick();
        Assert(GameSnapshotReader.lastSale.quantity == 15, "the last slider value is quoted after the cooldown");
        wheat.saleQuantity = 425;
        Time.realtimeSinceStartup = 40.8f;
        runtime.Tick();
        Assert(GameSnapshotReader.lastSale.quantity == 425, "a settled calculation does not delay the next quantity change");
        GameSnapshotReader.saleStock = 100;
        Time.realtimeSinceStartup = 41;
        runtime.Tick();
        Assert(GameSnapshotReader.lastSale.quantity == 100, "polling replaces a quote with the updated stock limit");
        session.State.browser.Open("beer:1", false);
        Time.realtimeSinceStartup = 41.01f;
        runtime.Tick();
        var beer = session.State.browser.page;
        beer.saleItem = "beer:2";
        Time.realtimeSinceStartup = 41.02f;
        runtime.Tick();
        Assert(GameSnapshotReader.lastSale.item == "beer:2" && GameSnapshotReader.lastSale.quantity == 1,
            "a new exact quality bypasses the quantity cooldown");
        int reads = GameSnapshotReader.saleReads;
        Time.realtimeSinceStartup = 41.5f;
        runtime.Tick();
        Assert(GameSnapshotReader.saleReads == reads, "an unchanged request waits until the next poll");
        Time.realtimeSinceStartup = 42;
        runtime.Tick();
        Assert(GameSnapshotReader.saleReads == reads + 1, "a matching quote refreshes against current trader data each poll");
        Assert(runtime.TryStop(), "sales timing fixture shuts down");
    }

    static void CheckAgentSnapshotRefresh(string root, List<string> logs)
    {
        MainGame.me = new MainGame { save = new MainGame.Save(), save_slot = new MainGame.SaveSlot { filename_no_extension = "1" } };
        MainGame.game_started = true;
        var state = new AgentCraftStatus { status = "running", id = "first", recipe = "roast", item = "roast", planned = 2 };
        Func<object, string, string> endpoint = (save, json) =>
        {
            if ((string)JObject.Parse(json)["op"] == "cancel")
            {
                state.status = "cancelled";
                state.canResume = false;
                GameSnapshotReader.agentStock++;
            }
            return JsonConvert.SerializeObject(state);
        };
        AppDomain.CurrentDomain.SetData(AgentCraftClient.EndpointKey, endpoint);
        var runtime = new AssistantRuntime(Path.Combine(root, "agent-stock"), logs.Add, null);
        var context = OverlayWindow.Last.context;
        var recipe = new RecipeDefinition { id = "roast" };
        recipe.output.Add(new ItemAmount { id = "roast", count = 2 });
        context.Catalog.Recipes.Add(recipe);
        try
        {
            Time.realtimeSinceStartup = 70;
            runtime.Tick();
            var before = context.Snapshot;
            state.status = "done";
            state.produced = GameSnapshotReader.agentStock = 2;
            Time.realtimeSinceStartup = 70.1f;
            runtime.Tick();
            Assert(ReferenceEquals(before, context.Snapshot), "completion is sampled by the rate-limited Agent poll");
            Time.realtimeSinceStartup = 70.5f;
            runtime.Tick();
            var done = context.Snapshot;
            Assert(!ReferenceEquals(before, done) && done.inventoryIndex.InBackpack("roast") == 2,
                "observing completion publishes actual backpack stock before the normal one-second interval");
            state.detail = "same completed order, updated details";
            Time.realtimeSinceStartup = 70.95f;
            runtime.Tick();
            Assert(ReferenceEquals(done, context.Snapshot), "repeated terminal status does not refresh the world again");

            state.id = "second";
            state.status = "stopped";
            state.canResume = true;
            Time.realtimeSinceStartup = 71.4f;
            runtime.Tick();
            Assert(context.AgentCraft.Command("cancel", context.AgentCraft.Status), "cancel can return its result synchronously");
            Time.realtimeSinceStartup = 71.41f;
            runtime.Tick();
            var cancelled = context.Snapshot;
            Assert(!ReferenceEquals(done, cancelled) && cancelled.inventoryIndex.InBackpack("roast") == 3,
                "synchronous cancellation requests one immediate snapshot through the collector");
            Time.realtimeSinceStartup = 71.85f;
            runtime.Tick();
            Assert(ReferenceEquals(cancelled, context.Snapshot), "polling the same cancellation does not collect twice");
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(AgentCraftClient.EndpointKey, null);
            GameSnapshotReader.agentStock = 0;
            runtime.TryStop();
        }
    }

    static void CheckProductionHandoff(string root, List<string> logs)
    {
        root = Path.Combine(root, "craft");
        var recipe = new RecipeDefinition { id = "boards" };
        recipe.output.Add(new ItemAmount { id = "board", count = 4 });
        var first = new MainGame.Save { dungeon_seed = 42 };
        var second = new MainGame.Save { dungeon_seed = 42 };
        string folder = PlatformSpecific.GetSaveFolder();
        var other = new AssistantSession(root, null);
        other.BindWorld(true, folder, "2", second.dungeon_seed);
        other.PinRecipe(recipe, "board", 20, null, true);
        string secondId = other.ActiveGoal.id;
        int resets = 0, scans = 0;
        Func<string, int[], Exception, string> signal = (code, data, error) =>
        {
            if (code == "world") resets++;
            if (code == "scan" && data.Length == 19) scans++;
            return "idle";
        };
        MainGame.me = new MainGame { save = first, save_slot = new MainGame.SaveSlot { filename_no_extension = "1" } };
        MainGame.game_started = true;
        var runtime = new AssistantRuntime(root, logs.Add, null);
        runtime.ConfigureDiagnostics(signal, rows => "saved");
        runtime.Tick();
        Assert(scans == 1 && resets == 0, "records the first completed scan");
        var session = OverlayWindow.Last.session;
        session.PinRecipe(recipe, "board", 20, null, true);
        string firstId = session.ActiveGoal.id;
        var output = new Dictionary<string, long> { { "board", 4 } };
        var observer = CraftOutputObserver.Last;
        observer.Produce(first, output);
        Assert(session.ActiveGoal.id == firstId && session.ActiveGoal.craftedCount == 4,
            "native output credits the bound world");

        MainGame.me.save = second;
        MainGame.me.save_slot.filename_no_extension = "2";
        observer.Produce(first, output);
        Assert(session.ActiveGoal.id == firstId && session.ActiveGoal.craftedCount == 4,
            "a completion from an old world uses neither the old nor the incoming goal");
        observer.Produce(second, output);
        Assert(session.ActiveGoal.id == secondId && session.ActiveGoal.craftedCount == 4,
            "a completion before the next poll binds the incoming world");

        Assert(resets == 1, "callback crossing worlds clears the previous diagnostics");
        string handoff = runtime.CaptureState();
        observer.Produce(second, output);
        Assert(!observer.active && session.ActiveGoal.craftedCount == 4 && runtime.TryStop(),
            "handoff releases the native completion callback before replacement");
        runtime = new AssistantRuntime(root, logs.Add, handoff);
        runtime.ConfigureDiagnostics(signal, rows => "saved");
        runtime.Tick();
        Assert(resets == 1 && scans == 2, "same-save handoff preserves history");
        session = OverlayWindow.Last.session;
        observer.Produce(second, output);
        CraftOutputObserver.Last.Produce(second, output);
        Assert(session.ActiveGoal.id == secondId && session.ActiveGoal.craftedCount == 8,
            "after replacement exactly one observer credits the next completion");
        Assert(session.CraftCounts["saw"] == 2, "one batch per callback after world change and handoff");
        StorageTitleEditor.Last.OnOpened(new TestStorage { unique_id = 7 });
        Assert(session.HasOpenedStorage("7"), "discoveries are bound to the current world");
        MainGame.me.save = first;
        MainGame.me.save_slot.filename_no_extension = "1";
        StorageTitleEditor.Last.OnOpened(new TestStorage { unique_id = 9 });
        Assert(session.ActiveGoal.id == firstId && !session.HasOpenedStorage("7") && session.HasOpenedStorage("9"),
            "opening between polls binds the new save without sharing discoveries");
        Assert(resets == 2, "storage callback resets context before poll");
        MainGame.game_started = false;
        runtime.Tick();
        Assert(resets == 3, "menu transition resets history without waiting for the next poll");
        Assert(runtime.TryStop(), "replacement detaches its production observer");
    }
}

// Only Unity/game/UI/export boundaries are replaced. AssistantRuntime, session,
// world identity, handoff DTOs and persistence use their production sources.
namespace UnityEngine
{
    public enum KeyCode { None, BackQuote, K, L, Alpha0 = 48, Alpha9 = 57, Keypad0 = 256, Keypad9 = 265, F1 = 282, F6 = 287, F7 = 288, F8, F15 = 296, JoystickButton0 = 330, Joystick1Button10 = 360, Joystick1Button11, Joystick8Button19 = 509 }
    public static class Time { public static float realtimeSinceStartup; }
    public static class Screen { public static int width = 1920, height = 1080; }
}
public static class GJL
{
    public static string L(string key) { return key; }
}
public class MainGame
{
    public static bool game_started, game_starting;
    public static MainGame me;
    public SaveSlot save_slot;
    public Save save;
    public object player;
    public class SaveSlot { public string filename_no_extension; }
    public class Save { public int dungeon_seed; }
}
public static class PlatformSpecific { public static string GetSaveFolder() { return "unused"; } }
namespace KeeperAssistantMod.Game
{
    public class CraftOutputObserver
    {
        public static CraftOutputObserver Last;
        public Action<Exception> OnError;
        public bool active;
        readonly Action<object, IReadOnlyDictionary<string, long>, string> onOutput;
        public CraftOutputObserver(Action<object, IReadOnlyDictionary<string, long>, string> onOutput)
        {
            this.onOutput = onOutput;
            Last = this;
        }
        public void Tick() { active = true; }
        public void Dispose() { active = false; }
        public void Produce(object world, IReadOnlyDictionary<string, long> items) { if (active) onOutput(world, items, "saw"); }
    }
    public class RecipeCatalogReader
    {
        public readonly KeeperAssistantMod.Features.Recipes.RecipeIndex Index = new KeeperAssistantMod.Features.Recipes.RecipeIndex();
        public readonly List<RecipeDefinition> Recipes = new List<RecipeDefinition>();
        public readonly List<BlueprintDefinition> Blueprints = new List<BlueprintDefinition>();
        public int Generation;
        public bool Ready;
        public RecipeCatalogReader(Action<string> log) { }
        public bool Refresh(GameSnapshot snapshot) { return false; }
    }
    public class ItemLabels
    {
        public static string DialogueText(string key) { return GJL.L(key); }
        public static string Language = "en";
        public ItemLabels(object index) { }
        public string Name(string id) { return id; }
        public static string StationName(string id) { return id; }
        public static void PrepareWorld() { }
    }
    public class ItemIcons
    {
        public static ItemIcons Last;
        public bool failClear;
        public int clears;
        public ItemIcons(object index, Action<string> log) { Last = this; }
        public void Clear() { clears++; if (failClear) { failClear = false; throw new InvalidOperationException("icons cleanup"); } }
        public void PreparePending() { }
    }
    public class TestStorage { public long unique_id; }
    public class WorldInventoryReader
    {
        public int[] Counts = new int[9];
        public static string VillagePlace(TestStorage obj) { return "test"; }
        public void Read(GameSnapshot s, List<RecipeDefinition> r, int generation, AssistantSession session) { }
    }
    public class GameSnapshotReader
    {
        public static int saleReads, saleStock, agentStock;
        public static ItemSaleSnapshot lastSale;
        public void ReadSales(GameSnapshot snapshot, KeeperRecipes.Page page)
        {
            saleReads++;
            snapshot.sales = lastSale = new ItemSaleSnapshot
            {
                item = ItemSales.Item(page), quantity = ItemSales.Quantity(page, snapshot.inventoryIndex)
            };
        }
        public GameSnapshot Read() { return new GameSnapshot { gameStarted = MainGame.game_started }; }
        public void ReadInventory(GameSnapshot snapshot)
        {
            if (saleStock > 0)
                snapshot.stores.Add(new Store { items = { new ItemAmount { id = "wheat_crop", count = saleStock } } });
            if (agentStock > 0)
                snapshot.inventory.Add(new ItemAmount { id = "roast", count = agentStock });
        }
    }
    public class StorageTitleEditor
    {
        public static StorageTitleEditor Last;
        public Action<TestStorage> OnOpened;
        readonly AssistantSession session;
        public bool failTick, active;
        public int ticks, clears;
        public string draft;
        public Action<Exception> OnError;
        public StorageTitleEditor(AssistantSession session, Action<string> log) { this.session = session; Last = this; }
        public void Tick() { ticks++; active = true; if (failTick) throw new Exception("title"); }
        public void PrepareHandoff() { if (draft != null) session.State.expandedStock = draft; Dispose(); }
        public void TryRename(string name) { if (active) session.State.expandedStock = name; }
        public void Dispose() { active = false; clears++; }
    }
    public class NativeItemShortcut
    {
        public static NativeItemShortcut Last;
        public KeyCode Key;
        public NativeItemShortcut(KeeperAssistantMod.UI.OverlayContext context, StorageTitleEditor editor, KeeperAssistantMod.UI.OverlayWindow window) { Last = this; }
        public void Render() { }
        public void Tick() { }
        public void Clear() { }
    }
    public class StorageItemHighlight
    {
        public static StorageItemHighlight Last;
        public int ticks;
        public bool failClear;
        public StorageItemHighlight(AssistantSession session) { Last = this; }
        public void Tick() { ticks++; }
        public void Dispose() { if (failClear) throw new InvalidOperationException("highlight cleanup"); }
    }
    public class StorageMarkerPickup
    {
        public static StorageMarkerPickup Last;
        readonly AssistantSession session;
        public int ticks;
        public bool active;
        public Action<Exception> OnError;
        public StorageMarkerPickup(AssistantSession session) { this.session = session; Last = this; }
        public void Tick() { ticks++; active = true; }
        public void TryPickup() { if (active) session.State.expandedStock = "pickup callback"; }
        public void Dispose() { active = false; }
    }
}
namespace KeeperAssistantMod.Features.World
{
    public class WorldObjectInspector
    {
        public static WorldObjectInspector Last;
        public bool failRender;
        public int ticks, renders, clears;
        public KeyCode ToggleWorldLabelsKey;
        public WorldObjectInspector(AssistantSession s, RecipeCatalogReader c, OverlayWindow w, object p, Action<string> log) { Last = this; }
        public float? StorageScreenCenter(Store store) { return null; }
        public void Tick() { ticks++; }
        public void Render(SnapshotInventory inventory) { renders++; if (failRender) throw new Exception("render"); }
        public void Dispose() { clears++; }
    }
}
namespace KeeperAssistantMod.UI
{
    public class OverlayContext
    {
        public readonly AssistantSession Session;
        public readonly OverlayPresentation Presentation = new OverlayPresentation();
        public GameSnapshot Snapshot;
        public string Error;
        internal AgentCraftClient AgentCraft;
        public readonly RecipeCatalogReader Catalog;
        public OverlayContext(AssistantSession s, RecipeCatalogReader c, object l, object i, object q) { Session = s; Catalog = c; }
    }
    public class OverlayPresentation
    {
        public Func<Store, float?> StorageScreenCenter;
    }
    public class OverlayWindow
    {
        public static OverlayWindow Last;
        public Func<string, int[], Exception, string> Diagnostic;
        public Func<int[][], string> SaveReport;
        public void ResetReport() { }
        public readonly AssistantSession session;
        public readonly OverlayContext context;
        public bool suspended, disposed, failDispose;
        public int renders;
        public int NavigationButton;
        public KeyCode ToggleNotebookKey;
        public Action pending;
        public OverlayWindow(OverlayContext context) { Last = this; this.context = context; session = context.Session; }
        public void RestoreReview(string handoff) { }
        public string CaptureReview(string handoff) { return handoff; }
        public void CapturePosition() { }
        public void Suspend() { suspended = true; if (pending != null) { var change = pending; pending = null; change(); } }
        public void Resume() { disposed = suspended = false; }
        public void Activate() { if (disposed) throw new InvalidOperationException("disposed input"); }
        public void ResetWorldMarker() { }
        public void Render() { if (disposed) throw new InvalidOperationException("disposed theme"); renders++; }
        public void Dispose()
        {
            disposed = true;
            if (failDispose) { failDispose = false; throw new InvalidOperationException("window cleanup"); }
        }
    }
}
namespace KeeperAssistantMod.Runtime
{
    public class SnapshotExporter
    {
        public static int published, finishes;
        public static bool drained = true;
        public SnapshotExporter(string root, Action<string> log) { }
        public bool Drained { get { return drained; } }
        public bool Finish(int timeoutMilliseconds) { finishes++; return drained; }
        public void Publish(GameSnapshot s, List<RecipeDefinition> r, List<BlueprintDefinition> b, bool ready, int generation, int availability) { published++; }
    }
}
