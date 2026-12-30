Shader "SpaceAI2/Display Inlay"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Emission", 2D) = "black" {}
        _Emission ("Illumination", Range(0,10)) = 4
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half _Emission;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(tex2D(_MainTex, i.uv).rgb * _Emission,1);
            }
            ENDCG
        }
    }
}
