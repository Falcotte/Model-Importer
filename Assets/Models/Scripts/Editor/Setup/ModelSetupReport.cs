using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// What an entry point did. As text, the last line says how it ended: "RESULT: DONE ..." or
    /// "RESULT: FAILED ...".
    /// </summary>
    public sealed class ModelSetupReport
    {
        public bool Succeeded => Failure == null;
        public string Failure { get; private set; }
        public string Summary { get; private set; }
        public IReadOnlyList<string> Lines => _lines;
        public IReadOnlyList<string> Warnings => _warnings;
        public string ModelPath { get; internal set; }
        public string PrefabPath { get; internal set; }
        public string MaterialPath { get; internal set; }
        public string ControllerPath { get; internal set; }

        /// <summary>
        /// Width, height and depth in metres, after the setup.
        /// </summary>
        public Vector3 Size { get; internal set; }

        /// <summary>
        /// ModelImporter.globalScale after the setup.
        /// </summary>
        public float ImportScale { get; internal set; }

        public int MeshCount { get; internal set; }
        public int VertexCount { get; internal set; }
        public int TriangleCount { get; internal set; }
        public int BoneCount { get; internal set; }
        public int MaterialSlotCount { get; internal set; }
        public bool HasAvatar { get; internal set; }
        public bool IsAvatarValid { get; internal set; }
        public bool IsAvatarHuman { get; internal set; }
        public int HumanBoneCount { get; internal set; }
        public IReadOnlyList<ClipReport> Clips => _clips;
        public IReadOnlyList<string> CopiedPaths => _copiedPaths;

        private readonly List<string> _lines = new();
        private readonly List<string> _warnings = new();
        private readonly List<ClipReport> _clips = new();
        private readonly List<string> _copiedPaths = new();

        private const char _lineBreak = '\n';
        private const string _windowsLineBreak = "\r\n";
        private const char _carriageReturn = '\r';
        private const string _warningPrefix = "warning: ";
        private const string _donePrefix = "RESULT: DONE ";
        private const string _failedPrefix = "RESULT: FAILED ";

        public string ToText()
        {
            var textLines = new List<string>(_lines.Count + _warnings.Count + 1);
            foreach (string line in _lines)
            {
                textLines.Add(NormaliseLineBreaks(line));
            }

            foreach (string warning in _warnings)
            {
                textLines.Add(_warningPrefix + JoinIntoOneLine(warning));
            }

            textLines.Add(Succeeded
                ? _donePrefix + JoinIntoOneLine(Summary)
                : _failedPrefix + JoinIntoOneLine(Failure));

            return string.Join(_lineBreak.ToString(), textLines);
        }

        public void WriteTo(string filePath)
        {
            string fullPath = Path.GetFullPath(filePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllText(fullPath, ToText(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        internal void Add(string line)
        {
            _lines.Add(line);
        }

        internal void Warn(string warning)
        {
            _warnings.Add(warning);
        }

        internal void Fail(string failure)
        {
            Failure ??= failure;
        }

        internal void Complete(string summary)
        {
            Summary = summary;
        }

        internal void AddClip(ClipReport clip)
        {
            _clips.Add(clip);
        }

        internal void AddCopiedPath(string path)
        {
            _copiedPaths.Add(path);
        }

        private static string NormaliseLineBreaks(string text)
        {
            return (text ?? string.Empty)
                .Replace(_windowsLineBreak, _lineBreak.ToString())
                .Replace(_carriageReturn, _lineBreak)
                .TrimEnd(_lineBreak);
        }

        private static string JoinIntoOneLine(string text)
        {
            return NormaliseLineBreaks(text).Replace(_lineBreak, ' ');
        }
    }
}
