using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Quests
{
    public sealed class DialogueLine
    {
        public readonly string NodeId, TextKey, Speaker, Kind;
        public readonly bool IsMenuTopic;
        readonly string russian, english;
        readonly string displayRussian, displayEnglish;
        public DialogueLine(string nodeId, string textKey, string speaker, string kind, bool isMenuTopic = false)
        {
            NodeId = nodeId; TextKey = textKey; Speaker = speaker; Kind = kind; IsMenuTopic = isMenuTopic;
        }
        public DialogueLine(string nodeId, string textKey, string speaker, string kind, string ru, string en,
            bool isMenuTopic = false)
            : this(nodeId, textKey, speaker, kind, isMenuTopic)
        {
            russian = ru; english = en;
            displayRussian = FormatEmphasis(ru); displayEnglish = FormatEmphasis(en);
        }
        bool UsesTranslatedSummary(string language)
        {
            return russian != null && Kind == "summary" && ModText.HasPack(language) && ModText.Contains(TextKey);
        }
        public string Text(string language)
        {
            if (UsesTranslatedSummary(language)) return ModText.Get(TextKey, language);
            return ModText.IsRussian(language) ? russian : english;
        }
        public string DisplayText(string language)
        {
            if (UsesTranslatedSummary(language)) return FormatEmphasis(ModText.Get(TextKey, language));
            return ModText.IsRussian(language) ? displayRussian : displayEnglish;
        }
        internal DialogueLine Resolve(System.Func<string, string> localize)
        {
            if (russian != null) return this;
            if (Kind == "summary")
                return new DialogueLine(NodeId, TextKey, Speaker, Kind, ModText.Get(TextKey, "ru"), ModText.Get(TextKey, "en"));
            if (localize == null) return null;
            string text = localize(TextKey);
            return string.IsNullOrWhiteSpace(text) || text.Trim() == TextKey.Trim() ? null :
                new DialogueLine(NodeId, TextKey, Speaker, Kind, text, text, IsMenuTopic);
        }

        // Keep the game’s copper emphasis readable on the notebook’s dark panels.
        internal static string FormatEmphasis(string text, bool rich = true)
        {
            return string.IsNullOrEmpty(text) || text.IndexOf('<') < 0 ? text :
                Regex.Replace(text, @"<([^<>\r\n]+)>", rich ? "<color=#E09455>$1</color>" : "$1");
        }
    }
    public sealed class DialogueBlock
    {
        public readonly string Id, Title;
        public readonly bool IncludesScript;
        public readonly ReadOnlyCollection<DialogueLine> Lines;
        public readonly ReadOnlyCollection<DialogueGroup> Groups;
        public DialogueBlock(string id, string title, IEnumerable<DialogueLine> lines, bool includesScript = false)
        {
            Id = id; Title = title; Lines = lines.ToList().AsReadOnly();
            IncludesScript = includesScript;
            Groups = DialogueGroup.Build(Lines.Where(line => !line.IsMenuTopic));
        }
    }
    public sealed class DialogueGroup
    {
        public readonly string Speaker, Kind;
        public readonly ReadOnlyCollection<DialogueLine> Lines;
        DialogueGroup(string speaker, string kind, List<DialogueLine> lines)
        { Speaker = speaker; Kind = kind; Lines = lines.AsReadOnly(); }
        public static ReadOnlyCollection<DialogueGroup> Build(IEnumerable<DialogueLine> lines)
        {
            var groups = new List<DialogueGroup>();
            var pending = new List<DialogueLine>();
            foreach (var line in lines)
            {
                if (pending.Count > 0 && (pending[0].Speaker != line.Speaker || pending[0].Kind != line.Kind || line.Kind == "answer"))
                { groups.Add(new DialogueGroup(pending[0].Speaker, pending[0].Kind, pending)); pending = new List<DialogueLine>(); }
                pending.Add(line);
            }
            if (pending.Count > 0) groups.Add(new DialogueGroup(pending[0].Speaker, pending[0].Kind, pending));
            return groups.AsReadOnly();
        }
    }
    // Rebuilt from the current game snapshot. No seen/read flags or occurrences.
    public sealed class QuestDialogueJournal
    {
        public readonly string StageId, Summary, CurrentAction, DisplayAction, ItemFact, Goal, Place, MapCharacter, MapLandmark;
        public readonly HelpLink CurrentActionLink;
        public readonly bool DirectsStep;
        public readonly ReadOnlyCollection<DialogueBlock> Past, Current, Conversations;
        QuestDialogueJournal(string stage, string summary, DialogueAction action, List<DialogueBlock> past,
            List<DialogueBlock> current)
        {
            StageId = stage; Summary = summary;
            if (action != null)
            {
                DirectsStep = action.DirectsStep;
                CurrentAction = DialogueLine.FormatEmphasis(action.Text, false);
                DisplayAction = DialogueLine.FormatEmphasis(action.Text);
                ItemFact = action.ItemFact; CurrentActionLink = action.Link;
                Goal = action.Goal; Place = action.Place;
                MapCharacter = action.MapCharacter; MapLandmark = action.MapLandmark;
            }
            Past = past.AsReadOnly(); Current = current.AsReadOnly();
            // Keep the evidence split while presenting one transcript per conversation.
            Conversations = past.Concat(current).GroupBy(block => block.Id).Select(group =>
            {
                var first = group.First();
                return group.Count() == 1 ? first : new DialogueBlock(first.Id, first.Title,
                    group.SelectMany(block => block.Lines), group.Any(block => block.IncludesScript));
            }).Where(block => block.Groups.Count > 0).ToList().AsReadOnly();
        }

        public static bool Supports(string task) { return DialogueKnowledge.Find(task) != null; }

        public static QuestDialogueJournal Describe(string task, IGameSnapshotView snapshot)
        { return Describe(DialogueKnowledge.Find(task), snapshot); }

        internal static QuestDialogueJournal Describe(TaskInfo task, IGameSnapshotView snapshot,
            System.Func<string, string> localize = null)
        { return Describe(DialogueKnowledge.Find(task), snapshot, localize); }

        static QuestDialogueJournal Describe(DialogueDefinition definition, IGameSnapshotView snapshot,
            System.Func<string, string> localize = null)
        {
            if (definition == null) return null;
            var stage = definition.ResolveStage(snapshot);
            if (stage == null) return null;
            string language = snapshot.Language;
            var action = stage.Action == null ? null : stage.Action(snapshot);
            if (stage.TopicKey != null && snapshot.HasDialogueTopic(stage.TopicKey))
            {
                var topic = new DialogueLine(null, stage.TopicKey, "player", "answer", isMenuTopic: true).Resolve(localize);
                // The catalog verifies that this exact topic is offered by the task's actor.
                if (topic != null) action = new DialogueAction(ModText.Get("dialogue.catalog.topic", language, topic.Text(language)),
                    mapCharacter: definition.Task.Npc);
            }
            return new QuestDialogueJournal(stage.Id, stage.HasSummary ? ModText.Get("dialogue." + stage.Id, language) : null,
                action,
                stage.Past.Select(excerpt => excerpt.Localize(language, localize)).Where(block => block.Lines.Count > 0).ToList(),
                stage.Current.Select(excerpt => excerpt.Localize(language, localize, includesScript: true))
                    .Where(block => block.Lines.Count > 0).ToList());
        }
    }
}
