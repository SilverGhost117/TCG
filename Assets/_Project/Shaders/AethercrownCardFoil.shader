Shader "Aethercrown/UI/CardFoil"
{
    Properties
    {
        [PerRendererData] _MainTex ("Card Artwork Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        // Rarity tier: 0 = Common, 1 = Rare, 2 = Epic, 3 = Legendary
        _RarityTier ("Rarity Tier (0=Common, 1=Rare, 2=Epic, 3=Legendary)", Range(0, 3)) = 0
        _EvoGlow ("Evolution Ascended Glow", Range(0, 1)) = 0
        _HoloTilt ("Holographic Tilt (XY)", Vector) = (0, 0, 0, 0)
        _FoilIntensity ("Foil Intensity", Range(0, 1.5)) = 0.55
        _SparkleIntensity ("Legendary Sparkle Intensity", Range(0, 2)) = 1.0
        _SparkleDensity ("Legendary Sparkle Density", Range(8, 64)) = 28.0
        _EvoGlowColor ("Ascended Gold Glow Color", Color) = (1.0, 0.84, 0.35, 1.0)
        _RimWidth ("Ascended Rim Width", Range(0.02, 0.25)) = 0.09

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

            float3 spectralRainbow(float t)
            {
                float3 a = float3(0.55, 0.55, 0.55);
                float3 b = float3(0.45, 0.45, 0.45);
                float3 c = float3(1.0, 1.0, 1.0);
                float3 d = float3(0.00, 0.33, 0.67);
                return a + b * cos(6.28318 * (c * t + d));
            }

            float computeLegendarySparkles(float2 uv, float2 tilt, float timeVal)
            {
                float2 gridUv = (uv + tilt * 0.08) * _SparkleDensity;
                float2 cell = floor(gridUv);
                float2 local = frac(gridUv) - 0.5;

                float rnd = hash21(cell);
                float activeCell = step(0.84, rnd);
                float twinkle = 0.5 + 0.5 * sin(timeVal * 4.5 + rnd * 37.0 + (tilt.x + tilt.y) * 10.0);
                twinkle = pow(twinkle, 4.0);

                // Crisp 4-point star glint
                float starCross = exp(-abs(local.x) * 18.0) * exp(-abs(local.y) * 4.5)
                                + exp(-abs(local.y) * 18.0) * exp(-abs(local.x) * 4.5);
                float core = smoothstep(0.24, 0.0, length(local));
                return activeCell * twinkle * saturate(starCross * 0.8 + core);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 texCol = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;
                float2 uv = IN.texcoord;
                float2 tilt = _HoloTilt.xy;
                float t = _Time.y;

                // Diagonal sweep coordinate modulated by card tilt and time
                float diag = uv.x * 0.72 + uv.y * 0.95 + tilt.x * 0.45 - tilt.y * 0.35;
                float sweepBand = pow(saturate(1.0 - abs(frac(diag * 0.65 - t * 0.14) - 0.5) * 4.5), 3.0);

                float3 foilAdd = float3(0.0, 0.0, 0.0);

                // Tier 1: Rare — Cool silver-azure metallic foil sheen
                float rareMask = saturate(_RarityTier) * (1.0 - saturate(_RarityTier - 1.0));
                float3 rareColor = float3(0.72, 0.86, 1.0);
                foilAdd += rareColor * sweepBand * rareMask * 0.38 * _FoilIntensity;

                // Tier 2: Epic — Violet / astral cyan dual-band prism shimmer
                float epicMask = saturate(_RarityTier - 1.0) * (1.0 - saturate(_RarityTier - 2.0));
                float epicWave = 0.5 + 0.5 * sin(diag * 10.0 - t * 1.4);
                float3 epicColor = lerp(float3(0.68, 0.30, 1.0), float3(0.25, 0.92, 1.0), epicWave);
                foilAdd += epicColor * (sweepBand * 0.65 + 0.14 * epicWave) * epicMask * 0.55 * _FoilIntensity;

                // Tier 3: Legendary — Full iridescent holographic rainbow + starlight sparkles
                float legendaryMask = saturate(_RarityTier - 2.0);
                float3 rainbow = spectralRainbow(diag * 1.35 + t * 0.18 + (tilt.x - tilt.y) * 0.25);
                float sparkles = computeLegendarySparkles(uv, tilt, t);
                foilAdd += rainbow * (sweepBand * 0.75 + 0.18) * legendaryMask * 0.68 * _FoilIntensity;
                foilAdd += float3(1.0, 0.96, 0.82) * sparkles * legendaryMask * _SparkleIntensity;

                // Evolution Ascended Gold Rim & Surging Energy Glow (_EvoGlow)
                float edgeDist = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
                float rimMask = smoothstep(_RimWidth, 0.0, edgeDist);
                float evoPulse = 0.78 + 0.22 * sin(t * 3.8 + uv.y * 8.0);
                float evoSweep = pow(saturate(1.0 - abs(frac(uv.y * 1.2 - t * 0.45) - 0.5) * 4.0), 3.0);
                float3 evoEnergy = _EvoGlowColor.rgb * (rimMask * 1.15 * evoPulse + evoSweep * 0.22) * _EvoGlow;

                texCol.rgb += foilAdd + evoEnergy;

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
