using System;
using System.Collections.Generic;
using System.Globalization;
using BetterGraphics.Core;
using MelonLoader;

namespace BetterGraphics.Engine
{
    // Categorias próprias do 3.0, sem ler as da 2.0 ([Realismo], [Lighting]...): o MelonPreferences guarda o primeiro
    // valor salvo, então reaproveitar a categoria prenderia os padrões antigos (decisão P5).
    internal sealed class Settings
    {
        internal const string MainCategory = "BetterGraphics3";
        internal const string AdvancedCategory = "BetterGraphics3_Avancado";

        static readonly Dictionary<string, string> ModuleNames = new()
        {
            [ModuleIds.Camera] = "Câmera (deferred e HDR)",
            [ModuleIds.Post] = "Exposição, cor e anti-aliasing",
            [ModuleIds.Atmosphere] = "Céu e atmosfera",
            [ModuleIds.Lighting] = "Luzes e postes",
            [ModuleIds.Materials] = "Materiais",
            [ModuleIds.Reflections] = "Reflexos",
            [ModuleIds.Interior] = "Luz dentro do ônibus",
            [ModuleIds.Rain] = "Chuva",
        };

        readonly Dictionary<string, MelonPreferences_Entry<ModuleOverride>> _overrides = new();
        MelonPreferences_Category _main, _advanced;

        internal MelonPreferences_Entry<bool> Enabled { get; private set; }
        internal MelonPreferences_Entry<QualityPreset> Preset { get; private set; }
        // Perfil carregado ao abrir o jogo; UnsetProfile = nunca escolhido (instalação anterior aos perfis).
        internal MelonPreferences_Entry<string> DefaultProfile { get; private set; }
        internal const string UnsetProfile = "?";
        // As preferências de efeitos do jogo que a 3.1 gravou já foram devolvidas (GameEffectsMigration), uma vez só.
        internal MelonPreferences_Entry<bool> GameEffectsMigrated { get; private set; }
        // O arquivo de preferências já tinha a categoria do 3.x antes desta sessão.
        internal bool RanBefore { get; private set; }

        readonly List<TuningEntry> _tuning = new();

        internal IEnumerable<MelonPreferences_Entry> AdvancedEntries => _overrides.Values;
        internal IReadOnlyList<TuningEntry> TuningEntries => _tuning;

        // Sobe a cada mudança de preset, de ligado ou de nível forçado; o mod refaz o plano quando muda.
        internal int Version { get; private set; }

        // Sobe a cada mudança de ajuste fino; o módulo dono relê os valores sem o host religar nada.
        internal int TuningVersion { get; private set; }

        internal readonly struct TuningEntry
        {
            internal readonly MelonPreferences_Entry<float> Entry;
            internal readonly float Min, Max, Step;

            internal TuningEntry(MelonPreferences_Entry<float> entry, float min, float max, float step)
            {
                Entry = entry; Min = min; Max = max; Step = step;
            }
        }

        // Ajuste fino de um módulo, na categoria Avançado (o Lab também chega nele pelo "set").
        internal MelonPreferences_Entry<float> Tune(string id, float value, string name, string description, float min, float max, float step)
        {
            var entry = _advanced.CreateEntry(id, value, name, description);
            entry.OnEntryValueChanged.Subscribe((_, _) => TuningVersion++);
            _tuning.Add(new TuningEntry(entry, min, max, step));
            return entry;
        }

        internal static Settings Create()
        {
            var settings = new Settings();
            settings.Build();
            return settings;
        }

        void Build()
        {
            RanBefore = PreferencesFileHasCategory(MainCategory);
            _main = MelonPreferences.CreateCategory(MainCategory, "BetterGraphics");
            Enabled = Watch(_main.CreateEntry("Ligado", true, "Ligado", "Desligado mostra o visual original do jogo"));
            Preset = Watch(_main.CreateEntry("Preset", QualityPreset.Alto, "Qualidade",
                "Ultra, Alto, Médio, Baixo ou Muito Baixo: quais efeitos ligam e quanto custam"));
            DefaultProfile = _main.CreateEntry("PerfilPadrao", UnsetProfile, "Perfil padrão", "Perfil aplicado ao abrir o jogo", is_hidden: true);
            GameEffectsMigrated = _main.CreateEntry("EfeitosDoJogoDevolvidos", false, "Efeitos do jogo devolvidos",
                "Feito uma vez: devolve a escolha de efeitos do jogo que a versão 3.1 trocava por 'Nenhum efeito'", is_hidden: true);

            // Oculta no menu Mods: aparece só dentro do painel de gráficos (MenuIntegration).
            _advanced = MelonPreferences.CreateCategory(AdvancedCategory, "BetterGraphics: Avançado", is_hidden: true);
            foreach (var id in ModuleIds.All)
                _overrides[id] = Watch(_advanced.CreateEntry(id, ModuleOverride.Preset, ModuleNames[id],
                    "Preset segue a qualidade escolhida; os outros forçam o nível deste efeito"));
        }

