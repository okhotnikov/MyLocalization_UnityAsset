namespace MLoc
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using MLoc.Data;
    using TMPro;
    using UnityEngine;

    public static class LanguageFontFallbackOrder
    {
        public static bool TryRebuild<T>(IEnumerable<T> current, IEnumerable<T> previouslyAdded, IEnumerable<T> active, out List<T> result) where T : class
        {
            var currentFonts = (current ?? Array.Empty<T>()).ToList();
            var previous = (previouslyAdded ?? Array.Empty<T>()).Where(font => font != null).ToArray();
            var rebuilt = LanguageFontFallbackList.Rebuild(currentFonts, previous, (active ?? Array.Empty<T>()).Concat(previous));
            result = null;
            if (currentFonts.SequenceEqual(rebuilt))
                return false;
            result = rebuilt;
            return true;
        }
    }

    internal static class LocalizationLanguageFonts
    {
        private static readonly Dictionary<TMP_FontAsset, List<TMP_FontAsset>> _originalTables = new();
        private static readonly Dictionary<TMP_FontAsset, List<TMP_FontAsset>> _added = new();
        private static readonly Dictionary<string, TMP_FontAsset> _loaded = new(StringComparer.Ordinal);
        private static LocalizationFontFallbackConfig _configuration;
        private static MyLocalization _localization;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => Shutdown();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            _configuration = Resources.Load<LocalizationFontFallbackConfig>(LocalizationFontFallbackConfig.ResourcePath);
            if (_configuration == null)
                return;
            MyLocalization.InstanceCreated += OnInstanceCreated;
            if (MyLocalization.TryGetInstance(out var localization)) OnInstanceCreated(localization);
        }

        private static void OnInstanceCreated(MyLocalization localization)
        {
            if (ReferenceEquals(_localization, localization))
                return;
            if (_localization != null)
            {
                _localization.OnDictionaryChanged -= OnDictionaryChanged;
                _localization.OnLanguageChanged -= OnDictionaryChanged;
            }
            _localization = localization;
            _localization.OnDictionaryChanged += OnDictionaryChanged;
            _localization.OnLanguageChanged += OnDictionaryChanged;
            if (_localization.IsLoaded) OnDictionaryChanged(_localization.ActiveDictionary);
        }

        private static void OnDictionaryChanged(MyLocalizationDictionary dictionary)
        {
            if (dictionary == null || _configuration == null)
                return;
            try
            {
                Apply(dictionary.LangCode);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Unable to apply localization font fallbacks: {exception.Message}");
            }
        }

        private static void Apply(LanguageCode language)
        {
            if (_added.Count == 0 && !_configuration.Entries.Any(entry => entry != null && entry.mainFont != null && entry.language == language && !string.IsNullOrWhiteSpace(entry.resourcePath)))
                return;
            var desired = new Dictionary<TMP_FontAsset, List<TMP_FontAsset>>();
            foreach (var entry in _configuration.Entries)
            {
                if (entry == null || entry.mainFont == null || entry.language != language || string.IsNullOrWhiteSpace(entry.resourcePath))
                    continue;
                if (!_loaded.TryGetValue(entry.resourcePath, out var fallback) || fallback == null)
                {
                    fallback = Resources.Load<TMP_FontAsset>(entry.resourcePath);
                    if (fallback == null)
                    {
                        Debug.LogWarning($"Localization fallback font was not found in Resources: {entry.resourcePath}.");
                        continue;
                    }
                    _loaded[entry.resourcePath] = fallback;
                }
                if (fallback == entry.mainFont)
                {
                    Debug.LogWarning("A localization font cannot be its own fallback.");
                    continue;
                }
                if (!desired.TryGetValue(entry.mainFont, out var fonts))
                {
                    fonts = new List<TMP_FontAsset>();
                    desired.Add(entry.mainFont, fonts);
                }
                fonts.Add(fallback);
            }
            if (desired.Count == 0 && _added.Count == 0)
                return;
            foreach (var main in _added.Keys)
            {
                if (!desired.ContainsKey(main)) desired.Add(main, new List<TMP_FontAsset>());
            }
            var changed = new HashSet<TMP_FontAsset>();
            foreach (var pair in desired)
            {
                var main = pair.Key;
                if (main == null)
                    continue;
                _added.TryGetValue(main, out var previous);
                if (!LanguageFontFallbackOrder.TryRebuild(main.fallbackFontAssetTable, previous, pair.Value, out var rebuilt))
                    continue;
                var staticFonts = (main.fallbackFontAssetTable ?? new List<TMP_FontAsset>()).Where(font => previous?.Contains(font) != true).ToList();
                var retained = rebuilt.Where(font => font != null && !staticFonts.Contains(font)).ToList();
                foreach (var font in retained) TMP_ResourceManager.AddFontAsset(font);
                if (!_originalTables.ContainsKey(main)) _originalTables.Add(main, main.fallbackFontAssetTable);
                main.fallbackFontAssetTable = rebuilt;
                _added[main] = retained;
                changed.Add(main);
            }
            if (changed.Count == 0)
                return;
            foreach (var main in changed) ClearFallbackCache(main);
            MarkActiveTextsDirty(changed);
        }

        private static void ClearFallbackCache(TMP_FontAsset font)
        {
            var lookup = font.characterLookupTable;
            foreach (var key in lookup.Where(pair => pair.Value == null || pair.Value.textAsset != font).Select(pair => pair.Key).ToArray())
                lookup.Remove(key);
        }

        private static void MarkActiveTextsDirty(HashSet<TMP_FontAsset> changed)
        {
            foreach (var text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!text.isActiveAndEnabled || !changed.Contains(text.font))
                    continue;
                try
                {
                    text.havePropertiesChanged = true;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Unable to mark localized text '{text.name}' for rebuild: {exception.Message}");
                }
            }
        }

        private static void Shutdown()
        {
            MyLocalization.InstanceCreated -= OnInstanceCreated;
            if (_localization != null)
            {
                _localization.OnDictionaryChanged -= OnDictionaryChanged;
                _localization.OnLanguageChanged -= OnDictionaryChanged;
                _localization = null;
            }
            var changed = new HashSet<TMP_FontAsset>();
            foreach (var pair in _originalTables)
            {
                if (pair.Key == null || ReferenceEquals(pair.Key.fallbackFontAssetTable, pair.Value))
                    continue;
                pair.Key.fallbackFontAssetTable = pair.Value;
                ClearFallbackCache(pair.Key);
                changed.Add(pair.Key);
            }
            foreach (var font in _added.Values.SelectMany(fonts => fonts).Distinct())
            {
                if (font != null) TMP_ResourceManager.RemoveFontAsset(font);
            }
            _originalTables.Clear();
            _added.Clear();
            _loaded.Clear();
            _configuration = null;
            if (changed.Count > 0) MarkActiveTextsDirty(changed);
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterEditorCleanup()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) Shutdown();
        }
#endif
    }
}
