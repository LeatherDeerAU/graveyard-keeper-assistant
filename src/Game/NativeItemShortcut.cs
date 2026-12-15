using System;
using System.Linq;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Localization;
using KeeperAssistantMod.UI;
using UnityEngine;
using Section = KeeperRecipes.Page.Section;

namespace KeeperAssistantMod.Game
{
    // Resolve the live top window again on every key edge. No selection, events or
    // pooled NGUI widgets are retained. The preview owns no mouse hit targets.
    internal sealed class NativeItemShortcut
    {
        readonly OverlayContext context;
        readonly StorageTitleEditor titles;
        readonly OverlayWindow overlay;
        readonly VendorQuoteReader vendors = new VendorQuoteReader();
        internal KeyCode Key = KeyCode.F6;
        object world;
        string item, method, caption, primary, secondary, keyLabel, shiftedKeyLabel;
        int hintFrame = -1, generation;
        float since, refreshAt;
        Section action;
        bool hasUses;
        Vector2 pointer;
        Rect slot;
        internal Rect hintBounds;

        internal NativeItemShortcut(OverlayContext context, StorageTitleEditor titles, OverlayWindow overlay)
        {
            this.context = context;
            this.titles = titles;
            this.overlay = overlay;
        }

        public void Clear()
        {
            world = item = method = caption = null;
            hintFrame = -1;
        }

