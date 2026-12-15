using System;
using System.Linq;
using System.Collections.Generic;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.UI;
using UnityEngine;

public static class WorldObjectLabelTests
{
    static int assertions;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static WorldObjectHitTest.ProjectedObject Item(string id, bool hidden)
    {
        return new WorldObjectHitTest.ProjectedObject
        {
            entry = new WorldObjectRegistry.Entry { obj = new WorldGameObject(), id = id, objectId = "chest", name = "Chest", storage = true, hideOverview = hidden },
            rect = new Rect(400, 300, 50, 60)
        };
    }
    public static int Main()
    {
        var presentation = new OverlayPresentation();
        var labels = new WorldObjectLabelRenderer(presentation);
        var a = Item("a", false); var b = Item("b", false); var hidden = Item("hidden", true);
        var objects = new[] { a, b, hidden };
        Func<string, string> custom = id => id == "hidden" ? "Ore" : null;
        Event.current.type = EventType.Repaint;
        labels.Render(objects, null, false, null, custom);
        Assert(GUIStyle.Measurements == 0 && labels.Captions.Count == 0, "F7 off without hover neither measures nor paints captions");
        labels.Render(objects, hidden, false, null, custom);
        Assert(GUIStyle.Measurements == 1 && labels.Captions.Count == 1 && labels.Captions[0].obj == hidden.entry.obj,
            "F7 off measures only the hovered caption, including hidden overview objects");
        Assert(GUI.Text[GUI.Text.Count - 1] == "Ore", "custom storage names reach the caption without modifying the registry");
        Assert(hidden.entry.name == "Chest" && labels.Captions[0].rect.height == 26, "registry name is preserved and base caption geometry is unchanged");
        var snapshot = new GameSnapshot();
        snapshot.stores.Add(new Store { id = "a", objId = "chest", name = "Chest", zone = "Home" });
        snapshot.stores.Add(new Store { id = "b", objId = "chest", name = "Chest", zone = "Home" });
        var inventory = new SnapshotInventory(snapshot);
        var marked = new KeeperPlanState.Marker { id = "b", objId = "chest" };
        labels.Render(objects, b, false, marked, custom, inventory: inventory);
        Assert(GUI.Text[GUI.Text.Count - 1] == "Chest 2", "hover replaces a marked chest caption with the same numbered name");
        labels.Render(objects, b, false, marked, id => "Honey and wax", inventory: inventory);
        Assert(GUI.Text[GUI.Text.Count - 1] == "Honey and wax", "a renamed chest keeps its custom name on hover");
        var crop = Item("crop", true);
        crop.entry.storage = false; crop.entry.cropItem = "wheat_crop"; crop.entry.name = "Wheat · 42%";
        labels.Render(new[] { crop }, null, true, null, custom);
        Assert(labels.Captions.Count == 0, "F7 does not paint idle crop labels");
        labels.Render(new[] { crop }, crop, true, null, custom);
        Assert(labels.Captions.Count == 1 && GUI.Text[GUI.Text.Count - 1] == "Wheat · 42%", "F7 still paints the hovered crop");
        CheckPlantingHint(presentation, labels, crop, custom);
        labels.Render(objects, null, false, null, custom, "b");
        Assert(labels.Captions.Count == 1 && labels.Captions[0].obj == b.entry.obj,
            "station pin paints only the chosen world object with overview and hover off");
        labels.Render(objects, hidden, true, new KeeperPlanState.Marker { id = "b", objId = "chest" }, custom);
        Assert(labels.Captions.Count == 2 && labels.Captions[0].obj == a.entry.obj && labels.Captions[1].obj == hidden.entry.obj,
            "overview excludes marked/hidden idle captions but paints hover on top");
        labels.Render(new[] { a, b }, a, true, null, custom);
        Assert(labels.Captions.Count == 2 && labels.Captions[0].obj == b.entry.obj && labels.Captions[1].obj == a.entry.obj,
            "published hit rectangles follow actual draw order rather than layout order");
        Assert(labels.Captions[0].rect.y != labels.Captions[1].rect.y && !labels.Captions[0].rect.Overlaps(labels.Captions[1].rect),
            "colliding chest captions occupy separate rows");
        Assert(labels.Captions.All(c => c.rect.yMax <= Screen.height - a.rect.yMax),
            "neither chest caption can be pushed down across the lid");
        var placements = new WorldPlaqueLayout();
        var lid = new Rect(290, 330, 80, 60);
        placements.ReserveChest(lid);
        placements.Place(new Rect(208, 300, 100, 26), 5, new Rect());
        var anchored = placements.Place(new Rect(305, 300, 100, 26), 5, new Rect(), aboveChest: true);
        Assert(Math.Abs(anchored.x - 305) <= 18 && anchored.y == 300, "a slight edge overlap keeps the chest caption close to the lid");
        var nearby = placements.Place(new Rect(287, 335, 100, 26), 5, new Rect());
        Assert(nearby.width > 0 && !nearby.Overlaps(lid), "other labels also leave the visible chest body uncovered");
        Rect clock = labels.Captions[0].rect;
        presentation.Plaques.CoversInterface = rect => rect.Overlaps(clock);
        labels.Render(new[] { a, b }, a, true, null, custom);
        Assert(labels.Captions.Count == 2 && labels.Captions.All(c => !c.rect.Overlaps(clock)), "both world labels clear the reserved HUD");
        presentation.Plaques.CoversInterface = null;
        Event.current.type = EventType.Layout;
        labels.Render(objects, null, false, null, custom);
        Assert(labels.Captions.Count == 2, "Layout events preserve the previous Repaint's actual hit targets");
        Screen.width++;
        Assert(labels.Captions.Count == 0, "a changed viewport invalidates stale hit rectangles before another Repaint");
        Screen.width--;
        Event.current.type = EventType.Repaint;
        presentation.Theme.scale = 2;
        labels.Render(objects, hidden, false, null, custom);
        Assert(labels.Captions.Count == 1 && labels.Captions[0].rect.height == 52, "200 percent scale applies to caption and hit geometry together");
        labels.Clear();
        Assert(labels.Captions.Count == 0, "feature reset releases all painted hit targets");
        var color = new Color { value = 7 }; var matrix = new Matrix4x4 { value = 9 };
        GUI.color = color; GUI.matrix = matrix; GUI.FailLabel = true;
        try { labels.Render(objects, a, false, null, custom); throw new Exception("expected native paint failure"); }
        catch (InvalidOperationException) { }
        Assert(GUI.color.value == 7 && GUI.matrix.value == 9, "failed caption painting restores global IMGUI color and matrix");
        labels.Clear();
        labels.Render(objects, null, false, null, custom);
        Assert(labels.Captions.Count == 0, "idle repaint cannot resurrect cleared captions");
        CheckNativeQuestHud();
        CheckDoorCaptions();
        CheckPotterySpeechSpace();
        CheckMapStatus();
        Console.WriteLine(assertions + " world label assertions passed");
        return 0;
    }
    static void CheckPlantingHint(OverlayPresentation presentation, WorldObjectLabelRenderer labels,
        WorldObjectHitTest.ProjectedObject bed, Func<string, string> custom)
    {
        int previousWidth = Screen.width, previousHeight = Screen.height;
        Screen.width = 2048; Screen.height = 1152;
        bed.entry.gardenBed = true;
        bed.entry.cropItem = null;
        bed.entry.obj.unique_id = 7674;
        bed.entry.name = "Empty bed";
        bed.rect = new Rect(976, 574, 98, 89);
        var player = MainGame.me.player;
        player.transform.position = new Vector3(1024, Screen.height - 575, 1);
        player.bubble_pos_tf.position = new Vector3(1024, Screen.height - 515, 1);
        var interaction = player.components.interaction;
        var neighbor = Item("neighbor", true);
        interaction.nearest = neighbor.entry.obj;
        interaction.nearest_has_interaction = false;
        var up = new Rect(969, 474, 109, 18);
        var down = new Rect(969, 588, 109, 18);
        var row = new UILabel { text = "[E] Plant" };
        var widget = new UIWidget { worldCorners = WorldCorners(down) };
        var bubble = new InteractionBubbleGUI { widget = widget, data = new BubbleWidgetDataContainer() };
        bubble.data.data_list.Add(new BubbleWidgetTextData { text = "", widget_id = BubbleWidgetData.WidgetID.Interaction });
        bubble.Labels.Add(new UILabel { text = "Previous line", finalAlpha = 0,
            worldCorners = WorldCorners(new Rect(990, 400, 90, 18)) });
        bubble.Labels.Add(row);
        foreach (float scale in new[] { 1f, 1.5f, 2f })
        {
            presentation.Theme.scale = scale;
            InteractionBubbleGUI.Bubbles.Clear();
            labels.Render(new[] { bed }, bed, scale > 1, null, custom);
            var caption = labels.Captions[0];
            Assert(caption.rect.yMax + presentation.Theme.Px(5) <= up.yMin && caption.rect.center.x == bed.rect.center.x &&
                caption.extraGap > 0,
                "A nearby empty bed clears the recorded upward E even with no native bubble and false nearest_has_interaction at scale " + scale);
            row.worldCorners = WorldCorners(up);
            InteractionBubbleGUI.Bubbles[player.unique_id] = bubble;
            labels.Render(new[] { bed }, bed, scale > 1, null, custom);
            Assert(labels.Captions[0].rect.yMax == caption.rect.yMax,
                "A rendered player row with empty data leaves the stable reserve intact at scale " + scale);
            row.worldCorners = WorldCorners(down);
            labels.Render(new[] { bed }, bed, scale > 1, null, custom);
            Assert(labels.Captions[0].rect.yMax == caption.rect.yMax && labels.Captions[0].obj == bed.entry.obj,
                "Facing down keeps the same anchored, hittable caption at scale " + scale);
        }
        presentation.Theme.scale = 1;
        neighbor.entry.obj.unique_id = 7675;
        var higher = new Rect(963, 438, 112, 19);
        row.worldCorners = WorldCorners(higher);
        InteractionBubbleGUI.Bubbles.Clear();
        InteractionBubbleGUI.Bubbles[neighbor.entry.obj.unique_id] = bubble;
        labels.Render(new[] { bed }, bed, true, null, custom);
        Assert(labels.Captions[0].rect.yMax == 433,
            "The live UILabel of the actual interaction target wins over stale bubble data and root bounds");
        neighbor.rect = new Rect(964, 710, 122, 44);
        labels.Render(new[] { bed, neighbor }, bed, true, null, custom);
        var shifted = labels.Captions[0];
        Assert(shifted.rect.yMin > 578 && shifted.extraGap > 0 && !shifted.rect.Overlaps(higher),
            "If the upper position would cover another interactive object, the caption moves below the bed and stays hit-tested");

        bed.entry.cropItem = "wheat_crop";
        labels.Render(new[] { bed }, bed, true, null, custom);
        Assert(labels.Captions[0].rect.yMax == 482, "Growing and ripe crops keep the normal placement");
        bed.entry.cropItem = null;
        player.transform.position = player.bubble_pos_tf.position = new Vector3(650, 650, 1);
        InteractionBubbleGUI.Bubbles.Clear();
        labels.Render(new[] { bed }, bed, true, null, custom);
        Assert(labels.Captions[0].rect.yMax == 482 && labels.Captions[0].extraGap == 0,
            "An empty bed far from the player retains the normal anchor");
        interaction.nearest = null;
        Screen.width = previousWidth; Screen.height = previousHeight;
    }
    static Vector3[] WorldCorners(Rect gui)
    {
        return new[] { new Vector3(gui.xMin, Screen.height - gui.yMax, 1),
            new Vector3(gui.xMin, Screen.height - gui.yMin, 1),
            new Vector3(gui.xMax, Screen.height - gui.yMin, 1),
            new Vector3(gui.xMax, Screen.height - gui.yMax, 1) };
    }
    static void CheckNativeQuestHud()
    {
        Assert(!NativeQuestHud.HasActiveInteraction(), "The world has no active NPC interaction before GUI initialization");
        var gui = new GUIElements { multi_answer = new MultiAnswerGUI(), relation = new RelationGUI(),
            relation_additional = new RelationGUI() };
        GUIElements.me = gui;
        var npc = new WorldGameObject { unique_id = 2044 };
        Assert(!NativeQuestHud.HasActiveInteraction(), "The native prefabs without NPCs do not hide the HUD in the usual world");
        gui.relation.SetNpc(npc);
        Assert(NativeQuestHud.HasActiveInteraction(), "Approaching an NPC gives their native portrait and quest rows priority");
        var topic = new MultiAnswerGUI();
        MultiAnswerGUI.SetCurrent(topic);
        Assert(NativeQuestHud.HasActiveInteraction(), "The live topic selector takes precedence over the HUD");
        MultiAnswerGUI.SetCurrent(null);
        Assert(NativeQuestHud.HasActiveInteraction(), "Leaving the conversation without walking away leaves the native panel in charge");
        gui.relation.isActiveAndEnabled = false;
        Assert(!NativeQuestHud.HasActiveInteraction(), "Walking away deactivates the panel and immediately releases the HUD");
        gui.relation.isActiveAndEnabled = true;
        gui.relation.SetNpc(null);
        Assert(!NativeQuestHud.HasActiveInteraction(), "An active panel with no linked NPC cannot suppress the HUD");
        gui.relation_additional.SetNpc(npc);
        Assert(NativeQuestHud.HasActiveInteraction(), "The separate native quest notification panel also owns its screen space");
        gui.relation_additional.SetNpc(null);
        Assert(!NativeQuestHud.HasActiveInteraction(), "Clearing the notification panel releases the HUD");
        MultiAnswerGUI.SetCurrent(topic);
        Assert(NativeQuestHud.HasActiveInteraction(), "An active topic selector can suppress the HUD by itself");
        topic.isActiveAndEnabled = false;
        Assert(!NativeQuestHud.HasActiveInteraction(), "A disabled topic selector cannot retain the HUD");
        MultiAnswerGUI.SetCurrent(null);
    }
    static void CheckDoorCaptions()
    {
        var inside = new Rect(433, 505, 90, 22);
        var outside = new Rect(400, 464, 104, 22);
        var player = new Rect(463, 480, 28, 47);
        var door = new Vector2(480, 531);
        foreach (float scale in new[] { 1f, 1.5f, 2f })
        {
            foreach (var prompt in new[] { inside, outside })
            {
                var size = new Vector2(160 * scale, 26 * scale);
                float gap = 6 * scale, margin = 4 * scale;
                var rect = InteractionHintBounds.DoorCaption(door, size, prompt, player, gap, margin);
                Assert(rect.yMax + gap <= prompt.yMin && rect.yMax + gap <= player.yMin && rect.center.x == door.x,
                    "The entering or exiting prompt and player both remain visible at scale " + scale);
                Assert(InteractionHintBounds.DoorCaption(door, size, prompt, player, gap, margin).yMin == rect.yMin,
                    "Identical geometry yields a stable threshold caption");
                var fallback = InteractionHintBounds.DoorCaption(door, size, new Rect(), player, gap, margin);
                Assert(fallback.yMax + gap <= player.yMin, "The caption leaves the player visible before E appears");
            }
        }
        var topEdge = InteractionHintBounds.DoorCaption(new Vector2(12, 10), new Vector2(210, 52),
            new Rect(3, 2, 110, 26), new Rect(2, 34, 60, 55), 12, 8);
        Assert(topEdge.xMin >= 125 && topEdge.xMax <= Screen.width - 8 && topEdge.yMin >= 8,
            "At the top edge the caption uses free horizontal space and stays inside the viewport");
    }
    static void CheckPotterySpeechSpace()
    {
        int width = Screen.width, height = Screen.height;
        foreach (int viewportHeight in new[] { 720, 1080, 1152 })
        {
            Screen.height = viewportHeight;
            Screen.width = viewportHeight * 16 / 9;
            float pixels = viewportHeight / 1152f;
            // f-adam-332-dialog.jpg, 2048 x 1152. The native prompt disappears
            // during speech, so prompt bounds cannot protect those two lines.
            var speech = new Rect(1005 * pixels, 445 * pixels, 251 * pixels, 63 * pixels);
            var enter = new Rect(1009 * pixels, 479 * pixels, 85 * pixels, 19 * pixels);
            var player = new Rect(1007 * pixels, 511 * pixels, 35 * pixels, 38 * pixels);
            var anchor = new Vector2(1052 * pixels, 481 * pixels);
            foreach (float scale in new[] { 1f, 1.5f, 2f })
            {
                float ui = scale * pixels;
                var size = new Vector2(192 * ui, 26 * ui);
                var normal = InteractionHintBounds.DoorCaption(anchor, size, new Rect(), player, 6 * ui, 4 * ui);
                Assert(normal.Overlaps(speech), "The original placement reproduces the intersection with the captured talk bubble");
                var idle = InteractionHintBounds.DoorCaption(anchor, size, enter, player, 6 * ui, 4 * ui, true);
                var speaking = InteractionHintBounds.DoorCaption(anchor, size, new Rect(), player, 6 * ui, 4 * ui, true);
                Assert(speaking.width > 0 && Math.Abs(speaking.center.x - anchor.x) < .01f &&
                    speaking.yMax <= speech.yMin - 8 * pixels && !idle.Overlaps(enter) &&
                    idle.yMin == speaking.yMin && idle.xMin == speaking.xMin,
                    "The pottery plaque stays aligned and clear of E and both speech lines at scale " + scale);
            }
        }
        var noRoom = InteractionHintBounds.DoorCaption(new Vector2(24, 45), new Vector2(200, 40), new Rect(),
            new Rect(14, 59, 40, 50), 8, 6, true);
        Assert(noRoom.width == 0, "A threshold too close to the top edge keeps just the waypoint pin");
        Screen.width = width; Screen.height = height;
    }
    static void CheckMapStatus()
    {
        var camera = new Camera();
        var style = new GUIStyle();
        // The stock map clip is inset from the native window and tabs.
        var clip = new[] { new Vector3(240, 165, 1), new Vector3(240, 625, 1),
            new Vector3(760, 625, 1), new Vector3(760, 165, 1) };
        Rect plaque, text;
        foreach (float scale in new[] { 1f, 1.5f, 2f })
        {
            float inset = 10 * scale;
            foreach (string status in new[] { "Епископ · появится в день «Гордыня»",
                "Bishop · location currently unknown", "Bishop · outside the map area" })
            {
                Assert(MapStatusLayout.TryPlace(camera, clip, new GUIContent(status), style, inset, 26 * scale,
                    out plaque, out text) && plaque.yMin == 175 + inset && plaque.center.x == 500 &&
                    plaque.xMin >= 240 + inset && plaque.xMax <= 760 - inset,
                    "Map status uses the visible map edge for each no-pin state at scale " + scale);
            }
        }
        var narrow = new[] { new Vector3(-24, 310, 1), new Vector3(-24, 625, 1),
            new Vector3(175, 625, 1), new Vector3(175, 310, 1) };
        Assert(MapStatusLayout.TryPlace(camera, narrow, new GUIContent("Bishop · location currently unknown"), style,
            20, 52, out plaque, out text) && plaque.xMin >= 20 && plaque.xMax <= 155 &&
            plaque.height > 52 && plaque.yMax <= 470 && text.width < plaque.width,
            "A long status wraps inside the visible part of a clipped narrow map");
        Assert(!MapStatusLayout.TryPlace(camera, new Vector3[4], new GUIContent("Waiting"), style, 10, 26,
            out plaque, out text), "An uninitialized map clip cannot draw a fallback at the top of the screen");
    }
}

