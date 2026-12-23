using System;
using NUnit.Framework;

namespace AngryKoala.Models.Tests
{
    public sealed class ClipOptionsTests
    {
        [Test]
        public void TryParse_SeveralClips_ReadsNamesInOrderAndFlags()
        {
            ClipOptions options = Parse("walk=loop, inPlace ,blend,centred| idle = loop |jump");

            Assert.That(options.ClipNames, Is.EqualTo(new[] { "walk", "idle", "jump" }));
            AssertFlags(options, "walk",
                ClipFlags.Loop | ClipFlags.InPlace | ClipFlags.Blend | ClipFlags.Centred);
            AssertFlags(options, "idle", ClipFlags.Loop);
            AssertFlags(options, "jump", ClipFlags.None);
        }

        [Test]
        public void TryParse_AmericanSpelling_ReadsCentred()
        {
            AssertFlags(Parse("walk=centered"), "walk", ClipFlags.Centred);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" | ")]
        public void TryParse_NoText_ListsNoClip(string text)
        {
            Assert.That(Parse(text).ClipNames, Is.Empty);
        }

        [TestCase("walk=fast", "unknown flag 'fast'")]
        [TestCase("walk=Loop", "unknown flag 'Loop'")]
        [TestCase("=loop", "empty clip name")]
        [TestCase("walk|walk=loop", "'walk' is listed twice")]
        [TestCase("walk=loop=blend", "not 'clip=flag,flag'")]
        public void TryParse_BadText_FailsWithReason(string text, string expectedError)
        {
            bool isParsed = ClipOptions.TryParse(text, out ClipOptions options, out string error);

            Assert.That(isParsed, Is.False);
            Assert.That(options, Is.Null);
            Assert.That(error, Does.Contain(expectedError));
        }

        [TestCase("run")]
        [TestCase("Walk")]
        [TestCase(null)]
        public void TryGetFlags_ClipNotListed_ReturnsFalse(string clipName)
        {
            bool isListed = Parse("walk=loop").TryGetFlags(clipName, out ClipFlags flags);

            Assert.That(isListed, Is.False);
            Assert.That(flags, Is.EqualTo(ClipFlags.None));
        }

        [Test]
        public void Set_ListedClip_ReplacesFlagsAndKeepsItsPlace()
        {
            ClipOptions options = Parse("walk=loop|idle");

            options.Set("walk", ClipFlags.Blend);
            options.Set("jump", ClipFlags.None);

            Assert.That(options.ClipNames, Is.EqualTo(new[] { "walk", "idle", "jump" }));
            AssertFlags(options, "walk", ClipFlags.Blend);
        }

        [TestCase("")]
        [TestCase(" walk")]
        [TestCase("a|b")]
        [TestCase("a=b")]
        public void Set_NameTheTextCannotHold_Throws(string clipName)
        {
            ArgumentException exception =
                Assert.Throws<ArgumentException>(() => new ClipOptions().Set(clipName, ClipFlags.None));

            Assert.That(exception.Message, Does.Contain("a clip name may not"));
        }

        [Test]
        public void Set_NullName_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new ClipOptions().Set(null, ClipFlags.None));
        }

        [Test]
        public void ToText_ParsedAgain_GivesEqualValues()
        {
            ClipOptions options = Parse("walk=centered,blend,inPlace,loop|idle|Attack 1=loop");

            string text = options.ToText();
            ClipOptions parsedAgain = Parse(text);

            Assert.That(text, Is.EqualTo("walk=loop,inPlace,blend,centred|idle|Attack 1=loop"));
            Assert.That(parsedAgain.ClipNames, Is.EqualTo(options.ClipNames));
            foreach (string clipName in options.ClipNames)
            {
                options.TryGetFlags(clipName, out ClipFlags flags);
                AssertFlags(parsedAgain, clipName, flags);
            }
        }

        private static ClipOptions Parse(string text)
        {
            bool isParsed = ClipOptions.TryParse(text, out ClipOptions options, out string error);

            Assert.That(isParsed, Is.True, error);
            return options;
        }

        private static void AssertFlags(ClipOptions options, string clipName, ClipFlags expected)
        {
            Assert.That(options.TryGetFlags(clipName, out ClipFlags flags), Is.True, clipName);
            Assert.That(flags, Is.EqualTo(expected), clipName);
        }
    }
}
