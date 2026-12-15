using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Features.Goals;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    public sealed class GoalWorldMarkers
    {
        sealed class Entry
        {
            public KeeperPlanState.Marker marker;
            public StorageWorldMarker renderer;
            public int otherItems;
        }
        readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        readonly OverlayPresentation presentation;
        readonly AssistantSession session;
        GameSnapshot previous;
        GoalProgress previousProgress;
        string previousGoal, previousZone;
        KeeperPlanState.Document previousDocument;
        public GoalWorldMarkers(OverlayPresentation p, AssistantSession session) { presentation = p; this.session = session; }
        public void Reset() { entries.Clear(); previous = null; previousProgress = null; previousDocument = null; }
        public void Render(GameSnapshot snapshot)
        {
            var progress = session.GoalProgress;
            var goal = session.ActiveGoal;
            if (snapshot == null || !snapshot.gameStarted || goal == null || progress == null || !session.GoalHud.highlight || string.IsNullOrEmpty(snapshot.zone))
            { Reset(); return; }
            if (previousGoal != goal.id || previousZone != snapshot.zone || !ReferenceEquals(previousDocument, session.Document)) Reset();
            previousGoal = goal.id; previousZone = snapshot.zone; previousDocument = session.Document;
            if (!ReferenceEquals(previous, snapshot) || !ReferenceEquals(previousProgress, progress))
            {
                var live = new HashSet<string>();
                foreach (var store in snapshot.stores.Where(s => s.zoneId == snapshot.zone))
                {
                    var items = store.items.Where(i => i.count > 0 && progress.wanted.Contains(i.id)).Select(i => i.id).Distinct().ToList();
                    if (items.Count == 0) continue;
                    live.Add(store.id);
                    Entry entry;
                    if (!entries.TryGetValue(store.id, out entry))
                    {
                        entry = new Entry { marker = new KeeperPlanState.Marker { id = store.id, objId = store.objId }, renderer = presentation.CreateStorageMarker() };
                        entries.Add(store.id, entry);
                    }
                    entry.marker.item = items[0];
                    entry.otherItems = items.Count - 1;
                }
                foreach (var key in entries.Keys.Where(k => !live.Contains(k)).ToArray()) entries.Remove(key);
                previous = snapshot;
                previousProgress = progress;
            }
            foreach (var entry in entries.Values)
            {
                if (session.Document.markedContainer != null && session.Document.markedContainer.id == entry.marker.id) continue;
                entry.renderer.Render(snapshot, entry.marker, presentation.Theme.Px, presentation.Theme.StorageMarker,
                    session.StorageName(entry.marker.id), otherItems: entry.otherItems);
            }
        }
    }
}
