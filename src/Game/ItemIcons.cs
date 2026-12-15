using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Now;

namespace KeeperAssistantMod.Game
{
    public sealed class ItemIcons
    {
        static readonly FieldInfo nativeDaySprites = typeof(HUD).GetField("_sins_spr_back", BindingFlags.Instance | BindingFlags.NonPublic);
        readonly Sprite[] cycleDaySprites = new Sprite[6];
        HUD cycleHud;
        bool cycleReady;
        readonly KeeperAssistantMod.Features.Recipes.IRecipeLookup catalog;
        readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();
        readonly Dictionary<string, Sprite> portraits = new Dictionary<string, Sprite>();
        readonly Dictionary<MoneyCoin, Sprite> coins = new Dictionary<MoneyCoin, Sprite>();
        readonly HashSet<Sprite> itemSprites = new HashSet<Sprite>();
        readonly Dictionary<Texture2D, Texture2D> displayTextures = new Dictionary<Texture2D, Texture2D>();
        readonly Queue<Texture2D> pendingTextures = new Queue<Texture2D>();
        readonly Action<string> log;
        public ItemIcons(KeeperAssistantMod.Features.Recipes.IRecipeLookup catalog, Action<string> log)
        {
            this.catalog = catalog;
            this.log = log;
        }
        public void Clear()
        {
            cycleHud = null;
            cycleReady = false;
            Array.Clear(cycleDaySprites, 0, cycleDaySprites.Length);
            icons.Clear();
            portraits.Clear();
            coins.Clear();
            itemSprites.Clear();
            pendingTextures.Clear();
            foreach (var texture in displayTextures.Values)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            displayTextures.Clear();
        }
        internal Sprite CycleDaySprite(int weekday)
        {
            var gui = GUIElements.me;
            var hud = gui == null ? null : gui.hud;
            if (hud == null || nativeDaySprites == null) return null;
            if (hud != cycleHud)
            {
                cycleHud = hud;
                cycleReady = false;
                Array.Clear(cycleDaySprites, 0, cycleDaySprites.Length);
            }
            if (!cycleReady)
            {
                var sprites = nativeDaySprites.GetValue(hud) as IList<Sprite>;
                if (sprites == null || sprites.Count < cycleDaySprites.Length) return null;
                // HUD.Init saves the original sprites before the wheel rotates.
                // RedrawSinsIcons uses (9 - weekday + slot) % 6; slot 3 is today.
                for (int day = 0; day < cycleDaySprites.Length; day++)
                    cycleDaySprites[day] = sprites[CalendarKnowledge.NativeSpriteIndex(day)];
                cycleReady = true;
            }
            return cycleDaySprites[CalendarKnowledge.Normalize(weekday)];
        }
        public void PreparePending()
        {
            // Read back each requested texture once in Update, outside IMGUI rendering.
            while (pendingTextures.Count > 0)
            {
                var source = pendingTextures.Dequeue();
                if (source == null) continue;
                try
                {
                    displayTextures[source] = CreateDisplayTexture(source);
                }
                catch (Exception ex)
                {
                    displayTextures.Remove(source);
                    if (log != null) log("Item icon " + source.name + ": " + ex.Message);
                }
            }
        }
        public Sprite ItemSprite(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            Sprite sprite;
            if (icons.TryGetValue(id, out sprite))
                return sprite;
            try
            {
                string icon;
                if (id.StartsWith("build:"))
                {
                    var p = catalog.Item(id);
                    icon = p == null ? "" : p.icon;
                }
                else
                    icon = new Item(id).GetIcon();
                sprite = string.IsNullOrEmpty(icon) ? null : EasySpritesCollection.GetSprite(icon, true, "");
                // Cache confirmed misses too; a repeat lookup runs every IMGUI event otherwise.
                // Exceptions stay uncached: a transient resource failure is not a missing icon.
                icons[id] = sprite;
                if (sprite != null)
                {
                    itemSprites.Add(sprite);
                    if (sprite.texture != null && !displayTextures.ContainsKey(sprite.texture))
                    {
                        displayTextures[sprite.texture] = null;
                        pendingTextures.Enqueue(sprite.texture);
                    }
                }
                return sprite;
            }
            catch { return null; }
        }
        public Sprite CoinSprite(MoneyCoin coin)
        {
            Sprite sprite;
            if (coins.TryGetValue(coin, out sprite)) return sprite;
            try
            {
                // Native UIFont symbols: (gld), (slv), (brz), verified in resources.assets.
                string name = coin == MoneyCoin.Gold ? "icon_gold" : coin == MoneyCoin.Silver ? "icon_silver" : "icon_copper";
                sprite = EasySpritesCollection.GetSprite(name, true, "");
                coins[coin] = sprite;
                return sprite;
            }
            catch { return null; }
        }
        public Sprite NpcPortrait(string id)
        {
            if (string.IsNullOrEmpty(id) || GameBalance.me == null) return null;
            Sprite sprite;
            if (portraits.TryGetValue(id, out sprite)) return sprite;
            try
            {
                var definition = GameBalance.me.GetDataOrNull<ObjectDefinition>(id);
                string alias = definition == null ? null : definition.npc_alias;
                sprite = EasySpritesCollection.GetSprite("char_" + (string.IsNullOrEmpty(alias) ? id : alias), true, "");
                if (sprite == null && !string.IsNullOrEmpty(alias) && alias != id)
                    sprite = EasySpritesCollection.GetSprite("char_" + id, true, "");
                if (sprite == null && id == "npc_actress")
                    sprite = EasySpritesCollection.GetSprite("char_npc_ms_charm", true, "");
                portraits[id] = sprite;
                return sprite;
            }
            catch { return null; }
        }
        public void DrawIcon(Rect rect, string id)
        {
            var sprite = ItemSprite(id);
            if (sprite == null)
            {
                GUI.Label(rect, "·");
                return;
            }
            DrawSprite(rect, sprite);
        }
        public void DrawSprite(Rect rect, Sprite sprite)
        {
            if (Event.current.type != EventType.Repaint) return;
            var texture = sprite.texture;
            if (texture == null || texture.width <= 0 || texture.height <= 0) return;
            var crop = sprite.textureRect;
            if (crop.width <= 0 || crop.height <= 0) return;
            var uv = new Rect(crop.x / texture.width, crop.y / texture.height, crop.width / texture.width, crop.height / texture.height);
            Texture2D displayTexture;
            if (itemSprites.Contains(sprite) && displayTextures.TryGetValue(texture, out displayTexture))
            {
                if (displayTexture == null) return;
                texture = displayTexture;
            }
            float scale = Math.Min(rect.width / crop.width, rect.height / crop.height);
            var target = new Rect(rect.x + (rect.width - crop.width * scale) / 2, rect.y + (rect.height - crop.height * scale) / 2, crop.width * scale, crop.height * scale);
            GUI.DrawTextureWithTexCoords(target, texture, uv);
        }
        static Texture2D CreateDisplayTexture(Texture2D source)
        {
            int width = source.width, height = source.height;
            var previous = RenderTexture.active;
            bool previousSrgbWrite = GL.sRGBWrite;
            var buffer = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D result = null;
            try
            {
                // Keep the full texture: native sprite crops can have fractional edges.
                // Rounding a crop into a new image changes which pixels IMGUI samples.
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                Graphics.Blit(source, buffer);
                RenderTexture.active = buffer;
                result = new Texture2D(width, height, TextureFormat.RGBA32, false);
                result.name = "Keeper item icon: " + source.name;
                result.hideFlags = HideFlags.HideAndDontSave;
                result.filterMode = source.filterMode;
                result.wrapMode = source.wrapMode;
                result.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                var pixels = result.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    var pixel = pixels[i];
                    // Native Blue Color Replace uses exact blue as a border mask.
                    // Match the normal item-cell color (#1f1918); preserve art colors and alpha.
                    if (pixel.r == 0 && pixel.g == 0 && pixel.b == 255)
                        pixels[i] = new Color32(31, 25, 24, pixel.a);
                }
                result.SetPixels32(pixels);
                result.Apply(false, true);
                return result;
            }
            catch
            {
                if (result != null) UnityEngine.Object.Destroy(result);
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgbWrite;
                RenderTexture.ReleaseTemporary(buffer);
            }
        }
    }
}
