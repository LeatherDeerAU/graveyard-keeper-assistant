using System;
using System.Collections.Generic;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Features.Recipes;

public static class ItemLabelsTests
{
    static int assertions;
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static void CheckInvalidation(Action change, string message)
    {
        var item = new Item("nails");
        string oldItem = ItemLabels.ItemName(item), oldStore = ItemLabels.StorageName("chest"), oldZone = ItemLabels.ZoneName("yard");
        Item.Definitions["nails"].Name += "!";
        GJL.Labels["chest"] += "!";
        GJL.Labels["yard"] += "!";
        change();
        Check(ItemLabels.ItemName(item) != oldItem && ItemLabels.StorageName("chest") != oldStore && ItemLabels.ZoneName("yard") != oldZone,
            message + " invalidates all three name caches");
    }
    public static void Main()
    {
        MainGame.me = new MainGame { save = new GameSave { dungeon_seed = 10 }, save_slot = new SaveSlot { filename_no_extension = "1" } };
        MainGame.game_started = true;
        Item.Definitions["nails"] = new ItemDefinition { Name = "[b]Гвозди[/b]" };
        Item.Definitions["Nails"] = new ItemDefinition { Name = "Other case" };
        GJL.Labels["chest"] = "[FFFFFF]Сундук[-]";
        GJL.Labels["yard"] = "Двор";
        ItemLabels.PrepareWorld();
        var item = new Item("nails");
        Check(ItemLabels.ItemName(item) == "Гвозди" && ItemLabels.ItemName(new Item("nails")) == "Гвозди"
            && Item.Definitions["nails"].Reads == 1, "successful cleaned names reused across stacks with the exact same ID");
        Check(ItemLabels.ItemName(new Item("Nails")) == "Other case", "item cache keys are ordinal and case sensitive");
        var noId = new Item("nails") { id = null };
        Check(ItemLabels.ItemName(noId) == "Гвозди", "null item ID preserves the definition label without a cache entry");
        int nameReads = Item.Definitions["nails"].Reads;
        ItemLabels.StorageName("chest"); ItemLabels.ZoneName("yard");
        int lookups = GJL.Reads;
        ItemLabels.StorageName("chest"); ItemLabels.ZoneName("yard"); ItemLabels.PrepareWorld();
        Check(GJL.Reads == lookups && Item.Definitions["nails"].Reads == nameReads, "unchanged world reuses item, storage and zone labels");
        Check(ItemLabels.StorageName("yard") == "Двор" && ItemLabels.ZoneName("chest") == "Сундук", "storage and zone caches use separate ID namespaces");
        Check(ItemLabels.ZoneName(null) == "Место не определено" && ItemLabels.ZoneName("") == "Место не определено",
            "stores without a location have a readable Russian place label");
        const string roseChoice = "@refugees_s7_3";
        GJL.Labels[roseChoice] = "shared menu label";
        UnityEngine.Resources.Russian = new GJL();
        Check(ItemLabels.DialogueText(roseChoice) == "shared menu label", "missing original falls back to native lookup");
        UnityEngine.Resources.Russian.dict[roseChoice] = "specific choice";
        Check(ItemLabels.DialogueText(roseChoice) == "specific choice", "Russian journal preserves Rosa's own choice before aliases");
        CheckInvalidation(() => GameSettings.Selected = "en", "language change without a collection");
        Check(ItemLabels.DialogueText(roseChoice) == "shared menu label", "switching languages restores native lookup");
        CheckInvalidation(ItemLabels.InvalidateCatalog, "catalog rebuild");
        CheckInvalidation(() => { MainGame.me.save = new GameSave { dungeon_seed = 10 }; ItemLabels.PrepareWorld(); }, "same-slot save replacement");
        CheckInvalidation(() => { MainGame.me.save_slot.filename_no_extension = "2"; ItemLabels.PrepareWorld(); }, "slot change");
        CheckInvalidation(() => { MainGame.me.save.dungeon_seed++; ItemLabels.PrepareWorld(); }, "seed change");
        CheckInvalidation(() =>
        {
            // Even if both full polls see the same save/slot, loading is observed on Tick.
            MainGame.game_starting = true; ItemLabels.PrepareWorld();
            MainGame.game_starting = false; ItemLabels.PrepareWorld();
        }, "same-slot loading between polls");
        CheckInvalidation(() =>
        {
            MainGame.game_started = false; ItemLabels.PrepareWorld();
            MainGame.game_started = true; ItemLabels.PrepareWorld();
        }, "menu and re-entry with the same save object");
        var definition = new ItemDefinition { Name = "Recovered", Fails = true };
        Item.Definitions["retry"] = definition;
        Check(ItemLabels.ItemName(new Item("retry")) == "retry", "failed definition lookup falls back to ID");
        definition.Fails = false;
        Check(ItemLabels.ItemName(new Item("retry")) == "Recovered" && definition.Reads == 2, "exception fallback is retried rather than cached");
        Check(ItemLabels.ItemName(new Item("late")) == "late", "missing definition retains ID fallback");
        Item.Definitions["late"] = new ItemDefinition { Name = "Arrived" };
        Check(ItemLabels.ItemName(new Item("late")) == "Arrived", "missing definition is retried when balance data arrives");
        var generic = new Item("generic") { multiquality_items = new List<string> { "nails" } };
        string first = ItemLabels.ItemName(generic);
        generic.multiquality_items[0] = "Nails";
        Check(ItemLabels.ItemName(generic) != first, "generic name depends on current quality variants and bypasses the cache");
        generic.id = "nails"; generic.definition = null;
        Check(ItemLabels.ItemName(generic).StartsWith("Other case", StringComparison.Ordinal), "missing definition bypasses an existing cached ID");
        var index = new RecipeIndex();
        index.Refresh(new List<KeeperAssistantMod.Core.RecipeDefinition>(), 1);
        var labels = new ItemLabels(index);
        Item.Definitions["retry"].Fails = true; ItemLabels.InvalidateCatalog();
        Check(labels.Name("retry") == "retry", "UI fallback preserves failure behavior");
        Item.Definitions["retry"].Fails = false;
        Check(labels.Name("retry") == "Recovered", "UI fallback does not hide a recovered definition behind a cached ID");
        Item.Definitions["retry"].Name = "Reloaded";
        MainGame.me.save = new GameSave(); ItemLabels.PrepareWorld();
        Check(labels.Name("retry") == "Reloaded", "world invalidation also resets instance fallback names");
        Item.Definitions["retry"].Name = "Translated"; GameSettings.Selected = "ru";
        Check(labels.Name("retry") == "Translated", "language invalidation also resets instance fallback names");
        GameSettings.Selected = null; GJL.Locale = "de";
        Check(ItemLabels.Language == "de", "locale fallback preserved when no language is selected");
        Console.WriteLine(assertions + " item label assertions passed");
    }
}

