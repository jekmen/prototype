Shader "SpaceAI2/Effects/Exhaust Plume"
{
    Properties
    {
        [HDR] _Core ("Hot core", Color) = (0.65,0.96,1,1)
        [HDR] _Edge ("Outer plasma", Color) = (0.11,0.48,1,1)
        _Intensity ("Intensity", Range(0,4)) = 1
        _Distortion ("Heat refraction (pixels)", Range(0,16)) = 7
        _Cells ("Shock cells", Range(1,8)) = 4
        [PerRendererData] _Thrust ("Thrust", Float) = 1
        [PerRendererData] _Phase ("Phase", Float) = 0
        [PerRendererData] _Fade ("Distance fade", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        // Capture the opaque scene once per camera, before any jet or particle adds light.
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

            sampler2D _SpaceExhaustBackground;
            float4 _SpaceExhaustBackground_TexelSize;
            half4 _Core, _Edge;
            float _Intensity, _Distortion, _Cells, _Thrust, _Phase, _Fade;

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

            float2 hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx + q.yz) * q.zy) * 2 - 1;
            }

            float2 noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(cell), hash(cell + float2(1,0)), f.x),
                            lerp(hash(cell + float2(0,1)), hash(cell + 1), f.x), f.y);
            }

            half4 frag(v2f i) : SV_Target
            {
                // Integrate between the entry and exit of a unit box. Local +Z points aft.
                float3 dir = normalize(i.ray);
                float3 toFace = (0.5 - sign(dir) * i.local) / max(abs(dir), 0.00001);
                float3 path = dir * min(toFace.x, min(toFace.y, toFace.z)) * float3(2,2,1);
                float3 p = i.local * float3(2,2,1) + float3(0,0,0.5);
                float u = saturate(-dot(p.xy, path.xy) / max(dot(path.xy, path.xy), 0.0001));
                float3 nearAxis = p + path * u;
                clip(0.98 - dot(nearAxis.xy, nearAxis.xy));

                float time = _Time.y + _Phase * 23;
                float2 flowUV = nearAxis.xy * 4.2 + float2(nearAxis.z * 8 - time * 7.3, nearAxis.z * 2 + time * 0.7);
                float2 eddy = noise(flowUV);
                float2 flow = eddy + 0.52 * noise(flowUV * 2.43 + eddy * 0.85 + time * 1.8);
                float2 ripple = flow + 0.37 * noise(flowUV * 4.3 + flow * 1.8 - time);
                float pulse = 1 + sin(time * 21) * 0.025 + eddy.x * 0.04;
                float shock = _Cells * 6.283185 * (0.87 + _Thrust * 0.13);
                float jitter = 0.08 * sin(time * 9) + 0.12 * eddy.y;
                float3 sum = 0;
                const int samples = 16;
                [unroll] for (int j = 0; j < samples; j++)
                {
                    float3 samplePos = p + path * ((j + 0.5) / samples);
                    float t = saturate(samplePos.z);
                    float2 xy = samplePos.xy + flow * (0.014 + t * t * 0.17);
                    float r2 = dot(xy, xy);
                    float cell = 0.5 + 0.5 * cos(shock * (t + 0.22 * t * t) + jitter);
                    float radius = (0.40 - 0.20 * t) * (1 + (cell - 0.5) * 0.42);
                    float d = r2 / (radius * radius);
                    float falloff = 1 - smoothstep(0.05, 0.96, t);
                    float core = exp2(-4.6 * d) * (1 - smoothstep(0.02, 0.66, t)) * (1.36 - cell);
                    float veil = exp2(-1.52 * d) * falloff * (1.3 - cell * 0.73);
                    float heat = saturate(1 - r2 * 1.26) * (1 - smoothstep(0.13, 1, t));
                    // Keep the rectangular proxy invisible, including at a grazing angle to the nozzle.
                    float window = smoothstep(0, 0.043, t) * (1 - smoothstep(0.27, 0.94, dot(samplePos.xy, samplePos.xy)));
                    sum += float3(core, veil, heat * heat) * window;
                }
                sum *= length(path) / samples;
                float3 light = (_Core.rgb * sum.x * 4.6 + _Edge.rgb * sum.y * 1.72) *
                               _Intensity * pulse * (0.5 + _Thrust * 0.65);
                float2 texel = abs(_SpaceExhaustBackground_TexelSize.xy);
                float2 uv = i.grab.xy / i.grab.w;
                float pixels = _Distortion * min(_Thrust, 1.5) * saturate(22 / i.grab.w);
                float2 offset = texel * pixels * ripple * sum.z;
                float heatAlpha = saturate(sum.z * 1.83) * saturate(pixels);
                float3 scene = tex2D(_SpaceExhaustBackground, clamp(uv + offset, texel, 1 - texel)).rgb;
                return half4(light + scene * heatAlpha, heatAlpha) * _Fade;
            }
            ENDCG
        }
    }
}
