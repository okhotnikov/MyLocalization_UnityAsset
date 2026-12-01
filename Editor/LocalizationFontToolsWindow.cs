namespace MLoc.Editor
{
    using System;
    using System.Linq;
    using TMPro;
    using UnityEditor;
    using UnityEditor.UIElements;
    using UnityEngine;
    using UnityEngine.UIElements;

    internal sealed class LocalizationFontToolsWindow : EditorWindow
    {
        private const string StylePath = "Packages/com.eokhotnikov.mylocalization/Editor/uss/";
        [SerializeField] private string _report = "Preview charsets to review changes and font coverage before exporting.";
        private TextField _reportField;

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
            hero.Add(new Label("LOCALIZATION / FONT TOOLS") { name = "fontToolsEyebrow" });
            hero.Add(new Label("Character sets and static TMP fonts") { name = "fontToolsTitle" });
            scroll.Add(hero);

            var settings = LocalizationFontSettings.instance;
            scroll.Add(Heading("Character groups"));
            scroll.Add(Note($"Dictionary: {Settings.DictionaryAssetsFilePath}. Paths are relative to the project root. Space and required characters are collected before optional subtraction."));
            foreach (var group in settings.groups.ToArray())
                scroll.Add(GroupView(group));
            var groupActions = Row();
            groupActions.Add(new Button(() =>
            {
                settings.groups.Add(new LocalizationCharsetGroup { name = "NewGroup", outputPath = "LocalizationCharsets/NewGroup.txt" });
                SaveAndRebuild();
            }) { text = "Add group" });
            groupActions.Add(new Button(() => Run(() => LocalizationCharsetExporter.Export(settings.groups, false))) { text = "Preview and check coverage" });
            groupActions.Add(Primary("Export all charsets", () => Run(() => LocalizationCharsetExporter.Export(settings.groups, true))));
            scroll.Add(groupActions);

            scroll.Add(Heading("Static TMP font generator"));
            scroll.Add(Note("Point size 0 uses the reference's actual face size; -1 enables auto sizing. Atlas dimensions 0 use the reference. Padding 0 scales the reference padding to preserve its sampling ratio. Fixed size can produce a partial atlas; review the report."));
            scroll.Add(ObjectInput("Source Font", typeof(Font), settings.sourceFont, value => settings.sourceFont = (Font)value));
            scroll.Add(ObjectInput("Reference TMP asset", typeof(TMP_FontAsset), settings.referenceFont, value => settings.referenceFont = (TMP_FontAsset)value));
            scroll.Add(IntegerInput("Point size (0 reference, -1 auto)", settings.pointSize, value => settings.pointSize = value));
            scroll.Add(IntegerInput("Atlas width (0 reference)", settings.atlasWidth, value => settings.atlasWidth = value));
            scroll.Add(IntegerInput("Atlas height (0 reference)", settings.atlasHeight, value => settings.atlasHeight = value));
            scroll.Add(IntegerInput("Padding (0 proportional)", settings.padding, value => settings.padding = value));
            scroll.Add(TextInput("Language (empty for static)", settings.language, value => settings.language = value));
            scroll.Add(Note("Language jobs require a Resources output folder. They register Resources paths in the language font configuration instead of adding static fallback references."));
            scroll.Add(TextInput("Charset .txt path", settings.charsetPath, value => settings.charsetPath = value));
            scroll.Add(TextInput("Output .asset path", settings.outputPath, value => settings.outputPath = value));
            var fallbackSection = new Foldout { text = "Add generated asset to these fallback tables", value = true };
            for (var i = 0; i < settings.fallbackTargets.Count; i++)
            {
                var index = i;
                var row = Row();
                row.Add(ObjectInput("Main TMP asset", typeof(TMP_FontAsset), settings.fallbackTargets[index], value => settings.fallbackTargets[index] = (TMP_FontAsset)value));
                row.Add(new Button(() => { settings.fallbackTargets.RemoveAt(index); SaveAndRebuild(); }) { text = "Remove" });
                fallbackSection.Add(row);
            }
            fallbackSection.Add(new Button(() => { settings.fallbackTargets.Add(null); SaveAndRebuild(); }) { text = "Add main font" });
            scroll.Add(fallbackSection);
            var generationActions = Row();
            var generateButton = Primary("Generate static font", () => Run(() => LocalizationFontGenerator.Generate(new LocalizationFontGenerationJob
            {
                sourceFontPath = AssetDatabase.GetAssetPath(settings.sourceFont),
                referenceFontPath = AssetDatabase.GetAssetPath(settings.referenceFont),
                charsetPath = settings.charsetPath,
                outputPath = settings.outputPath,
                pointSize = settings.pointSize,
                atlasWidth = settings.atlasWidth,
                atlasHeight = settings.atlasHeight,
                padding = settings.padding,
                language = settings.language,
                fallbackFontPaths = settings.fallbackTargets.Where(font => font != null).Select(AssetDatabase.GetAssetPath).ToArray()
            }).ToString()));
            var batchButton = new Button(RunBatchFile) { text = "Run JSON batch..." };
#if !UNITY_6000_3_OR_NEWER
            scroll.Add(Note("Static TMP font generation requires Unity 6000.3 or newer."));
            generateButton.SetEnabled(false);
            batchButton.SetEnabled(false);
#endif
            generationActions.Add(generateButton);
            generationActions.Add(batchButton);
            scroll.Add(generationActions);
            scroll.Add(Note("Batch method: MLoc.Editor.LocalizationFontGenerator.RunBatch; argument: -localizationFontJobs <json-path>. Generation replaces the glyph data and does not import OpenType feature tables."));
            var reportHeading = Row();
            reportHeading.Add(Heading("Report"));
            reportHeading.Add(new Button(() => EditorGUIUtility.systemCopyBuffer = _report) { text = "Copy report" });
            scroll.Add(reportHeading);
            _reportField = new TextField { multiline = true, isReadOnly = true, value = _report };
            _reportField.AddToClassList("ml-font-report");
            scroll.Add(_reportField);
        }

        private VisualElement GroupView(LocalizationCharsetGroup group)
        {
            var settings = LocalizationFontSettings.instance;
            var foldout = new Foldout { text = group.name, value = false };
            foldout.AddToClassList("ml-font-group");
            foldout.Add(TextInput("Name", group.name, value => { group.name = value; foldout.text = value; }));
            foldout.Add(TextInput("Language codes", group.languageCodes, value => group.languageCodes = value));
            foldout.Add(TextInput("Keys (comma-separated, empty all)", group.keys, value => group.keys = value));
            foldout.Add(Note("Keys match exactly. Filtered groups may reuse languages from full character groups."));
            var defaultGroup = new Toggle("Include unassigned languages") { value = group.includeUnassignedLanguages };
            defaultGroup.tooltip = "At most one default group. It also includes languages not assigned to any other group.";
            defaultGroup.RegisterValueChangedCallback(change => { group.includeUnassignedLanguages = change.newValue; settings.SaveSettings(); });
            foldout.Add(defaultGroup);
            foldout.Add(TextInput("Required characters", group.requiredCharacters, value => group.requiredCharacters = value));
            foldout.Add(TextInput("Output .txt path", group.outputPath, value => group.outputPath = value));
            var coverage = ObjectInput("Check coverage in Font / TMP", typeof(UnityEngine.Object), group.coverageFont, value =>
            {
                if (value != null && value is not Font && value is not TMP_FontAsset)
                    throw new ArgumentException("Coverage accepts only Font or TMP_FontAsset.");
                group.coverageFont = value;
            });
            foldout.Add(coverage);
            foldout.Add(ObjectInput("Subtract main TMP coverage", typeof(TMP_FontAsset), group.subtractFont, value => group.subtractFont = (TMP_FontAsset)value));
            foldout.Add(Note("Coverage reads this asset only, without its fallback chain or dynamic glyph insertion. Clear the subtraction field to keep every collected character."));
            foldout.Add(new Button(() => { settings.groups.Remove(group); SaveAndRebuild(); }) { text = "Remove group" });
            return foldout;
        }

        private static TextField TextInput(string label, string value, Action<string> assign)
        {
            var field = new TextField(label) { value = value ?? "", isDelayed = true };
            field.RegisterValueChangedCallback(change => { assign(change.newValue); LocalizationFontSettings.instance.SaveSettings(); });
            return field;
        }

        private static IntegerField IntegerInput(string label, int value, Action<int> assign)
        {
            var field = new IntegerField(label) { value = value, isDelayed = true };
            field.RegisterValueChangedCallback(change => { assign(change.newValue); LocalizationFontSettings.instance.SaveSettings(); });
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
                    LocalizationFontSettings.instance.SaveSettings();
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
                LocalizationFontSettings.instance.SaveSettings();
                SetReport(operation());
            }
            catch (Exception exception)
            {
                SetReport($"Operation failed: {exception.Message}");
                Debug.LogError(_report);
            }
        }

        private void RunBatchFile()
        {
            var path = EditorUtility.OpenFilePanel("Localization font jobs", "", "json");
            if (string.IsNullOrEmpty(path))
                return;
            Run(() =>
            {
                LocalizationFontGenerator.RunBatchFile(path);
                return "JSON batch completed. Per-font results are in the Console.";
            });
        }

        private void SetReport(string text)
        {
            _report = text;
            _reportField?.SetValueWithoutNotify(text);
        }

        private void SaveAndRebuild()
        {
            LocalizationFontSettings.instance.SaveSettings();
            CreateGUI();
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
