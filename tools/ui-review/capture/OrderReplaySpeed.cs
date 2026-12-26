using System;
using System.IO;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using UnityEngine;

// Used only inside the replay's observation loop. Each boosted frame starts and
// ends between audits, with the original scale restored before taking a frame.
sealed class OrderReplaySpeed : IDisposable
{
    const float Rate = 2f;
    const float MaxSeconds = 30f;
    const uint VerifiedBackground = 255u;
    readonly bool enabled;
    readonly string path;
    bool boosted, userInput, unityFocusReported;
    int frames, backgroundChecks;
    uint backgroundFlags;
    string blockedReason;
    float started, seconds;

    [DllImport("__Internal")]
    static extern uint KeeperQABackgroundCheck();

    public OrderReplaySpeed(bool enabled, string path)
    {
        this.enabled = enabled;
        this.path = path;
    }

    public void BeforeFrame(string message, string recipe, bool preparationShown, bool processingShown)
    {
        if (!enabled || blockedReason != null || seconds >= MaxSeconds) return;
        if (!CheckInput()) return;
        if (ButtonProbe.Pending || Time.timeScale != 1f || MainGame.paused || LoadingGUI.is_shown ||
            MainGame.game_starting || Time.unscaledDeltaTime > .05f || message == null) return;
        bool manual = preparationShown && message.StartsWith("Работаю у станка", StringComparison.Ordinal);
        bool automatic = processingShown && message.StartsWith("Готовится · ", StringComparison.Ordinal);
        if (!manual && !automatic) return;
        var player = MainGame.me.player;
        var station = player.components.interaction.nearest;
        if (station == null || station.is_removed || !station.isActiveAndEnabled ||
            !(station.progress > 0f && station.progress < .85f)) return;
        var craft = station.components.craft;
        if (craft == null || !craft.is_crafting || craft.current_craft == null) return;
        if (manual ? !player.components.character.playing_work_animation : craft.current_craft.id != recipe) return;
        if (!CheckBackground()) return;
        started = Time.realtimeSinceStartup;
        boosted = true;
        Time.timeScale = Rate;
    }

    bool CheckInput()
    {
        unityFocusReported |= Application.isFocused;
        if (Input.anyKey)
        {
            userInput = true;
            blockedReason = "input";
        }
        return !userInput;
    }

    bool CheckBackground()
    {
        backgroundChecks++;
        try { backgroundFlags = KeeperQABackgroundCheck(); }
        catch (DllNotFoundException) { blockedReason = "native-check-unavailable"; return false; }
        catch (EntryPointNotFoundException) { blockedReason = "native-check-unavailable"; return false; }
        if (backgroundFlags == VerifiedBackground) return true;
        blockedReason = "background-unverified";
        return false;
    }

    public void AfterFrame()
    {
        if (!boosted) return;
        Time.timeScale = 1f;
        boosted = false;
        frames++;
        seconds += Time.realtimeSinceStartup - started;
        if (CheckInput()) CheckBackground();
    }

    public void Dispose()
    {
        AfterFrame();
        if (enabled)
        {
            if (backgroundChecks == 0 && blockedReason == null) CheckBackground();
            var cocoa = new { checks = backgroundChecks, flags = backgroundFlags, optedIn = (backgroundFlags & 1u) != 0,
                mainThread = (backgroundFlags & 2u) != 0, launchVerified = (backgroundFlags & 4u) != 0,
                prohibitedPolicy = (backgroundFlags & 8u) != 0, inactive = (backgroundFlags & 16u) != 0,
                noKeyWindow = (backgroundFlags & 32u) != 0, inertWindows = (backgroundFlags & 64u) != 0,
                backgroundWindowOrdered = (backgroundFlags & 128u) != 0 };
            File.WriteAllText(path, JsonConvert.SerializeObject(new { rate = Rate, frames, seconds, userInput,
                unityFocusReported, cocoa, blockedReason, maxSeconds = MaxSeconds, restoredScale = Time.timeScale },
                Formatting.Indented));
        }
    }
}
