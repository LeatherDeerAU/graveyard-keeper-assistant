using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using UnityEngine;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Persistence;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed class RecipesPanelBaseline : OverlayPanel
    {
        readonly RecipeChain chain;
        readonly IRecipesPanelState state;
        readonly IRecipeLookup index;
        readonly Action<string> openTechnology;
        bool focusSearch;
        IGameSnapshotView stationSnapshot;
        Recipe stationRecipe;
        int stationGeneration, stationAvailability;
        List<StationGuide> stationGuides;
        ItemBrowserTheme Style { get { return Presentation.Theme.Items; } }
        NotebookTheme Theme { get { return Presentation.Theme.Notebook; } }

        public RecipesPanelBaseline(OverlayPresentation presentation, IRecipesPanelState state, IRecipeLookup index, Action<string> openTechnology) : base(presentation)
        {
            this.state = state;
            this.index = index;
            this.openTechnology = openTechnology;
            chain = new RecipeChain(index);
        }
        string ItemTitle(string id) { return KeeperRecipes.Title(Name(id)); }
        string StationTitle(Recipe r)
        {
            return r.stations.Count == 0 ? KeeperRecipes.Title(r.name) : string.Join(" / ", r.stations.Select(StationName).Distinct().ToArray());
        }
        void OpenItem(string id, bool child)
        {
            DeferUiChange(() => state.OpenRecipe(id, child));
        }
        RecipeTheme recipeTheme;
        RecipeTheme RecipeStyle
        {
            get
            {
                if (recipeTheme == null || recipeTheme.Owner != Theme)
                    recipeTheme = new RecipeTheme(Theme);
                return recipeTheme;
            }
        }
        GUIStyle[] qualityBadges;
        NotebookTheme qualityBadgesOwner;
        // Kept from the retired game-styled theme so the baseline keeps its look.
        GUIStyle[] QualityBadges
        {
            get
            {
                if (qualityBadges == null || qualityBadgesOwner != Theme)
                {
                    qualityBadgesOwner = Theme;
                    var colors = new[] { new Color(.8f, .53f, .32f), new Color(.76f, .83f, .9f), new Color(1f, .8f, .3f) };
                    qualityBadges = new GUIStyle[3];
                    for (int i = 0; i < 3; i++)
                    {
                        qualityBadges[i] = new GUIStyle(Presentation.Theme.Heading) { fontSize = (int)Px(18) };
                        qualityBadges[i].normal.textColor = colors[i];
                    }
                }
                return qualityBadges;
            }
        }
        public void Render(IGameSnapshotView snapshot)
        {
            Notebook.BeginBlock(Style.Page);
            var page = state.Browser.page;
            if (page.item == null)
            {
                DrawSearch(); DrawSearchResults(); Notebook.EndBlock(); return;
            }
            DrawNavigation(state.Browser, page, snapshot);
            GUILayout.Space(Px(8));
            var chosen = KeeperRecipes.Selected(index.Options(page.item), page);
            if (chosen != null) page.recipe = chosen.id;
            var output = chosen == null ? null : KeeperRecipes.Output(chosen, page.item);
            DrawRecipeHeader(output == null ? page.item : output.id, output, snapshot, chosen == null || !chosen.building);
            string help = ItemKnowledge.Description(page.item, snapshot.Language);
            if (help != null || chosen == null)
            {
                GUILayout.Space(Px(12));
                GUILayout.Label(help ?? AcquireHint(page.item), Theme.Body);
            }
            if (chosen != null)
            {
                GUILayout.Space(Px(14));
                DrawMethods(page, chosen);
                foreach (var station in StationGuides(chosen, snapshot))
                    DrawStation(station, chosen.building);
                if (stationGuides.Count == 0) GUILayout.Label(StationTitle(chosen), Theme.Title);
                DrawTechnology(chosen);
                GUILayout.Space(Px(8));
                DrawMaterialsHeader(page, chosen);
                DrawIngredients(page, chosen, snapshot);
            }
            Notebook.EndBlock();
        }
        void DrawRecipeHeader(string item, ItemAmount output, IGameSnapshotView snapshot, bool showStock)
        {
            GUILayout.BeginHorizontal();
            DrawIcon(GUILayoutUtility.GetRect(Px(40), Px(44), GUILayout.Width(Px(40)), GUILayout.Height(Px(44))), item);
            GUILayout.Space(Px(12));
            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
            GUILayout.BeginHorizontal();
            GUILayout.Label(ItemTitle(item), Theme.Header);
            int quality = KeeperRecipes.Quality(item);
            if (quality > 0) GUILayout.Label(new GUIContent("★", QualityTitle(quality)), QualityBadges[quality - 1], GUILayout.Width(Px(24)));
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(3));
            GUILayout.BeginHorizontal();
            GUILayout.Label(output == null ? "" : output.uncertain || !string.IsNullOrEmpty(output.quantityRule)
                ? T("recipes.variableYield") : T("recipes.batch", output.count), RecipeStyle.Detail, GUILayout.ExpandWidth(false), GUILayout.MinHeight(Px(24)));
            if (showStock)
            {
                GUILayout.Space(Px(12));
                long count;
                snapshot.InventoryIndex.WorldStock.TryGetValue(item, out count);
                if (DrawLink(T("recipes.stockCount", count), "›", RecipeStyle.InlineLink, minHeight: 24))
                    DeferUiChange(() => state.OpenStock(item));
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }
        void DrawMethods(KeeperRecipes.Page page, Recipe chosen)
        {
            var methods = index.Methods(page.item);
            GUILayout.BeginHorizontal();
            GUILayout.Label(T(chosen.building ? "recipes.buildRequirements" : "recipes.craftRequirements"), RecipeStyle.Section, GUILayout.MinHeight(Px(32)));
            if (methods.Count > 1 && DrawLink(T("recipes.variants", methods.Count), state.MethodsOpen ? "▴" : "▾",
                RecipeStyle.Disclosure, muted: true))
                DeferUiChange(() => state.MethodsOpen = !state.MethodsOpen);
            GUILayout.EndHorizontal();
            DrawSectionRule();
            if (!state.MethodsOpen) return;
            foreach (var method in methods)
            {
                string label = StationTitle(method);
                if (methods.Count(r => StationTitle(r) == label) > 1)
                    label += " · " + string.Join(" + ", method.needs.Select(p => ItemTitle(p.id) + " × " + p.count).ToArray());
                bool selected = KeeperRecipes.Method(method) == KeeperRecipes.Method(chosen);
                if (GUILayout.Button(label, selected ? Style.SelectedMethod : Style.Method))
                    DeferUiChange(() =>
                    {
                        page.recipe = method.id; page.expanded.Clear(); state.MethodsOpen = false;
                        if (page.graph)
                            for (int i = 0; i < method.needs.Count; i++) page.expanded.Add("root/" + i);
                    });
                GUILayout.Space(Px(4));
            }
        }
        void DrawStation(StationGuide station, bool construction)
        {
            var building = station.Building;
            var item = building == null ? null : building.output.FirstOrDefault();
            string location = string.Join(" / ", station.Zones.Select(ItemLabels.ZoneName).ToArray());
            string status = T(station.Present ? "recipes.stationFound" : "recipes.stationMissing");
            string detail = location.Length == 0 ? "" : station.Present ? location : T("recipes.buildLocation", location);
            string title = construction && location.Length > 0 ? location : StationName(station.Id);
            if (construction && location.Length > 0)
            {
                detail = StationName(station.Id);
                status = T(station.Present ? "recipes.locationFound" : "recipes.locationMissing");
            }
            if (DrawRequirement(title, detail, status, item == null ? null : "›",
                item == null ? null : item.id, !station.Present) && item != null)
                DeferUiChange(() => { state.OpenRecipe(item.id, true); state.Browser.page.recipe = building.id; });
        }
        void DrawTechnology(Recipe chosen)
        {
            if (string.IsNullOrEmpty(chosen.technologyId) && chosen.unlocked) return;
            string title = string.IsNullOrEmpty(chosen.technology) ? T("recipes.access") : T("recipes.technologyTitle", chosen.technology);
            string status = T(chosen.unlocked ? "recipes.recipeOpen" : "recipes.recipeClosed");
            string action = string.IsNullOrEmpty(chosen.technologyId) ? null : "↗";
            if (DrawRequirement(title, "", status, action, null, !chosen.unlocked, technology: true))
                DeferUiChange(() => openTechnology(chosen.technologyId));
        }
        bool DrawRequirement(string title, string detail, string status, string action, string item, bool warning, bool technology = false)
        {
            Notebook.BeginBlock(RecipeStyle.RowLayout);
            GUILayout.BeginHorizontal();
            var icon = GUILayoutUtility.GetRect(Px(30), Px(36), GUILayout.Width(Px(30)), GUILayout.Height(Px(36)));
            GUILayout.Space(Px(8));
            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
            var label = action == null ? new GUIContent(title) : MarkedLabel(title, action, RecipeStyle.Title);
            var titleRect = GUILayoutUtility.GetRect(label, RecipeStyle.Title, GUILayout.ExpandWidth(true));
            GUILayout.Space(Px(4));
            GUILayout.BeginHorizontal();
            Rect detailRect = new Rect();
            if (detail.Length > 0)
            {
                detailRect = GUILayoutUtility.GetRect(new GUIContent(detail), RecipeStyle.RequirementDetail, GUILayout.ExpandWidth(false));
                GUILayout.Space(Px(8));
            }
            var statusStyle = warning ? RecipeStyle.WarningStatus : RecipeStyle.Status;
            var statusRect = GUILayoutUtility.GetRect(new GUIContent(status), statusStyle, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            Notebook.EndBlock();
            var row = GUILayoutUtility.GetLastRect();
            bool clicked = action != null && GUI.Button(row, GUIContent.none, RecipeStyle.Row);
            icon.y = row.center.y - icon.height / 2;
            if (item != null) DrawIcon(icon, item);
            else if (technology) DrawDrawTechnologyIcon(icon);
            else GUI.Label(icon, "◇", RecipeStyle.Symbol);
            GUI.Label(titleRect, label, RecipeStyle.Title);
            if (action != null) DrawIndicator(titleRect, label, action, RecipeStyle.Title, false, row.Contains(Event.current.mousePosition));
            if (detail.Length > 0) GUI.Label(detailRect, detail, RecipeStyle.RequirementDetail);
            GUI.Label(statusRect, status, statusStyle);
            return clicked;
        }
        GUIContent MarkedLabel(string text, string indicator, GUIStyle style)
        {
            float space = Mathf.Max(1, style.CalcSize(new GUIContent("\u00a0")).x - style.padding.horizontal);
            int reserve = Mathf.CeilToInt(RecipeStyle.Indicator.CalcSize(new GUIContent(indicator)).x / space);
            return new GUIContent(text + new string('\u00a0', reserve + 2));
        }
        void DrawIndicator(Rect rect, GUIContent label, string indicator, GUIStyle textStyle, bool muted, bool hover)
        {
            if (Event.current.type != EventType.Repaint) return;
            // Position the larger glyph after the final text line without changing
            // its font, line height or hit target. The label reserves its width.
            int index = label.text.TrimEnd('\u00a0').Length + 2;
            var cursor = textStyle.GetCursorPixelPosition(rect, label, index);
            var style = muted ? RecipeStyle.MutedIndicator : RecipeStyle.Indicator;
            var content = new GUIContent(indicator);
            var size = style.CalcSize(content);
            var marker = new Rect(Mathf.Round(cursor.x), Mathf.Round(cursor.y + (textStyle.lineHeight - size.y) / 2), size.x, size.y);
            style.Draw(marker, content, hover, false, false, false);
        }
        bool DrawLink(string text, string indicator, GUIStyle style, bool muted = false, int minHeight = 0)
        {
            var label = MarkedLabel(text, indicator, style);
            var rect = GUILayoutUtility.GetRect(label, style, GUILayout.ExpandWidth(false), GUILayout.MinHeight(Px(minHeight)));
            bool clicked = GUI.Button(rect, label, style);
            DrawIndicator(rect, label, indicator, style, muted, rect.Contains(Event.current.mousePosition));
            return clicked;
        }
        void DrawDrawTechnologyIcon(Rect rect)
        {
            if (Event.current.type != EventType.Repaint) return;
            float x = rect.center.x, y = rect.center.y;
            GUI.DrawTexture(new Rect(x - Px(3), y - Px(11), Px(6), Px(6)), RecipeStyle.TechnologyGlyph);
            GUI.DrawTexture(new Rect(x, y - Px(5), Px(1), Px(7)), RecipeStyle.TechnologyGlyph);
            GUI.DrawTexture(new Rect(x - Px(8), y + Px(1), Px(17), Px(1)), RecipeStyle.TechnologyGlyph);
            GUI.DrawTexture(new Rect(x - Px(8), y + Px(1), Px(1), Px(5)), RecipeStyle.TechnologyGlyph);
            GUI.DrawTexture(new Rect(x + Px(8), y + Px(1), Px(1), Px(5)), RecipeStyle.TechnologyGlyph);
            GUI.DrawTexture(new Rect(x - Px(10), y + Px(6), Px(5), Px(5)), RecipeStyle.TechnologyGlyph);
            GUI.DrawTexture(new Rect(x + Px(6), y + Px(6), Px(5), Px(5)), RecipeStyle.TechnologyGlyph);
        }
        void DrawSectionRule()
        {
            var rect = GUILayoutUtility.GetRect(1, Px(1), GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            GUI.DrawTexture(rect, RecipeStyle.SectionRule);
            GUILayout.Space(Px(5));
        }
        void DrawMaterialsHeader(KeeperRecipes.Page page, Recipe chosen)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("recipes.materials"), RecipeStyle.Section, GUILayout.MinHeight(Px(32)));
            if (chosen.needs.Count > 0 && DrawLink(T("recipes.chainToggle"), page.graph ? "▴" : "▾",
                RecipeStyle.Disclosure, muted: true))
                DeferUiChange(() =>
                {
                    page.graph = !page.graph;
                    if (page.graph)
                        for (int i = 0; i < chosen.needs.Count; i++) page.expanded.Add("root/" + i);
                });
            GUILayout.EndHorizontal();
            DrawSectionRule();
        }
        void DrawIngredients(KeeperRecipes.Page page, Recipe chosen, IGameSnapshotView snapshot)
        {
            var branches = page.graph ? chain.Get(page, chosen) : null;
            for (int i = 0; i < chosen.needs.Count; i++)
            {
                var need = chosen.needs[i];
                var ids = (need.acceptedItems != null && need.acceptedItems.Count > 0 ? need.acceptedItems : new[] { need.id }.ToList()).Distinct().ToArray();
                long backpack = ids.Sum(id => snapshot.InventoryIndex.InBackpack(id));
                long total = ids.Sum(id => { long value; snapshot.InventoryIndex.WorldStock.TryGetValue(id, out value); return value; });
                string detail = T("recipes.materialStock", backpack, Math.Max(0, total - backpack));
                if (need.acceptedItems != null && need.acceptedItems.Count > 0) detail = T("item.anyQuality") + " · " + detail;
                bool affectsQuality = index.QualityVariants(chosen, need, page.item).Count > 1
                    || (KeeperRecipes.Family(page.item) == "cup_beer" && KeeperRecipes.Family(need.id) == "hop_crop");
                DrawIngredient(need, need.uncertain ? "?" : need.count.ToString(), detail, affectsQuality);
                if (branches != null) DrawIngredientChain(branches[i]);
                GUILayout.Space(Px(5));
            }
            if (chosen.needs.Count == 0) GUILayout.Label(T("recipes.noIngredients"), RecipeStyle.Detail);
        }
        void DrawIngredientChain(RecipeChain.Branch branch)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(Px(38));
            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
            if (branch.recipe == null) GUILayout.Label(AcquireHint(branch.need.id), RecipeStyle.Detail);
            else if (branch.open)
            {
                GUILayout.Label(StationTitle(branch.recipe) + " · " + (branch.batches.HasValue
                    ? branch.batches + " × " + branch.output.count + " → " + (branch.batches.Value * branch.output.count)
                    : T("recipes.dependsOnYield")), RecipeStyle.Detail);
                if (branch.batches.HasValue)
                {
                    GUILayout.Space(Px(5));
                    DrawRecipeBranches(branch.children, 0);
                }
            }
            else if (DrawLink(T("recipes.chainToggle"), "▾", RecipeStyle.Disclosure, muted: true))
                DeferUiChange(() => state.Browser.page.expanded.Add(branch.key));
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(8));
        }
        void DrawIngredient(ItemAmount need, string amount, string detail, bool affectsQuality)
        {
            string item = need.id;
            var label = MarkedLabel(ItemTitle(item) + " ×\u00a0" + amount, "›", RecipeStyle.IngredientLink);
            var stockLabel = MarkedLabel(detail, "›", RecipeStyle.StockLink);
            Notebook.BeginBlock(RecipeStyle.IngredientLayout);
            GUILayout.BeginHorizontal();
            var icon = GUILayoutUtility.GetRect(Px(30), Px(32), GUILayout.Width(Px(30)), GUILayout.Height(Px(32)));
            GUILayout.Space(Px(8));
            GUILayoutUtility.GetRect(label, Theme.Title, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            GUILayout.EndHorizontal();
            var titleRow = GUILayoutUtility.GetLastRect();
            GUILayout.Space(Px(2));
            GUILayout.BeginHorizontal();
            GUILayout.Space(Px(38));
            var stockRow = GUILayoutUtility.GetRect(stockLabel, RecipeStyle.StockLink,
                GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false), GUILayout.MinHeight(Px(24)));
            GUILayout.EndHorizontal();
            Notebook.EndBlock();
            var row = GUILayoutUtility.GetLastRect();
            // The shared background groups the material; only the two links handle clicks.
            if (Event.current.type == EventType.Repaint && row.Contains(Event.current.mousePosition))
                GUI.DrawTexture(row, RecipeStyle.IngredientHover);
            if (GUI.Button(titleRow, label, RecipeStyle.IngredientLink)) OpenItem(item, true);
            if (GUI.Button(stockRow, stockLabel, RecipeStyle.StockLink))
                DeferUiChange(() => state.OpenMaterialStock(need));
            DrawIndicator(titleRow, label, "›", RecipeStyle.IngredientLink, false, titleRow.Contains(Event.current.mousePosition));
            DrawIndicator(stockRow, stockLabel, "›", RecipeStyle.StockLink, true, stockRow.Contains(Event.current.mousePosition));
            icon.y = titleRow.center.y - icon.height / 2;
            DrawRecipeItemIcon(icon, item, affectsQuality);
        }
        IEnumerable<StationGuide> StationGuides(Recipe chosen, IGameSnapshotView snapshot)
        {
            if (stationSnapshot != snapshot || stationRecipe != chosen || stationGeneration != index.Generation
                || stationAvailability != index.AvailabilityVersion)
            {
                stationSnapshot = snapshot;
                stationRecipe = chosen;
                stationGeneration = index.Generation;
                stationAvailability = index.AvailabilityVersion;
                stationGuides = chosen.stations.Distinct().Select(id => new StationGuide(id, snapshot, index)).ToList();
            }
            return stationGuides;
        }
        void DrawSearch()
        {
            GUILayout.BeginHorizontal();
            string next = Notebook.SearchField("reviewRecipeSearchA", state.List.query, T("recipes.search"));
            bool clear = false;
            if (!string.IsNullOrEmpty(state.List.query))
            {
                GUILayout.Space(Px(8));
                clear = GUILayout.Button(new GUIContent("×", T("recipes.clear")), Style.Control, GUILayout.Width(Px(35)), GUILayout.Height(Px(35)));
            }
            GUILayout.EndHorizontal();
            if (focusSearch && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl("reviewRecipeSearchA");
                focusSearch = false;
            }
            if (clear || next != state.List.query)
                DeferUiChange(() => state.SearchRecipes(clear ? "" : next));
        }
        void DrawSearchResults()
        {
            string query = (state.List.query ?? "").Trim();
            GUILayout.Space(Px(13));
            if (query.Length < 2)
            {
                GUILayout.Label(T("recipes.start"), Theme.Meta);
                return;
            }
            var matches = index.Search(query, ItemTitle);
            GUILayout.Label(T("recipes.found", matches.Count), Theme.Meta);
            GUILayout.Space(Px(8));
            foreach (var p in matches.Take(state.List.limit))
            {
                if (DrawItemLink(KeeperRecipes.Family(p.id), null, Style.ItemRow)) OpenItem(p.id, false);
                GUILayout.Space(Px(6));
            }
            if (matches.Count == 0) GUILayout.Label(T("common.empty"), Theme.Body);
            if (matches.Count > state.List.limit && GUILayout.Button(T("common.more"), Style.Control))
                DeferUiChange(() => state.List.limit += 16);
        }
        void DrawNavigation(KeeperRecipes.Browser browser, KeeperRecipes.Page page, IGameSnapshotView snapshot)
        {
            string back = browser.history.Count > 0 ? "‹  " + ItemTitle(browser.history[browser.history.Count - 1].item) : state.HasReturnTask ? T("recipes.backTask") : T("recipes.backSearch");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(back, Style.Back))
                DeferUiChange(() => { page.graph = false; state.BackRecipe(snapshot); focusSearch = state.Browser.page.item == null; });
            // The root recipe already has a back-to-search link. Other origins keep
            // their return path on the left and offer search separately on the right.
            if (browser.history.Count > 0 || state.HasReturnTask)
            {
                GUILayout.Space(Px(12));
                if (GUILayout.Button(T("recipes.openSearch"), Style.Back, GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => { state.SearchRecipes(state.List.query); focusSearch = true; });
            }
            GUILayout.EndHorizontal();
        }
        bool DrawItemLink(string id, string amount, NotebookItemStyle style, bool affectsQuality = false)
        {
            Rect icon;
            bool clicked = Notebook.ItemLink(ItemTitle(id), null, amount, style, out icon);
            DrawRecipeItemIcon(icon, id, affectsQuality);
            return clicked;
        }
        void DrawRecipeItemIcon(Rect icon, string id, bool affectsQuality)
        {
            int quality = KeeperRecipes.Quality(id);
            bool badge = affectsQuality || quality > 0;
            DrawIcon(new Rect(icon.x, icon.y, icon.width, icon.height - (badge ? Px(9) : 0)), id);
            if (badge)
            {
                var stars = new Rect(icon.x, icon.yMax - Px(11), icon.width, Px(13));
                if (affectsQuality)
                    for (int i = 0; i < 3; i++)
                        GUI.Label(new Rect(stars.x + i * stars.width / 3, stars.y, stars.width / 3, stars.height), "★", Style.QualityStars[i]);
                else GUI.Label(stars, "★", Style.QualityStars[quality - 1]);
                if (Event.current.type == EventType.Repaint && icon.Contains(Event.current.mousePosition))
                    HoverHint = affectsQuality ? T("recipes.qualityHint") : QualityTitle(quality);
            }
        }
        string QualityTitle(int quality) { return quality == 1 ? T("quality.1") : quality == 2 ? T("quality.2") : T("quality.3"); }
        void DrawRecipeBranches(IEnumerable<RecipeChain.Branch> branches, int depth)
        {
            var page = state.Browser.page;
            bool first = true;
            foreach (var branch in branches)
            {
                if (!first) Notebook.Rule(embossed: true);
                first = false;
                var need = branch.need;
                bool open = branch.open;
                Notebook.BeginBlock(depth == 0 ? Style.Page : Style.BranchIndent);
                GUILayout.BeginHorizontal();
                if (DrawItemLink(need.id, branch.required == 0 || need.uncertain ? "?" : branch.required.ToString(), Style.IngredientRow))
                    OpenItem(need.id, true);
                if (branch.recipe != null)
                {
                    GUILayout.Space(Px(6));
                    if (GUILayout.Button(new GUIContent(open ? "−" : "+", open ? T("recipes.collapse") : T("recipes.expand")),
                        open ? Style.SelectedControl : Style.Control, GUILayout.Width(Px(32)), GUILayout.Height(Px(32))))
                        DeferUiChange(() =>
                        {
                            if (open) page.expanded.Remove(branch.key);
                            else page.expanded.Add(branch.key);
                        });
                }
                GUILayout.EndHorizontal();
                if (open && branch.recipe != null)
                {
                    GUILayout.Space(Px(4));
                    GUILayout.Label(StationTitle(branch.recipe) + " · " + (branch.batches.HasValue
                        ? branch.batches + " × " + branch.output.count + " → " + (branch.batches.Value * branch.output.count)
                        : T("recipes.dependsOnYield")), Theme.Meta);
                    if (branch.batches.HasValue)
                    {
                        GUILayout.Space(Px(8));
                        Notebook.Rule();
                        GUILayout.Space(Px(6));
                        DrawRecipeBranches(branch.children, depth + 1);
                    }
                }
                Notebook.EndBlock();
                GUILayout.Space(Px(6));
            }
        }
    }
}
