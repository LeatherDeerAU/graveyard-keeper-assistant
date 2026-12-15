using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.UI;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed class ItemSalesPanel : OverlayPanel
    {
        const string QuantityControl = "keeper-sale-quantity";
        readonly IRecipesPanelState state;
        readonly IRecipeLookup index;
        readonly NotebookQuantitySlider quantitySlider = new NotebookQuantitySlider();
        ItemSaleSnapshot quote, observed;
        KeeperRecipes.Page drawnPage;
        bool recent, canSetQuantity, conditionsOpen, routesOpen, unknownOpen, editingQuantity;
        string drawnItem, quantityDraft;
        ItemSaleOffer selected;
        readonly KeeperAssistantMod.Game.NpcNavigation navigation;
        readonly Action<string> openNpcMap;
        readonly Func<bool> canOpenNpcMap;
        NotebookMoney moneyDisplay;
        NotebookMoney MoneyDisplay
        {
            get
            {
                if (moneyDisplay == null || moneyDisplay.Owner != Theme)
                    moneyDisplay = new NotebookMoney(Theme, Presentation.Icons.CoinSprite, DrawSprite);
                return moneyDisplay;
            }
        }
        ItemBrowserTheme Style { get { return Presentation.Theme.Items; } }
        NotebookTheme Theme { get { return Presentation.Theme.Notebook; } }
        public ItemSalesPanel(OverlayPresentation presentation, IRecipesPanelState state, IRecipeLookup index,
            KeeperAssistantMod.Game.NpcNavigation navigation = null, Action<string> openNpcMap = null,
            Func<bool> canOpenNpcMap = null) : base(presentation)
        {
            this.navigation = navigation;
            this.openNpcMap = openNpcMap;
            this.canOpenNpcMap = canOpenNpcMap;
            this.state = state;
            this.index = index;
        }
        public void Render(IGameSnapshotView snapshot, KeeperRecipes.Page page, RecipeTheme style)
        {
            string item = ItemSales.Item(page);
            int quantity = ItemSales.Quantity(page, snapshot.InventoryIndex);
            long owned;
            snapshot.InventoryIndex.WorldStock.TryGetValue(item, out owned);
            owned = Math.Max(0, owned);
            long carried = Math.Max(0, snapshot.InventoryIndex.InBackpack(item));
            if (Event.current.type == EventType.Layout)
            {
                Observe(snapshot, page, item, quantity, owned == 0);
                // A pending quote must not remove the control in the middle of a drag.
                // Refresh eligibility when data arrives; expiry only hides the price.
                if (owned <= 1) canSetQuantity = false;
                else if (recent && observed.complete && !quantitySlider.IsDragging)
                    canSetQuantity = observed.offers.Any(o => o.canBuy == true && Available(o) && o.affordableQuantity > 0);
                if (!canSetQuantity) quantitySlider.Cancel();
                if (!canSetQuantity && editingQuantity)
                {
                    editingQuantity = false;
                    quantityDraft = null;
                    if (GUI.GetNameOfFocusedControl() == QuantityControl) GUI.FocusControl(null);
                }
            }

            var qualities = Qualities(snapshot, page);
            bool empty = quote != null && quote.complete && selected == null && !qualities.Any &&
                !quote.offers.Any(o => !o.canBuy.HasValue || o.requiredTier.HasValue) && (quote.routes == null || quote.routes.Count == 0);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(T(empty ? EmptyState() : "sales.heading"), style.Section, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26)));
            GUILayout.FlexibleSpace();
            bool reference = owned == 0 && quote != null && quote.offers.Any(o => o.canBuy == true && o.batchPrice.HasValue);
            if (reference && !qualities.Any)
            {
                GUILayout.Label(T("sales.refHeader"), style.MethodYieldHeading, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26)));
                GUILayout.Space(style.BuyerCard.padding.right);
            }
            GUILayout.EndHorizontal();

            if (empty) return;
            GUILayout.Space(Px(4));
            if (canSetQuantity || qualities.Any)
            {
                Notebook.BeginBlock(style.InfoBanner);
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                DrawQualities(page, item, qualities);
                if (canSetQuantity) DrawQuantity(page, quantity, owned, carried, style);
                else if (owned == 0 && KeeperRecipes.Quality(item) > 0)
                {
                    GUILayout.Label(T("sales.noSelectedQuality"), Presentation.NotebookWidth < 610 ? Theme.Meta : style.SalesStockCaption, GUILayout.MinHeight(Px(30)));
                    if (reference)
                    {
                        GUILayout.FlexibleSpace();
                        GUILayout.Label(T("sales.refHeader"), style.MethodYieldHeading, GUILayout.ExpandWidth(false), GUILayout.Height(Px(30)));
                    }
                }
                else if (reference) GUILayout.Label(T("sales.refHeader"), style.MethodYieldHeading, GUILayout.Height(Px(30)));
                GUILayout.EndHorizontal();
                if (canSetQuantity && owned > ItemSales.MaxQuotedQuantity)
                    GUILayout.Label(T("sales.limit", ItemSales.MaxQuotedQuantity), Theme.Meta);
                Notebook.EndBlock();
                GUILayout.Space(Px(6));
            }
            if (quote != null && quote.offers.Any(o => o.canBuy == true))
            {
                var buyers = SortedBuyers(owned == 0).ToList();
                for (int i = 0; i < buyers.Count; i++)
                {
                    if (i > 0) GUILayout.Space(Px(5));
                    DrawOffer(snapshot, buyers[i], quantity, owned == 0, style, best: i == 0 && buyers.Count > 1 && Available(buyers[i]));
                }
            }
            else GUILayout.Label(T(EmptyState()), Theme.Meta, GUILayout.MinHeight(Px(30)));
            if (observed != null) DrawConditions(style);
            if (recent) DrawUnknownOffers(snapshot, style);
            if (recent) DrawRoutes(observed, style);
        }

        void Observe(IGameSnapshotView snapshot, KeeperRecipes.Page page, string item, int quantity, bool reference)
        {
            if (drawnPage != page || drawnItem != item)
            {
                drawnPage = page;
                drawnItem = item;
                observed = null;
                selected = null;
                conditionsOpen = routesOpen = unknownOpen = false;
                editingQuantity = false;
                quantityDraft = null;
                quantitySlider.Cancel();
                canSetQuantity = false;
                if (GUI.GetNameOfFocusedControl() == QuantityControl) GUI.FocusControl(null);
            }
            var current = snapshot.Sales;
            DateTime now = DateTime.UtcNow;
            if (current != null && current.IsCurrent(item, current.quantity, now))
                observed = current;
            recent = observed != null && observed.IsCurrent(item, observed.quantity, now);
            quote = recent && observed.complete && observed.quantity == quantity ? observed : null;
            if (page.saleBuyer != null)
                selected = FindBuyer(page.saleBuyer) ?? (selected != null && selected.npc == page.saleBuyer ? selected : null);
            else if (quote != null)
            {
                selected = SortedBuyers(reference).FirstOrDefault();
                if (selected != null) page.saleBuyer = selected.npc;
            }
        }

        IEnumerable<ItemSaleOffer> SortedBuyers(bool reference)
        {
            return quote.offers.Where(o => o.canBuy == true)
                .OrderByDescending(o => Available(o) && o.affordableQuantity > 0)
                .ThenByDescending(o => Available(o))
                .ThenByDescending(o => (reference || !Available(o) ? o.batchPrice : o.payout) ?? -1)
                .ThenByDescending(o => o.affordableQuantity ?? 0)
                .ThenBy(o => o.npc, StringComparer.Ordinal);
        }

        static bool Available(ItemSaleOffer offer)
        {
            return offer.availableToday == true && offer.presentNow == true;
        }

        ItemSaleOffer FindBuyer(string id)
        {
            return observed == null ? null : observed.offers.FirstOrDefault(o => o.npc == id);
        }

        string EmptyState()
        {
            if (quote == null) return recent && observed != null && !observed.complete ? "sales.noData" : "sales.calculating";
            if (quote.offers.Count == 0) return "sales.noKnown";
            return quote.offers.Any(o => !o.canBuy.HasValue) ? "sales.noData" : "sales.noSuitableBuyers";
        }

        void DrawOffer(IGameSnapshotView snapshot, ItemSaleOffer offer,
            int quantity, bool reference, RecipeTheme style, bool best = false)
        {
            bool seen = recent && observed.offers.Contains(offer);
            bool priced = seen && quote != null && offer.batchPrice.HasValue;
            bool available = Available(offer);
            float? amount = priced ? reference ? offer.batchPrice : available ? offer.payout : null : null;
            string count = "";
            if (amount.HasValue)
            {
                if (reference) count = T("sales.paidCount", 1);
                else if (offer.affordableQuantity == 0) count = T("sales.noFunds");
                else if (offer.affordableQuantity < quantity) count = T("sales.partialCount", offer.affordableQuantity, quantity);
                else count = T("sales.paidCount", quantity);
            }
            var availability = NpcPresence.Read(offer.npc, snapshot.Weekday);
            string detail = SaleAvailabilityText(offer, availability, snapshot.Language);

            GUILayout.BeginVertical(style.BuyerCard);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.BeginVertical(GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
            GUILayout.Space(Px(6));
            DrawNpcPortrait(offer.npc);
            GUILayout.EndVertical();

            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            // Line 1: Buyer name + place on left | Price on right
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Label(NPCName(offer.npc), style.SalesBuyer, GUILayout.ExpandWidth(false));
            if (!string.IsNullOrEmpty(detail))
            {
                GUILayout.Space(Px(6));
                float lineH = availability.State == NpcAvailabilityState.Present
                    ? style.SalesBuyer.lineHeight
                    : Mathf.Max(style.SalesBuyer.lineHeight, AvailabilityHeight(availability));
                var rect = GUILayoutUtility.GetRect(0, lineH, GUILayout.ExpandWidth(true));
                if (availability.State == NpcAvailabilityState.Present)
                {
                    if (Event.current.type == EventType.Repaint)
                    {
                        string place = "· " + detail;
                        string displayed = Notebook.FitSingleLine(place, style.SalesPlaceInline, rect.width);
                        GUI.Label(rect, displayed, style.SalesPlaceInline);
                        if (displayed != place && rect.Contains(Event.current.mousePosition)) HoverHint = detail;
                    }
                }
                else DrawAvailability(rect, availability, detail, singleLine: true);
            }
            else GUILayout.FlexibleSpace();
            GUILayout.Space(Px(8));
            if (amount.HasValue)
            {
                DrawAmount(amount, snapshot.Language, style.SalesAmount, 120, 15);
                if (count.Length > 0)
                {
                    GUILayout.Space(Px(5));
                    GUILayout.Label(count, style.SalesAmountCaption,
                        GUILayout.Width(Mathf.Ceil(style.SalesAmountCaption.CalcSize(new GUIContent(count)).x) + Px(2)),
                        GUILayout.Height(Mathf.Max(style.SalesAmount.lineHeight, Px(15))));
                }
            }
            else
                GUILayout.Label(T(quote == null ? "sales.calculating" : !available ? "sales.unavailable" : "sales.noData"),
                    style.SalesMetaRight, GUILayout.Width(Px(130)), GUILayout.Height(Mathf.Max(style.SalesAmount.lineHeight, Px(15))));
            GUILayout.EndHorizontal();

            GUILayout.Space(Px(4));

            // Line 2: Merchant funds (coins only, caption in tooltip) on left | Uniform [Map] [Mark] buttons on right
            float btnH = Px(26);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.BeginVertical(GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
            GUILayout.Space(Mathf.Max(0, Mathf.Round((btnH - Mathf.Max(style.SalesFunds.lineHeight, Px(12))) * .5f)));
            DrawAmount(seen ? offer.money : null, snapshot.Language, style.SalesFunds, 120, 12, T("sales.moneyCaption"));
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            if (navigation != null)
            {
                if (openNpcMap != null)
                {
                    bool enabled = GUI.enabled;
                    GUI.enabled = enabled && (canOpenNpcMap == null || canOpenNpcMap());
                    if (Notebook.Button(T("ui.map"), style.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(btnH)))
                        DeferUiChange(() => openNpcMap(offer.npc));
                    GUI.enabled = enabled;
                    GUILayout.Space(Px(5));
                }
                DrawBuyerMarker(offer, style, btnH);
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            if ((best || !available) && Event.current.type == EventType.Repaint)
            {
                var card = GUILayoutUtility.GetLastRect();
                var stripeColor = best ? NotebookPalette.Success : NotebookPalette.AmberEdge;
                GUI.DrawTexture(new Rect(card.x + Px(1), card.y + Px(2), Px(3), card.height - Px(4)), Theme.Fill(stripeColor));
            }
        }
        void DrawBuyerMarker(ItemSaleOffer offer, RecipeTheme style, float btnH)
        {
            bool marked = navigation.IsSelected(offer.npc) && navigation.Marked;
            if (Notebook.Button(T(marked ? "npc.clear" : "ui.marker"),
                marked ? style.RowButtonActive : style.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(btnH)))
            {
                if (marked) DeferUiChange(navigation.ClearMark);
                else DeferUiChange(() => navigation.Track(offer.npc));
            }
            if (!marked && Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = T("npc.markBuyerHint");
        }

        void DrawUnknownOffers(IGameSnapshotView snapshot, RecipeTheme style)
        {
            var unknown = observed.offers.Where(o => !o.canBuy.HasValue)
                .OrderBy(o => o.name, StringComparer.Ordinal).ToList();
            if (unknown.Count == 0) return;
            if (Notebook.Button(T("sales.unknownCount", unknown.Count) + "  " + NotebookLayout.DisclosureMark(unknownOpen),
                style.SalesSecondaryDisclosure, GUILayout.ExpandWidth(true), GUILayout.MinHeight(Px(28))))
                DeferUiChange(() => unknownOpen = !unknownOpen);
            if (!unknownOpen) return;
            foreach (var offer in unknown)
            {
                Notebook.BeginBlock(style.SalesRow);
                GUILayout.BeginHorizontal();
                DrawNpcPortrait(offer.npc);
                GUILayout.Label(NPCName(offer.npc), style.Title);
                GUILayout.EndHorizontal();
                var availability = NpcPresence.Read(offer.npc, snapshot.Weekday);
                string detail = SaleAvailabilityText(offer, availability, snapshot.Language);
                if (!string.IsNullOrEmpty(detail))
                {
                    float h = availability.State == NpcAvailabilityState.Present ? Px(20) : AvailabilityHeight(availability);
                    var rect = GUILayoutUtility.GetRect(0, h, GUILayout.ExpandWidth(true));
                    if (availability.State == NpcAvailabilityState.Present) GUI.Label(rect, detail, Theme.Meta);
                    else DrawAvailability(rect, availability, detail, singleLine: true);
                }
                Notebook.EndBlock();
            }
        }

        void DrawConditions(RecipeTheme style)
        {
            if (!recent) return;
            var conditions = observed.offers.Where(o => o.canBuy == false && o.requiredTier.HasValue)
                .OrderBy(o => o.requiredTier.Value).ThenBy(o => o.name, StringComparer.Ordinal).ToList();
            if (conditions.Count == 0) return;
            GUILayout.Space(Px(6));
            if (conditions.Count > 1 &&
                Notebook.Button(T("sales.conditions") + "  " + NotebookLayout.DisclosureMark(conditionsOpen),
                    style.SalesSecondaryDisclosure, GUILayout.ExpandWidth(true), GUILayout.MinHeight(Px(28))))
                DeferUiChange(() => conditionsOpen = !conditionsOpen);
            if (conditions.Count == 1 || conditionsOpen)
                foreach (var offer in conditions)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(offer.name, style.Detail, GUILayout.ExpandWidth(true));
                    GUILayout.Space(Px(12));
                    GUILayout.Label(T("sales.requiredTier", offer.requiredTier.Value), style.SalesMetaRight, GUILayout.ExpandWidth(false));
                    GUILayout.EndHorizontal();
                }
        }

        void DrawRoutes(ItemSaleSnapshot source, RecipeTheme style)
        {
            if (source.routes == null || source.routes.Count == 0) return;
            GUILayout.Space(Px(8));
            if (Notebook.Button(T("sales.otherRoutes") + "  " + NotebookLayout.DisclosureMark(routesOpen),
                style.SalesSecondaryDisclosure, GUILayout.ExpandWidth(true), GUILayout.MinHeight(Px(28))))
                DeferUiChange(() => routesOpen = !routesOpen);
            if (!routesOpen) return;
            foreach (var route in source.routes)
            {
                if (route == null) continue;
                string title = route.route == "tavern" ? T("sales.routeTavern")
                    : route.route == "inquisitorBuffet" ? T("sales.routeBuffet") : null;
                if (title == null) continue;
                Notebook.BeginBlock(style.SalesRow);
                GUILayout.BeginHorizontal();
                GUILayout.Label(title, style.Title, GUILayout.ExpandWidth(true));
                GUILayout.Space(Px(12));
                GUILayout.Label(RouteCondition(route), style.SalesMetaRight, GUILayout.ExpandWidth(false));
                GUILayout.EndHorizontal();
                if (route.availability != "completed" && route.availability != "unknown"
                    && route.requiredItems != null && route.requiredItems.Count > 0)
                {
                    GUILayout.Space(Px(2));
                    GUILayout.BeginHorizontal();
                    string bundle = T("sales.routeBundle");
                    float used = Mathf.Ceil(Theme.Meta.CalcSize(new GUIContent(bundle)).x) + Px(2);
                    GUILayout.Label(bundle, Theme.Meta, GUILayout.Width(used));
                    foreach (var part in route.requiredItems.Where(p => p != null && p.count > 0 && !string.IsNullOrEmpty(p.id)))
                    {
                        string caption = part.count.ToString(CultureInfo.InvariantCulture) + " × " + DisplayItemTitle(part.id);
                        int quality = KeeperRecipes.Quality(part.id);
                        float iconWidth = quality > 0 ? Px(16) : 0;
                        float captionWidth = Mathf.Min(Mathf.Ceil(style.Detail.CalcSize(new GUIContent(caption)).x) + Px(2),
                            Px(Presentation.NotebookWidth - 64 - 12) - iconWidth);
                        float width = captionWidth + iconWidth;
                        if (used + Px(12) + width > Px(Presentation.NotebookWidth - 64))
                        {
                            GUILayout.FlexibleSpace();
                            GUILayout.EndHorizontal();
                            GUILayout.BeginHorizontal();
                            used = 0;
                        }
                        GUILayout.Space(Px(12));
                        GUILayout.Label(caption, style.Detail, GUILayout.Width(captionWidth));
                        if (quality > 0)
                        {
                            var rect = GUILayoutUtility.GetRect(Px(16), Px(18), GUILayout.Width(Px(16)), GUILayout.Height(Px(18)));
                            DrawQualityIcon(rect, quality);
                            if (Event.current.type == EventType.Repaint && rect.Contains(Event.current.mousePosition))
                                HoverHint = T("quality." + quality);
                        }
                        used += Px(12) + width;
                    }
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                }
                Notebook.EndBlock();
            }
        }
        string RouteCondition(ItemSaleRoute route)
        {
            switch (route.condition)
            {
                case "stateUnknown": return T("sales.noData");
                case "dlcStories": return T("sales.routeDlc");
                case "tavernBuild": return T("sales.routeBuild");
                case "tavernStartSelling": return T("sales.routeStartSelling");
                case "tavernCellar": return T("sales.routeCellar");
                case "inquisitorProgress": return T("sales.routeProgress");
                case "inquisitorFinished": return T("sales.routeCompleted");
                case "inquisitorWeekly": return T("sales.routeWeekly");
                case "inquisitorSupplies": return T("sales.routeSupplies");
                case "inquisitorSupplied": return T("sales.routeSupplied");
            }
            return route.availability == "available" ? T("sales.routeAvailable")
                : route.availability == "locked" ? T("sales.routeLocked")
                : route.availability == "completed" ? T("sales.routeCompleted") : T("sales.noData");
        }
        static string SaleAvailabilityText(ItemSaleOffer offer, NpcAvailability availability, string language)
        {
            return availability.State == NpcAvailabilityState.Present ? availability.Place ?? offer.location
                : availability.Summary(language, includePlace: availability.State != NpcAvailabilityState.Closed);
        }
        ItemQualities Qualities(IGameSnapshotView snapshot, KeeperRecipes.Page page)
        {
            return index.Qualities(page.item).Union(ItemQualities.ForItem(page.item))
                .Union(ItemQualities.ForVariants(page.item, snapshot.InventoryIndex.WorldStock.Keys));
        }
        void DrawQualities(KeeperRecipes.Page page, string item, ItemQualities qualities)
        {
            if (qualities.Any)
            {
                for (int quality = 1; quality <= 3; quality++)
                {
                    if (!qualities.Contains(quality)) continue;
                    string id = KeeperRecipes.Family(page.item) + ":" + quality;
                    Rect rect;
                    if (qualities.Multiple || KeeperRecipes.Quality(item) == 0)
                    {
                        if (Notebook.Button(new GUIContent("", T("sales.chooseQuality", T("quality." + quality))), item == id ? Style.SelectedControl : Style.Control,
                            GUILayout.Width(Px(28)), GUILayout.Height(Px(30))) && item != id)
                            DeferUiChange(() => { page.saleItem = id; page.saleQuantity = 1; page.saleBuyer = null; });
                        rect = GUILayoutUtility.GetLastRect();
                    }
                    else rect = GUILayoutUtility.GetRect(Px(22), Px(30), GUILayout.Width(Px(22)), GUILayout.Height(Px(30)));
                    DrawQualityIcon(new Rect(rect.center.x - Px(8), rect.center.y - Px(9), Px(16), Px(18)), quality);
                    if (Event.current.type == EventType.Repaint && rect.Contains(Event.current.mousePosition))
                        HoverHint = T("quality." + quality);
                    GUILayout.Space(Px(4));
                }
                GUILayout.Space(Px(8));
            }
        }
        void DrawQuantity(KeeperRecipes.Page page, int quantity, long owned, long carried, RecipeTheme style)
        {
            int maximum = (int)Math.Min(owned, ItemSales.MaxQuotedQuantity);
            string stockHint = T("sales.stockSplit", carried, Math.Max(0, owned - carried));
            Rect sliderRect = GUILayoutUtility.GetRect(0, Px(30), GUILayout.ExpandWidth(true));
            int next = quantitySlider.Draw(sliderRect, quantity, maximum, style.SalesSlider, style.SalesSliderThumb, style.SalesSliderMark);
            QuantityHint(stockHint);
            if (quantitySlider.IsDragging) editingQuantity = false;
            if (next != quantity)
            {
                editingQuantity = false;
                DeferUiChange(() => page.saleQuantity = next);
            }

            string current = quantity.ToString(CultureInfo.InvariantCulture);
            GUILayout.Space(Px(6));
            bool focused = GUI.GetNameOfFocusedControl() == QuantityControl;
            var evt = Event.current;
            bool enter = focused && evt.type == EventType.KeyDown && (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter);
            bool escape = focused && evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape;
            if (enter || escape) evt.Use();
            if (!editingQuantity) quantityDraft = current;
            GUI.SetNextControlName(QuantityControl);
            quantityDraft = GUILayout.TextField(quantityDraft ?? current, 10, style.SalesInput,
                GUILayout.Width(Px(64)), GUILayout.Height(Px(30)));
            QuantityHint(stockHint);
            focused = GUI.GetNameOfFocusedControl() == QuantityControl;
            if (!escape && (enter || editingQuantity && !focused))
            {
                long value;
                if (long.TryParse(quantityDraft, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                {
                    int bounded = (int)Math.Max(1, Math.Min(value, maximum));
                    if (bounded != quantity) DeferUiChange(() => page.saleQuantity = bounded);
                }
                quantityDraft = current;
            }
            if (enter || escape)
            {
                quantityDraft = current;
                GUI.FocusControl(null);
                focused = false;
            }
            editingQuantity = focused;
            GUILayout.Space(Px(6));
            GUILayout.Label(T("sales.quantityStockTotal", owned), style.SalesStockCaption,
                GUILayout.ExpandWidth(false), GUILayout.Height(Px(30)));
        }

        void QuantityHint(string hint)
        {
            if (Event.current.type == EventType.Repaint
                && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = hint;
        }
        void DrawAmount(float? amount, string language, GUIStyle style, float width, float iconSize, string hintPrefix = null)
        {
            var rect = MoneyDisplay.Label(amount, language, style, width, iconSize);
            if (amount.HasValue && Event.current.type == EventType.Repaint && rect.Contains(Event.current.mousePosition))
            {
                string formatted = KeeperMoney.Format(amount.Value, language);
                HoverHint = string.IsNullOrEmpty(hintPrefix) ? formatted : hintPrefix + ": " + formatted;
            }
        }
    }
}
