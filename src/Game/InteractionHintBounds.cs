using System.Collections.Generic;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    internal static class InteractionHintBounds
    {
        public static Rect Read(WorldGameObject target, float gap = 0)
        {
            // The existing native widget is sized to the bubble's active content.
            var camera = MainGame.me == null ? null : MainGame.me.gui_cam;
            if (camera == null || target == null) return new Rect();
            var bubble = InteractionBubbleGUI.GetBubble(target.unique_id, false);
            var widget = bubble == null || !bubble.isActiveAndEnabled ? null : bubble.widget;
            return VisibleWidget(camera, widget, gap);
        }

        internal static Rect VisibleWidget(Camera camera, UIWidget widget, float gap)
        {
            if (widget == null || !widget.isActiveAndEnabled || widget.finalAlpha <= .01f) return new Rect();
            return Project(camera, widget.worldCorners, gap);
        }

        public static bool TryPlayerAnchors(out Rect anchors)
        {
            anchors = new Rect();
            var game = MainGame.me;
            var player = game == null ? null : game.player;
            if (player == null || game.world_cam == null) return false;
            var pivot = game.world_cam.WorldToScreenPoint(player.transform.position);
            if (pivot.z <= 0) return false;
            var anchor = player.bubble_pos_tf;
            var hint = anchor == null ? pivot : game.world_cam.WorldToScreenPoint(anchor.position);
            if (hint.z <= 0) hint = pivot;
            anchors = Rect.MinMaxRect(Mathf.Min(pivot.x, hint.x), Screen.height - Mathf.Max(pivot.y, hint.y),
                Mathf.Max(pivot.x, hint.x), Screen.height - Mathf.Min(pivot.y, hint.y));
            return true;
        }

        public static Rect ReadVisibleLabels(WorldGameObject target, List<UILabel> labels)
        {
            var camera = MainGame.me == null ? null : MainGame.me.gui_cam;
            if (camera == null || target == null) return new Rect();
            var bubble = InteractionBubbleGUI.GetBubble(target.unique_id, false);
            if (bubble == null || !bubble.isActiveAndEnabled) return new Rect();

            // Rows have their own bounds, independently of the bubble's sizing widget
            // and the text that is pending in its data container.
            var bounds = new Rect();
            bubble.GetComponentsInChildren(false, labels);
            try
            {
                foreach (var label in labels)
                    if (label != null && label.isActiveAndEnabled && label.finalAlpha > .01f && !string.IsNullOrEmpty(label.text))
                        bounds = Enclose(bounds, Project(camera, label.worldCorners, 0));
                return bounds;
            }
            finally { labels.Clear(); }
        }

        public static Rect Enclose(Rect first, Rect second)
        {
            if (first.width <= 0) return second;
            if (second.width <= 0) return first;
            return Rect.MinMaxRect(Mathf.Min(first.xMin, second.xMin), Mathf.Min(first.yMin, second.yMin),
                Mathf.Max(first.xMax, second.xMax), Mathf.Max(first.yMax, second.yMax));
        }

        static Rect Project(Camera camera, Vector3[] corners, float gap)
        {
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
            foreach (var corner in corners)
            {
                var point = camera.WorldToScreenPoint(corner);
                if (point.z <= 0) return new Rect();
                left = Mathf.Min(left, point.x); right = Mathf.Max(right, point.x);
                float y = Screen.height - point.y;
                top = Mathf.Min(top, y); bottom = Mathf.Max(bottom, y);
            }
            return Rect.MinMaxRect(left - gap, top - gap, right + gap, bottom + gap);
        }

        public static Rect DoorCaption(Vector2 door, Vector2 size, Rect prompt, Rect player, float gap, float margin,
            bool preserveSpeechSpace = false)
        {
            float xMax = Screen.width - size.x - margin;
            float yMax = Screen.height - size.y - margin;
            if (size.x <= 0 || xMax < margin || yMax < margin) return new Rect();
            float x = Mathf.Clamp(door.x - size.x / 2, margin, xMax);
            float top = Mathf.Min(door.y - gap, player.yMin - gap);
            // The pottery refusal takes two native lines above the footprint of E.
            // Keep the notice on the roof throughout the interaction and the fade.
            if (preserveSpeechSpace) top -= Mathf.Max(size.y, Screen.height * (50f / 1080f));
            if (prompt.width > 0) top = Mathf.Min(top, prompt.yMin - gap);
            float above = Mathf.Min(top - size.y, yMax);
            if (above >= margin) return new Rect(x, above, size.x, size.y);
            if (preserveSpeechSpace) return new Rect();

            // At the top edge the nearest free side still leaves the prompt
            // and the player visible. If neither side fits, keep just the pin.
            float left = player.xMin, right = player.xMax;
            if (prompt.width > 0) { left = Mathf.Min(left, prompt.xMin); right = Mathf.Max(right, prompt.xMax); }
            float before = Mathf.Min(left - gap - size.x, xMax);
            float after = Mathf.Max(right + gap, margin);
            if (before < margin && after > xMax) return new Rect();
            x = before >= margin && (after > xMax || x - before <= after - x) ? before : after;
            return new Rect(x, Mathf.Clamp(door.y - size.y / 2, margin, yMax), size.x, size.y);
        }
    }
}
