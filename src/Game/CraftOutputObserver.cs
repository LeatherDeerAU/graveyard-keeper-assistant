using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace KeeperAssistantMod.Game
{
    // Observe the resolved output of a successful craft in Graveyard Keeper 1.407.
    public sealed class CraftOutputObserver : IDisposable
    {
        sealed class Output
        {
            public GameSave world;
            public readonly Dictionary<string, long> items = new Dictionary<string, long>(StringComparer.Ordinal);
        }

        static CraftOutputObserver active;
        readonly Action<object, IReadOnlyDictionary<string, long>, string> onOutput;
        Harmony harmony;
        public Action<Exception> OnError;

        public CraftOutputObserver(Action<object, IReadOnlyDictionary<string, long>, string> onOutput)
        {
            this.onOutput = onOutput;
        }

        public void Tick()
        {
            if (harmony != null) return;
            var patcher = new Harmony("local.keeper.craft-output." + Guid.NewGuid().ToString("N"));
            try
            {
                patcher.Patch(AccessTools.Method(typeof(CraftComponent), "ProcessFinishedCraft"),
                    transpiler: new HarmonyMethod(typeof(CraftOutputObserver), "ObserveProduction"));
            }
            catch { patcher.UnpatchSelf(); throw; }
            harmony = patcher;
            active = this;
        }

        static IEnumerable<CodeInstruction> ObserveProduction(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var ordinary = AccessTools.Method(typeof(ResModificator), "ProcessItemsListBeforeDrop");
            var quality = AccessTools.Method(typeof(CraftComponent), "DropMultiqualityOutput");
            var completed = AccessTools.Method(typeof(GameSave), "OnFinishedCraft", new[] { typeof(CraftDefinition) });
            if (ordinary == null || quality == null || completed == null ||
                code.Count(i => i.Calls(ordinary)) != 5 || code.Count(i => i.Calls(quality)) != 2 ||
                code.Count(i => i.Calls(completed)) != 1)
                throw new InvalidOperationException("Craft completion no longer matches the Graveyard Keeper 1.407 implementation.");

            var output = generator.DeclareLocal(typeof(Output));
            var capture = AccessTools.Method(typeof(CraftOutputObserver), "CaptureOutput");
            var publish = AccessTools.Method(typeof(CraftOutputObserver), "PublishOutput");
            var longBranches = typeof(OpCodes).GetFields().Where(field => field.FieldType == typeof(OpCode))
                .Select(field => (OpCode)field.GetValue(null)).Where(op => op.OperandType == OperandType.InlineBrTarget)
                .ToDictionary(op => op.Name + ".s", StringComparer.Ordinal);
            foreach (var instruction in code)
            {
                // Extra calls can put an original short branch beyond its byte offset.
                OpCode longBranch;
                if (instruction.opcode.OperandType == OperandType.ShortInlineBrTarget &&
                    longBranches.TryGetValue(instruction.opcode.Name, out longBranch))
                    instruction.opcode = longBranch;
                yield return instruction;
                if (instruction.Calls(ordinary) || instruction.Calls(quality))
                {
                    // Keep a copy of the generated counts before the game distributes or mutates the list.
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Ldloca, output);
                    yield return new CodeInstruction(OpCodes.Call, capture);
                }
                else if (instruction.Calls(completed))
                {
                    // A blocked worker returns before this call, so its attempted output is discarded.
                    yield return new CodeInstruction(OpCodes.Ldloc, output);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, publish);
                }
            }
        }

        static void CaptureOutput(List<Item> items, ref Output output)
        {
            var owner = active;
            if (owner == null || items == null || items.Count == 0) return;
            try
            {
                if (!MainGame.game_started || MainGame.game_starting || MainGame.me == null || MainGame.me.save == null) return;
                if (output == null) output = new Output { world = MainGame.me.save };
                foreach (var item in items)
                {
                    if (item == null || item.value <= 0 || string.IsNullOrEmpty(item.id) || item.is_tech_point) continue;
                    long count;
                    output.items.TryGetValue(item.id, out count);
                    output.items[item.id] = count + item.value;
                }
            }
            catch (Exception ex) { owner.Report(ex); }
        }

        static void PublishOutput(Output output, CraftComponent source)
        {
            var owner = active;
            if (owner == null || output == null || output.items.Count == 0) return;
            try { owner.onOutput(output.world, output.items, source == null || source.current_craft == null ? null : source.current_craft.id); }
            catch (Exception ex) { owner.Report(ex); }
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
