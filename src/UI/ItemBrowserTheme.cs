using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Recipes and inventory share item rows, search, disclosures and count alignment.
    public sealed class ItemBrowserTheme
    {
        public readonly GUIStyle PickRecipe, PickQuest;
        public readonly GUIStyle Page, Card, OpenCard, Ribbon, Control, SelectedControl, Action;
        public readonly GUIStyle Back, BackSingleLine, BranchIndent, Places, PlaceLabel, EmptyPlaceLabel, EmptyPlaceCount, Method, SelectedMethod;
        public readonly GUIStyle StorageMarkButton, StorageUnmarkButton;
        public readonly GUIStyle RecipeSection, RecipeMeta, StationLink;
        public readonly GUIStyle IngredientReady, GoalCountHeading, GoalReadyMark, GoalStockSummary, GoalStepLine, GoalStepLink;
        public readonly GUIStyle GoalMarker, GoalMarkerOn;
        public readonly GUIStyle GoalOutputCount, GoalOutputReady, GoalOutputLink, GoalOutputRemove, GoalOutputRemoveConfirm;
        public readonly GUIStyle GoalCheck, GoalPinLabel;
        public readonly GUIStyle StockAboutLink;
        public readonly GUIStyle IconSlot, IconSlotInset;
        public readonly GUIStyle[] QualityStars, ListQualityStars;
        readonly GUIStyle qualityOutline, listQualityOutline;
        readonly float slotQualityHeight, outlineOffset;
        public readonly NotebookItemStyle ItemRow, FlatItemRow, IngredientRow, GoalItemRow, GoalItemLabel;

        public ItemBrowserTheme(NotebookTheme theme)
        {
            Page = theme.Page();
            Card = theme.Frame(NotebookPalette.Row, NotebookPalette.SteelEdge, 14, 12);
            OpenCard = theme.Frame(NotebookPalette.Row, NotebookPalette.AmberEdge, 14, 12);
            Ribbon = theme.Ribbon();
            Control = theme.Button(NotebookPalette.Row, 13, 8);
            PickRecipe = theme.FlatButton(NotebookPalette.Action, NotebookPalette.AmberEdge, 13, 12, 0, NotebookPalette.Section, true);
            PickQuest = theme.FlatButton(NotebookPalette.RowHover, NotebookPalette.SteelEdge, 13, 12, 0, NotebookPalette.Ink);
            Control.alignment = TextAnchor.MiddleCenter;
            SelectedControl = new GUIStyle(Control);
            SelectedControl.normal.background = Control.onNormal.background;
            SelectedControl.normal.textColor = NotebookPalette.Amber;
            Method = new GUIStyle(Control) { alignment = TextAnchor.MiddleLeft, wordWrap = true };
            SelectedMethod = new GUIStyle(SelectedControl) { alignment = TextAnchor.MiddleLeft, wordWrap = true };
            Action = theme.Button(NotebookPalette.Action, 14, 10);
            Action.normal.textColor = NotebookPalette.Section;
            Back = new GUIStyle(theme.Secondary) { padding = theme.Padding(0, 7) };
            // Leave room between the focus stripe and the leading back chevron.
            Back.padding.left = (int)theme.Px(6);
            BackSingleLine = new GUIStyle(Back) { wordWrap = false, clipping = TextClipping.Clip };
            RecipeSection = theme.Text(14, NotebookPalette.Muted, true);
            GoalCountHeading = new GUIStyle(theme.Meta) { alignment = TextAnchor.MiddleRight, stretchHeight = true };
            GoalCheck = new GUIStyle(theme.Text(12, NotebookPalette.Amber, true)) { alignment = TextAnchor.MiddleCenter };
            GoalCheck.normal.background = theme.Surface(NotebookPalette.Input, NotebookPalette.SteelEdge);
            GoalCheck.border = new RectOffset(5, 5, 5, 5);
            GoalPinLabel = new GUIStyle(theme.Meta) { alignment = TextAnchor.MiddleLeft, wordWrap = false };
            IngredientReady = new GUIStyle(theme.Count);
            IngredientReady.normal.textColor = NotebookPalette.Success;
            GoalReadyMark = new GUIStyle(theme.Meta) { alignment = TextAnchor.MiddleCenter };
            GoalStockSummary = new GUIStyle(theme.Body) { alignment = TextAnchor.MiddleLeft, padding = theme.Padding(0, 7) };
            GoalStepLine = new GUIStyle(theme.Body) { alignment = TextAnchor.MiddleLeft };
            GoalStepLink = new GUIStyle(theme.Link) { alignment = TextAnchor.MiddleLeft };
            GoalOutputCount = theme.Text(15, NotebookPalette.Ink, true);
            GoalOutputCount.alignment = TextAnchor.MiddleRight;
            GoalOutputReady = theme.Text(15, NotebookPalette.Success, true);
            GoalOutputReady.alignment = TextAnchor.MiddleRight;
            GoalOutputLink = new GUIStyle(theme.Secondary) { padding = theme.Padding(0, 2) };
            GoalOutputLink.normal.textColor = NotebookPalette.Amber;
            GoalOutputRemove = new GUIStyle(theme.Secondary)
                { alignment = TextAnchor.MiddleCenter, padding = theme.Padding(0, 4), wordWrap = false };
            GoalOutputRemoveConfirm = new GUIStyle(GoalOutputRemove);
            GoalOutputRemoveConfirm.normal.textColor = NotebookPalette.Amber;
            GoalMarker = theme.Button(NotebookPalette.Row, 12, 4);
            GoalMarker.wordWrap = false;
            GoalMarker.alignment = TextAnchor.MiddleCenter;
            GoalMarkerOn = new GUIStyle(GoalMarker);
            GoalMarkerOn.normal.background = GoalMarker.onNormal.background;
            GoalMarkerOn.normal.textColor = NotebookPalette.Amber;
            RecipeMeta = new GUIStyle(theme.Meta) { alignment = TextAnchor.MiddleLeft, padding = theme.Padding(0, 7) };
            StationLink = new GUIStyle(theme.Secondary);
            StationLink.normal.textColor = NotebookPalette.Amber;
            StationLink.hover.textColor = StationLink.active.textColor = StationLink.focused.textColor = NotebookPalette.LinkHover;
            StockAboutLink = new GUIStyle(StationLink)
            {
                alignment = TextAnchor.MiddleLeft,
                padding = theme.Padding(12, 0)
            };
            BranchIndent = theme.LayoutStyle(0, 0);
            BranchIndent.padding.left = (int)theme.Px(12);
            Places = theme.LayoutStyle(0, 0);
            Places.padding.left = (int)theme.Px(52);
            PlaceLabel = new GUIStyle(theme.Body) { alignment = TextAnchor.MiddleLeft };
            // A place without the item stays listed for context but recedes from the amber counts.
            EmptyPlaceLabel = new GUIStyle(PlaceLabel);
            EmptyPlaceLabel.normal.textColor = NotebookPalette.Muted;
            EmptyPlaceCount = new GUIStyle(theme.Count) { fontStyle = FontStyle.Normal };
            EmptyPlaceCount.normal.textColor = NotebookPalette.Muted;
            StorageMarkButton = new GUIStyle(Control) { alignment = TextAnchor.MiddleLeft };
            StorageUnmarkButton = new GUIStyle(SelectedControl) { alignment = TextAnchor.MiddleLeft };
            StorageMarkButton.padding.left = StorageUnmarkButton.padding.left = (int)theme.Px(34);
            IconSlot = theme.Frame(NotebookPalette.Row, NotebookPalette.SteelEdge, 0, 0, true);
            IconSlot.hover.background = theme.Surface(NotebookPalette.RowHover, NotebookPalette.LinkHover, steppedCorners: true);
            IconSlotInset = theme.Frame(NotebookPalette.Input,
                Color.Lerp(NotebookPalette.Page, NotebookPalette.SteelEdge, .45f), 0, 0);
            var row = theme.Button(NotebookPalette.Row, 15, 12);
            ItemRow = new NotebookItemStyle(theme.RowLayout, row, indicatorWidth: 32);
            var flat = new GUIStyle(row);
            flat.normal.background = null;
            FlatItemRow = new NotebookItemStyle(theme.InlineRowLayout, flat, indicatorWidth: 32);
            const int goalIndicatorWidth = 20;
            GoalItemRow = new NotebookItemStyle(theme.InlineRowLayout, flat, indicatorWidth: goalIndicatorWidth, countWidth: 0);
            GoalItemLabel = new NotebookItemStyle(theme.InlineRowLayout, GUIStyle.none, indicatorWidth: goalIndicatorWidth, countWidth: 120);
            IngredientRow = new NotebookItemStyle(theme.InlineRowLayout, flat, compact: true);
            // Light body colors sampled from the game's item_star_1/2/3 sprites.
            var colors = new[] { new Color32(188, 136, 92, 255), new Color32(152, 177, 183, 255), new Color32(255, 207, 0, 255) };
            QualityStars = new GUIStyle[3];
            ListQualityStars = new GUIStyle[3];
            for (int i = 0; i < colors.Length; i++)
            {
                QualityStars[i] = QualityStyle(theme, 11, colors[i]);
                ListQualityStars[i] = QualityStyle(theme, 16, colors[i]);
            }
            qualityOutline = QualityStyle(theme, 11, NotebookPalette.DarkEdge);
            listQualityOutline = QualityStyle(theme, 16, NotebookPalette.DarkEdge);
            slotQualityHeight = theme.Px(13);
            outlineOffset = theme.Px(1);
        }
        static GUIStyle QualityStyle(NotebookTheme theme, int size, Color color)
        {
            var style = theme.Text(size, color, true);
            style.alignment = TextAnchor.MiddleCenter;
            style.wordWrap = false;
            return style;
        }
        public void DrawQualityMark(Rect rect, int quality)
        {
            if (Event.current.type != EventType.Repaint || quality < 1 || quality > 3) return;
            bool compact = rect.height <= slotQualityHeight;
            var outline = compact ? qualityOutline : listQualityOutline;
            GUI.Label(new Rect(rect.x - outlineOffset, rect.y, rect.width, rect.height), "★", outline);
            GUI.Label(new Rect(rect.x + outlineOffset, rect.y, rect.width, rect.height), "★", outline);
            GUI.Label(new Rect(rect.x, rect.y - outlineOffset, rect.width, rect.height), "★", outline);
            GUI.Label(new Rect(rect.x, rect.y + outlineOffset, rect.width, rect.height), "★", outline);
            GUI.Label(rect, "★", compact ? QualityStars[quality - 1] : ListQualityStars[quality - 1]);
        }
    }
}
