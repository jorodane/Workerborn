Shader "Hidden/Workerborn/AppearanceIris"
{
    Properties
    {
        [HideInInspector] _PlayerMask ("Live player coverage", 2D) = "black" {}
        [HideInInspector] _IrisBackground ("Camera clear color (rendering color space)", Vector) = (0,0,0,1)
        [HideInInspector] _IrisGeometry ("Viewport width, height, radius, feather in pixels", Vector) = (1920,1080,0,1.5)
        [HideInInspector] _MaskFlipY ("Mask Y direction", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Overlay" }
        Pass
        {
            Name "ScreenIris"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_PlayerMask); SAMPLER(sampler_PlayerMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _PlayerMask_TexelSize;
                float4 _IrisBackground;
                float4 _IrisGeometry;
                float _MaskFlipY;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes input)
            {
                Varyings output;
                // Logical viewport UVs follow the camera projection even
                // when URP renders the camera into an intermediate texture.
                float2 ndc = input.uv * 2.0 - 1.0;
                output.positionCS = float4(ndc.x, ndc.y * _ProjectionParams.x, .5, 1.0);
                output.uv = input.uv;
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                float distanceInPixels = length((input.uv - .5) * _IrisGeometry.xy);
                float radius = _IrisGeometry.z;
                float inside = 1.0 - smoothstep(radius - _IrisGeometry.w, radius + _IrisGeometry.w, distanceInPixels);
                float2 maskUV = float2(input.uv.x, lerp(input.uv.y, 1.0 - input.uv.y, _MaskFlipY));
                // Keep thin outline pixels as well as the covered mesh;
                // the shaded character is never redrawn by this pass.
                float alpha = SAMPLE_TEXTURE2D(_PlayerMask, sampler_PlayerMask, maskUV).a;
                float2 texel = abs(_PlayerMask_TexelSize.xy) * .75;
                alpha = max(alpha, SAMPLE_TEXTURE2D(_PlayerMask, sampler_PlayerMask, maskUV + float2(texel.x, 0)).a);
                alpha = max(alpha, SAMPLE_TEXTURE2D(_PlayerMask, sampler_PlayerMask, maskUV - float2(texel.x, 0)).a);
                alpha = max(alpha, SAMPLE_TEXTURE2D(_PlayerMask, sampler_PlayerMask, maskUV + float2(0, texel.y)).a);
                alpha = max(alpha, SAMPLE_TEXTURE2D(_PlayerMask, sampler_PlayerMask, maskUV - float2(0, texel.y)).a);
                return half4(_IrisBackground.rgb, inside * (1.0 - alpha));
            }
            ENDHLSL
        }
    }
}
