using System;
using System.Collections.Generic;
using System.IO;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.World;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.UI;
using UnityEngine;

public static class WorldObjectInspectorTests
{
    static int assertions;
    public static readonly List<string> Trace = new List<string>();
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    public static int Main()
    {
        VerifyShortcutDisplay();
        string root = Path.Combine(Path.GetTempPath(), "KeeperInspectorTests-" + Guid.NewGuid().ToString("N"));
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "1", 42);
        session.RenameStorage("123", "Ore");
        session.State.worldLabels = true;
        var notebook = new OverlayWindow(); var presentation = new OverlayPresentation();
        var coordinator = new WorldObjectInspector(session, new RecipeCatalogReader(), notebook, presentation, message => { });
        var registry = WorldObjectRegistry.Last; var picker = WorldObjectHitTest.Last; var labels = WorldObjectLabelRenderer.Last;
        var storage = new WorldObjectHitTest.ProjectedObject
        {
            entry = new WorldObjectRegistry.Entry { id = "123", objectId = "chest", storage = true },
            rect = new Rect { x = 340, width = 64 }
        };
        var station = new WorldObjectHitTest.ProjectedObject { entry = new WorldObjectRegistry.Entry { id = "456" } };
        picker.Objects.Add(storage);
        picker.SpriteResult = storage;
        coordinator.Tick();
        Assert(session.State.worldLabels && registry.ticks == 1 && picker.refreshes == 1, "initial world binding preserves handoff F7 mode and activates discovery");
        Assert(presentation.HoveredWorldStorage == "123" && picker.Shown == storage, "body hover coordinates outline and marked-storage presentation");
        var source = new Store { id = "123", objId = "chest" };
        Assert(coordinator.StorageScreenCenter(source) == 372, "storage markers use the center of the projected body");
        Assert(coordinator.StorageScreenCenter(new Store { id = "123", objId = "rack" }) == null, "storage marker anchors respect the exact object type");
        storage.rect.width = 0;
        Assert(coordinator.StorageScreenCenter(source) == null, "offscreen or inactive sprites do not provide a storage marker anchor");
        storage.rect.width = 64;
        var marker = new KeeperPlanState.Marker { id = "123", objId = "chest" };
        session.Document.markedContainer = marker;
        session.ToggleRecipeStation(new KeeperAssistantMod.Core.StationLocation { id = "456", objId = "desk" });
        coordinator.Render();
        Assert(labels.Hovered == storage && labels.Overview && ReferenceEquals(labels.Marker, marker) && labels.CustomName("123") == "Ore",
            "renderer receives the current hover, F7 mode, marker and live custom-name lookup");
        picker.CaptionResult = storage; picker.SpriteResult = station;
        int spriteHits = picker.spriteHits;
        coordinator.Tick();
        Assert(picker.Shown == storage && picker.spriteHits == spriteHits, "painted-caption hover takes precedence over body picking");
        picker.CaptionResult = null;
        coordinator.Tick();
        Assert(picker.Shown == station && presentation.HoveredWorldStorage == null, "caption miss falls back to the body and clears stale storage hover");

        int clears = labels.clears;
        Input.Pressed = KeyCode.F7;
        UICamera.inputHasFocus = true;
        coordinator.Tick();
        Assert(session.State.worldLabels && labels.clears == clears, "typing in native input prevents F7 toggling");
        UICamera.inputHasFocus = false;
        GUIUtility.keyboardControl = 37;
        coordinator.Tick(); Input.Pressed = KeyCode.None;
        Assert(!session.State.worldLabels && labels.clears == clears + 1 && picker.Shown == station,
            "F7 ignores IMGUI focus and toggles only the overview, invalidating captions while body hover remains active");
        coordinator.Render();
        Assert(!labels.Overview && labels.Hovered == station && labels.RecipeStation.id == "456",
            "the selected station stays visible with F7 off");

