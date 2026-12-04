using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Pacote.cs da 2.0, mesmo comportamento: shaders do projeto Unity em Shaders/, embutidos na DLL
    // (Recursos/bettergraphics.shaders) e abertos pelas funções nativas da AssetBundle, que o IL2CPP removeu do C#.
    // O objeto devolvido pela Unity é tratado só como ponteiro.
    internal static class ShaderPackage
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr LoadFromMemory(IntPtr bytes, uint crc);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr LoadAsset(IntPtr bundle, IntPtr name, IntPtr type);

        const string ResourceName = "BetterGraphics.shaders";

        static IntPtr _bundle;
        static bool _tried;
        static LoadAsset _loadAsset;

        internal static bool Opened => _bundle != IntPtr.Zero;
        internal static bool Embedded => typeof(ShaderPackage).Assembly.GetManifestResourceInfo(ResourceName) != null;

        internal static bool Open()
        {
            if (_bundle != IntPtr.Zero) return true;
            if (_tried) return false;
            _tried = true;
            try
            {
                using var stream = typeof(ShaderPackage).Assembly.GetManifestResourceStream(ResourceName);
                if (stream == null) { ModLog.Warn("Pacote de shaders não embutido na DLL"); return false; }
                var bytes = new byte[stream.Length];
                for (int read = 0, n; read < bytes.Length && (n = stream.Read(bytes, read, bytes.Length - read)) > 0;) read += n;
                var load = Native.Resolve<LoadFromMemory>("UnityEngine.AssetBundle::LoadFromMemory_Internal");
                if (load == null) return false;
                Il2CppStructArray<byte> native = bytes;
                _bundle = load(native.Pointer, 0);
                if (_bundle == IntPtr.Zero) { ModLog.Warn("Pacote de shaders: a Unity recusou o arquivo"); return false; }
                // Só o ponteiro fica guardado; a trava impede o coletor do IL2CPP de liberar o objeto do pacote.
                IL2CPP.il2cpp_gchandle_new(_bundle, false);
                ModLog.Info($"Pacote de shaders aberto ({bytes.Length / 1024} KB)");
                return true;
            }
            catch (Exception error) { ModLog.Warn("Pacote de shaders: " + error.Message); return false; }
        }

        // name: arquivo do shader no projeto, sem pasta e extensão (Interior -> assets/shaders/interior.shader).
        internal static Shader Load(string name)
        {
            if (!Open()) return null;
            _loadAsset ??= Native.Resolve<LoadAsset>("UnityEngine.AssetBundle::LoadAsset_Internal");
            if (_loadAsset == null) return null;
            var path = IL2CPP.ManagedStringToIl2Cpp($"assets/shaders/{name.ToLowerInvariant()}.shader");
            IntPtr pointer = _loadAsset(_bundle, path, Il2CppType.Of<Shader>().Pointer);
            if (pointer == IntPtr.Zero) { ModLog.Warn($"Shader {name} não está no pacote"); return null; }
            var shader = new Shader(pointer);
            if (!shader.isSupported) { ModLog.Warn($"Shader {name} não roda nesta placa/API"); return null; }
            return shader;
        }
    }
}
