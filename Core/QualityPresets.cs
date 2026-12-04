using System;
using System.Collections.Generic;
using System.Text;

namespace BetterGraphics.Core
{
    // A ordem é a do seletor no menu (cada clique avança um).
    public enum QualityPreset { Ultra, Alto, Medio, Baixo, MuitoBaixo }

    // "Preset" segue o preset; os outros forçam o nível do módulo (seção Avançado). O menu mostra o identificador do
    // valor, por isso "Médio" leva acento aqui.
    public enum ModuleOverride { Preset, Desligado, Baixo, Médio, Alto, Ultra }

    public static class ModuleIds
    {
        public const string Camera = "camera";
        public const string Post = "post";
        public const string Atmosphere = "atmosphere";
        public const string Lighting = "lighting";
        public const string Materials = "materials";
        public const string Reflections = "reflections";
        public const string Interior = "interior";
        public const string Rain = "rain";

        public static readonly string[] All = { Camera, Post, Atmosphere, Lighting, Materials, Reflections, Interior, Rain };
    }

    // Preset -> nível de cada módulo. "camera" e "post" existem desde a E1; os outros níveis são o esqueleto que cada
    // etapa confirma pela medida (orçamento de fps do DESENHO-3.0, seção 7). Módulo sem registro é ignorado pelo host.
    // post: Ultra = TAA e bloom completo; High = SMAA e bloom; Medium = SMAA e bloom rápido; Low = FXAA, sem bloom.
    // atmosphere: Low = céu físico e sol pela atmosfera; Medium e acima = mais névoa aérea e ambiente do céu. A névoa
    // aérea fica desligada com TAA na câmera (post Ultra) até aceitar o jitter (DESENHO, seção 11).
    // materials: Low = regras do mapa (semimetal, asfalto seco); Medium e acima = mais verniz e vidro dos veículos.
    // lighting: Low = postes em LED (cor, força, alcance), faróis e semáforos; Medium = mais sombra dos faróis do jogador;
    // High = mais sombra nos 4 postes mais próximos; Ultra = 8.
    public static class QualityPresets
    {
        const ModuleTier O = ModuleTier.Off, L = ModuleTier.Low, M = ModuleTier.Medium, H = ModuleTier.High, U = ModuleTier.Ultra;

        //                                                        camera post   atmos lighting materials reflections interior rain
        static readonly Dictionary<QualityPreset, ModuleTier[]> Table = new()
        {
            [QualityPreset.Ultra] = new[] { U, U, U, U, U, U, H, U },
            [QualityPreset.Alto] = new[] { H, H, H, H, H, M, M, H },
            [QualityPreset.Medio] = new[] { H, M, M, M, M, L, L, M },
            [QualityPreset.Baixo] = new[] { H, L, L, L, L, O, O, L },
            [QualityPreset.MuitoBaixo] = new[] { L, L, L, O, L, O, O, O },
        };

        public static string DisplayName(QualityPreset preset) => preset switch
        {
            QualityPreset.Medio => "Médio",
            QualityPreset.MuitoBaixo => "Muito Baixo",
            _ => preset.ToString(),
        };

        public static bool TryParse(string text, out QualityPreset preset)
        {
            string wanted = Fold(text);
            foreach (QualityPreset candidate in Enum.GetValues(typeof(QualityPreset)))
            {
                if (Fold(candidate.ToString()) != wanted && Fold(DisplayName(candidate)) != wanted) continue;
                preset = candidate;
                return true;
            }
            preset = QualityPreset.Alto;
            return false;
        }

        public static IReadOnlyDictionary<string, ModuleTier> Plan(QualityPreset preset, IReadOnlyDictionary<string, ModuleOverride> overrides)
        {
            var tiers = Table[preset];
            var plan = new Dictionary<string, ModuleTier>();
            for (int i = 0; i < ModuleIds.All.Length; i++)
            {
                string id = ModuleIds.All[i];
                var forced = overrides != null && overrides.TryGetValue(id, out var o) ? o : ModuleOverride.Preset;
                plan[id] = forced == ModuleOverride.Preset ? tiers[i] : ToTier(forced);
            }
            return plan;
        }

        static ModuleTier ToTier(ModuleOverride forced) => forced switch
        {
            ModuleOverride.Baixo => ModuleTier.Low,
            ModuleOverride.Médio => ModuleTier.Medium,
            ModuleOverride.Alto => ModuleTier.High,
            ModuleOverride.Ultra => ModuleTier.Ultra,
            _ => ModuleTier.Off,
        };

        // Maiúsculas também: sem dados de globalização, ToLowerInvariant só converte ASCII.
        const string Accented = "áàâãäéèêëíìîïóòôõöúùûüçÁÀÂÃÄÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇ";
        const string Plain = "aaaaaeeeeiiiiooooouuuucaaaaaeeeeiiiiooooouuuuc";

        // Sem acento, sem espaço e em minúsculas: "Muito Baixo", "muitobaixo" e "MuitoBaixo" são o mesmo preset.
        // Mapa à mão: no jogo o .NET roda sem dados de globalização, e string.Normalize não separa o acento.
        public static string Fold(string text)
        {
            var folded = new StringBuilder();
            foreach (char c in text ?? "")
            {
                if (char.IsWhiteSpace(c)) continue;
                char lower = char.ToLowerInvariant(c);
                int accent = Accented.IndexOf(lower);
                folded.Append(accent >= 0 ? Plain[accent] : lower);
            }
            return folded.ToString();
        }
    }
}
