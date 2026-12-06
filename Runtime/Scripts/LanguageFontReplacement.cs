namespace MLoc
{
    using System;
    using System.Collections.Generic;
    using TMPro;
    using UnityEngine;

    public static class LanguageFontReplacement
    {
        private static readonly Dictionary<string, TMP_FontAsset> _fonts = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, Material> _materials = new(StringComparer.Ordinal);
        private static readonly HashSet<string> _warnedPaths = new(StringComparer.Ordinal);
        private static readonly HashSet<Material> _warnedMaterials = new();
        private static readonly HashSet<TMP_FontAsset> _replacementFonts = new();
        private static readonly Dictionary<(TMP_FontAsset, LanguageCode), TMP_FontAsset> _textFonts = new();
        private static readonly Dictionary<TMP_FontAsset, TMP_FontAsset> _textFontSources = new();

        internal static bool HasLoadedReplacements => _replacementFonts.Count > 0;
        internal static bool IsLoadedReplacement(TMP_FontAsset font) => font != null && _replacementFonts.Contains(font);

        public static LanguageCode GetTextLanguage(IReadOnlyList<SupportedLanguage> languages, LanguageCode activeLanguage, string content)
        {
            if (languages == null || string.IsNullOrEmpty(content))
                return LanguageCode.xx;
            foreach (var language in languages)
            {
                if (language.Code != activeLanguage && string.Equals(language.NativeName, content, StringComparison.Ordinal))
                    return language.Code;
            }
            return LanguageCode.xx;
        }

        public static bool TryResolve(LocalizationFontFallbackConfig config, LanguageCode language, TMP_FontAsset font, Material material, out TMP_FontAsset targetFont, out Material targetMaterial)
        {
            targetFont = font;
            targetMaterial = material;
            if (config == null || font == null || _textFontSources.ContainsKey(font))
                return false;
            TMP_FontAsset main = null;
            LocalizationFontReplacementEntry source = null;
            foreach (var entry in config.Replacements)
            {
                if (entry == null || entry.mainFont == null)
                    continue;
                if (entry.mainFont == font)
                {
                    main = font;
                    source = null;
                    break;
                }
                // Reverse lookup uses only cached assets to avoid loading other languages.
                if (_fonts.TryGetValue(entry.resourcePath ?? "", out var loaded) && loaded == font)
                {
                    main = entry.mainFont;
                    source = entry;
                }
            }
            if (main == null)
                return false;
            LocalizationFontReplacementEntry destination = null;
            foreach (var entry in config.Replacements)
            {
                if (entry != null && entry.mainFont == main && entry.language == language)
                {
                    destination = entry;
                    break;
                }
            }
            if (source == null && destination == null)
                return false;
            targetFont = destination == null ? main : Load(destination.resourcePath, _fonts);
            if (targetFont == null)
            {
                targetFont = main;
                destination = null;
            }
            else if (destination != null)
            {
                _replacementFonts.Add(targetFont);
            }
            var mainMaterial = GetMainMaterial(source, main, font, material);
            if (source != null && source == destination && mainMaterial == null && UsesAtlas(material, font))
                return false;
            targetMaterial = null;
            if (mainMaterial != null && mainMaterial != main.material)
            {
                if (destination == null)
                {
                    targetMaterial = mainMaterial;
                }
                else
                {
                    var pair = FindMaterial(destination, mainMaterial);
                    if (pair != null)
                    {
                        targetMaterial = Load(pair.resourcePath, _materials);
                        if (targetMaterial == null)
                        {
                            targetFont = main;
                            targetMaterial = mainMaterial;
                        }
                    }
                    else
                    {
                        WarnUnpairedMaterial(material, font, language, targetFont);
                    }
                }
            }
            else if (material != null && material != font.material && mainMaterial == null)
            {
                WarnUnpairedMaterial(material, font, language, targetFont);
            }
            if (targetFont != font || (targetMaterial != null ? targetMaterial : targetFont.material) != (material != null ? material : font.material))
                return true;
            targetMaterial = material;
            return false;
        }

        public static bool Apply(LocalizationFontFallbackConfig config, LanguageCode language, TMP_Text text)
        {
            if (text == null || !text.gameObject.scene.IsValid() || !TryResolve(config, language, text.font, text.fontSharedMaterial, out var font, out var material))
                return false;
            if (text.font != font) text.font = font;
            var sharedMaterial = material != null ? material : font.material;
            if (text.fontSharedMaterial != sharedMaterial) text.fontSharedMaterial = sharedMaterial;
            return true;
        }

        public static TMP_FontAsset GetSourceFont(TMP_FontAsset font) => font != null && _textFontSources.TryGetValue(font, out var source) ? source : font;

        public static bool TryResolve(LocalizationFontFallbackConfig config, LanguageCode language, LanguageCode textLanguage, TMP_FontAsset font, Material material, out TMP_FontAsset targetFont, out Material targetMaterial)
        {
            targetFont = font;
            targetMaterial = material;
            if (config == null || font == null)
                return false;
            var source = GetSourceFont(font);
            TryResolve(config, language, source, material, out targetFont, out targetMaterial);
            if (textLanguage != LanguageCode.xx && textLanguage != language)
                targetFont = GetTextLanguageFont(config, GetMainFont(config, source), textLanguage, targetFont);
            if (targetFont != font || (targetMaterial != null ? targetMaterial : targetFont.material) != (material != null ? material : font.material))
                return true;
            targetMaterial = material;
            return false;
        }

        public static bool Apply(LocalizationFontFallbackConfig config, LanguageCode language, LanguageCode textLanguage, TMP_Text text)
        {
            if (text == null || !text.gameObject.scene.IsValid() || !TryResolve(config, language, textLanguage, text.font, text.fontSharedMaterial, out var font, out var material))
                return false;
            if (text.font != font) text.font = font;
            var sharedMaterial = material != null ? material : font.material;
            if (text.fontSharedMaterial != sharedMaterial) text.fontSharedMaterial = sharedMaterial;
            return true;
        }

        public static void ApplyTextLanguages(LocalizationFontFallbackConfig config, IReadOnlyList<SupportedLanguage> languages, LanguageCode language, IEnumerable<TMP_Text> texts)
        {
            if (texts == null)
                return;
            foreach (var text in texts)
            {
                if (text != null) Apply(config, language, GetTextLanguage(languages, language, text.text), text);
            }
        }

        private static TMP_FontAsset GetMainFont(LocalizationFontFallbackConfig config, TMP_FontAsset source)
        {
            var main = source;
            foreach (var entry in config.Replacements)
            {
                if (entry == null || entry.mainFont == null)
                    continue;
                if (entry.mainFont == source)
                    return source;
                if (_fonts.TryGetValue(entry.resourcePath ?? "", out var loaded) && loaded == source)
                    main = entry.mainFont;
            }
            return main;
        }

        private static TMP_FontAsset GetTextLanguageFont(LocalizationFontFallbackConfig config, TMP_FontAsset main, LanguageCode language, TMP_FontAsset target)
        {
            if (_textFonts.TryGetValue((target, language), out var cached))
                return cached;
            var fallbacks = new List<TMP_FontAsset>();
            foreach (var entry in config.TextLanguageFallbacks)
            {
                if (entry == null || entry.mainFont != main || entry.language != language || string.IsNullOrWhiteSpace(entry.resourcePath))
                    continue;
                var fallback = Load(entry.resourcePath, _fonts);
                if (fallback != null && fallback != target && !fallbacks.Contains(fallback))
                    fallbacks.Add(fallback);
            }
            if (fallbacks.Count == 0)
                return target;
            var font = UnityEngine.Object.Instantiate(target);
            font.hideFlags = HideFlags.HideAndDontSave;
            font.name = $"{target.name} [{language}]";
            font.fallbackFontAssetTable = fallbacks;
            font.ReadFontAssetDefinition();
            _textFonts.Add((target, language), font);
            _textFontSources.Add(font, target);
            return font;
        }

        public static IReadOnlyList<TMP_FontAsset> GetLanguageFallbacks(LocalizationFontFallbackConfig config, LanguageCode language, TMP_FontAsset font)
        {
            if (config == null || font == null)
                return Array.Empty<TMP_FontAsset>();
            List<TMP_FontAsset> result = null;
            foreach (var entry in config.Entries)
            {
                if (entry == null || entry.mainFont != font || entry.language != language || string.IsNullOrWhiteSpace(entry.resourcePath))
                    continue;
                var fallback = Load(entry.resourcePath, _fonts);
                if (fallback == null)
                    continue;
                if (fallback == font)
                {
                    Debug.LogWarning("A localization font cannot be its own fallback.");
                    continue;
                }
                result ??= new List<TMP_FontAsset>();
                result.Add(fallback);
            }
            return result == null ? Array.Empty<TMP_FontAsset>() : result;
        }

        private static Material GetMainMaterial(LocalizationFontReplacementEntry source, TMP_FontAsset main, TMP_FontAsset font, Material material)
        {
            if (material == null || material == font.material)
                return null;
            if (source == null)
                return material;
            if (source.materials != null)
            {
                foreach (var pair in source.materials)
                {
                    if (pair != null && (pair.mainMaterial == material || (_materials.TryGetValue(pair.resourcePath ?? "", out var loaded) && loaded == material)))
                        return pair.mainMaterial;
                }
            }
            return UsesAtlas(material, main) ? material : null;
        }

        private static LocalizationMaterialReplacement FindMaterial(LocalizationFontReplacementEntry entry, Material material)
        {
            if (entry.materials != null)
            {
                foreach (var pair in entry.materials)
                {
                    if (pair != null && pair.mainMaterial == material) return pair;
                }
            }
            return null;
        }

        private static bool UsesAtlas(Material material, TMP_FontAsset font) => material != null && font.material != null && material.mainTexture != null && material.mainTexture == font.material.mainTexture;

        private static void WarnUnpairedMaterial(Material material, TMP_FontAsset font, LanguageCode language, TMP_FontAsset target)
        {
            if (UsesAtlas(material, font) && _warnedMaterials.Add(material))
                Debug.LogWarning($"Material '{material.name}' of font '{font.name}' has no replacement for {language}; the default material of '{target.name}' is used.");
        }

        private static T Load<T>(string path, Dictionary<string, T> cache) where T : UnityEngine.Object
        {
            path ??= "";
            if (cache.TryGetValue(path, out var asset))
                return asset;
            asset = string.IsNullOrWhiteSpace(path) ? null : Resources.Load<T>(path);
            cache.Add(path, asset);
            if (asset == null && _warnedPaths.Add(path))
                Debug.LogWarning($"Localization resource was not found or has the wrong type: {path} ({typeof(T).Name}).");
            return asset;
        }

        internal static void ResetState()
        {
            foreach (var font in _textFonts.Values)
            {
                if (font == null)
                    continue;
                // TMP destroys owned resources on teardown; these resources belong to the source asset.
                font.atlasTextures = null;
                font.material = null;
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(font);
                else
                    UnityEngine.Object.DestroyImmediate(font);
            }
            _textFonts.Clear();
            _textFontSources.Clear();
            _fonts.Clear();
            _materials.Clear();
            _warnedPaths.Clear();
            _warnedMaterials.Clear();
            _replacementFonts.Clear();
        }
    }
}
