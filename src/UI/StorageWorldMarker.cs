using System;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // World marker animation, item count and plaque. Textures remain owned by the theme/icons.
    public sealed class StorageWorldMarker
    {
        readonly ItemIcons icons;
        readonly WorldPlaqueLayout layout;
        readonly Func<Store, float?> visibleCenterX;
        KeeperPlanState.Marker displayedMarker;
        float markerShownAt;
        public StorageWorldMarker(ItemIcons icons, Func<Store, float?> visibleCenterX = null, WorldPlaqueLayout layout = null)
        {
            this.icons = icons;
            this.layout = layout;
            this.visibleCenterX = visibleCenterX;
        }
        public void Reset() { displayedMarker = null; }
        public void Render(GameSnapshot snapshot, KeeperPlanState.Marker marker, Func<float, float> Px,
            StorageMarkerTheme style, string customName = null, string legacyItem = null, bool showName = true, int otherItems = 0)
        {
            if (snapshot == null || !snapshot.gameStarted || marker == null || MainGame.me == null || MainGame.me.world_cam == null)
            {
                displayedMarker = null;
                return;
            }
            // Never paint an IMGUI marker over the game's pause/menu screens.
            if (MainGame.paused) return;
            var store = snapshot.stores.FirstOrDefault(s => s.id == marker.id && s.objId == marker.objId);
            if (store == null)
                return;
            var pos = MainGame.me.world_cam.WorldToScreenPoint(new Vector3(store.x, store.y, store.z));
            if (visibleCenterX != null) pos.x = visibleCenterX(store) ?? pos.x;
            if (pos.z < 0 || pos.x < 0 || pos.x > Screen.width || pos.y < 0 || pos.y > Screen.height)
                return;
            if (!ReferenceEquals(displayedMarker, marker))
            {
                displayedMarker = marker;
                markerShownAt = Time.realtimeSinceStartup;
            }
            float elapsed = Time.realtimeSinceStartup - markerShownAt;
            float bounce = elapsed < .6f ? Mathf.Sin(elapsed / .6f * Mathf.PI) * Px(8) : 0;
            float bob = Mathf.Round(Mathf.Sin(elapsed * 3f) * Px(2));
            float pixel = Mathf.Max(1, Mathf.Round(Px(1.5f)));
            float width = 11 * pixel, height = 10 * pixel;
            float center = Mathf.Round(pos.x);
            float bottom = Mathf.Round(Screen.height - pos.y - Px(20) - bounce - bob);
            var pointer = new Rect(Mathf.Round(center - width / 2), bottom - height, width, height);
            string item = marker.item ?? legacyItem;
            var inventory = snapshot.inventoryIndex;
            // The pointer stays on the actual chest even when its caption must move.
            if (Event.current.type != EventType.Repaint) return;
            bool hasItem = !string.IsNullOrEmpty(item);
            if (!showName && !hasItem) { GUI.DrawTexture(pointer, style.Pointer); return; }
            string title = customName ?? (inventory == null ? store.name : inventory.ShortLabel(store));
            if (otherItems > 0) title += " (+" + otherItems + ")";
            var name = new GUIContent(title);
            string count = hasItem ? inventory.InStore(store, item).ToString() : "";
            float countWidth = hasItem ? style.Count.CalcSize(new GUIContent(count)).x + Px(5) : 0;
            float titleWidth = showName ? style.Name.CalcSize(name).x + Px(6) : 0;
            float plaqueWidth = Mathf.Min(Screen.width - 2 * Px(5), Mathf.Min(Px(400), Px(30) + countWidth + titleWidth));
            float plaqueHeight = Px(26);
            var rect = new Rect(Mathf.Clamp(center - plaqueWidth / 2, Px(5), Screen.width - plaqueWidth - Px(5)),
                Mathf.Clamp(pointer.y - plaqueHeight, Px(5), Screen.height - plaqueHeight - Px(5)), plaqueWidth, plaqueHeight);
            GUI.DrawTexture(pointer, style.Pointer);
            if (layout != null) rect = layout.Place(rect, Px(5), new Rect(), aboveChest: true);
            if (rect.width <= 0) return;
            GUI.Box(rect, GUIContent.none, style.Plaque);
            var icon = new Rect(rect.x + Px(5), rect.y + Px(5), Px(16), Px(16));
            if (hasItem) icons.DrawIcon(icon, item);
            else GUI.DrawTexture(icon, style.Chest);
            float left = rect.x + Px(25);
            if (hasItem)
            {
                GUI.Label(new Rect(left, rect.y, countWidth, rect.height), count, style.Count);
                left += countWidth;
            }
            if (showName) GUI.Label(new Rect(left, rect.y, Mathf.Max(0, rect.xMax - left - Px(5)), rect.height), name, style.Name);
        }
    }
}
