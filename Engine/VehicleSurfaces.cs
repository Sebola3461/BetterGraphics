using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Lataria e vidros dos veículos (regras da 2.0):
    //  - verniz: as peças "_ref" (marca de lataria refletiva dos veículos) ganham um material a mais com o shader
    //    ClearCoat, que desenha a película lisa por cima da tinta; a tinta embaixo fica dielétrica e semifosca. O material
    //    do veículo não é trocado: cada mod de ônibus traz o seu. Só peças de um material e um submesh (o material extra
    //    redesenha o último submesh), e nunca rodas (pneu é borracha fosca);
    //  - vidro: o vidro do jogo só soma reflexo por cima do interior claro, e o reflexo some. O VehicleGlass tem Fresnel
    //    e transmissão por peça (para-brisa claro, janelas laterais fumê).
    internal sealed class VehicleSurfaces
    {
        sealed class Paint { internal Material Material; internal bool ReflectionsOff; internal float Gloss, Metallic, GlossyReflections, WrittenGloss; }

        static readonly string[] WheelWords = { "roda", "pneu", "wheel", "tire", "tyre", "rim" };

        readonly MaterialsTuning _tuning;
        readonly Dictionary<IntPtr, (Renderer Renderer, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material> Materials)> _coated = new(), _glazed = new();
        readonly Dictionary<IntPtr, Paint> _paints = new();
        readonly Dictionary<IntPtr, bool> _glassFront = new();
        // O clone guarda o material do jogo de onde veio: o endereço de um material destruído volta para outro, e o ônibus
        // novo herdaria o adesivo do anterior.
        readonly Dictionary<IntPtr, (Material Source, Material Clone)> _glassClones = new();
        Material _coat;
        Shader _glassShader;
        bool _noCoat, _noGlass;
        float _appliedSide = -1f, _appliedFront = -1f;

        internal VehicleSurfaces(MaterialsTuning tuning) => _tuning = tuning;

        internal int CoatCount => _coated.Count;
        internal int GlassCount => _glazed.Count;
        internal int ExtraCount { get; private set; }
        internal int Entries => _coated.Count + _glazed.Count + _paints.Count + _glassClones.Count;
        readonly HashSet<string> _glassSeen = new();

        // Lab: shader e textura de cada vidro de veículo visto (trocado ou não), para conferir mods fora do padrão.
        internal string GlassMaterials() => string.Join("; ", _glassSeen);

        // Devolve true se a peça é vidro de veículo: aí a varredura também traz as versões inativas das janelas.
        internal bool Consider(Renderer renderer, Material material, string shader, int materialCount)
        {
            // Materiais da Fase Extra (Extra/Standard, Extra/Paint, Extra/Glass) já têm PBR, verniz e chuva próprios:
            // não duplicamos ClearCoat nem trocamos por VehicleGlass.
            if (ExtraBus.IsExtraShader(shader))
            {
                ExtraCount++;
                if (shader == "Extra/Glass" && _glassSeen.Count < 12)
                {
                    var texture = material.HasProperty("_baseColorTexture") ? material.GetTexture("_baseColorTexture") : null;
                    _glassSeen.Add($"{shader} [{material.name}] tex {(texture != null ? texture.name : "-")}");
                }
                return false;
            }
            if (shader == "Standard" && renderer.name.Contains("_ref", StringComparison.Ordinal) && !IsWheel(renderer.name))
            {
                Coat(renderer, material, materialCount);
                return false;
            }
            // "Steamy Refract" é a janela molhada que o jogo liga na chuva: fica com o jogo até o vidro de chuva (E7).
            bool glass = shader == "Glass Reflective"
                || (shader.StartsWith("OneClick Glass", StringComparison.Ordinal) && !shader.Contains("Steamy", StringComparison.Ordinal));
            if (_glassSeen.Count < 12 && (glass || shader.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0 || shader.IndexOf("transparent", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var texture = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
                _glassSeen.Add($"{shader} [{material.name}] tex {(texture != null ? texture.name : "-")}");
            }
            return glass && materialCount == 1 && Glaze(renderer, material);
        }

        void Coat(Renderer renderer, Material paint, int materialCount)
        {
            if (_noCoat || Holds(_coated, renderer) || materialCount != 1 || SubMeshes(renderer) > 1) return;
            if (_coat == null)
            {
                var shader = ShaderPackage.Load("ClearCoat");
                if (shader == null) { _noCoat = true; return; }
                _coat = new Material(shader) { name = "BetterGraphics_ClearCoat", hideFlags = HideFlags.DontUnloadUnusedAsset };
            }
            var original = renderer.sharedMaterials;
            _coated[renderer.Pointer] = (renderer, original);
            renderer.sharedMaterials = new[] { paint, _coat };
            PaintBase(paint);
        }

        // A tinta embaixo do verniz fica dielétrica e semifosca: o brilho de espelho é do verniz.
        void PaintBase(Material m)
        {
            if ((_paints.TryGetValue(m.Pointer, out var known) && known.Material == m) || !m.HasProperty("_Glossiness")) return;
            _paints[m.Pointer] = new Paint
            {
                Material = m, ReflectionsOff = m.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF"), Gloss = m.GetFloat("_Glossiness"),
                Metallic = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f,
                GlossyReflections = m.HasProperty("_GlossyReflections") ? m.GetFloat("_GlossyReflections") : 0f,
                WrittenGloss = _tuning.PaintBase,
            };
            m.DisableKeyword("_GLOSSYREFLECTIONS_OFF");
            if (m.HasProperty("_GlossyReflections")) m.SetFloat("_GlossyReflections", 1f);
            m.SetFloat("_Glossiness", _tuning.PaintBase);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        }

        bool Glaze(Renderer renderer, Material glass)
        {
            if (_noGlass || Holds(_glazed, renderer)) return false;
            // Peça pequena: na chuva o jogo liga outros objetos com o mesmo shader.
            if (renderer.bounds.size.magnitude > 16f) return false;
            if (_glassShader == null)
            {
                _glassShader = ShaderPackage.Load("VehicleGlass");
                if (_glassShader == null) { _noGlass = true; return false; }
            }
            _glazed[renderer.Pointer] = (renderer, renderer.sharedMaterials);
            renderer.sharedMaterials = new[] { GlassClone(glass) };
            bool front = FacesFrontOrBack(renderer);
            _glassFront[renderer.Pointer] = front;
            ApplyTransmission(renderer, front);
            return true;
        }

        Material GlassClone(Material game)
        {
            if (_glassClones.TryGetValue(game.Pointer, out var known) && known.Source == game && known.Clone != null) return known.Clone;
            var clone = new Material(_glassShader) { name = "BetterGraphics_VehicleGlass", renderQueue = game.renderQueue, hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (game.HasProperty("_Color")) clone.SetColor("_Color", game.GetColor("_Color"));
            if (game.HasProperty("_MainTex") && game.GetTexture("_MainTex") != null)
            {
                clone.SetTexture("_MainTex", game.GetTexture("_MainTex"));
                clone.SetTextureScale("_MainTex", game.GetTextureScale("_MainTex"));
                clone.SetTextureOffset("_MainTex", game.GetTextureOffset("_MainTex"));
            }
            _glassClones[game.Pointer] = (game, clone);
            return clone;
        }

        void ApplyTransmission(Renderer renderer, bool front)
        {
            var block = new MaterialPropertyBlock();
            block.SetFloat("_BG_GlassT", front ? _tuning.GlassFront : _tuning.GlassSide);
            renderer.SetPropertyBlock(block);
        }

        // Vidro voltado para a frente ou para trás do veículo (fino em z no espaço dele): para-brisa, vigia, farol.
        static bool FacesFrontOrBack(Renderer renderer)
        {
            var root = renderer.transform.root;
            var bounds = renderer.bounds;
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x, (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                var local = root.InverseTransformPoint(corner);
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }
            var size = max - min;
            return size.z < 0.4f * Mathf.Max(size.x, size.y);
        }

        // Por quadro: força do verniz, transmissão trocada no menu e o que muda com a câmera dentro do ônibus.
        internal void Frame(bool inside)
        {
            if (_coat != null)
            {
                _coat.SetFloat("_BG_CoatSmoothness", _tuning.CoatSmoothness);
                _coat.SetFloat("_BG_CoatStrength", _tuning.CoatStrength);
            }
            if (_glazed.Count == 0) return;
            Shader.SetGlobalFloat("_BG_GlassReflect", inside ? _tuning.GlassInsideReflect : 1f);
            Shader.SetGlobalFloat("_BG_GlassCamInside", inside ? 1f : 0f);
            Shader.SetGlobalFloat("_BG_GlassInsideT", _tuning.GlassInside);
            Shader.SetGlobalFloat("_BG_GlassHorizon", _tuning.GlassHorizon);
            if (_tuning.GlassSide == _appliedSide && _tuning.GlassFront == _appliedFront) return;
            (_appliedSide, _appliedFront) = (_tuning.GlassSide, _tuning.GlassFront);
            foreach (var (key, front) in _glassFront)
                if (_glazed.TryGetValue(key, out var entry) && entry.Renderer != null) ApplyTransmission(entry.Renderer, front);
        }

        // Mesmo endereço não basta: a entrada pode ser de um renderer destruído cujo endereço voltou para outro. A morta sai.
        static bool Holds(Dictionary<IntPtr, (Renderer Renderer, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material> Materials)> map, Renderer renderer)
        {
            if (!map.TryGetValue(renderer.Pointer, out var entry)) return false;
            if (entry.Renderer != null && entry.Renderer == renderer) return true;
            map.Remove(renderer.Pointer);
            return false;
        }

        // Veículo destruído (tráfego que some): a entrada guarda a lista de materiais e o material de origem, e isso
        // impede o UnloadUnusedAssets de liberar materiais e adesivos dele. Sem a poda, a memória cresce a viagem toda.
        internal void Prune()
        {
            PruneRenderers(_coated);
            PruneRenderers(_glazed);
            // A entrada segura o material, então ele nunca vira null: sai a tinta que nenhum verniz vivo usa mais, de volta
            // ao original (o material pode ser do modelo e voltar com o próximo veículo igual).
            var used = new HashSet<IntPtr>();
            foreach (var (_, materials) in _coated.Values)
                if (materials.Length > 0 && materials[0] != null) used.Add(materials[0].Pointer);
            var dead = new List<IntPtr>();
            foreach (var (key, p) in _paints)
                if (!used.Contains(key)) dead.Add(key);
            foreach (var key in dead)
            {
                RestorePaint(_paints[key]);
                _paints.Remove(key);
            }
            dead.Clear();
            foreach (var (key, entry) in _glassClones)
                if (entry.Source == null) dead.Add(key);
            foreach (var key in dead)
            {
                if (_glassClones[key].Clone != null) UnityEngine.Object.Destroy(_glassClones[key].Clone);
                _glassClones.Remove(key);
            }
        }

        void PruneRenderers(Dictionary<IntPtr, (Renderer Renderer, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material> Materials)> map)
        {
            var dead = new List<IntPtr>();
            foreach (var (key, entry) in map)
                if (entry.Renderer == null) dead.Add(key);
            foreach (var key in dead)
            {
                map.Remove(key);
                _glassFront.Remove(key);
            }
        }

        static void RestorePaint(Paint p)
        {
            var m = p.Material;
            if (m == null) return;
            if (p.ReflectionsOff && !m.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF")) m.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
            if (m.HasProperty("_GlossyReflections") && m.GetFloat("_GlossyReflections") == 1f) m.SetFloat("_GlossyReflections", p.GlossyReflections);
            if (m.GetFloat("_Glossiness") == p.WrittenGloss) m.SetFloat("_Glossiness", p.Gloss);
            if (m.HasProperty("_Metallic") && m.GetFloat("_Metallic") == 0f) m.SetFloat("_Metallic", p.Metallic);
        }

        static bool IsWheel(string name)
        {
            foreach (var word in WheelWords)
                if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static int SubMeshes(Renderer renderer)
        {
            if (renderer.TryCast<SkinnedMeshRenderer>() is { } skinned) return skinned.sharedMesh != null ? skinned.sharedMesh.subMeshCount : 1;
            var filter = renderer.GetComponent<MeshFilter>();
            return filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : 1;
        }

        internal void Restore()
        {
            // Regra do valor escrito: o que o jogo trocou depois (material, parâmetro) fica como o jogo deixou.
            foreach (var (renderer, materials) in _coated.Values)
            {
                if (renderer == null) continue;
                var current = renderer.sharedMaterials;
                if (current.Length == 2 && current[1] == _coat) renderer.sharedMaterials = materials;
            }
            foreach (var (renderer, materials) in _glazed.Values)
            {
                if (renderer == null) continue;
                var current = renderer.sharedMaterials;
                if (current.Length != 1 || current[0] == null || current[0].shader != _glassShader) continue;
                renderer.sharedMaterials = materials;
                renderer.SetPropertyBlock(null);
            }
            foreach (var p in _paints.Values) RestorePaint(p);
            _coated.Clear();
            _glazed.Clear();
            _paints.Clear();
            _glassFront.Clear();
            ExtraCount = 0;
            _appliedSide = _appliedFront = -1f;
        }
    }
}
