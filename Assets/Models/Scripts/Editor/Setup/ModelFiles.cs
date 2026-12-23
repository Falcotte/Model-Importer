using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace AngryKoala.Models
{
    /// <summary>
    /// Brings a file from anywhere on disk into the project, with the textures folder of a model file.
    /// </summary>
    internal static class ModelFiles
    {
        private const string _assetsPrefix = "Assets/";
        private const string _packagesPrefix = "Packages/";
        private const string _textureFolderExtension = ".fbm";
        private const string _metaExtension = ".meta";
        private const string _hiddenPrefix = ".";
        private const string _hiddenSuffix = "~";

        private static readonly string[] _modelExtensions = { ".fbx", ".glb", ".obj" };
        private static readonly char[] _separators = { '/', '\\' };

        /// <summary>
        /// Checks every file before the first is copied, and never replaces one. A file that is there with the same
        /// bytes is left as it is.
        /// </summary>
        public static void Copy(string sourceFilePath, string targetFolder, string newName, ModelSetupReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            try
            {
                CopyChecked(sourceFilePath, targetFolder, newName, report);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException
                                              || exception is ArgumentException
                                              || exception is NotSupportedException)
            {
                report.Fail($"copying '{sourceFilePath}' to '{targetFolder}' did not work: {exception.Message}");
            }
        }

        private static void CopyChecked(string sourceFilePath, string targetFolder, string newName,
            ModelSetupReport report)
        {
            if (string.IsNullOrEmpty(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                report.Fail($"no file at '{sourceFilePath}'");
                return;
            }

            if (!TryGetFolder(targetFolder, report, out string folder)
                || !TryGetName(sourceFilePath, newName, report, out string name))
            {
                return;
            }

            List<(string Source, string Target)> files = ListFiles(sourceFilePath, folder, name);
            if (!CheckTargets(files, report, out HashSet<string> presentTargets))
            {
                return;
            }

            try
            {
                CopyFiles(files, presentTargets, report);
            }
            finally
            {
                AssetDatabase.Refresh();
            }

            string modelPath = files[0].Target;
            if (IsModelFile(modelPath))
            {
                report.ModelPath = modelPath;
            }

            report.Complete($"{files.Count - presentTargets.Count} files copied to {folder}, " +
                            $"{presentTargets.Count} already there, main file {modelPath}");
        }

        private static bool TryGetFolder(string targetFolder, ModelSetupReport report, out string folder)
        {
            folder = (targetFolder ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            if (folder.StartsWith(_packagesPrefix, StringComparison.Ordinal))
            {
                report.Fail($"'{targetFolder}' is inside a package, which is read-only: give a folder under " +
                            _assetsPrefix);
                return false;
            }

            if (!folder.StartsWith(_assetsPrefix, StringComparison.Ordinal))
            {
                report.Fail($"the target folder must start with {_assetsPrefix}, not '{targetFolder}'");
                return false;
            }

            foreach (string part in folder.Split('/'))
            {
                if (!IsImportedName(part))
                {
                    report.Fail($"the target folder '{targetFolder}' has a part '{part}' that is not a folder Unity " +
                                "imports");
                    return false;
                }
            }

            return true;
        }

        private static bool TryGetName(string sourceFilePath, string newName, ModelSetupReport report,
            out string name)
        {
            string extension = Path.GetExtension(sourceFilePath);
            name = Path.GetFileNameWithoutExtension(sourceFilePath);
            if (string.Equals(extension, _metaExtension, StringComparison.OrdinalIgnoreCase))
            {
                report.Fail($"'{sourceFilePath}' is a meta file, Unity makes those itself");
                return false;
            }

            if (!string.IsNullOrEmpty(newName))
            {
                if (newName.IndexOfAny(_separators) >= 0 || Path.HasExtension(newName))
                {
                    report.Fail($"the new name must be a file name without a folder or an extension, not " +
                                $"'{newName}'");
                    return false;
                }

                name = newName;
            }

            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !IsImportedName(name + extension))
            {
                report.Fail($"'{name + extension}' is not a file name Unity imports");
                return false;
            }

            return true;
        }

        // Unity skips names that start with a dot or end with a tilde, and Windows drops a dot or space at the end.
        internal static bool IsImportedName(string name)
        {
            return name.Length > 0
                   && !name.StartsWith(_hiddenPrefix, StringComparison.Ordinal)
                   && !name.EndsWith(_hiddenSuffix, StringComparison.Ordinal)
                   && !name.EndsWith(".", StringComparison.Ordinal)
                   && !name.EndsWith(" ", StringComparison.Ordinal);
        }

        // The main file first, then the files of its textures folder.
        private static List<(string Source, string Target)> ListFiles(string sourceFilePath, string folder,
            string name)
        {
            string sourcePath = Path.GetFullPath(sourceFilePath);
            var files = new List<(string Source, string Target)>
            {
                (sourcePath, $"{folder}/{name}{Path.GetExtension(sourcePath)}")
            };

            if (!IsModelFile(sourcePath))
            {
                return files;
            }

            string textureFolder = Path.ChangeExtension(sourcePath, _textureFolderExtension);
            if (!Directory.Exists(textureFolder))
            {
                return files;
            }

            string[] textures = Directory.GetFiles(textureFolder, "*", SearchOption.AllDirectories);
            Array.Sort(textures, StringComparer.Ordinal);
            foreach (string texture in textures)
            {
                // A copied meta file would give two assets one identity.
                if (string.Equals(Path.GetExtension(texture), _metaExtension, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string relativePath = texture.Substring(textureFolder.Length + 1).Replace('\\', '/');
                files.Add((texture, $"{folder}/{name}{_textureFolderExtension}/{relativePath}"));
            }

            return files;
        }

        private static bool CheckTargets(List<(string Source, string Target)> files, ModelSetupReport report,
            out HashSet<string> presentTargets)
        {
            presentTargets = new HashSet<string>(StringComparer.Ordinal);
            var differentTargets = new List<string>();

            foreach ((string source, string target) in files)
            {
                if (string.Equals(source, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                {
                    report.Fail($"'{source}' is in the target place already, there is nothing to copy");
                    return false;
                }

                if (Directory.Exists(target))
                {
                    report.Fail($"'{target}' is a folder, so no file can be copied there");
                    return false;
                }

                for (string parent = Path.GetDirectoryName(target); !string.IsNullOrEmpty(parent);
                     parent = Path.GetDirectoryName(parent))
                {
                    if (File.Exists(parent))
                    {
                        report.Fail($"'{parent.Replace('\\', '/')}' is a file, so no folder can be made there");
                        return false;
                    }
                }

                if (!File.Exists(target))
                {
                    continue;
                }

                if (HaveSameBytes(source, target))
                {
                    presentTargets.Add(target);
                }
                else
                {
                    differentTargets.Add($"'{target}'");
                }
            }

            if (differentTargets.Count > 0)
            {
                report.Fail($"there is another file already at {string.Join(", ", differentTargets)}, so nothing was " +
                            "copied: give another name or folder");
                return false;
            }

            return true;
        }

        private static void CopyFiles(List<(string Source, string Target)> files, HashSet<string> presentTargets,
            ModelSetupReport report)
        {
            foreach ((string source, string target) in files)
            {
                if (presentTargets.Contains(target))
                {
                    report.Add($"already there with the same bytes: {target}");
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(source, target);
                    report.Add($"copied: {target}");
                }

                report.AddCopiedPath(target);
            }
        }

        private static bool HaveSameBytes(string firstPath, string secondPath)
        {
            if (new FileInfo(firstPath).Length != new FileInfo(secondPath).Length)
            {
                return false;
            }

            return File.ReadAllBytes(firstPath).AsSpan().SequenceEqual(File.ReadAllBytes(secondPath));
        }

        private static bool IsModelFile(string path)
        {
            string extension = Path.GetExtension(path);
            return Array.Exists(_modelExtensions,
                modelExtension => string.Equals(extension, modelExtension, StringComparison.OrdinalIgnoreCase));
        }
    }
}
