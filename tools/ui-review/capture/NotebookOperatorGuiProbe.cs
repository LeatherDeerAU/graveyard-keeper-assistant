using System;
using System.Reflection;
using UnityEngine;

// Test the capture shim's event dispatch, scope and focus gates using a
// synthetic IMGUI pass. Build with NotebookOperatorGui and its protocol, with
// this file's stand-ins instead of Unity. Real Unity keyboard behavior is
// verified separately in the local operator session.
static class NotebookOperatorGuiProbe
{
    static int checks;
    static readonly Rect Area = new Rect(0, 0, 400, 300);
    static readonly Rect Field = new Rect(30, 50, 180, 24);

    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception(scenario);
        checks++;
    }

    static void Hook(string name, params object[] args)
    {
        typeof(NotebookOperatorGui).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
    }

    static void Paint(object window, Action body)
    {
        var repaint = new Event { type = EventType.Repaint };
        Event.current = repaint;
        var args = new[] { window, null };
        Hook("EnterWindow", args);
        body();
        Hook("ExitWindow", args);
        Check(ReferenceEquals(Event.current, repaint), "The local keyboard event escaped its notebook window");
    }

    static GUIContent Text(Rect rect, int id)
    {
        var content = new GUIContent { text = "before" };
        var scope = new object[] { false };
        Hook("EnterLayoutText", scope);
        Hook("AfterTextField", rect, id, content, false, 3);
        Hook("ExitLayoutText", scope);
        return content;
    }

    static void Main()
    {
        var window = new KeeperAssistantMod.UI.OverlayWindow();
        using (var probe = new NotebookOperatorGui(window))
        {
            var observed = ObserveTextFields(probe, window, false);
            Check(observed.Length == 1 && observed[0].kind == "text" && !observed[0].focused, "Only the clipped visible field is observed");
            var field = observed[0];

            probe.Arm(new NotebookOperatorCommand { action = "focus" }, field, null, Area);
            Paint(window, delegate { Text(Field, 21); });
            Check(probe.Applied && GUIUtility.keyboardControl == 21, "Focusing the observed live field must occur inside its rendering pass");
            probe.Disarm();

            field = ObserveTextFields(probe, window, true)[0];
            Check(field.focused, "The next frame observes the field's focus");
            foreach (var key in new[] { "enter", "esc", "tab" })
            {
                probe.Arm(new NotebookOperatorCommand { action = "key", key = key }, field, null, Area);
                Paint(window, delegate { Text(Field, 21); });
                Check(!probe.Applied, "A key needs current visible focus confirmation");
                Paint(window, delegate
                {
                    string expected = key == "enter" ? "return" : key == "esc" ? "escape" : "tab";
                    Check(Event.current.type == EventType.KeyDown && Event.current.key == expected, "Local gesture reached the wrong event");
                    Event.current.Use();
                });
                Check(probe.Applied && probe.Handled, "The local gesture was not audited as consumed");
                probe.Disarm();
            }

            probe.Arm(new NotebookOperatorCommand { action = "key", key = "enter" }, field, null, Area);
            Paint(window, delegate { Text(Field, 21); GUIUtility.keyboardControl = 22; });
            Paint(window, delegate { Check(Event.current.type == EventType.Repaint, "A changed focus received the old field's key"); });
            Check(!probe.Applied, "A stale focused control was applied");
            probe.Disarm();

            probe.Arm(new NotebookOperatorCommand { action = "type", text = "42" }, field, null, Area);
            Paint(window, delegate { Check(Text(Field, 21).text == "42", "Visible text assignment did not use the rendered field"); });
            Check(probe.Applied, "The rendered field was not edited");
        }
        Console.WriteLine("Notebook operator local IMGUI assertions passed: " + checks);
    }

    static NotebookOperatorControl[] ObserveTextFields(NotebookOperatorGui probe, object window, bool focused)
    {
        GUIUtility.keyboardControl = focused ? 21 : 0;
        probe.BeginObservation(Area);
        Paint(window, delegate
        {
            Text(Field, 21);
            Text(new Rect(30, 250, 180, 24), 22);
        });
        return probe.EndObservation();
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public Vector2 center { get { return new Vector2(x + width / 2, y + height / 2); } }
        public float xMin { get { return x; } }
        public float yMin { get { return y; } }
        public float xMax { get { return x + width; } }
        public float yMax { get { return y + height; } }
        public bool Contains(Vector2 v) { return x <= v.x && v.x < xMax && y <= v.y && v.y < yMax; }
    }
    public sealed class GUIContent { public string text; }
    public sealed class GUIStyle { }
    public enum EventType { Repaint, ScrollWheel, KeyDown, Used }
    public sealed class Event
    {
        public static Event current;
        public EventType type;
        public Vector2 delta, mousePosition;
        public string key;
        public static Event KeyboardEvent(string name) { return new Event { type = EventType.KeyDown, key = name }; }
        public void Use() { type = EventType.Used; }
    }
    public static class GUI
    {
        public static bool enabled = true, changed;
        static bool DoButton() { return false; }
        static void DoTextField(Rect position, int id, GUIContent content, bool multiline, int maxLength, GUIStyle style) { }
    }
    public static class GUILayout { static void DoTextField() { } }
    public static class GUIClip { public static Rect visibleRect { get { return new Rect(0, 0, 400, 200); } } }
    public static class GUIUtility
    {
        public static int keyboardControl;
        public static Vector2 GUIToScreenPoint(Vector2 v) { return v; }
        public static Vector2 ScreenToGUIPoint(Vector2 v) { return v; }
    }
    public static class Mathf
    {
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
        public static float Abs(float v) { return Math.Abs(v); }
    }
}

namespace HarmonyLib
{
    public sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public sealed class Harmony
    {
        public Harmony(string id) { }
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null) { }
    }
    public static class AccessTools
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
        public static Type TypeByName(string name) { return typeof(AccessTools).Assembly.GetType(name, true); }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name, Flags).GetGetMethod(); }
        public static MethodInfo Method(Type type, string name, Type[] parameters = null)
        {
            return parameters == null ? type.GetMethod(name, Flags) : type.GetMethod(name, Flags, null, parameters, null);
        }
    }
}

namespace KeeperAssistantMod.UI
{
    public sealed class OverlayWindow
    {
        UnityEngine.Rect contentViewport = new UnityEngine.Rect(0, 40, 390, 180);
        void DrawNotebookHeader() { }
        void DrawWindow(int id) { }
    }
    public sealed class NotebookLayout
    {
        void NavigationRow() { }
        void ItemLink() { }
    }
}

namespace KeeperAssistantMod.Features.Recipes { public sealed class RecipesPanel { } }
