param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [bool]$SelfContained = $true
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnet = if (Test-Path 'G:\dotnet\dotnet.exe') { 'G:\dotnet\dotnet.exe' } else { 'dotnet' }
if (Test-Path 'G:\dotnet') {
    $env:DOTNET_ROOT = 'G:\dotnet'
    $env:NUGET_PACKAGES = 'G:\dotnet\nuget-packages'
}

$outDir = Join-Path $root 'publish\win-x64'
$sc = if ($SelfContained) { 'true' } else { 'false' }

& $dotnet publish (Join-Path $root 'src\WraeclastDesk\WraeclastDesk.csproj') `
    -c $Configuration `
    -r win-x64 `
    --self-contained $sc `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $outDir `
    --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Write-Host "Published: $(Join-Path $outDir 'WraeclastDesk.exe')"
