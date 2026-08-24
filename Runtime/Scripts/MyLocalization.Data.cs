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

        [SerializeField] private List<MyLocalizationLink> _localizationLinks = new ();
        [SerializeField] private List<LanguageCode> _dictionaryLangCodes = new ();
        [SerializeField] private List<SupportedLanguage> _supportedLanguages = new ();
        [SerializeField] private MyLocalizationDictionary _dictionary = new (LanguageCode.xx);

        [SerializeField] private string _credentialFilePath;
        [SerializeField] private bool _expandExternalSettings;
        [SerializeField] private bool _logsEnabled;
        [SerializeField] private bool _inverseSorting;
        [SerializeField] private LanguageCode _previewLanguageCode = LanguageCode.en;

        private LanguageCode _runtimeLangCode = LanguageCode.xx;
        private Dictionary<string, string> _runtimeDictionary = new ();
        private Newtonsoft.Json.Linq.JObject _dictionarySource;

        private bool _isLoaded = false;
        private bool _isSynced = false;

        public event Action<MyLocalizationDictionary> OnDictionaryChanged;
        public event Action<MyLocalizationDictionary> OnLanguageChanged;
        public event Action<LanguageCode> OnPreviewLanguageChanged;

        private static MyLocalization _instance;

        public static MyLocalization Instance
        {
            get
            {
                _instance ??= CreateEmptyLocalization();

                if (!_instance.IsLoaded)
                {
                    var loc = Load();
                    if (loc != null)
                    {
                        _instance = loc;
                    }
                }

                if (_instance.IsLoaded && !_instance.IsSynced)
                {
                    _instance.Sync();

                    if (Application.isPlaying)
                    {
                        _instance.ConvertToRuntimeMode();
                    }
                }

                if (_instance == null)
                {
                    Debug.LogWarning("Localization instance is null");
                }

                return _instance;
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

        public string CredentialFilePath
        {
            get => _credentialFilePath;
            set => _credentialFilePath = value;
        }

        public bool ExpandExternalSettings
        {
            get => _expandExternalSettings;
            set => _expandExternalSettings = value;
        }

        public bool LogsEnabled
        {
            get => _logsEnabled;
            set => _logsEnabled = value;
        }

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
