Shader "SpaceAI2/Flight Instruments"
{
    Properties { [NoScaleOffset] _MainTex ("Glyph distance field", 2D) = "black" {} }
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
            #pragma target 3.0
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
                // The cockpit is projected at a fixed eye point. Keep the centre optically clear.
                if (i.uv.x < -6.5)
                {
                    float2 p = float2((i.uv.x + 7.5) * 2.8, i.uv.y);
                    float lens = length(p * float2(1.09, .93));
                    half band = saturate(1 - abs(p.y + p.x * .56 + .48) * 4);
                    half side = smoothstep(.44,1.14,lens);
                    half reflected = band * band * side;
                    float2 q = abs(p) - float2(.699,.428);
                    half fringe = exp2(-abs(q.x + q.y * .32) * 19) * smoothstep(.31,.88,lens);
                    c.rgb = lerp(half3(.055,.078,.115), c.rgb, saturate(.18 + .52 * reflected + .37 * fringe));
                    c.a *= side * .11 + reflected * .064 + fringe * .078;
                }
                else if (i.uv.x < -4.5)
                {
                    float2 p = float2(i.uv.x * 2 + 11, i.uv.y);
                    float r = length(p);
                    float2 axis = float2(sin(_Time.y * 1.42),-cos(_Time.y * 1.42));
                    float2 q = p / max(r,.001);
                    float d = dot(q,axis);
                    float behind = q.x * axis.y - q.y * axis.x;
                    half trail = pow(saturate(d), 4) * smoothstep(-.012,.01,behind);
                    half beam = exp2(-abs(behind) * 46 * r) * saturate(d);
                    half sector = saturate((-.82-q.y)*16);
                    c.a *= (1-smoothstep(.979,1,r)) *
                        (.009 + .016 * r * r + .037 * sector + .13 * trail + .32 * beam);
                }
                else if (i.uv.x < -2.5)
                {
                    float2 p = float2(2 * i.uv.x + 7, i.uv.y);
                    float mask = saturate(1 - dot(p, p));
                    c.a *= mask * mask;
                }
                else if (i.uv.x < -1.5)
                {
                    float d = abs(i.uv.y);
                    float aa = max(fwidth(i.uv.y),.015);
                    c.a *= min(1,2 / aa) * saturate((1 - d) / aa + .5);
                }
                else if (i.uv.x >= 0)
                {
                    float glyph = tex2D(_MainTex, i.uv).r - .5;
                    float aa = max(fwidth(glyph),.01);
                    c.a *= smoothstep(-aa * .57, aa * .57, glyph);
                }
                return c;
            }
            ENDCG
        }
    }
}
