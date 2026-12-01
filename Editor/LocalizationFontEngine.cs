#if UNITY_6000_3_OR_NEWER
namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    using TMPro;
    using UnityEngine;
    using UnityEngine.TextCore;
    using UnityEngine.TextCore.LowLevel;

    // Unity 6000.3 exposes packing and rendering only to its friend assemblies, including TMP's Creator.
    internal sealed class LocalizationFontEngine : IDisposable
    {
        private static readonly Type HandleType = typeof(FontEngine).Assembly.GetType("UnityEngine.TextCore.LowLevel.FontFaceHandle", true);
        private static readonly MethodInfo Load = Find("LoadFontFace", typeof(Font), typeof(float), typeof(int), HandleType.MakeByRefType());
        private static readonly MethodInfo Unload = Find("UnloadFontFace", HandleType);
        private static readonly MethodInfo SetSize = Find("SetFaceSize", HandleType.MakeByRefType(), typeof(int));
        private static readonly MethodInfo ReadFace = Find("GetFaceInfo", HandleType);
        private static readonly MethodInfo GetIndex = Find("TryGetGlyphIndex", HandleType, typeof(uint), typeof(uint).MakeByRefType());
        private static readonly MethodInfo GetGlyph = Find("TryGetGlyphWithIndexValue", HandleType, typeof(uint), typeof(GlyphLoadFlags), typeof(Glyph).MakeByRefType());
        private static readonly MethodInfo Pack = Find("TryPackGlyphsInAtlas", typeof(List<Glyph>), typeof(List<Glyph>), typeof(int), typeof(GlyphPackingMode), typeof(GlyphRenderMode), typeof(int), typeof(int), typeof(List<GlyphRect>), typeof(List<GlyphRect>));
        private static readonly MethodInfo Render = Find("RenderGlyphsToTexture", HandleType, typeof(List<Glyph>), typeof(int), typeof(GlyphRenderMode), typeof(byte[]), typeof(int), typeof(int));
        private static readonly MethodInfo SetSource = typeof(TMP_FontAsset).GetProperty("SourceFont_EditorRef", BindingFlags.Instance | BindingFlags.NonPublic)?.GetSetMethod(true)
            ?? throw new NotSupportedException("TMP's source font setter has changed. Update the MyLocalization font adapter.");

        private object _handle;

        internal LocalizationFontEngine(Font source, int faceIndex)
        {
            Check(FontEngine.InitializeFontEngine(), "Initialize font engine");
            var arguments = new object[] { source, 16f, faceIndex, null };
            Check((FontEngineError)Invoke(Load, arguments), "Load source font. Check Include Font Data");
            _handle = arguments[3];
        }

        internal FaceInfo FaceInfo => (FaceInfo)Invoke(ReadFace, _handle);

        internal static void SetSourceFont(TMP_FontAsset asset, Font source) => SetSource.Invoke(asset, new object[] { source });

        internal void SetPointSize(int pointSize)
        {
            var arguments = new object[] { _handle, pointSize };
            Check((FontEngineError)Invoke(SetSize, arguments), "Set font size");
            _handle = arguments[0];
        }

        internal bool TryGetIndex(uint unicode, out uint index)
        {
            var arguments = new object[] { _handle, unicode, 0u };
            var found = (bool)Invoke(GetIndex, arguments);
            index = (uint)arguments[2];
            return found && index != 0;
        }

        internal bool TryGetGlyph(uint index, GlyphLoadFlags flags, out Glyph glyph)
        {
            var arguments = new object[] { _handle, index, flags, null };
            var found = (bool)Invoke(GetGlyph, arguments);
            glyph = (Glyph)arguments[3];
            return found;
        }

        internal void PackGlyphs(List<Glyph> pending, List<Glyph> packed, int padding, GlyphPackingMode packingMode, GlyphRenderMode renderMode, int width, int height, List<GlyphRect> free, List<GlyphRect> used) =>
            Invoke(Pack, pending, packed, padding, packingMode, renderMode, width, height, free, used);

        internal byte[] RenderGlyphs(List<Glyph> glyphs, int padding, GlyphRenderMode renderMode, int width, int height, bool color)
        {
            var buffer = new byte[checked(width * height * (color ? 4 : 1))];
            Check((FontEngineError)Invoke(Render, _handle, glyphs, padding, renderMode, buffer, width, height), "Render glyph atlas");
            return buffer;
        }

        public void Dispose()
        {
            if (_handle == null)
                return;
            Invoke(Unload, _handle);
            _handle = null;
        }

        private static MethodInfo Find(string name, params Type[] parameters) =>
            typeof(FontEngine).GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, parameters, null)
            ?? throw new NotSupportedException($"FontEngine.{name} has changed. Update the MyLocalization font adapter for this Unity version.");

        private static object Invoke(MethodInfo method, params object[] arguments)
        {
            try
            {
                return method.Invoke(null, arguments);
            }
            catch (TargetInvocationException exception)
            {
                throw new InvalidOperationException($"FontEngine.{method.Name} failed: {exception.InnerException?.Message}", exception.InnerException ?? exception);
            }
        }

        private static void Check(FontEngineError error, string operation)
        {
            if (error != FontEngineError.Success)
                throw new InvalidOperationException($"{operation}: {error}.");
        }
    }
}
#endif
