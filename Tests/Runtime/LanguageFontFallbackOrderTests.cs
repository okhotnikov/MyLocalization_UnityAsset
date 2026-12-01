namespace MLoc.Tests
{
    using MLoc;
    using NUnit.Framework;

    public class LanguageFontFallbackOrderTests
    {
        [Test]
        public void SwitchingLanguagesKeepsStaticFontsThenActiveThenPreviouslyLoaded()
        {
            var current = new[] { "Latin", "Cyrillic", "Japanese", "Korean" };
            var previous = new[] { "Japanese", "Korean" };

            var changed = LanguageFontFallbackOrder.TryRebuild(current, previous, new[] { "Chinese" }, out var rebuilt);

            Assert.That(changed, Is.True);
            Assert.That(rebuilt, Is.EqualTo(new[] { "Latin", "Cyrillic", "Chinese", "Japanese", "Korean" }));
            Assert.That(current, Is.EqualTo(new[] { "Latin", "Cyrillic", "Japanese", "Korean" }));
            Assert.That(previous, Is.EqualTo(new[] { "Japanese", "Korean" }));
        }

        [Test]
        public void ReturningToLoadedLanguageChangesPriorityWithoutDroppingAnyFont()
        {
            var changed = LanguageFontFallbackOrder.TryRebuild(new[] { "Latin", "Chinese", "Japanese", "Korean" }, new[] { "Chinese", "Japanese", "Korean" }, new[] { "Japanese" }, out var rebuilt);

            Assert.That(changed, Is.True);
            Assert.That(rebuilt, Is.EqualTo(new[] { "Latin", "Japanese", "Chinese", "Korean" }));
        }

        [Test]
        public void ActiveAndPreviousFontsAreUniqueAndNeverDuplicateStaticFonts()
        {
            var changed = LanguageFontFallbackOrder.TryRebuild(new[] { "Latin", "Cyrillic", "Japanese", "Korean" }, new[] { "Japanese", "Korean", "Japanese", null }, new[] { "Korean", "Latin", "Symbols", "Symbols", null }, out var rebuilt);

            Assert.That(changed, Is.True);
            Assert.That(rebuilt, Is.EqualTo(new[] { "Latin", "Cyrillic", "Korean", "Symbols", "Japanese" }));
        }

        [Test]
        public void SelectingSameLanguageAgainDoesNotChangeTheTable()
        {
            var current = new[] { "Latin", "Japanese", "Chinese", "Korean" };
            var changed = LanguageFontFallbackOrder.TryRebuild(current, new[] { "Japanese", "Chinese", "Korean" }, new[] { "Japanese", "Japanese" }, out var rebuilt);

            Assert.That(changed, Is.False);
            Assert.That(rebuilt, Is.Null);
            Assert.That(current, Is.EqualTo(new[] { "Latin", "Japanese", "Chinese", "Korean" }));
        }

        [Test]
        public void LanguageWithoutFallbacksKeepsAllLoadedFontsAndDoesNotChangeOrder()
        {
            var changed = LanguageFontFallbackOrder.TryRebuild(new[] { "Latin", "Japanese", "Chinese" }, new[] { "Japanese", "Chinese" }, new string[0], out var rebuilt);

            Assert.That(changed, Is.False);
            Assert.That(rebuilt, Is.Null);
        }

        [Test]
        public void NoLanguageFontsAndNoHistoryDoNotChangeStaticTable()
        {
            var changed = LanguageFontFallbackOrder.TryRebuild(new[] { "Latin", "Cyrillic" }, null, null, out var rebuilt);

            Assert.That(changed, Is.False);
            Assert.That(rebuilt, Is.Null);
        }

        [Test]
        public void AlreadyStaticActiveFontDoesNotChangeTheTable()
        {
            var changed = LanguageFontFallbackOrder.TryRebuild(new[] { "Latin", "Cyrillic" }, null, new[] { "Cyrillic" }, out var rebuilt);

            Assert.That(changed, Is.False);
            Assert.That(rebuilt, Is.Null);
        }

        [Test]
        public void FirstLanguageAddsFontsToAnEmptyTableInConfiguredOrder()
        {
            var changed = LanguageFontFallbackOrder.TryRebuild(null, null, new[] { "Japanese", "Symbols" }, out var rebuilt);

            Assert.That(changed, Is.True);
            Assert.That(rebuilt, Is.EqualTo(new[] { "Japanese", "Symbols" }));
        }
    }
}
