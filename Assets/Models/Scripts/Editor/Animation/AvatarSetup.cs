using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AngryKoala.Models
{
    /// <summary>
    /// The avatar of a model.
    /// </summary>
    internal static class AvatarSetup
    {
        public static Avatar LoadAvatar(string modelPath)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
            {
                if (asset is Avatar avatar)
                {
                    return avatar;
                }
            }

            return null;
        }

        /// <summary>
        /// Puts what the avatar is into the report. The importer has to be the one of the model as imported.
        /// </summary>
        public static void Describe(string modelPath, ModelImporter importer, ModelSetupReport report)
        {
            if (importer == null)
            {
                throw new ArgumentNullException(nameof(importer));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            Avatar avatar = LoadAvatar(modelPath);
            report.HasAvatar = avatar != null;
            report.IsAvatarValid = avatar != null && avatar.isValid;
            report.IsAvatarHuman = avatar != null && avatar.isHuman;
            report.HumanBoneCount = avatar != null ? importer.humanDescription.human.Length : 0;

            if (avatar == null)
            {
                report.Add("avatar: none");
                return;
            }

            report.Add($"avatar: '{avatar.name}', valid {avatar.isValid}, human {avatar.isHuman}, human bones " +
                       $"mapped {report.HumanBoneCount}");
        }
    }
}
