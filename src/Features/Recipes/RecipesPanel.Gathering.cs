using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.UI;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        IGameSnapshotView gatheringSnapshot;
        RecipeDefinition gatheringRecipe;
        string gatheringZone;
        RecipeGathering gathering;
        long[] gatheredTargets;
        float ActionColumn { get { return Mathf.Max(Px(86), Mathf.Ceil(RecipeStyle.RootDisclosure.CalcSize(new GUIContent(T("recipes.chainToggle") + " ▸")).x) + Px(12)); } }
        float RatioColumn { get { return Px(BatchTable ? 108 : 76); } }
        void DrawMaterialHeadings()
        {
            if (PerBatchColumn)
                GUILayout.Label(T("recipes.perCraft"), RecipeStyle.MethodYieldHeading, GUILayout.Width(Px(76)), GUILayout.Height(Px(24)));
            string caption = T(BatchTable ? "recipes.forGoal" : gathering.handcraft ? "recipes.inBagCount"
                : gatheringRecipe.building ? "recipes.onSiteCount" : "recipes.atBench");
            var width = Mathf.Max(RatioColumn, Mathf.Ceil(RecipeStyle.MethodYieldHeading.CalcSize(new GUIContent(caption)).x) + Px(4));
            GUILayout.Label(caption, RecipeStyle.MethodYieldHeading, GUILayout.Width(width), GUILayout.Height(Px(24)));
        }

        void UpdateGathering(RecipeDefinition recipe, IGameSnapshotView snapshot)
        {
            var page = state.Browser.page;
            var site = recipe.building && constructionSites != null ? constructionSites.Selected(recipe, page.buildZone) : null;
            var zone = site == null ? null : site.zone;
            if (gatheringSnapshot != snapshot || gatheringRecipe != recipe || gatheringZone != zone || gatheredTargets != targets)
            {
                gatheredTargets = targets;
                gathering = RecipeGathering.For(recipe, snapshot, zone, targets);
                gatheringZone = zone;
                gatheringRecipe = recipe;
                gatheringSnapshot = snapshot;
            }
        }
        void DrawLocalOrigins(KeeperRecipes.Page page, IGameSnapshotView snapshot)
        {
            if (gathering.localStores.Count == 0 && gathering.stationBags.Count == 0) return;
            if (Notebook.Button(T("recipes.gatherOrigins") + " " + NotebookLayout.DisclosureMark(page.gatheringSourcesOpen),
                Theme.Secondary, GUILayout.ExpandWidth(false)))
                DeferUiChange(() => page.gatheringSourcesOpen = !page.gatheringSourcesOpen);
            if (!page.gatheringSourcesOpen) return;
            if (gathering.backpack.Count > 0) DrawGatheringSource(T("inventory.backpack"), gathering.backpack);
            if (gathering.stationBags.Count > 0) DrawGatheringSource(T("recipes.gatherBagStock"), gathering.stationBags);
            foreach (var stop in gathering.localStores) DrawGatheringSource(GatheringStoreLabel(snapshot, stop.store), stop.items, stop.inBags);
        }
        Rect DrawRootIngredientCard(RecipeChain.Branch branch, int position, bool affectsQuality, int quantity, long? carried, IGameSnapshotView snapshot)
        {
            var need = branch.need;
            string amount = branch.required == 0 || need.uncertain ? "?" : branch.required.ToString();
            string item = need.id;
            var qualities = ItemQualities.ForPart(need);
            string title = ItemTitle(item);
            if (!qualities.Any && need.acceptedItems != null && need.acceptedItems.Count > 0) title += " · " + T("item.anyQuality");

            bool fixedNeed = !need.uncertain && string.IsNullOrEmpty(need.quantityRule) && need.count > 0;
            long demand = BatchTable ? targets[position] : branch.required;
            long local = gathering.localCoverage[position];
            bool known = gathering.knownAccess || gathering.handcraft;
            bool readyHere = fixedNeed && known && local >= demand;
            var sources = fixedNeed && !readyHere ? gathering.sourcesByNeed[position] : null;
            bool hasSources = sources != null && sources.Count > 0;
            long missing = System.Math.Max(0, demand - local - (hasSources ? sources.Sum(s => s.count) : 0));
            bool canCraftRest = fixedNeed && missing > 0 && branch.recipe != null;

            string subtitle = null;
            GUIStyle subtitleStyle = Theme.Meta;
            Color? accent = null;
            if (!known && fixedNeed && !hasSources && missing == 0)
                subtitle = T("recipes.gatherCarried");
            else if (readyHere)
            {
                string key = gathering.handcraft || !gathering.knownAccess ? "recipes.gatherCarried"
                    : gatheringRecipe.building ? "recipes.gatherAtBuild" : "ui.atStation";
                subtitle = T(key);
                subtitleStyle = RecipeStyle.ReadyLabel;
                accent = NotebookPalette.Success;
            }
            else if (hasSources)
            {
                var first = sources[0];
                subtitle = T("goals.takeN", first.count) + " · " + GatheringStoreLabel(snapshot, first.store);
                if (first.inBag > 0) subtitle += T("recipes.gatherInContainerBag", first.inBag);
                subtitleStyle = RecipeStyle.SourceLabel;
                accent = NotebookPalette.Pickup;
            }
            else if (fixedNeed)
            {
                subtitle = T(canCraftRest ? "goals.makeN" : "recipes.shortBy", missing);
                subtitleStyle = canCraftRest ? RecipeStyle.CraftHint : Theme.Meta;
                if (canCraftRest) accent = NotebookPalette.Amber;
            }

            float slotSize = Px(44);
            float btnH = Px(26);
            float uniformBtnW = ActionColumn - Px(8) - RecipeStyle.IngredientCard.padding.right;
            bool openIngredient = false;

            GUILayout.BeginVertical(RecipeStyle.IngredientCard);
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            var icon = GUILayoutUtility.GetRect(slotSize, slotSize, GUILayout.Width(slotSize), GUILayout.Height(slotSize));
            GUILayout.Space(Px(10));

            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            float textH = RecipeStyle.ItemTitle.lineHeight + (subtitle == null ? 0 : Px(2) + subtitleStyle.lineHeight);
            GUILayout.Space(Mathf.Max(0, Mathf.Round((slotSize - textH) * .5f)));
            var titleRect = GUILayoutUtility.GetRect(new GUIContent(title), RecipeStyle.ItemTitle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            Rect subRect = new Rect();
            if (subtitle != null)
            {
                GUILayout.Space(Px(2));
                subRect = GUILayoutUtility.GetRect(new GUIContent(subtitle), subtitleStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            }
            GUILayout.EndVertical();
            var middleRect = GUILayoutUtility.GetLastRect();

            if (PerBatchColumn)
                GUILayout.Label(amount, RecipeStyle.NeutralCount, GUILayout.Width(Px(76)), GUILayout.Height(slotSize));
            string share = !fixedNeed ? "?" : !known ? "? / " + demand : KeeperText.Ratio(local, demand);
            var countStyle = Theme.ProgressCount(known ? local : 0, fixedNeed ? demand : 0);
            GUILayout.Label(share, countStyle, GUILayout.Width(RatioColumn), GUILayout.Height(slotSize));

            if (hasSources && !string.IsNullOrEmpty(sources[0].store.id) && !string.IsNullOrEmpty(sources[0].store.objId))
            {
                var store = sources[0].store;
                bool marked = state.IsMarked(store);
                GUILayout.Space(Px(8));
                if (DrawCenteredButton(T(marked ? "inventory.unmarkAction" : "ui.marker"),
                    marked ? RecipeStyle.RowButtonActive : RecipeStyle.RowButton, slotSize, btnH, uniformBtnW))
                    DeferUiChange(() => state.ToggleMarker(store, true));
            }
            else if (!hasSources && canCraftRest)
            {
                GUILayout.Space(Px(8));
                if (DrawCenteredButton(T("ui.recipe"), RecipeStyle.RowRecipeChip, slotSize, btnH, uniformBtnW))
                    openIngredient = true;
            }
            else GUILayout.Space(Px(8) + uniformBtnW);
            GUILayout.EndHorizontal();

            var mainHit = Rect.MinMaxRect(icon.x, Mathf.Min(icon.y, middleRect.y), middleRect.xMax, Mathf.Max(icon.yMax, middleRect.yMax));
            bool hovered = mainHit.Contains(Event.current.mousePosition);
            if (Notebook.Focus(mainHit, GUI.Button(mainHit, GUIContent.none, RecipeStyle.Row))) openIngredient = true;
            if (Event.current.type == EventType.Repaint)
            {
                RecipeStyle.ItemTitle.Draw(titleRect, new GUIContent(title), hovered, false, false, false);
                if (subtitle != null) GUI.Label(subRect, subtitle, subtitleStyle);
            }
            DrawItemSlot(icon, item, amount, qualities, hovered: hovered,
                group: need.acceptedItems != null && need.acceptedItems.Count > 0, affectsQuality: affectsQuality);

            if (hasSources && sources.Count > 1)
            {
                for (int i = 1; i < sources.Count; i++)
                {
                    var extra = sources[i];
                    var store = extra.store;
                    string extraText = T("goals.takeN", extra.count) + " · " + GatheringStoreLabel(snapshot, store);
                    if (extra.inBag > 0) extraText += T("recipes.gatherInContainerBag", extra.inBag);
                    GUILayout.Space(Px(4));
                    GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                    GUILayout.Space(slotSize + Px(10));
                    GUILayout.Label(extraText, RecipeStyle.SourceLabel, GUILayout.ExpandWidth(true), GUILayout.MinHeight(btnH));
                    if (!string.IsNullOrEmpty(store.id) && !string.IsNullOrEmpty(store.objId))
                    {
                        bool marked = state.IsMarked(store);
                        GUILayout.Space(Px(8));
                        if (Notebook.Button(T(marked ? "inventory.unmarkAction" : "ui.marker"),
                            marked ? RecipeStyle.RowButtonActive : RecipeStyle.RowButton, GUILayout.MinWidth(uniformBtnW), GUILayout.ExpandWidth(false), GUILayout.Height(btnH)))
                            DeferUiChange(() => state.ToggleMarker(store, true));
                    }
                    GUILayout.EndHorizontal();
                }
            }
            if (hasSources && missing > 0)
            {
                GUILayout.Space(Px(4));
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                GUILayout.Space(slotSize + Px(10));
                GUILayout.Label(T("recipes.moreMissing", missing), Theme.Meta, GUILayout.ExpandWidth(true), GUILayout.MinHeight(btnH));
                GUILayout.Space(Px(8));
                if (canCraftRest && Notebook.Button(T("ui.recipe"), RecipeStyle.RowRecipeChip, GUILayout.MinWidth(uniformBtnW), GUILayout.ExpandWidth(false), GUILayout.Height(btnH)))
                    openIngredient = true;
                GUILayout.EndHorizontal();
            }

            GUILayout.EndVertical();
            var cardRect = GUILayoutUtility.GetLastRect();
            if (accent.HasValue && Event.current.type == EventType.Repaint)
                GUI.DrawTexture(new Rect(cardRect.x + Px(1), cardRect.y + Px(2), Px(3), cardRect.height - Px(4)), Theme.Fill(accent.Value));

            if (openIngredient)
                OpenItem(item, true, canCraftRest && BatchTable ? (int)System.Math.Min(int.MaxValue, missing) : quantity, currentOutputId, currentRecipeId, state.Browser.page.stepQuantity);
            // End the branch at the card edge on the icon's centerline.
            return new Rect(cardRect.x, icon.y, cardRect.width, icon.height);
        }
        void DrawIngredientSource(RecipeChain.Branch branch, int position, int quantity, IGameSnapshotView snapshot)
        {
            var need = branch.need;
            if (need.uncertain || !string.IsNullOrEmpty(need.quantityRule) || need.count <= 0) return;
            if (gathering.localCoverage[position] >= need.count)
            {
                string key = gathering.handcraft || !gathering.knownAccess ? "recipes.gatherCarried"
                    : gatheringRecipe.building ? "recipes.gatherAtBuild" : "ui.atStation";
                GUILayout.Label(T(key), RecipeStyle.ReadyLabel);
                return;
            }
            var sources = gathering.sourcesByNeed[position];
            foreach (var source in sources)
            {
                var store = source.store;
                GUILayout.BeginHorizontal();
                GUILayout.Label(GatheringStoreLabel(snapshot, store) + " ×" + source.count, RecipeStyle.SourceLabel);
                if (!string.IsNullOrEmpty(store.id) && !string.IsNullOrEmpty(store.objId) &&
                    Notebook.Button(T(state.IsMarked(store) ? "inventory.unmarkAction" : "ui.marker"), Style.Control, GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => state.ToggleMarker(store, true));
                GUILayout.EndHorizontal();
                if (source.inBag > 0) GUILayout.Label(T("recipes.gatherInContainerBag", source.inBag), Theme.Meta);
            }
            if (gathering.localCoverage[position] + sources.Sum(source => source.count) >= need.count) return;
            if (branch.recipe != null)
            {
                if (Notebook.Button(T("ui.recipe"), Theme.Link, GUILayout.ExpandWidth(false)))
                    OpenItem(need.id, true, quantity, currentOutputId, currentRecipeId, state.Browser.page.stepQuantity);
            }
            else GUILayout.Label(T("recipes.gatherMissing"), Theme.Meta);
        }
        string GatheringStoreLabel(IGameSnapshotView snapshot, Store store)
        {
            string custom = state.StorageName(store.id);
            return string.IsNullOrEmpty(custom) ? snapshot.InventoryIndex.Label(store) : store.zone + " · " + custom;
        }
        void DrawGatheringSource(string name, List<ItemAmount> items, Dictionary<string, long> inBags = null)
        {
            GUILayout.Label(name, Theme.Meta);
            DrawGatheringItems(items, inBags: inBags);
        }
        void DrawGatheringItems(List<ItemAmount> items, bool requirement = false, Dictionary<string, long> inBags = null)
        {
            foreach (var item in items)
            {
                GUILayout.BeginHorizontal();
                float size = Px(26);
                Rect icon = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
                DrawIcon(icon, item.id);
                GUILayout.Space(Px(6));
                GUILayout.Label(ItemTitle(item.id), RecipeStyle.FormulaLabel, GUILayout.MinHeight(size), GUILayout.ExpandWidth(false));
                var qualities = requirement ? ItemQualities.ForPart(item) : ItemQualities.ForItem(item.id);
                for (int tier = 1; tier <= 3; tier++)
                {
                    if (!qualities.Contains(tier)) continue;
                    var star = GUILayoutUtility.GetRect(Px(13), size, GUILayout.Width(Px(13)), GUILayout.Height(size));
                    DrawQualityIcon(new Rect(star.x, star.center.y - Px(7), star.width, Px(14)), tier);
                }
                GUILayout.Label("  ×" + item.count, RecipeStyle.FormulaLabel, GUILayout.MinHeight(size), GUILayout.ExpandWidth(false));
                long nested;
                if (inBags != null && inBags.TryGetValue(item.id, out nested))
                    GUILayout.Label(T("recipes.gatherInContainerBag", nested), Theme.Meta, GUILayout.ExpandWidth(false));
                if (!requirement && gathering.anyQuality.Contains(item.id))
                    GUILayout.Label(" · " + T("item.anyQuality"), Theme.Meta, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (qualities.Any && Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    HoverHint = QualityHint(qualities, requirement && qualities.Multiple);
            }
        }
    }
}
