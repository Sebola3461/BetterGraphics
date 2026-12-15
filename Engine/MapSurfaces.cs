using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Materiais do cenário (cada regra guarda o estado original e devolve ao desligar):
    //  - "basicwhite": o carregador do jogo cria cada material como cópia de um Standard com metallic 0,6 e
    //    _METALLICGLOSSMAP (até em objetos dinâmicos/tráfego). Vira dielétrico fosco, salvo peças realmente metálicas;
    //  - asfalto e superfícies "wet" / "_wetsurface": no seco ficam com brilho fosco (AsphaltDryGloss); na chuva o
    //    jogo/Molhado sobe o reflexo;
    //  - materiais com _GLOSSYREFLECTIONS_OFF: no Forward o jogo escondia o brilho com essa keyword, mas o Deferred
    //    ignora _GLOSSYREFLECTIONS_OFF e deixava concreto/asfalto/faixas espelhados (gloss 0,5 / scale 1,0). Aqui
    //    respeitamos a intenção fosca reduzindo a lisura no G-buffer;
    //  - demais Standard opacos do mapa (ex.: malhas combinadas "lote" com material "Standard" a gloss 0,25–0,95):
    //    limitados ao teto fosco do mapa, preservando metais identificados pelo nome.
    internal sealed class MapSurfaces
    {
        sealed class Saved
        {
            internal Material Material;
            internal bool Metal, StrippedMaps, ChangedMetallic, ChangedGloss, ChangedGlossScale;
            internal bool MetalMap, SpecMap;
            // Só teve o brilho limitado: um ajuste novo nunca passa do brilho original do material.
            internal bool Capped;
            internal float Metallic, Gloss, GlossScale;
            internal float WrittenMetallic, WrittenGloss, WrittenGlossScale;
        }

        static readonly string[] MetalWords = { "metal", "inox", "aço", "steel", "chrome", "cromo", "alumin", "galv" };

        readonly MaterialsTuning _tuning;
        readonly Dictionary<IntPtr, Saved> _map = new(), _asphalt = new();

        internal MapSurfaces(MaterialsTuning tuning) => _tuning = tuning;

        internal int MapCount => _map.Count;
        internal int AsphaltCount => _asphalt.Count;

        // Material destruído com o que o carregou (troca de bairro do mapa, veículo): a entrada só ocupa memória.
        internal void Prune()
        {
            PruneDead(_map);
            PruneDead(_asphalt);
        }

        static void PruneDead(Dictionary<IntPtr, Saved> map)
        {
            var dead = new List<IntPtr>();
            foreach (var (key, s) in map)
                if (s.Material == null) dead.Add(key);
            foreach (var key in dead) map.Remove(key);
        }

        internal void Consider(Material material, string shader, bool vehicle, string rendererName)
        {
            if (shader != "Standard") return;
            string rname = rendererName ?? "";
            bool refBody = rname.Contains("_ref", StringComparison.Ordinal);

            // "basicwhite" com metallic 0,6 / gloss 0,7 aparece até em props e tráfego (com Rigidbody): limpar sempre,
            // exceto se for lataria marcada como "_ref".
            if (material.name.StartsWith("basicwhite", StringComparison.Ordinal))
            {
                if (!refBody) BasicWhiteMaterial(material);
                return;
            }

            if (vehicle)
            {
                // Materiais de veículo explicitamente marcados sem reflexo no Forward (_GLOSSYREFLECTIONS_OFF) mas com
                // gloss alto (ex.: matvazio com gloss 0,33–3,0) brilhariam no Deferred; respeitamos a intenção fosca.
                if (!refBody && material.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF"))
                    CapGlossInDeferred(material, _tuning.MapGloss, stripMetallicIfNonMetal: true);
                return;
            }

            if (IsAsphalt(material, rname))
            {
                Asphalt(material);
                return;
            }

            if (material.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF"))
            {
                CapGlossInDeferred(material, _tuning.MapGloss, stripMetallicIfNonMetal: true);
                return;
            }

            // Demais materiais Standard opacos do mapa (lotes estáticos "Standard", prédios, muros, calçadas, etc.).
            if (material.renderQueue < 2500)
                GenericMapMaterial(material);
        }

        void BasicWhiteMaterial(Material m)
        {
            if (_map.TryGetValue(m.Pointer, out var known) && known.Material == m) return;
            bool metal = LooksMetal(m);
            var saved = new Saved
            {
                Material = m,
                Metal = metal,
                StrippedMaps = true,
                MetalMap = m.IsKeywordEnabled("_METALLICGLOSSMAP"),
                SpecMap = m.IsKeywordEnabled("_SPECGLOSSMAP"),
                Metallic = m.GetFloat("_Metallic"),
                Gloss = m.GetFloat("_Glossiness"),
                GlossScale = m.GetFloat("_GlossMapScale"),
            };
            float targetGloss = metal ? _tuning.MetalGloss : _tuning.MapGloss;
            saved.WrittenMetallic = metal ? 1f : 0f;
            saved.WrittenGloss = targetGloss;
            saved.WrittenGlossScale = targetGloss;
            saved.ChangedMetallic = true;
            saved.ChangedGloss = true;
            saved.ChangedGlossScale = true;
            _map[m.Pointer] = saved;

            m.DisableKeyword("_METALLICGLOSSMAP");
            m.DisableKeyword("_SPECGLOSSMAP");
            m.SetFloat("_Metallic", saved.WrittenMetallic);
            m.SetFloat("_Glossiness", saved.WrittenGloss);
            m.SetFloat("_GlossMapScale", saved.WrittenGlossScale);
        }

        void GenericMapMaterial(Material m)
        {
            if (_map.TryGetValue(m.Pointer, out var known) && known.Material == m) return;
            bool metal = LooksMetal(m);
            float origMet = m.GetFloat("_Metallic");
            float origGloss = m.GetFloat("_Glossiness");
            float origScale = m.GetFloat("_GlossMapScale");
            float targetGloss = metal ? _tuning.MetalGloss : _tuning.MapGloss;

            bool needMet = metal ? origMet < 0.99f : (origMet > 0.01f && origMet < 0.85f);
            bool needGloss = metal ? Math.Abs(origGloss - targetGloss) > 0.01f : origGloss > targetGloss + 0.005f;
            bool needScale = !metal && origScale > targetGloss + 0.005f;
            if (!needMet && !needGloss && !needScale) return;

            var saved = new Saved
            {
                Material = m,
                Metal = metal,
                Capped = !metal,
                Metallic = origMet,
                Gloss = origGloss,
                GlossScale = origScale,
            };
            if (needMet)
            {
                saved.ChangedMetallic = true;
                saved.WrittenMetallic = metal ? 1f : 0f;
                m.SetFloat("_Metallic", saved.WrittenMetallic);
            }
            if (needGloss)
            {
                saved.ChangedGloss = true;
                saved.WrittenGloss = targetGloss;
                m.SetFloat("_Glossiness", saved.WrittenGloss);
            }
            if (needScale)
            {
                saved.ChangedGlossScale = true;
                saved.WrittenGlossScale = targetGloss;
                m.SetFloat("_GlossMapScale", saved.WrittenGlossScale);
            }
            _map[m.Pointer] = saved;
        }

        void CapGlossInDeferred(Material m, float maxGloss, bool stripMetallicIfNonMetal)
        {
            if (_map.TryGetValue(m.Pointer, out var known) && known.Material == m) return;
            bool metal = LooksMetal(m);
            float origMet = m.GetFloat("_Metallic");
            float origGloss = m.GetFloat("_Glossiness");
            float origScale = m.GetFloat("_GlossMapScale");
            float cap = metal ? _tuning.MetalGloss : maxGloss;

            bool needMet = stripMetallicIfNonMetal && !metal && origMet > 0.01f;
            bool needGloss = origGloss > cap + 0.005f;
            bool needScale = origScale > cap + 0.005f;
            if (!needMet && !needGloss && !needScale) return;

            var saved = new Saved
            {
                Material = m,
                Metal = metal,
                Capped = true,
                Metallic = origMet,
                Gloss = origGloss,
                GlossScale = origScale,
            };
            if (needMet)
            {
                saved.ChangedMetallic = true;
                saved.WrittenMetallic = 0f;
                m.SetFloat("_Metallic", 0f);
            }
            if (needGloss)
            {
                saved.ChangedGloss = true;
                saved.WrittenGloss = cap;
                m.SetFloat("_Glossiness", cap);
            }
            if (needScale)
            {
                saved.ChangedGlossScale = true;
                saved.WrittenGlossScale = cap;
                m.SetFloat("_GlossMapScale", cap);
            }
            _map[m.Pointer] = saved;
        }

        void Asphalt(Material m)
        {
            if (_asphalt.TryGetValue(m.Pointer, out var known) && known.Material == m) return;
            float origGloss = m.GetFloat("_Glossiness");
            float origScale = m.GetFloat("_GlossMapScale");
            float target = _tuning.AsphaltGloss;
            var saved = new Saved
            {
                Material = m,
                Gloss = origGloss,
                GlossScale = origScale,
                ChangedGloss = origGloss > target + 0.005f,
                WrittenGloss = Math.Min(origGloss, target),
                ChangedGlossScale = true,
                WrittenGlossScale = target,
            };
            _asphalt[m.Pointer] = saved;
            if (saved.ChangedGloss) m.SetFloat("_Glossiness", saved.WrittenGloss);
            m.SetFloat("_GlossMapScale", saved.WrittenGlossScale);
        }

        internal void ApplyTuning()
        {
            foreach (var s in _map.Values)
            {
                var m = s.Material;
                if (m == null) continue;
                float target = s.Metal ? _tuning.MetalGloss : _tuning.MapGloss;
                if (s.ChangedGloss && Mathf.Approximately(m.GetFloat("_Glossiness"), s.WrittenGloss))
                {
                    s.WrittenGloss = s.Capped ? Math.Min(s.Gloss, target) : target;
                    m.SetFloat("_Glossiness", s.WrittenGloss);
                }
                if (s.ChangedGlossScale && Mathf.Approximately(m.GetFloat("_GlossMapScale"), s.WrittenGlossScale))
                {
                    s.WrittenGlossScale = s.Capped ? Math.Min(s.GlossScale, target) : target;
                    m.SetFloat("_GlossMapScale", s.WrittenGlossScale);
                }
            }
            foreach (var s in _asphalt.Values)
            {
                var m = s.Material;
                if (m == null) continue;
                float target = _tuning.AsphaltGloss;
                if (s.ChangedGloss && Mathf.Approximately(m.GetFloat("_Glossiness"), s.WrittenGloss))
                {
                    s.WrittenGloss = Math.Min(s.Gloss, target);
                    m.SetFloat("_Glossiness", s.WrittenGloss);
                }
                if (s.ChangedGlossScale && Mathf.Approximately(m.GetFloat("_GlossMapScale"), s.WrittenGlossScale))
                {
                    s.WrittenGlossScale = target;
                    m.SetFloat("_GlossMapScale", target);
                }
            }
        }

        // Nome "wet*" / "asphalt*" / "asfalto*", objeto "_wetsurface*" ou mapa de poças Wet_Asphalt.
        static bool IsAsphalt(Material m, string rendererName)
        {
            if (m.name.StartsWith("wet", StringComparison.OrdinalIgnoreCase)
                || m.name.StartsWith("asphalt", StringComparison.OrdinalIgnoreCase)
                || m.name.StartsWith("asfalto", StringComparison.OrdinalIgnoreCase))
                return true;
            if (rendererName.Contains("_wetsurface", StringComparison.OrdinalIgnoreCase)) return true;
            var gloss = m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null;
            return gloss != null && gloss.name.Contains("Wet_Asphalt", StringComparison.OrdinalIgnoreCase);
        }

        static bool LooksMetal(Material m)
        {
            var texture = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            string name = (texture != null ? texture.name : "") + " " + m.name;
            foreach (var word in MetalWords)
                if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
            // "aco" só como palavra isolada (evita falsos positivos em "espaco", "terraco", "terracota", "buraco").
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

        internal void Restore()
        {
            // Regra do valor escrito: parâmetro que o jogo mexeu depois (chuva no asfalto, por exemplo) fica como o jogo deixou.
            foreach (var s in _map.Values)
            {
                var m = s.Material;
                if (m == null) continue;
                if (s.StrippedMaps)
                {
                    if (s.MetalMap && !m.IsKeywordEnabled("_METALLICGLOSSMAP")) m.EnableKeyword("_METALLICGLOSSMAP");
                    if (s.SpecMap && !m.IsKeywordEnabled("_SPECGLOSSMAP")) m.EnableKeyword("_SPECGLOSSMAP");
                }
                if (s.ChangedMetallic && Mathf.Approximately(m.GetFloat("_Metallic"), s.WrittenMetallic)) m.SetFloat("_Metallic", s.Metallic);
                if (s.ChangedGloss && Mathf.Approximately(m.GetFloat("_Glossiness"), s.WrittenGloss)) m.SetFloat("_Glossiness", s.Gloss);
                if (s.ChangedGlossScale && Mathf.Approximately(m.GetFloat("_GlossMapScale"), s.WrittenGlossScale)) m.SetFloat("_GlossMapScale", s.GlossScale);
            }
            foreach (var s in _asphalt.Values)
            {
                var m = s.Material;
                if (m == null) continue;
                if (s.ChangedGloss && Mathf.Approximately(m.GetFloat("_Glossiness"), s.WrittenGloss)) m.SetFloat("_Glossiness", s.Gloss);
                if (s.ChangedGlossScale && Mathf.Approximately(m.GetFloat("_GlossMapScale"), s.WrittenGlossScale)) m.SetFloat("_GlossMapScale", s.GlossScale);
            }
            Forget();
        }

        // Troca de cena: os materiais do mapa foram junto com ela.
        internal void Forget()
        {
            _map.Clear();
            _asphalt.Clear();
        }
    }
}
