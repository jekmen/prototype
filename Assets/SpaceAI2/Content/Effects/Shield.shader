Shader "SpaceAI2/Effects/Shield"
{
    Properties
    {
        [HDR] _Color ("Impact color", Color) = (0.08,0.55,1,1)
        [NoScaleOffset] _Flow ("Turbulence (RGB)", 2D) = "gray" {}
        _Distortion ("Refraction (pixels)", Range(0,24)) = 12
        _Intensity ("Emission", Range(0,3)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+50" "RenderType"="Transparent" "DisableBatching"="True" }
        // All visible shields share one scene-color capture per camera.
        GrabPass { "_SpaceShieldBackground" }
        ZWrite Off Cull Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _SpaceShieldBackground, _Flow;
            float4 _SpaceShieldBackground_TexelSize;
            float4 _Color, _Hits[4], _Energy;
            float _Distortion, _Intensity;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 grab : TEXCOORD2;
                float3 metric : TEXCOORD3;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xyz * 2;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.grab = ComputeGrabScreenPos(o.pos);
                // Bias propagation towards world distance on long, narrow shields.
                float3 size = float3(length(unity_ObjectToWorld._m00_m10_m20),
                                     length(unity_ObjectToWorld._m01_m11_m21),
                                     length(unity_ObjectToWorld._m02_m12_m22));
                o.metric = lerp(1, size * (3 / max(dot(size, 1), 0.01)), 0.68);
                return o;
            }

            half4 frag(v2f i, float face : VFACE) : SV_Target
            {
                float3 local = normalize(i.local);
                float3 p = local * i.metric;
                // Two oblique projections follow the surface through the poles and across the UV seam.
                float2 a = float2(p.x + p.z * 0.47, p.y - p.z * 0.36);
                float2 b = float2(p.z - p.x * 0.39, p.y * 0.73 + p.x * 0.61);
                float2 drift = _Time.y * float2(0.035, -0.07);
                float3 roll = tex2D(_Flow, a * 0.86 + drift).rgb - 0.5;
                float3 curl = tex2D(_Flow, b * 1.57 - drift.yx + roll.xy * 0.22).rgb - 0.5;
                float3 fine = tex2D(_Flow, a * 3.76 + curl.yz * 0.37 + drift * 1.2).rgb - 0.5;
                float3 noise = roll + curl * 0.52 + fine * 0.23;
                float aa = clamp(length(fwidth(p)) * 0.54, 0.002, 0.075);
                float sheet = 0, rim = 0, arcs = 0, glow = 0, hot = 0, ripple = 0;
                [unroll] for (int h = 0; h < 4; h++)
                {
                    float age = _Time.y - _Hits[h].w;
                    float energy = _Energy[h];
                    float t = saturate(age / (0.74 + 0.46 * energy));
                    float alive = step(0, age) * (1 - smoothstep(0.39, 1, t)) * (0.48 + 0.52 * energy);
                    float d = length((local - _Hits[h].xyz) * i.metric);
                    float radius = 0.054 + (0.43 + 0.41 * energy) * (1 - exp2(-5.72 * t));
                    float front = radius - d + noise.r * (0.036 + t * 0.235);
                    float tail = d - max(0, radius - 0.36 + t * 0.12) + noise.g * 0.23;
                    float field = noise.b * 0.38 + 0.127 - t * 0.283;
                    float boundary = min(min(front, tail), field);
                    float mask = smoothstep(-0.02 - aa, 0.02 + aa, boundary);
                    float edge = 1 - smoothstep(aa, aa + 0.023, abs(boundary));
                    float filaments = saturate(0.60 + curl.g * 1.5 + fine.r * 0.54);
                    float wave = exp2(-abs(front) * 21);
                    float crest = (1 - smoothstep(0, 0.012 + aa, abs(front))) * saturate(0.85 + noise.b);
                    float echo = (1 - smoothstep(0, 0.011 + aa, abs(front - 0.115 + noise.g * 0.07)));
                    float attenuation = alive * (1 - smoothstep(0.01, 0.13, aa));
                    sheet = max(sheet, mask * alive);
                    rim = max(rim, (crest + echo * mask * 0.54) * attenuation);
                    arcs = max(arcs, edge * filaments * attenuation);
                    glow = max(glow, (wave * (0.52 + noise.g * 0.48) + mask * 0.22) * alive);
                    hot = max(hot, exp2(-d * (14 + t * 26) - t * 10) * alive);
                    ripple += wave * sin(front * 47 + noise.b * 1.7) * alive;
                }

                float strength = max(max(sheet, rim), max(glow, max(arcs, hot)));
                clip(strength - 0.003);
                float3 normal = mul((float3x3)UNITY_MATRIX_V, normalize(i.normal));
                float grazing = 1 - abs(normal.z);
                float2 screen = i.grab.xy / i.grab.w;
                float2 slope = noise.xy * (sheet * 1.64 + glow) + normal.xy * (sheet * 0.38 + ripple);
                float2 offset = slope * _Distortion * abs(_SpaceShieldBackground_TexelSize.xy);
                float2 uv = clamp(screen + offset, 0.001, 0.999);
                float3 background = tex2D(_SpaceShieldBackground, uv).rgb;
                background.r = tex2D(_SpaceShieldBackground, saturate(uv + offset * 0.14)).r;
                background.b = tex2D(_SpaceShieldBackground, saturate(uv - offset * 0.14)).b;

                float3 tint = _Color.rgb;
                float3 bright = sqrt(saturate(tint));
                float3 light = tint * (glow * 0.78 + arcs * 1.09 + sheet * grazing * 0.25);
                light += bright * (rim * 1.48 + hot * 2.8) + hot * hot * 3.6;
                light += saturate(arcs * 1.5 + rim - 1.05) * (bright + 0.19) * 0.76;
                float visibility = face > 0 ? 1 : 0.47;
                float alpha = saturate(sheet * 0.72 + glow * 0.45 + hot + rim * 0.6) * visibility;
                return half4(background * alpha * (1 - sheet * 0.14) + light * _Intensity * visibility, alpha);
            }
            ENDCG
        }
    }
}
