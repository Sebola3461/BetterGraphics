using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Diagnóstico dos materiais: tudo o que a E3 troca (lista de materiais por renderer, bloco de propriedades, lisura,
    // metal, palavras-chave e a sonda do céu) num resumo determinístico, para o "desligar volta ao original" valer
    // também para os materiais. O tráfego e os pedestres entram e saem da cena, então o resumo no diagnóstico não fecha
    // sozinho: a lista completa vai para um arquivo ao lado, com o ponteiro de cada objeto, e o Lab compara só o que
    // existe nos dois momentos.
    internal static class MaterialsFingerprint
    {
        static readonly string[] Floats = { "_Metallic", "_Glossiness", "_GlossMapScale", "_GlossyReflections" };

        internal static void Append(StringBuilder text, string dumpPath)
        {
            var renderers = UnityEngine.Object.FindObjectsOfType<Renderer>();
            var rendererLines = new List<string>(renderers.Length);
            var materials = new Dictionary<IntPtr, string>();
            int blocks = 0;
            foreach (var renderer in renderers)
            {
                var shared = renderer.sharedMaterials;
                var line = new StringBuilder("R ").Append(renderer.Pointer.ToInt64().ToString("x", CultureInfo.InvariantCulture))
                    .Append('|').Append(renderer.name).Append('|').Append(renderer.HasPropertyBlock() ? "bloco" : "-").Append('|');
                foreach (var material in shared)
                {
                    if (material == null) { line.Append("-;"); continue; }
                    line.Append(material.Pointer.ToInt64().ToString("x", CultureInfo.InvariantCulture)).Append(';');
                    if (!materials.ContainsKey(material.Pointer))
                        materials[material.Pointer] = "M " + material.Pointer.ToInt64().ToString("x", CultureInfo.InvariantCulture) + "|" + Describe(material);
                }
                if (renderer.HasPropertyBlock()) blocks++;
                rendererLines.Add(line.ToString());
            }
            var materialLines = new List<string>(materials.Values);
            rendererLines.Sort(StringComparer.Ordinal);
            materialLines.Sort(StringComparer.Ordinal);
            int probes = UnityEngine.Object.FindObjectsOfType<ReflectionProbe>().Length;
            text.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "materiais: renderers {0} hash {1:x16} | materiais {2} hash {3:x16} | blocos de propriedades {4} | sondas ativas {5}",
                rendererLines.Count, Hash(rendererLines), materialLines.Count, Hash(materialLines), blocks, probes));
            if (dumpPath == null) return;
            var dump = new StringBuilder();
            foreach (var line in materialLines) dump.AppendLine(line);
            foreach (var line in rendererLines) dump.AppendLine(line);
            // Luzes (E4): o que a luz da noite troca, pelo ponteiro, como os materiais.
            var lightLines = new List<string>();
            foreach (var light in UnityEngine.Object.FindObjectsOfType<Light>())
                lightLines.Add(string.Format(CultureInfo.InvariantCulture, "L {0:x}|{1}|{2}|{3:0.000}|{4:0.000}|{5}|{6:0.000}",
                    light.Pointer.ToInt64(), light.name, light.color.ToString("F3"), light.intensity, light.range, light.shadows, light.shadowStrength));
            lightLines.Sort(StringComparer.Ordinal);
            foreach (var line in lightLines) dump.AppendLine(line);
            System.IO.File.WriteAllText(dumpPath, dump.ToString());
        }

        static string Describe(Material material)
        {
            var line = new StringBuilder(material.name).Append('|').Append(material.shader != null ? material.shader.name : "-");
            foreach (var name in Floats)
                if (material.HasProperty(name)) line.Append('|').Append(material.GetFloat(name).ToString("0.000", CultureInfo.InvariantCulture));
            if (material.HasProperty("_Color")) line.Append('|').Append(material.GetColor("_Color").ToString("F3"));
            var keywords = new List<string>(material.shaderKeywords);
            keywords.Sort(StringComparer.Ordinal);
            line.Append('|').Append(string.Join(",", keywords));
            return line.ToString();
        }

        // FNV-1a de 64 bits: estável entre execuções, ao contrário do GetHashCode de string.
        static ulong Hash(List<string> lines)
        {
            ulong hash = 14695981039346656037UL;
            foreach (var line in lines)
            {
                foreach (char c in line) { hash ^= c; hash *= 1099511628211UL; }
                hash ^= '\n'; hash *= 1099511628211UL;
            }
            return hash;
        }
    }
}
