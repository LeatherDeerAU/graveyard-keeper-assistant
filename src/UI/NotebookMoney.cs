using System;
using System.Globalization;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Localization;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Native coin artwork with notebook text metrics; this helper owns no styles or textures.
    public sealed class NotebookMoney
    {
        public readonly NotebookTheme Owner;
        readonly Func<MoneyCoin, Sprite> sprite;
        readonly Action<Rect, Sprite> draw;
        public NotebookMoney(NotebookTheme theme, Func<MoneyCoin, Sprite> sprite, Action<Rect, Sprite> draw)
        {
            Owner = theme; this.sprite = sprite; this.draw = draw;
        }
        public Rect Label(float? value, string language, GUIStyle style, float width, float iconSize)
        {
            float height = Mathf.Max(style.lineHeight, Owner.Px(iconSize));
            var rect = GUILayoutUtility.GetRect(Owner.Px(width), height, GUILayout.Width(Owner.Px(width)), GUILayout.Height(height));
            if (Event.current.type != EventType.Repaint) return rect;
            long gold, silver, bronze;
            if (!value.HasValue || !KeeperMoney.TryParts(value.Value, out gold, out silver, out bronze))
            {
                GUI.Label(rect, ModText.Get("sales.noData", language), style);
                return rect;
            }
            var amounts = new[] { gold, silver, bronze };
            var icons = new Sprite[3];
            var text = new string[3];
            var widths = new float[3];
            float size = Owner.Px(iconSize), gap = Owner.Px(3), between = Owner.Px(7), total = 0;
            for (int index = 0; index < 3; index++)
            {
                if (amounts[index] == 0 && (index != 2 || gold > 0 || silver > 0)) continue;
                icons[index] = sprite((MoneyCoin)index);
                if (icons[index] == null)
                {
                    GUI.Label(rect, KeeperMoney.Format(value.Value, language), style);
                    return rect;
                }
                text[index] = amounts[index].ToString(CultureInfo.InvariantCulture);
                widths[index] = style.CalcSize(new GUIContent(text[index])).x;
                if (total > 0) total += between;
                total += size + gap + widths[index];
            }
            if (total > rect.width)
            {
                GUI.Label(rect, KeeperMoney.Format(value.Value, language), style);
                return rect;
            }
            float x = style.alignment == TextAnchor.UpperLeft ? rect.xMin : rect.xMax - total;
            var contentRect = new Rect(x, rect.y, total, rect.height);
            for (int index = 0; index < 3; index++)
            {
                if (text[index] == null) continue;
                draw(new Rect(x, rect.center.y - size / 2, size, size), icons[index]);
                x += size + gap;
                GUI.Label(new Rect(x, rect.y, widths[index], rect.height), text[index], style);
                x += widths[index] + between;
            }
            return contentRect;
        }
    }
}
