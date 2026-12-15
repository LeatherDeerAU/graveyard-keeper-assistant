using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Features.Quests
{
    public enum QuestHelpKind { Metric, Delivery, RecipeAccess }
    public enum QuestMetric { None, GraveyardQuality }
    public sealed class QuestItem
    {
        public readonly string Id, UseKey;
        public readonly int Count;
        public readonly ReadOnlyCollection<string> Recipes;
        public QuestItem(string id, int count = 1, string useKey = null, params string[] recipes)
        {
            Id = id; Count = count; UseKey = useKey;
            Recipes = Array.AsReadOnly(recipes);
        }
    }
    internal sealed class QuestDeliveryRequirement
    {
        readonly DialogueTask task;
        readonly string requiredTopic;
        internal string TaskId { get { return task.Id; } }
        internal bool IsStaged { get { return requiredTopic != null; } }
        internal readonly QuestItem Item;
        internal QuestDeliveryRequirement(string npc, string taskId, string item, int count, string requiredTopic = null)
        { task = new DialogueTask(npc, taskId); Item = new QuestItem(item, count); this.requiredTopic = requiredTopic; }
        internal bool Matches(TaskInfo entry) { return task.Matches(entry); }
        internal bool IsPending(IGameSnapshotView snapshot)
        { return requiredTopic == null || snapshot.HasDialogueTopic(requiredTopic); }
    }
    public sealed class QuestMethod
    {
        public readonly string Id, TitleKey;
        public readonly bool ObservedOnly;
        public readonly ReadOnlyCollection<QuestItem> Items;
        public QuestMethod(string id, string titleKey, bool observedOnly, params QuestItem[] items)
        {
            Id = id; TitleKey = titleKey; ObservedOnly = observedOnly; Items = Array.AsReadOnly(items);
        }
    }
    public sealed class QuestDefinition
    {
        public readonly string Id, Source, ReadyKey, ProgressKey;
        public readonly QuestHelpKind Kind;
        public readonly QuestMetric Metric;
        public readonly float Target;
        public readonly ReadOnlyCollection<QuestMethod> Methods;
        public readonly QuestItem AccessItem;
        public readonly string AccessReadyKey, AccessMissingKey;
        public QuestDefinition(string id, QuestHelpKind kind, string source, string readyKey,
            QuestMethod[] methods, float target = 0, string progressKey = null, QuestItem accessItem = null,
            string accessReadyKey = null, string accessMissingKey = null, QuestMetric metric = QuestMetric.None)
        {
            Id = id; Kind = kind; Source = source; ReadyKey = readyKey; Methods = Array.AsReadOnly(methods);
            Target = target; ProgressKey = progressKey; AccessItem = accessItem; AccessReadyKey = accessReadyKey;
            AccessMissingKey = accessMissingKey; Metric = metric;
        }
    }
    // Mappings and exceptional game knowledge only. No inventory branching or UI.
    public static class QuestKnowledge
    {
        public const string Graveyard = "bishop_5_qual", Meat = "horadric_stampedmeat",
            Gerry = "dlc_souls_s1", GerryFollowUp = "dlc_souls_s2";
        static readonly Dictionary<string, QuestDefinition> definitions = Create();
        static Dictionary<string, QuestDefinition> Create()
        {
            var data = new[] {
                new QuestDefinition(Graveyard, QuestHelpKind.Metric, "The_Graveyard", "help.ratingReached", new[] {
                    new QuestMethod("repair", "help.repairMethod", true,
                        new QuestItem("repair_wdn", 1, "help.repairUse"), new QuestItem("repair_stn", 1, "help.repairUse")),
                    new QuestMethod("fences", "help.fenceMethod", false,
                        new QuestItem("grave_bot_wd_1", 1, "help.fenceUse", "grave_bot_wd_1", "grave_bot_wd_1_2"))
                }, 5, "help.rating", metric: QuestMetric.GraveyardQuality),
                new QuestDefinition(Meat, QuestHelpKind.RecipeAccess, "Stamp", "meat.sell", new[] {
                    new QuestMethod("package", "help.preparation", false,
                        new QuestItem("packet_meat", 1, null, "stamped_meat", "stamped_meat_new"))
                }, accessItem: new QuestItem("stamp"), accessReadyKey: "meat.talk", accessMissingKey: "help.meatAccess"),
                new QuestDefinition(Gerry, QuestHelpKind.Delivery, "Old_rusty_key", "help.gerryReady", new[] {
                    new QuestMethod("deliver", "help.preparation", false,
                        new QuestItem("cup_beer:1"), new QuestItem("sand_river"))
                })
            };
            var result = new Dictionary<string, QuestDefinition>();
            foreach (var definition in data) result.Add(definition.Id, definition);
            return result;
        }
        public static IEnumerable<QuestDefinition> All { get { return definitions.Values; } }
        public static QuestDefinition Find(string id)
        {
            QuestDefinition value;
            return id != null && definitions.TryGetValue(id, out value) ? value : null;
        }
    }
}
