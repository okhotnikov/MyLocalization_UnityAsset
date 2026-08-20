namespace MLoc
{
    using System;
    using UnityEngine;

    [Serializable]
    public struct SupportedLanguage
    {
        [SerializeField] private LanguageCode _code;
        [SerializeField] private string _nativeName;

        public SupportedLanguage(LanguageCode code, string nativeName)
        {
            _code = code;
            _nativeName = nativeName ?? string.Empty;
        }

        public LanguageCode Code => _code;
        public string NativeName => _nativeName;
    }
}
