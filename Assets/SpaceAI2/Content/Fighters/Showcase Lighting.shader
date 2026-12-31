Shader "Hidden/SpaceAI2/Showcase Lighting"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Glow;
        float4 _MainTex_TexelSize;
        half _Threshold, _Strength;

        half3 hot(float2 uv)
        {
            half3 color = min(tex2D(_MainTex, uv).rgb, 12.0h);
            half peak = max(color.r, max(color.g, color.b));
            // Favor saturated emitters over diffuse white armor.
            half chroma = (peak - min(color.r, min(color.g, color.b))) / max(.01h, peak);
            return color * lerp(.12h, 1.0h, smoothstep(.18h, .7h, chroma)) * smoothstep(_Threshold * .65h, _Threshold + .45h, peak);
        }

        half4 isolate(v2f_img i) : SV_Target
        {
            float2 d = _MainTex_TexelSize.xy;
            return half4((hot(i.uv - d) + hot(i.uv + d) +
                          hot(i.uv + float2(d.x, -d.y)) + hot(i.uv + float2(-d.x, d.y))) * .25h, 1);
        }

        half4 gaussian(float2 uv, float2 d)
        {
            half3 result = tex2D(_MainTex, uv).rgb * .227027h;
            result += .316216h * (tex2D(_MainTex, uv + 1.384615 * d).rgb + tex2D(_MainTex, uv - 1.384615 * d).rgb);
            result += .070270h * (tex2D(_MainTex, uv + 3.230769 * d).rgb + tex2D(_MainTex, uv - 3.230769 * d).rgb);
            return half4(result, 1);
        }

        half4 horizontal(v2f_img i) : SV_Target { return gaussian(i.uv, float2(_MainTex_TexelSize.x, 0)); }
        half4 vertical(v2f_img i) : SV_Target { return gaussian(i.uv, float2(0, _MainTex_TexelSize.y)); }

        half4 finish(v2f_img i) : SV_Target
        {
            half4 src = tex2D(_MainTex, i.uv);
            half3 color = max(0, src.rgb + tex2D(_Glow, i.uv).rgb * _Strength);
            #if defined(UNITY_COLORSPACE_GAMMA)
                color = GammaToLinearSpace(color);
            #endif
            // Retain shadow detail and compress the bright metal and engine cores.
            color *= .88h;
            half3 highlights = max(0, color - .36h);
            color = min(color, .36h) + .64h * highlights / (highlights + .64h);
            #if defined(UNITY_COLORSPACE_GAMMA)
                color = LinearToGammaSpace(color);
            #endif
            return half4(color, src.a);
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment isolate
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment horizontal
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment vertical
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment finish
            ENDCG
        }
    }
    Fallback Off
}