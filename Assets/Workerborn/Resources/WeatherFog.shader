Shader "Workerborn/Weather Fog"
{
    Properties
    {
        _Storm ("Strength, range, motion, snow", Vector) = (0,12,1,0)
        _Observer ("Observer XZ and light", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+420" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Storm, _Observer;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 stormPosition : TEXCOORD0;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings output;
                output.positionCS = float4(vertex.xy, 0.5, 1);
                // Use display-space up, independent of the depth texture's UV origin.
                output.stormPosition = vertex.xy * float2(.5, .5 * _ProjectionParams.x);
                return output;
            }

            float2 hashCell(float2 p)
            {
                float3 n = frac(p.xyx * float3(.1031, .1030, .0973));
                n += dot(n, n.yzx + 33.33);
                return frac((n.xx + n.yz) * n.zy);
            }

            float squall(float2 p)
            {
                float2 q = floor(p), f = smoothstep(0, 1, frac(p));
                return lerp(lerp(hashCell(q).x, hashCell(q + float2(1,0)).x, f.x),
                            lerp(hashCell(q + float2(0,1)).x, hashCell(q + 1).x, f.x), f.y);
            }

            float flakes(float2 p, float size, float speed, float time)
            {
                // Long axis points downwind. Different speeds give the
                // fine distant snow and the near streaks independent motion.
                float2 wind = float2(.80, -.60);
                p = float2(dot(p, wind), dot(p, float2(-wind.y, wind.x))) * size;
                p.x -= time * speed;
                float2 id = floor(p);
                float2 r = hashCell(id);
                float2 d = frac(p) - (.21 + r * .58);
                d.x *= .28;
                float width = max(.025, fwidth(p.y) * .75);
                return (1 - smoothstep(.012, width + .032, length(d))) * smoothstep(.35, .94, r.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Other cameras (including the minimap) share the scene.
                clip(.01 - length(TransformObjectToWorld(float3(0, 0, 0)) - _WorldSpaceCameraPos));
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 p = input.stormPosition * float2(_ScaledScreenParams.x / _ScaledScreenParams.y, 1);
                float time = _Time.y * _Storm.z;
                float gust = squall(p * float2(1.8, 4.8) - float2(time * .54, -time * .3));
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 surface = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float distanceXZ = length(surface.xz - _Observer.xy);
                float mist = smoothstep(.19 - .1 * gust, 1, distanceXZ / max(1, _Storm.y));
                float sweep = time + .19 * sin(time * 1.36);
                float snow = flakes(p, 17, 17, sweep) * .66 + flakes(p + .3, 32, 20, sweep) * .5
                    + flakes(p, 53, 14, sweep) * .32;
                snow *= _Storm.w * _Storm.z * (.5 + gust);
                float alpha = saturate(.035 + gust * .09 + mist * .965 + snow);
                half3 pale = lerp(half3(.25,.33,.40), half3(.64,.73,.81), gust * .42 + mist * .38);
                pale *= lerp(.55, 1, saturate(_Observer.z)) * lerp(.76, 1, _Storm.w);
                return half4(lerp(pale, 1, saturate(snow * 1.5)), _Storm.x * alpha);
            }
            ENDHLSL
        }
    }
}
