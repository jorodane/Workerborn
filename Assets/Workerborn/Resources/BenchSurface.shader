Shader "Workerborn/BenchSurface"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Input { float3 point:POSITION; half4 tint:COLOR; };
            struct Output { float4 clip:SV_POSITION; float3 p:TEXCOORD0; half3 tint:COLOR; };
            Output vert(Input v)
            {
                Output o;
                o.clip = TransformObjectToHClip(v.point);
                o.p = v.point;
                o.tint = v.tint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                o.tint = SRGBToLinear(o.tint);
                #endif
                return o;
            }
            half4 frag(Output i):SV_Target
            {
                float3 normal = normalize(cross(ddx(i.p),ddy(i.p)));
                normal *= dot(normal,float3(0,.906,-.423)) > 0 ? 1 : -1;
                float shading = .53 + .7 * saturate(dot(normal, normalize(float3(-.48,.84,-.36))));
                return half4(i.tint * shading,1);
            }
            ENDHLSL
        }
    }
}
