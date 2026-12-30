Shader "SpaceAI2/Effects/Plasma Bloom"
{
    Properties
    {
        [NoScaleOffset] _Flow ("Turbulence", 2D) = "gray" {}
        _Heat ("Temperature", Range(0, 3)) = 1
        _Opacity ("Occlusion", Range(0, 1)) = .9
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off Cull Off Blend One OneMinusSrcAlpha ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _Flow;
            half _Heat, _Opacity;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            // UV, AgePercent and StableRandomX share the same stream as Explosion Wave.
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
                float2 p = i.uv.xy * 2 - 1;
                float r2 = dot(p,p);
                float t = i.uv.z;
                float seed = i.uv.w;
                // A projected hemisphere rolls outwards as the gas expands. Use two
                // independently travelling fields to break up the leading edge.
                float h = sqrt(saturate(1 - r2));
                float2 uv = p * (.74 - .21 * t - .22 * h) + seed * float2(3.21, 1.7);
                half3 eddy = tex2D(_Flow, uv + t * float2(.17, -.23)).rgb - .5;
                half3 fold = tex2D(_Flow, uv * 2.45 + eddy.gb * .38 - t * .16).rgb - .5;
                half3 roll = tex2D(_Flow, uv * 5.57 + eddy.br * .65 + fold.rg * .39 + t * .25).rgb - .5;
                half grain = tex2D(_Flow, uv * 15.1 + fold.rb * .74 + roll.bg * .41).g - .5;
                half billow = eddy.r + .56 * fold.b + .27 * roll.g + .13 * grain;
                half depth = .57 - r2 + billow * .86;
                half skin = saturate(depth * 6 + .22) * (1 - smoothstep(.70, .98, r2));
                half fissure = exp2(-abs(eddy.g + fold.g * .63 + roll.r * .36 + .14 * grain) * 17);
                half gas = saturate(.5 + 1.65 * (eddy.b + fold.r * .64 + roll.b * .41 + grain * .22));
                half ridge = exp2(-abs(depth - .085) * 14);
                half core = exp2(-r2 * 4.8) * (1 - smoothstep(.045,.45,t));
                half field = .43 + .51 * gas + .39 * fissure + .23 * ridge + .16 * billow;
                half heat = saturate((field - .97 * t + .49 * core) * _Heat);
                half flux = heat * heat;
                half3 radiance = half3(2.42,.155,.009) * flux * heat
                               + half3(.88,1.14,.093) * flux * flux * heat
                               + half3(.84,1.12,1.07) * flux * flux * flux * flux;
                half burn = smoothstep(.0,.24,heat + .12 * gas);
                half fade = i.color.a * skin * burn * (1 - smoothstep(.47, 1,t));
                return half4(i.color.rgb * radiance * fade, _Opacity * fade);
            }
            ENDCG
        }
    }
}
