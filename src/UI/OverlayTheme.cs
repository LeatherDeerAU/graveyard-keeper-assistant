using System;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    public sealed class OverlayTheme
    {
        GUISkin displaySkin;
        float displayScale;
        public NotebookTheme Notebook { get; private set; }
        public NotebookShellTheme Shell { get; private set; }
        public QuestJournalTheme Journal { get; private set; }
        public NowGameTheme NowGame { get; private set; }
        public ItemBrowserTheme Items { get; private set; }
        public StorageMarkerTheme StorageMarker { get; private set; }
        public float Px(float value)
        {
            return Mathf.Round(value * displayScale);
        }
        RectOffset Scaled(RectOffset value)
        {
            return new RectOffset((int)Px(value.left), (int)Px(value.right), (int)Px(value.top), (int)Px(value.bottom));
        }
        void ScaleStyle(GUIStyle style)
        {
            style.font = displaySkin.font;
            style.fontSize = Math.Max(1, (int)Px(style.fontSize > 0 ? style.fontSize : 13));
            style.fixedWidth = Px(style.fixedWidth);
            style.fixedHeight = Px(style.fixedHeight);
            style.padding = Scaled(style.padding);
            style.margin = Scaled(style.margin);
            // Borders slice the source texture in pixels; scaling them corrupts its center.
            style.overflow = Scaled(style.overflow);
        }
        public GUISkin Skin
        {
            get
            {
                return displaySkin;
            }
        }
        public float Scale
        {
            get
            {
                return displayScale;
            }
        }
        public GUIStyle Text
        {
            get; private set;
        }
        public GUIStyle Heading
        {
            get; private set;
        }
        public GUIStyle Button
        {
            get; private set;
        }
        public GUIStyle SmallText
        {
            get; private set;
        }
        GUIStyle Colored(GUIStyle source, int size, Color color)
        {
            var style = new GUIStyle(source) { fontSize = (int)Px(size) };
            style.normal.textColor = color;
            return style;
        }
        public void Dispose()
        {
            // A failed teardown can be followed by Resume on the same runtime.
            // Force the next Render to rebuild even if displaySkin survived.
            displayScale = 0;
            Shell = null;
            Journal = null;
            NowGame = null;
            Items = null;
            StorageMarker = null;
            if (Notebook != null) Notebook.Dispose();
            Notebook = null;
            if (displaySkin != null)
                UnityEngine.Object.Destroy(displaySkin);
            displaySkin = null;
        }
        public void Rebuild(float scale)
        {
            if (displaySkin != null && displayScale == scale)
                return;
            if (displaySkin != null)
                UnityEngine.Object.Destroy(displaySkin);
            displayScale = scale;
            displaySkin = UnityEngine.Object.Instantiate(GUI.skin);
            // Dynamic glyphs are generated at the actual pixel size, including Cyrillic.
            displaySkin.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (Notebook != null) Notebook.Dispose();
            Notebook = new NotebookTheme(displaySkin.font, scale);
            Journal = new QuestJournalTheme(Notebook);
            NowGame = new NowGameTheme(Notebook);
            Items = new ItemBrowserTheme(Notebook);
            StorageMarker = new StorageMarkerTheme(Notebook);
            var styles = new[] {displaySkin.box, displaySkin.button, displaySkin.label, displaySkin.textField,
            displaySkin.textArea, displaySkin.toggle, displaySkin.window, displaySkin.horizontalSlider,
            displaySkin.horizontalSliderThumb, displaySkin.verticalSlider, displaySkin.verticalSliderThumb,
            displaySkin.horizontalScrollbar, displaySkin.horizontalScrollbarThumb, displaySkin.horizontalScrollbarLeftButton,
            displaySkin.horizontalScrollbarRightButton, displaySkin.verticalScrollbar, displaySkin.verticalScrollbarThumb,
            displaySkin.verticalScrollbarUpButton, displaySkin.verticalScrollbarDownButton, displaySkin.scrollView};
            foreach (var style in styles)
                ScaleStyle(style);
            foreach (var style in displaySkin.customStyles)
                ScaleStyle(style);
            Shell = new NotebookShellTheme(Notebook);
            Shell.ApplyScrollbars(displaySkin);
            Text = new GUIStyle(displaySkin.label) { wordWrap = true, richText = false, fontSize = (int)Px(15) };
            Heading = new GUIStyle(Text) { fontSize = (int)Px(18), fontStyle = FontStyle.Bold };
            Button = new GUIStyle(displaySkin.button) { alignment = TextAnchor.MiddleLeft, wordWrap = true };
            SmallText = Colored(Text, 12, new Color(.69f, .75f, .8f));
        }

    }
}
