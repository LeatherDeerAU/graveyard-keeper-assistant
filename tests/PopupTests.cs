using System;
using KeeperAssistantMod.UI;
using UnityEngine;

public static class PopupTests
{
    static int assertions;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    public static int Main()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            var viewport = new Rect(20 * scale, 100 * scale, 560 * scale, 480 * scale);
            var anchor = new Rect(40 * scale, 150 * scale, 220 * scale, 24 * scale);
            var popup = NotebookPopup.Place(anchor, viewport, 440 * scale, 320 * scale, 4 * scale);
            Assert(popup.y == anchor.yMax + 4 * scale, "Enough room: attached below at scale " + scale);
            Assert(popup.x == anchor.x && popup.width == 440 * scale, "Menu stays aligned with the selector at scale " + scale);
            anchor = new Rect(500 * scale, 540 * scale, 70 * scale, 24 * scale);
            popup = NotebookPopup.Place(anchor, viewport, 440 * scale, 320 * scale, 4 * scale);
            Assert(popup.yMax == anchor.y - 4 * scale, "Near the bottom: attached above at scale " + scale);
            Assert(popup.x >= viewport.x && popup.xMax <= viewport.xMax, "Menu stays inside the notebook at scale " + scale);
            anchor = new Rect(40 * scale, 330 * scale, 220 * scale, 24 * scale);
            popup = NotebookPopup.Place(anchor, viewport, 900 * scale, 900 * scale, 4 * scale);
            Assert(popup.width == viewport.width && popup.height < 320 * scale,
                "Large list gets a bounded scroll viewport at scale " + scale);
            Assert(popup.y >= viewport.y && popup.yMax <= viewport.yMax, "Neither header nor footer is crossed at scale " + scale);
        }
        foreach (EventType type in new[] { EventType.MouseDown, EventType.MouseUp, EventType.MouseDrag, EventType.ScrollWheel, EventType.KeyDown })
        {
            Event.current = new Event { type = type };
            Assert(NotebookPopup.MaskInput() && Event.current.type == EventType.Ignore, "Open popup blocks background input: " + type);
        }
        foreach (EventType type in new[] { EventType.Layout, EventType.Repaint, EventType.Used })
        {
            Event.current = new Event { type = type };
            Assert(!NotebookPopup.MaskInput() && Event.current.type == type, "Background layout and painting stay intact: " + type);
        }
        var bounds = new Rect(30, 200, 440, 300);
        Event.current = new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape };
        Assert(NotebookPopup.Dismissed(bounds), "Escape dismisses the menu");
        Event.current = new Event { type = EventType.MouseDown, mousePosition = new Vector2(20, 190) };
        Assert(NotebookPopup.Dismissed(bounds), "Outside press dismisses the menu");
        Event.current.mousePosition = new Vector2(50, 220);
        Assert(!NotebookPopup.Dismissed(bounds), "A row press can select a buyer");
        Event.current.type = EventType.ScrollWheel;
        Assert(!NotebookPopup.Dismissed(bounds), "Wheel inside scrolls the list without closing");
        Event.current.mousePosition = new Vector2(20, 190);
        Assert(NotebookPopup.Dismissed(bounds), "Wheel outside dismisses before the anchor can move");
        CheckScaleMenu();
        Console.WriteLine(assertions + " popup assertions passed");
        return 0;
    }

    static void CheckScaleMenu()
    {
        var screen = new Rect(0, 0, 1920, 1080);
        foreach (float start in new[] { 1f, 1.25f, 1.5f, 1.75f, 1.76f, 2f })
        {
            var notebook = new Rect(40, 40, 620 * start, 500 * start);
            var menu = new ScaleMenuLayout(notebook, screen, start);
            Assert(menu.Scale == start && menu.Bounds.x + menu.Bounds.width <= notebook.xMax,
                "The freshly opened scale menu uses the notebook's current geometry");
            var all = new[] { menu.Title, menu.Minus, menu.Value, menu.Plus, menu.Reset, menu.Apply,
                menu.Divider, menu.HudTitle, menu.Visible, menu.Collected, menu.Highlight, menu.HudScale,
                menu.Opacity, menu.Position, menu.Report, menu.About };
            for (int i = 0; i < all.Length; ++i)
            {
                var r = all[i];
                Assert(r.x >= 0 && r.y >= 0 && r.xMax <= menu.Bounds.width && r.yMax <= menu.Bounds.height,
                    "Scale and HUD rows stay inside the popup at " + start);
                for (int j = 0; j < i; ++j)
                    Assert(r.x >= all[j].xMax || r.xMax <= all[j].x || r.y >= all[j].yMax || r.yMax <= all[j].y,
                        "Settings rows have separate targets at " + start);
            }
            var plus = Center(menu.Plus);
            var minus = Center(menu.Minus);
            Assert(menu.Plus.Contains(plus) && !menu.Reset.Contains(plus) &&
                menu.Minus.Contains(minus) && !menu.Reset.Contains(minus),
                "Both repeat controls have independent hit targets away from reset");
            foreach (float next in new[] { 1f, 1.25f, 1.5f, 1.75f, 1.76f, 2f })
            {
                var resized = new Rect(40, 40, 620 * next, 500 * next);
                Assert(menu.Bounds.x + plus.x <= screen.xMax && menu.Bounds.x + minus.x >= screen.x &&
                    (next == start || menu.Bounds.x != resized.xMax - 240 * next),
                    "The opening coordinates stay usable independently of the resized notebook");
            }
        }
        var compact = new Rect(10, 10, 300, 230);
        var atEdge = new ScaleMenuLayout(new Rect(240, 205, 60, 50), compact, 2f);
        Assert(atEdge.Bounds.x >= compact.x && atEdge.Bounds.xMax <= compact.xMax &&
            atEdge.Bounds.y >= compact.y && atEdge.Bounds.yMax <= compact.yMax &&
            atEdge.Plus.xMax <= atEdge.Bounds.width && atEdge.Position.yMax <= atEdge.Bounds.height,
            "The whole menu and all controls fit at the viewport edge");
    }
    static Vector2 Center(Rect rect) { return new Vector2(rect.x + rect.width / 2, rect.y + rect.height / 2); }
}

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Rect
    {
        public float x, y, width, height;
        public float xMax { get { return x + width; } }
        public float yMax { get { return y + height; } }
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public bool Contains(Vector2 p) { return p.x >= x && p.x < xMax && p.y >= y && p.y < yMax; }
    }
    public enum EventType { MouseDown, MouseUp, MouseDrag, ScrollWheel, KeyDown, Layout, Repaint, Used, Ignore }
    public enum KeyCode { None, Escape }
    public sealed class Event
    {
        public static Event current;
        public EventType type;
        public KeyCode keyCode;
        public Vector2 mousePosition;
    }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(max, value)); }
        public static float Round(float value) { return (float)Math.Round(value); }
    }
}
