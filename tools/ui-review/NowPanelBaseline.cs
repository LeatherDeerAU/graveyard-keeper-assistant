using System.Linq;
using KeeperAssistantMod.Core;
using UnityEngine;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Features.Quests;

namespace KeeperAssistantMod.Features.Now
{
    // Baseline: exact accepted Now layout captured on 2026-11-02.
    public sealed class NowPanelBaseline : OverlayPanel
    {
        readonly INowPanelState state;
        readonly QuestGuideService quests;
        NowGameTheme Style { get { return Presentation.Theme.NowGame; } }
        public NowPanelBaseline(OverlayPresentation presentation, INowPanelState state, QuestGuideService quests) : base(presentation)
        {
            this.state = state;
            this.quests = quests;
        }
        public void Render(IGameSnapshotView s)
        {
            Notebook.BeginBlock(Style.Page);
            DrawCalendar(s);
            GUILayout.Space(Px(22));
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("now.pinned"), Style.PinnedHeading, GUILayout.ExpandWidth(false));
            GUILayout.Space(Px(12));
            var rule = GUILayoutUtility.GetRect(0, Px(18), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(new Rect(rule.x, Mathf.Round(rule.center.y), rule.width, Mathf.Max(1, Px(1))), Style.PinnedRule);
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(8));
            var pinned = s.Tasks.Where(t => t.state == "Visible" && state.IsFavorite(t.id))
                .OrderBy(t => state.FavoriteOrder(t.id)).ToList();
            foreach (var task in pinned)
            {
                if (Notebook.NavigationRow(quests.CurrentTaskTitle(task, s), NPCName(task.npc), Style.TaskRow))
                    DeferUiChange(() => state.OpenTask(task));
                GUILayout.Space(Px(6));
            }
            if (pinned.Count == 0 && GUILayout.Button(T("now.pin"), Style.Action))
                DeferUiChange(state.BrowseTasks);
            Notebook.EndBlock();
        }
        void DrawCalendar(IGameSnapshotView s)
        {
            Notebook.BeginBlock(Style.Calendar);
            GUILayout.BeginHorizontal();
            var gui = GUIElements.me;
            var hud = gui == null ? null : gui.hud;
            var dayIcon = hud != null && hud.sin_icons != null && hud.sin_icons.Length > 3 ? hud.sin_icons[3] : null;
            var sprite = dayIcon == null || dayIcon.spr_back == null ? null : dayIcon.spr_back.sprite2D;
            if (sprite != null)
            {
                DrawSprite(GUILayoutUtility.GetRect(Px(42), Px(44), GUILayout.Width(Px(42)), GUILayout.Height(Px(44))), sprite);
                GUILayout.Space(Px(11));
            }
            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
            Notebook.ShadowLabel(T("now.day", s.Day, s.DayName), Style.Date, Style.Shadow);
            GUILayout.Space(Px(5));
            GUILayout.Label(PhaseName(s.Phase), Style.Small);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(13));
            Notebook.Rule(embossed: true);
            GUILayout.Space(Px(12));
            int weekday = CalendarKnowledge.Normalize(s.Weekday);
            string visitorName = NPCName(CalendarKnowledge.Visitor(weekday));
            float titleWidth = Style.EventTitle.CalcSize(new GUIContent(visitorName)).x;
            if (CalendarKnowledge.SermonDay(weekday))
                titleWidth = Mathf.Max(titleWidth, Style.EventTitle.CalcSize(new GUIContent(T("now.sermon"))).x);
            titleWidth = Mathf.Ceil(titleWidth);
            ScheduleRow(visitorName, CalendarKnowledge.Location(weekday, s.Language), titleWidth);
            if (CalendarKnowledge.SermonDay(weekday))
            {
                GUILayout.Space(Px(12));
                ScheduleRow(T("now.sermon"), T("now.inChurch"), titleWidth);
            }
            Notebook.EndBlock();
        }
        void ScheduleRow(string title, string location, float titleWidth)
        {
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(title, Style.EventTitle, GUILayout.Width(titleWidth));
            GUILayout.Space(Px(20));
            GUILayout.Label(location, Style.Location, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }
    }
}
