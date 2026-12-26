using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Quests
{
    internal sealed class QuestReserveOption
    {
        internal string TaskKey, Title, Item;
        internal int Ingredient, Amount;
    }

    public sealed class QuestGuideService
    {
        public sealed class Guide
        {
            public string id, title, next, deliver, location, source;
            public bool directMaterials;
            public int weekday = -1;
            public string[] steps;
            public string[] notes = new string[0], conditions = new string[0], variants = new string[0];
            public Dictionary<string, int> needs = new Dictionary<string, int>();
        }
        readonly Dictionary<string, Guide> russian = GuideKnowledge.Create("ru"), english = GuideKnowledge.Create("en");
        readonly QuestHelpService help;
        string referenceLanguage;
        Dictionary<string, Guide> translatedGuides;
        // Retained for reference-route tools; runtime consumers request the game locale.
        public Dictionary<string, Guide> Guides { get { return russian; } }
        public QuestGuideService(Func<string, string> name, IRecipeLookup index = null, Func<string, string> stationName = null,
            Func<string, string> dialogueText = null)
        {
            help = new QuestHelpService(index ?? new RecipeIndex(), name, stationName ?? name, dialogueText);
        }
        public Guide Reference(string id, string language)
        {
            Guide result;
            var guides = ModText.IsRussian(language) ? russian : english;
            if (ModText.HasPack(language))
            {
                if (translatedGuides == null || referenceLanguage != language)
                {
                    translatedGuides = GuideKnowledge.Create(language);
                    referenceLanguage = language;
                }
                guides = translatedGuides;
            }
            return guides.TryGetValue(id, out result) ? result : null;
        }
        public QuestHelp Describe(TaskInfo task, IGameSnapshotView s, string method = null)
        {
            return help.Describe(task, s, Reference(task.id, s.Language), method);
        }
        public List<ItemAmount> GoalRequirements(TaskInfo task, IGameSnapshotView s)
        {
            var result = new List<ItemAmount>();
            if (task == null || task.state != "Visible" || IsComplete(task, s)) return result;
            if (IsGerryQuest(task) && GerryJournalStage(s) != 1) return result;
            var definition = QuestKnowledge.Find(task.id);
            if (definition != null && definition.Kind == QuestHelpKind.Delivery)
                result.AddRange(definition.Methods[0].Items.Select(i => new ItemAmount { id = i.Id, count = i.Count }));
            else
            {
                var needs = DirectRequirements(task, s, Reference(task.id, s.Language));
                result.AddRange(needs.Select(i => new ItemAmount { id = i.Id, count = i.Count }));
            }
            return result;
        }

        internal IEnumerable<QuestReserveOption> CraftReserveOptions(RecipeDefinition recipe, IGameSnapshotView snapshot)
        {
            foreach (var task in JournalTasks(snapshot))
            {
                foreach (var need in GoalRequirements(task, snapshot))
                {
                    int ingredient = recipe.needs.FindIndex(part => part.id == need.id);
                    if (ingredient < 0 || need.count <= 0) continue;
                    yield return new QuestReserveOption { TaskKey = CardKey(task), Title = TrackedTaskTitle(task, snapshot),
                        Item = need.id, Ingredient = ingredient, Amount = need.count };
                }
            }
        }

        internal ItemAmount[] ActiveMaterialTargets(string key, IGameSnapshotView snapshot)
        {
            var task = CardTask(key, snapshot);
            if (task == null || !IsBrowsable(task, snapshot)) return new ItemAmount[0];
            return GoalRequirements(task, snapshot).Where(item => !string.IsNullOrEmpty(item.id) && item.count > 0)
                .GroupBy(item => item.id, StringComparer.Ordinal)
                .Select(group => new ItemAmount { id = group.Key, count = group.Sum(item => item.count) }).ToArray();
        }
        public Dictionary<string, int> CurrentTaskNeeds(TaskInfo task, IGameSnapshotView s)
        {
            var definition = QuestKnowledge.Find(task.id);
            if (definition != null && definition.Kind == QuestHelpKind.Delivery)
            {
                var needs = definition.Methods[0].Items;
                var missing = needs.FirstOrDefault(i => Backpack(s, i.Id) < i.Count);
                return missing == null ? needs.ToDictionary(i => i.Id, i => i.Count)
                    : new Dictionary<string, int> { { missing.Id, missing.Count } };
            }
            var guide = Reference(task.id, s.Language);
            return DirectRequirements(task, s, guide).ToDictionary(i => i.Id, i => i.Count);
        }
        internal static IEnumerable<QuestItem> DirectRequirements(TaskInfo task, IGameSnapshotView s, Guide guide)
        {
            if (task.state != "Visible" && task.state != null || Complete(task, s)) return Enumerable.Empty<QuestItem>();
            var audited = QuestScenarioData.Deliveries.Where(delivery => delivery.TaskId == task.id).ToArray();
            if (task.npc != null && audited.Length > 0)
                return audited.Where(delivery => delivery.Matches(task) && delivery.IsPending(s)).Select(delivery => delivery.Item);
            return guide != null && guide.directMaterials
                ? guide.needs.Select(i => new QuestItem(i.Key, i.Value)) : Enumerable.Empty<QuestItem>();
        }
        public string CurrentTaskTitle(TaskInfo task, IGameSnapshotView s)
        {
            // The card may give the current dialogue objective a more specific name.
            if (task.state == "Visible" && DialogueKnowledge.Find(task) != null)
                return Describe(task, s).Goal;
            return JournalTitle(task, Reference(task.id, s.Language), s.Language);
        }
        internal string TrackedTaskTitle(TaskInfo task, IGameSnapshotView s)
        {
            if (task != null)
            {
                string title = CurrentTaskTitle(task, s);
                if (!string.IsNullOrWhiteSpace(title) && title != task.id && title != CardKey(task) &&
                    title != "task_" + task.id && title != "qt_" + task.id)
                    return title;
            }
            return ModText.Get("goals.trackedQuest", s.Language);
        }
        internal static string JournalTitle(TaskInfo task, Guide guide, string language)
        {
            return DialogueKnowledge.InterviewTitle(task, language) ?? Objective(task, guide);
        }
        internal bool MatchesSearch(TaskInfo task, IGameSnapshotView s, string owner, string query)
        {
            return (CurrentTaskTitle(task, s) + " " + owner).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                task.text != null && task.text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }
        internal static string Objective(TaskInfo task, Guide guide)
        {
            return string.IsNullOrWhiteSpace(task.text) || task.text == "task_" + task.id
                ? guide == null ? task.id : guide.title : task.text;
        }
        internal static string SystemObjective(string id, string language, Func<string, string> gameText)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string nativeKey = "qt_" + id;
            string translated = gameText(nativeKey);
            if (!string.IsNullOrWhiteSpace(translated) && translated != nativeKey) return translated;
            string tutorial = "quests.tutorial." + id;
            return ModText.Contains(tutorial) ? ModText.Get(tutorial, language) : null;
        }
        public ActionAssessment Assess(TaskInfo task, IGameSnapshotView s, string method = null)
        {
            var card = Describe(task, s, method);
            var guide = card.Reference;
            bool observed = QuestKnowledge.Find(task.id) != null || DirectRequirements(task, s, guide).Any();
            return new ActionAssessment { taskId = task.id, completed = card.Completed, materialsReady = card.MaterialsReady,
                evidence = ModText.Get(card.Completed ? "help.complete" : observed ? "assessment.observed" : "assessment.reference", s.Language),
                readiness = ModText.Get(card.Completed ? "help.complete" : card.GoalReached ? "assessment.targetReached"
                    : card.MaterialsReady ? "assessment.ready" : "help.preparation", s.Language),
                reason = card.GoalReached || card.MaterialsReady ? card.Message ?? "" : "",
                weekdayHint = guide != null && guide.weekday >= 0 ? CalendarKnowledge.Day(guide.weekday, s.Language) : null };
        }
        internal static bool Complete(TaskInfo task, IGameSnapshotView s)
        {
            return task.state == "Complete" || (task.npc == null ? Complete(task.id, s) :
                s.Tasks.Any(t => t.id == task.id && t.npc == task.npc && t.state == "Complete"));
        }
        internal static bool Complete(string id, IGameSnapshotView s, string owner = null)
        {
            if (owner == null)
            {
                var task = ResolveCard(id, s);
                return task != null && task.state == "Complete";
            }
            return s.Tasks.Any(t => t.id == id && t.npc == owner && t.state == "Complete");
        }
        public bool IsActive(TaskInfo task, IGameSnapshotView s) { return task.state == "Visible" && !Complete(task, s); }
        public bool IsComplete(TaskInfo task, IGameSnapshotView s) { return Complete(task, s); }
        static IEnumerable<TaskInfo> CanonicalTasks(IGameSnapshotView s)
        {
            return s.Tasks.Where(Confirmed).GroupBy(t => new { t.npc, t.id }).Select(group => group
                .OrderByDescending(t => t.state == "Complete")
                .ThenByDescending(t => !string.IsNullOrWhiteSpace(t.text)).First());
        }
        static bool Confirmed(TaskInfo t)
        {
            return t != null && !string.IsNullOrEmpty(t.id) && (t.state == "Visible" || t.state == "Complete") &&
                (DialogueKnowledge.Find(t.id) == null || DialogueKnowledge.Find(t) != null ||
                    !string.IsNullOrWhiteSpace(t.text));
        }
        // Older preferences contain bare IDs. New links retain the actual journal owner.
        public static string CardKey(TaskInfo task)
        { return string.IsNullOrEmpty(task.npc) ? task.id : task.npc + "/" + task.id; }
        public static string TaskId(string key)
        { return key == null ? null : key.Substring(key.IndexOf('/') + 1); }
        public static string Character(TaskInfo task)
        {
            var definition = DialogueKnowledge.Find(task);
            if (definition != null && definition.Task == DialogueKnowledge.GerryTask)
                return DialogueKnowledge.GerryFollowUp.Npc;
            return task.npc == "player" ? null :
                task.npc == "talking_skull" ? DialogueKnowledge.GerryFollowUp.Npc : task.npc;
        }
        internal static string FinderCharacter(TaskInfo task, string recipient)
        {
            if (IsFinderCharacter(recipient)) return recipient;
            if (IsFinderCharacter(task.targetCharacter)) return task.targetCharacter;
            string owner = Character(task);
            return IsFinderCharacter(owner) ? owner : null;
        }
        internal static string SystemTargetCharacter(string tag, string objectId)
        {
            // Among the tutorial arrows, only these two tags identify people. The others point to scenery.
            if (tag == "talking_skull" || tag == "donkey") return tag;
            return IsFinderCharacter(objectId) && objectId.StartsWith("npc_", StringComparison.Ordinal) ? objectId : null;
        }
        internal static bool IsFinderCharacter(string id)
        {
            // The journal can assign tasks to the player, the royal mailbox and the egg stand.
            return !string.IsNullOrEmpty(id) && id != "player" && id != "npc_royal_box" && id != "egg_seller" &&
                id != "body_spawn" && id != "body_spawn_o" && !id.StartsWith("vendor_refugee_", StringComparison.Ordinal);
        }
        internal static bool IsGerryQuest(TaskInfo task)
        {
            var definition = DialogueKnowledge.Find(task);
            return definition != null && definition.Task == DialogueKnowledge.GerryTask ||
                task.npc == null && (task.id == QuestKnowledge.Gerry || task.id == QuestKnowledge.GerryFollowUp);
        }
        static TaskInfo ResolveTask(string key, IGameSnapshotView s)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string id = TaskId(key);
            return CanonicalTasks(s).Where(t => t.id == id && (id == key || CardKey(t) == key))
                .OrderByDescending(t => DialogueKnowledge.Find(t) != null)
                .ThenBy(t => t.npc, StringComparer.Ordinal).FirstOrDefault();
        }
        public IEnumerable<TaskInfo> JournalTasks(IGameSnapshotView s)
        { return CanonicalTasks(s).Where(t => IsBrowsable(t, s)); }
        internal List<TaskInfo> CharacterTasks(string character, IGameSnapshotView s)
        {
            return JournalTasks(s).Where(t => Character(t) == character)
                .OrderBy(t => CurrentTaskTitle(t, s), StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        public TaskInfo CardTask(string key, IGameSnapshotView s)
        { return ResolveCard(key, s); }
        static TaskInfo ResolveCard(string key, IGameSnapshotView s)
        {
            var entry = ResolveTask(key, s);
            if (entry == null) return null;
            var dialogue = DialogueKnowledge.Find(entry);
            return dialogue != null && !dialogue.Task.Matches(entry)
                ? ResolveTask(dialogue.Task.Npc + "/" + dialogue.Task.Id, s) ?? entry : entry;
        }
        public bool SameCard(string first, string second, IGameSnapshotView s)
        {
            if (first == second) return true;
            if (s == null || first == null || second == null) return false;
            var a = CardTask(first, s);
            var b = CardTask(second, s);
            return a != null && b != null && a.npc == b.npc && a.id == b.id;
        }
        public bool IsBrowsable(TaskInfo task, IGameSnapshotView s)
        {
            if (!Confirmed(task)) return false;
            var dialogue = DialogueKnowledge.Find(task);
            if (dialogue == null || dialogue.Task.Matches(task)) return true;
            // For aliases, keep one list entry if the chain's primary objective exists.
            return !s.Tasks.Any(t => Confirmed(t) && dialogue.Task.Matches(t));
        }
        public static int GerryJournalStage(IGameSnapshotView snapshot)
        {
            var stage = DialogueKnowledge.Find(QuestKnowledge.Gerry).ResolveStage(snapshot);
            switch (stage.Id)
            {
                case "gerry.finished":
                case "gerry.handInStarted": return 2;
                case "gerry.materials": return 1;
                default: return 0;
            }
        }
        public string NextAction(Guide guide, IGameSnapshotView s)
        {
            if (QuestKnowledge.Find(guide.id) != null)
                return Describe(CardTask(guide.id, s) ?? new TaskInfo { id = guide.id, state = "Visible" }, s).Summary;
            // Optional historical routes remain conditional reference material.
            var localized = Reference(guide.id, s.Language) ?? guide;
            if (guide.needs.Count > 0 && guide.needs.All(n => Backpack(s, n.Key) >= n.Value) && !string.IsNullOrEmpty(localized.deliver))
                return "◇ " + ModText.Get("assessment.ready", s.Language) + ": " + localized.deliver;
            return localized.next;
        }
        public ActionInfo Export(TaskInfo task, IGameSnapshotView s, string method = null)
        {
            var card = Describe(task, s, method);
            var reference = card.Reference;
            if (card.Source == null) return null;
            return new ActionInfo { task = task.id, title = Objective(task, reference), gameText = task.text, owner = task.npc,
                next = string.IsNullOrEmpty(card.Summary) && reference != null ? NextAction(reference, s) : card.Summary,
                steps = reference == null ? new string[0] : reference.steps,
                conditions = reference == null ? new string[0] : reference.conditions,
                notes = reference == null ? new string[0] : reference.notes,
                variants = reference == null ? new string[0] : reference.variants,
                source = card.Source, progress = Progress(task, s), assessment = Assess(task, s, method) };
        }
        IGameSnapshotView preparedSnapshot;
        KeeperQuestProgress.Result preparedGerry;
        public void Prepare(IGameSnapshotView snapshot)
        {
            preparedSnapshot = snapshot;
            preparedGerry = Progress(new TaskInfo { id = QuestKnowledge.Gerry }, snapshot);
        }
        public int Backpack(IGameSnapshotView s, string item) { return ItemAvailability.Count(s.Inventory, item); }
        public KeeperQuestProgress.Result Progress(TaskInfo task, IGameSnapshotView s)
        {
            var definition = QuestKnowledge.Find(task.id);
            if (definition == null || definition.Kind != QuestHelpKind.Delivery) return null;
            return KeeperQuestProgress.Preparation(definition.Methods[0].Items.Select(i => Backpack(s, i.Id) >= i.Count),
                string.IsNullOrEmpty(task.npc) ? Complete(task.id, s) : Complete(task, s));
        }
        public KeeperQuestProgress.Result GerryProgress(IGameSnapshotView s)
        {
            return s == preparedSnapshot ? preparedGerry : Progress(new TaskInfo { id = QuestKnowledge.Gerry }, s);
        }
    }
}
