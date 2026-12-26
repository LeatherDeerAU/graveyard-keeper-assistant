using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

sealed class NotebookOperatorControl
{
    public int id;
    public string kind, text;
    public int x, y, width, height;
    public bool focused;
    [JsonIgnore] public int unityId;
    [JsonIgnore] public int maxLength;
    [JsonIgnore] public string scope;
}

// Hooks only the captured notebook instance. An action can be armed only after
// a Repaint observation, and must match its actual visible control on a new pass.
sealed class NotebookOperatorGui : IDisposable
{
    sealed class AppliedEvent
    {
        public Event original, injected;
        public int priorFocus;
    }

    static NotebookOperatorGui active;
    readonly Harmony harmony = new Harmony("local.keeper.capture.operator");
    readonly object window;
    readonly FieldInfo contentViewport;
    readonly MethodInfo visibleClip;
    readonly List<NotebookOperatorControl> controls = new List<NotebookOperatorControl>();
    Rect bounds;
    bool drawing, textDrawing, collecting, keyVerified;
    string label, labelScope;
    NotebookOperatorCommand command;
    NotebookOperatorControl target;
    Rect? expectedScroll;

    public Rect? Scroll { get; private set; }
    public bool Applied { get; private set; }
    public bool Handled { get; private set; }

    public NotebookOperatorGui(object window)
    {
        if (active != null) throw new InvalidOperationException("Notebook operator is already installed");
        this.window = window;
        var type = window.GetType();
        var runtime = type.Assembly;
        contentViewport = AccessTools.Field(type, "contentViewport");
        visibleClip = AccessTools.PropertyGetter(AccessTools.TypeByName("UnityEngine.GUIClip"), "visibleRect");
        if (contentViewport == null || visibleClip == null) throw new MissingMemberException("Notebook viewport is unavailable");
        Patch(AccessTools.Method(type, "DrawWindow", new[] { typeof(int) }), "EnterWindow", finalizer: "ExitWindow");
        Patch(AccessTools.Method(type, "DrawNotebookHeader"), "EnterHeader", finalizer: "ExitHeader");
        Patch(AccessTools.Method(typeof(GUI), "DoButton"), "BeforeButton", "AfterButton", "RestoreButton");
        Patch(AccessTools.Method(typeof(GUILayout), "DoTextField"), "EnterLayoutText", finalizer: "ExitLayoutText");
        Patch(AccessTools.Method(typeof(GUI), "DoTextField", new[] { typeof(Rect), typeof(int), typeof(GUIContent),
            typeof(bool), typeof(int), typeof(GUIStyle) }), postfix: "AfterTextField");
        var layout = runtime.GetType("KeeperAssistantMod.UI.NotebookLayout", true);
        Patch(AccessTools.Method(layout, "NavigationRow"), "EnterRow", finalizer: "ExitRow");
        Patch(AccessTools.Method(layout, "ItemLink"), "EnterRow", finalizer: "ExitRow");
        var permission = AccessTools.Method(runtime.GetType("KeeperAssistantMod.Features.Recipes.RecipesPanel", true), "ErrandPermission");
        if (permission != null) Patch(permission, "EnterPermission", finalizer: "ExitPermission");
        active = this;
    }

    void Patch(MethodInfo method, string prefix = null, string postfix = null, string finalizer = null)
    {
        if (method == null) throw new MissingMethodException("Notebook operator hook is unavailable");
        harmony.Patch(method, Hook(prefix), Hook(postfix), finalizer: Hook(finalizer));
    }

    static HarmonyMethod Hook(string method) { return method == null ? null : new HarmonyMethod(typeof(NotebookOperatorGui), method); }

    public void BeginObservation(Rect windowBounds)
    {
        bounds = windowBounds;
        controls.Clear();
        Scroll = null;
        collecting = true;
    }

    public NotebookOperatorControl[] EndObservation()
    {
        collecting = false;
        return controls.ToArray();
    }

