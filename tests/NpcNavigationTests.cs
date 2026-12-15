using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Localization;
using UnityEngine;

public static class NpcNavigationTests
{
    public static int Main()
    {
        const string scene = "scene_graveyard";
        Check(NpcLocations.StoragePlaceKey(scene, "chest", "adams_house_chest", new Vector2(9608, -14424)) == "npc.place.pottery"
            && NpcLocations.StoragePlaceKey(scene, "chest", "farmers_house_chest", new Vector2(12734, -14424)) == "npc.place.farmhouse",
            "Village chests use their room and tag, independent of save IDs");
        var shelf = new Vector2(7380, -12768);
        Check(NpcLocations.StoragePlaceKey(scene, "obj_church_bookcase", null, shelf) == "zone.smithy"
            && NpcLocations.StoragePlaceKey(scene, "obj_church_bookcase", null, new Vector2(0, 0)) == null
            && NpcLocations.StoragePlaceKey("other", "obj_church_bookcase", null, shelf) == null
            && NpcLocations.StoragePlaceKey(scene, "chest", "farmers_house_chest", shelf) == null,
            "Only the fixed smithy shelf matches, unknown stores keep their fallback");
        MainGame.game_started = true;
        MainGame.me = new MainGame();
        var save = MainGame.me.save;
        save.day_of_week = 1;
        save.known_npcs.npcs.Add(new KnownNPC { npc_id = "npc_bishop" });
        save.known_npcs.npcs.Add(new KnownNPC { npc_id = "npc_ms_charm" });
        save.known_npcs.npcs.Add(new KnownNPC { npc_id = "player" });

        var bishop = new WorldGameObject { obj_id = "npc_bishop" };
        var actress = new WorldGameObject { obj_id = "npc_actress" };
        var tutorialSkull = new WorldGameObject { obj_id = "skull_in_cemetery", custom_tag = "talking_skull" };
        WorldGameObject knownSkull;
        Check(NpcLocations.Find(new[] { new WorldGameObject { obj_id = "crafting_skull_3" }, tutorialSkull }, "talking_skull", out knownSkull) == tutorialSkull,
            "The tutorial finder follows the tagged Gerry at the graveyard");
        WorldMap.objs.Add(new WorldGameObject { obj_id = "npc_bishop", disabled = true });
        WorldMap.objs.Add(bishop);
        WorldMap.objs.Add(actress);

        var nav = new NpcNavigation();
        nav.Refresh();
        Check(nav.KnownIds().SequenceEqual(new[] { "npc_bishop", "npc_actress" }), "Known characters and aliases");
        nav.Select("npc_bishop");
        Check(!nav.Marked, "Selecting an NPC does not place a marker");
        nav.Track(nav.TargetId);
        Check(nav.Marked, "Marking enables navigation");
        nav.ClearMark();
        Check(nav.IsSelected("npc_bishop") && !nav.Marked, "Clearing the marker keeps the selected NPC");
        nav.Track(nav.TargetId);
        nav.Refresh();
        Check(nav.PresentTarget == bishop, "Skip disabled duplicate and keep the live reference");
        var son = new WorldGameObject { obj_id = "npc_farmers son" };
        WorldMap.objs.Add(son);
        Time.realtimeSinceStartup = 1;
        var preview = new NpcNavigation();
        preview.Preview(son.obj_id);
        Check(preview.IsSelected(son.obj_id) && preview.PresentTarget == son && !preview.Marked &&
            nav.Marked && nav.PresentTarget == bishop, "Opening another character in a finder leaves the player's arrow alone");
        preview.Preview(son.obj_id);
        Check(nav.Marked && nav.IsSelected("npc_bishop"), "Refreshing a preview or reusing its map keeps the original marker");
        nav.Track(preview.TargetId);
        Check(nav.Marked && nav.IsSelected(son.obj_id) && !nav.IsSelected("npc_bishop"),
            "The explicit mark action changes the arrow to the character displayed in the finder");
        nav.Track("npc_bishop");
        nav.Refresh();
        Check(ModText.FindCharacter("Сын Фермера", "ru") == "Найти сына фермера" &&
            ModText.FindCharacter("Герри", "ru") == "Найти Герри" &&
            ModText.FindCharacter("Роза", "ru") == "Найти Розу" &&
            ModText.FindCharacter("Новый знакомый", "ru") == "Найти персонажа · Новый знакомый" &&
            ModText.FindCharacter("Farmer's Son", "en") == "Find Farmer's Son", "Finder labels name the current interlocutor in either language");
        Check(ModText.MissingCharacterStatus("ru", false, null) == "Сейчас местоположение неизвестно" &&
            ModText.MissingCharacterStatus("ru", true, null) == "Метка включена · ждём появления персонажа" &&
            ModText.MissingCharacterStatus("ru", true, "Гордыня") == "Метка включена · появится в день «Гордыня»" &&
            ModText.MissingCharacterStatus("en", false, "Pride") == "Visits on Pride",
            "An absent NPC reports the waiting marker only after marking, preserving known visit days");
        bishop.gameObject.activeInHierarchy = false;
        Check(nav.PresentTarget == bishop, "Camera culling must not hide the target");
        bishop.disabled = true;
        Check(nav.PresentTarget == null && nav.Marked && nav.TargetId == "npc_bishop", "Hide an absent character without clearing tracking");
        bishop.disabled = false;
        Check(nav.PresentTarget == bishop, "Resume when the character returns");
        bishop.cur_gd_point = "gd_stock_bishop";
        Check(nav.PresentTarget == null, "The storage waypoint is absent even on this NPC's visit day");
        bishop.cur_gd_point = null;
        save.day_of_week = 2;
        Check(nav.AwayUntilDay == 1 && nav.PresentTarget == null, "Hide the marker outside the visit day");
        nav.Select("npc_ms_charm");
        Check(nav.PresentTarget == null && !nav.Marked, "Switch clears the previous object and its arrow immediately");
        nav.Track("npc_actress");
        Check(nav.IsSelected("npc_ms_charm") && nav.Marked, "Tracking from sales uses the same target and aliases");
        nav.Refresh();
        Check(nav.PresentTarget == actress, "Switch resolves the new NPC");
        actress.gameObject.scene.isLoaded = false;
        Check(nav.PresentTarget == null, "No marker for an unloaded scene");
        actress.is_removed = true;
        var replacement = new WorldGameObject { obj_id = "npc_actress" };
        WorldMap.objs.Add(replacement);
        Time.realtimeSinceStartup = 2;
        nav.Refresh();
        Check(nav.PresentTarget == replacement, "Recover when the engine spawns a new instance");
        nav.Select(null);
        nav.Track(nav.TargetId);
        Check(nav.TargetId == null && nav.PresentTarget == null && !nav.Marked, "Clear target and prevent tracking without one");
        nav.Select("npc_actress");
        nav.Refresh();
        MainGame.me.save = new GameSave();
        nav.Refresh();
        Check(nav.TargetId == null, "Never transfer the selection to another save");
        CheckPlacesAndDoors();
        CheckPotteryNight();
        CheckMerchantTargets(nav);
        CheckAvailability();
        CheckFarmhouseNight();
        CheckTravel();
        Console.WriteLine("NPC navigation checks passed.");
        return 0;
    }

