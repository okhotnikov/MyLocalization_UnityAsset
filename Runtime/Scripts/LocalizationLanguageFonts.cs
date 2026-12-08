namespace MLoc
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using MLoc.Data;
    using TMPro;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.UI;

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
        private static readonly HashSet<TMP_FontAsset> _replacementMains = new();
        private static readonly TMP_Text[] _pendingTexts = new TMP_Text[256];
        private static LocalizationFontFallbackConfig _configuration;
        private static MyLocalization _localization;
        private static LanguageCode _language;
        private static bool _hasLanguage;
        private static bool _hasActiveReplacements;
        private static bool _rescanTexts;
        private static int _pendingCount;
        private static TMP_Text _rebuildingText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => Shutdown();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            _configuration = Resources.Load<LocalizationFontFallbackConfig>(LocalizationFontFallbackConfig.ResourcePath);
            if (_configuration == null)
                return;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            Canvas.preWillRenderCanvases += PrepareRenderCallback;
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
                _language = dictionary.LangCode;
                _hasLanguage = true;
                _replacementMains.Clear();
                _hasActiveReplacements = false;
                foreach (var entry in _configuration.Replacements)
                {
                    if (entry == null || entry.mainFont == null)
                        continue;
                    _replacementMains.Add(entry.mainFont);
                    if (entry.language == _language) _hasActiveReplacements = true;
                }
                if (CanReplaceTexts()) ReplaceAllTexts(false);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Unable to apply localization fonts: {exception.Message}");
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
                if (desired.ContainsKey(entry.mainFont))
                    continue;
                desired.Add(entry.mainFont, LanguageFontReplacement.GetLanguageFallbacks(_configuration, language, entry.mainFont).ToList());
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

        private static bool CanReplaceTexts() => Application.isPlaying && _hasLanguage && _configuration != null && (_hasActiveReplacements || LanguageFontReplacement.HasLoadedReplacements);

        private static bool CanReplaceText(TMP_Text text)
        {
            if (text == null || !text.gameObject.scene.IsValid())
                return false;
#if UNITY_EDITOR
            var scene = text.gameObject.scene;
            if (UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(scene))
                return false;
            var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.scene == scene)
                return false;
#endif
            return true;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!CanReplaceTexts())
                return;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var text in root.GetComponentsInChildren<TMP_Text>(true)) ReplaceText(text, false);
            }
        }

        private static void ReplaceAllTexts(bool rebuild)
        {
            foreach (var text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                ReplaceText(text, rebuild);
        }

        private static void PrepareRenderCallback()
        {
            if (!CanReplaceTexts())
                return;
            foreach (var text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!CanReplaceText(text) || !text.isActiveAndEnabled)
                    continue;
                // Subscribe after CanvasUpdateRegistry.PerformUpdate and TMP_UpdateManager.DoRebuilds.
                // Registering this text also adds one Prelayout pass, which can update autoSizeTextContainer sizeDelta.
                _ = CanvasUpdateRegistry.instance;
                TMP_UpdateManager.RegisterTextElementForLayoutRebuild(text);
                Canvas.willRenderCanvases += ProcessPendingTexts;
                Canvas.preWillRenderCanvases -= PrepareRenderCallback;
                break;
            }
        }

        private static void OnTextChanged(UnityEngine.Object changed)
        {
            if (!CanReplaceTexts() || changed is not TMP_Text text || text == _rebuildingText || !CanReplaceText(text))
                return;
            var font = text.font;
            if (font == null || (!_replacementMains.Contains(font) && !LanguageFontReplacement.IsLoadedReplacement(font)))
                return;
            // Overflow is handled by a scene scan outside the TMP rebuild without allocating in this callback.
            if (_pendingCount == _pendingTexts.Length)
                _rescanTexts = true;
            else
                _pendingTexts[_pendingCount++] = text;
        }

        private static void ProcessPendingTexts()
        {
            if (!CanReplaceTexts())
                return;
            do
            {
                for (var index = 0; index < _pendingCount; index++)
                {
                    var text = _pendingTexts[index];
                    _pendingTexts[index] = null;
                    ReplaceText(text, true);
                }
                _pendingCount = 0;
                if (!_rescanTexts)
                    break;
                _rescanTexts = false;
                ReplaceAllTexts(true);
            } while (_pendingCount > 0 || _rescanTexts);
        }

        private static void ReplaceText(TMP_Text text, bool rebuild)
        {
            if (!CanReplaceText(text))
                return;
            try
            {
                if (!LanguageFontReplacement.Apply(_configuration, _language, text) || !rebuild || !text.isActiveAndEnabled)
                    return;
                _rebuildingText = text;
                if (text is TextMeshProUGUI uiText)
                    uiText.Rebuild(CanvasUpdate.PreRender);
                else
                    text.ForceMeshUpdate();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Unable to replace localized text '{text.name}': {exception.Message}");
            }
            finally
            {
                _rebuildingText = null;
            }
        }

        private static void Shutdown()
        {
            MyLocalization.InstanceCreated -= OnInstanceCreated;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            Canvas.preWillRenderCanvases -= PrepareRenderCallback;
            Canvas.willRenderCanvases -= ProcessPendingTexts;
            if (_localization != null)
            {
                _localization.OnDictionaryChanged -= OnDictionaryChanged;
                _localization.OnLanguageChanged -= OnDictionaryChanged;
                _localization = null;
            }
            // Apply also accepts texts in preview scenes and Prefab Stage, including hidden objects.
            foreach (var text in Resources.FindObjectsOfTypeAll<TMP_Text>())
            {
                if (text == null || !text.gameObject.scene.IsValid())
                    continue;
                try
                {
                    var source = LanguageFontReplacement.GetSourceFont(text.font);
                    if (text.font != source) text.font = source;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Unable to restore localized text '{text.name}': {exception.Message}");
                }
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
            LanguageFontReplacement.ResetState();
            _replacementMains.Clear();
            Array.Clear(_pendingTexts, 0, _pendingTexts.Length);
            _pendingCount = 0;
            _rescanTexts = false;
            _rebuildingText = null;
            _hasActiveReplacements = false;
            _hasLanguage = false;
            _language = LanguageCode.xx;
            _configuration = null;
            if (changed.Count > 0) MarkActiveTextsDirty(changed);
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterEditorCleanup()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
            // Restores the font assets if the Editor closes in Play Mode before EnteredEditMode arrives.
            UnityEditor.EditorApplication.quitting -= Shutdown;
            UnityEditor.EditorApplication.quitting += Shutdown;
        }

        // ExitingPlayMode still renders one frame of the play mode scene, and restored fonts would draw its CJK text as missing glyphs.
        private static void OnPlayModeChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode) Shutdown();
        }
#endif
    }
}
