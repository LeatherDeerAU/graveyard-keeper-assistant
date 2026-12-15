using KeeperAssistantMod.Localization;

public static class KeeperText
{
    public static string Ratio(long available, long required)
    {
        return available + " / " + required;
    }

    public static string Journal(string value, string language = "ru")
    {
        // Journal sprite codes are not rendered by Unity IMGUI. Keep unknown codes intact.
        // d2: Inquisitor / Wrath; d4: Merchant / Gluttony (not weekday array indices).
        string text = (value ?? "").Replace("(d2)", ModText.Get("journal.wrath", language)).Replace("(d4)", ModText.Get("journal.gluttony", language));
        text = System.Text.RegularExpressions.Regex.Replace(text, @"(\d+)\s*\(wskull\)", "$1 " + ModText.Get("journal.qualityUnits", language));
        return text.Replace("(wskull)", ModText.Get("journal.quality", language));
    }
    public const string NoRoute = "◇ Маршрута нет — показываю требование из игры";
    public const string Uncertain = "◇ Выход зависит от условий — в план не входит";
    public const string CheckGame = "◇ Проверь в игре: условия сюжета и место под постройку";
    public static string SearchSpelling(string name)
    {
        return (name ?? "").Replace('ё', 'е').Replace('Ё', 'Е');
    }

    public static string ItemSpelling(string name)
    {
        return name == null ? null : name.Replace("Черная", "Чёрная").Replace("черная", "чёрная");
    }
    public static string Quality(string id, string name)
    {
        name = ItemSpelling(name);
        string stars = id.EndsWith(":1") ? "★" : id.EndsWith(":2") ? "★★" : id.EndsWith(":3") ? "★★★" : null;
        return stars == null || name.EndsWith(" · " + stars) ? name : name + " · " + stars;
    }
    public static string NPCName(string id, System.Func<string, string> localize, string language = "ru")
    {
        if (id == "player")
            return ModText.Get("npc.player", language);
        if (!string.IsNullOrEmpty(id))
        {
            try
            {
                string value = localize(id);
                if (!string.IsNullOrWhiteSpace(value) && value != id)
                    return value;
            }
            catch { }
        }
        return ModText.Get(id != null && ModText.Contains("npc." + id) ? "npc." + id : "npc.unknown", language);
    }
}