    static void CheckAvailability()
    {
        Check(Enumerable.Range(0, 6).Select(CalendarKnowledge.NativeSpriteIndex).SequenceEqual(new[] { 0, 5, 4, 3, 2, 1 }),
            "Each weekday maps to the native sprite at the wheel's center slot");
        var tomorrow = new NpcAvailability("npc_astrologer", 5, false, null);
        Check(tomorrow.VisitDay == 0 && tomorrow.DaysUntilVisit == 1 && tomorrow.Summary("ru") == "Завтра",
            "The weekly cycle wraps from weekday five to zero");
        var later = new NpcAvailability("npc_merchant", 0, true, "Village");
        Check(later.DaysUntilVisit == 3 && !later.AvailableNow && later.Summary("en") == "in 3 days",
            "An NPC object outside its normal visit day cannot turn a future visit into a current one");
        var away = new NpcAvailability("npc_bishop", 1, false, null);
        Check(!away.AvailableNow && away.Summary("ru") == "Сегодня · сейчас нет" &&
            away.Summary("en") == "Today · away now" && away.Schedule("en").Contains("Pride"),
            "An absent guest keeps both today's visit and actual absence in RU and EN");
        var guest = new NpcAvailability("npc_ms_charm", 2, true, "Tavern");
        Check(guest.AvailableNow && guest.Summary("en") == "Today · Tavern" && guest.Schedule("en").Contains("Today"),
            "A present guest still shows the normal schedule");

        var game = MainGame.me;
        game.save = new GameSave { day_of_week = 5 };
        var potter = new WorldGameObject { obj_id = "npc_potter", pos = new Vector2(9840, -14745), isInHome = 1f };
        var clotho = new WorldGameObject { obj_id = "npc_witch", zone = "swamp" };
        WorldMap.objs.Clear();
        WorldMap.objs.Add(potter);
        WorldMap.objs.Add(clotho);
        var closed = NpcPresence.Read(potter.obj_id, 5);
        Check(!closed.AvailableNow && closed.Summary("ru", includePlace: false) == "Закрыто ночью" &&
            closed.Current("en") == "Pottery closed until morning", "The actual entrance gate controls availability");
        potter.isInHome = 0f;
        Check(NpcPresence.Read(potter.obj_id, 5).State == NpcAvailabilityState.Closed,
            "Repeated GUI reads use the same observation within a second");
        Time.realtimeSinceStartup++;
        Check(NpcPresence.Read(potter.obj_id, 5).AvailableNow, "The cache refreshes when the gate opens");
        string recipient = NpcAvailability.StepRecipient("npc_merchant", clotho.obj_id);
        Check(!NpcPresence.Read("npc_merchant", 5).AvailableNow && NpcPresence.Read(recipient, 5).AvailableNow,
            "Merchant's absence does not hide a step whose recipient is Clotho");
        game.save.day_of_week = 0;
        Check(NpcPresence.Read("npc_astrologer", 5).State == NpcAvailabilityState.VisitTodayAway,
            "A new game day invalidates the cached observations without waiting a second");
        game.save = new GameSave();
        WorldMap.objs.Clear();
        Check(!NpcPresence.Read(clotho.obj_id, 0).AvailableNow, "Presence does not survive a change of save");
    }

