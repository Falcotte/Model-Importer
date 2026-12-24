using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AngryKoala.Models
{
    /// <summary>
    /// Sets up a file of animation clips: its avatar, the settings of each clip, and a controller with them.
    /// </summary>
    internal static class ClipSetup
    {
        internal const string OptionsUserDataKey = "Clips";

        private const string _assetsPrefix = "Assets/";
        private const string _packagesPrefix = "Packages/";
        private const string _previewClipPrefix = "__preview__";
        private const string _numberFormat = "0.###";

        private static readonly char[] _userDataBrackets = { '[', ']' };

        /// <summary>
        /// Without an avatar model the clips file makes its own avatar; without a prefab path no prefab gets the
        /// controller; without options no clip is listed.
        /// </summary>
        public static void Run(string clipModelPath, string avatarModelPath, ClipOptions options, string prefabPath,
            ModelSetupReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            options ??= new ClipOptions();

            if (!TryGetImporter(clipModelPath, report, out ModelImporter importer))
            {
                return;
            }

            bool copiesAvatar = !string.IsNullOrEmpty(avatarModelPath)
                                && !string.Equals(avatarModelPath, clipModelPath, StringComparison.OrdinalIgnoreCase);
            ModelImporter avatarImporter = null;
            Avatar sourceAvatar = null;
            if (copiesAvatar && !TryGetSourceAvatar(avatarModelPath, report, out avatarImporter, out sourceAvatar))
            {
                return;
            }

            bool setsPrefab = !string.IsNullOrEmpty(prefabPath);
            if (setsPrefab && !WrapperPrefab.CheckControllerTarget(prefabPath, report))
            {
                return;
            }

            string controllerPath = ClipControllerBuilder.GetControllerPath(clipModelPath);
            if (!ClipControllerBuilder.CheckTarget(controllerPath, report))
            {
                return;
            }

            report.ModelPath = clipModelPath;
            ApplyRig(importer, avatarImporter, sourceAvatar);
            report.ImportScale = importer.globalScale;

            string avatarOrigin = copiesAvatar ? $"avatar copied from '{avatarModelPath}'" : "own avatar";
            report.Add($"clip model: {clipModelPath}, globalScale {Format(importer.globalScale)}, {avatarOrigin}");

            // A file with a copied avatar holds none of its own, so the source is described.
            AvatarSetup.Describe(copiesAvatar ? avatarModelPath : clipModelPath, report);

            if (!report.IsAvatarValid || !report.IsAvatarHuman)
            {
                report.Fail($"'{clipModelPath}' made no valid human avatar, so its clips cannot be used on a " +
                            "character");
                return;
            }

            if (!TryApplyClips(importer, clipModelPath, options, report, out List<AnimationClip> clips))
            {
                return;
            }

            DescribeClips(clips, options, report);

            if (!CheckHumanMotion(clipModelPath, clips, report))
            {
                return;
            }

            AnimatorController controller = ClipControllerBuilder.Build(controllerPath, clips, report);
            if (controller == null)
            {
                return;
            }

            if (setsPrefab)
            {
                WrapperPrefab.SetController(prefabPath, controller, report);
                if (!report.Succeeded)
                {
                    return;
                }

                report.Add($"prefab: {prefabPath}");
            }

            var clipNames = new List<string>(clips.Count);
            foreach (AnimationClip clip in clips)
            {
                clipNames.Add(clip.name);
            }

            report.Complete($"{Path.GetFileNameWithoutExtension(clipModelPath)} set up with the clips " +
                            $"{string.Join(", ", clipNames)}, controller {controllerPath}");
        }

        /// <summary>
        /// Returns false after <see cref="ModelSetupReport.Fail"/> when no clip is human motion. A copied avatar
        /// that does not fit the file can end in such clips.
        /// </summary>
        internal static bool CheckHumanMotion(string clipModelPath, IReadOnlyList<AnimationClip> clips,
            ModelSetupReport report)
        {
            foreach (AnimationClip clip in clips)
            {
                if (clip.isHumanMotion)
                {
                    return true;
                }
            }

            report.Fail("none of the clips is human motion, so no controller was made; the clips file's import " +
                        "settings and the stored clip options were changed and stay changed: check that " +
                        $"'{clipModelPath}' has the skeleton of the avatar");
            return false;
        }

        private static bool TryGetImporter(string clipModelPath, ModelSetupReport report, out ModelImporter importer)
        {
            importer = null;
            if (clipModelPath != null && clipModelPath.StartsWith(_packagesPrefix, StringComparison.Ordinal))
            {
                report.Fail($"'{clipModelPath}' is inside a package, which is read-only: copy it under Assets first");
                return false;
            }

            if (clipModelPath != null && clipModelPath.StartsWith(_assetsPrefix, StringComparison.Ordinal))
            {
                importer = AssetImporter.GetAtPath(clipModelPath) as ModelImporter;
            }

            if (importer == null)
            {
                report.Fail($"no model at '{clipModelPath}'");
                return false;
            }

            return true;
        }

        private static bool TryGetSourceAvatar(string avatarModelPath, ModelSetupReport report,
            out ModelImporter avatarImporter, out Avatar sourceAvatar)
        {
            sourceAvatar = null;
            avatarImporter = AssetImporter.GetAtPath(avatarModelPath) as ModelImporter;
            if (avatarImporter == null)
            {
                report.Fail($"no model at '{avatarModelPath}'");
                return false;
            }

            sourceAvatar = AvatarSetup.LoadAvatar(avatarModelPath);
            if (sourceAvatar == null || !sourceAvatar.isValid || !sourceAvatar.isHuman)
            {
                report.Fail($"'{avatarModelPath}' has no valid human avatar: set it up as a character first");
                return false;
            }

            return true;
        }

        private static void ApplyRig(ModelImporter importer, ModelImporter avatarImporter, Avatar sourceAvatar)
        {
            ModelImportSettings.ApplyShared(importer);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.importAnimation = true;

            if (sourceAvatar != null)
            {
                // The same character, so the same file units. Assigning the avatar again also copies the source's
                // skeleton again, which changes when the source is resized.
                importer.globalScale = avatarImporter.globalScale;
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = sourceAvatar;
            }
            else
            {
                if (importer.sourceAvatar != null)
                {
                    importer.sourceAvatar = null;
                }

                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                ModelImportSettings.ClearBoneMapping(importer);
            }

            importer.SaveAndReimport();
        }

        private static bool TryApplyClips(ModelImporter importer, string clipModelPath, ClipOptions options,
            ModelSetupReport report, out List<AnimationClip> clips)
        {
            clips = new List<AnimationClip>();
            List<ModelImporterClipAnimation> clipAnimations = GetClipAnimations(importer);
            if (clipAnimations.Count == 0)
            {
                report.Fail($"'{clipModelPath}' holds no animation clip");
                return false;
            }

            foreach (ModelImporterClipAnimation clipAnimation in clipAnimations)
            {
                options.TryGetFlags(clipAnimation.name, out ClipFlags flags);
                ApplyFlags(clipAnimation, flags);
            }

            importer.clipAnimations = clipAnimations.ToArray();
            StoreOptions(importer, options, report);
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            Dictionary<string, AnimationClip> clipsByName = LoadClips(clipModelPath);
            foreach (ModelImporterClipAnimation clipAnimation in clipAnimations)
            {
                if (clipsByName.TryGetValue(clipAnimation.name, out AnimationClip clip))
                {
                    clips.Add(clip);
                }
            }

            if (clips.Count == 0)
            {
                report.Fail($"'{clipModelPath}' imported no animation clip");
                return false;
            }

            // Against the imported clips: the settings may still name a take that the file no longer has.
            foreach (string clipName in options.ClipNames)
            {
                if (!clips.Exists(clip => clip.name == clipName))
                {
                    report.Warn($"the clip options list '{clipName}', but '{clipModelPath}' has no clip of that name");
                }
            }

            return true;
        }

        // So that the window can offer them again for this file.
        private static void StoreOptions(ModelImporter importer, ClipOptions options, ModelSetupReport report)
        {
            string text = options.ToText();
            if (text.IndexOfAny(_userDataBrackets) >= 0)
            {
                importer.userData = ImporterUserData.Remove(importer.userData, OptionsUserDataKey);
                report.Warn("the clip options hold '[' or ']', so they are not stored with the clips file");
                return;
            }

            importer.userData = ImporterUserData.Set(importer.userData, OptionsUserDataKey, text);
        }

        // The settings that are there are kept, with the default entry of every take that they do not have.
        private static List<ModelImporterClipAnimation> GetClipAnimations(ModelImporter importer)
        {
            var clipAnimations = new List<ModelImporterClipAnimation>(importer.clipAnimations);
            var takeNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (ModelImporterClipAnimation clipAnimation in clipAnimations)
            {
                takeNames.Add(clipAnimation.takeName);
            }

            foreach (ModelImporterClipAnimation clipAnimation in importer.defaultClipAnimations)
            {
                if (!takeNames.Contains(clipAnimation.takeName))
                {
                    clipAnimations.Add(clipAnimation);
                }
            }

            return clipAnimations;
        }

        // Turning and height always stay in the pose.
        private static void ApplyFlags(ModelImporterClipAnimation clipAnimation, ClipFlags flags)
        {
            clipAnimation.loopTime = (flags & ClipFlags.Loop) != 0;
            clipAnimation.loopPose = (flags & ClipFlags.Blend) != 0;
            clipAnimation.lockRootRotation = true;
            clipAnimation.keepOriginalOrientation = true;
            clipAnimation.lockRootHeightY = true;
            clipAnimation.keepOriginalPositionY = true;
            clipAnimation.heightFromFeet = false;
            clipAnimation.lockRootPositionXZ = (flags & ClipFlags.InPlace) == 0;
            clipAnimation.keepOriginalPositionXZ = (flags & ClipFlags.Centred) == 0;
        }

        private static void DescribeClips(IReadOnlyList<AnimationClip> clips, ClipOptions options,
            ModelSetupReport report)
        {
            foreach (AnimationClip clip in clips)
            {
                options.TryGetFlags(clip.name, out ClipFlags flags);
                string flagsText = ClipOptions.GetFlagsText(flags);

                report.AddClip(new ClipReport(clip.name, clip.length, clip.frameRate, clip.isHumanMotion,
                    clip.isLooping, flags));
                report.Add($"clip '{clip.name}': {Format(clip.length)} s at {Format(clip.frameRate)} fps, human " +
                           $"motion {clip.isHumanMotion}, loop {clip.isLooping}, flags " +
                           $"{(flagsText.Length == 0 ? "none" : flagsText)}");

                if (!clip.isHumanMotion)
                {
                    report.Warn($"the clip '{clip.name}' is not human motion, so it does not play on other " +
                                "characters");
                }
            }
        }

        private static Dictionary<string, AnimationClip> LoadClips(string clipModelPath)
        {
            var clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(clipModelPath))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith(_previewClipPrefix, StringComparison.Ordinal))
                {
                    clips[clip.name] = clip;
                }
            }

            return clips;
        }

        private static string Format(float value)
        {
            return value.ToString(_numberFormat, CultureInfo.InvariantCulture);
        }
    }
}
