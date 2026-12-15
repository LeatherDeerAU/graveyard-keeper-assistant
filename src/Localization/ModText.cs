using System;
using System.Collections.Generic;
using System.Globalization;

namespace KeeperAssistantMod.Localization
{
    // Keys are stable; game-owned names arrive already localized from ItemLabels.
    // Unsupported locales fall back to English without changing any rules.
    public static partial class ModText
    {
        // Native zone_tavern banner and nameplate_text_1 from the game.
        const string DeadHorseRu = "Дохлая Кляча";
        const string DeadHorseEn = "Dead Horse";
        const string DeadHorseQuotedRu = "«" + DeadHorseRu + "»";
        const string DeadHorseTavernEn = DeadHorseEn + " Tavern";
        static readonly Dictionary<string, string> Russian = new Dictionary<string, string>();
        static readonly Dictionary<string, string> English = new Dictionary<string, string>();
        static ModText() { AddKnowledge(); AddInterface(); AddGuides(); AddDialogues(); AddSales(); AddMoney(); AddGoals(); ResetQualitySuffixes(); }
        static void Add(string key, string ru, string en) { Russian.Add(key, ru); English.Add(key, en); }
        public static bool IsRussian(string language)
        {
            return string.Equals(language, "ru", StringComparison.OrdinalIgnoreCase) ||
                language != null && (language.StartsWith("ru-", StringComparison.OrdinalIgnoreCase) || language.StartsWith("ru_", StringComparison.OrdinalIgnoreCase));
        }
        public static string Get(string key, string language, params object[] args)
        {
            string text;
            if (string.IsNullOrEmpty(key)) return "";
            if (!Catalog(language).TryGetValue(key, out text) && !English.TryGetValue(key, out text)) return key;
            if (args == null || args.Length == 0) return text ?? key;
            try { return string.Format(CultureInfo.InvariantCulture, text, args); }
            catch (FormatException)
            {
                string fallback;
                if (!English.TryGetValue(key, out fallback) || fallback == text) return key;
                try { return string.Format(CultureInfo.InvariantCulture, fallback, args); }
                catch (FormatException) { return key; }
            }
        }
        public static bool Contains(string key) { return Russian.ContainsKey(key) && English.ContainsKey(key); }
    }
}
