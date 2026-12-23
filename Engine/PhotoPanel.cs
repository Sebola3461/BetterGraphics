using System;
using BetterGraphics.Core;
using PBSLoaderCommonInterface;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // O painel é a própria sessão: aberto enquanto a foto dura, e fechá-lo no X sai da foto.
    internal sealed class PhotoPanel
    {
        internal const string Title = "Modo foto";
        const string Meters = "0.0' m'", Degrees = "0'°'";
        const string Percent = "0%", Signed = "+0;-0;0", Stops = "+0.0;-0.0;0.0";
        const float FreeLowest = -3f, FreeHighest = 40f;

        const int CameraTab = 0, ColorTab = 1, EffectsTab = 2, PaintTab = 3, SkyTab = 4, ShotTab = 5;

        readonly PhotoCameraRig _rig;
        readonly PhotoLook _look;
        readonly PhotoPaint _paint;
        readonly PhotoFocus _focus;
        readonly PhotoSky _sky;
        readonly Func<bool> _frozen, _developsImage;
        readonly Painel _panel;
        int _scale = 1;

        internal PhotoPanel(PhotoCameraRig rig, PhotoLook look, PhotoPaint paint, PhotoFocus focus, PhotoSky sky, Func<bool> frozen, Func<bool> developsImage, Func<bool> hasPaint, Action reframe, Action shoot)
        {
            _rig = rig; _look = look; _paint = paint; _focus = focus; _sky = sky; _frozen = frozen; _developsImage = developsImage;
            _panel = Paineis.Criar(Settings.MainCategory, "Foto", Title);
            _panel.Direita = true;
            _panel.Alerta(() => "Arraste na imagem para girar e com o botão direito para deslocar. A roda aproxima.", () => NivelAlerta.Info,
                    () => frozen() ? "Jogo congelado" : "Em sala, o jogo continua")
                .Abas(() => Tab, index => Tab = index, () => "Câmera", () => "Cor", () => "Efeitos", () => "Lataria", () => "Céu", () => "Foto");
            AddCamera(reframe);
            _panel.Se(() => (Tab == ColorTab || Tab == EffectsTab) && !_developsImage())
                .Texto(() => "O pós-processamento do BetterGraphics está desligado: cor e efeitos não aparecem na foto.");
            AddColor();
            AddEffects();
            AddPaint(hasPaint);
            AddSky();
            AddShot();
            _panel.FimSe()
                .BotaoAcao("Tirar foto", shoot, destaque: true)
                .BotaoAcao("Sair do modo foto", Close);
        }

        internal int Tab { get; set; }

        void AddCamera(Action reframe)
        {
            Func<bool> camera = () => Tab == CameraTab;
            Func<bool> orbiting = () => Tab == CameraTab && _rig.Mode == PhotoCameraMode.Orbit, flying = () => Tab == CameraTab && _rig.Mode == PhotoCameraMode.Free;
            _panel.Se(camera)
                .Abas(() => (int)_rig.Mode, index => _rig.SwitchTo((PhotoCameraMode)index), () => "Em volta do ônibus", () => "Câmera livre")
                .Faixa("Girar", () => Mathf.DeltaAngle(BusHeading, _rig.Yaw), v => _rig.Yaw = BusHeading + v, -180f, 180f, 1f, Degrees)
                .Se(orbiting)
                .Faixa("Ver de cima", () => _rig.Pitch, v => _rig.Pitch = v, PhotoCameraRig.MinOrbitPitch, PhotoCameraRig.MaxOrbitPitch, 1f, Degrees)
                .Faixa("Distância", () => _rig.Distance, v => _rig.Distance = v, PhotoCameraRig.MinOrbitDistance, PhotoCameraRig.MaxOrbitDistance, 0f, Meters)
                .Secao("Ponto olhado");
            AddPosition(PhotoCameraRig.MaxTargetShift, -PhotoCameraRig.MaxTargetShift, PhotoCameraRig.MaxTargetShift);
            _panel.Se(flying)
                .Faixa("Olhar para baixo", () => _rig.Pitch, v => _rig.Pitch = v, -PhotoCameraRig.MaxFreePitch, PhotoCameraRig.MaxFreePitch, 1f, Degrees)
                .Secao("Posição");
            AddPosition(PhotoCameraRig.MaxFreeDistance, FreeLowest, FreeHighest);
            _panel.Se(() => Tab == CameraTab)
                .Secao("Lente")
                .Faixa("Campo de visão", () => _rig.FieldOfView, v => _rig.FieldOfView = v, PhotoCameraRig.MinFieldOfView, PhotoCameraRig.MaxFieldOfView, 1f, Degrees)
                .Faixa("Inclinação", () => _rig.Roll, v => _rig.Roll = v, -PhotoCameraRig.MaxRoll, PhotoCameraRig.MaxRoll, 1f, Degrees)
                .Botoes(("Nivelar", () => _rig.Roll = 0f), ("Enquadrar de novo", reframe));
        }

        void AddColor() => _panel.Se(() => Tab == ColorTab)
            .Secao("Filtro")
            .Lista(() => PhotoFilter.All, filter => filter.Name, filter => _look.Filter = filter, filter => filter == _look.Filter, altura: 0f, compacta: true)
            .Faixa("Força do filtro", () => _look.FilterStrength, v => _look.FilterStrength = v, 0f, 1f, 0.01f, Percent)
            .Secao("Luz e cor")
            .Faixa("Exposição", () => _look.Exposure, v => _look.Exposure = v, -PhotoLook.MaxExposure, PhotoLook.MaxExposure, 0.1f, Stops)
            .Faixa("Contraste", () => _look.Contrast, v => _look.Contrast = v, -PhotoLook.MaxColor, PhotoLook.MaxColor, 1f, Signed)
            .Faixa("Saturação", () => _look.Saturation, v => _look.Saturation = v, -PhotoLook.MaxColor, PhotoLook.MaxColor, 1f, Signed)
            .Faixa("Frio ou quente", () => _look.Temperature, v => _look.Temperature = v, -PhotoLook.MaxColor, PhotoLook.MaxColor, 1f, Signed)
            .Faixa("Verde ou rosa", () => _look.Tint, v => _look.Tint = v, -PhotoLook.MaxColor, PhotoLook.MaxColor, 1f, Signed)
            .Botoes(("Voltar às cores do jogo", _look.ResetColor));

        void AddEffects() => _panel.Se(() => Tab == EffectsTab)
            .Secao("Desfoque")
            .Faixa("Desfoque do fundo", () => _look.Blur, v => _look.Blur = v, 0f, 1f, 0.01f, Percent)
            .Valor("Foco", () => _focus.OnBus ? "no ônibus" : "no ponto clicado")
            .Texto(() => "Com o desfoque ligado, clique na imagem para escolher o que fica nítido.")
            .Botoes(("Focar no ônibus", _focus.FollowBus))
            .Secao("Acabamento")
            .Faixa("Brilho das luzes", () => _look.Bloom, v => _look.Bloom = v, 0f, 1f, 0.01f, Percent)
            .Faixa("Bordas escuras", () => _look.Vignette, v => _look.Vignette = v, 0f, 1f, 0.01f, Percent)
            .Faixa("Granulado", () => _look.Grain, v => _look.Grain = v, 0f, 1f, 0.01f, Percent)
            .Botoes(("Tirar todos os efeitos", _look.ResetEffects));

        void AddPaint(Func<bool> hasPaint) => _panel.Se(() => Tab == PaintTab && !hasPaint())
            .Texto(() => "O BetterGraphics não mexe na pintura deste ônibus. Isso acontece com o ônibus da Fase Extra, que traz a pintura própria, e com os materiais no nível baixo.")
            .Se(() => Tab == PaintTab && hasPaint())
            .Secao("Pintura do ônibus")
            .Faixa("Verniz", () => _paint.Coat, v => _paint.Coat = v, 0f, 1f, 0.01f, Percent)
            .Faixa("Polimento", () => _paint.Polish, v => _paint.Polish = v, 0f, 1f, 0.01f, Percent)
            .Faixa("Espelhado", () => _paint.Mirror, v => _paint.Mirror = v, 0f, 1f, 0.01f, Percent)
            .Texto(() => "Espelhado aumenta o reflexo, e o polimento deixa ele nítido. O verniz é o brilho normal da pintura.")
            .Botoes(("Voltar à pintura do ônibus", _paint.Reset));

        void AddSky() => _panel.Se(() => Tab == SkyTab && !_frozen())
            .Texto(() => "Em sala, a hora e o clima são os mesmos para todos e não mudam na foto.")
            .Se(() => Tab == SkyTab && _frozen() && !PhotoSky.Available)
            .Texto(() => "Esta partida usa o céu simples do jogo, que não tem hora nem clima para mudar.")
            .Se(() => Tab == SkyTab && _frozen() && PhotoSky.Available)
            .Secao("Hora")
            .Valor("Relógio", () => TimeSpan.FromHours(_sky.Hour).ToString(@"hh\:mm"))
            .Faixa("Hora do dia", () => _sky.Hour, v => _sky.Hour = v, 0f, 23.75f, 0.25f, "0' h'")
            .Secao("Clima")
            .Lista(() => _sky.Weathers, PhotoSky.DisplayName, _sky.SetWeather, preset => preset == _sky.Weather, altura: 0f, compacta: true)
            .Botoes(("Voltar à hora e ao clima do jogo", _sky.Restore));

        void AddShot() => _panel.Se(() => Tab == ShotTab)
            .Secao("Tamanho")
            .Abas(() => Scale - 1, index => Scale = index + 1, () => "1x", () => "2x", () => "3x", () => "4x")
            .Valor("Imagem", () => $"{Screen.width * Scale} x {Screen.height * Scale}")
            .Se(() => Tab == ShotTab && PhotoSize.ExceedsGraphicsMemory(Screen.width * Scale, Screen.height * Scale, SystemInfo.graphicsMemorySize))
            .Alerta(() => "A foto sai mais devagar e pode deixar o jogo instável, ou até fechá-lo.", () => NivelAlerta.Aviso, () => "Passa da memória da placa de vídeo")
            .Se(() => Tab == ShotTab && LargestScale < PhotoSize.MaxScale)
            .Texto(() => _frozen()
                ? $"Nesta resolução, a sua placa de vídeo só faz imagens de até {LargestScale}x."
                : $"Em sala vai até {LargestScale}x: uma foto maior pararia o seu jogo por alguns segundos.")
            .Se(() => Tab == ShotTab)
            .Secao("Enquadramento")
            .Chave("Grade de terços", () => ShowsGrid, v => ShowsGrid = v)
            .Botoes(("Esconder este painel", () => Hidden = true))
            .Texto(() => "Para ele voltar, clique na imagem ou aperte Esc.");

        static int LargestScale => PhotoSize.LargestScale(Screen.width, Screen.height, SystemInfo.maxTextureSize, Sessao.EmSala);

        // A janela pode mudar de tamanho com a foto aberta: o limite vale na leitura, não na escolha.
        internal int Scale { get => Math.Min(_scale, LargestScale); set => _scale = value; }
        internal bool ShowsGrid { get; set; }
        internal bool Hidden { get; set; }

        internal bool IsOpen => _panel.Aberto;
        internal void Open() => _panel.Abrir();
        internal void Close() => _panel.Fechar();

        internal static float BusHeading => Veiculo.Raiz.eulerAngles.y;

        void AddPosition(float reach, float lowest, float highest) => _panel
            .Faixa("Lados", () => Position.X, v => Slide(PhotoAxis.Side, v), -reach, reach, 0f, Meters)
            .Faixa("Altura", () => Position.Y, v => Slide(PhotoAxis.Up, v), lowest, highest, 0f, Meters)
            .Faixa("Frente e trás", () => Position.Z, v => Slide(PhotoAxis.Along, v), -reach, reach, 0f, Meters);

        System.Numerics.Vector3 Position => _rig.PositionAlong(BusHeading);
        void Slide(PhotoAxis axis, float value) => _rig.Slide(axis, value, BusHeading);
    }
}
