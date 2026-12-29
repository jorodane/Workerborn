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
            ZWrite Off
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

            struct Out { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };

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
                // The winter terrain already is the top surface. Raise only a
                // narrow displaced lip, never the full column or the guide.
                world.y += .003 + min(.012, _SnowDepth * outside * .055) * saturate(rim * 2);
                o.world = world;
                o.pos = TransformWorldToHClip(world);
                return o;
            }

            float Depression(float2 uv)
            {
                float2 sampleRG = LoadAt(uv);
                return sampleRG.x * sampleRG.y * _SnowDepth;
            }

            // Trace down the camera ray within compressed texels. The near
            // wall hides the floor of a deep track at grazing angles.
            float2 TrackUV(float2 uv, float3 view, float depth)
            {
                float2 ray = -view.xz * (_PressureWindow.z / max(.16, view.y));
                float stepY = depth / 16;
                float bottom = 0;
                [loop] for (int k = 1; k <= 16; k++)
                {
                    bottom = k * stepY;
                    if (bottom >= Depression(uv + ray * bottom)) break;
                }
                float top = bottom - stepY;
                [unroll] for (int j = 0; j < 3; j++)
                {
                    float mid = (top + bottom) * .5;
                    if (mid < Depression(uv + ray * mid)) top = mid;
                    else bottom = mid;
                }
                return uv + ray * top;
            }

            half4 Frag(Out i) : SV_Target
            {
                float2 load = LoadAt(i.uv);
                float outside;
                float4 n = Neighbours(i.uv, 2, outside);
                float depth = max(load.y, outside);
                float fade = saturate((.49 - max(abs(i.uv.x - .5), abs(i.uv.y - .5))) * 20);
                float support = max(load.x, max(max(n.x,n.y),max(n.z,n.w)));
                clip(support * fade - .008);
                float2 uv = i.uv;
                if (load.x > .008 && depth > .045)
                    uv = TrackUV(uv, GetWorldSpaceNormalizeViewDir(i.world), depth * _SnowDepth);
                float2 d = float2(_PressureWindow.z * _PressureWindow.w, 0);
                float2 slope = float2(Depression(uv + d) - Depression(uv - d),
                    Depression(uv + d.yx) - Depression(uv - d.yx)) / (2 * _PressureWindow.w);
                float3 normal = normalize(float3(slope.x, 1, slope.y));
                Light sun = GetMainLight();
                half change = dot(normal - float3(0,1,0), sun.direction);
                half ridge = saturate(dot(n, .5) - 2 * load.x);
                half snow = smoothstep(.025, .12, depth);
                half cavity = saturate(.5 * load.x + .5 * LoadAt(uv).x);
                half3 packed = lerp(half3(.67,.63,.60), half3(.48,.60,.73), snow);
                half3 light = lerp(1, packed, cavity) + .31 * change + .22 * ridge * (1 - load.x);
                return half4(lerp(1, max(light, .24), fade), 1);
            }
            ENDHLSL
        }
    }
}
