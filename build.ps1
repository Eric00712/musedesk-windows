param([switch]$Offline, [switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.cache\cli'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.cache\nuget'

function Invoke-ProjectDotNet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed with code $LASTEXITCODE" }
}

$options = @('restore','tests','--locked-mode','--configfile','NuGet.Config')
if ($Offline) {
    $options += @('--source',$env:NUGET_PACKAGES,'-p:NuGetAudit=false')
}
# Avoid parallel MSBuild copy stalls when populating empty build and publish directories.
$previousCopyParallelism = $env:MSBUILDCOPYTASKPARALLELISM
try {
    $env:MSBUILDCOPYTASKPARALLELISM = '1'
    Invoke-ProjectDotNet $options
    if ($Test) {
        Invoke-ProjectDotNet @('build','tests','-c','Release','--no-restore')
        Invoke-ProjectDotNet @('tests\bin\Release\net9.0-windows\MuseDesk.Tests.dll')
    }
    Invoke-ProjectDotNet @('publish','src','-c','Release','--no-restore','--self-contained','false','-o','dist')
} finally {
    $env:MSBUILDCOPYTASKPARALLELISM = $previousCopyParallelism
}
foreach ($file in @('MuseDesk.exe','MuseDesk.dll','LICENSE','NOTICE','WebView2-LICENSE.txt','WebView2-NOTICE.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path 'dist' $file) -PathType Leaf)) {
        throw "Incomplete publish output. Missing $file"
    }
}
$assembly = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'dist\MuseDesk.dll'))
if ([Text.Encoding]::ASCII.GetString($assembly) -match '[A-Za-z]:\\[^\x00\r\n]*MuseDesk\.pdb') {
    throw 'The application assembly contains a local debug path. Rebuild from a clean checkout.'
}
Write-Host (Join-Path $PSScriptRoot 'dist\MuseDesk.exe')
