namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using TMPro;
    using UnityEditor;
    using UnityEngine;

    [Serializable]
    internal sealed class LocalizationCharsetGroup
    {
        internal const string DefaultRequiredCharacters = "0123456789.,:;!?+-*/%()[]_";
        public string name;
        public string languageCodes;
        public string keys;
        public string requiredCharacters = DefaultRequiredCharacters;
        public string outputPath;
        public bool includeUnassignedLanguages;
        public UnityEngine.Object coverageFont;
        public TMP_FontAsset subtractFont;
    }

    [FilePath("ProjectSettings/MyLocalizationFonts.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class LocalizationFontSettings : ScriptableSingleton<LocalizationFontSettings>
    {
        [SerializeField] internal List<LocalizationCharsetGroup> groups = CreateDefaultGroups();
        [SerializeField] internal Font sourceFont;
        [SerializeField] internal TMP_FontAsset referenceFont;
        [SerializeField] internal string charsetPath = "LocalizationCharsets/Japanese.txt";
        [SerializeField] internal string outputPath = "Assets/Resources/LocalizationFonts/Japanese SDF.asset";
        [SerializeField] internal int pointSize;
        [SerializeField] internal int atlasWidth;
        [SerializeField] internal int atlasHeight;
        [SerializeField] internal int padding;
        [SerializeField] internal string language;
        [SerializeField] internal List<TMP_FontAsset> fallbackTargets = new();

        internal void SaveSettings() => Save(true);

        internal static List<LocalizationCharsetGroup> CreateDefaultGroups() => new()
        {
            Group("Latin", "en, es, de, fr, it, pt, tr", true),
            Group("Cyrillic", "ru"),
            Group("Japanese", "ja"),
            Group("Korean", "ko"),
            Group("ChineseSimplified", "zh_Hans"),
            Group("ChineseTraditional", "zh_Hant")
        };

        private static LocalizationCharsetGroup Group(string name, string languages, bool isDefault = false) => new()
        {
            name = name,
            languageCodes = languages,
            outputPath = $"LocalizationCharsets/{name}.txt",
            includeUnassignedLanguages = isDefault
        };
    }
}
