using System;
using System.Collections.Generic;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;
using KeeperAssistantMod.Features.Recipes;

public static class GoalRowProbe
{
    sealed class CountedWorld : GameSnapshot, IGameSnapshotView
    {
        public int passes, visits;

        IEnumerable<Store> IGameSnapshotView.Stores
        {
            get
            {
                passes++;
                foreach (var store in stores)
                {
                    visits++;
                    yield return store;
                }
            }
        }
    }

    public static void Main()
    {
        var world = new CountedWorld();
        for (int i = 0; i < 10; i++)
            world.stores.Add(new Store {
                zoneId = i % 2 == 0 ? "yard" : "away",
                items = new List<ItemAmount> { new ItemAmount { id = "wood", count = 2 } }
            });
        var recipe = new RecipeDefinition {
            id = "boards", unlocked = true, stationPresent = true,
            output = new List<ItemAmount> { new ItemAmount { id = "board", count = 1 } },
            needs = new List<ItemAmount> { new ItemAmount { id = "wood", count = 1 } }
        };
        var index = new RecipeIndex();
        index.Refresh(new List<RecipeDefinition> { recipe }, 1);
        var goal = new ResourceGoal { item = "board", recipe = "boards", quantity = 100, zone = "yard" };
        var result = ResourceGoals.Calculate(goal, world, index, null);
        var row = result.rows[0];
        if (row.stored != 20 || row.inZone != 10 || row.sources.Count != 10)
            throw new InvalidOperationException("The goal no longer matches the reference fixture.");
        Console.WriteLine("Store enumerations={0}, store visits={1}, total={2}, in zone={3}, sources={4}",
            world.passes, world.visits, row.stored, row.inZone, row.sources.Count);
    }
}
