using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using UnityEngine;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.Features.Inventory
{
    public sealed class InventoryPanel : OverlayPanel
    {
        internal System.Action<string> OpenErrand { get; set; }
        internal System.Func<bool> CanOpenErrand { get; set; }
        bool showErrandEntry;
        IGameSnapshotView cachedSnapshot;
        string cachedQuery, cachedExact;
        IEnumerable<string> cachedAccepted;
        List<SnapshotInventory.Entry> cachedItems;
        readonly List<ItemAmount> missingItems = new List<ItemAmount>();
        int cachedTotal, catalogGeneration;
        bool browsePlaces;
        string selectedPlace;
        float placesScroll, itemScroll, placeListScroll;
        List<SnapshotInventory.Entry> placeItems;
        List<StockPlace> places;
        sealed class StockPlace
        {
            public string key, label;
            public int rank;
            public Store store;
            public readonly List<SnapshotInventory.Entry> items = new List<SnapshotInventory.Entry>();
        }
        readonly IInventoryPanelState state;
        readonly IGoalsPanelState goals;
        readonly IRecipeLookup index;
        ItemBrowserTheme Style { get { return Presentation.Theme.Items; } }
        NotebookTheme Theme { get { return Presentation.Theme.Notebook; } }

        public InventoryPanel(OverlayPresentation presentation, IInventoryPanelState state, IGoalsPanelState goals, IRecipeLookup index) : base(presentation)
        {
            this.state = state;
            this.goals = goals;
            this.index = index;
        }
        public void Render(IGameSnapshotView s)
        {
            if (Event.current.type == EventType.Layout) showErrandEntry = CanOpenErrand != null && CanOpenErrand();
            Notebook.BeginBlock(Style.Page);
            bool rootIngredient = false;
            var ingredient = goals == null ? null : goals.GoalStockRequirement(out rootIngredient);
            bool fromBudget = goals != null && goals.FromBudget;
            var budget = fromBudget ? goals.BudgetStockLine : null;
            if (state.ReturnTab >= 0)
            {
                if (budget != null) GUILayout.BeginHorizontal();
                string title = state.ReturnTab == NotebookTab.Quests ? state.ReturnTaskTitle(s) : null;
                string back = fromBudget ? T("budget.back") : state.ReturnTab == NotebookTab.Recipes ? T("recipes.backRecipe") : state.ReturnTab == NotebookTab.Quests
                    ? !state.HasReturnTask ? T("inventory.backTask") : title == null ? T("quests.backList") : "‹  " + title
                    : state.ReturnTab == NotebookTab.Now ? GoalBackLabel(goals) : T("inventory.backTask");
                float maxWidth = Px(budget == null ? 520 : 330);
                string displayedBack = Notebook.FitSingleLine(back, Style.BackSingleLine, maxWidth);
                if (GUILayout.Button(displayedBack,
                    Style.BackSingleLine, GUILayout.MaxWidth(maxWidth), GUILayout.Height(Px(28))))
                    DeferUiChange(() => state.BackFromStock(s));
                if (displayedBack != back && Event.current.type == EventType.Repaint
                    && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    HoverHint = back;
                if (budget != null)
                {
                    GUILayout.FlexibleSpace();
                    if (Notebook.Button(T("goals.allStock"), Theme.Secondary, GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                        DeferUiChange(() => state.SearchStock(""));
                    GUILayout.EndHorizontal();
                }
                GUILayout.Space(Px(8));
            }
            bool canBrowsePlaces = ingredient == null && state.ExactFilter == null && state.AcceptedItems == null && state.ReturnTab < 0;
            if (canBrowsePlaces)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Toggle(!browsePlaces, T("inventory.byItem"), Style.Control, GUILayout.Height(Px(32))) && browsePlaces)
                    DeferUiChange(() => { placesScroll = state.List.y; browsePlaces = false; state.List.y = itemScroll; });
                if (GUILayout.Toggle(browsePlaces, T("inventory.byPlace"), Style.Control, GUILayout.Height(Px(32))) && !browsePlaces)
                    DeferUiChange(() => { itemScroll = state.List.y; browsePlaces = true; state.List.y = placesScroll; });
                GUILayout.EndHorizontal();
                GUILayout.Space(Px(7));
            }
            if (budget == null)
            {
                if (ingredient == null) DrawSearch(canBrowsePlaces && browsePlaces);
                else DrawGoalStock(goals, ingredient, rootIngredient);
                GUILayout.Space(Px(13));
            }
            if (cachedSnapshot != s || cachedQuery != state.List.query || cachedExact != state.ExactFilter ||
                cachedAccepted != state.AcceptedItems || catalogGeneration != index.Generation)
            {
                if (cachedSnapshot != s)
                    cachedTotal = s.InventoryIndex.WorldStock.Count(p => p.Value > 0);
                cachedSnapshot = s;
                cachedQuery = state.List.query;
                cachedExact = state.ExactFilter;
                cachedAccepted = state.AcceptedItems;
                catalogGeneration = index.Generation;
                cachedItems = s.InventoryIndex.Search(cachedQuery, cachedExact, DisplayItemTitle, cachedAccepted);
                missingItems.Clear();
                string query = (cachedQuery ?? "").Trim();
                if (cachedExact == null && query.Length >= 2)
                {
                    var exactItem = index.Item(query);
                    if (exactItem != null && KeeperRecipes.Quality(exactItem.id) > 0)
                    {
                        long count;
                        if (!s.InventoryIndex.WorldStock.TryGetValue(exactItem.id, out count) || count <= 0)
                            missingItems.Add(exactItem);
                    }
                    else
                    {
                        var stockedFamilies = new HashSet<string>(cachedItems.Select(i => KeeperRecipes.Family(i.id)));
                        missingItems.AddRange(index.Search(query, DisplayItemTitle)
                            .Where(i => !stockedFamilies.Contains(KeeperRecipes.Family(i.id))));
                    }
                }
            }
            var items = cachedItems;
            if (canBrowsePlaces && browsePlaces)
            {
                DrawPlaces(s);
                Notebook.EndBlock();
                return;
            }
            if (ingredient == null && budget == null)
            {
                bool filtered = !string.IsNullOrEmpty(state.List.query) || state.ExactFilter != null || state.AcceptedItems != null;
                string result = filtered ? T("inventory.foundFiltered", items.Count, cachedTotal) : T("inventory.found", cachedTotal);
                if (missingItems.Count > 0 || (state.ExactFilter != null && items.Count == 0))
                    result = T("inventory.inStockMatches", items.Count);
                GUILayout.Label(result, Theme.Meta);
                if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    HoverHint = T("inventory.scopeHint");
                GUILayout.Space(Px(8));
            }
            string budgetDetail = null, budgetCount = null;
            if (budget != null)
            {
                // A shared allocation can span qualities or be smaller than the physical stock.
                string ratio = KeeperText.Ratio(budget.world, budget.required);
                if (items.Count == 1 && items[0].count == budget.world &&
                    Theme.Count.CalcSize(new GUIContent(ratio)).x <= Px(Style.ItemRow.CountWidth))
                    budgetCount = ratio;
                budgetDetail = BudgetDetail(budget, budgetCount == null ? ratio : null);
                if (items.Count != 1)
                {
                    GUILayout.Label(budgetDetail, Theme.Body);
                    GUILayout.Space(Px(8));
                    budgetDetail = null;
                }
            }
            foreach (var item in items.Take(state.List.limit))
            {
                bool open = state.ExpandedItem == item.id;
                if (open) Notebook.BeginBlock(Style.OpenCard);
                Rect icon;
                var qualities = ItemQualities.ForItem(item.id);
                string detail = budgetDetail ?? (open ? null : StockLocation(s.InventoryIndex, item.id));
                if (Notebook.ItemLink(DisplayItemTitle(item.id), detail, budgetCount ?? item.count.ToString(), open ? Style.FlatItemRow : Style.ItemRow,
                    out icon, NotebookLayout.DisclosureMark(open), qualities: qualities, drawQuality: DrawQualityIcon, centerTextBlock: true,
                    countStyle: budgetCount == null ? null : Theme.ProgressCount(budget.world, budget.required)))
                    DeferUiChange(() => state.ToggleStockItem(item.id));
                DrawStockIcon(icon, item.id);
                if (open)
                {
                    GUILayout.Space(Px(8));
                    Notebook.Rule();
                    GUILayout.Space(Px(10));
                    DrawStockPlaces(s, item.id, ingredient == null || ingredient.accepted.Length > 1);
                    GUILayout.Space(Px(6));
                    DrawAboutItem(item.id);
                    Notebook.EndBlock();
                }
                GUILayout.Space(Px(6));
            }
            if (items.Count > state.List.limit && Notebook.Button(T("common.more"), Style.Control))
                DeferUiChange(() => state.List.limit += 60);
            if (items.Count == 0 && state.ExactFilter != null) DrawEmpty(state.ExactFilter);
            if (missingItems.Count > 0)
            {
                GUILayout.Space(Px(8));
                GUILayout.Label(T("inventory.missingCatalog"), Theme.Meta);
                GUILayout.Space(Px(8));
                foreach (var candidate in missingItems.Take(state.List.limit)) DrawEmpty(candidate.id);
                if (missingItems.Count > state.List.limit && Notebook.Button(T("common.more"), Style.Control))
                    DeferUiChange(() => state.List.limit += 60);
            }
            if (state.MarkedContainerUnavailable(s))
            {
                GUILayout.Space(Px(10));
                GUILayout.Label(T("inventory.markerUnavailable"), Theme.Meta);
            }
            Notebook.EndBlock();
        }
        static int MatchPlace(string query, params string[] labels)
        {
            if (string.IsNullOrEmpty(query)) return 0;
            int rank = 0;
            foreach (var value in labels)
            {
                string name = KeeperText.SearchSpelling(value);
                if (string.Equals(name, query, System.StringComparison.OrdinalIgnoreCase)) return 2;
                if (name.IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0) rank = 1;
            }
            return rank;
        }
        void DrawPlaceHit(StockPlace place)
        {
            string key = place.key;
            var row = GUILayoutUtility.GetRect(1, Px(36), GUILayout.ExpandWidth(true), GUILayout.Height(Px(36)));
            if (GUI.Button(row, GUIContent.none, Style.FlatItemRow.Background))
                DeferUiChange(() => { placeListScroll = state.List.y; selectedPlace = key; state.List.y = 0; });
            string action = T("inventory.openPlace") + "  ›";
            float w = Theme.Link.CalcSize(new GUIContent(action)).x + Px(5);
            string label = place.label + (place.items.Count == 0 ? " · " + T("inventory.emptyPlace") : "");
            var rect = new Rect(row.x + Px(6), row.center.y - Theme.Header.lineHeight / 2, Mathf.Max(1, row.width - w - Px(24)), Theme.Header.lineHeight + Px(2));
            string fit = Notebook.FitSingleLine(label, Theme.Header, rect.width);
            GUI.Label(rect, fit, Theme.Header);
            if (fit != label && row.Contains(Event.current.mousePosition)) HoverHint = label;
            GUI.Label(new Rect(row.xMax - w - Px(4), row.center.y - Theme.Link.lineHeight / 2 - Theme.Link.padding.top, w, Theme.Link.lineHeight + Theme.Link.padding.vertical + Px(2)), action, Theme.Link);
        }
        void DrawPlaces(IGameSnapshotView snapshot)
        {
            var inventory = snapshot.InventoryIndex;
            if (placeItems != cachedItems)
            {
                placeItems = cachedItems;
                var bag = new StockPlace { key = "", label = T("inventory.backpack") };
                var byStore = new Dictionary<Store, StockPlace>();
                string query = KeeperText.SearchSpelling((cachedQuery ?? "").Trim());
                foreach (var store in snapshot.Stores)
                {
                    string custom = state.StorageName(store.id);
                    string label = string.IsNullOrEmpty(custom) ? inventory.Label(store) : store.zone + " · " + custom;
                    byStore[store] = new StockPlace { key = store.id ?? inventory.Label(store), label = label, store = store,
                        rank = MatchPlace(query, custom, store.zone, label, inventory.Label(store), store.name) };
                }
                bool anyPlace = byStore.Values.Any(p => p.rank != 0);
                if (anyPlace)
                    foreach (var entry in inventory.Search("", null, DisplayItemTitle))
                        foreach (var store in inventory.Places(entry.id))
                            if (byStore[store].rank != 0) byStore[store].items.Add(entry);
                foreach (var item in cachedItems)
                {
                    if (inventory.InBackpack(item.id) > 0) bag.items.Add(item);
                    foreach (var store in inventory.Places(item.id))
                    {
                        if (byStore[store].rank == 0) byStore[store].items.Add(item);
                    }
                }
                places = byStore.Values
                    .OrderByDescending(p => p.rank)
                    .ThenBy(p => string.IsNullOrEmpty(p.store.zoneId))
                    .ThenBy(p => p.label)
                    .ThenBy(p => p.key)
                    .ToList();
                places.Insert(0, bag);
            }
            var selected = places.Find(p => p.key == selectedPlace);
            if (selectedPlace == null)
            {
                int direct = places.Count(p => p.rank != 0);
                if (direct > 0)
                {
                    GUILayout.Label(T("inventory.placeHits", direct), Style.RecipeSection);
                    GUILayout.Space(Px(4));
                    foreach (var match in places) if (match.rank != 0) DrawPlaceHit(match);
                    if (places.Any(p => p.rank == 0 && p.items.Count != 0))
                    {
                        GUILayout.Space(Px(10));
                        GUILayout.Label(T("inventory.contentHits"), Style.RecipeSection);
                    }
                }
                foreach (var place in places)
                {
                    if (place.rank != 0 || place.items.Count == 0) continue;
                    string key = place.key;
                    if (Notebook.NavigationRow(place.label, PlaceCaption(inventory, place), Presentation.Theme.Journal.TaskRow, Theme.Meta))
                        DeferUiChange(() => { placeListScroll = state.List.y; selectedPlace = key; state.List.y = 0; });
                    if (place.store != null && Event.current.type == EventType.Repaint && state.IsMarked(place.store))
                    {
                        // The same chest-and-pointer mark as the "Unmark" button, beside the row arrow.
                        var row = GUILayoutUtility.GetLastRect();
                        var mark = new Rect(row.xMax - Px(80), Mathf.Round(row.center.y - Px(16)), Px(32), Px(32));
                        Presentation.Theme.StorageMarker.DrawButtonIcon(mark, true);
                        if (mark.Contains(Event.current.mousePosition)) HoverHint = T("inventory.markedPlace");
                    }
                    GUILayout.Space(Px(4));
                }
                if (direct == 0 && cachedItems.Count == 0) GUILayout.Label(T("common.empty"), Theme.Meta);
                return;
            }
            if (Notebook.SecondaryLink(T("inventory.allPlaces")))
                DeferUiChange(() => { selectedPlace = null; state.List.y = placeListScroll; });
            if (selected == null) { GUILayout.Label(T("inventory.placeUnavailable"), Theme.Meta); return; }
            GUILayout.BeginHorizontal();
            GUILayout.Label(selected.label, Theme.Title);
            if (selected.store != null) DrawStorageMarker(selected.store, true);
            GUILayout.EndHorizontal();
            Notebook.Rule();
            if (selected.items.Count == 0)
            {
                bool empty = selected.rank > 0 || (string.IsNullOrWhiteSpace(cachedQuery) && string.IsNullOrEmpty(cachedExact));
                GUILayout.Label(T(empty ? "inventory.emptyPlace" : "common.empty"), Theme.Meta);
            }
            foreach (var item in selected.items.Take(state.List.limit))
            {
                Rect icon;
                long count = selected.store == null ? inventory.InBackpack(item.id) : inventory.InStore(selected.store, item.id);
                if (Notebook.ItemLink(DisplayItemTitle(item.id), null, count.ToString(), Style.FlatItemRow, out icon,
                    qualities: ItemQualities.ForItem(item.id), drawQuality: DrawQualityIcon))
                    DeferUiChange(() => state.OpenStockItem(item.id));
                DrawStockIcon(icon, item.id);
            }
            if (selected.items.Count > state.List.limit && Notebook.Button(T("common.more"), Style.Control))
                DeferUiChange(() => state.List.limit += 60);
        }
        string BudgetDetail(MaterialBudget.Line line, string worldRatio)
        {
            long missing = line.required - line.world;
            bool separate = !line.known || line.local != line.world;
            string status = missing == 0 ? T(separate ? "budget.enoughOverall" : "goals.stockEnough")
                : T(separate ? "budget.missingOverall" : "goals.stockMissing", missing);
            if (!separate)
                return worldRatio == null ? status : status + " · " + T("budget.world") + " " + worldRatio;
            string local = line.known ? KeeperText.Ratio(line.local, line.required) : "?";
            return status + " · " + (worldRatio == null ? T("budget.station") + " " + local : T("budget.stock", worldRatio, local));
        }
        void DrawGoalStock(IGoalsPanelState goals, GoalRequirement ingredient, bool rootIngredient)
        {
            var progress = goals.GoalProgress;
            var owner = rootIngredient ? progress : goals.ViewedGoalRecipe;
            long take = progress.SeparatePickupAmount(owner, ingredient) ?? ingredient.PickupRemaining;
            GUILayout.Label(take > 0
                ? T(ingredient.HasRemoteStock ? "goals.stockTakeMore" : "goals.stockMissing", take)
                : T("goals.stockEnough"), Theme.Title);
            string amount = T("goals.stockNeed", ingredient.carried, ingredient.required);
            if (ingredient.stationConfirmed && !ingredient.handcraft)
                amount = T("goals.stockNeedLocal", ingredient.carried, ingredient.station - ingredient.carried, ingredient.required);
            GUILayout.Label(amount, Theme.Meta);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(T("goals.allStock"), Theme.Secondary, GUILayout.ExpandWidth(false)))
                DeferUiChange(() => state.SearchStock(""));
            GUILayout.EndHorizontal();
        }
        void DrawSearch(bool byPlace)
        {
            string exact = state.ExactFilter;
            string shown = state.List.query;
            if (exact != null)
                shown = state.AcceptedItems == null ? GoalItemTitle(exact) : DisplayItemTitle(exact);
            GUILayout.BeginHorizontal();
            string next = Notebook.SearchField("stockSearch", shown, T(byPlace ? "inventory.placeSearch" : "recipes.search"));
            bool clear = false;
            if (exact != null)
            {
                GUILayout.Space(Px(8));
                clear = GUILayout.Button(T("inventory.clear"), Style.Control, GUILayout.ExpandWidth(false), GUILayout.Height(Px(35)));
            }
            else if (!string.IsNullOrEmpty(shown))
            {
                GUILayout.Space(Px(8));
                clear = GUILayout.Button(new GUIContent("×", T("inventory.clear")), Style.Control, GUILayout.Width(Px(35)), GUILayout.Height(Px(35)));
            }
            GUILayout.EndHorizontal();
            if (clear || next != (shown ?? ""))
                DeferUiChange(() => { if (byPlace) selectedPlace = null; state.SearchStock(clear ? "" : next); });
        }
        void DrawAboutItem(string item)
        {
            Notebook.Rule();
            GUILayout.Space(Px(6));
            if (showErrandEntry) GUILayout.BeginHorizontal();
            var row = GUILayoutUtility.GetRect(1, Px(36), GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            if (GUI.Button(row, GUIContent.none, Style.FlatItemRow.Background))
                DeferUiChange(() => state.OpenStockItem(item));
            GUI.Label(new Rect(row.x, row.y, row.width - Px(28), row.height), T("sales.about"), Style.StockAboutLink);
            GUI.Label(new Rect(row.xMax - Px(24), row.y, Px(24), row.height), "›", Theme.Arrow);
            if (showErrandEntry)
            {
                GUILayout.Space(Px(8));
                DrawStockErrand(item);
                GUILayout.EndHorizontal();
            }
        }
        void DrawEmpty(string item)
        {
            if (showErrandEntry) GUILayout.BeginHorizontal();
            Rect icon;
            var qualities = ItemQualities.ForItem(item);
            string action = index.Options(item).Count > 0 ? T("recipes.openItemRecipe") : T("sales.about");
            if (Notebook.ItemLink(DisplayItemTitle(item), action, "0", Style.ItemRow, out icon, "›",
                qualities: qualities, drawQuality: DrawQualityIcon))
                DeferUiChange(() => state.OpenStockItem(item));
            DrawStockIcon(icon, item);
            if (showErrandEntry)
            {
                GUILayout.Space(Px(8));
                DrawStockErrand(item);
                GUILayout.EndHorizontal();
            }
        }
        void DrawStockErrand(string item)
        {
            if (Notebook.Button(T("agent.errand.open"), Theme.Secondary, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                DeferUiChange(() => OpenErrand(item));
        }
        void DrawStockIcon(Rect icon, string item)
        {
            var qualities = ItemQualities.ForItem(item);
            Notebook.DrawItemIcon(icon, DrawIcon, item);
            if (Event.current.type == EventType.Repaint && icon.Contains(Event.current.mousePosition))
                HoverHint = DisplayItemTitle(item) + (qualities.Any ? "\n" + QualityHint(qualities, false) : "");
        }
        string StockLocation(SnapshotInventory inventory, string id)
        {
            var stores = inventory.Places(id);
            if (stores.Count == 0) return T("inventory.backpack");
            bool carried = inventory.InBackpack(id) > 0;
            if (stores.Count > 1 || carried)
            {
                // Name the places instead of counting them, largest stash first:
                // the collapsed row already answers "where is it?".
                var zones = stores.GroupBy(store => string.IsNullOrEmpty(store.zone) ? PlaceName(inventory, store) : store.zone)
                    .OrderByDescending(zone => zone.Sum(store => inventory.InStore(store, id)))
                    .ToList();
                var names = new List<string>();
                if (carried) names.Add(T("inventory.backpack"));
                if (stores.Count == 1) names.Add(FullPlaceName(inventory, stores[0]));
                else if (zones.Count == 1)
                    names.Add(zones[0].Key + " · " + string.Join(", ", zones[0]
                        .OrderByDescending(store => inventory.InStore(store, id)).Select(store => PlaceName(inventory, store)).ToArray()));
                else names.AddRange(zones.Select(zone => zone.Key));
                return string.Join(", ", names.ToArray());
            }
            return FullPlaceName(inventory, stores[0]);
        }
        string FullPlaceName(SnapshotInventory inventory, Store store)
        {
            string custom = state.StorageName(store.id);
            return string.IsNullOrEmpty(custom) ? inventory.Label(store) : store.zone + " · " + custom;
        }
        string PlaceName(SnapshotInventory inventory, Store store)
        {
            string custom = state.StorageName(store.id);
            return string.IsNullOrEmpty(custom) ? inventory.ShortLabel(store) : custom;
        }
        string PlaceCaption(SnapshotInventory inventory, StockPlace place)
        {
            // While searching, show what matched and how much of it is here.
            if (string.IsNullOrEmpty((state.List.query ?? "").Trim()) || place.items.Count > 2)
                return T("inventory.kinds", place.items.Count);
            return string.Join(", ", place.items.Select(item => DisplayItemTitle(item.id) + " · "
                + (place.store == null ? inventory.InBackpack(item.id) : inventory.InStore(place.store, item.id))).ToArray());
        }
        void DrawStockPlaces(IGameSnapshotView s, string item, bool showBackpack)
        {
            var inventory = s.InventoryIndex;
            // Largest stash first; ties keep the zone order shared with "By storage".
            var stores = inventory.Places(item).OrderByDescending(store => inventory.InStore(store, item)).ToList();
            if (!showBackpack && stores.Count == 0) return;
            Notebook.BeginBlock(Style.Places);
            if (showBackpack) DrawPlace(T("inventory.backpack"), inventory.InBackpack(item), null);
            foreach (var store in stores)
                DrawPlace(inventory.Label(store), inventory.InStore(store, item), store);
            Notebook.EndBlock();
        }
        void DrawPlace(string label, long count, Store store)
        {
            string customName = store == null ? null : state.StorageName(store.id);
            if (!string.IsNullOrEmpty(customName)) label = store.zone + " · " + customName;
            bool empty = count <= 0;
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, empty ? Style.EmptyPlaceLabel : Style.PlaceLabel, GUILayout.MinHeight(Px(32)));
            GUILayout.Space(Px(8));
            if (store != null)
            {
                DrawStorageMarker(store);
                GUILayout.Space(Px(8));
            }
            // Keep each location's quantity directly under the total, before the disclosure column.
            var row = Style.FlatItemRow;
            GUILayout.Label(count.ToString(), empty ? Style.EmptyPlaceCount : Theme.Count, GUILayout.Width(Px(row.CountWidth)), GUILayout.MinHeight(Px(32)));
            GUILayout.Space(Px(row.CountGap));
            GUILayout.Space(Px(row.IndicatorWidth));
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(6));
        }
        void DrawStorageMarker(Store store, bool wholeContainer = false)
        {
            bool marked = state.IsMarked(store);
            // "Unmark" already says what it does; only the mark action needs the on-screen explanation.
            var content = new GUIContent(T(marked ? "inventory.unmarkAction" : "inventory.markAction"),
                marked ? null : T("inventory.mark"));
            if (GUILayout.Button(content, marked ? Style.StorageUnmarkButton : Style.StorageMarkButton,
                GUILayout.Width(Px(126)), GUILayout.Height(Px(32))))
                DeferUiChange(() => state.ToggleMarker(store, wholeContainer));
            var button = GUILayoutUtility.GetLastRect();
            Presentation.Theme.StorageMarker.DrawButtonIcon(new Rect(button.x, button.y, Px(32), button.height), marked);
            if (Event.current.type == EventType.Repaint && button.Contains(Event.current.mousePosition))
                HoverHint = content.tooltip;
        }
    }
}
