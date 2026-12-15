using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using UnityEngine;

public static class StorageTitleEditorTests
{
    static int assertions;
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static void Set(object owner, string field, object value) { owner.GetType().GetField(field, Private).SetValue(owner, value); }
    static object Get(object owner, string field) { return owner.GetType().GetField(field, Private).GetValue(owner); }
    static void Call(object owner, string method) { owner.GetType().GetMethod(method, Private).Invoke(owner, null); }
    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "KeeperTitleTests-" + Guid.NewGuid().ToString("N"));
        var session = new AssistantSession(root, null);
        session.BindWorld(true, root, "1", 42);
        var editor = new StorageTitleEditor(session, message => { });
        int opened = 0;
        editor.OnOpened = obj => { if (obj.unique_id == 123) opened++; };
        var storage = new WorldGameObject { unique_id = 123, obj_def = new ObjectDefinition { open_in_multiinventory = true } };
        var chest = new ChestGUI(storage);
        GUIElements.me = new GUIElements { chest = chest };
        var original = new UILabel { text = "Chest", enabled = false, trueTypeFont = new Font(), fontSize = 20 };
        var title = new UILabel { text = "Chest" };
        var input = new UIInput { label = title };
        Set(editor, "chest", chest); Set(editor, "storage", storage);
        Set(editor, "worldKey", session.State.activeSaveKey); Set(editor, "uniqueId", "123");
        Set(editor, "original", original); Set(editor, "originalEnabled", true);
        Set(editor, "title", title); Set(editor, "input", input); Set(editor, "vanilla", "Chest");
        editor.Tick();
        Assert(title.text == "Chest", "unrenamed header starts with the native name");
        ItemLabels.Language = "ru";
        original.text = "Сундук";
        original.trueTypeFont = new Font(); original.fontSize = 24;
        editor.Tick();
        Assert(title.text == "Сундук" && title.trueTypeFont == original.trueTypeFont && title.fontSize == 24,
            "open chest follows native language and font changes");
        original.text = "Обновлённый сундук";
        original.trueTypeFont = new Font();
        editor.Tick();
        Assert(title.text == original.text && title.trueTypeFont == original.trueTypeFont,
            "a localizer running later in the frame is picked up on the next Tick");
        session.RenameStorage("123", "Руда");
        ItemLabels.Language = "en"; original.text = "Chest";
        editor.Tick();
        Assert(title.text == "Руда", "language changes preserve the custom name");
        session.RenameStorage("123", ""); editor.Tick();
        Assert(title.text == "Chest", "clearing custom name uses the current native title");

        Call(editor, "Begin");
        input.value = "Перед перезагрузкой";
        // Native deselection can submit synchronously. It must not commit twice.
        input.onSubmit.Add(() => typeof(StorageTitleEditor).GetMethod("Finish", Private).Invoke(editor, new object[] { true }));
        editor.PrepareHandoff();
        Assert(session.StorageName("123") == "Перед перезагрузкой", "draft text is saved before handoff capture");
        Assert(!title.gameObject.activeInHierarchy && !input.isSelected && !input.enabled && original.enabled,
            "handoff immediately deactivates native input and restores the original header");
        var captured = new AssistantSession(root, session.Capture());
        Assert(captured.StorageName("123") == "Перед перезагрузкой", "committed draft is present in the new session");
        input.value = "Во время ожидания";
        typeof(StorageTitleEditor).GetMethod("Handle", Private).Invoke(editor, new object[] { new Action(() => Call(editor, "Begin")) });
        input.Submit();
        Assert(!input.isSelected && session.StorageName("123") == "Перед перезагрузкой",
            "queued native click/submit after suspension cannot change the old state");
        editor.Dispose();

        // Inject a native Tooltip.Hide failure inside the real ReleaseHeader.
        // Retry uses the real Attach path, not a newly constructed editor.
        chest.chest_panel.widgets = new[] { new BaseInventoryWidget { inventory_data = storage.data, header_label = original } };
        editor.Tick();
        Assert(opened == 1, "discovery sees the live chest when its native panel opens");
        Call(editor, "Begin");
        ((UIInput)Get(editor, "input")).value = "Unexpected";
        chest.chest_panel.widgets[0].inventory_data = new object();
        var oldName = session.StorageName("123");
        typeof(StorageTitleEditor).GetMethod("Finish", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(editor, new object[] { true });
        Assert(session.StorageName("123") == oldName, "late submit after rebind does not rename the wrong chest");
        editor.Tick();
        Assert(Get(editor, "title") == null && original.enabled, "recycled rows release the previous chest header");
        chest.chest_panel.widgets[0].inventory_data = storage.data;
        editor.Tick();
        title = (UILabel)Get(editor, "title"); input = (UIInput)Get(editor, "input");
        Call(editor, "Begin");
        Set(editor, "renameHint", new Tooltip { failHide = true });
        int unpatches = HarmonyLib.Harmony.Unpatches;
        try { editor.Dispose(); throw new Exception("expected header cleanup failure"); }
        catch (InvalidOperationException) { }
        Assert(HarmonyLib.Harmony.Unpatches == unpatches + 1 && Get(editor, "harmony") == null,
            "ReleaseHeader failure still unpatches Harmony and clears its active reference");
        Assert(!title.gameObject.activeInHierarchy && !input.isSelected && !input.enabled && original.enabled,
            "failed tooltip cleanup still disables native input and restores the original title");
        editor.Tick();
        var activeField = typeof(StorageTitleEditor).GetField("active", BindingFlags.Static | BindingFlags.NonPublic);
        Assert(ReferenceEquals(activeField.GetValue(null), editor) && Get(editor, "harmony") != null
            && !ReferenceEquals(title, Get(editor, "title")), "retry completes cleanup and reattaches the same editor");
        int afterRetry = opened;
        activeField.SetValue(null, null);
        editor.Tick();
        Assert(ReferenceEquals(activeField.GetValue(null), editor), "an active Tick restores ownership even with an existing Harmony instance");
        Assert(opened == afterRetry, "a chest left open is not rediscovered on each Tick");
        Call(editor, "Begin");
        bool allowChest = (bool)typeof(StorageTitleEditor).GetMethod("BeforeChestUpdate", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { chest });
        Assert(!allowChest, "recovered editor again suppresses chest shortcuts while typing");
        input = (UIInput)Get(editor, "input"); input.value = "После восстановления";
        input.Submit();
        Assert(session.StorageName("123") == "После восстановления", "recovered native submit saves the new name");
        HarmonyLib.Harmony.failUnpatch = true;
        try { editor.Dispose(); throw new Exception("expected unpatch failure"); }
        catch (InvalidOperationException) { }
        Assert(Get(editor, "harmony") == null && Get(editor, "retiringHarmony") != null,
            "a failed unpatch is retained separately for retry");
        editor.Tick();
        Assert(Get(editor, "retiringHarmony") == null && ReferenceEquals(activeField.GetValue(null), editor),
            "retry removes the old hook before installing a new one");
        editor.Dispose();
        Console.WriteLine(assertions + " storage title assertions passed");
        return 0;
    }
}

