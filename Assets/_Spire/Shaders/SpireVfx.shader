// One unlit shader for every spell effect and for the soft wisps painted around characters.
Shader "Spire/VFX/Particle"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Tint ("Tint", Color) = (1,1,1,1)
        _Dissolve ("Dissolve", Range(0,1)) = 0
        _NoiseScale ("Noise scale", Float) = 13
        _Scroll ("Scroll", Vector) = (0,0,0,0)
        _VertexColour ("Use vertex colour", Range(0,1)) = 1
        _Pull ("Draw nearer by (metres)", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint;
                float4 _Scroll;
                float _Dissolve;
                float _NoiseScale;
                float _VertexColour;
                float _Pull;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float4 colour : COLOR; float2 uv : TEXCOORD0; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.position.xyz);
                world += normalize(GetCameraPositionWS() - world) * _Pull;      // same place on screen, nearer in depth
                o.position = TransformWorldToHClip(world);
                o.colour = lerp(float4(1, 1, 1, 1), input.colour, _VertexColour);
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + _Scroll.xy * _Time.y) * i.colour * _Tint;
                if (_Dissolve > 0)
                {
                    float n = Noise(i.uv * _NoiseScale) * 0.7 + Noise(i.uv * _NoiseScale * 2.7) * 0.3;
                    c.a *= saturate((n - _Dissolve * 1.15 + 0.12) * 7);
                }
                return c;
            }
            ENDHLSL
        }
    }
}
