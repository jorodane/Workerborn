#ifndef WORKERBORN_SURFACE_FLOW
#define WORKERBORN_SURFACE_FLOW

// RG is the horizontal bend, B is wave elevation. A neutral texel is
// exactly 128, including after a long period without any interactions.
TEXTURE2D(_WBFlow);
SAMPLER(sampler_WBFlow);
float4 _WBFlowWindow;

float3 WBFlowAt(float2 worldXZ)
{
    float2 uv = (worldXZ - _WBFlowWindow.xy) * _WBFlowWindow.z;
    float border = .5 - max(abs(uv.x - .5), abs(uv.y - .5));
    UNITY_BRANCH
    if (border <= 0) return 0;
    float3 encoded = SAMPLE_TEXTURE2D_LOD(_WBFlow, sampler_WBFlow, uv, 0).rgb;
    return (encoded * 255 - 128) * (saturate(border * 16) / 127);
}

float3 WBGrassBend(float3 positionWS, float weight)
{
    float2 bend = WBFlowAt(positionWS.xz).rg;
    // The root stays fixed. Taller tips lose height as they fold over.
    float3 delta = float3(bend.x, -.42 * dot(bend, bend), bend.y);
    return TransformWorldToObjectDir(delta * (.21 * saturate(weight)), false);
}

float2 WBWaterSlope(float2 worldXZ)
{
    float2 d = float2(_WBFlowWindow.w, 0);
    UNITY_BRANCH
    if (d.x <= 0 || any(abs((worldXZ - _WBFlowWindow.xy) * _WBFlowWindow.z - .5) > .5)) return 0;
    float2 lower = float2(WBFlowAt(worldXZ - d).b, WBFlowAt(worldXZ - d.yx).b);
    float2 upper = float2(WBFlowAt(worldXZ + d).b, WBFlowAt(worldXZ + d.yx).b);
    return (lower - upper) * (.065 / (2 * d.x));
}
#endif
