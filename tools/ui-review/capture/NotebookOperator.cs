using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

sealed class NotebookOperator
{
    const float SessionSeconds = 1200f;
    const float FrameSeconds = 90f;
    const uint BackgroundFlags = 254u | 256u; // Native Cocoa checks and a separate -noaudio operator launch.
    const int MaxActions = 256;
    static readonly WaitForEndOfFrame Frame = new WaitForEndOfFrame();
    static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
    readonly INotebookCapture driver;
    readonly object window;
    readonly string directory, frames, pending, received, stop;
    readonly Action verifyWorld;
    object lastAction;

    [DllImport("__Internal")]
    static extern uint KeeperQABackgroundCheck();

    public NotebookOperator(INotebookCapture driver, object window, string output, string gameRoot, Action verifyWorld)
    {
        this.driver = driver;
        this.window = window;
        this.verifyWorld = verifyWorld;
        directory = Path.Combine(output, "operator");
        frames = Path.Combine(directory, "frames");
        pending = Path.Combine(directory, "command.json");
        received = Path.Combine(directory, ".command-received.json");
        stop = Path.Combine(gameRoot, "stop");
        if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("The private operator directory was not prepared");
        Directory.CreateDirectory(frames);
    }

    static uint VerifyBackground()
    {
        var flags = KeeperQABackgroundCheck();
        if ((flags & BackgroundFlags) != BackgroundFlags || Input.anyKey)
            throw new InvalidOperationException("The QA Cocoa window or physical input guard did not pass");
        return flags;
    }

