namespace MLoc.Editor.Tests
{
    using MLoc;
    using NUnit.Framework;

    public class LocalizationLanguageCodeTests
    {
        [TestCase(LanguageCode.af, 0, "af")]
        [TestCase(LanguageCode.ar, 1, "ar")]
        [TestCase(LanguageCode.eu, 2, "eu")]
        [TestCase(LanguageCode.be, 3, "be")]
        [TestCase(LanguageCode.bg, 4, "bg")]
        [TestCase(LanguageCode.ca, 5, "ca")]
        [TestCase(LanguageCode.zh, 6, "zh")]
        [TestCase(LanguageCode.cs, 7, "cs")]
        [TestCase(LanguageCode.da, 8, "da")]
        [TestCase(LanguageCode.nl, 9, "nl")]
        [TestCase(LanguageCode.en, 10, "en")]
        [TestCase(LanguageCode.et, 11, "et")]
        [TestCase(LanguageCode.fo, 12, "fo")]
        [TestCase(LanguageCode.fi, 13, "fi")]
        [TestCase(LanguageCode.fr, 14, "fr")]
        [TestCase(LanguageCode.de, 15, "de")]
        [TestCase(LanguageCode.el, 16, "el")]
        [TestCase(LanguageCode.he, 17, "he")]
        [TestCase(LanguageCode.hu, 18, "hu")]
        [TestCase(LanguageCode.@is, 19, "is")]
        [TestCase(LanguageCode.id, 20, "id")]
        [TestCase(LanguageCode.it, 21, "it")]
        [TestCase(LanguageCode.ja, 22, "ja")]
        [TestCase(LanguageCode.ko, 23, "ko")]
        [TestCase(LanguageCode.lv, 24, "lv")]
        [TestCase(LanguageCode.lt, 25, "lt")]
        [TestCase(LanguageCode.no, 26, "no")]
        [TestCase(LanguageCode.pl, 27, "pl")]
        [TestCase(LanguageCode.pt, 28, "pt")]
        [TestCase(LanguageCode.ro, 29, "ro")]
        [TestCase(LanguageCode.ru, 30, "ru")]
        [TestCase(LanguageCode.sr, 31, "sr")]
        [TestCase(LanguageCode.sk, 32, "sk")]
        [TestCase(LanguageCode.sl, 33, "sl")]
        [TestCase(LanguageCode.es, 34, "es")]
        [TestCase(LanguageCode.sv, 35, "sv")]
        [TestCase(LanguageCode.th, 36, "th")]
        [TestCase(LanguageCode.tr, 37, "tr")]
        [TestCase(LanguageCode.uk, 38, "uk")]
        [TestCase(LanguageCode.vi, 39, "vi")]
        [TestCase(LanguageCode.zh_Hans, 40, "zh_Hans")]
        [TestCase(LanguageCode.zh_Hant, 41, "zh_Hant")]
        [TestCase(LanguageCode.hi, 42, "hi")]
        [TestCase(LanguageCode.xx, 43, "xx")]
        public void LanguageCodesKeepSerializedValuesAndCanonicalStrings(LanguageCode code, int serializedValue, string canonicalName)
        {
            Assert.That((int)code, Is.EqualTo(serializedValue));
            Assert.That(Settings.GetLanguageCodeString(code), Is.EqualTo(canonicalName));
            if (code == LanguageCode.xx)
                return;

            Assert.That(Settings.TryParseLanguageCode(canonicalName, out var parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(code));
        }

        [Test]
        public void TryParseLanguageCodeRejectsUnknownSentinel()
        {
            Assert.That(Settings.TryParseLanguageCode("xx", out var code), Is.False);
            Assert.That(code, Is.EqualTo(LanguageCode.xx));
        }

        [TestCase("is")]
        [TestCase("IS")]
        [TestCase("i\u0441")]
        [TestCase("I\u0441")]
        [TestCase("i\u0421")]
        [TestCase("I\u0421")]
        [TestCase("  I\u0421  ")]
        public void TryParseLanguageCodeKeepsIcelandicSpellings(string value)
        {
            Assert.That(Settings.TryParseLanguageCode(value, out var code), Is.True);
            Assert.That(code, Is.EqualTo(LanguageCode.@is));
        }

        [TestCase("br", LanguageCode.pt)]
        [TestCase("pt_br", LanguageCode.pt)]
        [TestCase("zhs", LanguageCode.zh_Hans)]
        [TestCase("zh_chs", LanguageCode.zh_Hans)]
        [TestCase("zh_cn", LanguageCode.zh_Hans)]
        [TestCase("zht", LanguageCode.zh_Hant)]
        [TestCase("zh_cht", LanguageCode.zh_Hant)]
        [TestCase("zh_tw", LanguageCode.zh_Hant)]
        public void TryParseLanguageCodeKeepsLegacySheetsAliases(string alias, LanguageCode expected)
        {
            foreach (var value in new[] { alias, alias.ToUpperInvariant(), alias.Replace('_', '-'), " " + alias.ToUpperInvariant().Replace('_', '-') + " " })
            {
                Assert.That(Settings.TryParseLanguageCode(value, out var code), Is.True, value);
                Assert.That(code, Is.EqualTo(expected), value);
            }
        }
    }
}
