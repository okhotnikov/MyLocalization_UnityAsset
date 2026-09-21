namespace MLoc
{
    using System;
    using System.Collections.Generic;

    public sealed class LocalizationApplyResult
    {
        private readonly string[] _errors;
        private readonly string[] _warnings;

        internal LocalizationApplyResult(
            bool success,
            LanguageCode requestedLanguage,
            LanguageCode appliedLanguage,
            int entryCount,
            IEnumerable<string> errors,
            IEnumerable<string> warnings)
        {
            Success = success;
            RequestedLanguage = requestedLanguage;
            AppliedLanguage = appliedLanguage;
            EntryCount = entryCount;
            _errors = errors == null ? Array.Empty<string>() : new List<string>(errors).ToArray();
            _warnings = warnings == null ? Array.Empty<string>() : new List<string>(warnings).ToArray();
        }

        public bool Success { get; }
        public LanguageCode RequestedLanguage { get; }
        public LanguageCode AppliedLanguage { get; }
        public int EntryCount { get; }
        public IReadOnlyList<string> Errors => _errors;
        public IReadOnlyList<string> Warnings => _warnings;
    }
}
