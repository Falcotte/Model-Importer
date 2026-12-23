using System;
using NUnit.Framework;

namespace AngryKoala.Models.Tests
{
    public sealed class ImporterUserDataTests
    {
        [TestCase(null)]
        [TestCase("")]
        [TestCase("someone else's text")]
        [TestCase("[AngryKoala.Models.Setup:kind=prop]")]
        [TestCase("[AngryKoala.Models.Outline:width=1")]
        public void TryGet_NoPartOfThatKey_ReturnsFalse(string userData)
        {
            bool isFound = ImporterUserData.TryGet(userData, "Outline", out string text);

            Assert.That(isFound, Is.False);
            Assert.That(text, Is.Null);
        }

        [TestCase(null)]
        [TestCase("")]
        public void Set_EmptyUserData_ReturnsThePartAlone(string userData)
        {
            string result = ImporterUserData.Set(userData, "Outline", "width=0.008");

            Assert.That(result, Is.EqualTo("[AngryKoala.Models.Outline:width=0.008]"));
        }

        [Test]
        public void Set_OtherTextPresent_AppendsAndRemoveRestoresIt()
        {
            string result = ImporterUserData.Set("other text", "Outline", "width=1");

            Assert.That(result, Is.EqualTo("other text[AngryKoala.Models.Outline:width=1]"));
            Assert.That(ImporterUserData.Remove(result, "Outline"), Is.EqualTo("other text"));
        }

        [Test]
        public void Set_PartWithTextAround_ReplacesItInPlace()
        {
            string userData = "before[AngryKoala.Models.Outline:width=1]after";

            string result = ImporterUserData.Set(userData, "Outline", "width=2");

            Assert.That(result, Is.EqualTo("before[AngryKoala.Models.Outline:width=2]after"));
        }

        [Test]
        public void Remove_PartWithTextAround_KeepsTheText()
        {
            string userData = "before[AngryKoala.Models.Outline:width=1]after";

            string result = ImporterUserData.Remove(userData, "Outline");

            Assert.That(result, Is.EqualTo("beforeafter"));
        }

        [Test]
        public void Remove_NoPart_ReturnsUserDataUnchanged()
        {
            Assert.That(ImporterUserData.Remove("other text", "Outline"), Is.EqualTo("other text"));
        }

        [Test]
        public void Set_TwoKeys_KeepsBothSideBySide()
        {
            string userData = ImporterUserData.Set(string.Empty, "Outline", "width=1");
            userData = ImporterUserData.Set(userData, "Setup", "kind=prop");
            userData = ImporterUserData.Set(userData, "Outline", "width=2");

            Assert.That(userData,
                Is.EqualTo("[AngryKoala.Models.Outline:width=2][AngryKoala.Models.Setup:kind=prop]"));
            Assert.That(ImporterUserData.TryGet(userData, "Outline", out string outline), Is.True);
            Assert.That(outline, Is.EqualTo("width=2"));
            Assert.That(ImporterUserData.TryGet(userData, "Setup", out string setup), Is.True);
            Assert.That(setup, Is.EqualTo("kind=prop"));
            Assert.That(ImporterUserData.Remove(userData, "Outline"),
                Is.EqualTo("[AngryKoala.Models.Setup:kind=prop]"));
        }

        [Test]
        public void Set_UnclosedPartBefore_AddsAPartThatCanBeRead()
        {
            string userData = ImporterUserData.Set("[AngryKoala.Models.Outline:broken", "Outline", "width=1");

            Assert.That(ImporterUserData.TryGet(userData, "Outline", out string text), Is.True);
            Assert.That(text, Is.EqualTo("width=1"));
        }

        [TestCase("a[b")]
        [TestCase("a]b")]
        public void Set_TextWithBracket_Throws(string text)
        {
            ArgumentException exception =
                Assert.Throws<ArgumentException>(() => ImporterUserData.Set(string.Empty, "Outline", text));

            Assert.That(exception.Message, Does.Contain("may not hold"));
        }
    }
}
