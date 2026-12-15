Shader "Workerborn/Snow Footprint"
{
    Properties
    {
        _FootprintTime ("Time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
        Pass
        {
            ZWrite Off
            Cull Off
            ZTest LEqual
            Offset -2, -2
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _FootprintTime;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 sole : TEXCOORD0;
                float age : TEXCOORD1;
            };

            Varyings Vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, float2 born : TEXCOORD1)
            {
                Varyings output;
                output.position = TransformObjectToHClip(vertex.xyz);
                output.sole = uv;
                output.age = _FootprintTime - born.x;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.sole;
                float heel = length((p - float2(-.03, -.43)) * float2(1.64, 2.32));
                float ball = length((p - float2(.03, .36)) * float2(1.22, 1.72));
                float arch = length((p - float2(.13, -.07)) * float2(2.5, 1.7));
                float shape = min(heel, min(ball, arch));
                float edge = 1 - smoothstep(.84, 1.07, shape);
                float depth = 1 - smoothstep(.59, .95, shape);
                float wear = 1 - smoothstep(24, 38, input.age);
                return half4(lerp(half3(.87, .92, 1), half3(.19, .28, .39), depth),
                    edge * lerp(.36, .64, depth) * wear);
            }
            ENDHLSL
        }
    }
}
