// A painting projected from the stage camera's rest pose onto a floor and a back wall. From the rest pose it looks
// exactly like the painting; the geometry gives the figures a floor to shadow and the camera something to sway around.
Shader "Spire/Arena"
{
    Properties
    {
        _MainTex ("Painting", 2D) = "black" {}
        _Exposure ("Exposure", Float) = 1
        _Gamma ("Gamma", Float) = 1
        _ShadowTint ("Shadow", Color) = (0.42, 0.42, 0.52, 1)
        _Dim ("Dim", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Exposure;
            float _Gamma;
            float4 _ShadowTint;
            float _Dim;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

        Varyings vert (Attributes v)
        {
            Varyings o;
            o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float4x4 _RestViewProj;

            half4 frag (Varyings i) : SV_Target
            {
                float4 rest = mul(_RestViewProj, float4(i.positionWS, 1));
                float2 uv = rest.xy / rest.w * 0.5 + 0.5;
                half3 colour = pow(max(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb, 0.0), _Gamma) * _Exposure;

                float floorness = saturate(i.normalWS.y);
                float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.positionWS));
                colour *= lerp(half3(1, 1, 1), lerp(_ShadowTint.rgb, half3(1, 1, 1), shadow), floorness);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                    colour *= lerp(1.0, ao.indirectAmbientOcclusion, floorness);
                #endif
                return half4(colour * (1 - _Dim), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half frag (Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag (Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
