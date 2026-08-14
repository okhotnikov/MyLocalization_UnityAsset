namespace MLoc.Services
{
    using System;
    using System.Collections.Generic;
    using MLoc.Utils;
    using Newtonsoft.Json;
    using Newtonsoft.Json.Linq;
    using UnityEditor;
    using UnityEngine;

    public class GoogleSheetParser
    {
        public void ParseAndSave(List<List<object>> value)
        {
            TryParseAndSave(value);
        }

        public bool TryParseAndSave(List<List<object>> value, Action<float, string> reportProgress = null)
        {
            reportProgress?.Invoke(0f, "Validating downloaded data...");
            var normalizedData = NormalizeSheetData(value, reportProgress);
            if (normalizedData.Count == 0)
            {
                Debug.LogError("<b>Google Sheets:</b> Downloaded sheet contains no localization rows. Existing dictionary was not overwritten.");
                return false;
            }

            reportProgress?.Invoke(0.85f, $"Saving {normalizedData.Count} localization entries...");
            SaveLocalization(normalizedData);
            reportProgress?.Invoke(1f, "Localization dictionary saved.");
            return true;
        }

        private Dictionary<string, Dictionary<string, string>> NormalizeSheetData(
            List<List<object>> sheetData,
            Action<float, string> reportProgress)
        {
            var result = new Dictionary<string, Dictionary<string, string>>();

            if (sheetData == null || sheetData.Count < 2)
            {
                Debug.LogError("<b>Google Sheets:</b> Sheet data is empty or has insufficient rows.");
                return result;
            }

            // First row only for service lang name
            // Second row is keys
            var headers = sheetData[1];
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
                if (row.Count == 0) continue;

                var rowDict = new Dictionary<string, string>();

                for (int j = 1; j < headers.Count && j < row.Count; j++)
                {
                    string key = headers[j]?.ToString() ?? $"Column_{j}";
                    string value = row[j]?.ToString() ?? string.Empty;

                    rowDict[key] = value;
                }

                var id = row[0]?.ToString();
                if (string.IsNullOrWhiteSpace(id))
                {
                    Debug.LogWarning($"<b>Google Sheets:</b> Row {i + 1} has no localization key and was skipped.");
                    continue;
                }

                if (result.ContainsKey(id))
                    Debug.LogWarning($"<b>Google Sheets:</b> Duplicate localization key <{id}>. The last row wins.");

                result[id] = rowDict;
            }

            return result;
        }

        private void SaveLocalization(Dictionary<string, Dictionary<string, string>> data)
        {
            try
            {
                var json = JsonConvert.SerializeObject(data, Formatting.Indented);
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
    }
}
