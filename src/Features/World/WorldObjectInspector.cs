using System;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.UI;
using UnityEngine;

namespace KeeperAssistantMod.Features.World
{
    // Coordinates the feature and its shortcut. Discovery, picking and IMGUI have separate owners.
    public sealed class WorldObjectInspector : IDisposable
    {
        readonly AssistantSession session;
        readonly OverlayWindow notebook;
        readonly OverlayPresentation presentation;
        readonly WorldObjectRegistry registry;
        readonly WorldObjectHitTest hitTest;
        readonly WorldObjectLabelRenderer labels;
        readonly Func<string, string> storageName;
        WorldObjectHitTest.ProjectedObject hovered;
        string worldKey;
        object worldSave;
        internal KeyCode ToggleWorldLabelsKey = KeeperHotkeys.DefaultWorldLabels;

        public WorldObjectInspector(AssistantSession session, RecipeCatalogReader catalog, OverlayWindow notebook,
            OverlayPresentation presentation, Action<string> log)
        {
            this.session = session; this.notebook = notebook; this.presentation = presentation;
            registry = new WorldObjectRegistry(catalog, session.HasOpenedStorage);
            hitTest = new WorldObjectHitTest(log);
            labels = new WorldObjectLabelRenderer(presentation);
            storageName = session.StorageName;
        }
        bool Ready()
        {
            return MainGame.game_started && !MainGame.game_starting && MainGame.me != null && MainGame.me.world_cam != null
                && session.IdentityError == null && session.State.activeSaveKey != null && !MainGame.paused
                && BaseGUI.all_guis_closed && GUIElements.me != null;
        }
        public void Tick()
        {
            presentation.HoveredWorldStorage = null;
            object save = MainGame.me == null ? null : MainGame.me.save;
            if (worldKey != session.State.activeSaveKey || !ReferenceEquals(worldSave, save))
            {
                if (worldKey != null) session.State.worldLabels = false;
                worldKey = session.State.activeSaveKey;
                worldSave = save;
                Dispose();
            }
            if (!Ready()) { Hide(); return; }
            if (ToggleWorldLabelsKey != KeyCode.None && Input.GetKeyDown(ToggleWorldLabelsKey) &&
                KeeperHotkeys.AllowsToggle(ToggleWorldLabelsKey, UICamera.inputHasFocus, GUIUtility.keyboardControl != 0))
            {
                session.State.worldLabels = !session.State.worldLabels;
                labels.Clear();
            }
            var camera = MainGame.me.world_cam;
            if (registry.Tick())
            {
                if (registry.ZoneChanged)
                {
                    Hide();
                    hitTest.Dispose();
                }
                hitTest.Refresh(registry.Objects, camera);
            }
            hitTest.Update(camera);
            var mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            var guiMouse = new Vector2(mouse.x, Screen.height - mouse.y);
            bool overUi = notebook.ContainsWorldPointer(guiMouse) || UICamera.isOverUI;
            var hover = overUi ? null : hitTest.HitCaption(labels.Captions, guiMouse, hovered, presentation.Theme.Px(8), camera);
            if (hover == null && !overUi) hover = hitTest.HitSprite(mouse, camera);
            hitTest.Show(hover);
            hovered = hover;
            if (hover != null && hover.entry.storage) presentation.HoveredWorldStorage = hover.entry.id;
        }
        public void Render(SnapshotInventory inventory = null)
        {
            if (!Ready()) { labels.Clear(); return; }
            labels.Render(hitTest.Objects, hovered, session.State.worldLabels, session.Document.markedContainer,
                storageName, session.MarkedGoalStation, session.MarkedRecipeStation, inventory);
        }
        public float? StorageScreenCenter(Store store)
        {
            if (!Ready() || worldKey != session.State.activeSaveKey || !ReferenceEquals(worldSave, MainGame.me.save))
                return null;

            foreach (var item in hitTest.Objects)
                if (item.entry.storage && item.entry.obj != null && item.rect.width > 0
                    && item.entry.id == store.id && item.entry.objectId == store.objId)
                    return item.rect.x + item.rect.width / 2f;

            return null;
        }
        void Hide()
        {
            hovered = null;
            labels.Clear();
            hitTest.Hide();
        }
        public void Dispose()
        {
            Hide();
            registry.Clear();
            hitTest.Dispose();
            presentation.HoveredWorldStorage = null;
        }
    }
}
