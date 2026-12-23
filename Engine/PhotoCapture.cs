using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using BetterGraphics.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace BetterGraphics.Engine
{
    // Desenha a câmera da foto numa textura do tamanho final. O ScreenCapture ampliado não serve: o pós-processamento segue
    // com o tamanho da janela, e o desfoque sai diferente da tela. A interface fica de fora por ser desenhada depois.
    internal sealed class PhotoCapture
    {
        const int QuitWaitMs = 10_000;

        readonly Action<string> _saved, _failed;
        Texture2D _pixels;
        Task _writing;
        string _path;
        float _started, _developed;

        internal PhotoCapture(Action<string> saved, Action<string> failed)
        {
            _saved = saved;
            _failed = failed;
        }

        // Tamanho da janela enquanto a foto é desenhada; zero fora disso.
        internal static Vector2Int Window { get; private set; }
        internal bool Busy => _writing != null;

        internal void Shoot(Camera camera, int scale)
        {
            if (Busy) return;
            try
            {
                string folder = Caminhos.Capturas;
                if (string.IsNullOrEmpty(folder)) throw new IOException("o jogo não informou a pasta de prints");
                Directory.CreateDirectory(folder);
                _path = PhotoFile.NextPath(folder, DateTime.Now, File.Exists);
                _started = Time.realtimeSinceStartup;
                _pixels = Develop(camera, Screen.width, Screen.height, scale);
                _developed = Time.realtimeSinceStartup - _started;
                _writing = StartWriting(_pixels, _path);
            }
            catch (Exception error) { Fail(error); }
        }

        internal void Update()
        {
            if (!Busy || !_writing.IsCompleted) return;
            var error = _writing.Exception?.GetBaseException();
            _writing = null;
            if (error != null) { Fail(error); return; }
            ReleasePixels();
            ModLog.Info(FormattableString.Invariant($"Modo foto: {_path} salva em {Time.realtimeSinceStartup - _started:0.0} s, {_developed:0.0} s para desenhar"));
            _saved(_path);
        }

        // O jogo está fechando: sem esperar, a gravação morre junto com ele.
        internal void FinishBeforeQuit()
        {
            if (!Busy) return;
            try
            {
                if (!_writing.Wait(QuitWaitMs)) ModLog.Warn("Modo foto: o jogo fechou antes de a foto ser salva: " + _path);
            }
            catch (AggregateException error) { ModLog.Warn("Modo foto: a foto não foi salva: " + error.GetBaseException().Message); }
        }

        static Texture2D Develop(Camera camera, int windowWidth, int windowHeight, int scale)
        {
            int width = windowWidth * scale, height = windowHeight * scale;
            // Com destino de 8 bits a Unity desliga o HDR da câmera, e tudo que é claro satura antes do pós-processamento.
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            RenderTexture developed = null;
            var previousActive = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            // O Enviro monta as nuvens ao longo de vários quadros e recomeça quando o tamanho delas muda. Dividindo mais, elas
            // ficam do tamanho da janela e a foto usa as que já estão prontas.
            var clouds = EnviroSun.Sky?.cloudsSettings;
            int cloudDivisor = clouds?.cloudsRenderResolution ?? 1;
            Texture2D pixels = null;
            try
            {
                if (!target.Create()) throw new InvalidOperationException("a placa de vídeo não tem memória para este tamanho");
                Window = new Vector2Int(windowWidth, windowHeight);
                camera.targetTexture = target;
                if (clouds != null) clouds.cloudsRenderResolution = cloudDivisor * scale;
                camera.Render();
                developed = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(target, developed);
                RenderTexture.active = developed;
                pixels = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                pixels.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
                return pixels;
            }
            catch
            {
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                throw;
            }
            finally
            {
                Window = Vector2Int.zero;
                if (clouds != null) clouds.cloudsRenderResolution = cloudDivisor;
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                if (developed != null) RenderTexture.ReleaseTemporary(developed);
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        // A textura precisa continuar viva até a gravação acabar: a outra thread lê a memória dela direto.
        static Task StartWriting(Texture2D pixels, string path)
        {
            IntPtr data = pixels.GetWritableImageData(0);
            int width = pixels.width, height = pixels.height;
            return Task.Run(() => PhotoFile.Save(path, file =>
                PngWriter.Write(file, width, height, (row, rgb) => CopyRow(data, width, height - 1 - row, rgb))));
        }

        static unsafe void CopyRow(IntPtr rgbaImage, int width, int row, byte[] rgb)
        {
            byte* from = (byte*)rgbaImage + (long)row * width * 4;
            for (int i = 0; i < rgb.Length; i += 3, from += 4)
            {
                rgb[i] = from[0];
                rgb[i + 1] = from[1];
                rgb[i + 2] = from[2];
            }
        }

        void Fail(Exception error)
        {
            ReleasePixels();
            ModLog.Warn("Modo foto: a foto não foi salva: " + error.Message);
            _failed(error.Message);
        }

        void ReleasePixels()
        {
            if (_pixels != null) UnityEngine.Object.Destroy(_pixels);
            _pixels = null;
        }
    }

    // Estes dois efeitos saem errados no tamanho da foto. O desfoque usa um número fixo de amostras num raio em pixels, e numa
    // imagem grande deixa cópias fantasmas. O reflexo em tela acumula entre quadros e perde tudo quando o tamanho muda.
    // Calculados no tamanho da janela, ficam iguais aos da tela e entram sobre a foto nítida.
    [HarmonyPatch]
    static class PhotoWindowSizedEffects
    {
        internal struct Size { internal int Width, Height, ScreenWidth, ScreenHeight; }

        static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
        {
            AccessTools.Method(typeof(DepthOfFieldRenderer), nameof(DepthOfFieldRenderer.Render)),
            AccessTools.Method(typeof(ScreenSpaceReflectionsRenderer), nameof(ScreenSpaceReflectionsRenderer.Render)),
        };

        static void Prefix(PostProcessRenderContext context, out Size __state)
        {
            __state = new Size { Width = context.width, Height = context.height, ScreenWidth = context.screenWidth, ScreenHeight = context.screenHeight };
            var window = PhotoCapture.Window;
            if (window.y <= 0 || context.height <= window.y) return;
            context.width = context.screenWidth = window.x;
            context.height = context.screenHeight = window.y;
        }

        static void Postfix(PostProcessRenderContext context, Size __state)
        {
            context.width = __state.Width;
            context.height = __state.Height;
            context.screenWidth = __state.ScreenWidth;
            context.screenHeight = __state.ScreenHeight;
        }
    }
}
