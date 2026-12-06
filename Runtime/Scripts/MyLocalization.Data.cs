namespace MLoc
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using MLoc.Data;
    using UnityEngine;

    [Serializable]
    public partial class MyLocalization
    {
        private static readonly Dictionary<string, Func<double, double, double>> Operations = new()
        {
            { "+", (x, y) => x + y },
            { "-", (x, y) => x - y },
            { "*", (x, y) => x * y },
            { "/", (x, y) => x / y },
            { "%", (x, y) => (x / y) * 100 }
        };

        private List<MyLocalizationLink> _localizationLinks = new ();
        private List<LanguageCode> _dictionaryLangCodes = new ();
        private List<SupportedLanguage> _supportedLanguages = new ();
        private MyLocalizationDictionary _dictionary = new (LanguageCode.xx);
        private LanguageCode _previewLanguageCode = LanguageCode.en;

        private LanguageCode _runtimeLangCode = LanguageCode.xx;
        private Dictionary<string, string> _runtimeDictionary = new ();
        private Newtonsoft.Json.Linq.JObject _dictionarySource;

        private bool _isLoaded = false;
        private bool _isSynced = false;
        private bool _initializationAttempted = false;

        public event Action<MyLocalizationDictionary> OnDictionaryChanged;
        public event Action<MyLocalizationDictionary> OnLanguageChanged;
        public event Action<LanguageCode> OnPreviewLanguageChanged;

        // The host reporter must log a recoverable error. Missing or failing reporters fall back to the console.
        public static Action<Exception> SubscriberExceptionReporter { get; set; }

        private static MyLocalization _instance;

        // Raised after publishing the singleton, before its first Sync.
        public static event Action<MyLocalization> InstanceCreated;

        public static MyLocalization Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = CreateEmptyLocalization();
                    NotifyInstanceCreated(_instance);
                }

                if (!_instance._initializationAttempted)
                    _instance.Sync();

                if (_instance == null)
                {
                    Debug.LogWarning("Localization instance is null");
                }

                return _instance;
            }
        }

        public static bool TryGetInstance(out MyLocalization localization)
        {
            localization = _instance;
            return localization != null;
        }

        private static void NotifyInstanceCreated(MyLocalization localization)
        {
            var subscribers = InstanceCreated;
            if (subscribers == null)
                return;
            foreach (Action<MyLocalization> subscriber in subscribers.GetInvocationList())
            {
                try
                {
                    subscriber(localization);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Unable to notify localization instance creation: {exception.Message}");
                }
            }
        }

        public bool IsLoaded => _isLoaded;
        public bool IsSynced => _isSynced;

        public LanguageCode ActiveDictionaryLangCode
        {
            get
            {
                if (Application.isPlaying && _runtimeLangCode != LanguageCode.xx)
                    return _runtimeLangCode;

                return ActiveDictionary?.LangCode ?? LanguageCode.xx;
            }
        }

        public MyLocalizationDictionary ActiveDictionary => _dictionary;

        public LanguageCode PreviewLanguageCode => _previewLanguageCode;

        public MyLocalizationDictionary Dictionary => _dictionary;

        public IReadOnlyList<SupportedLanguage> SupportedLanguages =>
            _supportedLanguages ?? (IReadOnlyList<SupportedLanguage>)Array.Empty<SupportedLanguage>();

        public IEnumerable<LanguageCode> DictionaryLangCodes => SupportedLanguages.Select(language => language.Code);

        public IEnumerable<string> DictionaryNames => SupportedLanguages.Select(language => language.NativeName);

        public IEnumerable<string> DictionarySystemNames => SupportedLanguages.Select(language => Settings.GetSystemLanguage(language.Code).ToString());

        public struct ReplaceNumberParamsArg
        {
            public string key;
            public object value;
            public string customFormat;
            public object result;
        }
    }
}