    public void Arm(NotebookOperatorCommand request, NotebookOperatorControl selected, Rect? scroll, Rect windowBounds)
    {
        bounds = windowBounds;
        command = request;
        target = selected;
        expectedScroll = scroll;
        Applied = Handled = keyVerified = false;
    }

    public void Disarm()
    {
        command = null;
        target = null;
        expectedScroll = null;
    }

    public void Dispose()
    {
        Disarm();
        // The hooks become inert here. This process runs one operator and exits.
        active = null;
    }

    static void EnterWindow(object __instance, out AppliedEvent __state)
    {
        __state = null;
        var probe = active;
        if (probe == null || !ReferenceEquals(probe.window, __instance) || Event.current.type != EventType.Repaint) return;
        probe.drawing = true;
        if (probe.collecting)
        {
            probe.controls.Clear();
            probe.Scroll = null;
        }
        var command = probe.command;
        if (command == null || probe.Applied || !GUI.enabled) return;
        Event input = null;
        if (command.action == "scroll" && probe.expectedScroll.HasValue)
        {
            var viewport = probe.ReadViewport();
            if (viewport.HasValue && SameRect(probe.expectedScroll.Value, viewport.Value))
                input = new Event { type = EventType.ScrollWheel, delta = new Vector2(0f, command.steps),
                    mousePosition = GUIUtility.ScreenToGUIPoint(viewport.Value.center) };
        }
        else if (command.action == "key" && probe.keyVerified && GUIUtility.keyboardControl == probe.target.unityId)
        {
            string key = command.key == "enter" ? "return" : command.key == "esc" ? "escape" : "tab";
            input = Event.KeyboardEvent(key);
        }
        if (input == null) return;
        // Scope the synthetic event to this real notebook window only.
        __state = new AppliedEvent { original = Event.current, injected = input };
        Event.current = input;
        probe.Applied = true;
    }

    static void ExitWindow(object __instance, AppliedEvent __state)
    {
        var probe = active;
        if (probe == null || !ReferenceEquals(probe.window, __instance)) return;
        try
        {
            if (__state != null)
            {
                probe.Handled = Event.current.type == EventType.Used || __state.injected.type == EventType.Used;
                Event.current = __state.original;
            }
            else if (probe.drawing && probe.collecting) probe.Scroll = probe.ReadViewport();
        }
        finally { probe.drawing = false; }
    }

    static void EnterHeader(out bool __state)
    {
        __state = active != null && active.drawing;
        if (active != null) active.drawing = false;
    }

    static void ExitHeader(bool __state) { if (active != null) active.drawing = __state; }

    static void EnterRow(string __0, out string __state)
    {
        __state = active == null ? null : active.label;
        if (active != null && active.drawing) active.label = __0;
    }

    static void ExitRow(string __state) { if (active != null) active.label = __state; }

    static void EnterPermission(string __1, out string __state)
    {
        __state = active == null ? null : active.labelScope;
        if (active != null && active.drawing) active.labelScope = __1;
    }

    static void ExitPermission(string __state) { if (active != null) active.labelScope = __state; }

    static void EnterLayoutText(out bool __state)
    {
        __state = active != null && active.textDrawing;
        if (active != null && active.drawing) active.textDrawing = true;
    }

    static void ExitLayoutText(bool __state) { if (active != null) active.textDrawing = __state; }

    static void BeforeButton(Rect __0, int __1, GUIContent __2, out AppliedEvent __state)
    {
        __state = null;
        var probe = active;
        if (probe == null || __2 == null || !probe.InView(__0)) return;
        string title = string.IsNullOrEmpty(__2.text) ? probe.label : __2.text;
        var control = probe.Control(__0, __1, "button", title);
        // Distinguish the two identical permission switches if they move between frames.
        control.scope = probe.labelScope;
        if (probe.collecting) probe.Add(control);
        if (!probe.Matches(control, "press")) return;
        var input = Event.KeyboardEvent("return");
        __state = new AppliedEvent { original = Event.current, injected = input, priorFocus = GUIUtility.keyboardControl };
        GUIUtility.keyboardControl = __1;
        Event.current = input;
        probe.Applied = true;
    }

