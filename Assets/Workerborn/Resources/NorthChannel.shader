Shader "Workerborn/NorthChannel"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+8" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Workerborn/Resources/SurfaceFlow.hlsl"
            struct Out { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float fog : TEXCOORD1; };
            Out Vert(float3 pos : POSITION)
            {
                Out o;
                o.world = TransformObjectToWorld(pos);
                o.pos = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 Frag(Out input) : SV_Target
            {
                float2 p = input.world.xz;
                float t = _Time.y;
                float roll = sin(dot(p, float2(.57, 1.65)) - t) + .6*sin(p.x * 1.3 - p.y * .6 + t * .64);
                float ripple = sin(dot(p, float2(1.83, 4.24)) + roll - t * 1.53);
                float2 slope = WBWaterSlope(p);
                half3 normal = normalize(half3(.075*roll + slope.x, 1, .065*ripple + slope.y));
                half3 view = GetWorldSpaceNormalizeViewDir(input.world);
                Light sun = GetMainLight();
                half rim = pow(1 - saturate(dot(normal, view)), 3);
                half3 sea = lerp(half3(.036,.17,.22), half3(.15,.38,.42), saturate(.55 + .13*roll + .07*ripple));
                sea += .13*smoothstep(1.9,2.5,roll + ripple) + half3(.3,.39,.42)*rim;
                sea *= 1 + dot(slope, float2(.42, .53));
                sea += .12 * length(slope);
                sea *= .42 + .58*sun.color;
                sea += .46*sun.color*pow(saturate(dot(reflect(-view,normal),sun.direction)), 80);
                return half4(MixFog(sea,input.fog),1);
            }
            ENDHLSL
        }
    }
}
