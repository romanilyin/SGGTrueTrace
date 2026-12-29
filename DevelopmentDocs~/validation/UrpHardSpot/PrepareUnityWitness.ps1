[CmdletBinding()]
param([Parameter(Mandatory)][string]$ProjectRoot)
# PowerShell 7; construct a new, tiny standalone Unity witness. Never change a real project.
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$p=[IO.Path]::GetFullPath($ProjectRoot)
if(Test-Path -LiteralPath $p){throw 'ProjectRoot must be a new directory'}
New-Item -ItemType Directory -Path "$p/Assets","$p/Packages","$p/ProjectSettings" | Out-Null
$utf=[Text.UTF8Encoding]::new($false)
$managed=[IO.File]::ReadAllText((Join-Path $root 'TrueTrace/Resources/Builders/CommonVars.cs'))
$struct=[regex]::Match($managed,'(?s)public struct LightData\s*\{.*?\n\s*\}').Value
$hlsl=[IO.File]::ReadAllText((Join-Path $root 'TrueTrace/Resources/MainCompute/CommonStructs.cginc'))
$gpu=[regex]::Match($hlsl,'(?s)struct LightData\s*\{.*?\n\s*\};').Value
if(!$struct -or !$gpu){throw 'Production struct extraction failed'}
[IO.File]::WriteAllText("$p/Assets/LightData.cs",("using UnityEngine;"+[Environment]::NewLine+"namespace CommonVars { "+$struct+" }"+[Environment]::NewLine),$utf)
[IO.File]::WriteAllText("$p/Assets/LightData.cginc",$gpu,$utf)
Copy-Item (Join-Path $root 'TrueTrace/Resources/Objects/RayTracingLights.cs'),(Join-Path $root 'TrueTrace/Resources/MainCompute/UrpHardSpot.cginc') -Destination "$p/Assets"
foreach($name in @('SpotNativeProbe.cs','SpotProbe.compute','RayTracingMaster.cs')) {
    Copy-Item (Join-Path $PSScriptRoot $name) -Destination "$p/Assets"
}
[IO.File]::WriteAllText("$p/Assets/csc.rsp",'-define:UNITY_PIPELINE_URP,TT_URP_17_7_SPOT',$utf)
[IO.File]::WriteAllText("$p/Packages/manifest.json",'{"dependencies":{"com.unity.render-pipelines.universal":"17.7.0","com.unity.modules.uielements":"1.0.0"}}',$utf)
[IO.File]::WriteAllLines("$p/ProjectSettings/ProjectVersion.txt",@('m_EditorVersion: 6000.7.1f1','m_EditorVersionWithRevision: 6000.7.1f1 (d6f3d73be958)'),$utf)
'Prepared; no Unity or GPU process was launched.'
'In an idle GPU window, use Unity 6000.7.1f1 with -batchmode -force-d3d11 -projectPath <ProjectRoot> -executeMethod TrueTrace.SpotNativeProbe.Run -quit -logFile <new log>. This is a standalone owner/buffer witness, not a render benchmark.'
