Shader "Workerborn/Snow Footprint"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
        Pass
        {
            ZWrite On
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 compression : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half surface : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(float4 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0, float4 stamp : TEXCOORD1)
            {
                Varyings o;
                o.position = TransformObjectToHClip(vertex.xyz);
                o.normal = TransformObjectToWorldNormal(normal);
                o.compression = uv;
                o.surface = stamp.z;
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half pressure = i.compression.x;
                half coverage = i.surface < .5 ? pressure * .19 : i.compression.y * .83;
                clip(coverage - .015);
                Light sun = GetMainLight();
                half illumination = saturate(dot(normalize(i.normal), sun.direction));
                bool snow = i.surface > 1.5;
                half3 base = snow ? half3(.91,.96,1) : half3(.27,.17,.1);
                half3 color = base * lerp(.42, 1.12, illumination) * lerp(1, .54, pressure);
                return half4(MixFog(color, i.fog), coverage);
            }
            ENDHLSL
        }
    }
}
