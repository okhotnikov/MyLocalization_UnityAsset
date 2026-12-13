namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using Newtonsoft.Json.Linq;

    public sealed class LocalizationCharsetDifference
    {
        public int Count { get; }
        public uint[] Added { get; }
        public uint[] Removed { get; }

        internal LocalizationCharsetDifference(int count, uint[] added, uint[] removed)
        {
            Count = count;
            Added = added;
            Removed = removed;
        }
    }

    public static class LocalizationCharsetBuilder
    {
        public static string Extract(string dictionaryJson, string languageCodes, string requiredCharacters = "", bool includeUnassignedLanguages = false, string assignedLanguageCodes = "", string keys = "")
        {
            var root = Utils.JsonUtils.ParseDictionary(dictionaryJson);
            if (root[Settings.MetadataKey] is not JObject || root[Settings.LocalizationKey] is not JObject entries)
                throw new FormatException("The dictionary must contain Meta and localization objects.");

            var selected = ParseLanguages(languageCodes);
            var assigned = ParseLanguages(assignedLanguageCodes);
            var selectedKeys = ParseKeys(keys);
            var characters = new HashSet<uint>(GetCodePoints(requiredCharacters)) { 32 };
            foreach (var entry in entries.Properties())
            {
                if (selectedKeys.Count > 0 && !selectedKeys.Contains(entry.Name))
                    continue;
                if (entry.Value is not JObject translations)
                    throw new FormatException($"Localization key '{entry.Name}' must contain a language object.");

                // Runtime references are whole English values, and override every language in this entry.
                if (MyLocalization.ReadTranslation(translations, LanguageCode.en)?.StartsWith("$", StringComparison.Ordinal) == true)
                    continue;

                foreach (var translation in translations.Properties())
                {
                    if (!Settings.TryParseLanguageCode(translation.Name, out var code) || !Enum.IsDefined(typeof(LanguageCode), code))
                        continue;
                    if (!selected.Contains(code) && (!includeUnassignedLanguages || assigned.Contains(code)))
                        continue;
                    if (translation.Value.Type == JTokenType.Null)
                        continue;
                    characters.UnionWith(GetCodePoints(RemoveMarkup(translation.Value.ToString())));
                }
            }

            return ToText(characters);
        }

        public static HashSet<string> ParseKeys(string keys) =>
            new((keys ?? "").Split(',').Select(key => key.Trim()).Where(key => key.Length > 0), StringComparer.Ordinal);

        public static HashSet<LanguageCode> ParseLanguages(string codes)
        {
            var languages = new HashSet<LanguageCode>();
            foreach (var value in (codes ?? "").Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Settings.TryParseLanguageCode(value, out var code) || !Enum.IsDefined(typeof(LanguageCode), code))
                    throw new ArgumentException($"Unknown language code '{value}'.");
                languages.Add(code);
            }
            return languages;
        }

        public static IReadOnlyList<uint> GetCodePoints(string text)
        {
            var result = new List<uint>();
            if (text == null)
                return result;
            for (var i = 0; i < text.Length; i++)
            {
                // TMP renders line and paragraph separators as line breaks, not glyphs.
                if (char.IsControl(text[i]) || text[i] == '\u2028' || text[i] == '\u2029')
                    continue;
                if (char.IsSurrogate(text[i]))
                {
                    if (!char.IsHighSurrogate(text[i]) || i + 1 == text.Length || !char.IsLowSurrogate(text[i + 1]))
                        throw new ArgumentException("Text contains an unpaired UTF-16 surrogate.");
                    result.Add((uint)char.ConvertToUtf32(text[i], text[i + 1]));
                    i++;
                }
                else
                    result.Add(text[i]);
            }
            return result;
        }

        // TMP UpperCase and SmallCaps draw char.ToUpper of each lower-case letter in the device culture, so the set needs the invariant form plus the Turkish dotted I pair.
        public static string AddUpperCaseForms(string text)
        {
            var characters = GetCodePoints(text);
            var result = new HashSet<uint>(characters);
            foreach (var codePoint in characters)
            {
                if (codePoint > 0xFFFF || !char.IsLower((char)codePoint))
                    continue;
                result.Add(char.ToUpperInvariant((char)codePoint));
                if (codePoint == 'i')
                    result.Add(0x130);
                else if (codePoint == 0x131)
                    result.Add('I');
            }
            return ToText(result);
        }

        public static string ToText(IEnumerable<uint> codePoints)
        {
            var text = new StringBuilder();
            foreach (var codePoint in codePoints.Distinct().OrderBy(value => value))
                text.Append(char.ConvertFromUtf32(checked((int)codePoint)));
            return text.ToString();
        }

        public static LocalizationCharsetDifference Compare(string previous, string current)
        {
            var oldCharacters = new HashSet<uint>(GetCodePoints(previous));
            var newCharacters = new HashSet<uint>(GetCodePoints(current));
            return new LocalizationCharsetDifference(newCharacters.Count, newCharacters.Except(oldCharacters).OrderBy(c => c).ToArray(), oldCharacters.Except(newCharacters).OrderBy(c => c).ToArray());
        }

        private static string RemoveMarkup(string text)
        {
            var visible = new StringBuilder();
            var noParsing = false;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '<')
                {
                    var end = FindTagEnd(text, i + 1);
                    if (end >= 0)
                    {
                        var tag = text.Substring(i + 1, end - i - 1);
                        if (!noParsing || string.Equals(tag, "/noparse", StringComparison.OrdinalIgnoreCase))
                        {
                            noParsing = string.Equals(tag, "noparse", StringComparison.OrdinalIgnoreCase);
                            i = end;
                            continue;
                        }
                    }
                }
                if (text[i] == '{')
                {
                    var depth = 1;
                    var end = i + 1;
                    for (; end < text.Length && depth > 0; end++)
                    {
                        if (text[end] == '{') depth++;
                        if (text[end] == '}') depth--;
                    }
                    if (depth == 0)
                    {
                        i = end - 1;
                        continue;
                    }
                }
                visible.Append(text[i]);
            }
            return visible.ToString();
        }

        private static int FindTagEnd(string text, int start)
        {
            var quote = '\0';
            for (var i = start; i < text.Length; i++)
            {
                if (quote != '\0')
                {
                    if (text[i] == quote) quote = '\0';
                }
                else if (text[i] == '\'' || text[i] == '"')
                    quote = text[i];
                else if (text[i] == '>')
                    return i;
            }
            return -1;
        }
    }
}
