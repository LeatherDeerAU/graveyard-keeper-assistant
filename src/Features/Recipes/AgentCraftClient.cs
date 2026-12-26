using System;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Goals;
using Newtonsoft.Json;

namespace KeeperAssistantMod.Features.Recipes
{
    internal sealed class AgentReceipt
    {
        public long? chest { get; set; }
        public long? bagAfter { get; set; }
        public long? chestAfter { get; set; }
        public string kind { get; set; }
        public string item { get; set; }
        public long count { get; set; }
        public string place { get; set; }
        public long minimum { get; set; }
    }

    internal sealed class AgentCraftRequest
    {
        public string op { get { return "preview"; } }
        public string recipe { get; set; }
        public string item { get; set; }
        public int amount { get; set; }
        public bool craftMore { get; set; }
        public int perBatch { get; set; }
        public int batches { get; set; }
        public string reserveItem { get; set; }
        public int reserve { get; set; }
        public string language { get; set; }

        public bool Matches(AgentCraftStatus response)
        {
            return response != null && response.recipe == recipe && response.item == item &&
                response.amount == amount && response.craftMore == craftMore &&
                (response.reserveItem == reserveItem || reserveItem == null && response.reserveItem == "") &&
                response.reserve == reserve;
        }

        public static bool Supports(RecipeDefinition recipe, ItemAmount output)
        {
            if (!ResourceGoals.SupportsCraftOnly(recipe) || !recipe.catalogEnabled || recipe.hidden || output == null ||
                recipe.uncertain && !recipe.stationCostOnly || !Fixed(output) || KeeperRecipes.IsDismantling(recipe) ||
                KeeperRecipes.ReturnsExistingItem(recipe) || KeeperRecipes.IsManualPlanting(recipe) || KeeperRecipes.IsSpecialistMethod(recipe))
                return false;
            foreach (var part in recipe.needs)
                if (!Fixed(part)) return false;
            return true;
        }

        static bool Fixed(ItemAmount part)
        {
            return part != null && !string.IsNullOrEmpty(part.id) && part.count > 0 &&
                !part.uncertain && string.IsNullOrEmpty(part.quantityRule);
        }
    }

    internal sealed class AgentCraftPart
    {
        public string item { get; set; }
        public int count { get; set; }
        public bool fuel { get; set; }
    }

    internal sealed class AgentCraftStep
    {
        public long? bagAfter { get; set; }
        public string kind { get; set; }
        public string item { get; set; }
        public string place { get; set; }
        public int count { get; set; }
        public AgentCraftPart[] materials { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public long? chest { get; set; }

        internal static bool SameRows(AgentCraftStep[] left, AgentCraftStep[] right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
            {
                var a = left[i];
                var b = right[i];
                if (a == null || b == null || a.item != b.item || a.count != b.count ||
                    a.kind != b.kind || a.place != b.place || a.chest != b.chest || a.bagAfter != b.bagAfter) return false;
                if (ReferenceEquals(a.materials, b.materials)) continue;
                if (a.materials == null || b.materials == null || a.materials.Length != b.materials.Length) return false;
                for (int j = 0; j < a.materials.Length; j++)
                {
                    var x = a.materials[j];
                    var y = b.materials[j];
                    if (x == null || y == null || x.item != y.item || x.count != y.count || x.fuel != y.fuel) return false;
                }
            }
            return true;
        }
    }

