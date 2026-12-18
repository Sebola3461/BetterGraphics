using System;
using System.Collections.Generic;
using System.Text;

namespace BetterGraphics.Core
{
    // Arquivo de perfil: uma linha "chave = valor" por preferência, '#' comenta. Texto simples para o jogador poder
    // trocar perfis com outros copiando o arquivo.
    public static class ProfileFormat
    {
        public const string BuiltInName = "Original";
        public const string Extension = ".cfg";
        public const int MaxNameLength = 32;
        // Perfil real tem ~100 linhas (~2 KB): acima disso não é um perfil, e o arquivo nem é lido inteiro.
        public const int MaxFileBytes = 64 * 1024;

        static readonly string[] ReservedNames =
        {
            "con", "prn", "aux", "nul",
            "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
            "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
        };

        // O nome vira nome de arquivo: com só estes caracteres, ele não tem como apontar para fora da pasta dos perfis.
        public static string ValidateName(string name)
        {
            string trimmed = (name ?? "").Trim();
            if (trimmed.Length == 0) return "Digite um nome";
            if (trimmed.Length > MaxNameLength) return $"Até {MaxNameLength} caracteres";
            foreach (char c in trimmed)
                if (!char.IsLetterOrDigit(c) && c != ' ' && c != '-' && c != '_') return "Use só letras, números, espaço, - e _";
            string folded = QualityPresets.Fold(trimmed);
            if (folded == QualityPresets.Fold(BuiltInName)) return "\"Original\" é o perfil do mod e não pode ser substituído";
            if (Array.IndexOf(ReservedNames, folded) >= 0) return "Nome reservado do Windows";
            return null;
        }

        public static bool IsBuiltIn(string name) => QualityPresets.Fold(name) == QualityPresets.Fold(BuiltInName);

        public static string Write(string name, IEnumerable<KeyValuePair<string, string>> values)
        {
            var text = new StringBuilder();
            text.Append("# Perfil do BetterGraphics: ").Append(name).Append('\n');
            text.Append("# Chave ausente volta ao padrão do mod; chave desconhecida é ignorada.\n");
            foreach (var pair in values) text.Append(pair.Key).Append(" = ").Append(pair.Value).Append('\n');
            return text.ToString();
        }

        // Nome livre para um perfil importado: o do arquivo, ou ele com " 2", " 3"... se já existir ou for o Original.
        // Nome inválido vira "Importado". exists diz se já há perfil com aquele nome.
        public static string UniqueName(string wanted, Func<string, bool> exists)
        {
            string baseName = ValidateName(wanted) == null || IsBuiltIn(wanted ?? "") ? wanted.Trim() : "Importado";
            if (!IsBuiltIn(baseName) && !exists(baseName)) return baseName;
            for (int i = 2; i < 1000; i++)
            {
                string suffix = " " + i;
                string head = baseName.Length + suffix.Length > MaxNameLength ? baseName.Substring(0, MaxNameLength - suffix.Length).TrimEnd() : baseName;
                string candidate = head + suffix;
                if (!exists(candidate)) return candidate;
            }
            return null;
        }

        // A última ocorrência de uma chave vale. Linha sem '=' ou com chave vazia é ignorada.
        public static Dictionary<string, string> Parse(string text)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int equals = line.IndexOf('=');
                if (equals <= 0) continue;
                string key = line.Substring(0, equals).Trim();
                if (key.Length == 0) continue;
                values[key] = line.Substring(equals + 1).Trim();
            }
            return values;
        }
    }
}
