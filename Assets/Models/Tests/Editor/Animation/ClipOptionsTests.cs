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
        [TestCase("walk=loop=blend", "not 'clip=flag,key:value'")]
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

        [TestCase("walk=from:40", 40f, null, null)]
        [TestCase("walk=to:88", null, 88f, null)]
        [TestCase("walk=speed:1.5", null, null, 1.5f)]
        [TestCase("walk= speed : 0.5 , to:88.5, from:0 ", 0f, 88.5f, 0.5f)]
        public void TryParse_Values_ReadsThem(string text, float? firstFrame, float? lastFrame, float? speed)
        {
            ClipOptions options = Parse(text);

            AssertValues(options, "walk", firstFrame, lastFrame, speed);
            AssertFlags(options, "walk", ClipFlags.None);
        }

        [Test]
        public void TryParse_ValuesMixedWithFlags_ReadsBoth()
        {
            ClipOptions options = Parse("idle=loop|slash=from:40,loop,to:88,inPlace,speed:1.5|a:b=from:2");

            AssertFlags(options, "slash", ClipFlags.Loop | ClipFlags.InPlace);
            AssertValues(options, "slash", 40f, 88f, 1.5f);
            AssertValues(options, "idle", null, null, null);
            AssertValues(options, "a:b", 2f, null, null);
        }

        [TestCase("walk=start:1", "unknown key 'start'")]
        [TestCase("walk=From:1", "unknown key 'From'")]
        [TestCase("walk=from:one", "'from' is not a finite number")]
        [TestCase("walk=to:", "'to' is not a finite number")]
        [TestCase("walk=speed:NaN", "'speed' is not a finite number")]
        [TestCase("walk=to:Infinity", "'to' is not a finite number")]
        [TestCase("walk=speed:1e99", "'speed' is not a finite number")]
        [TestCase("walk=from:1,from:2", "the key 'from' is given twice")]
        [TestCase("walk=from:-1", "'from' may not be below 0")]
        [TestCase("walk=from:5,to:5", "'to' has to be above 'from'")]
        [TestCase("walk=to:4,from:5", "'to' has to be above 'from'")]
        [TestCase("walk=speed:0", "'speed' has to be above 0")]
        [TestCase("walk=speed:-1", "'speed' has to be above 0")]
        public void TryParse_BadValue_FailsNamingTheEntry(string text, string expectedError)
        {
            bool isParsed = ClipOptions.TryParse(text, out ClipOptions options, out string error);

            Assert.That(isParsed, Is.False);
            Assert.That(options, Is.Null);
            Assert.That(error, Does.Contain(expectedError).And.Contain($"'{text}'"));
        }

        [TestCase("run")]
        [TestCase("idle")]
        [TestCase(null)]
        public void TryGetValues_NoValue_ReturnsFalse(string clipName)
        {
            AssertValues(Parse("walk=from:1,to:2,speed:3|idle"), clipName, null, null, null);
        }

        [Test]
        public void SetFramesAndSetSpeed_ClipNotListed_ListsItWithoutFlags()
        {
            var options = new ClipOptions();

            options.SetFrames("walk", 2f, 20f);
            options.SetSpeed("idle", 2f);

            Assert.That(options.ClipNames, Is.EqualTo(new[] { "walk", "idle" }));
            AssertFlags(options, "walk", ClipFlags.None);
            AssertFlags(options, "idle", ClipFlags.None);
            AssertValues(options, "walk", 2f, 20f, null);
            AssertValues(options, "idle", null, null, 2f);
        }

        [Test]
        public void SetFramesAndSetSpeed_Null_TakesTheValueAway()
        {
            ClipOptions options = Parse("walk=loop,from:2,to:20,speed:3");

            options.SetFrames("walk", null, 10f);
            AssertValues(options, "walk", null, 10f, 3f);
            options.SetFrames("walk", null, null);
            options.SetSpeed("walk", null);

            AssertValues(options, "walk", null, null, null);
            Assert.That(options.ToText(), Is.EqualTo("walk=loop"));
        }

        [Test]
        public void SetFrames_NullForAClipNotListed_DoesNotListIt()
        {
            var options = new ClipOptions();

            options.SetFrames("walk", null, null);

            Assert.That(options.ClipNames, Is.Empty);
            Assert.That(options.ToText(), Is.Empty);
        }

        [Test]
        public void SetSpeed_NullForAClipNotListed_DoesNotListIt()
        {
            var options = new ClipOptions();

            options.SetSpeed("walk", null);

            Assert.That(options.ClipNames, Is.Empty);
            Assert.That(options.ToText(), Is.Empty);
        }

        [Test]
        public void Set_ClipWithValues_KeepsThem()
        {
            ClipOptions options = Parse("walk=loop,from:2,to:20,speed:3");

            options.Set("walk", ClipFlags.Blend);

            AssertFlags(options, "walk", ClipFlags.Blend);
            AssertValues(options, "walk", 2f, 20f, 3f);
        }

        [TestCase(-1f, null)]
        [TestCase(5f, 5f)]
        [TestCase(5f, 4f)]
        [TestCase(float.NaN, null)]
        [TestCase(null, float.PositiveInfinity)]
        public void SetFrames_BadFrames_ThrowsAndChangesNothing(float? firstFrame, float? lastFrame)
        {
            var options = new ClipOptions();

            Assert.Throws<ArgumentException>(() => options.SetFrames("walk", firstFrame, lastFrame));

            Assert.That(options.ClipNames, Is.Empty);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void SetSpeed_BadSpeed_ThrowsAndChangesNothing(float speed)
        {
            var options = new ClipOptions();

            Assert.Throws<ArgumentException>(() => options.SetSpeed("walk", speed));

            Assert.That(options.ClipNames, Is.Empty);
        }

        [Test]
        public void SetFramesAndSetSpeed_BadName_Throws()
        {
            var options = new ClipOptions();

            Assert.Throws<ArgumentException>(() => options.SetFrames("a|b", 1f, 2f));
            Assert.Throws<ArgumentException>(() => options.SetSpeed("a=b", 1f));
            Assert.Throws<ArgumentNullException>(() => options.SetFrames(null, 1f, 2f));
            Assert.Throws<ArgumentNullException>(() => options.SetSpeed(null, 1f));
        }

        [Test]
        public void ToText_Values_ComeAfterTheFlagsAndParseAgain()
        {
            ClipOptions options = Parse("slash=speed:1.5,to:88,blend,from:40.25,loop|idle=speed:0.1|walk=to:12");

            string text = options.ToText();
            ClipOptions parsedAgain = Parse(text);

            Assert.That(text,
                Is.EqualTo("slash=loop,blend,from:40.25,to:88,speed:1.5|idle=speed:0.1|walk=to:12"));
            Assert.That(parsedAgain.ToText(), Is.EqualTo(text));
            AssertValues(parsedAgain, "slash", 40.25f, 88f, 1.5f);
            AssertValues(parsedAgain, "idle", null, null, 0.1f);
            AssertValues(parsedAgain, "walk", null, 12f, null);
        }

        private static void AssertValues(ClipOptions options, string clipName, float? firstFrame, float? lastFrame,
            float? speed)
        {
            Assert.That(options.TryGetFirstFrame(clipName, out float first) ? first : (float?)null,
                Is.EqualTo(firstFrame), "from");
            Assert.That(options.TryGetLastFrame(clipName, out float last) ? last : (float?)null,
                Is.EqualTo(lastFrame), "to");
            Assert.That(options.TryGetSpeed(clipName, out float found) ? found : (float?)null,
                Is.EqualTo(speed), "speed");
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
