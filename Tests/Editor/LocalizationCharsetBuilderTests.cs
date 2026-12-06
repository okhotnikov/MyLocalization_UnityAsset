namespace MLoc.Editor.Tests
{
    using System;
    using System.IO;
    using System.Linq;
    using MLoc.Editor;
    using NUnit.Framework;
    using UnityEngine;

    public class LocalizationCharsetBuilderTests
    {
        [Test]
        public void ExtractFiltersExactCommaSeparatedKeysBeforeReadingTranslations()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"language.name\":{\"ja\":\"\\u65E5\\u672C\\u8A9E\",\"ko\":\"K\"},\"language.name.extra\":{\"ja\":\"X\"},\"Language.Name\":{\"ja\":\"Y\"},\"other\":{\"ja\":\"A\"},\"ignored\":123}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "ja", keys: " language.name, other,language.name "), Is.EqualTo(" A\u65E5\u672C\u8A9E"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ,  , ")]
        public void ExtractEmptyKeyFilterKeepsAllKeys(string keys)
        {
            const string json = "{\"Meta\":{},\"localization\":{\"language.name\":{\"ja\":\"A\"},\"other\":{\"ja\":\"B\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "ja", keys: keys), Is.EqualTo(" AB"));
        }

        [Test]
        public void ExtractMissingExactKeyKeepsOnlyRequiredCharactersAndSpace()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"language.name.extra\":{\"ja\":\"X\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "ja", "09", keys: "language.name"), Is.EqualTo(" 09"));
        }

        [Test]
        public void ExtractScansAllKeysAndSelectedLanguagesWithoutMetadataOrKeyNames()
        {
            const string json = "{\"Meta\":{\"en\":\"X\"},\"localization\":{\"language.name\":{\"en\":\"E\",\"ru\":\"R\"},\"hidden.key\":{\"en\":\"BA\",\"ru\":\"Z\"},\"other\":{\"en\":\"C\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "en", "09"), Is.EqualTo(" 09ABCE"));
        }

        [Test]
        public void ExtractRemovesTagsNestedPlaceholdersAndControlsButKeepsVisibleText()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"<color=red>A</color><sprite name='icon'>B{amount:N0}{outer{inner}}C\\n\\r\\t\\u2028\\u2029\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "en"), Is.EqualTo(" ABC"));
        }

        [Test]
        public void ExtractTreatsEnglishWholeValueAsReferenceAndKeepsInlineDollarText()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"alias\":{\"en\":\"$target.key\",\"ja\":\"NEVER\"},\"target.key\":{\"en\":\"A\",\"ja\":\"B\"},\"price\":{\"en\":\"C $9\",\"ja\":\"$D\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "en"), Is.EqualTo(" $9AC"));
            Assert.That(LocalizationCharsetBuilder.Extract(json, "ja"), Is.EqualTo(" $BD"));
        }

        [Test]
        public void ExtractKeepsLiteralTagsInsideNoParseAndHandlesQuotedTagDelimiters()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"<noparse><b>A</b></noparse><link='x>y'>B</link>\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "en"), Is.EqualTo(" /<>ABb"));
        }

        [Test]
        public void ExtractNormalizesLegacyLanguageAliasesAndDefaultCollectsUnassignedLanguages()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"A\",\"br\":\"B\",\"zhs\":\"C\",\"zh_Hant\":\"D\",\"ru\":\"E\",\"de\":\"F\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "pt, zh_Hans, zht"), Is.EqualTo(" BCD"));
            Assert.That(LocalizationCharsetBuilder.Extract(json, "en", "", true, "br,zhs,zht,ru"), Is.EqualTo(" AF"));
        }

        [Test]
        public void ExtractSortsSupplementaryCharactersByCodePointAndAddsRequiredTextLiterally()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"ja\":\"\uD840\uDC00\uE000\uD83D\uDE00\uD840\uDC00\"}}}";

            Assert.That(LocalizationCharsetBuilder.Extract(json, "ja", "{}\t"), Is.EqualTo(" {}\uE000\U0001F600\U00020000"));
            Assert.That(LocalizationCharsetBuilder.GetCodePoints(LocalizationCharsetBuilder.Extract(json, "ja")).Count, Is.EqualTo(4));
        }

        [Test]
        public void DifferenceReportsAddedAndRemovedCodePointsWithoutSplittingSurrogates()
        {
            var difference = LocalizationCharsetBuilder.Compare(" A\U00020000", " B\U0001F600");

            Assert.That(difference.Added, Is.EqualTo(new uint[] { 66, 0x1F600 }));
            Assert.That(difference.Removed, Is.EqualTo(new uint[] { 65, 0x20000 }));
            Assert.That(difference.Count, Is.EqualTo(3));
        }

        [Test]
        public void ExtractRejectsInvalidDictionaryAndUnknownConfiguredLanguage()
        {
            Assert.Throws<FormatException>(() => LocalizationCharsetBuilder.Extract("{}", "en"));
            Assert.Throws<ArgumentException>(() => LocalizationCharsetBuilder.Extract("{\"Meta\":{},\"localization\":{}}", "invalid"));
            Assert.Throws<ArgumentException>(() => LocalizationCharsetBuilder.GetCodePoints("\uD800"));
        }

        [Test]
        public void BuildCharsetsKeepsLatinTranslationsRequiredCharactersAndUnassignedLanguages()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"A\",\"es\":\"B\",\"de\":\"C\",\"fr\":\"D\",\"it\":\"E\",\"pt\":\"F\",\"tr\":\"G\",\"uk\":\"H\",\"ru\":\"R\",\"ja\":\"J\"}}}";
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Latin", languageCodes = "en,es,de,fr,it,pt,tr", requiredCharacters = "Z!", includeUnassignedLanguages = true },
                new LocalizationCharsetGroup { name = "Cyrillic", languageCodes = "ru", requiredCharacters = "", subtractGroup = "Latin" },
                new LocalizationCharsetGroup { name = "Japanese", languageCodes = "ja", requiredCharacters = "", subtractGroup = "Latin" }
            };

            var charsets = LocalizationCharsetExporter.BuildCharsets(json, groups);

            Assert.That(charsets["Latin"], Is.EqualTo(" !ABCDEFGHZ"));
            Assert.That(charsets["Cyrillic"], Is.EqualTo("R"));
            Assert.That(charsets["Japanese"], Is.EqualTo("J"));
        }

        [Test]
        public void BuildCharsetsSubtractsLatinBeforeOrAfterDependentGroupsWithoutReadingFilesOrAtlases()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"A\",\"ru\":\"AB\u0416\",\"ja\":\"AB\u65E5\"}}}";
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Cyrillic", languageCodes = "ru", requiredCharacters = "Z", subtractGroup = "Latin" },
                new LocalizationCharsetGroup { name = "Japanese", languageCodes = "ja", requiredCharacters = "Z", subtractGroup = "Latin" },
                new LocalizationCharsetGroup { name = "Latin", languageCodes = "en", requiredCharacters = "BZ" }
            };

            var forward = LocalizationCharsetExporter.BuildCharsets(json, groups);
            var reverse = LocalizationCharsetExporter.BuildCharsets(json, groups.Reverse().ToArray());

            Assert.That(forward["Latin"], Is.EqualTo(" ABZ"));
            Assert.That(forward["Cyrillic"], Is.EqualTo("\u0416"));
            Assert.That(forward["Japanese"], Is.EqualTo("\u65E5"));
            foreach (var group in groups)
                Assert.That(reverse[group.name], Is.EqualTo(forward[group.name]));
        }

        [Test]
        public void BuildCharsetsFilteredGroupsKeepKeySelectionWithoutClaimingUnassignedLanguages()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"language.name\":{\"ja\":\"A\u65E5\"},\"other\":{\"ja\":\"B\"}}}";
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Latin", languageCodes = "en", requiredCharacters = "", includeUnassignedLanguages = true },
                new LocalizationCharsetGroup { name = "LanguageNamesJa", languageCodes = "ja", keys = "language.name", requiredCharacters = "", subtractGroup = "Latin" }
            };

            var charsets = LocalizationCharsetExporter.BuildCharsets(json, groups);

            Assert.That(charsets["Latin"], Is.EqualTo(" AB\u65E5"));
            Assert.That(charsets["LanguageNamesJa"], Is.Empty);
        }

        [Test]
        public void BuildCharsetsSubtractsSupplementaryCharactersWithoutSplittingSurrogates()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"\U0001F600\",\"ja\":\"\U0001F600\U00020000\"}}}";
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Latin", languageCodes = "en", requiredCharacters = "" },
                new LocalizationCharsetGroup { name = "Japanese", languageCodes = "ja", requiredCharacters = "", subtractGroup = "Latin" }
            };

            Assert.That(LocalizationCharsetExporter.BuildCharsets(json, groups)["Japanese"], Is.EqualTo("\U00020000"));
        }

        [TestCase("Unknown")]
        [TestCase("Latin")]
        public void BuildCharsetsRejectsMissingOrSelfSubtraction(string subtractGroup)
        {
            var groups = new[] { new LocalizationCharsetGroup { name = "Latin", languageCodes = "en", subtractGroup = subtractGroup } };

            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.BuildCharsets("{\"Meta\":{},\"localization\":{}}", groups));
        }

        [Test]
        public void BuildCharsetsRejectsSubtractionChainsAndDuplicateGroupNames()
        {
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Latin", languageCodes = "en" },
                new LocalizationCharsetGroup { name = "Cyrillic", languageCodes = "ru", subtractGroup = "Latin" },
                new LocalizationCharsetGroup { name = "Japanese", languageCodes = "ja", subtractGroup = "Cyrillic" }
            };
            const string json = "{\"Meta\":{},\"localization\":{}}";

            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.BuildCharsets(json, groups));
            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.BuildCharsets(json, new[] { groups[0], groups[0] }));
        }

        [Test]
        public void ResolveOutputPathsAcceptsUniqueTextAssetsInAnyAssetsFolderWithoutRenamingThem()
        {
            var paths = new[] { "Assets/CustomCharsets/AnyName.txt", "Assets/Resources/AnyFont/AnotherName.txt", Path.Combine(Application.dataPath, "ThirdName.txt") };

            var resolved = LocalizationCharsetExporter.ResolveOutputPaths(paths);

            Assert.That(resolved, Is.EqualTo(new[]
            {
                Path.GetFullPath(Path.Combine(Application.dataPath, "CustomCharsets/AnyName.txt")),
                Path.GetFullPath(Path.Combine(Application.dataPath, "Resources/AnyFont/AnotherName.txt")),
                Path.GetFullPath(Path.Combine(Application.dataPath, "ThirdName.txt"))
            }));
        }

        [TestCase("Assets/../outside.txt")]
        [TestCase("AssetsBackup/charset.txt")]
        [TestCase("Packages/AnyPackage/charset.txt")]
        [TestCase("Assets/Charsets/characters.json")]
        [TestCase("")]
        [TestCase(null)]
        public void ResolveOutputPathsRejectsNonTextFilesAndPathsOutsideAssets(string path)
        {
            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.ResolveOutputPaths(new[] { path }));
        }

        [TestCase("Assets/Charsets/characters.txt", "Assets/Charsets/./characters.txt")]
        [TestCase("Assets/Charsets/characters.txt", "Assets/Charsets/CHARACTERS.txt")]
        public void ResolveOutputPathsRejectsDuplicateNormalizedOrCaseInsensitivePaths(string first, string second)
        {
            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.ResolveOutputPaths(new[] { first, second }));
        }

        [Test]
        public void BuildCharsetsIncludesFullGroupsWithoutClaimingTheirLanguagesInAnyOrder()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"A\",\"de\":\"D\",\"ru\":\"AB\",\"ja\":\"J\"}}}";
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Combined", languageCodes = "ja", requiredCharacters = "!", includeGroups = " Latin, Cyrillic, Latin, , " },
                new LocalizationCharsetGroup { name = "Latin", languageCodes = "en", requiredCharacters = "", includeUnassignedLanguages = true },
                new LocalizationCharsetGroup { name = "Cyrillic", languageCodes = "ru", requiredCharacters = "Z\U00020000", subtractGroup = "Latin" }
            };

            var forward = LocalizationCharsetExporter.BuildCharsets(json, groups);
            var reverse = LocalizationCharsetExporter.BuildCharsets(json, groups.Reverse().ToArray());

            Assert.That(forward["Combined"], Is.EqualTo(" !ABDJZ\U00020000"));
            Assert.That(reverse["Combined"], Is.EqualTo(forward["Combined"]));
            Assert.That(forward["Latin"], Is.EqualTo(" AD"));
            Assert.That(forward["Cyrillic"], Is.EqualTo("BZ\U00020000"));
        }

        [Test]
        public void BuildCharsetsSubtractsAfterIncludingGroups()
        {
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Combined", requiredCharacters = "C", includeGroups = "Source", subtractGroup = "Mask" },
                new LocalizationCharsetGroup { name = "Source", requiredCharacters = "AB\U00020000", subtractGroup = "Base" },
                new LocalizationCharsetGroup { name = "Base", requiredCharacters = "B\U00020000" },
                new LocalizationCharsetGroup { name = "Mask", requiredCharacters = "C\U00020000" }
            };

            var charsets = LocalizationCharsetExporter.BuildCharsets("{\"Meta\":{},\"localization\":{}}", groups);

            Assert.That(charsets["Combined"], Is.EqualTo("AB"));
            Assert.That(charsets["Source"], Is.EqualTo("A"));
        }

        [TestCase("Unknown")]
        [TestCase("Combined")]
        public void BuildCharsetsRejectsMissingOrSelfInclusion(string includeGroups)
        {
            var groups = new[] { new LocalizationCharsetGroup { name = "Combined", includeGroups = includeGroups } };

            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.BuildCharsets("{\"Meta\":{},\"localization\":{}}", groups));
        }

        [TestCase("Leaf")]
        [TestCase("Combined")]
        public void BuildCharsetsRejectsInclusionChainsAndCycles(string sourceIncludes)
        {
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Combined", includeGroups = "Source" },
                new LocalizationCharsetGroup { name = "Source", includeGroups = sourceIncludes },
                new LocalizationCharsetGroup { name = "Leaf" }
            };

            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.BuildCharsets("{\"Meta\":{},\"localization\":{}}", groups));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" , , ")]
        public void BuildCharsetsEmptyInclusionPreservesExistingExtraction(string includeGroups)
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"en\":\"A\"}}}";
            var groups = new[] { new LocalizationCharsetGroup { name = "Group", languageCodes = "en", requiredCharacters = "!", includeGroups = includeGroups } };

            Assert.That(LocalizationCharsetExporter.BuildCharsets(json, groups)["Group"], Is.EqualTo(" !A"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BuildCharsetsInclusionStillRejectsDuplicateLanguageOwnersOrDefaultGroups(bool duplicateDefaults)
        {
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Combined", languageCodes = duplicateDefaults ? "ja" : "ru", includeUnassignedLanguages = duplicateDefaults, includeGroups = "Source" },
                new LocalizationCharsetGroup { name = "Source", languageCodes = "ru", includeUnassignedLanguages = duplicateDefaults }
            };

            Assert.Throws<ArgumentException>(() => LocalizationCharsetExporter.BuildCharsets("{\"Meta\":{},\"localization\":{}}", groups));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LoadGroupsReadsOptionalInclusionFromJson(bool includeField)
        {
            var path = Path.Combine(Path.GetTempPath(), $"localization-charsets-{Guid.NewGuid():N}.json");
            var field = includeField ? ",\"includeGroups\":\"Base\"" : "";
            try
            {
                File.WriteAllText(path, "{\"groups\":[{\"name\":\"Combined\",\"requiredCharacters\":\"!\"" + field + "},{\"name\":\"Base\",\"requiredCharacters\":\"A\"}]}");
                var groups = LocalizationCharsetExporter.LoadGroups(path);

                Assert.That(groups[0].includeGroups ?? "", Is.EqualTo(includeField ? "Base" : ""));
                Assert.That(LocalizationCharsetExporter.BuildCharsets("{\"Meta\":{},\"localization\":{}}", groups)["Combined"], Is.EqualTo(includeField ? " !A" : " !"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void AddUpperCaseFormsAddsPairsOfLowerCaseLettersAndKeepsEverythingElse()
        {
            var result = LocalizationCharsetBuilder.AddUpperCaseForms(" 1a\u0451\u044A\u00E2\u011F\u00DF\u4E2D");

            Assert.That(result, Is.EqualTo(LocalizationCharsetBuilder.ToText(LocalizationCharsetBuilder.GetCodePoints(" 1Aa\u00C2\u00E2\u011E\u011F\u00DF\u0401\u042A\u0451\u044A\u4E2D"))));
        }

        [Test]
        public void AddUpperCaseFormsAddsTurkishDottedAndDotlessPairs()
        {
            Assert.That(LocalizationCharsetBuilder.GetCodePoints(LocalizationCharsetBuilder.AddUpperCaseForms("i")), Is.EquivalentTo(new uint[] { 'I', 'i', 0x130 }));
            Assert.That(LocalizationCharsetBuilder.GetCodePoints(LocalizationCharsetBuilder.AddUpperCaseForms("\u0131")), Is.EquivalentTo(new uint[] { 'I', 0x131 }));
        }

        [TestCase("tr-TR")]
        [TestCase("en-US")]
        [TestCase("ru-RU")]
        public void AddUpperCaseFormsDoesNotDependOnTheCultureOfTheMachine(string culture)
        {
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
                Assert.That(LocalizationCharsetBuilder.GetCodePoints(LocalizationCharsetBuilder.AddUpperCaseForms("i")), Is.EquivalentTo(new uint[] { 'I', 'i', 0x130 }));
                Assert.That(LocalizationCharsetBuilder.GetCodePoints(LocalizationCharsetBuilder.AddUpperCaseForms("\u0131")), Is.EquivalentTo(new uint[] { 'I', 0x131 }));
                Assert.That(LocalizationCharsetBuilder.GetCodePoints(LocalizationCharsetBuilder.AddUpperCaseForms("\u0451")), Is.EquivalentTo(new uint[] { 0x401, 0x451 }));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = previous;
            }
        }

        [Test]
        public void BuildCharsetsAddsUpperCaseFormsOnlyToGroupsThatAskForThem()
        {
            const string json = "{\"Meta\":{},\"localization\":{\"key\":{\"ru\":\"\\u0451\",\"tr\":\"\\u00E2i\",\"ja\":\"\\u00E4\"}}}";
            var groups = new[]
            {
                new LocalizationCharsetGroup { name = "Latin", languageCodes = "tr", requiredCharacters = "", addUpperCaseForms = true },
                new LocalizationCharsetGroup { name = "Cyrillic", languageCodes = "ru", requiredCharacters = "", subtractGroup = "Latin", addUpperCaseForms = true },
                new LocalizationCharsetGroup { name = "Combined", languageCodes = "", requiredCharacters = "", includeGroups = "Latin, Cyrillic", addUpperCaseForms = true },
                new LocalizationCharsetGroup { name = "Plain", languageCodes = "ja", requiredCharacters = "", subtractGroup = "Latin" }
            };

            var charsets = LocalizationCharsetExporter.BuildCharsets(json, groups);

            Assert.That(charsets["Latin"], Is.EqualTo(LocalizationCharsetBuilder.ToText(new uint[] { 32, 'I', 'i', 0x130, 0xC2, 0xE2 })));
            Assert.That(charsets["Cyrillic"], Is.EqualTo(LocalizationCharsetBuilder.ToText(new uint[] { 0x401, 0x451 })));
            Assert.That(LocalizationCharsetBuilder.GetCodePoints(charsets["Combined"]), Is.EquivalentTo(new uint[] { 32, 'I', 'i', 0x130, 0xC2, 0xE2, 0x401, 0x451 }));
            Assert.That(charsets["Plain"], Is.EqualTo("\u00E4"));
        }
    }
}
