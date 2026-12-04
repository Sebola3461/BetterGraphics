using System;
using System.IO;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Suporte aos ônibus da Fase Extra (PBSLoaderCommonExtra): identifica o pacote (_gerado/pacote.json) e os shaders
    // próprios (Extra/Standard, Extra/Paint, Extra/Glass, Extra/VolumetricLight) sem depender da DLL do Extra em
    // tempo de compilação.
    internal static class ExtraBus
    {
        const float TunnelReflectionIntensity = 0.15f;

        static readonly int ExtraReflectionId = Shader.PropertyToID("_ExtraReflection");
        static readonly int ExtraReflectionIntensityId = Shader.PropertyToID("_ExtraReflectionIntensity");

        static int _checkedGeneration = -1;
        static bool _isExtra;
        static float _writtenIntensity = float.NaN;

        internal static bool IsActive
        {
            get
            {
                if (!Veiculo.Existe) return false;
                if (_checkedGeneration != Veiculo.Geracao)
                {
                    _checkedGeneration = Veiculo.Geracao;
                    _isExtra = Detect();
                }
                return _isExtra;
            }
        }

        internal static bool HasReflectionCube => Shader.GetGlobalTexture(ExtraReflectionId) != null;

        internal static bool IsExtraShader(string shaderName) =>
            !string.IsNullOrEmpty(shaderName) && shaderName.StartsWith("Extra/", StringComparison.Ordinal);

        internal static bool IsPigletShader(string shaderName) =>
            !string.IsNullOrEmpty(shaderName) && shaderName.StartsWith("Piglet/", StringComparison.Ordinal);

        internal static void ApplyReflectionBalance(bool interiorMode)
        {
            if (!IsActive || !HasReflectionCube) return;
            float target = interiorMode ? TunnelReflectionIntensity : 1f;
            if (!float.IsNaN(_writtenIntensity) && Mathf.Approximately(_writtenIntensity, target)) return;
            _writtenIntensity = target;
            Shader.SetGlobalFloat(ExtraReflectionIntensityId, target);
        }

        internal static void RestoreReflectionBalance()
        {
            if (float.IsNaN(_writtenIntensity)) return;
            _writtenIntensity = float.NaN;
            if (HasReflectionCube) Shader.SetGlobalFloat(ExtraReflectionIntensityId, 1f);
        }

        static bool Detect()
        {
            try
            {
                string folder = Veiculo.Pasta;
                if (!string.IsNullOrEmpty(folder))
                {
                    string trimmed = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(Path.GetFileName(trimmed), "_gerado", StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(trimmed, "pacote.json")))
                        return true;
                }
                var root = Veiculo.Raiz;
                if (root == null) return false;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null) continue;
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null || material.shader == null) continue;
                        string name = material.shader.name ?? "";
                        if (IsExtraShader(name) || IsPigletShader(name)) return true;
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
