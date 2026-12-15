using KeeperAssistantMod.Core;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using R = KeeperAssistantMod.Core.RecipeDefinition;
using P = KeeperAssistantMod.Core.ItemAmount;
using G = KeeperPlanner.Goal;
public static class PlannerTests
{
    static int tests;
    static P Part(string id, int count)
    {
        return new P { id = id, name = id, count = count };
    }
    static R Recipe(string id, string item, int count, params P[] needs)
    {
        return new R { id = id, name = id, unlocked = true, stationPresent = true, output = new List<P> { Part(item, count) }, needs = needs.ToList() };
    }
    static KeeperPlanner.Result Plan(List<R> recipes, List<G> goals, Dictionary<string, long> stock = null, Dictionary<string, string> choices = null)
    {
        return new KeeperPlanner(recipes, stock ?? new Dictionary<string, long>(), choices).Build(goals);
    }
    static void Assert(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    public static int Main(string[] args)
    {
        var empty = new Dictionary<string, int>();
        var key = KeeperQuestProgress.GerryKey(empty, new[] { "skull_beer" });
        Assert(key.currentStep == 1 && key.steps[0].status == "current", "old Gerry beer hand-in does not complete the DLC beer step");
        key = KeeperQuestProgress.GerryKey(new Dictionary<string, int> { { "cup_beer:2", 1 }, { "cup_beer:3", 1 } }, new string[0]);
        Assert(key.currentStep == 1, "silver and gold beer do not satisfy Gerry key");
        key = KeeperQuestProgress.GerryKey(new Dictionary<string, int> { { "cup_beer:1", 1 } }, new string[0]);
        Assert(key.currentStep == 2 && key.steps[0].status == "prepared" && key.steps[2].status == "pending", "prepared beer advances to sand without claiming hand-in");
        key = KeeperQuestProgress.GerryKey(new Dictionary<string, int> { { "sand_river", 1 } }, new string[0]);
        Assert(key.currentStep == 1 && key.steps[1].status == "prepared", "sand can be prepared out of order");
        key = KeeperQuestProgress.GerryKey(new Dictionary<string, int> { { "cup_beer:1", 1 }, { "sand_river", 1 } }, new string[0]);
        Assert(key.currentStep == 3 && key.steps[0].status == "prepared" && key.steps[1].status == "prepared" && key.steps[2].status == "current", "both items ready advances to conversation");
        key = KeeperQuestProgress.GerryKey(empty, new string[0]);
        Assert(key.currentStep == 1 && key.steps[0].status == "current", "consumed or stored items are no longer prepared in backpack");
        key = KeeperQuestProgress.GerryKey(empty, new[] { "dlc_souls_s1" });
        Assert(key.currentStep == 0 && key.steps.All(s => s.status == "complete"), "completed DLC task remains complete after item hand-in");
        var r = Recipe("fert", "fert", 10, Part("peat", 10), Part("elixir", 1));
        var compost = Recipe("compost", "peat", 6, Part("waste", 8));
        var p = Plan(new List<R> { r, compost }, new List<G> { new G { item = "fert", quantity = 10 } });
        Assert(p.nodes[0].batches == 1 && p.nodes.First(n => n.item == "peat").batches == 2 && p.missing["waste"] == 16, "batch rounding 10 fertilizer / 12 peat");
        p = Plan(new List<R> { r, compost }, new List<G> { new G { item = "fert", quantity = 11 } });
        Assert(p.nodes[0].produced == 20 && p.nodes[0].batches == 2 && p.missing["waste"] == 32, "quantity above batch boundary");
        p = Plan(new List<R> { r }, new List<G> { new G { item = "fert", quantity = 10 } }, new Dictionary<string, long> { { "peat", 10 }, { "elixir", 1 } });
        Assert(p.missing.Count == 0 && p.nodes[0].batches == 1, "ready intermediate items stop expansion");
        p = Plan(new List<R>(), new List<G> { new G { item = "wood", quantity = 7 }, new G { item = "wood", quantity = 7 } }, new Dictionary<string, long> { { "wood", 10 } });
        Assert(p.used["wood"] == 10 && p.missing["wood"] == 4, "two goals reserve shared stock once");
        var a = Recipe("a", "a", 1, Part("shared", 7));
        var b = Recipe("b", "b", 1, Part("shared", 7));
        p = Plan(new List<R> { a, b }, new List<G> { new G { item = "a", quantity = 1 }, new G { item = "b", quantity = 1 } }, new Dictionary<string, long> { { "shared", 10 } });
        Assert(p.missing["shared"] == 4, "shared resource in separate branches");
        var byproduct = Recipe("a", "a", 1, Part("ore", 1));
        byproduct.output.Add(Part("b", 2));
        p = Plan(new List<R> { byproduct }, new List<G> { new G { item = "a", quantity = 1 }, new G { item = "b", quantity = 2 } });
        Assert(!p.missing.ContainsKey("b") && p.nodes.Last().planned == 2 && p.nodes.Last().stock == 0, "byproduct ledger distinguishes planned from owned");
        byproduct.output.Last().uncertain = true;
        p = Plan(new List<R> { byproduct }, new List<G> { new G { item = "a", quantity = 1 }, new G { item = "b", quantity = 2 } });
        Assert(p.nodes[0].batches == 1 && p.missing["b"] == 2, "random byproduct is not guaranteed stock");
        var c = Recipe("c", "c", 1, Part("b", 1));
        var d = Recipe("d", "d", 1, Part("c", 1));
        byproduct.output.Last().uncertain = false;
        p = Plan(new List<R> { byproduct, c, d }, new List<G> { new G { item = "a", quantity = 1 }, new G { item = "d", quantity = 1 } }, new Dictionary<string, long> { { "ore", 1 } });
        Assert(string.Join(",", p.operationOrder.Select(i => p.nodes[i].recipe).ToArray()) == "a,c,d" && p.nodes.First(n => n.item == "b").providers.ContainsKey(0), "byproduct producer edge and executable operation order");
        p = Plan(new List<R> { Recipe("a", "a", 1, Part("b", 1)), Recipe("b", "b", 1, Part("a", 1)) }, new List<G> { new G { item = "a", quantity = 1 } });
        Assert(p.nodes.Count < 10 && p.missing.Count > 0, "cyclic recipes terminate");
        var locked = Recipe("locked", "x", 1, Part("ore", 1));
        locked.unlocked = false;
        var open = Recipe("open", "x", 1, Part("wood", 1));
        p = Plan(new List<R> { locked, open }, new List<G> { new G { item = "x", quantity = 1 } });
        Assert(p.nodes[0].recipe == "open", "prefer unlocked alternative");
        p = Plan(new List<R> { locked, open }, new List<G> { new G { item = "x", quantity = 1, recipe = "locked" } });
        Assert(p.nodes[0].blocked && p.nodes[0].recipe == "locked", "forced locked alternative explains blocker");
        open.stationPresent = false;
        open.condition = "Ppar(quest_flag)";
        p = Plan(new List<R> { open }, new List<G> { new G { item = "x", quantity = 1 } });
        Assert(p.nodes[0].blocked && p.nodes[0].note.Contains("условие") && p.nodes[0].note.Contains("станцию"), "station and condition blockers");
        var stamp = Recipe("pack", "meat", 1, Part("raw", 1), Part("stamp", 1));
        stamp.output.Add(Part("stamp", 1));
        p = Plan(new List<R> { stamp }, new List<G> { new G { item = "meat", quantity = 10 }, new G { item = "stamp", quantity = 1 } }, new Dictionary<string, long> { { "stamp", 1 } });
        Assert(p.missing["raw"] == 10 && !p.missing.ContainsKey("stamp") && p.nodes.First(n => n.item == "stamp").requested == 1, "reusable catalyst needed once, returned without duplication");
        p = Plan(new List<R> { Recipe("empty", "free", 1) }, new List<G> { new G { item = "free", quantity = 2 } });
        Assert(p.missing.Count == 0 && p.nodes[0].batches == 2, "zero ingredient recipe");
        var anyHops = Part("hop", 1);
        anyHops.acceptedItems = new List<string> { "hop:1", "hop:2", "hop:3" };
        p = Plan(new List<R> { Recipe("powder", "powder", 4, anyHops) }, new List<G> { new G { item = "powder", quantity = 4 }, new G { item = "hop:2", quantity = 1 } }, new Dictionary<string, long> { { "hop:1", 1 }, { "hop:2", 1 } });
        Assert(p.missing.Count == 0 && p.used["hop:1"] == 1 && p.used["hop:2"] == 1, "multiquality ingredient consumes bronze while preserving silver quest");
        p = Plan(new List<R> { Recipe("powder", "powder", 4, anyHops) }, new List<G> { new G { item = "powder", quantity = 4 }, new G { item = "hop:2", quantity = 1 } }, new Dictionary<string, long> { { "hop:2", 1 } });
        Assert(p.missing["hop:2"] == 1 && p.used["hop:2"] == 1, "multiquality stock is never counted twice");
        if (args.Length > 0)
        {
            var catalog = JsonConvert.DeserializeObject<List<R>>(File.ReadAllText(args[0]));
            p = Plan(catalog, new List<G> { new G { item = "sack_clock_silver", quantity = 10, recipe = "sack_clock_silver" } }, null, new Dictionary<string, string> { { "energy_elixir", "mix:mf_alchemy_craft_02:alchemy_1_d_blue:alchemy_2_brown::" }, { "peat", "peat_from_waste" } });
            Assert(p.nodes[0].batches == 1 && p.nodes.First(n => n.item == "peat").requested == 10 && p.nodes.First(n => n.item == "peat").batches == 2 && p.nodes.First(n => n.item == "energy_elixir").requested == 1, "real installed game fertilizer graph");
            Assert(p.nodes.All(n => n.parent < 0 || p.nodes[n.parent].children.Contains(n.index)), "graph edges cover real craft dependency nodes");
            p = Plan(catalog, new List<G> { new G { item = "sack_clock_silver", quantity = 10, recipe = "sack_clock_silver" } });
            Assert(p.nodes.Any(n => n.item == "alchemy_1_brown" && n.batches == 1 && n.produced >= 4) && p.nodes.Any(n => n.item == "alchemy_2_d_blue" && n.batches == 1 && n.produced >= 4), "real scientist quantity rules expand both alchemy branches");
            Assert(p.missing.ContainsKey("hop_crop") && p.missing["hop_crop"] == 1 && p.nodes.Any(n => n.item == "honey" && n.requested == 1) && p.missing["crop_waste"] == 16, "real fertilizer needs: hops, honey, crop waste");
            p = Plan(catalog, new List<G> { new G { item = "sack_clock_silver", quantity = 10, recipe = "sack_clock_silver" } }, new Dictionary<string, long> { { "hop_crop:1", 1 } });
            Assert(p.nodes.First(n => n.item == "hop_crop").stock == 1 && !p.missing.ContainsKey("hop_crop"), "real alchemy recipe accepts qualified hops");
            p = Plan(catalog, new List<G> { new G { item = "water", quantity = 50 } });
            Assert(p.nodes[0].recipe == "use:pail_water" && p.nodes[0].batches == 3 && p.nodes[0].produced == 60 && p.missing["pail_water"] == 3 && !p.missing.ContainsKey("goo_water"), "real water route uses well buckets instead of 100 slime");
            p = Plan(catalog, new List<G> { new G { item = "honey", quantity = 1 } });
            Assert(p.missing["honey"] == 1 && p.nodes[0].batches == 0, "honey defaults to gathering or buying, not building a refugee apiary");
        }
        Console.WriteLine(tests + " assertions passed");
        return 0;
    }
}
