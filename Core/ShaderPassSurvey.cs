using System.Collections.Generic;
using System.Text;

namespace BetterGraphics.Core
{
    public enum PassPath { Deferred, ForwardOpaque, Transparent }

    public readonly struct MaterialSample
    {
        public readonly string Group, Renderer, Material, Shader;
        public readonly bool HasDeferredPass;
        public readonly int RenderQueue;

        public MaterialSample(string group, string renderer, string material, string shader, bool hasDeferredPass, int renderQueue)
        {
            Group = group; Renderer = renderer; Material = material; Shader = shader;
            HasDeferredPass = hasDeferredPass; RenderQueue = renderQueue;
        }
    }

    // Com a câmera em deferred, material opaco sem passe DEFERRED é desenhado depois, em forward: não entra no G-buffer,
    // então não recebe o que os módulos fazem no G-buffer (molhado, luz interna, shading próprio). Transparente é
    // forward por natureza e fica num grupo à parte.
    public static class ShaderPassSurvey
    {
        const int LastOpaqueQueue = 2500;
        const int ExamplesPerShader = 3;

        public static PassPath Classify(in MaterialSample sample)
        {
            if (sample.RenderQueue > LastOpaqueQueue) return PassPath.Transparent;
            return sample.HasDeferredPass ? PassPath.Deferred : PassPath.ForwardOpaque;
        }

        public static string Report(string title, IEnumerable<MaterialSample> samples)
        {
            var counts = new Dictionary<PassPath, int> { [PassPath.Deferred] = 0, [PassPath.ForwardOpaque] = 0, [PassPath.Transparent] = 0 };
            var byShader = new SortedDictionary<string, List<MaterialSample>>();
            foreach (var sample in samples)
            {
                var path = Classify(sample);
                counts[path]++;
                if (path == PassPath.Deferred) continue;
                string key = (path == PassPath.ForwardOpaque ? "forward opaco | " : "transparente | ") + sample.Shader;
                if (!byShader.TryGetValue(key, out var list)) byShader[key] = list = new List<MaterialSample>();
                list.Add(sample);
            }

            var text = new StringBuilder();
            text.AppendLine($"{title}: deferred {counts[PassPath.Deferred]}, forward opaco {counts[PassPath.ForwardOpaque]}, transparente {counts[PassPath.Transparent]}");
            foreach (var pair in byShader) AppendShader(text, pair.Key, pair.Value);
            return text.ToString().TrimEnd();
        }

        static void AppendShader(StringBuilder text, string key, List<MaterialSample> list)
        {
            text.Append($"  {key} x{list.Count}:");
            for (int i = 0; i < list.Count && i < ExamplesPerShader; i++)
                text.Append($" {list[i].Group}/{list[i].Renderer}[{list[i].Material} q{list[i].RenderQueue}]");
            text.AppendLine();
        }
    }
}
