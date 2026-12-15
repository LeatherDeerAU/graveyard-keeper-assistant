using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using Newtonsoft.Json;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;
public static class Benchmark
{
    static void Measure(string name, int n, Action action)
    {
        for (int i = 0; i < 20; i++)
            action();
        GC.Collect();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < n; i++)
            action();
        watch.Stop();
        long bytesPerOp = (GC.GetAllocatedBytesForCurrentThread() - bytes) / n;
        Console.WriteLine(name + ": " + (watch.Elapsed.TotalMilliseconds / n).ToString("F6", System.Globalization.CultureInfo.InvariantCulture) + " ms/op; " + bytesPerOp + " bytes/op");
    }
    public static void Main(string[] args)
    {
        var recipes = JsonConvert.DeserializeObject<List<RecipeDefinition>>(File.ReadAllText(args[0]));
        var s = JsonConvert.DeserializeObject<GameSnapshot>(File.ReadAllText(args[1]));
        Console.WriteLine("catalog=" + recipes.Count + "; stores=" + s.stores.Count + "; inventory=" + s.inventory.Count);
        var browser = new KeeperRecipes.Browser();
        browser.Open("cup_beer:1", false);
        var document = new KeeperPlanState.Document();
        var stock = s.inventory.Concat(s.stores.SelectMany(c => c.items)).GroupBy(p => p.id).ToDictionary(g => g.Key, g => g.Sum(p => (long)p.count));
        var planning = new KeeperLegacyPlanning();
        Measure("unchanged legacy refresh", 300, () => planning.Refresh(recipes, stock, document, browser, 1, true, true));
        Measure("recipe options lookup", 1000, () => KeeperRecipes.Options(recipes, "cup_beer:1"));
        var index = new KeeperAssistantMod.Features.Recipes.RecipeIndex();
        index.Refresh(recipes, 1);
        Measure("indexed options lookup", 1000, () => index.Options("cup_beer:1"));
        Measure("cached recipe search", 1000, () => index.Search("beer", id => index.Item(id).name));
        s.inventoryIndex = new SnapshotInventory(s);
        var quests = new QuestGuideService(id => id);
        quests.Prepare(s);
        Measure("repeated quest progress", 1000, () => quests.GerryProgress(s));
        Measure("snapshot JSON main thread", 300, () => JsonConvert.SerializeObject(s, Formatting.Indented));
        var copy = new ExportCopy();
        Measure("detached snapshot main thread", 300, () => copy.Capture(s));
    }
}