        coordinator.ToggleWorldLabelsKey = KeyCode.L;
        Input.Pressed = KeyCode.L;
        coordinator.Tick();
        Assert(!session.State.worldLabels, "a letter shortcut leaves labels unchanged while typing in the notebook");
        GUIUtility.keyboardControl = 0;
        Input.Pressed = KeyCode.F7;
        coordinator.Tick();
        Assert(!session.State.worldLabels, "the old shortcut stops working after remap");
        Input.Pressed = KeyCode.L;
        coordinator.Tick();
        Assert(session.State.worldLabels, "the remapped letter toggles labels outside text input");
        coordinator.ToggleWorldLabelsKey = KeyCode.None;
        coordinator.Tick();
        Assert(session.State.worldLabels, "None disables the world-label shortcut");
        Input.Pressed = KeyCode.None;
        coordinator.ToggleWorldLabelsKey = KeyCode.F7;
        foreach (bool nativeUi in new[] { false, true })
        {
            notebook.Occludes = !nativeUi; UICamera.isOverUI = nativeUi;
            int hits = picker.captionHits + picker.spriteHits;
            presentation.HoveredWorldStorage = "stale";
            coordinator.Tick();
            Assert(picker.captionHits + picker.spriteHits == hits && picker.Shown == null && presentation.HoveredWorldStorage == null,
                "notebook/native UI prevents picking and outline/marker hover leakage; native=" + nativeUi);
        }
        notebook.Occludes = UICamera.isOverUI = false;
        presentation.Theme.scale = 2;
        Input.mousePosition = new Vector2(90, 100);
        coordinator.Tick();
        Assert(notebook.LastPointer.y == 700 && picker.LastMouse.y == 700 && picker.LastGap == 16,
            "screen-to-GUI conversion and caption bridge threshold use the current viewport/scale");

        session.State.worldLabels = true;
        registry.ScanNext = registry.NextZoneChange = true;
        Trace.Clear(); coordinator.Tick();
        Assert(Trace.IndexOf("labels.clear") < Trace.IndexOf("picker.dispose") && Trace.IndexOf("picker.dispose") < Trace.IndexOf("picker.refresh"),
            "zone transition clears captions and outline resources before projecting the new scene");
        Assert(session.State.worldLabels, "zone transitions preserve the user's F7 overview mode");
        MainGame.me.save = new object();
        int resets = registry.clears;
        coordinator.Tick();
        Assert(!session.State.worldLabels && registry.clears == resets + 1, "reloading the same slot with a new save object resets world-specific state");
        session.BindWorld(true, root, "2", 99); session.State.worldLabels = true;
        coordinator.Tick(); coordinator.Render();
        Assert(!session.State.worldLabels && labels.CustomName("123") == null, "switching worlds clears F7 and does not keep the old world's custom name");

