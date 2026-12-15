using System.Collections.Generic;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Display only. The title region stays draggable and these labels never enter the focus order.
    internal sealed class ShortcutHints
    {
        readonly NotebookTheme theme;
        readonly GUIStyle key, action, face, round, separator;
        readonly GUIContent measure = new GUIContent();
        readonly Dictionary<string, string[]> chords = new Dictionary<string, string[]>();
        readonly string[] keyboard = { "Tab", "Enter", "Esc", "Ctrl+Tab" };
        readonly string[] controller = { "LB/RB", "A", "B", "" };
        int lastButton = -1;
        readonly string[] labels = new string[4];
        readonly float[] widths = new float[4];

        internal ShortcutHints(NotebookTheme theme)
        {
            this.theme = theme;
            key = theme.Text(12, NotebookPalette.Ink, true);
            key.wordWrap = false;
            key.alignment = TextAnchor.MiddleCenter;
            action = theme.Text(13, NotebookPalette.ChipMutedText);
            action.wordWrap = false;
            action.alignment = TextAnchor.MiddleLeft;
            separator = new GUIStyle(action) { alignment = TextAnchor.MiddleCenter };
            var colors = new Color32[] { Color.clear, NotebookPalette.SteelEdge,
                Color.Lerp(NotebookPalette.RowHover, NotebookPalette.SteelEdge, .25f), NotebookPalette.DarkEdge };
            face = new GUIStyle(key) { border = new RectOffset(3, 3, 3, 4) };
            face.normal.background = theme.PixelArt("Key", new[] {
                "0011111100", "0122222210", "1222222221", "1222222221", "1222222221",
                "1222222221", "1222222221", "0122222210", "0311111130", "0033333300"
            }, colors);
            round = new GUIStyle(key);
            round.normal.background = theme.PixelArt("Controller button", new[] {
                "0000011111100000", "0001122222211000", "0012222222222100", "0122222222222210",
                "0122222222222210", "1222222222222221", "1222222222222221", "1222222222222221",
                "1222222222222221", "1222222222222221", "1222222222222221", "0122222222222210",
                "0122222222222210", "0012222222222100", "0001122222211000", "0000011111100000"
            }, colors);
        }

        float Px(float value) { return theme.Px(value); }
        float Width(string text, GUIStyle style)
        {
            measure.text = text;
            return Mathf.Ceil(style.CalcSize(measure).x);
        }
        string[] Parts(string keys)
        {
            string[] parts;
            if (!chords.TryGetValue(keys, out parts))
                chords[keys] = parts = keys.Split('+', '/');
            return parts;
        }
        float CapWidth(string text) { return Mathf.Max(Px(24), Width(text, key) + Px(12)); }
        internal float KeyWidth(string keys)
        {
            var parts = Parts(keys);
            float width = (parts.Length - 1) * Px(13);
            foreach (var part in parts) width += CapWidth(part);
            return width;
        }

        internal void DrawKeys(Rect area, string keys, bool gamepad = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            var parts = Parts(keys);
            float x = area.x;
            for (int i = 0; i < parts.Length; ++i)
            {
                if (i > 0)
                {
                    GUI.Label(new Rect(x, area.y, Px(13), area.height), gamepad ? "/" : "+", separator);
                    x += Px(13);
                }
                bool circle = gamepad && parts[i].Length == 1;
                float natural = circle ? area.height : CapWidth(parts[i]);
                float width = Mathf.Min(natural, area.xMax - x);
                if (width <= 0) break;
                string text = width < natural && !circle
                    ? theme.Layout.FitSingleLine(parts[i], key, width - Px(6)) : parts[i];
                GUI.Label(new Rect(x, area.y, width, area.height), text, circle ? round : face);
                x += width;
            }
        }

        internal string Navigation(Rect area, bool pad, int button, string tabs, string select, string back, string release)
        {
            if (pad && button != lastButton)
            {
                controller[3] = KeeperHotkeys.NavigationLabel(button);
                lastButton = button;
            }
            var keys = pad ? controller : keyboard;
            int count = pad && controller[3].Length == 0 ? 3 : keys.Length;
            labels[0] = tabs; labels[1] = select; labels[2] = back; labels[3] = release;
            float total = 0;
            for (int i = 0; i < count; i++)
            {
                widths[i] = KeyWidth(keys[i]) + Px(7) + Width(labels[i], action);
                total += widths[i];
            }
            float gap = Mathf.Min(Px(22), Mathf.Floor((area.width - total) / (count - 1)));
            bool wrap = gap < Px(12);
            float x = area.x;
            string hint = null;
            for (int i = 0; i < count; i++)
            {
                // Compact windows keep both rows inside the existing 48px title strip.
                float height = Px(wrap ? 19 : 24);
                float y = Mathf.Round(area.center.y - height / 2) + (wrap ? Px(i < 2 ? -11 : 11) : 0);
                if (wrap) x = area.x + (i % 2) * Mathf.Floor(area.width / 2);
                float w = KeyWidth(keys[i]);
                DrawKeys(new Rect(x, y, w, height), keys[i], pad);
                float left = x + w + Px(7);
                float end = wrap && i % 2 == 0 ? area.center.x - Px(10) : area.xMax;
                float available = Mathf.Max(0, end - left);
                float labelWidth = Width(labels[i], action);
                string text = labelWidth <= available ? labels[i] : theme.Layout.FitSingleLine(labels[i], action, available);
                var rect = new Rect(left, y, Mathf.Min(available, labelWidth), height);
                GUI.Label(rect, text, action);
                if (text != labels[i] && rect.Contains(Event.current.mousePosition)) hint = labels[i];
                x += widths[i] + gap;
            }
            return hint;
        }
    }
}
