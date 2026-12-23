using System;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Caixa da carroceria do ônibus do jogador, no espaço dele (algoritmo da 2.0): só pintura "matvazio" e vidros,
    // sem a seta do GPS que flutua sobre o teto. O centro dela é o alvo da órbita do Lab, e as vistas de calibração
    // da 2.0 dependem desse mesmo centro.
    internal static class VehicleBody
    {
        static readonly Bounds DefaultBox = new(new Vector3(0f, 1.6f, 0f), new Vector3(2.5f, 3.2f, 12f));
        static readonly string[] WheelWords = { "roda", "pneu", "wheel", "tire", "tyre", "rim" };
        static Bounds _box = DefaultBox;
        static int _measuredGeneration = -1;
        static bool _foundBody;
        static float _nextRetry;
        static int _retriesLeft;
        const int MaxRetries = 20;

        internal static Vector3 Center()
        {
            var bus = Veiculo.Raiz;
            if (bus == null) return Vector3.zero;
            Measure(bus);
            return bus.TransformPoint(_box.center);
        }

        // Câmera dentro da carroceria. O Vista.Interna do jogo não serve: com a câmera de outro dono (Lab, câmera livre)
        // ele continua dizendo "dentro".
        internal static bool Contains(Vector3 world)
        {
            var bus = Veiculo.Raiz;
            if (bus == null) return false;
            Measure(bus);
            return _box.Contains(bus.InverseTransformPoint(world));
        }

        internal static Vector3 ClosestPoint(Vector3 world)
        {
            var bus = Veiculo.Raiz;
            if (bus == null) return world;
            Measure(bus);
            return bus.TransformPoint(_box.ClosestPoint(bus.InverseTransformPoint(world)));
        }

        internal static Vector3? Hit(Ray world)
        {
            var bus = Veiculo.Raiz;
            if (bus == null) return null;
            Measure(bus);
            var local = new Ray(bus.InverseTransformPoint(world.origin), bus.InverseTransformDirection(world.direction));
            return _box.IntersectRay(local, out float distance) ? bus.TransformPoint(local.GetPoint(distance)) : null;
        }

        internal static Bounds LocalBounds()
        {
            var bus = Veiculo.Raiz;
            if (bus == null) return DefaultBox;
            Measure(bus);
            return _box;
        }

        static void Measure(Transform bus)
        {
            bool sameBus = _measuredGeneration == Veiculo.Geracao;
            if (sameBus && (_foundBody || _retriesLeft <= 0 || Time.unscaledTime < _nextRetry)) return;
            // O modelo glTF da Fase Extra termina de carregar alguns quadros após o spawn; enquanto não achar
            // carroceria, tenta de novo a cada 0,5 s usando Veiculo.Caixa como reserva. Ônibus em que o critério nunca
            // acha carroceria para depois de MaxRetries: cada tentativa cria um wrapper por renderer, material e shader.
            _retriesLeft = sameBus ? _retriesLeft - 1 : MaxRetries;
            _measuredGeneration = Veiculo.Geracao;
            _nextRetry = Time.unscaledTime + 0.5f;
            _foundBody = false;
            _box = DefaultBox;
            bool found = false;
            var box = new Bounds();
            foreach (var renderer in bus.GetComponentsInChildren<Renderer>())
            {
                if (!IsBody(renderer)) continue;
                var bounds = renderer.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x, (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                    var local = bus.InverseTransformPoint(corner);
                    if (!found) { box = new Bounds(local, Vector3.zero); found = true; }
                    else box.Encapsulate(local);
                }
            }
            if (found) { _box = box; _foundBody = true; }
            else if (ExtraBus.IsActive && Veiculo.Caixa.size.sqrMagnitude > 1f) _box = Veiculo.Caixa;
        }

        static bool IsBody(Renderer renderer)
        {
            if (!renderer.enabled || renderer.name.StartsWith("setaGPS", StringComparison.Ordinal) || renderer.bounds.size.magnitude > 25f) return false;
            if (IsWheel(renderer.name)) return false;
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                if (material.name.StartsWith("matvazio", StringComparison.Ordinal)) return true;
                var shader = material.shader != null ? material.shader.name : "";
                if (shader == "Glass Reflective" || shader.StartsWith("OneClick Glass", StringComparison.Ordinal)) return true;
                if (shader == "Extra/Paint" || shader == "Extra/Standard" || shader == "Extra/Glass"
                    || shader == "Piglet/MetallicRoughnessOpaque" || shader == "Piglet/MetallicRoughnessBlend")
                    return true;
            }
            return false;
        }

        static bool IsWheel(string name)
        {
            foreach (var word in WheelWords)
                if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
