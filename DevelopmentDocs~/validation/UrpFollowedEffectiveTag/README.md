# Followed URP/Lit effective tag

The serialized bit-14 opt-in is the authored request, not the current source material's admission. Stock code previously copied that bit unchanged into all four aggregate writes, even when the followed source no longer met the existing scalar-import eligibility predicate. The shader selects the named URP BRDF based solely on the uploaded bit.

This narrowly clears only bit 14 in the aggregate copy when a followed source fails that same existing predicate (including absent source). It preserves the authored tag, so an eligible source edit re-enables it on the next ordinary material update. Explicit manual and untagged paths preserve their previous flags; the invisible override is applied to the effective tag. This is not a claim that arbitrary unsupported URP material features render correctly through the legacy fallback, nor a texture, BRDF, light, or default change. The normal material-update notification is still required; no new observer is added.

## Current qualification

Actual direct managed compilation of all 38 runtime sources and the disposable Editor validation fixture against the existing Unity 6000.7.1 Bee response references passed, runtime 4.38 s (288 inputs) / fixture 3.49 s (359 inputs), no compiler errors. No native renderer or actual Material transition executed yet. Native acceptance must precede any merge; the fixture itself is not evidence of its result.

## Native target

Use the disposable Unity 6000.7.1 URP 17.7 linear project described in the existing UrpFollowedBaseColor validation. Copy FollowedEffectiveTagProbe.cs into that expendable project's Assets/Editor; do not run on a working user scene. The fixture starts the real HardwareRT owner and checks initial eligible/ineligible separate owners, self and nested parent aggregate paths, normal live queue, actual CPU aggregate/intersection and GPU material/intersection buffers. It exercises Surface, Workflow, AlphaClip, specular/alpha keywords, return to eligible, manual/untagged, unrelated bit 13 and invisible override. It uses only owner upload assertions, not image or speed thresholds.

    Unity.exe -batchmode -force-d3d12 -job-worker-count 3 -projectPath <disposable-project> -executeMethod FollowedEffectiveTagProbe.Run -parityOutput <new-output-directory> -logFile <new-log-file>

The probe exits itself and owns its temporary scene and receipts. No default, image parity, unsupported material rendering, performance or broad renderer qualification is asserted.