    static void CheckMerchantTargets(NpcNavigation nav)
    {
        var koukol = new WorldGameObject { obj_id = "npc_hunchback", pos = new Vector2(12864, -6336) };
        var cook = new WorldGameObject { obj_id = "npc_refugee_cook", pos = new Vector2(3440, 5876), zone = "flat_under_waterflow_3" };
        WorldZone.camp = new WorldZone();
        var ids = new[] { "npc_hunchback", "npc_refugee_cook", "vendor_refugee_cook_2", "body_spawn" };
        foreach (var id in ids) MainGame.me.save.known_npcs.npcs.Add(new KnownNPC { npc_id = id });
        WorldMap.objs.Add(koukol);
        WorldMap.objs.Add(cook);
        Check(nav.KnownIds().SequenceEqual(ids.Take(2)), "The camp contact and Koukol are the only character targets");
        nav.Track("body_spawn");
        Check(!nav.Marked && nav.TargetId == null, "A body-spawn interaction cannot be marked as a character");
        nav.Track(koukol.obj_id);
        nav.Refresh();
        Check(nav.PresentTarget == null, "No live pin at Koukol's original hidden spawn, even with no GD tag");
        koukol.pos = new Vector2(18170, 3776);
        Time.realtimeSinceStartup += 2;
        nav.Refresh();
        Check(nav.PresentTarget == koukol && nav.Marked, "Koukol can be marked at his live position after emergence");
        var meeting = NpcLocations.Read(koukol);
        Check(meeting.Name == NpcLocations.Text("npc.place.koukolMeeting") && meeting.SurfacePosition.x == koukol.pos.x,
            "Koukol has the guard's forest landmark at his actual night meeting point");
        koukol.pos = new Vector2(18060, 5328);
        Check(NpcLocations.Read(koukol).Name != meeting.Name, "Koukol travelling from the citadel is not in the meeting clearing");
        nav.Track(cook.obj_id);
        nav.Refresh();
        var place = NpcLocations.Read(nav.PresentTarget);
        Check(nav.PresentTarget == cook && place.MapAnchor == "refugee_camp"
            && place.SurfacePosition.x == cook.pos.x && place.SurfacePosition.y == cook.pos.y,
            "camp geometry wins over the surrounding zone while tracking follows the visible trader");
        cook.pos = new Vector2(3440, 3700);
        Check(NpcLocations.Read(cook).MapAnchor == null, "outside the camp the same merchant retains the current region");
        WorldZone.camp = null;
    }

