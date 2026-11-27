// Realistic-looking skin for the VR hands (URP).
// - Soft "wrap" lighting with a warm red tint where light fades into shadow, which is how
//   light scattering under the skin looks (fake subsurface scattering).
// - Fine pore detail and gentle colour mottling from 3D noise, so no texture or UVs are needed.
// - Region tint from vertex colours (redder fingertips and knuckles, lighter palm), set by CPRHand.
// - Low, broad specular like real skin, a faint sheen at grazing angles, casts and receives shadows.
// Works with single-pass instanced / multiview stereo (Quest).
Shader "CPR/Skin"
{
    Properties
    {
        _BaseColor ("Skin Colour", Color) = (0.82, 0.62, 0.49, 1)
        _ScatterColor ("Scatter Colour", Color) = (0.85, 0.28, 0.18, 1)
        _Wrap ("Light Wrap", Range(0, 1)) = 0.5
        _Smoothness ("Smoothness", Range(0, 1)) = 0.45
        _Specular ("Specular", Range(0, 0.2)) = 0.04
        _PoreScale ("Pore Scale", Float) = 900
        _PoreStrength ("Pore Strength", Range(0, 1)) = 0.35
        _Mottle ("Mottling", Range(0, 1)) = 0.12
        _RimStrength ("Sheen", Range(0, 1)) = 0.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ScatterColor;
            half _Wrap;
            half _Smoothness;
            half _Specular;
            float _PoreScale;
            half _PoreStrength;
            half _Mottle;
            half _RimStrength;
        CBUFFER_END

        float CPRHash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float CPRNoise(float3 x)
        {
            float3 i = floor(x);
            float3 f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(CPRHash(i + float3(0, 0, 0)), CPRHash(i + float3(1, 0, 0)), f.x),
                             lerp(CPRHash(i + float3(0, 1, 0)), CPRHash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(CPRHash(i + float3(0, 0, 1)), CPRHash(i + float3(1, 0, 1)), f.x),
                             lerp(CPRHash(i + float3(0, 1, 1)), CPRHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half3 N = normalize(i.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

                // Skin detail: fine pores + broad mottling (object space, so it sticks to the hand)
                float pores = CPRNoise(i.positionOS * _PoreScale);
                float pores2 = CPRNoise(i.positionOS * _PoreScale * 2.3 + 11.7);
                float mottle = CPRNoise(i.positionOS * _PoreScale * 0.06 + 3.1);
                float poreMask = saturate((pores * 0.6 + pores2 * 0.4 - 0.35) * 1.6);

                half3 albedo = _BaseColor.rgb * i.color.rgb;
                albedo *= 1.0 - _PoreStrength * 0.18 * poreMask;
                albedo *= lerp(half3(1.0, 1.0, 1.0), lerp(half3(0.94, 0.9, 0.9), half3(1.04, 1.0, 0.98), (half)mottle), _Mottle * 4.0);
                half smooth = _Smoothness * (1.0 - _PoreStrength * 0.5 * poreMask);

                // Main light with shadows
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light light = GetMainLight(shadowCoord);
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                half NdotL = dot(N, light.direction);
                half lambert = saturate(NdotL);
                half wrapped = saturate((NdotL + _Wrap) / (1.0 + _Wrap));
                half3 diffuse = light.color * (lambert * atten
                              + (wrapped - lambert) * _ScatterColor.rgb * lerp(atten, 1.0, 0.35));

                // Broad, low skin specular (normalised Blinn-Phong)
                half3 H = SafeNormalize(light.direction + V);
                half shininess = exp2(10.0 * smooth + 1.0);
                half spec = _Specular * (shininess + 8.0) / 8.0 * pow(saturate(dot(N, H)), shininess) * lambert * atten;

                // Ambient light from the scene, plus a soft sheen at grazing angles
                half3 ambient = SampleSH(N);
                half rim = pow(1.0 - saturate(dot(N, V)), 3.0) * _RimStrength;

                half3 color = albedo * (diffuse + ambient) + light.color * spec + ambient * rim * albedo;
                color = MixFog(color, i.fogFactor);
                return half4(color, 1.0);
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
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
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

            ShadowVaryings shadowVert(ShadowAttributes v)
            {
                ShadowVaryings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDir = normalize(_LightPosition - positionWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 shadowFrag(ShadowVaryings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex depthVert
            #pragma fragment depthFrag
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

            DepthVaryings depthVert(DepthAttributes v)
            {
                DepthVaryings o = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half depthFrag(DepthVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
