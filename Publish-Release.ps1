# Build, sign, stage, and publish a complete native DH5 release from a public Git checkout.
# This is intentionally manual on the author PC; no signing key is uploaded to GitHub.
[CmdletBinding(SupportsShouldProcess=$true)]
param(
    [string]$SigningDir=(Join-Path $env:USERPROFILE 'Desktop\Signing folder'),
    [Parameter(Mandatory=$true)][string]$SdkDir,
    [Parameter(Mandatory=$true)][string]$EntitlementDir,
    [string]$OpenSslPath,
    [string]$SignToolPath,
    [string]$ReleaseNotesFile
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
Set-Location -LiteralPath $PSScriptRoot
$repo='bfrazee11/DDO-XP-Advisor'
$repoUrl="https://github.com/$repo"
[xml]$project=Get-Content -LiteralPath 'src\DDOXPAdvisor.csproj' -Raw
$versionText=[string]$project.Project.PropertyGroup.Version
if($versionText -notmatch '^\d+\.\d+\.\d+$'){throw 'Project Version must be three numeric components.'}
$version="$versionText.0"; $tag="v$versionText"; $zipName="DDO-XP-Advisor-$tag-community.zip"
$feedUrl="$repoUrl/releases/latest/download/plugin.metadata"
$assetUrl="$repoUrl/releases/download/$tag/$zipName"
# One version-specific file is the single source of truth for the GitHub release body.
if(!$ReleaseNotesFile){$ReleaseNotesFile=Join-Path $PSScriptRoot 'RELEASE-NOTES.md'}
$ReleaseNotesFile=(Resolve-Path -LiteralPath $ReleaseNotesFile).Path
$releaseNotes=Get-Content -LiteralPath $ReleaseNotesFile -Raw -Encoding UTF8
$heading='(?m)^#\s+DDO XP Advisor v'+[regex]::Escape($versionText)+'\s*$'
if([string]::IsNullOrWhiteSpace($releaseNotes)-or $releaseNotes -notmatch $heading -or (($releaseNotes -replace $heading,'').Trim().Length -lt 20) -or $releaseNotes -match '(?i)\[FILL IN\]|\[YOUR VERSION\]|\[describe changes\]'){
    throw "Release notes must describe v$versionText and contain the heading '# DDO XP Advisor v$versionText'. No placeholders."
}
function Normalize-Notes([string]$body){return (($body -replace "`r`n","`n").TrimEnd())}

function Invoke-Native {
    param([string]$Exe,[string[]]$Arguments)
    $out=& $Exe @Arguments
    if($LASTEXITCODE -ne 0){throw "$Exe failed (exit $LASTEXITCODE): $($Arguments -join ' ')"}
    if($null -ne $out){$out}
}
function Read-JsonOutput([string[]]$lines){return (($lines -join "`n") | ConvertFrom-Json)}
function Find-OpenSsl {
    if($OpenSslPath){return (Resolve-Path -LiteralPath $OpenSslPath).Path}
    $cmd=Get-Command openssl.exe -ErrorAction SilentlyContinue
    if($cmd){return $cmd.Source}
    foreach($candidate in @('C:\Program Files\Git\usr\bin\openssl.exe','C:\Program Files\Git\mingw64\bin\openssl.exe','C:\msys64\ucrt64\bin\openssl.exe','C:\msys64\mingw64\bin\openssl.exe')){
        if(Test-Path -LiteralPath $candidate -PathType Leaf){return $candidate}
    }
    throw 'OpenSSL not found; supply -OpenSslPath.'
}
if(!(Get-Command git -ErrorAction SilentlyContinue)){throw 'Git is required.'}
if(!(Get-Command gh -ErrorAction SilentlyContinue)){throw 'GitHub CLI (gh) is required. Install it and run gh auth login.'}
if($env:OS -ne 'Windows_NT'){throw 'Run on the Windows author PC.'}
$openssl=Find-OpenSsl
$SigningDir=(Resolve-Path -LiteralPath $SigningDir).Path
$SdkDir=(Resolve-Path -LiteralPath $SdkDir).Path
$EntitlementDir=(Resolve-Path -LiteralPath $EntitlementDir).Path
$key=Join-Path $SigningDir 'author.key'; $public=Join-Path $SigningDir 'author.pub.pem'
foreach($file in @($key,$public)){if(!(Test-Path -LiteralPath $file -PathType Leaf)){throw "Missing local signing file: $file"}}
$root=(Invoke-Native git @('rev-parse','--show-toplevel') | Select-Object -First 1)
if([IO.Path]::GetFullPath($root) -ne [IO.Path]::GetFullPath($PSScriptRoot)){throw 'Run from the exported public source Git checkout, not the private update ZIP.'}
if(@(Invoke-Native git @('status','--porcelain')).Count -gt 0){throw 'Commit reviewed source changes first; checkout must be clean.'}
$tracked=@(Invoke-Native git @('ls-files'))
$forbidden=@($tracked | Where-Object {$_ -match '(^|/)(sdk|bin|obj|dist|local-signing)(/|$)' -or $_ -match '\.(key|pfx|pem|crt|cer|p12|entitlement|sig|dll|exe|zip|der)$' -or $_ -match '(^|/)\.env($|\.)'})
if($forbidden.Count){throw "Refusing release: tracked private/binary file(s): $($forbidden -join ', ') "}
$origin=(Invoke-Native git @('remote','get-url','origin') | Select-Object -First 1)
if($origin -notin @("$repoUrl","$repoUrl.git","git@github.com:$repo.git","ssh://git@github.com/$repo.git")){throw "Origin must be $repoUrl"}
$commit=(Invoke-Native git @('rev-parse','HEAD') | Select-Object -First 1)
$projectInfo=Read-JsonOutput (Invoke-Native gh @('api',"repos/$repo"))
if($projectInfo.private -or $projectInfo.full_name -ine $repo){throw 'Expected the specified public GitHub repository.'}
$branch=$projectInfo.default_branch
$remote=(Invoke-Native git @('ls-remote','origin',"refs/heads/$branch") | Select-Object -First 1)
if(!$remote -or ($remote -split "\s+")[0] -ne $commit){throw "Push the reviewed commit to the repository default branch ($branch) before releasing."}
$all=@(Read-JsonOutput (Invoke-Native gh @('api',"repos/$repo/releases?per_page=100")))
$all=@($all | Where-Object {$_ -ne $null})
if(@($all|Where-Object {$_.tag_name -eq $tag}).Count -gt 0){throw "Release $tag already exists. Do not overwrite signed releases; bump the version, or inspect an existing draft."}
$tagRef=@(Invoke-Native git @('ls-remote','--tags','origin',"refs/tags/$tag"))
if($tagRef.Count -gt 0){throw "Tag $tag already exists on origin. Do not overwrite a release tag."}
$sequence=1
$work=Join-Path ([IO.Path]::GetTempPath()) ("ddo-xp-release-"+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work -Force -WhatIf:$false -Confirm:$false|Out-Null
$prevPathConv=$env:MSYS2_ARG_CONV_EXCL
$env:MSYS2_ARG_CONV_EXCL='*'
try {
    $published=@($all|Where-Object {!$_.draft -and !$_.prerelease})
    if($published.Count -gt 0){
        $latest=Read-JsonOutput (Invoke-Native gh @('api',"repos/$repo/releases/latest"))
        if(!$latest.tag_name){throw 'Existing repository has no readable latest release.'}
        $null=Invoke-Native gh @('release','download',[string]$latest.tag_name,'--repo',$repo,'--pattern','plugin.metadata','--pattern','plugin.metadata.sig','--dir',$work)
        $oldFeed=Join-Path $work 'plugin.metadata'; $oldSig="$oldFeed.sig"
        $null=Invoke-Native $openssl @('dgst','-sha256','-verify',$public,'-signature',$oldSig,$oldFeed)
        $previous=Get-Content -LiteralPath $oldFeed -Raw|ConvertFrom-Json
        if($previous.PluginName -cne 'DDO XP Advisor' -or $previous.UpdateSource -cne $feedUrl){throw 'Latest feed identity or source does not match.'}
        if([version]$previous.CurrentVersion -ge [version]$version){throw 'New version must be greater than the latest published version.'}
        if($previous.Sequence -lt 0 -or $previous.Sequence -ge 2147483647){throw 'Invalid/exhausted update sequence.'}
        $sequence=[int]$previous.Sequence+1
        Remove-Item -LiteralPath $oldFeed,$oldSig -Force -WhatIf:$false -Confirm:$false
    }
    if(!$PSCmdlet.ShouldProcess("$repo $tag (feed sequence $sequence)",'Build, sign, create draft with complete assets, then publish as latest')){return}
    $argsBuild=@{SigningDir=$SigningDir;SdkDir=$SdkDir;EntitlementDir=$EntitlementDir;FeedSequence=$sequence;OpenSslPath=$openssl}
    if($SignToolPath){$argsBuild.SignToolPath=$SignToolPath}
    & (Join-Path $PSScriptRoot 'build-and-sign-community.ps1') @argsBuild
    $zip=Join-Path $PSScriptRoot "dist\$zipName"
    if(!(Test-Path -LiteralPath $zip -PathType Leaf)){throw "Signed ZIP missing: $zip"}
    # Extract only the embedded feed; never edit a signed ZIP after signing.
    $extract=Join-Path $work 'bundle'
    Expand-Archive -LiteralPath $zip -DestinationPath $extract
    $feed=Join-Path $work 'plugin.metadata';$sig="$feed.sig"
    Copy-Item -LiteralPath (Join-Path $extract 'plugin.metadata') -Destination $feed
    $meta=Get-Content -LiteralPath $feed -Raw|ConvertFrom-Json
    if($meta.PluginName -cne 'DDO XP Advisor' -or $meta.CurrentVersion -cne $version -or $meta.UpdateSource -cne $feedUrl -or [int]$meta.Sequence -ne $sequence -or @($meta.AllowedVersions).Count -ne 1 -or $meta.AllowedVersions[0].Url -cne $assetUrl -or $meta.AllowedVersions[0].Version -cne $version){throw 'Embedded update metadata failed validation.'}
    $null=Invoke-Native $openssl @('dgst','-sha256','-sign',$key,'-out',$sig,$feed)
    $null=Invoke-Native $openssl @('dgst','-sha256','-verify',$public,'-signature',$sig,$feed)
    # Upload all assets to a nonpublic draft first. A failed upload cannot advertise a partial update.
    $null=Invoke-Native gh @('release','create',$tag,$zip,$feed,$sig,'--repo',$repo,'--target',$commit,'--title',"DDO XP Advisor $tag",'--notes-file',$ReleaseNotesFile,'--draft')
    $draft=Read-JsonOutput (Invoke-Native gh @('release','view',$tag,'--repo',$repo,'--json','isDraft,assets,body'))
    $expected=@($zipName,'plugin.metadata','plugin.metadata.sig')
    $assetNames=@($draft.assets|ForEach-Object {$_.name})
    if(!$draft.isDraft -or $assetNames.Count -ne 3 -or @(Compare-Object $expected $assetNames).Count -ne 0){throw 'Draft missing expected assets. Inspect the draft before publishing.'}
    foreach($asset in $draft.assets){if($asset.size -le 0){throw "Empty uploaded asset: $($asset.name)"}}
    if((Normalize-Notes ([string]$draft.body)) -cne (Normalize-Notes $releaseNotes)){throw "GitHub draft release notes differ from the reviewed notes. Inspect draft before publishing."}
    # Concurrent release guard: the feed advanced while we built? Never publish a stale sequence.
    $fresh=@(Read-JsonOutput (Invoke-Native gh @('api',"repos/$repo/releases?per_page=100")))
    $freshPublished=@($fresh|Where-Object {$_ -ne $null -and !$_.draft -and !$_.prerelease})
    if($freshPublished.Count -ne $published.Count){throw 'Another release was published during build. Leave this draft unpublished; inspect and retry with a higher sequence.'}
    if($published.Count -gt 0){
        $nowLatest=Read-JsonOutput (Invoke-Native gh @('api',"repos/$repo/releases/latest"))
        if($nowLatest.tag_name -cne $latest.tag_name){throw 'Latest release changed during build; leave draft unpublished.'}
    }
    $null=Invoke-Native gh @('release','edit',$tag,'--repo',$repo,'--draft=false','--latest')
    Write-Host "Published $repoUrl/releases/tag/$tag" -ForegroundColor Green
    Write-Host "DH5 update feed: $feedUrl"
    Write-Host 'Test through Dungeon Helper Check for updates. Private signing files stayed local.'
} finally {
    $env:MSYS2_ARG_CONV_EXCL=$prevPathConv
    if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force -WhatIf:$false -Confirm:$false}
}
