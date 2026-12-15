using System;
using KeeperAssistantMod.UI;

public static class OverlayInputTests
{
    static int assertions;
    static void Assert(bool value, string message)
    {
        if (!value) throw new Exception(message);
        assertions++;
    }
    public static int Main()
    {
        var cursor = new NotebookCursor();
        cursor.Start(); cursor.Measure(3); cursor.Move(2); cursor.Select();
        Assert(cursor.Submit && cursor.Index == 2, "Enter activates the selected row once");
        cursor.Measure(1);
        Assert(cursor.Index == 0 && !cursor.Submit, "Shrinking lists clamp focus and clear activation");
        cursor.Stop(); cursor.Select();
        Assert(!cursor.Active && !cursor.Submit && NotebookCursor.Tab(0, -1) == 3 && NotebookCursor.Tab(3, 1) == 0,
            "Mode exit is inert, tabs wrap both ways");
        var candidate = new KeeperAssistantMod.Game.OverlayInputGuard(p => true, () => false);
        Assert(HarmonyLib.Harmony.Patches == 0, "Preparing a rejected runtime must not install a pointer hook");
        candidate.Dispose();
        Assert(HarmonyLib.Harmony.Unpatches == 0, "Disposing an inactive candidate leaves the active hook alone");
        candidate.Activate();
        Assert(HarmonyLib.Harmony.Patches == 0, "Disposed candidates cannot activate later");
        var active = new KeeperAssistantMod.Game.OverlayInputGuard(p => true, () => false);
        active.Activate();
        active.Activate();
        Assert(HarmonyLib.Harmony.Patches == 4, "Pointer, direction and pressed/held hooks installed once");
        var rejected = new KeeperAssistantMod.Game.OverlayInputGuard(p => true, () => false);
        rejected.Dispose();
        Assert(HarmonyLib.Harmony.Unpatches == 0, "Rejecting a candidate does not remove the old runtime's hook");
        active.Dispose();
        active.Dispose();
        Assert(HarmonyLib.Harmony.Unpatches == 1, "Stopping the active runtime releases the hook exactly once");
        var interrupted = new KeeperAssistantMod.Game.OverlayInputGuard(p => true, () => false);
        interrupted.Activate();
        HarmonyLib.Harmony.FailUnpatch = true;
        try { interrupted.Dispose(); throw new Exception("expected unpatch failure"); }
        catch (InvalidOperationException) { }
        Assert(HarmonyLib.Harmony.Unpatches == 1, "failed unpatch is reported to the caller");
        interrupted.Dispose();
        Assert(HarmonyLib.Harmony.Unpatches == 2, "retry finishes unpatching even after the guard left the active list");
        var restored = new KeeperAssistantMod.Game.OverlayInputGuard(p => true, () => false);
        restored.Activate();
        Assert(HarmonyLib.Harmony.Patches == 12, "a restored window installs fresh pointer and key hooks");
        restored.Dispose();
        var capture = new OverlayPointerCapture();
        Assert(capture.Blocks(1, true, false, false), "Hover/scroll over the notebook stays out of the game UI");
        Assert(!capture.Blocks(2, false, false, false), "Pointer outside the notebook remains available");
        Assert(capture.Blocks(3, true, true, true), "Notebook press is captured");
        Assert(capture.Blocks(4, false, false, true), "Notebook drag stays captured outside its bounds");
        Assert(capture.Blocks(5, false, false, false), "Closing or moving the notebook cannot leak the release");
        Assert(capture.Blocks(5, false, false, false), "All game cameras see the same capture on release");
        Assert(!capture.Blocks(6, false, false, false), "Capture ends after release");
        Assert(!capture.Blocks(7, false, true, true), "Game press outside the notebook remains available");
        Assert(!capture.Blocks(8, true, false, true), "Game drag can cross the notebook without becoming stuck");
        Assert(!capture.Blocks(9, true, false, false), "Game receives the release of its own drag");
        Assert(capture.Blocks(10, true, false, false), "Notebook captures hover again after the game drag");
        Assert(capture.Blocks(11, true, true, false), "Press and release in one frame stay captured");
        Assert(capture.Blocks(11, false, false, false), "A same-frame hidden notebook cannot leak the click");
        Assert(!capture.Blocks(12, false, false, false), "One-frame click does not leave input blocked");
        var reloaded = new OverlayPointerCapture();
        Assert(!reloaded.Blocks(1, true, false, true), "Reload during an existing game drag does not steal it");
        Assert(!reloaded.Blocks(2, true, false, false), "Existing game drag can release after reload");
        Assert(reloaded.Blocks(3, true, false, false), "Reloaded notebook captures the next gesture");
        bool navigating = true;
        using (var guard = new KeeperAssistantMod.Game.OverlayInputGuard(p => false, () => false, () => navigating))
        {
            guard.Activate();
            Assert(!GameHandles(GameKey.Select) && !GameHandles(GameKey.Interaction) && GameHandles(GameKey.LeftClick),
                "Explicit navigation owns game actions but keeps pointer input");
            navigating = false;
            Assert(GameHandles(GameKey.Select) && GameHandles(GameKey.Interaction), "Releasing focus restores game input");
        }
        CheckEscapeOwnership();
        Console.WriteLine(assertions + " overlay input assertions passed");
        return 0;
    }

