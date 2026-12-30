# Live followed URP/Lit roughness transfer

## Source defect and scope

The existing URP/Lit mapping declares RoughnessRange=_Smoothness and UsesSmoothness=true. ParentObject's initial automatic import already computes perceptual roughness = 1 - source smoothness. RayTracingObject.CallMaterialOverride previously copied the raw smoothness into LocalMaterials.Roughness on a live edit. AssetManager.UpdateMaterials then copied that value into both the actual CPU aggregate and GPU material buffer. A material that initially looks correct can therefore become substantially wrong after a normal source edit.

The existing base-color fix introduced an explicit eligibility guard for the tagged opaque metallic URP/Lit mode. This patch shares that same predicate, preserving the existing base-color behavior. Only the live automatic roughness read for an eligible bit-14 URP/Lit material, mapping property _Smoothness and UsesSmoothness=true, now inverts the scalar. Roughness is independent of color space; the existing Gamma base-color behavior stays raw. Noneligible/untagged/manual/native paths and the initial ParentObject read remain unchanged. No shader/BRDF/light math, defaults, textures, exposure, or renderer feature changes.

## Native diagnostic and scoped qualification

Unity 6000.7.1f1, installed URP 17.7.0, hardware D3D12 inline tracing, RTX 4060 Ti, same fixed linear HDR128x128 camera and center16x16 region, one actual mesh/light, 16 samples each, no exposure/denoiser/ASVGF/ReSTIR/fog/environment. Initial material source smoothness 0.35 (expected roughness 0.65) then actual live source edit to smoothness 0.62 (expected roughness 0.38). The fixture invokes the normal CallMaterialOverride(true,false), requires the owner queue to be consumed and observes the actual accumulation reset rather than forcing it. It reads the exact material index in the CPU aggregate and the actual GPU MaterialBuffer through the existing ComputeBuffer readback. A separate explicit manual scalar control uses the same queue and correct value, not a new shader.

Before the patch, initial CPU/GPU data were 0.65 and both initial raster comparisons passed. The stock edit uploaded the wrong value 0.62 in both lights. Actual manual control uploaded 0.38:

| Baseline case | Max RGB mean error vs URP | P95 luminance error vs URP |
|---|---:|---:|
| Directional edited stock (wrong scalar) | 38.462% | 44.758% |
| Directional edited manual (correct scalar) | 1.977% | 2.212% |
| Spot edited stock (wrong scalar) | 77.993% | 83.458% |
| Spot edited manual (correct scalar) | 4.213% | 6.297% |

That complete initial diagnostic exited 1, because the spot manual image did not satisfy the existing 3% mean-channel and 5% p95 luminance gates. This is a separate unresolved sharp-highlight/spot full renderer parity issue. The thresholds were not changed and the negative is preserved; this patch only qualifies the source scalar transfer.

Actual patched stock edit uploads exactly 0.38 (local/CPU aggregate/GPU), after the real stock queue reset and 16 native frames. The declared scalar-specific comparison requires the stock result to agree with the exact manual-control renderer under the existing 3%/5% gates. Directional also must pass the strict URP gates. Spot URP comparison is measured and reported independently and remains negative:

| Patched case | Max relative RGB mean | P95 relative luminance | Result |
|---|---:|---:|---|
| Directional initial vs URP | 0.3794% | 0.6847% | pass |
| Directional edited stock vs URP | 1.9705% | 2.2002% | pass |
| Directional edited stock vs manual | 0.0069% | 0.4923% | pass |
| Spot initial vs URP | 0.6573% | 1.0289% | pass |
| Spot edited stock vs manual | 0.0269% | 1.5720% | pass |
| Spot edited stock vs URP | 4.1948% | 6.2908% | **FAIL (known separate issue)** |
| Spot edited manual vs URP | 4.2131% | 6.2968% | **FAIL (known separate issue)** |

Both actual manual, untagged, nonopaque, mapping (UsesSmoothness=false and wrong property), and Gamma base-color raw controls passed. There was no full Gamma-project render. The actual patched runtime and Editor fixture compiled against installed Unity Bee response references without errors. Native scoped exit0; terminal SHA256 57D1F98C3D10927FF8A0DFEB6A837958F64118B4F14A5B7B5CB37A14F62B3A85, receipt 8099FF433FF8D1F295234232B0B45E7C891749683E6899113037588CB5EA9501. Prior diagnostic exit1 terminal BBB6D366C139A071724B96273B13CAD9D7B5D9C1EA4C69511509948381D8892D, receipt F2DF8FF93BFD6DEE03D6E119C823710BE7F3A26D7FB5CDE066B31945EC37B133. Private raw frames are retained, not committed. No Player, performance, general shadow/cookie/IES, textured material, GI/secondary bounce or denoiser claim.

## Reproduce

Use a disposable project matching DevelopmentDocs~/validation/UrpFollowedBaseColor/README.md (Unity 6000.7.1f1 URP 17.7.0 linear with D3D12 inline HardwareRT). Copy FullRendererDirectParity.cs from this directory into its Assets/Editor, replacing any earlier validation fixture of the same name only in the disposable project. The test deliberately creates temporary scenes/settings assets. Do not run it in a user's working scene/project.

    Unity.exe -batchmode -force-d3d12 -job-worker-count 3 -projectPath <disposable-project> -executeMethod FullRendererDirectParity.Run -parityOutput <new-output-directory> -logFile <new-log-file>

This test exits itself. Exit0 qualifies only the scoped material-transfer behavior above, not the explicitly negative sharp spot image comparison. Retain raw receipts and unique outputs.