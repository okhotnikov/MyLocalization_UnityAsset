namespace MLoc.Editor
{
    using System;
    using TMPro;
    using UnityEditor;
#if UNITY_6000_3_OR_NEWER
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using UnityEngine;
    using UnityEngine.TextCore;
    using UnityEngine.TextCore.LowLevel;
#endif

    [Serializable]
    public sealed class LocalizationFontGenerationJob
    {
        public string sourceFontPath;
        public string charsetPath;
        public string referenceFontPath;
        public string outputPath;
        public int pointSize;
        public int atlasWidth;
        public int atlasHeight;
        public int padding;
        public string language;
        public string[] fallbackFontPaths = Array.Empty<string>();
    }

    [Serializable]
    public sealed class LocalizationCharsetGroupJob
    {
        public string name;
        public string languageCodes;
        public string keys;
        public string requiredCharacters;
        public string outputPath;
        public bool includeUnassignedLanguages;
        public string coverageFont;
        public string subtractFont;
    }

    [Serializable]
    public sealed class LocalizationFontGenerationBatch
    {
        public bool exportCharsets;
        public LocalizationCharsetGroupJob[] groups;
        public LocalizationFontGenerationJob[] jobs;
    }

    public sealed class LocalizationFontGenerationResult
    {
        internal LocalizationFontWeightSource WeightSource { get; set; }
        public TMP_FontAsset FontAsset { get; internal set; }
        public int PointSize { get; internal set; }
        public int GlyphCount { get; internal set; }
        public int Padding { get; internal set; }
        public int AtlasWidth { get; internal set; }
        public int AtlasHeight { get; internal set; }
        public uint[] MissingFromSource { get; internal set; }
        public uint[] ExcludedFromAtlas { get; internal set; }

        public override string ToString() => $"{AssetDatabase.GetAssetPath(FontAsset)}: point size {PointSize}, padding {Padding}, atlas {AtlasWidth}x{AtlasHeight}, {GlyphCount} glyphs.\nMissing from source ({MissingFromSource.Length}): {LocalizationCharsetExporter.Describe(MissingFromSource)}\nExcluded from atlas ({ExcludedFromAtlas.Length}): {LocalizationCharsetExporter.Describe(ExcludedFromAtlas)}";
    }

    public static class LocalizationFontGenerator
    {
#if UNITY_6000_3_OR_NEWER
        private sealed class PackingOptions
        {
            internal TMP_FontAsset reference;
            internal int width;
            internal int height;
            internal int padding;
        }

        private sealed class PackingResult
        {
            internal int pointSize;
            internal int padding;
            internal List<Glyph> packed = new();
            internal List<GlyphRect> free = new();
            internal List<GlyphRect> used = new();
        }

        public static LocalizationFontGenerationResult Generate(LocalizationFontGenerationJob job)
        {
            if (job == null)
                throw new ArgumentNullException(nameof(job));
            var outputPath = ValidateOutputPath(job.outputPath);
            var language = LanguageCode.xx;
            if (!string.IsNullOrWhiteSpace(job.language) && (!Settings.TryParseLanguageCode(job.language, out language) || !Enum.IsDefined(typeof(LanguageCode), language)))
                throw new ArgumentException($"Unknown fallback language '{job.language}'.");
            var resourcePath = language != LanguageCode.xx ? GetResourcePath(outputPath) : null;
            var source = LoadAsset<Font>(job.sourceFontPath);
            var reference = LoadAsset<TMP_FontAsset>(job.referenceFontPath);
            var existing = AssetDatabase.LoadMainAssetAtPath(outputPath);
            if ((existing != null && existing is not TMP_FontAsset) || (existing == null && File.Exists(LocalizationCharsetExporter.ResolvePath(outputPath))))
                throw new ArgumentException($"Output is not a TMP_FontAsset: {outputPath}.");
            ValidateSubAssets(existing as TMP_FontAsset, outputPath);

            var targets = (job.fallbackFontPaths ?? Array.Empty<string>()).Select(LoadAsset<TMP_FontAsset>).Distinct().ToArray();
            if (targets.Any(target => AssetDatabase.GetAssetPath(target) == outputPath))
                throw new ArgumentException("A font asset cannot be its own fallback.");
            if (language != LanguageCode.xx && targets.Length == 0)
                throw new ArgumentException("A language font job needs at least one main font in fallbackFontPaths.");

            var charset = LocalizationCharsetBuilder.ToText(LocalizationCharsetBuilder.GetCodePoints(File.ReadAllText(LocalizationCharsetExporter.ResolvePath(job.charsetPath))));
            var codePoints = LocalizationCharsetBuilder.GetCodePoints(charset);
            if (codePoints.Count == 0)
                throw new ArgumentException("The charset is empty after removing control characters.");

            var settings = reference.creationSettings;
            if (job.atlasWidth < 0 || job.atlasHeight < 0 || job.padding < 0)
                throw new ArgumentException("Atlas dimensions and padding overrides must be non-negative.");
            var width = job.atlasWidth == 0 ? reference.atlasWidth : job.atlasWidth;
            var height = job.atlasHeight == 0 ? reference.atlasHeight : job.atlasHeight;
            var requestedSize = LocalizationFontSizing.ResolvePointSize(job.pointSize, reference.faceInfo.pointSize);
            var options = new PackingOptions { reference = reference, width = width, height = height, padding = job.padding };
            var mode = reference.atlasRenderMode;
            if (width <= 0 || height <= 0 || !Enum.IsDefined(typeof(GlyphPackingMode), settings.packingMode) || !Enum.IsDefined(typeof(GlyphRenderMode), mode) || mode == GlyphRenderMode.DEFAULT)
                throw new ArgumentException("The reference needs valid atlas dimensions, packing mode and render mode.");
            if (reference.atlasPadding < 0)
                throw new ArgumentException("The reference padding must be non-negative.");
            var shaderName = mode == GlyphRenderMode.COLOR || mode == GlyphRenderMode.COLOR_HINTED ? "TextMeshPro/Sprite" : IsBitmap(mode) ? "TextMeshPro/Bitmap" : "TextMeshPro/Distance Field";
            var shader = Shader.Find(shaderName) ?? throw new InvalidOperationException($"Shader not found: {shaderName}.");

            settings.faceIndex = 0;
            using var engine = new LocalizationFontEngine(source, settings.faceIndex);
            var characterGlyphs = new Dictionary<uint, uint>();
            var missing = new List<uint>();
            foreach (var codePoint in codePoints)
            {
                if (engine.TryGetIndex(codePoint, out var index)) characterGlyphs.Add(codePoint, index);
                else missing.Add(codePoint);
            }
            if (characterGlyphs.Count == 0)
                throw new InvalidOperationException($"The source font covers none of the requested characters: {LocalizationCharsetExporter.Describe(missing)}");

            var glyphIndices = characterGlyphs.Values.Distinct().ToArray();
            PackingResult packing;
            if (requestedSize == -1)
                packing = AutoSize(engine, glyphIndices, options);
            else
                packing = Pack(engine, glyphIndices, options, requestedSize);

            var packedIndices = new HashSet<uint>(packing.packed.Select(glyph => glyph.index));
            var excluded = characterGlyphs.Where(pair => !packedIndices.Contains(pair.Value)).Select(pair => pair.Key).ToArray();
            var glyphsToRender = packing.packed.Where(glyph => glyph.glyphRect.width > 0 && glyph.glyphRect.height > 0).ToList();
            var color = mode == GlyphRenderMode.COLOR || mode == GlyphRenderMode.COLOR_HINTED;
            var buffer = engine.RenderGlyphs(glyphsToRender, packing.padding, mode, width, height, color);
            var texture = new Texture2D(width, height, color ? TextureFormat.RGBA32 : TextureFormat.Alpha8, false, true);
            try
            {
                texture.LoadRawTextureData(buffer);
                texture.filterMode = mode == GlyphRenderMode.RASTER || mode == GlyphRenderMode.RASTER_HINTED ? FilterMode.Point : FilterMode.Bilinear;
                texture.Apply(false, false);
                settings.sourceFontFileName = source.name;
                settings.sourceFontFileGUID = AssetDatabase.AssetPathToGUID(job.sourceFontPath);
                settings.pointSize = packing.pointSize;
                settings.pointSizeSamplingMode = requestedSize == -1 ? 0 : 1;
                settings.padding = packing.padding;
                settings.paddingMode = job.padding == 0 ? 1 : 2;
                settings.atlasWidth = width;
                settings.atlasHeight = height;
                settings.renderMode = (int)mode;
                settings.characterSetSelectionMode = 7;
                settings.characterSequence = charset;
                settings.referencedFontAssetGUID = AssetDatabase.AssetPathToGUID(job.referenceFontPath);
                settings.referencedTextAssetGUID = AssetDatabase.AssetPathToGUID(job.charsetPath);
                settings.includeFontFeatures = false;

                var asset = Save(existing as TMP_FontAsset, source, outputPath, texture, shader, engine.FaceInfo, packing, characterGlyphs, settings);
                AssetDatabase.SaveAssetIfDirty(asset);
                AssetDatabase.ImportAsset(outputPath);
                asset = LoadAsset<TMP_FontAsset>(outputPath);
                asset.ReadFontAssetDefinition();
                if (language != LanguageCode.xx)
                    RegisterLanguageFont(asset, language, resourcePath, targets);
                foreach (var target in targets)
                {
                    if (language != LanguageCode.xx)
                        continue;
                    target.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
                    if (target.fallbackFontAssetTable.Contains(asset))
                        continue;
                    target.fallbackFontAssetTable.Add(asset);
                    EditorUtility.SetDirty(target);
                    AssetDatabase.SaveAssetIfDirty(target);
                }
                TMPro_EventManager.ON_FONT_PROPERTY_CHANGED(true, asset);
                return new LocalizationFontGenerationResult
                {
                    FontAsset = asset,
                    WeightSource = new LocalizationFontWeightSource(asset, reference, LocalizationCharsetExporter.ResolvePath(job.charsetPath), targets),
                    PointSize = packing.pointSize,
                    Padding = packing.padding,
                    AtlasWidth = width,
                    AtlasHeight = height,
                    GlyphCount = packing.packed.Count,
                    MissingFromSource = missing.ToArray(),
                    ExcludedFromAtlas = excluded
                };
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static PackingResult AutoSize(LocalizationFontEngine engine, uint[] glyphs, PackingOptions options)
        {
            var minimum = 1;
            var limit = MaximumPointSize(options.reference.atlasRenderMode);
            var estimate = Math.Max(1, (int)Math.Sqrt((double)options.width * options.height / glyphs.Length) * 3);
            var maximum = Math.Min(estimate, limit);
            PackingResult best = null;
            while (true)
            {
                var candidate = Pack(engine, glyphs, options, maximum);
                if (candidate.packed.Count != glyphs.Length)
                    break;
                best = candidate;
                minimum = maximum + 1;
                if (maximum == limit)
                    break;
                maximum = Math.Min(maximum * 2, limit);
            }
            while (minimum <= maximum)
            {
                var size = minimum + (maximum - minimum) / 2;
                var candidate = Pack(engine, glyphs, options, size);
                if (candidate.packed.Count == glyphs.Length)
                {
                    best = candidate;
                    minimum = size + 1;
                }
                else
                    maximum = size - 1;
            }
            if (best == null)
                throw new InvalidOperationException("The available glyphs do not fit in one reference-sized atlas even at point size 1. Increase the reference atlas or split the charset.");
            engine.SetPointSize(best.pointSize);
            return best;
        }

        private static PackingResult Pack(LocalizationFontEngine engine, uint[] indices, PackingOptions options, int size)
        {
            var reference = options.reference;
            if (size < 1 || size > MaximumPointSize(reference.atlasRenderMode))
                throw new ArgumentException("The reference point size exceeds FontEngine's supported sampling range.");
            engine.SetPointSize(size);
            var mode = reference.atlasRenderMode;
            var settings = reference.creationSettings;
            var padding = LocalizationFontSizing.CalculatePadding(options.padding, size, reference.atlasPadding, reference.faceInfo.pointSize);
            var result = new PackingResult { pointSize = size, padding = padding };
            var pending = new List<Glyph>();
            var bitmap = IsBitmap(mode);
            var hinted = mode == GlyphRenderMode.SMOOTH_HINTED || mode == GlyphRenderMode.RASTER_HINTED || mode == GlyphRenderMode.SDFAA_HINTED || mode == GlyphRenderMode.COLOR_HINTED;
            var flags = hinted ? GlyphLoadFlags.LOAD_RENDER : GlyphLoadFlags.LOAD_RENDER | GlyphLoadFlags.LOAD_NO_HINTING;
            if (mode == GlyphRenderMode.RASTER || mode == GlyphRenderMode.RASTER_HINTED || mode == GlyphRenderMode.SDF || mode == GlyphRenderMode.SDF8 || mode == GlyphRenderMode.SDF16 || mode == GlyphRenderMode.SDF32)
                flags |= GlyphLoadFlags.LOAD_MONOCHROME;
            if (mode == GlyphRenderMode.COLOR || mode == GlyphRenderMode.COLOR_HINTED)
                flags |= GlyphLoadFlags.LOAD_COLOR;
            foreach (var index in indices)
            {
                if (!engine.TryGetGlyph(index, flags, out var glyph))
                    continue;
                if (glyph.glyphRect.width == 0 || glyph.glyphRect.height == 0) result.packed.Add(glyph);
                else pending.Add(glyph);
            }
            var modifier = bitmap ? 0 : 1;
            result.free.Add(new GlyphRect(0, 0, options.width - modifier, options.height - modifier));
            engine.PackGlyphs(pending, result.packed, padding, (GlyphPackingMode)settings.packingMode, mode, options.width, options.height, result.free, result.used);
            return result;
        }

        private static int MaximumPointSize(GlyphRenderMode mode) => mode switch
        {
            GlyphRenderMode.SDF32 => 512,
            GlyphRenderMode.SDF16 => 1024,
            GlyphRenderMode.SDF8 => 2048,
            _ => 16384
        };

        private static bool IsBitmap(GlyphRenderMode mode) => mode == GlyphRenderMode.SMOOTH || mode == GlyphRenderMode.SMOOTH_HINTED || mode == GlyphRenderMode.RASTER || mode == GlyphRenderMode.RASTER_HINTED || mode == GlyphRenderMode.COLOR || mode == GlyphRenderMode.COLOR_HINTED;

        private static TMP_FontAsset Save(TMP_FontAsset asset, Font source, string path, Texture2D texture, Shader shader, FaceInfo faceInfo, PackingResult packing, Dictionary<uint, uint> characterGlyphs, FontAssetCreationSettings settings)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (asset == null)
            {
                EnsureAssetFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
                asset = ScriptableObject.CreateInstance<TMP_FontAsset>();
                asset.name = name;
                AssetDatabase.CreateAsset(asset, path);
            }
            var atlas = asset.atlasTextures?.FirstOrDefault();
            if (atlas == null)
            {
                atlas = new Texture2D(1, 1, texture.format, false, true);
                AssetDatabase.AddObjectToAsset(atlas, asset);
            }
            EditorUtility.CopySerialized(texture, atlas);
            atlas.name = name + " Atlas";
            atlas.hideFlags = HideFlags.None;
            var oldAtlases = asset.atlasTextures ?? Array.Empty<Texture2D>();
            asset.atlasTextures = new[] { atlas };
            foreach (var oldAtlas in oldAtlases.Skip(1).Where(oldAtlas => oldAtlas != null && oldAtlas != atlas).Distinct())
                UnityEngine.Object.DestroyImmediate(oldAtlas, true);

            if (asset.material == null)
            {
                asset.material = new Material(shader) { name = name + " Material" };
                AssetDatabase.AddObjectToAsset(asset.material, asset);
            }
            else
                asset.material.shader = shader;
            asset.material.mainTexture = atlas;
            asset.material.SetFloat(ShaderUtilities.ID_TextureWidth, settings.atlasWidth);
            asset.material.SetFloat(ShaderUtilities.ID_TextureHeight, settings.atlasHeight);
            if (!IsBitmap((GlyphRenderMode)settings.renderMode))
            {
                asset.material.SetFloat(ShaderUtilities.ID_GradientScale, packing.padding + 1);
                asset.material.SetFloat(ShaderUtilities.ID_WeightNormal, asset.normalStyle);
                asset.material.SetFloat(ShaderUtilities.ID_WeightBold, asset.boldStyle);
            }

            asset.faceInfo = faceInfo;
            asset.glyphTable.Clear();
            asset.glyphTable.AddRange(packing.packed.OrderBy(glyph => glyph.index));
            var lookup = packing.packed.ToDictionary(glyph => glyph.index);
            asset.characterTable.Clear();
            asset.characterTable.AddRange(characterGlyphs.Where(pair => lookup.ContainsKey(pair.Value)).OrderBy(pair => pair.Key).Select(pair => new TMP_Character(pair.Key, lookup[pair.Value])));
            asset.fontFeatureTable.multipleSubstitutionRecords?.Clear();
            asset.fontFeatureTable.ligatureRecords.Clear();
            asset.fontFeatureTable.glyphPairAdjustmentRecords.Clear();
            asset.fontFeatureTable.MarkToBaseAdjustmentRecords.Clear();
            asset.fontFeatureTable.MarkToMarkAdjustmentRecords.Clear();
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            LocalizationFontEngine.SetSourceFont(asset, source);
            asset.isMultiAtlasTexturesEnabled = false;
            asset.creationSettings = settings;

            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_Version").stringValue = "1.1.0";
            serialized.FindProperty("m_AtlasWidth").intValue = settings.atlasWidth;
            serialized.FindProperty("m_AtlasHeight").intValue = settings.atlasHeight;
            serialized.FindProperty("m_AtlasPadding").intValue = packing.padding;
            serialized.FindProperty("m_AtlasRenderMode").intValue = settings.renderMode;
            serialized.FindProperty("m_AtlasTextureIndex").intValue = 0;
            WriteGlyphRects(serialized.FindProperty("m_FreeGlyphRects"), packing.free);
            WriteGlyphRects(serialized.FindProperty("m_UsedGlyphRects"), packing.used);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            asset.ReadFontAssetDefinition();
            EditorUtility.SetDirty(atlas);
            EditorUtility.SetDirty(asset.material);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void WriteGlyphRects(SerializedProperty property, List<GlyphRect> rectangles)
        {
            property.arraySize = rectangles.Count;
            for (var i = 0; i < rectangles.Count; i++)
            {
                var element = property.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("m_X").intValue = rectangles[i].x;
                element.FindPropertyRelative("m_Y").intValue = rectangles[i].y;
                element.FindPropertyRelative("m_Width").intValue = rectangles[i].width;
                element.FindPropertyRelative("m_Height").intValue = rectangles[i].height;
            }
        }

        private static void ValidateSubAssets(TMP_FontAsset asset, string path)
        {
            if (asset == null)
                return;
            if (asset.atlasTextures == null || asset.atlasTextures.Length == 0 || asset.atlasTextures[0] == null)
                throw new ArgumentException("The existing font needs an atlas sub-asset to preserve its references.");
            if (asset.atlasTextures.Any(atlas => atlas != null && (!AssetDatabase.IsSubAsset(atlas) || AssetDatabase.GetAssetPath(atlas) != path)) ||
                (asset.material != null && (!AssetDatabase.IsSubAsset(asset.material) || AssetDatabase.GetAssetPath(asset.material) != path)))
                throw new ArgumentException("The existing font uses external atlas or material assets. Choose a font with owned sub-assets.");
        }

        private static string ValidateOutputPath(string path)
        {
            var fullPath = LocalizationCharsetExporter.ResolvePath(path);
            var assetsPath = Path.GetFullPath(Application.dataPath) + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(assetsPath, StringComparison.Ordinal) || !fullPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Font output must be an .asset file inside Assets.");
            return "Assets/" + fullPath.Substring(assetsPath.Length).Replace('\\', '/');
        }

        private static string GetResourcePath(string assetPath)
        {
            const string folder = "/Resources/";
            var index = assetPath.LastIndexOf(folder, StringComparison.Ordinal);
            if (index < 0)
                throw new ArgumentException("Language fallback output must be inside a Resources folder, for example Assets/Resources/LocalizationFonts/ja/Regular.asset.");
            return assetPath.Substring(index + folder.Length, assetPath.Length - index - folder.Length - ".asset".Length);
        }

        private static void RegisterLanguageFont(TMP_FontAsset asset, LanguageCode language, string resourcePath, TMP_FontAsset[] targets)
        {
            var configPath = "Assets/Resources/" + LocalizationFontFallbackConfig.ResourcePath + ".asset";
            var config = AssetDatabase.LoadAssetAtPath<LocalizationFontFallbackConfig>(configPath);
            if (config == null)
            {
                if (AssetDatabase.LoadMainAssetAtPath(configPath) != null)
                    throw new ArgumentException($"The language font configuration path contains another asset type: {configPath}.");
                EnsureAssetFolder(Path.GetDirectoryName(configPath).Replace('\\', '/'));
                config = ScriptableObject.CreateInstance<LocalizationFontFallbackConfig>();
                AssetDatabase.CreateAsset(config, configPath);
            }
            var changed = false;
            foreach (var target in targets)
            {
                changed |= config.Register(target, language, resourcePath);
                if (target.fallbackFontAssetTable?.Contains(asset) != true)
                    continue;
                target.fallbackFontAssetTable = target.fallbackFontAssetTable.Where(font => font != asset).ToList();
                EditorUtility.SetDirty(target);
                AssetDatabase.SaveAssetIfDirty(target);
            }
            if (changed)
            {
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssetIfDirty(config);
            }
        }

        private static LocalizationCharsetGroup ResolveGroup(LocalizationCharsetGroupJob group)
        {
            if (group == null)
                throw new ArgumentException("Charset groups cannot contain null entries.");
            var coverage = string.IsNullOrWhiteSpace(group.coverageFont) ? null : AssetDatabase.LoadMainAssetAtPath(group.coverageFont);
            if (!string.IsNullOrWhiteSpace(group.coverageFont) && coverage is not Font && coverage is not TMP_FontAsset)
                throw new ArgumentException($"Coverage Font or TMP_FontAsset not found: {group.coverageFont}.");
            return new LocalizationCharsetGroup
            {
                name = group.name,
                languageCodes = group.languageCodes,
                keys = group.keys,
                requiredCharacters = group.requiredCharacters ?? LocalizationCharsetGroup.DefaultRequiredCharacters,
                outputPath = group.outputPath,
                includeUnassignedLanguages = group.includeUnassignedLanguages,
                coverageFont = coverage,
                subtractFont = string.IsNullOrWhiteSpace(group.subtractFont) ? null : LoadAsset<TMP_FontAsset>(group.subtractFont)
            };
        }

        private static void EnsureAssetFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            var parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureAssetFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static T LoadAsset<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new ArgumentException($"Asset not found ({typeof(T).Name}): {path}.");

        private static void ApplyFontWeightTables(IReadOnlyList<LocalizationFontGenerationResult> results)
        {
            var sources = results.Select(result => result.WeightSource).ToArray();
            var tables = sources.Select(source => LocalizationFontWeightMapping.Build(source.ReferenceFont.fontWeightTable, source.CharsetPath, sources)).ToArray();
            for (var index = 0; index < sources.Length; index++)
            {
                var source = sources[index];
                var table = tables[index];
                var referenceTable = source.ReferenceFont.fontWeightTable;
                for (var weight = 0; weight < table.Length; weight++)
                {
                    ReportMissingTypeface(source, weight, "regular", referenceTable[weight].regularTypeface, table[weight].regularTypeface);
                    ReportMissingTypeface(source, weight, "italic", referenceTable[weight].italicTypeface, table[weight].italicTypeface);
                }
                if (source.FontAsset.fontWeightTable.SequenceEqual(table))
                    continue;
                var serialized = new SerializedObject(source.FontAsset);
                var property = serialized.FindProperty("m_FontWeightTable");
                property.arraySize = table.Length;
                for (var weight = 0; weight < table.Length; weight++)
                {
                    var pair = property.GetArrayElementAtIndex(weight);
                    pair.FindPropertyRelative("regularTypeface").objectReferenceValue = table[weight].regularTypeface;
                    pair.FindPropertyRelative("italicTypeface").objectReferenceValue = table[weight].italicTypeface;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(source.FontAsset);
                TMPro_EventManager.ON_FONT_PROPERTY_CHANGED(true, source.FontAsset);
            }
        }

        private static void ReportMissingTypeface(LocalizationFontWeightSource source, int weight, string style, TMP_FontAsset reference, TMP_FontAsset mapped)
        {
            if (reference != null && mapped == null)
                Debug.LogWarning($"{AssetDatabase.GetAssetPath(source.FontAsset)}: no generated typeface for weight {weight * 100} {style}, reference '{AssetDatabase.GetAssetPath(reference)}', charset '{source.CharsetPath}'. The entry is empty.");
        }

        public static void RunBatch()
        {
            var arguments = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(arguments, "-localizationFontJobs");
            if (index < 0 || index + 1 >= arguments.Length)
                throw new ArgumentException("Expected -localizationFontJobs <json-path>.");
            RunBatchFile(arguments[index + 1]);
        }

        public static void RunBatchFile(string path)
        {
            var batch = JsonUtility.FromJson<LocalizationFontGenerationBatch>(File.ReadAllText(LocalizationCharsetExporter.ResolvePath(path)));
            if (batch?.jobs == null || batch.jobs.Length == 0)
                throw new ArgumentException("The JSON batch must contain a non-empty jobs array.");
            if (batch.exportCharsets || batch.groups != null)
            {
                var groups = batch.groups != null ? batch.groups.Select(ResolveGroup).ToList() : LocalizationFontSettings.instance.groups;
                Debug.Log(LocalizationCharsetExporter.Export(groups, true));
            }
            var incomplete = false;
            var results = new List<LocalizationFontGenerationResult>();
            foreach (var job in batch.jobs)
            {
                var result = Generate(job);
                results.Add(result);
                Debug.Log(result.ToString());
                incomplete |= result.MissingFromSource.Length > 0 || result.ExcludedFromAtlas.Length > 0;
            }
            ApplyFontWeightTables(results);
            if (incomplete)
                throw new InvalidOperationException("Font generation finished with missing characters. Review the per-font reports.");
        }
#else
        public static LocalizationFontGenerationResult Generate(LocalizationFontGenerationJob job) =>
            throw new NotSupportedException("Static TMP font generation requires Unity 6000.3 or newer.");

        public static void RunBatch() =>
            throw new NotSupportedException("Static TMP font generation requires Unity 6000.3 or newer.");

        public static void RunBatchFile(string path) =>
            throw new NotSupportedException("Static TMP font generation requires Unity 6000.3 or newer.");
#endif
    }
}
