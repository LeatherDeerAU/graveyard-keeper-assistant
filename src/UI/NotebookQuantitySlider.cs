using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Keep the gesture separate from the asynchronously refreshed sales quote.
    // Every move is mapped from the pointer, never added to the previous integer.
    public sealed class NotebookQuantitySlider
    {
        const int ControlHint = 138982714;
        int capturedControl;
        float grabOffset;

        public bool IsDragging { get { return capturedControl != 0; } }

        public void Cancel()
        {
            if (capturedControl != 0 && GUIUtility.hotControl == capturedControl)
                GUIUtility.hotControl = 0;
            capturedControl = 0;
        }

        public int Draw(Rect bounds, int value, int maximum, GUIStyle track, GUIStyle thumb, GUIStyle mark = null)
        {
            int id = GUIUtility.GetControlID(ControlHint, FocusType.Passive, bounds);
            var evt = Event.current;
            if (IsDragging && (!GUI.enabled || GUIUtility.hotControl != capturedControl
                || evt.type == EventType.Layout && !Input.GetMouseButton(0)))
                Cancel();

            float width = Mathf.Min(bounds.width, thumb.fixedWidth);
            float travel = Mathf.Max(0, bounds.width - width);
            float start = bounds.x + width * .5f;
            int next = Mathf.Clamp(value, 1, Mathf.Max(1, maximum));
            var handle = Handle(bounds, next, maximum, width, thumb.fixedHeight);
            var type = evt.GetTypeForControl(IsDragging ? capturedControl : id);
            if (type == EventType.MouseDown && evt.button == 0 && GUI.enabled
                && maximum > 1 && bounds.Contains(evt.mousePosition))
            {
                // End text editing once, before capture; never clear focus on a move.
                GUIUtility.keyboardControl = 0;
                capturedControl = GUIUtility.hotControl = id;
                grabOffset = handle.Contains(evt.mousePosition) ? evt.mousePosition.x - handle.center.x : 0;
                next = AtPointer(evt.mousePosition.x - grabOffset, start, travel, maximum);
                evt.Use();
            }
            else if (IsDragging && evt.button == 0
                && (type == EventType.MouseDrag || type == EventType.MouseUp))
            {
                next = AtPointer(evt.mousePosition.x - grabOffset, start, travel, maximum);
                if (type == EventType.MouseUp) Cancel();
                evt.Use();
            }

            if (next != value) GUI.changed = true;
            if (evt.type == EventType.Repaint)
            {
                bool hover = bounds.Contains(evt.mousePosition);
                var line = new Rect(bounds.x, bounds.center.y - track.fixedHeight * .5f, bounds.width, track.fixedHeight);
                track.Draw(line, GUIContent.none, hover, IsDragging, false, false);
                if (mark != null)
                    for (int i = 1; i < 4; i++)
                    {
                        float x = Mathf.RoundToInt(start + travel * i / 4f - mark.fixedWidth * .5f);
                        mark.Draw(new Rect(x, bounds.center.y - mark.fixedHeight * .5f, mark.fixedWidth, mark.fixedHeight),
                            GUIContent.none, false, false, false, false);
                    }
                thumb.Draw(Handle(bounds, next, maximum, width, thumb.fixedHeight),
                    GUIContent.none, hover, IsDragging, false, false);
            }
            return next;
        }

        static int AtPointer(float x, float start, float travel, int maximum)
        {
            if (maximum <= 1 || travel <= 0) return 1;
            return 1 + Mathf.RoundToInt(Mathf.Clamp01((x - start) / travel) * (maximum - 1));
        }

        static Rect Handle(Rect bounds, int value, int maximum, float width, float height)
        {
            float part = maximum > 1 ? Mathf.Clamp01((value - 1f) / (maximum - 1f)) : 0;
            return new Rect(bounds.x + part * (bounds.width - width), bounds.center.y - height * .5f, width, height);
        }
    }
}
