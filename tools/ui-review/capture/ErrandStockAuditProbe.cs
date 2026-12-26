using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

// Standalone .NET check. The optional argument is an existing production-case
// JSONL with plan, result and live stock snapshots from the QA player.
static class ErrandStockAuditProbe
{
    const string Item = "snack:baked_apple";
    static int checks;

    static void Check(bool allowed)
    {
        if (!allowed) throw new Exception("Errand balance assertion failed");
        checks++;
    }

    static void Reject(Action operation)
    {
        try { operation(); }
        catch (InvalidOperationException) { checks++; return; }
        throw new Exception("A mismatched errand balance was accepted");
    }

    static JArray Rows(params JObject[] rows) { return new JArray(rows); }

    static void Main(string[] args)
    {
        var after = new Dictionary<long, Dictionary<string, int>> {
            { 0, new Dictionary<string, int> { { Item, 2 } } }, { 3437, new Dictionary<string, int> { { Item, 3 } } }
        };
        var made = JObject.FromObject(new { kind = "made", item = Item, count = 5, bagAfter = 2 });
        var stored = JObject.FromObject(new { kind = "store", item = Item, count = 3, chest = 3437, chestAfter = 3 });
        var items = new[] { Item };
        Check(ErrandStockAudit.CheckReceipts(Rows(made, stored), after, items, 0, 3437).Length == 2);
        Check(ErrandStockAudit.CheckReceipts(Rows(JObject.FromObject(new { kind = "store", item = Item, count = 1, chest = 3437 })),
            after, items, 0, 3437).Length == 1);
        Check(ErrandStockAudit.CheckReceipts(Rows(JObject.FromObject(new { kind = "store", item = Item, count = 1 })),
            after, items, 0, 3437).Length == 0);
        Reject(() => ErrandStockAudit.CheckReceipts(Rows(stored), after, items, 0, 3435));
        stored["chestAfter"] = 0;
        Reject(() => ErrandStockAudit.CheckReceipts(Rows(stored), after, items, 0, 3437));
        stored.Remove("chest");
        Reject(() => ErrandStockAudit.CheckReceipts(Rows(stored), after, items, 0, 3437));
        made["bagAfter"] = 0;
        Reject(() => ErrandStockAudit.CheckReceipts(Rows(made), after, items, 0, 3437));
        after[0].Remove(Item);
        Check(ErrandStockAudit.CheckReceipts(Rows(made), after, items, 0, 3437).Length == 1);

        var plan = JObject.FromObject(new { kind = "store", item = Item, count = 3, bagAfter = 2 });
        after[0][Item] = 2;
        Check(ErrandStockAudit.CheckCompletedPlan(Rows(plan), after[0], false).Length == 1);
        after[0][Item] = 3;
        Reject(() => ErrandStockAudit.CheckCompletedPlan(Rows(plan), after[0], false));
        Check(ErrandStockAudit.CheckCompletedPlan(Rows(plan), after[0], true).Length == 1);
        after[0][Item] = 1;
        Reject(() => ErrandStockAudit.CheckCompletedPlan(Rows(plan), after[0], true));
        plan.Remove("bagAfter");
        Check(ErrandStockAudit.CheckCompletedPlan(Rows(plan), after[0], false).Length == 0);

        if (args.Length != 0) CheckLegacyJournal(args[0]);
        Console.WriteLine("Errand stock audit assertions passed: " + checks);
    }

    static void CheckLegacyJournal(string path)
    {
        var entries = File.ReadLines(path).Select(JObject.Parse).ToArray();
        var plan = (JArray)entries.Single(row => (string)row["phase"] == "plan")["order"]["rows"];
        var result = entries.Single(row => (string)row["phase"] == "result");
        var stock = result["stock"].ToObject<Dictionary<long, Dictionary<string, int>>>();
        var receipts = (JArray)result["order"]["receipts"];
        Check(stock[0][Item] == 2 && stock[3437][Item] == 3);
        Check(ErrandStockAudit.CheckReceipts(receipts, stock, new[] { Item }, 0, 3437).Length == 0);
        Check(ErrandStockAudit.CheckCompletedPlan(plan, stock[0], false).Length == 0);
    }
}
