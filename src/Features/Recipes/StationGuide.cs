using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Recipes
{
    // World locations and possible construction zones are different evidence.
    // No station names, quest IDs or manually maintained location tables live here.
    public sealed class StationGuide
    {
        public readonly string Id;
        public readonly RecipeDefinition Building;
        public readonly bool Present;
        public readonly ReadOnlyCollection<StationLocation> Locations;
        public readonly ReadOnlyCollection<string> Zones;

        public static StationLocation OnlyLocation(IList<StationGuide> guides)
        {
            StationLocation only = null;
            foreach (var guide in guides)
            {
                if (guide.Id == "inventory") return null;
                foreach (var location in guide.Locations)
                {
                    if (only != null) return null;
                    only = location;
                }
            }
            return only;
        }

        public StationGuide(string id, IGameSnapshotView snapshot, IRecipeLookup catalog)
        {
            Id = id;
            Building = catalog.BuildingForStation(id);
            var found = snapshot.StationLocations.Where(p => p.objId == id).ToList();
            Locations = found.AsReadOnly();
            Present = found.Count > 0 || id == "inventory";
            var zones = found.Select(p => p.zoneId).Where(z => !string.IsNullOrEmpty(z)).Distinct().ToList();
            if (!Present && Building != null) zones = Building.buildZones.Distinct().ToList();
            Zones = zones.AsReadOnly();
        }
    }
}
