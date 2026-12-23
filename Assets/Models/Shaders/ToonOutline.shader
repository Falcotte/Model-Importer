// Two-tone cel shading from the main light, with an inverted-hull outline. URP.
// The outline reads the data that the package's outline bake writes into the fourth UV channel (TEXCOORD3) when a
// model is imported; without it, it falls back to the vertex normal and the full width. It needs anti-aliasing
// (MSAA or a post-process one) to look clean.
// The baked width scale belongs to the width and the model scale it was baked for: bake again when either changes.
Shader "Angry Koala/Models/Toon Outline"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shade Color", Color) = (0.66, 0.64, 0.74, 1)
        _ShadeThreshold ("Shade Threshold", Range(-1, 1)) = 0.05
        _ShadeSoftness ("Shade Softness", Range(0.001, 0.5)) = 0.02
        _LightColorInfluence ("Light Color Influence", Range(0, 1)) = 0

        [Header(Outline)]
        _OutlineColor ("Outline Color", Color) = (0.07, 0.06, 0.06, 1)
        _OutlineWidth ("Outline Width (cm)", Range(0, 5)) = 0.8
        _OutlineMinScreen ("Thinnest On Screen (thousandths of screen height)", Range(0, 5)) = 1.2
        _OutlineMaxScreen ("Thickest On Screen (thousandths of screen height)", Range(1, 30)) = 8
        _OutlineDepthOffset ("Outline Depth Offset (cm)", Range(0, 5)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadeColor;
            half _ShadeThreshold;
            half _ShadeSoftness;
            half _LightColorInfluence;
            half4 _OutlineColor;
            float _OutlineWidth;
            float _OutlineMinScreen;
            float _OutlineMaxScreen;
            float _OutlineDepthOffset;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            // Forward only, so that the deferred renderer draws it as well.
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex ToonVertex
            #pragma fragment ToonFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct ToonAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ToonVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            ToonVaryings ToonVertex(ToonAttributes input)
            {
                ToonVaryings output = (ToonVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 ToonFragment(ToonVaryings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half lightAmount = dot(normalize(input.normalWS), mainLight.direction);
                half lit = smoothstep(_ShadeThreshold - _ShadeSoftness, _ShadeThreshold + _ShadeSoftness, lightAmount);
                lit *= smoothstep(0.45, 0.55, mainLight.shadowAttenuation);

                half3 tone = lerp(_ShadeColor.rgb, half3(1, 1, 1), lit);
                half3 lightColor = lerp(half3(1, 1, 1), mainLight.color, _LightColorInfluence);
                half3 color = albedo.rgb * tone * lightColor;

                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                // Baked by the importer: xyz is the outline normal in tangent space (all zero: use the vertex
                // normal), w is minus the width scale. A w that is not negative means the mesh was not baked.
                float4 outlineData : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                half fogFactor : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Below this sideways length of the normal the push fades out. Values from 0.05 to 1 gave the same
            // picture on the models it was tuned on, so it is not a material setting.
            #define OUTLINE_FACING_FADE 0.5

            OutlineVaryings OutlineVertex(OutlineAttributes input)
            {
                OutlineVaryings output = (OutlineVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                // A width of 0 switches the outline off: every vertex goes outside the view, so nothing is drawn.
                if (_OutlineWidth <= 0.0)
                {
                    output.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return output;
                }

                // The baker stores minus the width scale, so a negative w marks baked data. An ordinary UV set
                // in this channel reads 0 or 1 there and is left alone.
                bool isBaked = input.outlineData.w < 0.0;
                float widthScale = isBaked ? -input.outlineData.w : 1.0;
                bool hasBakedNormal = isBaked && dot(input.outlineData.xyz, input.outlineData.xyz) > 0.25;

                // The baked normal is the same for every vertex at one position, so the hull cannot split open
                // along a hard edge or a UV seam. The baker measures it against the normalised normal and
                // tangent, so the same is done here: skinning can leave them a little off unit length.
                float3 vertexNormalOS = SafeNormalize(input.normalOS);
                float3 tangentOS = SafeNormalize(input.tangentOS.xyz);
                float3 bitangentOS = cross(vertexNormalOS, tangentOS) * input.tangentOS.w;
                float3 bakedNormalOS = tangentOS * input.outlineData.x
                    + bitangentOS * input.outlineData.y
                    + vertexNormalOS * input.outlineData.z;
                float3 normalWS = TransformObjectToWorldNormal(hasBakedNormal ? bakedNormalOS : input.normalOS);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 toCameraWS = GetWorldSpaceNormalizeViewDir(positionWS);

                // The height of the screen in world units at this vertex's depth.
                float viewDepth = max(-TransformWorldToView(positionWS).z, 1e-4);
                float screenHeightWS = (IsPerspectiveProjection() ? viewDepth : 1.0) * 2.0 / abs(UNITY_MATRIX_P[1][1]);

                // A width in world units keeps the line in proportion to the model at any distance. The two
                // limits keep it visible far away and stop it growing without end close up.
                float width = clamp(_OutlineWidth * 0.01,
                    _OutlineMinScreen * 0.001 * screenHeightWS,
                    _OutlineMaxScreen * 0.001 * screenHeightWS) * widthScale;

                // Push sideways as the camera sees it, by the full width wherever the surface turns away from
                // the camera and by less where it faces the camera or faces away, where a push would only make
                // the hull cut through itself.
                float3 sidewaysWS = normalWS - toCameraWS * dot(normalWS, toCameraWS);
                float sidewaysLength = length(sidewaysWS);
                float push = saturate(sidewaysLength / OUTLINE_FACING_FADE) / max(sidewaysLength, 1e-5);
                positionWS += sidewaysWS * (push * width);

                // Off by default. Moving the hull away from the camera hides it wherever the model's own surface
                // is less than this far behind it: it removes lines that poke through in a tight spot, and with
                // them the inner lines of shallow steps (fingers, a belt, a cuff).
                positionWS -= toCameraWS * (_OutlineDepthOffset * 0.01);

                output.positionCS = TransformWorldToHClip(positionWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 OutlineFragment(OutlineVaryings input) : SV_Target
            {
                half3 color = MixFog(_OutlineColor.rgb, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings ShadowVertex(ShadowAttributes input)
            {
                ShadowVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowFragment(ShadowVaryings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthVaryings DepthVertex(DepthAttributes input)
            {
                DepthVaryings output = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFragment(DepthVaryings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            // The name URP's own forward-only shaders use: the forward renderer draws it in its normals prepass,
            // and so does the deferred renderer, which skips a pass named DepthNormals for forward-only materials.
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct DepthNormalsAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthNormalsVaryings DepthNormalsVertex(DepthNormalsAttributes input)
            {
                DepthNormalsVaryings output = (DepthNormalsVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            // Same packing as URP's own depth-normals passes.
            half4 DepthNormalsFragment(DepthNormalsVaryings input) : SV_Target
            {
                #if defined(_GBUFFER_NORMALS_OCT)
                    float3 normalWS = normalize(input.normalWS);
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                    half3 packedNormalWS = half3(PackFloat2To888(remappedOctNormalWS));
                    return half4(packedNormalWS, 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
}
