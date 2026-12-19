Shader "Workerborn/Vessel Stream"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float4 position : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 position : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Output vert(Input v)
            {
                Output o;
                o.position = TransformObjectToHClip(v.position.xyz);
                o.uv = v.uv * 2 - 1;
                o.color = v.color;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                half radius = dot(i.uv, i.uv);
                half shine = saturate(1 - 4 * dot(i.uv + .24, i.uv + .24));
                return half4(lerp(i.color.rgb, 1, shine * .45), i.color.a * (1 - smoothstep(.58, 1, radius)));
            }
            ENDHLSL
        }
    }
}
