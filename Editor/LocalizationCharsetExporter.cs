namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using TMPro;
    using UnityEngine;
    using UnityEngine.TextCore.LowLevel;

    internal static class LocalizationCharsetExporter
    {
        internal static string Export(IReadOnlyList<LocalizationCharsetGroup> groups, bool write)
        {
            if (groups.Count == 0 || groups.Count(group => group.includeUnassignedLanguages) > 1)
                throw new ArgumentException("Configure at least one group and at most one default group.");

            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var owners = new HashSet<LanguageCode>();
            foreach (var group in groups)
            {
                if (string.IsNullOrWhiteSpace(group.name))
                    throw new ArgumentException("Each group needs a name.");
                var path = ResolvePath(group.outputPath);
                if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || !paths.Add(path))
                    throw new ArgumentException("Each group needs a unique .txt output path.");
                foreach (var language in LocalizationCharsetBuilder.ParseLanguages(group.languageCodes))
                {
                    // Key-filtered groups supplement full charsets without claiming their languages.
                    if (LocalizationCharsetBuilder.ParseKeys(group.keys).Count == 0 && !owners.Add(language))
                        throw new ArgumentException($"Language '{language}' belongs to multiple groups.");
                }
            }

            var json = File.ReadAllText(ResolvePath(Settings.DictionaryAssetsFilePath));
            var assigned = string.Join(",", groups.Where(group => !group.includeUnassignedLanguages && LocalizationCharsetBuilder.ParseKeys(group.keys).Count == 0).Select(group => group.languageCodes));
            var outputs = new List<(string path, string text)>();
            var report = new StringBuilder();
            foreach (var group in groups)
            {
                var text = LocalizationCharsetBuilder.Extract(json, group.languageCodes, group.requiredCharacters, group.includeUnassignedLanguages, assigned, group.keys);
                var fullCount = LocalizationCharsetBuilder.GetCodePoints(text).Count;
                if (group.subtractFont != null)
                    text = MissingCharacters(text, group.subtractFont);
                var path = ResolvePath(group.outputPath);
                var oldText = File.Exists(path) ? File.ReadAllText(path) : "";
                var difference = LocalizationCharsetBuilder.Compare(oldText, text);
                report.AppendLine($"{group.name}: {difference.Count} characters ({fullCount - difference.Count} subtracted); {group.outputPath}");
                report.AppendLine($"Added ({difference.Added.Length}): {Describe(difference.Added)}");
                report.AppendLine($"Removed ({difference.Removed.Length}): {Describe(difference.Removed)}");
                if (group.coverageFont != null)
                {
                    var missing = LocalizationCharsetBuilder.GetCodePoints(MissingCharacters(text, group.coverageFont));
                    report.AppendLine($"Missing in {group.coverageFont.name} ({missing.Count}): {Describe(missing)}");
                }
                outputs.Add((path, text));
            }

            if (write)
            {
                foreach (var output in outputs)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(output.path));
                    File.WriteAllText(output.path, output.text, new UTF8Encoding(false));
                }
                report.AppendLine("UTF-8 charset files written.");
            }
            return report.ToString();
        }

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
    }
}
