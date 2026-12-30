Shader "SpaceAI2/Flight Glass"
{
    Properties
    {
        _Color ("Coating", Color) = (.69,.38,.14,.54)
        _Edge ("Grazing reflection", Color) = (.79,.88,1,1)
        _Reflection ("Reflection", Range(0,1)) = .65
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            half4 _Color, _Edge;
            half _Reflection;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 n : TEXCOORD0;
                float3 v : TEXCOORD1;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.v = WorldSpaceViewDir(v.vertex);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.n);
                half3 v = normalize(i.v);
                half3 r = reflect(-v,n);
                half rim = pow(1 - saturate(dot(v,n)), 3.2);
                half sun = pow(saturate(dot(r,_WorldSpaceLightPos0.xyz)), 64);
                half sky = smoothstep(-.4,.74,r.y);
                half band = pow(saturate(dot(r,half3(-.57,.79,.22))), 8);
                half3 coating = _Color.rgb * (.26 + .48 * sky + .55 * rim);
                half3 spec = _Edge.rgb * (.024 * sky + band * .33 + rim * .86 + sun * 2);
                return half4(coating + _Reflection * spec, saturate(_Color.a + rim * .39 + sun * .28));
            }
            ENDCG
        }
    }
}
