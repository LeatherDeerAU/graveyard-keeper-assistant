using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

// The notebook gives optional balances. Game inventory counts are authoritative.
static class ErrandStockAudit
{
    public static object[] CheckReceipts(JArray rows, Dictionary<long, Dictionary<string, int>> after, IEnumerable<string> items,
        long source, long destination)
    {
        var evidence = new List<object>();
        if (rows == null) return evidence.ToArray();
        foreach (var row in rows)
        {
            string kind = (string)row["kind"], item = (string)row["item"];
            long? chest = (long?)row["chest"], bagAfter = (long?)row["bagAfter"], chestAfter = (long?)row["chestAfter"];
            if (!chest.HasValue && !bagAfter.HasValue && !chestAfter.HasValue) continue;
            long uid = kind == "store" ? destination : kind == "take" ? source : 0;
            if (string.IsNullOrEmpty(item) || !items.Contains(item) || chest.HasValue && (uid == 0 || chest.Value != uid) ||
                chestAfter.HasValue && !chest.HasValue)
                throw new InvalidOperationException("The receipt balance refers to an unexpected item or chest: " + row);
            if (bagAfter.HasValue && bagAfter.Value != Count(after[0], item) ||
                chestAfter.HasValue && chestAfter.Value != Count(after[uid], item))
                throw new InvalidOperationException("The receipt balance disagrees with the live inventory: " + row);
            evidence.Add(new { item, kind, chest, bagAfter, chestAfter });
        }
        return evidence.ToArray();
    }

    public static object[] CheckCompletedPlan(JArray rows, Dictionary<string, int> bag, bool variableYield)
    {
        var evidence = new List<object>();
        foreach (var row in rows.Where(row => (long?)row["bagAfter"] != null))
        {
            string item = (string)row["item"];
            long predicted = (long)row["bagAfter"];
            if (string.IsNullOrEmpty(item)) throw new InvalidOperationException("The projected bag balance has no item: " + row);
            int actual = Count(bag, item);
            // Mining promises a minimum. Its extra drops are checked against the
            // receipt and may legitimately leave more than the projected bag.
            if ((string)row["kind"] != "store" || predicted < 0 || (variableYield ? actual < predicted : actual != predicted))
                throw new InvalidOperationException("Finished delivery disagrees with the projected bag balance: " + row);
            evidence.Add(new { item, predicted, actual });
        }
        return evidence.ToArray();
    }

    static int Count(Dictionary<string, int> counts, string item)
    {
        int count;
        return counts.TryGetValue(item, out count) ? count : 0;
    }
}
