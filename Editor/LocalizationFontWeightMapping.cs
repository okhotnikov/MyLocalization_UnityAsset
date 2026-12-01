namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using TMPro;

    public sealed class LocalizationFontWeightSource
    {
        public TMP_FontAsset FontAsset { get; }
        public TMP_FontAsset ReferenceFont { get; }
        public string CharsetPath { get; }
        public IReadOnlyList<TMP_FontAsset> FallbackFonts { get; }

        public LocalizationFontWeightSource(TMP_FontAsset fontAsset, TMP_FontAsset referenceFont, string charsetPath, IReadOnlyList<TMP_FontAsset> fallbackFonts)
        {
            FontAsset = fontAsset;
            ReferenceFont = referenceFont;
            CharsetPath = charsetPath;
            FallbackFonts = fallbackFonts ?? Array.Empty<TMP_FontAsset>();
        }
    }

    public static class LocalizationFontWeightMapping
    {
        public static TMP_FontWeightPair[] Build(TMP_FontWeightPair[] referenceTable, string charsetPath, IReadOnlyList<LocalizationFontWeightSource> generated)
        {
            var table = new TMP_FontWeightPair[referenceTable.Length];
            for (var i = 0; i < table.Length; i++)
            {
                table[i].regularTypeface = Find(referenceTable[i].regularTypeface, charsetPath, generated);
                table[i].italicTypeface = Find(referenceTable[i].italicTypeface, charsetPath, generated);
            }
            return table;
        }

        private static TMP_FontAsset Find(TMP_FontAsset typeface, string charsetPath, IReadOnlyList<LocalizationFontWeightSource> generated)
        {
            if (typeface == null)
                return null;
            TMP_FontAsset match = null;
            foreach (var source in generated)
            {
                if (!string.Equals(source.CharsetPath, charsetPath, StringComparison.Ordinal) || (source.ReferenceFont != typeface && !source.FallbackFonts.Contains(typeface)))
                    continue;
                if (match != null && match != source.FontAsset)
                    throw new ArgumentException($"Multiple generated typefaces match '{typeface.name}' for charset '{charsetPath}'.");
                match = source.FontAsset;
            }
            return match;
        }
    }
}
