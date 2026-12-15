using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Quests
{
    internal sealed class DialogueTask
    {
        internal readonly string Npc, Id;
        internal DialogueTask(string npc, string id)
        { Npc = npc; Id = id; }
        internal bool Matches(TaskInfo task) { return task.npc == Npc && task.id == Id; }
    }

    internal sealed class DialogueTaskState
    {
        readonly DialogueTask task;
        readonly string state;
        internal DialogueTaskState(string npc, string id, string state)
        { task = new DialogueTask(npc, id); this.state = state; }
        internal bool Matches(IGameSnapshotView snapshot)
        { return snapshot.Tasks.Any(t => task.Matches(t) && t.state == state); }
    }

    internal sealed class DialogueExcerpt
    {
        readonly string id, titleKey;
        readonly DialogueLine[] lines;
        internal DialogueExcerpt(string id, string titleKey, IEnumerable<DialogueLine> lines)
        { this.id = id; this.titleKey = titleKey; this.lines = lines.ToArray(); }
        internal DialogueBlock Localize(string language, Func<string, string> localize, bool includesScript = false)
        {
            var localized = lines.Select(line => line.Resolve(localize)).ToArray();
            return new DialogueBlock(id, ModText.Get(titleKey, language),
                localized.Any(line => line == null) ? new DialogueLine[0] : localized, includesScript);
        }
    }

    internal sealed class DialogueAction
    {
        internal readonly string Text, ItemFact, Goal, Place, MapCharacter, MapLandmark;
        internal readonly HelpLink Link;
        internal readonly bool DirectsStep;
        internal DialogueAction(string text, string itemFact = null, HelpLink link = null, string goal = null,
            string place = null, string mapCharacter = null, string mapLandmark = null, bool directsStep = false)
        {
            DirectsStep = directsStep;
            Text = text; ItemFact = itemFact; Link = link; Goal = goal; Place = place;
            MapCharacter = mapCharacter; MapLandmark = mapLandmark;
        }
    }

    internal sealed class DialogueStage
    {
        internal readonly string Id, TopicKey;
        internal readonly bool HasSummary;
        internal readonly DialogueExcerpt[] Past, Current;
        internal readonly Func<IGameSnapshotView, DialogueAction> Action;
        readonly DialogueTaskState evidence;
        readonly Func<IGameSnapshotView, bool> additionalEvidence;

        internal DialogueStage(string id, DialogueTaskState evidence, DialogueExcerpt[] past = null,
            DialogueExcerpt[] current = null, Func<IGameSnapshotView, DialogueAction> action = null,
            bool hasSummary = true, Func<IGameSnapshotView, bool> additionalEvidence = null, string topicKey = null)
        {
            Id = id; this.evidence = evidence; HasSummary = hasSummary;
            Past = past ?? new DialogueExcerpt[0]; Current = current ?? new DialogueExcerpt[0]; Action = action;
            this.additionalEvidence = additionalEvidence; TopicKey = topicKey;
        }
        internal bool Matches(IGameSnapshotView snapshot)
        {
            return (evidence == null || evidence.Matches(snapshot)) &&
                (additionalEvidence == null || additionalEvidence(snapshot));
        }
    }

    internal sealed class DialogueDefinition
    {
        internal readonly DialogueTask Task;
        internal readonly DialogueTask[] Aliases;
        internal readonly DialogueStage[] Stages;
        internal DialogueDefinition(DialogueTask task, params DialogueStage[] stages)
            : this(task, new DialogueTask[0], stages) { }
        internal DialogueDefinition(DialogueTask task, DialogueTask[] aliases, params DialogueStage[] stages)
        { Task = task; Aliases = aliases; Stages = stages; }
        internal bool Includes(TaskInfo task) { return Task.Matches(task) || Aliases.Any(t => t.Matches(task)); }
        internal DialogueStage ResolveStage(IGameSnapshotView snapshot)
        { return Stages.FirstOrDefault(stage => stage.Matches(snapshot)); }

        // Each excerpt requires its own journal marker. Lines written after
        // a marker do not prove that a conversation reached its end.
        internal static DialogueDefinition GameScenario(string npc, string id, DialogueLine[] history,
            DialogueLine[] issued, string topic)
        {
            var task = new DialogueTask(npc, id);
            if (npc == "npc_merchant" && id == "merchant_curse")
                return MerchantCurseDialogue.Create(task, issued, history);
            Func<IGameSnapshotView, DialogueAction> activeAction = null;
            if (npc == "npc_euric" && id == "dlc_souls_s2_1")
                activeAction = DialogueKnowledge.KeyDeliveryAction;
            return new DialogueDefinition(task,
                new DialogueStage("catalog.completed", new DialogueTaskState(npc, id, "Complete"),
                    past: Excerpt("completion", history), hasSummary: false),
                new DialogueStage("catalog.visible", new DialogueTaskState(npc, id, "Visible"),
                    past: Excerpt("issue", issued), action: activeAction, hasSummary: false, topicKey: topic),
                new DialogueStage("catalog.unknown", null, hasSummary: false));
        }
        static DialogueExcerpt[] Excerpt(string id, DialogueLine[] lines)
        {
            return lines == null ? null : new[] { new DialogueExcerpt("catalog." + id, "dialogue.catalog." + id, lines) };
        }
    }

    internal static class DialogueKnowledge
    {
        internal static readonly DialogueTask GerryTask = new DialogueTask("player", QuestKnowledge.Gerry);
        internal static readonly DialogueTask GerryFollowUp = new DialogueTask("crafting_skull_3", QuestKnowledge.GerryFollowUp);
        internal const string MorgueLandmark = "map container/morgue_group";
        static readonly DialogueTask ChainInterview = new DialogueTask("npc_mrs chain", "s_ev_6_chain_vampire");
        static readonly DialogueTask FarmerInterview = new DialogueTask("npc_farmers son", "s_ev_6_fs_vampire");
        static readonly DialogueTask RoseInterview = new DialogueTask("npc_shepherds_wife", "s_ev_6_rose_vampire");
        static readonly DialogueTask HoradricInvestigation = new DialogueTask("npc_tavern owner", "s_ev_5_find_the_vampire");
        static readonly DialogueTask HoradricApology = new DialogueTask("npc_tavern owner", "s_ev_7_1_say_sorry");
        static readonly DialogueTask ChainExplanations = new DialogueTask("npc_mrs chain", "s_ev_7_1_explanations");
        static readonly DialogueTask HoradricHandIn = new DialogueTask("npc_tavern owner", "s_ev_13_lie");
        static readonly DialogueTask AstrologerLead = new DialogueTask("npc_astrologer", "s_ev_7_1_astrologer");
        static readonly DialogueDefinition[] specialized =
        {
            Gerry(), Rose(),
            VerifiedConversation(ChainInterview, "chain", VampireDialogueData.ChainAnswer, VampireDialogueData.ChainSpeech,
                s => HasJournalEvidence(HoradricApology, s), s => InterviewAction("chain", ChainInterview.Npc, s.Language)),
            VerifiedConversation(FarmerInterview, "farmer", VampireDialogueData.FarmerAnswer, VampireDialogueData.FarmerSpeech,
                null, s => InterviewAction("farmer", FarmerInterview.Npc, s.Language)),
            VerifiedConversation(HoradricInvestigation, "horadric", VampireDialogueData.HoradricAnswer,
                VampireDialogueData.HoradricSpeech, s => new DialogueTaskState(HoradricHandIn.Npc,
                    HoradricHandIn.Id, "Complete").Matches(s), InvestigationAction),
            VerifiedConversation(HoradricApology, "apology", VampireDialogueData.ApologyAnswer, VampireDialogueData.ApologySpeech,
                s => HasJournalEvidence(ChainExplanations, s), s => InterviewAction("apology", HoradricApology.Npc, s.Language)),
            VerifiedConversation(ChainExplanations, "explanations", VampireDialogueData.ExplanationsAnswer,
                VampireDialogueData.ExplanationsSpeech, s => HasJournalEvidence(AstrologerLead, s),
                s => InterviewAction("explanations", ChainExplanations.Npc, s.Language))
        };
        static readonly Dictionary<string, DialogueDefinition[]> definitions = specialized.Concat(QuestScenarioData.Definitions)
            .SelectMany(definition => new[] { definition.Task }.Concat(definition.Aliases)
                .Select(task => new { task.Id, Definition = definition }))
            .GroupBy(entry => entry.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Definition).ToArray(), StringComparer.Ordinal);

        internal static DialogueDefinition Find(string id)
        {
            DialogueDefinition[] entries;
            return id != null && definitions.TryGetValue(id, out entries) ? entries[0] : null;
        }
        internal static DialogueDefinition Find(TaskInfo task)
        {
            DialogueDefinition[] entries;
            return task != null && task.id != null && definitions.TryGetValue(task.id, out entries)
                ? entries.FirstOrDefault(entry => entry.Includes(task)) : null;
        }
        internal static string SpeakerName(string speaker, string language, Func<string, string> fallback)
        {
            string key = "dialogue.speaker." + speaker;
            return ModText.Contains(key) ? ModText.Get(key, language) : fallback(speaker);
        }
        internal static string InterviewTitle(TaskInfo task, string language)
        {
            if (RoseInterview.Matches(task)) return ModText.Get("dialogue.rose.goal", language);
            if (ChainInterview.Matches(task)) return ModText.Get("dialogue.chain.goal", language);
            if (FarmerInterview.Matches(task)) return ModText.Get("dialogue.farmer.goal", language);
            return null;
        }

        static DialogueDefinition Rose()
        {
            var task = RoseInterview;
            var answer = new DialogueExcerpt("rose.conversation", "dialogue.rose.conversation", RoseDialogueData.Answer);
            var conversation = new DialogueExcerpt("rose.conversation", "dialogue.rose.conversation", RoseDialogueData.Conversation);
            // The task completes after selecting the answer, before the first spoken line.
            return new DialogueDefinition(task,
                new DialogueStage("rose.selected", new DialogueTaskState(task.Npc, task.Id, "Complete"),
                    past: new[] { answer }, current: new[] { conversation }, hasSummary: false),
                new DialogueStage("rose.beforeTalk", new DialogueTaskState(task.Npc, task.Id, "Visible"),
                    action: s => new DialogueAction(ModText.Get("guide.s_ev_6_rose_vampire.4", s.Language),
                        goal: ModText.Get("dialogue.rose.goal", s.Language),
                        place: ModText.Get("dialogue.rose.place", s.Language), mapCharacter: task.Npc),
                    hasSummary: false),
                new DialogueStage("rose.unknown", null));
        }

        static bool HasJournalEvidence(DialogueTask task, IGameSnapshotView s)
        {
            return s.Tasks.Any(t => task.Matches(t) && (t.state == "Visible" || t.state == "Complete"));
        }
        static DialogueDefinition VerifiedConversation(DialogueTask task, string id, DialogueLine[] answer,
            DialogueLine[] speech, Func<IGameSnapshotView, bool> spoken, Func<IGameSnapshotView, DialogueAction> active)
        {
            var title = "dialogue." + id + ".conversation";
            var option = new DialogueExcerpt(id + ".conversation", title, answer);
            var lines = new DialogueExcerpt(id + ".conversation", title, speech);
            var complete = new DialogueTaskState(task.Npc, task.Id, "Complete");
            var visible = new DialogueTaskState(task.Npc, task.Id, "Visible");
            var stages = new List<DialogueStage>();
            if (spoken != null)
                stages.Add(new DialogueStage(id + ".finished", complete, past: new[] { option, lines },
                    hasSummary: false, additionalEvidence: spoken));
            stages.Add(new DialogueStage(id + ".selected", complete, past: new[] { option }, current: new[] { lines }, hasSummary: false));
            stages.Add(new DialogueStage(id + ".open", visible, action: active, hasSummary: false));
            stages.Add(new DialogueStage(id + ".unknown", null, hasSummary: false));
            return new DialogueDefinition(task, stages.ToArray());
        }
        static DialogueAction InterviewAction(string id, string character, string language)
        {
            string goal = ModText.Get("dialogue." + id + ".goal", language);
            string place = ModText.Get("dialogue." + id + ".place", language);
            return new DialogueAction(goal, goal: goal, place: place, mapCharacter: character);
        }
        static DialogueAction InvestigationAction(IGameSnapshotView s)
        {
            var lang = s.Language;
            if (new DialogueTaskState(HoradricHandIn.Npc, HoradricHandIn.Id, "Visible").Matches(s))
                return new DialogueAction(ModText.Get("dialogue.horadric.handIn", lang),
                    place: ModText.Get("dialogue.apology.place", lang), mapCharacter: HoradricHandIn.Npc);
            var leads = new[] { ChainInterview, FarmerInterview, RoseInterview }
                .Where(task => new DialogueTaskState(task.Npc, task.Id, "Visible").Matches(s) &&
                    !new DialogueTaskState(task.Npc, task.Id, "Complete").Matches(s))
                .Select(task => ModText.Get("dialogue.speaker." + task.Npc, lang)).ToArray();
            return leads.Length == 0 ? null :
                new DialogueAction(ModText.Get("dialogue.horadric.leads", lang, string.Join(", ", leads)));
        }

        static DialogueDefinition Gerry()
        {
            var intro = new DialogueExcerpt("gerry.intro", "dialogue.intro",
                GerryDialogueData.Intro.Where(l => GerryDialogueData.IntroBefore.Contains(l.NodeId)));
            var wash = new DialogueExcerpt("gerry.wash", "dialogue.wash",
                GerryDialogueData.Wash.Where(l => GerryDialogueData.WashBefore.Contains(l.NodeId)));
            // Completing s2 proves the answer. The subsequent lines stay current until s1 completes.
            var washAnswer = new DialogueExcerpt("gerry.wash", "dialogue.wash",
                GerryDialogueData.Wash.Where(l => GerryDialogueData.WashStartedBefore.Contains(l.NodeId)));
            var washCurrent = new DialogueExcerpt("gerry.wash", "dialogue.wash",
                GerryDialogueData.Wash.Where(l => !GerryDialogueData.WashStartedBefore.Contains(l.NodeId)));
            return new DialogueDefinition(GerryTask, new[] { GerryFollowUp },
                new DialogueStage("gerry.finished", new DialogueTaskState(GerryTask.Npc, GerryTask.Id, "Complete"),
                    past: new[] { intro, wash }),
                new DialogueStage("gerry.handInStarted", new DialogueTaskState(GerryFollowUp.Npc, GerryFollowUp.Id, "Complete"),
                    past: new[] { intro, washAnswer }, current: new[] { washCurrent },
                    action: s => new DialogueAction(ModText.Get("dialogue.finishTalk", s.Language))),
                new DialogueStage("gerry.materials", new DialogueTaskState(GerryFollowUp.Npc, GerryFollowUp.Id, "Visible"),
                    past: new[] { intro }),
                new DialogueStage("gerry.beforeTalk", new DialogueTaskState(GerryTask.Npc, GerryTask.Id, "Visible"),
                    action: s => new DialogueAction(ModText.Get("quests.gerryTalk", s.Language),
                        goal: ModText.Get("dialogue.gerry.goal", s.Language),
                        place: ModText.Get("dialogue.gerry.place", s.Language),
                        mapCharacter: GerryFollowUp.Npc, mapLandmark: MorgueLandmark),
                    hasSummary: false),
                new DialogueStage("gerry.unknown", null));
        }

        internal static DialogueAction KeyDeliveryAction(IGameSnapshotView snapshot)
        {
            const string key = "souls_zone_key";
            string language = snapshot.Language;
            int keys = ItemAvailability.Count(snapshot.Inventory, key);
            var storage = snapshot.Stores.FirstOrDefault(store => ItemAvailability.Count(store.items, key) > 0);
            string action = keys > 0
                ? "dialogue.takeToEuric" : storage != null ? "dialogue.collectKey" : "dialogue.findKey";
            var link = keys == 0 && storage != null
                ? new HelpLink(HelpLinkKind.Storage, ModText.Get("help.stored", language, storage.zone, storage.name), key) : null;
            return new DialogueAction(ModText.Get(action, language), ModText.Get("dialogue.keyOwned", language, keys), link,
                mapCharacter: keys > 0 ? "npc_euric" : null);
        }
    }
}
