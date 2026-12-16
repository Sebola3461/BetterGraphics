using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Lê da cena os materiais que o ShaderPassSurvey classifica. O getter de Material.renderQueue foi removido do C#
    // pelo IL2CPP; a fila sai da função interna do motor.
    internal static class ShaderPassProbe
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetRenderQueue(IntPtr material);

        const string DeferredPassName = "DEFERRED";

        static GetRenderQueue _renderQueue;
        static bool _resolved;

        internal static string Vehicle()
        {
            var root = Veiculo.Raiz;
            if (root == null) return "passes: sem ônibus";
            var samples = new List<MaterialSample>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                AddRenderer(samples, ParentName(renderer, root), renderer);
            return ShaderPassSurvey.Report($"passes do ônibus {Veiculo.Nome}", samples);
        }

        // Lab "vidros": cada vidro do ônibus atual com o que chega do jogo (cor, textura) e o que o mod aplicou.
        internal static string Glass()
        {
            var root = Veiculo.Raiz;
            if (root == null) return "vidros: sem ônibus";
            var text = new System.Text.StringBuilder($"vidros do ônibus {Veiculo.Nome}:");
            var block = new MaterialPropertyBlock();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null) continue;
                string shader = material.shader.name ?? "";
                if (shader.IndexOf("glass", StringComparison.OrdinalIgnoreCase) < 0 && shader.IndexOf("transparent", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var local = root.InverseTransformPoint(renderer.bounds.center);
                renderer.GetPropertyBlock(block);
                string color = material.HasProperty("_Color") ? material.GetColor("_Color").ToString("F2") : "-";
                var texture = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
                string tex = texture == null ? "-" : $"'{texture.name}' {texture.width}x{texture.height}";
                text.Append(FormattableString.Invariant(
                    $"\n  {renderer.name} | {(renderer.enabled && renderer.gameObject.activeInHierarchy ? "visível" : "oculto")} | {shader} [{material.name}] q{material.renderQueue} | cor {color} | tex {tex} | centro ({local.x:0.00}, {local.y:0.00}, {local.z:0.00}) tam {renderer.bounds.size.magnitude:0.00} | T {block.GetFloat("_BG_GlassT"):0.00}"));
                text.Append(" | props: ").Append(Properties(material));
            }
            return text.ToString();
        }

        static string Properties(Material material)
        {
            var shader = material.shader;
            var parts = new List<string>();
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                string name = shader.GetPropertyName(i);
                switch (shader.GetPropertyType(i))
                {
                    case UnityEngine.Rendering.ShaderPropertyType.Color:
                    case UnityEngine.Rendering.ShaderPropertyType.Vector:
                        parts.Add(name + "=" + material.GetVector(name).ToString("F2"));
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Texture:
                        var texture = material.GetTexture(name);
                        parts.Add(name + "=" + (texture == null ? "-" : $"'{texture.name}'"));
                        break;
                    default:
                        parts.Add(FormattableString.Invariant($"{name}={material.GetFloat(name):0.###}"));
                        break;
                }
            }
            parts.Add("keywords=" + string.Join(",", material.shaderKeywords));
            return string.Join(" ", parts);
        }

        internal static string Scene()
        {
            var samples = new List<MaterialSample>();
            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
                AddRenderer(samples, renderer.transform.root.name, renderer);
            return ShaderPassSurvey.Report("passes da cena", samples);
        }

        static void AddRenderer(List<MaterialSample> samples, string group, Renderer renderer)
        {
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null || material.shader == null) continue;
                samples.Add(new MaterialSample(group, renderer.name, material.name, material.shader.name,
                    material.FindPass(DeferredPassName) >= 0, RenderQueueOf(material)));
            }
        }

        static int RenderQueueOf(Material material)
        {
            if (!_resolved)
            {
                _resolved = true;
                _renderQueue = Native.Resolve<GetRenderQueue>("UnityEngine.Material::get_renderQueue");
            }
            return _renderQueue != null ? _renderQueue(material.Pointer) : -1;
        }

        static string ParentName(Renderer renderer, Transform root)
        {
            var parent = renderer.transform.parent;
            return parent == null || parent == root ? root.name : parent.name;
        }
    }
}
