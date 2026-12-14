Shader "Workerborn/Title Embers"
{
    Properties { _Steam ("Pot steam", Range(0, 1)) = 1 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Steam;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(vertex.xyz);
                output.uv = uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float2 p = input.uv;
                p.x -= .5;
                float glow = exp(-9.0 * length(float2(p.x, p.y * 1.4 - .12)));
                float fire = 0;
                [unroll] for (int i = -2; i <= 2; i++)
                {
                    float a = t * 6.2 + i * 7.1;
                    float height = .16 + .045 * sin(a) + .035 * sin(1.62 * a);
                    float x = p.x - i * .092 + p.y * .128 * sin(a - p.y * 23);
                    float d = abs(x) + .09 * pow(saturate(p.y / max(.035, height)), 1.5);
                    fire = max(fire, 1 - smoothstep(.038, .086, d));
                }
                fire *= smoothstep(0, .04, p.y);
                float sparks = 0;
                [unroll] for (int j = 0; j < 9; j++)
                {
                    float y = frac(.46 * t + j * .618);
                    float x = .27 * sin(j * 18.3) + .077 * sin(t * 3 + j * 12 + y * 4);
                    float2 d = p - float2(x, y * .74);
                    sparks += (1 - smoothstep(.001, .005, length(d))) * (1 - y);
                }
                float steam = 0;
                [unroll] for (int k = -1; k <= 1; k++)
                {
                    float x = p.x - k * .094 - .035 * sin(p.y * 17 - t * 2.5 + k) - .16 * (p.y - .52);
                    steam += (1 - smoothstep(0, .064, abs(x))) * (.12 + .055 * sin(t * 3 - p.y * 16 + k));
                }
                steam *= _Steam * smoothstep(.41, .52, p.y) * (1 - smoothstep(.54, .98, p.y));
                half3 tint = lerp(half3(1, .16, .025), half3(1, .81, .22), saturate(fire + sparks));
                return half4(lerp(tint, half3(.92, .93, .87), saturate(steam * 24 - sparks * 8)),
                    saturate(fire + glow * .58 + sparks + steam));
            }
            ENDHLSL
        }
    }
}
