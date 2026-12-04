using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Materiais do cenário (regras da 2.0, uma por tipo de material, cada uma devolvendo o original ao desligar):
    //  - mapa: o carregador do jogo cria cada material como cópia de um "basicwhite" Standard com metallic 0,6 e
    //    _METALLICGLOSSMAP: parede, calçada e prédio viravam semimetal refletindo o céu (visual de plástico). Vira
    //    dielétrico fosco, e o que o nome diz que é metal (inox, aço, alumínio) vira metal de verdade;
    //  - asfalto e calçada "wet": vêm com _GLOSSYREFLECTIONS_OFF e nunca refletem nada; seco ganha um brilho leve
    //    (a parte molhada é da E7).
    internal sealed class MapSurfaces
    {
        sealed class Saved
        {
            internal Material Material;
            internal bool MetalMap, SpecMap, ReflectionsOff;
            internal float Metallic, Gloss, GlossScale, GlossyReflections, WrittenMetallic, WrittenGloss;
        }

        static readonly string[] MetalWords = { "metal", "inox", "aco", "aço", "steel", "chrome", "cromo", "alumin", "galv" };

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

        internal void Consider(Material material, string shader, bool vehicle)
        {
            if (shader != "Standard" || vehicle) return;
            if (IsAsphalt(material)) Asphalt(material);
            else if (material.name.StartsWith("basicwhite", StringComparison.Ordinal)) MapMaterial(material);
        }

        void MapMaterial(Material m)
        {
            if (_map.TryGetValue(m.Pointer, out var known) && known.Material == m) return;
            _map[m.Pointer] = new Saved
            {
                Material = m, MetalMap = m.IsKeywordEnabled("_METALLICGLOSSMAP"), SpecMap = m.IsKeywordEnabled("_SPECGLOSSMAP"),
                Metallic = m.GetFloat("_Metallic"), Gloss = m.GetFloat("_Glossiness"), GlossScale = m.GetFloat("_GlossMapScale"),
            };
            bool metal = LooksMetal(m);
            var saved = _map[m.Pointer];
            saved.WrittenMetallic = metal ? 1f : 0f;
            saved.WrittenGloss = metal ? _tuning.MetalGloss : _tuning.MapGloss;
            m.DisableKeyword("_METALLICGLOSSMAP");
            m.DisableKeyword("_SPECGLOSSMAP");
            m.SetFloat("_Metallic", saved.WrittenMetallic);
            m.SetFloat("_Glossiness", saved.WrittenGloss);
        }

        void Asphalt(Material m)
        {
            if (_asphalt.TryGetValue(m.Pointer, out var known) && known.Material == m) return;
            _asphalt[m.Pointer] = new Saved
            {
                Material = m, ReflectionsOff = m.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF"), GlossScale = m.GetFloat("_GlossMapScale"),
                WrittenGloss = _tuning.AsphaltGloss,
                GlossyReflections = m.HasProperty("_GlossyReflections") ? m.GetFloat("_GlossyReflections") : 0f,
            };
            m.DisableKeyword("_GLOSSYREFLECTIONS_OFF");
            if (m.HasProperty("_GlossyReflections")) m.SetFloat("_GlossyReflections", 1f);
            m.SetFloat("_GlossMapScale", _tuning.AsphaltGloss);
        }

        // Nome "wet*" ou mapa de poças Wet_Asphalt.
        static bool IsAsphalt(Material m)
        {
            if (m.name.StartsWith("wet", StringComparison.OrdinalIgnoreCase)) return true;
            var gloss = m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null;
            return gloss != null && gloss.name.Contains("Wet_Asphalt", StringComparison.OrdinalIgnoreCase);
        }

        static bool LooksMetal(Material m)
        {
            var texture = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            string name = (texture != null ? texture.name : "") + " " + m.name;
            foreach (var word in MetalWords)
                if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal void Restore()
        {
            // Regra do valor escrito: parâmetro que o jogo mexeu depois (chuva no asfalto, por exemplo) fica como o jogo deixou.
            foreach (var s in _map.Values)
            {
                var m = s.Material;
                if (m == null) continue;
                if (s.MetalMap && !m.IsKeywordEnabled("_METALLICGLOSSMAP")) m.EnableKeyword("_METALLICGLOSSMAP");
                if (s.SpecMap && !m.IsKeywordEnabled("_SPECGLOSSMAP")) m.EnableKeyword("_SPECGLOSSMAP");
                if (m.GetFloat("_Metallic") == s.WrittenMetallic) m.SetFloat("_Metallic", s.Metallic);
                if (m.GetFloat("_Glossiness") == s.WrittenGloss) m.SetFloat("_Glossiness", s.Gloss);
            }
            foreach (var s in _asphalt.Values)
            {
                var m = s.Material;
                if (m == null) continue;
                if (s.ReflectionsOff && !m.IsKeywordEnabled("_GLOSSYREFLECTIONS_OFF")) m.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
                if (m.HasProperty("_GlossyReflections") && m.GetFloat("_GlossyReflections") == 1f) m.SetFloat("_GlossyReflections", s.GlossyReflections);
                if (m.GetFloat("_GlossMapScale") == s.WrittenGloss) m.SetFloat("_GlossMapScale", s.GlossScale);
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
