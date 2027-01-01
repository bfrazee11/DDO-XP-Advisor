param([Parameter(Mandatory=$false)][string]$SdkDir = $env:DH5_SDK_DIR)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
if (-not $SdkDir) { $SdkDir = Join-Path $PSScriptRoot "sdk" }
$SdkDir = (Resolve-Path $SdkDir).Path
$SdkDll = Join-Path $SdkDir "VoK.Sdk.dll"
if (-not (Test-Path $SdkDll)) { throw "Missing VoK.Sdk.dll in $SdkDir" }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "Install the Microsoft .NET 10 SDK (x64) before building." }
$expectedSdkHash = "85F441D6F43C571D90F350D7B8787CC393E2F5215BAB6D50052A7C517324FC10"
if ((Get-FileHash -LiteralPath $SdkDll -Algorithm SHA256).Hash -ne $expectedSdkHash) {
    throw "SDK mismatch. Use the exact supplied VoK.Sdk(2).dll renamed VoK.Sdk.dll in the project sdk directory."
}
Write-Host "SDK SHA256 verified (VoK.Sdk(2).dll)." 
Write-Host "SDK file version: $((Get-Item $SdkDll).VersionInfo.FileVersion)"
dotnet --version
dotnet run --project tests/ModelTests.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }
dotnet build src/DDOXPAdvisor.csproj -c Release --no-incremental "-p:Dh5SdkDir=$SdkDir"
if ($LASTEXITCODE -ne 0) { throw "Plugin build failed." }
$dist = Join-Path $PSScriptRoot "dist"
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$out = Join-Path $PSScriptRoot "src/bin/Release/net10.0"
dotnet run --project tools/SecurityAudit/SecurityAudit.csproj -c Release -- (Join-Path $out "DDO.XPAdvisor.dll")
if ($LASTEXITCODE -ne 0) { throw "Plugin security preflight failed. No package may be signed." }
Copy-Item (Join-Path $out "DDO.XPAdvisor.dll") $dist -Force
Copy-Item (Join-Path $out "DDO.XPAdvisor.deps.json") $dist -Force
Write-Host "Unsigned developer build created in $dist. It still needs the official DH5 author packaging/signing process. Do not install it as if it were a signed release."
