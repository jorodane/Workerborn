Shader "Workerborn/Title Clearing"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 shadow : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(float4 vertex : POSITION)
            {
                VertexPositionInputs input = GetVertexPositionInputs(vertex.xyz);
                Varyings output;
                output.position = input.positionCS;
                output.world = input.positionWS;
                output.shadow = GetShadowCoord(input);
                output.fog = ComputeFogFactor(input.positionCS.z);
                return output;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * .1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p), a = smoothstep(0, 1, frac(p));
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), a.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), a.x), a.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.world.xz;
                float fine = Noise(p * 42);
                float patches = Noise(p * 1.8) + Noise(p * 7) * .37 + fine * .23;
                float clearing = 1 - smoothstep(4.15, 5.35, length(p) + .98 * patches);
                half3 moss = lerp(half3(.028,.064,.043), half3(.21,.26,.085), patches * .71);
                half3 path = lerp(half3(.177,.092,.044), half3(.40,.27,.134), patches * .62);
                half3 tint = lerp(moss, path, clearing * smoothstep(.15,.64, patches));
                float sun = Noise(p * 1.14 + .072 * sin(_Time.y * .42)) + .4 * Noise(p * 4);
                #if defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    input.shadow = TransformWorldToShadowCoord(input.world);
                #endif
                float light = MainLightRealtimeShadow(input.shadow) * (.35 + .65 * smoothstep(.65,.85,sun));
                tint *= lerp(half3(.39,.49,.57), half3(1.39,1.22,.87), light);
                float2 hearth = p - float2(.62, 3.01);
                float2 camp = p - float2(-2.91, .36);
                tint += half3(1,.26,.057) * exp(-3.6 * min(dot(hearth, hearth), dot(camp, camp))) * (.37 + .03 * sin(_Time.y * 9.1));
                return half4(MixFog(tint, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
