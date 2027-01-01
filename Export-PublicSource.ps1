# Export public source only. Does not publish or copy SDK/signing files.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$source=(Resolve-Path -LiteralPath $PSScriptRoot).Path
$dest=[IO.Path]::GetFullPath($Destination)
if($dest.TrimEnd('\') -eq $source.TrimEnd('\')){throw 'Choose a separate destination for the public Git checkout.'}
New-Item -ItemType Directory -Path $dest -Force | Out-Null
$rootFiles=@('.gitignore','LICENSE','README.md','README-PUBLISHING.md','RELEASE-NOTES.md','TEST-PLAN.md','QUEST-XP-IMPORT.tsv','THIRD-PARTY-NOTICE.txt','build.ps1','build-and-sign-community.ps1','Export-PublicSource.ps1','Publish-Release.ps1','RELEASE-PIPELINE.md','ROUTE-AUDIT.md','QuestRouteAudit.tsv','QuestBestowerAudit.tsv')
foreach($file in $rootFiles){
    $from=Join-Path $source $file
    if(!(Test-Path -LiteralPath $from -PathType Leaf)){throw "Missing public source file: $file"}
    Copy-Item -LiteralPath $from -Destination (Join-Path $dest $file) -Force
}
foreach($dir in @('src','tests','tools')){
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $source $dir) -File -Recurse){
        $relative=$file.FullName.Substring($source.Length).TrimStart([char[]]@('\','/'))
        if($relative -match '(^|[\\/])(bin|obj|__pycache__|\.git)([\\/]|$)'){continue}
        if($file.Extension -notin @('.cs','.csproj','.tsv','.txt','.png','.py')){continue}
        if($file.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Refusing link: $relative"}
        $to=Join-Path $dest $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $to) -Force | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $to -Force
    }
}
Write-Host "Public-source export: $dest"
Write-Host 'No SDK DLL, entitlement, private signing key, build output, local profiles, or signing request was copied. Review git status before committing.'
