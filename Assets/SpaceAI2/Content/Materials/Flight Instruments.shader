Shader "SpaceAI2/Flight Instruments"
{
    Properties { [PerRendererData] _MainTex ("Glyphs", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent+100" "RenderType" = "Transparent" "DisableBatching" = "True" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(appdata_full v)
            {
                Varyings o;
                // The cockpit mesh and the instrument plane share the same eye origin.
                o.pos = mul(UNITY_MATRIX_P, float4(v.vertex.xy, -v.vertex.z, 1));
                o.uv = v.texcoord.xy;
                o.color = v.color;
                #ifndef UNITY_COLORSPACE_GAMMA
                o.color.rgb = GammaToLinearSpace(o.color.rgb);
                #endif
                float3 offset = ObjSpaceViewDir(float4(0,0,0,1));
                o.color.a *= dot(offset,offset) < .0001;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = i.color;
                half glyph = tex2D(_MainTex, i.uv).a;
                // Glyphs use atlas UVs. Strokes encode distance from the centre in y.
                if (i.uv.x >= 0) c.a *= smoothstep(.1,.82,glyph);
                else if (i.uv.x < -2.5)
                {
                    float2 p = float2(2 * i.uv.x + 7, i.uv.y);
                    float mask = saturate(1 - dot(p, p));
                    c.a *= mask * mask;
                }
                else if (i.uv.x < -1.5)
                {
                    float d = abs(i.uv.y);
                    c.a *= saturate((1 - d) / max(fwidth(i.uv.y), .01) + .5);
                }
                return c;
            }
            ENDCG
        }
    }
}
