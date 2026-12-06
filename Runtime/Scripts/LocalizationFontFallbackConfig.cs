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

    [Serializable]
    public sealed class LocalizationMaterialReplacement
    {
        public Material mainMaterial;
        public string resourcePath;
    }

    [Serializable]
    public sealed class LocalizationFontReplacementEntry
    {
        public TMP_FontAsset mainFont;
        public LanguageCode language;
        public string resourcePath;
        public List<LocalizationMaterialReplacement> materials = new();
    }

    public sealed class LocalizationFontFallbackConfig : ScriptableObject
    {
        public const string ResourcePath = "MyLocalization/LanguageFontFallbacks";
        [SerializeField] private List<LocalizationFontFallbackEntry> _entries = new();
        [SerializeField] private List<LocalizationFontReplacementEntry> _replacements = new();
        [SerializeField] private List<LocalizationFontFallbackEntry> _textLanguageFallbacks = new();

        public IReadOnlyList<LocalizationFontFallbackEntry> Entries => _entries;
        public IReadOnlyList<LocalizationFontReplacementEntry> Replacements => _replacements;
        public IReadOnlyList<LocalizationFontFallbackEntry> TextLanguageFallbacks => _textLanguageFallbacks;

        public bool RegisterTextLanguageFallback(TMP_FontAsset mainFont, LanguageCode language, string resourcePath)
        {
            if (mainFont == null || language == LanguageCode.xx || string.IsNullOrWhiteSpace(resourcePath))
                throw new ArgumentException("A main font, language and Resources path are required.");
            foreach (var entry in _textLanguageFallbacks)
            {
                if (entry == null || entry.mainFont != mainFont || entry.language != language)
                    continue;
                if (entry.resourcePath == resourcePath)
                    return false;
                entry.resourcePath = resourcePath;
                return true;
            }
            _textLanguageFallbacks.Add(new LocalizationFontFallbackEntry { mainFont = mainFont, language = language, resourcePath = resourcePath });
            return true;
        }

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

        public bool RegisterReplacement(TMP_FontAsset mainFont, LanguageCode language, string resourcePath)
        {
            if (mainFont == null || language == LanguageCode.xx || string.IsNullOrWhiteSpace(resourcePath))
                throw new ArgumentException("A main font, language and Resources path are required.");
            foreach (var entry in _replacements)
            {
                if (entry == null || entry.mainFont != mainFont || entry.language != language)
                    continue;
                if (entry.resourcePath == resourcePath)
                    return false;
                entry.resourcePath = resourcePath;
                return true;
            }
            _replacements.Add(new LocalizationFontReplacementEntry { mainFont = mainFont, language = language, resourcePath = resourcePath });
            return true;
        }

        public bool RegisterMaterialReplacement(TMP_FontAsset mainFont, LanguageCode language, Material mainMaterial, string resourcePath)
        {
            if (mainFont == null || language == LanguageCode.xx || mainMaterial == null || string.IsNullOrWhiteSpace(resourcePath))
                throw new ArgumentException("A main font, language, main material and Resources path are required.");
            foreach (var entry in _replacements)
            {
                if (entry == null || entry.mainFont != mainFont || entry.language != language)
                    continue;
                entry.materials ??= new List<LocalizationMaterialReplacement>();
                foreach (var pair in entry.materials)
                {
                    if (pair == null || pair.mainMaterial != mainMaterial)
                        continue;
                    if (pair.resourcePath == resourcePath)
                        return false;
                    pair.resourcePath = resourcePath;
                    return true;
                }
                entry.materials.Add(new LocalizationMaterialReplacement { mainMaterial = mainMaterial, resourcePath = resourcePath });
                return true;
            }
            throw new InvalidOperationException("Register the font replacement before its material replacements.");
        }
    }
}
