using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;
using UnityEngine;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Persistence;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel : OverlayPanel
    {
        readonly RecipeChain chain;
        readonly ItemSalesPanel sales;
        readonly IRecipesPanelState state;
        readonly IGoalsPanelState goals;
        readonly IRecipeLookup index;
        readonly Action<string> openTechnology;
        SnapshotInventory ingredientInventory;
        Recipe ingredientRecipe;
        long[] ingredientCoverage;
        IGameSnapshotView stationSnapshot;
        Recipe stationRecipe;
        int stationGeneration, stationAvailability;
        int currentBatches = 1;
        string currentOutputId, currentRecipeId;
        float viewportHeight;
        KeeperRecipes.Page revealChoices;
        List<StationGuide> stationGuides;
        StationLocation singleStation;
        ItemBrowserTheme Style { get { return Presentation.Theme.Items; } }
        NotebookTheme Theme { get { return Presentation.Theme.Notebook; } }
        public RecipesPanel(OverlayPresentation presentation, IRecipesPanelState state, IGoalsPanelState goals, IRecipeLookup index,
            Action<string> openTechnology, KeeperAssistantMod.Game.NpcNavigation navigation = null,
            Action<string> openNpcMap = null, Func<bool> canOpenNpcMap = null) : base(presentation)
        {
            this.state = state;
            this.goals = goals;
            this.index = index;
            this.openTechnology = openTechnology;
            chain = new RecipeChain(index);
            sales = new ItemSalesPanel(presentation, state, index, navigation, openNpcMap, canOpenNpcMap);
        }
        string ItemTitle(string id) { return DisplayItemTitle(id); }
        string GrowingMethodTitle(Recipe r)
        {
            if (KeeperRecipes.IsManualPlanting(r))
            {
                string bed = r.stations.First(KeeperRecipes.IsGardenBed);
                if (bed == "garden_empty_stick") return T("recipes.bedWithSticks");
                if (bed == "vineyard_grapes_stick") return T("recipes.vineyardTrellis");
                return T("recipes.gardenBed");
            }
            if (r.stations.Count == 0) return null;
            if (r.stations.All(id => id.StartsWith("zombie_garden_desk", StringComparison.Ordinal))) return T("recipes.zombieFarm");
            if (r.stations.All(id => id.StartsWith("refugee_camp_garden_bed_", StringComparison.Ordinal))) return T("recipes.refugeeFarm");
            if (r.stations.All(id => id.StartsWith("zombie_vineyard_desk_", StringComparison.Ordinal))) return T("recipes.zombieVineyard");
            return null;
        }
        string KitchenTitle(Recipe r)
        {
            if (r.stations.Contains("cooking_table") || r.stations.Contains("cooking_table_2")) return T("recipes.homeKitchen");
            if (r.stations.Contains("refugee_camp_cooking_table") || r.stations.Contains("refugee_camp_cooking_table_2"))
                return T("recipes.campKitchen");
            return null;
        }
        string StationTitle(Recipe r)
        {
            return GrowingMethodTitle(r) ?? KitchenTitle(r) ?? (r.stations.Count == 0 ? KeeperRecipes.Title(r.name)
                : string.Join(" / ", r.stations.Select(StationName).Distinct().ToArray()));
        }
        void OpenItem(string id, bool child, int quantity = 0,
            string parentItem = null, string parentRecipe = null, int parentQuantity = 0)
        {
            DeferUiChange(() => state.OpenRecipe(id, child, quantity, parentItem, parentRecipe, parentQuantity));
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
        public void DrawFixedNavigation(IGameSnapshotView snapshot)
        {
            SampleErrandContext();
            if (ShowingErrand) { DrawErrandNavigation(); return; }
            var page = state.Browser.page;
            if (page.item == null) return;
            DrawNavigation(state.Browser, page, snapshot);
            var chosen = KeeperRecipes.Selected(index.Options(page.item), page);
            var output = chosen == null ? null : KeeperRecipes.Output(chosen, page.item);
            var uses = index.GroupedUses(UseItem(page, output), false);
            int useCount = uses.All.Count;
            DrawRecipeTabs(snapshot, page, chosen, uses, RecipeSection(page, chosen, useCount));
        }
        static string UseItem(KeeperRecipes.Page page, ItemAmount output)
        {
            return page.stockOrigin || KeeperRecipes.Quality(page.item) > 0 || output == null ? page.item : output.id;
        }
        static KeeperRecipes.Page.Section RecipeSection(KeeperRecipes.Page page, Recipe chosen, int useCount)
        {
            if (page.section == KeeperRecipes.Page.Section.Craft && chosen != null ||
                page.section == KeeperRecipes.Page.Section.Uses && useCount > 0 ||
                page.section == KeeperRecipes.Page.Section.Sale && (chosen == null || !chosen.building))
                return page.section;
            if (chosen != null) return KeeperRecipes.Page.Section.Craft;
            return useCount > 0 ? KeeperRecipes.Page.Section.Uses : KeeperRecipes.Page.Section.Sale;
        }
        Rect DrawItemHeader(IGameSnapshotView snapshot, KeeperRecipes.Page page, Recipe chosen, ItemAmount output, bool craft)
        {
            string item = output == null ? page.item : output.id;
            if (!craft)
                return DrawRecipeHeader(item, null, snapshot, page, chosen, null, ShowErrandEntry ? UseItem(page, output) : null);
            var pinned = output == null || goals == null ? null :
                goals.ResourceGoals.FirstOrDefault(g => !g.completed && g.recipe == chosen.id && g.item == output.id);
            var goal = goals == null ? null : goals.ActiveGoal;
            if (pinPage != null && (pinPage != page || pinDraftRecipe != chosen || output == null || pinDraftItem != output.id))
                CloseDraft();
            bool step = goal != null && output != null && page.stepGoalId == goal.id &&
                page.stepQuantity > 0 && output.id != goal.item;
            if (agentCardStatus != null && agentCardStatus.IsBusy)
                return DrawRecipeHeader(item, output, snapshot, page, chosen, null);
            if (agentCardOutcome || agentDraft && pinPage == page)
                return DrawRecipeHeader(item, output, snapshot, page, chosen, DrawOrderBack);
            bool agentBelow = CanDelegate && Presentation.NotebookWidth < (step ? 680 : 560);
            bool errandBelow = ShowErrandEntry && Presentation.NotebookWidth < (step ? 780 : 690);
            string errandItem = ShowErrandEntry ? UseItem(page, output) : null;
            var icon = DrawRecipeHeader(item, output, snapshot, page, chosen,
                () => DrawPinAction(page, chosen, output, goals, pinned, step, agentBelow), errandBelow ? null : errandItem);
            if (agentBelow || errandBelow)
            {
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                GUILayout.FlexibleSpace();
                if (errandBelow) DrawErrandEntry(errandItem);
                if (agentBelow)
                {
                    if (errandBelow) GUILayout.Space(Px(6));
                    DrawAgentEntry(page, chosen, output, pinned, 30);
                }
                GUILayout.EndHorizontal();
            }
            return icon;
        }
        public void MeasureViewport(Rect viewport) { viewportHeight = viewport.height; }
        public void Render(IGameSnapshotView snapshot, bool navigationFixed = false)
        {
            Notebook.BeginBlock(Style.Page);
            if (!navigationFixed) SampleErrandContext();
            if (ShowingErrand)
            {
                SampleAgentCraft(null, null, KeeperRecipes.Page.Section.Default);
                if (!navigationFixed) DrawErrandNavigation();
                DrawErrand(snapshot);
                Notebook.EndBlock();
                return;
            }
            var page = state.Browser.page;
            if (revealChoices != page || !state.MethodsOpen) revealChoices = null;
            if (page.item == null)
            {
                SampleAgentCraft(null, null, KeeperRecipes.Page.Section.Default);
                if (state.HasReturnStock && GUILayout.Button(T("sales.backStock"), Style.Back))
                    DeferUiChange(() => state.BackRecipe(snapshot));
                DrawSearch();
                DrawOtherAgentOrder();
                DrawNotebookJobs();
                DrawSearchResults(snapshot);
                Notebook.EndBlock();
                return;
            }
            var chosen = KeeperRecipes.Selected(index.Options(page.item), page);
            var output = chosen == null ? null : KeeperRecipes.Output(chosen, page.item);
            currentOutputId = output == null ? page.item : output.id;
            currentRecipeId = chosen == null ? null : chosen.id;
            var goal = goals == null ? null : goals.ActiveGoal;
            currentBatches = 1;
            if (chosen != null && output != null && page.stepGoalId != null && page.stepQuantity > 0)
            {
                long quantity = page.stepQuantity;
                if (goal != null && goal.craftOnly && page.stepGoalId == goal.id && chosen.id == goal.recipe &&
                    output.id == goal.item && goals.GoalProgress != null)
                    quantity = goals.GoalProgress.remaining;
                var batches = KeeperRecipes.Batches(chosen, output, quantity);
                if (batches.HasValue) currentBatches = (int)Math.Min(int.MaxValue, Math.Max(1, batches.Value));
            }
            var uses = index.GroupedUses(UseItem(page, output), false);
            int useCount = uses.All.Count;
            var section = RecipeSection(page, chosen, useCount);
            SampleAgentCraft(chosen, output, section);
            if (!navigationFixed)
            {
                DrawNavigation(state.Browser, page, snapshot);
                DrawRecipeTabs(snapshot, page, chosen, uses, section);
            }

            bool craft = section == KeeperRecipes.Page.Section.Craft;
            var rootIcon = DrawItemHeader(snapshot, page, chosen, output, craft);
            DrawOtherAgentOrder();
            string help = ItemKnowledge.Description(page.item, snapshot.Language);
            if (craft)
                DrawCraft(snapshot, page, chosen, rootIcon, help);
            else
            {
                GUILayout.Space(Px(8));
                DrawSectionRule();
                if (chosen == null)
                {
                    if (help != null) DrawRecipeInfo(help);
                    else
                    {
                        string hint = AcquireHint(page.item);
                        if (hint != null) GUILayout.Label(hint, Theme.Meta);
                    }
                }
                if (section == KeeperRecipes.Page.Section.Uses) DrawUses(page, uses);
                else sales.Render(snapshot, page, RecipeStyle);
            }
            Notebook.EndBlock();
        }
        void DrawRecipeTabs(IGameSnapshotView snapshot, KeeperRecipes.Page page, Recipe chosen, RecipeUseGroups uses,
            KeeperRecipes.Page.Section section)
        {
            bool hasCraft = chosen != null;
            bool hasUses = uses.All.Count > 0;
            bool hasSale = chosen == null || !chosen.building;
            int tabCount = (hasCraft ? 1 : 0) + (hasUses ? 1 : 0) + (hasSale ? 1 : 0);
            if (tabCount < 2) return;

            GUILayout.BeginHorizontal(RecipeStyle.TabBar);
            if (hasCraft) SectionButton(page, section, KeeperRecipes.Page.Section.Craft, T("ui.craft"));
            if (hasUses)
            {
                if (hasCraft) GUILayout.Space(Px(3));
                SectionButton(page, section, KeeperRecipes.Page.Section.Uses, uses.Craft.Count > 0 ? T("ui.uses", uses.Craft.Count) : T("inspect.uses"));
            }
            if (hasSale)
            {
                if (hasCraft || hasUses) GUILayout.Space(Px(3));
                var quote = snapshot.Sales;
                var count = quote != null && quote.complete && quote.IsCurrent(ItemSales.Item(page), quote.quantity, DateTime.UtcNow)
                    ? quote.offers.Count(o => o.canBuy == true).ToString() : "…";
                SectionButton(page, section, KeeperRecipes.Page.Section.Sale, T("ui.sell", count));
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(10));
        }
        void DrawCraft(IGameSnapshotView snapshot, KeeperRecipes.Page page, Recipe chosen, Rect rootIcon, string help)
        {
            float treeTop = rootIcon.yMax;
            GUILayout.Space(Px(8));
            // The form interrupts the trunk while open, keeping its controls clear.
            RefreshPreview(snapshot, chosen, page);
            SampleAgentDraft(snapshot);
            if (agentCardStatus != null && agentCardStatus.IsBusy)
            {
                DrawAgentOrder(agentCardStatus);
                return;
            }
            if (agentCardOutcome)
            {
                DrawAgentOutcome(page, chosen);
                return;
            }
            if (agentDraft && pinPage == page)
            {
                DrawAgentDraft(snapshot);
                return;
            }
            if (pinPage != null)
            {
                treeTop = DrawPinDraft(goals);
                if (draft != null && !draft.uncertain && draft.countsOutputStock && draft.remaining == 0)
                {
                    GUILayout.Label(T("recipes.previewNoMaterials"), Theme.Meta);
                    return;
                }
            }
            var methods = index.Methods(page.item, page.preferExact);
            if (chosen.building)
            {
                if (DrawConstructionSites(page, chosen, methods, snapshot)) return;
                GUILayout.Space(Px(8));
            }
            if (ingredientInventory != snapshot.InventoryIndex || ingredientRecipe != chosen)
            {
                ingredientInventory = snapshot.InventoryIndex;
                ingredientRecipe = chosen;
                ingredientCoverage = KeeperRecipes.CarriedForRecipe(chosen, ingredientInventory);
            }
            UpdateGathering(chosen, snapshot);
            var branches = chain.Get(page, chosen);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (!chosen.building) GUILayout.Space(Px(34));
            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
            GUILayout.BeginHorizontal();
            bool table = !page.graph && chosen.needs.Count > 0;
            bool separate = table && Presentation.NotebookWidth < 610 && !BatchTable;
            string heading = T("recipes.materials");
            if (!BatchTable && !page.graph)
                heading += " · " + T(chosen.building ? "recipes.gatherBuild" : "recipes.gatherOne");
            GUILayout.Label(heading, RecipeStyle.Section, GUILayout.Height(Px(24)));
            bool chainAvailable = branches.Any(CanExpand);
            if (table && !separate) DrawMaterialHeadings();
            if (chainAvailable) DrawChainToggle(page, chosen, table && !separate);
            else if (table && !separate) GUILayout.Space(ActionColumn);
            GUILayout.EndHorizontal();
            if (separate)
            {
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                DrawMaterialHeadings();
                GUILayout.Space(ActionColumn);
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(Px(6));
            if (gathering.variableCost) GUILayout.Label(T("recipes.gatherVariable"), Theme.Meta);
            if (!gathering.knownAccess) GUILayout.Label(T("recipes.gatherUnknown"), Theme.Meta);
            DrawRecipeBranches(branches, chosen.building ? (float?)null : rootIcon.center.x, treeTop, chosen);
            if (!page.graph && gathering.CoveredHere) DrawLocalOrigins(page, snapshot);
            if (chosen.needs.Count == 0) GUILayout.Label(T("recipes.noIngredients"), RecipeStyle.Detail);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            if (!chosen.building)
            {
                GUILayout.Space(Px(10));
                DrawManufacturingPlace(page, chosen, methods, snapshot);
            }
            if (help != null)
            {
                GUILayout.Space(Px(10));
                DrawRecipeInfo(help);
            }
            if (chosen.building) DrawStationDetail(chosen, snapshot, null);
        }
        void DrawRecipeInfo(string help)
        {
            GUILayout.BeginVertical(RecipeStyle.InfoBanner);
            GUILayout.Label(help, Theme.Body);
            GUILayout.EndVertical();
        }
        void SectionButton(KeeperRecipes.Page page, KeeperRecipes.Page.Section current, KeeperRecipes.Page.Section section, string text)
        {
            if (Notebook.Button(text, current == section ? RecipeStyle.TabActive : RecipeStyle.TabInactive,
                GUILayout.ExpandWidth(true), GUILayout.Height(Px(28))) && current != section)
                DeferUiChange(() =>
                {
                    page.section = section;
                    CloseDraft();
                    state.List.y = 0;
                });
        }
        bool DrawCenteredButton(string label, GUIStyle style, float slotHeight, float buttonHeight, float minWidth = 0)
        {
            var content = new GUIContent(label);
            float w = Mathf.Max(minWidth, Mathf.Ceil(style.CalcSize(content).x));
            var slot = GUILayoutUtility.GetRect(w, slotHeight, GUILayout.Width(w), GUILayout.Height(slotHeight));
            var rect = new Rect(slot.x, slot.y + Mathf.Round((slot.height - buttonHeight) * .5f), slot.width, buttonHeight);
            return Notebook.Focus(rect, GUI.Button(rect, content, style));
        }
        void DrawManufacturingPlace(KeeperRecipes.Page page, Recipe chosen, IList<Recipe> methods, IGameSnapshotView snapshot)
        {
            if (!ReferenceEquals(choiceSource, methods))
            {
                var first = methods.FirstOrDefault();
                commonStation = first != null && first.stations.Count > 0 && methods.All(r =>
                    r.stations.SequenceEqual(first.stations) && StationTitle(r) == StationTitle(first));
                orderedChoices = methods.Count > 1 ? methods.OrderBy(method => MethodStatus(method) != null).ToList() : methods;
                stationGroups = orderedChoices.GroupBy(StationTitle).ToList();
                choiceSource = methods;
            }
            string growing = GrowingMethodTitle(chosen);
            StationGuides(chosen, snapshot);
            var direct = KeeperRecipes.IsManualPlanting(chosen) ? null : singleStation;
            string place = direct == null ? PlaceHeading(chosen, growing) : StationName(direct.objId);
            GUILayout.BeginVertical(RecipeStyle.StationCard);
            DrawPlaceSelector(page, place, methods.Count, chosen, direct, snapshot);
            DrawPlaceDetails(chosen, growing, place, direct);
            GUILayout.EndVertical();
            var card = GUILayoutUtility.GetLastRect();
            if (Event.current.type == EventType.Repaint)
            {
                Color accent = MissingStation(chosen) ? NotebookPalette.Amber : NotebookPalette.AmberEdge;
                GUI.DrawTexture(new Rect(card.x + Px(1), card.y + Px(2), Px(3), card.height - Px(4)), Theme.Fill(accent));
            }
            if (methods.Count > 1 && state.MethodsOpen)
            {
                bool sharedPlace = commonStation && (direct != null || place == StationTitle(chosen));
                DrawMethodChoices(page, chosen, sharedPlace);
                if (revealChoices == page && Event.current.type == EventType.Repaint)
                {
                    revealChoices = null;
                    var last = GUILayoutUtility.GetLastRect();
                    // Reveal the first entries while keeping as much of the recipe in view as possible.
                    float bottom = Mathf.Min(last.yMax, card.yMax + Mathf.Min(Px(86), viewportHeight * .25f));
                    if (bottom > card.yMax)
                        GUI.ScrollTo(Rect.MinMaxRect(card.x, card.yMin, card.x + 1, bottom));
                }
            }
        }

        KeeperRecipes.Page rankedPage;
        RecipeUseGroups rankedUses;
        List<RecipeUse> crafts, buildings;
        string UseIngredient(KeeperRecipes.Page page)
        {
            return page.stockOrigin || KeeperRecipes.Quality(page.item) > 0 ? page.item : currentOutputId;
        }
        void DrawUses(KeeperRecipes.Page page, RecipeUseGroups direct)
        {
            string item = UseIngredient(page);
            if (direct.All.Count == 0) return;
            // Keep rows stable while a page is open, including when a worker finishes a batch.
            if (rankedPage != page || rankedUses != direct)
            {
                rankedPage = page;
                rankedUses = direct;
                crafts = direct.RankedCraft(state.CraftCounts);
                buildings = direct.Craft.Where(u => u.Recipe.building)
                    .OrderBy(u => ItemTitle(u.Output.id), StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(u => u.Output.id, StringComparer.Ordinal).ToList();
            }
            if (crafts.Count > 0)
            {
                if (DrawUseDisclosureBar(T("ui.craft"), crafts.Count, page.showCraftUses))
                    DeferUiChange(() => page.showCraftUses = !page.showCraftUses);
                if (page.showCraftUses)
                {
                    GUILayout.Space(Px(4));
                    DrawUseList(page, crafts, Math.Max(4, page.directUseLimit), n => page.directUseLimit = n);
                }
            }
            if (buildings.Count > 0)
            {
                if (crafts.Count > 0 && DrawUseDisclosureBar(T("recipes.buildingUses"), buildings.Count, page.showBuildings))
                    DeferUiChange(() => page.showBuildings = !page.showBuildings);
                if (crafts.Count == 0 || page.showBuildings)
                    DrawUseList(page, buildings, Math.Max(4, page.buildingUseLimit), n => page.buildingUseLimit = n);
            }
            // The tab counts only direct crafting and buildings.
            var indirect = index.GroupedUses(item, true);
            if (direct.Craft.Count > 0 && (direct.Research.Count > 0 || indirect.All.Count > 0))
            {
                GUILayout.Space(Px(8));
                Notebook.Rule();
            }
            if (direct.Research.Count > 0)
            {
                if (direct.Craft.Count > 0 && DrawUseDisclosureBar(T("recipes.studyUses"), direct.Research.Count, page.showStudyUses, related: true))
                    DeferUiChange(() => page.showStudyUses = !page.showStudyUses);
                if (direct.Craft.Count == 0 || page.showStudyUses)
                    DrawUseList(page, direct.Research, Math.Max(5, page.studyUseLimit), n => page.studyUseLimit = n);
            }
            if (indirect.Craft.Count > 0)
            {
                if (DrawUseDisclosureBar(T("recipes.through"), indirect.Craft.Count, page.showIndirectUses, related: true))
                    DeferUiChange(() => page.showIndirectUses = !page.showIndirectUses);
                if (page.showIndirectUses)
                {
                    GUILayout.Space(Px(4));
                    DrawUseList(page, indirect.Craft, Math.Max(5, page.indirectUseLimit),
                        n => page.indirectUseLimit = n, indirect.NearbyCraftCount);
                }
            }
            int studyCount = indirect.Research.Count;
            if (studyCount > 0)
            {
                if (DrawUseDisclosureBar(T("recipes.studyChains"), studyCount, page.showStudyChains, related: true))
                    DeferUiChange(() => page.showStudyChains = !page.showStudyChains);
                if (page.showStudyChains)
                {
                    GUILayout.Space(Px(4));
                    DrawUseList(page, indirect.Research,
                        Math.Max(5, page.studyChainLimit), n => page.studyChainLimit = n, indirect.NearbyStudyCount);
                }
            }
        }
        void DrawUseList(KeeperRecipes.Page page, IList<RecipeUse> uses, int limit, Action<int> setLimit, int nearbyCount = -1)
        {
            bool firstLayer = nearbyCount > 0 && nearbyCount < uses.Count && limit == 5;
            int visibleCount = firstLayer ? nearbyCount : Math.Min(limit, uses.Count);
            // Long dependency chains are available on request. The first look shows one intermediate.
            if (firstLayer) visibleCount = Math.Min(nearbyCount, 8);
            for (int i = 0; i < visibleCount; i++)
            {
                var use = uses[i];
                bool indirect = use.Via.Length > 0;
                string path = indirect ? string.Join(" → ", new[] { page.item }.Concat(use.Via)
                    .Select(GoalItemTitle).ToArray()) : null;
                if (use.RequiresStudyReward)
                    path = indirect ? T("recipes.viaStudyReward", path) : T("recipes.studyReward");
                string title = ItemTitle(use.Output.id);
                string size = use.BuildingSize();
                if (size != null) title += " · " + size;
                if (!indirect)
                {
                    var ingredient = UseIngredient(page);
                    var amount = use.InputCount(ingredient);
                    string cost = ItemTitle(ingredient) + " × " + (amount.HasValue ? amount.Value.ToString() : "?");
                    path = path == null ? cost : cost + " · " + path;
                }
                Rect icon;
                if (Notebook.ItemLink(title, path, null, RecipeStyle.UseRow, out icon,
                    centerTextBlock: true,
                    qualities: ItemQualities.ForPart(use.Output), drawQuality: DrawQualityIcon))
                    DeferUiChange(() =>
                    {
                        state.OpenRecipe(use.Output.id, true);
                        state.Browser.page.recipe = use.Recipe.id;
                    });
                Notebook.DrawItemIcon(icon, DrawIcon, use.Output.id);
                GUILayout.Space(Px(4));
            }
            if (uses.Count <= visibleCount) return;
            string more = firstLayer && visibleCount == nearbyCount ? T("recipes.longerChains") :
                T("recipes.moreUses", uses.Count - visibleCount);
            if (DrawUseDisclosure(more, false, nested: nearbyCount >= 0))
                DeferUiChange(() => setLimit(Math.Max(limit, visibleCount) + 10));
        }
        bool DrawUseDisclosureBar(string title, int count, bool expanded, bool related = false)
        {
            GUILayout.Space(Px(8));
            string label = title + " (" + count + ")";
            var style = related ? RecipeStyle.RelatedBar : RecipeStyle.DisclosureBar;
            var rect = GUILayoutUtility.GetRect(0, style.fixedHeight, GUILayout.ExpandWidth(true), GUILayout.Height(style.fixedHeight));
            bool pressed = Notebook.Focus(rect, GUI.Button(rect, label, style));
            if (Event.current.type == EventType.Repaint)
            {
                var markRect = new Rect(rect.xMax - Px(28), rect.y, Px(24), rect.height);
                GUI.Label(markRect, NotebookLayout.DisclosureMark(expanded), RecipeStyle.Symbol);
            }
            return pressed;
        }
        bool DrawUseDisclosure(string title, bool expanded, bool nested = false)
        {
            GUILayout.Space(Px(4));
            GUILayout.BeginHorizontal();
            if (nested)
                GUILayout.Space(Px(RecipeStyle.UseRow.IconSize + 8) - RecipeStyle.Disclosure.padding.left);
            bool pressed = Notebook.Button(title + "  " + NotebookLayout.DisclosureMark(expanded), RecipeStyle.Disclosure,
                GUILayout.ExpandWidth(false), GUILayout.Height(Px(28)));
            GUILayout.EndHorizontal();
            return pressed;
        }

        Rect DrawRecipeHeader(string item, ItemAmount output, IGameSnapshotView snapshot, KeeperRecipes.Page page, Recipe chosen,
            Action pinAction, string errandItem = null)
        {
            bool variable = output != null && (output.uncertain || output.count <= 0 || !string.IsNullOrEmpty(output.quantityRule));
            string amount = output == null ? null : variable ? "?" : output.count.ToString();
            string countHint = output == null ? null : variable ? ItemTitle(item) + "\n" + T("recipes.variableYield")
                : T("recipes.outputCount", ItemTitle(item), amount);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            float iconSize = Px(48);
            var icon = GUILayoutUtility.GetRect(iconSize, iconSize, GUILayout.Width(iconSize), GUILayout.Height(iconSize));
            DrawItemSlot(icon, item, amount, output == null ? ItemQualities.ForItem(item) : ItemQualities.ForPart(output),
                countHint, group: output != null && output.acceptedItems != null && output.acceptedItems.Count > 0);
            GUILayout.Space(Px(12));
            bool showStock = chosen == null || !chosen.building;
            // The font ascenders and descenders already separate these two lines.
            float textHeight = Theme.Header.lineHeight + (showStock ? RecipeStyle.HeaderStock.lineHeight : 0);
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            GUILayout.Space(Mathf.Max(0, Mathf.Round((iconSize - textHeight) * .5f)));
            if (pinAction != null && !agentDraft && !agentCardOutcome && MissingStation(chosen))
            {
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                GUILayout.Label(ItemTitle(item), Theme.Header, GUILayout.ExpandWidth(false));
                GUILayout.Space(Px(8));
                GUILayout.Label(T("ui.noStation"), RecipeStyle.MissingStationBadge, GUILayout.ExpandWidth(false));
                GUILayout.EndHorizontal();
            }
            else GUILayout.Label(ItemTitle(item), Theme.Header);
            if (showStock)
            {
                long count = 0;
                long carried = 0;
                if (!page.stockOrigin)
                {
                    foreach (var id in KeeperRecipes.FamilyItems(page.item))
                    {
                        long quantity;
                        if (snapshot.InventoryIndex.WorldStock.TryGetValue(id, out quantity)) count += quantity;
                        carried += snapshot.InventoryIndex.InBackpack(id);
                    }
                }
                else
                {
                    string exact = ItemSales.Item(page);
                    snapshot.InventoryIndex.WorldStock.TryGetValue(exact, out count);
                    carried = snapshot.InventoryIndex.InBackpack(exact);
                }
                string stock = T("sales.stock", carried, Math.Max(0, count - carried));
                if (pinAction == null && (page.section == KeeperRecipes.Page.Section.Sale || chosen == null &&
                    index.GroupedUses(UseItem(page, output), false).All.Count == 0))
                {
                    string named = stock + "    " + T("sales.viewStock");
                    if (RecipeStyle.HeaderStock.CalcSize(new GUIContent(named + "  ›")).x < Px(Presentation.NotebookWidth - 152))
                        stock = named;
                }
                if (DrawLink(stock, "›", RecipeStyle.HeaderStock))
                    DeferUiChange(() => state.ViewItemStock(ItemSales.Item(page)));
            }
            GUILayout.EndVertical();
            if (errandItem != null)
            {
                GUILayout.Space(Px(6));
                DrawErrandEntry(errandItem, 48);
            }
            if (pinAction != null)
            {
                GUILayout.Space(Px(6));
                pinAction();
            }
            GUILayout.EndHorizontal();
            return icon;
        }
        IList<Recipe> choiceSource, orderedChoices;
        List<IGrouping<string, Recipe>> stationGroups;
        bool commonStation;

        void DrawMethodChoices(KeeperRecipes.Page page, Recipe chosen, bool sharedPlace)
        {
            string chosenKey = index.MethodKey(chosen);
            GUILayout.Space(Px(8));
            var style = RecipeStyle.MethodRow;
            var heading = GUILayoutUtility.GetRect(0, Px(24), GUILayout.ExpandWidth(true), GUILayout.Height(Px(24)));
            heading.xMin += style.Layout.padding.left + Px(style.IconSize + 8);
            heading.xMax -= style.Layout.padding.right + Px(style.IndicatorWidth + style.CountGap);
            GUI.Label(heading, T(orderedChoices.Any(method => method.needs.Count > 0) ? "recipes.materials" : "recipes.whereCraft"), RecipeStyle.Section);
            GUI.Label(new Rect(heading.xMax - Px(style.CountWidth), heading.y, Px(style.CountWidth), heading.height),
                T("recipes.methodResult"), RecipeStyle.MethodYieldHeading);
            DrawSectionRule();
            foreach (var group in stationGroups)
            {
                if (!sharedPlace) GUILayout.Label(group.Key, Theme.Section);
                foreach (var choice in group)
                {
                    bool current = index.MethodKey(choice) == chosenKey;
                    var method = current ? chosen : choice;
                    string icon = method.needs.Count == 0 ? "hammer_2" : method.needs[0].id;
                    if (DrawChoiceRow(FormulaTitle(method), MethodStatus(method), ResultQuantity(method, page.item), icon, current))
                        SelectMethod(page, method, current);
                }
            }
        }
        bool DrawChoiceRow(string title, string detail, string count, string icon, bool current)
        {
            Rect iconRect;
            bool clicked = Notebook.ItemLink(title, detail, count, RecipeStyle.MethodRow,
                out iconRect, centerTextBlock: true, indicatorStyle: RecipeStyle.MutedIndicator);
            Notebook.DrawItemIcon(iconRect, DrawIcon, icon);
            if (current)
            {
                var row = GUILayoutUtility.GetLastRect();
                GUI.DrawTexture(new Rect(row.x, row.y + Px(2), Px(3), row.height - Px(4)), Theme.Fill(NotebookPalette.Amber));
            }
            return clicked;
        }
        string FormulaTitle(Recipe method)
        {
            if (method.needs.Count == 0) return StationTitle(method);
            return string.Join(" + ", method.needs.Select(IngredientLabel).ToArray());
        }
        string IngredientLabel(ItemAmount part)
        {
            string count = PartQuantity(part);
            return ItemTitle(part.id) + (count == "1" ? "" : " ×" + count);
        }
        string ResultQuantity(Recipe method, string item)
        {
            return T("recipes.batchPieces", PartQuantity(KeeperRecipes.Output(method, item)));
        }
        static string PartQuantity(ItemAmount part)
        {
            return part.count > 0 && !part.uncertain && string.IsNullOrEmpty(part.quantityRule) ? part.count.ToString() : "?";
        }
        string MethodStatus(Recipe method)
        {
            if (!method.unlocked) return T("recipes.recipeClosed");
            return MissingStation(method) ? T("recipes.stationMissing") : null;
        }
        static bool MissingStation(Recipe method)
        {
            return !method.stationPresent && !method.building && !KeeperRecipes.IsManualPlanting(method) && method.stations.Count > 0;
        }
        void SelectMethod(KeeperRecipes.Page page, Recipe method, bool current)
        {
            DeferUiChange(() =>
            {
                state.MethodsOpen = false;
                if (current)
                {
                    page.recipe = method.id;
                    return;
                }
                var variant = KeeperRecipes.VariantForMethod(index.Options(page.item), method, page.item);
                page.recipe = variant.id;
                page.expanded.Clear();
                if (page.graph) ExpandChain(page, variant);
            });
        }
        string PlaceHeading(Recipe chosen, string growing)
        {
            if (chosen.building) return T("recipes.buildRequirements");
            if (growing != null) return growing;
            if (chosen.stations.Count == 0) return T("recipes.whereCraft");
            if (chosen.stations.Count == 1) return StationTitle(chosen);
            return KitchenTitle(chosen) ?? T("recipes.whereCraft");
        }
        void DrawPlaceSelector(KeeperRecipes.Page page, string place, int choiceCount, Recipe chosen, StationLocation direct, IGameSnapshotView snapshot)
        {
            string zone = direct == null || string.IsNullOrEmpty(direct.zoneId) ? null : ItemLabels.ZoneName(direct.zoneId);
            bool hasDetails = zone != null || !string.IsNullOrEmpty(chosen.technologyId) || !chosen.unlocked;
            float slotHeight = Px(hasDetails ? 36 : 26);
            float actionHeight = Px(26);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (chosen.stations.Count > 0)
            {
                float size = Px(22);
                var icon = GUILayoutUtility.GetRect(size, slotHeight, GUILayout.Width(size), GUILayout.Height(slotHeight));
                DrawIcon(new Rect(icon.x, icon.center.y - size / 2, size, size), "hammer_2");
                GUILayout.Space(Px(8));
            }
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            GUILayout.Label(place, RecipeStyle.PlaceHeading);
            if (hasDetails)
            {
                GUILayout.Space(Px(2));
                DrawStationDetail(chosen, snapshot, zone);
            }
            GUILayout.EndVertical();
            GUILayout.Space(Px(8));
            if (choiceCount > 1 && DrawCenteredButton(T("ui.methods", choiceCount) + "  " + NotebookLayout.DisclosureMark(state.MethodsOpen),
                state.MethodsOpen ? RecipeStyle.RowButtonActive : RecipeStyle.RowButton, slotHeight, actionHeight))
                DeferUiChange(() =>
                {
                    state.MethodsOpen = !state.MethodsOpen;
                    if (state.MethodsOpen) revealChoices = page;
                });
            if (direct != null && !string.IsNullOrEmpty(direct.id))
            {
                if (choiceCount > 1) GUILayout.Space(Px(5));
                DrawLocationMarker(direct, "goals.markStation", actionHeight, slotHeight);
            }
            GUILayout.EndHorizontal();
        }
        void DrawPlaceDetails(Recipe chosen, string growing, string place, StationLocation direct)
        {
            if (KeeperRecipes.IsManualPlanting(chosen))
            {
                var seed = chosen.needs.FirstOrDefault(p => KeeperRecipes.Family(p.id).EndsWith("_seed", StringComparison.Ordinal));
                if (seed != null) GUILayout.Label(T(seed.id == "wheat_seed" ? "recipes.sowWheat" : "recipes.sowCrop", seed.count), Theme.Body);
                return;
            }
            if (chosen.stations.Count == 1 && chosen.stations[0] == "inventory") return;
            if (growing != null) GUILayout.Label(T("recipes.farmYield"), RecipeStyle.Detail);
            if (direct != null) return;
            bool present = stationGuides.Any(s => s.Present);
            IEnumerable<StationGuide> stations = stationGuides;
            if (present) stations = stations.Where(s => s.Present);
            else if (growing != null) stations = stations.Take(1);
            foreach (var station in stations) DrawStation(station, place);
            if (stationGuides.Count == 0 && StationTitle(chosen) != place)
                GUILayout.Label(StationTitle(chosen), RecipeStyle.Title);
            var marked = state.MarkedRecipeStation;
            if (marked != null && !stationGuides.Any(s => s.Locations.Any(l => l.id == marked.id && l.objId == marked.objId)))
                GUILayout.Label(T("recipes.markedStation", StationName(marked.objId)), RecipeStyle.Detail);
        }
        void DrawStation(StationGuide station, string place)
        {
            var building = station.Building;
            var output = building == null ? null : building.output.FirstOrDefault();
            string name = StationName(station.Id);
            foreach (var location in station.Locations.DefaultIfEmpty())
            {
                string zone = location == null || string.IsNullOrEmpty(location.zoneId) ? null : ItemLabels.ZoneName(location.zoneId);
                bool namedInHeading = name == place;
                if (namedInHeading && station.Present && location == null) continue;
                if (!namedInHeading || station.Present) GUILayout.Space(Px(5));
                GUILayout.BeginHorizontal();
                if (namedInHeading) GUILayout.Space(Px(27));
                else
                {
                    float size = Px(22);
                    var icon = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
                    DrawIcon(icon, "hammer_2");
                    GUILayout.Space(Px(5));
                }
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
                if (!namedInHeading) GUILayout.Label(name, RecipeStyle.StationTitle);
                if (location != null && !string.IsNullOrEmpty(zone))
                    GUILayout.Label(zone, RecipeStyle.Detail);
                if (!station.Present)
                {
                    GUILayout.Label(T("recipes.stationMissing"), RecipeStyle.WarningStatus, GUILayout.ExpandWidth(false));
                    if (station.Zones.Count > 0)
                        GUILayout.Label(T("recipes.buildLocation", string.Join(" / ", station.Zones.Select(ItemLabels.ZoneName).ToArray())), RecipeStyle.Detail);
                }
                GUILayout.EndVertical();
                if (location != null && !string.IsNullOrEmpty(location.id))
                    DrawLocationMarker(location, "goals.markStation");
                else if (!station.Present && output != null &&
                    Notebook.Button(T("recipes.openBlueprint"), RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                    DeferUiChange(() => { state.OpenRecipe(output.id, true); state.Browser.page.recipe = building.id; });
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(Px(6));
        }
        void DrawStationDetail(Recipe chosen, IGameSnapshotView snapshot, string zone)
        {
            bool hasTech = !string.IsNullOrEmpty(chosen.technologyId);
            if (!hasTech && chosen.unlocked)
            {
                if (zone != null) GUILayout.Label(zone, RecipeStyle.Detail);
                return;
            }
            string access = T(chosen.unlocked ? "recipes.recipeOpen" : "recipes.recipeClosed");
            string label = access;
            if (hasTech)
            {
                bool studied = snapshot.Technologies != null && snapshot.Technologies.Contains(chosen.technologyId);
                label = (string.IsNullOrEmpty(chosen.technology) ? T("recipes.access") : chosen.technology)
                    + " · " + T(studied ? "recipes.studied" : "recipes.notStudied");
                if (studied != chosen.unlocked) label += " · " + access;
            }
            if (zone != null) label = zone + " · " + label;
            if (hasTech)
            {
                if (Notebook.Button(label + " ›", RecipeStyle.StockLink, GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => openTechnology(chosen.technologyId));
            }
            else GUILayout.Label(label, RecipeStyle.WarningStatus);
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
            bool clicked = Notebook.Focus(rect, GUI.Button(rect, label, style));
            DrawIndicator(rect, label, indicator, style, muted, rect.Contains(Event.current.mousePosition));
            return clicked;
        }
        void DrawSectionRule()
        {
            var rect = GUILayoutUtility.GetRect(1, Px(1), GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            GUI.DrawTexture(rect, RecipeStyle.SectionRule);
            GUILayout.Space(Px(5));
        }
        void DrawChainToggle(KeeperRecipes.Page page, Recipe chosen, bool align = false)
        {
            if (Notebook.Button(T("recipes.chainToggle") + " " + NotebookLayout.DisclosureMark(page.graph),
                RecipeStyle.RootDisclosure, align ? GUILayout.Width(ActionColumn) : GUILayout.ExpandWidth(false)))
                DeferUiChange(() =>
                {
                    state.MethodsOpen = false;
                    page.graph = !page.graph;
                    page.expanded.Clear();
                    if (page.graph) ExpandChain(page, chosen);
                });
        }
        void ExpandChain(KeeperRecipes.Page page, Recipe chosen)
        {
            // RecipeChain already bounds depth and prevents cycles. Each pass
            // exposes the next reachable level, using the existing branch keys.
            while (ExpandBranches(chain.Get(page, chosen), page)) { }
        }
        bool ExpandBranches(IEnumerable<RecipeChain.Branch> branches, KeeperRecipes.Page page)
        {
            bool changed = false;
            foreach (var branch in branches)
            {
                if (CanExpand(branch) && !page.expanded.Contains(branch.key))
                {
                    page.expanded.Add(branch.key);
                    changed = true;
                }
                if (ExpandBranches(branch.children, page)) changed = true;
            }
            return changed;
        }
        static bool CanExpand(RecipeChain.Branch branch)
        {
            return branch.recipe != null && branch.recipe.needs.Count > 0;
        }
        Rect DrawIngredient(RecipeChain.Branch branch, bool affectsQuality, int quantity, long? carried)
        {
            var need = branch.need;
            string amount = branch.required == 0 || need.uncertain ? "?" : branch.required.ToString();
            string item = need.id;
            var qualities = ItemQualities.ForPart(need);
            string title = ItemTitle(item);
            if (!qualities.Any && need.acceptedItems != null && need.acceptedItems.Count > 0) title += " · " + T("item.anyQuality");
            var label = new GUIContent(title);
            Notebook.BeginBlock(RecipeStyle.IngredientLayout);
            GUILayout.BeginHorizontal();
            var icon = GUILayoutUtility.GetRect(Px(48), Px(48), GUILayout.Width(Px(48)), GUILayout.Height(Px(48)));
            GUILayout.Space(Px(10));
            var titleRect = GUILayoutUtility.GetRect(label, RecipeStyle.ItemTitle,
                GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false), GUILayout.MinHeight(Px(48)));
            var countRect = new Rect();
            var countStyle = Theme.ProgressCount(carried.GetValueOrDefault(), need.uncertain ? 0 : branch.required);
            string share = null;
            if (carried.HasValue)
            {
                share = KeeperText.Ratio(carried.Value, branch.required);
                GUILayout.Space(Px(10));
                countRect = GUILayoutUtility.GetRect(new GUIContent(share), countStyle,
                    GUILayout.ExpandWidth(false), GUILayout.MinHeight(Px(48)));
            }
            GUILayout.EndHorizontal();
            var titleRow = GUILayoutUtility.GetLastRect();
            Notebook.EndBlock();
            icon.y = titleRow.center.y - icon.height / 2;
            bool hovered = titleRow.Contains(Event.current.mousePosition);
            if (Notebook.Focus(titleRow, GUI.Button(titleRow, GUIContent.none, RecipeStyle.Row)))
                OpenItem(item, true, quantity, currentOutputId, currentRecipeId, state.Browser.page.stepQuantity);
            if (Event.current.type == EventType.Repaint)
            {
                RecipeStyle.ItemTitle.Draw(titleRect, label, hovered, false, false, false);
                if (share != null) GUI.Label(countRect, share, countStyle);
            }
            DrawItemSlot(icon, item, amount, qualities, hovered: hovered,
                group: need.acceptedItems != null && need.acceptedItems.Count > 0, affectsQuality: affectsQuality);
            return icon;
        }
        void DrawItemSlot(Rect slot, string item, string amount, ItemQualities qualities, string countHint = null,
            bool hovered = false, bool group = false, bool affectsQuality = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            Notebook.DrawItemSlot(slot, Style, DrawIcon, DrawQualityIcon, item, qualities, hovered);
            if (amount != null)
            {
                var count = new Rect(slot.x + Px(3), slot.yMax - Px(22), slot.width - Px(6), Px(18));
                string displayed = amount.Length > 4 ? "…" : amount;
                GUI.Label(new Rect(count.x + Px(1), count.y + Px(1), count.width, count.height), displayed, RecipeStyle.CountShadow);
                GUI.Label(count, displayed, RecipeStyle.Count);
            }
            if (slot.Contains(Event.current.mousePosition))
            {
                string hint = countHint ?? (amount == null ? ItemTitle(item) : T("recipes.requiredCount", ItemTitle(item), amount));
                if (qualities.Any) hint += "\n" + QualityHint(qualities, group);
                if (affectsQuality) hint += "\n" + T("recipes.qualityHint");
                HoverHint = hint;
            }
        }
        List<StationGuide> StationGuides(Recipe chosen, IGameSnapshotView snapshot)
        {
            if (stationSnapshot != snapshot || stationRecipe != chosen || stationGeneration != index.Generation
                || stationAvailability != index.AvailabilityVersion)
            {
                stationSnapshot = snapshot;
                stationRecipe = chosen;
                stationGeneration = index.Generation;
                stationAvailability = index.AvailabilityVersion;
                stationGuides = chosen.stations.Distinct().Select(id => new StationGuide(id, snapshot, index)).ToList();
                singleStation = StationGuide.OnlyLocation(stationGuides);
            }
            return stationGuides;
        }
        void DrawNavigation(KeeperRecipes.Browser browser, KeeperRecipes.Page page, IGameSnapshotView snapshot)
        {
            string title = state.HasReturnTask ? state.ReturnTaskTitle(snapshot) : null;
            string back = browser.history.Count > 0 ? "‹  " + ItemTitle(browser.history[browser.history.Count - 1].item)
                : state.HasReturnStock ? T("sales.backStock")
                : state.HasReturnTask ? title == null ? T("quests.backList") : "‹  " + title
                : state.HasReturnGoal ? GoalBackLabel(goals) : T("recipes.backSearch");
            bool hasOrigin = browser.history.Count > 0 || state.HasReturnTask || state.HasReturnStock || state.HasReturnGoal;
            string search = T("recipes.openSearch");
            float gap = Px(12);
            float maxWidth = Px(Presentation.NotebookWidth - 64);
            if (hasOrigin) maxWidth -= gap + RecipeStyle.RowButton.CalcSize(new GUIContent(search)).x;
            var backStyle = Style.BackSingleLine;
            bool sticky = page.graph && page.section == KeeperRecipes.Page.Section.Craft && state.List.y > Px(46);
            var priorWidth = maxWidth;
            if (sticky) maxWidth = Mathf.Floor(priorWidth * .32f);
            string displayedBack = Notebook.FitSingleLine(back, backStyle, maxWidth);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            float backHeight = Mathf.Max(Px(26), Mathf.Ceil(backStyle.lineHeight + backStyle.padding.vertical));
            if (Notebook.Button(displayedBack, backStyle, GUILayout.ExpandWidth(false), GUILayout.Height(backHeight)))
                DeferUiChange(() => { page.graph = false; state.BackRecipe(snapshot); focusSearch = state.Browser.page.item == null; });
            if (displayedBack != back && Event.current.type == EventType.Repaint
                && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = back;
            if (sticky)
            {
                var method = KeeperRecipes.Selected(index.Options(page.item), page);
                var result = method == null ? null : KeeperRecipes.Output(method, page.item);
                string name = ItemTitle(page.item) + (result == null || result.uncertain || result.count < 1 ||
                    !string.IsNullOrEmpty(result.quantityRule) ? "" : " ×" + result.count);
                var space = GUILayoutUtility.GetRect(1, backHeight, GUILayout.ExpandWidth(true), GUILayout.Height(backHeight));
                if (Event.current.type == EventType.Repaint)
                {
                    string note = T("recipes.chainSummary");
                    var headingStyle = RecipeStyle.CurrentItem;
                    float noteWidth = Theme.Meta.CalcSize(new GUIContent(note)).x + Px(3);
                    float available = Mathf.Max(Px(20), space.width - Px(20));
                    bool fits = available > noteWidth + Px(125);
                    if (fits)
                    {
                        GUI.Label(new Rect(space.xMax - noteWidth - Px(4), space.center.y - Theme.Meta.lineHeight / 2, noteWidth, Theme.Meta.lineHeight + Px(2)), note, Theme.Meta);
                        available -= noteWidth + Px(10);
                    }
                    var fit = Notebook.FitSingleLine(name, headingStyle, available);
                    float width = Mathf.Min(available, headingStyle.CalcSize(new GUIContent(fit)).x + Px(3));
                    var titleRect = new Rect(space.x + Px(10) + (available - width) / 2, space.y, width, backHeight);
                    GUI.Label(titleRect, fit, headingStyle);
                    if (titleRect.Contains(Event.current.mousePosition)) HoverHint = name + " · " + note;
                }
            }
            else GUILayout.FlexibleSpace();
            if (hasOrigin)
            {
                if (Notebook.Button(search, RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                    DeferUiChange(() => { state.SearchRecipes(state.List.query); focusSearch = true; });
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
        }
        bool DrawItemLink(string id, string amount, NotebookItemStyle style)
        {
            Rect icon;
            var qualities = index.Qualities(id);
            bool clicked = Notebook.ItemLink(ItemTitle(id), null, amount, style, out icon,
                qualities: qualities, drawQuality: DrawQualityIcon);
            Notebook.DrawItemIcon(icon, DrawIcon, id);
            if (Event.current.type == EventType.Repaint && icon.Contains(Event.current.mousePosition))
                HoverHint = ItemTitle(id) + (qualities.Any ? "\n" + QualityHint(qualities, true) : "");
            return clicked;
        }
        void DrawRecipeBranches(IEnumerable<RecipeChain.Branch> branches, float? parentX, float parentY, Recipe rootRecipe = null)
        {
            var page = state.Browser.page;
            int position = 0;
            if (rootRecipe != null && page.graph && rootRecipe.needs.Any(part =>
                part.count > 0 && !part.uncertain && string.IsNullOrEmpty(part.quantityRule)))
                GUILayout.Label(T(rootRecipe.building ? "recipes.buildBackpackHeading" : "recipes.backpackHeading"), RecipeStyle.MethodYieldHeading);
            foreach (var branch in branches)
            {
                var need = branch.need;
                bool affectsQuality = rootRecipe != null && (index.QualityVariants(rootRecipe, need, page.item).Count > 1
                    || (KeeperRecipes.Family(page.item) == "cup_beer" && KeeperRecipes.Family(need.id) == "hop_crop"));
                long scaled = branch.required > 0 && currentBatches > 0 ? branch.required * currentBatches : 0;
                int quantity = scaled > 0 ? (int)Math.Min(int.MaxValue, scaled) : 0;
                var coverage = rootRecipe != null && !page.graph ? gathering.localCoverage : ingredientCoverage;
                long? carried = rootRecipe != null && !need.uncertain && string.IsNullOrEmpty(need.quantityRule) &&
                    branch.required > 0 ? (long?)coverage[position] : null;
                Rect anchor;
                if (rootRecipe != null && !page.graph)
                {
                    if (BatchTable) quantity = (int)Math.Min(int.MaxValue, targets[position]);
                    anchor = DrawRootIngredientCard(branch, position, affectsQuality, quantity, carried, gatheringSnapshot);
                    GUILayout.Space(Px(5));
                }
                else
                {
                    anchor = DrawIngredient(branch, affectsQuality, quantity, carried);
                    GUILayout.Space(Px(2));
                }
                position++;
                if (parentX.HasValue) Notebook.TreeConnector(parentX.Value, parentY, anchor, RecipeStyle.Connector);
                parentY = anchor.center.y;
                if (page.graph && branch.open && CanExpand(branch) && branch.batches.HasValue)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(Px(42));
                    GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
                    DrawRecipeBranches(branch.children, anchor.center.x, anchor.yMax + Px(3));
                    GUILayout.EndVertical();
                    GUILayout.EndHorizontal();
                }
            }
        }
    }
}
