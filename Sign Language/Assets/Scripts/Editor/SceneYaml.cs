using System.IO;

namespace SawtakBeidak.EditorTools
{
    internal static class SceneYaml
    {
        public static bool HasObjectNamed(string scenePath, string name)
        {
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return false;
            foreach (var line in File.ReadLines(scenePath))
                if (NameOf(line) == name) return true;
            return false;
        }

        public static string NameOf(string line)
        {
            if (line == null) return null;
            string trimmed = line.Trim();
            if (!trimmed.StartsWith("m_Name:")) return null;
            string value = trimmed.Substring("m_Name:".Length).Trim();
            if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'')
                return value.Substring(1, value.Length - 2).Replace("''", "'");
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                return value.Substring(1, value.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            return value;
        }
    }
}
