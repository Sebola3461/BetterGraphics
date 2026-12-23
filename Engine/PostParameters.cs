using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace BetterGraphics.Engine
{
    // ParameterOverride<T>.value fica numa classe genérica, e o acessor do Il2CppInterop lê e escreve no endereço
    // errado (medido na 2.0: nenhum ajuste chegava ao efeito). O deslocamento real do campo vem do próprio IL2CPP,
    // pela classe concreta do parâmetro, e a escrita é direta na memória.
    internal static unsafe class PostParameters
    {
        static readonly Dictionary<IntPtr, int> Offsets = new();

        internal static void Enable(PostProcessEffectSettings effect, bool on)
        {
            effect.active = on;
            effect.enabled.overrideState = true;
            Write<byte>(effect.enabled, (byte)(on ? 1 : 0));
        }

        internal static void Set(FloatParameter p, float v) { p.overrideState = true; Write(p, v); }
        internal static void Set(IntParameter p, int v) { p.overrideState = true; Write(p, v); }
        internal static void Set(BoolParameter p, bool v) { p.overrideState = true; Write<byte>(p, (byte)(v ? 1 : 0)); }
        internal static void Set(Vector2Parameter p, Vector2 v) { p.overrideState = true; Write(p, v); }
        internal static void Set(ColorParameter p, Color v) { p.overrideState = true; Write(p, v); }
        internal static void Set(EyeAdaptationParameter p, EyeAdaptation v) { p.overrideState = true; Write(p, (int)v); }
        internal static void Set(GradingModeParameter p, GradingMode v) { p.overrideState = true; Write(p, (int)v); }
        internal static void Set(AmbientOcclusionModeParameter p, AmbientOcclusionMode v) { p.overrideState = true; Write(p, (int)v); }
        internal static void Set(AmbientOcclusionQualityParameter p, AmbientOcclusionQuality v) { p.overrideState = true; Write(p, (int)v); }
        internal static void Set(ScreenSpaceReflectionPresetParameter p, ScreenSpaceReflectionPreset v) { p.overrideState = true; Write(p, (int)v); }
        internal static void Set(ScreenSpaceReflectionResolutionParameter p, ScreenSpaceReflectionResolution v) { p.overrideState = true; Write(p, (int)v); }

        internal static void Set(KernelSizeParameter p, KernelSize v) { p.overrideState = true; Write(p, (int)v); }

        // Referência a objeto: o campo guarda o ponteiro IL2CPP. O jogo roda o GC incremental, que só enxerga a escrita
        // pela barreira; quem chama mantém a textura viva (gchandle) mesmo assim.
        internal static void Set(TextureParameter p, Texture v)
        {
            p.overrideState = true;
            IntPtr field = p.Pointer + OffsetOf(p.Pointer);
            IL2CPP.il2cpp_gc_wbarrier_set_field(p.Pointer, field, v != null ? v.Pointer : IntPtr.Zero);
        }

        internal static float ReadFloat(FloatParameter p) => Read<float>(p);

        static void Write<T>(Il2CppObjectBase parameter, T value) where T : struct =>
            Unsafe.Write((byte*)parameter.Pointer + OffsetOf(parameter.Pointer), value);

        static T Read<T>(Il2CppObjectBase parameter) where T : struct =>
            Unsafe.Read<T>((byte*)parameter.Pointer + OffsetOf(parameter.Pointer));

        static int OffsetOf(IntPtr instance)
        {
            IntPtr klass = IL2CPP.il2cpp_object_get_class(instance);
            if (Offsets.TryGetValue(klass, out int offset)) return offset;
            IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(klass, "value");
            if (field == IntPtr.Zero) throw new InvalidOperationException("campo value não encontrado no parâmetro do PPv2");
            return Offsets[klass] = (int)IL2CPP.il2cpp_field_get_offset(field);
        }
    }
}
