#if UNITY_6000_0_OR_NEWER
namespace MLoc.Editor.Tests
{
    using System;
    using MLoc.Editor;
    using NUnit.Framework;
    using TMPro;
    using UnityEngine.TextCore.LowLevel;

    public class LocalizationTmpFontAtlasUpdaterTests
    {
        [TestCase(0)]
        [TestCase(2)]
        public void ValidateCreationSettingsAcceptsCustomSizeAndPixelPadding(int paddingMode)
        {
            var settings = Settings();
            settings.paddingMode = paddingMode;
            Assert.DoesNotThrow(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        [Test]
        public void ValidateCreationSettingsRejectsAutoSizing()
        {
            var settings = Settings();
            settings.pointSizeSamplingMode = 0;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        [TestCase(1)]
        [TestCase(3)]
        public void ValidateCreationSettingsRejectsNonPixelPadding(int paddingMode)
        {
            var settings = Settings();
            settings.paddingMode = paddingMode;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        [Test]
        public void ValidateCreationSettingsRejectsMissingSourceFontGuid()
        {
            var settings = Settings();
            settings.sourceFontFileGUID = "";
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        [Test]
        public void ValidateCreationSettingsRejectsMissingCharacterFileGuid()
        {
            var settings = Settings();
            settings.referencedTextAssetGUID = "";
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        [Test]
        public void ValidateCreationSettingsRejectsCharactersFromAnotherSource()
        {
            var settings = Settings();
            settings.characterSetSelectionMode = 7;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        [Test]
        public void ValidateCreationSettingsRejectsInvalidAtlasGeometry()
        {
            var settings = Settings();
            settings.atlasWidth = 0;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
            settings = Settings();
            settings.atlasHeight = -1;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
            settings = Settings();
            settings.pointSize = 0;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
            settings = Settings();
            settings.padding = -1;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        [Test]
        public void ValidateCreationSettingsRejectsUnknownRenderModeAndNegativeFaceIndex()
        {
            var settings = Settings();
            settings.renderMode = -1;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
            settings = Settings();
            settings.faceIndex = -1;
            Assert.Throws<ArgumentException>(() => LocalizationTmpFontAtlasUpdater.ValidateCreationSettings(settings));
        }

        private static FontAssetCreationSettings Settings() => new()
        {
            sourceFontFileGUID = "source-guid",
            faceIndex = 0,
            pointSizeSamplingMode = 1,
            pointSize = 68,
            padding = 5,
            paddingMode = 2,
            atlasWidth = 1024,
            atlasHeight = 512,
            characterSetSelectionMode = 8,
            referencedTextAssetGUID = "charset-guid",
            renderMode = (int)GlyphRenderMode.SDFAA
        };
    }
}
#endif
