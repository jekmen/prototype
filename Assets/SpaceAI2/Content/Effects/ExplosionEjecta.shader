Shader "SpaceAI2/Effects/Explosion Ejecta"
{
    Properties
    {
        [NoScaleOffset] _Flow ("Turbulence", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off Cull Off Blend One One ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Flow;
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
                float2 p = i.uv.xy;
                float age = i.uv.z;
                float seed = i.uv.w;
                float2 uv = p * float2(2.4,0.43) + seed - float2(age * 0.88, 0);
                half3 noise = tex2D(_Flow, uv).rgb - 0.5;
                half3 curl = tex2D(_Flow, uv * 3.2 + noise.rg * 0.48).rgb - 0.5;
                half t = p.x;
                half y = (p.y * 2 - 1) + (noise.g + curl.r * 0.52) * (0.32 + t);
                half width = 0.065 + 0.43 * t;
                half plume = saturate(1 - abs(y) / width + (noise.r + curl.b * 0.65) * 1.94);
                half head = exp2(-abs(t - 0.13) * 23 - y * y * 64);
                half fringe = exp2(-abs(t - 0.19) * 7 - y * y * 9);
                half strength = saturate(0.52 + noise.g * 1.83 + curl.g * 0.87);
                half3 light = half3(1.7,0.37,0.049) * plume * strength * (1 - t);
                light += half3(2.9,1.92,0.78) * head + half3(0.8,0.18,0.03) * fringe;
                half edge = smoothstep(0,0.12,t) * (1 - smoothstep(0.54,1,t)) * saturate(9 * p.y * (1 - p.y));
                return half4(light * edge * i.color.a * i.color.rgb, 0);
            }
            ENDCG
        }
    }
}
