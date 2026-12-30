Shader "SpaceAI2/Effects/Explosion Fire"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("8 x 8 fire", 2D) = "black" {}
        [NoScaleOffset] _Flow ("Turbulence", 2D) = "gray" {}
        _Heat ("Temperature", Range(0, 3)) = 1
        _Density ("Opacity", Range(0, 1)) = 0.85
    }
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off Cull Off Blend One OneMinusSrcAlpha ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Flow;
            float4 _MainTex_TexelSize;
            half _Heat, _Density;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                float3 animation : TEXCOORD1;
                float4 color : COLOR;
            };

            // Particle streams: UV, UV2, AnimBlend, AgePercent, StableRandomX.
            v2f vert(float4 vertex : POSITION, float4 color : COLOR, float4 uv : TEXCOORD0, float3 animation : TEXCOORD1)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(vertex);
                o.uv = uv;
                o.animation = animation;
                o.color = color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float t = i.animation.y;
                // Turbulence follows the particle across tile changes, including row wraps.
                float4 cell = frac(i.uv * 8);
                float2 p = cell.xy + i.animation.z;
                float3 swell = tex2D(_Flow, p * 1.33 + float2(t * 0.29, -t * 0.23)).xyz - 0.5;
                float3 fold = tex2D(_Flow, p * 3.9 - t * 0.48 + swell.yz * 0.41).xyz - 0.5;
                float2 delta = (swell.xy + 0.32 * fold.xy) * (0.0016 + 0.011 * t);
                // Both samples stay in their own tile, even under heavy minification.
                float footprint = length(fwidth(i.uv.xy)) * _MainTex_TexelSize.z * 0.6;
                float mip = clamp(log2(max(footprint, 1)), 0, max(0, log2(_MainTex_TexelSize.z / 128)));
                float pad = exp2(mip) * _MainTex_TexelSize.x * 16;
                float4 uv = i.uv + (clamp(cell + delta.xyxy * 8, pad, 1-pad) - cell) / 8;
                float4 a = tex2Dlod(_MainTex, float4(uv.xy, 0, mip));
                float4 b = tex2Dlod(_MainTex, float4(uv.zw, 0, mip));
                float4 flame = lerp(a, b, i.animation.x);
                float2 edge = abs(cell.xy * 2 - 1);
                float border = 1 - smoothstep(0.8, 0.995, max(edge.x, edge.y));
                // Keep incandescent gas and excise the cold opaque smoke in the source.
                half heat = max(0, flame.r - 0.92 * flame.b) + 0.54 * flame.g;
                half density = saturate(heat * 3.4 - 0.08 + swell.b * 0.34 + fold.y * 0.22);
                half gain = _Heat * (1.33 - smoothstep(0.19, 0.95, t) * 0.96);
                half temp = max(0, heat * gain * (1 + 0.64 * swell.g + 0.36 * fold.r));
                half3 fire = half3(1.34, 0.052, 0.007) * temp
                           + half3(0.28, 0.35, 0.013) * temp * temp
                           + half3(0.61, 0.69, 0.72) * smoothstep(1.32, 2.45, temp);
                half mask = border * flame.a * i.color.a * saturate(0.045 + density * 1.12);
                return half4(fire * i.color.rgb * mask, mask * _Density);
            }
            ENDCG
        }
    }
}
