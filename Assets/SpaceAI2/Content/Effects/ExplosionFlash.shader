Shader "SpaceAI2/Effects/Explosion Flash"
{
    Properties
    {
        [HDR] _Light ("Plasma", Color) = (0.46, 0.77, 1, 1)
        _Intensity ("Flare", Range(0,3)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off Cull Off Blend One One ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Light;
            half _Intensity;
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            v2f vert(float4 position : POSITION, float3 uv : TEXCOORD0, half4 color : COLOR)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(position);
                o.uv = uv;
                o.color = color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv.xy * 2 - 1;
                float r2 = dot(p,p);
                half fade = saturate(1-r2);
                half pulse = 1 - smoothstep(0.04, 0.59, i.uv.z);
                half hot = exp2(-r2 * 154);
                half disc = exp2(-sqrt(r2) * 10);
                half beam = exp2(-abs(p.y)*118 - abs(p.x)*3.9);
                half fringe = exp2(-abs(p.y)*520 - abs(p.x)*2.65);
                half3 corona = lerp(half3(1,0.135,0.022), _Light.rgb, pulse);
                half3 light = corona * (disc * 1.19 + pulse * (beam * 1.32 + fringe * 1.26));
                light += half3(1,0.83,0.56) * hot * (0.56 + pulse * 2.1);
                return half4(light * fade * i.color.a * _Intensity, 0);
            }
            ENDCG
        }
    }
}
