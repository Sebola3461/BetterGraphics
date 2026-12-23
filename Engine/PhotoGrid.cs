using UnityEngine;
using UnityEngine.UI;

namespace BetterGraphics.Engine
{
    internal sealed class PhotoGrid
    {
        internal const string ObjectName = "BetterGraphics_PhotoGrid";
        const int BelowPanels = 100;
        const float LineWidth = 1.5f;
        static readonly Color LineColor = new(1f, 1f, 1f, 0.45f);

        GameObject _root;

        internal void Show(bool visible)
        {
            if (_root == null)
            {
                if (!visible) return;
                Build();
            }
            if (_root.activeSelf != visible) _root.SetActive(visible);
        }

        void Build()
        {
            _root = new GameObject(ObjectName);
            Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = BelowPanels;
            for (int third = 1; third <= 2; third++)
            {
                AddLine(new Vector2(third / 3f, 0f), new Vector2(third / 3f, 1f), new Vector2(LineWidth, 0f));
                AddLine(new Vector2(0f, third / 3f), new Vector2(1f, third / 3f), new Vector2(0f, LineWidth));
            }
        }

        void AddLine(Vector2 from, Vector2 to, Vector2 thickness)
        {
            var line = new GameObject("Line");
            line.transform.SetParent(_root.transform, false);
            var image = line.AddComponent<Image>();
            image.color = LineColor;
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.anchorMin = from;
            rect.anchorMax = to;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = thickness;
        }
    }
}
