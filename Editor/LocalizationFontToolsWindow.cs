namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using TMPro;
    using UnityEditor;
    using UnityEditor.UIElements;
    using UnityEngine;
    using UnityEngine.UIElements;

    internal sealed class LocalizationFontToolsWindow : EditorWindow
    {
        private const string StylePath = "Packages/com.eokhotnikov.mylocalization/Editor/uss/";
        [SerializeField] private string _report = "Load a config or enter a JSON path and add a group. Preview coverage before building.";
        [SerializeField] private string _configPath = "";
        [SerializeField] private List<LocalizationCharsetGroup> _groups;
        private TextField _reportField;

        private static string ConfigPreferenceKey => "MyLocalization.CharsetConfigPath:" + Application.dataPath;

        private void OnEnable()
        {
            var rememberedPath = EditorPrefs.GetString(ConfigPreferenceKey, "");
            if (_configPath != rememberedPath)
            {
                _configPath = rememberedPath;
                _groups = null;
            }
            if (!string.IsNullOrWhiteSpace(_configPath) && (_groups == null || _groups.Count == 0))
                Run(() => LoadConfig(_configPath));
        }

        [MenuItem("Window/MyLocalization Font Tools")]
        public static void Open()
        {
            var window = GetWindow<LocalizationFontToolsWindow>();
            window.titleContent = new GUIContent("Localization Font Tools");
            window.minSize = new Vector2(600, 540);
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("ml-font-tools");
            root.EnableInClassList("ml-theme--dark", EditorGUIUtility.isProSkin);
            root.EnableInClassList("ml-theme--light", !EditorGUIUtility.isProSkin);
            foreach (var file in new[] { "mylocalization-theme.uss", "mylocalization-font-tools.uss" })
            {
                var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath + file);
                if (style != null) root.styleSheets.Add(style);
            }
            var scroll = new ScrollView();
            root.Add(scroll);
            var hero = new VisualElement();
            hero.AddToClassList("ml-hero");
            hero.Add(new Label("TMP character sets") { name = "fontToolsTitle" });
            scroll.Add(hero);

            scroll.Add(Heading("Configuration"));
            scroll.Add(Note($"Dictionary  \u00B7  {Settings.DictionaryAssetsFilePath}\nPaths are relative to the project root. Use Characters from File in TMP Font Asset Creator to update atlases."));
            scroll.Add(TextInput("Charset JSON config", _configPath, value => _configPath = value));
            var configActions = Row();
            configActions.Add(new Button(BrowseConfig) { text = "Browse..." });
            configActions.Add(new Button(() => Run(() =>
            {
                var report = LoadConfig(_configPath);
                CreateGUI();
                return report;
            })) { text = "Load config" });
            configActions.Add(new Button(() => Run(() =>
            {
                LocalizationCharsetExporter.SaveGroups(_configPath, _groups);
                EditorPrefs.SetString(ConfigPreferenceKey, _configPath);
                return "Charset config saved.";
            })) { text = "Save config" });
            scroll.Add(configActions);
            scroll.Add(Heading("Character groups"));
            _groups ??= new List<LocalizationCharsetGroup>();
            foreach (var group in _groups.ToArray())
                scroll.Add(GroupView(group));
            var groupActions = Row();
            groupActions.Add(new Button(() => Run(() =>
            {
                var folder = Path.GetDirectoryName(LocalizationCharsetExporter.ResolvePath(_configPath));
                _groups.Add(new LocalizationCharsetGroup { name = "NewGroup", outputPath = ProjectRelativePath(Path.Combine(folder, "NewGroup.txt")) });
                CreateGUI();
                return "Group added. Save config to keep the change.";
            })) { text = "Add group" });
            groupActions.Add(new Button(() => Run(() => LocalizationCharsetExporter.Export(_groups, false))) { text = "Preview and check coverage" });
            groupActions.Add(Primary("Build all charsets", () => Run(() => LocalizationCharsetExporter.Export(_groups, true))));
            scroll.Add(groupActions);
            scroll.Add(Note("Save config after editing groups so batch runs use the same settings. Subtract group reads the complete charset of a group without subtraction, independent of file or atlas generation order."));
            scroll.Add(Note("Batch method: MLoc.Editor.LocalizationCharsetExporter.RunBatch; argument: -localizationCharsets <json-path>. Each output must be a unique .txt file inside Assets."));
            var reportHeading = Row();
            reportHeading.Add(Heading("Report"));
            reportHeading.Add(new Button(() => EditorGUIUtility.systemCopyBuffer = _report) { text = "Copy report" });
            scroll.Add(reportHeading);
            _reportField = new TextField { multiline = true, isReadOnly = true, value = _report };
            _reportField.AddToClassList("ml-font-report");
            scroll.Add(_reportField);
        }

        private string LoadConfig(string path)
        {
            _groups = LocalizationCharsetExporter.LoadGroups(path);
            _configPath = path;
            EditorPrefs.SetString(ConfigPreferenceKey, _configPath);
            return "Charset config loaded.";
        }

        private void BrowseConfig()
        {
            var path = EditorUtility.OpenFilePanel("Select charset config", Application.dataPath, "json");
            if (string.IsNullOrEmpty(path))
                return;
            Run(() =>
            {
                var report = LoadConfig(ProjectRelativePath(path));
                CreateGUI();
                return report;
            });
        }

        private static string ProjectRelativePath(string path) => Path.GetRelativePath(Directory.GetParent(Application.dataPath).FullName, path).Replace('\\', '/');

        private VisualElement GroupView(LocalizationCharsetGroup group)
        {
            var foldout = new Foldout { text = group.name, value = false };
            foldout.AddToClassList("ml-font-group");
            foldout.Add(TextInput("Name", group.name, value => { group.name = value; foldout.text = value; }));
            foldout.Add(TextInput("Language codes", group.languageCodes, value => group.languageCodes = value));
            foldout.Add(TextInput("Keys (comma-separated, empty all)", group.keys, value => group.keys = value));
            foldout.Add(Note("Keys match exactly. Filtered groups may reuse languages from full character groups."));
            var defaultGroup = new Toggle("Include unassigned languages") { value = group.includeUnassignedLanguages };
            defaultGroup.tooltip = "At most one default group. It also includes languages not assigned to any other group.";
            defaultGroup.RegisterValueChangedCallback(change => group.includeUnassignedLanguages = change.newValue);
            foldout.Add(defaultGroup);
            var upperCase = new Toggle("Add upper-case forms") { value = group.addUpperCaseForms };
            upperCase.tooltip = "Adds the upper-case form of each lower-case letter (invariant culture plus the Turkish dotted I) for TMP UpperCase and SmallCaps styles.";
            upperCase.RegisterValueChangedCallback(change => group.addUpperCaseForms = change.newValue);
            foldout.Add(upperCase);
            foldout.Add(TextInput("Required characters", group.requiredCharacters, value => group.requiredCharacters = value));
            foldout.Add(TextInput("Output .txt path", group.outputPath, value => group.outputPath = value));
            var coverage = ObjectInput("Check coverage in Font / TMP", typeof(UnityEngine.Object), AssetDatabase.LoadMainAssetAtPath(group.coverageFont ?? ""), value =>
            {
                if (value != null && value is not Font && value is not TMP_FontAsset)
                    throw new ArgumentException("Coverage accepts only Font or TMP_FontAsset.");
                group.coverageFont = AssetDatabase.GetAssetPath(value);
            });
            foldout.Add(coverage);
            foldout.Add(TextInput("Include groups (comma-separated)", group.includeGroups, value => group.includeGroups = value));
            foldout.Add(TextInput("Subtract group (empty keeps all)", group.subtractGroup, value => group.subtractGroup = value));
            foldout.Add(Note("Coverage reads the selected font only, without fallbacks or dynamic glyph insertion. Group subtraction uses dictionary charsets, never font coverage."));
            var remove = new Button(() => { _groups.Remove(group); CreateGUI(); }) { text = "Remove group" };
            remove.AddToClassList("ml-button--danger");
            foldout.Add(remove);
            return foldout;
        }

        private static TextField TextInput(string label, string value, Action<string> assign)
        {
            var field = new TextField(label) { value = value ?? "", isDelayed = true };
            field.RegisterValueChangedCallback(change => assign(change.newValue));
            return field;
        }

        private ObjectField ObjectInput(string label, Type type, UnityEngine.Object value, Action<UnityEngine.Object> assign)
        {
            var field = new ObjectField(label) { objectType = type, allowSceneObjects = false, value = value };
            field.RegisterValueChangedCallback(change =>
            {
                try
                {
                    assign(change.newValue);
                }
                catch (Exception exception)
                {
                    field.SetValueWithoutNotify(change.previousValue);
                    SetReport(exception.Message);
                }
            });
            return field;
        }

        private void Run(Func<string> operation)
        {
            try
            {
                SetReport(operation());
            }
            catch (Exception exception)
            {
                SetReport($"Operation failed: {exception.Message}");
                Debug.LogError(_report);
            }
        }

        private void SetReport(string text)
        {
            _report = text;
            _reportField?.SetValueWithoutNotify(text);
        }

        private static Label Heading(string text)
        {
            var label = new Label(text);
            label.AddToClassList("ml-font-heading");
            return label;
        }

        private static Label Note(string text)
        {
            var label = new Label(text);
            label.AddToClassList("ml-font-note");
            return label;
        }

        private static VisualElement Row()
        {
            var row = new VisualElement();
            row.AddToClassList("ml-font-row");
            return row;
        }

        private static Button Primary(string text, Action action)
        {
            var button = new Button(action) { text = text };
            button.AddToClassList("ml-button--primary");
            return button;
        }
    }
}
