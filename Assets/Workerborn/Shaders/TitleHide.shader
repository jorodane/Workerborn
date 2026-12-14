Shader "Workerborn/Title Hide"
{
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(vertex.xyz);
                output.uv = uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Scallop the perimeter between laces. Slightly tapered flanks,
                // long corners and a lighter worked face give the pelt its shape.
                float2 p = input.uv * 2 - 1;
                float2 a = abs(p);
                float width = .714 + .26 * pow(a.y, 3) + .054 * cos(p.y * 12.566) + .022 * sin(p.y * 9);
                float height = .845 + .092 * pow(a.x, 4) + .057 * cos(p.x * 12.566);
                float edge = min(width - a.x, height - a.y);
                float grain = frac(sin(dot(floor(p * 260), float2(73.4, 86.9))) * 8481.32);
                clip(edge + grain * .009);
                float worked = smoothstep(.026, .19, edge + grain * .045 + .019 * sin(26 * p.x + p.y * 4));
                half3 tint = lerp(half3(.24, .078, .027), half3(.72, .389, .146), worked);
                tint *= .86 + .09 * grain + .055 * sin(p.y * 6 + sin(p.x * 9));
                return half4(tint, 1);
            }
            ENDHLSL
        }
    }
}