    static void CheckPotteryNight()
    {
        var player = new WorldGameObject { pos = new Vector2(14050, -2800) };
        var potter = new WorldGameObject { obj_id = "npc_potter", pos = new Vector2(9830, -14544) };
        var open = NpcLocations.Route(player, potter).Value;
        Check(open.NoticeKey == null && NpcLocations.EntranceNotice(player, potter) == null,
            "An indoor potter without the native home flag has the usual entrance");
        potter.isInHome = 1;
        var closed = NpcLocations.Route(player, potter).Value;
        string notice = NpcLocations.EntranceNotice(player, potter);
        Check(notice != null && closed.NoticeKey == notice && closed.Position.x == open.Position.x &&
            closed.Position.y == open.Position.y && closed.Reached(player.pos),
            "A native night closure at the doorstep keeps the exact entrance and supplies the common notice");
        Check(ModText.Get(notice, "ru") == "Гончарная мастерская пока закрыта" &&
            ModText.Get(notice, "en") == "Pottery currently closed",
            "The shared card, map and threshold notice is localized");
        ItemLabels.Language = "en";
        var place = NpcLocations.Read(potter);
        Check(place.Name == "Pottery" && place.IllustratedEntrance.HasValue &&
            place.IllustratedEntrance.Value.x == 552 && place.IllustratedEntrance.Value.y == -2,
            "Neither trade geography nor the map entrance is replaced by the closure status");
        potter.isInHome = .99f;
        Check(NpcLocations.Route(player, potter).Value.NoticeKey == null, "Values below the native threshold retain the normal route");
        potter.isInHome = 2;
        Check(NpcLocations.Route(player, potter).Value.NoticeKey == notice, "The native gate also blocks values above one");
        player.pos = new Vector2(9830, -14500);
        Check(NpcLocations.EntranceNotice(player, potter) == null && !NpcLocations.Route(player, potter).HasValue,
            "An already admitted player inside Pottery tracks Adam directly");
        player.pos = new Vector2(2832, -6570);
        Check(NpcLocations.EntranceNotice(player, potter) == notice && NpcLocations.Route(player, potter).Value.NoticeKey == null &&
            NpcLocations.Route(player, potter).Value.CaptionKey == "npc.streetExit", "The player's current exit is still usable");
        player.pos = new Vector2(14050, -2800);
        potter.pos = new Vector2(14169, -2830);
        Check(NpcLocations.EntranceNotice(player, potter) == null && !NpcLocations.Route(player, potter).HasValue,
            "While Adam is still outside, the early native flag cannot replace his live position with a closed door");
        potter.pos = new Vector2(9830, -14544);
        potter.obj_id = "npc_farmer";
        Check(NpcLocations.EntranceNotice(player, potter) == null && NpcLocations.Route(player, potter).Value.NoticeKey == null,
            "Another NPC with the same parameter does not acquire the pottery notice");
        potter.obj_id = "npc_potter";
        potter.gameObject.scene.name = "scene_other";
        Check(NpcLocations.EntranceNotice(player, potter) == null, "The authored pottery is confined to its scene");
    }

