using System;
using System.Collections.Generic;

namespace BetterGraphics.Core
{
    // GraficosPlus e outra cópia do BetterGraphics mexem nos mesmos efeitos (pós do jogo, câmera, materiais) e
    // usavam o mesmo atalho: com um deles presente o 3.0 não liga (decisão P3 do DESENHO-3.0). A cópia duplicada é
    // contada pelos arquivos da pasta Mods: o MelonLoader carrega só um melon com o mesmo nome e autor, então a lista
    // de mods carregados não mostra a 2.0 esquecida ao lado do 3.0.
    public static class ModConflictGuard
    {
        public const string GraficosPlus = "GraficosPlus";

        public static string FindBlocker(IEnumerable<string> loadedMods, IEnumerable<string> modFiles, string selfName)
        {
            foreach (var name in loadedMods)
                if (name == GraficosPlus) return "o GraficosPlus está instalado (os dois mexem nos mesmos efeitos)";

            int copies = 0;
            foreach (var file in modFiles)
                if (file.StartsWith(selfName, StringComparison.OrdinalIgnoreCase) && file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    copies++;
            return copies > 1 ? "há mais de uma cópia do BetterGraphics na pasta Mods" : null;
        }
    }
}
