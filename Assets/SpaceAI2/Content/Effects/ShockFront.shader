Shader "SpaceAI2/Effects/Shock Front"
{
    Properties
    {
        [NoScaleOffset] _Flow ("Turbulence", 2D) = "gray" {}
        [HDR] _Tint ("Scattered light", Color) = (0.32,0.68,1.3,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off Cull Off Blend One One ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _Flow;
            half4 _Tint;
            struct v2f { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; };

            v2f vert(float4 vertex : POSITION, float4 uv : TEXCOORD0, half4 color : COLOR)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(vertex);
                o.uv = uv;
                o.color = color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float t = i.uv.z;
                float2 p = i.uv.xy * 2 - 1;
                float r = length(p);
                float2 q = p / max(.3,r) + i.uv.w;
                half3 wave = tex2D(_Flow, q * .81 + t * .09).rgb - .5;
                half3 streak = tex2D(_Flow, q * 4.3 + wave.rg * .37 - t * .21).rgb - .5;
                float offset = wave.b + .32 * streak.b;
                float d = r - .809 + offset * (.024 + .15 * t);
                float width = max(.003, fwidth(d));
                half envelope = saturate(.6 + 2.1 * wave.r + .92 * streak.g - .47 * t);
                half halo = exp2(-abs(d) * 33);
                half edge = saturate(.007 / width) * exp2(-abs(d) / (.004 + width));
                half echo = exp2(-abs(d + .053 + .17 * offset) * 73);
                half rays = saturate(.1 + streak.r * 3.6) * exp2(-abs(d + .085) * 8);
                half glow = .27 * halo + .88 * edge + .19 * echo + .13 * rays;
                half3 light = lerp(_Tint.rgb, half3(1,.32,.062), smoothstep(.24,.85,t));
                return half4(light * glow * envelope * i.color.a * (1 - smoothstep(.9,1,r)),0);
            }
            ENDCG
        }
    }
}
