using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Quest-specific controls and composition. Shared surfaces/type live in NotebookTheme.
    public sealed class QuestJournalTheme
    {
        public readonly NotebookNavigationStyle TrackedTaskRow;
        public readonly GUIStyle Page, Header, Body, Meta, Owner, Section, CompletedStatus;
        public readonly GUIStyle Goal, Step, Ribbon, Back, Block, SubtleBlock, Secondary, Filter, FilterActive, Link;
        public readonly GUIStyle Track, Tracked, ItemHit, ItemTitle, ItemDetail, ItemCount, CharacterHeading;
        public readonly GUIStyle NativeLink, GroupTitle;
        internal readonly GUIStyle FilterAvailable, FilterAvailableIdle, JournalGroup, JournalGroupCount, UnavailableTitle;
        public readonly GUIStyle RouteSummary, RouteCurrent, RouteOther, RouteCurrentMark, RouteOtherMark;
        public readonly GUIStyle DialogueHeader, DialogueBody, StickyHeader, StickyTitle, StickyAction;
        public readonly GUIStyle NpcBlock, KeeperBlock, ChoiceBlock, ThoughtBlock, NpcRole, KeeperRole, ThoughtText, ChoiceText;
        public readonly Texture2D TimelineRule;
        public readonly Texture2D NativeFocus;
        public readonly NotebookNavigationStyle TaskRow;
        public readonly NotebookItemStyle PreparationRow;

        public QuestJournalTheme(NotebookTheme theme)
        {
            Header = theme.Header;
            Body = theme.Body;
            Meta = theme.Meta;
            Owner = theme.Owner;
            Section = theme.Section;
            CompletedStatus = theme.Text(15, NotebookPalette.Success, true);
            Secondary = theme.Secondary;
            Page = theme.Page();
            // Goal, current step and ribbon keep the same text inset.
            Goal = theme.Frame(NotebookPalette.Raised, NotebookPalette.SteelEdge, 14, 12);
            Step = theme.Frame(NotebookPalette.Row, NotebookPalette.SteelEdge, 14, 12);
            Link = theme.Link;
            Ribbon = theme.Ribbon();
            Block = theme.LayoutStyle(0, 6);
            SubtleBlock = theme.LayoutStyle(8, 10);
            var row = theme.Button(NotebookPalette.Row, 15, 12);
            TrackedTaskRow = new NotebookNavigationStyle(theme.RowLayout, row, captionFirst: false, lineGap: 2, arrowWidth: 20, hoverAccent: true);
            var plain = new GUIStyle(row);
            plain.normal.background = null;
            TaskRow = new NotebookNavigationStyle(theme.RowLayout, plain, captionFirst: false, lineGap: 2, arrowWidth: 20, hoverAccent: true);
            GroupTitle = theme.Text(16, NotebookPalette.Ink, true);
            var inlineRow = new GUIStyle(row);
            inlineRow.normal.background = null;
            PreparationRow = new NotebookItemStyle(theme.InlineRowLayout, inlineRow,
                indicatorWidth: 24, countWidth: 58, countGap: 10, trailingInset: 8);
            Back = new GUIStyle(theme.Secondary) { padding = theme.Padding(14, 7) };
            Filter = theme.FlatButton(NotebookPalette.Row, NotebookPalette.RuleLight, 12, 10, 0, NotebookPalette.Muted);
            Filter.fixedHeight = theme.Px(26);
            FilterActive = theme.FlatButton(NotebookPalette.Action, NotebookPalette.AmberEdge, 12, 10, 0, NotebookPalette.Amber, true);
            FilterActive.fixedHeight = theme.Px(26);
            FilterAvailableIdle = new GUIStyle(Filter);
            FilterAvailableIdle.padding = new RectOffset((int)theme.Px(20), (int)theme.Px(10), 0, 0);
            FilterAvailable = theme.FlatButton(NotebookPalette.ChipSuccessFill, NotebookPalette.ChipSuccessEdge, 12, 10, 0,
                NotebookPalette.ChipSuccessText, true);
            FilterAvailable.padding = new RectOffset((int)theme.Px(20), (int)theme.Px(10), 0, 0);
            FilterAvailable.hover.background = theme.FlatSurface(
                Color.Lerp(NotebookPalette.ChipSuccessFill, NotebookPalette.ChipSuccessEdge, .25f), NotebookPalette.ChipSuccessEdge);
            FilterAvailable.hover.textColor = NotebookPalette.ChipSuccessText;
            FilterAvailable.fixedHeight = theme.Px(26);
            JournalGroup = theme.FlatButton(NotebookPalette.Page, NotebookPalette.Page, 14, 0, 0);
            JournalGroupCount = theme.Text(14, NotebookPalette.Muted);
            JournalGroupCount.alignment = TextAnchor.MiddleRight;
            JournalGroupCount.wordWrap = false;
            UnavailableTitle = theme.Text(15, Color.Lerp(NotebookPalette.Ink, NotebookPalette.Muted, .48f));
            Track = theme.Button(NotebookPalette.Action, 13, 4);
            NativeLink = theme.Button(NotebookPalette.Action, 12, 2);
            NativeLink.alignment = TextAnchor.MiddleCenter;
            NativeFocus = theme.Fill(NotebookPalette.AmberEdge);
            Tracked = new GUIStyle(Track);
            Tracked.normal.background = theme.Surface(NotebookPalette.Row, NotebookPalette.AmberEdge);
            Tracked.normal.textColor = NotebookPalette.Amber;
            ItemHit = new GUIStyle();
            ItemHit.hover.background = ItemHit.focused.background =
                theme.Fill(Color.Lerp(NotebookPalette.Page, NotebookPalette.RowHover, .6f));
            ItemHit.active.background = theme.Fill(NotebookPalette.Pressed);
            ItemTitle = theme.Text(14, NotebookPalette.Ink);
            ItemTitle.alignment = TextAnchor.MiddleLeft;
            ItemDetail = theme.Text(12, NotebookPalette.Muted);
            ItemDetail.alignment = TextAnchor.MiddleLeft;
            ItemDetail.wordWrap = false;
            ItemCount = theme.Text(14, NotebookPalette.Muted);
            ItemCount.alignment = TextAnchor.MiddleRight;
            CharacterHeading = new GUIStyle(Header) { alignment = TextAnchor.MiddleLeft };
            RouteSummary = theme.Text(13, NotebookPalette.Muted);
            RouteSummary.alignment = TextAnchor.MiddleLeft;
            RouteSummary.wordWrap = false;
            RouteSummary.padding = theme.Padding(4, 0);
            RouteSummary.border = new RectOffset(5, 5, 5, 5);
            RouteSummary.hover.background = RouteSummary.focused.background =
                theme.Surface(NotebookPalette.RowHover, NotebookPalette.RowHover);
            RouteSummary.active.background = theme.Surface(NotebookPalette.Pressed, NotebookPalette.Pressed);
            RouteSummary.hover.textColor = RouteSummary.focused.textColor = NotebookPalette.Ink;
            RouteCurrent = theme.Text(13, NotebookPalette.Ink);
            RouteOther = theme.Text(12, NotebookPalette.Muted);
            RouteCurrentMark = new GUIStyle(RouteCurrent) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            RouteOtherMark = new GUIStyle(RouteOther) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            TimelineRule = theme.Fill(NotebookPalette.SteelEdge);
            DialogueBody = new GUIStyle(Body) { richText = true };
            DialogueHeader = theme.Text(14, NotebookPalette.Ink);
            DialogueHeader.alignment = TextAnchor.MiddleLeft;
            DialogueHeader.padding = theme.Padding(8, 8);
            DialogueHeader.hover.background = DialogueHeader.focused.background = theme.Fill(NotebookPalette.RowHover);
            DialogueHeader.active.background = theme.Fill(NotebookPalette.Pressed);
            StickyHeader = theme.Button(NotebookPalette.Raised, 13, 7);
            StickyTitle = theme.Text(13, NotebookPalette.Ink, true);
            StickyTitle.wordWrap = false; StickyTitle.clipping = TextClipping.Clip;
            StickyAction = theme.Text(12, NotebookPalette.Amber);
            StickyAction.alignment = TextAnchor.MiddleRight; StickyAction.wordWrap = false;
            NpcBlock = theme.Frame(NotebookPalette.Row, NotebookPalette.AmberEdge, 12, 10);
            var keeperAccent = new Color(.57f, .76f, .76f);
            KeeperBlock = theme.Frame(NotebookPalette.Page, keeperAccent * .65f, 12, 10);
            ChoiceBlock = theme.Frame(NotebookPalette.Page, NotebookPalette.SteelEdge, 12, 8);
            ThoughtBlock = theme.LayoutStyle(12, 8);
            NpcRole = theme.Text(12, NotebookPalette.Amber, true);
            KeeperRole = theme.Text(12, keeperAccent, true);
            ChoiceText = new GUIStyle(Meta) { richText = true };
            ThoughtText = theme.Text(14, NotebookPalette.Muted);
            ThoughtText.fontStyle = FontStyle.Italic;
            ThoughtText.richText = true;
        }
    }
}
