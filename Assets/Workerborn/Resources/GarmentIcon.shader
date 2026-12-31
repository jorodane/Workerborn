Shader "Workerborn/GarmentIcon"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Cull Off
        Pass
        {
            ZTest Always ZWrite Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Crop, _Cloth;
            float4 frag(v2f_img i) : SV_Target
            {
                float4 c = tex2D(_MainTex, _Crop.xy + i.uv * _Crop.zw);
                float weight = smoothstep(.015, .085, min(c.b,c.g) - c.r);
                float brightness = dot(c.rgb, float3(.22,.68,.10));
                c.rgb = lerp(c.rgb, _Cloth.rgb * saturate(brightness * 1.72), weight);
                return c;
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float3 _Centre, _Up, _Face;
            float4 _Cloth;
            float _Scale;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float shade : TEXCOORD1; };
            Varyings vert(appdata_base input)
            {
                Varyings o;
                float3 p = input.vertex.xyz - _Centre;
                float d = dot(p, _Face);
                o.pos = float4(-p.x * _Scale, dot(p, _Up), .5 - d, 1);
                #if UNITY_UV_STARTS_AT_TOP
                    o.pos.y = -o.pos.y;
                #endif
                #if defined(UNITY_REVERSED_Z)
                    o.pos.z = .5 + d;
                #endif
                o.uv = input.texcoord.xy;
                o.shade = .63 + .52 * saturate(dot(input.normal, normalize(normalize(_Face) + .6*normalize(_Up) + float3(.3,0,0))));
                return o;
            }
            float4 frag(Varyings i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv) * _Cloth;
                clip(c.a - .1);
                return float4(c.rgb * i.shade, 1);
            }
            ENDCG
        }
    }
}
