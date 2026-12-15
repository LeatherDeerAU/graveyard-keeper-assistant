using System;
using System.Collections.Generic;
using HarmonyLib;
using KeeperAssistantMod.Persistence;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // A separate native NGUI frame leaves mouse/gamepad selection and slot callbacks intact.
    public sealed class StorageItemHighlight : IDisposable
    {
        sealed class Highlight
        {
            public UI2DSprite frame;
            public int seen;
        }
        readonly AssistantSession session;
        readonly List<BaseItemCellGUI> cells = new List<BaseItemCellGUI>();
        readonly Dictionary<BaseItemCellGUI, Highlight> highlights = new Dictionary<BaseItemCellGUI, Highlight>();
        readonly List<BaseItemCellGUI> stale = new List<BaseItemCellGUI>();
        static readonly System.Reflection.FieldInfo ChestObject = AccessTools.Field(typeof(ChestGUI), "_chest_obj");

        public StorageItemHighlight(AssistantSession session) { this.session = session; }

        public void Tick()
        {
            var marker = session.Document.markedContainer;
            string item = marker == null ? null : marker.item ?? session.State.expandedStock;
            var chest = GUIElements.me == null ? null : GUIElements.me.chest;
            var storage = chest == null || !chest.is_shown_and_top || !MainGame.game_started || MainGame.game_starting
                || session.IdentityError != null || session.State.activeSaveKey == null || (string.IsNullOrEmpty(item) && session.GoalProgress == null)
                ? null : ChestObject.GetValue(chest) as WorldGameObject;
            if (storage == null || storage.obj_def == null || !storage.obj_def.open_in_multiinventory || chest.chest_panel == null)
            {
                Clear();
                return;
            }

            // The chest panel can contain several nearby storage inventories. Never scan player_panel.
            chest.chest_panel.GetComponentsInChildren<BaseItemCellGUI>(false, cells);
            foreach (var cell in cells)
            {
                if (cell == null || !cell.gameObject.activeInHierarchy || (cell.item_id != item && !session.GoalWants(cell.item_id))
                    || cell.item == null || cell.item.value <= 0 || cell.container == null) continue;
                var source = cell.container.selection != null ? cell.container.selection : cell.container.gamepad_frame;
                if (source == null || source.sprite2D == null) continue;
                Highlight highlight;
                if (!highlights.TryGetValue(cell, out highlight))
                {
                    highlight = new Highlight();
                    highlights.Add(cell, highlight);
                }
                if (highlight.frame == null)
                {
                    var go = new GameObject("KeeperAssistant_WantedItemFrame");
                    go.layer = source.gameObject.layer;
                    go.transform.SetParent(source.transform.parent, false);
                    highlight.frame = go.AddComponent<UI2DSprite>();
                }
                var frame = highlight.frame;
                // Follow the native slot's geometry, scaling and clipping, including two-cell items.
                if (frame.transform.parent != source.transform.parent)
                    frame.transform.SetParent(source.transform.parent, false);
                frame.transform.localPosition = source.transform.localPosition;
                frame.transform.localRotation = source.transform.localRotation;
                frame.transform.localScale = source.transform.localScale;
                frame.sprite2D = source.sprite2D;
                frame.material = source.material;
                frame.shader = source.shader;
                frame.type = source.type;
                frame.flip = source.flip;
                frame.pivot = source.pivot;
                frame.width = source.width;
                frame.height = source.height;
                frame.drawRegion = source.drawRegion;
                frame.depth = Math.Max(source.depth, cell.container.icon == null ? source.depth : cell.container.icon.depth + 1);
                frame.color = new Color32(255, 211, 110, 255);
                frame.enabled = true;
                frame.gameObject.SetActive(true);
                highlight.seen = Time.frameCount;
            }
            stale.Clear();
            foreach (var pair in highlights)
                if (pair.Key == null || pair.Value.seen != Time.frameCount)
                {
                    Release(pair.Value);
                    stale.Add(pair.Key);
                }
            foreach (var cell in stale) highlights.Remove(cell);
        }
        static void Release(Highlight highlight)
        {
            if (highlight.frame == null) return;
            highlight.frame.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(highlight.frame.gameObject);
        }
        void Clear()
        {
            foreach (var highlight in highlights.Values) Release(highlight);
            highlights.Clear();
            cells.Clear();
            stale.Clear();
        }
        public void Dispose() { Clear(); }
    }
}
