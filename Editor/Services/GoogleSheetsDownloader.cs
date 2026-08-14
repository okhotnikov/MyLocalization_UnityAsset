namespace MLoc.Services
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Google.Apis.Auth.OAuth2;
    using Google.Apis.Services;
    using Google.Apis.Sheets.v4;
    using Newtonsoft.Json.Linq;
    using UnityEngine;

#if UNITY_EDITOR
    using UnityEditor;
#endif

    public class GoogleSheetsDownloader
    {
        private SheetsService _sheetsService;

        public GoogleSheetsDownloader()
        {
            Authenticate();
        }

        private void Authenticate()
        {
            try
            {
                var credentialsPath = GetCredentialsPath();
                GoogleCredential credential;

                using (var stream = new FileStream(credentialsPath, FileMode.Open, FileAccess.Read))
                {
                    credential = GoogleCredential.FromStream(stream).CreateScoped(new[] { SheetsService.Scope.SpreadsheetsReadonly });
                }

                _sheetsService = new SheetsService(new BaseClientService.Initializer()
                {
                    HttpClientInitializer = credential,
                    ApplicationName = "Google Sheets Downloader"
                });

                Debug.Log("<b>Google Sheets:</b> Authentication successful!");
            }
            catch (Exception ex)
            {
                Debug.LogError($"<b>Google Sheets:</b> Authentication failed: {ex.Message}");
                throw;
            }
        }

        private List<List<object>> GetSheetData(string targetSheetName, Action<float, string> reportProgress)
        {
            try
            {
                reportProgress?.Invoke(0f, "Reading Google Sheets settings...");

                var documentId = string.Empty;
                var credentialsPath = GetCredentialsPath();
                using (var stream = new FileStream(credentialsPath, FileMode.Open, FileAccess.Read))
                {
                    using (var reader = new StreamReader(stream))
                    {
                        string jsonContent = reader.ReadToEnd();
                        JObject jsonObject = JObject.Parse(jsonContent);
                        documentId = jsonObject.GetValue("document_id")?.ToString();
                    }
                }

                if (string.IsNullOrEmpty(documentId))
                    throw new Exception("Document ID is not found in credentials.json");

                reportProgress?.Invoke(0.2f, "Loading spreadsheet structure...");
                var request = _sheetsService.Spreadsheets.Get(documentId);
                var response = request.Execute();
                var sheets = response.Sheets;
                var resultValueRange = new List<List<object>>();
                var targetSheet = sheets?.FirstOrDefault(sheet =>
                    string.Equals(sheet?.Properties?.Title, targetSheetName, StringComparison.Ordinal));

                if (targetSheet == null)
                    throw new InvalidOperationException($"Sheet <{targetSheetName}> was not found in the spreadsheet.");

                var sheetName = targetSheet.Properties.Title;
                reportProgress?.Invoke(0.55f, $"Downloading worksheet <{sheetName}>...");

                var range = $"'{sheetName.Replace("'", "''")}'";
                var dataRequest = _sheetsService.Spreadsheets.Values.Get(documentId, range);
                var dataResponse = dataRequest.Execute();

                if (dataResponse.Values != null)
                    resultValueRange.AddRange(dataResponse.Values.Select(innerList => innerList.ToList()));

                reportProgress?.Invoke(1f, $"Downloaded {resultValueRange.Count} rows.");
                Debug.Log("<b>Google Sheets:</b> Data retrieved successfully!");
                return resultValueRange;
            }
            catch (Exception ex)
            {
                Debug.LogError($"<b>Google Sheets:</b> Failed to get data: {ex.Message}");
                throw;
            }
        }

        public List<List<object>> DownloadSheet(
            string targetSheetName = "Localization",
            Action<float, string> reportProgress = null)
        {
            return GetSheetData(targetSheetName, reportProgress);
        }

        private static string GetCredentialsPath()
        {
            var configuredPath = MyLocalization.Instance.CredentialFilePath;
            if (string.IsNullOrWhiteSpace(configuredPath))
                configuredPath = Settings.BaseCredentialFilePath;

            if (Path.IsPathRooted(configuredPath))
                return configuredPath;

            var normalizedPath = configuredPath.Replace('\\', '/');
            if (normalizedPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                var projectPath = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
                return Path.Combine(projectPath, normalizedPath);
            }

            return Path.Combine(Application.dataPath, normalizedPath);
        }
    }
}
