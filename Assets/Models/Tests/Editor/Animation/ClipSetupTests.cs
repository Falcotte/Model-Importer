using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AngryKoala.Models.Tests
{
    public sealed class ClipSetupTests
    {
        private TestAssets _testAssets;
        private ModelSetupReport _report;
        private string _figurePath;
        private string _clipsPath;
        private bool _wasSceneDirty;

        private const float _lengthTolerance = 0.05f;
        private const float _tolerance = 0.0001f;
        private const float _speedTolerance = 0.01f;

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _report = new ModelSetupReport();
            _wasSceneDirty = SceneManager.GetActiveScene().isDirty;
            IReadOnlyList<string> paths = _testAssets.CopyAll("Figure.fbx", "FigureClips.fbx");
            _figurePath = paths[0];
            _clipsPath = paths[1];
        }

        [TearDown]
        public void TearDown()
        {
            _testAssets.Dispose();
            TestAssets.AssertNoneLeft();
            Assert.That(SceneManager.GetActiveScene().isDirty, Is.EqualTo(_wasSceneDirty));
        }

        [Test]
        public void Run_FigureClips_FindsIdleAndWalkAsHumanMotion()
        {
            TestCharacter.SetUp(_figurePath);

            Run(_figurePath, null, null);

            AssertDone();
            Assert.That(_report.Clips.Select(clip => clip.Name), Is.EqualTo(new[] { "idle", "walk" }));
            foreach (ClipReport clip in _report.Clips)
            {
                Assert.That(clip.Length, Is.EqualTo(1f).Within(_lengthTolerance));
                Assert.That(clip.FrameRate, Is.EqualTo(30f).Within(_tolerance));
                Assert.That(clip.IsHumanMotion, Is.True);
                Assert.That(clip.IsLooping, Is.False);
                Assert.That(clip.Flags, Is.EqualTo(ClipFlags.None));
            }
        }

        [TestCase("walk=loop", ClipFlags.Loop)]
        [TestCase("walk=inPlace", ClipFlags.InPlace)]
        [TestCase("walk=blend", ClipFlags.Blend)]
        [TestCase("walk=centred", ClipFlags.Centred)]
        [TestCase("walk=loop,inPlace,blend,centred",
            ClipFlags.Loop | ClipFlags.InPlace | ClipFlags.Blend | ClipFlags.Centred)]
        public void Run_Flags_ReachTheImporterAndTheClips(string optionsText, ClipFlags walkFlags)
        {
            TestCharacter.SetUp(_figurePath);
            Assert.That(ClipOptions.TryParse(optionsText, out ClipOptions options, out string error), Is.True, error);

            Run(_figurePath, options, null);

            AssertDone();
            AssertFlags("walk", walkFlags);
            AssertFlags("idle", ClipFlags.None);
            ClipReport walk = _report.Clips.Single(clip => clip.Name == "walk");
            Assert.That(walk.Flags, Is.EqualTo(walkFlags));
            Assert.That(walk.IsLooping, Is.EqualTo((walkFlags & ClipFlags.Loop) != 0));
        }

        [Test]
        public void Run_ListedClipThatIsMissing_WarnsNamingIt()
        {
            var options = new ClipOptions();
            options.Set("jump", ClipFlags.Loop);

            Run(null, options, null);

            AssertDone();
            Assert.That(_report.Warnings, Has.Some.Contains("'jump'"));
        }

        [Test]
        public void Run_ListedClipOfATakeThatIsGone_WarnsNamingIt()
        {
            ModelImporter importer = GetImporter(_clipsPath);
            ModelImporterClipAnimation gone = importer.defaultClipAnimations[0];
            gone.name = "gone";
            gone.takeName = "gone";
            importer.clipAnimations = importer.defaultClipAnimations.Append(gone).ToArray();
            importer.SaveAndReimport();
            var options = new ClipOptions();
            options.Set("gone", ClipFlags.Loop);

            Run(null, options, null);

            AssertDone();
            Assert.That(_report.Warnings, Has.Some.Contains("'gone'"));
            Assert.That(_report.Clips.Select(clip => clip.Name), Is.EqualTo(new[] { "idle", "walk" }));
        }

        [Test]
        public void Run_AvatarModel_CopiesItsAvatar()
        {
            TestCharacter.SetUp(_figurePath);

            Run(_figurePath, null, null);

            AssertDone();
            ModelImporter importer = GetImporter(_clipsPath);
            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.Human));
            Assert.That(importer.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CopyFromOther));
            Assert.That(importer.sourceAvatar, Is.EqualTo(AvatarSetup.LoadAvatar(_figurePath)));
            Assert.That(importer.globalScale, Is.EqualTo(GetImporter(_figurePath).globalScale));
            Assert.That(_report.IsAvatarValid && _report.IsAvatarHuman, Is.True);
            Assert.That(_report.Lines, Has.Some.Contains($"avatar copied from '{_figurePath}'"));
        }

        [Test]
        public void Run_AvatarModelResizedBetweenRuns_TakesItsScaleAndSkeleton()
        {
            TestCharacter.SetUp(_figurePath);
            Run(_figurePath, null, null);
            float firstHipsHeight = GetHipsPosition(_clipsPath).magnitude;
            TestCharacter.SetUp(_figurePath, size: 1.5f);
            _report = new ModelSetupReport();

            Run(_figurePath, null, null);

            AssertDone();
            Assert.That(GetImporter(_figurePath).globalScale, Is.EqualTo(1.5f).Within(_tolerance));
            Assert.That(GetImporter(_clipsPath).globalScale, Is.EqualTo(1.5f).Within(_tolerance));
            Assert.That(_report.ImportScale, Is.EqualTo(1.5f).Within(_tolerance));
            Assert.That(GetHipsPosition(_clipsPath).magnitude, Is.EqualTo(firstHipsHeight * 1.5f).Within(_tolerance));
            Assert.That(_report.Clips.All(clip => clip.IsHumanMotion), Is.True);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("same")]
        public void Run_NoOtherAvatarModel_MakesItsOwnAvatar(string avatarModelPath)
        {
            Run(avatarModelPath == "same" ? _clipsPath : avatarModelPath, null, null);

            AssertDone();
            ModelImporter importer = GetImporter(_clipsPath);
            Assert.That(importer.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel));
            Assert.That(importer.globalScale, Is.EqualTo(1f));
            Avatar avatar = AvatarSetup.LoadAvatar(_clipsPath);
            Assert.That(avatar, Is.Not.Null);
            Assert.That(avatar.isValid && avatar.isHuman, Is.True);
        }

        [Test]
        public void Run_OwnAvatarWithAStoredSkeletonThatNoLongerFits_BuildsItFromTheFileAgain()
        {
            Run(null, null, null);
            float fromFile = TestCharacter.GetAvatarBoneHeight(_clipsPath, TestCharacter.LowerLegBone);

            // As under a regenerated clips file: the skeleton that Unity stored is that of another model.
            TestCharacter.MoveStoredBone(_clipsPath, TestCharacter.LowerLegBone, TestCharacter.StaleBoneFactor);
            Assert.That(TestCharacter.GetAvatarBoneHeight(_clipsPath, TestCharacter.LowerLegBone),
                Is.EqualTo(fromFile * TestCharacter.StaleBoneFactor).Within(_tolerance));
            _report = new ModelSetupReport();

            Run(null, null, null);

            AssertDone();
            Assert.That(TestCharacter.GetAvatarBoneHeight(_clipsPath, TestCharacter.LowerLegBone),
                Is.EqualTo(fromFile).Within(_tolerance));
            Assert.That(_report.Clips.All(clip => clip.IsHumanMotion), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Run_CopiedAvatarWithAStoredSkeletonThatNoLongerFits_TakesTheModelsAgain(bool inALaterSession)
        {
            TestCharacter.SetUp(_figurePath);
            Run(_figurePath, null, null);
            float fromModel = TestCharacter.GetStoredBoneHeight(_clipsPath, TestCharacter.LowerLegBone);
            TestCharacter.MoveStoredBone(_clipsPath, TestCharacter.LowerLegBone, TestCharacter.StaleBoneFactor);
            Assert.That(TestCharacter.GetStoredBoneHeight(_clipsPath, TestCharacter.LowerLegBone),
                Is.EqualTo(fromModel * TestCharacter.StaleBoneFactor).Within(_tolerance));
            if (inALaterSession)
            {
                TestCharacter.ForgetBoneMapping(_figurePath);
            }

            _report = new ModelSetupReport();

            Run(_figurePath, null, null);

            AssertDone();
            Assert.That(TestCharacter.GetStoredBoneHeight(_clipsPath, TestCharacter.LowerLegBone),
                Is.EqualTo(fromModel).Within(_tolerance));
            Assert.That(_report.HumanBoneCount, Is.GreaterThan(0));
            Assert.That(_report.Clips.All(clip => clip.IsHumanMotion), Is.True);
        }

        [Test]
        public void Run_OwnAvatarAfterACopiedOne_MakesItsOwnAtTheSameScale()
        {
            TestCharacter.SetUp(_figurePath, size: 1.5f);
            Run(_figurePath, null, null);
            _report = new ModelSetupReport();

            Run(null, null, null);

            AssertDone();
            ModelImporter importer = GetImporter(_clipsPath);
            Assert.That(importer.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel));
            Assert.That(importer.sourceAvatar, Is.Null);
            Assert.That(importer.globalScale, Is.EqualTo(1.5f).Within(_tolerance));
            Assert.That(_report.Clips.All(clip => clip.IsHumanMotion), Is.True);
        }

        [Test]
        public void Run_AvatarModelWithoutAHumanAvatar_Fails()
        {
            string cratePath = _testAssets.Copy("Crate.fbx");
            string before = DescribeImporter(_clipsPath);

            Run(cratePath, null, null);

            Assert.That(_report.Failure, Does.Contain("no valid human avatar"));
            Assert.That(DescribeImporter(_clipsPath), Is.EqualTo(before));
        }

        [Test]
        public void Run_FileWithoutAClip_Fails()
        {
            ClipSetup.Run(_figurePath, null, null, null, _report);

            Assert.That(_report.Failure, Does.Contain("no animation clip"));
            Assert.That(_report.Clips, Is.Empty);
            Assert.That(LoadController(_figurePath), Is.Null);
        }

        [TestCase("Assets/Nothing.fbx", "no model at")]
        [TestCase(null, "no model at")]
        [TestCase("Packages/com.example/Clips.fbx", "read-only")]
        public void Run_WrongClipModelPath_Fails(string clipModelPath, string expected)
        {
            ClipSetup.Run(clipModelPath, null, null, null, _report);

            Assert.That(_report.Failure, Does.Contain(expected));
        }

        [Test]
        public void Run_FigureClips_MakesAControllerBesideTheFile()
        {
            Run(null, null, null);

            AssertDone();
            string controllerPath = $"{_testAssets.Folder}/FigureClips.controller";
            Assert.That(_report.ControllerPath, Is.EqualTo(controllerPath));
            Assert.That(_report.Lines, Has.Some.StartsWith($"controller: {controllerPath}"));
            Assert.That(_report.Lines, Has.Some.StartsWith("clip 'walk': 1 s at 30 fps"));
            AnimatorStateMachine stateMachine = LoadController(_clipsPath).layers[0].stateMachine;
            Assert.That(stateMachine.states.Select(child => child.state.name), Is.EqualTo(new[] { "idle", "walk" }));
            foreach (ChildAnimatorState child in stateMachine.states)
            {
                Assert.That(child.state.transitions, Is.Empty);
                Assert.That(child.state.motion.name, Is.EqualTo(child.state.name));
            }

            Assert.That(stateMachine.defaultState.name, Is.EqualTo("idle"));
        }

        [Test]
        public void Run_Twice_KeepsTheControllerAndTheImportSettings()
        {
            TestCharacter.SetUp(_figurePath);
            var options = new ClipOptions();
            options.Set("walk", ClipFlags.Loop | ClipFlags.InPlace);
            Run(_figurePath, options, null);
            string settings = DescribeImporter(_clipsPath);
            string controllerPath = _report.ControllerPath;
            string guid = AssetDatabase.AssetPathToGUID(controllerPath);
            AnimatorController controller = LoadController(_clipsPath);
            controller.AddParameter("speed", AnimatorControllerParameterType.Float);
            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
            stateMachine.states[0].state.AddTransition(stateMachine.states[1].state);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            _report = new ModelSetupReport();

            Run(_figurePath, options, null);

            AssertDone();
            Assert.That(DescribeImporter(_clipsPath), Is.EqualTo(settings));
            Assert.That(AssetDatabase.AssetPathToGUID(controllerPath), Is.EqualTo(guid));
            controller = LoadController(_clipsPath);
            Assert.That(controller.parameters.Length, Is.EqualTo(1));
            stateMachine = controller.layers[0].stateMachine;
            Assert.That(stateMachine.states.Length, Is.EqualTo(2));
            Assert.That(stateMachine.states[0].state.transitions.Length, Is.EqualTo(1));
            Assert.That(stateMachine.states.All(child => child.state.motion != null), Is.True);
        }

        [Test]
        public void Run_PrefabPath_GivesItsAnimatorTheController()
        {
            string prefabPath = TestCharacter.SetUp(_figurePath);
            string before = DescribePrefab(prefabPath);

            Run(_figurePath, null, prefabPath);

            AssertDone();
            Assert.That(_report.PrefabPath, Is.EqualTo(prefabPath));
            var animator = Load(prefabPath).GetComponentInChildren<Animator>();
            Assert.That(animator.runtimeAnimatorController, Is.EqualTo(LoadController(_clipsPath)));
            Assert.That(DescribePrefab(prefabPath), Is.EqualTo(before));
        }

        [Test]
        public void Run_PrefabThatDoesNotExist_FailsBeforeChangingAnything()
        {
            string before = DescribeImporter(_clipsPath);

            Run(null, null, $"{_testAssets.Folder}/Nothing.prefab");

            Assert.That(_report.Failure, Does.Contain("no prefab at"));
            Assert.That(DescribeImporter(_clipsPath), Is.EqualTo(before));
            Assert.That(LoadController(_clipsPath), Is.Null);
        }

        [Test]
        public void Run_PrefabWithoutAnAnimator_FailsBeforeChangingAnything()
        {
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            WrapperPrefab.CreatePlaceholder(prefabPath, Vector3.one, new ModelSetupReport());
            string before = DescribeImporter(_clipsPath);

            Run(null, null, prefabPath);

            Assert.That(_report.Failure, Does.Contain("no Animator"));
            Assert.That(DescribeImporter(_clipsPath), Is.EqualTo(before));
            Assert.That(LoadController(_clipsPath), Is.Null);
        }

        [Test]
        public void Run_OtherAssetAtTheControllerPath_FailsBeforeChangingAnything()
        {
            AssetDatabase.CreateAsset(new AnimationClip(), ClipControllerBuilder.GetControllerPath(_clipsPath));
            string before = DescribeImporter(_clipsPath);
            string userData = GetImporter(_clipsPath).userData;
            var options = new ClipOptions();
            options.Set("walk", ClipFlags.Loop);

            Run(null, options, null);

            Assert.That(_report.Failure, Does.Contain("not replaced"));
            Assert.That(DescribeImporter(_clipsPath), Is.EqualTo(before));
            Assert.That(GetImporter(_clipsPath).userData, Is.EqualTo(userData));
        }

        [Test]
        public void Run_FolderAtTheControllerPath_FailsBeforeChangingAnything()
        {
            AssetDatabase.CreateFolder(_testAssets.Folder, "FigureClips.controller");
            string before = DescribeImporter(_clipsPath);
            string userData = GetImporter(_clipsPath).userData;
            var options = new ClipOptions();
            options.Set("walk", ClipFlags.Loop);

            Run(null, options, null);

            Assert.That(_report.Failure, Does.Contain("not replaced"));
            Assert.That(DescribeImporter(_clipsPath), Is.EqualTo(before));
            Assert.That(GetImporter(_clipsPath).userData, Is.EqualTo(userData));
        }

        [Test]
        public void Run_StateWithAnotherClipOfTheFile_GetsItsOwnBack()
        {
            Run(null, null, null);
            AnimatorController controller = LoadController(_clipsPath);
            ChildAnimatorState[] states = controller.layers[0].stateMachine.states;
            states[1].state.motion = states[0].state.motion;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            _report = new ModelSetupReport();

            Run(null, null, null);

            AssertDone();
            AnimatorState walk = LoadController(_clipsPath).layers[0].stateMachine.states[1].state;
            Assert.That(walk.motion.name, Is.EqualTo("walk"));
        }

        // No fixture gives such clips, so the check is asked with clips made here.
        [Test]
        public void CheckHumanMotion_NoClipIsHumanMotion_Fails()
        {
            var clips = new List<AnimationClip> { new(), new() };

            bool hasHumanMotion = ClipSetup.CheckHumanMotion(_clipsPath, clips, _report);
            clips.ForEach(Object.DestroyImmediate);

            Assert.That(hasHumanMotion, Is.False);
            Assert.That(_report.Failure, Does.Contain("none of the clips is human motion")
                .And.Contain("were changed and stay changed"));
        }

        [Test]
        public void CheckHumanMotion_OneClipIsHumanMotion_Passes()
        {
            Run(null, null, null);
            var otherClip = new AnimationClip();
            AnimationClip humanClip = AssetDatabase.LoadAllAssetsAtPath(_clipsPath).OfType<AnimationClip>()
                .First(clip => clip.isHumanMotion);
            var report = new ModelSetupReport();

            bool hasHumanMotion = ClipSetup.CheckHumanMotion(_clipsPath,
                new List<AnimationClip> { otherClip, humanClip }, report);
            Object.DestroyImmediate(otherClip);

            Assert.That(hasHumanMotion, Is.True);
            Assert.That(report.Succeeded, Is.True, report.Failure);
        }

        [Test]
        public void Run_Options_AreStoredWithTheClipsFile()
        {
            ModelImporter importer = GetImporter(_clipsPath);
            importer.userData = "other text";
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
            Assert.That(ClipOptions.TryParse("walk = loop, centered|idle", out ClipOptions options, out string error),
                Is.True, error);

            Run(null, options, null);

            AssertDone();
            string userData = GetImporter(_clipsPath).userData;
            Assert.That(ImporterUserData.TryGet(userData, ClipSetup.OptionsUserDataKey, out string text), Is.True);
            Assert.That(text, Is.EqualTo("walk=loop,centred|idle"));
            Assert.That(userData, Does.Contain("other text"));
        }

        [Test]
        public void Run_OptionsWithABracket_WarnsAndStoresNone()
        {
            var options = new ClipOptions();
            options.Set("walk[1]", ClipFlags.Loop);

            Run(null, options, null);

            AssertDone();
            Assert.That(_report.Warnings, Has.Some.Contains("not stored"));
            Assert.That(ImporterUserData.TryGet(GetImporter(_clipsPath).userData, ClipSetup.OptionsUserDataKey,
                out _), Is.False);
        }

        [Test]
        public void Run_FromAndTo_KeepsThatPartOfTheTake()
        {
            ModelImporterClipAnimation take = GetTake("walk");
            float from = take.firstFrame + 5f;
            float to = take.lastFrame - 10f;
            var options = new ClipOptions();
            options.SetFrames("walk", from, to);
            options.SetSpeed("walk", 1.5f);

            Run(null, options, null);

            AssertDone();
            AssertFrames("walk", from, to);
            ClipReport walk = _report.Clips.Single(clip => clip.Name == "walk");
            Assert.That(walk.Length, Is.EqualTo((to - from) / walk.FrameRate).Within(_lengthTolerance));
            Assert.That(walk.FirstFrame, Is.EqualTo(from));
            Assert.That(walk.LastFrame, Is.EqualTo(to));
            Assert.That(walk.Speed, Is.EqualTo(1.5f));
            Assert.That(_report.Lines, Has.Some.StartsWith("clip 'walk': ").And.EndsWith(FormattableString.Invariant(
                $"flags none, frames {from} to {to} of the take's {take.firstFrame} to {take.lastFrame}, speed 1.5")));
            ModelImporterClipAnimation idleTake = GetTake("idle");
            ClipReport idle = _report.Clips.Single(clip => clip.Name == "idle");
            Assert.That(idle.FirstFrame, Is.EqualTo(idleTake.firstFrame));
            Assert.That(idle.LastFrame, Is.EqualTo(idleTake.lastFrame));
            Assert.That(idle.Speed, Is.Null);
            Assert.That(_report.Lines, Has.Some.StartsWith("clip 'idle': ").And.EndsWith(FormattableString.Invariant(
                $"flags none, frames {idleTake.firstFrame} to {idleTake.lastFrame}")));
            Assert.That(LoadController(_clipsPath).layers[0].stateMachine.states
                .Single(child => child.state.name == "walk").state.speed, Is.EqualTo(1.5f));
        }

        [Test]
        public void Run_WithoutTheFramesOfTheLastRun_PutsTheTakesOwnBack()
        {
            ModelImporterClipAnimation take = GetTake("walk");
            var options = new ClipOptions();
            options.SetFrames("walk", take.firstFrame + 5f, take.lastFrame - 10f);
            Run(null, options, null);
            _report = new ModelSetupReport();

            Run(null, null, null);

            AssertDone();
            AssertFrames("walk", take.firstFrame, take.lastFrame);
            Assert.That(_report.Clips.Single(clip => clip.Name == "walk").Length,
                Is.EqualTo(1f).Within(_lengthTolerance));
        }

        [Test]
        public void Run_OneBoundOfTheLastRunLeftOut_PutsOnlyThatOneBack()
        {
            ModelImporterClipAnimation take = GetTake("walk");
            var options = new ClipOptions();
            options.SetFrames("walk", take.firstFrame + 5f, take.lastFrame - 10f);
            Run(null, options, null);
            AssertFrames("walk", take.firstFrame + 5f, take.lastFrame - 10f);

            // Another value than the first run's, so that a bound that was only left alone does not pass.
            options.SetFrames("walk", null, take.lastFrame - 8f);
            _report = new ModelSetupReport();

            Run(null, options, null);

            AssertDone();
            AssertFrames("walk", take.firstFrame, take.lastFrame - 8f);
        }

        [Test]
        public void Run_NoFrames_KeepsTheRangesSetByHand()
        {
            ModelImporter importer = GetImporter(_clipsPath);
            ModelImporterClipAnimation first = GetTake("walk");
            ModelImporterClipAnimation second = GetTake("walk");
            float start = first.firstFrame;
            float end = first.lastFrame;
            first.firstFrame = start + 2f;
            first.lastFrame = start + 12f;
            second.name = "walkEnd";
            second.firstFrame = start + 12f;
            second.lastFrame = end - 2f;
            importer.clipAnimations = new[] { GetTake("idle"), first, second };
            importer.SaveAndReimport();
            var options = new ClipOptions();
            options.Set("walk", ClipFlags.Loop);

            Run(null, options, null);
            _report = new ModelSetupReport();
            Run(null, null, null);

            AssertDone();
            AssertFrames("walk", start + 2f, start + 12f);
            AssertFrames("walkEnd", start + 12f, end - 2f);
        }

        [Test]
        public void Run_StoredTextThatCannotBeRead_KeepsTheRangeSetByHand()
        {
            ModelImporter importer = GetImporter(_clipsPath);
            ModelImporterClipAnimation walk = GetTake("walk");
            float from = walk.firstFrame + 2f;
            float to = walk.lastFrame - 2f;
            walk.firstFrame = from;
            walk.lastFrame = to;
            importer.clipAnimations = new[] { GetTake("idle"), walk };
            importer.userData = ImporterUserData.Set(importer.userData, ClipSetup.OptionsUserDataKey, "walk=from:x");
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            Run(null, null, null);

            AssertDone();
            AssertFrames("walk", from, to);
        }

        [TestCase(0f, 100f)]
        [TestCase(100f, null)]
        [TestCase(null, 100f)]
        public void Run_FramesOutsideTheTake_FailsAndKeepsTheClipSettings(float? fromOffset, float? toOffset)
        {
            ModelImporterClipAnimation take = GetTake("walk");
            var options = new ClipOptions();
            options.SetFrames("walk", take.firstFrame + 5f, take.lastFrame - 10f);
            Run(null, options, null);
            string settings = DescribeImporter(_clipsPath);
            string userData = GetImporter(_clipsPath).userData;
            options.SetFrames("walk", take.firstFrame + fromOffset, take.firstFrame + toOffset);
            options.Set("walk", ClipFlags.Loop);
            options.SetFrames("idle", 2f, 20f);
            _report = new ModelSetupReport();

            Run(null, options, null);

            Assert.That(_report.Failure, Does.Contain("'walk'")
                .And.Contain(FormattableString.Invariant(
                    $"its take has frames {take.firstFrame} to {take.lastFrame}"))
                .And.Contain("stay changed"));
            Assert.That(_report.Clips, Is.Empty);
            Assert.That(DescribeImporter(_clipsPath), Is.EqualTo(settings));
            Assert.That(GetImporter(_clipsPath).userData, Is.EqualTo(userData));
        }

        [Test]
        public void Run_FramesForATakeThatIsGone_WarnsAndKeepsThem()
        {
            ModelImporter importer = GetImporter(_clipsPath);
            ModelImporterClipAnimation gone = importer.defaultClipAnimations[0];
            gone.name = "gone";
            gone.takeName = "gone";
            importer.clipAnimations = importer.defaultClipAnimations.Append(gone).ToArray();
            importer.SaveAndReimport();
            var options = new ClipOptions();
            options.SetFrames("gone", 2f, 10f);

            Run(null, options, null);

            AssertDone();
            Assert.That(_report.Warnings,
                Has.Some.Contains("the frames of the clip 'gone' are left as they are").And.Contains("no take 'gone'"));
            AssertFrames("gone", gone.firstFrame, gone.lastFrame);
        }

        [Test]
        public void Run_FramesForASplitTake_AreCheckedAgainstTheTakeOfTheClip()
        {
            ModelImporter importer = GetImporter(_clipsPath);
            ModelImporterClipAnimation first = GetTake("walk");
            ModelImporterClipAnimation second = GetTake("walk");
            float start = first.firstFrame;
            float end = first.lastFrame;
            first.lastFrame = start + 12f;
            second.name = "walkEnd";
            second.firstFrame = start + 12f;
            importer.clipAnimations = new[] { GetTake("idle"), first, second };
            importer.SaveAndReimport();
            var options = new ClipOptions();
            options.SetFrames("walkEnd", start + 14f, end - 4f);

            Run(null, options, null);

            AssertDone();
            AssertFrames("walk", start, start + 12f);
            AssertFrames("walkEnd", start + 14f, end - 4f);
        }

        [Test]
        public void Run_ToAloneOnAFirstRun_KeepsTheTakesFirstFrame()
        {
            ModelImporterClipAnimation take = GetTake("walk");
            var options = new ClipOptions();
            options.SetFrames("walk", null, take.lastFrame - 10f);

            Run(null, options, null);

            AssertDone();
            AssertFrames("walk", take.firstFrame, take.lastFrame - 10f);
        }

        [Test]
        public void Run_DecimalFrames_KeepsThem()
        {
            ModelImporterClipAnimation take = GetTake("walk");
            float from = take.firstFrame + 10.5f;
            string text = FormattableString.Invariant($"walk=from:{from}");
            Assert.That(ClipOptions.TryParse(text, out ClipOptions options, out string error), Is.True, error);

            Run(null, options, null);

            AssertDone();
            AssertFrames("walk", from, take.lastFrame);
            ClipReport walk = _report.Clips.Single(clip => clip.Name == "walk");
            Assert.That(walk.FirstFrame, Is.EqualTo(from).Within(_tolerance));
            Assert.That(walk.Length, Is.EqualTo((take.lastFrame - from) / walk.FrameRate).Within(_lengthTolerance));
            Assert.That(_report.Lines,
                Has.Some.Contains(FormattableString.Invariant($"frames {from} to {take.lastFrame} of the take's")));
        }

        [TestCase(0.0009f, true)]
        [TestCase(0.0011f, false)]
        public void Run_LastFrameAboutTheToleranceAboveTheTake_PassesOnlyWithinIt(float excess, bool passes)
        {
            ModelImporterClipAnimation take = GetTake("walk");
            var options = new ClipOptions();
            options.SetFrames("walk", null, take.lastFrame + excess);

            Run(null, options, null);

            Assert.That(_report.Succeeded, Is.EqualTo(passes), _report.Failure);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Run_OptionsWithABracketAfterATrim_PutsBackOnlyWhatTheyDoNotGive(bool givesTheTrimAgain)
        {
            ModelImporterClipAnimation take = GetTake("walk");
            float from = take.firstFrame + 5f;
            float to = take.lastFrame - 10f;
            var options = new ClipOptions();
            options.SetFrames("walk", from, to);
            Run(null, options, null);
            var bracketOptions = new ClipOptions();
            bracketOptions.Set("walk[1]", ClipFlags.Loop);
            if (givesTheTrimAgain)
            {
                bracketOptions.SetFrames("walk", from, to);
            }

            _report = new ModelSetupReport();
            Run(null, bracketOptions, null);

            AssertDone();
            Assert.That(_report.Warnings, Has.Some.Contains("not stored"));
            Assert.That(ImporterUserData.TryGet(GetImporter(_clipsPath).userData, ClipSetup.OptionsUserDataKey,
                out _), Is.False);
            float expectedFrom = givesTheTrimAgain ? from : take.firstFrame;
            float expectedTo = givesTheTrimAgain ? to : take.lastFrame;
            AssertFrames("walk", expectedFrom, expectedTo);

            // With no stored text a later run has nothing to put back.
            _report = new ModelSetupReport();
            Run(null, null, null);

            AssertDone();
            AssertFrames("walk", expectedFrom, expectedTo);
        }

        [Test]
        public void Run_WithoutTheSpeedOfTheLastRun_KeepsTheStatesSpeed()
        {
            var options = new ClipOptions();
            options.SetSpeed("walk", 1.5f);
            Run(null, options, null);
            _report = new ModelSetupReport();

            Run(null, null, null);

            AssertDone();
            Assert.That(LoadController(_clipsPath).layers[0].stateMachine.states
                .Single(child => child.state.name == "walk").state.speed, Is.EqualTo(1.5f));
            Assert.That(_report.Clips.Single(clip => clip.Name == "walk").Speed, Is.Null);
            Assert.That(_report.Lines, Has.None.Contains(", speed "));
        }

        [Test]
        public void Run_SpeedThatWouldRoundToZero_IsWrittenInFull()
        {
            var options = new ClipOptions();
            options.SetSpeed("walk", 0.0004f);

            Run(null, options, null);

            AssertDone();
            Assert.That(_report.Lines, Has.Some.StartsWith("clip 'walk': ").And.EndsWith(", speed 0.0004"));
        }

        private ModelImporterClipAnimation GetTake(string clipName)
        {
            return GetImporter(_clipsPath).defaultClipAnimations.Single(entry => entry.name == clipName);
        }

        private void AssertFrames(string clipName, float firstFrame, float lastFrame)
        {
            ModelImporterClipAnimation clipAnimation =
                GetImporter(_clipsPath).clipAnimations.Single(entry => entry.name == clipName);
            Assert.That(clipAnimation.firstFrame, Is.EqualTo(firstFrame).Within(_tolerance), "firstFrame");
            Assert.That(clipAnimation.lastFrame, Is.EqualTo(lastFrame).Within(_tolerance), "lastFrame");
        }

        private void Run(string avatarModelPath, ClipOptions options, string prefabPath)
        {
            ClipSetup.Run(_clipsPath, avatarModelPath, options, prefabPath, _report);
        }

        private void AssertDone()
        {
            Assert.That(_report.Succeeded, Is.True, _report.Failure);
            Assert.That(_report.Summary, Is.Not.Empty);
            Assert.That(_report.ModelPath, Is.EqualTo(_clipsPath));
        }

        private void AssertFlags(string clipName, ClipFlags flags)
        {
            bool loops = (flags & ClipFlags.Loop) != 0;
            bool blends = (flags & ClipFlags.Blend) != 0;
            bool staysInPlace = (flags & ClipFlags.InPlace) != 0;
            bool isCentred = (flags & ClipFlags.Centred) != 0;

            ModelImporterClipAnimation clipAnimation =
                GetImporter(_clipsPath).clipAnimations.Single(entry => entry.name == clipName);
            Assert.That(clipAnimation.loopTime, Is.EqualTo(loops), "loopTime");
            Assert.That(clipAnimation.loopPose, Is.EqualTo(blends), "loopPose");
            Assert.That(clipAnimation.lockRootRotation, Is.True, "lockRootRotation");
            Assert.That(clipAnimation.keepOriginalOrientation, Is.True, "keepOriginalOrientation");
            Assert.That(clipAnimation.lockRootHeightY, Is.True, "lockRootHeightY");
            Assert.That(clipAnimation.keepOriginalPositionY, Is.True, "keepOriginalPositionY");
            Assert.That(clipAnimation.heightFromFeet, Is.False, "heightFromFeet");
            Assert.That(clipAnimation.lockRootPositionXZ, Is.EqualTo(!staysInPlace), "lockRootPositionXZ");
            Assert.That(clipAnimation.keepOriginalPositionXZ, Is.EqualTo(!isCentred), "keepOriginalPositionXZ");

            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(_clipsPath).OfType<AnimationClip>()
                .Single(entry => entry.name == clipName);
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            Assert.That(clip.isLooping, Is.EqualTo(loops), "isLooping");
            Assert.That(settings.loopTime, Is.EqualTo(loops), "settings.loopTime");
            Assert.That(settings.loopBlend, Is.EqualTo(blends), "settings.loopBlend");
            Assert.That(settings.loopBlendOrientation, Is.True, "settings.loopBlendOrientation");
            Assert.That(settings.keepOriginalOrientation, Is.True, "settings.keepOriginalOrientation");
            Assert.That(settings.loopBlendPositionY, Is.True, "settings.loopBlendPositionY");
            Assert.That(settings.keepOriginalPositionY, Is.True, "settings.keepOriginalPositionY");
            Assert.That(settings.heightFromFeet, Is.False, "settings.heightFromFeet");
            Assert.That(settings.loopBlendPositionXZ, Is.EqualTo(!staysInPlace), "settings.loopBlendPositionXZ");
            Assert.That(settings.keepOriginalPositionXZ, Is.EqualTo(!isCentred), "settings.keepOriginalPositionXZ");

            // Only the walk moves over the ground, and only in place does that movement become root motion.
            bool hasRootMotion = staysInPlace && clipName == "walk";
            Assert.That(clip.averageSpeed.z, hasRootMotion ? Is.GreaterThan(0.5f) : Is.Zero.Within(_speedTolerance),
                "averageSpeed");
        }

        private static string DescribeImporter(string path)
        {
            ModelImporter importer = GetImporter(path);
            var text = new StringBuilder();
            text.AppendLine($"{importer.animationType} {importer.avatarSetup} {importer.sourceAvatar} " +
                            $"{importer.globalScale} {importer.importAnimation} {importer.materialImportMode}");
            foreach (ModelImporterClipAnimation clip in importer.clipAnimations)
            {
                text.AppendLine($"{clip.name} {clip.takeName} {clip.firstFrame} {clip.lastFrame} {clip.loopTime} " +
                                $"{clip.loopPose} {clip.lockRootPositionXZ} {clip.keepOriginalPositionXZ}");
            }

            return text.ToString();
        }

        // Everything about the prefab but the controller of its animator.
        private static string DescribePrefab(string prefabPath)
        {
            var text = new StringBuilder();
            foreach (Component component in Load(prefabPath).GetComponentsInChildren<Component>(true))
            {
                text.AppendLine($"{component.name} {component.GetType().Name}");
                switch (component)
                {
                    case Transform transform:
                        text.AppendLine($"{transform.localPosition} {transform.localRotation} {transform.localScale}");
                        break;
                    case Renderer renderer:
                        text.AppendLine(string.Join(", ", renderer.sharedMaterials.Select(material => material.name)));
                        break;
                    case Animator animator:
                        text.AppendLine($"{animator.avatar} {animator.applyRootMotion}");
                        break;
                }
            }

            return text.ToString();
        }

        private static Vector3 GetHipsPosition(string path)
        {
            return GetImporter(path).humanDescription.skeleton.Single(bone => bone.name == "Hips").position;
        }

        private static ModelImporter GetImporter(string path)
        {
            return (ModelImporter)AssetImporter.GetAtPath(path);
        }

        private static AnimatorController LoadController(string clipModelPath)
        {
            return AssetDatabase.LoadAssetAtPath<AnimatorController>(
                ClipControllerBuilder.GetControllerPath(clipModelPath));
        }

        private static GameObject Load(string path)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
    }
}
