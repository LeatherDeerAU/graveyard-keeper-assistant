using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Quests
{
    public enum HelpLinkKind { Item, Technology, Storage }
    public sealed class HelpLink
    {
        public readonly HelpLinkKind Kind;
        public readonly string Label, Target, Recipe;
        public HelpLink(HelpLinkKind kind, string label, string target, string recipe = null)
        { Kind = kind; Label = label; Target = target; Recipe = recipe; }
    }
    public sealed class HelpItem
    {
        public readonly string Id, Title, Count, Detail, CompactCount;
        public readonly long Available, Required;
        public readonly ItemState State;
        public readonly HelpLink Page, Action;
        public HelpItem(string id, string title, string count, string detail, ItemState state, HelpLink page, HelpLink action,
            string compactCount = null, long available = 0, long required = 0)
        { Id = id; Title = title; Count = count; Detail = detail; State = state; Page = page; Action = action; CompactCount = compactCount; Available = available; Required = required; }
    }
    public sealed class HelpRouteStep
    {
        public readonly string Mark, Text;
        public readonly bool Current;
        public readonly string[] Details;
        public HelpRouteStep(string mark, string text, bool current = false, params string[] details)
        { Mark = mark; Text = text; Current = current; Details = details; }
    }
    public sealed class HelpMaterialSet
    {
        public readonly string Title, Contents;
        public readonly bool CanAct;
        internal HelpMaterialSet(string title, string contents, bool canAct)
        { Title = title; Contents = contents; CanAct = canAct; }
    }
    public sealed class HelpChoice
    {
        public readonly string Id, Label;
        public HelpChoice(string id, string label) { Id = id; Label = label; }
    }
    public sealed class QuestHelp
    {
        public QuestDialogueJournal Dialogue { get; internal set; }
        public string Section { get; internal set; }
        public string Message { get; internal set; }
        public string Progress { get; internal set; }
        public string Source { get; internal set; }
        public string Summary { get; internal set; }
        public string Description { get; internal set; }
        public string Goal { get; internal set; }
        public string Place { get; internal set; }
        public string MapCharacter { get; internal set; }
        public string FinderCharacter { get; internal set; }
        public string MapLandmark { get; internal set; }
        public string JournalAction { get; internal set; }
        public string CardAction { get; internal set; }
        public ReadOnlyCollection<HelpItem> JournalItems { get; internal set; }
        public string PreparationCount { get; internal set; }
        public string RouteSummary { get; internal set; }
        public string MaterialsSummary { get; internal set; }
        public string AssemblyHint { get; internal set; }
        public ReadOnlyCollection<HelpMaterialSet> MaterialSets { get; internal set; }
        public bool IndependentRouteSteps { get; internal set; }
        public ReadOnlyCollection<HelpRouteStep> RouteSteps { get; internal set; }
        public bool GoalReached { get; internal set; }
        public bool Completed { get; internal set; }
        public bool MaterialsReady { get; internal set; }
        public ReadOnlyCollection<HelpItem> Items { get; internal set; }
        public ReadOnlyCollection<HelpChoice> Choices { get; internal set; }
        public QuestGuideService.Guide Reference { get; internal set; }
        internal bool ShowRoute { get { return RouteSteps.Count > 0; } }
        internal bool ShowPreparation { get { return JournalItems.Count > 0 || Choices.Count > 0; } }
    }

    // Evaluates authored mappings against observed facts. Panels and JSON exports
    // consume the same result; no task IDs or item rules belong in either caller.
    public sealed class QuestHelpService
    {
        readonly IRecipeLookup index;
        readonly Func<string, string> name;
        readonly Func<string, string> stationName;
        readonly Func<string, string> dialogueText;
        readonly Dictionary<string, QuestHelp> cache = new Dictionary<string, QuestHelp>();
        IGameSnapshotView prepared;
        int generation, availability;
        public QuestHelpService(IRecipeLookup index, Func<string, string> name, Func<string, string> stationName,
            Func<string, string> dialogueText)
        { this.index = index; this.name = name; this.stationName = stationName; this.dialogueText = dialogueText; }
        public QuestHelp Describe(TaskInfo task, IGameSnapshotView snapshot, QuestGuideService.Guide reference, string method)
        {
            if (prepared != snapshot || generation != index.Generation || availability != index.AvailabilityVersion)
            {
                cache.Clear(); prepared = snapshot; generation = index.Generation; availability = index.AvailabilityVersion;
            }
            string key = task.npc + "/" + task.id + "/" + task.state + "/" + snapshot.Language + "/" + method;
            QuestHelp result;
            if (!cache.TryGetValue(key, out result)) cache[key] = result = Build(task, snapshot, reference, method);
            return result;
        }
        QuestHelp Build(TaskInfo task, IGameSnapshotView s, QuestGuideService.Guide reference, string method)
        {
            string lang = s.Language;
            var items = new List<HelpItem>();
            var choices = new List<HelpChoice>();
            var result = new QuestHelp { Section = ModText.Get("help.preparation", lang), Reference = reference,
                Items = items.AsReadOnly(), Choices = choices.AsReadOnly(),
                Completed = QuestGuideService.Complete(task, s) };
            var definition = QuestKnowledge.Find(task.id);
            var direct = QuestGuideService.DirectRequirements(task, s, reference).ToArray();
            bool stagedDelivery = QuestScenarioData.Deliveries.Any(delivery => delivery.IsStaged && delivery.Matches(task));
            result.Source = definition == null ? reference == null ? null : reference.source
                : "https://graveyardkeeper.fandom.com/wiki/" + definition.Source;
            if (result.Completed) result.Message = ModText.Get("help.complete", lang);
            else if (direct.Length > 0)
            {
                string ready = reference == null || stagedDelivery ? null : reference.deliver;
                PrepareItems(result, items, direct, s, ready ?? ModText.Get("help.deliveryReady", lang));
            }
            else if (definition != null && definition.Kind == QuestHelpKind.Metric)
            {
                float? value = MetricValue(definition.Metric, s);
                if (value.HasValue)
                    result.Progress = ModText.Get(definition.ProgressKey, lang, value.Value.ToString("0.##", CultureInfo.InvariantCulture), definition.Target);
                result.GoalReached = value.HasValue && value.Value >= definition.Target;
                if (result.GoalReached) result.Message = ModText.Get(definition.ReadyKey, lang);
                else
                {
                    result.Section = ModText.Get("help.metricMethods", lang);
                    var available = definition.Methods.Where(m => !m.ObservedOnly || m.Items.Any(i => Observed(s, i.Id))).ToList();
                    var chosen = available.FirstOrDefault(m => m.Id == method) ?? available.First();
                    foreach (var alternative in available.Where(m => m != chosen))
                        choices.Add(new HelpChoice(alternative.Id, ModText.Get("help.otherMethod", lang, ModText.Get(alternative.TitleKey, lang))));
                    foreach (var need in chosen.Items.Where(i => !chosen.ObservedOnly || Observed(s, i.Id)))
                        items.Add(Present(Check(s, need), s, need.UseKey, false));
                }
            }
            else if (definition != null && definition.Kind == QuestHelpKind.Delivery)
                PrepareItems(result, items, definition.Methods[0].Items, s, ModText.Get(definition.ReadyKey, lang));
            else if (definition != null)
            {
                var need = definition.Methods[0].Items[0];
                var item = Check(s, need);
                if (item.State == ItemState.Owned)
                {
                    result.MaterialsReady = true;
                    result.Message = ModText.Get(definition.ReadyKey, lang);
                }
                else if ((item.State == ItemState.Locked || item.State == ItemState.Technology) && definition.AccessItem != null)
                {
                    item = Check(s, definition.AccessItem);
                    result.Message = ModText.Get(item.State == ItemState.Owned ? definition.AccessReadyKey : definition.AccessMissingKey, lang);
                }
                items.Add(Present(item, s, null, true));
            }
            result.Dialogue = QuestDialogueJournal.Describe(task, s, dialogueText);
            bool headerCoversAction = !result.Completed && result.Dialogue != null && result.Dialogue.Goal != null &&
                result.Dialogue.Place != null && result.Dialogue.CurrentActionLink == null;
            BuildJournal(result, task, s, items, direct, definition);
            result.Goal = QuestGuideService.JournalTitle(task, reference, lang);
            if (result.Dialogue != null)
            {
                result.Description = result.Dialogue.Summary ?? (headerCoversAction ? null : result.Description);
                if (!result.Completed && result.Dialogue.Goal != null) result.Goal = result.Dialogue.Goal;
                result.Place = result.Dialogue.Place ?? result.Place;
                if (result.Dialogue.CurrentAction != null) result.JournalAction = result.Dialogue.CurrentAction;
            }
            if (!result.Completed && result.Dialogue != null && result.Dialogue.MapCharacter != null)
            {
                result.MapCharacter = result.Dialogue.MapCharacter;
                result.MapLandmark = result.Dialogue.MapLandmark;
            }
            else if (!result.Completed && result.MaterialsReady && QuestScenarioData.Deliveries.Any(delivery =>
                delivery.Matches(task) && delivery.IsPending(s)))
            {
                // These item prices were verified at the recipient's own hand-in menu.
                result.MapCharacter = task.npc;
            }
            result.FinderCharacter = result.Dialogue != null && result.Dialogue.DirectsStep
                ? result.MapCharacter : QuestGuideService.FinderCharacter(task, result.MapCharacter);
            ApplyReviewedObjective(result, task, s);
            result.CardAction = headerCoversAction || SameText(result.JournalAction, result.Goal) ||
                SameText(result.JournalAction, result.Progress) ? null : result.JournalAction;
            if (SameText(result.Description, result.Goal) || SameText(result.Description, result.CardAction)) result.Description = null;
            result.Summary = string.Join(" ", new[] { result.Message }.Concat(items.Select(i =>
                i.Title + ": " + (i.Action == null ? i.Detail ?? i.Count : i.Action.Label.TrimEnd(' ', '›', '↗'))))
                .Where(t => !string.IsNullOrEmpty(t)).ToArray());
            return result;
        }
        static void ApplyReviewedObjective(QuestHelp result, TaskInfo task, IGameSnapshotView s)
        {
            if (result.Completed || task.state != "Visible") return;
            string action = null;
            if (task.id == "inq_get_perm" && task.npc == "npc_inquisitor" && s.HasDialogueTopic("@grv_broken_2"))
            {
                action = "quests.cemeteryUnlock";
                result.FinderCharacter = null;
            }
            else if (task.id == "s_ev_25_teodoro_ask" && task.npc == "npc_marquis_teodoro_jr" &&
                (s.HasDialogueTopic("@refugees_s26_1") || s.HasDialogueTopic("@refugee_s26_3")))
                action = "quests.askTeodoro";
            else if (task.id == "npc_clotho_task_1" && task.npc == "npc_witch")
                action = ClothoMemoryAction(s);
            else if (task.id == "merchant_trade" && task.npc == "npc_merchant")
            {
                const string license = "merchant_traide_license";
                if (ItemAvailability.Count(s.Inventory, license) > 0)
                {
                    if (s.HasDialogueTopic("@merchant_traide_license")) action = "quests.licenseShow";
                }
                else
                {
                    bool stored = s.Stores.Any(store => ItemAvailability.Count(store.items, license) > 0);
                    action = stored ? "quests.licenseCollect" : "quests.licenseBuy";
                    result.FinderCharacter = null;
                }
            }
            if (action != null) result.JournalAction = ModText.Get(action, s.Language);
        }
        static string ClothoMemoryAction(IGameSnapshotView s)
        {
            // Menu 9 of npc_witch (150568). Only show ingredients after the cauldron choice.
            // Intentional Cyrillic 'с' matching vanilla Graveyard Keeper asset ID — do not replace with Latin 'c'
            bool powder = s.HasDialogueTopic("@сlotho_intence");
            bool bee = s.HasDialogueTopic("@сlotho_bee");
            if (powder && bee) return "quests.clothoIngredients";
            if (powder) return "quests.clothoPowder";
            if (bee) return "quests.clothoBee";
            bool potion = s.HasDialogueTopic("сlotho_pot");
            bool cauldron = s.HasDialogueTopic("сlotho_vat");
            if (potion && cauldron) return "quests.clothoChoice";
            if (potion) return "quests.clothoPotion";
            if (cauldron) return "quests.clothoCauldron";
            return null;
        }
        internal static bool SameText(string a, string b)
        {
            return a != null && b != null &&
                string.Equals(a.TrimEnd(' ', '.'), b.TrimEnd(' ', '.'), StringComparison.OrdinalIgnoreCase);
        }
        void BuildJournal(QuestHelp result, TaskInfo task, IGameSnapshotView s, List<HelpItem> items,
            QuestItem[] direct, QuestDefinition definition)
        {
            string lang = s.Language;
            var journalItems = new List<HelpItem>(items);
            result.JournalAction = result.Completed ? null : result.Message;
            var route = new List<HelpRouteStep>();
            if (QuestGuideService.IsGerryQuest(task))
            {
                int stage = result.Completed ? 2 : QuestGuideService.GerryJournalStage(s);
                int beer = ItemAvailability.Count(s.Inventory, "cup_beer:1");
                int sand = ItemAvailability.Count(s.Inventory, "sand_river");
                bool ready = beer >= 1 && sand >= 1;
                bool preparing = stage == 1 && !ready;
                string talk = ModText.Get("quests.gerryTalk", lang);
                string prepare = ModText.Get("quests.gerryPrepare", lang);
                string returnTo = ModText.Get("quests.gerryReturn", lang);
                result.Description = ModText.Get(stage == 0 ? "quests.gerryBefore" : stage == 1
                    ? "quests.gerryAfter" : "quests.gerryComplete", lang);
                if (!result.Completed) result.JournalAction = stage == 0 ? talk : preparing ? prepare : returnTo;
                if (stage == 1 && ready)
                {
                    result.Place = ModText.Get("dialogue.gerry.place", lang);
                    result.MapCharacter = DialogueKnowledge.GerryFollowUp.Npc;
                    result.MapLandmark = DialogueKnowledge.MorgueLandmark;
                }
                result.Section = ModText.Get("help.preparation", lang);
                journalItems.Clear();
                if (preparing)
                {
                    result.PreparationCount = (Math.Min(beer, 1) + Math.Min(sand, 1)) + " / 2";
                    journalItems.Add(JournalItem(new QuestItem("cup_beer:1"), s, "quests.gerryBeerQuality"));
                    journalItems.Add(JournalItem(new QuestItem("sand_river"), s));
                }
                if (stage > 0) route.Add(new HelpRouteStep("✓", talk));
                if (stage == 2) route.Add(new HelpRouteStep("✓", prepare));
                if (result.Completed) route.Add(new HelpRouteStep("✓", returnTo));
                if (route.Count > 0)
                    result.RouteSummary = ModText.Get("quests.pastStepCount", lang, route.Count);
            }
            else if (PortalQuestRoute.Matches(task, s))
            {
                PortalQuestRoute.Describe(result, s, route);
            }
            if (!result.Completed && !QuestGuideService.IsGerryQuest(task))
            {
                IEnumerable<QuestItem> requirements = direct;
                if (definition != null && definition.Kind == QuestHelpKind.Delivery)
                    requirements = definition.Methods[0].Items;
                if (requirements.Any())
                {
                    journalItems.Clear();
                    foreach (var need in requirements)
                        journalItems.Add(JournalItem(need, s));
                }
            }
            result.JournalItems = journalItems.AsReadOnly();
            result.RouteSteps = route.AsReadOnly();
        }
        HelpItem JournalItem(QuestItem need, IGameSnapshotView s, string detailKey = null)
        {
            var availability = Check(s, need);
            var item = Present(availability, s, null, true);
            // The hand-in tracks the finished item; its recipe page lists ways to obtain it.
            var page = new HelpLink(item.Page.Kind, item.Page.Label, item.Page.Target);
            var storage = item.State == ItemState.Stored ? item.Action : null;
            return new HelpItem(item.Id, item.Title, item.Count,
                detailKey == null ? null : ModText.Get(detailKey, s.Language), item.State, page, storage,
                KeeperText.Ratio(availability.Backpack, need.Count), availability.Backpack, need.Count);
        }
        static bool Observed(IGameSnapshotView s, string item)
        {
            return ItemAvailability.Count(s.Inventory, item) > 0 || s.Stores.Any(c => ItemAvailability.Count(c.items, item) > 0);
        }
        static float? MetricValue(QuestMetric metric, IGameSnapshotView s)
        {
            switch (metric)
            {
                case QuestMetric.GraveyardQuality: return s.GraveyardQuality;
                default: return null;
            }
        }
        ItemAvailability Check(IGameSnapshotView s, QuestItem item)
        {
            return ItemAvailability.Check(s, index, item.Id, item.Count, item.Recipes.Count == 0 ? null : item.Recipes);
        }
        void PrepareItems(QuestHelp result, List<HelpItem> items, IEnumerable<QuestItem> needs, IGameSnapshotView s, string ready)
        {
            var states = needs.Select(n => Check(s, n)).ToList();
            var missing = states.FirstOrDefault(i => i.State != ItemState.Owned);
            result.MaterialsReady = states.Count > 0 && missing == null;
            if (missing == null)
            {
                result.Message = ready;
                foreach (var item in states) items.Add(Present(item, s, null, true));
            }
            else items.Add(Present(missing, s, null, true));
        }
        HelpItem Present(ItemAvailability item, IGameSnapshotView s, string useKey, bool countRequired)
        {
            string lang = s.Language, detail = null;
            var recipe = item.Recipe;
            var page = new HelpLink(HelpLinkKind.Item, ModText.Get(recipe == null ? "help.source" : "help.recipe", lang),
                item.Item, recipe == null ? null : recipe.id);
            HelpLink action = null;
            switch (item.State)
            {
                case ItemState.Owned: if (useKey != null) detail = ModText.Get(useKey, lang); break;
                case ItemState.Stored:
                    action = new HelpLink(HelpLinkKind.Storage, ModText.Get("help.stored", lang, item.Storage.zone, item.Storage.name), item.Item); break;
                case ItemState.Technology:
                    action = new HelpLink(HelpLinkKind.Technology, ModText.Get("help.technology", lang,
                        string.IsNullOrEmpty(recipe.technology) ? name(recipe.technologyId) : recipe.technology), recipe.technologyId); break;
                case ItemState.Locked: detail = ModText.Get("help.locked", lang); break;
                case ItemState.Station: detail = ModText.Get("help.station", lang, string.Join(" / ", recipe.stations.Select(stationName).ToArray())); break;
                case ItemState.Materials: detail = ModText.Get("help.materials", lang); break;
                case ItemState.Ready: detail = ModText.Get("help.ready", lang); break;
                case ItemState.Unknown:
                    if (ItemKnowledge.Description(item.Item, lang) == null) detail = ModText.Get("help.unknown", lang);
                    break;
            }
            return new HelpItem(item.Item, name(item.Item), countRequired
                ? ModText.Get("help.backpack", lang, item.Backpack, item.Required)
                : item.Backpack > 0 ? ModText.Get("help.backpackOnly", lang, item.Backpack) : null, detail, item.State, page, action);
        }
    }
}
