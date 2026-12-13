namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using UnityEditor;
    using UnityEngine;
    using UnityEngine.UIElements;

    internal enum LocalizationImportDecision
    {
        Close,
        Cancel,
        Import
    }

    internal enum LocalizationImportSeverity
    {
        Ready,
        Warning,
        Critical
    }

    internal enum LocalizationImportIssue
    {
        AddedKeys,
        ChangedKeys,
        RemovedKeys,
        MissingTranslations,
        DuplicateKeys,
        SkippedRows,
        BrokenReferences,
        UnsupportedLanguages
    }

    internal sealed class LocalizationImportReport
    {
        public int CurrentKeyCount { get; set; }
        public int CurrentLanguageCount { get; set; }
        public int IncomingKeyCount { get; set; }
        public int IncomingLanguageCount { get; set; }

        public List<string> AddedKeys { get; set; } = new();
        public List<string> ChangedKeys { get; set; } = new();
        public List<string> RemovedKeys { get; set; } = new();
        public List<string> MissingTranslations { get; set; } = new();
        public List<string> DuplicateKeys { get; set; } = new();
        public List<string> SkippedRows { get; set; } = new();
        public List<string> BrokenReferences { get; set; } = new();
        public List<string> UnsupportedLanguages { get; set; } = new();
        public string FailureMessage { get; private set; }

        public bool IsFailure => !string.IsNullOrWhiteSpace(FailureMessage);
        public bool RequiresFormatUpdate { get; set; }
        public bool HasChanges => RequiresFormatUpdate || AddedKeys.Count > 0 || ChangedKeys.Count > 0 || RemovedKeys.Count > 0;

        public LocalizationImportSeverity Severity
        {
            get
            {
                if (IsFailure || DuplicateKeys.Count > 0 || BrokenReferences.Count > 0)
                    return LocalizationImportSeverity.Critical;

                if (MissingTranslations.Count > 0 || SkippedRows.Count > 0 || UnsupportedLanguages.Count > 0)
                    return LocalizationImportSeverity.Warning;

                return LocalizationImportSeverity.Ready;
            }
        }

        public static LocalizationImportReport CreateFailure(string message)
        {
            return new LocalizationImportReport
            {
                FailureMessage = string.IsNullOrWhiteSpace(message)
                    ? "An unknown error interrupted the Google Sheets import."
                    : message
            };
        }
    }

    internal sealed class MyLocalizationImportReportWindow : EditorWindow
    {
        private const string ReportAssetPath =
            "Packages/com.eokhotnikov.mylocalization/Editor/uxml/ML_ImportReport.uxml";
        private const int MaximumVisibleDetailItems = 250;

        private readonly Dictionary<LocalizationImportIssue, Button> _issueRows = new();
        private readonly Dictionary<LocalizationImportIssue, IReadOnlyList<string>> _issueItems = new();
        private readonly Dictionary<LocalizationImportIssue, string> _issueTitles = new();
        private readonly Dictionary<LocalizationImportIssue, string> _issueDescriptions = new();

        private LocalizationImportReport _report;
        private LocalizationImportDecision _decision = LocalizationImportDecision.Cancel;
        private LocalizationImportIssue _selectedIssue;
        private Label _detailsTitle;
        private Label _detailsSummary;
        private VisualElement _detailsList;
        private Button _copyDetailsButton;

        public static LocalizationImportDecision ShowReport(LocalizationImportReport report)
        {
            var window = CreateInstance<MyLocalizationImportReportWindow>();
            var size = new Vector2(760f, 690f);
            var mainWindow = EditorGUIUtility.GetMainWindowPosition();

            window._report = report ?? throw new ArgumentNullException(nameof(report));
            window.titleContent = new GUIContent("Localization import report");
            window.minSize = size;
            window.maxSize = size;
            window.position = new Rect(
                mainWindow.x + Mathf.Max(0f, (mainWindow.width - size.x) * 0.5f),
                mainWindow.y + Mathf.Max(0f, (mainWindow.height - size.y) * 0.5f),
                size.x,
                size.y);
            window.ShowModalUtility();
            return window._decision;
        }

        private void CreateGUI()
        {
            var viewAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ReportAssetPath);
            if (viewAsset == null)
            {
                rootVisualElement.Add(new Label("Localization import report UI could not be loaded."));
                return;
            }

            viewAsset.CloneTree(rootVisualElement);
            var reportRoot = rootVisualElement.Q<VisualElement>("reportRoot");
            reportRoot.AddToClassList(EditorGUIUtility.isProSkin ? "ml-theme--dark" : "ml-theme--light");
            reportRoot.AddToClassList(GetReportSeverityClass(_report.Severity));

            BindHeader();
            BindSnapshot();
            BindValidationRows();
            BindDetails();
            BindFooter();
        }

        private void BindHeader()
        {
            var eyebrow = rootVisualElement.Q<Label>("severityEyebrow");
            var title = rootVisualElement.Q<Label>("reportTitle");
            var summary = rootVisualElement.Q<Label>("reportSummary");
            var status = rootVisualElement.Q<Label>("reportStatus");

            if (_report.IsFailure)
            {
                eyebrow.text = "GOOGLE SHEETS \u00B7 IMPORT INTERRUPTED";
                title.text = "Localization import failed";
                summary.text = "Review the error details below before retrying.";
                status.text = "CRITICAL";
                return;
            }

            eyebrow.text = "GOOGLE SHEETS \u00B7 IMPORT REPORT";
            if (!_report.HasChanges)
            {
                title.text = "No dictionary changes";
                summary.text = "The worksheet still has validation issues. Select a row for details.";
                status.text = _report.Severity == LocalizationImportSeverity.Critical ? "CRITICAL" : "REVIEW";
                return;
            }

            switch (_report.Severity)
            {
                case LocalizationImportSeverity.Critical:
                    title.text = "Critical issues found";
                    summary.text = "Import is possible, but the highlighted data can resolve to incorrect text.";
                    status.text = "CRITICAL";
                    break;
                case LocalizationImportSeverity.Warning:
                    title.text = "Review before importing";
                    summary.text = "Import is possible, but incomplete or unsupported data needs attention.";
                    status.text = "REVIEW";
                    break;
                default:
                    title.text = "Ready to import";
                    summary.text = _report.RequiresFormatUpdate
                        ? "Import will create a dictionary in the current format."
                        : "No validation issues found. Review the changes before importing.";
                    status.text = "READY";
                    break;
            }
        }

        private void BindSnapshot()
        {
            SetSnapshotValue("currentKeysValue", _report.IsFailure ? "\u2014" : _report.CurrentKeyCount.ToString("N0"));
            SetSnapshotValue("incomingKeysValue", _report.IsFailure ? "\u2014" : _report.IncomingKeyCount.ToString("N0"));
            SetSnapshotValue("currentLanguagesValue", _report.IsFailure ? "\u2014" : _report.CurrentLanguageCount.ToString("N0"));
            SetSnapshotValue("incomingLanguagesValue", _report.IsFailure ? "\u2014" : _report.IncomingLanguageCount.ToString("N0"));

            BindChangeValue(
                "addedChange", "addedValue", LocalizationImportIssue.AddedKeys,
                "Added keys", _report.AddedKeys, "ml-report-change--added");
            BindChangeValue(
                "changedChange", "changedValue", LocalizationImportIssue.ChangedKeys,
                "Changed keys", _report.ChangedKeys, "ml-report-change--changed");
            BindChangeValue(
                "removedChange", "removedValue", LocalizationImportIssue.RemovedKeys,
                "Removed keys", _report.RemovedKeys, "ml-report-change--removed");
        }

        private void BindValidationRows()
        {
            if (_report.IsFailure)
            {
                BindUncheckedValidationRow("missingRow", "missingCount", "missingSample", LocalizationImportIssue.MissingTranslations, "Missing translations");
                BindUncheckedValidationRow("duplicateRow", "duplicateCount", "duplicateSample", LocalizationImportIssue.DuplicateKeys, "Duplicate keys");
                BindUncheckedValidationRow("skippedRow", "skippedCount", "skippedSample", LocalizationImportIssue.SkippedRows, "Skipped rows");
                BindUncheckedValidationRow("brokenRow", "brokenCount", "brokenSample", LocalizationImportIssue.BrokenReferences, "Broken references");
                BindUncheckedValidationRow("unsupportedRow", "unsupportedCount", "unsupportedSample", LocalizationImportIssue.UnsupportedLanguages, "Unsupported languages");
                return;
            }

            BindValidationRow(
                "missingRow", "missingCount", "missingSample",
                LocalizationImportIssue.MissingTranslations,
                "Missing translations",
                _report.MissingTranslations,
                LocalizationImportSeverity.Warning,
                "Every supported language cell contains a translation.",
                "Empty cell");
            BindValidationRow(
                "duplicateRow", "duplicateCount", "duplicateSample",
                LocalizationImportIssue.DuplicateKeys,
                "Duplicate keys",
                _report.DuplicateKeys,
                LocalizationImportSeverity.Critical,
                "Every localization key is unique.",
                "Duplicate key");
            BindValidationRow(
                "skippedRow", "skippedCount", "skippedSample",
                LocalizationImportIssue.SkippedRows,
                "Skipped rows",
                _report.SkippedRows,
                LocalizationImportSeverity.Warning,
                "No empty-key rows were ignored.",
                "Ignored");
            BindValidationRow(
                "brokenRow", "brokenCount", "brokenSample",
                LocalizationImportIssue.BrokenReferences,
                "Broken references",
                _report.BrokenReferences,
                LocalizationImportSeverity.Critical,
                "All references resolve without cycles.",
                "Broken");
            BindValidationRow(
                "unsupportedRow", "unsupportedCount", "unsupportedSample",
                LocalizationImportIssue.UnsupportedLanguages,
                "Unsupported languages",
                _report.UnsupportedLanguages,
                LocalizationImportSeverity.Warning,
                "Every language column is recognized by the package.",
                "Unsupported");
        }

        private void BindValidationRow(
            string rowName,
            string countName,
            string sampleName,
            LocalizationImportIssue issue,
            string title,
            IReadOnlyList<string> items,
            LocalizationImportSeverity issueSeverity,
            string successMessage,
            string samplePrefix)
        {
            var row = rootVisualElement.Q<Button>(rowName);
            var count = rootVisualElement.Q<Label>(countName);
            var sample = rootVisualElement.Q<Label>(sampleName);
            var hasIssue = items.Count > 0;

            count.text = hasIssue
                ? $"{items.Count:N0} {(items.Count == 1 ? "ISSUE" : "ISSUES")}"
                : "OK";
            sample.text = hasIssue ? $"{samplePrefix}: {items[0]}" : successMessage;
            row.AddToClassList(hasIssue
                ? GetValidationSeverityClass(issueSeverity)
                : "ml-report-check-row--success");

            RegisterIssueRow(row, issue, title, items, GetIssueDescription(issue));
        }

        private void BindUncheckedValidationRow(
            string rowName,
            string countName,
            string sampleName,
            LocalizationImportIssue issue,
            string title)
        {
            var row = rootVisualElement.Q<Button>(rowName);
            rootVisualElement.Q<Label>(countName).text = "\u2014";
            rootVisualElement.Q<Label>(sampleName).text = "Not checked because the import was interrupted.";
            row.AddToClassList("ml-report-check-row--unchecked");
            row.SetEnabled(false);
            RegisterIssueRow(row, issue, title, Array.Empty<string>(), GetIssueDescription(issue));
        }

        private void RegisterIssueRow(
            Button row,
            LocalizationImportIssue issue,
            string title,
            IReadOnlyList<string> items,
            string description)
        {
            _issueRows[issue] = row;
            _issueItems[issue] = items;
            _issueTitles[issue] = title;
            _issueDescriptions[issue] = description;
            row.clicked += () => SelectIssue(issue);
        }

        private void BindDetails()
        {
            _detailsTitle = rootVisualElement.Q<Label>("detailsTitle");
            _detailsSummary = rootVisualElement.Q<Label>("detailsSummary");
            _detailsList = rootVisualElement.Q<VisualElement>("detailsList");
            _copyDetailsButton = rootVisualElement.Q<Button>("copyDetailsButton");
            _copyDetailsButton.clicked += CopySelectedDetails;

            if (_report.IsFailure)
            {
                ShowFailureDetails();
                return;
            }

            SelectIssue(GetInitialIssue());
        }

        private void BindFooter()
        {
            var hint = rootVisualElement.Q<Label>("footerHint");
            var cancelButton = rootVisualElement.Q<Button>("cancelButton");
            var primaryButton = rootVisualElement.Q<Button>("primaryButton");

            if (!_report.HasChanges || _report.IsFailure)
            {
                hint.text = _report.IsFailure
                    ? "Check the local dictionary before retrying."
                    : "There is nothing new to import.";
                cancelButton.style.visibility = Visibility.Hidden;
                primaryButton.text = "Close";
                primaryButton.clicked += () => CloseWithDecision(LocalizationImportDecision.Close);
                return;
            }

            cancelButton.clicked += () => CloseWithDecision(LocalizationImportDecision.Cancel);
            switch (_report.Severity)
            {
                case LocalizationImportSeverity.Critical:
                    hint.text = "Importing will replace the local dictionary despite critical issues.";
                    primaryButton.text = "Import anyway";
                    primaryButton.RemoveFromClassList("ml-button--primary");
                    primaryButton.AddToClassList("ml-button--danger");
                    break;
                case LocalizationImportSeverity.Warning:
                    hint.text = "Importing will replace the local dictionary with the warnings shown above.";
                    primaryButton.text = "Import with warnings";
                    primaryButton.RemoveFromClassList("ml-button--primary");
                    primaryButton.AddToClassList("ml-button--warning");
                    break;
                default:
                    hint.text = "Importing will replace the local dictionary with this reviewed version.";
                    primaryButton.text = "Import localization";
                    break;
            }

            primaryButton.clicked += () => CloseWithDecision(LocalizationImportDecision.Import);
        }

        private void SelectIssue(LocalizationImportIssue issue)
        {
            _selectedIssue = issue;
            foreach (var pair in _issueRows)
            {
                var selected = pair.Key == issue;
                pair.Value.EnableInClassList(
                    "ml-report-check-row--selected",
                    selected && pair.Value.ClassListContains("ml-report-check-row"));
                pair.Value.EnableInClassList(
                    "ml-report-change--selected",
                    selected && pair.Value.ClassListContains("ml-report-change"));
            }

            var items = _issueItems[issue];
            _detailsTitle.text = $"{_issueTitles[issue]} \u00B7 {(items.Count == 0 ? "no issues" : items.Count.ToString("N0"))}";
            _detailsSummary.text = _issueDescriptions[issue];
            _detailsList.Clear();
            _copyDetailsButton.SetEnabled(items.Count > 0);

            if (items.Count == 0)
            {
                var emptyLabel = new Label("No affected entries.");
                emptyLabel.AddToClassList("ml-report-details-empty");
                _detailsList.Add(emptyLabel);
                return;
            }

            foreach (var item in items.Take(MaximumVisibleDetailItems))
            {
                var itemLabel = new Label(item);
                itemLabel.AddToClassList("ml-report-details-item");
                _detailsList.Add(itemLabel);
            }

            if (items.Count > MaximumVisibleDetailItems)
            {
                var remaining = new Label($"+ {items.Count - MaximumVisibleDetailItems:N0} more \u00B7 Copy details to get the complete list");
                remaining.AddToClassList("ml-report-details-more");
                _detailsList.Add(remaining);
            }
        }

        private void ShowFailureDetails()
        {
            _detailsTitle.text = "Import error";
            _detailsSummary.text = "Check the configuration and the Unity Console for details.";
            _detailsList.Clear();
            var errorLabel = new Label(_report.FailureMessage);
            errorLabel.AddToClassList("ml-report-details-item");
            errorLabel.AddToClassList("ml-report-details-item--critical");
            _detailsList.Add(errorLabel);
            _copyDetailsButton.SetEnabled(true);
        }

        private void CopySelectedDetails()
        {
            if (_report.IsFailure)
            {
                GUIUtility.systemCopyBuffer = _report.FailureMessage;
            }
            else
            {
                var items = _issueItems[_selectedIssue];
                if (items.Count == 0)
                    return;

                GUIUtility.systemCopyBuffer = string.Join(Environment.NewLine, items);
            }

            ShowNotification(new GUIContent("Details copied."));
        }

        private LocalizationImportIssue GetInitialIssue()
        {
            if (_report.DuplicateKeys.Count > 0)
                return LocalizationImportIssue.DuplicateKeys;
            if (_report.BrokenReferences.Count > 0)
                return LocalizationImportIssue.BrokenReferences;
            if (_report.MissingTranslations.Count > 0)
                return LocalizationImportIssue.MissingTranslations;
            if (_report.SkippedRows.Count > 0)
                return LocalizationImportIssue.SkippedRows;
            if (_report.UnsupportedLanguages.Count > 0)
                return LocalizationImportIssue.UnsupportedLanguages;
            if (_report.ChangedKeys.Count > 0)
                return LocalizationImportIssue.ChangedKeys;
            if (_report.AddedKeys.Count > 0)
                return LocalizationImportIssue.AddedKeys;
            if (_report.RemovedKeys.Count > 0)
                return LocalizationImportIssue.RemovedKeys;

            return LocalizationImportIssue.MissingTranslations;
        }

        private void CloseWithDecision(LocalizationImportDecision decision)
        {
            _decision = decision;
            Close();
        }

        private void SetSnapshotValue(string elementName, string value)
        {
            rootVisualElement.Q<Label>(elementName).text = value;
        }

        private void BindChangeValue(
            string containerName,
            string valueName,
            LocalizationImportIssue issue,
            string title,
            IReadOnlyList<string> items,
            string activeClass)
        {
            var button = rootVisualElement.Q<Button>(containerName);
            rootVisualElement.Q<Label>(valueName).text = _report.IsFailure ? "\u2014" : items.Count.ToString("N0");
            if (!_report.IsFailure && items.Count > 0)
                button.AddToClassList(activeClass);
            if (_report.IsFailure)
                button.SetEnabled(false);

            RegisterIssueRow(button, issue, title, items, GetIssueDescription(issue));
        }

        private static string GetIssueDescription(LocalizationImportIssue issue)
        {
            return issue switch
            {
                LocalizationImportIssue.AddedKeys =>
                    "These localization keys are new in Google Sheets and will be added to the local dictionary.",
                LocalizationImportIssue.ChangedKeys =>
                    "These existing localization keys contain one or more changed values.",
                LocalizationImportIssue.RemovedKeys =>
                    "These local localization keys are absent from Google Sheets and will be removed.",
                LocalizationImportIssue.MissingTranslations =>
                    "These key/language cells are empty and may show a fallback value or the key at runtime.",
                LocalizationImportIssue.DuplicateKeys =>
                    "The same key appears more than once in Google Sheets. The last worksheet row wins.",
                LocalizationImportIssue.SkippedRows =>
                    "These worksheet rows contain no localization key and were ignored.",
                LocalizationImportIssue.BrokenReferences =>
                    "These $key references point to localization keys that do not exist.",
                LocalizationImportIssue.UnsupportedLanguages =>
                    "These columns cannot be mapped to a language supported by the package.",
                _ => string.Empty
            };
        }

        private static string GetReportSeverityClass(LocalizationImportSeverity severity)
        {
            return severity switch
            {
                LocalizationImportSeverity.Warning => "ml-report--warning",
                LocalizationImportSeverity.Critical => "ml-report--critical",
                _ => "ml-report--ready"
            };
        }

        private static string GetValidationSeverityClass(LocalizationImportSeverity severity)
        {
            return severity == LocalizationImportSeverity.Critical
                ? "ml-report-check-row--critical"
                : "ml-report-check-row--warning";
        }
    }
}
