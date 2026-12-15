using System;
using System.Collections.Generic;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Localization;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // Observed positions in scene_graveyard, where interiors and surface share one scene.
    internal static class NpcLocations
    {
        const string MainScene = "scene_graveyard";
        const float DoorArrivalRadius = 120f;
        internal const string PotteryClosedNotice = "npc.potteryClosed";
        internal const string FarmhouseClosedNotice = "npc.farmhouseClosed";

        sealed class Interior
        {
            public readonly string PlaceKey, MapAnchor;
            public readonly Rect Area;
            public readonly Vector2 Exit, Entrance;
            public readonly Vector2? IllustratedEntrance;
            public Interior(string placeKey, Rect area, Vector2 exit, Vector2 entrance,
                string mapAnchor = null, Vector2? illustratedEntrance = null)
            {
                PlaceKey = placeKey; Area = area; Exit = exit; Entrance = entrance;
                MapAnchor = mapAnchor; IllustratedEntrance = illustratedEntrance;
            }
        }

        static readonly Interior Home = new Interior("npc.place.home",
            Rect.MinMaxRect(2100, -6800, 3690, -5800), new Vector2(2832, -6600), new Vector2(4472, -136),
            "map container/home_group");
        static readonly Interior Tavern = new Interior("sales.place.tavern",
            Rect.MinMaxRect(3980, -8510, 5650, -7370), new Vector2(5040, -8436), new Vector2(15840, -1544),
            illustratedEntrance: new Vector2(560, -89));
        static readonly Interior TavernUpstairs = new Interior(Tavern.PlaceKey,
            Rect.MinMaxRect(3980, -10100, 5340, -9140), new Vector2(4800, -9180), Tavern.Entrance,
            illustratedEntrance: Tavern.IllustratedEntrance);
        static readonly Interior Pottery = new Interior("npc.place.pottery",
            Rect.MinMaxRect(9408, -14976, 10560, -14112), new Vector2(9840, -14745), new Vector2(14050, -2794),
            illustratedEntrance: new Vector2(552, -2));
        static readonly Interior Farmhouse = new Interior("npc.place.farmhouse",
            Rect.MinMaxRect(12240, -15408, 13440, -14304), new Vector2(12912, -15312), new Vector2(12420, -3684));
        static readonly Interior[] Interiors = { Home, Tavern, TavernUpstairs, Pottery, Farmhouse };

        // These interiors have no shared world inventory. Only annotate the physical location.
        internal static string StoragePlaceKey(string scene, string obj, string tag, Vector2 position)
        {
            if (scene != MainScene) return null;
            if (obj == "chest")
            {
                if (tag == "adams_house_chest" && Pottery.Area.Contains(position)) return Pottery.PlaceKey;
                if (tag == "farmers_house_chest" && Farmhouse.Area.Contains(position)) return Farmhouse.PlaceKey;
            }
            // The untagged shelf beside tp_smithy_b is also used in other rooms.
            if (obj == "obj_church_bookcase" && Near(position, new Vector2(7380, -12768), 8f))
                return "zone.smithy";
            return null;
        }

        internal struct Place
        {
            public readonly string Name, MapAnchor;
            public readonly Vector2 SurfacePosition;
            public readonly Vector2? IllustratedEntrance;
            public Place(string name, Vector2 surfacePosition, string mapAnchor = null, Vector2? illustratedEntrance = null)
            {
                Name = name; SurfacePosition = surfacePosition; MapAnchor = mapAnchor;
                IllustratedEntrance = illustratedEntrance;
            }
        }

        internal struct Doorway
        {
            public readonly Vector2 Position;
            public readonly string CaptionKey, PlaceKey, NoticeKey;
            public Doorway(Vector2 position, string captionKey, string placeKey = null, string noticeKey = null)
            {
                Position = position; CaptionKey = captionKey; PlaceKey = placeKey; NoticeKey = noticeKey;
            }
            public bool Reached(Vector2 player) { return (Position - player).sqrMagnitude <= DoorArrivalRadius * DoorArrivalRadius; }
        }

        internal static string CanonicalId(string id) { return id == "npc_ms_charm" ? "npc_actress" : id; }

        internal static bool IsCharacterId(string id)
        {
            return !string.IsNullOrEmpty(id) && id != "body_spawn" && id != "body_spawn_o"
                && !id.StartsWith("vendor_refugee_", StringComparison.Ordinal);
        }

        internal static bool IsPresent(WorldGameObject npc)
        {
            // A culled sprite can still be present. Stored NPCs often have no parent GD point in the live scene.
            if (npc == null || npc.is_removed || npc.is_dead || !npc.gameObject.scene.isLoaded || npc.IsDisabled()) return false;
            // Koukol's original scene object has no GD point before he first appears.
            if (npc.obj_id == "npc_hunchback" && npc.gameObject.scene.name == MainScene
                && Near(npc.pos, new Vector2(12864, -6336), 1f)) return false;
            string point = npc.cur_gd_point;
            return string.IsNullOrEmpty(point) || (point != "default_destroy_point" && !point.StartsWith("gd_stock_", StringComparison.Ordinal));
        }

        // Call only for a present NPC. The travel flag can remain set on a stored visitor.
        internal static bool IsVisitorInTransit(string id, WorldGameObject npc)
        {
            if (npc == null || !CalendarKnowledge.VisitorDay(id).HasValue) return false;
            // A live visitor between GD points has an empty string. Null means no point data.
            return npc.cur_gd_point == "" || npc.GetParam("on_the_way_now", 0f) >= 1f;
        }

        internal static WorldGameObject Find(IEnumerable<WorldGameObject> objects, string id, out WorldGameObject known)
        {
            known = null;
            if (objects == null || !IsCharacterId(id)) return null;
            string canonical = CanonicalId(id);
            foreach (var npc in objects)
            {
                if (npc == null || npc.is_player || npc.is_removed || npc.is_dead) continue;
                if (CanonicalId(npc.obj_id) != canonical && npc.custom_tag != canonical) continue;
                if (known == null) known = npc;
                if (IsPresent(npc)) return npc;
            }
            return null;
        }

        internal static Place Read(WorldGameObject npc)
        {
            var position = npc.pos;
            if (npc.gameObject.scene.name == MainScene)
            {
                var inside = InteriorAt(position);
                if (inside != null)
                    return new Place(Text(inside.PlaceKey), inside.Entrance, inside.MapAnchor, inside.IllustratedEntrance);
                // npc_hunchback_finish is the night meeting point from the guard's directions.
                if (npc.obj_id == "npc_hunchback" && Near(position, new Vector2(18170, 3776), 128f))
                    return new Place(Text("npc.place.koukolMeeting"), position);
                if (npc.obj_id == "npc_dig" && Near(position, new Vector2(20904, -1864), 256))
                    return new Place(Text("npc.place.dig"), position);
                if (npc.obj_id == "npc_potter" && Near(position, Pottery.Entrance, 384))
                    return new Place(Text(Pottery.PlaceKey), position);
            }
            string zone = npc.GetMyWorldZoneId();
            if (zone != "refugees_camp" && npc.gameObject.scene.name == MainScene && IsCampMerchant(npc.obj_id)
                && CampContains(position))
                zone = "refugees_camp";
            string mapAnchor = null;
            switch (zone)
            {
                case "church": mapAnchor = "map container/church_group"; break;
                case "home": case "cellar": case "cellar_storage": mapAnchor = Home.MapAnchor; break;
                case "morgue": case "alchemy": case "souls": mapAnchor = "map container/morgue_group"; break;
                case "players_tavern": case "player_tavern_cellar": mapAnchor = "talking_skull_tavern"; break;
                case "refugees_camp": mapAnchor = "refugee_camp"; break;
            }
            return new Place(ZoneName(zone), position, mapAnchor);
        }

        static bool IsCampMerchant(string id)
        {
            return id == "npc_refugee_cook" || id == "npc_refugee_coffin_maker"
                || id == "npc_refugee_tanner" || id == "npc_refugee_moneylender";
        }

        static bool CampContains(Vector2 position)
        {
            // The camp and the surrounding forest polygons overlap to the south of the tent.
            // GetMyWorldZoneId can return the surrounding zone first.
            var camp = WorldZone.GetZoneByID("refugees_camp", false);
            if (camp == null) return false;
            // The authored camp boundary is a single axis-aligned box containing its other colliders.
            var bounds = camp.GetBounds();
            return Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y).Contains(position);
        }

        internal static Doorway? Route(WorldGameObject player, WorldGameObject npc)
        {
            if (player.gameObject.scene.name != MainScene) return null;
            var from = InteriorAt(player.pos);
            var to = InteriorAt(npc.pos);
            if (from == to) return null;
            if (from == TavernUpstairs) return new Doorway(from.Exit, "npc.stairs");
            if (from == Tavern && to == TavernUpstairs) return new Doorway(new Vector2(4704, -7440), "npc.stairs");
            if (from != null) return new Doorway(from.Exit, "npc.streetExit");
            if (to == Tavern || to == TavernUpstairs) return new Doorway(to.Entrance, "npc.tavernEntrance");
            return to == null ? (Doorway?)null : new Doorway(to.Entrance, "npc.buildingEntrance", to.PlaceKey, EntranceNotice(player, npc));
        }

        internal static string EntranceNotice(WorldGameObject player, WorldGameObject npc)
        {
            // Teleport gates 192 and 204 test the owner after the friendship check.
            var home = npc.obj_id == "npc_potter" ? Pottery : npc.obj_id == "npc_farmer" ? Farmhouse : null;
            if (home == null || npc.gameObject.scene.name != MainScene || player.gameObject.scene.name != MainScene
                || !home.Area.Contains(npc.pos) || home.Area.Contains(player.pos) || npc.GetParam("is_in_home", 0f) < 1f)
                return null;
            return home == Pottery ? PotteryClosedNotice : FarmhouseClosedNotice;
        }

        static Interior InteriorAt(Vector2 position)
        {
            foreach (var interior in Interiors)
                if (interior.Area.Contains(position)) return interior;
            return null;
        }
        static bool Near(Vector2 position, Vector2 landmark, float radius)
        {
            return (position - landmark).sqrMagnitude <= radius * radius;
        }
        internal static string Text(string key) { return ModText.Get(key, ItemLabels.Language); }
        static string ZoneName(string zone)
        {
            if (string.IsNullOrEmpty(zone)) return null;
            string key = "sales.place." + zone;
            string name = ModText.Contains(key) ? Text(key) : ItemLabels.ZoneName(zone);
            return name == zone ? null : name;
        }
    }
}
