#ifndef TT_ANALYTIC_LIGHT_RIS_INCLUDED
#define TT_ANALYTIC_LIGHT_RIS_INCLUDED

// Uniform discrete proposal: candidate weights are p_hat / q = p_hat * lightCount.
// Keep the existing reservoir update and the existing arithmetic at normal magnitudes.
// The fixed binary scaling is numerical conditioning, not an artistic threshold.
inline float TTAnalyticRISSelectionProbability(float candidate, float total)
{
    // Normal magnitudes use the stock comparison arithmetic verbatim.
    if (total >= 1e-20f)
        return candidate * rcp(total);
    // Zero and NaN totals cannot select a candidate. The final weight guard
    // discards non-finite reservoirs, including overflow in the normal path.
    if (!(candidate > 0.0f) || !(total > 0.0f))
        return 0.0f;
    const float scale = 18446744073709551616.0f; // 2^64
    return (candidate * scale) * rcp(total * scale);
}

// A fixed epsilon in the denominator attenuates valid dim analytic lights.
// For finite, representable inputs, W = sum(p_hat) / (M * selected_p_hat) * N.
// All-zero/invalid reservoirs and unrepresentable weights fail closed, not NaN.
inline float TTAnalyticRISUniformWeight(float total, float selected, int candidateCount, int lightCount)
{
    if (!(selected > 0.0f) || !(total > 0.0f) || !isfinite(selected) || !isfinite(total)
        || candidateCount <= 0 || lightCount <= 0)
        return 0.0f;
    float denominator = (float)candidateCount * selected;
    if (denominator < 1e-20f)
    {
        const float scale = 18446744073709551616.0f; // 2^64
        total *= scale;
        denominator *= scale;
    }
    float weight = (total / denominator) * (float)lightCount;
    return isfinite(weight) ? weight : 0.0f;
}
#endif
