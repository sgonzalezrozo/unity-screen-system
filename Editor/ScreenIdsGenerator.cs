using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ScreenSystem.ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace ScreenSystem.Editor
{
    /// <summary>
    /// Writes <c>ScreenIds</c>: one constant per screen, so navigation calls are checked at compile time:
    /// <code>await ScreenManager.Instance.GoTo(ScreenIds.ShopMain);</code>
    /// Each constant is named after the screen and holds its ScreenId, which doesn't change when the prefab is
    /// renamed. Renaming or deleting a screen breaks the code that uses it, at compile time instead of at runtime.
    /// Regenerated when ScreenDefinitions change, and written only when the content changes.
    /// <para>
    /// Screens can also be declared before they exist, in <c>ScreenIds.declared.json</c> next to ScreenIds
    /// (<see cref="DeclaredPath"/>): a tool that plans several screens at once lists each one's name and ID, and code
    /// that navigates to a screen built later compiles from the start. A declared screen keeps its constant until a
    /// ScreenDefinition with its ID replaces it.
    /// </para>
    /// </summary>
    public static class ScreenIdsGenerator
    {
        public const string ClassName = "ScreenIds";

        /// <summary>A screen declared before its ScreenDefinition exists: its constant's name and its ScreenId.</summary>
        [Serializable]
        public class DeclaredScreen
        {
            public string name;
            public string id;
        }

        [Serializable]
        private class DeclaredScreens
        {
            public List<DeclaredScreen> screens = new();
        }

        private static readonly HashSet<string> Keywords = new()
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
            "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
            "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
            "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
            "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
            "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while"
        };

        /// <summary>
        /// Regenerates the file from the registry when generation is on. Returns true if the file changed.
        /// <paramref name="force"/> writes even when generation is turned off in the settings.
        /// </summary>
        public static bool WriteIfChanged(bool force = false)
        {
            ScreenSystemSettings settings = ScreenSystemAssets.LoadSettings();
            if (settings == null || (!settings.GenerateScreenIds && !force))
                return false;

            ScreenRegistry registry = ScreenSystemAssets.LoadRegistry();
            if (registry == null)
                return false;

            string path = string.IsNullOrWhiteSpace(settings.ScreenIdsPath) ? ScreenSystemSettings.DefaultScreenIdsPath : settings.ScreenIdsPath;
            string code = Generate(registry.Screens, ReadDeclared(DeclaredPath(path)));
            if (File.Exists(path) && File.ReadAllText(path) == code)
                return false;

            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? "Assets");
            File.WriteAllText(path, code);

            // In batch mode the next Editor launch compiles it; importing now would recompile in the middle of a run.
            if (!Application.isBatchMode)
                AssetDatabase.ImportAsset(path);

            return true;
        }

        /// <summary>Where the screens declared for ScreenIds at <paramref name="screenIdsPath"/> are listed.</summary>
        public static string DeclaredPath(string screenIdsPath)
            => Path.ChangeExtension(screenIdsPath, null) + ".declared.json";

        /// <summary>
        /// The screens declared in the file at <paramref name="path"/>: <c>{"screens": [{"name": "Home", "id": "Home_Home"}]}</c>.
        /// None when the file is missing; a file that doesn't parse is reported and ignored.
        /// </summary>
        public static List<DeclaredScreen> ReadDeclared(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return new List<DeclaredScreen>();

            try
            {
                return JsonUtility.FromJson<DeclaredScreens>(File.ReadAllText(path))?.screens ?? new List<DeclaredScreen>();
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"[ScreenSystem] {path} isn't valid JSON, so its screens aren't in ScreenIds: {exception.Message}");
                return new List<DeclaredScreen>();
            }
        }

        /// <summary>
        /// The C# source for these screens, and for the declared screens that no ScreenDefinition has yet. Pure, so it
        /// can be tested.
        /// </summary>
        public static string Generate(IEnumerable<ScreenDefinition> screens, IEnumerable<DeclaredScreen> declared = null)
        {
            List<ScreenDefinition> real = screens.Where(s => s != null && !string.IsNullOrEmpty(s.ScreenId)).ToList();
            HashSet<string> realIds = new(real.Select(s => s.ScreenId));
            List<(string name, string id, string summary)> sorted = real
                .Select(s => (name: s.ScreenName, id: s.ScreenId, summary: Summary(s)))
                .Concat((declared ?? Enumerable.Empty<DeclaredScreen>())
                    .Where(d => d != null && !string.IsNullOrEmpty(d.id) && !realIds.Contains(d.id))
                    .GroupBy(d => d.id).Select(g => g.First())
                    .Select(d => (name: d.name, id: d.id, summary: "Declared, not created yet")))
                .OrderBy(s => s.name, StringComparer.Ordinal)
                .ThenBy(s => s.id, StringComparer.Ordinal)
                .ToList();

            StringBuilder code = new();
            code.AppendLine("// <auto-generated> Screen System: regenerated when ScreenDefinitions change. Don't edit. </auto-generated>");
            code.AppendLine("namespace ScreenSystem");
            code.AppendLine("{");
            code.AppendLine("    /// <summary>Every screen in the registry. Pass these to GoTo, PopTo and SetRoot instead of strings.</summary>");
            code.AppendLine($"    public static class {ClassName}");
            code.AppendLine("    {");

            HashSet<string> used = new();
            foreach ((string screenName, string id, string summary) in sorted)
            {
                string name = UniqueIdentifier(Identifier(string.IsNullOrEmpty(screenName) ? id : screenName), used);
                code.AppendLine($"        /// <summary>{summary}</summary>");
                code.AppendLine($"        public const string {name} = \"{Escape(id)}\";");
                code.AppendLine();
            }

            if (sorted.Count > 0)
                code.Length -= System.Environment.NewLine.Length;

            code.AppendLine("    }");
            code.AppendLine("}");
            return code.ToString();
        }

        private static string Summary(ScreenDefinition screen)
        {
            string path = AssetDatabase.GetAssetPath(screen);
            return string.IsNullOrEmpty(path) ? screen.ScreenType.ToString() : $"{screen.ScreenType}, {path}";
        }

        /// <summary>A valid C# identifier for a screen name: invalid characters become _, keywords get @.</summary>
        public static string Identifier(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "_";

            StringBuilder id = new();
            foreach (char c in name)
                id.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');

            if (char.IsDigit(id[0]))
                id.Insert(0, '_');

            string result = id.ToString();
            return Keywords.Contains(result) ? "@" + result : result;
        }

        private static string UniqueIdentifier(string name, HashSet<string> used)
        {
            string unique = name;
            for (int i = 2; !used.Add(unique); i++)
                unique = $"{name}_{i}";

            return unique;
        }

        private static string Escape(string value)
            => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
