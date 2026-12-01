namespace MLoc
{
    using System;
    using System.Collections.Generic;
    using TMPro;
    using UnityEngine;

    [Serializable]
    public sealed class LocalizationFontFallbackEntry
    {
        public TMP_FontAsset mainFont;
        public LanguageCode language;
        public string resourcePath;
    }

    public sealed class LocalizationFontFallbackConfig : ScriptableObject
    {
        public const string ResourcePath = "MyLocalization/LanguageFontFallbacks";
        [SerializeField] private List<LocalizationFontFallbackEntry> _entries = new();

        public IReadOnlyList<LocalizationFontFallbackEntry> Entries => _entries;

        public bool Register(TMP_FontAsset mainFont, LanguageCode language, string resourcePath)
        {
            if (mainFont == null || language == LanguageCode.xx || string.IsNullOrWhiteSpace(resourcePath))
                throw new ArgumentException("A main font, language and Resources path are required.");
            foreach (var entry in _entries)
            {
                if (entry.mainFont != mainFont || entry.language != language)
                    continue;
                if (entry.resourcePath == resourcePath)
                    return false;
                entry.resourcePath = resourcePath;
                return true;
            }
            _entries.Add(new LocalizationFontFallbackEntry { mainFont = mainFont, language = language, resourcePath = resourcePath });
            return true;
        }
    }
}
