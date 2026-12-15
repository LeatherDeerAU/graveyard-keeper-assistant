using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

// Capture plugin only. Inspect the final Repaint of the notebook/HUD, never the game save or OS input.
public static class TextAudit
{
    static readonly Regex internalId = new Regex(@"(?<![\w./])(?:[a-z][a-z0-9]*(?:_[a-z0-9]+)+(?::[a-z0-9_]+)?|(?:goals|recipes|npc|inventory|ui|sales|guide|common)\.[a-z][a-zA-Z0-9_.]*)(?![\w/])");
    static readonly SortedSet<string> identifiers = new SortedSet<string>(StringComparer.Ordinal);
    static readonly SortedSet<string> overflow = new SortedSet<string>(StringComparer.Ordinal);
    // Only keep the current header, About window or shortcut area in memory, never export its text.
    static readonly HashSet<string> labels = new HashSet<string>(StringComparer.Ordinal);
    static float labelBottom;
    public static bool HasLabel(string text) { return labels.Contains(text); }

    static bool active;
    static int samples;
    static Rect bounds;

    public static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(GUI), "DoLabel"), prefix: new HarmonyMethod(typeof(TextAudit), "Label"));
        harmony.Patch(AccessTools.Method(typeof(GUI), "DoButton"), prefix: new HarmonyMethod(typeof(TextAudit), "Button"));
    }

    public static void Begin(Rect area, float labelHeight)
    {
        labels.Clear();
        labelBottom = area.y + labelHeight;
        bounds = area;
        samples = 0;
        identifiers.Clear();
        overflow.Clear();
        active = true;
    }

    public static object Finish()
    {
        if (!active) return null;
        active = false;
        return new { samples, identifiers, overflow };
    }

    static void Label(Rect __0, GUIContent __1, GUIStyle __2) { Inspect(__0, __1, __2); }
    static void Button(Rect __0, GUIContent __2, GUIStyle __3) { Inspect(__0, __2, __3); }

    static void Inspect(Rect position, GUIContent content, GUIStyle style)
    {
        if (!active || Event.current.type != EventType.Repaint || content == null || string.IsNullOrEmpty(content.text)
            || position.width <= 0 || !bounds.Contains(GUIUtility.GUIToScreenPoint(position.center))) return;
        ++samples;
        var text = content.text;
        if (GUIUtility.GUIToScreenPoint(position.center).y < labelBottom) labels.Add(text);
        if (text.IndexOf('_') >= 0 || text.IndexOf('.') >= 0)
            foreach (Match match in internalId.Matches(text)) identifiers.Add(match.Value);
        // CalcSize includes padding. This is a review hint, not proof of clipped glyphs.
        if (style == null || style.wordWrap || style.clipping != TextClipping.Clip || text.IndexOf('\n') >= 0) return;
        var excess = style.CalcSize(content).x - position.width;
        if (excess > 2f)
            overflow.Add(text + " (+" + Mathf.CeilToInt(excess) + " px)");
    }
}
