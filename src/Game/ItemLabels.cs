using System;
using System.Collections.Generic;
using KeeperAssistantMod.Localization;
using System.Text.RegularExpressions;

namespace KeeperAssistantMod.Game
{
    public sealed class ItemLabels
    {
        static readonly Dictionary<string, string> itemNames = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> storageNames = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> zoneNames = new Dictionary<string, string>(StringComparer.Ordinal);
        static string cachedLanguage, worldSlot;
        static object worldSave;
        static int worldSeed, cacheVersion;
        static bool worldStarted;

        static void ClearNames()
        {
            itemNames.Clear();
            storageNames.Clear();
            zoneNames.Clear();
            cacheVersion++;
        }
        static void PrepareLanguage()
        {
            string language = Language;
            if (cachedLanguage == language) return;
            cachedLanguage = language;
            ClearNames();
        }
        // Called every Tick, including loading/menu frames between two polls of the same slot.
        public static void PrepareWorld()
        {
            PrepareLanguage();
            var game = MainGame.me;
            bool started = MainGame.game_started && !MainGame.game_starting;
            object save = started && game != null ? game.save : null;
            string slot = game == null || game.save_slot == null ? null : game.save_slot.filename_no_extension;
            int seed = game == null || game.save == null ? 0 : game.save.dungeon_seed;
            if (worldStarted == started && ReferenceEquals(worldSave, save) && worldSlot == slot && worldSeed == seed) return;
            worldStarted = started;
            worldSave = save;
            worldSlot = slot;
            worldSeed = seed;
            ClearNames();
        }
        public static void InvalidateCatalog()
        {
            // Invalidate before rebuilding, so the new catalog also receives fresh labels.
            ClearNames();
        }
        public static string Language
        {
            get
            {
                // GetCurrentLocaleCode detects the OS language; settings hold the player's choice.
                string selected = GameSettings.GetCurrentLanguage();
                return string.IsNullOrEmpty(selected) ? GJL.GetCurrentLocaleCode() : selected;
            }
        }
        public static string DialogueText(string key)
        {
            // The Russian menu aliases Rosa's choice to Chain's. The journal quotes Rosa's own entry.
            if (key == "@refugees_s7_3" && Language == "ru")
            {
                var locale = UnityEngine.Resources.Load<GJL>("Locales/lng_ru");
                string original;
                if (locale != null && locale.dict != null && locale.dict.TryGetValue(key, out original))
                    return original;
            }
            return GJL.L(key);
        }
        public static string ItemName(Item i)
        {
            string name;
            TryItemName(i, out name);
            return name;
        }
        static bool TryItemName(Item i, out string name)
        {
            PrepareLanguage();
            try
            {
                var definition = i.definition;
                if (definition != null)
                {
                    if (i.id == null)
                    {
                        name = Clean(definition.GetItemName(true));
                        return false;
                    }
                    if (!itemNames.TryGetValue(i.id, out name))
                        itemNames[i.id] = name = Clean(definition.GetItemName(true));
                    return true;
                }
                if (i.multiquality_items != null && i.multiquality_items.Count > 0)
                {
                    var qualityItem = new Item(i.multiquality_items[0]);
                    if (qualityItem.definition != null)
                    {
                        name = Clean(qualityItem.definition.GetItemName(true)) + " · " + ModText.Get("item.anyQuality", Language);
                        return false;
                    }
                }
            }
            catch { }
            name = i.id;
            return false;
        }
        public static string Clean(string value)
        {
            return Regex.Replace(value ?? "", @"\[(?:[0-9a-fA-F]{6,8}|-|/?[biuc]|/?color[^\]]*)\]", "");
        }
        public static string NPCName(string id)
        {
            return KeeperText.NPCName(id, key => Clean(GJL.L(key)), Language);
        }
        public static string PhaseName(string phase)
        {
            return ModText.Contains("phase." + phase) ? ModText.Get("phase." + phase, Language) : phase;
        }
        static string GameLabel(string id, string fallbackKey)
        {
            string localized = string.IsNullOrEmpty(id) ? null : Clean(GJL.L(id));
            if (!string.IsNullOrEmpty(localized) && localized != id) return localized;
            return ModText.Contains(fallbackKey) ? ModText.Get(fallbackKey, Language) : id;
        }
        public static string StationName(string id) { return GameLabel(id, "station." + id); }
        public static string StorageName(string id)
        {
            PrepareLanguage();
            if (string.IsNullOrEmpty(id)) return Clean(GJL.L(id));
            string name;
            if (!storageNames.TryGetValue(id, out name))
                storageNames[id] = name = Clean(GJL.L(id));
            return name;
        }
        public static string ZoneName(string id)
        {
            PrepareLanguage();
            if (string.IsNullOrEmpty(id)) return ModText.Get("zone.unknown", Language);
            string name;
            if (!zoneNames.TryGetValue(id, out name))
            {
                string fallbackKey = "zone." + id;
                name = GameLabel(id, fallbackKey);
                if (name == id)
                {
                    string nativeKey = "zone_" + id;
                    string translated = GameLabel(nativeKey, fallbackKey);
                    if (translated != nativeKey) name = translated;
                }
                zoneNames[id] = name;
            }
            return name;
        }
        readonly KeeperAssistantMod.Features.Recipes.IRecipeLookup catalog;
        readonly Dictionary<string, string> fallback = new Dictionary<string, string>();
        int generation = -1, version = -1;
        public ItemLabels(KeeperAssistantMod.Features.Recipes.IRecipeLookup catalog)
        {
            this.catalog = catalog;
        }
        public string Name(string id)
        {
            PrepareLanguage();
            if (string.IsNullOrEmpty(id))
                return ModText.Get("item.notSelected", Language);
            if (generation != catalog.Generation || version != cacheVersion)
            {
                fallback.Clear();
                generation = catalog.Generation;
                version = cacheVersion;
            }
            var known = catalog.Item(id);
            if (known != null && !string.IsNullOrEmpty(known.name))
                return KeeperText.Quality(id, known.name);
            string name;
            if (!fallback.TryGetValue(id, out name))
            {
                try
                {
                    string raw;
                    bool cacheable = TryItemName(new Item(id), out raw);
                    name = KeeperText.Quality(id, raw);
                    if (cacheable) fallback[id] = name;
                }
                catch { name = id; }
            }
            return name;
        }

    }
}
