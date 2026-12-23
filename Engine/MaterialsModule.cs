using System;
using System.Collections.Generic;
using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Materiais: regras do mapa (semimetal falso, asfalto seco) e dos veículos (verniz, vidro), aplicadas por
    // uma varredura incremental dos renderers. Níveis: Low = só o mapa; Medium e acima = mais verniz e vidro.
    internal sealed class MaterialsModule : IGraphicsModule
    {
        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.MapMaterials, Core.Effects.VehicleGlass, Core.Effects.VehiclePaint };

        readonly Settings _settings;
        readonly MaterialsTuning _tuning;
        readonly MapSurfaces _map;
        readonly VehicleSurfaces _vehicles;
        readonly RendererScan _scan;
        const float PruneIntervalS = 10f;
        float _nextPrune;
        int _appliedTuning = -1;
        readonly Dictionary<IntPtr, bool> _vehicleRoots = new();
        readonly HashSet<IntPtr> _expandedRoots = new();
        const float NewPartsIntervalS = 0.5f;
        readonly BusPaintwork _busPaintwork = new();
        PhotoPaint _photoPaint;
        (BusPaint Paint, int Bus)? _appliedPaint;
        int _paintedCoats;
        float _nextNewParts;
        ModuleTier _tier;
        // Peças de material de renderers vistos: uma chamada de desenho cada, sem contar o batching (teto da conta).
        int _drawSlots;

        internal MaterialsModule(Settings settings)
        {
            _settings = settings;
            _tuning = new MaterialsTuning(settings);
            _map = new MapSurfaces(_tuning);
            _vehicles = new VehicleSurfaces(_tuning);
            _scan = new RendererScan(Visit);
        }

        // Lataria escolhida no modo foto; nulo fora dele.
        internal PhotoPaint PhotoPaint
        {
            set
            {
                value?.Start(PaintInGame);
                _photoPaint = value;
                _appliedPaint = null;
            }
        }

        BusPaint PaintInGame => new(_tuning.CoatStrength, _tuning.CoatSmoothness, _tuning.CoatMirror);

        // Só é conferido com a foto aberta ou com a pintura do ônibus diferente da dos outros veículos.
        internal bool HasBusPaint { get; private set; }

        internal bool HasMirroredBus => HasBusPaint && (_photoPaint?.Mirror ?? _tuning.CoatMirror) > 0f;

        void ForgetBusPaint()
        {
            _busPaintwork.Remove();
            _appliedPaint = null;
            HasBusPaint = false;
        }

        void ApplyBusPaint()
        {
            if (Veiculo.Raiz == null) return;
            var paint = _photoPaint?.Current ?? PaintInGame;
            bool sameAsOthers = paint == PaintInGame with { Mirror = 0f };
            if (sameAsOthers && _photoPaint == null)
            {
                if (_appliedPaint != null || HasBusPaint) ForgetBusPaint();
                return;
            }
            if (_appliedPaint == (paint, Veiculo.Geracao) && !HasNewParts()) return;
            _appliedPaint = (paint, Veiculo.Geracao);
            _paintedCoats = _vehicles.CoatVersion;
            _nextNewParts = Time.unscaledTime + NewPartsIntervalS;
            var parts = _vehicles.CoatedParts(Veiculo.Raiz);
            HasBusPaint = parts.Count > 0;
            if (sameAsOthers) _busPaintwork.Remove();
            else _busPaintwork.Apply(paint, parts);
        }

        // A varredura segue achando peças, do ônibus e do trânsito: procurar as do ônibus a cada uma pesaria no quadro.
        bool HasNewParts() => _paintedCoats != _vehicles.CoatVersion && Time.unscaledTime >= _nextNewParts;

        public string Id => ModuleIds.Materials;
        public IReadOnlyList<string> Effects => Owned;

        public void Enable(ModuleTier tier)
        {
            // Nível trocado com o jogo rodando: refaz do zero, para o que o nível novo não aplica voltar ao original.
            if (_tier != ModuleTier.Off && tier != _tier) RestoreAll();
            _tier = tier;
        }

        public void Disable()
        {
            RestoreAll();
            _tier = ModuleTier.Off;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & GameStateChange.Scene) != 0)
            {
                // Material de asset que sobrevive à troca de cena volta ao original antes de ser esquecido.
                RestoreAll();
                return;
            }
            if ((change & GameStateChange.Vehicle) != 0 && Veiculo.Raiz != null)
                _scan.EnqueueHierarchy(Veiculo.Raiz);
        }

        public void Tick()
        {
            var camera = GameplayCamera.Current;
            if (camera == null) return;
            if (_appliedTuning != _settings.TuningVersion)
            {
                _appliedTuning = _settings.TuningVersion;
                _map.ApplyTuning();
                _vehicles.ApplyTuning();
            }
            _scan.Step(_tuning.ScanMs);
            ApplyBusPaint();
            _vehicles.Frame(VehicleBody.Contains(camera.transform.position));
            if (Time.unscaledTime < _nextPrune) return;
            _nextPrune = Time.unscaledTime + PruneIntervalS;
            _vehicles.Prune();
            _map.Prune();
        }

        void Visit(Renderer renderer)
        {
            var materials = renderer.sharedMaterials;
            if (materials.Length == 0) return;
            if (renderer.enabled && renderer.gameObject.activeInHierarchy) _drawSlots += materials.Length;
            bool vehicle = IsVehicle(renderer, materials);
            bool full = _tier >= ModuleTier.Medium;
            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null || material.name.StartsWith("BetterGraphics_", StringComparison.Ordinal)) continue;
                string shader = material.shader != null ? material.shader.name : "";
                if (!full || !vehicle) _map.Consider(material, shader, vehicle, renderer.name);
                if (full && vehicle && _vehicles.Consider(renderer, material, shader, materials.Length) && _expandedRoots.Add(renderer.transform.root.Pointer))
                    _scan.EnqueueHierarchy(renderer.transform.root);
            }
        }

        // Peça de veículo: é de um modelo de ônibus (.ini na raiz), do veículo atual (inclui Fase Extra) ou tem um
        // corpo físico acima dela. O cenário estático não tem; testar a raiz inteira pegava o mapa.
        bool IsVehicle(Renderer renderer, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material> materials)
        {
            var root = renderer.transform.root;
            if (_vehicleRoots.TryGetValue(root.Pointer, out bool cached) && cached) return true;
            if (root.name.Contains(".ini", StringComparison.OrdinalIgnoreCase)) return _vehicleRoots[root.Pointer] = true;
            if (Veiculo.Raiz != null && root == Veiculo.Raiz) return _vehicleRoots[root.Pointer] = true;
            for (int i = 0; i < materials.Length; i++)
            {
                var m = materials[i];
                if (m == null || m.shader == null) continue;
                string s = m.shader.name ?? "";
                if (ExtraBus.IsExtraShader(s) || ExtraBus.IsPigletShader(s)) return _vehicleRoots[root.Pointer] = true;
            }
            return renderer.GetComponentInParent<Rigidbody>() != null;
        }

        void RestoreAll()
        {
            _map.Restore();
            // Antes de o verniz sair: o bloco fica na posição dele na lista de materiais.
            ForgetBusPaint();
            _vehicles.Restore();
            _scan.Reset();
            _drawSlots = 0;
            _vehicleRoots.Clear();
            _expandedRoots.Clear();
        }

        public string Describe() => _tier == ModuleTier.Off ? "desligado" : FormattableString.Invariant(
            $"{_tier}: renderers vistos {_scan.Seen} (fila {_scan.Pending}), mapa {_map.MapCount}, asfalto {_map.AsphaltCount}, verniz em {_vehicles.CoatCount} peças (+{_vehicles.CoatCount} chamadas sobre {_drawSlots}, {(_drawSlots > 0 ? 100.0 * _vehicles.CoatCount / _drawSlots : 0):0.00}%), vidros {_vehicles.GlassCount}, extra {_vehicles.ExtraCount}, entradas {_vehicles.Entries} | vidros vistos: {_vehicles.GlassMaterials()}");
    }
}
