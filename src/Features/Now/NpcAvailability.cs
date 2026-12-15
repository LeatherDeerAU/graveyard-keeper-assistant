using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Now
{
    internal enum NpcAvailabilityState
    {
        Unknown, Present, Away, Closed, VisitToday, VisitTodayAway, UpcomingVisit, InTransit
    }

    internal struct NpcAvailability
    {
        internal readonly int? VisitDay;
        internal readonly int DaysUntilVisit;
        internal readonly string Place;
        internal readonly string EntranceNotice;
        internal readonly NpcAvailabilityState State;

        internal NpcAvailability(string id, int weekday, bool? present, string place, string entranceNotice = null,
            bool inTransit = false)
        {
            VisitDay = CalendarKnowledge.VisitorDay(id);
            DaysUntilVisit = VisitDay.HasValue ? CalendarKnowledge.Normalize(VisitDay.Value - weekday) : 0;
            Place = place;
            EntranceNotice = entranceNotice;
            if (entranceNotice != null) State = NpcAvailabilityState.Closed;
            else if (inTransit && present == true) State = NpcAvailabilityState.InTransit;
            else if (VisitDay.HasValue)
                State = DaysUntilVisit != 0 ? NpcAvailabilityState.UpcomingVisit
                    : present == true ? NpcAvailabilityState.VisitToday : NpcAvailabilityState.VisitTodayAway;
            else State = present == true ? NpcAvailabilityState.Present
                : present == false ? NpcAvailabilityState.Away : NpcAvailabilityState.Unknown;
        }

        internal bool AvailableNow
        { get { return State == NpcAvailabilityState.Present || State == NpcAvailabilityState.VisitToday; } }

        internal bool HasWarning
        {
            get
            {
                return State == NpcAvailabilityState.Closed || State == NpcAvailabilityState.VisitTodayAway
                    || State == NpcAvailabilityState.InTransit;
            }
        }

        internal static string StepRecipient(string owner, string finder) { return finder ?? owner; }

        internal string Summary(string language, bool includeDay = false, bool includePlace = true)
        {
            switch (State)
            {
                case NpcAvailabilityState.VisitToday:
                    return WithPlace(ModText.Get("npc.visitToday", language), includePlace ? Location(language) : null);
                case NpcAvailabilityState.VisitTodayAway:
                    return ModText.Get("npc.visitTodayAway", language);
                case NpcAvailabilityState.UpcomingVisit:
                    return WithPlace(includeDay ? CalendarKnowledge.Day(VisitDay.Value, language) : null, RelativeDay(language));
                case NpcAvailabilityState.Closed:
                    return includePlace ? Current(language) : ModText.Get("npc.closedAtNight", language);
                default:
                    return Current(language, includePlace);
            }
        }

        internal string Current(string language, bool includePlace = true)
        {
            if (AvailableNow)
                return WithPlace(ModText.Get("npc.presentNow", language), includePlace ? Location(language) : null);
            switch (State)
            {
                case NpcAvailabilityState.InTransit:
                    return WithPlace(ModText.Get("npc.inTransit", language), includePlace ? Place : null);
                case NpcAvailabilityState.Closed:
                    if (EntranceNotice == "npc.potteryClosed") return ModText.Get("npc.potteryClosedUntilMorning", language);
                    if (EntranceNotice == "npc.farmhouseClosed") return ModText.Get("npc.farmhouseClosedUntilMorning", language);
                    return ModText.Get(EntranceNotice, language);
                case NpcAvailabilityState.UpcomingVisit: return ModText.Get("npc.notVisitingToday", language);
                case NpcAvailabilityState.Unknown: return ModText.Get("npc.unknown", language);
                default: return ModText.Get("npc.absentNow", language);
            }
        }

        internal string Schedule(string language)
        {
            if (VisitDay.HasValue)
                return WithPlace(WithPlace(CalendarKnowledge.Day(VisitDay.Value, language), RelativeDay(language)),
                    CalendarKnowledge.Location(VisitDay.Value, language));
            return EntranceNotice == null ? null : ModText.Get("npc.closedAtNight", language);
        }

        internal string Location(string language)
        {
            if (State == NpcAvailabilityState.InTransit) return Place;
            return Place ?? (VisitDay.HasValue ? CalendarKnowledge.Location(VisitDay.Value, language) : null);
        }

        internal string RelativeDay(string language)
        {
            if (DaysUntilVisit == 0) return ModText.Get("npc.visitToday", language);
            if (DaysUntilVisit == 1) return ModText.Get("npc.visitTomorrow", language);
            return ModText.Get("npc.visitInDays", language, DaysUntilVisit);
        }

        internal static string WithPlace(string label, string place)
        { return string.IsNullOrEmpty(label) ? place : string.IsNullOrEmpty(place) ? label : label + " · " + place; }
    }
}
