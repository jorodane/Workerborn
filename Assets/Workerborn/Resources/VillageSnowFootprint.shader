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
                float surface : TEXCOORD2;
                float2 relief : TEXCOORD3;
            };

            Varyings Vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, float4 stamp : TEXCOORD1, float2 direction : TEXCOORD2)
            {
                Varyings output;
                output.position = TransformObjectToHClip(vertex.xyz);
                output.sole = uv * float2(stamp.w, 1);
                output.age = (_FootprintTime - stamp.x) / max(.01, stamp.y);
                output.surface = stamp.z;
                float3 view = GetWorldSpaceViewDir(TransformObjectToWorld(vertex.xyz));
                float2 across = float2(direction.y, -direction.x);
                float2 slope = float2(dot(view.xz, across) * stamp.w, dot(view.xz, direction)) / max(.1, view.y);
                float depth = stamp.z > 1.5 ? .031 : .007;
                output.relief = clamp(slope * depth / float2(.063, .122), -.54, .54);
                return output;
            }

            float SoleShape(float2 p)
            {
                // Inner arch and big toe face the other foot. A raised lip
                // catches light on one side of a compressed heel and forefoot.
                float heel = length((p - float2(-.05, -.51)) * float2(1.91, 2.60));
                float ball = length((p - float2(.01, .33)) * float2(1.40, 2.13));
                float arch = length((p - float2(-.24, -.09)) * float2(2.82, 1.98));
                float toe = length((p - float2(.37, .73)) * float2(4.65, 5.8));
                return min(min(heel, toe), min(ball, arch));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float shape = SoleShape(input.sole);
                float wear = 1 - smoothstep(.52, 1, input.age);
                float edge = 1 - smoothstep(.91, 1.09, shape);
                // The rim stays put while the bottom recedes along the
                // view ray. Firm ground has neither relief nor a snow lip.
                float lower = SoleShape(input.sole - input.relief * wear);
                float cavity = 1 - smoothstep(.62, .97, input.surface < .5 ? shape : max(shape, lower));
                float light = saturate(.5 + .5 * ddy(shape) / max(.001, fwidth(shape)));
                float rim = (1 - cavity) * light;
                if (input.surface < .5)
                    return half4(.16, .13, .105, .17 * cavity * wear);
                bool snow = input.surface > 1.5;
                half3 bottom = snow ? half3(.15,.235,.33) : half3(.072,.039,.021);
                half3 lip = snow ? half3(1,1,1) : half3(.36,.23,.13);
                return half4(lerp(bottom, lip, rim), edge * wear * (snow ? .72 : .46));
            }
            ENDHLSL
        }
    }
}
