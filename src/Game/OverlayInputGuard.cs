using System;
using System.Collections.Generic;
using HarmonyLib;
using KeeperAssistantMod.UI;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // IMGUI Event.Use() cannot consume the game's separately polled input.
    public sealed class OverlayInputGuard : IDisposable
    {
        static readonly List<OverlayInputGuard> guards = new List<OverlayInputGuard>();
        static Harmony harmony;
        readonly Func<Vector2, bool> containsPointer;
        readonly Func<bool> navigating;
        static bool readingDirection;
        internal static Vector2 ReadDirection()
        {
            readingDirection = true;
            try { return LazyInput.GetDirection(); }
            finally { readingDirection = false; }
        }
        readonly Func<bool> ownsEscape;
        readonly OverlayPointerCapture capture = new OverlayPointerCapture();
        int escapeFrame = -1;
        bool escapeHeld;
        bool active, disposed;

        public OverlayInputGuard(Func<Vector2, bool> containsPointer, Func<bool> ownsEscape, Func<bool> navigating = null)
        {
            this.containsPointer = containsPointer;
            this.navigating = navigating;
            this.ownsEscape = ownsEscape;
        }
        // Initialize prepares a candidate before the host accepts it. Only Tick
        // belongs to the active runtime, so installing global hooks is deferred.
        public void Activate()
        {
            if (active || disposed) return;
            if (harmony == null)
            {
                var patcher = new Harmony("local.keeper.pointer." + Guid.NewGuid().ToString("N"));
                try
                {
                    patcher.Patch(AccessTools.Method(typeof(UICamera), "ProcessEvents"),
                        prefix: new HarmonyMethod(typeof(OverlayInputGuard), "BeforeEvents"),
                        finalizer: new HarmonyMethod(typeof(OverlayInputGuard), "AfterEvents"));
                    patcher.Patch(AccessTools.Method(typeof(LazyInput), "GetDirection"),
                        prefix: new HarmonyMethod(typeof(OverlayInputGuard), "BeforeDirection"));
                    patcher.Patch(AccessTools.Method(typeof(LazyInput), "GetKey"),
                        prefix: new HarmonyMethod(typeof(OverlayInputGuard), "BeforeHeld"));
                    patcher.Patch(AccessTools.Method(typeof(LazyInput), "GetKeyDown"),
                        prefix: new HarmonyMethod(typeof(OverlayInputGuard), "BeforeKeyDown"));
                }
                catch
                {
                    patcher.UnpatchSelf();
                    throw;
                }
                harmony = patcher;
            }
            guards.Add(this);
            active = true;
        }
        public void ConsumeEscape()
        {
            escapeFrame = Time.frameCount;
            escapeHeld = true;
        }
        bool BlocksEscape()
        {
            if (escapeFrame == Time.frameCount) return true;
            if (Input.GetKeyDown(KeyCode.Escape)) escapeHeld = ownsEscape();
            else if (!Input.GetKey(KeyCode.Escape)) escapeHeld = false;
            if (escapeHeld) escapeFrame = Time.frameCount;
            return escapeHeld;
        }
        static bool NavigationActive()
        {
            foreach (var guard in guards)
                if (guard.navigating != null && guard.navigating()) return true;
            return false;
        }
        static bool BeforeDirection(ref Vector2 __result)
        {
            if (readingDirection || !NavigationActive()) return true;
            __result = new Vector2(0, 0);
            return false;
        }
        static bool BeforeHeld(GameKey key, ref bool __result)
        {
            if (key == GameKey.LeftClick || key == GameKey.RightClick || key == GameKey.DoubleClick || !NavigationActive())
                return true;
            __result = false;
            return false;
        }
        static bool BeforeKeyDown(GameKey key, ref bool __result)
        {
            if (!BeforeHeld(key, ref __result)) return false;
            if (key != GameKey.IngameMenu && key != GameKey.Back) return true;
            foreach (var guard in guards)
                if (guard.BlocksEscape())
                {
                    __result = false;
                    return false;
                }
            return true;
        }
        bool BlocksPointer()
        {
            var position = Input.mousePosition;
            bool over = containsPointer(new Vector2(position.x, Screen.height - position.y));
            bool pressed = false, held = false;
            for (int button = 0; button < 3; button++)
            {
                pressed |= Input.GetMouseButtonDown(button);
                held |= Input.GetMouseButton(button);
            }
            return capture.Blocks(Time.frameCount, over, pressed, held);
        }
        struct PointerSettings
        {
            public bool changed, mouse, touch;
        }
        static void BeforeEvents(UICamera __instance, out PointerSettings __state)
        {
            __state = new PointerSettings();
            foreach (var guard in guards)
            {
                if (!guard.BlocksPointer()) continue;
                __state.changed = true;
                __state.mouse = __instance.useMouse;
                __state.touch = __instance.useTouch;
                __instance.useMouse = __instance.useTouch = false;
                break;
            }
        }
        // A finalizer also restores camera flags when the game's input handler throws.
        static void AfterEvents(UICamera __instance, PointerSettings __state)
        {
            if (!__state.changed) return;
            __instance.useMouse = __state.mouse;
            __instance.useTouch = __state.touch;
        }
        public void Dispose()
        {
            disposed = true;
            if (active)
            {
                guards.Remove(this);
                active = false;
            }
            // Retry an earlier failed unpatch even after this guard was removed.
            if (guards.Count != 0 || harmony == null) return;
            harmony.UnpatchSelf();
            harmony = null;
        }
    }
}
