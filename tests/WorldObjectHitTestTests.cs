using System;
using System.Collections.Generic;
using KeeperAssistantMod.Game;
using UnityEngine;

public static class WorldObjectHitTestTests
{
    static int assertions;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static WorldObjectRegistry.Entry Entry(float depth)
    {
        return new WorldObjectRegistry.Entry
        {
            obj = new WorldGameObject { transform = new Transform { position = new Vector3(50, 110, depth) } },
            renderers = new[] { new SpriteRenderer { bounds = new Bounds(new Vector3(40, 100, depth), new Vector3(60, 120, depth)) } }
        };
    }
    public static int Main()
    {
        var picker = new WorldObjectHitTest(message => { });
        var camera = new Camera();
        var near = Entry(1); var far = Entry(2); var offscreen = Entry(1); var behind = Entry(-1);
        offscreen.obj.transform.position = new Vector3(2000, 100, 1);
        var entries = new[] { far, near, offscreen, behind };
        picker.Refresh(entries, camera);
        Assert(picker.Objects.Count == 2 && picker.Objects[0].entry == near, "visible objects are sorted by camera depth");
        Assert(offscreen.reads == 0 && behind.reads == 0, "offscreen/behind objects never scan renderer children");
        var mouse = new Vector2(50, 110);
        Assert(picker.HitSprite(mouse, camera).entry == near, "overlapping opaque sprites select the nearest object");
        near.renderers[0].hit = false;
        Assert(picker.HitSprite(mouse, camera).entry == far, "transparent pixels let a deeper sprite receive hover");
        far.renderers[0].hit = false;
        Assert(picker.HitSprite(mouse, camera) == null, "transparent pixels in all sprites do not produce a hover");
        near.renderers[0].hit = far.renderers[0].hit = true;

        var captionRect = new Rect(35, 648, 30, 26);
        var captions = new List<WorldObjectHitTest.Caption>
        {
            new WorldObjectHitTest.Caption(far.obj, captionRect), new WorldObjectHitTest.Caption(near.obj, captionRect)
        };
        var old = picker.Objects[0];
        Assert(picker.HitCaption(captions, new Vector2(50, 650), null, 8).entry == near, "caption picking reverses the actual draw order");
        captions.Reverse();
        Assert(picker.HitCaption(captions, new Vector2(50, 650), null, 8).entry == far, "top-painted caption wins independently of sprite depth");
        picker.Refresh(entries, camera);
        Assert(picker.HitCaption(captions, new Vector2(50, 650), null, 8) != old, "painted captions resolve to the new projected objects after a scan");
        Assert(picker.HitCaption(captions, new Vector2(50, 677), old, 8).entry == near, "hover survives the small gap between caption and body across a scan");
        Assert(picker.HitCaption(captions, new Vector2(50, 677), null, 8) == null, "the gap never creates a new hover by itself");
        Assert(picker.HitCaption(captions, new Vector2(50, 677), old, 4) == null, "a gap larger than the configured scale is excluded");
        var neighbor = Entry(3);
        neighbor.obj.transform.position = new Vector3(50, 143, 3);
        neighbor.renderers[0].bounds = new Bounds(new Vector3(45, 140, 3), new Vector3(55, 146, 3));
        picker.Refresh(new[] { near, neighbor }, camera);
        captions.Clear();
        captions.Add(new WorldObjectHitTest.Caption(near.obj, new Rect(35, 620, 30, 26), 28));
        Assert(picker.HitCaption(captions, new Vector2(50, 625), null, 8, camera).entry == near,
            "The entire shifted painted caption remains an exact hit target");
        Assert(picker.HitCaption(captions, new Vector2(50, 664), old, 8, camera).entry == near &&
            picker.HitCaption(captions, new Vector2(50, 664), null, 8, camera) == null,
            "The longer bridge retains an existing hover without creating a new hover");
        Assert(picker.HitCaption(captions, new Vector2(50, 657), old, 8, camera).entry == neighbor,
            "A shifted caption's extra gap cannot steal an adjacent opaque sprite hit");
        captions[0] = new WorldObjectHitTest.Caption(near.obj, new Rect(35, 730, 30, 26), 33);
        Assert(picker.HitCaption(captions, new Vector2(50, 718), old, 8, camera).entry == near &&
            picker.HitCaption(captions, new Vector2(50, 718), null, 8, camera) == null,
            "A lower plaque keeps the mouse bridge between the sprite and its painted bounds");
        captions[0] = new WorldObjectHitTest.Caption(near.obj, new Rect(80, 679, 30, 26), 20);
        Assert(picker.HitCaption(captions, new Vector2(70, 690), old, 8, camera).entry == near &&
            picker.HitCaption(captions, new Vector2(70, 676), old, 8, camera) == null,
            "A side plaque keeps an orthogonal bridge confined to the shared sprite height");
        picker.Refresh(entries, camera);
        near.obj.is_removed = true;
        picker.Update(camera);
        Assert(picker.HitSprite(mouse, camera).entry == far, "removed objects stop receiving sprite hits immediately");
        captions.Clear(); captions.Add(new WorldObjectHitTest.Caption(near.obj, captionRect));
        Assert(picker.HitCaption(captions, new Vector2(50, 650), old, 8) == null, "stale captions cannot resurrect removed objects");
        far.renderers[0].bounds = new Bounds(new Vector3(2000, 100, 2), new Vector3(2020, 120, 2));
        picker.Update(camera);
        Assert(picker.HitSprite(mouse, camera) == null, "projection updates screen bounds between scans");
        var bed = Entry(1);
        bed.gardenBed = true;
        bed.objectId = bed.obj.obj_id = "garden_wheat";
        picker.Refresh(new[] { bed }, camera);
        Assert(picker.HitSprite(mouse, camera).entry == bed, "an active crop can be hit");
        bed.obj.obj_id = "garden_wheat_ready";
        picker.Update(camera);
        Assert(picker.HitSprite(mouse, camera) == null, "a bed changing stage stops using the previous silhouette");
        bed.objectId = bed.obj.obj_id;
        picker.Refresh(new[] { bed }, camera);
        Assert(picker.HitSprite(mouse, camera).entry == bed, "the mature bed receives hover after the normal refresh");
        picker.Dispose();
        Assert(picker.Objects.Count == 0 && WorldSpriteOutline.Disposals == 1, "disposing clears projected objects and outline resources together");
        near.obj.is_removed = false;
        picker.Refresh(new[] { near }, camera);
        picker.Show(picker.Objects[0]); picker.Hide();
        Assert(WorldSpriteOutline.Shown == near.obj && WorldSpriteOutline.Hides == 1, "the same picker can own outlines again after cleanup");
        picker.Dispose();
        Console.WriteLine(assertions + " world hit-test assertions passed");
        return 0;
    }
}

