#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MyLocalization.Editor")]
#endif

namespace MLoc
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text;
    using System.Text.RegularExpressions;
    using MLoc.Data;
    using MLoc.Utils;
    using Newtonsoft.Json.Linq;
    using UnityEngine;

    public partial class MyLocalization
    {
        private static MyLocalization CreateEmptyLocalization()
        {
            var config = new MyLocalization();
            config.InitByDefault();
            return config;
        }

        private string GetTranslationValueRecursive(LanguageCode langCode, string key, JObject dict, HashSet<string> visitedKeys)
        {
            if (!visitedKeys.Add(key))
            {
                Debug.LogError($"Cyclic localization reference detected for key <{key}>.");
                return $"#{key}#";
            }

            if (dict[key] is not JObject valueObject)
            {
                Debug.LogWarning($"Localization key <{key}> must contain an object with language values.");
                return $"#{key}#";
            }

            var englishValue = ReadTranslation(valueObject, LanguageCode.en);
            if (!string.IsNullOrEmpty(englishValue) && englishValue.StartsWith("$", StringComparison.Ordinal))
            {
                var nestedKey = englishValue.Substring(1);
                if (string.IsNullOrWhiteSpace(nestedKey) || dict[nestedKey] == null)
                {
                    Debug.LogWarning($"Localization reference <{key}> points to missing key <{nestedKey}>.");
                    return $"#{key}#";
                }

                return GetTranslationValueRecursive(langCode, nestedKey, dict, visitedKeys);
            }

            var localizedValue = langCode == LanguageCode.en ? englishValue : ReadTranslation(valueObject, langCode);
            if (!string.IsNullOrEmpty(localizedValue))
                return localizedValue;

            if (langCode != LanguageCode.en && !string.IsNullOrEmpty(englishValue))
            {
                Debug.LogWarning($"Missing {langCode} translation for key <{key}>. English fallback is used.");
                return englishValue;
            }

            Debug.LogWarning($"Missing {langCode} translation, key <{key}>");
            return $"#{key}#";
        }

        internal static string ReadTranslation(JObject row, LanguageCode language)
        {
            // Prefer canonical spellings and existing aliases before accepting normalized headers.
            foreach (var key in Settings.GetDictionaryLanguageKeys(language))
            {
                if (TryGetTranslationValueExact(row, key, out var value) && !string.IsNullOrEmpty(value))
                    return value;
            }

            foreach (var column in row.Properties())
            {
                if (Settings.TryParseLanguageCode(column.Name, out var parsed) && parsed == language &&
                    TryGetTranslationValueExact(row, column.Name, out var value) && !string.IsNullOrEmpty(value))
                    return value;
            }

            return null;
        }

#if UNITY_EDITOR
        // Inspecting every key must not emit a warning for every fallback in the preview language.
        internal string GetInspectorText(MyTranslatePair pair)
        {
            var content = GetLocalizationContent(_dictionarySource);
            if (Application.isPlaying || PreviewLanguageCode == ActiveDictionaryLangCode || content == null)
                return pair.LocalizedText;

            return ResolveTranslationForApply(PreviewLanguageCode, pair.LocalizedTag, content,
                new HashSet<string>(StringComparer.Ordinal), new List<string>(), new List<string>());
        }
#endif

        private static bool TryGetTranslationValueExact(JObject valueObject, string code, out string value)
        {
            var translationToken = valueObject[code];
            if (translationToken == null || translationToken.Type == JTokenType.Null)
            {
                value = null;
                return false;
            }

            value = translationToken.Type == JTokenType.String
                ? translationToken.Value<string>()
                : translationToken is JValue primitiveValue
                    ? Convert.ToString(primitiveValue.Value, CultureInfo.InvariantCulture)
                    : translationToken.ToString();
            return true;
        }

        private object ParseOperand(string operand, params (string key, object value)[] args)
        {
            if (operand.EndsWith("%"))
                operand = operand.Remove(operand.Length - 1);

            if (double.TryParse(operand, NumberStyles.Float, CultureInfo.InvariantCulture, out var constant))
                return constant;

            foreach (var arg in args)
                if (operand.Equals(arg.key))
                    return arg.value;

            throw new ArgumentException($"Localization: incorrect operand {operand}");
        }

        private object ParseOperand(string operand, params ReplaceNumberParamsArg[] args)
        {
            if (operand.EndsWith("%"))
                operand = operand.Remove(operand.Length - 1);

            if (double.TryParse(operand, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
                return result;

            for (var i = 0; i < args.Length; i++)
            {
                var t = args[i];
                if (operand.Equals(t.key))
                    return t.value;
            }

            throw new ArgumentException("Localization: incorrect operand " + operand);
        }

        public void Sync()
        {
            _initializationAttempted = true;
            _isLoaded = false;
            _isSynced = false;
            var dictionaryJObject = LoadDictionaryJson();
            if (dictionaryJObject == null)
            {
                Debug.LogWarning("Dictionary is null.");
                return;
            }

            var names = ReadLanguageNamesInDictionary(dictionaryJObject);
            if (names.Count == 0)
            {
                Debug.LogWarning("No supported languages were found in the dictionary.");
                return;
            }

            ApplyLangCodes(names);
#if UNITY_EDITOR
            if (!Application.isPlaying)
                _dictionarySource = dictionaryJObject;
#endif

            var activeLangCode = ActiveDictionaryLangCode;
            if (activeLangCode == LanguageCode.xx || !names.ContainsKey(activeLangCode))
                activeLangCode = GetFallbackLanguageCode(names.Keys);

            if (!TryApplyDictionary(dictionaryJObject, activeLangCode))
                return;

            _isSynced = true;
            _isLoaded = true;
            NotifyDictionaryChanged(_dictionary);
        }

        public void ForceReload()
        {
#if UNITY_EDITOR
            _dictionarySource = null;
            _initializationAttempted = false;
            _isSynced = false;
            Sync();
#endif
        }

        public void Save()
        {
#if UNITY_EDITOR
            Debug.LogWarning("MyLocalization runtime state is derived from the dictionary and is no longer saved. Editor settings are saved separately in UserSettings.");
#else
            Debug.LogWarning("MyLocalization runtime state is not persisted.");
#endif
        }

        public void NotifyDictionaryChanged(MyLocalizationDictionary dictionary)
        {
            NotifySubscribers(OnDictionaryChanged, dictionary);
        }

        public bool RefreshLocalization()
        {
            if (!_isSynced || _dictionary == null)
                return false;

            NotifyDictionaryChanged(_dictionary);
            return true;
        }

        private void NotifyLanguageChanged(MyLocalizationDictionary dictionary)
        {
            NotifySubscribers(OnLanguageChanged, dictionary);
        }

        private void NotifyPreviewLanguageChanged(LanguageCode languageCode)
        {
            var subscribers = OnPreviewLanguageChanged;
            if (subscribers == null)
                return;

            foreach (Action<LanguageCode> subscriber in subscribers.GetInvocationList())
            {
                try
                {
                    subscriber(languageCode);
                }
                catch (Exception exception)
                {
                    ReportSubscriberException(exception);
                }
            }
        }

        private static void NotifySubscribers(Action<MyLocalizationDictionary> subscribers, MyLocalizationDictionary dictionary)
        {
            if (subscribers == null)
                return;

            foreach (Action<MyLocalizationDictionary> subscriber in subscribers.GetInvocationList())
            {
                try
                {
                    subscriber(dictionary);
                }
                catch (Exception exception)
                {
                    ReportSubscriberException(exception);
                }
            }
        }

        private static void ReportSubscriberException(Exception exception)
        {
            var reporter = SubscriberExceptionReporter;
            try
            {
                if (reporter != null)
                    reporter(exception);
                else
                    Debug.LogError(exception);
            }
            catch (Exception reportingException)
            {
                Debug.LogError(exception);
                Debug.LogError($"Unable to report localization subscriber exception: {reportingException}");
            }
        }

        public void ApplyDictionary(JObject dictionaryJObject)
        {
            if (dictionaryJObject == null)
                throw new ArgumentNullException(nameof(dictionaryJObject));

            var requestedLanguage = ActiveDictionaryLangCode;
            if (TryApplyPreparedDictionary(
                    dictionaryJObject,
                    requestedLanguage,
                    false,
                    true,
                    out var result))
                return;

            foreach (var error in result.Errors)
                Debug.LogError($"Unable to apply localization dictionary: {error}");
        }

        public bool TryApplyDictionary(
            byte[] dictionaryBytes,
            LanguageCode languageCode,
            out LocalizationApplyResult result)
        {
            if (dictionaryBytes == null || dictionaryBytes.Length == 0)
            {
                result = CreateFailedApplyResult(languageCode, "Localization dictionary is empty.");
                return false;
            }

            return TryApplyDictionary(Encoding.UTF8.GetString(dictionaryBytes), languageCode, out result);
        }

        public bool TryApplyDictionary(
            byte[] dictionaryBytes,
            out LocalizationApplyResult result)
        {
            var languageCode = ActiveDictionaryLangCode;
            if (dictionaryBytes == null || dictionaryBytes.Length == 0)
            {
                result = CreateFailedApplyResult(languageCode, "Localization dictionary is empty.");
                return false;
            }

            return TryApplyDownloadedDictionary(
                Encoding.UTF8.GetString(dictionaryBytes),
                languageCode,
                false,
                out result);
        }

        public bool TryApplyDictionary(
            string dictionaryJson,
            LanguageCode languageCode,
            out LocalizationApplyResult result) =>
            TryApplyDownloadedDictionary(dictionaryJson, languageCode, true, out result);

        public bool TryApplyDictionary(
            string dictionaryJson,
            out LocalizationApplyResult result) =>
            TryApplyDownloadedDictionary(dictionaryJson, ActiveDictionaryLangCode, false, out result);

        private bool TryApplyDownloadedDictionary(
            string dictionaryJson,
            LanguageCode requestedLanguage,
            bool requireRequestedLanguage,
            out LocalizationApplyResult result)
        {
            if (string.IsNullOrWhiteSpace(dictionaryJson))
            {
                result = CreateFailedApplyResult(requestedLanguage, "Localization dictionary is empty.");
                return false;
            }

            JObject dictionaryJObject;
            try
            {
                dictionaryJObject = JsonUtils.ParseDictionary(dictionaryJson);
            }
            catch (Exception exception)
            {
                result = CreateFailedApplyResult(
                    requestedLanguage,
                    $"Localization dictionary contains invalid JSON: {exception.Message}");
                return false;
            }

            return TryApplyPreparedDictionary(
                dictionaryJObject,
                requestedLanguage,
                requireRequestedLanguage,
                true,
                out result);
        }

        private bool TryApplyPreparedDictionary(
            JObject dictionaryJObject,
            LanguageCode requestedLanguage,
            bool requireRequestedLanguage,
            bool retainSource,
            out LocalizationApplyResult result)
        {
            var errors = new List<string>();
            var warnings = new List<string>();
            var dictionaryContent = GetLocalizationContent(dictionaryJObject);
            var languageNames = dictionaryContent == null
                ? new Dictionary<LanguageCode, string>()
                : ReadLanguageNamesForApply(dictionaryContent, errors, warnings);
            if (dictionaryContent == null)
                AddUnique(errors, $"Localization root must contain object properties <{Settings.MetadataKey}> and <{Settings.LocalizationKey}>.");

            var languageCode = requestedLanguage;
            if (languageCode == LanguageCode.xx || !languageNames.ContainsKey(languageCode))
            {
                if (requireRequestedLanguage)
                {
                    AddUnique(errors, $"Language <{requestedLanguage}> is not present in language.name.");
                }
                else if (languageNames.Count > 0)
                {
                    languageCode = GetFallbackLanguageCode(languageNames.Keys);
                }
            }

            var dictionary = new MyLocalizationDictionary(languageCode);
            var runtimeDictionary = new Dictionary<string, string>();
            var localizationLinks = new List<MyLocalizationLink>();

            if (dictionaryContent != null && !dictionaryContent.Properties().Any())
                AddUnique(errors, "Localization dictionary has no entries.");

            if (errors.Count == 0)
            {
                foreach (var token in dictionaryContent)
                {
                    if (token.Value is not JObject)
                    {
                        AddUnique(errors, $"Localization key <{token.Key}> must contain a language object.");
                        continue;
                    }

                    var translation = ResolveTranslationForApply(
                        languageCode,
                        token.Key,
                        dictionaryContent,
                        new HashSet<string>(StringComparer.Ordinal),
                        errors,
                        warnings);

                    dictionary.AddTranslatePair(new MyTranslatePair(token.Key, translation));
                    runtimeDictionary[token.Key] = translation;
                    localizationLinks.Add(new MyLocalizationLink(token.Key));
                }
            }

            if (runtimeDictionary.Count == 0)
                AddUnique(errors, "Localization dictionary has no valid translation entries.");

            if (errors.Count > 0)
            {
                result = new LocalizationApplyResult(
                    false,
                    requestedLanguage,
                    LanguageCode.xx,
                    0,
                    errors,
                    warnings);
                return false;
            }

            var supportedLanguages = languageNames
                .Where(pair => pair.Key != LanguageCode.xx)
                .OrderBy(pair => Settings.GetLanguageCodeString(pair.Key), StringComparer.Ordinal)
                .Select(pair => new SupportedLanguage(pair.Key, pair.Value))
                .ToList();

            _dictionary = dictionary;
            _runtimeDictionary = runtimeDictionary;
            _runtimeLangCode = languageCode;
            _localizationLinks = localizationLinks;
            _supportedLanguages = supportedLanguages;
            _dictionaryLangCodes = supportedLanguages.Select(language => language.Code).ToList();
            _dictionarySource = retainSource ? dictionaryJObject : null;
            _isSynced = true;
            _isLoaded = true;
            _initializationAttempted = true;

            result = new LocalizationApplyResult(
                true,
                requestedLanguage,
                languageCode,
                runtimeDictionary.Count,
                errors,
                warnings);
            NotifyDictionaryChanged(_dictionary);
            return true;
        }

        private static Dictionary<LanguageCode, string> ReadLanguageNamesForApply(
            JObject dictionaryJObject,
            List<string> errors,
            List<string> warnings)
        {
            var languageNames = new Dictionary<LanguageCode, string>();
            if (dictionaryJObject?["language.name"] is not JObject languageNameObject)
            {
                AddUnique(errors, "Required localization key <language.name> is missing or invalid.");
                return languageNames;
            }

            foreach (var property in languageNameObject.Properties().OrderBy(property => property.Name, StringComparer.Ordinal))
            {
                if (!Settings.TryParseLanguageCode(property.Name, out var languageCode))
                {
                    AddUnique(warnings, $"Unsupported language code <{property.Name}> in language.name was ignored.");
                    continue;
                }

                if (property.Value.Type != JTokenType.String || string.IsNullOrWhiteSpace(property.Value.ToString()))
                {
                    AddUnique(errors, $"Native name for language <{property.Name}> must be a non-empty string.");
                    continue;
                }

                if (languageNames.ContainsKey(languageCode))
                    AddUnique(warnings, $"Multiple language.name entries map to <{languageCode}>; the last entry is used.");

                languageNames[languageCode] = property.Value.ToString();
            }

            if (languageNames.Count == 0)
                AddUnique(errors, "language.name contains no supported languages.");

            return languageNames;
        }

        private static string ResolveTranslationForApply(
            LanguageCode languageCode,
            string key,
            JObject dictionaryJObject,
            HashSet<string> visitedKeys,
            List<string> errors,
            List<string> warnings)
        {
            if (!visitedKeys.Add(key))
            {
                AddUnique(errors, $"Cyclic localization reference detected for key <{key}>.");
                return $"#{key}#";
            }

            if (dictionaryJObject[key] is not JObject valueObject)
            {
                AddUnique(errors, $"Localization key <{key}> must contain a language object.");
                return $"#{key}#";
            }

            var englishValue = ReadTranslation(valueObject, LanguageCode.en);
            if (!string.IsNullOrEmpty(englishValue) && englishValue.StartsWith("$", StringComparison.Ordinal))
            {
                var nestedKey = englishValue.Substring(1);
                if (string.IsNullOrWhiteSpace(nestedKey) || dictionaryJObject[nestedKey] == null)
                {
                    AddUnique(errors, $"Localization reference <{key}> points to missing key <{nestedKey}>.");
                    return $"#{key}#";
                }

                return ResolveTranslationForApply(
                    languageCode,
                    nestedKey,
                    dictionaryJObject,
                    visitedKeys,
                    errors,
                    warnings);
            }

            var localizedValue = languageCode == LanguageCode.en ? englishValue : ReadTranslation(valueObject, languageCode);
            if (!string.IsNullOrEmpty(localizedValue))
                return localizedValue;

            if (languageCode != LanguageCode.en && !string.IsNullOrEmpty(englishValue))
            {
                AddUnique(warnings, $"Missing {languageCode} translation for key <{key}>; English fallback is used.");
                return englishValue;
            }

            AddUnique(warnings, $"Missing {languageCode} translation for key <{key}>.");
            return $"#{key}#";
        }

        private static LocalizationApplyResult CreateFailedApplyResult(
            LanguageCode requestedLanguage,
            string error) =>
            new (
                false,
                requestedLanguage,
                LanguageCode.xx,
                0,
                new[] { error },
                Array.Empty<string>());

        private static void AddUnique(List<string> messages, string message)
        {
            if (!messages.Contains(message))
                messages.Add(message);
        }

        public bool SetLanguage(LanguageCode languageCode)
        {
            if (languageCode == LanguageCode.xx)
            {
                Debug.LogWarning("Unknown is not a selectable localization language.");
                return false;
            }

            if (_isSynced && ActiveDictionaryLangCode == languageCode)
                return true;

            var dictionaryJObject = _dictionarySource ?? LoadDictionaryJson();
            if (dictionaryJObject == null)
                return false;

            var languageNames = ReadLanguageNamesInDictionary(dictionaryJObject);
            ApplyLangCodes(languageNames);
            if (!languageNames.ContainsKey(languageCode))
            {
                Debug.LogWarning($"Language <{languageCode}> is not present in the localization dictionary.");
                return false;
            }

            if (!TryApplyDictionary(dictionaryJObject, languageCode))
                return false;

            _isSynced = true;
            _isLoaded = true;
            _initializationAttempted = true;
            NotifyLanguageChanged(_dictionary);
            return true;
        }

        public bool SetLanguage(SystemLanguage language) => SetLanguage(Settings.GetLanguageCode(language));

        public bool SetPreviewLanguage(LanguageCode languageCode)
        {
            if (languageCode == LanguageCode.xx)
            {
                Debug.LogWarning("Unknown is not a selectable preview language.");
                return false;
            }

            var dictionaryJObject = _dictionarySource ?? LoadDictionaryJson();
            if (dictionaryJObject == null)
                return false;

            var languageNames = ReadLanguageNamesInDictionary(dictionaryJObject);
            if (!languageNames.ContainsKey(languageCode))
            {
                Debug.LogWarning($"Preview language <{languageCode}> is not present in the localization dictionary.");
                return false;
            }

            if (_previewLanguageCode == languageCode)
                return true;

            _previewLanguageCode = languageCode;
            NotifyPreviewLanguageChanged(languageCode);
            return true;
        }

        public bool SetPreviewLanguage(SystemLanguage language) =>
            SetPreviewLanguage(Settings.GetLanguageCode(language));

        private bool TryApplyDictionary(JObject dictionaryJObject, LanguageCode languageCode)
        {
            dictionaryJObject = GetLocalizationContent(dictionaryJObject);
            if (dictionaryJObject == null)
                return false;

            var dictionary = new MyLocalizationDictionary(languageCode);
            var runtimeDictionary = new Dictionary<string, string>();
            var localizationLinks = new List<MyLocalizationLink>();

            foreach (var token in dictionaryJObject)
            {
                if (token.Value is not JObject)
                {
                    Debug.LogWarning($"Localization key <{token.Key}> is ignored because its value is not an object.");
                    continue;
                }

                var translation = GetTranslationValueRecursive(
                    languageCode,
                    token.Key,
                    dictionaryJObject,
                    new HashSet<string>(StringComparer.Ordinal));

                dictionary.AddTranslatePair(new MyTranslatePair(token.Key, translation));
                runtimeDictionary[token.Key] = translation;
                localizationLinks.Add(new MyLocalizationLink(token.Key));
            }

            if (runtimeDictionary.Count == 0)
            {
                Debug.LogWarning("The localization dictionary does not contain any valid translation entries.");
                return false;
            }

            _dictionary = dictionary;
            _runtimeDictionary = runtimeDictionary;
            _runtimeLangCode = languageCode;
            _localizationLinks = localizationLinks;
            return true;
        }

        private static LanguageCode GetFallbackLanguageCode(IEnumerable<LanguageCode> availableLanguages)
        {
            var languages = availableLanguages.ToList();
            var defaultLanguage = Settings.DefaultLanguageCode;
            if (languages.Contains(defaultLanguage))
                return defaultLanguage;

            if (languages.Contains(LanguageCode.en))
                return LanguageCode.en;

            return languages.FirstOrDefault();
        }

        public void ApplyLangCodes(Dictionary<LanguageCode, string> languageNames)
        {
            if (languageNames == null)
            {
                Debug.LogWarning("Language names are null.");
                return;
            }

            _supportedLanguages = languageNames
                .Where(pair => pair.Key != LanguageCode.xx)
                .OrderBy(pair => Settings.GetLanguageCodeString(pair.Key), StringComparer.Ordinal)
                .Select(pair => new SupportedLanguage(pair.Key, pair.Value))
                .ToList();

            _dictionaryLangCodes = _supportedLanguages
                .Select(language => language.Code)
                .ToList();
        }

        public void InitByDefault()
        {
            _isSynced = false;
            _isLoaded = false;
            _initializationAttempted = false;
        }

        public void ResolveCollisions()
        {
            var changed = false;
            if (_localizationLinks == null)
            {
                _localizationLinks = new List<MyLocalizationLink>();
                changed = true;
            }

            if (_dictionaryLangCodes == null)
            {
                _dictionaryLangCodes = new List<LanguageCode>();
                changed = true;
            }

            if (_supportedLanguages == null)
            {
                _supportedLanguages = new List<SupportedLanguage>();
                changed = true;
            }

            if (_dictionary == null)
            {
                _dictionary = new MyLocalizationDictionary(LanguageCode.xx);
                changed = true;
            }

            var validLinks = _localizationLinks
                .Where(link => link != null && !string.IsNullOrEmpty(link.LocalizedTag))
                .Distinct()
                .ToList();
            if (validLinks.Count != _localizationLinks.Count)
            {
                _localizationLinks = validLinks;
                changed = true;
            }

            TryNotify();

            return;

            void TryNotify()
            {
                if (changed && ActiveDictionary != null)
                    NotifyDictionaryChanged(ActiveDictionary);
            }
        }

        public bool TryGet(string key, out string result)
        {
            if (string.IsNullOrEmpty(key))
            {
                result = null;
                return false;
            }

            if (Application.isPlaying)
            {
                if (_runtimeDictionary != null && _runtimeDictionary.TryGetValue(key, out var value))
                {
                    result = value;
                    return true;
                }

                result = null;
                return false;
            }

            var text = _dictionary?.TranslatePairs.FirstOrDefault(a => a.LocalizedTag.Equals(key));
            if (text != null)
            {
                result = text.LocalizedText;
                return true;
            }

            result = null;
            return false;
        }

        public bool TryGet(LanguageCode languageCode, string key, out string result)
        {
            result = null;
            if (languageCode == LanguageCode.xx || string.IsNullOrEmpty(key))
                return false;

            var dictionaryJObject = GetLocalizationContent(_dictionarySource ?? LoadDictionaryJson());
            if (dictionaryJObject?[key] is not JObject)
                return false;

            result = GetTranslationValueRecursive(
                languageCode,
                key,
                dictionaryJObject,
                new HashSet<string>(StringComparer.Ordinal));
            return true;
        }

        public string ReplaceNumberParams(string content, string defaultFormat, params ReplaceNumberParamsArg[] args)
        {
            var stringBuilder = new StringBuilder(content);

            for (var i = 0; i < args.Length; i++)
            {
                ReplaceNumberParamsArg a = args[i];
                var format = string.IsNullOrEmpty(a.customFormat) ? defaultFormat : a.customFormat;
                stringBuilder.Replace("{" + a.key + "}", string.Format(format, a.value));
            }

            var text = stringBuilder.ToString();
            if (!Regex.IsMatch(text, @"\{[^{}]*\}"))
                return text;

            return Regex.Replace(text, @"\{([^{}]*)\}", delegate (Match match)
            {
                var value = match.Groups[1].Value;
                var array2 = value.Split(' ');
                if (array2.Length != 3)
                    throw new ArgumentException("Incorrect expression: " + value);

                if (!Operations.TryGetValue(array2[2], out var value2))
                    throw new ArgumentException("Incorrect operation: " + array2[2]);

                var val = ParseOperand(array2[0], args);
                var val2 = ParseOperand(array2[1], args);
                return string.Format(CultureInfo.InvariantCulture, defaultFormat, value2(ToDouble(val), ToDouble(val2)));
            });

            double ToDouble(object val)
            {
                if (val == null || val is bool)
                    throw new InvalidCastException($"format {content}, invalid value: {val}");

                try
                {
                    return Convert.ToDouble(val, CultureInfo.InvariantCulture);
                }
                catch (Exception exception) when (exception is FormatException || exception is InvalidCastException || exception is OverflowException)
                {
                    throw new InvalidCastException($"format {content}, invalid value: {val}", exception);
                }
            }
        }

        public static string Get(int key) => Instance.GetLocalized(key.ToString(CultureInfo.InvariantCulture));

        public static string Get(string key) => Instance.GetLocalized(key);

        public string GetLocalized(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;

            if (TryGet(key, out var value))
                return value;

#if UNITY_EDITOR
            var disableLocalizationWarnings = false;
            disableLocalizationWarnings = UnityEditor.EditorPrefs.GetBool("DisableLocalizationWarnings_v2", true);
            if (!disableLocalizationWarnings)
                Debug.LogWarning($"translation not found for key: {key}");
#endif

            return $"#{key}#";
        }

        public static string GetFormat(string format, params object[] args) => Instance.GetLocalizedFormat(format, args);

        public string GetLocalizedFormat(string format, params object[] args) => string.Format(GetLocalized(format), args);

        public string ReplaceNumberParams(string content, string returnFormat, params (string key, object value)[] args)
        {
            double ToDouble(object val)
            {
                if (val == null || val is bool)
                    throw new InvalidCastException($"format {content}, invalid value: {val}");

                try
                {
                    return Convert.ToDouble(val, CultureInfo.InvariantCulture);
                }
                catch (Exception exception) when (exception is FormatException || exception is InvalidCastException || exception is OverflowException)
                {
                    throw new InvalidCastException($"format {content}, invalid value: {val}", exception);
                }
            }

            var builder = new StringBuilder(content);
            foreach (var arg in args)
                builder.Replace("{" + arg.key + "}", string.Format(returnFormat, arg.value));

            var expressionStr = builder.ToString();
            if (!Regex.IsMatch(expressionStr, @"\{[^{}]*\}")) // Contains open and closed { }
                return expressionStr;

            return Regex.Replace(expressionStr, @"\{([^{}]*)\}", match =>
            {
                var expression = match.Groups[1].Value;
                var parts = expression.Split(' ');

                if (parts.Length != 3)
                    throw new ArgumentException($"Incorrect expression: {expression}");

                if (!Operations.TryGetValue(parts[2], out var operation))
                    throw new ArgumentException($"Incorrect operation: {parts[2]}");

                var o1 = ParseOperand(parts[0], args);
                var o2 = ParseOperand(parts[1], args);
                return string.Format(CultureInfo.InvariantCulture, returnFormat, operation(ToDouble(o1), ToDouble(o2)));
            });
        }

        public static MyLocalization Load()
        {
            var localization = CreateEmptyLocalization();
            localization.Sync();
            return localization.IsLoaded ? localization : null;
        }

        public static JObject LoadDictionaryJson()
        {
            var dictionaryBytes = FileUtils.LoadResourceAsBytes(Settings.DictionaryFileName, Settings.DictionaryAssetsFilePath);
            if (dictionaryBytes == null)
            {
                Debug.LogWarning($"{Settings.DictionaryFileName} not found or empty.");
                return null;
            }

            try
            {
                return JsonUtils.GetJsonFromBytes(dictionaryBytes, false);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{Settings.DictionaryFileName} is corrupted. Falling back to default dictionary. {ex.Message}");
                return null;
            }
        }

        public static Dictionary<string, Dictionary<string, string>> ParseJObject(JObject jObject)
        {
            var dict = new Dictionary<string, Dictionary<string, string>>();
            jObject = GetLocalizationContent(jObject);
            if (jObject == null)
                return dict;

            foreach (var (translationKey, value) in jObject)
            {
                if (value is not JObject jValue)
                {
                    Debug.LogWarning($"Translation key '{translationKey}' does not contain a language object.");
                    continue;
                }

                foreach (var lang in jValue)
                {
                    if (!dict.ContainsKey(lang.Key))
                        dict[lang.Key] = new Dictionary<string, string>();

                    dict[lang.Key][translationKey] = lang.Value?.Type == JTokenType.Null
                        ? string.Empty
                        : lang.Value?.ToString() ?? string.Empty;
                }
            }

            return dict;
        }

        public static Dictionary<LanguageCode, string> ReadLanguageNamesInDictionary(JObject jObject)
        {
            Dictionary<LanguageCode, string> languageNames = new();
            jObject = GetLocalizationContent(jObject);
            if (jObject?["language.name"] is not JObject languageNameObject)
            {
                Debug.LogWarning("No language names found in dictionary.");
                return languageNames;
            }

            var keys = languageNameObject.Properties().Select(property => property.Name).ToList();
            keys.Sort();

            foreach (var key in keys)
            {
                if (!Settings.TryParseLanguageCode(key, out var langCode))
                {
                    Debug.LogWarning($"Unsupported language code <{key}> in language.name.");
                    continue;
                }

                var value = languageNameObject[key];
                if (value.Type == JTokenType.String)
                {
                    languageNames[langCode] = value.ToString();
                }
            }

            return languageNames;
        }

        private static JObject GetLocalizationContent(JObject root) =>
            root?[Settings.MetadataKey] is JObject && root[Settings.LocalizationKey] is JObject localization
                ? localization
                : null;
    }
}
