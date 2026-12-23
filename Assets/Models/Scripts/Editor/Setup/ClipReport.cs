namespace AngryKoala.Models
{
    public readonly struct ClipReport
    {
        public string Name { get; }

        /// <summary>
        /// In seconds.
        /// </summary>
        public float Length { get; }

        public float FrameRate { get; }
        public bool IsHumanMotion { get; }
        public bool IsLooping { get; }
        public ClipFlags Flags { get; }

        internal ClipReport(string name, float length, float frameRate, bool isHumanMotion, bool isLooping,
            ClipFlags flags)
        {
            Name = name;
            Length = length;
            FrameRate = frameRate;
            IsHumanMotion = isHumanMotion;
            IsLooping = isLooping;
            Flags = flags;
        }
    }
}
