Shader "Aethercrown/UI/CardFoil"
{
    Properties
    {
        [PerRendererData] _MainTex ("Card Artwork Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        // Rarity tiers: 0 = Common (matte), 1 = Rare (tilt sheen), 2 = Epic (dual-wave shimmer), 3 = Legendary (HSV + parallax + sparkles)
        _RarityTier ("Rarity Tier (0=Common, 1=Rare, 2=Epic, 3=Legendary)", Range(0, 3)) = 0
        _EvoGlow ("Evolution Ascended Glow", Range(0, 1)) = 0
        _HoloTilt ("Holographic Tilt (XY)", Vector) = (0, 0, 0, 0)
        _FoilIntensity ("Foil Intensity", Range(0, 1.5)) = 0.65
        _ParallaxStrength ("Legendary UV Parallax Strength", Range(0, 0.06)) = 0.025
        _SparkleIntensity ("Legendary Sparkle Intensity", Range(0, 2)) = 1.15
        _SparkleDensity ("Legendary Sparkle Density", Range(8, 64)) = 28.0
        _EvoGlowColor ("Ascended Gold Glow Color", Color) = (1.0, 0.90, 0.48, 1.0)
        _RimWidth ("Ascended Rim Width", Range(0.02, 0.25)) = 0.10

        // Required Unity UI Stencil & Masking Properties
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "AethercrownCardFoilPass"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            float _RarityTier;
            float _EvoGlow;
            float4 _HoloTilt;
            float _FoilIntensity;
            float _ParallaxStrength;
            float _SparkleIntensity;
            float _SparkleDensity;
            fixed4 _EvoGlowColor;
            float _RimWidth;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float3 hsv2rgb(float3 c)
            {
                float4 K = float4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
                float3 p = abs(frac(c.xxx + K.xyz) * 6.0 - K.www);
                return c.z * lerp(K.xxx, saturate(p - K.xxx), c.y);
            }

            float computeLegendarySparkles(float2 uv, float2 tilt, float timeVal)
            {
                // Layer 1: bright foreground starlight glints with subtle tilt parallax
                float2 grid1 = (uv + tilt * 0.09) * _SparkleDensity;
                float2 cell1 = floor(grid1);
                float2 loc1 = frac(grid1) - 0.5;
                float rnd1 = hash21(cell1);
                float active1 = step(0.84, rnd1);
                float twinkle1 = pow(0.5 + 0.5 * sin(timeVal * 4.8 + rnd1 * 41.0 + (tilt.x + tilt.y) * 11.0), 4.0);
                float cross1 = exp(-abs(loc1.x) * 19.0) * exp(-abs(loc1.y) * 4.5)
                             + exp(-abs(loc1.y) * 19.0) * exp(-abs(loc1.x) * 4.5);
                float core1 = smoothstep(0.22, 0.0, length(loc1));

                // Layer 2: finer background diamond dust with opposing parallax
                float2 grid2 = (uv - tilt * 0.04) * (_SparkleDensity * 1.45);
                float2 cell2 = floor(grid2);
                float2 loc2 = frac(grid2) - 0.5;
                float rnd2 = hash21(cell2 + 19.7);
                float active2 = step(0.89, rnd2);
                float twinkle2 = pow(0.5 + 0.5 * sin(timeVal * 3.1 + rnd2 * 29.0 - tilt.x * 8.0), 3.0);
                float core2 = smoothstep(0.18, 0.0, length(loc2));

                return active1 * twinkle1 * saturate(cross1 * 0.85 + core1)
                     + active2 * twinkle2 * core2 * 0.65;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 uv = IN.texcoord;
                float2 tilt = _HoloTilt.xy;
                float t = _Time.y;

                // Clean discrete masks for clear visual separation across the 4 rarity tiers:
                // 0 = Common (pure matte), 1 = Rare (tilt sheen), 2 = Epic (dual-wave shimmer), 3 = Legendary (HSV + parallax + sparkles)
                float rareMask = step(0.5, _RarityTier) * (1.0 - step(1.5, _RarityTier));
                float epicMask = step(1.5, _RarityTier) * (1.0 - step(2.5, _RarityTier));
                float legendaryMask = step(2.5, _RarityTier);

                // Legendary subtle depth parallax on artwork UVs (zoomed slightly inward to avoid edge clamping artifacts)
                float2 sampleUv = uv;
                if (legendaryMask > 0.5)
                {
                    float2 centered = (uv - 0.5) * (1.0 - _ParallaxStrength * 2.0) + 0.5;
                    sampleUv = saturate(centered + tilt * _ParallaxStrength);
                }

                half4 texCol = (tex2D(_MainTex, sampleUv) + _TextureSampleAdd) * IN.color;
                float3 foilAdd = float3(0.0, 0.0, 0.0);

                // Tier 0 (Common): 0 foil contribution — pure clean matte portrait.

                // Tier 1 (Rare): Crisp tilt-responsive silver-azure specular sheen
                if (rareMask > 0.5)
                {
                    float tiltPos = uv.x * 0.78 + uv.y * 0.62 + tilt.x * 0.55 - tilt.y * 0.40;
                    float sheenCenter = frac(tiltPos * 0.70 - t * 0.08);
                    float specularBand = pow(saturate(1.0 - abs(sheenCenter - 0.5) * 5.2), 3.2);
                    float tiltBoost = 0.75 + 0.65 * saturate(length(tilt));
                    foilAdd += float3(0.76, 0.88, 1.0) * specularBand * tiltBoost * 0.42 * _FoilIntensity;
                }

                // Tier 2 (Epic): Dual counter-moving violet/cyan/gold prismatic shimmer waves
                if (epicMask > 0.5)
                {
                    float diagA = uv.x * 0.75 + uv.y * 0.90 + tilt.x * 0.45;
                    float diagB = uv.x * 0.85 - uv.y * 0.70 - tilt.y * 0.45;
                    float waveA = pow(saturate(1.0 - abs(frac(diagA * 0.80 - t * 0.16) - 0.5) * 4.2), 2.5);
                    float waveB = pow(saturate(1.0 - abs(frac(diagB * 0.95 + t * 0.13) - 0.5) * 4.6), 2.8);
                    float blend = 0.5 + 0.5 * sin(diagA * 9.0 - diagB * 7.0 + t * 1.6);
                    float3 epicTintA = float3(0.68, 0.28, 1.0);
                    float3 epicTintB = float3(0.24, 0.92, 1.0);
                    float3 epicColor = lerp(epicTintA, epicTintB, blend);
                    foilAdd += epicColor * (waveA * 0.60 + waveB * 0.50 + 0.10 * blend) * 0.62 * _FoilIntensity;
                }

                // Tier 3 (Legendary): Full prismatic HSV dispersion + parallax shimmer + multi-layer starlight sparkles
                if (legendaryMask > 0.5)
                {
                    float diag = uv.x * 0.70 + uv.y * 0.95 + (tilt.x - tilt.y) * 0.55;
                    float hue = frac(diag * 0.85 + t * 0.14 + tilt.x * 0.28);
                    float3 prismatic = hsv2rgb(float3(hue, 0.78, 1.0));
                    float band = pow(saturate(1.0 - abs(frac(diag * 0.65 - t * 0.18) - 0.5) * 3.8), 2.6);
                    float sparkles = computeLegendarySparkles(uv, tilt, t);
                    foilAdd += prismatic * (band * 0.78 + 0.18) * 0.72 * _FoilIntensity;
                    foilAdd += float3(1.0, 0.97, 0.84) * sparkles * _SparkleIntensity;
                }

                // Evolution Golden-White Radial Burst & Ascended Rim Glow (_EvoGlow)
                if (_EvoGlow > 0.001)
                {
                    float edgeDist = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
                    float rimMask = smoothstep(_RimWidth, 0.0, edgeDist);
                    float radialDist = length((uv - 0.5) * float2(1.0, 1.25));
                    float radialRing = smoothstep(0.62, 0.18, radialDist) * (0.35 + 0.25 * sin(t * 4.2 - radialDist * 10.0));
                    float evoPulse = 0.80 + 0.20 * sin(t * 4.0 + uv.y * 8.0);
                    float3 goldenWhite = lerp(_EvoGlowColor.rgb, float3(1.0, 0.99, 0.92), 0.45);
                    foilAdd += goldenWhite * (rimMask * 1.25 * evoPulse + radialRing * 0.35) * _EvoGlow;
                }

                texCol.rgb += foilAdd;

                #ifdef UNITY_UI_CLIP_RECT
                texCol.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(texCol.a - 0.001);
                #endif

                return texCol;
            }
            ENDCG
        }
    }
}
