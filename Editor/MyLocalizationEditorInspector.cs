namespace MLoc.Editor
{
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
            if (localization.IsSynced)
                localization.SetPreviewLanguage(MyLocalizationEditorSettings.instance.PreviewLanguageCode);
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
