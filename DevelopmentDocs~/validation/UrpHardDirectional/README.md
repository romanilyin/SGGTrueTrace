# Opt-in hard directional URP/Lit direct-light witness

Baseline: public SGGTrueTrace main `1b1723b2067c014f4c546f3c7af07f03ac1561c4`. Existing tagged metallic mode already has a qualified point-light reference. This addition extends its unoccluded **hard directional** direct-light response, not the native default or an automatic material conversion.

## Source and derivation

Installed URP 17.7.0 (Unity 6000.7.1) main-directional light uses a source direction and unoccluded distance attenuation 1; direct lighting multiplies RGB light color by the raw BRDF response and normal cosine. Exact installed file identities:
- `ShaderLibrary/Lighting.hlsl` SHA256 302063CE7442893D93DDABDADBF12198EB836535FBFFAB808B87905008E63CB4
- `ShaderLibrary/RealtimeLights.hlsl` SHA256 8C7A6C2C2D4D0CD8A24AC501F5BD95914DA82F6678AD052120760A4808BAEFD5
- `ShaderLibrary/BRDF.hlsl` SHA256 8DD9225C96EE9BB5597EA7AAC0A85F6AB72BDEC8684C793699BA89BC4260AF96

Public upstream references (master may differ from the installed version): [URP Lighting.hlsl](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl) and [RealtimeLights.hlsl](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl).

TT's material opt-in already evaluates a transport density equal to the raw URP reference / pi. Previously the same tagged material's directional direct-light branch retained native source radiance / pi, and used a synthetic unit-position emitter geometry. With a normalized direction, unoccluded, equivalent packed linear light color, energy scale 1, and no other boost/filter, the predicted result is approximately 1/pi^2 of the raw URP direct response. This is a source-unit mismatch in this scoped comparison, not a bug claim about the native renderer.

The new branch selects the exact normalized packed directional vector, sets conditional delta-direction probability mass to 1 (discrete light-choice weight remains existing RIS), and restores the inverse source conversion by multiplying packed radiance by pi only at this direct light. The RIS proposal retains its original directional scale and uses the same hemisphere support/direction for these candidates. Corrupt zero/nonfinite/out-of-unit-domain directions refuse, rather than producing a NaN. No ABI fields, material defaults, global settings, exposure, or native point/spot/area/emissive branches changed.

Eligibility: already tagged opaque metallic mode, analytic directional source, exactly zero `ShadowSoftness`, no active main-light atmospheric NEE transmittance for that source, neither ASVGF nor ReSTIRGI mode, no Fog-compiled path. Unsupported combinations use the preexisting path. Radiance units comparison assumes the packed RGB already corresponds to URP light color; this does not assert equality of light layers, cookies, shadows, fog, GI or light color capture for arbitrary scenes.

## Qualified proof

Standalone CPU and actual hardware D3D11 compute witness on NVIDIA GeForce RTX 4060:
- 13,628 rows total, 13,609 eligible directions, 5 corrupt directions fail closed, 14 noneligible controls; 29,163 positive response channels have positive proposal support.
- CPU direct scaling max relative difference 1.984831915e-7; independent double BRDF reference. Exact enumerated mixed 3-light M=2 uniform RIS expectation 2.84 against expected 2.84.
- GPU matched candidate and existing raw URP reference product bit-identical (max relative difference 0); independent double BRDF maximum relative difference 0.0005483404889. Ordinary origin old/reference 0.1013211721, consistent with 1/pi^2.
- 1,944 extreme-coordinate control rows lose the reconstructed old unit-position direction when evaluated with explicit float precision. New direction is independent of origin in the probe. This does **not** prove large-coordinate render/shadow robustness.
- One dispatch, device creation + dispatch + readback 159.1483 ms; this is **not** frame timing, renderer speedup or a benchmark of actual scene shading.
- Actual source `kernel_shade` offline DXC HardwareRT compile normal/Fog variants exit 0. Warning multisets unchanged, 42/45 respectively. FXC cs_5_0 and DXC cs_6_0 standalone probe compile successful. No Unity full-scene image, Player, render FPS, convergence, cache, denoiser or atmosphere qualification was run.

GPU raw witness SHA256 25F081D7AAF9A24DC4F9413D3EA0269DF8D08E1466C8EA228908CF1D6F7899AB (1,090,240 bytes). Text receipt SHA256 2F3F97B8A1E8FDF9D91A761F96262792A6DA2DDF965300E979927D23CE782496. Binaries not distributed.

Reproduce with `Replay.ps1 -ArtifactRoot <new directory> -FullShaderCompile` (CPU only), or add `-Gpu` in a separately authorized idle GPU window. The probe compiles actual new direction/radiance/conditional-PDF helper and existing raw/transport helper. The independent double reference is algebra, not a second full URP runtime shader. Probe luminance is a nonnegative test input with positive channels; it is not an independent verification of the production RGB-to-luminance coefficients. The CPU-only Replay invocation above also completed successfully. Local source/image baseline still needs full render qualification before broader use.
