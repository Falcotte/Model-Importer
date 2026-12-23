using System.Globalization;
using NUnit.Framework;

namespace AngryKoala.Models.Tests
{
    public sealed class OutlineBakeSettingsTests
    {
        private const string _defaultText = "width=0.008;thickness=0.6;clearance=0.4;floor=0.15;smooth=2";

        private CultureInfo _previousCulture;

        [SetUp]
        public void SetUp()
        {
            _previousCulture = CultureInfo.CurrentCulture;
        }

        [TearDown]
        public void TearDown()
        {
            CultureInfo.CurrentCulture = _previousCulture;
        }

        [TestCase(null)]
        [TestCase("")]
        public void TryParse_NoText_GivesDefaults(string text)
        {
            OutlineBakeSettings settings = Parse(text);

            Assert.That(settings.ReferenceWidth, Is.EqualTo(0.008f));
            Assert.That(settings.ThicknessFactor, Is.EqualTo(0.6f));
            Assert.That(settings.ClearanceFactor, Is.EqualTo(0.4f));
            Assert.That(settings.SmallestScale, Is.EqualTo(0.15f));
            Assert.That(settings.SmoothingPasses, Is.EqualTo(2));
        }

        [Test]
        public void TryParse_EveryKey_ReadsTheValues()
        {
            OutlineBakeSettings settings = Parse("width=0.01;thickness=0.5;clearance=0.3;floor=0;smooth=16");

            Assert.That(settings.ReferenceWidth, Is.EqualTo(0.01f));
            Assert.That(settings.ThicknessFactor, Is.EqualTo(0.5f));
            Assert.That(settings.ClearanceFactor, Is.EqualTo(0.3f));
            Assert.That(settings.SmallestScale, Is.Zero);
            Assert.That(settings.SmoothingPasses, Is.EqualTo(16));
        }

        [TestCase("width", "not of the form key=value")]
        [TestCase("width=1;width=2", "given twice")]
        [TestCase("colour=1", "unknown key 'colour'")]
        [TestCase("width=0", "width must be a number above 0")]
        [TestCase("width=wide", "width must be a number above 0")]
        [TestCase("thickness=0", "thickness must be a number above 0")]
        [TestCase("clearance=-1", "clearance must be a number above 0")]
        [TestCase("floor=-0.1", "floor must be a number from 0 to 1")]
        [TestCase("floor=1.1", "floor must be a number from 0 to 1")]
        [TestCase("smooth=-1", "smooth must be a whole number from 0 to 16")]
        [TestCase("smooth=17", "smooth must be a whole number from 0 to 16")]
        [TestCase("smooth=1.5", "smooth must be a whole number from 0 to 16")]
        public void TryParse_BadText_FailsWithReason(string text, string expectedError)
        {
            bool isParsed = OutlineBakeSettings.TryParse(text, out OutlineBakeSettings settings, out string error);

            Assert.That(isParsed, Is.False);
            Assert.That(settings, Is.Null);
            Assert.That(error, Does.Contain(expectedError));
        }

        [Test]
        public void ToText_Defaults_WritesEveryKey()
        {
            Assert.That(new OutlineBakeSettings().ToText(), Is.EqualTo(_defaultText));
        }

        [Test]
        public void ToText_ParsedAgain_GivesEqualValues()
        {
            var settings = new OutlineBakeSettings
            {
                ReferenceWidth = 0.0123456f,
                ThicknessFactor = 0.7f,
                ClearanceFactor = 0.3333333f,
                SmallestScale = 1f,
                SmoothingPasses = 0
            };

            OutlineBakeSettings parsed = Parse(settings.ToText());

            Assert.That(parsed.ReferenceWidth, Is.EqualTo(settings.ReferenceWidth));
            Assert.That(parsed.ThicknessFactor, Is.EqualTo(settings.ThicknessFactor));
            Assert.That(parsed.ClearanceFactor, Is.EqualTo(settings.ClearanceFactor));
            Assert.That(parsed.SmallestScale, Is.EqualTo(settings.SmallestScale));
            Assert.That(parsed.SmoothingPasses, Is.EqualTo(settings.SmoothingPasses));
        }

        [Test]
        public void TryParse_CultureWithDecimalComma_ReadsAndWritesWithDot()
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            OutlineBakeSettings settings = Parse(_defaultText);

            Assert.That(settings.ReferenceWidth, Is.EqualTo(0.008f));
            Assert.That(settings.ToText(), Is.EqualTo(_defaultText));
        }

        private static OutlineBakeSettings Parse(string text)
        {
            bool isParsed = OutlineBakeSettings.TryParse(text, out OutlineBakeSettings settings, out string error);

            Assert.That(isParsed, Is.True, error);
            return settings;
        }
    }
}
