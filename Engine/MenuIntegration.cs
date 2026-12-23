using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BetterGraphics.Core;
using PBSLoaderCommonInterface;

namespace BetterGraphics.Engine
{
    // Menu do mod na PBSLoaderCommonInterface, só com a API atual dela. O seletor de enum do menu mostra o identificador
    // ("MuitoBaixo"), e o nome no menu tem de ser "Muito Baixo": por isso a qualidade fica num painel, com uma chave
    // por preset funcionando como botão de opção. O Avançado vai numa seção recolhível do mesmo painel.
    internal static class MenuIntegration
    {
        const string CameraIcon = "\uE722";

        static bool _advancedOpen;
        static readonly HashSet<string> _openSections = new();

        internal static Painel Panel { get; private set; }

        internal static void Register(BetterGraphicsMod mod)
        {
            try { Build(mod); }
            catch (Exception error) { ModLog.Warn("Integração com a PBSLoaderCommonInterface falhou: " + error.Message); }
            if (mod.Photo == null) return;
            try { AddPhotoButton(mod.Photo); }
            catch (Exception error) { ModLog.Warn("Sem o botão do modo foto na partida, atualize a PBSLoaderCommonInterface: " + error.Message); }
        }

        // Fora do Register: numa Interface sem TripButtons, só a entrada neste método falha.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void AddPhotoButton(PhotoMode photo) => TripButtons.Add(photo.Shortcut, CameraIcon, () => photo.ModActive);

        static void Build(BetterGraphicsMod mod)
        {
            var settings = mod.Settings;
            PainelMods.Nome(Settings.MainCategory, "BetterGraphics");
            PainelMods.Ocultar(Settings.MainCategory, "Preset");
            PainelMods.Acao(Settings.MainCategory, "Gravar diagnóstico", () => Diagnostics.Write(mod, Diagnostics.DefaultPath),
                "UserData/BetterGraphics_diagnostico.txt");

            // Mesmo rótulo da ação que o painel da foto registra sozinho, para trocá-la: abrir só o painel não começa a foto.
            if (mod.Photo != null)
                PainelMods.Acao(Settings.MainCategory, PhotoPanel.Title, mod.Photo.RequestFromMenu, "Abre quando você fechar este menu");

            var panel = Paineis.Criar(Settings.MainCategory, "Qualidade", "Gráficos")
                .Chave("Ligado", () => settings.Enabled.Value, v => settings.Enabled.Value = v, "Desligado mostra o visual original")
                .Secao("Qualidade");
            foreach (QualityPreset preset in Enum.GetValues(typeof(QualityPreset)))
            {
                var option = preset;
                panel.Chave(QualityPresets.DisplayName(option), () => settings.Preset.Value == option,
                    v => { if (v) settings.Preset.Value = option; });
            }
            AddPaint(panel, settings);
            var profiles = mod.Profiles;
            panel.Secao("Perfil")
                .Valor("Em uso", () => profiles.ActiveLabel)
                .Lista(profiles.Names, name => name, profiles.Choose, profiles.IsActive, profiles.Detail,
                    altura: 0f, compacta: true)
                .Campo("Salvar como novo", () => "", profiles.SaveAs, "Grava a qualidade e o Avançado num perfil novo", profiles.ValidateNew)
                .Botoes(("Salvar no perfil", profiles.SaveActive), ("Abrir com o jogo", profiles.MakeActiveDefault))
                .BotaoPerigo("Perfil em uso", profiles.DeleteActive, "Excluir", "O Original não pode ser excluído")
                .Botoes(("Exportar perfil em uso", profiles.ExportActive), ("Abrir pasta", profiles.OpenExportFolder))
                .Valor("Importar", () => "arquivos .cfg em UserData/BetterGraphics/Exportados")
                .Lista(profiles.Importable, name => name, profiles.Import, null, _ => "clique para importar",
                    altura: 0f, vazio: "Nenhum .cfg na pasta Exportados", compacta: true)
                .Texto(() => profiles.Message);
            panel.SecaoRecolhivel("Avançado", () => _advancedOpen, v => _advancedOpen = v);
            AddSection(panel, "Módulos", s => s.AdvancedEntries, settings, (p, e) => p.Preferencia(e));
            var titles = TuningSections.All.Select(section => section.Title).Where(title => title != TuningSections.Paint).Append(TuningSections.Other);
            foreach (var title in titles)
            {
                var entries = EntriesOf(settings, title);
                if (entries.Count == 0) continue;
                AddSection(panel, title, _ => entries, settings, (p, t) => p.Preferencia(t.Entry, t.Min, t.Max, t.Step));
            }
            Panel = panel.FimSe();
        }

        static void AddPaint(Painel panel, Settings settings)
        {
            var entries = EntriesOf(settings, TuningSections.Paint);
            panel.Secao(TuningSections.Paint);
            foreach (var tuning in entries) panel.Preferencia(tuning.Entry, tuning.Min, tuning.Max, tuning.Step);
            panel.Texto(() => "Espelhado aumenta o reflexo, só no seu ônibus, e o polimento deixa ele nítido. Não vale para os ônibus da Fase Extra, que trazem a pintura própria.")
                .Botoes(("Voltar à pintura padrão", () => entries.ForEach(tuning => tuning.Entry.ResetToDefault())));
        }

        static List<Settings.TuningEntry> EntriesOf(Settings settings, string section) =>
            settings.TuningEntries.Where(tuning => TuningSections.Of(tuning.Entry.Identifier) == section).ToList();

        // Blocos Se não se aninham: cada seção aparece com o Avançado aberto, e os ajustes dela com a seção aberta também.
        static void AddSection<T>(Painel panel, string title, Func<Settings, IEnumerable<T>> entries, Settings settings, Action<Painel, T> add)
        {
            panel.Se(() => _advancedOpen)
                .SecaoRecolhivel(title, () => _openSections.Contains(title), open => { if (open) _openSections.Add(title); else _openSections.Remove(title); })
                .Se(() => _advancedOpen && _openSections.Contains(title));
            foreach (var entry in entries(settings)) add(panel, entry);
        }
    }
}
