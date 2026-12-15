using System;
using System.Linq;
using KeeperAssistantMod.Core;
using UnityEngine;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Game;

namespace KeeperAssistantMod.Features.Now
{
    public sealed class NowPanel : OverlayPanel
    {
        readonly NpcNavigation navigation;
        readonly NpcNavigationOverlay navigationOverlay;
        readonly NpcFinderCard finder;
        bool focusCalendarVisitor;
        int? previewDay;
        int lastWeekday = -1;
        string npcQuery = "";
        string previewNpc;
        void InspectNpc(string id, string visitor)
        {
            previewNpc = id;
            npcQuery = "";
            focusCalendarVisitor = id == visitor;
        }
        string[] npcIds = new string[0];
        NowGameTheme Style { get { return Presentation.Theme.NowGame; } }
        internal NowPanel(OverlayPresentation presentation,
            NpcNavigation navigation, NpcNavigationOverlay navigationOverlay) : base(presentation)
        {
            this.navigation = navigation;
            this.navigationOverlay = navigationOverlay;
            finder = new NpcFinderCard(presentation, navigation);
        }
        public void Render(IGameSnapshotView s, float viewportWidth, Action drawGoals = null, bool hasActiveGoal = false)
        {
            if (lastWeekday != s.Weekday)
            {
                lastWeekday = s.Weekday;
                previewDay = null;
            }
            Notebook.BeginBlock(Style.Page);
            string visitor = NpcLocations.CanonicalId(CalendarKnowledge.Visitor(s.Weekday));
            DrawCalendar(s, visitor, viewportWidth);
            if (drawGoals != null) drawGoals();
            DrawNpcNavigation(visitor, s.Weekday, s.Language);
            Notebook.EndBlock();
            GUILayout.FlexibleSpace();
        }
        void DrawNpcNavigation(string visitor, int weekday, string language)
        {
            GUILayout.Space(Px(20));
            var inspected = previewNpc ?? navigation.TargetId;
            bool hasTarget = inspected != null && inspected != visitor;
            GUILayout.BeginHorizontal();
            Notebook.RuledHeading(T("npc.section"), Style.PinnedHeading, Style.PinnedRule);
            if (navigation.Marked && navigation.TargetId != null)
            {
                string caption = T("npc.markHere", NPCName(navigation.TargetId));
                float limit = Px(Presentation.NotebookWidth * .55f);
                string display = Notebook.FitSingleLine(caption, Presentation.Theme.Notebook.Body, limit);
                GUILayout.Space(Px(9));
                float captionWidth = Mathf.Min(limit, Mathf.Ceil(Presentation.Theme.Notebook.Body.CalcSize(new GUIContent(display)).x) + Px(2));
                GUILayout.Label(display, Presentation.Theme.Notebook.Body, GUILayout.Width(captionWidth));
                if (caption != display && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) HoverHint = caption;
            }
            GUILayout.EndHorizontal();
            string query = Notebook.SearchField("npcSearch", npcQuery, T("npc.search"));
            if (query != npcQuery) DeferUiChange(() => npcQuery = query);
            if (string.IsNullOrWhiteSpace(npcQuery))
            {
                if (hasTarget)
                {
                    GUILayout.Space(Px(6));
                    string target = inspected;
                    finder.Draw(target, NpcPresence.Read(target, weekday), navigationOverlay.CanOpenMap,
                        () => navigationOverlay.OpenMap(target));
                }
                return;
            }
            if (Event.current.type == EventType.Layout)
                npcIds = navigation.KnownIds().Distinct().Where(id => MatchesNpc(NPCName(id), npcQuery)).OrderBy(NPCName).ToArray();
            GUILayout.Space(Px(8));
            if (npcIds.Length == 0) GUILayout.Label(T(npcQuery.Trim().Length == 0 ? "npc.none" : "npc.noMatches"), Style.Small);
            if (npcIds.Length == 0) return;
            bool first = true;
            foreach (string id in npcIds)
            {
                if (!first) GUILayout.Space(Px(5));
                first = false;
                Notebook.BeginBlock(Style.NpcCard);
                GUILayout.BeginHorizontal();
                float rowH = Mathf.Max(Style.NpcPortraitSize, Px(44));
                var row = GUILayoutUtility.GetRect(0, rowH, GUILayout.ExpandWidth(true));
                if (Notebook.Focus(row, GUI.Button(row, GUIContent.none, Style.NpcRowHit)))
                {
                    string selected = id;
                    DeferUiChange(() =>
                    {
                        InspectNpc(selected, visitor);
                    });
                }
                if (Event.current.type == EventType.Repaint)
                {
                    DrawPortrait(row, id, 0);
                    var availability = NpcPresence.Read(id, weekday);
                    bool plainPresent = availability.State == NpcAvailabilityState.Present;
                    string caption = plainPresent ? availability.Place : availability.Summary(language, includeDay: true);
                    float offset = Style.NpcTextOffset;
                    float titleHeight = Style.EventTitle.lineHeight + Px(1);
                    float subHeight = string.IsNullOrEmpty(caption) ? 0
                        : plainPresent ? Px(16) : AvailabilityHeight(availability);
                    float totalH = titleHeight + (subHeight > 0 ? Px(2) + subHeight : 0);
                    float availW = Mathf.Max(1f, row.width - offset - Px(4));
                    var title = new Rect(row.x + offset, row.center.y - totalH / 2, availW, titleHeight);
                    GUI.Label(title, Notebook.FitSingleLine(NPCName(id), Style.EventTitle, title.width), Style.EventTitle);
                    if (!string.IsNullOrEmpty(caption))
                    {
                        var subRect = new Rect(title.x, title.yMax + Px(2), availW, subHeight);
                        if (plainPresent) GUI.Label(subRect, Notebook.FitSingleLine(caption, Style.Location, subRect.width), Style.Location);
                        else DrawAvailability(subRect, availability, caption, singleLine: true);
                    }
                }
                GUILayout.Space(Px(8));
                string target = id;
                finder.DrawActions(target, navigationOverlay.CanOpenMap, () => navigationOverlay.OpenMap(target),
                    finder.CompactActionsWidth(target), true);
                GUILayout.EndHorizontal();
                Notebook.EndBlock();
            }
        }
        void DrawPortrait(Rect row, string id, float inset)
        {
            var portrait = Presentation.Icons.NpcPortrait(id);
            float size = Style.NpcPortraitSize;
            if (portrait != null)
                DrawSprite(new Rect(row.x + inset, row.center.y - size / 2, size, size), portrait);
        }
        void DrawCalendar(IGameSnapshotView s, string visitor, float viewportWidth)
        {
            Notebook.BeginBlock(Style.Calendar);
            GUILayout.BeginHorizontal();
            var sprite = Presentation.Icons.CycleDaySprite(s.Weekday);
            if (sprite != null)
            {
                DrawSprite(GUILayoutUtility.GetRect(Px(40), Px(40), GUILayout.Width(Px(40)), GUILayout.Height(Px(40))), sprite);
                GUILayout.Space(Px(8));
            }
            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
            Notebook.ShadowLabel(T("now.day", s.Day, s.DayName) + " · " + PhaseName(s.Phase), Style.Date, Style.Shadow);

            if (CalendarKnowledge.SermonDay(s.Weekday))
            {
                GUILayout.Space(Px(2));
                GUILayout.Label("★ " + T("now.sermon"), Style.CalendarEvent);
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(10));
            DrawCycle(s.Weekday, s.Language);
            GUILayout.Space(Px(8));
            var divider = GUILayoutUtility.GetRect(0, Mathf.Max(1, Px(1)), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(divider, Style.PinnedRule);
            GUILayout.Space(Px(8));
            int shownDay = previewDay ?? s.Weekday;
            string shownVisitor = NpcLocations.CanonicalId(CalendarKnowledge.Visitor(shownDay));
            DrawCalendarGuest(shownVisitor, NpcPresence.Read(shownVisitor, s.Weekday), s.Language, viewportWidth);
            Notebook.EndBlock();
            if (focusCalendarVisitor && Event.current.type == EventType.Repaint)
            {
                GUI.ScrollTo(GUILayoutUtility.GetLastRect());
                focusCalendarVisitor = false;
            }
        }
        void DrawCycle(int weekday, string language)
        {
            var tray = GUILayoutUtility.GetRect(0, Px(60), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) GUI.Box(tray, GUIContent.none, Style.CycleTray);
            float padX = Px(6);
            float padY = Px(5);
            float gap = Px(4);
            float innerW = Mathf.Max(1f, tray.width - padX * 2);
            float cellW = (innerW - gap * 5) / 6;
            float cellH = Mathf.Max(1f, tray.height - padY * 2);
            int activeDay = previewDay ?? weekday;
            for (int offset = 0; offset < 6; offset++)
            {
                int day = CalendarKnowledge.Normalize(weekday + offset);
                bool selected = day == activeDay;
                var cell = new Rect(tray.x + padX + offset * (cellW + gap), tray.y + padY, cellW, cellH);
                if (Notebook.Focus(cell, GUI.Button(cell, GUIContent.none, selected ? Style.CycleToday : Style.CycleCell)))
                {
                    int clickedDay = day;
                    DeferUiChange(() => previewDay = (clickedDay == weekday || previewDay == clickedDay) ? (int?)null : clickedDay);
                }
                if (Event.current.type != EventType.Repaint) continue;
                bool hovered = cell.Contains(Event.current.mousePosition);
                float size = Px(30);
                var sprite = Presentation.Icons.CycleDaySprite(day);
                var prevColor = GUI.color;
                if (!selected && !hovered) GUI.color = new Color(1f, 1f, 1f, .70f);
                if (sprite != null)
                    DrawSprite(new Rect(cell.center.x - size / 2, cell.y + Px(2), size, size), sprite);
                else GUI.Label(new Rect(cell.x, cell.y + Px(2), cell.width, size),
                    Notebook.FitSingleLine(CalendarKnowledge.Day(day, language), Style.CycleText, cell.width), Style.CycleText);
                GUI.color = prevColor;
                string caption = offset < 2 ? T(offset == 0 ? "npc.visitToday" : "npc.visitTomorrow") : "+" + offset;
                GUI.Label(new Rect(cell.x, cell.y + Px(32), cell.width, Px(16)), caption, selected ? Style.CycleTextToday : Style.CycleText);
                if (hovered)
                {
                    HoverHint = CalendarKnowledge.Day(day, language) + " · " +
                        NPCName(NpcLocations.CanonicalId(CalendarKnowledge.Visitor(day))) + " (" + CalendarKnowledge.Location(day, language) + ")";
                    if (CalendarKnowledge.SermonDay(day)) HoverHint += "\n" + T("now.sermon");
                }
            }
        }
        void DrawCalendarGuest(string visitor, NpcAvailability availability, string language, float viewportWidth)
        {
            var name = new GUIContent(NPCName(visitor));
            string status = availability.DaysUntilVisit == 0
                ? NpcAvailability.WithPlace(availability.Current(language, includePlace: false), availability.Location(language))
                : NpcAvailability.WithPlace(availability.RelativeDay(language), CalendarKnowledge.Location(availability.VisitDay.Value, language));
            var scrollbar = GUI.skin.verticalScrollbar;
            float portraitInset = Style.NpcPortraitSize + Px(6);
            float remainingWidth = Mathf.Max(1, viewportWidth - Style.Calendar.padding.horizontal -
                Style.Page.padding.horizontal - portraitInset - scrollbar.fixedWidth - scrollbar.margin.left);
            float chipW = AvailabilityWidth(availability, status, showIcon: false);
            float chipH = AvailabilityHeight(availability);
            float labelWidth = Mathf.Max(Style.EventTitle.CalcSize(name).x, chipW);
            float actionsWidth = finder.CompactActionsWidth(visitor);
            bool inline = labelWidth + Px(12) + actionsWidth <= remainingWidth;
            bool canOpenMap = navigationOverlay.CanOpenMap;
            Action openMap = () => navigationOverlay.OpenMap(visitor);

            GUILayout.BeginHorizontal();
            DrawNpcPortrait(visitor);
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.Label(name, Style.EventTitle);
            GUILayout.Space(Px(2));
            var chipRect = GUILayoutUtility.GetRect(0, chipH, GUILayout.ExpandWidth(true));
            DrawAvailability(chipRect, availability, status, singleLine: true, showIcon: false);
            if (!inline)
            {
                GUILayout.Space(Px(8));
                finder.DrawActions(visitor, canOpenMap, openMap, remainingWidth);
            }
            GUILayout.EndVertical();
            if (inline)
            {
                GUILayout.Space(Px(12));
                finder.DrawActions(visitor, canOpenMap, openMap, actionsWidth, inline: true);
            }
            GUILayout.EndHorizontal();
        }
    }
}
