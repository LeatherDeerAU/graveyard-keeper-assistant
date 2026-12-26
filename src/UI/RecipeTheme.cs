using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Recipe-specific styles use the notebook's shared palette and texture ownership.
    public sealed class RecipeTheme
    {
        public readonly NotebookTheme Owner;
        public readonly GUIStyle Row, RowLayout, Title, StationTitle, Detail, Section, Link, InlineLink, StockLink, Symbol;
        public readonly NotebookItemStyle SiteRow, SelectedSiteRow;
        public readonly GUIStyle IngredientLayout, IngredientLink, Disclosure, RequirementDetail, Status, WarningStatus, MethodYieldHeading, PlaceHeading;
        public readonly GUIStyle Indicator, MutedIndicator, CurrentItem, WrappedCurrentItem;
        public readonly GUIStyle HeaderStock, GoalForm, MissingStationBadge;
        public readonly GUIStyle TabBar, TabActive, TabInactive;
        public readonly GUIStyle SegmentBar, SegmentIdle, SegmentActive;
        public readonly GUIStyle StationCard, IngredientCard, InfoBanner, BuyerCard, DisclosureBar, RelatedBar;
        public readonly GUIStyle RowButton, RowButtonActive, RowActionButton, RowRecipeChip, PinButton, PinButtonActive;
        public readonly GUIStyle SalesPlaceInline;
        public readonly GUIStyle FormulaLabel, ReadyLabel, SourceLabel, ShortageDetail, CraftHint, NeutralCount, OrderDetail;
        public readonly GUIStyle OrderTitle, OrderReady, OrderStation, OrderMode, OrderSecondary, OrderLabel, OrderMeta;
        public readonly GUIStyle SalesAmount, SalesAmountCaption, SalesStockCaption, SalesInput, SalesSlider, SalesSliderThumb, SalesSliderMark;
        public readonly GUIStyle SalesSummary, SalesBuyer, SalesBuyerLink, SalesFunds;
        public readonly GUIStyle SalesSecondaryDisclosure, SalesRow, SalesMetaRight;
        public readonly GUIStyle SalesPopupRow, SalesPopupHover, SalesPopupSelected;
        public readonly NotebookItemStyle UseRow, MethodRow;
        public readonly Texture2D IngredientHover, SectionRule, TechnologyGlyph;

        public readonly GUIStyle RootDisclosure, ItemTitle, Count, CountShadow;
        public readonly Texture2D Connector;

        public RecipeTheme(NotebookTheme theme)
        {
            Owner = theme;
            RootDisclosure = new GUIStyle(theme.Secondary);
            RootDisclosure.padding = theme.Padding(4, 0);
            RootDisclosure.alignment = TextAnchor.MiddleRight;
            RootDisclosure.wordWrap = false;
            RootDisclosure.fixedHeight = theme.Px(24);
            RootDisclosure.hover.textColor = RootDisclosure.active.textColor = RootDisclosure.focused.textColor = NotebookPalette.LinkHover;
            ItemTitle = new GUIStyle(theme.Title) { alignment = TextAnchor.MiddleLeft };
            ItemTitle.hover.textColor = ItemTitle.active.textColor = ItemTitle.focused.textColor = NotebookPalette.LinkHover;
            Count = theme.Text(14, NotebookPalette.Section, true);
            Count.alignment = TextAnchor.LowerRight;
            Count.wordWrap = false;
            CountShadow = new GUIStyle(Count);
            CountShadow.normal.textColor = NotebookPalette.DarkEdge;
            Connector = theme.Fill(Color.Lerp(NotebookPalette.Page, NotebookPalette.Muted, .55f));
            RowLayout = theme.LayoutStyle(0, 10);
            IngredientHover = theme.Fill(Color.Lerp(NotebookPalette.Page, NotebookPalette.RowHover, .6f));
            Row = new GUIStyle();
            Row.hover.background = Row.focused.background = IngredientHover;
            Row.active.background = theme.Fill(NotebookPalette.Pressed);
            var useCardBg = new GUIStyle();
            useCardBg.normal.background = theme.FlatSurface(NotebookPalette.Row, NotebookPalette.RuleLight);
            useCardBg.hover.background = useCardBg.focused.background = theme.FlatSurface(NotebookPalette.RowHover, NotebookPalette.AmberEdge);
            useCardBg.active.background = theme.FlatSurface(NotebookPalette.Pressed, NotebookPalette.AmberEdge);
            useCardBg.border = new RectOffset(2, 2, 2, 2);
            UseRow = new NotebookItemStyle(theme.LayoutStyle(10, 6), useCardBg, indicatorWidth: 24, iconSize: 30);
            var choiceLayout = theme.LayoutStyle(8, 6);
            choiceLayout.padding.left = (int)theme.Px(24);
            var currentChoice = new GUIStyle(Row);
            currentChoice.normal.background = theme.Fill(NotebookPalette.Row);
            var siteLayout = theme.LayoutStyle(6, 1);
            SiteRow = new NotebookItemStyle(siteLayout, Row, inline: true, indicatorWidth: 22, countWidth: 42);
            SelectedSiteRow = new NotebookItemStyle(siteLayout, currentChoice, inline: true, indicatorWidth: 22, countWidth: 42);
            MethodRow = new NotebookItemStyle(choiceLayout, Row, indicatorWidth: 22, countWidth: 74, iconSize: 34);
            Title = theme.Text(15, NotebookPalette.Ink);
            ReadyLabel = theme.Text(12, NotebookPalette.Success);
            SourceLabel = theme.Text(12, NotebookPalette.Pickup);
            CraftHint = theme.Text(12, NotebookPalette.Amber);
            NeutralCount = theme.Text(14, NotebookPalette.Muted, true);
            NeutralCount.alignment = TextAnchor.MiddleRight;
            FormulaLabel = new GUIStyle(Title) { alignment = TextAnchor.MiddleLeft };
            OrderDetail = theme.Text(13, NotebookPalette.Ink);
            OrderDetail.wordWrap = true;
            OrderTitle = theme.Text(15, NotebookPalette.Ink, true);
            OrderTitle.wordWrap = true;
            OrderReady = theme.Text(15, NotebookPalette.Success, true);
            OrderReady.wordWrap = true;
            OrderStation = theme.Text(13, NotebookPalette.Muted);
            OrderStation.alignment = TextAnchor.MiddleRight;
            OrderStation.wordWrap = true;
            OrderLabel = new GUIStyle(OrderDetail) { wordWrap = false, alignment = TextAnchor.MiddleLeft };
            OrderMeta = new GUIStyle(OrderStation) { wordWrap = false, alignment = TextAnchor.MiddleLeft };
            StationTitle = theme.Text(15, NotebookPalette.Ink, true);
            PlaceHeading = new GUIStyle(StationTitle) { alignment = TextAnchor.MiddleLeft };
            CurrentItem = theme.Text(14, NotebookPalette.Ink, true);
            CurrentItem.alignment = TextAnchor.MiddleLeft;
            CurrentItem.wordWrap = false;
            WrappedCurrentItem = theme.Text(12, NotebookPalette.Ink, true);
            WrappedCurrentItem.alignment = TextAnchor.MiddleLeft;
            WrappedCurrentItem.wordWrap = true;
            Detail = theme.Text(12, NotebookPalette.Muted);
            Detail.alignment = TextAnchor.MiddleLeft;
            RequirementDetail = new GUIStyle(Detail) { alignment = TextAnchor.UpperLeft, padding = theme.Padding(0, 3) };
            ShortageDetail = theme.Text(12, NotebookPalette.Amber);
            ShortageDetail.alignment = RequirementDetail.alignment;
            ShortageDetail.padding = RequirementDetail.padding;
            Section = theme.Text(13, NotebookPalette.Muted, true);
            Section.alignment = TextAnchor.MiddleLeft;
            MethodYieldHeading = new GUIStyle(Section) { alignment = TextAnchor.MiddleRight };
            SectionRule = theme.Fill(Color.Lerp(NotebookPalette.Page, NotebookPalette.SteelEdge, .55f));
            Link = theme.Text(13, NotebookPalette.Ink);
            Link.padding = theme.Padding(0, 8);
            Link.alignment = TextAnchor.MiddleLeft;
            Link.hover.textColor = Link.active.textColor = Link.focused.textColor = NotebookPalette.LinkHover;
            InlineLink = new GUIStyle(Link) { padding = theme.Padding(0, 3) };
            HeaderStock = new GUIStyle(InlineLink) { padding = theme.Padding(0, 0) };
            GoalForm = theme.FlatFrame(NotebookPalette.Input, NotebookPalette.AmberEdge, 10, 8);
            TabBar = theme.FlatFrame(NotebookPalette.Input, NotebookPalette.RuleLight, 3, 3);
            TabInactive = new GUIStyle(theme.Text(13, NotebookPalette.Muted, false));
            TabInactive.alignment = TextAnchor.MiddleCenter;
            TabInactive.wordWrap = false;
            TabInactive.padding = theme.Padding(8, 0);
            TabInactive.margin = new RectOffset(0, 0, 0, 0);
            TabInactive.border = new RectOffset(2, 2, 2, 2);
            TabInactive.fixedHeight = theme.Px(28);
            TabInactive.hover.background = theme.FlatSurface(NotebookPalette.RowHover, NotebookPalette.RuleLight);
            TabInactive.hover.textColor = NotebookPalette.Ink;
            TabInactive.active.background = theme.FlatSurface(NotebookPalette.Pressed, NotebookPalette.AmberEdge);
            TabInactive.active.textColor = NotebookPalette.Amber;
            TabActive = new GUIStyle(TabInactive);
            TabActive.fontStyle = FontStyle.Bold;
            TabActive.normal.textColor = TabActive.hover.textColor = TabActive.focused.textColor = NotebookPalette.Amber;
            TabActive.normal.background = TabActive.hover.background = TabActive.focused.background =
                theme.FlatSurface(NotebookPalette.Raised, NotebookPalette.AmberEdge);

            SegmentBar = theme.FlatFrame(NotebookPalette.Page, NotebookPalette.SteelEdge, 2, 2);
            SegmentIdle = new GUIStyle(TabInactive);
            SegmentIdle.fontSize = (int)theme.Px(12);
            SegmentIdle.padding = theme.Padding(10, 0);
            SegmentIdle.fixedHeight = theme.Px(24);
            SegmentActive = new GUIStyle(SegmentIdle);
            OrderMode = new GUIStyle(SegmentIdle) { fontStyle = FontStyle.Bold };
            SegmentActive.fontStyle = FontStyle.Bold;
            SegmentActive.normal.textColor = SegmentActive.hover.textColor = NotebookPalette.Amber;
            SegmentActive.normal.background = SegmentActive.hover.background =
                theme.FlatSurface(NotebookPalette.Action, NotebookPalette.AmberEdge);

            StationCard = theme.FlatFrame(NotebookPalette.Raised, NotebookPalette.RuleLight, 10, 8);
            IngredientCard = theme.FlatFrame(NotebookPalette.Row, NotebookPalette.RuleLight, 8, 6);
            InfoBanner = theme.FlatFrame(NotebookPalette.Input, NotebookPalette.RuleLight, 10, 7);
            BuyerCard = theme.FlatFrame(NotebookPalette.Row, NotebookPalette.RuleLight, 10, 7);

            RowButton = theme.FlatButton(NotebookPalette.RowHover, NotebookPalette.SteelEdge, 12, 10, 0, NotebookPalette.Ink);
            RowButton.fixedHeight = theme.Px(26);
            OrderSecondary = new GUIStyle(RowButton) { fixedHeight = theme.Px(28) };
            RowButtonActive = theme.FlatButton(NotebookPalette.Action, NotebookPalette.AmberEdge, 12, 10, 0, NotebookPalette.Amber, true);
            RowButtonActive.fixedHeight = theme.Px(26);
            RowActionButton = theme.FlatButton(NotebookPalette.Action, NotebookPalette.AmberEdge, 12, 12, 0, NotebookPalette.Section, true);
            RowActionButton.fixedHeight = theme.Px(28);
            RowRecipeChip = theme.FlatButton(Color.Lerp(NotebookPalette.Row, NotebookPalette.Amber, .12f), NotebookPalette.AmberEdge, 12, 9, 0, NotebookPalette.Amber, true);
            RowRecipeChip.fixedHeight = theme.Px(26);
            PinButton = theme.FlatButton(NotebookPalette.Action, NotebookPalette.AmberEdge, 13, 12, 0, NotebookPalette.Section, true);
            PinButton.fixedHeight = theme.Px(30);
            PinButtonActive = theme.FlatButton(NotebookPalette.Raised, NotebookPalette.Amber, 13, 12, 0, NotebookPalette.Amber, true);
            PinButtonActive.fixedHeight = theme.Px(30);

            DisclosureBar = theme.FlatButton(NotebookPalette.Raised, NotebookPalette.RuleLight, 13, 10, 0, NotebookPalette.Ink);
            DisclosureBar.alignment = TextAnchor.MiddleLeft;
            DisclosureBar.fixedHeight = theme.Px(30);
            RelatedBar = new GUIStyle(DisclosureBar) { fixedHeight = theme.Px(24) };
            RelatedBar.normal.background = theme.FlatSurface(NotebookPalette.Page, NotebookPalette.RuleLight);
            RelatedBar.normal.textColor = NotebookPalette.ChipMutedText;
            SalesPlaceInline = theme.Text(12, NotebookPalette.Muted);
            SalesPlaceInline.alignment = TextAnchor.MiddleLeft;
            SalesPlaceInline.wordWrap = false;
            SalesPlaceInline.clipping = TextClipping.Clip;
            StockLink = new GUIStyle(Detail) { padding = theme.Padding(0, 3) };
            StockLink.hover.textColor = StockLink.active.textColor = StockLink.focused.textColor = NotebookPalette.LinkHover;
            Disclosure = new GUIStyle(Link) { padding = theme.Padding(6, 4), wordWrap = false, fixedHeight = theme.Px(32) };
            Disclosure.normal.textColor = NotebookPalette.Muted;
            Disclosure.hover.background = Disclosure.focused.background = IngredientHover;
            Disclosure.active.background = Row.active.background;
            // A caption and its badge share font metrics and top padding, including
            // when the caption wraps. The badge only adds horizontal padding.
            Status = new GUIStyle(RequirementDetail);
            Status.padding = theme.Padding(6, 3);
            Status.wordWrap = false;
            Status.normal.background = theme.Fill(NotebookPalette.Row);
            WarningStatus = new GUIStyle(Status);
            WarningStatus.normal.textColor = WarningStatus.hover.textColor = WarningStatus.active.textColor = WarningStatus.focused.textColor = NotebookPalette.Amber;
            WarningStatus.normal.background = theme.Fill(Color.Lerp(NotebookPalette.Page, NotebookPalette.Amber, .06f));
            MissingStationBadge = new GUIStyle(WarningStatus);
            MissingStationBadge.alignment = TextAnchor.MiddleCenter;
            MissingStationBadge.padding = theme.Padding(6, 0);
            MissingStationBadge.border = new RectOffset(2, 2, 2, 2);
            MissingStationBadge.fixedHeight = theme.Px(21);
            MissingStationBadge.normal.background = theme.FlatSurface(NotebookPalette.Input, NotebookPalette.AmberEdge);
            TechnologyGlyph = theme.Fill(NotebookPalette.Muted);
            Symbol = theme.Text(21, NotebookPalette.Muted);
            Symbol.alignment = TextAnchor.MiddleCenter;
            Indicator = theme.Text(21, NotebookPalette.Ink);
            Indicator.alignment = TextAnchor.MiddleLeft;
            Indicator.wordWrap = false;
            Indicator.hover.textColor = NotebookPalette.LinkHover;
            MutedIndicator = new GUIStyle(Indicator);
            MutedIndicator.normal.textColor = NotebookPalette.Muted;
            IngredientLayout = theme.LayoutStyle(0, 4);
            IngredientLink = new GUIStyle(theme.Title);
            IngredientLink.padding = new RectOffset((int)theme.Px(38), 0, 0, 0);
            IngredientLink.alignment = TextAnchor.MiddleLeft;
            IngredientLink.hover.textColor = IngredientLink.active.textColor = IngredientLink.focused.textColor = NotebookPalette.LinkHover;
            SalesSummary = theme.Frame(NotebookPalette.Row, NotebookPalette.SteelEdge, 12, 10);
            SalesBuyer = theme.Text(16, NotebookPalette.Ink, true);
            SalesBuyerLink = new GUIStyle(SalesBuyer);
            SalesBuyerLink.hover.textColor = SalesBuyerLink.active.textColor = SalesBuyerLink.focused.textColor = NotebookPalette.LinkHover;
            SalesAmount = theme.Text(16, NotebookPalette.Ink, true);
            SalesAmount.alignment = TextAnchor.UpperRight;
            SalesAmount.wordWrap = false;
            SalesFunds = theme.Text(12, NotebookPalette.Muted);
            SalesFunds.wordWrap = false;
            SalesAmountCaption = theme.Text(12, NotebookPalette.Muted);
            SalesAmountCaption.alignment = TextAnchor.MiddleLeft;
            SalesAmountCaption.wordWrap = false;
            SalesStockCaption = new GUIStyle(theme.Meta) { alignment = TextAnchor.MiddleLeft, wordWrap = false };
            SalesInput = new GUIStyle(theme.Search)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = theme.Padding(4, 0),
                margin = new RectOffset(0, 0, 0, 0),
                border = new RectOffset(2, 2, 2, 2)
            };
            SalesInput.normal.background = theme.FlatSurface(NotebookPalette.Input, NotebookPalette.SteelEdge);
            SalesInput.focused.background = theme.FlatSurface(NotebookPalette.Pressed, NotebookPalette.AmberEdge);
            SalesSlider = theme.Frame(NotebookPalette.Input, NotebookPalette.SteelEdge, 0, 0);
            SalesSlider.fixedHeight = theme.Px(10);
            SalesSliderThumb = theme.Frame(NotebookPalette.Pressed, NotebookPalette.AmberEdge, 0, 0);
            SalesSliderThumb.fixedHeight = theme.Px(20);
            SalesSliderThumb.fixedWidth = theme.Px(14);
            SalesSliderMark = theme.LayoutStyle(0, 0);
            SalesSliderMark.normal.background = theme.Fill(NotebookPalette.SteelEdge);
            SalesSliderMark.fixedWidth = theme.Px(1);
            SalesSliderMark.fixedHeight = theme.Px(6);
            SalesSecondaryDisclosure = new GUIStyle(theme.Secondary) { alignment = TextAnchor.MiddleLeft, padding = theme.Padding(0, 8) };
            SalesRow = theme.LayoutStyle(0, 6);
            SalesPopupRow = theme.LayoutStyle(8, 6);
            SalesPopupHover = new GUIStyle(SalesPopupRow);
            SalesPopupHover.normal.background = theme.Fill(NotebookPalette.RowHover);
            SalesPopupSelected = theme.Frame(NotebookPalette.Pressed, NotebookPalette.AmberEdge, 8, 6);
            SalesMetaRight = new GUIStyle(theme.Meta) { alignment = TextAnchor.UpperRight };
        }
    }
}
