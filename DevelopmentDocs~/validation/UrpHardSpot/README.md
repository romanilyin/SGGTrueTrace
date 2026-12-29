# Opt-in hard spot direct-light matching (URP 17.7)

Base: merged main 2b54c746591e3a333c43e70e024f34674595242d.

## Scope and evidence

The existing opaque metallic URP/Lit material opt-in uses a transport response equal to the raw URP reference / pi. The old native spot NEE still divides packed radiance by pi, multiplies by a legacy angle-coefficient adjustment and emitter cosine, and applies a linear cone. The native light owner overwrites its initial authored inner angle with 1 degree during CallHasUpdated(true). None of these native conventions are modified for untagged materials.

The isolated matched branch packs a **separate** vector of authored URP cone coefficients, with source minimum outer angle 2.6 degrees, cosine range floor .001, and squared cone fade. It multiplies packed radiance by pi, applies ordinary inverse-squared distance and smooth squared range attenuation, without an extra emitter cosine. The same candidate attenuation/geometry/hemisphere supports the discrete RIS selection. Existing native spot coefficient values, native point/directional/area paths and material defaults remain unchanged. The C#/HLSL structured light element grows from 84 to 92 bytes; existing field offsets are unchanged, new cone starts at 84. First enable/re-enable refreshes the packed field; inner-angle and support changes trigger upload.

Only URP 17.7.x under the existing pipeline define, inverse-squared (default) falloff, tagged material, analytic spot, exactly zero softness, no cookie, no IES, no Fog path, no ASVGF/ReSTIRGI. Other versions/settings go through the native branch. Invalid directions/ranges and the near-singular region below HALF_MIN distance squared contribute zero in the matched branch (near singular response not qualified). Packed RGB equivalence and ordinary full-float URP lighting are assumed; no arbitrary light layers/cookies/shadows/platform half-precision/volumetric equivalence is claimed.

Source: installed Unity 6000.7.1f1 / URP 17.7.0:
- Runtime/UniversalRenderPipelineCore.cs SHA256 E1B1D9FB25C47235FBFDF74B5400282D4DB87FFBE5C8398B0B511966E74F6A3A
- ShaderLibrary/RealtimeLights.hlsl SHA256 8C7A6C2C2D4D0CD8A24AC501F5BD95914DA82F6678AD052120760A4808BAEFD5
Public source references (master may differ): [packing](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/Runtime/UniversalRenderPipelineCore.cs), [shader](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl).

## Tests actually executed

- Independent CPU algebra: 45,360 cases (22,736 positive, 22,624 zero), maximum absolute difference 9.16571451e-5 against independent double cone/range formula. The old scoped formula has absolute error >.01 in 34,316 rows. This is formula-level, not a render comparison. Run spotlight_cpu_algebra.py with Python 3.
- Exact C# owner/fixture and API compiled against actual Unity/URP managed DLLs. Marshal size 92, field offsets 0/12/24/36/40/48/52/56/64/80/84.
- Actual kernel_shade offline DXC HardwareRT normal and Fog variants exit0, warning counts unchanged 42/45. Standalone FXC proof compiles.
- Actual Unity 6000.7.1f1 D3D11 standalone native owner/ABI witness: **25 checks PASS**, RTX 4060, stride92. Actual Light initialization, inner-angle-only update preserving legacy cone, cookie and IES suppression, actual project quadratic falloff suppression/restoration, re-enable old serialized zero sync, GPU readback of matching structured buffer prefix/cone, candidate attenuation and proposal, invalid/fallback controls. GPU attenuation 0.262800276 vs expected 0.262799144 on the test scene geometry (difference 1.132e-6). Native process completed exit0 in 52.32 s including startup and compilation. Registration-only RayTracingMaster test stub is intentionally separate; no claim of actual AssetManager/scene render integration or FPS.
- First cold fixture run stopped at missing built-in UIElements module required by the original owner custom inspector. Corrected **fixture manifest only**, warm retry passed; no production change to bypass this test.

Native receipt SHA256 17186776FB1E220FEE9B84718ED8F91535676C985182B401E86DA2344501C174, editor log SHA256 9AD687C9E0C817AD299E62A65DB537DAFC7367057F2FA213C687D64EAF300E0F. The original receipt uses locale decimal comma. Binaries and native logs not distributed.

Reproduce: run PrepareUnityWitness.ps1 -ProjectRoot <new directory>; it extracts the real light structs, copies the actual production owner and HLSL helper without edits, and creates a minimal URP project with only the test registration stub. Follow printed Unity command in an idle GPU window. The project fixture sets temporary settings only in its own project and is not a full renderer.
