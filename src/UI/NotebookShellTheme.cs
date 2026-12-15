using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // Window chrome shares the tab palette. All textures belong to NotebookTheme.
    public sealed class NotebookShellTheme
    {
        public readonly GUIStyle Window, Title, Tab, SelectedTab, Control, Close;
        public readonly GUIStyle Popup, Tooltip, TooltipLine, ScaleValue, Launcher, LauncherTitle;
        internal readonly ShortcutHints Hints;
        internal readonly Texture2D Gear;
        internal readonly GUIStyle HudLabel, HudOn, HudOff, HudAction, HudValue;
        public readonly Texture2D TabRule, ActiveRule;
        readonly NotebookTheme theme;

        public NotebookShellTheme(NotebookTheme theme)
        {
            this.theme = theme;
            Window = theme.Frame(NotebookPalette.Page, NotebookPalette.SteelEdge, 20, 18, steppedCorners: true);
            Window.padding.top = (int)theme.Px(102);
            AllBackgrounds(Window, Window.normal.background);
            Title = theme.Text(17, NotebookPalette.Section, true);
            Title.alignment = TextAnchor.MiddleLeft;
            Title.wordWrap = false;

            Tab = theme.Text(15, NotebookPalette.Muted);
            Tab.alignment = TextAnchor.MiddleCenter;
            Tab.wordWrap = false;
            Tab.normal.background = theme.Fill(NotebookPalette.Page);
            Tab.hover.background = theme.Fill(NotebookPalette.Row);
            Tab.active.background = theme.Fill(NotebookPalette.Pressed);
            Tab.focused.background = Tab.hover.background;
            Tab.hover.textColor = Tab.active.textColor = Tab.focused.textColor = NotebookPalette.Section;
            SelectedTab = new GUIStyle(Tab);
            SelectedTab.normal.background = theme.Fill(NotebookPalette.Raised);
            SelectedTab.normal.textColor = NotebookPalette.Section;
            SelectedTab.fontStyle = FontStyle.Bold;
            TabRule = theme.Fill(NotebookPalette.SteelEdge);
            ActiveRule = theme.Fill(NotebookPalette.Amber);

            Gear = theme.PixelArt("Notebook settings", new[] {
                "0000011100000",
                "0011011101100",
                "0111111111110",
                "0111100011110",
                "0011000001100",
                "1110000000111",
                "1110000000111",
                "1110000000111",
                "0011000001100",
                "0111100011110",
                "0111111111110",
                "0011011101100",
                "0000011100000"
            }, new Color32[] { new Color32(0, 0, 0, 0), NotebookPalette.Section });
            HudLabel = theme.Text(13, NotebookPalette.Ink);
            HudLabel.alignment = TextAnchor.MiddleLeft;
            HudLabel.wordWrap = false;
            HudValue = theme.Text(13, NotebookPalette.Ink, true);
            HudValue.alignment = TextAnchor.MiddleRight;
            HudOn = theme.FlatButton(NotebookPalette.ChipSuccessFill, NotebookPalette.ChipSuccessEdge,
                13, 4, 0, NotebookPalette.ChipSuccessText);
            HudOff = theme.FlatButton(NotebookPalette.ChipMutedFill, NotebookPalette.ChipMutedEdge,
                13, 4, 0, NotebookPalette.ChipMutedText);
            HudAction = theme.FlatButton(NotebookPalette.RowHover, NotebookPalette.SteelEdge, 13, 6, 0);
            Control = theme.Button(NotebookPalette.Row, 14, 6);
            Control.alignment = TextAnchor.MiddleCenter;
            Control.wordWrap = false;
            Close = new GUIStyle(Control) { fontSize = (int)theme.Px(21), padding = theme.Padding(0, 0) };
            Popup = theme.Frame(NotebookPalette.Raised, NotebookPalette.SteelEdge, 12, 10, steppedCorners: true);
            Tooltip = theme.Frame(NotebookPalette.Input, NotebookPalette.SteelEdge, 12, 10);
            Tooltip.font = theme.Body.font;
            Tooltip.fontSize = (int)theme.Px(13);
            Tooltip.wordWrap = true;
            Tooltip.normal.textColor = NotebookPalette.Ink;
            // Measures the unwrapped hint so short hints get a short box.
            TooltipLine = new GUIStyle(Tooltip) { wordWrap = false };
            ScaleValue = theme.Text(18, NotebookPalette.Section, true);
            ScaleValue.alignment = TextAnchor.MiddleCenter;

            Launcher = theme.Button(NotebookPalette.Page, 16, 8);
            Launcher.normal.background = theme.Surface(NotebookPalette.Page, NotebookPalette.SteelEdge, steppedCorners: true);
            LauncherTitle = theme.Text(16, NotebookPalette.Section, true);
            LauncherTitle.alignment = TextAnchor.MiddleLeft;
            LauncherTitle.wordWrap = false;
            Hints = new ShortcutHints(theme);
        }

        public void ApplyScrollbars(GUISkin skin)
        {
            // Only the overlay's cloned skin is changed. Arrows reserve no space.
            skin.verticalScrollbar = Track(true);
            skin.verticalScrollbarThumb = Thumb(true);
            skin.verticalScrollbarUpButton = new GUIStyle();
            skin.verticalScrollbarDownButton = new GUIStyle();
            skin.horizontalScrollbar = Track(false);
            skin.horizontalScrollbarThumb = Thumb(false);
            skin.horizontalScrollbarLeftButton = new GUIStyle();
            skin.horizontalScrollbarRightButton = new GUIStyle();
            skin.scrollView = new GUIStyle();
        }

        GUIStyle Track(bool vertical)
        {
            var style = new GUIStyle();
            AllBackgrounds(style, theme.Fill(NotebookPalette.Input));
            if (vertical)
            {
                style.fixedWidth = theme.Px(12);
                style.margin.left = (int)theme.Px(8);
            }
            else
            {
                style.fixedHeight = theme.Px(12);
                style.margin.top = (int)theme.Px(8);
            }
            return style;
        }

        GUIStyle Thumb(bool vertical)
        {
            var style = theme.Frame(NotebookPalette.SteelEdge, NotebookPalette.Muted, 0, 0);
            AllBackgrounds(style, style.normal.background);
            style.hover.background = theme.Surface(NotebookPalette.Muted, NotebookPalette.Section);
            style.active.background = theme.Surface(NotebookPalette.AmberEdge, NotebookPalette.Amber);
            style.focused.background = style.hover.background;
            if (vertical) style.fixedWidth = theme.Px(12);
            else style.fixedHeight = theme.Px(12);
            return style;
        }

        static void AllBackgrounds(GUIStyle style, Texture2D texture)
        {
            style.normal.background = style.hover.background = style.active.background = style.focused.background = texture;
            style.onNormal.background = style.onHover.background = style.onActive.background = style.onFocused.background = texture;
        }
    }
}
