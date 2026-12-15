using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    sealed class QuestCharacterNavigation : OverlayPanel
    {
        // NPCsListGUI rebuilds NPCItemGUI rows on every open. This field is the
        // exact KnownNPC used by Draw, regardless of language or duplicate names.
        static readonly FieldInfo RowOwner = AccessTools.Field(typeof(NPCItemGUI), "_linked_npc");
        readonly QuestGuideService quests;
        readonly Action<string> browse;
        readonly List<CharacterRow> rows = new List<CharacterRow>();
        UILabel[] listLabels = new UILabel[0];
        NPCsListGUI boundList;
        GameSave boundSave;
        IGameSnapshotView boundSnapshot;
        HashSet<string> available;
        GameGUI originMenu;
        readonly NativeQuestReturn questReturn;
        string focusNpc, highlightedNpc;
        int focusAt;
        readonly List<CharacterRow> visibleLinks = new List<CharacterRow>();

        sealed class CharacterRow
        {
            public readonly NPCItemGUI Item;
            public readonly string NativeId, CharacterId;
            public readonly Bounds Bounds;
            public Rect Link;
            public bool Compact;
            public CharacterRow(NPCItemGUI item, string id)
            {
                Item = item; NativeId = id; CharacterId = QuestCharacterNavigation.CharacterId(id);
                Bounds = NGUIMath.CalculateRelativeWidgetBounds(item.transform, item.transform, false, false);
            }
        }

        public QuestCharacterNavigation(OverlayPresentation presentation, QuestGuideService quests,
            NativeQuestReturn questReturn, Action<string> browse) : base(presentation)
        { this.quests = quests; this.questReturn = questReturn; this.browse = browse; }

        static NPCsListGUI Characters
        { get { return GUIElements.me == null ? null : GUIElements.me.npcs_list; } }
        static GameGUI Menu
        { get { return GUIElements.me == null ? null : GUIElements.me.game_gui; } }
        static bool CharacterListOpen
        {
            get
            {
                var list = Characters;
                return list != null && list.is_shown && list.gameObject.activeInHierarchy &&
                    (list.is_shown_and_top || (Menu != null && Menu.is_shown_and_top));
            }
        }
        public bool HasNativeWindow
        { get { return CharacterListOpen || (originMenu != null && originMenu.is_shown); } }
        public bool ContainsPointer(Vector2 point)
        { return CharacterListOpen && visibleLinks.Any(row => row.Link.Contains(point)); }

        static string CharacterId(string id)
        {
            return id == "talking_skull" ? DialogueKnowledge.GerryFollowUp.Npc : id;
        }
        static string NativeId(string id)
        {
            var game = MainGame.me;
            var known = game == null || game.save == null ? null : game.save.known_npcs;
            var balance = GameBalance.me;
            if (!MainGame.game_started || MainGame.game_starting || known == null || known.npcs == null ||
                balance == null || id == null || id == "player" || id.StartsWith("worker_zombie", StringComparison.Ordinal))
                return null;
            foreach (var entry in known.npcs)
            {
                if (entry == null || CharacterId(entry.npc_id) != id) continue;
                var definition = balance.GetDataOrNull<ObjectDefinition>(entry.npc_id);
                if (definition != null && definition.IsRelationVisible()) return entry.npc_id;
            }
            return null;
        }
        public bool CanOpen(string id)
        { return RowOwner != null && Characters != null && Menu != null && NativeId(id) != null; }

        public void Open(string id, bool fromList)
        {
            // Opening a second GameGUI or interrupting dialogue could strand the
            // player in the native menu stack. Keep the current card untouched.
            if (!BaseGUI.all_guis_closed || !CanOpen(id)) return;
            focusNpc = NativeId(id);
            highlightedNpc = focusNpc;
            focusAt = Time.frameCount + 1;
            originMenu = Menu;
            originMenu.OpenAtTab(GameGUI.TabType.NPCs);
            questReturn.Open(originMenu, fromList ? "quests.returnToCharacterList" : "quests.returnToCard");
        }

        public void Render(IGameSnapshotView snapshot)
        {
            bool repaint = Event.current.type == EventType.Repaint;
            if (originMenu != null && !originMenu.is_shown)
            {
                originMenu = null;
                focusNpc = highlightedNpc = null;
            }
            if (!CharacterListOpen || snapshot == null || RowOwner == null)
            {
                boundList = null;
                boundSave = null;
                boundSnapshot = null;
                rows.Clear();
                visibleLinks.Clear();
                return;
            }
            var list = Characters;
            var menu = Menu;
            var scroll = list.scroll;
            if (menu == null || scroll == null || scroll.panel == null) return;
            if (repaint)
            {
                var uiCamera = UICamera.FindCameraForLayer(list.gameObject.layer);
                if (uiCamera == null) return;
                UpdateRows(list, snapshot);
                if (focusNpc != null && Time.frameCount >= focusAt)
                {
                    Focus(scroll);
                    focusNpc = null;
                }
                PrepareControls(uiCamera.cachedCamera, scroll.panel);
            }

            var style = Presentation.Theme.Journal;
            foreach (var row in visibleLinks)
            {
                string id = row.CharacterId;
                var text = new GUIContent(T(row.Compact ? "quests.characterTasksShort" : "quests.characterTasks"), T("quests.characterTasksHint", NPCName(id)));
                if (GUI.Button(row.Link, text, style.NativeLink))
                    DeferUiChange(() =>
                    {
                        if (!CharacterListOpen || Menu != menu) return;
                        menu.Hide(true);
                        originMenu = null;
                        focusNpc = highlightedNpc = null;
                        browse(id);
                    });
            }
        }

        void UpdateRows(NPCsListGUI list, IGameSnapshotView snapshot)
        {
            var save = MainGame.me == null ? null : MainGame.me.save;
            if (boundList != list || boundSave != save || rows.Any(row => row.Item == null || !row.Item.gameObject.activeInHierarchy))
            {
                rows.Clear();
                boundList = list;
                boundSave = save;
                listLabels = list.GetComponentsInChildren<UILabel>(true);
                foreach (var item in list.GetComponentsInChildren<NPCItemGUI>())
                {
                    var known = RowOwner.GetValue(item) as KnownNPC;
                    if (known != null && known.npc_id != "player" && item.npc_name != null)
                        rows.Add(new CharacterRow(item, known.npc_id));
                }
            }
            if (boundSnapshot == snapshot) return;
            boundSnapshot = snapshot;
            available = new HashSet<string>(quests.JournalTasks(snapshot).Select(QuestGuideService.Character));
        }

        void Focus(UIScrollView scroll)
        {
            var row = rows.FirstOrDefault(candidate => candidate.NativeId == focusNpc);
            if (row == null) return;
            scroll.DisableSpring();
            scroll.InvalidateBounds();
            var panel = scroll.panel.cachedTransform;
            var label = panel.InverseTransformPoint(row.Item.npc_name.worldCenter);
            float y = scroll.panel.finalClipRegion.y + scroll.panel.finalClipRegion.w * .25f - label.y;
            var parent = scroll.transform.parent;
            var delta = panel.TransformVector(0, y, 0);
            scroll.MoveRelative(parent == null ? delta : parent.InverseTransformVector(delta));
            scroll.RestrictWithinBounds(true);
        }

        void PrepareControls(Camera camera, UIPanel panel)
        {
            visibleLinks.Clear();
            if (camera == null) return;
            var clip = ScreenRect(camera, panel.worldCorners);
            var style = Presentation.Theme.Journal.NativeLink;
            float width = Mathf.Ceil(style.CalcSize(new GUIContent(T("quests.characterTasks"))).x);
            float compactWidth = Mathf.Ceil(Mathf.Max(Px(28), style.CalcSize(new GUIContent(T("quests.characterTasksShort"))).x));
            // Native text is centered and its height depends on the quest list, so a long
            // description can push the name up under a fixed corner button.
            occupied.Clear();
            // The player's own row is not linked, but its quest text can spill into the next row.
            foreach (var label in listLabels)
                if (label != null && label.enabled && label.gameObject.activeInHierarchy && !string.IsNullOrEmpty(label.text))
                    occupied.Add(PrintedRect(camera, label));
            foreach (var row in rows)
            {
                if (!available.Contains(row.CharacterId)) continue;
                var bounds = ScreenRect(camera, row.Item.transform, row.Bounds);
                if (bounds.yMin < clip.yMin || bounds.yMax > clip.yMax) continue;
                if (row.NativeId == highlightedNpc) DrawAccent(bounds);
                // Leave room for native quest text which can spill over from the preceding row.
                float inset = Mathf.Max(Px(5), bounds.height * .08f);
                float height = Mathf.Min(Px(24), bounds.height * .12f);
                // Full label in the top or bottom corner, then the short label; the last
                // resort keeps the old corner so the link never disappears.
                row.Link = new Rect();
                for (int attempt = 0; attempt < 4 && row.Link.width == 0; attempt++)
                {
                    bool compact = attempt >= 2;
                    float w = compact ? compactWidth : width;
                    var candidate = new Rect(bounds.xMax - w - Px(5), attempt % 2 == 0 ? bounds.yMin + inset : bounds.yMax - inset - height, w, height);
                    if (Free(candidate) || attempt == 3)
                    {
                        row.Compact = compact;
                        row.Link = attempt == 3 && !Free(candidate) ? new Rect(candidate.x, bounds.yMin + inset, w, height) : candidate;
                    }
                }
                visibleLinks.Add(row);
            }
        }
        readonly List<Rect> occupied = new List<Rect>();
        bool Free(Rect link)
        {
            var padded = new Rect(link.x - Px(4), link.y - Px(2), link.width + Px(8), link.height + Px(4));
            return !occupied.Any(text => text.Overlaps(padded));
        }
        // UILabel corners cover the whole widget; the printed text is usually narrower and centered.
        static Rect PrintedRect(Camera camera, UILabel label)
        {
            var widget = ScreenRect(camera, label.worldCorners);
            var size = label.localSize;
            var printed = label.printedSize;
            if (size.x <= 0 || size.y <= 0) return widget;
            float w = widget.width * Mathf.Clamp01(printed.x / size.x), h = widget.height * Mathf.Clamp01(printed.y / size.y);
            var pivot = label.pivot;
            bool left = pivot == UIWidget.Pivot.TopLeft || pivot == UIWidget.Pivot.Left || pivot == UIWidget.Pivot.BottomLeft;
            bool right = pivot == UIWidget.Pivot.TopRight || pivot == UIWidget.Pivot.Right || pivot == UIWidget.Pivot.BottomRight;
            bool top = pivot == UIWidget.Pivot.TopLeft || pivot == UIWidget.Pivot.Top || pivot == UIWidget.Pivot.TopRight;
            bool bottom = pivot == UIWidget.Pivot.BottomLeft || pivot == UIWidget.Pivot.Bottom || pivot == UIWidget.Pivot.BottomRight;
            float x = left ? widget.xMin : right ? widget.xMax - w : widget.center.x - w / 2;
            float y = top ? widget.yMin : bottom ? widget.yMax - h : widget.center.y - h / 2;
            return new Rect(x, y, w, h);
        }

        void DrawAccent(Rect rect)
        {
            float edge = Mathf.Max(2, Px(2));
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, edge, rect.height), Presentation.Theme.Journal.NativeFocus);
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, rect.width, edge), Presentation.Theme.Journal.NativeFocus);
            GUI.DrawTexture(new Rect(rect.xMax - edge, rect.yMin, edge, rect.height), Presentation.Theme.Journal.NativeFocus);
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - edge, rect.width, edge), Presentation.Theme.Journal.NativeFocus);
        }

        static Rect ScreenRect(Camera camera, Transform transform, Bounds bounds)
        {
            var min = camera.WorldToScreenPoint(transform.TransformPoint(bounds.min));
            var max = camera.WorldToScreenPoint(transform.TransformPoint(bounds.max));
            return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Screen.height - Mathf.Max(min.y, max.y),
                Mathf.Max(min.x, max.x), Screen.height - Mathf.Min(min.y, max.y));
        }
        static Rect ScreenRect(Camera camera, Vector3[] worldCorners)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var corner in worldCorners)
            {
                var position = camera.WorldToScreenPoint(corner);
                float y = Screen.height - position.y;
                minX = Mathf.Min(minX, position.x);
                minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, position.x);
                maxY = Mathf.Max(maxY, y);
            }
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }
    }
}