    NotebookOperatorCommand ReadCommand(string id)
    {
        // All command and journal locations are fixed at launch. Use an atomic
        // same-directory rename to claim a message from the local producer.
        File.Move(pending, received);
        try
        {
            if ((File.GetAttributes(received) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("Invalid command file");
            using (var stream = new FileStream(received, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > NotebookOperatorProtocol.MaxBytes) throw new InvalidDataException("Command is too large");
                var bytes = new byte[NotebookOperatorProtocol.MaxBytes + 1];
                int count = 0;
                while (count < bytes.Length)
                {
                    int read = stream.Read(bytes, count, bytes.Length - count);
                    if (read == 0) break;
                    count += read;
                }
                if (count > NotebookOperatorProtocol.MaxBytes) throw new InvalidDataException("Command is too large");
                return NotebookOperatorProtocol.Read(StrictUtf8.GetString(bytes, 0, count), id);
            }
        }
        finally { File.Delete(received); }
    }

    void Audit(object entry)
    {
        var row = new { frame = Time.frameCount, seconds = Time.realtimeSinceStartup, entry };
        File.AppendAllText(Path.Combine(directory, "audit.jsonl"), JsonConvert.SerializeObject(row) + "\n", StrictUtf8);
    }

    void Publish(string name, object value)
    {
        var target = Path.Combine(directory, name);
        var temp = target + ".tmp";
        File.WriteAllText(temp, JsonConvert.SerializeObject(value, Formatting.Indented), StrictUtf8);
        if (File.Exists(target)) File.Replace(temp, target, null);
        else File.Move(temp, target);
    }

    static object Region(Rect? rect)
    {
        if (!rect.HasValue) return null;
        var box = rect.Value;
        return new { x = Mathf.RoundToInt(box.x), y = Mathf.RoundToInt(box.y), width = Mathf.RoundToInt(box.width),
            height = Mathf.RoundToInt(box.height) };
    }

    void Observe(string id, NotebookOperatorControl[] controls, Rect? scroll, uint cocoaFlags)
    {
        var texture = ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            if (texture.width != Screen.width || texture.height != Screen.height)
                throw new InvalidDataException("Notebook image and control coordinates have different dimensions");
            var file = Path.Combine(frames, id + ".png");
            File.WriteAllBytes(file + ".tmp", texture.EncodeToPNG());
            File.Move(file + ".tmp", file);
        }
        finally { UnityEngine.Object.Destroy(texture); }
        Publish("latest.json", new { protocol = 1, frame = id, engineFrame = Time.frameCount, width = Screen.width,
            height = Screen.height, expiresAfterSeconds = FrameSeconds, controls, scroll = Region(scroll), lastAction });
        Audit(new { kind = "frame", id, controls = controls.Length, cocoaFlags });
    }

    void RecordAction(string id, NotebookOperatorCommand command, string result, bool handled)
    {
        lastAction = new { frame = id, action = command.action, control = command.control == 0 ? (int?)null : command.control,
            command.key, command.steps, command.seconds, textLength = command.text == null ? 0 : command.text.Length,
            result, handled };
        Audit(lastAction);
    }

    public IEnumerator Run()
    {
        string closeReason = "aborted";
        int actions = 0;
        float finishAt = Time.realtimeSinceStartup + SessionSeconds;
        try
        {
            using (var gui = new NotebookOperatorGui(window))
            {
                Time.timeScale = 1f;
                while (Time.realtimeSinceStartup < finishAt && actions < MaxActions)
                {
                    verifyWorld();
                    gui.BeginObservation(driver.Bounds);
                    yield return Frame;
                    var controls = gui.EndObservation();
                    var scroll = gui.Scroll;
                    string id = Guid.NewGuid().ToString("N");
                    Observe(id, controls, scroll, VerifyBackground());
                    float expiry = Mathf.Min(finishAt, Time.realtimeSinceStartup + FrameSeconds);
                    while (!File.Exists(pending) && !File.Exists(stop) && Time.realtimeSinceStartup < expiry)
                        yield return new WaitForSecondsRealtime(.1f);
                    if (File.Exists(stop)) { closeReason = "capture-stopped"; yield break; }
                    if (Time.realtimeSinceStartup >= expiry) continue;

                    actions++;
                    NotebookOperatorCommand command;
                    try { command = ReadCommand(id); }
                    catch (InvalidDataException err)
                    {
                        lastAction = new { frame = id, result = "rejected", reason = err.Message };
                        Audit(lastAction);
                        continue;
                    }
                    catch (JsonException)
                    {
                        lastAction = new { frame = id, result = "rejected", reason = "Invalid command JSON" };
                        Audit(lastAction);
                        continue;
                    }
                    catch (DecoderFallbackException)
                    {
                        lastAction = new { frame = id, result = "rejected", reason = "Invalid command encoding" };
                        Audit(lastAction);
                        continue;
                    }
                    verifyWorld();
                    VerifyBackground();
                    if (command.action == "close")
                    {
                        RecordAction(id, command, "closed", true);
                        closeReason = "operator-closed";
                        yield break;
                    }
                    if (command.action == "wait")
                    {
                        float until = Mathf.Min(finishAt, Time.realtimeSinceStartup + command.seconds);
                        while (Time.realtimeSinceStartup < until && !File.Exists(stop))
                            yield return new WaitForSecondsRealtime(.15f);
                        RecordAction(id, command, "waited", true);
                        continue;
                    }

                    var target = controls.FirstOrDefault(control => control.id == command.control);
                    string kind = command.action == "press" ? "button" : "text";
                    if (command.action == "scroll" ? !scroll.HasValue : target == null || target.kind != kind ||
                        command.action == "key" && !target.focused || command.action == "type" &&
                        target.maxLength >= 0 && command.text.Length > target.maxLength)
                    {
                        RecordAction(id, command, "control-unavailable", false);
                        continue;
                    }
                    gui.Arm(command, target, scroll, driver.Bounds);
                    // A key needs one current Repaint to confirm the same focus;
                    // its next DrawWindow handles the local IMGUI event.
                    for (int attempt = 0; attempt < 4 && !gui.Applied; attempt++) yield return Frame;
                    gui.Disarm();
                    RecordAction(id, command, gui.Applied ? "applied" : "control-changed", gui.Handled);
                    yield return Frame;
                    yield return Frame;
                }
                closeReason = actions >= MaxActions ? "action-limit" : "time-limit";
            }
        }
        finally
        {
            Time.timeScale = 1f;
            Publish("closed.json", new { closed = true, reason = closeReason, actions });
            Audit(new { kind = "closed", reason = closeReason, actions });
        }
    }
}
