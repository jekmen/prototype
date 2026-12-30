Shader "SpaceAI2/Flight Paint"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _MainTex ("Livery", 2D) = "white" {}
        [NoScaleOffset] _Finish ("Coat, roughness, metal, variation", 2D) = "black" {}
        [NoScaleOffset] _Glow ("Emission", 2D) = "black" {}
        [NoScaleOffset] _BumpMap ("Surface normal", 2D) = "bump" {}
        [NoScaleOffset] _Occlusion ("Ambient occlusion", 2D) = "white" {}
        [NoScaleOffset] _Grain ("Paint grain", 2D) = "gray" {}
        _Variation ("Variation mask strength", Range(0,1)) = 0
        _Emission ("Lights", Range(0,10)) = 4
        [Toggle(_DISTANT)] _Distant ("Single UV exterior", Float) = 0
        [Toggle(_DECK)] _Deck ("Cockpit lighting", Float) = 0
        [HideInInspector] _Fire ("Gun light", Float) = 0
        [HideInInspector] _Impact ("Shield flare", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert nolightmap
        #pragma target 3.5
        #pragma shader_feature_local _DISTANT
        #pragma shader_feature_local _DECK
        sampler2D _MainTex, _Finish, _Glow, _BumpMap, _Occlusion, _Grain;
        half4 _Color;
        half _Emission, _Variation, _Fire, _Impact;

        struct Input
        {
            float2 paint;
            float2 surface;
            float3 local;
            float3 worldRefl;
            float3 viewDir;
            INTERNAL_DATA
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.local = v.vertex.xyz;
            o.surface = v.texcoord.xy;
            #if defined(_DISTANT)
                // The distant meshes carry a single set of UVs and authored normals.
                o.paint = v.texcoord.xy;
            #else
                o.paint = v.texcoord1.xy;
            #endif
            // Point samples in the palette have no meaningful tangent basis.
            if (dot(v.tangent.xyz,v.tangent.xyz) < .1)
            {
                float3 axis = abs(v.normal.y) < .9 ? float3(0,1,0) : float3(1,0,0);
                v.tangent = float4(normalize(cross(axis,v.normal)),1);
            }
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half4 finish = tex2D(_Finish, i.paint);
            half3 paint = tex2D(_MainTex, i.paint).rgb * _Color.rgb;
            half3 glow = tex2D(_Glow, i.paint).rgb;
            half ao = 1;
            half roughness = finish.g;
            half3 n = half3(0,0,1);
            #if !defined(_DISTANT)
                n = UnpackNormal(tex2D(_BumpMap, i.surface));
                ao = tex2D(_Occlusion, i.surface).r;
                float2 q = i.local.xz + i.local.y * float2(.69, -.77);
                float2 crossUV = i.local.zy + i.local.x * float2(-.83, .55);
                half grain = (tex2D(_Grain, q * 2.75).r + tex2D(_Grain, crossUV * 2.4).g) * .5 - .5;
                roughness += grain * .115;
                paint *= 1 + .52 * _Variation * finish.a * (tex2D(_Grain, q * .162).r - .5);
            #endif

            #if defined(_DECK)
                paint *= .67;
            #endif
            o.Albedo = paint;
            o.Normal = n;
            o.Metallic = finish.b;
            o.Smoothness = saturate(1 - roughness * (1 - .18 * finish.r));
            o.Occlusion = ao;

            // The dark space sky has little indirect light. Keep edge reflections directional.
            half rim = pow(1 - saturate(abs(dot(normalize(i.viewDir), n))), 4);
            half3 r = normalize(WorldReflectionVector(i, n));
            half sky = saturate(.5 + .5 * r.y);
            half band = pow(saturate(dot(r, half3(-.45,.63,-.63))), 5);
            half3 bounce = lerp(half3(.088,.103,.155), half3(.41,.51,.65), sky);
            half3 spec = lerp(.04, paint, finish.b);
            half3 ambient = bounce * paint * .38 + (spec + rim * .22) *
                (bounce + half3(1.22,1.3,1.4) * band) * o.Smoothness;
            #if defined(_DECK)
                ambient += paint * (.21 + .9 * _Fire + .72 * _Impact);
                ambient += half3(.026,.054,.084) * rim;
                // Reduce specular glare on the dark display faces.
                if (abs(finish.r - .038) < .005) { o.Smoothness = .16; ambient *= .12; }
            #endif
            o.Emission = glow * _Emission + ambient * ao;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
