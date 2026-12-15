using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // World markers use warm wood, brass and crisp pixel art; the list keeps its own controls.
    public sealed class StorageMarkerTheme
    {
        public readonly GUIStyle Plaque, HoverPlaque, Name, Count, MapStatus;
        public readonly Texture2D Chest, MutedChest, Pointer;
        readonly NotebookTheme theme;

        public StorageMarkerTheme(NotebookTheme theme)
        {
            this.theme = theme;
            var palette = new[] {
                new Color32(0, 0, 0, 0), new Color32(39, 25, 18, 255),
                new Color32(103, 60, 31, 255), new Color32(160, 102, 48, 255),
                new Color32(210, 155, 74, 255), new Color32(255, 213, 111, 255),
                new Color32(137, 105, 55, 255)
            };
            string[] chest = {
                "0000000000000000", "0000000000000000",
                "0001111111111000", "0014433333344100",
                "0144323332344410", "0144323332344410",
                "0144422222244410", "0111115511111110",
                "0142225512222410", "0143226612233410",
                "0143233333233410", "0142222222222410",
                "0144444444444410", "0011111111111100",
                "0000000000000000", "0000000000000000"
            };
            Chest = theme.PixelArt("Keeper storage chest", chest, palette);
            var muted = new Color32[palette.Length];
            muted[0] = palette[0];
            for (int i = 1; i < palette.Length; i++)
            {
                Color color = palette[i];
                float gray = color.grayscale;
                muted[i] = Color.Lerp(color, new Color(gray, gray, gray), .75f) * new Color(.8f, .8f, .8f, 1);
            }
            MutedChest = theme.PixelArt("Keeper unmarked chest", chest, muted);
            Pointer = theme.PixelArt("Keeper storage pointer", new[] {
                "11111111111", "14555555541", "01444444410",
                "01455555410", "00145554100", "00145554100",
                "00014541000", "00014541000", "00001410000", "00000100000"
            }, palette);
            Plaque = theme.Frame(new Color32(43, 29, 21, 245), new Color32(157, 111, 57, 255), 7, 3, true);
            HoverPlaque = theme.Frame(new Color32(60, 40, 27, 255), new Color32(255, 203, 102, 255), 7, 3, true);
            Name = theme.Text(12, new Color32(244, 223, 177, 255));
            Name.wordWrap = false;
            Name.clipping = TextClipping.Clip;
            Name.alignment = TextAnchor.MiddleCenter;
            MapStatus = new GUIStyle(Name) { wordWrap = true };
            Count = theme.Text(13, new Color32(255, 213, 111, 255), true);
            Count.wordWrap = false;
            Count.alignment = TextAnchor.MiddleLeft;
        }

        public void DrawButtonIcon(Rect button, bool marked)
        {
            if (Event.current.type != EventType.Repaint) return;
            // Integer-sized source pixels keep the silhouette legible from 100 to 200%.
            float pixel = Mathf.Max(1, Mathf.Floor(theme.Px(26) / 16));
            float size = pixel * 16;
            var rect = new Rect(Mathf.Round(button.center.x - size / 2), Mathf.Round(button.center.y - size / 2 + (marked ? pixel : 0)), size, size);
            GUI.DrawTexture(rect, marked ? Chest : MutedChest);
            if (marked)
            {
                float pointerPixel = Mathf.Max(1, pixel - 1);
                GUI.DrawTexture(new Rect(Mathf.Round(button.center.x - 5.5f * pointerPixel), button.y + theme.Px(3), 11 * pointerPixel, 10 * pointerPixel), Pointer);
            }
        }
    }
}
