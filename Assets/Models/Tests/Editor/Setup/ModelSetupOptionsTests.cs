using System.Globalization;
using NUnit.Framework;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelSetupOptionsTests
    {
        private const string _required = "kind=prop;look=cel";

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
        public void TryParse_OnlyKindAndLook_GivesDefaults()
        {
            ModelSetupOptions options = Parse("kind=prop;look=lit");

            Assert.That(options.Kind, Is.EqualTo(ModelKind.Prop));
            Assert.That(options.Look, Is.EqualTo(ModelLook.Lit));
            Assert.That(options.Size, Is.Zero);
            Assert.That(options.SizeAxis, Is.EqualTo(SizeAxis.Height));
            Assert.That(options.Pivot, Is.EqualTo(ModelPivot.Keep));
            Assert.That(options.PivotPoint, Is.EqualTo(Vector3.zero));
            Assert.That(options.OutlineWidth, Is.EqualTo(ModelSetupOptions.DefaultOutlineWidth));
            Assert.That(options.BaseColorPath, Is.Null);
            Assert.That(options.PrefabPath, Is.Null);
        }

        [Test]
        public void TryParse_EveryKey_ReadsTheValues()
        {
            ModelSetupOptions options = Parse("kind=character;look=cel;size=1.8;sizeAxis=largest;pivot=1,-2,0.5;" +
                                              "outlineWidth=0;baseColor=Assets/Flat.png;prefab=Assets/Hero.prefab");

            Assert.That(options.Kind, Is.EqualTo(ModelKind.Character));
            Assert.That(options.Look, Is.EqualTo(ModelLook.Cel));
            Assert.That(options.Size, Is.EqualTo(1.8f));
            Assert.That(options.SizeAxis, Is.EqualTo(SizeAxis.Largest));
            Assert.That(options.Pivot, Is.EqualTo(ModelPivot.Custom));
            Assert.That(options.PivotPoint, Is.EqualTo(new Vector3(1f, -2f, 0.5f)));
            Assert.That(options.OutlineWidth, Is.Zero);
            Assert.That(options.BaseColorPath, Is.EqualTo("Assets/Flat.png"));
            Assert.That(options.PrefabPath, Is.EqualTo("Assets/Hero.prefab"));
        }

        [TestCase("height", SizeAxis.Height)]
        [TestCase("width", SizeAxis.Width)]
        [TestCase("depth", SizeAxis.Depth)]
        [TestCase("largest", SizeAxis.Largest)]
        public void TryParse_SizeAxis_ReadsTheAxis(string value, SizeAxis expected)
        {
            ModelSetupOptions options = Parse($"{_required};size=1;sizeAxis={value}");

            Assert.That(options.SizeAxis, Is.EqualTo(expected));
        }

        [TestCase("bottom", ModelPivot.Bottom)]
        [TestCase("centre", ModelPivot.Centre)]
        [TestCase("center", ModelPivot.Centre)]
        [TestCase("top", ModelPivot.Top)]
        [TestCase("0,0,0", ModelPivot.Custom)]
        public void TryParse_Pivot_ReadsThePivot(string value, ModelPivot expected)
        {
            ModelSetupOptions options = Parse($"{_required};pivot={value}");

            Assert.That(options.Pivot, Is.EqualTo(expected));
        }

        [TestCase(null, "kind is missing")]
        [TestCase("", "kind is missing")]
        [TestCase("look=cel", "kind is missing")]
        [TestCase("kind=prop", "look is missing: give look=lit or look=cel")]
        [TestCase("kind", "not of the form key=value")]
        [TestCase("kind=prop;kind=prop;look=lit", "given twice")]
        [TestCase("kind=prop;look=lit;colour=red", "unknown key 'colour'")]
        [TestCase("kind=1;look=lit", "kind must be prop or character")]
        [TestCase("kind=prop;look=toon", "look must be lit or cel")]
        [TestCase("kind=prop;look=lit;size=0", "size must be a number above 0")]
        [TestCase("kind=prop;look=lit;size=-1", "size must be a number above 0")]
        [TestCase("kind=prop;look=lit;size=big", "size must be a number above 0")]
        [TestCase("kind=prop;look=lit;size=NaN", "size must be a number above 0")]
        [TestCase("kind=prop;look=lit;sizeAxis=height", "sizeAxis is given without size")]
        [TestCase("kind=prop;look=lit;size=1;sizeAxis=tall", "sizeAxis must be")]
        [TestCase("kind=prop;look=lit;pivot=left", "pivot must be")]
        [TestCase("kind=prop;look=lit;pivot=1,2", "pivot must be")]
        [TestCase("kind=prop;look=lit;pivot=1,2,z", "pivot must be")]
        [TestCase("kind=prop;look=lit;outlineWidth=0.008", "outlineWidth is only for look=cel")]
        [TestCase("outlineWidth=0.008;kind=prop;look=lit", "outlineWidth is only for look=cel")]
        [TestCase("kind=prop;look=cel;outlineWidth=-1", "outlineWidth must be a number of 0 or above")]
        [TestCase("kind=prop;look=cel;baseColor=", "baseColor is empty")]
        [TestCase("kind=prop;look=cel;prefab=", "prefab is empty")]
        [TestCase("kind=prop;look=cel;prefab=Assets/Hero.fbx", "prefab must end in .prefab")]
        [TestCase("kind=prop;look=cel;baseColor=Assets/[a].png", "baseColor may not hold")]
        public void TryParse_BadText_FailsWithReason(string text, string expectedError)
        {
            bool isParsed = ModelSetupOptions.TryParse(text, out ModelSetupOptions options, out string error);

            Assert.That(isParsed, Is.False);
            Assert.That(options, Is.Null);
            Assert.That(error, Does.Contain(expectedError));
        }

        [Test]
        public void TryValidate_NewOptions_Succeeds()
        {
            bool isValid = new ModelSetupOptions().TryValidate(out string error);

            Assert.That(isValid, Is.True);
            Assert.That(error, Is.Null);
        }

        [Test]
        public void TryValidate_BrokenRule_FailsWithReason()
        {
            AssertInvalid(new ModelSetupOptions { Kind = (ModelKind)7 }, "kind has the unknown value");
            AssertInvalid(new ModelSetupOptions { Look = (ModelLook)7 }, "look has the unknown value");
            AssertInvalid(new ModelSetupOptions { SizeAxis = (SizeAxis)7 }, "sizeAxis has the unknown value");
            AssertInvalid(new ModelSetupOptions { Pivot = (ModelPivot)7 }, "pivot has the unknown value");
            AssertInvalid(new ModelSetupOptions { Size = -1f }, "size must be");
            AssertInvalid(new ModelSetupOptions { Size = float.PositiveInfinity }, "size must be");
            AssertInvalid(new ModelSetupOptions { SizeAxis = SizeAxis.Width }, "without size");
            AssertInvalid(
                new ModelSetupOptions { Pivot = ModelPivot.Custom, PivotPoint = new Vector3(float.NaN, 0f, 0f) },
                "pivot point");
            AssertInvalid(new ModelSetupOptions { Look = ModelLook.Cel, OutlineWidth = -0.1f }, "outlineWidth");
            AssertInvalid(new ModelSetupOptions { Look = ModelLook.Lit, OutlineWidth = 0.01f }, "only for look=cel");
            AssertInvalid(new ModelSetupOptions { BaseColorPath = "Assets/a;b.png" }, "baseColor may not hold");
            AssertInvalid(new ModelSetupOptions { PrefabPath = "Assets/[a].prefab" }, "prefab may not hold");
            AssertInvalid(new ModelSetupOptions { PrefabPath = " Assets/a.prefab" }, "start or end with a space");
            AssertInvalid(new ModelSetupOptions { PrefabPath = "Assets/a.asset" }, "must end in .prefab");
        }

        [Test]
        public void ToText_DefaultsBesidesKindAndLook_WritesOnlyKindAndLook()
        {
            var options = new ModelSetupOptions { Kind = ModelKind.Character, Look = ModelLook.Cel };

            Assert.That(options.ToText(), Is.EqualTo("kind=character;look=cel"));
        }

        [TestCase("kind=prop;look=lit")]
        [TestCase("kind=character;look=cel;size=1.7;sizeAxis=depth;pivot=bottom;outlineWidth=0.0123")]
        [TestCase("kind=prop;look=cel;pivot=centre;outlineWidth=0")]
        [TestCase("kind=prop;look=lit;size=3;sizeAxis=width;pivot=top")]
        [TestCase("kind=prop;look=lit;pivot=0.1,-0.2,0.3333333;baseColor=Assets/A b.png;prefab=Assets/C.prefab")]
        public void ToText_ParsedAgain_GivesEqualValues(string text)
        {
            ModelSetupOptions options = Parse(text);

            AssertEqual(Parse(options.ToText()), options);
        }

        [Test]
        public void TryParse_CultureWithDecimalComma_ReadsAndWritesWithDot()
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            ModelSetupOptions options = Parse($"{_required};size=0.008;pivot=0.5,0.25,0.008");

            Assert.That(options.Size, Is.EqualTo(0.008f));
            Assert.That(options.ToText(), Is.EqualTo($"{_required};size=0.008;pivot=0.5,0.25,0.008"));
        }

        private static ModelSetupOptions Parse(string text)
        {
            bool isParsed = ModelSetupOptions.TryParse(text, out ModelSetupOptions options, out string error);

            Assert.That(isParsed, Is.True, error);
            return options;
        }

        private static void AssertInvalid(ModelSetupOptions options, string expectedError)
        {
            bool isValid = options.TryValidate(out string error);

            Assert.That(isValid, Is.False, expectedError);
            Assert.That(error, Does.Contain(expectedError));
        }

        private static void AssertEqual(ModelSetupOptions actual, ModelSetupOptions expected)
        {
            Assert.That(actual.Kind, Is.EqualTo(expected.Kind));
            Assert.That(actual.Look, Is.EqualTo(expected.Look));
            Assert.That(actual.Size, Is.EqualTo(expected.Size));
            Assert.That(actual.SizeAxis, Is.EqualTo(expected.SizeAxis));
            Assert.That(actual.Pivot, Is.EqualTo(expected.Pivot));
            Assert.That(actual.PivotPoint.Equals(expected.PivotPoint), Is.True);
            Assert.That(actual.OutlineWidth, Is.EqualTo(expected.OutlineWidth));
            Assert.That(actual.BaseColorPath, Is.EqualTo(expected.BaseColorPath));
            Assert.That(actual.PrefabPath, Is.EqualTo(expected.PrefabPath));
        }
    }
}
