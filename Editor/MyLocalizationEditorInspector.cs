namespace MLoc.Editor
{
    using System.Linq;
    using UnityEditor;
    using UnityEngine;

    public static class MyLocalizationEditorInspector
    {
        [InitializeOnLoadMethod]
        public static void Initialize()
        {
            EditorApplication.delayCall += InitializeLocalization;
        }

        private static void InitializeLocalization()
        {
            var localization = MyLocalization.Instance;
            RestorePreviewLanguage(localization, MyLocalizationEditorSettings.instance.PreviewLanguageCode);
        }

        internal static void RestorePreviewLanguage(MyLocalization localization, LanguageCode preferred)
        {
            if (!localization.IsSynced)
                return;

            var available = localization.DictionaryLangCodes;
            if (available.Contains(preferred))
                localization.SetPreviewLanguage(preferred);
            else if (!available.Contains(localization.PreviewLanguageCode))
                localization.SetPreviewLanguage(localization.ActiveDictionaryLangCode);
        }

        [MenuItem("Assets/MyLocalization/Reset localization")]
        public static void ResetLocalization()
        {
            MyLocalization.Instance.ForceReload();
            Show().Init();
        }

        [MenuItem("Window/MyLocalization")]
        public static MyLocalizationEditorWindow Show()
        {
            var w = EditorWindow.GetWindow<MyLocalizationEditorWindow>();
            w.titleContent = new GUIContent("MyLocalization");
            w.minSize = new Vector2(720f, 520f);
            w.Focus();

            return w;
        }
    }
}
