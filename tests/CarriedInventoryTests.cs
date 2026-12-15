using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Game;

public static class CarriedInventoryTests
{
    static void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS " + name); }
    public static void Main()
    {
        var belt = new Item { id = "tool", value = 1 };
        var data = new Item { inventory = null, secondary_inventory = new List<Item> { belt } };
        Check(CarriedInventoryReader.Read(data).Single().id == "tool", "full belt with null primary inventory");
        var wood = new Item { id = "wood", value = 5 };
        var bag = new Item { id = "bag", value = 1, is_bag = true, inventory = new List<Item> { wood, null } };
        data.inventory = new List<Item> { bag, belt, new Item { id = "wood", value = 2 }, new Item { id = "empty", value = 0 } };
        var result = CarriedInventoryReader.Read(data);
        Check(result.Where(i => i.id == "wood").Sum(i => i.count) == 7, "counts bag contents and separate stacks");
        Check(result.Where(i => i.id == "tool").Sum(i => i.count) == 1, "duplicate reference counted once");
        Check(result.All(i => i.count > 0) && bag.inventory.Count == 2, "read only and excludes empty entries");
        var nested = new Item { id = "inner", value = 1, is_bag = true, inventory = new List<Item> { new Item { id = "deep", value = 99 } } };
        bag.inventory.Add(nested);
        bag.inventory.Add(belt);
        var otherBag = new Item { id = "bag", value = 1, is_bag = true, inventory = new List<Item> { wood } };
        var chestInventory = new List<Item> { bag, belt, otherBag, null };
        var snapshot = new KeeperAssistantMod.Core.GameSnapshot();
        var unknown = new KeeperAssistantMod.Core.Store();
        CarriedInventoryReader.ReadStoreBags(snapshot, unknown, null, chestInventory);
        Check(unknown.bagContents["wood"] == 5 && snapshot.stationBagInventory == null,
            "a chest without an inventory zone remains a physical source without granting station access");
        var local = new KeeperAssistantMod.Core.Store();
        CarriedInventoryReader.ReadStoreBags(snapshot, local, "yard", chestInventory);
        Check(local.bagContents["wood"] == 5 && snapshot.StationBagCount(new[] { "yard" }, new[] { "wood" }) == 5,
            "a known-zone bag records the same units at the chest and in the station inventory");
        var chestContents = CarriedInventoryReader.BagContents(chestInventory).ToList();
        Check(chestContents.Count == 2 && chestContents.Contains(wood) && chestContents.Contains(nested),
            "chest bags add one level and skip references already counted in chest slots or another bag");
    }
}
public class Item
{
    public string id;
    public int value;
    public bool is_bag;
    public List<Item> inventory, secondary_inventory;
}
namespace KeeperAssistantMod.Game
{
    public static class ItemLabels { public static string ItemName(Item item) { return item.id; } }
}
