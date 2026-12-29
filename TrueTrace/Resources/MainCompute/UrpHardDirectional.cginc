#ifndef TT_URP_HARD_DIRECTIONAL_INCLUDED
#define TT_URP_HARD_DIRECTIONAL_INCLUDED

// Optional URP/Lit hard directional direct-light response. This is a delta
// direction: no area, distance-square or light-facing cosine factor. Native
// material/light paths and the existing point-light reference are unchanged.
bool TTUrpHardDirectionalEnabled(bool matchedSurface, bool directional,
                                 float softness, bool atmospheric)
{
    return matchedSurface && directional && softness == 0.0f && !atmospheric;
}

bool TTUrpHardDirectionalDirection(float3 packedDirection, out float3 wi)
{
    wi = 0.0f;
    // Unity's Light forward vector is unit length. Refuse corrupt data instead
    // of manufacturing a direction or allowing NaN into the reservoir/shadow ray.
    float length2 = dot(packedDirection, packedDirection);
    if (!all(isfinite(packedDirection)) || !isfinite(length2) ||
        length2 < 0.5f || length2 > 1.5f)
        return false;
    wi = packedDirection * rsqrt(length2);
    return true;
}

float TTUrpHardDirectionalProposal(float packedLuminance, float3 wi, float3 normal)
{
    // Same directional heuristic scale as the native proposal. The only
    // change is that the hemisphere test uses the exact matched direction.
    return max(packedLuminance / 12.0f * (dot(wi, normal) > 0.0f), 0.0f);
}

float3 TTUrpHardDirectionalRadiance(float3 packedRadiance)
{
    // Existing matched transport evaluates URP's raw response / pi. The
    // inverse source-unit conversion is applied at this direct light only.
    return packedRadiance * 3.14159265359f;
}

float TTUrpHardDirectionalPdf()
{
    // Conditional probability mass of the selected delta direction. Discrete
    // light selection remains accounted for by existing RunningWeight.
    return 1.0f;
}
#endif
