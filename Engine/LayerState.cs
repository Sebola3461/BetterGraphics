using UnityEngine.Rendering.PostProcessing;

namespace BetterGraphics.Engine
{
    // O que o mod muda no PostProcessLayer da câmera, como estava antes, para devolver ao desligar.
    internal readonly struct LayerState
    {
        internal readonly bool Enabled, BreakBeforeColorGrading, FxaaFast;
        internal readonly PostProcessLayer.Antialiasing Antialiasing;
        internal readonly SubpixelMorphologicalAntialiasing.Quality SmaaQuality;
        internal readonly int VolumeMask;

        LayerState(PostProcessLayer layer)
        {
            Enabled = layer.enabled;
            BreakBeforeColorGrading = layer.breakBeforeColorGrading;
            Antialiasing = layer.antialiasingMode;
            SmaaQuality = layer.subpixelMorphologicalAntialiasing.quality;
            FxaaFast = layer.fastApproximateAntialiasing.fastMode;
            VolumeMask = layer.volumeLayer.value;
        }

        internal static LayerState Read(PostProcessLayer layer) => new(layer);

        internal void Restore(PostProcessLayer layer)
        {
            layer.antialiasingMode = Antialiasing;
            layer.subpixelMorphologicalAntialiasing.quality = SmaaQuality;
            layer.fastApproximateAntialiasing.fastMode = FxaaFast;
            layer.breakBeforeColorGrading = BreakBeforeColorGrading;
            layer.volumeLayer = VolumeMask;
            layer.enabled = Enabled;
        }
    }
}
