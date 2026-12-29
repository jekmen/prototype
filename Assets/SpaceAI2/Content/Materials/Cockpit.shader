Shader "SpaceAI2/Cockpit"
{
    Properties
    {
        _MainTex ("Console", 2D) = "white" {}
        _Coat ("Ceramic", Color) = (.67,.76,.83,1)
        _Stripe ("Insignia", Color) = (.045,.24,.46,1)
        [HDR] _Light ("Instrument lighting", Color) = (.06,.78,1,1)
        [HideInInspector] _Fire ("Gun light", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "DisableBatching" = "True" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            sampler2D _MainTex;
            float3 _Coat, _Stripe, _Light;
            float _Fire;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 eye : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 uv : TEXCOORD2;
            };

            Varyings vert(appdata_full v)
            {
                Varyings o;
                // At the seat, avoid world-space rounding on sub-millimetre trim far from the origin.
                float3 offset = ObjSpaceViewDir(float4(0,0,0,1));
                o.pos = dot(offset,offset) < .0001 ?
                    mul(UNITY_MATRIX_P, float4(v.vertex.xy, -v.vertex.z, 1)) : UnityObjectToClipPos(v.vertex);
                o.eye = v.vertex.xyz;
                o.normal = v.normal;
                o.uv = float3(v.texcoord.xy, v.texcoord1.x);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // UV2.x selects a finish on the combined frame mesh. The dashboard keeps its own UVs.
                half id = floor(i.uv.z + .5);
                half3 tex = tex2D(_MainTex, i.uv.xy).rgb;
                half3 paint = id < .5 ? tex :
                    id < 1.5 ? half3(.018,.026,.041) :
                    id < 2.5 ? half3(.004,.006,.009) :
                    id < 3.5 ? half3(.071,.094,.125) :
                    id < 4.5 ? half3(.34,.38,.43) :
                    id < 5.5 ? _Coat : id < 6.5 ? _Stripe : half3(.43,.156,.064);
                half sheen = (id == 3 || id == 4 || id == 7) ? .65 : id == 2 ? .035 : .21;
                half3 n = normalize(i.normal);
                half3 v = normalize(-i.eye);
                half3 r = reflect(-v, n);
                half3 sun = normalize(mul((float3x3)unity_WorldToObject, _WorldSpaceLightPos0.xyz));
                float2 p = i.eye.xy / max(.05, i.eye.z);

                // Recesses under the dash hood receive light from the instruments and the canopy.
                half sky = saturate(.52 + n.y * .42 - n.z * .16);
                half rim = pow(1 - saturate(dot(n, v)), 3);
                half direct = saturate(dot(n,sun)) * saturate(sun.z + .55);
                half3 ambient = lerp(half3(.043,.057,.091),half3(.38,.47,.68),sky);
                half3 reflected = _Light * (saturate(-p.y * 1.8) * .24 + .03);
                half3 highlight = _Light * _Fire * saturate(1.25 - abs(p.y)) * (.18 + .87 * abs(n.x));
                half3 key = _LightColor0.rgb * direct * .56;
                half metal = pow(saturate(r.y * .87 - r.z * .48), 22) + .52 * pow(saturate(abs(r.x) * .91 + r.y * .4), 35);
                half edge = saturate(1 - abs(r.y - .37) * 23);
                float3 seed = frac(floor(i.eye * 1150) * float3(.1031,.103,.0973));
                seed += dot(seed, seed.yzx + 33.33);
                half grain = frac((seed.x + seed.y) * seed.z) - .5;

                half3 c = paint * (ambient + reflected + key + highlight);
                c += (metal + edge * .3) * sheen * (paint + .075);
                c += (rim * sky * .095 + .085 * pow(saturate(dot(r,sun)),45) * direct) * (.27 + sheen);
                c += (reflected + highlight) * sheen * (.045 + rim * .55);
                // Soft spill from the side controls, dash and overhead panel. Dust catches the rim light.
                float2 q = float2(abs(p.x),p.y);
                half3 panel = half3(.43,.64,.92) + _Light;
                float2 delta = q - float2(1.075,-.554);
                half spill = exp2(-dot(delta,delta) * 195);
                delta = q - float2(.09,.70);
                spill += exp2(-dot(delta,delta) * 285) * .66;
                delta = q - float2(.38,-.64);
                spill += exp2(-dot(delta,delta) * 94) * .45;
                c += _Light * spill * (.027 + .06 * sheen + .14 * rim);
                float bevel = smoothstep(.57,.85,abs(n.x)) * (1 - smoothstep(.43,.82,abs(n.z)));
                c += (panel * .09 + key * .18) * sheen * bevel;
                c *= 1 + grain * (id > 0 ? .25 : .1);
                c += _Light * _Fire * (.12 * rim + .022) * smoothstep(.43,1.05,q.x);
                if (id == 0) c += tex * smoothstep(.16, .6, tex.g - tex.r) * 1.15;
                if (id >= 8) c = id == 8 ? _Light * 1.7 : half3(1,.34,.037);
                return half4(c,1);
            }
            ENDCG
        }
    }
}