// Real caption layout/paint scheduling, with lightweight Unity/theme boundaries.
public class WorldGameObject
{
    public long unique_id;
    public readonly Transform transform = new Transform(), bubble_pos_tf = new Transform();
    public readonly ComponentsManager components = new ComponentsManager();
}
public class ComponentsManager { public readonly InteractionComponent interaction = new InteractionComponent(); }
public class InteractionComponent { public WorldGameObject nearest; public bool nearest_has_interaction; }
public class MainGame
{
    public static readonly MainGame me = new MainGame();
    public readonly Camera gui_cam = new Camera(), world_cam = new Camera();
    public readonly WorldGameObject player = new WorldGameObject { unique_id = 1 };
}
public class InteractionBubbleGUI
{
    public static readonly Dictionary<long, InteractionBubbleGUI> Bubbles = new Dictionary<long, InteractionBubbleGUI>();
    public bool isActiveAndEnabled = true;
    public UIWidget widget;
    public BubbleWidgetDataContainer data;
    public readonly List<UILabel> Labels = new List<UILabel>();
    public void GetComponentsInChildren(bool includeInactive, List<UILabel> output) { output.AddRange(Labels); }
    public static InteractionBubbleGUI GetBubble(long id, bool create)
    {
        if (create) throw new Exception("The renderer must not create a native bubble");
        InteractionBubbleGUI bubble;
        return Bubbles.TryGetValue(id, out bubble) ? bubble : null;
    }
}
public class UIWidget
{
    public bool isActiveAndEnabled = true;
    public float finalAlpha = 1;
    public Vector3[] worldCorners;
}
public class UILabel : UIWidget { public string text; }
public class BubbleWidgetData
{
    public enum WidgetID { Interaction }
    public WidgetID widget_id;
}
public class BubbleWidgetTextData : BubbleWidgetData { public string text; }
public class BubbleWidgetDataContainer { public readonly List<BubbleWidgetData> data_list = new List<BubbleWidgetData>(); }
public class MultiAnswerGUI
{
    static MultiAnswerGUI _current;
    public bool isActiveAndEnabled = true;
    public static void SetCurrent(MultiAnswerGUI value) { _current = value; }
}
public class RelationGUI
{
    WorldGameObject _npc;
    public bool isActiveAndEnabled = true;
    public void SetNpc(WorldGameObject npc) { _npc = npc; }
}
public class GUIElements
{
    public static GUIElements me;
    public MultiAnswerGUI multi_answer;
    public RelationGUI relation, relation_additional;
}
namespace KeeperAssistantMod.Game
{
    public class WorldObjectRegistry
    {
        public class Entry { public WorldGameObject obj; public string id, objectId, name, cropItem; public bool storage, well, hideOverview, gardenBed; }
    }
    public class WorldObjectHitTest
    {
        public class ProjectedObject { public WorldObjectRegistry.Entry entry; public UnityEngine.Rect rect; }
        public struct Caption
        {
            public WorldGameObject obj; public UnityEngine.Rect rect; public float extraGap;
            public Caption(WorldGameObject obj, UnityEngine.Rect rect, float extraGap)
            { this.obj = obj; this.rect = rect; this.extraGap = extraGap; }
        }
    }
    public class ItemIcons { public void DrawIcon(UnityEngine.Rect rect, string id) { } }
}
namespace KeeperAssistantMod.UI
{
    public class OverlayPresentation
    {
        public readonly WorldPlaqueLayout Plaques = new WorldPlaqueLayout();
        public readonly OverlayTheme Theme = new OverlayTheme();
        public readonly ItemIcons Icons = new ItemIcons();
    }
    public class OverlayTheme
    {
        public float scale = 1;
        public StorageMarkerTheme StorageMarker = new StorageMarkerTheme();
        public float Px(float value) { return (float)Math.Round(value * scale); }
    }
    public class StorageMarkerTheme
    {
        public UnityEngine.GUIStyle Name = new UnityEngine.GUIStyle(), Plaque = new UnityEngine.GUIStyle(), HoverPlaque = new UnityEngine.GUIStyle();
        public object Chest, Pointer;
    }
}
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public class Camera { public Vector3 WorldToScreenPoint(Vector3 point) { return point; } }
    public class Transform { public Vector3 position; }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin { get { return x; } } public float yMin { get { return y; } }
        public float xMax { get { return x + width; } } public float yMax { get { return y + height; } }
        public Vector2 center { get { return new Vector2(x + width / 2, y + height / 2); } }
        public bool Overlaps(Rect other) { return xMin < other.xMax && xMax > other.xMin && yMin < other.yMax && yMax > other.yMin; }
        public static Rect MinMaxRect(float xMin, float yMin, float xMax, float yMax) { return new Rect(xMin, yMin, xMax - xMin, yMax - yMin); }
    }
    public class GUIContent
    {
        public readonly string text;
        public static readonly GUIContent none = new GUIContent("");
        public GUIContent(string text) { this.text = text; }
    }
    public class GUIStyle
    {
        public static int Measurements;
        public Vector2 CalcSize(GUIContent text) { Measurements++; return new Vector2(text.text.Length * 8, 16); }
        public float CalcHeight(GUIContent text, float width) { return (float)Math.Ceiling(text.text.Length * 8 / width) * 16; }
    }
    public struct Color { public int value; public static readonly Color white = new Color { value = 1 }; }
    public struct Matrix4x4 { public int value; public static readonly Matrix4x4 identity = new Matrix4x4 { value = 1 }; }
    public enum EventType { Layout, Repaint }
    public class Event { public static readonly Event current = new Event(); public EventType type; }
    public static class GUI
    {
        public static Color color;
        public static Matrix4x4 matrix;
        public static readonly List<string> Text = new List<string>();
        public static bool FailLabel;
        public static void Box(Rect rect, GUIContent content, GUIStyle style) { }
        public static void DrawTexture(Rect rect, object texture) { }
        public static void Label(Rect rect, string text, GUIStyle style)
        {
            if (FailLabel) { FailLabel = false; throw new InvalidOperationException("native label"); }
            Text.Add(text);
        }
    }
    public static class Screen { public static int width = 1000, height = 800; }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Clamp(float value, float min, float max) { return Math.Min(max, Math.Max(min, value)); }
        public static float Ceil(float value) { return (float)Math.Ceiling(value); }
    }
}
