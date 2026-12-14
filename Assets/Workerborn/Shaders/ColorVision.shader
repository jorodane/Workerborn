Shader "Workerborn/Color Vision"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _WorkerbornVision;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 pixel = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                float3 rgb = pixel.rgb;
                // Project missing red/green contrast onto blue and luminance.
                // For tritanopia move the lost blue contrast to red and green.
                if (_WorkerbornVision < 1.5)
                {
                    float error = rgb.r - dot(rgb.gb, float2(1.0526, -.0526));
                    rgb.gb += float2(.42, .74) * error;
                }
                else if (_WorkerbornVision < 2.5)
                {
                    float error = rgb.g - dot(rgb.rb, float2(.9513, .0487));
                    rgb.rb += float2(.45, .77) * error;
                }
                else
                {
                    float error = rgb.b - dot(rgb.rg, float2(-.8674, 1.8674));
                    rgb.rg += float2(.52, .28) * error;
                }
                return half4(max(0, rgb), pixel.a);
            }
            ENDHLSL
        }
    }
}
