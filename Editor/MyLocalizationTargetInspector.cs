namespace MLoc.Editor
{
    using MLoc.Data;
    using MLoc.Targets;
    using UnityEditor;
    using UnityEditor.UIElements;
    using UnityEngine;
    using UnityEngine.UIElements;

    [CustomEditor(typeof(BaseMyLocalizationTarget), true)]
    public class MyLocalizationTargetInspector : Editor
    {
        [SerializeField] VisualTreeAsset _mainInspectorAsset;

        private MyLocalization _localization;
        private VisualElement _dataViewContainer;
        private Label _labelActiveDictionary;
        private Label _labelTargetStatus;
        private PropertyField _dataField;
        private MyLocalizationDictionary _displayedDictionary;
        private LanguageCode _displayedLanguage = LanguageCode.xx;
        private int _displayedPairCount = -1;
        private IVisualElementScheduledItem _localizationStateMonitor;
        private bool _refreshScheduled;

        private void OnEnable()
        {
            BindLocalization(MyLocalization.Instance);
        }

        private void OnDisable()
        {
            EditorApplication.delayCall -= RefreshLocalizationInspector;
            _refreshScheduled = false;
            _localizationStateMonitor?.Pause();
            _localizationStateMonitor = null;
            BindLocalization(null);
        }

        public override VisualElement CreateInspectorGUI()
        {
            var root = _mainInspectorAsset.Instantiate();
            var inspectorRoot = root.Query<VisualElement>("targetInspectorRoot").First();
            inspectorRoot?.AddToClassList(EditorGUIUtility.isProSkin ? "ml-theme--dark" : "ml-theme--light");

            _labelActiveDictionary = root.Query<Label>("activeDictionaryLabel").First();
            _labelTargetStatus = root.Query<Label>("targetStatusLabel").First();
            UpdateDictionaryStatus();

            var targetProp = serializedObject.FindProperty("_target");
            if (targetProp != null)
            {
                var targetField = new PropertyField(targetProp, "TextMeshPro target");
                targetField.AddToClassList("ml-inspector-property");
                targetField.Bind(serializedObject);
                targetField.RegisterValueChangeCallback(_ =>
                {
                    serializedObject.ApplyModifiedProperties();
                    UpdateTargetStatus(serializedObject.FindProperty("_target"));
                });
                root.Q<VisualElement>("targetViewContainer").Add(targetField);
            }
            UpdateTargetStatus(targetProp);

            _dataViewContainer = root.Q<VisualElement>("dataViewContainer");
            RebuildDataField();
            CaptureLocalizationState();

            _localizationStateMonitor?.Pause();
            _localizationStateMonitor = inspectorRoot?.schedule
                .Execute(CheckLocalizationState)
                .Every(250);

            return root;
        }

        private void OnDictionaryChanged(MyLocalizationDictionary dictionary)
        {
            ScheduleLocalizationRefresh();
        }

        private void OnLanguageChanged(MyLocalizationDictionary dictionary)
        {
            ScheduleLocalizationRefresh();
        }

        private void OnPreviewLanguageChanged(LanguageCode languageCode)
        {
            ScheduleLocalizationRefresh();
        }

        private void ScheduleLocalizationRefresh()
        {
            if (_refreshScheduled)
                return;

            _refreshScheduled = true;
            EditorApplication.delayCall += RefreshLocalizationInspector;
        }

        private void RefreshLocalizationInspector()
        {
            EditorApplication.delayCall -= RefreshLocalizationInspector;
            _refreshScheduled = false;

            if (this == null || target == null)
                return;

            var currentLocalization = MyLocalization.Instance;
            if (!ReferenceEquals(_localization, currentLocalization))
                BindLocalization(currentLocalization);

            UpdateDictionaryStatus();
            if (_dataViewContainer != null)
            {
                serializedObject.Update();
                RebuildDataField();
            }

            if (target is BaseMyLocalizationTarget localizationTarget)
                localizationTarget.RefreshLocalization();

            CaptureLocalizationState();
            Repaint();
        }

        private void CheckLocalizationState()
        {
            var currentLocalization = MyLocalization.Instance;
            var currentDictionary = currentLocalization?.ActiveDictionary;
            var currentLanguage = GetDisplayedLanguage(currentLocalization);
            var currentPairCount = currentDictionary?.TranslatePairs?.Count ?? 0;

            if (!ReferenceEquals(_localization, currentLocalization) ||
                !ReferenceEquals(_displayedDictionary, currentDictionary) ||
                _displayedLanguage != currentLanguage ||
                _displayedPairCount != currentPairCount)
            {
                ScheduleLocalizationRefresh();
            }
        }

        private void CaptureLocalizationState()
        {
            _displayedDictionary = _localization?.ActiveDictionary;
            _displayedLanguage = GetDisplayedLanguage(_localization);
            _displayedPairCount = _displayedDictionary?.TranslatePairs?.Count ?? 0;
        }

        private void BindLocalization(MyLocalization localization)
        {
            if (ReferenceEquals(_localization, localization))
                return;

            if (_localization != null)
            {
                _localization.OnDictionaryChanged -= OnDictionaryChanged;
                _localization.OnLanguageChanged -= OnLanguageChanged;
                _localization.OnPreviewLanguageChanged -= OnPreviewLanguageChanged;
            }

            _localization = localization;
            if (_localization != null)
            {
                _localization.OnDictionaryChanged += OnDictionaryChanged;
                _localization.OnLanguageChanged += OnLanguageChanged;
                _localization.OnPreviewLanguageChanged += OnPreviewLanguageChanged;
            }
        }

        private void RebuildDataField()
        {
            if (_dataViewContainer == null)
                return;

            _dataField?.RemoveFromHierarchy();
            var dataProp = serializedObject.FindProperty("_data");
            if (dataProp == null)
                return;

            _dataField = new PropertyField(dataProp, string.Empty);
            _dataField.AddToClassList("ml-inspector-data-field");
            _dataField.Bind(serializedObject);
            _dataViewContainer.Add(_dataField);
        }

        private void UpdateDictionaryStatus()
        {
            if (_labelActiveDictionary == null)
                return;

            _labelActiveDictionary.RemoveFromClassList("ml-inspector-dictionary-chip--warning");
            if (_localization == null || !_localization.IsSynced)
            {
                _labelActiveDictionary.text = "DICTIONARY NOT READY";
                _labelActiveDictionary.AddToClassList("ml-inspector-dictionary-chip--warning");
                return;
            }

            var language = Settings.GetSystemLanguage(GetDisplayedLanguage(_localization)).ToString();
            var mode = Application.isPlaying ? "RUNTIME" : "PREVIEW";
            _labelActiveDictionary.text = $"{language.ToUpperInvariant()} \u00B7 {mode}";
        }

        private static LanguageCode GetDisplayedLanguage(MyLocalization localization)
        {
            if (localization == null)
                return LanguageCode.xx;

            return Application.isPlaying
                ? localization.ActiveDictionaryLangCode
                : localization.PreviewLanguageCode;
        }

        private void UpdateTargetStatus(SerializedProperty targetProperty)
        {
            if (_labelTargetStatus == null)
                return;

            var connected = targetProperty?.objectReferenceValue != null;
            _labelTargetStatus.text = connected ? "CONNECTED" : "AUTO-DETECT";
            _labelTargetStatus.EnableInClassList("ml-inspector-status-chip--success", connected);
            _labelTargetStatus.EnableInClassList("ml-inspector-status-chip--warning", !connected);
            _labelTargetStatus.tooltip = connected
                ? "The component is connected to a TextMeshPro target."
                : "The component will try to find or create a TextMeshPro target on this GameObject.";
        }
    }
}
