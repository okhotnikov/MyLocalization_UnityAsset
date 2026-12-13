namespace MLoc.Editor.Tests
{
    using System;
    using System.Collections.Generic;
    using MLoc.Services;
    using Newtonsoft.Json.Linq;
    using NUnit.Framework;
    using UnityEngine.UIElements;

    public class LocalizationWorkspaceTests
    {
        [Test]
        public void UnchangedSheetReportsCyclesOnceWithoutFlaggingValidChains()
        {
            var parser = new GoogleSheetParser();
            Assert.That(parser.TryParse(new List<List<object>>
            {
                new(), new() { "key", "EN" }, new() { "language.name", "English" },
                new() { "alias", "$a" }, new() { "a", "$b" }, new() { "b", "$a" },
                new() { "self", "$self" }, new() { "missing", "$absent" },
                new() { "first", "$next" }, new() { "next", "$last" }, new() { "last", "Text" }
            }, out var rows), Is.True);
            var current = new JObject { ["Meta"] = new JObject(), ["localization"] = JObject.FromObject(rows) };
            var report = MyLocalizationEditorWindow.BuildImportReport(current, rows, parser);

            Assert.That(report.HasChanges, Is.False);
            Assert.That(report.Severity, Is.EqualTo(LocalizationImportSeverity.Critical));
            CollectionAssert.AreEqual(new[] { "a -> b (cycle)", "b -> a (cycle)", "missing -> absent", "self -> self (cycle)" },
                report.BrokenReferences);
        }

        [Test]
        public void FormatUpgradeRequiresReviewEvenWhenAllValuesMatch()
        {
            var parser = new GoogleSheetParser();
            Assert.That(parser.TryParse(new List<List<object>>
            {
                new(), new() { "key", "en" }, new() { "language.name", "English" }, new() { "blank" }
            }, out var rows), Is.True);
            var report = MyLocalizationEditorWindow.BuildImportReport(JObject.FromObject(rows), rows, parser);
            Assert.That(report.RequiresFormatUpdate, Is.True);
            Assert.That(report.HasChanges, Is.True);
            Assert.That(report.ChangedKeys, Is.Empty);
            Assert.That(report.MissingTranslations, Has.Count.EqualTo(1));
            Assert.That(report.MissingTranslations[0], Does.StartWith("blank"));
        }

        [TestCase("other", "en", "English")]
        [TestCase("language.name", "en", " ")]
        [TestCase("language.name", "unknown", "Unknown")]
        public void InvalidLanguageTableIsRejectedBeforeWriting(string key, string code, string name)
        {
            var data = new Dictionary<string, Dictionary<string, string>> { [key] = new() { [code] = name } };
            Assert.Throws<ArgumentException>(() => GoogleSheetParser.ValidateLanguages(data));
        }

        [Test]
        public void MissingSavedPreviewFallsBackToAnAvailableLanguage()
        {
            var service = new MyLocalization();
            const string json = "{'Meta':{},'localization':{'language.name':{'ru':'Russian'}}}";
            Assert.That(service.TryApplyDictionary(json, LanguageCode.ru, out _), Is.True);
            MyLocalizationEditorInspector.RestorePreviewLanguage(service, LanguageCode.es);
            Assert.That(service.PreviewLanguageCode, Is.EqualTo(LanguageCode.ru));
        }

        [Test]
        public void InspectorUsesPreviewAndResolvesReferencesWithoutChangingTheActiveLanguage()
        {
            var service = new MyLocalization();
            const string json = @"{'Meta':{},'localization':{
                'language.name':{'en':'English','ru':'Russian'}, 'alias':{'en':'$menu'},
                'menu':{'en':'Play','ru':'Start'}, 'fallback':{'en':'Settings'}}}";
            Assert.That(service.TryApplyDictionary(json, LanguageCode.en, out _), Is.True);
            Assert.That(service.SetPreviewLanguage(LanguageCode.ru), Is.True);
            var dropdown = new CustomDropDown();
            MyLocalizationTargetDataPropertyDrawer.PopulateKeys(dropdown, service);

            Assert.That(dropdown.SetValue("alias"), Is.True);
            Assert.That(dropdown.Q<Label>(className: "dropdown-selected-text").text, Is.EqualTo("Start"));
            Assert.That(dropdown.SetValue("fallback"), Is.True);
            Assert.That(dropdown.Q<Label>(className: "dropdown-selected-text").text, Is.EqualTo("Settings"));
            Assert.That(service.GetLocalized("alias"), Is.EqualTo("Play"));
        }

        [Test]
        public void CharsetUsesLiteralDatesAndSkipsReferencesWithNormalizedEnglishHeaders()
        {
            const string json = @"{'Meta':{},'localization':{
                'date':{'EN':'2026-01-02T03:04:05Z'}, 'link':{'EN':'$date'}}}";
            Assert.That(LocalizationCharsetBuilder.Extract(json, "en"), Is.EqualTo(" -0123456:TZ"));
        }
    }
}
