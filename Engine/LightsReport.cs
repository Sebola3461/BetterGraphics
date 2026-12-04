using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Lab: as luzes da cena (postes, faróis, interna) e as chaves de luz real do jogo, para calibrar a noite (E4) e
    // contar luzes por pixel (risco de custo no deferred).
    internal static class LightsReport
    {
        internal static string Describe(Camera camera)
        {
            var inv = CultureInfo.InvariantCulture;
            var text = new StringBuilder();
            var lights = UnityEngine.Object.FindObjectsOfType<Light>();
            var byType = new Dictionary<string, int[]>();
            var near = new List<(float Distance, Light Light)>();
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            foreach (var light in lights)
            {
                if (!light.enabled || !light.gameObject.activeInHierarchy) continue;
                string key = light.type.ToString();
                if (!byType.TryGetValue(key, out var c)) byType[key] = c = new int[3];
                c[0]++;
                if (light.shadows != LightShadows.None) c[1]++;
                if (light.renderMode == LightRenderMode.ForceVertex) c[2]++;
                if (light.type != LightType.Directional) near.Add(((light.transform.position - eye).magnitude, light));
            }
            text.Append("luzes ativas:");
            foreach (var (type, c) in byType) text.Append(string.Format(inv, " {0} {1} (sombra {2}, vértice {3});", type, c[0], c[1], c[2]));
            text.Append(string.Format(inv, " pixelLightCount {0}; luzDaRua {1}", QualitySettings.pixelLightCount,
                UnityEngine.Object.FindObjectsOfType<Il2Cpp.luzDaRua>().Length));
            text.Append(string.Format(inv, " | jogo: noite {0} distReal {1} distFake {2} distSombras {3} otimizarDistantes {4} realPostes {5} realFarois {6} realFaroisAI {7} realInternas {8} deferred {9} sombrasNoite {10} modoNoite {11}",
                Il2Cpp.MepMobileControls.EhNoite, Il2Cpp.MepMobileControls.distLuzRealPraAtivar, Il2Cpp.MepMobileControls.distLuzFakePraAtivar,
                Il2Cpp.MepMobileControls.distLuzRealPraAtivarSobras, Il2Cpp.MepMobileControls.otimizarLuzesDistantes,
                Il2Cpp.MepMobileControls.luzRealPostesCenarios, Il2Cpp.MepMobileControls.luzRealFarois, Il2Cpp.MepMobileControls.luzRealFaroisAI,
                Il2Cpp.MepMobileControls.luzRealInternas, Il2Cpp.MepMobileControls.usarLuzRealDeferred, Il2Cpp.MepMobileControls.usarSombrasDeNoite,
                Il2Cpp.MepMobileControls.modoNoiteSimples));
            near.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            if (camera != null) text.Append(" | " + PerPixel(camera, near));
            int shown = 0;
            foreach (var (distance, l) in near)
            {
                float max = Mathf.Max(l.color.r, Mathf.Max(l.color.g, l.color.b)), min = Mathf.Min(l.color.r, Mathf.Min(l.color.g, l.color.b));
                if (l.type != LightType.Point || max <= 0f || (max - min) / max < 0.8f || shown++ >= 3) continue;
                var names = new StringBuilder();
                foreach (var c in l.GetComponents<Component>()) names.Append(c.GetIl2CppType().Name).Append(',');
                var parent = l.transform.parent;
                text.Append(string.Format(inv, " | colorida {0:0}m '{1}' componentes {2} pai '{3}' irmãos {4}", distance, l.name, names,
                    parent != null ? parent.name : "-", parent != null ? parent.childCount : 0));
            }
            foreach (var (distance, l) in near)
                if (l.type == LightType.Spot)
                    text.Append(string.Format(inv, " | spot {0:0}m '{1}' (raiz {2}) int {3:0.00} alcance {4:0.0} ângulo {5:0} sombra {6}",
                        distance, l.name, l.transform.root.name, l.intensity, l.range, l.spotAngle, l.shadows));
            for (int i = 0; i < Math.Min(8, near.Count); i++)
            {
                var l = near[i].Light;
                text.Append(string.Format(inv, " | {0:0}m {1} '{2}' (raiz {3}) cor ({4:0.00},{5:0.00},{6:0.00}) int {7:0.00} alcance {8:0.0} ângulo {9:0} sombra {10} força {11:0.00} modo {12} cookie {13}",
                    near[i].Distance, l.type, l.name, l.transform.root.name, l.color.r, l.color.g, l.color.b, l.intensity, l.range, l.spotAngle,
                    l.shadows, l.shadowStrength, l.renderMode, l.cookie != null ? l.cookie.name : "-"));
            }
            return text.ToString();
        }

        // Luzes por pixel no processador: raios numa grade de 48x27 da tela; em cada ponto atingido, quantas luzes
        // pontuais e spots alcançam (o custo do deferred cresce com isso). Céu não conta.
        static string PerPixel(Camera camera, List<(float Distance, Light Light)> lights)
        {
            const int Columns = 48, Rows = 27;
            int hits = 0, total = 0, max = 0, over4 = 0;
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                {
                    var ray = camera.ViewportPointToRay(new Vector3((x + 0.5f) / Columns, (y + 0.5f) / Rows, 0f));
                    if (!Physics.Raycast(ray, out var hit, 1000f)) continue;
                    hits++;
                    int count = 0;
                    foreach (var (_, l) in lights)
                    {
                        var to = hit.point - l.transform.position;
                        if (to.sqrMagnitude > l.range * l.range) continue;
                        if (l.type == LightType.Spot && Vector3.Angle(l.transform.forward, to) > l.spotAngle * 0.5f) continue;
                        count++;
                    }
                    total += count;
                    if (count > max) max = count;
                    if (count > 4) over4++;
                }
            return hits == 0 ? "luzes por pixel: sem pontos" : string.Format(CultureInfo.InvariantCulture,
                "luzes por pixel: média {0:0.00}, máx {1}, pontos com mais de 4 {2:0.0}% ({3} pontos)", (float)total / hits, max, 100f * over4 / hits, hits);
        }
    }
}
