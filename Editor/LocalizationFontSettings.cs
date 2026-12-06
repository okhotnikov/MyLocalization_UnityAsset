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
        public string includeGroups;
        public string subtractGroup;
        public bool addUpperCaseForms;
    }

    [Serializable]
    internal sealed class LocalizationFontSettings
    {
        public List<LocalizationCharsetGroup> groups;
    }
}
