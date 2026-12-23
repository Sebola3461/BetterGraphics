using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BetterGraphics.Engine
{
    // EventSystem.IsPointerOverGameObject não serve: o jogo tem imagens invisíveis que cobrem o meio da tela e recebem o
    // raio. Conta só o que é clicável ou é da PBSLoaderCommonInterface.
    internal static class PhotoPointer
    {
        const string InterfaceRoot = "PBSLoaderCommonInterface";

        static readonly Il2CppSystem.Collections.Generic.List<RaycastResult> Hits = new();
        static PointerEventData _pointer;

        internal static bool OverInterface(Vector2 screen)
        {
            var events = EventSystem.current;
            if (events == null) return false;
            if (_pointer == null || _pointer.WasCollected) _pointer = new PointerEventData(events);
            _pointer.position = screen;
            Hits.Clear();
            events.RaycastAll(_pointer, Hits);
            for (int i = 0; i < Hits.Count; i++)
            {
                var target = Hits[i].gameObject;
                if (target != null && Clickable(target)) return true;
            }
            return false;
        }

        static bool Clickable(GameObject target) =>
            target.transform.root.name.StartsWith(InterfaceRoot, System.StringComparison.Ordinal)
            || target.GetComponentInParent<Selectable>() != null
            || target.GetComponentInParent<ScrollRect>() != null;
    }
}
