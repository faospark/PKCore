Shader "PKCore/S2Title3DClouds"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _ColorBottom ("Deep Navy Base", Color) = (0.000, 0.045, 0.140, 1.0)
        _ColorMid ("Storm Midtone", Color) = (0.065, 0.170, 0.310, 1.0)
        _ColorSky ("Overcast Sky", Color) = (0.940, 0.970, 1.000, 1.0)
        _ColorCloudDark ("Dark Cloud Bank", Color) = (0.015, 0.060, 0.160, 1.0)
        _ColorCloudLight ("Bright Cloud Edge", Color) = (0.920, 0.960, 1.000, 1.0)
        _LoopSeconds ("Seamless Loop Seconds", Float) = 24.0
        _CyclesFar ("Far Layer Cycles", Float) = 1.0
        _CyclesMid ("Mid Layer Cycles", Float) = 2.0
        _CyclesNear ("Near Layer Cycles", Float) = 3.0
        _Scale ("Cloud Scale", Float) = 4.0
        _Horizon ("Horizon Height", Range(0.0, 1.0)) = 0.56
        _Contrast ("Cloud Contrast", Range(0.5, 4.0)) = 1.85
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _ColorBottom;
            fixed4 _ColorMid;
            fixed4 _ColorSky;
            fixed4 _ColorCloudDark;
            fixed4 _ColorCloudLight;
            float _LoopSeconds;
            float _CyclesFar;
            float _CyclesMid;
            float _CyclesNear;
            float _Scale;
            float _Horizon;
            float _Contrast;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color;
                return o;
            }

            float hash21(float2 p, float periodX)
            {
                // Wrap X strictly by periodX so the noise tiles seamlessly across the full loop.
                p.x = fmod(p.x, periodX);
                if (p.x < 0.0) p.x += periodX;
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float periodicNoise(float2 p, float periodX)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = hash21(i + float2(0.0, 0.0), periodX);
                float b = hash21(i + float2(1.0, 0.0), periodX);
                float c = hash21(i + float2(0.0, 1.0), periodX);
                float d = hash21(i + float2(1.0, 1.0), periodX);

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float periodicFbm(float2 uv, float periodX, float freqY)
            {
                float value = 0.0;
                float amp = 0.5;
                float norm = 0.0;
                float px = periodX;
                float fy = freqY;

                [unroll]
                for (int o = 0; o < 6; o++)
                {
                    float2 p = float2(uv.x * px, uv.y * fy);
                    value += amp * periodicNoise(p, px);
                    norm += amp;
                    px *= 2.0;
                    fy *= 2.0;
                    amp *= 0.5;
                }
                return value / norm;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float loop = max(_LoopSeconds, 1.0);
                float phase = frac(_Time.y / loop);

                // Negative UV shift moves clouds smoothly left-to-right across the screen.
                float2 uvFar  = float2(uv.x - phase * _CyclesFar,  uv.y);
                float2 uvMid  = float2(uv.x - phase * _CyclesMid,  uv.y);
                float2 uvNear = float2(uv.x - phase * _CyclesNear, uv.y);

                // Base vertical sky gradient (deep navy -> slate blue -> luminous overcast sky).
                float skyT = smoothstep(0.18, _Horizon + 0.34, uv.y);
                float3 col = lerp(_ColorBottom.rgb, _ColorMid.rgb, smoothstep(0.0, _Horizon, uv.y));
                col = lerp(col, _ColorSky.rgb, skyT);

                // Layer 1: distant overcast haze bank (periodic FBM).
                float nFar = periodicFbm(uvFar + float2(0.13, 0.05), _Scale, _Scale * 0.65);
                float farMask = smoothstep(0.32, 0.78, nFar) * smoothstep(0.10, 0.85, uv.y);
                col = lerp(col, lerp(_ColorMid.rgb, _ColorCloudLight.rgb, 0.65), farMask * 0.42);

                // Layer 2: main billowing storm deck (3D perspective foreshortening near the horizon).
                float persp = 1.0 + (1.0 - uv.y) * 1.15;
                float2 midP = float2(uvMid.x, (uvMid.y - _Horizon) * persp * 0.75 + 0.5);
                float nMid = periodicFbm(midP + float2(0.37, 0.19), _Scale, _Scale * 0.8);
                float ridge = pow(saturate(nMid), _Contrast * 0.65);
                float deckLine = smoothstep(_Horizon + 0.28, _Horizon - 0.26, uv.y + (nMid - 0.5) * 0.38);
                float3 midCol = lerp(_ColorCloudDark.rgb, _ColorCloudLight.rgb, smoothstep(0.28, 0.82, ridge + uv.y * 0.25));
                col = lerp(col, midCol, deckLine * 0.90);

                // Layer 3: fast-moving upper wispy detail & sunlit rim behind the logo.
                float nNear = periodicFbm(uvNear + float2(0.61, 0.43), _Scale * 2.0, _Scale * 1.2);
                float nearDark = smoothstep(0.42, 0.84, nNear) * smoothstep(0.95, 0.12, uv.y);
                float rimLight = smoothstep(0.35, 0.78, nNear) * smoothstep(0.30, 0.92, uv.y);
                col = lerp(col, _ColorCloudDark.rgb * 0.85, nearDark * 0.48);
                col = lerp(col, _ColorCloudLight.rgb, rimLight * 0.38);

                // Subtle bottom vignette for crisp menu readability.
                float vig = smoothstep(0.0, 0.42, uv.y);
                col = lerp(_ColorBottom.rgb * 0.55, col, lerp(0.55, 1.0, vig));

                return fixed4(col, 1.0) * i.color;
            }
            ENDCG
        }
    }
}