// NGUI/Unity boundary doubles: real header lifecycle and AssistantSession run above.
namespace UnityEngine
{
    public class Object
    {
        public static GameObject Instantiate(GameObject go, Transform parent, bool world) { return new GameObject(); }
        public static void Destroy(Object obj) { }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class GameObject : Object
    {
        public string name;
        public int layer;
        public bool activeInHierarchy = true;
        public readonly Transform transform = new Transform();
        public GameObject() { }
        public GameObject(string name) { this.name = name; }
        public void SetActive(bool value) { activeInHierarchy = value; }
        public T[] GetComponents<T>() { return new T[0]; }
        public T GetComponent<T>() where T : new() { return new T(); }
        public T AddComponent<T>() where T : new() { return new T(); }
    }
    public class Transform { public Transform parent; public Vector3 localPosition; public void SetParent(Transform p, bool world) { parent = p; } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct Vector2 { public float x, y; }
    public class Font { }
    public class Sprite { }
    public struct Color { }
    public enum FontStyle { Normal, Bold }
    public enum KeyCode { Return, KeypadEnter, Escape }
    public static class Input { public static bool GetKeyDown(KeyCode key) { return false; } }
    public static class Time { public static int frameCount; }
    public static class Mathf { public static float Min(float a, float b) { return Math.Min(a, b); } }
}
public class UIFont { }
public class UILabel : MonoBehaviour
{
    public enum Overflow { ShrinkContent }
    public string text;
    public UIFont bitmapFont;
    public Font trueTypeFont;
    public int fontSize, maxLineCount, depth, spacingX, spacingY;
    public FontStyle fontStyle;
    public bool supportEncoding;
    public Overflow overflowMethod;
    public Color color;
    public Vector3[] localCorners = new Vector3[4];
    public Vector2 printedSize;
}
public class UIInput : MonoBehaviour
{
    public enum OnReturnKey { Submit }
    public UILabel label;
    public string value, savedAs, defaultText;
    public int characterLimit;
    public bool selectAllTextOnFocus;
    public Color activeTextColor;
    public OnReturnKey onReturnKey;
    public readonly List<Action> onSubmit = new List<Action>();
    bool selected;
    public bool isSelected { get { return selected; } set { bool submit = selected && !value; selected = value; if (submit) Submit(); } }
    public void Submit() { foreach (var action in onSubmit) action(); }
}
public static class EventDelegate { public static void Add(List<Action> list, Action action) { list.Add(action); } }
public class UI2DSprite : MonoBehaviour { public Sprite sprite2D; public object material, shader; public int width, height, depth; }
public class Tooltip : MonoBehaviour
{
    public WidgetsBubbleGUI.Alignment alignment;
    public bool available, failHide;
    public void Hide() { if (failHide) { failHide = false; throw new InvalidOperationException("tooltip cleanup"); } }
    public void SetText(string text, UITextStyles.TextStyle style) { }
}
public static class WidgetsBubbleGUI { public enum Alignment { Center } }
public static class UITextStyles { public enum TextStyle { DialogText } }
public static class NGUITools { public static void AddWidgetCollider(GameObject go) { } }
public class UIEventListener
{
    public Action<GameObject> onClick;
    public static UIEventListener Get(GameObject go) { return new UIEventListener(); }
}
public class Item { public Item(string id) { } public string GetIcon() { return "pen"; } }
public static class EasySpritesCollection { public static Sprite GetSprite(string id, bool a, string b) { return null; } }
public class ChestPanel
{
    public BaseInventoryWidget[] widgets = new BaseInventoryWidget[0];
    public T[] GetComponentsInChildren<T>() { return typeof(T) == typeof(BaseInventoryWidget) ? (T[])(object)widgets : new T[0]; }
}
public class BaseInventoryWidget { public object inventory_data; public UILabel header_label; }
public class BaseItemCellGUI { public BaseItemCellGUI x1; public UI2DSprite icon; }
public class ChestGUI
{
    readonly WorldGameObject _chest_obj;
    public bool is_shown = true, is_shown_and_top = true;
    public ChestPanel chest_panel = new ChestPanel();
    public ChestGUI(WorldGameObject obj) { _chest_obj = obj; }
    public void Update() { GC.KeepAlive(_chest_obj); }
}
public class WorldGameObject { public long unique_id; public ObjectDefinition obj_def; public object data = new object(); }
public class ObjectDefinition { public bool open_in_multiinventory; }
public class GUIElements { public static GUIElements me; public ChestGUI chest; }
public static class MainGame { public static bool game_started = true, game_starting; }
namespace KeeperAssistantMod.Game { public static class ItemLabels { public static string Language = "en"; } }
namespace HarmonyLib
{
    public class Harmony
    {
        public static int Patches, Unpatches;
        public static bool failUnpatch;
        public Harmony(string id) { }
        public void Patch(MethodInfo method, HarmonyMethod prefix) { Patches++; }
        public void UnpatchSelf() { if (failUnpatch) { failUnpatch = false; throw new InvalidOperationException("unpatch failed"); } Unpatches++; }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type, string method) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
}