// Projection and selection run from production source; replace only the game/Unity boundary.
public class WorldGameObject
{
    public bool is_removed, is_dead;
    public string obj_id;
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public UnityEngine.Transform transform;
}
namespace KeeperAssistantMod.Game
{
    public class WorldObjectRegistry
    {
        public class Entry
        {
            public WorldGameObject obj;
            public string objectId;
            public bool gardenBed;
            public UnityEngine.SpriteRenderer[] renderers;
            public int reads;
            public UnityEngine.SpriteRenderer[] ReadRenderers() { reads++; return renderers; }
        }
    }
    public class WorldSpriteOutline
    {
        public static int Disposals, Hides;
        public static WorldGameObject Shown;
        public WorldSpriteOutline(Action<string> log) { }
        public static bool Usable(UnityEngine.SpriteRenderer renderer) { return renderer.enabled; }
        public bool VisualBounds(UnityEngine.SpriteRenderer renderer, out UnityEngine.Bounds bounds) { bounds = renderer.bounds; return true; }
        public bool Hit(UnityEngine.SpriteRenderer renderer, UnityEngine.Vector2 mouse, UnityEngine.Camera camera) { return renderer.hit; }
        public void Show(WorldGameObject obj, UnityEngine.SpriteRenderer[] renderers) { Shown = obj; }
        public void Hide() { Hides++; }
        public void Dispose() { Disposals++; }
    }
}
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin { get { return x; } } public float xMax { get { return x + width; } }
        public float yMin { get { return y; } } public float yMax { get { return y + height; } }
        public static Rect MinMaxRect(float left, float bottom, float right, float top) { return new Rect(left, bottom, right - left, top - bottom); }
        public bool Contains(Vector2 p) { return p.x >= xMin && p.x < xMax && p.y >= yMin && p.y < yMax; }
        public bool Overlaps(Rect other) { return xMin < other.xMax && other.xMin < xMax && yMin < other.yMax && other.yMin < yMax; }
    }
    public struct Bounds
    {
        public Vector3 min, max;
        public Vector3 center { get { return new Vector3((min.x + max.x) / 2, (min.y + max.y) / 2, (min.z + max.z) / 2); } }
        public Bounds(Vector3 min, Vector3 max) { this.min = min; this.max = max; }
        public void Encapsulate(Bounds other)
        {
            min = new Vector3(Math.Min(min.x, other.min.x), Math.Min(min.y, other.min.y), Math.Min(min.z, other.min.z));
            max = new Vector3(Math.Max(max.x, other.max.x), Math.Max(max.y, other.max.y), Math.Max(max.z, other.max.z));
        }
    }
    public class SpriteRenderer { public Bounds bounds; public bool enabled = true, hit = true; }
    public class GameObject { public bool activeInHierarchy = true; }
    public class Transform { public Vector3 position; }
    public class Camera
    {
        public Vector3 WorldToViewportPoint(Vector3 p) { return new Vector3(p.x / Screen.width, p.y / Screen.height, p.z); }
        public Vector3 WorldToScreenPoint(Vector3 p) { return p; }
    }
    public static class Screen { public static int width = 1000, height = 800; }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
    }
}
