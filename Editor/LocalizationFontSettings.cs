namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;

    [Serializable]
    public sealed class LocalizationCharsetGroup
    {
        internal const string DefaultRequiredCharacters = "0123456789.,:;!?+-*/%()[]_";
        public string name;
        public string languageCodes;
        public string keys;
        public string requiredCharacters = DefaultRequiredCharacters;
        public string outputPath;
        public bool includeUnassignedLanguages;
        public string coverageFont;
        public string subtractGroup;
    }

    [Serializable]
    internal sealed class LocalizationFontSettings
    {
        public List<LocalizationCharsetGroup> groups;
    }
}
