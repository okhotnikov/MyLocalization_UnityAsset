namespace MLoc.Editor
{
    using System;
#if UNITY_6000_0_OR_NEWER
    using System.Linq;
    using System.Reflection;
    using System.Text.RegularExpressions;
    using TMPro;
    using TMPro.EditorUtilities;
#endif
    using UnityEditor;
    using UnityEngine;
#if UNITY_6000_0_OR_NEWER
    using UnityEngine.TextCore.LowLevel;
    using Object = UnityEngine.Object;
#endif

    public static class LocalizationTmpFontAtlasUpdater
    {
        public static void RunBatch()
        {
#if UNITY_6000_0_OR_NEWER
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Run this method with Unity -batchmode.");
            var exitCode = 0;
            try
            {
                var arguments = Environment.GetCommandLineArgs();
                var index = Array.IndexOf(arguments, "-tmpFontAssetFolder");
                if (index < 0 || index + 1 >= arguments.Length)
                    throw new ArgumentException("Expected -tmpFontAssetFolder <Assets/...>.");
                var folder = arguments[index + 1].Replace('\\', '/').TrimEnd('/');
                if ((folder != "Assets" && !folder.StartsWith("Assets/", StringComparison.Ordinal)) || !AssetDatabase.IsValidFolder(folder))
                    throw new ArgumentException($"Font asset folder not found inside Assets: {folder}.");

                var updated = 0;
                var skipped = 0;
                foreach (var path in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(path => path, StringComparer.Ordinal))
                {
                    foreach (var font in AssetDatabase.LoadAllAssetsAtPath(path).OfType<TMP_FontAsset>())
                    {
                        var settings = font.creationSettings;
                        if (settings.characterSetSelectionMode != 8 || string.IsNullOrWhiteSpace(settings.referencedTextAssetGUID))
                        {
                            Debug.Log($"TMP atlas skip: {path}; mode={settings.characterSetSelectionMode}, character file GUID='{settings.referencedTextAssetGUID}'.");
                            skipped++;
                            continue;
                        }
                        UpdateAtlas(font, path);
                        updated++;
                    }
                }
                Debug.Log($"TMP atlas batch complete: updated={updated}, skipped={skipped}, folder={folder}.");
            }
            catch (Exception exception)
            {
                Debug.LogError($"TMP atlas batch failed: {exception}");
                exitCode = 1;
            }
            EditorApplication.Exit(exitCode);
#else
            if (!Application.isBatchMode)
                throw new NotSupportedException("TMP atlas update requires Unity 6000.0 or newer.");
            Debug.LogError("TMP atlas update requires Unity 6000.0 or newer.");
            EditorApplication.Exit(1);
#endif
        }

#if UNITY_6000_0_OR_NEWER
        public static void ValidateCreationSettings(FontAssetCreationSettings settings)
        {
            if (settings.pointSizeSamplingMode != 1)
                throw new ArgumentException("Creation Settings must use Custom Size; Auto Sizing requires Font Asset Creator.");
            // Creator treats the legacy Undefined value as Pixel when loading settings.
            if (settings.paddingMode != 0 && settings.paddingMode != 2)
                throw new ArgumentException("Creation Settings must use padding in px.");
            if (settings.characterSetSelectionMode != 8 || string.IsNullOrWhiteSpace(settings.referencedTextAssetGUID))
                throw new ArgumentException("Creation Settings must reference a Characters from File TextAsset.");
            if (string.IsNullOrWhiteSpace(settings.sourceFontFileGUID))
                throw new ArgumentException("Creation Settings must reference a source font GUID.");
            if (settings.pointSize <= 0 || settings.padding < 0 || settings.atlasWidth <= 0 || settings.atlasHeight <= 0)
                throw new ArgumentException("Creation Settings require a positive point size and atlas dimensions, and non-negative padding.");
            if (settings.faceIndex < 0 || !Enum.IsDefined(typeof(GlyphRenderMode), settings.renderMode))
                throw new ArgumentException("Creation Settings contain an invalid face index or render mode.");
        }

        private static void UpdateAtlas(TMP_FontAsset font, string path)
        {
            Debug.Log($"TMP atlas start: {path}.");
            var settings = font.creationSettings;
            ValidateCreationSettings(settings);
            var source = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(settings.sourceFontFileGUID));
            var characters = AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(settings.referencedTextAssetGUID));
            if (source == null || !source.dynamic || characters == null || string.IsNullOrEmpty(characters.text))
                throw new InvalidOperationException($"{path}: a dynamic source Font with Include Font Data and a non-empty character TextAsset are required.");
            if (Regex.IsMatch(characters.text, @"\\(?:u[0-9a-fA-F]{4}|U[0-9a-fA-F]{8})"))
                throw new ArgumentException($"{path}: use literal characters instead of Unicode escape sequences interpreted by Creator.");
            if (font.material == null || font.atlasTextures == null || font.atlasTextures.Length != 1 || font.atlasTextures[0] == null)
                throw new InvalidOperationException($"{path}: updating in place requires a material and exactly one atlas texture.");

            var requested = LocalizationCharsetBuilder.GetCodePoints(characters.text).Distinct().ToArray();
            var atlas = font.atlasTextures[0];
            if (font.material.GetTexture(ShaderUtilities.ID_MainTex) != atlas)
                throw new InvalidOperationException($"{path}: the font material does not reference its atlas texture.");

            // These internal TMP services have no public equivalent. The readability callback is
            // the one TMP binds to FontEngineEditorUtilities; it preserves serializable pixel data.
            var setReadable = typeof(TMP_FontAsset).GetField("SetAtlasTextureIsReadable", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as Action<Texture2D, bool>
                ?? throw new NotSupportedException("TMP's atlas readability callback is unavailable.");
            var findMaterials = typeof(TMP_FontAssetEditor).Assembly.GetType("TMPro.EditorUtilities.TMP_EditorUtility", true)
                .GetMethod("FindMaterialReferences", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(TMP_FontAsset) }, null)
                ?? throw new NotSupportedException("TMP's material reference lookup is unavailable.");
            var materials = (Material[])findMaterials.Invoke(null, new object[] { font });

            TMP_FontAsset generated = null;
            Texture2D generatedAtlas = null;
            Material generatedMaterial = null;
            try
            {
                if (settings.faceIndex == 0)
                    generated = TMP_FontAsset.CreateFontAsset(source, settings.pointSize, settings.padding, (GlyphRenderMode)settings.renderMode, settings.atlasWidth, settings.atlasHeight, AtlasPopulationMode.Dynamic, false);
                else
                {
                    // TMP's public factory always selects face zero; only its internal overload accepts a TTC face index.
                    var createFace = typeof(TMP_FontAsset).GetMethod("CreateFontAsset", BindingFlags.Static | BindingFlags.NonPublic, null,
                        new[] { typeof(Font), typeof(int), typeof(int), typeof(int), typeof(GlyphRenderMode), typeof(int), typeof(int), typeof(AtlasPopulationMode), typeof(bool) }, null)
                        ?? throw new NotSupportedException("TMP's indexed font asset factory is unavailable.");
                    generated = (TMP_FontAsset)createFace.Invoke(null, new object[] { source, settings.faceIndex, settings.pointSize, settings.padding, (GlyphRenderMode)settings.renderMode, settings.atlasWidth, settings.atlasHeight, AtlasPopulationMode.Dynamic, false });
                }
                if (generated == null)
                    throw new InvalidOperationException($"{path}: TMP could not create a temporary font asset from the selected source face.");
                generated.hideFlags = HideFlags.HideAndDontSave;
                generatedAtlas = generated.atlasTextures[0];
                generatedAtlas.hideFlags = HideFlags.HideAndDontSave;
                generatedMaterial = generated.material;
                generatedMaterial.hideFlags = HideFlags.HideAndDontSave;
                generated.isMultiAtlasTexturesEnabled = false;
                generated.atlasPopulationMode = AtlasPopulationMode.Dynamic;

                using (var serialized = new SerializedObject(generated))
                {
                    RequireProperty(serialized, "m_SourceFontFileGUID").stringValue = settings.sourceFontFileGUID;
                    RequireProperty(serialized, "m_SourceFontFile").objectReferenceValue = source;
                    RequireProperty(serialized, "m_SourceFontFilePath").stringValue = "";
                    RequireProperty(serialized, "m_AtlasWidth").intValue = settings.atlasWidth;
                    RequireProperty(serialized, "m_AtlasHeight").intValue = settings.atlasHeight;
                    RequireProperty(serialized, "m_AtlasPadding").intValue = settings.padding;
                    RequireProperty(serialized, "m_AtlasRenderMode").intValue = settings.renderMode;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }

                generated.ClearFontAssetData(true);
                string missing;
                bool complete;
                if (requested.Any(codePoint => codePoint > 0xFFFF))
                {
                    // TMP's string overload iterates UTF-16 code units in this package version.
                    complete = generated.TryAddCharacters(requested, out var missingCodePoints, settings.includeFontFeatures);
                    missing = LocalizationCharsetBuilder.ToText(missingCodePoints ?? Array.Empty<uint>());
                }
                else
                    complete = generated.TryAddCharacters(characters.text, out missing, settings.includeFontFeatures);
                generated.atlasPopulationMode = AtlasPopulationMode.Static;

                var uncovered = requested.Where(codePoint => !generated.characterLookupTable.ContainsKey(codePoint)).ToArray();
                using (var serialized = new SerializedObject(generated))
                {
                    var rectangles = RequireProperty(serialized, "m_UsedGlyphRects");
                    long usedArea = 0;
                    for (var i = 0; i < rectangles.arraySize; i++)
                    {
                        var rectangle = rectangles.GetArrayElementAtIndex(i);
                        usedArea += (long)rectangle.FindPropertyRelative("m_Width").intValue * rectangle.FindPropertyRelative("m_Height").intValue;
                    }
                    var fill = usedArea * 100.0 / ((long)settings.atlasWidth * settings.atlasHeight);
                    Debug.Log($"TMP atlas result: {path}; requested={requested.Length}, characters={generated.characterTable.Count}, glyphs={generated.glyphTable.Count}, missing={LocalizationCharsetBuilder.GetCodePoints(missing).Distinct().Count()} [{LocalizationCharsetExporter.Describe(LocalizationCharsetBuilder.GetCodePoints(missing))}], uncovered={uncovered.Length} [{LocalizationCharsetExporter.Describe(uncovered)}], packing fill={fill:F2}%, complete={complete}.");
                }
                if (!complete || !string.IsNullOrEmpty(missing) || uncovered.Length != 0 || generated.atlasTextureCount != 1)
                    throw new InvalidOperationException($"{path}: characters are missing or do not fit in one atlas; the original asset was not changed or saved.");

                generatedAtlas.Apply(false);
                setReadable(atlas, true);
                if (!atlas.Reinitialize(settings.atlasWidth, settings.atlasHeight, generatedAtlas.format, false))
                    throw new InvalidOperationException($"{path}: unable to resize the existing atlas texture.");
                atlas.Apply(false);
                Graphics.CopyTexture(generatedAtlas, atlas);
                atlas.Apply(false);
                setReadable(atlas, false);

                using (var from = new SerializedObject(generated))
                using (var to = new SerializedObject(font))
                {
                    foreach (var property in new[] { "m_FaceInfo", "m_GlyphTable", "m_CharacterTable", "m_UsedGlyphRects", "m_FreeGlyphRects", "m_AtlasTextureIndex", "m_AtlasWidth", "m_AtlasHeight", "m_AtlasPadding", "m_AtlasRenderMode", "m_SourceFontFileGUID", "m_SourceFontFilePath" })
                    {
                        RequireProperty(to, property);
                        to.CopyFromSerializedProperty(RequireProperty(from, property));
                    }
                    if (settings.includeFontFeatures)
                        to.CopyFromSerializedProperty(RequireProperty(from, "m_FontFeatureTable"));
                    to.ApplyModifiedPropertiesWithoutUndo();
                }
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                settings.characterSequence = characters.text;
                font.creationSettings = settings;
                foreach (var material in materials)
                {
                    material.SetFloat(ShaderUtilities.ID_TextureWidth, settings.atlasWidth);
                    material.SetFloat(ShaderUtilities.ID_TextureHeight, settings.atlasHeight);
                    material.SetFloat(ShaderUtilities.ID_GradientScale, settings.padding + 1);
                    material.SetFloat(ShaderUtilities.ID_WeightNormal, font.normalStyle);
                    material.SetFloat(ShaderUtilities.ID_WeightBold, font.boldStyle);
                    EditorUtility.SetDirty(material);
                }
                font.ReadFontAssetDefinition();
                EditorUtility.SetDirty(atlas);
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssetIfDirty(font);
                foreach (var material in materials)
                    AssetDatabase.SaveAssetIfDirty(material);
                AssetDatabase.ImportAsset(path);
                Debug.Log($"TMP atlas saved: {path}; materials={materials.Length}, readable={atlas.isReadable}.");
            }
            finally
            {
                if (generated != null)
                    Object.DestroyImmediate(generated);
                if (generatedMaterial != null)
                    Object.DestroyImmediate(generatedMaterial);
                if (generatedAtlas != null)
                    Object.DestroyImmediate(generatedAtlas);
            }
        }

        private static SerializedProperty RequireProperty(SerializedObject serialized, string path) =>
            serialized.FindProperty(path) ?? throw new NotSupportedException($"TMP serialized property is unavailable: {path}.");
#endif
    }
}
