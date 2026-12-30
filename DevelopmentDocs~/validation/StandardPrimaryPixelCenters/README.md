# Opt-in standard primary-ray pixel-center sampling

The ordinary Generate kernel previously centered jitter around integer pixel coordinates rather than the half-integer raster lattice. This change adds the serialized **CenterStandardPrimarySamples** setting (default false). It only affects the ordinary admitted full-viewport perspective path at 1:1 resolution, with no stereo, physical/lens shift, shifted projection, DoF, temporal/FXAA/filtering, denoiser/ReSTIR, partial rendering, upscaling, panorama, chained views or active SDF. All unsupported modes retain legacy sampling. Existing assets remain off; the effective mode is observable through CenteredPrimarySamplesActive. Enabling or disabling the effective mode restarts accumulation through the existing counters, but preserves the seed progression and projection. No material, light, BRDF or default changes.

The aspect check compares the exact binary32 encodings of the camera aspect and computed target ratio. A previous native non-square control refused identical binary32 values because the float division intermediate did not round before equality; the actual one-ULP mismatch still refuses. No approximate epsilon was added.

## Verification

Unity 6000.7.1f1, URP 17.7.0, hardware D3D12 inline, RTX 4060 Ti, linear HDR, 32 native samples per mode. Same geometry/camera/EV and source light/material, no denoiser or environment. First two cases use 128x128; held-out cases use 160x96, tilted camera, different color/roughness/light. Each actual ON comparison must satisfy the unchanged 3% max RGB mean and 5% p95 luminance relative thresholds; OFF is retained as a measurement control and restored OFF must match the initial OFF within the same thresholds.

| Actual case | Legacy OFF mean / p95 | Centered ON mean / p95 |
|---|---:|---:|
| Directional | 1.964% / 2.118% | 0.0290% / 0.2404% |
| Spot | 4.1963% / 6.1289% | 0.0655% / 0.7641% |
| Directional held-out | 3.0867% / 2.7660% | 0.02537% / 0.32267% |
| Spot held-out | 0.9485% / 6.3587% | 0.08718% / 0.91012% |

All four actual ON gates and OFF restored gates pass. Natural accumulation restarts at both transitions; seed 31 -> 62 -> 93. Exact one-ULP aspect mismatch rejected on every case; actual unsupported viewport remains OFF and other mode admission controls pass. CPU lattice oracle 319,410 checks, installed DXC baseline/candidate Generate/Panorama and Unity Bee runtime/Editor compile passed. Panorama executable IR body unchanged (unused appended uniform metadata is not the same entire binary). Independent raw source diagnostic matched the legacy off-center lattice, without fitting light or BRDF. Previous non-square refusal and telemetry preserved separately. Final native exit0 64.996s, terminal SHA256 AC245CA1FD0C06CEC40871B4C05EFF482428E92E9F50B42B67EC72F982D3E13E; actual receipt SHA256 957594A9136C8FAE9BAE243ACFD796070F78B45F234FC7A102B2FC6F94B20448. Raw images and logs retained privately, not committed. No broad camera, secondary-ray, denoiser, Player, FPS, or general scene parity qualification.

## Reproduction

Use the disposable Unity project setup in DevelopmentDocs~/validation/UrpFollowedBaseColor/README.md. Copy the fixture from this directory into Assets/Editor, replacing earlier fixtures of the same name only in that disposable project. It creates temporary scenes/settings assets. Do not run in a user's working scene/project.

    Unity.exe -batchmode -force-d3d12 -job-worker-count 3 -projectPath <disposable-project> -executeMethod FullRendererDirectParity.Run -parityOutput <new-output-directory> -logFile <new-log-file>