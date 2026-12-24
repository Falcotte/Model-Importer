using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class ClipControllerBuilderTests
    {
        private TestAssets _testAssets;
        private ModelSetupReport _report;
        private string _controllerPath;

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _report = new ModelSetupReport();
            _controllerPath = $"{_testAssets.Folder}/Clips.controller";
        }

        [TearDown]
        public void TearDown()
        {
            _testAssets.Dispose();
            TestAssets.AssertNoneLeft();
        }

        [Test]
        public void GetControllerPath_ClipModel_IsBesideItUnderItsName()
        {
            Assert.That(ClipControllerBuilder.GetControllerPath("Assets/Models Here/Figure.v2.fbx"),
                Is.EqualTo("Assets/Models Here/Figure.v2.controller"));
        }

        [Test]
        public void Build_NewController_HasOneStatePerClipWithoutTransitions()
        {
            List<AnimationClip> clips = CreateClips("walk", "idle");

            ClipControllerBuilder.Build(_controllerPath, clips, _report);

            Assert.That(_report.Succeeded, Is.True, _report.Failure);
            Assert.That(_report.ControllerPath, Is.EqualTo(_controllerPath));
            AnimatorStateMachine stateMachine = LoadStateMachine();
            Assert.That(stateMachine.states.Select(child => child.state.name),
                Is.EquivalentTo(new[] { "walk", "idle" }));
            Assert.That(stateMachine.anyStateTransitions, Is.Empty);
            foreach (ChildAnimatorState child in stateMachine.states)
            {
                Assert.That(child.state.transitions, Is.Empty);
                Assert.That(child.state.motion.name, Is.EqualTo(child.state.name));
            }

            Assert.That(stateMachine.defaultState.name, Is.EqualTo("idle"));
        }

        [Test]
        public void Build_NoIdleClip_MakesTheFirstTheDefault()
        {
            ClipControllerBuilder.Build(_controllerPath, CreateClips("walk", "run"), _report);

            Assert.That(LoadStateMachine().defaultState.name, Is.EqualTo("walk"));
        }

        [Test]
        public void Build_ExistingController_KeepsWhatWasAddedToIt()
        {
            List<AnimationClip> clips = CreateClips("idle", "walk", "run");
            AnimatorController controller =
                ClipControllerBuilder.Build(_controllerPath, clips.GetRange(0, 2), _report);
            string guid = AssetDatabase.AssetPathToGUID(_controllerPath);
            controller.AddParameter("speed", AnimatorControllerParameterType.Float);
            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
            AnimatorState idle = FindState(stateMachine, "idle");
            AnimatorState walk = FindState(stateMachine, "walk");
            idle.AddTransition(walk);
            walk.speed = 2f;
            walk.motion = null;
            stateMachine.AddState("extra");
            stateMachine.defaultState = walk;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            ClipControllerBuilder.Build(_controllerPath, clips, _report);

            AssetDatabase.ImportAsset(_controllerPath, ImportAssetOptions.ForceUpdate);
            Assert.That(AssetDatabase.AssetPathToGUID(_controllerPath), Is.EqualTo(guid));
            var reloaded = AssetDatabase.LoadAssetAtPath<AnimatorController>(_controllerPath);
            Assert.That(reloaded.parameters.Select(parameter => parameter.name), Is.EqualTo(new[] { "speed" }));
            stateMachine = reloaded.layers[0].stateMachine;
            Assert.That(stateMachine.states.Select(child => child.state.name),
                Is.EquivalentTo(new[] { "idle", "walk", "run", "extra" }));
            Assert.That(FindState(stateMachine, "idle").transitions.Length, Is.EqualTo(1));
            Assert.That(FindState(stateMachine, "walk").speed, Is.EqualTo(2f));
            Assert.That(FindState(stateMachine, "walk").motion, Is.EqualTo(clips[1]));
            Assert.That(FindState(stateMachine, "run").motion, Is.EqualTo(clips[2]));
            Assert.That(stateMachine.defaultState.name, Is.EqualTo("walk"));
        }

        [Test]
        public void Build_StateMovedIntoASubStateMachine_IsNotAddedAgain()
        {
            List<AnimationClip> clips = CreateClips("idle");
            AnimatorController controller = ClipControllerBuilder.Build(_controllerPath, clips, _report);
            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
            stateMachine.RemoveState(FindState(stateMachine, "idle"));
            stateMachine.AddStateMachine("group").AddState("idle");

            ClipControllerBuilder.Build(_controllerPath, clips, _report);

            stateMachine = LoadStateMachine();
            Assert.That(stateMachine.states, Is.Empty);
            AnimatorState moved = stateMachine.stateMachines[0].stateMachine.states[0].state;
            Assert.That(moved.motion, Is.EqualTo(clips[0]));
        }

        [Test]
        public void Build_ClipNameWithADot_IsNotAddedTwice()
        {
            List<AnimationClip> clips = CreateClips("turn.left");

            ClipControllerBuilder.Build(_controllerPath, clips, _report);
            ClipControllerBuilder.Build(_controllerPath, clips, _report);

            Assert.That(LoadStateMachine().states.Length, Is.EqualTo(1));
            Assert.That(LoadStateMachine().states[0].state.motion, Is.EqualTo(clips[0]));
        }

        [Test]
        public void Build_StateWithABlendTree_LeavesItAndSaysSo()
        {
            List<AnimationClip> clips = CreateClips("idle", "walk");
            AnimatorController controller = ClipControllerBuilder.Build(_controllerPath, clips, _report);
            var blendTree = new BlendTree { name = "blend" };
            AssetDatabase.AddObjectToAsset(blendTree, controller);
            FindState(controller.layers[0].stateMachine, "walk").motion = blendTree;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            var report = new ModelSetupReport();

            ClipControllerBuilder.Build(_controllerPath, clips, report);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(FindState(LoadStateMachine(), "walk").motion, Is.EqualTo(blendTree));
            Assert.That(FindState(LoadStateMachine(), "idle").motion, Is.EqualTo(clips[0]));
            Assert.That(report.Lines, Has.Some.Contains("the state 'walk' holds a BlendTree"));
        }

        [Test]
        public void Build_StateWithAClipOfAnotherAsset_KeepsItAndSaysSo()
        {
            List<AnimationClip> clips = CreateClips("idle", "walk");
            AnimationClip foreignClip = CreateClips("limp")[0];
            AnimatorController controller = ClipControllerBuilder.Build(_controllerPath, clips, _report);
            FindState(controller.layers[0].stateMachine, "walk").motion = foreignClip;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            var report = new ModelSetupReport();

            ClipControllerBuilder.Build(_controllerPath, clips, report);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(FindState(LoadStateMachine(), "walk").motion, Is.EqualTo(foreignClip));
            Assert.That(FindState(LoadStateMachine(), "idle").motion, Is.EqualTo(clips[0]));
            Assert.That(report.Lines, Has.Some.Contains("the state 'walk' keeps the clip 'limp'"));
        }

        [Test]
        public void Build_SpeedInTheOptions_SetsItOnTheStatesOfThatClip()
        {
            List<AnimationClip> clips = CreateClips("idle", "turn.left");
            var options = new ClipOptions();
            options.SetSpeed("turn.left", 1.5f);

            ClipControllerBuilder.Build(_controllerPath, clips, _report, options);

            AssetDatabase.ImportAsset(_controllerPath, ImportAssetOptions.ForceUpdate);
            Assert.That(FindState(LoadStateMachine(), "turn_left").speed, Is.EqualTo(1.5f));
            Assert.That(FindState(LoadStateMachine(), "idle").speed, Is.EqualTo(1f));
        }

        [Test]
        public void Build_NoSpeedInTheOptions_KeepsTheSpeedThatWasSet()
        {
            List<AnimationClip> clips = CreateClips("idle", "walk");
            AnimatorController controller = ClipControllerBuilder.Build(_controllerPath, clips, _report);
            FindState(controller.layers[0].stateMachine, "walk").speed = 2f;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            var options = new ClipOptions();
            options.Set("walk", ClipFlags.Loop);
            options.SetSpeed("idle", 3f);

            ClipControllerBuilder.Build(_controllerPath, clips, _report, options);

            AssetDatabase.ImportAsset(_controllerPath, ImportAssetOptions.ForceUpdate);
            Assert.That(FindState(LoadStateMachine(), "walk").speed, Is.EqualTo(2f));
            Assert.That(FindState(LoadStateMachine(), "idle").speed, Is.EqualTo(3f));
        }

        [Test]
        public void Build_SpeedForAStateThatIsLeftAlone_KeepsItsSpeed()
        {
            List<AnimationClip> clips = CreateClips("idle", "walk");
            AnimationClip foreignClip = CreateClips("limp")[0];
            AnimatorController controller = ClipControllerBuilder.Build(_controllerPath, clips, _report);
            var blendTree = new BlendTree { name = "blend" };
            AssetDatabase.AddObjectToAsset(blendTree, controller);
            FindState(controller.layers[0].stateMachine, "idle").motion = blendTree;
            FindState(controller.layers[0].stateMachine, "walk").motion = foreignClip;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            var options = new ClipOptions();
            options.SetSpeed("idle", 3f);
            options.SetSpeed("walk", 3f);

            ClipControllerBuilder.Build(_controllerPath, clips, _report, options);

            Assert.That(FindState(LoadStateMachine(), "idle").speed, Is.EqualTo(1f));
            Assert.That(FindState(LoadStateMachine(), "walk").speed, Is.EqualTo(1f));
        }

        [Test]
        public void CheckTarget_NothingOrAController_CanBeUsed()
        {
            Assert.That(ClipControllerBuilder.CheckTarget(_controllerPath, _report), Is.True);

            ClipControllerBuilder.Build(_controllerPath, CreateClips("idle"), _report);

            Assert.That(ClipControllerBuilder.CheckTarget(_controllerPath, _report), Is.True);
            Assert.That(_report.Succeeded, Is.True, _report.Failure);
        }

        [Test]
        public void Build_OtherAssetAtThePath_FailsAndKeepsIt()
        {
            AssetDatabase.CreateAsset(new AnimationClip(), _controllerPath);

            AnimatorController controller = ClipControllerBuilder.Build(_controllerPath, CreateClips("idle"), _report);

            Assert.That(controller, Is.Null);
            Assert.That(_report.Failure, Does.Contain("not replaced"));
            Assert.That(AssetDatabase.LoadAssetAtPath<AnimationClip>(_controllerPath), Is.Not.Null);
        }

        private List<AnimationClip> CreateClips(params string[] names)
        {
            var clips = new List<AnimationClip>(names.Length);
            foreach (string name in names)
            {
                var clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, $"{_testAssets.Folder}/{name}.anim");
                clips.Add(clip);
            }

            return clips;
        }

        private AnimatorStateMachine LoadStateMachine()
        {
            return AssetDatabase.LoadAssetAtPath<AnimatorController>(_controllerPath).layers[0].stateMachine;
        }

        private static AnimatorState FindState(AnimatorStateMachine stateMachine, string name)
        {
            return stateMachine.states.Single(child => child.state.name == name).state;
        }
    }
}
