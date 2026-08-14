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
        }

        protected virtual void DisableInternal()
        {
            if (_subscribedLocalization == null)
                return;

            _subscribedLocalization.OnDictionaryChanged -= UpdateLocalization;
            _subscribedLocalization.OnLanguageChanged -= UpdateLocalization;
            _subscribedLocalization = null;
        }

        protected virtual void UpdateLocalization(MyLocalizationDictionary dictionary)
        {
            RefreshLocalization();
        }

        public bool RefreshLocalization()
        {
            var updated = TryUpdateLocalization(out _);
            if (!updated)
                return false;

            SetDirty();
            RecordPrefabInstancePropertyModifications();
            return true;
        }

        protected virtual bool TryUpdateLocalization(out string newLocalizedText)
        {
            newLocalizedText = string.Empty;

            if (string.IsNullOrEmpty(_data.TagGuid))
            {
                return false;
            }

            if (!MyLocalization.Instance.TryGet(_data.TagGuid, out var localizedText))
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

        private void SetDirty()
        {
            if (Application.isPlaying)
                return;

            SetDirty(this);
            SetDirty(Target);
        }

        private void RecordPrefabInstancePropertyModifications()
        {
            if (Application.isPlaying)
                return;

            RecordPrefabInstancePropertyModifications(this);
            RecordPrefabInstancePropertyModifications(Target);
        }

        private void SetDirty(UnityEngine.Object obj)
        {
            if (obj == null)
                return;

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(obj);
#endif
        }

        private void RecordPrefabInstancePropertyModifications(UnityEngine.Object obj)
        {
            if (obj == null)
                return;

#if UNITY_EDITOR
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
#endif
        }
    }
}
