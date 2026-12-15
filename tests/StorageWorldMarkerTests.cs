using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.UI;
using Newtonsoft.Json;
using UnityEngine;

public static class StorageWorldMarkerTests
{
    static int assertions;
    static readonly ItemIcons Icons = new ItemIcons();
    static readonly StorageMarkerTheme Style = new StorageMarkerTheme();
    static readonly StorageWorldMarker Renderer = new StorageWorldMarker(Icons, source => source == store ? visibleCenterX : null);
    static GameSnapshot snapshot, fixture;
    static Store store;
    static float? visibleCenterX;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static void Draw(KeeperPlanState.Marker marker, string customName = null, string legacyItem = null, bool showName = true, float scale = 1, int otherItems = 0)
    {
        GUI.Calls.Clear(); Icons.Items.Clear();
        Renderer.Render(snapshot, marker, value => (float)Math.Round(value * scale), Style, customName, legacyItem, showName, otherItems);
    }
    static Rect Pointer() { return GUI.Calls.Single(call => call.kind == "texture" && ReferenceEquals(call.texture, Style.Pointer)).rect; }
    static GUI.Paint Text(GUIStyle style) { return GUI.Calls.Single(call => call.kind == "label" && call.style == style); }
    static void Ready()
    {
        snapshot = fixture; fixture.gameStarted = true;
        MainGame.me = new MainGame(); MainGame.paused = false;
        store.x = 400; store.y = 300; store.z = 1;
        Event.current.type = EventType.Repaint;
    }
    public static int Main()
    {
        store = new Store { id = "123", objId = "chest", name = "Chest", x = 400, y = 300, z = 1,
            items = new List<ItemAmount> { new ItemAmount { id = "wood", count = 2 }, new ItemAmount { id = "wood", count = 3 }, new ItemAmount { id = "stone", count = 4 } } };
        fixture = new GameSnapshot { gameStarted = true };
        fixture.stores.Add(new Store { id = "123", objId = "other", name = "Wrong object", x = 100, y = 100, z = 1,
            items = new List<ItemAmount> { new ItemAmount { id = "wood", count = 99 } } });
        fixture.stores.Add(store); fixture.inventoryIndex = new SnapshotInventory(fixture);
        Ready();
        var marker = new KeeperPlanState.Marker { id = "123", objId = "chest", item = "wood" };
        Time.realtimeSinceStartup = 10;
        Draw(marker, "Ore");
        Assert(Text(Style.Count).text == "5" && Icons.Items.Single() == "wood", "quantity uses the marked container's exact item ID and sums its stacks");
        Assert(Text(Style.Name).text == "Ore" && Pointer().x + Pointer().width / 2 == 400,
            "custom name and projection use the matching ID/object-type pair rather than another store with the same ID");
        var initial = Pointer();
        Assert(initial.y == 460 && initial.width == 22 && initial.height == 20, "first marker frame starts at the base position and pixel geometry");
        visibleCenterX = 413;
        Draw(marker, "Ore");
        Assert(Pointer().x + Pointer().width / 2 == 413
            && GUI.Calls.Where(call => call.kind == "box").All(call => call.rect.x + call.rect.width / 2 == 413),
            "an off-center storage pivot moves neither the pointer nor its plaques away from the visible center");
        visibleCenterX = null;
        Time.realtimeSinceStartup = 10.3f; Draw(marker);
        Assert(Pointer().y < initial.y - 5, "same marker advances its entrance bounce instead of restarting each frame");
        var replacement = new KeeperPlanState.Marker { id = "123", objId = "chest", item = "wood" };
        Draw(replacement);
        Assert(Pointer().y == initial.y, "a replacement marker starts its own animation even for the same container");
        Time.realtimeSinceStartup = 10.6f; Draw(replacement);
        Assert(Pointer().y < initial.y - 5, "replacement animation advances on its own clock");
        Renderer.Reset(); Draw(replacement);
        Assert(Pointer().y == initial.y, "Reset restarts marker animation after catalog/window lifecycle changes");
        Time.realtimeSinceStartup = 11.6f; Draw(replacement);
        Assert(Math.Abs(Pointer().y - initial.y) <= 2, "after entrance the marker keeps only its bounded idle bob");
        Draw(null); Time.realtimeSinceStartup = 12; Draw(replacement);
        Assert(Pointer().y == initial.y, "removing then restoring the marker resets animation state");

        marker.item = null; Draw(marker, legacyItem: "wood");
        Assert(Text(Style.Count).text == "5" && Icons.Items.Single() == "wood", "old marker without item uses the legacy expanded-item fallback");
        marker.item = "stone"; Draw(marker, legacyItem: "wood");
        Assert(Text(Style.Count).text == "4" && Icons.Items.Single() == "stone", "explicit marker item overrides the legacy fallback");
        marker.item = "Wood"; Draw(marker);
        Assert(Text(Style.Count).text == "0", "quantity lookup keeps the exact item ID case");
        marker.item = ""; Draw(marker, legacyItem: "wood");
        Assert(Icons.Items.Count == 0 && !GUI.Calls.Any(call => call.style == Style.Count), "explicit empty item produces a pointer/name without an item badge");
        marker.item = "wood"; Draw(marker, showName: false);
        Assert(GUI.Calls.Count(call => call.kind == "label") == 1 && Text(Style.Count).text == "5" && Pointer().width > 0,
            "hover caption can replace the name without hiding the quantity or pointer");
        Draw(marker);
        Assert(Text(Style.Name).text == "Chest", "without a custom name the current store name is displayed");
        var second = new Store { id = "124", objId = "chest", name = "Chest", x = 440, y = 300, z = 1 };
        var differentZone = new Store { id = "125", objId = "chest", name = "Chest", zone = "Cellar", x = 510, y = 300, z = 1 };
        fixture.stores.Add(second);
        fixture.stores.Add(differentZone);
        fixture.inventoryIndex = new SnapshotInventory(fixture);
        Draw(marker);
        Assert(Text(Style.Name).text == "Chest 1" && fixture.inventoryIndex.Label(store).EndsWith(" · Chest 1"),
            "first of two chests shares the notebook's local number");
        var secondMarker = new KeeperPlanState.Marker { id = second.id, objId = second.objId };
        Draw(secondMarker, otherItems: 2);
        Assert(Text(Style.Name).text == "Chest 2 (+2)" && Pointer().x + Pointer().width / 2 == 440,
            "the second chest uses its own number and coordinates, with the goal marker's other-item count");
        Draw(secondMarker, "Honey and wax");
        Assert(Text(Style.Name).text == "Honey and wax", "a custom name overrides the numbered label");
        Draw(new KeeperPlanState.Marker { id = differentZone.id, objId = differentZone.objId });
        Assert(Text(Style.Name).text == "Chest", "a chest alone in its zone has no number");
        Event.current.type = EventType.Layout; Draw(marker);
        Assert(!GUI.Calls.Any(call => call.kind == "texture"), "pointer texture is painted only on Repaint");

        Action[] blockers =
        {
            () => snapshot = null,
            () => snapshot.gameStarted = false,
            () => MainGame.me = null,
            () => MainGame.me.world_cam = null,
            () => MainGame.paused = true,
            () => store.x = -1,
            () => store.x = Screen.width + 1,
            () => store.y = -1,
            () => store.y = Screen.height + 1,
            () => store.z = -1,
            () => snapshot = new GameSnapshot { gameStarted = true }
        };
        foreach (var block in blockers)
        {
            Ready(); block(); Draw(marker);
            Assert(GUI.Calls.Count == 0 && Icons.Items.Count == 0, "invalid world, pause, missing store or offscreen projection paints no marker");
        }
        Ready(); Draw(new KeeperPlanState.Marker { id = "123", objId = "missing", item = "wood" });
        Assert(GUI.Calls.Count == 0, "same unique ID with another object type does not paint a stale marker");
        float[] scales = { 1, 1.25f, 1.5f, 2 };
        float[] pointerWidths = { 22, 22, 22, 33 }, nameHeights = { 26, 32, 39, 52 };
        for (int i = 0; i < scales.Length; i++)
        {
            Renderer.Reset(); Draw(marker, scale: scales[i]);
            Assert(Pointer().width == pointerWidths[i] && Text(Style.Name).rect.height == nameHeights[i] && Text(Style.Count).rect.height == nameHeights[i] && GUI.Calls.Count(call => call.kind == "box") == 1,
                "pointer pixels, name and quantity geometry follow scale " + scales[i]);
            store.x = 0; store.y = Screen.height; Draw(marker, scale: scales[i]);
            Assert(new[] { Text(Style.Name).rect, Text(Style.Count).rect }.All(rect => rect.x >= 0 && rect.y >= 0 && rect.xMax <= Screen.width),
                "name and quantity plaques remain inside viewport edges at scale " + scales[i]);
            Ready();
        }
        string before = JsonConvert.SerializeObject(fixture) + JsonConvert.SerializeObject(marker);
        Draw(marker, "Custom"); Renderer.Reset(); Draw(marker, showName: false);
        Assert(before == JsonConvert.SerializeObject(fixture) + JsonConvert.SerializeObject(marker), "rendering and reset do not mutate snapshot or marker DTOs");
        Console.WriteLine(assertions + " storage world marker assertions passed");
        return 0;
    }
}

