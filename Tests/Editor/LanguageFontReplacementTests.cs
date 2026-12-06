namespace MLoc.Editor.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using MLoc;
    using NUnit.Framework;
    using TMPro;
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.TestTools;
    using UnityEngine.TextCore;
    using Object = UnityEngine.Object;

    public class LanguageFontReplacementTests
    {
        private const string FontPath = "MyLocalizationFontTests/Replacement";
        private const string MaterialPath = "MyLocalizationFontTests/MainPreset";
        private const string TextMainPath = "MyLocalizationFontTests/TextMain";
        private const string TextReplacementPath = "MyLocalizationFontTests/TextReplacement";
        private const string TextFallbackPath = "MyLocalizationFontTests/TextFallback";
        private readonly List<Object> _temporary = new();
        private readonly List<TMP_FontAsset> _resourceFonts = new();
        private LocalizationFontFallbackConfig _config;
        private TMP_FontAsset _main;
        private string _assetFolder;
        private Shader _shader;

        [SetUp]
        public void SetUp()
        {
            ResetCache();
            _assetFolder = "Assets/MyLocalizationFontTests-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", _assetFolder.Substring("Assets/".Length));
            AssetDatabase.CreateFolder(_assetFolder, "Resources");
            AssetDatabase.CreateFolder(_assetFolder + "/Resources", "MyLocalizationFontTests");
            var shaderPath = _assetFolder + "/FontTest.shader";
            File.WriteAllText(shaderPath, @"Shader ""Hidden/MyLocalization/FontTests"" {
                Properties {
                    _MainTex (""Atlas"", 2D) = ""white"" {}
                    _FaceDilate (""Dilate"", Float) = 0
                    _OutlineWidth (""Outline"", Float) = 0
                    _OutlineSoftness (""Softness"", Float) = 0
                    _GradientScale (""Gradient"", Float) = 2
                    _TextureWidth (""Width"", Float) = 4
                    _TextureHeight (""Height"", Float) = 4
                    _WeightNormal (""Normal"", Float) = 0
                    _WeightBold (""Bold"", Float) = 0.5
                    _ScaleRatioA (""Ratio"", Float) = 1
                    _PerspectiveFilter (""Perspective"", Float) = 0.875
                    _CullMode (""Cull"", Float) = 0
                }
                SubShader { Pass {
                    CGPROGRAM
                    #pragma vertex vert
                    #pragma fragment frag
                    #include ""UnityCG.cginc""
                    float4 vert(float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
                    fixed4 frag() : SV_Target { return fixed4(1, 1, 1, 1); }
                    ENDCG
                } }
            }");
            AssetDatabase.ImportAsset(shaderPath, ImportAssetOptions.ForceSynchronousImport);
            _shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            Assert.That(_shader, Is.Not.Null);
            CreateFont(FontPath);
            var main = CreateFont(TextMainPath);
            var replacement = CreateFont(TextReplacementPath);
            CreateFont(TextFallbackPath);
            CreateFont("MyLocalizationFontTests/SecondReplacement");
            CreateFont("MyLocalizationFontTests/SecondTextFallback");
            CreatePreset(MaterialPath, main);
            CreatePreset("MyLocalizationFontTests/SecondPreset", replacement);
            CreatePreset("MyLocalizationFontTests/ReplacementPreset", replacement);
            AssetDatabase.SaveAssets();
            _config = Keep(ScriptableObject.CreateInstance<LocalizationFontFallbackConfig>());
            _main = Keep(ScriptableObject.CreateInstance<TMP_FontAsset>());
            _main.name = "Main";
            _main.material = Keep(new Material(_shader));
            _main.material.mainTexture = Keep(new Texture2D(2, 2));
        }

        [TearDown]
        public void TearDown()
        {
            ResetCache();
            for (var index = _temporary.Count - 1; index >= 0; index--)
            {
                if (_temporary[index] != null) Object.DestroyImmediate(_temporary[index]);
            }
            _temporary.Clear();
            foreach (var font in _resourceFonts)
            {
                if (font == null) continue;
                // AssetDatabase owns these sub-assets; TMP must not destroy them from OnDestroy.
                font.atlasTextures = null;
                font.material = null;
            }
            _resourceFonts.Clear();
            if (!string.IsNullOrEmpty(_assetFolder)) AssetDatabase.DeleteAsset(_assetFolder);
        }

        [Test]
        public void NewConfigHasNoReplacementsAndRegistrationIsIdempotent()
        {
            Assert.That(_config.Replacements, Is.Empty);
            Assert.That(_config.RegisterReplacement(_main, LanguageCode.ru, FontPath), Is.True);
            Assert.That(_config.RegisterReplacement(_main, LanguageCode.ru, FontPath), Is.False);
            Assert.That(_config.RegisterReplacement(_main, LanguageCode.ru, FontPath + " Outline"), Is.True);
            Assert.That(_config.Replacements.Count, Is.EqualTo(1));
            Assert.That(_config.Replacements[0].resourcePath, Is.EqualTo(FontPath + " Outline"));
        }

        [Test]
        public void MaterialRegistrationUpdatesOnlyItsPair()
        {
            var material = Keep(new Material(_main.material));
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            Assert.That(_config.RegisterMaterialReplacement(_main, LanguageCode.ru, material, MaterialPath), Is.True);
            Assert.That(_config.RegisterMaterialReplacement(_main, LanguageCode.ru, material, MaterialPath), Is.False);
            Assert.That(_config.RegisterMaterialReplacement(_main, LanguageCode.ru, material, MaterialPath + " Other"), Is.True);
            Assert.That(_config.Replacements[0].materials.Count, Is.EqualTo(1));
            Assert.That(_config.Replacements[0].materials[0].resourcePath, Is.EqualTo(MaterialPath + " Other"));
            Assert.That(_config.Replacements[0].resourcePath, Is.EqualTo(FontPath));
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath + " Outline");
            Assert.That(_config.Replacements[0].materials[0].mainMaterial, Is.SameAs(material));
        }

        [Test]
        public void ConfigSerializedBeforeReplacementsKeepsAnEmptyReplacementList()
        {
            JsonUtility.FromJsonOverwrite("{\"_entries\":[]}", _config);
            Assert.That(_config.Replacements, Is.Empty);
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out _, out _), Is.False);
        }

        [Test]
        public void RegistrationRejectsInvalidArgumentsAndUnregisteredMaterialOwner()
        {
            Assert.Throws<ArgumentException>(() => _config.RegisterReplacement(null, LanguageCode.ru, FontPath));
            Assert.Throws<ArgumentException>(() => _config.RegisterReplacement(_main, LanguageCode.xx, FontPath));
            Assert.Throws<ArgumentException>(() => _config.RegisterReplacement(_main, LanguageCode.ru, " "));
            Assert.Throws<ArgumentException>(() => _config.RegisterMaterialReplacement(null, LanguageCode.ru, _main.material, MaterialPath));
            Assert.Throws<ArgumentException>(() => _config.RegisterMaterialReplacement(_main, LanguageCode.xx, _main.material, MaterialPath));
            Assert.Throws<ArgumentException>(() => _config.RegisterMaterialReplacement(_main, LanguageCode.ru, null, MaterialPath));
            Assert.Throws<ArgumentException>(() => _config.RegisterMaterialReplacement(_main, LanguageCode.ru, _main.material, ""));
            Assert.Throws<InvalidOperationException>(() => _config.RegisterMaterialReplacement(_main, LanguageCode.ru, _main.material, MaterialPath));
        }

        [Test]
        public void SelectedLanguageReplacesFontAndDefaultMaterialAndReturnsToMain()
        {
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            var replacement = Resources.Load<TMP_FontAsset>(FontPath);

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out var font, out var material), Is.True);
            Assert.That(font, Is.SameAs(replacement));
            Assert.That(material, Is.Null);
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, font, font.material, out _, out _), Is.False);
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.en, font, font.material, out font, out material), Is.True);
            Assert.That(font, Is.SameAs(_main));
            Assert.That(material, Is.Null);
        }

        [Test]
        public void PresetResolvesInBothDirectionsWithoutLoadingOtherLanguages()
        {
            var preset = Keep(new Material(_main.material));
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            _config.RegisterMaterialReplacement(_main, LanguageCode.ru, preset, MaterialPath);
            _config.RegisterReplacement(_main, LanguageCode.ja, "Missing/UnselectedFont");
            _config.RegisterMaterialReplacement(_main, LanguageCode.ja, preset, "Missing/UnselectedMaterial");

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, preset, out var font, out var material), Is.True);
            Assert.That(material, Is.SameAs(Resources.Load<Material>(MaterialPath)));
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.en, font, material, out font, out material), Is.True);
            Assert.That(font, Is.SameAs(_main));
            Assert.That(material, Is.SameAs(preset));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void SwitchingBetweenReplacingLanguagesKeepsThePresetPair()
        {
            var preset = Keep(new Material(_main.material));
            const string secondFont = "MyLocalizationFontTests/SecondReplacement";
            const string secondMaterial = "MyLocalizationFontTests/SecondPreset";
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            _config.RegisterMaterialReplacement(_main, LanguageCode.ru, preset, MaterialPath);
            _config.RegisterReplacement(_main, LanguageCode.ja, secondFont);
            _config.RegisterMaterialReplacement(_main, LanguageCode.ja, preset, secondMaterial);

            LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, preset, out var font, out var material);
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ja, font, material, out font, out material), Is.True);
            Assert.That(font, Is.SameAs(Resources.Load<TMP_FontAsset>(secondFont)));
            Assert.That(material, Is.SameAs(Resources.Load<Material>(secondMaterial)));
        }

        [Test]
        public void UnpairedMaterialUsesDefaultAndWarnsOnlyOnce()
        {
            var preset = Keep(new Material(_main.material) { name = "Unpaired" });
            var replacement = Resources.Load<TMP_FontAsset>(FontPath);
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            LogAssert.Expect(LogType.Warning, $"Material 'Unpaired' of font 'Main' has no replacement for ru; the default material of '{replacement.name}' is used.");

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, preset, out var font, out var material), Is.True);
            Assert.That(font, Is.SameAs(replacement));
            Assert.That(material, Is.Null);
            LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, preset, out _, out _);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AlreadyReplacedFontKeepsUnpairedMaterialUntilTheLanguageChanges()
        {
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out var replacement, out _);
            var effect = Keep(new Material(replacement.material) { name = "RuntimeEffect" });
            effect.SetFloat("_FaceDilate", 0.25f);

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, replacement, effect, out var font, out var material), Is.False);
            Assert.That(font, Is.SameAs(replacement));
            Assert.That(material, Is.SameAs(effect));
            Assert.That(material.GetFloat("_FaceDilate"), Is.EqualTo(0.25f));
            LogAssert.NoUnexpectedReceived();

            LogAssert.Expect(LogType.Warning, $"Material 'RuntimeEffect' of font '{replacement.name}' has no replacement for en; the default material of 'Main' is used.");
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.en, replacement, effect, out font, out material), Is.True);
            Assert.That(font, Is.SameAs(_main));
            Assert.That(material, Is.Null);
        }

        [Test]
        public void AlreadyReplacedFontStillConvertsAnAssignedMainPreset()
        {
            var preset = Keep(new Material(_main.material));
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            _config.RegisterMaterialReplacement(_main, LanguageCode.ru, preset, MaterialPath);
            LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out var replacement, out _);

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, replacement, preset, out var font, out var material), Is.True);
            Assert.That(font, Is.SameAs(replacement));
            Assert.That(material, Is.SameAs(Resources.Load<Material>(MaterialPath)));
        }

        [TestCase("Missing/Font")]
        [TestCase(MaterialPath)]
        public void MissingOrWrongTypeFontKeepsMainAndWarnsOnce(string path)
        {
            _config.RegisterReplacement(_main, LanguageCode.ru, path);
            LogAssert.Expect(LogType.Warning, $"Localization resource was not found or has the wrong type: {path} (TMP_FontAsset).");
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out var font, out var material), Is.False);
            Assert.That(font, Is.SameAs(_main));
            Assert.That(material, Is.SameAs(_main.material));
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out _, out _), Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void MissingPresetKeepsMainFontAndPreset()
        {
            var preset = Keep(new Material(_main.material));
            _config.RegisterReplacement(_main, LanguageCode.ru, FontPath);
            _config.RegisterMaterialReplacement(_main, LanguageCode.ru, preset, "Missing/Preset");
            LogAssert.Expect(LogType.Warning, "Localization resource was not found or has the wrong type: Missing/Preset (Material).");

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, preset, out var font, out var material), Is.False);
            Assert.That(font, Is.SameAs(_main));
            Assert.That(material, Is.SameAs(preset));
        }

        [Test]
        public void EmptyOrUnrelatedConfigDoesNotChangeTheFontOrMaterial()
        {
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out var font, out var material), Is.False);
            Assert.That(font, Is.SameAs(_main));
            Assert.That(material, Is.SameAs(_main.material));
            _config.RegisterReplacement(_main, LanguageCode.ja, "Missing/UnselectedFont");
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, _main, _main.material, out _, out _), Is.False);
            Assert.That(LanguageFontReplacement.GetLanguageFallbacks(_config, LanguageCode.ru, _main), Is.Empty);
            Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.ru, null), Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ApplySkipsPersistentPrefabTexts()
        {
            var prefab = CreatePrefab();
            var text = prefab.GetComponentInChildren<TMP_Text>(true);
            Assert.That(text, Is.Not.Null);
            var originalFont = text.font;
            var originalMaterial = text.fontSharedMaterial;
            _config.RegisterReplacement(originalFont, LanguageCode.ru, FontPath);

            Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.ru, text), Is.False);
            Assert.That(text.font, Is.SameAs(originalFont));
            Assert.That(text.fontSharedMaterial, Is.SameAs(originalMaterial));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ApplySupportsInactivePreviewTextsAndRestoresThePreset(bool ui)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var main = Resources.Load<TMP_FontAsset>(FontPath);
                var preset = Keep(new Material(main.material));
                var replacement = Resources.Load<TMP_FontAsset>("MyLocalizationFontTests/TextMain");
                _config.RegisterReplacement(main, LanguageCode.ru, "MyLocalizationFontTests/TextMain");
                _config.RegisterMaterialReplacement(main, LanguageCode.ru, preset, MaterialPath);
                var go = Keep(new GameObject("PreviewText"));
                go.SetActive(false);
                SceneManager.MoveGameObjectToScene(go, scene);
                TMP_Text text = ui ? go.AddComponent<TextMeshProUGUI>() : go.AddComponent<TextMeshPro>();
                text.font = main;
                text.fontSharedMaterial = preset;

                Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.ru, text), Is.True);
                Assert.That(text.font, Is.SameAs(replacement));
                Assert.That(text.fontSharedMaterial, Is.SameAs(Resources.Load<Material>(MaterialPath)));
                Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.ru, text), Is.False);
                Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.en, text), Is.True);
                Assert.That(text.font, Is.SameAs(main));
                Assert.That(text.fontSharedMaterial, Is.SameAs(preset));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void FallbacksFollowEntryOrderAndIgnoreInvalidAndSelfReferences()
        {
            var fallback = Resources.Load<TMP_FontAsset>(FontPath);
            var entries = (List<LocalizationFontFallbackEntry>)_config.Entries;
            entries.Add(new LocalizationFontFallbackEntry { mainFont = _main, language = LanguageCode.ru, resourcePath = FontPath });
            entries.Add(null);
            entries.Add(new LocalizationFontFallbackEntry { mainFont = _main, language = LanguageCode.ru, resourcePath = " " });
            entries.Add(new LocalizationFontFallbackEntry { mainFont = _main, language = LanguageCode.ru, resourcePath = MaterialPath });
            const string secondPath = "MyLocalizationFontTests/SecondReplacement";
            entries.Add(new LocalizationFontFallbackEntry { mainFont = _main, language = LanguageCode.ru, resourcePath = secondPath });
            LogAssert.Expect(LogType.Warning, $"Localization resource was not found or has the wrong type: {MaterialPath} (TMP_FontAsset).");
            Assert.That(LanguageFontReplacement.GetLanguageFallbacks(_config, LanguageCode.ru, _main), Is.EqualTo(new[] { fallback, Resources.Load<TMP_FontAsset>(secondPath) }));

            var selfReferenceConfig = Keep(ScriptableObject.CreateInstance<LocalizationFontFallbackConfig>());
            selfReferenceConfig.Register(fallback, LanguageCode.en, FontPath);
            LogAssert.Expect(LogType.Warning, "A localization font cannot be its own fallback.");
            Assert.That(LanguageFontReplacement.GetLanguageFallbacks(selfReferenceConfig, LanguageCode.en, fallback), Is.Empty);
        }

        [Test]
        public void TextLanguageFallbackRegistrationIsIndependentAndReplacesInPlace()
        {
            JsonUtility.FromJsonOverwrite("{\"_entries\":[],\"_replacements\":[]}", _config);
            Assert.That(_config.TextLanguageFallbacks, Is.Empty);
            Assert.That(_config.RegisterTextLanguageFallback(_main, LanguageCode.ja, FontPath), Is.True);
            var entry = _config.TextLanguageFallbacks[0];
            Assert.That(_config.RegisterTextLanguageFallback(_main, LanguageCode.ja, FontPath), Is.False);
            Assert.That(_config.RegisterTextLanguageFallback(_main, LanguageCode.ko, FontPath), Is.True);
            Assert.That(_config.RegisterTextLanguageFallback(_main, LanguageCode.ja, MaterialPath), Is.True);
            Assert.That(_config.TextLanguageFallbacks.Count, Is.EqualTo(2));
            Assert.That(_config.TextLanguageFallbacks[0], Is.SameAs(entry));
            Assert.That(entry.resourcePath, Is.EqualTo(MaterialPath));
            Assert.That(_config.TextLanguageFallbacks[1].language, Is.EqualTo(LanguageCode.ko));
            Assert.That(_config.Entries, Is.Empty);
            Assert.That(_config.Replacements, Is.Empty);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        public void TextLanguageFallbackRegistrationRejectsInvalidArguments(string path)
        {
            Assert.Throws<ArgumentException>(() => _config.RegisterTextLanguageFallback(null, LanguageCode.ja, FontPath));
            Assert.Throws<ArgumentException>(() => _config.RegisterTextLanguageFallback(_main, LanguageCode.xx, FontPath));
            Assert.Throws<ArgumentException>(() => _config.RegisterTextLanguageFallback(_main, LanguageCode.ja, path));
            Assert.That(_config.TextLanguageFallbacks, Is.Empty);
        }

        [TestCase(LanguageCode.en, "\u65e5\u672c\u8a9e", LanguageCode.ja)]
        [TestCase(LanguageCode.ja, "\u65e5\u672c\u8a9e", LanguageCode.xx)]
        [TestCase(LanguageCode.en, "English", LanguageCode.xx)]
        [TestCase(LanguageCode.ja, "English", LanguageCode.en)]
        [TestCase(LanguageCode.ja, "english", LanguageCode.xx)]
        [TestCase(LanguageCode.en, null, LanguageCode.xx)]
        [TestCase(LanguageCode.en, "", LanguageCode.xx)]
        [TestCase(LanguageCode.en, "Unknown", LanguageCode.xx)]
        [TestCase(LanguageCode.en, "\u65e5\u672c", LanguageCode.xx)]
        [TestCase(LanguageCode.en, " \u65e5\u672c\u8a9e", LanguageCode.xx)]
        [TestCase(LanguageCode.en, "<b>\u65e5\u672c\u8a9e</b>", LanguageCode.xx)]
        public void TextLanguageMatchesOnlyTheWholeNativeNameOfAnotherLanguage(LanguageCode active, string content, LanguageCode expected)
        {
            var languages = new[] { new SupportedLanguage(LanguageCode.en, "English"), new SupportedLanguage(LanguageCode.ja, "\u65e5\u672c\u8a9e") };
            Assert.That(LanguageFontReplacement.GetTextLanguage(languages, active, content), Is.EqualTo(expected));
            Assert.That(LanguageFontReplacement.GetTextLanguage(null, active, content), Is.EqualTo(LanguageCode.xx));
            Assert.That(LanguageFontReplacement.GetTextLanguage(Array.Empty<SupportedLanguage>(), active, content), Is.EqualTo(LanguageCode.xx));
        }

        [TestCase(LanguageCode.en)]
        [TestCase(LanguageCode.ru)]
        public void TextLanguageFontCopiesTheEffectiveFontAndSharesItsAtlasAndMaterial(LanguageCode language)
        {
            var main = Resources.Load<TMP_FontAsset>(TextMainPath);
            var source = Resources.Load<TMP_FontAsset>(language == LanguageCode.ru ? TextReplacementPath : TextMainPath);
            var fallback = Resources.Load<TMP_FontAsset>(TextFallbackPath);
            Assert.That(main, Is.Not.Null);
            Assert.That(source, Is.Not.Null);
            Assert.That(fallback, Is.Not.Null);
            _ = source.characterLookupTable;
            var originalFallbacks = source.fallbackFontAssetTable;
            _config.RegisterReplacement(main, LanguageCode.ru, TextReplacementPath);
            _config.RegisterTextLanguageFallback(main, LanguageCode.ja, TextFallbackPath);

            Assert.That(LanguageFontReplacement.TryResolve(_config, language, LanguageCode.ja, main, main.material, out var font, out var material), Is.True);
            Assert.That(font, Is.Not.SameAs(source));
            Assert.That(font.name, Is.EqualTo($"{source.name} [ja]"));
            Assert.That(font.hideFlags, Is.EqualTo(HideFlags.HideAndDontSave));
            // Unity can wrap one native resource more than once; compare native identity.
            Assert.That(font.atlasTexture, Is.EqualTo(source.atlasTexture));
            Assert.That(font.atlasTextures[0], Is.EqualTo(source.atlasTextures[0]));
            Assert.That(font.material, Is.EqualTo(source.material));
            Assert.That(material != null ? material : font.material, Is.EqualTo(source.material));
            Assert.That(font.faceInfo, Is.EqualTo(source.faceInfo));
            Assert.That(font.characterTable.Select(character => character.unicode), Is.EqualTo(source.characterTable.Select(character => character.unicode)));
            Assert.That(font.characterTable.All(character => character.textAsset == font), Is.True);
            Assert.That(source.characterTable.All(character => character.textAsset == source), Is.True);
            Assert.That(font.fontWeightTable.Length, Is.EqualTo(source.fontWeightTable.Length));
            for (var index = 0; index < source.fontWeightTable.Length; index++)
            {
                Assert.That(font.fontWeightTable[index].regularTypeface, Is.SameAs(source.fontWeightTable[index].regularTypeface));
                Assert.That(font.fontWeightTable[index].italicTypeface, Is.SameAs(source.fontWeightTable[index].italicTypeface));
            }
            Assert.That(font.fallbackFontAssetTable, Is.EqualTo(new[] { fallback }));
            Assert.That(source.fallbackFontAssetTable, Is.SameAs(originalFallbacks));
            Assert.That(LanguageFontReplacement.GetSourceFont(font), Is.SameAs(source));
            Assert.That(LanguageFontReplacement.GetSourceFont(source), Is.SameAs(source));
            Assert.That(LanguageFontReplacement.GetSourceFont(null), Is.Null);
            Assert.That(LanguageFontReplacement.TryResolve(_config, language, LanguageCode.ja, main, main.material, out var cached, out _), Is.True);
            Assert.That(cached, Is.SameAs(font));
            Assert.That(LanguageFontReplacement.TryResolve(_config, language, LanguageCode.ja, font, font.material, out cached, out material), Is.False);
            Assert.That(cached, Is.SameAs(font));
            Assert.That(material, Is.SameAs(font.material));
        }

        [TestCase(LanguageCode.ja)]
        [TestCase(LanguageCode.ko)]
        [TestCase(LanguageCode.xx)]
        public void ActiveOrUnconfiguredTextLanguageUsesTheExistingReplacement(LanguageCode textLanguage)
        {
            var main = Resources.Load<TMP_FontAsset>(TextMainPath);
            _config.RegisterReplacement(main, LanguageCode.ja, TextReplacementPath);
            _config.RegisterTextLanguageFallback(main, LanguageCode.ja, TextFallbackPath);
            LanguageFontReplacement.TryResolve(_config, LanguageCode.ja, main, main.material, out var expectedFont, out var expectedMaterial);

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ja, textLanguage, main, main.material, out var font, out var material), Is.True);
            Assert.That(font, Is.SameAs(expectedFont));
            Assert.That(material, Is.SameAs(expectedMaterial));
            Assert.That(LanguageFontReplacement.GetSourceFont(font), Is.SameAs(font));
        }

        [Test]
        public void TextLanguageFallbacksKeepOrderAndSkipInvalidDuplicateAndSelfReferences()
        {
            var main = Resources.Load<TMP_FontAsset>(TextMainPath);
            const string secondPath = "MyLocalizationFontTests/SecondTextFallback";
            var entries = (List<LocalizationFontFallbackEntry>)_config.TextLanguageFallbacks;
            entries.Add(null);
            foreach (var path in new[] { " ", TextMainPath, TextFallbackPath, TextFallbackPath, secondPath, "Missing/TextFont", MaterialPath })
                entries.Add(new LocalizationFontFallbackEntry { mainFont = main, language = LanguageCode.ja, resourcePath = path });
            entries.Add(new LocalizationFontFallbackEntry { mainFont = _main, language = LanguageCode.ja, resourcePath = FontPath });
            entries.Add(new LocalizationFontFallbackEntry { mainFont = main, language = LanguageCode.ko, resourcePath = FontPath });
            LogAssert.Expect(LogType.Warning, "Localization resource was not found or has the wrong type: Missing/TextFont (TMP_FontAsset).");
            LogAssert.Expect(LogType.Warning, $"Localization resource was not found or has the wrong type: {MaterialPath} (TMP_FontAsset).");

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.en, LanguageCode.ja, main, null, out var font, out _), Is.True);
            Assert.That(font.fallbackFontAssetTable, Is.EqualTo(new[] { Resources.Load<TMP_FontAsset>(TextFallbackPath), Resources.Load<TMP_FontAsset>(secondPath) }));
            LanguageFontReplacement.TryResolve(_config, LanguageCode.en, LanguageCode.ja, main, null, out _, out _);
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase("Missing/TextFont")]
        [TestCase(MaterialPath)]
        public void UnavailableTextLanguageFallbackKeepsTheEffectiveFontAndWarnsOnce(string path)
        {
            var main = Resources.Load<TMP_FontAsset>(TextMainPath);
            _config.RegisterReplacement(main, LanguageCode.ru, TextReplacementPath);
            _config.RegisterTextLanguageFallback(main, LanguageCode.ja, path);
            LogAssert.Expect(LogType.Warning, $"Localization resource was not found or has the wrong type: {path} (TMP_FontAsset).");

            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, LanguageCode.ja, main, null, out var font, out _), Is.True);
            Assert.That(font, Is.SameAs(Resources.Load<TMP_FontAsset>(TextReplacementPath)));
            Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, LanguageCode.ja, font, font.material, out var unchanged, out var material), Is.False);
            Assert.That(unchanged, Is.SameAs(font));
            Assert.That(material, Is.SameAs(font.material));
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase(LanguageCode.en)]
        [TestCase(LanguageCode.ru)]
        public void ResetDestroysTextLanguageFontsWithoutDestroyingSharedSourceResources(LanguageCode language)
        {
            var main = Resources.Load<TMP_FontAsset>(TextMainPath);
            _config.RegisterReplacement(main, LanguageCode.ru, TextReplacementPath);
            _config.RegisterTextLanguageFallback(main, LanguageCode.ja, TextFallbackPath);
            LanguageFontReplacement.TryResolve(_config, language, LanguageCode.ja, main, null, out var font, out _);
            var source = LanguageFontReplacement.GetSourceFont(font);
            var atlas = source.atlasTexture;
            var material = source.material;
            Assert.That(atlas, Is.Not.Null);
            Assert.That(material, Is.Not.Null);

            ResetCache();

            Assert.That(font == null, Is.True);
            Assert.That(atlas == null, Is.False);
            Assert.That(material == null, Is.False);
            Assert.That(source.atlasTexture, Is.EqualTo(atlas));
            Assert.That(source.atlasTextures[0], Is.EqualTo(atlas));
            Assert.That(source.material, Is.EqualTo(material));
            Assert.That(LanguageFontReplacement.GetSourceFont(source), Is.SameAs(source));
            Assert.That(LanguageFontReplacement.TryResolve(_config, language, LanguageCode.ja, main, null, out var recreated, out _), Is.True);
            Assert.That(recreated, Is.Not.SameAs(font));
            Assert.That(LanguageFontReplacement.GetSourceFont(recreated), Is.SameAs(source));
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase(LanguageCode.en, false)]
        [TestCase(LanguageCode.en, true)]
        [TestCase(LanguageCode.ru, false)]
        [TestCase(LanguageCode.ru, true)]
        public void ShutdownRestoresTextLanguageFontsBeforeDestroyingThem(LanguageCode language, bool active)
        {
            var originalScene = SceneManager.GetActiveScene();
            var originalScenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            var originalDirtyStates = originalScenes.Select(loaded => loaded.isDirty).ToArray();
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var main = Resources.Load<TMP_FontAsset>(TextMainPath);
                var source = Resources.Load<TMP_FontAsset>(language == LanguageCode.ru ? TextReplacementPath : TextMainPath);
                _config.RegisterReplacement(main, LanguageCode.ru, TextReplacementPath);
                _config.RegisterTextLanguageFallback(main, LanguageCode.ja, TextFallbackPath);
                const string japanese = "\u65e5\u672c\u8a9e";
                var languages = new[] { new SupportedLanguage(LanguageCode.ja, japanese) };
                var go = Keep(EditorUtility.CreateGameObjectWithHideFlags("ShutdownText", HideFlags.HideAndDontSave, Array.Empty<Type>()));
                go.SetActive(false);
                SceneManager.MoveGameObjectToScene(go, scene);
                var text = go.AddComponent<TextMeshPro>();
                text.font = main;
                text.fontSharedMaterial = main.material;
                text.text = japanese;
                LanguageFontReplacement.ApplyTextLanguages(_config, languages, language, new[] { text });
                go.SetActive(active);
                var derived = text.font;
                Assert.That(derived, Is.Not.SameAs(source));
                Assert.That(LanguageFontReplacement.GetSourceFont(derived), Is.SameAs(source));
                var atlas = source.atlasTexture;
                var material = source.material;
                Assert.That(atlas, Is.Not.Null);
                Assert.That(material, Is.Not.Null);
                var runtime = typeof(LanguageFontReplacement).Assembly.GetType("MLoc.LocalizationLanguageFonts");
                Assert.That(runtime, Is.Not.Null);
                var shutdown = runtime.GetMethod("Shutdown", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(shutdown, Is.Not.Null);

                shutdown.Invoke(null, null);

                Assert.That(text.font, Is.SameAs(source));
                Assert.That(text.fontSharedMaterial, Is.EqualTo(material));
                Assert.That(derived == null, Is.True);
                Assert.That(atlas == null, Is.False);
                Assert.That(material == null, Is.False);
                Assert.That(source.atlasTexture, Is.EqualTo(atlas));
                Assert.That(source.atlasTextures[0], Is.EqualTo(atlas));
                Assert.That(source.material, Is.EqualTo(material));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(originalScene));
            Assert.That(Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt), Is.EqualTo(originalScenes));
            Assert.That(originalScenes.Select(loaded => loaded.isDirty), Is.EqualTo(originalDirtyStates));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void TextLanguageApplicationHandlesContentAndLanguageChangesAndPreservesPresets()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var main = Resources.Load<TMP_FontAsset>(TextMainPath);
                var preset = Resources.Load<Material>(MaterialPath);
                const string replacementPresetPath = "MyLocalizationFontTests/ReplacementPreset";
                var replacementPreset = Resources.Load<Material>(replacementPresetPath);
                Assert.That(preset, Is.Not.Null);
                Assert.That(replacementPreset, Is.Not.Null);
                _config.RegisterReplacement(main, LanguageCode.ru, TextReplacementPath);
                _config.RegisterMaterialReplacement(main, LanguageCode.ru, preset, replacementPresetPath);
                _config.RegisterTextLanguageFallback(main, LanguageCode.ja, TextFallbackPath);
                const string japanese = "\u65e5\u672c\u8a9e";
                const string russian = "\u0420\u0443\u0441\u0441\u043a\u0438\u0439";
                var languages = new[] { new SupportedLanguage(LanguageCode.en, "English"), new SupportedLanguage(LanguageCode.ru, russian), new SupportedLanguage(LanguageCode.ja, japanese) };
                var texts = new TMP_Text[4];
                for (var index = 0; index < 3; index++)
                {
                    var go = Keep(new GameObject("PreviewText"));
                    go.SetActive(false);
                    SceneManager.MoveGameObjectToScene(go, scene);
                    texts[index] = go.AddComponent<TextMeshProUGUI>();
                    texts[index].font = main;
                    texts[index].fontSharedMaterial = index == 0 ? preset : main.material;
                    texts[index].text = index == 0 ? japanese : "English";
                }

                LanguageFontReplacement.ApplyTextLanguages(_config, languages, LanguageCode.en, texts);
                var englishDerived = texts[0].font;
                Assert.That(englishDerived, Is.Not.SameAs(main));
                Assert.That(LanguageFontReplacement.GetSourceFont(englishDerived), Is.SameAs(main));
                Assert.That(texts[0].fontSharedMaterial, Is.SameAs(preset));
                Assert.That(texts[1].font, Is.SameAs(main));
                Assert.That(texts[2].font, Is.SameAs(main));
                Assert.That(LanguageFontReplacement.TryResolve(_config, LanguageCode.ru, englishDerived, preset, out var untouchedFont, out var untouchedMaterial), Is.False);
                Assert.That(untouchedFont, Is.SameAs(englishDerived));
                Assert.That(untouchedMaterial, Is.SameAs(preset));
                Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.ru, texts[0]), Is.False);
                Assert.That(texts[0].font, Is.SameAs(englishDerived));
                Assert.That(texts[0].fontSharedMaterial, Is.SameAs(preset));

                texts[1].text = russian;
                LanguageFontReplacement.ApplyTextLanguages(_config, languages, LanguageCode.ru, texts);
                var russianDerived = texts[0].font;
                var replacement = Resources.Load<TMP_FontAsset>(TextReplacementPath);
                Assert.That(russianDerived, Is.Not.SameAs(englishDerived));
                Assert.That(russianDerived, Is.Not.SameAs(replacement));
                Assert.That(LanguageFontReplacement.GetSourceFont(russianDerived), Is.SameAs(replacement));
                Assert.That(texts[0].fontSharedMaterial, Is.SameAs(replacementPreset));
                Assert.That(texts[1].font, Is.SameAs(replacement));
                Assert.That(texts[2].font, Is.SameAs(replacement));

                texts[1].text = "English";
                LanguageFontReplacement.ApplyTextLanguages(_config, languages, LanguageCode.en, texts);
                Assert.That(texts[0].font, Is.SameAs(englishDerived));
                Assert.That(texts[0].fontSharedMaterial, Is.SameAs(preset));
                Assert.That(texts[1].font, Is.SameAs(main));
                Assert.That(texts[2].font, Is.SameAs(main));
                texts[0].text = "English";
                LanguageFontReplacement.ApplyTextLanguages(_config, languages, LanguageCode.en, texts);
                Assert.That(texts[0].font, Is.SameAs(main));
                Assert.That(texts[0].fontSharedMaterial, Is.SameAs(preset));
                texts[0].text = japanese;
                LanguageFontReplacement.ApplyTextLanguages(_config, languages, LanguageCode.ja, texts);
                Assert.That(texts[0].font, Is.SameAs(main));
                Assert.That(texts[0].fontSharedMaterial, Is.SameAs(preset));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void TextLanguageApplicationSkipsPersistentPrefabTexts()
        {
            var prefab = CreatePrefab();
            var text = prefab.GetComponentInChildren<TMP_Text>(true);
            var font = text.font;
            var material = text.fontSharedMaterial;
            _config.RegisterTextLanguageFallback(font, LanguageCode.ja, TextFallbackPath);

            Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.en, LanguageCode.ja, text), Is.False);
            Assert.That(text.font, Is.SameAs(font));
            Assert.That(text.fontSharedMaterial, Is.SameAs(material));
            Assert.That(LanguageFontReplacement.Apply(_config, LanguageCode.en, LanguageCode.ja, null), Is.False);
        }


        // Build minimal static TMP assets in an isolated folder; no project font or prefab is required.
        private TMP_FontAsset CreateFont(string resourcePath)
        {
            var path = _assetFolder + "/Resources/" + resourcePath + ".asset";
            var font = ScriptableObject.CreateInstance<TMP_FontAsset>();
            font.name = resourcePath.Substring(resourcePath.LastIndexOf('/') + 1);
            AssetDatabase.CreateAsset(font, path);
            _resourceFonts.Add(font);
            var texture = new Texture2D(4, 4, TextureFormat.Alpha8, false) { name = font.name + " Atlas" };
            texture.Apply();
            AssetDatabase.AddObjectToAsset(texture, font);
            var material = new Material(_shader) { name = font.name + " Material", mainTexture = texture };
            material.SetFloat("_GradientScale", 2);
            material.SetFloat("_TextureWidth", 4);
            material.SetFloat("_TextureHeight", 4);
            AssetDatabase.AddObjectToAsset(material, font);
            font.material = material;
            font.atlasTextures = new[] { texture };
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            font.faceInfo = new FaceInfo { familyName = font.name, styleName = "Regular", pointSize = 16, scale = 1, lineHeight = 16, ascentLine = 12, capLine = 10, meanLine = 8, descentLine = -4 };
            font.fallbackFontAssetTable = new List<TMP_FontAsset>();
            foreach (var character in " English\u65e5\u672c\u8a9e\u0420\u0443\u0441\u043a\u0438\u0439_".Distinct())
            {
                var glyph = new Glyph(character, new GlyphMetrics(2, 2, 0, 2, 2), new GlyphRect(0, 0, 2, 2), 1, 0);
                font.glyphTable.Add(glyph);
                font.characterTable.Add(new TMP_Character(character, font, glyph));
            }
            var serialized = new SerializedObject(font);
            serialized.FindProperty("m_Version").stringValue = "1.1.0";
            serialized.FindProperty("m_AtlasWidth").intValue = 4;
            serialized.FindProperty("m_AtlasHeight").intValue = 4;
            serialized.FindProperty("m_AtlasPadding").intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(font);
            // Match Font Asset Creator's save/import cycle before cloning Resources assets.
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            _resourceFonts[_resourceFonts.Count - 1] = font;
            Assert.That(font, Is.Not.Null);
            font.ReadFontAssetDefinition();
            Assert.That(font.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Static));
            Assert.That(EditorUtility.IsPersistent(font), Is.True);
            Assert.That(EditorUtility.IsPersistent(font.atlasTextures[0]), Is.True);
            Assert.That(EditorUtility.IsPersistent(font.material), Is.True);
            Assert.That(AssetDatabase.IsSubAsset(font.atlasTextures[0]), Is.True);
            Assert.That(AssetDatabase.IsSubAsset(font.material), Is.True);
            Assert.That(AssetDatabase.GetAssetPath(font.atlasTextures[0]), Is.EqualTo(path));
            Assert.That(AssetDatabase.GetAssetPath(font.material), Is.EqualTo(path));
            Assert.That(font.atlasTextures[0] == font.material.mainTexture, Is.True);
            return font;
        }

        private void CreatePreset(string resourcePath, TMP_FontAsset font)
        {
            var material = new Material(font.material) { name = resourcePath.Substring(resourcePath.LastIndexOf('/') + 1) };
            AssetDatabase.CreateAsset(material, _assetFolder + "/Resources/" + resourcePath + ".mat");
        }

        private GameObject CreatePrefab()
        {
            var go = Keep(new GameObject("FontTestPrefab"));
            go.SetActive(false);
            var text = go.AddComponent<TextMeshPro>();
            text.font = Resources.Load<TMP_FontAsset>(TextMainPath);
            text.fontSharedMaterial = text.font.material;
            return PrefabUtility.SaveAsPrefabAsset(go, _assetFolder + "/FontTestPrefab.prefab");
        }

        private T Keep<T>(T value) where T : Object
        {
            _temporary.Add(value);
            return value;
        }

        private static void ResetCache() => typeof(LanguageFontReplacement).GetMethod("ResetState", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
    }
}
