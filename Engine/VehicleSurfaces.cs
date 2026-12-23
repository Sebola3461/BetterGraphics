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
        enum PaintRole { CoatedPaint, RefPaint, Matte, Neutral, Metal }

        sealed class Paint
        {
            internal Material Material;
            internal PaintRole Role;
            internal bool ChangedReflectionsOff, ReflectionsOff, ChangedGlossyReflections;
            internal bool StrippedMaps, MetalMap, SpecMap;
            internal bool ChangedGloss, ChangedGlossScale, ChangedMetallic;
            internal float Gloss, Metallic, GlossScale, GlossyReflections;
            internal float WrittenGloss, WrittenMetallic, WrittenGlossScale;
            // Renderers vivos que usam o material: tráfego do mesmo modelo divide a tinta, e ela só volta ao original
            // quando o último deles some da cena.
            internal readonly List<Renderer> Owners = new();
        }

        const float NeutralVehicleGlossCap = 0.16f;
        const float VehicleMetalCap = 0.85f;

        static readonly string[] MatteVehicleWords =
        {
            "roda", "pneu", "wheel", "tire", "tyre", "calota", "cubo", "freio", "eixo",
            "borracha", "sanfona", "rubber", "goma", "vedac",
            "banco", "assento", "encosto", "seat", "piso", "floor",
            "tapete", "carpet", "tecido", "fabric", "painel", "dash",
            "volante", "fosco", "matte", "escada", "degrau",
            "parachoque", "para-choque", "bumper", "limpador", "wiper",
            "grade", "grille", "grelha", "chassi", "chassis",
        };

        static readonly string[] MetalVehicleWords =
        {
            "metal", "inox", "aço", "steel", "chrome", "cromo", "alumin", "galv",
        };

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
        // Sobe a cada peça envernizada. A contagem não serve para notar peça nova: outra pode ter saído no mesmo quadro.
        internal int CoatVersion { get; private set; }
        internal int GlassCount => _glazed.Count;
        internal int ExtraCount { get; private set; }
        // O verniz entra depois do único material da peça.
        internal const int CoatSlot = 1;

        internal List<Renderer> CoatedParts(Transform vehicle)
        {
            var parts = new List<Renderer>();
            foreach (var (renderer, _) in _coated.Values)
            {
                if (renderer == null || !renderer.transform.IsChildOf(vehicle)) continue;
                var materials = renderer.sharedMaterials;
                if (materials.Length > CoatSlot && materials[CoatSlot] == _coat) parts.Add(renderer);
            }
            return parts;
        }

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
            if (shader == "Standard")
            {
                if (IsMattePart(renderer, material))
                {
                    MatteBase(material);
                    Own(renderer, material);
                    return false;
                }
                if (renderer.name.Contains("_ref", StringComparison.Ordinal))
                {
                    Coat(renderer, material, materialCount);
                    Own(renderer, material);
                    return false;
                }
                if (material.renderQueue < 2500)
                {
                    NeutralizeVehicleStandard(material);
                    Own(renderer, material);
                    return false;
                }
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
            if (Holds(_coated, renderer)) return;
            if (_noCoat || materialCount != 1 || SubMeshes(renderer) > 1)
            {
                // Peças "_ref" multimaterial (frisos, molduras, cabeçalhos pretos, portas) não recebem a segunda camada
                // de ClearCoat, mas ainda precisam sair do metallic/gloss 1,00 + _METALLICGLOSSMAP do jogo.
                PaintBase(paint, PaintRole.RefPaint);
                return;
            }
            if (_coat == null)
            {
                var shader = ShaderPackage.Load("ClearCoat");
                if (shader == null) { _noCoat = true; PaintBase(paint, PaintRole.RefPaint); return; }
                _coat = new Material(shader) { name = "BetterGraphics_ClearCoat", hideFlags = HideFlags.DontUnloadUnusedAsset };
            }
            var original = renderer.sharedMaterials;
            _coated[renderer.Pointer] = (renderer, original);
            CoatVersion++;
            renderer.sharedMaterials = new[] { paint, _coat };
            PaintBase(paint, PaintRole.CoatedPaint);
        }

        // A tinta embaixo do verniz fica dielétrica e semifosca: o brilho de espelho é do verniz.
        // Desliga _METALLICGLOSSMAP/_SPECGLOSSMAP falsos (basicwhite / sem textura) e ajusta _GlossMapScale, senão o
        // Standard da Unity ignorava _Glossiness e escrevia smoothness 1,00 no G-buffer.
        void PaintBase(Material m, PaintRole role)
        {
            if (_paints.TryGetValue(m.Pointer, out var known) && known.Material == m)
            {
                return;
            }
            if (!m.HasProperty("_Glossiness")) return;

            bool stripMaps = ShouldStripMetallicMap(m);
            bool metalMap = m.IsKeywordEnabled("_METALLICGLOSSMAP");
            bool specMap = m.IsKeywordEnabled("_SPECGLOSSMAP");
            bool reflOff = m.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF");
            bool hasScale = m.HasProperty("_GlossMapScale");
            bool hasMet = m.HasProperty("_Metallic");
            bool hasGlossyRefl = m.HasProperty("_GlossyReflections");
            float target = _tuning.PaintBase;

            var p = new Paint
            {
                Material = m,
                Role = role,
                StrippedMaps = stripMaps && (metalMap || specMap),
                MetalMap = metalMap,
                SpecMap = specMap,
                ChangedReflectionsOff = role == PaintRole.CoatedPaint && reflOff,
                ReflectionsOff = reflOff,
                ChangedGlossyReflections = role == PaintRole.CoatedPaint && hasGlossyRefl,
                GlossyReflections = hasGlossyRefl ? m.GetFloat("_GlossyReflections") : 0f,
                Gloss = m.GetFloat("_Glossiness"),
                ChangedGloss = true,
                WrittenGloss = target,
                GlossScale = hasScale ? m.GetFloat("_GlossMapScale") : 0f,
                ChangedGlossScale = hasScale,
                WrittenGlossScale = target,
                Metallic = hasMet ? m.GetFloat("_Metallic") : 0f,
                ChangedMetallic = hasMet,
                WrittenMetallic = 0f,
            };
            _paints[m.Pointer] = p;

            if (p.StrippedMaps)
            {
                if (metalMap) m.DisableKeyword("_METALLICGLOSSMAP");
                if (specMap) m.DisableKeyword("_SPECGLOSSMAP");
            }
            if (p.ChangedReflectionsOff) m.DisableKeyword("_GLOSSYREFLECTIONS_OFF");
            if (p.ChangedGlossyReflections) m.SetFloat("_GlossyReflections", 1f);
            m.SetFloat("_Glossiness", target);
            if (hasScale) m.SetFloat("_GlossMapScale", target);
            if (hasMet) m.SetFloat("_Metallic", 0f);
        }

        // Borracha, sanfona, pneu, rodas, bancos, piso e peças foscas do veículo nunca ganham verniz e perdem o brilho plástico.
        void MatteBase(Material m)
        {
            if ((_paints.TryGetValue(m.Pointer, out var known) && known.Material == m) || !m.HasProperty("_Glossiness")) return;
            bool metalMap = m.IsKeywordEnabled("_METALLICGLOSSMAP");
            bool specMap = m.IsKeywordEnabled("_SPECGLOSSMAP");
            bool stripMaps = metalMap || specMap;
            float origGloss = m.GetFloat("_Glossiness");
            bool hasScale = m.HasProperty("_GlossMapScale");
            float origScale = hasScale ? m.GetFloat("_GlossMapScale") : 0f;
            bool hasMet = m.HasProperty("_Metallic");
            float origMet = hasMet ? m.GetFloat("_Metallic") : 0f;
            float target = _tuning.MapGloss;
            bool needGloss = origGloss > target + 0.005f;
            bool needScale = hasScale && origScale > target + 0.005f;
            bool needMet = hasMet && origMet > 0.01f;
            if (!stripMaps && !needGloss && !needScale && !needMet) return;

            var p = new Paint
            {
                Material = m,
                Role = PaintRole.Matte,
                StrippedMaps = stripMaps,
                MetalMap = metalMap,
                SpecMap = specMap,
                Gloss = origGloss,
                ChangedGloss = needGloss,
                WrittenGloss = needGloss ? target : origGloss,
                GlossScale = origScale,
                ChangedGlossScale = needScale,
                WrittenGlossScale = target,
                Metallic = origMet,
                ChangedMetallic = needMet,
                WrittenMetallic = 0f,
            };
            _paints[m.Pointer] = p;
            if (metalMap) m.DisableKeyword("_METALLICGLOSSMAP");
            if (specMap) m.DisableKeyword("_SPECGLOSSMAP");
            if (needGloss) m.SetFloat("_Glossiness", target);
            if (needScale) m.SetFloat("_GlossMapScale", target);
            if (needMet) m.SetFloat("_Metallic", 0f);
        }

        // Demais materiais Standard opacos do veículo (frisos pretos, molduras, colunas, grade, basicwhite, matvazio): o
        // jogo os entrega com metallic 0,35–1,00, gloss 0,70–3,00 e _METALLICGLOSSMAP, o que no deferred reflete o céu HDR
        // com mais brilho que a lataria branca em contraluz.
        void NeutralizeVehicleStandard(Material m)
        {
            if ((_paints.TryGetValue(m.Pointer, out var known) && known.Material == m) || !m.HasProperty("_Glossiness")) return;
            if (m.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF"))
            {
                MatteBase(m);
                return;
            }

            bool metal = LooksMetal(m);
            bool metalMap = m.IsKeywordEnabled("_METALLICGLOSSMAP");
            bool specMap = m.IsKeywordEnabled("_SPECGLOSSMAP");
            bool stripMaps = ShouldStripMetallicMap(m) && (metalMap || specMap);
            float origGloss = m.GetFloat("_Glossiness");
            bool hasScale = m.HasProperty("_GlossMapScale");
            float origScale = hasScale ? m.GetFloat("_GlossMapScale") : 0f;
            bool hasMet = m.HasProperty("_Metallic");
            float origMet = hasMet ? m.GetFloat("_Metallic") : 0f;

            float glossCap = metal ? _tuning.MetalGloss : NeutralVehicleGlossCap;
            float targetMet = metal ? Math.Min(origMet, VehicleMetalCap) : 0f;
            bool needGloss = origGloss > glossCap + 0.005f;
            bool needScale = hasScale && origScale > glossCap + 0.005f;
            bool needMet = hasMet && (metal ? origMet > VehicleMetalCap + 0.01f : origMet > 0.01f);
            if (!stripMaps && !needGloss && !needScale && !needMet) return;

            var p = new Paint
            {
                Material = m,
                Role = metal ? PaintRole.Metal : PaintRole.Neutral,
                StrippedMaps = stripMaps,
                MetalMap = metalMap,
                SpecMap = specMap,
                Gloss = origGloss,
                ChangedGloss = needGloss,
                WrittenGloss = needGloss ? glossCap : origGloss,
                GlossScale = origScale,
                ChangedGlossScale = needScale,
                WrittenGlossScale = glossCap,
                Metallic = origMet,
                ChangedMetallic = needMet,
                WrittenMetallic = targetMet,
            };
            _paints[m.Pointer] = p;
            if (stripMaps)
            {
                if (metalMap) m.DisableKeyword("_METALLICGLOSSMAP");
                if (specMap) m.DisableKeyword("_SPECGLOSSMAP");
            }
            if (needGloss) m.SetFloat("_Glossiness", glossCap);
            if (needScale) m.SetFloat("_GlossMapScale", glossCap);
            if (needMet) m.SetFloat("_Metallic", targetMet);
        }

        static bool ShouldStripMetallicMap(Material m)
        {
            if (m.name.StartsWith("basicwhite", StringComparison.Ordinal)) return true;
            if (!m.HasProperty("_MetallicGlossMap")) return true;
            return m.GetTexture("_MetallicGlossMap") == null;
        }

        internal void ApplyTuning()
        {
            foreach (var p in _paints.Values)
            {
                var m = p.Material;
                if (m == null) continue;
                float target = p.Role switch
                {
                    PaintRole.Matte => Math.Min(p.Gloss, _tuning.MapGloss),
                    PaintRole.Metal => Math.Min(p.Gloss, _tuning.MetalGloss),
                    PaintRole.Neutral => Math.Min(p.Gloss, NeutralVehicleGlossCap),
                    _ => _tuning.PaintBase,
                };
                if (p.ChangedGloss && Mathf.Approximately(m.GetFloat("_Glossiness"), p.WrittenGloss))
                {
                    p.WrittenGloss = target;
                    m.SetFloat("_Glossiness", target);
                }
                if (p.ChangedGlossScale && m.HasProperty("_GlossMapScale") && Mathf.Approximately(m.GetFloat("_GlossMapScale"), p.WrittenGlossScale))
                {
                    float scaleTarget = p.Role == PaintRole.Matte ? Math.Min(p.GlossScale, _tuning.MapGloss)
                        : p.Role == PaintRole.Metal ? Math.Min(p.GlossScale, _tuning.MetalGloss)
                        : p.Role == PaintRole.Neutral ? Math.Min(p.GlossScale, NeutralVehicleGlossCap)
                        : target;
                    p.WrittenGlossScale = scaleTarget;
                    m.SetFloat("_GlossMapScale", scaleTarget);
                }
            }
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
            clone.SetFloat("_BG_GlassAdditiveTex", game.shader.name == "Glass Reflective" ? 1f : 0f);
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

        void Own(Renderer renderer, Material material)
        {
            if (!_paints.TryGetValue(material.Pointer, out var p) || p.Material != material) return;
            foreach (var owner in p.Owners)
                if (owner != null && owner.Pointer == renderer.Pointer) return;
            p.Owners.Add(renderer);
        }

        static bool HasLiveOwner(Paint p)
        {
            p.Owners.RemoveAll(owner => owner == null);
            return p.Owners.Count > 0;
        }

        // Veículo destruído (tráfego que some): a entrada guarda a lista de materiais e o material de origem, e isso
        // impede o UnloadUnusedAssets de liberar materiais e adesivos dele. Sem a poda, a memória cresce a viagem toda.
        internal void Prune()
        {
            PruneRenderers(_coated);
            PruneRenderers(_glazed);
            // A entrada segura o material, então ele nunca vira null: sai a tinta que nenhum renderer vivo usa mais, de
            // volta ao original (o material pode ser do modelo e voltar com o próximo veículo igual).
            var dead = new List<IntPtr>();
            foreach (var (key, p) in _paints)
                if (!HasLiveOwner(p)) dead.Add(key);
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
            if (p.StrippedMaps)
            {
                if (p.MetalMap && !m.IsKeywordEnabled("_METALLICGLOSSMAP")) m.EnableKeyword("_METALLICGLOSSMAP");
                if (p.SpecMap && !m.IsKeywordEnabled("_SPECGLOSSMAP")) m.EnableKeyword("_SPECGLOSSMAP");
            }
            if (p.ChangedReflectionsOff && p.ReflectionsOff && !m.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF")) m.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
            if (p.ChangedGlossyReflections && m.HasProperty("_GlossyReflections") && m.GetFloat("_GlossyReflections") == 1f) m.SetFloat("_GlossyReflections", p.GlossyReflections);
            if (p.ChangedGloss && Mathf.Approximately(m.GetFloat("_Glossiness"), p.WrittenGloss)) m.SetFloat("_Glossiness", p.Gloss);
            if (p.ChangedGlossScale && m.HasProperty("_GlossMapScale") && Mathf.Approximately(m.GetFloat("_GlossMapScale"), p.WrittenGlossScale)) m.SetFloat("_GlossMapScale", p.GlossScale);
            if (p.ChangedMetallic && m.HasProperty("_Metallic") && Mathf.Approximately(m.GetFloat("_Metallic"), p.WrittenMetallic)) m.SetFloat("_Metallic", p.Metallic);
        }

        static bool IsMattePart(Renderer renderer, Material material)
        {
            if (MatchesMatte(renderer.name) || MatchesMatte(material.name)) return true;
            // "_ref" é a marca de lataria do modelo: pai ("Chassi") e atlas de textura são genéricos demais para tirar o verniz.
            if (renderer.name.Contains("_ref", StringComparison.Ordinal)) return false;
            var texture = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
            if (texture != null && MatchesMatte(texture.name)) return true;
            // Rodas e pneus costumam ter malhas genéricas ("Cylinder.001") filhas de "leftwheel1" / "roda" / "parentSuspensao*".
            var root = renderer.transform.root;
            var parent = renderer.transform.parent;
            for (int depth = 0; depth < 2 && parent != null && parent != root; depth++, parent = parent.parent)
                if (MatchesMatte(parent.name)) return true;
            return false;
        }

        static bool MatchesMatte(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var word in MatteVehicleWords)
                if (text.Contains(word, StringComparison.OrdinalIgnoreCase))
                    return true;
            return ContainsToken(text, "rim") || ContainsToken(text, "aro");
        }

        static bool LooksMetal(Material m)
        {
            var texture = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            string name = (texture != null ? texture.name : "") + " " + m.name;
            foreach (var word in MetalVehicleWords)
                if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
            return ContainsToken(name, "aco");
        }

        static bool ContainsToken(string text, string token)
        {
            int idx = 0;
            while ((idx = text.IndexOf(token, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                bool leftOk = idx == 0 || !char.IsLetter(text[idx - 1]);
                int end = idx + token.Length;
                bool rightOk = end >= text.Length || !char.IsLetter(text[end]);
                if (leftOk && rightOk) return true;
                idx = end;
            }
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
