using System;
using System.Globalization;
using HarmonyLib;
using KeeperAssistantMod.Persistence;

namespace KeeperAssistantMod.Game
{
    // Observe the native transfer, not a polled stock decrease (which could also be crafting).
    public sealed class StorageMarkerPickup : IDisposable
    {
        sealed class Pickup
        {
            public StorageMarkerPickup owner;
            public KeeperPlanState.Marker marker;
            public string saveKey, storageId, objectId, item;
            public Item storageData;
            public long before;
        }
        static StorageMarkerPickup active;
        static readonly System.Reflection.FieldInfo ChestObject = AccessTools.Field(typeof(ChestGUI), "_chest_obj");
        readonly AssistantSession session;
        Harmony harmony;
        public Action<Exception> OnError;

        public StorageMarkerPickup(AssistantSession session) { this.session = session; }
        public void Tick()
        {
            if (harmony != null) return;
            var patcher = new Harmony("local.keeper.storage-pickup." + Guid.NewGuid().ToString("N"));
            patcher.Patch(AccessTools.Method(typeof(ChestGUI), "MoveItem",
                new[] { typeof(Item), typeof(int), typeof(bool), typeof(Item), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(StorageMarkerPickup), "BeforeMove"),
                postfix: new HarmonyMethod(typeof(StorageMarkerPickup), "AfterMove"));
            harmony = patcher;
            active = this;
        }
        static void BeforeMove(ChestGUI __instance, Item item, int count, bool to_chest, Item from_bag, out Pickup __state)
        {
            __state = null;
            var owner = active;
            if (owner == null) return;
            try { __state = owner.CapturePickup(__instance, item, count, to_chest, from_bag); }
            catch (Exception ex) { owner.Report(ex); }
        }
        Pickup CapturePickup(ChestGUI __instance, Item item, int count, bool to_chest, Item from_bag)
        {
            if (to_chest || from_bag != null || count <= 0 || item == null || item.IsEmpty()
                || !MainGame.game_started || MainGame.game_starting || !__instance.is_shown) return null;
            var marker = session.Document.markedContainer;
            if (session.IdentityError != null || session.State.activeSaveKey == null || session.State.documentBlocked
                || marker == null || (marker.item ?? session.State.expandedStock) != item.id) return null;
            var storage = ChestObject.GetValue(__instance) as WorldGameObject;
            if (storage == null || storage.obj_def == null || !storage.obj_def.open_in_multiinventory
                || storage.data == null || storage.data.inventory == null || storage.obj_id != marker.objId) return null;
            string id = storage.unique_id.ToString(CultureInfo.InvariantCulture);
            if (id != marker.id) return null;
            // Only the marked chest's own stack counts, not another visible inventory or a bag.
            bool sourceFound = false;
            foreach (var stack in storage.data.inventory)
                if (ReferenceEquals(stack, item)) { sourceFound = true; break; }
            if (!sourceFound) return null;
            return new Pickup
            {
                owner = this, marker = marker, saveKey = session.State.activeSaveKey,
                storageId = id, objectId = storage.obj_id, item = item.id, storageData = storage.data,
                before = Count(storage.data, item.id)
            };
        }
        static long Count(Item storage, string item)
        {
            long count = 0;
            if (storage.inventory != null)
                foreach (var stack in storage.inventory)
                    if (stack != null && stack.id == item && stack.value > 0) count += stack.value;
            return count;
        }
        static void AfterMove(Pickup __state)
        {
            if (__state == null || active != __state.owner) return;
            try { CompletePickup(__state); }
            catch (Exception ex) { __state.owner.Report(ex); }
        }
        static void CompletePickup(Pickup __state)
        {
            long moved = __state.before - Count(__state.storageData, __state.item);
            __state.owner.session.CompleteStoragePickup(__state.marker, __state.saveKey,
                __state.storageId, __state.objectId, __state.item, moved);
        }
        void Report(Exception ex)
        {
            if (OnError != null) OnError(ex);
            else Dispose();
        }
        public void Dispose()
        {
            if (active == this) active = null;
            if (harmony != null) harmony.UnpatchSelf();
            harmony = null;
        }
    }
}
