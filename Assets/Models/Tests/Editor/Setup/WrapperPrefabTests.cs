using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AngryKoala.Models.Tests
{
    public sealed class WrapperPrefabTests
    {
        private TestAssets _testAssets;
        private ModelSetupReport _report;
        private bool _wasSceneDirty;

        private const float _tolerance = 0.001f;
        private const string _extraChildName = "Extra";
        private const string _missingGuid = "0123456789abcdef0123456789abcdef";

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _report = new ModelSetupReport();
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
        public void GetDefaultPath_Model_IsBesideItUnderItsName()
        {
            Assert.That(WrapperPrefab.GetDefaultPath("Assets/Models Here/Crate.fbx"),
                Is.EqualTo("Assets/Models Here/Crate.prefab"));
        }

        [Test]
        public void CreatePlaceholder_Size_MakesACubeOfThatSizeOnTheOrigin()
        {
            string prefabPath = $"{_testAssets.Folder}/Sub/Stand.prefab";

            WrapperPrefab.CreatePlaceholder(prefabPath, new Vector3(1f, 2f, 3f), _report);

            Assert.That(_report.Succeeded, Is.True, _report.Failure);
            Assert.That(_report.PrefabPath, Is.EqualTo(prefabPath));
            GameObject root = Load(prefabPath);
            Assert.That(root.name, Is.EqualTo("Stand"));
            Assert.That(root.transform.childCount, Is.EqualTo(1));
            Assert.That(root.transform.GetChild(0).name, Is.EqualTo(WrapperPrefab.ModelChildName));
            Assert.That(root.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(root.GetComponentInChildren<MeshRenderer>().sharedMaterial, Is.Not.Null);
            Bounds bounds = ModelMeasurement.Measure(root).Bounds;
            AssertVector(bounds.size, new Vector3(1f, 2f, 3f));
            AssertVector(bounds.center, new Vector3(0f, 1f, 0f));
        }

        [Test]
        public void CreatePlaceholder_PrefabThatExists_IsNotReplaced()
        {
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            WrapperPrefab.CreatePlaceholder(prefabPath, Vector3.one, _report);
            var report = new ModelSetupReport();

            WrapperPrefab.CreatePlaceholder(prefabPath, Vector3.one * 2f, report);

            Assert.That(report.Failure, Does.Contain("exists already"));
            AssertVector(ModelMeasurement.Measure(Load(prefabPath)).Bounds.size, Vector3.one);
        }

        [TestCase(0f, 1f, 1f)]
        [TestCase(1f, -1f, 1f)]
        [TestCase(1f, 1f, float.NaN)]
        public void CreatePlaceholder_SizeNotAboveZero_Fails(float width, float height, float depth)
        {
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";

            WrapperPrefab.CreatePlaceholder(prefabPath, new Vector3(width, height, depth), _report);

            Assert.That(_report.Failure, Does.Contain("above 0"));
            Assert.That(Load(prefabPath), Is.Null);
        }

        [TestCase("Packages/com.example/Stand.prefab")]
        [TestCase("Elsewhere/Stand.prefab")]
        [TestCase("Assets/Stand.asset")]
        [TestCase("Assets/../Stand.prefab")]
        public void CreatePlaceholder_WrongPath_Fails(string prefabPath)
        {
            WrapperPrefab.CreatePlaceholder(prefabPath, Vector3.one, _report);

            Assert.That(_report.Failure, Does.Contain("must start with Assets/"));
        }

        [Test]
        public void SetModel_NewPath_MakesARootWithALinkedModelChild()
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            Material material = CreateMaterial();
            string prefabPath = $"{_testAssets.Folder}/Sub/Wrapped.prefab";
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            SetUpImport(modelPath, options);

            SetModel(prefabPath, modelPath, material, options);

            GameObject root = Load(prefabPath);
            Assert.That(root.name, Is.EqualTo("Wrapped"));
            AssertVector(root.transform.localPosition, Vector3.zero);
            AssertVector(root.transform.localScale, Vector3.one);
            Assert.That(Quaternion.Angle(root.transform.localRotation, Quaternion.identity), Is.Zero);
            Assert.That(root.transform.childCount, Is.EqualTo(1));
            Transform model = root.transform.GetChild(0);
            Assert.That(model.name, Is.EqualTo(WrapperPrefab.ModelChildName));
            Assert.That(PrefabUtility.IsAnyPrefabInstanceRoot(model.gameObject), Is.True);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(model.gameObject),
                Is.EqualTo(modelPath));
            AssertVector(model.localPosition, Vector3.zero);

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            foreach (Renderer renderer in renderers)
            {
                Assert.That(renderer.sharedMaterials, Is.Not.Empty);
                Assert.That(renderer.sharedMaterials, Has.All.EqualTo(material));
            }

            // The file is Z-up; under the root it stands upright.
            AssertVector(ModelMeasurement.Measure(root).Bounds.size, new Vector3(0.8f, 0.6f, 1.06f));
        }

        [TestCase(ModelPivot.Bottom)]
        [TestCase(ModelPivot.Centre)]
        [TestCase(ModelPivot.Top)]
        public void SetModel_NamedPivot_PutsThatPointOfTheBoundsOnTheRoot(ModelPivot pivot)
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            options.Pivot = pivot;

            SetModel(prefabPath, modelPath, CreateMaterial(), options);

            GameObject root = Load(prefabPath);
            Bounds bounds = ModelMeasurement.Measure(root).Bounds;
            float expectedHeight = pivot == ModelPivot.Bottom ? 0.3f : pivot == ModelPivot.Top ? -0.3f : 0f;
            AssertVector(bounds.center, new Vector3(0f, expectedHeight, 0f));
            Assert.That(Mathf.Abs(root.transform.GetChild(0).localPosition.z), Is.EqualTo(0.03f).Within(_tolerance));
        }

        [Test]
        public void SetModel_CustomPivot_MovesTheChildByMinusThatPoint()
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            options.Pivot = ModelPivot.Custom;
            options.PivotPoint = new Vector3(0.1f, 0.2f, 0.3f);

            SetModel(prefabPath, modelPath, CreateMaterial(), options);

            AssertVector(Load(prefabPath).transform.GetChild(0).localPosition, new Vector3(-0.1f, -0.2f, -0.3f));
        }

        [Test]
        public void SetModel_Placeholder_ReplacesOnlyTheModel()
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            WrapperPrefab.CreatePlaceholder(prefabPath, Vector3.one, _report);
            AddToRoot(prefabPath);
            string guid = AssetDatabase.AssetPathToGUID(prefabPath);
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            options.Pivot = ModelPivot.Bottom;

            SetModel(prefabPath, modelPath, CreateMaterial(), options);

            Assert.That(AssetDatabase.AssetPathToGUID(prefabPath), Is.EqualTo(guid));
            GameObject root = Load(prefabPath);
            Assert.That(root.GetComponent<BoxCollider>(), Is.Not.Null);
            Assert.That(root.transform.childCount, Is.EqualTo(2));
            Transform model = root.transform.GetChild(0);
            Assert.That(model.name, Is.EqualTo(WrapperPrefab.ModelChildName));
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(model.gameObject),
                Is.EqualTo(modelPath));
            Assert.That(root.transform.GetChild(1).name, Is.EqualTo(_extraChildName));

            // The pivot is that of the model alone: the large child beside it does not count.
            Assert.That(model.localPosition.x, Is.Zero.Within(_tolerance));
            Assert.That(model.localPosition.y, Is.Zero.Within(_tolerance));
        }

        [Test]
        public void SetModel_Twice_LeavesOneModel()
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            Material material = CreateMaterial();

            SetModel(prefabPath, modelPath, material, CreateOptions(ModelKind.Prop));
            SetModel(prefabPath, modelPath, material, CreateOptions(ModelKind.Prop));

            GameObject root = Load(prefabPath);
            Assert.That(root.transform.childCount, Is.EqualTo(1));
            Assert.That(root.transform.GetChild(0).name, Is.EqualTo(WrapperPrefab.ModelChildName));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SetModel_PrefabThatIsNoWrapper_IsRefused(bool holdsAChild)
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string prefabPath = $"{_testAssets.Folder}/Other.prefab";
            var other = new GameObject("Other") { hideFlags = HideFlags.HideInHierarchy };
            if (holdsAChild)
            {
                new GameObject(_extraChildName).transform.SetParent(other.transform, false);
            }
            else
            {
                other.AddComponent<BoxCollider>();
            }

            other.hideFlags = HideFlags.None;
            PrefabUtility.SaveAsPrefabAsset(other, prefabPath);
            Object.DestroyImmediate(other);

            WrapperPrefab.SetModel(prefabPath, modelPath, CreateMaterial(), CreateOptions(ModelKind.Prop), _report);

            Assert.That(_report.Failure, Does.Contain("not a wrapper"));
            Assert.That(Load(prefabPath).transform.Find(WrapperPrefab.ModelChildName), Is.Null);
        }

        [Test]
        public void SetController_Character_SetsItOnTheAnimatorOfTheModel()
        {
            string modelPath = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Character);
            SetUpImport(modelPath, options);
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            SetModel(prefabPath, modelPath, CreateMaterial(), options);
            var controller =
                AnimatorController.CreateAnimatorControllerAtPath($"{_testAssets.Folder}/Figure.controller");

            WrapperPrefab.SetController(prefabPath, controller, _report);

            Assert.That(_report.Succeeded, Is.True, _report.Failure);
            var animator = Load(prefabPath).transform.GetChild(0).GetComponent<Animator>();
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(animator.runtimeAnimatorController, Is.EqualTo(controller));
        }

        [Test]
        public void SetController_Prop_Fails()
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            SetUpImport(modelPath, options);
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            SetModel(prefabPath, modelPath, CreateMaterial(), options);
            var controller =
                AnimatorController.CreateAnimatorControllerAtPath($"{_testAssets.Folder}/Crate.controller");

            WrapperPrefab.SetController(prefabPath, controller, _report);

            Assert.That(_report.Failure, Does.Contain("no Animator"));
        }

        [Test]
        public void SetModel_CharacterWithAController_KeepsTheController()
        {
            string modelPath = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Character);
            SetUpImport(modelPath, options);
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            Material material = CreateMaterial();
            SetModel(prefabPath, modelPath, material, options);
            var controller =
                AnimatorController.CreateAnimatorControllerAtPath($"{_testAssets.Folder}/Figure.controller");
            WrapperPrefab.SetController(prefabPath, controller, _report);
            var report = new ModelSetupReport();

            WrapperPrefab.SetModel(prefabPath, modelPath, material, options, report);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.Lines, Has.Some.Contains("keeps the animator controller"));
            var animator = Load(prefabPath).transform.GetChild(0).GetComponent<Animator>();
            Assert.That(animator.runtimeAnimatorController, Is.EqualTo(controller));
        }

        [Test]
        public void SetModel_PropThatReplacesACharacter_HasNoAnimator()
        {
            string figurePath = _testAssets.Copy("Figure.fbx");
            string cratePath = _testAssets.Copy("Crate.fbx");
            ModelSetupOptions characterOptions = CreateOptions(ModelKind.Character);
            SetUpImport(figurePath, characterOptions);
            ModelSetupOptions propOptions = CreateOptions(ModelKind.Prop);
            SetUpImport(cratePath, propOptions);
            string prefabPath = $"{_testAssets.Folder}/Wrapped.prefab";
            Material material = CreateMaterial();
            SetModel(prefabPath, figurePath, material, characterOptions);
            var controller =
                AnimatorController.CreateAnimatorControllerAtPath($"{_testAssets.Folder}/Figure.controller");
            WrapperPrefab.SetController(prefabPath, controller, _report);
            var report = new ModelSetupReport();

            WrapperPrefab.SetModel(prefabPath, cratePath, material, propOptions, report);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.Lines, Has.None.Contains("animator controller"));
            Assert.That(Load(prefabPath).GetComponentInChildren<Animator>(true), Is.Null);
        }

        [Test]
        public void SetModel_PrefabVariant_FailsAndLeavesItAsItIs()
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string basePath = $"{_testAssets.Folder}/Base.prefab";
            string variantPath = $"{_testAssets.Folder}/Variant.prefab";
            Material material = CreateMaterial();
            SetModel(basePath, modelPath, material, CreateOptions(ModelKind.Prop));
            SaveVariant(basePath, variantPath);
            byte[] before = File.ReadAllBytes(variantPath);

            WrapperPrefab.SetModel(variantPath, modelPath, material, CreateOptions(ModelKind.Prop), _report);

            Assert.That(_report.Failure, Does.Contain("is a prefab variant"));
            Assert.That(File.ReadAllBytes(variantPath), Is.EqualTo(before));
        }

        [Test]
        public void SetModel_SameModelAgain_KeepsTheChildAndWhatWasAddedToIt()
        {
            string modelPath = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Character);
            SetUpImport(modelPath, options);
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            Material material = CreateMaterial();
            SetModel(prefabPath, modelPath, material, options);
            var otherMaterial = new Material(Shader.Find(ModelShaders.LitName));
            AssetDatabase.CreateAsset(otherMaterial, $"{_testAssets.Folder}/Other.mat");
            EditPrefab(prefabPath, root =>
            {
                Transform model = root.transform.Find(WrapperPrefab.ModelChildName);
                Transform hand = FindBelow(model, "RightHand");
                AddSocket(hand, "Socket").GetComponent<Renderer>().sharedMaterial = otherMaterial;
                model.gameObject.AddComponent<BoxCollider>();
                model.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial = otherMaterial;
                root.AddComponent<PositionConstraint>()
                    .AddSource(new ConstraintSource { sourceTransform = hand, weight = 1f });
            });
            long fileId = GetModelFileId(prefabPath);

            SetModel(prefabPath, modelPath, material, options);

            Assert.That(GetModelFileId(prefabPath), Is.EqualTo(fileId));
            GameObject reloaded = Load(prefabPath);
            Transform kept = reloaded.transform.Find(WrapperPrefab.ModelChildName);
            Transform keptHand = FindBelow(kept, "RightHand");
            Transform socket = keptHand.Find("Socket");
            Assert.That(socket, Is.Not.Null);
            Assert.That(socket.GetComponent<Renderer>().sharedMaterial, Is.EqualTo(otherMaterial));
            Assert.That(kept.GetComponent<BoxCollider>(), Is.Not.Null);
            Assert.That(reloaded.GetComponent<PositionConstraint>().GetSource(0).sourceTransform,
                Is.EqualTo(keptHand));
            Assert.That(kept.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials,
                Has.All.EqualTo(material));
        }

        [TestCase(ModelPivot.Keep)]
        [TestCase(ModelPivot.Bottom)]
        [TestCase(ModelPivot.Custom)]
        public void SetModel_Repeated_DoesNotMoveThePivot(ModelPivot pivot)
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            options.Pivot = pivot;
            options.PivotPoint = new Vector3(0.1f, 0.2f, 0.3f);
            SetUpImport(modelPath, options);
            string prefabPath = $"{_testAssets.Folder}/Wrapped.prefab";
            Material material = CreateMaterial();
            SetModel(prefabPath, modelPath, material, options);
            EditPrefab(prefabPath, root =>
                AddSocket(root.transform.GetChild(0), "Socket").localPosition = new Vector3(10f, -10f, 10f));
            Transform first = Load(prefabPath).transform.GetChild(0);
            Vector3 position = first.localPosition;
            Quaternion rotation = first.localRotation;
            Vector3 scale = first.localScale;
            Assert.That(Quaternion.Angle(rotation, Quaternion.identity), Is.GreaterThan(1f));

            SetModel(prefabPath, modelPath, material, options);
            SetModel(prefabPath, modelPath, material, options);

            Transform third = Load(prefabPath).transform.GetChild(0);
            AssertVector(third.localPosition, position);
            AssertVector(third.localScale, scale);
            Assert.That(Quaternion.Angle(third.localRotation, rotation), Is.Zero.Within(_tolerance));

            // After a size change the kept child stands where a new one would.
            options.Size = 1.2f;
            SetUpImport(modelPath, options);
            SetModel(prefabPath, modelPath, material, options);
            string freshPath = $"{_testAssets.Folder}/Fresh.prefab";
            SetModel(freshPath, modelPath, material, options);

            Transform resized = Load(prefabPath).transform.GetChild(0);
            Transform fresh = Load(freshPath).transform.GetChild(0);
            AssertVector(resized.localPosition, fresh.localPosition);
            AssertVector(resized.localScale, fresh.localScale);
            Assert.That(Quaternion.Angle(resized.localRotation, fresh.localRotation), Is.Zero.Within(_tolerance));
        }

        [Test]
        public void SetModel_OtherModelWithAdditions_ReplacesItAndWarnsNamingThem()
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string otherPath = _testAssets.Copy("CrateYUp.fbx");
            string prefabPath = $"{_testAssets.Folder}/Wrapped.prefab";
            Material material = CreateMaterial();
            SetModel(prefabPath, modelPath, material, CreateOptions(ModelKind.Prop));
            EditPrefab(prefabPath, root =>
            {
                Transform model = root.transform.GetChild(0);
                for (int number = 1; number <= 6; number++)
                {
                    AddSocket(model, $"Socket{number}");
                }

                model.gameObject.AddComponent<BoxCollider>();
            });
            var report = new ModelSetupReport();

            WrapperPrefab.SetModel(prefabPath, otherPath, material, CreateOptions(ModelKind.Prop), report);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.Warnings, Has.Count.EqualTo(1));
            Assert.That(report.Warnings[0], Does.Contain("'Socket1'").And.Contain("'Socket5'").And
                .Contain("and 2 more").And.Contain("went with it"));
            Transform replaced = Load(prefabPath).transform.GetChild(0);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(replaced.gameObject),
                Is.EqualTo(otherPath));
            Assert.That(replaced.Find("Socket1"), Is.Null);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SetModel_HandMadeModel_IsRefusedAndLeftAsItIs(bool holdsAChild)
        {
            string modelPath = _testAssets.Copy("Crate.fbx");
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            WrapperPrefab.CreatePlaceholder(prefabPath, Vector3.one, _report);
            EditPrefab(prefabPath, root =>
            {
                Transform model = root.transform.GetChild(0);
                if (holdsAChild)
                {
                    AddSocket(model, _extraChildName);
                }
                else
                {
                    model.gameObject.AddComponent<BoxCollider>();
                }
            });
            byte[] before = File.ReadAllBytes(prefabPath);
            var report = new ModelSetupReport();

            WrapperPrefab.SetModel(prefabPath, modelPath, CreateMaterial(), CreateOptions(ModelKind.Prop), report);

            Assert.That(report.Failure, Does.Contain("not a model or a placeholder"));
            Assert.That(File.ReadAllBytes(prefabPath), Is.EqualTo(before));
        }

        [TestCase("Assets/Hidden~/Stand.prefab")]
        [TestCase("Assets/.hidden/Stand.prefab")]
        [TestCase("Assets/Dot./Stand.prefab")]
        public void CheckModelTarget_PathUnityDoesNotImport_IsRefused(string prefabPath)
        {
            bool canTake = WrapperPrefab.CheckModelTarget(prefabPath, _report);

            Assert.That(canTake, Is.False);
            Assert.That(_report.Failure, Does.Contain("Unity does not import"));
        }

        [Test]
        public void CheckTargets_PrefabWithAMissingScript_AreRefused()
        {
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            WrapperPrefab.CreatePlaceholder(prefabPath, Vector3.one, _report);
            var scriptType = Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime", true);
            EditPrefab(prefabPath, root => root.AddComponent(scriptType));
            string text = File.ReadAllText(prefabPath);
            File.WriteAllText(prefabPath,
                Regex.Replace(text, "(m_Script: {fileID: 11500000, guid: )[0-9a-f]{32}", "${1}" + _missingGuid));
            AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
            var controllerReport = new ModelSetupReport();

            bool canTakeModel = WrapperPrefab.CheckModelTarget(prefabPath, _report);
            bool canTakeController = WrapperPrefab.CheckControllerTarget(prefabPath, controllerReport);

            Assert.That(canTakeModel || canTakeController, Is.False);
            Assert.That(_report.Failure, Does.Contain("missing script"));
            Assert.That(controllerReport.Failure, Does.Contain("missing script"));
        }

        [Test]
        public void SetModel_CharacterAgainAsAProp_ReportsTheDroppedController()
        {
            string modelPath = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions characterOptions = CreateOptions(ModelKind.Character);
            SetUpImport(modelPath, characterOptions);
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            Material material = CreateMaterial();
            SetModel(prefabPath, modelPath, material, characterOptions);
            var controller =
                AnimatorController.CreateAnimatorControllerAtPath($"{_testAssets.Folder}/Figure.controller");
            WrapperPrefab.SetController(prefabPath, controller, _report);
            ModelSetupOptions propOptions = CreateOptions(ModelKind.Prop);
            SetUpImport(modelPath, propOptions);
            var report = new ModelSetupReport();
            var secondReport = new ModelSetupReport();
            var propMaterial = new Material(Shader.Find(ModelShaders.LitName));
            AssetDatabase.CreateAsset(propMaterial, $"{_testAssets.Folder}/Prop.mat");
            propOptions.Pivot = ModelPivot.Custom;
            propOptions.PivotPoint = new Vector3(0.1f, 0.2f, 0.3f);
            EditPrefab(prefabPath, root =>
                AddSocket(FindBelow(root.transform.GetChild(0), "RightHand"), "Socket"));

            WrapperPrefab.SetModel(prefabPath, modelPath, propMaterial, propOptions, report);

            // What the run that drops the controller changes has to be saved with it.
            Transform propModel = Load(prefabPath).transform.GetChild(0);
            AssertVector(propModel.localPosition, -propOptions.PivotPoint);
            // As a prop the mesh need not be skinned any more.
            Assert.That(FindBelow(propModel, "Figure").GetComponent<Renderer>().sharedMaterials,
                Has.All.EqualTo(propMaterial));
            Assert.That(FindBelow(propModel, "RightHand").Find("Socket"), Is.Not.Null);

            WrapperPrefab.SetModel(prefabPath, modelPath, material, propOptions, secondReport);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.Lines, Has.Some.Contains("'Figure' was dropped"));
            Assert.That(secondReport.Lines, Has.None.Contains("animator controller"));

            SetUpImport(modelPath, characterOptions);
            SetModel(prefabPath, modelPath, material, characterOptions);

            var animator = Load(prefabPath).transform.GetChild(0).GetComponent<Animator>();
            Assert.That(animator.runtimeAnimatorController, Is.Null);
        }

        private Material CreateMaterial()
        {
            var material = new Material(Shader.Find(ModelShaders.LitName));
            AssetDatabase.CreateAsset(material, $"{_testAssets.Folder}/Wrapper.mat");
            return material;
        }

        private static void EditPrefab(string prefabPath, Action<GameObject> edit)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                edit.Invoke(root);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Transform AddSocket(Transform parent, string name)
        {
            GameObject socket = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(socket, parent.gameObject.scene);
            socket.name = name;
            socket.transform.SetParent(parent, false);
            return socket.transform;
        }

        private static Transform FindBelow(Transform parent, string name)
        {
            return parent.GetComponentsInChildren<Transform>(true).Single(child => child.name == name);
        }

        private static long GetModelFileId(string prefabPath)
        {
            GameObject model = Load(prefabPath).transform.Find(WrapperPrefab.ModelChildName).gameObject;
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(model, out string _, out long fileId), Is.True);
            return fileId;
        }

        private void SetModel(string prefabPath, string modelPath, Material material, ModelSetupOptions options)
        {
            var report = new ModelSetupReport();
            WrapperPrefab.SetModel(prefabPath, modelPath, material, options, report);
            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.PrefabPath, Is.EqualTo(prefabPath));
        }

        private static void SetUpImport(string modelPath, ModelSetupOptions options)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            ModelImportSettings.Apply(importer, options, ModelMeasurement.Measure(Load(modelPath)),
                new ModelSetupReport());
            importer.SaveAndReimport();
        }

        // Made in a preview scene, so that the open scene is not marked.
        private static void SaveVariant(string basePath, string variantPath)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(Load(basePath), scene);
                PrefabUtility.SaveAsPrefabAsset(instance, variantPath);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }

            Assert.That(PrefabUtility.GetPrefabAssetType(Load(variantPath)), Is.EqualTo(PrefabAssetType.Variant));
        }

        // A component and a large child far from the origin, as someone might add to a wrapper.
        private static void AddToRoot(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            root.AddComponent<BoxCollider>();
            GameObject extra = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(extra, root.scene);
            extra.name = _extraChildName;
            extra.transform.SetParent(root.transform, false);
            extra.transform.localPosition = new Vector3(10f, -10f, 10f);
            extra.transform.localScale = Vector3.one * 5f;
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        private static ModelSetupOptions CreateOptions(ModelKind kind)
        {
            return new ModelSetupOptions { Kind = kind, Look = ModelLook.Lit };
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