    static void AfterButton(bool __result, AppliedEvent __state)
    {
        if (active != null && __state != null) active.Handled = __result;
    }

    static void RestoreButton(AppliedEvent __state)
    {
        if (__state == null) return;
        Event.current = __state.original;
        GUIUtility.keyboardControl = __state.priorFocus;
    }

    static void AfterTextField(Rect __0, int __1, GUIContent __2, bool __3, int __4)
    {
        var probe = active;
        if (probe == null || !probe.textDrawing || __2 == null || __3 || !probe.InView(__0)) return;
        var control = probe.Control(__0, __1, "text", null);
        control.maxLength = __4;
        control.focused = GUIUtility.keyboardControl == __1;
        if (probe.collecting) probe.Add(control);
        if (probe.Matches(control, "key")) probe.keyVerified = control.focused;
        bool type = probe.Matches(control, "type");
        if (!type && !probe.Matches(control, "focus")) return;
        if (type && __4 >= 0 && probe.command.text.Length > __4) return;
        GUIUtility.keyboardControl = __1;
        if (type)
        {
            // Return literal QA text through the ordinary GUILayout.TextField
            // contract. The notebook's rendered form still owns validation.
            __2.text = probe.command.text;
            GUI.changed = true;
        }
        probe.Applied = probe.Handled = true;
    }

    void Add(NotebookOperatorControl control)
    {
        if (controls.Count >= NotebookOperatorProtocol.MaxControls) return;
        if (controls.Exists(existing => existing.unityId == control.unityId && existing.kind == control.kind)) return;
        control.id = controls.Count + 1;
        controls.Add(control);
    }

    NotebookOperatorControl Control(Rect rect, int unityId, string kind, string text)
    {
        var screen = ToScreen(rect);
        return new NotebookOperatorControl { unityId = unityId, kind = kind, text = text,
            x = Mathf.RoundToInt(screen.x), y = Mathf.RoundToInt(screen.y),
            width = Mathf.RoundToInt(screen.width), height = Mathf.RoundToInt(screen.height) };
    }

    bool Matches(NotebookOperatorControl control, string action)
    {
        return command != null && command.action == action && !Applied && target != null &&
            target.kind == control.kind && target.unityId == control.unityId && target.maxLength == control.maxLength &&
            target.text == control.text && target.scope == control.scope &&
            Math.Abs(target.x - control.x) <= 1 && Math.Abs(target.y - control.y) <= 1 &&
            Math.Abs(target.width - control.width) <= 1 && Math.Abs(target.height - control.height) <= 1;
    }

    bool InView(Rect rect)
    {
        return drawing && (collecting || command != null && !Applied) && GUI.enabled && Event.current.type == EventType.Repaint &&
            rect.width > 0 && rect.height > 0 && bounds.Contains(GUIUtility.GUIToScreenPoint(rect.center)) &&
            ((Rect)visibleClip.Invoke(null, null)).Contains(rect.center);
    }

    Rect? ReadViewport()
    {
        var rect = (Rect)contentViewport.GetValue(window);
        var screen = ToScreen(rect);
        return rect.width > 0 && rect.height > 0 && bounds.Contains(screen.center) ? (Rect?)screen : null;
    }

    static bool SameRect(Rect a, Rect b)
    {
        return Mathf.Abs(a.x - b.x) <= 1f && Mathf.Abs(a.y - b.y) <= 1f &&
            Mathf.Abs(a.width - b.width) <= 1f && Mathf.Abs(a.height - b.height) <= 1f;
    }

    static Rect ToScreen(Rect rect)
    {
        Vector2 a = GUIUtility.GUIToScreenPoint(new Vector2(rect.xMin, rect.yMin));
        Vector2 b = GUIUtility.GUIToScreenPoint(new Vector2(rect.xMax, rect.yMax));
        return new Rect(a.x, a.y, b.x - a.x, b.y - a.y);
    }
}
