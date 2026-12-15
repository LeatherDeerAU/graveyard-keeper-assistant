using System.Collections.Generic;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    sealed class NpcNavigationOverlay : OverlayPanel
    {
        readonly NpcNavigation navigation;
        readonly NpcNavigation mapPreview = new NpcNavigation();
        readonly List<SpriteRenderer> playerSprites = new List<SpriteRenderer>();
        MapGUI boundMap;
        UIScrollView scroll;
        Transform contents;
        bool mapWasOpen, centerOnTarget;
        GameGUI questMapMenu;
        string questLandmark, questPlace;
        readonly NativeQuestReturn questReturn;

        // Matched landmarks from the main world scene and Map/scroll/contents.
        // The illustrated map distorts distance, so use nearby landmarks for an approximate pin.
        static readonly Vector4[] Landmarks = {
            new Vector4(-4128, -1728, -452, -81), new Vector4(-3936, 6048, -412, 316),
            new Vector4(1440, -1440, -152, -98), new Vector4(3454, -1620, -60, -74),
            new Vector4(5472, -1440, 38, -62), new Vector4(7104, -480, 110, -11),
            new Vector4(8256, 1536, 183, 60), new Vector4(11808, -1536, 400, -78),
            new Vector4(15072, -1920, 683, 29), new Vector4(19140, 5224, 848, 270),
            new Vector4(20544, 3072, 792, 179), new Vector4(21888, 1824, 913, 37),
            new Vector4(22560, 3552, 896, 176), new Vector4(25728, -1824, 1058, -126)
        };

        public NpcNavigationOverlay(OverlayPresentation presentation, NpcNavigation navigation, NativeQuestReturn questReturn) : base(presentation)
        {
            this.navigation = navigation;
            this.questReturn = questReturn;
        }

        static MapGUI Map
        {
            get { return GUIElements.me == null ? null : GUIElements.me.map; }
        }
        public bool MapOpen
        {
            get
            {
                var map = Map;
                if (map == null || !map.is_shown || !map.gameObject.activeInHierarchy) return false;
                var menu = GUIElements.me.game_gui;
                return map.is_shown_and_top || (menu != null && menu.is_shown_and_top);
            }
        }
        public bool CanOpenMap { get { return Map != null && GUIElements.me.game_gui != null && navigation.CurrentGame != null; } }

        public void CloseOrphanedMap()
        {
            // An older runtime could open the map directly. Its Back handler closes
            // GameGUI, so that standalone window survives a hot reload and ignores Back.
            var map = Map;
            if (map != null && map.is_shown_and_top && GUIElements.me.game_gui != null
                && !GUIElements.me.game_gui.is_shown)
                map.Hide(false);
        }

        public void OpenMap(string npcId)
        {
            if (string.IsNullOrEmpty(npcId) || !CanOpenMap) return;
            questMapMenu = null;
            questLandmark = questPlace = null;
            GUIElements.me.game_gui.OpenAtTab(GameGUI.TabType.Map);
            mapPreview.Preview(npcId);
            centerOnTarget = true;
        }

        public void OpenQuestMap(string npcId, string landmark, string place)
        {
            if (!CanOpenMap || !BaseGUI.all_guis_closed || string.IsNullOrEmpty(npcId)) return;
            OpenMap(npcId);
            questMapMenu = GUIElements.me.game_gui;
            questReturn.Open(questMapMenu, "quests.returnToCard");
            questLandmark = landmark;
            questPlace = place;
        }
        public bool HasQuestMenu { get { return questMapMenu != null && questMapMenu.is_shown; } }

        public void Render()
        {
            if (HasQuestMenu && !MapOpen) { mapWasOpen = false; return; }
            if (MapOpen)
            {
                if (Event.current.type != EventType.Repaint) return;
                if (!mapWasOpen)
                {
                    mapWasOpen = true;
                    centerOnTarget = true;
                }
                mapPreview.Refresh();
                if (mapPreview.TargetId != null) DrawMap(mapPreview);
                else if (navigation.Marked) DrawMap(navigation);
                return;
            }
            if (Event.current.type != EventType.Repaint) return;
            questMapMenu = null;
            questLandmark = questPlace = null;
            mapWasOpen = false;
            centerOnTarget = false;
            if (mapPreview.TargetId != null) mapPreview.Select(null);
            var npc = navigation.PresentTarget;
            var game = navigation.CurrentGame;
            if (!navigation.Marked || npc == null || game == null || MainGame.paused || !BaseGUI.all_guis_closed || game.world_cam == null
                || npc.gameObject.scene != game.player.gameObject.scene) return;

            var playerPosition = game.player.pos3;
            var waypoint = NpcLocations.Route(game.player, npc);
            var destination = waypoint.HasValue
                ? new Vector3(waypoint.Value.Position.x, waypoint.Value.Position.y, playerPosition.z) : npc.pos3;
            var player = game.world_cam.WorldToScreenPoint(playerPosition);
            var target = game.world_cam.WorldToScreenPoint(destination);
            if (player.z <= 0 || target.z <= 0) return;
            if (waypoint.HasValue && waypoint.Value.Reached(game.player.pos))
            {
                var door = waypoint.Value;
                var point = new Vector2(target.x, Screen.height - target.y);
                DrawPointer(point - new Vector2(0, Px(10)), 0);
                string caption = door.NoticeKey == null && door.PlaceKey != null
                    ? T(door.CaptionKey, T(door.PlaceKey)) : T(door.NoticeKey ?? door.CaptionKey);
                DrawDoorCaption(game, door, point, player, caption);
                return;
            }
            var direction = new Vector2(target.x - player.x, player.y - target.y);
            float near = waypoint.HasValue ? 1f : Px(26);
            if (direction.sqrMagnitude < near * near) return;
            direction.Normalize();
            var origin = new Vector2(player.x, Screen.height - player.y);
            var tip = origin + direction * Px(46);
            tip.x = Mathf.Clamp(tip.x, Px(18), Screen.width - Px(18));
            tip.y = Mathf.Clamp(tip.y, Px(18), Screen.height - Px(18));
            DrawPointer(tip, Mathf.Atan2(-direction.x, direction.y) * Mathf.Rad2Deg);
        }

        void DrawMap(NpcNavigation subject)
        {
            var map = Map;
            if (map == null) return;
            if (boundMap != map || contents == null || scroll == null)
            {
                boundMap = map;
                contents = map.transform.Find("scroll/contents");
                scroll = contents == null ? null : contents.parent.GetComponent<UIScrollView>();
            }
            var game = navigation.CurrentGame;
            if (contents == null || scroll == null || scroll.panel == null || game == null || game.gui_cam == null) return;
            var panel = scroll.panel;
            var clip = panel.finalClipRegion;
            if (clip.z <= 0 || clip.w <= 0) return;
            var npc = subject.PresentTarget;
            bool useQuestPlace = HasQuestMenu && questLandmark != null;
            if (useQuestPlace && contents.Find(questLandmark) == null)
            {
                DrawMapStatus(game.gui_cam, panel, T("quests.unknownMeetingPlace", questPlace));
                return;
            }
            if (npc == null && !useQuestPlace)
            {
                DrawMapStatus(game.gui_cam, panel, Status(subject));
                return;
            }
            var place = useQuestPlace ? new NpcLocations.Place(questPlace, Vector2.zero, questLandmark) : NpcLocations.Read(npc);
            bool landmark;
            var location = MapPosition(place, out landmark);
            if (!location.HasValue)
            {
                DrawMapStatus(game.gui_cam, panel, T("npc.offMap", NPCName(subject.TargetId)));
                return;
            }
            Vector3 point = contents.TransformPoint(location.Value);
            if (centerOnTarget)
            {
                var center = panel.transform.TransformPoint(new Vector3(clip.x, clip.y));
                var offset = center - point;
                offset.z = 0;
                scroll.currentMomentum = Vector3.zero;
                scroll.MoveAbsolute(offset);
                scroll.RestrictWithinBounds(true);
                point = contents.TransformPoint(location.Value);
                centerOnTarget = false;
            }
            if (!scroll.panel.IsVisible(point)) return;
            var screen = game.gui_cam.WorldToScreenPoint(point);
            var tip = new Vector2(screen.x, Screen.height - screen.y);
            DrawPointer(tip - new Vector2(0, Px(9)), 0);
            string name = NPCName(subject.TargetId);
            string notice = useQuestPlace ? null : NpcLocations.EntranceNotice(game.player, npc);
            string caption;
            if (useQuestPlace) caption = T("quests.meetingOnMap", place.Name);
            else if (notice != null) caption = T("npc.atPlace", name, T(notice));
            else if (place.Name == null) caption = T("npc.approximate", name);
            else if (place.IllustratedEntrance.HasValue) caption = T("npc.atEntrance", name, place.Name);
            else caption = T(landmark ? "npc.atPlace" : "npc.approximatePlace", name, place.Name);
            DrawPlaque(tip - new Vector2(0, Px(32)), caption);
        }

        void DrawMapStatus(Camera camera, UIPanel panel, string message)
        {
            var style = Presentation.Theme.StorageMarker;
            var label = new GUIContent(message);
            Rect plaque, text;
            if (!MapStatusLayout.TryPlace(camera, panel.worldCorners, label, style.MapStatus, Px(10), Px(26), out plaque, out text)) return;
            GUI.Box(plaque, GUIContent.none, style.Plaque);
            GUI.Label(text, label, style.MapStatus);
        }

        Vector2? MapPosition(NpcLocations.Place place, out bool mappedLandmark)
        {
            mappedLandmark = true;
            if (place.IllustratedEntrance.HasValue) return place.IllustratedEntrance;
            if (place.MapAnchor != null)
            {
                var anchor = contents.Find(place.MapAnchor);
                if (anchor != null) return contents.InverseTransformPoint(anchor.position);
            }
            mappedLandmark = false;
            var pos = place.SurfacePosition;
            if (pos.x < -8000 || pos.x > 30000 || pos.y < -4500 || pos.y > 8500) return null;
            Vector2 total = Vector2.zero;
            float weights = 0;
            foreach (var landmark in Landmarks)
            {
                var delta = pos - new Vector2(landmark.x, landmark.y);
                float weight = 1f / Mathf.Max(1f, delta.sqrMagnitude);
                weight *= weight;
                total += (new Vector2(landmark.z, landmark.w) + delta * .05f) * weight;
                weights += weight;
            }
            return total / weights;
        }

        string Status(NpcNavigation subject)
        {
            string name = NPCName(subject.TargetId);
            int? away = subject.AwayUntilDay;
            if (away.HasValue)
                return T("npc.scheduled", name, CalendarKnowledge.Day(away.Value, ItemLabels.Language));
            var npc = subject.PresentTarget;
            if (npc == null) return T("npc.missing", name);
            string place = ObservedPlace(subject, npc);
            if (place != null) name = T("npc.atPlace", name, place);
            return subject.Marked ? T("npc.tracking", name) : name;
        }
        string ObservedPlace(NpcNavigation subject, WorldGameObject npc)
        {
            string notice = NpcLocations.EntranceNotice(subject.CurrentGame.player, npc);
            return notice == null ? NpcLocations.Read(npc).Name : T(notice);
        }

        void DrawPointer(Vector2 center, float angle)
        {
            var previous = GUI.matrix;
            try
            {
                GUIUtility.RotateAroundPivot(angle, center);
                GUI.DrawTexture(new Rect(center.x - Px(11), center.y - Px(10), Px(22), Px(20)),
                    Presentation.Theme.StorageMarker.Pointer);
            }
            finally { GUI.matrix = previous; }
        }

        void DrawPlaque(Vector2 center, string message)
        {
            var label = new GUIContent(message);
            float width = PlaqueWidth(label);
            var rect = new Rect(Mathf.Clamp(center.x - width / 2, Px(4), Screen.width - width - Px(4)),
                Mathf.Max(Px(4), center.y - Px(13)), width, Px(26));
            PaintPlaque(rect, label);
        }

        float PlaqueWidth(GUIContent label)
        { return Mathf.Min(Screen.width - Px(8), Presentation.Theme.StorageMarker.Name.CalcSize(label).x + Px(20)); }

        void DrawDoorCaption(MainGame game, NpcLocations.Doorway door, Vector2 point, Vector3 player, string caption)
        {
            var interaction = game.player.components.interaction;
            var nearest = interaction == null ? null : interaction.nearest;
            var hint = nearest != null && (nearest.pos - door.Position).sqrMagnitude <= 96f * 96f &&
                (nearest.obj_id == "teleport_inside" || nearest.obj_id == "teleport_outside" || door.CaptionKey == "npc.stairs")
                ? InteractionHintBounds.Read(nearest) : new Rect();
            var label = new GUIContent(caption);
            var body = PlayerBounds(game, player);
            // Keep a margin above the approach point even before E appears.
            point.y -= Px(22);
            var rect = InteractionHintBounds.DoorCaption(point, new Vector2(PlaqueWidth(label), Px(26)),
                hint, body, Px(6), Px(4), preserveSpeechSpace: door.NoticeKey == NpcLocations.PotteryClosedNotice
                    || door.NoticeKey == NpcLocations.FarmhouseClosedNotice);
            if (rect.width > 0) PaintPlaque(rect, label);
        }

        Rect PlayerBounds(MainGame game, Vector3 projected)
        {
            float y = Screen.height - projected.y;
            var body = Rect.MinMaxRect(projected.x - Px(12), y - Px(44), projected.x + Px(12), y);
            game.player.GetComponentsInChildren(false, playerSprites);
            try
            {
                foreach (var sprite in playerSprites)
                {
                    if (!WorldSpriteOutline.Usable(sprite)) continue;
                    var bounds = sprite.bounds;
                    var a = game.world_cam.WorldToScreenPoint(bounds.min);
                    var b = game.world_cam.WorldToScreenPoint(bounds.max);
                    if (a.z <= 0 || b.z <= 0) continue;
                    body = Rect.MinMaxRect(Mathf.Min(body.xMin, Mathf.Min(a.x, b.x)),
                        Mathf.Min(body.yMin, Screen.height - Mathf.Max(a.y, b.y)),
                        Mathf.Max(body.xMax, Mathf.Max(a.x, b.x)), Mathf.Max(body.yMax, Screen.height - Mathf.Min(a.y, b.y)));
                }
                return body;
            }
            finally { playerSprites.Clear(); }
        }

        void PaintPlaque(Rect rect, GUIContent label)
        {
            var style = Presentation.Theme.StorageMarker;
            GUI.Box(rect, GUIContent.none, style.Plaque);
            GUI.Label(rect, label, style.Name);
        }
    }
}
