using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Diagnostic-only variants. All textures remain owned by the shared NotebookTheme.
    public sealed class NowCandidateTheme
    {
        public readonly GUIStyle Page, Calendar, PinnedHeading, Action;
        public readonly GUIStyle Date, EventTitle, Location, Small, Shadow;
        public readonly NotebookNavigationStyle TaskRow;
        public readonly Texture2D PinnedRule;

        public NowCandidateTheme(NotebookTheme theme, NowGameTheme accepted)
        {
            Page = accepted.Page;
            Calendar = new GUIStyle(accepted.Calendar) { padding = theme.Padding(16, 16) };
            PinnedHeading = accepted.PinnedHeading;
            PinnedRule = accepted.PinnedRule;
            Date = accepted.Date;
            EventTitle = theme.Text(16, NotebookPalette.Ink);
            Location = accepted.Location;
            Small = accepted.Small;
            Shadow = accepted.Shadow;
            TaskRow = accepted.TaskRow;
            Action = new GUIStyle(accepted.Action) { padding = theme.Padding(16, 8) };
            Action.normal.background = theme.Surface(Color.clear, NotebookPalette.AmberEdge, steppedCorners: true);
            Action.normal.textColor = NotebookPalette.Ink;
            Action.hover.background = Action.active.background =
                theme.Surface(NotebookPalette.ActionHover, NotebookPalette.AmberEdge, steppedCorners: true);
            Action.hover.textColor = Action.active.textColor = NotebookPalette.Amber;
            Action.focused.background = Action.normal.background;
            Action.focused.textColor = Action.normal.textColor;
        }
    }
}
