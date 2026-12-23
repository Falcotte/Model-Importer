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
    /// state that holds something other than a clip keeps it.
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
        /// Returns null after <see cref="ModelSetupReport.Fail"/>.
        /// </summary>
        public static AnimatorController Build(string controllerPath, IReadOnlyList<AnimationClip> clips,
            ModelSetupReport report)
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
                report.Fail($"'{controllerPath}' cannot be used as the animator controller, and what is there is " +
                            "not replaced");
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

                    if (state.motion != clip)
                    {
                        state.motion = clip;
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

        private static AnimatorController LoadOrCreate(string controllerPath)
        {
            if (File.Exists(controllerPath))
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
