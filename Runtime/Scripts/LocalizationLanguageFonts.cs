namespace MLoc
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using MLoc.Data;
    using TMPro;
    using UnityEngine;

    internal sealed class LocalizationLanguageFonts : MonoBehaviour
    {
        private static LocalizationLanguageFonts _host;
        private static readonly Dictionary<TMP_FontAsset, List<TMP_FontAsset>> _originalTables = new();
        private static readonly Dictionary<TMP_FontAsset, List<TMP_FontAsset>> _added = new();
        private static readonly Dictionary<string, TMP_FontAsset> _loaded = new(StringComparer.Ordinal);
        private static LocalizationFontFallbackConfig _configuration;
        private static MyLocalization _localization;
        private Coroutine _unloadRoutine;
        private bool _unloadRequested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            Shutdown();
            var host = _host;
            _host = null;
            if (host != null) Destroy(host.gameObject);
        }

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

        private void OnDisable()
        {
            if (_host != this)
                return;
            Shutdown();
            _host = null;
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
            var removed = new HashSet<TMP_FontAsset>();
            foreach (var pair in desired)
            {
                var main = pair.Key;
                if (main == null)
                    continue;
                _added.TryGetValue(main, out var previous);
                if (!LanguageFontFallbackList.TryRebuild(main.fallbackFontAssetTable, previous, pair.Value, out var rebuilt))
                    continue;
                var staticFonts = LanguageFontFallbackList.Rebuild(main.fallbackFontAssetTable, previous, null);
                var next = pair.Value.Where(font => !staticFonts.Contains(font)).Distinct().ToList();
                foreach (var font in next) TMP_ResourceManager.AddFontAsset(font);
                if (previous != null) removed.UnionWith(previous.Where(font => !next.Contains(font)));
                if (!_originalTables.ContainsKey(main)) _originalTables.Add(main, main.fallbackFontAssetTable);
                main.fallbackFontAssetTable = rebuilt;
                if (next.Count > 0) _added[main] = next;
                else _added.Remove(main);
                changed.Add(main);
            }
            if (changed.Count == 0)
                return;
            foreach (var main in changed) ClearFallbackCache(main);
            foreach (var path in _loaded.Where(pair => !_added.Values.Any(fonts => fonts.Contains(pair.Value))).Select(pair => pair.Key).ToArray())
                _loaded.Remove(path);
            foreach (var font in removed)
            {
                // TMP also holds loaded fonts in a static resource lookup.
                if (font != null && !_added.Values.Any(fonts => fonts.Contains(font))) TMP_ResourceManager.RemoveFontAsset(font);
            }
            MarkActiveTextsDirty(changed);
            if (removed.Count > 0) RequestUnload();
        }

        private static void RequestUnload()
        {
            if (_host == null)
            {
                var host = new GameObject("MyLocalization Language Fonts") { hideFlags = HideFlags.HideAndDontSave };
                _host = host.AddComponent<LocalizationLanguageFonts>();
                DontDestroyOnLoad(host);
            }
            _host._unloadRequested = true;
            if (_host._unloadRoutine == null) _host._unloadRoutine = _host.StartCoroutine(_host.UnloadAfterRebuild());
        }

        private static void ClearFallbackCache(TMP_FontAsset font)
        {
            var lookup = font.characterLookupTable;
            foreach (var key in lookup.Where(pair => pair.Value == null || pair.Value.textAsset != font).Select(pair => pair.Key).ToArray())
                lookup.Remove(key);
        }

        private static void MarkActiveTextsDirty(HashSet<TMP_FontAsset> changed)
        {
            foreach (var text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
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

        private IEnumerator UnloadAfterRebuild()
        {
            while (_unloadRequested)
            {
                yield return new WaitForEndOfFrame();
                _unloadRequested = false;
                yield return Resources.UnloadUnusedAssets();
            }
            _unloadRoutine = null;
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
            if (_host != null)
            {
                if (_host._unloadRoutine != null) _host.StopCoroutine(_host._unloadRoutine);
                _host._unloadRoutine = null;
                _host._unloadRequested = false;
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
