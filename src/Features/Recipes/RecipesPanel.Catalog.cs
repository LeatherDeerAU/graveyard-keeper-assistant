using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.UI;
using UnityEngine;
using Recipe = KeeperAssistantMod.Core.RecipeDefinition;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        bool focusSearch;
        int catalogFilter;
        string filteredQuery;
        SnapshotInventory carriedInventory;
        int carriedGeneration, carriedAvailability;
        List<CarriedMethod> carriedRecipes;
        sealed class CarriedMethod
        {
            public ItemAmount output;
            public Recipe recipe;
            public string shortage, station;
            public int group, missingKinds;
        }

        void DrawSearch()
        {
            GUILayout.BeginHorizontal();
            string next = Notebook.SearchField("recipeSearch", state.List.query, T("recipes.search"));
            bool clear = false;
            if (!string.IsNullOrEmpty(state.List.query))
            {
                GUILayout.Space(Px(8));
                clear = GUILayout.Button(new GUIContent("×", T("recipes.clear")), Style.Control, GUILayout.Width(Px(35)), GUILayout.Height(Px(35)));
            }
            GUILayout.EndHorizontal();
            if (focusSearch && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl("recipeSearch");
                focusSearch = false;
            }
            if (clear || next != state.List.query)
                DeferUiChange(() => state.SearchRecipes(clear ? "" : next));
        }
        void CatalogChip(int value, string key)
        {
            if (Notebook.Button(T(key), value == catalogFilter ? RecipeStyle.TabActive : RecipeStyle.TabInactive,
                GUILayout.ExpandWidth(true), GUILayout.Height(Px(26))) && value != catalogFilter)
                DeferUiChange(() => { catalogFilter = value; state.List.limit = 16; state.List.y = 0; carriedInventory = null; });
        }
        void DrawCarriedRecipes(SnapshotInventory inventory, string query)
        {
            if (filteredQuery != query || carriedInventory != inventory || carriedGeneration != index.Generation || carriedAvailability != index.AvailabilityVersion)
            {
                carriedInventory = inventory;
                filteredQuery = query;
                carriedGeneration = index.Generation;
                carriedAvailability = index.AvailabilityVersion;
                var outputs = inventory.Backpack.Where(p => p.Value > 0)
                    .SelectMany(p => index.GroupedUses(p.Key, false).Craft)
                    .Select(use => KeeperRecipes.Family(use.Output.id)).Distinct();
                if (query.Length > 0) outputs = index.Search(query, ItemTitle).Select(match => KeeperRecipes.Family(match.id)).Distinct();
                carriedRecipes = new List<CarriedMethod>();
                foreach (string output in outputs)
                {
                    var options = index.Options(output).Where(r => r.unlocked && !r.hidden && !r.building &&
                            (!KeeperRecipes.IsSpecialistMethod(r) || r.stationPresent) &&
                            !r.stations.Contains("mf_alchemy_survey"))
                        .Select(r => DescribeCarried(r, output, inventory, query.Length == 0)).Where(m => m != null)
                        .Where(m => catalogFilter == 0 || (catalogFilter == 3 ? MissingStation(m.recipe) : m.group == catalogFilter - 1));
                    var best = options.OrderBy(m => m.group).ThenBy(m => m.missingKinds).ThenBy(m => KeeperRecipes.IsSpecialistMethod(m.recipe))
                        .FirstOrDefault();
                    if (best != null) carriedRecipes.Add(best);
                }
                carriedRecipes = carriedRecipes.OrderBy(m => m.group).ThenBy(m => m.missingKinds)
                    .ThenBy(m => ItemTitle(m.output.id)).ToList();
            }
            var visible = carriedRecipes;
            if (visible.Count == 0 && (catalogFilter != 0 || query.Length != 0)) { GUILayout.Label(T("common.empty"), Theme.Meta); return; }
            if (visible.Count == 0) { GUILayout.Label(T("recipes.start"), Theme.Meta); return; }
            int previous = -1;
            foreach (var use in visible.Take(state.List.limit))
            {
                if (use.group != previous)
                {
                    if (previous != -1) GUILayout.Space(Px(8));
                    Notebook.SectionHeading(T(use.group == 0 ? "recipes.enoughForOne" :
                        use.group == 1 ? "recipes.partialCarry" : "recipes.checkMethod"), null, Style.GoalCountHeading, Style.ItemRow);
                    previous = use.group;
                }
                Rect icon;
                if (Notebook.ItemLink(ItemTitle(use.output.id), use.shortage ?? use.station, use.group == 0 ? T("ui.ready") : null, Style.ItemRow, out icon,
                    qualities: ItemQualities.ForPart(use.output), drawQuality: DrawQualityIcon, centerTextBlock: true,
                    titleStyle: MissingStation(use.recipe) ? Theme.Meta : null, countStyle: RecipeStyle.ReadyLabel,
                    detailStyle: use.shortage == null || MissingStation(use.recipe) ? Theme.Meta : RecipeStyle.ShortageDetail, location: use.shortage == null ? null : use.station))
                    DeferUiChange(() => { state.OpenRecipe(use.output.id, false); state.Browser.page.recipe = use.recipe.id; });
                if (use.group == 0 && Event.current.type == EventType.Repaint)
                {
                    var row = GUILayoutUtility.GetLastRect();
                    GUI.DrawTexture(new Rect(row.x, row.y, Px(2), row.height), Theme.Fill(NotebookPalette.Success));
                }
                Notebook.DrawItemIcon(icon, DrawIcon, use.output.id);
                GUILayout.Space(Px(4));
            }
            if (visible.Count > state.List.limit && Notebook.Button(T("common.more"), Style.Control))
                DeferUiChange(() => state.List.limit += 16);
        }
        CarriedMethod DescribeCarried(Recipe method, string outputId, SnapshotInventory inventory, bool requiresBackpackMatch)
        {
            var covered = KeeperRecipes.CarriedForRecipe(method, inventory);
            if (requiresBackpackMatch && !covered.Any(count => count > 0)) return null;
            var output = KeeperRecipes.Output(method, outputId);
            var missing = new List<string>();
            bool unknown = method.uncertain || output.uncertain ||
                (!string.IsNullOrEmpty(method.condition) && method.condition != "1" &&
                 !string.Equals(method.condition, "true", StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < method.needs.Count; i++)
            {
                var part = method.needs[i];
                if (part.uncertain || !string.IsNullOrEmpty(part.quantityRule)) { unknown = true; continue; }
                long need = part.count - covered[i];
                if (need > 0) missing.Add(GoalItemTitle(part.id) + (need > 1 ? " ×" + need : ""));
            }
            string stationStatus = MethodStatus(method);
            string caption = StationTitle(method);
            if (stationStatus != null) caption += " · " + stationStatus;
            string shortage = missing.Count == 0 ? null : T("recipes.needIngredients", string.Join(", ", missing.ToArray()));
            return new CarriedMethod { recipe = method, output = output, shortage = shortage, station = caption, missingKinds = missing.Count,
                group = unknown || stationStatus != null ? 2 : missing.Count > 0 ? 1 : 0 };
        }
        void DrawSearchResults(IGameSnapshotView snapshot)
        {
            string query = (state.List.query ?? "").Trim();
            GUILayout.Space(Px(10));
            GUILayout.BeginHorizontal(RecipeStyle.TabBar);
            CatalogChip(0, "ui.all");
            GUILayout.Space(Px(3));
            CatalogChip(1, "ui.now");
            GUILayout.Space(Px(3));
            CatalogChip(2, "ui.short");
            GUILayout.Space(Px(3));
            CatalogChip(3, "ui.noStation");
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(8));
            if (query.Length == 0 || catalogFilter != 0)
            {
                DrawCarriedRecipes(snapshot.InventoryIndex, query);
                return;
            }
            if (query.Length < 2)
            {
                GUILayout.Label(T("recipes.oneMoreLetter"), Theme.Meta);
                return;
            }
            var matches = index.Search(query, ItemTitle);
            if (matches.Count == 0)
            {
                GUILayout.Label(T("common.empty"), Theme.Body);
                return;
            }
            GUILayout.Label(T("recipes.found", matches.Count), Theme.Meta);
            GUILayout.Space(Px(8));
            foreach (var p in matches.Take(state.List.limit))
            {
                if (DrawItemLink(KeeperRecipes.Family(p.id), null, Style.ItemRow)) OpenItem(p.id, false);
                GUILayout.Space(Px(6));
            }
            if (matches.Count > state.List.limit && Notebook.Button(T("common.more"), Style.Control))
                DeferUiChange(() => state.List.limit += 16);
        }
    }
}
