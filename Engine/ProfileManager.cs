using System;
using System.Collections.Generic;
using System.IO;
using BetterGraphics.Core;
using MelonLoader.Utils;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Perfis do jogador: um arquivo por perfil em UserData/BetterGraphics/Perfis. O "Original" são os valores do código
    // e não tem arquivo, então não há como apagá-lo nem sobrescrevê-lo.
    internal sealed class ProfileManager
    {
        const string MigratedName = "Meu ajuste";
        const float ListRefreshS = 5f;
        // Trocar de perfil com ajuste não salvo pede um segundo clique dentro deste prazo.
        const float DiscardConfirmS = 5f;

        readonly Settings _settings;
        readonly string _folder, _exportFolder;
        readonly List<string> _importable = new();
        float _nextImportRefresh;
        readonly List<string> _names = new();
        float _nextListRefresh;
        string _cleanSnapshot;
        (int, int) _checkedStamp = (-1, -1);
        bool _modified;
        string _pendingDiscard;
        float _pendingUntil;

        // Perfil cujos valores estão em uso; null = ajuste que não veio de nenhum perfil (perfil padrão sumiu da pasta).
        internal string Active { get; private set; }
        internal string Message { get; private set; } = "";

        internal ProfileManager(Settings settings)
        {
            _settings = settings;
            _folder = Path.Combine(MelonEnvironment.UserDataDirectory, "BetterGraphics", "Perfis");
            _exportFolder = Path.Combine(MelonEnvironment.UserDataDirectory, "BetterGraphics", "Exportados");
        }

        internal string Default => _settings.DefaultProfile.Value;

        internal bool Modified
        {
            get
            {
                if (Active == null) return true;
                var stamp = (_settings.Version, _settings.TuningVersion);
                if (stamp != _checkedStamp)
                {
                    _checkedStamp = stamp;
                    _modified = SnapshotText() != _cleanSnapshot;
                }
                return _modified;
            }
        }

        internal string ActiveLabel => Active == null ? "Ajuste sem perfil" : Active + (Modified ? " • modificado" : "");

        // Ao abrir o jogo, depois que todos os módulos criaram os ajustes. Quem já tinha ajustes antes dos perfis não os
        // perde: eles viram o perfil "Meu ajuste" e passam a ser o padrão.
        internal void ApplyStartup()
        {
            string wanted = Default;
            if (wanted == Settings.UnsetProfile)
            {
                // Sem gravar a cópia, nada é aplicado e a migração tenta de novo na próxima abertura.
                wanted = _settings.MatchesDefaults() ? ProfileFormat.BuiltInName : MigrateCurrent();
                if (wanted == null) return;
                SetDefault(wanted);
            }
            if (!Load(wanted))
                ModLog.Warn($"Perfil padrão \"{wanted}\" não carregou ({Message}); ficam os valores do último uso");
        }

        string MigrateCurrent()
        {
            string name = MigratedName;
            for (int i = 2; File.Exists(PathOf(name)); i++) name = $"{MigratedName} {i}";
            return Write(name) ? name : null;
        }

        internal IReadOnlyList<string> Names()
        {
            if (Time.unscaledTime >= _nextListRefresh) RefreshList();
            // Cópia: o painel resolve o clique pelo índice na lista que desenhou.
            return _names.ToArray();
        }

        internal string Detail(string name)
        {
            var tags = new List<string>();
            if (Same(name, Default)) tags.Add("padrão");
            if (Same(name, Active)) tags.Add(Modified ? "em uso, modificado" : "em uso");
            if (ProfileFormat.IsBuiltIn(name)) tags.Add("do mod, só leitura");
            return string.Join(" · ", tags);
        }

        internal void Choose(string name)
        {
            if (Same(name, Active) && !Modified) return;
            if (Modified && !(Same(_pendingDiscard, name) && Time.unscaledTime < _pendingUntil))
            {
                _pendingDiscard = name;
                _pendingUntil = Time.unscaledTime + DiscardConfirmS;
                Message = $"Ajuste atual não salvo: clique de novo em \"{name}\" para descartar e carregar";
                return;
            }
            _pendingDiscard = null;
            Load(name);
        }

        internal bool IsActive(string name) => Same(name, Active);

        internal bool Load(string name)
        {
            if (ProfileFormat.IsBuiltIn(name))
            {
                _settings.Apply(new Dictionary<string, string>());
                MarkClean(ProfileFormat.BuiltInName);
                Message = "Perfil Original carregado";
                return true;
            }
            if (ProfileFormat.ValidateName(name) != null) { Message = "Nome de perfil inválido"; return false; }
            var values = Read(PathOf(name));
            if (values == null) return false;
            int rejected = _settings.Apply(values);
            MarkClean(StoredName(name));
            Message = rejected == 0 ? $"Perfil \"{Active}\" carregado"
                : $"Perfil \"{Active}\" carregado; {rejected} valor(es) inválido(s) voltaram ao padrão";
            if (rejected > 0) ModLog.Warn(Message);
            return true;
        }

        internal string ValidateNew(string name)
        {
            string error = ProfileFormat.ValidateName(name);
            if (error != null) return error;
            return File.Exists(PathOf(name)) ? "Já existe: carregue-o e use \"Salvar no perfil\"" : null;
        }

        internal void SaveAs(string name)
        {
            if (ValidateNew(name) != null) return;
            if (Write(name.Trim())) MarkClean(name.Trim(), $"Perfil \"{name.Trim()}\" criado");
        }

        internal void SaveActive()
        {
            if (Active == null || ProfileFormat.IsBuiltIn(Active)) { Message = "O Original não pode ser alterado: use \"Salvar como\""; return; }
            if (Write(Active)) MarkClean(Active, $"Perfil \"{Active}\" salvo");
        }

        internal void MakeActiveDefault()
        {
            if (Active == null) { Message = "Salve o ajuste num perfil antes de torná-lo padrão"; return; }
            SetDefault(Active);
            Message = $"\"{Active}\" abre com o jogo";
        }

        internal void DeleteActive()
        {
            if (Active == null || ProfileFormat.IsBuiltIn(Active)) { Message = "O Original não pode ser excluído"; return; }
            string name = Active;
            try { File.Delete(PathOf(name)); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Message = "Não deu para excluir: " + error.Message;
                return;
            }
            if (Same(name, Default)) SetDefault(ProfileFormat.BuiltInName);
            Active = null;
            RefreshList();
            Message = $"Perfil \"{name}\" excluído; os valores continuam em uso até carregar outro";
        }

        internal string ExportFolder => _exportFolder;

        // Grava os valores em uso (mesmo modificados) em Exportados, com o nome do perfil, para mandar a outra pessoa.
        internal void ExportActive()
        {
            string name = Active ?? "Meu ajuste";
            string path = Path.Combine(_exportFolder, name + ProfileFormat.Extension);
            try
            {
                Directory.CreateDirectory(_exportFolder);
                File.WriteAllText(path, ProfileFormat.Write(name, _settings.Snapshot()));
                Message = $"\"{name}\" exportado para UserData/BetterGraphics/Exportados";
                _nextImportRefresh = 0f;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Message = "Não deu para exportar: " + error.Message;
                ModLog.Warn(Message);
            }
        }

        internal void OpenExportFolder()
        {
            try
            {
                Directory.CreateDirectory(_exportFolder);
                var start = new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                start.ArgumentList.Add(_exportFolder);
                System.Diagnostics.Process.Start(start)?.Dispose();
            }
            catch (Exception error)
            {
                Message = "Não deu para abrir a pasta: " + error.Message;
            }
        }

        // Arquivos .cfg em Exportados: é onde o jogador põe o perfil que recebeu.
        internal IReadOnlyList<string> Importable()
        {
            if (Time.unscaledTime < _nextImportRefresh) return _importable.ToArray();
            _nextImportRefresh = Time.unscaledTime + ListRefreshS;
            _importable.Clear();
            try
            {
                if (Directory.Exists(_exportFolder))
                    foreach (var path in Directory.GetFiles(_exportFolder, "*" + ProfileFormat.Extension))
                        _importable.Add(Path.GetFileNameWithoutExtension(path));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            _importable.Sort(StringComparer.CurrentCultureIgnoreCase);
            return _importable.ToArray();
        }

        // Copia o arquivo para os perfis com um nome livre e carrega. Os valores passam pelas mesmas regras de qualquer
        // perfil: chave desconhecida é ignorada e valor inválido volta ao padrão.
        internal void Import(string fileName)
        {
            if (fileName == null || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Message = "Arquivo inválido"; return; }
            var values = Read(Path.Combine(_exportFolder, fileName + ProfileFormat.Extension));
            if (values == null) return;
            if (Modified && Active != null)
            {
                Message = "Salve ou descarte o ajuste atual antes de importar";
                return;
            }
            string name = ProfileFormat.UniqueName(fileName, n => File.Exists(PathOf(n)));
            if (name == null) { Message = "Já existem perfis demais com esse nome"; return; }
            try
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(PathOf(name), ProfileFormat.Write(name, values));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Message = "Não deu para importar: " + error.Message;
                return;
            }
            RefreshList();
            if (Load(name)) Message = $"Perfil \"{name}\" importado e carregado";
        }

        void SetDefault(string name)
        {
            _settings.DefaultProfile.Value = name;
            _settings.SaveMain();
        }

        void MarkClean(string name, string message = null)
        {
            Active = name;
            _cleanSnapshot = SnapshotText();
            _checkedStamp = (-1, -1);
            if (message != null) Message = message;
            RefreshList();
        }

        string SnapshotText() => ProfileFormat.Write("", _settings.Snapshot());

        bool Write(string name)
        {
            string path = PathOf(name);
            string temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(temp, ProfileFormat.Write(name, _settings.Snapshot()));
                File.Move(temp, path, overwrite: true);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                try { File.Delete(temp); } catch (Exception cleanup) when (cleanup is IOException || cleanup is UnauthorizedAccessException) { }
                Message = "Não deu para gravar o perfil: " + error.Message;
                ModLog.Warn(Message);
                return false;
            }
        }

        Dictionary<string, string> Read(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) { Message = "Arquivo do perfil não existe mais"; return null; }
                if (info.Length > ProfileFormat.MaxFileBytes) { Message = "Arquivo grande demais para ser um perfil"; return null; }
                return ProfileFormat.Parse(File.ReadAllText(path));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Message = "Não deu para ler o perfil: " + error.Message;
                return null;
            }
        }

        void RefreshList()
        {
            _nextListRefresh = Time.unscaledTime + ListRefreshS;
            _names.Clear();
            _names.Add(ProfileFormat.BuiltInName);
            if (!Directory.Exists(_folder)) return;
            var found = new List<string>();
            try
            {
                foreach (var path in Directory.GetFiles(_folder, "*" + ProfileFormat.Extension))
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (ProfileFormat.ValidateName(name) == null) found.Add(name);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return; }
            found.Sort(StringComparer.CurrentCultureIgnoreCase);
            _names.AddRange(found);
        }

        string PathOf(string name) => Path.Combine(_folder, name.Trim() + ProfileFormat.Extension);

        // O Windows acha o arquivo sem diferenciar maiúsculas: o nome em uso fica com a grafia do arquivo.
        string StoredName(string name)
        {
            if (_names.Count == 0) RefreshList();
            foreach (var known in _names)
                if (Same(known, name)) return known;
            return name.Trim();
        }

        // A mesma regra do sistema de arquivos: "Ação" e "Acao" são dois perfis.
        static bool Same(string a, string b) =>
            a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

        internal string Describe() =>
            $"perfil {ActiveLabel} | padrão {Default} | {Names().Count - 1} do jogador em {_folder}";
    }
}
