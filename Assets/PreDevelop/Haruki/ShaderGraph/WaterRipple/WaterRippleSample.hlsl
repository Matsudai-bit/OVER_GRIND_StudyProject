#ifndef WATER_RIPPLE_SAMPLE_INCLUDED
#define WATER_RIPPLE_SAMPLE_INCLUDED

#ifndef SHADERGRAPH_PREVIEW
TEXTURE2D(_WaterRippleTex);
SAMPLER(sampler_WaterRippleTex);
float4 _WaterRippleArea;   // xy: centerXZ, z: invAreaSize, w: texelSizeUV
float4 _WaterRippleParams; // x: surfaceY, y: heightFadeRange, z: edgeFadeWidth, w: reserved
#endif

float3 WaterRippleSafeNormalize(float3 v, float3 fallback)
{
    float lenSq = dot(v, v);
    return (lenSq > 1e-6) ? (v * rsqrt(lenSq)) : fallback;
}

void SampleWaterRippleNormal_float(
    float3 WorldPos,
    float3 WorldNormal,
    float3 WorldTangent,
    float3 WorldBitangent,
    float Strength,
    out float3 NormalTS)
{
    NormalTS = float3(0.0, 0.0, 1.0);

#ifndef SHADERGRAPH_PREVIEW
    if (_WaterRippleArea.z <= 1e-5 || abs(Strength) <= 1e-5)
    {
        return;
    }

    float heightFadeRange = max(_WaterRippleParams.y, 0.01);
    float heightFade = 1.0 - smoothstep(0.0, heightFadeRange, abs(WorldPos.y - _WaterRippleParams.x));
    if (heightFade <= 1e-4)
    {
        return;
    }

    float2 uv = (WorldPos.xz - _WaterRippleArea.xy) * _WaterRippleArea.z + 0.5;
    float edgeFadeWidth = max(_WaterRippleParams.z, 0.02);
    float edgeDist = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
    float edgeFade = smoothstep(0.0, edgeFadeWidth, edgeDist);
    if (edgeFade <= 1e-4)
    {
        return;
    }

    float texel = _WaterRippleArea.w;
    float hL = SAMPLE_TEXTURE2D_LOD(_WaterRippleTex, sampler_WaterRippleTex, uv + float2(-texel, 0.0), 0).r;
    float hR = SAMPLE_TEXTURE2D_LOD(_WaterRippleTex, sampler_WaterRippleTex, uv + float2( texel, 0.0), 0).r;
    float hD = SAMPLE_TEXTURE2D_LOD(_WaterRippleTex, sampler_WaterRippleTex, uv + float2(0.0, -texel), 0).r;
    float hU = SAMPLE_TEXTURE2D_LOD(_WaterRippleTex, sampler_WaterRippleTex, uv + float2(0.0,  texel), 0).r;

    float effectiveStrength = Strength * edgeFade * heightFade;
    float dHx = (hR - hL) * effectiveStrength;
    float dHz = (hU - hD) * effectiveStrength;

    float3 geomN = WaterRippleSafeNormalize(WorldNormal, float3(0.0, 1.0, 0.0));
    float3 geomT = WaterRippleSafeNormalize(WorldTangent, float3(1.0, 0.0, 0.0));
    float3 geomB = WaterRippleSafeNormalize(WorldBitangent, float3(0.0, 0.0, 1.0));

    float3 rippleN_ws = normalize(geomN + float3(-dHx, 0.0, -dHz));

    float3 ts = float3(
        dot(rippleN_ws, geomT),
        dot(rippleN_ws, geomB),
        max(dot(rippleN_ws, geomN), 0.001));

    NormalTS = normalize(ts);
#endif
}

void SampleWaterRippleNormal_half(
    half3 WorldPos,
    half3 WorldNormal,
    half3 WorldTangent,
    half3 WorldBitangent,
    half Strength,
    out half3 NormalTS)
{
    float3 outNormal;
    SampleWaterRippleNormal_float(
        (float3)WorldPos,
        (float3)WorldNormal,
        (float3)WorldTangent,
        (float3)WorldBitangent,
        (float)Strength,
        outNormal);
    NormalTS = (half3)outNormal;
}

#endif // WATER_RIPPLE_SAMPLE_INCLUDED
