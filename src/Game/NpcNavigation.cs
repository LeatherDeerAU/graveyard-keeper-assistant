using System.Collections.Generic;
using KeeperAssistantMod.Features.Now;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    public sealed class NpcNavigation
    {
        object save;
        WorldGameObject target;
        float nextLookup;
        public string TargetId { get; private set; }
        public bool Marked { get; private set; }

        public MainGame CurrentGame
        {
            get { return NpcPresence.CurrentGame; }
        }

        public void Refresh()
        {
            var game = CurrentGame;
            var currentSave = game == null ? null : game.save;
            if (!ReferenceEquals(save, currentSave))
            {
                save = currentSave;
                Select(null);
            }
            if (game == null || TargetId == null || Time.realtimeSinceStartup < nextLookup) return;
            nextLookup = Time.realtimeSinceStartup + 1f;
            target = NpcPresence.Target(game, TargetId);
        }

        public void Select(string id)
        {
            TargetId = NpcLocations.IsCharacterId(id) ? NpcLocations.CanonicalId(id) : null;
            ClearMark();
            target = null;
            nextLookup = 0;
        }

        public void ClearMark() { Marked = false; }
        public bool IsSelected(string id) { return TargetId != null && TargetId == NpcLocations.CanonicalId(id); }
        // A preview owns its own navigation instance so inspecting a quest never changes the player's marker.
        internal void Preview(string id)
        {
            Refresh();
            if (IsSelected(id)) return;
            Select(id);
            Refresh();
        }
        public void Track(string id)
        {
            if (!IsSelected(id)) Select(id);
            Marked = TargetId != null;
        }

        public IEnumerable<string> KnownIds()
        {
            var game = CurrentGame;
            if (game == null || game.save.known_npcs == null || game.save.known_npcs.npcs == null) yield break;
            foreach (var npc in game.save.known_npcs.npcs)
                if (npc != null && NpcLocations.IsCharacterId(npc.npc_id) && npc.npc_id != "player")
                    yield return NpcLocations.CanonicalId(npc.npc_id);
        }

        public int? AwayUntilDay
        {
            get
            {
                var game = CurrentGame;
                int? day = CalendarKnowledge.VisitorDay(TargetId);
                return game != null && day.HasValue && day.Value != CalendarKnowledge.Normalize(game.save.day_of_week)
                    ? day : null;
            }
        }

        public WorldGameObject PresentTarget
        {
            get { return TargetId != null && CurrentGame != null && AwayUntilDay == null && NpcLocations.IsPresent(target) ? target : null; }
        }

    }
}
