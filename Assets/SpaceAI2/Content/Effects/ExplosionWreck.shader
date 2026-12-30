Shader "SpaceAI2/Effects/Explosion Wreck"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Hull paint", 2D) = "white" {}
        [NoScaleOffset] _Flow ("Turbulence", 2D) = "gray" {}
        [PerRendererData] _Age ("Age", Float) = 0
        [PerRendererData] _Variation ("Impulse variation", Float) = 0
        [Toggle(_CAPITAL)] _Capital ("Heavy sections", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma shader_feature_local _CAPITAL
            #include "UnityCG.cginc"
            #if defined(_CAPITAL)
            #include "../DriveDamage.cginc"
            #endif
            sampler2D _MainTex, _Flow;
            float _Age, _Variation;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 heat : TEXCOORD2;
                half3 normal : TEXCOORD3;
                half3 eye : TEXCOORD4;
                #if defined(_CAPITAL)
                half2 drive : TEXCOORD5;
                #endif
            };

            float3 rotate(float3 v, float3 axis, float2 sc)
            {
                return v * sc.y + cross(axis, v) * sc.x + axis * dot(axis, v) * (1 - sc.y);
            }

            // The editor bakes one pivot and one random phase per rigid piece into the low LOD.
            v2f vert(float4 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0,
                     float4 pivot : TEXCOORD1, float4 impulse : TEXCOORD2, float2 drive : TEXCOORD3)
            {
                float seed = pivot.w + _Variation;
                float3 random = frac(seed * float3(17.31, 31.7, 91.3)) - 0.5;
                float3 axis = normalize(random + float3(0,0.07,0.05));
                float t = saturate(_Age);
                float flight = max(0, t - 0.024 * abs(random.y));
                float2 sc;
                sincos(flight * (5.5 + 9 * abs(random.z)), sc.x, sc.y);
                float3 path = impulse.xyz + random * 0.39;
                float3 offset = path * (47 * flight + 6 * (1 - exp2(-15 * flight)));
                float life = saturate((1 - t) * 3.6 - 0.59 - random.x);
                #if defined(_CAPITAL)
                // Outer plating and pods peel away first. Dense sections tumble more slowly.
                flight = max(0, t - (0.055 + random.y * 0.08));
                sincos(flight * (1.45 + 5.2 * abs(random.z)), sc.x, sc.y);
                offset = (impulse.xyz + random * 0.6) * (37 * flight + 4.5 * (1 - exp2(-12 * flight)));
                life = saturate((1 - t) * 4.6 - 0.5 - random.x);
                #endif
                float3 q = rotate(vertex.xyz - pivot.xyz, axis, sc);
                float3 pos = pivot.xyz + q * smoothstep(0, 0.55, life) + offset;
                #if defined(_CAPITAL)
                if (HideDrive(drive.x, DriveFailure(drive.x))) pos = 0;
                #endif
                v2f o;
                o.pos = UnityObjectToClipPos(float4(pos, 1));
                o.uv = uv;
                o.local = vertex.xyz;
                o.normal = UnityObjectToWorldNormal(rotate(normal, axis, sc));
                o.eye = WorldSpaceViewDir(float4(pos,1));
                o.heat = float3(impulse.w, dot(rotate(normal, axis, sc), -path), random.z);
                #if defined(_CAPITAL)
                o.drive = half2(step(.5, -drive.x), drive.y);
                #endif
                return o;
            }

            half4 frag(v2f i, float face : VFACE) : SV_Target
            {
                half3 base = tex2D(_MainTex, i.uv).rgb;
                half3 n = normalize(i.normal) * sign(face);
                half3 eye = normalize(i.eye);
                half3 grain = tex2D(_Flow, i.local.xz * 0.64 + i.local.y * 0.23).rgb;
                half rim = pow(1 - saturate(dot(n, eye)), 3);
                half sun = saturate(dot(n, half3(0.39, 0.82, -0.41)));
                half3 metal = (0.032 + base * 0.47) * (0.19 + sun * 0.8) + rim * half3(0.035,0.052,0.085);
                half scatter = grain.g * 0.64 + grain.r * 0.36;
                half heat = saturate(0.85 - i.heat.x * 3.2 + (scatter - 0.56) * 1.22 - _Age * 1.72);
                half back = saturate(i.heat.y * sign(face) + 0.12);
                half flash = exp2(-_Age * 13);
                half3 burn = half3(1.65,0.19,0.019) * heat * heat + half3(2.5,1.4,0.49) * pow(heat, 6);
                half3 bounce = (back * (base * 1.5 + 0.24) + (rim + 0.14) * scatter) * half3(1.6,0.32,0.049) * flash;
                #if defined(_CAPITAL)
                half fresh = saturate(1.22 - _Age * 1.38);
                half seam = exp2(-max(0,i.heat.x) * 7.7) * saturate(0.9 + (scatter - .48) * 3);
                half inside = face < 0 ? 1 : 0;
                half heatMap = fresh * (seam * .78 + inside * (.09 + scatter * .55));
                heatMap = max(heatMap, fresh * i.drive.y * saturate(.57 + grain.r));
                burn += half3(2.8,.29,.018) * heatMap * heatMap + half3(1.6,1.15,.42) * pow(heatMap,5);
                metal *= 1 - max(inside * .84, i.drive.x * .8);
                #endif
                return half4(metal + bounce + burn * (0.55 + scatter + i.heat.z), 1);
            }
            ENDCG
        }
    }
}
