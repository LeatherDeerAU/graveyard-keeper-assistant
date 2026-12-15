using System;
using System.Collections.Generic;
using System.Globalization;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Core
{
    public enum MoneyCoin { Gold, Silver, Bronze }
    public static class KeeperMoney
    {
        // The engine stores silver as a float: 100 bronze = 1 silver, 100 silver = 1 gold.
        public static bool TryParts(float value, out long gold, out long silver, out long bronze)
        {
            gold = silver = bronze = 0;
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0) return false;
            // Match Mathf.Round(value * 100f), including its single-precision multiplication.
            double rounded = Math.Round((double)(value * 100f), MidpointRounding.ToEven);
            if (double.IsInfinity(rounded) || rounded >= long.MaxValue) return false;
            long total = (long)rounded;
            gold = total / 10000;
            silver = total / 100 % 100;
            bronze = total % 100;
            return true;
        }
        public static string Format(float value, string language)
        {
            long gold, silver, bronze;
            if (!TryParts(value, out gold, out silver, out bronze)) return ModText.Get("sales.noData", language);
            var parts = new List<string>(3);
            if (gold > 0) parts.Add(Part(gold, "money.gold", language));
            if (silver > 0) parts.Add(Part(silver, "money.silver", language));
            if (bronze > 0 || parts.Count == 0) parts.Add(Part(bronze, "money.bronze", language));
            return string.Join(" ", parts.ToArray());
        }
        static string Part(long amount, string key, string language)
        {
            return amount.ToString(CultureInfo.InvariantCulture) + " " + ModText.Get(key, language);
        }
    }
}