        public void Tick()
        {
            var mouse = Input.mousePosition;
            bool pressed = Key != KeyCode.None && Input.GetKeyDown(Key);
            Handle(UICamera.hoveredObject, new Vector2(mouse.x, Screen.height - mouse.y),
                pressed, pressed && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)));
        }

        internal bool Handle(GameObject target, Vector2 position, bool pressed, bool shift)
        {
            hintFrame = -1;
            hintBounds = new Rect();
            var session = context.Session;
            string id, recipe;
            if (!KeeperHotkeys.AllowsToggle(Key, UICamera.inputHasFocus, overlay.HasKeyboardFocus) ||
                target == null || !target.activeInHierarchy ||
                !MainGame.game_started || MainGame.game_starting || session.State.activeSaveKey == null ||
                session.IdentityError != null || context.Snapshot == null || !context.Catalog.Ready ||
                UICamera.isDragging || Input.GetMouseButton(0) ||
                Input.GetMouseButton(1) || Input.GetMouseButton(2) || titles.OwnsInput ||
                overlay.ContainsWorldPointer(position) || !Resolve(target, out id, out recipe))
            {
                Clear();
                return false;
            }
            float now = Time.realtimeSinceStartup;
            if (id != item || method != recipe || !ReferenceEquals(world, session.Document)
                || generation != context.Catalog.Generation)
            {
                world = session.Document;
                item = id;
                method = recipe;
                generation = context.Catalog.Generation;
                since = now;
                refreshAt = 0;
            }
            // Skip transient mouseovers. An actual key press never waits for the tooltip.
            if (!pressed && now - since < .16f) return false;
            if (pressed || now >= refreshAt)
            {
                var index = context.Catalog.Index;
                hasUses = method == null && index.GroupedUses(item, false).All.Count != 0;
                var quote = method == null ? vendors.Read(item, 1) : null;
                action = Persistence.AssistantSession.InspectSection(method, quote != null && quote.complete &&
                    quote.offers.Any(o => o.canBuy == true), hasUses, method != null || index.Options(item).Count != 0);
                refreshAt = now + 2f;
                caption = null;
            }
            if (pressed)
            {
                session.InspectItem(item, method, shift && hasUses ? Section.Uses : action);
                Clear();
                return true;
            }
            pointer = position;
            slot = SlotBounds(target);
            string key = KeeperHotkeys.Format(Key, Application.platform == RuntimePlatform.OSXPlayer ||
                Application.platform == RuntimePlatform.OSXEditor);
            if (caption == null || key != keyLabel)
            {
                keyLabel = key;
                shiftedKeyLabel = "Shift+" + key;
                string lang = context.Snapshot.language;
                caption = ModText.Get("inspect.title", lang, KeeperRecipes.Title(context.Presentation.Labels.Name(item)));
                primary = ModText.Get(action == Section.Sale ? "inspect.sell" : action == Section.Craft ?
                    "inspect.craft" : action == Section.Uses ? "inspect.uses" : "inspect.stock", lang);
                secondary = hasUses && action != Section.Uses ? ModText.Get("inspect.uses", lang) : null;
            }
            hintFrame = Time.frameCount;
            return true;
        }

        // NGUI's orthographic camera can draw UI on either side of z=0. The native
        // selection frame supplies the geometry even when it is hidden for mouse input.
        static Rect SlotBounds(GameObject target)
        {
            var cam = MainGame.me.gui_cam;
            var cell = target.GetComponentInParent<BaseItemCellGUI>();
            if (cam == null || cell == null || cell.container == null) return new Rect();
            var frame = cell.container.selection ?? cell.container.gamepad_frame ?? cell.container.icon;
            if (frame == null) return new Rect();
            var corners = frame.worldCorners;
            Vector3 a = cam.WorldToScreenPoint(corners[0]), b = cam.WorldToScreenPoint(corners[2]);
            // The native frame includes a transparent border outside the cell.
            float inset = Mathf.Abs(a.y - b.y) * .09f;
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x) + inset, Screen.height - Mathf.Max(a.y, b.y) + inset,
                Mathf.Max(a.x, b.x) - inset, Screen.height - Mathf.Min(a.y, b.y) - inset);
        }

        bool Resolve(GameObject target, out string id, out string recipe)
        {
            id = recipe = null;
            var gui = GUIElements.me;
            if (gui == null) return false;
            if (gui.craft != null && gui.craft.is_shown_and_top)
            {
                var row = target.GetComponentInParent<CraftItemGUI>();
                if (row == null || !row.transform.IsChildOf(gui.craft.transform)) return false;
                var craft = row.current_craft ?? row.craft_definition;
                if (craft == null) return false;
                var r = context.Catalog.Recipes.FirstOrDefault(x => x.id == craft.id);
                id = KeeperRecipes.InspectOutput(context.Catalog.Index, r);
                if (id == null) return false;
                recipe = r.id;
                return true;
            }
            bool chest = gui.chest != null && gui.chest.is_shown_and_top;
            bool pack = gui.inventory != null && gui.inventory.is_shown_and_top;
            var vendor = gui.vendor;
            bool trade = vendor != null && vendor.is_shown_and_top;
            if (!chest && !pack && !trade) return false;
            var cell = target.GetComponentInParent<BaseItemCellGUI>();
            if (cell == null || cell.item == null || cell.item.value <= 0 ||
                string.IsNullOrEmpty(cell.item_id) || cell.item_id != cell.item.id) return false;
            var t = cell.transform;
            // Do not handle the temporary offer baskets in the trade dialog.
            if (!(chest && t.IsChildOf(gui.chest.transform) || pack && t.IsChildOf(gui.inventory.transform) ||
                trade && (vendor.vendor_panel != null && t.IsChildOf(vendor.vendor_panel.transform) ||
                          vendor.player_panel != null && t.IsChildOf(vendor.player_panel.transform)))) return false;
            id = cell.item_id;
            return true;
        }

        public void Render()
        {
            if (hintFrame != Time.frameCount || Event.current.type != EventType.Repaint || caption == null) return;
            var ui = context.Presentation.Theme;
            var shell = ui.Shell;
            var theme = ui.Notebook;
            if (theme == null || shell == null) return;
            float w = ui.Px(252), h = ui.Px(secondary == null ? 74 : 106);
            float gap = ui.Px(12);
            float margin = (Screen.width - Screen.height * .88f) * .5f;
            float anchor = slot.width > 0 ? slot.center.x : Screen.width * .5f;
            float side = anchor > Screen.width / 2f ? Screen.width - margin + gap : margin - w - gap;
            var r = new Rect(Mathf.Round(side), Mathf.Round(Mathf.Clamp(slot.center.y - h * .5f, gap, Screen.height - h - gap)), w, h);
            if (slot.width == 0 || margin < w + gap * 2 || Blocked(r))
            {
                r.x = Mathf.Round(Mathf.Clamp(anchor - w / 2, gap, Screen.width - w - gap));
                r.y = gap;
                if (Blocked(r)) r.y = Screen.height - h - gap;
                if (Blocked(r)) r.x = Screen.width - w - gap;
                if (Blocked(r)) r.x = gap;
                if (Blocked(r)) return;
            }
            hintBounds = r;
            if (slot.width > 0 && !overlay.OccludesWorldRect(new Rect(slot.x, Screen.height - slot.yMax, slot.width, slot.height)))
            {
                float line = ui.Px(2);
                GUI.DrawTexture(new Rect(slot.x, slot.y, slot.width, line), shell.ActiveRule);
                GUI.DrawTexture(new Rect(slot.x, slot.yMax - line, slot.width, line), shell.ActiveRule);
                GUI.DrawTexture(new Rect(slot.x, slot.y, line, slot.height), shell.ActiveRule);
                GUI.DrawTexture(new Rect(slot.xMax - line, slot.y, line, slot.height), shell.ActiveRule);
            }
            GUI.Label(r, GUIContent.none, shell.Popup);
            GUI.DrawTexture(new Rect(anchor > r.center.x ? r.xMax - ui.Px(3) : r.x, r.y + ui.Px(4), ui.Px(3), h - ui.Px(8)), shell.ActiveRule);
            context.Presentation.Icons.DrawIcon(new Rect(r.x + ui.Px(12), r.y + ui.Px(8), ui.Px(24), ui.Px(24)), item);
            ui.Items.DrawQualityMark(new Rect(r.x + ui.Px(27), r.y + ui.Px(5), ui.Px(12), ui.Px(12)), KeeperRecipes.Quality(item));
            float max = r.width - ui.Px(56);
            GUI.Label(new Rect(r.x + ui.Px(42), r.y + ui.Px(9), max, ui.Px(22)),
                theme.Layout.FitSingleLine(caption, theme.Section, max), theme.Section);
            float x = r.x + ui.Px(14), end = r.xMax - ui.Px(9);
            float keyEnd = x + Mathf.Min((end - x) * .56f, shell.Hints.KeyWidth(secondary == null ? keyLabel : shiftedKeyLabel));
            DrawKey(keyLabel, primary, x, keyEnd, end, r.y + ui.Px(38));
            if (secondary != null) DrawKey(shiftedKeyLabel, secondary, x, keyEnd, end, r.y + ui.Px(70));
        }

        bool Blocked(Rect r)
        {
            return r.Contains(pointer) || overlay.OccludesWorldRect(new Rect(r.x, Screen.height - r.yMax, r.width, r.height));
        }

        void DrawKey(string key, string label, float x, float keyEnd, float end, float y)
        {
            var ui = context.Presentation.Theme;
            var theme = ui.Notebook;
            float width = Mathf.Min(keyEnd - x, ui.Shell.Hints.KeyWidth(key));
            ui.Shell.Hints.DrawKeys(new Rect(keyEnd - width, y + ui.Px(1), width, ui.Px(24)), key);
            x = keyEnd + ui.Px(8);
            GUI.Label(new Rect(x, y + ui.Px(2), end - x, ui.Px(23)),
                theme.Layout.FitSingleLine(label, theme.Body, end - x), theme.Body);
        }
    }
}
