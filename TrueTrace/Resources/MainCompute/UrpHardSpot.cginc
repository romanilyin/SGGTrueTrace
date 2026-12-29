#ifndef TT_URP_HARD_SPOT_INCLUDED
#define TT_URP_HARD_SPOT_INCLUDED

// Existing URP material opt-in, hard analytic spot, no IES/cookie.
// CPU packs zero for unsupported light sources. IES atlas sentinel is -1.
bool TTUrpHardSpotEnabled(bool matchedSurface, bool isSpot, float softness, float2 cone, int iesIndex)
{
    return matchedSurface && isSpot && softness == 0.0f && cone.x > 0.0f && iesIndex == -1;
}

bool TTUrpHardSpotEvaluate(float3 sourceVector, float3 axis, float2 cone, float range,
                          out float3 wi, out float d2, out float attenuation)
{
    wi = 0.0f;
    attenuation = 0.0f;
    d2 = dot(sourceVector, sourceVector);
    float axis2 = dot(axis, axis);
    // URP clamps distance squared to HALF_MIN. Outside that near-singular
    // domain its normalized direction agrees with the transport convention.
    if (!isfinite(d2) || d2 < 0.00006103515625f ||
        !isfinite(axis2) || axis2 < 0.5f || axis2 > 1.5f ||
        !all(isfinite(cone)) || cone.x <= 0.0f || cone.x > 1000.0001f ||
        cone.y > 0.0f || !isfinite(range) || range <= 0.0f)
        return false;
    wi = sourceVector * rsqrt(d2);
    float3 normalizedAxis = axis * rsqrt(axis2);
    float coneFactor = saturate(dot(-normalizedAxis, wi) * cone.x + cone.y);
    float factor = d2 / max(0.0001f, range * range);
    float fade = saturate(1.0f - factor * factor);
    attenuation = coneFactor * coneFactor * fade * fade;
    return all(isfinite(wi)) && isfinite(attenuation);
}

float TTUrpHardSpotProposal(float lum, float3 wi, float3 normal, float attenuation, float d2)
{
    return max(lum * attenuation / d2 * (dot(wi, normal) > 0.0f), 0.0f);
}

#endif
