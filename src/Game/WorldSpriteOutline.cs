using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    // Read only the hovered sprite crop, once. The original renderer/material is never modified.
    public sealed class WorldSpriteOutline : IDisposable
    {
        sealed class Art
        {
            public Sprite sprite;
            public Texture2D texture;
            public byte[] alpha;
            public int width, height;
            public Rect opaque;
        }
        sealed class Part { public SpriteRenderer source, outline; }
        readonly Dictionary<Sprite, Art> art = new Dictionary<Sprite, Art>();
        readonly HashSet<Sprite> failed = new HashSet<Sprite>();
        readonly List<Part> parts = new List<Part>();
        readonly Action<string> log;
        Material material;
        WorldGameObject target;
        SpriteRenderer[] sources;
        public WorldSpriteOutline(Action<string> log) { this.log = log; }
        Art Read(Sprite source)
        {
            Art cached;
            if (art.TryGetValue(source, out cached)) return cached;
            if (failed.Contains(source)) return null;
            Texture2D read = null, outline = null;
            RenderTexture buffer = null;
            var previous = RenderTexture.active;
            try
            {
                var crop = source.textureRect;
                int width = Mathf.RoundToInt(crop.width), height = Mathf.RoundToInt(crop.height);
                if (width <= 0 || height <= 0) return null;
                buffer = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                buffer.filterMode = FilterMode.Point;
                Graphics.Blit(source.texture, buffer,
                    new Vector2(crop.width / source.texture.width, crop.height / source.texture.height),
                    new Vector2(crop.x / source.texture.width, crop.y / source.texture.height));
                RenderTexture.active = buffer;
                read = new Texture2D(width, height, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                var pixels = read.GetPixels32();
                var alpha = new byte[pixels.Length];
                int left = width, bottom = height, right = -1, top = -1;
                for (int i = 0; i < alpha.Length; i++)
                {
                    alpha[i] = pixels[i].a;
                    if (alpha[i] <= 32) continue;
                    int x = i % width, y = i / width;
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    bottom = Math.Min(bottom, y); top = Math.Max(top, y);
                }
                var edge = new Color32[(width + 2) * (height + 2)];
                for (int y = 0; y < height + 2; y++)
                    for (int x = 0; x < width + 2; x++)
                    {
                        int sx = x - 1, sy = y - 1;
                        if (Opaque(alpha, width, height, sx, sy)) continue;
                        if (Opaque(alpha, width, height, sx - 1, sy) || Opaque(alpha, width, height, sx + 1, sy)
                            || Opaque(alpha, width, height, sx, sy - 1) || Opaque(alpha, width, height, sx, sy + 1))
                            edge[y * (width + 2) + x] = new Color32(255, 203, 102, 255);
                    }
                outline = new Texture2D(width + 2, height + 2, TextureFormat.RGBA32, false);
                outline.name = "Keeper outline: " + source.name;
                outline.hideFlags = HideFlags.HideAndDontSave;
                outline.filterMode = FilterMode.Point;
                outline.wrapMode = TextureWrapMode.Clamp;
                outline.SetPixels32(edge);
                outline.Apply(false, true);
                var pivot = source.pivot - source.textureRectOffset + Vector2.one;
                var sprite = Sprite.Create(outline, new Rect(0, 0, width + 2, height + 2),
                    new Vector2(pivot.x / (width + 2), pivot.y / (height + 2)), source.pixelsPerUnit);
                cached = new Art { sprite = sprite, texture = outline, alpha = alpha, width = width, height = height,
                    opaque = right < left ? new Rect() : Rect.MinMaxRect(left, bottom, right + 1, top + 1) };
                art.Add(source, cached);
                return cached;
            }
            catch (Exception ex)
            {
                failed.Add(source);
                if (outline != null) UnityEngine.Object.Destroy(outline);
                if (log != null) log("World outline " + source.name + ": " + ex.Message);
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                if (buffer != null) RenderTexture.ReleaseTemporary(buffer);
                if (read != null) UnityEngine.Object.Destroy(read);
            }
        }
        static bool Opaque(byte[] alpha, int width, int height, int x, int y)
        {
            return x >= 0 && x < width && y >= 0 && y < height && alpha[y * width + x] > 32;
        }
        public bool Hit(SpriteRenderer renderer, Vector2 mouse, Camera camera)
        {
            var source = renderer.sprite;
            var data = Read(source);
            if (data == null) return false;
            float depth = camera.WorldToScreenPoint(renderer.bounds.center).z;
            var point = renderer.transform.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(mouse.x, mouse.y, depth)));
            float x = renderer.flipX ? -point.x : point.x, y = renderer.flipY ? -point.y : point.y;
            var pixel = new Vector2(x, y) * source.pixelsPerUnit + source.pivot - source.textureRectOffset;
            return Opaque(data.alpha, data.width, data.height, Mathf.FloorToInt(pixel.x), Mathf.FloorToInt(pixel.y));
        }
        public bool VisualBounds(SpriteRenderer renderer, out Bounds bounds)
        {
            bounds = renderer.bounds;
            var source = renderer.sprite;
            var data = Read(source);
            if (data == null) return true;
            if (data.opaque.width <= 0 || data.opaque.height <= 0) return false;
            // Transparent atlas padding is not part of the station's visible silhouette.
            Vector2 offset = source.textureRectOffset - source.pivot;
            Vector2 min = (data.opaque.min + offset) / source.pixelsPerUnit;
            Vector2 max = (data.opaque.max + offset) / source.pixelsPerUnit;
            if (renderer.flipX) { float value = min.x; min.x = -max.x; max.x = -value; }
            if (renderer.flipY) { float value = min.y; min.y = -max.y; max.y = -value; }
            bounds = new Bounds(renderer.transform.TransformPoint(new Vector3(min.x, min.y, 0)), Vector3.zero);
            bounds.Encapsulate(renderer.transform.TransformPoint(new Vector3(max.x, min.y, 0)));
            bounds.Encapsulate(renderer.transform.TransformPoint(new Vector3(min.x, max.y, 0)));
            bounds.Encapsulate(renderer.transform.TransformPoint(new Vector3(max.x, max.y, 0)));
            return true;
        }
        public void Show(WorldGameObject obj, SpriteRenderer[] renderers)
        {
            if (target != obj || obj != null && !ReferenceEquals(sources, renderers) && !sources.SequenceEqual(renderers))
            {
                Hide();
                target = obj;
                if (obj == null) return;
                sources = renderers;
                if (material == null) material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };
                foreach (var source in renderers)
                {
                    if (!Usable(source)) continue;
                    var go = new GameObject("KeeperAssistant_WorldOutline");
                    go.layer = source.gameObject.layer;
                    go.transform.SetParent(source.transform, false);
                    var renderer = go.AddComponent<SpriteRenderer>();
                    renderer.sharedMaterial = material;
                    parts.Add(new Part { source = source, outline = renderer });
                }
            }
            foreach (var part in parts)
            {
                var source = part.source;
                if (!Usable(source)) { part.outline.enabled = false; continue; }
                var data = Read(source.sprite);
                part.outline.enabled = data != null;
                if (data == null) continue;
                part.outline.sprite = data.sprite;
                part.outline.flipX = source.flipX;
                part.outline.flipY = source.flipY;
                part.outline.sortingLayerID = source.sortingLayerID;
                part.outline.sortingOrder = source.sortingOrder + 1;
            }
        }
        public static bool Usable(SpriteRenderer renderer)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.sprite == null || renderer.color.a < .1f) return false;
            return !renderer.gameObject.name.StartsWith("KeeperAssistant_", StringComparison.OrdinalIgnoreCase)
                && !Effect(renderer.gameObject.name) && !Effect(renderer.sprite.name) && !Effect(renderer.sortingLayerName);
        }
        static bool Effect(string name)
        {
            return name.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("shdw", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("light", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        public void Hide()
        {
            foreach (var part in parts)
                if (part.outline != null) { part.outline.gameObject.SetActive(false); UnityEngine.Object.Destroy(part.outline.gameObject); }
            parts.Clear();
            target = null;
            sources = null;
        }
        public void Dispose()
        {
            Hide();
            foreach (var data in art.Values) { UnityEngine.Object.Destroy(data.sprite); UnityEngine.Object.Destroy(data.texture); }
            art.Clear();
            failed.Clear();
            if (material != null) UnityEngine.Object.Destroy(material);
            material = null;
        }
    }
}
