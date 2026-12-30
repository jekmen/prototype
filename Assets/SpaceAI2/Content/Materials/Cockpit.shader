Shader "SpaceAI2/Cockpit"
{
    Properties
    {
        [NoScaleOffset] _Nebula ("Reflected sky", 2D) = "black" {}
        [NoScaleOffset] _CabinMask ("Seat lighting (occlusion, sky, edges)", 2D) = "white" {}
        _Coat ("Ceramic", Color) = (.67,.76,.83,1)
        _Stripe ("Insignia", Color) = (.045,.24,.46,1)
        [HDR] _Light ("Instrument lighting", Color) = (.06,.78,1,1)
        [HideInInspector] _Impact ("Shield flare", Float) = 0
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
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma target 3.0
            #include "CockpitView.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _CabinMask, _Nebula;
            float3 _Coat, _Stripe, _Light;
            float _Fire, _Impact;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 eye : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 uv : TEXCOORD2;
                float3 view : TEXCOORD3;
                SHADOW_COORDS(4)
            };

            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos = CockpitClipPos(v.vertex);
                o.eye = v.vertex.xyz;
                o.view = FromPilotSeat() ? _PilotEye.xyz - v.vertex.xyz : ObjSpaceViewDir(v.vertex);
                o.normal = v.normal;
                TRANSFER_SHADOW(o);
                o.uv = float3(v.texcoord.xy, v.texcoord1.x);
                return o;
            }

            half grain(float2 xy)
            {
                float3 seed = frac(floor(xy).xyx * float3(.1031,.103,.0973));
                seed += dot(seed, seed.yzx + 33.33);
                return frac((seed.x + seed.y) * seed.z) - .5;
            }

            half pool(float2 offset, float2 size)
            {
                float2 d = offset / size;
                return exp2(-dot(d,d));
            }

            // Broad sources overhead, the two side windows and the reflected instrument light.
            half3 environment(half3 ray, half rough, half3 panel)
            {
                half blur = .025 + rough * rough;
                half edge = saturate((ray.y + .22) / blur);
                half roof = saturate((.54 - ray.y) / blur);
                half window = edge * roof * saturate((abs(ray.x) - .62) / blur);
                half overhead = saturate((ray.y - .58) / blur) * saturate((ray.z + .2) / blur);
                half sweep = exp2(-abs(ray.y + .17 * ray.x - .28) * 32 / (1 + rough * 7));
                half3 sky = half3(.43,.62,.91) * (window * .56 + overhead + sweep * .3);
                half console = saturate((-ray.y - .38) / blur) * saturate((.23 - abs(ray.z)) / blur);
                return (sky + console * panel * .22) * (1.1 - rough * .69);
            }

            half4 frag(Varyings i) : SV_Target
            {
                // The light map follows the full shell, including the back of each panel.
                int id = (int)floor(i.uv.z + .5);
                half3 mask = tex2D(_CabinMask, i.uv.xy).rgb;
                half3 n = normalize(i.normal);
                float2 px = i.eye.xy * 1250 + i.eye.z * float2(513, 881);
                half3 v = normalize(i.view);
                half3 sun = mul((float3x3)unity_WorldToObject, _WorldSpaceLightPos0.xyz);
                sun *= rsqrt(max(.0001,dot(sun,sun)));
                float3 q = float3(abs(i.eye.x), i.eye.yz);

                half3 paint = half3(.023,.03,.042);
                half rough = .42, metal = .31;
                if (id == 2) { paint = half3(.006,.008,.011); rough = .74; metal = 0; }
                if (id == 3) { paint = half3(.088,.103,.131); metal = .68; rough = .32; }
                if (id == 4) { paint = half3(.50,.55,.61); metal = .85; rough = .23; }
                if (id == 5) { paint = _Coat; metal = .12; rough = .26; }
                if (id == 6) { paint = _Stripe; metal = .23; rough = .3; }
                if (id == 7) { paint = half3(.47,.22,.094); metal = .79; rough = .31; }
                if (id == 10) { paint = half3(.36,.022,.013); metal = .38; rough = .29; }
                if (id == 13) { paint = half3(.008,.013,.022); rough = .19; metal = .42; }
                if (id == 14) { paint = half3(.022,.028,.034); rough = .57; metal = .12; }
                if (id == 15) { paint = half3(.165,.173,.19); metal = .68; rough = .31; }
                if (id == 16) { paint = half3(.004,.006,.009); rough = .51; metal = .22; }
                if (id == 17) { paint = half3(.235,.254,.293); metal = .73; rough = .21; }

                if (id == 18) { paint = half3(.058,.064,.071); rough = .83; metal = 0; }

                float2 weave = float2(px.x + px.y, px.x - px.y);
                half grit = grain(px * 1.14);
                half fibers = sin(weave.x * 1.38) * cos(weave.y * 1.11);
                paint *= 1 + .11 * grit + (id == 14 || id == 18 ? .18 * fibers : 0);
                half brushed = grain(float2(px.x * .12, px.y * 1.38));
                paint *= 1 + (.18 * brushed + .09 * grit) * metal;
                half occlusion = saturate(mask.r * mask.r * 1.19);
                paint += metal * mask.b * mask.b * (.004 + .033 * saturate(grit * 1.75 + .25));
                rough = saturate(rough + grit * .066);
                half facing = saturate(dot(n,v));
                half3 r = reflect(-v,n);
                half3 f0 = lerp(half3(.036,.039,.043),paint,metal);
                half3 fresnel = lerp(f0,1,pow(1-facing,5) * (1-rough));
                half shadow = SHADOW_ATTENUATION(i);
                half3 key = _LightColor0.rgb * shadow * smoothstep(-.35, .35, sun.y + sun.z * .45);
                half nl = saturate(dot(n,sun));
                half gloss = exp2((saturate(dot(r,sun))-1) * 17 / max(.025, rough * rough));
                // Light scattered through the canopy colours the side facing the sun.
                half through = saturate(.15 + sun.y + sun.z * .38);
                half nearWindow = saturate(.38 + dot(i.eye.xy, sun.xy) * 1.6);
                half skyFill = through * nearWindow * mask.g;
                half3 ambient = half3(.071,.083,.109) + half3(.38,.47,.63) * mask.g;
                ambient += _LightColor0.rgb * (.35 + .65 * shadow) * skyFill * 1.75;
                half3 fromSky = ambient + key * nl * (.36 + mask.g * 3.25);
                half3 lamp = _Light * .84 + half3(.047,.094,.14);
                half3 flash = lerp(lamp,half3(.18,.65,1),_Impact) * (_Fire + _Impact * .68);
                half kick = saturate(abs(n.x) + n.z * .15 + .18);
                half3 lighting = fromSky + flash * kick * .86;
                half3 fill = half3(.78,.86,1) * saturate(.18 + n.y * .92 + .28 * abs(n.x) - n.x * .22);
                half3 c = paint * (lighting + fill * .37) * (1 - .38 * metal);
                c += fill * metal * (.018 + .042 * mask.b) * (1 - rough);
                half3 rimLight = half3(.35,.47,.71) * saturate(r.x * .49 + r.y * .72 + .27);
                c += (environment(r,rough,lamp) * (.8 + skyFill * 3) + key * gloss * 3.2 + rimLight * .32) * fresnel;
                half stripe = exp2(-abs(r.x + .37 * r.z - .28 * r.y) * 16);
                c += stripe * half3(.48,.62,.86) * (metal * .071 + .017) * (1-rough);
                float3 dir = UnityObjectToWorldDir(r);
                float2 skyUV = float2(atan2(dir.x,dir.z) / (2 * UNITY_PI), asin(clamp(dir.y,-1,1)) / UNITY_PI) + .5;
                half3 reflection = tex2D(_Nebula, skyUV).rgb;
                c += min(reflection, .3) * (3.4 * fresnel + .31 * metal);
                c *= .06 + .94 * occlusion;
                half spill = pool(q.xy - float2(.18,-.32),float2(.21,.125)) * .39;
                spill += pool(q.xy - float2(.42,-.22),float2(.088,.063)) * .64;
                spill += pool(q.xy - float2(.01,.32),float2(.11,.034)) * .46;
                spill += pool(q.xy - float2(.03,-.18),float2(.09,.029)) * .69;
                spill *= smoothstep(.08,.38,q.z);
                spill += pool(q.yz - float2(-.44,.14),float2(.14,.37)) * smoothstep(.19,.42,q.x) * .46;
                c += lamp * spill * (.005 + .019 * metal + .16 * (1-facing)) * (.06 + occlusion);
                c += (flash * .17 + lamp * .013) * (1-facing) * occlusion;
                c += flash * (.008 + .04 * mask.b) * smoothstep(.19,.51,q.x);

                if (id == 12)
                {
                    half margin = pool(q.xy - float2(0,-.32),float2(.11,.09));
                    half band = saturate(1 - abs(r.y - r.x * .49 - .23) * 4);
                    half top = smoothstep(-.42,-.18,q.y);
                    c = half3(.001,.002,.004) + lamp * (.002 + .011 * margin);
                    c += half3(.56,.78,1) * (.008 * band * band + top * top * .004);
                    c += flash * (.009 + .019 * band) + lamp * mask.b * .017;
                    c += min(reflection, .08) * (.03 + .15 * band);
                    c += key * (min(gloss * 1.8, .14) + .015 * nl);
                    c *= .39 + .61 * occlusion;
                }
                if (id == 8) c = lamp * 1.7;
                if (id == 9) c = half3(1,.31,.043);
                if (id == 11) c = half3(.44,.77,1);
                return half4(c,1);
            }
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "CockpitView.cginc"

            struct Varyings { V2F_SHADOW_CASTER; };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                // Built-in forward shadows use this same pass to populate camera depth.
                // Match the colour pass exactly, but leave light-space depth and bias intact.
                if (FromPilotSeat() && UNITY_MATRIX_P._m33 == 0 && !any(unity_LightShadowBias.xyz))
                    o.pos = CockpitClipPos(v.vertex);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
