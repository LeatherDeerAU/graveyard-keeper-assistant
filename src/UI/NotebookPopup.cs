using UnityEngine;

namespace KeeperAssistantMod.UI
{
    public static class NotebookPopup
    {
        public static Rect Place(Rect anchor, Rect viewport, float width, float height, float gap)
        {
            width = Mathf.Min(width, viewport.width);
            float below = Mathf.Max(0, viewport.yMax - anchor.yMax - gap);
            float above = Mathf.Max(0, anchor.y - viewport.y - gap);
            bool opensBelow = below >= height || below >= above;
            height = Mathf.Min(height, opensBelow ? below : above);
            return new Rect(Mathf.Clamp(anchor.x, viewport.x, viewport.xMax - width),
                opensBelow ? anchor.yMax + gap : anchor.y - gap - height, width, height);
        }

        // Background layout/painting continues, but pointer and keyboard events
        // reach only the popup. The caller restores the event in a finally block.
        public static bool MaskInput()
        {
            var e = Event.current;
            if (e.type == EventType.Layout || e.type == EventType.Repaint || e.type == EventType.Used)
                return false;
            e.type = EventType.Ignore;
            return true;
        }

        public static bool Dismissed(Rect bounds)
        {
            var e = Event.current;
            return e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape
                || (e.type == EventType.MouseDown || e.type == EventType.ScrollWheel) && !bounds.Contains(e.mousePosition);
        }
    }

    // Captured once per opening while the notebook itself can keep resizing.
    internal sealed class ScaleMenuLayout
    {
        public readonly float Scale;
        public Rect Bounds;
        public readonly Rect Title, Minus, Value, Plus, Reset, Apply;
        public readonly Rect Divider, HudTitle, Visible, Collected, Highlight, HudScale, Opacity, Position, Report, About;
        const int Width = 312, Height = 448;
        public ScaleMenuLayout(Rect notebook, Rect viewport, float scale)
        {
            Scale = Mathf.Min(scale, Mathf.Min(viewport.width / Width, viewport.height / Height));
            float width = Px(Width), height = Px(Height);
            Bounds = new Rect(Mathf.Clamp(notebook.xMax - width - Px(20), viewport.x, viewport.xMax - width),
                Mathf.Clamp(notebook.y + Px(49), viewport.y, viewport.yMax - height), width, height);
            Title = Row(10, 24);
            Minus = new Rect(Px(14), Px(40), Px(36), Px(32));
            Value = new Rect(Px(56), Px(40), Px(200), Px(32));
            Plus = new Rect(Px(262), Px(40), Px(36), Px(32));
            Reset = new Rect(Px(14), Px(80), Px(106), Px(30));
            Apply = new Rect(Px(126), Px(80), Px(172), Px(30));
            Divider = Row(123, 1);
            HudTitle = Row(135, 22);
            Visible = Row(161, 26);
            Collected = Row(192, 26);
            Highlight = Row(223, 26);
            HudScale = Row(260, 28);
            Opacity = Row(294, 28);
            Position = Row(332, 28);
            Report = Row(370, 28);
            About = Row(406, 28);
        }
        internal Rect Row(int y, int height)
        {
            return new Rect(Px(14), Px(y), Px(Width - 28), Mathf.Max(1, Px(height)));
        }
        float Px(float value) { return Mathf.Round(value * Scale); }
    }
}
