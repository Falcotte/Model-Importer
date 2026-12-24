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
        /// Puts what the avatar is into the report. The human bones are counted on the avatar: the importer holds
        /// the mapping only while it is in memory from an import.
        /// </summary>
        public static void Describe(string modelPath, ModelSetupReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            Avatar avatar = LoadAvatar(modelPath);
            report.HasAvatar = avatar != null;
            report.IsAvatarValid = avatar != null && avatar.isValid;
            report.IsAvatarHuman = avatar != null && avatar.isHuman;
            report.HumanBoneCount = avatar != null ? avatar.humanDescription.human.Length : 0;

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
