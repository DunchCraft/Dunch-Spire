// One shader for every layer of a card. The layers are flat quads; relief comes from the normal map, so tilting the
// card moves the light across the metal and the jewels. Hand-written in place of the plan's CardPbrFoil ShaderGraph.
Shader "Spire/Card"
{
    Properties
    {
        [MainTexture] _MainTex ("Albedo", 2D) = "white" {}
        _NormalMap ("Normal", 2D) = "bump" {}
        _MaskMap ("Mask (metal, occlusion, emboss, smooth)", 2D) = "black" {}
        _EmissionMap ("Glow (rgb) and foil trim (a)", 2D) = "black" {}
        [MainColor] _Tint ("Tint", Color) = (1,1,1,1)
        _Lit ("Lit", Float) = 1
        _Glow ("Glow", Float) = 1
        _Pulse ("Pulse", Float) = 0
        _Rarity ("Rarity (0 starter, 1 common, 2 uncommon, 3 rare)", Float) = 0
        _Echo ("Echo copy", Float) = 0
        _Dim ("Unplayable", Float) = 0
        _Phase ("Time offset", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Card"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);     SAMPLER(sampler_MainTex);
            TEXTURE2D(_NormalMap);   SAMPLER(sampler_NormalMap);
            TEXTURE2D(_MaskMap);     SAMPLER(sampler_MaskMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Lit, _Glow, _Pulse, _Rarity, _Echo, _Dim, _Phase;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = input.uv;
                return o;
            }

            float Luma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float t = _Time.y + _Phase;
                float4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * _Tint;
                float3 color = albedo.rgb;

                if (_Lit > 0.5)
                {
                    float4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                    float4 glow = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv);
                    float3 n = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));
                    float metallic = mask.r, occlusion = mask.g, smoothness = mask.a;

                    // the card's own axes in the world: its face looks along local -Z
                    float3 T = normalize(TransformObjectToWorldDir(float3(1, 0, 0)));
                    float3 B = normalize(TransformObjectToWorldDir(float3(0, 1, 0)));
                    float3 F = normalize(TransformObjectToWorldDir(float3(0, 0, -1)));
                    float3 N = normalize(n.x * T + n.y * B + n.z * F);
                    float3 V = normalize(GetWorldSpaceViewDir(input.positionWS));
                    float3 L = normalize(float3(-0.45, 0.6, -0.66));
                    float3 H = normalize(L + V);

                    // foil trim by rarity: the band along the frame's edges
                    float trim = glow.a;
                    float relief = 0.55 + Luma(albedo.rgb) * 1.15;
                    float3 R = reflect(-V, N);
                    float along = (uv.x * 0.6 + uv.y * 0.9) + R.x * 1.7 + R.y * 1.3;
                    if (trim > 0.001)
                    {
                        float3 foil;
                        float strength;
                        if (_Rarity > 2.5)                       // rare: burnished gold that shimmers
                        {
                            float wave = 0.5 + 0.5 * sin(along * 9.0 - t * 1.7);
                            foil = lerp(float3(0.62, 0.40, 0.08), float3(1.0, 0.84, 0.38), wave);
                            float sweep = pow(saturate(1.0 - abs(frac(along * 0.55 - t * 0.28) - 0.5) * 5.0), 3.0);
                            float spark = step(0.985, frac(sin(dot(floor(uv * float2(90, 120)), float2(12.9898, 78.233))) * 43758.5453))
                                          * pow(saturate(sin(t * 3.0 + uv.x * 40.0 + uv.y * 57.0)), 8.0);
                            foil = foil * relief + sweep * float3(0.7, 0.55, 0.25) + spark * 1.4;
                            strength = 0.92;
                        }
                        else if (_Rarity > 1.5)                  // uncommon: sapphire and silver
                        {
                            float wave = 0.5 + 0.5 * sin(along * 6.0 - t * 0.9);
                            foil = lerp(float3(0.12, 0.30, 0.85), float3(0.78, 0.86, 1.0), wave);
                            float sweep = pow(saturate(1.0 - abs(frac(along * 0.45 - t * 0.17) - 0.5) * 5.0), 3.0);
                            foil = foil * relief + sweep * float3(0.25, 0.35, 0.55);
                            strength = 0.85;
                        }
                        else                                     // starter and common: aged iron and bronze
                        {
                            foil = lerp(float3(0.34, 0.33, 0.33), float3(0.58, 0.42, 0.24), saturate(uv.y * 1.2 - 0.1 + 0.25 * sin(uv.x * 23.0 + uv.y * 17.0))) * relief;
                            strength = _Rarity > 0.5 ? 0.6 : 0.35;
                        }
                        albedo.rgb = lerp(albedo.rgb, foil, trim * strength);
                    }

                    float lit = 0.72 + 0.45 * saturate(dot(N, L));
                    float3 diffuse = albedo.rgb * lit * lerp(1.0, occlusion, 0.7);
                    float power = exp2(smoothness * 8.0 + 1.0);
                    float spec = pow(saturate(dot(N, H)), power) * smoothness * smoothness;
                    float3 specColor = lerp(float3(0.45, 0.45, 0.45), albedo.rgb * 2.4, metallic);
                    float band = exp(-pow((along - 0.75) * 3.2, 2.0));   // a soft reflection that slides as the card tilts
                    color = diffuse + specColor * spec * 0.9 + albedo.rgb * band * metallic * smoothness * 0.75;

                    float breathe = 0.6 + 0.4 * sin(t * 2.1 + uv.y * 7.0);
                    color += glow.rgb * _Glow * 0.55 * breathe;
                }
                else
                {
                    color *= 1.0 + _Pulse * 0.35 * sin(t * 3.0 + uv.y * 11.0 + uv.x * 7.0);
                    color *= _Glow;
                }

                float alpha = albedo.a;
                if (_Echo > 0.5)                                  // an Echo copy is a cyan hologram
                {
                    float3 holo = float3(0.35, 0.86, 1.0) * (Luma(color) * 1.25 + 0.12);
                    float scan = 0.86 + 0.14 * sin(input.positionWS.y * 150.0 - t * 7.0);
                    float roll = pow(saturate(1.0 - abs(frac(input.positionWS.y * 0.33 - t * 0.35) - 0.5) * 8.0), 2.0);
                    color = lerp(color, holo * scan + roll * float3(0.15, 0.35, 0.45), 0.78);
                    alpha *= 0.86 + 0.04 * sin(t * 19.0);
                }
                if (_Dim > 0.5) color = lerp(color, Luma(color).xxx, 0.7) * 0.62;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
