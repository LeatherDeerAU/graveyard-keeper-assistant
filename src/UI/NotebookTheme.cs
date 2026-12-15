using System;
using System.Collections.Generic;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // One owner for shared styles and frame textures per OverlayTheme/scale.
    // Create variants in tab-theme constructors, never in Render/OnGUI. See docs/UI_GUIDE.md.
    public sealed class NotebookTheme : IDisposable
    {
        struct SurfaceEntry
        {
            public Color fill, edge;
            public bool steppedCorners, flat;
            public Texture2D texture;
        }
        readonly List<SurfaceEntry> surfaces = new List<SurfaceEntry>();
        readonly Dictionary<Color, Texture2D> fills = new Dictionary<Color, Texture2D>();
        readonly List<Texture2D> pixelArt = new List<Texture2D>();
        readonly Font font;
        readonly float scale;
        public readonly GUIStyle Header, Title, TitleSingleLine, Body, Meta, Owner, Section, Count, Arrow, Link, Secondary;
        public readonly GUIStyle Search, Placeholder;
        public readonly GUIStyle RowLayout, InlineRowLayout;
        public readonly NotebookLayout Layout;

        readonly GUIStyle emptyCount, readyCount;
        public GUIStyle ProgressCount(long available, long required)
        {
            if (available <= 0 || required <= 0) return emptyCount;
            return available >= required ? readyCount : Count;
        }

        public NotebookTheme(Font font, float scale)
        {
            this.font = font;
            this.scale = scale;
            Header = Text(18, NotebookPalette.Ink, true);
            Title = Text(16, NotebookPalette.Ink);
            TitleSingleLine = new GUIStyle(Title) { wordWrap = false, clipping = TextClipping.Clip };
            Body = Text(15, NotebookPalette.Ink);
            Meta = Text(12, NotebookPalette.Muted);
            Owner = Text(12, NotebookPalette.Amber);
            Section = Text(14, NotebookPalette.Section, true);
            Count = Text(14, NotebookPalette.Amber, true);
            Count.alignment = TextAnchor.MiddleRight;
            emptyCount = Text(14, NotebookPalette.Muted, true);
            readyCount = Text(14, NotebookPalette.Success, true);
            readyCount.alignment = emptyCount.alignment = Count.alignment;
            Arrow = Text(21, NotebookPalette.Amber);
            Arrow.alignment = TextAnchor.MiddleCenter;
            Link = Text(16, NotebookPalette.Amber);
            Link.padding = Padding(0, 4);
            Link.hover.textColor = Link.active.textColor = Link.focused.textColor = NotebookPalette.LinkHover;
            Secondary = Text(13, NotebookPalette.Muted);
            Secondary.padding = Padding(0, 7);
            Secondary.hover.textColor = Secondary.active.textColor = Secondary.focused.textColor = NotebookPalette.Section;
            RowLayout = LayoutStyle(14, 12);
            InlineRowLayout = LayoutStyle(0, 4);
            Search = Frame(NotebookPalette.Input, NotebookPalette.SteelEdge, 10, 8);
            Search.font = font;
            Search.fontSize = (int)Px(14);
            Search.normal.textColor = NotebookPalette.Ink;
            Search.focused.background = Surface(NotebookPalette.Pressed, NotebookPalette.AmberEdge);
            Search.focused.textColor = NotebookPalette.Ink;
            Search.wordWrap = false;
            Placeholder = Text(14, NotebookPalette.Muted);
            Placeholder.alignment = TextAnchor.MiddleLeft;
            Layout = new NotebookLayout(this);
        }
        public float Px(float value) { return Mathf.Round(value * scale); }
        public RectOffset Padding(int x, int y)
        {
            return new RectOffset((int)Px(x), (int)Px(x), (int)Px(y), (int)Px(y));
        }
        public GUIStyle LayoutStyle(int x, int y)
        {
            return new GUIStyle { padding = Padding(x, y), stretchWidth = true, stretchHeight = false };
        }
        public GUIStyle Text(int size, Color color, bool bold = false)
        {
            var style = new GUIStyle
            {
                font = font, fontSize = (int)Px(size), fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                wordWrap = true, richText = false, stretchWidth = true, stretchHeight = false
            };
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = color;
            return style;
        }
        public GUIStyle Page()
        {
            // The shell owns the outer frame and inset; cards keep their own borders.
            return LayoutStyle(0, 0);
        }
        public GUIStyle Ribbon(int inset = 14, bool steppedCorners = false)
        {
            return Frame(NotebookPalette.Ribbon, NotebookPalette.AmberEdge, inset, 7, steppedCorners);
        }
        public GUIStyle Frame(Color fill, Color edge, int x, int y, bool steppedCorners = false)
        {
            var style = LayoutStyle(x, y);
            // GUIStyle.border slices source pixels; it must not scale with the layout.
            style.border = new RectOffset(5, 5, 5, 5);
            style.normal.background = Surface(fill, edge, steppedCorners);
            return style;
        }
        public GUIStyle Button(Color fill, int size, int verticalPadding)
        {
            var style = Text(size, NotebookPalette.Ink);
            style.alignment = TextAnchor.MiddleLeft;
            style.padding = Padding(11, verticalPadding);
            style.border = new RectOffset(5, 5, 5, 5);
            style.normal.background = Surface(fill, NotebookPalette.SteelEdge);
            style.hover.background = Surface(fill + new Color(.035f, .03f, .035f, 0), NotebookPalette.AmberEdge);
            style.active.background = Surface(NotebookPalette.Pressed, NotebookPalette.AmberEdge);
            style.focused.background = style.hover.background;
            style.onNormal.background = style.active.background;
            style.onHover.background = style.hover.background;
            style.onActive.background = style.active.background;
            style.onFocused.background = style.hover.background;
            style.hover.textColor = style.active.textColor = style.focused.textColor = NotebookPalette.ButtonHover;
            style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = NotebookPalette.Amber;
            return style;
        }
        public Texture2D Surface(Color fill, Color edge, bool steppedCorners = false)
        {
            foreach (var cached in surfaces)
                if (!cached.flat && cached.fill.Equals(fill) && cached.edge.Equals(edge) && cached.steppedCorners == steppedCorners)
                    return cached.texture;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int distance = Math.Min(Math.Min(x, size - 1 - x), Math.Min(y, size - 1 - y));
                    float grain = (((x * 17 + y * 29 + x * y * 3) % 11) - 5) / 1100f;
                    var color = fill.Equals(NotebookPalette.Page) ? fill : fill + new Color(grain, grain, grain, 0);
                    if (distance == 0 || distance == 2) color = NotebookPalette.DarkEdge;
                    else if (distance == 1) color = edge;
                    else if (distance == 3) color = (x < 4 || y >= size - 4) ? Color.Lerp(fill, edge, .6f) : NotebookPalette.DarkEdge;
                    if (steppedCorners && (x < 2 || x >= size - 2) && (y < 2 || y >= size - 2)) color = NotebookPalette.DarkEdge;
                    texture.SetPixel(x, y, color);
                }
            texture.Apply();
            surfaces.Add(new SurfaceEntry { fill = fill, edge = edge, steppedCorners = steppedCorners, flat = false, texture = texture });
            return texture;
        }
        public Texture2D FlatSurface(Color fill, Color edge)
        {
            foreach (var cached in surfaces)
                if (cached.flat && cached.fill.Equals(fill) && cached.edge.Equals(edge))
                    return cached.texture;
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    texture.SetPixel(x, y, border ? edge : fill);
                }
            texture.Apply();
            surfaces.Add(new SurfaceEntry { fill = fill, edge = edge, flat = true, texture = texture });
            return texture;
        }
        public GUIStyle FlatFrame(Color fill, Color edge, int x, int y)
        {
            var style = LayoutStyle(x, y);
            style.border = new RectOffset(2, 2, 2, 2);
            style.margin = new RectOffset(0, 0, 0, 0);
            style.normal.background = FlatSurface(fill, edge);
            return style;
        }
        public GUIStyle FlatButton(Color fill, Color edge, int size, int x, int y, Color? textColor = null, bool bold = false)
        {
            var style = Text(size, textColor ?? NotebookPalette.Ink, bold);
            style.alignment = TextAnchor.MiddleCenter;
            style.wordWrap = false;
            style.padding = Padding(x, y);
            style.margin = new RectOffset(0, 0, 0, 0);
            style.border = new RectOffset(2, 2, 2, 2);
            style.normal.background = FlatSurface(fill, edge);
            style.hover.background = FlatSurface(fill + new Color(.04f, .035f, .04f, 0), NotebookPalette.AmberEdge);
            style.active.background = FlatSurface(NotebookPalette.Pressed, NotebookPalette.AmberEdge);
            style.focused.background = style.hover.background;
            style.hover.textColor = style.active.textColor = style.focused.textColor = NotebookPalette.ButtonHover;
            return style;
        }
        public Texture2D Fill(Color color)
        {
            Texture2D texture;
            if (fills.TryGetValue(color, out texture)) return texture;
            texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.filterMode = FilterMode.Point;
            texture.SetPixel(0, 0, color);
            texture.Apply();
            fills.Add(color, texture);
            return texture;
        }
        public Texture2D PixelArt(string name, string[] rows, Color32[] colors)
        {
            var texture = new Texture2D(rows[0].Length, rows.Length, TextureFormat.RGBA32, false);
            texture.name = name;
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[0].Length; x++)
                    texture.SetPixel(x, rows.Length - 1 - y, colors[rows[y][x] - '0']);
            texture.Apply(false, true);
            pixelArt.Add(texture);
            return texture;
        }
        public void Dispose()
        {
            foreach (var texture in pixelArt) UnityEngine.Object.Destroy(texture);
            pixelArt.Clear();
            foreach (var surface in surfaces) UnityEngine.Object.Destroy(surface.texture);
            surfaces.Clear();
            foreach (var texture in fills.Values) UnityEngine.Object.Destroy(texture);
            fills.Clear();
        }
    }
}
