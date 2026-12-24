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

        /// <summary>
        /// The first frame of the take that the clip keeps, after the run. It and <see cref="LastFrame"/> are NaN when
        /// they are not known.
        /// </summary>
        public float FirstFrame { get; }

        public float LastFrame { get; }

        /// <summary>
        /// The speed that the clip options asked for, null when they asked for none.
        /// </summary>
        public float? Speed { get; }

        internal ClipReport(string name, float length, float frameRate, bool isHumanMotion, bool isLooping,
            ClipFlags flags, float firstFrame, float lastFrame, float? speed)
        {
            Name = name;
            Length = length;
            FrameRate = frameRate;
            IsHumanMotion = isHumanMotion;
            IsLooping = isLooping;
            Flags = flags;
            FirstFrame = firstFrame;
            LastFrame = lastFrame;
            Speed = speed;
        }
    }
}