        static bool PreferencesFileHasCategory(string category)
        {
            try
            {
                string file = System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "MelonPreferences.cfg");
                return System.IO.File.Exists(file) && System.IO.File.ReadAllText(file).Contains("[" + category + "]");
            }
            catch (System.IO.IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        MelonPreferences_Entry<T> Watch<T>(MelonPreferences_Entry<T> entry)
        {
            entry.OnEntryValueChanged.Subscribe((_, _) => Version++);
            return entry;
        }

        internal IReadOnlyDictionary<string, ModuleTier> Plan()
        {
            var overrides = new Dictionary<string, ModuleOverride>();
            foreach (var pair in _overrides) overrides[pair.Key] = pair.Value.Value;
            return QualityPresets.Plan(Preset.Value, overrides);
        }

        // Comando "set" do Lab: qualquer entrada das duas categorias, pelo identificador.
        internal bool TrySet(string name, string value)
        {
            var entry = _main.GetEntry(name) ?? _advanced.GetEntry(name);
            if (entry == null || !TryParseValue(entry, value, out var parsed)) return false;
            entry.BoxedValue = parsed;
            return true;
        }

        // O que um perfil guarda: qualidade, nível forçado de cada módulo e os ajustes finos. "Ligado" fica de fora.
        IEnumerable<MelonPreferences_Entry> ProfileEntries()
        {
            yield return Preset;
            foreach (var entry in _overrides.Values) yield return entry;
            foreach (var tuning in _tuning) yield return tuning.Entry;
        }

        internal List<KeyValuePair<string, string>> Snapshot()
        {
            var values = new List<KeyValuePair<string, string>>();
            foreach (var entry in ProfileEntries()) values.Add(new(entry.Identifier, Format(entry.BoxedValue)));
            return values;
        }

        // Chave ausente ou valor inválido volta ao padrão do mod, não ao valor atual: o mesmo perfil dá sempre o mesmo visual.
        internal int Apply(IReadOnlyDictionary<string, string> values)
        {
            int rejected = 0;
            foreach (var entry in ProfileEntries())
            {
                if (values.TryGetValue(entry.Identifier, out var text) && TryParseValue(entry, text, out var parsed))
                {
                    entry.BoxedValue = parsed;
                    continue;
                }
                if (values.ContainsKey(entry.Identifier)) rejected++;
                entry.ResetToDefault();
            }
            return rejected;
        }

        internal bool MatchesDefaults()
        {
            foreach (var entry in ProfileEntries())
            {
                var defaultValue = entry.GetType().GetProperty("DefaultValue")?.GetValue(entry);
                if (Format(entry.BoxedValue) != Format(defaultValue)) return false;
            }
            return true;
        }

        internal void SaveMain() => _main.SaveToFile(false);

        static string Format(object value) => value switch
        {
            float number => number.ToString("R", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value?.ToString() ?? "",
        };

        bool TryParseValue(MelonPreferences_Entry entry, string text, out object parsed)
        {
            try { parsed = Parse(entry.GetReflectedType(), text); }
            catch (FormatException) { parsed = null; }
            catch (OverflowException) { parsed = null; }
            return parsed != null && WithinRange(entry, parsed);
        }

        // O Lab respeita a faixa do controle: um valor fora dela ia para o cfg e o painel abria fora da escala.
        bool WithinRange(MelonPreferences_Entry entry, object value)
        {
            if (value is not float number) return true;
            if (float.IsNaN(number) || float.IsInfinity(number)) return false;
            foreach (var tuning in _tuning)
                if (ReferenceEquals(tuning.Entry, entry)) return number >= tuning.Min && number <= tuning.Max;
            return true;
        }

        static object Parse(Type type, string value)
        {
            var inv = CultureInfo.InvariantCulture;
            if (type == typeof(QualityPreset)) return QualityPresets.TryParse(value, out var preset) ? preset : null;
            if (type.IsEnum) return ParseEnum(type, value);
            if (type == typeof(bool)) return value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
            if (type == typeof(float)) return float.Parse(value, NumberStyles.Float, inv);
            if (type == typeof(int)) return int.Parse(value, NumberStyles.Integer, inv);
            return type == typeof(string) ? value : null;
        }

        // Pelo nome, sem diferenciar acento e caixa ("Medio" acha "Médio"); número não vale, para não cair fora do enum.
        static object ParseEnum(Type type, string value)
        {
            string wanted = QualityPresets.Fold(value);
            foreach (var name in Enum.GetNames(type))
                if (QualityPresets.Fold(name) == wanted) return Enum.Parse(type, name);
            return null;
        }

        internal string Describe()
        {
            var text = new System.Text.StringBuilder($"ligado {Enabled.Value} | preset {QualityPresets.DisplayName(Preset.Value)} | avançado:");
            foreach (var pair in _overrides) text.Append($" {pair.Key}={pair.Value.Value}");
            return text.ToString();
        }
    }
}
