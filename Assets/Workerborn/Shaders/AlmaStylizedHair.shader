Shader "Workerborn/Stylized Hair"
{
    Properties
    {
        _Color ("Roots", Color) = (.34, .174, .11, 1)
        _Color3rd ("Ends", Color) = (.57, .32, .21, 1)
        [HideInInspector] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Hair"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex HairVertex
            #pragma fragment HairFragment
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Color3rd;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 strand : TEXCOORD0;
                float2 dyeUV : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 uv : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings HairVertex(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = float4(v.strand, v.dyeUV);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 HairFragment(Varyings i) : SV_Target
            {
                half3 viewDir = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 n = NormalizeNormalPerPixel(i.normalWS);
                if (dot(n, viewDir) < 0) n = -n;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                Light light = GetMainLight(shadowCoord);
                half lit = smoothstep(-.35h, .85h, dot(n, light.direction)) * light.shadowAttenuation;
                half3 tint = lerp(_Color.rgb, _Color3rd.rgb, smoothstep(.19h, .95h, i.uv.w));
                // Only the fine luster uses the original per-lock islands.
                // The two dye colors and broad highlights cross their seams.
                half fiber = .96h + .04h * cos(6.283185 * (i.uv.x * 3 + i.uv.y));
                half cap = step(.005, i.uv.z);
                half sheen = pow(saturate(dot(n, SafeNormalize(viewDir + light.direction))), 18);
                half3 ambient = .32h + .5h * saturate(SampleSH(n));
                half3 key = min(light.color, 1.6h) * lit;
                half3 rgb = tint * (ambient + .64h * key);
                rgb *= lerp(.74h, fiber, cap);
                rgb += cap * key * sheen * (.020h + .17h * tint);
                return half4(MixFog(rgb, i.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
