using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Caption layout and painting only. Receives projected objects and read-only UI inputs.
    public sealed class WorldObjectLabelRenderer
    {
        sealed class Label
        {
            public WorldObjectHitTest.ProjectedObject target;
            public Rect rect;
            public string name;
            public float extraGap;
        }
        readonly OverlayPresentation presentation;
        readonly List<Label> labels = new List<Label>();
        readonly List<UILabel> nativeLabels = new List<UILabel>();
        readonly List<WorldObjectHitTest.Caption> painted = new List<WorldObjectHitTest.Caption>();
        readonly ReadOnlyCollection<WorldObjectHitTest.Caption> paintedView;
        static readonly WorldObjectHitTest.Caption[] Empty = new WorldObjectHitTest.Caption[0];
        int used, screenWidth, screenHeight;
        public IList<WorldObjectHitTest.Caption> Captions
        {
            get { return screenWidth == Screen.width && screenHeight == Screen.height ? (IList<WorldObjectHitTest.Caption>)paintedView : Empty; }
        }
        public WorldObjectLabelRenderer(OverlayPresentation presentation)
        {
            this.presentation = presentation;
            paintedView = painted.AsReadOnly();
        }
        float Px(float value) { return presentation.Theme.Px(value); }
        public void Render(IList<WorldObjectHitTest.ProjectedObject> objects, WorldObjectHitTest.ProjectedObject hovered,
            bool overview, KeeperPlanState.Marker marker, Func<string, string> customName, string stationId = null,
            KeeperPlanState.Marker recipeStation = null, SnapshotInventory inventory = null)
        {
            if (Event.current.type != EventType.Repaint) return;
            presentation.Plaques.Clear();
            painted.Clear();
            foreach (var item in objects)
                if (item.entry.storage && item.entry.obj != null && item.rect.width > 0)
                    presentation.Plaques.ReserveChest(GuiRect(item.rect));
            if (presentation.Theme.StorageMarker == null || !overview && hovered == null && stationId == null && recipeStation == null) return;
            screenWidth = Screen.width; screenHeight = Screen.height;
            var color = GUI.color;
            var matrix = GUI.matrix;
            GUI.color = Color.white;
            GUI.matrix = Matrix4x4.identity;
            try
            {
                used = 0;
                Label hoverLabel = null;
                if (overview || stationId != null || recipeStation != null)
                {
                    foreach (var item in objects)
                        if (item.entry.obj != null && item.rect.width > 0 && !Marked(item, marker)
                            && (overview && !item.entry.hideOverview || stationId != null && item.entry.id == stationId || Marked(item, recipeStation)))
                        {
                            var label = Layout(item, customName, inventory, objects);
                            if (item == hovered) hoverLabel = label;
                        }
                }
                if (hovered != null && hovered.entry.obj != null && hoverLabel == null) hoverLabel = Layout(hovered, customName, inventory, objects);
                for (int i = 0; i < used; i++)
                    if (labels[i] != hoverLabel) Draw(labels[i], false, stationId, recipeStation);
                if (hoverLabel != null) Draw(hoverLabel, true, stationId, recipeStation);
            }
            finally { GUI.color = color; GUI.matrix = matrix; }
        }
        static bool Marked(WorldObjectHitTest.ProjectedObject item, KeeperPlanState.Marker marker)
        {
            return marker != null && marker.id == item.entry.id && marker.objId == item.entry.objectId;
        }
        Label Layout(WorldObjectHitTest.ProjectedObject item, Func<string, string> customName, SnapshotInventory inventory,
            IList<WorldObjectHitTest.ProjectedObject> objects)
        {
            string name = item.entry.name;
            if (item.entry.storage)
                name = customName(item.entry.id) ?? (inventory == null ? null : inventory.ShortLabel(item.entry.id, item.entry.objectId)) ?? name;
            var style = presentation.Theme.StorageMarker;
            float width = Mathf.Min(Screen.width - 2 * Px(5), Mathf.Min(Px(260), style.Name.CalcSize(new GUIContent(name)).x + Px(34)));
            var size = new Vector2(width, Px(26));
            var body = GuiRect(item.rect);
            var anchor = new Vector2(body.center.x, body.yMin - Px(item.entry.gardenBed ? 7 : 2));
            var hint = item.entry.gardenBed && item.entry.cropItem == null ? PlantingSpace(item, body) : new Rect();
            var rect = Place(anchor, size, hint, item, body, objects);
            if (rect.width <= 0) return null;
            if (used == labels.Count) labels.Add(new Label());
            var label = labels[used++];
            label.target = item; label.rect = rect; label.name = name;
            label.extraGap = Mathf.Max(0, Mathf.Max(anchor.y - rect.yMax, Mathf.Max(rect.yMin - body.yMax,
                Mathf.Max(body.xMin - rect.xMax, rect.xMin - body.xMax))));
            return label;
        }
        static Rect GuiRect(Rect screenRect)
        {
            return new Rect(screenRect.xMin, Screen.height - screenRect.yMax, screenRect.width, screenRect.height);
        }
        static Rect Pad(Rect rect, float x, float y)
        {
            return Rect.MinMaxRect(rect.xMin - x, rect.yMin - y, rect.xMax + x, rect.yMax + y);
        }
        Rect PlantingSpace(WorldObjectHitTest.ProjectedObject bed, Rect body)
        {
            var game = MainGame.me;
            if (game == null || game.player == null) return new Rect();
            var interaction = game.player.components.interaction;
            var nearest = interaction == null ? null : interaction.nearest;
            Rect player;
            bool projected = InteractionHintBounds.TryPlayerAnchors(out player);
            float nativeScale = Screen.height / 1152f;
            float reach = 32 * nativeScale;
            if (nearest != bed.entry.obj && (!projected || !Pad(player, reach, reach).Overlaps(body))) return new Rect();

            // A target can anchor its E row to the player's bubble point. Reserve
            // both sides of that point even while the native row or target is changing.
            var reserve = Pad(new Rect(body.xMin, body.yMin, body.width, 0), 0, reach);
            if (projected) reserve = InteractionHintBounds.Enclose(reserve, Pad(player, 80 * nativeScale, reach));
            var rows = InteractionHintBounds.ReadVisibleLabels(bed.entry.obj, nativeLabels);
            if (nearest != bed.entry.obj)
                rows = InteractionHintBounds.Enclose(rows, InteractionHintBounds.ReadVisibleLabels(nearest, nativeLabels));
            if (game.player != nearest && game.player != bed.entry.obj)
                rows = InteractionHintBounds.Enclose(rows, InteractionHintBounds.ReadVisibleLabels(game.player, nativeLabels));
            float gap = Mathf.Max(5 * nativeScale, Px(5));
            return Pad(InteractionHintBounds.Enclose(reserve, rows), gap, gap);
        }
        void Draw(Label label, bool hovered, string stationId, KeeperPlanState.Marker recipeStation)
        {
            var placement = label.rect;
            var style = presentation.Theme.StorageMarker;
            bool station = (stationId != null && label.target.entry.id == stationId) || Marked(label.target, recipeStation);
            GUI.Box(placement, GUIContent.none, hovered || station ? style.HoverPlaque : style.Plaque);
            if (station)
                GUI.DrawTexture(new Rect(placement.center.x - Px(7), placement.yMax, Px(14), Px(12)), style.Pointer);
            var icon = new Rect(placement.x + Px(5), placement.y + Px(5), Px(16), Px(16));
            if (label.target.entry.storage) GUI.DrawTexture(icon, style.Chest);
            else presentation.Icons.DrawIcon(icon, label.target.entry.cropItem ?? (label.target.entry.well ? "pail_water" : "hammer_2"));
            var text = new Rect(placement.x + Px(25), placement.y, placement.width - Px(30), Px(26));
            GUI.Label(text, label.name, style.Name);
            painted.Add(new WorldObjectHitTest.Caption(label.target.entry.obj, placement, label.extraGap));
        }
        Rect Place(Vector2 anchor, Vector2 size, Rect hint, WorldObjectHitTest.ProjectedObject target,
            Rect body, IList<WorldObjectHitTest.ProjectedObject> objects)
        {
            var rect = new Rect(Mathf.Clamp(anchor.x - size.x / 2, 6, Mathf.Max(6, Screen.width - size.x - 6)),
                Mathf.Clamp(anchor.y - size.y, 6, Mathf.Max(6, Screen.height - size.y - 6)), size.x, size.y);
            if (hint.width > 0 && rect.Overlaps(hint))
            {
                rect = ClearHint(rect, body, hint, target, objects);
                if (rect.width <= 0) return rect;
            }
            return presentation.Plaques.Place(rect, Px(5), hint, target.entry.storage);
        }
        Rect ClearHint(Rect rect, Rect body, Rect hint, WorldObjectHitTest.ProjectedObject target,
            IList<WorldObjectHitTest.ProjectedObject> objects)
        {
            var candidate = new Rect(rect.x, hint.yMin - rect.height, rect.width, rect.height);
            if (Fits(candidate, target, objects)) return candidate;

            candidate.y = Mathf.Max(body.yMax + Px(7), hint.yMax);
            if (Fits(candidate, target, objects)) return candidate;

            candidate.y = Mathf.Clamp(body.center.y - rect.height / 2, 6, Mathf.Max(6, Screen.height - rect.height - 6));
            float left = Mathf.Min(body.xMin - Px(7), hint.xMin) - rect.width;
            float right = Mathf.Max(body.xMax + Px(7), hint.xMax);
            bool preferLeft = rect.x - left <= right - rect.x;
            candidate.x = preferLeft ? left : right;
            if (Fits(candidate, target, objects)) return candidate;
            candidate.x = preferLeft ? right : left;
            return Fits(candidate, target, objects) ? candidate : new Rect();
        }
        static bool Fits(Rect rect, WorldObjectHitTest.ProjectedObject target, IList<WorldObjectHitTest.ProjectedObject> objects)
        {
            if (rect.xMin < 6 || rect.xMax > Screen.width - 6 || rect.yMin < 6 || rect.yMax > Screen.height - 6) return false;
            foreach (var item in objects)
                if (item != target && item.entry.obj != null && item.rect.width > 0 && rect.Overlaps(GuiRect(item.rect)))
                    return false;
            return true;
        }
        public void Clear()
        {
            presentation.Plaques.Clear();
            painted.Clear();
            foreach (var label in labels) { label.target = null; label.name = null; }
            used = 0;
        }
    }
}