    static void CheckFarmhouseNight()
    {
        var game = MainGame.me;
        var player = game.player;
        player.pos = new Vector2(12420, -3755);
        var farmer = new WorldGameObject { obj_id = "npc_farmer", pos = new Vector2(12782, -14646), isInHome = 1 };
        WorldMap.objs.Clear();
        WorldMap.objs.Add(farmer);
        game.save = new GameSave();
        var closed = NpcPresence.Read(farmer.obj_id, 0);
        Check(NpcPresence.Target(game, farmer.obj_id) == farmer && !closed.AvailableNow && closed.HasWarning &&
            closed.Current("ru") == "Дом фермера закрыт до утра" && closed.Summary("en") == "Farmhouse closed until morning",
            "The closed door blocks a quest visit but the marker still points to the farmer");
        var door = NpcLocations.Route(player, farmer).Value;
        Check(door.NoticeKey == NpcLocations.FarmhouseClosedNotice && door.Position.x == 12420 &&
            ModText.Get(door.NoticeKey, "ru") == "Дом фермера пока закрыт" &&
            ModText.Get(door.NoticeKey, "en") == "Farmhouse currently closed", "Localized farmhouse entrance");
        player.pos = new Vector2(12912, -15312);
        Time.realtimeSinceStartup += 2;
        Check(!NpcLocations.Route(player, farmer).HasValue && NpcPresence.Read(farmer.obj_id, 0).AvailableNow,
            "A player already inside can reach the farmer");
        player.pos = new Vector2(12420, -3755);
        farmer.isInHome = 0;
        Check(NpcLocations.EntranceNotice(player, farmer) == null, "The farmer's door reopens when the flag clears");
        farmer.isInHome = 1;
        farmer.obj_id = "npc_farmers son";
        Check(NpcLocations.EntranceNotice(player, farmer) == null, "The son's own home flag cannot close the door");
        farmer.obj_id = "npc_farmer";
        farmer.gameObject.scene.name = "scene_other";
        Check(NpcLocations.EntranceNotice(player, farmer) == null, "Coordinates are local to the main scene");
        farmer.gameObject.scene.name = "scene_graveyard";
        farmer.pos = new Vector2(12336, -3752);
        farmer.zone = "wheat_land";
        Time.realtimeSinceStartup += 2;
        Check(NpcPresence.Read(farmer.obj_id, 0).AvailableNow && !NpcLocations.Route(player, farmer).HasValue,
            "The early home flag cannot close a door on a farmer still in the field");
        WorldMap.objs.Clear();
    }

