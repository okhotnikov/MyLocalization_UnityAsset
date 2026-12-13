namespace MLoc.Services
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;
    using MLoc.Utils;
    using Newtonsoft.Json;
    using Newtonsoft.Json.Linq;
    using UnityEditor;
    using UnityEngine;

    public class GoogleSheetParser
    {
        private readonly HashSet<string> _duplicateKeys = new();
        private readonly List<string> _languageColumns = new();
        private readonly List<int> _skippedRows = new();

        public IReadOnlyCollection<string> DuplicateKeys => _duplicateKeys;
        public IReadOnlyList<string> LanguageColumns => _languageColumns;
        public IReadOnlyList<int> SkippedRows => _skippedRows;
        public int SkippedRowCount { get; private set; }

        public void ParseAndSave(List<List<object>> value)
        {
            TryParseAndSave(value);
        }

        public bool TryParseAndSave(List<List<object>> value, Action<float, string> reportProgress = null)
        {
            if (!TryParse(value, out var normalizedData, reportProgress))
                return false;

            reportProgress?.Invoke(0.85f, $"Saving {normalizedData.Count} localization entries...");
            SaveLocalization(normalizedData);
            reportProgress?.Invoke(1f, "Localization dictionary saved.");
            return true;
        }

        public bool TryParse(
            List<List<object>> value,
            out Dictionary<string, Dictionary<string, string>> normalizedData,
            Action<float, string> reportProgress = null)
        {
            reportProgress?.Invoke(0f, "Validating downloaded data...");
            normalizedData = NormalizeSheetData(value, reportProgress);
            if (normalizedData.Count != 0)
                return true;

            Debug.LogError("<b>Google Sheets:</b> Downloaded sheet contains no localization rows. Existing dictionary was not overwritten.");
            return false;
        }

        private Dictionary<string, Dictionary<string, string>> NormalizeSheetData(
            List<List<object>> sheetData,
            Action<float, string> reportProgress)
        {
            var result = new Dictionary<string, Dictionary<string, string>>();
            _duplicateKeys.Clear();
            _languageColumns.Clear();
            _skippedRows.Clear();
            SkippedRowCount = 0;

            if (sheetData == null || sheetData.Count < 2)
            {
                Debug.LogError("<b>Google Sheets:</b> Sheet data is empty or has insufficient rows.");
                return result;
            }

            // First row only for service lang name
            // Second row is keys
            var headers = sheetData[1];
            if (headers == null || headers.Count < 2)
            {
                Debug.LogError("<b>Google Sheets:</b> Header row must contain a localization key column and at least one language column.");
                return result;
            }

            for (var i = 1; i < headers.Count; i++)
            {
                var language = headers[i]?.ToString();
                _languageColumns.Add(string.IsNullOrWhiteSpace(language) ? $"Column_{i}" : language);
            }

            var totalRows = sheetData.Count - 2;
            for (var i = 2; i < sheetData.Count; i++)
            {
                var processedRows = i - 1;
                if (processedRows == totalRows || processedRows % 100 == 0)
                {
                    var progress = 0.1f + 0.7f * processedRows / totalRows;
                    reportProgress?.Invoke(progress, $"Processing row {processedRows} of {totalRows}...");
                }

                var row = sheetData[i];
                if (row == null || row.Count == 0)
                {
                    _skippedRows.Add(i + 1);
                    SkippedRowCount++;
                    continue;
                }

                var rowDict = new Dictionary<string, string>();

                for (int j = 1; j < headers.Count && j < row.Count; j++)
                {
                    string key = _languageColumns[j - 1];
                    string value = row[j]?.ToString() ?? string.Empty;

                    rowDict[key] = value;
                }

                var id = row[0]?.ToString();
                if (string.IsNullOrWhiteSpace(id))
                {
                    _skippedRows.Add(i + 1);
                    SkippedRowCount++;
                    Debug.LogWarning($"<b>Google Sheets:</b> Row {i + 1} has no localization key and was skipped.");
                    continue;
                }

                if (result.ContainsKey(id))
                {
                    _duplicateKeys.Add(id);
                    Debug.LogWarning($"<b>Google Sheets:</b> Duplicate localization key <{id}>. The last row wins.");
                }

                result[id] = rowDict;
            }

            return result;
        }

        internal static void ValidateLanguages(Dictionary<string, Dictionary<string, string>> data)
        {
            if (!data.TryGetValue("language.name", out var names) || names == null ||
                !names.Any(pair => Settings.TryParseLanguageCode(pair.Key, out var code) &&
                    Enum.IsDefined(typeof(LanguageCode), code) && !string.IsNullOrWhiteSpace(pair.Value)))
            {
                throw new ArgumentException("The language.name row needs at least one supported language with a native name. The existing dictionary was not changed.");
            }
        }

        public void SaveLocalization(Dictionary<string, Dictionary<string, string>> data)
        {
            if (data == null || data.Count == 0)
                throw new ArgumentException("Localization data must contain at least one entry.", nameof(data));

            ValidateLanguages(data);
            try
            {
                var dictionary = JObject.FromObject(data);
                var hash = ComputeHash(dictionary);
                var localization = new JObject
                {
                    [Settings.MetadataKey] = new JObject
                    {
                        ["hash"] = hash,
                        ["timestamp"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
                    },
                    [Settings.LocalizationKey] = dictionary
                };
                var json = NormalizeToken(localization).ToString(Formatting.Indented);
                FileUtils.EnsureDirectoryExists(Settings.DictionaryAssetsFilePath);
                JsonUtils.WriteJson(Settings.DictionaryAssetsFilePath, json);

#if UNITY_EDITOR
                AssetDatabase.ImportAsset(Settings.DictionaryAssetsFilePath, ImportAssetOptions.ForceUpdate);
#endif
            }
            catch (Exception ex)
            {
                Debug.LogError($"<b>Google Sheets:</b> Failed to save localization: {ex.Message}");
                throw;
            }
        }

        private static string ComputeHash(JToken token)
        {
            var normalized = NormalizeToken(token);
            var json = JsonConvert.SerializeObject(normalized, Formatting.None, new JsonSerializerSettings
            {
                Culture = CultureInfo.InvariantCulture,
                NullValueHandling = NullValueHandling.Include
            });

            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(json));
            return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static JToken NormalizeToken(JToken token) => token.Type switch
        {
            JTokenType.Object => new JObject(token.Children<JProperty>()
                .OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => new JProperty(property.Name, NormalizeToken(property.Value)))),
            JTokenType.Array => new JArray(token.Children().Select(NormalizeToken)),
            _ => token.DeepClone()
        };
    }
}
