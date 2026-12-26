using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Exercise a visible IMGUI button through its own Return-key handling in the hidden player.
// No key is sent to Windows. Restore keyboard focus and the previous event before any other control draws.
public static class ButtonProbe
{
    static string label;
    static Rect bounds;
    static int previousFocus, skip;
    static bool pressed, requireClip, observe;
    static string rowLabel, scope;
    static MethodInfo visibleClip;
    static Harmony patches;
    static readonly HashSet<Assembly> rowDrivers = new HashSet<Assembly>();

    internal static void Install(Harmony harmony)
    {
        patches = harmony;
        harmony.Patch(AccessTools.Method(typeof(GUI), "DoButton"),
            prefix: new HarmonyMethod(typeof(ButtonProbe), "Before"),
            postfix: new HarmonyMethod(typeof(ButtonProbe), "After"));
    }

    internal static void InstallNotebookRows(Assembly runtime)
    {
        if (rowDrivers.Contains(runtime)) return;
        var type = runtime.GetType("KeeperAssistantMod.UI.NotebookLayout", true);
        visibleClip = AccessTools.PropertyGetter(AccessTools.TypeByName("UnityEngine.GUIClip"), "visibleRect");
        if (visibleClip == null) throw new MissingMemberException("UnityEngine.GUIClip.visibleRect");
        foreach (var name in new[] { "NavigationRow", "ItemLink" })
            patches.Patch(AccessTools.Method(type, name), prefix: new HarmonyMethod(typeof(ButtonProbe), "EnterRow"),
                finalizer: new HarmonyMethod(typeof(ButtonProbe), "ExitRow"));
        var permission = AccessTools.Method(runtime.GetType("KeeperAssistantMod.Features.Recipes.RecipesPanel", true), "ErrandPermission");
        if (permission != null)
            patches.Patch(permission, prefix: new HarmonyMethod(typeof(ButtonProbe), "EnterPermission"),
                finalizer: new HarmonyMethod(typeof(ButtonProbe), "ExitRow"));
        rowDrivers.Add(runtime);
    }

    static void EnterRow(string __0, out string __state)
    {
        __state = rowLabel;
        if (requireClip && Pending) rowLabel = __0;
    }

    static void ExitRow(string __state) { rowLabel = __state; }
    static void EnterPermission(string __1, out string __state) { EnterRow(__1, out __state); }

    public static void Begin(string text, Rect window, int skipMatches = 0, bool clipped = false, bool findOnly = false,
        string controlScope = null)
    {
        label = text;
        skip = skipMatches;
        bounds = window;
        pressed = false;
        requireClip = clipped;
        observe = findOnly;
        scope = controlScope;
    }

    internal static bool Pending { get { return label != null; } }
    public static bool Finish()
    {
        label = null;
        requireClip = observe = false;
        scope = null;
        return pressed;
    }

    static void Before(Rect __0, int __1, GUIContent __2, ref Event __state)
    {
        if (!Pending || Event.current.type != EventType.Repaint || !GUI.enabled || __2 == null) return;
        string renderedLabel = requireClip && string.IsNullOrEmpty(__2.text) ? rowLabel : __2.text;
        if (renderedLabel != label || scope != null && rowLabel != scope ||
            !bounds.Contains(GUIUtility.GUIToScreenPoint(__0.center))) return;
        if (requireClip && !((Rect)visibleClip.Invoke(null, null)).Contains(__0.center)) return;
        if (skip > 0) { --skip; return; }
        if (observe)
        {
            pressed = true;
            label = null;
            return;
        }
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
