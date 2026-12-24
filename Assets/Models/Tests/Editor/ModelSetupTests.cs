using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelSetupTests
    {
        private TestAssets _testAssets;
        private bool _wasSceneDirty;

        private const float _tolerance = 0.001f;
        private const float _widthTolerance = 0.0001f;
        private const string _setupKey = "Setup";

        private static readonly string[] _lineStarts =
        {
            "model: ", "import: ", "size: ", "meshes: ", "vertices: ", "triangles: ", "bones: ", "material slots: ",
            "textures: ", "material: ", "outline: ", "avatar: ", "pivot: ", "prefab: "
        };

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _wasSceneDirty = SceneManager.GetActiveScene().isDirty;
        }

        [TearDown]
        public void TearDown()
        {
            _testAssets.Dispose();
            TestAssets.AssertNoneLeft();
            Assert.That(SceneManager.GetActiveScene().isDirty, Is.EqualTo(_wasSceneDirty));
        }

        [Test]
        public void SetUp_LitProp_MakesMaterialAndPrefabAndReportsThem()
        {
            string path = _testAssets.Copy("Crate.fbx");

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=lit");

            string materialPath = $"{_testAssets.Folder}/Crate.mat";
            string prefabPath = $"{_testAssets.Folder}/Crate.prefab";
            Assert.That(LoadMaterial(materialPath).shader.name, Is.EqualTo(ModelShaders.LitName));
            Assert.That(Load(prefabPath), Is.Not.Null);

            ModelImporter importer = GetImporter(path);
            Assert.That(importer.materialImportMode, Is.EqualTo(ModelImporterMaterialImportMode.None));
            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.None));
            Assert.That(importer.importCameras || importer.importLights || importer.importVisibility, Is.False);
            Assert.That(ImporterUserData.TryGet(importer.userData, _setupKey, out string setupText), Is.True);
            Assert.That(setupText, Is.EqualTo("kind=prop;look=lit"));
            Assert.That(TryGetOutlinePart(path, out _), Is.False);
            Assert.That(HasOutlineData(path), Is.False);
            AssertVector(MeasureModel(path), new Vector3(0.8f, 0.6f, 1.06f));

            Assert.That(report.ModelPath, Is.EqualTo(path));
            Assert.That(report.PrefabPath, Is.EqualTo(prefabPath));
            Assert.That(report.MaterialPath, Is.EqualTo(materialPath));
            AssertVector(report.Size, new Vector3(0.8f, 0.6f, 1.06f));
            Assert.That(report.ImportScale, Is.EqualTo(1f));
            Assert.That(report.MeshCount, Is.EqualTo(1));
            Assert.That(report.VertexCount, Is.GreaterThan(0));
            Assert.That(report.TriangleCount, Is.EqualTo(24));
            Assert.That(report.MaterialSlotCount, Is.EqualTo(1));
            foreach (string lineStart in _lineStarts)
            {
                Assert.That(report.Lines, Has.Some.StartsWith(lineStart));
            }

            Assert.That(report.Lines, Has.Some.EqualTo("outline: none"));
            Assert.That(report.ToText().Split('\n').Last(), Does.StartWith("RESULT: DONE Crate set up as prop"));
        }

        [TestCase("Crate.fbx", "kind=prop;look=lit", true)]
        [TestCase("CrateYUp.fbx", "kind=prop;look=lit", false)]
        [TestCase("Crate.fbx", "kind=prop;look=lit;pivot=bottom", false)]
        public void SetUp_PivotOffTheBottomCentre_WarnsOnlyWhenItWasNotAskedFor(string fixtureName,
            string optionsText, bool isWarned)
        {
            string path = _testAssets.Copy(fixtureName);

            ModelSetupReport report = SetUpDone(path, optionsText);

            Assert.That(report.Warnings.Any(warning => warning.Contains("bottom centre")), Is.EqualTo(isWarned));
            Assert.That(report.Lines, Has.Some.StartsWith("pivot: "));
        }

        [Test]
        public void SetUp_CelWithLargestSize_ScalesAndBakesTheOutline()
        {
            string path = _testAssets.Copy("Crate.fbx");

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel;size=2;sizeAxis=largest");

            Assert.That(MeasureModel(path).z, Is.EqualTo(2f).Within(_tolerance));
            Assert.That(report.Size.z, Is.EqualTo(2f).Within(_tolerance));
            Assert.That(GetBakeSettings(path).ReferenceWidth, Is.EqualTo(0.008f).Within(_widthTolerance));
            Assert.That(HasOutlineData(path), Is.True);
            Material material = LoadMaterial(report.MaterialPath);
            Assert.That(material.shader.name, Is.EqualTo(ModelShaders.ToonOutlineName));
            Assert.That(material.GetFloat(ModelShaders.OutlineWidthId), Is.EqualTo(0.8f).Within(_widthTolerance));
            Assert.That(report.Lines, Has.Some.StartsWith("outline: outline bake of"));
            Assert.That(report.Lines, Has.Some.StartsWith("outline: all baked meshes"));
        }

        [Test]
        public void SetUp_OutlineWidth_ReachesTheBakeAndTheMaterial()
        {
            string path = _testAssets.Copy("Crate.fbx");

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel;outlineWidth=0.02");

            Assert.That(GetBakeSettings(path).ReferenceWidth, Is.EqualTo(0.02f).Within(_widthTolerance));
            Assert.That(LoadMaterial(report.MaterialPath).GetFloat(ModelShaders.OutlineWidthId),
                Is.EqualTo(2f).Within(_widthTolerance));
        }

        [Test]
        public void SetUp_OutlineWidthZero_BakesNothing()
        {
            string path = _testAssets.Copy("Crate.fbx");

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel;outlineWidth=0");

            Assert.That(TryGetOutlinePart(path, out _), Is.False);
            Assert.That(HasOutlineData(path), Is.False);
            Assert.That(report.Lines, Has.Some.EqualTo("outline: none"));
        }

        [Test]
        public void SetUp_LitAfterCel_RemovesTheOutlineAndKeepsTheMaterialAsset()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string materialPath = SetUpDone(path, "kind=prop;look=cel").MaterialPath;
            string guid = AssetDatabase.AssetPathToGUID(materialPath);

            SetUpDone(path, "kind=prop;look=lit");

            Assert.That(TryGetOutlinePart(path, out _), Is.False);
            Assert.That(HasOutlineData(path), Is.False);
            Assert.That(AssetDatabase.AssetPathToGUID(materialPath), Is.EqualTo(guid));
            Assert.That(LoadMaterial(materialPath).shader.name, Is.EqualTo(ModelShaders.LitName));
        }

        [Test]
        public void SetUp_CelAgainAfterLit_BakesAndReportsAgain()
        {
            string path = _testAssets.Copy("Crate.fbx");
            SetUpDone(path, "kind=prop;look=cel");
            SetUpDone(path, "kind=prop;look=lit");

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel");

            Assert.That(HasOutlineData(path), Is.True);
            Assert.That(report.Lines, Has.Some.StartsWith("outline: outline bake of"));
        }

        [Test]
        public void SetUp_OutlinePartThatIsThere_KeepsItsOtherValues()
        {
            string path = _testAssets.Copy("Crate.fbx");
            SetUserData(path, ImporterUserData.Set("other text", OutlinePostprocessor.UserDataKey,
                "width=0.008;thickness=0.5"));

            SetUpDone(path, "kind=prop;look=cel;outlineWidth=0.01");

            OutlineBakeSettings settings = GetBakeSettings(path);
            Assert.That(settings.ReferenceWidth, Is.EqualTo(0.01f).Within(_widthTolerance));
            Assert.That(settings.ThicknessFactor, Is.EqualTo(0.5f).Within(_widthTolerance));
            Assert.That(GetImporter(path).userData, Does.Contain("other text"));
        }

        [Test]
        public void SetUp_OutlinePartThatCannotBeRead_IsReplacedWithAWarning()
        {
            string path = _testAssets.Copy("Crate.fbx");
            SetUserData(path, ImporterUserData.Set(string.Empty, OutlinePostprocessor.UserDataKey, "width=-1"));

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel");

            Assert.That(report.Warnings, Has.Some.Contains("could not be read"));
            Assert.That(GetBakeSettings(path).ReferenceWidth, Is.EqualTo(0.008f).Within(_widthTolerance));
        }

        [Test]
        public void SetUp_Character_HasAHumanAvatarAndTheWantedHeight()
        {
            string path = _testAssets.Copy("Figure.fbx");

            ModelSetupReport report = SetUpDone(path, "kind=character;look=cel;size=1.8");

            Assert.That(report.HasAvatar && report.IsAvatarValid && report.IsAvatarHuman, Is.True);
            Assert.That(report.HumanBoneCount, Is.GreaterThan(0));
            Assert.That(report.BoneCount, Is.EqualTo(22));
            Assert.That(report.Size.y, Is.EqualTo(1.8f).Within(_tolerance));
            Assert.That(MeasureModel(report.PrefabPath).y, Is.EqualTo(1.8f).Within(_tolerance));
            var animator = Load(report.PrefabPath).transform.Find(WrapperPrefab.ModelChildName)
                .GetComponent<Animator>();
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(animator.avatar, Is.Not.Null);
        }

        [Test]
        public void SetUp_CharacterWithAStoredSkeletonThatNoLongerFits_BuildsTheAvatarFromTheFileAgain()
        {
            string path = _testAssets.Copy("Figure.fbx");
            SetUpDone(path, "kind=character;look=lit");
            float fromFile = TestCharacter.GetAvatarBoneHeight(path, TestCharacter.LowerLegBone);

            // As under a regenerated file: the skeleton that Unity stored is that of another model.
            TestCharacter.MoveStoredBone(path, TestCharacter.LowerLegBone, TestCharacter.StaleBoneFactor);
            Assert.That(TestCharacter.GetAvatarBoneHeight(path, TestCharacter.LowerLegBone),
                Is.EqualTo(fromFile * TestCharacter.StaleBoneFactor).Within(_tolerance));

            SetUpDone(path, "kind=character;look=lit");

            Assert.That(TestCharacter.GetAvatarBoneHeight(path, TestCharacter.LowerLegBone),
                Is.EqualTo(fromFile).Within(_tolerance));
        }

        [Test]
        public void SetUp_CharacterSetUpAgain_KeepsTheBoneMappingOutOfTheMeta()
        {
            string path = _testAssets.Copy("Figure.fbx");
            SetUpDone(path, "kind=character;look=lit");

            ModelSetupReport report = SetUpDone(path, "kind=character;look=lit");

            Assert.That(report.HumanBoneCount, Is.GreaterThan(0));
            Assert.That(File.ReadAllText($"{path}.meta"), Does.Not.Contain("boneName:"));
        }

        [Test]
        public void SetUp_CharacterWithoutAHumanSkeleton_FailsOnTheAvatar()
        {
            string path = _testAssets.Copy("Crate.fbx");

            // Unity logs this itself when it cannot make a human avatar of a model.
            LogAssert.Expect(LogType.Error, new Regex("Required human bone"));

            ModelSetupReport report = SetUp(path, "kind=character;look=lit");

            Assert.That(report.Failure, Does.Contain("no valid human avatar")
                .And.Contain("no material or prefab was written").And.Contain("setting the model up again")
                .And.Contain("m high before this run"));
            Assert.That(report.ToText().Split('\n').Last(), Does.StartWith("RESULT: FAILED "));
            Assert.That(report.Lines, Has.Some.StartsWith("avatar: "));
            Assert.That(LoadMaterial($"{_testAssets.Folder}/Crate.mat"), Is.Null);
            Assert.That(Load($"{_testAssets.Folder}/Crate.prefab"), Is.Null);
        }

        [Test]
        public void SetUp_CharacterWithoutAHumanSkeletonForAPlaceholder_LeavesThePrefabAsItIs()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            ModelSetup.CreatePlaceholder(prefabPath, Vector3.one);
            byte[] before = File.ReadAllBytes(prefabPath);
            LogAssert.Expect(LogType.Error, new Regex("Required human bone"));

            ModelSetupReport report = SetUp(path, $"kind=character;look=lit;prefab={prefabPath}");

            Assert.That(report.Succeeded, Is.False);
            Assert.That(report.MaterialPath, Is.Null);
            Assert.That(report.PrefabPath, Is.Null);
            Assert.That(File.ReadAllBytes(prefabPath), Is.EqualTo(before));
            Assert.That(LoadMaterial($"{_testAssets.Folder}/Crate.mat"), Is.Null);
        }

        [Test]
        public void SetUp_AgainWithSomethingAddedUnderTheModel_ReportsThePivotOfTheModelAlone()
        {
            string path = _testAssets.Copy("Crate.fbx");
            ModelSetupReport first = SetUpDone(path, "kind=prop;look=lit;pivot=bottom");
            GameObject root = PrefabUtility.LoadPrefabContents(first.PrefabPath);
            GameObject added = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(added, root.scene);
            added.transform.SetParent(root.transform.Find(WrapperPrefab.ModelChildName), false);
            added.transform.localPosition = new Vector3(10f, -10f, 10f);
            PrefabUtility.SaveAsPrefabAsset(root, first.PrefabPath);
            PrefabUtility.UnloadPrefabContents(root);

            ModelSetupReport second = SetUpDone(path, "kind=prop;look=lit;pivot=bottom");

            Assert.That(second.Lines.Single(line => line.StartsWith("pivot: ")),
                Is.EqualTo(first.Lines.Single(line => line.StartsWith("pivot: "))));
            Assert.That(first.Lines, Has.Some.StartsWith("pivot: the prefab's origin is at 0, 0, 0 m"));
        }

        [Test]
        public void SetUp_PlaceholderPrefab_GetsTheModelAndKeepsItsIdentity()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            ModelSetup.CreatePlaceholder(prefabPath, Vector3.one);
            string guid = AssetDatabase.AssetPathToGUID(prefabPath);

            ModelSetupReport report = SetUpDone(path, $"kind=prop;look=lit;prefab={prefabPath}");

            Assert.That(report.PrefabPath, Is.EqualTo(prefabPath));
            Assert.That(AssetDatabase.AssetPathToGUID(prefabPath), Is.EqualTo(guid));
            Transform model = Load(prefabPath).transform.Find(WrapperPrefab.ModelChildName);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(model.gameObject), Is.EqualTo(path));
            Assert.That(Load($"{_testAssets.Folder}/Crate.prefab"), Is.Null);
        }

        [Test]
        public void SetUp_BaseColorPath_IsUsed()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string texturePath = $"{_testAssets.Folder}/Flat.png";
            TestTextures.Write(texturePath, 4, 100);
            AssetDatabase.Refresh();

            ModelSetupReport report = SetUpDone(path, $"kind=prop;look=cel;baseColor={texturePath}");

            Texture texture = LoadMaterial(report.MaterialPath).GetTexture(ModelShaders.BaseMapId);
            Assert.That(AssetDatabase.GetAssetPath(texture), Is.EqualTo(texturePath));
        }

        [Test]
        public void SetUp_Twice_ChangesNothing()
        {
            string path = _testAssets.Copy("Figure.fbx");
            const string optionsText = "kind=character;look=cel;size=1.8;pivot=bottom";
            ModelSetupReport first = SetUpDone(path, optionsText);
            float scale = GetImporter(path).globalScale;
            string userData = GetImporter(path).userData;
            string materialGuid = AssetDatabase.AssetPathToGUID(first.MaterialPath);
            string prefabGuid = AssetDatabase.AssetPathToGUID(first.PrefabPath);

            ModelSetupReport second = SetUpDone(path, optionsText);

            Assert.That(GetImporter(path).globalScale, Is.EqualTo(scale));
            Assert.That(GetImporter(path).userData, Is.EqualTo(userData));
            Assert.That(AssetDatabase.AssetPathToGUID(second.MaterialPath), Is.EqualTo(materialGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(second.PrefabPath), Is.EqualTo(prefabGuid));
            Assert.That(second.Warnings, Is.EqualTo(first.Warnings));
            Assert.That(second.Lines, Has.Some.StartsWith("outline: outline bake of"));
        }

        [TestCase("Assets/Nothing.fbx", "no model at")]
        [TestCase("Elsewhere/Box.fbx", "no model at")]
        [TestCase("Packages/com.example/Box.fbx", "read-only")]
        public void SetUp_WrongModelPath_Fails(string modelPath, string expected)
        {
            ModelSetupReport report = SetUp(modelPath, "kind=prop;look=lit");

            Assert.That(report.Failure, Does.Contain(expected));
        }

        [Test]
        public void SetUp_TextureAsModel_Fails()
        {
            _testAssets.Copy("Crate.fbx");

            ModelSetupReport report = SetUp($"{_testAssets.Folder}/Crate.fbm/crate_basecolor.png",
                "kind=prop;look=lit");

            Assert.That(report.Failure, Does.Contain("no model at"));
        }

        [TestCase("kind=prop;look=lit;baseColor=Elsewhere/Flat.png", "baseColor")]
        [TestCase("kind=prop;look=lit;baseColor=Assets/Nothing.png", "baseColor")]
        [TestCase("kind=prop;look=lit;prefab=Elsewhere/Box.prefab", "prefab path")]
        [TestCase("kind=prop;look=lit;prefab=Packages/com.example/Box.prefab", "prefab path")]
        public void SetUp_WrongPathInTheOptions_FailsBeforeChangingAnything(string optionsText, string expected)
        {
            AssertFailsUnchanged(Parse(optionsText), expected);
        }

        [Test]
        public void SetUp_OptionsThatDoNotValidate_FailsBeforeChangingAnything()
        {
            var options = new ModelSetupOptions { Size = -1f };

            AssertFailsUnchanged(options, "size");
        }

        [Test]
        public void SetUp_PrefabThatIsNoWrapper_FailsBeforeChangingAnything()
        {
            var other = new GameObject("Other") { hideFlags = HideFlags.HideInHierarchy };
            other.AddComponent<BoxCollider>();
            other.hideFlags = HideFlags.None;
            string prefabPath = $"{_testAssets.Folder}/Crate.prefab";
            PrefabUtility.SaveAsPrefabAsset(other, prefabPath);
            Object.DestroyImmediate(other);

            AssertFailsUnchanged(Parse("kind=prop;look=lit"), "not a wrapper");
        }

        [Test]
        public void SetUp_NullArguments_Throw()
        {
            Assert.That(() => ModelSetup.SetUp(null, new ModelSetupOptions()), Throws.ArgumentNullException);
            Assert.That(() => ModelSetup.SetUp("Assets/Box.fbx", null), Throws.ArgumentNullException);
            Assert.That(() => ModelSetup.SetUpClips(null, null, new ClipOptions(), null), Throws.ArgumentNullException);
            Assert.That(() => ModelSetup.SetUpClips("Assets/Box.fbx", null, null, null), Throws.ArgumentNullException);
            Assert.That(() => ModelSetup.CreatePlaceholder(null, Vector3.one), Throws.ArgumentNullException);
            Assert.That(() => ModelSetup.CopyIntoProject(null, "Assets", null), Throws.ArgumentNullException);
            Assert.That(() => ModelSetup.CopyIntoProject("Box.fbx", null, null), Throws.ArgumentNullException);
        }

        [Test]
        public void SetUp_ModelWithoutTextures_WarnsAndGivesEveryMeshTheMaterial()
        {
            string path = _testAssets.Copy("TwoParts.fbx");

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=lit");

            Assert.That(report.Warnings, Has.Some.Contains("no base colour"));
            Assert.That(report.Warnings, Has.None.Contains("material slot"));
            Assert.That(report.MeshCount, Is.EqualTo(2));
            Material material = LoadMaterial(report.MaterialPath);
            Renderer[] renderers = Load(report.PrefabPath).GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Has.Length.EqualTo(2));
            foreach (Renderer renderer in renderers)
            {
                Assert.That(renderer.sharedMaterials, Is.EqualTo(new[] { material }));
            }
        }

        [Test]
        public void SetUp_MeshWithTwoMaterialSlots_WarnsAndFillsBoth()
        {
            string path = $"{_testAssets.Folder}/TwoSlots.obj";
            File.WriteAllText($"{_testAssets.Folder}/TwoSlots.mtl",
                "newmtl first\nKd 1 0 0\nnewmtl second\nKd 0 1 0\n");
            File.WriteAllText(path, "mtllib TwoSlots.mtl\nv 0 0 0\nv 1 0 0\nv 0 1 0\nv 1 1 0\nusemtl first\n" +
                                    "f 1 2 3\nusemtl second\nf 2 4 3\n");
            AssetDatabase.Refresh();
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().Single().subMeshCount, Is.EqualTo(2));

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=lit");

            Assert.That(report.Warnings, Has.Some.Contains("more than one material slot"));
            Assert.That(report.MaterialSlotCount, Is.EqualTo(2));
            Material material = LoadMaterial(report.MaterialPath);
            Assert.That(Load(report.PrefabPath).GetComponentInChildren<Renderer>(true).sharedMaterials,
                Is.EqualTo(new[] { material, material }));
        }

        [Test]
        public void SetUp_CelWithMeshCompression_Warns()
        {
            string path = _testAssets.Copy("Crate.fbx");
            ModelImporter importer = GetImporter(path);
            importer.meshCompression = ModelImporterMeshCompression.Low;
            importer.SaveAndReimport();

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel");

            Assert.That(report.Warnings, Has.Some.Contains("mesh compression"));
        }

        [Test]
        public void SetUp_CelWithABakeProblem_PassesItOnAsAWarning()
        {
            string path = _testAssets.Copy("Crate.fbx");
            ModelImporter importer = GetImporter(path);
            importer.importTangents = ModelImporterTangents.None;
            importer.SaveAndReimport();

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel");

            Assert.That(report.Warnings, Has.Some.StartsWith("outline: ").And.Contains("no tangents"));
            Assert.That(report.ToText(), Does.Contain("warning: outline: "));
        }

        [Test]
        public void SetUp_CelWithoutABakeProblem_HasNoOutlineWarning()
        {
            string path = _testAssets.Copy("Crate.fbx");

            ModelSetupReport report = SetUpDone(path, "kind=prop;look=cel;pivot=bottom");

            Assert.That(report.Warnings, Has.None.StartsWith("outline: "));
        }

        [Test]
        public void SetUp_ResizedAfterTheClips_KeepsTheControllerAndWarns()
        {
            IReadOnlyList<string> paths = _testAssets.CopyAll("Figure.fbx", "FigureClips.fbx");
            string prefabPath = SetUpDone(paths[0], "kind=character;look=lit").PrefabPath;

            ModelSetupReport clips = ModelSetup.SetUpClips(paths[1], paths[0], new ClipOptions(), prefabPath);

            Assert.That(clips.Succeeded, Is.True, clips.Failure);
            RuntimeAnimatorController controller = GetController(prefabPath);
            Assert.That(controller, Is.Not.Null);
            ChildAnimatorState[] states = ((AnimatorController)controller).layers[0].stateMachine.states;
            Assert.That(states.Select(child => child.state.name), Is.EqualTo(new[] { "idle", "walk" }));

            ModelSetupReport report = SetUpDone(paths[0], "kind=character;look=lit;size=1.5");

            Assert.That(GetController(prefabPath), Is.EqualTo(controller));
            Assert.That(report.Warnings, Has.Some.Contains("set the clips file up again"));
        }

        [Test]
        public void CopyIntoProject_Fixture_CanBeSetUp()
        {
            string source = Path.Combine(TestAssets.FixturesFolder, "Crate.fbx");

            ModelSetupReport copy = ModelSetup.CopyIntoProject(source, $"{_testAssets.Folder}/Copied", "Box");

            Assert.That(copy.Succeeded, Is.True, copy.Failure);
            Assert.That(copy.Summary, Is.Not.Empty);
            ModelSetupReport report = SetUpDone(copy.ModelPath, "kind=prop;look=lit");
            Assert.That(report.PrefabPath, Is.EqualTo($"{_testAssets.Folder}/Copied/Box.prefab"));
            Assert.That(LoadMaterial(report.MaterialPath).GetTexture(ModelShaders.BaseMapId), Is.Not.Null);
        }

        [Test]
        public void CreatePlaceholder_Size_ReturnsAReportWithThePrefab()
        {
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";

            ModelSetupReport report = ModelSetup.CreatePlaceholder(prefabPath, new Vector3(1f, 2f, 3f));

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.PrefabPath, Is.EqualTo(prefabPath));
            Assert.That(report.Summary, Does.Contain(prefabPath));
            Assert.That(Load(prefabPath), Is.Not.Null);
        }

        private void AssertFailsUnchanged(ModelSetupOptions options, string expected)
        {
            string path = _testAssets.Copy("Crate.fbx");
            SetUserData(path, "other text");
            string before = DescribeImporter(path);

            ModelSetupReport report = ModelSetup.SetUp(path, options);

            Assert.That(report.Failure, Does.Contain(expected));
            Assert.That(DescribeImporter(path), Is.EqualTo(before));
            Assert.That(LoadMaterial($"{_testAssets.Folder}/Crate.mat"), Is.Null);
        }

        private static ModelSetupOptions Parse(string optionsText)
        {
            Assert.That(ModelSetupOptions.TryParse(optionsText, out ModelSetupOptions options, out string error),
                Is.True, error);
            return options;
        }

        private static ModelSetupReport SetUp(string modelPath, string optionsText)
        {
            return ModelSetup.SetUp(modelPath, Parse(optionsText));
        }

        private static ModelSetupReport SetUpDone(string modelPath, string optionsText)
        {
            ModelSetupReport report = SetUp(modelPath, optionsText);
            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.Summary, Is.Not.Empty);
            return report;
        }

        private static void SetUserData(string path, string userData)
        {
            ModelImporter importer = GetImporter(path);
            importer.userData = userData;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static string DescribeImporter(string path)
        {
            ModelImporter importer = GetImporter(path);
            return $"{importer.globalScale} {importer.animationType} {importer.materialImportMode} " +
                   $"{importer.importCameras} {importer.userData}";
        }

        private static bool TryGetOutlinePart(string path, out string text)
        {
            return ImporterUserData.TryGet(GetImporter(path).userData, OutlinePostprocessor.UserDataKey, out text);
        }

        private static OutlineBakeSettings GetBakeSettings(string path)
        {
            Assert.That(TryGetOutlinePart(path, out string text), Is.True);
            Assert.That(OutlineBakeSettings.TryParse(text, out OutlineBakeSettings settings, out string error),
                Is.True, error);
            return settings;
        }

        private static bool HasOutlineData(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>()
                .Any(mesh => mesh.HasVertexAttribute(VertexAttribute.TexCoord3));
        }

        private static Vector3 MeasureModel(string path)
        {
            return ModelMeasurement.Measure(Load(path)).Bounds.size;
        }

        private static RuntimeAnimatorController GetController(string prefabPath)
        {
            return Load(prefabPath).transform.Find(WrapperPrefab.ModelChildName).GetComponent<Animator>()
                .runtimeAnimatorController;
        }

        private static ModelImporter GetImporter(string path)
        {
            return (ModelImporter)AssetImporter.GetAtPath(path);
        }

        private static Material LoadMaterial(string path)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        private static GameObject Load(string path)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(_tolerance),
                $"expected {expected:F4}, was {actual:F4}");
        }
    }
}
