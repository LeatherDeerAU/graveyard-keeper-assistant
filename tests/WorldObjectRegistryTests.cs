using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Localization;
using UnityEngine;

public static class WorldObjectRegistryTests
{
    static int assertions;
    static long nextId;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static WorldGameObject Obj(string id, bool storage = false)
    {
        return new WorldGameObject { unique_id = ++nextId, obj_id = id, obj_def = new ObjectDefinition { open_in_multiinventory = storage } };
    }
    static WorldObjectRegistry.Entry Find(WorldObjectRegistry registry, WorldGameObject obj)
    {
        return registry.Objects.Single(entry => entry.obj == obj);
    }
    public static int Main()
    {
        var chest = Obj("chest", true); var second = Obj("chest", true);
        var craft = Obj("native_craft"); craft.obj_def.interaction_type = ObjectDefinition.InteractionType.Craft;
        var preset = Obj("preset"); preset.obj_def.has_craft = true;
        var forge = Obj("forge"); var mill = Obj("mill"); var buildingOnly = Obj("building_only");
        var builder = Obj("builder"); builder.obj_def.interaction_type = ObjectDefinition.InteractionType.Builder;
        var well = Obj("well"); var pump = Obj("well_pump"); var camp = Obj("refugee_camp_well"); var upgraded = Obj("camp_well_upgrade");
        var npc = Obj("npc", true); npc.obj_def.type = ObjectDefinition.ObjType.NPC;
        var mob = Obj("mob", true); mob.obj_def.type = ObjectDefinition.ObjType.Mob;
        var removed = Obj("removed", true); removed.is_removed = true;
        var dead = Obj("dead", true); dead.is_dead = true;
        var player = Obj("player", true); player.is_player = true;
        var inactive = Obj("inactive", true); inactive.gameObject.activeInHierarchy = false;
        var undefined = Obj("undefined", true); undefined.obj_def = null;
        WorldMap.Set(chest, second, chest, craft, preset, forge, mill, buildingOnly, builder, pump, camp, upgraded,
            npc, mob, removed, dead, player, inactive, undefined, Obj("", true), Obj("wellness"), null);
        MainGame.me.scene.Add(chest); MainGame.me.scene.Add(well);
        var catalog = new RecipeCatalogReader();
        catalog.Recipes.Add(new RecipeDefinition { stations = new List<string> { "forge" } });
        catalog.Recipes.Add(new RecipeDefinition { building = true, stations = new List<string> { "building_only" } });
        var opened = new HashSet<string>();
        var registry = new WorldObjectRegistry(catalog, opened.Contains);
        var view = registry.Objects;
        Assert(registry.Tick() && registry.ZoneChanged && MainGame.me.sceneReads == 1, "first scan discovers scene objects and reports the location");
        Assert(registry.Objects.Count == 10 && registry.Objects.Select(e => e.obj).Distinct().Count() == 10,
            "tracked and scene inventories merge without duplicates or noninteractive/dead/NPC objects");
        Assert(Find(registry, chest).storage && Find(registry, chest).id == chest.unique_id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "storage metadata preserves the exact unique ID");
        Assert(Find(registry, craft).objectId == "native_craft" && Find(registry, preset).objectId == "preset" && Find(registry, forge).objectId == "forge",
            "native craft, craft presets and catalog-only stations are all discoverable");
        Assert(!registry.Objects.Any(e => e.obj == mill || e.obj == buildingOnly), "building recipes do not introduce workstation IDs");
        Assert(new[] { well, pump, camp, upgraded }.All(obj => Find(registry, obj).well), "well families work without craft definitions");
        Assert(Find(registry, well).name == ModText.Get("world.well", "en"), "untranslated well ID gets the localized fallback");
        Assert(Find(registry, builder).builder && Find(registry, builder).name == ModText.Get("world.builddesk", "en") + " · en:builder",
            "builder gets its localized role without changing the game object");
        Assert(GJL.Calls["en:chest"] == 1 && Find(registry, second).name == Find(registry, chest).name, "same-type containers reuse one localized name");
        try { view.Clear(); throw new Exception("expected read-only registry"); }
        catch (NotSupportedException) { Assert(registry.Objects.Count == 10, "consumers cannot mutate the registry list"); }

        var later = Obj("later", true); WorldMap.Add(later);
        Time.realtimeSinceStartup = .5f;
        Assert(!registry.Tick() && !registry.ZoneChanged && !registry.Objects.Any(e => e.obj == later), "unchanged world waits for the next scan");
        Time.realtimeSinceStartup = 1;
        Assert(registry.Tick() && Find(registry, later).storage && MainGame.me.sceneReads == 1, "tracked objects refresh without rediscovering fixed scene objects");
        Assert(GJL.Calls["en:chest"] == 1, "periodic scans keep successful name cache entries");
        ItemLabels.Language = "ru"; Time.realtimeSinceStartup = 1.1f;
        Assert(registry.Tick() && !registry.ZoneChanged && Find(registry, chest).name == "ru:chest", "language invalidates names before the next scheduled scan");
        Assert(Find(registry, well).name == ModText.Get("world.well", "ru") && MainGame.me.sceneReads == 1,
            "language updates well fallback without repeating scene discovery");
        catalog.Generation++; catalog.Recipes.Clear(); catalog.Recipes.Add(new RecipeDefinition { stations = new List<string> { "mill" } });
        Assert(registry.Tick() && Find(registry, mill).objectId == "mill" && !registry.Objects.Any(e => e.obj == forge),
            "catalog generation replaces station membership immediately");

        var hidden = new[] { "tree_micro", "tree_micro_stump", "v_obj_compost_heap", "compost_heap_large", "garden_bed", "tree_apple" }
            .Select(id => Obj(id, !id.StartsWith("garden_", StringComparison.Ordinal) && id != "tree_apple")).ToArray();
        foreach (var obj in hidden) if (!obj.obj_def.open_in_multiinventory) obj.obj_def.has_craft = true;
        foreach (var obj in hidden) WorldMap.Add(obj);
        var gardenBuilder = Obj("garden_builddesk"); gardenBuilder.obj_def.interaction_type = ObjectDefinition.InteractionType.Builder;
        WorldMap.Add(gardenBuilder); Time.realtimeSinceStartup = 3;
        registry.Tick();
        Assert(hidden.All(obj => Find(registry, obj).hideOverview), "environmental containers remain available for hover but excluded from F7 overview");
        Assert(!Find(registry, chest).hideOverview && !Find(registry, gardenBuilder).hideOverview, "ordinary containers and builders keep their overview captions");
        MainGame.me.player.cur_zone = "B"; MainGame.me.scene.Clear(); var nextWell = Obj("well_new"); MainGame.me.scene.Add(nextWell);
        Time.realtimeSinceStartup = 3.1f;
        Assert(registry.Tick() && registry.ZoneChanged && MainGame.me.sceneReads == 2, "zone change bypasses the polling deadline and rediscovers fixed objects");
        Assert(!registry.Objects.Any(e => e.obj == well) && Find(registry, nextWell).well, "previous zone's fixed objects leave the registry");

        var body = new SpriteRenderer { owner = chest }; var ground = new SpriteRenderer { owner = chest, ground = true };
        var foreign = new SpriteRenderer { owner = second }; var effect = new SpriteRenderer { owner = chest, usable = false };
        chest.renderers = new[] { ground, foreign, effect, body };
        Assert(Find(registry, chest).ReadRenderers().SequenceEqual(new[] { body }), "body selection excludes ground, effects and nested objects owned by another object");
        chest.renderers = new[] { ground, effect };
        Assert(Find(registry, chest).ReadRenderers().SequenceEqual(new[] { ground }), "ground-only interactive objects retain their own silhouette");

        var bed = Obj("garden_empty");
        var neighbor = Obj("garden_wheat"); neighbor.Grow(.83f);
        var decoration = Obj("garden_wheat_ready_village");
        MainGame.me.scene.Add(bed); WorldMap.Add(neighbor); WorldMap.Add(decoration);
        MainGame.me.player.cur_zone = "garden";
        registry.Tick();
        string bedId = Find(registry, bed).id;
        Assert(Find(registry, bed).gardenBed && Find(registry, bed).hideOverview && Find(registry, bed).cropItem == null,
            "empty beds are hoverable without workstation metadata and stay out of overview");
        Assert(!registry.Objects.Any(e => e.obj == decoration), "decorative village fields cannot be mistaken for harvestable beds");
        bed.obj_id = "garden_wheat"; bed.Grow(.42f);
        Time.realtimeSinceStartup = 4.2f;
        registry.Tick();
        Assert(Find(registry, bed).name == "ru:wheat_crop · 42%" && Find(registry, neighbor).name == "ru:wheat_crop · 83%",
            "each planted bed shows its own normalized growth, even without a station recipe");
        Assert(Find(registry, bed).hideOverview && MainGame.me.sceneReads == 3, "planting refreshes the same registry entry without a scene discovery");
        var soil = new SpriteRenderer { owner = bed, ground = true };
        var plant = new SpriteRenderer { owner = bed };
        bed.renderers = new[] { soil, plant, foreign };
        Assert(Find(registry, bed).ReadRenderers().SequenceEqual(new[] { soil, plant }),
            "crop outline includes its own soil and plant while excluding other beds' renderers");
        bed.progress = 1f; neighbor.progress = float.NaN;
        Time.realtimeSinceStartup = 5.3f;
        registry.Tick();
        Assert(Find(registry, bed).name.EndsWith("99%") && Find(registry, neighbor).name.EndsWith(ModText.Get("world.cropGrowing", "ru")),
            "only a completed object is harvestable and invalid progress uses a stage label");
        neighbor.Grow(.2f);
        neighbor.StopGrowing();
        bed.obj_id = "garden_wheat_ready"; bed.progress = 0;
        ItemLabels.Language = "en";
        registry.Tick();
        Assert(Find(registry, bed).id == bedId && Find(registry, bed).name == "en:wheat_crop · Ready to harvest",
            "the replacement with the active harvest definition updates the same bed and follows the selected language");
        Assert(Find(registry, neighbor).name == "en:wheat_crop · Growing",
            "a stored progress value without an active operation does not become a percentage");
        bed.obj_id = "garden_empty";
        Time.realtimeSinceStartup = 6.4f;
        registry.Tick();
        Assert(Find(registry, bed).id == bedId && Find(registry, bed).cropItem == null && Find(registry, bed).name == "en:garden_empty",
            "after harvest the empty bed keeps hover without the old crop");

        var bush = Obj("bush_2"); bush.obj_def.has_craft = true;
        var namedBush = Obj("bush_berry"); namedBush.obj_def.has_craft = true;
        WorldMap.Add(bush); WorldMap.Add(namedBush);
        ItemLabels.Language = "ru";
        registry.Tick();
        Assert(Find(registry, bush).name == "Куст" && Find(registry, namedBush).name == "ru:bush_berry",
            "untranslated bush IDs get a human label while a specific localized name is retained");
        ItemLabels.Language = "en";
        registry.Tick();
        Assert(Find(registry, bush).name == "Bush", "changing language refreshes the bush caption");

        registry.Clear();
        Assert(view.Count == 0 && ReferenceEquals(view, registry.Objects) && !registry.ZoneChanged, "clear invalidates the existing read-only view without replacing it");
        GJL.Version = "new:";
        ItemLabels.Language = "ru";
        Assert(registry.Tick() && registry.ZoneChanged && MainGame.me.sceneReads == 4 && Find(registry, chest).name == "new:ru:chest",
            "same-zone world/retry reset rebuilds both scene and localized caches");
        GJL.FailNext = true; ItemLabels.Language = "en";
        try { registry.Tick(); throw new Exception("expected game localization failure"); }
        catch (InvalidOperationException) { }
        registry.Clear();
        Assert(registry.Tick() && Find(registry, chest).name == "new:en:chest", "a failed game lookup can recover after component cleanup");
        var village = Obj("village_chest", true);
        WorldMap.Add(village);
        registry.Clear(); registry.Tick();
        Assert(!registry.Objects.Any(e => e.obj == village), "a closed village chest does not leak through F7 or hover");
        opened.Add(village.unique_id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        registry.Clear(); registry.Tick();
        Assert(Find(registry, village).storage, "opening a chest makes its label available");
        Console.WriteLine(assertions + " world registry assertions passed");
        return 0;
    }
}

// Real registry logic and recipe/localization models; fake only Unity and game access.
namespace KeeperAssistantMod.Game
{
    public static class WorldInventoryReader
    {
        public static string VillagePlace(WorldGameObject obj) { return obj.obj_id == "village_chest" ? "test" : null; }
    }
    public class RecipeCatalogReader { public int Generation = 1; public readonly List<RecipeDefinition> Recipes = new List<RecipeDefinition>(); }
    public static class ItemLabels
    {
        public static string Language = "en";
        public static string Clean(string text) { return text; }
        public static string ItemName(Item item) { return GJL.L(item.id); }
    }
    public static class WorldSpriteOutline { public static bool Usable(SpriteRenderer renderer) { return renderer.usable; } }
}
public class MainGame
{
    public static readonly MainGame me = new MainGame();
    public readonly Player player = new Player();
    public readonly List<WorldGameObject> scene = new List<WorldGameObject>();
    public int sceneReads;
    public IEnumerable<WorldGameObject> GetListOfWorldObjects() { sceneReads++; return scene; }
}
public class Player { public string cur_zone = "A"; }
public static class WorldMap
{
    static List<WorldGameObject> _objs;
    public static void Set(params WorldGameObject[] objects) { _objs = objects.ToList(); }
    public static void Add(WorldGameObject obj) { _objs.Add(obj); }
}
public class WorldGameObject
{
    ComponentsManager _components_manager;
    public long unique_id;
    public string obj_id;
    public readonly Item data = new Item("");
    public float progress;
    public bool is_removed, is_dead, is_player;
    public ObjectDefinition obj_def;
    public readonly GameObject gameObject = new GameObject();
    public SpriteRenderer[] renderers = new SpriteRenderer[0];
    public T[] GetComponentsInChildren<T>(bool inactive) { return (T[])(object)renderers; }
    public void Grow(float value)
    {
        obj_def.has_craft = true;
        progress = value;
        _components_manager = new ComponentsManager
        {
            craft = new CraftComponent
            {
                is_crafting = true,
                current_craft = new CraftDefinition { is_auto = true, game_res_to_mirror_name = "growing", game_res_to_mirror_max = 100,
                    change_wgo = obj_id + "_ready" }
            }
        };
    }
    public void StopGrowing() { _components_manager.craft.is_crafting = false; }
}
public class ComponentsManager { public CraftComponent craft; }
public class CraftComponent { public bool is_crafting; public CraftDefinition current_craft; }
public class CraftDefinition { public bool is_auto; public string game_res_to_mirror_name, change_wgo; public float game_res_to_mirror_max; }
public class Item { public readonly string id; public Item(string id) { this.id = id; } }
public class ObjectDefinition
{
    public enum ObjType { Other, NPC, Mob }
    public enum InteractionType { None, Builder, Craft }
    public ObjType type;
    public InteractionType interaction_type;
    public bool open_in_multiinventory, has_craft;
}
public static class RoundAndSortComponent { public static bool DoesSpriteBelongToGround(SpriteRenderer renderer) { return renderer.ground; } }
public static class GJL
{
    public static readonly Dictionary<string, int> Calls = new Dictionary<string, int>();
    public static string Version = "";
    public static bool FailNext;
    public static string L(string id)
    {
        if (FailNext) { FailNext = false; throw new InvalidOperationException("game localization unavailable"); }
        string key = ItemLabels.Language + ":" + id;
        int count; Calls.TryGetValue(key, out count); Calls[key] = count + 1;
        return id == "bush_2" || id.StartsWith("well", StringComparison.Ordinal) || id.Contains("_well") ? id : Version + key;
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static System.Reflection.FieldInfo Field(Type type, string name)
        { return type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic); }
    }
}
namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
    public class GameObject { public bool activeInHierarchy = true; }
    public class SpriteRenderer
    {
        public WorldGameObject owner;
        public bool usable = true, ground;
        public T GetComponentInParent<T>() where T : class { return owner as T; }
    }
}
