using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace AngryKoala.Models.Tests
{
    public sealed class KeyValueTextTests
    {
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

        [Test]
        public void TryParse_SeveralEntries_ReturnsTrimmedPairsInOrder()
        {
            bool isParsed = KeyValueText.TryParse(" kind = prop ; look=cel;", out var entries, out string error);

            Assert.That(isParsed, Is.True);
            Assert.That(error, Is.Null);
            Assert.That(entries, Is.EqualTo(new[]
            {
                new KeyValuePair<string, string>("kind", "prop"),
                new KeyValuePair<string, string>("look", "cel")
            }));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ; ;")]
        public void TryParse_NoEntries_ReturnsEmptyList(string text)
        {
            bool isParsed = KeyValueText.TryParse(text, out var entries, out string error);

            Assert.That(isParsed, Is.True);
            Assert.That(error, Is.Null);
            Assert.That(entries, Is.Empty);
        }

        [Test]
        public void TryParse_ValueWithEqualsSign_SplitsOnTheFirstOne()
        {
            KeyValueText.TryParse("baseColor=Assets/a=b.png", out var entries, out _);

            Assert.That(entries[0].Value, Is.EqualTo("Assets/a=b.png"));
        }

        [TestCase("kind", "not of the form key=value")]
        [TestCase("=prop", "has no key")]
        [TestCase("kind=prop;kind=character", "given twice")]
        public void TryParse_BadEntry_FailsWithReason(string text, string expectedError)
        {
            bool isParsed = KeyValueText.TryParse(text, out var entries, out string error);

            Assert.That(isParsed, Is.False);
            Assert.That(entries, Is.Null);
            Assert.That(error, Does.Contain(expectedError));
        }

        [TestCase("0.008", 0.008f)]
        [TestCase("-2", -2f)]
        [TestCase("1e-3", 0.001f)]
        public void TryParseNumber_Number_ReturnsValue(string text, float expected)
        {
            bool isParsed = KeyValueText.TryParseNumber(text, out float value);

            Assert.That(isParsed, Is.True);
            Assert.That(value, Is.EqualTo(expected));
        }

        [TestCase("")]
        [TestCase("one")]
        [TestCase("0,5")]
        [TestCase("NaN")]
        [TestCase("Infinity")]
        [TestCase("-Infinity")]
        public void TryParseNumber_NotAFiniteNumber_ReturnsFalse(string text)
        {
            Assert.That(KeyValueText.TryParseNumber(text, out _), Is.False);
        }

        [Test]
        public void TryParseNumber_CultureWithDecimalComma_ReadsAndWritesWithDot()
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            bool isParsed = KeyValueText.TryParseNumber("0.008", out float value);

            Assert.That(isParsed, Is.True);
            Assert.That(value, Is.EqualTo(0.008f));
            Assert.That(KeyValueText.FormatNumber(value), Is.EqualTo("0.008"));
        }
    }
}