// Boundary doubles: compile the production ItemLabels without Unity, and observe lookups.
public class Item
{
    public static readonly Dictionary<string, ItemDefinition> Definitions = new Dictionary<string, ItemDefinition>(StringComparer.Ordinal);
    public string id;
    public ItemDefinition definition;
    public List<string> multiquality_items;
    public Item(string id) { this.id = id; Definitions.TryGetValue(id, out definition); }
}
public class ItemDefinition
{
    public string Name;
    public bool Fails;
    public int Reads;
    public string GetItemName(bool localized) { Reads++; if (Fails) throw new Exception("not ready"); return Name; }
}
public class GameSave { public int dungeon_seed; }
public class SaveSlot { public string filename_no_extension; }
public class MainGame
{
    public static MainGame me;
    public static bool game_started, game_starting;
    public GameSave save;
    public SaveSlot save_slot;
}
public static class GameSettings
{
    public static string Selected = "ru";
    public static string GetCurrentLanguage() { return Selected; }
}
namespace UnityEngine
{
    public static class Resources
    {
        public static GJL Russian;
        public static T Load<T>(string path) where T : class
        { return path == "Locales/lng_ru" ? Russian as T : null; }
    }
}
public class GJL
{
    public readonly Dictionary<string, string> dict = new Dictionary<string, string>();
    public static readonly Dictionary<string, string> Labels = new Dictionary<string, string>();
    public static int Reads;
    public static string Locale = "ru";
    public static string GetCurrentLocaleCode() { return Locale; }
    public static string L(string id) { Reads++; string value; return Labels.TryGetValue(id, out value) ? value : id; }
}