        Action[] blockers =
        {
            () => MainGame.paused = true,
            () => MainGame.game_starting = true,
            () => MainGame.game_started = false,
            () => BaseGUI.all_guis_closed = false,
            () => GUIElements.me = null,
            () => MainGame.me.world_cam = null,
            () => MainGame.me = null,
            () => session.State.activeSaveKey = null,
            () => session.BindWorld(true, root, null, 99)
        };
        foreach (var block in blockers)
        {
            MainGame.paused = MainGame.game_starting = false; MainGame.game_started = BaseGUI.all_guis_closed = true;
            if (MainGame.me == null) MainGame.me = new MainGame();
            GUIElements.me = new GUIElements(); MainGame.me.world_cam = new Camera(); session.BindWorld(true, root, "2", 99);
            int ticks = registry.ticks, renders = labels.renders;
            block(); Input.Pressed = KeyCode.F7; presentation.HoveredWorldStorage = "stale";
            coordinator.Tick(); coordinator.Render(); Input.Pressed = KeyCode.None;
            Assert(registry.ticks == ticks && labels.renders == renders && picker.Shown == null && presentation.HoveredWorldStorage == null,
                "unready world hides visuals and skips discovery, F7 and rendering");
        }
        MainGame.paused = MainGame.game_starting = false; MainGame.game_started = BaseGUI.all_guis_closed = true;
        if (MainGame.me == null) MainGame.me = new MainGame();
        GUIElements.me = new GUIElements(); MainGame.me.world_cam = new Camera(); session.BindWorld(true, root, "2", 99);
        registry.FailNext = true;
        try { coordinator.Tick(); throw new Exception("expected discovery error"); }
        catch (InvalidOperationException) { }
        coordinator.Dispose();
        Assert(picker.Shown == null && labels.Captions.Count == 0 && presentation.HoveredWorldStorage == null, "cleanup after discovery failure releases all visible state");
        picker.SpriteResult = storage;
        coordinator.Tick(); coordinator.Render();
        Assert(presentation.HoveredWorldStorage == "123" && labels.Hovered == storage, "same coordinator discovers and renders again after cleanup/retry");
        coordinator.Dispose();
        Console.WriteLine(assertions + " world inspector assertions passed");
        return 0;
    }

    static void VerifyShortcutDisplay()
    {
        Assert(KeeperHotkeys.Format(KeyCode.F8, false) == "F8" && KeeperHotkeys.Format(KeyCode.F8, true) == "Fn+F8",
            "macOS adds Fn only to function-key labels");
        Assert(KeeperHotkeys.Format(KeyCode.K, false) == "K" && KeeperHotkeys.Format(KeyCode.K, true) == "K",
            "letter labels look the same on macOS and Windows");
        Assert(KeeperHotkeys.Format(KeyCode.Alpha5, true) == "5" && KeeperHotkeys.Format(KeyCode.Keypad5, false) == "Num5"
            && KeeperHotkeys.Format(KeyCode.BackQuote, false) == "`", "digits, numpad and punctuation use short labels");
        Assert(KeeperHotkeys.NavigationLabel(8) == "L3" && KeeperHotkeys.NavigationLabel(11) == "#11"
            && KeeperHotkeys.NavigationLabel(-1) == "", "controller hint follows binding and can disappear");
        Assert(KeeperHotkeys.Format(KeyCode.JoystickButton0, false) == "#0"
            && KeeperHotkeys.Format(KeyCode.Joystick1Button10, true) == "J1 #10"
            && KeeperHotkeys.Format(KeyCode.Joystick1Button11, true) == "J1 #11"
            && KeeperHotkeys.Format(KeyCode.Joystick8Button19, false) == "J8 #19", "keep device and button numbers");
        Assert(KeeperHotkeys.Format(KeyCode.None, true) == "" && KeeperHotkeys.Format(KeyCode.PageDown, false) == "PageDown",
            "disabled keys have no label and other keys use their names");
        Assert(!KeeperHotkeys.AllowsToggle(KeyCode.K, true, false) && !KeeperHotkeys.AllowsToggle(KeyCode.K, false, true)
            && !KeeperHotkeys.AllowsToggle(KeyCode.None, false, false) && KeeperHotkeys.AllowsToggle(KeyCode.F15, false, true),
            "text focus blocks letters and disabled keys but IMGUI focus allows function keys");
    }
}

