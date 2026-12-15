using System;
using System.Collections.Generic;
using KeeperAssistantMod.Features.Now;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // Shared by the notebook panels. Locations and entrance conditions are read
    // only for NPCs shown in the notebook, once per refresh/language.
    internal static class NpcPresence
    {
        static readonly Dictionary<string, List<WorldGameObject>> candidates = new Dictionary<string, List<WorldGameObject>>(StringComparer.Ordinal);
        static readonly Dictionary<string, NpcAvailability> observations = new Dictionary<string, NpcAvailability>(StringComparer.Ordinal);
        static GameSave save;
        static string scene, language;
        static int weekday;
        static float nextRefresh;

        internal static MainGame CurrentGame
        {
            get
            {
                var game = MainGame.me;
                return MainGame.game_started && !MainGame.game_starting && game != null
                    && game.player != null && game.save != null ? game : null;
            }
        }

        static void Refresh(MainGame game, int day)
        {
            var currentSave = game == null ? null : game.save;
            string currentScene = game == null ? null : game.player.gameObject.scene.name;
            float now = Time.realtimeSinceStartup;
            if (!ReferenceEquals(save, currentSave) || scene != currentScene || weekday != day || now >= nextRefresh)
            {
                save = currentSave;
                scene = currentScene;
                weekday = day;
                nextRefresh = now + 1f;
                candidates.Clear();
                observations.Clear();
                if (game != null && WorldMap.objs != null)
                {
                    var known = new HashSet<string>(StringComparer.Ordinal);
                    if (game.save.known_npcs != null && game.save.known_npcs.npcs != null)
                        foreach (var npc in game.save.known_npcs.npcs)
                            if (npc != null) known.Add(NpcLocations.CanonicalId(npc.npc_id));
                    foreach (var npc in WorldMap.objs)
                    {
                        if (npc == null || npc.is_player || npc.is_removed || npc.is_dead) continue;
                        string id = NpcLocations.CanonicalId(npc.obj_id);
                        Index(id, npc, known);
                        if (npc.custom_tag != id) Index(npc.custom_tag, npc, known);
                    }
                }
            }
            string currentLanguage = ItemLabels.Language;
            if (language != currentLanguage)
            {
                observations.Clear();
                language = currentLanguage;
            }
        }

        static void Index(string id, WorldGameObject npc, HashSet<string> known)
        {
            if (!NpcLocations.IsCharacterId(id) ||
                (!id.StartsWith("npc_", StringComparison.Ordinal) && id != "talking_skull" && id != "donkey" && !known.Contains(id)))
                return;
            List<WorldGameObject> objects;
            if (!candidates.TryGetValue(id, out objects))
                candidates.Add(id, objects = new List<WorldGameObject>());
            objects.Add(npc);
        }

        static WorldGameObject PresentObject(string id)
        {
            List<WorldGameObject> objects;
            if (id != null && candidates.TryGetValue(id, out objects))
                foreach (var obj in objects)
                    if (NpcLocations.IsPresent(obj)) return obj;
            return null;
        }

        internal static WorldGameObject Target(MainGame game, string id)
        {
            Refresh(game, game.save.day_of_week);
            return PresentObject(NpcLocations.CanonicalId(id));
        }

        internal static NpcAvailability Read(string id, int day)
        {
            var game = CurrentGame;
            if (game == null || !NpcLocations.IsCharacterId(id))
                return new NpcAvailability(id, day, null, null);
            day = game.save.day_of_week;
            Refresh(game, day);
            id = NpcLocations.CanonicalId(id);
            NpcAvailability availability;
            if (observations.TryGetValue(id, out availability)) return availability;
            var npc = PresentObject(id);
            availability = new NpcAvailability(id, day, npc != null,
                npc == null ? null : NpcLocations.Read(npc).Name,
                npc == null ? null : NpcLocations.EntranceNotice(game.player, npc),
                NpcLocations.IsVisitorInTransit(id, npc));
            observations.Add(id, availability);
            return availability;
        }
    }
}
