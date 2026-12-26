using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace KeeperAssistantMod.Features.Recipes
{
    internal sealed class ErrandLine
    {
        public string item { get; set; }
        public int amount { get; set; }
        public int reserve { get; set; }

        internal static bool Same(ErrandLine[] left, ErrandLine[] right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
            {
                var a = left[i];
                var b = right[i];
                if (a == null || b == null || a.item != b.item || a.amount != b.amount || a.reserve != b.reserve)
                    return false;
            }
            return true;
        }
    }

    internal sealed class AgentErrandRequest
    {
        internal const string Recipe = "@errand";
        internal const int MaxLines = 12, MaxAmount = 999;
        public string op { get { return "errand"; } }
        public string language { get; set; }
        public long source { get; set; }
        public long destination { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool allowMine { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool allowCraft { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string approachKind { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string approachKey { get; set; }
        public ErrandLine[] lines { get; set; }

        internal bool IsValid()
        {
            if (source < 0 || destination < 0 || source == destination ||
                lines == null || lines.Length == 0 || lines.Length > MaxLines ||
                (approachKind != null || approachKey != null) && (destination != 0 || !AgentApproachTarget.Valid(approachKind, approachKey)))
                return false;
            var items = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in lines)
                if (line == null || string.IsNullOrWhiteSpace(line.item) || !items.Add(line.item) ||
                    line.amount < 1 || line.amount > MaxAmount || line.reserve < 0 || line.reserve > MaxAmount)
                    return false;
            return true;
        }

        internal bool Matches(AgentCraftStatus result)
        {
            return result != null && result.IsErrand && lines != null && lines.Length > 0 && lines[0] != null &&
                result.item == lines[0].item && result.source == source && result.destination == destination &&
                result.allowMine == allowMine && result.allowCraft == allowCraft &&
                result.approachKind == approachKind && result.approachKey == approachKey &&
                ErrandLine.Same(lines, result.lines);
        }

        internal bool Same(AgentErrandRequest other)
        {
            return other != null && other.language == language && other.source == source &&
                other.destination == destination && other.allowMine == allowMine && other.allowCraft == allowCraft &&
                other.approachKind == approachKind && other.approachKey == approachKey &&
                ErrandLine.Same(lines, other.lines);
        }
    }

    // The saved kit contains targets only. A repeat always asks the Agent to inspect live stock.
    internal sealed class ErrandKit
    {
        internal const int MaxNameLength = 48;
        public string id { get; set; }
        public string name { get; set; }
        public long source { get; set; }
        public long destination { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string approachKind { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string approachKey { get; set; }
        public ErrandLine[] lines { get; set; }

        internal bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength &&
                new AgentErrandRequest { source = source, destination = destination, lines = lines,
                    approachKind = approachKind, approachKey = approachKey }.IsValid();
        }

        internal ErrandKit Copy()
        {
            return new ErrandKit { id = id, name = name, source = source, destination = destination,
                approachKind = approachKind, approachKey = approachKey,
                lines = lines.Select(line => new ErrandLine { item = line.item, amount = line.amount, reserve = line.reserve }).ToArray() };
        }
    }

    internal sealed class AgentApproachTarget
    {
        public string kind { get; set; }
        public string key { get; set; }
        public string name { get; set; }
        public string place { get; set; }

        internal static bool Valid(string kind, string key)
        {
            return (kind == "npc" || kind == "builder") && !string.IsNullOrWhiteSpace(key);
        }
    }

    internal sealed class AgentGardenRequest
    {
        internal const string Recipe = "@garden";
        internal const string Item = "garden";
        public string op { get { return "garden"; } }
        public string language { get; set; }
        public long destination { get; set; }

        internal bool Matches(AgentCraftStatus result)
        {
            return result != null && result.IsGarden && result.item == Item && destination > 0 && result.destination == destination &&
                result.lines != null && result.lines.Length == 0;
        }
    }

    internal sealed class ErrandPlaceChoice
    {
        internal readonly long Id;
        internal string Label;

        internal ErrandPlaceChoice(long id, string label)
        {
            Id = id;
            Label = label;
        }

        internal static IEnumerable<ErrandPlaceChoice> Search(IEnumerable<ErrandPlaceChoice> places, bool allowBag,
            long? excluded, string query)
        {
            string term = KeeperText.SearchSpelling(query.Trim());
            foreach (var choice in places)
                if (choice.Id != excluded && (allowBag || choice.Id != 0) &&
                    KeeperText.SearchSpelling(choice.Label).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    yield return choice;
        }
    }
}
