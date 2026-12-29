Shader "SpaceAI2/Fighter Hull"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Base color", 2D) = "white" {}
        [NoScaleOffset] _BumpMap ("Normal", 2D) = "bump" {}
        [NoScaleOffset] _Mask ("Metallic (R) AO (G) Emission (B) Smoothness (A)", 2D) = "black" {}
        [HDR] _EmissionColor ("Running lights", Color) = (0.25,1.4,3,1)
        _Fill ("Space fill", Range(0,0.3)) = 0.095
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap, _Mask;
        half4 _Color, _EmissionColor;
        half _Fill;

        struct Input
        {
            float2 uv_MainTex;
            half3 viewDir;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half4 mask = tex2D(_Mask, IN.uv_MainTex);
            o.Albedo = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            o.Metallic = mask.r;
            o.Occlusion = mask.g;
            o.Smoothness = mask.a;

            // The demo sky has no reflection probes. Keep shaded silhouettes legible against it.
            half grazing = 1 - saturate(dot(normalize(IN.viewDir), o.Normal));
            half3 fill = half3(0.52, 0.71, 1) * _Fill * o.Occlusion;
            o.Emission = mask.b * _EmissionColor.rgb + fill * (o.Albedo + grazing * grazing * 0.15);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
