using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// The controller of a clips file: one state per clip, named after it, and no transitions. A controller that
    /// exists is kept, with only the missing states added and the motions of the matching ones set. A matching
    /// state that holds something other than a clip, or a clip of another file, keeps it. A state gets a speed only
    /// when the clip options give one.
    /// </summary>
    internal static class ClipControllerBuilder
    {
        private const string _controllerExtension = ".controller";
        private const string _idleClipName = "idle";
        private const string _layerName = "Base Layer";

        // A state name may not hold a dot, Unity writes an underscore in its place.
        private const char _dot = '.';
        private const char _dotReplacement = '_';

        public static string GetControllerPath(string clipModelPath)
        {
            if (clipModelPath == null)
            {
                throw new ArgumentNullException(nameof(clipModelPath));
            }

            return Path.ChangeExtension(clipModelPath, _controllerExtension);
        }

        /// <summary>
        /// Returns false after <see cref="ModelSetupReport.Fail"/> when what is at the path cannot be used as the
        /// controller. Changes nothing, so it can be asked before anything else is changed.
        /// </summary>
        public static bool CheckTarget(string controllerPath, ModelSetupReport report)
        {
            if (controllerPath == null)
            {
                throw new ArgumentNullException(nameof(controllerPath));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (!IsTaken(controllerPath)
                || AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
            {
                return true;
            }

            FailOnTarget(controllerPath, report);
            return false;
        }

        /// <summary>
        /// Returns null after <see cref="ModelSetupReport.Fail"/>.
        /// </summary>
        public static AnimatorController Build(string controllerPath, IReadOnlyList<AnimationClip> clips,
            ModelSetupReport report, ClipOptions options = null)
        {
            if (controllerPath == null)
            {
                throw new ArgumentNullException(nameof(controllerPath));
            }

            if (clips == null)
            {
                throw new ArgumentNullException(nameof(clips));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            AnimatorController controller = LoadOrCreate(controllerPath);
            if (controller == null)
            {
                FailOnTarget(controllerPath, report);
                return null;
            }

            if (controller.layers.Length == 0)
            {
                controller.AddLayer(_layerName);
            }

            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
            bool needsDefaultState = stateMachine.defaultState == null;

            var statesByName = new Dictionary<string, List<AnimatorState>>(StringComparer.Ordinal);
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                CollectStates(layer.stateMachine, statesByName);
            }

            AnimatorState defaultState = null;
            foreach (AnimationClip clip in clips)
            {
                string stateName = clip.name.Replace(_dot, _dotReplacement);
                if (!statesByName.TryGetValue(stateName, out List<AnimatorState> states))
                {
                    states = new List<AnimatorState> { stateMachine.AddState(stateName) };
                    statesByName.Add(stateName, states);
                }

                foreach (AnimatorState state in states)
                {
                    // Anything but a clip, such as a blend tree, was put there by someone and is worth keeping.
                    if (state.motion != null && state.motion is not AnimationClip)
                    {
                        report.Add($"controller: the state '{state.name}' holds a {state.motion.GetType().Name}, " +
                                   "not a clip, so it is left as it is");
                        continue;
                    }

                    // So is a clip of another file: someone gave the state that one.
                    if (state.motion != null
                        && AssetDatabase.GetAssetPath(state.motion) != AssetDatabase.GetAssetPath(clip))
                    {
                        report.Add($"controller: the state '{state.name}' keeps the clip '{state.motion.name}' of " +
                                   $"'{AssetDatabase.GetAssetPath(state.motion)}'");
                        continue;
                    }

                    if (state.motion != clip)
                    {
                        state.motion = clip;
                        EditorUtility.SetDirty(state);
                    }

                    if (options != null && options.TryGetSpeed(clip.name, out float speed))
                    {
                        state.speed = speed;
                        EditorUtility.SetDirty(state);
                    }
                }

                if (defaultState == null || clip.name == _idleClipName)
                {
                    defaultState = states[0];
                }
            }

            if (needsDefaultState && defaultState != null)
            {
                stateMachine.defaultState = defaultState;
            }

            EditorUtility.SetDirty(stateMachine);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);

            report.ControllerPath = controllerPath;
            string defaultName = stateMachine.defaultState != null ? stateMachine.defaultState.name : string.Empty;
            report.Add($"controller: {controllerPath}, default state '{defaultName}'");
            return controller;
        }

        private static void FailOnTarget(string controllerPath, ModelSetupReport report)
        {
            report.Fail($"'{controllerPath}' cannot be used as the animator controller, and what is there is " +
                        "not replaced");
        }

        private static bool IsTaken(string controllerPath)
        {
            return File.Exists(controllerPath) || Directory.Exists(controllerPath);
        }

        private static AnimatorController LoadOrCreate(string controllerPath)
        {
            if (IsTaken(controllerPath))
            {
                return AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            }

            return AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }

        private static void CollectStates(AnimatorStateMachine stateMachine,
            Dictionary<string, List<AnimatorState>> statesByName)
        {
            if (stateMachine == null)
            {
                return;
            }

            foreach (ChildAnimatorState child in stateMachine.states)
            {
                if (!statesByName.TryGetValue(child.state.name, out List<AnimatorState> states))
                {
                    states = new List<AnimatorState>();
                    statesByName.Add(child.state.name, states);
                }

                states.Add(child.state);
            }

            foreach (ChildAnimatorStateMachine child in stateMachine.stateMachines)
            {
                CollectStates(child.stateMachine, statesByName);
            }
        }
    }
}
