namespace MLoc.Editor.Tests
{
    using System;
    using System.Collections.Generic;
    using MLoc.Editor;
    using NUnit.Framework;
    using TMPro;
    using UnityEngine;

    public class LocalizationFontWeightMappingTests
    {
        private readonly List<TMP_FontAsset> _fonts = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var font in _fonts) UnityEngine.Object.DestroyImmediate(font);
            _fonts.Clear();
        }

        [Test]
        public void BuildMapsEveryWeightAndStyleThroughReferenceOrFallbackTargets()
        {
            var regular = Font("Reference Regular");
            var italic = Font("Reference Italic");
            var generatedRegular = Font("Generated Regular");
            var generatedItalic = Font("Generated Italic");
            var table = new TMP_FontWeightPair[10];
            table[4].italicTypeface = italic;
            table[7].regularTypeface = regular;
            table[9].italicTypeface = italic;
            var sources = new[]
            {
                new LocalizationFontWeightSource(generatedRegular, regular, "charset.txt", Array.Empty<TMP_FontAsset>()),
                new LocalizationFontWeightSource(generatedItalic, Font("Other Reference"), "charset.txt", new[] { italic })
            };

            var result = LocalizationFontWeightMapping.Build(table, "charset.txt", sources);

            Assert.That(result.Length, Is.EqualTo(table.Length));
            Assert.That(result[7].regularTypeface, Is.SameAs(generatedRegular));
            Assert.That(result[4].italicTypeface, Is.SameAs(generatedItalic));
            Assert.That(result[9].italicTypeface, Is.SameAs(generatedItalic));
            Assert.That(result[7].italicTypeface, Is.Null);
            Assert.That(table[7].regularTypeface, Is.SameAs(regular));
            Assert.That(table[4].italicTypeface, Is.SameAs(italic));
            Assert.That(result, Is.Not.SameAs(table));
        }

        [Test]
        public void BuildMapsCjkBoldAndBoldItalicToTheSameReadyMadeBoldAtlas()
        {
            var bold = Font("Reference Bold");
            var italic = Font("Reference Bold Italic");
            var generatedBold = Font("Noto Bold");
            var table = new TMP_FontWeightPair[10];
            table[7] = new TMP_FontWeightPair { regularTypeface = bold, italicTypeface = italic };
            var source = new LocalizationFontWeightSource(generatedBold, bold, "ja.txt", new[] { bold, italic });

            var result = LocalizationFontWeightMapping.Build(table, "ja.txt", new[] { source });

            Assert.That(result[7].regularTypeface, Is.SameAs(generatedBold));
            Assert.That(result[7].italicTypeface, Is.SameAs(generatedBold));
        }

        [Test]
        public void BuildLeavesMissingMatchesEmptyAndNeverBorrowsAnotherCharset()
        {
            var reference = Font("Reference Bold");
            var table = new TMP_FontWeightPair[10];
            table[7] = new TMP_FontWeightPair { regularTypeface = reference, italicTypeface = Font("Unmapped Italic") };
            var otherCharset = new LocalizationFontWeightSource(Font("Other Charset Bold"), reference, "full-ja.txt", new[] { reference });

            var result = LocalizationFontWeightMapping.Build(table, "language-name-ja.txt", new[] { otherCharset });

            Assert.That(result[7].regularTypeface, Is.Null);
            Assert.That(result[7].italicTypeface, Is.Null);
            Assert.That(table[7].regularTypeface, Is.SameAs(reference));
        }

        [Test]
        public void BuildDoesNotFillEmptyReferenceSlotsOrMutateOtherFontProperties()
        {
            var reference = Font("Reference");
            var generated = Font("Generated");
            generated.boldStyle = 1.25f;
            generated.italicStyle = 17;
            generated.fallbackFontAssetTable = new List<TMP_FontAsset> { reference };
            var originalFallbacks = generated.fallbackFontAssetTable;
            var source = new LocalizationFontWeightSource(generated, reference, "charset.txt", new[] { reference });

            var result = LocalizationFontWeightMapping.Build(reference.fontWeightTable, "charset.txt", new[] { source });

            foreach (var pair in result)
            {
                Assert.That(pair.regularTypeface, Is.Null);
                Assert.That(pair.italicTypeface, Is.Null);
            }
            Assert.That(generated.boldStyle, Is.EqualTo(1.25f));
            Assert.That(generated.italicStyle, Is.EqualTo(17));
            Assert.That(generated.fallbackFontAssetTable, Is.SameAs(originalFallbacks));
        }

        [Test]
        public void BuildRejectsAmbiguousMatchesInsteadOfDependingOnBatchOrder()
        {
            var reference = Font("Reference Bold");
            var table = new TMP_FontWeightPair[10];
            table[7].regularTypeface = reference;
            var sources = new[]
            {
                new LocalizationFontWeightSource(Font("First Bold"), reference, "charset.txt", Array.Empty<TMP_FontAsset>()),
                new LocalizationFontWeightSource(Font("Second Bold"), reference, "charset.txt", Array.Empty<TMP_FontAsset>())
            };

            Assert.Throws<ArgumentException>(() => LocalizationFontWeightMapping.Build(table, "charset.txt", sources));
        }

        private TMP_FontAsset Font(string name)
        {
            var font = ScriptableObject.CreateInstance<TMP_FontAsset>();
            font.name = name;
            _fonts.Add(font);
            return font;
        }
    }
}
