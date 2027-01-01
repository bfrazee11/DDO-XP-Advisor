# DDO XP Advisor — public GitHub source and native DH5 update pipeline

Target repository: https://github.com/bfrazee11/DDO-XP-Advisor
Stable feed: https://github.com/bfrazee11/DDO-XP-Advisor/releases/latest/download/plugin.metadata
Detached signature: same URL plus .sig. The latest GitHub release is used as the stable feed; a version-specific URL points at the signed ZIP. DH5's official author docs require a signed detached feed and increasing sequence (https://beta.dungeonhelper.com/authors/). The package's embedded metadata supplies the stable URL. The feed schema follows supplied DH5 plugin metadata examples. Checksum is intentionally null because the public docs do not specify the hash representation; the signed bundle's manifest covers its files. GitHub redirect handling and DH5 acceptance need a real installation test.

## First build (private files remain local)

Download and extract v0.1.10 into the signing directory as usual. In PowerShell:

    cd "C:\Users\blake\Desktop\Signing folder\DDO XP Advisor"
    Expand-Archive -LiteralPath ".\DDO-XP-Advisor-v0.1.10-update.zip" -DestinationPath ".\v0.1.10"
    cd ".\v0.1.10"
    Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
    .\build-and-sign-community.ps1 -SigningDir "C:\Users\blake\Desktop\Signing folder"

The unsigned source ZIP is private; never upload it to GitHub. The local signed build goes in dist. It embeds the stable update URL with sequence zero before the first public release exists. Install it through DH5 to test the navigation/settings and initial upgrade. Until the repository's first release is published, checking that URL may report no feed. The published version's sequence is set by the release script.

## One-time GitHub setup (author PC)

Install Git for Windows and GitHub CLI using official installers (https://git-scm.com/download/win and https://cli.github.com/). Run gh auth login and sign in as bfrazee11. No token needs to be put in a script. Do not use a shared terminal account.

Use a NEW public source folder. Export does not copy SDK, entitlement, signing request, keys, run data, previous binaries, or private developer ZIP. The MIT license is for authored code; review THIRD-PARTY-NOTICE.txt and the public export before committing. Do not publicly redistribute the SDK DLL. Keep the private extracted folder outside the public checkout.

    $private = "C:\Users\blake\Desktop\Signing folder\DDO XP Advisor\v0.1.10"
    $public = "C:\Users\blake\Desktop\DDO-XP-Advisor"
    cd $private
    .\Export-PublicSource.ps1 -Destination $public
    cd $public
    git init -b main
    git add .
    git status --short

Inspect the staged file list. Stop if keys, PFX, SDK, entitlements, raw game files or private data appear. Do not use a repo that has ever contained signing secrets. Commit and create the repository only if you approve the public content:

    git commit -m "Initial public XP Advisor source v0.1.10"
    gh repo create bfrazee11/DDO-XP-Advisor --public --source . --remote origin --push

If that repository already exists, STOP before creating or pushing. Clone the existing repo separately and export the reviewed source into the clone; commit normally without overwriting project history.

## Release from public checkout (after local test)

    cd $public
    .\Publish-Release.ps1 -SigningDir "C:\Users\blake\Desktop\Signing folder" -SdkDir "$private\sdk" -EntitlementDir $private -WhatIf

The WhatIf mode checks the repository, commit, previous signed feed, and proposed version/sequence without building/publishing. When ready:

    .\Publish-Release.ps1 -SigningDir "C:\Users\blake\Desktop\Signing folder" -SdkDir "$private\sdk" -EntitlementDir $private -Confirm

The script requires the expected public repo, clean checkout matching its pushed default branch, and absence of tracked binaries or signing files. It verifies the previous feed signature and version, increments the sequence, runs the existing build/tests/security/signing, extracts the embedded metadata unchanged, signs it using the same private author key, creates a draft with exactly the ZIP plus metadata and signature, verifies the draft assets are present/nonempty, rechecks latest release and publishes as latest. The GitHub user must have permission to publish releases; the script does not use GitHub Actions or upload private keys. It does not overwrite existing release tags or skip failures. If upload or publication fails, inspect the draft manually. Don't publish an incomplete draft; do not reuse a sequence if it has been published. Run releases serially on one author machine; the final recheck reduces but cannot eliminate concurrency races.

After the first release, the older manually installed v0.1.9 and earlier have no update URL; install v0.1.10 once through DH5. Subsequent versions should appear in Plugins > Check for updates after publication; user selects Install. First native-update verification requires a higher version than the one installed, e.g. test a later release after v0.1.10. Do not bump/publish a dummy version just to test without reviewing it.

## Later source changes

Export each new approved private version into the public checkout, review git diff and commit/push. The build reads the version number from src/DDOXPAdvisor.csproj; bump it for every release. Run Publish-Release.ps1 with that newer private SDK and entitlement path. Do not modify metadata, DLL or ZIP after signing. Keep the community entitlement valid and author keys unchanged. Never upload private signing files to a GitHub secret or runner; local signing is deliberate.

A direct installable build can still be made with build-and-sign-community.ps1 from either the private extracted version or public checkout supplying both private inputs. This does not publish anything.
