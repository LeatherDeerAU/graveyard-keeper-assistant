using System;
using System.Globalization;
using HarmonyLib;
using KeeperAssistantMod.Localization;
using KeeperAssistantMod.Persistence;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // Uses the game's NGUI header, font, input and scale. No game/save object is modified.
    public sealed class StorageTitleEditor : IDisposable
    {
        static StorageTitleEditor active;
        readonly AssistantSession session;
        readonly Action<string> log;
        Harmony harmony, retiringHarmony;
        ChestGUI chest;
        WorldGameObject storage;
        BaseInventoryWidget boundWidget;
        UILabel original, title;
        UI2DSprite renameIcon;
        Tooltip renameHint;
        string hintLanguage;
        UIInput input;
        string worldKey, uniqueId, vanilla;
        bool editing, originalEnabled, releasing;
        int consumedFrame = -1;
        internal bool OwnsInput { get { return editing || consumedFrame == Time.frameCount; } }
        public Action<Exception> OnError;
        internal Action<WorldGameObject> OnOpened;
        static readonly System.Reflection.FieldInfo ChestObject = AccessTools.Field(typeof(ChestGUI), "_chest_obj");

        public StorageTitleEditor(AssistantSession session, Action<string> log)
        {
            this.session = session;
            this.log = log;
        }
        public void Tick()
        {
            if (releasing) Dispose();
            if (harmony == null)
            {
                var patcher = new Harmony("local.keeper.storage-title." + Guid.NewGuid().ToString("N"));
                try
                {
                    patcher.Patch(AccessTools.Method(typeof(ChestGUI), "Update"),
                        prefix: new HarmonyMethod(typeof(StorageTitleEditor), "BeforeChestUpdate"));
                }
                catch { patcher.UnpatchSelf(); throw; }
                harmony = patcher;
            }
            active = this;
            var gui = GUIElements.me == null ? null : GUIElements.me.chest;
            var obj = gui == null || !gui.is_shown || !MainGame.game_started || MainGame.game_starting
                || session.IdentityError != null || session.State.activeSaveKey == null
                ? null : ChestObject.GetValue(gui) as WorldGameObject;
            // Excludes corpses, vendors and other special inventories using ChestGUI.
            if (obj != null && (obj.obj_def == null || !obj.obj_def.open_in_multiinventory)) obj = null;
            // Other storage mods may pool the panel or hide and rebind a widget while
            // ChestGUI remains open. Retire the clone before reading or editing its new row.
            if (obj == null || storage != obj || title == null || worldKey != session.State.activeSaveKey ||
                !HeaderMatches(obj))
            {
                ReleaseHeader();
                if (obj != null) Attach(gui, obj);
            }
            if (title == null) return;
            RefreshOriginal();
            if (!editing) title.text = DisplayName();
            else if (!input.isSelected && !Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter))
                Finish(false);
            if (renameIcon != null)
            {
                UpdateRenameHint();
                renameIcon.gameObject.SetActive(!editing);
                var corners = title.localCorners;
                float center = (corners[0].x + corners[2].x) * .5f;
                renameIcon.transform.localPosition = new Vector3(Mathf.Min(corners[2].x - 11,
                    center + title.printedSize.x * .5f + 11), (corners[0].y + corners[2].y) * .5f, 0);
            }
        }
        bool HeaderMatches(WorldGameObject obj)
        {
            return ReferenceEquals(boundWidget, null) || (boundWidget != null && original != null && obj != null &&
                original.gameObject.activeInHierarchy && boundWidget.header_label == original &&
                ReferenceEquals(boundWidget.inventory_data, obj.data));
        }
        string DisplayName() { return session.StorageName(uniqueId) ?? vanilla; }
        void RefreshOriginal()
        {
            if (original == null) return;
            vanilla = original.text;
            // The game's localizer can update after this Tick, so follow its font
            // on subsequent ticks as well as on the frame the language changes.
            title.bitmapFont = original.bitmapFont;
            title.trueTypeFont = original.trueTypeFont;
            title.fontSize = original.fontSize;
            title.fontStyle = original.fontStyle;
            title.spacingX = original.spacingX;
            title.spacingY = original.spacingY;
        }
        void Attach(ChestGUI gui, WorldGameObject obj)
        {
            if (gui.chest_panel == null || obj.data == null) return;
            if (OnOpened != null) OnOpened(obj);
            // panel_title is unassigned in the shipped chest prefab. Resolve the actual
            // inventory widget by its data reference, never by a localized label or position.
            foreach (var widget in gui.chest_panel.GetComponentsInChildren<BaseInventoryWidget>())
                if (widget != null && ReferenceEquals(widget.inventory_data, obj.data) && widget.header_label != null &&
                    widget.header_label.gameObject.activeInHierarchy)
                { boundWidget = widget; original = widget.header_label; break; }
            if (original == null) return;
            chest = gui;
            storage = obj;
            uniqueId = obj.unique_id.ToString(CultureInfo.InvariantCulture);
            worldKey = session.State.activeSaveKey;
            vanilla = original.text;
            originalEnabled = original.enabled;
            // Clone only the header; remove localizers/listeners that belong to the game.
            var go = UnityEngine.Object.Instantiate(original.gameObject, original.transform.parent, false);
            go.name = "KeeperAssistant_StorageTitle";
            foreach (var component in go.GetComponents<MonoBehaviour>())
                if (!(component is UILabel)) { component.enabled = false; UnityEngine.Object.Destroy(component); }
            title = go.GetComponent<UILabel>();
            title.enabled = true;
            title.supportEncoding = false;
            title.maxLineCount = 1;
            title.overflowMethod = UILabel.Overflow.ShrinkContent;
            title.text = DisplayName();
            original.enabled = false;
            NGUITools.AddWidgetCollider(go);
            input = go.AddComponent<UIInput>();
            input.label = title;
            input.characterLimit = 48;
            input.savedAs = "";
            input.selectAllTextOnFocus = true;
            input.activeTextColor = original.color;
            input.defaultText = "";
            input.onReturnKey = UIInput.OnReturnKey.Submit;
            input.enabled = false;
            EventDelegate.Add(input.onSubmit, () => Handle(() => Finish(true)));
            UIEventListener.Get(go).onClick += ignored => Handle(Begin);
            AddRenameIcon();
            log("Storage title attached: " + uniqueId);
        }
        void AddRenameIcon()
        {
            // Use the game's feather asset and the same material as native item icons.
            var feather = EasySpritesCollection.GetSprite(new Item("pen_1").GetIcon(), true, "");
            if (feather == null) { log("Storage rename feather is not available."); return; }
            var go = new GameObject("KeeperAssistant_RenameFeather");
            go.layer = title.gameObject.layer;
            go.transform.SetParent(title.transform, false);
            renameIcon = go.AddComponent<UI2DSprite>();
            renameIcon.sprite2D = feather;
            foreach (var cell in chest.chest_panel.GetComponentsInChildren<BaseItemCellGUI>())
            {
                if (cell.x1 == null || cell.x1.icon == null) continue;
                renameIcon.material = cell.x1.icon.material;
                renameIcon.shader = cell.x1.icon.shader;
                break;
            }
            renameIcon.width = renameIcon.height = 20;
            renameIcon.depth = title.depth + 1;
            NGUITools.AddWidgetCollider(go);
            UIEventListener.Get(go).onClick += ignored => Handle(Begin);
            // The game's manager owns hover detection, bubble placement and localized fonts.
            renameHint = go.AddComponent<Tooltip>();
            renameHint.alignment = WidgetsBubbleGUI.Alignment.Center;
            UpdateRenameHint();
        }
        void UpdateRenameHint()
        {
            if (renameHint == null || hintLanguage == ItemLabels.Language) return;
            hintLanguage = ItemLabels.Language;
            renameHint.Hide();
            renameHint.SetText(ModText.Get("storage.rename", hintLanguage), UITextStyles.TextStyle.DialogText);
        }
        void Begin()
        {
            if (editing || title == null || session.State.documentBlocked || !chest.is_shown_and_top) return;
            if (renameHint != null)
            {
                renameHint.available = false;
                renameHint.Hide();
            }
            editing = true;
            input.enabled = true;
            input.value = session.StorageName(uniqueId) ?? "";
            input.isSelected = true;
        }
        void Finish(bool save)
        {
            if (!editing) return;
            consumedFrame = Time.frameCount;
            if (save && worldKey == session.State.activeSaveKey && chest != null && chest.is_shown && HeaderMatches(storage))
                session.RenameStorage(uniqueId, input.value);
            editing = false;
            input.isSelected = false;
            input.enabled = false;
            title.text = DisplayName();
            if (renameHint != null) renameHint.available = true;
        }
        static bool BeforeChestUpdate(ChestGUI __instance)
        {
            var editor = active;
            if (editor == null || editor.chest != __instance) return true;
            try { return editor.BeforeUpdate(); }
            catch (Exception ex) { editor.Report(ex); return true; }
        }
        bool BeforeUpdate()
        {
            if (editing)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) Finish(false);
                else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Finish(true);
                // BaseGUI interprets typing as transfer/close shortcuts. Leave NGUI input running.
                return false;
            }
            return consumedFrame != Time.frameCount;
        }
        void Handle(Action action)
        {
            // A destroyed header may still have queued NGUI events this frame.
            if (active != this || title == null || !title.gameObject.activeInHierarchy) return;
            try { action(); }
            catch (Exception ex) { Report(ex); }
        }
        void Report(Exception ex)
        {
            if (OnError != null) OnError(ex);
            else { log("Storage title: " + ex); Dispose(); }
        }
        void ReleaseHeader()
        {
            editing = false;
            // Complete the input/visibility teardown even when an earlier native
            // operation throws. Keep references on failure so retry can finish it.
            try { if (renameHint != null) renameHint.Hide(); }
            finally
            {
                try
                {
                    if (input != null) { input.enabled = false; input.isSelected = false; }
                }
                finally
                {
                    try
                    {
                        if (title != null)
                        {
                            title.gameObject.SetActive(false);
                            UnityEngine.Object.Destroy(title.gameObject);
                        }
                    }
                    finally { if (original != null) original.enabled = originalEnabled; }
                }
            }
            renameHint = null;
            hintLanguage = null;
            renameIcon = null;
            boundWidget = null;
            chest = null; storage = null; original = title = null; input = null;
            uniqueId = worldKey = vanilla = null;
        }
        public void PrepareHandoff()
        {
            // Finish while the input still owns its text, before deselection can submit.
            Finish(true);
            Dispose();
        }
        public void Dispose()
        {
            if (active == this) active = null;
            releasing = true;
            try { ReleaseHeader(); }
            finally
            {
                if (harmony != null) { retiringHarmony = harmony; harmony = null; }
                // Retain a failed unpatch for retry, without treating it as an active hook.
                if (retiringHarmony != null) { retiringHarmony.UnpatchSelf(); retiringHarmony = null; }
            }
            releasing = false;
        }
    }
}