    static void CheckTravel()
    {
        var game = MainGame.me;
        for (int day = 0; day < 6; day++)
        {
            string id = CalendarKnowledge.Visitor(day);
            var guest = new WorldGameObject { obj_id = NpcLocations.CanonicalId(id), cur_gd_point = "", onWay = 1 };
            WorldMap.objs.Clear();
            WorldMap.objs.Add(guest);
            game.save = new GameSave { day_of_week = day };
            var road = NpcPresence.Read(id, day);
            Check(road.State == NpcAvailabilityState.InTransit && road.HasWarning && !road.AvailableNow &&
                road.Summary("ru") == "В пути" && road.Current("en") == "On the way" && road.Location("en") == null &&
                road.Schedule("en").Contains(CalendarKnowledge.Location(day, "en")) && NpcPresence.Target(game, id) == guest,
                "Only the schedule carries the meeting place while travelling: " + id);
            guest.onWay = 0;
            guest.cur_gd_point = "gd_finish_" + guest.obj_id.Substring(4);
            Time.realtimeSinceStartup += 2;
            Check(NpcPresence.Read(id, day).AvailableNow, "The visitor can be met at the destination: " + id);
            guest.cur_gd_point = "";
            guest.zone = "vilage";
            ItemLabels.Language = "ru";
            game.save.day_of_week = (day + 1) % 6;
            var leaving = NpcPresence.Read(id, day);
            Check(!leaving.AvailableNow && leaving.DaysUntilVisit == 5 && leaving.Current("ru") == "В пути · Деревня" &&
                leaving.Summary("ru", includePlace: false) == "В пути", "Live route after midnight: " + id);
            guest.cur_gd_point = "gd_stock_" + guest.obj_id.Substring(4);
            guest.onWay = 1;
            Time.realtimeSinceStartup += 2;
            Check(NpcPresence.Read(id, day).State == NpcAvailabilityState.UpcomingVisit,
                "A stale travel flag on a stored NPC cannot override the next visit");
        }
        var test = new WorldGameObject { obj_id = "npc_bishop" };
        Check(!NpcLocations.IsVisitorInTransit(test.obj_id, test), "Null GD point alone is not travel evidence");
        test.onWay = 1;
        Check(NpcLocations.IsVisitorInTransit(test.obj_id, test), "An explicit game flag also identifies travel");
        test.cur_gd_point = "";
        Check(!NpcLocations.IsVisitorInTransit("npc_farmer", test), "An ordinary resident has no weekly route");
    }

