using System.Collections.Generic;
using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Câmera do Lab, posicionada no LateUpdate depois dos scripts do jogo. Enquanto ela manda, o mod pede a câmera ao
    // SDK (Vista.Assumir) em vez de desligar o MouseOrbitCSHARP como a 2.0 fazia.
    internal sealed class LabCamera
    {
        enum Mode { Game, Orbit, Inside, Free, Map }

        // Referência das coordenadas do mapa GraficosLab: o jogo desloca o mundo (origem flutuante) quando a câmera se
        // afasta, então "mapa X Y Z" é relativo ao chão dele, não à origem da cena.
        const string LabMapGround = "_gencol_grama";
        Transform _mapGround;

        const string Owner = "BetterGraphics";

        readonly List<Rigidbody> _frozen = new();
        Mode _mode = Mode.Game;
        float _yaw, _pitch, _distance, _height;
        Vector3 _position;
        Quaternion _rotation;

        internal string Orbit(LabCommand c)
        {
            float yaw = c.Float(0), pitch = c.Float(1), distance = c.Float(2), height = c.FloatOr(3, 0f);
            (_yaw, _pitch, _distance, _height) = (yaw, pitch, distance, height);
            _mode = Mode.Orbit;
            return "ok " + c.Raw;
        }

        internal string Inside(LabCommand c) => Fixed(Mode.Inside, c);
        internal string Free(LabCommand c) => Fixed(Mode.Free, c);
        internal string Map(LabCommand c) => Fixed(Mode.Map, c);

        string Fixed(Mode mode, LabCommand c)
        {
            var position = new Vector3(c.Float(0), c.Float(1), c.Float(2));
            var rotation = Quaternion.Euler(c.Float(4), c.Float(3), 0f);
            (_position, _rotation, _mode) = (position, rotation, mode);
            return "ok " + c.Raw;
        }

        internal string Game(LabCommand c)
        {
            _mode = Mode.Game;
            Vista.Assumir(Owner, false);
            Unfreeze();
            var orbit = Il2Cpp.MouseOrbitCSHARP.instance;
            if (orbit == null) return "ok " + c.Raw;
            switch (c.Arg(0))
            {
                case "f1": orbit.CameraF1(); break;
                case "f2": orbit.CameraF2(); break;
                case "f3": orbit.CameraF3(); break;
                case "f4": orbit.CameraF4(); break;
            }
            return "ok " + c.Raw;
        }

        internal void Place()
        {
            if (_mode == Mode.Game) return;
            Vista.Assumir(Owner, true);
            var camera = Vista.Camera;
            var bus = Veiculo.Raiz;
            if (camera == null) return;
            if (_mode == Mode.Map) { PlaceOnMap(camera.transform); return; }
            if (_mode != Mode.Free && bus == null) return;
            switch (_mode)
            {
                case Mode.Orbit: PlaceOrbit(camera.transform, bus); break;
                case Mode.Inside:
                    camera.transform.position = bus.TransformPoint(_position);
                    camera.transform.rotation = bus.rotation * _rotation;
                    break;
                default:
                    camera.transform.position = _position;
                    camera.transform.rotation = _rotation;
                    break;
            }
        }

        void PlaceOnMap(Transform camera)
        {
            if (_mapGround == null) _mapGround = GameObject.Find(LabMapGround)?.transform;
            if (_mapGround == null) return;
            camera.position = _mapGround.TransformPoint(_position);
            camera.rotation = _rotation;
        }

        void PlaceOrbit(Transform camera, Transform bus)
        {
            var target = VehicleBody.Center() + Vector3.up * _height;
            var forward = Vector3.ProjectOnPlane(bus.forward, Vector3.up).normalized;
            var direction = Quaternion.AngleAxis(_yaw, Vector3.up) * forward;
            float pitch = _pitch * Mathf.Deg2Rad;
            var position = target + direction * (Mathf.Cos(pitch) * _distance) + Vector3.up * (Mathf.Sin(pitch) * _distance);
            camera.position = position;
            camera.rotation = Quaternion.LookRotation(target - position, Vector3.up);
        }

        // Lab (E4): câmera de pé olhando o chão sob o K-ésimo poste aceso mais próximo do ônibus e o meio do caminho até
        // o poste seguinte. Devolve onde os dois pontos caem na imagem (pixels, origem no canto de cima) para medir
        // "chão sob poste" e "entre postes" sem adivinhar região.
        internal string LookAtLamp(int index)
        {
            var camera = Vista.Camera;
            var bus = Veiculo.Raiz;
            if (camera == null || bus == null) return "erro: sem câmera ou ônibus";
            var lamps = new List<Light>();
            foreach (var light in Object.FindObjectsOfType<Light>())
                if (light.type == LightType.Point && light.isActiveAndEnabled && light.GetComponentInParent<Il2Cpp.luzDaRua>() != null) lamps.Add(light);
            if (lamps.Count <= index) return "erro: postes acesos " + lamps.Count;
            lamps.Sort((a, b) => (a.transform.position - bus.position).sqrMagnitude.CompareTo((b.transform.position - bus.position).sqrMagnitude));
            var lamp = lamps[index].transform.position;
            Light next = null;
            float best = float.MaxValue;
            foreach (var other in lamps)
            {
                float d = (other.transform.position - lamp).sqrMagnitude;
                if (d > 4f && d < best) { best = d; next = other; }
            }
            if (next == null) return "erro: sem poste vizinho";
            var under = Ground(lamp);
            var mid = Ground((lamp + next.transform.position) * 0.5f);
            var along = Vector3.ProjectOnPlane(mid - under, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, along);
            var position = under - along * 10f + side * 3f + Vector3.up * 1.7f;
            _position = position;
            _rotation = Quaternion.LookRotation((under + mid) * 0.5f - position, Vector3.up);
            _mode = Mode.Free;
            camera.transform.position = _position;
            camera.transform.rotation = _rotation;
            var a = camera.WorldToScreenPoint(under);
            var m = camera.WorldToScreenPoint(mid);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "poste {0:0}m vizinho {1:0.0}m altura {2:0.0}m sob {3:0} {4:0} meio {5:0} {6:0} tela {7} {8}",
                (lamp - bus.position).magnitude, Mathf.Sqrt(best), lamp.y - under.y, a.x, camera.pixelHeight - a.y, m.x, camera.pixelHeight - m.y,
                camera.pixelWidth, camera.pixelHeight);
        }

        static Vector3 Ground(Vector3 point)
        {
            var start = new Vector3(point.x, point.y + 2f, point.z);
            // O mais alto abaixo da cabeça do poste (o raio também cruza o próprio poste e o que está embaixo do chão).
            var ground = point;
            float top = float.MinValue;
            foreach (var hit in Physics.RaycastAll(start, Vector3.down, 60f))
                if (hit.point.y < point.y - 1f && hit.point.y > top) { top = hit.point.y; ground = hit.point; }
            return ground;
        }

        // Leva o ônibus ao ponto N (alinhado com o gatilho do ponto) com a física congelada, como na 2.0: as rondas
        // de calibração fotografam sempre do mesmo lugar.
        internal string GoToStop(int index)
        {
            var bus = Veiculo.Raiz;
            var stops = Mapa.Paradas;
            if (bus == null || index < 0 || index >= stops.Count || stops[index].Jogo == null) return "erro parada " + index;
            Freeze(bus);
            var trigger = stops[index].Jogo.transform;
            var target = stops[index].Posicao;
            // O gatilho fica rente à calçada e há muros por perto: o chão vale só se estiver abaixo do gatilho.
            float ground = GroundHeight(target, bus, target.y + 0.5f);
            float baseHeight = GroundHeight(bus.position, bus, float.PositiveInfinity);
            float clearance = float.IsNaN(baseHeight) ? 0f : bus.position.y - baseHeight;
            if (!float.IsNaN(ground)) target.y = ground + clearance;
            // O gatilho olha para a calçada: a rua corre na perpendicular.
            var forward = Vector3.ProjectOnPlane(-trigger.right, Vector3.up);
            bus.position = target;
            if (forward.sqrMagnitude > 1e-4f) bus.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            return $"ok irparada {index} {stops[index]} em {target}";
        }

        // Congelado até a câmera voltar para o jogo ("cam ..."), que solta a física.
        void Freeze(Transform bus)
        {
            foreach (var body in bus.GetComponentsInChildren<Rigidbody>())
                if (!body.isKinematic) { _frozen.Add(body); body.isKinematic = true; }
        }

        void Unfreeze()
        {
            foreach (var body in _frozen) if (body != null) body.isKinematic = false;
            _frozen.Clear();
        }

        static float GroundHeight(Vector3 point, Transform ignore, float maxY)
        {
            float best = float.NaN, nearest = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(point + Vector3.up * 3f, Vector3.down, 40f))
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(ignore) || hit.point.y > maxY) continue;
                if (hit.distance < nearest) { nearest = hit.distance; best = hit.point.y; }
            }
            return best;
        }
    }
}
