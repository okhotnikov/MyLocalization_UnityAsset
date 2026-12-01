namespace MLoc.Targets
{
    using System;
    using MLoc.Data;
    using UnityEngine;

    [Serializable, ExecuteAlways, ExecuteInEditMode]
    public abstract class BaseMyLocalizationTarget : MonoBehaviour
    {
        [SerializeField] protected MyLocalizationTarget _data = new();
        protected virtual UnityEngine.Object Target { get; } = null;
        private MyLocalization _subscribedLocalization;

        public string LocalizationKey => _data.TagGuid;

        public void SetLocalizationKey(string key)
        {
            _data.TagGuid = key;
            SetLocalizedText(MyLocalization.Get(key));
        }

        protected virtual void OnValidate()
        {
#if UNITY_EDITOR
            RefreshLocalization();
#endif
        }

        protected virtual void Start()
        {
#if UNITY_EDITOR
            RefreshLocalization();
#endif
        }

        protected virtual void OnEnable()
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
            {
                EnableInternal();
            }
            else
            {
                UnityEditor.EditorApplication.delayCall -= EnableInternal;
                UnityEditor.EditorApplication.delayCall += EnableInternal;
            }
#else
            EnableInternal();
#endif
        }

        protected virtual void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= EnableInternal;
#endif
            DisableInternal();
        }

        protected virtual void EnableInternal()
        {
            if (this == null || !isActiveAndEnabled)
                return;

            RefreshLocalization();

            DisableInternal();
            _subscribedLocalization = MyLocalization.Instance;
            _subscribedLocalization.OnDictionaryChanged += UpdateLocalization;
            _subscribedLocalization.OnLanguageChanged += UpdateLocalization;
            _subscribedLocalization.OnPreviewLanguageChanged += UpdatePreviewLocalization;
        }

        protected virtual void DisableInternal()
        {
            if (_subscribedLocalization == null)
                return;

            _subscribedLocalization.OnDictionaryChanged -= UpdateLocalization;
            _subscribedLocalization.OnLanguageChanged -= UpdateLocalization;
            _subscribedLocalization.OnPreviewLanguageChanged -= UpdatePreviewLocalization;
            _subscribedLocalization = null;
        }

        protected virtual void UpdateLocalization(MyLocalizationDictionary dictionary)
        {
            RefreshLocalization();
        }

        private void UpdatePreviewLocalization(LanguageCode languageCode)
        {
            if (!Application.isPlaying)
                RefreshLocalization();
        }

        public bool RefreshLocalization() => TryUpdateLocalization(out _);

        protected virtual bool TryUpdateLocalization(out string newLocalizedText)
        {
            newLocalizedText = string.Empty;

            if (string.IsNullOrEmpty(_data.TagGuid))
            {
                return false;
            }

            var localization = MyLocalization.Instance;
#if UNITY_EDITOR
            var found = Application.isPlaying
                ? localization.TryGet(_data.TagGuid, out var localizedText)
                : localization.TryGet(localization.PreviewLanguageCode, _data.TagGuid, out localizedText);
#else
            var found = localization.TryGet(_data.TagGuid, out var localizedText);
#endif
            if (!found)
            {
                Debug.LogError($"Localized text with GUID='{_data.TagGuid}' not found in database", this);
                return false;
            }

            newLocalizedText = localizedText;
            SetLocalizedText(newLocalizedText);

            return true;
        }

        protected abstract string GetBaseText();

        protected abstract void SetLocalizedText(string value);
    }
}
