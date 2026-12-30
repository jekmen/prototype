Shader "SpaceAI2/Effects/Explosion Sparks"
{
    Properties
    {
        [HDR] _Color ("Spark radiance", Color) = (4,1.74,0.38,1)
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
            half4 _Color;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            v2f vert(float4 position : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(position);
                o.uv = uv;
                o.color = color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                half flare = exp2(-dot(p,p) * 3.2);
                half core = exp2(-p.x*p.x*2.7 - p.y*p.y*24);
                half atten = saturate((1 - p.x*p.x) * (1 - p.y*p.y));
                half3 hot = (core + flare * 0.24) * _Color.rgb * i.color.rgb;
                return half4(hot * (atten * i.color.a), 0);
            }
            ENDCG
        }
    }
}