    internal sealed class AgentCraftStatus
    {
        public string status { get; set; }
        public string id { get; set; }
        public string recipe { get; set; }
        public string item { get; set; }
        public int amount { get; set; }
        public bool craftMore { get; set; }
        public string reserveItem { get; set; }
        public int reserve { get; set; }
        public long produced { get; set; }
        public long planned { get; set; }
        public string message { get; set; }
        public string detail { get; set; }
        public string reason { get; set; }
        public string blocker { get; set; }
        public bool canPrepare { get; set; }
        public bool canExecute { get; set; }
        public bool canResume { get; set; }
        public bool requested { get; set; }
        public AgentCraftStep[] rows { get; set; }
        public AgentReceipt[] receipts { get; set; }
        public string advice { get; set; }
        public int step { get; set; }
        public bool prepareOnly { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool errands { get; set; }
        public long source { get; set; }
        public long destination { get; set; }
        public ErrandLine[] lines { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool supportsProduction { get; set; }
        public bool? offerMine { get; set; }
        public bool? offerCraft { get; set; }
        public string useContainer { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool allowMine { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool allowCraft { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool supportsApproach { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool supportsGarden { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string approachKind { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string approachKey { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public AgentApproachTarget[] targets { get; set; }

        public bool IsErrand { get { return recipe == AgentErrandRequest.Recipe; } }
        public bool IsGarden { get { return recipe == AgentGardenRequest.Recipe; } }
        public bool IsNotebookJob { get { return IsErrand || IsGarden; } }
        internal bool IsPreviewingNotebookJob { get { return IsNotebookJob && status == "preparing" && !requested; } }
        internal bool CanOpenNotebookOrder { get { return IsNotebookJob && !IsPreviewingNotebookJob && (IsBusy || IsOrderResult); } }
        internal bool OffersErrandProduction
        {
            get { return IsErrand && supportsProduction && status == "refused" && reason == "missing_item" &&
                !requested && (offerMine != false || offerCraft != false); }
        }

        internal bool SameNotebookJob(AgentCraftStatus other)
        {
            if (other.recipe != recipe || other.item != item || other.destination != destination) return false;
            return IsGarden || other.source == source && other.allowMine == allowMine && other.allowCraft == allowCraft &&
                other.approachKind == approachKind && other.approachKey == approachKey && ErrandLine.Same(other.lines, lines);
        }

        public bool IsActive { get { return status == "preparing" || status == "running"; } }
        public bool CanStop { get { return IsActive; } }
        public bool CanContinue { get { return status == "stopped" && canResume; } }
        public bool IsBusy { get { return IsActive || CanContinue; } }
        public bool IsOrderResult
        {
            get { return status == "done" || status == "cancelled" || status == "unverified" || status == "refused" && requested; }
        }
        public bool RecipeUnavailable { get { return status == "refused" && reason == "recipe_unavailable"; } }
        public bool BelongsTo(string recipeId, string itemId)
        {
            return status != "idle" && recipe == recipeId && item == itemId;
        }
    }

    // Both endpoints run on the game thread. The UI samples these cached references at Layout.
    internal sealed class AgentCraftClient
    {
        public const string EndpointKey = "local.keeper.agent.craft.v1";
        public const string NotebookKey = "local.keeper.assistant.notebook.key";
        public const string NotebookOpen = "local.keeper.assistant.notebook.open";
        const string StatusRequest = "{\"op\":\"status\"}";
        readonly Func<object> liveWorld;
        readonly Func<Func<object, string, string>> resolve;
        readonly Action<string> log;
        Func<object, string, string> endpoint;
        object world;
        float nextPoll;
        string previousResponse;
        AgentCraftStatus previousStatus;
        string reportedResultId, reportedResultStatus, dismissedResultId;
        bool inventoryRefreshRequested;

        public AgentCraftClient(Func<object> liveWorld, Action<string> log,
            Func<Func<object, string, string>> resolve = null)
        {
            this.liveWorld = liveWorld;
            this.log = log;
            this.resolve = resolve ?? (() => AppDomain.CurrentDomain.GetData(EndpointKey) as Func<object, string, string>);
        }

        public bool Available { get { return endpoint != null; } }
        public object World { get { return world; } }
        public bool Faulted { get; private set; }
        public AgentCraftStatus Status { get; private set; }
        public bool SupportsErrands { get { return Available && Status != null && Status.errands; } }
        public bool SupportsGarden { get { return Available && Status != null && Status.supportsGarden; } }
        public bool SupportsApproach { get { return SupportsErrands && Status.supportsApproach; } }
        public bool HasResult
        {
            get { return Status != null && Status.IsOrderResult && !string.IsNullOrEmpty(Status.id) && Status.id != dismissedResultId; }
        }

        public void DismissResult(AgentCraftStatus expected)
        {
            if (HasResult && expected != null && expected.IsOrderResult && expected.id == Status.id)
                dismissedResultId = expected.id;
        }

        public void Tick(float now)
        {
            var current = liveWorld();
            if (!ReferenceEquals(world, current))
            {
                Clear();
                world = current;
            }
            if (world == null || now < nextPoll) return;
            nextPoll = now + .4f;
            var connected = resolve();
            if (connected != endpoint)
            {
                ForgetStatus();
                endpoint = connected;
            }
            if (endpoint != null)
                UpdateStatus(Send(StatusRequest));
        }

        public AgentCraftStatus Preview(AgentCraftRequest request)
        {
            if (!CanSend || request == null || Status != null && Status.IsBusy) return null;
            var result = Send(JsonConvert.SerializeObject(request));
            if (request.Matches(result))
                UpdateStatus(result);
            return result;
        }

        public AgentCraftStatus PreviewErrand(AgentErrandRequest request)
        {
            if (!CanSend || !SupportsErrands || Status.IsBusy || request == null || !request.IsValid() ||
                !Status.supportsProduction && (request.allowMine || request.allowCraft) ||
                !SupportsApproach && request.approachKind != null) return null;
            var result = Send(JsonConvert.SerializeObject(request));
            if (request.Matches(result)) UpdateStatus(result);
            return result;
        }

        internal AgentCraftStatus PreviewGarden(AgentGardenRequest request)
        {
            if (!CanSend || !SupportsGarden || Status.IsBusy || request == null || request.destination <= 0) return null;
            var result = Send(JsonConvert.SerializeObject(request));
            if (request.Matches(result)) UpdateStatus(result);
            return result;
        }

        internal AgentApproachTarget[] Destinations(string language)
        {
            if (!CanSend || !SupportsApproach) return null;
            var result = Send(JsonConvert.SerializeObject(new { op = "destinations", language = language }));
            return result != null && result.status == "destinations" ? result.targets : null;
        }

        public bool Command(string operation, AgentCraftStatus expected)
        {
            if (!CanSend || expected == null || Status == null || string.IsNullOrEmpty(expected.id) ||
                Status.id != expected.id || !Status.BelongsTo(expected.recipe, expected.item))
                return false;
            if (expected.IsNotebookJob && (!expected.SameNotebookJob(Status) ||
                (expected.IsGarden ? !SupportsGarden : !SupportsErrands)))
                return false;
            bool permitted;
            switch (operation)
            {
                case "prepare": permitted = Status.canPrepare; break;
                case "execute": permitted = Status.canExecute; break;
                case "stop": permitted = Status.CanStop; break;
                case "resume":
                case "cancel": permitted = Status.CanContinue; break;
                default: return false;
            }
            if (!permitted) return false;
            var result = Send(JsonConvert.SerializeObject(new { op = operation, id = expected.id }));
            if (result == null) return false;
            bool related = result.BelongsTo(expected.recipe, expected.item) &&
                (!expected.IsNotebookJob || expected.SameNotebookJob(result));
            if (related)
                UpdateStatus(result);
            // An unscoped refusal has no recipe or order ID of its own.
            if (result.status == "refused" && string.IsNullOrEmpty(result.recipe))
                return false;
            return related;
        }

        void UpdateStatus(AgentCraftStatus result)
        {
            if (result != null && !string.IsNullOrEmpty(result.id))
            {
                // Progress can change every poll while the localized plan remains identical.
                if (Status != null && Status.id == result.id && AgentCraftStep.SameRows(Status.rows, result.rows))
                    result.rows = Status.rows;
                if (result.IsOrderResult && (reportedResultId != result.id || reportedResultStatus != result.status))
                {
                    reportedResultId = result.id;
                    reportedResultStatus = result.status;
                    inventoryRefreshRequested = true;
                }
                if (Status != null && Status.id == result.id && Status.IsActive && result.status == "ready")
                    inventoryRefreshRequested = true;
            }
            Status = result;
        }

        public bool TakeInventoryRefreshRequest()
        {
            if (!inventoryRefreshRequested) return false;
            inventoryRefreshRequested = false;
            return true;
        }

        bool CanSend
        {
            get { return endpoint != null && world != null && ReferenceEquals(world, liveWorld()) && endpoint == resolve(); }
        }

        AgentCraftStatus Send(string json)
        {
            try
            {
                string response = endpoint(world, json);
                if (string.Equals(response, previousResponse, StringComparison.Ordinal) && previousStatus != null)
                    return previousStatus;
                var result = JsonConvert.DeserializeObject<AgentCraftStatus>(response ?? "");
                if (result == null || string.IsNullOrEmpty(result.status))
                    throw new InvalidOperationException("The craft endpoint returned no status.");
                Faulted = false;
                previousResponse = response;
                return previousStatus = result;
            }
            catch (Exception ex)
            {
                if (!Faulted && log != null) log("Keeper Agent craft bridge: " + ex.Message);
                Faulted = true;
                previousResponse = null;
                previousStatus = null;
                return null;
            }
        }

        public void Clear()
        {
            world = null;
            nextPoll = 0f;
            endpoint = null;
            reportedResultId = reportedResultStatus = dismissedResultId = null;
            inventoryRefreshRequested = false;
            ForgetStatus();
        }

        void ForgetStatus()
        {
            Status = null;
            previousStatus = null;
            previousResponse = null;
            Faulted = false;
        }
    }
}
