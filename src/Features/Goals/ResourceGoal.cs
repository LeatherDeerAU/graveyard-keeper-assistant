using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Localization;

namespace KeeperAssistantMod.Features.Goals
{
    // User intent and production credited to this goal.
    public sealed class ResourceGoal
    {
        public string id, item, recipe, task, zone;
        public int quantity = 1;
        public bool completed, craftOnly, hiddenFromHud;
        public long craftedCount;
        public string markedStationId;
        public List<string> pickupItems = new List<string>();
        public List<GoalRecipePickup> recipePickups = new List<GoalRecipePickup>();
        // Optional tracked sub-step: a selected production method for one ingredient.
        public string stepItem, stepRecipe;
        public int stepQuantity;
        // The immediate parent keeps the HUD on the amplifier after its extract is ready.
        public string stepParentItem, stepParentRecipe;
        public int stepParentQuantity;
        public bool HasStep() { return !string.IsNullOrEmpty(stepItem) && !string.IsNullOrEmpty(stepRecipe) && stepQuantity > 0; }
        public bool HasStepParent()
        { return HasStep() && !string.IsNullOrEmpty(stepParentItem) && !string.IsNullOrEmpty(stepParentRecipe) && stepParentQuantity > 0; }
    }
    public sealed class GoalRecipePickup
    {
        public string recipeItem, recipe, item;
        public bool Matches(GoalProgress progress)
        { return progress != null && recipeItem == progress.title && recipe == progress.recipe; }
    }
    public sealed class GoalHudSettings
    {
        public const int MinScale = 75, MaxScale = 200, MinOpacity = 30, MaxOpacity = 100;
        public bool visible = true, collapsed = true, showCollected = true, highlight = true;
        public const float DefaultX = 24, DefaultY = 240;
        public float x = DefaultX, y = DefaultY;
        public int scale = 100, opacity = 95;
        public void Normalize()
        {
            scale = Math.Max(MinScale, Math.Min(MaxScale, scale));
            if (float.IsNaN(x) || float.IsInfinity(x)) x = DefaultX;
            if (float.IsNaN(y) || float.IsInfinity(y)) y = DefaultY;
            opacity = Math.Max(MinOpacity, Math.Min(MaxOpacity, opacity));
        }
    }
    public sealed class GoalStoreSource
    {
        public string label;
        public long count;
        public bool availableAtStation;
    }
    public sealed class GoalRequirement
    {
        public string item;
        public string[] accepted;
        public long required, carried, inZone, stored, station, stationBagContents;
        public bool pickup, stationConfirmed, handcraft;
        public bool uncertain;
        public List<GoalStoreSource> sources = new List<GoalStoreSource>();
        public long Missing { get { return Math.Max(0, required - carried); } }
        public long PickupRemaining { get { return Math.Max(0, required - (stationConfirmed ? station : carried)); } }
        public long ToCraft { get { return Math.Max(0, required - carried - stored - stationBagContents); } }
        public bool HasRemoteStock { get { return sources.Any(source => !source.availableAtStation && source.count > 0); } }
    }
    public sealed class GoalStepAction
    {
        public string kind, item;
        public GoalRequirement requirement;
        public string[] accepted;
        public long required, carried, stored;
        public List<GoalStoreSource> sources = new List<GoalStoreSource>();
    }
    public sealed class GoalProgress
    {
        public string status = "goals.collect", title, zone, npc, questAction, recipe;
        internal bool HasRecipeWarning
        {
            get { return status == "goals.unlock" || status == "goals.station" || status == "goals.condition" ||
                status == "goals.uncertain" || status == "goals.recipeUnknown"; }
        }
        internal string QuestPlace;
        internal bool QuestTitleIsAction;
        internal bool QuestStepUnknown { get { return status == "goals.stageUnknown" && questAction == null && rows.Count == 0; } }
        internal string QuestCompactCaption(string language)
        {
            if (!completed && status == "goals.collect" && questAction == null && rows.Count > 0) return null;
            return QuestCaption(language);
        }
        internal string QuestCaption(string language)
        {
            if (completed) return ModText.Get("goals.complete", language);
            if (QuestStepUnknown) return ModText.Get("goals.openQuest", language);
            if (QuestTitleIsAction) return QuestPlace == null ? null : ModText.Get("quests.findAt", language, QuestPlace);
            return ModText.Get("goals.currentStep", language, questAction ?? ModText.Get(status, language));
        }
        public long batches, produced, remaining, carried, stored, required;
        public long craftedCount;
        public bool craftOnly;
        public long AvailableOutput { get { return Math.Min(required, craftOnly ? craftedCount : carried + stored); } }
        public GoalRequirement ReadyInStorage
        {
            get { return countsOutputStock && remaining == 0 && rows.Count == 1 && rows[0].pickup ? rows[0] : null; }
        }
        public long StepQuantity { get { return remaining > 0 ? remaining : Math.Max(1, required - carried); } }
        public bool completed, uncertain, outputReady, countsOutputStock, stepActionParent;
        public long CountAvailable
        {
            get { return craftOnly || countsOutputStock ? (completed ? required : AvailableOutput) : rows.Count(row => row.PickupRemaining == 0); }
        }
        public long CountRequired { get { return craftOnly || countsOutputStock ? required : rows.Count; } }
        public string CountLabel(string language)
        {
            if (craftOnly || countsOutputStock)
                return KeeperText.Ratio(CountAvailable, CountRequired);
            if (completed) return ModText.Get("goals.complete", language) + " ✓";
            if (rows.Count == 0 || rows.Any(row => row.uncertain)) return null;
            return KeeperText.Ratio(CountAvailable, CountRequired);
        }
        public List<GoalRequirement> rows = new List<GoalRequirement>();
        public List<GoalRequirement> pickupRows = new List<GoalRequirement>();
        public IEnumerable<GoalRequirement> IngredientsForHud(bool showCollected)
        {
            return rows.Where(row => !row.pickup && (showCollected || row.uncertain || row.PickupRemaining > 0));
        }
        public HashSet<string> wanted = new HashSet<string>(StringComparer.Ordinal);
        public GoalProgress step, stepParent;
        public GoalProgress focusedStep;
        internal GoalRequirement destinationRequirement;
        internal GoalProgress TrackedChild(GoalProgress parent)
        {
            if (focusedStep == null) return null;
            if (parent == this) return stepParent ?? focusedStep;
            return parent == stepParent && focusedStep != parent ? focusedStep : null;
        }
        public GoalProgress VisibleIngredientRecipe(GoalProgress parent, GoalRequirement row)
        {
            var branch = TrackedChild(parent);
            return row != null && branch != null && branch.destinationRequirement == row ? branch : null;
        }
        // A tracked recipe covers the units still to manufacture. Its parent only needs
        // a separate collection row for finished units that can actually be transferred.
        public long? SeparatePickupAmount(GoalProgress parent, GoalRequirement row)
        {
            var branch = VisibleIngredientRecipe(parent, row);
            if (branch == null) return row.PickupRemaining;
            long transferable = row.PickupRemaining - branch.remaining;
            return branch.remaining > 0 && transferable > 0 ? (long?)transferable : null;
        }
        public string stepPurposeItem;
        public long stepPurposeQuantity;
        public StationLocation craftStation;
        public bool canMarkStation { get { return craftStation != null && !string.IsNullOrEmpty(craftStation.id); } }
        public bool stationReady;
        public GoalStepAction stepAction;
    }
    public static class ResourceGoals
    {
        public static bool SupportsCraftOnly(RecipeDefinition recipe)
        {
            return recipe != null && !recipe.building && !string.IsNullOrEmpty(recipe.id)
                && !recipe.id.StartsWith("use:", StringComparison.Ordinal);
        }

