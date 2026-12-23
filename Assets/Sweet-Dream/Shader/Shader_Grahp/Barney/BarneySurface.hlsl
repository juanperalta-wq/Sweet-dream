//UNITY_SHADER_NO_UPGRADE
#ifndef SWEET_DREAM_BARNEY_SURFACE_INCLUDED
#define SWEET_DREAM_BARNEY_SURFACE_INCLUDED

void BarneySurface_float(
    float3 NormalTS, float NormalStrength, float MaskSmoothness, float SmoothnessScale,
    out float3 AdjustedNormalTS, out float AdjustedSmoothness)
{
    float3 normal = float3(NormalTS.xy * clamp(NormalStrength, 0.0, 2.0), max(NormalTS.z, 0.001));
    AdjustedNormalTS = normalize(normal);

    float smoothness = saturate(MaskSmoothness * clamp(SmoothnessScale, 0.0, 2.0));
    float perceptualRoughness = 1.0 - smoothness;
    float roughness = perceptualRoughness * perceptualRoughness;

    // Broaden sharp highlights where the normal map varies across neighboring pixels.
    float3 normalDx = ddx(AdjustedNormalTS);
    float3 normalDy = ddy(AdjustedNormalTS);
    float variance = min(0.045 * (dot(normalDx, normalDx) + dot(normalDy, normalDy)), 0.015);
    float filteredRoughness = sqrt(saturate(roughness * roughness + variance));
    AdjustedSmoothness = 1.0 - sqrt(filteredRoughness);
}

void BarneySurface_half(
    half3 NormalTS, half NormalStrength, half MaskSmoothness, half SmoothnessScale,
    out half3 AdjustedNormalTS, out half AdjustedSmoothness)
{
    float3 normal;
    float smoothness;
    BarneySurface_float(NormalTS, NormalStrength, MaskSmoothness, SmoothnessScale, normal, smoothness);
    AdjustedNormalTS = (half3)normal;
    AdjustedSmoothness = (half)smoothness;
}

#endif
