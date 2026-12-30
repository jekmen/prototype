Shader "SpaceAI2/Effects/Corvette Exhaust"
{
    Properties
    {
        [Toggle(_SPLIT_JET)] _Split ("Split chevron", Float) = 0
        [Toggle(_SHEET_JET)] _Sheet ("Rectangular outlet", Float) = 0
        [HDR] _Core ("Hot core", Color) = (0.56,0.84,1,1)
        [HDR] _Mantle ("Inner plasma", Color) = (0.025,0.34,1,1)
        [HDR] _Edge ("Outer plasma", Color) = (0.028,0.095,1,1)
        [NoScaleOffset] _Flow ("Turbulence (RGB)", 2D) = "gray" {}
        _Intensity ("Intensity", Range(0,4)) = 1
        _Distortion ("Heat refraction (pixels)", Range(0,16)) = 6
        _Cells ("Shock cells", Range(1,8)) = 4
        [PerRendererData] _Side ("Nozzle side", Float) = 1
        [PerRendererData] _Thrust ("Thrust", Float) = 1
        [PerRendererData] _Phase ("Phase", Float) = 0
        [PerRendererData] _Fade ("Distance fade", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        GrabPass { "_SpaceExhaustBackground" }
        Cull Back ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma shader_feature_local_fragment _ _SPLIT_JET _SHEET_JET
            #include "UnityCG.cginc"

            sampler2D _SpaceExhaustBackground, _Flow;
            float4 _SpaceExhaustBackground_TexelSize;
            half4 _Core, _Mantle, _Edge;
            float _Intensity, _Distortion, _Cells, _Side, _Thrust, _Phase, _Fade;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 ray : TEXCOORD1;
                float4 grab : TEXCOORD2;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xyz;
                float3 ortho = mul((float3x3)unity_WorldToObject, UNITY_MATRIX_V[2].xyz);
                o.ray = -lerp(ObjSpaceViewDir(v.vertex), ortho, unity_OrthoParams.w);
                o.grab = ComputeGrabScreenPos(o.pos);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 dir = normalize(i.ray);
                float3 toFace = (0.5 - sign(dir) * i.local) / max(abs(dir), 0.00001);
                float3 path = dir * min(toFace.x, min(toFace.y, toFace.z)) * float3(2, 2, 1);
                float3 start = i.local * float3(2, 2, 1) + float3(0, 0, 0.5);
                float u = saturate(-dot(start.xy, path.xy) / max(dot(path.xy, path.xy), 0.0001));
                float3 axis = start + path * u;
                clip(0.94 - dot(axis.xy, axis.xy));

                // Exclude the empty corners of the proxy box from the integration interval.
                float extent = sqrt((0.94 - dot(axis.xy, axis.xy)) / max(dot(path.xy, path.xy), 0.0001));
                float first = saturate(u - extent);
                float span = saturate(u + extent) - first;
                float time = _Time.y + _Phase * 11;
                float mip = clamp(log2(max(1, i.grab.w * 0.11)), 0.6, 4);
                float2 flowUV = float2(axis.z * 0.63 - time * 0.53, axis.y * 0.21 + axis.x * 0.31 + time * 0.031);
                float3 roll = tex2D(_Flow, flowUV).rgb - 0.5;
                float drift = 0.014 * sin(time * 10);
                #if !defined(_SPLIT_JET) && !defined(_SHEET_JET)
                    // The three vanes sweep in opposite directions on the port and starboard engines.
                    float2 swirl = float2(cos(drift * 4), sin(drift * 4));
                #endif
                float4 sum = 0;
                #ifdef _SHEET_JET
                    const int samples = 16;
                #else
                    const int samples = 24;
                #endif
                float3 slice = path * (span / samples);
                float3 nearSample = start + path * first;
                #ifdef _SPLIT_JET
                    float acrossStep = slice.x * _Side * 4.309;
                    float streamStep = slice.z - 0.256 * acrossStep / max(0.1, 15.718 * _Thrust);
                #endif
                [loop] for (int j = 0; j < samples; j++)
                {
                    float3 q = nearSample + slice * (j + 0.5);
                    // The outlet is fixed when the mesh grows or shrinks along its axis.
                    #ifdef _SPLIT_JET
                        float across = q.x * _Side * 4.309;
                        float aft = q.z * 15.718 * _Thrust - 0.55 - 0.256 * across;
                        float t = saturate(aft / max(0.1, 15.718 * _Thrust));
                    #elif defined(_SHEET_JET)
                        float t = q.z;
                        float aft = q.z * length(unity_ObjectToWorld._m02_m12_m22);
                    #else
                        float aft = q.z * 18.24 * _Thrust - 0.055;
                        float t = saturate(aft / max(0.1, 18.24 * _Thrust));
                    #endif
                    float2 xy = q.xy - roll.xy * smoothstep(0, 0.88, t) * 0.25;
                    float2 uv = float2(xy.x + xy.y * 0.29, t - time * 0.84);
                    float3 flow = tex2Dlod(_Flow, float4(uv * float2(0.73, 0.64) + float2(0.05 * time, xy.y * 0.25), 0, mip)).rgb - 0.5;
                    float2 strands = float2(xy.y - xy.x * 0.38, t - time * 0.71);
                    float3 fine = tex2Dlod(_Flow, float4(strands * float2(1.63, 1.04) + flow.xy * 0.165, 0, mip + 0.35)).rgb - 0.5;
                    float3 gas = flow + fine * 0.51;
                    xy += gas.xy * (0.007 + 0.29 * t * t);

                    float phase = _Cells * (t + t * t * 0.16) + gas.z * 0.068 + drift;
                    float cell = 0.5 + 0.5 * cos(phase * 6.283185);
                    float taper = 1 - t * 0.57;
                    float waist = (0.68 + 0.32 * cell) * taper;
                    #ifdef _SPLIT_JET
                        // The two angled sheets merge in the wake. Each starts at its own swept lip.
                        float spread = smoothstep(0, 0.27, t);
                        float converge = saturate((t - 0.01) / 0.34);
                        float gap = 1 - smoothstep(0, 1, converge);
                        float y = (0.716 - 0.159 * across) / 2.927;
                        float normalStep = sign(xy.y) * slice.y + (0.159 / 2.927) * acrossStep * gap
                            + y * (6 / 0.34) * converge * (1 - converge) * streamStep;
                        float width = (0.035 + 0.252 * spread) * waist;
                        float invWidth = rsqrt(width * width + normalStep * normalStep);
                        float2 r = float2(xy.x / (0.461 * waist), (abs(xy.y) - y * gap) * invWidth);
                        float side = max(0, abs(r.x) - (1 - spread) * 0.7);
                        float d = length(float2(side / (0.30 + spread * 0.70), r.y));
                        float focus = exp2(-9 * r.y * r.y) * (1 - smoothstep(0.55, 1, abs(r.x)));
                    #elif defined(_SHEET_JET)
                        // Collimate the hot ribbon at the lip, then let its short axis expand.
                        float spread = smoothstep(0, 0.34, t);
                        float width = (0.157 + 0.26 * spread) * waist;
                        float invWidth = rsqrt(width * width + slice.y * slice.y);
                        float2 r = float2(xy.x / ((0.60 - 0.21 * spread) * waist), xy.y * invWidth);
                        float flat = 0.78 * (1 - spread);
                        float d = length(float2(max(0, abs(r.x) - flat) / (1 - flat), r.y));
                        float focus = exp2(-5.4 * r.y * r.y) * (1 - smoothstep(flat, 1, abs(r.x)));
                    #else
                        // Three arcs of an annular sheet converge behind the central spike.
                        float radius = length(xy);
                        float2 normal = xy * float2(_Side, 1) / max(0.001, radius);
                        float2 third = normal * (4 * normal * normal - 3);
                        float2 twist = float2(1, t * 9);
                        float arc = dot(third, normalize(twist.x * swirl + twist.y * float2(-swirl.y, swirl.x)));
                        float band = smoothstep(-0.74, 0.36, -arc);
                        float converge = saturate((t - 0.05) / 0.315);
                        float ring = 0.375 * (1 - smoothstep(0, 1, converge));
                        // Filter the thin arc over the radial distance travelled in one step.
                        // Widening the profile alone would overexpose the ring at grazing angles.
                        float radialStep = dot(xy, slice.xy) / max(0.001, radius)
                            + (6 * 0.375 / 0.315) * converge * (1 - converge) * slice.z;
                        float width = (0.073 + 0.27 * smoothstep(0.06, 0.365, t)) * waist;
                        float invWidth = rsqrt(width * width + radialStep * radialStep);
                        float d = abs(radius - ring) * invWidth;
                        float focus = exp2(-5.3 * d * d);
                    #endif
                    float tail = t * (1 + gas.z * 0.37);
                    float breakUp = saturate(1.16 + (gas.z + fine.y * 0.6 + roll.z * 0.48 - 0.2) * 2.4 * t);
                    float edge = 1 - smoothstep(0.37, 0.91, dot(q.xy, q.xy));
                    float coverage = width * invWidth;
                    float gate = edge * coverage * smoothstep(0, 0.19, aft) * (1 - smoothstep(0.67, 1, q.z));
                    float shock = exp2(-34 * (d - cell) * (d - cell));
                    float core = focus * (1.1 + 1.74 * (1 - cell)) * exp2(-9.2 * tail);
                    float mantle = (exp2(-2.87 * d * d) * (1.4 - 0.62 * cell) + 0.26 * shock) * exp2(-4.46 * tail);
                    float shear = d - 1.13 - gas.r * 0.37;
                    float veil = (exp2(-1.04 * d * d) + 0.19 * exp2(-17 * shear * shear)) * saturate(1 - tail * 1.08);
                    float heat = saturate(1 - dot(xy, xy) * 1.36) * (1 - smoothstep(0.32, 1, q.z));
                    #if !defined(_SPLIT_JET) && !defined(_SHEET_JET)
                        gate *= lerp(0.19 + 0.81 * band, 1, smoothstep(0.08, 0.36, t));
                    #endif
                    sum += float4(core, mantle, veil * breakUp, heat * heat) * gate;
                }
                sum *= length(slice);
                float3 emission = _Core.rgb * sum.x * 5.92 + _Mantle.rgb * sum.y * 2.32 + _Edge.rgb * sum.z * 1.42;
                #if !defined(_SPLIT_JET) && !defined(_SHEET_JET)
                    // Looking down the nozzle, keep the low-density interior of the ring legible.
                    float2 throat = start.xy + path.xy * ((0.045 - start.z) / min(-0.0001, path.z));
                    float inside = (1 - smoothstep(0.16, 0.37, length(throat))) * smoothstep(0.03, 0.28, -path.z);
                    emission *= 1 - inside * 0.84;
                #endif
                emission *= _Intensity * (0.54 + _Thrust * 0.47);
                float2 rippleUV = axis.xy * 0.82 + float2(0.19 * time, axis.z - time * 1.28);
                float2 ripple = tex2D(_Flow, rippleUV).rg - 0.5;
                ripple += 0.45 * (tex2D(_Flow, rippleUV.yx * 2.37 + 0.22 * ripple).gb - 0.5);
                float2 texel = abs(_SpaceExhaustBackground_TexelSize.xy);
                float2 screen = i.grab.xy / i.grab.w;
                float pixels = _Distortion * min(_Thrust, 1.5) * saturate(37 / i.grab.w) * smoothstep(0, 0.24, axis.z);
                float2 offset = texel * pixels * ripple * sum.w * 1.6;
                float heatAlpha = saturate(sum.w * 1.5) * saturate(pixels);
                float3 background = tex2D(_SpaceExhaustBackground, clamp(screen + offset, texel, 1 - texel)).rgb;
                return half4(emission + background * heatAlpha, heatAlpha) * _Fade;
            }
            ENDCG
        }
    }
}
