Shader "SpaceAI2/Effects/Turret Flash"
{
    Properties
    {
        [Toggle(_VENTS)] _Vents ("Cross vents", Float) = 0
        [KeywordEnum(Off, Twin, Split)] _Rails ("Fighter rails", Float) = 0
        [HDR] _Core ("Incandescent core", Color) = (0.62,0.94,1,1)
        [HDR] _Gas ("Ionised gas", Color) = (0.028,0.44,1,1)
        [HDR] _Glow ("Afterglow", Color) = (0.035,0.12,1,1)
        [NoScaleOffset] _Flow ("Turbulence (RGB)", 2D) = "gray" {}
        _Intensity ("Intensity", Range(0,4)) = 1
        [PerRendererData] _Age ("Pulse age", Range(0,1)) = 0
        [PerRendererData] _Phase ("Variation", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Cull Back ZWrite Off
        Blend One OneMinusSrcAlpha
        ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma shader_feature_local_fragment _VENTS
            #pragma shader_feature_local_fragment _ _RAILS_TWIN _RAILS_SPLIT
            #include "UnityCG.cginc"

            sampler2D _Flow;
            half4 _Core, _Gas, _Glow;
            float _Age, _Phase, _Intensity;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 ray : TEXCOORD1;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xyz;
                float3 ortho = mul((float3x3)unity_WorldToObject, UNITY_MATRIX_V[2].xyz);
                o.ray = -lerp(ObjSpaceViewDir(v.vertex), ortho, unity_OrthoParams.w);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                // Integrate in barrel space. The proxy spans z = -0.5 to 3.9 around the bore.
                float3 size = float3(2.9, 2.9, 4.4);
                float3 dir = normalize(i.ray);
                float3 toFace = (0.5 - sign(dir) * i.local) / max(abs(dir), 0.00001);
                float3 path = dir * min(toFace.x, min(toFace.y, toFace.z)) * size;
                float3 start = i.local * size + float3(0, 0, 1.7);
                float radialStep = max(0.00001, dot(path.xy, path.xy));
                float u = -dot(start.xy, path.xy) / radialStep;
                float2 closest = start.xy + u * path.xy;
                float span = 1.95 - dot(closest, closest);
                clip(span);
                float extent = sqrt(span / radialStep);
                float first = saturate(u - extent);
                float last = saturate(u + extent);

                float t = saturate(_Age);
                float attack = smoothstep(0, 0.16, t);
                float pulse = (1 - smoothstep(0.12, 0.73, t)) * (0.76 + 0.24 * attack);
                float expand = 1 - (1 - t) * (1 - t);
                float radius = 0.16 + 1.02 * expand;
                float shockZ = 0.08 + 1.36 * expand;
                float shockWidth = 0.024 + 0.05 * t;
                float shock = (1 - smoothstep(0.28, 0.88, t));
                #if defined(_RAILS_TWIN) || defined(_RAILS_SPLIT)
                    // A sharper, faster front for the small calibre barrels.
                    radius = 0.125 + 0.85 * expand;
                    shockZ = 0.11 + 1.94 * expand;
                    shockWidth *= 0.82;
                    shock *= 1 - smoothstep(0.24, 0.65, t);
                #endif
                float mip = clamp(log2(max(1, i.pos.w * 0.22)), 0.3, 3.5);
                #ifdef _VENTS
                    float reach = (1.22 + 1.47 * attack) * (1 - 0.58 * t);
                    float spread = 0.42;
                #else
                    float reach = (1.38 + 2.26 * attack) * (1 - 0.51 * t);
                    float spread = 0.23;
                #endif
                float2 scroll = float2(_Phase * 3.7 - t * 1.28, _Phase + t * 0.07);
                const int samples = 32;
                float3 stepRay = path * ((last - first) / samples);
                float3 origin = start + path * first;
                float4 sum = 0;

                [loop] for (int j = 0; j < samples; j++)
                {
                    float3 p = origin + stepRay * (j + 0.5);
                    float r = length(p.xy);
                    float z = saturate(p.z / reach);
                    float2 uv = float2(p.z * 0.26, p.x * 0.58 + p.y * 0.23) + scroll;
                    float3 wind = tex2Dlod(_Flow, float4(uv, 0, mip)).rgb - 0.5;
                    float2 uv2 = float2(p.y - p.x * 0.37, p.z * 0.51) + scroll.yx + wind.xy * 0.25;
                    float3 noise = wind + 0.60 * (tex2Dlod(_Flow, float4(uv2, 0, mip + 0.5)).rgb - 0.5);

                    // A dense lance breaks up into trailing tongues of plasma as it cools.
                    float taper = 1 - z * z;
                    float plume = smoothstep(-0.02, 0.13, p.z) * taper;
                    float belly = smoothstep(0, 0.32, z) * (1 - smoothstep(0.30, 1, z));
                    float width = 0.105 + spread * belly + 0.16 * expand;
                    float2 distorted = p.xy + noise.xy * (0.04 + z * 0.31 + t * 0.65);
                    float bore = (0.091 + belly * 0.06) * (1 - 0.45 * z);
                    #ifdef _RAILS_TWIN
                        // Vigil has two stacked bores. Both feed a single, tightly focused bolt.
                        float merge = smoothstep(0.11, 1.21, p.z);
                        distorted.y = abs(distorted.y) - 0.156 * (1 - merge);
                        distorted.xy -= noise.xy * 0.14 * z;
                        width *= 0.47 + merge * 0.36;
                        bore *= 0.65 + merge * 0.14;
                    #elif defined(_RAILS_SPLIT)
                        // Umbra's rectangular rail sheds two swept lateral sheets of hot gas.
                        float fan = smoothstep(0, 0.18, p.z) * (1 - smoothstep(0.61, 2.13, p.z));
                        float2 sheet = float2(abs(distorted.x) - (0.06 + 0.55 * p.z), distorted.y * 1.43);
                        float wing = exp2(-dot(sheet, sheet) * 83) * fan;
                        sum.xy += float2(0.28, 1.74) * wing;
                        distorted.y *= 1.27;
                        width *= 0.88;
                    #endif
                    float q = length(distorted) / (width * (1 + noise.z * 0.58));
                    float gas = exp2(-2.95 * q * q) * plume * saturate(0.85 + noise.z * 1.3);
                    float core = exp2(-1.85 * dot(distorted, distorted) / (bore * bore)) * plume;
                    float halo = exp2(-4.3 * r * r - 1.85 * (p.z - 0.31) * (p.z - 0.31));

                    #ifdef _VENTS
                        // Four short, swept side jets at the muzzle brake.
                        float2 sides = abs(p.xy + noise.xy * (0.04 + 0.34 * r));
                        float2 jet = float2(min(sides.x, sides.y), p.z + 0.20 - r * 0.58);
                        float vent = exp2(-dot(jet, jet) * 76) * (1 - smoothstep(0.22, 0.68 + 0.58 * attack, r));
                        gas += vent * 0.94;
                        core += vent * 0.22;
                    #endif

                    // The compression front travels independently of the collapsing central flame.
                    float2 d = float2(r - radius, p.z - shockZ) + noise.xz * (0.016 + t * 0.18);
                    #ifdef _RAILS_SPLIT
                        d.x += length(p.xy * float2(0.86, 1.65)) - r;
                        d.y -= abs(p.x) * 0.28;
                    #endif
                    float thickness = shockWidth * shockWidth + dot(stepRay, stepRay) * 0.095;
                    float rim = exp2(-dot(d, d) / thickness) * saturate(0.87 + noise.y * (0.65 + 3 * t));
                    sum += float4(core, gas, halo, rim);
                }

                sum *= length(stepRay);
                float gas = sum.y * (3.85 * pulse + 0.86 * (1 - t));
                float shockLight = sum.w * shock;
                float3 light = _Core.rgb * (sum.x * pulse * 15);
                light += _Gas.rgb * (gas + shockLight * 3.8);
                light += _Glow.rgb * (sum.z * (0.16 * pulse + 0.105 * (1 - t)) + shockLight * 1.6);
                // Extinction keeps the colour of the plume visible against sunlit white armour.
                float fade = _Intensity * (1 - smoothstep(0.72, 1, t));
                float opacity = 1 - exp2(-fade * (gas * 1.52 + shockLight * 4.2 + sum.z * pulse * 0.28));
                return half4(light * fade, opacity);
            }
            ENDCG
        }
    }
}
