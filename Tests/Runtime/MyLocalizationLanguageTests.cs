namespace MLoc.Tests
{
    using System.Linq;
    using System.Text;
    using Newtonsoft.Json.Linq;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;

    public class MyLocalizationLanguageTests
    {
        private const string DictionaryJson = @"{
            'language.name': { 'en': 'English', 'es': 'Espa\u00F1ol' },
            'greeting': { 'en': 'Hello', 'es': 'Hola' },
            'fallback': { 'en': 'English fallback' }
        }";

        private MyLocalization _localization;

        [SetUp]
        public void SetUp()
        {
            _localization = new MyLocalization();
            _localization.ApplyDictionary(CreateDictionaryRoot(DictionaryJson));
        }

        [Test]
        public void ApplyDictionary_ExposesOrderedNativeLanguageNames()
        {
            Assert.That(_localization.IsLoaded, Is.True);
            Assert.That(_localization.IsSynced, Is.True);
            CollectionAssert.AreEqual(
                new[] { LanguageCode.en, LanguageCode.es },
                _localization.DictionaryLangCodes.ToArray());
            CollectionAssert.AreEqual(
                new[] { "English", "Espa\u00F1ol" },
                _localization.DictionaryNames.ToArray());

            Assert.That(_localization.SupportedLanguages, Has.Count.EqualTo(2));
            Assert.That(_localization.SupportedLanguages[0].Code, Is.EqualTo(LanguageCode.en));
            Assert.That(_localization.SupportedLanguages[0].NativeName, Is.EqualTo("English"));
            Assert.That(_localization.SupportedLanguages[1].Code, Is.EqualTo(LanguageCode.es));
            Assert.That(_localization.SupportedLanguages[1].NativeName, Is.EqualTo("Espa\u00F1ol"));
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
                new[] { "English", "Espa\u00F1ol" },
                _localization.DictionaryNames.ToArray());
        }

        [Test]
        public void SetLanguage_ReturnsFalseForUnsupportedLanguage()
        {
            LogAssert.Expect(LogType.Warning, "Language <ru> is not present in the localization dictionary.");

            Assert.That(_localization.SetLanguage(LanguageCode.ru), Is.False);
            Assert.That(_localization.ActiveDictionaryLangCode, Is.EqualTo(LanguageCode.en));
        }

        [Test]
        public void SetLanguage_DoesNotNotifyWhenLanguageIsAlreadyActive()
        {
            var notificationCount = 0;
            _localization.OnLanguageChanged += _ => notificationCount++;

            Assert.That(_localization.SetLanguage(LanguageCode.en), Is.True);
            Assert.That(notificationCount, Is.Zero);
        }

        [Test]
        public void TryApplyDictionary_ReplacesRuntimeDictionaryAndRefreshesSubscribers()
        {
            const string updatedJson = @"{
                'language.name': { 'en': 'English', 'es': 'Espa\u00F1ol' },
                'greeting': { 'en': 'Updated', 'es': 'Actualizado' }
            }";
            var notificationCount = 0;
            _localization.OnDictionaryChanged += _ => notificationCount++;

            var applied = _localization.TryApplyDictionary(
                Encoding.UTF8.GetBytes(CreateDictionaryJson(updatedJson)),
                LanguageCode.es,
                out var result);

            Assert.That(applied, Is.True);
            Assert.That(result.Success, Is.True);
            Assert.That(result.AppliedLanguage, Is.EqualTo(LanguageCode.es));
            Assert.That(result.EntryCount, Is.EqualTo(2));
            Assert.That(result.Errors, Is.Empty);
            Assert.That(notificationCount, Is.EqualTo(1));
            Assert.That(_localization.ActiveDictionaryLangCode, Is.EqualTo(LanguageCode.es));
            Assert.That(_localization.TryGet("greeting", out var greeting), Is.True);
            Assert.That(greeting, Is.EqualTo("Actualizado"));
            Assert.That(_localization.TryGet(LanguageCode.en, "greeting", out var englishGreeting), Is.True);
            Assert.That(englishGreeting, Is.EqualTo("Updated"));
        }

        [Test]
        public void TryApplyDictionary_InvalidUpdateKeepsCurrentRuntimeDictionary()
        {
            const string invalidJson = @"{
                'language.name': { 'en': 'English' },
                'broken': { 'en': '$missing' }
            }";
            var notificationCount = 0;
            _localization.OnDictionaryChanged += _ => notificationCount++;

            var applied = _localization.TryApplyDictionary(
                CreateDictionaryJson(invalidJson),
                LanguageCode.en,
                out var result);

            Assert.That(applied, Is.False);
            Assert.That(result.Success, Is.False);
            Assert.That(result.Errors, Is.Not.Empty);
            Assert.That(notificationCount, Is.Zero);
            Assert.That(_localization.ActiveDictionaryLangCode, Is.EqualTo(LanguageCode.en));
            Assert.That(_localization.TryGet("greeting", out var greeting), Is.True);
            Assert.That(greeting, Is.EqualTo("Hello"));
            CollectionAssert.AreEqual(
                new[] { "English", "Espa\u00F1ol" },
                _localization.DictionaryNames.ToArray());
        }

        [Test]
        public void TryApplyDictionary_UnsupportedRequestedLanguageKeepsCurrentDictionary()
        {
            const string downloadedJson = @"{
                'language.name': { 'en': 'English', 'es': 'Espa\u00F1ol' },
                'greeting': { 'en': 'Updated', 'es': 'Actualizado' }
            }";

            var applied = _localization.TryApplyDictionary(
                CreateDictionaryJson(downloadedJson),
                LanguageCode.ru,
                out var result);

            Assert.That(applied, Is.False);
            Assert.That(result.Success, Is.False);
            Assert.That(result.Errors, Has.Some.Contains("Language <ru>"));
            Assert.That(_localization.ActiveDictionaryLangCode, Is.EqualTo(LanguageCode.en));
            Assert.That(_localization.TryGet("greeting", out var greeting), Is.True);
            Assert.That(greeting, Is.EqualTo("Hello"));
        }

        [Test]
        public void RefreshLocalization_NotifiesSubscribersOnce()
        {
            var notificationCount = 0;
            _localization.OnDictionaryChanged += _ => notificationCount++;

            Assert.That(_localization.RefreshLocalization(), Is.True);
            Assert.That(notificationCount, Is.EqualTo(1));
        }

        [Test]
        public void SetPreviewLanguage_DoesNotChangeActiveRuntimeDictionary()
        {
            var notificationCount = 0;
            _localization.OnPreviewLanguageChanged += _ => notificationCount++;

            var changed = _localization.SetPreviewLanguage(LanguageCode.es);

            Assert.That(changed, Is.True);
            Assert.That(_localization.PreviewLanguageCode, Is.EqualTo(LanguageCode.es));
            Assert.That(_localization.ActiveDictionaryLangCode, Is.EqualTo(LanguageCode.en));
            Assert.That(_localization.TryGet("greeting", out var activeGreeting), Is.True);
            Assert.That(activeGreeting, Is.EqualTo("Hello"));
            Assert.That(_localization.TryGet(LanguageCode.es, "greeting", out var previewGreeting), Is.True);
            Assert.That(previewGreeting, Is.EqualTo("Hola"));
            Assert.That(notificationCount, Is.EqualTo(1));
        }

        [Test]
        public void TryApplyDictionary_RejectsLegacyRootWithoutMetadataContainer()
        {
            var applied = _localization.TryApplyDictionary(DictionaryJson, out var result);

            Assert.That(applied, Is.False);
            Assert.That(result.Success, Is.False);
            Assert.That(result.Errors, Has.Some.Contains(Settings.MetadataKey));
            Assert.That(result.Errors, Has.Some.Contains(Settings.LocalizationKey));
            Assert.That(_localization.TryGet("greeting", out var greeting), Is.True);
            Assert.That(greeting, Is.EqualTo("Hello"));
        }

        private static string CreateDictionaryJson(string localizationJson) =>
            CreateDictionaryRoot(localizationJson).ToString(Newtonsoft.Json.Formatting.None);

        private static JObject CreateDictionaryRoot(string localizationJson) => new()
        {
            [Settings.MetadataKey] = new JObject
            {
                ["hash"] = "test-hash",
                ["timestamp"] = "2026-09-22T00:00:00Z"
            },
            [Settings.LocalizationKey] = JObject.Parse(localizationJson)
        };
    }
}
