using System;
using BetterGraphics.Core;
using PBSLoaderCommonInterface;

namespace BetterGraphics.Engine
{
    // Menu do mod na PBSLoaderCommonInterface, só com a API atual dela. O seletor de enum do menu mostra o identificador
    // ("MuitoBaixo"), e o nome no menu tem de ser "Muito Baixo": por isso a qualidade fica num painel, com uma chave
    // por preset funcionando como botão de opção. O Avançado vai numa seção recolhível do mesmo painel.
    internal static class MenuIntegration
    {
        static bool _advancedOpen;

        internal static Painel Panel { get; private set; }

        internal static void Register(BetterGraphicsMod mod)
        {
            try { Build(mod); }
            catch (Exception error) { ModLog.Warn("Integração com a PBSLoaderCommonInterface falhou: " + error.Message); }
        }

        static void Build(BetterGraphicsMod mod)
        {
            var settings = mod.Settings;
            PainelMods.Nome(Settings.MainCategory, "BetterGraphics");
            PainelMods.Ocultar(Settings.MainCategory, "Preset");
            PainelMods.Acao(Settings.MainCategory, "Gravar diagnóstico", () => Diagnostics.Write(mod, Diagnostics.DefaultPath),
                "UserData/BetterGraphics_diagnostico.txt");

            var panel = Paineis.Criar(Settings.MainCategory, "Qualidade", "Gráficos")
                .Chave("Ligado", () => settings.Enabled.Value, v => settings.Enabled.Value = v, "Desligado mostra o visual original")
                .Secao("Qualidade");
            foreach (QualityPreset preset in Enum.GetValues(typeof(QualityPreset)))
            {
                var option = preset;
                panel.Chave(QualityPresets.DisplayName(option), () => settings.Preset.Value == option,
                    v => { if (v) settings.Preset.Value = option; });
            }
            var profiles = mod.Profiles;
            panel.Secao("Perfil")
                .Valor("Em uso", () => profiles.ActiveLabel)
                .Lista(profiles.Names, name => name, profiles.Choose, profiles.IsActive, profiles.Detail,
                    altura: 0f, compacta: true)
                .Campo("Salvar como novo", () => "", profiles.SaveAs, "Grava a qualidade e o Avançado num perfil novo", profiles.ValidateNew)
                .Botoes(("Salvar no perfil", profiles.SaveActive), ("Abrir com o jogo", profiles.MakeActiveDefault))
                .BotaoPerigo("Perfil em uso", profiles.DeleteActive, "Excluir", "O Original não pode ser excluído")
                .Texto(() => profiles.Message);
            panel.SecaoRecolhivel("Avançado", () => _advancedOpen, v => _advancedOpen = v)
                .Se(() => _advancedOpen);
            foreach (var entry in settings.AdvancedEntries) panel.Preferencia(entry);
            foreach (var tuning in settings.TuningEntries) panel.Preferencia(tuning.Entry, tuning.Min, tuning.Max, tuning.Step);
            Panel = panel.FimSe();
        }
    }
}