        public static void Validate(List<ResourceGoal> goals)
        {
            var ids = new HashSet<string>();
            foreach (var g in goals)
            {
                if (g == null || string.IsNullOrEmpty(g.id) || !ids.Add(g.id) ||
                    g.quantity < 1 || g.quantity > 9999 ||
                    (string.IsNullOrEmpty(g.item) == string.IsNullOrEmpty(g.task)))
                    throw new InvalidOperationException("Invalid resource goal");
                if (g.task != null || string.IsNullOrEmpty(g.recipe) ||
                    g.recipe.StartsWith("build:", StringComparison.Ordinal) || g.recipe.StartsWith("use:", StringComparison.Ordinal))
                    g.craftOnly = false;
                g.craftedCount = g.craftOnly ? Math.Max(0, g.craftedCount) : 0;
                g.pickupItems = (g.pickupItems ?? new List<string>())
                    .Where(item => !string.IsNullOrEmpty(item)).Distinct(StringComparer.Ordinal).ToList();
                g.recipePickups = (g.recipePickups ?? new List<GoalRecipePickup>())
                    .Where(mark => mark != null && !string.IsNullOrEmpty(mark.recipeItem) &&
                        !string.IsNullOrEmpty(mark.recipe) && !string.IsNullOrEmpty(mark.item))
                    .GroupBy(mark => Tuple.Create(mark.recipeItem, mark.recipe, mark.item))
                    .Select(group => group.First()).ToList();
                // New optional fields stay backward compatible: broken pairs are ignored.
                if (string.IsNullOrEmpty(g.stepItem) != string.IsNullOrEmpty(g.stepRecipe) ||
                    g.stepQuantity < 1 || g.stepQuantity > 1000000)
                {
                    g.stepItem = g.stepRecipe = null;
                    g.stepQuantity = 0;
                }
                if (!g.HasStep() ||
                    string.IsNullOrEmpty(g.stepParentItem) != string.IsNullOrEmpty(g.stepParentRecipe) ||
                    g.stepParentQuantity < 1 || g.stepParentQuantity > 1000000)
                {
                    g.stepParentItem = g.stepParentRecipe = null;
                    g.stepParentQuantity = 0;
                }
            }
        }
        static long Count(IEnumerable<ItemAmount> items, HashSet<string> accepted)
        {
            long total = 0;
            foreach (var item in items)
                if (!item.uncertain && item.count > 0 && accepted.Contains(item.id))
                    total = checked(total + item.count);
            return total;
        }
        internal sealed class StationAccess
        {
            public StationLocation location;
            public bool confirmed, handcraft;
            public HashSet<string> zones = new HashSet<string>(StringComparer.Ordinal);
        }
        static List<string> ZoneKey(StationLocation location)
        {
            var zones = new List<string>();
            if (!string.IsNullOrEmpty(location.zoneId)) zones.Add(location.zoneId);
            if (location.additionalZoneIds != null)
                foreach (var zone in location.additionalZoneIds)
                    if (!string.IsNullOrEmpty(zone)) zones.Add(zone);
            return zones.Distinct().OrderBy(z => z, StringComparer.Ordinal).ToList();
        }
        internal static StationAccess ResolveStation(RecipeDefinition recipe, IGameSnapshotView s, string buildZone = null)
        {
            // BuildModeLogics creates its MultiInventory for the selected construction zone.
            if (recipe.building)
            {
                var buildAccess = new StationAccess();
                foreach (string zone in recipe.buildZones ?? new List<string>())
                    if (!string.IsNullOrEmpty(zone)) buildAccess.zones.Add(zone);
                if (buildAccess.zones.Contains(buildZone)) buildAccess.zones.IntersectWith(new[] { buildZone });
                buildAccess.confirmed = buildAccess.zones.Count == 1;
                if (!buildAccess.confirmed) buildAccess.zones.Clear();
                return buildAccess;
            }
            var ids = recipe.stations ?? new List<string>();
            bool inventory = ids.Count == 0 || ids.Contains("inventory");
            var locations = s.StationLocations.Where(l => l != null && ids.Contains(l.objId)).ToList();
            if (locations.Count == 0)
                return new StationAccess { confirmed = inventory, handcraft = inventory };
            // A station reads its own zone plus ObjectDefinition.additional_worldzone_inventories.
            // Several stations with different zone sets cannot answer for one another.
            var keys = locations.Select(ZoneKey).ToList();
            var first = keys[0];
            // A station without a readable zone cannot be compared with containers.
            if (first.Count == 0 || keys.Any(k => !k.SequenceEqual(first)))
                return new StationAccess { confirmed = false };
            var access = new StationAccess { confirmed = true };
            access.location = locations[0];
            foreach (var zone in first) access.zones.Add(zone);
            return access;
        }
        static GoalRequirement Row(ItemAmount part, long required, IGameSnapshotView s, string zone,
            StationAccess access, bool pickup)
        {
            var ids = new[] { part.id }.Concat(part.acceptedItems ?? new List<string>()).Distinct().ToArray();
            var accepted = new HashSet<string>(ids, StringComparer.Ordinal);
            var row = new GoalRequirement
            {
                item = part.id,
                accepted = ids,
                required = required,
                uncertain = part.uncertain || !string.IsNullOrEmpty(part.quantityRule) || part.count <= 0,
                pickup = pickup,
                carried = Count(s.Inventory, accepted),
                stationConfirmed = access != null && access.confirmed,
                handcraft = access != null && access.handcraft
            };
            row.station = row.carried;
            foreach (var store in s.Stores)
            {
                long count = Count(store.items, accepted);
                if (count == 0) continue;
                row.stored = checked(row.stored + count);
                if (zone != null && store.zoneId == zone) row.inZone += count;
                bool available = access != null && !store.inferredZone && access.zones.Contains(store.zoneId);
                if (available) row.station += count;
                string label = store.zone;
                if (!string.IsNullOrEmpty(store.name))
                    label = string.IsNullOrEmpty(label) ? store.name : label + " · " + store.name;
                row.sources.Add(new GoalStoreSource { label = label, count = count, availableAtStation = available });
            }
            row.sources = row.sources.OrderByDescending(source => source.count)
                .ThenBy(source => source.label, StringComparer.Ordinal).ToList();
            if (access != null && access.confirmed && !access.handcraft)
            {
                row.stationBagContents = s.StationBagCount(access.zones, ids);
                row.station += row.stationBagContents;
            }
            return row;
        }
        public static GoalProgress Calculate(ResourceGoal goal, IGameSnapshotView s, IRecipeLookup index, QuestGuideService quests)
        {
            var p = CalculateWithStep(goal, s, index, quests);
            if (p.batches == 0) return p;
            AddPickups(p, goal.pickupItems ?? Enumerable.Empty<string>());
            // The explicit collection marks replace the implicit root ingredient highlights.
            // A selected recipe still contributes its own missing materials or finished output.
            if (goal.pickupItems != null && goal.pickupItems.Count > 0 && p.stepAction == null) p.wanted.Clear();
            AddPickupHighlights(p, p);
            if (goal.recipePickups != null)
            {
                foreach (var recipe in new[] { p.stepParent, p.step }.Where(step => step != null).Distinct())
                {
                    AddPickups(recipe, goal.recipePickups.Where(mark => mark.Matches(recipe)).Select(mark => mark.item));
                    AddPickupHighlights(p, recipe);
                }
            }
            return p;
        }
        static void AddPickups(GoalProgress progress, IEnumerable<string> items)
        {
            var marks = new HashSet<string>(items, StringComparer.Ordinal);
            if (marks.Count > 0)
                progress.pickupRows.AddRange(progress.rows.Where(row => !row.pickup && !row.uncertain && marks.Contains(row.item)));
        }
        static void AddPickupHighlights(GoalProgress root, GoalProgress recipe)
        {
            foreach (var row in recipe.pickupRows.Where(row => row.PickupRemaining > 0))
                root.wanted.UnionWith(row.accepted);
        }
        static GoalProgress CalculateWithStep(ResourceGoal goal, IGameSnapshotView s, IRecipeLookup index, QuestGuideService quests)
        {
            var p = CalculateCore(goal, s, index, quests);
            if (p.batches == 0 || goal.task != null || !goal.HasStep()) return p;
            var parent = p;
            if (goal.HasStepParent() && goal.stepParentItem != goal.item)
                p.stepParent = parent = CalculateIngredient(p, goal.stepParentItem, goal.stepParentRecipe, goal.stepParentQuantity, s, index, quests);

            // Once the parent needs no production, its ingredients may already have been consumed.
            var focus = parent;
            if (parent == p || parent.batches > 0)
            {
                p.step = CalculateIngredient(parent, goal.stepItem, goal.stepRecipe, goal.stepQuantity, s, index, quests);
                focus = p.step.outputReady && parent != p ? parent : p.step;
            }
            else p.step = parent;
            p.stepAction = StepAction(focus);
            if (!focus.outputReady || p.stepAction != null) p.focusedStep = focus;
            if (p.stepAction != null)
            {
                p.stepActionParent = focus == parent;
                var purpose = parent == p ? focus : parent;
                if (purpose.remaining > 0 && purpose.title != p.stepAction.item && purpose.title != p.title)
                {
                    p.stepPurposeItem = purpose.title;
                    p.stepPurposeQuantity = purpose.remaining;
                }
                p.wanted = new HashSet<string>(focus.wanted, StringComparer.Ordinal);
            }
            return p;
        }
        static GoalRequirement SupplyAtDestination(GoalRequirement need)
        {
            var remote = need.sources.Where(source => !source.availableAtStation).ToList();
            return new GoalRequirement {
                item = need.item, accepted = need.accepted, required = need.required, uncertain = need.uncertain,
                carried = need.stationConfirmed && !need.handcraft ? need.station : need.carried,
                stored = remote.Sum(source => source.count), sources = remote
            };
        }
        static GoalProgress CalculateIngredient(GoalProgress parent, string item, string recipe, int quantity,
            IGameSnapshotView s, IRecipeLookup index, QuestGuideService quests)
        {
            var need = parent.rows.FirstOrDefault(r => !r.pickup && r.item == item)
                ?? parent.rows.FirstOrDefault(r => !r.pickup && r.accepted.Contains(item));
            var selection = new ResourceGoal { item = item, recipe = recipe, quantity = quantity };
            var progress = CalculateCore(selection, s, index, quests, need == null ? null : SupplyAtDestination(need));
            progress.destinationRequirement = need;
            return progress;
        }
        internal static GoalProgress CalculateSummary(ResourceGoal goal, IGameSnapshotView s, IRecipeLookup index, QuestGuideService quests)
        {
            return CalculateCore(goal, s, index, quests, summaryOnly: true);
        }
        internal static GoalProgress CalculateCore(ResourceGoal goal, IGameSnapshotView s, IRecipeLookup index, QuestGuideService quests,
            GoalRequirement destination = null, bool summaryOnly = false)
        {
            var p = new GoalProgress
            {
                title = goal.item,
                recipe = goal.recipe,
                zone = goal.zone,
                completed = goal.completed,
                required = destination == null ? goal.quantity : destination.required,
                craftOnly = goal.craftOnly,
                craftedCount = Math.Max(0, goal.craftedCount)
            };
            if (goal.task != null)
            {
                var task = quests.CardTask(goal.task, s);
                p.title = quests.TrackedTaskTitle(task, s);
                p.npc = task == null ? null : QuestGuideService.Character(task) ?? task.npc;
                p.completed = task != null && task.state == "Complete";
                if (p.completed) { p.status = "goals.complete"; return p; }
                if (task == null || task.state != "Visible") { p.status = "goals.stageUnknown"; return p; }
                if (task.id == QuestKnowledge.Graveyard)
                {
                    p.title += s.GraveyardQuality.HasValue ? " · " + s.GraveyardQuality.Value.ToString("0.#") + " / 5" : " · ? / 5";
                    p.status = s.GraveyardQuality >= 5 ? "goals.metricReady" : "goals.metric";
                    return p;
                }
                var needs = quests.GoalRequirements(task, s);
                foreach (var part in needs) p.rows.Add(Row(part, part.count, s, null, null, false));
                if (needs.Count == 0) p.status = "goals.stageUnknown";
                else Finish(p, "goals.deliver");
                if (summaryOnly) return p;
                // Use the unspoiled card action without replacing material requirements.
                if (needs.Count == 0 || p.status == "goals.deliver")
                {
                    var card = quests.Describe(task, s);
                    p.questAction = card.JournalAction;
                    p.QuestTitleIsAction = card.JournalAction != null &&
                        (QuestHelpService.SameText(p.title, card.JournalAction) ||
                            card.Place != null && card.CardAction == null && QuestHelpService.SameText(p.title, card.Goal));
                    if (p.QuestTitleIsAction) p.QuestPlace = card.Place;
                }
                return p;
            }
            if (p.completed) { p.status = "goals.complete"; p.outputReady = true; return p; }
            long remaining = p.craftOnly ? p.required - p.AvailableOutput : p.required;
            if (p.craftOnly && remaining == 0)
            {
                p.status = "goals.ready";
                p.outputReady = true;
                return p;
            }
            if (summaryOnly && p.craftOnly) { p.remaining = remaining; return p; }
            var recipe = index.Options(goal.item).FirstOrDefault(r => r.id == goal.recipe && r.catalogEnabled);
            if (recipe == null) { p.status = "goals.recipeUnknown"; return p; }
            var output = recipe.output.FirstOrDefault(o => o.id == goal.item);
            if (output == null) { p.status = "goals.recipeUnknown"; return p; }
            if (!recipe.building && !p.craftOnly)
            {
                p.countsOutputStock = true;
                var result = destination ?? Row(new ItemAmount { id = goal.item, count = 1, acceptedItems = output.acceptedItems },
                    goal.quantity, s, null, null, false);
                p.carried = result.carried;
                p.stored = result.stored;
                if (result.uncertain) { p.status = "goals.uncertain"; p.uncertain = true; return p; }
                if (result.carried >= p.required)
                {
                    p.status = "goals.ready";
                    p.outputReady = true;
                    p.remaining = 0;
                    return p;
                }
                if (summaryOnly) return p;
                long take = Math.Min(result.Missing, result.stored);
                if (take > 0)
                {
                    result.pickup = true;
                    result.required = result.carried + take;
                    p.rows.Add(result);
                }
                remaining = Math.Max(0, p.required - result.carried - take);
            }
            p.remaining = remaining;
            var access = ResolveStation(recipe, s, goal.zone);
            if (remaining > 0)
            {
                p.craftStation = access.location;
                long net = p.craftOnly ? output.count
                    : output.count - recipe.needs.Where(n => n.id == goal.item).Sum(n => (long)n.count);
                if ((recipe.uncertain && !recipe.stationCostOnly) || output.uncertain || !string.IsNullOrEmpty(output.quantityRule) || net <= 0)
                { p.uncertain = true; p.status = "goals.uncertain"; return p; }
                p.batches = recipe.building ? remaining : (remaining + net - 1) / net;
                p.produced = p.batches * net;
                foreach (var group in recipe.needs.GroupBy(n => n.id + "|" + string.Join(",", (n.acceptedItems ?? new List<string>()).OrderBy(x => x).ToArray())))
                {
                    var part = group.First();
                    long perBatch = group.Sum(n => (long)n.count);
                    long returned = recipe.output.Where(o => o.id == part.id && !o.uncertain).Sum(o => (long)o.count);
                    var row = Row(part, perBatch + Math.Max(0, perBatch - returned) * (p.batches - 1), s, goal.zone, access, false);
                    row.uncertain |= group.Any(n => n.uncertain || !string.IsNullOrEmpty(n.quantityRule));
                    p.rows.Add(row);
                }
            }
            // One carried stack must not satisfy two overlapping quality requirements.
            var pool = s.Inventory.Where(i => !i.uncertain && i.count > 0).GroupBy(i => i.id).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.count));
            foreach (var row in p.rows.OrderBy(r => r.accepted.Length))
            {
                if (destination != null && row.pickup) continue;
                long atStation = row.station - row.carried;
                row.carried = 0;
                foreach (var id in row.accepted)
                {
                    long available;
                    pool.TryGetValue(id, out available);
                    long use = Math.Min(available, row.required - row.carried);
                    row.carried += use; pool[id] = available - use;
                }
                row.station = row.carried + atStation;
            }
            Finish(p, remaining == 0 ? "goals.ready" : recipe.building ? "goals.build" : "goals.craft");
            p.outputReady = !p.craftOnly && p.carried >= p.required;
            if (p.outputReady) p.remaining = 0;
            if (remaining > 0 && !p.uncertain)
            {
                if (!recipe.unlocked) p.status = "goals.unlock";
                else if (!recipe.stationPresent) p.status = "goals.station";
                else if (!string.IsNullOrEmpty(recipe.condition) && recipe.condition != "1" && recipe.condition != "True") p.status = "goals.condition";
                // Finished output waiting in a chest does not block the remaining craft.
                p.stationReady = p.canMarkStation && !recipe.stationCostOnly
                    && (p.status == "goals.craft" || p.status == "goals.collect")
                    && p.rows.All(r => r.pickup || Ready(r));
                if (recipe.stationCostOnly && p.status == "goals.craft")
                    p.status = "goals.checkStationResource";
            }
            return p;
        }
        static bool Ready(GoalRequirement row)
        {
            if (row.uncertain) return true;
            if (row.pickup) return row.Missing == 0;
            return row.stationConfirmed ? row.station >= row.required : row.carried >= row.required;
        }
        static void Finish(GoalProgress p, string ready)
        {
            p.uncertain |= p.rows.Any(r => r.uncertain);
            p.status = p.uncertain ? "goals.uncertain" : p.rows.All(Ready) ? ready : "goals.collect";
            foreach (var row in p.rows.Where(r => !r.uncertain && !Ready(r)))
                foreach (var id in row.accepted) p.wanted.Add(id);
        }
        static GoalStepAction FromRequirement(string kind, GoalRequirement row, GoalRequirement requirement)
        {
            return new GoalStepAction
            {
                kind = kind,
                item = row.item,
                requirement = requirement,
                accepted = row.accepted,
                required = row.required,
                carried = row.carried,
                stored = row.stored,
                sources = row.sources
            };
        }
        static GoalStepAction StepAction(GoalProgress step)
        {
            if (step == null || step.completed || step.outputReady || step.uncertain || step.status == "goals.recipeUnknown") return null;
            var pickup = step.rows.FirstOrDefault(r => r.pickup && r.Missing > 0);
            if (pickup != null) return FromRequirement("pickup", pickup, pickup);
            var missing = step.rows.Where(r => !r.pickup && !r.uncertain)
                .Where(r => r.stationConfirmed ? r.station < r.required : r.carried < r.required)
                .OrderBy(r => r.stored > 0 ? 0 : 1).ThenBy(r => r.required).FirstOrDefault();
            if (missing != null)
            {
                var supply = SupplyAtDestination(missing);
                return FromRequirement(supply.stored > 0 ? "pickup" : "collect", supply, missing);
            }
            if (step.status == "goals.checkStationResource") return null;
            return new GoalStepAction
            {
                kind = "craft",
                item = step.title,
                accepted = new[] { step.title },
                required = step.required,
                carried = step.carried,
                stored = step.stored
            };
        }
    }
}
