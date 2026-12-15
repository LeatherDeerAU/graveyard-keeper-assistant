using System;
using KeeperAssistantMod.Core;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Tab themes configure these once. Rows own one hit target, not nested buttons.
    public sealed class NotebookNavigationStyle
    {
        public readonly GUIStyle Layout, Background;
        public readonly bool CaptionFirst, HoverAccent;
        public readonly int LineGap, ArrowWidth;
        public NotebookNavigationStyle(GUIStyle layout, GUIStyle background, bool captionFirst,
            int lineGap, int arrowWidth, bool hoverAccent = false)
        {
            Layout = layout; Background = background; CaptionFirst = captionFirst;
            LineGap = lineGap; ArrowWidth = arrowWidth; HoverAccent = hoverAccent;
        }
    }
    public sealed class NotebookItemStyle
    {
        public readonly GUIStyle Layout, Background;
        public readonly bool Inline, Compact;
        public readonly int IndicatorWidth, CountWidth, CountGap, TrailingInset, IconSize;
        public NotebookItemStyle(GUIStyle layout, GUIStyle background, bool inline = false, int indicatorWidth = 16,
            bool compact = false, int countWidth = 65, int countGap = 8, int trailingInset = 0, int iconSize = 44)
        {
            Layout = layout; Background = background; Inline = inline; IndicatorWidth = indicatorWidth; Compact = compact;
            CountWidth = countWidth; CountGap = countGap; TrailingInset = trailingInset; IconSize = iconSize;
        }
    }

    // Composition only: no quests, inventory reads, navigation or saved state.
    public sealed class NotebookLayout
    {
        internal const float NpcPortraitSize = 36;
        const int ItemIconGap = 8;
        public static string DisclosureMark(bool expanded) { return expanded ? "▾" : "▸"; }
        readonly NotebookTheme theme;
        public NotebookLayout(NotebookTheme theme) { this.theme = theme; }
        internal NotebookCursor Cursor;
        internal int focusRows;
        internal bool keepFocus;
        internal Rect focusRect;

        internal bool Focus(Rect rect, bool clicked)
        {
            if (Cursor == null || !Cursor.Active || !GUI.enabled) return clicked;
            var phase = Event.current.type;
            if (phase != EventType.Layout && phase != EventType.Repaint || focusRows++ != Cursor.Index) return clicked;
            if (phase == EventType.Layout) return clicked || Cursor.Submit;
            focusRect = rect;
            float line = Mathf.Max(1, Px(2));
            var color = NotebookPalette.ButtonHover;
            Fill(new Rect(rect.x, rect.y, rect.width, line), color);
            Fill(new Rect(rect.x, rect.yMax - line, rect.width, line), color);
            Fill(new Rect(rect.x, rect.y, line, rect.height), color);
            Fill(new Rect(rect.xMax - line, rect.y, line, rect.height), color);
            return clicked;
        }
        internal bool Button(GUIContent label, GUIStyle style, params GUILayoutOption[] options)
        {
            bool clicked = GUILayout.Button(label, style, options);
            return Focus(GUILayoutUtility.GetLastRect(), clicked);
        }
        internal bool Button(string label, GUIStyle style, params GUILayoutOption[] options)
        {
            bool clicked = GUILayout.Button(label, style, options);
            return Focus(GUILayoutUtility.GetLastRect(), clicked);
        }
        float Px(float value) { return theme.Px(value); }
        public void BeginBlock(GUIStyle style)
        {
            GUILayout.BeginVertical(style, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
        }
        public void EndBlock() { GUILayout.EndVertical(); }
        public void Section(string label, GUIStyle ribbon)
        {
            BeginBlock(ribbon);
            GUILayout.Label(label, theme.Section);
            EndBlock();
        }
        public void SectionHeading(string label, string count, GUIStyle countStyle, NotebookItemStyle row)
        {
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(label, theme.Title, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            if (count != null)
            {
                GUILayout.Label(count, countStyle, GUILayout.Width(Px(row.CountWidth)));
                GUILayout.Space(Px(row.CountGap + row.IndicatorWidth + row.TrailingInset));
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
            Rule();
            GUILayout.Space(Px(4));
        }
        // Quiet section heading with a rule; optional disclosure owns the whole row.
        public bool RuledHeading(string label, GUIStyle style, Texture2D rule, string disclosure = null, GUIStyle disclosureStyle = null, bool actionOnly = false)
        {
            var rect = GUILayoutUtility.GetRect(0, Px(24), GUILayout.ExpandWidth(true));
            var actionStyle = disclosureStyle ?? theme.Arrow;
            float actionWidth = disclosure == null ? 0 : Mathf.Min(rect.width * .6f, Mathf.Max(Px(24), actionStyle.CalcSize(new GUIContent(disclosure)).x));
            var actionRect = new Rect(rect.xMax - actionWidth, rect.y, actionWidth, rect.height);
            bool clicked = disclosure != null && GUI.Button(actionOnly ? actionRect : rect, GUIContent.none, GUIStyle.none);
            float trailing = disclosure == null ? 0 : actionWidth + Px(12);
            string fitted = FitSingleLine(label, style, Mathf.Max(0, rect.width - trailing));
            float width = style.CalcSize(new GUIContent(fitted)).x;
            GUI.Label(new Rect(rect.x, rect.y, rect.width - trailing, rect.height), fitted, style);
            float start = rect.x + width + Px(16), end = rect.xMax - trailing;
            if (Event.current.type == EventType.Repaint && end > start)
                GUI.DrawTexture(new Rect(start, Mathf.Round(rect.center.y), end - start, Mathf.Max(1, Px(1))), rule);
            if (disclosure != null) GUI.Label(actionRect, disclosure, actionStyle);
            return disclosure == null ? clicked : Focus(rect, clicked);
        }
        // List artwork stays centered; list quality marks belong to the title.
        public void DrawItemIcon(Rect icon, Action<Rect, string> drawIcon, string item)
        {
            if (Event.current.type != EventType.Repaint) return;
            var art = new Rect(icon.x + Px(6), icon.y + Px(6), icon.width - Px(12), icon.height - Px(12));
            drawIcon(art, item);
        }
        public void DrawItemSlot(Rect slot, ItemBrowserTheme style, Action<Rect, string> drawIcon,
            Action<Rect, int> drawQuality, string item, ItemQualities qualities, bool hovered)
        {
            if (Event.current.type != EventType.Repaint) return;
            style.IconSlot.Draw(slot, GUIContent.none, hovered, false, false, false);
            GUI.Box(new Rect(slot.x + Px(5), slot.y + Px(5), slot.width - Px(10), slot.height - Px(10)),
                GUIContent.none, style.IconSlotInset);
            drawIcon(new Rect(slot.x + Px(8), slot.y + Px(8), slot.width - Px(16), slot.height - Px(16)), item);
            DrawQualityMarks(new Rect(slot.x + Px(4), slot.y + Px(2), slot.width - Px(8), Px(13)),
                drawQuality, qualities, 10, 13, false);
        }
        void DrawQualityMarks(Rect rect, Action<Rect, int> drawQuality, ItemQualities qualities, float width, float height, bool alignRight)
        {
            int count = 0;
            for (int quality = 1; quality <= 3; quality++)
                if (qualities.Contains(quality)) count++;
            float x = alignRight ? rect.xMax - Px(count * width) : rect.x;
            for (int quality = 1; quality <= 3; quality++)
                if (qualities.Contains(quality))
                {
                    drawQuality(new Rect(x, rect.y, Px(width), Px(height)), quality);
                    x += Px(width);
                }
        }
        public string FitSingleLine(string label, GUIStyle style, float width)
        {
            if (style.CalcSize(new GUIContent(label)).x <= width) return label;
            const string ellipsis = "…";
            int low = 0, high = label.Length;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (style.CalcSize(new GUIContent(label.Substring(0, middle) + ellipsis)).x <= width) low = middle;
                else high = middle - 1;
            }
            return label.Substring(0, low) + ellipsis;
        }
        public bool ActionLink(string label) { return Button(label, theme.Link); }
        public bool SecondaryLink(string label) { return Button(label, theme.Secondary); }
        public string SearchField(string control, string value, string placeholder)
        {
            GUI.SetNextControlName(control);
            string next = GUILayout.TextField(value ?? "", 100, theme.Search,
                GUILayout.MinHeight(Px(35)), GUILayout.MinWidth(Px(80)));
            if (string.IsNullOrEmpty(next) && Event.current.type == EventType.Repaint && string.IsNullOrEmpty(Input.compositionString))
            {
                var rect = GUILayoutUtility.GetLastRect();
                rect.x += Px(14);
                rect.width -= Px(25);
                GUI.Label(rect, placeholder, theme.Placeholder);
            }
            return next;
        }
        public bool NavigationRow(string title, string caption, NotebookNavigationStyle style, GUIStyle captionStyle = null,
            System.Action<Rect> drawLeading = null, GUIStyle titleStyle = null, System.Action<Rect> drawBadge = null, float badgeHeight = 0)
        {
            BeginBlock(style.Layout);
            GUILayout.BeginHorizontal();
            Rect leading = new Rect();
            if (drawLeading != null)
            {
                float size = Px(NpcPortraitSize);
                leading = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
                GUILayout.Space(Px(10));
            }
            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
            bool hasCaption = !string.IsNullOrEmpty(caption);
            bool hasBadge = drawBadge != null && badgeHeight > 0;
            bool captionFirst = hasCaption && style.CaptionFirst;
            var first = new GUIContent(captionFirst ? caption : title);
            var second = new GUIContent(captionFirst ? title : caption);
            var firstStyle = captionFirst ? captionStyle ?? theme.Owner : titleStyle ?? theme.Title;
            var secondStyle = captionFirst ? titleStyle ?? theme.Title : captionStyle ?? theme.Owner;
            var firstRect = GUILayoutUtility.GetRect(first, firstStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            Rect secondRect = new Rect();
            if (hasCaption)
            {
                GUILayout.Space(Px(style.LineGap));
                secondRect = GUILayoutUtility.GetRect(second, secondStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            }
            Rect badgeRect = new Rect();
            if (hasBadge)
            {
                GUILayout.Space(Px(4));
                badgeRect = GUILayoutUtility.GetRect(0, badgeHeight, GUILayout.ExpandWidth(true), GUILayout.Height(badgeHeight));
            }
            GUILayout.EndVertical();
            GUILayout.Space(Px(12));
            var arrow = GUILayoutUtility.GetRect(Px(style.ArrowWidth), Px(24), GUILayout.Width(Px(style.ArrowWidth)), GUILayout.Height(Px(24)));
            GUILayout.EndHorizontal();
            EndBlock();
            var rect = GUILayoutUtility.GetLastRect();
            bool clicked = GUI.Button(rect, GUIContent.none, style.Background);
            arrow.y = rect.center.y - arrow.height / 2;
            if (style.HoverAccent && Event.current.type == EventType.Repaint && rect.Contains(Event.current.mousePosition))
                Fill(new Rect(rect.x, rect.y + Px(8), Px(2), rect.height - Px(16)), NotebookPalette.Amber);
            if (drawLeading != null && Event.current.type == EventType.Repaint)
            {
                leading.y = rect.center.y - leading.height / 2;
                drawLeading(leading);
            }
            if (!hasCaption && !hasBadge) firstRect.y = rect.center.y - firstRect.height / 2;
            GUI.Label(firstRect, first, firstStyle);
            if (hasCaption) GUI.Label(secondRect, second, secondStyle);
            if (hasBadge && Event.current.type == EventType.Repaint) drawBadge(badgeRect);
            GUI.Label(arrow, "›", theme.Arrow);
            return Focus(rect, clicked);
        }
        // The caller draws the game's icon in iconRect; this component knows no item IDs.
        public bool ItemLink(string title, string detail, string count, NotebookItemStyle style, out Rect iconRect,
            string indicator = "›", bool interactive = true, ItemQualities qualities = default(ItemQualities),
            Action<Rect, int> drawQuality = null, bool centerTextBlock = false, GUIStyle indicatorStyle = null,
            GUIStyle detailStyle = null, GUIStyle titleStyle = null, string location = null, GUIStyle countStyle = null)
        {
            BeginBlock(style.Layout);
            GUILayout.BeginHorizontal();
            iconRect = new Rect();
            if (!style.Inline)
            {
                iconRect = IconRect(style.IconSize);
                GUILayout.Space(Px(ItemIconGap));
            }
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            // A recipe requirement is read as one phrase; inventory keeps its count column.
            var label = new GUIContent(style.Compact ? title + (count == null ? "" : " ×\u00a0" + count)
                + (string.IsNullOrEmpty(indicator) ? "" : "  " + indicator) : title);
            // A single allocation owns title + badges. Reserve badge width before
            // fitting text, so even a long title cannot clip the quality marks.
            bool listTitle = drawQuality != null;
            var plainTitleStyle = titleStyle ?? theme.Title;
            var labelRect = listTitle
                ? GUILayoutUtility.GetRect(0, theme.TitleSingleLine.CalcSize(label).y, GUILayout.ExpandWidth(true))
                : GUILayoutUtility.GetRect(label, plainTitleStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            Rect detailRect = new Rect(), locationRect = new Rect();
            if (detail != null)
            {
                GUILayout.Space(Px(centerTextBlock ? 2 : 5));
                detailRect = GUILayoutUtility.GetRect(new GUIContent(detail), detailStyle ?? theme.Meta, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            }
            if (location != null)
            {
                GUILayout.Space(Px(2));
                locationRect = GUILayoutUtility.GetRect(new GUIContent(location), theme.Meta, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            }
            GUILayout.EndVertical();
            GUILayout.Space(Px(8));
            if (style.Inline)
            {
                iconRect = IconRect(style.IconSize);
                GUILayout.Space(Px(ItemIconGap));
            }
            Rect countRect = new Rect();
            if (count != null && !style.Compact)
            {
                var value = new GUIContent(count);
                float width = style.CountWidth > 0 ? Px(style.CountWidth) :
                    Mathf.Min(Px(120), Mathf.Ceil((countStyle ?? theme.Count).CalcSize(value).x));
                countRect = GUILayoutUtility.GetRect(value, countStyle ?? theme.Count,
                    GUILayout.Width(width), GUILayout.MinHeight(Px(32)), GUILayout.ExpandHeight(false));
                GUILayout.Space(Px(style.CountGap));
            }
            var arrow = style.Compact ? new Rect() : GUILayoutUtility.GetRect(Px(style.IndicatorWidth), Px(32), GUILayout.Width(Px(style.IndicatorWidth)), GUILayout.Height(Px(32)));
            if (!style.Compact && style.TrailingInset > 0) GUILayout.Space(Px(style.TrailingInset));
            GUILayout.EndHorizontal();
            EndBlock();
            var rect = GUILayoutUtility.GetLastRect();
            bool clicked = interactive && GUI.Button(rect, GUIContent.none, style.Background);
            if (!interactive) GUI.Box(rect, GUIContent.none, style.Background);
            if (centerTextBlock && detail != null)
            {
                float bottom = location == null ? detailRect.yMax : locationRect.yMax;
                float offset = Mathf.Round(rect.center.y - (labelRect.yMin + bottom) / 2);
                locationRect.y += offset;
                labelRect.y += offset;
                detailRect.y += offset;
            }
            if (detail == null) labelRect.y = rect.center.y - labelRect.height / 2;
            float countCenter = centerTextBlock ? labelRect.center.y : rect.center.y;
            arrow.y = countCenter - arrow.height / 2;
            iconRect.y = rect.center.y - iconRect.height / 2;
            if (count != null && !style.Compact) countRect.y = countCenter - countRect.height / 2;
            if (listTitle)
            {
                int qualityCount = 0;
                for (int quality = 1; quality <= 3; quality++)
                    if (qualities.Contains(quality)) qualityCount++;
                float badgeWidth = Px(20) * qualityCount;
                float gap = qualityCount == 0 ? 0 : Px(7);
                var textRect = new Rect(labelRect.x, labelRect.y,
                    Mathf.Max(0, labelRect.width - badgeWidth - gap), labelRect.height);
                string displayed = FitSingleLine(title, theme.TitleSingleLine, textRect.width);
                GUI.Label(textRect, displayed, theme.TitleSingleLine);
                float badgeX = textRect.x + theme.TitleSingleLine.CalcSize(new GUIContent(displayed)).x + gap;
                DrawQualityMarks(new Rect(badgeX, labelRect.center.y - Px(10), badgeWidth, Px(20)),
                    drawQuality, qualities, 20, 20, false);
            }
            else GUI.Label(labelRect, label, plainTitleStyle);
            if (detail != null) GUI.Label(detailRect, detail, detailStyle ?? theme.Meta);
            if (location != null) GUI.Label(locationRect, location, theme.Meta);
            if (count != null && !style.Compact) GUI.Label(countRect, count, countStyle ?? theme.Count);
            if (!style.Compact) GUI.Label(arrow, indicator, indicatorStyle ?? theme.Arrow);
            return interactive ? Focus(rect, clicked) : clicked;
        }
        Rect IconRect(int size)
        {
            return GUILayoutUtility.GetRect(Px(size), Px(size), GUILayout.Width(Px(size)), GUILayout.Height(Px(size)));
        }
        public void ShadowLabel(string value, GUIStyle style, GUIStyle shadowStyle)
        {
            var content = new GUIContent(value);
            var rect = GUILayoutUtility.GetRect(content, style, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            GUI.Label(new Rect(rect.x + Px(1), rect.y + Px(1), rect.width, rect.height), content, shadowStyle);
            GUI.Label(rect, content, style);
        }
        public void TreeConnector(float x, float y, Rect child, Texture2D ink)
        {
            if (Event.current.type != EventType.Repaint) return;
            float thickness = Mathf.Max(1, Px(1));
            float center = Mathf.Round(child.center.y);
            x = Mathf.Round(x);
            GUI.DrawTexture(new Rect(x, y, thickness, Mathf.Max(thickness, center - y)), ink);
            GUI.DrawTexture(new Rect(x, center, Mathf.Max(thickness, child.x - Px(3) - x), thickness), ink);
        }
        public void Rule(bool embossed = false)
        {
            var rect = GUILayoutUtility.GetRect(1, Px(embossed ? 2 : 1), GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            Fill(rect, embossed ? NotebookPalette.RuleDark : NotebookPalette.SteelEdge);
            if (!embossed) return;
            rect.y += Px(1); rect.height = Px(1);
            Fill(rect, NotebookPalette.RuleLight);
        }
        static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
