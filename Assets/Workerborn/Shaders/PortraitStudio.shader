Shader "Workerborn/Portrait Studio"
{
    Properties
    {
        _Floor ("Stone", Color) = (.30,.41,.46,1)
        _Inlay ("Inlay", Color) = (.60,.49,.33,1)
        _Backdrop ("Backdrop", Color) = (.46,.57,.63,1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Floor, _Inlay, _Backdrop;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 floor : TEXCOORD1;
                float4 shadow : TEXCOORD2;
            };

            Varyings Vert(float4 vertex : POSITION)
            {
                VertexPositionInputs input = GetVertexPositionInputs(vertex.xyz);
                Varyings output;
                output.position = input.positionCS;
                output.world = input.positionWS;
                output.floor = vertex.xz * 6;
                output.shadow = GetShadowCoord(input);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float radius = length(input.floor);
                float2 tile = input.floor * 1.25;
                tile.x += floor(tile.y) * .5;
                float2 joint = abs(frac(tile) - .5);
                float stone = .05 * sin(dot(floor(tile), float2(24.3, 19.6)));
                stone -= .09 * smoothstep(.46, .50, max(joint.x, joint.y));
                float ring = 1 - smoothstep(.009, .023, abs(radius - .68));
                float center = 1 - smoothstep(.67, .70, radius);
                half3 color = _Floor.rgb * (1 + stone * (1 - center) + center * .15);
                color = lerp(color, _Inlay.rgb, ring * .68);
                #if defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    input.shadow = TransformWorldToShadowCoord(input.world);
                #endif
                color *= lerp(.65, 1, MainLightRealtimeShadow(input.shadow));
                color *= 1 - .12 * exp(-18 * radius * radius);
                return half4(lerp(color, _Backdrop.rgb, smoothstep(1.6, 9, radius)), 1);
            }
            ENDHLSL
        }
    }
}
