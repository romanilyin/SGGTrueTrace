#ifndef TT_URP_LIT_OPAQUE_METALLIC_INCLUDED
#define TT_URP_LIT_OPAQUE_METALLIC_INCLUDED

// Prospective, opt-in reference for URP/Lit's desktop metallic workflow.
// Pure local-space algebra so a small native probe can compare the raw raster
// helper with installed URP BRDF.hlsl without compiling the TT path tracer.
// wo, wi and the normal use the TT y-up tangent frame (N = (0, 1, 0)).

static const float TT_URP_RASTER_TO_TRANSPORT = 0.3183098861837907f;

float TTUrpLitAlpha(const float perceptualRoughness)
{
    // URP InitializeBRDFDataDirect: roughness = max(r^2, HALF_MIN_SQRT).
    float r = saturate(perceptualRoughness);
    return max(r * r, 0.0078125f);
}

float3 TTUrpLitDiffuseFCos(const float3 albedo, const float metallic,
                           const float nol)
{
    // kDielectricSpec.a = 0.96 in installed URP BRDF.hlsl.
    return albedo * (0.96f * (1.0f - saturate(metallic))) * max(nol, 0.0f);
}

float3 TTUrpLitEvaluateFCos(const float3 albedo, const float metallic,
                            const float perceptualRoughness,
                            const float3 wo, const float3 wi)
{
    if (wo.y <= 0.0f || wi.y <= 0.0f)
        return 0.0f;
    float3 sum = wo + wi;
    float sum2 = dot(sum, sum);
    if (sum2 <= 0.0f)
        return 0.0f;
    float3 h = sum * rsqrt(sum2);
    float alpha = TTUrpLitAlpha(perceptualRoughness);
    float alpha2 = max(alpha * alpha, 0.00006103515625f);
    float noh = saturate(h.y);
    float loh = saturate(dot(wi, h));
    // Installed URP desktop DirectBRDFSpecular, including its 1.00001f
    // denominator bias and modified visibility max(0.1, LoH^2).
    float d = noh * noh * (alpha2 - 1.0f) + 1.00001f;
    float specularTerm = alpha2 / ((d * d) * max(0.1f, loh * loh)
                                         * (alpha * 4.0f + 2.0f));
    float m = saturate(metallic);
    float3 specular = lerp(float3(0.04f, 0.04f, 0.04f), albedo, m);
    return (albedo * (0.96f * (1.0f - m)) + specular * specularTerm) * wi.y;
}

// URP's DirectBRDF is a raster direct-light response, not an energy-normalized
// scattering density. In particular its diffuse term integrates to pi*0.96*a.
// TT continuation needs a transport density; point NEE applies the inverse
// source-unit conversion (packed Light.Radiance * pi) at the same vertex.
float3 TTUrpLitTransportFCos(const float3 albedo, const float metallic,
                             const float perceptualRoughness,
                             const float3 wo, const float3 wi)
{
    return TTUrpLitEvaluateFCos(albedo, metallic, perceptualRoughness, wo, wi)
        * TT_URP_RASTER_TO_TRANSPORT;
}

float3 TTUrpLitTransportDiffuseFCos(const float3 albedo, const float metallic,
                                    const float nol)
{
    return TTUrpLitDiffuseFCos(albedo, metallic, nol)
        * TT_URP_RASTER_TO_TRANSPORT;
}

float TTUrpLitPointRangeFade(const float distanceSquared, const float range)
{
    // URP RealtimeLights.hlsl DistanceAttenuation smooth factor only.
    // The path tracer's existing point-light geometric PDF supplies 1/d^2.
    if (!(range > 0.0f) || !isfinite(range))
        return 0.0f;
    // UniversalRenderPipelineCore.GetPunctualLightDistanceAttenuation packs
    // x = 1/max(0.0001, range^2), including the tiny-range floor.
    float dOverRangeSquared = distanceSquared / max(0.0001f, range * range);
    float fade = saturate(1.0f - dOverRangeSquared * dOverRangeSquared);
    return fade * fade;
}

#endif
