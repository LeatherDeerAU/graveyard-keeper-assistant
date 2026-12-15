using UnityEngine;

namespace KeeperAssistantMod.UI
{
    internal static class MapStatusLayout
    {
        public static bool TryPlace(Camera camera, Vector3[] corners, GUIContent label, GUIStyle style,
            float inset, float minimumHeight, out Rect plaque, out Rect text)
        {
            plaque = text = new Rect();
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
            foreach (var corner in corners)
            {
                var point = camera.WorldToScreenPoint(corner);
                left = Mathf.Min(left, point.x); right = Mathf.Max(right, point.x);
                float y = Screen.height - point.y;
                top = Mathf.Min(top, y); bottom = Mathf.Max(bottom, y);
            }
            left = Mathf.Max(0, left); right = Mathf.Min(Screen.width, right);
            top = Mathf.Max(0, top); bottom = Mathf.Min(Screen.height, bottom);
            float availableWidth = right - left - 2 * inset;
            float availableHeight = bottom - top - 2 * inset;
            if (availableWidth <= 2 * inset || availableHeight < minimumHeight) return false;

            float width = Mathf.Min(availableWidth, Mathf.Ceil(style.CalcSize(label).x) + 2 * inset);
            float textWidth = width - 2 * inset;
            float height = Mathf.Clamp(Mathf.Ceil(style.CalcHeight(label, textWidth)) + inset, minimumHeight, availableHeight);
            plaque = new Rect((left + right - width) / 2, top + inset, width, height);
            text = new Rect(plaque.x + inset, plaque.y + inset / 2, textWidth, height - inset);
            return true;
        }
    }
}
