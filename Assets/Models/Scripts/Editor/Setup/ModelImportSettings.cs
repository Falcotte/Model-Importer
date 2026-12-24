using System;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// The import settings of a model. The importer is only changed; saving and reimporting is left to the caller.
    /// </summary>
    internal static class ModelImportSettings
    {
        // A size this close to the wanted one is kept, so that rounding does not move the scale on every run.
        private const float _sizeTolerance = 0.00001f;

        /// <summary>
        /// Returns false after <see cref="ModelSetupReport.Fail"/>, with the importer unchanged.
        /// </summary>
        public static bool Apply(ModelImporter importer, ModelSetupOptions options, ModelMeasurement.Result measured,
            ModelSetupReport report)
        {
            if (importer == null)
            {
                throw new ArgumentNullException(nameof(importer));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            float scale = importer.globalScale;
            if (options.Size > 0f)
            {
                float current = GetMeasure(measured.Bounds.size, options.SizeAxis);
                if (current <= 0f)
                {
                    string axis = options.SizeAxis.ToString().ToLowerInvariant();
                    report.Fail($"size: the model measures 0 along sizeAxis {axis}, so it cannot be scaled");
                    return false;
                }

                if (Mathf.Abs(current - options.Size) > options.Size * _sizeTolerance)
                {
                    scale *= options.Size / current;
                }
            }

            ApplyShared(importer);

            switch (options.Kind)
            {
                case ModelKind.Character:
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    ClearBoneMapping(importer);
                    break;
                default:
                    importer.animationType = ModelImporterAnimationType.None;
                    importer.importAnimation = false;
                    break;
            }

            importer.globalScale = scale;
            return true;
        }

        /// <summary>
        /// The settings that a model and a file of its clips have in common.
        /// </summary>
        public static void ApplyShared(ModelImporter importer)
        {
            if (importer == null)
            {
                throw new ArgumentNullException(nameof(importer));
            }

            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
        }

        /// <summary>
        /// Empties the bone mapping and the skeleton of a file that makes its own avatar, so that the next import
        /// works them out from the file. Unity stores both once the settings are saved a second time, and from then
        /// on builds the avatar from that copy, also under a regenerated file with another skeleton.
        /// </summary>
        public static void ClearBoneMapping(ModelImporter importer)
        {
            if (importer == null)
            {
                throw new ArgumentNullException(nameof(importer));
            }

            HumanDescription description = importer.humanDescription;
            description.human = Array.Empty<HumanBone>();
            description.skeleton = Array.Empty<SkeletonBone>();
            importer.humanDescription = description;
            importer.autoGenerateAvatarMappingIfUnspecified = true;
        }

        private static float GetMeasure(Vector3 size, SizeAxis sizeAxis)
        {
            return sizeAxis switch
            {
                SizeAxis.Width => size.x,
                SizeAxis.Depth => size.z,
                SizeAxis.Largest => Mathf.Max(size.x, size.y, size.z),
                _ => size.y
            };
        }
    }
}
