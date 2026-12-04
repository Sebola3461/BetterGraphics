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
