# DDO XP Advisor publishing guide

This guide is for the plugin author, not needed for players installing the signed community ZIP.
The release process runs on the author's Windows PC; no private signing key is uploaded to GitHub
or configured in GitHub Actions.

## One-time setup

1. Install Git and GitHub CLI (already installed? Skip this step):
   ```powershell
   winget install --id Git.Git -e
   winget install --id GitHub.cli -e
   ```
2. Close and reopen PowerShell, authenticate as the repository owner, then let Git use GitHub CLI authentication:
   ```powershell
   gh auth login --hostname github.com --git-protocol https --web
   gh auth setup-git
   ```
3. Extract the publishing kit to **Desktop\Signing folder\DDO XP Advisor**.
   Keep Publish-XPAdvisor.ps1, Publish-Release.ps1, and README-PUBLISHING.md together.
4. Keep the private author signing files in **Desktop\Signing folder**. The public Git checkout
   is created separately on the Desktop automatically.

## Every new release

1. Extract the new developer update ZIP into a separate matching version folder, e.g. `v0.1.12`.
2. The version folder must include the private build inputs, project, and a fresh `RELEASE-NOTES.md`.
   The notes must start with a heading such as `# DDO XP Advisor v0.1.12` and describe that actual
   release. Do not reuse an older version's notes. If missing, fill in the template and save it
   as RELEASE-NOTES.md in the version folder before proceeding. The automatic helper rejects placeholders.
3. In PowerShell:
   ```powershell
   cd "C:\Users\blake\Desktop\Signing folder\DDO XP Advisor"
   Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
   .\Publish-XPAdvisor.ps1
   ```
4. Enter the new version number. Review the exact release description printed in the terminal
   and the staged file list. Type **PUBLISH** only if they are correct.
5. The helper exports and pushes public source. It calls the publishing script to verify the last
   signed feed, increment its sequence, run tests, build and sign, and create a GitHub release **draft**
   with the new version tag and three assets:
   - DDO-XP-Advisor-vVERSION-community.zip
   - plugin.metadata
   - plugin.metadata.sig
6. The release draft uses your Markdown notes as its body. The script checks that the body
   matches the reviewed notes and all three assets are present and nonempty before publishing
   the release as Latest. Check the [release page](https://github.com/bfrazee11/DDO-XP-Advisor/releases)
   afterward; test the plugin and update behavior in Dungeon Helper.
   The main repository README links to the download, current notes, history, and this guide.

## Troubleshooting / safety

- Never reuse a version/tag that exists, edit a signed feed, or upload the private developer ZIP,
  SDK, private key, PFX, or entitlement signing inputs into the public source repository.
- A failed test/build/feed check prevents release publication, though approved public source
  may already have been pushed. Review any draft and its errors rather than publishing it manually
  without verification.
- If the helper refuses a tracked private/binary file, do not disable the check. Inspect the
  repository history, remove or relocate only reviewed public binary files, and revoke/replace
  any signing key if accidentally exposed.
- If canceled after export, the public checkout can have staged changes; review them before
  retrying. Do not reset or force push blindly.
- Older v0.1.9 and earlier installations need a manual install of a newer signed plugin at least
  once to learn the feed. A correctly published release alone does not prove the DH5 updater accepted it.
