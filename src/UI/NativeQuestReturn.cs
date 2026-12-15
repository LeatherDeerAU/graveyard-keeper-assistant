using UnityEngine;

namespace KeeperAssistantMod.UI
{
    sealed class NativeQuestReturn : OverlayPanel
    {
        GameGUI menu;
        UIWidget frame;
        Camera camera;
        string labelKey;
        Rect bounds;

        public NativeQuestReturn(OverlayPresentation presentation) : base(presentation) { }

        public void Open(GameGUI origin, string label)
        {
            menu = origin;
            labelKey = label;
            bounds = new Rect();
            // This sprite frames every tab of GameGUI, including the map.
            var background = menu.transform.Find("game gui back");
            frame = background == null ? null : background.GetComponent<UIWidget>();
            var uiCamera = UICamera.FindCameraForLayer(menu.gameObject.layer);
            camera = uiCamera == null ? null : uiCamera.cachedCamera;
        }

        public bool Contains(Vector2 position)
        {
            return menu != null && menu.is_shown && bounds.Contains(position);
        }

        public void Render()
        {
            if (menu == null) return;
            if (!menu.is_shown)
            {
                menu = null;
                frame = null;
                camera = null;
                bounds = new Rect();
                return;
            }
            var style = Presentation.Theme.Journal.Track;
            var label = new GUIContent(T(labelKey));
            if (Event.current.type == EventType.Repaint || bounds.width <= 0)
            {
                float margin = Px(6), height = Px(28);
                float width = Mathf.Min(Mathf.Ceil(style.CalcSize(label).x), Screen.width - margin * 2);
                float x = margin, y = margin;
                if (frame != null && camera != null)
                {
                    var topLeft = camera.WorldToScreenPoint(frame.worldCorners[1]);
                    x = Mathf.Clamp(topLeft.x, margin, Screen.width - width - margin);
                    y = Mathf.Clamp(Screen.height - topLeft.y - height - margin, margin, Screen.height - height - margin);
                }
                bounds = new Rect(x, y, width, height);
            }
            if (GUI.Button(bounds, label, style))
            {
                var origin = menu;
                DeferUiChange(() => { if (menu == origin && origin.is_shown) origin.Hide(true); });
            }
        }
    }
}
