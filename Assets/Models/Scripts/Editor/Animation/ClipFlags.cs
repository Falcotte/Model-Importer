using System;

namespace AngryKoala.Models
{
    /// <summary>
    /// How a clip is imported. Loop: the clip repeats. InPlace: movement over the ground becomes root motion, which
    /// an Animator without root motion drops. Blend: Unity's Loop Pose, the difference between the last and the
    /// first pose is spread over the clip. Centred: the place over the ground is taken from the body's centre of
    /// mass, not from where the file puts the character.
    /// </summary>
    [Flags]
    public enum ClipFlags
    {
        None = 0,
        Loop = 1,
        InPlace = 2,
        Blend = 4,
        Centred = 8
    }
}
