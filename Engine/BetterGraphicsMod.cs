using System.Collections.Generic;
using BetterGraphics.Core;
using BetterGraphics.Engine;
using MelonLoader;
using PBSLoaderCommonUtils.Interface;

[assembly: MelonInfo(typeof(BetterGraphicsMod), "BetterGraphics", "3.4.0", "nzrn")]
[assembly: MelonGame(null, "Proton Bus Simulator")]
[assembly: MelonAdditionalDependencies("PBSLoaderCommonUtils", "PBSLoaderCommonInterface")]

namespace BetterGraphics.Engine
{
    // BetterGraphics 3.0 (docs/DESENHO-3.0.md). Por quadro: o SDK já atualizou (prioridade -1000); o mod lê o estado
    // do jogo, avisa os módulos do que mudou e deixa cada um trabalhar, tudo medido pelo FrameBudget.
    public sealed class BetterGraphicsMod : MelonMod
    {
        const string NoticeId = "bloqueio";

        readonly GameStateWatcher _watcher = new();
        readonly Lab _lab = new();
        int _appliedSettingsVersion = -1;
        bool _blockerShown;
        // Delegates criados uma vez: passar o método direto ao Budget.Run alocaria um por quadro.
        System.Action _step, _labUpdate, _labLateUpdate, _photoUpdate, _photoPlace;

        internal Settings Settings { get; private set; }
        internal FrameBudget Budget { get; private set; }
        internal ModuleHost Host { get; private set; }
        internal string Blocker { get; private set; }
        internal PostModule Post { get; private set; }
        internal MaterialsModule Materials { get; private set; }
        internal ReflectionsModule Reflections { get; private set; }
        internal ProfileManager Profiles { get; private set; }
        // Nulo quando a PBSLoaderCommonUtils instalada não tem o que o modo foto precisa.
        internal PhotoMode Photo { get; private set; }

        public override void OnInitializeMelon()
        {
            Settings = Settings.Create();
            bool lab = Lab.Requested;
            if (lab) WrapperCounter.Install(HarmonyInstance);
            Budget = new FrameBudget(ModLog.Instance, lab ? WrapperCounter.Read : null);
            Host = new ModuleHost(new EffectRegistry(), Budget, ModLog.Instance);
            Host.Register(new CameraModule());
            Post = new PostModule(Settings);
            Host.Register(Post);
            Host.Register(new AtmosphereModule(Settings, Budget));
            Materials = new MaterialsModule(Settings);
            Host.Register(Materials);
            Host.Register(new LightingModule(Settings));
            Reflections = new ReflectionsModule(Settings);
            Host.Register(Reflections);
            Host.Register(new InteriorModule(Settings));
            Host.Register(new RainModule(Settings));
            // Depois dos módulos: os ajustes finos de cada um só existem depois que ele é criado.
            Profiles = new ProfileManager(Settings);
            Profiles.ApplyStartup();
            NativeConflictPatches.Install(HarmonyInstance);
            Atalhos.Registrar(Settings.MainCategory, "Alternar", "Ligar ou desligar o BetterGraphics", "Ctrl+Alt+F8",
                () => Settings.Enabled.Value = !Settings.Enabled.Value, "Compara com o visual original do jogo");
            Atalhos.Registrar(Settings.MainCategory, "Diagnostico", "Diagnóstico do BetterGraphics", "Ctrl+Alt+Shift+F8",
                () => Diagnostics.Write(this, Diagnostics.DefaultPath), "Grava UserData/BetterGraphics_diagnostico.txt");
            _lab.Start(this);
            _step = Step;
            _labUpdate = _lab.Update;
            _labLateUpdate = _lab.LateUpdate;
        }

        public override void OnLateInitializeMelon()
        {
            var loaded = new List<string>();
            foreach (var melon in RegisteredMelons) loaded.Add(melon.Info.Name);
            var files = new List<string>();
            foreach (var path in System.IO.Directory.GetFiles(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "*.dll"))
                files.Add(System.IO.Path.GetFileName(path));
            Blocker = ModConflictGuard.FindBlocker(loaded, files, Info.Name);
            if (Blocker != null) LoggerInstance.Warning("BetterGraphics não vai ligar: " + Blocker);
            Photo = PhotoMode.Create(this);
            if (Photo != null)
            {
                _photoUpdate = Photo.Update;
                _photoPlace = Photo.Place;
            }
            MenuIntegration.Register(this);
        }

        public override void OnUpdate()
        {
            Budget.Run("lab", _labUpdate);
            if (Blocker != null || Sdk.ModoSeguro)
            {
                Host.SetEnabled(false);
                RunPhoto("foto", _photoUpdate);
                ShowBlocker();
                return;
            }
            Budget.Run("estado", _step);
            RunPhoto("foto", _photoUpdate);
        }

        public override void OnLateUpdate()
        {
            Budget.Run("lab.camera", _labLateUpdate);
            RunPhoto("foto.camera", _photoPlace);
        }

        // Um erro no meio da foto não pode deixar o jogador com o tempo parado e sem teclado.
        void RunPhoto(string section, System.Action action)
        {
            if (action != null && !Budget.Run(section, action)) Photo.End(PhotoEnd.Failure);
        }

        // Desligar no fechamento devolve a câmera original mesmo que a cena continue viva por mais um quadro.
        public override void OnApplicationQuit()
        {
            Photo?.End(PhotoEnd.LeftTrip);
            Photo?.FinishBeforeQuit();
            Host?.SetEnabled(false);
        }

        void Step()
        {
            if (_appliedSettingsVersion != Settings.Version)
            {
                Host.SetPlan(Settings.Plan());
                _appliedSettingsVersion = Settings.Version;
            }
            Host.SetEnabled(Settings.Enabled.Value);
            Host.Dispatch(_watcher.Update(GameStateSource.Read()));
            Reflections.MirroredBus = Materials.HasMirroredBus;
            Host.Tick();
        }

        // O aviso na tela só aparece dirigindo (a interface do aviso não existe no menu inicial).
        void ShowBlocker()
        {
            if (_blockerShown || Sdk.Fase != Fase.Dirigindo) return;
            _blockerShown = true;
            string reason = Blocker ?? "o SDK está em modo seguro (versão do jogo não testada)";
            Avisos.Notificar(Settings.MainCategory, NoticeId, Gravidade.Falha, "BetterGraphics desligado", reason, 15f);
        }
    }
}
