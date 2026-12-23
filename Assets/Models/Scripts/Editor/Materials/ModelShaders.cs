using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// The shaders a model's material uses, with the properties and keywords set on them.
    /// </summary>
    internal static class ModelShaders
    {
        public static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        public static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        public static readonly int MetallicGlossMapId = Shader.PropertyToID("_MetallicGlossMap");
        public static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        public static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        public static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

        public const string LitName = "Universal Render Pipeline/Lit";
        public const string ToonOutlineName = "Angry Koala/Models/Toon Outline";
        public const string NormalMapKeyword = "_NORMALMAP";
        public const string MetallicGlossMapKeyword = "_METALLICSPECGLOSSMAP";
    }
}
