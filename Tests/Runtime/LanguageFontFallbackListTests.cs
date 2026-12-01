namespace MLoc.Tests
{
    using MLoc;
    using NUnit.Framework;

    public class LanguageFontFallbackListTests
    {
        [Test]
        public void SwitchingLanguagesPreservesStaticPriorityAndReplacesInjectedFonts()
        {
            var rebuilt = LanguageFontFallbackList.Rebuild(new[] { "Latin", "Cyrillic", "Japanese" }, new[] { "Japanese" }, new[] { "Korean" });

            Assert.That(rebuilt, Is.EqualTo(new[] { "Latin", "Cyrillic", "Korean" }));
        }

        [Test]
        public void LanguagesWithoutFallbacksRemoveOnlyPreviouslyInjectedFonts()
        {
            var rebuilt = LanguageFontFallbackList.Rebuild(new[] { "Latin", "Japanese", "Other" }, new[] { "Japanese" }, new string[0]);

            Assert.That(rebuilt, Is.EqualTo(new[] { "Latin", "Other" }));
        }

        [Test]
        public void NewFallbacksAreUniqueAndKeepConfiguredOrderAfterStaticFonts()
        {
            var rebuilt = LanguageFontFallbackList.Rebuild(new[] { "Latin", "Cyrillic" }, new string[0], new[] { "Japanese", "Latin", "Symbols", "Japanese" });

            Assert.That(rebuilt, Is.EqualTo(new[] { "Latin", "Cyrillic", "Japanese", "Symbols" }));
        }

        [Test]
        public void RebuildDoesNotMutateTheOriginalTable()
        {
            var original = new[] { "Latin", "Japanese" };
            LanguageFontFallbackList.Rebuild(original, new[] { "Japanese" }, new[] { "Korean" });

            Assert.That(original, Is.EqualTo(new[] { "Latin", "Japanese" }));
        }

        [Test]
        public void EqualLanguageFallbackSetsDoNotChangeTheTable()
        {
            var current = new[] { "Latin", "Japanese", "Symbols" };
            var changed = LanguageFontFallbackList.TryRebuild(current, new[] { "Japanese", "Symbols" }, new[] { "Symbols", "Japanese", "Japanese" }, out var rebuilt);

            Assert.That(changed, Is.False);
            Assert.That(rebuilt, Is.Null);
            Assert.That(current, Is.EqualTo(new[] { "Latin", "Japanese", "Symbols" }));
        }

        [Test]
        public void EmptyLanguageFallbackSetsDoNotChangeTheTable()
        {
            var changed = LanguageFontFallbackList.TryRebuild(new[] { "Latin", "Cyrillic" }, null, new string[0], out var rebuilt);

            Assert.That(changed, Is.False);
            Assert.That(rebuilt, Is.Null);
        }

        [Test]
        public void AlreadyStaticFallbackDoesNotChangeTheTable()
        {
            var changed = LanguageFontFallbackList.TryRebuild(new[] { "Latin", "Cyrillic" }, null, new[] { "Cyrillic" }, out var rebuilt);

            Assert.That(changed, Is.False);
            Assert.That(rebuilt, Is.Null);
        }

        [Test]
        public void ChangedLanguageFallbackSetReturnsTheReplacementTable()
        {
            var changed = LanguageFontFallbackList.TryRebuild(new[] { "Latin", "Japanese" }, new[] { "Japanese" }, new[] { "Korean" }, out var rebuilt);

            Assert.That(changed, Is.True);
            Assert.That(rebuilt, Is.EqualTo(new[] { "Latin", "Korean" }));
        }
    }
}