// The production coordinator and AssistantSession run above; its collaborators
// are recorders so tests can observe orchestration without duplicating their logic.
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Rect { public float x, width; }
    public class Camera { }
    public enum KeyCode { None, Alpha0 = 48, Alpha5 = 53, Alpha9 = 57, BackQuote = 96, K = 107, L = 108, Keypad0 = 256, Keypad5 = 261, Keypad9 = 265, PageDown = 281, F1 = 282, F7 = 288, F8, F15 = 296, JoystickButton0 = 330, Joystick1Button10 = 360, Joystick1Button11, Joystick8Button19 = 509 }
    public static class Input
    {
        public static KeyCode Pressed;
        public static Vector2 mousePosition;
        public static bool GetKeyDown(KeyCode key) { return Pressed != KeyCode.None && Pressed == key; }
    }
    public static class GUIUtility { public static int keyboardControl; }
    public static class Screen { public static int height = 800; }
}
public class MainGame
{
    public static bool game_started = true, game_starting, paused;
    public static MainGame me = new MainGame();
    public object save = new object();
    public Camera world_cam = new Camera();
}
public static class BaseGUI { public static bool all_guis_closed = true; }
public class GUIElements { public static GUIElements me = new GUIElements(); }
public static class UICamera { public static bool inputHasFocus, isOverUI; }
namespace KeeperAssistantMod.Game
{
    public class RecipeCatalogReader { }
    public class WorldObjectRegistry
    {
        public class Entry { public string id, objectId; public bool storage; public object obj = new object(); }
        public static WorldObjectRegistry Last;
        public int ticks, clears;
        public bool ZoneChanged, NextZoneChange, ScanNext = true, FailNext;
        public readonly IList<Entry> Objects = new List<Entry>();
        public WorldObjectRegistry(RecipeCatalogReader catalog, Func<string, bool> opened) { Last = this; }
        public bool Tick()
        {
            ticks++; WorldObjectInspectorTests.Trace.Add("registry.tick");
            if (FailNext) { FailNext = false; throw new InvalidOperationException("scene unavailable"); }
            ZoneChanged = NextZoneChange; NextZoneChange = false;
            bool scan = ScanNext; ScanNext = false; return scan;
        }
        public void Clear() { clears++; ScanNext = true; WorldObjectInspectorTests.Trace.Add("registry.clear"); }
    }
    public class WorldObjectHitTest
    {
        public class ProjectedObject { public WorldObjectRegistry.Entry entry; public Rect rect; }
        public struct Caption { }
        public static WorldObjectHitTest Last;
        public ProjectedObject CaptionResult, SpriteResult, Shown;
        public int refreshes, captionHits, spriteHits;
        public Vector2 LastMouse;
        public float LastGap;
        public readonly IList<ProjectedObject> Objects = new List<ProjectedObject>();
        public WorldObjectHitTest(Action<string> log) { Last = this; }
        public void Refresh(IList<WorldObjectRegistry.Entry> entries, Camera camera) { refreshes++; WorldObjectInspectorTests.Trace.Add("picker.refresh"); }
        public void Update(Camera camera) { }
        public ProjectedObject HitCaption(IList<Caption> captions, Vector2 mouse, ProjectedObject previous, float gap, Camera camera)
        { captionHits++; LastMouse = mouse; LastGap = gap; return captions.Count > 0 ? CaptionResult : null; }
        public ProjectedObject HitSprite(Vector2 mouse, Camera camera) { spriteHits++; return SpriteResult; }
        public void Show(ProjectedObject hovered) { Shown = hovered; }
        public void Hide() { Shown = null; }
        public void Dispose() { Shown = null; WorldObjectInspectorTests.Trace.Add("picker.dispose"); }
    }
}
namespace KeeperAssistantMod.UI
{
    public class OverlayWindow
    {
        public bool Occludes;
        public Vector2 LastPointer;
        public bool ContainsWorldPointer(Vector2 pointer) { LastPointer = pointer; return Occludes; }
    }
    public class OverlayPresentation { public string HoveredWorldStorage; public readonly OverlayTheme Theme = new OverlayTheme(); }
    public class OverlayTheme { public float scale = 1; public float Px(float value) { return value * scale; } }
    public class WorldObjectLabelRenderer
    {
        public static WorldObjectLabelRenderer Last;
        public int clears, renders;
        public WorldObjectHitTest.ProjectedObject Hovered;
        public bool Overview;
        public KeeperPlanState.Marker Marker, RecipeStation;
        public Func<string, string> CustomName;
        public readonly IList<WorldObjectHitTest.Caption> Captions = new List<WorldObjectHitTest.Caption>();
        public WorldObjectLabelRenderer(OverlayPresentation presentation) { Last = this; }
        public void Render(IList<WorldObjectHitTest.ProjectedObject> objects, WorldObjectHitTest.ProjectedObject hovered,
            bool overview, KeeperPlanState.Marker marker, Func<string, string> customName, string stationId = null,
            KeeperPlanState.Marker recipeStation = null, SnapshotInventory inventory = null)
        {
            renders++; Hovered = hovered; Overview = overview; Marker = marker; RecipeStation = recipeStation; CustomName = customName;
            Captions.Clear(); if (hovered != null) Captions.Add(new WorldObjectHitTest.Caption());
        }
        public void Clear() { clears++; Captions.Clear(); WorldObjectInspectorTests.Trace.Add("labels.clear"); }
    }
}
