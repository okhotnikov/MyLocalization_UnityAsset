namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.RegularExpressions;
    using TMPro;
    using UnityEditor;
    using UnityEngine;
    using UnityEngine.TextCore.LowLevel;

    public static class LocalizationCharsetExporter
    {
        public static Dictionary<string, string> BuildCharsets(string dictionaryJson, IReadOnlyList<LocalizationCharsetGroup> groups)
        {
            if (groups == null || groups.Count == 0 || groups.Any(group => group == null) || groups.Count(group => group.includeUnassignedLanguages) > 1)
                throw new ArgumentException("Configure at least one group and at most one default group.");

            var names = new HashSet<string>(StringComparer.Ordinal);
            var owners = new HashSet<LanguageCode>();
            foreach (var group in groups)
            {
                if (string.IsNullOrWhiteSpace(group.name) || !names.Add(group.name))
                    throw new ArgumentException("Each group needs a unique name.");
                foreach (var language in LocalizationCharsetBuilder.ParseLanguages(group.languageCodes))
                {
                    // Key-filtered groups supplement full charsets without claiming their languages.
                    if (LocalizationCharsetBuilder.ParseKeys(group.keys).Count == 0 && !owners.Add(language))
                        throw new ArgumentException($"Language '{language}' belongs to multiple groups.");
                }
            }

            var assigned = string.Join(",", groups.Where(group => !group.includeUnassignedLanguages && LocalizationCharsetBuilder.ParseKeys(group.keys).Count == 0).Select(group => group.languageCodes));
            var fullCharsets = groups.ToDictionary(group => group.name, group => WithCaseForms(group, LocalizationCharsetBuilder.Extract(dictionaryJson, group.languageCodes, group.requiredCharacters ?? LocalizationCharsetGroup.DefaultRequiredCharacters, group.includeUnassignedLanguages, assigned, group.keys)));
            foreach (var group in groups)
            {
                foreach (var name in ParseIncludedGroups(group.includeGroups))
                {
                    var source = groups.FirstOrDefault(candidate => candidate.name == name);
                    if (source == null || source == group || ParseIncludedGroups(source.includeGroups).Count > 0)
                        throw new ArgumentException($"Group '{group.name}' must include an existing group without its own inclusions: '{name}'.");
                    fullCharsets[group.name] = WithCaseForms(group, LocalizationCharsetBuilder.ToText(LocalizationCharsetBuilder.GetCodePoints(fullCharsets[group.name]).Concat(LocalizationCharsetBuilder.GetCodePoints(fullCharsets[source.name]))));
                }
            }
            var charsets = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var group in groups)
            {
                var text = fullCharsets[group.name];
                if (!string.IsNullOrWhiteSpace(group.subtractGroup))
                {
                    var source = groups.FirstOrDefault(candidate => candidate.name == group.subtractGroup);
                    if (source == null || source == group || !string.IsNullOrWhiteSpace(source.subtractGroup))
                        throw new ArgumentException($"Group '{group.name}' must subtract an existing group without its own subtraction.");
                    var covered = new HashSet<uint>(LocalizationCharsetBuilder.GetCodePoints(fullCharsets[source.name]));
                    text = LocalizationCharsetBuilder.ToText(LocalizationCharsetBuilder.GetCodePoints(text).Where(codePoint => !covered.Contains(codePoint)));
                }
                charsets.Add(group.name, text);
            }
            return charsets;
        }

        internal static string Export(IReadOnlyList<LocalizationCharsetGroup> groups, bool write)
        {
            var charsets = BuildCharsets(File.ReadAllText(ResolvePath(Settings.DictionaryAssetsFilePath)), groups);
            var paths = ResolveOutputPaths(groups.Select(group => group.outputPath));
            var outputs = new List<(string path, string text)>();
            var report = new StringBuilder();
            for (var i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                var text = charsets[group.name];
                var path = paths[i];
                if (Regex.IsMatch(text, @"\\(?:u[0-9a-fA-F]{4}|U[0-9a-fA-F]{8})"))
                    throw new ArgumentException($"Group '{group.name}' contains an escape interpreted by TMP Characters from File.");
                var oldText = File.Exists(path) ? File.ReadAllText(path) : "";
                var difference = LocalizationCharsetBuilder.Compare(oldText, text);
                var included = ParseIncludedGroups(group.includeGroups);
                report.AppendLine($"{group.name}: {difference.Count} characters; include groups: {(included.Count == 0 ? "none" : string.Join(", ", included))}; subtract group: {group.subtractGroup ?? "none"}; {group.outputPath}");
                report.AppendLine($"Added ({difference.Added.Length}): {Describe(difference.Added)}");
                report.AppendLine($"Removed ({difference.Removed.Length}): {Describe(difference.Removed)}");
                if (!string.IsNullOrWhiteSpace(group.coverageFont))
                {
                    var font = AssetDatabase.LoadMainAssetAtPath(group.coverageFont);
                    if (font is not Font && font is not TMP_FontAsset)
                        throw new ArgumentException($"Coverage Font or TMP_FontAsset not found: {group.coverageFont}.");
                    var missing = LocalizationCharsetBuilder.GetCodePoints(MissingCharacters(text, font));
                    report.AppendLine($"Missing in {font.name} ({missing.Count}): {Describe(missing)}");
                }
                outputs.Add((path, text));
            }

            if (write)
            {
                foreach (var output in outputs)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(output.path));
                    File.WriteAllText(output.path, output.text, new UTF8Encoding(false));
                    AssetDatabase.ImportAsset("Assets/" + Path.GetRelativePath(Application.dataPath, output.path).Replace('\\', '/'));
                }
                report.AppendLine("UTF-8 charset files written.");
            }
            return report.ToString();
        }

        public static string[] ResolveOutputPaths(IEnumerable<string> outputPaths)
        {
            var paths = outputPaths.Select(ResolvePath).ToArray();
            var assetsPath = Path.GetFullPath(Application.dataPath) + Path.DirectorySeparatorChar;
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths)
            {
                if (!path.StartsWith(assetsPath, StringComparison.Ordinal) || !path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || !unique.Add(path))
                    throw new ArgumentException("Each group needs a unique .txt output path inside Assets.");
            }
            return paths;
        }

        public static List<LocalizationCharsetGroup> LoadGroups(string path)
        {
            var settings = JsonUtility.FromJson<LocalizationFontSettings>(File.ReadAllText(ResolvePath(path)));
            if (settings?.groups == null || settings.groups.Count == 0)
                throw new ArgumentException("The JSON config must contain a non-empty groups array.");
            return settings.groups;
        }

        internal static void SaveGroups(string path, List<LocalizationCharsetGroup> groups) =>
            File.WriteAllText(ResolvePath(path), JsonUtility.ToJson(new LocalizationFontSettings { groups = groups }, true) + "\n", new UTF8Encoding(false));

        public static void RunBatch()
        {
            var arguments = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(arguments, "-localizationCharsets");
            if (index < 0 || index + 1 >= arguments.Length)
                throw new ArgumentException("Expected -localizationCharsets <json-path>.");
            Debug.Log(RunBatchFile(arguments[index + 1]));
        }

        public static string RunBatchFile(string path) => Export(LoadGroups(path), true);

        internal static string MissingCharacters(string text, UnityEngine.Object font)
        {
            var codePoints = LocalizationCharsetBuilder.GetCodePoints(text);
            if (font is TMP_FontAsset tmp)
            {
                var covered = new HashSet<uint>(tmp.characterTable.Select(character => character.unicode));
                return LocalizationCharsetBuilder.ToText(codePoints.Where(codePoint => !covered.Contains(codePoint)));
            }
            if (font is not Font source)
                throw new ArgumentException("Coverage requires a Font or TMP_FontAsset.");

            var error = FontEngine.LoadFontFace(source, 16);
            if (error != FontEngineError.Success)
                throw new InvalidOperationException($"Unable to read font '{source.name}': {error}. Check Include Font Data.");
            try
            {
                return LocalizationCharsetBuilder.ToText(codePoints.Where(codePoint => !FontEngine.TryGetGlyphIndex(codePoint, out _)));
            }
            finally
            {
                FontEngine.UnloadFontFace();
            }
        }

        internal static string ResolvePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A file path is required.");
            var projectPath = Directory.GetParent(Application.dataPath).FullName;
            return Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(projectPath, path));
        }

        internal static string Describe(IEnumerable<uint> characters) => string.Join(" ", characters.Select(codePoint => $"U+{codePoint:X4}"));

        private static string WithCaseForms(LocalizationCharsetGroup group, string text) => group.addUpperCaseForms ? LocalizationCharsetBuilder.AddUpperCaseForms(text) : text;

        private static HashSet<string> ParseIncludedGroups(string names) =>
            new((names ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0), StringComparer.Ordinal);
    }
}
