Shader "Hidden/Workerborn/VesselEmpty"
{
    // The pot prefab's second submesh is a permanently full soup surface.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ColorMask 0
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 position : POSITION) : SV_POSITION { return float4(0,0,0,1); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
