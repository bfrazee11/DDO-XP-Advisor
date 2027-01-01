# Build and package a community-authorized DH5 plugin candidate. Run on Windows only.
[CmdletBinding()]
param(
    [string]$SigningDir = (Join-Path $env:USERPROFILE 'Desktop\Signing folder'),
    [string]$SdkDir = $env:DH5_SDK_DIR,
    [string]$EntitlementDir,
    [string]$OpenSslPath,
    [string]$SignToolPath,
    [ValidateRange(0,2147483647)][int]$FeedSequence = 0
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Set-Location -LiteralPath $PSScriptRoot
if ($env:OS -ne 'Windows_NT') { throw 'Run this script on your Windows development computer.' }
$pluginName = 'DDO XP Advisor'
$assemblyName = 'DDO.XPAdvisor'
[xml]$project = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\DDOXPAdvisor.csproj') -Raw
$versionText = [string]$project.Project.PropertyGroup.Version
if ($versionText -notmatch '^\d+\.\d+\.\d+$') { throw 'Project Version must be three numeric components.' }
$version = "$versionText.0"
$repo = 'bfrazee11/DDO-XP-Advisor'
$repoUrl = "https://github.com/$repo"
$zipName = "DDO-XP-Advisor-v$versionText-community.zip"
$updateSource = "$repoUrl/releases/latest/download/plugin.metadata"
$downloadUrl = "$repoUrl/releases/download/v$versionText/$zipName"
$pluginId = '168f35dd-3984-4548-bdaf-88c0041dff84'
if (-not $EntitlementDir) { $EntitlementDir = $PSScriptRoot }
$EntitlementDir = (Resolve-Path -LiteralPath $EntitlementDir).Path
$entitlementPath = Join-Path $EntitlementDir "$pluginName.entitlement"
$entitlementSignature = "$entitlementPath.sig"
$SigningDir = (Resolve-Path -LiteralPath $SigningDir).Path
$key = Join-Path $SigningDir 'author.key'
$public = Join-Path $SigningDir 'author.pub.pem'
$cert = Join-Path $SigningDir 'author.crt'
$pfx = Join-Path $SigningDir 'author.pfx'
foreach ($file in @($key,$public,$cert,$pfx,$entitlementPath,$entitlementSignature)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing required file: $file" }
}
if ((Get-Item -LiteralPath $entitlementSignature).Length -le 0) { throw 'The plugin entitlement signature is empty.' }
$ent = Get-Content -LiteralPath $entitlementPath -Raw | ConvertFrom-Json
if ($ent.tier -cne 'community') { throw 'Expected a community plugin entitlement.' }
if ($ent.pluginName -cne $pluginName -or ([Guid]$ent.pluginId) -ne ([Guid]$pluginId)) {
    throw 'Entitlement plugin name or GUID does not match DDO XP Advisor.'
}
if ([DateTimeOffset]::UtcNow -lt [DateTimeOffset]::Parse($ent.notBefore) -or [DateTimeOffset]::UtcNow -ge [DateTimeOffset]::Parse($ent.notAfter)) {
    throw 'The community entitlement is not currently within its validity dates.'
}
# The DH5 client independently validates the issuer signature.
Write-Host "Community entitlement: $($ent.authorName) / $($ent.pluginName)."
function Find-OpenSsl {
    if ($OpenSslPath) { return (Resolve-Path -LiteralPath $OpenSslPath).Path }
    $cmd = Get-Command openssl.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $candidates = @(
        'C:\Program Files\Git\usr\bin\openssl.exe',
        'C:\Program Files\Git\mingw64\bin\openssl.exe',
        'C:\msys64\ucrt64\bin\openssl.exe',
        'C:\msys64\mingw64\bin\openssl.exe',
        'C:\msys64\usr\bin\openssl.exe'
    )
    foreach ($candidate in $candidates) { if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate } }
    throw 'OpenSSL was not found. Supply -OpenSslPath with the full path to openssl.exe.'
}
function Find-SignTool {
    if ($SignToolPath) { return (Resolve-Path -LiteralPath $SignToolPath).Path }
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (Test-Path -LiteralPath $kits) {
        $found = @(Get-ChildItem -LiteralPath $kits -Directory | Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
        if ($found.Count -gt 0) { return $found[0] }
    }
    throw 'SignTool not found. Install the Windows SDK Signing Tools for Desktop Apps, or supply -SignToolPath.'
}
function Invoke-Checked {
    param([string]$Exe, [string[]]$Arguments)
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path -Leaf $Exe) exited with code $LASTEXITCODE." }
}
$openssl = Find-OpenSsl
$signtool = Find-SignTool
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the Microsoft .NET 10 SDK (x64), then reopen PowerShell.' }
if (-not $SdkDir) {
    $SdkDir = Join-Path $PSScriptRoot 'sdk'
    if (-not (Test-Path -LiteralPath (Join-Path $SdkDir 'VoK.Sdk.dll') -PathType Leaf)) {
        $installed = Join-Path $env:LOCALAPPDATA 'DungeonHelper'
        if (Test-Path -LiteralPath $installed) {
            $matches = @(Get-ChildItem -LiteralPath $installed -Filter VoK.Sdk.dll -File -Recurse -ErrorAction SilentlyContinue)
            if ($matches.Count -eq 1) { $SdkDir = $matches[0].DirectoryName }
        }
    }
}
if (-not (Test-Path -LiteralPath (Join-Path $SdkDir 'VoK.Sdk.dll') -PathType Leaf)) { throw 'Put VoK.Sdk.dll in the project sdk folder, or specify -SdkDir with its directory.' }
$SdkDir = (Resolve-Path -LiteralPath $SdkDir).Path
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
# Fresh isolated staging directory: only explicitly selected plugin artifacts enter the ZIP.
$work = Join-Path $dist ('signing-work-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $work 'bundle'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$previousPathConv = $env:MSYS2_ARG_CONV_EXCL
$env:MSYS2_ARG_CONV_EXCL = '*'
$utf8 = New-Object System.Text.UTF8Encoding($false)
try {
    Write-Host 'Checking author public keys against the installed entitlement...'
    $publicFromKey = Join-Path $work 'derived-public.pem'
    $publicFromCert = Join-Path $work 'certificate-public.pem'
    $der = Join-Path $work 'public.der'
    $derivedDer = Join-Path $work 'derived.der'
    $certDer = Join-Path $work 'certificate.der'
    Invoke-Checked $openssl @('pkey','-in',$key,'-pubout','-out',$publicFromKey)
    Invoke-Checked $openssl @('pkey','-pubin','-in',$public,'-outform','DER','-out',$der)
    Invoke-Checked $openssl @('pkey','-pubin','-in',$publicFromKey,'-outform','DER','-out',$derivedDer)
    Invoke-Checked $openssl @('x509','-in',$cert,'-pubkey','-noout','-out',$publicFromCert)
    Invoke-Checked $openssl @('pkey','-pubin','-in',$publicFromCert,'-outform','DER','-out',$certDer)
    $fingerprint = (Get-FileHash -LiteralPath $der -Algorithm SHA256).Hash
    if ($fingerprint -ne $ent.authorKeyFingerprint -or
        $fingerprint -ne (Get-FileHash -LiteralPath $derivedDer -Algorithm SHA256).Hash -or
        $fingerprint -ne (Get-FileHash -LiteralPath $certDer -Algorithm SHA256).Hash) {
        throw 'The author key, public key, certificate, or entitlement do not match. Do not generate a new author key.'
    }
    Write-Host 'Author public key fingerprint matches.'
    Write-Host 'Running tests and compiling against the local DH5 SDK...'
    & (Join-Path $PSScriptRoot 'build.ps1') -SdkDir $SdkDir
    $dll = Join-Path $stage "$assemblyName.dll"
    Copy-Item -LiteralPath (Join-Path $dist "$assemblyName.dll") -Destination $dll
    Copy-Item -LiteralPath (Join-Path $dist "$assemblyName.deps.json") -Destination $stage
    Write-Host 'Signing the staged DLL using the local PFX...'
    Invoke-Checked $signtool @('sign','/fd','SHA256','/f',$pfx,$dll)
    # A self-signed certificate need not be trusted by Windows. Check signer identity and
    # reject a missing signature or hash mismatch without adding a trusted-root certificate.
    $auth = Get-AuthenticodeSignature -LiteralPath $dll
    $expectedCert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($cert)
    try {
        if (-not $auth.SignerCertificate -or $auth.SignerCertificate.Thumbprint -ne $expectedCert.Thumbprint -or
            $auth.Status -eq 'HashMismatch' -or $auth.Status -eq 'NotSigned') { throw 'The signed DLL does not have the expected author certificate.' }
    } finally { $expectedCert.Dispose() }
    Write-Host "Authenticode Windows status: $($auth.Status). DH5 independently verifies authorization."
    $pem = Join-Path $stage "$pluginName.pem"
    Copy-Item -LiteralPath $public -Destination $pem
    # Ship the two issuer files exactly as received; do not serialize or rewrite either.
    $stagedEntitlement = Join-Path $stage "$pluginName.entitlement"
    $stagedEntitlementSignature = Join-Path $stage "$pluginName.entitlement.sig"
    Copy-Item -LiteralPath $entitlementPath -Destination $stagedEntitlement
    Copy-Item -LiteralPath $entitlementSignature -Destination $stagedEntitlementSignature
    if ((Get-FileHash -LiteralPath $entitlementPath -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $stagedEntitlement -Algorithm SHA256).Hash -or
        (Get-FileHash -LiteralPath $entitlementSignature -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $stagedEntitlementSignature -Algorithm SHA256).Hash) {
        throw 'The copied entitlement files differ from the originals.'
    }
    # Bootstrap native DH5 updates. The external feed is signed and published
    # separately by Publish-Release.ps1 AFTER this signed bundle is built.
    $metadata = [ordered]@{
        PluginName=$pluginName
        ProductInfoUrl=$repoUrl
        UpdateSource=$updateSource
        CurrentVersion=$version
        Sequence=$FeedSequence
        MinimumVersion=$null
        AllowedVersions=@([ordered]@{Version=$version;Url=$downloadUrl;Checksum=$null})
    }
    [IO.File]::WriteAllText((Join-Path $stage 'plugin.metadata'), ($metadata | ConvertTo-Json -Depth 5), $utf8)
    $entries = @(Get-ChildItem -LiteralPath $stage -File | Sort-Object Name | ForEach-Object {
        [ordered]@{path=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    $manifest = Join-Path $stage "$pluginName.manifest"
    $manifestSig = "$manifest.sig"
    $manifestObject = [ordered]@{formatVersion=1;pluginName=$pluginName;entries=$entries}
    [IO.File]::WriteAllText($manifest, ($manifestObject | ConvertTo-Json -Depth 6), $utf8)
    Invoke-Checked $openssl @('dgst','-sha256','-sign',$key,'-out',$manifestSig,$manifest)
    Invoke-Checked $openssl @('dgst','-sha256','-verify',$pem,'-signature',$manifestSig,$manifest)
    # Ensure nothing changed since the manifest was written.
    foreach ($entry in $entries) {
        if ((Get-FileHash -LiteralPath (Join-Path $stage $entry.path) -Algorithm SHA256).Hash -ne $entry.sha256) { throw "Manifest hash changed: $($entry.path)" }
    }
    $allowed = @("$assemblyName.dll", "$assemblyName.deps.json", "$pluginName.pem", "$pluginName.entitlement", "$pluginName.entitlement.sig", 'plugin.metadata', "$pluginName.manifest", "$pluginName.manifest.sig")
    $actual = @(Get-ChildItem -LiteralPath $stage -File | Select-Object -ExpandProperty Name)
    if ($actual.Count -ne $allowed.Count -or @(Compare-Object $allowed $actual).Count -ne 0) { throw 'Unexpected files in package staging directory.' }
    $zip = Join-Path $dist $zipName
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
    Write-Host ''
    Write-Host "Signed community plugin candidate created: $zip" -ForegroundColor Green
    Write-Host 'Community entitlement files are included. No private signing materials or machine entitlement are packaged.'
    Write-Host 'Only Dungeon Helper can confirm acceptance. Test in-game before sharing or publishing.'
} finally {
    $env:MSYS2_ARG_CONV_EXCL = $previousPathConv
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
