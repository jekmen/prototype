Shader "SpaceAI2/Effects/Slot Exhaust"
{
    Properties
    {
        [HDR] _Core ("Hot core", Color) = (1,0.81,0.74,1)
        [HDR] _Mantle ("Inner plasma", Color) = (1,0.067,0.021,1)
        [HDR] _Edge ("Outer plasma", Color) = (1,0.004,0.029,1)
        [NoScaleOffset] _Flow ("Turbulence (RGB)", 2D) = "gray" {}
        _Intensity ("Intensity", Range(0, 4)) = 1
        _Distortion ("Heat refraction (pixels)", Range(0, 16)) = 6
        _Cells ("Shock cells", Range(1, 8)) = 4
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
                // March from the front face of the unit box to the exit along the view ray.
                // The cross-section spans [-1, 1] and the nozzle-to-tail distance spans [0, 1].
                float3 dir = normalize(i.ray);
                float3 toFace = (0.5 - sign(dir) * i.local) / max(abs(dir), 0.00001);
                float3 path = dir * min(toFace.x, min(toFace.y, toFace.z)) * float3(2, 2, 1);
                float3 p = i.local * float3(2, 2, 1) + float3(0, 0, 0.5);
                float u = saturate(-dot(p.xy, path.xy) / max(dot(path.xy, path.xy), 0.0001));
                float3 axis = p + path * u;
                clip(0.94 - dot(axis.xy, axis.xy));

                float time = _Time.y + _Phase * 11;
                float mip = clamp(log2(max(1, i.grab.w * 0.11)), 0.75, 4);
                float axialScale = max(0.06, _Thrust) * 5;
                float2 uv0 = float2(axis.z * 0.63 - time * 0.53, axis.y * 0.21 + axis.x * 0.31 + time * 0.031);
                float3 roll = tex2D(_Flow, uv0).rgb - 0.5;
                float drift = 0.019 * sin(time * 10);
                float boost = saturate((_Thrust - 0.9) * 1.43);
                float4 sum = 0; // core, inner plasma, turbulent edge, heat
                const int samples = 16;
                [loop] for (int j = 0; j < samples; j++)
                {
                    float3 q = p + path * ((j + 0.5) / samples);
                    // The outlet curves downward and sweeps forward at the outboard tip.
                    float across = clamp(_Side * q.x * 2.45, -1, 1);
                    float z = q.z * axialScale - 0.112 + 0.17 * across;
                    float t = saturate(z / axialScale);
                    float arc = (across * across - 0.38 * across) * 0.15;
                    float2 xy = q.xy + float2(0, arc - 0.091) * exp2(-9 * t);
                    xy -= roll.xy * smoothstep(0, 0.83, t) * 0.24;
                    // Advect two scales of noise downstream. RG bends the flow and B varies density.
                    float2 uv = float2(xy.x + xy.y * 0.23, t - time * 0.78);
                    float3 flow = tex2Dlod(_Flow, float4(uv * float2(0.65, 0.71) + float2(0.05 * time, xy.y * 0.17), 0, mip)).rgb - 0.5;
                    float2 strands = float2(xy.y - xy.x * 0.38, t - time * 0.73);
                    float3 fine = tex2Dlod(_Flow, float4(strands * float2(1.63, 1.04) + flow.xy * 0.165, 0, mip + 0.35)).rgb - 0.5;
                    float3 gas = flow + fine * 0.51;

                    // The initial flat sheet narrows and rounds off as it passes through each shock cell.
                    float phase = _Cells * (t + t * t * 0.16) + gas.z * 0.068 + drift;
                    float cell = abs(frac(phase) * 2 - 1);
                    float waist = cell * cell * (3 - 2 * cell);
                    float taper = 1 - t * 0.56;
                    float2 radius = float2(0.403, 0.22) * float2(1 - 0.31 * smoothstep(0, 0.46, t), 1 + 0.97 * saturate(6 * t));
                    radius *= taper * (0.70 + 0.3 * waist);
                    xy += gas.xy * (0.018 + 0.26 * t * t);
                    float2 r = xy / radius;
                    float d = sqrt(dot(r, r));
                    float tail = t * (1 + gas.b * 0.42);
                    float breakup = saturate(1.16 + (gas.z + fine.y * 0.6 + roll.z * 0.48 - 0.2) * 2.4 * t);
                    float edge = 1 - smoothstep(0.37, 0.91, dot(q.xy, q.xy));
                    float gate = edge * smoothstep(0, 0.12, z) * smoothstep(0, 0.34, q.z * axialScale + 0.045) * (1 - smoothstep(0.72, 1, q.z));
                    float wake = saturate(1.04 - tail * 1.11);
                    float sheet = exp2(-9 * r.y * r.y) * (1 - smoothstep(0.39, 1, abs(r.x)));
                    float delta = d - 0.03 - 0.93 * cell;
                    float front = exp2(-38 * delta * delta);
                    float compression = exp2(-5.3 * waist - 3.2 * d * d);
                    float density = max(0, 0.94 + (gas.z * 1.30 + fine.y * 1.03) * smoothstep(0.06, 0.49, t));
                    float core = sheet * exp2(-11.8 * tail) + (0.18 + boost * 0.25) *
                                 (compression + front * 0.19) * exp2(-6.1 * tail);
                    float mantle = (exp2(-3.2 * d * d) * (1.55 - 0.93 * waist) + 0.70 * front) * exp2(-4.9 * tail);
                    float shear = d - 1.15 - gas.r * 0.38;
                    float veil = (exp2(-1.24 * d * d) + 0.26 * exp2(-21 * shear * shear) + 0.17 * front) * wake;
                    float heat = saturate(1 - dot(xy, xy) * 1.46) * (1 - smoothstep(0.32, 1, q.z)) * smoothstep(0, 0.09, t);
                    sum += float4(core * density, mantle * density, veil * density * density * breakup, heat * heat) * gate;
                }
                sum *= length(path) / samples;
                float3 emission = _Core.rgb * sum.x * 6.7 + _Mantle.rgb * sum.y * 2.32 + _Edge.rgb * sum.z * 1.52;
                emission *= _Intensity * (0.56 + _Thrust * 0.425);
                // Refract the shared opaque capture once, weighted by the length of the ray in hot gas.
                float2 rippleUV = axis.xy * 0.82 + float2(time * 0.19, axis.z - time * 1.28);
                float2 ripple = tex2D(_Flow, rippleUV).rg - 0.5;
                ripple += 0.45 * (tex2D(_Flow, rippleUV.yx * 2.37 + 0.22 * ripple).gb - 0.5);
                float2 texel = abs(_SpaceExhaustBackground_TexelSize.xy);
                float2 screen = i.grab.xy / i.grab.w;
                float pixels = _Distortion * min(_Thrust, 1.5) * saturate(22 / i.grab.w) * smoothstep(0, 0.24, axis.z);
                float2 offset = texel * pixels * ripple * sum.w * 1.6;
                float heatAlpha = saturate(sum.w * 1.5) * saturate(pixels);
                float3 background = tex2D(_SpaceExhaustBackground, clamp(screen + offset, texel, 1 - texel)).rgb;
                return half4(emission + background * heatAlpha, heatAlpha) * _Fade;
            }
            ENDCG
        }
    }
}
