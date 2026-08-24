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
        private static string LoadDataJson() => FileUtils.LoadResourceAsString(Settings.DataFileName, Settings.DataAssetsFilePath);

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

            TryGetTranslationValueExact(valueObject, Settings.EnglishCodeString, out var englishValue);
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

            foreach (var languageKey in Settings.GetDictionaryLanguageKeys(langCode))
            {
                if (TryGetTranslationValueExact(valueObject, languageKey, out var localizedValue) &&
                    !string.IsNullOrEmpty(localizedValue))
                {
                    return localizedValue;
                }
            }

            if (langCode != LanguageCode.en && !string.IsNullOrEmpty(englishValue))
            {
                Debug.LogWarning($"Missing {langCode} translation for key <{key}>. English fallback is used.");
                return englishValue;
            }

            Debug.LogWarning($"Missing {langCode} translation, key <{key}>");
            return $"#{key}#";
        }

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

        private void ConvertToRuntimeMode()
        {
            if (_dictionary == null)
                return;

            _runtimeLangCode = _dictionary.LangCode;
            _runtimeDictionary = _dictionary.TranslatePairs
                .Where(pair => pair != null && !string.IsNullOrEmpty(pair.LocalizedTag))
                .GroupBy(pair => pair.LocalizedTag)
                .ToDictionary(group => group.Key, group => group.Last().LocalizedText);
        }

        public void Sync()
        {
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
            _dictionarySource = dictionaryJObject;

            var activeLangCode = ActiveDictionaryLangCode;
            if (activeLangCode == LanguageCode.xx || !names.ContainsKey(activeLangCode))
                activeLangCode = GetFallbackLanguageCode(names.Keys);

            if (!TryApplyDictionary(dictionaryJObject, activeLangCode))
                return;

            _isSynced = true;
            NotifyDictionaryChanged(_dictionary);
        }

        public void ForceReload()
        {
#if UNITY_EDITOR
            var reloaded = Load();
            if (reloaded == null)
                return;

            _localizationLinks = reloaded._localizationLinks;
            _dictionaryLangCodes = reloaded._dictionaryLangCodes;
            _supportedLanguages = reloaded._supportedLanguages;
            _dictionary = reloaded._dictionary;
            _credentialFilePath = reloaded._credentialFilePath;
            _expandExternalSettings = reloaded._expandExternalSettings;
            _logsEnabled = reloaded._logsEnabled;
            _inverseSorting = reloaded._inverseSorting;
            _previewLanguageCode = reloaded._previewLanguageCode;
            _isLoaded = true;
            _isSynced = false;
            Sync();
#endif
        }

        public void Save()
        {
#if UNITY_EDITOR
            try
            {
                ResolveCollisions();
                FileUtils.EnsureDirectoryExists(Settings.DataAssetsFilePath);
                JsonUtils.WriteJson(Settings.DataAssetsFilePath, JsonUtility.ToJson(this, true));
                UnityEditor.AssetDatabase.ImportAsset(Settings.DataAssetsFilePath, UnityEditor.ImportAssetOptions.ForceUpdate);
                _isLoaded = true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"Failed to save {Settings.DataFileName} at {Settings.DataAssetsFilePath}");
                Debug.LogException(ex);
            }
#else
            Debug.LogWarning("Save is only available in the Unity Editor.");
#endif
        }

        public void NotifyDictionaryChanged(MyLocalizationDictionary dictionary)
        {
            NotifySubscribers(OnDictionaryChanged, dictionary);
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
                    Debug.LogException(exception);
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
                    Debug.LogException(exception);
                }
            }
        }

        public void ApplyDictionary(JObject dictionaryJObject)
        {
            if (dictionaryJObject == null)
                throw new ArgumentNullException(nameof(dictionaryJObject));

            var activeLangCode = ActiveDictionaryLangCode;
            var languageNames = ReadLanguageNamesInDictionary(dictionaryJObject);
            if (languageNames.Count == 0)
                return;

            ApplyLangCodes(languageNames);
            _dictionarySource = dictionaryJObject;
            if (activeLangCode == LanguageCode.xx || !languageNames.ContainsKey(activeLangCode))
                activeLangCode = GetFallbackLanguageCode(languageNames.Keys);

            if (!TryApplyDictionary(dictionaryJObject, activeLangCode))
                return;

            _isSynced = true;
            NotifyDictionaryChanged(_dictionary);
        }

        public bool SetLanguage(LanguageCode languageCode)
        {
            if (languageCode == LanguageCode.xx)
            {
                Debug.LogWarning("Unknown is not a selectable localization language.");
                return false;
            }

            var dictionaryJObject = _dictionarySource ?? LoadDictionaryJson();
            if (dictionaryJObject == null)
                return false;

            var languageNames = ReadLanguageNamesInDictionary(dictionaryJObject);
            ApplyLangCodes(languageNames);
            _dictionarySource = dictionaryJObject;
            if (!languageNames.ContainsKey(languageCode))
            {
                Debug.LogWarning($"Language <{languageCode}> is not present in the localization dictionary.");
                return false;
            }

            if (!TryApplyDictionary(dictionaryJObject, languageCode))
                return false;

            _isSynced = true;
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

            _dictionarySource = dictionaryJObject;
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
        }

        public void SetLoaded()
        {
            _isLoaded = true;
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

            var dictionaryJObject = _dictionarySource ?? LoadDictionaryJson();
            if (dictionaryJObject?[key] is not JObject)
                return false;

            _dictionarySource = dictionaryJObject;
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
            try
            {
                var dataJson = LoadDataJson();
                if (!string.IsNullOrEmpty(dataJson))
                {
                    var parserData = JsonUtility.FromJson<MyLocalization>(dataJson);
                    if (parserData != null)
                    {
                        parserData.ResolveCollisions();
                        parserData.SetLoaded();
                        return parserData;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"{Settings.DataFileName} is corrupted. Falling back to default configuration.");
                Debug.LogException(ex);
                return null;
            }

            return null;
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
                Debug.LogError($"{Settings.DictionaryFileName} is corrupted. Falling back to default dictionary.");
                Debug.LogException(ex);
                return null;
            }
        }

        public static Dictionary<string, Dictionary<string, string>> ParseJObject(JObject jObject)
        {
            var dict = new Dictionary<string, Dictionary<string, string>>();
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
    }
}
