namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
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
        private readonly string _uiName_externalSettingsFoldoutView = "externalSettingsFoldoutView";
        private readonly string _uiName_localizationOverviewContainer = "localizationOverviewContainer";

        [SerializeField] VisualTreeAsset _mainViewContainerAsset;
        [SerializeField] VisualTreeAsset _settingsContainerAsset;
        [SerializeField] VisualTreeAsset _shortSettingsContainerAsset;
        [SerializeField] VisualTreeAsset _tabDictionaryViewAsset;
        [SerializeField] VisualTreeAsset _localizationTagViewAsset;

        private VisualElement _settingsPanel;

        private DropdownField _ddDictionarySelector;
        private Foldout _externalSettingsFoldout;
        private VisualElement _externalSettingsFoldoutView;

        private Dictionary<string, MyLocalizationDictionaryEditorData> _editorDictionariesData = new ();
        private Dictionary<LanguageCode, Dictionary<string, string>> _editorDictionariesDataCache = new ();
        private List<string> _allLocalizationKeys = new ();

        private TextField _dictionarySearchField;
        private Toggle _missingTranslationsOnlyToggle;
        private Label _filterResultsLabel;

        private bool _logsEnabled;
        private Vector2 _previousSize;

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

            var localization = MyLocalization.Instance;
            var mainContainer = _mainViewContainerAsset.Instantiate();

            var baseScroll = new ScrollView();
            baseScroll.Add(mainContainer);

            rootVisualElement.Add(baseScroll);

            if (localization is not { IsSynced: true })
            {
                CreateShortSettingsGUI(localization, mainContainer);
                Debug.LogWarning("Localization is not loaded");
                return;
            }

            var dictionaryJObject = MyLocalization.LoadDictionaryJson();
            if (dictionaryJObject == null)
            {
                CreateShortSettingsGUI(localization, mainContainer);
                Debug.LogWarning("Dictionary is not loaded");
                return;
            }

            var rawDicts = MyLocalization.ParseJObject(dictionaryJObject);
            _editorDictionariesData.Clear();
            _editorDictionariesDataCache = new Dictionary<LanguageCode, Dictionary<string, string>>();
            foreach (var (langCodeStr, dictionary) in rawDicts)
            {
                if (!Settings.TryParseLanguageCode(langCodeStr, out var langCode))
                    continue;

                if (!_editorDictionariesDataCache.TryGetValue(langCode, out var cachedDictionary))
                {
                    cachedDictionary = new Dictionary<string, string>();
                    _editorDictionariesDataCache[langCode] = cachedDictionary;
                }

                foreach (var pair in dictionary)
                    cachedDictionary[pair.Key] = pair.Value;
            }

            _allLocalizationKeys = _editorDictionariesDataCache.Values
                .SelectMany(dictionary => dictionary.Keys)
                .Distinct()
                .ToList();

            CreateSettingsGUI(localization, mainContainer);
            UpdateDictionarySelector(localization);
            CreateLocalizationOverviewGUI(localization, dictionaryJObject, mainContainer);
            CreateDictionaryToolbarGUI(mainContainer);
            CreateDictionaryTabsGUI(localization, mainContainer);
            ApplyDictionaryFilters();
        }

        private void CreateShortSettingsGUI(MyLocalization localization, TemplateContainer panel)
        {
            panel.Query<VisualElement>(_uiName_localizationOverviewContainer).First().style.display = DisplayStyle.None;
            panel.Query<VisualElement>(_uiName_dictionariesViewContainer).First().style.display = DisplayStyle.None;

            _settingsPanel = _shortSettingsContainerAsset.Instantiate();
            var settingsContainer = panel.Query<VisualElement>(_uiName_settingsViewContainer).First();
            settingsContainer.Add(_settingsPanel);

            CreateCommonSettingsGUI(localization, panel);
        }

        private void CreateSettingsGUI(MyLocalization localization, TemplateContainer panel)
        {
            _settingsPanel = _settingsContainerAsset.Instantiate();
            var settingsContainer = panel.Query<VisualElement>(_uiName_settingsViewContainer).First();
            settingsContainer.Add(_settingsPanel);

            _ddDictionarySelector = _settingsPanel.Query<DropdownField>(_uiName_dropdownDictionarySelector).First();
            _ddDictionarySelector.RegisterValueChangedCallback(chEvent =>
            {
                if (!Enum.TryParse(chEvent.newValue, out SystemLanguage systemLanguage) ||
                    !localization.SetLanguage(systemLanguage))
                {
                    Debug.LogWarning($"Unable to switch localization to <{chEvent.newValue}>.");
                    UpdateDictionarySelector(localization);
                    return;
                }

                var msg = $"Dictionary Changed: {chEvent.newValue}";
                SaveChanges(msg);
            });

            _externalSettingsFoldout = _settingsPanel.Query<Foldout>(_uiName_externalSettingsFoldout).First();
            _externalSettingsFoldoutView = _settingsPanel.Query<VisualElement>(_uiName_externalSettingsFoldoutView).First();
            _externalSettingsFoldout.value = localization.ExpandExternalSettings;
            _externalSettingsFoldout.RegisterValueChangedCallback(chEvent =>
            {
                var newValue = chEvent.newValue;
                if (localization.ExpandExternalSettings == newValue)
                    return;

                localization.ExpandExternalSettings = chEvent.newValue;

                var msg = $"Settings foldout state change: {chEvent.newValue}";
                SaveChanges(msg);
            });

            CreateCommonSettingsGUI(localization, panel);
        }

        private void CreateCommonSettingsGUI(MyLocalization localization, TemplateContainer panel)
        {
            var credentialTextFields = _settingsPanel.Query<TextField>("credentialFilePath").First();
            var credentialsPath = string.Empty;

            if (MyLocalization.Instance.IsLoaded)
            {
                credentialsPath = localization.CredentialFilePath;
            }
            else
            {
                credentialsPath = Settings.BaseCredentialFilePath;
                localization.CredentialFilePath = credentialsPath;
                var msg = $"Credentials path changed: {localization.CredentialFilePath}";
                SaveChanges(msg);
            }

            credentialTextFields.value = credentialsPath;
            credentialTextFields.RegisterValueChangedCallback(chEvent =>
            {
                MyLocalization.Instance.CredentialFilePath = chEvent.newValue;

                var msg = $"Credentials path changed: {MyLocalization.Instance.CredentialFilePath}";
                SaveChanges(msg);
            });

            var refreshBtn = _settingsPanel.Query<Button>("refreshButton").First();
            refreshBtn.RegisterCallback<ClickEvent>(_ => ImportFromGoogleSheets());

            var logsEnableToggle = _settingsPanel.Query<Toggle>("logsEnableToggle").First();
            logsEnableToggle.value = _logsEnabled = localization.LogsEnabled;
            logsEnableToggle.RegisterValueChangedCallback(chEvent =>
            {
                localization.LogsEnabled = _logsEnabled = chEvent.newValue;

                var msg = $"LogsEnabled state change: {localization.LogsEnabled}";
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
                var currentData = ConvertToLocalizationData(MyLocalization.LoadDictionaryJson());
                var preview = BuildImportPreview(currentData, importedData, parser, out var hasChanges);
                EditorUtility.ClearProgressBar();

                if (!hasChanges)
                {
                    EditorUtility.DisplayDialog("Localization is up to date", preview, "OK");
                    ShowNotification(new GUIContent("No localization changes found."));
                    return;
                }

                if (!EditorUtility.DisplayDialog(
                        "Google Sheets import preview",
                        $"{preview}\n\nImporting will replace the local dictionary. Continue?",
                        "Import",
                        "Cancel"))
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
                EditorUtility.DisplayDialog(
                    "Localization import failed",
                    $"{importError.Message}\n\nCheck the Console for details.",
                    "OK");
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

        private static string BuildImportPreview(
            Dictionary<string, Dictionary<string, string>> currentData,
            Dictionary<string, Dictionary<string, string>> importedData,
            GoogleSheetParser parser,
            out bool hasChanges)
        {
            var addedKeys = importedData.Keys.Except(currentData.Keys).OrderBy(key => key).ToList();
            var removedKeys = currentData.Keys.Except(importedData.Keys).OrderBy(key => key).ToList();
            var changedKeys = importedData.Keys
                .Intersect(currentData.Keys)
                .Where(key => !TranslationValuesEqual(currentData[key], importedData[key]))
                .OrderBy(key => key)
                .ToList();

            hasChanges = addedKeys.Count > 0 || removedKeys.Count > 0 || changedKeys.Count > 0;

            var currentLanguages = GetLanguageColumns(currentData);
            var importedLanguages = GetLanguageColumns(importedData);
            var supportedImportedLanguages = importedLanguages
                .Where(language => Settings.TryParseLanguageCode(language, out _))
                .ToList();
            var unsupportedLanguages = importedLanguages
                .Where(language => !Settings.TryParseLanguageCode(language, out _))
                .ToList();
            var missingTranslations = importedData.Sum(entry => supportedImportedLanguages.Count(language =>
                !entry.Value.TryGetValue(language, out var value) || string.IsNullOrWhiteSpace(value)));
            var brokenReferences = FindBrokenReferences(importedData);

            var builder = new StringBuilder();
            builder.AppendLine($"Current: {currentData.Count} keys, {currentLanguages.Count} language columns");
            builder.AppendLine($"Incoming: {importedData.Count} keys, {importedLanguages.Count} language columns");
            builder.AppendLine();
            builder.AppendLine($"Added: {addedKeys.Count}");
            builder.AppendLine($"Changed: {changedKeys.Count}");
            builder.AppendLine($"Removed: {removedKeys.Count}");

            AppendKeySample(builder, "Added", addedKeys);
            AppendKeySample(builder, "Changed", changedKeys);
            AppendKeySample(builder, "Removed", removedKeys);

            builder.AppendLine();
            builder.AppendLine("Validation:");
            builder.AppendLine($"Missing translation cells: {missingTranslations}");
            builder.AppendLine($"Duplicate keys: {parser.DuplicateKeys.Count}");
            builder.AppendLine($"Skipped empty rows: {parser.SkippedRowCount}");
            builder.AppendLine($"Broken references: {brokenReferences.Count}");
            builder.AppendLine($"Unsupported language columns: {unsupportedLanguages.Count}");

            if (brokenReferences.Count > 0)
                builder.AppendLine($"Broken: {string.Join(", ", brokenReferences.Take(5))}");
            if (unsupportedLanguages.Count > 0)
                builder.AppendLine($"Unsupported: {string.Join(", ", unsupportedLanguages.Take(5))}");

            return builder.ToString().TrimEnd();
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
            var keys = new HashSet<string>(data.Keys);
            var brokenReferences = new List<string>();
            var englishKeys = Settings.GetDictionaryLanguageKeys(LanguageCode.en).ToList();

            foreach (var entry in data)
            {
                var referenceValue = englishKeys
                    .Select(language => entry.Value.TryGetValue(language, out var value) ? value : null)
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                if (string.IsNullOrWhiteSpace(referenceValue) ||
                    !referenceValue.StartsWith("$", StringComparison.Ordinal))
                {
                    continue;
                }

                var target = referenceValue.Substring(1);
                if (!keys.Contains(target))
                    brokenReferences.Add($"{entry.Key} -> {target}");
            }

            return brokenReferences
                .Distinct()
                .OrderBy(reference => reference, StringComparer.Ordinal)
                .ToList();
        }

        private static void AppendKeySample(StringBuilder builder, string label, List<string> keys)
        {
            if (keys.Count == 0)
                return;

            var suffix = keys.Count > 5 ? ", ..." : string.Empty;
            builder.AppendLine($"{label} sample: {string.Join(", ", keys.Take(5))}{suffix}");
        }

        private void CreateLocalizationOverviewGUI(
            MyLocalization localization,
            JObject dictionaryJObject,
            TemplateContainer container)
        {
            var overview = container.Query<VisualElement>(_uiName_localizationOverviewContainer).First();
            overview.Clear();
            overview.style.paddingTop = 8;
            overview.style.paddingRight = 10;
            overview.style.paddingBottom = 8;
            overview.style.paddingLeft = 10;
            overview.style.borderTopWidth = 1;
            overview.style.borderRightWidth = 1;
            overview.style.borderBottomWidth = 1;
            overview.style.borderLeftWidth = 1;
            overview.style.borderTopColor = new Color(0.25f, 0.25f, 0.25f);
            overview.style.borderRightColor = new Color(0.25f, 0.25f, 0.25f);
            overview.style.borderBottomColor = new Color(0.25f, 0.25f, 0.25f);
            overview.style.borderLeftColor = new Color(0.25f, 0.25f, 0.25f);
            overview.style.borderTopLeftRadius = 4;
            overview.style.borderTopRightRadius = 4;
            overview.style.borderBottomLeftRadius = 4;
            overview.style.borderBottomRightRadius = 4;
            overview.style.backgroundColor = new Color(0.12f, 0.12f, 0.12f, 0.7f);

            var languages = localization.DictionaryLangCodes.Distinct().ToList();
            var updatedAt = File.Exists(Settings.DictionaryAssetsFilePath)
                ? File.GetLastWriteTime(Settings.DictionaryAssetsFilePath).ToString("yyyy-MM-dd HH:mm")
                : "unknown";

            var summary = new Label($"{_allLocalizationKeys.Count} keys  •  {languages.Count} languages  •  Dictionary updated {updatedAt}");
            summary.style.unityFontStyleAndWeight = FontStyle.Bold;
            summary.style.fontSize = 12;
            summary.style.marginBottom = 6;
            overview.Add(summary);

            var completenessRow = new VisualElement();
            completenessRow.style.flexDirection = FlexDirection.Row;
            completenessRow.style.flexWrap = Wrap.Wrap;
            overview.Add(completenessRow);

            var totalMissingTranslations = 0;
            foreach (var language in languages)
            {
                _editorDictionariesDataCache.TryGetValue(language, out var dictionary);
                dictionary ??= new Dictionary<string, string>();

                var filledCount = _allLocalizationKeys.Count(key =>
                    dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value));
                var missingCount = _allLocalizationKeys.Count - filledCount;
                var completeness = _allLocalizationKeys.Count == 0
                    ? 100f
                    : 100f * filledCount / _allLocalizationKeys.Count;
                var displayedCompleteness = missingCount == 0
                    ? 100f
                    : Mathf.Min(completeness, 99.99f);
                totalMissingTranslations += missingCount;

                var progressBar = new ProgressBar
                {
                    lowValue = 0,
                    highValue = 100,
                    value = completeness,
                    title = $"{Settings.GetLanguageCodeString(language)}  {displayedCompleteness:0.##}%  ({missingCount} missing)"
                };
                progressBar.tooltip = $"{filledCount} of {_allLocalizationKeys.Count} localization keys contain a value.";
                progressBar.style.minWidth = 230;
                progressBar.style.flexGrow = 1;
                progressBar.style.marginRight = 6;
                progressBar.style.marginBottom = 5;
                completenessRow.Add(progressBar);
            }

            var normalizedData = ConvertToLocalizationData(dictionaryJObject);
            var brokenReferences = FindBrokenReferences(normalizedData);
            var unsupportedLanguages = GetLanguageColumns(normalizedData)
                .Where(language => !Settings.TryParseLanguageCode(language, out _))
                .ToList();
            var issueCount = totalMissingTranslations + brokenReferences.Count + unsupportedLanguages.Count;
            var validationRow = new VisualElement();
            validationRow.style.flexDirection = FlexDirection.Row;
            validationRow.style.flexWrap = Wrap.Wrap;
            validationRow.style.alignItems = Align.Center;
            overview.Add(validationRow);

            var validation = new Label(issueCount == 0
                ? "✓ Validation passed — no missing translations or broken references."
                : $"⚠ Validation: {totalMissingTranslations} missing translations  •  {brokenReferences.Count} broken references  •  {unsupportedLanguages.Count} unsupported language columns");
            validation.style.flexGrow = 1;
            validation.style.marginTop = 4;
            validation.style.paddingTop = 5;
            validation.style.paddingRight = 7;
            validation.style.paddingBottom = 5;
            validation.style.paddingLeft = 7;
            validation.style.unityFontStyleAndWeight = FontStyle.Bold;
            validation.style.color = issueCount == 0
                ? new Color(0.45f, 0.85f, 0.5f)
                : new Color(1f, 0.7f, 0.3f);
            validation.tooltip = BuildValidationTooltip(brokenReferences, unsupportedLanguages);
            validationRow.Add(validation);

            if (totalMissingTranslations > 0)
            {
                var showMissingButton = new Button(ShowMissingTranslations)
                {
                    text = $"Show missing ({totalMissingTranslations})",
                    tooltip = "Clear the search, enable the missing-translations filter, and open the first affected language."
                };
                showMissingButton.style.marginTop = 4;
                showMissingButton.style.marginLeft = 8;
                validationRow.Add(showMissingButton);
            }
        }

        private void ShowMissingTranslations()
        {
            if (_dictionarySearchField == null || _missingTranslationsOnlyToggle == null)
                return;

            _dictionarySearchField.SetValueWithoutNotify(string.Empty);
            _missingTranslationsOnlyToggle.SetValueWithoutNotify(true);
            ApplyDictionaryFilters();

            var firstAffectedLanguage = MyLocalization.Instance.DictionaryLangCodes.FirstOrDefault(language =>
            {
                _editorDictionariesDataCache.TryGetValue(language, out var dictionary);
                return dictionary == null || _allLocalizationKeys.Any(key =>
                    !dictionary.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value));
            });
            var affectedTab = rootVisualElement.Query<Tab>($"tab_{firstAffectedLanguage}").First();
            var tabView = rootVisualElement.Query<TabView>(_uiName_dictionaryTabsContainer).First();
            if (affectedTab != null && tabView != null)
                tabView.activeTab = affectedTab;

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

            return details.Count == 0 ? "The dictionary passed the available validation checks." : string.Join("\n", details);
        }

        private void CreateDictionaryToolbarGUI(TemplateContainer container)
        {
            _dictionarySearchField = container.Query<TextField>("dictionarySearchField").First();
            _missingTranslationsOnlyToggle = container.Query<Toggle>("missingTranslationsOnlyToggle").First();
            _filterResultsLabel = container.Query<Label>("filterResultsLabel").First();

            _dictionarySearchField.RegisterValueChangedCallback(_ => ApplyDictionaryFilters());
            _missingTranslationsOnlyToggle.RegisterValueChangedCallback(_ => ApplyDictionaryFilters());
        }

        private void ApplyDictionaryFilters()
        {
            if (_dictionarySearchField == null || _missingTranslationsOnlyToggle == null)
                return;

            var search = _dictionarySearchField.value?.Trim() ?? string.Empty;
            var missingOnly = _missingTranslationsOnlyToggle.value;
            var visibleCount = 0;
            var totalCount = 0;

            foreach (var dictionary in _editorDictionariesData.Values)
            {
                foreach (var pair in dictionary.TranslatePairsData.Values)
                {
                    totalCount++;
                    var matchesSearch = string.IsNullOrEmpty(search) ||
                                        pair.LocalizationTag.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        pair.LocalizationText.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
                    var visible = matchesSearch && (!missingOnly || pair.IsMissing);
                    pair.PanelView.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (visible)
                        visibleCount++;
                }
            }

            if (_filterResultsLabel != null)
                _filterResultsLabel.text = $"{visibleCount} / {totalCount} rows";
        }

        private void CreateDictionaryTabsGUI(MyLocalization localization, TemplateContainer container)
        {
            foreach (var langCode in localization.DictionaryLangCodes)
                AddDictionaryInGUI(container, langCode);
        }

        private void AddDictionaryInGUI(TemplateContainer container, LanguageCode langCode)
        {
            var dictionaryTabsContainer = container.Query<TabView>(_uiName_dictionaryTabsContainer).First();
            var tabDictionaryView = _tabDictionaryViewAsset.Instantiate();

            var newTab = new Tab();
            newTab.Add(tabDictionaryView);
            newTab.name = $"tab_{langCode}";
            newTab.label = Settings.GetSystemLanguage(langCode).ToString();
            dictionaryTabsContainer.Add(newTab);

            var dictionaryDataEditor = _editorDictionariesData[langCode.ToString()] = InitTabComponents(tabDictionaryView, langCode);
            if (!_editorDictionariesDataCache.TryGetValue(langCode, out var dictionary))
            {
                Debug.LogWarning($"Dictionary data for language <{langCode}> was not found.");
                dictionary = new Dictionary<string, string>();
            }

            foreach (var key in _allLocalizationKeys)
            {
                dictionary.TryGetValue(key, out var value);
                AddTranslatePairInGUI(dictionaryDataEditor, (key, value ?? string.Empty));
            }

            if (MyLocalization.Instance.ActiveDictionary.LangCode == langCode)
                dictionaryTabsContainer.activeTab = newTab;
        }

        private MyLocalizationDictionaryEditorData InitTabComponents(TemplateContainer tabDictionaryView, LanguageCode langCode)
        {
            var sortBtn = tabDictionaryView.Query<Button>("sortButton").First();
            sortBtn.RegisterCallback<ClickEvent>(_ =>
            {
                var editorData = _editorDictionariesData[langCode.ToString()];
                var pairs = editorData.TranslatePairsData.Values.ToList();
                foreach (var pair in pairs)
                    pair.PanelView.RemoveFromHierarchy();

                editorData.TranslatePairsData.Clear();
                _editorDictionariesDataCache.TryGetValue(langCode, out var dictionary);
                dictionary ??= new Dictionary<string, string>();
                foreach (var key in _allLocalizationKeys.OrderBy(key => key, StringComparer.Ordinal))
                {
                    dictionary.TryGetValue(key, out var value);
                    AddTranslatePairInGUI(editorData, (key, value ?? string.Empty));
                }

                ApplyDictionaryFilters();

                var msg = $"Tags sorted";
                SaveChanges(msg);
            });

            var dictionaryDataEditor = new MyLocalizationDictionaryEditorData
            {
                TranslatePairsViewContainer = tabDictionaryView.Query<VisualElement>("translatePairsViewContainer").First(),
                TranslatePairsData = new Dictionary<string, MyLocalizationTranslatePairsEditorData>()
            };

            return dictionaryDataEditor;
        }

        private void AddTranslatePairInGUI(MyLocalizationDictionaryEditorData dictionaryDataEditor, (string key, string value) translatePair)
        {
            var localizationTagView = _localizationTagViewAsset.Instantiate();
            dictionaryDataEditor.TranslatePairsViewContainer.Add(localizationTagView);
            dictionaryDataEditor.TranslatePairsData[translatePair.key] = InitTranslatePairComponent(localizationTagView, translatePair);
        }

        private MyLocalizationTranslatePairsEditorData InitTranslatePairComponent(TemplateContainer localizationTagView, (string key, string value) translatePair)
        {
            var cDataEditor = new MyLocalizationTranslatePairsEditorData
            {
                PanelView = localizationTagView,
                LocalizationTagLabel = localizationTagView.Query<Label>("localizationTagLabel").First(),
                LocalizationTextLabel = localizationTagView.Query<Label>("localizationTextLabel").First(),
                LocalizationTag = translatePair.key,
                LocalizationText = translatePair.value ?? string.Empty,
                IsMissing = string.IsNullOrWhiteSpace(translatePair.value)
            };

            cDataEditor.LocalizationTagLabel.text = translatePair.key;
            cDataEditor.LocalizationTextLabel.text = cDataEditor.IsMissing ? "Missing translation" : translatePair.value;
            if (cDataEditor.IsMissing)
            {
                cDataEditor.LocalizationTextLabel.style.color = new Color(1f, 0.55f, 0.3f);
                cDataEditor.LocalizationTextLabel.style.unityFontStyleAndWeight = FontStyle.Italic;
                cDataEditor.LocalizationTextLabel.tooltip = $"No translation is defined for <{translatePair.key}> in this language.";
            }

            return cDataEditor;
        }

        private void UpdateDictionarySelector(MyLocalization localization)
        {
            var names = localization.DictionarySystemNames.ToList();
            _ddDictionarySelector.choices = names;

            var activeDictionaryName = Settings.GetSystemLanguage(localization.ActiveDictionary.LangCode).ToString();
            _ddDictionarySelector.SetValueWithoutNotify(activeDictionaryName);
        }

        private void SaveChanges(string msg)
        {
            saveChangesMessage = msg;

            base.SaveChanges();
            MyLocalization.Instance.Save();

            if (_logsEnabled)
                Debug.Log(msg);
        }
    }
}
