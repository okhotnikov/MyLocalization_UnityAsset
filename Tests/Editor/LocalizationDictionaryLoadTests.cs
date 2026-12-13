namespace MLoc.Editor.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Reflection;
    using System.Text;
    using MLoc;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;

    public class LocalizationDictionaryLoadTests
    {
        [Test]
        public void DateLikeTextIsPreservedInLocalAndDownloadedDictionaries()
        {
            const string date = "2026-01-02T03:04:05+04:00";
            const string json = "{'Meta':{},'localization':{'language.name':{'en':'English'},'text':{'en':'" + date + "'}}}";
            var local = Utils.JsonUtils.GetJsonFromBytes(Encoding.UTF8.GetBytes(json), false);
            Assert.That(local["localization"]["text"]["en"].Type, Is.EqualTo(Newtonsoft.Json.Linq.JTokenType.String));
            Assert.That(local["localization"]["text"]["en"].ToString(), Is.EqualTo(date));

            var service = new MyLocalization();
            Assert.That(service.TryApplyDictionary(json, out _), Is.True);
            Assert.That(service.GetLocalized("text"), Is.EqualTo(date));
            Assert.That(service.TryApplyDictionary(json + "{}", out _), Is.False);
        }

        [TestCase("i\u0441", LanguageCode.@is)]
        [TestCase(" PT-br ", LanguageCode.pt)]
        [TestCase("ZH-cn", LanguageCode.zh_Hans)]
        [TestCase("RU", LanguageCode.ru)]
        public void AcceptedHeadersAlsoResolveValuesAndReferences(string column, LanguageCode language)
        {
            var json = @"{'Meta':{},'localization':{
                'language.name':{'EN':'English','column':'Native'},
                'title':{'EN':'Title','column':'Translated'},
                'link':{'EN':'$title'},'other':{'EN':'Fallback'}}}".Replace("column", column);
            var service = new MyLocalization();
            Assert.That(service.TryApplyDictionary(json, language, out _), Is.True);
            Assert.That(service.GetLocalized("title"), Is.EqualTo("Translated"));
            Assert.That(service.GetLocalized("link"), Is.EqualTo("Translated"));
            Assert.That(service.GetLocalized("other"), Is.EqualTo("Fallback"));
            Assert.That(service.TryGet(language, "link", out var preview), Is.True);
            Assert.That(preview, Is.EqualTo("Translated"));
        }

        [TestCase("{\"broken\":")]
        [TestCase("")]
        public void InvalidDictionaryReturnsNullAndLogsCauseAsError(string json)
        {
            var failure = Assert.Throws<TargetInvocationException>(() => Invoke(typeof(MLoc.Utils.JsonUtils), "GetJsonFromBytes", Encoding.UTF8.GetBytes(json), false)).InnerException;
            var expectedMessage = $"{MLoc.Settings.DictionaryFileName} is corrupted. Falling back to default dictionary. {failure.Message}";
            var logs = new List<(string message, LogType type)>();
            Application.LogCallback capture = (message, _, type) => logs.Add((message, type));
            WithDictionary(json, () =>
            {
                Application.logMessageReceived += capture;
                try
                {
                    LogAssert.Expect(LogType.Error, expectedMessage);
                    Assert.That(LoadDictionaryJson(), Is.Null);
                }
                finally
                {
                    Application.logMessageReceived -= capture;
                }
            });

            Assert.That(logs.Count, Is.EqualTo(1));
            Assert.That(logs[0].type, Is.EqualTo(LogType.Error));
            Assert.That(logs[0].message, Is.EqualTo(expectedMessage));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ValidDictionaryReturnsParsedObject()
        {
            WithDictionary("{\"test\":\"value\"}", () =>
            {
                var dictionary = LoadDictionaryJson();
                Assert.That(dictionary, Is.Not.Null);
                Assert.That(dictionary.ToString(), Does.Contain("\"test\"").And.Contain("\"value\""));
                LogAssert.NoUnexpectedReceived();
            });
        }

        [Test]
        public void MissingDictionaryReturnsNullAndPreservesWarnings()
        {
            WithDictionary(null, () =>
            {
                var warning = $"{MLoc.Settings.DictionaryFileName} not found or empty.";
                LogAssert.Expect(LogType.Warning, warning);
                LogAssert.Expect(LogType.Warning, warning);
                Assert.That(LoadDictionaryJson(), Is.Null);
                LogAssert.NoUnexpectedReceived();
            });
        }

        private static object LoadDictionaryJson() => Invoke(typeof(MLoc.MyLocalization), "LoadDictionaryJson");

        private static object Invoke(Type type, string method, params object[] args) => type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);

        private static void WithDictionary(string json, Action assertion)
        {
            var previousDirectory = Directory.GetCurrentDirectory();
            var temporaryDirectory = Path.Combine(Path.GetTempPath(), "LocalizationDictionaryLoadTests-" + Guid.NewGuid().ToString("N"));
            try
            {
                // The Editor resolves this relative path from the current directory; keep the project asset untouched.
                var dictionaryPath = Path.Combine(temporaryDirectory, MLoc.Settings.DictionaryAssetsFilePath);
                Directory.CreateDirectory(Path.GetDirectoryName(dictionaryPath));
                if (json != null)
                    File.WriteAllText(dictionaryPath, json);

                Directory.SetCurrentDirectory(temporaryDirectory);
                assertion();
            }
            finally
            {
                Directory.SetCurrentDirectory(previousDirectory);
                if (Directory.Exists(temporaryDirectory))
                    Directory.Delete(temporaryDirectory, true);
            }
        }
    }
}
