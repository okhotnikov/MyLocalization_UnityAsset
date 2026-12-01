namespace MLoc.Editor.Tests
{
    using System;
    using MLoc.Editor;
    using NUnit.Framework;

    public class LocalizationFontSizingTests
    {
        [Test]
        public void DefaultPointSizeUsesActualReferenceFaceSize()
        {
            Assert.That(LocalizationFontSizing.ResolvePointSize(0, 77), Is.EqualTo(77));
            Assert.That(LocalizationFontSizing.ResolvePointSize(-1, 77), Is.EqualTo(-1));
            Assert.That(LocalizationFontSizing.ResolvePointSize(42, 77), Is.EqualTo(42));
        }

        [TestCase(77, 77, 5, 5)]
        [TestCase(154, 77, 5, 10)]
        [TestCase(38, 77, 5, 2)]
        [TestCase(1, 77, 5, 1)]
        [TestCase(3, 2, 1, 2)]
        public void DefaultPaddingScalesWithCandidateSizeAndRoundsToAtLeastOne(int size, float referenceSize, int referencePadding, int expected)
        {
            Assert.That(LocalizationFontSizing.CalculatePadding(0, size, referencePadding, referenceSize), Is.EqualTo(expected));
        }

        [Test]
        public void ExplicitPaddingOverridesRatioAtEverySize()
        {
            Assert.That(LocalizationFontSizing.CalculatePadding(7, 30, 5, 77), Is.EqualTo(7));
            Assert.That(LocalizationFontSizing.CalculatePadding(7, 100, 5, 77), Is.EqualTo(7));
        }

        [Test]
        public void InvalidSizingIsRejected()
        {
            Assert.Throws<ArgumentException>(() => LocalizationFontSizing.ResolvePointSize(-2, 77));
            Assert.Throws<ArgumentException>(() => LocalizationFontSizing.ResolvePointSize(0, 0));
            Assert.Throws<ArgumentException>(() => LocalizationFontSizing.CalculatePadding(-1, 77, 5, 77));
        }
    }
}
