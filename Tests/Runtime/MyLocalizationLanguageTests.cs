namespace MLoc.Tests
{
    using System.Linq;
    using Newtonsoft.Json.Linq;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;

    public class MyLocalizationLanguageTests
    {
        private const string DictionaryJson = @"{
            'language.name': { 'en': 'English', 'es': 'Español' },
            'greeting': { 'en': 'Hello', 'es': 'Hola' },
            'fallback': { 'en': 'English fallback' }
        }";

        private MyLocalization _localization;

        [SetUp]
        public void SetUp()
        {
            _localization = new MyLocalization();
            _localization.ApplyDictionary(JObject.Parse(DictionaryJson));
        }

        [Test]
        public void ApplyDictionary_ExposesOrderedNativeLanguageNames()
        {
            CollectionAssert.AreEqual(
                new[] { LanguageCode.en, LanguageCode.es },
                _localization.DictionaryLangCodes.ToArray());
            CollectionAssert.AreEqual(
                new[] { "English", "Español" },
                _localization.DictionaryNames.ToArray());

            Assert.That(_localization.SupportedLanguages, Has.Count.EqualTo(2));
            Assert.That(_localization.SupportedLanguages[0].Code, Is.EqualTo(LanguageCode.en));
            Assert.That(_localization.SupportedLanguages[0].NativeName, Is.EqualTo("English"));
            Assert.That(_localization.SupportedLanguages[1].Code, Is.EqualTo(LanguageCode.es));
            Assert.That(_localization.SupportedLanguages[1].NativeName, Is.EqualTo("Español"));
        }

        [Test]
        public void SetLanguage_UpdatesRuntimeDictionaryAndNotifiesOnce()
        {
            var notificationCount = 0;
            _localization.OnLanguageChanged += _ => notificationCount++;
            LogAssert.Expect(LogType.Warning, "Missing es translation for key <fallback>. English fallback is used.");

            var changed = _localization.SetLanguage(LanguageCode.es);

            Assert.That(changed, Is.True);
            Assert.That(_localization.ActiveDictionaryLangCode, Is.EqualTo(LanguageCode.es));
            Assert.That(_localization.TryGet("greeting", out var greeting), Is.True);
            Assert.That(greeting, Is.EqualTo("Hola"));
            Assert.That(_localization.TryGet("fallback", out var fallback), Is.True);
            Assert.That(fallback, Is.EqualTo("English fallback"));
            Assert.That(notificationCount, Is.EqualTo(1));
            CollectionAssert.AreEqual(
                new[] { "English", "Español" },
                _localization.DictionaryNames.ToArray());
        }

        [Test]
        public void SetLanguage_ReturnsFalseForUnsupportedLanguage()
        {
            LogAssert.Expect(LogType.Warning, "Language <ru> is not present in the localization dictionary.");

            Assert.That(_localization.SetLanguage(LanguageCode.ru), Is.False);
            Assert.That(_localization.ActiveDictionaryLangCode, Is.EqualTo(LanguageCode.en));
        }
    }
}
