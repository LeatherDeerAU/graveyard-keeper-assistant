using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Quests
{
    internal static class PortalQuestRoute
    {
        // craft_emitter and craft_barrel accept one of each listed relic on marble_stand_active.
        static readonly string[] EmitterRelics = { "mirror_of_pride", "fork_salty", "eternal_burning_coil" };
        static readonly string[] BarrelRelics = { "sextant", "endless_book", "necklace" };

        internal static bool Matches(TaskInfo task, IGameSnapshotView s)
        {
            if (task.npc != "player" && task.npc != null) return false;
            if (task.id == "player_laser") return true;
            return task.id == "player_portal" && s.Tasks.Any(t => t.npc == "player" && t.id == "player_laser" &&
                (t.state == "Visible" || t.state == "Complete"));
        }

        sealed class Part
        {
            internal readonly bool Installed;
            internal readonly int Found, Carried;
            readonly string name, relicNames;
            internal bool Ready { get { return !Installed && Carried == 3; } }
            internal bool InStores { get { return !Installed && Found == 3 && Carried < 3; } }
            internal Part(IGameSnapshotView s, bool installed, string partKey, string[] relics)
            {
                Installed = installed;
                name = ModText.Get("portal." + partKey, s.Language);
                if (installed)
                {
                    Found = 3;
                    return;
                }
                var names = new List<string>();
                foreach (string id in relics)
                {
                    string label = ModText.Get("portal." + id, s.Language);
                    if (ItemAvailability.Count(s.Inventory, id) > 0)
                    {
                        Carried++; Found++;
                        label = "✓ " + label;
                    }
                    else if (s.Stores.Any(store => ItemAvailability.Count(store.items, id) > 0))
                    {
                        Found++;
                        label = ModText.Get("portal.stored", s.Language, label);
                    }
                    names.Add(label);
                }
                relicNames = string.Join(", ", names.ToArray());
            }
            internal HelpRouteStep InstalledStep(string language)
            { return new HelpRouteStep("✓", ModText.Get("portal.installed", language, name)); }
            internal HelpMaterialSet Materials(string language, bool known, bool canAct)
            {
                string title = known ? ModText.Get("portal.partRelics", language, name, Found) : name;
                return new HelpMaterialSet(title, relicNames, canAct);
            }
        }

        internal static void Describe(QuestHelp help, IGameSnapshotView s, List<HelpRouteStep> history)
        {
            string lang = s.Language;
            // A completed journal entry outlives the materials spent on the pedestal.
            var observed = help.Completed ? PortalParts.Both : s.InstalledPortalParts;
            var installed = observed.GetValueOrDefault();
            var emitter = new Part(s, (installed & PortalParts.Emitter) != 0, "emitter", EmitterRelics);
            var barrel = new Part(s, (installed & PortalParts.Barrel) != 0, "barrel", BarrelRelics);
            bool done = installed == PortalParts.Both;
            bool build = emitter.Ready || barrel.Ready;
            bool withdraw = !build && (emitter.InStores || barrel.InStores);
            int found = emitter.Found + barrel.Found;

            string next;
            if (done) next = "built";
            else if (!observed.HasValue) next = "inspect";
            else if (build) next = emitter.Ready && barrel.Ready ? "buildBoth" : emitter.Ready ? "buildEmitter" : "buildBarrel";
            else if (withdraw) next = emitter.InStores && barrel.InStores ? "fetchBoth" : emitter.InStores ? "fetchEmitter" : "fetchBarrel";
            else if (emitter.Installed) next = "collectBarrel";
            else if (barrel.Installed) next = "collectEmitter";
            else next = "collect";
            string action = ModText.Get("portal." + next, lang);
            if (!help.Completed)
            {
                help.JournalAction = action;
                if (done) help.Progress = action;
            }
            help.IndependentRouteSteps = true;
            var materials = new List<HelpMaterialSet>();
            foreach (var part in new[] { emitter, barrel })
            {
                if (part.Installed) history.Add(part.InstalledStep(lang));
                else
                {
                    bool canAct = observed.HasValue && (build ? part.Ready : withdraw && part.InStores);
                    materials.Add(part.Materials(lang, observed.HasValue, canAct));
                }
            }
            help.MaterialSets = materials.AsReadOnly();
            if (materials.Count > 0)
                help.MaterialsSummary = observed.HasValue ? ModText.Get("portal.relicCount", lang, found)
                    : ModText.Get("portal.showParts", lang);
            if (history.Count > 0) help.RouteSummary = ModText.Get("portal.installedParts", lang, history.Count);
            if (observed.HasValue && !done && !build)
                help.AssemblyHint = ModText.Get("portal.assembly", lang);
        }
    }
}
