[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ArtifactRoot,
    [switch] $Gpu,
    [switch] $FullShaderCompile,
    [string] $SdkBin = (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\10.0.26100.0\x64'),
    [string] $UnityCgIncludes = (Join-Path $env:ProgramFiles 'Unity\Hub\Editor\6000.7.1f1\Editor\Data\Resources\CGIncludes')
)
# PowerShell 7. Default is CPU only; use -Gpu solely in an agreed idle GPU window.
$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
$source = Join-Path $repository 'TrueTrace\Resources\MainCompute'
$artifact = [System.IO.Path]::GetFullPath($ArtifactRoot)
if ([System.IO.Directory]::Exists($artifact) -or [System.IO.File]::Exists($artifact)) {
    throw "ArtifactRoot must be a new isolated folder: $artifact"
}
New-Item -ItemType Directory -Path $artifact | Out-Null
Copy-Item -LiteralPath (Join-Path $source 'AnalyticLightRIS.cginc') -Destination $artifact
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Probe.hlsl') -Destination $artifact
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Probe.cpp') -Destination $artifact
function Invoke-VerifiedNative([string]$command,[string[]]$arguments) {
    & $command @arguments
    if ($LASTEXITCODE -ne 0) { throw "Native exit $LASTEXITCODE : $command" }
}
Invoke-VerifiedNative (Join-Path $SdkBin 'fxc.exe') @(
    '/nologo','/T','cs_5_0','/E','Main','/O3','/I',$artifact,
    '/Fo',(Join-Path $artifact 'Probe.dxbc'),(Join-Path $artifact 'Probe.hlsl')
)
Invoke-VerifiedNative (Join-Path $SdkBin 'dxc.exe') @(
    '-T','cs_6_0','-E','Main','-O3','-I',$artifact,
    '-Fo',(Join-Path $artifact 'Probe.dxil'),(Join-Path $artifact 'Probe.hlsl')
)
if ($FullShaderCompile) {
    # Compile actual kernel and second caller under Fog. Does not launch Unity.
    foreach($fog in @($false,$true)) {
        $tag = if($fog){'shade-fog'}else{'shade'}
        $options = @('-T','cs_6_5','-E','kernel_shade','-HV','2016','-O3',
          '-I',$UnityCgIncludes,'-Fo',(Join-Path $artifact "$tag.dxil"))
        if($fog){$options += @('-D','Fog=1')}
        $options += (Join-Path $source 'RayTracingShader.compute')
        & (Join-Path $SdkBin 'dxc.exe') @options *>&1 |
          Out-File -LiteralPath (Join-Path $artifact "$tag.log") -Encoding utf8
        if($LASTEXITCODE -ne 0){throw "Full $tag compile failed"}
    }
}
$vswhere = (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe')
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if($LASTEXITCODE -ne 0 -or -not $vs){throw 'Visual Studio C++ toolchain not found'}
& (Join-Path $vs 'Common7\Tools\Launch-VsDevShell.ps1') -Arch amd64 -HostArch amd64 -SkipAutomaticLocation
Push-Location -LiteralPath $artifact
try {
    Invoke-VerifiedNative 'cl.exe' @(
        '/nologo','/EHsc','/std:c++17','/O2','/fp:strict','/DNOMINMAX','/W3',
        'Probe.cpp','/link','d3d11.lib','dxgi.lib','/OUT:Probe.exe'
    )
    $probe = Join-Path $artifact 'Probe.exe'
    & $probe --cpu | Tee-Object -FilePath (Join-Path $artifact 'CPU-receipt.txt')
    if($LASTEXITCODE -ne 0){throw 'CPU proof failed'}
    if($Gpu) {
        & $probe --gpu (Join-Path $artifact 'Probe.dxbc') (Join-Path $artifact 'GPU-receipt.bin') |
          Tee-Object -FilePath (Join-Path $artifact 'GPU-receipt.txt')
        if($LASTEXITCODE -ne 0){throw 'GPU proof failed'}
    }
    else { 'No GPU dispatched' }
    $receiptFiles = @(Get-ChildItem -LiteralPath $artifact -File)
    $receiptFiles |
      Get-FileHash -Algorithm SHA256 |
      Select-Object Hash,Path |
      Out-File -LiteralPath (Join-Path $artifact 'sha256.txt') -Encoding utf8 -Width 400
}
finally { Pop-Location }
