using HarmonyLib;
using UnityEngine;

// Exercise a visible IMGUI button through its own Return-key handling in the hidden player.
// No key is sent to Windows. Restore keyboard focus and the previous event before any other control draws.
public static class ButtonProbe
{
    static string label;
    static Rect bounds;
    static int previousFocus, skip;
    static bool pressed;

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(GUI), "DoButton"),
            prefix: new HarmonyMethod(typeof(ButtonProbe), "Before"),
            postfix: new HarmonyMethod(typeof(ButtonProbe), "After"));
    }

    public static void Begin(string text, Rect window, int skipMatches = 0)
    {
        label = text;
        skip = skipMatches;
        bounds = window;
        pressed = false;
    }

    internal static bool Pending { get { return label != null; } }
    public static bool Finish()
    {
        label = null;
        return pressed;
    }

    static void Before(Rect __0, int __1, GUIContent __2, ref Event __state)
    {
        if (!Pending || Event.current.type != EventType.Repaint || !GUI.enabled ||
            __2 == null || __2.text != label || !bounds.Contains(GUIUtility.GUIToScreenPoint(__0.center))) return;
        if (skip > 0) { --skip; return; }
        __state = Event.current;
        previousFocus = GUIUtility.keyboardControl;
        GUIUtility.keyboardControl = __1;
        Event.current = Event.KeyboardEvent("return");
    }

    static void After(bool __result, Event __state)
    {
        if (__state == null) return;
        Event.current = __state;
        GUIUtility.keyboardControl = previousFocus;
        pressed = __result;
        label = null;
    }
}
