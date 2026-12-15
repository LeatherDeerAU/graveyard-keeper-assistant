using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// The surface and the interiors below share scene_graveyard in the QA save.
public static class WorldLocation
{
    static readonly Dictionary<string, Vector2> points = new Dictionary<string, Vector2>
    {
        { "yard", new Vector2(4880, -320) },
        { "home", new Vector2(2498, -6294) },
        { "home-chest", new Vector2(2416, -6336) },
        { "garden", new Vector2(5968, -1472) },
        { "morgue", new Vector2(9744, -11206) },
        { "tavern", new Vector2(4976, -8002) },
        { "pottery-road", new Vector2(13660, -2816) },
        { "pottery", new Vector2(9840, -14616) },
        { "witch-hill", new Vector2(8108, 1854) },
        { "lighthouse", new Vector2(25596, -1982) }
    };

    static BaseGUI opened;
    static Action restoreMarker;

    // A stage can start without a named location. Reuse its real position for every pass.
    public static IEnumerator Move(string location, Vector2? origin = null)
    {
        if (opened != null)
        {
            if (opened.is_shown) opened.OnClosePressed();
            if (restoreMarker != null) restoreMarker();
            restoreMarker = null;
            opened = null;
            yield return null;
            Time.timeScale = 0;
        }
        Vector2 point;
        if (origin.HasValue)
        {
            point = origin.Value;
            location = "stage origin";
        }
        else
        {
            if (string.IsNullOrEmpty(location)) yield break;
            if (!points.TryGetValue(location, out point)) throw new ArgumentException("Unknown QA location: " + location);
        }
        var game = MainGame.me;
        if (game.player.gameObject.scene.name != "scene_graveyard" || MainGame.paused ||
            GUIElements.me.IsAnyMassiveWindowOpened() || game.player.dont_update)
            throw new InvalidOperationException("Cannot teleport while outside the main scene or busy: " + location);
        if (Vector2.Distance(game.player.pos, point) < 4f) yield break;
        float start = Time.realtimeSinceStartup;
        bool arrived = false;
        try
        {
            Time.timeScale = 2;
            game.player_char.TeleportWithFade(point / 96f, null, delegate { arrived = true; });
            while (!arrived || game.player.dont_update)
            {
                if (Time.realtimeSinceStartup - start > 10) throw new TimeoutException("Teleport: " + location);
                yield return null;
            }
            // Let the zone triggers, camera and the first visible frame settle.
            game.player_component.UpdateZone();
            yield return new WaitForFixedUpdate();
            yield return new WaitForEndOfFrame();
            if (Vector2.Distance(game.player.pos, point) > 96f ||
                Vector2.Distance(game.player.pos, game.world_cam.transform.position) > 96f)
                throw new InvalidOperationException("Unexpected arrival at " + location + ": " + game.player.pos);
            Debug.Log("QA arrival " + location + " player=" + game.player.pos + " camera=" +
                game.world_cam.transform.position + " zone=" + game.player.GetMyWorldZoneId() + " cur_zone=" + game.player.cur_zone);
        }
        finally { Time.timeScale = 0; }
    }

    static FieldInfo RequireField(object instance, string name)
    {
        var field = AccessTools.Field(instance.GetType(), name);
        if (field == null) throw new MissingFieldException(instance.GetType().FullName, name);
        return field;
    }

    static object Read(object instance, string name)
    {
        return RequireField(instance, name).GetValue(instance);
    }

    static void Mark(object runtime, WorldGameObject chest, string item)
    {
        var session = Read(runtime, "session");
        var property = AccessTools.Property(session.GetType(), "Document");
        if (property == null) throw new MissingMemberException(session.GetType().FullName, "Document");
        var document = property.GetValue(session, null);
        var field = RequireField(document, "markedContainer");
        var previous = field.GetValue(document);
        var marker = Activator.CreateInstance(field.FieldType);
        RequireField(marker, "id").SetValue(marker, chest.unique_id.ToString(CultureInfo.InvariantCulture));
        RequireField(marker, "objId").SetValue(marker, chest.obj_id);
        RequireField(marker, "item").SetValue(marker, item);
        field.SetValue(document, marker);
        restoreMarker = delegate { field.SetValue(document, previous); };
    }

    public static IEnumerator Open(object entry, string screen, string item, string npc)
    {
        var runtime = Read(entry, "runtime");
        var gui = GUIElements.me;
        if (screen == "native-map")
        {
            var navigation = Read(Read(runtime, "overlay"), "npcOverlay");
            var method = AccessTools.Method(navigation.GetType(), "OpenMap", new[] { typeof(string) });
            if (method == null) throw new MissingMethodException(navigation.GetType().FullName, "OpenMap");
            method.Invoke(navigation, new object[] { npc ?? "npc_potter" });
            opened = gui.game_gui;
        }
        else if (screen == "native-chest")
        {
            item = item ?? "peat";
            var player = MainGame.me.player;
            var target = WorldMap.objs.Where(o => o != null && !o.is_removed && o.obj_def != null &&
                o.obj_def.open_in_multiinventory && o.data != null && o.data.inventory != null &&
                Vector2.Distance(o.pos, player.pos) <= 120f &&
                o.data.inventory.Any(i => i != null && i.id == item && i.value > 0))
                .OrderBy(o => Vector2.Distance(o.pos, player.pos)).FirstOrDefault();
            if (target == null) throw new InvalidOperationException("No nearby chest containing " + item);
            Mark(runtime, target, item);
            gui.chest.Open(target);
            opened = gui.chest;
        }
        else throw new ArgumentException("Unknown native screen: " + screen);

        float start = Time.realtimeSinceStartup;
        while (!opened.is_shown || (screen == "native-map" ? !gui.map.is_shown :
            GameObject.Find("KeeperAssistant_WantedItemFrame") == null || GameObject.Find("KeeperAssistant_StorageTitle") == null))
        {
            if (Time.realtimeSinceStartup - start > 5) throw new TimeoutException("Native UI did not settle: " + screen);
            yield return null;
        }
        yield return new WaitForEndOfFrame();
    }
}
