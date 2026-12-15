using System;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    internal sealed class NpcFinderCard : OverlayPanel
    {
        readonly NpcNavigation navigation;
        NowGameTheme Style { get { return Presentation.Theme.NowGame; } }

        internal NpcFinderCard(OverlayPresentation presentation, NpcNavigation navigation) : base(presentation)
        {
            this.navigation = navigation;
        }

        bool IsMarked(string id) { return navigation != null && navigation.Marked && navigation.IsSelected(id); }

        internal bool DrawDisclosure(string name, bool open, NpcAvailability availability, float width)
        {
            string status = open ? null : availability.Summary(ItemLabels.Language, includeDay: true);
            float inner = Mathf.Max(1f, width - Px(40));
            float nameWidth = Mathf.Ceil(Style.FinderTitle.CalcSize(new GUIContent(name)).x);
            float statusWidth = status == null ? 0 : AvailabilityWidth(availability, status, quietPresent: true);
            bool inline = status == null || nameWidth + Px(8) + statusWidth <= inner;
            float nameHeight = Mathf.Max(Px(20), Mathf.Ceil(Style.FinderTitle.lineHeight));
            float statusHeight = status == null ? 0 : AvailabilityHeight(availability);
            float bodyH = inline ? Mathf.Max(nameHeight, statusHeight) : nameHeight + Px(4) + statusHeight;
            float height = Mathf.Max(Px(32), bodyH + Px(12));
            var rect = GUILayoutUtility.GetRect(0, height, GUILayout.ExpandWidth(true));
            bool clicked = Notebook.Focus(rect, GUI.Button(rect, GUIContent.none, Style.FinderBar));
            if (Event.current.type == EventType.Repaint)
            {
                float top = rect.center.y - bodyH / 2;
                var titleRect = new Rect(rect.x + Px(10), top + (inline ? Mathf.Max(0, (bodyH - nameHeight) / 2) : 0),
                    Mathf.Min(inner, nameWidth), nameHeight);
                GUI.Label(titleRect, Notebook.FitSingleLine(name, Style.FinderTitle, titleRect.width), Style.FinderTitle);
                if (status != null)
                {
                    var badge = inline
                        ? new Rect(titleRect.xMax + Px(8), top + Mathf.Max(0, (bodyH - statusHeight) / 2),
                            Mathf.Max(1f, rect.xMax - Px(28) - (titleRect.xMax + Px(8))), statusHeight)
                        : new Rect(rect.x + Px(10), titleRect.yMax + Px(4), inner, statusHeight);
                    DrawAvailability(badge, availability, status, quietPresent: true);
                }
                GUI.Label(new Rect(rect.xMax - Px(24), rect.y, Px(16), rect.height), NotebookLayout.DisclosureMark(open), Style.CycleText);
            }
            return clicked;
        }

        internal void DrawQuest(string id, string landmark, string usualPlace, bool canOpenMap, Action openMap, float width,
            NpcAvailability availability)
        {
            string language = ItemLabels.Language;
            float innerWidth = Mathf.Max(1f, width - Style.FinderDrawer.padding.horizontal);
            var buttons = CompactActionsWidth(id);
            bool inline = buttons + Px(150) <= innerWidth;
            Notebook.BeginBlock(Style.FinderDrawer);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            DrawStatusLine(availability, availability.Current(language), inline ? innerWidth - buttons - Px(10) : innerWidth);
            if (availability.VisitDay.HasValue)
            {
                GUILayout.Space(Px(4));
                string schedule = CompactSchedule(availability, language);
                DrawScheduleLine(availability.VisitDay.Value, schedule, inline ? innerWidth - buttons - Px(10) : innerWidth);
            }
            if (landmark != null)
            {
                GUILayout.Space(Px(3));
                GUILayout.Label(T("quests.meetingOnMap", usualPlace), Style.Small);
            }
            else if (!availability.AvailableNow && !availability.VisitDay.HasValue && availability.EntranceNotice == null && !string.IsNullOrEmpty(usualPlace))
            {
                GUILayout.Space(Px(3));
                GUILayout.Label(T("quests.finderHint", usualPlace), Style.Small);
            }
            GUILayout.EndVertical();
            if (inline)
            {
                GUILayout.Space(Px(10));
                DrawActions(id, canOpenMap, openMap, buttons, true);
            }
            GUILayout.EndHorizontal();
            if (!inline)
            {
                GUILayout.Space(Px(6));
                DrawActions(id, canOpenMap, openMap, innerWidth);
            }
            Notebook.EndBlock();
        }

        void DrawStatusLine(NpcAvailability availability, string text, float maxWidth)
        {
            float dot = Px(7);
            float inset = dot + Px(7);
            float textWidth = Mathf.Max(1f, maxWidth - inset);
            float h = Mathf.Max(Px(18), Style.NpcStatus.CalcHeight(new GUIContent(text), textWidth));
            var rect = GUILayoutUtility.GetRect(0, h, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(new Rect(rect.x, rect.y + Mathf.Max(0, (Style.NpcStatus.lineHeight - dot) / 2), dot, dot),
                AvailabilityDot(availability));
            GUI.Label(new Rect(rect.x + inset, rect.y, Mathf.Max(1f, rect.width - inset), rect.height), text, Style.NpcStatus);
        }

        void DrawScheduleLine(int visitDay, string text, float maxWidth)
        {
            float icon = Px(20);
            float inset = icon + Px(4);
            float textWidth = Mathf.Max(1f, maxWidth - inset);
            float h = Mathf.Max(icon, Style.FinderSchedule.CalcHeight(new GUIContent(text), textWidth));
            var rect = GUILayoutUtility.GetRect(0, h, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            DrawCycleDayIcon(new Rect(rect.x, rect.center.y - icon / 2, icon, icon), visitDay);
            GUI.Label(new Rect(rect.x + inset, rect.y, Mathf.Max(1f, rect.width - inset), rect.height), text, Style.FinderSchedule);
        }

        static string CompactSchedule(NpcAvailability availability, string language)
        {
            int day = availability.VisitDay.Value;
            string dayText = CalendarKnowledge.Day(day, language);
            string place = CalendarKnowledge.Location(day, language);
            if (availability.DaysUntilVisit == 0) return NpcAvailability.WithPlace(dayText, place);
            return NpcAvailability.WithPlace(NpcAvailability.WithPlace(dayText, availability.RelativeDay(language)), place);
        }

        internal void Draw(string id, NpcAvailability availability, bool canOpenMap, Action openMap)
        {
            string language = ItemLabels.Language;
            string caption = availability.State == NpcAvailabilityState.Present
                ? availability.Place : availability.Summary(language, includeDay: true);
            float buttons = CompactActionsWidth(id);
            Notebook.BeginBlock(Style.NpcCard);
            GUILayout.BeginHorizontal();
            DrawNpcPortrait(id);
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.Label(NPCName(id), Style.EventTitle);
            if (!string.IsNullOrEmpty(caption))
            {
                GUILayout.Space(Px(2));
                if (availability.State == NpcAvailabilityState.Present)
                    GUILayout.Label(caption, Style.Location);
                else
                {
                    float chipH = AvailabilityHeight(availability);
                    var rect = GUILayoutUtility.GetRect(0, chipH, GUILayout.ExpandWidth(true));
                    DrawAvailability(rect, availability, caption, singleLine: true);
                }
            }
            GUILayout.EndVertical();
            GUILayout.Space(Px(8));
            DrawActions(id, canOpenMap, openMap, buttons, true);
            GUILayout.EndHorizontal();
            Notebook.EndBlock();
        }

        internal float CompactActionsWidth(string id = null)
        {
            return ActionWidth("ui.map") + MarkerActionWidth(id) + Px(6);
        }

        float ActionWidth(string key) { return Mathf.Ceil(Style.NpcSecondary.CalcSize(new GUIContent(T(key))).x); }
        bool Moving(string id) { return navigation != null && navigation.Marked && id != null && !navigation.IsSelected(id); }
        float MarkerActionWidth(string id) { return Moving(id) ? ActionWidth("npc.moveMark") + Px(10) : Mathf.Max(ActionWidth("ui.marker"), ActionWidth("ui.unmark")); }

        internal void DrawActions(string id, bool canOpenMap, Action openMap, float compactWidth = 0, bool inline = false)
        {
            bool marked = IsMarked(id);
            var markLabel = new GUIContent(T(marked ? "ui.unmark" : Moving(id) ? "npc.moveMark" : "ui.marker"));
            var mapLabel = new GUIContent(T("ui.map"));
            var control = Style.NpcSecondary;
            float gap = Px(6);
            float height = Px(26);
            float mapLabelWidth = Mathf.Ceil(control.CalcSize(mapLabel).x);
            bool compact = compactWidth > 0;
            float markLabelWidth = compact ? MarkerActionWidth(id) : Mathf.Ceil(control.CalcSize(markLabel).x);
            bool stacked = compact && mapLabelWidth + markLabelWidth + gap > compactWidth;
            float mapHeight = stacked ? Mathf.Max(height, control.CalcHeight(mapLabel, compactWidth)) : height;
            float markHeight = stacked ? Mathf.Max(height, control.CalcHeight(markLabel, compactWidth)) : height;
            var buttons = inline
                ? GUILayoutUtility.GetRect(compactWidth, height, GUILayout.Width(compactWidth), GUILayout.ExpandHeight(true))
                : GUILayoutUtility.GetRect(0, stacked ? mapHeight + gap + markHeight : height, GUILayout.ExpandWidth(true));
            if (inline) buttons.y += Mathf.Max(0, (buttons.height - height) / 2);
            float available = Mathf.Max(0, buttons.width - gap);
            float half = Mathf.Floor(available / 2);
            float mapWidth = compact ? Mathf.Min(available, mapLabelWidth) : half;
            float markWidth = compact ? Mathf.Min(available - mapWidth, markLabelWidth) : available - mapWidth;
            var mapRect = new Rect(buttons.x, buttons.y, stacked ? buttons.width : mapWidth, mapHeight);
            var markRect = stacked ? new Rect(buttons.x, mapRect.yMax + gap, buttons.width, markHeight)
                : new Rect(mapRect.xMax + gap, buttons.y, markWidth, markHeight);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && canOpenMap;
            if (Notebook.Focus(mapRect, GUI.Button(mapRect, mapLabel, control)))
                DeferUiChange(openMap);
            GUI.enabled = enabled && navigation != null;
            if (Notebook.Focus(markRect, GUI.Button(markRect, markLabel, control)))
            {
                if (marked) DeferUiChange(navigation.ClearMark);
                else DeferUiChange(() => navigation.Track(id));
            }
            GUI.enabled = enabled;
        }
    }
}
