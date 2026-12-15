using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.UI;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        IList<RecipeDefinition> siteMethods;
        ConstructionSites constructionSites;

        string SiteName(ConstructionSites.Site site)
        {
            return string.IsNullOrEmpty(site.zone) ? StationTitle(site.recipe) : ItemLabels.ZoneName(site.zone);
        }
        bool DrawConstructionSites(KeeperRecipes.Page page, RecipeDefinition chosen,
            IList<RecipeDefinition> methods, IGameSnapshotView snapshot)
        {
            if (siteMethods != methods)
            {
                siteMethods = methods;
                constructionSites = new ConstructionSites(methods);
            }
            var selected = constructionSites.Selected(chosen, page.buildZone);
            if (selected == null) return false;
            var guides = StationGuides(chosen, snapshot);
            var locations = guides.SelectMany(guide => guide.Locations)
                .Where(loc => selected.zone == null || selected.zone == loc.zoneId).ToList();
            GUILayout.Space(Px(5));
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("recipes.siteHeading"), RecipeStyle.Section);
            if (locations.Count == 1) DrawLocationMarker(locations[0], "recipes.markBuildSite");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(SiteName(selected), RecipeStyle.PlaceHeading, GUILayout.MinHeight(Px(30)));
            if (constructionSites.choices.Count > 1 &&
                Notebook.Button(T("recipes.changeSite", constructionSites.choices.Count) + "  " + NotebookLayout.DisclosureMark(state.MethodsOpen),
                    Style.Control, GUILayout.ExpandWidth(false)))
                DeferUiChange(() => state.MethodsOpen = !state.MethodsOpen);
            GUILayout.EndHorizontal();
            if (constructionSites.choices.Count > 1 && state.MethodsOpen)
            {
                DrawSiteChoices(page, selected);
                return true;
            }
            if (locations.Count == 0)
            {
                GUILayout.Label(T("recipes.siteDeskMissing"), RecipeStyle.WarningStatus, GUILayout.ExpandWidth(false));
                foreach (var guide in guides.Where(g => !g.Present && g.Building != null))
                {
                    var blueprint = guide.Building;
                    var output = blueprint.output.FirstOrDefault();
                    if (output != null && Notebook.Button(T("recipes.openBlueprint"), Style.Control, GUILayout.ExpandWidth(false)))
                        DeferUiChange(() => { state.OpenRecipe(output.id, true); state.Browser.page.recipe = blueprint.id; });
                }
            }
            if (locations.Count > 1)
                foreach (var loc in locations)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(StationName(loc.objId), Theme.Meta);
                    DrawLocationMarker(loc, "recipes.markBuildSite");
                    GUILayout.EndHorizontal();
                }
            DrawSectionRule();
            return false;
        }
        void DrawLocationMarker(StationLocation location, string labelKey, float minHeight = 0, float slotHeight = 0)
        {
            if (string.IsNullOrEmpty(location.id)) return;
            var mark = state.MarkedRecipeStation;
            bool marked = mark != null && mark.id == location.id && mark.objId == location.objId;
            float h = minHeight > 0 ? minHeight : Px(26);
            string label = T(marked ? "goals.clearMark" : labelKey);
            var style = marked ? RecipeStyle.RowButtonActive : RecipeStyle.RowButton;
            bool clicked = slotHeight > 0
                ? DrawCenteredButton(label, style, slotHeight, h)
                : Notebook.Button(label, style, GUILayout.ExpandWidth(false), GUILayout.Height(h));
            if (clicked)
                DeferUiChange(() => state.ToggleRecipeStation(location));
        }
        void DrawSiteChoices(KeeperRecipes.Page page, ConstructionSites.Site selected)
        {
            if (constructionSites.comparisonItem != null)
                GUILayout.Label(ItemTitle(constructionSites.comparisonItem), RecipeStyle.MethodYieldHeading);
            foreach (var site in constructionSites.choices)
            {
                bool current = site == selected;
                string detail = null;
                string count = null;
                if (constructionSites.comparisonItem != null) count = "×" + PartQuantity(site.differences[0]);
                else if (site.differences.Count > 0) detail = string.Join(" + ", site.differences.Select(IngredientLabel).ToArray());
                string status = MethodStatus(site.recipe);
                if (status != null) detail = string.IsNullOrEmpty(detail) ? status : detail + " · " + status;
                Rect unused;
                if (Notebook.ItemLink(SiteName(site), detail, count, current ? RecipeStyle.SelectedSiteRow : RecipeStyle.SiteRow,
                    out unused, indicator: current ? "✓" : "›", indicatorStyle: current ? Theme.Count : RecipeStyle.MutedIndicator))
                {
                    var choice = site;
                    DeferUiChange(() =>
                    {
                        page.recipe = choice.recipe.id;
                        page.buildZone = choice.zone;
                        state.MethodsOpen = false;
                        if (!current)
                        {
                            page.expanded.Clear();
                            if (page.graph) ExpandChain(page, choice.recipe);
                        }
                    });
                }
            }
            if (constructionSites.common.Count > 0)
                GUILayout.Label(T("recipes.siteCommon", string.Join(", ", constructionSites.common.Select(IngredientLabel).ToArray())), Theme.Meta);
        }
    }
}
