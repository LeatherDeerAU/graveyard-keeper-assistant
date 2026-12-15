using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Now
{
    // Weekday identity is data, never parsed from a translated display string.
    public static class CalendarKnowledge
    {
        static readonly string[] visitors = { "npc_astrologer", "npc_bishop", "npc_ms_charm", "npc_merchant", "npc_cultist", "npc_inquisitor" };
        public static int Normalize(int day) { return (day % 6 + 6) % 6; }
        // The native wheel uses (9 - weekday + slot) % 6. Today is slot 3.
        internal static int NativeSpriteIndex(int weekday) { return Normalize(-weekday); }
        public static string Visitor(int day) { return visitors[Normalize(day)]; }
        public static int? VisitorDay(string npc)
        {
            // The saved/balance NPC ID differs from the calendar's older localization alias.
            if (npc == "npc_actress") return 2;
            for (int day = 0; day < visitors.Length; day++)
                if (visitors[day] == npc) return day;
            return null;
        }
        public static string Day(int day, string language) { return ModText.Get("calendar.day." + Normalize(day), language); }
        public static string Location(int day, string language) { return ModText.Get("calendar.place." + Normalize(day), language); }
        public static bool SermonDay(int day) { return Normalize(day) == 1; }
    }
}