    static void CheckEscapeOwnership()
    {
        bool menuOpen = true;
        using (var guard = new KeeperAssistantMod.Game.OverlayInputGuard(p => false, () => menuOpen))
        {
            guard.Activate();
            Escape(20, true, true);
            Assert(!GameHandles(GameKey.IngameMenu), "Native polling before IMGUI cannot open the pause menu");
            menuOpen = false;
            Assert(!GameHandles(GameKey.Back), "Every native query sees the same Escape decision in the closing frame");
            Escape(21, false, true);
            Assert(!GameHandles(GameKey.IngameMenu) && GameHandles(GameKey.Interaction),
                "Holding Escape does not leak a menu press or capture another action");
            Escape(22, false, false);
            Assert(GameHandles(GameKey.Back), "The game regains control after release");
            Escape(23, true, true);
            Assert(GameHandles(GameKey.IngameMenu), "A second Escape can pause the game normally");

            menuOpen = true;
            Escape(24, false, false);
            Assert(GameHandles(GameKey.IngameMenu), "Opening the scale menu alone does not suppress native gamepad input");
            Escape(25, true, true);
            guard.ConsumeEscape();
            menuOpen = false;
            Assert(!GameHandles(GameKey.IngameMenu), "IMGUI closing the popup before native polling still consumes Escape");
        }
        Assert(GameHandles(GameKey.IngameMenu), "Stopping the runtime restores native menu input");
    }

    static void Escape(int frame, bool down, bool held)
    {
        UnityEngine.Time.frameCount = frame;
        UnityEngine.Input.escapeDown = down;
        UnityEngine.Input.escapeHeld = held;
    }

    static bool GameHandles(GameKey key)
    {
        var hook = typeof(KeeperAssistantMod.Game.OverlayInputGuard).GetMethod("BeforeKeyDown",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var args = new object[] { key, true };
        return (bool)hook.Invoke(null, args) || (bool)args[1];
    }
}

// Test doubles for the Unity/Harmony boundary. The production guard is compiled
// into this suite; tests observe when it registers and removes its global hook.
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public static class Input
    {
        public static Vector2 mousePosition;
        public static bool escapeDown, escapeHeld;
        public static bool GetKeyDown(KeyCode key) { return escapeDown; }
        public static bool GetKey(KeyCode key) { return escapeHeld; }
        public static bool GetMouseButtonDown(int button) { return false; }
        public static bool GetMouseButton(int button) { return false; }
    }
    public enum KeyCode { Escape }
    public static class Screen { public static int height = 1080; }
    public static class Time { public static int frameCount; }
}
public class UICamera { public bool useMouse = true, useTouch = true; public void ProcessEvents() { } }
public enum GameKey { Back, IngameMenu, Interaction, Select, LeftClick, RightClick, DoubleClick }
public static class LazyInput { public static UnityEngine.Vector2 GetDirection() { return new UnityEngine.Vector2(1,0); } public static bool GetKey(GameKey key) { return true; } public static bool GetKeyDown(GameKey key) { return true; } }
namespace HarmonyLib
{
    public class Harmony
    {
        public static int Patches, Unpatches;
        public static bool FailUnpatch;
        public Harmony(string id) { }
        public void Patch(System.Reflection.MethodInfo original, HarmonyMethod prefix, HarmonyMethod finalizer = null) { Patches++; }
        public void UnpatchSelf()
        {
            if (FailUnpatch) { FailUnpatch = false; throw new InvalidOperationException("unpatch failed"); }
            Unpatches++;
        }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
}
