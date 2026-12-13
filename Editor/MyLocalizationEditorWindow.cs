[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MyLocalization.Editor.Tests")]

namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using MLoc.Editor.Data;
    using MLoc.Services;
    using Newtonsoft.Json.Linq;
    using UnityEditor;
    using UnityEngine;
    using UnityEngine.UIElements;

    public class MyLocalizationEditorWindow : EditorWindow
    {
        private const string GoogleSheetsImportProgressTitle = "Importing localization";

        private readonly string _uiName_settingsViewContainer = "settingsViewContainer";
        private readonly string _uiName_dictionariesViewContainer = "dictionariesViewContainer";
        private readonly string _uiName_dictionaryTabsContainer = "dictionaryTabsContainer";
        private readonly string _uiName_dropdownDictionarySelector = "dropdownActiveDictionary";
        private readonly string _uiName_externalSettingsFoldout = "externalSettingsFoldout";
        private readonly string _uiName_localizationOverviewContainer = "localizationOverviewContainer";

        [SerializeField] VisualTreeAsset _mainViewContainerAsset;
        [SerializeField] VisualTreeAsset _settingsContainerAsset;
        [SerializeField] VisualTreeAsset _shortSettingsContainerAsset;
        [SerializeField] VisualTreeAsset _tabDictionaryViewAsset;
        [SerializeField] VisualTreeAsset _localizationTagViewAsset;

        private VisualElement _settingsPanel;

        private DropdownField _ddPreviewLanguageSelector;
        private Foldout _externalSettingsFoldout;
        private TabView _tabs;
        private readonly Dictionary<LanguageCode, Dictionary<string, string>> _editorDictionariesDataCache = new();
        private readonly List<string> _allLocalizationKeys = new();

        private TextField _dictionarySearchField;
        private Toggle _missingTranslationsOnlyToggle;
        private Label _filterResultsLabel;
        private Button _clearFiltersButton;

        private bool _logsEnabled;

        public void Init() => CreateGUI();

        private void OnValidate()
        {
            if (!MyLocalization.Instance.IsSynced)
                return;

            GetWindow<MyLocalizationEditorWindow>().Init();

            MyLocalization.Instance.ResolveCollisions();
        }

        private void CreateGUI()
        {
            rootVisualElement.Clear();
            _tabs = null;
            _editorDictionariesDataCache.Clear();
            _allLocalizationKeys.Clear();

            var localization = MyLocalization.Instance;
            var editorSettings = MyLocalizationEditorSettings.instance;
            MyLocalizationEditorInspector.RestorePreviewLanguage(localization, editorSettings.PreviewLanguageCode);

            var mainContainer = _mainViewContainerAsset.Instantiate();
            var mainRoot = mainContainer.Query<VisualElement>("mainContainer").First();
            mainRoot?.AddToClassList(EditorGUIUtility.isProSkin ? "ml-theme--dark" : "ml-theme--light");

            var baseScroll = new ScrollView();
            baseScroll.contentContainer.style.flexGrow = 1;
            mainContainer.style.flexGrow = 1;
            mainContainer.style.flexShrink = 0;
            baseScroll.style.flexGrow = 1;
            baseScroll.Add(mainContainer);

            rootVisualElement.Add(baseScroll);

            if (localization is not { IsSynced: true })
            {
                UpdateWorkspaceStatus(mainContainer, "SETUP REQUIRED", true);
                CreateShortSettingsGUI(mainContainer);
                Debug.LogWarning("Localization is not loaded");
                return;
            }

            var dictionaryJObject = MyLocalization.LoadDictionaryJson();
            if (dictionaryJObject?[Settings.LocalizationKey] is not JObject rows ||
                dictionaryJObject[Settings.MetadataKey] is not JObject)
            {
                UpdateWorkspaceStatus(mainContainer, "SETUP REQUIRED", true);
                CreateShortSettingsGUI(mainContainer);
                Debug.LogWarning("Dictionary is not loaded");
                return;
            }

            var data = ConvertToLocalizationData(dictionaryJObject);
            _allLocalizationKeys.AddRange(data.Keys);
            foreach (var language in localization.DictionaryLangCodes)
            {
                var column = new Dictionary<string, string>();
                foreach (var key in _allLocalizationKeys)
                    column[key] = MyLocalization.ReadTranslation((JObject)rows[key], language) ?? string.Empty;
                _editorDictionariesDataCache[language] = column;
            }

            var languageCount = _editorDictionariesDataCache.Count;
            var keyCount = _allLocalizationKeys.Count;
            UpdateWorkspaceStatus(mainContainer,
                $"{keyCount:N0} {(keyCount == 1 ? "key" : "keys")} \u00B7 {languageCount} {(languageCount == 1 ? "language" : "languages")}", false);

            CreateSettingsGUI(localization, mainContainer);
            UpdateDictionarySelector(localization);
            CreateLocalizationOverviewGUI(localization, data, mainContainer);
            CreateDictionaryToolbarGUI(mainContainer);
            CreateDictionaryTabsGUI(localization, mainContainer);
            ApplyDictionaryFilters();
        }

        private static void UpdateWorkspaceStatus(TemplateContainer container, string text, bool requiresSetup)
        {
            var status = container.Query<Label>("workspaceStatusLabel").First();
            if (status == null)
                return;

            status.text = text;
            status.EnableInClassList("ml-status-chip--warning", requiresSetup);
        }

        private void CreateShortSettingsGUI(TemplateContainer panel)
        {
            panel.Query<VisualElement>(_uiName_localizationOverviewContainer).First().style.display = DisplayStyle.None;
            panel.Query<VisualElement>(_uiName_dictionariesViewContainer).First().style.display = DisplayStyle.None;

            _settingsPanel = _shortSettingsContainerAsset.Instantiate();
            var settingsContainer = panel.Query<VisualElement>(_uiName_settingsViewContainer).First();
            settingsContainer.Add(_settingsPanel);

            CreateCommonSettingsGUI();
        }

        private void CreateSettingsGUI(MyLocalization localization, TemplateContainer panel)
        {
            _settingsPanel = _settingsContainerAsset.Instantiate();
            var settingsContainer = panel.Query<VisualElement>(_uiName_settingsViewContainer).First();
            settingsContainer.Add(_settingsPanel);

            _ddPreviewLanguageSelector = _settingsPanel.Query<DropdownField>(_uiName_dropdownDictionarySelector).First();
            _ddPreviewLanguageSelector.RegisterValueChangedCallback(chEvent =>
            {
                if (!Enum.TryParse(chEvent.newValue, out SystemLanguage systemLanguage) ||
                    !localization.SetPreviewLanguage(systemLanguage))
                {
                    Debug.LogWarning($"Unable to switch the preview language to <{chEvent.newValue}>.");
                    UpdateDictionarySelector(localization);
                    return;
                }

                MyLocalizationEditorSettings.instance.PreviewLanguageCode = localization.PreviewLanguageCode;
                var msg = $"Preview language changed: {chEvent.newValue}";
                SaveChanges(msg);
            });

            var editorSettings = MyLocalizationEditorSettings.instance;
            _externalSettingsFoldout = _settingsPanel.Query<Foldout>(_uiName_externalSettingsFoldout).First();
            _externalSettingsFoldout.value = editorSettings.ExpandExternalSettings;
            _externalSettingsFoldout.RegisterValueChangedCallback(chEvent =>
            {
                if (chEvent.target != _externalSettingsFoldout)
                    return;

                var newValue = chEvent.newValue;
                if (editorSettings.ExpandExternalSettings == newValue)
                    return;

                editorSettings.ExpandExternalSettings = chEvent.newValue;

                var msg = $"Settings foldout state change: {chEvent.newValue}";
                SaveChanges(msg);
            });

            CreateCommonSettingsGUI();
        }

        private void CreateCommonSettingsGUI()
        {
            var credentialTextFields = _settingsPanel.Query<TextField>("credentialFilePath").First();
            var editorSettings = MyLocalizationEditorSettings.instance;
            var credentialsPath = editorSettings.CredentialFilePath;

            credentialTextFields.value = credentialsPath;
            credentialTextFields.RegisterValueChangedCallback(chEvent =>
            {
                editorSettings.CredentialFilePath = chEvent.newValue;

                SaveChanges("Credentials path changed");
            });

            var refreshBtn = _settingsPanel.Query<Button>("refreshButton").First();
            refreshBtn.clicked += ImportFromGoogleSheets;

            var logsEnableToggle = _settingsPanel.Query<Toggle>("logsEnableToggle").First();
            logsEnableToggle.value = _logsEnabled = editorSettings.LogsEnabled;
            logsEnableToggle.RegisterValueChangedCallback(chEvent =>
            {
                editorSettings.LogsEnabled = _logsEnabled = chEvent.newValue;

                var msg = $"LogsEnabled state change: {editorSettings.LogsEnabled}";
                SaveChanges(msg);
            });
        }

        private void ImportFromGoogleSheets()
        {
            Exception importError = null;

            try
            {
                ReportImportProgress(0.02f, "Authenticating with Google Sheets...");
                var downloader = new GoogleSheetsDownloader();
                var output = downloader.DownloadSheet(reportProgress: (progress, description) =>
                    ReportImportProgress(Mathf.Lerp(0.12f, 0.62f, progress), description));

                var parser = new GoogleSheetParser();
                var parsed = parser.TryParse(output, out var importedData, (progress, description) =>
                    ReportImportProgress(Mathf.Lerp(0.62f, 0.78f, progress), description));
                if (!parsed)
                    throw new InvalidOperationException("The worksheet contains no valid localization rows. The existing dictionary was not changed.");

                ReportImportProgress(0.8f, "Building import preview...");
                GoogleSheetParser.ValidateLanguages(importedData);
                var report = BuildImportReport(MyLocalization.LoadDictionaryJson(), importedData, parser);
                EditorUtility.ClearProgressBar();

                if (!report.HasChanges && report.Severity == LocalizationImportSeverity.Ready)
                {
                    ShowNotification(new GUIContent("No localization changes found."));
                    return;
                }

                var decision = MyLocalizationImportReportWindow.ShowReport(report);
                if (!report.HasChanges)
                    return;

                if (decision != LocalizationImportDecision.Import)
                {
                    ShowNotification(new GUIContent("Localization import canceled."));
                    return;
                }

                ReportImportProgress(0.84f, $"Saving {importedData.Count} localization entries...");
                parser.SaveLocalization(importedData);
                ReportImportProgress(0.9f, "Reloading localization data...");
                MyLocalization.Instance.ForceReload();

                ReportImportProgress(0.96f, "Refreshing the localization window...");
                GetWindow<MyLocalizationEditorWindow>().Init();
                MyLocalization.Instance.ResolveCollisions();
                ReportImportProgress(1f, "Localization import completed.");
            }
            catch (Exception exception)
            {
                importError = exception;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (importError != null)
            {
                Debug.LogError($"<b>Google Sheets:</b> Localization import failed: {importError.Message}");
                ShowNotification(new GUIContent("Localization import failed. See Console for details."));
                MyLocalizationImportReportWindow.ShowReport(LocalizationImportReport.CreateFailure(importError.Message));
                return;
            }

            Debug.Log("<b>Google Sheets:</b> Localization imported successfully!");
            ShowNotification(new GUIContent("Localization imported successfully."));
        }

        private static void ReportImportProgress(float progress, string description)
        {
            EditorUtility.DisplayProgressBar(
                GoogleSheetsImportProgressTitle,
                description,
                Mathf.Clamp01(progress));
        }

        private static Dictionary<string, Dictionary<string, string>> ConvertToLocalizationData(JObject dictionaryJObject)
        {
            var result = new Dictionary<string, Dictionary<string, string>>();
            if (dictionaryJObject?[Settings.LocalizationKey] is JObject localization)
                dictionaryJObject = localization;
            if (dictionaryJObject == null)
                return result;

            foreach (var property in dictionaryJObject.Properties())
            {
                if (property.Value is not JObject translations)
                    continue;

                result[property.Name] = translations.Properties().ToDictionary(
                    translation => translation.Name,
                    translation => translation.Value?.Type == JTokenType.Null
                        ? string.Empty
                        : translation.Value?.ToString() ?? string.Empty);
            }

            return result;
        }

        internal static LocalizationImportReport BuildImportReport(
            JObject currentJson,
            Dictionary<string, Dictionary<string, string>> importedData,
            GoogleSheetParser parser)
        {
            var currentData = ConvertToLocalizationData(currentJson);
            var addedKeys = importedData.Keys.Except(currentData.Keys).OrderBy(key => key).ToList();
            var removedKeys = currentData.Keys.Except(importedData.Keys).OrderBy(key => key).ToList();
            var changedKeys = importedData.Keys
                .Intersect(currentData.Keys)
                .Where(key => !TranslationValuesEqual(currentData[key], importedData[key]))
                .OrderBy(key => key)
                .ToList();

            var currentLanguages = GetLanguageColumns(currentData);
            var importedLanguages = parser.LanguageColumns
                .Where(language => !string.IsNullOrWhiteSpace(language))
                .Distinct()
                .OrderBy(language => language, StringComparer.Ordinal)
                .ToList();
            var supportedImportedLanguages = importedLanguages
                .Where(language => Settings.TryParseLanguageCode(language, out _))
                .ToList();
            var unsupportedLanguages = importedLanguages
                .Where(language => !Settings.TryParseLanguageCode(language, out _))
                .ToList();
            var missingTranslations = importedData
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .SelectMany(entry => supportedImportedLanguages
                    .Where(language =>
                        !entry.Value.TryGetValue(language, out var value) ||
                        string.IsNullOrWhiteSpace(value))
                    .Select(language => $"{entry.Key}  \u00B7  {language}"))
                .ToList();
            var brokenReferences = FindBrokenReferences(importedData);

            return new LocalizationImportReport
            {
                RequiresFormatUpdate = currentJson?[Settings.MetadataKey] is not JObject ||
                                       currentJson[Settings.LocalizationKey] is not JObject,
                CurrentKeyCount = currentData.Count,
                CurrentLanguageCount = currentLanguages.Count,
                IncomingKeyCount = importedData.Count,
                IncomingLanguageCount = importedLanguages.Count,
                AddedKeys = addedKeys,
                ChangedKeys = changedKeys,
                RemovedKeys = removedKeys,
                MissingTranslations = missingTranslations,
                DuplicateKeys = parser.DuplicateKeys.OrderBy(key => key, StringComparer.Ordinal).ToList(),
                SkippedRows = parser.SkippedRows.Select(row => $"Worksheet row {row}").ToList(),
                BrokenReferences = brokenReferences,
                UnsupportedLanguages = unsupportedLanguages
            };
        }

        private static bool TranslationValuesEqual(
            Dictionary<string, string> first,
            Dictionary<string, string> second)
        {
            return first.Keys.Union(second.Keys).All(language =>
            {
                first.TryGetValue(language, out var firstValue);
                second.TryGetValue(language, out var secondValue);
                return string.Equals(firstValue ?? string.Empty, secondValue ?? string.Empty, StringComparison.Ordinal);
            });
        }

        private static List<string> GetLanguageColumns(Dictionary<string, Dictionary<string, string>> data)
        {
            return data.Values
                .SelectMany(translations => translations.Keys)
                .Where(language => !string.IsNullOrWhiteSpace(language))
                .Distinct()
                .OrderBy(language => language, StringComparer.Ordinal)
                .ToList();
        }

        private static List<string> FindBrokenReferences(Dictionary<string, Dictionary<string, string>> data)
        {
            var links = new Dictionary<string, string>();
            foreach (var entry in data)
            {
                var english = entry.Value.TryGetValue(Settings.EnglishCodeString, out var exact) && !string.IsNullOrEmpty(exact)
                    ? exact
                    : entry.Value.FirstOrDefault(pair => !string.IsNullOrEmpty(pair.Value) &&
                        Settings.TryParseLanguageCode(pair.Key, out var code) && code == LanguageCode.en).Value;
                if (english != null && english.StartsWith("$", StringComparison.Ordinal))
                    links[entry.Key] = english.Substring(1);
            }

            var broken = new List<string>();
            var checkedKeys = new HashSet<string>();
            foreach (var start in links.Keys)
            {
                if (checkedKeys.Contains(start))
                    continue;

                var path = new HashSet<string>();
                var key = start;
                while (!checkedKeys.Contains(key) && links.TryGetValue(key, out var target))
                {
                    if (!path.Add(key))
                    {
                        var member = key;
                        do
                        {
                            broken.Add($"{member} -> {links[member]} (cycle)");
                            member = links[member];
                        } while (member != key);
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(target) || !data.ContainsKey(target))
                    {
                        broken.Add($"{key} -> {target}");
                        break;
                    }
                    key = target;
                }
                checkedKeys.UnionWith(path);
            }
            broken.Sort(StringComparer.Ordinal);
            return broken;
        }

        private void CreateLocalizationOverviewGUI(
            MyLocalization localization,
            Dictionary<string, Dictionary<string, string>> normalizedData,
            TemplateContainer container)
        {
            var overview = container.Query<VisualElement>(_uiName_localizationOverviewContainer).First();
            overview.Clear();

            var languages = localization.DictionaryLangCodes.Distinct().ToList();
            var updatedAt = File.Exists(Settings.DictionaryAssetsFilePath)
                ? File.GetLastWriteTime(Settings.DictionaryAssetsFilePath).ToString("yyyy-MM-dd HH:mm")
                : "unknown";
            var totalMissingTranslations = 0;
            var languageStats = new List<(LanguageCode Language, int Filled, int Missing, float Completeness)>();
            foreach (var language in languages)
            {
                var filledCount = _editorDictionariesDataCache[language].Values.Count(value => !string.IsNullOrWhiteSpace(value));
                var missingCount = _allLocalizationKeys.Count - filledCount;
                var completeness = _allLocalizationKeys.Count == 0
                    ? 100f
                    : 100f * filledCount / _allLocalizationKeys.Count;
                totalMissingTranslations += missingCount;
                languageStats.Add((language, filledCount, missingCount, completeness));
            }

            var brokenReferences = FindBrokenReferences(normalizedData);
            var unsupportedLanguages = GetLanguageColumns(normalizedData)
                .Where(language => !Settings.TryParseLanguageCode(language, out _))
                .ToList();
            var issueCount = totalMissingTranslations + brokenReferences.Count + unsupportedLanguages.Count;

            var heading = new VisualElement();
            heading.AddToClassList("ml-overview-heading");
            var coverage = new Foldout { text = "Coverage by language", value = false };
            coverage.AddToClassList("ml-coverage");
            var summary = new Label($"Updated {updatedAt}");
            summary.AddToClassList("ml-overview-summary");
            heading.Add(coverage);
            heading.Add(summary);

            var health = new Label(issueCount == 0
                ? "HEALTHY"
                : $"{issueCount:N0} {(issueCount == 1 ? "ISSUE" : "ISSUES")}");
            health.AddToClassList("ml-health-chip");
            health.AddToClassList(issueCount == 0 ? "ml-health-chip--success" : "ml-health-chip--warning");
            heading.Add(health);
            overview.Add(heading);

            var completenessGrid = new VisualElement();
            completenessGrid.AddToClassList("ml-completeness-grid");
            foreach (var stat in languageStats)
            {
                var displayedCompleteness = stat.Missing == 0
                    ? 100f
                    : Mathf.Min(stat.Completeness, 99.99f);
                var languageName = Settings.GetSystemLanguage(stat.Language).ToString();
                var languageCode = Settings.GetLanguageCodeString(stat.Language);
                var meter = new VisualElement();
                meter.AddToClassList("ml-meter");
                var caption = new Label($"{languageName} ({languageCode}) \u00B7 {displayedCompleteness:0.##}% \u00B7 {stat.Missing:N0} missing");
                caption.AddToClassList("ml-meter-caption");
                meter.Add(caption);
                var progressBar = new ProgressBar
                {
                    lowValue = 0,
                    highValue = 100,
                    value = stat.Completeness
                };
                progressBar.tooltip = $"{stat.Filled:N0} of {_allLocalizationKeys.Count:N0} localization keys contain a value.";
                progressBar.AddToClassList("ml-progress");
                progressBar.AddToClassList(stat.Missing == 0 ? "ml-progress--complete" : "ml-progress--warning");
                meter.Add(progressBar);
                completenessGrid.Add(meter);
            }
            overview.Add(completenessGrid);
            completenessGrid.style.display = DisplayStyle.None;
            coverage.RegisterValueChangedCallback(evt =>
                completenessGrid.style.display = evt.newValue ? DisplayStyle.Flex : DisplayStyle.None);

            if (issueCount == 0)
                return;

            var validationPanel = new VisualElement();
            validationPanel.AddToClassList("ml-validation-panel");
            validationPanel.AddToClassList("ml-validation--warning");
            validationPanel.tooltip = BuildValidationTooltip(brokenReferences, unsupportedLanguages);

            var issues = new List<string>();
            if (totalMissingTranslations > 0)
                issues.Add($"{totalMissingTranslations:N0} missing translations");
            if (brokenReferences.Count > 0)
                issues.Add($"Broken references ({brokenReferences.Count:N0}) \u00B7 {brokenReferences[0]}");
            if (unsupportedLanguages.Count > 0)
                issues.Add($"Unsupported columns ({unsupportedLanguages.Count:N0}) \u00B7 {unsupportedLanguages[0]}");

            var validationDetails = new Label(string.Join("\n", issues)) { enableRichText = false };
            validationDetails.AddToClassList("ml-validation-details");
            validationPanel.Add(validationDetails);

            if (totalMissingTranslations > 0)
            {
                var showMissingButton = new Button(ShowMissingTranslations)
                {
                    text = "Show missing",
                    tooltip = "Clear the search, enable the missing-translations filter, and open the first affected language."
                };
                showMissingButton.AddToClassList("ml-button");
                showMissingButton.AddToClassList("ml-button--primary");
                showMissingButton.AddToClassList("ml-show-missing-button");
                validationPanel.Add(showMissingButton);
            }

            overview.Add(validationPanel);
        }

        private void ShowMissingTranslations()
        {
            if (_dictionarySearchField == null || _missingTranslationsOnlyToggle == null)
                return;

            _dictionarySearchField.SetValueWithoutNotify(string.Empty);
            _missingTranslationsOnlyToggle.SetValueWithoutNotify(true);
            var firstAffectedLanguage = _editorDictionariesDataCache
                .First(pair => pair.Value.Values.Any(string.IsNullOrWhiteSpace)).Key;
            var affectedTab = _tabs.Q<Tab>($"tab_{firstAffectedLanguage}");
            if (affectedTab != null && affectedTab != _tabs.activeTab)
                _tabs.activeTab = affectedTab;
            else
                ApplyDictionaryFilters();

            ShowNotification(new GUIContent("Showing missing translations."));
        }

        private static string BuildValidationTooltip(
            List<string> brokenReferences,
            List<string> unsupportedLanguages)
        {
            var details = new List<string>();
            if (brokenReferences.Count > 0)
                details.Add($"Broken references: {string.Join(", ", brokenReferences.Take(10))}");
            if (unsupportedLanguages.Count > 0)
                details.Add($"Unsupported language columns: {string.Join(", ", unsupportedLanguages.Take(10))}");

            return string.Join("\n", details);
        }

        private void CreateDictionaryToolbarGUI(TemplateContainer container)
        {
            _dictionarySearchField = container.Query<TextField>("dictionarySearchField").First();
            _missingTranslationsOnlyToggle = container.Query<Toggle>("missingTranslationsOnlyToggle").First();
            _filterResultsLabel = container.Query<Label>("filterResultsLabel").First();
            _clearFiltersButton = container.Query<Button>("clearFiltersButton").First();

            _dictionarySearchField.RegisterValueChangedCallback(_ => ApplyDictionaryFilters());
            _missingTranslationsOnlyToggle.RegisterValueChangedCallback(_ => ApplyDictionaryFilters());
            _clearFiltersButton.clicked += ClearDictionaryFilters;
        }

        private void ClearDictionaryFilters()
        {
            _dictionarySearchField?.SetValueWithoutNotify(string.Empty);
            _missingTranslationsOnlyToggle?.SetValueWithoutNotify(false);
            ApplyDictionaryFilters();
        }

        private void ApplyDictionaryFilters()
        {
            if (_tabs?.activeTab == null)
                return;

            var tab = _tabs.activeTab;
            var language = (LanguageCode)tab.userData;
            var column = _editorDictionariesDataCache[language];
            var list = tab.Q<ListView>("translatePairsViewContainer");
            var keys = (List<string>)list.itemsSource;
            var search = _dictionarySearchField.value?.Trim() ?? string.Empty;
            var missingOnly = _missingTranslationsOnlyToggle.value;
            keys.Clear();
            foreach (var key in _allLocalizationKeys)
            {
                var value = column[key];
                if (missingOnly && !string.IsNullOrWhiteSpace(value))
                    continue;
                if (search.Length == 0 || key.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                    keys.Add(key);
            }

            if (list.userData is true)
                keys.Sort(StringComparer.Ordinal);
            var empty = tab.Q<Label>("emptyResultsLabel");
            empty.text = missingOnly && search.Length == 0
                ? "No missing translations in this language."
                : "No matching entries in this language. Change your search or reset filters.";
            empty.style.display = keys.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            list.style.display = keys.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            list.RefreshItems();
            if (keys.Count > 0)
                list.ScrollToItem(0);

            _filterResultsLabel.text = $"{keys.Count:N0} of {_allLocalizationKeys.Count:N0}";
            _filterResultsLabel.tooltip = $"Matching keys in {tab.label}";
            _clearFiltersButton.SetEnabled(!string.IsNullOrEmpty(_dictionarySearchField.value) || missingOnly);
        }

        private void CreateDictionaryTabsGUI(MyLocalization localization, TemplateContainer container)
        {
            _tabs = container.Q<TabView>(_uiName_dictionaryTabsContainer);
            // The tab strip and the active tab each have a separate UI Toolkit content container.
            _tabs.contentContainer.style.flexGrow = 1;
            foreach (var language in localization.DictionaryLangCodes)
            {
                var tab = new Tab
                {
                    name = $"tab_{language}",
                    label = Settings.GetSystemLanguage(language).ToString(),
                    userData = language
                };
                tab.style.flexGrow = 1;
                tab.contentContainer.style.flexGrow = 1;
                var panel = _tabDictionaryViewAsset.Instantiate();
                panel.style.flexGrow = 1;
                var list = panel.Q<ListView>("translatePairsViewContainer");
                var keys = new List<string>();
                var column = _editorDictionariesDataCache[language];
                list.selectionType = SelectionType.None;
                list.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
                list.fixedItemHeight = 32;
                list.makeItem = MakeRow;
                list.bindItem = (row, index) => BindRow(row, index, keys[index], column[keys[index]]);
                list.itemsSource = keys;
                panel.Q<Button>("sortButton").clicked += () =>
                {
                    list.userData = true;
                    ApplyDictionaryFilters();
                    SaveChanges("Tags sorted");
                };
                tab.Add(panel);
                _tabs.Add(tab);
                if (localization.ActiveDictionary.LangCode == language)
                    _tabs.activeTab = tab;
            }

            _tabs.activeTabChanged += (_, _) => ApplyDictionaryFilters();
        }

        private VisualElement MakeRow()
        {
            var row = _localizationTagViewAsset.Instantiate();
            row.AddToClassList("ml-translation-template");
            row.userData = new MyLocalizationTranslatePairsEditorData
            {
                LocalizationTagLabel = row.Q<Label>("localizationTagLabel"),
                LocalizationTextLabel = row.Q<Label>("localizationTextLabel")
            };
            return row;
        }

        private static void BindRow(VisualElement row, int index, string key, string value)
        {
            var labels = (MyLocalizationTranslatePairsEditorData)row.userData;
            var missing = string.IsNullOrWhiteSpace(value);
            labels.LocalizationTagLabel.text = labels.LocalizationTagLabel.tooltip = key;
            labels.LocalizationTextLabel.text = missing ? "Missing translation" : value;
            labels.LocalizationTextLabel.tooltip = missing ? $"No translation for {key} in this language." : value;
            labels.LocalizationTextLabel.EnableInClassList("ml-missing-copy", missing);
            row.EnableInClassList("ml-translation-template--alternate", index % 2 != 0);
            row.EnableInClassList("ml-translation-template--missing", missing);
        }

        private void UpdateDictionarySelector(MyLocalization localization)
        {
            var names = localization.DictionarySystemNames.ToList();
            _ddPreviewLanguageSelector.choices = names;

            var previewLanguageName = Settings.GetSystemLanguage(localization.PreviewLanguageCode).ToString();
            _ddPreviewLanguageSelector.SetValueWithoutNotify(previewLanguageName);
        }

        private void SaveChanges(string msg)
        {
            saveChangesMessage = msg;

            base.SaveChanges();
            MyLocalizationEditorSettings.instance.SaveSettings();

            if (_logsEnabled)
                Debug.Log(msg);
        }
    }
}
