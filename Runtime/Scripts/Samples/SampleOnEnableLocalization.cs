using MLoc;
using MLoc.Data;
using TMPro;
using UnityEngine;

[ExecuteInEditMode]
public class SampleOnEnableLocalization : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _target;
    [SerializeField] private string _tag;
    private MyLocalization _localization;

    private void OnEnable()
    {
        if (_target == null)
        {
            Debug.LogError("TextMeshProUGUI is not assigned.");
            return;
        }

        if (string.IsNullOrEmpty(_tag))
        {
            Debug.LogError("Tag is not assigned.");
            return;
        }

        _localization = MyLocalization.Instance;
        if (!_localization.IsLoaded)
        {
            Debug.LogError("Localization is not loaded.");
            return;
        }

        if (!_localization.IsSynced)
        {
            Debug.LogError("Localization is not synced.");
            return;
        }

        _localization.OnLanguageChanged -= UpdateLocalization;
        _localization.OnLanguageChanged += UpdateLocalization;
        _localization.OnDictionaryChanged -= UpdateLocalization;
        _localization.OnDictionaryChanged += UpdateLocalization;
        UpdateLocalization(_localization.ActiveDictionary);
    }

    private void OnDisable()
    {
        if (_localization == null)
            return;

        _localization.OnLanguageChanged -= UpdateLocalization;
        _localization.OnDictionaryChanged -= UpdateLocalization;
        _localization = null;
    }

    private void UpdateLocalization(MyLocalizationDictionary _)
    {
        _target.text = _localization.GetLocalized(_tag);
    }
}
