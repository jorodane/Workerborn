Shader "Workerborn/Deformable Ground"
{
    Properties
    {
        [HideInInspector] _Pressure("Compression and thickness", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
        Pass
        {
            // Retain the season's terrain colour, grain, shadows and fog.
            Blend DstColor Zero
            ZWrite On
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Pressure);
            SAMPLER(sampler_Pressure);
            CBUFFER_START(UnityPerMaterial)
                float4 _PressureWindow;
                float _SnowDepth;
            CBUFFER_END

            struct Out { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            float2 LoadAt(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_Pressure, sampler_Pressure, uv, 0).rg;
            }
            float4 Neighbours(float2 uv, float spacing, out float surroundingDepth)
            {
                float2 d = float2(_PressureWindow.z * _PressureWindow.w * spacing, 0);
                float2 west = LoadAt(uv - d), east = LoadAt(uv + d);
                float2 south = LoadAt(uv - d.yx), north = LoadAt(uv + d.yx);
                surroundingDepth = max(max(west.y, east.y), max(south.y, north.y));
                return float4(west.x, east.x, south.x, north.x);
            }

            Out Vert(float3 pos : POSITION)
            {
                Out o;
                float3 world = TransformObjectToWorld(pos);
                o.uv = (world.xz - _PressureWindow.xy) * _PressureWindow.z;
                float2 load = LoadAt(o.uv);
                float outside;
                float4 neighbours = Neighbours(o.uv, 2, outside);
                float rim = saturate(dot(neighbours, .5) - load.x * 2);
                float thickness = _SnowDepth * max(load.y, outside);
                // The collider is the hard bottom. Loose material displaced
                // by the boot rises around the edge of the compressed area.
                world.y += .002 + thickness * (1 - load.x + rim * .13);
                o.pos = TransformWorldToHClip(world);
                return o;
            }

            half4 Frag(Out i) : SV_Target
            {
                float2 load = LoadAt(i.uv);
                float outside;
                float4 n = Neighbours(i.uv, 1, outside);
                float depth = max(load.y, outside);
                float fade = saturate((.49 - max(abs(i.uv.x - .5), abs(i.uv.y - .5))) * 20);
                float support = max(load.x, max(max(n.x,n.y),max(n.z,n.w)));
                clip(support * fade - .008);
                float2 slope = float2(n.y - n.x, n.w - n.z) * (depth * _SnowDepth / (2 * _PressureWindow.w));
                float3 normal = normalize(float3(slope.x, 1, slope.y));
                Light sun = GetMainLight();
                half change = dot(normal - float3(0,1,0), sun.direction);
                half ridge = saturate(dot(n, .5) - 2 * load.x);
                half3 packed = lerp(half3(.67,.63,.60), half3(.62,.70,.80), depth);
                half3 light = lerp(1, packed, load.x) + .45 * change + .13 * ridge * (1 - load.x);
                return half4(lerp(1, light, fade), 1);
            }
            ENDHLSL
        }
    }
}
