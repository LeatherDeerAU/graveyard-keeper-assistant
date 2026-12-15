using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Calendar-specific variants of the shared notebook components.
    public sealed class NowGameTheme
    {
        public readonly GUIStyle Page, Calendar, PinnedHeading, Action, NpcCard, NpcOption, NpcStatus, NpcSecondary;
        public readonly GUIStyle Date, CalendarEvent, EventTitle, Location, Small, Shadow, SectionAction;
        internal readonly GUIStyle Availability, Available, AvailabilityWarning, CycleTray, CycleCell, CycleToday, CycleText, CycleTextToday;
        internal readonly GUIStyle FinderBar, FinderTitle, FinderDrawer, FinderSchedule, PresentPlain, NpcRowHit;
        internal readonly GUIStyle ChipAvailable, ChipWarning, ChipMuted;
        internal readonly Texture2D DotAvailable, DotWarning, DotMuted;
        public readonly NotebookNavigationStyle TaskRow, GoalRow;
        internal readonly GUIStyle BudgetCard, BudgetTitle, BudgetStatus, BudgetReady;
        public readonly GUIStyle ActiveGoalTitle;
        public readonly GUIStyle GoalRemove, GoalRemoveConfirm;
        public readonly Texture2D PinnedRule, QuestIcon;
        public readonly float NpcPortraitSize, NpcPortraitInset, NpcTextOffset, NpcRowHeight;

        public NowGameTheme(NotebookTheme theme)
        {
            Date = theme.Text(18, NotebookPalette.Amber, true);
            CalendarEvent = theme.Text(13, NotebookPalette.Amber, true);
            EventTitle = theme.Text(15, NotebookPalette.Ink, true);
            Location = theme.Text(14, NotebookPalette.Muted);
            Location.alignment = TextAnchor.UpperLeft;
            Small = theme.Meta;
            Availability = theme.Text(12, NotebookPalette.ChipMutedText);
            Availability.alignment = TextAnchor.MiddleLeft;
            Availability.wordWrap = false;
            Available = theme.Text(12, NotebookPalette.ChipSuccessText, false);
            Available.alignment = TextAnchor.MiddleLeft;
            Available.wordWrap = false;
            AvailabilityWarning = theme.Text(12, NotebookPalette.Amber, false);
            AvailabilityWarning.alignment = TextAnchor.MiddleLeft;
            AvailabilityWarning.wordWrap = false;
            PresentPlain = theme.Text(12, NotebookPalette.Muted, false);
            PresentPlain.alignment = TextAnchor.MiddleLeft;
            PresentPlain.wordWrap = false;
            ChipAvailable = theme.FlatFrame(NotebookPalette.ChipSuccessFill, NotebookPalette.ChipSuccessEdge, 0, 0);
            ChipWarning = theme.FlatFrame(NotebookPalette.ChipWarnFill, NotebookPalette.ChipWarnEdge, 0, 0);
            ChipMuted = theme.FlatFrame(NotebookPalette.ChipMutedFill, NotebookPalette.ChipMutedEdge, 0, 0);
            DotAvailable = theme.Fill(NotebookPalette.ChipSuccessText);
            DotWarning = theme.Fill(NotebookPalette.Amber);
            DotMuted = theme.Fill(NotebookPalette.Muted);
            CycleTray = theme.FlatFrame(NotebookPalette.ChipMutedFill, NotebookPalette.ChipMutedEdge, 0, 0);
            CycleCell = new GUIStyle();
            CycleCell.border = new RectOffset(2, 2, 2, 2);
            CycleCell.hover.background = theme.FlatSurface(NotebookPalette.RowHover, NotebookPalette.ChipMutedEdge);
            CycleCell.active.background = theme.FlatSurface(NotebookPalette.Pressed, NotebookPalette.AmberEdge);
            CycleToday = new GUIStyle(CycleCell);
            CycleToday.normal.background = theme.FlatSurface(NotebookPalette.Action, NotebookPalette.AmberEdge);
            CycleToday.hover.background = theme.FlatSurface(NotebookPalette.ActionHover, NotebookPalette.AmberEdge);
            CycleText = theme.Text(11, NotebookPalette.Muted);
            CycleText.alignment = TextAnchor.MiddleCenter;
            CycleText.wordWrap = false;
            CycleTextToday = theme.Text(11, NotebookPalette.Amber, true);
            CycleTextToday.alignment = TextAnchor.MiddleCenter;
            CycleTextToday.wordWrap = false;
            FinderBar = theme.FlatButton(NotebookPalette.ChipMutedFill, NotebookPalette.ChipMutedEdge, 13, 0, 0);
            FinderTitle = theme.Text(13, NotebookPalette.Section, false);
            FinderTitle.alignment = TextAnchor.MiddleLeft;
            FinderTitle.wordWrap = false;
            FinderDrawer = theme.FlatFrame(NotebookPalette.Input, NotebookPalette.ChipMutedEdge, 10, 8);
            FinderSchedule = theme.Text(12, NotebookPalette.Muted);
            FinderSchedule.alignment = TextAnchor.MiddleLeft;
            NpcRowHit = new GUIStyle();
            NpcRowHit.hover.background = NpcRowHit.focused.background = theme.Fill(NotebookPalette.RowHover);
            NpcRowHit.active.background = theme.Fill(NotebookPalette.Pressed);
            NpcStatus = new GUIStyle(theme.Body) { fontSize = (int)theme.Px(13), alignment = TextAnchor.MiddleLeft, wordWrap = true };
            Shadow = theme.Text(18, NotebookPalette.Shadow, true);
            Page = theme.Page();
            Calendar = theme.Frame(NotebookPalette.Raised, NotebookPalette.SteelEdge, 14, 12, steppedCorners: true);
            NpcCard = theme.FlatFrame(NotebookPalette.Row, NotebookPalette.RuleLight, 10, 8);
            BudgetCard = theme.FlatFrame(NotebookPalette.Row, NotebookPalette.RuleLight, 14, 8);
            BudgetTitle = theme.Text(14, NotebookPalette.Ink, true);
            BudgetTitle.alignment = TextAnchor.MiddleLeft;
            BudgetStatus = theme.Text(13, NotebookPalette.Section);
            BudgetStatus.alignment = TextAnchor.MiddleRight;
            BudgetReady = new GUIStyle(BudgetStatus);
            BudgetReady.normal.textColor = NotebookPalette.Success;
            PinnedHeading = theme.Text(14, Color.Lerp(NotebookPalette.Muted, NotebookPalette.Ink, .65f), true);
            SectionAction = theme.Text(13, NotebookPalette.Amber);
            SectionAction.wordWrap = false;
            PinnedRule = theme.Fill(NotebookPalette.RuleLight);
            QuestIcon = theme.PixelArt("Quest scroll", new[]
            {
                "00011111111000",
                "00133333333100",
                "00132222223100",
                "00012333321000",
                "00013222231000",
                "00013333331000",
                "00013222331000",
                "00013333331000",
                "00013222231000",
                "00013333331000",
                "00122222223100",
                "00133333333100",
                "00011111111000",
                "00000000000000"
            }, new[]
            {
                new Color32(0, 0, 0, 0),
                new Color32(73, 50, 32, 255),
                new Color32(152, 111, 64, 255),
                new Color32(219, 185, 125, 255)
            });
            var row = theme.Frame(NotebookPalette.Row, NotebookPalette.SteelEdge, 0, 0, steppedCorners: true);
            row.hover.background = theme.Surface(NotebookPalette.RowHover, NotebookPalette.AmberEdge, steppedCorners: true);
            row.focused.background = row.hover.background;
            row.active.background = theme.Surface(NotebookPalette.Pressed, NotebookPalette.AmberEdge, steppedCorners: true);
            TaskRow = new NotebookNavigationStyle(theme.RowLayout, row, captionFirst: true, lineGap: 5, arrowWidth: 18);
            GoalRow = new NotebookNavigationStyle(theme.RowLayout, row, captionFirst: false, lineGap: 5, arrowWidth: 18);
            ActiveGoalTitle = theme.Text(16, NotebookPalette.Amber);
            GoalRemove = new GUIStyle(theme.Secondary)
            {
                alignment = TextAnchor.MiddleLeft, fontSize = theme.Meta.fontSize, wordWrap = false,
                padding = new RectOffset((int)theme.Px(24), (int)theme.Px(5), 0, 0)
            };
            GoalRemoveConfirm = new GUIStyle(GoalRemove);
            GoalRemoveConfirm.normal.textColor = NotebookPalette.Amber;
            Action = new GUIStyle(theme.Section) { padding = theme.Padding(16, 8), border = new RectOffset(5, 5, 5, 5) };
            Action.normal.background = theme.Surface(Color.clear, NotebookPalette.AmberEdge, steppedCorners: true);
            Action.hover.background = theme.Surface(NotebookPalette.ActionHover, NotebookPalette.AmberEdge, steppedCorners: true);
            Action.active.background = theme.Surface(NotebookPalette.ActionHover, NotebookPalette.AmberEdge, steppedCorners: true);
            Action.focused.background = Action.normal.background;
            Action.normal.textColor = Action.focused.textColor = NotebookPalette.Ink;
            Action.hover.textColor = Action.active.textColor = NotebookPalette.Amber;
            NpcSecondary = theme.FlatButton(NotebookPalette.RowHover, NotebookPalette.SteelEdge, 12, 10, 0, NotebookPalette.Ink);
            NpcSecondary.fixedHeight = theme.Px(26);
            NpcPortraitSize = theme.Px(NotebookLayout.NpcPortraitSize);
            NpcPortraitInset = theme.Px(10);
            NpcTextOffset = NpcPortraitSize + theme.Px(8);
            NpcRowHeight = NpcPortraitSize + 2 * theme.Px(6);
            NpcOption = theme.FlatButton(NotebookPalette.Row, NotebookPalette.RuleLight, 15, 0, 0);
            NpcOption.padding = new RectOffset((int)(NpcPortraitInset + NpcTextOffset), (int)theme.Px(12), 0, 0);
            NpcOption.alignment = TextAnchor.MiddleLeft;
            NpcOption.clipping = TextClipping.Clip;
        }
    }
}
