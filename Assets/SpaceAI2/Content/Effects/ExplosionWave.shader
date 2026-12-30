Shader "SpaceAI2/Effects/Explosion Wave"
{
    Properties
    {
        [NoScaleOffset] _Flow ("Turbulence", 2D) = "gray" {}
        _Refraction ("Heat refraction (pixels)", Range(0,24)) = 10
    }
    SubShader
    {
        Tags { "Queue"="Transparent-12" "RenderType"="Transparent" "IgnoreProjector"="True" }
        // Share the exhaust scene copy. Render before transparent fire and emissive fragments.
        GrabPass { "_SpaceExhaustBackground" }
        ZWrite Off Cull Off Blend One OneMinusSrcAlpha ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _SpaceExhaustBackground, _Flow;
            float4 _SpaceExhaustBackground_TexelSize;
            half _Refraction;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                float4 grab : TEXCOORD1;
                half4 color : COLOR;
            };

            v2f vert(float4 position : POSITION, float4 uv : TEXCOORD0, half4 color : COLOR)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(position);
                o.uv = uv;
                o.grab = ComputeGrabScreenPos(o.pos);
                o.color = color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv.xy * 2 - 1;
                float radius = length(p);
                float t = i.uv.z;
                float2 q = p * 0.93 + i.uv.w;
                half3 curl = tex2D(_Flow, q + t * 0.07).rgb - 0.5;
                half3 fine = tex2D(_Flow, q * 3.3 - t * 0.14 + curl.gb * 0.24).rgb - 0.5;
                float d = radius - 0.825 + (curl.r + fine.g * 0.27) * (0.021 + t * 0.13);
                float aa = max(fwidth(d), 0.004);
                half crest = exp2(-abs(d) * 23);
                half interior = exp2(-abs(d + 0.095 + 0.07 * curl.g) * 12);
                half haze = saturate(crest * 1.45 + interior * 0.56) * (1 - smoothstep(0.85, 1, radius)) * i.color.a;
                clip(haze - 0.003);
                float2 screen = i.grab.xy / i.grab.w;
                float2 bend = p * (crest - interior * 0.65) + curl.xy * 0.6 + fine.gb * 0.28;
                float2 shift = bend * _Refraction * abs(_SpaceExhaustBackground_TexelSize.xy) * i.color.a;
                half3 bg = tex2D(_SpaceExhaustBackground, saturate(screen + shift)).rgb;
                half filament = 1 - smoothstep(0, 0.009 + aa, abs(d));
                half broken = saturate(curl.b * 2.2 + fine.r * 1.05 + 0.23 - t * 0.32);
                half3 light = lerp(half3(0.34,0.68,1), half3(1,0.3,0.07), t);
                light *= (0.014 * interior + 0.088 * crest + 0.29 * filament) * broken * saturate(0.052/aa);
                return half4((bg + light) * haze, haze);
            }
            ENDCG
        }
    }
}
