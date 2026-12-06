namespace MLoc.Editor.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;
    using MLoc;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;

    public class LocalizationSubscriberTests
    {
        private Action<Exception> _previousReporter;

        [SetUp]
        public void SetUp()
        {
            _previousReporter = MLoc.MyLocalization.SubscriberExceptionReporter;
            MLoc.MyLocalization.SubscriberExceptionReporter = null;
        }

        [TearDown]
        public void TearDown() => MLoc.MyLocalization.SubscriberExceptionReporter = _previousReporter;

        [TestCase("Dictionary")]
        [TestCase("Language")]
        [TestCase("Preview")]
        [TestCase("Refresh")]
        public void SubscriberFailureIsLoggedAsErrorAndDoesNotStopNotifications(string notification)
        {
            const string json = "{\"Meta\":{},\"localization\":{\"language.name\":{\"en\":\"English\",\"ru\":\"Russian\"},\"test\":{\"en\":\"Hello\",\"ru\":\"Hi\"}}}";
            var localization = new MLoc.MyLocalization();
            Assert.That(localization.TryApplyDictionary(json, LanguageCode.en, out var result), Is.True, string.Join("; ", result.Errors));
            var calls = new List<string>();
            var values = new List<object>();
            var logs = new List<(string message, LogType type)>();
            var failure = new InvalidOperationException("Localization subscriber test failure.");
            Subscribe(localization, notification, value => { calls.Add("before"); values.Add(value); });
            Subscribe(localization, notification, _ => { calls.Add("throw"); throw failure; });
            Subscribe(localization, notification, value => { calls.Add("after"); values.Add(value); });
            Application.LogCallback capture = (message, _, type) => logs.Add((message, type));
            Application.logMessageReceived += capture;
            try
            {
                LogAssert.Expect(LogType.Error, new Regex("InvalidOperationException: " + Regex.Escape(failure.Message)));
                Assert.DoesNotThrow(() => Notify(localization, notification));
            }
            finally
            {
                Application.logMessageReceived -= capture;
            }

            Assert.That(calls, Is.EqualTo(new[] { "before", "throw", "after" }));
            Assert.That(values.Count, Is.EqualTo(2));
            if (notification == "Preview")
                Assert.That(values, Is.EqualTo(new object[] { LanguageCode.ru, LanguageCode.ru }));
            else
                Assert.That(values, Is.All.SameAs(localization.Dictionary));
            Assert.That(logs.Exists(log => log.type == LogType.Exception), Is.False);
            Assert.That(logs.Exists(log => log.type == LogType.Error && log.message.Contains(failure.ToString())), Is.True);
            Assert.That(failure.StackTrace, Does.Contain(nameof(SubscriberFailureIsLoggedAsErrorAndDoesNotStopNotifications)));
        }

        [TestCase("Dictionary")]
        [TestCase("Language")]
        [TestCase("Preview")]
        [TestCase("Refresh")]
        public void CustomReporterReceivesTheOriginalExceptionAndNotificationsContinue(string notification)
        {
            var localization = CreateLocalization();
            var failure = new InvalidOperationException("Handled subscriber failure.");
            var reported = new List<Exception>();
            var notified = false;
            MLoc.MyLocalization.SubscriberExceptionReporter = reported.Add;
            Subscribe(localization, notification, _ => throw failure);
            Subscribe(localization, notification, _ => notified = true);

            Assert.DoesNotThrow(() => Notify(localization, notification));

            Assert.That(reported, Is.EqualTo(new[] { failure }));
            Assert.That(notified, Is.True);
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase("Dictionary")]
        [TestCase("Language")]
        [TestCase("Preview")]
        [TestCase("Refresh")]
        public void FailingReporterLogsBothErrorsAndNotificationsContinue(string notification)
        {
            var localization = CreateLocalization();
            var failure = new InvalidOperationException("Original subscriber failure.");
            var reportingFailure = new InvalidOperationException("Reporter failure.");
            var notified = false;
            MLoc.MyLocalization.SubscriberExceptionReporter = _ => throw reportingFailure;
            Subscribe(localization, notification, _ => throw failure);
            Subscribe(localization, notification, _ => notified = true);
            LogAssert.Expect(LogType.Error, new Regex("InvalidOperationException: " + Regex.Escape(failure.Message)));
            LogAssert.Expect(LogType.Error, new Regex("Unable to report localization subscriber exception: .*" + Regex.Escape(reportingFailure.Message)));

            Assert.DoesNotThrow(() => Notify(localization, notification));

            Assert.That(notified, Is.True);
            LogAssert.NoUnexpectedReceived();
        }

        private static MLoc.MyLocalization CreateLocalization()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"language.name\":{\"en\":\"English\",\"ru\":\"Russian\"},\"test\":{\"en\":\"Hello\",\"ru\":\"Hi\"}}}";
            var localization = new MLoc.MyLocalization();
            Assert.That(localization.TryApplyDictionary(json, LanguageCode.en, out var result), Is.True, string.Join("; ", result.Errors));
            return localization;
        }

        private static void Subscribe(MLoc.MyLocalization localization, string notification, Action<object> subscriber)
        {
            switch (notification)
            {
                case "Dictionary":
                case "Refresh": localization.OnDictionaryChanged += dictionary => subscriber(dictionary); break;
                case "Language": localization.OnLanguageChanged += dictionary => subscriber(dictionary); break;
                case "Preview": localization.OnPreviewLanguageChanged += language => subscriber(language); break;
                default: throw new ArgumentOutOfRangeException(nameof(notification));
            }
        }

        private static void Notify(MLoc.MyLocalization localization, string notification)
        {
            switch (notification)
            {
                case "Dictionary": localization.NotifyDictionaryChanged(localization.Dictionary); break;
                case "Language": Assert.That(localization.SetLanguage(LanguageCode.ru), Is.True); break;
                case "Preview": Assert.That(localization.SetPreviewLanguage(LanguageCode.ru), Is.True); break;
                case "Refresh": Assert.That(localization.RefreshLocalization(), Is.True); break;
                default: throw new ArgumentOutOfRangeException(nameof(notification));
            }
        }
    }
}
