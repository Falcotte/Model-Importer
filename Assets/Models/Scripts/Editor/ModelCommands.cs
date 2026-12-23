using System;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// The entry points of <see cref="ModelSetup"/> with text in and text out, for an agent. A method never throws:
    /// the last line of what it returns is "RESULT: DONE ..." or "RESULT: FAILED ...". With a report path the same
    /// text is written there as well.
    /// </summary>
    public static class ModelCommands
    {
        private const char _sizeSeparator = ',';
        private const int _sizeNumberCount = 3;

        public static string SetUpModel(string modelPath, string options, string reportPath)
        {
            return Run(reportPath, () =>
            {
                if (string.IsNullOrEmpty(modelPath))
                {
                    return CreateFailedReport("modelPath is missing: give the asset path of a model");
                }

                if (!ModelSetupOptions.TryParse(options, out ModelSetupOptions parsedOptions, out string error))
                {
                    return CreateFailedReport($"options: {error}");
                }

                return ModelSetup.SetUp(modelPath, parsedOptions);
            });
        }

        public static string SetUpClips(string clipModelPath, string avatarModelPath, string clipOptions,
            string prefabPath, string reportPath)
        {
            return Run(reportPath, () =>
            {
                if (string.IsNullOrEmpty(clipModelPath))
                {
                    return CreateFailedReport("clipModelPath is missing: give the asset path of a clips file");
                }

                if (!ClipOptions.TryParse(clipOptions, out ClipOptions parsedOptions, out string error))
                {
                    return CreateFailedReport($"clipOptions: {error}");
                }

                return ModelSetup.SetUpClips(clipModelPath, avatarModelPath, parsedOptions, prefabPath);
            });
        }

        /// <summary>
        /// The size is "x,y,z" in metres: width, height and depth.
        /// </summary>
        public static string CreatePlaceholder(string prefabPath, string size, string reportPath)
        {
            return Run(reportPath, () =>
            {
                if (string.IsNullOrEmpty(prefabPath))
                {
                    return CreateFailedReport("prefabPath is missing: give an asset path ending in .prefab");
                }

                if (!TryParseSize(size, out Vector3 parsedSize))
                {
                    return CreateFailedReport($"size must be x,y,z in metres, each above 0, not '{size}'");
                }

                return ModelSetup.CreatePlaceholder(prefabPath, parsedSize);
            });
        }

        public static string CopyIntoProject(string sourceFilePath, string targetFolder, string newName,
            string reportPath)
        {
            return Run(reportPath, () =>
            {
                if (string.IsNullOrEmpty(sourceFilePath))
                {
                    return CreateFailedReport("sourceFilePath is missing: give the path of a file on disk");
                }

                if (string.IsNullOrEmpty(targetFolder))
                {
                    return CreateFailedReport("targetFolder is missing: give a folder under Assets/");
                }

                return ModelSetup.CopyIntoProject(sourceFilePath, targetFolder, newName);
            });
        }

        private static string Run(string reportPath, Func<ModelSetupReport> run)
        {
            ModelSetupReport report;
            try
            {
                report = run.Invoke();
            }
            catch (Exception exception)
            {
                report = CreateFailedReport($"unexpected error ({exception.GetType().Name}: {exception.Message})");
                Debug.LogException(exception);
            }

            if (!string.IsNullOrEmpty(reportPath))
            {
                try
                {
                    report.WriteTo(reportPath);
                }
                catch (Exception exception)
                {
                    report.Warn($"the report could not be written to '{reportPath}': {exception.Message}");
                }
            }

            return report.ToText();
        }

        private static ModelSetupReport CreateFailedReport(string failure)
        {
            var report = new ModelSetupReport();
            report.Fail(failure);
            return report;
        }

        private static bool TryParseSize(string text, out Vector3 size)
        {
            size = default;
            string[] numbers = (text ?? string.Empty).Split(_sizeSeparator);
            if (numbers.Length != _sizeNumberCount
                || !KeyValueText.TryParseNumber(numbers[0], out float width)
                || !KeyValueText.TryParseNumber(numbers[1], out float height)
                || !KeyValueText.TryParseNumber(numbers[2], out float depth)
                || width <= 0f || height <= 0f || depth <= 0f)
            {
                return false;
            }

            size = new Vector3(width, height, depth);
            return true;
        }
    }
}
