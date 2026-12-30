# Opt-in URP/Lit followed base-color transfer

## Problem and scope

The existing tagged URP/Lit metallic BRDF and hard analytic directional/spot lights already have standalone algebra and GPU witnesses. A complete renderer comparison found a separate material-transfer error. In a Linear project Unity's URP/Lit Color property is authored in sRGB; the actual raster output matches its converted linear value. TrueTrace's material importer copied the stored RGB unchanged into its linear BRDF:

- authored RGB (0.32, 0.48, 0.64); measured Material.GetColor("_BaseColor") returns exactly these values;
- Unity Color.linear gives (0.083535, 0.195994, 0.367246);
- with the same hard directional geometry, the installed URP-equivalent BRDF evaluated at the two values predicts RGB (0.983115, 1.417059, 1.851002) (raw) versus (0.341789, 0.646794, 1.111255) (linear);
- actual first full renderer reference: TrueTrace (0.974189, 1.404548, 1.835083), URP (0.341976, 0.647116, 1.111781). The unoccluded spot case also disagreed. The dark URP control was zero. This localized the problem to color transfer, not a directional/spot light coefficient.

A second native run explicitly supplied the measured linear albedo to the unchanged renderer and checked the two authored colors under both lights. All four passed the original 3% mean-channel and 5% p95 per-pixel luminance error gates. Importantly, the unmodified normal FollowMaterial call still returned the measured raw values for each case.

This patch changes only the two existing automatic FollowMaterial base-color read sites (ParentObject and RayTracingObject) through a shared helper. Conversion requires the existing bit-14 opt-in, an active Linear color space, exact Universal Render Pipeline/Lit / _BaseColor, opaque metallic/non-alpha-test material properties and no specular/alpha-test keyword. Otherwise the raw color is preserved. Manual TrueTrace values never enter this helper. It does not enable bit 14 automatically or change shader/BRDF/light math, material defaults, runtime texture sampling, smoothness/roughness behavior, exposure, or Gamma project settings. The existing material tag owner remains responsible for eligibility outside the guarded transfer.

## Full renderer validation

Native Unity 6000.7.1f1, installed URP 17.7.0, D3D12 inline HardwareRT, NVIDIA GeForce RTX 4060 Ti. Real UniversalRenderPipeline.SingleCameraRequest and real RayTracingMaster.RenderImage with one opaque mesh owner and one registered light, actual aggregated color and tag checked, identical 128x128 HDR linear render targets, fixed camera EV100=8 metadata, no exposure/postprocessing/denoiser/ASVGF/ReSTIR/fog or environment light. Both renderers use the same material settings and camera. Each case takes 16 accumulated path samples and evaluates a center 16x16 region. No throughput/FPS claim.

The patch qualification starts the automatic follower with a deliberately different sentinel base color; both normal ParentObject import and aggregate must replace it with the measured source-linear color before comparison. After rendering, a new sentinel exercises the real RayTracingObject.CallMaterialOverride update independently. Both exact automatic paths and each manual, untagged, nonopaque and explicit Gamma conversion-function control passed in all four cases. The Gamma control uses the Gamma argument without changing project color space; it is not a full Gamma-project render.

| Source/color | Max relative RGB mean | P95 relative luminance |
|---|---:|---:|
| Directional / original | 1.084% | 1.172% |
| Spot / original | 1.779% | 2.766% |
| Directional / held-out (0.71,0.29,0.12) | 1.354% | 1.200% |
| Spot / held-out | 1.992% | 2.810% |

Original unconverted run failed with max channel errors 184.87%/168.79% and p95 luminance errors 120.04%/112.90%. Corrected fixture and actual patched automatic owner results agree numerically. Both concrete light cases maintain exact source units and BRDF; no fitting or threshold changes. Actual runtime and test assembly compile against the Unity Bee references passed. Native patched run exit 0. Native receipt SHA256 5E483B6D7D7C19B45C5D5AFF568BB14C58F06973D9D33946A80D457B962BEA98. Raw captures remain private; the fixture source is provided for reproduction. This is not qualification of arbitrary textures, shadow/cookie/IES/light-layer behavior, light transport with secondary bounces, atmosphere, denoisers or Player builds.

## Reproduce

Use a disposable Unity 6000.7.1f1 URP 17.7.0 project, Linear color space, an HDR-enabled per-pixel main/additional-light URP asset with MSAA 1 and no custom renderer features. Install the exact TrueTrace source under Assets/TrueTrace-Unity-Pathtracer with its dependencies and enable its existing HardwareRT configuration (inline ray tracing and DX12). Use a supported GPU and ensure sufficient resources before running. The fixture intentionally creates and saves temporary Assets/FullParity-*.unity and corresponding TrueTrace settings assets, hence do not run it in a user's working scene/project.

Copy FullRendererDirectParity.cs from this folder into the disposable project's Assets/Editor directory. Run the installed Unity executable with:

    Unity.exe -batchmode -force-d3d12 -job-worker-count 3 -projectPath <disposable-project> -executeMethod FullRendererDirectParity.Run -parityOutput <new-output-directory> -logFile <new-log-file>

The fixture exits itself; exit 0 requires all measured gates. It produces raw RGBA32F/EXR captures and a text receipt. Keep the receipt and unique results; generated test assets and build caches are not part of this source change.