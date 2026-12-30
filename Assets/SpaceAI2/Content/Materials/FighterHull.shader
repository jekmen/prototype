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
        [Toggle(_ENGINE_DAMAGE)] _EngineDamage ("Independent engine damage", Float) = 0
        _DamageScale ("Damage effect scale", Float) = 1
        [NoScaleOffset] _Scoria ("Exposed engine metal", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0
        #pragma shader_feature_local _ENGINE_DAMAGE
        sampler2D _MainTex, _BumpMap, _Mask;
        half4 _Color, _EmissionColor;
        half _Fill;
        #if defined(_ENGINE_DAMAGE)
        #include "../DriveDamage.cginc"
        sampler2D _Scoria;
        float _DamageScale;
        half _Overload;
        #endif

        struct Input
        {
            float2 uv_MainTex;
            half3 viewDir;
            float2 canopy;
            #if defined(_ENGINE_DAMAGE)
            float3 hullPosition;
            #endif
        };

        // UV1 tags canopy panes on fighters and alternate engine parts on heavy hulls.
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.canopy = v.texcoord1.xy;
            #if defined(_ENGINE_DAMAGE)
            float failure = DriveFailure(o.canopy.x);
            if (HideDrive(o.canopy.x, failure)) v.vertex.xyz = 0;
            o.canopy.x = failure;
            o.hullPosition = v.vertex.xyz;
            #endif
        }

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

            #if defined(_ENGINE_DAMAGE)
            // Soot on the mounting plate. Leave neighbouring operating nozzles lit.
            half burn = 0;
            float invScale = rcp(max(_DamageScale, 0.01));
            [unroll] for (int j = 0; j < 3; j++)
            {
                float3 d = (IN.hullPosition - _Burns[j].xyz) * (float3(.34,.38,.32) * invScale);
                burn = max(burn, step(.5, _Burns[j].w) * saturate(1.1 - dot(d,d)));
            }
            half scale = saturate(burn * (1.7 + mask.g - .7));
            o.Emission *= 1 - scale;
            o.Albedo *= 1 - scale * .76;
            o.Smoothness *= 1 - scale * .6;
            UNITY_BRANCH if (IN.canopy.x > .5)
            {
                float age = max(0, _Time.y + 1 - IN.canopy.x);
                half glow = .33 + .67 * exp2(-age * .32);
                half pulse = .96 + .04 * sin(_Time.y * 6 + dot(IN.hullPosition, float3(9,4,3)));
                float3 local = IN.hullPosition * invScale;
                float2 p = (local.xy + local.z * float2(.48,.71)) * .69;
                half3 crust = tex2D(_Scoria, p).rgb - .5;
                half3 grain = tex2D(_Scoria, p * 3.8 + crust.bg * .33).rgb - .5;
                half fault = saturate((.09 - abs(crust.g + grain.r * .46)) * 12);
                half h = saturate(IN.canopy.y * (pulse + .85 * crust.r + .66 * grain.b + .46 * fault));
                half hot = h * h * glow;
                o.Albedo *= saturate(.79 - h * .84 + grain.b + .67 * crust.b);
                o.Normal = normalize(o.Normal + half3(crust.rg * .46 + grain.gb * .32,0));
                o.Smoothness = saturate(.31 + .28 * grain.r + .35 * crust.b);
                o.Emission = half3(.012,.017,.024) * (.36 + grazing)
                           + half3(4.9,.32,.01) * hot * h * h
                           + half3(3.1,2.4,.74) * hot * hot * hot * h;
            }
            if (_Overload > 0)
            {
                // The electrical bus flares through seams and vents before the core ruptures.
                half z = IN.hullPosition.z * invScale * .055 + .91;
                half front = _Overload * 2.45;
                half pulse = exp2(-abs(z - front) * 5.2);
                half surge = pulse * .53 + pow(_Overload, 4) * 1.65;
                half seams = mask.b * 1.9 * (1 - scale) + saturate(.62 - mask.g) * .67;
                o.Emission += half3(2.5,.31,.021) * surge * (seams + .061 * grazing);
                o.Emission += half3(.7,.19,.026) * surge * surge * mask.b * (1 - scale);
                o.Albedo *= 1 - .41 * _Overload;
            }
            #else
            if (IN.canopy.x > 41.5)
            {
                half pirate = saturate(IN.canopy.y);
                half3 tint = lerp(half3(.24,.094,.024), half3(.063,.036,.049), pirate);
                half3 horizon = lerp(half3(.52,.245,.085), half3(.51,.105,.039), pirate);
                o.Albedo = tint;
                o.Normal = half3(0,0,1);
                o.Metallic = .71;
                o.Occlusion = 1;
                o.Smoothness = .92;
                half3 view = normalize(IN.viewDir);
                half rim = pow(1 - saturate(view.z), 3);
                o.Emission = .125 * tint + rim * .55 * horizon;
            }
            #endif
        }
        ENDCG
    }
    FallBack "Diffuse"
}
