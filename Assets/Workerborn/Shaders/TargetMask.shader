Shader "Hidden/Workerborn/TargetMask"
{
    Properties
    {
        [HideInInspector] _MainTex ("Blit input", 2D) = "black" {}
        [HideInInspector] _OutlineTint ("Outline tint", Color) = (1,1,1,1)
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    TEXTURE2D(_SelectionBaseMap); SAMPLER(sampler_SelectionBaseMap);
    TEXTURE2D(_SelectionTreeNoise); SAMPLER(sampler_SelectionTreeNoise);
    TEXTURE2D(_SelectionLeafNoise); SAMPLER(sampler_SelectionLeafNoise);
    float4 _SelectionWind;
    float4 _MainTex_TexelSize, _SelectionOffsets;
    float4 _SelectionMapST;
    float4 _SelectionId;
    float4x4 _SelectionViewProjection;
    float _SelectionCutoff;
    TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
    float4 _OutlineTint;
    struct BlitAttributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
    struct BlitVaryings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
    BlitVaryings BlitVertex(BlitAttributes input)
    {
        BlitVaryings output;
        output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
        output.uv = input.uv;
        return output;
    }
    float4 Coverage(float2 uv)
    {
        return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);
    }
    float4 Composite(BlitVaryings input) : SV_Target
    {
        float2 uv = input.uv;
        if (Coverage(uv).r > 0.5) return 0;
        float2 delta = abs(_MainTex_TexelSize.xy);
        float2 corner = max(max(Coverage(uv + delta * _SelectionOffsets.xx).ra,
                                Coverage(uv + delta * _SelectionOffsets.xy).ra),
                            max(Coverage(uv + delta * _SelectionOffsets.yx).ra,
                                Coverage(uv + delta * _SelectionOffsets.yy).ra));
        float2 side = max(max(Coverage(uv + delta * _SelectionOffsets.xz).ra,
                              Coverage(uv + delta * _SelectionOffsets.yz).ra),
                          max(Coverage(uv + delta * _SelectionOffsets.zx).ra,
                              Coverage(uv + delta * _SelectionOffsets.zy).ra));
        float2 adjacent = max(corner, side);
        if (adjacent.x < 0.5) return 0;
        return float4(_OutlineTint.rgb * lerp(.55, 1.0, adjacent.y), _OutlineTint.a);
    }
    struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
    Varyings Surface(Attributes input)
    {
        UNITY_SETUP_INSTANCE_ID(input);
        Varyings output;
        if (any(_SelectionWind.xy != 0))
        {
            float trunk = SAMPLE_TEXTURE2D_LOD(_SelectionTreeNoise, sampler_SelectionTreeNoise, _SelectionWind.zz, 0).r;
            float leaves = SAMPLE_TEXTURE2D_LOD(_SelectionLeafNoise, sampler_SelectionLeafNoise, input.uv + _SelectionWind.ww, 0).r;
            input.positionOS.x += (1 - input.color.b) * dot(float2(trunk, leaves), _SelectionWind.xy);
        }
        output.positionCS=mul(_SelectionViewProjection,mul(UNITY_MATRIX_M,float4(input.positionOS.xyz,1)));
        output.uv=input.uv*_SelectionMapST.xy+_SelectionMapST.zw;
        return output;
    }
    half4 SurfaceColor(Varyings input):SV_Target
    {
        if (_SelectionCutoff > 0)
            clip(SAMPLE_TEXTURE2D(_SelectionBaseMap,sampler_SelectionBaseMap,input.uv).a-_SelectionCutoff);
        return _SelectionId;
    }
    ENDHLSL
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "SurfaceMask"
            ZWrite On ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Surface
            #pragma fragment SurfaceColor
            ENDHLSL
        }
        Pass
        {
            Name "CurrentSilhouette"
            Blend Off
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BlitVertex
            #pragma fragment Composite
            ENDHLSL
        }
        Pass
        {
            Name "SelectionOccluder"
            ColorMask A
            ZWrite On ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Surface
            #pragma fragment SurfaceColor
            ENDHLSL
        }
    }
}
