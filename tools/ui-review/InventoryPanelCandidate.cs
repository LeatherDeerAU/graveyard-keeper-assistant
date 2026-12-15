using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using UnityEngine;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Persistence;

namespace KeeperAssistantMod.Features.Inventory
{
    public sealed class InventoryPanelCandidate : OverlayPanel
    {
        IGameSnapshotView cachedSnapshot;
        string cachedQuery, cachedExact;
        IEnumerable<string> cachedAccepted;
        List<SnapshotInventory.Entry> cachedItems;
        readonly IInventoryPanelState state;
        ItemBrowserTheme Style { get { return Presentation.Theme.Items; } }
        NotebookTheme Theme { get { return Presentation.Theme.Notebook; } }

        public InventoryPanelCandidate(OverlayPresentation presentation, IInventoryPanelState state) : base(presentation)
        {
            this.state = state;
        }
        public void Render(IGameSnapshotView s)
        {
            Notebook.BeginBlock(Style.Page);
            if (state.ReturnTab >= 0)
            {
                string title = state.ReturnTab == 1 ? state.ReturnTaskTitle(s) : null;
                string back = state.ReturnTab == 2 ? T("recipes.backRecipe") : state.ReturnTab == 1
                    ? !state.HasReturnTask ? T("inventory.backTask") : title == null ? T("quests.backList") : "‹  " + title
                    : T("inventory.backTask");
                float maxWidth = Px(520);
                string displayedBack = Notebook.FitSingleLine(back, Style.BackSingleLine, maxWidth);
                if (GUILayout.Button(displayedBack, Style.BackSingleLine, GUILayout.MaxWidth(maxWidth), GUILayout.Height(Px(28))))
                    DeferUiChange(() => state.BackFromStock(s));
                if (displayedBack != back && Event.current.type == EventType.Repaint
                    && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    HoverHint = back;
                GUILayout.Space(Px(8));
            }
            DrawFilter();
            DrawSearch();
            GUILayout.Space(Px(13));
            GUILayout.Label(T("review.inventoryScope", s.Stores.Count()), Theme.Meta);
            if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = T("inventory.scopeHint");
            GUILayout.Space(Px(8));
            if (cachedSnapshot != s || cachedQuery != state.List.query || cachedExact != state.ExactFilter || cachedAccepted != state.AcceptedItems)
            {
                cachedSnapshot = s;
                cachedQuery = state.List.query;
                cachedExact = state.ExactFilter;
                cachedAccepted = state.AcceptedItems;
                cachedItems = s.InventoryIndex.Search(cachedQuery, cachedExact, Name, cachedAccepted);
            }
            var items = cachedItems;
            foreach (var item in items.Take(state.List.limit))
            {
                bool open = state.ExpandedItem == item.id;
                if (open) Notebook.BeginBlock(Style.OpenCard);
                Rect icon;
                if (Notebook.ItemLink(Name(item.id), null, item.count.ToString(), open ? Style.FlatItemRow : Style.ItemRow,
                    out icon, open ? "▾" : "›"))
                    DeferUiChange(() => state.ToggleStockItem(item.id));
                DrawIcon(icon, item.id);
                if (open)
                {
                    GUILayout.Space(Px(8));
                    Notebook.Rule();
                    GUILayout.Space(Px(10));
                    DrawStockPlaces(s, item.id);
                    Notebook.EndBlock();
                }
                GUILayout.Space(Px(6));
            }
            if (items.Count == 0) DrawEmpty();
            if (items.Count > state.List.limit && GUILayout.Button(T("common.more"), Style.Control))
                DeferUiChange(() => state.List.limit += 60);
            if (state.MarkedContainerUnavailable(s))
            {
                GUILayout.Space(Px(10));
                GUILayout.Label(T("inventory.markerUnavailable"), Theme.Meta);
            }
            Notebook.EndBlock();
        }
        void DrawFilter()
        {
            if (state.ExactFilter == null) return;
            GUILayout.Label(T(state.ReturnTab == 2 ? "review.recipeFilter" : state.ReturnTab == 1
                ? "review.questFilter" : "review.itemFilter", Name(state.ExactFilter)), Theme.Title);
            if (state.AcceptedItems != null && state.AcceptedItems.Any())
                GUILayout.Label(T("review.acceptedQuality"), Theme.Meta);
            if (Notebook.SecondaryLink(T("review.showAllStock")))
                DeferUiChange(() => state.SearchStock(""));
            GUILayout.Space(Px(8));
        }
        void DrawSearch()
        {
            GUILayout.BeginHorizontal();
            string next = Notebook.SearchField("reviewStockSearchB", state.List.query,
                T(state.ExactFilter == null ? "recipes.search" : "review.searchAllStock"));
            bool clear = false;
            if (!string.IsNullOrEmpty(state.List.query))
            {
                GUILayout.Space(Px(8));
                clear = GUILayout.Button(new GUIContent("×", T("inventory.clear")), Style.Control, GUILayout.Width(Px(35)), GUILayout.Height(Px(35)));
            }
            GUILayout.EndHorizontal();
            if (clear || next != state.List.query)
                DeferUiChange(() => state.SearchStock(clear ? "" : next));
        }
        void DrawEmpty()
        {
            if (state.ExactFilter == null)
            {
                GUILayout.Label(T("common.empty"), Theme.Body);
                return;
            }
            Rect icon;
            Notebook.ItemLink(Name(state.ExactFilter), T("inventory.none"), "0", Style.ItemRow, out icon, "", interactive: false);
            DrawIcon(icon, state.ExactFilter);
        }
        void DrawStockPlaces(IGameSnapshotView s, string item)
        {
            Notebook.BeginBlock(Style.Places);
            DrawPlace(T("inventory.backpack"), s.InventoryIndex.InBackpack(item), null);
            foreach (var store in s.InventoryIndex.Places(item))
                DrawPlace(s.InventoryIndex.Label(store), s.InventoryIndex.InStore(store, item), store);
            Notebook.EndBlock();
        }
        void DrawPlace(string label, long count, Store store)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, Style.PlaceLabel, GUILayout.MinHeight(Px(32)));
            GUILayout.Space(Px(8));
            GUILayout.Label(count.ToString(), Theme.Count, GUILayout.Width(Px(65)), GUILayout.MinHeight(Px(32)));
            GUILayout.Space(Px(8));
            if (store == null) GUILayout.Space(Px(32));
            else
            {
                bool marked = state.IsMarked(store);
                var content = new GUIContent(marked ? "◆" : "◇", marked ? T("inventory.unmark") : T("inventory.mark"));
                if (GUILayout.Button(content, marked ? Style.SelectedControl : Style.Control, GUILayout.Width(Px(32)), GUILayout.Height(Px(32))))
                    DeferUiChange(() => state.ToggleMarker(store));
                if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    HoverHint = content.tooltip;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(6));
        }
    }
}
