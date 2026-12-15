using System;
using KeeperAssistantMod.UI;
using UnityEngine;

public static class QuantitySliderTests
{
    static int assertions;
    static readonly GUIStyle track = new GUIStyle { fixedHeight = 10 };
    static readonly GUIStyle thumb = new GUIStyle { fixedWidth = 14, fixedHeight = 20 };
    static readonly Rect bounds = new Rect(40, 100, 440, 30);

    static void Assert(bool value, string message)
    {
        if (!value) throw new Exception(message);
        assertions++;
    }
    static int Send(NotebookQuantitySlider slider, EventType type, float x, float y, int value, int maximum = 425, int button = 0)
    {
        Event.current = new Event { type = type, mousePosition = new Vector2(x, y), button = button };
        return slider.Draw(bounds, value, maximum, track, thumb);
    }
    public static int Main()
    {
        var slider = new NotebookQuantitySlider();
        Input.held = true;
        GUIUtility.keyboardControl = 88;
        Assert(Send(slider, EventType.MouseDown, 47, 115, 1) == 1, "Grabbing the thumb keeps its value");
        Assert(slider.IsDragging && GUIUtility.hotControl == 101, "The slider captures the whole gesture");
        Assert(GUIUtility.keyboardControl == 0, "Text focus is released at the start only");
        int value = Send(slider, EventType.MouseDrag, 48, 115, 1);
        Assert(value == 2, "First small movement reaches two units");
        Send(slider, EventType.Layout, 48, 115, value);
        Send(slider, EventType.Repaint, 48, 115, value);
        GUIUtility.keyboardControl = 77;
        GUIUtility.nextId = 102;
        value = Send(slider, EventType.MouseDrag, 260, 115, value);
        Assert(value == 213, "After a layout and repaint, holding still reaches the pointer instead of moving one unit");
        Assert(GUIUtility.hotControl == 101 && GUIUtility.keyboardControl == 77,
            "A move retains capture and does not clear focus even if layout generates another ID");
        Assert(Send(slider, EventType.MouseDrag, 473, 70, 1) == 425,
            "Absolute position reaches the maximum even outside the row and with a delayed displayed value");
        Assert(Send(slider, EventType.MouseDrag, -20, 150, 425) == 1, "Dragging back past the start reaches one");
        value = Send(slider, EventType.MouseUp, 260, 200, 1);
        Assert(value == 213 && !slider.IsDragging && GUIUtility.hotControl == 0, "Release outside applies its final position and releases capture");
        Assert(Send(slider, EventType.MouseDrag, 473, 115, value) == value, "Movement after release cannot change the quantity");

        GUIUtility.nextId = 101;
        Assert(Send(slider, EventType.MouseDown, 260, 115, 1) == 213, "Track click jumps directly to the pointer");
        slider.Cancel();
        Assert(Send(slider, EventType.MouseDown, 53, 124, 1) == 1, "Lower edge of the thumb is clickable without a jump");
        Assert(Send(slider, EventType.MouseDrag, 266, 115, 1) == 213, "Dragging retains where the thumb was grabbed");
        slider.Cancel();
        Assert(GUIUtility.hotControl == 0, "Page change can cancel its capture");
        Send(slider, EventType.MouseDown, 47, 115, 1);
        GUIUtility.hotControl = 999;
        Send(slider, EventType.Repaint, 47, 115, 1);
        Assert(!slider.IsDragging && GUIUtility.hotControl == 999, "Losing capture does not clear another control");
        GUIUtility.hotControl = 0;
        Send(slider, EventType.MouseDown, 47, 115, 1);
        Input.held = false;
        Send(slider, EventType.Layout, 47, 115, 1);
        Assert(!slider.IsDragging && GUIUtility.hotControl == 0, "Release while hidden cannot leave a stuck gesture");
        Input.held = true;
        Send(slider, EventType.MouseDown, 47, 115, 1);
        GUI.enabled = false;
        Send(slider, EventType.Repaint, 47, 115, 1);
        Assert(!slider.IsDragging, "Disabling the control cancels the gesture");
        GUI.enabled = true;
        Send(slider, EventType.MouseDown, 260, 115, 1, 425, 1);
        Assert(!slider.IsDragging, "Right click does not start dragging");
        Assert(Send(slider, EventType.MouseDown, 260, 115, 1, 1) == 1 && !slider.IsDragging, "A one-item range cannot start a drag");
        Send(slider, EventType.MouseDown, 260, 90, 1);
        Assert(!slider.IsDragging, "A press outside the row is left alone");

        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            var scaled = new Rect(40 * scale, 100 * scale, 440 * scale, 30 * scale);
            track.fixedHeight = 10 * scale;
            thumb.fixedWidth = 14 * scale;
            thumb.fixedHeight = 20 * scale;
            Event.current = new Event { type = EventType.MouseDown, mousePosition = scaled.center };
            Assert(slider.Draw(scaled, 1, 10000, track, thumb) == 5001, "Middle maps to half the quantity at scale " + scale);
            Event.current = new Event { type = EventType.MouseDrag, mousePosition = new Vector2(473 * scale, 115 * scale) };
            Assert(slider.Draw(scaled, 5001, 10000, track, thumb) == 10000, "End maps to the full quantity at scale " + scale);
            Event.current = new Event { type = EventType.Repaint, mousePosition = scaled.center };
            slider.Draw(scaled, 5001, 10000, track, thumb);
            Assert(track.drawn.center.y == scaled.center.y && thumb.drawn.center.y == scaled.center.y,
                "Track and thumb stay centered inside the hit area at scale " + scale);
            slider.Cancel();
        }
        Console.WriteLine(assertions + " quantity slider assertions passed");
        return 0;
    }
}

// Dispatch the actual production control through mouse/layout/repaint sequences.
// Only the Unity event, focus and paint boundary is replaced; geometry is production code.
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public Vector2 center { get { return new Vector2(x + width * .5f, y + height * .5f); } }
        public bool Contains(Vector2 p) { return p.x >= x && p.x < x + width && p.y >= y && p.y < y + height; }
    }
    public enum EventType { MouseDown, MouseUp, MouseDrag, Layout, Repaint, Used, Ignore }
    public enum FocusType { Passive }
    public sealed class Event
    {
        public static Event current;
        public EventType type;
        public Vector2 mousePosition;
        public int button;
        public EventType GetTypeForControl(int id)
        {
            return type != EventType.Layout && type != EventType.Repaint && GUIUtility.hotControl != 0 && GUIUtility.hotControl != id ? EventType.Ignore : type;
        }
        public void Use() { type = EventType.Used; }
    }
    public static class GUIUtility
    {
        public static int hotControl, keyboardControl, nextId = 101;
        public static int GetControlID(int hint, FocusType focus, Rect bounds) { return nextId; }
    }
    public static class GUI { public static bool enabled = true, changed; }
    public static class Input { public static bool held; public static bool GetMouseButton(int button) { return held; } }
    public sealed class GUIContent { public static readonly GUIContent none = new GUIContent(); }
    public sealed class GUIStyle
    {
        public float fixedWidth, fixedHeight;
        public Rect drawn;
        public void Draw(Rect rect, GUIContent content, bool hover, bool active, bool on, bool focused) { drawn = rect; }
    }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static int Max(int a, int b) { return Math.Max(a, b); }
        public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
}
