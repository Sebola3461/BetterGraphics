using System.Collections.Generic;
using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Muda só o ônibus do jogador: o material do verniz é um para todos os veículos, então os valores da foto vão no bloco de
    // propriedades de cada peça, e tirar o bloco devolve a pintura.
    internal sealed class PhotoPaintwork
    {
        static readonly int CoatStrength = Shader.PropertyToID("_BG_CoatStrength"), CoatSmoothness = Shader.PropertyToID("_BG_CoatSmoothness");
        static readonly int CoatMirror = Shader.PropertyToID("_BG_CoatMirror");

        readonly List<Renderer> _painted = new();

        internal void Apply(PhotoPaint paint, List<Renderer> coated)
        {
            Remove();
            if (!paint.Changed) return;
            var block = new MaterialPropertyBlock();
            block.SetFloat(CoatStrength, paint.Coat);
            block.SetFloat(CoatSmoothness, paint.Polish);
            block.SetFloat(CoatMirror, paint.Mirror);
            foreach (var renderer in coated) renderer.SetPropertyBlock(block, VehicleSurfaces.CoatSlot);
            _painted.AddRange(coated);
        }

        internal void Remove()
        {
            foreach (var renderer in _painted)
                if (renderer != null && renderer.sharedMaterials.Length > VehicleSurfaces.CoatSlot) renderer.SetPropertyBlock(null, VehicleSurfaces.CoatSlot);
            _painted.Clear();
        }
    }
}