// The production marker and real snapshot/inventory models run above. Only its
// clock, projection, IMGUI sink and icon loader are replaced.
public class MainGame
{
    public static MainGame me = new MainGame();
    public static bool paused;
    public UnityEngine.Camera world_cam = new UnityEngine.Camera();
}
namespace KeeperAssistantMod.Game
{
    public class ItemIcons
    {
        public readonly List<string> Items = new List<string>();
        public void DrawIcon(UnityEngine.Rect rect, string id) { Items.Add(id); }
    }
}
namespace KeeperAssistantMod.UI
{
    public class StorageMarkerTheme
    {
        public readonly UnityEngine.GUIStyle Count = new UnityEngine.GUIStyle(), Name = new UnityEngine.GUIStyle(), Plaque = new UnityEngine.GUIStyle();
        public readonly object Pointer = new object(), Chest = new object();
    }
}
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public bool Overlaps(Rect other) { return x < other.xMax && xMax > other.x && y < other.yMax && yMax > other.y; }
        public float xMin { get { return x; } } public float yMin { get { return y; } }
        public float xMax { get { return x + width; } } public float yMax { get { return y + height; } }
    }
    public class Camera { public Vector3 WorldToScreenPoint(Vector3 point) { return point; } }
    public static class Time { public static float realtimeSinceStartup; }
    public static class Screen { public static int width = 1000, height = 800; }
    public class GUIContent
    {
        public readonly string text;
        public static readonly GUIContent none = new GUIContent("");
        public GUIContent(string text) { this.text = text; }
    }
    public class GUIStyle { public Vector2 CalcSize(GUIContent content) { return new Vector2(content.text.Length * 8, 16); } }
    public enum EventType { Layout, Repaint }
    public class Event { public static readonly Event current = new Event(); public EventType type = EventType.Repaint; }
    public static class GUI
    {
        public class Paint { public string kind, text; public Rect rect; public object texture; public GUIStyle style; }
        public static readonly List<Paint> Calls = new List<Paint>();
        public static void Box(Rect rect, GUIContent content, GUIStyle style) { Calls.Add(new Paint { kind = "box", rect = rect, style = style }); }
        public static void Label(Rect rect, string text, GUIStyle style) { Calls.Add(new Paint { kind = "label", text = text, rect = rect, style = style }); }
        public static void Label(Rect rect, GUIContent content, GUIStyle style) { Label(rect, content.text, style); }
        public static void DrawTexture(Rect rect, object texture) { Calls.Add(new Paint { kind = "texture", rect = rect, texture = texture }); }
    }
    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public static float Sin(float value) { return (float)Math.Sin(value); }
        public static float Round(float value) { return (float)Math.Round(value); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Clamp(float value, float min, float max) { return Math.Min(max, Math.Max(min, value)); }
    }
}