    static void CheckPlacesAndDoors()
    {
        var player = MainGame.me.player;
        var horadric = new WorldGameObject { obj_id = "npc_tavern owner", pos = new Vector2(5368, -7744), zone = "tavern" };
        player.pos = new Vector2(2952, -6456);
        var doorway = NpcLocations.Route(player, horadric).Value;
        Check(doorway.Position.x == 2832 && doorway.Position.y == -6600 && doorway.CaptionKey == "npc.streetExit"
            && !doorway.Reached(player.pos), "Leave the house at the street door before heading to the tavern");
        foreach (var point in new[] { new Vector2(2832, -6480), new Vector2(2840, -6600), new Vector2(2824, -6600) })
            Check(NpcLocations.Route(new WorldGameObject { pos = point }, horadric).Value.Reached(point),
                "The marker stays on the threshold within 120 world units from either side");
        player.pos = new Vector2(4464, -160);
        doorway = NpcLocations.Route(player, horadric).Value;
        Check(doorway.Position.x == 15840 && doorway.Position.y == -1544 && doorway.PlaceKey == null &&
            NpcLocations.Text(doorway.CaptionKey) == "Entrance to the Dead Horse Tavern",
            "The surface route switches immediately to the correct exterior tavern door");
        player.pos = new Vector2(5040, -8400);
        Check(!NpcLocations.Route(player, horadric).HasValue, "In the same interior, track Horadric directly");
        var tavern = NpcLocations.Read(horadric);
        Check(tavern.Name == "Dead Horse" && tavern.IllustratedEntrance.HasValue && tavern.SurfacePosition.x == 15840 &&
            ModText.Get("npc.atEntrance", ItemLabels.Language, "Horadric", tavern.Name) == "Horadric · Dead Horse · entrance",
            "The tavern's exterior passage and its illustrated entrance are different coordinate spaces");
        horadric.pos = new Vector2(4900, -9260);
        Check(NpcLocations.Route(player, horadric).Value.CaptionKey == "npc.stairs", "Between floors, show the tavern stairs");

        var adam = new WorldGameObject { obj_id = "npc_potter", pos = new Vector2(10000, -14550) };
        player.pos = new Vector2(14200, -2880);
        Check(NpcLocations.Read(adam).Name == "Pottery" && NpcLocations.Route(player, adam).Value.Position.x == 14050,
            "The unzoned pottery interior routes to the real entrance");
        adam.pos = new Vector2(14170, -2830); adam.zone = "vilage";
        Check(NpcLocations.Read(adam).Name == "Pottery" && !NpcLocations.Route(player, adam).HasValue,
            "Potter outside keeps the local landmark and uses his live position");
        var farmer = new WorldGameObject { obj_id = "npc_farmer", pos = new Vector2(12782, -14646) };
        Check(NpcLocations.Read(farmer).Name == "Farmer's house" && NpcLocations.Route(player, farmer).Value.Position.x == 12420,
            "An active farmer outside the zone polygons uses the farmhouse door");
        var dig = new WorldGameObject { obj_id = "npc_dig", pos = new Vector2(20904, -1864) };
        Check(NpcLocations.Read(dig).Name == "Between the village and the lighthouse"
            && !NpcLocations.Read(dig).IllustratedEntrance.HasValue, "Dig's campsite is a real place and gets an approximate map pin");
        ItemLabels.Language = "ru";
        Check(NpcLocations.Text(doorway.CaptionKey) == "Вход в таверну «Дохлая Кляча»" &&
            ModText.Get("npc.atEntrance", ItemLabels.Language, "Хорадрик", NpcLocations.Read(horadric).Name) ==
                "Хорадрик · Дохлая Кляча · вход", "The real entrance and upper floor use the Russian zone name on the map");
        Check(NpcLocations.Read(dig).Name == "Между деревней и маяком", "Landmarks follow the selected language");
        dig.pos = new Vector2(17000, -1100); dig.zone = "vilage";
        Check(NpcLocations.Read(dig).Name == "Деревня", "The campsite cannot replace a moved Dig's current zone");
        dig.pos = new Vector2(20904, -1864); dig.zone = null; dig.gameObject.scene.name = "scene_other";
        Check(NpcLocations.Read(dig).Name == null, "Graveyard landmarks are confined to the authored scene");
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}

public class MainGame
{
    public static MainGame me;
    public static bool game_started, game_starting;
    public GameSave save = new GameSave();
    public WorldGameObject player = new WorldGameObject { is_player = true };
}
public class GameSave
{
    public KnownNPCList known_npcs = new KnownNPCList();
    public int day_of_week;
}
public class KnownNPCList { public List<KnownNPC> npcs = new List<KnownNPC>(); }
public class KnownNPC { public string npc_id; }
public class WorldGameObject
{
    public string obj_id, zone, cur_gd_point, custom_tag;
    public bool is_player, is_removed, is_dead, disabled;
    public Vector2 pos;
    public float isInHome, onWay;
    public FakeGameObject gameObject = new FakeGameObject();
    public bool IsDisabled() { return disabled; }
    public float GetParam(string name, float fallback)
    { return name == "is_in_home" ? isInHome : name == "on_the_way_now" ? onWay : fallback; }
    public string GetMyWorldZoneId() { return zone; }
}
public class FakeGameObject
{
    public FakeScene scene = new FakeScene();
    public bool activeInHierarchy = true;
}
public class FakeScene { public bool isLoaded = true; public string name = "scene_graveyard"; }
public static class WorldMap { public static List<WorldGameObject> objs = new List<WorldGameObject>(); }
public class WorldZone
{
    public static WorldZone camp;
    public static WorldZone GetZoneByID(string id, bool error) { return id == "refugees_camp" ? camp : null; }
    public Bounds GetBounds() { return new Bounds { min = new Vector2(2615, 3752), max = new Vector2(4392, 6474) }; }
}
namespace KeeperAssistantMod.Game
{
    public static class ItemLabels
    {
        public static string Language = "en";
        public static string ZoneName(string z) { return z; }
    }
}
namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
    public struct Bounds { public Vector2 min, max; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Rect
    {
        float left, bottom, right, top;
        public static Rect MinMaxRect(float left, float bottom, float right, float top)
        { return new Rect { left = left, bottom = bottom, right = right, top = top }; }
        public bool Contains(Vector2 p) { return p.x >= left && p.x < right && p.y >= bottom && p.y < top; }
    }
}
