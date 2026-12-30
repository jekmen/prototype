Shader "SpaceAI2/Effects/Explosion Trail"
{
    Properties
    {
        [NoScaleOffset] _Flow ("Turbulence", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Blend One One ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Flow;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(vertex);
                o.uv = uv;
                o.color = color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half turbulence = tex2D(_Flow, i.uv * float2(2.6,0.26)).g;
                half y = (i.uv.y * 2 - 1);
                half falloff = saturate(1 - y*y);
                half bright = (0.25 + 2.7 * turbulence * turbulence) * falloff * i.color.a;
                return half4(half3(2.4,0.61,0.13) * i.color.rgb * bright, 0);
            }
            ENDCG
        }
    }
}
