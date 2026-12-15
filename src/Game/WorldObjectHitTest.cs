using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // Projection, alpha-aware picking and outline ownership. No IMGUI or UI dependencies.
    public sealed class WorldObjectHitTest : IDisposable
    {
        public sealed class ProjectedObject
        {
            public WorldObjectRegistry.Entry entry;
            public SpriteRenderer[] renderers;
            public Rect rect;
            public float depth;
        }
        // The renderer publishes exactly the rectangles it painted, in draw order.
        public struct Caption
        {
            public WorldGameObject obj;
            public Rect rect;
            public float extraGap;
            public Caption(WorldGameObject obj, Rect rect, float extraGap = 0)
            { this.obj = obj; this.rect = rect; this.extraGap = extraGap; }
        }
        readonly List<ProjectedObject> objects = new List<ProjectedObject>();
        readonly ReadOnlyCollection<ProjectedObject> view;
        readonly WorldSpriteOutline outline;
        public IList<ProjectedObject> Objects { get { return view; } }

        public WorldObjectHitTest(Action<string> log)
        {
            outline = new WorldSpriteOutline(log);
            view = objects.AsReadOnly();
        }
        public void Refresh(IList<WorldObjectRegistry.Entry> entries, Camera camera)
        {
            objects.Clear();
            foreach (var entry in entries)
            {
                if (entry.obj == null) continue;
                var point = camera.WorldToViewportPoint(entry.obj.transform.position);
                if (point.z <= 0 || point.x < -.15f || point.x > 1.15f || point.y < -.15f || point.y > 1.15f) continue;
                var item = new ProjectedObject { entry = entry, renderers = entry.ReadRenderers() };
                if (Project(item, camera)) objects.Add(item);
            }
            objects.Sort((left, right) => left.depth.CompareTo(right.depth));
        }
        public void Update(Camera camera)
        {
            foreach (var item in objects) Project(item, camera);
        }
        public ProjectedObject HitSprite(Vector2 mouse, Camera camera)
        {
            ProjectedObject hover = null;
            foreach (var item in objects)
            {
                if (item.rect.width <= 0 || !item.rect.Contains(mouse)) continue;
                foreach (var renderer in item.renderers)
                    if (WorldSpriteOutline.Usable(renderer) && outline.Hit(renderer, mouse, camera))
                    {
                        if (hover == null || item.depth < hover.depth) hover = item;
                        break;
                    }
            }
            return hover;
        }
        public ProjectedObject HitCaption(IList<Caption> captions, Vector2 guiMouse, ProjectedObject hovered, float gap,
            Camera camera = null)
        {
            // Reverse order matches overlapping captions, including hover drawn on top.
            for (int i = captions.Count - 1; i >= 0; i--)
            {
                var caption = captions[i];
                if (caption.obj == null || !caption.rect.Contains(guiMouse)) continue;
                var item = Find(caption.obj);
                if (item != null) return item;
            }
            if (hovered != null && hovered.entry.obj != null)
                foreach (var caption in captions)
                {
                    if (caption.obj != hovered.entry.obj) continue;
                    var item = Find(caption.obj);
                    if (item == null) continue;
                    var body = new Rect(item.rect.xMin, Screen.height - item.rect.yMax, item.rect.width, item.rect.height);
                    if (!CaptionGap(caption.rect, body, gap + caption.extraGap).Contains(guiMouse)) continue;
                    // Crossing a moved caption's larger gap must not steal
                    // a sprite hit from a neighboring object.
                    if (camera != null && caption.extraGap > 0)
                        return HitSprite(new Vector2(guiMouse.x, Screen.height - guiMouse.y), camera) ?? item;
                    return item;
                }
            return null;
        }
        static Rect CaptionGap(Rect caption, Rect body, float limit)
        {
            float left = Mathf.Max(caption.xMin, body.xMin), right = Mathf.Min(caption.xMax, body.xMax);
            float top = Mathf.Max(caption.yMin, body.yMin), bottom = Mathf.Min(caption.yMax, body.yMax);
            if (right > left && bottom <= top && top - bottom <= limit)
                return Rect.MinMaxRect(left, bottom, right, top);
            if (bottom > top && right <= left && left - right <= limit)
                return Rect.MinMaxRect(right, top, left, bottom);
            return new Rect();
        }
        ProjectedObject Find(WorldGameObject obj)
        {
            foreach (var item in objects)
                if (item.entry.obj == obj && item.rect.width > 0) return item;
            return null;
        }
        bool Project(ProjectedObject item, Camera camera)
        {
            item.rect = new Rect();
            var obj = item.entry.obj;
            if (obj == null || !obj.gameObject.activeInHierarchy || obj.is_removed || obj.is_dead) return false;
            if (item.entry.gardenBed && item.entry.objectId != obj.obj_id) return false;
            bool found = false;
            var bounds = new Bounds();
            foreach (var renderer in item.renderers)
                if (WorldSpriteOutline.Usable(renderer))
                {
                    Bounds visual;
                    if (!outline.VisualBounds(renderer, out visual)) continue;
                    if (!found) { bounds = visual; found = true; }
                    else bounds.Encapsulate(visual);
                }
            if (!found) return false;
            var min = camera.WorldToScreenPoint(bounds.min);
            var max = camera.WorldToScreenPoint(bounds.max);
            item.depth = camera.WorldToScreenPoint(bounds.center).z;
            if (item.depth <= 0) return false;
            item.rect = Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
            if (!item.rect.Overlaps(new Rect(0, 0, Screen.width, Screen.height))) { item.rect = new Rect(); return false; }
            return true;
        }
        public void Show(ProjectedObject hover)
        {
            outline.Show(hover == null ? null : hover.entry.obj, hover == null ? null : hover.renderers);
        }
        public void Hide() { outline.Hide(); }
        public void Dispose()
        {
            objects.Clear();
            outline.Dispose();
        }
    }
}
