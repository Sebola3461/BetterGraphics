using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Ponto em foco, guardado em relação ao ônibus: a câmera pode andar que o foco continua no que o jogador escolheu.
    internal sealed class PhotoFocus
    {
        const float Reach = 500f, InteriorFocus = 2f;

        Vector3? _point;

        internal bool OnBus => !_point.HasValue;
        internal void FollowBus() => _point = null;

        internal bool Pick(Camera camera, Vector2 screen, Vector3 busCenter)
        {
            if (!Physics.Raycast(camera.ScreenPointToRay(screen), out var hit, Reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            _point = hit.point - busCenter;
            return true;
        }

        internal float Distance(Camera camera, Vector3 busCenter)
        {
            var position = camera.transform.position;
            if (!_point.HasValue && VehicleBody.Contains(position)) return InteriorFocus;
            var target = _point.HasValue ? busCenter + _point.Value : NearestVisiblePoint(camera, busCenter);
            return PhotoLens.FocusDistance(Vector3.Dot(target - position, camera.transform.forward));
        }

        // Rente à lataria e olhando ao longo dela, o ponto mais próximo fica ao lado ou atrás da câmera, fora da foto.
        static Vector3 NearestVisiblePoint(Camera camera, Vector3 busCenter)
        {
            var transform = camera.transform;
            var closest = VehicleBody.ClosestPoint(transform.position);
            var view = camera.WorldToViewportPoint(closest);
            if (view.z > 0f && view.x is >= 0f and <= 1f && view.y is >= 0f and <= 1f) return closest;
            return VehicleBody.Hit(new Ray(transform.position, transform.forward)) ?? busCenter;
        }
    }
}
