namespace MLoc.Editor
{
    using System;
    using System.IO;
    using UnityEditor;
    using UnityEditor.Build;
    using UnityEditor.Build.Reporting;
    using UnityEngine;

    [FilePath("UserSettings/MyLocalizationSettings.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class MyLocalizationEditorSettings : ScriptableSingleton<MyLocalizationEditorSettings>
    {
        internal const string DefaultCredentialFilePath = "UserSettings/MyLocalization/credentials.json";
        internal const string LegacyDataAssetPath = "Assets/Resources/MyLocalizationData.json";
        internal const string LegacyCredentialAssetPath = "Assets/Resources/credentials.json";

        [SerializeField] private string _credentialFilePath = DefaultCredentialFilePath;
        [SerializeField] private bool _expandExternalSettings;
        [SerializeField] private bool _logsEnabled;
        [SerializeField] private LanguageCode _previewLanguageCode = LanguageCode.en;
        [SerializeField] private bool _legacyMigrationCompleted;

        internal string CredentialFilePath
        {
            get => string.IsNullOrWhiteSpace(_credentialFilePath)
                ? DefaultCredentialFilePath
                : _credentialFilePath;
            set => _credentialFilePath = string.IsNullOrWhiteSpace(value)
                ? DefaultCredentialFilePath
                : value.Trim();
        }

        internal bool ExpandExternalSettings
        {
            get => _expandExternalSettings;
            set => _expandExternalSettings = value;
        }

        internal bool LogsEnabled
        {
            get => _logsEnabled;
            set => _logsEnabled = value;
        }

        internal LanguageCode PreviewLanguageCode
        {
            get => _previewLanguageCode;
            set => _previewLanguageCode = value == LanguageCode.xx ? LanguageCode.en : value;
        }

        internal string ResolvedCredentialFilePath => ResolveProjectPath(CredentialFilePath);

        internal void SaveSettings() => Save(true);

        [InitializeOnLoadMethod]
        private static void MigrateLegacySettings()
        {
            var settings = instance;
            if (settings._legacyMigrationCompleted)
                return;

            var legacyDataPath = ResolveProjectPath(LegacyDataAssetPath);
            if (File.Exists(legacyDataPath))
            {
                try
                {
                    var legacy = JsonUtility.FromJson<LegacyLocalizationData>(File.ReadAllText(legacyDataPath));
                    if (legacy != null)
                    {
                        settings._credentialFilePath = string.IsNullOrWhiteSpace(legacy._credentialFilePath)
                            ? DefaultCredentialFilePath
                            : legacy._credentialFilePath;
                        settings._expandExternalSettings = legacy._expandExternalSettings;
                        settings._logsEnabled = legacy._logsEnabled;
                        settings.PreviewLanguageCode = legacy._previewLanguageCode;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Unable to migrate legacy MyLocalization settings: {exception.Message}");
                }
            }

            settings.MoveConfiguredCredentialsOutOfAssets();

            if (AssetDatabase.LoadAssetAtPath<TextAsset>(LegacyDataAssetPath) != null)
                AssetDatabase.DeleteAsset(LegacyDataAssetPath);

            settings._legacyMigrationCompleted = true;
            settings.SaveSettings();
            AssetDatabase.Refresh();
        }

        internal static string ResolveProjectPath(string path)
        {
            if (Path.IsPathRooted(path))
                return Path.GetFullPath(path);

            var projectPath = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
            var normalizedPath = path.Replace('\\', '/');

            // Preserve the path semantics used by package versions before 0.1.18:
            // ordinary relative paths are relative to Assets. Explicit Unity project
            // folders use the project root so the editor-only default remains stable.
            if (normalizedPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.StartsWith("ProjectSettings/", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.StartsWith("UserSettings/", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(Path.Combine(projectPath, normalizedPath));
            }

            return Path.GetFullPath(Path.Combine(Application.dataPath, normalizedPath));
        }

        internal static bool IsSafeCredentialPath(string path)
        {
            var projectPath = Path.GetFullPath(Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullPath = Path.GetFullPath(path);

            // Assets can enter a player build and Packages can enter a distributed
            // UPM package. Other project folders such as Tools are editor/build
            // infrastructure and are safe from Unity player packaging.
            return !IsPathInside(fullPath, Path.Combine(projectPath, "Assets")) &&
                   !IsPathInside(fullPath, Path.Combine(projectPath, "Packages"));
        }

        private static bool IsPathInside(string path, string directory)
        {
            var fullPath = Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullDirectory = Path.GetFullPath(directory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            return string.Equals(fullPath, fullDirectory, StringComparison.OrdinalIgnoreCase) ||
                   fullPath.StartsWith(fullDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private void MoveConfiguredCredentialsOutOfAssets()
        {
            var configuredPath = ResolveLegacyCredentialPath(CredentialFilePath);
            var legacyDefaultPath = ResolveProjectPath(LegacyCredentialAssetPath);
            var sourcePath = File.Exists(configuredPath)
                ? configuredPath
                : File.Exists(legacyDefaultPath)
                    ? legacyDefaultPath
                    : null;

            if (sourcePath == null)
            {
                if (!IsSafeCredentialPath(configuredPath))
                    CredentialFilePath = DefaultCredentialFilePath;

                return;
            }

            if (IsSafeCredentialPath(sourcePath))
                return;

            var destinationPath = ResolveProjectPath(DefaultCredentialFilePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath) ?? string.Empty);

            if (!File.Exists(destinationPath))
            {
                File.Move(sourcePath, destinationPath);
            }
            else if (!FilesEqual(sourcePath, destinationPath))
            {
                var backupPath = Path.Combine(
                    Path.GetDirectoryName(destinationPath) ?? string.Empty,
                    $"credentials.legacy-{DateTime.UtcNow:yyyyMMddHHmmss}.json");
                File.Move(sourcePath, backupPath);
                Debug.LogWarning($"Existing MyLocalization credentials were preserved at <{backupPath}>.");
            }
            else
            {
                File.Delete(sourcePath);
            }

            var sourceMetaPath = sourcePath + ".meta";
            if (File.Exists(sourceMetaPath))
                File.Delete(sourceMetaPath);

            CredentialFilePath = DefaultCredentialFilePath;
            Debug.Log("MyLocalization credentials were moved to UserSettings and will not be distributed with the project or included in builds.");
        }

        private static string ResolveLegacyCredentialPath(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) &&
                path.Replace('\\', '/').StartsWith("Resources/", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(Path.Combine(Application.dataPath, path));
            }

            return ResolveProjectPath(path);
        }

        private static bool FilesEqual(string firstPath, string secondPath)
        {
            var first = File.ReadAllBytes(firstPath);
            var second = File.ReadAllBytes(secondPath);
            if (first.Length != second.Length)
                return false;

            for (var i = 0; i < first.Length; i++)
                if (first[i] != second[i])
                    return false;

            return true;
        }

        [Serializable]
        private sealed class LegacyLocalizationData
        {
            public string _credentialFilePath;
            public bool _expandExternalSettings;
            public bool _logsEnabled;
            public LanguageCode _previewLanguageCode = LanguageCode.en;
        }
    }

    internal sealed class MyLocalizationSecretBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            var credentialPath = MyLocalizationEditorSettings.instance.ResolvedCredentialFilePath;
            if (File.Exists(credentialPath) && !MyLocalizationEditorSettings.IsSafeCredentialPath(credentialPath))
            {
                throw new BuildFailedException(
                    $"MyLocalization credentials are stored in a distributable project folder: {credentialPath}. " +
                    $"Move them to {MyLocalizationEditorSettings.DefaultCredentialFilePath}.");
            }

            var legacyCredentialPath = MyLocalizationEditorSettings.ResolveProjectPath(
                MyLocalizationEditorSettings.LegacyCredentialAssetPath);
            if (File.Exists(legacyCredentialPath))
            {
                throw new BuildFailedException(
                    $"Legacy MyLocalization credentials would be included in the build: {legacyCredentialPath}. " +
                    $"Move them to {MyLocalizationEditorSettings.DefaultCredentialFilePath}.");
            }
        }
    }
}
